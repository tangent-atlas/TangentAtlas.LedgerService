// <copyright file="AllocationState.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Orders
{
    using System;

    /// <summary>One account's share of a leg.</summary>
    /// <param name="AccountId">The account.</param>
    /// <param name="Quantity">Its share.</param>
    /// <param name="Filled">How much of it has filled.</param>
    /// <param name="Remaining">How much hasn't.</param>
    /// <param name="Fees">Its share of the fees.</param>
    public sealed record AllocationState(Guid AccountId, decimal Quantity, decimal Filled, decimal Remaining, decimal Fees);
}
