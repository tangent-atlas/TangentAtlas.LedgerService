// <copyright file="DailyCloseRow.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Service.Storage
{
    using System;

    /// <summary>A row of the DailyClose table: a security's close on a day, from the price feed.</summary>
    /// <param name="SecurityId">The security.</param>
    /// <param name="Day">The day.</param>
    /// <param name="Close">The close.</param>
    /// <param name="Volume">The shares traded that day, when the feed gave them: how often the made-up prices trade.</param>
    public sealed record DailyCloseRow(string SecurityId, DateOnly Day, decimal Close, long? Volume = null);
}
