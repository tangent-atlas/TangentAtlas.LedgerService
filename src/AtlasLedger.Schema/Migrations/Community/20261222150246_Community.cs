using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AtlasLedger.Schema.Migrations.Community;

/// <inheritdoc />
public partial class _20261222150246_Community : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "community");

        migrationBuilder.CreateTable(
            name: "Avatar",
            schema: "community",
            columns: table => new
            {
                AvatarId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ProfileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Png = table.Column<byte[]>(type: "varbinary(max)", nullable: false),
                UploadedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Avatar", x => x.AvatarId);
            });

        migrationBuilder.CreateTable(
            name: "Board",
            schema: "community",
            columns: table => new
            {
                BoardDate = table.Column<DateOnly>(type: "date", nullable: false),
                IsFinal = table.Column<bool>(type: "bit", nullable: false),
                PostedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Board", x => x.BoardDate);
            });

        migrationBuilder.CreateTable(
            name: "ConsentLog",
            schema: "community",
            columns: table => new
            {
                ConsentLogId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ProfileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                Action = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PortfolioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PublicName = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                Wording = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ConsentLog", x => x.ConsentLogId);
            });

        migrationBuilder.CreateTable(
            name: "Entry",
            schema: "community",
            columns: table => new
            {
                ProfileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PortfolioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PublicName = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                PublishedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Entry", x => x.ProfileId);
            });

        migrationBuilder.CreateTable(
            name: "EntryDay",
            schema: "community",
            columns: table => new
            {
                ProfileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Date = table.Column<DateOnly>(type: "date", nullable: false),
                Return = table.Column<decimal>(type: "decimal(18,10)", precision: 18, scale: 10, nullable: false),
                RiskFreeReturn = table.Column<decimal>(type: "decimal(18,10)", precision: 18, scale: 10, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EntryDay", x => new { x.ProfileId, x.Date });
            });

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

        migrationBuilder.CreateTable(
            name: "Profile",
            schema: "community",
            columns: table => new
            {
                ProfileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                DisplayName = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                AvatarId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                NameChangedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Profile", x => x.ProfileId);
            });

        migrationBuilder.CreateTable(
            name: "ProfileIdentity",
            schema: "community",
            columns: table => new
            {
                Issuer = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false, collation: "Latin1_General_BIN2"),
                Subject = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false, collation: "Latin1_General_BIN2"),
                ProfileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ProfileIdentity", x => new { x.Issuer, x.Subject });
            });

        migrationBuilder.CreateTable(
            name: "Standing",
            schema: "community",
            columns: table => new
            {
                BoardDate = table.Column<DateOnly>(type: "date", nullable: false),
                ProfileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                SharpeRatio = table.Column<decimal>(type: "decimal(28,6)", precision: 28, scale: 6, nullable: true),
                TotalReturn = table.Column<decimal>(type: "decimal(28,6)", precision: 28, scale: 6, nullable: true),
                Volatility = table.Column<decimal>(type: "decimal(28,6)", precision: 28, scale: 6, nullable: true),
                MaximumDrawdown = table.Column<decimal>(type: "decimal(28,6)", precision: 28, scale: 6, nullable: true),
                Days = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Standing", x => new { x.BoardDate, x.ProfileId });
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Avatar",
            schema: "community");

        migrationBuilder.DropTable(
            name: "Board",
            schema: "community");

        migrationBuilder.DropTable(
            name: "ConsentLog",
            schema: "community");

        migrationBuilder.DropTable(
            name: "Entry",
            schema: "community");

        migrationBuilder.DropTable(
            name: "EntryDay",
            schema: "community");

        migrationBuilder.DropTable(
            name: "NameClaim",
            schema: "community");

        migrationBuilder.DropTable(
            name: "Profile",
            schema: "community");

        migrationBuilder.DropTable(
            name: "ProfileIdentity",
            schema: "community");

        migrationBuilder.DropTable(
            name: "Standing",
            schema: "community");
    }
}
