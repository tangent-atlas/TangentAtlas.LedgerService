// <copyright file="PostedLines.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// The movements one event posts (or one order's fills), as one fact: the holdings rules flatten them.
    /// </summary>
    /// <param name="Key">What posted them: an event, or an order's fills.</param>
    /// <param name="Lines">The movements.</param>
    public sealed record PostedLines(Guid Key, IReadOnlyList<PostedLine> Lines);
}
