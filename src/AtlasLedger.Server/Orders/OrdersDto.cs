// <copyright file="OrdersDto.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Orders
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// A tenant's orders as the rules last worked them out.
    /// </summary>
    /// <param name="AsOf">When the rules last ran.</param>
    /// <param name="Orders">Every order's state, by order ID.</param>
    /// <param name="Allocations">Every allocation: what each model still calls for, as balanced pairs with the settlement asset; what is placed is on its way in orders.</param>
    public sealed record OrdersDto(DateTimeOffset AsOf, IReadOnlyList<OrderState> Orders, IReadOnlyList<Trading.Allocation> Allocations);
}
