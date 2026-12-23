// <copyright file="PersonIdentity.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Community
{
    /// <summary>A signed-in person, as their token names them.  Never taken from a request's route or body.</summary>
    /// <param name="Issuer">The identity provider.</param>
    /// <param name="Subject">Their object ID there.</param>
    public readonly record struct PersonIdentity(string Issuer, string Subject);
}
