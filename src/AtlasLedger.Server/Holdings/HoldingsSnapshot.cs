// <copyright file="HoldingsSnapshot.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using System;
    using System.Collections.Generic;
    using AtlasLedger.Model.Primary;

    /// <summary>
    /// What a tenant's events added up to at the end of a rules cycle: immutable, so readers never wait on the rules or the
    /// ledger's lock (architecture §8.3: derived values come from the engine's published snapshot).
    /// </summary>
    /// <param name="TenantId">The tenant.</param>
    /// <param name="AsOf">When the cycle ran.</param>
    /// <param name="Positions">Every holding, by account and asset: cash, stocks, funds and the rest alike.</param>
    /// <param name="Prices">Every priced asset's effective price, in its quote currency.</param>
    /// <param name="Rates">Every published rate between currencies.</param>
    /// <param name="Orders">Every order's state.</param>
    /// <param name="Flows">Every account's net contributions.</param>
    /// <param name="Accounts">Every account.</param>
    /// <param name="Governances">Every account's governance: the model that governs it, and its book.</param>
    /// <param name="Models">Every model.</param>
    /// <param name="Weights">Every model's weights.</param>
    /// <param name="Targets">Every pool's targets: each asset's fraction of its currency's pool.</param>
    /// <param name="Allocations">Every allocation the rules hold: what each model still calls for, placed or not.</param>
    /// <param name="Breaches">Every breach the rules hold now.</param>
    /// <param name="Problems">Every event the log holds that is left out of what is derived, and why.</param>
    /// <param name="Histories">Every account's history, in each currency it holds.</param>
    /// <param name="Portfolios">Every portfolio's books, in each currency its accounts are measured in.</param>
    public sealed record HoldingsSnapshot(
        Guid TenantId,
        DateTimeOffset AsOf,
        IReadOnlyList<PositionState> Positions,
        IReadOnlyList<EffectivePrice> Prices,
        IReadOnlyList<CurrencyRate> Rates,
        IReadOnlyList<Orders.OrderState> Orders,
        IReadOnlyList<AccountFlow> Flows,
        IReadOnlyList<AccountFact> Accounts,
        IReadOnlyList<Portfolios.Governance> Governances,
        IReadOnlyList<ModelFact> Models,
        IReadOnlyList<WeightFact> Weights,
        IReadOnlyList<Trading.TargetWeight> Targets,
        IReadOnlyList<Trading.Allocation> Allocations,
        IReadOnlyList<Trading.Breach> Breaches,
        IReadOnlyList<EventProblem> Problems,
        IReadOnlyList<AccountHistory> Histories,
        IReadOnlyList<Accounting.PortfolioBooksSet> Portfolios);
}
