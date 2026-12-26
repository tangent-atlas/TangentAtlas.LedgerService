using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TangentAtlas.PlayMoney.Service.Storage.Migrations;

/// <summary>
/// Puts what was saved before prices were read in whole cents (December 26) on the same footing: the closes and prices kept, and
/// the money of trades settled before December 23, which could carry a fraction of a cent.  Each account's cash moves by exactly
/// what its transactions did, so it agrees with the ledger, which rounded each trade.  The price a past trade filled at stays as
/// it was: the ledger's record of the trade has it too.
/// </summary>
public partial class _20261226165241_WholeCents : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            UPDATE [DailyClose] SET [Close] = ROUND([Close], CASE WHEN [Close] >= 1 THEN 2 ELSE 4 END)
            WHERE [Close] <> ROUND([Close], CASE WHEN [Close] >= 1 THEN 2 ELSE 4 END);
            """);
        migrationBuilder.Sql(
            """
            UPDATE [Price] SET
                [Last] = ROUND([Last], CASE WHEN [Last] >= 1 THEN 2 ELSE 4 END),
                [Close] = ROUND([Close], CASE WHEN [Close] >= 1 THEN 2 ELSE 4 END);
            """);
        migrationBuilder.Sql(
            """
            UPDATE account SET [Cash] = account.[Cash] + fraction.[Amount]
            FROM [Account] AS account
            INNER JOIN (
                SELECT [AccountNumber], SUM(ROUND([Amount], 2) - [Amount]) AS [Amount]
                FROM [Transaction]
                WHERE [Amount] <> ROUND([Amount], 2)
                GROUP BY [AccountNumber]) AS fraction ON fraction.[AccountNumber] = account.[AccountNumber];
            """);
        migrationBuilder.Sql(
            """
            UPDATE [Transaction] SET [Amount] = ROUND([Amount], 2) WHERE [Amount] <> ROUND([Amount], 2);
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The fractions are gone, and nothing needs them back.
    }
}
