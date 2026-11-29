using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AtlasLedger.Schema.Migrations;

/// <inheritdoc />
public partial class _20261128141217_ModelLinesChartsAndStars : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RenameColumn(
            name: "PortfolioId",
            schema: "dbo",
            table: "Favorite",
            newName: "NodeId");

        migrationBuilder.AlterColumn<decimal>(
            name: "Fraction",
            schema: "dbo",
            table: "Weight",
            type: "decimal(9,6)",
            precision: 9,
            scale: 6,
            nullable: true,
            oldClrType: typeof(decimal),
            oldType: "decimal(9,6)",
            oldPrecision: 9,
            oldScale: 6);

        migrationBuilder.CreateTable(
            name: "ChartMember",
            schema: "dbo",
            columns: table => new
            {
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ChartId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                NodeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Position = table.Column<int>(type: "int", nullable: false),
                RowVersion = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ChartMember", x => new { x.TenantId, x.ChartId, x.NodeId });
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ChartMember",
            schema: "dbo");

        migrationBuilder.RenameColumn(
            name: "NodeId",
            schema: "dbo",
            table: "Favorite",
            newName: "PortfolioId");

        migrationBuilder.AlterColumn<decimal>(
            name: "Fraction",
            schema: "dbo",
            table: "Weight",
            type: "decimal(9,6)",
            precision: 9,
            scale: 6,
            nullable: false,
            defaultValue: 0m,
            oldClrType: typeof(decimal),
            oldType: "decimal(9,6)",
            oldPrecision: 9,
            oldScale: 6,
            oldNullable: true);
    }
}
