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
    /// Profiles and entries, the same in memory and in SQL Server: a display name is one person's, each person has one
    /// entry, and one portfolio is published once.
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
        public async Task ANameIsOnePersonsUntilTheyChangeIt(bool inMemory)
        {
            await using var database = await OpenAsync(inMemory);
            var store = StoreOf(database);
            var ann = (await store.SetDisplayNameAsync(Ann, "Green Heron", Now, Token))!;
            Assert.Equal(ann, await store.FindProfileAsync(Ann, Token));
            Assert.Null(await store.SetDisplayNameAsync(Bob, "GREEN-HER0N", Now, Token));
            Assert.Null(await store.FindProfileAsync(Bob, Token));   // a refused name makes no profile

            // Hers to respell, and free once she has another.
            Assert.Equal(ann with { DisplayName = "green heron" }, await store.SetDisplayNameAsync(Ann, "green heron", Now, Token));
            Assert.Equal(ann with { DisplayName = "Grey Heron" }, await store.SetDisplayNameAsync(Ann, "Grey Heron", Now, Token));
            Assert.Equal("Green Heron", (await store.SetDisplayNameAsync(Bob, "Green Heron", Now, Token))!.DisplayName);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task ANewPictureReplacesTheOld(bool inMemory)
        {
            await using var database = await OpenAsync(inMemory);
            var store = StoreOf(database);
            Assert.Null(await store.SetAvatarAsync(Ann, null, Now, Token));
            Assert.Null(await store.FindProfileAsync(Ann, Token));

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
            var first = new LeaderboardEntry(Guid.NewGuid(), Guid.NewGuid(), Now);

            Assert.Equal((PublishOutcome.NoDisplayName, null), await store.PublishAsync(Ann, first, "v1", Token));
            await NameAsync(store);
            Assert.Equal((PublishOutcome.Published, first), await store.PublishAsync(Ann, first, "v1", Token));
            Assert.Equal((PublishOutcome.PublishedByAnother, null), await store.PublishAsync(Bob, first, "v1", Token));

            // Published again, it keeps its start.
            Assert.Equal((PublishOutcome.Published, first), await store.PublishAsync(Ann, first with { PublishedAt = Now.AddDays(5) }, "v1", Token));

            // Another portfolio, in another household, replaces it and starts again; the first is then free.
            var second = new LeaderboardEntry(Guid.NewGuid(), Guid.NewGuid(), Now.AddDays(7));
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
                    "Published v1, Removed -, Published v2, Published v2, Removed -",
                    await database.ExecuteAsync("SELECT STRING_AGG(CONCAT(Action, ' ', ISNULL(Wording, '-')), ', ') WITHIN GROUP (ORDER BY OccurredAt, CASE Action WHEN 'Removed' THEN 0 ELSE 1 END) FROM community.ConsentLog;", Token));
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task ABoardIsPostedWholeAndLosesNothingButWhatIsTakenDown(bool inMemory)
        {
            await using var database = await OpenAsync(inMemory);
            var store = StoreOf(database);
            await NameAsync(store);
            await store.PublishAsync(Ann, new LeaderboardEntry(Guid.NewGuid(), Guid.NewGuid(), Now), "v1", Token);
            await store.PublishAsync(Bob, new LeaderboardEntry(Guid.NewGuid(), Guid.NewGuid(), Now), "v1", Token);
            Assert.Null(await store.FindLatestBoardAsync(Token));
            var (none, unmeasured) = await store.ReadBoardAsync(Token);
            Assert.Null(none);
            Assert.All(unmeasured, standing => Assert.Equal((0, null, null), (standing.Figures.Returns, standing.Figures.SharpeRatio, standing.ScoreBefore)));

            var entries = await store.ListEntriesAsync(Token);
            var (ann, bob) = (entries.Single(entry => entry.People.Single() == Ann), entries.Single(entry => entry.People.Single() == Bob));
            var start = new DateOnly(2026, 12, 23);
            EntryDay Day(int after, decimal value) => new(start.AddDays(after), value, 0.0001234567m);

            // A week and a day of boards: the first, provisional and then final, and one to compare with it.  A day already there
            // takes a corrected return, on a later board too, but a final board itself is never posted again.
            await store.PostBoardAsync(new BoardDay(start.AddDays(1), false), [(ann, [Day(0, 0.01m), Day(1, 0.5m)]), (bob, [Day(0, 0.02m), Day(1, 0.021m)])], [], Now, Token);
            await store.PostBoardAsync(new BoardDay(start.AddDays(1), true), [(ann, [Day(0, 0.03m), Day(1, 0.02m)]), (bob, [])], [], Now, Token);
            await store.PostBoardAsync(new BoardDay(start.AddDays(1), true), [(ann, [Day(1, 0.9m)])], [], Now, Token);
            Assert.Equal(new BoardDay(start.AddDays(1), true), await store.FindLatestBoardAsync(Token));
            await store.PostBoardAsync(new BoardDay(start.AddDays(8), false), [(ann, [Day(1, 0.04m), Day(8, 0.0123456789m)]), (bob, [])], [], Now, Token);

            var (board, standings) = await store.ReadBoardAsync(Token);
            Assert.Equal(new BoardDay(start.AddDays(8), false), board);
            var measured = LeaderboardRules.Score([Day(0, 0.03m), Day(1, 0.04m), Day(8, 0.0123456789m)]);
            var before = LeaderboardRules.Score([Day(0, 0.03m), Day(1, 0.02m)]);
            var anns = standings.Single(standing => standing.Profile.DisplayName == "Ann");
            Assert.Equal((measured.Returns, measured.TotalReturn, measured.Volatility, measured.SharpeRatio, measured.MaximumDrawdown, before.SharpeRatio), (anns.Figures.Returns, anns.Figures.TotalReturn, anns.Figures.Volatility, anns.Figures.SharpeRatio, anns.Figures.MaximumDrawdown, anns.ScoreBefore));

            // Publishing it again, or a new name, keeps the score; a new portfolio, and one published again after being taken down, start with none.
            await store.PublishAsync(Ann, ann.Entry with { PublishedAt = Now.AddDays(9) }, "v1", Token);
            await store.SetDisplayNameAsync(Ann, "Annie", Now, Token);
            Assert.Equal(3, (await store.ReadBoardAsync(Token)).Standings.Single(standing => standing.Profile.DisplayName == "Annie").Figures.Returns);
            await store.PublishAsync(Ann, new LeaderboardEntry(Guid.NewGuid(), Guid.NewGuid(), Now.AddDays(9)), "v1", Token);
            var bold = (await store.ReadBoardAsync(Token)).Standings.Single(standing => standing.Profile.DisplayName == "Annie");
            Assert.Equal((0, null), (bold.Figures.Returns, bold.ScoreBefore));

            // What was listed before the change can't give the new entry the old one's days, or take it down.
            await store.PostBoardAsync(new BoardDay(start.AddDays(9), false), [(ann, [Day(9, 0.5m)])], [ann, bob], Now.AddDays(10), Token);
            var left = Assert.Single((await store.ReadBoardAsync(Token)).Standings);
            Assert.Equal(("Annie", 0), (left.Profile.DisplayName, left.Figures.Returns));
            Assert.Null(await store.FindEntryAsync(Bob, Token));
            if (database != null)
            {
                Assert.Equal(0, await database.ExecuteAsync("SELECT COUNT(*) FROM community.EntryDay;", Token));
                Assert.Equal(1, await database.ExecuteAsync("SELECT COUNT(*) FROM community.ConsentLog WHERE Action = 'Ended';", Token));
            }
        }

        [Fact]
        public async Task OfManyAskingAtOnceOneGetsThePortfolio()
        {
            await using var database = await OpenAsync(inMemory: false);
            var store = StoreOf(database);
            var people = Enumerable.Range(0, 12).Select(index => new PersonIdentity("https://issuer", $"person {index}")).ToArray();
            var entry = new LeaderboardEntry(Guid.NewGuid(), Guid.NewGuid(), Now);
            foreach (var (index, person) in people.Index())
            {
                await store.SetDisplayNameAsync(person, $"Person {index}", Now, Token);
            }

            var published = await Task.WhenAll(people.Select(person => store.PublishAsync(person, entry, "v1", Token)));
            Assert.Single(published, one => one.Outcome == PublishOutcome.Published);
            Assert.Equal(11, published.Count(one => one.Outcome == PublishOutcome.PublishedByAnother));
        }

        [Fact]
        public async Task OfManyAskingAtOnceOneGetsTheName()
        {
            await using var database = await OpenAsync(inMemory: false);
            var store = StoreOf(database);
            var named = await Task.WhenAll(Enumerable.Range(0, 12).Select(index => store.SetDisplayNameAsync(new PersonIdentity("https://issuer", $"person {index}"), "Green Heron", Now, Token)));
            Assert.Single(named, profile => profile != null);
            Assert.Equal(1, await database!.ExecuteAsync("SELECT COUNT(*) FROM community.Profile;", Token));
        }

        private static async Task NameAsync(ICommunityStore store)
        {
            await store.SetDisplayNameAsync(Ann, "Ann", Now, Token);
            await store.SetDisplayNameAsync(Bob, "Bob", Now, Token);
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
