using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        private static int next;
        private readonly int id = ++next;
        public bool destroyed;
        public int GetInstanceID() { return id; }
        public static bool operator ==(Object a, Object b)
        {
            bool an = ReferenceEquals(a, null) || a.destroyed, bn = ReferenceEquals(b, null) || b.destroyed;
            return an || bn ? an == bn : ReferenceEquals(a, b);
        }
        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return id; }
        public static void Destroy(Object value)
        {
            if (ReferenceEquals(value, null)) return;
            value.destroyed = true;
            GameObject go = value as GameObject;
            if (!ReferenceEquals(go, null))
                foreach (Object component in go.components.Values) component.destroyed = true;
        }
    }
    public sealed class GameObject : Object
    {
        internal readonly Dictionary<Type, Object> components = new Dictionary<Type, Object>();
        public T GetComponent<T>() where T : Object
        {
            Object value;
            return components.TryGetValue(typeof(T), out value) ? (T)value : null;
        }
        public T GetOrAddComponent<T>() where T : Object, new()
        {
            T value = GetComponent<T>();
            if (value == null) { value = new T(); components[typeof(T)] = value; }
            return value;
        }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static Vector2 zero { get { return new Vector2(0f, 0f); } }
    }
    public sealed class SpeculativeRigidbody { public int reinitializations; public void Reinitialize() { reinitializations++; } }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public sealed class Transform { public Vector3 position; }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static int Clamp(int v, int lo, int hi) { return Math.Min(Math.Max(lo, v), hi); }
        public static float Clamp(float v, float lo, float hi) { return v < lo ? lo : (v > hi ? hi : v); }
        public static float Max(float a, float b) { return a > b ? a : b; }
        public static int RoundToInt(float f) { return (int)Math.Round(f); }
    }
}

public class PickupObject : UnityEngine.Object
{
    public GameObject gameObject;
    public Transform transform = new Transform();
    public int PickupObjectId = 68;
    public Renderer renderer;
    public tk2dBaseSprite sprite;
    public T GetComponent<T>() where T : UnityEngine.Object { return gameObject != null ? gameObject.GetComponent<T>() : null; }
}
public sealed class CurrencyPickup : PickupObject
{
    public int currencyValue = 1;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public DebrisObject debris;
    public bool IsMetaCurrency, PreventPickup;
}
public static class PickupObjectDatabase
{
    public static PickupObject source;
    public static PickupObject GetById(int id) { return source; }
}
public static class EphemeralObject { public enum EphemeralPriority { Critical } }
public sealed class DebrisObject : UnityEngine.Object
{
    public bool shouldUseSRBMotion, canRotate;
    public float angularVelocity;
    public EphemeralObject.EphemeralPriority Priority;
    public bool Static;
    public static int triggers;
    public void Trigger(Vector3 a, float b, bool c = false) { triggers++; }
}
public sealed class PickupMover : UnityEngine.Object { public bool enabled; }
public sealed class Renderer : UnityEngine.Object { public bool enabled = true; }
public struct Color { public float r, g, b, a; public static Color white { get { return new Color { r = 1f, g = 1f, b = 1f, a = 1f }; } } }
public sealed class tk2dBaseSprite : UnityEngine.Object { public Color color = Color.white; }
public sealed class BankBagItem { public static float cachedCoinLifespan = 15f; }
namespace Dungeonator { public sealed class RoomHandler { } }
public static class SpawnManager
{
    public static GameObject SpawnDebris(GameObject prefab, Vector3 position, Quaternion rotation)
    {
        GameObject go = new GameObject();
        CurrencyPickup pickup = new CurrencyPickup { gameObject = go, currencyValue = 1, PickupObjectId = 68 };
        go.components[typeof(CurrencyPickup)] = pickup;
        go.components[typeof(DebrisObject)] = new DebrisObject();
        return go;
    }
}

public sealed class Consumables { public int Currency; }
public sealed class PlayerController
{
    public Consumables carriedConsumables = new Consumables();
    public void SetInputOverride(string name) { }
}
public sealed class GameManager
{
    public static GameManager Instance = new GameManager();
    public bool IsFoyer, IsLoadingLevel;
    public PlayerController PrimaryPlayer = new PlayerController();
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class Peer { internal int assignedSlot = 1; internal PeerHandle handle = new PeerHandle { id = 1 }; internal Guid incarnationId = Guid.NewGuid(); }
        private sealed class RecoveryJournalStub { public bool ended; }
        private sealed class FakeStateCoalescer { public void Clear() { } }
        private static void ResetCoinPickupLatch(CurrencyPickup pickup) { }

        private const uint Magic = WireProtocol.Magic;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private const byte MsgCoinAck = 0x1E, MsgCoinResult = 0x1F, MsgCoinRemove = 0x21;
        private const int CoinBaselineTerminalSize = 9;
        private const byte AckInMemory = 0, AckDurable = 1, AckRecoverRequired = 2;

        private readonly RecoveryReadiness recoveryReadiness = new RecoveryReadiness();
        private readonly IncomeLedger incomeLedger = new IncomeLedger();
        private readonly CoinTerminalLedger coinTerminals = new CoinTerminalLedger();
        private readonly FakeStateCoalescer stateCoalescer = new FakeStateCoalescer();
        private readonly Peer peer = new Peer();
        private readonly PeerHandle manualPeer = new PeerHandle { id = 1 };
        private readonly List<byte[]> sent = new List<byte[]>();

        private Guid wireSessionId = Guid.NewGuid(), runId = Guid.NewGuid(), runBranchId = Guid.Empty;
        private Guid participantId = Guid.NewGuid(), incomeBranchAuthority = Guid.Empty;
        private Guid incomeBaselineId;
        private RecoveryBaseline incomeInstalledNamespace;
        private uint localOriginBinding = 1;
        private bool listenFailed;
#if !COIN_AUTHORITY
        private uint sessionEpoch = 1;
        private bool hosting, sessionStarted;
        private int myFloor = 1, hostFloorCounter = 1;
        private byte mySlot = 1;
#endif
        private bool IsClient { get { return !hosting; } }
        private int hostSeed = 111, sessionSeedCache = 111, lastFollowedFloor = 1;
        private byte clientArkReset;
        private float followLoadTimer = -1f, startLoadTimer = -1f, floorReadySendTimer;
        private float lobbyLoadDeadline, lobbyLoadStartedAt;
        private int lobbyLoadMembers;
        private bool lobbyGameplayBegun, lobbyGameplayBeginSeen, hasPendingRoomSeal;
        private bool clientHostResumeRequired, clientRecoveryApplied, pendingStartSeen;
        private uint clientRecoveryCompletedEpoch, clientHostResumeCompletedEpoch;
        private FloorDescriptor currentFloorDescriptor, clientLoadingFloor;
#if COIN_RECOVERY
        private sealed class ClientRecoveryJournal { public bool ended; public uint epoch; }
        private sealed class ClientRecoveryHandshake { }
        private bool recoverySelectingCharacter;
        private void ResetClientHostContinuation() { clientHostResumeRequired = false; clientHostResumeCompletedEpoch = 0; }
        private void ReleaseRecoveryProtection() { }
#else
        private bool clientRecoveryRequired;
        private RecoveryJournalStub pendingClientJournal;
        private void ResetClientRecoveryForEpoch(uint epoch) { clientRecoveryRequired = clientHostResumeRequired = clientRecoveryApplied = false; }
#endif
        private PlayerController networkRestartLockedPlayer;
        private bool networkRestartInputHeld, localSessionLeftNatively, nativeSessionExitTeardownPending;
#if !COIN_CONNECTION
        private float sinceLastRx;
        private LinkState link;
        private enum LinkState { Idle, Listening }
#endif

        // The runner projects the product gate beside the flattened currency fields.
        private EtgMultiplayerPlugin currencyState { get { return this; } }
        private bool incomePersistPending, incomePersistInFlight;
        private int incomePersistAttempts;
        private float incomePersistAt, coinBaselineRequestAt, coinSnapshotAt;
        private long incomeBaselineCancels, incomeProtocolErrors, incomeStaleBranchRejects,
            incomeCoveredDuplicates, incomeAppliedCommits, incomePendingNotReady,
            incomeRecoverRequired, incomeAppliedDelta, incomeBaselineRelabels,
            incomeBaselineInstalls, coinTerminalCapacityHolds, liveBaselineCoins,
            liveBaselineInstalls, metaReplicasMade, coinSourceMisses, coinTerminalStaleRejects;
        private int acknowledgements, needBaselineRequests;
        private byte lastAckState;
        // Spawn guard comes from the production projection in the runner.
        private static string groundLootTracePath;
        private static long groundLootTraceLines;

        private WalletApplication LocalWallet()
        {
            WalletApplication current;
            if (!incomeWallets.TryGetValue(participantId, out current))
            {
                current = new WalletApplication();
                current.Reset(participantId, CurrentBranchId());
                incomeWallets[participantId] = current;
            }
            return current;
        }
        private Guid CurrentBranchId() { return runBranchId != Guid.Empty ? runBranchId : runId; }
        private Guid IncomeBranch() { return IsClient && incomeBranchAuthority != Guid.Empty ? incomeBranchAuthority : CurrentBranchId(); }
        private bool ExplicitFloorRecoveryReady() { return true; }
        private static bool IsFinite(float v) { return !float.IsNaN(v) && !float.IsInfinity(v); }
        private static void LogBoth(string message) { }
        private static void SweepTrace(string line) { }
        private void WaitForIncomeRecoveryWrite() { }
        private void RequestIncomePersist() { }
        private void SendIncomeAck(ulong sequence, byte state)
        {
            acknowledgements++;
            lastAckState = state;
            if (state == AckNeedBaseline) needBaselineRequests++;
        }
        private Peer FindPeerBySlot(int slot) { return hosting && slot == peer.assignedSlot ? peer : null; }
        private void QueueCoinBaseline(Peer target) { }
        private void TryRolloverHostCoins() { }
        private CurrencyPickup CoinPickupFromWire(ushort id) { return id == 68 ? PickupObjectDatabase.GetById(68) as CurrencyPickup : null; }
        private static void QueueLocalDroppedItem(PickupObject item) { }
        private void SyncMetaPickupFloorAppearance(CurrencyPickup pickup) { }
        private SendResult TrySendTo(byte[] packet, PeerHandle destination) { sent.Add(packet); return SendResult.Sent; }
        private SendResult SendTo(byte[] packet, PeerHandle destination) { sent.Add(packet); return SendResult.Sent; }

        // Trivial unrelated lifecycle stubs referenced by ApplyRecoveryFloor / ResetLocalSessionState
        private void TraceFloorTransition(string stage, bool force) { }
        private void BeginBlankFloorNamespace(int from, int to) { }
        private void ResetHeartStorageFloor() { }
        private bool clientHotJoinWarpPending;
        private int clientHotJoinWarpFloor;
        private void ResetHeartStorageSession() { }
        private void ReleaseClientCheckpoint() { }
        private void ResetPitSweepFloorState(bool all) { }
        private void ClearTimedOutFloorGate() { }
        private void ResetGoopWireSession() { }
        private void ResetSharedKeysForNewRun() { }
        private void ResetBlankBossCapForNewRun() { }
        private void ResetBlankBossCapForNewFloor(int floor) { }
        private void AdvanceSharedKeysFloor(int floor) { }
        private void ResetRemotePoseState(string reason) { }
        private void ResetCombatSession() { }
        private void ResetFloorDescriptors() { clientLoadingFloor = null; }
        private void ResetSequentialPastQueue(bool includeHold = false) { }
        private void ResetMapTeleportPending() { }
        private byte lobbyRules;
        private static class FoyerLobbyRules { public const byte RuleFriendlyGoopDamage = 0x02; }
        private readonly Dictionary<int, int> personalGunSelectSources = new Dictionary<int, int>();
        private readonly Dictionary<int, float> peerFloorMismatchSince = new Dictionary<int, float>();
        private readonly HashSet<Guid> hostCommittedRecoveryJournals = new HashSet<Guid>();
        private static class PastSceneVisual { public static void ClearShaderCache() { } }
        private void ResetIdentityAnnouncements() { }
        private void OnCultistSessionLeftInFoyer() { }
        private void RotateConnectionProcessId(string reason) { }
        private readonly List<int> pendingPersonalCoinCredits = new List<int>();
        private sealed class PersonalCoinCreditDedupStub { public void Reset(Guid branchId) { } }
        private readonly PersonalCoinCreditDedupStub personalCoinCreditDedup = new PersonalCoinCreditDedupStub();
        private Vector2 CoinCollectorPosition(byte slot, Vector2 fallback) { return fallback; }
        private bool IsPlayerInSameRoomAsPoint(byte slot, Vector2 point) { return true; }
        private bool SameRoomAsSlot(int slot, Vector2 point) { return true; }
        private Dungeonator.RoomHandler CoinAttractRoomAt(Vector2 point) { return null; }
        private int hostDeferredPersonalCurrency;
        private readonly HashSet<int> personalSpawnedCoinIds = new HashSet<int>();
        private int coinAttractSnapshotFrame = -1;
        private readonly int[] hostRecentTeamMints = new int[64];
        private int hostRecentTeamMintCursor;
        private void PrepareCoopFloorLoad(int floor) { }
        private void ClearClientInventoryPreparation() { }
        private System.Collections.IEnumerator PrepareLocalClone(int floor, byte cloneSlot) { return null; }
        private void BeginLocalClone(int floor, byte selected) { }
        private void StartCoroutine(object routine) { }
        private void ClearEnemies() { }
        private void BeginClientFloorTiming(FloorDescriptor floor) { }
        private void HoldLobbyLoadInput() { }
        private void ReleaseLobbyLoadInput() { }
        private void BeginClientFloorWait(FloorDescriptor floor) { }
        private void InvalidateRemoteFloorPosition() { }
        private void BeginFloorTransitionTrace(FloorDescriptor floor) { }
        private void RetireSessionRecovery() { }
        private void ClearHostChestCarries() { }
        private void CloseCrestConversation(object value) { }
        private readonly object crestConversation = null;
        private void TickNpcResponses(bool force) { }
        private void TickNpcConversationLocks(bool force) { }
        private void ResetNpcContributions() { }
        private void ResetNpcGunActions() { }
        private void ResetNpcShopRecovery() { }
        private void ResetNpcWinchesterGames() { }
        private void ClearPeerState() { }
        private void ClearManualPeer() { }
        private void RefreshHuntProgressRun() { }
        private void RefreshEnemyKillProgressRun() { }
        private void RefreshBossFlagProgressRun() { }

        private static int checks, failures;
        private static void Check(bool ok, string label)
        {
            checks++;
            if (!ok) failures++;
            Console.WriteLine((ok ? "PASS " : "FAIL ") + label);
        }

        private static EtgMultiplayerPlugin CreateClient(uint epoch = 1)
        {
            GameManager.Instance = new GameManager();
            PickupObjectDatabase.source = new CurrencyPickup { PickupObjectId = 68, currencyValue = 1 };
#if COIN_AUTHORITY
            var client = new EtgMultiplayerPlugin();
            client.sessionAuthority.PrepareJoin();
            client.sessionAuthority.AssignSlot(1);
            client.sessionAuthority.AcceptClientEpoch(epoch);
            client.sessionAuthority.PublishClientFloor(1);
#else
            var client = new EtgMultiplayerPlugin { hosting = false, sessionStarted = true, sessionEpoch = epoch, myFloor = 1, lastFollowedFloor = 1, mySlot = 1 };
#endif
#if COIN_CONNECTION
            // The client has just received the host handshake. A fresh core starts stale (999s).
            client.connectionState.SetLink(LinkState.Connected);
            client.connectionState.ResetSinceLastRx();
#endif
            return client;
        }

        private static EtgMultiplayerPlugin CreateHost(Guid branch, uint epoch = 1)
        {
#if COIN_AUTHORITY
            var host = new EtgMultiplayerPlugin { runBranchId = branch };
            host.sessionAuthority.RestoreHost();
            host.sessionAuthority.InstallEpoch(epoch);
            host.sessionAuthority.PublishHostFloor(1);
#else
            var host = new EtgMultiplayerPlugin { hosting = true, sessionStarted = true, sessionEpoch = epoch, hostFloorCounter = 1, runBranchId = branch };
#endif
            host.incomeLedger.Reset(branch);
            host.BeginRecoveryBarrier("host-start", 1);
            host.TickRecoveryBarrier();
            return host;
        }

        private static byte[] MakeGrantPacket(EtgMultiplayerPlugin host, uint coinId, int amount, uint ordinal)
        {
            uint hash = CommitContentHash(host.IncomeBranch(), host.incomeLedger.CommitSeq + 1UL,
                host.incomeLedger.TotalCommitted + amount, coinId, coinId, ordinal);
            IncomeCommit commit;
            if (!host.incomeLedger.TryCommit(amount, coinId, 0, new CoinOrigin(coinId, ordinal), hash, out commit))
                throw new InvalidOperationException("Host commit failed for coin " + coinId);
            host.coinTerminals.MarkTerminal(coinId, CoinTerminalState.Collected, ordinal);
            commit.TerminalRevision = host.coinTerminals.RevisionOf(coinId);
            return host.BuildCoinGrant(commit, amount);
        }

        private static byte[] MakeCoinSpawnPacket(EtgMultiplayerPlugin host, uint coinId, uint revision)
        {
            byte[] packet = new byte[CoinSpawnPacketSize];
            Array.Copy(BitConverter.GetBytes(Magic), 0, packet, 0, 4);
            packet[4] = MsgCoinSpawn;
            packet[5] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(coinId), 0, packet, 6, 4);
            Array.Copy(BitConverter.GetBytes((ushort)68), 0, packet, 10, 2);
            Array.Copy(BitConverter.GetBytes((ushort)1), 0, packet, 12, 2);
            Array.Copy(BitConverter.GetBytes(revision), 0, packet, 22, 4);
            Array.Copy(BitConverter.GetBytes((ulong)coinId), 0, packet, 26, 8);
            Array.Copy(BitConverter.GetBytes(1u), 0, packet, 34, 4);
            return host.StampCoinPacket(packet);
        }

#if COIN_DIFFICULTY
        // ApplyRecoveryFloor validates the serialized difficulty block before changing sessions.
        private static void PrepareDifficulty(FloorDescriptor floor)
        {
            RunDifficultyRules rules = RunDifficultyRules.CreateNormal();
            rules.ActiveFloorPlayerCount = 2;
            floor.pendingDifficultyPacket = new byte[28 + DifficultyRulesWire.ByteLength];
            DifficultyRulesWire.Write(floor.pendingDifficultyPacket, 28, rules);
        }
#endif

        public static int Main()
        {
            // 1. Exact 20261130-2 scenario: Run 1 leaves 222 terminal entries -> Run 2 starts via ApplyRecoveryFloor(restart=false, resume=false)
            Guid branch1 = Guid.NewGuid();
            Guid branch2 = Guid.NewGuid();
            EtgMultiplayerPlugin host1 = CreateHost(branch1, 1);
            EtgMultiplayerPlugin host2 = CreateHost(branch2, 2);
            EtgMultiplayerPlugin client = CreateClient(1);
            client.runBranchId = branch1;
            client.LocalWallet().Reset(client.participantId, branch1);
            client.HandleCoinBaseline(host1.BuildCoinBaseline());
            client.TickRecoveryBarrier();
            for (uint id = 1; id <= 222; id++)
                client.HandleCoinGrant(MakeGrantPacket(host1, id, 1, id));
            Check(client.coinTerminals.Count == 222 && client.LocalWallet().InMemoryAppliedEarned == 222
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 222,
                "run1-accumulates-222-coin-terminals");

            // Normal foyer start for Run 2 (newSession=true, restart=false, resume=false)
            FloorDescriptor run2Floor = new FloorDescriptor { generation = 1, epoch = 2, seed = 222, scene = "tt_castle", nextIndex = 1, restart = false, resume = false };
#if COIN_DIFFICULTY
            PrepareDifficulty(run2Floor);
#endif
            client.ApplyRecoveryFloor(run2Floor);
            client.lastFollowedFloor = 1;
            client.followLoadTimer = -1f;
            client.pendingStartSeen = false;
            Check(client.coinTerminals.Count == 0 && client.coinNamespace == 1
                && client.LocalWallet().InMemoryAppliedCommit == 0 && client.LocalWallet().InMemoryAppliedEarned == 0,
                "apply-recovery-floor-new-session-resets-income-and-222-terminals");

            client.HandleCoinBaseline(host2.BuildCoinBaseline());
            client.TickRecoveryBarrier();
            Check(client.incomeBaselineInstalled && client.liveCoinsInstalled && client.recoveryReadiness.GameplayAllowed,
                "run2-empty-baseline-installs-cleanly");

            // Repro exact conflicting revision + state on coinId 1..3 + fresh HandleCoinSpawn(coinId=1..3)
            for (uint id = 1; id <= 3; id++)
            {
                host2.coinTerminals.MarkGrounded(id, 0u);
                uint spawnRev = host2.coinTerminals.RevisionOf(id);
                client.HandleCoinSpawn(MakeCoinSpawnPacket(host2, id, spawnRev));
                uint hash = CommitContentHash(host2.IncomeBranch(), host2.incomeLedger.CommitSeq + 1UL,
                    host2.incomeLedger.TotalCommitted + 1, id, id, id + 10u);
                IncomeCommit commit;
                host2.incomeLedger.TryCommit(1, id, 0, new CoinOrigin(id, id + 10u), hash, out commit);
                host2.coinTerminals.MarkTerminal(id, CoinTerminalState.Collected, commit.CommitSeq);
                commit.TerminalRevision = host2.coinTerminals.RevisionOf(id);
                client.HandleCoinGrant(host2.BuildCoinGrant(commit, 1));
            }
            Check(client.LocalWallet().InMemoryAppliedCommit == 3 && client.LocalWallet().InMemoryAppliedEarned == 3
                && client.coinTerminals.Count == 3 && client.coinTerminalStaleRejects == 0
                && client.coinTerminalCapacityHolds == 0 && client.needBaselineRequests == 0
                && client.incomeBaselineInstalled && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 225,
                "run2-grants-and-spawns-credit-without-conflict-or-baseline-loop");

            // 2. Session exit via ResetLocalSessionState() clears coinTerminals, coinNamespace, claims & authority
            client.coinNamespace = 3;
            client.clientClaims[99u] = new CoinClaimTransaction { CoinId = 99u };
            client.worldCoins[99u] = new WorldCoin { coinId = 99u };
            client.ResetLocalSessionState();
            Check(client.coinTerminals.Count == 0 && client.coinNamespace == 1 && client.clientClaims.Count == 0
                && client.worldCoins.Count == 0 && !client.incomeBaselineInstalled && client.incomeBranchAuthority == Guid.Empty
                && client.LocalWallet().InMemoryAppliedCommit == 0,
                "reset-local-session-state-clears-income-and-coin-namespace");

            // 3. Cross-branch defensive fallback WITHOUT calling ResetIncomeState(), even after coinNamespace rolled over to 2
            Guid branchA = Guid.NewGuid();
            Guid branchB = Guid.NewGuid();
            EtgMultiplayerPlugin hostA = CreateHost(branchA, 10);
            EtgMultiplayerPlugin hostB = CreateHost(branchB, 11);
            EtgMultiplayerPlugin cross = CreateClient(10);
            cross.LocalWallet().Reset(cross.participantId, branchA);
            cross.HandleCoinBaseline(hostA.BuildCoinBaseline());
            cross.TickRecoveryBarrier();
            for (uint id = 1; id <= 5; id++)
                cross.HandleCoinGrant(MakeGrantPacket(hostA, id, 2, id * 3u));
            cross.coinNamespace = 2; // simulate Run 1 / prior rollover before host continuation or direct jump
            cross.clientClaims[77u] = new CoinClaimTransaction { CoinId = 77u };
            cross.announcedCoins[77u] = new AnnouncedCoin { token = 77u, adoptedCoinId = 77u, adoptedRevision = 9u };
            cross.coinFlights.Add(new CoinFlight { coin = new WorldCoin { coinId = 77u } });

            // Host B sends generation=1 baseline on branchB
            byte[] bEmptyBaseline = hostB.BuildCoinBaseline(); // generation == 1
#if COIN_AUTHORITY
            cross.sessionAuthority.AcceptClientEpoch(11);
#else
            cross.sessionEpoch = 11;
#endif
            cross.HandleCoinBaseline(bEmptyBaseline);
            cross.TickRecoveryBarrier();
            Check(cross.incomeBaselineInstalled && cross.coinNamespace == 1 && cross.coinTerminals.Count == 0
                && cross.clientClaims.Count == 0 && cross.announcedCoins[77u].adoptedCoinId == 0u
                && cross.coinFlights.Count == 0 && cross.LocalWallet().BranchId == branchB && cross.incomeBranchAuthority == branchB,
                "cross-branch-baseline-gen1-breaks-through-old-gen2-and-clears-terminals");

            cross.HandleCoinGrant(MakeGrantPacket(hostB, 1u, 5, 99u));
            cross.HandleCoinGrant(MakeGrantPacket(hostB, 2u, 5, 100u));
            Check(cross.LocalWallet().InMemoryAppliedCommit == 2 && cross.LocalWallet().InMemoryAppliedEarned == 10
                && cross.needBaselineRequests == 0 && cross.incomeBaselineInstalled,
                "cross-branch-grants-with-old-coinids-apply-cleanly");

            // 4. Same-branch invariants intact: lower generation rejected; conflicting revision fails TryPrepareBaseline
            cross.coinNamespace = 3;
            cross.HandleCoinBaseline(hostB.BuildCoinBaseline(null, 2)); // same branchB, gen 2 < 3
            Check(cross.coinNamespace == 3, "same-branch-lower-generation-baseline-still-ignored");

            // Conflicting terminal on same branchB cannot overwrite authoritative terminal revision
            CoinTerminalLedger badSameBranch = CoinTerminalLedger.CreateNamespace();
            badSameBranch.MarkTerminal(1u, CoinTerminalState.Collected, 555u); // differs from rev=99 on branchB
            byte[] conflictPacket = hostB.BuildCoinBaseline(badSameBranch, 3);
            int acksBefore = cross.needBaselineRequests;
            cross.HandleCoinBaseline(conflictPacket);
            Check(!cross.incomeBaselineInstalled && cross.needBaselineRequests == acksBefore + 1
                && cross.lastAckState == AckNeedBaseline,
                "same-branch-terminal-revision-conflict-still-rejected");

            // 5. floor.resume == true in ApplyRecoveryFloor keeps incomeWalletRestored intact & adopts cross-branch without double-credit
            EtgMultiplayerPlugin resumed = CreateClient(20);
            resumed.LocalWallet().Reset(resumed.participantId, branchA);
            resumed.LocalWallet().AdoptBaseline(4, 40, Guid.NewGuid());
            resumed.SetWalletRestored(true);
            GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency = 40;
            resumed.coinTerminals.MarkTerminal(1u, CoinTerminalState.Collected, 10u);
            FloorDescriptor resumeFloor = new FloorDescriptor { generation = 2, epoch = 21, seed = 333, scene = "tt_cathedral", nextIndex = 2, restart = false, resume = true };
#if COIN_DIFFICULTY
            PrepareDifficulty(resumeFloor);
#endif
            resumed.ApplyRecoveryFloor(resumeFloor);
            resumed.lastFollowedFloor = 2;
            resumed.followLoadTimer = -1f;
            resumed.pendingStartSeen = false;
            Check(resumed.incomeWalletRestored && resumed.LocalWallet().InMemoryAppliedEarned == 40,
                "apply-recovery-floor-resume-preserves-restored-wallet");

            // Host resumes on branchB with cumulative=40; cross-branch baseline replaces stale coinTerminals without re-crediting 40
            EtgMultiplayerPlugin hostResume = CreateHost(branchB, 21);
            IncomeCommit priorCommit;
            uint priorHash = CommitContentHash(branchB, 1, 40, 1u, 1u, 1u);
            hostResume.incomeLedger.TryCommit(40, 1u, 0, new CoinOrigin(1u, 1u), priorHash, out priorCommit);
            hostResume.coinTerminals.MarkTerminal(1u, CoinTerminalState.Collected, 1u); // rev 1 < client's old branchA rev 10
            resumed.HandleCoinBaseline(hostResume.BuildCoinBaseline());
            resumed.TickRecoveryBarrier();
            Check(resumed.incomeBaselineInstalled && resumed.LocalWallet().BranchId == branchB
                && resumed.LocalWallet().InMemoryAppliedEarned == 40
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 40
                && resumed.coinTerminals.RevisionOf(1u) == 1u,
                "resume-cross-branch-baseline-replaces-terminals-without-double-credit");

            Console.WriteLine("CROSS_SESSION_COIN_RESET checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
