using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AtlasLedger.Schema.Migrations;

/// <inheritdoc />
public partial class _20261208023708_ReserveAsset : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "SettlementAssetId",
            schema: "dbo",
            table: "Institution",
            type: "uniqueidentifier",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

        migrationBuilder.AddColumn<Guid>(
            name: "ReserveAssetId",
            schema: "dbo",
            table: "IndexModel",
            type: "uniqueidentifier",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

        migrationBuilder.AddColumn<decimal>(
            name: "VolatilityTarget",
            schema: "dbo",
            table: "IndexModel",
            type: "decimal(9,6)",
            precision: 9,
            scale: 6,
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.CreateTable(
            name: "Listing",
            schema: "dbo",
            columns: table => new
            {
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AssetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                InstitutionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RowVersion = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Listing", x => new { x.TenantId, x.InstitutionId, x.AssetId });
            });

        // The fixed currencies (AtlasLedger.Model.CurrencyAssets), in every tenant that hasn't one for the code yet: node,
        // asset (type Cash, 0), cash row (Currency, 0) and Currency symbol.  New rows take the tenant's durable sequence as
        // their version.  A tenant that already holds a currency under another ID keeps it (none expected but the founder's
        // own test portfolio, December 7).
        migrationBuilder.Sql(
            """
            DECLARE @Currencies TABLE (AssetId uniqueidentifier NOT NULL, Code nvarchar(3) NOT NULL, Name nvarchar(64) NOT NULL);
            INSERT INTO @Currencies (AssetId, Code, Name) VALUES
                ('5bddfff3-704d-8d55-90cd-e6d7e2c7d6d5', N'USD', N'US Dollar'),
                ('db597338-d2bf-8265-9344-36cfd8420141', N'PMD', N'Play Money Dollar'),
                ('712a8697-b7cf-8f8b-9b43-63fa8aa97973', N'CAD', N'Canadian Dollar'),
                ('26762cbc-d318-8415-9654-f6b5db6cd6bb', N'GBP', N'Pound Sterling');

            DECLARE @Missing TABLE (TenantId uniqueidentifier NOT NULL, AssetId uniqueidentifier NOT NULL, Code nvarchar(3) NOT NULL, Name nvarchar(64) NOT NULL, RowVersion bigint NOT NULL);
            INSERT INTO @Missing (TenantId, AssetId, Code, Name, RowVersion)
            SELECT w.TenantId, c.AssetId, c.Code, c.Name, w.DurableSequence
            FROM bellerophon.Watermark AS w CROSS JOIN @Currencies AS c
            WHERE NOT EXISTS (SELECT 1 FROM dbo.Cash AS x WHERE x.TenantId = w.TenantId AND x.CurrencyCode = c.Code)
              AND NOT EXISTS (SELECT 1 FROM dbo.Node AS n WHERE n.TenantId = w.TenantId AND n.NodeId = c.AssetId)
              AND NOT EXISTS (SELECT 1 FROM dbo.Symbol AS y WHERE y.TenantId = w.TenantId AND y.Scheme = N'Currency' AND y.Code = c.Code AND y.Currency = c.Code);

            INSERT INTO dbo.Node (TenantId, NodeId, Description, DisplayName, FullName, NodeStatus, NodeType, RowVersion)
            SELECT TenantId, AssetId, NULL, Code, Name, 0, 2, RowVersion FROM @Missing;
            INSERT INTO dbo.Asset (TenantId, AssetId, AssetType, PriceFactor, QuantityFactor, QuoteCurrency, RowVersion)
            SELECT TenantId, AssetId, 0, 1, 1, Code, RowVersion FROM @Missing;
            INSERT INTO dbo.Cash (TenantId, AssetId, CashType, CurrencyCode, RowVersion)
            SELECT TenantId, AssetId, 0, Code, RowVersion FROM @Missing;
            INSERT INTO dbo.Symbol (TenantId, Scheme, Code, Currency, NodeId, RowVersion)
            SELECT TenantId, N'Currency', Code, Code, AssetId, RowVersion FROM @Missing;
            """);

        // Each institution's settlement asset: Play Money at the simulator (the Play Money broker), US dollars at every other
        // (EventSource: Schwab 0, Plaid 1, Operator 2, Simulator 3).  The tenant's own cash row for the code, which is the
        // fixed ID unless the tenant had the currency before.
        migrationBuilder.Sql(
            """
            UPDATE i SET SettlementAssetId = c.AssetId
            FROM dbo.Institution AS i
            JOIN dbo.Cash AS c ON c.TenantId = i.TenantId AND c.CurrencyCode = CASE WHEN i.Source = 3 THEN N'PMD' ELSE N'USD' END;
            """);

        // Each personal index: its target moves from its model (none was 0), and its reserve asset is Play Money.
        migrationBuilder.Sql(
            """
            UPDATE x SET VolatilityTarget = COALESCE(m.VolatilityTarget, 0)
            FROM dbo.IndexModel AS x
            JOIN dbo.Model AS m ON m.TenantId = x.TenantId AND m.ModelId = x.ModelId;

            UPDATE x SET ReserveAssetId = c.AssetId
            FROM dbo.IndexModel AS x
            JOIN dbo.Cash AS c ON c.TenantId = x.TenantId AND c.CurrencyCode = N'PMD';
            """);

        // Only a personal index has a volatility target (founder, December 6 and 7): every model under the retired cash rule
        // VolatilityTarget (2) is fully invested (None, 0), its weights kept.
        migrationBuilder.Sql("UPDATE dbo.Model SET CashRule = 0 WHERE CashRule = 2;");

        migrationBuilder.DropColumn(
            name: "VolatilityBand",
            schema: "dbo",
            table: "Model");

        migrationBuilder.DropColumn(
            name: "VolatilityTarget",
            schema: "dbo",
            table: "Model");

        migrationBuilder.DropColumn(
            name: "VolatilityWindow",
            schema: "dbo",
            table: "Model");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Listing",
            schema: "dbo");

        migrationBuilder.DropColumn(
            name: "SettlementAssetId",
            schema: "dbo",
            table: "Institution");

        migrationBuilder.DropColumn(
            name: "ReserveAssetId",
            schema: "dbo",
            table: "IndexModel");

        migrationBuilder.DropColumn(
            name: "VolatilityTarget",
            schema: "dbo",
            table: "IndexModel");

        migrationBuilder.AddColumn<decimal>(
            name: "VolatilityBand",
            schema: "dbo",
            table: "Model",
            type: "decimal(9,6)",
            precision: 9,
            scale: 6,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "VolatilityTarget",
            schema: "dbo",
            table: "Model",
            type: "decimal(9,6)",
            precision: 9,
            scale: 6,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "VolatilityWindow",
            schema: "dbo",
            table: "Model",
            type: "int",
            nullable: true);
    }
}
