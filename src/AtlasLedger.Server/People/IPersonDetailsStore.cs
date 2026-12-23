// <copyright file="IPersonDetailsStore.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.People
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Server.Community;

    /// <summary>Where people's details are kept, already encrypted: the store can't read them.</summary>
    public interface IPersonDetailsStore
    {
        /// <summary>Finds a person's details.</summary>
        /// <param name="person">The person.</param>
        /// <param name="cancellationToken">Cancels the work.</param>
        /// <returns>Which change they are and the details, encrypted; null if there are none.</returns>
        Task<(int Version, byte[] Encrypted)?> FindAsync(PersonIdentity person, CancellationToken cancellationToken);

        /// <summary>Keeps a person's details in place of those a change was made from.</summary>
        /// <param name="person">The person.</param>
        /// <param name="version">The change it was made from: 0 for the first.</param>
        /// <param name="encrypted">The details, encrypted.</param>
        /// <param name="now">The time.</param>
        /// <param name="cancellationToken">Cancels the work.</param>
        /// <returns>False if they have changed since, and nothing was kept.</returns>
        Task<bool> SaveAsync(PersonIdentity person, int version, byte[] encrypted, DateTimeOffset now, CancellationToken cancellationToken);
    }
}
