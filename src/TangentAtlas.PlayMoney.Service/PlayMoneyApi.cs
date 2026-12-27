// <copyright file="PlayMoneyApi.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Service
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Threading;
    using Microsoft.AspNetCore.Builder;
    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.Extensions.DependencyInjection;
    using TangentAtlas.Brokers;
    using TangentAtlas.PlayMoney;
    using TangentAtlas.PlayMoney.Service.Storage;
    using TangentAtlas.PlayMoney.Wire;

    /// <summary>The Brokerage's API (broker-design.md §5): the requests every broker answers, and Play Money's own extras.</summary>
    public static class PlayMoneyApi
    {
        /// <summary>Maps the API's requests.</summary>
        /// <param name="app">The application.</param>
        public static void Map(WebApplication app)
        {
            ArgumentNullException.ThrowIfNull(app);
            var v1 = app.MapGroup("v1");

            // Nothing leaves until it is durable: every request waits for what it changed to be saved, refused or not (a lost
            // answer, for one, is lost after the work is done).
            v1.AddEndpointFilter(async (context, next) =>
            {
                var persistence = context.HttpContext.RequestServices.GetRequiredService<PlayMoneyPersistence>();
                try
                {
                    return await next(context);
                }
                finally
                {
                    await persistence.FlushAsync(CancellationToken.None);
                }
            });
            v1.MapGet("limits", (PlayMoneyBook book) => WireOut.Of(book.Limits));
            v1.MapGet("accounts", async (HttpContext http, PlayMoneyBook book, CancellationToken token) =>
                (await book.GetAccountsAsync(Caller(http), token)).Select(WireOut.Of).ToList());
            v1.MapGet("accounts/{number}", async (string number, HttpContext http, PlayMoneyBook book, CancellationToken token) =>
                WireOut.Of(await book.GetAccountStateAsync(Caller(http), new BrokerAccountId(number), token)));
            v1.MapGet("accounts/{number}/transactions", async (string number, string from, string to, string? pageToken, HttpContext http, PlayMoneyBook book, CancellationToken token) =>
            {
                var page = await book.GetTransactionsAsync(Caller(http), new BrokerAccountId(number), Range(from, to), pageToken, token);
                return new WirePage<WireTransaction>(page.Items.Select(WireOut.Of).ToList(), page.NextPageToken);
            });
            v1.MapGet("accounts/{number}/orders", async (string number, string from, string to, string? pageToken, HttpContext http, PlayMoneyBook book, CancellationToken token) =>
            {
                var page = await book.GetOrdersAsync(Caller(http), new BrokerAccountId(number), Range(from, to), pageToken, token);
                return new WirePage<WireOrder>(page.Items.Select(WireOut.Of).ToList(), page.NextPageToken);
            });
            v1.MapPost("accounts/{number}/previews", async (string number, List<WireOrderRequest> orders, HttpContext http, PlayMoneyBook book, CancellationToken token) =>
                (await book.PreviewAsync(Caller(http), new BrokerAccountId(number), orders.Select(WireIn.Of).ToList(), token)).Select(WireOut.Of).ToList());
            v1.MapPost("accounts/{number}/orders", async (string number, List<WirePreview> previews, HttpContext http, PlayMoneyBook book, CancellationToken token) =>
                (await book.PlaceAsync(Caller(http), new BrokerAccountId(number), previews.Select(WireIn.Of).ToList(), token)).Select(WireOut.Of).ToList());
            v1.MapDelete("accounts/{number}/orders/{orderId}", async (string number, string orderId, HttpContext http, PlayMoneyBook book, CancellationToken token) =>
                WireOut.Of(await book.CancelAsync(Caller(http), new BrokerAccountId(number), orderId, token)));
            v1.MapGet("securities", async (string? search, HttpContext http, PlayMoneyBook book, CancellationToken token) =>
                (await book.FindSecuritiesAsync(Caller(http), search ?? string.Empty, token)).Select(WireOut.Of).ToList());
            v1.MapGet("quotes", async (string ids, HttpContext http, PlayMoneyBook book, CancellationToken token) =>
                (await book.GetQuotesAsync(Caller(http), ids.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), token)).Select(WireOut.Of).ToList());

            var play = v1.MapGroup("play");
            play.MapPost("customers", async (WireCustomerRequest request, [FromHeader(Name = WireNames.OperatorKeyHeader)] string? key, OperatorKey operatorKey, PlayMoneyBook book, CancellationToken token) =>
            {
                if (!operatorKey.Matches(key))
                {
                    return Results.NotFound();
                }

                var connection = await book.OpenCustomerAsync(request.CustomerKey, token);
                return Results.Ok(new WireConnection(connection.CustomerId, connection.Credential));
            });
            play.MapPost("accounts", async (WireAccountRequest request, HttpContext http, PlayMoneyBook book, CancellationToken token) =>
                WireOut.Of(await book.OpenAccountAsync(Caller(http), new BrokerAccountId(request.Number), request.Name, token)));
            play.MapPut("accounts/{number}/margin", async (string number, WireMarginRequest request, HttpContext http, PlayMoneyBook book, CancellationToken token) =>
                WireOut.Of(await book.SetMarginAsync(Caller(http), new BrokerAccountId(number), request.IsMargin, request.MarginLimit, token)));
            play.MapPost("accounts/{number}/cash", async (string number, WireCashRequest request, HttpContext http, PlayMoneyBook book, CancellationToken token) =>
                WireOut.Of(await book.MoveCashAsync(Caller(http), new BrokerAccountId(number), request.RequestKey, request.Amount, token)));
            play.MapPost("accounts/{number}/shares", async (string number, WireSharesRequest request, HttpContext http, PlayMoneyBook book, CancellationToken token) =>
                WireOut.Of(await book.MoveSharesAsync(Caller(http), new BrokerAccountId(number), request.RequestKey, request.SecurityId, request.Quantity, token)));
            play.MapPost("accounts/{number}/transfers", async (string number, List<WireTransfer> transfers, HttpContext http, PlayMoneyBook book, CancellationToken token) =>
                (await book.MoveAsync(Caller(http), new BrokerAccountId(number), transfers.Select(transfer => new BrokerTransfer(transfer.RequestKey, transfer.SecurityId, transfer.Quantity)).ToList(), token)).Select(WireOut.Of).ToList());
        }

        /// <summary>Reads the caller's connection from "Authorization: Bearer {customerId}:{token}".</summary>
        /// <param name="http">The request.</param>
        /// <returns>The connection.</returns>
        private static BrokerConnection Caller(HttpContext http)
        {
            var header = http.Request.Headers.Authorization.ToString();
            const string Bearer = "Bearer ";
            if (header.StartsWith(Bearer, StringComparison.Ordinal) && header[Bearer.Length..].Split(':', 2) is [var customerId, var credential] && customerId.Length > 0)
            {
                return new BrokerConnection(customerId, credential);
            }

            throw new BrokerException(new BrokerFailure(BrokerFailureKind.NeedsSignIn, "Sign in first."));
        }

        private static BrokerDateRange Range(string from, string to)
        {
            if (DateOnly.TryParseExact(from, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var first) &&
                DateOnly.TryParseExact(to, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var last))
            {
                return new BrokerDateRange(first, last);
            }

            throw new BrokerException(new BrokerFailure(BrokerFailureKind.Refused, "Dates are yyyy-MM-dd."));
        }
    }
}
