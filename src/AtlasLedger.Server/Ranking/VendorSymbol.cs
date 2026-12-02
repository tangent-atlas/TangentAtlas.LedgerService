// <copyright file="VendorSymbol.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    /// <summary>
    /// A listing as the vendor's symbol lists name it, listed or delisted: used to skip funds and other exchanges before
    /// asking for company data.
    /// </summary>
    /// <param name="Code">Its ticker.</param>
    /// <param name="Type">What the vendor calls it ("Common Stock", "ETF", "Preferred Stock").</param>
    /// <param name="Exchange">Its exchange, as the list gives it.</param>
    /// <param name="IsDelisted">Whether it comes from the list of delisted symbols.</param>
    public sealed record VendorSymbol(string Code, string Type, string Exchange, bool IsDelisted);
}
