// <copyright file="RepeatedProblemsTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias server;

    using System;
    using server::AtlasLedger.Server.Diagnostics;
    using Xunit;

    /// <summary>
    /// A repeating problem is one line in the log: logged the first time, then once an hour while it goes on, and its end
    /// said once.
    /// </summary>
    public class RepeatedProblemsTests
    {
        [Fact]
        public void ARepeatingProblemIsLoggedOnceAnHourAndItsEndOnce()
        {
            var clock = new Clock(new DateTimeOffset(2026, 11, 29, 18, 0, 0, TimeSpan.Zero));
            var problems = new RepeatedProblems(clock);

            Assert.True(problems.ShouldLog("rules:a"));
            Assert.False(problems.ShouldLog("rules:a"));    // every cycle after: held back
            Assert.True(problems.ShouldLog("rules:b"));     // another tenant is its own problem
            clock.Now += TimeSpan.FromMinutes(59);
            Assert.False(problems.ShouldLog("rules:a"));
            clock.Now += TimeSpan.FromMinutes(1);
            Assert.True(problems.ShouldLog("rules:a"));     // an hour on: a reminder

            Assert.True(problems.Cleared("rules:a"));       // it ended: say so once
            Assert.False(problems.Cleared("rules:a"));
            Assert.False(problems.Cleared("rules:c"));      // never a problem: nothing to say
            Assert.True(problems.ShouldLog("rules:a"));     // back again: logged at once
        }

        private sealed class Clock(DateTimeOffset now) : TimeProvider
        {
            public DateTimeOffset Now { get; set; } = now;

            public override DateTimeOffset GetUtcNow() => this.Now;
        }
    }
}
