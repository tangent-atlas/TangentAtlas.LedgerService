// <copyright file="BrokerAnswer.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Brokers
{
    using System;
    using AtlasLedger.Model;

    /// <summary>Something a broker said about one of our broker orders, to be recorded once, by its ID.</summary>
    /// <param name="SourceId">The ID it is recorded under, made from the broker's own IDs.</param>
    /// <param name="ReportType">What it says.</param>
    /// <param name="Quantity">A fill's shares.</param>
    /// <param name="Price">A fill's price.</param>
    /// <param name="ReportTime">When.</param>
    /// <param name="Text">The broker's words, if any.</param>
    public sealed record BrokerAnswer(string SourceId, ExecutionReportType ReportType, decimal? Quantity, decimal? Price, DateTimeOffset ReportTime, string? Text);
}
