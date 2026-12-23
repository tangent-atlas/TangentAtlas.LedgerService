// <copyright file="Targets.cs" company="Tangent Atlas">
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

    /// <summary>
    /// A pool's targets in one currency (state-machine design §3.3): every line's fraction, times the thermostat's share for
    /// a personal index; a zero for each security held that the model doesn't name, a restricted one included; and the reserve
    /// asset's remainder.  The settlement asset never has a target: it is what the pairs leave.
    /// </summary>
    public static class Targets
    {
        /// <summary>The targets.</summary>
        /// <param name="trading">The currency's trading account.</param>
        /// <param name="band">The model's band.</param>
        /// <param name="lines">The model's lines in every currency (a personal index's from its members).</param>
        /// <param name="share">The thermostat's share; 1 without a thermostat.</param>
        /// <param name="held">The securities the pool holds, by asset.</param>
        /// <param name="assets">The assets, by ID.</param>
        /// <param name="isRestricted">Whether an asset is restricted for the portfolio.</param>
        /// <param name="reserveAssetId">The portfolio's reserve asset.</param>
        /// <param name="cushion">The move to the close the trades are sized for; null for the band.</param>
        /// <returns>The targets; null when the model names nothing in the currency, so it is left alone.</returns>
        public static TargetSet? For(
            TradingAccount trading,
            decimal band,
            IEnumerable<ModelLine> lines,
            decimal share,
            IEnumerable<Guid> held,
            IReadOnlyDictionary<Guid, AssetFact> assets,
            Func<Guid, bool> isRestricted,
            Guid? reserveAssetId,
            decimal? cushion = null)
        {
            ArgumentNullException.ThrowIfNull(trading);
            ArgumentNullException.ThrowIfNull(lines);
            ArgumentNullException.ThrowIfNull(held);
            ArgumentNullException.ThrowIfNull(assets);
            ArgumentNullException.ThrowIfNull(isRestricted);
            var named = lines.Where(line => line.Currency == trading.Currency).ToArray();
            if (named.Length == 0)
            {
                return null;
            }

            var targets = new Dictionary<Guid, TargetWeight>();
            var cash = 0m;
            foreach (var line in named)
            {
                if (line.IsCash)
                {
                    cash += line.Fraction ?? 0m;
                }
                else if (line.Fraction is { } fraction && line.AssetId != reserveAssetId)
                {
                    targets[line.AssetId] = new TargetWeight(trading.PortfolioId, line.AssetId, trading.Currency, isRestricted(line.AssetId) ? 0m : fraction * share, band, false, cushion);
                }
            }

            var namedIds = named.Select(line => line.AssetId).ToHashSet();
            foreach (var assetId in held)
            {
                if (!namedIds.Contains(assetId) && assetId != reserveAssetId && assets.TryGetValue(assetId, out var asset) && asset.AssetType != AssetType.Cash && asset.QuoteCurrency == trading.Currency)
                {
                    targets[assetId] = new TargetWeight(trading.PortfolioId, assetId, trading.Currency, 0m, band, false, cushion);
                }
            }

            if (reserveAssetId is { } reserveId && reserveId != trading.SettlementAssetId && assets.TryGetValue(reserveId, out var reserve) && reserve.AssetType != AssetType.Cash && reserve.QuoteCurrency == trading.Currency)
            {
                var remainder = isRestricted(reserveId) ? 0m : Math.Max(0m, 1m - targets.Values.Sum(target => target.Fraction) - cash);
                targets[reserveId] = new TargetWeight(trading.PortfolioId, reserveId, trading.Currency, remainder, band, true, cushion);
            }

            return new TargetSet(trading.PortfolioId, trading.Currency, [.. targets.Values.OrderBy(target => target.AssetId)]);
        }
    }
}
