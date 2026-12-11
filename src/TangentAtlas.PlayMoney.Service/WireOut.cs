// <copyright file="WireOut.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Service
{
    using System.Linq;
    using TangentAtlas.Brokers;
    using TangentAtlas.PlayMoney.Wire;

    /// <summary>Writes the Brokerage's answers as wire records.</summary>
    public static class WireOut
    {
        /// <summary>Writes limits.</summary>
        /// <param name="limits">The limits.</param>
        /// <returns>The wire record.</returns>
        public static WireLimits Of(BrokerLimits limits) => new(
            limits.OrderTypes.Select(WireNames.Of).ToList(),
            limits.Durations.Select(WireNames.Of).ToList(),
            limits.MaximumOrdersPerRequest,
            limits.MaximumQuotesPerRequest,
            limits.MaximumDateRangeDays,
            limits.RequestsPerMinute,
            WireNames.Of(limits.RateLimitScope),
            limits.MarketTimeZone,
            WireNames.Of(limits.MarketOnCloseCutoff),
            WireNames.Of(limits.MarketClose),
            limits.KeepsClientOrderId,
            limits.PreviewsAtBroker,
            limits.TransactionRevisionDays,
            limits.SettlementCurrency);

        /// <summary>Writes an account.</summary>
        /// <param name="account">The account.</param>
        /// <returns>The wire record.</returns>
        public static WireAccount Of(BrokerAccount account) => new(account.Id.Number, account.Name, account.SettlementCurrency, account.IsMargin, account.MarginLimit);

        /// <summary>Writes an account's state.</summary>
        /// <param name="state">The state.</param>
        /// <returns>The wire record.</returns>
        public static WireAccountState Of(BrokerAccountState state) =>
            new(state.Account.Number, state.AsOf, state.Cash, state.Positions.Select(p => new WirePosition(p.SecurityId, p.Quantity)).ToList());

        /// <summary>Writes a transaction.</summary>
        /// <param name="transaction">The transaction.</param>
        /// <returns>The wire record.</returns>
        public static WireTransaction Of(BrokerTransaction transaction) => new(
            transaction.TransactionId,
            WireNames.Of(transaction.Kind),
            WireNames.Of(transaction.TradeDate),
            transaction.SettlementDate is { } settles ? WireNames.Of(settles) : null,
            transaction.SecurityId,
            transaction.Quantity,
            transaction.Amount,
            transaction.Fees,
            transaction.OrderId,
            transaction.Description,
            transaction.Time);

        /// <summary>Writes an order request.</summary>
        /// <param name="request">The request.</param>
        /// <returns>The wire record.</returns>
        public static WireOrderRequest Of(BrokerOrderRequest request) => new(
            request.ClientOrderId,
            request.SecurityId,
            WireNames.Of(request.Side),
            request.Quantity,
            WireNames.Of(request.Type),
            WireNames.Of(request.Duration),
            request.LimitPrice,
            request.StopPrice);

        /// <summary>Writes a preview.</summary>
        /// <param name="preview">The preview.</param>
        /// <returns>The wire record.</returns>
        public static WirePreview Of(BrokerPreview preview) =>
            new(Of(preview.Request), preview.Refusals, preview.Warnings, preview.EstimatedAmount, preview.EstimatedFees, preview.PreviewId, preview.ExpiresAt);

        /// <summary>Writes a placement.</summary>
        /// <param name="placement">The placement.</param>
        /// <returns>The wire record.</returns>
        public static WirePlacement Of(BrokerPlacement placement) => new(
            placement.ClientOrderId,
            placement.OrderId,
            placement.Failure is { } failure ? new WireError(WireNames.Of(failure.Kind), failure.Reason, null) : null);

        /// <summary>Writes an order.</summary>
        /// <param name="order">The order.</param>
        /// <returns>The wire record.</returns>
        public static WireOrder Of(BrokerOrder order) => new(
            order.OrderId,
            order.ClientOrderId,
            order.SecurityId,
            WireNames.Of(order.Side),
            order.Quantity,
            WireNames.Of(order.Type),
            WireNames.Of(order.Duration),
            WireNames.Of(order.Status),
            order.EnteredAt,
            order.Reason,
            order.Executions.Select(e => new WireExecution(e.ExecutionId, e.Quantity, e.Price, e.Time)).ToList());

        /// <summary>Writes a cancellation.</summary>
        /// <param name="cancellation">The cancellation.</param>
        /// <returns>The wire record.</returns>
        public static WireCancellation Of(BrokerCancellation cancellation) => new(cancellation.OrderId, WireNames.Of(cancellation.Status), cancellation.Reason);

        /// <summary>Writes a security.</summary>
        /// <param name="security">The security.</param>
        /// <returns>The wire record.</returns>
        public static WireSecurity Of(BrokerSecurity security) =>
            new(security.Id, security.Symbol, security.Name, WireNames.Of(security.Kind), security.Exchange, security.Currency);

        /// <summary>Writes a quote.</summary>
        /// <param name="quote">The quote.</param>
        /// <returns>The wire record.</returns>
        public static WireQuote Of(BrokerQuote quote) =>
            new(quote.SecurityId, quote.Last, quote.Close, quote.Bid, quote.Ask, quote.Time, WireNames.Of(quote.Kind));
    }
}
