// <copyright file="FillProgress.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market.Archive
{
    /// <summary>How far a fill got.</summary>
    /// <param name="Done">The items (days, listings, companies) finished.</param>
    /// <param name="Left">The items not reached: the budget ran out first, so the next run starts here.</param>
    public sealed record FillProgress(int Done, int Left);
}
