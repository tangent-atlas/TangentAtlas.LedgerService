// <copyright file="Rebalancing.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Orders
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Holdings;
    using EffectivePrice = AtlasLedger.Server.Holdings.EffectivePrice;

    /// <summary>
    /// The arithmetic of a rebalance, as plain functions: the rule calls them, the tests call them directly.
    /// </summary>
    /// <remarks>
    /// The published rule (<c>model-rules.md</c>).  A model is a list of (security, fraction), not assumed long-only or
    /// to add up to one.  For each currency the model names a security in, the pool is everything the portfolio's accounts
    /// hold in that currency, read-only accounts included, at the latest prices.  Each security's target is its fraction of
    /// the pool in whole units, rounded down; a security in that currency the model doesn't name has a target of none.  The
    /// order is the target less everything held and what open orders will still bring or take; an order smaller than the
    /// band (a fraction of the pool) is skipped.  The portfolio's primary broker trades (<see cref="PrimaryBrokerOf"/>, founder,
    /// December 2): each currency it holds is traded there (<see cref="TradingAccountFor"/>); every other account is counted,
    /// never traded.  What it can't do (sell more than it holds, buy more than its cash) is
    /// flagged, and the rest is traded.  Exchange rates never enter it.  A currency the model names nothing in is left
    /// alone.  A currency waits until every security it may trade has a current price (the market's, today).  A personal index
    /// names a reserve asset (rule 3a): in its currency, whatever the stocks' whole shares don't take is held in it, in whole
    /// shares, rather than in cash.
    /// </remarks>
    public static class Rebalancing
    {
        private static readonly TimeZoneInfo Exchange = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

        private static readonly IReadOnlyDictionary<(string From, string To), decimal> NoRates = new Dictionary<(string From, string To), decimal>();

        /// <summary>
        /// The trading day a time falls on, in New York.
        /// </summary>
        /// <param name="time">The time.</param>
        /// <returns>The day.</returns>
        public static DateOnly TradingDay(DateTimeOffset time) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time, Exchange).DateTime);

        /// <summary>
        /// When a trading day starts, as a time: midnight in New York.
        /// </summary>
        /// <param name="day">The day.</param>
        /// <returns>The time.</returns>
        public static DateTimeOffset StartOf(DateOnly day)
        {
            var midnight = day.ToDateTime(TimeOnly.MinValue);
            return new DateTimeOffset(midnight, Exchange.GetUtcOffset(midnight));
        }

        /// <summary>
        /// A model's weighted lines (<c>model-lines-design.md</c>): every line with a weight, a currency's line included (its
        /// weight is that currency's minimum, applied by <see cref="Plan"/>).  A line with no weight is not here: see
        /// <see cref="UnweightedOf"/>.
        /// </summary>
        /// <param name="weights">Weights of any models.</param>
        /// <param name="modelId">The model.</param>
        /// <returns>Each security's fraction of its currency's pool; empty for a model with no weights.</returns>
        public static IReadOnlyDictionary<Guid, decimal> WeightsOf(IEnumerable<WeightFact> weights, Guid modelId)
        {
            ArgumentNullException.ThrowIfNull(weights);
            return weights.Where(weight => weight.ModelId == modelId && weight.Fraction is not null).ToDictionary(weight => weight.AssetId, weight => weight.Fraction!.Value);
        }

        /// <summary>
        /// A model's lines with no weight yet (founder, November 27: "Add" puts a security in the model with no weight): in the
        /// model, so their currency is one it manages, but neither bought nor sold; what is held of them is left as it is.
        /// </summary>
        /// <param name="weights">Weights of any models.</param>
        /// <param name="modelId">The model.</param>
        /// <returns>The assets.</returns>
        public static IReadOnlySet<Guid> UnweightedOf(IEnumerable<WeightFact> weights, Guid modelId)
        {
            ArgumentNullException.ThrowIfNull(weights);
            return weights.Where(weight => weight.ModelId == modelId && weight.Fraction is null).Select(weight => weight.AssetId).ToHashSet();
        }

        /// <summary>
        /// The minimum a model keeps in each currency: the weight on that currency's own line (founder, November 27: "keep
        /// this minimum weight, but put all the extra cash" there).  A currency line with no weight is the plain remainder.
        /// </summary>
        /// <param name="weights">The model's weighted lines (<see cref="WeightsOf"/>).</param>
        /// <param name="assets">The tenant's assets.</param>
        /// <returns>Each currency's minimum, as a fraction of its pool.</returns>
        public static IReadOnlyDictionary<string, decimal> MinimumsOf(IReadOnlyDictionary<Guid, decimal> weights, IReadOnlyDictionary<Guid, AssetFact> assets)
        {
            ArgumentNullException.ThrowIfNull(weights);
            ArgumentNullException.ThrowIfNull(assets);
            return weights
                .Where(pair => assets.TryGetValue(pair.Key, out var asset) && asset.AssetType == AssetType.Cash && pair.Value > 0m)
                .GroupBy(pair => assets[pair.Key].QuoteCurrency, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => Math.Min(1m, group.Max(pair => pair.Value)), StringComparer.Ordinal);
        }

        /// <summary>
        /// A model's weights with its restricted securities set to zero (the restriction rules, founder, November 27): a
        /// restricted security is never bought, whatever is held of it is sold, and its weight is left to cash, not spread over
        /// the others.  A security is restricted when any of its symbols is, in any currency (USD|AAPL and PMD|AAPL alike).
        /// Its line stays at zero rather than going, so its currency is still one the model names and what is held of it is
        /// sold.
        /// </summary>
        /// <param name="weights">The model's weights, by asset.</param>
        /// <param name="restricted">The restricted symbols, as "Scheme|Code".</param>
        /// <param name="symbols">Each asset's symbols.</param>
        /// <returns>The weights to trade to.</returns>
        public static IReadOnlyDictionary<Guid, decimal> WithoutRestricted(IReadOnlyDictionary<Guid, decimal> weights, IReadOnlySet<string>? restricted, ILookup<Guid, (string Scheme, string Code)> symbols)
        {
            ArgumentNullException.ThrowIfNull(weights);
            ArgumentNullException.ThrowIfNull(symbols);
            if (restricted is not { Count: > 0 })
            {
                return weights;
            }

            return weights.ToDictionary(
                pair => pair.Key,
                pair => symbols[pair.Key].Any(symbol => restricted.Contains(RestrictionKey(symbol.Scheme, symbol.Code))) ? 0m : pair.Value);
        }

        /// <summary>
        /// A personal index's reserve asset, checked (founder, December 7): it must not be restricted, and it must be one the
        /// trading broker offers, its settlement asset or one of its listings.  When it isn't, its currency isn't traded.
        /// </summary>
        /// <param name="reserveAssetId">The reserve asset the index names.</param>
        /// <param name="restricted">The restricted symbols, as "Scheme|Code".</param>
        /// <param name="symbols">Each asset's symbols.</param>
        /// <param name="broker">The trading broker: its name, its settlement asset and the securities it offers; null when
        /// there is none yet (the rebalance flags that on its own).</param>
        /// <param name="names">What to call a security (its ticker).</param>
        /// <returns>The reserve asset, with why it can't be used if it can't.</returns>
        public static ReserveAsset ReserveOf(
            Guid reserveAssetId,
            IReadOnlySet<string>? restricted,
            ILookup<Guid, (string Scheme, string Code)> symbols,
            (string Name, Guid SettlementAssetId, IReadOnlySet<Guid> Listings)? broker,
            IReadOnlyDictionary<Guid, string> names)
        {
            ArgumentNullException.ThrowIfNull(symbols);
            ArgumentNullException.ThrowIfNull(names);
            var name = names.GetValueOrDefault(reserveAssetId) ?? symbols[reserveAssetId].Select(symbol => symbol.Code).FirstOrDefault() ?? reserveAssetId.ToString();
            if (restricted is { Count: > 0 } && symbols[reserveAssetId].Any(symbol => restricted.Contains(RestrictionKey(symbol.Scheme, symbol.Code))))
            {
                return new ReserveAsset(reserveAssetId, $"{name}: the reserve asset is on the restricted list, so nothing is traded; choose another reserve asset.");
            }

            if (broker is { } trading && reserveAssetId != trading.SettlementAssetId && !trading.Listings.Contains(reserveAssetId))
            {
                return new ReserveAsset(reserveAssetId, $"{name}: {trading.Name} doesn't offer the reserve asset, so nothing is traded; choose one it offers.");
            }

            return new ReserveAsset(reserveAssetId);
        }

        /// <summary>
        /// The key a restriction and a symbol are matched on: the scheme and the code, upper case; never the currency.
        /// </summary>
        /// <param name="scheme">The scheme (Ticker, Currency).</param>
        /// <param name="code">The code.</param>
        /// <returns>The key.</returns>
        public static string RestrictionKey(string scheme, string code)
        {
            ArgumentNullException.ThrowIfNull(scheme);
            ArgumentNullException.ThrowIfNull(code);
            return $"{scheme}|{code.Trim().ToUpperInvariant()}";
        }

        /// <summary>
        /// A model's weights scaled to the share it invests: what they don't add up to stays in cash.
        /// </summary>
        /// <param name="weights">The weights of what is invested, adding up to one (or less).</param>
        /// <param name="share">The share invested, from zero to one.</param>
        /// <returns>Each security's fraction of its currency's pool.</returns>
        public static IReadOnlyDictionary<Guid, decimal> Scale(IReadOnlyDictionary<Guid, decimal> weights, decimal share)
        {
            ArgumentNullException.ThrowIfNull(weights);
            var bounded = Math.Clamp(share, 0m, 1m);
            return weights.ToDictionary(pair => pair.Key, pair => Math.Round(pair.Value * bounded, 6, MidpointRounding.ToZero));
        }

        /// <summary>
        /// What a portfolio's model calls for now (<c>model-rules.md</c>).
        /// </summary>
        /// <param name="pool">The accounts the model governs.</param>
        /// <param name="weights">The model's weights, by security.</param>
        /// <param name="shares">The thermostat's invested share in each currency, for a model with a volatility target (a
        /// currency without one waits); null for a model without one.</param>
        /// <param name="positions">The members' positions.</param>
        /// <param name="assets">The tenant's assets.</param>
        /// <param name="prices">The latest prices, by asset.</param>
        /// <param name="names">What to call a security in a flag (its ticker).</param>
        /// <param name="open">What working orders will still bring into each account (positive) or take out (negative), by
        /// asset (<see cref="OpenQuantities"/>): it counts as held.  An account missing here has none.</param>
        /// <param name="band">The smallest trade worth making, as a fraction of the pool.</param>
        /// <param name="notBefore">The start of the trading day: a security that may be traded needs a market price since.</param>
        /// <param name="unweighted">The model's lines with no weight (<see cref="UnweightedOf"/>): left as they are.</param>
        /// <param name="reserve">A personal index's reserve asset, and why it can't be used, if it can't (it is restricted, or
        /// the trading broker doesn't offer it): then its currency isn't traded, and is flagged.  Null for none (the remainder
        /// is cash).</param>
        /// <returns>The plan.</returns>
        public static PoolPlan Plan(
            ModelPool pool,
            IReadOnlyDictionary<Guid, decimal> weights,
            IReadOnlyDictionary<string, decimal?>? shares,
            IEnumerable<PositionState> positions,
            IReadOnlyDictionary<Guid, AssetFact> assets,
            IReadOnlyDictionary<Guid, EffectivePrice> prices,
            IReadOnlyDictionary<Guid, string> names,
            IReadOnlyDictionary<Guid, IReadOnlyDictionary<Guid, decimal>> open,
            decimal band,
            DateTimeOffset notBefore,
            IReadOnlySet<Guid>? unweighted = null,
            ReserveAsset? reserve = null)
        {
            ArgumentNullException.ThrowIfNull(pool);
            ArgumentNullException.ThrowIfNull(weights);
            ArgumentNullException.ThrowIfNull(positions);
            ArgumentNullException.ThrowIfNull(assets);
            ArgumentNullException.ThrowIfNull(prices);
            ArgumentNullException.ThrowIfNull(names);
            ArgumentNullException.ThrowIfNull(open);
            var members = pool.Members.ToHashSet();
            var tradable = pool.Tradable.Where(members.Contains).Order().ToArray();
            var held = positions.Where(position => members.Contains(position.AccountId) && position.Quantity != 0m).ToArray();
            IReadOnlyDictionary<Guid, IReadOnlyDictionary<Guid, decimal>> working = tradable.ToDictionary(
                accountId => accountId,
                accountId => open.GetValueOrDefault(accountId) ?? new Dictionary<Guid, decimal>());
            var trades = tradable.ToDictionary(accountId => accountId, _ => new List<PlannedTrade>());
            var waiting = false;
            var flags = new List<string>();

            // Each currency the model has a line in (a security, a line with no weight, or the currency's own line) is its own
            // pool; any other currency is left alone.  A currency's own line is its remainder: its weight, if any, a minimum.
            unweighted ??= new HashSet<Guid>();
            var minimums = MinimumsOf(weights, assets);

            // A reserve asset that is cash is the plain remainder; one that is a security holds it, and its currency is one
            // the model manages even with no stocks in it.
            var reserveAsset = reserve is { } named && assets.TryGetValue(named.AssetId, out var reserveFact) && reserveFact.AssetType != AssetType.Cash ? reserveFact : null;
            var currencies = weights.Keys.Concat(unweighted)
                .Concat(reserveAsset is null ? [] : [reserveAsset.AssetId])
                .Where(assets.ContainsKey)
                .Select(assetId => assets[assetId].QuoteCurrency)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal);
            foreach (var currency in currencies)
            {
                var reserveId = reserveAsset is not null && string.Equals(reserveAsset.QuoteCurrency, currency, StringComparison.Ordinal) ? reserveAsset.AssetId : (Guid?)null;
                if (reserveId is not null && reserve!.Problem is { } reserveProblem)
                {
                    flags.Add(reserveProblem);
                    continue;
                }

                var fractions = weights
                    .Where(pair => pair.Key != reserveId && assets.TryGetValue(pair.Key, out var asset) && asset.AssetType != AssetType.Cash && string.Equals(asset.QuoteCurrency, currency, StringComparison.Ordinal))
                    .ToDictionary(pair => pair.Key, pair => pair.Value);

                if (shares is not null)
                {
                    if (shares.GetValueOrDefault(currency) is not { } share)
                    {
                        waiting = true;
                        continue;
                    }

                    fractions = Scale(fractions, share).ToDictionary(pair => pair.Key, pair => pair.Value);
                }

                if (PlanCurrency(currency, fractions, TradingAccountFor(currency, tradable, held, pool.PrimaryAccountId), held, assets, prices, names, working, band, notBefore, unweighted, minimums.GetValueOrDefault(currency), reserveId) is not { } planned)
                {
                    waiting = true;
                    continue;
                }

                foreach (var (accountId, trade) in planned.Trades)
                {
                    trades[accountId].Add(trade);
                }

                flags.AddRange(planned.Flags);
            }

            return new PoolPlan(
                pool.PortfolioId,
                pool.ModelId,
                tradable.Select(accountId => new ProposedAllocations(accountId, pool.ModelId, trades[accountId].OrderBy(trade => trade.AssetId).ToArray(), waiting)).ToArray(),
                flags);
        }

        /// <summary>
        /// What working orders will still bring into an account (positive) or take out (negative), by asset.
        /// </summary>
        /// <param name="accountId">The account.</param>
        /// <param name="orders">The tenant's orders.</param>
        /// <returns>The quantities.</returns>
        public static IReadOnlyDictionary<Guid, decimal> OpenQuantities(Guid accountId, IEnumerable<OrderState> orders)
        {
            ArgumentNullException.ThrowIfNull(orders);
            return orders
                .Where(order => order.IsWorking)
                .SelectMany(order => order.Legs)
                .SelectMany(leg => leg.Allocations
                    .Where(allocation => allocation.AccountId == accountId)
                    .Select(allocation => (leg.AssetId, Quantity: leg.Side == OrderSide.Buy ? allocation.Remaining : -allocation.Remaining)))
                .GroupBy(item => item.AssetId)
                .ToDictionary(group => group.Key, group => group.Sum(item => item.Quantity));
        }

        /// <summary>
        /// The portfolio's primary broker (founder, December 2): the brokerage account the model trades through.  The one the
        /// portfolio names, when it is one of the tradable accounts; otherwise the only tradable account, when there is just
        /// one; otherwise none, until the person chooses.
        /// </summary>
        /// <param name="tradable">The tradable accounts the model governs.</param>
        /// <param name="primaryAccountId">The portfolio's primary brokerage account, if it names one.</param>
        /// <returns>The account, or none.</returns>
        public static Guid? PrimaryBrokerOf(IReadOnlyList<Guid> tradable, Guid? primaryAccountId)
        {
            ArgumentNullException.ThrowIfNull(tradable);
            return primaryAccountId is { } primary && tradable.Contains(primary) ? primary : tradable.Count == 1 ? tradable[0] : null;
        }

        /// <summary>
        /// The one account that trades a currency (<c>model-rules.md</c> rule 4, founder, December 2): the primary broker
        /// (<see cref="PrimaryBrokerOf"/>), when it holds anything in the currency.  Every other account is left alone: a
        /// currency the primary holds nothing in is not traded.  The single place a security's account is decided.
        /// </summary>
        /// <param name="currency">The currency.</param>
        /// <param name="tradable">The tradable accounts the model governs, in order of ID.</param>
        /// <param name="held">What the model's accounts hold.</param>
        /// <param name="primaryAccountId">The portfolio's primary brokerage account, if it names one.</param>
        /// <returns>The account; or none, with why not.</returns>
        public static (Guid? AccountId, string? Problem) TradingAccountFor(string currency, IReadOnlyList<Guid> tradable, IEnumerable<PositionState> held, Guid? primaryAccountId)
        {
            ArgumentNullException.ThrowIfNull(tradable);
            ArgumentNullException.ThrowIfNull(held);
            if (PrimaryBrokerOf(tradable, primaryAccountId) is not { } primary)
            {
                return tradable.Count > 1
                    ? (null, $"{currency}: the portfolio has more than one brokerage account; choose its primary broker to trade {currency}.")
                    : (null, $"{currency}: no brokerage account to trade {currency}.");
            }

            return held.Any(position => position.AccountId == primary && position.Quantity != 0m && string.Equals(position.QuoteCurrency, currency, StringComparison.Ordinal))
                ? (primary, null)
                : (null, $"{currency}: the primary broker holds no {currency}, so the model's {currency} securities aren't traded.");
        }

        /// <summary>One currency's pool: its trades by account and its flags, or null while it waits for a price.</summary>
        private static (IReadOnlyList<(Guid AccountId, PlannedTrade Trade)> Trades, IReadOnlyList<string> Flags)? PlanCurrency(
            string currency,
            IReadOnlyDictionary<Guid, decimal> fractions,
            (Guid? AccountId, string? Problem) trading,
            IReadOnlyList<PositionState> held,
            IReadOnlyDictionary<Guid, AssetFact> assets,
            IReadOnlyDictionary<Guid, EffectivePrice> prices,
            IReadOnlyDictionary<Guid, string> names,
            IReadOnlyDictionary<Guid, IReadOnlyDictionary<Guid, decimal>> open,
            decimal band,
            DateTimeOffset notBefore,
            IReadOnlySet<Guid> unweighted,
            decimal cashMinimum,
            Guid? reserveId)
        {
            var inCurrency = held.Where(position => string.Equals(position.QuoteCurrency, currency, StringComparison.Ordinal)).ToArray();

            // Not traded here (no primary broker, or one holding none of the currency): flagged when something is held in it,
            // and never waiting for a price.
            if (trading.AccountId is not { } accountId)
            {
                return inCurrency.Length > 0 && trading.Problem is { } problem
                    ? (Array.Empty<(Guid, PlannedTrade)>(), [problem])
                    : (Array.Empty<(Guid, PlannedTrade)>(), Array.Empty<string>());
            }

            // The pool: everything held in the currency, at the latest prices (a holding not traded at its last known price).
            var pool = 0m;
            foreach (var position in inCurrency)
            {
                if (HoldingFold.MarketValue(position, prices.GetValueOrDefault(position.AssetId), NoRates, currency) is not { } value)
                {
                    return null;
                }

                pool += value;
            }

            if (pool <= 0m)
            {
                return (Array.Empty<(Guid, PlannedTrade)>(), Array.Empty<string>());
            }

            // The securities: those it names in the currency, and every other security held in it (a target of none); not the
            // lines with no weight, which are left as they are.
            var securities = fractions.Keys
                .Concat(reserveId is { } reserveAssetId ? [reserveAssetId] : [])
                .Concat(inCurrency.Where(position => position.AssetType != AssetType.Cash).Select(position => position.AssetId))
                .Distinct()
                .Where(assetId => assets.TryGetValue(assetId, out var asset) && asset.AssetType != AssetType.Cash && !unweighted.Contains(assetId))
                .Order()
                .ToArray();

            // The currency's minimum: the weighted lines together may take at most what the minimum and the lines left as
            // they are leave; above that, each is scaled down in proportion.
            if (cashMinimum > 0m)
            {
                var leftAsIs = 0m;
                foreach (var position in inCurrency.Where(position => unweighted.Contains(position.AssetId)))
                {
                    leftAsIs += HoldingFold.MarketValue(position, prices.GetValueOrDefault(position.AssetId), NoRates, currency) ?? 0m;
                }

                var room = Math.Max(0m, 1m - cashMinimum - (leftAsIs / pool));
                var total = fractions.Values.Sum();
                if (total > room)
                {
                    fractions = total <= 0m
                        ? fractions
                        : fractions.ToDictionary(pair => pair.Key, pair => Math.Round(pair.Value * room / total, 6, MidpointRounding.ToZero));
                }
            }

            var units = new Dictionary<Guid, decimal>();
            foreach (var assetId in securities)
            {
                // A security that may be traded (named, or held by the trading account) needs today's market price.
                var mayTrade = fractions.ContainsKey(assetId) || assetId == reserveId || inCurrency.Any(position => position.AssetId == assetId && position.AccountId == accountId);
                var asset = assets[assetId];
                if (prices.GetValueOrDefault(assetId) is not { } price || (mayTrade && !IsCurrent(price, notBefore)))
                {
                    return null;
                }

                var unit = price.Price * asset.QuantityFactor * asset.PriceFactor;
                if (unit <= 0m)
                {
                    return null;
                }

                units[assetId] = unit;
            }

            // Each security's target in whole units: its fraction of the pool, rounded down.  The reserve asset's is whatever
            // the others' targets, the currency's minimum and the lines left as they are leave of the pool, in whole units.
            var targets = securities.Where(assetId => assetId != reserveId).ToDictionary(assetId => assetId, assetId => Math.Floor(pool * fractions.GetValueOrDefault(assetId) / units[assetId]));
            if (reserveId is { } reserveHolding)
            {
                var kept = 0m;
                foreach (var position in inCurrency.Where(position => unweighted.Contains(position.AssetId)))
                {
                    kept += HoldingFold.MarketValue(position, prices.GetValueOrDefault(position.AssetId), NoRates, currency) ?? 0m;
                }

                var left = (pool * (1m - cashMinimum)) - kept - targets.Sum(pair => pair.Value * units[pair.Key]);
                targets[reserveHolding] = Math.Floor(Math.Max(0m, left) / units[reserveHolding]);
            }

            var minimum = band * pool;
            var trades = new List<(Guid AccountId, PlannedTrade Trade)>();
            var flags = new List<string>();
            var working = open.GetValueOrDefault(accountId) ?? new Dictionary<Guid, decimal>();
            var cashIds = assets.Values.Where(asset => asset.AssetType == AssetType.Cash && string.Equals(asset.QuoteCurrency, currency, StringComparison.Ordinal)).Select(asset => asset.AssetId).ToHashSet();

            // The trading account's cash, less what its working buys will still pay for.
            var cash = inCurrency.Where(position => position.AccountId == accountId && cashIds.Contains(position.AssetId)).Sum(position => position.Quantity)
                - working.Where(pair => pair.Value > 0m && units.ContainsKey(pair.Key)).Sum(pair => pair.Value * units[pair.Key]);
            var buys = new List<(Guid AssetId, decimal Quantity)>();
            string NameOf(Guid assetId) => $"{currency}|{names.GetValueOrDefault(assetId) ?? assetId.ToString()}";

            foreach (var assetId in securities)
            {
                var unit = units[assetId];
                var holding = inCurrency.Where(position => position.AssetId == assetId).Sum(position => position.Quantity) + working.GetValueOrDefault(assetId);
                var target = targets[assetId];
                var order = target - holding;
                if (order == 0m || Math.Abs(order) * unit < minimum)
                {
                    continue;
                }

                if (order > 0m)
                {
                    buys.Add((assetId, order));
                    continue;
                }

                // A sale: only what the trading account holds (less what it is already selling); the rest is out of reach.
                var sellable = Math.Max(0m, inCurrency.Where(position => position.AccountId == accountId && position.AssetId == assetId).Sum(position => position.Quantity) + Math.Min(0m, working.GetValueOrDefault(assetId)));
                var sold = Math.Min(-order, sellable);
                if (sold > 0m)
                {
                    trades.Add((accountId, new PlannedTrade(assetId, OrderSide.Sell, sold)));
                    cash += sold * unit;
                }

                if (-order - sold > 0m && (-order - sold) * unit >= minimum)
                {
                    flags.Add($"{NameOf(assetId)}: accounts that aren't traded hold more than its target, and the trading account can't sell enough to reach it.");
                }
            }

            // The buys: if the trading account hasn't the cash for all of them, each is cut back in proportion.
            var needed = buys.Sum(buy => buy.Quantity * units[buy.AssetId]);
            var scale = needed > Math.Max(0m, cash) ? Math.Max(0m, cash) / needed : 1m;
            var bought = 0m;
            foreach (var (assetId, quantity) in buys)
            {
                var unit = units[assetId];
                var shares = Math.Min(Math.Floor(quantity * scale), Math.Floor(Math.Max(0m, cash) / unit));
                if (shares > 0m)
                {
                    trades.Add((accountId, new PlannedTrade(assetId, OrderSide.Buy, shares)));
                    cash -= shares * unit;
                    bought += shares * unit;
                }
            }

            if (needed - bought >= minimum && needed - bought > 0m)
            {
                flags.Add($"{currency}: the trading account hasn't the cash to reach every target.");
            }

            return (trades, flags);
        }

        private static bool IsCurrent(EffectivePrice price, DateTimeOffset notBefore) =>
            price.Source == PriceSource.Market && price.AsOf >= notBefore;
    }
}
