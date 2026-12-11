// <copyright file="BrokerDuration.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    /// <summary>How long an order stands.</summary>
    public enum BrokerDuration
    {
        /// <summary>Until the end of the day.</summary>
        Day = 0,

        /// <summary>Until cancelled.</summary>
        GoodUntilCancelled = 1,
    }
}
