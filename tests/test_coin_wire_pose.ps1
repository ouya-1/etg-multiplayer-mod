param([switch]$Mutations,[switch]$InMemory)
function Resolve-EtgmSrc([string]$srcRoot, [string]$fileName) {
    $direct = Join-Path $srcRoot $fileName
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    $found = @(Get-ChildItem -LiteralPath $srcRoot -File -Recurse -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($found.Count -ne 1) { throw "Expected one $fileName under $srcRoot, found $($found.Count)" }
    return $found[0].FullName
}

$ErrorActionPreference = 'Stop'
# #355: coin wire-pose contract. Slices the product's pure computation by brace matching; no Unity start.
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build/coin-wire-pose-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
if (!$InMemory) { $null = New-Item -ItemType Directory -Path $run }
$body = & (Join-Path $PSScriptRoot 'test_coin_packet_alloc.ps1') -CurrencyDomain

function Get-Block([string]$Text, [string]$Header) {
    $at = $Text.IndexOf($Header)
    if ($at -lt 0) { throw ('Missing block header: ' + $Header) }
    if ($Text.IndexOf($Header, $at + 1) -ge 0) { throw ('Duplicate block header: ' + $Header) }
    $open = $Text.IndexOf([char]123, $at)
    $depth = 0
    for ($i = $open; $i -lt $Text.Length; $i++) {
        if ($Text[$i] -eq [char]123) { $depth++ }
        elseif ($Text[$i] -eq [char]125) { $depth--; if ($depth -eq 0) { return $Text.Substring($at, $i - $at + 1) } }
    }
    throw ('Unbalanced block: ' + $Header)
}
function Get-Line([string]$Text, [string]$Marker) {
    $at = $Text.IndexOf($Marker)
    if ($at -lt 0) { throw ('Missing declaration: ' + $Marker) }
    if ($Text.IndexOf($Marker, $at + 1) -ge 0) { throw ('Duplicate declaration: ' + $Marker) }
    $start = $Text.LastIndexOf([char]10, $at) + 1
    $end = $Text.IndexOf([char]10, $at)
    if ($end -lt 0) { $end = $Text.Length }
    return $Text.Substring($start, $end - $start).Trim()
}

$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
$pieces.Add('private readonly List<CoinFlight> coinFlights = new List<CoinFlight>();')
$pieces.Add('private sealed class CoinFlight { public WorldCoin coin; }')
$pieces.Add((Get-Block $body 'internal sealed class WorldCoin'))
$combat = Get-Content -Raw (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerCombat.cs')
$pieces.Add((Get-Block $combat '// Native byte order, like BitConverter'))
foreach ($header in @('private Vector2 CoinWirePose(WorldCoin coin)', 'private void FollowCoinWirePose(WorldCoin coin, Vector2 pose)', 'private byte[] BuildCoinSpawn(WorldCoin coin)')) {
    $pieces.Add((Get-Block $body $header))
}
foreach ($marker in @('CoinWirePoseDeadZone =', 'CoinWirePoseDeadZoneSq =', 'CoinSpawnPacketSize =', 'MsgCoinSpawn =', 'CoinPhaseGrounded =', 'CoinPhaseCollected =')) {
    $pieces.Add((Get-Line $body $marker))
}
$pieces.Add('private const int Magic = 123; private const byte ProtocolRevision = 91;')
$pieces.Add('private byte[] StampCoinPacket(byte[] payload) { return payload; }')
$pieces.Add('private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }')
$pieces.Add((& (Join-Path $PSScriptRoot 'test_coin_packet_alloc.ps1') -ProjectMethods @('SelectPose','Spawn')))
$pieces.Add('} }')
$text = $pieces -join ([string][char]13 + [string][char]10)
$text = $text.Replace('currencyState.coinFlights','coinFlights')
if ($InMemory) {
    if ($Mutations) {throw 'Use evidence mode for the mutation sweep'}
    $fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CoinWirePoseTests.cs'))
    $fixture = $fixture.Substring($fixture.IndexOf('namespace EtgMultiplayer'))
    Add-Type -TypeDefinition ($text + [Environment]::NewLine + $fixture) -CompilerOptions '/langversion:5','/nowarn:0649,0169,0414'
    exit [EtgMultiplayer.CoinWirePoseProgram]::Main()
}
$extracted = Join-Path $run 'CoinWirePoseProduct.cs'
[IO.File]::WriteAllText($extracted, $text)
Get-ChildItem -LiteralPath $run -Filter '*.cs' | Get-FileHash | ConvertTo-Json |
    Set-Content -LiteralPath (Join-Path $run 'inputs.json') -Encoding utf8
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$fixture = Join-Path $PSScriptRoot 'CoinWirePoseTests.cs'
$exe = Join-Path $run 'CoinWirePoseTests.exe'
& $compiler -nologo -codepage:65001 -langversion:5 "-out:$exe" $extracted $fixture 2>&1 |
    Tee-Object -FilePath (Join-Path $run 'compile.log')
if ($LASTEXITCODE -ne 0) { throw ('Coin wire pose test compilation failed: ' + $run) }
$log = @(& $exe 2>&1)
$exit = $LASTEXITCODE
$log | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($Mutations) {
    $mutants = @(
        @('entry-pose-only', 'Vector2 pose = CoinWirePose(coin);', 'Vector2 pose = coin.position;'),
        @('no-deadzone', 'if ((shown - coin.position).sqrMagnitude <= CoinWirePoseDeadZoneSq) return;', ''),
        @('no-reinit', 'if (coin.pickup.specRigidbody != null) coin.pickup.specRigidbody.Reinitialize();', ''),
        @('move-collected', 'if (coin == null || coin.phase != CoinPhaseGrounded) return;', 'if (coin == null) return;')
    )
    foreach ($m in $mutants) {
        if (-not $text.Contains($m[1])) { throw ('Missing mutation anchor ' + $m[0]) }
        $mutant = Join-Path $run ($m[0] + '.cs')
        [IO.File]::WriteAllText($mutant, $text.Replace($m[1], $m[2]))
        $mutantExe = Join-Path $run ($m[0] + '.exe')
        & $compiler -nologo -codepage:65001 -langversion:5 "-out:$mutantExe" $mutant $fixture 2>&1 | Out-Null
        if ($LASTEXITCODE -ne 0) { throw ('Mutation did not compile: ' + $m[0]) }
        & $mutantExe 2>&1 | Out-Null
        if ($LASTEXITCODE -eq 0) { throw ('Mutation survived: ' + $m[0]) }
        Write-Host ('MUTATION-REJECTED ' + $m[0])
    }
}
@{
    passed = ($exit -eq 0)
    checks = ($log | Where-Object { $_ -like 'COIN-WIRE-POSE*' })
    nativeUnityExecution = $false
    experience = 'Offline wire-pose contract only; native landing parity is verified separately.'
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding utf8
Write-Host ('COIN-WIRE-POSE-EVIDENCE ' + $run)
exit $exit
