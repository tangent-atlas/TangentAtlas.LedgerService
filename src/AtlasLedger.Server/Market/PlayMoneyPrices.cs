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
    /// Play Money's history (<c>currency-design.md</c> §5): it lists every security again in Play Money at the real security's
    /// price, one for one, so whenever a dollar close is published for a ticker that a tenant also lists in Play Money (PMD|SPY
    /// beside USD|SPY), the same close is published in Play Money, for the statistics.  Its latest prices are the Play Money
    /// broker's own quotes, in Play Money, as every broker's are (founder, December 12).
    /// </summary>
    public static class PlayMoneyPrices
    {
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
