// <copyright file="NodeType.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// The kinds of node.  Stored as a number: never renumber.
    /// </summary>
    public enum NodeType
    {
        /// <summary>An account.</summary>
        Account = 0,

        /// <summary>A person.</summary>
        Person = 1,

        /// <summary>An asset: anything that can be held, named by its symbols.</summary>
        Asset = 2,

        /// <summary>The household: the root of the tree of portfolios, one per tenant.  It holds portfolios, and accounts in no portfolio.</summary>
        Household = 3,

        /// <summary>A portfolio: holds portfolios, accounts and charts, may have a model, and keeps its own statistics.</summary>
        Portfolio = 4,

        /// <summary>A chart comparing portfolios over time (its ChartMember rows): in the tree like an account, but it holds
        /// no money, nothing is placed in it, and no rule or book counts it.</summary>
        Chart = 5,
    }
}
