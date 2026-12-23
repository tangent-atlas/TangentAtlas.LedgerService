// <copyright file="DisplayNameRequest.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>Sets the caller's public display name (<c>PUT v1/me/profile</c>).</summary>
    /// <param name="DisplayName">The name (see <see cref="DisplayNameRules"/>).</param>
    public sealed record DisplayNameRequest(string DisplayName);
}
