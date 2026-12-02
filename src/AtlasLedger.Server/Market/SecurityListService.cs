// <copyright file="SecurityListService.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System;
    using System.Net.Http;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.Extensions.Hosting;
    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Options;

    /// <summary>
    /// Loads the US list at startup and once a day after, from the vendor (EODHD), into the server's <see cref="SecurityList"/>.
    /// A failure keeps the list it has and tries again in an hour; with no vendor token it says so once and loads nothing.
    /// </summary>
    public sealed partial class SecurityListService : BackgroundService
    {
        private static readonly TimeSpan Daily = TimeSpan.FromHours(24);

        private static readonly TimeSpan AfterFailure = TimeSpan.FromHours(1);

        private readonly ISecurityListSource source;

        private readonly SecurityList list;

        private readonly MarketHistoryOptions options;

        private readonly TimeProvider timeProvider;

        private readonly ILogger<SecurityListService> logger;

        /// <summary>
        /// Initializes a new instance of the <see cref="SecurityListService"/> class.
        /// </summary>
        /// <param name="source">Where the list comes from.</param>
        /// <param name="list">The server's list.</param>
        /// <param name="options">The vendor's token (the market history's).</param>
        /// <param name="timeProvider">The clock.</param>
        /// <param name="logger">The log.</param>
        public SecurityListService(ISecurityListSource source, SecurityList list, IOptions<MarketHistoryOptions> options, TimeProvider timeProvider, ILogger<SecurityListService> logger)
        {
            ArgumentNullException.ThrowIfNull(options);
            this.source = source;
            this.list = list;
            this.options = options.Value;
            this.timeProvider = timeProvider;
            this.logger = logger;
        }

        /// <summary>
        /// Loads the list once.
        /// </summary>
        /// <param name="cancellationToken">Cancels it.</param>
        /// <returns>Whether it loaded.</returns>
        public async Task<bool> LoadAsync(CancellationToken cancellationToken)
        {
            try
            {
                var securities = await this.source.GetUsAsync(cancellationToken).ConfigureAwait(false);
                this.list.Replace(securities, this.timeProvider.GetUtcNow());
                this.LogLoaded(securities.Count);
                return true;
            }
            catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or TaskCanceledException or System.Text.Json.JsonException && !cancellationToken.IsCancellationRequested)
            {
                this.LogFailed(exception.Message, this.list.Count);
                return false;
            }
        }

        /// <inheritdoc/>
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (string.IsNullOrEmpty(this.options.EodhdApiToken))
            {
                this.LogNoToken();
                return;
            }

            while (!stoppingToken.IsCancellationRequested)
            {
                var loaded = await this.LoadAsync(stoppingToken).ConfigureAwait(false);
                try
                {
                    await Task.Delay(loaded ? Daily : AfterFailure, this.timeProvider, stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }

        [LoggerMessage(Level = LogLevel.Information, Message = "Security list: loaded {Count} US securities.")]
        private partial void LogLoaded(int count);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Security list: loading failed ({Reason}); keeping the {Count} it has, trying again in an hour.")]
        private partial void LogFailed(string reason, int count);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Security list: MarketHistory:EodhdApiToken is not set; the search offers only each household's own securities.")]
        private partial void LogNoToken();
    }
}
