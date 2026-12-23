// <copyright file="BrokerDifferences.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Brokers
{
    using System;
    using System.Collections.Concurrent;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Server.Trading;

    /// <summary>
    /// What a broker says that the log doesn't: an account whose positions or cash differ from the broker's, or a transaction
    /// naming a security the household doesn't know.  Each is shown as an alert on the account, beside the rules' own breaches,
    /// and never corrected silently.  Kept in memory: the next comparison finds it again after a restart.
    /// </summary>
    /// <param name="wakeups">Wakes the rules, which show the alerts.</param>
    public sealed class BrokerDifferences(RulesWakeups wakeups)
    {
        private readonly ConcurrentDictionary<(Guid TenantId, Guid AccountId, string Kind), Breach> found = new();

        /// <summary>The differences found in a household's accounts.</summary>
        /// <param name="tenantId">The household.</param>
        /// <returns>Each as a breach.</returns>
        public IReadOnlyList<Breach> For(Guid tenantId) => [.. this.found.Where(pair => pair.Key.TenantId == tenantId).Select(pair => pair.Value)];

        /// <summary>Whether an account has one kind of difference now.</summary>
        /// <param name="tenantId">The household.</param>
        /// <param name="accountId">The account.</param>
        /// <param name="kind">The kind (a <see cref="BreachRules"/> name).</param>
        /// <returns>True while the difference stands.</returns>
        public bool Has(Guid tenantId, Guid accountId, string kind) => this.found.ContainsKey((tenantId, accountId, kind));

        /// <summary>Sets, or clears, one kind of difference on an account.</summary>
        /// <param name="tenantId">The household.</param>
        /// <param name="accountId">The account.</param>
        /// <param name="kind">The kind (a <see cref="BreachRules"/> name).</param>
        /// <param name="breach">The difference; null when there is none.</param>
        public void Set(Guid tenantId, Guid accountId, string kind, Breach? breach)
        {
            var key = (tenantId, accountId, kind);
            var changed = breach is null
                ? this.found.TryRemove(key, out _)
                : !this.found.TryGetValue(key, out var before) || before != breach;
            if (breach is not null)
            {
                this.found[key] = breach;
            }

            if (changed)
            {
                wakeups.WakeAll();
            }
        }
    }
}
