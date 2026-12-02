// <copyright file="DailyBar.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    /// <summary>
    /// One listing's close and volume on one day, as the vendor's file of the whole market for that day gives it.
    /// </summary>
    /// <param name="Code">Its ticker.</param>
    /// <param name="Close">Its close.</param>
    /// <param name="Volume">Shares traded.</param>
    public sealed record DailyBar(string Code, decimal Close, decimal Volume);
}
