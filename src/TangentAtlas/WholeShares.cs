// <copyright file="WholeShares.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;

    /// <summary>
    /// The published rounding rules: a target in shares is rounded to the nearest whole share, ties to the even share; a
    /// trade toward it is sized, by the model's band, to be paid for at the close (<see cref="Trade"/>).
    /// </summary>
    public static class WholeShares
    {
        /// <summary>Rounds a quantity to whole shares.</summary>
        /// <param name="quantity">The quantity.</param>
        /// <returns>The nearest whole number, ties to even.</returns>
        public static decimal Round(decimal quantity) => Math.Round(quantity, 0, MidpointRounding.ToEven);

        /// <summary>
        /// The whole shares to trade toward a target, the same for every account.  Orders are sized at a price from before the
        /// close and filled at the close, and a broker refuses a purchase the cash doesn't cover at the closing price (founder,
        /// December 17), so the model's band, which already limits its turnover, is its cushion too: a purchase is what its
        /// value buys if the price rises by the band, rounded down; a sale is what raises its value if the price falls by as
        /// much, to the nearest share and never more than is held, so the purchases it pays for are covered.  At a 0.5% band
        /// the market moves more than that in the twenty minutes to the close about one day in several hundred.  A fully
        /// invested account keeps about the band in cash, invested when its dividends take the cash past the band; a model
        /// with no band has no cushion.
        /// </summary>
        /// <param name="gap">The target less the holding, in shares (exact).</param>
        /// <param name="held">The shares held.</param>
        /// <param name="band">The model's band, as a fraction.</param>
        /// <returns>The shares to buy (positive) or sell (negative).</returns>
        public static decimal Trade(decimal gap, decimal held, decimal band)
        {
            if (gap >= 0m)
            {
                return Math.Floor(gap / (1m + band));
            }

            return -Math.Min(Round(-gap / (1m - band)), Math.Max(Round(-gap), held));
        }
    }
}
