// <copyright file="PersonDetails.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.People
{
    using System;

    /// <summary>
    /// A person's own details: what the customer identification rules (31 CFR 1023.220), FINRA's account rules (4512, 2090) and
    /// the brokers' own applications ask for.  Private to the person: nobody else can read them here.  Everything is optional,
    /// so they can be filled in a little at a time; a broker's application says what it still needs.
    /// </summary>
    /// <remarks>
    /// This is the customer's record with Tangent Atlas, one for each person who signs in.  The records a firm keeps of its
    /// own clients are in its tenant (Dossier), and are not these.
    /// </remarks>
    public sealed record PersonDetails
    {
        /// <summary>Gets or sets which change of them this is: 0 before the first.  A change names the one it was made from.</summary>
        public int Version { get; set; }

        // What the site calls them.

        /// <summary>Gets or sets what the site calls them; others never see it.</summary>
        public string? DisplayName { get; set; }

        // Who they are.

        /// <summary>Gets or sets their legal first name.</summary>
        public string? FirstName { get; set; }

        /// <summary>Gets or sets their legal middle name.</summary>
        public string? MiddleName { get; set; }

        /// <summary>Gets or sets their legal last name.</summary>
        public string? LastName { get; set; }

        /// <summary>Gets or sets what follows it (Jr., III).</summary>
        public string? Suffix { get; set; }

        /// <summary>Gets or sets other names they have used, a name before marriage for example.</summary>
        public string? OtherNames { get; set; }

        /// <summary>Gets or sets their date of birth.</summary>
        public DateOnly? DateOfBirth { get; set; }

        /// <summary>Gets or sets the country they were born in.</summary>
        public string? CountryOfBirth { get; set; }

        /// <summary>Gets or sets the country they are a citizen of.</summary>
        public string? CountryOfCitizenship { get; set; }

        /// <summary>Gets or sets what they are to the United States: see <see cref="PersonChoices.UnitedStatesStatuses"/>.</summary>
        public string? UnitedStatesStatus { get; set; }

        /// <summary>Gets or sets their visa.</summary>
        public string? VisaType { get; set; }

        /// <summary>Gets or sets when it runs out.</summary>
        public DateOnly? VisaExpiresOn { get; set; }

        /// <summary>Gets or sets whether they are married.</summary>
        public string? MaritalStatus { get; set; }

        /// <summary>Gets or sets how many people depend on them.</summary>
        public int? Dependents { get; set; }

        /// <summary>Gets or sets the country they pay tax in.</summary>
        public string? CountryOfTaxResidence { get; set; }

        /// <summary>Gets or sets which kind of taxpayer number theirs is.</summary>
        public string? TaxIdType { get; set; }

        /// <summary>Gets or sets the number.  Only ever sent to the ledger: null in what it answers, and in a change that leaves it alone.</summary>
        public string? TaxId { get; set; }

        /// <summary>Gets or sets its last four characters, in what the ledger answers.</summary>
        public string? TaxIdEnding { get; set; }

        /// <summary>Gets or sets the kind of government identification.</summary>
        public string? DocumentType { get; set; }

        /// <summary>Gets or sets its number, sent one way as <see cref="TaxId"/> is.</summary>
        public string? DocumentNumber { get; set; }

        /// <summary>Gets or sets its last four characters, in what the ledger answers.</summary>
        public string? DocumentNumberEnding { get; set; }

        /// <summary>Gets or sets the country that issued it.</summary>
        public string? DocumentCountry { get; set; }

        /// <summary>Gets or sets the state that issued it.</summary>
        public string? DocumentState { get; set; }

        /// <summary>Gets or sets when it was issued.</summary>
        public DateOnly? DocumentIssuedOn { get; set; }

        /// <summary>Gets or sets when it runs out.</summary>
        public DateOnly? DocumentExpiresOn { get; set; }

        // Where to reach them.

        /// <summary>Gets or sets where they live: a street address, as the identification rules ask.</summary>
        public PersonAddress? HomeAddress { get; set; }

        /// <summary>Gets or sets where their post goes, if elsewhere.</summary>
        public PersonAddress? MailingAddress { get; set; }

        /// <summary>Gets or sets their telephone number.</summary>
        public string? Phone { get; set; }

        // What they do.

        /// <summary>Gets or sets whether they work.</summary>
        public string? EmploymentStatus { get; set; }

        /// <summary>Gets or sets who for.</summary>
        public string? Employer { get; set; }

        /// <summary>Gets or sets what as.</summary>
        public string? Occupation { get; set; }

        /// <summary>Gets or sets in what line of business.</summary>
        public string? Industry { get; set; }

        /// <summary>Gets or sets their employer's address.</summary>
        public PersonAddress? EmployerAddress { get; set; }

        // What they have, and know about investing.

        /// <summary>Gets or sets their income a year.</summary>
        public string? AnnualIncome { get; set; }

        /// <summary>Gets or sets what they could spend soon.</summary>
        public string? LiquidNetWorth { get; set; }

        /// <summary>Gets or sets everything they own less what they owe.</summary>
        public string? TotalNetWorth { get; set; }

        /// <summary>Gets or sets where the money they invest comes from.</summary>
        public string? SourceOfFunds { get; set; }

        /// <summary>Gets or sets how long they have invested in stocks.</summary>
        public string? StockExperience { get; set; }

        /// <summary>Gets or sets how long they have traded options.</summary>
        public string? OptionExperience { get; set; }

        /// <summary>Gets or sets what they invest for.</summary>
        public string? InvestmentObjective { get; set; }

        /// <summary>Gets or sets how long they invest for.</summary>
        public string? TimeHorizon { get; set; }

        /// <summary>Gets or sets how much risk they accept.</summary>
        public string? RiskTolerance { get; set; }

        /// <summary>Gets or sets how much it matters that they can take money out.</summary>
        public string? LiquidityNeed { get; set; }

        // What a broker must ask.

        /// <summary>Gets or sets whether they, or someone they live with, work for a broker, an exchange or FINRA.</summary>
        public bool? IsBrokerAffiliated { get; set; }

        /// <summary>Gets or sets which.</summary>
        public string? AffiliatedFirm { get; set; }

        /// <summary>Gets or sets whether they are a director, an officer or a 10% owner of a public company.</summary>
        public bool? IsControlPerson { get; set; }

        /// <summary>Gets or sets which.</summary>
        public string? ControlledCompany { get; set; }

        /// <summary>Gets or sets whether they hold, or have held, a senior public office.</summary>
        public bool? IsPoliticallyExposed { get; set; }

        /// <summary>Gets or sets whether someone in their close family does or has.</summary>
        public bool? IsFamilyPoliticallyExposed { get; set; }

        /// <summary>Gets or sets who, and what office.</summary>
        public string? PoliticalOffice { get; set; }

        /// <summary>Gets or sets whether the money is their own, and not kept for someone else.</summary>
        public bool? IsForThemselves { get; set; }

        // Whom to call if they can't be reached.

        /// <summary>Gets or sets their trusted contact's first name.</summary>
        public string? TrustedContactFirstName { get; set; }

        /// <summary>Gets or sets the last name.</summary>
        public string? TrustedContactLastName { get; set; }

        /// <summary>Gets or sets who they are to the person.</summary>
        public string? TrustedContactRelationship { get; set; }

        /// <summary>Gets or sets their telephone number.</summary>
        public string? TrustedContactPhone { get; set; }

        /// <summary>Gets or sets their email address.</summary>
        public string? TrustedContactEmail { get; set; }

        /// <summary>Gets or sets their address.</summary>
        public PersonAddress? TrustedContactAddress { get; set; }

        /// <summary>Only what it is, so what it says never reaches a log.</summary>
        /// <returns>The type's name.</returns>
        public override string ToString() => nameof(PersonDetails);
    }
}
