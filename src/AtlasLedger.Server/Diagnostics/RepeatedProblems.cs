// <copyright file="RepeatedProblems.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Diagnostics
{
    using System;
    using System.Collections.Concurrent;

    /// <summary>
    /// Keeps a repeating problem to one line in the log (founder, November 29: the log holds what needs to be known; what
    /// can be looked up lives elsewhere).  The first time a problem is seen it is logged; while it goes on, it is logged
    /// again at most once an <see cref="Interval"/>, as a reminder that it hasn't gone away; when it clears, the caller can
    /// say so once.  A problem is named by a key: what failed and for whom, such as "rules:&lt;tenant&gt;".
    /// </summary>
    public sealed class RepeatedProblems
    {
        private readonly ConcurrentDictionary<string, DateTimeOffset> logged = new(StringComparer.Ordinal);
        private readonly TimeProvider time;

        /// <summary>Initializes a new instance of the <see cref="RepeatedProblems"/> class.Makes the record, reminding of a problem that goes on once an hour.</summary>
        /// <param name="time">The clock.</param>
        public RepeatedProblems(TimeProvider? time = null)
        {
            this.time = time ?? TimeProvider.System;
        }

        /// <summary>Gets how long a problem that goes on is kept out of the log before it is logged again.</summary>
        public TimeSpan Interval { get; init; } = TimeSpan.FromHours(1);

        /// <summary>
        /// Notes that a problem happened, and says whether to log it: the first time, and then once an interval while it goes on.
        /// </summary>
        /// <param name="key">What failed and for whom.</param>
        /// <returns>True to log it.</returns>
        public bool ShouldLog(string key)
        {
            var now = this.time.GetUtcNow();
            var log = false;
            this.logged.AddOrUpdate(
                key,
                _ =>
                {
                    log = true;
                    return now;
                },
                (_, last) =>
                {
                    log = now - last >= this.Interval;
                    return log ? now : last;
                });
            return log;
        }

        /// <summary>Notes that a problem has cleared, and says whether it was one that had been logged (so its end can be said once).</summary>
        /// <param name="key">What failed and for whom.</param>
        /// <returns>True when the problem had been logged.</returns>
        public bool Cleared(string key) => !this.logged.IsEmpty && this.logged.TryRemove(key, out _);
    }
}
