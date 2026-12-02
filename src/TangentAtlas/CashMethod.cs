// <copyright file="CashMethod.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// How cash moved in or out.
    /// </summary>
    public enum CashMethod
    {
        /// <summary>An ACH transfer.</summary>
        Ach,

        /// <summary>A wire.</summary>
        Wire,

        /// <summary>A check.</summary>
        Check,

        /// <summary>Anything else, or not known.</summary>
        Other,
    }
}
