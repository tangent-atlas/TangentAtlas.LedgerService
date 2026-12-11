// <copyright file="OperatorKey.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Service
{
    using System.Security.Cryptography;
    using System.Text;

    /// <summary>
    /// The key the ledger opens customers with.  Only the ledger may open customers; with no key configured, nobody may (the
    /// request is answered as if it didn't exist).
    /// </summary>
    /// <param name="key">The configured key, if any.</param>
    public sealed class OperatorKey(string? key)
    {
        private readonly byte[]? expected = string.IsNullOrEmpty(key) ? null : Encoding.UTF8.GetBytes(key);

        /// <summary>Says whether a presented key is the operator's.</summary>
        /// <param name="presented">The key presented.</param>
        /// <returns>True if it is.</returns>
        public bool Matches(string? presented) =>
            this.expected is not null && presented is not null && CryptographicOperations.FixedTimeEquals(this.expected, Encoding.UTF8.GetBytes(presented));
    }
}
