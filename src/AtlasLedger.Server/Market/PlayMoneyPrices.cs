// <copyright file="PlayMoneyPrices.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;

    /// <summary>
    /// The Play Money broker's quotes (<c>currency-design.md</c> §5): it lists every security again in Play Money and quotes
    /// it at the real security's price, one for one.  Whenever a dollar price or close is published for a ticker that a tenant
    /// also lists in Play Money (PMD|SPY beside USD|SPY), the same number is published in Play Money.  The only place Play
    /// Money is treated differently, and it is the broker's market, not the ledger's rules.
    /// </summary>
    public static class PlayMoneyPrices
    {
        /// <summary>Publishes a price, and its Play Money mirror when the tenant lists the ticker in Play Money.</summary>
        /// <param name="partition">The tenant.</param>
        /// <param name="price">The price.</param>
        public static void Publish(LedgerPartition partition, Price price)
        {
            ArgumentNullException.ThrowIfNull(partition);
            ArgumentNullException.ThrowIfNull(price);
            partition.PublishPrice(price);
            if (MirrorOf(partition, price.Scheme, price.Code, price.Currency) is { } mirror)
            {
                partition.PublishPrice(new Price { Scheme = price.Scheme, Code = price.Code, Currency = mirror, Last = price.Last, AsOf = price.AsOf });
            }
        }

        /// <summary>Publishes a close, and its Play Money mirror when the tenant lists the ticker in Play Money.</summary>
        /// <param name="partition">The tenant.</param>
        /// <param name="close">The close.</param>
        public static void Publish(LedgerPartition partition, ClosingPrice close)
        {
            ArgumentNullException.ThrowIfNull(partition);
            ArgumentNullException.ThrowIfNull(close);
            partition.PublishClosingPrice(close);
            if (MirrorOf(partition, close.Scheme, close.Code, close.Currency) is { } mirror)
            {
                partition.PublishClosingPrice(new ClosingPrice { Scheme = close.Scheme, Code = close.Code, Currency = mirror, Date = close.Date, Close = close.Close, AsOf = close.AsOf });
            }
        }

        /// <summary>Whether a close's Play Money mirror is due but not yet published (a Play Money listing added since).</summary>
        /// <param name="partition">The tenant.</param>
        /// <param name="scheme">The symbol's scheme.</param>
        /// <param name="code">Its code.</param>
        /// <param name="currency">The close's currency.</param>
        /// <param name="date">Its date.</param>
        /// <returns>True when it is missing.</returns>
        public static bool IsMirrorMissing(LedgerPartition partition, string scheme, string code, string currency, DateOnly date)
        {
            ArgumentNullException.ThrowIfNull(partition);
            return MirrorOf(partition, scheme, code, currency) is { } mirror && partition.FindClosingPrice(scheme, code, mirror, date) is null;
        }

        /// <summary>The currency a price in <paramref name="currency"/> is mirrored into for this tenant, if it lists the ticker there.</summary>
        private static string? MirrorOf(LedgerPartition partition, string scheme, string code, string currency) =>
            string.Equals(currency, PlayMoneyMarket.Mirrors, StringComparison.Ordinal)
            && partition.FindSymbol(scheme, code, CurrencyCode.PlayMoney) is not null
                ? CurrencyCode.PlayMoney
                : null;
    }
}
