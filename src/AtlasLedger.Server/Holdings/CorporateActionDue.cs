// <copyright file="CorporateActionDue.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using System;

    /// <summary>
    /// A corporate action a paper account is owed and hasn't been credited: a dividend on the shares it held at the close
    /// before the ex-date, or new shares from a split.
    /// </summary>
    /// <param name="AccountId">The account.</param>
    /// <param name="AssetId">The stock.</param>
    /// <param name="Ticker">Its ticker.</param>
    /// <param name="Date">The ex-date or split date.</param>
    /// <param name="IsSplit">A split (new shares), or a dividend (cash).</param>
    /// <param name="SharesHeld">The shares held at the close before.</param>
    /// <param name="Value">For a dividend, the amount per share; for a split, the ratio.</param>
    /// <param name="Currency">A dividend's currency.</param>
    /// <param name="PaymentDate">A dividend's payment date.</param>
    /// <param name="CashAssetId">The asset of the account's cash, which receives a dividend.</param>
    /// <param name="SourceId">Its identity at the paper broker, from which its event's key is made.</param>
    public sealed record CorporateActionDue(
        Guid AccountId,
        Guid AssetId,
        string Ticker,
        DateOnly Date,
        bool IsSplit,
        decimal SharesHeld,
        decimal Value,
        string? Currency,
        DateOnly? PaymentDate,
        Guid? CashAssetId,
        string SourceId);
}
