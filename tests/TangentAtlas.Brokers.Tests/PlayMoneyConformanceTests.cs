// <copyright file="PlayMoneyConformanceTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers.Tests
{
    /// <summary>The Play Money Brokerage passes the conformance tests every broker must.</summary>
    public sealed class PlayMoneyConformanceTests : BrokerConformance
    {
        /// <inheritdoc/>
        protected override BrokerFixture Open() => new PlayMoneyFixture();
    }
}
