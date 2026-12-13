// <copyright file="TenantOrders.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Client.Api
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// A tenant's orders as the rules last worked them out.
    /// </summary>
    /// <param name="AsOf">When the rules last ran.</param>
    /// <param name="Orders">Every order's state.</param>
    /// <param name="Allocations">Every allocation the rules hold, placed or not.</param>
    public sealed record TenantOrders(DateTimeOffset AsOf, IReadOnlyList<OrderState> Orders, IReadOnlyList<Allocation> Allocations);
}
