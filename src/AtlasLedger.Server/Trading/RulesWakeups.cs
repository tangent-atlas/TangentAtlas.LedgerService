// <copyright file="RulesWakeups.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using System.Collections.Concurrent;
    using AtlasLedger.Model.Primary;

    /// <summary>The running tenants' rules, so the clock and the ranking can wake them.</summary>
    public sealed class RulesWakeups
    {
        private readonly ConcurrentDictionary<Guid, LedgerRulesTenant> tenants = new ConcurrentDictionary<Guid, LedgerRulesTenant>();

        /// <summary>Adds a running tenant.</summary>
        /// <param name="tenant">The tenant.</param>
        public void Add(LedgerRulesTenant tenant)
        {
            ArgumentNullException.ThrowIfNull(tenant);
            this.tenants[tenant.TenantId] = tenant;
        }

        /// <summary>Forgets a tenant whose rules stopped.</summary>
        /// <param name="tenantId">The tenant.</param>
        public void Remove(Guid tenantId) => this.tenants.TryRemove(tenantId, out _);

        /// <summary>Wakes every running tenant for a cycle.</summary>
        public void WakeAll()
        {
            foreach (var tenant in this.tenants.Values)
            {
                tenant.Wake();
            }
        }
    }
}
