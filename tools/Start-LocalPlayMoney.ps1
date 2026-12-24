<#
.SYNOPSIS
    Runs the Play Money Brokerage on this computer, beside the ledger Start-LocalLedger.ps1 runs.

.DESCRIPTION
    The Brokerage (TangentAtlas.PlayMoney.Service, at http://127.0.0.1:5190, where the ledger's appsettings.json looks for
    it) keeps its books in this computer's SQL Server (database PlayMoney: it applies its own migrations at start).  It is
    given the operator key (Get-PlayMoneyOperatorKey.ps1) and, if there is one, the EODHD token, in its process's
    environment only.  With the token, each market morning at 8:00 it loads the securities list, the closes, the
    dividends and the splits; then it reads every US price once a minute, 9:46 to 4:15 New York time (1:15 on a 1:00 close),
    sixteen minutes behind the market, so the ledger plans and makes trades as production's does.  -NoDelayedPrices leaves
    each price at the last official close.  Without the token, nothing is listed until it is given.  Ctrl+C stops it.

    The EODHD token comes from the EODHD_API_TOKEN environment variable if it is set; otherwise from
    %APPDATA%\TangentAtlas\eodhd-token.xml, which Start-LocalLedger.ps1 -MarketHistory keeps.

.PARAMETER NoDelayedPrices
    Don't read the day's prices.  They cost 100 EODHD calls a minute, 39,000 for a whole day, of the 100,000 a day the token
    has, and production's Brokerage uses the same token for another 39,000.  Without them the ledger
    plans, and trades, at the last official close, and from 10:00 on a market day it warns that prices are stale.

.PARAMETER NoBuild
    Run the Brokerage as last built.

.EXAMPLE
    .\tools\Start-LocalPlayMoney.ps1
    Then, in another window, .\tools\Start-LocalLedger.ps1.
#>
[CmdletBinding()]
param(
    [switch]$NoDelayedPrices,
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
$project = Join-Path $repository 'src/TangentAtlas.PlayMoney.Service'
$folder = Join-Path ([Environment]::GetFolderPath('ApplicationData')) 'TangentAtlas'

$environment = [ordered]@{
    ASPNETCORE_ENVIRONMENT = 'Development'
    PlayMoney__OperatorKey = & (Join-Path $PSScriptRoot 'Get-PlayMoneyOperatorKey.ps1')
    PlayMoney__Market__ReadDelayedPrices = if ($NoDelayedPrices) { 'false' } else { 'true' }   # Development's settings turn them off
}
$tokenPath = Join-Path $folder 'eodhd-token.xml'
if ($env:EODHD_API_TOKEN) {
    Write-Host 'The EODHD token: from the EODHD_API_TOKEN environment variable.' -ForegroundColor Cyan
} elseif (Test-Path $tokenPath) {
    $environment.EODHD_API_TOKEN = [Net.NetworkCredential]::new('', (Import-Clixml -Path $tokenPath)).Password
} else {
    Write-Warning "No EODHD token (EODHD_API_TOKEN, or $tokenPath from Start-LocalLedger.ps1 -MarketHistory): the Brokerage lists no securities."
}

if (-not $NoBuild) {
    dotnet build $project --nologo --verbosity quiet
    if ($LASTEXITCODE -ne 0) { throw 'Building the Brokerage failed.' }
}

$saved = @{}
foreach ($name in $environment.Keys) {
    $saved[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
    [Environment]::SetEnvironmentVariable($name, $environment[$name], 'Process')
}
try {
    Write-Host 'The Play Money Brokerage at http://127.0.0.1:5190 (database PlayMoney).  Ctrl+C stops it.' -ForegroundColor Green
    if ($NoDelayedPrices) { Write-Host 'No prices from today (-NoDelayedPrices): the ledger plans and trades at the last official close, and warns that prices are stale.' -ForegroundColor Yellow }
    dotnet run --project $project --no-build --no-launch-profile
} finally {
    # Put each variable back as it was; one that wasn't set is removed, not left empty.
    foreach ($name in $environment.Keys) {
        if ($null -eq $saved[$name]) { Remove-Item "Env:\$name" -ErrorAction SilentlyContinue }
        else { [Environment]::SetEnvironmentVariable($name, $saved[$name], 'Process') }
    }
}
