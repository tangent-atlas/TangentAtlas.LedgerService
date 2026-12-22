// <copyright file="PersonDetailsOptions.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.People
{
    /// <summary>Whether people can keep their details here (<c>PersonDetails</c>).</summary>
    public sealed class PersonDetailsOptions
    {
        /// <summary>The configuration section.</summary>
        public const string SectionName = "PersonDetails";

        /// <summary>
        /// Gets or sets a value indicating whether they can.  Off unless set, and set only for a developer's own ledger: before
        /// it holds anyone's real identity, the keys that encrypt it must be kept in Key Vault (App Service keeps them
        /// unencrypted), and people must sign in with a second factor.
        /// </summary>
        public bool Enabled { get; set; }
    }
}
