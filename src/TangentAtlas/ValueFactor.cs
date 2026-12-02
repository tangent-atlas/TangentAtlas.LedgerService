// <copyright file="ValueFactor.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// The usual factors of market value (quantity × QuantityFactor × price × PriceFactor).
    /// </summary>
    public static class ValueFactor
    {
        /// <summary>One: a share, a fund unit, a unit of currency, a coin.</summary>
        public const decimal One = 1m;

        /// <summary>The shares one US equity option contract stands for.</summary>
        public const decimal EquityOptionContract = 100m;

        /// <summary>A price quoted per 100 of face value (bonds), or in cents.</summary>
        public const decimal PerHundred = 0.01m;
    }
}
