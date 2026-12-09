// <copyright file="CashShare.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Orders
{
    using System;

    /// <summary>
    /// A personal index's share in stocks under its volatility target: how much of the pool its weights apply to, the rest
    /// held in its reserve asset.
    /// </summary>
    /// <param name="PortfolioId">The portfolio measured.</param>
    /// <param name="Share">The share invested (the target over the measured volatility, at most one); null while it can't
    /// be measured.</param>
    /// <param name="Volatility">The weighted mix's volatility over the window (annualized); null while it can't be
    /// measured.</param>
    /// <param name="Through">The last close in the window.</param>
    /// <param name="Reason">Why it can't be measured, or reached, when it can't.</param>
    /// <param name="ReserveVolatility">The reserve asset's volatility over the same days (0 for cash); null when not measured.</param>
    /// <param name="Correlation">How the stocks and the reserve asset moved together; null for cash, or when not measured.</param>
    /// <param name="IsUnreachable">True when no blend of the stocks and the reserve asset runs at or under the target: nothing
    /// trades, and the portfolio is alerted.</param>
    public sealed record CashShare(Guid PortfolioId, decimal? Share, decimal? Volatility, DateOnly? Through, string? Reason, decimal? ReserveVolatility = null, decimal? Correlation = null, bool IsUnreachable = false);
}
