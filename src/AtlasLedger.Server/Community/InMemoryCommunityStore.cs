// <copyright file="InMemoryCommunityStore.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Community
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;

    /// <summary>Profiles and entries in memory, for a server with no database.</summary>
    public sealed class InMemoryCommunityStore : ICommunityStore
    {
        private readonly Lock gate = new();

        private readonly Dictionary<PersonIdentity, StoredProfile> profiles = [];

        private readonly Dictionary<string, NameClaim> claims = new(StringComparer.Ordinal);

        private readonly Dictionary<Guid, byte[]> avatars = [];

        private readonly Dictionary<Guid, LeaderboardEntry> entries = [];

        private readonly Dictionary<Guid, SortedList<DateOnly, EntryDay>> days = [];

        private readonly SortedList<DateOnly, (BoardDay Board, Dictionary<Guid, PerformanceFigures> Figures)> boards = [];

        /// <inheritdoc/>
        public Task<StoredProfile?> FindProfileAsync(PersonIdentity person, CancellationToken cancellationToken)
        {
            lock (this.gate)
            {
                return Task.FromResult(this.profiles.GetValueOrDefault(person));
            }
        }

        /// <inheritdoc/>
        public Task<(DisplayNameOutcome Outcome, StoredProfile? Profile)> SetDisplayNameAsync(PersonIdentity person, string displayName, DateTimeOffset now, CancellationToken cancellationToken)
        {
            lock (this.gate)
            {
                var profile = this.profiles.GetValueOrDefault(person);
                if (profile?.DisplayName == displayName)
                {
                    return Task.FromResult((DisplayNameOutcome.Set, (StoredProfile?)profile));
                }

                var key = DisplayNameRules.KeyOf(displayName);
                var outcome = CommunityRules.DecideName(profile, this.claims.GetValueOrDefault(key), now);
                if (outcome == DisplayNameOutcome.Set)
                {
                    if (profile != null)
                    {
                        this.claims[DisplayNameRules.KeyOf(profile.DisplayName)] = new NameClaim(profile.ProfileId, now + CommunityRules.NameReservation);
                    }

                    profile = (profile ?? new StoredProfile(Guid.NewGuid(), displayName, null, now)) with { DisplayName = displayName, NameChangedAt = now };
                    this.claims[key] = new NameClaim(profile.ProfileId, null);
                    this.profiles[person] = profile;
                }

                return Task.FromResult((outcome, profile));
            }
        }

        /// <inheritdoc/>
        public Task<StoredProfile?> SetAvatarAsync(PersonIdentity person, byte[]? png, DateTimeOffset now, CancellationToken cancellationToken)
        {
            lock (this.gate)
            {
                if (!this.profiles.TryGetValue(person, out var profile))
                {
                    return Task.FromResult<StoredProfile?>(null);
                }

                if (profile.AvatarId is { } before)
                {
                    this.avatars.Remove(before);
                }

                profile = profile with { AvatarId = png == null ? null : Guid.NewGuid() };
                if (profile.AvatarId is { } avatarId)
                {
                    this.avatars[avatarId] = png!;
                }

                this.profiles[person] = profile;
                return Task.FromResult<StoredProfile?>(profile);
            }
        }

        /// <inheritdoc/>
        public Task<byte[]?> ReadAvatarAsync(Guid avatarId, CancellationToken cancellationToken)
        {
            lock (this.gate)
            {
                return Task.FromResult(this.avatars.GetValueOrDefault(avatarId));
            }
        }

        /// <inheritdoc/>
        public Task<LeaderboardEntry?> FindEntryAsync(PersonIdentity person, CancellationToken cancellationToken)
        {
            lock (this.gate)
            {
                return Task.FromResult(this.profiles.TryGetValue(person, out var profile) ? this.entries.GetValueOrDefault(profile.ProfileId) : null);
            }
        }

        /// <inheritdoc/>
        public Task<(PublishOutcome Outcome, LeaderboardEntry? Entry)> PublishAsync(PersonIdentity person, LeaderboardEntry requested, string wording, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(requested);
            lock (this.gate)
            {
                if (!this.profiles.TryGetValue(person, out var profile))
                {
                    return Task.FromResult((PublishOutcome.NoProfile, (LeaderboardEntry?)null));
                }

                if (this.entries.Any(other => other.Key != profile.ProfileId && other.Value.TenantId == requested.TenantId && other.Value.PortfolioId == requested.PortfolioId))
                {
                    return Task.FromResult((PublishOutcome.PublishedByAnother, (LeaderboardEntry?)null));
                }

                // The consent log is for the record, not for the server to read, so there is nothing to keep of it here.
                var current = this.entries.GetValueOrDefault(profile.ProfileId);
                var (entry, _) = CommunityRules.Publish(current, requested, wording);
                if (entry.PublishedAt != current?.PublishedAt)
                {
                    this.RemoveScore(profile.ProfileId);
                }

                this.entries[profile.ProfileId] = entry;
                return Task.FromResult((PublishOutcome.Published, (LeaderboardEntry?)entry));
            }
        }

        /// <inheritdoc/>
        public Task RemoveEntryAsync(PersonIdentity person, DateTimeOffset now, CancellationToken cancellationToken)
        {
            lock (this.gate)
            {
                if (this.profiles.TryGetValue(person, out var profile))
                {
                    this.entries.Remove(profile.ProfileId);
                    this.RemoveScore(profile.ProfileId);
                }

                return Task.CompletedTask;
            }
        }

        /// <inheritdoc/>
        public Task<IReadOnlyList<PublishedEntry>> ListEntriesAsync(CancellationToken cancellationToken)
        {
            lock (this.gate)
            {
                return Task.FromResult<IReadOnlyList<PublishedEntry>>(
                    [.. this.entries.Select(entry => new PublishedEntry(entry.Key, entry.Value, [.. this.profiles.Where(profile => profile.Value.ProfileId == entry.Key).Select(profile => profile.Key)]))]);
            }
        }

        /// <inheritdoc/>
        public Task<BoardDay?> FindLatestBoardAsync(CancellationToken cancellationToken)
        {
            lock (this.gate)
            {
                return Task.FromResult(this.boards.Count > 0 ? this.boards.Values[^1].Board : null);
            }
        }

        /// <inheritdoc/>
        public Task PostBoardAsync(BoardDay board, IReadOnlyList<(PublishedEntry Entry, IReadOnlyList<EntryDay> Days)> entries, IReadOnlyList<PublishedEntry> ended, DateTimeOffset now, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(board);
            ArgumentNullException.ThrowIfNull(entries);
            ArgumentNullException.ThrowIfNull(ended);
            lock (this.gate)
            {
                if (this.boards.TryGetValue(board.Date, out var there) && there.Board.IsFinal)
                {
                    return Task.CompletedTask;
                }

                foreach (var gone in ended.Where(this.IsUnchanged))
                {
                    this.entries.Remove(gone.ProfileId);
                    this.RemoveScore(gone.ProfileId);
                }

                foreach (var (entry, newDays) in entries.Where(entry => this.IsUnchanged(entry.Entry)))
                {
                    if (!this.days.TryGetValue(entry.ProfileId, out var posted))
                    {
                        this.days[entry.ProfileId] = posted = [];
                    }

                    foreach (var day in newDays.Where(day => LeaderboardRules.Writes(day, posted.ContainsKey(day.Date), board)))
                    {
                        posted[day.Date] = day;
                    }
                }

                this.boards[board.Date] = (board, this.entries.Keys.ToDictionary(profileId => profileId, profileId => LeaderboardRules.Score([.. this.days.GetValueOrDefault(profileId)?.Values ?? []])));
                return Task.CompletedTask;
            }
        }

        /// <inheritdoc/>
        public Task<(BoardDay? Board, IReadOnlyList<Standing> Standings)> ReadBoardAsync(CancellationToken cancellationToken)
        {
            lock (this.gate)
            {
                var (board, figures) = this.boards.Count > 0 ? this.boards.Values[^1] : (null, []);
                var before = this.boards.LastOrDefault(earlier => earlier.Key <= board?.Date.AddDays(-LeaderboardRules.DaysInAWeek)).Value.Figures;
                var standings =
                    from entry in this.entries
                    select new Standing(
                        this.profiles.Values.First(profile => profile.ProfileId == entry.Key),
                        entry.Value.PublicName,
                        figures.GetValueOrDefault(entry.Key) ?? LeaderboardRules.Score([]),
                        before?.GetValueOrDefault(entry.Key)?.SharpeRatio);
                return Task.FromResult<(BoardDay?, IReadOnlyList<Standing>)>((board, [.. standings]));
            }
        }

        private bool IsUnchanged(PublishedEntry listed) =>
            this.entries.TryGetValue(listed.ProfileId, out var entry) && entry with { PublicName = listed.Entry.PublicName } == listed.Entry;

        private void RemoveScore(Guid profileId)
        {
            this.days.Remove(profileId);
            foreach (var (_, figures) in this.boards.Values)
            {
                figures.Remove(profileId);
            }
        }
    }
}
