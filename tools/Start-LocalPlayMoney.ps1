<#
.SYNOPSIS
    Runs the Play Money Brokerage on this computer, beside the ledger Start-LocalLedger.ps1 runs.

.DESCRIPTION
    The Brokerage (TangentAtlas.PlayMoney.Service, at http://127.0.0.1:5190, where the ledger's appsettings.json looks for
    it) keeps its books in this computer's SQL Server (database PlayMoney: it applies its own migrations at start).  It is
    given the operator key (Get-PlayMoneyOperatorKey.ps1) and, if there is one, the EODHD token, in its process's
    environment only.  With the token, each market morning at 8:00 it loads the securities list, the closes, the
    dividends and the splits, and prices move from 9:00 to 4:00 (made up from the last real close unless -Live).  Without
    it, nothing is listed until the token is given.  Ctrl+C stops it.

    The EODHD token comes from the EODHD_API_TOKEN environment variable if it is set; otherwise from
    %APPDATA%\TangentAtlas\eodhd-token.xml, which Start-LocalLedger.ps1 -MarketHistory keeps.

.PARAMETER Live
    Real-time prices from EODHD (labelled delayed) for the securities the ledger watches, instead of made-up ones.

.PARAMETER NoBuild
    Run the Brokerage as last built.

.EXAMPLE
    .\tools\Start-LocalPlayMoney.ps1
    Then, in another window, .\tools\Start-LocalLedger.ps1.
#>
[CmdletBinding()]
param(
    [switch]$Live,
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
$project = Join-Path $repository 'src/TangentAtlas.PlayMoney.Service'
$folder = Join-Path ([Environment]::GetFolderPath('ApplicationData')) 'TangentAtlas'

$environment = [ordered]@{
    ASPNETCORE_ENVIRONMENT = 'Development'
    PlayMoney__OperatorKey = & (Join-Path $PSScriptRoot 'Get-PlayMoneyOperatorKey.ps1')
}
if ($Live) { $environment.PlayMoney__Market__Mode = 'Live' }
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
    dotnet run --project $project --no-build --no-launch-profile
} finally {
    # Put each variable back as it was; one that wasn't set is removed, not left empty.
    foreach ($name in $environment.Keys) {
        if ($null -eq $saved[$name]) { Remove-Item "Env:\$name" -ErrorAction SilentlyContinue }
        else { [Environment]::SetEnvironmentVariable($name, $saved[$name], 'Process') }
    }
}
