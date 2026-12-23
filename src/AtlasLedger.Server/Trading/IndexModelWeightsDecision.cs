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
    /// <param name="RebalanceDay">The day every holding is traded to the new rows: the day of the run that is due, or else the next close.</param>
    /// <param name="IsRunMove">Whether it is the thermostat's move at the run, and nothing else.</param>
    public sealed record IndexModelWeightsDecision(Guid PortfolioId, ModelFact Model, IReadOnlyList<Weight> Wanted, IReadOnlyList<WeightFact> Stored, DateOnly? RebalanceDay = null, bool IsRunMove = false);
}
