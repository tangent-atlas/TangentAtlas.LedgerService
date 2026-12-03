// <copyright file="SqlRankingStoreTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias server;

    using server::AtlasLedger.Server.Ranking;
    using Xunit;

    /// <summary>
    /// The ranking store waits out a waking serverless database (December 2: the first production run lost its first
    /// write to "not currently available", error 40613).
    /// </summary>
    public class SqlRankingStoreTests
    {
        [Theory]
        [InlineData(40613)]
        [InlineData(40197)]
        [InlineData(40501)]
        [InlineData(49918)]
        [InlineData(-2)]
        public void AzuresTransientErrorsAreTriedAgain(int number) => Assert.True(SqlRankingStore.IsTransient(number));

        [Theory]
        [InlineData(208)] // an object that doesn't exist (a missing migration): trying again won't help
        [InlineData(18456)] // a sign-in refused
        [InlineData(2627)] // a duplicate key
        public void OtherErrorsAreNot(int number) => Assert.False(SqlRankingStore.IsTransient(number));

        [Fact]
        public void TriesLastAboutThreeMinutes() =>
            Assert.InRange((SqlRankingStore.Attempts - 1) * SqlRankingStore.RetryDelay.TotalSeconds, 150, 210);
    }
}
