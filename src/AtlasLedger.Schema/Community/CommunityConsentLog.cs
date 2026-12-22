// <copyright file="CommunityConsentLog.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Community
{
    using System;

    /// <summary>
    /// What a person agreed to make public, and when they took it back.  Only ever added to: it outlives the entry.
    /// </summary>
    public sealed class CommunityConsentLog
    {
        /// <summary>Gets or sets the key.</summary>
        public Guid ConsentLogId { get; set; }

        /// <summary>Gets or sets whose it was.</summary>
        public Guid ProfileId { get; set; }

        /// <summary>Gets or sets when.</summary>
        public DateTimeOffset OccurredAt { get; set; }

        /// <summary>Gets or sets what they did: Published, Removed or Ended.</summary>
        public string Action { get; set; } = string.Empty;

        /// <summary>Gets or sets the household.</summary>
        public Guid TenantId { get; set; }

        /// <summary>Gets or sets the portfolio.</summary>
        public Guid PortfolioId { get; set; }

        /// <summary>Gets or sets its display name then.</summary>
        public string PublicName { get; set; } = string.Empty;

        /// <summary>Gets or sets which version of the switch's wording they agreed to; null for a removal.</summary>
        public string? Wording { get; set; }
    }
}
