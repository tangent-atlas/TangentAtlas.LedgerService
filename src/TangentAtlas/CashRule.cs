// <copyright file="CashRule.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// How a model decides how much cash to keep.  Stored as a number: never renumber.
    /// </summary>
    public enum CashRule
    {
        /// <summary>Fully invested: only what whole shares leave over (and, for fixed weights, what the weights leave) is cash.</summary>
        None = 0,

        /// <summary>A fixed amount of cash ("I need $100,000").</summary>
        FixedAmount = 1,

        /// <summary>The thermostat: cash set each day so the portfolio's volatility stays at the target.</summary>
        VolatilityTarget = 2,
    }
}
