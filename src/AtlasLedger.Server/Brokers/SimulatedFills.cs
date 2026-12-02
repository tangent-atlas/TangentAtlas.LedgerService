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
    }
}
