// <copyright file="DayPrices.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Holdings;
    using EffectivePrice = AtlasLedger.Server.Holdings.EffectivePrice;

    /// <summary>
    /// The prices that stand in for a day's closes when a personal index's run is due (pre-registration §12: the ledger reads the
    /// thermostat with the delayed price of each holding standing in for that day's close).  All of them or none: a day some
    /// holding has no price for isn't measured, and the run waits for the same price.
    /// </summary>
    /// <param name="PortfolioId">The portfolio.</param>
    /// <param name="Day">The day.</param>
    /// <param name="Closes">Each ticker's price, as that day's close.</param>
    public sealed record DayPrices(Guid PortfolioId, DateOnly Day, IReadOnlyList<ClosingPriceFact> Closes)
    {
        /// <summary>The day's prices of a personal index.</summary>
        /// <param name="due">Its run.</param>
        /// <param name="members">The index's members.</param>
        /// <param name="reserves">Its reserve asset, when it is a security; empty for cash.</param>
        /// <param name="held">What the pool's accounts hold.</param>
        /// <param name="tickers">The ticker symbols.</param>
        /// <param name="prices">The market prices in the currency, whatever their time.</param>
        /// <returns>The prices; null unless each has one recent enough.</returns>
        public static DayPrices? Of(RunDue due, IReadOnlyList<IndexMember> members, IEnumerable<AssetFact> reserves, IEnumerable<PositionState> held, IEnumerable<SymbolFact> tickers, IEnumerable<EffectivePrice> prices)
        {
            ArgumentNullException.ThrowIfNull(due);
            ArgumentNullException.ThrowIfNull(members);
            ArgumentNullException.ThrowIfNull(reserves);
            ArgumentNullException.ThrowIfNull(held);
            var codes = tickers.GroupBy(symbol => symbol.NodeId).ToDictionary(group => group.Key, group => group.Min(symbol => symbol.Code)!);
            var recent = prices.Where(price => price.AsOf >= due.QuotesSince).ToDictionary(price => price.AssetId);
            var needed = members.ToDictionary(member => member.AssetId, member => member.Code);
            foreach (var assetId in reserves.Where(asset => asset.QuoteCurrency == due.Currency).Select(asset => asset.AssetId)
                .Concat(held.Where(position => position.Quantity != 0m).Select(position => position.AssetId)))
            {
                // A holding without a ticker has no history, so it isn't in the measure.
                if (codes.TryGetValue(assetId, out var code))
                {
                    needed.TryAdd(assetId, code);
                }
            }

            if (needed.Keys.Any(assetId => !recent.ContainsKey(assetId)))
            {
                return null;
            }

            return new DayPrices(
                due.PortfolioId,
                due.Day,
                [.. needed.OrderBy(pair => pair.Key).Select(pair => new ClosingPriceFact(new ClosingPrice { Scheme = SymbolScheme.Ticker, Code = pair.Value, Currency = due.Currency, Date = due.Day, Close = recent[pair.Key].Price, AsOf = recent[pair.Key].AsOf }))]);
        }
    }
}
