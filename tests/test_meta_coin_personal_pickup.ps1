param([string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$run = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else {
    Join-Path $env:TEMP ('etgm-meta-coin-' + [guid]::NewGuid().ToString('N'))
}
if (-not (Test-Path -LiteralPath $run)) { $null = New-Item -ItemType Directory -Path $run }

$currency = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerCurrency.cs'))
$income = Join-Path $project 'src/EtgMultiplayerIncome.cs'
$metaRules = Join-Path $project 'src/EtgMultiplayerMetaCoinRules.cs'
$fixture = Join-Path $PSScriptRoot 'MetaCoinPersonalPickupTests.cs'

function Get-Block([string]$Text, [string]$Header) {
    $at = $Text.IndexOf($Header, [StringComparison]::Ordinal)
    if ($at -lt 0) { throw ('Missing block header: ' + $Header) }
    if ($Text.IndexOf($Header, $at + 1, [StringComparison]::Ordinal) -ge 0) {
        throw ('Duplicate block header: ' + $Header)
    }
    $open = $Text.IndexOf([char]123, $at)
    $depth = 0
    for ($i = $open; $i -lt $Text.Length; $i++) {
        if ($Text[$i] -eq [char]123) { $depth++ }
        elseif ($Text[$i] -eq [char]125) {
            $depth--
            if ($depth -eq 0) { return $Text.Substring($at, $i - $at + 1) }
        }
    }
    throw ('Unbalanced block: ' + $Header)
}

function Get-Const([string]$Text, [string]$Name) {
    $m = [regex]::Match($Text, '(?m)^        private const [^\r\n]*\b' + [regex]::Escape($Name) + ' = [^\r\n]*;')
    if (-not $m.Success) { throw ('Missing constant: ' + $Name) }
    return $m.Value
}

$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
$pieces.Add([regex]::Match($currency, '(?m)^        private readonly HashSet<int> rejectedCoinObjects = [^\r\n]*;').Value)
$pieces.Add([regex]::Match($currency, '(?m)^        private uint coinSpawnResendAfter;').Value)
foreach ($header in @(
    'private sealed class WorldCoin',
    'private sealed class CoinFlight',
    'private sealed class AnnouncedCoin',
    'private void OnNativeMetaPickup(CurrencyPickup coin, PlayerController player)',
    'private void HandleCoinSpawn(byte[] packet)',
    'private bool ApplyLiveCoinBaseline(',
    'private void WorldCoinReset()',
    'private void ClearWorldCoins()'
)) {
    $pieces.Add((Get-Block $currency $header))
}
foreach ($name in @(
    'CoinSpawnPacketSize', 'MsgCoinSpawn', 'CoinPhaseGrounded',
    'CoinBaselineCoinSize', 'CoinBaselineTerminalSize', 'CoinPhaseCollected'
)) {
    $pieces.Add((Get-Const $currency $name))
}
$pieces.Add('} }')

$extracted = Join-Path $run 'MetaCoinProduct.cs'
[IO.File]::WriteAllText($extracted, ($pieces -join "`r`n"))

$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $run 'MetaCoinPersonalPickupTests.exe'
& $compiler -nologo -codepage:65001 -langversion:5 "-out:$exe" $extracted $income $metaRules $fixture 2>&1 |
    Tee-Object -FilePath (Join-Path $run 'compile.log')
if ($LASTEXITCODE -ne 0) { throw "MetaCoinPersonalPickupTests compile failed: $run" }
& $exe 2>&1 | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($LASTEXITCODE -ne 0) { throw "MetaCoinPersonalPickupTests failed: $run" }
Remove-Item -LiteralPath $extracted, $exe -Force -ErrorAction SilentlyContinue
Write-Output "META_COIN_PERSONAL_EVIDENCE $run"
