// <copyright file="InMemoryPersonDetailsStore.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.People
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Server.Community;

    /// <summary>People's details in memory, for a server with no database.</summary>
    public sealed class InMemoryPersonDetailsStore : IPersonDetailsStore
    {
        private readonly Lock gate = new();

        private readonly Dictionary<PersonIdentity, (int Version, byte[] Encrypted)> rows = [];

        /// <inheritdoc/>
        public Task<(int Version, byte[] Encrypted)?> FindAsync(PersonIdentity person, CancellationToken cancellationToken)
        {
            lock (this.gate)
            {
                return Task.FromResult<(int Version, byte[] Encrypted)?>(this.rows.TryGetValue(person, out var row) ? row : null);
            }
        }

        /// <inheritdoc/>
        public Task<bool> SaveAsync(PersonIdentity person, int version, byte[] encrypted, DateTimeOffset now, CancellationToken cancellationToken)
        {
            lock (this.gate)
            {
                var isCurrent = this.rows.GetValueOrDefault(person).Version == version;
                if (isCurrent)
                {
                    this.rows[person] = (version + 1, encrypted);
                }

                return Task.FromResult(isCurrent);
            }
        }
    }
}
