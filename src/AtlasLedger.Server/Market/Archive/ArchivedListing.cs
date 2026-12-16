// <copyright file="ArchivedListing.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market.Archive
{
    /// <summary>A listing in EODHD's symbol list (eodhd.Listing).</summary>
    /// <param name="Code">EODHD's code.</param>
    /// <param name="Exchange">EODHD's exchange (US).</param>
    /// <param name="Name">The name.</param>
    /// <param name="Venue">The venue EODHD names (NASDAQ).</param>
    /// <param name="Country">The country EODHD names.</param>
    /// <param name="Currency">The currency.</param>
    /// <param name="Type">EODHD's type ("Common Stock").</param>
    /// <param name="Isin">The ISIN, if given.</param>
    /// <param name="IsDelisted">Whether it is on EODHD's delisted list.</param>
    public sealed record ArchivedListing(string Code, string Exchange, string Name, string Venue, string Country, string Currency, string Type, string? Isin, bool IsDelisted);
}
