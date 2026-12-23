// <copyright file="IndexModelWeights.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model.Primary;

    /// <summary>
    /// A personal index writes its model (founder, December 11, 2026): the weights it holds are ordinary Weight rows, saved
    /// like a fixed-weights model's, and the trading rules read them and nothing else.  Each company's row is its weight among
    /// the members times the thermostat's share in stocks, a share of the whole portfolio; a restricted company is an
    /// explicit zero; the reserve asset's row is the rest, so the rows sum to one.  The rows are rewritten only when the
    /// members or their weights change (a commit, a restriction, the quarterly rebalance) or the thermostat moves past its
    /// band at the run, on the day's own prices (<see cref="CanMove"/>); inside the band they stay as written.  While the thermostat has no share the model holds no rows, so nothing
    /// trades.
    /// </summary>
    public static class IndexModelWeights
    {
        /// <summary>How far a stored row may sit from the one its members call for and still be the same (rounding).</summary>
        private const decimal Tolerance = 0.000002m;

        /// <summary>The places a weight is stored to (the model's rate type).</summary>
        private const int Places = 6;

        /// <summary>The rows the model should hold, or null when the stored rows are already right.</summary>
        /// <param name="modelId">The model.</param>
        /// <param name="members">The index's members, with their weights among themselves.</param>
        /// <param name="share">The thermostat's decision for the members' currency.</param>
        /// <param name="stored">The model's Weight rows now.</param>
        /// <param name="restricted">Assets restricted for the portfolio, in the members' currency, that aren't members.</param>
        /// <param name="reserveAssetId">The portfolio's reserve asset.</param>
        /// <param name="canMove">Whether the thermostat may move the rows now (<see cref="CanMove"/>).</param>
        /// <returns>The rows; empty to hold none; null to change nothing.</returns>
        public static IReadOnlyList<Weight>? Wanted(Guid modelId, IReadOnlyList<IndexMember> members, InvestedShare share, IEnumerable<WeightFact> stored, IEnumerable<Guid> restricted, Guid? reserveAssetId, bool canMove = true)
        {
            ArgumentNullException.ThrowIfNull(members);
            ArgumentNullException.ThrowIfNull(share);
            ArgumentNullException.ThrowIfNull(stored);
            ArgumentNullException.ThrowIfNull(restricted);
            var rows = stored.ToDictionary(row => row.AssetId, row => row.Fraction);
            if (share.Share is not { } decided || members.Count == 0)
            {
                return rows.Count == 0 ? null : [];
            }

            var zeros = restricted.Where(assetId => assetId != reserveAssetId && members.All(member => member.AssetId != assetId)).Distinct().OrderBy(assetId => assetId).ToArray();
            var reserve = reserveAssetId is { } id && members.All(member => member.AssetId != id) ? reserveAssetId : null;

            // The share the rows were written at.  The same members at the same weights: keep them, unless the thermostat has
            // moved past its band (its decision is then the measure itself, and every holding trades to it).
            if (members.All(member => rows.TryGetValue(member.AssetId, out var fraction) && fraction is not null))
            {
                var written = members.Sum(member => rows[member.AssetId]!.Value);
                Weight[] same = Rows(modelId, members, written, zeros, reserve);
                var pastBand = canMove && share.TradeAll && share.Measured == decided && Math.Abs(written - decided) > Tolerance;
                if (!pastBand && SameAs(same, rows, Tolerance, reserve))
                {
                    return null;
                }
            }

            var wanted = Rows(modelId, members, decided, zeros, reserve);
            return SameAs(wanted, rows, 0m, reserve) ? null : wanted;
        }

        /// <summary>
        /// Whether the thermostat may move the rows: at the run, once it has measured the day's own prices (pre-registration §12).
        /// The evening's closes don't move them: the day has been decided, and the next is decided on its own prices.  Settings
        /// saved since the rows were written (a new target) show at once, though never between the day's run and its closes,
        /// when the measure is still the day before's.
        /// </summary>
        /// <param name="share">The thermostat's decision.</param>
        /// <param name="due">The portfolio's run, if it is due.</param>
        /// <param name="ran">The day of its last run, if any.</param>
        /// <param name="isNewlySaved">Whether the index's settings were saved after its rows.</param>
        /// <returns>True when it may.</returns>
        public static bool CanMove(InvestedShare share, RunDue? due, DateOnly? ran, bool isNewlySaved)
        {
            ArgumentNullException.ThrowIfNull(share);

            // Nothing was measured for a target of zero: it needs no prices.
            return share.Through is not { } through || (due is not null ? through >= due.Day : isNewlySaved && !(through < ran));
        }

        /// <summary>Writes the rows in the cycle's transaction, and the model's rebalance day when it holds any.</summary>
        /// <param name="transaction">The cycle's transaction.</param>
        /// <param name="model">The model.</param>
        /// <param name="wanted">The rows it should hold.</param>
        /// <param name="stored">Its rows now.</param>
        /// <param name="rebalanceDay">The day every holding is traded to them.</param>
        public static void Write(LedgerTransaction transaction, ModelFact model, IReadOnlyList<Weight> wanted, IEnumerable<WeightFact> stored, DateOnly rebalanceDay)
        {
            ArgumentNullException.ThrowIfNull(model);
            ArgumentNullException.ThrowIfNull(wanted);
            ArgumentNullException.ThrowIfNull(stored);
            var existing = stored.ToDictionary(row => row.AssetId);
            var keep = wanted.Select(row => row.AssetId).ToHashSet();
            foreach (var row in existing.Values.Where(row => !keep.Contains(row.AssetId)).OrderBy(row => row.AssetId))
            {
                transaction.DeleteWeight(row.ModelId, row.AssetId, row.RowVersion);
            }

            foreach (var row in wanted)
            {
                if (!existing.TryGetValue(row.AssetId, out var current))
                {
                    transaction.InsertWeight(new Weight { ModelId = row.ModelId, AssetId = row.AssetId, Fraction = row.Fraction });
                }
                else if (current.Fraction != row.Fraction)
                {
                    transaction.UpdateWeight(new Weight { ModelId = row.ModelId, AssetId = row.AssetId, Fraction = row.Fraction, RowVersion = current.RowVersion });
                }
            }

            if (wanted.Count > 0)
            {
                // Every holding is traded to its new weight that day, whatever its band.
                transaction.UpdateModel(new Model
                {
                    ModelId = model.ModelId,
                    Band = model.Band,
                    CashAmount = model.CashAmount,
                    CashRule = model.CashRule,
                    ModelKind = model.ModelKind,
                    Name = model.Name,
                    RebalanceDay = rebalanceDay,
                    RowVersion = model.RowVersion,
                });
            }
        }

        private static Weight[] Rows(Guid modelId, IReadOnlyList<IndexMember> members, decimal share, IReadOnlyList<Guid> zeros, Guid? reserve)
        {
            var rows = members
                .OrderBy(member => member.AssetId)
                .Select(member => new Weight { ModelId = modelId, AssetId = member.AssetId, Fraction = Math.Round(member.Weight * share, Places, MidpointRounding.ToEven) })
                .Concat(zeros.Select(assetId => new Weight { ModelId = modelId, AssetId = assetId, Fraction = 0m }))
                .ToList();
            if (reserve is { } reserveId)
            {
                rows.Add(new Weight { ModelId = modelId, AssetId = reserveId, Fraction = Math.Max(0m, 1m - rows.Sum(row => row.Fraction!.Value)) });
            }

            return [.. rows];
        }

        // The reserve's row is the rest, so it carries every other row's rounding.
        private static bool SameAs(Weight[] wanted, Dictionary<Guid, decimal?> stored, decimal tolerance, Guid? reserve) =>
            wanted.Length == stored.Count
            && wanted.All(row => stored.TryGetValue(row.AssetId, out var fraction) && fraction is { } value && Math.Abs(value - row.Fraction!.Value) <= (row.AssetId == reserve ? tolerance * wanted.Length : tolerance));
    }
}
