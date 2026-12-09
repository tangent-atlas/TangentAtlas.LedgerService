// <copyright file="DerivedTables.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model.Primary;

    /// <summary>
    /// Writes what the rules derive into the model's derived tables (Position, EffectivePrice, CurrencyRate, AccountFlow,
    /// AccountDay, AccountStatistic, PortfolioDay, PortfolioStatistic, PortfolioThermostat): ephemeral, written only by the server, read through the API and client sync like any
    /// other table.  Each cycle replaces each table with what the rules hold, in the cycle's one transaction; only rows that
    /// differ are written, so unchanged rows keep their versions and nothing about them reaches the change feed.
    /// </summary>
    /// <remarks>
    /// Values are rounded to their columns' scale (money to 4 places; prices, rates and returns to 6), since a value with
    /// more places doesn't fit its column.  Rows whose account or asset isn't in the tenant are left out: the rules may hold
    /// facts from events naming one that was never declared, and the tables' references must resolve.
    /// </remarks>
    public static class DerivedTables
    {
        private const int MoneyPlaces = 4;

        private const int PricePlaces = 6;

        /// <summary>
        /// The change that makes the derived tables what the rules hold: recorded as a rule action, so it commits with the
        /// cycle's other decisions.
        /// </summary>
        /// <param name="positions">Every holding.</param>
        /// <param name="prices">Every effective price.</param>
        /// <param name="rates">Every rate.</param>
        /// <param name="flows">Every account's net contributions.</param>
        /// <param name="histories">Every account's history and statistics.</param>
        /// <param name="portfolios">Every portfolio's history and statistics.</param>
        /// <param name="thermostats">Every volatility-target model's invested share, by currency.</param>
        /// <returns>The change.</returns>
        public static Action<LedgerTransaction> Materialize(
            IReadOnlyList<PositionState> positions,
            IReadOnlyList<EffectivePrice> prices,
            IReadOnlyList<CurrencyRate> rates,
            IReadOnlyList<AccountFlow> flows,
            IReadOnlyList<AccountHistory> histories,
            IReadOnlyList<Accounting.PortfolioBooksSet> portfolios,
            IReadOnlyList<Orders.CashShareSet>? thermostats = null)
        {
            ArgumentNullException.ThrowIfNull(positions);
            ArgumentNullException.ThrowIfNull(prices);
            ArgumentNullException.ThrowIfNull(rates);
            ArgumentNullException.ThrowIfNull(flows);
            ArgumentNullException.ThrowIfNull(histories);
            ArgumentNullException.ThrowIfNull(portfolios);
            return transaction =>
            {
                var partition = transaction.Partition;
                bool HasAccount(Guid accountId) => partition.FindAccount(accountId) is not null;
                bool HasAsset(Guid assetId) => partition.FindAsset(assetId) is not null;

                transaction.ReplacePositions(positions
                    .Where(position => position.Quantity != 0m && HasAccount(position.AccountId) && HasAsset(position.AssetId))
                    .Select(position => new global::AtlasLedger.Model.Primary.Position
                    {
                        AccountId = position.AccountId,
                        AssetId = position.AssetId,
                        AssetType = position.AssetType,
                        QuoteCurrency = position.QuoteCurrency,
                        QuantityFactor = position.QuantityFactor,
                        PriceFactor = position.PriceFactor,
                        Quantity = Math.Round(position.Quantity, PricePlaces),
                        CostBasis = Round(position.CostBasis, MoneyPlaces),
                        IsOverridden = position.IsOverridden,
                        LastEffectiveTime = position.LastEffectiveTime,
                    }));
                transaction.ReplaceEffectivePrices(prices
                    .Where(price => HasAsset(price.AssetId))
                    .Select(price => new global::AtlasLedger.Model.Primary.EffectivePrice
                    {
                        AssetId = price.AssetId,
                        Price = Math.Round(price.Price, PricePlaces),
                        Currency = price.Currency,
                        AsOf = price.AsOf,
                        Source = price.Source,
                    }));
                transaction.ReplaceCurrencyRates(rates.Select(rate => new global::AtlasLedger.Model.Primary.CurrencyRate
                {
                    FromCurrency = rate.FromCurrency,
                    ToCurrency = rate.ToCurrency,
                    Rate = Math.Round(rate.Rate, PricePlaces),
                }));
                transaction.ReplaceAccountFlows(flows
                    .Where(flow => HasAccount(flow.AccountId))
                    .Select(flow => new global::AtlasLedger.Model.Primary.AccountFlow { AccountId = flow.AccountId, Currency = flow.Currency, NetContributions = Math.Round(flow.NetContributions, MoneyPlaces) }));

                var measured = histories.Where(history => HasAccount(history.AccountId)).ToArray();
                transaction.ReplaceAccountDays(measured.SelectMany(history => history.Days.Select(day => new global::AtlasLedger.Model.Primary.AccountDay
                {
                    AccountId = history.AccountId,
                    Currency = history.Currency,
                    Date = day.Date,
                    Value = Round(day.Value, MoneyPlaces),
                    Flow = Math.Round(day.Flow, MoneyPlaces),
                    Return = Round(day.Return, PricePlaces),
                    RiskFreeReturn = Round(day.RiskFreeReturn, PricePlaces),
                })));
                transaction.ReplaceAccountStatistics(measured.Select(item => new AccountStatistic
                {
                    AccountId = item.Statistics.AccountId,
                    Currency = item.Currency,
                    From = item.Statistics.From,
                    Through = item.Statistics.Through,
                    Value = Round(item.Statistics.Value, MoneyPlaces),
                    NetFlows = Math.Round(item.Statistics.NetFlows, MoneyPlaces),
                    Returns = item.Statistics.Returns,
                    TotalReturn = Round(item.Statistics.TotalReturn, PricePlaces),
                    AnnualizedReturn = Round(item.Statistics.AnnualizedReturn, PricePlaces),
                    Volatility = Round(item.Statistics.Volatility, PricePlaces),
                    SharpeRatio = Round(item.Statistics.SharpeRatio, PricePlaces),
                    MaximumDrawdown = Round(item.Statistics.MaximumDrawdown, PricePlaces),
                    IsRanked = item.Statistics.IsRanked,
                }));

                var books = portfolios.SelectMany(set => set.Books).Where(history => partition.FindPortfolio(history.PortfolioId) is not null).ToArray();
                transaction.ReplacePortfolioDays(books.SelectMany(history => history.Days.Select(day => new PortfolioDay
                {
                    PortfolioId = history.PortfolioId,
                    Currency = history.Currency,
                    Date = day.Date,
                    Value = Round(day.Value, MoneyPlaces),
                    Flow = Math.Round(day.Flow, MoneyPlaces),
                    Return = Round(day.Return, PricePlaces),
                    RiskFreeReturn = Round(day.RiskFreeReturn, PricePlaces),
                })));
                transaction.ReplacePortfolioStatistics(books.Select(history => new PortfolioStatistic
                {
                    PortfolioId = history.PortfolioId,
                    Currency = history.Currency,
                    From = history.Statistics.From,
                    Through = history.Statistics.Through,
                    Value = Round(history.Statistics.Value, MoneyPlaces),
                    NetFlows = Math.Round(history.Statistics.NetFlows, MoneyPlaces),
                    Returns = history.Statistics.Returns,
                    TotalReturn = Round(history.Statistics.TotalReturn, PricePlaces),
                    AnnualizedReturn = Round(history.Statistics.AnnualizedReturn, PricePlaces),
                    Volatility = Round(history.Statistics.Volatility, PricePlaces),
                    SharpeRatio = Round(history.Statistics.SharpeRatio, PricePlaces),
                    MaximumDrawdown = Round(history.Statistics.MaximumDrawdown, PricePlaces),
                    IsRanked = history.Statistics.IsRanked,
                }));

                // Each thermostat as the rules last measured it: what the website says about the portfolio's risk setting.
                transaction.ReplacePortfolioThermostats((thermostats ?? [])
                    .Where(set => partition.FindPortfolio(set.PortfolioId) is not null)
                    .SelectMany(set => set.Shares.Select(pair => new PortfolioThermostat
                    {
                        PortfolioId = set.PortfolioId,
                        Currency = pair.Key,
                        InvestedShare = Round(pair.Value.Share, PricePlaces),
                        Volatility = Round(pair.Value.Volatility, PricePlaces),
                        ReserveVolatility = Round(pair.Value.ReserveVolatility, PricePlaces),
                        Correlation = Round(pair.Value.Correlation, PricePlaces),
                        Through = pair.Value.Through,
                        Reason = pair.Value.Reason is { Length: > 256 } reason ? reason[..256] : pair.Value.Reason,
                    })));
            };
        }

        private static decimal? Round(decimal? value, int places) => value is { } number ? Math.Round(number, places) : null;
    }
}
