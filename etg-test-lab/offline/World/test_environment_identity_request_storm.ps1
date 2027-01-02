#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$world = Join-Path $root 'src/World'
$network = Join-Path $root 'src/Networking'
$environment = Join-Path $world 'EtgMultiplayerEnvironment'

Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
function Get-Members([string]$path, [string[]]$names, [string]$owner = 'EtgMultiplayerPlugin') {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path)).GetRoot()
    if ($tree.ContainsDiagnostics) { throw "Parse error: $($tree.GetDiagnostics())" }
    $type = $tree.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $owner
    } | Select-Object -First 1
    foreach ($name in $names) {
        $members = @($type.Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            } else {
                $_.Identifier.ValueText -ceq $name
            }
        })
        if (!$members.Count) { throw "Missing $owner.$name in $path" }
        foreach ($member in $members) { $member.ToString() }
    }
}

$admission = Get-Members ($environment + 'Requests.cs') 'HandleEnvironmentRequest'
$duplicate = foreach ($statement in [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseMemberDeclaration($admission).Body.Statements) {
    if ($statement.ToString().StartsWith('EnvironmentTransactionLedger ledger =')) { $inLedger = $true }
    if ($inLedger) {
        $statement.ToString()
        if ($statement -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax]) { break }
    }
}
$members = @(
    Get-Members "${environment}SceneObjects.cs" @(
        'PublishFlamePipeBurst', 'ResolveChestIdAlias', 'ResolveAuthoritativeChest', 'ChestOpenPostfix', 'TryReplayChestOpen',
        'TryReplayChestMimicTransformed'
    )
    Get-Members (Join-Path $world 'EtgMultiplayerChestPreview.cs') 'EnvironmentChestPreview'
    Get-Members ($environment + '.cs') @(
        'ResetEnvironmentIdentityStorm', 'MsgEnvironmentState', 'MsgEnvironmentAck', 'EnvironmentPacketSize',
        'EnvironmentMinor', 'EnvironmentMajor', 'EnvironmentObject', 'EnvironmentTableSpawn', 'EnvironmentChest',
        'EnvironmentTrap', 'EnvironmentColumn', 'EnvironmentPedestal', 'EnvironmentColumnCracked', 'ChestFuseDuration',
        'EnvironmentAlive', 'EnvironmentBroken', 'EnvironmentSpawned', 'EnvironmentOpened', 'EnvironmentDamaged',
        'EnvironmentTriggered', 'EnvironmentFlipRequest', 'EnvironmentTrapRequest', 'EnvironmentFlipDirectionOffset',
        'EnvironmentAckApplied', 'EnvironmentAckTerminal', 'EnvironmentAckUnknown', 'EnvironmentAckBusy', 'EnvironmentLedgerRetryable',
        'EnvironmentSourceHostRequest', 'EnvironmentSourceState', 'EnvironmentRequestRetryInterval',
        'EnvironmentRequestTotalTimeout', 'EnvironmentSendRatePerSecond', 'EnvironmentSendBurst',
        'PendingEnvironmentSendsCapacity', 'EnvironmentMissingCacheSeconds', 'EnvironmentIndexRebuildSeconds',
        'EnvironmentIndexCapacity', 'EnvironmentMissingCacheCapacity', 'UnknownBreakableCooldownSeconds',
        'EnvironmentRequestWait', 'EnvironmentRequestResend', 'EnvironmentRequestExpire', 'EnvironmentFrozenIdCapacity',
        'ChestRejectReason', 'ChestEnd', 'ChestEndFor', 'EnvironmentState', 'EnvironmentLedger', 'EnvironmentDue',
        'ClientEnvironmentRequest', 'FrozenEnvironmentId', 'ResolveEnvironmentTransaction'
    )
    Get-Members ($environment + 'Requests.cs') @(
        'SendEnvironmentRequest', 'ApplyEnvironmentRequest', 'ReplyEnvironmentTerminalState', 'EnvironmentIndexedTerminal',
        'IsObsoleteChestOpen', 'DispatchEnvironmentRequest', 'RefillEnvironmentSendTokens', 'RegisterEnvironmentRequest', 'SendEnvironmentAck',
        'TickEnvironmentSends', 'HandleEnvironmentAck', 'RecordKnownUnknownBreakable', 'IsTerminalEnvironmentRequest',
        'SuppressBreakableHit', 'BreakableInBackoff', 'TryStartBreakableSend', 'IsBreakableEnvironmentKind',
        'UnknownBreakableKey', 'BuildEnvironmentTrapRequestPacket',
        'ClassifyEnvironmentRequest', 'TickEnvironmentRequests', 'ClearPendingEnvironmentRequestsForObject',
        'TryDecodeMineCartSwitchDirection', 'TryDecodeInvisibleBridgeGeneration',
        'EnvironmentRequestAnswersWithoutWork', 'BuildEnvironmentRequestPacket', 'EnvironmentChestFuseLit',
        'EnvironmentChestFuseKilled', 'EnvironmentChestFuseExploded', 'EnvironmentChestMimicTransformed', 'IsChestFuseStatus'
    )
    Get-Members ($environment + 'IdentityIndex.cs') @(
        'EnvironmentId', 'ComputeEnvironmentId', 'TableId', 'FrozenEnvironmentIdOf', 'FreezeEnvironmentId', 'ChestLedgerEnd',
        'PruneFrozenEnvironmentIds', 'EnvironmentObjectStarted', 'SeedEnvironmentKindIndex',
        'NoteHostEnvironmentResolveFound', 'NoteHostEnvironmentResolveMiss',
        'FindEnvironmentObject', 'EnvironmentIndexRebuild', 'CollectEnvironmentSceneObjects', 'MergeStaticMinorBreakables',
        'MergeStaticMajorBreakables', 'SearchEnvironmentLists', 'IsLiveEnvironmentTarget', 'IndexEnvironmentObject'
    )
    Get-Members ($environment + 'ReplayViews.cs') @(
        'MinorBreakPrefix', 'MinorBreakPostfix', 'MajorDamagePostfix', 'BreakableObjectPrefix', 'BreakableObjectPostfix',
        'PublishBreakable', 'PublishEnvironmentState', 'BuildEnvironmentStatePacket', 'HandleEnvironmentState', 'TryReplayMajorHitPoints'
    )
    Get-Members (Join-Path $world 'EtgMultiplayerChestCarrySource.cs') @('EnvironmentChestCarried', 'FindChestCarrySource')
    Get-Members (Join-Path $PSScriptRoot 'EnvironmentTerminalReplayTests.cs') @(
        'RadialSlowInterfaceTrapAction', 'ReceiveRadialSlowVisualTrap',
        'RatTrapdoorWire', 'RatMazeWire', 'RatBossRoomWire', 'CompatCustomChestWire', 'CompatChestReconnectWire',
        'NpcBlocknerWire', 'BossRewardChestPacketSize', 'EnvironmentCursePot', 'MaxPeers', 'HandleRatTrapdoorState',
        'HandleRatMazeState', 'HandleRatBossRoomPacket', 'HandleCustomChestVisualState', 'HandleCompatChestReconnectSnapshot',
        'HandleNpcBlocknerState', 'HandleSellPitState', 'HandleCursePotState', 'HandlePressureDoorState',
        'HandleFireplaceState', 'HandleKickableState', 'HandleCrestDoorState', 'TryReplayDragunBridge', 'TryReplayChestFuse', 'IsFinite'
    ) 'EnvironmentTerminalReplayTests'
)
$wire = Get-Members (Join-Path $network 'EtgMultiplayerProtocol.cs') @('Magic','Revision') 'WireProtocol'
$writer = Get-Members (Join-Path $network 'EtgMultiplayerProjectileWire.cs') @('FloatBits','WriteUInt16','WriteUInt32','WriteSingle') 'ProjectileWire'
$domain = foreach ($file in @(
    ($environment + 'IdentityStormCore.cs'), ($environment + 'RefactorRules.cs'),
    (Join-Path $world 'EtgMultiplayerEnvTransactionCursor.cs'), (Join-Path $world 'EtgMultiplayerTrapAndFuseRules.cs'),
    (Join-Path $network 'EnvironmentWire.cs'),
    (Join-Path $root 'src/Gameplay/ItemsAndOther/Economy/EtgMultiplayerTransactionLedger.cs')
)) {
    [IO.File]::ReadAllText($file) -replace '(?m)^using [^\r\n]+;\r?\n?', ''
}

$harness = @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public IntVector2 ToIntVector2(VectorConversions conversion) { throw new NotSupportedException(); }
        public static Vector2 zero { get { return new Vector2(0f, 0f); } }
        public RoomHandler GetAbsoluteRoom() { return RoomHandler.ForgeRoom; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static implicit operator Vector2(Vector3 v) { return new Vector2(v.x, v.y); }
        public RoomHandler GetAbsoluteRoom() { return RoomHandler.ForgeRoom; }
    }
    public class Transform
    {
        public Vector3 position;
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : Component { return new T[0]; }
    }
    public class Object
    {
        public int destroys;
        public static void Destroy(Object target) { target.destroys++; }
        public string name = "ForgeProp";
        public int instanceId;
        public int GetInstanceID() { return instanceId; }
        public static T[] FindObjectsOfType<T>() where T : Component { return new T[0]; }
    }
    public class Component : Object
    {
        public Transform transform = new Transform();
        public bool enabled = true;
        public T GetComponent<T>() where T : class { return this as T; }
    }
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static float Min(float a, float b) { return Math.Min(a, b); }
        public static float Max(float a, float b) { return Math.Max(a, b); }
        public static float Pow(float a, float b) { return (float)Math.Pow(a, b); }
        public static float Clamp(float value, float min, float max) { return Min(Max(value, min), max); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static float Sqrt(float a) { return (float)Math.Sqrt(a); }
    }
}

namespace Dungeonator
{
    public sealed class RoomHandler
    {
        public static readonly RoomHandler ForgeRoom = new RoomHandler();
        public RoomHandler area { get { return this; } }
        public IntVector2 basePosition = new IntVector2 { x = 20, y = 30 };
        public Transform hierarchyParent = new Transform();
    }
    public sealed class DungeonData
    {
        public List<RoomHandler> rooms = new List<RoomHandler>();
        public bool CheckInBoundsAndValid(int x, int y) { throw new NotSupportedException(); }
        public Cell this[int x, int y] { get { throw new NotSupportedException(); } }
    }
    public sealed class Cell { public bool isOccupied; }
    public sealed class Dungeon { public DungeonData data = new DungeonData(); }
}

public sealed class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public Dungeon Dungeon = new Dungeon();
}
public enum VectorConversions { Floor }
public class SpeculativeRigidbody
{
    public object PrimaryPixelCollider;
    public Vector2 UnitBottomLeft, UnitTopRight;
}

public static class StaticReferenceManager
{
    public static List<MinorBreakable> AllMinorBreakables = new List<MinorBreakable>();
    public static List<MajorBreakable> AllMajorBreakables = new List<MajorBreakable>();
    public static List<Chest> AllChests = new List<Chest>();
}

public struct IntVector2
{
    public int x, y;
    public static IntVector2 Zero;
}
public class RewardPedestal : Component { }
public class PlayerController { }
public class tk2dSpriteAnimator { public void Play() { throw new NotSupportedException(); } }
public static class AkSoundEngine { public static void PostEvent(string name, object target) { } }
public class Chest : Component
{
    public enum SpecialChestIdentifier { NORMAL, SECRET_RAINBOW, RAT }
    public SpecialChestIdentifier ChestIdentifier;
    public string overrideOpenAnimName, openAnimName = "open";
    public bool IsOpen, IsBroken, IsTruthChest, IsSealed, pickedUp, personal;
    public MajorBreakable majorBreakable;
    public UnityEngine.Object gameObject = new UnityEngine.Object();
    public SpeculativeRigidbody specRigidbody;
    public bool IsMimic, retired;
    public int minimapRemovals;
    public tk2dSpriteAnimator[] SubAnimators;
    public void RevealSecretRainbow() { throw new NotSupportedException(); }
    public void DeregisterChestOnMinimap() { minimapRemovals++; }
    public void StartCoroutine(object action) { throw new NotSupportedException(); }
}
public class DraGunRoomPlaceable { }
public class ShrineChestResult { public byte prefab, lootKind, chestType, identifier; public ushort flags; public float x, y, z; }
static class BraveTime { public static float ScaledTimeSinceStartup, DeltaTime; }

// Unity callbacks are modeled at the native boundary. A rejected break cannot
// notify the group, while a successful one can trigger an adjacent member.
public sealed class MinorBreakable : Component
{
    public bool IsBroken, IsDecorativeOnly, refuse;
    public int breakCalls;
    public MinorBreakable groupPeer;
    public void Break()
    {
        if (IsBroken) return;
        breakCalls++;
        if (!refuse)
        {
            IsBroken = true;
            if (groupPeer != null) groupPeer.Break();
        }
        EtgMultiplayer.EtgMultiplayerPlugin.MinorBreakPostfix(this);
    }
}
public sealed class MajorBreakable : Component
{
    public bool IsDestroyed;
    public float HitPoints = 100;
    public void ApplyDamage(float amount, Vector2 direction, bool enemy, bool explosion, bool forced)
    {
        HitPoints -= amount;
        EtgMultiplayer.EtgMultiplayerPlugin.MajorDamagePostfix(this);
    }
}
public sealed class BreakableObject : Component
{
    public int breakCalls;
    public void Break() { breakCalls++; EtgMultiplayer.EtgMultiplayerPlugin.BreakableObjectPostfix(this); }
}
public sealed class FlippableCover : Component { }
public sealed class BasicTrapController : Component { }
public sealed class ForgeFlamePipeController : Component { public float TimeToSpew; }
public sealed class HangingObjectController : Component { }

$($domain -join "`n")

namespace EtgMultiplayer
{
    public struct PeerHandle { public int Value; public bool IsValid { get { return Value != 0; } } }
    static class WireProtocol { $($wire -join "`n") }
    static class ProjectileWire { $($writer -join "`n") }
    static class PressureDoorWire { public const byte EnvironmentKind = 8; }
    static class FireplaceWire { public const byte EnvironmentKind = 9; }
    static class KickableWire { public const byte EnvironmentKind = 10; }
    static class CrestDoorWire { public const byte EnvironmentKind = 11; }
    static class TorchWire { public const byte EnvironmentKind = 14; public static object Read(byte[] packet) { throw new NotSupportedException(); } }
    static class DemonFaceWaterWire { public const byte EnvironmentKind = 15; public static object Read(byte[] packet) { throw new NotSupportedException(); } }

    public partial class EtgMultiplayerPlugin
    {
        $($members -join "`n")
        const uint Magic = WireProtocol.Magic;
        const byte ProtocolRevision = WireProtocol.Revision;
        const byte EnvironmentSellPit = EnvironmentWire.SellPit, EnvironmentDragunBridge = 7, EnvironmentTruthChestUnsealed = 8;
        const byte BigShotgunEnvironmentKind = 18;
        internal sealed class PendingEnvironmentRequest
        {
            public PeerHandle source;
            public uint txn;
            public byte trapAck;
            public float receivedAt;
        }
        sealed class Attribution { public void Set(int slot, float time) { } }
        readonly Attribution environmentAttribution = new Attribution();
        static EtgMultiplayerPlugin Instance;
        bool TransportReady = true, HasManualPeer = true, sessionStarted = true, verboseLogs;

        internal sealed class WarmupStub { public bool RecordRebuild(byte kind) { return false; } }

        internal sealed class ReplayQueueStub
        {
            public int depth;
            public bool Replaying { get { return depth > 0; } }
            public void BeginEnvironmentReplay() { depth++; }
            public void EndEnvironmentReplay() { depth--; }
            public void RecordColumnRegression() { throw new NotSupportedException(); }
            public void RecordPacedSend() { }
        }

        internal sealed class EnvStateStub
        {
            public readonly EnvironmentLedger environmentStates = new EnvironmentLedger();
            public readonly EtgMultiplayerEnvTransactionCursor environmentRequestCursor = new EtgMultiplayerEnvTransactionCursor();
            public readonly Dictionary<int, FrozenEnvironmentId> environmentFrozenIdByInstance = new Dictionary<int, FrozenEnvironmentId>();
            public readonly Dictionary<int, int> chestFrozenIdByInstance = new Dictionary<int, int>();
            public readonly Dictionary<int, int> environmentTableIdByInstance = new Dictionary<int, int>();
            public readonly List<int> environmentFrozenIdKeyScratch = new List<int>();
            public readonly List<uint> environmentAnsweredScratch = new List<uint>();
            public readonly Dictionary<int, byte[]> pendingEnvironmentStates = new Dictionary<int, byte[]>();
            public readonly Dictionary<int, byte[]> pendingEnvironmentReplays = new Dictionary<int, byte[]>();
            public bool replayingEnvironment { get { return replayQueue.Replaying; } }
            public int environmentFrozenIdHits, environmentFrozenIdOverflows, environmentFrozenIdPruned, environmentIdIndexSeeded;
            public uint terminalAudience;
            public PendingEnvironmentRequest resolvingEnvironmentTrap;
            public int environmentAcksSent, environmentRequestsApplied;
            public readonly Dictionary<int, Component> environmentIndex = new Dictionary<int, Component>();
            public readonly Dictionary<int, float> environmentIndexMissingUntil = new Dictionary<int, float>();
            public readonly Dictionary<uint, ClientEnvironmentRequest> pendingEnvironmentRequests = new Dictionary<uint, ClientEnvironmentRequest>();
            public readonly List<byte[]> pendingEnvironmentSends = new List<byte[]>();
            public readonly Dictionary<long, float> clientKnownUnknownBreakables = new Dictionary<long, float>();
            public readonly HashSet<int> pendingUnlockedChestOpens = new HashSet<int>();
            public readonly Dictionary<int, int> chestIdAliases = new Dictionary<int, int>();
            public readonly Dictionary<int, Vector2> confirmedChestOpenPositions = new Dictionary<int, Vector2>();
            public readonly HashSet<int> completedMimicChestSources = new HashSet<int>();
            public int environmentRequestDuplicates, environmentRequestsStale;
            public readonly List<MinorBreakable> minorList = new List<MinorBreakable>();
            public readonly List<MajorBreakable> majorList = new List<MajorBreakable>();
            public readonly List<BreakableObject> breakableList = new List<BreakableObject>();
            public readonly List<FlippableCover> tableList = new List<FlippableCover>();
            public readonly HashSet<Component> environmentSceneObjects = new HashSet<Component>();
            public readonly HashSet<int> environmentFrozenIdLiveScratch = new HashSet<int>();
            public readonly bool[] environmentKindWarm = new bool[8];
            public readonly float[] environmentKindNextRebuildAt = new float[8];
            public readonly WarmupStub warmup = new WarmupStub();
            public readonly ReplayQueueStub replayQueue = new ReplayQueueStub();
            public float environmentSendTokens = EnvironmentSendBurst;
            public float environmentSendTokenAt;
            public long environmentIndexHits, environmentIndexMisses, environmentIndexStale, environmentIndexRebuilds, environmentIndexScans;
            public long environmentListWalkItems, environmentNoWorkMissingCache;
            public long environmentRequestAcks, environmentRequestUnknown, environmentRequestExpired, environmentRequestRetries;
            public long environmentUnknownReplies, environmentTerminalReplies, environmentResolveBusyReplies;
            public byte environmentResolveSource;
            public int environmentResolveListLive, environmentResolveNearestX1000;
            public bool environmentResolveIndexStale, environmentResolveCacheExpired;
        }

        readonly EnvStateStub environmentState = new EnvStateStub();
        bool IsClient;
        byte mySlot = 1;
        PeerHandle manualPeer = new PeerHandle { Value = 1 };
        bool allowScanBudget = true;

        readonly List<byte[]> sentPackets = new List<byte[]>();
        readonly List<byte[]> broadcasts = new List<byte[]>();
        readonly List<string> logs = new List<string>();
        readonly List<string> throttledLogs = new List<string>();

        bool EnvironmentSceneReady() { return true; }
        bool EnvironmentScanAllowed() { return allowScanBudget; }
        void ProfileLookup() { }
        void ProfileRetry() { }
        void LogBoth(string msg) { logs.Add(msg); }
        string RoomName(RoomHandler room) { return "FixtureRoom"; }
        void EnvironmentLogThrottled(string channel, string msg) { throttledLogs.Add(channel + ":" + msg); }
        bool IsChestCarrySourceTerminal(int id) { return false; }
        bool IsExcludedMajorBreakable(MajorBreakable m) { return false; }
        static bool IsNpcPersonalReward(Component target) { return target is Chest && ((Chest)target).personal; }
        static int KickableEnvironmentId(Component target) { return 0; }
        bool IsExcludedMajorEnvironmentView(Component target) { return false; }
        bool IsReplicaOrConvertedPedestal(RewardPedestal target) { return false; }
        void CaptureKickableBreak(MinorBreakable target) { }
        void DropCursePotState(MinorBreakable target) { }
        void DumpEnvironmentIds(bool skipped) { }
        void LogEnvironmentResolveMiss(int id, byte kind, Vector2 pos) { }
        void BroadcastWorldPacket(byte[] packet) { broadcasts.Add(packet); }
        void SendSellPitSnapshot(EnvironmentState state, byte[] packet) { throw new NotSupportedException(); }
        byte ApplyEnvironmentFlipRequest(byte[] packet, int id, int slot, uint txn, PeerHandle source) { throw new NotSupportedException(); }
        ChestRejectReason chestRejection;
        byte OpenChestForClient(int id, Vector2 pos, bool paid, int slot, uint txn, PeerHandle source, out int resolvedId,
            out ChestRejectReason reason)
        {
            if (chestRejection != ChestRejectReason.None)
            {
                resolvedId = id;
                reason = chestRejection;
                return reason == ChestRejectReason.NotFound ? EnvironmentAckBusy : EnvironmentAckTerminal;
            }
            Chest target = ResolveAuthoritativeChest(id, pos, out resolvedId, out reason);
            if (target == null) return EnvironmentAckBusy;
            if (target.IsSealed)
            {
                reason = ChestRejectReason.Sealed;
                return EnvironmentAckTerminal;
            }
            if (target.IsMimic)
            {
                var state = new EnvironmentState { id = resolvedId, kind = EnvironmentChest, revision = 1,
                    position = target.transform.position, destroyed = true };
                environmentState.environmentStates[resolvedId] = state;
                PublishEnvironmentState(state, EnvironmentChestMimicTransformed);
                return EnvironmentAckApplied;
            }
            target.IsOpen = true;
            ChestOpenPostfix(target, null);
            return EnvironmentAckApplied;
        }
        uint? escrowedChestTxn;
        bool HasChestKeyEscrow(uint txn) { return escrowedChestTxn == txn; }
        bool BossRewardChestSpawning(Chest chest) { return false; }
        ChestEnd CurrentChestEnd(Chest chest, int id) { return ChestLedgerEnd(id, EnvironmentChest); }
        bool TryReplayBossRewardChestBirth(int id) { return true; }
        Chest FindTruthChest(int id) { return null; }
        void NotifyCustomChestOpenChanged(int id, bool opened) { }
        void NotifyCompatChestReconnectOpenChanged(int id, bool opened) { }
        void StopChestIdle(Chest chest) { }
        void ApplyTruthChestUnseal(Chest chest) { throw new NotSupportedException(); }
        object RunChestExchange(Chest chest, bool open) { throw new NotSupportedException(); }
        bool TryApplyCustomChestOpenVisual(int id, Chest chest, out string clip) { clip = null; return false; }
        sealed class CoopView { public object routine; }
        CoopView ChangeCoopChest(Chest chest, bool coop) { return new CoopView(); }
        bool TrackChestEnd(Chest chest, ChestEnd end, string clip, bool first)
        {
            if (end == ChestEnd.Retired)
            {
                chest.retired = true;
                return true;
            }
            Check(end == ChestEnd.Opened && clip == "open", "replay requested ordinary chest open");
            chest.IsOpen = true;
            return true;
        }
        bool ReplayRetiredChestCarry(int id, Vector2 pos) { throw new NotSupportedException(); }
        bool TrySpawnFoldingTable(EnvironmentState state) { throw new NotSupportedException(); }
        bool ReadFoldingTableSource(EnvironmentState state, int source) { throw new NotSupportedException(); }
        void HandleTorchState(object state) { throw new NotSupportedException(); }
        void HandleDemonFaceWaterState(object state) { throw new NotSupportedException(); }
        bool ClientRecoveryEnvironmentHeld() { return false; }
        bool deferNativeReplay;
        bool EnvironmentReplayAllowed() { return !deferNativeReplay; }
        void EnvironmentReplayEpisodeClear(int id) { }
        void ClearPendingEnvironmentReplay(int id) { }
        void ConfirmEnvironmentApplied(byte[] packet) { }
        int missingPipeId;
        void DeferEnvironmentReplay(int id, byte[] packet, bool readyForUpdate = false)
        {
            if (!deferNativeReplay && (id != missingPipeId || missingPipeId == 0)) throw new Exception("unexpected deferral");
            environmentState.pendingEnvironmentReplays[id] = packet;
        }
        bool TryReplayEnvironmentState(byte[] packet, Component target = null, bool indexedOnly = false)
        {
            if (missingPipeId != 0 && BitConverter.ToInt32(packet, 8) == missingPipeId) return false;
            if (packet[24] != EnvironmentBroken) throw new Exception("unexpected terminal state");
            if (packet[25] == EnvironmentMinor) ((MinorBreakable)target).Break();
            else if (packet[25] == EnvironmentObject) ((BreakableObject)target).Break();
            else throw new NotSupportedException();
            return true;
        }
        void SendWorldPacket(byte[] packet, PeerHandle peer) { sentPackets.Add((byte[])packet.Clone()); }
        bool TrySendQueuedEnvironmentRequest(byte[] packet) { SendWorldPacket(packet, manualPeer); return true; }
        void CancelUnsentChestKeys(float now) { }
        void ApplyModuleRevisionAck(ClientEnvironmentRequest pending, byte[] ack) { }
        void ApplyChestAcquisition(byte[] packet, uint txn) { }
        void HandleChestPreviewAck(byte[] packet, uint txn) { throw new InvalidOperationException("unexpected chest preview"); }
        void SettleChestKey(uint txn, byte status) { }
        void LogChestDiagThrottled(string tag, string msg) { }
        void CompleteBigShotgun(uint txn, byte status) { }
        bool IsNpcPersonalVariantPacket(byte[] packet) { return false; }
        void CompleteNpcPersonalVariant(uint txn, byte status) { }
        void ReplayRejectedModuleTrigger(ClientEnvironmentRequest pending) { }
        void ClearPredictedCheeseEat(byte[] packet, int id) { }

        static int checks;
        static void Check(bool condition, string label)
        {
            if (!condition) throw new Exception("FAIL: " + label);
            checks++;
        }

        static int nextInstance;
        static T Prop<T>(float x) where T : Component, new()
        {
            var target = new T { instanceId = ++nextInstance, name = "Fixture_" + typeof(T).Name };
            target.transform.position = new Vector3(x, 35f, 0f);
            return target;
        }

        int Register(Component target, byte kind)
        {
            Instance = this;
            // Complete the empty scene's cold scan before delivering a dynamic Start.
            if (!environmentState.environmentKindWarm[kind]) EnvironmentIndexRebuild(kind, 0f);
            EnvironmentObjectStarted(target);
            EnvironmentIndexRebuild(kind, 0f);
            return EnvironmentId(kind, target);
        }

        byte[] Request(Component prop, byte kind = EnvironmentMinor, float damage = 100000f, bool force = false)
        {
            Instance = this;
            int before = sentPackets.Count;
            if (kind == EnvironmentMinor)
            {
                if (MinorBreakPrefix((MinorBreakable)prop)) throw new Exception("client permitted native break");
            }
            else if (kind == EnvironmentObject)
            {
                if (BreakableObjectPrefix((BreakableObject)prop)) throw new Exception("client permitted native break");
            }
            else SendEnvironmentRequest(prop, kind, damage, Vector2.zero, false, false, force);
            return sentPackets.Count == before ? null : sentPackets[before];
        }

        byte[] Process(byte[] request, byte expected)
        {
            Instance = this;
            int id = BitConverter.ToInt32(request, 8);
            uint txn = BitConverter.ToUInt32(request, 12);
            int before = sentPackets.Count;
            if (EnvironmentRequestAnswersWithoutWork(id, request[25])) ReplyEnvironmentTerminalState(id, txn, manualPeer);
            else ApplyEnvironmentRequest(request, request[5], txn, manualPeer);
            byte[] ack = sentPackets[before];
            Check(ack[4] == MsgEnvironmentAck && ack[6] == expected && BitConverter.ToUInt32(ack, 8) == txn
                && BitConverter.ToInt32(ack, 12) == id, "host ACK status and transaction " + txn + " expected " + expected);
            return ack;
        }

        void Receive(byte[] packet)
        {
            Instance = this;
            if (packet[4] == MsgEnvironmentAck) HandleEnvironmentAck(packet);
            else if (packet[4] == MsgEnvironmentState) HandleEnvironmentState(packet);
            else throw new Exception("unexpected packet");
        }

        static void MissingAndLateDiscovery()
        {
            Time.unscaledTime = 10f;
            var client = new EtgMultiplayerPlugin { IsClient = true };
            var host = new EtgMultiplayerPlugin();
            var prop = Prop<MinorBreakable>(24f);
            var neighbor = Prop<MinorBreakable>(24.0625f);
            int id = client.Register(prop, EnvironmentMinor);
            int otherId = host.Register(neighbor, EnvironmentMinor);
            Check(id != otherId, "one pixel separates otherwise identical props");
            prop.transform.position.x += 0.5f;
            Check(ComputeEnvironmentId(EnvironmentMinor, prop) != id && client.Register(prop, EnvironmentMinor) == id,
                "rebuilding after drift retains the original frozen identity");
            byte[] first = client.Request(prop);
            Check(BitConverter.ToInt32(first, 8) == id && first[24] == EnvironmentDamaged && BitConverter.ToSingle(first, 16) == 24.5f,
                "native client prefix sends the frozen identity with the current position");
            for (int i = 0; i < 30; i++) client.Request(prop);
            Check(client.sentPackets.Count == 1 && client.environmentState.pendingEnvironmentRequests.Count == 1
                && client.environmentState.pendingEnvironmentSends.Count == 0
                && client.environmentState.environmentRequestCursor.Current == 1, "continuous contact consumes only one transaction");
            client.Receive(host.Process(first, EnvironmentAckBusy));
            Time.unscaledTime += 0.6f;
            client.TickEnvironmentRequests();
            client.Receive(host.Process(client.sentPackets[1], EnvironmentAckBusy));
            Time.unscaledTime += 1.2f;
            client.TickEnvironmentRequests();
            byte[] rejected = host.Process(client.sentPackets[2], EnvironmentAckUnknown);
            client.Receive(rejected);
            client.Receive(rejected);
            Check(client.environmentState.environmentRequestUnknown == 1 && client.environmentState.pendingEnvironmentRequests.Count == 0,
                "only the pending transaction consumes an Unknown ACK");
            long walks = host.environmentState.environmentListWalkItems;
            host.Process(first, EnvironmentAckUnknown);
            Check(walks == host.environmentState.environmentListWalkItems && host.environmentState.environmentNoWorkMissingCache > 0,
                "recent confirmed misses avoid repeated list walks");
            Check(host.logs.Exists(line => line.Contains("ENV-HOST-MISSING-CONFIRMED id=" + id)), "host reports the confirmed miss");
            Check(client.logs.Exists(line => line.Contains("id=" + id + " kind=1 txn=" + BitConverter.ToUInt32(first, 12))
                && line.Contains("name=" + prop.name + " room=FixtureRoom") && line.Contains("pos=(24") && line.Contains("reason=host-unknown")),
                "first failure carries the available instance, position and transaction");
            for (int i = 0; i < 120; i++)
            {
                Time.unscaledTime += 0.1f;
                if (client.Request(prop) != null) throw new Exception("Unknown cooldown bypassed");
            }
            Check(!neighbor.IsBroken && prop.breakCalls == 0, "no nearest replacement or speculative client break");
            var late = Prop<MinorBreakable>(24f);
            StaticReferenceManager.AllMinorBreakables.Add(late);
            Time.unscaledTime += 4f;
            byte[] next = client.Request(prop);
            Check(next != null && BitConverter.ToUInt32(next, 12) != BitConverter.ToUInt32(first, 12), "finite re-probe starts a new transaction");
            client.Receive(host.Process(next, EnvironmentAckApplied));
            Check(late.IsBroken && !neighbor.IsBroken && !prop.IsBroken && host.broadcasts.Count == 1,
                "host rediscovers the exact static target and publishes, ACK alone leaves client intact");
            client.Receive(host.broadcasts[0]);
            client.Receive(host.broadcasts[0]);
            Check(prop.breakCalls == 1 && client.Request(prop) == null && host.broadcasts[0][24] == EnvironmentBroken,
                "only the authoritative Broken broadcast applies the terminal transition once");
            StaticReferenceManager.AllMinorBreakables.Clear();
        }

        static void RecoveryAndRefusal()
        {
            Time.unscaledTime = 100f;
            var client = new EtgMultiplayerPlugin { IsClient = true };
            var host = new EtgMultiplayerPlugin { allowScanBudget = false };
            var prop = Prop<MinorBreakable>(30f);
            prop.IsDecorativeOnly = true;
            var other = prop.groupPeer = Prop<MinorBreakable>(30.125f);
            int id = client.Register(prop, EnvironmentMinor);
            client.Register(other, EnvironmentMinor);
            byte[] first = client.Request(prop);
            client.Receive(host.Process(first, EnvironmentAckBusy));
            Time.unscaledTime += 1.8f;
            client.Receive(host.Process(first, EnvironmentAckBusy));
            Check(host.environmentIdentityStorm.HostTrackedCount == 0, "blocked scans cannot confirm a miss");
            host.allowScanBudget = true;
            client.Receive(host.Process(first, EnvironmentAckBusy));
            var found = Prop<MinorBreakable>(30f);
            found.refuse = true;
            StaticReferenceManager.AllMinorBreakables.Add(found);
            Time.unscaledTime += 1.1f;
            client.Receive(host.Process(first, EnvironmentAckUnknown));
            Check(found.breakCalls == 1 && !found.IsBroken && host.broadcasts.Count == 0,
                "late static target resolves during grace, native refusal produces Unknown without Broken");
            Time.unscaledTime += 16f;
            client.Receive(host.Process(client.Request(prop), EnvironmentAckUnknown));
            Check(found.breakCalls == 2 && prop.breakCalls == 0 && other.breakCalls == 0 && client.Request(prop) == null,
                "repeated host refusals do not trigger a client break or a group chain");
            Check(client.logs.FindAll(line => line.Contains("ENV-REQUEST-FAILED id=" + id)).Count == 1,
                "bounded first-failure detail while rejection counters remain live");
            found.refuse = false;
            Time.unscaledTime += 16f;
            client.Receive(host.Process(client.Request(prop), EnvironmentAckApplied));
            client.Receive(host.broadcasts[0]);
            Check(prop.breakCalls == 1 && other.breakCalls == 1, "positive group control fires only after authorized publication");
            StaticReferenceManager.AllMinorBreakables.Clear();
        }

        static void InterleavedTimeouts()
        {
            Time.unscaledTime = 200f;
            var client = new EtgMultiplayerPlugin { IsClient = true };
            var host = new EtgMultiplayerPlugin();
            var prop = Prop<MinorBreakable>(32f);
            int id = client.Register(prop, EnvironmentMinor);
            int trapId = EnvironmentId(EnvironmentTrap, Prop<BasicTrapController>(33f));
            uint trap = client.ResolveEnvironmentTransaction();
            client.DispatchEnvironmentRequest(client.BuildEnvironmentTrapRequestPacket(trapId, Vector2.zero, trap), trapId, trap);
            byte[] first = client.Request(prop);
            uint txn = BitConverter.ToUInt32(first, 12);
            host.SendEnvironmentAck(client.manualPeer, EnvironmentAckUnknown, trap, trapId, 0f);
            client.Receive(host.sentPackets[0]);
            host.SendEnvironmentAck(client.manualPeer, EnvironmentAckUnknown, txn, trapId, 0f);
            client.Receive(host.sentPackets[1]);
            Check(client.environmentState.pendingEnvironmentRequests.ContainsKey(txn)
                && client.environmentState.environmentRequestUnknown == 1, "trap Unknown and wrong target ACK cannot settle a breakable");
            Time.unscaledTime += 5.1f;
            client.TickEnvironmentRequests();
            Check(client.logs.Exists(line => line.Contains("id=" + id) && line.Contains("txn=" + txn) && line.Contains("reason=expired"))
                && client.Request(prop) == null, "expiry keeps its own reason and short backoff");
            Time.unscaledTime += 4.1f;
            byte[] second = client.Request(prop);
            host.SendEnvironmentAck(client.manualPeer, EnvironmentAckUnknown, txn, id, 0f);
            client.Receive(host.sentPackets[2]);
            Check(second != null && client.environmentState.pendingEnvironmentRequests.ContainsKey(BitConverter.ToUInt32(second, 12)),
                "late Unknown for an expired transaction cannot close its successor");
            Time.unscaledTime += 5.1f;
            client.TickEnvironmentRequests();
            Check(client.environmentState.environmentRequestExpired == 2 && client.environmentState.environmentRequestUnknown == 1
                && prop.breakCalls == 0 && client.Request(prop) == null, "two expirations remain transport failures");
            Time.unscaledTime += 4.1f;
            byte[] third = client.Request(prop);
            Check(third != null, "two timeouts recover without a synthetic Minor Alive");
            client.Receive(host.Process(third, EnvironmentAckBusy));
            var match = Prop<MinorBreakable>(32f);
            StaticReferenceManager.AllMinorBreakables.Add(match);
            Time.unscaledTime += 1.1f;
            client.TickEnvironmentRequests();
            byte[] retry = client.sentPackets[client.sentPackets.Count - 1];
            byte[] ack = host.Process(retry, EnvironmentAckApplied);
            Check(match.IsBroken && BitConverter.ToUInt32(retry, 12) == BitConverter.ToUInt32(third, 12),
                "a late static spawn resolves within the same transaction's grace period");
            client.Receive(host.broadcasts[0]);
            client.Receive(ack);
            Check(prop.breakCalls == 1 && client.environmentState.pendingEnvironmentRequests.Count == 0,
                "Broken can arrive before ACK and settle the retry");
            StaticReferenceManager.AllMinorBreakables.Clear();
        }

        static void MajorSnapshots()
        {
            Time.unscaledTime = 300f;
            var client = new EtgMultiplayerPlugin { IsClient = true };
            var host = new EtgMultiplayerPlugin();
            var prop = Prop<MajorBreakable>(35f);
            var match = Prop<MajorBreakable>(35f);
            int id = client.Register(prop, EnvironmentMajor);
            StaticReferenceManager.AllMajorBreakables.Add(match);
            byte[] one = client.Request(prop, EnvironmentMajor, 5f);
            byte[] two = client.Request(prop, EnvironmentMajor, 10f);
            Check(one != null && two != null && client.environmentState.pendingEnvironmentRequests.Count == 2,
                "distinct partial Major damage requests remain independent");
            byte[] ack = host.Process(one, EnvironmentAckApplied);
            client.Receive(host.broadcasts[0]);
            Check(host.broadcasts[0][24] == EnvironmentAlive && prop.HitPoints == 95f
                && client.environmentState.pendingEnvironmentRequests.Count == 2, "Major HP publication cannot settle damage requests");
            client.Receive(ack);
            host.SendEnvironmentAck(client.manualPeer, EnvironmentAckUnknown, BitConverter.ToUInt32(two, 12), id, 0f);
            client.Receive(host.sentPackets[1]);
            Check(client.Request(prop, EnvironmentMajor, 10f) == null, "cached Alive cannot lift a new cooldown");
            client.Receive(host.broadcasts[0]);
            Check(client.Request(prop, EnvironmentMajor, 10f) == null, "retransmitting the old Alive cannot lift cooldown");
            Instance = host;
            match.ApplyDamage(2f, Vector2.zero, false, false, false);
            client.Receive(host.broadcasts[1]);
            Check(prop.HitPoints == 93f && client.Request(prop, EnvironmentMajor, 10f) != null,
                "new host damage publishes a newer Alive and restores delivery immediately");
            Time.unscaledTime += 6f;
            client.TickEnvironmentRequests();
            client.Receive(host.broadcasts[0]);
            Check(client.Request(prop, EnvironmentMajor, 10f) == null && prop.HitPoints == 93f,
                "older reordered state cannot bypass timeout cooldown");
            Time.unscaledTime += 4.1f;
            Check(client.Request(prop, EnvironmentMajor, 100000f, true) != null
                && client.Request(prop, EnvironmentMajor, 100000f, true) == null, "forced terminal Major requests coalesce");
            StaticReferenceManager.AllMajorBreakables.Clear();
        }

        static void MissingMajorUnderContinuousDamage()
        {
            Time.unscaledTime = 350f;
            var client = new EtgMultiplayerPlugin { IsClient = true };
            var host = new EtgMultiplayerPlugin();
            var prop = Prop<MajorBreakable>(37f);
            int id = client.Register(prop, EnvironmentMajor);
            int delivered = 0;
            for (int tick = 0; tick < 80; tick++)
            {
                Time.unscaledTime += 0.25f;
                Instance = host;
                EnvironmentObjectStarted(Prop<MinorBreakable>(50f + tick));
                for (int hit = 0; hit < 60; hit++) client.Request(prop, EnvironmentMajor, 2f);
                client.TickEnvironmentRequests();
                Check(client.environmentState.pendingEnvironmentSends.Count < PendingEnvironmentSendsCapacity,
                    "one unresolved Major leaves room for unrelated actions");
                while (delivered < client.sentPackets.Count)
                {
                    byte[] request = client.sentPackets[delivered++];
                    Instance = host;
                    host.ApplyEnvironmentRequest(request, request[5], BitConverter.ToUInt32(request, 12), host.manualPeer);
                    client.Receive(host.sentPackets[delivered - 1]);
                }
            }
            Check(client.environmentState.environmentRequestUnknown > 0 && host.environmentIdentityStorm.HostMissConfirmed(id)
                && client.environmentState.environmentRequestExpired == 0, "retries reach a real host rejection after a warm miss");
            uint used = client.environmentState.environmentRequestCursor.Current;
            Check(used <= 2 * EnvironmentSendBurst && delivered <= 10 * EnvironmentSendBurst
                && client.environmentState.pendingEnvironmentRequests.Count == 0 && client.environmentState.pendingEnvironmentSends.Count == 0,
                "repeated partial hits stay bounded across cooldown and re-probe");
            Check(prop.HitPoints == 100f && host.broadcasts.Count == 0, "no client damage or false terminal publication");
            byte[] neighbor = client.Request(Prop<MinorBreakable>(38f));
            Check(neighbor != null && BitConverter.ToUInt32(neighbor, 12) == used + 1,
                "suppressed hits do not displace other actions from the host transaction window");
            var match = Prop<MajorBreakable>(37f);
            host.Register(match, EnvironmentMajor);
            Time.unscaledTime += 16f;
            client.Receive(host.Process(client.Request(prop, EnvironmentMajor, 7f), EnvironmentAckApplied));
            client.Receive(host.broadcasts[0]);
            Check(match.HitPoints == 93f && prop.HitPoints == 93f && !host.environmentIdentityStorm.HostMissConfirmed(id),
                "late Major resolves and only host damage reaches the client");
        }

        static void DeferredMajorHits()
        {
            Time.unscaledTime = 380f;
            var client = new EtgMultiplayerPlugin { IsClient = true };
            var host = new EtgMultiplayerPlugin();
            var prop = Prop<MajorBreakable>(40f);
            var match = Prop<MajorBreakable>(40f);
            client.Register(prop, EnvironmentMajor);
            host.Register(match, EnvironmentMajor);
            for (int i = 0; i < 6; i++)
            {
                Instance = client;
                client.SendEnvironmentRequest(prop, EnvironmentMajor, i + 1f, new Vector2(i, -i), false, true);
                Time.unscaledTime += 0.06f;
            }
            Check(client.sentPackets.Count == 4 && client.environmentState.pendingEnvironmentSends.Count == 2,
                "unanswered Major hits pace independently of token refill");
            for (int i = 0; i < 6; i++)
            {
                byte[] request = client.sentPackets[i];
                Check(BitConverter.ToSingle(request, 28) == i + 1f && BitConverter.ToSingle(request, 32) == i
                    && request[27] == 2 && BitConverter.ToUInt32(request, 12) == i + 1,
                    "each ordinary hit keeps damage, direction, flags and its own transaction");
                client.Receive(host.Process(request, EnvironmentAckApplied));
                client.Receive(host.broadcasts[i]);
                if (i == 3) client.TickEnvironmentRequests();
            }
            Check(match.HitPoints == 79f && prop.HitPoints == 79f && client.environmentState.pendingEnvironmentRequests.Count == 0,
                "all six hits apply and converge in order");
        }

        static void QueuedObjectAndStart()
        {
            Time.unscaledTime = 400f;
            var client = new EtgMultiplayerPlugin { IsClient = true };
            var host = new EtgMultiplayerPlugin();
            var prop = Prop<BreakableObject>(38f);
            int id = client.Register(prop, EnvironmentObject);
            client.environmentState.environmentSendTokens = 0;
            client.Request(prop, EnvironmentObject);
            client.Request(prop, EnvironmentObject);
            Check(client.environmentState.pendingEnvironmentSends.Count == 1 && client.sentPackets.Count == 0,
                "only one queued Object break consumes the send budget");
            Time.unscaledTime += 0.2f;
            client.TickEnvironmentRequests();
            client.Receive(host.Process(client.sentPackets[0], EnvironmentAckBusy));
            Time.unscaledTime += 2f;
            client.TickEnvironmentRequests();
            client.Receive(host.Process(client.sentPackets[1], EnvironmentAckUnknown));
            var match = Prop<BreakableObject>(38f);
            Instance = host;
            EnvironmentObjectStarted(match);
            Check(host.FindEnvironmentObject(id, EnvironmentObject, match.transform.position, EnvironmentSourceHostRequest) == match,
                "production Start makes a late object discoverable even during a cached miss");
            Time.unscaledTime += 16f;
            client.Receive(host.Process(client.Request(prop, EnvironmentObject), EnvironmentAckApplied));
            client.Receive(host.broadcasts[0]);
            Check(prop.breakCalls == 1 && host.broadcasts[0][24] == EnvironmentBroken,
                "Object retries reach Broken without requiring an Alive publication");
            host.ResetEnvironmentIdentityStorm();
            client.ResetEnvironmentIdentityStorm();
            Check(host.environmentIdentityStorm.HostTrackedCount == 0 && client.environmentIdentityStorm.TryConsumeClientFailureLog(
                UnknownBreakableKey(EnvironmentObject, id)), "floor reset clears tracking and first-failure diagnostics");
        }

        sealed class RequestPeer
        {
            public PeerHandle handle;
            public readonly EnvironmentTransactionLedger environmentLedger = new EnvironmentTransactionLedger();
        }

        void ReceiveDuplicate(byte[] packet, RequestPeer connection)
        {
            Instance = this;
            int id = BitConverter.ToInt32(packet, 8);
            uint txn = BitConverter.ToUInt32(packet, 12);
            byte status = packet[24], kind = packet[25];
            $duplicate
            throw new Exception("executed transaction admitted again");
        }

        void CheckDuplicateWithoutAlias(byte[] original, byte status, byte kind, byte result)
        {
            byte[] packet = (byte[])original.Clone();
            packet[24] = status;
            packet[25] = kind;
            uint txn = BitConverter.ToUInt32(packet, 12);
            var peer = new RequestPeer { handle = manualPeer };
            peer.environmentLedger.Admit(txn, result);
            int before = sentPackets.Count;
            ReceiveDuplicate(packet, peer);
            byte[] reply = sentPackets[before];
            Check(reply[6] == result && BitConverter.ToInt32(reply, 21) == 0 && broadcasts.Count == 1,
                "duplicate without chest alias: status=" + status + " kind=" + kind + " result=" + result);
        }

        static void MissingChestWithNeighbor()
        {
            bool passed = true;
            foreach (byte status in new byte[] { EnvironmentChestMimicTransformed, EnvironmentChestFuseExploded,
                EnvironmentBroken, EnvironmentOpened, EnvironmentChestFuseKilled })
            {
                var client = new EtgMultiplayerPlugin { IsClient = true };
                var host = new EtgMultiplayerPlugin();
                var original = Prop<Chest>(42f);
                var neighbor = Prop<Chest>(43f);
                byte[] request = client.Request(original, EnvironmentChest, 1f);
                int id = BitConverter.ToInt32(request, 8);
                uint txn = BitConverter.ToUInt32(request, 12);
                Instance = host;
                var state = new EnvironmentState { id = id, kind = EnvironmentChest, revision = 7,
                    position = original.transform.position, destroyed = status != EnvironmentOpened && status != EnvironmentChestFuseKilled };
                host.environmentState.environmentStates[id] = state;
                host.PublishEnvironmentState(state, status);
                StaticReferenceManager.AllChests.Add(neighbor);
                byte result = host.ApplyEnvironmentRequest(request, request[5], txn, host.manualPeer);
                byte[] ack = host.sentPackets[0];
                byte[] reply = host.broadcasts[1];
                Console.WriteLine("Missing chest: status={0}, ack={1}, neighbor={2}, broadcast={3}, alias={4}",
                    status, result, neighbor.IsOpen, reply[24], host.ResolveChestIdAlias(id) != id);
                Check(host.sentPackets.Count == 1 && host.broadcasts.Count == 2 && ack[6] == result
                    && BitConverter.ToUInt32(ack, 8) == txn && BitConverter.ToInt32(ack, 12) == id,
                    "one answer for the original chest transaction");
                if (status == EnvironmentChestFuseKilled)
                    Check(result == EnvironmentAckApplied && neighbor.IsOpen, "nonterminal fuse allows unique neighbor");
                else
                {
                    passed &= result == EnvironmentAckTerminal && !neighbor.IsOpen && host.ResolveChestIdAlias(id) == id
                        && reply[24] == status && BitConverter.ToInt32(reply, 8) == id && BitConverter.ToUInt32(reply, 12) == 7;
                    if (!neighbor.IsOpen)
                    {
                        host.Process(client.Request(neighbor, EnvironmentChest, 1f), EnvironmentAckApplied);
                        Check(neighbor.IsOpen, "neighbor opens for its own request");
                    }
                }
                StaticReferenceManager.AllChests.Clear();
            }
            Check(passed, "late chest request repeats terminal without adopting neighbor");
        }

        static void RejectedChestNeighbor()
        {
            var client = new EtgMultiplayerPlugin { IsClient = true };
            var host = new EtgMultiplayerPlugin();
            var original = Prop<Chest>(42f);
            var neighbor = Prop<Chest>(43f);
            neighbor.IsSealed = true;
            var all = StaticReferenceManager.AllChests;
            all.Add(neighbor);
            byte[] first = client.Request(original, EnvironmentChest, 1f);
            int id = BitConverter.ToInt32(first, 8);
            byte[] rejected = host.Process(first, EnvironmentAckTerminal);
            Check(rejected[20] == (byte)ChestRejectReason.Sealed && !neighbor.IsOpen && host.broadcasts.Count == 0
                && BitConverter.ToInt32(rejected, 21) == EnvironmentId(EnvironmentChest, neighbor),
                "sealed neighbor rejects without opening or publishing");
            client.Receive(rejected);

            all.Add(original);
            neighbor.IsSealed = false;
            byte[] second = client.Request(original, EnvironmentChest, 1f);
            Check(BitConverter.ToInt32(second, 8) == id && BitConverter.ToUInt32(first, 12) != BitConverter.ToUInt32(second, 12),
                "fresh transaction requests the same chest");
            byte[] applied = host.Process(second, EnvironmentAckApplied);
            int resolved = BitConverter.ToInt32(applied, 21);
            Console.WriteLine("Rejected neighbor: id={0}, resolved={1}, exact={2}, neighbor={3}, broadcasts={4}",
                id, resolved, original.IsOpen, neighbor.IsOpen, host.broadcasts.Count);
            Check(original.IsOpen && !neighbor.IsOpen && resolved == id && host.broadcasts.Count == 1
                && BitConverter.ToInt32(host.broadcasts[0], 8) == id && host.broadcasts[0][24] == EnvironmentOpened,
                "rejected neighbor cannot redirect the next exact open");
            all.Clear();
        }

        static void IndependentChestOpenAfterRejection()
        {
            var client = new EtgMultiplayerPlugin { IsClient = true, deferNativeReplay = true };
            var host = new EtgMultiplayerPlugin();
            var original = Prop<Chest>(42f);
            var remote = Prop<Chest>(43f);
            var all = StaticReferenceManager.AllChests;
            remote.IsSealed = true;
            all.Add(remote);
            byte[] request = client.Request(original, EnvironmentChest, 1f);
            byte[] rejected = host.Process(request, EnvironmentAckTerminal);
            int id = EnvironmentId(EnvironmentChest, remote);
            Check(rejected[20] == (byte)ChestRejectReason.Sealed && BitConverter.ToInt32(rejected, 21) == id
                && id != BitConverter.ToInt32(request, 8) && host.broadcasts.Count == 0,
                "host declined a different chest without publishing");
            client.Receive(rejected);

            Instance = host;
            remote.IsSealed = false;
            remote.IsOpen = true;
            ChestOpenPostfix(remote, null);
            var exact = Prop<Chest>(43f);
            all.Clear();
            all.Add(original);
            all.Add(exact);
            client.Receive(host.broadcasts[0]);
            byte[] replay = client.environmentState.pendingEnvironmentReplays[id];
            var position = new Vector2(BitConverter.ToSingle(replay, 16), BitConverter.ToSingle(replay, 20));
            bool done = client.TryReplayChestOpen(id, position);
            Console.WriteLine("Independent neighbor: id={0}, replay={1}, exact={2}, original={3}",
                id, done, exact.IsOpen, original.IsOpen);
            Check(replay[24] == EnvironmentOpened && done && exact.IsOpen && !original.IsOpen,
                "rejected request cannot redirect an independent host open");
            all.Clear();
        }

        static void RejectedAckDoesNotClearIndependentChestGuard()
        {
            var client = new EtgMultiplayerPlugin { IsClient = true };
            var host = new EtgMultiplayerPlugin();
            var original = Prop<Chest>(42f);
            var neighbor = Prop<Chest>(43f);
            neighbor.IsSealed = true;
            var all = StaticReferenceManager.AllChests;
            all.Add(neighbor);
            byte[] request = client.Request(original, EnvironmentChest, 1f);
            int originalId = BitConverter.ToInt32(request, 8);
            int neighborId = EnvironmentId(EnvironmentChest, neighbor);
            client.environmentState.pendingUnlockedChestOpens.Add(originalId);
            client.environmentState.pendingUnlockedChestOpens.Add(neighborId);
            byte[] rejected = host.Process(request, EnvironmentAckTerminal);
            client.Receive(rejected);
            Check(!client.environmentState.pendingUnlockedChestOpens.Contains(originalId)
                && client.environmentState.pendingUnlockedChestOpens.Contains(neighborId)
                && client.environmentState.pendingEnvironmentRequests.Count == 0,
                "a rejected request cannot clear an independent neighbor chest guard");
            all.Clear();
        }

        static void ChestOpenTies()
        {
            var client = new EtgMultiplayerPlugin { IsClient = true };
            byte[] request = client.Request(Prop<Chest>(42f), EnvironmentChest, 1f);
            int id = BitConverter.ToInt32(request, 8);
            uint txn = BitConverter.ToUInt32(request, 12);
            var all = StaticReferenceManager.AllChests;
            bool passed = true;
            foreach (string scene in new string[] { "left-first", "right-first", "duplicate", "closer", "single" })
            {
                var host = Instance = new EtgMultiplayerPlugin();
                var left = Prop<Chest>(41.875f);
                var right = Prop<Chest>(42.125f);
                var center = Prop<Chest>(42f);
                Check(EnvironmentId(EnvironmentChest, left) == id && EnvironmentId(EnvironmentChest, right) == id,
                    "equidistant chests share the request ID");
                all.Add(scene == "right-first" ? right : left);
                if (scene != "single") all.Add(scene == "right-first" || scene == "duplicate" ? left : right);
                if (scene == "closer") all.Add(center);
                byte result = host.ApplyEnvironmentRequest(request, request[5], txn, host.manualPeer);
                byte[] ack = host.sentPackets[0];
                Console.WriteLine("Chest tie: {0}, ack={1}, left={2}, right={3}, center={4}, broadcasts={5}",
                    scene, result, left.IsOpen, right.IsOpen, center.IsOpen, host.broadcasts.Count);
                bool tie = scene == "left-first" || scene == "right-first";
                passed &= result == (tie ? EnvironmentAckBusy : EnvironmentAckApplied) && ack[6] == result
                    && BitConverter.ToUInt32(ack, 8) == txn && BitConverter.ToInt32(ack, 12) == id
                    && (!tie || ack[20] == (byte)ChestRejectReason.Busy) && host.broadcasts.Count == (tie ? 0 : 1)
                    && left.IsOpen == (scene == "duplicate" || scene == "single") && !right.IsOpen
                    && center.IsOpen == (scene == "closer");
                all.Clear();
            }
            Check(passed, "distinct nearest chests tied for the same ID must stay closed");
        }

        static void ChestOpenPersonalNeighbors()
        {
            var client = new EtgMultiplayerPlugin { IsClient = true };
            var original = Prop<Chest>(42f);
            byte[] request = client.Request(original, EnvironmentChest, 1f);
            int id = BitConverter.ToInt32(request, 8);
            uint txn = BitConverter.ToUInt32(request, 12);
            var personal = Prop<Chest>(42.5f);
            personal.personal = true;
            var shared = Prop<Chest>(43f);
            var all = StaticReferenceManager.AllChests;
            Check(EnvironmentId(EnvironmentChest, personal) == 0, "personal chest has no shared ID");
            bool passed = true;
            foreach (string scene in new string[] { "personal", "mixed", "duplicate", "same-id", "two-shared", "exact" })
            {
                all.Add(personal);
                if (scene != "personal") all.Add(shared);
                if (scene == "duplicate") all.Add(shared);
                var other = Prop<Chest>(scene == "same-id" ? 43.125f : 41f);
                if (scene == "same-id")
                    Check(EnvironmentId(EnvironmentChest, other) == EnvironmentId(EnvironmentChest, shared),
                        "distinct neighbors share a half-cell ID");
                if (scene == "same-id" || scene == "two-shared" || scene == "exact") all.Add(other);
                if (scene == "exact") all.Add(original);
                var host = new EtgMultiplayerPlugin();
                Instance = host;
                byte result = host.ApplyEnvironmentRequest(request, request[5], txn, host.manualPeer);
                byte[] ack = host.sentPackets[0];
                int resolved = BitConverter.ToInt32(ack, 21);
                Console.WriteLine("Chest neighbors: scene={0}, ack={1}, private={2}, shared={3}, exact={4}, other={5}, resolved={6}, broadcasts={7}",
                    scene, result, personal.IsOpen, shared.IsOpen, original.IsOpen, other.IsOpen, resolved, host.broadcasts.Count);
                bool useNeighbor = scene == "mixed" || scene == "duplicate";
                bool matched = useNeighbor || scene == "exact";
                passed &= !personal.IsOpen && !other.IsOpen && shared.IsOpen == useNeighbor && original.IsOpen == (scene == "exact")
                    && result == (matched ? EnvironmentAckApplied : EnvironmentAckBusy) && ack[6] == result
                    && resolved == (useNeighbor ? EnvironmentId(EnvironmentChest, shared) : id)
                    && host.broadcasts.Count == (matched ? 1 : 0);
                personal.IsOpen = shared.IsOpen = original.IsOpen = false;
                all.Clear();
            }
            Check(passed, "host open selection counts distinct shared chest instances");
        }

        static void MimicOpenAlias()
        {
            bool passed = true;
            foreach (string order in new string[] { "exact", "ack-first", "snapshot-first" })
            {
                var client = new EtgMultiplayerPlugin { IsClient = true, deferNativeReplay = true };
                var host = new EtgMultiplayerPlugin();
                var local = Prop<Chest>(42f);
                var neighbor = Prop<Chest>(42.125f);
                var remote = Prop<Chest>(order == "exact" ? 42f : 42.5f);
                remote.IsMimic = true;
                byte[] request = client.Request(local, EnvironmentChest, 1f);
                int localId = BitConverter.ToInt32(request, 8);
                var all = StaticReferenceManager.AllChests;
                all.Add(remote);
                byte[] ack = host.Process(request, EnvironmentAckApplied);
                byte[] snapshot = host.broadcasts[0];
                int id = BitConverter.ToInt32(snapshot, 8);
                Check((id == localId) == (order == "exact") && BitConverter.ToInt32(ack, 21) == id,
                    "host accepted the mimic at its own position");
                all.Clear();
                all.Add(neighbor);
                all.Add(local);
                if (order != "snapshot-first") client.Receive(ack);
                client.Receive(snapshot);
                byte[] replay = client.environmentState.pendingEnvironmentReplays[id];
                Check(replay[24] == EnvironmentChestMimicTransformed, "mimic terminal queued");
                var pos = new Vector2(BitConverter.ToSingle(replay, 16), BitConverter.ToSingle(replay, 20));
                if (order == "snapshot-first")
                {
                    Check(!client.TryReplayChestMimicTransformed(id, pos), "no adoption before success ACK");
                    client.Receive(ack);
                }
                Check(client.ResolveChestIdAlias(id) == localId, "mimic ACK resolves original request");
                if (order == "ack-first")
                {
                    var rejected = new EtgMultiplayerPlugin { IsClient = true };
                    byte[] declined = rejected.Request(local, EnvironmentChest, 1f);
                    host.SendEnvironmentAck(host.manualPeer, EnvironmentAckTerminal, BitConverter.ToUInt32(declined, 12),
                        localId, 0f, (byte)ChestRejectReason.Sealed, id);
                    rejected.Receive(host.sentPackets[host.sentPackets.Count - 1]);
                    Check(!rejected.TryReplayChestMimicTransformed(id, pos), "rejected alias cannot retire a local chest");
                    Instance = client;
                }
                all.Remove(local);
                Check(!client.TryReplayChestMimicTransformed(id, pos), "same-ID neighbor cannot replace missing shell");
                all.Add(local);
                var twin = Prop<Chest>(42f);
                all.Add(twin);
                Check(!client.TryReplayChestMimicTransformed(id, pos), "ambiguous shells stay pending");
                all.Remove(twin);
                bool done = client.TryReplayChestMimicTransformed(id, pos);
                Console.WriteLine("Mimic alias: order={0}, replay={1}, local={2}, neighbor={3}",
                    order, done, local.gameObject.destroys, neighbor.gameObject.destroys);
                passed &= done && local.retired && client.environmentState.completedMimicChestSources.Contains(id)
                    && client.TryReplayChestMimicTransformed(id, pos) && local.gameObject.destroys == 1
                    && local.minimapRemovals == 1 && neighbor.gameObject.destroys == 0 && twin.gameObject.destroys == 0;
                all.Clear();
            }
            Check(passed, "mimic transformation retires the requested shell exactly once");
        }

        static void ChestOpenAlias()
        {
            bool bothOpened = true;
            foreach (string order in new string[] { "ack-first", "snapshot-first", "lost-ack" })
            {
                var client = new EtgMultiplayerPlugin { IsClient = true, deferNativeReplay = true };
                var host = new EtgMultiplayerPlugin();
                var local = Prop<Chest>(42f);
                var remote = Prop<Chest>(42.5f);
                var neighbor = Prop<Chest>(42.125f);
                var all = StaticReferenceManager.AllChests;
                all.Add(local);
                byte[] request = client.Request(local, EnvironmentChest, 1f);
                int localId = BitConverter.ToInt32(request, 8);
                Check(EnvironmentId(EnvironmentChest, neighbor) == localId, "neighbor shares local half-cell ID");
                all.Clear();
                all.Add(remote);
                byte[] ack = host.Process(request, EnvironmentAckApplied);
                byte[] snapshot = host.broadcasts[0];
                int hostId = BitConverter.ToInt32(snapshot, 8);
                Check(remote.IsOpen && hostId != localId && BitConverter.ToInt32(ack, 21) == hostId
                    && snapshot[24] == EnvironmentOpened && BitConverter.ToSingle(snapshot, 16) == 42.5f,
                    "host resolved unique neighbor and published its own position");
                all.Clear();
                all.Add(local);
                all.Add(neighbor);
                if (order == "ack-first") client.Receive(ack);
                client.Receive(snapshot);
                byte[] replay = client.environmentState.pendingEnvironmentReplays[hostId];
                var position = new Vector2(BitConverter.ToSingle(replay, 16), BitConverter.ToSingle(replay, 20));
                if (order != "ack-first")
                {
                    Check(!client.TryReplayChestOpen(hostId, position) && !local.IsOpen && !neighbor.IsOpen,
                        "snapshot before ACK cannot select a nearby chest");
                    if (order == "lost-ack")
                    {
                        uint txn = BitConverter.ToUInt32(request, 12);
                        var peer = new RequestPeer { handle = host.manualPeer };
                        peer.environmentLedger.Admit(txn, EnvironmentAckBusy);
                        peer.environmentLedger.Update(txn, ack[6]);
                        Time.unscaledTime += 0.6f;
                        client.TickEnvironmentRequests();
                        Check(client.sentPackets.Count == 2 && BitConverter.ToUInt32(client.sentPackets[1], 12) == txn,
                            "lost ACK resends original transaction");
                        host.ReceiveDuplicate(client.sentPackets[1], peer);
                        ack = host.sentPackets[1];
                        int resolved = BitConverter.ToInt32(ack, 21);
                        Console.WriteLine("Chest retry: status={0}, resolved={1}, expected={2}, broadcasts={3}",
                            ack[6], resolved, hostId, host.broadcasts.Count);
                        Check(ack[6] == EnvironmentAckApplied && resolved == hostId && host.broadcasts.Count == 1,
                            "duplicate success preserves resolved chest ID without reopening");
                        host.CheckDuplicateWithoutAlias(request, EnvironmentDamaged, EnvironmentChest, EnvironmentAckBusy);
                        host.CheckDuplicateWithoutAlias(request, EnvironmentDamaged, EnvironmentChest, EnvironmentAckTerminal);
                        host.CheckDuplicateWithoutAlias(request, EnvironmentTruthChestUnsealed, EnvironmentChest, EnvironmentAckApplied);
                        host.CheckDuplicateWithoutAlias(request, EnvironmentDamaged, EnvironmentMinor, EnvironmentAckApplied);
                    }
                    client.Receive(ack);
                }
                Check(client.ResolveChestIdAlias(hostId) == localId && client.environmentState.pendingEnvironmentRequests.Count == 0,
                    "applied ACK has settled and resolved the local request");
                var rejected = new EtgMultiplayerPlugin { IsClient = true };
                byte[] declined = rejected.Request(local, EnvironmentChest, 1f);
                host.SendEnvironmentAck(host.manualPeer, EnvironmentAckTerminal, BitConverter.ToUInt32(declined, 12),
                    localId, 0f, (byte)ChestRejectReason.Sealed, hostId);
                rejected.Receive(host.sentPackets[host.sentPackets.Count - 1]);
                Check(!rejected.TryReplayChestOpen(hostId, position) && !local.IsOpen,
                    "rejected alias does not authorize replay at request position");
                Instance = client;
                all.Remove(local);
                Check(!client.TryReplayChestOpen(hostId, position) && !neighbor.IsOpen, "missing target cannot open same-ID neighbor");
                all.Add(local);
                var twin = Prop<Chest>(42f);
                all.Add(twin);
                Check(!client.TryReplayChestOpen(hostId, position) && !local.IsOpen && !twin.IsOpen, "ambiguous local target stays pending");
                all.Remove(twin);
                bool done = client.TryReplayChestOpen(hostId, position);
                Console.WriteLine("Chest alias: order={0}, replay={1}, local={2}, neighbor={3}", order, done, local.IsOpen, neighbor.IsOpen);
                bothOpened &= done && local.IsOpen && !neighbor.IsOpen;
                all.Clear();
            }
            Check(bothOpened, "confirmed chest alias replays at original request position in all delivery orders");
        }

        static void ChestOpenRetries()
        {
            bool correct = true;
            foreach (byte status in new byte[] { EnvironmentChestFuseLit, EnvironmentChestFuseKilled,
                EnvironmentOpened, EnvironmentChestFuseExploded })
            {
                var client = new EtgMultiplayerPlugin { IsClient = true, deferNativeReplay = true };
                var host = new EtgMultiplayerPlugin();
                const int id = 602;
                const uint txn = 41;
                byte[] request = client.BuildEnvironmentRequestPacket(id, EnvironmentChest, 1f, Vector2.zero, txn);
                client.DispatchEnvironmentRequest(request, id, txn);
                Check(client.sentPackets.Count == 1, "first chest open sent");
                // Drop the request. A host snapshot arrives before the first retry.
                var state = new EnvironmentState { id = id, kind = EnvironmentChest, revision = 2 };
                client.Receive(host.BuildEnvironmentStatePacket(state, status));
                Check(client.environmentState.pendingEnvironmentReplays[id][24] == status, "chest snapshot admitted");
                Time.unscaledTime += 0.6f;
                client.TickEnvironmentRequests();
                bool pending = client.environmentState.pendingEnvironmentRequests.ContainsKey(txn);
                Console.WriteLine("Chest open: status={0}, pending={1}, sends={2}", status, pending, client.sentPackets.Count);
                if (status == EnvironmentChestFuseLit || status == EnvironmentChestFuseKilled)
                    correct &= pending && client.sentPackets.Count == 2 && BitConverter.ToUInt32(client.sentPackets[1], 12) == txn;
                else
                    correct &= !pending && client.sentPackets.Count == 1;
            }
            Check(correct, "fuse snapshots must not settle an unanswered chest open");
        }

        static void QueuedChestOpens()
        {
            bool correct = true;
            foreach (byte status in new byte[] { EnvironmentChestFuseLit, EnvironmentChestFuseKilled,
                EnvironmentOpened, EnvironmentChestFuseExploded, EnvironmentBroken, EnvironmentChestMimicTransformed })
            {
                var client = new EtgMultiplayerPlugin { IsClient = true, deferNativeReplay = true };
                var host = new EtgMultiplayerPlugin();
                client.environmentState.environmentSendTokens = 0;
                client.Request(Prop<Chest>(42f), EnvironmentChest, 1f);
                var queue = client.environmentState.pendingEnvironmentSends;
                Check(queue.Count == 1 && client.sentPackets.Count == 0, "chest open waits for a send token");
                int id = BitConverter.ToInt32(queue[0], 8);
                uint txn = BitConverter.ToUInt32(queue[0], 12);
                var state = new EnvironmentState { id = id, kind = EnvironmentChest, revision = 2 };
                client.Receive(host.BuildEnvironmentStatePacket(state, status));
                Check(client.environmentState.pendingEnvironmentReplays[id][24] == status, "queued chest snapshot admitted");
                Time.unscaledTime += 0.6f;
                client.TickEnvironmentRequests();
                int pending = client.environmentState.pendingEnvironmentRequests.Count;
                Console.WriteLine("Queued chest open: status={0}, pending={1}, sends={2}", status, pending, client.sentPackets.Count);
                correct &= queue.Count == 0;
                if (status == EnvironmentChestFuseLit || status == EnvironmentChestFuseKilled)
                    correct &= client.sentPackets.Count == 1 && BitConverter.ToUInt32(client.sentPackets[0], 12) == txn
                        && client.environmentState.pendingEnvironmentRequests.ContainsKey(txn);
                else
                    correct &= client.sentPackets.Count == 0 && pending == 0;
            }
            Check(correct, "a terminal snapshot must cancel a queued open before its first send, a live fuse must not");
        }

        static void ChestOpenBeforeReplay()
        {
            bool correct = true;
            foreach (byte status in new byte[] { EnvironmentChestFuseLit, EnvironmentChestFuseKilled,
                EnvironmentOpened, EnvironmentChestFuseExploded, EnvironmentBroken, EnvironmentChestMimicTransformed })
            {
                var client = new EtgMultiplayerPlugin { IsClient = true, deferNativeReplay = true };
                var host = new EtgMultiplayerPlugin();
                var chest = Prop<Chest>(44f);
                Instance = client;
                int id = EnvironmentId(EnvironmentChest, chest);
                var state = new EnvironmentState { id = id, kind = EnvironmentChest, revision = 2 };
                client.Receive(host.BuildEnvironmentStatePacket(state, status));
                Check(client.environmentState.pendingEnvironmentReplays[id][24] == status, "snapshot precedes local open");
                client.Request(chest, EnvironmentChest, 1f);
                int pending = client.environmentState.pendingEnvironmentRequests.Count;
                Console.WriteLine("Open before replay: status={0}, pending={1}, sends={2}", status, pending, client.sentPackets.Count);
                int expected = status == EnvironmentChestFuseLit || status == EnvironmentChestFuseKilled ? 1 : 0;
                correct &= client.sentPackets.Count == expected && pending == expected
                    && client.environmentState.pendingEnvironmentSends.Count == 0;
                byte[] other = client.Request(Prop<Chest>(46f), EnvironmentChest, 1f);
                Check(other != null && BitConverter.ToInt32(other, 8) != id, "another chest can still open");
            }
            Check(correct, "terminal chest must not start a new open before native replay");
        }

        static void EscrowedChestOpen()
        {
            const int id = 603;
            const uint txn = 42;
            var client = new EtgMultiplayerPlugin { IsClient = true, deferNativeReplay = true, escrowedChestTxn = txn };
            var host = new EtgMultiplayerPlugin();
            byte[] request = client.BuildEnvironmentRequestPacket(id, EnvironmentChest, 1f, Vector2.zero, txn);
            request[6] = 1;
            client.environmentState.pendingEnvironmentSends.Add(request);
            var state = new EnvironmentState { id = id, kind = EnvironmentChest, revision = 2 };
            client.Receive(host.BuildEnvironmentStatePacket(state, EnvironmentOpened));
            client.TickEnvironmentRequests();
            Check(client.sentPackets.Count == 1 && client.environmentState.pendingEnvironmentRequests.ContainsKey(txn),
                "a snapshot cannot replace the host's transaction ACK for an escrowed key");
        }

        static void LateChestRequests()
        {
            var client = new EtgMultiplayerPlugin { IsClient = true };
            var host = new EtgMultiplayerPlugin();
            foreach (byte status in new byte[] { EnvironmentBroken, EnvironmentChestFuseExploded, EnvironmentChestMimicTransformed })
            {
                int id = 500 + status;
                var state = new EnvironmentState { id = id, kind = EnvironmentChest, destroyed = true, revision = 7 };
                host.environmentState.environmentStates[id] = state;
                host.PublishEnvironmentState(state, status);
                host.chestRejection = status == EnvironmentChestMimicTransformed ? ChestRejectReason.NotFound : ChestRejectReason.Terminal;
                byte[] request = client.BuildEnvironmentRequestPacket(id, EnvironmentChest, 1f, state.position, (uint)id);
                int before = host.broadcasts.Count;
                host.Process(request, EnvironmentAckTerminal);
                Check(host.broadcasts.Count == before + 1, "one reply per late chest request");
                byte[] reply = host.broadcasts[before];
                Console.WriteLine("Late chest request: original={0}, broadcast={1}, ledger={2}", status, reply[24], state.lastStatus);
                Check(reply[25] == EnvironmentChest && BitConverter.ToInt32(reply, 8) == id
                    && BitConverter.ToUInt32(reply, 12) == 7 && state.revision == 7, "preserve chest identity and revision");
                Check(reply[24] == status && state.lastStatus == status,
                    "preserve the original chest terminal in the reply and ledger");
            }
        }

        static void FlamePipeSnapshots(float firstFrame)
        {
            var host = new EtgMultiplayerPlugin();
            var pipe = Prop<ForgeFlamePipeController>(36f);
            pipe.TimeToSpew = 7.5f;
            BraveTime.DeltaTime = firstFrame;
            BraveTime.ScaledTimeSinceStartup = 40f + firstFrame;
            host.PublishFlamePipeBurst(pipe);
            BraveTime.DeltaTime = 0f;
            var initial = host.broadcasts[0];
            int id = BitConverter.ToInt32(initial, 8);
            var source = host.environmentState.environmentStates[id];
            Check(initial[27] == 1 && BitConverter.ToSingle(initial, 32) == 7.5f - firstFrame,
                "published duration excludes the first HandleBurst step");
            BraveTime.ScaledTimeSinceStartup = 46f;
            host.PublishFlamePipeBurst(pipe);
            var active = host.BuildEnvironmentStatePacket(source, EnvironmentTriggered);
            Check(host.broadcasts.Count == 1 && BitConverter.ToSingle(active, 32) == 1.5f, "republication cannot extend burst");
            BraveTime.ScaledTimeSinceStartup = 47.5f;
            var spent = host.BuildEnvironmentStatePacket(source, EnvironmentTriggered);
            Check(spent[27] == 1 && BitConverter.ToSingle(spent, 32) == 0f, "spent pipe advertises zero");
            var client = new EtgMultiplayerPlugin { IsClient = true, missingPipeId = id };
            BraveTime.ScaledTimeSinceStartup = 900f;
            client.Receive(active);
            var received = client.environmentState.environmentStates[id];
            Check(received.flamePipeEndsAt == 901.5f && !received.coopChest && client.environmentState.pendingEnvironmentReplays.ContainsKey(id),
                "missing pipe uses remaining time on client clock");
            BraveTime.ScaledTimeSinceStartup = 900.25f;
            client.Receive(spent);
            client.Receive(initial);
            Check(received.flamePipeEndsAt == 900.25f, "same revision shortens and reordered packets cannot extend");
            var late = new EtgMultiplayerPlugin { IsClient = true, missingPipeId = id };
            late.Receive(spent);
            Check(late.environmentState.environmentStates[id].flamePipeEndsAt == 900.25f, "first packet after expiry");
            var module = new EnvironmentState { kind = EnvironmentTrap, moduleShotHash = 123456u };
            var normal = host.BuildEnvironmentStatePacket(module, EnvironmentTriggered);
            Check(normal[27] == 0 && BitConverter.ToUInt32(normal, 32) == 0 && BitConverter.ToUInt32(normal, 36) == 123456u,
                "module trap layout unchanged");
        }

        public static string RunAll()
        {
            MissingAndLateDiscovery();
            RecoveryAndRefusal();
            InterleavedTimeouts();
            MajorSnapshots();
            MissingMajorUnderContinuousDamage();
            DeferredMajorHits();
            QueuedObjectAndStart();
            LateChestRequests();
            ChestOpenRetries();
            EscrowedChestOpen();
            QueuedChestOpens();
            ChestOpenBeforeReplay();
            ChestOpenAlias();
            MimicOpenAlias();
            ChestOpenPersonalNeighbors();
            RejectedChestNeighbor();
            IndependentChestOpenAfterRejection();
            RejectedAckDoesNotClearIndependentChestGuard();
            ChestOpenTies();
            MissingChestWithNeighbor();
            FlamePipeSnapshots(0f);
            FlamePipeSnapshots(0.0625f);
            return "ENV_IDENTITY_STORM_PASS checks=" + checks;
        }
    }
}
"@

Add-Type -TypeDefinition $harness -CompilerOptions '/langversion:5','/optimize+','/nowarn:0414,0649'
Write-Output ([EtgMultiplayer.EtgMultiplayerPlugin]::RunAll())
