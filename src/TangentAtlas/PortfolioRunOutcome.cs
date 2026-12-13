// <copyright file="PortfolioRunOutcome.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>How a portfolio's last run ended.</summary>
    public enum PortfolioRunOutcome
    {
        /// <summary>The day's trades were decided and their orders written (none, if it was at its targets).</summary>
        Decided = 0,

        /// <summary>The broker's cutoff passed with the portfolio out of balance and nothing decided: it didn't trade at that close.</summary>
        Missed = 1,
    }
}
