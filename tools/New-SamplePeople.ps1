<#
.SYNOPSIS
    Makes ten made-up people, each with a household, a portfolio and a Play Money account of their own, to put a real load
    on the ledger; and puts them on the leaderboard, or takes them off.

.DESCRIPTION
    Against the ledger Start-LocalLedger.ps1 runs (%APPDATA%\TangentAtlas\ledger-client.local.json; the Play Money
    Brokerage must be running too), or with -Production the one in Azure (%APPDATA%\TangentAtlas\ledger-client.json), as
    the Script Loader.  Nobody signs in: the people can't, because their identities come from no sign-in service.

    Three pick their own shares, three keep to their own weights, and four have personal indexes of 10 to 500 companies
    (AtlasLedger.Client's SamplePeople).  The ledger invests them at the next trading window.  Each is in a tenant of their
    own: nothing they do touches another household.  Running it again carries on from wherever it stopped.

    To delete their households, which stops the ledger for a few minutes: .\tools\Reset-Tenant.ps1 with their tenants, which
    this prints.

.PARAMETER Publish
    Put them on the leaderboard as well, with their names and pictures.  Their scores start at the next close.  On this
    computer, first take off the ones with figures only: Start-LocalLedger.ps1 -SampleLeaderboard Remove.

.PARAMETER Unpublish
    Only take them off the leaderboard: their households stay, and go on trading.

.PARAMETER Only
    Some of them, by name (default: all ten).

.PARAMETER Production
    The ledger in Azure instead of the one on this computer.

.PARAMETER NoBuild
    Use the program as last built.

.EXAMPLE
    .\tools\New-SamplePeople.ps1 -Publish

.EXAMPLE
    .\tools\New-SamplePeople.ps1 -Production -Publish -Only 'Quiet Tern'
#>
[CmdletBinding()]
param(
    [switch]$Publish,
    [switch]$Unpublish,
    [string[]]$Only = @(),
    [switch]$Production,
    [switch]$NoBuild
)
if ($Publish -and $Unpublish) { throw 'Use -Publish or -Unpublish, not both.' }

$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
$settingsPath = Join-Path ([Environment]::GetFolderPath('ApplicationData')) "TangentAtlas/$(if ($Production) { 'ledger-client.json' } else { 'ledger-client.local.json' })"
if (-not (Test-Path $settingsPath)) {
    throw "$settingsPath is missing: $(if ($Production) { "run TangentAtlas.Platform's Deploy-EntraApplications.ps1 (it writes it)" } else { 'run .\tools\Start-LocalLedger.ps1 first (it writes it)' })."
}
Write-Host "The ledger: $((Get-Content $settingsPath -Raw | ConvertFrom-Json).server)" -ForegroundColor Cyan

$project = Join-Path $repository 'src/AtlasLedger.ScriptLoader'
if (-not $NoBuild) {
    dotnet build $project --configuration Release --nologo --verbosity quiet
    if ($LASTEXITCODE -ne 0) { throw 'Building the script loader failed.' }
}

$loader = Join-Path $project 'bin/Release/net11.0/script-loader.dll'
$names = @($Only | ForEach-Object { '--only'; $_ })
$steps = if ($Unpublish) { @('unpublish') } elseif ($Publish) { @('load', 'publish') } else { @('load') }
$saved = $env:ATLAS_LEDGER_CLIENT_SETTINGS
$env:ATLAS_LEDGER_CLIENT_SETTINGS = $settingsPath
try {
    foreach ($step in $steps) {
        & dotnet $loader sample-people $step @names
        if ($LASTEXITCODE -ne 0) { throw "script-loader sample-people $step failed (exit code $LASTEXITCODE).  Running this again carries on from there." }
    }
} finally {
    if ($null -eq $saved) { Remove-Item Env:\ATLAS_LEDGER_CLIENT_SETTINGS -ErrorAction SilentlyContinue } else { $env:ATLAS_LEDGER_CLIENT_SETTINGS = $saved }
}
