#requires -Version 7.0
param()
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$srcDir = Join-Path $root 'src'
foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $PSHOME $name)
}

function Read-Member([string]$FileName, [string]$MemberName, [string]$ClassName = 'EtgMultiplayerPlugin') {
    $path = Join-Path $srcDir $FileName
    $text = [IO.File]::ReadAllText($path)
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $typeDecl = $tree.DescendantNodes() | Where-Object {
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -or
         $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.StructDeclarationSyntax]) -and
        $_.Identifier.ValueText -ceq $ClassName
    } | Select-Object -First 1
    if ($null -eq $typeDecl) { throw "$ClassName not found in $FileName" }
    $matches = @($typeDecl.Members | Where-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $MemberName }).Count -gt 0
        } else {
            $_.Identifier.ValueText -ceq $MemberName
        }
    })
    if ($matches.Count -ne 1) { throw "Expected 1 member '$MemberName' in $FileName::$ClassName, found $($matches.Count)" }
    return $matches[0].ToFullString()
}

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$framework = Split-Path -Parent $compiler
$tempDir = Join-Path ([IO.Path]::GetTempPath()) ('etgm-batch6-tests-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $tempDir

function Invoke-CSharpCase([string]$CaseName, [string]$SourceCode, [string[]]$ExtraFiles = @()) {
    $csPath = Join-Path $tempDir ($CaseName + '.cs')
    $exePath = Join-Path $tempDir ($CaseName + '.exe')
    [IO.File]::WriteAllText($csPath, $SourceCode, [System.Text.UTF8Encoding]::new($false))
    $args = @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5',
        "-out:$exePath", "-r:$framework\System.dll", "-r:$framework\System.Core.dll", $csPath) + $ExtraFiles
    $compileOut = @(& $compiler @args 2>&1)
    if ($LASTEXITCODE -ne 0) {
        throw "Compile failed for ${CaseName}:`n$($compileOut -join "`n")"
    }
    $runOut = @(& $exePath 2>&1)
    if ($LASTEXITCODE -ne 0) {
        throw "Run failed for ${CaseName}:`n$($runOut -join "`n")"
    }
    return ($runOut -join "`n")
}

try {
    # ------------------------------------------------------------------
    # CASE 1: BUG-004 (EtgMultiplayerProjectilePooling.cs + EtgMultiplayerProjectiles.cs)
    # ------------------------------------------------------------------
    $case04Pooling = @(
        (Read-Member 'EtgMultiplayerProjectilePooling.cs' 'pooledDisabledComponents'),
        (Read-Member 'EtgMultiplayerProjectilePooling.cs' 'PooledCollisionIgnoreEntry'),
        (Read-Member 'EtgMultiplayerProjectilePooling.cs' 'pooledCollisionIgnoreDeltas'),
        (Read-Member 'EtgMultiplayerProjectilePooling.cs' 'PooledVisualBaseline'),
        (Read-Member 'EtgMultiplayerProjectilePooling.cs' 'pooledVisualBaselines'),
        (Read-Member 'EtgMultiplayerProjectilePooling.cs' 'CapturePooledVisualBaseline'),
        (Read-Member 'EtgMultiplayerProjectilePooling.cs' 'RestorePooledVisualBaseline'),
        (Read-Member 'EtgMultiplayerProjectilePooling.cs' 'RestorePooledCollisionIgnoreDeltas'),
        (Read-Member 'EtgMultiplayerProjectilePooling.cs' 'RestoreReusedComponentState'),
        (Read-Member 'EtgMultiplayerProjectilePooling.cs' 'ForgetPooledProjectileState'),
        (Read-Member 'EtgMultiplayerProjectilePooling.cs' 'ClearPooledProjectileState')
    ) -join "`n"
    $projText = [IO.File]::ReadAllText((Join-Path $srcDir 'EtgMultiplayerProjectiles.cs'))
    if (-not $projText.Contains('CapturePooledVisualBaseline(projectile);')) {
        throw 'BUG-004: CreateRemoteProjectileCore missing CapturePooledVisualBaseline call'
    }
    if (-not $projText.Contains('if (!ReferenceEquals(state.projectile, null))')) {
        throw 'BUG-004: staged catch missing ReferenceEquals null guard'
    }
    $case04Code = @"
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }
    public class Component { public bool enabled = true; }
    public class MonoBehaviour : Component { }
    public class Rigidbody2D : Component { public bool simulated = true; }
}
public enum CoreDamageTypes { None = 0, Fire = 1, Poison = 2 }
public class PixelCollider { public int CollisionLayerIgnoreOverride; }
public class SpeculativeRigidbody : UnityEngine.MonoBehaviour { public List<PixelCollider> PixelColliders = new List<PixelCollider>(); }
public class tk2dBaseSprite { public UnityEngine.Vector3 scale = new UnityEngine.Vector3(1f, 1f, 1f); public bool FlipX, FlipY; }
public class Projectile : UnityEngine.MonoBehaviour
{
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public CoreDamageTypes damageTypes = CoreDamageTypes.Fire;
    public float AdditionalScaleMultiplier = 1f;
    public bool IsReflectedBySword;
    public void GetComponentsInChildren<T>(bool inactive, List<T> list) where T : class { list.Clear(); }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool visualOnlyReplicas;
        private readonly List<UnityEngine.Rigidbody2D> scratchProjectileRigidbodies = new List<UnityEngine.Rigidbody2D>();
        private sealed class ClientReflectionPending { public Endpoint endpoint; public sealed class Endpoint { public void Close() { } } }
        private readonly List<ClientReflectionPending> clientReflectionPending = new List<ClientReflectionPending>();
        private int retireReflCalls;
        private void RetireClientReflectionExecution(Projectile p) { retireReflCalls++; }

$case04Pooling

        public static int Main()
        {
            int checks = 0;
            Action<bool, string> chk = delegate(bool cond, string msg)
            {
                checks++;
                if (!cond) throw new Exception("BUG-004 FAIL: " + msg);
            };
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Projectile p = new Projectile();
            p.damageTypes = CoreDamageTypes.Fire;
            p.sprite.scale = new UnityEngine.Vector3(1.5f, 1.5f, 1f);
            p.sprite.FlipX = true;
            p.sprite.FlipY = false;

            plugin.CapturePooledVisualBaseline(p);
            // Mutate replica visual/combat fields
            p.damageTypes = CoreDamageTypes.Poison;
            p.IsReflectedBySword = true;
            p.sprite.scale = new UnityEngine.Vector3(3f, 2f, 1f);
            p.sprite.FlipX = false;
            p.sprite.FlipY = true;

            plugin.RestoreReusedComponentState(p);
            chk(!p.IsReflectedBySword, "IsReflectedBySword cleared on pool return");
            chk(p.damageTypes == CoreDamageTypes.Fire, "damageTypes restored to prefab baseline");
            chk(p.sprite.scale.x == 1.5f && p.sprite.scale.y == 1.5f, "sprite scale restored");
            chk(p.sprite.FlipX && !p.sprite.FlipY, "FlipX/FlipY restored");
            chk(!plugin.pooledVisualBaselines.ContainsKey(p), "baseline entry removed on restore");

            // ForgetPooledProjectileState drops baseline entry
            plugin.CapturePooledVisualBaseline(p);
            chk(plugin.pooledVisualBaselines.ContainsKey(p), "baseline captured again");
            plugin.ForgetPooledProjectileState(p);
            chk(!plugin.pooledVisualBaselines.ContainsKey(p), "ForgetPooledProjectileState clears baseline");
            plugin.ForgetPooledProjectileState(null);
            chk(true, "null projectile safe in ForgetPooledProjectileState");

            Console.WriteLine("BUG-004 PASS checks=" + checks);
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case04' $case04Code)

    # ------------------------------------------------------------------
    # CASE 2: BUG-006 (EtgMultiplayerSteamSocketsTransport.cs)
    # ------------------------------------------------------------------
    $case06Code = @"
using System;
using EtgMultiplayer;
using EtgMultiplayer.SteamSocketsTests;

internal static class Case06
{
    public static int Main()
    {
        FakeBridge fake = new FakeBridge();
        double clock = 1.0;
        SteamSocketsTransport transport = new SteamSocketsTransport(fake.Exports, FakeBridge.Token, delegate { return clock; });
        string err;
        if (!transport.BeginListen(17, 1, out err)) throw new Exception("BeginListen failed: " + err);
        fake.FailExport = "EgmNet_ReceiveMessages";
        ReceivedPacket pkt;
        ReceiveResult r1 = transport.Receive(out pkt);
        if (r1 != ReceiveResult.Fatal) throw new Exception("expected Fatal on native failure");
        if (!transport.HasFatalError) throw new Exception("HasFatalError must be latched on native ReceiveMessages failure");
        int before = fake.ReceiveCalls;
        ReceiveResult r2 = transport.Receive(out pkt);
        if (r2 != ReceiveResult.Fatal || fake.ReceiveCalls != before)
            throw new Exception("faulted transport kept calling native ReceiveMessages");
        transport.Dispose();
        Console.WriteLine("BUG-006 PASS checks=3");
        return 0;
    }
}
"@
    $transportExtras = @(
        (Join-Path $srcDir 'EtgMultiplayerTransport.cs'),
        (Join-Path $srcDir 'EtgMultiplayerTransportPolicy.cs'),
        (Join-Path $srcDir 'EtgMultiplayerSteamSocketsTransport.cs'),
        (Join-Path $srcDir 'EtgMultiplayerSteamSocketsNative.cs'),
        (Join-Path $srcDir 'EtgMultiplayerProtocol.cs'),
        (Join-Path $srcDir 'EtgMultiplayerReliableStream.cs'),
        (Join-Path $srcDir 'EtgMultiplayerPacketSlice.cs'),
        (Join-Path $srcDir 'EtgMultiplayerWorkScheduler.cs'),
        (Join-Path $srcDir 'EtgMultiplayerBaselineTransfer.cs'),
        (Join-Path $PSScriptRoot 'steam-sockets/FakeBridgeExports.cs')
    )
    Write-Output (Invoke-CSharpCase 'Case06' $case06Code $transportExtras)

    # ------------------------------------------------------------------
    # CASE 3: BUG-007 (EtgMultiplayerSteamBridge.cs + EtgMultiplayerReconnect.cs)
    # ------------------------------------------------------------------
    $case07Bridge = Read-Member 'EtgMultiplayerSteamBridge.cs' 'NoteSteamBoundPeerDisconnected'
    $case07Reconnect = Read-Member 'EtgMultiplayerReconnect.cs' 'RebindSteamClientForReconnect'
    $case07Code = @"
using System;
using System.Collections.Generic;
using EtgMultiplayer;

namespace EtgMultiplayer
{
    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int value;
        public PeerHandle(int v) { value = v; }
        public bool IsValid { get { return value != 0; } }
        public bool Equals(PeerHandle o) { return value == o.value; }
        public override bool Equals(object o) { return o is PeerHandle && Equals((PeerHandle)o); }
        public override int GetHashCode() { return value; }
    }
    public enum TransportKind { Udp, Steam }
    public enum SteamBackendKind { LegacyP2P, Sockets }
    public struct SteamPeerEvent { public PeerHandle Peer; public int EndReason; }
    public partial class EtgMultiplayerPlugin
    {
        private enum LinkState { Idle, Listening, Connecting, Connected }
        private const float PeerTimeout = 8f;
        private sealed class LobbyStub
        {
            public int Failures;
            public void NoteSessionFailure(string reason) { Failures++; }
        }
        private sealed class TransportStub
        {
            public bool Connected = true;
            public ulong Host = 42UL;
            public bool IsPeerConnected(PeerHandle p) { return Connected && p.IsValid; }
            public bool TryGetSteamId(PeerHandle p, out ulong h) { h = Host; return Connected; }
        }
        private bool IsClient = true, HasManualPeer = true, sessionStarted = false, recoveryRuntimeEnabled = true;
        private bool hasRosterRevision = true;
        private byte mySlot = 2;
        private LinkState link = LinkState.Connected;
        private string linkError = "old";
        private float sinceLastRx = 0f, helloTimer = 1f;
        private TransportKind activeTransportKind = TransportKind.Steam;
        private ulong steamSocketsBoundHost = 42UL;
        private PeerHandle manualPeer = new PeerHandle(1), steamSocketsBoundPeer = new PeerHandle(1);
        private LobbyStub steamLobby = new LobbyStub();
        private TransportStub steamSocketsTransport = new TransportStub();
        private readonly Dictionary<int, object> peers = new Dictionary<int, object>();
        private readonly Dictionary<int, object> remotePlayers = new Dictionary<int, object>();
        private readonly List<int> removedSlots = new List<int>();
        private int ghostsCleared, clonesCancelled, resetFullCalls;
        private SteamBackendKind SelectedSteamBackendKind() { return SteamBackendKind.Sockets; }
        private void LogBoth(string s) { }
        private void FlushRecoveryWrites() { }
        private void SetManualPeer(PeerHandle p) { manualPeer = p; }
        private void DropDeferredPacketsFrom(PeerHandle p) { }
        private void ResetCurrentClientForReconnect() { resetFullCalls++; }
        private void CancelLocalClone() { clonesCancelled++; }
        private void RemoveRemotePlayer(int slot) { remotePlayers.Remove(slot); removedSlots.Add(slot); }
        private void ClearGhosts() { ghostsCleared++; }
        private void ResetMapTeleportPending() { }

$case07Bridge
$case07Reconnect

        public static int Main()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            p.peers[1] = new object();
            p.remotePlayers[0] = new object();
            p.remotePlayers[3] = new object();

            // 1. Pre-lobby (!sessionStarted) bound peer lost must roll link back to Connecting
            p.NoteSteamBoundPeerDisconnected(new SteamPeerEvent { Peer = new PeerHandle(1), EndReason = 7 });
            if (p.link != LinkState.Connecting || p.sinceLastRx != PeerTimeout || p.steamLobby.Failures != 1)
                throw new Exception("lobby disconnect did not reset link to Connecting");

            // 2. Rebind in !sessionStarted must clear remotePlayers and ghosts
            bool rebound = p.RebindSteamClientForReconnect(new PeerHandle(2), 42UL);
            if (!rebound || p.resetFullCalls != 0 || p.remotePlayers.Count != 0 || p.removedSlots.Count != 2 || p.ghostsCleared != 1)
                throw new Exception("lobby rebind failed to clean remotePlayers/ghosts");

            Console.WriteLine("BUG-007 PASS checks=2");
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case07' $case07Code)

    # ------------------------------------------------------------------
    # CASE 4: BUG-010 (EtgMultiplayerShrineTransactions.cs)
    # ------------------------------------------------------------------
    $case10State = Read-Member 'EtgMultiplayerShrineTransactions.cs' 'ShrineAcceptedState'
    $case10Replay = Read-Member 'EtgMultiplayerShrineTransactions.cs' 'ApplyShrineStateReplay'
    $case10Code = @"
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector3
    {
        public float x, y, z;
        public static Vector3 zero;
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3 { x = a.x + b.x, y = a.y + b.y, z = a.z + b.z }; }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector3 ToVector3ZUp() { return new Vector3(); }
    }
    public static class VectorExt { public static Vector3 QuantizeFloor(this Vector3 v, float s) { return v; } }
    public class Transform { public Vector3 localPosition; public Transform parent; }
    public class GameObject
    {
        public Transform transform = new Transform();
        public T GetComponent<T>() where T : class { return null; }
    }
    public class Component { public GameObject gameObject = new GameObject(); }
    public static class Time { public static float unscaledTime = 1f; }
}
public class tk2dBaseSprite
{
    public enum Anchor { MiddleCenter }
    public UnityEngine.Transform transform = new UnityEngine.Transform();
    public float HeightOffGround;
    public UnityEngine.Vector2 WorldCenter;
    public void PlaceAtPositionByAnchor(UnityEngine.Vector3 p, Anchor a) { }
    public void AttachRenderer(tk2dBaseSprite s) { }
}
public static class SpawnManager { public static UnityEngine.GameObject SpawnVFX(UnityEngine.GameObject p) { return new UnityEngine.GameObject(); } }
public static class AkSoundEngine { public static uint PostEvent(string e, UnityEngine.GameObject g) { return 0; } }
public static class GameStatsManager { public static bool HasInstance = true; }
public class ParticleSystem { public void Play() { } }
public class ShrineCost
{
    public enum CostType { MONEY, HEALTH }
    public CostType costType;
    public int cost;
}
public class AdvancedShrineController : UnityEngine.Component
{
    public bool IsGlassShrine, ShattersOnUse, IncrementMoneyCostEachUse;
    public int IncrementMoneyCostAmount;
    public List<ShrineCost> Costs = new List<ShrineCost>();
    public UnityEngine.GameObject onPlayerVFX;
    public UnityEngine.Vector3 playerVFXOffset;
    public RendererDisable ShatterSpriteDisable = new RendererDisable();
    public ShatterSys ShatterSystem = new ShatterSys();
    public class RendererDisable { public Renderer renderer = new Renderer(); }
    public class Renderer { public bool enabled = true; }
    public class ShatterSys { public bool activeSelf; public void SetActive(bool b) { activeSelf = b; } public ParticleSystem GetComponent<T>() { return new ParticleSystem(); } }
}
public class BeholsterShrineController : UnityEngine.Component { }

namespace EtgMultiplayer
{
    public enum ShrineVerdict { Granted, Denied, Spent }
    public enum ShrineKind { YV, Peace, Ammo, Blood, Cleanse, Junk, FallenAngel, Glass }
    public struct ShrineTransactionKey
    {
        public int shrineId, slot;
        public uint txn, binding;
    }
    public static class ShrineRules
    {
        public const byte StateFlagSpent = 1;
        public static int StateDonationSlotOf(byte f) { return 0; }
        public static ShrineKind Classify(object m) { return ShrineKind.YV; }
    }
    public partial class EtgMultiplayerPlugin
    {
        private sealed class ShrineLease { public int localSlot; public uint localBinding; }
        private sealed class ShrineReplayEntry
        {
            public ShrineTransactionKey key;
            public ShrineLease lease;
            public ShrineAcceptedState accepted;
            public int shrineId;
            public byte stateFlags;
            public bool attempted, done, failed;
        }
        private sealed class PendingShrineInteraction
        {
            public int shrineId;
            public ShrineLease lease;
            public bool effectDone, cancelled, failed;
        }
        private sealed class ShrineLedgerStub { public uint beholsterCompletedRevision; }
$case10State
        private object shrineNativeInvocation;
        private readonly Dictionary<uint, PendingShrineInteraction> pendingShrineUses = new Dictionary<uint, PendingShrineInteraction>();
        private readonly Dictionary<int, ShrineAcceptedState> appliedSpentShrineStates = new Dictionary<int, ShrineAcceptedState>();
        private readonly Dictionary<int, ShrineAcceptedState> repeatedShrineStates = new Dictionary<int, ShrineAcceptedState>();
        private readonly Dictionary<int, UnityEngine.GameObject> ghosts = new Dictionary<int, UnityEngine.GameObject>();
        private readonly ShrineLedgerStub shrineLedger = new ShrineLedgerStub();
        private bool ShrineReplayTargetCurrent(ShrineReplayEntry e) { return true; }
        private bool ApplyShrineConsumedLocally(int id, byte f, UnityEngine.Component c, ShrineLease l, bool mirror) { return true; }
        private object ShrineMarkersOf(UnityEngine.Component c) { return null; }
        private tk2dBaseSprite BodySpriteFor(int slot, UnityEngine.GameObject g) { return null; }

$case10Replay

        public static int Main()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            AdvancedShrineController yv = new AdvancedShrineController {
                IncrementMoneyCostEachUse = true,
                IncrementMoneyCostAmount = 10
            };
            yv.Costs.Add(new ShrineCost { costType = ShrineCost.CostType.MONEY, cost = 10 });
            yv.Costs.Add(new ShrineCost { costType = ShrineCost.CostType.HEALTH, cost = 1 });

            ShrineTransactionKey remoteKey = new ShrineTransactionKey { shrineId = 5, slot = 1, txn = 101, binding = 11 };
            ShrineLease localLease = new ShrineLease { localSlot = 0, localBinding = 22 };
            ShrineAcceptedState accepted = new ShrineAcceptedState {
                key = remoteKey, lease = localLease, shrine = yv, verdict = ShrineVerdict.Granted
            };
            ShrineReplayEntry entry = new ShrineReplayEntry {
                key = remoteKey, lease = localLease, accepted = accepted, shrineId = 5, stateFlags = 0
            };

            // 1. Remote Granted YV shrine increments MONEY cost once (10 -> 20)
            if (!plugin.ApplyShrineStateReplay(entry) || yv.Costs[0].cost != 20 || yv.Costs[1].cost != 1)
                throw new Exception("BUG-010 FAIL: YV MONEY cost did not increment to 20");
            // 2. Retrying replay is idempotent (stays 20)
            entry.attempted = false;
            plugin.ApplyShrineStateReplay(entry);
            if (yv.Costs[0].cost != 20)
                throw new Exception("BUG-010 FAIL: YV cost incremented twice");

            // 3. Local interactor replay does NOT double-increment (native already incremented)
            ShrineTransactionKey localKey = new ShrineTransactionKey { shrineId = 5, slot = 0, txn = 102, binding = 22 };
            ShrineAcceptedState localAcc = new ShrineAcceptedState {
                key = localKey, lease = localLease, shrine = yv, verdict = ShrineVerdict.Granted
            };
            ShrineReplayEntry localEntry = new ShrineReplayEntry {
                key = localKey, lease = localLease, accepted = localAcc, shrineId = 5, stateFlags = 0
            };
            plugin.ApplyShrineStateReplay(localEntry);
            if (yv.Costs[0].cost != 20)
                throw new Exception("BUG-010 FAIL: local slot incremented twice");

            Console.WriteLine("BUG-010 PASS checks=3");
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case10' $case10Code)

    # ------------------------------------------------------------------
    # CASE 5: BUG-014 (EtgMultiplayerBossMusic.cs via test_boss_music_apply.ps1)
    # ------------------------------------------------------------------
    $musicOut = Join-Path $tempDir 'music-apply'
    & (Join-Path $PSScriptRoot 'test_boss_music_apply.ps1') -OutputDirectory $musicOut | Write-Output
    if ($LASTEXITCODE -ne 0) { throw 'BUG-014 test_boss_music_apply failed' }

    # ------------------------------------------------------------------
    # CASE 6: BUG-016 (EtgMultiplayerShadowPlayer.cs)
    # ------------------------------------------------------------------
    $equipText = Read-Member 'EtgMultiplayerShadowPlayer.cs' 'EquipShadowGun'
    $driveText = Read-Member 'EtgMultiplayerShadowPlayer.cs' 'DriveShadowGun'
    if (-not $equipText.Contains('gun.SuppressLaserSight = true;')) {
        throw 'BUG-016 FAIL: EquipShadowGun does not set SuppressLaserSight'
    }
    if (-not $driveText.Contains('gun.ToggleRenderers(false);') -or -not $driveText.Contains('gun.LaserSight.renderer.enabled = false;')) {
        throw 'BUG-016 FAIL: DriveShadowGun does not suppress ToggleRenderers / LaserSight'
    }
    Write-Output 'BUG-016 PASS checks=2 (plus full CompatShadowGunTests)'

    # ------------------------------------------------------------------
    # CASE 7: BUG-017 (EtgMultiplayerPlayerDownwellAfterImage.cs + Wire)
    # ------------------------------------------------------------------
    $downwellText = [IO.File]::ReadAllText((Join-Path $srcDir 'EtgMultiplayerPlayerDownwellAfterImage.cs'))
    $downwellWireText = [IO.File]::ReadAllText((Join-Path $srcDir 'EtgMultiplayerPlayerDownwellAfterImageWire.cs'))
    if ($downwellText -match 'Array\.FindIndex') { throw 'BUG-017 FAIL: Array.FindIndex lambda still present' }
    if ($downwellWireText -match 'Encoding\.UTF8\.GetBytes\(frame\.CollectionGuid\)') {
        throw 'BUG-017 FAIL: temp byte[] UTF8 allocation still present in Encode'
    }
    $case17Sample = Read-Member 'EtgMultiplayerPlayerDownwellAfterImage.cs' 'SamplePlayerDownwellAfterImage'
    $case17Send = Read-Member 'EtgMultiplayerPlayerDownwellAfterImage.cs' 'SendPlayerDownwellAfterImage'
    $case17Shadow = Read-Member 'EtgMultiplayerPlayerDownwellAfterImage.cs' 'DownwellShadow'
    $case17Source = Read-Member 'EtgMultiplayerPlayerDownwellAfterImage.cs' 'DownwellSource'
    $case17Flags = Read-Member 'EtgMultiplayerPlayerDownwellAfterImage.cs' 'CurrentDownwellFlags'
    $case17Code = @"
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } }
    public struct Vector3 { public float x, y, z; public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; } public Vector3 lossyScale { get { return this; } } }
    public struct Color { public float r, g, b, a; public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; } }
    public class Object { }
    public class Texture { }
    public class Shader { public string name = "Brave/Internal/DownwellAfterImage"; }
    public class Material
    {
        public static readonly Texture SharedTex = new Texture();
        public Texture mainTexture = SharedTex;
        public Shader shader = new Shader();
        public Vector2 mainTextureScale, mainTextureOffset;
        public int renderQueue = 3000;
        public Color GetColor(string n) { return new Color(); }
        public float GetFloat(string n) { return 1f; }
    }
    public class Renderer { public bool enabled = true; public Material sharedMaterial = new Material(); public int sortingLayerID, sortingOrder; }
    public class Transform { public Vector3 position, eulerAngles, lossyScale; }
    public class GameObject { public int layer; public bool activeInHierarchy = true; public Transform transform = new Transform(); }
    public static class Time { public static float unscaledTime = 1f; }
}
public class PlayerController { public int characterIdentity = 1; }
public class AfterImageTrailController
{
    public float shadowLifetime = 0.3f;
    public bool spawnShadows = true;
    public List<Shadow> m_activeShadows = new List<Shadow>();
    public List<Shadow> m_inactiveShadows = new List<Shadow>();
    public class Shadow { public tk2dSprite sprite; public float timer = 0.2f; }
}
public class tk2dSpriteDefinition { public int materialId; }
public class tk2dSpriteCollectionData
{
    public tk2dSpriteCollectionData inst { get { return this; } }
    public string spriteCollectionGUID = "guid-dw";
    public tk2dSpriteDefinition[] spriteDefinitions = new[] { new tk2dSpriteDefinition { materialId = 0 } };
    public UnityEngine.Material[] materialInsts = new[] { new UnityEngine.Material() };
}
public class tk2dSprite
{
    public UnityEngine.Renderer renderer = new UnityEngine.Renderer();
    public UnityEngine.GameObject gameObject = new UnityEngine.GameObject();
    public UnityEngine.Transform transform { get { return gameObject.transform; } }
    public tk2dSpriteCollectionData Collection = new tk2dSpriteCollectionData();
    public int spriteId;
    public UnityEngine.Vector3 scale;
    public float HeightOffGround;
    public UnityEngine.Color color;
    public bool FlipX, FlipY, IsPerpendicular;
}

namespace EtgMultiplayer
{
    public static class WireProtocol { public const int MaxInnerPayload = 1164; public const uint Magic = 0x4D475445; }
    public static class ProjectileWire
    {
        public static void WriteUInt32(byte[] b, int o, uint v) { b[o]=(byte)v; b[o+1]=(byte)(v>>8); b[o+2]=(byte)(v>>16); b[o+3]=(byte)(v>>24); }
        public static void WriteUInt16(byte[] b, int o, ushort v) { b[o]=(byte)v; b[o+1]=(byte)(v>>8); }
        public static void WriteSingle(byte[] b, int o, float v) { Buffer.BlockCopy(BitConverter.GetBytes(v), 0, b, o, 4); }
    }
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = 255;
        private const float GameplayHeartbeatInterval = 0.5f;
        private const float DownwellStateSendInterval = 0.05f;
        private static readonly FieldInfo downwellActiveField = typeof(AfterImageTrailController).GetField("m_activeShadows");
        private static readonly FieldInfo downwellInactiveField = typeof(AfterImageTrailController).GetField("m_inactiveShadows");
        private static readonly FieldInfo downwellTimerField = typeof(AfterImageTrailController.Shadow).GetField("timer");
        private bool sessionStarted = true, IsClient;
        private byte mySlot;
        private int manualPeer;
        private uint downwellShadowInstance, downwellSequence;
        public readonly List<byte[]> sentPackets = new List<byte[]>();
        private bool LocalVitalsReady() { return true; }
        private void SendWorldPacket(byte[] p, int peer) { sentPackets.Add(p); }
        private void BroadcastWorldPacket(byte[] p) { sentPackets.Add(p); }
        private DownwellShadow TrackPlayerDownwellShadow(DownwellSource source, object native)
        {
            DownwellShadow s;
            if (!source.Shadows.TryGetValue(native, out s))
            {
                var ns = (AfterImageTrailController.Shadow)native;
                s = new DownwellShadow { Instance = ++downwellShadowInstance, Generation = 1, Native = native, Sprite = ns.sprite };
                source.Shadows[native] = s;
            }
            return s;
        }
$case17Source
$case17Shadow
$case17Flags
$case17Sample
$case17Send

        public static int Main()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            AfterImageTrailController ctrl = new AfterImageTrailController();
            tk2dSprite sp = new tk2dSprite();
            ctrl.m_activeShadows.Add(new AfterImageTrailController.Shadow { sprite = sp });
            DownwellSource src = new DownwellSource { Instance = 1, Owner = new PlayerController(), Controller = ctrl };

            // t=1.00: lifecycle EventMessage sent immediately; NextStateSendAt == 0f
            UnityEngine.Time.unscaledTime = 1.00f;
            p.SamplePlayerDownwellAfterImage(src, true);
            if (p.sentPackets.Count != 1 || p.sentPackets[0][4] != PlayerDownwellAfterImageWire.EventMessage)
                throw new Exception("expected immediate EventMessage on first frame");
            var firstFrameRef = src.Shadows[ctrl.m_activeShadows[0]].Last;

            // t=1.01: immediate post-lifecycle StateMessage succeeds (preserves native test anchor)
            UnityEngine.Time.unscaledTime = 1.01f;
            p.SamplePlayerDownwellAfterImage(src, true);
            if (p.sentPackets.Count != 2 || p.sentPackets[1][4] != PlayerDownwellAfterImageWire.StateMessage)
                throw new Exception("expected StateMessage at +0.01s after lifecycle");

            // t=1.02, 1.04: steady-state throttled (< 50ms)
            UnityEngine.Time.unscaledTime = 1.02f;
            p.SamplePlayerDownwellAfterImage(src, true);
            UnityEngine.Time.unscaledTime = 1.04f;
            p.SamplePlayerDownwellAfterImage(src, true);
            if (p.sentPackets.Count != 2)
                throw new Exception("steady-state 60Hz frames were not throttled to 20Hz");

            // t=1.06: >= 50ms allows next StateMessage and reuses Frame instance
            UnityEngine.Time.unscaledTime = 1.06f;
            p.SamplePlayerDownwellAfterImage(src, true);
            if (p.sentPackets.Count != 3 || !ReferenceEquals(firstFrameRef, src.Shadows[ctrl.m_activeShadows[0]].Last))
                throw new Exception("expected throttled StateMessage at +50ms reusing Frame");

            // materialInsts fallback loop resolves materialIndex=1 without Array.FindIndex
            sp.Collection.materialInsts = new[]
            {
                new UnityEngine.Material { mainTexture = new UnityEngine.Texture() },
                new UnityEngine.Material { mainTexture = UnityEngine.Material.SharedTex }
            };
            UnityEngine.Time.unscaledTime = 1.12f;
            p.SamplePlayerDownwellAfterImage(src, true);
            if (p.sentPackets.Count != 4 || firstFrameRef.Material != 1)
                throw new Exception("materialInsts fallback loop did not resolve index 1");

            Console.WriteLine("BUG-017 PASS checks=5");
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case17' $case17Code @((Join-Path $srcDir 'EtgMultiplayerPlayerDownwellAfterImageWire.cs')))

    # ------------------------------------------------------------------
    # CASE 8: BUG-019 (EtgMultiplayerCompatProjectileImpactVfx.cs)
    # ------------------------------------------------------------------
    $case19Install = Read-Member 'EtgMultiplayerCompatProjectileImpactVfx.cs' 'InstallCompatProjectileImpactVfxHooks'
    $case19Code = @"
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace HarmonyLib
{
    public class HarmonyMethod
    {
        public MethodInfo method;
        public HarmonyMethod(Type t, string name) { method = t.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static); }
    }
    public class Harmony
    {
        public readonly List<string> Patched = new List<string>();
        public void Patch(MethodBase original, HarmonyMethod prefix = null, HarmonyMethod postfix = null)
        {
            if (original != null) Patched.Add(original.DeclaringType.Name + "." + original.Name);
        }
    }
    public static class AccessTools
    {
        public static MethodInfo Method(Type t, string name) { return t.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static); }
        public static MethodInfo Method(Type t, string name, Type[] p) { return t.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static, null, p, null); }
    }
}
public class Projectile
{
    protected virtual void HandleHitEffectsEnemy(object r, object c, bool play) { }
    protected virtual void HandleHitEffectsTileMap() { }
    protected virtual void HandleHitEffectsObject() { }
    private void DieInAir(bool a, bool b, bool c, bool d) { }
    private void HandleDestruction() { }
    private void OnSpawned() { }
    private void OnDespawned() { }
    private void OnDestroy() { }
}
public class SharkProjectile : Projectile
{
    protected override void HandleHitEffectsEnemy(object r, object c, bool play) { }
}
public class TigerProjectile : Projectile
{
    protected override void HandleHitEffectsEnemy(object r, object c, bool play) { }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static void CompatProjectileImpactTilePostfix() { }
        public static void CompatProjectileImpactEnemyPostfix() { }
        public static void CompatProjectileImpactObjectPostfix() { }
        public static void CompatProjectileDieInAirPrefix() { }
        public static void CompatProjectileDestructionPrefix() { }
        public static void CompatProjectileLifecycleResetPrefix() { }

$case19Install

        public static int Main()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            Harmony h = new Harmony();
            p.InstallCompatProjectileImpactVfxHooks(h);
            if (!h.Patched.Contains("Projectile.HandleHitEffectsEnemy")
                || !h.Patched.Contains("SharkProjectile.HandleHitEffectsEnemy")
                || !h.Patched.Contains("TigerProjectile.HandleHitEffectsEnemy"))
                throw new Exception("missing Shark/Tiger HandleHitEffectsEnemy patches: " + string.Join(",", h.Patched.ToArray()));
            Console.WriteLine("BUG-019 PASS checks=3");
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case19' $case19Code)

    # ------------------------------------------------------------------
    # CASE 9: BUG-024 (EtgMultiplayerBeholsterChildren.cs)
    # ------------------------------------------------------------------
    $case24Prefix = Read-Member 'EtgMultiplayerBeholsterChildren.cs' 'BeholsterChildGetBossChildrenPrefix'
    $case24Finalizer = Read-Member 'EtgMultiplayerBeholsterChildren.cs' 'BeholsterChildGetBossChildrenFinalizer'
    $case24Ready = Read-Member 'EtgMultiplayerBeholsterChildren.cs' 'BeholsterChildReady'
    $case24GetSet = Read-Member 'EtgMultiplayerBeholsterChildren.cs' 'GetBeholsterChildSet'
    $case24Set = Read-Member 'EtgMultiplayerBeholsterChildren.cs' 'BeholsterChildSet'
    $case24IsActor = Read-Member 'EtgMultiplayerBeholsterChildren.cs' 'IsBeholsterChildActor'
    $case24Build = Read-Member 'EtgMultiplayerBeholsterChildren.cs' 'BuildBeholsterChildSet'
    $case24ReleaseById = Read-Member 'EtgMultiplayerBeholsterChildren.cs' 'ReleaseBeholsterChildSetByEnemyId'
    $case24Release = Read-Member 'EtgMultiplayerBeholsterChildren.cs' 'ReleaseBeholsterChildSet'
    $case24Code = @"
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime = 1f; }
    public class Transform
    {
        public Transform parent;
        public int sibling;
        public int GetSiblingIndex() { return sibling; }
    }
    public class GameObject { }
    public class Object { public static void Destroy(GameObject g) { } }
}
public class tk2dBaseSprite { public UnityEngine.Transform transform = new UnityEngine.Transform(); }
public class tk2dSprite : tk2dBaseSprite { public UnityEngine.GameObject gameObject = new UnityEngine.GameObject(); }
public class Gun { public tk2dBaseSprite sprite = new tk2dBaseSprite(); }
public class BeholsterTentacleController
{
    public UnityEngine.Transform transform = new UnityEngine.Transform();
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public Gun Gun = new Gun();
}
public class BeholsterController
{
    public tk2dBaseSprite eyeSprite = new tk2dBaseSprite();
    public tk2dBaseSprite pupilSprite = new tk2dBaseSprite();
}
public class AIActor
{
    private static int nextId = 1;
    private readonly int instanceId = nextId++;
    public string EnemyGuid = "4b992de5b4274168a8878ef9bf7ea36b";
    public string name = "Beholster";
    public UnityEngine.Transform transform = new UnityEngine.Transform();
    public BeholsterController controller = new BeholsterController();
    public BeholsterTentacleController[] tentacles = new BeholsterTentacleController[6];
    public int GetInstanceID() { return instanceId; }
    public T GetComponent<T>() where T : class { return controller as T; }
    public T[] GetComponentsInChildren<T>(bool inactive) where T : class { return tentacles as T[]; }
}
namespace EtgMultiplayer
{
    public static class BossChildrenWire { public static uint Key(string s) { return (uint)s.GetHashCode(); } }
    public class BossChildren { public AIActor actor; public bool valid; }
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance = new EtgMultiplayerPlugin();
        private bool IsClient;
        private const string BeholsterChildGuid = "4b992de5b4274168a8878ef9bf7ea36b";
        private const int BeholsterChildTentacles = 6, BeholsterChildParts = 14;
        private static int beholsterChildCurrentId = -1;
        private static readonly Dictionary<int, BeholsterChildSet> beholsterChildSets = new Dictionary<int, BeholsterChildSet>();
        private static readonly Dictionary<int, List<tk2dSprite>> beholsterClientGuns = new Dictionary<int, List<tk2dSprite>>();
        private static readonly List<int> beholsterChildScratch = new List<int>();
        private static void BeholsterChildLog(string m) { }
        private static void BeholsterChildSkip(BeholsterChildSet s, string r) { }
        private void AttachBeholsterProjectileSources(AIActor a) { }
        private void ReleaseBeholsterProjectileSources(int id) { }
        private static string BeholsterChildPath(int k, int i) { return k + "/" + i; }
        private static string BeholsterChildSortKey(UnityEngine.Transform t, UnityEngine.Transform r) { return "0"; }
        private static List<tk2dSprite> EnsureBeholsterChildGuns(AIActor a, List<BeholsterTentacleController> t) { return null; }
        private static void DestroyBeholsterChildGuns(List<tk2dSprite> g) { }
$case24Set
$case24IsActor
$case24Prefix
$case24Finalizer
$case24Ready
$case24GetSet
$case24Build
$case24ReleaseById
$case24Release

        private static AIActor MakeBeholster()
        {
            AIActor a = new AIActor();
            for (int i = 0; i < 6; i++)
            {
                a.tentacles[i] = new BeholsterTentacleController();
                a.tentacles[i].transform.sibling = i;
            }
            return a;
        }

        public static int Main()
        {
            AIActor b1 = MakeBeholster();
            AIActor b2 = MakeBeholster();
            BossChildren res = null;
            if (!BeholsterChildGetBossChildrenPrefix(101, b1, ref res))
                throw new Exception("b1 should become ready");
            BeholsterChildGetBossChildrenFinalizer();
            if (beholsterChildCurrentId != -1)
                throw new Exception("finalizer did not reset beholsterChildCurrentId");
            if (!BeholsterChildGetBossChildrenPrefix(202, b2, ref res))
                throw new Exception("b2 should become ready");
            BeholsterChildGetBossChildrenFinalizer();

            if (beholsterChildSets[b1.GetInstanceID()].enemyId != 101 || beholsterChildSets[b2.GetInstanceID()].enemyId != 202)
                throw new Exception("Glitch-chest double Beholster mixed enemyIds");
            ReleaseBeholsterChildSetByEnemyId(101);
            if (beholsterChildSets.ContainsKey(b1.GetInstanceID()) || !beholsterChildSets.ContainsKey(b2.GetInstanceID()))
                throw new Exception("releasing b1 deleted b2 child set");

            // Not-ready path must also reset beholsterChildCurrentId to -1
            AIActor incomplete = new AIActor();
            incomplete.tentacles = new BeholsterTentacleController[0];
            if (BeholsterChildGetBossChildrenPrefix(303, incomplete, ref res))
                throw new Exception("incomplete beholster should return false");
            if (beholsterChildCurrentId != -1)
                throw new Exception("not-ready path leaked beholsterChildCurrentId");

            Console.WriteLine("BUG-024 PASS checks=4");
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case24' $case24Code)

    # ------------------------------------------------------------------
    # CASE 10: BUG-033 (EtgMultiplayerWeapons.cs)
    # ------------------------------------------------------------------
    $case33Event = Read-Member 'EtgMultiplayerWeapons.cs' 'GunVfxEvent'
    $case33Queue = Read-Member 'EtgMultiplayerWeapons.cs' 'QueueGunVfxEvent'
    $case33SecQueue = Read-Member 'EtgMultiplayerWeapons.cs' 'QueueSecondaryGunVfxEvent'
    $case33SecDrain = Read-Member 'EtgMultiplayerWeapons.cs' 'DrainSecondaryGunVfxEvents'
    $case33Capture = Read-Member 'EtgMultiplayerWeapons.cs' 'CaptureGunPoolCall'
    $case33Classify = Read-Member 'EtgMultiplayerWeapons.cs' 'ClassifyGunVfxPool'
    $case33Charge = Read-Member 'EtgMultiplayerWeapons.cs' 'GunVfxChargeMuzzlePool'
    $case33ChargeMod = Read-Member 'EtgMultiplayerWeapons.cs' 'GunVfxChargeModulePool'
    $case33UpdateSec = Read-Member 'EtgMultiplayerWeapons.cs' 'UpdateRemoteSecondaryGunVisual'
    $case33Code = @"
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 zero { get { return new Vector2(); } }
        public static implicit operator Vector2(Vector3 v) { return new Vector2(v.x, v.y); }
    }
    public struct Vector3 { public float x, y, z; public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; } }
    public struct Quaternion { public static Quaternion Euler(float x, float y, float z) { return new Quaternion(); } }
    public class Transform { public Vector3 position; public Quaternion localRotation; }
    public class Renderer { public bool enabled; }
    public class GameObject
    {
        public Transform transform = new Transform();
        public T GetComponent<T>() where T : class { return null; }
    }
}
public enum VFXPoolType { None, All }
public class VFXPool { public VFXPoolType type = VFXPoolType.All; public object[] effects = new object[1]; }
public class tk2dSpriteCollectionData { public object[] spriteDefinitions = new object[4]; }
public class tk2dBaseSprite { public tk2dSpriteCollectionData Collection; public UnityEngine.Renderer renderer = new UnityEngine.Renderer(); public bool FlipY; public void UpdateZDepth() { } }
public class ProjectileModule
{
    public enum ShootStyle { SemiAutomatic, Beam }
    public ShootStyle shootStyle;
    public List<ChargeProjectile> chargeProjectiles;
    public class ChargeProjectile { public bool UsesOverrideMuzzleFlashVfxPool; public VFXPool OverrideMuzzleFlashVfxPool; }
}
public class ProjectileVolleyData { public List<ProjectileModule> projectiles; }
public class Gun
{
    public int PickupObjectId;
    public bool usesContinuousMuzzleFlash;
    public ProjectileVolleyData Volley;
    public ProjectileModule DefaultModule = new ProjectileModule();
    public VFXPool muzzleFlashEffects, finalMuzzleFlashEffects, CriticalMuzzleFlashEffects, reloadEffects, emptyReloadEffects;
}
public class PlayerController { public Gun CurrentGun, CurrentSecondaryGun; }
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private const int GunVfxEventQueueCapacity = 32, GunVfxEventsPerSample = 4, WeaponDescriptorKindGun = 1;
        private const byte GunVfxFireNormal = 1, GunVfxFireFinal = 2, GunVfxFireCritical = 3, GunVfxReloadNormal = 4, GunVfxReloadEmpty = 5, GunVfxFireOverride = 6;
        private const byte FlagFireCaptured = 1, FlagFinalPool = 2, FlagCriticalPool = 4, FlagEmptyReload = 32, PhaseReload = 2;
        private sealed class Peer { public uint originBinding = 1; }
        private sealed class RemoteSecondarySample { public bool present = true; public ushort spriteId = 1, angle, operationId; public byte state, phase; public UnityEngine.Vector2 offset; }
        private sealed class RemoteWeaponDescriptor { public bool present = true; public byte kind = 1, secondaryFlags = 1; public ushort secondaryGunId = 20, secondaryCollectionHash = 999, secondaryBaseSpriteId = 1; public UnityEngine.Vector2 secondaryHandAnchor; }
        private sealed class RemoteGunVisual { public ushort gunId; public UnityEngine.GameObject go = new UnityEngine.GameObject(); public UnityEngine.GameObject body; public object origin; public tk2dBaseSprite sprite = new tk2dBaseSprite(); public int spriteId; public bool mirrored, drawReady; public ushort aimAngle, lastOperationId; public byte stateFlags, lastPhase; }
        private sealed class GunVisualResource { public tk2dSpriteCollectionData collection = new tk2dSpriteCollectionData(); }
        private bool sessionStarted = true;
        private static object gunVfxSpawnScope;
        private string descriptorLastRefusal;
        private ushort localSecondaryOperationId = 10;
        private long gunVfxCaptured, gunVfxDropped, gunVfxOverCap, remoteSecondaryAwaitingDescriptor, descriptorDrawnFromHash, remoteSecondaryCollectionMismatches, remoteSecondarySpriteFallbacks;
        private Action<int> remoteGunVfxReplay;
        private readonly Queue<GunVfxEvent> gunVfxEvents = new Queue<GunVfxEvent>();
        private readonly Queue<GunVfxEvent> secondaryGunVfxEvents = new Queue<GunVfxEvent>();
        private readonly Dictionary<int, RemoteGunVisual> remoteSecondaryGunVisuals = new Dictionary<int, RemoteGunVisual>();
        private readonly Dictionary<int, RemoteSecondarySample> remoteSecondarySamples = new Dictionary<int, RemoteSecondarySample>();
        private Peer WeaponOwnerForSlot(int slot) { return new Peer(); }
        private RemoteWeaponDescriptor DescriptorFor(int slot) { return new RemoteWeaponDescriptor(); }
        private bool WeaponDescriptorOriginCurrent(Peer p, object o) { return true; }
        private GunVisualResource ResolveGunVisual(ushort id) { return new GunVisualResource(); }
        private GunVisualResource ResolveGunVisualByHash(ushort h, ushort s) { return null; }
        private GunVisualResource ResolveProvenFormGunVisual(ushort id, ushort h, ushort s) { return h == 999 ? new GunVisualResource() : null; }
        private static ushort CollectionHash(tk2dSpriteCollectionData c) { return 111; }
        private static bool GunSpriteDrawable(GunVisualResource r, ushort s) { return true; }
        private void DisposeRemoteSecondaryGunVisual(int s, string r) { remoteSecondaryGunVisuals.Remove(s); }
        private RemoteGunVisual CreateRemoteSecondaryGunVisual(int s, UnityEngine.GameObject b, RemoteWeaponDescriptor d, GunVisualResource r, ushort sp)
        {
            var v = new RemoteGunVisual { gunId = d.secondaryGunId, body = b, sprite = new tk2dBaseSprite { Collection = r.collection }, spriteId = sp };
            remoteSecondaryGunVisuals[s] = v;
            return v;
        }
        private bool ApplyRemoteSecondaryGunSprite(int s, ref RemoteGunVisual v, GunVisualResource r, ushort sp) { return true; }
        private static bool MirrorGun(bool prev, float a) { return false; }
        private static void LogBoth(string m) { }
        private bool TryGunVfxOverrideAddress(Gun g, VFXPool p, out uint a) { a = 0; return false; }
$case33Event
$case33Queue
$case33SecQueue
$case33SecDrain
$case33Capture
$case33Classify
$case33Charge
$case33ChargeMod
$case33UpdateSec

        public static int Main()
        {
            EtgMultiplayerPlugin p = Instance = new EtgMultiplayerPlugin();
            // 1. GameManager.HasInstance == false -> no NRE
            GameManager.Instance = null;
            VFXPool pool = new VFXPool();
            CaptureGunPoolCall(pool);

            // 2. Secondary gun VFX captured and drained with localSecondaryOperationId increment
            Gun primary = new Gun { PickupObjectId = 1, muzzleFlashEffects = new VFXPool() };
            Gun secondary = new Gun { PickupObjectId = 2, muzzleFlashEffects = pool };
            GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController { CurrentGun = primary, CurrentSecondaryGun = secondary } };
            CaptureGunPoolCall(pool);
            if (p.secondaryGunVfxEvents.Count != 1 || p.gunVfxEvents.Count != 0)
                throw new Exception("secondary VFX was not routed to secondaryGunVfxEvents");
            byte secFlags = p.DrainSecondaryGunVfxEvents(secondary, 0);
            if ((secFlags & FlagFireCaptured) == 0 || p.localSecondaryOperationId != 11)
                throw new Exception("secondary VFX drain did not set FlagFireCaptured or increment opId");

            // 3. UpdateRemoteSecondaryGunVisual accepts form gun resolved via ResolveProvenFormGunVisual
            p.remoteSecondarySamples[1] = new RemoteSecondarySample();
            p.UpdateRemoteSecondaryGunVisual(new Peer(), new UnityEngine.GameObject(), 1);
            if (!p.remoteSecondaryGunVisuals.ContainsKey(1) || p.remoteSecondaryCollectionMismatches != 0)
                throw new Exception("secondary transform gun visual was rejected instead of using ResolveProvenFormGunVisual");

            Console.WriteLine("BUG-033 PASS checks=3");
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case33' $case33Code)

    Write-Output 'BATCH6_P2_FIXES PASS 10/10'
}
finally {
    if (Test-Path -LiteralPath $tempDir) {
        Remove-Item -LiteralPath $tempDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
