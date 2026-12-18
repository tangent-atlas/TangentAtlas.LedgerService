<#
.SYNOPSIS
    The factory reset on this computer: empties the local ledger and the local Play Money Brokerage, then (with -Rebuild,
    once both are running again) loads the predefined people's starting points.

.DESCRIPTION
    Two steps, because the ledger and the Brokerage must be stopped to empty them and running to load them:

      1. .\tools\Reset-Local.ps1
         With the ledger and the Brokerage stopped (Ctrl+C in their windows): every tenant of the ledger goes (events,
         accounts, users), and every customer of the Brokerage (accounts, positions, orders, cash).  The schemas, the
         Brokerage's securities and prices, and the market data stay.  This is Reset-Tenant.ps1 -All.

      2. Start the Brokerage (.\tools\Start-LocalPlayMoney.ps1), then the ledger (.\tools\Start-LocalLedger.ps1), then
         .\tools\Reset-Local.ps1 -Rebuild
         loads, in turn (a browser opens for each: sign in as the person it names):
           stats@tangentatlas.com  the forward test (New-ForwardTest.ps1 -Start, by default today): Joe 20, Joe 100, SPY
           test@tangentatlas.com   an empty household (New-Household.ps1, tenant 6e657720-...-6f6c64000001)
           demo@tangentatlas.com   an empty household (New-Household.ps1, tenant 6e657720-...-6f6c64000002)

    The people themselves are Entra users (TangentAtlas.Platform's Config.Production.psd1); neither step touches them.
    A ledger's users are its tenants' rows, so they go in step 1 and come back in step 2.

.PARAMETER Rebuild
    Step 2: load the predefined people's starting points into the running ledger and Brokerage.

.PARAMETER Start
    The forward test's first day (default: today).  It is refused if still to come.

.PARAMETER DryRun
    Step 1: count what would be deleted; delete nothing.

.PARAMETER NoBuild
    Use the programs as last built.

.EXAMPLE
    .\tools\Reset-Local.ps1 -DryRun

.EXAMPLE
    .\tools\Reset-Local.ps1; <start the Brokerage and the ledger>; .\tools\Reset-Local.ps1 -Rebuild
#>
[CmdletBinding(SupportsShouldProcess, ConfirmImpact = 'High')]
param(
    [switch]$Rebuild,
    [datetime]$Start = (Get-Date).Date,
    [switch]$DryRun,
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'

if (-not $Rebuild) {
    if (-not $DryRun -and -not $PSCmdlet.ShouldProcess('every tenant of the local ledger and every customer of the local Play Money Brokerage', 'Delete')) { return }
    & (Join-Path $PSScriptRoot 'Reset-Tenant.ps1') -All -DryRun:$DryRun -NoBuild:$NoBuild -Confirm:$false
    if (-not $DryRun) {
        Write-Host "`nEmpty.  Start the Brokerage (.\tools\Start-LocalPlayMoney.ps1) and the ledger (.\tools\Start-LocalLedger.ps1), then: .\tools\Reset-Local.ps1 -Rebuild" -ForegroundColor Green
    }
    return
}

$steps = @(
    @{ Title = 'stats@tangentatlas.com: the forward test'; Script = 'New-ForwardTest.ps1'; Arguments = @{ Start = $Start; Person = 'stats@tangentatlas.com' } }
    @{ Title = 'test@tangentatlas.com: an empty household'; Script = 'New-Household.ps1'; Arguments = @{ Person = 'test@tangentatlas.com'; TenantId = [guid]'6e657720-686f-7573-6568-6f6c64000001' } }
    @{ Title = 'demo@tangentatlas.com: an empty household'; Script = 'New-Household.ps1'; Arguments = @{ Person = 'demo@tangentatlas.com'; TenantId = [guid]'6e657720-686f-7573-6568-6f6c64000002' } }
)

foreach ($step in $steps) {
    Write-Host "`n==== $($step.Title)  (sign in as $($step.Arguments.Person) when the browser opens)" -ForegroundColor Magenta
    $arguments = $step.Arguments
    & (Join-Path $PSScriptRoot $step.Script) @arguments -SignOut -NoBuild:$NoBuild
}
Write-Host "`nRebuilt: stats@ has the forward test, test@ and demo@ have empty households.  Sign in to the website as any of them." -ForegroundColor Green
