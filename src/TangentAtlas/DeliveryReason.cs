// <copyright file="DeliveryReason.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// Why securities moved without a trade.
    /// </summary>
    public enum DeliveryReason
    {
        /// <summary>Transferred in from elsewhere.</summary>
        TransferIn,

        /// <summary>Transferred out to elsewhere.</summary>
        TransferOut,

        /// <summary>A split.</summary>
        Split,

        /// <summary>Another corporate action (merger, spin-off, exchange).</summary>
        CorporateAction,
    }
}
