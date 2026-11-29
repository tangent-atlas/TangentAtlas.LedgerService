using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AtlasLedger.Schema.Migrations;

/// <inheritdoc />
public partial class _20261125024157_Currencies : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropPrimaryKey(
            name: "PK_Symbol",
            schema: "dbo",
            table: "Symbol");

        migrationBuilder.DropColumn(
            name: "Currency",
            schema: "dbo",
            table: "Account");

        migrationBuilder.AddColumn<string>(
            name: "Currency",
            schema: "dbo",
            table: "Symbol",
            type: "nvarchar(3)",
            maxLength: 3,
            nullable: false,
            defaultValue: "");

        // A security's currency is part of its name: a currency's symbol is in its own currency, a ticker in its asset's
        // quote currency; an account number has none.
        migrationBuilder.Sql("UPDATE [dbo].[Symbol] SET [Currency] = LEFT([Code], 3) WHERE [Scheme] = N'Currency';");
        migrationBuilder.Sql("UPDATE [s] SET [Currency] = [a].[QuoteCurrency] FROM [dbo].[Symbol] AS [s] INNER JOIN [dbo].[Asset] AS [a] ON [a].[TenantId] = [s].[TenantId] AND [a].[AssetId] = [s].[NodeId] WHERE [s].[Scheme] NOT IN (N'Currency', N'Custodian');");

        migrationBuilder.AddColumn<string>(
            name: "BaseCurrency",
            schema: "dbo",
            table: "Portfolio",
            type: "nvarchar(3)",
            maxLength: 3,
            nullable: true);

        migrationBuilder.AddPrimaryKey(
            name: "PK_Symbol",
            schema: "dbo",
            table: "Symbol",
            columns: new[] { "TenantId", "Scheme", "Code", "Currency" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropPrimaryKey(
            name: "PK_Symbol",
            schema: "dbo",
            table: "Symbol");

        migrationBuilder.DropColumn(
            name: "Currency",
            schema: "dbo",
            table: "Symbol");

        migrationBuilder.DropColumn(
            name: "BaseCurrency",
            schema: "dbo",
            table: "Portfolio");

        migrationBuilder.AddColumn<string>(
            name: "Currency",
            schema: "dbo",
            table: "Account",
            type: "nvarchar(3)",
            maxLength: 3,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddPrimaryKey(
            name: "PK_Symbol",
            schema: "dbo",
            table: "Symbol",
            columns: new[] { "TenantId", "Scheme", "Code" });
    }
}
