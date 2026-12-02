// <copyright file="UnreadableEvent.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Events
{
    using AtlasLedger.Model;

    /// <summary>
    /// An event the log holds but can't read: an unknown kind or version, or a payload that doesn't read as its kind.
    /// </summary>
    /// <param name="Problem">Why.</param>
    public sealed record UnreadableEvent(string Problem) : LedgerEvent;
}
