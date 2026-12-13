// <copyright file="TradingClock.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Server.Switches;
    using Microsoft.Extensions.Hosting;

    /// <summary>
    /// Wakes every tenant's rules at each broker's run and cutoff (<see cref="TradingSchedule"/>), and when the trading switch
    /// turns: the window is a clock fact, and the run is taken only in a cycle.  No job: the run is the moment its facts hold.
    /// </summary>
    internal sealed class TradingClock : BackgroundService
    {
        private readonly RulesWakeups wakeups;

        private readonly ServiceSwitch trading;

        private readonly TimeProvider time;

        private readonly TradingSchedule schedule;

        public TradingClock(RulesWakeups wakeups, ServiceSwitchboard switchboard, TradingSchedule schedule, TimeProvider time)
        {
            this.schedule = schedule;
            this.wakeups = wakeups;
            this.trading = switchboard[ServiceSwitchboard.Trading];
            this.time = time;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            try
            {
                while (!stoppingToken.IsCancellationRequested)
                {
                    var now = this.time.GetUtcNow();
                    var wait = this.schedule.NextChange(now) - now + TimeSpan.FromSeconds(1);
                    using var linked = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                    await Task.WhenAny(this.trading.WaitForChangeAsync(linked.Token), Task.Delay(wait, this.time, linked.Token)).ConfigureAwait(false);
                    await linked.CancelAsync().ConfigureAwait(false);
                    stoppingToken.ThrowIfCancellationRequested();
                    this.wakeups.WakeAll();
                }
            }
            catch (OperationCanceledException)
            {
            }
        }
    }
}
