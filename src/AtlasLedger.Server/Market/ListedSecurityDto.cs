// <copyright file="ListedSecurityDto.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using AtlasLedger.Model;

    /// <summary>
    /// A listed security, as the search returns it.
    /// </summary>
    /// <param name="Code">Its ticker.</param>
    /// <param name="Name">Its name.</param>
    /// <param name="AssetType">A company's shares (Equity) or a fund.</param>
    /// <param name="Exchange">Its exchange.</param>
    /// <param name="Currency">The currency it trades in.</param>
    public sealed record ListedSecurityDto(string Code, string Name, AssetType AssetType, string Exchange, string Currency);
}
