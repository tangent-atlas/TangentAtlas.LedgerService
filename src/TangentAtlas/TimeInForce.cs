// <copyright file="TimeInForce.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// How long a broker order stays working.
    /// </summary>
    public enum TimeInForce
    {
        /// <summary>Until the close of the day it was placed.</summary>
        Day,

        /// <summary>Until it is filled or cancelled.</summary>
        GoodTillCancelled,
    }
}
