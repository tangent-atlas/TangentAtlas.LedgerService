// <copyright file="FeeEvent.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>A fee charged to an account.</summary>
    public sealed record FeeEvent : AccountActivityEvent;
}
