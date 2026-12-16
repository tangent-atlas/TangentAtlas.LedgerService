// <copyright file="ArchiveFetchOutcome.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market.Archive
{
    /// <summary>How a request to the vendor ended (the schema's EodhdFetchOutcome).</summary>
    public enum ArchiveFetchOutcome
    {
        /// <summary>It answered; what it gave is kept.</summary>
        Answered = 1,

        /// <summary>The vendor has nothing for it.</summary>
        NotFound = 2,

        /// <summary>It failed; asked again on the next pass.</summary>
        Failed = 3,
    }
}
