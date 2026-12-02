// <copyright file="MyUser.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Client.Api
{
    using System;

    /// <summary>
    /// The caller's own user key in a tenant, as the server's "me" endpoint returns it.
    /// </summary>
    /// <param name="UserId">The key of the caller's user row.</param>
    public sealed record MyUser(Guid UserId);
}
