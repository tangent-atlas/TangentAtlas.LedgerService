// <copyright file="RunDue.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;

    /// <summary>
    /// A portfolio's run is due in its primary broker's currency: that broker's window is open and the portfolio hasn't decided
    /// today.  It holds for the moment of the run only, so what reads it (the thermostat, on the day's own prices) settles the
    /// day's decision once, and a later tick or the evening's closes don't decide it again.
    /// </summary>
    /// <param name="PortfolioId">The portfolio.</param>
    /// <param name="Currency">The currency.</param>
    /// <param name="Day">The trading day.</param>
    /// <param name="QuotesSince">The time a quote must be from, or later, to trade on.</param>
    public sealed record RunDue(Guid PortfolioId, string Currency, DateOnly Day, DateTimeOffset QuotesSince);
}
