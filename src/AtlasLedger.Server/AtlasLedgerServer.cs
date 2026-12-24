// <copyright file="AtlasLedgerServer.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server
{
    using System;
    using System.Linq;
    using System.Reflection;
    using System.Text.Json.Serialization;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Brokers;
    using AtlasLedger.Server.Community;
    using AtlasLedger.Server.Compliance;
    using AtlasLedger.Server.Holdings;
    using AtlasLedger.Server.Jobs;
    using AtlasLedger.Server.Market;
    using AtlasLedger.Server.People;
    using AtlasLedger.Server.Persistence;
    using AtlasLedger.Server.Security;
    using AtlasLedger.Server.Switches;
    using Bellerophon.Rules;
    using Bellerophon.Rules.NRules;
    using Bellerophon.Runtime;
    using Microsoft.AspNetCore.Authentication;
    using Microsoft.AspNetCore.Authentication.JwtBearer;
    using Microsoft.AspNetCore.Builder;
    using Microsoft.AspNetCore.DataProtection;
    using Microsoft.Extensions.Configuration;
    using Microsoft.Extensions.Configuration.Json;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.DependencyInjection.Extensions;
    using Microsoft.Extensions.Hosting;
    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Options;

    /// <summary>
    /// Builds the Atlas Ledger server: the generated API over the in-memory ledger, write-behind persistence, the compliance
    /// engine, and the market data feed.
    /// </summary>
    /// <remarks>
    /// Kept apart from <c>Main</c> so tests can host the same server in their own process, with their own settings.
    /// </remarks>
    public static partial class AtlasLedgerServer
    {
        /// <summary>
        /// The environment variable that, when set, overrides the commit the server reports (a container image built by the
        /// Dockerfile sets it).
        /// </summary>
        public const string CommitVariable = "LEDGER_COMMIT";

        /// <summary>
        /// Gets the commit the running server was built from: <c>LEDGER_COMMIT</c> if set, otherwise the commit the .NET SDK
        /// stamps into the assembly's informational version (<c>1.0.0+&lt;commit&gt;</c>) when it builds from a Git
        /// checkout, otherwise "development".
        /// </summary>
        public static string BuildCommit
        {
            get
            {
                if (Environment.GetEnvironmentVariable(CommitVariable) is { Length: > 0 } fromEnvironment)
                {
                    return fromEnvironment;
                }

                var informational = typeof(AtlasLedgerServer).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
                var plus = informational?.IndexOf('+', StringComparison.Ordinal) ?? -1;
                return plus >= 0 && plus < informational!.Length - 1 ? informational[(plus + 1)..] : "development";
            }
        }

        /// <summary>
        /// Builds the server, ready to run.
        /// </summary>
        /// <param name="args">Command-line arguments, which override the settings files: for example <c>--urls http://127.0.0.1:0</c>.</param>
        /// <param name="configureServices">Changes to the services after the defaults, for tests: for example, a database shared by two servers in turn.</param>
        /// <returns>The application.</returns>
        public static WebApplication Build(string[] args, Action<IServiceCollection>? configureServices = null)
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                Args = args,
                ContentRootPath = AppContext.BaseDirectory,

                // The server's controllers are found in the application's assembly, which is this one even when a test hosts it.
                ApplicationName = typeof(AtlasLedgerServer).Assembly.GetName().Name,
            });
            var configuration = builder.Configuration;

            // User secrets belong to the server run by hand (Start-LocalLedger.ps1 -PrepareOnly keeps its settings there for
            // Visual Studio: sign-in, tools, the database).  Naming this assembly as the application makes WebApplication load
            // them for any host in Development, a test's included, which would then sign in against Entra and use this
            // computer's database.  A host that isn't this program doesn't get them.
            if (Assembly.GetEntryAssembly() != typeof(AtlasLedgerServer).Assembly)
            {
                foreach (var secrets in configuration.Sources.OfType<JsonConfigurationSource>().Where(source => source.Path == "secrets.json").ToList())
                {
                    configuration.Sources.Remove(secrets);
                }
            }

            // The ledger: every write answers only once the flusher has made it durable.
            builder.Services.AddSingleton(new Ledger { UsesWriteBehind = true });
            builder.Services.AddLedger();

            // Only tools write to the event log; what a person may do has a request of its own (Customers).
            builder.Services.AddEventWritesForToolsOnly();

            // Public profiles and the leaderboard: the only routes for people that are outside a tenant.
            builder.Services.AddCommunityAccess();

            // People's own details, for the identity checks a broker must make: encrypted here before they are kept.  The keys
            // are the platform's own ring, under a name of ours so they don't depend on where the server is installed.
            builder.Services.AddDataProtection().SetApplicationName("AtlasLedger");
            builder.Services.Configure<PersonDetailsOptions>(configuration.GetSection(PersonDetailsOptions.SectionName));
            builder.Services.AddSingleton<PersonDetailsService>();

            // A household for each person who signs up.
            builder.Services.Configure<HouseholdOptions>(configuration.GetSection(HouseholdOptions.SectionName));
            builder.Services.Configure<BatchOptions>(configuration.GetSection(BatchOptions.SectionName));

            // Nor may a person change what a security already is: its symbols and factors decide what it is worth.
            builder.Services.AddControllers(options => options.Filters.Add<SecurityWriteAccess>()).AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
            builder.Services.AddHealthChecks();

            // Persistence: SQL Server when a connection string is configured, otherwise a database in memory. Recovery is the
            // first hosted service, so every tenant is loaded before the flusher, the compliance engine, or the API starts.
            builder.Services.Configure<PersistenceOptions>(configuration.GetSection(PersistenceOptions.SectionName));
            if (configuration.GetConnectionString(PersistenceOptions.ConnectionName) is { Length: > 0 } connectionString)
            {
                builder.Services.AddSingleton<ILedgerDatabase>(new SqlServerLedgerDatabase(connectionString));
            }
            else
            {
                builder.Services.AddSingleton<ILedgerDatabase, InMemoryLedgerDatabase>();
            }

            builder.Services.AddHostedService<LedgerRecovery>();
            builder.Services.AddHostedService<InitialPriceService>();   // after recovery: every loaded tenant gets the constants
            builder.Services.AddHostedService<LedgerFlusher>();

            // The services on top of the base system (the market feed and compliance) run only while switched on, through
            // v1/system/services.  Every switch starts off, so a restart lands in the cheap state: the server idles and the
            // database can pause.
            builder.Services.TryAddSingleton(TimeProvider.System);
            builder.Services.AddSingleton<ServiceSwitchboard>();
            builder.Services.Configure<ServiceSwitchOptions>(configuration.GetSection(ServiceSwitchOptions.SectionName));

            // The rules engine (holdings and compliance): a service on its own switch; compiled once; each tenant gets its own
            // engine and one NRules session holding every rule.  After each cycle the holdings the rules derived are published for the API to read.
            builder.Services.Configure<ComplianceOptions>(configuration.GetSection(ComplianceOptions.SectionName));
            builder.Services.AddSingleton<HoldingsStore>();
            builder.Services.AddSingleton<Trading.RulesWakeups>();
            builder.Services.AddSingleton<Trading.RankingBook>();
            builder.Services.AddSingleton<Trading.TradingSchedule>();
            builder.Services.AddSingleton(services =>
            {
                var compliance = services.GetRequiredService<IOptions<ComplianceOptions>>().Value;
                return new RulesEngineHost(
                    new HoldingsSessionFactory(
                        new NRulesSessionFactory(ComplianceRules.Compile()),
                        services.GetRequiredService<HoldingsStore>(),
                        services.GetRequiredService<Trading.RankingBook>(),
                        services.GetRequiredService<ServiceSwitchboard>(),
                        services.GetRequiredService<Trading.TradingSchedule>(),
                        services.GetRequiredService<BrokerDifferences>(),
                        services.GetRequiredService<TimeProvider>()),
                    new RulesEngineOptions { MinimumInterval = compliance.MinimumInterval },
                    compliance.MaximumConcurrentCycles);
            });
            builder.Services.AddHostedService<RulesService>();
            builder.Services.AddHostedService<DerivedTablesGate>();   // after the rules start: no traffic until each tenant's tables are derived

            // The state machine's inputs from outside a tenant: the rankings in force (public, read once per server) and the
            // trading window, which wakes every tenant's rules at each broker's run and cutoff.  The run sends the orders.
            builder.Services.AddHostedService(services => services.GetRequiredService<Trading.RankingBook>());
            builder.Services.AddHostedService<Trading.TradingClock>();

            // Market data: the brokers' quotes (the Play Money Brokerage's, delayed).  Its switch decides whether it runs.
            builder.Services.Configure<MarketFeedOptions>(configuration.GetSection(MarketFeedOptions.SectionName));
            builder.Services.AddHostedService<BrokerQuoteFeed>();

            // Closing prices, dividends and splits (EODHD) and the risk-free rate (the Treasury), loaded into each tenant on the
            // market-history switch.  Kept in our own database (the market schema) when there is one: fetched from the vendor
            // once, then only what is new, so a restart reads the database instead of the vendor.  In memory otherwise.
            builder.Services.Configure<MarketHistoryOptions>(configuration.GetSection(MarketHistoryOptions.SectionName));
            builder.Services.AddHttpClient<EodhdTreasurySource>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(60);   // a day's whole exchange in one file
                client.DefaultRequestHeaders.UserAgent.ParseAdd("TangentAtlas-Ledger/1.0");   // some public data sites stall requests that name no agent
            });
            if (configuration.GetConnectionString(PersistenceOptions.ConnectionName) is { Length: > 0 } marketConnection)
            {
                builder.Services.AddSingleton<IMarketHistoryStore>(new SqlMarketHistoryStore(marketConnection));
                builder.Services.AddSingleton<Ranking.IRankingStore>(new Ranking.SqlRankingStore(marketConnection));
                builder.Services.AddSingleton<ICommunityStore>(new SqlCommunityStore(marketConnection));
                builder.Services.AddSingleton<IPersonDetailsStore>(new SqlPersonDetailsStore(marketConnection));
            }
            else
            {
                builder.Services.AddSingleton<IMarketHistoryStore, InMemoryMarketHistoryStore>();
                builder.Services.AddSingleton<Ranking.IRankingStore, Ranking.InMemoryRankingStore>();
                builder.Services.AddSingleton<ICommunityStore, InMemoryCommunityStore>();
                builder.Services.AddSingleton<IPersonDetailsStore, InMemoryPersonDetailsStore>();
            }

            builder.Services.AddSingleton<IMarketHistorySource>(services => new StoredMarketHistorySource(
                services.GetRequiredService<EodhdTreasurySource>(),
                services.GetRequiredService<IMarketHistoryStore>(),
                services.GetRequiredService<TimeProvider>(),
                services.GetRequiredService<ILogger<StoredMarketHistorySource>>()));
            builder.Services.AddSingleton<MarketHistoryService>();
            builder.Services.AddHostedService(services => services.GetRequiredService<MarketHistoryService>());

            // The US securities the search offers (EODHD's exchange symbol list, daily): held once for the server, not
            // persisted, searched under the tenant's route (Market/SecuritiesController).
            builder.Services.AddHttpClient<ISecurityListSource, EodhdSecurityListSource>(client =>
            {
                client.Timeout = TimeSpan.FromSeconds(60);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("TangentAtlas-Ledger/1.0");
            });
            builder.Services.AddSingleton<SecurityList>();

            // A security's fundamentals (the holding page): asked of EODHD on demand, held a day for the server, not persisted.
            // Only with the vendor's token; without it the endpoint answers 503.
            if (configuration.GetSection(MarketHistoryOptions.SectionName).Get<MarketHistoryOptions>()?.EodhdApiToken is { Length: > 0 })
            {
                builder.Services.AddHttpClient<IFundamentalsSource, EodhdFundamentalsSource>(client =>
                {
                    client.Timeout = TimeSpan.FromSeconds(30);
                    client.DefaultRequestHeaders.UserAgent.ParseAdd("TangentAtlas-Ledger/1.0");
                });
                builder.Services.AddSingleton<FundamentalsBook>();
            }

            // The market archive (market-archive-design.md): EODHD's data in the eodhd schema, kept up each market day on its own
            // switch.  Needs the vendor's token and the ledger's database; the backfill is tools\Fill-Archive.ps1, by hand.
            builder.Services.Configure<Market.Archive.MarketArchiveOptions>(configuration.GetSection(Market.Archive.MarketArchiveOptions.SectionName));
            if (configuration.GetSection(Market.Archive.MarketArchiveOptions.SectionName).Get<Market.Archive.MarketArchiveOptions>()?.Enabled == true
                && configuration.GetSection(MarketHistoryOptions.SectionName).Get<MarketHistoryOptions>()?.EodhdApiToken is { Length: > 0 }
                && configuration.GetConnectionString(PersistenceOptions.ConnectionName) is { Length: > 0 } archiveConnection)
            {
                builder.Services.AddSingleton<Market.Archive.IMarketArchive>(new Market.Archive.SqlMarketArchive(archiveConnection));
                builder.Services.AddHttpClient<Market.Archive.IArchiveFeed, Market.Archive.EodhdArchiveFeed>((client, services) =>
                {
                    client.Timeout = TimeSpan.FromSeconds(180);
                    client.DefaultRequestHeaders.UserAgent.ParseAdd("TangentAtlas-Ledger/1.0");
                    return new Market.Archive.EodhdArchiveFeed(client, services.GetRequiredService<IOptions<MarketHistoryOptions>>().Value);
                });
                builder.Services.AddHostedService<Market.Archive.ArchiveService>();
            }

            // The forward test's record (founder, December 17, 2026): its accounts written after each close to a blob container
            // its GitHub job reads.  Off until ForwardTest:ContainerUri is set (TangentAtlas.Platform's Deploy-ForwardTestStorage.ps1).
            builder.Services.Configure<ForwardTest.ForwardTestOptions>(configuration.GetSection(ForwardTest.ForwardTestOptions.SectionName));
            if (configuration.GetSection(ForwardTest.ForwardTestOptions.SectionName).Get<ForwardTest.ForwardTestOptions>()?.ContainerUri is { } forwardTestContainer)
            {
                builder.Services.AddSingleton<ForwardTest.IForwardTestSink>(new ForwardTest.BlobForwardTestSink(forwardTestContainer));
                builder.Services.AddHostedService<ForwardTest.ForwardTestRecorder>();
            }

            // The leaderboard's scores, collected after each close from the portfolios people have published.  Off until
            // Leaderboard:Enabled is set.
            builder.Services.Configure<LeaderboardOptions>(configuration.GetSection(LeaderboardOptions.SectionName));
            if (configuration.GetSection(LeaderboardOptions.SectionName).Get<LeaderboardOptions>() is { Enabled: true })
            {
                builder.Services.AddHostedService<LeaderboardService>();
            }

            builder.Services.AddHostedService<SecurityListService>();

            // Brokers: the order router sends broker orders and records the brokers' answers, while its switch is on.  Each
            // broker is reached through one interface (TangentAtlas.Brokers.IBroker); Play Money is its own service, over HTTP,
            // connected on first use so the ledger starts whether or not it is up (broker-design.md §4).
            builder.Services.Configure<BrokerOptions>(configuration.GetSection(BrokerOptions.SectionName));
            var brokerOptions = configuration.GetSection(BrokerOptions.SectionName).Get<BrokerOptions>() ?? new BrokerOptions();
            if (brokerOptions.PlayMoneyAddress is { Length: > 0 } playMoneyAddress)
            {
                var playMoneyHttp = new System.Net.Http.HttpClient { BaseAddress = new Uri(playMoneyAddress), Timeout = TimeSpan.FromSeconds(30) };
                builder.Services.AddSingleton<IBrokerRoute>(new PlayMoneyRoute(async cancellationToken =>
                    new TangentAtlas.Brokers.PlayMoney.PlayMoneyHttpBroker(
                        playMoneyHttp,
                        await TangentAtlas.Brokers.PlayMoney.PlayMoneyHttpBroker.GetLimitsAsync(playMoneyHttp, cancellationToken).ConfigureAwait(false),
                        brokerOptions.PlayMoneyOperatorKey)));
            }

            builder.Services.AddSingleton<BrokerConnections>();
            builder.Services.AddSingleton<BrokerDifferences>();
            builder.Services.AddSingleton<ActivityImporter>();
            builder.Services.AddSingleton<Customers.BrokerEntries>();
            builder.Services.AddHostedService<OrderRouter>();
            builder.Services.AddHostedService(services => services.GetRequiredService<ActivityImporter>());

            // Jobs: tasks and services, each a class with a [Job("key")] attribute, found here.  Each tenant's JobSchedule
            // rows say which are off, on or scheduled; the scheduler acts on them after every commit, from after recovery.
            // Quartz.NET (in memory) keeps the times; the scheduler makes it itself, not through Quartz's DI package, whose
            // logging is process-wide.
            builder.Services.Configure<JobOptions>(configuration.GetSection(JobOptions.SectionName));
            var jobs = JobRegistry.Discover(typeof(AtlasLedgerServer).Assembly);
            builder.Services.AddSingleton(jobs);
            builder.Services.AddSingleton<JobRunner>();
            builder.Services.AddSingleton<JobScheduler>();
            builder.Services.AddHostedService(services => services.GetRequiredService<JobScheduler>());

            // Callers: bearer tokens from the identity provider (Microsoft Entra External ID) when one is configured;
            // otherwise development sign-in, in the Development environment only.  With neither, the server does not start:
            // it never runs open.
            builder.Services.Configure<ToolAccessOptions>(configuration.GetSection(ToolAccessOptions.SectionName));
            var identityProvider = configuration.GetSection(IdentityProviderOptions.SectionName).Get<IdentityProviderOptions>() ?? new IdentityProviderOptions();
            if (identityProvider.IsConfigured)
            {
                if (identityProvider.Audiences.Length == 0)
                {
                    throw new InvalidOperationException($"{IdentityProviderOptions.SectionName}:Authority is set but {IdentityProviderOptions.SectionName}:Audiences is empty: name the Ledger API registration's client ID.");
                }

                builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                    .AddJwtBearer(options =>
                    {
                        options.Authority = identityProvider.Authority;

                        // Keep the claims as Entra writes them (oid, scp, idtyp, azp, roles): the access policies and tenant
                        // membership read those names, exactly as development sign-in supplies them.
                        options.MapInboundClaims = false;
                        options.TokenValidationParameters.ValidIssuer = identityProvider.Authority;
                        options.TokenValidationParameters.ValidAudiences = identityProvider.Audiences;
                        options.TokenValidationParameters.NameClaimType = IdentityClaims.ObjectIdentifierClaim;
                    });
            }
            else if (builder.Environment.IsDevelopment())
            {
                builder.Services.AddAuthentication(DevelopmentAuthentication.SchemeName)
                    .AddScheme<AuthenticationSchemeOptions, DevelopmentAuthentication>(DevelopmentAuthentication.SchemeName, null);

                // The development tool is allowed only alongside development sign-in, never with real tokens.
                builder.Services.PostConfigure<ToolAccessOptions>(tools => tools.ClientIds = tools.ClientIds.Append(DevelopmentAuthentication.ToolClientId).ToArray());
            }
            else
            {
                throw new InvalidOperationException(
                    $"No identity provider is configured for the '{builder.Environment.EnvironmentName}' environment: set {IdentityProviderOptions.SectionName}:Authority and {IdentityProviderOptions.SectionName}:Audiences (TangentAtlas.Platform's Deploy-EntraApplications.ps1 does), or run in Development.");
            }

            configureServices?.Invoke(builder.Services);
            var application = builder.Build();
            foreach (var clientId in application.Services.GetRequiredService<IOptions<ToolAccessOptions>>().Value.ClientIds.Where(ToolAccessOptions.IsPlaceholder))
            {
                LogPlaceholder(application.Logger, clientId);
            }

            application.MapHealthChecks("/health");

            // The commit the running server was built from, so a deployment can confirm the new build is the one answering.
            // Anonymous like /health: a commit ID reveals nothing about any tenant.
            var commit = BuildCommit;
            application.MapGet("/version", () => commit).AllowAnonymous();
            application.UseLedgerContractPolicy();   // ours, not the generated exact match: an earlier release listed may read
            application.UseAuthentication();
            application.UseAuthorization();
            application.MapControllers();
            return application;
        }

        [LoggerMessage(Level = LogLevel.Warning, Message = "Tools:ClientIds still holds the placeholder '{Placeholder}'; no application can use it. Replace it with the app registration's client ID.")]
        private static partial void LogPlaceholder(ILogger logger, string placeholder);
    }
}
