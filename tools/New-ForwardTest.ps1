<#
.SYNOPSIS
    Loads the forward test's household into a tenant of the ledger (the one on this computer, or with -Production the one
    in Azure): the Joe 20 by Size at 18%, the Joe 100 by Quality at 18% and SPY Fully Invested, each with its own Play Money
    account of $1,000,000, and makes the statistics person (stats@tangentatlas.com; -Person for another) their user.

.DESCRIPTION
    Against the server Start-LocalLedger.ps1 runs (%APPDATA%\TangentAtlas\ledger-client.local.json), or with -Production the
    server in Azure (%APPDATA%\TangentAtlas\ledger-client.json):
      1. test-data forward-test writes the household's scripts for -Start.
      2. access-test whoami signs the person in (a browser opens the first time: sign in as -Person; it stops if the
         remembered sign-in is someone else's); script-loader makes them a user of the tenant.
      3. script-loader loads the household: the Play Money Brokerage, SPY, the three portfolios with their models and
         accounts, SPY Fully Invested's weight (all SPY), and stars the three for the person.
      4. access-test opens each account at the Play Money Brokerage, with nothing in it, then makes its cash -Deposit there
         (as the website's New account does): the ledger records the deposit from the Brokerage's records, today.  The
         Brokerage must be running (Start-LocalPlayMoney.ps1 on this computer).
    The deposits are made when this runs, so it runs on -Start (or with a -Start already past, for a dry run), before that
    day's trading window: a -Start still to come is refused.  The ledger invests the cash at the next trading window, the
    personal indexes from their rankings (TA500 and TA500Q) at the thermostat's share, SPY Fully Invested all in SPY.  SPY
    Fully Invested's 0.5% band means its only later trades are buying SPY with its dividends.

    The household is created in an empty tenant: if the tenant already has events, it stops.  For the dry run use
    test@tangentatlas.com in another tenant; the official accounts go into the stats tenant after the 1.4 release.

.PARAMETER Start
    The first day: the deposits are at its open and the first purchases at its close (the forward test: 2026-12-31).

.PARAMETER TenantId
    The tenant (default: the forward test's own, the same every time).

.PARAMETER Deposit
    Each account's opening Play Money (default 1000000).

.PARAMETER Person
    Who signs in and becomes the tenant's user (default stats@tangentatlas.com; its portfolios are read only by convention).

.PARAMETER Production
    Load it into the ledger in Azure instead of the one on this computer.

.PARAMETER SignOut
    Forget access-test's remembered sign-in first, so the browser opens and you can sign in as -Person.

.PARAMETER NoBuild
    Use the programs as last built.

.EXAMPLE
    .\tools\New-ForwardTest.ps1 -Start 2026-12-21 -TenantId ([guid]::NewGuid()) -Person test@tangentatlas.com
    A dry run on this computer, in a new tenant, as the test person.

.EXAMPLE
    .\tools\New-ForwardTest.ps1 -Start 2026-12-31 -Production
    The official forward test, in production's stats tenant.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][datetime]$Start,
    [guid]$TenantId = '00000000-0000-0000-0000-000000000000',
    [decimal]$Deposit = 1000000,
    [ValidateSet('stats@tangentatlas.com', 'test@tangentatlas.com', 'demo@tangentatlas.com')][string]$Person = 'stats@tangentatlas.com',
    [switch]$Production,
    [switch]$SignOut,
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
$settingsPath = Join-Path ([Environment]::GetFolderPath('ApplicationData')) "TangentAtlas\$(if ($Production) { 'ledger-client.json' } else { 'ledger-client.local.json' })"
if (-not (Test-Path $settingsPath)) {
    throw "$settingsPath is missing: $(if ($Production) { "run TangentAtlas.Platform's Deploy-EntraApplications.ps1 (it writes it)" } else { 'run .\tools\Start-LocalLedger.ps1 first (it writes it)' })."
}
$server = (Get-Content $settingsPath -Raw | ConvertFrom-Json).server
Write-Host "The ledger: $server" -ForegroundColor Cyan
try {
    Invoke-WebRequest -Uri ($server.TrimEnd('/') + '/health') -TimeoutSec 10 -UseBasicParsing | Out-Null
} catch {
    throw "The ledger at $server doesn't answer: start it first."
}
$env:ATLAS_LEDGER_CLIENT_SETTINGS = $settingsPath

$programs = @{
    TestData = @{ Project = 'AtlasLedger.TestData'; Assembly = 'test-data' }
    Loader = @{ Project = 'AtlasLedger.ScriptLoader'; Assembly = 'script-loader' }
    Operator = @{ Project = 'AtlasLedger.Operator'; Assembly = 'ledger-operator' }
    AccessTest = @{ Project = 'AtlasLedger.AccessTest'; Assembly = 'access-test' }
}
foreach ($program in $programs.Values) {
    $program.Path = Join-Path $repository "src/$($program.Project)/bin/Release/net11.0/$($program.Assembly).dll"
    if (-not $NoBuild) {
        dotnet build (Join-Path $repository "src/$($program.Project)") --configuration Release --nologo --verbosity quiet
        if ($LASTEXITCODE -ne 0) { throw "Building $($program.Project) failed." }
    }
}

function Invoke-Program {
    param([Parameter(Mandatory)][hashtable]$Program, [Parameter(Mandatory)][string[]]$Arguments)
    & dotnet $Program.Path @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$($Program.Assembly) $($Arguments -join ' ') failed (exit code $LASTEXITCODE)." }
}

# A key derived from a name (SHA-256, as a version-8 GUID), as the test data's own keys are made.
function Get-DerivedKey {
    param([Parameter(Mandatory)][string]$Name)
    $hash = [Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($Name))
    $hash[6] = ($hash[6] -band 0x0F) -bor 0x80; $hash[8] = ($hash[8] -band 0x3F) -bor 0x80
    $hex = -join ($hash[0..15] | ForEach-Object { $_.ToString('x2') })
    [guid]"$($hex.Substring(0, 8))-$($hex.Substring(8, 4))-$($hex.Substring(12, 4))-$($hex.Substring(16, 4))-$($hex.Substring(20, 12))"
}

if ($Start.Date -gt (Get-Date).Date) {
    throw "-Start $($Start.ToString('yyyy-MM-dd')) is still to come: the deposits are made when this runs, so run it on that day, before its trading window."
}

if ($TenantId -eq [guid]::Empty) { $TenantId = Get-DerivedKey 'tangent-atlas/test-data/forward-test/tenant' }
$work = Join-Path ([IO.Path]::GetTempPath()) "forward-test-$([guid]::NewGuid().ToString('N').Substring(0, 8))"
New-Item -ItemType Directory -Path $work | Out-Null
try {
    Write-Host "`n== The forward test's scripts, from $($Start.ToString('yyyy-MM-dd'))" -ForegroundColor Cyan
    Invoke-Program $programs.TestData @('forward-test', '--start', $Start.ToString('yyyy-MM-dd'), '--deposit', $Deposit.ToString([Globalization.CultureInfo]::InvariantCulture), '--out', $work)

    Write-Host "`n== Tenant $TenantId" -ForegroundColor Cyan
    $existing = (& dotnet $programs.Operator.Path events "$TenantId" --json --last 1 2>$null) -join ''
    if ($LASTEXITCODE -eq 0 -and $existing.Trim()) {
        throw "Tenant $TenantId already has events: it is loaded.  Empty it first: .\tools\Reset-Tenant.ps1 -TenantId $TenantId$(if ($Production) { ' -Production' })"
    }

    Write-Host "`n== $Person signs in; they become a user of the tenant" -ForegroundColor Cyan
    if ($SignOut) { Invoke-Program $programs.AccessTest @('sign-out') }
    $identity = (& dotnet $programs.AccessTest.Path whoami) -join '' | ConvertFrom-Json
    if ($LASTEXITCODE -ne 0 -or -not $identity.subject) { throw 'access-test whoami failed.' }
    if (-not $identity.signInName) {
        Write-Warning "The sign-in gave no name: check that $($identity.subject) is $Person."
    } elseif ($identity.signInName -ne $Person) {
        throw "Signed in as $($identity.signInName), not ${Person}: run again with -SignOut and sign in as $Person."
    }
    $userId = Get-DerivedKey "tangent-atlas/user/$($identity.issuer)/$($identity.subject)"
    $member = Join-Path $work 'member.json'
    @{ operations = @(@{ action = 'Insert'; table = 'User'; row = @{ userId = $userId; identityIssuer = $identity.issuer; identitySubject = $identity.subject } }) } |
        ConvertTo-Json -Depth 5 | Set-Content -Path $member -Encoding utf8
    Invoke-Program $programs.Loader @("$TenantId", $member)

    Write-Host "`n== The household: three portfolios and their Play Money accounts" -ForegroundColor Cyan
    $reference = Join-Path $work 'forward-test-reference.json'
    Invoke-Program $programs.Loader @("$TenantId", $reference)
    Invoke-Program $programs.Loader @("$TenantId", (Join-Path $work 'forward-test-weights.json'))

    # The person's favorites: the three portfolios, in the household's order.
    $portfolioIds = @((Get-Content $reference -Raw | ConvertFrom-Json).operations | Where-Object { $_.table -eq 'Portfolio' } | ForEach-Object { $_.row.portfolioId })
    $position = 0
    $favorites = Join-Path $work 'favorites.json'
    @{ operations = @(foreach ($portfolioId in $portfolioIds) { @{ action = 'Insert'; table = 'Favorite'; row = @{ userId = $userId; nodeId = $portfolioId; position = $position++ } } }) } |
        ConvertTo-Json -Depth 5 | Set-Content -Path $favorites -Encoding utf8
    Invoke-Program $programs.Loader @("$TenantId", $favorites)

    # Each account is opened at the Play Money Brokerage first, with nothing in it (founder, December 17); once it has its
    # number there, its Play Money is added as its cash, at the Brokerage, which the ledger records from the Brokerage's
    # records.  Both are keyed, so running this again opens nothing twice and deposits nothing twice.
    Write-Host "`n== The accounts: opened at the Play Money Brokerage, then $($Deposit.ToString('N0')) Play Money in each" -ForegroundColor Cyan
    $accountIds = @((Get-Content $reference -Raw | ConvertFrom-Json).operations | Where-Object { $_.table -eq 'Account' } | ForEach-Object { $_.row.accountId })
    foreach ($accountId in $accountIds) {
        $opened = (& dotnet $programs.AccessTest.Path open-account "$TenantId" "$accountId") -join '' | ConvertFrom-Json
        if ($LASTEXITCODE -ne 0 -or -not $opened.accountNumber) { throw "Opening account $accountId at the Play Money Brokerage failed: is it running (.\tools\Start-LocalPlayMoney.ps1)?" }
        Write-Host "   $($opened.accountNumber) ($($opened.name)): open"
        $cashKey = Get-DerivedKey "tangent-atlas/test-data/forward-test/cash/$accountId"
        Invoke-Program $programs.AccessTest @('set-cash', "$TenantId", "$accountId", $Deposit.ToString([Globalization.CultureInfo]::InvariantCulture), '--transaction', "$cashKey")
    }
    Write-Host "`nThe forward test's household is in tenant $TenantId, and $($identity.signInName) is its user.  The ledger invests the accounts at the first trading window on or after $($Start.ToString('yyyy-MM-dd')) (a market day's, 3:55 pm New York for Play Money)." -ForegroundColor Green
} finally {
    Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
}
