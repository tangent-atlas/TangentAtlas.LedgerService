// <copyright file="LedgerRulesTenant.Wake.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model.Primary
{
    /// <summary>The generated rules tenant, woken from outside the ledger.</summary>
    public sealed partial class LedgerRulesTenant
    {
        /// <summary>
        /// Wakes the tenant's rules for a cycle with nothing new in the ledger: the clock reached the trading window, or the
        /// server published a ranking.  The cycle reads them like any other change.
        /// </summary>
        public void Wake() => this.SignalLatestValues();
    }
}
