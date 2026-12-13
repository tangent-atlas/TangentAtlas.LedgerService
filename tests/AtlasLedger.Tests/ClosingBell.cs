// <copyright file="ClosingBell.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.Extensions.Hosting;
    using TangentAtlas.PlayMoney;

    /// <summary>
    /// Closes the Brokerage's day every tenth of a second, for as long as the server runs, so a market-on-close order fills as
    /// soon as it is placed: for tests about what the ledger does with its fills, not about when they come.
    /// </summary>
    /// <param name="book">The Brokerage's books.</param>
    internal sealed class ClosingBell(PlayMoneyBook book) : BackgroundService
    {
        /// <inheritdoc/>
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
            try
            {
                while (await timer.WaitForNextTickAsync(stoppingToken))
                {
                    book.CloseTheDay();
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
            }
        }
    }
}
