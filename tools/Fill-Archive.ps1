<#
.SYNOPSIS
    Fills the market archive (the eodhd schema in the ledger's database) from EODHD, within a call budget, and prints what
    it did and what is left.  Run it again to go on: it fetches only what the archive lacks.

.DESCRIPTION
    Runs the server's fill-archive command (src\AtlasLedger.Server\Market\Archive\ArchiveCommand.cs) with the EODHD token:
    from the EODHD_API_TOKEN environment variable if it is set, otherwise the one Start-LocalLedger.ps1 keeps encrypted for
    you in %APPDATA%\TangentAtlas\eodhd-token.xml.  The token is given to that process only.

    The steps, in order (market-archive-design.md section 5):
      listings      The symbol lists, active and delisted (2 calls).
      days          Each recent market day's bulk files (300 calls a day; the last 60 days, or from -DaysFrom), for every day with none
                    kept.  Keeping up and filling a gap are the same thing.
      history       Each listing's whole history from -From: bars, dividends and splits (1 call each, 3 a listing).
      fundamentals  Each of the most traded companies' whole answer (10 calls each), kept as it came.

    The first run spends EODHD calls.  Use -Plan first: it spends nothing and prints what is missing and what it would cost.

.PARAMETER Plan
    Spend nothing: print what is missing and the calls it would take.

.PARAMETER Budget
    The calls this run may spend (default 5,000).  It stops when the next request would go over, and the next run goes on.

.PARAMETER Steps
    Which steps to run, comma separated (default: all four).

.PARAMETER DaysFrom
    The first day whose bulk files are kept (default: 60 days back).  Earlier days come from the history step, one call per
    listing, not 300 calls a day.

.PARAMETER From
    The first day of history (default 2019-01-01).

.PARAMETER Types
    The vendor's listing types whose history is kept (default "Common Stock,ETF,Preferred Stock").

.PARAMETER Venues
    The venues whose listings are kept (default NYSE and Nasdaq, the ranking's exchanges; "NYSE,NASDAQ").

.PARAMETER FundamentalsTypes
    The types whose fundamentals are kept (default "Common Stock"; add ETF to screen funds, about 30,000 calls).

.PARAMETER Top
    How many of the most traded listings of those types get fundamentals (default 2,500).

.PARAMETER RefreshDays
    Also fetch the last this-many days' bulk files again, adding only what differs (the weekly correction; 30).

.PARAMETER Connection
    The ledger's database (the same default as Start-LocalLedger.ps1).

.EXAMPLE
    .\tools\Fill-Archive.ps1 -Plan
    What is missing, and what filling it would cost; no calls.

.EXAMPLE
    .\tools\Fill-Archive.ps1 -Steps listings,days -Budget 3000
    The symbol lists and up to ten missing days.
#>
[CmdletBinding()]
param(
    [switch]$Plan,
    [ValidateRange(0, 10000000)][int]$Budget = 5000,
    [string[]]$Steps,
    [string]$From,
    [string]$DaysFrom,
    [string]$Types,
    [string]$Venues,
    [string]$FundamentalsTypes,
    [ValidateRange(1, 100000)][int]$Top = 0,
    [ValidateRange(0, 400)][int]$RefreshDays = 0,
    [string]$Connection = 'Server=localhost;Database=AtlasLedger;Trusted_Connection=True;TrustServerCertificate=True'
)
$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
$tokenPath = Join-Path ([Environment]::GetFolderPath('ApplicationData')) 'TangentAtlas\eodhd-token.xml'
if ($env:EODHD_API_TOKEN) {
    $plain = $env:EODHD_API_TOKEN
} elseif (Test-Path $tokenPath) {
    $plain = [Net.NetworkCredential]::new('', (Import-Clixml -Path $tokenPath)).Password
} else {
    throw "No EODHD token: set EODHD_API_TOKEN, or run .\tools\Start-LocalLedger.ps1 -MarketHistory once to keep it."
}

$arguments = @('fill-archive', "--ConnectionStrings:Ledger=$Connection", '--budget', $Budget)
if ($Plan) { $arguments += '--plan', 'true' }
if ($Steps) { $arguments += '--steps', ($Steps -join ',') }
if ($From) { $arguments += '--from', $From }
if ($DaysFrom) { $arguments += '--days-from', $DaysFrom }
if ($Types) { $arguments += '--types', $Types }
if ($Venues) { $arguments += '--venues', $Venues }
if ($FundamentalsTypes) { $arguments += '--fundamentals-types', $FundamentalsTypes }
if ($Top -gt 0) { $arguments += '--top', $Top }
if ($RefreshDays -gt 0) { $arguments += '--refresh-days', $RefreshDays }

$saved = $env:MarketHistory__EodhdApiToken
$env:MarketHistory__EodhdApiToken = $plain
try {
    dotnet run --project (Join-Path $repository 'src/AtlasLedger.Server') --no-launch-profile -- @arguments
} finally {
    if ($null -eq $saved) { Remove-Item Env:\MarketHistory__EodhdApiToken -ErrorAction SilentlyContinue } else { $env:MarketHistory__EodhdApiToken = $saved }
}
