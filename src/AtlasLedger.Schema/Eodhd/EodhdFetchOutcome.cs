// <copyright file="EodhdFetchOutcome.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Eodhd
{
    /// <summary>How a request to the vendor ended.  Stored as its number.</summary>
    public enum EodhdFetchOutcome
    {
        /// <summary>It answered; what it gave is kept.</summary>
        Answered = 1,

        /// <summary>The vendor has nothing for it (404).</summary>
        NotFound = 2,

        /// <summary>It failed (the message says why); asked again on the next pass.</summary>
        Failed = 3,
    }
}
