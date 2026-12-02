// <copyright file="ExecutionReportType.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// What a broker reports about a broker order.
    /// </summary>
    public enum ExecutionReportType
    {
        /// <summary>The broker accepted the order: it is working.</summary>
        Accepted,

        /// <summary>Some or all of the order was executed: a quantity at a price, with fees.</summary>
        Fill,

        /// <summary>The order was cancelled; what was filled stays filled.</summary>
        Cancelled,

        /// <summary>The broker refused the order.</summary>
        Rejected,

        /// <summary>The order's time ran out; what was filled stays filled.</summary>
        Expired,
    }
}
