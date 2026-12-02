// <copyright file="BrokerageType.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// The more specific types of brokerage account.
    /// </summary>
    public enum BrokerageType
    {
        /// <summary>An ordinary taxable account.</summary>
        Taxable,

        /// <summary>A traditional IRA.</summary>
        TraditionalIra,

        /// <summary>A Roth IRA.</summary>
        RothIra,
    }
}
