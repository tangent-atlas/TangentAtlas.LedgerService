// <copyright file="WireAccountState.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Wire
{
    using System;
    using System.Collections.Generic;

    /// <summary>GET /v1/accounts/{number}.</summary>
    /// <param name="Number">The account.</param>
    /// <param name="AsOf">When.</param>
    /// <param name="Cash">Its cash.</param>
    /// <param name="Positions">Its positions.</param>
    public sealed record WireAccountState(string Number, DateTimeOffset AsOf, decimal Cash, IReadOnlyList<WirePosition> Positions);
}
