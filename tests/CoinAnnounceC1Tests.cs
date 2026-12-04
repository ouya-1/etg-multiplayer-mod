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
        public Vector2(float x, float y) { this.x = x; this.y = y; }
    }
    public class Transform { public Vector2 position; }
    public class GameObject { public bool destroyed; public bool activeInHierarchy = true; }
    public class Sprite { public bool enabled = true; }
    public class DebrisObject { public bool Static = true, HasBeenTriggered = true; }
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
    public class CurrencyPickup : PickupObject
    {
        public int currencyValue = 5;
        public bool IsMetaCurrency, PreventPickup;
        public bool fakeNull;
        public static bool operator ==(CurrencyPickup a, CurrencyPickup b)
        {
            bool aNull = object.ReferenceEquals(a, null) || a.fakeNull;
            bool bNull = object.ReferenceEquals(b, null) || b.fakeNull;
            if (aNull && bNull) return true;
            if (aNull || bNull) return false;
            return object.ReferenceEquals(a, b);
        }
        public static bool operator !=(CurrencyPickup a, CurrencyPickup b) { return !(a == b); }
        public override bool Equals(object obj) { return object.ReferenceEquals(this, obj); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    public class PlayerController { }
    public class GameManager
    {
        public static GameManager Instance = new GameManager();
        public bool IsFoyer, IsLoadingLevel;
        public PlayerController PrimaryPlayer = new PlayerController();
    }
    public static class Time { public static float unscaledTime; }
    public static class Mathf { public static int Clamp(int v, int lo, int hi) { return Math.Min(hi, Math.Max(lo, v)); } }
    public static class BankBagItem { public const float cachedCoinLifespan = 6f; }
    public class Peer { public int assignedSlot = 1, handle; public Guid participantId = Guid.NewGuid(), incarnationId = Guid.NewGuid(); }
    public static class EnvelopeCodec { public static Guid ReadGuid(byte[] p, int o) { return Guid.Empty; } }

    public partial class EtgMultiplayerPlugin
    {
        private const uint Magic = 123;
        private const byte ProtocolRevision = 255;
        private const int CoinClaimAttemptBudget = 40;
        private const float CoinClaimSlowRetrySeconds = 3f;
        private static EtgMultiplayerPlugin Instance;
        private bool hosting, sessionStarted = true, spawningSharedPickup, pendingStartSeen, applyingPickupGrant;
        private bool IsClient { get { return !hosting; } }
        private bool incomeBaselineInstalled = true, liveCoinsInstalled = true;
        private float followLoadTimer = -1f;
        private object clientLoadingFloor;
        private int hostFloorCounter = 1, myFloor = 1, mySlot = 1, personalWalletCoinDepth, manualPeer;
        private uint nextCoinId = 1u, nextCoinAnnounceToken = 1u;
        private ulong localCoinSourceEventId = 1UL;
        private int coinObserveEntryLog, groundLootTraceLines;
        private string groundLootTracePath;
        private long coinAnnounceDuplicates, coinAnnounceConflicts, coinAnnounceCapacityRejects,
            coinAnnounceAssetMisses, coinAnnounceValueMismatches, coinTerminalCapacityHolds,
            coinSourceMisses, metaCoinsRegistered, personalCoinsRegistered, coinSpawnsObserved, coinAnnounceRejects,
            coinAnnounceStarved, coinAnnounceRetries, coinAnnouncePersonalExpired, coinAnnounceVanished;
        private readonly Dictionary<int, object> netPickupsByObject = new Dictionary<int, object>();
        private readonly Dictionary<int, object> pendingLocalDrops = new Dictionary<int, object>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly List<string> logs = new List<string>();
        private readonly Dictionary<int, object> coinRemoveResends = new Dictionary<int, object>();
        private readonly Dictionary<int, object> coinBaselineDeliveries = new Dictionary<int, object>();
        private readonly Dictionary<int, object> clientClaims = new Dictionary<int, object>();
        private readonly HashSet<uint> pendingCoinExpirations = new HashSet<uint>();
        private uint coinSpawnResendAfter;
        private long metaCoinClaimsSent;
        private int resetLatches, baselineRequests;
        private CurrencyPickup template = new CurrencyPickup();

        private void SweepTrace(string text) { }
        private void LogBoth(string text) { logs.Add(text); }
        private bool IsLoadingLevelForCoins() { return false; }
        private void SendWorldPacket(byte[] packet, int peer) { sent.Add(packet); }
        private void BroadcastWorldPacket(byte[] packet) { sent.Add(packet); }
        private void ResetCoinPickupLatch(CurrencyPickup coin) { resetLatches++; }
        private void RequestIncomeBaseline(string reason) { baselineRequests++; }
        private int CoinWirePickupId(CurrencyPickup coin) { return coin.PickupObjectId; }
        private CurrencyPickup CoinPickupFromWire(ushort wireId) { return template; }
        private void RegisterHostWorldCoin(CurrencyPickup coin, Vector2 pos, int owner) { }
        private void CreateCoinReplica(WorldCoin coin, CurrencyPickup t) { coin.pickup = new CurrencyPickup(); coinIdByObject[coin.pickup.GetInstanceID()] = coin.coinId; }
        private void RetireCoinView(WorldCoin coin) { }
        private void TryAdvanceHostCoinCut() { }
        private bool TryExpireWorldCoin(WorldCoin coin, bool announce) { return true; }
        private readonly WalletApplication localWallet = new WalletApplication();
        private WalletApplication LocalWallet() { return localWallet; }
        private byte WalletAckState() { return 0; }
        private void QueueCoinBaseline(Peer peer) { }
        private void SendIncomeAck(ulong commit, byte state) { }
        private void HoldCoinGrant() { }
        private byte[] BuildCoinSpawn(WorldCoin coin) { return new byte[1]; }

        private static int checks, failures;
        private static void Check(bool cond, string name)
        {
            checks++;
            if (!cond) { failures++; Console.WriteLine("FAIL " + name); }
        }

        private static void C1_1_PerFrameBudgetNoBurst()
        {
            Time.unscaledTime = 10f;
            EtgMultiplayerPlugin c = new EtgMultiplayerPlugin();
            c.personalWalletCoinDepth = 1;
            for (int i = 0; i < 120; i++) c.ObserveWorldCoin(new CurrencyPickup());
            Check(c.sent.Count == 0 && c.announcedCoins.Count == 120, "C1-1-observe-queues-without-burst");
            int maxPerFrame = 0;
            int totalSent = 0;
            for (int frame = 0; frame < 10; frame++)
            {
                int before = c.sent.Count;
                c.TickClientAnnounces(10f + frame * 0.016f);
                int delta = c.sent.Count - before;
                if (delta > maxPerFrame) maxPerFrame = delta;
                totalSent += delta;
            }
            Check(maxPerFrame <= 24 && totalSent == 120, "C1-1-per-frame-budget-capped-at-24");
        }

        private static void C1_2_RetryPriorityPreventsStarvation20k()
        {
            Time.unscaledTime = 100f;
            EtgMultiplayerPlugin c = new EtgMultiplayerPlugin();
            int maxSteady = 0;
            for (int i = 1; i <= 20000; i++)
            {
                CurrencyPickup p = new CurrencyPickup();
                c.ObserveWorldCoin(p);
                c.TickClientAnnounces(Time.unscaledTime);
                uint token = (uint)i;
                uint coinId = (uint)i;
                WorldCoin wc = new WorldCoin { coinId = coinId, floor = 1, pickupObjectId = 68, revision = 1u, pickup = p };
                c.worldCoins[coinId] = wc;
                c.coinIdByObject[p.GetInstanceID()] = coinId;
                c.coinTerminals.MarkGrounded(coinId, 1u);
                c.HandleCoinAdopt(c.BuildCoinAdopt(token, coinId, 1u));
                if (c.announcedCoins.Count > maxSteady) maxSteady = c.announcedCoins.Count;
                c.worldCoins.Remove(coinId);
                c.coinIdByObject.Remove(p.GetInstanceID());
                c.coinTerminals.Clear();
            }
            Check(maxSteady <= 2 && c.announcedCoins.Count == 0, "C1-2-20k-announces-steady-state-le-2");
        }

        private static void C1_3_HeadOfLineWakeOnNewerAdopt()
        {
            Time.unscaledTime = 200f;
            EtgMultiplayerPlugin c = new EtgMultiplayerPlugin();
            CurrencyPickup p1 = new CurrencyPickup();
            CurrencyPickup p2 = new CurrencyPickup();
            CurrencyPickup p3 = new CurrencyPickup();
            c.ObserveWorldCoin(p1);
            c.ObserveWorldCoin(p2);
            c.ObserveWorldCoin(p3);
            c.TickClientAnnounces(200f);
            // Put token 1 into slow backoff (3s away)
            c.announcedCoins[1u].nextAttemptAt = 203.0f;
            c.sent.Clear();
            // Adopt token 2 at 200.1s -> must wake head token 1 immediately
            Time.unscaledTime = 200.1f;
            c.HandleCoinAdopt(c.BuildCoinAdopt(2u, 200u, 1u));
            Check(c.announcedCoins[1u].nextAttemptAt <= 200.1f, "C1-3-hol-wake-pulls-head-nextAttemptAt");
            c.TickClientAnnounces(200.1f);
            bool resentToken1 = false;
            for (int i = 0; i < c.sent.Count; i++)
                if (BitConverter.ToUInt32(c.sent[i], 6) == 1u) resentToken1 = true;
            Check(resentToken1, "C1-3-hol-wake-resends-head-within-0.5s");
            // Throttle check: adopting token 3 at 200.2s (<0.5s since last wake) must NOT wake again
            c.announcedCoins[1u].nextAttemptAt = 205.0f;
            Time.unscaledTime = 200.2f;
            c.HandleCoinAdopt(c.BuildCoinAdopt(3u, 300u, 1u));
            Check(c.announcedCoins[1u].nextAttemptAt >= 205.0f, "C1-3-hol-wake-throttled-0.5s");
        }

        private static void C1_4_AdoptedStopsResendingAnnounce()
        {
            Time.unscaledTime = 300f;
            EtgMultiplayerPlugin c = new EtgMultiplayerPlugin();
            CurrencyPickup p = new CurrencyPickup();
            c.ObserveWorldCoin(p);
            c.TickClientAnnounces(300f);
            c.HandleCoinAdopt(c.BuildCoinAdopt(1u, 55u, 1u));
            Check(c.announcedCoins.ContainsKey(1u) && c.announcedCoins[1u].adoptedCoinId == 55u, "C1-4-substate2-held");
            c.sent.Clear();
            c.TickClientAnnounces(305f);
            c.TickClientAnnounces(310f);
            Check(c.sent.Count == 0, "C1-4-adopted-never-resends-announce");
        }

        private static void C1_5_TransientInactiveGrace3s()
        {
            Time.unscaledTime = 400f;
            EtgMultiplayerPlugin c = new EtgMultiplayerPlugin();
            CurrencyPickup p = new CurrencyPickup();
            c.ObserveWorldCoin(p);
            c.TickClientAnnounces(400f);
            p.gameObject.activeInHierarchy = false;
            c.TickClientAnnounces(400.5f);
            c.TickClientAnnounces(403.4f); // 2.9s < 3.0s
            Check(c.announcedCoins.ContainsKey(1u), "C1-5-transient-inactive-under-3s-retained");
            p.gameObject.activeInHierarchy = true;
            c.TickClientAnnounces(403.5f);
            if (c.announcedCoins.ContainsKey(1u))
                Check(c.announcedCoins[1u].inactiveSince == 0f, "C1-5-active-resets-inactiveSince");
            p.gameObject.activeInHierarchy = false;
            c.TickClientAnnounces(404.0f);
            c.TickClientAnnounces(407.1f); // 3.1s >= 3.0s
            Check(!c.announcedCoins.ContainsKey(1u) && c.coinAnnounceVanished == 1 && c.baselineRequests == 0,
                "C1-5-inactive-over-3s-removed-without-baseline");
        }

        private static void C1_6_RejectedCoinObjectsReclaimedWithin1s()
        {
            Time.unscaledTime = 500f;
            EtgMultiplayerPlugin c = new EtgMultiplayerPlugin();
            CurrencyPickup p = new CurrencyPickup();
            c.ObserveWorldCoin(p);
            c.TickClientAnnounces(500f);
            c.HandleCoinAdopt(c.BuildCoinAdopt(1u, 0u, 0u));
            Check(c.rejectedCoinObjects.Count == 1, "C1-6-rejected-tracked");
            p.fakeNull = true; // Unity fake-null after Destroy
            c.TickClientAnnounces(501.0f);
            Check(c.rejectedCoinObjects.Count == 0 && c.rejectedCoinRefs.Count == 0,
                "C1-6-rejected-reclaimed-within-1s");
        }

        private static void C1_7_TickCurrencyIdentityReadsZero()
        {
            Time.unscaledTime = 600f;
            EtgMultiplayerPlugin c = new EtgMultiplayerPlugin();
            CurrencyPickup p1 = new CurrencyPickup();
            CurrencyPickup p2 = new CurrencyPickup();
            c.ObserveWorldCoin(p1);
            c.ObserveWorldCoin(p2);
            c.TickClientAnnounces(600f);
            c.HandleCoinAdopt(c.BuildCoinAdopt(1u, 0u, 0u));
            PickupObject.identityReads = 0;
            for (int f = 1; f <= 60; f++)
                c.TickClientAnnounces(600f + f * 0.05f);
            Check(PickupObject.identityReads == 0, "C1-7-steady-tick-identityReads-zero");
        }

        public static int Main()
        {
            C1_1_PerFrameBudgetNoBurst();
            C1_2_RetryPriorityPreventsStarvation20k();
            C1_3_HeadOfLineWakeOnNewerAdopt();
            C1_4_AdoptedStopsResendingAnnounce();
            C1_5_TransientInactiveGrace3s();
            C1_6_RejectedCoinObjectsReclaimedWithin1s();
            C1_7_TickCurrencyIdentityReadsZero();
            Console.WriteLine("C1-SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
