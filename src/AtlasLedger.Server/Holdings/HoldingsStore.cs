// <copyright file="HoldingsStore.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using System;
    using System.Collections.Concurrent;

    /// <summary>
    /// The latest snapshot of each tenant.  In memory only: derived state is never persisted, and it is rebuilt from the
    /// events when the rules start again.
    /// </summary>
    public sealed class HoldingsStore
    {
        private readonly ConcurrentDictionary<Guid, HoldingsSnapshot> snapshots = new ConcurrentDictionary<Guid, HoldingsSnapshot>();

        /// <summary>
        /// Replaces a tenant's snapshot.
        /// </summary>
        /// <param name="snapshot">The new snapshot.</param>
        public void Publish(HoldingsSnapshot snapshot)
        {
            ArgumentNullException.ThrowIfNull(snapshot);
            this.snapshots[snapshot.TenantId] = snapshot;
        }

        /// <summary>
        /// Finds a tenant's latest snapshot.
        /// </summary>
        /// <param name="tenantId">The tenant.</param>
        /// <returns>The snapshot, or null if the rules haven't run for the tenant since the server started.</returns>
        public HoldingsSnapshot? Find(Guid tenantId) => this.snapshots.TryGetValue(tenantId, out var snapshot) ? snapshot : null;

        /// <summary>
        /// Forgets every snapshot, when the rules engine stops: no engine, no holdings, rather than holdings that have
        /// stopped moving.
        /// </summary>
        public void Clear() => this.snapshots.Clear();
    }
}
