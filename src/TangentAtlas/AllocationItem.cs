// <copyright file="AllocationItem.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;

    /// <summary>One account's share of a leg.</summary>
    /// <param name="AccountId">The account.</param>
    /// <param name="Quantity">Its share.</param>
    public sealed record AllocationItem(Guid AccountId, decimal Quantity);
}
