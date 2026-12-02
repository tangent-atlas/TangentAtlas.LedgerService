// <copyright file="BrokerReport.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Brokers
{
    using System;
    using AtlasLedger.Model;

    /// <summary>
    /// Something a broker reported about an order, before it is recorded as an execution report.
    /// </summary>
    /// <param name="SourceId">The broker's own ID for the report: the same report always has the same ID, so recording it twice records it once.</param>
    /// <param name="ReportType">Accepted, fill, cancelled, rejected or expired.</param>
    /// <param name="Quantity">A fill's quantity.</param>
    /// <param name="Price">A fill's price.</param>
    /// <param name="Fees">A fill's fees, as one amount, whatever they are made of.</param>
    /// <param name="ReportTime">When it happened, by the broker's clock.</param>
    /// <param name="Text">The broker's words, if any (a rejection's reason).</param>
    /// <param name="LegId">The leg a fill is of.</param>
    public sealed record BrokerReport(string SourceId, ExecutionReportType ReportType, decimal? Quantity, decimal? Price, decimal? Fees, DateTimeOffset ReportTime, string? Text, int LegId = 1);
}
