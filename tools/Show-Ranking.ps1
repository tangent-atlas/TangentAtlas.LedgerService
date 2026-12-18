<#
.SYNOPSIS
    Prints rankings the ledger builds from EODHD (TA500 rules), to check them against what is known, and with -Store keeps
    them in the ledger's database for the portfolio page.

.DESCRIPTION
    Runs the server's rank command (src\AtlasLedger.Server\Ranking\RankingCommand.cs) with the EODHD token: from the
    EODHD_API_TOKEN environment variable if it is set, otherwise the one Start-LocalLedger.ps1 keeps encrypted for you in
    %APPDATA%\TangentAtlas\eodhd-token.xml.  The token is given to that process only.

    Every input is read from the market archive (the eodhd schema in the ledger's database), never from EODHD directly:
    the whole market's closes on the ranking day (its bulk file, 100 calls, kept once), the symbol lists, and each company's
    whole fundamentals answer, daily bars from 2019 and splits (12 calls, kept once).  What the archive lacks is fetched
    into it first, within -Budget, so a ranking run again reads exactly what it read the first time, and -Offline reads the
    archive alone.  -Source Vendor asks EODHD directly as before (market.VendorAnswer), for the forward test's parity check.

    A ranking examines the 1,000 listings most traded by value that day, plus every company in the previous ranking of the
    run, and asks for each one's company data once (about 15 requests' worth of credits each: the fundamentals, the
    first close, the splits and the closes around each split; kept in memory for the run): the first day takes a few
    minutes, later days in the same run reuse most of it.

.PARAMETER Date
    The day to rank (default: the latest ranking day, the second Friday of March, June, September or December).

.PARAMETER Since
    Rank every ranking day from this year (or date) on, and print each one's largest companies on one line.

.PARAMETER Audit
    With -Since: after the rankings, check the corporate actions of every company that reached the top 150 in any of them:
    each split against the closes around it, each jump in the share count with no split behind it, and the company's
    value (shares × close) every day for an overnight move of more than half.  Findings are marked "!".

.PARAMETER Edgar
    With -Since: after the rankings, compare the shares each ranking used for the companies in its top 150 with what
    each company told the SEC on the cover of its 10-Q or 10-K (SEC EDGAR; free, no key, about a minute).  A company
    that differs by more than 5% on any ranking day is marked "≠".  A cross-check only: no ranking uses it.

.PARAMETER Source
    Archive (the default): read the market archive, fetching what it lacks into it.  Vendor: ask EODHD directly, its
    answers kept in market.VendorAnswer (the way rankings were built before the archive).

.PARAMETER Budget
    The EODHD calls this run may spend fetching what the archive lacks (default 60,000).  A run that reaches it stops, and
    the next run goes on from what was kept.

.PARAMETER Fresh
    With -Source Vendor: ask EODHD again even for answers kept in the database and still current (what comes is kept too).  Without it, every
    answer EODHD gave before is read from market.VendorAnswer: a past day's bulk file and closes for good, fundamentals,
    splits and the symbol lists for a week.  A rerun then costs only what is new.

.PARAMETER Quality
    Also rank each day's 200 largest by profitability (TA500Q, the Joe 100 by Quality's rule: gross profit to assets, or
    return on assets for banks and insurers, from the SEC filings made by the ranking day) and print it.  The SEC's company
    facts (data.sec.gov, free, no key, about 30 seconds the first time) are kept with EODHD's answers and read from there
    afterwards.  With -Store its top 150 are kept too, under TA500Q: the portfolio page's "Ranked by" offers Quality once
    they are.

.PARAMETER Offline
    Read only what the archive keeps (with -Source Vendor: only EODHD's answers kept), and never ask EODHD: a day already
    ranked, ranked again at no cost in API calls.  An input not kept stops the run and names it.  No EODHD token is needed.  With -Quality the
    SEC (free) is still asked for the company facts not kept yet.

.PARAMETER Store
    Keep each ranking's top 150 in the ledger's database (market.Ranking), replacing what was kept for the same day: the
    portfolio page's tiles and Five Year History read them.  Start-LocalLedger.ps1 applies the table's migration.

.PARAMETER Connection
    The ledger's database (the same default as Start-LocalLedger.ps1): where EODHD's answers are kept and read first,
    and where -Store keeps the rankings.

.PARAMETER Top
    How many companies to print (default 25; 10 with -Since).

.EXAMPLE
    .\tools\Show-Ranking.ps1 -Date 2026-09-11
    The September ranking: compare with the Joe 10's holdings.

.EXAMPLE
    .\tools\Show-Ranking.ps1 -Since 2021 -Store
    Every ranking since 2021, kept for the portfolio page's dial and Five Year History.

.EXAMPLE
    .\tools\Show-Ranking.ps1 -Since 2021 -Store -Audit -Edgar
    Every ranking since 2021, kept, then the corporate-action audit and the cross-check against the SEC's counts.

.EXAMPLE
    .\tools\Show-Ranking.ps1 -Date 2026-12-11 -Quality -Offline -Top 100
    The quality ranking of December 11 from what the archive keeps: no EODHD calls.

.EXAMPLE
    .\tools\Show-Ranking.ps1 -Since 2021 -Quality -Store
    Every Size and Quality ranking since 2021, kept for the portfolio page, the archive filled first with what it lacks
    (the first time about 45,000 calls; afterwards none).

.EXAMPLE
    .\tools\Show-Ranking.ps1 -Since 2021 -Quality -Offline -Store
    The same from the archive alone: no EODHD calls.

.EXAMPLE
    .\tools\Show-Ranking.ps1 -Since 2021 -Audit
    Every ranking since 2021, then the corporate-action audit (read from the archive: no calls once it is filled).
#>
[CmdletBinding()]
param(
    [string]$Date,
    [string]$Since,
    [switch]$Audit,
    [switch]$Store,
    [switch]$Edgar,
    [switch]$Fresh,
    [switch]$Quality,
    [switch]$Offline,
    [ValidateSet('Archive', 'Vendor')][string]$Source = 'Archive',
    [ValidateRange(0, 1000000)][int]$Budget = 60000,
    [string]$Connection = 'Server=localhost;Database=AtlasLedger;Trusted_Connection=True;TrustServerCertificate=True',
    [ValidateRange(1, 300)][int]$Top = 0
)
$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
$tokenPath = Join-Path ([Environment]::GetFolderPath('ApplicationData')) 'TangentAtlas\eodhd-token.xml'
if ($Offline) {
    $plain = ''
} elseif ($env:EODHD_API_TOKEN) {
    $plain = $env:EODHD_API_TOKEN
} elseif (Test-Path $tokenPath) {
    $plain = [Net.NetworkCredential]::new('', (Import-Clixml -Path $tokenPath)).Password
} else {
    throw "No EODHD token: set EODHD_API_TOKEN, or run .\tools\Start-LocalLedger.ps1 -MarketHistory once to keep it."
}

$arguments = @('rank')
if ($Date) { $arguments += '--date', $Date }
if ($Since) { $arguments += '--since', $Since }
# The database always: EODHD's answers are kept there and read first, so a rerun costs almost nothing (-Fresh asks again).
$arguments += "--ConnectionStrings:Ledger=$Connection"
if ($Store) { $arguments += '--store', 'true' }
$arguments += '--source', $Source.ToLowerInvariant()
if ($Source -eq 'Archive') { $arguments += '--budget', $Budget }
if ($Fresh -and $Source -eq 'Archive') { throw '-Fresh asks EODHD again for answers kept in market.VendorAnswer: it goes with -Source Vendor.  The archive is append-only: what EODHD restates is added when it is fetched again.' }
if ($Fresh) { $arguments += '--fresh', 'true' }
if ($Quality) { $arguments += '--quality', 'true' }
if ($Offline) {
    if ($Fresh) { throw '-Offline reads only kept answers; -Fresh asks again.  Choose one.' }
    $arguments += '--offline', 'true'
}
if ($Audit) {
    if (-not $Since) { throw '-Audit goes with -Since (the audit covers the companies of every ranking printed).' }
    $arguments += '--audit', 'true'
}
if ($Edgar) {
    if (-not $Since) { throw '-Edgar goes with -Since (it checks the companies of every ranking printed).' }
    $arguments += '--edgar', 'true'
}
if ($Top -gt 0) { $arguments += '--top', $Top } elseif ($Since) { $arguments += '--top', 10 }

$saved = $env:MarketHistory__EodhdApiToken
$env:MarketHistory__EodhdApiToken = $plain
try {
    dotnet run --project (Join-Path $repository 'src/AtlasLedger.Server') --no-launch-profile -- @arguments
} finally {
    if ($null -eq $saved) { Remove-Item Env:\MarketHistory__EodhdApiToken -ErrorAction SilentlyContinue } else { $env:MarketHistory__EodhdApiToken = $saved }
}
