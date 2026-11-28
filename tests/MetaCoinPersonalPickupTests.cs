using System;
using System.Collections.Generic;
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
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static Vector2 zero { get { return new Vector2(0f, 0f); } }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static implicit operator Vector2(Vector3 v) { return new Vector2(v.x, v.y); }
    }
    public sealed class Transform { public Vector3 position; }
    public static class Time { public static float unscaledTime; }
}

public class PickupObject : UnityEngine.Object
{
    public GameObject gameObject = new GameObject();
    public Transform transform = new Transform();
    public int PickupObjectId = 68;
}
public sealed class CurrencyPickup : PickupObject
{
    public int currencyValue = 1;
    public bool IsMetaCurrency, PreventPickup;
    private bool m_hasBeenPickedUp;
    public void Latch() { m_hasBeenPickedUp = true; }
    public bool Latched { get { return m_hasBeenPickedUp; } }
}
public sealed class DebrisObject : UnityEngine.Object { public bool Static = true; }
public sealed class PlayerController { }
public sealed class GameManager
{
    public static readonly GameManager Instance = new GameManager();
    public static bool HasInstance { get { return true; } }
    public PlayerController PrimaryPlayer = new PlayerController();
}

namespace EtgMultiplayer
{
    internal static class WireSessionKey { public static string ShortId(Guid id) { return id.ToString("N").Substring(0, 8); } }
    public partial class EtgMultiplayerPlugin
    {
        private const uint Magic = 0x4D475445;
        private const byte ProtocolRevision = 91;
        private bool hosting;
        private bool IsClient { get { return !hosting; } }
        private int myFloor = 1, hostFloorCounter = 1;
        private bool replacingCoinNamespace, coinSnapshotApplying;
        private uint coinSnapshotRevisionBoundary;
        private long coinTerminalStaleRejects, coinTerminalCapacityHolds, liveBaselineInstalls, liveBaselineCoins;
        private long metaGhostTouches, metaCoinsCollectedNative, metaCoinClaimsSent, coinRemoveResendsSent;
        private int replicasCreated, replicasDestroyed, baselineRequests, expirations;
        private static string groundLootTracePath;
        private static long groundLootTraceLines;
        private static void SweepTrace(string line) { }
        private readonly Dictionary<int, uint> coinIdByObject = new Dictionary<int, uint>();
        private readonly Dictionary<uint, WorldCoin> worldCoins = new Dictionary<uint, WorldCoin>();
        private readonly Dictionary<uint, CoinRemoveResend> coinRemoveResends = new Dictionary<uint, CoinRemoveResend>();
        private readonly Dictionary<uint, CoinClaimTransaction> clientClaims = new Dictionary<uint, CoinClaimTransaction>();
        private readonly Dictionary<uint, AnnouncedCoin> announcedCoins = new Dictionary<uint, AnnouncedCoin>();
        private readonly Dictionary<object, object> coinBaselineDeliveries = new Dictionary<object, object>();
        private readonly HashSet<uint> pendingCoinExpirations = new HashSet<uint>();
        private readonly HashSet<uint> localCollectedMetaCoins = new HashSet<uint>();
        private readonly List<CoinFlight> coinFlights = new List<CoinFlight>();
        private readonly CoinTerminalLedger coinTerminals = new CoinTerminalLedger();
        private readonly IncomeLedger incomeLedger = new IncomeLedger();
        private static readonly System.Reflection.FieldInfo CoinPickupLatch = typeof(CurrencyPickup).GetField(
            "m_hasBeenPickedUp", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        private void ResetCoinPickupLatch(CurrencyPickup coin)
        {
            if (CoinPickupLatch != null) CoinPickupLatch.SetValue(coin, false);
        }
        private static bool IsFinite(float n) { return !float.IsNaN(n) && !float.IsInfinity(n); }
        private bool AcceptCoinPacket(ref byte[] packet) { return true; }
        private void RequestIncomeBaseline(string reason) { baselineRequests++; }
        private void LogBoth(string text) { }
        private sealed class CoinRemoveResend { }
        private sealed class CoinClaimTransaction { }
        private static readonly CurrencyPickup MetaTemplate = new CurrencyPickup { PickupObjectId = 297, IsMetaCurrency = true };
        private static CurrencyPickup CoinPickupFromWire(ushort id) { return id == 297 ? MetaTemplate : null; }
        private void CreateCoinReplica(WorldCoin coin, CurrencyPickup template)
        {
            replicasCreated++;
            CurrencyPickup replica = new CurrencyPickup { PickupObjectId = template.PickupObjectId, IsMetaCurrency = template.IsMetaCurrency, currencyValue = coin.amount };
            replica.transform.position = new Vector3(coin.position.x, coin.position.y, 0f);
            replica.gameObject.components[typeof(CurrencyPickup)] = replica;
            coin.pickup = replica;
            coin.isMeta = replica.IsMetaCurrency;
            coinIdByObject[replica.GetInstanceID()] = coin.coinId;
        }
        private void DestroyCoinReplica(uint coinId)
        {
            replicasDestroyed++;
            WorldCoin coin;
            if (!worldCoins.TryGetValue(coinId, out coin)) return;
            worldCoins.Remove(coinId);
            if (!ReferenceEquals(coin.pickup, null))
            {
                coinIdByObject.Remove(coin.pickup.GetInstanceID());
                if (coin.pickup != null) UnityEngine.Object.Destroy(coin.pickup.gameObject);
            }
        }
        private void RetireCoinView(WorldCoin coin)
        {
            if (coin != null && !ReferenceEquals(coin.pickup, null))
                coinIdByObject.Remove(coin.pickup.GetInstanceID());
            if (coin != null) coin.pickup = null;
        }
        private void FollowCoinWirePose(WorldCoin coin, Vector2 pose) { coin.position = pose; }
        private bool TryExpireWorldCoin(WorldCoin coin, bool announce) { expirations++; return true; }

        private static int checks, failures;
        private static void Check(bool ok, string name)
        {
            checks++;
            Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
            if (!ok) failures++;
        }

        private static byte[] SpawnPacket(uint coinId, uint revision, Vector2 pos)
        {
            byte[] packet = new byte[CoinSpawnPacketSize];
            packet[4] = MsgCoinSpawn;
            packet[5] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(coinId), 0, packet, 6, 4);
            Array.Copy(BitConverter.GetBytes((ushort)297), 0, packet, 10, 2);
            Array.Copy(BitConverter.GetBytes((ushort)1), 0, packet, 12, 2);
            Array.Copy(BitConverter.GetBytes(pos.x), 0, packet, 14, 4);
            Array.Copy(BitConverter.GetBytes(pos.y), 0, packet, 18, 4);
            Array.Copy(BitConverter.GetBytes(revision), 0, packet, 22, 4);
            Array.Copy(BitConverter.GetBytes(11UL), 0, packet, 26, 8);
            Array.Copy(BitConverter.GetBytes(1u), 0, packet, 34, 4);
            return packet;
        }

        private static byte[] BaselineRow(uint coinId, uint revision, Vector2 pos, ushort floor)
        {
            byte[] row = new byte[CoinBaselineCoinSize];
            Array.Copy(BitConverter.GetBytes(coinId), 0, row, 0, 4);
            Array.Copy(BitConverter.GetBytes((ushort)297), 0, row, 4, 2);
            Array.Copy(BitConverter.GetBytes((ushort)1), 0, row, 6, 2);
            Array.Copy(BitConverter.GetBytes(pos.x), 0, row, 8, 4);
            Array.Copy(BitConverter.GetBytes(pos.y), 0, row, 12, 4);
            Array.Copy(BitConverter.GetBytes(revision), 0, row, 16, 4);
            Array.Copy(BitConverter.GetBytes(11UL), 0, row, 20, 8);
            Array.Copy(BitConverter.GetBytes(1u), 0, row, 28, 4);
            Array.Copy(BitConverter.GetBytes(floor), 0, row, 32, 2);
            return row;
        }

        public static int RunMetaPersonalTests()
        {
            // Pure rule table checks.
            Check(MetaCoinRules.ShouldBlockMetaCollision(true, false, false, false, false),
                "rules-ghost-touch-blocked");
            Check(!MetaCoinRules.ShouldBlockMetaCollision(true, true, false, false, false),
                "rules-local-primary-player-allowed");
            Check(MetaCoinRules.ShouldBlockMetaCollision(true, true, true, false, false)
                && MetaCoinRules.ShouldBlockMetaCollision(true, true, false, true, false)
                && MetaCoinRules.ShouldBlockMetaCollision(true, true, false, false, true),
                "rules-foyer-and-loading-touches-blocked");
            Check(MetaCoinRules.ShouldSkipHostExpiryScan(true, true)
                && !MetaCoinRules.ShouldSkipHostExpiryScan(true, false)
                && !MetaCoinRules.ShouldSkipHostExpiryScan(false, true),
                "rules-host-expiry-skips-only-collected-meta");
            Check(MetaCoinRules.ShouldAllowHostSpawnResend(true, false)
                && !MetaCoinRules.ShouldAllowHostSpawnResend(false, false)
                && MetaCoinRules.ShouldAllowHostSpawnResend(false, true),
                "rules-host-spawn-resend-continues-for-collected-meta");
            Check(MetaCoinRules.ShouldSuppressClientMetaReplica(true)
                && !MetaCoinRules.ShouldSuppressClientMetaReplica(false),
                "rules-client-suppresses-already-collected-meta");
            Check(!MetaCoinRules.ShouldAttractMetaToRemote(true)
                && MetaCoinRules.ShouldAttractMetaToRemote(false),
                "rules-meta-currency-excluded-from-remote-attract");

            // End-to-end client behavior: spawn -> local pickup -> resend/baseline suppression -> floor clear reset.
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { hosting = false };
            client.HandleCoinSpawn(SpawnPacket(101u, 3u, new Vector2(10f, 12f)));
            Check(client.replicasCreated == 1 && client.worldCoins.ContainsKey(101u)
                && client.worldCoins[101u].pickup != null,
                "client-materializes-initial-meta-spawn");

            // Local primary player collects its copy natively.
            CurrencyPickup copy = client.worldCoins[101u].pickup;
            client.OnNativeMetaPickup(copy, GameManager.Instance.PrimaryPlayer);
            UnityEngine.Object.Destroy(copy.gameObject);
            Check(client.localCollectedMetaCoins.Contains(101u) && !client.worldCoins.ContainsKey(101u)
                && client.metaCoinsCollectedNative == 1 && !client.coinTerminals.IsTerminal(101u),
                "client-records-local-collection-without-global-terminal");

            // Late MsgCoinSpawn resend from host must NOT respawn the collected meta coin.
            client.HandleCoinSpawn(SpawnPacket(101u, 3u, new Vector2(11f, 13f)));
            Check(client.replicasCreated == 1 && !client.worldCoins.ContainsKey(101u),
                "client-late-spawn-resend-does-not-duplicate-collected-meta");

            // MsgCoinBaseline from host (where coin 101 is still live for another peer) must succeed
            // cleanly WITHOUT re-spawning coin 101.
            bool complete = client.ApplyLiveCoinBaseline(BaselineRow(101u, 3u, new Vector2(11f, 13f), 1), 0, 1, new[] { MetaTemplate });
            Check(complete && client.replicasCreated == 1 && !client.worldCoins.ContainsKey(101u)
                && client.baselineRequests == 0,
                "client-baseline-does-not-recreate-collected-meta");

            // Floor transition clears localCollectedMetaCoins so IDs on a new session/reset start clean.
            client.ClearWorldCoins();
            Check(client.localCollectedMetaCoins.Count == 0,
                "floor-clear-resets-local-collected-meta-set");

            Console.WriteLine("META-PERSONAL checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }

    public static class MetaCoinPersonalPickupProgram
    {
        public static int Main() { return EtgMultiplayerPlugin.RunMetaPersonalTests(); }
    }
}
