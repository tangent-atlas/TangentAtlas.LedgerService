<#
.SYNOPSIS
    Empties tenants of the ledger in its database, so they can be loaded again from their scripts and watched as they
    load: maintenance, with the ledger stopped.  By default, the Joe 10's tenant; with -All, every tenant, which leaves
    a known, empty environment after load, stress and health tests.

.DESCRIPTION
    The event log is append-only: no API deletes an event.  So this deletes the tenants' rows in the database itself,
    every table with a TenantId (events, accounts, users, Bellerophon's watermark), in one transaction, with the ledger
    stopped (it holds every tenant in memory; it would go on serving what is deleted).  Other tenants are not touched.
    Afterwards the tenants don't exist: load them again (the forward test's: .\tools\New-ForwardTest.ps1; the Joe 10's:
    .\tools\Set-Joe10.ps1) and watch the dashboard.

    The tenants' customers at the Play Money Brokerage go too (unless -KeepPlayMoney): each customer the ledger opened for
    a tenant (its key is the tenant's ID), with its accounts, positions, orders, executions and transactions.  With -All,
    every customer.  The Brokerage's securities, prices and closes stay.  Like the ledger, the Brokerage holds its book in
    memory, so it is stopped too.

    With -Production, against the ledger in Azure:
      1. finds the ledger's App Service and its database (from the app's connection string), and lets this computer's
         address through the SQL server's firewall (as TangentAtlas.Platform's scripts do);
         The Brokerage's App Service and database are found the same way (from the ledger's Broker__PlayMoneyAddress
         and the Brokerage's ConnectionStrings__PlayMoney);
      2. asks you to confirm, then stops the App Services (the ledger first) and waits until neither answers;
      3. deletes the tenants, then their Play Money customers, signed in as you (Authentication=Active Directory Default:
         you are the server's Entra administrator; run Connect-AzAccount first if Azure asks);
      4. starts the App Services again (the Brokerage first), always (even if step 3 failed), and waits until they answer.  The ledger loads
         every tenant before it takes traffic, so this takes a few minutes.  The service switches go back to their
         start-up settings (the App Service's Services__StartOn).  Don't run Set-MarketFeed.ps1 -On after: a feed
         already on until turned off would then stop after its -Hours.
    Pages open on the website lose the ledger while it is stopped: reload them after.

    Without -Production, against the databases Start-LocalLedger.ps1 and Start-LocalPlayMoney.ps1 use (AtlasLedger and
    PlayMoney on this computer's SQL Server): stop the local ledger and the local Brokerage first (Ctrl+C in their
    windows); this refuses while either answers.  Start them again after (the Brokerage first).

.PARAMETER TenantId
    The tenants to empty (default: the Joe 10's, 4a6f6531-3020-7061-7065-720000000001).

.PARAMETER All
    Empty every tenant in the database: every artifact of every test (load-test tenants, the health test's firms, the
    Joe 10).  The schema stays.  Then load the Joe 10 again: Set-Joe10.ps1 -Account, then -Holdings.  While there are no
    customers this is safe; it must be removed or locked down before the first real account data.

.PARAMETER KeepPlayMoney
    Leave the tenants' customers at the Play Money Brokerage (in production, the ledger alone is stopped; on this
    computer, the Brokerage may go on running).

.PARAMETER ClosedOnly
    Leave the tenant as it is and purge only what it has closed: a delete on the website closes a portfolio, account or
    chart, and its rows and events stay.  This deletes them, the models no remaining portfolio uses, and the closed
    accounts at the Play Money Brokerage.  Name one tenant with -TenantId.  If anything that stays names something that
    would go, nothing is deleted from the ledger.

.PARAMETER AssetId
    With -ClosedOnly: stocks or funds added by hand to delete as well.

.PARAMETER DryRun
    Count what would be deleted, table by table; delete nothing, stop nothing.

.PARAMETER Connection
    The local database (default: Start-LocalLedger.ps1's).  Not used with -Production.

.PARAMETER PlayMoneyConnection
    The local Brokerage's database (default: Start-LocalPlayMoney.ps1's).  Not used with -Production.

.PARAMETER NoBuild
    Use ledger-load as last built.

.PARAMETER Production
    Empty the tenants in Azure.

.EXAMPLE
    .\tools\Reset-Tenant.ps1 -Production -All -DryRun

.EXAMPLE
    .\tools\Reset-Tenant.ps1 -Production -DryRun

.EXAMPLE
    .\tools\Reset-Tenant.ps1 -Production; .\tools\Set-Joe10.ps1 -Production

.EXAMPLE
    .\tools\Reset-Tenant.ps1 -Production -TenantId a884ae73-759d-8d79-8f3e-a54550f8a187
    .\tools\New-ForwardTest.ps1 -Start 2026-12-31 -Production
    Empties the forward test's stats tenant and loads its household again.

.EXAMPLE
    .\tools\Reset-Tenant.ps1 -Production -ClosedOnly -TenantId 217f5407-bcb3-512c-ac2a-90b6182c9eeb -DryRun
    Lists what a household has closed, and counts the rows a purge would delete.
#>
[CmdletBinding(SupportsShouldProcess, ConfirmImpact = 'High')]
param(
    [guid[]]$TenantId = @('4a6f6531-3020-7061-7065-720000000001'),
    [switch]$All,
    [switch]$ClosedOnly,
    [guid[]]$AssetId = @(),
    [switch]$DryRun,
    [switch]$KeepPlayMoney,
    [string]$Connection = 'Server=localhost;Database=AtlasLedger;Trusted_Connection=True;TrustServerCertificate=True',
    [string]$PlayMoneyConnection = 'Server=localhost;Database=PlayMoney;Trusted_Connection=True;TrustServerCertificate=True',
    [switch]$NoBuild,
    [switch]$Production
)

$ErrorActionPreference = 'Stop'
if ($ClosedOnly -and ($All -or -not $PSBoundParameters.ContainsKey('TenantId') -or $TenantId.Count -ne 1)) { throw '-ClosedOnly purges one tenant: name it with -TenantId.' }
if ($AssetId -and -not $ClosedOnly) { throw '-AssetId goes with -ClosedOnly.' }
$repository = Split-Path $PSScriptRoot -Parent
$project = Join-Path $repository 'tools/AtlasLedger.LoadTest'
if (-not $NoBuild) {
    dotnet build $project --configuration Release --nologo --verbosity quiet
    if ($LASTEXITCODE -ne 0) { throw 'Building ledger-load failed.' }
}
$tool = Join-Path $project 'bin/Release/net11.0/ledger-load.dll'
$tenantArguments = if ($All) { @('--all') } else { @($TenantId | ForEach-Object { '--tenant', "$_" }) }
$which = if ($ClosedOnly) { "only what tenant $TenantId has closed" } elseif ($All) { 'EVERY tenant' } else { "tenant(s) $($TenantId -join ', ')" }

# What loads each emptied tenant again, for the closing hint: the forward test's household (New-ForwardTest.ps1), the Joe 10
# (Set-Joe10.ps1), or whatever else was in it.
function Get-ReloadHint {
    param([switch]$Production)
    $p = if ($Production) { ' -Production' } else { '' }
    $forwardTest = 'a884ae73-759d-8d79-8f3e-a54550f8a187'     # ForwardTestHousehold.DefaultTenantId
    $joe10 = '4a6f6531-3020-7061-7065-720000000001'
    $hints = foreach ($id in $(if ($All) { @($forwardTest, $joe10) } else { $TenantId | ForEach-Object { "$_" } })) {
        switch ($id) {
            $forwardTest { "the forward test: .\tools\New-ForwardTest.ps1 -Start <day>$p" }
            $joe10 { "the Joe 10: .\tools\Set-Joe10.ps1$p -Account, then -Holdings" }
            default { "tenant ${id}: load its scripts again" }
        }
    }
    'Then load ' + ($hints -join '; ')
}

function Invoke-Delete {
    param([Parameter(Mandatory)][string]$ConnectionString, [string]$Server, [switch]$Count)
    $arguments = @('clear-database', '--connection', $ConnectionString) + $tenantArguments
    if ($ClosedOnly) {
        # Both databases at once: the Brokerage's accounts are found by the numbers the ledger keeps.
        $arguments = @('purge-closed', '--connection', $ConnectionString) + $tenantArguments + @($AssetId | ForEach-Object { '--asset', "$_" })
        if ($playMoney) { $arguments += @('--playmoney', $playMoney.Connection, '--playmoney-server', $playMoney.Server) }
        if (-not $Server) { $Server = 'http://127.0.0.1:5180' }
    }
    if ($Server) { $arguments += @('--server', $Server) }
    if ($DryRun -or $Count) { $arguments += '--dry-run' }
    # Captured, both streams, and shown here: some terminals drop or reorder a child program's output.
    $said = @(& dotnet $tool @arguments 2>&1 | ForEach-Object { "$_" })
    $exitCode = $LASTEXITCODE
    $said | ForEach-Object { Write-Host "   $_" }
    if ($exitCode -ne 0) { throw "Deleting $(if ($ClosedOnly) { 'what is closed' } else { 'the tenants' }) failed (exit code $exitCode): nothing was deleted from the ledger.  It said: $($said -join ' ')" }
}

function Invoke-PlayMoneyDelete {
    param([switch]$Count)
    if ($ClosedOnly) { return }   # Invoke-Delete did both
    $arguments = @('clear-playmoney', '--connection', $playMoney.Connection, '--server', $playMoney.Server) + $tenantArguments
    if ($DryRun -or $Count) { $arguments += '--dry-run' }
    $said = @(& dotnet $tool @arguments 2>&1 | ForEach-Object { "$_" })
    $exitCode = $LASTEXITCODE
    $said | ForEach-Object { Write-Host "   $_" }
    if ($exitCode -ne 0) { throw "Deleting the Play Money customers failed (exit code $exitCode): none was deleted.  It said: $($said -join ' ')" }
}

if (-not $Production) {
    # The Brokerage first: clear-playmoney refuses while it answers, and then nothing at all is deleted.
    if (-not $KeepPlayMoney) {
        $playMoney = @{ Connection = $PlayMoneyConnection; Server = 'http://127.0.0.1:5190' }
        if (-not $DryRun) {
            try { Invoke-WebRequest -Uri "$($playMoney.Server)/health" -TimeoutSec 5 -UseBasicParsing | Out-Null; $answers = $true } catch { $answers = $false }
            if ($answers) { throw "The Brokerage answers at $($playMoney.Server): stop it first (Ctrl+C in Start-LocalPlayMoney.ps1's window), or run with -KeepPlayMoney.  Nothing was deleted." }
        }
        Write-Host "== The ledger's tenants ($which)" -ForegroundColor Cyan
        Invoke-Delete -ConnectionString $Connection
        if (-not $ClosedOnly) { Write-Host "== Their customers at the Play Money Brokerage" -ForegroundColor Cyan }
        Invoke-PlayMoneyDelete
    } else {
        Invoke-Delete -ConnectionString $Connection
    }
    if (-not $DryRun) { Write-Host "`nDone.  Start the Brokerage (.\tools\Start-LocalPlayMoney.ps1) and the ledger (.\tools\Start-LocalLedger.ps1) again, then load what you need (.\tools\Reset-Local.ps1 -Rebuild loads the predefined people's; after -ClosedOnly, nothing)." -ForegroundColor Green }
    return
}

# --- Production ---
$settingsPath = Join-Path ([Environment]::GetFolderPath('ApplicationData')) 'TangentAtlas\ledger-client.json'
if (-not (Test-Path $settingsPath)) { throw "$settingsPath is missing: run TangentAtlas.Platform's Deploy-EntraApplications.ps1 (it writes it)." }
$server = (Get-Content $settingsPath -Raw | ConvertFrom-Json).server.TrimEnd('/')
$appName = ([Uri]$server).Host.Split('.')[0]
if (-not (Get-AzContext)) { Connect-AzAccount | Out-Null }
$app = Get-AzWebApp | Where-Object { $_.Name -eq $appName } | Select-Object -First 1
if (-not $app) { throw "No App Service named '$appName' (from $server) in this Azure subscription: Set-AzContext to the Tangent Atlas subscription." }
$app = Get-AzWebApp -ResourceGroupName $app.ResourceGroup -Name $app.Name
$setting = $app.SiteConfig.AppSettings | Where-Object { $_.Name -eq 'ConnectionStrings__Ledger' } | Select-Object -First 1
if (-not $setting) { throw "$appName has no ConnectionStrings__Ledger setting." }

# The app's connection string, signed in as you instead of as the app's managed identity.  Parsed by hand: PowerShell
# treats a DbConnectionStringBuilder as a dictionary, so setting its ConnectionString adds an entry instead of parsing.
$parts = [ordered]@{}   # keys compare without case
foreach ($pair in $setting.Value -split ';') {
    if ($pair -match '^\s*([^=]+?)\s*=\s*(.*?)\s*$') { $parts[$Matches[1]] = $Matches[2] }
}
foreach ($key in 'Authentication', 'User ID', 'UserID', 'UID') { $parts.Remove($key) }
$parts['Authentication'] = 'Active Directory Default'
# Azure SQL's free offer pauses an idle database; resuming takes up to a minute, longer than the default 15 seconds.
$parts['Connect Timeout'] = '120'
$databaseConnection = ($parts.GetEnumerator() | ForEach-Object { "$($_.Key)=$($_.Value)" }) -join ';'
$sqlAddress = if ($parts.Contains('Server')) { $parts['Server'] } elseif ($parts.Contains('Data Source')) { $parts['Data Source'] } else { '' }
$databaseName = if ($parts.Contains('Database')) { $parts['Database'] } elseif ($parts.Contains('Initial Catalog')) { $parts['Initial Catalog'] } else { '' }
$sqlServerName = ($sqlAddress -replace '^tcp:', '' -replace ',\d+$', '').Split('.')[0]
if (-not $sqlServerName -or -not $databaseName) { throw "Couldn't read the SQL server and database from $appName's ConnectionStrings__Ledger setting." }
Write-Host "The ledger: $server (App Service $appName in $($app.ResourceGroup)); database $databaseName on $sqlServerName" -ForegroundColor Cyan

# The Play Money Brokerage: its App Service from the ledger's Broker__PlayMoneyAddress, its database from its own setting.
$playMoney = $null
if (-not $KeepPlayMoney) {
    $address = ($app.SiteConfig.AppSettings | Where-Object { $_.Name -eq 'Broker__PlayMoneyAddress' } | Select-Object -First 1).Value
    if (-not $address) { throw "$appName has no Broker__PlayMoneyAddress setting: run with -KeepPlayMoney to empty the ledger's tenants only." }
    $playMoneyName = ([Uri]$address).Host.Split('.')[0]
    $playMoneyApp = Get-AzWebApp | Where-Object { $_.Name -eq $playMoneyName } | Select-Object -First 1
    if (-not $playMoneyApp) { throw "No App Service named '$playMoneyName' (from $address) in this Azure subscription." }
    $playMoneyApp = Get-AzWebApp -ResourceGroupName $playMoneyApp.ResourceGroup -Name $playMoneyApp.Name
    $playMoneySetting = $playMoneyApp.SiteConfig.AppSettings | Where-Object { $_.Name -eq 'ConnectionStrings__PlayMoney' } | Select-Object -First 1
    if (-not $playMoneySetting) { throw "$playMoneyName has no ConnectionStrings__PlayMoney setting." }
    $pmParts = [ordered]@{}
    foreach ($pair in $playMoneySetting.Value -split ';') {
        if ($pair -match '^\s*([^=]+?)\s*=\s*(.*?)\s*$') { $pmParts[$Matches[1]] = $Matches[2] }
    }
    foreach ($key in 'Authentication', 'User ID', 'UserID', 'UID') { $pmParts.Remove($key) }
    $pmParts['Authentication'] = 'Active Directory Default'
    $pmParts['Connect Timeout'] = '120'
    $pmAddress = if ($pmParts.Contains('Server')) { $pmParts['Server'] } elseif ($pmParts.Contains('Data Source')) { $pmParts['Data Source'] } else { '' }
    if (($pmAddress -replace '^tcp:', '' -replace ',\d+$', '').Split('.')[0] -ne $sqlServerName) {
        throw "The Brokerage's database is on '$pmAddress', not the ledger's SQL server '$sqlServerName': this script lets only that one through its firewall."
    }
    $playMoney = @{
        App = $playMoneyApp
        Server = $address.TrimEnd('/')
        Connection = ($pmParts.GetEnumerator() | ForEach-Object { "$($_.Key)=$($_.Value)" }) -join ';'
    }
    Write-Host "The Brokerage: $($playMoney.Server) (App Service $playMoneyName in $($playMoneyApp.ResourceGroup))" -ForegroundColor Cyan
}

# This computer's address through the SQL server's firewall, as TangentAtlas.Platform's Set-SqlClientFirewallRule does.
$sqlServer = Get-AzSqlServer | Where-Object { $_.ServerName -eq $sqlServerName } | Select-Object -First 1
if (-not $sqlServer) { throw "No SQL server named '$sqlServerName' in this subscription." }
$myIp = (Invoke-RestMethod -Uri 'https://api.ipify.org' -TimeoutSec 10).Trim()
$ruleName = "Deployer-$env:COMPUTERNAME"
$rule = Get-AzSqlServerFirewallRule -ResourceGroupName $sqlServer.ResourceGroupName -ServerName $sqlServerName -FirewallRuleName $ruleName -ErrorAction SilentlyContinue
if (-not $rule -or $rule.StartIpAddress -ne $myIp) {
    Write-Host "   Letting this computer ($myIp) through the SQL server's firewall ('$ruleName')..."
    if ($rule) {
        Set-AzSqlServerFirewallRule -ResourceGroupName $sqlServer.ResourceGroupName -ServerName $sqlServerName -FirewallRuleName $ruleName -StartIpAddress $myIp -EndIpAddress $myIp | Out-Null
    } else {
        New-AzSqlServerFirewallRule -ResourceGroupName $sqlServer.ResourceGroupName -ServerName $sqlServerName -FirewallRuleName $ruleName -StartIpAddress $myIp -EndIpAddress $myIp | Out-Null
    }
    Start-Sleep -Seconds 20
}

# Count first, with the ledger still running: it shows what will go, and wakes a paused database before the ledger stops.
Write-Host "`n== What would be deleted (the ledger is still running)" -ForegroundColor Cyan
Invoke-Delete -ConnectionString $databaseConnection -Count
if ($playMoney) { Invoke-PlayMoneyDelete -Count }
if ($DryRun) {
    return
}

function Test-Ledger {
    try { (Invoke-WebRequest -Uri "$server/version" -TimeoutSec 10 -UseBasicParsing).StatusCode -eq 200 } catch { $false }
}

# Waits until the ledger answers (or, stopping, has stopped answering: three checks in a row, 5 seconds apart, since an App
# Service being stopped can miss one answer and then answer again while it shuts down).
function Wait-Ledger {
    param([Parameter(Mandatory)][bool]$Answering, [Parameter(Mandatory)][int]$Seconds)
    $deadline = (Get-Date).AddSeconds($Seconds)
    $needed = if ($Answering) { 1 } else { 3 }
    $inARow = 0
    while ($true) {
        $inARow = if ((Test-Ledger) -eq $Answering) { $inARow + 1 } else { 0 }
        if ($inARow -ge $needed) { return $true }
        if ((Get-Date) -gt $deadline) { return $false }
        Start-Sleep -Seconds 5
    }
}

function Wait-PlayMoney {
    param([Parameter(Mandatory)][bool]$Answering, [Parameter(Mandatory)][int]$Seconds)
    $deadline = (Get-Date).AddSeconds($Seconds)
    $needed = if ($Answering) { 1 } else { 3 }
    $inARow = 0
    while ($true) {
        $answers = try { (Invoke-WebRequest -Uri "$($playMoney.Server)/version" -TimeoutSec 10 -UseBasicParsing).StatusCode -eq 200 } catch { $false }
        $inARow = if ($answers -eq $Answering) { $inARow + 1 } else { 0 }
        if ($inARow -ge $needed) { return $true }
        if ((Get-Date) -gt $deadline) { return $false }
        Start-Sleep -Seconds 5
    }
}

$what = "Stop the production ledger ($appName)$(if ($playMoney) { " and the Play Money Brokerage ($($playMoney.App.Name))" }), delete $which$(if ($playMoney -and -not $ClosedOnly) { ' and their Play Money customers' }), and start them again"
if (-not $PSCmdlet.ShouldContinue("$what?  It is down for a few minutes.", 'Reset tenants in production')) {
    Write-Host 'Nothing done.'
    return
}

Write-Host "`n== Stopping the ledger" -ForegroundColor Cyan
Stop-AzWebApp -ResourceGroupName $app.ResourceGroup -Name $app.Name | Out-Null
try {
    if ($playMoney) {
        Write-Host "`n== Stopping the Play Money Brokerage" -ForegroundColor Cyan
        Stop-AzWebApp -ResourceGroupName $playMoney.App.ResourceGroup -Name $playMoney.App.Name | Out-Null
    }
    if (-not (Wait-Ledger -Answering $false -Seconds 180)) { throw 'The ledger still answers three minutes after stopping: nothing was deleted.' }
    if ($playMoney -and -not (Wait-PlayMoney -Answering $false -Seconds 180)) { throw 'The Brokerage still answers three minutes after stopping: nothing was deleted.' }
    Write-Host "`n== Deleting the tenants" -ForegroundColor Cyan
    for ($attempt = 1; ; $attempt++) {
        try {
            Invoke-Delete -ConnectionString $databaseConnection -Server $server
            break
        } catch {
            # The tool refuses while the ledger answers: still shutting down.  Wait for it, then try again.
            if ($attempt -ge 6 -or "$_" -notmatch 'A ledger answers at') { throw }
            Write-Host "   The ledger is still shutting down; trying again in 15 seconds (attempt $attempt of 6)."
            Start-Sleep -Seconds 15
        }
    }
    if ($playMoney) {
        if (-not $ClosedOnly) { Write-Host "`n== Deleting their Play Money customers" -ForegroundColor Cyan }
        Invoke-PlayMoneyDelete
    }
} finally {
    if ($playMoney) {
        Write-Host "`n== Starting the Play Money Brokerage" -ForegroundColor Cyan
        Start-AzWebApp -ResourceGroupName $playMoney.App.ResourceGroup -Name $playMoney.App.Name | Out-Null
        if (Wait-PlayMoney -Answering $true -Seconds 600) { Write-Host '   The Brokerage answers again.' -ForegroundColor Green }
        else { Write-Warning "The Brokerage hasn't answered within ten minutes: check its App Service's log stream in the portal." }
    }
    Write-Host "`n== Starting the ledger (it loads every tenant first: a few minutes)" -ForegroundColor Cyan
    Start-AzWebApp -ResourceGroupName $app.ResourceGroup -Name $app.Name | Out-Null
    if (Wait-Ledger -Answering $true -Seconds 600) {
        Write-Host '   The ledger answers again.' -ForegroundColor Green
    } else {
        Write-Warning "The ledger hasn't answered within ten minutes: check the App Service's log stream in the portal."
    }
}

Write-Host "`nDone.  The service switches are back to their start-up settings.  Reload the dashboard.  $(if (-not $ClosedOnly) { Get-ReloadHint -Production })" -ForegroundColor Green
