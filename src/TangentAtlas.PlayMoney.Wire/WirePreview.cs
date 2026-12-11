// <copyright file="WirePreview.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Wire
{
    using System;
    using System.Collections.Generic;

    /// <summary>A preview, from POST /v1/accounts/{number}/previews; sent back to POST .../orders to place it.</summary>
    /// <param name="Request">The order.</param>
    /// <param name="Refusals">Why it would be refused.</param>
    /// <param name="Warnings">Warnings.</param>
    /// <param name="EstimatedAmount">The cash it would move.</param>
    /// <param name="EstimatedFees">Its fees.</param>
    /// <param name="PreviewId">The preview's ID, if previews are kept.</param>
    /// <param name="ExpiresAt">When it expires.</param>
    public sealed record WirePreview(WireOrderRequest Request, IReadOnlyList<string> Refusals, IReadOnlyList<string> Warnings, decimal EstimatedAmount, decimal EstimatedFees, string? PreviewId, DateTimeOffset ExpiresAt);
}
