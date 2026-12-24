// <copyright file="HouseholdDto.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.People
{
    using System;

    /// <summary>A person's household.</summary>
    /// <param name="TenantId">Its tenant.</param>
    public sealed record HouseholdDto(Guid TenantId);
}
