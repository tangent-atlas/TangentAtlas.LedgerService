// <copyright file="RunMoves.cs" company="Tangent Atlas">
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
    /// The thermostat moves a portfolio's rows at most once for a run.  The rows are written in one cycle and traded in the next,
    /// and a quote between the two moves the measure by a hair: without this the rows would be written again each time quotes
    /// came in, and the run, which never trades rows being replaced, would wait for them to stop.
    /// </summary>
    public sealed class RunMoves
    {
        private readonly Dictionary<Guid, (DateOnly Day, Dictionary<Guid, decimal?> Rows)> written = [];

        /// <summary>The decisions to write: all but a second move of the thermostat for the same run.</summary>
        /// <param name="decisions">What the rules decided.</param>
        /// <returns>The decisions to write.</returns>
        public IReadOnlyList<IndexModelWeightsDecision> Take(IEnumerable<IndexModelWeightsDecision> decisions)
        {
            ArgumentNullException.ThrowIfNull(decisions);
            var taken = new List<IndexModelWeightsDecision>();
            foreach (var decision in decisions)
            {
                if (decision is { IsRunMove: true, RebalanceDay: { } day })
                {
                    // Only once the rows it wrote are the model's: a write that failed is taken again.
                    if (this.written.TryGetValue(decision.PortfolioId, out var last) && last.Day == day && Holds(last.Rows, decision.Stored))
                    {
                        continue;
                    }

                    this.written[decision.PortfolioId] = (day, decision.Wanted.ToDictionary(row => row.AssetId, row => row.Fraction));
                }

                taken.Add(decision);
            }

            return taken;
        }

        private static bool Holds(Dictionary<Guid, decimal?> rows, IReadOnlyList<WeightFact> stored) =>
            rows.Count == stored.Count && stored.All(row => rows.TryGetValue(row.AssetId, out var fraction) && fraction == row.Fraction);
    }
}
