using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TangentAtlas.PlayMoney.Service.Storage.Migrations;

/// <inheritdoc />
public partial class _20261211161720_DailyVolume : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "Volume",
            table: "DailyClose",
            type: "bigint",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Volume",
            table: "DailyClose");
    }
}
