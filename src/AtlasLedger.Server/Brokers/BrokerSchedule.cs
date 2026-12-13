// <copyright file="BrokerSchedule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Brokers
{
    using System;

    /// <summary>
    /// When a broker's portfolios trade (state-machine design §15), as times from the market's close in New York, so an early
    /// close moves them with it: the run, when each portfolio's day's trades are decided and sent, and the cutoff, after which
    /// a portfolio that hasn't decided has missed the close.  Negative is before the close.
    /// </summary>
    public sealed class BrokerSchedule
    {
        /// <summary>Gets or sets the run's time from the close (default 15 minutes before: the market-on-close sweep).</summary>
        public TimeSpan Run { get; set; } = TimeSpan.FromMinutes(-15);

        /// <summary>Gets or sets the cutoff's time from the close (default the close).</summary>
        public TimeSpan Cutoff { get; set; } = TimeSpan.Zero;
    }
}
