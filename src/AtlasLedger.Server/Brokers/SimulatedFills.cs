// <copyright file="SimulatedFills.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Brokers
{
    /// <summary>
    /// When the simulated broker fills an order.
    /// </summary>
    public enum SimulatedFills
    {
        /// <summary>At once, at the latest price.</summary>
        Immediately,

        /// <summary>At the next close after the order was placed.</summary>
        AtNextClose,

        /// <summary>
        /// At the close of the market day the order was placed on, even after that close: Play Money's run at 4:45 pm decides
        /// on the day's prices and fills at that day's close (state-machine design §15), once it is loaded.  An order placed on
        /// a day the market is shut fills at the next close.
        /// </summary>
        AtTheDaysClose,
    }
}
