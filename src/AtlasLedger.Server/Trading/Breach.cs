// <copyright file="Breach.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using AtlasLedger.Model;

    /// <summary>
    /// A compliance breach: true while its condition holds, retracted when it stops. The ledger keeps one alert per breach and opens and closes it as breaches come and go.
    /// </summary>
    /// <param name="Rule">The kind of breach.</param>
    /// <param name="NodeId">What it is about (a portfolio, an account, a security).</param>
    /// <param name="Severity">An error stops what it is about; a warning doesn't.</param>
    /// <param name="Message">What is wrong, in a line.</param>
    /// <param name="Detail">The particulars.</param>
    public sealed record Breach(string Rule, Guid NodeId, AlertSeverity Severity, string Message, string? Detail);
}
