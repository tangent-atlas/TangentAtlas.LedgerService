// <copyright file="AccountFlowRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// An account's net contributions: its deposits less its withdrawals, from the posted lines grouped by account, in the
    /// currency it is measured in (the currency of the cash paid in; deposits in other currencies at a rate of 1 or 0).
    /// </summary>
    [Name("Holdings.AccountFlow")]
    public sealed class AccountFlowRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            IGrouping<Guid, PostedLine> lines = default!;
            IEnumerable<AssetFact> assets = default!;

            this.When()
                .Query(() => lines, query => query
                    .Match<PostedLines>()
                    .SelectMany(posted => posted.Lines)
                    .Where(item => item.Kind == EventType.CashMovement)
                    .GroupBy(item => item.AccountId))
                .Query(() => assets, query => query.Match<AssetFact>(asset => asset.AssetType == AssetType.Cash).Collect());
            this.Then()
                .Yield(_ => Flow(lines.Key, lines, assets));
        }

        private static AccountFlowSet Flow(Guid accountId, IEnumerable<PostedLine> lines, IEnumerable<AssetFact> assets)
        {
            var byId = assets.ToDictionary(asset => asset.AssetId);
            return new AccountFlowSet(
                accountId,
                lines
                    .Where(line => byId.ContainsKey(line.AssetId))
                    .GroupBy(line => byId[line.AssetId].QuoteCurrency, StringComparer.Ordinal)
                    .OrderBy(group => group.Key, StringComparer.Ordinal)
                    .Select(group => new AccountFlow(accountId, group.Sum(line => line.Amount ?? 0m), group.Key))
                    .ToArray());
        }
    }
}
