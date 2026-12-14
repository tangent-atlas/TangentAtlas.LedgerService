using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AtlasLedger.Schema.Migrations.Eodhd;

/// <inheritdoc />
public partial class _20261214172817_MarketArchive : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "eodhd");

        migrationBuilder.CreateTable(
            name: "Coverage",
            schema: "eodhd",
            columns: table => new
            {
                Series = table.Column<int>(type: "int", nullable: false),
                Code = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                Exchange = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                From = table.Column<DateOnly>(type: "date", nullable: false),
                Through = table.Column<DateOnly>(type: "date", nullable: false),
                CheckedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                WholeAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Coverage", x => new { x.Series, x.Code, x.Exchange });
            });

        migrationBuilder.CreateTable(
            name: "DailyBar",
            schema: "eodhd",
            columns: table => new
            {
                Code = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                Exchange = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                Date = table.Column<DateOnly>(type: "date", nullable: false),
                FetchedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                Open = table.Column<decimal>(type: "decimal(19,6)", precision: 19, scale: 6, nullable: false),
                High = table.Column<decimal>(type: "decimal(19,6)", precision: 19, scale: 6, nullable: false),
                Low = table.Column<decimal>(type: "decimal(19,6)", precision: 19, scale: 6, nullable: false),
                Close = table.Column<decimal>(type: "decimal(19,6)", precision: 19, scale: 6, nullable: false),
                AdjustedClose = table.Column<decimal>(type: "decimal(19,6)", precision: 19, scale: 6, nullable: false),
                Volume = table.Column<long>(type: "bigint", nullable: false),
                IsRemoved = table.Column<bool>(type: "bit", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DailyBar", x => new { x.Code, x.Exchange, x.Date, x.FetchedAt });
            });

        migrationBuilder.CreateTable(
            name: "Dividend",
            schema: "eodhd",
            columns: table => new
            {
                Code = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                Exchange = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                ExDate = table.Column<DateOnly>(type: "date", nullable: false),
                FetchedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                Value = table.Column<decimal>(type: "decimal(19,6)", precision: 19, scale: 6, nullable: false),
                UnadjustedValue = table.Column<decimal>(type: "decimal(19,6)", precision: 19, scale: 6, nullable: false),
                Currency = table.Column<string>(type: "nvarchar(8)", maxLength: 8, nullable: false),
                DeclarationDate = table.Column<DateOnly>(type: "date", nullable: true),
                RecordDate = table.Column<DateOnly>(type: "date", nullable: true),
                PaymentDate = table.Column<DateOnly>(type: "date", nullable: true),
                Period = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                IsRemoved = table.Column<bool>(type: "bit", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Dividend", x => new { x.Code, x.Exchange, x.ExDate, x.FetchedAt });
            });

        migrationBuilder.CreateTable(
            name: "Fetch",
            schema: "eodhd",
            columns: table => new
            {
                Endpoint = table.Column<string>(type: "nvarchar(48)", maxLength: 48, nullable: false),
                Request = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                FetchedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                Day = table.Column<DateOnly>(type: "date", nullable: true),
                Calls = table.Column<int>(type: "int", nullable: false),
                Rows = table.Column<int>(type: "int", nullable: false),
                Added = table.Column<int>(type: "int", nullable: false),
                Outcome = table.Column<int>(type: "int", nullable: false),
                Message = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Fetch", x => new { x.Endpoint, x.Request, x.FetchedAt });
            });

        migrationBuilder.CreateTable(
            name: "Fundamentals",
            schema: "eodhd",
            columns: table => new
            {
                Code = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                Exchange = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                FetchedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                Sections = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                BodyHash = table.Column<byte[]>(type: "binary(32)", nullable: false),
                Body = table.Column<byte[]>(type: "varbinary(max)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Fundamentals", x => new { x.Code, x.Exchange, x.FetchedAt });
            });

        migrationBuilder.CreateTable(
            name: "Listing",
            schema: "eodhd",
            columns: table => new
            {
                Code = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                Exchange = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                FetchedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                Name = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                Venue = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                Country = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Currency = table.Column<string>(type: "nvarchar(8)", maxLength: 8, nullable: false),
                Type = table.Column<string>(type: "nvarchar(48)", maxLength: 48, nullable: false),
                Isin = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: true),
                IsDelisted = table.Column<bool>(type: "bit", nullable: false),
                IsRemoved = table.Column<bool>(type: "bit", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Listing", x => new { x.Code, x.Exchange, x.FetchedAt });
            });

        migrationBuilder.CreateTable(
            name: "Rate",
            schema: "eodhd",
            columns: table => new
            {
                Code = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                Date = table.Column<DateOnly>(type: "date", nullable: false),
                FetchedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                Rate = table.Column<decimal>(type: "decimal(9,6)", precision: 9, scale: 6, nullable: false),
                IsRemoved = table.Column<bool>(type: "bit", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Rate", x => new { x.Code, x.Date, x.FetchedAt });
            });

        migrationBuilder.CreateTable(
            name: "ShareCount",
            schema: "eodhd",
            columns: table => new
            {
                Code = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                Exchange = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                PeriodEnd = table.Column<DateOnly>(type: "date", nullable: false),
                Period = table.Column<int>(type: "int", nullable: false),
                FetchedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                Shares = table.Column<decimal>(type: "decimal(24,4)", precision: 24, scale: 4, nullable: false),
                IsRemoved = table.Column<bool>(type: "bit", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ShareCount", x => new { x.Code, x.Exchange, x.PeriodEnd, x.Period, x.FetchedAt });
            });

        migrationBuilder.CreateTable(
            name: "Split",
            schema: "eodhd",
            columns: table => new
            {
                Code = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                Exchange = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                Date = table.Column<DateOnly>(type: "date", nullable: false),
                FetchedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                Ratio = table.Column<string>(type: "nvarchar(48)", maxLength: 48, nullable: false),
                IsRemoved = table.Column<bool>(type: "bit", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Split", x => new { x.Code, x.Exchange, x.Date, x.FetchedAt });
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Coverage",
            schema: "eodhd");

        migrationBuilder.DropTable(
            name: "DailyBar",
            schema: "eodhd");

        migrationBuilder.DropTable(
            name: "Dividend",
            schema: "eodhd");

        migrationBuilder.DropTable(
            name: "Fetch",
            schema: "eodhd");

        migrationBuilder.DropTable(
            name: "Fundamentals",
            schema: "eodhd");

        migrationBuilder.DropTable(
            name: "Listing",
            schema: "eodhd");

        migrationBuilder.DropTable(
            name: "Rate",
            schema: "eodhd");

        migrationBuilder.DropTable(
            name: "ShareCount",
            schema: "eodhd");

        migrationBuilder.DropTable(
            name: "Split",
            schema: "eodhd");
    }
}
