// <copyright file="CommunityEntryDay.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Community
{
    using System;

    /// <summary>
    /// One day of a published portfolio's returns: what its score is measured from.  Returns only, so a value can't be read
    /// back out of them.
    /// </summary>
    public sealed class CommunityEntryDay
    {
        /// <summary>Gets or sets the person's profile.</summary>
        public Guid ProfileId { get; set; }

        /// <summary>Gets or sets the day.</summary>
        public DateOnly Date { get; set; }

        /// <summary>Gets or sets the day's return, as a fraction.</summary>
        public decimal Return { get; set; }

        /// <summary>Gets or sets the day's risk-free return.</summary>
        public decimal RiskFreeReturn { get; set; }
    }
}
