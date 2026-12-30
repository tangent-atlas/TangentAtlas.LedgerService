// <copyright file="LeaderboardTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias server;
    extern alias client;

    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using client::AtlasLedger.Client.Api;
    using client::AtlasLedger.Client.Scripts;
    using client::AtlasLedger.Model;
    using Microsoft.Extensions.Logging.Abstractions;
    using Microsoft.Extensions.Options;
    using server::AtlasLedger.Server.Accounting;
    using server::AtlasLedger.Server.Community;
    using server::AtlasLedger.Server.Holdings;
    using Xunit;
    using AccountDay = server::AtlasLedger.Server.Holdings.AccountDay;

    /// <summary>
    /// The leaderboard's scores: only what was published, only from the first close after, exactly what the formula says, and
    /// settled once the vendor no longer corrects its closes.
    /// </summary>
    public sealed class LeaderboardTests : IClassFixture<ServerFixture>
    {
        private const string Issuer = "https://issuer";

        private const decimal RiskFree = 0.0002m;

        // A Monday; the market is open every day of the two weeks from it.
        private static readonly DateOnly Monday = new(2026, 12, 7);

        private readonly ServerFixture server;

        /// <summary>Initializes a new instance of the <see cref="LeaderboardTests"/> class.</summary>
        /// <param name="server">A server, for its ledger; its rules are off, so each test says what they published.</param>
        public LeaderboardTests(ServerFixture server)
        {
            this.server = server;
        }

        private static CancellationToken Token => TestContext.Current.CancellationToken;

        [Theory]
        [InlineData("2026-12-07 19:59", "2026-12-04", true)]
        [InlineData("2026-12-07 20:00", "2026-12-07", false)]
        [InlineData("2026-12-08 08:59", "2026-12-07", false)]
        [InlineData("2026-12-08 09:00", "2026-12-07", true)]
        [InlineData("2026-12-12 09:00", "2026-12-11", true)]
        [InlineData("2026-12-25 21:00", "2026-12-24", true)]
        public void ABoardIsDueInTheEveningAndSettledInTheMorning(string newYork, string date, bool isFinal) =>
            Assert.Equal(new BoardDay(DateOnly.Parse(date, CultureInfo.InvariantCulture), isFinal), LeaderboardRules.Due(At(newYork)));

        [Fact]
        public void AScoreStartsAtTheFirstCloseAfterPublishing()
        {
            var history = History(Guid.NewGuid(), 0.5m, 0.5m, 0.01m, 0.02m);
            DateOnly[] Counted(string publishedAt) => [.. LeaderboardRules.DaysThatCount(At(publishedAt), history, Monday.AddDays(3)).Select(day => day.Date)];

            // Published on Tuesday, before its close: Tuesday's close is the start, so Wednesday's return is the first.
            Assert.Equal([Monday.AddDays(2), Monday.AddDays(3)], Counted("2026-12-08 11:00"));
            Assert.Equal([Monday.AddDays(3)], Counted("2026-12-08 16:01"));
            Assert.Equal([Monday.AddDays(2)], LeaderboardRules.DaysThatCount(At("2026-12-08 11:00"), history, Monday.AddDays(2)).Select(day => day.Date));

            // No rate, no day: the score never counts a missing rate as zero.
            Assert.Empty(LeaderboardRules.DaysThatCount(At("2026-12-01 11:00"), history with { Days = [.. history.Days.Select(day => day with { RiskFreeReturn = null })] }, Monday.AddDays(3)));
        }

        [Fact]
        public void TheScoreIsAHandCalculation()
        {
            // Excess returns of 1%, 2% and -1%: mean 0.0066667, sample deviation 0.0152753, times the root of 252.
            var figures = LeaderboardRules.Score([.. new[] { 0.0102m, 0.0202m, -0.0098m }.Select((value, index) => new EntryDay(Monday.AddDays(index), value, RiskFree))]);
            Assert.Equal(6.928203m, figures.SharpeRatio);
            Assert.Equal(0.020506m, figures.TotalReturn);
            Assert.Equal(0.0098m, figures.MaximumDrawdown);
            Assert.Equal(3, figures.Returns);
            Assert.Null(LeaderboardRules.Score([new EntryDay(Monday, 0.01m, RiskFree)]).SharpeRatio);
            Assert.Null(LeaderboardRules.Score([new EntryDay(Monday, 0m, 0.0001m), new EntryDay(Monday.AddDays(1), 0m, 0.0002m)]).SharpeRatio);   // all in cash
        }

        [Fact]
        public void ADayTakesACorrectedReturnForTenDaysAndIsThenSettled()
        {
            var (posted, corrected) = (new EntryDay(Monday, 0.01m, RiskFree), new EntryDay(Monday, 0.02m, RiskFree));
            bool Writes(EntryDay day, EntryDay? there, int daysAfter) => LeaderboardRules.Writes(day, there, new BoardDay(Monday.AddDays(daysAfter), false));
            Assert.True(Writes(corrected, posted, 0));
            Assert.True(Writes(corrected, posted, 10));
            Assert.False(Writes(corrected, posted, 11));
            Assert.False(Writes(posted, posted with { }, 0));   // nothing changed
            Assert.True(Writes(posted, null, 30));
        }

        [Fact]
        public void EqualScoresShareAPlaceAndNoScoreHasNone()
        {
            var rows = LeaderboardRules.Rank([Standing("Ann", 1m, 3m), Standing("Bob", 2m, 1m), Standing("Cat", null, null), Standing("Dan", 1m, null), Standing("Eve", -1m, 2m)]);
            Assert.Equal(
                [("Bob", 1, 2), ("Ann", 2, -1), ("Dan", 2, null), ("Eve", 4, -2), ("Cat", null, null)],
                rows.Select(row => (row.DisplayName, row.Rank, row.Moved)));
        }

        [Fact]
        public async Task OnlyPublishedPortfoliosAreScoredAndACorrectedDayIsPostedAgain()
        {
            var (ann, bob, cat) = (new PersonIdentity(Issuer, "ann"), new PersonIdentity(Issuer, "bob"), new PersonIdentity(Issuer, "cat"));
            var (home, other) = (Guid.NewGuid(), Guid.NewGuid());
            var (growth, secret, steady, hidden) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            await this.HouseholdAsync(home, [ann, cat], growth, secret);
            await this.HouseholdAsync(other, [bob], steady, hidden);
            var store = new InMemoryCommunityStore();
            await PublishAsync(store, ann, "Red Fox", home, growth, "2026-12-07 11:00");
            await PublishAsync(store, bob, "Blue Fox", other, steady, "2026-12-07 11:00");
            var ledger = (server::AtlasLedger.Model.Ledger)this.server.Services.GetService(typeof(server::AtlasLedger.Model.Ledger))!;
            var holdings = new HoldingsStore();
            var clock = new Clock();
            var service = NewService();

            LeaderboardService NewService() => new(ledger, holdings, store, Options.Create(new LeaderboardOptions()), clock, NullLogger<LeaderboardService>.Instance);

            async Task<string> BoardAsync()
            {
                var (board, standings) = await store.ReadBoardAsync(Token);
                return $"{board?.Date:MM-dd} {board?.IsFinal}: " + string.Join(", ", LeaderboardRules.Rank(standings).Select(row => $"{row.DisplayName} {row.Rank} {row.TotalReturn:0.0000} {row.Days}"));
            }

            void Rules(params decimal[] growthReturns)
            {
                holdings.Publish(Snapshot(home, History(growth, growthReturns), History(secret, 0.9m, 0.8m, 0.9m, 0.8m)));
                holdings.Publish(Snapshot(other, History(steady, 0m, 0.01m, 0.02m, 0.01m), History(hidden, 0.9m, 0.8m, 0.9m, 0.8m)));
            }

            // Nothing is posted until the rules have been over every household with an entry.
            clock.Now = At("2026-12-09 20:00");
            Assert.False(await service.PostAsync(Token));
            Assert.Null((await store.ReadBoardAsync(Token)).Board);
            Assert.Equal(2, (await store.ReadBoardAsync(Token)).Standings.Count);

            // Monday's own 50% isn't counted: the score starts at Monday's close.
            Rules(0.5m, 0.01m, 0.03m);
            Assert.True(await service.PostAsync(Token));
            Assert.Equal("12-09 False: Blue Fox 1 0.0302 2, Red Fox 2 0.0403 2", await BoardAsync());
            Assert.False(await service.PostAsync(Token));

            // In the morning a late close changes Wednesday, and a corrected one Tuesday.
            Rules(0.5m, 0.02m, 0.01m);
            clock.Now = At("2026-12-10 09:00");
            Assert.True(await service.PostAsync(Token));
            Assert.Equal("12-09 True: Blue Fox 1 0.0302 2, Red Fox 1 0.0302 2", await BoardAsync());

            // The board is final, even for a server that has just started; the next evening's has its day and Wednesday corrected.
            Rules(0.5m, 0.02m, 0.02m, 0m);
            var restarted = NewService();
            Assert.False(await restarted.PostAsync(Token));
            clock.Now = At("2026-12-10 20:00");
            Assert.True(await service.PostAsync(Token));
            Assert.Equal("12-10 False: Blue Fox 1 0.0405 3, Red Fox 2 0.0404 3", await BoardAsync());

            // The portfolio is closed: its entry comes down, and the board has no gap.
            var tool = new LedgerApiClient(this.server.HttpClient, DevelopmentCallers.Tool);
            var node = await tool.GetAsync<NodeDto>(other, "Node", steady.ToString(), Token);
            node.NodeStatus = NodeStatus.Closed;
            await tool.ApplyAsync(other, new LedgerScript().Update("Node", new { node.NodeId }, node), Token);
            clock.Now = At("2026-12-11 09:00");
            Assert.True(await service.PostAsync(Token));
            Assert.Null(await store.FindEntryAsync(bob, Token));
            Assert.Equal("12-10 True: Red Fox 1 0.0404 3", await BoardAsync());
        }

        private static DateTimeOffset At(string newYork)
        {
            var local = DateTime.Parse(newYork, CultureInfo.InvariantCulture);
            return new DateTimeOffset(local, MarketCalendar.Zone.GetUtcOffset(local));
        }

        private static Standing Standing(string name, decimal? score, decimal? before) =>
            new(new StoredProfile(Guid.NewGuid(), name, null), new PerformanceFigures(score == null ? 0 : 5, null, null, null, score, null), before);

        private static PortfolioHistory History(Guid portfolioId, params decimal[] returns) =>
            new(portfolioId, [.. returns.Select((value, index) => new AccountDay(Monday.AddDays(index), 1000m, 0m, value, RiskFree))], AccountHistoryFold.Statistics(portfolioId, [], []), CurrencyCode.PlayMoney);

        // The dollar books beside it must never be the ones scored.
        private static HoldingsSnapshot Snapshot(Guid tenantId, params PortfolioHistory[] portfolios) =>
            new(tenantId, DateTimeOffset.UtcNow, [], [], [], [], [], [], [], [], [], [], [], [], [], [], [.. portfolios.Select(history => new PortfolioBooksSet(history.PortfolioId, [History(history.PortfolioId, 0.7m, 0.6m, 0.7m, 0.6m) with { Currency = CurrencyCode.UnitedStatesDollar }, history]))]);

        private static async Task PublishAsync(InMemoryCommunityStore store, PersonIdentity person, string name, Guid tenantId, Guid portfolioId, string at)
        {
            Assert.NotNull(await store.SetDisplayNameAsync(person, name, At(at), Token));
            Assert.Equal(PublishOutcome.Published, (await store.PublishAsync(person, new LeaderboardEntry(tenantId, portfolioId, At(at)), "v1", Token)).Outcome);
        }

        private async Task HouseholdAsync(Guid tenantId, IEnumerable<PersonIdentity> people, params Guid[] portfolios)
        {
            var script = new LedgerScript();
            foreach (var portfolio in portfolios)
            {
                script.Insert("Node", new NodeDto { NodeId = portfolio, DisplayName = "Smith Family IRA", FullName = "Smith Family IRA", NodeType = NodeType.Portfolio, NodeStatus = NodeStatus.Active });
            }

            foreach (var person in people)
            {
                script.Insert("User", new UserDto { UserId = Guid.NewGuid(), IdentityIssuer = person.Issuer, IdentitySubject = person.Subject });
            }

            await new LedgerApiClient(this.server.HttpClient, DevelopmentCallers.Tool).ApplyAsync(tenantId, script, Token);
        }

        private sealed class Clock : TimeProvider
        {
            public DateTimeOffset Now { get; set; }

            public override DateTimeOffset GetUtcNow() => this.Now;
        }
    }
}
