// <copyright file="OrderLinkType.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// How linked orders depend on each other.
    /// </summary>
    public enum OrderLinkType
    {
        /// <summary>One cancels the others: when any fills, the rest are cancelled.</summary>
        OneCancelsOther,

        /// <summary>One triggers the others: they are sent only once the first has filled.</summary>
        OneTriggersOther,
    }
}
