// <copyright file="BrokerLegRequest.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Brokers
{
    using AtlasLedger.Model;

    /// <summary>
    /// One leg of a broker order, as the broker is asked to trade it.
    /// </summary>
    /// <param name="LegId">The order's leg.</param>
    /// <param name="Instruction">What to do.</param>
    /// <param name="Ticker">The symbol to trade it by.</param>
    /// <param name="QuoteCurrency">The currency it is quoted in.</param>
    /// <param name="Quantity">How much.</param>
    public sealed record BrokerLegRequest(int LegId, Instruction Instruction, string Ticker, string QuoteCurrency, decimal Quantity)
    {
        /// <summary>Gets the side it trades on.</summary>
        public OrderSide Side => Orders.OrderBook.SideOf(this.Instruction);
    }
}
