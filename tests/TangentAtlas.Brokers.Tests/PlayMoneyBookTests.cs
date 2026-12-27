// <copyright file="PlayMoneyBookTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers.Tests
{
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using TangentAtlas.PlayMoney;
    using Xunit;

    /// <summary>What only the Play Money Brokerage does: its own extras and settings.</summary>
    public sealed class PlayMoneyBookTests
    {
        private static CancellationToken Token => TestContext.Current.CancellationToken;

        /// <summary>A movement whose key is longer than the books keep is refused before anything moves: taken, it could never be saved.</summary>
        /// <returns>A task that completes when the test is done.</returns>
        [Fact]
        public async Task AMovementWhoseKeyIsTooLongToKeepIsRefused()
        {
            var fixture = new PlayMoneyFixture();
            var token = TestContext.Current.CancellationToken;
            var longest = new string('k', PlayMoneyBook.MaximumRequestKeyLength);
            var shares = await Assert.ThrowsAsync<BrokerException>(() => fixture.Book.MoveSharesAsync(fixture.Connection, fixture.Account, longest + "k", fixture.Held.Id, 1, token));
            var cash = await Assert.ThrowsAsync<BrokerException>(() => fixture.Book.MoveCashAsync(fixture.Connection, fixture.Account, longest + "k", 1, token));
            Assert.Equal((BrokerFailureKind.Refused, BrokerFailureKind.Refused), (shares.Kind, cash.Kind));
            Assert.Equal(1, (await fixture.Book.MoveSharesAsync(fixture.Connection, fixture.Account, longest, fixture.Held.Id, 1, token)).Quantity);
        }

        [Fact]
        public async Task RepeatingAMovementChangesNothing()
        {
            var fixture = new PlayMoneyFixture();

            var first = await fixture.Book.MoveCashAsync(fixture.Connection, fixture.Account, "top-up", 500m, Token);
            var again = await fixture.Book.MoveCashAsync(fixture.Connection, fixture.Account, "top-up", 500m, Token);
            var state = await fixture.Book.GetAccountStateAsync(fixture.Connection, fixture.Account, Token);

            Assert.Equal(first.TransactionId, again.TransactionId);
            Assert.Equal(fixture.StartingCash + 500m, state.Cash);
        }

        [Fact]
        public async Task MovementsAskedTogetherAreAllMadeOrNone()
        {
            var fixture = new PlayMoneyFixture();
            var before = await fixture.Book.GetAccountStateAsync(fixture.Connection, fixture.Account, Token);
            BrokerTransfer[] withAFraction = [new("a", fixture.Held.Id, 5m), new("b", null, 100m), new("c", fixture.Other.Id, 200.5m)];

            var refusal = await Assert.ThrowsAsync<BrokerException>(() => fixture.Book.MoveAsync(fixture.Connection, fixture.Account, withAFraction, Token));
            var after = await fixture.Book.GetAccountStateAsync(fixture.Connection, fixture.Account, Token);

            Assert.Equal((BrokerFailureKind.Refused, before.Cash), (refusal.Kind, after.Cash));
            Assert.Contains(fixture.Other.Symbol, refusal.Message, System.StringComparison.Ordinal);
            Assert.Equal(before.Positions, after.Positions);

            // Put right and asked again, each is made once, however often it is asked.
            BrokerTransfer[] whole = [.. withAFraction[..2], new("c", fixture.Other.Id, 200m)];
            var made = await fixture.Book.MoveAsync(fixture.Connection, fixture.Account, whole, Token);
            var again = await fixture.Book.MoveAsync(fixture.Connection, fixture.Account, whole, Token);
            var state = await fixture.Book.GetAccountStateAsync(fixture.Connection, fixture.Account, Token);

            Assert.Equal(made.Select(transaction => transaction.TransactionId), again.Select(transaction => transaction.TransactionId));
            Assert.Equal((before.Cash + 100m, fixture.StartingShares + 5m, 200m), (state.Cash, state.Positions.Single(position => position.SecurityId == fixture.Held.Id).Quantity, state.Positions.Single(position => position.SecurityId == fixture.Other.Id).Quantity));

            // Together, they can't take out more than is there.
            await Assert.ThrowsAsync<BrokerException>(() => fixture.Book.MoveAsync(fixture.Connection, fixture.Account, [new("d", null, -state.Cash), new("e", null, -1m)], Token));
            Assert.Equal(state.Cash, (await fixture.Book.GetAccountStateAsync(fixture.Connection, fixture.Account, Token)).Cash);
        }

        [Fact]
        public async Task APurchaseMaySpendTheSameDaysSaleProceeds()
        {
            var fixture = new PlayMoneyFixture();

            var previews = await PreviewSellAllThenBuyAsync(fixture);

            Assert.All(previews, p => Assert.True(p.IsAccepted, string.Join(" ", p.Refusals)));
        }

        [Fact]
        public async Task TheStrictSettingRefusesSpendingTheSameDaysSaleProceeds()
        {
            var fixture = new PlayMoneyFixture(new PlayMoneyOptions { SpendSameDayProceeds = false });

            var previews = await PreviewSellAllThenBuyAsync(fixture);

            Assert.True(previews[0].IsAccepted);
            Assert.False(previews[1].IsAccepted);
        }

        [Fact]
        public async Task ACashAccountsPurchaseTheCloseMadeDearerIsRejected()
        {
            var fixture = new PlayMoneyFixture();

            // All 10,000 of the cash, at 50 a share; the close is at 51.
            var order = await BuyAtTheCloseAsync(fixture, 200m, closingPrice: 51m);
            var state = await fixture.Book.GetAccountStateAsync(fixture.Connection, fixture.Account, Token);

            Assert.Equal(BrokerOrderStatus.Rejected, order.Status);
            Assert.Contains("10200.00, but 10000.00 is available", order.Reason, System.StringComparison.Ordinal);
            Assert.Equal(fixture.StartingCash, state.Cash);
            Assert.DoesNotContain(state.Positions, p => p.SecurityId == fixture.Other.Id);
        }

        [Fact]
        public async Task PurchasesFillInTheOrderTheyArriveAndOnlyThoseTheCashCantCoverAreRejected()
        {
            // The ledger sends its purchases largest first (founder, December 17).  10,000 in cash: 120 BBB at 50 (6,000) and
            // then 38 AAA at 100 (3,800) fit when sent; BBB closes at 52, so the first costs 6,240 and the second no longer fits.
            var fixture = new PlayMoneyFixture();
            var larger = new BrokerOrderRequest("larger", fixture.Other.Id, BrokerSide.Buy, 120m, BrokerOrderType.MarketOnClose);
            var smaller = new BrokerOrderRequest("smaller", fixture.Held.Id, BrokerSide.Buy, 38m, BrokerOrderType.MarketOnClose);
            var placed = new System.Collections.Generic.List<string>();
            foreach (var request in new[] { larger, smaller })
            {
                var previews = await fixture.Book.PreviewAsync(fixture.Connection, fixture.Account, [request], Token);
                Assert.True(previews.Single().IsAccepted, string.Join(" ", previews.Single().Refusals));
                placed.Add((await fixture.Book.PlaceAsync(fixture.Connection, fixture.Account, previews, Token)).Single().OrderId!);
            }

            fixture.Book.SetPrice(fixture.Other.Id, 52m);
            fixture.Book.CloseTheDay();
            var orders = (await fixture.Book.GetOrdersAsync(fixture.Connection, fixture.Account, BrokerDateRange.Of(fixture.Today), null, Token)).Items;

            Assert.Equal(BrokerOrderStatus.Filled, orders.Single(o => o.OrderId == placed[0]).Status);
            Assert.Equal(BrokerOrderStatus.Rejected, orders.Single(o => o.OrderId == placed[1]).Status);
            Assert.Equal(fixture.StartingCash - 6_240m, (await fixture.Book.GetAccountStateAsync(fixture.Connection, fixture.Account, Token)).Cash);
        }

        [Fact]
        public async Task AMarginAccountBorrowsUpToItsLimitAndNoFurther()
        {
            var fixture = new PlayMoneyFixture();
            var account = await fixture.Book.SetMarginAsync(fixture.Connection, fixture.Account, isMargin: true, marginLimit: 1_000m, Token);

            var order = await BuyAtTheCloseAsync(fixture, 200m, closingPrice: 51m);
            var state = await fixture.Book.GetAccountStateAsync(fixture.Connection, fixture.Account, Token);
            var withdrawal = await Assert.ThrowsAsync<BrokerException>(() => fixture.Book.MoveCashAsync(fixture.Connection, fixture.Account, "too-much", -801m, Token));
            var lowering = await Assert.ThrowsAsync<BrokerException>(() => fixture.Book.SetMarginAsync(fixture.Connection, fixture.Account, isMargin: true, marginLimit: 100m, Token));

            Assert.True(account.IsMargin);
            Assert.Equal(BrokerOrderStatus.Filled, order.Status);
            Assert.Equal(-200m, state.Cash);
            Assert.Equal(BrokerFailureKind.Refused, withdrawal.Kind);
            Assert.Equal(BrokerFailureKind.Refused, lowering.Kind);
        }

        [Fact]
        public async Task AMarginAccountsPurchaseBeyondItsLimitIsRejected()
        {
            var fixture = new PlayMoneyFixture();
            await fixture.Book.SetMarginAsync(fixture.Connection, fixture.Account, isMargin: true, marginLimit: 100m, Token);

            var order = await BuyAtTheCloseAsync(fixture, 200m, closingPrice: 51m);

            Assert.Equal(BrokerOrderStatus.Rejected, order.Status);
            Assert.Contains("with the margin limit", order.Reason, System.StringComparison.Ordinal);
        }

        [Fact]
        public async Task TheMarginLimitCountsWhenAnOrderIsPreviewed()
        {
            var fixture = new PlayMoneyFixture();
            var buy = new BrokerOrderRequest("buy", fixture.Other.Id, BrokerSide.Buy, 290m, BrokerOrderType.MarketOnClose);

            var asCash = await fixture.Book.PreviewAsync(fixture.Connection, fixture.Account, [buy], Token);
            await fixture.Book.SetMarginAsync(fixture.Connection, fixture.Account, isMargin: true, marginLimit: 5_000m, Token);
            var asMargin = await fixture.Book.PreviewAsync(fixture.Connection, fixture.Account, [buy], Token);

            Assert.False(asCash.Single().IsAccepted);
            Assert.True(asMargin.Single().IsAccepted, string.Join(" ", asMargin.Single().Refusals));
        }

        [Fact]
        public async Task ACashAccountHasNoMarginLimit()
        {
            var fixture = new PlayMoneyFixture();

            var withLimit = await Assert.ThrowsAsync<BrokerException>(() => fixture.Book.SetMarginAsync(fixture.Connection, fixture.Account, isMargin: false, marginLimit: 100m, Token));
            var negative = await Assert.ThrowsAsync<BrokerException>(() => fixture.Book.SetMarginAsync(fixture.Connection, fixture.Account, isMargin: true, marginLimit: -1m, Token));

            Assert.Equal(BrokerFailureKind.Refused, withLimit.Kind);
            Assert.Equal(BrokerFailureKind.Refused, negative.Kind);
        }

        [Fact]
        public async Task AnAccountNumberBelongsToOneCustomer()
        {
            var fixture = new PlayMoneyFixture();

            var refusal = await Assert.ThrowsAsync<BrokerException>(() => fixture.Book.OpenAccountAsync(fixture.StrangerConnection!, fixture.Account, "Mine", Token));

            Assert.Equal(BrokerFailureKind.Refused, refusal.Kind);
        }

        [Fact]
        public async Task ADelayedPriceCarriesTheMarketsTimeAndAnOlderOneNeverReplacesIt()
        {
            var fixture = new PlayMoneyFixture();
            fixture.SetTime(new System.TimeOnly(11, 0));
            var asOf = fixture.Clock.GetUtcNow().AddMinutes(-15);

            fixture.Book.SetPrices([new(fixture.Held.Id, 101m)], asOf);
            fixture.Book.SetPrices([new(fixture.Held.Id, 99m)], asOf.AddMinutes(-1));
            var quote = Assert.Single(await fixture.Book.GetQuotesAsync(fixture.Connection, [fixture.Held.Id], Token));

            Assert.Equal((101m, asOf, BrokerQuoteKind.Delayed), (quote.Last, quote.Time, quote.Kind));
        }

        [Fact]
        public async Task OrdersAreTakenUntilFiveMinutesPastTheCloseAndOnlyAtTheClose()
        {
            // Founder, December 16: the window slides with the prices' delay, and every order fills at the official close.
            var fixture = new PlayMoneyFixture();
            fixture.SetTime(new System.TimeOnly(16, 4, 59));
            var last = await PreviewAsync(fixture, BrokerOrderType.MarketOnClose);
            var market = await PreviewAsync(fixture, BrokerOrderType.Market);
            fixture.SetTime(new System.TimeOnly(16, 5));
            var late = await PreviewAsync(fixture, BrokerOrderType.MarketOnClose);

            Assert.True(last.IsAccepted, string.Join(" ", last.Refusals));
            Assert.False(market.IsAccepted);
            Assert.Contains("until 4:05 PM", Assert.Single(late.Refusals), System.StringComparison.Ordinal);
        }

        [Fact]
        public async Task OnAnEarlyCloseTheWholeDayEndsThreeHoursEarlier()
        {
            var fixture = new PlayMoneyFixture(new PlayMoneyOptions { EarlyCloses = [new System.DateOnly(2026, 12, 8)] });
            fixture.SetTime(new System.TimeOnly(13, 4));
            var last = await PreviewAsync(fixture, BrokerOrderType.MarketOnClose);
            fixture.SetTime(new System.TimeOnly(13, 5));
            var late = await PreviewAsync(fixture, BrokerOrderType.MarketOnClose);
            fixture.SetTime(new System.TimeOnly(13, 15, 59));
            var lastMinute = (fixture.Book.PricesMove, fixture.Book.HasEnded(fixture.Today));
            fixture.SetTime(new System.TimeOnly(13, 16));
            var over = (fixture.Book.PricesMove, fixture.Book.HasEnded(fixture.Today));
            fixture.SetTime(new System.TimeOnly(13, 59));
            var beforeSettling = fixture.Book.IsSettling(fixture.Today);
            fixture.SetTime(new System.TimeOnly(14, 0));
            var settling = fixture.Book.IsSettling(fixture.Today);

            Assert.True(last.IsAccepted, string.Join(" ", last.Refusals));
            Assert.Contains("until 1:05 PM", Assert.Single(late.Refusals), System.StringComparison.Ordinal);
            Assert.Equal((true, false), lastMinute);
            Assert.Equal((false, true), over);
            Assert.Equal((false, true), (beforeSettling, settling));   // 2:00, not 5:00
        }

        private static async Task<BrokerPreview> PreviewAsync(PlayMoneyFixture fixture, BrokerOrderType type) =>
            (await fixture.Book.PreviewAsync(fixture.Connection, fixture.Account, [new BrokerOrderRequest("buy", fixture.Other.Id, BrokerSide.Buy, 1m, type)], Token)).Single();

        private static async Task<BrokerOrder> BuyAtTheCloseAsync(PlayMoneyFixture fixture, decimal quantity, decimal closingPrice)
        {
            var previews = await fixture.Book.PreviewAsync(fixture.Connection, fixture.Account, [new BrokerOrderRequest("buy", fixture.Other.Id, BrokerSide.Buy, quantity, BrokerOrderType.MarketOnClose)], Token);
            Assert.True(previews.Single().IsAccepted, string.Join(" ", previews.Single().Refusals));
            var placed = await fixture.Book.PlaceAsync(fixture.Connection, fixture.Account, previews, Token);
            fixture.Book.SetPrice(fixture.Other.Id, closingPrice);
            fixture.Book.CloseTheDay();
            var orders = await fixture.Book.GetOrdersAsync(fixture.Connection, fixture.Account, BrokerDateRange.Of(fixture.Today), null, Token);
            return orders.Items.Single(o => o.OrderId == placed.Single().OrderId);
        }

        private static async Task<System.Collections.Generic.IReadOnlyList<BrokerPreview>> PreviewSellAllThenBuyAsync(PlayMoneyFixture fixture)
        {
            // Sell all 100 AAA (about 10,000) and buy 300 BBB (about 15,000) with 10,000 in cash.
            var sell = new BrokerOrderRequest("sell", fixture.Held.Id, BrokerSide.Sell, fixture.StartingShares, BrokerOrderType.MarketOnClose);
            var buy = new BrokerOrderRequest("buy", fixture.Other.Id, BrokerSide.Buy, 300m, BrokerOrderType.MarketOnClose);
            var previews = await fixture.Book.PreviewAsync(fixture.Connection, fixture.Account, [sell, buy], Token);
            Assert.Equal(2, previews.Count(p => p.Request.ClientOrderId is "sell" or "buy"));
            return previews;
        }
    }
}
