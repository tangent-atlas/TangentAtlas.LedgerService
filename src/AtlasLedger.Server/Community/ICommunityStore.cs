// <copyright file="ICommunityStore.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Community
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;

    /// <summary>
    /// Public profiles and leaderboard entries: what people choose to show one another.  Everything is found by the signed-in
    /// person, so one person can't reach another's; only a picture is found by its own key.
    /// </summary>
    public interface ICommunityStore
    {
        /// <summary>Finds a person's profile.</summary>
        /// <param name="person">The person.</param>
        /// <param name="cancellationToken">Cancels the read.</param>
        /// <returns>The profile; null if they have none.</returns>
        Task<StoredProfile?> FindProfileAsync(PersonIdentity person, CancellationToken cancellationToken);

        /// <summary>Sets a person's display name, making their profile if they have none.</summary>
        /// <param name="person">The person.</param>
        /// <param name="displayName">The name, cleaned and allowed (<see cref="DisplayNameRules"/>).</param>
        /// <param name="now">The time.</param>
        /// <param name="cancellationToken">Cancels the write.</param>
        /// <returns>What came of it, and the profile as it now is (null if there is none).</returns>
        Task<(DisplayNameOutcome Outcome, StoredProfile? Profile)> SetDisplayNameAsync(PersonIdentity person, string displayName, DateTimeOffset now, CancellationToken cancellationToken);

        /// <summary>Replaces a person's picture, deleting the one before.</summary>
        /// <param name="person">The person.</param>
        /// <param name="png">The picture, made by the server; null for none.</param>
        /// <param name="now">The time.</param>
        /// <param name="cancellationToken">Cancels the write.</param>
        /// <returns>The profile as it now is; null if they have none, and nothing was kept.</returns>
        Task<StoredProfile?> SetAvatarAsync(PersonIdentity person, byte[]? png, DateTimeOffset now, CancellationToken cancellationToken);

        /// <summary>Reads a picture.</summary>
        /// <param name="avatarId">Its key.</param>
        /// <param name="cancellationToken">Cancels the read.</param>
        /// <returns>The PNG; null if there is none.</returns>
        Task<byte[]?> ReadAvatarAsync(Guid avatarId, CancellationToken cancellationToken);

        /// <summary>Finds the portfolio a person has published.</summary>
        /// <param name="person">The person.</param>
        /// <param name="cancellationToken">Cancels the read.</param>
        /// <returns>The entry; null if they have none.</returns>
        Task<LeaderboardEntry?> FindEntryAsync(PersonIdentity person, CancellationToken cancellationToken);

        /// <summary>Publishes a portfolio in place of whatever the person had published.  The caller has checked that it is theirs to publish.</summary>
        /// <param name="person">The person.</param>
        /// <param name="requested">The entry, published now.</param>
        /// <param name="wording">The version of the wording they agreed to.</param>
        /// <param name="cancellationToken">Cancels the write.</param>
        /// <returns>What came of it, and the entry as it now is (null unless published).</returns>
        Task<(PublishOutcome Outcome, LeaderboardEntry? Entry)> PublishAsync(PersonIdentity person, LeaderboardEntry requested, string wording, CancellationToken cancellationToken);

        /// <summary>Takes a person's entry down; does nothing if there is none.</summary>
        /// <param name="person">The person.</param>
        /// <param name="now">The time.</param>
        /// <param name="cancellationToken">Cancels the write.</param>
        /// <returns>The work.</returns>
        Task RemoveEntryAsync(PersonIdentity person, DateTimeOffset now, CancellationToken cancellationToken);
    }
}
