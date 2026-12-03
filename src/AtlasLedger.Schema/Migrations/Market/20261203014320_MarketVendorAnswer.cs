using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AtlasLedger.Schema.Migrations.Market;

/// <inheritdoc />
public partial class _20261203014320_MarketVendorAnswer : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "VendorAnswer",
            schema: "market",
            columns: table => new
            {
                Source = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                Request = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                FetchedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                Body = table.Column<byte[]>(type: "varbinary(max)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_VendorAnswer", x => new { x.Source, x.Request, x.FetchedAt });
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "VendorAnswer",
            schema: "market");
    }
}
