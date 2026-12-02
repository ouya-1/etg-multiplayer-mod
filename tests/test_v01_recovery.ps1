param([string]$OutputDirectory = '', [switch]$Smoke)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required.' }
$root = Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $root ('build/next-round/v01-recovery-' +
        (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
}
$out = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath((Join-Path $root 'build/next-round')) + [IO.Path]::DirectorySeparatorChar
if (-not $out.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output outside build/next-round' }
if (Test-Path -LiteralPath $out) { throw 'Existing evidence is preserved' }
$null = New-Item -ItemType Directory -Path $out

# 线格式/预算常量一律**从产品抽取**（含 `public const` 的跨类声明），夹具不留复制件：
# 复制件会随时间漂移，抽取件不会。

$pieces = New-Object System.Collections.Generic.List[string]
$pieces.Add('using System; using System.Collections.Generic; using System.Net.Sockets; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
$specs = @(
    @{Path='src/EtgMultiplayerMod.cs'; Methods=@(
        'PumpReceive','CountReceiveHardStop','InnerTypeOf','IsBudgetExemptDatagram','SteamInboundStillAuthorized',
        'PacketReceivedTicks','DropDeferredPacketsFrom','NoteUntoleratedDrop',
        'ProcessTransportRecovery','SetManualPeer','BroadcastPacket','SendTo','TrySendTo','ChannelIdOf','PeerSendable')},
    @{Path='src/EtgMultiplayerProfiler.cs'; Methods=@('InnerMessageType')}
)
foreach ($spec in $specs) {
    $body = [IO.File]::ReadAllText((Join-Path $root $spec.Path))
    if ($spec.Path -eq 'src/EtgMultiplayerMod.cs') {
        $deferred = [regex]::Match($body, '(?ms)^        private struct DeferredDatagram.*?(?=^        // R05)')
        if (-not $deferred.Success) { throw 'Deferred receive ownership members not found' }
        $pieces.Add($deferred.Value)
    }
    foreach ($name in $spec.Methods) {
        $pattern = '(?ms)^        private [^\r\n]*\b' + [regex]::Escape($name) + '\b.*?^        \{.*?^        \}'
        $found = [regex]::Matches($body, $pattern)
        $expected = if ($name -in 'InnerTypeOf','InnerMessageType') { 2 } else { 1 }
        if ($found.Count -ne $expected) { throw "Extraction mismatch: $($spec.Path) $name ($($found.Count))" }
        foreach ($method in $found) { $pieces.Add($method.Value) }
    }
}
$constants = @(
    @{Path='src/EtgMultiplayerMod.cs'; Names=@(
        'MaxDatagramsPerFrame','ReceiveSoftSeconds','ReceiveHardSeconds','DeferredQueueCapacity',
        'DeferredQueueByteCapacity','UntoleratedDropLimit',
        'MsgPlayerState','MsgEnemySnap','MsgEnemyRemove','MsgEnemySpawn')},
    @{Path='src/EtgMultiplayerSession.cs'; Names=@('PeerTimeout')},
    @{Path='src/EtgMultiplayerWorld.cs'; Names=@('MsgWorldEnvelope','WorldEnvelopeSize')},
    @{Path='src/EtgMultiplayerGoopWire.cs'; Names=@(
        'MsgGoopOps','MsgGoopRequest','MsgGoopBaselineBegin','MsgGoopChunk',
        'MsgGoopBaselineEnd','MsgGoopBaselineApplied')},
    @{Path='src/EtgMultiplayerProjectiles.cs'; Names=@('MsgProjectileSnapshot','MsgProjectileRemove')},
    @{Path='src/EtgMultiplayerDeathStreamWire.cs'; Names=@('MsgEnemyDeath')},
    @{Path='src/EtgMultiplayerRocketSync.cs'; Names=@('MsgRocketEnd')},
    @{Path='src/EtgMultiplayerPlayerShots.cs'; Names=@('MsgPlayerShotEnds')},
    @{Path='src/EtgMultiplayerPlayerMeshes.cs'; Names=@('MsgPlayerMeshEnds')}
)
foreach ($spec in $constants) {
    $body = [IO.File]::ReadAllText((Join-Path $root $spec.Path))
    foreach ($name in $spec.Names) {
        $found = [regex]::Matches($body, '(?m)^        (private|public) const \w+ ' + $name + ' = [^\r\n]*;')
        if ($found.Count -ne 1) { throw "Constant mismatch: $($spec.Path) $name ($($found.Count))" }
        $pieces.Add($found[0].Value)
    }
}
$pieces.Add('} }')
$extracted = Join-Path $out 'ProductMethods.cs'
[IO.File]::WriteAllText($extracted, ($pieces -join "`r`n"))

# 场景骨架与 `test_s2_integration.ps1` 同一手法：复用 `SendBoundaryTests.cs` 的场景工厂，
# 只把它的 `Time`/`Peer` 改成 partial（本套件补 `realtimeSinceStartup` 与恢复相关字段）。
$fixture = [IO.File]::ReadAllText((Join-Path $root 'tests/SendBoundaryTests.cs'))
$fixture = $fixture.Replace('internal static class Time', 'internal static partial class Time')
$fixture = $fixture.Replace('internal sealed class Peer', 'internal sealed partial class Peer')
if (-not $fixture.Contains('internal static partial class Time') -or
    -not $fixture.Contains('internal sealed partial class Peer')) {
    throw 'Fixture patch did not apply (SendBoundaryTests.cs changed shape)'
}
$fixturePath = Join-Path $out 'SendBoundaryFixture.cs'
[IO.File]::WriteAllText($fixturePath, $fixture)

$sources = @(
    'src/EtgMultiplayerTransport.cs','src/EtgMultiplayerSteamSocketsTransport.cs',
    'src/EtgMultiplayerTransportPolicy.cs','src/EtgMultiplayerSteamSocketsNative.cs',
    'src/EtgMultiplayerProtocol.cs','src/EtgMultiplayerReliableStream.cs',
    'src/EtgMultiplayerWorkScheduler.cs','src/EtgMultiplayerBaselineTransfer.cs',
    'src/EtgMultiplayerEnemyLaserWire.cs','src/EtgMultiplayerProjectileWire.cs','src/EtgMultiplayerDaggerReticleWire.cs',
    'src/EtgMultiplayerBeholsterChargeWire.cs','src/EtgMultiplayerEnemyExplosionWire.cs',
    'src/EtgMultiplayerStatueEyeWire.cs','src/EtgMultiplayerStatueTrailWire.cs',
    'src/EtgMultiplayerGullOutroWire.cs','src/EtgMultiplayerRoomLightingWire.cs',
    'src/EtgMultiplayerBashelliskDeathWire.cs','src/EtgMultiplayerMimicBeamWire.cs',
    'src/EtgMultiplayerDragunIntroWire.cs','src/EtgMultiplayerBossChildrenWire.cs'
) | ForEach-Object { Join-Path $root $_ }
$sources += @('tests/steam-sockets/FakeBridgeExports.cs','tests/V01RecoveryTests.cs') |
    ForEach-Object { Join-Path $root $_ }
$sources += @($fixturePath, $extracted)
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $out 'V01RecoveryTests.exe'
$compile = @(& $compiler -nologo -utf8output -codepage:65001 -langversion:5 -target:exe '-define:FULL_SUITE' '-main:EtgMultiplayer.V01RecoveryEntry' "-out:$exe" @sources 2>&1)
$compile | Out-File -LiteralPath (Join-Path $out 'compile.log') -Encoding utf8
if ($LASTEXITCODE -ne 0) { $compile; throw 'Compile failed' }

$exeArgs = @()
if ($Smoke) { $exeArgs += '--smoke' }
$log = @("PRODUCT_SOURCE_ROOT $root"; & $exe @exeArgs)
$code = $LASTEXITCODE
$log | Out-File -LiteralPath (Join-Path $out 'run.log') -Encoding utf8
$log | ForEach-Object { Write-Output $_ }
$summary = $log | Select-String -Pattern '^V01 checks=(\d+) failures=(\d+)$'
if (-not $summary) { throw 'V01 suite did not print a summary line' }
$failed = [int]$summary.Matches[0].Groups[2].Value
if ($failed -ne 0 -or $code -ne 0) { throw "V01 recovery tests failed (failures=$failed exit=$code)" }

$inputs = @($sources + @($PSCommandPath, (Join-Path $root 'tests/SendBoundaryTests.cs')))
$inputs += @($specs | ForEach-Object { Join-Path $root $_.Path })
$inputs += @($constants | ForEach-Object { Join-Path $root $_.Path })
$inputs | Sort-Object -Unique | ForEach-Object { Get-FileHash -LiteralPath $_ -Algorithm SHA256 } |
    Export-Csv -LiteralPath (Join-Path $out 'inputs.csv') -NoTypeInformation -Encoding UTF8
Write-Output "V01_OUTPUT $out"
