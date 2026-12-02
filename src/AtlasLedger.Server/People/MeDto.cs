// <copyright file="MeDto.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.People
{
    using System;

    /// <summary>
    /// Who the caller is in a tenant.
    /// </summary>
    /// <param name="UserId">The caller's user row's key: what their own rows (their favorites) are keyed by.</param>
    public sealed record MeDto(Guid UserId);
}
