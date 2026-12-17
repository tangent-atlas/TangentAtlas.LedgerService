<#
.SYNOPSIS
    Loads the Joe 10 paper account into a tenant of the ledger (the one on this computer, or with -Production the one in
    Azure) and makes the statistics person (statistics@tangentatlas.com; -Person for another) a user of it, so the website
    shows it live when they sign in.

.DESCRIPTION
    Against the server Start-LocalLedger.ps1 runs (its settings, %APPDATA%\TangentAtlas\ledger-client.local.json), or
    with -Production the server in Azure (%APPDATA%\TangentAtlas\ledger-client.json, which TangentAtlas.Platform's
    Deploy-EntraApplications.ps1 writes; the tools sign in with their certificate, from this computer's address):
      1. test-data joe10 writes the household's scripts (from -StatePath, the forward test's state, or a generic Joe 10).
         The forward test's clone beside this repository is updated first (git pull), and the state must be as of the
         latest close EODHD has: a state older than that stops the script, since it would load last week's holdings.
         With the state, it also reads SPY's last closes from EODHD (the token as Start-LocalLedger.ps1 keeps it: the
         EODHD_API_TOKEN environment variable, or %APPDATA%\TangentAtlas\eodhd-token.xml, encrypted for you), which set
         the SPY Benchmark's share in SPY by the Joe 10's thermostat.  The licensed closes stay in the temporary folder.
      2. access-test whoami signs the person in (a browser opens the first time: sign in as -Person; it stops if the
         remembered sign-in is someone else's); script-loader makes them a user of the tenant, first, so a page they have open
         shows the account as it loads (within the website's tenant refresh, ten seconds).
      3. The accounts (-Account): script-loader loads the reference (the household; the Joe 10 portfolio with its model
         and its Play Money account at the simulated broker, Play Money Brokerage; the assets), then the rest of the
         household (beside the Joe 10 the SPY Benchmark portfolio with its model and its own Play Money account), the Play
         Money broker's three funds for a reserve asset, stars the Joe 10 and the SPY Benchmark for
         the person, the jobs (orders at 3:45 pm New York on market days) and both
         models' weights.  The accounts appear at $0.
      4. The holdings (-Holdings): script-loader loads the history (the deposit, then the purchases at the state's
         close), then the household's (the benchmark's deposit and its SPY), one
         transaction every -PauseSeconds, so a page open on the account shows each arrive.
    Without -Account or -Holdings, it does both, one after the other.  Separately, the account can be opened in the
    website before its holdings load:
      .\tools\Set-Joe10.ps1 -Production -Account      (then open the Joe 10 in the website)
      .\tools\Set-Joe10.ps1 -Production -Holdings
    The account is created in an empty tenant: if the tenant already has events, it stops and says so.  To load it again
    and watch it arrive, empty the tenant first with .\tools\Reset-Tenant.ps1 (in the database, with the ledger
    stopped: the event log is append-only).  The holdings need the account; loading them twice changes nothing.

.PARAMETER TenantId
    The tenant (default: the Joe 10's own, the same every time).

.PARAMETER StatePath
    The Joe 10's state: by default the forward test's, state\joe10.json in TangentAtlas.ForwardTest beside this
    repository (repos\tangent-atlas\TangentAtlas.ForwardTest), brought up to date with git pull before it is read.
    Whichever state is used, it must be as of the latest close EODHD has.  The scripts are written to a temporary
    folder and deleted afterwards.

.PARAMETER Generic
    Load the generic Joe 10 instead: $1,000,000 of Play Money in cash, as is the SPY Benchmark's; their models buy at the
    first trading window (3:45 pm New York, while the trading switch is on), at real prices.

.PARAMETER Account
    Only create the household, the Joe 10 portfolio and its account (with the model, assets, jobs and weights), empty.

.PARAMETER Holdings
    Only load the holdings (the deposit and the purchases) into the account already created.

.PARAMETER Favorites
    Only star the Joe 10 and the SPY Benchmark for -Person, in a tenant already loaded (starring twice changes
    nothing).

.PARAMETER Alerts
    Only raise the demo's errors and warnings on the Joe 10's Play Money account (one error, two warnings; rules named
    "Demo.…", which no rule of the ledger clears), in a tenant already loaded, so the dashboard's errors-and-warnings card
    can be seen.  Raising them twice changes nothing.

.PARAMETER ClearAlerts
    Only take the demo's errors and warnings away again (the ledger's own alerts are left to its rules).

.PARAMETER RiskSetting
    Only give the Joe 10 and the SPY Benchmark, in a tenant already loaded, the 15% risk setting a new load has: each
    model's cash rule becomes the volatility target (15%, over 21 daily returns) and its weights relative (the Joe 10's
    divided by their total, so they add up to one; the benchmark's SPY at one).  The ledger's thermostat then sets the cash
    each close, and the portfolio's status says how.  Doing it twice changes nothing.

.PARAMETER PauseSeconds
    How long to wait between the history's transactions, to watch each arrive in the website (default 1; 0 loads them
    at once).

.PARAMETER NoBuild
    Use the programs as last built.

.PARAMETER Production
    Load it into the ledger in Azure instead of the one on this computer.

.PARAMETER SignOut
    Forget access-test's remembered sign-in first, so the browser opens and you can sign in as -Person.

.PARAMETER Person
    Who signs in and becomes the tenant's user: one of the predefined people (TangentAtlas.Platform's
    Config.Production.psd1).  By default statistics@tangentatlas.com, since the Joe 10 is the forward test's: its
    portfolios are read only by convention.  test@tangentatlas.com for a Joe 10 to try things on, in another -TenantId.

.EXAMPLE
    .\tools\Set-Joe10.ps1 -SignOut

.EXAMPLE
    .\tools\Set-Joe10.ps1 -Production

.EXAMPLE
    .\tools\Set-Joe10.ps1 -RiskSetting
    Give the loaded Joe 10 and SPY Benchmark the 15% risk setting, in place.

.EXAMPLE
    .\tools\Set-Joe10.ps1 -Alerts -NoBuild
    Raise the demo's one error and two warnings on the Joe 10's account (-ClearAlerts takes them away).

.EXAMPLE
    .\tools\Reset-Tenant.ps1 -Production; .\tools\Set-Joe10.ps1 -Production -Account; .\tools\Set-Joe10.ps1 -Production -Holdings
    Empty the Joe 10's tenant, create the account, then (with the account open in the website) load its holdings.
#>
[CmdletBinding()]
param(
    [guid]$TenantId = '4a6f6531-3020-7061-7065-720000000001',
    [string]$StatePath = (Join-Path (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent) 'TangentAtlas.ForwardTest\state\joe10.json'),
    [switch]$Generic,
    [switch]$Account,
    [switch]$Holdings,
    [switch]$Favorites,
    [switch]$Alerts,
    [switch]$ClearAlerts,
    [switch]$RiskSetting,
    [ValidateRange(0, 60)][double]$PauseSeconds = 1,
    [switch]$NoBuild,
    [switch]$Production,
    [switch]$SignOut,
    [ValidateSet('statistics@tangentatlas.com', 'test@tangentatlas.com', 'demo@tangentatlas.com')][string]$Person = 'statistics@tangentatlas.com'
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
    throw "The ledger at $server doesn't answer: start it first ($(if ($Production) { 'check the App Service' } else { 'F5 on AtlasLedger.Server in Visual Studio, or .\tools\Start-LocalLedger.ps1' }))."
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

# A key derived from a name (SHA-256, as a version-8 GUID), the same every time: as the test data's own keys are made.
function Get-DerivedKey {
    param([Parameter(Mandatory)][string]$Name)
    $hash = [Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($Name))
    $hash[6] = ($hash[6] -band 0x0F) -bor 0x80; $hash[8] = ($hash[8] -band 0x3F) -bor 0x80
    $hex = -join ($hash[0..15] | ForEach-Object { $_.ToString('x2') })
    [guid]"$($hex.Substring(0, 8))-$($hex.Substring(8, 4))-$($hex.Substring(12, 4))-$($hex.Substring(16, 4))-$($hex.Substring(20, 12))"
}

# The test person's user row in a tenant: its key derived from who they are, so making them a user twice is one row.
function Get-UserId {
    param([Parameter(Mandatory)][string]$Issuer, [Parameter(Mandatory)][string]$Subject)
    Get-DerivedKey "tangent-atlas/user/$Issuer/$Subject"
}

# The demo's two models, given the risk setting a new load has (Joe10Account.ModelOf with 15%): read as the operator, each
# model row updated at the version it was read at, and its weights made relative.
function Set-RiskSetting {
    $export = Join-Path $work 'tenant.json'
    & dotnet $programs.Operator.Path export "$TenantId" $export 2>$null | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Couldn't read tenant $TenantId (ledger-operator export failed): load it first." }
    $rows = (Get-Content $export -Raw | ConvertFrom-Json).operations
    $operations = @()
    foreach ($modelId in @((Get-DerivedKey 'tangent-atlas/test-data/joe10/model'), (Get-DerivedKey 'tangent-atlas/test-data/joe10/model/spy-benchmark'))) {
        $model = ($rows | Where-Object { $_.table -eq 'Model' -and [guid]$_.row.modelId -eq $modelId }).row
        if (-not $model) { Write-Warning "Model $modelId isn't in tenant ${TenantId}; skipped."; continue }
        $operations += @{ action = 'Update'; table = 'Model'; key = @{ modelId = $model.modelId }; row = @{
            modelId = $model.modelId; name = $model.name; modelKind = $model.modelKind; band = $model.band
            cashRule = 'VolatilityTarget'; volatilityTarget = 0.15; volatilityWindow = 21; rowVersion = $model.rowVersion } }
        $weights = @($rows | Where-Object { $_.table -eq 'Weight' -and [guid]$_.row.modelId -eq $modelId -and $null -ne $_.row.fraction -and $_.row.fraction -gt 0 })
        $total = ($weights | ForEach-Object { [decimal]$_.row.fraction } | Measure-Object -Sum).Sum
        foreach ($weight in $weights) {
            $fraction = [Math]::Round([decimal]$weight.row.fraction / $total, 6, [MidpointRounding]::ToZero)
            $operations += @{ action = 'Update'; table = 'Weight'; key = @{ modelId = $weight.row.modelId; assetId = $weight.row.assetId }; row = @{
                modelId = $weight.row.modelId; assetId = $weight.row.assetId; fraction = $fraction; rowVersion = $weight.row.rowVersion } }
        }
    }
    $file = Join-Path $work 'risk-setting.json'
    @{ operations = $operations } | ConvertTo-Json -Depth 5 | Set-Content -Path $file -Encoding utf8
    Invoke-Program $programs.Loader @("$TenantId", $file)
}

# The demo's errors and warnings on the Joe 10's Play Money account (its key as Joe10Account.AccountId makes it).  Each
# alert's key is derived from its rule, so raising them twice is the same three rows.
function Set-DemoAlerts {
    param([switch]$Clear)
    $accountId = Get-DerivedKey 'tangent-atlas/test-data/joe10/account'
    $file = Join-Path $work 'alerts.json'
    if ($Clear) {
        $export = Join-Path $work 'tenant.json'
        & dotnet $programs.Operator.Path export "$TenantId" $export 2>$null | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "Couldn't read tenant $TenantId (ledger-operator export failed)." }
        $operations = @((Get-Content $export -Raw | ConvertFrom-Json).operations |
            Where-Object { $_.table -eq 'Alert' -and $_.row.rule -like 'Demo.*' } |
            ForEach-Object { @{ action = 'Delete'; table = 'Alert'; key = @{ alertId = $_.row.alertId }; rowVersion = $_.row.rowVersion } })
        if ($operations.Count -eq 0) { Write-Host '   There are no demo alerts.'; return }
    } else {
        $demo = @(
            @{ rule = 'Demo.OrderRejected'; severity = 'Error'; message = 'The broker rejected Buy 100 shares of AAPL'; detail = 'Schwab refused the order to buy 100 shares of AAPL on November 26: the account may only close positions until its documents are updated.' },
            @{ rule = 'Demo.CashBelowMinimum'; severity = 'Warning'; message = "Cash is below the model's 2% minimum"; detail = 'Cash is 1.4% of the Joe 10; the model keeps at least 2%. The next rebalance sells enough to restore it.' },
            @{ rule = 'Demo.HoldingsStale'; severity = 'Warning'; message = 'Schwab positions are late updating'; detail = "Schwab hasn't sent the account's positions since the close of November 26, so its value and the model's orders may be off." }
        )
        $operations = @(foreach ($alert in $demo) {
            @{ action = 'Insert'; table = 'Alert'; row = @{ alertId = (Get-DerivedKey "tangent-atlas/test-data/joe10/alert/$($alert.rule)"); nodeId = $accountId; rule = $alert.rule; severity = $alert.severity; message = $alert.message; detail = $alert.detail } }
        })
    }
    @{ operations = $operations } | ConvertTo-Json -Depth 5 | Set-Content -Path $file -Encoding utf8
    Invoke-Program $programs.Loader @("$TenantId", $file)
}

function Invoke-Program {
    param([Parameter(Mandatory)][hashtable]$Program, [Parameter(Mandatory)][string[]]$Arguments)
    & dotnet $Program.Path @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$($Program.Assembly) $($Arguments -join ' ') failed (exit code $LASTEXITCODE)." }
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

# The person's favorites: the Joe 10 first, then the SPY Benchmark (the portfolios in the two references, in order).
function Add-Favorites {
    param([Parameter(Mandatory)]$Identity)
    $userId = Get-UserId $Identity.issuer $Identity.subject
    $portfolioIds = foreach ($name in 'joe10-reference.json', 'household-reference.json') {
        ((Get-Content (Join-Path $work $name) -Raw | ConvertFrom-Json).operations | Where-Object { $_.table -eq 'Portfolio' }).row.portfolioId
    }
    $position = 0
    $operations = @(foreach ($portfolioId in $portfolioIds) { @{ action = 'Insert'; table = 'Favorite'; row = @{ userId = $userId; nodeId = $portfolioId; position = $position++ } } })
    $favorite = Join-Path $work 'favorite.json'
    @{ operations = $operations } | ConvertTo-Json -Depth 5 | Set-Content -Path $favorite -Encoding utf8
    Invoke-Program $programs.Loader @("$TenantId", $favorite)
}

$work = Join-Path ([IO.Path]::GetTempPath()) "joe10-$([guid]::NewGuid().ToString('N').Substring(0, 8))"
New-Item -ItemType Directory -Path $work | Out-Null
try {
    if ($RiskSetting) {
        Write-Host "`n== The 15% risk setting for the Joe 10 and the SPY Benchmark" -ForegroundColor Cyan
        Set-RiskSetting
        Write-Host "`nBoth models now hold 15%: their cash is set by the thermostat at each close." -ForegroundColor Green
        return
    }

    if ($Alerts -or $ClearAlerts) {
        Write-Host "`n== The demo's errors and warnings on the Joe 10's account" -ForegroundColor Cyan
        Set-DemoAlerts -Clear:$ClearAlerts
        Write-Host "`n$(if ($ClearAlerts) { 'Cleared.' } else { 'Raised: one error, two warnings.' })" -ForegroundColor Green
        return
    }

    Write-Host "`n== The Joe 10's scripts" -ForegroundColor Cyan
    $testDataArguments = @('joe10', '--out', $work)
    if (-not $Generic) {
        if (-not (Test-Path $StatePath)) {
            throw "The forward test's state isn't at ${StatePath}: clone tangent-atlas/TangentAtlas.ForwardTest beside this repository, name it with -StatePath, or load the generic Joe 10 with -Generic."
        }
        # The forward test commits its state after each close; a clone that isn't pulled holds an old one.
        $forwardTest = Split-Path (Split-Path (Resolve-Path $StatePath).Path -Parent) -Parent
        if (-not $PSBoundParameters.ContainsKey('StatePath') -and (Test-Path (Join-Path $forwardTest '.git'))) {
            Write-Host "   Updating the forward test's clone: $forwardTest"
            & git -C $forwardTest pull --ff-only --quiet
            if ($LASTEXITCODE -ne 0) { Write-Warning "git pull in $forwardTest failed; checking the state's date against EODHD instead." }
        }
        $testDataArguments += @('--state', (Resolve-Path $StatePath).Path)

        # SPY's closes for the benchmark's thermostat: licensed, so fetched here, kept in the temporary folder only.
        $tokenPath = Join-Path ([Environment]::GetFolderPath('ApplicationData')) 'TangentAtlas\eodhd-token.xml'
        if ($env:EODHD_API_TOKEN) {
            $token = $env:EODHD_API_TOKEN
        } else {
            if (-not (Test-Path $tokenPath)) {
                New-Item -ItemType Directory -Force -Path (Split-Path $tokenPath) | Out-Null
                Read-Host -AsSecureString 'EODHD API token (typed hidden; kept encrypted for you on this computer)' | Export-Clixml -Path $tokenPath
            }
            $token = [Net.NetworkCredential]::new('', (Import-Clixml -Path $tokenPath)).Password
        }
        if (-not $token) { throw "The EODHD token is empty: delete $tokenPath and run again, or use -Generic." }
        $stateDate = (Get-Content $StatePath -Raw | ConvertFrom-Json).last_date
        $lastDate = [datetime]::ParseExact($stateDate, 'yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture)
        $from = $lastDate.AddDays(-50).ToString('yyyy-MM-dd')
        $today = (Get-Date).ToString('yyyy-MM-dd')
        $spyCloses = Join-Path $work 'spy-closes.json'
        try {
            # Up to today, not to the state's date, so a newer close shows the state is stale (test-data reads only the
            # closes up to the state's date).
            Invoke-WebRequest -Uri "https://eodhd.com/api/eod/SPY.US?from=$from&to=$today&period=d&fmt=json&api_token=$token" -OutFile $spyCloses -UseBasicParsing | Out-Null
        } catch {
            throw "Couldn't read SPY's closes from EODHD ($($_.Exception.Message)).  Check the token (delete $tokenPath to enter it again), or use -Generic."
        }
        $latestClose = @(Get-Content $spyCloses -Raw | ConvertFrom-Json) | ForEach-Object { $_.date } | Sort-Object | Select-Object -Last 1
        if (-not $latestClose) { throw "EODHD returned no closes for SPY from $from to $today." }
        if ($latestClose -gt $stateDate) {
            throw "The Joe 10's state ($StatePath) is as of the close of $stateDate, but EODHD has closes to ${latestClose}: loading it would put that day's holdings and prices in the ledger.  Pull TangentAtlas.ForwardTest (git pull), or wait for the forward test's daily run (it commits the morning after each close), then run this again."
        }
        Write-Host "   The state is as of the close of $stateDate, the latest EODHD has."
        $testDataArguments += @('--spy', $spyCloses)
    }
    Invoke-Program $programs.TestData $testDataArguments

    if ($Favorites) {
        Write-Host "`n== $Person's favorites: the Joe 10 and the SPY Benchmark" -ForegroundColor Cyan
        if ($SignOut) { Invoke-Program $programs.AccessTest @('sign-out') }
        $identity = (& dotnet $programs.AccessTest.Path whoami) -join '' | ConvertFrom-Json
        if ($LASTEXITCODE -ne 0 -or -not $identity.subject) { throw 'access-test whoami failed.' }
        Assert-SignedInPerson $identity
        Add-Favorites $identity
        Write-Host "`nStarred for $($identity.subject)." -ForegroundColor Green
        return
    }

    $both = -not $Account -and -not $Holdings
    if ($Account -or $both) {
        Write-Host "`n== Tenant $TenantId" -ForegroundColor Cyan
        # A new tenant answers 404 here, which is what we want: its message isn't shown.
        $existing = (& dotnet $programs.Operator.Path events "$TenantId" --json --last 1 2>$null) -join ''
        if ($LASTEXITCODE -eq 0 -and $existing.Trim()) {
            throw "Tenant $TenantId already has events: it is loaded.  Empty it first: .\tools\Reset-Tenant.ps1 -TenantId $TenantId$(if ($Production) { ' -Production' })"
        }
        Write-Host "`n== $Person signs in; they become a user of the tenant" -ForegroundColor Cyan
        if ($SignOut) { Invoke-Program $programs.AccessTest @('sign-out') }
        $identity = (& dotnet $programs.AccessTest.Path whoami) -join '' | ConvertFrom-Json
        if ($LASTEXITCODE -ne 0 -or -not $identity.subject) { throw 'access-test whoami failed.' }
        Write-Host "   Signed in: $($identity.signInName) $($identity.subject) ($($identity.issuer))"
        Assert-SignedInPerson $identity
        $member = Join-Path $work 'member.json'
        @{ operations = @(@{ action = 'Insert'; table = 'User'; row = @{ userId = (Get-UserId $identity.issuer $identity.subject); identityIssuer = $identity.issuer; identitySubject = $identity.subject } }) } |
            ConvertTo-Json -Depth 5 | Set-Content -Path $member -Encoding utf8
        Invoke-Program $programs.Loader @("$TenantId", $member)
        Write-Host "`n== The account at the simulated broker" -ForegroundColor Cyan
        Invoke-Program $programs.Loader @("$TenantId", (Join-Path $work 'joe10-reference.json'))
        Write-Host "`n== The rest of the household: the SPY Benchmark beside the Joe 10" -ForegroundColor Cyan
        Invoke-Program $programs.Loader @("$TenantId", (Join-Path $work 'household-reference.json'))
        Write-Host "`n== What the Play Money broker offers for a reserve asset (BIL, SGOV, TLT)" -ForegroundColor Cyan
        Invoke-Program $programs.Loader @("$TenantId", (Join-Path $work 'playmoney-listings.json'))

        Add-Favorites $identity
        Invoke-Program $programs.Loader @("$TenantId", (Join-Path $work 'joe10-weights.json'))
        Invoke-Program $programs.Loader @("$TenantId", (Join-Path $work 'household-weights.json'))
        Write-Host "`nThe household's accounts are in tenant $TenantId, empty, and $($identity.subject) is their user." -ForegroundColor Green
    }

    if ($Holdings -or $both) {
        if ($Holdings) {
            # The holdings go into the account already created: read as the operator.
            $export = Join-Path $work 'tenant.json'
            & dotnet $programs.Operator.Path export "$TenantId" $export 2>$null | Out-Null
            $accounts = if ($LASTEXITCODE -eq 0) { @((Get-Content $export -Raw | ConvertFrom-Json).operations | Where-Object { $_.table -eq 'Account' }) } else { @() }
            if ($accounts.Count -eq 0) {
                throw "Tenant $TenantId has no account yet: create it first with .\tools\Set-Joe10.ps1$(if ($Production) { ' -Production' }) -Account"
            }
        } else {
            Start-Sleep -Seconds $PauseSeconds
        }

        Write-Host "`n== The holdings: the deposit, then each purchase" -ForegroundColor Cyan
        Invoke-Program $programs.Loader @("$TenantId", (Join-Path $work 'joe10-history.json'), '--pause', $PauseSeconds.ToString([Globalization.CultureInfo]::InvariantCulture))
        Write-Host "`n== The household: the SPY Benchmark's deposit and its SPY" -ForegroundColor Cyan
        Invoke-Program $programs.Loader @("$TenantId", (Join-Path $work 'household-history.json'), '--pause', $PauseSeconds.ToString([Globalization.CultureInfo]::InvariantCulture))
        Write-Host "`nThe household's holdings are loaded into tenant $TenantId." -ForegroundColor Green
    }
} finally {
    Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
}
