// <copyright file="BrokerPreview.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    using System;
    using System.Collections.Generic;

    /// <summary>What a broker (or our side, for a broker that places directly) says an order would do.</summary>
    /// <param name="Request">The order.</param>
    /// <param name="Refusals">Why it would be refused; empty if it would be taken.</param>
    /// <param name="Warnings">What the broker warns of, which doesn't stop the order.</param>
    /// <param name="EstimatedAmount">The cash it would move, at the latest price: negative for a purchase.</param>
    /// <param name="EstimatedFees">The fees it would cost.</param>
    /// <param name="PreviewId">The broker's ID for the preview, which placing names; null where the broker places directly.</param>
    /// <param name="ExpiresAt">When the preview stops being good for placing.</param>
    public sealed record BrokerPreview(
        BrokerOrderRequest Request,
        IReadOnlyList<string> Refusals,
        IReadOnlyList<string> Warnings,
        decimal EstimatedAmount,
        decimal EstimatedFees,
        string? PreviewId,
        DateTimeOffset ExpiresAt)
    {
        /// <summary>Gets a value indicating whether the order would be taken.</summary>
        public bool IsAccepted => this.Refusals.Count == 0;
    }
}
