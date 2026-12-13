// <copyright file="RunDecision.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using AtlasLedger.Model.Primary;

    /// <summary>A trade the run decided: the stored allocation and the order it is sent as (<see cref="PortfolioRuns"/>).</summary>
    /// <param name="Allocation">The stored allocation.</param>
    /// <param name="Key">The order's account, asset and side.</param>
    public sealed record RunDecision(TradeAllocation Allocation, OrderKey Key);
}
