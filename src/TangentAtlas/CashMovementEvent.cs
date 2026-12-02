// <copyright file="CashMovementEvent.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>Cash in (positive) or out (negative) of an account.</summary>
    public sealed record CashMovementEvent : AccountActivityEvent
    {
        /// <summary>Gets how it moved.</summary>
        public CashMethod Method { get; init; } = CashMethod.Other;
    }
}
