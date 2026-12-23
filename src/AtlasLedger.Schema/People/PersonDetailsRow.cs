// <copyright file="PersonDetailsRow.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.People
{
    using System;

    /// <summary>One person's details, encrypted whole.</summary>
    public class PersonDetailsRow
    {
        /// <summary>Gets or sets who issued the sign-in.</summary>
        public string Issuer { get; set; } = string.Empty;

        /// <summary>Gets or sets whose it is.</summary>
        public string Subject { get; set; } = string.Empty;

        /// <summary>Gets or sets how many times they have been changed.</summary>
        public int Version { get; set; }

        /// <summary>Gets or sets the details, encrypted by the server.</summary>
        public byte[] Encrypted { get; set; } = [];

        /// <summary>Gets or sets when they were last changed.</summary>
        public DateTimeOffset ChangedAt { get; set; }
    }
}
