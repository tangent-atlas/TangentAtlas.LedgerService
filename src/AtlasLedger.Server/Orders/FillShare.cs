// <copyright file="FillShare.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Orders
{
    using System;

    /// <summary>One account's share of one fill.</summary>
    /// <param name="AccountId">The account.</param>
    /// <param name="Quantity">Its quantity.</param>
    /// <param name="Fees">Its fees.</param>
    public sealed record FillShare(Guid AccountId, decimal Quantity, decimal Fees);
}
