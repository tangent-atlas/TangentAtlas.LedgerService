// <copyright file="PlayMoneyConformanceKeepingOurIdTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers.Tests
{
    using TangentAtlas.PlayMoney;

    /// <summary>The Play Money Brokerage set to keep our order ID and to place directly, as some brokers do, passes them too.</summary>
    public sealed class PlayMoneyConformanceKeepingOurIdTests : BrokerConformance
    {
        /// <inheritdoc/>
        protected override BrokerFixture Open() => new PlayMoneyFixture(new PlayMoneyOptions { PageSize = 2, KeepsClientOrderId = true, TakesMarketOrders = true, PreviewsAtBroker = false });
    }
}
