// <copyright file="Holding.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Client.Api
{
    using System;
    using AtlasLedger.Model;

    /// <summary>
    /// A holding, as the server's holdings endpoint returns it: an account's quantity of one asset (cash, a stock, a fund,
    /// a bond, an option, a future or a coin, all alike).
    /// </summary>
    /// <param name="AccountId">The account.</param>
    /// <param name="AssetId">The asset.</param>
    /// <param name="AssetType">The asset's type.</param>
    /// <param name="Quantity">The quantity held.</param>
    /// <param name="CostBasis">The cost of what is held; null when unknown.</param>
    /// <param name="IsOverridden">True when an override in force set the quantity.</param>
    /// <param name="Price">The effective price, as quoted, if any.</param>
    /// <param name="QuoteCurrency">The currency the price is in.</param>
    /// <param name="PriceSource">Where the price came from: Market, Override or LastTrade.</param>
    /// <param name="Currency">The account's currency: the cost basis and market value are in it.</param>
    /// <param name="MarketValue">Quantity × QuantityFactor × price × PriceFactor × the price of the quote currency in the
    /// account's currency, if there is a price and a rate.</param>
    /// <param name="Weight">Its share of the account's value.</param>
    /// <param name="TargetWeight">Its weight in the account's model, if the model has weights.</param>
    public sealed record Holding(Guid AccountId, Guid AssetId, AssetType AssetType, decimal Quantity, decimal? CostBasis, bool IsOverridden, decimal? Price, string QuoteCurrency, string? PriceSource, string Currency, decimal? MarketValue, decimal? Weight, decimal? TargetWeight);
}
