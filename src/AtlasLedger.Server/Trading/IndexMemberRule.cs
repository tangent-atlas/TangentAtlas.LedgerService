// <copyright file="IndexMemberRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// A personal index's members for a portfolio: the first N companies of the ranking in force that aren't restricted for
    /// it, the next company taking a restricted one's place, each weighted by its market value at the rebalance (the published
    /// rule).  Each is held in the primary broker's settlement currency, as the asset keyed on its CIK and that currency, or as
    /// the listing a person already added by hand under its ticker: the household has one listing per ticker, and the broker
    /// trades by it.  A company whose ticker names another company is left out, and the next takes its place.  An index with
    /// no ranking has no members.
    /// </summary>
    [Name("Trading.IndexMember")]
    public sealed class IndexMemberRule : Rule
    {
        /// <summary>The index's members for a portfolio, from the ranking.</summary>
        /// <param name="portfolioId">The portfolio.</param>
        /// <param name="index">The index model.</param>
        /// <param name="currency">The currency they are held in.</param>
        /// <param name="ranked">The ranking's companies.</param>
        /// <param name="restricted">The portfolio's restrictions.</param>
        /// <param name="tickers">The household's ticker symbols.</param>
        /// <returns>The members.</returns>
        public static IndexMemberSet MembersOf(Guid portfolioId, IndexModelFact index, string currency, IEnumerable<RankedCompanyFact> ranked, IReadOnlySet<string> restricted, IEnumerable<SymbolFact> tickers)
        {
            ArgumentNullException.ThrowIfNull(index);
            ArgumentNullException.ThrowIfNull(ranked);
            ArgumentNullException.ThrowIfNull(restricted);
            ArgumentNullException.ThrowIfNull(tickers);
            var listings = tickers.Where(symbol => symbol.Currency == currency).ToArray();
            var known = listings.Select(symbol => symbol.NodeId).ToHashSet();
            var owners = listings.DistinctBy(symbol => symbol.Code.ToUpperInvariant()).ToDictionary(symbol => symbol.Code.ToUpperInvariant(), symbol => symbol.NodeId);
            var (members, passed) = IndexWeights.Choose(ranked.OrderBy(company => company.Rank), index.Companies, company => IsRestricted(company) || AssetOf(company) is null);
            var weighed = IndexWeights.Weigh(members, company => company.RebalanceValue)
                .Select(pair => MemberOf(pair.Member, pair.Weight))
                .ToArray();
            return new IndexMemberSet(portfolioId, weighed, ranked.Select(company => (DateOnly?)company.RebalanceDay).Max())
            {
                PassedOver = [.. passed.Where(company => AssetOf(company) is not null).Select(company => MemberOf(company, 0m))],
                Taken = [.. passed.Where(company => !IsRestricted(company)).Select(company => MemberOf(company, 0m))],
            };

            bool IsRestricted(RankedCompanyFact company) => restricted.Contains(RestrictedSetRule.KeyOf(SymbolScheme.Ticker, company.Code));

            // Its own asset, once it has one; else the listing a person added under its ticker; null when that is another company's.
            Guid? AssetOf(RankedCompanyFact company)
            {
                var key = SecurityKeys.ForCompany(company.Cik, currency);
                return known.Contains(key) || !owners.TryGetValue(company.Code.ToUpperInvariant(), out var owner) ? key : SecurityKeys.IsNamed(owner) ? null : owner;
            }

            IndexMember MemberOf(RankedCompanyFact company, decimal weight) =>
                new IndexMember(portfolioId, index.ModelId, company.Cik, company.Code, company.Name, company.Rank, weight, currency, AssetOf(company) ?? SecurityKeys.ForCompany(company.Cik, currency));
        }

        /// <inheritdoc/>
        public override void Define()
        {
            PortfolioFact portfolio = default!;
            ModelFact model = default!;
            IndexModelFact index = default!;
            PrimaryBroker primary = default!;
            RestrictedSet restricted = default!;
            IEnumerable<RankedCompanyFact> ranked = default!;
            IEnumerable<SymbolFact> tickers = default!;

            this.When()
                .Match(() => portfolio, candidate => candidate.ModelId != null)
                .Match(() => model, candidate => candidate.ModelId == portfolio.ModelId, candidate => candidate.ModelKind == ModelKind.ConstantWeightIndex || candidate.ModelKind == ModelKind.IndexWeightIndex)
                .Match(() => index, candidate => candidate.ModelId == model.ModelId)
                .Match(() => primary, candidate => candidate.PortfolioId == portfolio.PortfolioId)
                .Match(() => restricted, candidate => candidate.PortfolioId == portfolio.PortfolioId)
                .Query(() => ranked, query => query.Match<RankedCompanyFact>(company => company.IndexCode == index.IndexCode).Collect())
                .Query(() => tickers, query => query.Match<SymbolFact>(symbol => symbol.Scheme == SymbolScheme.Ticker).Collect())
                .Having(() => ranked.Any());

            this.Then()
                .Yield(_ => MembersOf(portfolio.PortfolioId, index, primary.SettlementCurrency, ranked, restricted.Keys, tickers));
        }
    }
}
