// <copyright file="PostedLine.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using System;
    using AtlasLedger.Model;

    /// <summary>
    /// One movement of one asset in one account, as an event posts it: what the holdings fold.  Derived from account-activity
    /// events (their items), and from fills of our own orders (booked by the published allocation rule); never stored.
    /// </summary>
    /// <param name="EventId">The event it comes from.</param>
    /// <param name="ItemNumber">Its place among that event's movements.</param>
    /// <param name="AccountId">The account.</param>
    /// <param name="AssetId">The asset.</param>
    /// <param name="Effect">Change the holding, or set it (an override).</param>
    /// <param name="Quantity">How much, signed.</param>
    /// <param name="Amount">Its value in the account's currency, signed; null if not known.</param>
    /// <param name="Kind">The kind of event (a trade's price can stand in for a missing market price).</param>
    /// <param name="EffectiveTime">When it happened.</param>
    /// <param name="SourceSequence">Its order at its source, among events at the same time.</param>
    /// <param name="Sequence">The event's place in the log.</param>
    /// <param name="IsExternal">Whether it moves value into or out of the account from outside it (a deposit, a withdrawal, a
    /// journal, a transfer of securities): a flow, not a gain or loss, when the account's return is measured.</param>
    public sealed record PostedLine(
        Guid EventId,
        int ItemNumber,
        Guid AccountId,
        Guid AssetId,
        LineEffect Effect,
        decimal Quantity,
        decimal? Amount,
        EventType Kind,
        DateTimeOffset EffectiveTime,
        long? SourceSequence,
        long Sequence,
        bool IsExternal = false);
}
