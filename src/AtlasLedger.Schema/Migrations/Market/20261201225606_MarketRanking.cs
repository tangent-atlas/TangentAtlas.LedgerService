using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AtlasLedger.Schema.Migrations.Market;

/// <inheritdoc />
public partial class _20261201225606_MarketRanking : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Ranking",
            schema: "market",
            columns: table => new
            {
                IndexCode = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                RankingDay = table.Column<DateOnly>(type: "date", nullable: false),
                Rank = table.Column<int>(type: "int", nullable: false),
                TradingDay = table.Column<DateOnly>(type: "date", nullable: false),
                Code = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                Cik = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                Exchange = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                MarketValue = table.Column<decimal>(type: "decimal(24,2)", precision: 24, scale: 2, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Ranking", x => new { x.IndexCode, x.RankingDay, x.Rank });
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Ranking",
            schema: "market");
    }
}
