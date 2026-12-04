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
        private const int MaxPeers = 3;
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private long coinAnnounceDuplicates, coinAnnounceConflicts, coinAnnounceCapacityRejects,
            coinAnnounceAssetMisses, coinAnnounceValueMismatches, coinTerminalCapacityHolds,
            coinSourceMisses, metaCoinsRegistered, personalCoinsRegistered, coinSpawnsObserved, coinAnnounceRejects,
            coinAnnounceStarved, coinAnnounceRetries, coinAnnouncePersonalExpired, coinAnnounceVanished,
            coinAnnounceInvalid, coinAnnounceBelowCut, coinAnnouncePressureWarnings;
        private float coinAnnounceBelowCutLogAt = -10f;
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
        private byte[] Request(uint token, uint ordinal = 0, ushort pickup = 68, uint minUnadopted = 0u)
        {
            byte[] packet = BuildCoinAnnounce(new AnnouncedCoin { token = token, pickupObjectId = pickup,
                amount = 999, sourceEventId = token, ordinal = ordinal }, new CurrencyPickup());
            uint minVal = minUnadopted == 0u ? token : minUnadopted;
            Array.Copy(BitConverter.GetBytes(minVal), 0, packet, 34, 4);
            return packet;
        }
        private uint LastCoin() { return BitConverter.ToUInt32(sent[sent.Count - 1], 10); }
        private static void Announcements()
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting = true };
            Peer peer = new Peer();
            host.HandleCoinAnnounce(host.Request(10, 0, 68, 2u), peer);
            Check(host.worldCoins.Count == 1 && host.worldCoins[host.LastCoin()].amount == 5, "host-prices-coin");
            host.HandleCoinAnnounce(host.Request(2, 0, 68, 2u), peer);
            Check(host.worldCoins.Count == 2, "unseen-out-of-order-token-accepted");
            uint before = host.nextCoinId;
            host.HandleCoinAnnounce(host.Request(10, 0, 68, 2u), peer);
            Check(host.nextCoinId == before && host.LastCoin() == 1, "accepted-retry-replays-receipt");
            int replies = host.sent.Count;
            host.HandleCoinAnnounce(host.Request(10, 1, 68, 2u), peer);
            Check(host.sent.Count == replies && host.nextCoinId == before, "conflicting-token-keeps-first-decision");
            host.HandleCoinAnnounce(host.Request(20, PersonalCoinRules.EncodePersonalOrdinal(3, 20)), peer);
            WorldCoin wallet = host.worldCoins[host.LastCoin()];
            Check(wallet.personalOwnerSlot == 1 && PersonalCoinRules.PersonalOwnerSlot(wallet.ordinal) == 1,
                "wallet-owner-comes-from-connection");
            Peer second = new Peer { assignedSlot = 2 };
            host.HandleCoinAnnounce(host.Request(20, PersonalCoinRules.EncodePersonalOrdinal(1, 20)), second);
            Check(host.worldCoins[host.LastCoin()].personalOwnerSlot == 2, "second-wallet-keeps-own-owner");
            Check(host.incomeLedger.CommitSeq == 0 && host.incomeLedger.TotalCommitted == 0, "announcements-never-credit-wallet");
            host.HandleCoinAnnounce(host.Request(30, 0, 999, 30u), peer);
            host.HandleCoinAnnounce(host.Request(30, 0, 68, 30u), peer);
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
            // C2-1: Out-of-order (100, min=50) then (50, min=50) -> both mint normally
            EtgMultiplayerPlugin c21 = new EtgMultiplayerPlugin { hosting = true };
            Peer p21 = new Peer();
            c21.HandleCoinAnnounce(c21.Request(100u, 0, 68, 50u), p21);
            c21.HandleCoinAnnounce(c21.Request(50u, 0, 68, 50u), p21);
            Check(c21.worldCoins.Count == 2, "C2-1-out-of-order-both-mint");

            // C2-2: UDP reorder + drop: Adopt(50) lost, client sends 51..200 with min=50, then retries 50 -> replays original coinId
            EtgMultiplayerPlugin c22 = new EtgMultiplayerPlugin { hosting = true };
            Peer p22 = new Peer();
            c22.HandleCoinAnnounce(c22.Request(50u, 0, 68, 50u), p22);
            uint coin50 = c22.LastCoin();
            c22.worldCoins.Clear();
            for (uint t = 51u; t <= 200u; t++)
            {
                c22.HandleCoinAnnounce(c22.Request(t, 0, 68, 50u), p22);
                c22.worldCoins.Clear();
            }
            uint beforeRetry50 = c22.nextCoinId;
            c22.HandleCoinAnnounce(c22.Request(50u, 0, 68, 50u), p22);
            Check(c22.nextCoinId == beforeRetry50 && c22.LastCoin() == coin50, "C2-2-udp-drop-retry-replays-original");

            // C2-3: After 50 settled & (201, min=201) advances ConfirmedCut and prunes 50, late ghost (50, min=50) never re-mints
            c22.HandleCoinAnnounce(c22.Request(201u, 0, 68, 201u), p22);
            c22.worldCoins.Clear();
            uint beforeGhost = c22.nextCoinId;
            int activeBeforeGhost = c22.announceWindows[p22.participantId].Active.Count;
            c22.HandleCoinAnnounce(c22.Request(50u, 0, 68, 50u), p22);
            Check(c22.worldCoins.Count == 0 && c22.nextCoinId == beforeGhost
                && activeBeforeGhost <= 2 && c22.announceWindows[p22.participantId].Active.Count <= 2
                && c22.coinAnnounceBelowCut == 1,
                "C2-3-late-ghost-below-cut-never-remints");

            // C2-4: Permanently rejected token 50 pruned behind ConfirmedCut=201 -> late ghost never re-mints
            EtgMultiplayerPlugin c24 = new EtgMultiplayerPlugin { hosting = true, template = null };
            Peer p24 = new Peer();
            c24.HandleCoinAnnounce(c24.Request(50u, 0, 68, 50u), p24);
            c24.template = new CurrencyPickup();
            c24.HandleCoinAnnounce(c24.Request(201u, 0, 68, 201u), p24);
            c24.worldCoins.Clear();
            uint beforeRejGhost = c24.nextCoinId;
            c24.HandleCoinAnnounce(c24.Request(50u, 0, 68, 50u), p24);
            Check(c24.worldCoins.Count == 0 && c24.nextCoinId == beforeRejGhost,
                "C2-4-rejected-below-cut-never-remints");

            // C2-5: Invalid watermark (token=50, min=100) rejected by Step 1 without advancing ConfirmedCut
            EtgMultiplayerPlugin c25 = new EtgMultiplayerPlugin { hosting = true };
            Peer p25 = new Peer();
            c25.HandleCoinAnnounce(c25.Request(10u, 0, 68, 10u), p25);
            c25.HandleCoinAnnounce(c25.Request(50u, 0, 68, 100u), p25);
            Check(c25.coinAnnounceInvalid == 1 && c25.announceWindows[p25.participantId].ConfirmedCut == 10u,
                "C2-5-invalid-watermark-rejected");

            // C2-6: 20,000 announces on same floor -> steady-state Active.Count <= 2
            EtgMultiplayerPlugin c26 = new EtgMultiplayerPlugin { hosting = true };
            Peer p26 = new Peer();
            int maxActive20k = 0;
            for (uint t = 1u; t <= 20000u; t++)
            {
                c26.HandleCoinAnnounce(c26.Request(t, 0, 68, t), p26);
                int cur = c26.announceWindows[p26.participantId].Active.Count;
                if (cur > maxActive20k) maxActive20k = cur;
                c26.worldCoins.Clear();
                c26.coinTerminals.Clear();
            }
            Check(maxActive20k <= 2 && c26.announceWindows[p26.participantId].Active.Count <= 2,
                "C2-6-20k-announces-active-le-2");

            // C2-7: 24-bit ring wraparound 0x00FFFFFC -> 0x00FFFFFE -> 1 -> 2
            EtgMultiplayerPlugin c27 = new EtgMultiplayerPlugin { hosting = true };
            Peer p27 = new Peer();
            uint[] seq = new uint[] { 0x00FFFFFCu, 0x00FFFFFDu, 0x00FFFFFEu, 1u, 2u };
            for (int i = 0; i < seq.Length; i++)
            {
                c27.HandleCoinAnnounce(c27.Request(seq[i], 0, 68, seq[i]), p27);
                c27.worldCoins.Clear();
            }
            uint beforeWrapGhost = c27.nextCoinId;
            c27.HandleCoinAnnounce(c27.Request(0x00FFFFFCu, 0, 68, 0x00FFFFFCu), p27);
            Check(c27.nextCoinId == beforeWrapGhost && c27.announceWindows[p27.participantId].ConfirmedCut == 2u
                && c27.announceWindows[p27.participantId].Active.Count == 1,
                "C2-7-24bit-wraparound-cut-prune-dedup");

            // C2-8: Bucket hard cap <= MaxPeers (3) across 50 disconnect/reconnects with changing participantIds
            EtgMultiplayerPlugin c28 = new EtgMultiplayerPlugin { hosting = true };
            int maxBuckets = 0;
            for (int i = 0; i < 50; i++)
            {
                Peer np = new Peer { assignedSlot = (i % 3) + 1 };
                c28.peers.Clear();
                c28.peers[i] = np;
                c28.HandleCoinAnnounce(c28.Request(1u, 0, 68, 1u), np);
                if (c28.announceWindows.Count > maxBuckets) maxBuckets = c28.announceWindows.Count;
                c28.worldCoins.Clear();
            }
            Check(maxBuckets <= MaxPeers && c28.announceWindows.Count <= MaxPeers,
                "C2-8-bucket-count-capped-at-max-peers");

            // C2-9: Starved token 1 holds window until Active == MaxActiveAnnounceWindow (16384), triggers defer (0,1), floor change recovers immediately
            EtgMultiplayerPlugin c29 = new EtgMultiplayerPlugin { hosting = true, template = null };
            Peer p29 = new Peer();
            for (uint t = 1u; t <= (uint)MaxActiveAnnounceWindow; t++)
                c29.HandleCoinAnnounce(c29.Request(t, 0, 68, 1u), p29);
            c29.template = new CurrencyPickup();
            uint overflowToken = (uint)MaxActiveAnnounceWindow + 1u;
            c29.HandleCoinAnnounce(c29.Request(overflowToken, 0, 68, 1u), p29);
            byte[] overflowAdopt = c29.sent[c29.sent.Count - 1];
            uint overflowCoinId = BitConverter.ToUInt32(overflowAdopt, 10);
            uint overflowRevision = BitConverter.ToUInt32(overflowAdopt, 14);
            c29.hostFloorCounter++;
            c29.HandleCoinAnnounce(c29.Request(1u, 0, 68, 1u), p29);
            Check(overflowCoinId == 0u && overflowRevision == 1u && c29.worldCoins.Count == 1
                && c29.announceWindows[p29.participantId].Active.Count == 1,
                "C2-9-active-cap-16384-defers-and-floor-recovers");

            // C2-10: Wire size 38B (plus 8B coinNamespace tail = 46B stamped)
            byte[] c210Pkt = c29.Request(1u, 0, 68, 1u);
            ulong c210Gen;
            bool c210Unpacked = UnpackCoinPacket(ref c210Pkt, out c210Gen);
            Check(CoinAnnouncePacketSize == 38 && c210Unpacked && c210Pkt.Length == 38 && c210Gen != 0,
                "C2-10-announce-packet-38b");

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
            liveCapHost.HandleCoinAnnounce(liveCapHost.Request(77u), p29);
            byte[] liveDeferAdopt = liveCapHost.sent[liveCapHost.sent.Count - 1];
            Check(BitConverter.ToUInt32(liveDeferAdopt, 10) == 0u && BitConverter.ToUInt32(liveDeferAdopt, 14) == 1u,
                "live-capacity-sends-recoverable-defer");
            liveCapHost.worldCoins.Clear();
            liveCapHost.HandleCoinAnnounce(liveCapHost.Request(77u), p29);
            Check(liveCapHost.worldCoins.Count == 1 && liveCapHost.LastCoin() != 0u,
                "live-capacity-defer-recovers-without-loss");

            Peer other = new Peer();
            c29.HandleCoinAnnounce(c29.Request(1u, 0, 68, 1u), other);
            other.incarnationId = Guid.NewGuid();
            c29.HandleCoinAnnounce(c29.Request(1u, 0, 68, 1u), other);
            Check(c29.worldCoins.Count == 3, "participant-and-incarnation-isolate-token");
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
