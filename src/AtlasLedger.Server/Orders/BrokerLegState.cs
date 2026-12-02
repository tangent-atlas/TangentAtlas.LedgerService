// <copyright file="BrokerLegState.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Orders
{
    /// <summary>One leg of a broker order.</summary>
    /// <param name="LegId">The order's leg.</param>
    /// <param name="Quantity">How much this broker order carries.</param>
    /// <param name="Filled">How much has filled.</param>
    /// <param name="AveragePrice">The average fill price, if any filled.</param>
    /// <param name="Open">How much is still working.</param>
    public sealed record BrokerLegState(int LegId, decimal Quantity, decimal Filled, decimal? AveragePrice, decimal Open);
}
