// <copyright file="ClockFact.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using System;

    /// <summary>
    /// The time, for rules that need it (overrides expire).  One per session: every clock fact equals every other, so the
    /// session updates it in place.  It moves on once a minute, so the rules that read it fire at most once a minute.
    /// </summary>
    public sealed class ClockFact : IEquatable<ClockFact>
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ClockFact"/> class.
        /// </summary>
        /// <param name="now">The time.</param>
        public ClockFact(DateTimeOffset now)
        {
            this.Now = now;
        }

        /// <summary>
        /// Gets the time, to the minute.
        /// </summary>
        public DateTimeOffset Now { get; }

        /// <inheritdoc/>
        public bool Equals(ClockFact? other) => other is not null;

        /// <inheritdoc/>
        public override bool Equals(object? obj) => obj is ClockFact;

        /// <inheritdoc/>
        public override int GetHashCode() => typeof(ClockFact).GetHashCode();
    }
}
