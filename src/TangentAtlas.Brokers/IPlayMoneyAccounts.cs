// <copyright file="IPlayMoneyAccounts.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// What only the Play Money Brokerage lets us do: open customers and accounts, and move money and shares in and out.  No real
    /// broker does this for us, so it is apart from <see cref="IBroker"/>.  Every request carries a key from the caller, so
    /// repeating one changes nothing.
    /// </summary>
    public interface IPlayMoneyAccounts
    {
        /// <summary>Opens a customer, or finds the one opened with this key.</summary>
        /// <param name="customerKey">The caller's key for the customer.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The customer's connection.</returns>
        Task<BrokerConnection> OpenCustomerAsync(string customerKey, CancellationToken cancellationToken);

        /// <summary>Opens an account for a customer, or finds the one with this number.</summary>
        /// <param name="connection">The customer's connection.</param>
        /// <param name="account">The account number, which the caller supplies.</param>
        /// <param name="name">The account's name, such as "Play Money".</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The account.</returns>
        Task<BrokerAccount> OpenAccountAsync(BrokerConnection connection, BrokerAccountId account, string name, CancellationToken cancellationToken);

        /// <summary>Makes an account a margin account with a limit, or a cash account again.  An account opens as a cash account.</summary>
        /// <param name="connection">The customer's connection.</param>
        /// <param name="account">The account.</param>
        /// <param name="isMargin">Whether it may borrow.</param>
        /// <param name="marginLimit">The most it may borrow (zero for a cash account); not less than it owes now.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The account, as it now stands.</returns>
        Task<BrokerAccount> SetMarginAsync(BrokerConnection connection, BrokerAccountId account, bool isMargin, decimal marginLimit, CancellationToken cancellationToken);

        /// <summary>Adds cash to an account (negative to take it out).</summary>
        /// <param name="connection">The customer's connection.</param>
        /// <param name="account">The account.</param>
        /// <param name="requestKey">The caller's key for this movement.</param>
        /// <param name="amount">The amount, in the account's settlement currency.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The transaction recorded.</returns>
        Task<BrokerTransaction> MoveCashAsync(BrokerConnection connection, BrokerAccountId account, string requestKey, decimal amount, CancellationToken cancellationToken);

        /// <summary>Moves shares into an account (negative to move them out).</summary>
        /// <param name="connection">The customer's connection.</param>
        /// <param name="account">The account.</param>
        /// <param name="requestKey">The caller's key for this movement.</param>
        /// <param name="securityId">The broker's security ID.</param>
        /// <param name="quantity">Whole shares.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The transaction recorded.</returns>
        Task<BrokerTransaction> MoveSharesAsync(BrokerConnection connection, BrokerAccountId account, string requestKey, string securityId, decimal quantity, CancellationToken cancellationToken);

        /// <summary>
        /// Moves cash and shares into and out of an account together: all of them, or, when one is refused, none.  One already
        /// made with its key is not made again.
        /// </summary>
        /// <param name="connection">The customer's connection.</param>
        /// <param name="account">The account.</param>
        /// <param name="transfers">The movements.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The transactions recorded, in the order asked.</returns>
        Task<IReadOnlyList<BrokerTransaction>> MoveAsync(BrokerConnection connection, BrokerAccountId account, IReadOnlyList<BrokerTransfer> transfers, CancellationToken cancellationToken);
    }
}
