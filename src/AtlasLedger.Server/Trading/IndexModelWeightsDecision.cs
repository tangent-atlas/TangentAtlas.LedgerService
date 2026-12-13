// <copyright file="IndexModelWeightsDecision.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using System.Collections.Generic;
    using AtlasLedger.Model.Primary;

    /// <summary>A personal index's model whose Weight rows should change: what they should be, and what they are now.</summary>
    /// <param name="PortfolioId">The one portfolio the model governs.</param>
    /// <param name="Model">The model.</param>
    /// <param name="Wanted">The rows it should hold; empty to hold none.</param>
    /// <param name="Stored">Its rows now.</param>
    public sealed record IndexModelWeightsDecision(Guid PortfolioId, ModelFact Model, IReadOnlyList<Weight> Wanted, IReadOnlyList<WeightFact> Stored);
}
