<#
.SYNOPSIS
    Copies the TA500 rankings kept in one ledger database (market.Ranking) to another: by default from the PC's to
    production's.

.DESCRIPTION
    Show-Ranking.ps1 -Store builds the rankings from EODHD and keeps them in the PC's database.  This copies them as they
    are, row for row, so production's portfolio pages and trading use exactly the rankings checked here, without asking
    EODHD again.  Each ranking day copied replaces what the target kept for that day, in one transaction.

    Signs in to the target with your Azure CLI sign-in (az login); you need write access to its market schema and a
    firewall rule for your address.  The ledger reads the rankings again within 30 minutes.

.PARAMETER Source
    The database the rankings come from (default: the PC's ledger database).

.PARAMETER Server
    The target's SQL server (default: production's).

.PARAMETER Database
    The target database (default: production's ledger database).

.PARAMETER Since
    Copy only ranking days on or after this day (default: all of them).

.EXAMPLE
    .\tools\Copy-Rankings.ps1
    Every ranking on the PC, copied to production.

.EXAMPLE
    .\tools\Copy-Rankings.ps1 -Since 2026-12-11
    Only the newest quarterly ranking.
#>
[CmdletBinding()]
param(
    [string]$Source = 'Server=localhost;Database=AtlasLedger;Integrated Security=True;TrustServerCertificate=True',
    [string]$Server = 'sql-tangentatlas-prod.database.windows.net',
    [string]$Database = 'sqldb-ledger-prod',
    [datetime]$Since = '1900-01-01'
)

$ErrorActionPreference = 'Stop'
$indexCode = 'TA500'

# Read the source's rankings.
$rows = New-Object System.Data.DataTable
$source = New-Object System.Data.SqlClient.SqlConnection $Source
try {
    $source.Open()
    $command = $source.CreateCommand()
    $command.CommandText = 'SELECT IndexCode, RankingDay, [Rank], TradingDay, Code, Cik, Name, Exchange, MarketValue FROM market.Ranking WHERE IndexCode = @index AND RankingDay >= @since ORDER BY RankingDay, [Rank]'
    [void]$command.Parameters.AddWithValue('@index', $indexCode)
    [void]$command.Parameters.Add('@since', [System.Data.SqlDbType]::Date)
    $command.Parameters['@since'].Value = $Since.Date
    $reader = $command.ExecuteReader()
    $rows.Load($reader)
}
finally {
    $source.Dispose()
}

$days = @($rows.Rows | ForEach-Object { ([datetime]$_.RankingDay).Date } | Sort-Object -Unique)
if ($days.Count -eq 0) {
    throw "The source keeps no $indexCode rankings on or after $($Since.ToString('yyyy-MM-dd'))."
}

Write-Host "Copying $($days.Count) rankings ($($rows.Rows.Count) rows, $($days[0].ToString('yyyy-MM-dd')) to $($days[-1].ToString('yyyy-MM-dd'))) to $Server/$Database..."

# Write them to the target, signed in as the Azure CLI's user.
$token = az account get-access-token --resource https://database.windows.net/ --query accessToken --output tsv
if ($LASTEXITCODE -ne 0 -or -not $token) {
    throw 'No Azure CLI sign-in: run az login first.'
}

$target = New-Object System.Data.SqlClient.SqlConnection "Server=tcp:$Server,1433;Database=$Database;Encrypt=True;TrustServerCertificate=False;Connect Timeout=60"
$target.AccessToken = $token
try {
    $target.Open()
    $transaction = $target.BeginTransaction()
    $delete = $target.CreateCommand()
    $delete.Transaction = $transaction
    $delete.CommandText = 'DELETE FROM market.Ranking WHERE IndexCode = @index AND RankingDay = @day'
    [void]$delete.Parameters.AddWithValue('@index', $indexCode)
    [void]$delete.Parameters.Add('@day', [System.Data.SqlDbType]::Date)
    $replaced = 0
    foreach ($day in $days) {
        $delete.Parameters['@day'].Value = $day
        $replaced += $delete.ExecuteNonQuery()
    }

    $copy = New-Object System.Data.SqlClient.SqlBulkCopy($target, [System.Data.SqlClient.SqlBulkCopyOptions]::Default, $transaction)
    $copy.DestinationTableName = 'market.Ranking'
    foreach ($column in $rows.Columns) {
        [void]$copy.ColumnMappings.Add($column.ColumnName, $column.ColumnName)
    }

    $copy.WriteToServer($rows)
    $transaction.Commit()

    $count = $target.CreateCommand()
    $count.CommandText = 'SELECT COUNT(DISTINCT RankingDay), COUNT(*), MIN(RankingDay), MAX(RankingDay) FROM market.Ranking WHERE IndexCode = @index'
    [void]$count.Parameters.AddWithValue('@index', $indexCode)
    $result = $count.ExecuteReader()
    [void]$result.Read()
    Write-Host "Done: replaced $replaced rows. The target now keeps $($result.GetInt32(0)) rankings ($($result.GetInt32(1)) rows, $($result.GetDateTime(2).ToString('yyyy-MM-dd')) to $($result.GetDateTime(3).ToString('yyyy-MM-dd')))."
    $result.Dispose()
}
finally {
    $target.Dispose()
}
