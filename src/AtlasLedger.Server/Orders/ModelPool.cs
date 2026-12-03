// <copyright file="ModelPool.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Orders
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// The accounts a portfolio's model governs (<c>model-rules.md</c> rule 2): every active account whose nearest portfolio
    /// with a model is this one.  All of them are counted; only the tradable ones are traded.
    /// </summary>
    /// <param name="PortfolioId">The portfolio.</param>
    /// <param name="ModelId">Its model.</param>
    /// <param name="Members">Every account it governs, read-only included, in order of ID.</param>
    /// <param name="Tradable">The ones it may trade (brokerage accounts that aren't read-only), in order of ID.</param>
    /// <param name="PrimaryAccountId">The portfolio's primary brokerage account: the model trades through it, and every other
    /// account is left alone (founder, December 2); null for none, when the only tradable account is the primary.</param>
    /// <param name="Restricted">The symbols the pool's restrictions name ("Ticker|AAPL", "Currency|BTC"): never bought, and
    /// sold where held.</param>
    public sealed record ModelPool(Guid PortfolioId, Guid ModelId, IReadOnlyList<Guid> Members, IReadOnlyList<Guid> Tradable, Guid? PrimaryAccountId = null, IReadOnlySet<string>? Restricted = null);
}
