// <copyright file="SampleIdentity.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// Who the made-up people are to the ledger.  Their issuer is a name that can never exist (the .invalid domain is set
    /// aside for that), so no sign-in service can vouch for one: nobody signs in as them, and nobody real is mistaken for one.
    /// </summary>
    public static class SampleIdentity
    {
        /// <summary>The issuer of every made-up person's identity.</summary>
        public const string Issuer = "https://sample.tangentatlas.invalid";
    }
}
