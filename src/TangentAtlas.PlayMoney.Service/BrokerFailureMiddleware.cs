// <copyright file="BrokerFailureMiddleware.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Service
{
    using System;
    using System.Globalization;
    using System.Threading.Tasks;
    using Microsoft.AspNetCore.Http;
    using TangentAtlas.Brokers;
    using TangentAtlas.PlayMoney.Wire;

    /// <summary>
    /// Answers a <see cref="BrokerException"/> as a real broker would: refused 400, sign-in 401, try later 429 with Retry-After
    /// (or 503 without), and a lost answer by dropping the connection after the work is done.
    /// </summary>
    /// <param name="next">The rest of the pipeline.</param>
    public sealed class BrokerFailureMiddleware(RequestDelegate next)
    {
        /// <summary>Runs the rest of the pipeline, answering a broker failure.</summary>
        /// <param name="context">The request.</param>
        /// <returns>A task that completes when it is answered.</returns>
        public async Task InvokeAsync(HttpContext context)
        {
            ArgumentNullException.ThrowIfNull(context);
            try
            {
                await next(context);
            }
            catch (BrokerException exception) when (!context.Response.HasStarted)
            {
                var failure = exception.Failure;
                if (failure.Kind == BrokerFailureKind.Unknown)
                {
                    context.Abort();
                    return;
                }

                context.Response.StatusCode = failure.Kind switch
                {
                    BrokerFailureKind.NeedsSignIn => StatusCodes.Status401Unauthorized,
                    BrokerFailureKind.TryLater when failure.RetryAfter is null => StatusCodes.Status503ServiceUnavailable,
                    BrokerFailureKind.TryLater => StatusCodes.Status429TooManyRequests,
                    _ => StatusCodes.Status400BadRequest,
                };
                var seconds = failure.RetryAfter is { } wait ? (int?)Math.Ceiling(wait.TotalSeconds) : null;
                if (seconds is not null)
                {
                    context.Response.Headers.RetryAfter = seconds.Value.ToString(CultureInfo.InvariantCulture);
                }

                await context.Response.WriteAsJsonAsync(new WireError(WireNames.Of(failure.Kind), failure.Reason, seconds));
            }
        }
    }
}
