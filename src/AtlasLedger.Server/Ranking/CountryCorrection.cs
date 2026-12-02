// <copyright file="CountryCorrection.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;

    /// <summary>A listing's head office before a day, where the vendor gives only today's.</summary>
    /// <param name="Code">The listing, as the vendor names it.</param>
    /// <param name="Before">The first day the vendor's country is right.</param>
    /// <param name="Country">The head office's country before then.</param>
    /// <param name="Source">The filing that shows it.</param>
    public sealed record CountryCorrection(string Code, DateOnly Before, string Country, string Source);
}
