// <copyright file="DisplayNameRules.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;
    using System.Buffers;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Text;

    /// <summary>
    /// What a public name may be, and when two names are the same.  The website uses it to answer while a person types; the
    /// ledger decides.
    /// </summary>
    public static class DisplayNameRules
    {
        /// <summary>The fewest characters in a display name.</summary>
        public const int ShortestDisplayName = 3;

        /// <summary>The most characters in a display name.</summary>
        public const int LongestDisplayName = 24;

        /// <summary>The most characters in a portfolio's public name: as many as the ledger lets a portfolio's own name have.</summary>
        public const int LongestPortfolioName = 32;

        /// <summary>The longest key <see cref="KeyOf"/> makes: a letter such as æ becomes two.</summary>
        public const int LongestKey = LongestDisplayName * 2;

        /// <summary>Refused wherever they appear: no ordinary word or surname contains them.</summary>
        private static readonly string[] OffensiveAnywhere = [.. new[] { "asshole", "bitch", "bullshit", "faggot", "fuck", "motherf", "nigga", "nigger", "shithead", "whore" }.Select(Fold)];

        /// <summary>Refused only as a whole word, because ordinary names contain them (Scunthorpe, Matsushita, Nazir).</summary>
        private static readonly HashSet<string> OffensiveWords = [.. new[] { "chink", "cunt", "cunts", "fag", "fags", "gook", "hitler", "kike", "kkk", "nazi", "nazis", "rape", "rapist", "retard", "shit", "shits", "shitty", "slut", "sluts", "spic", "tits", "tranny", "wetback" }.Select(Fold)];

        /// <summary>Names that would pass for ours, with or without a number after them ("Joe 10" is a forward-test account).</summary>
        private static readonly HashSet<string> Reserved = [.. new[] { "admin", "administrator", "joe", "leaderboard", "moderator", "official", "playmoney", "staff", "support", "system" }.Select(Fold)];

        /// <summary>Our own name, refused wherever it appears ("Tangent Atlas Support").</summary>
        private static readonly string OurName = Fold("tangentatlas");

        /// <summary>A display name as it is kept: trimmed, one space between words, accents composed.</summary>
        /// <param name="name">The name as typed.</param>
        /// <returns>The name to check and keep.</returns>
        public static string Clean(string? name)
        {
            var spaced = string.Join(' ', (name ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries));
            return IsWellFormed(spaced) ? spaced.Normalize(NormalizationForm.FormC) : spaced;
        }

        /// <summary>Why a display name isn't allowed.</summary>
        /// <param name="name">The name, cleaned.</param>
        /// <returns>The reasons, in words for the person; none if it is allowed.</returns>
        public static IReadOnlyList<string> ProblemsWith(string name)
        {
            ArgumentNullException.ThrowIfNull(name);
            var problems = new List<string>();
            if (name.Length is < ShortestDisplayName or > LongestDisplayName)
            {
                problems.Add($"Use {ShortestDisplayName} to {LongestDisplayName} characters.");
            }

            if (!name.All(IsAllowed))
            {
                // Latin letters only, accents included: another alphabet's а or ο is indistinguishable from ours on the page.
                problems.Add("Use only Latin letters, digits, spaces, hyphens, underscores and periods.");
            }
            else if (KeyOf(name).Length == 0)
            {
                problems.Add("Use at least one letter or digit.");
            }
            else if (IsReserved(name) || IsOffensive(name))
            {
                // One answer for both, so the list can't be read out of the replies.
                problems.Add("That name isn't available.");
            }

            return problems;
        }

        /// <summary>Why a portfolio's public name isn't allowed.  Freer than a display name: it identifies nobody, and needn't be unique.</summary>
        /// <param name="name">The name, cleaned.</param>
        /// <returns>The reasons, in words for the person; none if it is allowed.</returns>
        public static IReadOnlyList<string> ProblemsWithPortfolioName(string name)
        {
            ArgumentNullException.ThrowIfNull(name);
            if (name.Length is 0 or > LongestPortfolioName)
            {
                return [$"Use 1 to {LongestPortfolioName} characters."];
            }

            // Control and formatting characters include those that reverse the text around them, which could rewrite the row.
            if (!IsWellFormed(name) || name.Any(character => char.GetUnicodeCategory(character) is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned))
            {
                return ["Use only letters, digits and ordinary punctuation."];
            }

            return IsOffensive(name) ? ["That name isn't available."] : [];
        }

        /// <summary>
        /// The key a display name is unique by: two names with the same key look alike.  Case, accents, spaces and punctuation
        /// don't count, and characters easily taken for one another are the same (0 and o; 1, I and l; rn and m).
        /// </summary>
        /// <param name="name">The name, allowed by <see cref="ProblemsWith"/>.</param>
        /// <returns>The key: lower-case letters, and the digit 9.</returns>
        public static string KeyOf(string name)
        {
            ArgumentNullException.ThrowIfNull(name);
            return Fold(name).Replace("rn", "m", StringComparison.Ordinal).Replace("vv", "w", StringComparison.Ordinal);
        }

        private static bool IsAllowed(char character) =>
            character is ' ' or '-' or '_' or '.' || char.IsAsciiLetterOrDigit(character) || (character is >= '\u00C0' and <= '\u017F' && char.IsLetter(character));

        private static bool IsReserved(string name) =>
            Fold(name).Contains(OurName, StringComparison.Ordinal) || Reserved.Contains(Fold(name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9', ' ', '-', '_', '.')));

        private static bool IsOffensive(string name)
        {
            // Word by word, so "push it" is fine, and then as one word, so spacing the letters out doesn't help.
            var words = name.Split([' ', '-', '_', '.', ',', '/', '&', '(', ')'], StringSplitOptions.RemoveEmptyEntries).Select(Fold).Append(Fold(name));
            return words.Any(word => OffensiveWords.Contains(word) || OffensiveAnywhere.Any(offensive => word.Contains(offensive, StringComparison.Ordinal)));
        }

        private static bool IsWellFormed(string name)
        {
            // Half of a surrogate pair can't be normalized, or stored and read back.
            var rest = name.AsSpan();
            while (!rest.IsEmpty)
            {
                if (Rune.DecodeFromUtf16(rest, out _, out var length) != OperationStatus.Done)
                {
                    return false;
                }

                rest = rest[length..];
            }

            return true;
        }

        private static string Fold(string name)
        {
            var folded = new StringBuilder(name.Length);
            foreach (var character in (IsWellFormed(name) ? name : string.Empty).Normalize(NormalizationForm.FormKD).ToLowerInvariant())
            {
                _ = character switch
                {
                    '0' or 'ø' => folded.Append('o'),
                    '1' or 'i' or 'ı' or 'ł' => folded.Append('l'),
                    '2' => folded.Append('z'),
                    '3' => folded.Append('e'),
                    '4' => folded.Append('a'),
                    '5' or 'ſ' => folded.Append('s'),
                    '6' => folded.Append('g'),
                    '7' or 'ŧ' => folded.Append('t'),
                    '8' => folded.Append('b'),
                    'đ' or 'ð' => folded.Append('d'),
                    'ħ' => folded.Append('h'),
                    'ĸ' => folded.Append('k'),
                    'ŋ' => folded.Append('n'),
                    'þ' => folded.Append('p'),
                    'ß' => folded.Append("ss"),
                    'æ' => folded.Append("ae"),
                    'œ' => folded.Append("oe"),
                    _ when char.IsAsciiLetterOrDigit(character) => folded.Append(character),
                    _ => folded,   // accents (separate marks once decomposed), spaces and punctuation
                };
            }

            return folded.ToString();
        }
    }
}
