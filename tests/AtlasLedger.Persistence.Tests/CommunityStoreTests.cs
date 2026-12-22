// <copyright file="CommunityStoreTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Persistence.Tests
{
    extern alias server;

    using System;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using AtlasLedger.Schema.Community;
    using Microsoft.EntityFrameworkCore;
    using server::AtlasLedger.Server.Community;
    using Xunit;

    /// <summary>
    /// Profiles and entries, the same in memory and in SQL Server: names are one person's at a time and stay reserved when given
    /// up, each person has one entry, and one portfolio is published once.
    /// </summary>
    public sealed class CommunityStoreTests
    {
        private static readonly DateTimeOffset Now = new(2026, 12, 22, 15, 0, 0, TimeSpan.Zero);

        private static readonly PersonIdentity Ann = new("https://issuer", "ann");

        private static readonly PersonIdentity Bob = new("https://issuer", "bob");

        private static CancellationToken Token => TestContext.Current.CancellationToken;

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task ANameIsOnePersonsAndStaysReservedWhenGivenUp(bool inMemory)
        {
            await using var database = await OpenAsync(inMemory);
            var store = StoreOf(database);
            Assert.Null(await store.FindProfileAsync(Ann, Token));

            var (outcome, ann) = await store.SetDisplayNameAsync(Ann, "Red Fox", Now, Token);
            Assert.Equal(DisplayNameOutcome.Set, outcome);
            Assert.Equal(ann, await store.FindProfileAsync(Ann, Token));
            Assert.Equal((DisplayNameOutcome.Taken, null), await store.SetDisplayNameAsync(Bob, "red_f0x", Now, Token));
            Assert.Null(await store.FindProfileAsync(Bob, Token));

            // The same name again is nothing; another, or another spelling, waits 30 days.
            Assert.Equal((DisplayNameOutcome.Set, ann), await store.SetDisplayNameAsync(Ann, "Red Fox", Now.AddDays(1), Token));
            Assert.Equal((DisplayNameOutcome.TooSoon, ann), await store.SetDisplayNameAsync(Ann, "Blue Fox", Now.AddDays(29), Token));
            var changed = Now.AddDays(30);
            var (_, blue) = await store.SetDisplayNameAsync(Ann, "Blue Fox", changed, Token);
            Assert.Equal(ann! with { DisplayName = "Blue Fox", NameChangedAt = changed }, blue);

            // The old name is reserved for 90 days, except from the person who had it.
            Assert.Equal(DisplayNameOutcome.Taken, (await store.SetDisplayNameAsync(Bob, "Red Fox", changed.AddDays(89), Token)).Outcome);
            Assert.Equal(DisplayNameOutcome.Set, (await store.SetDisplayNameAsync(Bob, "Red Fox", changed.AddDays(90), Token)).Outcome);
            Assert.Equal(DisplayNameOutcome.Taken, (await store.SetDisplayNameAsync(Ann, "Red Fox", changed.AddDays(91), Token)).Outcome);

            // A new spelling of one's own name keeps it.
            Assert.Equal(DisplayNameOutcome.Set, (await store.SetDisplayNameAsync(Ann, "BLUE FOX", changed.AddDays(91), Token)).Outcome);
            Assert.Equal(DisplayNameOutcome.Taken, (await store.SetDisplayNameAsync(new PersonIdentity("https://issuer", "ANN"), "Blue Fox", changed.AddDays(400), Token)).Outcome);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task ANewPictureReplacesTheOld(bool inMemory)
        {
            await using var database = await OpenAsync(inMemory);
            var store = StoreOf(database);
            Assert.Null(await store.SetAvatarAsync(Ann, [1], Now, Token));
            await store.SetDisplayNameAsync(Ann, "Red Fox", Now, Token);

            var first = (await store.SetAvatarAsync(Ann, [1, 2, 3], Now, Token))!.AvatarId!.Value;
            Assert.Equal([1, 2, 3], await store.ReadAvatarAsync(first, Token));
            var second = (await store.SetAvatarAsync(Ann, [4], Now, Token))!.AvatarId!.Value;
            Assert.Null(await store.ReadAvatarAsync(first, Token));
            Assert.Equal([4], await store.ReadAvatarAsync(second, Token));
            Assert.Null((await store.SetAvatarAsync(Ann, null, Now, Token))!.AvatarId);
            Assert.Null(await store.ReadAvatarAsync(second, Token));
            Assert.Null((await store.FindProfileAsync(Ann, Token))!.AvatarId);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task APersonHasOneEntryAndAPortfolioIsPublishedOnce(bool inMemory)
        {
            await using var database = await OpenAsync(inMemory);
            var store = StoreOf(database);
            var first = new LeaderboardEntry(Guid.NewGuid(), Guid.NewGuid(), "Growth", Now);
            Assert.Equal((PublishOutcome.NoProfile, null), await store.PublishAsync(Ann, first, "v1", Token));
            await store.SetDisplayNameAsync(Ann, "Red Fox", Now, Token);
            await store.SetDisplayNameAsync(Bob, "Blue Fox", Now, Token);

            Assert.Equal((PublishOutcome.Published, first), await store.PublishAsync(Ann, first, "v1", Token));
            Assert.Equal((PublishOutcome.PublishedByAnother, null), await store.PublishAsync(Bob, first, "v1", Token));

            // Renamed, it keeps its start; published again unchanged, nothing happens.
            var renamed = first with { PublicName = "Steady" };
            Assert.Equal((PublishOutcome.Published, renamed), await store.PublishAsync(Ann, renamed with { PublishedAt = Now.AddDays(5) }, "v1", Token));
            Assert.Equal((PublishOutcome.Published, renamed), await store.PublishAsync(Ann, renamed with { PublishedAt = Now.AddDays(6) }, "v1", Token));

            // Another portfolio, in another household, replaces it and starts again; the first is then free.
            var second = new LeaderboardEntry(Guid.NewGuid(), Guid.NewGuid(), "Bold", Now.AddDays(7));
            Assert.Equal((PublishOutcome.Published, second), await store.PublishAsync(Ann, second, "v2", Token));
            Assert.Equal(second, await store.FindEntryAsync(Ann, Token));
            Assert.Equal(PublishOutcome.Published, (await store.PublishAsync(Bob, first with { PublishedAt = Now.AddDays(7.5) }, "v2", Token)).Outcome);

            await store.RemoveEntryAsync(Ann, Now.AddDays(8), Token);
            await store.RemoveEntryAsync(Ann, Now.AddDays(9), Token);
            Assert.Null(await store.FindEntryAsync(Ann, Token));
            Assert.Equal(first with { PublishedAt = Now.AddDays(7.5) }, await store.FindEntryAsync(Bob, Token));

            if (database != null)
            {
                Assert.Equal(
                    "Published Growth v1, Renamed Steady v1, Removed Steady -, Published Bold v2, Published Growth v2, Removed Bold -",
                    await database.ExecuteAsync("SELECT STRING_AGG(CONCAT(Action, ' ', PublicName, ' ', ISNULL(Wording, '-')), ', ') WITHIN GROUP (ORDER BY OccurredAt, CASE Action WHEN 'Removed' THEN 0 ELSE 1 END) FROM community.ConsentLog;", Token));
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task ABoardIsPostedWholeAndLosesNothingButWhatIsTakenDown(bool inMemory)
        {
            await using var database = await OpenAsync(inMemory);
            var store = StoreOf(database);
            await store.SetDisplayNameAsync(Ann, "Red Fox", Now, Token);
            await store.SetDisplayNameAsync(Bob, "Blue Fox", Now, Token);
            await store.PublishAsync(Ann, new LeaderboardEntry(Guid.NewGuid(), Guid.NewGuid(), "Growth", Now), "v1", Token);
            await store.PublishAsync(Bob, new LeaderboardEntry(Guid.NewGuid(), Guid.NewGuid(), "Income", Now), "v1", Token);
            Assert.Null(await store.FindLatestBoardAsync(Token));
            var (none, unmeasured) = await store.ReadBoardAsync(Token);
            Assert.Null(none);
            Assert.All(unmeasured, standing => Assert.Equal((0, null, null), (standing.Figures.Returns, standing.Figures.SharpeRatio, standing.ScoreBefore)));

            var entries = await store.ListEntriesAsync(Token);
            var (ann, bob) = (entries.Single(entry => entry.People.Single() == Ann), entries.Single(entry => entry.People.Single() == Bob));
            var start = new DateOnly(2026, 12, 23);
            EntryDay Day(int after, decimal value) => new(start.AddDays(after), value, 0.0001234567m);

            // A week and a day of boards: the first, provisional and then final, and one to compare with it.
            await store.PostBoardAsync(new BoardDay(start.AddDays(1), false), [(ann, [Day(0, 0.01m), Day(1, 0.5m)]), (bob, [Day(0, 0.02m), Day(1, 0.021m)])], [], Now, Token);
            await store.PostBoardAsync(new BoardDay(start.AddDays(1), true), [(ann, [Day(0, 0.7m), Day(1, 0.02m)]), (bob, [])], [], Now, Token);
            await store.PostBoardAsync(new BoardDay(start.AddDays(1), true), [(ann, [Day(1, 0.9m)])], [], Now, Token);
            Assert.Equal(new BoardDay(start.AddDays(1), true), await store.FindLatestBoardAsync(Token));
            await store.PostBoardAsync(new BoardDay(start.AddDays(8), false), [(ann, [Day(1, 0.8m), Day(8, 0.0123456789m)]), (bob, [])], [], Now, Token);

            var (board, standings) = await store.ReadBoardAsync(Token);
            Assert.Equal(new BoardDay(start.AddDays(8), false), board);
            var measured = LeaderboardRules.Score([Day(0, 0.01m), Day(1, 0.02m), Day(8, 0.0123456789m)]);
            var before = LeaderboardRules.Score([Day(0, 0.01m), Day(1, 0.02m)]);
            var anns = standings.Single(standing => standing.PublicName == "Growth");
            Assert.Equal((measured.Returns, measured.TotalReturn, measured.Volatility, measured.SharpeRatio, measured.MaximumDrawdown, before.SharpeRatio), (anns.Figures.Returns, anns.Figures.TotalReturn, anns.Figures.Volatility, anns.Figures.SharpeRatio, anns.Figures.MaximumDrawdown, anns.ScoreBefore));

            // A new name keeps the score; a new portfolio, and one published again after being taken down, start with none.
            await store.PublishAsync(Ann, ann.Entry with { PublicName = "Steady", PublishedAt = Now.AddDays(9) }, "v1", Token);
            Assert.Equal(3, (await store.ReadBoardAsync(Token)).Standings.Single(standing => standing.PublicName == "Steady").Figures.Returns);
            await store.PublishAsync(Ann, new LeaderboardEntry(Guid.NewGuid(), Guid.NewGuid(), "Bold", Now.AddDays(9)), "v1", Token);
            var bold = (await store.ReadBoardAsync(Token)).Standings.Single(standing => standing.PublicName == "Bold");
            Assert.Equal((0, null), (bold.Figures.Returns, bold.ScoreBefore));

            // What was listed before the change can't give the new entry the old one's days, or take it down.
            await store.PostBoardAsync(new BoardDay(start.AddDays(9), false), [(ann, [Day(9, 0.5m)])], [ann, bob], Now.AddDays(10), Token);
            var left = Assert.Single((await store.ReadBoardAsync(Token)).Standings);
            Assert.Equal(("Bold", 0), (left.PublicName, left.Figures.Returns));
            Assert.Null(await store.FindEntryAsync(Bob, Token));
            if (database != null)
            {
                Assert.Equal(0, await database.ExecuteAsync("SELECT COUNT(*) FROM community.EntryDay;", Token));
                Assert.Equal(1, await database.ExecuteAsync("SELECT COUNT(*) FROM community.ConsentLog WHERE Action = 'Ended';", Token));
            }
        }

        [Fact]
        public async Task OfManyAskingAtOnceOneGetsTheNameAndOneThePortfolio()
        {
            await using var database = await OpenAsync(inMemory: false);
            var store = StoreOf(database);
            var people = Enumerable.Range(0, 12).Select(index => new PersonIdentity("https://issuer", $"person {index}")).ToArray();
            var names = await Task.WhenAll(people.Select(person => store.SetDisplayNameAsync(person, "Red Fox", Now, Token)));
            Assert.Single(names, name => name.Outcome == DisplayNameOutcome.Set);
            Assert.Equal(11, names.Count(name => name.Outcome == DisplayNameOutcome.Taken));

            await Task.WhenAll(people.Select((person, index) => store.SetDisplayNameAsync(person, $"Person {index}", Now.AddDays(60), Token)));
            var entry = new LeaderboardEntry(Guid.NewGuid(), Guid.NewGuid(), "Growth", Now);
            var published = await Task.WhenAll(people.Select(person => store.PublishAsync(person, entry, "v1", Token)));
            Assert.Single(published, one => one.Outcome == PublishOutcome.Published);
            Assert.Equal(11, published.Count(one => one.Outcome == PublishOutcome.PublishedByAnother));
        }

        private static ICommunityStore StoreOf(TestDatabase? database) => database == null ? new InMemoryCommunityStore() : new SqlCommunityStore(database.ConnectionString);

        private static async Task<TestDatabase?> OpenAsync(bool inMemory)
        {
            if (inMemory)
            {
                return null;
            }

            var database = await TestDatabase.CreateAsync(migrate: false, Token);
            await using var context = CommunityDbContextFactory.Create(database.ConnectionString);
            await context.Database.MigrateAsync(Token);
            return database;
        }
    }
}
