// <copyright file="BrokerConformance.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Xunit;

    /// <summary>
    /// What every broker must do (broker-design.md §11).  Each adapter's test class derives from this and supplies a fixture; a
    /// test that needs to drive the broker (its clock, prices, close or misbehaviour) is skipped for a broker that can't be
    /// driven.
    /// </summary>
    public abstract class BrokerConformance : IAsyncDisposable
    {
        private BrokerFixture? fixture;

        /// <summary>Gets the fixture for this test.</summary>
        protected BrokerFixture Fixture => this.fixture ??= this.Open();

        private static CancellationToken Token => TestContext.Current.CancellationToken;

        private IBroker Broker => this.Fixture.Broker;

        private BrokerConnection Connection => this.Fixture.Connection;

        private BrokerAccountId Account => this.Fixture.Account;

        [Fact]
        public async Task TheConnectionSeesItsAccount()
        {
            var accounts = await this.Broker.GetAccountsAsync(this.Connection, Token);

            Assert.Contains(accounts, a => a.Id == this.Account);
            Assert.All(accounts, a => Assert.Equal(this.Broker.Limits.SettlementCurrency, a.SettlementCurrency));
        }

        [Fact]
        public async Task AnotherCustomerCannotSeeTheAccount()
        {
            Assert.SkipWhen(this.Fixture.StrangerConnection is null, "The broker has no second customer to try.");

            var accounts = await this.Broker.GetAccountsAsync(this.Fixture.StrangerConnection!, Token);
            var refusal = await Assert.ThrowsAsync<BrokerException>(() => this.Broker.GetAccountStateAsync(this.Fixture.StrangerConnection!, this.Account, Token));

            Assert.DoesNotContain(accounts, a => a.Id == this.Account);
            Assert.Equal(BrokerFailureKind.Refused, refusal.Kind);
        }

        [Fact]
        public async Task TheAccountShowsItsCashAndShares()
        {
            var state = await this.Broker.GetAccountStateAsync(this.Connection, this.Account, Token);

            Assert.Equal(this.Fixture.StartingCash, state.Cash);
            Assert.Equal(this.Fixture.StartingShares, Assert.Single(state.Positions, p => p.SecurityId == this.Fixture.Held.Id).Quantity);
            Assert.DoesNotContain(state.Positions, p => p.Quantity == 0);
        }

        [Fact]
        public async Task SearchingFindsTheExactSymbolFirst()
        {
            var found = await this.Broker.FindSecuritiesAsync(this.Connection, this.Fixture.Held.Symbol, Token);

            Assert.Equal(this.Fixture.Held.Id, found[0].Id);
        }

        [Fact]
        public async Task QuotesLeaveOutWhatTheBrokerDoesNotKnow()
        {
            var quotes = await this.Broker.GetQuotesAsync(this.Connection, [this.Fixture.Held.Id, "NO-SUCH-SECURITY"], Token);

            var quote = Assert.Single(quotes);
            Assert.Equal(this.Fixture.Held.Id, quote.SecurityId);
            Assert.True(quote.Last > 0);
        }

        [Fact]
        public async Task AWholeShareMarketOnClosePurchaseIsAccepted()
        {
            var preview = await this.PreviewOneAsync(Buy(this.Fixture.Other, 10));

            Assert.True(preview.IsAccepted, string.Join(" ", preview.Refusals));
            Assert.True(preview.EstimatedAmount < 0);
            Assert.Equal(this.Broker.Limits.PreviewsAtBroker, preview.PreviewId is not null);
        }

        [Fact]
        public async Task AFractionOfAShareIsRefused()
        {
            var preview = await this.PreviewOneAsync(Buy(this.Fixture.Other, 1.5m));

            Assert.False(preview.IsAccepted);
        }

        [Fact]
        public async Task SellingMoreThanIsHeldIsRefused()
        {
            var preview = await this.PreviewOneAsync(Sell(this.Fixture.Held, this.Fixture.StartingShares + 1));

            Assert.False(preview.IsAccepted);
        }

        [Fact]
        public async Task SpendingMoreThanThereIsIsRefused()
        {
            var preview = await this.PreviewOneAsync(Buy(this.Fixture.Other, 1_000_000));

            Assert.False(preview.IsAccepted);
        }

        [Fact]
        public async Task EachOrderInAPreviewCountsTheOnesBeforeIt()
        {
            var half = Math.Ceiling(this.Fixture.StartingShares / 2) + 1;

            var previews = await this.Broker.PreviewAsync(this.Connection, this.Account, [Sell(this.Fixture.Held, half), Sell(this.Fixture.Held, half)], Token);

            Assert.True(previews[0].IsAccepted);
            Assert.False(previews[1].IsAccepted);
        }

        [Fact]
        public async Task AMarketOnCloseOrderFillsAtTheClose()
        {
            this.RequireDriven();
            var placement = await this.PreviewAndPlaceAsync(Buy(this.Fixture.Other, 10));
            var working = await this.FindOrderAsync(placement.OrderId!);
            this.Fixture.SetPrice(this.Fixture.Other.Id, 52m);
            this.Fixture.SetTime(new TimeOnly(16, 0));
            this.Fixture.CloseTheDay();

            var filled = await this.FindOrderAsync(placement.OrderId!);
            var state = await this.Broker.GetAccountStateAsync(this.Connection, this.Account, Token);
            var trade = Assert.Single(await this.TransactionsAsync(), t => t.OrderId == placement.OrderId);

            Assert.Equal(BrokerOrderStatus.Working, working.Status);
            Assert.Equal(BrokerOrderStatus.Filled, filled.Status);
            Assert.Equal(52m, Assert.Single(filled.Executions).Price);
            Assert.Equal(this.Fixture.StartingCash - 520m, state.Cash);
            Assert.Equal(BrokerTransactionKind.Trade, trade.Kind);
            Assert.Equal(10m, trade.Quantity);
            Assert.Equal(-520m, trade.Amount);
        }

        [Fact]
        public async Task AMarketOrderFillsAtOnceDuringTheDay()
        {
            this.RequireDriven();
            Assert.SkipUnless(this.Broker.Limits.OrderTypes.Contains(BrokerOrderType.Market), "The broker doesn't take market orders.");

            var placement = await this.PreviewAndPlaceAsync(Sell(this.Fixture.Held, 10, BrokerOrderType.Market));
            var order = await this.FindOrderAsync(placement.OrderId!);

            Assert.Equal(BrokerOrderStatus.Filled, order.Status);
            Assert.Equal(100m, Assert.Single(order.Executions).Price);
        }

        [Fact]
        public async Task AMarketOnCloseOrderAfterTheCutoffIsRefused()
        {
            this.RequireDriven();
            this.Fixture.SetTime(this.Broker.Limits.MarketOnCloseCutoff.AddMinutes(1));

            var preview = await this.PreviewOneAsync(Buy(this.Fixture.Other, 1));

            Assert.False(preview.IsAccepted);
        }

        [Fact]
        public async Task AnyOrderOnceTheDayIsOverIsRefused()
        {
            // A broker whose prices are delayed takes orders a little past the close.
            this.RequireDriven();
            var limits = this.Broker.Limits;
            this.Fixture.SetTime((limits.MarketClose > limits.MarketOnCloseCutoff ? limits.MarketClose : limits.MarketOnCloseCutoff).AddMinutes(1));

            var previews = await this.Broker.PreviewAsync(this.Connection, this.Account, [Buy(this.Fixture.Other, 1, BrokerOrderType.Market), Buy(this.Fixture.Other, 1)], Token);

            Assert.All(previews, p => Assert.False(p.IsAccepted));
        }

        [Fact]
        public async Task NoOrderIsTakenWhenTheMarketIsClosed()
        {
            this.RequireDriven();
            this.Fixture.MoveToTheWeekend();

            var preview = await this.PreviewOneAsync(Buy(this.Fixture.Other, 1));

            Assert.False(preview.IsAccepted);
        }

        [Fact]
        public async Task AnOrderIsPlacedFromAnApprovedPreviewAgainOnlyIfTheBrokerKeepsOurId()
        {
            Assert.SkipUnless(this.Broker.Limits.PreviewsAtBroker || this.Broker.Limits.KeepsClientOrderId, "The broker places directly and keeps no ID of ours: placing twice places twice, and the ledger finds the first order instead (broker-design.md §7).");
            var preview = await this.PreviewOneAsync(Buy(this.Fixture.Other, 1));

            var first = Assert.Single(await this.Broker.PlaceAsync(this.Connection, this.Account, [preview], Token));
            var second = Assert.Single(await this.Broker.PlaceAsync(this.Connection, this.Account, [preview], Token));

            Assert.True(first.IsPlaced);
            if (this.Broker.Limits.KeepsClientOrderId)
            {
                Assert.Equal(first.OrderId, second.OrderId);
            }
            else
            {
                Assert.False(second.IsPlaced);
                Assert.Equal(BrokerFailureKind.Refused, second.Failure!.Kind);
            }

            Assert.Single(await this.OrdersAsync());
        }

        [Fact]
        public async Task AnExpiredPreviewIsNotPlaced()
        {
            this.RequireDriven();
            Assert.SkipUnless(this.Broker.Limits.PreviewsAtBroker, "The broker places directly.");
            var preview = await this.PreviewOneAsync(Buy(this.Fixture.Other, 1));
            this.Fixture.Advance(TimeSpan.FromHours(1));

            var placement = Assert.Single(await this.Broker.PlaceAsync(this.Connection, this.Account, [preview], Token));

            Assert.False(placement.IsPlaced);
            Assert.Empty(await this.OrdersAsync());
        }

        [Fact]
        public async Task AWorkingOrderIsCancelledBeforeTheCutoff()
        {
            this.RequireDriven();
            var placement = await this.PreviewAndPlaceAsync(Buy(this.Fixture.Other, 1));

            var cancellation = await this.Broker.CancelAsync(this.Connection, this.Account, placement.OrderId!, Token);

            Assert.Equal(BrokerOrderStatus.Cancelled, cancellation.Status);
            Assert.Equal(BrokerOrderStatus.Cancelled, (await this.FindOrderAsync(placement.OrderId!)).Status);
        }

        [Fact]
        public async Task AMarketOnCloseOrderCannotBeCancelledAfterTheCutoff()
        {
            this.RequireDriven();
            var placement = await this.PreviewAndPlaceAsync(Buy(this.Fixture.Other, 1));
            this.Fixture.SetTime(this.Broker.Limits.MarketOnCloseCutoff.AddMinutes(2));

            var cancellation = await this.Broker.CancelAsync(this.Connection, this.Account, placement.OrderId!, Token);

            Assert.Equal(BrokerOrderStatus.Working, cancellation.Status);
            Assert.NotNull(cancellation.Reason);
        }

        [Fact]
        public async Task CancellingAFilledOrderSaysItFilled()
        {
            this.RequireDriven();
            var placement = await this.PreviewAndPlaceAsync(Buy(this.Fixture.Other, 1));
            this.Fixture.SetTime(this.Broker.Limits.MarketClose);
            this.Fixture.CloseTheDay();

            var cancellation = await this.Broker.CancelAsync(this.Connection, this.Account, placement.OrderId!, Token);

            Assert.Equal(BrokerOrderStatus.Filled, cancellation.Status);
        }

        [Fact]
        public async Task ALostAnswerLeavesAnOrderThatCanBeFound()
        {
            this.RequireDriven();
            var request = Buy(this.Fixture.Other, 7);
            var preview = await this.PreviewOneAsync(request);
            this.Fixture.Misbehave(BrokerFault.LoseNextAnswer);

            var lost = await Assert.ThrowsAsync<BrokerException>(() => this.Broker.PlaceAsync(this.Connection, this.Account, [preview], Token));
            var orders = await this.OrdersAsync();

            Assert.Equal(BrokerFailureKind.Unknown, lost.Kind);
            var found = Assert.Single(orders);
            Assert.Equal((request.SecurityId, request.Side, request.Quantity, request.Type), (found.SecurityId, found.Side, found.Quantity, found.Type));
        }

        [Fact]
        public async Task TooManyRequestsIsTryLaterWithAWait()
        {
            this.RequireDriven();
            this.Fixture.Misbehave(BrokerFault.TooManyRequests);

            var refusal = await Assert.ThrowsAsync<BrokerException>(() => this.Broker.GetAccountStateAsync(this.Connection, this.Account, Token));
            var after = await this.Broker.GetAccountStateAsync(this.Connection, this.Account, Token);

            Assert.Equal(BrokerFailureKind.TryLater, refusal.Kind);
            Assert.NotNull(refusal.Failure.RetryAfter);
            Assert.Equal(this.Fixture.StartingCash, after.Cash);
        }

        [Fact]
        public async Task AnExpiredSignInNeedsSigningInAgain()
        {
            this.RequireDriven();
            this.Fixture.Misbehave(BrokerFault.ExpireSignIn);

            var refusal = await Assert.ThrowsAsync<BrokerException>(() => this.Broker.GetAccountsAsync(this.Connection, Token));
            var accounts = await this.Broker.GetAccountsAsync(this.Fixture.SignInAgain(), Token);

            Assert.Equal(BrokerFailureKind.NeedsSignIn, refusal.Kind);
            Assert.Contains(accounts, a => a.Id == this.Account);
        }

        [Fact]
        public async Task ARejectedOrderHasAnIdAndAReason()
        {
            this.RequireDriven();
            this.Fixture.Misbehave(BrokerFault.RejectNextOrder);

            var placement = await this.PreviewAndPlaceAsync(Buy(this.Fixture.Other, 1));
            var order = await this.FindOrderAsync(placement.OrderId!);

            Assert.Equal(BrokerOrderStatus.Rejected, order.Status);
            Assert.False(string.IsNullOrWhiteSpace(order.Reason));
        }

        [Fact]
        public async Task APartFillLeavesTheRestUnfilled()
        {
            this.RequireDriven();
            this.Fixture.Misbehave(BrokerFault.FillNextOrderPartly);
            var placement = await this.PreviewAndPlaceAsync(Buy(this.Fixture.Other, 10));
            this.Fixture.SetTime(this.Broker.Limits.MarketClose);
            this.Fixture.CloseTheDay();

            var order = await this.FindOrderAsync(placement.OrderId!);

            Assert.Equal(5m, order.FilledQuantity);
            Assert.NotEqual(BrokerOrderStatus.Filled, order.Status);
        }

        [Fact]
        public async Task ListsComeInPages()
        {
            this.RequireDriven();
            for (var i = 0; i < 5; i++)
            {
                await this.PreviewAndPlaceAsync(Buy(this.Fixture.Other, 1));
            }

            var pages = 0;
            var orders = new List<BrokerOrder>();
            string? token = null;
            do
            {
                var page = await this.Broker.GetOrdersAsync(this.Connection, this.Account, BrokerDateRange.Of(this.Fixture.Today), token, Token);
                orders.AddRange(page.Items);
                token = page.NextPageToken;
                pages++;
            }
            while (token is not null);

            Assert.Equal(5, orders.Select(o => o.OrderId).Distinct().Count());
            Assert.True(pages > 1, "The fixture should use a page smaller than five.");
        }

        [Fact]
        public async Task ADateRangeLongerThanTheBrokerAllowsIsRefused()
        {
            var range = new BrokerDateRange(this.Fixture.Today.AddDays(-this.Broker.Limits.MaximumDateRangeDays), this.Fixture.Today);

            var refusal = await Assert.ThrowsAsync<BrokerException>(() => this.Broker.GetTransactionsAsync(this.Connection, this.Account, range, null, Token));

            Assert.Equal(BrokerFailureKind.Refused, refusal.Kind);
        }

        [Fact]
        public async Task ADividendIsPaidInCash()
        {
            this.RequireDriven();
            this.Fixture.PayDividend(this.Fixture.Held.Id, 0.5m);

            var dividend = Assert.Single(await this.TransactionsAsync(), t => t.Kind == BrokerTransactionKind.Dividend);
            var state = await this.Broker.GetAccountStateAsync(this.Connection, this.Account, Token);

            Assert.Equal(this.Fixture.StartingShares * 0.5m, dividend.Amount);
            Assert.Equal(this.Fixture.StartingCash + dividend.Amount, state.Cash);
        }

        [Fact]
        public async Task ASplitChangesTheShares()
        {
            this.RequireDriven();
            this.Fixture.Split(this.Fixture.Held.Id, 2m);

            var split = Assert.Single(await this.TransactionsAsync(), t => t.Kind == BrokerTransactionKind.Split);
            var state = await this.Broker.GetAccountStateAsync(this.Connection, this.Account, Token);

            Assert.Equal(this.Fixture.StartingShares, split.Quantity);
            Assert.Equal(this.Fixture.StartingShares * 2, Assert.Single(state.Positions, p => p.SecurityId == this.Fixture.Held.Id).Quantity);
        }

        /// <inheritdoc/>
        public async ValueTask DisposeAsync()
        {
            if (this.fixture is IAsyncDisposable disposable)
            {
                await disposable.DisposeAsync();
            }

            GC.SuppressFinalize(this);
        }

        /// <summary>Opens the fixture for one test.</summary>
        /// <returns>The fixture.</returns>
        protected abstract BrokerFixture Open();

        private static BrokerOrderRequest Buy(BrokerSecurity security, decimal quantity, BrokerOrderType type = BrokerOrderType.MarketOnClose) =>
            new(Guid.NewGuid().ToString("N"), security.Id, BrokerSide.Buy, quantity, type);

        private static BrokerOrderRequest Sell(BrokerSecurity security, decimal quantity, BrokerOrderType type = BrokerOrderType.MarketOnClose) =>
            new(Guid.NewGuid().ToString("N"), security.Id, BrokerSide.Sell, quantity, type);

        private void RequireDriven() => Assert.SkipUnless(this.Fixture.IsDriven, "The broker can't be driven by a test.");

        private async Task<BrokerPreview> PreviewOneAsync(BrokerOrderRequest request) =>
            Assert.Single(await this.Broker.PreviewAsync(this.Connection, this.Account, [request], Token));

        private async Task<BrokerPlacement> PreviewAndPlaceAsync(BrokerOrderRequest request)
        {
            var preview = await this.PreviewOneAsync(request);
            Assert.True(preview.IsAccepted, string.Join(" ", preview.Refusals));
            var placement = Assert.Single(await this.Broker.PlaceAsync(this.Connection, this.Account, [preview], Token));
            Assert.True(placement.IsPlaced, placement.Failure?.Reason);
            return placement;
        }

        private async Task<List<BrokerOrder>> OrdersAsync()
        {
            var orders = new List<BrokerOrder>();
            string? pageToken = null;
            do
            {
                var page = await this.Broker.GetOrdersAsync(this.Connection, this.Account, BrokerDateRange.Of(this.Fixture.Today), pageToken, Token);
                orders.AddRange(page.Items);
                pageToken = page.NextPageToken;
            }
            while (pageToken is not null);

            return orders;
        }

        private async Task<BrokerOrder> FindOrderAsync(string orderId) => Assert.Single(await this.OrdersAsync(), o => o.OrderId == orderId);

        private async Task<List<BrokerTransaction>> TransactionsAsync()
        {
            var transactions = new List<BrokerTransaction>();
            string? pageToken = null;
            do
            {
                var page = await this.Broker.GetTransactionsAsync(this.Connection, this.Account, BrokerDateRange.Of(this.Fixture.Today), pageToken, Token);
                transactions.AddRange(page.Items);
                pageToken = page.NextPageToken;
            }
            while (pageToken is not null);

            return transactions;
        }
    }
}
