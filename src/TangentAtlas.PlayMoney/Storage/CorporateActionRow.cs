// <copyright file="CorporateActionRow.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Storage
{
    using System;

    /// <summary>A dividend or split already applied to the accounts: each is applied once, however often its day is loaded.</summary>
    /// <param name="SecurityId">The security.</param>
    /// <param name="Day">The day it was applied, in the market's time zone.</param>
    /// <param name="Kind">The kind of transaction it made (<see cref="TangentAtlas.Brokers.BrokerTransactionKind"/>).</param>
    public sealed record CorporateActionRow(string SecurityId, DateOnly Day, int Kind);
}
