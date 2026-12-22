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
    /// What a portfolio's display name may be when it is public.  Within the household it may be anything the ledger takes.
    /// </summary>
    public static class DisplayNameRules
    {
        /// <summary>The most characters: as many as the ledger lets a portfolio's display name have.</summary>
        public const int LongestName = 32;

        /// <summary>Refused wherever they appear: no ordinary word or surname contains them.</summary>
        private static readonly string[] OffensiveAnywhere = [.. new[] { "asshole", "bitch", "bullshit", "faggot", "fuck", "motherf", "nigga", "nigger", "shithead", "whore" }.Select(Fold)];

        /// <summary>Refused only as a whole word, because ordinary names contain them (Scunthorpe, Matsushita, Nazir).</summary>
        private static readonly HashSet<string> OffensiveWords = [.. new[] { "chink", "cunt", "cunts", "fag", "fags", "gook", "hitler", "kike", "kkk", "nazi", "nazis", "rape", "rapist", "retard", "shit", "shits", "shitty", "slut", "sluts", "spic", "tits", "tranny", "wetback" }.Select(Fold)];

        /// <summary>Our own name, refused wherever it appears ("Tangent Atlas Support").</summary>
        private static readonly string OurName = Fold("tangentatlas");

        /// <summary>A name as others see it: trimmed, one space between words, accents composed.</summary>
        /// <param name="name">The name as typed.</param>
        /// <returns>The name to check and show.</returns>
        public static string Clean(string? name)
        {
            var spaced = string.Join(' ', (name ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries));
            return IsWellFormed(spaced) ? spaced.Normalize(NormalizationForm.FormC) : spaced;
        }

        /// <summary>Why a portfolio's public name isn't allowed.  It needn't be unique.</summary>
        /// <param name="name">The name, cleaned.</param>
        /// <returns>The reasons, in words for the person; none if it is allowed.</returns>
        public static IReadOnlyList<string> ProblemsWith(string name)
        {
            ArgumentNullException.ThrowIfNull(name);
            if (name.Length is 0 or > LongestName)
            {
                return [$"Use 1 to {LongestName} characters."];
            }

            // Control and formatting characters include those that reverse the text around them, which could rewrite the row.
            if (!IsWellFormed(name) || name.Any(character => char.GetUnicodeCategory(character) is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned))
            {
                return ["Use only letters, digits and ordinary punctuation."];
            }

            // One answer for both, so the list can't be read out of the replies.
            return IsOffensive(name) || Fold(name).Contains(OurName, StringComparison.Ordinal) ? ["That name can't be shown to others."] : [];
        }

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
