// <copyright file="MarketHistoryController.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Net.Http;
    using System.Text.RegularExpressions;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using Microsoft.AspNetCore.Authorization;
    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Options;

    /// <summary>
    /// Market history for a member of a tenant, for what-if previews: daily closes, dividends and splits of any US tickers,
    /// and the risk-free rate, from our database (the vendor asked only for what it doesn't hold yet, once).  Public data
    /// licensed to Tangent Atlas; under the tenant's route so only its members, signed in, can ask.
    /// </summary>
    [ApiController]
    [Authorize]
    [Route("v1/tenants/{tenantId:guid}/market/history")]
    public sealed partial class MarketHistoryController : ControllerBase
    {
        /// <summary>The most tickers in one request.</summary>
        public const int MaximumTickers = 20;

        /// <summary>The furthest back a request may start.</summary>
        public const int MaximumYears = 11;

        /// <summary>How many tickers' histories are read at once.</summary>
        private const int TickersAtOnce = 8;

        private readonly Ledger ledger;

        private readonly IMarketHistorySource source;

        private readonly MarketHistoryOptions options;

        private readonly TimeProvider timeProvider;

        private readonly ILogger<MarketHistoryController> logger;

        /// <summary>
        /// Initializes a new instance of the <see cref="MarketHistoryController"/> class.
        /// </summary>
        /// <param name="ledger">The ledger.</param>
        /// <param name="source">The market history (our database, then the vendor).</param>
        /// <param name="options">The market history's options.</param>
        /// <param name="timeProvider">The clock.</param>
        /// <param name="logger">The log.</param>
        public MarketHistoryController(Ledger ledger, IMarketHistorySource source, IOptions<MarketHistoryOptions> options, TimeProvider timeProvider, ILogger<MarketHistoryController> logger)
        {
            ArgumentNullException.ThrowIfNull(options);
            this.ledger = ledger;
            this.source = source;
            this.options = options.Value;
            this.timeProvider = timeProvider;
            this.logger = logger;
        }

        /// <summary>
        /// Gets the history of some tickers.
        /// </summary>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="tickers">The tickers, separated by commas (SPY,QQQ).</param>
        /// <param name="from">The first day (yyyy-MM-dd); five years and three months ago if omitted (room for the thermostat's window).</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The history.</returns>
        [HttpGet]
        [Authorize(Policy = LedgerAccessPolicies.EventRead)]
        public async Task<ActionResult<MarketHistoryDto>> GetAsync(Guid tenantId, [FromQuery] string? tickers, [FromQuery] DateOnly? from, CancellationToken cancellationToken)
        {
            if (this.ledger.FindPartition(tenantId) is null)
            {
                return this.NotFound();
            }

            var asked = (tickers ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(ticker => ticker.ToUpperInvariant())
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            if (asked.Length == 0 || asked.Length > MaximumTickers || asked.Any(ticker => !TickerPattern().IsMatch(ticker)))
            {
                return this.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Name the tickers.", detail: $"From 1 to {MaximumTickers} tickers, separated by commas (letters, digits, a dot or a dash).");
            }

            var now = this.timeProvider.GetUtcNow();
            var through = MarketCalendar.LatestClosedDay(now, this.options.ClosesPublishedAfter);
            var start = from ?? through.AddYears(-5).AddMonths(-3);
            if (start > through || start < through.AddYears(-MaximumYears))
            {
                return this.Problem(statusCode: StatusCodes.Status400BadRequest, title: "The start is out of range.", detail: $"From the last {MaximumYears} years.");
            }

            // The rate and several tickers at once: a new personal index asks for dozens of tickers nobody has asked for yet, and
            // one after another each waits on the vendor three times (almost a minute, December 23).
            var ratesTask = this.source.GetRatesAsync(MarketHistoryOptions.RiskFreeRate, start, cancellationToken);
            var found = new MarketTickerDto?[asked.Length];
            var problems = new string?[asked.Length];
            await Parallel.ForEachAsync(
                Enumerable.Range(0, asked.Length),
                new ParallelOptions { MaxDegreeOfParallelism = TickersAtOnce, CancellationToken = cancellationToken },
                async (index, token) => (found[index], problems[index]) = await this.HistoryOfAsync(asked[index], start, through, token).ConfigureAwait(false)).ConfigureAwait(false);
            var histories = found.OfType<MarketTickerDto>().ToList();
            var missing = new Dictionary<string, string>(StringComparer.Ordinal);
            for (var index = 0; index < asked.Length; index++)
            {
                if (problems[index] is { } problem)
                {
                    missing[asked[index]] = problem;
                }
            }

            IReadOnlyList<DailyRate> rates;
            try
            {
                rates = await ratesTask.ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException || (exception is TaskCanceledException && !cancellationToken.IsCancellationRequested))
            {
                rates = [];
                missing[MarketHistoryOptions.RiskFreeRate] = "The risk-free rate couldn't be had: the Sharpe ratio counts it as zero.";
                if (this.logger.IsEnabled(LogLevel.Warning))
                {
                    this.LogNoRate(start, StoredMarketHistorySource.Reason(exception));
                }
            }

            // Stored rates that start late (the vendor failed and what is stored was used) also leave the early Sharpe ratio
            // against zero: say so, every time, since it changes figures people see.
            if (rates.Count > 0 && rates[0].Date > start.AddDays(7))
            {
                this.LogShortRate(start, rates[0].Date);
            }

            return new MarketHistoryDto(start, through, histories, rates.Select(rate => new MarketRateDto(rate.Date, rate.Rate)).ToArray(), missing);
        }

        [GeneratedRegex("^[A-Z0-9][A-Z0-9.\\-]{0,9}$")]
        private static partial Regex TickerPattern();

        /// <summary>One ticker's history, or why it has none.</summary>
        private async Task<(MarketTickerDto? History, string? Problem)> HistoryOfAsync(string ticker, DateOnly start, DateOnly through, CancellationToken cancellationToken)
        {
            try
            {
                var closes = await this.source.GetClosesAsync(ticker, start, through, cancellationToken).ConfigureAwait(false);
                if (closes.Count == 0)
                {
                    return (null, "No closes for it in the period.");
                }

                var dividendsTask = this.source.GetDividendsAsync(ticker, start, cancellationToken);
                var splitsTask = this.source.GetSplitsAsync(ticker, start, cancellationToken);
                await Task.WhenAll(dividendsTask, splitsTask).ConfigureAwait(false);
                var dividends = await dividendsTask.ConfigureAwait(false);
                var splits = await splitsTask.ConfigureAwait(false);
                return (
                    new MarketTickerDto(
                        ticker,
                        closes.Select(close => new MarketCloseDto(close.Date, close.Close)).ToArray(),
                        dividends.Select(dividend => new MarketDividendDto(dividend.ExDate, dividend.Amount)).ToArray(),
                        splits.Select(split => new MarketSplitDto(split.Date, split.Ratio)).ToArray()),
                    null);
            }
            catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException || (exception is TaskCanceledException && !cancellationToken.IsCancellationRequested))
            {
                return (null, "Its history couldn't be had from the market data vendor.");
            }
        }

        [LoggerMessage(Level = LogLevel.Warning, Message = "Market history: no risk-free rate from {From}; the Sharpe ratio counts it as zero. {Reason}")]
        private partial void LogNoRate(DateOnly from, string reason);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Market history: the risk-free rate asked for from {From} starts only on {First}; before it the Sharpe ratio counts it as zero.")]
        private partial void LogShortRate(DateOnly from, DateOnly first);
    }
}
