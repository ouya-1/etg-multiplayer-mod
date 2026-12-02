using System;
using System.Collections.Generic;

// Native rendering/lifetime stand-ins only; claim/retry/remove decisions are extracted product code.
namespace UnityEngine
{
    public static class Object
    {
        public static void Destroy(EtgMultiplayer.GameObject value) { value.destroyed = true; }
    }
}
namespace EtgMultiplayer
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static Vector2 zero { get { return new Vector2(0f, 0f); } }
        public static float Distance(Vector2 a, Vector2 b) { return (float)Math.Sqrt((a - b).sqrMagnitude); }
        // #239 A: the shared attract strategy measures plain distances; no other Unity surface is needed.
        public static Vector2 Lerp(Vector2 from, Vector2 to, float t)
        { return new Vector2(from.x + (to.x - from.x) * t, from.y + (to.y - from.y) * t); }
        public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
    }
    public static class Time { public static float unscaledTime; }
    public static class Mathf { public static int Clamp(int x, int min, int max) { return Math.Max(min, Math.Min(max, x)); } }
    // #239 R1: the claim check reads the live transform, so the stub needs one.
    // Unity converts Vector3 to Vector2 implicitly; here the pose is already a Vector2.
    public class Transform { public Vector2 position; }
    // #239 A: the reject line reports whether this process's coin carries the native magnet; the
    // fixture does not need a real component graph, only the same call shape.
    public class PickupMover { public bool enabled = true; }
    public class CoinRenderer { public bool enabled = true; }
    public static class BankBagItem { public const float cachedCoinLifespan = 6f; }
    public class GameObject { public bool destroyed; }
    public class Sprite { public string name = "coin"; }
    public class SpeculativeRigidbody { public Vector2 Velocity; }
    public class DebrisObject { public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody(); }
    public static class AkSoundEngine { public static void PostEvent(string name, GameObject value) { } }
    public class CurrencyPickup
    {
        private static int nextId;
        private readonly int id = ++nextId;
        public int GetInstanceID() { return id; }
        public bool PreventPickup;
        public GameObject gameObject = new GameObject();
        public Sprite sprite;
        public CoinRenderer renderer;
        public string overrideBloopSpriteName;
        public DebrisObject debris;
        public Transform transform = new Transform();
        private bool m_hasBeenPickedUp;
        public void Touch() { m_hasBeenPickedUp = true; }
        public bool Latched { get { return m_hasBeenPickedUp; } }
        public T GetComponent<T>() where T : class { return null; }
    }
    public class CarriedConsumables { public int Currency; }
    public class PlayerController
    {
        public Vector2 CenterPosition;
        public CarriedConsumables carriedConsumables;
        public GameObject gameObject = new GameObject();
        public void BloopItemAboveHead(Sprite sprite, string name) { }
    }
    public class GameManager
    {
        public static readonly GameManager Instance = new GameManager();
        public static bool HasInstance { get { return true; } }
        public PlayerController PrimaryPlayer;
    }
    public struct PeerHandle { public bool IsValid; }
    public class Peer
    {
        public int assignedSlot, floor;
        public bool hasPos;
        public Vector2 lastPos;
        public float poseUpdatedAt;
        public PeerHandle handle;
        public Guid incarnationId;
        public uint originBinding = 17;
    }
    public class RecoveryReadinessStub
    {
        public bool GameplayAllowed;
        public void CancelInstall(string reason) { GameplayAllowed = false; }
    }
    public partial class EtgMultiplayerPlugin
    {
        private bool IsClient, hosting, down;
        private uint currentEnvelopeBinding = 17;
        private bool sessionStarted = true, incomeBaselineInstalled = true, liveCoinsInstalled = true;
        private readonly RecoveryReadinessStub recoveryReadiness = new RecoveryReadinessStub();
        private float coinBaselineRequestAt, coinSnapshotAt, coinExpiryScanAt, coinSpawnResendAt;
        private int clientWalletPersistValue = int.MinValue;
        private long walletPersistAfterLocalChange, incomeDeliveriesAbandoned, incomeDeliveriesRetired,
            metaGhostTouches, metaCoinClaimsSent, metaCoinsCollectedNative, metaClaimResendsSent,
            metaClaimsSettled, metaClaimsStarved, coinRemoveResendsSent, coinAnnounceStarved,
            coinAnnounceRetries, coinSpawnResends, coinTerminalStaleRejects;
        private readonly Dictionary<int, uint> coinIdByObject = new Dictionary<int, uint>();
        private readonly Dictionary<uint, MetaClaimResend> metaClaimResends = new Dictionary<uint, MetaClaimResend>();
        private readonly HashSet<uint> localCollectedMetaCoins = new HashSet<uint>();
        private readonly Dictionary<uint, CoinRemoveResend> coinRemoveResends = new Dictionary<uint, CoinRemoveResend>();
        private readonly Dictionary<ulong, PendingIncomeCommit> pendingIncomeCommits = new Dictionary<ulong, PendingIncomeCommit>();
        private readonly Dictionary<uint, AnnouncedCoin> announcedCoins = new Dictionary<uint, AnnouncedCoin>();
        private readonly List<CoinFlight> coinFlights = new List<CoinFlight>();
        private int baselineRequests;
        private int mySlot = 1, myFloor = 1;
        private uint nextCoinClaimId = 1;
        private uint nextCoinId = 1;
        private PeerHandle manualPeer = new PeerHandle { IsValid = true };
        private int coinClaimLogBurst;
        private float coinClaimLogNextAt;
        // Baseline harness gap (pre-existing at 0ff1a2d): GrantTeamIncome's terminal branch reads
        // these two symbols, but the fixture never stubbed them, so the extracted compile failed
        // before any #239 A work. Stubbed here; no assertion is touched.
        private long coinTerminalCapacityHolds;
        private void TryRolloverHostCoins() { }
        // #239 A: the accepted-claim distance evidence (extracted product method) reads/writes these.
        private readonly float[] coinClaimAcceptDistances = new float[32];
        private int coinClaimAcceptRing;
        private long coinClaimAcceptCount;
        private float coinClaimAcceptDistanceMax = -1f;
        private float coinClaimAcceptDistanceLast = -1f;
        // Coin namespace helpers live in their own product file; the extracted claim handlers only
        // need their call shape here (the registration direction is a dependency, not the unit).
        private bool AcceptCoinPacket(ref byte[] packet) { return true; }
        private bool AcceptCoinPacket(ref byte[] packet, Peer peer) { return true; }
        private bool AcceptCoinPacket(ref byte[] packet, Peer peer, bool acknowledgement) { return true; }
        private byte[] StampCoinPacket(byte[] payload) { return payload; }
        private byte[] StampCoinPacket(byte[] payload, ulong generation) { return payload; }
        private long coinClaimMismatched, coinClaimDuplicatesAnswered, coinClaimsReceived,
            coinClaimStalePoseAccepts, coinCollectRejects, metaCoinClaimsServed, coinClaimTerminalRejects, coinClaimRejects,
            coinClaimStarved, coinClaimRetries, coinClaimGoneRejects, coinClaimLateAccepts;
        private readonly Dictionary<uint, WorldCoin> worldCoins = new Dictionary<uint, WorldCoin>();
        private readonly Dictionary<uint, CoinClaimTransaction> clientClaims = new Dictionary<uint, CoinClaimTransaction>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly CoinTerminalLedger coinTerminals = new CoinTerminalLedger();
        private readonly CoinClaimRegistry coinClaims = new CoinClaimRegistry();
        private readonly IncomeLedger incomeLedger = new IncomeLedger();
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly List<string> logs = new List<string>();
        private int finishes, removals, applies;
        private static readonly Guid branch = new Guid("ec8fb26a-c48d-4a0c-9fa0-e20e25b00994");
        private static readonly System.Reflection.FieldInfo CoinPickupLatch = typeof(CurrencyPickup).GetField(
            "m_hasBeenPickedUp", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        private static bool IsFinite(float n) { return !float.IsNaN(n) && !float.IsInfinity(n); }
        private bool IsCoopDown(int slot) { return down; }
        private Guid IncomeBranch() { return branch; }
        private static uint CommitContentHash(Guid b, ulong seq, long total, uint coin, ulong source, uint ordinal) { return 1; }
        private void SendWorldPacket(byte[] packet, PeerHandle peer) { sent.Add(packet); }
        private void BroadcastRunPacket(byte[] packet) { sent.Add(packet); }
        private void LogBoth(string text) { logs.Add(text); }
        private byte[] BuildCoinGrant(IncomeCommit commit, int amount) { return new byte[1]; }
        private void RegisterPendingIncomeCommit(IncomeCommit commit, byte[] packet) { }
        private void ApplyIncomeCommit(IncomeCommit commit, bool host) { applies++; }
        // Unrelated tick/native seams; the recovery fixture has no announcements or active flights.
        private void TickCoinAttract(float now) { }
        private void TickIncomePersist(float now) { }
        private void TickCoinBaselineTransfers(float now) { }
        private bool PersistClientRecovery() { return true; }
        private bool clientRecoveryDirty;
        private void MarkClientRecoveryDirty() { clientRecoveryDirty = true; }
        private void GrantPersonalCoinReturn(WorldCoin coin, byte slot, uint claimId, PeerHandle claimant)
        { throw new InvalidOperationException("Shared coin fixture does not award a personal return"); }
        private void RequestIncomeBaseline(string reason)
        {
            if (Time.unscaledTime < coinBaselineRequestAt) return;
            coinBaselineRequestAt = Time.unscaledTime + CoinBaselineRequestSeconds;
            baselineRequests++;
        }
        private Peer FindPeerBySlot(int slot) { Peer peer; return remotePlayers.TryGetValue(slot, out peer) ? peer : null; }
        private void SendRunPacket(byte[] packet, PeerHandle peer) { sent.Add(packet); }
        private const int CoinSpawnPacketSize = 42;
        private const byte MsgCoinSpawn = 0x40;
        private byte[] BuildCoinAnnounce(AnnouncedCoin coin, CurrencyPickup pickup) { throw new Exception("Unexpected announce"); }
        private byte[] BuildCoinSpawn(WorldCoin coin)
        {
            byte[] packet = new byte[CoinSpawnPacketSize];
            packet[4] = MsgCoinSpawn;
            Array.Copy(BitConverter.GetBytes(coin.coinId), 0, packet, 6, 4);
            return packet;
        }
        private byte[] BuildCoinLedger(IncomeCommit commit) { return new byte[] { 0, 0, 0, 0, 0x45, 0 }; }
        private bool TryExpireWorldCoin(WorldCoin coin, bool announce) { throw new Exception("Unexpected native expiry"); }
        private void RetireCoinView(WorldCoin coin) { throw new Exception("Unexpected flight retirement"); }
        private Vector2 CoinCollectorPosition(byte slot, Vector2 fallback) { return fallback; }
        private static long groundLootTraceLines;
        private static string groundLootTracePath;
        private static void SweepTrace(string text) { }
        private void BroadcastWorldPacket(byte[] packet)
        {
            if (packet[4] == MsgCoinRemove) removals++;
            sent.Add(packet);
        }
        private void StartCoinFlight(uint id, byte slot) { finishes++; }
        private static int checks;
        private static void Check(bool pass, string name)
        {
            checks++;
            Console.WriteLine((pass ? "PASS " : "FAIL ") + name);
            if (!pass) throw new Exception(name);
        }
        private static EtgMultiplayerPlugin New(bool client)
        {
            Time.unscaledTime = 100f;
            GameManager.Instance.PrimaryPlayer = new PlayerController { CenterPosition = new Vector2(1, 2) };
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin { IsClient = client, hosting = !client };
            p.incomeLedger.Reset(branch);
            return p;
        }
        private WorldCoin Coin(uint id)
        {
            WorldCoin coin = new WorldCoin { coinId = id, amount = 5, floor = 1, phase = CoinPhaseGrounded,
                revision = 1, sourceEventId = id, pickup = new CurrencyPickup(), position = new Vector2(1, 2) };
            coin.pickup.transform.position = coin.position;
            worldCoins.Add(id, coin);
            coinIdByObject.Add(coin.pickup.GetInstanceID(), id);
            coinTerminals.MarkGrounded(id, 1);
            return coin;
        }
        private CoinClaimTransaction Start(WorldCoin coin)
        {
            coin.pickup.Touch();
            BeginLocalCoinClaim(coin, new PlayerController { CenterPosition = coin.position });
            foreach (CoinClaimTransaction txn in clientClaims.Values) if (txn.CoinId == coin.coinId) return txn;
            return null;
        }
        private void Answer(CoinClaimTransaction txn, byte outcome, uint coinId, ulong seq)
        {
            HandleCoinResult(BuildCoinResult(new CoinClaimResult { ClaimId = txn.ClaimId, CoinId = coinId,
                Outcome = outcome, ResultRevision = 1, CommitSeq = seq }));
        }
        private static void MetaPersonalMultiPlayerPickup()
        {
            string label = "meta personal-pickup";
            EtgMultiplayerPlugin authority = New(false);
            EtgMultiplayerPlugin claimant = New(true);
            EtgMultiplayerPlugin observer = New(true);
            WorldCoin hostCoin = authority.Coin(30), localCoin = claimant.Coin(30), shownCoin = observer.Coin(30);
            hostCoin.isMeta = localCoin.isMeta = shownCoin.isMeta = true;
            hostCoin.spawnedAt = Time.unscaledTime;

            // Ghost touch on native meta pickup does not collect and resets latch.
            localCoin.pickup.Touch();
            claimant.OnNativeMetaPickup(localCoin.pickup, new PlayerController());
            Check(claimant.metaGhostTouches == 1 && !localCoin.pickup.Latched
                && claimant.metaCoinsCollectedNative == 0 && !claimant.localCollectedMetaCoins.Contains(30),
                label + ": ghost touch resets latch without collecting");

            // Host collects natively: host copy is detached, peer copies are NOT deleted,
            // expiry scan skips host's collected meta coin, and spawn resend keeps firing.
            authority.coinExpiryScanAt = Time.unscaledTime;
            authority.coinSpawnResendAt = Time.unscaledTime;
            CurrencyPickup hostPickup = hostCoin.pickup;
            authority.OnNativeMetaPickup(hostPickup, GameManager.Instance.PrimaryPlayer);
            UnityEngine.Object.Destroy(hostPickup.gameObject);
            Check(authority.worldCoins.ContainsKey(30) && hostCoin.localCollectedMeta && hostCoin.pickup == null
                && authority.localCollectedMetaCoins.Contains(30) && !authority.coinTerminals.IsTerminal(30)
                && authority.finishes == 0 && authority.removals == 0 && authority.incomeLedger.TotalCommitted == 0,
                label + ": host collection preserves peer coin record without terminal removal");

            Time.unscaledTime = 100f + CoinSpawnResendSeconds + CoinExpiryScanSeconds + 0.1f;
            authority.TickCurrency(1f);
            bool resentSpawn = false;
            foreach (byte[] packet in authority.sent)
                if (packet.Length == CoinSpawnPacketSize && packet[4] == MsgCoinSpawn
                    && BitConverter.ToUInt32(packet, 6) == 30u) resentSpawn = true;
            Check(authority.worldCoins.ContainsKey(30) && !authority.coinTerminals.IsTerminal(30)
                && authority.removals == 0 && resentSpawn,
                label + ": host neither expires collected meta coin nor halts spawn resend");
            authority.sent.Clear();

            // Client 1 collects its own copy natively: no MsgCoinClaim/metaClaimResends,
            // and Observer (Client 2) still keeps its live copy.
            CurrencyPickup localPickup = localCoin.pickup;
            claimant.OnNativeMetaPickup(localPickup, GameManager.Instance.PrimaryPlayer);
            UnityEngine.Object.Destroy(localPickup.gameObject);
            Check(claimant.sent.Count == 0 && claimant.metaClaimResends.Count == 0 && localCoin.pickup == null
                && claimant.localCollectedMetaCoins.Contains(30) && !claimant.worldCoins.ContainsKey(30)
                && claimant.metaCoinsCollectedNative == 1,
                label + ": client 1 collects natively without claim or removal broadcast");
            Check(observer.worldCoins.ContainsKey(30) && !shownCoin.pickup.gameObject.destroyed,
                label + ": client 2 copy survives host and client 1 pickups");

            // Client 2 independently collects the exact same meta coin.
            CurrencyPickup shownPickup = shownCoin.pickup;
            observer.OnNativeMetaPickup(shownPickup, GameManager.Instance.PrimaryPlayer);
            UnityEngine.Object.Destroy(shownPickup.gameObject);
            Check(observer.sent.Count == 0 && observer.localCollectedMetaCoins.Contains(30)
                && shownCoin.pickup == null && !observer.worldCoins.ContainsKey(30)
                && observer.metaCoinsCollectedNative == 1 && observer.applies == 0 && claimant.applies == 0,
                label + ": client 2 independently collects same meta coin without income commit");
        }

        private static void ClaimRemovalControls()
        {
            EtgMultiplayerPlugin authority = New(false);
            WorldCoin live = authority.Coin(40);
            Peer peer = new Peer { assignedSlot = 1, floor = 1, handle = new PeerHandle { IsValid = true } };
            uint claimId = CoinClaimIdNamespace.Compose(1, 30);
            byte[] rejected = authority.BuildCoinClaim(40, claimId, new Vector2(40, 2));
            authority.HandleCoinClaim(rejected, peer);
            authority.HandleCoinClaim(rejected, peer);
            CoinClaimResult answer;
            Check(authority.coinClaims.TryGet(claimId, out answer) && answer.Outcome == CoinClaimOutcome.Rejected
                && authority.removals == 0 && authority.coinRemoveResends.Count == 0 && authority.worldCoins.ContainsKey(40)
                && !authority.coinTerminals.IsTerminal(40) && authority.applies == 0,
                "retryable rejection never synthesizes a terminal or removes a grounded coin");
            // A later collection does not turn a stored refusal into an accepted meta claim.
            authority.FinishCoin(live, 0, 0);
            authority.HandleCoinClaim(rejected, peer);
            Check(authority.coinClaims.TryGet(claimId, out answer) && answer.Outcome == CoinClaimOutcome.Rejected
                && authority.removals == 0 && authority.finishes == 1 && authority.applies == 0,
                "old refusal stays a refusal even after an independently completed terminal");

            authority = New(false); authority.nextCoinId = 50;
            byte[] gone = authority.BuildCoinClaim(41, claimId, Vector2.zero);
            authority.HandleCoinClaim(gone, peer);
            authority.HandleCoinClaim(gone, peer);
            Check(authority.coinClaims.TryGet(claimId, out answer) && answer.Outcome == CoinClaimOutcome.RejectedGone
                && authority.removals == 0 && authority.coinTerminals.RevisionOf(41) == 0 && authority.applies == 0,
                "gone without a retained terminal does not manufacture a removal revision");
            authority = New(false); live = authority.Coin(42);
            authority.FinishCoin(live, 0, 0);
            gone = authority.BuildCoinClaim(42, claimId, Vector2.zero);
            authority.HandleCoinClaim(gone, peer);
            authority.HandleCoinClaim(gone, peer);
            Check(authority.coinClaims.TryGet(claimId, out answer) && answer.Outcome == CoinClaimOutcome.GoneCollected
                && authority.removals == 0 && authority.finishes == 1 && authority.applies == 0,
                "gone with retained terminal is not reinterpreted as accepted meta");

            authority = New(false); live = authority.Coin(43);
            byte[] paidRequest = authority.BuildCoinClaim(43, claimId, live.position);
            authority.HandleCoinClaim(paidRequest, peer);
            authority.HandleCoinClaim(paidRequest, peer);
            Check(authority.coinClaims.TryGet(claimId, out answer) && answer.Outcome == CoinClaimOutcome.Accepted
                && answer.CommitSeq == 1UL && authority.removals == 0 && authority.coinRemoveResends.Count == 0
                && authority.finishes == 1 && authority.applies == 1 && authority.incomeLedger.TotalCommitted == 5,
                "ordinary accepted repeat stays on grant path and does not introduce a remove");
            WorldCoin other = authority.Coin(44);
            authority.HandleCoinClaim(authority.BuildCoinClaim(44, claimId, other.position), peer);
            Check(authority.removals == 0 && authority.worldCoins.ContainsKey(44)
                && !authority.coinTerminals.IsTerminal(44) && authority.incomeLedger.TotalCommitted == 5,
                "conflicting ordinary request cannot remove the requested live coin");
            other.sourceEventId = live.sourceEventId;
            uint duplicateId = CoinClaimIdNamespace.Compose(1, 31);
            byte[] duplicate = authority.BuildCoinClaim(44, duplicateId, other.position);
            authority.HandleCoinClaim(duplicate, peer);
            int removalCount = authority.removals;
            authority.HandleCoinClaim(duplicate, peer);
            Check(authority.coinClaims.TryGet(duplicateId, out answer) && answer.Outcome == CoinClaimOutcome.Duplicate
                && removalCount == 1 && authority.removals == removalCount
                && authority.finishes == 2 && authority.applies == 1 && authority.incomeLedger.TotalCommitted == 5,
                "duplicate-source repeat adds no new removal or income beyond the existing initial retirement");

            authority = New(false); live = authority.Coin(45); live.isMeta = true;
            authority.HandleCoinClaim(authority.BuildCoinClaim(45, claimId, live.position), peer);
            other = authority.Coin(46);
            authority.HandleCoinClaim(authority.BuildCoinClaim(46, claimId, other.position), peer);
            Check(authority.removals == 0 && authority.worldCoins.ContainsKey(45) && !authority.coinTerminals.IsTerminal(45)
                && authority.worldCoins.ContainsKey(46) && !authority.coinTerminals.IsTerminal(46)
                && authority.incomeLedger.TotalCommitted == 0 && authority.finishes == 0,
                "legacy meta claim acknowledges without retiring meta or other live coins");
            authority = New(false); live = authority.Coin(47); live.isMeta = true;
            authority.RecordAndSendClaimAnswer(new CoinClaimResult { ClaimId = claimId, CoinId = 47,
                Outcome = CoinClaimOutcome.Accepted, ResultRevision = live.revision }, peer.handle);
            authority.HandleCoinClaim(authority.BuildCoinClaim(47, claimId, live.position), peer);
            Check(authority.removals == 0 && authority.coinRemoveResends.Count == 0
                && authority.worldCoins.ContainsKey(47) && !authority.coinTerminals.IsTerminal(47),
                "accepted zero-commit receipt alone cannot synthesize a missing terminal");
        }

        private static void ClaimTerminalBaselineRegression()
        {
            EtgMultiplayerPlugin held = New(true);
            held.coinBaselineRequestAt = Time.unscaledTime + CoinBaselineRequestSeconds;
            held.Coin(72);
            held.ReleaseRejectedCoinClaim(new CoinClaimTransaction { State = CoinClaimTransaction.Gone, CoinId = 72 });
            Check(!held.incomeBaselineInstalled && !held.liveCoinsInstalled && held.baselineRequests == 0,
                "gone during request cooldown enters persistent baseline recovery");
            Time.unscaledTime = held.coinBaselineRequestAt;
            held.TickCurrency(0f);
            Check(held.baselineRequests == 1, "gone baseline retries after cooldown");
            foreach (byte terminal in new byte[] { CoinTerminalState.Collected, CoinTerminalState.Expired })
            {
                EtgMultiplayerPlugin host = New(false), client = New(true);
                WorldCoin coin = host.Coin(70); client.Coin(70);
                host.coinTerminals.MarkTerminal(70, terminal, 0UL);
                host.HostAnnounceCoinRemoval(70);
                byte[] packet = host.sent[host.sent.Count - 1];
                Check(packet[10] == terminal, "remove encodes real terminal " + terminal);
                client.HandleCoinRemove(packet);
                byte state; uint revision;
                client.coinTerminals.TryGet(70, out state, out revision);
                Check(state == terminal && revision == host.coinTerminals.RevisionOf(70),
                    "remove imports real terminal " + terminal);
                // Floor cleanup keeps this ledger; a new floor baseline must retain
                // the same authority state, not conflict with an invented Expired.
                CoinTerminalLedger prepared;
                List<CoinTerminalLedger.Record> records = new List<CoinTerminalLedger.Record> {
                    new CoinTerminalLedger.Record { CoinId = 70, State = terminal, Revision = revision }
                };
                Check(client.coinTerminals.TryPrepareBaseline(records, new HashSet<uint>(), 0u, revision, out prepared),
                    "next-floor terminal baseline accepts " + terminal);
                client.HandleCoinRemove(packet);
                Check(client.baselineRequests == 0 && client.applies == 0,
                    "duplicate terminal neither requests recovery nor pays " + terminal);
                if (terminal == CoinTerminalState.Collected)
                    Check(client.coinTerminals.CanInstallTerminal(70, CoinTerminalState.Collected, revision),
                        "collected removal before grant does not block wallet application");
                CoinClaimTransaction txn = new CoinClaimTransaction { ClaimId = 1, CoinId = 71, Latched = true };
                byte outcome = terminal == CoinTerminalState.Collected ? CoinClaimOutcome.GoneCollected : CoinClaimOutcome.GoneExpired;
                Check(txn.ApplyResult(new CoinClaimResult { ClaimId = 1, CoinId = 71, Outcome = outcome, ResultRevision = 9 })
                    && txn.TerminalState == terminal && txn.State == CoinClaimTransaction.Gone,
                    "gone keeps authority terminal " + terminal);
                client.ReleaseRejectedCoinClaim(txn);
                client.coinTerminals.TryGet(71, out state, out revision);
                Check(state == terminal && revision == 9, "gone installs authority state " + terminal);
            }
        }

        private static void ClaimDistanceBoundaries()
        {
            EtgMultiplayerPlugin host = New(false);
            WorldCoin coin = host.Coin(15);
            Vector2 registered = coin.position;
            Vector2 live = new Vector2(registered.x + 40f, registered.y);
            coin.pickup.transform.position = live;
            Peer peer = new Peer { assignedSlot = 1, floor = 1, hasPos = true,
                lastPos = new Vector2(live.x + 4.125f, live.y), poseUpdatedAt = Time.unscaledTime,
                handle = new PeerHandle { IsValid = true } };
            host.remotePlayers.Add(1, peer);
            uint claim = CoinClaimIdNamespace.Compose(1, 5);
            host.HandleCoinClaim(host.BuildCoinClaim(15, claim, live), peer);
            CoinClaimResult result;
            Check(host.coinClaims.TryGet(claim, out result) && result.Outcome == CoinClaimOutcome.Rejected
                && host.worldCoins.ContainsKey(15) && !host.coinTerminals.IsTerminal(15)
                && host.finishes == 0 && host.applies == 0 && host.incomeLedger.TotalCommitted == 0,
                "R1 fresh pose outside both radii rejects even when request says near live coin");

            peer.lastPos = new Vector2(live.x + 4f, live.y);
            claim = CoinClaimIdNamespace.Compose(1, 6);
            byte[] request = host.BuildCoinClaim(15, claim, new Vector2(live.x + 40f, live.y));
            host.HandleCoinClaim(request, peer);
            Check(host.coinClaims.TryGet(claim, out result) && result.Outcome == CoinClaimOutcome.Accepted
                && host.finishes == 1 && host.applies == 1 && host.incomeLedger.TotalCommitted == 5,
                "R1 inclusive live radius accepts while registration and request are far");
            host.HandleCoinClaim(request, peer);
            Check(host.finishes == 1 && host.applies == 1 && host.incomeLedger.TotalCommitted == 5,
                "R1 accepted boundary receipt replays without second income");

            host = New(false);
            coin = host.Coin(15);
            coin.pickup.transform.position = live;
            peer.lastPos = new Vector2(registered.x - 4f, registered.y);
            host.remotePlayers.Add(1, peer);
            host.HandleCoinClaim(host.BuildCoinClaim(15, claim, new Vector2(live.x + 40f, live.y)), peer);
            Check(host.coinClaims.TryGet(claim, out result) && result.Outcome == CoinClaimOutcome.Accepted
                && host.finishes == 1 && host.applies == 1 && host.incomeLedger.TotalCommitted == 5,
                "R1 registered radius independently admits a displaced coin");

            host = New(false);
            coin = host.Coin(15);
            coin.pickup.transform.position = live;
            peer.lastPos = new Vector2(live.x + 40f, live.y);
            peer.poseUpdatedAt = Time.unscaledTime - 1f;
            host.remotePlayers.Add(1, peer);
            host.HandleCoinClaim(host.BuildCoinClaim(15, claim, live), peer);
            Check(host.coinClaims.TryGet(claim, out result) && result.Outcome == CoinClaimOutcome.Accepted
                && host.coinClaimStalePoseAccepts == 1 && host.finishes == 1 && host.incomeLedger.TotalCommitted == 5,
                "R1 stale pose admits a request near the live coin");
        }

        public static int Main()
        {
            ClaimTerminalBaselineRegression();
            MetaPersonalMultiPlayerPickup();
            ClaimRemovalControls();
            EtgMultiplayerPlugin p = New(true);
            WorldCoin coin = p.Coin(7);
            CoinClaimTransaction first = p.Start(coin);
            Check(coin.pickup.PreventPickup && !coin.pickup.Latched && p.sent.Count == 1, "touch held without native credit");
            p.Start(coin);
            Check(p.clientClaims.Count == 1 && p.sent.Count == 1, "reentrant touch cannot create a second claim");
            p.Answer(first, CoinClaimOutcome.Rejected, 7, 0);
            Check(!coin.pickup.PreventPickup && !coin.pickup.Latched && p.clientClaims.Count == 0, "rejection restores BOTH native latches");
            for (int i = 0; i < 1000; i++) p.Start(coin);
            Check(p.sent.Count == 1 && !coin.pickup.Latched, "cooldown has no sends and does not re-stick native latch");
            Time.unscaledTime += 1f;
            CoinClaimTransaction retry = p.Start(coin);
            Check(retry != null && retry.ClaimId != first.ClaimId && p.sent.Count == 2, "new touch after cooldown uses a fresh claim");
            p.Answer(first, CoinClaimOutcome.Rejected, 7, 0);
            Check(coin.pickup.PreventPickup && p.clientClaims.Count == 1, "late old receipt cannot release new claim");
            p.Answer(retry, CoinClaimOutcome.Accepted, 7, 4);
            Check(coin.pickup.PreventPickup && p.clientClaims.Count == 0 && p.applies == 0, "accept waits for commit/removal and never credits directly");

            foreach (byte outcome in new byte[] { CoinClaimOutcome.Rejected, CoinClaimOutcome.Expired,
                CoinClaimOutcome.Duplicate, CoinClaimOutcome.Accepted, 255 })
            {
                p = New(true); coin = p.Coin(8); first = p.Start(coin);
                p.Answer(first, outcome, 8, outcome == CoinClaimOutcome.Duplicate ? 9UL : 0UL);
                Check(coin.pickup.PreventPickup == (outcome != CoinClaimOutcome.Rejected), "only rejection re-arms native coin " + outcome);
                Check(p.clientClaims.Count == (outcome == 255 ? 1 : 0), "receipt disposition " + outcome);
                Check(p.applies == 0, "receipt is not income " + outcome);
            }
            p = New(true); coin = p.Coin(8); first = p.Start(coin);
            p.Answer(first, CoinClaimOutcome.Duplicate, 8, 0);
            Check(p.clientClaims.Count == 1 && first.State == CoinClaimTransaction.Open, "duplicate without committed source is not success");
            p.Answer(first, 255, 99, 0);
            Check(p.clientClaims.Count == 1 && first.State == CoinClaimTransaction.Open, "unknown outcome cannot terminate via mismatched coin");
            p.Answer(first, CoinClaimOutcome.Rejected, 99, 0);
            Check(p.clientClaims.Count == 0 && !coin.pickup.PreventPickup && !coin.pickup.Latched, "known mismatched answer re-arms original coin");

            for (int state = 0; state < 4; state++)
            {
                p = New(true); coin = p.Coin(9); first = p.Start(coin);
                if (state == 0) p.coinTerminals.MarkTerminal(9, CoinTerminalState.Collected, 1);
                if (state == 1) coin.phase = 2;
                if (state == 2) p.worldCoins.Remove(9);
                if (state == 3) p.clientClaims.Add(99, new CoinClaimTransaction { CoinId = 9 });
                p.Answer(first, CoinClaimOutcome.Rejected, 9, 0);
                Check(coin.pickup.PreventPickup, "rejection cannot revive terminal/moving/missing/otherwise held coin " + state);
            }
            p = New(true); coin = p.Coin(9); first = p.Start(coin); coin.pickup = null;
            p.Answer(first, CoinClaimOutcome.Rejected, 9, 0);
            Check(p.clientClaims.Count == 0, "destroyed replica still completes rejection");

            p = New(true); coin = p.Coin(10); first = p.Start(coin);
            PlayerController moving = new PlayerController { CenterPosition = new Vector2(4, 5) };
            GameManager.Instance.PrimaryPlayer = moving;
            Time.unscaledTime = first.NextRetryAt;
            p.TickCurrency(0f);
            byte[] repeated = p.sent[p.sent.Count - 1];
            Check(p.sent.Count == 2 && BitConverter.ToUInt32(repeated, 10) == first.ClaimId
                && BitConverter.ToSingle(repeated, 14) == 4 && BitConverter.ToSingle(repeated, 18) == 5,
                "retry keeps identity but sends current PLAYER position, not coin position");
            p.TickCurrency(0f);
            Check(p.sent.Count == 2, "retry respects next-at delay");
            GameManager.Instance.PrimaryPlayer = null;
            Time.unscaledTime = first.NextRetryAt;
            p.TickCurrency(0f);
            Check(p.sent.Count == 2, "missing player cannot manufacture a claim position");
            GameManager.Instance.PrimaryPlayer = moving;
            first.Attempts = CoinClaimAttemptBudget;
            Time.unscaledTime = first.NextRetryAt;
            p.TickCurrency(0f);
            Check(first.Starved && first.Latched && p.applies == 0
                && first.NextRetryAt == Time.unscaledTime + CoinClaimSlowRetrySeconds, "exhaustion switches to slow recovery without unholding or minting");

            p = New(false); coin = p.Coin(12);
            Peer peer = new Peer { assignedSlot = 1, floor = 1, hasPos = true, lastPos = coin.position,
                poseUpdatedAt = Time.unscaledTime, handle = new PeerHandle { IsValid = true } };
            p.remotePlayers.Add(1, peer);
            uint claim = CoinClaimIdNamespace.Compose(1, 1);
            p.HandleCoinClaim(p.BuildCoinClaim(12, CoinClaimIdNamespace.Compose(2, 1), coin.position), peer);
            p.HandleCoinClaim(p.BuildCoinClaim(12, claim, new Vector2(float.NaN, 0)), peer);
            p.HandleCoinClaim(p.BuildCoinClaim(12, 1u << 24, coin.position), peer);
            Check(p.sent.Count == 0 && p.applies == 0 && p.coinClaims.Count == 0, "invalid slot/counter/coordinates rejected before dedup or mint");
            p.HandleCoinClaim(p.BuildCoinClaim(12, claim, coin.position), peer);
            Check(p.applies == 1 && p.finishes == 1 && p.incomeLedger.TotalCommitted == 5, "valid host claim commits once");
            for (int i = 0; i < 1000; i++) p.HandleCoinClaim(p.BuildCoinClaim(12, claim, coin.position), peer);
            Check(p.applies == 1 && p.finishes == 1 && p.coinClaimDuplicatesAnswered == 1000, "repeat request returns receipt without repeated income");
            Check(p.logs.Count <= 9, "burst logs bounded while every duplicate still gets its answer");
            Time.unscaledTime += 5f;
            p.HandleCoinClaim(p.BuildCoinClaim(12, claim, coin.position), peer);
            Check(p.logs.Count <= 10, "logging resumes at bounded interval");
            WorldCoin duplicate = p.Coin(13); duplicate.sourceEventId = 12;
            p.GrantTeamIncome(duplicate, 1, CoinClaimIdNamespace.Compose(1, 2), peer.handle);
            Check(p.applies == 1 && p.incomeLedger.TotalCommitted == 5 && p.finishes == 2 && p.removals == 1,
                "already-paid source retires duplicate entity without a second income commit");
            CoinClaimResult stored;
            Check(p.coinClaims.TryGet(CoinClaimIdNamespace.Compose(1, 2), out stored)
                && stored.Outcome == CoinClaimOutcome.Duplicate && stored.CommitSeq != 0, "duplicate receipt names existing committed result");

            p = New(false); coin = p.Coin(14); p.down = true;
            p.HandleCoinClaim(p.BuildCoinClaim(14, claim, coin.position), peer);
            Check(p.applies == 0 && p.finishes == 0, "downed claimant not paid");
            p = New(false); coin = p.Coin(14); peer.floor = 2;
            p.remotePlayers.Add(1, peer);
            p.HandleCoinClaim(p.BuildCoinClaim(14, claim, coin.position), peer);
            Check(p.applies == 0, "different-floor claimant not paid");
            ClaimDistanceBoundaries();

            // #239 R2: a final "gone" answer ends the claim and retires the local copy
            // instead of re-claiming a coin the host no longer has.
            p = New(true); coin = p.Coin(16); first = p.Start(coin);
            p.Answer(first, CoinClaimOutcome.RejectedGone, 16, 0);
            Check(p.clientClaims.Count == 0 && !p.worldCoins.ContainsKey(16) && !p.coinTerminals.IsTerminal(16)
                && !p.incomeBaselineInstalled && !p.liveCoinsInstalled && p.baselineRequests == 1 && p.applies == 0,
                "gone without retained state retires display and requests baseline without invented income terminal");

            // #239 R2: the host must answer "gone" - not the retryable "rejected" - for an
            // id it minted and no longer has, and keep the retryable answer for an id it
            // never minted.
            p = New(false); coin = p.Coin(17); p.nextCoinId = 40;
            Peer gonePeer = new Peer { assignedSlot = 1, floor = 1, hasPos = true, lastPos = coin.position,
                poseUpdatedAt = Time.unscaledTime, handle = new PeerHandle { IsValid = true } };
            CoinClaimResult goneAnswer;
            p.HandleCoinClaim(p.BuildCoinClaim(27, CoinClaimIdNamespace.Compose(1, 7), coin.position), gonePeer);
            Check(p.coinClaims.TryGet(CoinClaimIdNamespace.Compose(1, 7), out goneAnswer)
                && goneAnswer.Outcome == CoinClaimOutcome.RejectedGone,
                "retired coin id is answered gone (#239 R2)");
            p.HandleCoinClaim(p.BuildCoinClaim(41, CoinClaimIdNamespace.Compose(1, 8), coin.position), gonePeer);
            Check(p.coinClaims.TryGet(CoinClaimIdNamespace.Compose(1, 8), out goneAnswer)
                && goneAnswer.Outcome == CoinClaimOutcome.Rejected,
                "never-minted coin id stays retryable (#239 R2)");

            // #239 R2: the per-coin budget stops the fast re-claim loop a retryable refusal
            // used to restart forever, without locking a real pickup out.
            p = New(true); coin = p.Coin(18);
            for (int i = 0; i <= CoinClaimAttemptBudget; i++)
            {
                CoinClaimTransaction attempt = p.Start(coin);
                if (attempt != null) p.Answer(attempt, CoinClaimOutcome.Rejected, 18, 0);
                Time.unscaledTime += CoinRejectedTouchRetrySeconds;
            }
            Check(coin.claimStarved, "per-coin claim budget is recorded (#239 R2)");
            int sendsBefore = p.sent.Count;
            Time.unscaledTime += 1f;
            Check(p.Start(coin) == null && p.sent.Count == sendsBefore,
                "starved coin stops fast re-claims (#239 R2)");
            Time.unscaledTime += CoinClaimSlowRetrySeconds;
            Check(p.Start(coin) != null, "starved coin still retries slowly so a real pickup lands");
            // Meta collection is a native room-exit operation, not an ordinary coin touch.
            p = New(false); coin = p.Coin(19); coin.isMeta = true;
            Peer farMeta = new Peer { assignedSlot = 1, floor = 1, hasPos = true,
                lastPos = new Vector2(30, 2), poseUpdatedAt = Time.unscaledTime,
                handle = new PeerHandle { IsValid = true } };
            p.remotePlayers.Add(1, farMeta);
            uint metaClaim = CoinClaimIdNamespace.Compose(1, 20);
            p.HandleCoinClaim(p.BuildCoinClaim(19, metaClaim, coin.position), farMeta);
            CoinClaimResult metaAnswer;
            Check(p.coinClaims.TryGet(metaClaim, out metaAnswer) && metaAnswer.Outcome == CoinClaimOutcome.Accepted
                && p.finishes == 0 && p.removals == 0 && p.worldCoins.ContainsKey(19) && p.applies == 0
                && p.incomeLedger.TotalCommitted == 0,
                "far meta claim is accepted cleanly without global removal or team income");
            p.HandleCoinClaim(p.BuildCoinClaim(19, metaClaim, coin.position), farMeta);
            Check(p.finishes == 0 && p.removals == 0 && p.coinClaimDuplicatesAnswered == 1,
                "meta retransmission replays receipt without global removal");
            foreach (bool wrongFloor in new[] { false, true })
            {
                p = New(false); coin = p.Coin(20); coin.isMeta = true;
                farMeta.floor = wrongFloor ? 2 : 1; p.down = !wrongFloor;
                p.remotePlayers.Add(1, farMeta);
                byte[] rejectedMeta = p.BuildCoinClaim(20, metaClaim, coin.position);
                p.HandleCoinClaim(rejectedMeta, farMeta);
                p.HandleCoinClaim(rejectedMeta, farMeta);
                Check(p.finishes == 0 && p.applies == 0 && p.removals == 0 && p.worldCoins.ContainsKey(20),
                    "meta keeps floor/down rejection on original and duplicate claim " + wrongFloor);
            }
            p = New(false); coin = p.Coin(21); farMeta.floor = 1;
            p.remotePlayers.Add(1, farMeta);
            p.HandleCoinClaim(p.BuildCoinClaim(21, metaClaim, coin.position), farMeta);
            Check(p.finishes == 0 && p.applies == 0, "ordinary distant coin still rejected");
            // #239 plan v5 §4 方案 A: the shared "global nearest player" attract rule is a pure
            // strategy function; it must pick the same target in both processes and switch only
            // after the margin, which is what makes the authoritative coin follow the player who is
            // actually claiming it (the claim radius itself stays 4 units).
            CoinAttractCandidate[] candidates = new CoinAttractCandidate[3];
            Check(CoinAttractSwitchMargin >= 1.5f && CoinAttractSwitchMargin <= 3f,
                "attract switch margin stays a small hysteresis, not a tolerance (#239 A)");
            Check(PickCoinAttractSlot(new Vector2(0f, 0f), 1, true, new Vector2(1f, 0f), -1,
                candidates, 0, CoinAttractSwitchMargin) == 1,
                "nearest local player keeps the native magnet untouched (#239 A)");
            candidates[0].slot = 2; candidates[0].position = new Vector2(0.5f, 0f);
            Check(PickCoinAttractSlot(new Vector2(0f, 0f), 1, true, new Vector2(6f, 0f), -1,
                candidates, 1, CoinAttractSwitchMargin) == 2,
                "nearer remote peer wins the authoritative coin (#239 A)");
            candidates[0].position = new Vector2(-1f, 0f);
            candidates[1].slot = 3; candidates[1].position = new Vector2(1f, 0f);
            Check(PickCoinAttractSlot(new Vector2(0f, 0f), 1, true, new Vector2(1f, 0f), -1,
                candidates, 2, CoinAttractSwitchMargin) == 1,
                "equal distance prefers the lower slot, so both ends agree (#239 A)");
            candidates[0].slot = 2; candidates[0].position = new Vector2(4.5f, 0f);
            Check(PickCoinAttractSlot(new Vector2(0f, 0f), 1, true, new Vector2(5f, 0f), 1,
                candidates, 1, CoinAttractSwitchMargin) == 1,
                "hysteresis keeps the current target inside the margin (#239 A)");
            candidates[0].position = new Vector2(2.5f, 0f);
            Check(PickCoinAttractSlot(new Vector2(0f, 0f), 1, true, new Vector2(5f, 0f), 1,
                candidates, 1, CoinAttractSwitchMargin) == 2,
                "a clearly nearer target switches despite the margin (#239 A)");
            candidates[0].position = new Vector2(float.NaN, 3f);
            Check(PickCoinAttractSlot(new Vector2(0f, 0f), 1, false, Vector2.zero, -1,
                candidates, 1, CoinAttractSwitchMargin) == -1,
                "no valid player means no attract override, never a fabricated target (#239 A)");
            Console.WriteLine("COIN-RECOVERY checks=" + checks + " failures=0");
            return 0;
        }
    }
}
