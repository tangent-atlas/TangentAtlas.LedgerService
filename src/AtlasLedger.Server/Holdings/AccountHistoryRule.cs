// <copyright file="AccountHistoryRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// An account's history and statistics: for each account held somewhere, its posted lines folded day by day at the
    /// closes loaded, with the risk-free rate.  Recomputed whenever its lines, the closes, the rates or the corporate actions
    /// change (about once a day); live ticks don't touch it.
    /// </summary>
    [Name("Holdings.AccountHistory")]
    public sealed class AccountHistoryRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            AccountFact account = default!;
            IEnumerable<PostedLine> lines = default!;
            IEnumerable<InstitutionFact> institutions = default!;
            IEnumerable<AssetFact> assets = default!;
            IEnumerable<SymbolFact> symbols = default!;
            IEnumerable<ClosingPriceFact> closes = default!;
            IEnumerable<InterestRateFact> rates = default!;
            IEnumerable<DividendFact> dividends = default!;
            IEnumerable<SplitFact> splits = default!;
            this.When()
                .Match(() => account, candidate => candidate.InstitutionId != null)
                .Query(() => lines, query => query.Match<PostedLines>().SelectMany(posted => posted.Lines).Where(line => line.AccountId == account.AccountId).Collect())
                .Query(() => institutions, query => query.Match<InstitutionFact>().Collect())
                .Query(() => assets, query => query.Match<AssetFact>().Collect())
                .Query(() => symbols, query => query.Match<SymbolFact>().Collect())
                .Query(() => closes, query => query.Match<ClosingPriceFact>().Collect())
                .Query(() => rates, query => query.Match<InterestRateFact>().Collect())
                .Query(() => dividends, query => query.Match<DividendFact>().Collect())
                .Query(() => splits, query => query.Match<SplitFact>().Collect());
            this.Then()
                .Yield(_ => AccountHistoryFold.BuildAll(
                    account,
                    institutions.Any(institution => institution.InstitutionId == account.InstitutionId && institution.Source == EventSource.Simulator),
                    lines,
                    assets,
                    symbols,
                    closes,
                    rates,
                    dividends,
                    splits));
        }
    }
}
