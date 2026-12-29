// <copyright file="ClosedItemsTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Persistence.Tests
{
    extern alias client;
    extern alias playmoney;
    extern alias server;
    extern alias tool;

    using System;
    using System.Globalization;
    using System.IO;
    using System.Linq;
    using System.Net.Http;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using AtlasLedger.Schema.Market;
    using client::AtlasLedger.Client;
    using client::AtlasLedger.Client.Api;
    using client::AtlasLedger.Client.Scripts;
    using Microsoft.Data.SqlClient;
    using Microsoft.EntityFrameworkCore;
    using playmoney::TangentAtlas.PlayMoney.Service.Storage;
    using TangentAtlas.PlayMoney.Storage;
    using TangentAtlas.Testing;
    using tool::AtlasLedger.LoadTest;
    using Xunit;

    /// <summary>
    /// Tests the purge of what a tenant has closed: only that goes, from the ledger's database and the Brokerage's.
    /// </summary>
    public sealed class ClosedItemsTests
    {
        private static readonly Guid Dollar = Guid.Parse("5bddfff3-704d-8d55-90cd-e6d7e2c7d6d5");
        private static readonly Guid Sample = Guid.Parse("5a000000-0000-0000-0000-0000000000a1");
        private static readonly Guid Institution = Guid.Parse("5a000000-0000-0000-0000-0000000000b1");

        private static CancellationToken Token => TestContext.Current.CancellationToken;

        /// <summary>
        /// A dry run changes nothing; the purge deletes the closed portfolio, account, chart and model with their events, here
        /// and at the Brokerage; what is open and what another tenant has closed stay; and the ledger loads what is left.
        /// </summary>
        /// <returns>A task that completes when the test is done.</returns>
        [Fact]
        public async Task OnlyWhatIsClosedIsPurged()
        {
            await using var ledger = await CreateLedgerAsync();
            await using var brokerage = await TestDatabase.CreateAsync(migrate: false, Token);
            var (tenant, other) = (Guid.NewGuid(), Guid.NewGuid());
            var (kept, gone, others) = (new Household("Kept", "PM-1"), new Household("Gone", "PM-2"), new Household("Others", "PM-3"));
            await using (var context = PlayMoneyDbContextFactory.Create(brokerage.ConnectionString))
            {
                await context.Database.MigrateAsync(Token);
                context.AddRange(new CustomerRow("C1", tenant.ToString("N"), "hash1"), new CustomerRow("C2", other.ToString("N"), "hash2"));
                foreach (var (number, customer) in new[] { ("PM-1", "C1"), ("PM-2", "C1"), ("PM-3", "C2") })
                {
                    context.AddRange(
                        new AccountRow(number, number, customer, 100m),
                        new PositionRow(number, "SAMPLE", 1m),
                        new OrderRow($"O-{number}", number, $"client-{number}", "SAMPLE", 0, 1m, 0, 0, 0, DateTimeOffset.UtcNow, null, false),
                        new ExecutionRow($"X-{number}", $"O-{number}", 1m, 1m, DateTimeOffset.UtcNow),
                        new TransactionRow($"T-{number}", number, 0, new DateOnly(2026, 12, 28), null, "SAMPLE", 1m, 1m, 0m, $"O-{number}", "bought", DateTimeOffset.UtcNow, null));
                }

                await context.SaveChangesAsync(Token);
            }

            string[] keptRows;
            await using (var first = Build(ledger))
            {
                await first.StartAsync(Token);
                var api = Api(first);
                await api.ApplyAsync(tenant, await LedgerScript.ReadAsync(SampleData.FirmA, Token), Token);
                await api.ApplyAsync(other, await LedgerScript.ReadAsync(SampleData.FirmA, Token), Token);
                await kept.AddAsync(api, tenant, NodeStatus.Active);
                keptRows = Rows(await Commands.ExportAsync(api, tenant, Token));
                await gone.AddAsync(api, tenant, NodeStatus.Closed);
                await others.AddAsync(api, other, NodeStatus.Closed);
                await first.StopAsync(Token);
            }

            var before = await CountsAsync(ledger, tenant);

            // As in Azure SQL, and with the ledger writing at the same time: the dry run must not wait for it, or make it wait.
            await ledger.ExecuteAsync($"ALTER DATABASE [{ledger.Name}] SET ALLOW_SNAPSHOT_ISOLATION ON;", Token);
            await using var writer = new SqlConnection(ledger.ConnectionString);
            await writer.OpenAsync(Token);
            await using var writing = (SqlTransaction)await writer.BeginTransactionAsync(Token);
            await using (var write = new SqlCommand($"UPDATE [Node] SET FullName = FullName WHERE NodeId = '{Sample}';", writer, writing))
            {
                await write.ExecuteNonQueryAsync(Token);
            }

            using (var said = new StringWriter())
            {
                await ClosedItems.PurgeAsync(ledger.ConnectionString, brokerage.ConnectionString, tenant, [], dryRun: true, said);
                TestContext.Current.TestOutputHelper?.WriteLine(said.ToString());
                Assert.Contains("Nothing was deleted", said.ToString(), StringComparison.Ordinal);
            }

            await writing.RollbackAsync(Token);
            Assert.Equal(before, await CountsAsync(ledger, tenant));
            Assert.Equal(3, await CountAsync(brokerage, "SELECT COUNT(*) FROM [Account]"));

            var untouched = await CountsAsync(ledger, other);
            await ClosedItems.PurgeAsync(ledger.ConnectionString, brokerage.ConnectionString, tenant, [], dryRun: false, TextWriter.Null);
            Assert.Equal(untouched, await CountsAsync(ledger, other));
            Assert.Equal(1, await CountAsync(ledger, $"SELECT COUNT(*) FROM [Event] WHERE TenantId = '{tenant}'"));
            foreach (var table in new[] { "Account", "Position", "Order", "Execution", "Transaction" })
            {
                Assert.Equal(2, await CountAsync(brokerage, $"SELECT COUNT(*) FROM [{table}]"));
            }

            Assert.Equal(0, await CountAsync(brokerage, "SELECT COUNT(*) FROM [Account] WHERE AccountNumber = 'PM-2'"));

            var logs = new LogCapture();
            await using var second = Build(ledger, logs);
            await second.StartAsync(Token);
            Assert.Equal(keptRows, Rows(await Commands.ExportAsync(Api(second), tenant, Token)));
            Assert.DoesNotContain(logs.Problems, entry => entry.Exception is not null);
        }

        /// <summary>
        /// When something that stays names something that would go, nothing is deleted.
        /// </summary>
        /// <param name="transfer">True for a transaction shared with an open account; false for a security an open model weighs.</param>
        /// <returns>A task that completes when the test is done.</returns>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task NothingIsPurgedWhenWhatStaysNamesIt(bool transfer)
        {
            await using var ledger = await CreateLedgerAsync();
            var tenant = Guid.NewGuid();
            var (kept, gone) = (new Household("Kept", "PM-1"), new Household("Gone", "PM-2"));
            await using (var first = Build(ledger))
            {
                await first.StartAsync(Token);
                var api = Api(first);
                await api.ApplyAsync(tenant, await LedgerScript.ReadAsync(SampleData.FirmA, Token), Token);
                await kept.AddAsync(api, tenant, NodeStatus.Active);
                await gone.AddAsync(api, tenant, NodeStatus.Closed);
                if (transfer)
                {
                    await api.CommitTransactionsAsync(tenant, [new TransactionMessage { TransactionId = Guid.NewGuid(), Events = [Household.Cash(gone.Account, -1m), Household.Cash(kept.Account, 1m)] }], Token);
                }

                await first.StopAsync(Token);
            }

            var before = await CountsAsync(ledger, tenant);
            var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => ClosedItems.PurgeAsync(ledger.ConnectionString, null, tenant, transfer ? [] : [Sample], dryRun: false, TextWriter.Null));
            Assert.Contains(transfer ? "which stays" : "[Weight]", refused.Message, StringComparison.Ordinal);
            Assert.Equal(before, await CountsAsync(ledger, tenant));
        }

        private static async Task<TestDatabase> CreateLedgerAsync()
        {
            var ledger = await TestDatabase.CreateAsync(cancellationToken: Token);
            await using var market = MarketDbContextFactory.Create(ledger.ConnectionString);
            await market.Database.MigrateAsync(Token);
            return ledger;
        }

        private static Microsoft.AspNetCore.Builder.WebApplication Build(TestDatabase ledger, LogCapture? logs = null) => server::AtlasLedger.Server.AtlasLedgerServer.Build(
            ["--environment", "Development", "--urls", "http://127.0.0.1:0", "--Services:StartOn=", $"--ConnectionStrings:Ledger={ledger.ConnectionString}"],
            (logs ?? new LogCapture()).ReplaceProviders);

        private static LedgerApiClient Api(Microsoft.AspNetCore.Builder.WebApplication application) =>
            new LedgerApiClient(new HttpClient { BaseAddress = new Uri(application.Urls.First() + "/") }, DevelopmentCallers.Tool);

        private static async Task<int> CountAsync(TestDatabase database, string sql) => Convert.ToInt32(await database.ExecuteAsync(sql, Token), CultureInfo.InvariantCulture);

        private static async Task<string> CountsAsync(TestDatabase ledger, Guid tenant)
        {
            var counts = new System.Collections.Generic.List<string>();
            foreach (var table in new[] { "Node", "Edge", "Portfolio", "Account", "Symbol", "Model", "Weight", "Chart", "ChartMember", "Event" })
            {
                counts.Add($"{table} {await CountAsync(ledger, $"SELECT COUNT(*) FROM [{table}] WHERE TenantId = '{tenant}'")}");
            }

            return string.Join(", ", counts);
        }

        private static string[] Rows(LedgerScript script) => script.Operations
            .Where(operation => operation.Table != "Alert")
            .Select(operation => $"{operation.Table} {string.Join(",", operation.Row!.Value.EnumerateObject().Where(property => property.Name != "rowVersion").Select(property => $"{property.Name}={Value(property.Value)}"))}")
            .OrderBy(row => row, StringComparer.Ordinal)
            .ToArray();

        // SQL Server keeps a decimal column's scale: compared as numbers.
        private static string Value(System.Text.Json.JsonElement value) =>
            value.ValueKind == System.Text.Json.JsonValueKind.Number && value.TryGetDecimal(out var number)
                ? (number / 1.000000000000000000000000000000000m).ToString(CultureInfo.InvariantCulture)
                : value.ToString();

        // A portfolio with its model, its account, a deposit, and a chart of it.
        private sealed record Household(string Name, string Number)
        {
            public Guid Account { get; } = Guid.NewGuid();

            private Guid Portfolio { get; } = Guid.NewGuid();

            private Guid Model { get; } = Guid.NewGuid();

            private Guid Chart { get; } = Guid.NewGuid();

            public static EventMessage Cash(Guid account, decimal amount) => EventMessages.From(
                new CashMovementEvent { AccountId = account, TradeDate = new DateOnly(2026, 12, 28), Method = CashMethod.Ach, Items = [new ActivityItem(Dollar, amount, amount)] },
                Guid.NewGuid(),
                EventSource.Simulator,
                $"cash-{Guid.NewGuid():N}",
                DateTimeOffset.UtcNow,
                DateTimeOffset.UtcNow);

            // Added open, then closed as the website closes them.
            public async Task AddAsync(LedgerApiClient api, Guid tenant, NodeStatus status)
            {
                var script = new LedgerScript()
                    .Insert("Model", new { modelId = this.Model, name = this.Name, modelKind = "ConstantWeightIndex" })
                    .Insert("Weight", new { modelId = this.Model, assetId = Sample, fraction = 0.5m });
                foreach (var (id, type) in new[] { (this.Portfolio, "Portfolio"), (this.Account, "Account"), (this.Chart, "Chart") })
                {
                    script.Insert("Node", new { nodeId = id, displayName = $"{this.Name} {type}", fullName = this.Name, nodeStatus = "Active", nodeType = type });
                }

                script
                    .Insert("Portfolio", new { portfolioId = this.Portfolio, modelId = this.Model })
                    .Insert("Account", new { accountId = this.Account, accountType = "Brokerage", institutionId = Institution, externalAccountId = this.Number })
                    .Insert("Symbol", new { scheme = "Custodian", code = this.Number, nodeId = this.Account })
                    .Insert("Edge", new { childNodeId = this.Account, parentNodeId = this.Portfolio, position = 1 })
                    .Insert("Chart", new { chartId = this.Chart })
                    .Insert("ChartMember", new { chartId = this.Chart, nodeId = this.Portfolio, position = 1 });
                await api.ApplyAsync(tenant, script, Token);
                await api.CommitTransactionsAsync(tenant, [new TransactionMessage { TransactionId = Guid.NewGuid(), Events = [Cash(this.Account, 100m)] }], Token);
                if (status == NodeStatus.Closed)
                {
                    var export = await Commands.ExportAsync(api, tenant, Token);
                    var closing = new LedgerScript();
                    foreach (var id in new[] { this.Portfolio, this.Account, this.Chart })
                    {
                        var row = System.Text.Json.Nodes.JsonNode.Parse(export.Operations.Single(operation => operation.Table == "Node" && operation.Row!.Value.GetProperty("nodeId").GetGuid() == id).Row!.Value.GetRawText())!;
                        row["nodeStatus"] = "Closed";
                        closing.Update("Node", new { nodeId = id }, row);
                    }

                    await api.ApplyAsync(tenant, closing, Token);
                }
            }
        }
    }
}
