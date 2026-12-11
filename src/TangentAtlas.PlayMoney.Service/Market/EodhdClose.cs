// <copyright file="EodhdClose.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Service.Market
{
    using System;

    /// <summary>A security's close on a day.</summary>
    /// <param name="Code">EODHD's code.</param>
    /// <param name="Day">The day.</param>
    /// <param name="Close">The close, not adjusted.</param>
    public sealed record EodhdClose(string Code, DateOnly Day, decimal Close);
}
