// <copyright file="ListingTakenBreachRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using NRules.Fluent.Dsl;

    /// <summary>An index company's ticker already names another company's asset, so it isn't bought.</summary>
    [Name("Breach.ListingTaken")]
    public sealed class ListingTakenBreachRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            IndexMember member = default!;
            SymbolFact symbol = default!;
            this.When()
                .Query(() => member, query => query.Match<IndexMemberSet>().SelectMany(set => set.Members.Concat(set.Taken)))
                .Match(() => symbol, candidate => candidate.Scheme == SymbolScheme.Ticker, candidate => candidate.Code == member.Code, candidate => candidate.Currency == member.Currency, candidate => candidate.NodeId != member.AssetId);
            this.Then()
                .Yield(_ => new Breach(BreachRules.Named(BreachRules.ListingTaken, member.AssetId), member.PortfolioId, AlertSeverity.Warning, $"{member.Code} isn't bought.", $"{member.Name} (CIK {member.Cik}) is in the index, and its ticker {member.Code} in {member.Currency} already names another company in the household; it isn't bought until that is resolved."));
        }
    }
}
