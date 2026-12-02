// <copyright file="BrokerLeg.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>One broker leg's quantity.</summary>
    /// <param name="LegId">The order's leg.</param>
    /// <param name="Quantity">How much of it this broker order carries.</param>
    public sealed record BrokerLeg(int LegId, decimal Quantity);
}
