// <copyright file="MissingCustodianBreachRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Compliance;
    using NRules.Fluent.Dsl;

    /// <summary>An account has no custodian symbol.</summary>
    [Name("Breach.MissingCustodian")]
    public sealed class MissingCustodianBreachRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            AccountFact account = default!;
            this.When()
                .Match(() => account)
                .Not<SymbolFact>(symbol => symbol.NodeId == account.AccountId, symbol => symbol.Scheme == ComplianceRules.Custodian);
            this.Then()
                .Yield(_ => new Breach(ComplianceRules.MissingCustodianRule, account.AccountId, AlertSeverity.Warning, "An account has no account number.", "Without the custodian's account number, the account's holdings can't be matched to the broker's."));
        }
    }
}
