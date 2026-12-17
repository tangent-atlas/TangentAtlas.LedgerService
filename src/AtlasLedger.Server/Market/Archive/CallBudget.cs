// <copyright file="CallBudget.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market.Archive
{
    using System;
    using System.Threading;

    /// <summary>
    /// The API calls a run may spend (EODHD's plan allows a number a day).  The writer asks before each request and stops,
    /// leaving the rest for the next run, when the next one would go over.
    /// </summary>
    public sealed class CallBudget
    {
        private int spent;

        /// <summary>
        /// Initializes a new instance of the <see cref="CallBudget"/> class.
        /// </summary>
        /// <param name="limit">The calls it allows.</param>
        public CallBudget(int limit)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(limit);
            this.Limit = limit;
        }

        /// <summary>Gets the calls the budget allows.</summary>
        public int Limit { get; }

        /// <summary>Gets the calls spent so far.</summary>
        public int Spent => Volatile.Read(ref this.spent);

        /// <summary>Gets the calls left.</summary>
        public int Remaining => this.Limit - this.Spent;

        /// <summary>Whether a request that costs this many calls fits.</summary>
        /// <param name="calls">The calls.</param>
        /// <returns>True if it fits.</returns>
        public bool Allows(int calls) => calls <= this.Remaining;

        /// <summary>Counts calls spent.</summary>
        /// <param name="calls">The calls the vendor counted.</param>
        public void Spend(int calls) => Interlocked.Add(ref this.spent, calls);
    }
}
