// <copyright file="ExerciseStyle.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// When an option can be exercised.
    /// </summary>
    public enum ExerciseStyle
    {
        /// <summary>On any day until it expires.</summary>
        American,

        /// <summary>Only on its expiration date.</summary>
        European,
    }
}
