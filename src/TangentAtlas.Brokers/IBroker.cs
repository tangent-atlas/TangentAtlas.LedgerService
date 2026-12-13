// <copyright file="IBroker.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// A broker, as Tangent Atlas sees every broker: its accounts and what happened in them, its orders, and its securities and
    /// prices.  The ledger reaches a broker only through this interface; a broker's own words (its wire records) stay inside its
    /// adapter.  Every order is previewed, approved and placed: a broker that previews at its end is asked to; one that places
    /// directly is checked on our side, with no request (the short cut).
    /// </summary>
    /// <remarks>
    /// A failure of the whole call is a <see cref="BrokerException"/> of one of four kinds (<see cref="BrokerFailureKind"/>).
    /// Anything that goes wrong after a request was sent is <see cref="BrokerFailureKind.Unknown"/>: the request may have
    /// arrived, so the caller looks for the order before doing anything else.
    /// </remarks>
    public interface IBroker
    {
        /// <summary>Gets what this broker takes and allows: order types, request sizes, its rate limit, its cutoff.</summary>
        BrokerLimits Limits { get; }

        /// <summary>Lists the accounts a connection can see.</summary>
        /// <param name="connection">The customer's connection.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The accounts.</returns>
        Task<IReadOnlyList<BrokerAccount>> GetAccountsAsync(BrokerConnection connection, CancellationToken cancellationToken);

        /// <summary>Gets an account's cash and positions now.</summary>
        /// <param name="connection">The customer's connection.</param>
        /// <param name="account">The account.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The account's state.</returns>
        Task<BrokerAccountState> GetAccountStateAsync(BrokerConnection connection, BrokerAccountId account, CancellationToken cancellationToken);

        /// <summary>Lists what changed an account: trades, deposits, withdrawals, transfers, dividends, splits, fees.</summary>
        /// <param name="connection">The customer's connection.</param>
        /// <param name="account">The account.</param>
        /// <param name="range">The trade dates, no longer than <see cref="BrokerLimits.MaximumDateRangeDays"/>.</param>
        /// <param name="pageToken">The token from the previous page, or null for the first.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>A page of transactions.</returns>
        Task<BrokerPage<BrokerTransaction>> GetTransactionsAsync(BrokerConnection connection, BrokerAccountId account, BrokerDateRange range, string? pageToken, CancellationToken cancellationToken);

        /// <summary>Lists an account's orders entered in a date range, with their status and executions.</summary>
        /// <param name="connection">The customer's connection.</param>
        /// <param name="account">The account.</param>
        /// <param name="range">The dates entered, no longer than <see cref="BrokerLimits.MaximumDateRangeDays"/>.</param>
        /// <param name="pageToken">The token from the previous page, or null for the first.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>A page of orders.</returns>
        Task<BrokerPage<BrokerOrder>> GetOrdersAsync(BrokerConnection connection, BrokerAccountId account, BrokerDateRange range, string? pageToken, CancellationToken cancellationToken);

        /// <summary>
        /// Previews orders: at the broker where it previews, on our side where it places directly.  Nothing is placed.
        /// </summary>
        /// <param name="connection">The customer's connection.</param>
        /// <param name="account">The account.</param>
        /// <param name="orders">The orders, in the order they would be placed; each is checked as if those before it were placed.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>One preview for each order, in the same order.</returns>
        Task<IReadOnlyList<BrokerPreview>> PreviewAsync(BrokerConnection connection, BrokerAccountId account, IReadOnlyList<BrokerOrderRequest> orders, CancellationToken cancellationToken);

        /// <summary>Places orders that were previewed and approved.</summary>
        /// <param name="connection">The customer's connection.</param>
        /// <param name="account">The account.</param>
        /// <param name="approved">Previews with no refusals, approved by the customer or the customer's committed settings.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>One placement for each preview, in the same order.</returns>
        Task<IReadOnlyList<BrokerPlacement>> PlaceAsync(BrokerConnection connection, BrokerAccountId account, IReadOnlyList<BrokerPreview> approved, CancellationToken cancellationToken);

        /// <summary>Asks to cancel an order.  The answer says where the order stands; fills may have beaten the request.</summary>
        /// <param name="connection">The customer's connection.</param>
        /// <param name="account">The account.</param>
        /// <param name="orderId">The broker's order ID.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The order's status after the request, and a reason if it could not be cancelled.</returns>
        Task<BrokerCancellation> CancelAsync(BrokerConnection connection, BrokerAccountId account, string orderId, CancellationToken cancellationToken);

        /// <summary>Searches the broker's securities by symbol or name.</summary>
        /// <param name="connection">The customer's connection.</param>
        /// <param name="search">A symbol or part of a name.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The matching securities; exact symbol matches first.</returns>
        Task<IReadOnlyList<BrokerSecurity>> FindSecuritiesAsync(BrokerConnection connection, string search, CancellationToken cancellationToken);

        /// <summary>Gets the latest prices of securities, no more than <see cref="BrokerLimits.MaximumQuotesPerRequest"/> at a time.</summary>
        /// <param name="connection">The customer's connection.</param>
        /// <param name="securityIds">The broker's security IDs.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>A quote for each security the broker knows and has a price for; the others are left out.</returns>
        Task<IReadOnlyList<BrokerQuote>> GetQuotesAsync(BrokerConnection connection, IReadOnlyCollection<string> securityIds, CancellationToken cancellationToken);
    }
}
