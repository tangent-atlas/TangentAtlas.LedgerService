// <copyright file="PrimaryBrokerRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model.Primary;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// Derives the account a portfolio's model trades through: the one the portfolio names, if tradable; else its only
    /// tradable account.  Every other account in the pool is counted and never traded.
    /// </summary>
    [Name("Trading.PrimaryBroker")]
    public sealed class PrimaryBrokerRule : Rule
    {
        /// <summary>The primary broker among a pool's tradable accounts.</summary>
        /// <param name="tradable">The tradable accounts.</param>
        /// <param name="named">The account the portfolio names.</param>
        /// <returns>The account; null when there are several and none is named.</returns>
        public static Guid? PrimaryOf(IReadOnlyCollection<Guid> tradable, Guid? named)
        {
            ArgumentNullException.ThrowIfNull(tradable);
            return named is { } primary && tradable.Contains(primary) ? primary : tradable.Count == 1 ? tradable.Single() : null;
        }

        /// <inheritdoc/>
        public override void Define()
        {
            PortfolioFact portfolio = default!;
            IEnumerable<PoolMember> tradable = default!;
            Guid? primary = default;
            AccountFact account = default!;
            InstitutionFact institution = default!;
            CashFact settlement = default!;

            this.When()
                .Match(() => portfolio, candidate => candidate.ModelId != null)
                .Query(() => tradable, query => query.Match<PoolMember>(member => member.PortfolioId == portfolio.PortfolioId, member => member.IsTradable).Collect())
                .Let(() => primary, () => PrimaryOf(tradable.Select(member => member.AccountId).ToArray(), portfolio.PrimaryAccountId))
                .Having(() => primary != null)
                .Match(() => account, candidate => candidate.AccountId == primary)
                .Match(() => institution, candidate => candidate.InstitutionId == account.InstitutionId)
                .Match(() => settlement, candidate => candidate.AssetId == institution.SettlementAssetId);

            this.Then()
                .Yield(_ => new PrimaryBroker(portfolio.PortfolioId, account.AccountId, settlement.AssetId, settlement.CurrencyCode, institution.Source));
        }
    }
}
