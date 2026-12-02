// <copyright file="IncomeEvent.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;

    /// <summary>Income paid into an account.</summary>
    public sealed record IncomeEvent : AccountActivityEvent
    {
        /// <summary>Gets what kind.</summary>
        public IncomeType IncomeType { get; init; } = IncomeType.Dividend;

        /// <summary>Gets the asset that paid it, if any.</summary>
        public Guid? PaidByAssetId { get; init; }
    }
}
