// <copyright file="Joe10Account.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Client.TestData
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Security.Cryptography;
    using System.Text;
    using AtlasLedger.Client.Scripts;
    using AtlasLedger.Model;

    /// <summary>
    /// Builds a test account holding the Joe 10: a reference script (the account, its connection, and the assets it holds,
    /// US dollars among them, with their names) and a history script (a deposit of dollars, then one purchase per company at
    /// the close).  Both are ordinary ledger scripts, so <c>script-loader</c> loads them.
    /// </summary>
    /// <remarks>
    /// Cash is an asset like any other.  A purchase exchanges one asset for another, so each is one transaction with two
    /// lines that balance: the shares received (their cost) and the dollars given.  Every key is derived from a name, so
    /// building twice gives the same keys and loading twice changes nothing (transactions are idempotent on their source and
    /// source ID).  Shares are whole, rounded down, so the purchases never spend more than the cash; what is left stays in
    /// dollars.  Fees are zero, as at Schwab.
    /// </remarks>
    public static class Joe10Account
    {
        /// <summary>
        /// The fictional brokerage's name: Tangent Atlas's own paper-trading broker, the simulator.  "Play money" says at a
        /// glance that nothing in it is real, beside real accounts in the same tree.
        /// </summary>
        public const string PaperBrokerageName = "Play Money Brokerage";

        /// <summary>
        /// The name of an account at the paper broker.
        /// </summary>
        public const string PaperAccountName = "Play Money";

        /// <summary>The default tenant for the Joe 10 test account.</summary>
        public static readonly Guid DefaultTenantId = KeyFor("tenant");

        /// <summary>The household: the root of the tenant's tree of portfolios.</summary>
        public static readonly Guid HouseholdId = KeyFor("household");

        /// <summary>The Joe 10 portfolio: holds the account, and the model that governs it.</summary>
        public static readonly Guid PortfolioId = KeyFor("portfolio");

        /// <summary>The account.</summary>
        public static readonly Guid AccountId = KeyFor("account");

        /// <summary>The US dollar, the account's cash: its fixed ID (<see cref="CurrencyAssets"/>).</summary>
        public static readonly Guid DollarId = CurrencyAssets.UnitedStatesDollarId;

        /// <summary>
        /// The three exchange-traded funds the Play Money broker offers for a personal index's reserve asset, besides Play Money
        /// itself (founder, December 7, 2026: simulated, to try the reserve asset out): two Treasury-bill funds, which move
        /// little, and a long-Treasury fund, which moves a lot, so both a target that can be reached and one that can't can be
        /// tried.  Real funds, mirrored in Play Money at their dollar prices; a test set, not a list Tangent Atlas recommends.
        /// </summary>
        public static readonly IReadOnlyList<(string Ticker, string Name)> PlayMoneyFunds =
        [
            ("BIL", "SPDR Bloomberg 1-3 Month T-Bill ETF"),
            ("SGOV", "iShares 0-3 Month Treasury Bond ETF"),
            ("TLT", "iShares 20+ Year Treasury Bond ETF"),
        ];

        /// <summary>
        /// The Joe 10 model: the weights the portfolio is to hold.  A fixed-weights model, fully invested (founder, December 7,
        /// 2026: only a personal index has a volatility target), whose weights the weights script sets.
        /// </summary>
        public static readonly Guid ModelId = KeyFor("model");

        /// <summary>
        /// The institution the account is held at: the simulated broker, presented as a fictional brokerage (paper money
        /// only; no real firm).
        /// </summary>
        public static readonly Guid InstitutionId = KeyFor("institution/simulator");

        /// <summary>
        /// The schedule that generates the tenant's orders: 3:45 pm in New York on market days.
        /// </summary>
        public static readonly Guid GenerateOrdersScheduleId = KeyFor("job/GenerateOrders");

        private const string ExternalAccountNumber = "PAPER-100010";

        /// <summary>
        /// Builds the reference script: rows that say how things are.
        /// </summary>
        /// <param name="state">The Joe 10 at a close.</param>
        /// <param name="broker">The broker the account is held at (its institution's connection): the simulator unless a test says otherwise.</param>
        /// <param name="currency">The currency the account holds and trades in: dollars unless the demo says Play Money.  The
        /// dollar and the dollar listings are always there (the model's weights name them); another currency adds its cash
        /// and its own listing of each company (PMD|AAPL beside USD|AAPL).</param>
        /// <returns>The script.</returns>
        public static LedgerScript Reference(Joe10State state, EventSource broker = EventSource.Simulator, string currency = CurrencyCode.UnitedStatesDollar)
        {
            ArgumentNullException.ThrowIfNull(state);

            // The household holds the Joe 10 portfolio, which holds the account, from the close of the first day.  The fixed
            // currencies come first: the broker settles in one of them (the account's currency at the simulator, dollars at
            // Schwab).
            var since = DateOnly.FromDateTime(state.Close.UtcDateTime);
            var script = new LedgerScript();
            InsertCurrencies(script, currency);
            script
                .Insert("Institution", new InstitutionDto { InstitutionId = InstitutionId, Name = broker == EventSource.Simulator ? PaperBrokerageName : broker.ToString(), Source = broker, SettlementAssetId = broker == EventSource.Simulator ? CashIdOf(currency) : DollarId })
                .Insert("Model", ModelOf(ModelId, "Joe 10"))
                .Insert("Node", new NodeDto { NodeId = HouseholdId, DisplayName = "Household", FullName = "Household", NodeStatus = NodeStatus.Active, NodeType = NodeType.Household })
                .Insert("Node", new NodeDto { NodeId = PortfolioId, DisplayName = "Joe 10", FullName = "Joe 10", NodeStatus = NodeStatus.Active, NodeType = NodeType.Portfolio })

                // Shown in the account's currency (Play Money in the demo), like the SPY Benchmark: in dollars its Play Money would
                // count at the rate of 0.  Its account is its primary brokerage account, should another one beside it hold the same
                // currency.
                .Insert("Portfolio", new PortfolioDto { PortfolioId = PortfolioId, ModelId = ModelId, PrimaryAccountId = AccountId, BaseCurrency = currency == CurrencyCode.UnitedStatesDollar ? null : currency })
                .Insert("Edge", new EdgeDto { ChildNodeId = PortfolioId, ParentNodeId = HouseholdId, Position = 0, Since = since })
                .Insert("Node", new NodeDto { NodeId = AccountId, DisplayName = PaperAccountName, FullName = "Joe 10's Play Money account", NodeStatus = NodeStatus.Active, NodeType = NodeType.Account })
                .Insert("Account", new AccountDto { AccountId = AccountId, AccountType = AccountType.Brokerage, InstitutionId = InstitutionId, ExternalAccountId = ExternalAccountNumber })
                .Insert("Edge", new EdgeDto { ChildNodeId = AccountId, ParentNodeId = PortfolioId, Position = 0, Since = since })
                .Insert("Brokerage", new BrokerageDto { AccountId = AccountId, BrokerageType = BrokerageType.Taxable })
                .Insert("Symbol", new SymbolDto { Scheme = SymbolScheme.Custodian, Code = ExternalAccountNumber, NodeId = AccountId });
            var currencies = currency == CurrencyCode.UnitedStatesDollar ? new[] { currency } : new[] { CurrencyCode.UnitedStatesDollar, currency };
            foreach (var each in currencies)
            {
                foreach (var holding in state.Holdings)
                {
                    InsertListing(script, holding.Ticker, holding.Ticker, AssetType.Equity, each);
                }
            }

            return script;
        }

        /// <summary>A currency's cash: its fixed ID (<see cref="CurrencyAssets"/>), or for any other currency its own key.</summary>
        /// <param name="currency">The currency.</param>
        /// <returns>The asset's node ID.</returns>
        public static Guid CashIdOf(string currency) => CurrencyAssets.IdOf(currency) ?? KeyFor($"asset/{currency}");

        /// <summary>
        /// Builds the Play Money broker's listings (founder, December 7, 2026): <see cref="PlayMoneyFunds"/> in Play Money, as
        /// assets, and as what the broker offers, so a personal index there may name one as its reserve asset.  Loaded after the
        /// reference.
        /// </summary>
        /// <param name="institutionId">The Play Money broker.</param>
        /// <returns>The script.</returns>
        public static LedgerScript PlayMoneyListings(Guid institutionId)
        {
            var script = new LedgerScript();
            foreach (var (ticker, name) in PlayMoneyFunds)
            {
                InsertListing(script, ticker, name, AssetType.Fund, CurrencyCode.PlayMoney);
                script.Insert("Listing", new ListingDto { InstitutionId = institutionId, AssetId = AssetIdOf(ticker, CurrencyCode.PlayMoney) });
            }

            return script;
        }

        /// <summary>A ticker's listing in a currency: the dollar listing under <see cref="AssetIdOf(string)"/>, any other under its own key.</summary>
        /// <param name="ticker">The ticker.</param>
        /// <param name="currency">The currency.</param>
        /// <returns>The asset's node ID.</returns>
        public static Guid AssetIdOf(string ticker, string currency) => currency == CurrencyCode.UnitedStatesDollar ? AssetIdOf(ticker) : KeyFor($"asset/{currency}/{ticker}");

        /// <summary>
        /// Builds the history: transactions that say what happened, one event each.  The deposit is effective at the open;
        /// the purchases at the close, in order of weight.
        /// </summary>
        /// <param name="state">The Joe 10 at a close.</param>
        /// <param name="deposit">The dollars paid in.</param>
        /// <param name="currency">The currency the account holds (as its reference).</param>
        /// <returns>The transactions, in order.</returns>
        public static IReadOnlyList<TransactionMessage> History(Joe10State state, decimal deposit, string currency = CurrencyCode.UnitedStatesDollar)
        {
            ArgumentNullException.ThrowIfNull(state);
            var entered = state.Close;
            var transactions = new List<TransactionMessage> { Deposit(state, deposit, currency) };
            var sequence = 0L;
            var day = DateOnly.FromDateTime(state.Close.Date);
            foreach (var purchase in Purchases(state, deposit))
            {
                sequence++;
                var cost = purchase.Shares * purchase.Price;
                var trade = new TradeEvent
                {
                    AccountId = AccountId,
                    TradeDate = day,
                    SettlementDate = day.AddDays(1),
                    Items =
                    [
                        new ActivityItem(AssetIdOf(purchase.Ticker, currency), purchase.Shares, cost, purchase.Price, PositionEffect.Opening),
                        new ActivityItem(CashIdOf(currency), -cost, -cost),
                    ],
                };
                transactions.Add(Transaction($"buy/{purchase.Ticker}", EventMessages.From(trade, KeyFor($"buy/{purchase.Ticker}"), EventSource.Simulator, $"joe10-buy-{purchase.Ticker}", state.Close, entered, sequence)));
            }

            return transactions;
        }

        /// <summary>
        /// Builds the trading transactions: the same deposit and the same purchases as <see cref="History"/>, but as the
        /// trading events that lead to them, for the rules to turn into holdings.  Each purchase is an order (origin
        /// Rebalance) with one allocation, to the account, placed in one transaction with its broker orders (as the order
        /// generator writes them); then the broker's acceptance and each fill at the last close, without fees, each a
        /// transaction of its own (as the router records them).  The largest purchase is split into two broker orders, each
        /// filled in two parts, so the script also exercises splitting and partial fills.  The rules book each fill as a
        /// purchase, so the holdings come out the same as from the history.  Load one or the other, not both.
        /// </summary>
        /// <param name="state">The Joe 10 at a close.</param>
        /// <param name="deposit">The dollars paid in.</param>
        /// <param name="currency">The currency the account holds (as its reference).</param>
        /// <returns>The transactions, in order.</returns>
        public static IReadOnlyList<TransactionMessage> Trading(Joe10State state, decimal deposit, string currency = CurrencyCode.UnitedStatesDollar)
        {
            ArgumentNullException.ThrowIfNull(state);
            var transactions = new List<TransactionMessage> { Deposit(state, deposit, currency) };
            var answers = new List<TransactionMessage>();
            var placed = state.Close.AddMinutes(-30);
            var purchases = Purchases(state, deposit);
            var largest = purchases.OrderByDescending(purchase => purchase.Shares * purchase.Price).First().Ticker;
            foreach (var purchase in purchases)
            {
                var orderId = KeyFor($"order/{purchase.Ticker}");
                var order = new OrderPlacedEvent
                {
                    OrderId = orderId,
                    Origin = OrderOrigin.Rebalance,
                    Legs = [new OrderLeg(1, AssetIdOf(purchase.Ticker, currency), Instruction.Buy, [new AllocationItem(AccountId, purchase.Shares)], PositionEffect.Opening)],
                };
                var placing = new List<EventMessage> { EventMessages.From(order, orderId, EventSource.Simulator, $"joe10-order-{purchase.Ticker}", placed, correlationId: orderId) };

                // The largest purchase in two broker orders, each filled in two parts; the rest in one, filled at once.
                var isSplit = purchase.Ticker == largest && purchase.Shares >= 4m;
                var first = isSplit ? Math.Floor(purchase.Shares / 2m) : purchase.Shares;
                var brokerQuantities = isSplit ? new[] { first, purchase.Shares - first } : new[] { purchase.Shares };
                for (var part = 0; part < brokerQuantities.Length; part++)
                {
                    var quantity = brokerQuantities[part];
                    var brokerOrderId = KeyFor($"broker-order/{purchase.Ticker}/{part}");
                    var sent = new BrokerOrderSentEvent { OrderId = orderId, BrokerOrderId = brokerOrderId, AccountId = AccountId, Legs = [new BrokerLeg(1, quantity)], OrderType = OrderType.Market, TimeInForce = TimeInForce.Day };
                    var accepted = new OrderAcceptedEvent { OrderId = orderId, BrokerOrderId = brokerOrderId, ReportTime = placed.AddMinutes(1) };
                    placing.Add(EventMessages.From(sent, brokerOrderId, EventSource.Simulator, $"joe10-{purchase.Ticker}-{part}-sent", placed, correlationId: orderId, causationId: orderId));
                    answers.Add(Transaction($"report/{purchase.Ticker}/{part}/accepted", EventMessages.From(accepted, KeyFor($"report/{purchase.Ticker}/{part}/accepted"), EventSource.Simulator, $"joe10-{purchase.Ticker}-{part}-accepted", placed.AddMinutes(1), correlationId: orderId, causationId: brokerOrderId)));
                    var fillFirst = isSplit ? Math.Floor(quantity / 2m) : quantity;
                    var fills = isSplit ? new[] { fillFirst, quantity - fillFirst } : new[] { quantity };
                    for (var number = 0; number < fills.Length; number++)
                    {
                        var sourceId = $"joe10-{purchase.Ticker}-{part}-fill-{number}";
                        var fill = new ExecutionReportedEvent { OrderId = orderId, BrokerOrderId = brokerOrderId, ReportTime = state.Close, ExecutionId = sourceId, Quantity = fills[number], Price = purchase.Price };
                        answers.Add(Transaction($"report/{purchase.Ticker}/{part}/fill/{number}", EventMessages.From(fill, KeyFor($"report/{purchase.Ticker}/{part}/fill/{number}"), EventSource.Simulator, sourceId, state.Close, correlationId: orderId, causationId: brokerOrderId)));
                    }
                }

                transactions.Add(Transaction($"order/{purchase.Ticker}", placing.ToArray()));
            }

            // The broker answers after every order is placed: acceptances at a minute past, fills at the close.
            transactions.AddRange(answers.OrderBy(answer => answer.Events[0].EffectiveTime));
            return transactions;
        }

        /// <summary>
        /// Builds the opening transactions for an account the rules rebalance: the deposit only.  The first rebalance buys the
        /// Joe 10 with it (load the weights too).
        /// </summary>
        /// <param name="state">The Joe 10 at a close.</param>
        /// <param name="deposit">The dollars paid in.</param>
        /// <returns>The transactions.</returns>
        /// <param name="currency">The currency the account holds (as its reference).</param>
        public static IReadOnlyList<TransactionMessage> Opening(Joe10State state, decimal deposit, string currency = CurrencyCode.UnitedStatesDollar) => [Deposit(state, deposit, currency)];

        /// <summary>
        /// Builds the jobs script: the schedule that rebalances the tenant, generating its orders at 3:45 pm in New York on
        /// market days (while the trading switch is on).  Separate from the reference, so it can be added to a tenant that
        /// already has its reference rows.
        /// </summary>
        /// <returns>The script.</returns>
        public static LedgerScript Jobs() =>
            new LedgerScript()
                .Insert("JobSchedule", new JobScheduleDto { JobScheduleId = GenerateOrdersScheduleId, Job = "GenerateOrders", CronSchedule = "0 45 15 ? * MON-FRI", TimeZone = "America/New_York", Status = JobStatus.Scheduled, Description = "Rebalance: turn the proposed trades into orders, fifteen minutes before the close." });

        /// <summary>
        /// Builds a weights script: the Joe 10's weights at a close (each company's weight times the share in stocks) as the
        /// Joe 10 model's weights; the rest stays in cash.  Load it once with script-loader; after that, each day, replace the
        /// model's weights with it (<c>ledger-operator weights &lt;tenant&gt; joe10-weights.json</c>), which changes,
        /// removes and adds rows to match.
        /// </summary>
        /// <param name="state">The Joe 10 at a close.</param>
        /// <param name="currency">The currency the Play Money account holds (as its reference): the weights name its listings.
        /// A weight names a security, and each currency's weights are a fraction of what the portfolio holds in that currency
        /// (<c>model-rules.md</c>).</param>
        /// <param name="alsoInDollars">True to name the dollar listings too, at the same fractions, for a portfolio that also
        /// holds dollars in another account (a Schwab account beside Play Money).</param>
        /// <param name="relative">True for each company's weight alone (adding up to one), for a model with a volatility
        /// target: the ledger's thermostat scales them by the share invested each close.</param>
        /// <returns>The script.</returns>
        public static LedgerScript Weights(Joe10State state, string currency = CurrencyCode.UnitedStatesDollar, bool alsoInDollars = false, bool relative = false)
        {
            ArgumentNullException.ThrowIfNull(state);
            var script = new LedgerScript();
            var currencies = currency == CurrencyCode.UnitedStatesDollar || !alsoInDollars ? new[] { currency } : new[] { CurrencyCode.UnitedStatesDollar, currency };
            foreach (var each in currencies)
            {
                foreach (var holding in state.Holdings)
                {
                    script.Insert("Weight", new WeightDto { ModelId = ModelId, AssetId = AssetIdOf(holding.Ticker, each), Fraction = Math.Round(holding.Weight * (relative ? 1m : state.StockShare), 6, MidpointRounding.ToZero) });
                }
            }

            return script;
        }

        /// <summary>
        /// The purchases that put the deposit into the Joe 10: each company's share of the stocks, in whole shares, rounded
        /// down.
        /// </summary>
        /// <param name="state">The Joe 10 at a close.</param>
        /// <param name="deposit">The dollars paid in.</param>
        /// <returns>Each purchase.</returns>
        public static IReadOnlyList<(string Ticker, decimal Shares, decimal Price)> Purchases(Joe10State state, decimal deposit)
        {
            ArgumentNullException.ThrowIfNull(state);
            return state.Holdings
                .Select(holding => (holding.Ticker, Shares: Math.Floor(deposit * state.StockShare * holding.Weight / holding.Price), holding.Price))
                .Where(purchase => purchase.Shares > 0m)
                .ToArray();
        }

        /// <summary>
        /// The asset for a ticker.
        /// </summary>
        /// <param name="ticker">The ticker.</param>
        /// <returns>The asset's node ID.</returns>
        public static Guid AssetIdOf(string ticker) => KeyFor($"asset/{ticker}");

        /// <summary>Adds every fixed currency (<see cref="CurrencyAssets"/>), and the account's currency if it isn't one.</summary>
        /// <param name="script">The script.</param>
        /// <param name="currency">The account's currency.</param>
        internal static void InsertCurrencies(LedgerScript script, string currency)
        {
            foreach (var fixedCurrency in CurrencyAssets.All)
            {
                InsertCash(script, fixedCurrency.Code);
            }

            if (CurrencyAssets.IdOf(currency) is null)
            {
                InsertCash(script, currency);
            }
        }

        /// <summary>Adds a currency's cash: its node, asset, cash row and currency symbol.</summary>
        /// <param name="script">The script.</param>
        /// <param name="currency">The currency.</param>
        internal static void InsertCash(LedgerScript script, string currency)
        {
            var cashId = CashIdOf(currency);
            var name = CurrencyAssets.All.FirstOrDefault(each => each.Code == currency).Name ?? currency;
            script
                .Insert("Node", new NodeDto { NodeId = cashId, DisplayName = currency, FullName = name, NodeStatus = NodeStatus.Active, NodeType = NodeType.Asset })
                .Insert("Asset", new AssetDto { AssetId = cashId, AssetType = AssetType.Cash, QuoteCurrency = currency, QuantityFactor = ValueFactor.One, PriceFactor = ValueFactor.One })
                .Insert("Cash", new CashDto { AssetId = cashId, CashType = CashType.Currency, CurrencyCode = currency })
                .Insert("Symbol", new SymbolDto { Scheme = SymbolScheme.Currency, Code = currency, Currency = currency, NodeId = cashId });
        }

        /// <summary>Adds a security's listing in a currency: its node, asset, kind and ticker.</summary>
        /// <param name="script">The script.</param>
        /// <param name="ticker">The ticker.</param>
        /// <param name="fullName">Its name.</param>
        /// <param name="assetType">Equity or fund.</param>
        /// <param name="currency">The currency it is quoted in.</param>
        internal static void InsertListing(LedgerScript script, string ticker, string fullName, AssetType assetType, string currency)
        {
            var assetId = AssetIdOf(ticker, currency);
            script
                .Insert("Node", new NodeDto { NodeId = assetId, DisplayName = ticker, FullName = fullName, NodeStatus = NodeStatus.Active, NodeType = NodeType.Asset })
                .Insert("Asset", new AssetDto { AssetId = assetId, AssetType = assetType, QuoteCurrency = currency, QuantityFactor = ValueFactor.One, PriceFactor = ValueFactor.One });
            if (assetType == AssetType.Fund)
            {
                script.Insert("Fund", new FundDto { AssetId = assetId, FundType = FundType.ExchangeTradedFund });
            }
            else
            {
                script.Insert("Equity", new EquityDto { AssetId = assetId, EquityType = EquityType.CommonStock });
            }

            script.Insert("Symbol", new SymbolDto { Scheme = SymbolScheme.Ticker, Code = ticker, Currency = currency, NodeId = assetId });
        }

        /// <summary>
        /// A fixed-weights model, fully invested (founder, December 7, 2026: only a personal index has a volatility target).
        /// </summary>
        internal static ModelDto ModelOf(Guid modelId, string name) =>
            new() { ModelId = modelId, Name = name, ModelKind = ModelKind.FixedWeights, CashRule = CashRule.None, Band = 0.005m };

        // A name-based key (RFC 9562, version 8: SHA-256 of a fixed prefix and the name), so the same name always gives the
        // same key.
        internal static Guid KeyFor(string name)
        {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"tangent-atlas/test-data/joe10/{name}"));
            hash[6] = (byte)((hash[6] & 0x0F) | 0x80);
            hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
            return new Guid(hash.AsSpan(0, 16), bigEndian: true);
        }

        private static TransactionMessage Deposit(Joe10State state, decimal deposit, string currency)
        {
            var cash = new CashMovementEvent
            {
                AccountId = AccountId,
                TradeDate = DateOnly.FromDateTime(state.Close.Date),
                Method = CashMethod.Ach,
                Items = [new ActivityItem(CashIdOf(currency), deposit, deposit)],
            };
            return Transaction("deposit", EventMessages.From(cash, KeyFor("deposit"), EventSource.Simulator, "joe10-deposit", state.Close.AddHours(-6.5), state.Close));
        }

        private static TransactionMessage Transaction(string name, params EventMessage[] events) =>
            new() { TransactionId = KeyFor($"transaction/{name}"), Events = events };
    }
}
