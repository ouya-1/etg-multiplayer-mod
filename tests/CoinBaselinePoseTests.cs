using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // #382: coin baseline pose contract. The builder and installer are sliced verbatim from the
    // product; only the Unity surface and the replica factory are stubbed.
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
        public static implicit operator Vector2(Vector3 v) { return new Vector2(v.x, v.y); }
    }
    public class Transform { public Vector3 position; }
    public class GameObject
    {
        private readonly List<object> components = new List<object>();
        internal void AddComponent(object value) { components.Add(value); }
        public T GetComponent<T>() where T : class
        {
            foreach (object value in components) if (value is T) return (T)value;
            return null;
        }
    }
    public class SpeculativeRigidbody { public int initializations; public void Reinitialize() { initializations++; } }
    public class CurrencyPickup
    {
        public Transform transform = new Transform();
        public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
        public GameObject gameObject = new GameObject();
    }
    public class DebrisObject { public bool Static; }
    public class PickupMover { public bool enabled; }
    public class Renderer { public bool enabled = true; }
    public class tk2dBaseSprite { }
    public class BankBagItem { public static float cachedCoinLifespan = 15f; }
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static float Clamp(float v, float min, float max) { return v < min ? min : (v > max ? max : v); }
        public static float Max(float a, float b) { return a > b ? a : b; }
        public static int RoundToInt(float f) { return (int)Math.Round(f); }
    }
    internal static class PersonalCoinRules
    {
        public static float ResolveLifespanSeconds(float lifespan) { return lifespan > 0f ? lifespan : 15f; }
    }
    // The income ledger only uses this to format diagnostics; the wire key itself is not under test.
    internal static class WireSessionKey { public static string ShortId(Guid id) { return id.ToString("N").Substring(0, 8); } }

    public partial class EtgMultiplayerPlugin
    {
        private readonly List<CoinFlight> coinFlights = new List<CoinFlight>();
        private readonly HashSet<uint> localCollectedMetaCoins = new HashSet<uint>();
        private const uint Magic = 0x4D475445;
        private const byte ProtocolRevision = 143;
        private bool fixtureClient = true;
        private bool IsClient { get { return fixtureClient; } }
        private int myFloor = 1, hostFloorCounter = 1;
        private bool replacingCoinNamespace;
        private bool coinSnapshotApplying;
        private uint coinSnapshotRevisionBoundary;
        private long coinTerminalCapacityHolds, liveBaselineInstalls, liveBaselineCoins;
        private int baselineRequests, replicasCreated, replicasDestroyed;
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private Guid IncomeBranch() { return new Guid("3b2d6c1e-4f5a-4c0b-9e7d-1a2b3c4d5e6f"); }
        private byte[] StampCoinPacket(byte[] payload, ulong generation = 0) { return payload; }
        private void RequestIncomeBaseline(string reason) { baselineRequests++; }
        private void DestroyCoinReplica(uint coinId)
        {
            replicasDestroyed++;
            WorldCoin coin;
            if (worldCoins.TryGetValue(coinId, out coin)) { coin.pickup = null; worldCoins.Remove(coinId); }
        }
        private void CreateCoinReplica(WorldCoin coin, CurrencyPickup template = null)
        {
            replicasCreated++;
            CurrencyPickup replica = new CurrencyPickup();
            replica.transform.position = new Vector3(coin.position.x, coin.position.y, 0f);
            replica.gameObject.AddComponent(new DebrisObject { Static = false });
            coin.pickup = replica;
        }

        private static int checks, failures;
        private static void Check(bool ok, string name)
        {
            checks++;
            Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
            if (!ok) failures++;
        }
        private static bool Near(float a, float b) { return Math.Abs(a - b) < 0.001f; }

        private static WorldCoin HostCoin(uint id, Vector2 entry, CurrencyPickup pickup)
        {
            WorldCoin coin = new WorldCoin();
            coin.coinId = id; coin.pickupObjectId = 297; coin.amount = 5; coin.position = entry;
            coin.phase = CoinPhaseGrounded; coin.revision = 9u; coin.sourceEventId = 11UL; coin.ordinal = 2u;
            coin.floor = 1; coin.pickup = pickup;
            return coin;
        }
        // The coin rows follow the header, the terminal count and the (empty) terminal prefix.
        private static int RowOffset(byte[] payload, int row)
        {
            int terminals = BitConverter.ToUInt16(payload, 42);
            return 42 + 2 + terminals * CoinBaselineTerminalSize + 2 + row * CoinBaselineCoinSize;
        }
        private static byte[] Row(uint id, Vector2 pose, ushort floor)
        {
            byte[] row = new byte[CoinBaselineCoinSize];
            Array.Copy(BitConverter.GetBytes(id), 0, row, 0, 4);
            Array.Copy(BitConverter.GetBytes((ushort)297), 0, row, 4, 2);
            Array.Copy(BitConverter.GetBytes((ushort)5), 0, row, 6, 2);
            Array.Copy(BitConverter.GetBytes(pose.x), 0, row, 8, 4);
            Array.Copy(BitConverter.GetBytes(pose.y), 0, row, 12, 4);
            Array.Copy(BitConverter.GetBytes(9u), 0, row, 16, 4);
            Array.Copy(BitConverter.GetBytes(11UL), 0, row, 20, 8);
            Array.Copy(BitConverter.GetBytes(2u), 0, row, 28, 4);
            Array.Copy(BitConverter.GetBytes(floor), 0, row, 32, 2);
            return row;
        }
        // A client that already shows coin 41 at its entry pose, as left by the first 0x40 spawn.
        private static EtgMultiplayerPlugin ClientWithReplica(bool landed, out CurrencyPickup replica)
        {
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
            WorldCoin coin = HostCoin(41u, new Vector2(174.5f, 20.125f), null);
            client.coinTerminals.MarkGrounded(41u, 9u);
            client.worldCoins[41u] = coin;
            client.CreateCoinReplica(coin);
            replica = coin.pickup;
            replica.gameObject.GetComponent<DebrisObject>().Static = landed;
            client.replicasCreated = 0;
            return client;
        }

        public static int RunBaselinePoseCases()
        {
            // ---- host builder ----
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            host.fixtureClient = false;
            CurrencyPickup moved = new CurrencyPickup();
            moved.transform.position = new Vector3(176.75f, 22.25f, 0f);
            host.coinTerminals.MarkGrounded(41u, 9u);
            host.worldCoins[41u] = HostCoin(41u, new Vector2(174.5f, 20.125f), moved);
            byte[] payload = host.BuildCoinBaseline();
            int at = RowOffset(payload, 0);
            Check(BitConverter.ToUInt16(payload, 44) == 1, "builder-one-live-row");
            Check(Near(BitConverter.ToSingle(payload, at + 8), 176.75f) && Near(BitConverter.ToSingle(payload, at + 12), 22.25f),
                "builder-baseline-carries-current-landing");
            Check(Math.Abs(BitConverter.ToSingle(payload, at + 8) - 174.5f) > 1f, "builder-baseline-is-not-entry-pose");
            Check(BitConverter.ToUInt32(payload, at) == 41u && BitConverter.ToUInt16(payload, at + 6) == 5
                && BitConverter.ToUInt32(payload, at + 16) == 9u && BitConverter.ToUInt16(payload, at + 32) == 1,
                "builder-other-row-fields-unchanged");

            EtgMultiplayerPlugin orphanHost = new EtgMultiplayerPlugin();
            orphanHost.fixtureClient = false;
            orphanHost.coinTerminals.MarkGrounded(42u, 9u);
            orphanHost.worldCoins[42u] = HostCoin(42u, new Vector2(174.5f, 20.125f), null);
            byte[] orphan = orphanHost.BuildCoinBaseline();
            int oat = RowOffset(orphan, 0);
            Check(Near(BitConverter.ToSingle(orphan, oat + 8), 174.5f) && Near(BitConverter.ToSingle(orphan, oat + 12), 20.125f),
                "builder-missing-copy-falls-back-to-recorded-pose");

            EtgMultiplayerPlugin nanHost = new EtgMultiplayerPlugin();
            nanHost.fixtureClient = false;
            CurrencyPickup broken = new CurrencyPickup();
            broken.transform.position = new Vector3(Single.NaN, 22.25f, 0f);
            nanHost.coinTerminals.MarkGrounded(43u, 9u);
            nanHost.worldCoins[43u] = HostCoin(43u, new Vector2(174.5f, 20.125f), broken);
            byte[] nan = nanHost.BuildCoinBaseline();
            Check(Near(BitConverter.ToSingle(nan, RowOffset(nan, 0) + 8), 174.5f), "builder-non-finite-live-pose-never-sent");

            // ---- client installer: an existing, already-landed copy follows the baseline ----
            CurrencyPickup replica;
            EtgMultiplayerPlugin client = ClientWithReplica(true, out replica);
            byte[] rows = Row(41u, new Vector2(176.75f, 22.25f), 1);
            bool complete = client.ApplyLiveCoinBaseline(rows, 0, 1);
            Check(complete && client.liveBaselineInstalls == 1, "apply-existing-row-completes-install");
            Check(Near(replica.transform.position.x, 176.75f) && Near(replica.transform.position.y, 22.25f),
                "apply-existing-landed-replica-follows-baseline-pose");
            Check(Near(client.worldCoins[41u].position.x, 176.75f) && Near(client.worldCoins[41u].position.y, 22.25f),
                "apply-recorded-pose-follows-baseline");
            Check(replica.specRigidbody.initializations == 1, "apply-collider-reinitialized-after-move");
            Check(ReferenceEquals(client.worldCoins[41u].pickup, replica) && client.replicasCreated == 0
                && client.replicasDestroyed == 0 && client.worldCoins[41u].phase == CoinPhaseGrounded,
                "apply-follow-keeps-the-same-replica-and-authority");

            client.ApplyLiveCoinBaseline(Row(41u, new Vector2(176.85f, 22.3f), 1), 0, 1);
            Check(Near(replica.transform.position.x, 176.75f) && replica.specRigidbody.initializations == 1,
                "apply-dead-zone-jitter-does-not-move");

            CurrencyPickup bouncing;
            EtgMultiplayerPlugin airborne = ClientWithReplica(false, out bouncing);
            airborne.ApplyLiveCoinBaseline(Row(41u, new Vector2(180f, 30f), 1), 0, 1);
            Check(Near(bouncing.transform.position.x, 174.5f) && bouncing.specRigidbody.initializations == 0,
                "apply-still-bouncing-local-copy-is-left-alone");
            // The packet that arrived mid-bounce already recorded the target; once the copy lands, the same
            // pose must still pull it over instead of being swallowed by the dead zone.
            bouncing.gameObject.GetComponent<DebrisObject>().Static = true;
            airborne.ApplyLiveCoinBaseline(Row(41u, new Vector2(180f, 30f), 1), 0, 1);
            Check(Near(bouncing.transform.position.x, 180f) && Near(bouncing.transform.position.y, 30f)
                && bouncing.specRigidbody.initializations == 1, "apply-copy-that-landed-later-follows-the-same-pose");

            CurrencyPickup flying;
            EtgMultiplayerPlugin collecting = ClientWithReplica(true, out flying);
            collecting.coinFlights.Add(new CoinFlight { coin = collecting.worldCoins[41u] });
            collecting.ApplyLiveCoinBaseline(Row(41u, new Vector2(180f, 30f), 1), 0, 1);
            Check(Near(flying.transform.position.x, 174.5f) && flying.specRigidbody.initializations == 0,
                "apply-coin-in-collect-flight-is-not-dragged");

            CurrencyPickup taken;
            EtgMultiplayerPlugin collected = ClientWithReplica(true, out taken);
            collected.worldCoins[41u].phase = CoinPhaseCollected;
            collected.ApplyLiveCoinBaseline(Row(41u, new Vector2(180f, 30f), 1), 0, 1);
            Check(Near(taken.transform.position.x, 174.5f) && collected.replicasDestroyed == 0
                && collected.worldCoins[41u].phase == CoinPhaseCollected, "apply-non-grounded-coin-is-not-moved");

            // ---- unchanged installer paths ----
            EtgMultiplayerPlugin fresh = new EtgMultiplayerPlugin();
            fresh.ApplyLiveCoinBaseline(Row(44u, new Vector2(176.75f, 22.25f), 1), 0, 1);
            Check(fresh.worldCoins.ContainsKey(44u) && fresh.replicasCreated == 1
                && Near(fresh.worldCoins[44u].pickup.transform.position.x, 176.75f),
                "apply-new-coin-materializes-at-baseline-pose");

            EtgMultiplayerPlugin lost = new EtgMultiplayerPlugin();
            lost.coinTerminals.MarkGrounded(45u, 9u);
            lost.worldCoins[45u] = HostCoin(45u, new Vector2(174.5f, 20.125f), null);
            lost.ApplyLiveCoinBaseline(Row(45u, new Vector2(176.75f, 22.25f), 1), 0, 1);
            Check(lost.replicasDestroyed == 1 && lost.replicasCreated == 1 && lost.worldCoins[45u].pickup != null
                && Near(lost.worldCoins[45u].pickup.transform.position.x, 176.75f),
                "apply-grounded-coin-without-copy-is-recreated-at-baseline-pose");

            EtgMultiplayerPlugin otherFloor = new EtgMultiplayerPlugin();
            otherFloor.ApplyLiveCoinBaseline(Row(46u, new Vector2(176.75f, 22.25f), 2), 0, 1);
            Check(!otherFloor.worldCoins.ContainsKey(46u) && otherFloor.replicasCreated == 0,
                "apply-other-floor-row-ignored");

            Console.WriteLine("COIN-BASELINE-POSE " + (failures == 0 ? "PASS" : "FAIL")
                + " checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
    public static class CoinBaselinePoseProgram
    {
        public static int Main() { return EtgMultiplayerPlugin.RunBaselinePoseCases(); }
    }
}
