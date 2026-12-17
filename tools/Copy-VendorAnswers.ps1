<#
.SYNOPSIS
    Copies the vendor answers kept in production's ledger database (market.VendorAnswer: EODHD's and the SEC's) to the
    PC's, so a past day can be ranked again on the PC with Show-Ranking.ps1 -Offline, at no cost in EODHD calls.

.DESCRIPTION
    Production keeps the EODHD answers its rankings were built from (every ranking day since 2021); the PC may keep only
    recent ones.  This reads production (read-only) and adds to the PC's database every answer it doesn't have yet, matched
    on source, request and the time it was fetched.  Nothing is changed or deleted on either side.

    Signs in to production with your Azure CLI sign-in (az login), as Copy-Rankings.ps1 does; you need read access to its
    market schema and a firewall rule for your address.

.PARAMETER Server
    The SQL server the answers come from (default: production's).

.PARAMETER Database
    The database the answers come from (default: production's ledger database).

.PARAMETER Target
    The database the answers are added to (default: the PC's ledger database).

.PARAMETER Source
    Which vendor's answers to copy (default: EODHD and SEC).

.EXAMPLE
    .\tools\Copy-VendorAnswers.ps1
    Every answer production keeps that the PC doesn't, then: .\tools\Show-Ranking.ps1 -Since 2021 -Quality -Offline -Store
#>
[CmdletBinding()]
param(
    [string]$Server = 'sql-tangentatlas-prod.database.windows.net',
    [string]$Database = 'sqldb-ledger-prod',
    [string]$Target = 'Server=localhost;Database=AtlasLedger;Integrated Security=True;TrustServerCertificate=True',
    [ValidateSet('EODHD', 'SEC')][string[]]$Source = @('EODHD', 'SEC')
)

$ErrorActionPreference = 'Stop'

$token = az account get-access-token --resource https://database.windows.net/ --query accessToken --output tsv
if ($LASTEXITCODE -ne 0 -or -not $token) {
    throw 'No Azure CLI sign-in: run az login first.'
}

$from = New-Object System.Data.SqlClient.SqlConnection "Server=tcp:$Server,1433;Database=$Database;Encrypt=True;TrustServerCertificate=False;Connect Timeout=60"
$from.AccessToken = $token
$to = New-Object System.Data.SqlClient.SqlConnection $Target
try {
    $from.Open()
    $to.Open()

    $before = $to.CreateCommand()
    $before.CommandText = 'SELECT COUNT(*) FROM market.VendorAnswer'
    $had = [int]$before.ExecuteScalar()

    $make = $to.CreateCommand()
    $make.CommandText = 'CREATE TABLE #Incoming (Source nvarchar(16) NOT NULL, Request nvarchar(400) NOT NULL, FetchedAt datetime2(3) NOT NULL, Body varbinary(max) NOT NULL);'
    [void]$make.ExecuteNonQuery()

    foreach ($vendor in $Source) {
        $read = $from.CreateCommand()
        $read.CommandTimeout = 1800
        $read.CommandText = 'SELECT Source, Request, FetchedAt, Body FROM market.VendorAnswer WHERE Source = @source'
        [void]$read.Parameters.AddWithValue('@source', $vendor)
        $reader = $read.ExecuteReader()
        try {
            # Streamed: the answers can run to hundreds of megabytes.
            $bulk = New-Object System.Data.SqlClient.SqlBulkCopy($to)
            $bulk.DestinationTableName = '#Incoming'
            $bulk.BulkCopyTimeout = 3600
            $bulk.BatchSize = 500
            $bulk.EnableStreaming = $true
            $bulk.WriteToServer($reader)
        }
        finally {
            $reader.Dispose()
        }

        $count = $to.CreateCommand()
        $count.CommandText = 'SELECT COUNT(*) FROM #Incoming WHERE Source = @source'
        [void]$count.Parameters.AddWithValue('@source', $vendor)
        Write-Host "$vendor answers read from $Server/${Database}: $([int]$count.ExecuteScalar())"
    }

    $insert = $to.CreateCommand()
    $insert.CommandTimeout = 1800
    $insert.CommandText = @'
INSERT INTO market.VendorAnswer (Source, Request, FetchedAt, Body)
SELECT i.Source, i.Request, i.FetchedAt, i.Body FROM #Incoming AS i
WHERE NOT EXISTS (SELECT 1 FROM market.VendorAnswer AS v WHERE v.Source = i.Source AND v.Request = i.Request AND v.FetchedAt = i.FetchedAt);
'@
    $added = $insert.ExecuteNonQuery()
    Write-Host "Done: added $added answers (the target kept $had before; any others were already there)."
}
finally {
    $from.Dispose()
    $to.Dispose()
}
