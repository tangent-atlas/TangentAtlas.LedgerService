<#
.SYNOPSIS
    Makes one of the predefined people a user of a tenant already loaded, so the website shows them its accounts.

.DESCRIPTION
    Against the ledger Start-LocalLedger.ps1 runs (its settings, %APPDATA%\TangentAtlas\ledger-client.local.json), or with
    -Production the one in Azure (%APPDATA%\TangentAtlas\ledger-client.json):
      1. access-test whoami signs the person in (a browser opens the first time: sign in as -Person); it stops if the
         remembered sign-in is someone else's.
      2. script-loader adds their user row to the tenant.  Nothing else changes: the tenant's other users stay.
    Running it again when they are a user changes nothing and says so.

    The predefined people (TangentAtlas.Platform's Config.Production.psd1, which creates them in Entra):
      statistics@tangentatlas.com  the forward test's statistics; its portfolios are read only by convention.
      test@tangentatlas.com        anyone's testing; never assumed clean, nothing in it is kept.
      demo@tangentatlas.com        demonstrating the product.

.PARAMETER TenantId
    The tenant (default: the Joe 10's).

.PARAMETER Person
    Who becomes a user of the tenant.

.PARAMETER NoBuild
    Use the programs as last built.

.PARAMETER Production
    The ledger in Azure instead of the one on this computer.

.PARAMETER SignOut
    Forget access-test's remembered sign-in first, so the browser opens and you can sign in as -Person.

.EXAMPLE
    .\tools\Add-TenantUser.ps1 -Production -Person statistics@tangentatlas.com -SignOut
    Makes the statistics person a user of the Joe 10's tenant in Azure, beside whoever already is.
#>
[CmdletBinding()]
param(
    [guid]$TenantId = '4a6f6531-3020-7061-7065-720000000001',
    [Parameter(Mandatory)][ValidateSet('statistics@tangentatlas.com', 'test@tangentatlas.com', 'demo@tangentatlas.com')][string]$Person,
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

# A key derived from a name (SHA-256, as a version-8 GUID), the same every time: the user's as Set-Joe10.ps1 makes it.
function Get-DerivedKey {
    param([Parameter(Mandatory)][string]$Name)
    $hash = [Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($Name))
    $hash[6] = ($hash[6] -band 0x0F) -bor 0x80; $hash[8] = ($hash[8] -band 0x3F) -bor 0x80
    $hex = -join ($hash[0..15] | ForEach-Object { $_.ToString('x2') })
    [guid]"$($hex.Substring(0, 8))-$($hex.Substring(8, 4))-$($hex.Substring(12, 4))-$($hex.Substring(16, 4))-$($hex.Substring(20, 12))"
}

$work = Join-Path ([IO.Path]::GetTempPath()) "tenant-user-$([guid]::NewGuid().ToString('N').Substring(0, 8))"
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
    if (-not $identity.signInName) {
        Write-Warning "The sign-in gave no name: check that $($identity.subject) is $Person."
    } elseif ($identity.signInName -ne $Person) {
        throw "Signed in as $($identity.signInName), not ${Person}: run again with -SignOut and sign in as $Person."
    }

    Write-Host "`n== Tenant $TenantId" -ForegroundColor Cyan
    $export = Join-Path $work 'tenant.json'
    & dotnet $programs.Operator.Path export "$TenantId" $export 2>$null | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Couldn't read tenant $TenantId (ledger-operator export failed): is it loaded?" }
    $rows = @((Get-Content $export -Raw | ConvertFrom-Json).operations)
    $users = @($rows | Where-Object { $_.table -eq 'User' })
    if (@($users | Where-Object { $_.row.identitySubject -eq $identity.subject }).Count -gt 0) {
        Write-Host "`n$Person is already a user of tenant $TenantId." -ForegroundColor Green
        return
    }

    $member = Join-Path $work 'member.json'
    @{ operations = @(@{ action = 'Insert'; table = 'User'; row = @{ userId = (Get-DerivedKey "tangent-atlas/user/$($identity.issuer)/$($identity.subject)"); identityIssuer = $identity.issuer; identitySubject = $identity.subject } }) } |
        ConvertTo-Json -Depth 5 | Set-Content -Path $member -Encoding utf8
    & dotnet $programs.Loader.Path "$TenantId" $member
    if ($LASTEXITCODE -ne 0) { throw "script-loader failed (exit code $LASTEXITCODE)." }

    Write-Host "`n$Person is a user of tenant $TenantId, beside its $($users.Count) other user(s)." -ForegroundColor Green
} finally {
    Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
}
