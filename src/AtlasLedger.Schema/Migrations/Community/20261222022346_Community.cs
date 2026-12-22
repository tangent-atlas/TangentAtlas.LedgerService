using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AtlasLedger.Schema.Migrations.Community;

/// <inheritdoc />
public partial class _20261222022346_Community : Migration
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
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Avatar",
            schema: "community");

        migrationBuilder.DropTable(
            name: "ConsentLog",
            schema: "community");

        migrationBuilder.DropTable(
            name: "Entry",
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
    }
}
