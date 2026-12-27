// <copyright file="PlayMoneyBook.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Security.Cryptography;
    using System.Threading;
    using System.Threading.Tasks;
    using TangentAtlas.Brokers;
    using TangentAtlas.PlayMoney.Storage;

    /// <summary>
    /// The Play Money Brokerage's books: its securities and their prices, its customers, accounts, orders and transactions, and
    /// the rules a real broker keeps (the trading day, the cutoffs, enough cash, enough shares).  It is the broker itself, as
    /// <see cref="IBroker"/> and <see cref="IPlayMoneyAccounts"/>, in one process; the Brokerage's service hosts it, and its
    /// conformance tests run against it directly.  It knows nothing of the ledger.
    /// </summary>
    /// <remarks>
    /// One lock guards everything; every operation is short and does no I/O.  Prices and the close come from outside (the price
    /// engine, or a test): <see cref="SetPrice"/> moves a price, and
    /// <see cref="CloseTheDay(DateOnly, IReadOnlyDictionary{string, decimal})"/> settles a day's market-on-close orders at its
    /// official closes.
    /// </remarks>
    public sealed class PlayMoneyBook : IBroker, IPlayMoneyAccounts
    {
        /// <summary>The longest key a movement of cash or shares may carry: what the books keep it in.</summary>
        public const int MaximumRequestKeyLength = 64;

        private const string SequenceName = "Sequence";
        private readonly Lock gate = new();
        private readonly TimeProvider clock;
        private readonly PlayMoneyOptions options;
        private readonly TimeZoneInfo zone;
        private readonly Dictionary<string, BrokerSecurity> securities = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Price> prices = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Customer> customersByKey = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Customer> customersById = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Account> accounts = new(StringComparer.Ordinal);
        private readonly Dictionary<string, StoredPreview> previews = new(StringComparer.Ordinal);
        private readonly HashSet<string> changedSecurities = new(StringComparer.Ordinal);
        private readonly HashSet<string> changedPrices = new(StringComparer.Ordinal);
        private readonly HashSet<string> changedCustomers = new(StringComparer.Ordinal);
        private readonly HashSet<string> changedAccounts = new(StringComparer.Ordinal);
        private readonly HashSet<Order> changedOrders = [];
        private readonly List<TransactionRow> newTransactions = [];
        private readonly HashSet<CorporateActionRow> corporateActions = [];
        private readonly List<CorporateActionRow> newCorporateActions = [];
        private long sequence;

        /// <summary>Initializes a new instance of the <see cref="PlayMoneyBook"/> class.</summary>
        /// <param name="clock">The clock: the system's, or a test's.</param>
        /// <param name="options">How it behaves.</param>
        public PlayMoneyBook(TimeProvider clock, PlayMoneyOptions options)
        {
            ArgumentNullException.ThrowIfNull(clock);
            ArgumentNullException.ThrowIfNull(options);
            this.clock = clock;
            this.options = options;
            this.zone = TimeZoneInfo.FindSystemTimeZoneById(options.MarketTimeZone);
            this.Limits = new BrokerLimits
            {
                OrderTypes = options.TakesMarketOrders ? new HashSet<BrokerOrderType> { BrokerOrderType.Market, BrokerOrderType.MarketOnClose } : new HashSet<BrokerOrderType> { BrokerOrderType.MarketOnClose },
                Durations = new HashSet<BrokerDuration> { BrokerDuration.Day },
                MaximumOrdersPerRequest = options.MaximumOrdersPerRequest,
                MaximumQuotesPerRequest = options.MaximumQuotesPerRequest,
                MaximumDateRangeDays = options.MaximumDateRangeDays,
                MarketTimeZone = options.MarketTimeZone,
                MarketOnCloseCutoff = options.MarketOnCloseCutoff,
                MarketClose = options.MarketClose,
                KeepsClientOrderId = options.KeepsClientOrderId,
                PreviewsAtBroker = options.PreviewsAtBroker,
                TransactionRevisionDays = 5,   // a late close settles its own day, at most a long weekend back
                SettlementCurrency = options.SettlementCurrency,
            };
        }

        /// <inheritdoc/>
        public BrokerLimits Limits { get; }

        /// <summary>Gets the Brokerage's day, in the market's time zone.</summary>
        public DateOnly Today => this.LocalDate(this.clock.GetUtcNow());

        /// <summary>Gets the time of day in the market's time zone.</summary>
        public TimeOnly TimeOfDay => this.LocalTime(this.clock.GetUtcNow());

        /// <summary>Gets a value indicating whether prices move now: a trading day, from the first minute they are read to the last.</summary>
        public bool PricesMove
        {
            get
            {
                var now = this.clock.GetUtcNow();
                return this.IsTradingDay(now) && this.LocalTime(now) >= this.options.PricesFrom && !this.HasEnded(this.LocalDate(now));
            }
        }

        /// <summary>Adds a security to the Brokerage's list, or replaces its description.</summary>
        /// <param name="security">The security.</param>
        public void AddSecurity(BrokerSecurity security)
        {
            ArgumentNullException.ThrowIfNull(security);
            lock (this.gate)
            {
                if (!this.securities.TryGetValue(security.Id, out var known) || known != security)
                {
                    this.securities[security.Id] = security;
                    this.changedSecurities.Add(security.Id);
                }
            }
        }

        /// <summary>
        /// Sets a security's close from the price feed, before the day: its last price and its close both become the close.  Unlike
        /// the day's prices, a close is kept in the database.
        /// </summary>
        /// <param name="securityId">The security.</param>
        /// <param name="close">The close.</param>
        /// <param name="day">The day it is from.</param>
        public void SetClose(string securityId, decimal close, DateOnly day)
        {
            lock (this.gate)
            {
                if (this.securities.ContainsKey(securityId))
                {
                    this.prices[securityId] = new Price(close, close, this.CloseTime(day), BrokerQuoteKind.Close);
                    this.changedPrices.Add(securityId);
                }
            }
        }

        /// <summary>
        /// Moves many prices at once (the price engine's reading).  They are for show and for sizing orders; no market-on-close
        /// order fills at them.  Prices of securities the Brokerage doesn't list are ignored.  The day's prices are not kept in the database:
        /// after a restart they start again from the close.  Prices older than the one a security has are ignored: before the
        /// day's first delayed prices, the feed still answers with the day before's.
        /// </summary>
        /// <param name="lasts">The prices, by security.</param>
        /// <param name="asOf">When they were the market's: a delayed price's own time, not when it was read.</param>
        public void SetPrices(IEnumerable<KeyValuePair<string, decimal>> lasts, DateTimeOffset asOf)
        {
            ArgumentNullException.ThrowIfNull(lasts);
            lock (this.gate)
            {
                foreach (var (securityId, last) in lasts)
                {
                    var previous = this.prices.GetValueOrDefault(securityId);
                    if (this.securities.ContainsKey(securityId) && !(previous?.Time > asOf))
                    {
                        this.prices[securityId] = new Price(last, previous?.Close, asOf, BrokerQuoteKind.Delayed);
                    }
                }
            }
        }

        /// <summary>Gets every security's last price.</summary>
        /// <returns>The prices, by security.</returns>
        public IReadOnlyList<KeyValuePair<string, decimal>> LastPrices()
        {
            lock (this.gate)
            {
                return this.prices.Select(p => new KeyValuePair<string, decimal>(p.Key, p.Value.Last)).ToList();
            }
        }

        /// <summary>Says whether a day is a trading day (not a weekend or a holiday).</summary>
        /// <param name="day">The day.</param>
        /// <returns>True if it is.</returns>
        public bool IsTradingDay(DateOnly day) => day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !this.options.Holidays.Contains(day);

        /// <summary>Says whether a day's prices have stopped.</summary>
        /// <param name="day">The day.</param>
        /// <returns>True once the last minute of its prices has passed.</returns>
        public bool HasEnded(DateOnly day) => this.IsPast(day, this.On(day, this.options.PricesUntil).AddMinutes(1));

        /// <summary>Says whether a day may be settled: its official close may be read, and its orders filled at it.</summary>
        /// <param name="day">The day.</param>
        /// <returns>True from the settlement time (5:00 pm, three hours earlier on an early close).</returns>
        public bool IsSettling(DateOnly day) => this.IsPast(day, this.On(day, this.options.SettleAt));

        /// <summary>Moves a security's price, now.</summary>
        /// <param name="securityId">The security.</param>
        /// <param name="last">The price.</param>
        public void SetPrice(string securityId, decimal last)
        {
            lock (this.gate)
            {
                if (!this.securities.ContainsKey(securityId))
                {
                    throw new ArgumentException($"There is no security {securityId}.", nameof(securityId));
                }

                this.prices[securityId] = new Price(last, this.prices.GetValueOrDefault(securityId)?.Close, this.clock.GetUtcNow(), BrokerQuoteKind.Delayed);
            }
        }

        /// <summary>
        /// Settles the day with no feed to give the official closes: each security's last price is its close.
        /// </summary>
        public void CloseTheDay()
        {
            lock (this.gate)
            {
                foreach (var (securityId, price) in this.prices.ToList())
                {
                    this.prices[securityId] = price with { Close = price.Last };
                    this.changedPrices.Add(securityId);
                }

                this.Settle(this.Today, _ => true);
            }
        }

        /// <summary>
        /// Settles a day at its official closes (founder, December 12 and 16: orders fill at the official close, never at a price
        /// read during the day): each security with a close is priced at it, stamped at the day's close, and its orders are
        /// settled there.  An order whose security has no close yet waits for it until 8:00 am on the next market day, then expires.
        /// However late the close comes, the trade is the day's own: its price, and its date.
        /// </summary>
        /// <param name="day">The day, in the market's time zone.</param>
        /// <param name="closes">The day's official closes, by security.</param>
        public void CloseTheDay(DateOnly day, IReadOnlyDictionary<string, decimal> closes)
        {
            ArgumentNullException.ThrowIfNull(closes);
            lock (this.gate)
            {
                var at = this.CloseTime(day);
                foreach (var (securityId, close) in closes)
                {
                    if (close > 0m && this.securities.ContainsKey(securityId))
                    {
                        this.prices[securityId] = new Price(close, close, at, BrokerQuoteKind.Close);
                        this.changedPrices.Add(securityId);
                    }
                }

                this.Settle(day, closes.ContainsKey);
            }
        }

        /// <summary>
        /// The earliest day that is over with orders entered on it still open: the day to settle.  A Brokerage that wasn't
        /// running at the close, or restarted since, settles that day when it next runs, however late, at that day's official closes.
        /// </summary>
        /// <returns>The day, or null when every past day is settled.</returns>
        public DateOnly? UnsettledDay()
        {
            lock (this.gate)
            {
                return this.accounts.Values
                    .SelectMany(account => account.Orders)
                    .Where(order => order.IsOpen)
                    .Select(order => this.LocalDate(order.EnteredAt))
                    .Where(this.IsSettling)
                    .Order()
                    .Cast<DateOnly?>()
                    .FirstOrDefault();
            }
        }

        /// <summary>Says whether a day's official closes have been waited for long enough: into the next market day's morning.</summary>
        /// <param name="day">The day.</param>
        /// <returns>True once an order still without its close expires.</returns>
        public bool IsCloseOverdue(DateOnly day)
        {
            var next = day.AddDays(1);
            while (!this.IsTradingDay(next))
            {
                next = next.AddDays(1);
            }

            return this.IsPast(next, this.options.LateCloseUntil);
        }

        /// <summary>Pays today's cash dividend to every account holding the security: once, however often the day is loaded.</summary>
        /// <param name="securityId">The security.</param>
        /// <param name="perShare">The dividend per share.</param>
        public void PayDividend(string securityId, decimal perShare)
        {
            lock (this.gate)
            {
                if (!this.IsFirst(BrokerTransactionKind.Dividend, securityId))
                {
                    return;
                }

                var now = this.clock.GetUtcNow();
                foreach (var account in this.accounts.Values)
                {
                    if (account.Positions.TryGetValue(securityId, out var held) && held > 0)
                    {
                        var amount = Math.Round(held * perShare, 2, MidpointRounding.ToEven);
                        account.Cash += amount;
                        this.Record(account, this.NewTransaction(BrokerTransactionKind.Dividend, now, securityId, 0, amount, null, Invariant($"Dividend of {perShare} a share on {held} {this.Symbol(securityId)}")), null);
                    }
                }
            }
        }

        /// <summary>
        /// Splits a security today: each share becomes <paramref name="ratio"/> shares; a fraction left over is paid in cash.
        /// Done once, however often the day is loaded.
        /// </summary>
        /// <param name="securityId">The security.</param>
        /// <param name="ratio">New shares per old share (one half for a one-for-two reverse split).</param>
        public void Split(string securityId, decimal ratio)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ratio);
            lock (this.gate)
            {
                if (!this.IsFirst(BrokerTransactionKind.Split, securityId))
                {
                    return;
                }

                var now = this.clock.GetUtcNow();
                if (this.prices.TryGetValue(securityId, out var price))
                {
                    this.prices[securityId] = price with { Last = price.Last / ratio, Close = price.Close / ratio, Time = now };
                    this.changedPrices.Add(securityId);
                }

                var newPrice = this.prices.TryGetValue(securityId, out var split) ? split.Last : 0m;
                foreach (var account in this.accounts.Values)
                {
                    if (account.Positions.TryGetValue(securityId, out var held) && held > 0)
                    {
                        var exact = held * ratio;
                        var whole = Math.Floor(exact);
                        var cashInLieu = Math.Round((exact - whole) * newPrice, 2, MidpointRounding.ToEven);
                        account.SetPosition(securityId, whole);
                        account.Cash += cashInLieu;
                        this.Record(account, this.NewTransaction(BrokerTransactionKind.Split, now, securityId, whole - held, cashInLieu, null, Invariant($"Split {ratio} for 1: {held} {this.Symbol(securityId)} became {whole}")), null);
                    }
                }
            }
        }

        /// <summary>Tells an account to misbehave once (broker-design.md §10).</summary>
        /// <param name="account">The account.</param>
        /// <param name="misbehavior">How.</param>
        public void Misbehave(BrokerAccountId account, PlayMoneyMisbehavior misbehavior)
        {
            ArgumentNullException.ThrowIfNull(account);
            lock (this.gate)
            {
                if (!this.accounts.TryGetValue(account.Number, out var found))
                {
                    throw new ArgumentException($"There is no account {account.Number}.", nameof(account));
                }

                if (misbehavior == PlayMoneyMisbehavior.ExpireSignIn)
                {
                    this.customersById[found.CustomerId].TokenHash = Hash(NewToken());
                    this.changedCustomers.Add(found.CustomerId);
                }
                else
                {
                    found.Misbehaviors.Add(misbehavior);
                }
            }
        }

        /// <summary>
        /// Takes the rows changed since the last call, for the store to save.  Rows are taken under the lock, so saving them in the
        /// order taken keeps the database in the order things happened.
        /// </summary>
        /// <returns>The changed rows.</returns>
        public PlayMoneySnapshot TakeChanges()
        {
            lock (this.gate)
            {
                var positions = new List<PositionRow>();
                var accounts = new List<AccountRow>();
                foreach (var number in this.changedAccounts)
                {
                    var account = this.accounts[number];
                    accounts.Add(new AccountRow(account.Number, account.Name, account.CustomerId, account.Cash, account.IsMargin, account.MarginLimit));
                    positions.AddRange(account.Positions.Select(p => new PositionRow(number, p.Key, p.Value)));
                    positions.AddRange(account.RemovedPositions.Where(s => !account.Positions.ContainsKey(s)).Select(s => new PositionRow(number, s, 0m)));
                    account.RemovedPositions.Clear();
                }

                var changes = new PlayMoneySnapshot(
                    this.changedSecurities.Select(id => this.securities[id]).Select(s => new SecurityRow(s.Id, s.Symbol, s.Name, (int)s.Kind, s.Exchange, s.Currency)).ToList(),
                    this.changedPrices.Select(id => (Id: id, Price: this.prices[id])).Select(p => new PriceRow(p.Id, p.Price.Last, p.Price.Close, p.Price.Time)).ToList(),
                    this.changedCustomers.Select(id => this.customersById[id]).Select(c => new CustomerRow(c.Id, c.Key, c.TokenHash)).ToList(),
                    accounts,
                    positions,
                    this.changedOrders.Select(o => new OrderRow(o.OrderId, o.AccountNumber, o.ClientOrderId, o.SecurityId, (int)o.Side, o.Quantity, (int)o.Type, (int)o.Duration, (int)o.Status, o.EnteredAt, o.Reason, o.FillPartly)).ToList(),
                    this.changedOrders.SelectMany(o => o.Executions.Select(e => new ExecutionRow(e.ExecutionId, o.OrderId, e.Quantity, e.Price, e.Time))).ToList(),
                    [.. this.newTransactions],
                    [new CounterRow(SequenceName, this.sequence)],
                    [.. this.newCorporateActions]);
                this.changedSecurities.Clear();
                this.changedPrices.Clear();
                this.changedCustomers.Clear();
                this.changedAccounts.Clear();
                this.changedOrders.Clear();
                this.newTransactions.Clear();
                this.newCorporateActions.Clear();
                return changes;
            }
        }

        /// <summary>Loads the books from the store's rows.  Only an empty book can be loaded.</summary>
        /// <param name="rows">Every row.</param>
        public void Restore(PlayMoneySnapshot rows)
        {
            ArgumentNullException.ThrowIfNull(rows);
            lock (this.gate)
            {
                if (this.securities.Count + this.customersById.Count + this.accounts.Count > 0)
                {
                    throw new InvalidOperationException("Only an empty book can be loaded.");
                }

                foreach (var row in rows.Securities)
                {
                    this.securities.Add(row.SecurityId, new BrokerSecurity(row.SecurityId, row.Symbol, row.Name, (BrokerSecurityKind)row.Kind, row.Exchange, row.Currency));
                }

                foreach (var row in rows.Prices)
                {
                    this.prices.Add(row.SecurityId, new Price(row.Last, row.Close, row.Time, BrokerQuoteKind.Close));
                }

                foreach (var row in rows.Customers)
                {
                    var customer = new Customer(row.CustomerId, row.CustomerKey) { TokenHash = row.TokenHash };
                    this.customersById.Add(customer.Id, customer);
                    this.customersByKey.Add(customer.Key, customer);
                }

                foreach (var row in rows.Accounts)
                {
                    this.accounts.Add(row.AccountNumber, new Account(row.AccountNumber, row.Name, row.CustomerId) { Cash = row.Cash, IsMargin = row.IsMargin, MarginLimit = row.MarginLimit });
                }

                foreach (var row in rows.Positions.Where(p => p.Quantity != 0))
                {
                    this.accounts[row.AccountNumber].Positions[row.SecurityId] = row.Quantity;
                }

                var executions = rows.Executions.ToLookup(e => e.OrderId, StringComparer.Ordinal);
                foreach (var row in rows.Orders.OrderBy(o => o.EnteredAt).ThenBy(o => o.OrderId.Length).ThenBy(o => o.OrderId, StringComparer.Ordinal))
                {
                    var request = new BrokerOrderRequest(row.ClientOrderId, row.SecurityId, (BrokerSide)row.Side, row.Quantity, (BrokerOrderType)row.Type, (BrokerDuration)row.Duration);
                    var order = new Order(row.OrderId, row.AccountNumber, request, row.EnteredAt) { Status = (BrokerOrderStatus)row.Status, Reason = row.Reason, FillPartly = row.FillPartly };
                    order.Executions.AddRange(executions[row.OrderId].OrderBy(e => e.Time).ThenBy(e => e.ExecutionId.Length).ThenBy(e => e.ExecutionId, StringComparer.Ordinal).Select(e => new BrokerExecution(e.ExecutionId, e.Quantity, e.Price, e.Time)));
                    this.accounts[row.AccountNumber].Orders.Add(order);
                }

                foreach (var row in rows.Transactions.OrderBy(t => t.Time).ThenBy(t => t.TransactionId.Length).ThenBy(t => t.TransactionId, StringComparer.Ordinal))
                {
                    var account = this.accounts[row.AccountNumber];
                    var transaction = new BrokerTransaction(row.TransactionId, (BrokerTransactionKind)row.Kind, row.TradeDate, row.SettlementDate, row.SecurityId, row.Quantity, row.Amount, row.Fees, row.OrderId, row.Description, row.Time);
                    account.Transactions.Add(transaction);
                    if (row.RequestKey is not null)
                    {
                        account.Requests.Add(row.RequestKey, transaction);
                    }
                }

                this.corporateActions.UnionWith(rows.CorporateActions);
                this.sequence = rows.Counters.FirstOrDefault(c => c.Name == SequenceName)?.Value ?? 0;
            }
        }

        /// <inheritdoc/>
        public Task<BrokerConnection> OpenCustomerAsync(string customerKey, CancellationToken cancellationToken)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(customerKey);
            lock (this.gate)
            {
                if (!this.customersByKey.TryGetValue(customerKey, out var customer))
                {
                    customer = new Customer(this.NextId("C"), customerKey);
                    this.customersByKey.Add(customerKey, customer);
                    this.customersById.Add(customer.Id, customer);
                }

                // Each sign-in is a new token; the Brokerage keeps only its hash, and the one before stops working.
                var token = NewToken();
                customer.TokenHash = Hash(token);
                this.changedCustomers.Add(customer.Id);
                return Task.FromResult(new BrokerConnection(customer.Id, token));
            }
        }

        /// <inheritdoc/>
        public Task<BrokerAccount> OpenAccountAsync(BrokerConnection connection, BrokerAccountId account, string name, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(account);
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            lock (this.gate)
            {
                var customer = this.Authenticate(connection);
                if (this.accounts.TryGetValue(account.Number, out var existing))
                {
                    if (existing.CustomerId != customer.Id)
                    {
                        throw Refused($"The account number {account.Number} is taken.");
                    }
                }
                else
                {
                    existing = new Account(account.Number, name, customer.Id);
                    this.accounts.Add(account.Number, existing);
                    this.changedAccounts.Add(existing.Number);
                }

                return Task.FromResult(this.Describe(existing));
            }
        }

        /// <inheritdoc/>
        public Task<BrokerAccount> SetMarginAsync(BrokerConnection connection, BrokerAccountId account, bool isMargin, decimal marginLimit, CancellationToken cancellationToken)
        {
            lock (this.gate)
            {
                var found = this.Find(connection, account);
                if (marginLimit < 0)
                {
                    throw Refused("A margin limit can't be less than zero.");
                }

                if (!isMargin && marginLimit != 0)
                {
                    throw Refused("A cash account has no margin limit.");
                }

                if (found.Cash < -marginLimit)
                {
                    throw Refused(Invariant($"The account owes {-found.Cash}: its margin limit can't be less."));
                }

                found.IsMargin = isMargin;
                found.MarginLimit = marginLimit;
                this.changedAccounts.Add(found.Number);
                return Task.FromResult(this.Describe(found));
            }
        }

        /// <inheritdoc/>
        public Task<BrokerTransaction> MoveCashAsync(BrokerConnection connection, BrokerAccountId account, string requestKey, decimal amount, CancellationToken cancellationToken)
        {
            lock (this.gate)
            {
                return Task.FromResult(this.Move(connection, account, [new BrokerTransfer(requestKey, null, amount)])[0]);
            }
        }

        /// <inheritdoc/>
        public Task<BrokerTransaction> MoveSharesAsync(BrokerConnection connection, BrokerAccountId account, string requestKey, string securityId, decimal quantity, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(securityId);
            lock (this.gate)
            {
                return Task.FromResult(this.Move(connection, account, [new BrokerTransfer(requestKey, securityId, quantity)])[0]);
            }
        }

        /// <inheritdoc/>
        public Task<IReadOnlyList<BrokerTransaction>> MoveAsync(BrokerConnection connection, BrokerAccountId account, IReadOnlyList<BrokerTransfer> transfers, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(transfers);
            lock (this.gate)
            {
                return Task.FromResult(this.Move(connection, account, transfers));
            }
        }

        /// <inheritdoc/>
        public Task<IReadOnlyList<BrokerAccount>> GetAccountsAsync(BrokerConnection connection, CancellationToken cancellationToken)
        {
            lock (this.gate)
            {
                var customer = this.Authenticate(connection);
                IReadOnlyList<BrokerAccount> found = this.accounts.Values.Where(a => a.CustomerId == customer.Id).OrderBy(a => a.Number, StringComparer.Ordinal).Select(this.Describe).ToList();
                return Task.FromResult(found);
            }
        }

        /// <inheritdoc/>
        public Task<BrokerAccountState> GetAccountStateAsync(BrokerConnection connection, BrokerAccountId account, CancellationToken cancellationToken)
        {
            lock (this.gate)
            {
                var found = this.Find(connection, account);
                var positions = found.Positions.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => new BrokerPosition(p.Key, p.Value)).ToList();
                return Answer(found, new BrokerAccountState(account, this.clock.GetUtcNow(), found.Cash, positions));
            }
        }

        /// <inheritdoc/>
        public Task<BrokerPage<BrokerTransaction>> GetTransactionsAsync(BrokerConnection connection, BrokerAccountId account, BrokerDateRange range, string? pageToken, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(range);
            lock (this.gate)
            {
                var found = this.Find(connection, account);
                this.CheckRange(range);
                var items = found.Transactions.Where(t => range.Contains(t.TradeDate)).ToList();
                return Answer(found, this.Page(items, pageToken));
            }
        }

        /// <inheritdoc/>
        public Task<BrokerPage<BrokerOrder>> GetOrdersAsync(BrokerConnection connection, BrokerAccountId account, BrokerDateRange range, string? pageToken, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(range);
            lock (this.gate)
            {
                var found = this.Find(connection, account);
                this.CheckRange(range);
                var items = found.Orders.Where(o => range.Contains(this.LocalDate(o.EnteredAt))).Select(this.Describe).ToList();
                return Answer(found, this.Page(items, pageToken));
            }
        }

        /// <inheritdoc/>
        public Task<IReadOnlyList<BrokerPreview>> PreviewAsync(BrokerConnection connection, BrokerAccountId account, IReadOnlyList<BrokerOrderRequest> orders, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(orders);
            lock (this.gate)
            {
                var found = this.Find(connection, account);
                this.CheckCount(orders.Count);
                var now = this.clock.GetUtcNow();
                var pending = Pending.Of(found, this.prices);
                var answers = new List<BrokerPreview>(orders.Count);
                foreach (var request in orders)
                {
                    var refusals = this.Check(found, request, pending, now);
                    var price = this.prices.TryGetValue(request.SecurityId, out var p) ? p.Last : 0m;
                    var amount = request.Side == BrokerSide.Buy ? -request.Quantity * price : request.Quantity * price;
                    if (refusals.Count == 0)
                    {
                        pending.Add(request, price);
                    }

                    string? previewId = null;
                    var expiresAt = now + this.options.PreviewLifetime;
                    if (this.options.PreviewsAtBroker)
                    {
                        previewId = this.NextId("PV");
                        this.previews.Add(previewId, new StoredPreview(found.Number, request, refusals.Count == 0, expiresAt));
                    }

                    answers.Add(new BrokerPreview(request, refusals, [], amount, 0m, previewId, expiresAt));
                }

                return Answer<IReadOnlyList<BrokerPreview>>(found, answers);
            }
        }

        /// <inheritdoc/>
        public Task<IReadOnlyList<BrokerPlacement>> PlaceAsync(BrokerConnection connection, BrokerAccountId account, IReadOnlyList<BrokerPreview> approved, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(approved);
            lock (this.gate)
            {
                var found = this.Find(connection, account);
                this.CheckCount(approved.Count);
                var now = this.clock.GetUtcNow();
                var answers = new List<BrokerPlacement>(approved.Count);
                foreach (var preview in approved)
                {
                    answers.Add(this.Place(found, preview, now));
                }

                return Answer<IReadOnlyList<BrokerPlacement>>(found, answers);
            }
        }

        /// <inheritdoc/>
        public Task<BrokerCancellation> CancelAsync(BrokerConnection connection, BrokerAccountId account, string orderId, CancellationToken cancellationToken)
        {
            lock (this.gate)
            {
                var found = this.Find(connection, account);
                var order = found.Orders.Find(o => o.OrderId == orderId) ?? throw Refused($"There is no order {orderId} in account {found.Number}.");
                var now = this.clock.GetUtcNow();
                BrokerCancellation answer;
                if (!order.IsOpen)
                {
                    answer = new BrokerCancellation(order.OrderId, order.Status, $"The order is already {order.Status}.");
                }
                else if (this.IsTradingDay(now) && this.LocalTime(now) >= this.On(this.LocalDate(now), this.options.MarketOnCloseCutoff))
                {
                    answer = new BrokerCancellation(order.OrderId, order.Status, Invariant($"Market-on-close orders can't be cancelled after {this.On(this.LocalDate(now), this.options.MarketOnCloseCutoff):h:mm tt}."));
                }
                else
                {
                    order.Status = BrokerOrderStatus.Cancelled;
                    this.changedOrders.Add(order);
                    answer = new BrokerCancellation(order.OrderId, order.Status, null);
                }

                return Answer(found, answer);
            }
        }

        /// <inheritdoc/>
        public Task<IReadOnlyList<BrokerSecurity>> FindSecuritiesAsync(BrokerConnection connection, string search, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(search);
            lock (this.gate)
            {
                this.Authenticate(connection);
                var term = search.Trim();
                if (term.Length == 0)
                {
                    return Task.FromResult<IReadOnlyList<BrokerSecurity>>([]);
                }

                IReadOnlyList<BrokerSecurity> found = this.securities.Values
                    .Select(s => (Security: s, Rank: Rank(s, term)))
                    .Where(x => x.Rank < 3)
                    .OrderBy(x => x.Rank).ThenBy(x => x.Security.Symbol, StringComparer.Ordinal)
                    .Take(20)
                    .Select(x => x.Security)
                    .ToList();
                return Task.FromResult(found);
            }
        }

        /// <inheritdoc/>
        public Task<IReadOnlyList<BrokerQuote>> GetQuotesAsync(BrokerConnection connection, IReadOnlyCollection<string> securityIds, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(securityIds);
            lock (this.gate)
            {
                this.Authenticate(connection);
                if (securityIds.Count > this.options.MaximumQuotesPerRequest)
                {
                    throw Refused(Invariant($"At most {this.options.MaximumQuotesPerRequest} securities a request."));
                }

                IReadOnlyList<BrokerQuote> found = securityIds
                    .Where(id => this.securities.ContainsKey(id) && this.prices.ContainsKey(id))
                    .Select(id => this.Quote(id))
                    .ToList();
                return Task.FromResult(found);
            }
        }

        private static TransactionRow ToRow(string accountNumber, BrokerTransaction transaction, string? requestKey) => new(
            transaction.TransactionId,
            accountNumber,
            (int)transaction.Kind,
            transaction.TradeDate,
            transaction.SettlementDate,
            transaction.SecurityId,
            transaction.Quantity,
            transaction.Amount,
            transaction.Fees,
            transaction.OrderId,
            transaction.Description,
            transaction.Time,
            requestKey);

        private static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24));

        private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));

        // A key too long for the books is refused here: taken, it could never be saved, and nothing after it would be either.
        private static void CheckRequestKey(string requestKey)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(requestKey);
            if (requestKey.Length > MaximumRequestKeyLength)
            {
                throw Refused(Invariant($"The request's key is {requestKey.Length} characters long; the most is {MaximumRequestKeyLength}."));
            }
        }

        private static BrokerException Refused(string reason) => new(new BrokerFailure(BrokerFailureKind.Refused, reason));

        /// <summary>
        /// A trade's money, to the cent, as a broker settles it.  A close can have more than two decimals (337.932); the ledger
        /// rounds the same way (<c>OrderBook.Lines</c>), so the two books agree.
        /// </summary>
        private static decimal Money(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);

        private static string Invariant(FormattableString text) => FormattableString.Invariant(text);

        private static Task<T> Answer<T>(Account account, T answer)
        {
            if (account.Take(PlayMoneyMisbehavior.LoseNextAnswer))
            {
                throw new BrokerException(new BrokerFailure(BrokerFailureKind.Unknown, "The answer was lost, on request, for testing."));
            }

            return Task.FromResult(answer);
        }

        private static int Rank(BrokerSecurity security, string term)
        {
            if (string.Equals(security.Symbol, term, StringComparison.OrdinalIgnoreCase))
            {
                return 0;
            }

            if (security.Symbol.StartsWith(term, StringComparison.OrdinalIgnoreCase))
            {
                return 1;
            }

            return security.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ? 2 : 3;
        }

        private BrokerPlacement Place(Account account, BrokerPreview preview, DateTimeOffset now)
        {
            var request = preview.Request;
            if (this.options.KeepsClientOrderId && account.Orders.Find(o => o.ClientOrderId == request.ClientOrderId) is { } already)
            {
                return new BrokerPlacement(request.ClientOrderId, already.OrderId, null);
            }

            if (this.options.PreviewsAtBroker)
            {
                if (preview.PreviewId is null || !this.previews.TryGetValue(preview.PreviewId, out var stored) || stored.AccountNumber != account.Number || stored.Request != request)
                {
                    return Failed(request, "The order was not previewed here.");
                }

                if (stored.Used)
                {
                    return Failed(request, "The preview has already been placed.");
                }

                if (!stored.Accepted)
                {
                    return Failed(request, "The preview refused the order.");
                }

                if (now > stored.ExpiresAt)
                {
                    return Failed(request, "The preview has expired; preview the order again.");
                }

                stored.Used = true;
            }

            var refusals = this.Check(account, request, Pending.Of(account, this.prices), now);
            if (refusals.Count > 0)
            {
                return Failed(request, string.Join(" ", refusals));
            }

            var order = new Order(this.NextId("PM"), account.Number, request, now);
            account.Orders.Add(order);
            this.changedOrders.Add(order);
            if (account.Take(PlayMoneyMisbehavior.RejectNextOrder))
            {
                order.Status = BrokerOrderStatus.Rejected;
                order.Reason = "Rejected on request, for testing.";
            }
            else if (account.Take(PlayMoneyMisbehavior.FillNextOrderPartly))
            {
                order.FillPartly = true;
            }

            if (order.IsOpen && order.Type == BrokerOrderType.Market)
            {
                this.Fill(account, order, order.FillPartly ? Math.Floor(order.Quantity / 2) : order.Quantity, this.prices[order.SecurityId].Last, now);
                if (order.IsOpen)
                {
                    order.Status = BrokerOrderStatus.Expired;
                }
            }

            return new BrokerPlacement(request.ClientOrderId, order.OrderId, null);

            static BrokerPlacement Failed(BrokerOrderRequest request, string reason) => new(request.ClientOrderId, null, new BrokerFailure(BrokerFailureKind.Refused, reason));
        }

        private List<string> Check(Account account, BrokerOrderRequest request, Pending pending, DateTimeOffset now)
        {
            var refusals = new List<string>();
            if (!this.securities.TryGetValue(request.SecurityId, out var security))
            {
                refusals.Add($"There is no security {request.SecurityId}.");
                return refusals;
            }

            if (request.Quantity <= 0 || request.Quantity != Math.Truncate(request.Quantity))
            {
                refusals.Add("The quantity must be a whole number of shares, more than none.");
            }

            if (request.Side is not (BrokerSide.Buy or BrokerSide.Sell))
            {
                refusals.Add("Short sales are not offered.");
            }

            if (!this.Limits.OrderTypes.Contains(request.Type))
            {
                refusals.Add($"{request.Type} orders are not offered.");
            }

            if (!this.Limits.Durations.Contains(request.Duration))
            {
                refusals.Add($"{request.Duration} orders are not offered.");
            }

            if (!this.IsTradingDay(now))
            {
                refusals.Add("The market is closed today.");
            }
            else if (this.LocalTime(now) >= this.On(this.LocalDate(now), this.options.MarketOnCloseCutoff))
            {
                refusals.Add(Invariant($"Market-on-close orders are taken until {this.On(this.LocalDate(now), this.options.MarketOnCloseCutoff):h:mm tt}."));
            }

            if (!this.prices.TryGetValue(request.SecurityId, out var price))
            {
                refusals.Add($"There is no price for {security.Symbol}.");
                return refusals;
            }

            if (refusals.Count > 0)
            {
                return refusals;
            }

            if (request.Side == BrokerSide.Sell)
            {
                var available = account.Held(request.SecurityId) - pending.Selling(request.SecurityId);
                if (request.Quantity > available)
                {
                    refusals.Add(Invariant($"Selling {request.Quantity} {security.Symbol}, but {available} are held and not already being sold."));
                }
            }
            else
            {
                var cost = request.Quantity * price.Last;
                var available = account.Cash + account.MarginLimit - pending.Spending + (this.options.SpendSameDayProceeds ? pending.Proceeds : 0m);
                if (cost > available)
                {
                    refusals.Add(Invariant($"Buying {request.Quantity} {security.Symbol} costs about {cost:0.00}, but {available:0.00} is available."));
                }
            }

            return refusals;
        }

        private void Settle(DateOnly day, Func<string, bool> hasClose)
        {
            var now = this.clock.GetUtcNow();
            var at = day < this.LocalDate(now) ? this.TimeOn(day, this.options.SettleAt) : now;   // a late close's trade is still its own day's
            var isOverdue = this.IsCloseOverdue(day);
            foreach (var account in this.accounts.Values)
            {
                // Sales first, so their proceeds can pay for the purchases (unless the strict setting says not); a purchase
                // the account can't pay for at the closing price is rejected, never left to overdraw it.  Only the day's own
                // orders: one entered since (a later day's) waits for its own close.
                var proceeds = 0m;
                foreach (var order in account.Orders.Where(o => o.IsOpen && this.LocalDate(o.EnteredAt) <= day).OrderBy(o => o.Side == BrokerSide.Buy ? 1 : 0).ToList())
                {
                    if (!hasClose(order.SecurityId) || !this.prices.TryGetValue(order.SecurityId, out var price))
                    {
                        if (isOverdue)
                        {
                            order.Status = BrokerOrderStatus.Expired;
                            order.Reason = $"There was no official close for {this.Symbol(order.SecurityId)} on {day:yyyy-MM-dd}.";
                            this.changedOrders.Add(order);
                        }

                        continue;
                    }

                    var quantity = order.FillPartly ? Math.Floor(order.Quantity / 2) : order.Quantity;
                    var available = account.Cash + account.MarginLimit - (this.options.SpendSameDayProceeds ? 0m : proceeds);
                    var cost = Money(quantity * price.Last);
                    if (order.Side == BrokerSide.Buy && cost > available)
                    {
                        order.Status = BrokerOrderStatus.Rejected;
                        order.Reason = Invariant($"Buying {quantity} {this.Symbol(order.SecurityId)} at the close costs {cost:0.00}, but {available:0.00} is available{(account.IsMargin ? ", with the margin limit" : string.Empty)}.");
                        this.changedOrders.Add(order);
                    }
                    else if (quantity > 0)
                    {
                        var before = account.Cash;
                        this.Fill(account, order, quantity, price.Last, at);
                        proceeds += Math.Max(0m, account.Cash - before);
                    }

                    if (order.IsOpen)
                    {
                        order.Status = BrokerOrderStatus.Expired;
                        this.changedOrders.Add(order);
                    }
                }
            }
        }

        private void Fill(Account account, Order order, decimal quantity, decimal price, DateTimeOffset now)
        {
            var signed = order.Side == BrokerSide.Buy ? quantity : -quantity;
            var amount = -Money(signed * price);
            account.SetPosition(order.SecurityId, account.Held(order.SecurityId) + signed);
            account.Cash += amount;
            order.Executions.Add(new BrokerExecution(this.NextId("EX"), quantity, price, now));
            order.Status = order.FilledQuantity >= order.Quantity ? BrokerOrderStatus.Filled : BrokerOrderStatus.PartlyFilled;
            var verb = order.Side == BrokerSide.Buy ? "Bought" : "Sold";
            this.changedOrders.Add(order);
            this.Record(account, this.NewTransaction(BrokerTransactionKind.Trade, now, order.SecurityId, signed, amount, order.OrderId, Invariant($"{verb} {quantity} {this.Symbol(order.SecurityId)} at {price:0.00####}")), null);
        }

        /// <summary>Notes that a dividend or split of today's is being applied; false when it already was.</summary>
        private bool IsFirst(BrokerTransactionKind kind, string securityId)
        {
            var action = new CorporateActionRow(securityId, this.Today, (int)kind);
            if (!this.corporateActions.Add(action))
            {
                return false;
            }

            this.newCorporateActions.Add(action);
            return true;
        }

        /// <summary>Makes movements together: every one is checked before the first is made, so a refusal leaves the account as it was.</summary>
        private IReadOnlyList<BrokerTransaction> Move(BrokerConnection connection, BrokerAccountId account, IReadOnlyList<BrokerTransfer> transfers)
        {
            foreach (var transfer in transfers)
            {
                CheckRequestKey(transfer.RequestKey);
            }

            var found = this.Find(connection, account);
            var asked = transfers.Where(transfer => !found.Requests.ContainsKey(transfer.RequestKey)).DistinctBy(transfer => transfer.RequestKey, StringComparer.Ordinal).ToList();
            var refusals = this.RefusalsOf(found, asked);
            if (refusals.Count > 0)
            {
                throw Refused(string.Join(" ", refusals));
            }

            if (asked.Count > 0)
            {
                var now = this.clock.GetUtcNow();
                foreach (var transfer in asked)
                {
                    this.Record(found, this.Make(found, transfer, now), transfer.RequestKey);
                }
            }

            IReadOnlyList<BrokerTransaction> made = [.. transfers.Select(transfer => found.Requests[transfer.RequestKey])];
            return asked.Count > 0 ? Answer(found, made).GetAwaiter().GetResult() : made;
        }

        /// <summary>Why movements can't be made, each checked as if the ones before it had been; empty when all can.</summary>
        private List<string> RefusalsOf(Account found, IReadOnlyList<BrokerTransfer> transfers)
        {
            var refusals = new List<string>();
            var cash = found.Cash;
            var shares = new Dictionary<string, decimal>(StringComparer.Ordinal);
            foreach (var (_, securityId, quantity) in transfers)
            {
                if (securityId is null)
                {
                    if (quantity == 0)
                    {
                        refusals.Add("The amount must not be zero.");
                    }
                    else if (quantity < 0 && -quantity > cash + found.MarginLimit)
                    {
                        refusals.Add(Invariant($"Withdrawing {-quantity} but {cash + found.MarginLimit} is available (the cash is {cash})."));
                    }
                    else
                    {
                        cash += quantity;
                    }

                    continue;
                }

                var held = shares.TryGetValue(securityId, out var moved) ? moved : found.Held(securityId);
                if (!this.securities.ContainsKey(securityId))
                {
                    refusals.Add($"There is no security {securityId}.");
                }
                else if (quantity == 0 || quantity != Math.Truncate(quantity))
                {
                    refusals.Add($"{this.Symbol(securityId)}: shares move in whole numbers, not zero.");
                }
                else if (held + quantity < 0)
                {
                    refusals.Add(Invariant($"Moving out {-quantity} {this.Symbol(securityId)} but {held} are held."));
                }
                else
                {
                    shares[securityId] = held + quantity;
                }
            }

            return refusals;
        }

        private BrokerTransaction Make(Account found, BrokerTransfer transfer, DateTimeOffset now)
        {
            if (transfer.SecurityId is not { } securityId)
            {
                var amount = transfer.Quantity;
                found.Cash += amount;
                return this.NewTransaction(amount > 0 ? BrokerTransactionKind.Deposit : BrokerTransactionKind.Withdrawal, now, null, 0, amount, null, amount > 0 ? "Deposit" : "Withdrawal");
            }

            var quantity = transfer.Quantity;
            found.SetPosition(securityId, found.Held(securityId) + quantity);
            return this.NewTransaction(quantity > 0 ? BrokerTransactionKind.SharesIn : BrokerTransactionKind.SharesOut, now, securityId, quantity, 0, null, Invariant($"{(quantity > 0 ? "Received" : "Delivered")} {Math.Abs(quantity)} {this.Symbol(securityId)}"));
        }

        private void Record(Account account, BrokerTransaction transaction, string? requestKey)
        {
            account.Transactions.Add(transaction);
            if (requestKey is not null)
            {
                account.Requests.Add(requestKey, transaction);
            }

            this.changedAccounts.Add(account.Number);
            this.newTransactions.Add(ToRow(account.Number, transaction, requestKey));
        }

        private BrokerTransaction NewTransaction(BrokerTransactionKind kind, DateTimeOffset now, string? securityId, decimal quantity, decimal amount, string? orderId, string description)
        {
            var day = this.LocalDate(now);
            return new BrokerTransaction(this.NextId("TX"), kind, day, day, securityId, quantity, amount, 0m, orderId, description, now);
        }

        private Customer Authenticate(BrokerConnection connection)
        {
            ArgumentNullException.ThrowIfNull(connection);
            if (!this.customersById.TryGetValue(connection.CustomerId, out var customer) || !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(customer.TokenHash), Convert.FromHexString(Hash(connection.Credential ?? string.Empty))))
            {
                throw new BrokerException(new BrokerFailure(BrokerFailureKind.NeedsSignIn, "The sign-in has run out; sign in again."));
            }

            return customer;
        }

        private Account Find(BrokerConnection connection, BrokerAccountId account)
        {
            ArgumentNullException.ThrowIfNull(account);
            var customer = this.Authenticate(connection);
            if (!this.accounts.TryGetValue(account.Number, out var found) || found.CustomerId != customer.Id)
            {
                throw Refused($"There is no account {account.Number}.");
            }

            if (found.Take(PlayMoneyMisbehavior.TooManyRequests))
            {
                throw new BrokerException(new BrokerFailure(BrokerFailureKind.TryLater, "Too many requests.", this.options.RetryAfter));
            }

            if (found.Take(PlayMoneyMisbehavior.Unavailable))
            {
                throw new BrokerException(new BrokerFailure(BrokerFailureKind.TryLater, "The Brokerage is unavailable."));
            }

            return found;
        }

        private BrokerPage<T> Page<T>(List<T> items, string? pageToken)
        {
            var start = 0;
            if (pageToken is not null && (!int.TryParse(pageToken, NumberStyles.None, CultureInfo.InvariantCulture, out start) || start > items.Count))
            {
                throw Refused("The page token is not one this Brokerage gave.");
            }

            var page = items.Skip(start).Take(this.options.PageSize).ToList();
            var next = start + page.Count < items.Count ? (start + page.Count).ToString(CultureInfo.InvariantCulture) : null;
            return new BrokerPage<T>(page, next);
        }

        private void CheckRange(BrokerDateRange range)
        {
            if (range.Days < 1 || range.Days > this.options.MaximumDateRangeDays)
            {
                throw Refused(Invariant($"A date range is 1 to {this.options.MaximumDateRangeDays} days."));
            }
        }

        private void CheckCount(int count)
        {
            if (count > this.options.MaximumOrdersPerRequest)
            {
                throw Refused(Invariant($"At most {this.options.MaximumOrdersPerRequest} orders a request."));
            }
        }

        private BrokerAccount Describe(Account account) => new(new BrokerAccountId(account.Number), account.Name, this.options.SettlementCurrency, account.IsMargin, account.MarginLimit);

        private BrokerOrder Describe(Order order) => new(
            order.OrderId,
            this.options.KeepsClientOrderId ? order.ClientOrderId : null,
            order.SecurityId,
            order.Side,
            order.Quantity,
            order.Type,
            order.Duration,
            order.Status,
            order.EnteredAt,
            order.Reason,
            order.Executions.ToList());

        private BrokerQuote Quote(string securityId)
        {
            var price = this.prices[securityId];
            return new BrokerQuote(securityId, price.Last, price.Close, null, null, price.Time, price.Kind);
        }

        private string Symbol(string securityId) => this.securities.TryGetValue(securityId, out var security) ? security.Symbol : securityId;

        private string NextId(string prefix) => Invariant($"{prefix}-{++this.sequence:D6}");

        private DateOnly LocalDate(DateTimeOffset time) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time, this.zone).DateTime);

        private TimeOnly LocalTime(DateTimeOffset time) => TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(time, this.zone).DateTime);

        private bool IsTradingDay(DateTimeOffset time)
        {
            var day = this.LocalDate(time);
            return day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !this.options.Holidays.Contains(day);
        }

        private DateTimeOffset CloseTime(DateOnly day) => this.TimeOn(day, this.options.MarketClose);

        /// <summary>The moment of a time of day near the close, on a day.</summary>
        private DateTimeOffset TimeOn(DateOnly day, TimeOnly time)
        {
            var local = day.ToDateTime(this.On(day, time));
            return new DateTimeOffset(local, this.zone.GetUtcOffset(local));
        }

        /// <summary>Says whether a day is past a time of day: an earlier day always is.</summary>
        private bool IsPast(DateOnly day, TimeOnly time)
        {
            var now = this.clock.GetUtcNow();
            var today = this.LocalDate(now);
            return day < today || (day == today && this.LocalTime(now) >= time);
        }

        /// <summary>A time of day near the close, on a day: as much earlier as that day's close is.</summary>
        private TimeOnly On(DateOnly day, TimeOnly time) =>
            this.options.EarlyCloses.Contains(day) ? time.Add(this.options.EarlyClose - this.options.MarketClose) : time;

        private sealed record Price(decimal Last, decimal? Close, DateTimeOffset Time, BrokerQuoteKind Kind);

        private sealed class Customer(string id, string key)
        {
            public string Id { get; } = id;

            public string Key { get; } = key;

            public string TokenHash { get; set; } = string.Empty;
        }

        private sealed class Account(string number, string name, string customerId)
        {
            public string Number { get; } = number;

            public string Name { get; } = name;

            public string CustomerId { get; } = customerId;

            public decimal Cash { get; set; }

            public bool IsMargin { get; set; }

            public decimal MarginLimit { get; set; }

            public Dictionary<string, decimal> Positions { get; } = new(StringComparer.Ordinal);

            public List<Order> Orders { get; } = [];

            public List<BrokerTransaction> Transactions { get; } = [];

            public Dictionary<string, BrokerTransaction> Requests { get; } = new(StringComparer.Ordinal);

            public List<PlayMoneyMisbehavior> Misbehaviors { get; } = [];

            public HashSet<string> RemovedPositions { get; } = new(StringComparer.Ordinal);

            public decimal Held(string securityId) => this.Positions.TryGetValue(securityId, out var held) ? held : 0m;

            public void SetPosition(string securityId, decimal quantity)
            {
                if (quantity == 0)
                {
                    this.Positions.Remove(securityId);
                    this.RemovedPositions.Add(securityId);
                }
                else
                {
                    this.Positions[securityId] = quantity;
                }
            }

            public bool Take(PlayMoneyMisbehavior misbehavior) => this.Misbehaviors.Remove(misbehavior);
        }

        private sealed class Order(string orderId, string accountNumber, BrokerOrderRequest request, DateTimeOffset enteredAt)
        {
            public string OrderId { get; } = orderId;

            public string AccountNumber { get; } = accountNumber;

            public string ClientOrderId { get; } = request.ClientOrderId;

            public string SecurityId { get; } = request.SecurityId;

            public BrokerSide Side { get; } = request.Side;

            public decimal Quantity { get; } = request.Quantity;

            public BrokerOrderType Type { get; } = request.Type;

            public BrokerDuration Duration { get; } = request.Duration;

            public DateTimeOffset EnteredAt { get; } = enteredAt;

            public BrokerOrderStatus Status { get; set; } = BrokerOrderStatus.Working;

            public string? Reason { get; set; }

            public bool FillPartly { get; set; }

            public List<BrokerExecution> Executions { get; } = [];

            public decimal FilledQuantity => this.Executions.Sum(e => e.Quantity);

            public bool IsOpen => this.Status is BrokerOrderStatus.Accepted or BrokerOrderStatus.Working or BrokerOrderStatus.PartlyFilled or BrokerOrderStatus.CancelRequested;
        }

        private sealed class StoredPreview(string accountNumber, BrokerOrderRequest request, bool accepted, DateTimeOffset expiresAt)
        {
            public string AccountNumber { get; } = accountNumber;

            public BrokerOrderRequest Request { get; } = request;

            public bool Accepted { get; } = accepted;

            public DateTimeOffset ExpiresAt { get; } = expiresAt;

            public bool Used { get; set; }
        }

        /// <summary>What an account's open orders (and the orders before this one in a preview) already claim.</summary>
        private sealed class Pending
        {
            private readonly Dictionary<string, decimal> selling = new(StringComparer.Ordinal);

            public decimal Spending { get; private set; }

            public decimal Proceeds { get; private set; }

            public static Pending Of(Account account, Dictionary<string, Price> prices)
            {
                var pending = new Pending();
                foreach (var order in account.Orders.Where(o => o.IsOpen))
                {
                    var price = prices.TryGetValue(order.SecurityId, out var p) ? p.Last : 0m;
                    pending.Add(order.Side, order.SecurityId, order.Quantity - order.FilledQuantity, price);
                }

                return pending;
            }

            public decimal Selling(string securityId) => this.selling.TryGetValue(securityId, out var quantity) ? quantity : 0m;

            public void Add(BrokerOrderRequest request, decimal price) => this.Add(request.Side, request.SecurityId, request.Quantity, price);

            private void Add(BrokerSide side, string securityId, decimal quantity, decimal price)
            {
                if (side == BrokerSide.Sell)
                {
                    this.selling[securityId] = this.Selling(securityId) + quantity;
                    this.Proceeds += quantity * price;
                }
                else
                {
                    this.Spending += quantity * price;
                }
            }
        }
    }
}
