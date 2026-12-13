// <copyright file="PlayMoneyMarketLoader.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Service.Market
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.Extensions.Logging;
    using TangentAtlas.Brokers;
    using TangentAtlas.PlayMoney;
    using TangentAtlas.PlayMoney.Service.Storage;

    /// <summary>
    /// The morning load, before prices move: the list of securities, the closes since the last load (a year of them the first
    /// time), and the day's splits and dividends, which are applied to every account.  Each security's last price becomes its real
    /// close.
    /// </summary>
    /// <param name="book">The books.</param>
    /// <param name="feed">EODHD.</param>
    /// <param name="history">The closes kept.</param>
    /// <param name="options">How prices are got.</param>
    /// <param name="logger">The log.</param>
    public sealed partial class PlayMoneyMarketLoader(PlayMoneyBook book, EodhdFeed feed, IPlayMoneyHistory history, PlayMoneyMarketOptions options, ILogger<PlayMoneyMarketLoader> logger)
    {
        /// <summary>
        /// The closes read and saved but not yet set in the books: kept across a failed load, so a retry (which reads only the
        /// days not saved yet) still sets them.
        /// </summary>
        private readonly Dictionary<string, decimal> latest = new(StringComparer.Ordinal);

        /// <summary>
        /// Runs the load for the Brokerage's day.  Everything is read before anything is applied, so a load that fails part way
        /// (EODHD not reachable yet) can simply be run again: no split or dividend is applied twice.
        /// </summary>
        /// <param name="cancellationToken">Cancels the load.</param>
        /// <returns>A task that completes when it is done.</returns>
        public async Task LoadAsync(CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(options);
            var today = book.Today;
            var exchanges = new HashSet<string>(options.Exchanges, StringComparer.OrdinalIgnoreCase);
            var listings = (await feed.GetListingsAsync(options.IncludeFunds, cancellationToken)).Where(l => exchanges.Contains(l.Exchange)).ToList();
            var listed = listings.Select(l => l.Code).ToHashSet(StringComparer.Ordinal);
            var splits = (await feed.GetSplitsAsync(today, cancellationToken)).Where(s => s.Day == today && listed.Contains(s.Code)).ToList();
            var dividends = (await feed.GetDividendsAsync(today, cancellationToken)).Where(d => d.Day == today && listed.Contains(d.Code)).ToList();

            // Closes are saved a day at a time as they are read (a year of them the first time); saving one again only rewrites it.
            var latest = this.latest;
            var last = await history.GetLastDayAsync(cancellationToken);
            for (var day = last?.AddDays(1) ?? today.AddDays(-options.HistoryDays); day < today; day = day.AddDays(1))
            {
                if (!book.IsTradingDay(day))
                {
                    continue;
                }

                var closes = (await feed.GetClosesAsync(day, cancellationToken)).Where(c => c.Day == day && listed.Contains(c.Code)).ToList();
                await history.SaveClosesAsync(closes.Select(c => new DailyCloseRow(c.Code, c.Day, c.Close, c.Volume)), cancellationToken);
                foreach (var close in closes)
                {
                    latest[close.Code] = close.Close;
                }
            }

            // Closes kept before volumes were (December 11) have none: the last trading day is read again once, for its volumes,
            // so the made-up prices trade as often as each security does from the first day.  One request.
            if ((await history.GetDollarVolumesAsync(today.AddDays(-14), cancellationToken)).Count == 0 && await history.GetLastDayAsync(cancellationToken) is { } kept)
            {
                var closes = (await feed.GetClosesAsync(kept, cancellationToken)).Where(c => c.Day == kept && listed.Contains(c.Code) && c.Volume is not null).ToList();
                await history.SaveClosesAsync(closes.Select(c => new DailyCloseRow(c.Code, c.Day, c.Close, c.Volume)), cancellationToken);
            }

            // Everything is read: now it is applied, with nothing left to fail part way.
            foreach (var listing in listings)
            {
                book.AddSecurity(new BrokerSecurity(listing.Code, listing.Code, listing.Name, listing.IsFund ? BrokerSecurityKind.ExchangeTradedFund : BrokerSecurityKind.Stock, listing.Exchange, listing.Currency));
            }

            foreach (var (code, close) in latest)
            {
                book.SetClose(code, close);
            }

            foreach (var split in splits)
            {
                book.Split(split.Code, split.Value);
            }

            foreach (var dividend in dividends)
            {
                book.PayDividend(dividend.Code, dividend.Value);
            }

            LogLoaded(logger, today, listings.Count, latest.Count, splits.Count, dividends.Count);
            latest.Clear();
        }

        [LoggerMessage(Level = LogLevel.Information, Message = "Loaded {Day}: {Securities} securities, {Closes} closes, {Splits} splits, {Dividends} dividends.")]
        private static partial void LogLoaded(ILogger logger, DateOnly day, int securities, int closes, int splits, int dividends);
    }
}
