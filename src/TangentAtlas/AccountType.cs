// <copyright file="AccountType.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// The kinds of account: the first level of the account hierarchy.  Each has an extension table with its more
    /// specific type (only Brokerage so far).
    /// </summary>
    public enum AccountType
    {
        /// <summary>An account at a broker that holds securities and cash: the only kind that is traded.</summary>
        Brokerage,

        /// <summary>An employer's retirement plan (401(k), 403(b), 457): shown, never acted on.</summary>
        RetirementPlan,

        /// <summary>A bank account: checking, savings, money market.</summary>
        Deposit,

        /// <summary>A credit card.</summary>
        CreditCard,

        /// <summary>A loan: mortgage, auto, student.</summary>
        Loan,
    }
}
