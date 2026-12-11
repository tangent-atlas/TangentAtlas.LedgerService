using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TangentAtlas.PlayMoney.Service.Storage.Migrations;

/// <inheritdoc />
public partial class _20261210232034_Initial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Account",
            columns: table => new
            {
                AccountNumber = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Name = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                CustomerId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Cash = table.Column<decimal>(type: "decimal(28,10)", precision: 28, scale: 10, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Account", x => x.AccountNumber);
            });

        migrationBuilder.CreateTable(
            name: "Counter",
            columns: table => new
            {
                Name = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Value = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Counter", x => x.Name);
            });

        migrationBuilder.CreateTable(
            name: "Customer",
            columns: table => new
            {
                CustomerId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                CustomerKey = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                TokenHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Customer", x => x.CustomerId);
            });

        migrationBuilder.CreateTable(
            name: "DailyClose",
            columns: table => new
            {
                SecurityId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Day = table.Column<DateOnly>(type: "date", nullable: false),
                Close = table.Column<decimal>(type: "decimal(28,10)", precision: 28, scale: 10, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DailyClose", x => new { x.SecurityId, x.Day });
            });

        migrationBuilder.CreateTable(
            name: "Execution",
            columns: table => new
            {
                ExecutionId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                OrderId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Quantity = table.Column<decimal>(type: "decimal(28,10)", precision: 28, scale: 10, nullable: false),
                Price = table.Column<decimal>(type: "decimal(28,10)", precision: 28, scale: 10, nullable: false),
                Time = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Execution", x => x.ExecutionId);
            });

        migrationBuilder.CreateTable(
            name: "Order",
            columns: table => new
            {
                OrderId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                AccountNumber = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                ClientOrderId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                SecurityId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Side = table.Column<int>(type: "int", nullable: false),
                Quantity = table.Column<decimal>(type: "decimal(28,10)", precision: 28, scale: 10, nullable: false),
                Type = table.Column<int>(type: "int", nullable: false),
                Duration = table.Column<int>(type: "int", nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                EnteredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                Reason = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                FillPartly = table.Column<bool>(type: "bit", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Order", x => x.OrderId);
            });

        migrationBuilder.CreateTable(
            name: "Position",
            columns: table => new
            {
                AccountNumber = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                SecurityId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Quantity = table.Column<decimal>(type: "decimal(28,10)", precision: 28, scale: 10, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Position", x => new { x.AccountNumber, x.SecurityId });
            });

        migrationBuilder.CreateTable(
            name: "Price",
            columns: table => new
            {
                SecurityId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Last = table.Column<decimal>(type: "decimal(28,10)", precision: 28, scale: 10, nullable: false),
                Close = table.Column<decimal>(type: "decimal(28,10)", precision: 28, scale: 10, nullable: true),
                Time = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Price", x => x.SecurityId);
            });

        migrationBuilder.CreateTable(
            name: "Security",
            columns: table => new
            {
                SecurityId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Symbol = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Name = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                Kind = table.Column<int>(type: "int", nullable: false),
                Exchange = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Currency = table.Column<string>(type: "nvarchar(8)", maxLength: 8, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Security", x => x.SecurityId);
            });

        migrationBuilder.CreateTable(
            name: "Transaction",
            columns: table => new
            {
                TransactionId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                AccountNumber = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Kind = table.Column<int>(type: "int", nullable: false),
                TradeDate = table.Column<DateOnly>(type: "date", nullable: false),
                SettlementDate = table.Column<DateOnly>(type: "date", nullable: true),
                SecurityId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                Quantity = table.Column<decimal>(type: "decimal(28,10)", precision: 28, scale: 10, nullable: false),
                Amount = table.Column<decimal>(type: "decimal(28,10)", precision: 28, scale: 10, nullable: false),
                Fees = table.Column<decimal>(type: "decimal(28,10)", precision: 28, scale: 10, nullable: false),
                OrderId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                Description = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                Time = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                RequestKey = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Transaction", x => x.TransactionId);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Account");

        migrationBuilder.DropTable(
            name: "Counter");

        migrationBuilder.DropTable(
            name: "Customer");

        migrationBuilder.DropTable(
            name: "DailyClose");

        migrationBuilder.DropTable(
            name: "Execution");

        migrationBuilder.DropTable(
            name: "Order");

        migrationBuilder.DropTable(
            name: "Position");

        migrationBuilder.DropTable(
            name: "Price");

        migrationBuilder.DropTable(
            name: "Security");

        migrationBuilder.DropTable(
            name: "Transaction");
    }
}
