// <copyright file="EodhdListing.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Service.Market
{
    /// <summary>A security on an exchange's list.</summary>
    /// <param name="Code">EODHD's code (the symbol).</param>
    /// <param name="Name">Its name.</param>
    /// <param name="Exchange">Its exchange.</param>
    /// <param name="Currency">Its currency.</param>
    /// <param name="IsFund">Whether it is an exchange-traded fund.</param>
    public sealed record EodhdListing(string Code, string Name, string Exchange, string Currency, bool IsFund);
}
