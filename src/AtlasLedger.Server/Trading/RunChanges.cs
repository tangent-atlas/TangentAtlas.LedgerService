// <copyright file="RunChanges.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using System.Collections.Generic;
    using AtlasLedger.Model.Primary;

    /// <summary>What the run changes in a cycle (<see cref="PortfolioRuns"/>).</summary>
    /// <param name="Inserted">Trades decided now, with their orders.</param>
    /// <param name="Updated">Stored allocations whose status or fill changed.</param>
    /// <param name="Deleted">Stored allocations filled or cleared (key and version).</param>
    /// <param name="Runs">Each portfolio's run recorded now (decided or missed), with its version when it had one.</param>
    public sealed record RunChanges(IReadOnlyList<RunDecision> Inserted, IReadOnlyList<TradeAllocation> Updated, IReadOnlyList<(Guid Id, long RowVersion)> Deleted, IReadOnlyList<(PortfolioRun Run, long? RowVersion)> Runs)
    {
        /// <summary>Gets a value indicating whether nothing changes.</summary>
        public bool IsEmpty => this.Inserted.Count == 0 && this.Updated.Count == 0 && this.Deleted.Count == 0 && this.Runs.Count == 0;
    }
}
