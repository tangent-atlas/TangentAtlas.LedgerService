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

    /// <summary>The official closes the Brokerage keeps.</summary>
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
    }
}
