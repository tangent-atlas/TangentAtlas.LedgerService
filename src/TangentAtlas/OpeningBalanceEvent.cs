// <copyright file="OpeningBalanceEvent.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>Holdings as first known: for an account we only watch, from the broker's position snapshot.</summary>
    public sealed record OpeningBalanceEvent : AccountActivityEvent;
}
