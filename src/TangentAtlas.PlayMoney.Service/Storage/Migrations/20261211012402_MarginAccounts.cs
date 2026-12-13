using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TangentAtlas.PlayMoney.Service.Storage.Migrations;

/// <inheritdoc />
public partial class _20261211012402_MarginAccounts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "IsMargin",
            table: "Account",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<decimal>(
            name: "MarginLimit",
            table: "Account",
            type: "decimal(28,10)",
            precision: 28,
            scale: 10,
            nullable: false,
            defaultValue: 0m);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "IsMargin",
            table: "Account");

        migrationBuilder.DropColumn(
            name: "MarginLimit",
            table: "Account");
    }
}
