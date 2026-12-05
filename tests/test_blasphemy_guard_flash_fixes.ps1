# Offline regression test for Blasphemy Guard Flash fixes (#2180, #2181, #2182, #2183).
# Extracts real production methods from src/ via Roslyn and runs deterministic unit assertions
# in a fresh %TEMP% directory (cleaned up on exit). No native Unity execution.
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

function Extract-Members([string]$Relative, [string[]]$Names) {
    $text = [IO.File]::ReadAllText((Join-Path $project $Relative))
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    $members = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    })
    $out = [Collections.Generic.List[string]]::new()
    $seen = [Collections.Generic.HashSet[int]]::new()
    foreach ($name in $Names) {
        $nodes = @($members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            }
            return $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -lt 1) { throw "Member not found: $Relative/$name" }
        foreach ($n in $nodes) {
            if ($seen.Add($n.Span.Start)) {
                $out.Add($text.Substring($n.Span.Start, $n.Span.Length))
            }
        }
    }
    return ($out -join "`n")
}

$blanksSlice = Extract-Members 'src/EtgMultiplayerBlanks.cs' @('remoteBlankReflections', 'BlankSkipsProjectile')
$vitalsSlice = Extract-Members 'src/EtgMultiplayerVitals.cs' @('MsgProjectileContactAck', 'projectileContactsAccepted', 'HandleProjectileContact')
$audioSlice  = Extract-Members 'src/EtgMultiplayerAuthoredAudioCapture.cs' @(
    'AuthoredAudioNameLimit', 'authoredAudioPostsInFlight', 'authoredAudioNativePlaybackDepth',
    'authoredAudioGunHooksReady', 'authoredAudioSequence',
    'AuthoredAudioBeginNativePlayback', 'AuthoredAudioEndNativePlayback', 'PostAuthoredAudio')
$weaponSlice = Extract-Members 'src/EtgMultiplayerWeapons.cs' @(
    'PhaseIdle', 'PhaseFire', 'PhaseCharge', 'PhaseReload', 'PhaseSlash', 'FlagEmptyReload',
    'ShadowShotBit', 'ShadowShotPulse', 'gunVfxDropped', 'ReplayRemoteGunReload')
$ratSlice    = Extract-Members 'src/EtgMultiplayerRatBossRooms.cs' @(
    'ratBossRoomKey', 'ratBossRoomSequence', 'ratBossRoomFlags',
    'hostRatMouseTraps', 'hostRatMouseTrapInstances', 'ReplayRatBossRoomStateTo')

# Also verify DEF-03 source line in EtgMultiplayerShadowPlayer.cs
$shadowText = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerShadowPlayer.cs'))
if ($shadowText -notmatch 'bool held = phase != PhaseReload && \(\(state & 1\) != 0 \|\| phase == PhaseFire \|\| phase == PhaseCharge \|\| phase == PhaseSlash\);') {
    throw 'DEF-03 guard missing in src/EtgMultiplayerShadowPlayer.cs'
}

$harness = @"
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public class Object { }
    public class Component : Object { public GameObject gameObject = new GameObject(); public Transform transform = new Transform(); }
    public class GameObject : Object { public bool activeInHierarchy = true; public Transform transform = new Transform(); }
    public class Transform : Object { public Vector3 position; public Vector3 localEulerAngles; public Vector3 localScale; }
    public struct Vector2 { public float x, y; public static Vector2 zero { get { return new Vector2(); } } }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 one { get { return new Vector3(1f, 1f, 1f); } }
    }
    public static class Time { public static int frameCount = 1; }
}

public class GameActor : Component { }
public class PlayerController : GameActor { }
public class AIActor : GameActor { }
public class Projectile : Component
{
    public bool ImmuneToBlanks;
    public bool collidesWithPlayer = true;
    public bool collidesWithEnemies;
    public GameActor Owner;
}
public enum VFXPoolType { None = 0, Single = 1 }
public class VFXPool
{
    public VFXPoolType type;
    public bool usable;
    public void SpawnAtPosition(Vector3 pos, float z, Transform parent, Vector2? a = null, Vector2? b = null, float? c = null, bool keepReferences = false, object e = null, object f = null, bool g = false) { }
    public void RemoveDespawnedVfx() { }
}
public class ProjectileModule
{
    public enum ShootStyle { Automatic, SemiAutomatic, Burst, Beam, Charged }
    public ShootStyle shootStyle = ShootStyle.SemiAutomatic;
}
public class Gun : Component
{
    public ProjectileModule DefaultModule = new ProjectileModule();
    public VFXPool reloadEffects;
    public VFXPool emptyReloadEffects;
    public Transform reloadOffset;
}
public class BasicTrapController : Component
{
    public enum State { Ready = 0, Triggered = 1, Active = 2, Resetting = 3 }
    public State m_state = State.Ready;
}
public static class AkSoundEngine
{
    public static int PostCount;
    public static uint PostEvent(string name, GameObject emitter) { PostCount++; return 42u; }
}

namespace EtgMultiplayer
{
    public struct PeerHandle { public int id; }
    public static class ProjectileWire
    {
        public static void WriteUInt32(byte[] buf, int offset, uint val)
        {
            byte[] b = BitConverter.GetBytes(val);
            Buffer.BlockCopy(b, 0, buf, offset, 4);
        }
    }
    public struct RatBossRoomFrame
    {
        public int RoomKey;
        public uint Sequence;
        public byte Operation;
        public byte FlagsOrVariant;
        public float X, Y;
    }
    public static class RatBossRoomWire
    {
        public static byte[] WriteState(int roomKey, uint seq, byte flags, uint magic, byte rev) { return new byte[] { 1, flags }; }
        public static byte[] WriteMouseTrap(int roomKey, uint seq, byte variant, float x, float y, uint magic, byte rev) { return new byte[] { 2, variant, (byte)seq }; }
    }

    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private bool IsClient, hosting, sessionStarted = true;
        private const uint Magic = 1;
        private const byte ProtocolRevision = 1;
        private readonly Dictionary<Projectile, uint> remoteProjectileIds = new Dictionary<Projectile, uint>();
        private class NetworkProjectile { public uint id; public Projectile projectile; }
        private readonly Dictionary<uint, NetworkProjectile> hostProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly List<uint> retiredIds = new List<uint>();
        private readonly List<byte[]> sentWorldPackets = new List<byte[]>();

        private void RetireHostProjectileAfterNativeDeath(uint id, bool b, bool killedEarly) { retiredIds.Add(id); }
        private byte[] BuildPacket(byte type, byte flags, Vector3 pos) { byte[] p = new byte[16]; p[4] = type; return p; }
        private void SendWorldPacket(byte[] packet, PeerHandle target) { sentWorldPackets.Add(packet); }

        // Authored audio stubs
        private struct AuthoredAudioOrigin { public EtgMultiplayerPlugin plugin; public uint createdMs; public float x, y, z; public bool positionKnown; }
        private class EnemyState { }
        private struct AuthoredAudioEnemyOwner { public EnemyState state; }
        private struct AuthoredAudioEmitterOwner { public object lease; }
        private class AuthoredAudioJournal<T> { public void Reserve(ulong s) { } public void Cancel(ulong s) { } }
        private struct AuthoredAudioObservation { }
        private readonly AuthoredAudioJournal<AuthoredAudioObservation> authoredAudioJournal = new AuthoredAudioJournal<AuthoredAudioObservation>();
        private long aaHookTicks;
        private int aaHookCalls;
        private bool forceEnemyOwner;
        private int observeGunPostCalls;
        private string lastGunEvent;
        private int lastGunPostInFlight;
        private int lastGunPostNativeDepth;

        private static bool IsQuarantinedAuthoredAudioSource(UnityEngine.Object src) { return false; }
        private AuthoredAudioOrigin CaptureAuthoredAudioOrigin() { return new AuthoredAudioOrigin { plugin = this }; }
        private AuthoredAudioEnemyOwner CaptureAuthoredAudioEnemyOwner(UnityEngine.Object src, int site)
        {
            return forceEnemyOwner ? new AuthoredAudioEnemyOwner { state = new EnemyState() } : default(AuthoredAudioEnemyOwner);
        }
        private static AuthoredAudioEmitterOwner CaptureAuthoredAudioEmitterOwner(GameObject emitter) { return default(AuthoredAudioEmitterOwner); }
        private void ObserveAuthoredAudio(AuthoredAudioOrigin o, string name, GameObject e, UnityEngine.Object s, int site, uint pid, AuthoredAudioEnemyOwner ow, AuthoredAudioEmitterOwner em, ulong seq) { }
        private void AuthoredAudioObserveGunPost(string eventName, GameObject emitter)
        {
            observeGunPostCalls++;
            lastGunEvent = eventName;
            lastGunPostInFlight = authoredAudioPostsInFlight;
            lastGunPostNativeDepth = authoredAudioNativePlaybackDepth;
        }

        // Weapons stubs
        private class Peer { }
        private class RemoteGunVfxLease { }
        private Gun GunTemplateFor(Peer p) { return null; }
        private static bool GunVfxPoolUsable(VFXPool pool) { return pool != null && pool.usable; }
        private Transform RemoteGunVfxReloadAnchor(RemoteGunVfxLease l, Transform t, bool m) { return t; }
        private void SpawnRemoteGunVfx(RemoteGunVfxLease l, VFXPool p, Transform a, float z, bool m) { }
        private static void SpawnRemoteGunVfx(VFXPool p, Transform a, float z, bool m) { }
        private struct GunVfxSpawnScope { public int slot; public bool active; public VFXPool pool; }
        private GunVfxSpawnScope gunVfxSpawnScope;
        private int gunVfxSpawned, gunVfxReloadSpawned, gunVfxEmptySpawned;

        // Extracted production slices:
        $blanksSlice
        $vitalsSlice
        $audioSlice
        $weaponSlice
        $ratSlice

        private static int checks;
        private static void Assert(bool cond, string msg)
        {
            checks++;
            if (!cond) throw new Exception("ASSERT FAILED: " + msg);
        }

        public static int Main()
        {
            // 1. DEF-01 Client BlankSkipsProjectile
            var client = new EtgMultiplayerPlugin { IsClient = true, hosting = false, sessionStarted = true };
            Instance = client;
            var reflectedReplica = new Projectile { collidesWithPlayer = false, collidesWithEnemies = true, Owner = new AIActor() };
            var enemyReplica = new Projectile { collidesWithPlayer = true, collidesWithEnemies = false, Owner = new AIActor() };
            client.remoteProjectileIds[reflectedReplica] = 101u;
            client.remoteProjectileIds[enemyReplica] = 102u;
            Assert(BlankSkipsProjectile(reflectedReplica), "DEF-01 client must skip reflected friendly replica");
            Assert(!BlankSkipsProjectile(enemyReplica), "DEF-01 client must NOT skip normal enemy replica");

            // 2. DEF-01 Host HandleProjectileContact
            var host = new EtgMultiplayerPlugin { IsClient = false, hosting = true, sessionStarted = true };
            Instance = host;
            var hostReflected = new Projectile { collidesWithPlayer = false, collidesWithEnemies = true, Owner = new PlayerController() };
            var hostEnemy = new Projectile { collidesWithPlayer = true, collidesWithEnemies = false, Owner = new AIActor() };
            host.hostProjectiles[201u] = new NetworkProjectile { id = 201u, projectile = hostReflected };
            host.hostProjectiles[202u] = new NetworkProjectile { id = 202u, projectile = hostEnemy };
            byte[] pkt1 = new byte[16]; pkt1[6] = 1; ProjectileWire.WriteUInt32(pkt1, 8, 201u);
            host.HandleProjectileContact(pkt1, new PeerHandle { id = 1 });
            Assert(host.retiredIds.Count == 0, "DEF-01 host must NOT retire reflected friendly projectile on 0x32");
            Assert(host.sentWorldPackets.Count == 1 && host.sentWorldPackets[0][4] == MsgProjectileContactAck, "DEF-01 host must still send ACK");
            byte[] pkt2 = new byte[16]; pkt2[6] = 1; ProjectileWire.WriteUInt32(pkt2, 8, 202u);
            host.HandleProjectileContact(pkt2, new PeerHandle { id = 1 });
            Assert(host.retiredIds.Count == 1 && host.retiredIds[0] == 202u && host.projectileContactsAccepted == 1, "DEF-01 host must still retire normal enemy projectile");

            // 3. DEF-02 PostAuthoredAudio forwarding for host gun frame events
            authoredAudioGunHooksReady = true;
            host.forceEnemyOwner = false;
            host.observeGunPostCalls = 0;
            uint pid = PostAuthoredAudio("Play_WPN_gun_reload_01", new GameObject(), new UnityEngine.Object(), 1);
            Assert(pid == 42u && host.observeGunPostCalls == 1 && host.lastGunEvent == "Play_WPN_gun_reload_01", "DEF-02 host gun frame event must forward to AuthoredAudioObserveGunPost");
            Assert(host.lastGunPostInFlight == 0 && host.lastGunPostNativeDepth == 0, "DEF-02 forwarding must run after loopback counters return to 0");

            host.forceEnemyOwner = true;
            host.observeGunPostCalls = 0;
            PostAuthoredAudio("Play_ENM_bullet_shot_01", new GameObject(), new UnityEngine.Object(), 1);
            Assert(host.observeGunPostCalls == 0, "DEF-02 enemy frame event must NOT call AuthoredAudioObserveGunPost");

            host.forceEnemyOwner = false;
            AuthoredAudioBeginNativePlayback();
            try { PostAuthoredAudio("Play_WPN_gun_reload_01", new GameObject(), new UnityEngine.Object(), 1); }
            finally { AuthoredAudioEndNativePlayback(); }
            Assert(host.observeGunPostCalls == 0, "DEF-02 re-entrant native playback must NOT echo to AuthoredAudioObserveGunPost");

            // 4. DEF-04 ShadowShotPulse.Sample preserves PhaseSlash
            var sword = new Gun();
            var pulse = new ShadowShotPulse();
            Time.frameCount = 10;
            pulse.Note(sword);
            ushort opId = 5;
            byte b1 = pulse.Sample(sword, PhaseSlash, ref opId, 5);
            Assert(b1 == ShadowShotBit && opId == 6, "DEF-04 PhaseSlash frame 1 must emit ShadowShotBit");
            byte b2 = pulse.Sample(sword, PhaseSlash, ref opId, 6);
            byte b3 = pulse.Sample(sword, PhaseSlash, ref opId, 6);
            byte b4 = pulse.Sample(sword, PhaseSlash, ref opId, 6);
            Assert(b2 == ShadowShotBit && b3 == ShadowShotBit && b4 == 0, "DEF-04 PhaseSlash must keep 3-frame redundancy then stop");

            // 5. DEF-06 ReplayRemoteGunReload does not count VFXPoolType.None as dropped
            var blasphemyTemplate = new Gun { reloadEffects = new VFXPool { type = VFXPoolType.None, usable = false } };
            host.gunVfxDropped = 0;
            host.ReplayRemoteGunReload(new Peer(), new RemoteGunVfxLease(), 1, 0f, false, 0, blasphemyTemplate);
            Assert(host.gunVfxDropped == 0, "DEF-06 VFXPoolType.None must NOT increment gunVfxDropped");
            var brokenTemplate = new Gun { reloadEffects = new VFXPool { type = VFXPoolType.Single, usable = false } };
            host.ReplayRemoteGunReload(new Peer(), new RemoteGunVfxLease(), 1, 0f, false, 0, brokenTemplate);
            Assert(host.gunVfxDropped == 1, "DEF-06 non-None unusable pool must still increment gunVfxDropped");

            // 6. DEF-05 ReplayRatBossRoomStateTo filters triggered/destroyed traps
            host.sentWorldPackets.Clear();
            host.ratBossRoomSequence = 0;
            var readyTrap = new BasicTrapController { m_state = BasicTrapController.State.Ready };
            var triggeredTrap = new BasicTrapController { m_state = BasicTrapController.State.Triggered };
            var inactiveTrap = new BasicTrapController { m_state = BasicTrapController.State.Ready };
            inactiveTrap.gameObject.activeInHierarchy = false;
            host.hostRatMouseTraps.Add(new RatBossRoomFrame { Sequence = 1, FlagsOrVariant = 0 });
            host.hostRatMouseTrapInstances.Add(readyTrap);
            host.hostRatMouseTraps.Add(new RatBossRoomFrame { Sequence = 2, FlagsOrVariant = 1 });
            host.hostRatMouseTrapInstances.Add(triggeredTrap);
            host.hostRatMouseTraps.Add(new RatBossRoomFrame { Sequence = 3, FlagsOrVariant = 2 });
            host.hostRatMouseTrapInstances.Add(inactiveTrap);
            host.hostRatMouseTraps.Add(new RatBossRoomFrame { Sequence = 4, FlagsOrVariant = 0 });
            host.hostRatMouseTrapInstances.Add(null);
            host.ReplayRatBossRoomStateTo(new PeerHandle { id = 2 });
            Assert(host.sentWorldPackets.Count == 1 && host.sentWorldPackets[0][2] == 1, "DEF-05 ReplayRatBossRoomStateTo must only replay active Ready traps");

            Console.WriteLine("BLASPHEMY_GUARD_FLASH_FIXES PASS checks=" + checks + " nativeUnityExecution=false");
            return 0;
        }
    }
}
"@

$tmp = Join-Path ([IO.Path]::GetTempPath()) ("etgm_bgf_" + [guid]::NewGuid().ToString('N').Substring(0,8))
New-Item -ItemType Directory -Force -Path $tmp | Out-Null
try {
    $csPath = Join-Path $tmp 'Test.cs'
    $exePath = Join-Path $tmp 'Test.exe'
    [IO.File]::WriteAllText($csPath, $harness, [Text.UTF8Encoding]::new($false))
    $compileOut = & $csc /nologo /noconfig /utf8output /codepage:65001 /langversion:5 /out:$exePath /r:System.dll /r:System.Core.dll $csPath 2>&1
    if ($LASTEXITCODE -ne 0) {
        $compileOut | Write-Host
        throw "Compilation failed ($LASTEXITCODE)"
    }
    & $exePath
    if ($LASTEXITCODE -ne 0) { throw "Test execution failed ($LASTEXITCODE)" }
} finally {
    Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue
}
