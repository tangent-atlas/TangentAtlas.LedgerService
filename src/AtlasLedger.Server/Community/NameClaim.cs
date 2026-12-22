// <copyright file="NameClaim.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Community
{
    using System;

    /// <summary>A display name taken, or given up and still reserved.</summary>
    /// <param name="ProfileId">The profile that holds it, or last did.</param>
    /// <param name="ReservedUntil">When it is free again; null while it is in use.</param>
    public sealed record NameClaim(Guid ProfileId, DateTimeOffset? ReservedUntil);
}
