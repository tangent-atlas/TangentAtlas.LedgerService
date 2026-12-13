// <copyright file="PreviewPeriod.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;
    using System.Collections.Generic;

    /// <summary>A period of a preview's holdings: from the close of a day, Constant Weights by these values, until the next period.</summary>
    /// <param name="Start">The rebalance day: the weights take effect at its close (the first period's start begins the preview).</param>
    /// <param name="Values">Each ticker's value or percent (any scale; taken as parts of the whole).</param>
    public sealed record PreviewPeriod(DateOnly Start, IReadOnlyDictionary<string, decimal> Values);
}
