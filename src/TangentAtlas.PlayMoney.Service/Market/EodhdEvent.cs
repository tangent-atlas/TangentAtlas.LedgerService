// <copyright file="EodhdEvent.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Service.Market
{
    using System;

    /// <summary>A dividend or a split, on its ex-date.</summary>
    /// <param name="Code">EODHD's code.</param>
    /// <param name="Day">The ex-date.</param>
    /// <param name="Value">The dividend a share, or the split's ratio (new shares for each old one).</param>
    public sealed record EodhdEvent(string Code, DateOnly Day, decimal Value);
}
