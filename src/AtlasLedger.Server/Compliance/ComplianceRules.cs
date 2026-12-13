// <copyright file="ComplianceRules.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Compliance
{
    using AtlasLedger.Model;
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
    }
}
