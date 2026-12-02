// <copyright file="LineEffect.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// What a transaction line does to a holding.
    /// </summary>
    public enum LineEffect
    {
        /// <summary>Adds its quantity (negative to remove).</summary>
        Change,

        /// <summary>Sets the holding to its quantity (an override).</summary>
        SetTo,
    }
}
