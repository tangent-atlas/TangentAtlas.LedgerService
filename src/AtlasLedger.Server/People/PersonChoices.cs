// <copyright file="PersonChoices.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.People
{
    using System.Collections.Generic;

    /// <summary>The answers a person chooses among in their details, as they are kept.</summary>
    public static class PersonChoices
    {
        /// <summary>What a person can be to the United States.</summary>
        public static readonly IReadOnlyList<string> UnitedStatesStatuses = ["Citizen", "PermanentResident", "Visa", "None"];

        /// <summary>Married or not.</summary>
        public static readonly IReadOnlyList<string> MaritalStatuses = ["Single", "Married", "Divorced", "Widowed"];

        /// <summary>The kinds of taxpayer number.</summary>
        public static readonly IReadOnlyList<string> TaxIdTypes = ["Ssn", "Itin", "Foreign"];

        /// <summary>The kinds of government identification.</summary>
        public static readonly IReadOnlyList<string> DocumentTypes = ["DriversLicense", "StateId", "Passport", "ResidentCard"];

        /// <summary>Whether a person works.</summary>
        public static readonly IReadOnlyList<string> EmploymentStatuses = ["Employed", "SelfEmployed", "Unemployed", "Student", "Retired"];

        /// <summary>Ranges of dollars: income and net worth are asked for in ranges, never as amounts.</summary>
        public static readonly IReadOnlyList<string> Amounts = ["Under25K", "25To50K", "50To100K", "100To200K", "200To500K", "500KTo1M", "1MTo5M", "Over5M"];

        /// <summary>Where invested money comes from.</summary>
        public static readonly IReadOnlyList<string> SourcesOfFunds = ["Employment", "Business", "Investments", "Savings", "Inheritance", "Family"];

        /// <summary>How long a person has invested.</summary>
        public static readonly IReadOnlyList<string> Experience = ["None", "UpTo5Years", "Over5Years"];

        /// <summary>What a person invests for.</summary>
        public static readonly IReadOnlyList<string> Objectives = ["PreserveWealth", "Income", "Balanced", "Growth", "Speculation"];

        /// <summary>How long a person invests for.</summary>
        public static readonly IReadOnlyList<string> Horizons = ["Under1Year", "1To2Years", "3To5Years", "6To10Years", "Over10Years"];

        /// <summary>How much risk a person accepts.</summary>
        public static readonly IReadOnlyList<string> RiskTolerances = ["Conservative", "Moderate", "Significant"];

        /// <summary>How much it matters that money can be taken out.</summary>
        public static readonly IReadOnlyList<string> LiquidityNeeds = ["VeryImportant", "Important", "SomewhatImportant", "NotImportant"];
    }
}
