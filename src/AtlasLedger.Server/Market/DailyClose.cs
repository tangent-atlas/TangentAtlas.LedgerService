// <copyright file="DailyClose.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System;

    /// <summary>
    /// A day's closing price.
    /// </summary>
    /// <param name="Date">The market day.</param>
    /// <param name="Close">The price at the close, as traded that day.</param>
    public sealed record DailyClose(DateOnly Date, decimal Close);
}
