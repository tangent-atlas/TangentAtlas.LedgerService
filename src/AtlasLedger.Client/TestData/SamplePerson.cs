// <copyright file="SamplePerson.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Client.TestData
{
    using System;
    using System.Collections.Generic;
    using AtlasLedger.Client.Scripts;
    using AtlasLedger.Model;

    /// <summary>
    /// A made-up person: what others see of them, and a household of their own with one portfolio and one Play Money account.
    /// Every key is derived from their name, so loading them twice changes nothing.
    /// </summary>
    /// <param name="Number">Their number, which their account's is made from.</param>
    /// <param name="DisplayName">The name on the leaderboard.</param>
    /// <param name="Portfolio">Their portfolio's name, which only its owner sees.</param>
    /// <param name="Kind">How it is managed: by hand, to its own weights, or as a personal index.</param>
    /// <param name="Cash">The Play Money the account starts with, beside any shares.</param>
    public sealed record SamplePerson(int Number, string DisplayName, string Portfolio, ModelKind Kind, decimal Cash)
    {
        /// <summary>Gets the ranking a personal index follows; null for the others.</summary>
        public string? IndexCode { get; init; }

        /// <summary>Gets how many companies a personal index holds.</summary>
        public int Companies { get; init; }

        /// <summary>Gets a personal index's volatility target.</summary>
        public decimal Volatility { get; init; }

        /// <summary>
        /// Gets the securities named by the person: each one's weight, when the ledger keeps the portfolio to them, or how many
        /// shares the account starts with, when it is managed by hand.
        /// </summary>
        public IReadOnlyList<(string Ticker, string Name, AssetType Type, decimal Amount)> Securities { get; init; } = [];

        /// <summary>Gets the subject of their identity, under <see cref="SampleIdentity.Issuer"/>.</summary>
        public string Subject => this.DisplayName.ToLowerInvariant().Replace(' ', '-');

        /// <summary>Gets their household's tenant: theirs alone.</summary>
        public Guid TenantId => this.Key("tenant");

        /// <summary>Gets their portfolio.</summary>
        public Guid PortfolioId => this.Key("portfolio");

        /// <summary>Gets their account.</summary>
        public Guid AccountId => this.Key("account");

        /// <summary>Gets the account's number at the Play Money Brokerage, where no two are the same.</summary>
        public string AccountNumber => $"PAPER-3000{this.Number:00}";

        /// <summary>Builds their household: the person, the portfolio with its model, the account, and what the model names.</summary>
        /// <param name="start">The day it is in place from.</param>
        /// <returns>The script.</returns>
        public LedgerScript Household(DateOnly start)
        {
            const string PlayMoney = CurrencyCode.PlayMoney;
            var (household, institution, model) = (this.Key("household"), this.Key("institution"), this.Key("model"));
            var script = new LedgerScript();
            Joe10Account.InsertCurrencies(script, PlayMoney);
            script
                .Insert("Institution", new InstitutionDto { InstitutionId = institution, Name = Joe10Account.PaperBrokerageName, Source = EventSource.Simulator, SettlementAssetId = Joe10Account.CashIdOf(PlayMoney) })
                .Insert("Node", new NodeDto { NodeId = household, DisplayName = this.DisplayName, FullName = $"{this.DisplayName}'s household (made up, for testing)", NodeStatus = NodeStatus.Active, NodeType = NodeType.Household })
                .Insert("User", new UserDto { UserId = this.Key("user"), IdentityIssuer = SampleIdentity.Issuer, IdentitySubject = this.Subject });
            foreach (var security in this.Securities)
            {
                Joe10Account.InsertListing(script, security.Ticker, security.Name, security.Type, CurrencyCode.UnitedStatesDollar);
                Joe10Account.InsertListing(script, security.Ticker, security.Name, security.Type, PlayMoney);
            }

            script.Insert("Model", new ModelDto { ModelId = model, Name = this.Portfolio, ModelKind = this.Kind, CashRule = CashRule.None, Band = this.Kind == ModelKind.Manual ? 0m : ForwardTestHousehold.Band });
            if (this.IndexCode != null)
            {
                script.Insert("IndexModel", new IndexModelDto { ModelId = model, Companies = this.Companies, IndexCode = this.IndexCode, VolatilityTarget = this.Volatility });
            }

            script
                .Insert("Node", new NodeDto { NodeId = this.PortfolioId, DisplayName = this.Portfolio, FullName = this.Portfolio, NodeStatus = NodeStatus.Active, NodeType = NodeType.Portfolio })
                .Insert("Portfolio", new PortfolioDto { PortfolioId = this.PortfolioId, ModelId = model, PrimaryAccountId = this.AccountId, BaseCurrency = PlayMoney })
                .Insert("Edge", new EdgeDto { ChildNodeId = this.PortfolioId, ParentNodeId = household, Position = 0, Since = start })
                .Insert("Node", new NodeDto { NodeId = this.AccountId, DisplayName = Joe10Account.PaperAccountName, FullName = $"{this.DisplayName}'s Play Money account", NodeStatus = NodeStatus.Active, NodeType = NodeType.Account })
                .Insert("Account", new AccountDto { AccountId = this.AccountId, AccountType = AccountType.Brokerage, InstitutionId = institution, ExternalAccountId = this.AccountNumber })
                .Insert("Edge", new EdgeDto { ChildNodeId = this.AccountId, ParentNodeId = this.PortfolioId, Position = 0, Since = start })
                .Insert("Brokerage", new BrokerageDto { AccountId = this.AccountId, BrokerageType = BrokerageType.Taxable })
                .Insert("Symbol", new SymbolDto { Scheme = SymbolScheme.Custodian, Code = this.AccountNumber, NodeId = this.AccountId });

            // By hand, a line has no weight: the ledger never trades it.
            foreach (var security in this.Securities)
            {
                script.Insert("Weight", new WeightDto { ModelId = model, AssetId = Joe10Account.AssetIdOf(security.Ticker, PlayMoney), Fraction = this.Kind == ModelKind.Manual ? null : security.Amount });
            }

            return script;
        }

        /// <summary>Builds what the account starts with: its cash and, managed by hand, its shares.</summary>
        /// <returns>The request, keyed so that sending it again changes nothing.</returns>
        public HoldingsChangeRequest Opening()
        {
            var shares = new List<HoldingQuantity>();
            if (this.Kind == ModelKind.Manual)
            {
                foreach (var security in this.Securities)
                {
                    shares.Add(new HoldingQuantity(Joe10Account.AssetIdOf(security.Ticker, CurrencyCode.PlayMoney), security.Amount));
                }
            }

            return new HoldingsChangeRequest(this.Key("opening"), shares, this.Cash);
        }

        private Guid Key(string name) => Joe10Account.KeyFor($"sample-people/{this.Subject}/{name}");
    }
}
