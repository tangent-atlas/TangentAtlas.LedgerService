<#
.SYNOPSIS
    The Play Money Brokerage's operator key on this computer: the secret the ledger shows the Brokerage to open its
    households as customers there.

.DESCRIPTION
    Kept in %APPDATA%\TangentAtlas\playmoney-operator-key.xml, encrypted by Windows for this user on this computer (DPAPI:
    no other account or computer can read it), and made the first time it is asked for (32 random bytes).  Start-LocalPlayMoney.ps1
    gives it to the Brokerage (PlayMoney__OperatorKey) and Start-LocalLedger.ps1 to the ledger (Broker__PlayMoneyOperatorKey),
    each in its own process's environment only: never in a settings file or a repository.

.PARAMETER Replace
    Make a new key (the Brokerage and the ledger must both be restarted with it).

.OUTPUTS
    The key.
#>
[CmdletBinding()]
param([switch]$Replace)

$ErrorActionPreference = 'Stop'
$folder = Join-Path ([Environment]::GetFolderPath('ApplicationData')) 'TangentAtlas'
$path = Join-Path $folder 'playmoney-operator-key.xml'
if ($Replace -or -not (Test-Path $path)) {
    New-Item -ItemType Directory -Force $folder | Out-Null
    $key = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
    ConvertTo-SecureString $key -AsPlainText -Force | Export-Clixml -Path $path
    Write-Host "Made the Play Money operator key, kept encrypted for you in $path." -ForegroundColor Cyan
}

[Net.NetworkCredential]::new('', (Import-Clixml -Path $path)).Password
