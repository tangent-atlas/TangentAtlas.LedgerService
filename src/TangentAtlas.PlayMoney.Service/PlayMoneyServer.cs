// <copyright file="PlayMoneyServer.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Service
{
    using System;
    using System.Net.Http;
    using System.Reflection;
    using Microsoft.AspNetCore.Builder;
    using Microsoft.Extensions.Configuration;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.DependencyInjection.Extensions;
    using Microsoft.Extensions.Hosting;
    using Microsoft.Extensions.Logging;
    using TangentAtlas.PlayMoney;
    using TangentAtlas.PlayMoney.Service.Market;
    using TangentAtlas.PlayMoney.Service.Storage;
    using TangentAtlas.PlayMoney.Storage;

    /// <summary>
    /// Builds the Play Money Brokerage's web application: its books, its API, and (when configured) its database and price
    /// engine.  A test builds it with its own books and clock.
    /// </summary>
    public static class PlayMoneyServer
    {
        /// <summary>The configuration section of the Brokerage's settings.</summary>
        public const string SectionName = "PlayMoney";

        /// <summary>The name of the database's connection string; with none, the books are kept in memory only.</summary>
        public const string ConnectionName = "PlayMoney";

        /// <summary>
        /// Gets the commit the running Brokerage was built from: the one the .NET SDK stamps into the assembly's informational
        /// version (<c>1.0.0+&lt;commit&gt;</c>) when it builds from a Git checkout, otherwise "development".
        /// </summary>
        public static string BuildCommit
        {
            get
            {
                var informational = typeof(PlayMoneyServer).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
                var plus = informational?.IndexOf('+', StringComparison.Ordinal) ?? -1;
                return plus >= 0 && plus < informational!.Length - 1 ? informational[(plus + 1)..] : "development";
            }
        }

        /// <summary>Builds the application.</summary>
        /// <param name="args">The command line.</param>
        /// <param name="configureServices">Changes a test makes to the services, after the program's own.</param>
        /// <returns>The application, not yet started.</returns>
        public static WebApplication Build(string[] args, Action<IServiceCollection>? configureServices = null)
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                Args = args,
                ContentRootPath = AppContext.BaseDirectory,
                ApplicationName = typeof(PlayMoneyServer).Assembly.GetName().Name,
            });
            var configuration = builder.Configuration;
            var options = configuration.GetSection(SectionName).Get<PlayMoneyOptions>() ?? new PlayMoneyOptions();
            builder.Services.TryAddSingleton(TimeProvider.System);
            builder.Services.AddSingleton(options);
            builder.Services.AddSingleton(services => new PlayMoneyBook(services.GetRequiredService<TimeProvider>(), services.GetRequiredService<PlayMoneyOptions>()));
            builder.Services.AddSingleton(new OperatorKey(configuration[$"{SectionName}:OperatorKey"]));
            var connectionString = configuration.GetConnectionString(ConnectionName);
            if (!string.IsNullOrEmpty(connectionString))
            {
                builder.Services.TryAddSingleton(new SqlPlayMoneyStore(connectionString));
                builder.Services.TryAddSingleton<IPlayMoneyStore>(services => services.GetRequiredService<SqlPlayMoneyStore>());
            }

            builder.Services.AddSingleton(services => new PlayMoneyPersistence(
                services.GetRequiredService<PlayMoneyBook>(),
                services.GetService<IPlayMoneyStore>(),
                services.GetRequiredService<IHostApplicationLifetime>(),
                services.GetRequiredService<ILogger<PlayMoneyPersistence>>())
            {
                MigrateConnectionString = string.IsNullOrEmpty(connectionString) ? null : connectionString,
                RetryAttempts = configuration.GetValue($"{SectionName}:Persistence:RetryAttempts", 0),
            });
            builder.Services.AddHostedService(services => services.GetRequiredService<PlayMoneyPersistence>());

            // Prices: the EODHD token comes only from the environment, never from a settings file.
            var market = configuration.GetSection($"{SectionName}:Market").Get<PlayMoneyMarketOptions>() ?? new PlayMoneyMarketOptions();
            builder.Services.AddSingleton(market);
            if (Environment.GetEnvironmentVariable(PlayMoneyMarketOptions.TokenVariable) is { Length: > 0 } token)
            {
                builder.Services.AddSingleton(new EodhdFeed(new HttpClient { BaseAddress = new Uri("https://eodhd.com/"), Timeout = TimeSpan.FromSeconds(100) }, token));
            }

            if (market.Enabled)
            {
                builder.Services.AddHostedService(services =>
                {
                    var feed = services.GetService<EodhdFeed>();
                    var history = services.GetService<SqlPlayMoneyStore>();
                    var book = services.GetRequiredService<PlayMoneyBook>();
                    var loader = feed is null || history is null
                        ? null
                        : new PlayMoneyMarketLoader(book, feed, history, market, services.GetRequiredService<ILogger<PlayMoneyMarketLoader>>());
                    return new PlayMoneyPriceEngine(
                        book,
                        services.GetRequiredService<PlayMoneyPersistence>(),
                        services.GetRequiredService<TimeProvider>(),
                        market,
                        services.GetRequiredService<PlayMoneyOptions>(),
                        loader,
                        feed,
                        history,
                        services.GetRequiredService<ILogger<PlayMoneyPriceEngine>>());
                });
            }

            configureServices?.Invoke(builder.Services);

            var app = builder.Build();
            app.UseMiddleware<BrokerFailureMiddleware>();
            PlayMoneyApi.Map(app);

            // For App Service and the release: alive (the books are loaded before the first request is taken), and the commit
            // it was built from.  Neither says anything about an account, so neither needs a connection.
            var commit = BuildCommit;
            app.MapGet("/health", () => "Healthy");
            app.MapGet("/version", () => commit);
            return app;
        }
    }
}
