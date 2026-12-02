// <copyright file="MissingCustodianClearRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Compliance
{
    using AtlasLedger.Model.Primary;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// Clears the alert once the account has a custodian account number.
    /// </summary>
    [Name("MissingCustodian.Clear")]
    public sealed class MissingCustodianClearRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            AccountFact account = default!;
            AlertFact alert = default!;
            LedgerRuleActions actions = default!;
            this.Dependency().Resolve(() => actions);

            this.When()
                .Match(() => account)
                .Exists<SymbolFact>(symbol => symbol.NodeId == account.AccountId, symbol => symbol.Scheme == ComplianceRules.Custodian)
                .Match(() => alert, candidate => candidate.NodeId == account.AccountId, candidate => candidate.Rule == ComplianceRules.MissingCustodianRule);
            this.Then()
                .Do(_ => ComplianceRules.ClearAlert(actions, alert));
        }
    }
}
