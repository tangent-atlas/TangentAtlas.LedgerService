using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AtlasLedger.Schema.Migrations;

/// <inheritdoc />
public partial class _20261210153941_TradeAllocation : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "PortfolioRun",
            schema: "dbo",
            columns: table => new
            {
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                PortfolioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Outcome = table.Column<int>(type: "int", nullable: false),
                Time = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", nullable: false),
                TradingDay = table.Column<DateOnly>(type: "date", nullable: false),
                RowVersion = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PortfolioRun", x => new { x.TenantId, x.PortfolioId, x.Currency });
            });

        migrationBuilder.CreateTable(
            name: "TradeAllocation",
            schema: "dbo",
            columns: table => new
            {
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TradeAllocationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AssetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                Filled = table.Column<decimal>(type: "decimal(19,6)", precision: 19, scale: 6, nullable: false),
                OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PortfolioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Price = table.Column<decimal>(type: "decimal(18,6)", precision: 18, scale: 6, nullable: false),
                Quantity = table.Column<decimal>(type: "decimal(19,6)", precision: 19, scale: 6, nullable: false),
                SettlementAssetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Side = table.Column<int>(type: "int", nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                TradingDay = table.Column<DateOnly>(type: "date", nullable: false),
                RowVersion = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TradeAllocation", x => new { x.TenantId, x.TradeAllocationId });
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "PortfolioRun",
            schema: "dbo");

        migrationBuilder.DropTable(
            name: "TradeAllocation",
            schema: "dbo");
    }
}
