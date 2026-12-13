// <copyright file="EventSource.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// Where an event came from.
    /// </summary>
    public enum EventSource
    {
        /// <summary>Charles Schwab, through its API.</summary>
        Schwab,

        /// <summary>The data aggregator, Plaid.</summary>
        Plaid,

        /// <summary>An operator, by hand.</summary>
        Operator,

        /// <summary>A simulator or a test script.</summary>
        Simulator,

        /// <summary>Our own rules engine.</summary>
        Rules,

        /// <summary>The customer, on the website (clearing a failed trade); the event names the person.</summary>
        Customer,
    }
}
