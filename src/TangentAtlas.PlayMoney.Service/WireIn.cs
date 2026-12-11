// <copyright file="WireIn.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Service
{
    using System;
    using TangentAtlas.Brokers;
    using TangentAtlas.PlayMoney.Wire;

    /// <summary>Reads requests from wire records; a value it doesn't know is refused, not guessed.</summary>
    public static class WireIn
    {
        /// <summary>Reads an order request.</summary>
        /// <param name="request">The wire record.</param>
        /// <returns>The request.</returns>
        public static BrokerOrderRequest Of(WireOrderRequest request)
        {
            ArgumentNullException.ThrowIfNull(request);
            return new BrokerOrderRequest(
                request.ClientOrderId,
                request.SecurityId,
                Read<BrokerSide>(request.Side, "side"),
                request.Quantity,
                Read<BrokerOrderType>(request.Type, "order type"),
                Read<BrokerDuration>(request.Duration, "duration"),
                request.LimitPrice,
                request.StopPrice);
        }

        /// <summary>Reads a preview sent back to be placed.</summary>
        /// <param name="preview">The wire record.</param>
        /// <returns>The preview.</returns>
        public static BrokerPreview Of(WirePreview preview)
        {
            ArgumentNullException.ThrowIfNull(preview);
            return new BrokerPreview(Of(preview.Request), preview.Refusals ?? [], preview.Warnings ?? [], preview.EstimatedAmount, preview.EstimatedFees, preview.PreviewId, preview.ExpiresAt);
        }

        private static T Read<T>(string text, string what)
            where T : struct, Enum => WireNames.TryRead<T>(text, out var value)
                ? value
                : throw new BrokerException(new BrokerFailure(BrokerFailureKind.Refused, $"\"{text}\" is not a {what} this Brokerage knows."));
    }
}
