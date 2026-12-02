// <copyright file="AllocatedFill.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Orders
{
    using System.Collections.Generic;
    using AtlasLedger.Model;

    /// <summary>A fill divided among a leg's allocations.</summary>
    /// <param name="Fill">The fill.</param>
    /// <param name="Shares">Each account's share.</param>
    /// <param name="Unallocated">What no allocation needed.</param>
    public sealed record AllocatedFill(ExecutionReportedEvent Fill, IReadOnlyList<FillShare> Shares, decimal Unallocated);
}
