// <copyright file="PlayMoneyPriceMode.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Service.Market
{
    /// <summary>Where the day's prices come from (broker-design.md §5).</summary>
    public enum PlayMoneyPriceMode
    {
        /// <summary>Made up: seeded each morning from the real close, then random steps of each security's own size.</summary>
        Simulated = 0,

        /// <summary>EODHD's live prices, for the securities someone holds, has open orders in, or asked about lately.</summary>
        Live = 1,
    }
}
