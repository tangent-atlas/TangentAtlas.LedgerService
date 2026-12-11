// <copyright file="WireMap.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers.PlayMoney
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using TangentAtlas.PlayMoney.Wire;

    /// <summary>
    /// The one place the Play Money Brokerage's words meet ours.  A value it doesn't recognise is never a failure to read the
    /// answer: a transaction of an unknown kind is <see cref="BrokerTransactionKind.Other"/>, a security of an unknown kind is
    /// <see cref="BrokerSecurityKind.Other"/>, and an order in an unknown status is taken as still working, with the Brokerage's word
    /// for it in its reason, so it is asked about again.
    /// </summary>
    public static class WireMap
    {
        /// <summary>Reads limits.</summary>
        /// <param name="wire">The wire record.</param>
        /// <returns>The limits.</returns>
        public static BrokerLimits Of(WireLimits wire)
        {
            ArgumentNullException.ThrowIfNull(wire);
            return new BrokerLimits
            {
                OrderTypes = Known<BrokerOrderType>(wire.OrderTypes),
                Durations = Known<BrokerDuration>(wire.Durations),
                MaximumOrdersPerRequest = wire.MaximumOrdersPerRequest,
                MaximumQuotesPerRequest = wire.MaximumQuotesPerRequest,
                MaximumDateRangeDays = wire.MaximumDateRangeDays,
                RequestsPerMinute = wire.RequestsPerMinute,
                RateLimitScope = WireNames.TryRead<BrokerRateLimitScope>(wire.RateLimitScope, out var scope) ? scope : BrokerRateLimitScope.Unknown,
                MarketTimeZone = wire.MarketTimeZone,
                MarketOnCloseCutoff = TimeOnly.ParseExact(wire.MarketOnCloseCutoff, "HH:mm", CultureInfo.InvariantCulture),
                MarketClose = TimeOnly.ParseExact(wire.MarketClose, "HH:mm", CultureInfo.InvariantCulture),
                KeepsClientOrderId = wire.KeepsClientOrderId,
                PreviewsAtBroker = wire.PreviewsAtBroker,
                TransactionRevisionDays = wire.TransactionRevisionDays,
                SettlementCurrency = wire.SettlementCurrency,
            };
        }

        /// <summary>Reads an account.</summary>
        /// <param name="wire">The wire record.</param>
        /// <returns>The account.</returns>
        public static BrokerAccount Of(WireAccount wire)
        {
            ArgumentNullException.ThrowIfNull(wire);
            return new BrokerAccount(new BrokerAccountId(wire.Number), wire.Name, wire.SettlementCurrency, wire.IsMargin, wire.MarginLimit);
        }

        /// <summary>Reads an account's state.</summary>
        /// <param name="wire">The wire record.</param>
        /// <returns>The state.</returns>
        public static BrokerAccountState Of(WireAccountState wire)
        {
            ArgumentNullException.ThrowIfNull(wire);
            return new BrokerAccountState(new BrokerAccountId(wire.Number), wire.AsOf, wire.Cash, wire.Positions.Select(p => new BrokerPosition(p.SecurityId, p.Quantity)).ToList());
        }

        /// <summary>Reads a transaction.</summary>
        /// <param name="wire">The wire record.</param>
        /// <returns>The transaction.</returns>
        public static BrokerTransaction Of(WireTransaction wire)
        {
            ArgumentNullException.ThrowIfNull(wire);
            var kind = WireNames.TryRead<BrokerTransactionKind>(wire.Kind, out var known) ? known : BrokerTransactionKind.Other;
            var description = kind == BrokerTransactionKind.Other && !string.Equals(wire.Kind, "other", StringComparison.OrdinalIgnoreCase) ? $"{wire.Kind}: {wire.Description}" : wire.Description;
            return new BrokerTransaction(
                wire.TransactionId,
                kind,
                Day(wire.TradeDate),
                wire.SettlementDate is null ? null : Day(wire.SettlementDate),
                wire.SecurityId,
                wire.Quantity,
                wire.Amount,
                wire.Fees,
                wire.OrderId,
                description,
                wire.Time);
        }

        /// <summary>Writes an order request.</summary>
        /// <param name="request">The request.</param>
        /// <returns>The wire record.</returns>
        public static WireOrderRequest Of(BrokerOrderRequest request)
        {
            ArgumentNullException.ThrowIfNull(request);
            return new WireOrderRequest(request.ClientOrderId, request.SecurityId, WireNames.Of(request.Side), request.Quantity, WireNames.Of(request.Type), WireNames.Of(request.Duration), request.LimitPrice, request.StopPrice);
        }

        /// <summary>Reads an order request echoed back.</summary>
        /// <param name="wire">The wire record.</param>
        /// <returns>The request.</returns>
        public static BrokerOrderRequest Of(WireOrderRequest wire)
        {
            ArgumentNullException.ThrowIfNull(wire);
            return new BrokerOrderRequest(wire.ClientOrderId, wire.SecurityId, Read<BrokerSide>(wire.Side), wire.Quantity, Read<BrokerOrderType>(wire.Type), Read<BrokerDuration>(wire.Duration), wire.LimitPrice, wire.StopPrice);
        }

        /// <summary>Reads a preview.</summary>
        /// <param name="wire">The wire record.</param>
        /// <returns>The preview.</returns>
        public static BrokerPreview Of(WirePreview wire)
        {
            ArgumentNullException.ThrowIfNull(wire);
            return new BrokerPreview(Of(wire.Request), wire.Refusals, wire.Warnings, wire.EstimatedAmount, wire.EstimatedFees, wire.PreviewId, wire.ExpiresAt);
        }

        /// <summary>Writes a preview to be placed.</summary>
        /// <param name="preview">The preview.</param>
        /// <returns>The wire record.</returns>
        public static WirePreview Of(BrokerPreview preview)
        {
            ArgumentNullException.ThrowIfNull(preview);
            return new WirePreview(Of(preview.Request), preview.Refusals, preview.Warnings, preview.EstimatedAmount, preview.EstimatedFees, preview.PreviewId, preview.ExpiresAt);
        }

        /// <summary>Reads a placement.</summary>
        /// <param name="wire">The wire record.</param>
        /// <returns>The placement.</returns>
        public static BrokerPlacement Of(WirePlacement wire)
        {
            ArgumentNullException.ThrowIfNull(wire);
            BrokerFailure? failure = null;
            if (wire.Error is { } error)
            {
                failure = new BrokerFailure(WireNames.TryRead<BrokerFailureKind>(error.Kind, out var kind) ? kind : BrokerFailureKind.Refused, error.Reason);
            }

            return new BrokerPlacement(wire.ClientOrderId, wire.OrderId, failure);
        }

        /// <summary>Reads an order.</summary>
        /// <param name="wire">The wire record.</param>
        /// <returns>The order.</returns>
        public static BrokerOrder Of(WireOrder wire)
        {
            ArgumentNullException.ThrowIfNull(wire);
            var known = WireNames.TryRead<BrokerOrderStatus>(wire.Status, out var status);
            return new BrokerOrder(
                wire.OrderId,
                wire.ClientOrderId,
                wire.SecurityId,
                Read<BrokerSide>(wire.Side),
                wire.Quantity,
                Read<BrokerOrderType>(wire.Type),
                Read<BrokerDuration>(wire.Duration),
                known ? status : BrokerOrderStatus.Working,
                wire.EnteredAt,
                known ? wire.Reason : $"The Brokerage reports the status \"{wire.Status}\". {wire.Reason}".Trim(),
                wire.Executions.Select(e => new BrokerExecution(e.ExecutionId, e.Quantity, e.Price, e.Time)).ToList());
        }

        /// <summary>Reads a cancellation.</summary>
        /// <param name="wire">The wire record.</param>
        /// <returns>The cancellation.</returns>
        public static BrokerCancellation Of(WireCancellation wire)
        {
            ArgumentNullException.ThrowIfNull(wire);
            return new BrokerCancellation(wire.OrderId, WireNames.TryRead<BrokerOrderStatus>(wire.Status, out var status) ? status : BrokerOrderStatus.Working, wire.Reason);
        }

        /// <summary>Reads a security.</summary>
        /// <param name="wire">The wire record.</param>
        /// <returns>The security.</returns>
        public static BrokerSecurity Of(WireSecurity wire)
        {
            ArgumentNullException.ThrowIfNull(wire);
            return new BrokerSecurity(wire.Id, wire.Symbol, wire.Name, WireNames.TryRead<BrokerSecurityKind>(wire.Kind, out var kind) ? kind : BrokerSecurityKind.Other, wire.Exchange, wire.Currency);
        }

        /// <summary>Reads a quote.</summary>
        /// <param name="wire">The wire record.</param>
        /// <returns>The quote.</returns>
        public static BrokerQuote Of(WireQuote wire)
        {
            ArgumentNullException.ThrowIfNull(wire);
            return new BrokerQuote(wire.SecurityId, wire.Last, wire.Close, wire.Bid, wire.Ask, wire.Time, WireNames.TryRead<BrokerQuoteKind>(wire.Kind, out var kind) ? kind : BrokerQuoteKind.Delayed);
        }

        private static HashSet<T> Known<T>(IEnumerable<string> names)
            where T : struct, Enum
        {
            var known = new HashSet<T>();
            foreach (var name in names)
            {
                if (WireNames.TryRead<T>(name, out var value))
                {
                    known.Add(value);
                }
            }

            return known;
        }

        private static T Read<T>(string text)
            where T : struct, Enum => WireNames.TryRead<T>(text, out var value)
                ? value
                : throw new BrokerException(new BrokerFailure(BrokerFailureKind.Unknown, $"The Brokerage sent \"{text}\", which is not a {typeof(T).Name} this adapter knows."));

        private static DateOnly Day(string text) => DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);
    }
}
