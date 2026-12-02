// <copyright file="MarketRowDates.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System;
    using System.Collections.Generic;
    using System.Data;
    using System.Linq;

    /// <summary>The date each kind of row is keyed by.</summary>
    internal static class MarketRowDates
    {
        public static IEnumerable<(DateOnly Date, object Item)> Of(MarketRows rows) =>
            (rows.Closes ?? []).Select(item => (item.Date, (object)item))
                .Concat((rows.Dividends ?? []).Select(item => (item.ExDate, (object)item)))
                .Concat((rows.Splits ?? []).Select(item => (item.Date, (object)item)))
                .Concat((rows.Rates ?? []).Select(item => (item.Date, (object)item)))
                .GroupBy(pair => pair.Item1)
                .Select(group => group.Last());
    }
}
