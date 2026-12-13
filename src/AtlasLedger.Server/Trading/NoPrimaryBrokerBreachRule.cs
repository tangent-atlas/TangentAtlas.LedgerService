// <copyright file="NoPrimaryBrokerBreachRule.cs" company="Tangent Atlas">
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

    /// <summary>Several tradable accounts and none named as the primary broker.</summary>
    [Name("Breach.NoPrimaryBroker")]
    public sealed class NoPrimaryBrokerBreachRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            PortfolioFact portfolio = default!;
            IEnumerable<PoolMember> tradable = default!;
            this.When()
                .Match(() => portfolio, candidate => candidate.ModelId != null)
                .Query(() => tradable, query => query.Match<PoolMember>(member => member.PortfolioId == portfolio.PortfolioId, member => member.IsTradable).Collect())
                .Having(() => tradable.Count() > 1 && PrimaryBrokerRule.PrimaryOf(tradable.Select(member => member.AccountId).ToArray(), portfolio.PrimaryAccountId) == null);
            this.Then()
                .Yield(_ => new Breach(BreachRules.NoPrimaryBroker, portfolio.PortfolioId, AlertSeverity.Warning, "Choose the account this portfolio trades through.", $"Its model governs {tradable.Count()} accounts it could trade, and none is named as its primary broker; nothing is traded until one is."));
        }
    }
}
