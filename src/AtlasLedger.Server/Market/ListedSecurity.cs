// <copyright file="ListedSecurity.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using AtlasLedger.Model;

    /// <summary>
    /// A security listed on a US exchange, as the vendor's list names it.
    /// </summary>
    /// <param name="Code">Its ticker (BRK-B).</param>
    /// <param name="Name">Its name (Microsoft Corporation).</param>
    /// <param name="AssetType">What it is: a company's shares or a fund (an ETF is a fund).</param>
    /// <param name="Exchange">The exchange it is listed on (NASDAQ, NYSE, NYSE ARCA).</param>
    /// <param name="Currency">The currency it trades in.</param>
    public sealed record ListedSecurity(string Code, string Name, AssetType AssetType, string Exchange, string Currency);
}
