// <copyright file="SamplePeople.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Client.TestData
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Client.Api;
    using AtlasLedger.Model;

    /// <summary>
    /// Ten made-up people (founder, December 23, 2026), to put a real load on the ledger and give the leaderboard someone to
    /// rank: three who pick their own shares, three who keep to their own weights and four with personal indexes, from 10
    /// companies to 500.  Each has a household of their own, so nothing they do touches anyone else's.
    /// </summary>
    public static class SamplePeople
    {
        /// <summary>The ten.</summary>
        public static readonly IReadOnlyList<SamplePerson> All =
        [
            // A patient indexer who sleeps well.
            new(1, "Quiet Tern", "Fifty Giants, Gently", ModelKind.ConstantWeightIndex, 1_000_000m) { IndexCode = "TA500", Companies = 50, Volatility = 0.10m },

            // Retired: dividends, and Treasury bills to live on.
            new(2, "Marsh Wren", "Income First", ModelKind.FixedWeights, 1_000_000m)
            {
                Securities = [Fund("SCHD", "Schwab U.S. Dividend Equity ETF", 0.40m), Fund("VIG", "Vanguard Dividend Appreciation ETF", 0.30m), Fund("BIL", "SPDR Bloomberg 1-3 Month T-Bill ETF", 0.30m)],
            },

            // Wants the best businesses, and can stand the ride.
            new(3, "Bluebill", "Twenty Best Earners", ModelKind.ConstantWeightIndex, 1_000_000m) { IndexCode = "TA500Q", Companies = 20, Volatility = 0.20m },

            // Has held the same five companies' weights for decades.
            new(4, "Old Compass", "Five Old Friends", ModelKind.FixedWeights, 1_000_000m)
            {
                Securities = [Stock("KO", "Coca-Cola", 0.20m), Stock("JNJ", "Johnson & Johnson", 0.20m), Stock("PG", "Procter & Gamble", 0.20m), Stock("XOM", "Exxon Mobil", 0.20m), Stock("JPM", "JPMorgan Chase", 0.20m)],
            },

            // Owns the whole index: the heaviest load of the ten.
            new(5, "Tall Pines", "The Whole Forest", ModelKind.ConstantWeightIndex, 1_000_000m) { IndexCode = "TA500", Companies = 500, Volatility = 0.15m },

            // Half in the market, half ready for a bad day.
            new(6, "Harbor Light", "Half at Anchor", ModelKind.Manual, 500_000m)
            {
                Securities = [Fund("SPY", "SPDR S&P 500 ETF Trust", 400m), Fund("TLT", "iShares 20+ Year Treasury Bond ETF", 2_000m)],
            },

            // Saving for a house: nearly all of it in Treasury bills.
            new(7, "North Fork", "House Fund", ModelKind.FixedWeights, 1_000_000m)
            {
                Securities = [Fund("SGOV", "iShares 0-3 Month Treasury Bond ETF", 0.80m), Fund("SPY", "SPDR S&P 500 ETF Trust", 0.20m)],
            },

            // Chases what moves.
            new(8, "Second Wind", "Swing for It", ModelKind.Manual, 100_000m)
            {
                Securities = [Stock("TSLA", "Tesla", 700m), Stock("PLTR", "Palantir", 1_500m), Stock("COIN", "Coinbase", 800m)],
            },

            // New to this, and sure about chips.
            new(9, "Paper Kite", "All In on Chips", ModelKind.Manual, 50_000m)
            {
                Securities = [Stock("NVDA", "NVIDIA", 2_000m), Stock("AMD", "Advanced Micro Devices", 1_500m), Stock("AVGO", "Broadcom", 1_000m)],
            },

            // Ten companies and no more, kept on a short rein.
            new(10, "Dry Creek", "Ten Is Plenty", ModelKind.ConstantWeightIndex, 1_000_000m) { IndexCode = "TA500", Companies = 10, Volatility = 0.12m },
        ];

        /// <summary>
        /// Makes each one's household, opens their account at the Play Money Brokerage and puts in what it starts with.  Run
        /// again, it carries on from wherever it stopped.
        /// </summary>
        /// <param name="api">The ledger, as a tool that may write.</param>
        /// <param name="people">Who.</param>
        /// <param name="start">The day the households are in place from.</param>
        /// <param name="output">Where to say what was done.</param>
        /// <param name="cancellationToken">Cancels the work.</param>
        /// <returns>The work.</returns>
        public static async Task LoadAsync(LedgerApiClient api, IEnumerable<SamplePerson> people, DateOnly start, TextWriter output, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(api);
            ArgumentNullException.ThrowIfNull(people);
            ArgumentNullException.ThrowIfNull(output);
            foreach (var person in people)
            {
                // The day is part of a row, so a second run on another day must not send the household again.  The opening's
                // key says whether it is there: the account can only be opened once the household is.
                if (!await IsLoadedAsync(api, person, cancellationToken).ConfigureAwait(false))
                {
                    await api.ApplyAsync(person.TenantId, person.Household(start), cancellationToken).ConfigureAwait(false);
                    await api.OpenBrokerAccountAsync(person.TenantId, person.AccountId, cancellationToken).ConfigureAwait(false);
                }

                var result = await api.EnterHoldingsAsync(person.TenantId, person.AccountId, person.Opening(), cancellationToken).ConfigureAwait(false);
                await output.WriteLineAsync($"{person.DisplayName}: {person.Portfolio}, {person.AccountNumber}, tenant {person.TenantId}: {result.Status}".AsMemory(), cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>Puts each one on the leaderboard, with their name and picture.  Their scores start at the next close.</summary>
        /// <param name="api">The ledger, as a tool that may write.</param>
        /// <param name="people">Who.</param>
        /// <param name="output">Where to say what was done.</param>
        /// <param name="cancellationToken">Cancels the work.</param>
        /// <returns>The work.</returns>
        public static async Task PublishAsync(LedgerApiClient api, IEnumerable<SamplePerson> people, TextWriter output, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(api);
            ArgumentNullException.ThrowIfNull(people);
            ArgumentNullException.ThrowIfNull(output);
            foreach (var person in people)
            {
                var entry = await api.PublishSampleAsync(person.TenantId, person.Subject, new SampleEntryRequest(person.DisplayName, person.PortfolioId, SamplePicture.Draw(person.Number)), cancellationToken).ConfigureAwait(false);
                await output.WriteLineAsync($"{person.DisplayName}: on the leaderboard since {entry.PublishedAt:u}".AsMemory(), cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>Takes each one off the leaderboard.  Their households stay, and go on trading.</summary>
        /// <param name="api">The ledger, as a tool that may write.</param>
        /// <param name="people">Who.</param>
        /// <param name="output">Where to say what was done.</param>
        /// <param name="cancellationToken">Cancels the work.</param>
        /// <returns>The work.</returns>
        public static async Task UnpublishAsync(LedgerApiClient api, IEnumerable<SamplePerson> people, TextWriter output, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(api);
            ArgumentNullException.ThrowIfNull(people);
            ArgumentNullException.ThrowIfNull(output);
            foreach (var person in people)
            {
                await api.RemoveSampleAsync(person.TenantId, person.Subject, cancellationToken).ConfigureAwait(false);
                await output.WriteLineAsync($"{person.DisplayName}: off the leaderboard".AsMemory(), cancellationToken).ConfigureAwait(false);
            }
        }

        // Opening an account again changes nothing, and answers 404 when there is no such account yet: the one question a tool
        // with write permission only (the Script Loader) can ask.
        private static async Task<bool> IsLoadedAsync(LedgerApiClient api, SamplePerson person, CancellationToken cancellationToken)
        {
            try
            {
                await api.OpenBrokerAccountAsync(person.TenantId, person.AccountId, cancellationToken).ConfigureAwait(false);
                return true;
            }
            catch (LedgerApiException exception) when (exception.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return false;
            }
        }

        private static (string Ticker, string Name, AssetType Type, decimal Amount) Fund(string ticker, string name, decimal amount) => (ticker, name, AssetType.Fund, amount);

        private static (string Ticker, string Name, AssetType Type, decimal Amount) Stock(string ticker, string name, decimal amount) => (ticker, name, AssetType.Equity, amount);
    }
}
