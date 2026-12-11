// <copyright file="BrokerFailure.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    using System;

    /// <summary>Why a request, or one order in it, failed.</summary>
    /// <param name="Kind">Which of the four kinds.</param>
    /// <param name="Reason">The broker's words, or ours.</param>
    /// <param name="RetryAfter">For <see cref="BrokerFailureKind.TryLater"/>, how long to wait, if the broker said.</param>
    public sealed record BrokerFailure(BrokerFailureKind Kind, string Reason, TimeSpan? RetryAfter = null);
}
