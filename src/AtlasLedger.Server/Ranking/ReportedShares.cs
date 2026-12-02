// <copyright file="ReportedShares.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;

    /// <summary>
    /// A company's shares outstanding as reported for the end of a quarter.
    /// </summary>
    /// <param name="Date">The quarter's end.</param>
    /// <param name="Shares">The shares outstanding then.</param>
    public sealed record ReportedShares(DateOnly Date, decimal Shares);
}
