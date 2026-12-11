// <copyright file="BrokerMove.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Customers
{
    /// <summary>A transfer into or out of an account at its broker, carrying out what a person entered.</summary>
    /// <param name="RequestKey">The broker's key for it: the person's request and what moves, so a retry moves it once.</param>
    /// <param name="SecurityId">The security, by the broker's ID; null for cash.</param>
    /// <param name="Quantity">Shares, or cash, in (above zero) or out.</param>
    public sealed record BrokerMove(string RequestKey, string? SecurityId, decimal Quantity);
}
