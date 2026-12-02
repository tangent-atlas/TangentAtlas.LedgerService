// <copyright file="OrderLink.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;
    using System.Collections.Generic;

    /// <summary>How an order is linked to others.</summary>
    /// <param name="Type">How they depend on each other.</param>
    /// <param name="OrderIds">The other orders.  For one-triggers-other, this order is the trigger.</param>
    public sealed record OrderLink(OrderLinkType Type, IReadOnlyList<Guid> OrderIds);
}
