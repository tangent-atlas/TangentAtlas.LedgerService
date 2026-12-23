// <copyright file="PersonAddress.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.People
{
    /// <summary>A postal address.</summary>
    public sealed record PersonAddress
    {
        /// <summary>Gets or sets the street and number.</summary>
        public string? Street { get; set; }

        /// <summary>Gets or sets the apartment or floor.</summary>
        public string? Unit { get; set; }

        /// <summary>Gets or sets the city.</summary>
        public string? City { get; set; }

        /// <summary>Gets or sets the state, by its two letters in the United States.</summary>
        public string? State { get; set; }

        /// <summary>Gets or sets the postal code.</summary>
        public string? PostalCode { get; set; }

        /// <summary>Gets or sets the country, by its three letters (ISO 3166-1).</summary>
        public string? Country { get; set; }

        /// <summary>Only what it is, so what it says never reaches a log.</summary>
        /// <returns>The type's name.</returns>
        public override string ToString() => nameof(PersonAddress);
    }
}
