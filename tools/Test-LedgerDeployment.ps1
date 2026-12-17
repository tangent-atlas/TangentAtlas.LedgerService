<#
.SYNOPSIS
    The walkthrough: exercises a running ledger server end to end with its three programs (script-loader,
    ledger-operator, access-test), and reports every step.  Doubles as the smoke test of a deployment.

.DESCRIPTION
    Builds the three programs (unless -NoBuild), then, against the server in ledger-client.json (or -Server):
      1. ledger-operator turns the services on (compliance, market feed) for 15 minutes.
      2. script-loader loads firm A (firm-a.json) and firm B (firm-b.json) into new tenants.
      3. access-test whoami signs the test person in (test@tangentatlas.com, or -Person; a browser opens the first
         time) and reports who they are, stopping the step if the remembered sign-in is someone else's; script-loader
         makes them a user of firm A.
      4. access-test run checks what the person may and may not do: their firm, 404 for firm B, 403 outside their
         permissions, 401 without signing in, the services hidden from them, and the data rules they meet.
      5. ledger-operator exports firm A; script-loader loads the export into firm C; the two match.
      6. script-loader adds the Jones IRA with no custodian number; ledger-operator waits for compliance to raise
         MissingCustodian; script-loader adds the number; the alert clears.
      7. ledger-operator waits for a bad print from the broker's quotes (InvalidPrice) and its correction (off by default:
         the Play Money Brokerage sends one only when told to misbehave, which it doesn't take over HTTP yet).
      8. ledger-operator shows its local copy of firm A.
      9. ledger-operator turns the services off (always, even after a failure).
    Each run uses new tenants, so it can run against the same server any number of times.  They stay, and the test
    person is a user of firms A and C, so their accounts show on the test person's dashboard: clear them out with
    .\tools\Reset-Tenant.ps1 -All (with -Production for Azure), then load the Joe 10 again.

    Against a server on this computer (no settings file, or -Server naming another server), every program uses
    development sign-in instead, and access-test acts as the development advisor.

.PARAMETER Server
    The server, if not the settings file's.

.PARAMETER MarketWaitSeconds
    How long to wait for a bad print from the broker's quotes (default 0, which skips step 7).

.PARAMETER NoBuild
    Use the programs as last built.

.PARAMETER SignOut
    Forget access-test's remembered sign-in first (access-test sign-out), so the browser opens and you can sign in
    again, for example as another person.

.PARAMETER Person
    The test person: one of the predefined people (TangentAtlas.Platform's Config.Production.psd1), by default
    test@tangentatlas.com, whose tenants are never assumed clean.  Not checked under development sign-in.

.EXAMPLE
    .\tools\Test-LedgerDeployment.ps1

.NOTES
    Exit code: the number of steps that failed (0: every step got what it expected).
#>
[CmdletBinding()]
param(
    [string]$Server,
    [ValidateRange(0, 600)][int]$MarketWaitSeconds = 0,
    [switch]$NoBuild,
    [switch]$SignOut,
    [ValidateSet('statistics@tangentatlas.com', 'test@tangentatlas.com', 'demo@tangentatlas.com')][string]$Person = 'test@tangentatlas.com'
)

$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
$programs = @{
    Loader = @{ Project = 'AtlasLedger.ScriptLoader'; Assembly = 'script-loader' }
    Operator = @{ Project = 'AtlasLedger.Operator'; Assembly = 'ledger-operator' }
    AccessTest = @{ Project = 'AtlasLedger.AccessTest'; Assembly = 'access-test' }
}
foreach ($program in $programs.Values) {
    $program.Path = Join-Path $repository "src/$($program.Project)/bin/Release/net11.0/$($program.Assembly).dll"
}
$data = Join-Path $repository 'src/AtlasLedger.ScriptLoader/bin/Release/net11.0/Data'
$work = Join-Path ([IO.Path]::GetTempPath()) "ledger-walkthrough-$([guid]::NewGuid().ToString('N').Substring(0, 8))"
$serverArguments = if ($Server) { @('--server', $Server) } else { @() }
$script:failures = 0

function Invoke-Program {
    param([Parameter(Mandatory)][hashtable]$Program, [Parameter(Mandatory)][string[]]$Arguments)
    & dotnet $Program.Path @Arguments @serverArguments
}

# Runs one step and counts it as a failure if its last program exits with anything but 0.
function Invoke-Step {
    param([Parameter(Mandatory)][string]$Description, [Parameter(Mandatory)][scriptblock]$Action)
    Write-Host "`n== $Description" -ForegroundColor Cyan
    $global:LASTEXITCODE = 0
    try {
        & $Action
        if ($LASTEXITCODE -ne 0) { throw "exit code $LASTEXITCODE" }
    } catch {
        $script:failures++
        Write-Host "   FAILED: $_" -ForegroundColor Red
    }
}

# The test person's user row in a tenant: its key derived from who they are, so making them a user twice is one row.
function Get-UserId {
    param([Parameter(Mandatory)][string]$Issuer, [Parameter(Mandatory)][string]$Subject)
    $hash = [Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes("tangent-atlas/user/$Issuer/$Subject"))
    $hash[6] = ($hash[6] -band 0x0F) -bor 0x80; $hash[8] = ($hash[8] -band 0x3F) -bor 0x80
    $hex = -join ($hash[0..15] | ForEach-Object { $_.ToString('x2') })
    [guid]"$($hex.Substring(0, 8))-$($hex.Substring(8, 4))-$($hex.Substring(12, 4))-$($hex.Substring(16, 4))-$($hex.Substring(20, 12))"
}

# Rows per table in an exported script, leaving out alerts, which the rules raise and clear on their own.
function Get-RowCount {
    param([Parameter(Mandatory)][string]$Path)
    $operations = (Get-Content $Path -Raw | ConvertFrom-Json).operations | Where-Object { $_.table -ne 'Alert' }
    ($operations | Group-Object table | Sort-Object Name | ForEach-Object { "$($_.Name) $($_.Count)" }) -join ', '
}

if (-not $NoBuild) {
    Write-Host 'Building the programs...' -ForegroundColor Cyan
    foreach ($program in $programs.Values) {
        dotnet build (Join-Path $repository "src/$($program.Project)") --configuration Release --nologo --verbosity quiet
        if ($LASTEXITCODE -ne 0) { throw "Building $($program.Project) failed." }
    }
}

if ($SignOut) {
    Invoke-Program $programs.AccessTest @('sign-out')
}

New-Item -ItemType Directory -Path $work | Out-Null
$firmA = [guid]::NewGuid(); $firmB = [guid]::NewGuid(); $firmC = [guid]::NewGuid()
Write-Host "Firm A $firmA, firm B $firmB, firm C $firmC."

Invoke-Step 'The operator turns the services on for the walkthrough' { Invoke-Program $programs.Operator @('services', 'on', '--for', '0.25') }
try {
    Invoke-Step 'The script loader loads firm A and firm B' {
        Invoke-Program $programs.Loader @("$firmA", (Join-Path $data 'firm-a.json'))
        if ($LASTEXITCODE -eq 0) { Invoke-Program $programs.Loader @("$firmB", (Join-Path $data 'firm-b.json')) }
    }

    Invoke-Step 'The test person signs in; the script loader makes them a user of firm A' {
        $identity = (Invoke-Program $programs.AccessTest @('whoami')) -join '' | ConvertFrom-Json
        if ($LASTEXITCODE -ne 0) { return }
        Write-Host "   Signed in: $($identity.signInName) $($identity.subject) ($($identity.issuer))"
        # Development sign-in gives no name; a person's sign-in must be -Person, not whoever signed in last.
        if ($identity.signInName -and $identity.signInName -ne $Person) {
            throw "Signed in as $($identity.signInName), not ${Person}: run again with -SignOut and sign in as $Person."
        }
        $member = Join-Path $work 'member.json'
        @{ operations = @(@{ action = 'Insert'; table = 'User'; row = @{ userId = (Get-UserId $identity.issuer $identity.subject); identityIssuer = $identity.issuer; identitySubject = $identity.subject } }) } |
            ConvertTo-Json -Depth 5 | Set-Content -Path $member -Encoding utf8
        Invoke-Program $programs.Loader @("$firmA", $member)
    }

    Invoke-Step 'access-test checks what the person may and may not do' { Invoke-Program $programs.AccessTest @('run', '--member', "$firmA", '--other', "$firmB") }

    Invoke-Step 'An export of firm A loads unchanged into firm C' {
        $exportA = Join-Path $work 'firm-a-export.json'; $exportC = Join-Path $work 'firm-c-export.json'
        Invoke-Program $programs.Operator @('export', "$firmA", $exportA)
        if ($LASTEXITCODE -eq 0) { Invoke-Program $programs.Loader @("$firmC", $exportA) }
        if ($LASTEXITCODE -eq 0) { Invoke-Program $programs.Operator @('export', "$firmC", $exportC) }
        if ($LASTEXITCODE -ne 0) { return }
        $countsA = Get-RowCount $exportA; $countsC = Get-RowCount $exportC
        Write-Host "   Firm A: $countsA"; Write-Host "   Firm C: $countsC"
        if ($countsA -ne $countsC) { throw 'firm C does not match firm A' }
    }

    Invoke-Step 'Compliance raises MissingCustodian for the Jones IRA and clears it' {
        Invoke-Program $programs.Loader @("$firmA", (Join-Path $data 'jones-ira.json'))
        if ($LASTEXITCODE -eq 0) { Invoke-Program $programs.Operator @('alerts', "$firmA", '--wait-for', 'MissingCustodian') }
        if ($LASTEXITCODE -eq 0) { Invoke-Program $programs.Loader @("$firmA", (Join-Path $data 'jones-ira-custodian.json')) }
        if ($LASTEXITCODE -eq 0) { Invoke-Program $programs.Operator @('alerts', "$firmA", '--wait-cleared', 'MissingCustodian') }
    }

    if ($MarketWaitSeconds -gt 0) {
        Invoke-Step "A bad print from the broker's quotes raises InvalidPrice, and the next tick clears it" {
            Invoke-Program $programs.Operator @('alerts', "$firmA", '--wait-for', 'InvalidPrice', '--timeout', "$MarketWaitSeconds")
            if ($LASTEXITCODE -eq 0) { Invoke-Program $programs.Operator @('alerts', "$firmA", '--wait-cleared', 'InvalidPrice') }
        }
    }

    Invoke-Step "The operator's local copy of firm A" { Invoke-Program $programs.Operator @('mirror', "$firmA") }
} finally {
    Invoke-Step 'The operator turns the services off' { Invoke-Program $programs.Operator @('services', 'off') }
    Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
}

Write-Host ''
if ($script:failures -eq 0) {
    Write-Host 'Every step got what it expected.' -ForegroundColor Green
} else {
    Write-Host "$($script:failures) step(s) did not get what they expected." -ForegroundColor Red
}
exit $script:failures
