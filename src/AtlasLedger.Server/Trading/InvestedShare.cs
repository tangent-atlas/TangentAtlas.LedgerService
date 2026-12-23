// <copyright file="InvestedShare.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;

    /// <summary>
    /// The thermostat's share in stocks for a personal index's currency (pre-registration §20): measured at the run on the day's
    /// prices (and after each close, to show), then settled against the share the pool holds in stocks now.  Past the two-point band the targets use the measure and every
    /// holding is traded to it; inside it, the share held.  Null when it can't be measured or no blend meets the target (then
    /// nothing in the currency trades).
    /// </summary>
    /// <param name="PortfolioId">The governing portfolio.</param>
    /// <param name="Currency">The currency.</param>
    /// <param name="Share">The share the targets use: the measure past the band, otherwise the share held.</param>
    /// <param name="Volatility">The stocks' measured volatility.</param>
    /// <param name="Through">The last day measured: of the last close, or the day itself while its run is due.</param>
    /// <param name="Reason">Why there is no share.</param>
    /// <param name="ReserveVolatility">The reserve asset's measured volatility.</param>
    /// <param name="Correlation">How the stocks and the reserve moved together.</param>
    /// <param name="IsUnreachable">Whether no blend of stocks and reserve meets the target.</param>
    /// <param name="Measured">The share the thermostat measured.</param>
    /// <param name="Held">The share of the pool in stocks now; null before it is settled.</param>
    /// <param name="TradeAll">Whether every holding is traded to its target, whatever its own band: past the thermostat's band, or on a rebalance day.</param>
    public sealed record InvestedShare(Guid PortfolioId, string Currency, decimal? Share, decimal? Volatility, DateOnly? Through, string? Reason, decimal? ReserveVolatility, decimal? Correlation, bool IsUnreachable, decimal? Measured = null, decimal? Held = null, bool TradeAll = false);
}
