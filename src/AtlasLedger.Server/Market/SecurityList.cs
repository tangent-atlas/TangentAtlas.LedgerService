// <copyright file="SecurityList.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System;
    using System.Collections.Generic;
    using System.Collections.Immutable;
    using System.Globalization;
    using System.Linq;
    using System.Threading;
    using AtlasLedger.Model;

    /// <summary>
    /// The US securities the site offers, held once for the whole server (public reference data licensed to Tangent Atlas,
    /// not a customer's): replaced whole when the list is reloaded, read without locks, never persisted.  Searched as
    /// investment sites do: every word typed must match the ticker, the name or the kind; the exact ticker first, then a
    /// ticker starting with it, a word of the name starting with it, the name containing it, the kind; ties to the shorter
    /// ticker.
    /// </summary>
    public sealed class SecurityList
    {
        /// <summary>The most matches a search returns.</summary>
        public const int MostResults = 20;

        private static readonly char[] NameBreaks = [' ', '.', ',', '&', '-', '(', ')', '/'];

        private Entry[] entries = [];

        /// <summary>
        /// Gets how many securities it holds.
        /// </summary>
        public int Count => Volatile.Read(ref this.entries).Length;

        /// <summary>
        /// Gets when it was last loaded, if ever.
        /// </summary>
        public DateTimeOffset? LoadedAt { get; private set; }

        /// <summary>
        /// Replaces the list.
        /// </summary>
        /// <param name="securities">The new list.</param>
        /// <param name="loadedAt">When it was loaded.</param>
        public void Replace(IEnumerable<ListedSecurity> securities, DateTimeOffset loadedAt)
        {
            ArgumentNullException.ThrowIfNull(securities);
            var built = securities.DistinctBy(security => security.Code).Select(security => new Entry(security)).ToArray();
            Volatile.Write(ref this.entries, built);
            this.LoadedAt = loadedAt;
        }

        /// <summary>
        /// The securities with these tickers, those it has.
        /// </summary>
        /// <param name="codes">The tickers.</param>
        /// <returns>The securities, in the order asked.</returns>
        public IReadOnlyList<ListedSecurity> Find(IEnumerable<string> codes)
        {
            ArgumentNullException.ThrowIfNull(codes);
            var byCode = Volatile.Read(ref this.entries).ToDictionary(entry => entry.Security.Code, entry => entry.Security, StringComparer.OrdinalIgnoreCase);
            return [.. codes.Select(code => byCode.GetValueOrDefault(code.Trim())).OfType<ListedSecurity>()];
        }

        /// <summary>
        /// Whether it has a ticker, however a share class is written (BRK.B or BRK-B).
        /// </summary>
        /// <param name="code">The ticker.</param>
        /// <returns>Whether it is listed.</returns>
        public bool Has(string code)
        {
            ArgumentNullException.ThrowIfNull(code);
            var wanted = code.Trim().Replace('.', '-');
            return Volatile.Read(ref this.entries).Any(entry => string.Equals(entry.Security.Code.Replace('.', '-'), wanted, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// The best matches for what was typed, best first; none for an empty query.
        /// </summary>
        /// <param name="query">What was typed.</param>
        /// <param name="most">The most to return.</param>
        /// <returns>The matches.</returns>
        public IReadOnlyList<ListedSecurity> Search(string? query, int most = MostResults)
        {
            var words = (query ?? string.Empty).Trim().ToLower(CultureInfo.InvariantCulture).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0 || most <= 0)
            {
                return [];
            }

            return
            [
                .. Volatile.Read(ref this.entries)
                    .Select(entry => (Entry: entry, Score: Score(words, entry)))
                    .Where(item => item.Score > 0)
                    .OrderByDescending(item => item.Score)
                    .ThenBy(item => item.Entry.Security.Code.Length)
                    .ThenBy(item => item.Entry.Security.Code, StringComparer.Ordinal)
                    .Take(Math.Min(most, MostResults))
                    .Select(item => item.Entry.Security),
            ];
        }

        /// <summary>
        /// How well every typed word matches a security: the sum of each word's score, or zero when any word misses.
        /// </summary>
        private static int Score(string[] words, Entry entry)
        {
            var total = 0;
            foreach (var word in words)
            {
                var score = entry.Code == word ? 100 : entry.Code.StartsWith(word, StringComparison.Ordinal) ? 80 : entry.NameWords.Any(part => part.StartsWith(word, StringComparison.Ordinal)) ? 60 : entry.Name.Contains(word, StringComparison.Ordinal) ? 40 : entry.KindWords.Any(part => part.StartsWith(word, StringComparison.Ordinal)) ? 30 : 0;
                if (score == 0)
                {
                    return 0;
                }

                total += score;
            }

            return total;
        }

        private sealed class Entry
        {
            public Entry(ListedSecurity security)
            {
                this.Security = security;
                this.Code = security.Code.ToLower(CultureInfo.InvariantCulture);
                this.Name = security.Name.ToLower(CultureInfo.InvariantCulture);
                this.NameWords = this.Name.Split(NameBreaks, StringSplitOptions.RemoveEmptyEntries);
                this.KindWords = security.AssetType == AssetType.Fund ? ["fund", "funds", "etf"] : ["stock", "stocks", "equity", "share", "shares"];
            }

            public ListedSecurity Security { get; }

            public string Code { get; }

            public string Name { get; }

            public string[] NameWords { get; }

            public string[] KindWords { get; }
        }
    }
}
