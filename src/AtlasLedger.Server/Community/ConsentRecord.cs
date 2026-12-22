// <copyright file="ConsentRecord.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Community
{
    using System;
    using AtlasLedger.Model;

    /// <summary>One line of the consent log.</summary>
    /// <param name="Action">What the person did.</param>
    /// <param name="Entry">The entry, as it was made public or taken back.</param>
    /// <param name="OccurredAt">When.</param>
    /// <param name="Wording">The version of the wording they agreed to; null for a removal.</param>
    public sealed record ConsentRecord(ConsentAction Action, LeaderboardEntry Entry, DateTimeOffset OccurredAt, string? Wording);
}
