// <copyright file="EodhdParser.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Service.Market
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text.Json;

    /// <summary>
    /// Reads EODHD's answers.  Kept apart from fetching so it is tested against made-up answers of the same shape (licensed prices
    /// never go into the repository).  A row it can't read is skipped, not guessed.
    /// </summary>
    public static class EodhdParser
    {
        /// <summary>Reads an exchange's list of securities.</summary>
        /// <param name="json">The answer.</param>
        /// <returns>The listings.</returns>
        public static IReadOnlyList<EodhdListing> ParseListings(string json)
        {
            var rows = new List<EodhdListing>();
            using var document = JsonDocument.Parse(json);
            foreach (var row in Array(document.RootElement))
            {
                var code = Text(row, "Code");
                var type = Text(row, "Type");
                if (code is null || type is null)
                {
                    continue;
                }

                var isFund = type.Equals("ETF", StringComparison.OrdinalIgnoreCase);
                if (!isFund && !type.Equals("Common Stock", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                rows.Add(new EodhdListing(code, Text(row, "Name") ?? code, Text(row, "Exchange") ?? string.Empty, Text(row, "Currency") ?? "USD", isFund));
            }

            return rows;
        }

        /// <summary>Reads a whole exchange's closes on a day.</summary>
        /// <param name="json">The answer.</param>
        /// <returns>The closes.</returns>
        public static IReadOnlyList<EodhdClose> ParseBulkCloses(string json)
        {
            var rows = new List<EodhdClose>();
            using var document = JsonDocument.Parse(json);
            foreach (var row in Array(document.RootElement))
            {
                if (Text(row, "code") is { } code && Day(row, "date") is { } day && Number(row, "close") is { } close && ToTick(close) is > 0 and var price)
                {
                    rows.Add(new EodhdClose(code, day, price, Number(row, "volume") is { } volume && volume >= 0 && volume <= long.MaxValue ? (long)volume : null));
                }
            }

            return rows;
        }

        /// <summary>Reads a whole exchange's dividends on a day.</summary>
        /// <param name="json">The answer.</param>
        /// <returns>The dividends, a share.</returns>
        public static IReadOnlyList<EodhdEvent> ParseBulkDividends(string json)
        {
            var rows = new List<EodhdEvent>();
            using var document = JsonDocument.Parse(json);
            foreach (var row in Array(document.RootElement))
            {
                if (Text(row, "code") is { } code && Day(row, "date") is { } day && Number(row, "dividend") is { } value && value > 0)
                {
                    rows.Add(new EodhdEvent(code, day, value));
                }
            }

            return rows;
        }

        /// <summary>Reads a whole exchange's splits on a day; "2.000000/1.000000" is two new shares for each old one.</summary>
        /// <param name="json">The answer.</param>
        /// <returns>The splits.</returns>
        public static IReadOnlyList<EodhdEvent> ParseBulkSplits(string json)
        {
            var rows = new List<EodhdEvent>();
            using var document = JsonDocument.Parse(json);
            foreach (var row in Array(document.RootElement))
            {
                if (Text(row, "code") is { } code && Day(row, "date") is { } day && Text(row, "split") is { } split &&
                    split.Split('/') is [var after, var before] &&
                    decimal.TryParse(after, NumberStyles.Float, CultureInfo.InvariantCulture, out var to) &&
                    decimal.TryParse(before, NumberStyles.Float, CultureInfo.InvariantCulture, out var from) && to > 0 && from > 0)
                {
                    rows.Add(new EodhdEvent(code, day, to / from));
                }
            }

            return rows;
        }

        /// <summary>Reads a whole exchange's delayed prices.  "NA" is no price.</summary>
        /// <param name="json">The answer.</param>
        /// <returns>The prices, by code without the exchange suffix, and the latest time any of them carries.</returns>
        public static EodhdDelayedPrices ParseDelayed(string json)
        {
            var rows = new List<KeyValuePair<string, decimal>>();
            DateTimeOffset? asOf = null;
            using var document = JsonDocument.Parse(json);
            foreach (var row in Array(document.RootElement))
            {
                if (Text(row, "code") is { } code && Number(row, "close") is { } last && last > 0 && Number(row, "timestamp") is { } seconds && seconds is > 0 and < 100_000_000_000)
                {
                    var dot = code.LastIndexOf('.');
                    rows.Add(new KeyValuePair<string, decimal>(dot > 0 ? code[..dot] : code, last));
                    var time = DateTimeOffset.FromUnixTimeSeconds((long)seconds);
                    asOf = asOf > time ? asOf : time;
                }
            }

            return new EodhdDelayedPrices(rows, asOf);
        }

        /// <summary>
        /// A close as an exchange's closing auction prints it, which is where a real broker's market-on-close order fills: whole
        /// cents, or hundredths of a cent under a dollar.  The vendor's close can be finer: the last trade off the exchange.
        /// </summary>
        private static decimal ToTick(decimal close) => Math.Round(close, close >= 1m ? 2 : 4, MidpointRounding.AwayFromZero);

        private static List<JsonElement> Array(JsonElement root) =>
            root.ValueKind == JsonValueKind.Array ? [.. root.EnumerateArray()] : [];

        private static string? Text(JsonElement row, string name) =>
            row.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text ? text : null;

        private static decimal? Number(JsonElement row, string name)
        {
            if (!row.TryGetProperty(name, out var value))
            {
                return null;
            }

            return value.ValueKind switch
            {
                JsonValueKind.Number when value.TryGetDecimal(out var number) => number,
                JsonValueKind.String when decimal.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) => number,
                _ => null,
            };
        }

        private static DateOnly? Day(JsonElement row, string name) =>
            Text(row, name) is { } text && DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;
    }
}
