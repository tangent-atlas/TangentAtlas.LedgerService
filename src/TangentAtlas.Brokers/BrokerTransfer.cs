// <copyright file="BrokerTransfer.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    /// <summary>One movement of cash or shares into or out of a Play Money account.</summary>
    /// <param name="RequestKey">The caller's key for it, so repeating it moves it once.</param>
    /// <param name="SecurityId">The security, by the broker's ID; null for cash.</param>
    /// <param name="Quantity">Whole shares, or cash in the account's settlement currency: above zero in, below zero out.</param>
    public sealed record BrokerTransfer(string RequestKey, string? SecurityId, decimal Quantity);
}
