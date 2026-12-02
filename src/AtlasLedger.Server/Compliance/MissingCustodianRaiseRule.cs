// <copyright file="MissingCustodianRaiseRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Compliance
{
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// Raises an alert for an account with no custodian account number.
    /// </summary>
    [Name("MissingCustodian.Raise")]
    public sealed class MissingCustodianRaiseRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            AccountFact account = default!;
            LedgerRuleActions actions = default!;
            this.Dependency().Resolve(() => actions);

            this.When()
                .Match(() => account)
                .Not<SymbolFact>(symbol => symbol.NodeId == account.AccountId, symbol => symbol.Scheme == ComplianceRules.Custodian)
                .Not<AlertFact>(alert => alert.NodeId == account.AccountId, alert => alert.Rule == ComplianceRules.MissingCustodianRule);
            this.Then()
                .Do(_ => ComplianceRules.RaiseAlert(actions, account.AccountId, ComplianceRules.MissingCustodianRule, AlertSeverity.Warning, "An account has no account number.", "Without the custodian's account number, the account's holdings can't be matched to the broker's."));
        }
    }
}
