// <copyright file="BrokerFixture.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers.Tests
{
    using System;

    /// <summary>
    /// What a conformance test needs of a broker: an account with known cash and shares, and two securities with known prices.  A
    /// simulated broker can also be driven (the clock, the prices, the close, misbehaviour); a real one can't, and the tests that
    /// need driving are skipped for it.
    /// </summary>
    public abstract class BrokerFixture
    {
        /// <summary>Gets the broker.</summary>
        public abstract IBroker Broker { get; }

        /// <summary>Gets the customer's connection.</summary>
        public abstract BrokerConnection Connection { get; }

        /// <summary>Gets another customer's connection, which must not see <see cref="Account"/>; null if there is none.</summary>
        public abstract BrokerConnection? StrangerConnection { get; }

        /// <summary>Gets the account.</summary>
        public abstract BrokerAccountId Account { get; }

        /// <summary>Gets a security the account holds <see cref="StartingShares"/> of, priced at 100.</summary>
        public abstract BrokerSecurity Held { get; }

        /// <summary>Gets a security the account doesn't hold, priced at 50.</summary>
        public abstract BrokerSecurity Other { get; }

        /// <summary>Gets the account's cash at the start.</summary>
        public virtual decimal StartingCash => 10_000m;

        /// <summary>Gets the shares of <see cref="Held"/> the account holds at the start.</summary>
        public virtual decimal StartingShares => 100m;

        /// <summary>Gets a value indicating whether the test can drive the broker.</summary>
        public virtual bool IsDriven => false;

        /// <summary>Gets today, in the market's time zone.</summary>
        public abstract DateOnly Today { get; }

        /// <summary>Sets the time of day, today.</summary>
        /// <param name="time">The time, in the market's time zone.</param>
        public virtual void SetTime(TimeOnly time) => throw new NotSupportedException();

        /// <summary>Moves the clock forward.</summary>
        /// <param name="by">How far.</param>
        public virtual void Advance(TimeSpan by) => throw new NotSupportedException();

        /// <summary>Moves to the coming Saturday, at noon.</summary>
        public virtual void MoveToTheWeekend() => throw new NotSupportedException();

        /// <summary>Sets a security's price.</summary>
        /// <param name="securityId">The security.</param>
        /// <param name="price">The price.</param>
        public virtual void SetPrice(string securityId, decimal price) => throw new NotSupportedException();

        /// <summary>Settles the day at the last prices.</summary>
        public virtual void CloseTheDay() => throw new NotSupportedException();

        /// <summary>Pays a dividend.</summary>
        /// <param name="securityId">The security.</param>
        /// <param name="perShare">The dividend per share.</param>
        public virtual void PayDividend(string securityId, decimal perShare) => throw new NotSupportedException();

        /// <summary>Splits a security.</summary>
        /// <param name="securityId">The security.</param>
        /// <param name="ratio">New shares per old.</param>
        public virtual void Split(string securityId, decimal ratio) => throw new NotSupportedException();

        /// <summary>Has the broker misbehave once.</summary>
        /// <param name="fault">How.</param>
        public virtual void Misbehave(BrokerFault fault) => throw new NotSupportedException();

        /// <summary>Signs the customer in again, after the sign-in ran out.</summary>
        /// <returns>The new connection.</returns>
        public virtual BrokerConnection SignInAgain() => throw new NotSupportedException();
    }
}
