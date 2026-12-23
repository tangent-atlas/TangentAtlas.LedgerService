// <copyright file="BoardDay.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Community
{
    using System;

    /// <summary>Which board: the close it is measured at, and which of the two runs over it.</summary>
    /// <param name="Date">The close.</param>
    /// <param name="IsFinal">Whether it is the morning's run, after which nothing changes it.</param>
    public sealed record BoardDay(DateOnly Date, bool IsFinal);
}
