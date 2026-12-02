// <copyright file="CashShare.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Orders
{
    using System;

    /// <summary>
    /// A model's invested share under its volatility target: how much of the book's value its weights apply to, the rest
    /// kept in cash.
    /// </summary>
    /// <param name="ModelId">The model.</param>
    /// <param name="Share">The share invested (the target over the measured volatility, at most one); null while it can't
    /// be measured.</param>
    /// <param name="Volatility">The weighted mix's volatility over the window (annualized); null while it can't be
    /// measured.</param>
    /// <param name="Through">The last close in the window.</param>
    /// <param name="Reason">Why it can't be measured, when it can't.</param>
    public sealed record CashShare(Guid ModelId, decimal? Share, decimal? Volatility, DateOnly? Through, string? Reason);
}
