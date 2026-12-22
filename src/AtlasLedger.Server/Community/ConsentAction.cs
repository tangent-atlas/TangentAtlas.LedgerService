// <copyright file="ConsentAction.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Community
{
    /// <summary>What a person did, as the consent log records it (by name).</summary>
    public enum ConsentAction
    {
        /// <summary>Made a portfolio public.</summary>
        Published,

        /// <summary>Changed a public portfolio's name.</summary>
        Renamed,

        /// <summary>Took it back, or replaced it with another.</summary>
        Removed,

        /// <summary>Nothing: the server took it down, because they left the household or the portfolio was closed.</summary>
        Ended,
    }
}
