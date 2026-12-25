param([string]$Protocol, [string]$Recovery, [string[]]$NetworkUnits, [switch]$HeadProducer, [switch]$Model)

$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$shotInputs = @{}
foreach ($file in Get-EtgmSourceFile (Join-Path $root 'src')) {
    $shotInputs[$file.Name] = $file.FullName
}
function Read([string]$name) {
    if ([IO.Path]::GetDirectoryName($name)) {
        $path = (Get-TestInputPlainItem (Join-Path $root $name)).FullName
    } else {
        $path = $shotInputs[$name]
    }
    [IO.File]::ReadAllText($path).Replace("`r", '')
}
function Slice($source, $start, $stop) {
    $first = $source.IndexOf($start, [StringComparison]::Ordinal)
    if ($first -lt 0) { throw "Missing $start" }
    $last = $source.IndexOf($stop, $first + $start.Length, [StringComparison]::Ordinal)
    if ($last -lt 0) { throw "Missing $stop" }
    $source.Substring($first, $last - $first)
}
function Member($source, $start) {
    (Slice $source $start "`n        }") + "`n        }`n"
}

$shots = Read 'EtgMultiplayerPlayerShots.cs'
$lease = Read 'EtgMultiplayerBigShotgun.cs'
$weapons = Read 'EtgMultiplayerWeapons.cs'
$net = Read 'EtgMultiplayerProjectiles.cs'
$wire = Read $Protocol
$stub = Read 'etg-test-lab/offline/Gameplay/PlayerShotProductionTests.cs'
$production = Read 'EtgMultiplayerPlayerShotProduction.cs'
if ($HeadProducer) {
    $relative = [IO.Path]::GetRelativePath($root, $shotInputs['EtgMultiplayerPlayerShotProduction.cs']).Replace('\','/')
    $lines = git --no-optional-locks --no-lazy-fetch -C $root show --no-textconv --no-ext-diff "HEAD:$relative"
    if ($LASTEXITCODE) { throw 'No HEAD producer' }
    $production = $lines -join "`n"
}
if (!$shots.Contains('shot.frame.AdvanceSilence(BraveTime.DeltaTime, Time.frameCount) > 0.75f')) { throw 'Review receiver deadline' }
$production = $production.Replace('private readonly List<Entry.EntryTicket> playerShotWindowScratch', 'internal readonly List<Entry.EntryTicket> playerShotWindowScratch').
    Replace('private Entry playerShotProductionTail, playerShotProductionCursor', 'internal Entry playerShotProductionTail, playerShotProductionCursor').
    Replace('private bool PreparePlayerShotProduction(', 'internal bool PreparePlayerShotProduction(')
$units = foreach ($name in $NetworkUnits + @('EtgMultiplayerProjectileMotion.cs','EtgMultiplayerPlayerShotLease.cs',
    'EtgMultiplayerPlayerShotLifecycleCountersCore.cs','EtgMultiplayerAllocA1Pilot.cs')) {
    if (!$shotInputs[$name]) { throw "Missing $name under src" }
    $shotInputs[$name]
}
$cs = "using System.Text;`n" + (Slice $stub 'using System;' 'private SendResult TrySendTo(')
$cs = $cs.Replace('ClientRecoveryBlocked, clientTransportReady', 'clientTransportReady').
    Replace('private sealed partial class Peer','internal sealed partial class Peer').
    Replace('private sealed class NetworkProjectile','internal sealed class NetworkProjectile').
    Replace('float unscaledTime =', 'float timeScale = 1f, unscaledTime =').
    Replace("public class Projectile : Component`n{", 'public class Projectile : Component { public void GetComponents<T>(List<T> result) { result.Clear(); }').
    Replace('public CoreDamageTypes damageTypes;', 'public CoreDamageTypes damageTypes;' + (Slice $net 'public int clockCalibration;' 'public bool relocateFrame;')).
    Replace('private const float ProjectileSnapshotInterval = 0.05f;', (Slice $net 'private const float ProjectileSnapshotInterval =' ';') + ';')
$cs += Slice $stub 'private static Peer Member(' 'private static Projectile Shot('
$cs += Member (Read $Recovery) 'private bool ClientRecoveryBlocked'
$cs += Slice $shots 'private const byte MsgPlayerShots' 'private void MarkTeammateShotEnded('
$cs += Slice $shots 'private const float PlayerShotReplayWindow' 'private float playerShotModelDiagAt'
$cs += Slice $shots 'private const float PlayerShotModelKeepaliveSeconds' 'private static class PlayerShotModel'
$cs += Slice $shots 'private enum PlayerShotSendDecision' 'private static readonly Dictionary<Type, System.Reflection.FieldInfo> playerShotOverrideMotionFields'
if ($Model) {
    $cs += Slice $shots 'private static readonly Dictionary<Type, System.Reflection.FieldInfo> playerShotOverrideMotionFields' 'private bool PlayerShotModelModuleCharged('
} else {
    $cs += Member $shots 'private static float PlayerShotNonModelInterval('
}
$cs += Slice $shots 'private static ulong PlayerShotKey(' 'private NetworkProjectile DescribeGunShot('
$cs += Slice $shots 'private static void ReadLocalPlayerShot(' 'private byte[] BuildPlayerShotPacket('
foreach ($prefix in "private sealed class PlayerShot`n",'private static void ResetTeammateShot(', 'private byte[] BuildPlayerShotPacket(',
    'private void ForgetLocalPlayerShot(') {
    $cs += Member $shots $prefix
}
$cs += Member $lease 'internal struct PlayerShotLeasePort'
$cs += (Slice $lease 'private PlayerShotLeasePort ShotLeasePort' "`n") + "`n"
$cs += Slice $lease 'private const int PlayerShotHeaderSize' 'private bool PlayerShotPeerOnFloor('
$cs += Member $lease 'private bool PlayerShotOwnerContextCurrent('
$cs += Member $lease 'private bool PlayerShotOwnerCurrent('
$cs += Slice $lease 'private bool PrepareLocalPlayerShotOwner(' 'private const int SourceClockTraceCapacity'
$cs += Slice $weapons 'private const int PlayerShotProductionCapacity =' "`n    }"
$cs += (Slice $weapons 'internal const ushort NoRemoteGun =' ';') + ';'
$cs += @'
        sealed class ReplaySpriteMesh { public void Reset() {} }
        readonly PlayerShotLifecycleCountersCore playerShotLifecycleCounters = new PlayerShotLifecycleCountersCore();
        readonly Dictionary<PeerHandle, Peer> pendingTransportRecovery = new Dictionary<PeerHandle, Peer>();
        EtgMultiplayerPlugin projectilesState { get { return this; } }
        void RetirePlayerShotOwner(int slot, PlayerShotOwnerLease owner) { throw new Exception("unexpected owner change"); }
'@
$wireSource = "`n" + (Slice $wire 'namespace EtgMultiplayer' 'public struct WireSessionKey') +
    (Slice $wire 'public struct WireEnvelope' 'public sealed class RemotePoseGate') + "}`n"

function Invoke-ShotFixture([string]$label) {
    $code = $cs + $wireSource + $production.Substring($production.IndexOf('namespace EtgMultiplayer'))
    $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $dir = Join-Path ([IO.Path]::GetTempPath()) ('.shot-' + [guid]::NewGuid().ToString('N'))
    $source = Join-Path $dir 'Fixture.cs'
    $dll = Join-Path $dir 'Fixture.dll'
    $oldTemp, $oldTmp = $env:TEMP, $env:TMP
    New-Item -ItemType Directory -Path $dir -ErrorAction Stop | Out-Null
    try {
        $env:TEMP = $env:TMP = $dir
        [IO.File]::WriteAllText($source, $code, [Text.UTF8Encoding]::new($true))
        & $csc /nologo /langversion:5 /utf8output /target:library /optimize+ '/nowarn:0649,0414,0169' "/out:$dll" $source @units
        if ($LASTEXITCODE) { throw "csc exit $LASTEXITCODE" }
        $assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll))
        $type = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin', $true)
        $failures = $type::Run()
        if ($failures) { throw "$label failures=$failures" }
    } finally {
        $env:TEMP, $env:TMP = $oldTemp, $oldTmp
        $null = Get-TestInputPlainItem $dir
        foreach ($item in @($source, $dll)) {
            if ([IO.File]::Exists($item)) { [IO.File]::Delete($item) }
        }
        [IO.Directory]::Delete($dir)
    }
}
