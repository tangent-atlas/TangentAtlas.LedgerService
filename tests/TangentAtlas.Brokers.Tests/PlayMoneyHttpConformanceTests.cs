// <copyright file="PlayMoneyHttpConformanceTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers.Tests
{
    /// <summary>The Play Money Brokerage passes the conformance tests over HTTP, through its adapter.</summary>
    public sealed class PlayMoneyHttpConformanceTests : BrokerConformance
    {
        /// <inheritdoc/>
        protected override BrokerFixture Open() => new PlayMoneyHttpFixture();
    }
}
