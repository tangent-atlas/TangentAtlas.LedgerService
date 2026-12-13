// <copyright file="TradeAllocationStatus.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// Where a stored allocation (<c>TradeAllocation</c>) stands.  A filled one is deleted: the order and execution events,
    /// and the broker's records, are the record of what traded.
    /// </summary>
    public enum TradeAllocationStatus
    {
        /// <summary>Decided at the run; its order is written but not yet working at the broker.</summary>
        Open = 0,

        /// <summary>Its order is at the broker.</summary>
        Executing = 1,

        /// <summary>Its order ended without filling all of it (rejected, cancelled, expired, or the rest of a partial fill); kept until cleared.</summary>
        Failed = 2,
    }
}
