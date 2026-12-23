// <copyright file="PublishOutcome.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Community
{
    /// <summary>What came of publishing a portfolio.</summary>
    public enum PublishOutcome
    {
        /// <summary>It is published.</summary>
        Published,

        /// <summary>The person has no display name for the leaderboard to show.</summary>
        NoDisplayName,

        /// <summary>Someone else in the household has published it.</summary>
        PublishedByAnother,
    }
}
