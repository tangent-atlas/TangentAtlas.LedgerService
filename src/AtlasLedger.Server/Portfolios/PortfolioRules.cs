// <copyright file="PortfolioRules.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Portfolios
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;

    /// <summary>
    /// The rules of the household's tree: which model governs each account, and the alerts that say when the tree, or a
    /// portfolio's model, can't be acted on.  The tree changes only when the customer changes it, so these rules don't run
    /// on price ticks.
    /// </summary>
    public static class PortfolioRules
    {
        /// <summary>
        /// The alert on a node whose place in the tree is wrong.
        /// </summary>
        public const string TreeRule = "PortfolioTree";

        /// <summary>
        /// The alert on a portfolio whose model doesn't trade yet.
        /// </summary>
        public const string NotTradingRule = "ModelNotTrading";

        /// <summary>
        /// Why a portfolio's model doesn't trade, in words.  What kind of model it is doesn't matter (founder, December 2: "a
        /// model is a model is a model"): every model trades to its weights, whoever or whatever wrote them, and a model with
        /// no weights yet has nothing to trade to, so its accounts are left as they are.  Only a cash rule the thermostat
        /// can't follow stops it: a fixed amount of cash, or a volatility target with no figure.  A model trades every brokerage account in its portfolio that isn't read-only,
        /// at whatever broker: each holds the model on its own value.
        /// </summary>
        /// <param name="portfolioId">The portfolio.</param>
        /// <param name="portfolios">The tenant's portfolios.</param>
        /// <param name="nodes">The tenant's nodes.</param>
        /// <param name="models">The tenant's models.</param>
        /// <param name="governances">Every account's governance.</param>
        /// <returns>Why not; null when it trades, or it has no model, or it isn't active.</returns>
        public static string? WhyNotTrading(Guid portfolioId, IEnumerable<PortfolioFact> portfolios, IEnumerable<NodeFact> nodes, IEnumerable<ModelFact> models, IEnumerable<Governance> governances)
        {
            ArgumentNullException.ThrowIfNull(portfolios);
            ArgumentNullException.ThrowIfNull(nodes);
            ArgumentNullException.ThrowIfNull(models);
            ArgumentNullException.ThrowIfNull(governances);
            if (portfolios.FirstOrDefault(item => item.PortfolioId == portfolioId) is not { ModelId: { } modelId }
                || nodes.FirstOrDefault(node => node.NodeId == portfolioId) is not { NodeStatus: NodeStatus.Active }
                || models.FirstOrDefault(model => model.ModelId == modelId) is not { } model)
            {
                return null;
            }

            if (!HasTradingCashRule(model))
            {
                return model.CashRule == CashRule.VolatilityTarget
                    ? $"Its model, {model.Name}, has a volatility target but no figure for it."
                    : $"Its model, {model.Name}, keeps a fixed amount in cash, which doesn't trade yet: fully invested and a volatility target do.";
            }

            return null;
        }

        /// <summary>
        /// Whether a model trades an account it governs: any model, fully invested or under a volatility target
        /// (<see cref="Orders.ThermostatRule"/>).  Every brokerage account it governs trades, each on its own value, so one model
        /// can hold accounts at several brokers (Schwab beside Play Money).
        /// </summary>
        /// <param name="governance">The account's governance.</param>
        /// <param name="model">Its model.</param>
        /// <returns>True when it trades.</returns>
        public static bool Trades(Governance governance, ModelFact model)
        {
            ArgumentNullException.ThrowIfNull(governance);
            ArgumentNullException.ThrowIfNull(model);
            return governance.ModelId == model.ModelId && Trades(model);
        }

        /// <summary>Whether a model trades: any kind, with no cash rule or a volatility target.</summary>
        /// <param name="model">The model.</param>
        /// <returns>True if it trades.</returns>
        public static bool Trades(ModelFact model)
        {
            ArgumentNullException.ThrowIfNull(model);
            return HasTradingCashRule(model);
        }

        /// <summary>The cash rules that trade: none (fully invested), and a volatility target with a figure.</summary>
        private static bool HasTradingCashRule(ModelFact model) =>
            model.CashRule == CashRule.None || (model.CashRule == CashRule.VolatilityTarget && model.VolatilityTarget is > 0m);
    }
}
