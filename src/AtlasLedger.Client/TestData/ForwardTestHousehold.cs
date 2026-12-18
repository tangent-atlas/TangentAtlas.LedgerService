// <copyright file="ForwardTestHousehold.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Client.TestData
{
    using System;
    using System.Collections.Generic;
    using System.Security.Cryptography;
    using System.Text;
    using AtlasLedger.Client.Scripts;
    using AtlasLedger.Model;

    /// <summary>
    /// The forward test's household (founder, December 17, 2026), for the stats tenant: three portfolios, each with its own
    /// Play Money account at the Play Money Brokerage and $1,000,000 of Play Money in cash, which the ledger invests at the
    /// first trading window.
    /// <list type="bullet">
    /// <item>The Joe 20 by Size at 18%: a personal index of the 20 largest companies of the TA500, at an 18% volatility target.</item>
    /// <item>The Joe 100 by Quality at 18%: a personal index of the 100 most profitable of the 200 largest (TA500Q), at 18%.</item>
    /// <item>SPY Fully Invested, the benchmark: a fixed-weights model, all SPY, fully invested, with a 0.5% band.  With one
    /// security at 100%, the only trade the band can make after the first purchase is buying SPY with the dividends' cash
    /// once it passes 0.5% of the account: its one automatic action.</item>
    /// </list>
    /// Every key is derived from a name, so building twice gives the same keys and loading twice changes nothing.
    /// </summary>
    public static class ForwardTestHousehold
    {
        /// <summary>The forward test's volatility target: 18%.</summary>
        public const decimal VolatilityTarget = 0.18m;

        /// <summary>The smallest trade worth making, as a fraction of the book: 0.5%.</summary>
        public const decimal Band = 0.005m;

        /// <summary>The household's name.</summary>
        public const string HouseholdName = "Forward Test";

        /// <summary>The default tenant for the forward test.</summary>
        public static readonly Guid DefaultTenantId = KeyFor("tenant");

        /// <summary>The household: the root of the tenant's tree.</summary>
        public static readonly Guid HouseholdId = KeyFor("household");

        /// <summary>The Play Money Brokerage, where the three accounts are held.</summary>
        public static readonly Guid InstitutionId = KeyFor("institution/play-money");

        /// <summary>The three portfolios, in the order the household shows them.</summary>
        public static readonly IReadOnlyList<Member> Members =
        [
            new("joe20-size", "Joe 20 by Size at 18%", "PAPER-200020", ModelKind.ConstantWeightIndex, "TA500", 20),
            new("joe100-quality", "Joe 100 by Quality at 18%", "PAPER-200100", ModelKind.ConstantWeightIndex, "TA500Q", 100),
            new("spy-fully-invested", "SPY Fully Invested", "PAPER-200500", ModelKind.FixedWeights, null, 0),
        ];

        /// <summary>
        /// Builds the reference script: the currencies, the Play Money Brokerage, SPY, the household, and each portfolio with
        /// its model and its Play Money account.
        /// </summary>
        /// <param name="start">The day the portfolios are in place from.</param>
        /// <returns>The script.</returns>
        public static LedgerScript Reference(DateOnly start)
        {
            const string PlayMoney = CurrencyCode.PlayMoney;
            var script = new LedgerScript();
            Joe10Account.InsertCurrencies(script, PlayMoney);
            script
                .Insert("Institution", new InstitutionDto { InstitutionId = InstitutionId, Name = Joe10Account.PaperBrokerageName, Source = EventSource.Simulator, SettlementAssetId = Joe10Account.CashIdOf(PlayMoney) })
                .Insert("Node", new NodeDto { NodeId = HouseholdId, DisplayName = HouseholdName, FullName = HouseholdName, NodeStatus = NodeStatus.Active, NodeType = NodeType.Household });
            Joe10Account.InsertListing(script, "SPY", "SPDR S&P 500 ETF Trust", AssetType.Fund, CurrencyCode.UnitedStatesDollar);
            Joe10Account.InsertListing(script, "SPY", "SPDR S&P 500 ETF Trust", AssetType.Fund, PlayMoney);

            var position = 0;
            foreach (var member in Members)
            {
                script.Insert("Model", new ModelDto { ModelId = member.ModelId, Name = member.Name, ModelKind = member.Kind, CashRule = CashRule.None, Band = Band });
                if (member.IndexCode is { } indexCode)
                {
                    script.Insert("IndexModel", new IndexModelDto { ModelId = member.ModelId, Companies = member.Companies, IndexCode = indexCode, VolatilityTarget = VolatilityTarget });
                }

                script
                    .Insert("Node", new NodeDto { NodeId = member.PortfolioId, DisplayName = member.Name, FullName = member.Name, NodeStatus = NodeStatus.Active, NodeType = NodeType.Portfolio })
                    .Insert("Portfolio", new PortfolioDto { PortfolioId = member.PortfolioId, ModelId = member.ModelId, PrimaryAccountId = member.AccountId, BaseCurrency = PlayMoney })
                    .Insert("Edge", new EdgeDto { ChildNodeId = member.PortfolioId, ParentNodeId = HouseholdId, Position = position++, Since = start })
                    .Insert("Node", new NodeDto { NodeId = member.AccountId, DisplayName = Joe10Account.PaperAccountName, FullName = $"{member.Name}'s Play Money account", NodeStatus = NodeStatus.Active, NodeType = NodeType.Account })
                    .Insert("Account", new AccountDto { AccountId = member.AccountId, AccountType = AccountType.Brokerage, InstitutionId = InstitutionId, ExternalAccountId = member.AccountNumber })
                    .Insert("Edge", new EdgeDto { ChildNodeId = member.AccountId, ParentNodeId = member.PortfolioId, Position = 0, Since = start })
                    .Insert("Brokerage", new BrokerageDto { AccountId = member.AccountId, BrokerageType = BrokerageType.Taxable })
                    .Insert("Symbol", new SymbolDto { Scheme = SymbolScheme.Custodian, Code = member.AccountNumber, NodeId = member.AccountId });
            }

            return script;
        }

        /// <summary>
        /// Builds the weights script: SPY Fully Invested's one weight, all SPY in Play Money.  The personal indexes' weights are
        /// written by the ledger from their rankings.
        /// </summary>
        /// <returns>The script.</returns>
        public static LedgerScript Weights() =>
            new LedgerScript().Insert("Weight", new WeightDto { ModelId = Members[2].ModelId, AssetId = Joe10Account.AssetIdOf("SPY", CurrencyCode.PlayMoney), Fraction = 1m });

        /// <summary>
        /// Builds the deposits: each account's opening Play Money, at the open of the start day, for its model to invest at the
        /// first trading window.
        /// </summary>
        /// <param name="start">The start day.</param>
        /// <param name="deposit">The Play Money paid into each account.</param>
        /// <returns>The transactions, one per account.</returns>
        public static IReadOnlyList<TransactionMessage> Deposits(DateOnly start, decimal deposit)
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
            var local = start.ToDateTime(new TimeOnly(9, 30));
            var open = new DateTimeOffset(local, zone.GetUtcOffset(local));
            var transactions = new List<TransactionMessage>();
            foreach (var member in Members)
            {
                var cash = new CashMovementEvent
                {
                    AccountId = member.AccountId,
                    TradeDate = start,
                    Method = CashMethod.Ach,
                    Items = [new ActivityItem(Joe10Account.CashIdOf(CurrencyCode.PlayMoney), deposit, deposit)],
                };
                var name = $"deposit/{member.Slug}";
                transactions.Add(new TransactionMessage
                {
                    TransactionId = KeyFor($"transaction/{name}"),
                    Events = [EventMessages.From(cash, KeyFor($"event/{name}"), EventSource.Simulator, $"forward-test-{member.Slug}-deposit", open, open)],
                });
            }

            return transactions;
        }

        // A name-based key (RFC 9562, version 8: SHA-256 of a fixed prefix and the name), so the same name always gives the
        // same key.
        private static Guid KeyFor(string name)
        {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"tangent-atlas/test-data/forward-test/{name}"));
            hash[6] = (byte)((hash[6] & 0x0F) | 0x80);
            hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
            return new Guid(hash.AsSpan(0, 16), bigEndian: true);
        }

        /// <summary>A portfolio of the household.</summary>
        /// <param name="Slug">Its name in keys.</param>
        /// <param name="Name">Its name.</param>
        /// <param name="AccountNumber">Its account's number at the Play Money Brokerage.</param>
        /// <param name="Kind">Its model's kind.</param>
        /// <param name="IndexCode">The ranking a personal index follows; null for SPY Fully Invested.</param>
        /// <param name="Companies">How many companies a personal index holds.</param>
        public sealed record Member(string Slug, string Name, string AccountNumber, ModelKind Kind, string? IndexCode, int Companies)
        {
            /// <summary>Gets the portfolio.</summary>
            public Guid PortfolioId => KeyFor($"portfolio/{this.Slug}");

            /// <summary>Gets its model.</summary>
            public Guid ModelId => KeyFor($"model/{this.Slug}");

            /// <summary>Gets its Play Money account.</summary>
            public Guid AccountId => KeyFor($"account/{this.Slug}");
        }
    }
}
