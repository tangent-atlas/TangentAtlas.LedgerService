// <copyright file="DisplayNameOutcome.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Community
{
    /// <summary>What came of asking for a display name.</summary>
    public enum DisplayNameOutcome
    {
        /// <summary>It is the person's now, or already was.</summary>
        Set,

        /// <summary>Someone else has it, or gave it up too recently.</summary>
        Taken,

        /// <summary>The person changed their name too recently.</summary>
        TooSoon,
    }
}
