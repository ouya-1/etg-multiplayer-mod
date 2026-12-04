using System;
using System.Collections.Generic;

namespace UnityEngine
{
    public static class Object { public static void Destroy(EtgMultiplayer.GameObject obj) { obj.destroyed = true; } }
}
namespace EtgMultiplayer
{
    public static class WireSessionKey { public static string ShortId(Guid value) { return value.ToString(); } }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
    }
    public class Transform { public Vector2 position; }
    public class GameObject { public bool destroyed; public bool activeInHierarchy = true; }
    public class Sprite { public bool enabled = true; }
    public class DebrisObject { public bool Static = true, HasBeenTriggered = true; }
    public class PickupMover { public bool enabled = true; }
    public class PickupObject
    {
        private static int nextId;
        private readonly int instanceId = ++nextId;
        public Transform transform = new Transform();
        public GameObject gameObject = new GameObject();
        public Sprite sprite = new Sprite();
        public DebrisObject debris = new DebrisObject();
        public int PickupObjectId = 68;
        public static int identityReads;
        public int GetInstanceID() { identityReads++; return instanceId; }
        public T GetComponent<T>() where T : class { return debris as T; }
    }
    public class CurrencyPickup : PickupObject { public int currencyValue = 5; public bool IsMetaCurrency, PreventPickup; }
    public class PlayerController { }
    public class NPCCellKeyItem : PickupObject { }
    public class GameManager
    {
        public static GameManager Instance = new GameManager();
        public bool IsFoyer, IsLoadingLevel;
        public PlayerController PrimaryPlayer = new PlayerController();
    }
    public static class Time { public static float unscaledTime; }
    public static class Mathf { public static int Clamp(int value, int minimum, int maximum) { return Math.Min(maximum, Math.Max(minimum, value)); } }
    public static class BankBagItem { public const float cachedCoinLifespan = 6f; }
    public class Peer { public int assignedSlot = 1, handle; public Guid participantId = Guid.NewGuid(), incarnationId = Guid.NewGuid(); }
    public static class EnvelopeCodec { public static Guid ReadGuid(byte[] packet, int offset) { return Guid.Empty; } }
    public partial class EtgMultiplayerPlugin
    {
        private const uint Magic = 123;
        private const byte ProtocolRevision = 255;
        private static EtgMultiplayerPlugin Instance;
        private bool hosting, sessionStarted = true, spawningSharedPickup, pendingStartSeen, applyingPickupGrant;
        private bool IsClient { get { return !hosting; } }
        private bool incomeBaselineInstalled = true, liveCoinsInstalled = true;
        private float followLoadTimer = -1;
        private object clientLoadingFloor;
        private int hostFloorCounter = 1, myFloor = 1, mySlot = 1, personalWalletCoinDepth, manualPeer;
        private uint nextCoinId = 1, nextCoinAnnounceToken = 1;
        private ulong localCoinSourceEventId = 1;
        private int coinObserveEntryLog, groundLootTraceLines;
        private string groundLootTracePath;
        private const int CoinClaimAttemptBudget = 40;
        private const float CoinClaimSlowRetrySeconds = 3f;
        private long coinAnnounceDuplicates, coinAnnounceConflicts, coinAnnounceCapacityRejects,
            coinAnnounceAssetMisses, coinAnnounceValueMismatches, coinTerminalCapacityHolds,
            coinSourceMisses, metaCoinsRegistered, personalCoinsRegistered, coinSpawnsObserved, coinAnnounceRejects,
            coinAnnounceStarved, coinAnnounceRetries, coinAnnouncePersonalExpired, coinAnnounceVanished;
        private readonly Dictionary<int, object> netPickupsByObject = new Dictionary<int, object>();
        private readonly Dictionary<int, object> pendingLocalDrops = new Dictionary<int, object>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly Dictionary<int, object> coinRemoveResends = new Dictionary<int, object>();
        private readonly Dictionary<int, object> coinBaselineDeliveries = new Dictionary<int, object>();
        private readonly Dictionary<int, object> clientClaims = new Dictionary<int, object>();
        private readonly HashSet<uint> pendingCoinExpirations = new HashSet<uint>();
        private uint coinSpawnResendAfter;
        private long metaCoinClaimsSent;
        private int resetLatches, baselineRequests;
        private CurrencyPickup template = new CurrencyPickup();
        private static void SweepTrace(string text) { }
        private static void LogBoth(string text) { }
        private bool IsLoadingLevelForCoins() { return false; }
        private void SendWorldPacket(byte[] packet, int peer) { sent.Add(packet); }
        private void BroadcastWorldPacket(byte[] packet) { }
        private void TryAdvanceHostCoinCut() { }
        private void CreateCoinReplica(WorldCoin world, CurrencyPickup source) { world.pickup = new CurrencyPickup(); }
        private byte[] BuildCoinSpawn(WorldCoin world) { return new byte[0]; }
        private void ResetCoinPickupLatch(CurrencyPickup coin) { resetLatches++; }
        private int CoinWirePickupId(CurrencyPickup coin) { return coin.PickupObjectId; }
        private CurrencyPickup CoinPickupFromWire(ushort pickup) { return pickup == 68 ? template : null; }
        private void RegisterHostWorldCoin(CurrencyPickup coin, Vector2 position, int owner)
        { throw new InvalidOperationException("Host native registration is outside announcement fixture"); }
        private void RequestIncomeBaseline(string reason) { baselineRequests++; }
        private void QueueCoinBaseline(Peer peer) { baselineRequests++; }
        private WalletApplication LocalWallet() { throw new NotSupportedException(); }
        private void SendIncomeAck(ulong sequence, byte state) { }
        private byte WalletAckState() { return 0; }
        private void HoldCoinGrant() { }
        private void RetireCoinView(WorldCoin coin) { }
        private bool TryExpireWorldCoin(WorldCoin coin, bool announce) { return true; }
        private void BeginLocalCoinClaim(WorldCoin coin, PlayerController player) { throw new NotSupportedException(); }
        private void GrantTeamIncome(WorldCoin coin, byte slot, uint claim, object peer) { throw new NotSupportedException(); }
        private void GrantPersonalCoinReturn(WorldCoin coin, byte slot, uint claim, object peer) { throw new NotSupportedException(); }
        private struct PeerHandle { }
        private bool RegisterNpcPersonalMimicDrop(PickupObject pickup) { return false; }
        private bool IsOwnedOrNonGroundPickup(PickupObject pickup) { return false; }
        private byte EquipmentKind(PickupObject pickup) { return 4; }
        private static int checks, failures;
        private static void Check(bool ok, string label)
        {
            checks++;
            if (!ok) failures++;
            Console.WriteLine((ok ? "PASS " : "FAIL ") + label);
        }
        private byte[] Request(uint token, uint ordinal = 0, ushort pickup = 68)
        {
            return BuildCoinAnnounce(new AnnouncedCoin { token = token, pickupObjectId = pickup,
                amount = 999, sourceEventId = token, ordinal = ordinal }, new CurrencyPickup());
        }
        private uint LastCoin() { return BitConverter.ToUInt32(sent[sent.Count - 1], 10); }
        private static void Announcements()
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting = true };
            Peer peer = new Peer();
            host.HandleCoinAnnounce(host.Request(10), peer);
            Check(host.worldCoins.Count == 1 && host.worldCoins[host.LastCoin()].amount == 5, "host-prices-coin");
            host.HandleCoinAnnounce(host.Request(2), peer);
            Check(host.worldCoins.Count == 2, "unseen-out-of-order-token-accepted");
            uint before = host.nextCoinId;
            host.HandleCoinAnnounce(host.Request(10), peer);
            Check(host.nextCoinId == before && host.LastCoin() == 1, "accepted-retry-replays-receipt");
            int replies = host.sent.Count;
            host.HandleCoinAnnounce(host.Request(10, 1), peer);
            Check(host.sent.Count == replies && host.nextCoinId == before, "conflicting-token-keeps-first-decision");
            host.HandleCoinAnnounce(host.Request(20, PersonalCoinRules.EncodePersonalOrdinal(3, 20)), peer);
            WorldCoin wallet = host.worldCoins[host.LastCoin()];
            Check(wallet.personalOwnerSlot == 1 && PersonalCoinRules.PersonalOwnerSlot(wallet.ordinal) == 1,
                "wallet-owner-comes-from-connection");
            Peer second = new Peer { assignedSlot = 2 };
            host.HandleCoinAnnounce(host.Request(20, PersonalCoinRules.EncodePersonalOrdinal(1, 20)), second);
            Check(host.worldCoins[host.LastCoin()].personalOwnerSlot == 2, "second-wallet-keeps-own-owner");
            Check(host.incomeLedger.CommitSeq == 0 && host.incomeLedger.TotalCommitted == 0, "announcements-never-credit-wallet");
            host.HandleCoinAnnounce(host.Request(30, 0, 999), peer);
            host.HandleCoinAnnounce(host.Request(30), peer);
            Check(host.LastCoin() == 0 && host.nextCoinId == 5, "rejected-token-cannot-change-identity");

            host = new EtgMultiplayerPlugin { hosting = true, template = null };
            host.HandleCoinAnnounce(host.Request(1), peer);
            host.template = new CurrencyPickup();
            host.HandleCoinAnnounce(host.Request(1), peer);
            Check(host.worldCoins.Count == 0 && host.LastCoin() == 0, "rejected-token-never-remints");
            host.HandleCoinAnnounce(host.Request(2), peer);
            Check(host.worldCoins.Count == 1, "new-token-after-rejection-admitted");
            byte[] oldNamespace = host.Request(3);
            host.coinNamespace++;
            host.HandleCoinAnnounce(oldNamespace, peer);
            Check(host.worldCoins.Count == 1 && host.baselineRequests == 1, "old-namespace-request-cannot-mint");
        }
        private static void Capacity()
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting = true };
            Peer peer = new Peer();
            host.HandleCoinAnnounce(host.Request(1), peer);
            uint firstCoin = host.LastCoin();
            host.coinTerminals.InstallTerminal(firstCoin, CoinTerminalState.Collected, 2);
            host.worldCoins.Clear();
            host.coinTerminals.CompactBehindCut(2);
            // Verify token 513 is accepted on the same floor after expanding dedup history to 4096.
            host.template = null;
            for (uint token = 2; token <= 512u; token++) host.HandleCoinAnnounce(host.Request(token), peer);
            host.template = new CurrencyPickup();
            host.HandleCoinAnnounce(host.Request(513u), peer);
            uint coin513 = host.LastCoin();
            Check(coin513 != 0 && host.worldCoins.ContainsKey(coin513) && host.announcedByKey.Count == 513,
                "token-513-accepted-after-expansion");
            host.worldCoins.Clear();
            // Duplicate retry for token 513 never double-mints.
            uint beforeDup = host.nextCoinId;
            host.HandleCoinAnnounce(host.Request(513u), peer);
            Check(host.nextCoinId == beforeDup && host.LastCoin() == coin513,
                "token-513-retry-does-not-remint");

            // Saturate remaining capacity up to CoinAnnounceKeyHistory (4096).
            host.template = null;
            for (uint token = 514u; token <= (uint)CoinAnnounceKeyHistory; token++)
                host.HandleCoinAnnounce(host.Request(token), peer);
            host.template = new CurrencyPickup();
            Check(CoinAnnounceKeyHistory >= 4096 && !host.PruneAnnounceKeys()
                && host.announcedByKey.Count == CoinAnnounceKeyHistory, "same-floor-keeps-all-decisions");
            host.HandleCoinAnnounce(host.Request(1), peer);
            Check(host.worldCoins.Count == 0 && host.LastCoin() == firstCoin && host.nextCoinId == coin513 + 1,
                "old-accepted-token-never-remints");
            host.HandleCoinAnnounce(host.Request(2), peer);
            Check(host.worldCoins.Count == 0 && host.LastCoin() == 0, "old-rejected-token-never-remints");

            uint overflowToken = (uint)CoinAnnounceKeyHistory + 1u;
            host.HandleCoinAnnounce(host.Request(overflowToken), peer);
            byte[] overflowAdopt = host.sent[host.sent.Count - 1];
            uint overflowCoinId = BitConverter.ToUInt32(overflowAdopt, 10);
            uint overflowRevision = BitConverter.ToUInt32(overflowAdopt, 14);
            Check(host.worldCoins.Count == 0 && overflowCoinId == 0u && overflowRevision == 1u
                && host.announcedByKey.Count == CoinAnnounceKeyHistory,
                "capacity-still-constrained-no-fifo");

            // Recoverable capacity deferral sent by host must NOT destroy the client's valid coin.
            EtgMultiplayerPlugin deferClient = new EtgMultiplayerPlugin();
            CurrencyPickup deferredPickup = new CurrencyPickup();
            deferClient.ObserveWorldCoin(deferredPickup);
            Time.unscaledTime = 10f;
            byte[] clientDeferAdopt = deferClient.BuildCoinAdopt(1u, 0u, overflowRevision);
            deferClient.HandleCoinAdopt(clientDeferAdopt);
            Check(!deferredPickup.gameObject.destroyed && deferredPickup.PreventPickup
                && !deferClient.rejectedCoinObjects.Contains(deferredPickup.GetInstanceID())
                && deferClient.announcedCoins.ContainsKey(1u)
                && deferClient.announcedCoins[1u].nextAttemptAt >= 10f + CoinAnnounceRetrySeconds * 2.5f - 0.001f,
                "capacity-defer-preserves-coin-and-backs-off");

            // Recoverable live-world cap (>= 1024) also defers without burning the token, then succeeds on retry.
            EtgMultiplayerPlugin liveCapHost = new EtgMultiplayerPlugin { hosting = true };
            for (uint w = 1u; w <= 1024u; w++) liveCapHost.worldCoins[w] = new WorldCoin { coinId = w };
            liveCapHost.HandleCoinAnnounce(liveCapHost.Request(77u), peer);
            byte[] liveDeferAdopt = liveCapHost.sent[liveCapHost.sent.Count - 1];
            Check(BitConverter.ToUInt32(liveDeferAdopt, 10) == 0u && BitConverter.ToUInt32(liveDeferAdopt, 14) == 1u,
                "live-capacity-sends-recoverable-defer");
            liveCapHost.worldCoins.Clear();
            liveCapHost.HandleCoinAnnounce(liveCapHost.Request(77u), peer);
            Check(liveCapHost.worldCoins.Count == 1 && liveCapHost.LastCoin() != 0u,
                "live-capacity-defer-recovers-without-loss");

            host.hostFloorCounter++;
            Check(host.PruneAnnounceKeys(), "retired-floor-releases-capacity");
            host.HandleCoinAnnounce(host.Request(overflowToken), peer);
            Check(host.worldCoins.Count == 1, "new-floor-admits-new-token");
            Peer other = new Peer();
            host.HandleCoinAnnounce(host.Request(overflowToken), other);
            other.incarnationId = Guid.NewGuid();
            host.HandleCoinAnnounce(host.Request(overflowToken), other);
            Check(host.worldCoins.Count == 3, "participant-and-incarnation-isolate-token");
        }
        private static void Rejection()
        {
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
            Instance = client;
            CurrencyPickup original = new CurrencyPickup();
            client.ObserveWorldCoin(original);
            client.TickClientAnnounces(Time.unscaledTime);
            Check(client.sent.Count == 1 && original.PreventPickup, "client-announces-and-holds");
            client.HandleCoinAdopt(client.BuildCoinAdopt(1, 0, 0));
            for (int attempt = 0; attempt < 100; attempt++) client.ObserveWorldCoin(original);
            Check(client.sent.Count == 1 && client.nextCoinAnnounceToken == 2 && client.ContainsAnnouncedCoin(original.GetInstanceID()),
                "rejected-object-not-reannounced");
            DebrisObject debris;
            Check(client.EvaluateGroundLootVerdict(original, out debris) == "already-known", "sweep-skips-rejected-object");
            Check(original.PreventPickup && client.resetLatches == 0 && original.gameObject.destroyed
                && client.announcedCoins.Count == 0, "rejection-retires-object-and-pending-without-credit");
            bool nativeAllowed = false;
            for (int touch = 0; touch < 100; touch++) nativeAllowed |= CurrencyPickupPrefix(original, GameManager.Instance.PrimaryPlayer, true);
            Check(!nativeAllowed && client.sent.Count == 1 && client.nextCoinAnnounceToken == 2,
                "rejected-touch-never-credits-native-or-reannounces");
            int resetsAfterTouch = client.resetLatches;
            client.HandleCoinAdopt(client.BuildCoinAdopt(1, 0, 0));
            client.HandleCoinAdopt(client.BuildCoinAdopt(1, 99, 1));
            Check(client.resetLatches == resetsAfterTouch && client.baselineRequests == 0, "duplicate-and-conflicting-adopt-cannot-reopen-rejection");
            client.ObserveWorldCoin(new CurrencyPickup());
            client.TickClientAnnounces(Time.unscaledTime);
            Check(client.sent.Count == 2 && client.nextCoinAnnounceToken == 3, "different-object-still-announces");
            int rejectedId = original.GetInstanceID();
            PickupObject.identityReads = 0;
            for (int query = 0; query < 100; query++) client.ContainsAnnouncedCoin(rejectedId);
            Check(PickupObject.identityReads == 0, "rejected-object-lookup-does-not-scan-pending-pickups");
            client.HandleCoinAdopt(client.BuildCoinAdopt(2, 99, 1));
            client.HandleCoinAdopt(client.BuildCoinAdopt(2, 0, 0));
            Check(client.announcedCoins[2].adoptedCoinId == 99 && !client.rejectedCoinObjects.Contains(client.announcedCoins[2].pickup.GetInstanceID()),
                "accepted-pending-cannot-be-rejected");
            client = new EtgMultiplayerPlugin();
            client.ObserveWorldCoin(new CurrencyPickup());
            client.HandleCoinAdopt(client.BuildCoinAdopt(1, 0, 1));
            Check(client.rejectedCoinObjects.Count == 0 && client.announcedCoins[1].pickup.PreventPickup, "invalid-rejection-cannot-release-hold");
            client = new EtgMultiplayerPlugin();
            CurrencyPickup meta = new CurrencyPickup { IsMetaCurrency = true };
            client.ObserveWorldCoin(meta);
            client.HandleCoinAdopt(client.BuildCoinAdopt(1, 0, 0));
            Check(!meta.PreventPickup && !meta.gameObject.destroyed && client.announcedCoins.Count == 0,
                "meta-rejection-keeps-native-personal-pickup");
            client.WorldCoinReset();
            Check(client.rejectedCoinObjects.Count == 0, "world-reset-clears-rejected-object-markers");
            foreach (bool host in new[] { false, true })
            {
                client = new EtgMultiplayerPlugin { hosting = host };
                client.rejectedCoinObjects.Add(99);
                client.announcedCoins[1] = new AnnouncedCoin { pickup = new CurrencyPickup() };
                client.ClearWorldCoins();
                Check(client.rejectedCoinObjects.Count == 0 && client.announcedCoins.Count == 0,
                    "floor-retirement-clears-markers-and-pending-host=" + host);
            }
        }
        public static int Main()
        {
            Announcements(); Capacity(); Rejection();
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
