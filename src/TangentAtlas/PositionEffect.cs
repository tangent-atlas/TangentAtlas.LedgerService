// <copyright file="PositionEffect.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// Whether a movement opens a position, closes one, or is left to the broker.
    /// </summary>
    public enum PositionEffect
    {
        /// <summary>Opens (or adds to) a position.</summary>
        Opening,

        /// <summary>Closes (or reduces) a position.</summary>
        Closing,

        /// <summary>The broker decides.</summary>
        Automatic,
    }
}
