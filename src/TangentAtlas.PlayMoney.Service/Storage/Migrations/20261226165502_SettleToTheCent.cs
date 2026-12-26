using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TangentAtlas.PlayMoney.Service.Storage.Migrations;

/// <inheritdoc />
public partial class _20261226165502_SettleToTheCent : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CorporateAction",
            columns: table => new
            {
                SecurityId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Day = table.Column<DateOnly>(type: "date", nullable: false),
                Kind = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CorporateAction", x => new { x.SecurityId, x.Day, x.Kind });
            });

        // The dividends (2) and splits (8) already applied, so that a load later today doesn't apply today's again.
        migrationBuilder.Sql("""
            INSERT INTO [CorporateAction] ([SecurityId], [Day], [Kind])
            SELECT DISTINCT [SecurityId], [TradeDate], [Kind] FROM [Transaction] WHERE [Kind] IN (2, 8) AND [SecurityId] IS NOT NULL;
            """);

        // Trades booked with a fraction of a cent, before December 23, 2026: the amount becomes what a broker would have moved,
        // the account's cash moves with it, and the transaction says what it was.  The price each filled at is left as it was.
        migrationBuilder.Sql("""
            UPDATE a SET a.[Cash] = a.[Cash] + r.[Difference]
            FROM [Account] a
            JOIN (SELECT [AccountNumber], SUM(ROUND([Amount], 2) - [Amount]) AS [Difference] FROM [Transaction] WHERE [Amount] <> ROUND([Amount], 2) GROUP BY [AccountNumber]) r
                ON r.[AccountNumber] = a.[AccountNumber];
            UPDATE [Transaction]
            SET [Description] = LEFT(CONCAT([Description], N' (rounded to the cent from ', FORMAT([Amount], '0.00########', 'en-US'), N')'), 400), [Amount] = ROUND([Amount], 2)
            WHERE [Amount] <> ROUND([Amount], 2);
            """);

        // A dividend paid again when the Brokerage restarted on its day: each extra payment is taken back by a transaction of its
        // own, which the ledger imports as it did the payment, so the two still agree.
        migrationBuilder.Sql("""
            DECLARE @now datetimeoffset = SYSDATETIMEOFFSET() AT TIME ZONE 'UTC';
            DECLARE @today date = CAST(@now AT TIME ZONE 'Eastern Standard Time' AS date);
            DECLARE @extra TABLE ([TransactionId] nvarchar(64), [AccountNumber] nvarchar(64), [SecurityId] nvarchar(64), [Amount] decimal(28, 10));
            INSERT INTO @extra
            SELECT [TransactionId], [AccountNumber], [SecurityId], [Amount]
            FROM (SELECT *, ROW_NUMBER() OVER (PARTITION BY [AccountNumber], [SecurityId], [TradeDate], [Amount], [Description] ORDER BY [Time], [TransactionId]) AS [Payment] FROM [Transaction] WHERE [Kind] = 2) p
            WHERE [Payment] > 1;
            INSERT INTO [Transaction] ([TransactionId], [AccountNumber], [Kind], [TradeDate], [SettlementDate], [SecurityId], [Quantity], [Amount], [Fees], [OrderId], [Description], [Time], [RequestKey])
            SELECT CONCAT([TransactionId], N'-R'), [AccountNumber], 2, @today, @today, [SecurityId], 0, -[Amount], 0, NULL, CONCAT(N'Takes back ', [TransactionId], N': the same dividend, paid twice'), @now, NULL FROM @extra;
            UPDATE a SET a.[Cash] = a.[Cash] - e.[Amount]
            FROM [Account] a
            JOIN (SELECT [AccountNumber], SUM([Amount]) AS [Amount] FROM @extra GROUP BY [AccountNumber]) e ON e.[AccountNumber] = a.[AccountNumber];
            """);

        // The last prices and the closes kept, as the feed now gives them.
        migrationBuilder.Sql("""
            UPDATE [Price]
            SET [Last] = CASE WHEN [Last] >= 1 THEN ROUND([Last], 2) WHEN [Last] >= 0.0001 THEN ROUND([Last], 4) ELSE [Last] END,
                [Close] = CASE WHEN [Close] >= 1 THEN ROUND([Close], 2) WHEN [Close] >= 0.0001 THEN ROUND([Close], 4) ELSE [Close] END;
            UPDATE [DailyClose]
            SET [Close] = ROUND([Close], CASE WHEN [Close] >= 1 THEN 2 ELSE 4 END)
            WHERE [Close] >= 0.0001 AND [Close] <> ROUND([Close], CASE WHEN [Close] >= 1 THEN 2 ELSE 4 END);
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CorporateAction");
    }
}
