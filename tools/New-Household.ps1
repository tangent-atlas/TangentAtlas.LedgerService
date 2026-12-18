<#
.SYNOPSIS
    Makes an empty household for a person (by default test@tangentatlas.com), as a new customer starts: no portfolios,
    no accounts.

.DESCRIPTION
    Against the ledger Start-LocalLedger.ps1 runs (its settings, %APPDATA%\TangentAtlas\ledger-client.local.json), or with
    -Production the one in Azure (%APPDATA%\TangentAtlas\ledger-client.json):
      1. access-test whoami signs the person in (a browser opens the first time: sign in as -Person); it stops if the
         remembered sign-in is someone else's.
      2. script-loader writes the tenant's household and makes the person its user.
    Nothing else: in the website, the person adds their portfolios and accounts by hand.  The first Play Money account
    brings the Play Money Brokerage and its cash with it; a brokerage account's opening balance and holdings go to the
    Brokerage (Start-LocalPlayMoney.ps1 must be running) and come back as its records.

    Running it again when the household is there changes nothing and says so.  Once portfolios or accounts have been
    added, or the household's user is someone else, it stops and says what the tenant holds; to start empty again, stop
    the ledger and the Brokerage and run .\tools\Reset-Tenant.ps1 -TenantId <tenant>.  The website shows every tenant the person belongs to, so a Joe 10 they
    were made a user of before still shows beside it.

.PARAMETER TenantId
    The tenant (default: the empty household's own, the same every time).

.PARAMETER Name
    The household's name (default "Household").

.PARAMETER Person
    Who signs in and becomes the household's user: one of the predefined people (TangentAtlas.Platform's
    Config.Production.psd1), by default test@tangentatlas.com.  For a household to show, demo@tangentatlas.com with its
    own -TenantId.

.PARAMETER NoBuild
    Use the programs as last built.

.PARAMETER Production
    The ledger in Azure instead of the one on this computer.

.PARAMETER SignOut
    Forget access-test's remembered sign-in first, so the browser opens and you can sign in as -Person.

.EXAMPLE
    .\tools\New-Household.ps1

.EXAMPLE
    .\tools\New-Household.ps1 -Production -Person demo@tangentatlas.com -TenantId 6e657720-686f-7573-6568-6f6c64000002 -SignOut
    An empty household for the demo, in its own tenant.
#>
[CmdletBinding()]
param(
    [guid]$TenantId = '6e657720-686f-7573-6568-6f6c64000001',
    [ValidateLength(1, 64)][string]$Name = 'Household',
    [ValidateSet('stats@tangentatlas.com', 'test@tangentatlas.com', 'demo@tangentatlas.com')][string]$Person = 'test@tangentatlas.com',
    [switch]$NoBuild,
    [switch]$Production,
    [switch]$SignOut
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
    throw "The ledger at $server doesn't answer: start it first ($(if ($Production) { 'check the App Service' } else { '.\tools\Start-LocalLedger.ps1' }))."
}
$env:ATLAS_LEDGER_CLIENT_SETTINGS = $settingsPath

$programs = @{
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

# A key derived from a name (SHA-256, as a version-8 GUID), the same every time; the user's as Set-Joe10.ps1 makes it.
function Get-DerivedKey {
    param([Parameter(Mandatory)][string]$Name)
    $hash = [Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($Name))
    $hash[6] = ($hash[6] -band 0x0F) -bor 0x80; $hash[8] = ($hash[8] -band 0x3F) -bor 0x80
    $hex = -join ($hash[0..15] | ForEach-Object { $_.ToString('x2') })
    [guid]"$($hex.Substring(0, 8))-$($hex.Substring(8, 4))-$($hex.Substring(12, 4))-$($hex.Substring(16, 4))-$($hex.Substring(20, 12))"
}

# The person access-test signed in must be -Person: its remembered sign-in may be someone else's.
function Assert-SignedInPerson {
    param([Parameter(Mandatory)]$Identity)
    if (-not $Identity.signInName) {
        Write-Warning "The sign-in gave no name: check that $($Identity.subject) is $Person."
    } elseif ($Identity.signInName -ne $Person) {
        throw "Signed in as $($Identity.signInName), not ${Person}: run again with -SignOut and sign in as $Person."
    }
}

$work = Join-Path ([IO.Path]::GetTempPath()) "household-$([guid]::NewGuid().ToString('N').Substring(0, 8))"
New-Item -ItemType Directory -Path $work | Out-Null
try {
    Write-Host "`n== $Person signs in" -ForegroundColor Cyan
    if ($SignOut) {
        & dotnet $programs.AccessTest.Path sign-out
        if ($LASTEXITCODE -ne 0) { throw 'access-test sign-out failed.' }
    }
    $identity = (& dotnet $programs.AccessTest.Path whoami) -join '' | ConvertFrom-Json
    if ($LASTEXITCODE -ne 0 -or -not $identity.subject) { throw 'access-test whoami failed.' }
    Write-Host "   Signed in: $($identity.signInName) $($identity.subject) ($($identity.issuer))"
    Assert-SignedInPerson $identity

    # A tenant that already holds this household and this person, and nothing else, is done: running again changes nothing.
    Write-Host "`n== Tenant $TenantId" -ForegroundColor Cyan
    $export = Join-Path $work 'tenant.json'
    & dotnet $programs.Operator.Path export "$TenantId" $export 2>$null | Out-Null
    $rows = if ($LASTEXITCODE -eq 0) { @((Get-Content $export -Raw | ConvertFrom-Json).operations) } else { @() }
    if ($rows.Count -gt 0) {
        $isOurs = $rows.Count -eq 2 -and
            @($rows | Where-Object { $_.table -eq 'Node' -and $_.row.nodeType -eq 'Household' }).Count -eq 1 -and
            @($rows | Where-Object { $_.table -eq 'User' -and $_.row.identitySubject -eq $identity.subject }).Count -eq 1
        if ($isOurs) {
            Write-Host "`nThe empty household is already there in tenant $TenantId, and $($identity.subject) is its user.  Sign in to the website as $Person and add an account." -ForegroundColor Green
            return
        }

        # Say what is there: an empty household whose user is someone else (an earlier sign-in) reads differently from
        # one that has portfolios and accounts.
        $tables = ($rows | Group-Object { $_.table } | Sort-Object Name | ForEach-Object { "$($_.Count) $($_.Name)" }) -join ', '
        $users = @($rows | Where-Object { $_.table -eq 'User' } | ForEach-Object { $_.row.identitySubject })
        $whose = if ($users.Count -gt 0 -and $users -notcontains $identity.subject) { "  Its user is someone else ($($users -join ', ')), not $Person ($($identity.subject))." } else { '' }
        $reset = if ($Production) { ".\tools\Reset-Tenant.ps1 -TenantId $TenantId -Production" } else { "stop the ledger and the Brokerage, then .\tools\Reset-Tenant.ps1 -TenantId $TenantId" }
        throw "Tenant $TenantId already holds $tables.$whose  To start empty again: $reset"
    }

    Write-Host "`n== The household, with $Person as its user" -ForegroundColor Cyan
    $householdId = Get-DerivedKey "tangent-atlas/household/$TenantId"
    $userId = Get-DerivedKey "tangent-atlas/user/$($identity.issuer)/$($identity.subject)"
    $script = Join-Path $work 'household.json'
    @{ operations = @(
        @{ action = 'Insert'; table = 'Node'; row = @{ nodeId = $householdId; displayName = $Name; fullName = $Name; nodeStatus = 'Active'; nodeType = 'Household' } }
        @{ action = 'Insert'; table = 'User'; row = @{ userId = $userId; identityIssuer = $identity.issuer; identitySubject = $identity.subject } }
    ) } | ConvertTo-Json -Depth 5 | Set-Content -Path $script -Encoding utf8
    & dotnet $programs.Loader.Path "$TenantId" $script
    if ($LASTEXITCODE -ne 0) { throw "script-loader failed (exit code $LASTEXITCODE)." }

    Write-Host "`nAn empty household in tenant $TenantId; $($identity.subject) is its user.  Sign in to the website as $Person and add an account." -ForegroundColor Green
} finally {
    Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
}
