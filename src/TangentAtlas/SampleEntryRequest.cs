// <copyright file="SampleEntryRequest.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;
    using System.Diagnostics.CodeAnalysis;

    /// <summary>Puts a made-up person on the leaderboard (<c>PUT v1/tenants/{tenantId}/sample-entries/{subject}</c>); tools only.</summary>
    /// <param name="DisplayName">The name others see.</param>
    /// <param name="PortfolioId">Their portfolio.</param>
    /// <param name="Picture">Their picture, a PNG; null for none.</param>
    [SuppressMessage("Performance", "CA1819:Properties should not return arrays", Justification = "A picture's bytes, sent as they are.")]
    public sealed record SampleEntryRequest(string DisplayName, Guid PortfolioId, byte[]? Picture);
}
