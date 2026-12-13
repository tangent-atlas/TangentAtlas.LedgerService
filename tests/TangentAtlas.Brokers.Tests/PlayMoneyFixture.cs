// <copyright file="PlayMoneyFixture.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers.Tests
{
    using System;
    using System.Threading;
    using TangentAtlas.PlayMoney;

    /// <summary>
    /// The Play Money Brokerage in this process, on a hand-set clock: Tuesday, December 8, 2026, 10:00 am in New York.  AAA is held
    /// (100 shares at 100), BBB is not (priced at 50), and there is 10,000 in cash.
    /// </summary>
    public sealed class PlayMoneyFixture : BrokerFixture
    {
        private static readonly DateOnly Tuesday = new(2026, 12, 8);
        private readonly ManualClock clock = new(Tuesday, new TimeOnly(10, 0));
        private readonly PlayMoneyBook book;
        private BrokerConnection connection;

        /// <summary>Initializes a new instance of the <see cref="PlayMoneyFixture"/> class.</summary>
        /// <param name="options">How the Brokerage behaves; a page of two by default, so paging is exercised.</param>
        public PlayMoneyFixture(PlayMoneyOptions? options = null)
        {
            var token = CancellationToken.None;
            this.book = new PlayMoneyBook(this.clock, options ?? new PlayMoneyOptions { PageSize = 2 });
            this.Held = new BrokerSecurity("PM-AAA", "AAA", "Alpha Corporation", BrokerSecurityKind.Stock, "NYSE", "PMD");
            this.Other = new BrokerSecurity("PM-BBB", "BBB", "Beta Incorporated", BrokerSecurityKind.Stock, "NASDAQ", "PMD");
            this.book.AddSecurity(this.Held);
            this.book.AddSecurity(this.Other);
            this.book.SetPrice(this.Held.Id, 100m);
            this.book.SetPrice(this.Other.Id, 50m);
            this.connection = this.book.OpenCustomerAsync("customer-1", token).GetAwaiter().GetResult();
            this.StrangerConnection = this.book.OpenCustomerAsync("customer-2", token).GetAwaiter().GetResult();
            this.Account = new BrokerAccountId("PAPER-100010");
            this.book.OpenAccountAsync(this.connection, this.Account, "Play Money", token).GetAwaiter().GetResult();
            this.book.OpenAccountAsync(this.StrangerConnection, new BrokerAccountId("PAPER-100020"), "Play Money", token).GetAwaiter().GetResult();
            this.book.MoveCashAsync(this.connection, this.Account, "opening-cash", this.StartingCash, token).GetAwaiter().GetResult();
            this.book.MoveSharesAsync(this.connection, this.Account, "opening-shares", this.Held.Id, this.StartingShares, token).GetAwaiter().GetResult();
        }

        /// <summary>Gets the Brokerage's books.</summary>
        public PlayMoneyBook Book => this.book;

        /// <summary>Gets the clock.</summary>
        public ManualClock Clock => this.clock;

        /// <inheritdoc/>
        public override IBroker Broker => this.book;

        /// <inheritdoc/>
        public override BrokerConnection Connection => this.connection;

        /// <inheritdoc/>
        public override BrokerConnection? StrangerConnection { get; }

        /// <inheritdoc/>
        public override BrokerAccountId Account { get; }

        /// <inheritdoc/>
        public override BrokerSecurity Held { get; }

        /// <inheritdoc/>
        public override BrokerSecurity Other { get; }

        /// <inheritdoc/>
        public override bool IsDriven => true;

        /// <inheritdoc/>
        public override DateOnly Today => this.clock.Day;

        /// <inheritdoc/>
        public override void SetTime(TimeOnly time) => this.clock.Set(this.clock.Day, time);

        /// <inheritdoc/>
        public override void Advance(TimeSpan by) => this.clock.Advance(by);

        /// <inheritdoc/>
        public override void MoveToTheWeekend() => this.clock.Set(new DateOnly(2026, 12, 12), new TimeOnly(12, 0));

        /// <inheritdoc/>
        public override void SetPrice(string securityId, decimal price) => this.book.SetPrice(securityId, price);

        /// <inheritdoc/>
        public override void CloseTheDay() => this.book.CloseTheDay();

        /// <inheritdoc/>
        public override void PayDividend(string securityId, decimal perShare) => this.book.PayDividend(securityId, perShare);

        /// <inheritdoc/>
        public override void Split(string securityId, decimal ratio) => this.book.Split(securityId, ratio);

        /// <inheritdoc/>
        public override void Misbehave(BrokerFault fault) => this.book.Misbehave(this.Account, fault switch
        {
            BrokerFault.RejectNextOrder => PlayMoneyMisbehavior.RejectNextOrder,
            BrokerFault.FillNextOrderPartly => PlayMoneyMisbehavior.FillNextOrderPartly,
            BrokerFault.LoseNextAnswer => PlayMoneyMisbehavior.LoseNextAnswer,
            BrokerFault.TooManyRequests => PlayMoneyMisbehavior.TooManyRequests,
            BrokerFault.ExpireSignIn => PlayMoneyMisbehavior.ExpireSignIn,
            _ => throw new ArgumentOutOfRangeException(nameof(fault)),
        });

        /// <inheritdoc/>
        public override BrokerConnection SignInAgain()
        {
            this.connection = this.book.OpenCustomerAsync("customer-1", CancellationToken.None).GetAwaiter().GetResult();
            return this.connection;
        }
    }
}
