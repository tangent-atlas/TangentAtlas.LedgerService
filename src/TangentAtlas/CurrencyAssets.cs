// <copyright file="CurrencyAssets.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// The currencies every tenant holds, under fixed IDs (founder, December 7, 2026): a currency is a security, a security is
    /// a node, and a node is known by its ID, never matched by its code.  Each is an asset of type Cash with a Cash row and a
    /// Currency symbol.  The US dollar and Play Money keep the keys the demo's scripts always gave them, so the demo needs no
    /// change.  Never change an ID: events and holdings name them.
    /// </summary>
    public static class CurrencyAssets
    {
        /// <summary>The US dollar.</summary>
        public static readonly Guid UnitedStatesDollarId = new("5bddfff3-704d-8d55-90cd-e6d7e2c7d6d5");

        /// <summary>Play Money: the Play Money broker's settlement currency, and a personal index's reserve asset by default.</summary>
        public static readonly Guid PlayMoneyId = new("db597338-d2bf-8265-9344-36cfd8420141");

        /// <summary>The Canadian dollar.</summary>
        public static readonly Guid CanadianDollarId = new("712a8697-b7cf-8f8b-9b43-63fa8aa97973");

        /// <summary>The pound sterling.</summary>
        public static readonly Guid PoundSterlingId = new("26762cbc-d318-8415-9654-f6b5db6cd6bb");

        /// <summary>Gets every fixed currency: its ID, its ISO 4217 code, and its name.</summary>
        public static IReadOnlyList<(Guid AssetId, string Code, string Name)> All { get; } =
        [
            (UnitedStatesDollarId, CurrencyCode.UnitedStatesDollar, "US Dollar"),
            (PlayMoneyId, CurrencyCode.PlayMoney, "Play Money Dollar"),
            (CanadianDollarId, CurrencyCode.CanadianDollar, "Canadian Dollar"),
            (PoundSterlingId, CurrencyCode.PoundSterling, "Pound Sterling"),
        ];

        /// <summary>A fixed currency's ID, by its code.</summary>
        /// <param name="code">The ISO 4217 code (USD, PMD, CAD, GBP).</param>
        /// <returns>The ID; null for a currency without a fixed one.</returns>
        public static Guid? IdOf(string code)
        {
            foreach (var currency in All)
            {
                if (string.Equals(currency.Code, code, StringComparison.Ordinal))
                {
                    return currency.AssetId;
                }
            }

            return null;
        }
    }
}
