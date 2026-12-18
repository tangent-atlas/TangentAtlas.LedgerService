// <copyright file="Program.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.TestData
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Linq;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Client.TestData;
    using AtlasLedger.Model;

    /// <summary>
    /// Writes test accounts as ledger scripts.
    /// </summary>
    internal static class Program
    {
        private const string Usage = """
            Usage: test-data joe10 [--state <joe10.json>] [--spy <spy-closes.json>] [--deposit <dollars>] [--out <folder>]
                   test-data forward-test --start <yyyy-MM-dd> [--deposit <dollars>] [--out <folder>]

            forward-test writes the forward test's household (the stats tenant) as scripts for script-loader:
              forward-test-reference.json  the Play Money Brokerage, SPY, the "Forward Test" household and its three
                                     portfolios, each with its model and its Play Money account: the Joe 20 by Size at
                                     18% (TA500, 20 companies), the Joe 100 by Quality at 18% (TA500Q, 100) and SPY
                                     Fully Invested (all SPY, 0.5% band: it only ever buys SPY with its dividends)
              forward-test-weights.json    SPY Fully Invested's weight (the personal indexes' come from their rankings)
              forward-test-deposits.json   each account's Play Money deposit at the open of --start; the ledger
                                     invests it at that day's trading window

            Writes a test account holding the Joe 10, as scripts for script-loader:
              joe10-reference.json   the account, its institution and model, and its assets (US dollars and the
                                     ten companies) with their names (rows)
              joe10-history.json     a deposit of Play Money, then one purchase per company at the last close
                                     (the generic Joe 10: the deposit only, for the model to invest)
                                     (events: a cash movement, then a trade per company, each an exchange of
                                     dollars for shares whose items balance)
              joe10-trading.json     the same deposit and purchases as the trading events behind them: per
                                     company an order placed, its broker order sent, the broker's acceptance
                                     and a fill at the last close (the largest split into two broker orders,
                                     each filled in two parts); the rules post the fills to the holdings.
                                     Load the history or the trading script, not both.
              joe10-opening.json     the deposit only, for an account the rules rebalance: with the
                                     the weights, the rules allocate the Joe 10 and order it when the
                                     trading window opens (3:55 pm New York, while the trading switch is on)
              joe10-weights.json     the close's weights (each company's own weight, fully invested) as
                                     the Joe 10 model's weights: load it once, then each day replace them with
                                     ledger-operator weights <tenant> joe10-weights.json
              household-reference.json  the rest of the household (after joe10-reference.json): the SPY Benchmark
                                     portfolio beside the Joe 10, with its model and its Play Money account
              household-weights.json the SPY Benchmark's weight: all SPY, fully invested
              household-history.json the benchmark's deposit (the Joe 10's)
                                     and its purchase of SPY at the close (after joe10-history.json; the
                                     generic benchmark: the deposit only, for its model to invest)
              playmoney-listings.json what the Play Money broker offers for a personal index's reserve asset: BIL,
                                     SGOV and TLT in Play Money (after joe10-reference.json)

              --state <joe10.json>   Optional. Without it, a generic Joe 10: ten large US companies at equal
                                     weights, half the account in stocks, at the last weekday close, starting
                                     in cash (the model buys at real prices); nothing licensed in it.
                                     With it, the forward test's state file (tangent-atlas/TangentAtlas.ForwardTest, state/joe10.json):
                                     the weights, the share in stocks and the last close's prices.
              --spy <spy-closes.json> Optional. SPY's daily closes from EODHD's end-of-day API (a JSON array with
                                     date, close and adjusted_close), at least 22 up to the state's close: they
                                     set the benchmark's share in SPY (15% over its 21-day volatility, at most
                                     all of it) and its price.  Without it, SPY at $100 with half in it.
              --deposit <dollars>    The opening deposit (default 1000000).
              --out <folder>         Where to write (default: artifacts/test-data, which git ignores).

            With --state or --spy, the prices come from EODHD through the forward test and are licensed, not ours to
            publish: keep those files out of public repositories.

            Then, against a local server (development sign-in):
              (the rules engine starts on; otherwise: ledger-operator services on rules)
              script-loader <tenant> joe10-reference.json
              script-loader <tenant> joe10-history.json      (or joe10-trading.json)
              ledger-operator holdings <tenant>
              ledger-operator orders <tenant>                (after the trading script)
              ledger-operator events <tenant>                the event log, in commit order

            Exit codes: 0 written; 2 the command line or the state file is wrong.
            """;

        private static async Task<int> Main(string[] args)
        {
            DateOnly? start = null;
            string? statePath = null;
            string? spyPath = null;
            var deposit = 1_000_000m;
            var folder = Path.Combine("artifacts", "test-data");
            var positional = new List<string>();
            for (var index = 0; index < args.Length; index++)
            {
                switch (args[index])
                {
                    case "--state" when index + 1 < args.Length: statePath = args[++index]; break;
                    case "--start" when index + 1 < args.Length: start = DateOnly.ParseExact(args[++index], "yyyy-MM-dd", CultureInfo.InvariantCulture); break;
                    case "--spy" when index + 1 < args.Length: spyPath = args[++index]; break;
                    case "--deposit" when index + 1 < args.Length: deposit = decimal.Parse(args[++index], CultureInfo.InvariantCulture); break;
                    case "--out" when index + 1 < args.Length: folder = args[++index]; break;
                    case "--help" or "-h" or "-?": Console.WriteLine(Usage); return 0;
                    default: positional.Add(args[index]); break;
                }
            }

            if (positional is ["forward-test"])
            {
                if (start is not { } day)
                {
                    Console.Error.WriteLine(Usage);
                    return 2;
                }

                Directory.CreateDirectory(folder);
                var reference = Path.Combine(folder, "forward-test-reference.json");
                var weights = Path.Combine(folder, "forward-test-weights.json");
                var deposits = Path.Combine(folder, "forward-test-deposits.json");
                await WriteAsync(ForwardTestHousehold.Reference(day), reference).ConfigureAwait(false);
                await WriteAsync(ForwardTestHousehold.Weights(), weights).ConfigureAwait(false);
                await WriteAsync(ForwardTestHousehold.Deposits(day, deposit), deposits).ConfigureAwait(false);
                Console.WriteLine($"Wrote {reference}, {weights} and {deposits}: three portfolios from {day:yyyy-MM-dd}, {deposit.ToString("C0", CultureInfo.GetCultureInfo("en-US"))} each. Tenant (suggested): {ForwardTestHousehold.DefaultTenantId}");
                return 0;
            }

            if (positional is not ["joe10"])
            {
                Console.Error.WriteLine(Usage);
                return 2;
            }

            Joe10State state;
            try
            {
                state = statePath is null ? Joe10State.Generic() : Joe10State.Read(statePath);
            }
            catch (Exception exception) when (exception is IOException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
            {
                Console.Error.WriteLine($"Cannot read the state file {statePath}: {exception.Message}");
                return 2;
            }

            SpyState spy;
            try
            {
                var closeDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(state.Close, TimeZoneInfo.FindSystemTimeZoneById("America/New_York")).DateTime);
                spy = spyPath is null ? SpyState.Generic() : SpyState.Read(spyPath, closeDate);
            }
            catch (Exception exception) when (exception is IOException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
            {
                Console.Error.WriteLine($"Cannot read SPY's closes {spyPath}: {exception.Message}");
                return 2;
            }

            // The demo's Play Money accounts hold Play Money (currency-design.md §6): PMD cash and PMD listings, quoted at the
            // dollar price one for one.
            const string PlayMoney = CurrencyCode.PlayMoney;
            Directory.CreateDirectory(folder);
            var referencePath = Path.Combine(folder, "joe10-reference.json");
            var historyPath = Path.Combine(folder, "joe10-history.json");
            var tradingPath = Path.Combine(folder, "joe10-trading.json");
            var openingPath = Path.Combine(folder, "joe10-opening.json");
            var weightsPath = Path.Combine(folder, "joe10-weights.json");

            // Both models are fixed weights, fully invested (founder, December 7, 2026: only a personal index has a volatility
            // target): each company's own weight, adding up to one.
            await WriteAsync(Joe10Account.Reference(state, currency: PlayMoney), referencePath).ConfigureAwait(false);

            // The generic Joe 10 has no real prices to buy at: it starts in cash, and the model buys at the first rebalance.
            var isInvested = statePath is not null;
            await WriteAsync(isInvested ? Joe10Account.History(state, deposit, PlayMoney) : Joe10Account.Opening(state, deposit, PlayMoney), historyPath).ConfigureAwait(false);
            await WriteAsync(Joe10Account.Trading(state, deposit, PlayMoney), tradingPath).ConfigureAwait(false);
            await WriteAsync(Joe10Account.Opening(state, deposit, PlayMoney), openingPath).ConfigureAwait(false);
            await WriteAsync(Joe10Account.Weights(state, PlayMoney, relative: true), weightsPath).ConfigureAwait(false);
            var householdReferencePath = Path.Combine(folder, "household-reference.json");
            var householdWeightsPath = Path.Combine(folder, "household-weights.json");
            var householdHistoryPath = Path.Combine(folder, "household-history.json");
            await WriteAsync(Joe10Household.Reference(state, PlayMoney), householdReferencePath).ConfigureAwait(false);

            // What the Play Money broker offers for a personal index's reserve asset, besides Play Money itself.
            var listingsPath = Path.Combine(folder, "playmoney-listings.json");
            await WriteAsync(Joe10Account.PlayMoneyListings(Joe10Account.InstitutionId), listingsPath).ConfigureAwait(false);
            await WriteAsync(Joe10Household.Weights(spy, PlayMoney, relative: true), householdWeightsPath).ConfigureAwait(false);
            await WriteAsync(Joe10Household.History(state, spy, deposit, PlayMoney, isInvested), householdHistoryPath).ConfigureAwait(false);

            var english = CultureInfo.GetCultureInfo("en-US");
            var purchases = isInvested ? Joe10Account.Purchases(state, deposit) : [];
            var spent = purchases.Sum(purchase => purchase.Shares * purchase.Price);
            Console.WriteLine($"The Joe 10 at the close of {state.Close.ToString("u", CultureInfo.InvariantCulture)}: {state.StockShare.ToString("P1", english)} in stocks.");
            foreach (var purchase in purchases)
            {
                Console.WriteLine(string.Format(english, "  Buy {0,6:#,0} {1,-6} at {2,10:C2} = {3,14:C2}", purchase.Shares, purchase.Ticker, purchase.Price, purchase.Shares * purchase.Price));
            }

            Console.WriteLine(string.Format(english, "  Deposit {0:C2}; stocks {1:C2}; dollars left {2:C2}.", deposit, spent, deposit - spent));
            var spyShares = isInvested ? Joe10Household.Shares(spy, deposit) : 0m;
            if (!isInvested)
            {
                Console.WriteLine(string.Format(english, "The Joe 10 and the SPY Benchmark (generic) start with {0:C0} each, all in cash: their models buy at the first rebalance, at real prices.", deposit));
            }
            else
            {
                Console.WriteLine(string.Format(
                    english,
                    "The SPY Benchmark: {0} in SPY{1}; buy {2:#,0} SPY at {3:C2} = {4:C2}; dollars left {5:C2}.",
                    spy.StockShare.ToString("P1", english),
                    spy.Volatility is { } volatility ? $" (15% over its 21-day volatility, {volatility.ToString("P1", english)})" : " (generic)",
                    spyShares,
                    spy.Price,
                    spyShares * spy.Price,
                    deposit - (spyShares * spy.Price)));
            }

            Console.WriteLine($"Wrote {referencePath}, {historyPath}, {tradingPath}, {openingPath}, {weightsPath}, {householdReferencePath}, {householdWeightsPath}, {householdHistoryPath} and {listingsPath}. Tenant (suggested): {Joe10Account.DefaultTenantId}");
            return 0;
        }

        private static Task WriteAsync(IReadOnlyList<AtlasLedger.Model.TransactionMessage> transactions, string path) =>
            File.WriteAllTextAsync(path, AtlasLedger.Model.EventMessages.WriteScript(transactions));

        private static async Task WriteAsync(AtlasLedger.Client.Scripts.LedgerScript script, string path)
        {
            await using var stream = File.Create(path);
            await script.WriteAsync(stream, CancellationToken.None).ConfigureAwait(false);
        }
    }
}
