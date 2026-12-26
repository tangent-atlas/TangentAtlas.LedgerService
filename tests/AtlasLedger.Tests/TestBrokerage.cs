// <copyright file="TestBrokerage.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias server;

    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using Microsoft.Extensions.DependencyInjection;
    using server::AtlasLedger.Server.Brokers;
    using TangentAtlas.Brokers;
    using TangentAtlas.PlayMoney;

    /// <summary>
    /// The Play Money Brokerage's books in the test's process, on the server's clock, in place of the Brokerage the server
    /// would reach over HTTP: the same broker the ledger trades with in production, without a second program.  It takes market
    /// orders too, as a real broker does, so a test can see one order fill while another rests.
    /// </summary>
    internal sealed class TestBrokerage
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="TestBrokerage"/> class.
        /// </summary>
        /// <param name="clock">The clock the server and the Brokerage share.</param>
        /// <param name="securities">The securities it lists, at their prices.</param>
        public TestBrokerage(TimeProvider clock, params (string Ticker, decimal Price)[] securities)
        {
            this.Clock = clock;
            this.Book = new PlayMoneyBook(clock, new PlayMoneyOptions { TakesMarketOrders = true });
            foreach (var (ticker, price) in securities)
            {
                this.Book.AddSecurity(new BrokerSecurity(ticker, ticker, ticker, BrokerSecurityKind.Stock, "NYSE", "USD"));
                this.Book.SetPrice(ticker, price);
            }
        }

        /// <summary>Gets the clock.</summary>
        public TimeProvider Clock { get; }

        /// <summary>Gets the Brokerage's books.</summary>
        public PlayMoneyBook Book { get; }

        /// <summary>Puts the clock and the Brokerage in a server's services.</summary>
        /// <param name="services">The services.</param>
        /// <param name="source">The broker it answers for: Play Money, or (to test another broker's path) Schwab.</param>
        /// <param name="fillsAtOnce">Whether its day closes every tenth of a second, so market-on-close orders fill at once.</param>
        public void AddTo(IServiceCollection services, EventSource source = EventSource.Simulator, bool fillsAtOnce = false)
        {
            services.AddSingleton(this.Clock);
            services.AddSingleton<IBrokerRoute>(PlayMoneyRoute.To(this.Book, source));
            if (fillsAtOnce)
            {
                services.AddSingleton<Microsoft.Extensions.Hosting.IHostedService>(new ClosingBell(this.Book));
            }
        }

        /// <summary>
        /// Asks the Brokerage something as a household.  Each sign-in replaces the one before, the ledger's own included, so a
        /// sign-in the ledger replaced in the meantime is made again, as the ledger does.
        /// </summary>
        /// <typeparam name="T">The answer.</typeparam>
        /// <param name="tenantId">The household.</param>
        /// <param name="ask">Asks it, on the household's connection.</param>
        /// <returns>What the Brokerage answered.</returns>
        public async Task<T> AskAsync<T>(Guid tenantId, Func<BrokerConnection, Task<T>> ask)
        {
            for (var attempt = 1; ; attempt++)
            {
                var connection = await this.Book.OpenCustomerAsync(tenantId.ToString("N"), CancellationToken.None);
                try
                {
                    return await ask(connection);
                }
                catch (BrokerException exception) when (exception.Failure.Kind == BrokerFailureKind.NeedsSignIn && attempt < 10)
                {
                }
            }
        }

        /// <summary>Opens a household's account at the Brokerage, with its cash and shares.</summary>
        /// <param name="tenantId">The household.</param>
        /// <param name="accountNumber">The account's number there.</param>
        /// <param name="cash">Its cash.</param>
        /// <param name="holdings">Its shares.</param>
        /// <returns>The household's connection.</returns>
        public async Task<BrokerConnection> OpenAsync(Guid tenantId, string accountNumber, decimal cash, params (string Ticker, decimal Quantity)[] holdings)
        {
            var token = CancellationToken.None;
            var connection = await this.Book.OpenCustomerAsync(tenantId.ToString("N"), token);
            var account = new BrokerAccountId(accountNumber);
            await this.Book.OpenAccountAsync(connection, account, "Play Money", token);
            if (cash != 0m)
            {
                await this.Book.MoveCashAsync(connection, account, "opening-cash", cash, token);
            }

            foreach (var (ticker, quantity) in holdings)
            {
                await this.Book.MoveSharesAsync(connection, account, $"opening-{ticker}", ticker, quantity, token);
            }

            return connection;
        }
    }
}
