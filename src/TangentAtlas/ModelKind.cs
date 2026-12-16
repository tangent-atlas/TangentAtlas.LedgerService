// <copyright file="ModelKind.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// What a model holds: the first level of the model hierarchy.  Each kind but fixed weights has an extension table.
    /// Stored as a number: never renumber.
    /// </summary>
    public enum ModelKind
    {
        /// <summary>Named assets at fixed fractions of the book (its Weight rows).</summary>
        FixedWeights = 0,

        /// <summary>The N largest US companies by full market value, traded back to their weights every day.</summary>
        ConstantWeightIndex = 1,

        /// <summary>The same companies held like an index fund: quantities change only at the index's rebalances.</summary>
        IndexWeightIndex = 2,

        /// <summary>Companies the customer names, weighted by a published method.</summary>
        CustomList = 3,

        /// <summary>
        /// Securities the customer names and trades himself (founder, December 15, 2026): its Weight rows have no weight, and
        /// the ledger never trades it, governs no account with it and raises no trading alert for it.
        /// </summary>
        Manual = 4,
    }
}
