// <copyright file="UnknownAssetRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Events
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Holdings;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// An account-activity event naming an asset the tenant doesn't have is a problem.
    /// </summary>
    [Name("Events.UnknownAsset")]
    public sealed class UnknownAssetRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            AccountActivityEvent activity = default!;
            IEnumerable<AssetFact> assets = default!;
            this.When()
                .Match(() => activity)
                .Query(() => assets, query => query
                    .Match<AssetFact>(asset => activity.Items.Any(item => item.AssetId == asset.AssetId))
                    .Collect())
                .Having(() => activity.Items.Select(item => item.AssetId).Distinct().Count() > assets.Count());
            this.Then()
                .Yield(_ => new EventProblem(
                    activity.EventId,
                    $"Asset {activity.Items.Select(item => item.AssetId).First(id => !assets.Any(asset => asset.AssetId == id))} doesn't exist."));
        }
    }
}
