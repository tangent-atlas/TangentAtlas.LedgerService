<#
.SYNOPSIS
    Runs the ledger server on this computer with real sign-in, so the website and the programs reach it as they reach
    the one in Azure.

.DESCRIPTION
    Reads the identifiers TangentAtlas.Platform's Deploy-EntraApplications.ps1 wrote to
    %APPDATA%\TangentAtlas\ledger-client.json and runs the server (Development, at http://127.0.0.1:<Port>) trusting
    the external tenant's tokens for the Ledger API, with the operator and the script loader as its tools.  Writes
    %APPDATA%\TangentAtlas\ledger-client.local.json, the same settings pointed at this server: set
    ATLAS_LEDGER_CLIENT_SETTINGS to it and script-loader, ledger-operator and access-test sign in to this server for
    real (Set-Joe10.ps1 does).

    The services: rules, broker, trading and the market feed are on; with -MarketHistory, market-history too.  Play Money
    accounts trade, take their prices and get their records from the Play Money Brokerage, which runs beside it
    (Start-LocalPlayMoney.ps1, at http://127.0.0.1:5190); the two share the operator key (Get-PlayMoneyOperatorKey.ps1),
    given to each process only.  The EODHD token comes from the EODHD_API_TOKEN environment variable if it is set (as
    TangentAtlas.BackTest reads it); otherwise from %APPDATA%\TangentAtlas\eodhd-token.xml, where it is kept encrypted
    by Windows for this user on this computer (DPAPI: no other account or computer can read it); otherwise it is asked
    for once (typed hidden) and kept there.  It is given to the server's process only.

    The database is this computer's SQL Server (the Developer Edition's default instance, database AtlasLedger): the
    script applies the schema's migrations and prepares it first, so what is loaded survives a restart.  -InMemory keeps
    everything in memory instead, gone when the server stops.  Ctrl+C stops the server.

    -PrepareOnly does everything but run the server: it builds, brings the database up to the current schema, and keeps
    the server's settings (sign-in, tools, services, the database) in the server project's user secrets, which the
    Development environment reads.  Then run the server from Visual Studio (the AtlasLedger.Server launch profile, at
    http://127.0.0.1:5180) and it behaves as it does here.  Run it again after pulling a change to the schema.

.PARAMETER Port
    The port (default 5180, the server's launch profile).

.PARAMETER MarketHistory
    Load closes, dividends and splits from EODHD and the Treasury bill rate, for the accounts' history.

.PARAMETER NoBuild
    Run the server as last built.

.PARAMETER Connection
    The SQL Server database (default: the local default instance's AtlasLedger, signed in as you).

.PARAMETER InMemory
    Keep the ledger in memory: nothing survives the server stopping.

.PARAMETER PrepareOnly
    Build, update the database and keep the settings for Visual Studio; don't run the server.

.PARAMETER SampleLeaderboard
    Add puts ten made-up people on the leaderboard, so it can be seen full; Remove takes them off.  Only in the database
    named by -Connection, which must be on this computer.

.PARAMETER ReplaceToken
    Ask for the EODHD token again and keep the new one (after it changes at EODHD).

.EXAMPLE
    .\tools\Start-LocalLedger.ps1 -MarketHistory

.EXAMPLE
    .\tools\Start-LocalLedger.ps1 -PrepareOnly
    Then F5 on AtlasLedger.Server in Visual Studio.
#>
[CmdletBinding()]
param(
    [ValidateRange(1024, 65535)][int]$Port = 5180,
    [switch]$MarketHistory,
    [switch]$NoBuild,
    [string]$Connection = 'Server=localhost;Database=AtlasLedger;Trusted_Connection=True;TrustServerCertificate=True',
    [switch]$InMemory,
    [switch]$PrepareOnly,
    [ValidateSet('Add', 'Remove')][string]$SampleLeaderboard,
    [switch]$ReplaceToken
)
if ($PrepareOnly -and $InMemory) { throw '-PrepareOnly prepares the database: it can''t be used with -InMemory.' }
if ($SampleLeaderboard) {
    if ($InMemory) { throw '-SampleLeaderboard needs the database: it can''t be used with -InMemory.' }
    $source = [System.Data.SqlClient.SqlConnectionStringBuilder]::new($Connection).DataSource
    if (($source -replace '^tcp:', '' -split '[\\,]')[0] -notin 'localhost', '127.0.0.1', '.', '(local)', '(localdb)', $env:COMPUTERNAME) {
        throw "-SampleLeaderboard is only for a database on this computer, not $source."
    }
}

$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
$folder = Join-Path ([Environment]::GetFolderPath('ApplicationData')) 'TangentAtlas'
$settingsPath = Join-Path $folder 'ledger-client.json'
$localPath = Join-Path $folder 'ledger-client.local.json'
if (-not (Test-Path $settingsPath)) {
    throw "$settingsPath is missing: run TangentAtlas.Platform's Deploy-EntraApplications.ps1 first."
}

$settings = Get-Content $settingsPath -Raw | ConvertFrom-Json
foreach ($name in 'authority', 'apiUri', 'operatorClientId', 'scriptLoaderClientId') {
    if (-not $settings.$name) { throw "$settingsPath has no ${name}: run Deploy-EntraApplications.ps1 again." }
}
$server = "http://127.0.0.1:$Port"

# The programs' settings for this server: the same identifiers, another address.
$local = $settings | Select-Object *
$local.server = $server
$local | ConvertTo-Json | Set-Content -Path $localPath -Encoding utf8
Write-Host "Wrote $localPath (the programs reach $server with it: `$env:ATLAS_LEDGER_CLIENT_SETTINGS = '$localPath')." -ForegroundColor Cyan

$environment = [ordered]@{
    ASPNETCORE_ENVIRONMENT = 'Development'
    ASPNETCORE_URLS = $server
    IdentityProvider__Authority = "$($settings.authority)/v2.0"
    IdentityProvider__Audiences__0 = $settings.apiUri -replace '^api://', ''
    IdentityProvider__Audiences__1 = $settings.apiUri
    Tools__ClientIds__0 = $settings.operatorClientId
    Tools__ClientIds__1 = $settings.scriptLoaderClientId
    Services__StartOn = 'rules,broker,trading,market-feed'
    Leaderboard__Enabled = 'true'
    Households__Enabled = 'true'   # someone new who signs in gets a household
    PersonDetails__Enabled = 'true'   # encrypted with keys Windows keeps for you alone on this computer
    Broker__PlayMoneyOperatorKey = & (Join-Path $PSScriptRoot 'Get-PlayMoneyOperatorKey.ps1')
}
if ($MarketHistory) {
    $tokenPath = Join-Path $folder 'eodhd-token.xml'
    if ($env:EODHD_API_TOKEN -and -not $ReplaceToken) {
        $plain = $env:EODHD_API_TOKEN
        Write-Host 'The EODHD token: from the EODHD_API_TOKEN environment variable.' -ForegroundColor Cyan
    } else {
        if ($ReplaceToken -or -not (Test-Path $tokenPath)) {
            # Export-Clixml keeps a SecureString encrypted with Windows' data protection, for this user on this computer.
            Read-Host -AsSecureString 'EODHD API token (typed hidden; kept encrypted for you on this computer)' | Export-Clixml -Path $tokenPath
            Write-Host "Kept the EODHD token, encrypted, in $tokenPath (-ReplaceToken asks again)." -ForegroundColor Cyan
        }
        $plain = [Net.NetworkCredential]::new('', (Import-Clixml -Path $tokenPath)).Password
    }
    if (-not $plain) { throw 'The EODHD token is empty: run again with -ReplaceToken.' }
    $environment.MarketHistory__EodhdApiToken = $plain
    $environment.Services__StartOn = 'rules,broker,trading,market-feed,market-history'
}

if (-not $NoBuild) {
    dotnet build (Join-Path $repository 'src/AtlasLedger.Server') --nologo --verbosity quiet
    if ($LASTEXITCODE -ne 0) { throw 'Building the server failed.' }
}

if (-not $InMemory) {
    # The schema first (Entity Framework's migrations), then the writer's table types: what the release pipeline does in Azure.
    Write-Host 'Applying the schema to the database...' -ForegroundColor Cyan
    Push-Location $repository
    try {
        dotnet tool restore | Out-Null
        $env:LEDGER_SCHEMA_CONNECTION = $Connection
        # Five schemas: the ledger's tables; our market tables (the market schema, no TenantId); the market archive,
        # EODHD's data as it came (the eodhd schema, its own migrations; a fresh start leaves it); what people choose to
        # make public (the community schema: profiles and leaderboard entries); and their own details, encrypted (person).
        foreach ($context in 'LedgerDbContext', 'MarketDbContext', 'EodhdDbContext', 'CommunityDbContext', 'PersonDbContext') {
            dotnet ef database update --project (Join-Path $repository 'src/AtlasLedger.Schema') --context $context
            if ($LASTEXITCODE -ne 0) { throw "Applying the migrations ($context) failed: is SQL Server running, and can you sign in to it?  ($Connection)" }
        }
    } finally {
        Remove-Item Env:\LEDGER_SCHEMA_CONNECTION -ErrorAction SilentlyContinue
        Pop-Location
    }
    dotnet run --project (Join-Path $repository 'src/AtlasLedger.Server') --no-build --no-launch-profile -- prepare-database --ConnectionStrings:Ledger=$Connection
    if ($LASTEXITCODE -ne 0) { throw 'Preparing the database failed.' }
    $environment.ConnectionStrings__Ledger = $Connection

    if ($SampleLeaderboard) {
        $database = [System.Data.SqlClient.SqlConnection]::new($Connection)
        try {
            $database.Open()
            $command = $database.CreateCommand()
            $command.CommandText = Get-Content (Join-Path $PSScriptRoot 'Sample-Leaderboard.sql') -Raw
            [void]$command.Parameters.AddWithValue('@add', [int]($SampleLeaderboard -eq 'Add'))
            [void]$command.ExecuteNonQuery()
        } finally {
            $database.Dispose()
        }
        Write-Host "The leaderboard's sample people: $(if ($SampleLeaderboard -eq 'Add') { 'added' } else { 'removed' })." -ForegroundColor Cyan
    }
}

if ($PrepareOnly) {
    # Visual Studio runs the server with the launch profile's environment only: keep the rest in user secrets.  The EODHD
    # token and the operator key are not kept there (they stay encrypted for you alone): market history runs through this
    # script, and without the key in Visual Studio's environment the Play Money Brokerage opens no households.
    $project = Join-Path $repository 'src/AtlasLedger.Server'
    dotnet user-secrets clear --project $project | Out-Null
    foreach ($name in $environment.Keys) {
        if ($name -in 'ASPNETCORE_ENVIRONMENT', 'ASPNETCORE_URLS', 'MarketHistory__EodhdApiToken', 'Broker__PlayMoneyOperatorKey') { continue }
        $value = if ($name -eq 'Services__StartOn') { $environment[$name] -replace ',market-history', '' } else { $environment[$name] }
        dotnet user-secrets set ($name -replace '__', ':') $value --project $project | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "Keeping $name in the user secrets failed." }
    }
    Write-Host "Ready for Visual Studio: the database is current and the settings are in AtlasLedger.Server's user secrets.  Run the AtlasLedger.Server profile (http://127.0.0.1:5180)." -ForegroundColor Green
    return
}

$saved = @{}
foreach ($name in $environment.Keys) {
    $saved[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
    [Environment]::SetEnvironmentVariable($name, $environment[$name], 'Process')
}
try {
    $store = if ($InMemory) { 'in memory' } else { 'in SQL Server' }
    Write-Host "The ledger at $server ($store), trusting $($settings.authority) for $($settings.apiUri); services: $($environment.Services__StartOn).  Ctrl+C stops it." -ForegroundColor Green
    dotnet run --project (Join-Path $repository 'src/AtlasLedger.Server') --no-build --no-launch-profile
} finally {
    # Put each variable back as it was.  One that wasn't set is removed, not left empty: PowerShell hands $null to .NET as
    # '', which .NET keeps as an empty variable, and every program started from this window afterwards would read it (an
    # empty setting can stop every test server from starting).
    foreach ($name in $environment.Keys) {
        if ($null -eq $saved[$name]) { Remove-Item "Env:\$name" -ErrorAction SilentlyContinue }
        else { [Environment]::SetEnvironmentVariable($name, $saved[$name], 'Process') }
    }
}
