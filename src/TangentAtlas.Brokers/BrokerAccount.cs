// <copyright file="BrokerAccount.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    /// <summary>An account a connection can see.</summary>
    /// <param name="Id">The account.</param>
    /// <param name="Name">The account's name.</param>
    /// <param name="SettlementCurrency">The currency its cash is in.</param>
    /// <param name="IsMargin">Whether it is a margin account, which may borrow; a cash account may not.</param>
    /// <param name="MarginLimit">The most a margin account may borrow, in its settlement currency, where the broker sets a
    /// fixed limit; zero for a cash account.  A purchase or withdrawal that would take the cash below minus this is refused.</param>
    public sealed record BrokerAccount(BrokerAccountId Id, string Name, string SettlementCurrency, bool IsMargin = false, decimal MarginLimit = 0m);
}
