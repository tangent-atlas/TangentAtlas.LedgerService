// <copyright file="WholeShares.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;

    /// <summary>The published rounding rule: a target in shares is rounded to the nearest whole share, ties to the even share.</summary>
    public static class WholeShares
    {
        /// <summary>Rounds a quantity to whole shares.</summary>
        /// <param name="quantity">The quantity.</param>
        /// <returns>The nearest whole number, ties to even.</returns>
        public static decimal Round(decimal quantity) => Math.Round(quantity, 0, MidpointRounding.ToEven);
    }
}
