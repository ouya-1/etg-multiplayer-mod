# Offline F1 regression. No game assemblies, mod build, network or files to clean up.
$ErrorActionPreference = 'Stop'
$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
function Source([string]$name) {
    $path = @(Get-ChildItem -LiteralPath $src -Recurse -File -Filter "EtgMultiplayer$name.cs")
    if ($path.Count -ne 1) { throw "Expected one source: $name" }
    Get-Content -LiteralPath $path[0].FullName -Raw -Encoding UTF8
}
function Extract([string]$text, [string]$pattern) {
    $found = [regex]::Matches($text, '(?ms)' + $pattern)
    if ($found.Count -ne 1) { throw "Expected one match for $pattern, got $($found.Count)" }
    $found[0].Value
}
# Project intact members from their production owner, including the port adapter actually
# used by the floor/rat flows. The remaining C# below supplies only scenario dependencies.
function TypeNode([string]$source, [string]$name) {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot()
    $nodes = @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name })
    if ($nodes.Count -ne 1) { throw "Expected one type: $name" }
    $nodes[0]
}
function Members($type, [string[]]$names) {
    foreach ($name in $names) {
        $found = @($type.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
        if ($found.Count -ne 1) { throw "Expected one $($type.Identifier).$name, got $($found.Count)" }
        $found[0].ToString()
    }
}

$ledger = Source 'DeferredRewardLedger'
$pickupIdentity = Source 'PickupGrantAndIdentityCore'
$authority = TypeNode (Source 'MinigameAuthority') 'EtgMultiplayerPlugin'
$hostSource = Source 'HiddenFloorEntry'
$hostNode = TypeNode $hostSource 'EtgMultiplayerPlugin'
$flow = TypeNode (Source 'PitSweep') 'PitSweepFlow'
$pickups = TypeNode (Source 'Pickups') 'EtgMultiplayerPlugin'
$state = TypeNode (Source 'PickupState') 'EtgMultiplayerPlugin'
$protocol = (Members (TypeNode (Source 'Protocol') 'WireProtocol') @('Revision','Magic','MaxPeers')) -join [Environment]::NewLine
$mapFlags = (Members (TypeNode (Source 'CompatWireMap') 'CompatPickupWireMap') @('GroundExternalGunLinkFlag','GroundExternalIdFlag','FirstExternal')) -join [Environment]::NewLine
$limits = Extract (Source 'MinigameAuthorityWire') '^        public const byte MaxParallelKeys = \d+;\s+public const int MaxParallelRewards = \d+;'
$flowMembers = (Members $flow @('PitSweepImmediateQuota','PitSweepDeferredPerFrame','PitSweepCarryoverMaxFloors',
    'RatCollapseDropPosition','TryRedropRatPunchoutEntry','TryRedropRatPunchoutPickup','RelocateRatPhaseCollapseLoot',
    'TryCapturePickupStateForSweep','IsPitSweepCommitted','IsFloorTransitionApplicableForPitSweep','TryCommitPitSweepOnce',
    'PitSweepCarryoverPayload','EnqueuePitSweepCarryover','TryDeliverPitSweepCarryoverEntry','TickPitSweepCarryover')) -join [Environment]::NewLine
$portNames = @('owner','PitSweepPort','PickupEnumerator') + @([regex]::Matches($flowMembers,'\b(?:port|Port)\.(\w+)') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -CaseSensitive -Unique)
$portMembers = (Members (TypeNode $hostSource 'PitSweepPort') ($portNames + 'ClearScratchPickups' | Sort-Object -CaseSensitive -Unique)) -join [Environment]::NewLine
$coinSweep = (Members (TypeNode (Source 'CurrencyClaims') 'CurrencyClaimCoordinator') @('SweepFloorCoins')) -creplace '\bPort\b','CurrencyClaimPort'
$members = @(
    Members $hostNode @('PitSweepTransactionState','pitSweepTransaction','PendingFloorSweepReport','RatCollapseDrops',
        'RelocateRatPhaseCollapseLoot','TryCommitPitSweepOnce','TryRedropRatPunchoutEntry','TryDeliverPitSweepCarryoverEntry','TickPitSweepCarryover')
    Members $authority @('TickPendingParallelPunchoutLoot','LogParallelPunchoutDeferred','DeliverParallelPunchoutEntry',
        'TryDeliverParallelPunchoutSlots','FlushPendingParallelPunchoutLedgerForPitSweep','SpawnParallelPunchoutLootEntry')
    Members (TypeNode (Source 'RatBossRooms') 'EtgMultiplayerPlugin') @('HostRatBossRoomPitfallPostfix','HostMechRoomRewardPitfallPostfix')
    Members $pickups @('CommitHostPickup','CreateOwnedSharedPickup','pickupOutcomes','pickupOutcomeCapacityGate',
        'RecordHostPickupOutcome','BroadcastPickupOutcome',
        'PickupSpawnCapacity','PickupOutstandingCapacity','HasHostPickupCapacity','MsgPickupRemove','PickupHeaderSize','PickupWireBytes','BuildPickupMessage')
    Members $state @('PickupStateMinimum','MaxPickupStateBytes','PickupStateEncodedSize','EncodePickupStateCore')
) -join [Environment]::NewLine

$code = @"
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using EtgMultiplayerPlugin = EtgMultiplayer.F1RatPitSweep;
using EtgMultiplayerCurrencyState = EtgMultiplayer.F1RatPitSweep.CurrencyState;
using Port = EtgMultiplayer.F1RatPitSweep.PitSweepPort;
$ledger
$(Get-Content -LiteralPath (Join-Path $src 'Networking/PickupWire.cs') -Raw)
$((Source 'PickupOutcomeCapacityGateCore'))
$($pickupIdentity.Substring($pickupIdentity.IndexOf('namespace EtgMultiplayer')))

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public static Vector2 zero;
        public Vector2(float a, float b) { x = a; y = b; }
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }
        public int ToIntVector2(int mode) { return (int)x; }
        public RoomHandler GetAbsoluteRoom() { return EtgMultiplayerPlugin.RoomAt((int)x); }
    }
    public struct Vector3
    {
        public static Vector3 zero;
        public static explicit operator Vector2(Vector3 v) { return Vector2.zero; }
        public Vector2 XY() { return (Vector2)this; }
    }
    public class Transform
    {
        public string name;
        public Vector3 position;
        public Transform[] GetComponentsInChildren<T>(bool includeInactive) { return new Transform[0]; }
    }
    static class Mathf
    {
        public static float Cos(float v) { return (float)Math.Cos(v); }
        public static float Sin(float v) { return (float)Math.Sin(v); }
    }
    static class Time { public static float unscaledTime = 0f; public const float timeScale = 1f; }
}
namespace Dungeonator
{
    public enum CellTypes { FLOOR }
    public struct IntVector2
    {
        public static IntVector2 One = 1, Zero = 0;
        public int key;
        public static bool operator ==(IntVector2 left, IntVector2 right) { return left.key == right.key; }
        public static bool operator !=(IntVector2 left, IntVector2 right) { return !(left == right); }
        public override bool Equals(object other) { return other is IntVector2 && this == (IntVector2)other; }
        public override int GetHashCode() { return key; }
        public static implicit operator IntVector2(int key) { return new IntVector2 { key = key }; }
        public static IntVector2 operator *(IntVector2 size, int scale) { return size.key * scale; }
        public Vector2 ToCenterVector2() { return key == 2 ? new Vector2(2, 2) : new Vector2(100, 100); }
    }
    public class RoomHandler
    {
        public RoomHandler area { get { return this; } }
        public RoomHandler TargetPitfallRoom;
        public IntVector2 basePosition;
        public Vector2 UnitCenter;
        public Transform hierarchyParent = new Transform();
        public IntVector2 GetBestRewardLocation(IntVector2 size) { return basePosition; }
        public IntVector2? GetRandomAvailableCell(IntVector2 size, CellTypes type) { return basePosition; }
    }
}
namespace EtgMultiplayer
{
    static class MinigameAuthorityWire { $limits }
    static class WireProtocol { $protocol }
    static class GlobalItemIds { public const int RatKey = 727; }
    static class VectorConversions { public const int Floor = 0; }

    public partial class F1RatPitSweep
    {
#pragma warning disable 0649
        $(Members $pickups @('PickupOutcome'))
        $(Members $state @('PickupState'))
#pragma warning restore 0649
        $members
        internal partial class CompatPickupWireMap { $mapFlags }
        internal struct PitSweepPort { $portMembers }
        sealed class PitSweepState { internal readonly PitSweepFlow Flow = new PitSweepFlow(); }
        readonly PitSweepState pitSweep = new PitSweepState();
        sealed class PitSweepFlow
        {
            $flowMembers
            bool IsPitSweepExcludedFloor(Port port, FloorDescriptor floor, string scene) { return false; }
            bool IsPickupExcludedFromSweep(Port port, object entry) { return false; }
            bool SelectPitSweepRecipient(Port port, object entry, PlayerController host, bool allow, out byte slot, out Guid target)
            {
                slot = 255; target = Guid.Empty; return false;
            }
            bool IsRemoteSlotHealthyForImmediateSweep(Port port, int slot) { return false; }
            bool MarkKeyBulletNotDuplicate(PickupObject p) { return true; }
            void RecordHostSweepReportItem(Port port, PickupObject p) {}
            bool CanHostAcceptSweptPickup(PlayerController host, PickupObject p, object state) { return p.id != current.refuse; }
        }
        void FloorSweep(int floorGen)
        {
            TryCommitPitSweepOnce(1u, floorGen, new FloorDescriptor(), "tt_forge");
        }


        const int Key = GlobalItemIds.RatKey, MaxPeers = WireProtocol.MaxPeers, CoinPhaseGrounded = 1;
        RoomHandler parallelPunchoutLastWakeRoom;
        Func<DeferredRewardEntry, bool> parallelPunchoutDeliverDelegate;
        Action<string> parallelPunchoutLogDelegate;
        bool IsClient = false, hosting = true, sessionStarted = true;
        int hostFloorCounter = 7;
        static int floorSweepSilentDepth = 0;
        readonly PickupGrantAndIdentityCore pickupGrantAndIdentity = new PickupGrantAndIdentityCore();
        Guid participantId = Guid.NewGuid();
        readonly DeferredRewardLedger parallelPunchoutRewardLedger = new DeferredRewardLedger();
        readonly Dictionary<int, NetPickup> netPickupsById = new Dictionary<int, NetPickup>();
        readonly Vector2[] parallelPunchoutLootPositions = new Vector2[14];
        readonly RoomHandler mech = new RoomHandler { basePosition = 2 }, reward = new RoomHandler { basePosition = 3 };
        readonly List<int> attempts = new List<int>(), drops = new List<int>(), published = new List<int>();
        readonly List<int> acquired = new List<int>();
        readonly HashSet<int> sharedFails = new HashSet<int>(), nativeFails = new HashSet<int>();
        int missing = -1, throws = -1, refuse = -1, captureFails = -1, acquireFails = -1;
        int offTarget = 0;
        static F1RatPitSweep current;
        F1RatPitSweep() { current = this; Time.unscaledTime = 0f; }

        // Relative to the base Rat cases, only the coin scenario adds tracked currency.
        class FloorDescriptor {}

        internal class WorldCoin
        {
            public int phase = 0, floor = 0, personalOwnerSlot = -1, amount = 0;
            public uint coinId = 0;
            public bool isMeta = false;
        }
        internal struct PeerHandle { public int id; }
        internal class CoinTerminals
        {
            internal readonly HashSet<uint> Done = new HashSet<uint>();
            public bool IsTerminal(uint id) { return Done.Contains(id); }
        }
        internal class CurrencyState
        {
            public readonly CoinTerminals coinTerminals = new CoinTerminals();
            public readonly Dictionary<uint, WorldCoin> worldCoins = new Dictionary<uint, WorldCoin>();
        }
        readonly CurrencyState currencyState = new CurrencyState();
        internal class KeyBulletPickup : PickupObject {}
        static bool IsOrdinarySharedKey(PickupObject p) { return p != null && (p.id == 67 || p.id == 147); }
        bool CreditSharedKeyPickup(int netId, KeyBulletPickup p) { throw new Exception("unexpected ordinary key"); }
        readonly CurrencyClaimCoordinator CurrencyClaims = new CurrencyClaimCoordinator();
        struct CurrencyClaimPort
        {
            internal readonly F1RatPitSweep owner;
            internal CurrencyClaimPort(F1RatPitSweep owner) { this.owner = owner; }
            internal CurrencyState State { get { return owner.currencyState; } }
            internal const byte CoinPhaseGrounded = F1RatPitSweep.CoinPhaseGrounded;
        }
        sealed class CurrencyClaimCoordinator
        {
            $coinSweep
            void GrantPersonalCoinReturn(CurrencyClaimPort port, WorldCoin coin, byte slot, uint id, PeerHandle peer, out int? credited)
            { port.owner.RecordCoinGrant("personal", coin, slot, id, peer); credited=coin.amount; }
            void GrantTeamIncome(CurrencyClaimPort port, WorldCoin coin, byte slot, uint id, PeerHandle peer, out int? credited)
            { port.owner.RecordCoinGrant("team", coin, slot, id, peer); credited=coin.amount > 0 ? (int?)coin.amount : null; }
        }
        readonly List<string> coinGrants = new List<string>();
        Action<WorldCoin> onCoinGrant;
        void RecordCoinGrant(string kind, WorldCoin coin, byte slot, uint id, PeerHandle peer)
        {
            Check(id == 0 && peer.Equals(default(PeerHandle)), "floor sweep is not a network claim");
            coinGrants.Add(kind + ":" + coin.coinId + ":" + slot);
            if (onCoinGrant != null) onCoinGrant(coin);
        }
        readonly Dictionary<int, int> activeHostRatThefts = new Dictionary<int, int>();
        void NotifyHostPickupClaimedForRatTheft(NetPickup p, int slot) {}

        internal class Peer { public Guid participantId = Guid.Empty; public int assignedSlot = 0; public float lastRx = 0; }
        readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();

        bool CommitDirectHostPickup(PickupObject p, byte slot, Vector2 pos) { return false; }
        bool IsHostOrClientLoading() { return false; }
        bool LocalVitalsReady() { return true; }
        internal class PlayerController
        {
            public PlayerController healthHaver { get { return this; } }
            public bool IsDead = false, IsGhost = false;
            public Vector2 CenterPosition = Vector2.zero;
            public RoomHandler CurrentRoom { get { return current.reward; } }
        }
        internal class GameManager
        {
            public static bool HasInstance = true;
            public static GameManager Instance = new GameManager();
            public GameManager Dungeon { get { return this; } }
            public GameManager data { get { return this; } }
            public int BossMasteryTokenItemId = -1;
            public PlayerController PrimaryPlayer = new PlayerController();
            public PlayerController BestActivePlayer { get { return PrimaryPlayer; } }
            public bool IsPaused = false, IsFoyer = false;
            public RoomHandler GetAbsoluteRoomFromPosition(int x) { return RoomAt(x); }
        }
        internal class PickupObject
        {
            public int id;
            public int ammo;
            public bool IsBeingSold = false;
            public void SetActive(bool active) {}
            public T GetComponent<T>() where T : class { return this as T; }
            public bool IsBeingEyedByRat = false;
            public Vector2 position;
            public PickupObject gameObject { get { return this; } }
            public PickupObject transform { get { return this; } }
            public string EncounterNameOrDisplayName { get { return id.ToString(); } }
        }
        class NetPickup
        {
            public bool claimed = false;
            public int netId = 0;
            public PickupObject pickup;
            public PickupState state;
            public Guid owner;
            public Vector2 position = Vector2.zero;
            public int pickupObjectId;
            public DebrisObject debris;
            public bool pendingGroundAlignment;
            public object hiddenDropRenderers = null;
        }
        static class RatBossRoomWire
        {
            public const byte FlagPhaseTwoEntered = 16;
        }
        void SetHostRatBossRoomFlag(byte flag, bool set, object context) {}
        static class PickupObjectDatabase
        {
            public static PickupObject GetById(int id)
            {
                current.attempts.Add(id);
                return current.missing == id ? null : new PickupObject { id = id };
            }
        }
        static class LootEngine
        {
            public static DebrisObject SpawnItem(PickupObject p, Vector2 pos, Vector2 dir, float speed,
                bool invalidUntilGrounded = false, bool doDefaultItemPoof = true, bool disableHeightBoost = false)
            {
                current.spawnCalls++;
                if (current.pickupsLocalState.spawn.active)
                {
                    if (p.id == current.throws) throw new InvalidOperationException("simulated shared failure");
                    if (current.sharedFails.Contains(p.id)) return null;
                }
                else if (current.nativeFails.Contains(p.id)) return null;
                current.RecordDrop(p.id, pos);
                return new DebrisObject { pickup = new PickupObject { id = p.id, position = pos } };
            }
        }
        void RecordDrop(int id, Vector2 pos)
        {
            if (Math.Abs(pos.x - 100) > 2 || Math.Abs(pos.y - 100) > 2) offTarget++;
            drops.Add(id);
        }
        static PickupState CapturePickupState(PickupObject p)
        {
            if (current.captureFails == p.id) return null;
            var state = new PickupState { pickupId = p.id, ammo = p.ammo, kind = 1 };
            state.extra.Add(p.ammo);
            return state;
        }
        void PublishPickupDefinition(NetPickup p)
        {
            published.Add(p.state.pickupId);
            if (failPublication) throw new InvalidOperationException("publishing replacement");
        }
        static int NetworkRoomKey(IntVector2 pos) { return pos.key; }
        int sweepReports;
        string sweepLog;
        void LogBoth(string message)
        {
            if (message.StartsWith("RAT-COLLAPSE-REDROP ", StringComparison.Ordinal)) collapseLog = message;
            if (message.StartsWith("FLOOR-PIT-SWEEP ", StringComparison.Ordinal))
            {
                sweepReports++;
                sweepLog = message;
            }
        }

        bool TryAcquireSharedPickup(PickupState state, PickupObject p, PlayerController host)
        {
            if (state.pickupId == acquireFails) return false;
            acquired.Add(state.pickupId);
            return true;
        }
        bool TryResolveParallelPunchoutAnchor(DeferredRewardEntry e, out RoomHandler room, out Vector3 pos, out Vector2 fallback)
        {
            room = mech; pos = Vector3.zero; fallback = Vector2.zero; return true;
        }
        bool ResolveParallelPunchoutDrop(RoomHandler room, Vector2 pos, Vector2 fallback, out Vector2 resolved, ref int count)
        {
            resolved = pos; return true;
        }

        DeferredRewardEntry Add(int keys, int[] items, uint mask, int floor = 7, uint session = 1)
        {
            DeferredRewardEntry e = parallelPunchoutRewardLedger.Enqueue(floor, DeferredRewardSourceKind.ParallelPunchout,
                0, session, (byte)keys, items, 0f, null, null);
            e.deliveredMask = mask;
            return e;
        }
        void Collapse() { RelocateRatPhaseCollapseLoot(mech, reward, "rat-phase2-to-3"); }
        static void Check(bool ok, string label) { if (!ok) throw new Exception("F1: " + label); }
        static void Case(string label, int keys, int[] items, uint mask, uint expectedMask, params int[] expected)
        {
            F1RatPitSweep f = new F1RatPitSweep();
            DeferredRewardEntry e = f.Add(keys, items, mask);
            f.Collapse();
            int attemptsBeforeReplay = f.attempts.Count;
            Check(f.drops.SequenceEqual(expected)
                && f.published.SequenceEqual(expected) && f.offTarget == 0, label + ": destination IDs");
            Check(e.deliveredMask == expectedMask && e.state == DeferredRewardDeliveryState.Spawned
                && f.parallelPunchoutRewardLedger.PendingCount == 0, label + ": completed slots");
            f.Collapse();
            f.FloorSweep(7);
            Check(f.attempts.Count == attemptsBeforeReplay && f.drops.SequenceEqual(expected) && f.acquired.Count == 0
                && f.pitSweepTransaction.pitSweepCarryoverLedger.PendingCount == 0 && floorSweepSilentDepth == 0, label + ": replay");
        }
        void Retry()
        {
            DeferredRewardEntry e = Add(2, new int[] {21,22,23,24,25}, 1);
            sharedFails.UnionWith(new int[] {Key,22,25});
            nativeFails.UnionWith(new int[] {Key,22});
            throws = 23; missing = 24;
            Collapse();
            Check(drops.SequenceEqual(new int[] {21,25}) && published.SequenceEqual(new int[] {21}),
                "native success and failed fallback");
            Check(e.deliveredMask == 0x441 && e.state == DeferredRewardDeliveryState.Pending, "failed slots not committed");
            int attemptsBeforeReplay = attempts.Count;
            Collapse();
            Check(attempts.Count == attemptsBeforeReplay, "same-room guard even when pending");
            parallelPunchoutRewardLedger.Tick(7, 1f, DeliverParallelPunchoutEntry, null);
            Check(e.deliveredMask == 0x441 && e.attempts == 1 && drops.Count == 2, "failed retry still pending");
            throws = missing = -1;
            sharedFails.Clear(); nativeFails.Clear();
            parallelPunchoutRewardLedger.Tick(7, 2f, DeliverParallelPunchoutEntry, null);
            Check(e.deliveredMask == 0x7c3 && e.state == DeferredRewardDeliveryState.Spawned
                && parallelPunchoutRewardLedger.PendingCount == 0, "retry completed");
            Check(drops.SequenceEqual(new int[] {21,25,Key,22,23,24}) && offTarget == 0
                && floorSweepSilentDepth == 0, "retry only failures in destination");
        }
        void NormalThenCollapse()
        {
            DeferredRewardEntry e = Add(3, new int[] {21,22}, 0);
            nativeFails.UnionWith(new int[] {Key,22});
            parallelPunchoutRewardLedger.Tick(7, 0f, DeliverParallelPunchoutEntry, null);
            Check(e.deliveredMask == 0x40 && drops.SequenceEqual(new int[] {21}), "normal delivery bits");
            nativeFails.Clear(); offTarget = 0;
            Collapse();
            Check(e.deliveredMask == 0xc7 && offTarget == 0 && drops.SequenceEqual(new int[] {21,Key,Key,Key,22}),
                "normal to collapse");
        }
        void CollapseThenFloor()
        {
            DeferredRewardEntry e = Add(2, new int[] {21,22,23,24}, 0x41);
            sharedFails.UnionWith(new int[] {Key,22,23});
            nativeFails.UnionWith(sharedFails);
            Collapse();
            Check(e.deliveredMask == 0x241 && drops.SequenceEqual(new int[] {24}), "partial collapse");
            refuse = 23;
            FloorSweep(7); FloorSweep(7);
            Check(e.deliveredMask == 0x3c3 && e.state == DeferredRewardDeliveryState.Spawned
                && acquired.SequenceEqual(new int[] {Key,22}) && drops.Count == 1, "floor only gets failed slots");
            Check(pitSweepTransaction.pitSweepCarryoverLedger.PendingCount == 1
                && pitSweepTransaction.pitSweepCarryoverLedger.FindPendingBySource(DeferredRewardSourceKind.PitSweepCarryover, 23) != null,
                "floor carryover exactly once");
            hostFloorCounter = 8;
            missing = 23;
            TickPitSweepCarryover();
            Check(pitSweepTransaction.pitSweepCarryoverLedger.PendingCount == 1 && acquired.Count == 2, "missing prefab with captured state");
            refuse = missing = -1;
            Time.unscaledTime += 1f;
            TickPitSweepCarryover();
            Check(pitSweepTransaction.pitSweepCarryoverLedger.PendingCount == 0 && acquired.SequenceEqual(new int[] {Key,22,23}),
                "captured state retried");
        }
        void RejectedCarryover()
        {
            DeferredRewardEntry e = Add(1, new int[] {23}, 0);
            participantId = Guid.Empty;
            refuse = 23;
            FloorSweep(7);
            Check(e.deliveredMask == 1 && e.state == DeferredRewardDeliveryState.Pending
                && pitSweepTransaction.pitSweepCarryoverLedger.PendingCount == 0, "rejected carryover not committed");
        }
        void MissingAcrossFloors(int id, int keys, int[] items, uint initial, uint complete, int copies)
        {
            int[] expected = Enumerable.Repeat(id, copies).ToArray();
            DeferredRewardEntry e = Add(keys, items, initial);
            missing = id;
            Collapse();
            Check(attempts.SequenceEqual(expected) && e.deliveredMask == initial
                && e.state == DeferredRewardDeliveryState.Pending, "missing during collapse");
            FloorSweep(7);
            DeferredRewardEntry carry = pitSweepTransaction.pitSweepCarryoverLedger.FindPendingBySource(DeferredRewardSourceKind.PitSweepCarryover, id);
            Check(attempts.SequenceEqual(expected.Concat(expected)) && e.deliveredMask == complete
                && e.state == DeferredRewardDeliveryState.Spawned && parallelPunchoutRewardLedger.PendingCount == 0
                && carry != null && carry.allowCrossFloorCarryover && carry.targetParticipantId == participantId
                && pitSweepTransaction.pitSweepCarryoverLedger.PendingCount == copies, "floor handoff by original ID");
            TickPendingParallelPunchoutLoot();
            // A fresh pending slot makes the once-only guard observable independently of the mask.
            DeferredRewardEntry late = Add(0, new int[] {26}, 0, 7, 2);
            FloorSweep(7);
            Check(pitSweepTransaction.lastPitSweepEpoch == 1u && pitSweepTransaction.lastPitSweepFloor == 7 && late.deliveredMask == 0 && attempts.Count == copies * 2
                && drops.Count == 0 && acquired.Count == 0, "same epoch/floor must not sweep again");

            hostFloorCounter = 8;
            TickPendingParallelPunchoutLoot();
            Check(late.state == DeferredRewardDeliveryState.Abandoned, "floor 7 ledger cleaned up");
            parallelPunchoutRewardLedger.ClearAll("floor-or-runtime-reset", null);
            TickPitSweepCarryover();
            Check(carry.state == DeferredRewardDeliveryState.Pending && carry.attempts == 1
                && pitSweepTransaction.pitSweepCarryoverLedger.PendingCount == copies && acquired.Count == 0, "still missing on floor 8");
            missing = -1;
            Time.unscaledTime += 1f;
            TickPitSweepCarryover();
            Check(carry.state == DeferredRewardDeliveryState.Spawned && pitSweepTransaction.pitSweepCarryoverLedger.PendingCount == 0
                && acquired.SequenceEqual(expected), "each original slot acquired on floor 8");
            Time.unscaledTime += 3f;
            TickPendingParallelPunchoutLoot();
            TickPitSweepCarryover();
            FloorSweep(8);
            Check(acquired.SequenceEqual(expected) && attempts.Count == copies * 4 && drops.Count == 0
                && pitSweepTransaction.pitSweepCarryoverLedger.PendingCount == 0 && floorSweepSilentDepth == 0, "no floor 8 replay");
        }
        void FailedCaptureAndAcquisition()
        {
            DeferredRewardEntry e = Add(0, new int[] {24}, 0);
            captureFails = 24;
            nativeFails.Add(24);
            Collapse();
            FloorSweep(7);
            hostFloorCounter = 8;
            TickPitSweepCarryover();
            Check(e.deliveredMask == 0x40 && acquired.Count == 0
                && pitSweepTransaction.pitSweepCarryoverLedger.PendingCount == 1, "failed capture stays pending");
            captureFails = -1;
            acquireFails = 24;
            Time.unscaledTime += 1f;
            TickPitSweepCarryover();
            Check(acquired.Count == 0 && pitSweepTransaction.pitSweepCarryoverLedger.PendingCount == 1, "failed acquisition stays pending");
            acquireFails = -1;
            Time.unscaledTime += 1f;
            TickPitSweepCarryover();
            Check(acquired.SequenceEqual(new int[] {24}) && drops.Count == 0
                && pitSweepTransaction.pitSweepCarryoverLedger.PendingCount == 0, "acquisition retried");
        }
        void Guards()
        {
            DeferredRewardEntry other = Add(1, new int[] {11}, 0, 6);
            DeferredRewardEntry here = Add(1, new int[] {12}, 0);
            DeferredRewardEntry second = Add(0, new int[] {13}, 0, 7, 2);
            RelocateRatPhaseCollapseLoot(new RoomHandler { basePosition = 1 }, mech, "rat-phase1-to-2");
            IsClient = true; Collapse(); IsClient = false;
            Check(attempts.Count == 0 && parallelPunchoutRewardLedger.PendingCount == 3, "phase 1 or client ignored");
            Collapse(); FloorSweep(7);
            Check(other.state == DeferredRewardDeliveryState.Pending && other.deliveredMask == 0
                && here.deliveredMask == 0x41 && second.deliveredMask == 0x40
                && drops.SequenceEqual(new int[] {Key,12,13}), "only current floor, independent entries");
        }
        WorldCoin SeedCoin(uint id, int amount, int slot = -1, int floor = 7, bool meta = false)
        {
            var coin = new WorldCoin { coinId = id, amount = amount, personalOwnerSlot = slot,
                floor = floor, phase = CoinPhaseGrounded, isMeta = meta };
            currencyState.worldCoins.Add(id, coin);
            return coin;
        }
        void FloorCoins()
        {
            SeedCoin(1, 5); SeedCoin(2, 7, 2); SeedCoin(3, 90);
            WorldCoin laterNonGrounded = SeedCoin(4, 90);
            SeedCoin(5, 90); SeedCoin(6, 0); SeedCoin(7, 90, meta: true);
            SeedCoin(8, 90, floor: 8); SeedCoin(9, 90).phase = 0;
            SeedCoin(10, 90); currencyState.coinTerminals.Done.Add(10);
            currencyState.worldCoins.Add(11, null);
            onCoinGrant = delegate(WorldCoin coin) {
                if (coin.coinId == 1) {
                    currencyState.worldCoins.Remove(1);
                    SeedCoin(99, 90);
                    currencyState.coinTerminals.Done.Add(3);
                    laterNonGrounded.phase = 0;
                }
                if (coin.coinId == 5) throw new InvalidOperationException("one failed credit");
            };
            List<WorldCoin> scratch = pitSweepTransaction.scratchSweepCoins;
            FloorSweep(7);
            Check(coinGrants.SequenceEqual(new[] {"team:1:0", "personal:2:2", "team:5:0", "team:6:0"}),
                "snapshot survives dictionary mutation; recheck later terminal/phase; failed grant does not stop iteration");
            Check(pitSweepTransaction.pendingFloorSweepReport.coins == 12
                && pitSweepTransaction.pendingFloorSweepReport.totalItems == 1
                && sweepReports == 1 && sweepLog.EndsWith(" skipped=3", StringComparison.Ordinal),
                "only credits count; meta, throwing grant and rejected zero amount skipped");
            Check(ReferenceEquals(scratch, pitSweepTransaction.scratchSweepCoins) && scratch.Count == 0
                && scratch.Capacity == 64 && pitSweepTransaction.scratchSweepPickups.Count == 0
                && floorSweepSilentDepth == 0 && !pitSweepTransaction.pitSweepInProgress, "same scratch, cleared by transaction finally");
            FloorSweep(7);
            Check(coinGrants.Count == 4 && sweepReports == 1 && pitSweepTransaction.pendingFloorSweepReport.coins == 12,
                "same floor does not repeat credit or report");
        }
        public static string Run()
        {
            int[] three = new int[] {11,12,13};
            Case("items only", 0, three, 0, 0x1c0, 11,12,13);
            Case("keys only", 3, null, 0, 7, Key,Key,Key);
            Case("one key", 1, three, 0, 0x1c1, Key,11,12,13);
            Case("maximum", 6, new int[] {1,2,3,4,5,6,7,8}, 0, 0x3fff, Key,Key,Key,Key,Key,Key,1,2,3,4,5,6,7,8);
            Case("clamped", 7, new int[] {1,2,3,4,5,6,7,8,9}, 0, 0x3fff, Key,Key,Key,Key,Key,Key,1,2,3,4,5,6,7,8);
            Case("duplicates", 0, new int[] {12,12,12}, 0x80, 0x1c0, 12,12);
            Case("partial bits 0,2,6", 3, three, 0x45, 0x1c7, Key,12,13);
            Case("sparse original indices", 0, new int[] {11,-1,13}, 0, 0x140, 11,13);
            new F1RatPitSweep().Retry();
            new F1RatPitSweep().NormalThenCollapse();
            new F1RatPitSweep().MissingAcrossFloors(24, 0, new int[] {21,-1,24}, 0x40, 0x140, 1);
            new F1RatPitSweep().MissingAcrossFloors(Key, 3, null, 1, 7, 2);
            new F1RatPitSweep().FailedCaptureAndAcquisition();
            new F1RatPitSweep().CollapseThenFloor();
            new F1RatPitSweep().RejectedCarryover();
            new F1RatPitSweep().Guards();
            new F1RatPitSweep().FloorCoins();
            CollapseGroundCases();
            return "PASS pit sweep: Rat collapse ground pickup handoff, Punchout and coin projections (C# 5)";
        }
    }
}
$(Get-Content -LiteralPath (Join-Path $PSScriptRoot 'RatCollapseGroundTests.cs') -Raw -Encoding UTF8)
"@

Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
[EtgMultiplayer.F1RatPitSweep]::Run()
