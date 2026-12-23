using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AtlasLedger.Schema.Migrations.Community;

/// <inheritdoc />
public partial class _20261222230549_PortfolioNamesOnly : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "NameClaim",
            schema: "community");

        migrationBuilder.DropColumn(
            name: "DisplayName",
            schema: "community",
            table: "Profile");

        migrationBuilder.DropColumn(
            name: "NameChangedAt",
            schema: "community",
            table: "Profile");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "DisplayName",
            schema: "community",
            table: "Profile",
            type: "nvarchar(24)",
            maxLength: 24,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "NameChangedAt",
            schema: "community",
            table: "Profile",
            type: "datetimeoffset",
            nullable: false,
            defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

        migrationBuilder.CreateTable(
            name: "NameClaim",
            schema: "community",
            columns: table => new
            {
                NameKey = table.Column<string>(type: "nvarchar(48)", maxLength: 48, nullable: false, collation: "Latin1_General_BIN2"),
                ProfileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ReservedUntil = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_NameClaim", x => x.NameKey);
            });
    }
}
