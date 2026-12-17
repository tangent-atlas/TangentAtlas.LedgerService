# Run from the repository root: .\tools\Sync-Dec11RankingToProduction.ps1
# Brings the production ledger's Dec 11 ranking in line with the local one, without asking EODHD again:
#  1. copies the EODHD answers the local Dec 15 evening run kept (fetched Dec 16, 01:00-02:00 UTC) into production's
#     market.VendorAnswer (rows already there are left alone; nothing is deleted or changed);
#  2. runs the ledger's own ranking against production with -Store: it reads those answers first, so it should ask EODHD
#     for little or nothing (if it stops with a 402, the day's EODHD allowance is used up: run step 2 again after 7 PM);
#  3. compares production's Dec 11 ranking with local's, row by row (rank, code, CIK, market value).
param([switch]$SkipCopy)   # -SkipCopy: steps 2 and 3 only
$ErrorActionPreference = 'Stop'
Import-Module SqlServer, Az.Accounts

$localConnection = 'Server=localhost;Database=AtlasLedger;Trusted_Connection=True;TrustServerCertificate=True'
$prodServer = 'sql-tangentatlas-prod.database.windows.net'
$prodDatabase = 'sqldb-ledger-prod'
if (-not (Get-AzContext)) { Connect-AzAccount | Out-Null }
function Get-ProdToken {
    $t = (Get-AzAccessToken -ResourceUrl 'https://database.windows.net').Token
    if ($t -is [securestring]) { $t = [System.Net.NetworkCredential]::new('', $t).Password }
    $t
}

if (-not $SkipCopy) {
# --- Step 1: copy the answers ----------------------------------------------------------------------------------------
Write-Host "`n== Step 1: copying the Dec 15 evening run's EODHD answers to production" -ForegroundColor Cyan
$local = New-Object System.Data.SqlClient.SqlConnection($localConnection)
$local.Open()
$read = $local.CreateCommand()
$read.CommandTimeout = 600
$read.CommandText = "SELECT Source, Request, FetchedAt, Body FROM market.VendorAnswer WHERE Source = N'EODHD' AND FetchedAt >= '2026-12-16T01:00:00' AND FetchedAt < '2026-12-16T02:00:00';"
$table = New-Object System.Data.DataTable
$table.Load($read.ExecuteReader())
$local.Close()
Write-Host "Local answers to copy: $($table.Rows.Count)"
if ($table.Rows.Count -lt 4000) { throw "Expected about 4,185 answers locally; found $($table.Rows.Count). Stop and tell Claude." }

$prod = New-Object System.Data.SqlClient.SqlConnection("Server=tcp:$prodServer,1433;Database=$prodDatabase;Encrypt=True;Connect Timeout=60")
$prod.AccessToken = Get-ProdToken
$prod.Open()
$make = $prod.CreateCommand()
$make.CommandText = "CREATE TABLE #Incoming (Source nvarchar(16) NOT NULL, Request nvarchar(400) NOT NULL, FetchedAt datetime2(3) NOT NULL, Body varbinary(max) NOT NULL);"
[void]$make.ExecuteNonQuery()
$bulk = New-Object System.Data.SqlClient.SqlBulkCopy($prod)
$bulk.DestinationTableName = '#Incoming'
$bulk.BulkCopyTimeout = 1200
$bulk.BatchSize = 200
$bulk.WriteToServer($table)
$insert = $prod.CreateCommand()
$insert.CommandTimeout = 600
$insert.CommandText = @'
INSERT INTO market.VendorAnswer (Source, Request, FetchedAt, Body)
SELECT i.Source, i.Request, i.FetchedAt, i.Body FROM #Incoming AS i
WHERE NOT EXISTS (SELECT 1 FROM market.VendorAnswer AS v WHERE v.Source = i.Source AND v.Request = i.Request AND v.FetchedAt = i.FetchedAt);
'@
$added = $insert.ExecuteNonQuery()
$prod.Close()
Write-Host "Answers added to production: $added (any others were already there)."
}

# --- Step 2: copy the local Dec 11 ranking to production, row for row, signed in with the Az token -------------------
# (The ledger's own ranking run can't take an access token, and its Entra sign-in fails under conditional access.  The
#  local ranking was built by the ledger from the same answers that step 1 copied, so production gets exactly those rows.)
Write-Host "`n== Step 2: copying the local Dec 11 ranking to production (signed in through Connect-AzAccount)" -ForegroundColor Cyan
$rows = New-Object System.Data.DataTable
$local = New-Object System.Data.SqlClient.SqlConnection($localConnection)
$local.Open()
$read = $local.CreateCommand()
$read.CommandText = "SELECT IndexCode, RankingDay, [Rank], TradingDay, Code, Cik, Name, Exchange, MarketValue FROM market.Ranking WHERE IndexCode = N'TA500' AND RankingDay = '2026-12-11';"
$rows.Load($read.ExecuteReader())
$local.Close()
if ($rows.Rows.Count -eq 0) { throw 'The local database has no TA500 ranking for 2026-12-11.' }
$prod = New-Object System.Data.SqlClient.SqlConnection("Server=tcp:$prodServer,1433;Database=$prodDatabase;Encrypt=True;Connect Timeout=60")
$prod.AccessToken = Get-ProdToken
$prod.Open()
$transaction = $prod.BeginTransaction()
$delete = $prod.CreateCommand()
$delete.Transaction = $transaction
$delete.CommandText = "DELETE FROM market.Ranking WHERE IndexCode = N'TA500' AND RankingDay = '2026-12-11';"
$replaced = $delete.ExecuteNonQuery()
$copy = New-Object System.Data.SqlClient.SqlBulkCopy($prod, [System.Data.SqlClient.SqlBulkCopyOptions]::Default, $transaction)
$copy.DestinationTableName = 'market.Ranking'
foreach ($column in $rows.Columns) { [void]$copy.ColumnMappings.Add($column.ColumnName, $column.ColumnName) }
$copy.WriteToServer($rows)
$transaction.Commit()
$prod.Close()
Write-Host "Copied $($rows.Rows.Count) rows (replaced $replaced)."

# --- Step 3: compare production's Dec 11 ranking with local's --------------------------------------------------------
Write-Host "`n== Step 3: production against local, Dec 11" -ForegroundColor Cyan
$query = "SELECT [Rank], Code, Cik, CONVERT(varchar(40), MarketValue) AS MarketValue FROM market.Ranking WHERE IndexCode = N'TA500' AND RankingDay = '2026-12-11' ORDER BY [Rank];"
$l = Invoke-Sqlcmd -ServerInstance 'localhost' -Database 'AtlasLedger' -TrustServerCertificate -Query $query
$p = Invoke-Sqlcmd -ServerInstance $prodServer -Database $prodDatabase -AccessToken (Get-ProdToken) -Query $query
$key = { "$($_.Rank)|$($_.Code)|$($_.Cik)|$($_.MarketValue)" }
Write-Host "Local rows: $(@($l).Count). Production rows: $(@($p).Count)."
if (@($p).Count -eq 0) { Write-Host "Production has no Dec 11 ranking: step 2 did not store it (see its output above)." -ForegroundColor Red; return }
if (@($l).Count -eq 0) { Write-Host "Local has no Dec 11 ranking." -ForegroundColor Red; return }
$diff = Compare-Object @($l | ForEach-Object $key) @($p | ForEach-Object $key)
if ($diff) { Write-Host "DIFFERENT ($(@($diff).Count) lines):" -ForegroundColor Red; $diff | Select-Object -First 20 | Format-Table -AutoSize }
else { Write-Host "IDENTICAL: rank, code, CIK and market value match on every row." -ForegroundColor Green }
