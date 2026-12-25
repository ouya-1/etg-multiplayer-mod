#requires -Version 7.0
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$shotSources = @{}
foreach ($file in Get-EtgmSourceFile (Join-Path $root 'src')) {
    $shotSources.Add($file.Name, $file.FullName)
}
function Unit($name) {
    $leaf = "EtgMultiplayer$name.cs"
    if (!$shotSources.ContainsKey($leaf)) { throw "Missing $leaf" }
    (Get-TestInputPlainItem $shotSources[$leaf]).FullName
}
function Read($path) {
    [IO.File]::ReadAllText((Get-TestInputPlainItem $path).FullName).Replace([string][char]13,'')
}
function Candidate($name) {
    if (!$Baseline) { return Read (Unit $name) }
    $env:GIT_NO_LAZY_FETCH = '1'
    $leaf = "EtgMultiplayer$name.cs"
    $paths = git --no-pager --no-optional-locks -c core.fsmonitor=false -c core.quotePath=false -C $root ls-tree -r --name-only HEAD -- src/
    if ($LASTEXITCODE) { throw 'Cannot list HEAD:src' }
    $found = @($paths | Where-Object { [IO.Path]::GetFileName($_) -ceq $leaf })
    if ($found.Count -ne 1) { throw "Expected one $leaf under HEAD:src, found $($found.Count)" }
    $lines = git --no-pager --no-optional-locks -c core.fsmonitor=false -C $root show --no-ext-diff --no-textconv "HEAD:$($found[0])"
    if ($LASTEXITCODE) { throw "Cannot read HEAD: $name" }
    Write-Host "HEAD input: $leaf"
    $lines -join [char]10
}
function Slice($text,$start,$end) {
    $first = $text.IndexOf($start,[StringComparison]::Ordinal)
    if ($first -lt 0) { throw "Missing $start" }
    $last = $text.IndexOf($end,$first+$start.Length,[StringComparison]::Ordinal)
    if ($last -lt 0) { throw "Missing $end" }
    $text.Substring($first,$last-$first)
}
function ShotMembers($unitName, [string[]]$names) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read (Unit $unitName)))
    $plugin = $tree.GetRoot().Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
    foreach ($member in $plugin.Members) {
        if ($member.Identifier.ValueText -cin $names -or $member.Declaration.Variables.Identifier.ValueText -cin $names) {
            $member.ToString()
        }
    }
}
$pluginVersion = [regex]::Match((Read (Unit Mod)), 'public const string PluginVersion = "0\.(\d+)\.\d+";')
if (!$pluginVersion.Success) { throw 'Missing PluginVersion' }
$shotCompatibility = "const int ShotCompatibility = $($pluginVersion.Groups[1].Value);"
function New-ShotModelFixture($shots, $producer, [switch]$FriendlyFire, [switch]$DelayedArrival) {
    $stub = Read (Join-Path $PSScriptRoot 'PlayerShotModelTests.cs')
    $render = Read (Join-Path $PSScriptRoot 'PlayerShotProductionTests.cs')
    $wire = Read (Unit Protocol)
    $weapons = Read (Unit Weapons)
    $head = (Slice $stub 'using System;' 'internal static class CompatShotShell') +
        (Slice $stub 'public enum ChannelId' 'private static bool ProjectileMatches(')
    $head = $head.Replace('private sealed class Peer','internal sealed class Peer').Replace('private sealed class NetworkProjectile','internal sealed class NetworkProjectile')
    $head = $head.Replace('public PeerHandle handle;', 'public PeerHandle handle, marker77Handle; public Guid marker77Wire; public uint marker77Generation, marker77Binding; public bool associatedMeshes;')
    $head = $head.Replace('public class Renderer { public bool enabled = true; }',
        (Slice $render 'public class Renderer : Component' '    public class Collection'))
    $head = $head.Replace('public T[] GetComponentsInChildren<T>(bool inactive)',
        'public void GetComponentsInChildren<T>(bool inactive,List<T> result) where T:class { result.Clear(); } public T[] GetComponentsInChildren<T>(bool inactive)')
    $head = $head.Replace('public class Collection {','public class Collection { public int GetInstanceID() { return GetHashCode(); }')
    $head = $head.Replace('public static float Abs(float x)', @'
        public static float InverseLerp(float start, float end, float value) {
            return start==end ? 0f : Math.Max(0f, Math.Min(1f, (value-start)/(end-start)));
        }
        public static float LerpAngle(float start, float end, float fraction) {
            float delta=(end-start)%360f;
            if(delta<0) delta+=360f;
            if(delta>180f) delta-=360f;
            return start+delta*Math.Max(0f, Math.Min(1f, fraction));
        }
        public static float Abs(float x)
'@)
    $head = $head.Replace('public class Projectile : Component',@'
public class RobotechProjectile : Projectile {}
public class ProjectileData {
    public float range,damping;
    public bool UsesCustomAccelerationCurve;
    public Curve AccelerationCurve;
    public class Curve { public float Evaluate(float time){throw new InvalidOperationException("Unexpected curve");} }
}
public class Projectile : Component
'@)
    $head = $head.Replace('public bool SkipDistanceElapsedCheck,',@'
    public ProjectileData baseData;
    public bool ManualControl,IsBulletScript,shouldRotate;
    public object PreMoveModifiers,ModifyVelocity;
    public enum ProjectileDestroyMode { Destroy }
    public ProjectileDestroyMode DestroyMode;
    public bool ImmuneToBlanks,ForcePlayerBlankable,SkipDistanceElapsedCheck,
'@)
    if ($FriendlyFire) {
        $head = $head -replace '(?m)^ +private void (ChallengeFriendlyFireVisualEnded|TickChallengeFriendlyFire)\(.*$',''
        $head = $head.Replace('public static Vector2 zero', 'public static Vector2 operator +(Vector2 a,Vector2 b) { return new Vector2(a.x+b.x,a.y+b.y); } public Vector2 normalized { get { return this / magnitude; } } public static Vector2 zero')
        $head = $head.Replace('public static int Clamp(', 'public static float Clamp(float x,float lo,float hi) { return Math.Min(hi,Math.Max(lo,x)); } public static int Clamp(')
        $head = $head.Replace('public uint id, sequence;','public uint id, sequence; public ClientReflectionPredictionState reflectionPrediction;')
    }
    if ($DelayedArrival) {
        $head = $head.Replace('FromWireGunId(ushort id) { return id; }','FromWireGunId(ushort id) { return id == 65000 ? NoRemoteGun : id; }')
        $head = $head.Replace('SampleArrivalTime() { return Time.unscaledTime; }','SampleArrivalTime() { return Time.unscaledTime - delay; }')
    }
    @(
        'using System.Text; using System.Runtime.InteropServices;'
        $head
        $shotCompatibility
        ShotMembers ProjectileNativeCapture @('ProjectileMatches','RestoreProjectileRange')
        ShotMembers Projectiles 'ReplicaRangeOverride'
        ShotMembers World 'NegotiatedMarker77Source'
        ShotMembers PlayerMeshes @('RemoteTrailScope','remoteTrailScopes','TrailFallbackSuppressed')
        Slice (Read (Unit CompatBeamRelay)) 'internal sealed class RemoteTrailBindingBook' 'internal static class CompatBeamMeshCodec'
        ShotMembers CompatShadowGuns 'firedShotSources'
        'uint localOriginBinding { get { return LocalOriginBinding(); } }'
        'uint ProjectileAudioReservedWire(Projectile projectile) { return 0; }'
        'void ProjectileAudioBirth(Projectile projectile,uint shot) {}'
        'EtgMultiplayerPlugin projectilesState { get { return this; } }'
        'readonly Dictionary<Projectile,ReplicaRangeOverride> replicaRangeOverrides=new Dictionary<Projectile,ReplicaRangeOverride>();'
        if ($FriendlyFire) {
            Slice $stub 'private static tk2dSprite CreateRocketSprite(' 'private tk2dSprite AcquireTeammateShotVisual('
            Slice $stub 'private void ClearTeammateShotVisualPool(' 'private void LogBoth('
        } else {
            Slice $stub 'private static tk2dSprite CreateRocketSprite(' 'private SendResult TrySendTo('
        }
        Slice $stub 'private void LogBoth(' 'private void Step('
        (Slice (Read (Unit ModSendCoalesce)) 'internal readonly Dictionary<PeerHandle, Peer> pendingTransportRecovery' ';') + ';'
        ShotMembers BigShotgun @('PlayerShotLeasePort','ShotLeasePort','PlayerShotHeaderSize','PlayerShotSourceOffset',
            'PlayerShotOwnerLease','playerShotOwners','playerShotLifetime','playerShotSourceClock','localPlayerShotOwner','PlayerShotSourceClockCore',
            'IsCompletePlayerShotPacket','PlayerShotPeer','PlayerShotOwnerContextCurrent','PlayerShotOwnerCurrent','TryPlayerShotOwner',
            'RetirePlayerShotOwner','WritePlayerShotHeader','BuildPlayerShotEndsPacket','PlayerShotRenderCurrent',
            'PrepareLocalPlayerShotOwner','SourceMillisNow','BuildPlayerShotHeader','SourceClockTraceCapacity',
            'sourceClockDiagnostics','SourceClockTraceRecord','SourceClockCountMode','DestroyPlayerShotVisual')
        Slice $weapons 'private const int PlayerShotProductionCapacity' "`n    }`n}"
        Slice $shots 'private const byte MsgPlayerShots' 'private void InstallPlayerShotHooks('
        Slice $shots 'private static ulong PlayerShotKey(' 'private struct RemoteCasingTrigger'
        (Slice $shots 'private void RelayPlayerShotPacket(' 'public static IEnumerable<CodeInstruction> ObserveInitializedDerivedShot(') + '}}'
        Slice $wire 'namespace EtgMultiplayer' 'public struct WireSessionKey'
        (Slice $wire 'public struct WireEnvelope' 'public sealed class RemotePoseGate') + '}'
        $producer.Substring($producer.IndexOf('namespace EtgMultiplayer'))
    ) -join [char]10
}
$shotUnits = @(
    (Get-TestInputPlainItem (Join-Path $root 'src/Networking/PlayerShotShapeWire.cs')).FullName
    foreach ($name in 'PacketSlice','PlayerShotLease','ProjectileMotion','PlayerShotLifecycleCountersCore','SourceClockDiagnosticsCore','ProjectileWire','CompatShotShellWire','TeamEntryWire','AllocA1Pilot') { Unit $name }
)
function Invoke-ShotModelFixture([string]$code, $scopedOnly) {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $dir = Join-Path ([IO.Path]::GetTempPath()) ('.shot-model-' + [guid]::NewGuid().ToString('N'))
    $source = Join-Path $dir 'Fixture.cs'
    $dll = Join-Path $dir 'Fixture.dll'
    $oldTemp, $oldTmp = $env:TEMP, $env:TMP
    New-Item -ItemType Directory -Path $dir -ErrorAction Stop | Out-Null
    try {
        $env:TEMP = $env:TMP = (Get-TestInputPlainItem $dir).FullName
        [IO.File]::WriteAllText($source,$code,[Text.UTF8Encoding]::new($true))
        & $csc /nologo /langversion:5 /utf8output /target:library /optimize+ '/nowarn:0649,0414,0169' "/out:$dll" $source @shotUnits
        if ($LASTEXITCODE) { throw "csc exit $LASTEXITCODE" }
        $assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Get-TestInputPlainItem $dll).FullName))
        $plugin = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true)
        $failed = if ($null -eq $scopedOnly) { $plugin::Run() } else { $plugin::Run([bool]$scopedOnly) }
        if ($failed) { throw "Shot model failures: $failed" }
    } finally {
        $env:TEMP, $env:TMP = $oldTemp, $oldTmp
        foreach ($item in @($source,$dll)) {
            if ([IO.File]::Exists($item)) { [IO.File]::Delete((Get-TestInputPlainItem $item).FullName) }
        }
        [IO.Directory]::Delete((Get-TestInputPlainItem $dir).FullName)
    }
}
