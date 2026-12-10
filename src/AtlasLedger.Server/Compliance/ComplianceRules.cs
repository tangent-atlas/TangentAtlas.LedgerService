// <copyright file="ComplianceRules.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Compliance
{
    using System;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using NRules;
    using NRules.Fluent;

    /// <summary>
    /// The compliance rules, written for NRules, and the decisions they record.  These two are the first; the product's rules join them here.
    /// </summary>
    /// <remarks>
    /// Each rule comes in a pair: one raises an alert when the facts break the rule and no alert is open, the other clears
    /// the alert when the facts satisfy the rule again.  A decision comes back as a fact in the next cycle, which removes the
    /// match that caused it, so the rules settle.
    /// </remarks>
    public static class ComplianceRules
    {
        /// <summary>
        /// The scheme of a custodian's account number.
        /// </summary>
        public const string Custodian = SymbolScheme.Custodian;

        /// <summary>
        /// The rule that every account has a custodian account number.
        /// </summary>
        public const string MissingCustodianRule = "MissingCustodian";

        /// <summary>
        /// The prefix of the rule that every held symbol's price is positive; the symbol follows it.
        /// </summary>
        public const string InvalidPriceRule = "InvalidPrice";

        /// <summary>
        /// Compiles the rules in this assembly.  Compile once; every tenant's session comes from the result (<see cref="FactComparers"/>).
        /// </summary>
        /// <returns>The compiled rules.</returns>
        public static ISessionFactory Compile()
        {
            var repository = new RuleRepository();
            repository.Load(spec => spec.From(typeof(ComplianceRules).Assembly));
            return FactComparers.Fill(repository.Compile());
        }

        /// <summary>
        /// Gets the name of the invalid price rule for a symbol.
        /// </summary>
        /// <param name="scheme">The symbol's scheme.</param>
        /// <param name="code">The symbol's code.</param>
        /// <returns>The rule name recorded on the symbol's alert.</returns>
        public static string InvalidPriceRuleFor(string scheme, string code) => $"{InvalidPriceRule} {scheme}:{code}";

        /// <summary>
        /// Records a decision to raise an alert.  Rule actions are expression trees, which can't name the transaction, so they
        /// call this ordinary method.
        /// </summary>
        /// <param name="actions">The tenant's rule actions.</param>
        /// <param name="nodeId">The node the alert is about.</param>
        /// <param name="rule">The rule that is broken.</param>
        /// <param name="severity">An error (a rule can't be carried out) or a warning (something to look at).</param>
        /// <param name="message">What is wrong, in one plain sentence (the dashboard shows only this).</param>
        /// <param name="detail">The particulars, if any (the compliance page shows them under the message).</param>
        internal static void RaiseAlert(LedgerRuleActions actions, Guid nodeId, string rule, AlertSeverity severity, string message, string? detail = null) =>
            actions.Add(transaction => transaction.InsertAlert(new Alert { AlertId = Guid.NewGuid(), NodeId = nodeId, Rule = rule, Severity = severity, Message = message, Detail = detail }));

        /// <summary>
        /// Records a decision to clear an alert.
        /// </summary>
        /// <param name="actions">The tenant's rule actions.</param>
        /// <param name="alert">The alert, as the rules saw it.  If it has changed since, the decision is refused and made again.</param>
        internal static void ClearAlert(LedgerRuleActions actions, AlertFact alert)
        {
            var (alertId, rowVersion) = (alert.AlertId, alert.RowVersion);
            actions.Add(transaction => transaction.DeleteAlert(alertId, rowVersion));
        }
    }
}
