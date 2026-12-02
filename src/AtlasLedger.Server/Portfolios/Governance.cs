// <copyright file="Governance.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Portfolios
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// Which model governs an account, and the book it is governed with: derived from the household's tree, never saved.
    /// </summary>
    /// <param name="AccountId">The account.</param>
    /// <param name="PortfolioId">The portfolio it is in; null when it isn't in one.</param>
    /// <param name="GoverningPortfolioId">The nearest portfolio at or above it with a model; null when none has one (the
    /// account is tracked, not managed).</param>
    /// <param name="ModelId">That portfolio's model.</param>
    /// <param name="Book">Every active account the same model governs through the same portfolio, this one included, in
    /// order of ID: the model is applied to their combined value.  Only a brokerage account that isn't read-only is governed:
    /// a read-only account (a bank account, a card, a 401(k), anything linked read-only) counts in its portfolio's value and
    /// statistics but is never traded, so it is in no book and has no model.</param>
    public sealed record Governance(Guid AccountId, Guid? PortfolioId, Guid? GoverningPortfolioId, Guid? ModelId, IReadOnlyList<Guid> Book);
}
