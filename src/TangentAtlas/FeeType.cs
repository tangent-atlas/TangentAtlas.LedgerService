// <copyright file="FeeType.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// What a fee item is.  Reports total every kind into one generic amount; the kind is kept as the broker reported it.
    /// </summary>
    public enum FeeType
    {
        /// <summary>A commission.</summary>
        Commission,

        /// <summary>The SEC's fee on sales.</summary>
        SecFee,

        /// <summary>FINRA's trading activity fee.</summary>
        TafFee,

        /// <summary>The options regulatory fee.</summary>
        OptionRegulatoryFee,

        /// <summary>An account or service fee.</summary>
        AccountFee,

        /// <summary>Anything else.</summary>
        Other,
    }
}
