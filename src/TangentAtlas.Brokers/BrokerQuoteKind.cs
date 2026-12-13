// <copyright file="BrokerQuoteKind.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    /// <summary>How current a price is.</summary>
    public enum BrokerQuoteKind
    {
        /// <summary>A real price, as it happens.</summary>
        RealTime = 0,

        /// <summary>A real price, delayed.</summary>
        Delayed = 1,

        /// <summary>The last close.</summary>
        Close = 2,

        /// <summary>A made-up price from a simulated broker: for show, not the market's.</summary>
        Simulated = 3,
    }
}
