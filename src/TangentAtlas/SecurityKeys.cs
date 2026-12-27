// <copyright file="SecurityKeys.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;
    using System.Security.Cryptography;
    using System.Text;

    /// <summary>
    /// Keys made from what a record is (RFC 9562 name-based UUIDs, version 5): the same identity always gives the same key,
    /// before and after a restart, so a record the rules recompute is the same record and never a second one.  Nothing is
    /// keyed on a ticker.  The website uses the same keys for the same records, so both name one row.
    /// </summary>
    public static class SecurityKeys
    {
        /// <summary>The namespace of every key made here.</summary>
        private static readonly Guid Namespace = new Guid("6f1d3c52-8a0e-4b7a-9d55-2c4e1b7f0a93");

        /// <summary>A company's asset in a currency: its SEC CIK (leading zeros ignored) and the currency it trades in.</summary>
        /// <param name="cik">The company's CIK.</param>
        /// <param name="currency">The currency (USD, PMD).</param>
        /// <returns>The asset's key.</returns>
        public static Guid ForCompany(string cik, string currency)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(cik);
            ArgumentException.ThrowIfNullOrWhiteSpace(currency);
            return Named("Company", cik.Trim().TrimStart('0'), currency.Trim().ToUpperInvariant());
        }

        /// <summary>Whether a key was made here, from what its record is, rather than drawn for a record a person added.</summary>
        /// <param name="key">The key.</param>
        /// <returns>Whether it was.</returns>
        public static bool IsNamed(Guid key) => key.Version == 5;

        /// <summary>A key from the parts of a record's identity.</summary>
        /// <param name="parts">The parts, in order; each is written as text.</param>
        /// <returns>The key.</returns>
        public static Guid Named(params object[] parts)
        {
            ArgumentNullException.ThrowIfNull(parts);
            var name = Encoding.UTF8.GetBytes(string.Join('|', Array.ConvertAll(parts, part => Convert.ToString(part, System.Globalization.CultureInfo.InvariantCulture))));
            Span<byte> space = stackalloc byte[16];
            Namespace.TryWriteBytes(space, bigEndian: true, out _);
            var input = new byte[16 + name.Length];
            space.CopyTo(input);
            name.CopyTo(input, 16);
#pragma warning disable CA5350 // SHA-1 is what version 5 is defined by; it identifies, it doesn't protect.
            var hash = SHA1.HashData(input);
#pragma warning restore CA5350
            hash[6] = (byte)((hash[6] & 0x0F) | 0x50);
            hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
            return new Guid(hash.AsSpan(0, 16), bigEndian: true);
        }
    }
}
