// <copyright file="IPlayMoneyHistory.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Service.Market
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using TangentAtlas.PlayMoney.Service.Storage;

    /// <summary>The real closes the Brokerage keeps: to seed the made-up prices and to size their steps.</summary>
    public interface IPlayMoneyHistory
    {
        /// <summary>Gets the last day with closes, if any.</summary>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The day.</returns>
        Task<DateOnly?> GetLastDayAsync(CancellationToken cancellationToken);

        /// <summary>Saves closes.</summary>
        /// <param name="closes">The closes.</param>
        /// <param name="cancellationToken">Cancels the save.</param>
        /// <returns>A task that completes when they are durable.</returns>
        Task SaveClosesAsync(IEnumerable<DailyCloseRow> closes, CancellationToken cancellationToken);

        /// <summary>
        /// Gets each security's daily volatility: the standard deviation of its daily log returns since a day, leaving out returns
        /// of 40% or more (splits, mostly).  Securities with fewer than 20 returns are left out.
        /// </summary>
        /// <param name="since">The first day.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The volatilities, by security.</returns>
        Task<IReadOnlyDictionary<string, double>> GetDailyVolatilitiesAsync(DateOnly since, CancellationToken cancellationToken);

        /// <summary>
        /// Gets each security's average daily dollar volume (its close times its volume) since a day, over the days whose volume
        /// is kept; securities with none are left out.
        /// </summary>
        /// <param name="since">The first day.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The dollar volumes, by security.</returns>
        Task<IReadOnlyDictionary<string, double>> GetDollarVolumesAsync(DateOnly since, CancellationToken cancellationToken);
    }
}
