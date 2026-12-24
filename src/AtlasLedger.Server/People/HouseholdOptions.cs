// <copyright file="HouseholdOptions.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.People
{
    /// <summary>Whether a person who signs in without a household is given one (<c>Households</c>).</summary>
    public sealed class HouseholdOptions
    {
        /// <summary>The configuration section.</summary>
        public const string SectionName = "Households";

        /// <summary>
        /// Gets or sets a value indicating whether they are.  Off unless set: anyone who can sign up gets a tenant, with rules
        /// of its own running in this server's memory.
        /// </summary>
        public bool Enabled { get; set; }
    }
}
