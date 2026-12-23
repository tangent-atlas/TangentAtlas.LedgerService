using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AtlasLedger.Schema.Migrations.Community;

/// <inheritdoc />
public partial class _20261223175634_DisplayNames : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "PublicName",
            schema: "community",
            table: "Entry");

        migrationBuilder.DropColumn(
            name: "PublicName",
            schema: "community",
            table: "ConsentLog");

        migrationBuilder.AddColumn<string>(
            name: "DisplayName",
            schema: "community",
            table: "Profile",
            type: "nvarchar(24)",
            maxLength: 24,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "NameClaim",
            schema: "community",
            columns: table => new
            {
                NameKey = table.Column<string>(type: "nvarchar(48)", maxLength: 48, nullable: false, collation: "Latin1_General_BIN2"),
                ProfileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_NameClaim", x => x.NameKey);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "NameClaim",
            schema: "community");

        migrationBuilder.DropColumn(
            name: "DisplayName",
            schema: "community",
            table: "Profile");

        migrationBuilder.AddColumn<string>(
            name: "PublicName",
            schema: "community",
            table: "Entry",
            type: "nvarchar(32)",
            maxLength: 32,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "PublicName",
            schema: "community",
            table: "ConsentLog",
            type: "nvarchar(32)",
            maxLength: 32,
            nullable: false,
            defaultValue: "");
    }
}
