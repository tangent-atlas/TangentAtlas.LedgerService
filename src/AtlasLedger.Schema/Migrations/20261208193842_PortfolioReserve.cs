using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AtlasLedger.Schema.Migrations;

/// <inheritdoc />
public partial class _20261208193842_PortfolioReserve : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // The reserve asset moves from the personal index to the portfolio (founder, December 8, 2026): it depends on the
        // broker, which is the portfolio's, and a model may be shared.
        migrationBuilder.AddColumn<Guid>(
            name: "ReserveAssetId",
            schema: "dbo",
            table: "Portfolio",
            type: "uniqueidentifier",
            nullable: true);

        // Each portfolio a personal index governs keeps the reserve it had, when that was a security.  A reserve that was cash
        // becomes none: none is the trading broker's own cash, the same for Play Money and better for a portfolio that moves
        // to a dollar broker.
        migrationBuilder.Sql(
            """
            UPDATE p SET ReserveAssetId = x.ReserveAssetId
            FROM dbo.Portfolio AS p
            JOIN dbo.IndexModel AS x ON x.TenantId = p.TenantId AND x.ModelId = p.ModelId
            JOIN dbo.Asset AS a ON a.TenantId = x.TenantId AND a.AssetId = x.ReserveAssetId
            WHERE a.AssetType <> 0;
            """);

        migrationBuilder.DropColumn(
            name: "ReserveAssetId",
            schema: "dbo",
            table: "IndexModel");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ReserveAssetId",
            schema: "dbo",
            table: "Portfolio");

        migrationBuilder.AddColumn<Guid>(
            name: "ReserveAssetId",
            schema: "dbo",
            table: "IndexModel",
            type: "uniqueidentifier",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));
    }
}
