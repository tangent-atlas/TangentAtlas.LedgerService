// <copyright file="HoldingDto.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using System;
    using AtlasLedger.Model;

    /// <summary>
    /// A holding as the API returns it, valued at its effective price.
    /// </summary>
    /// <param name="AccountId">The account.</param>
    /// <param name="AssetId">The asset.</param>
    /// <param name="AssetType">The asset's type.</param>
    /// <param name="Quantity">The quantity held.</param>
    /// <param name="CostBasis">The cost of what is held; null when unknown.</param>
    /// <param name="IsOverridden">True when an override in force set the quantity.</param>
    /// <param name="Price">The effective price, as quoted, if the asset has one.</param>
    /// <param name="QuoteCurrency">The currency the price is in.</param>
    /// <param name="PriceSource">Where the price came from.</param>
    /// <param name="Currency">The currency its cost basis and market value are in: its own (an account has no currency, and
    /// nothing here is converted).</param>
    /// <param name="MarketValue">Quantity × QuantityFactor × price × PriceFactor, if there is a price.</param>
    /// <param name="Weight">Its share of what the account holds in its currency, if every such holding has a value.</param>
    /// <param name="TargetWeight">Its weight in the governing model (a fraction of its currency's pool across the portfolio),
    /// if the account has a model (none for cash, which is what the weights leave over).</param>
    public sealed record HoldingDto(
        Guid AccountId,
        Guid AssetId,
        AssetType AssetType,
        decimal Quantity,
        decimal? CostBasis,
        bool IsOverridden,
        decimal? Price,
        string QuoteCurrency,
        PriceSource? PriceSource,
        string Currency,
        decimal? MarketValue,
        decimal? Weight,
        decimal? TargetWeight);
}
