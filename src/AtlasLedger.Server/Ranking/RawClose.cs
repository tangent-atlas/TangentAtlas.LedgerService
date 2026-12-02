// <copyright file="RawClose.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;

    /// <summary>
    /// A listing's raw close on one day (not adjusted for anything).
    /// </summary>
    /// <param name="Date">The day.</param>
    /// <param name="Close">The close.</param>
    public sealed record RawClose(DateOnly Date, decimal Close);
}
