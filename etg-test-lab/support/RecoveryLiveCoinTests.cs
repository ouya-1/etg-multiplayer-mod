using System;
using System.Collections.Generic;
using UnityEngine;

// Engine allocation/lifetime, file I/O and delivery are boundaries; coin
// decoding, creation, registry, readiness, wallet and retry throttling are product.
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
        public CurrencyPickup AddCurrency()
        {
            CurrencyPickup value = new CurrencyPickup(); value.gameObject = this;
            components[typeof(CurrencyPickup)] = value; return value;
        }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        // #382: ApplyLiveCoinBaseline 走与重播同一套跟位守卫，需要这两个成员。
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
}
public class PickupObject : UnityEngine.Object
{
    public GameObject gameObject;
    public Transform transform = new Transform();
    public int PickupObjectId = 68;
}
public sealed class CurrencyPickup : PickupObject
{
    public int currencyValue;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public bool IsMetaCurrency, PreventPickup;
    private bool m_hasBeenPickedUp;
    public void FixtureTouch() { m_hasBeenPickedUp = true; }
    public bool FixtureLatched { get { return m_hasBeenPickedUp; } }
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
    public void Trigger(Vector3 velocity, float height) { triggers++; }
}
public static class SpawnManager
{
    public static int mode, calls;
    public static Action onSpawn;
    public static GameObject last;
    public static GameObject SpawnDebris(GameObject template, Vector3 position, Quaternion rotation)
    {
        calls++;
        if (onSpawn != null) onSpawn();
        if (mode == 3) throw new InvalidOperationException("injected coin spawn failure");
        if (mode == 1) return null;
        last = new GameObject();
        if (mode != 2) last.AddCurrency();
        return last;
    }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // The runner must project both PickupsLocalState.spawn and the currency gate.
        private EtgMultiplayerPlugin currencyState { get { return this; } }
        private readonly HashSet<uint> localCollectedMetaCoins = new HashSet<uint>();
        private static void SweepTrace(string value) { }
        private static EtgMultiplayerPlugin CoinClient()
        {
            GameManager.Instance = new GameManager();
            GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency = 83;
            PickupObjectDatabase.source = new GameObject().AddCurrency();
            SpawnManager.mode = SpawnManager.calls = DebrisObject.triggers = 0;
            SpawnManager.last = null; SpawnManager.onSpawn = null; Time.unscaledTime = 0;
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            p.hosting = false; p.currencyState.InvalidatePair(); p.wallet.Reset(p.participantId, p.IncomeBranch()); return p;
        }
        private static byte[] CoinPacket(uint id, ushort floor)
        {
            byte[] packet = new byte[CoinBaselineCoinSize];
            Array.Copy(BitConverter.GetBytes(id), 0, packet, 0, 4);
            Array.Copy(BitConverter.GetBytes((ushort)68), 0, packet, 4, 2);
            Array.Copy(BitConverter.GetBytes((ushort)5), 0, packet, 6, 2);
            Array.Copy(BitConverter.GetBytes(2.5f), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(3.5f), 0, packet, 12, 4);
            Array.Copy(BitConverter.GetBytes(1u), 0, packet, 16, 4);
            Array.Copy(BitConverter.GetBytes(9UL), 0, packet, 20, 8);
            Array.Copy(BitConverter.GetBytes(2u), 0, packet, 28, 4);
            Array.Copy(BitConverter.GetBytes(floor), 0, packet, 32, 2);
            return packet;
        }
        private void InstallCoinPacket(byte[] packet)
        {
            InstallIncomeBaseline(7, 50, 0, packet, 0, 0, 0, packet.Length / CoinBaselineCoinSize, IncomeBranch());
            TickRecoveryBarrier();
        }
        public static int LiveCoinCases()
        {
            string[] failuresToInject = { "missing-template", "null-spawn", "missing-component" };
            for (int variant = 0; variant < 3; variant++)
            {
                EtgMultiplayerPlugin p = CoinClient();
                if (variant == 0) PickupObjectDatabase.source = null; else SpawnManager.mode = variant;
                byte[] packet = CoinPacket(12, 1);
                string name = failuresToInject[variant];
                p.InstallCoinPacket(packet);
                Check(!p.liveCoinsInstalled && !p.incomeBaselineInstalled && !p.recoveryReadiness.GameplayAllowed
                    && p.worldCoins.ContainsKey(12) && p.worldCoins[12].pickup == null,
                    name + "-failed-materialization-stays-pending");
                Check(p.wallet.InMemoryAppliedEarned == 50 && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 133,
                    name + "-wallet-applied-once-despite-presentation-failure");
                if (variant == 2)
                    Check(!ReferenceEquals(SpawnManager.last, null) && SpawnManager.last.destroyed,
                        "missing-component-orphan-is-destroyed");
                if (!p.incomeBaselineInstalled) p.RequestIncomeBaseline("fixture-retry");
                Check(p.lastAckState == AckNeedBaseline, name + "-pending-install-can-request-baseline");
                int acks = p.acknowledgements;
                p.RequestIncomeBaseline("fixture-repeat");
                Check(p.acknowledgements == acks, name + "-request-throttle-preserved");
                PickupObjectDatabase.source = new GameObject().AddCurrency(); SpawnManager.mode = 0;
                p.InstallCoinPacket(packet);
                Check(p.liveCoinsInstalled && p.incomeBaselineInstalled && p.recoveryReadiness.GameplayAllowed
                    && p.worldCoins[12].pickup != null && p.worldCoins[12].pickup.currencyValue == 5
                    && p.coinIdByObject[p.worldCoins[12].pickup.GetInstanceID()] == 12,
                    name + "-retry-creates-and-registers-exact-coin");
                Check(GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 133 && DebrisObject.triggers == 1,
                    name + "-retry-never-recredits");
                int calls = SpawnManager.calls;
                p.InstallCoinPacket(packet);
                Check(SpawnManager.calls == calls && DebrisObject.triggers == 1 && p.worldCoins.Count == 1,
                    name + "-complete-duplicate-does-not-create-again");
            }
            EtgMultiplayerPlugin lifetime = CoinClient();
            byte[] one = CoinPacket(14, 1);
            lifetime.InstallCoinPacket(one);
            CurrencyPickup first = lifetime.worldCoins[14].pickup;
            UnityEngine.Object.Destroy(first.gameObject);
            lifetime.InstallCoinPacket(one);
            Check(lifetime.worldCoins[14].pickup != null && !ReferenceEquals(first, lifetime.worldCoins[14].pickup)
                && DebrisObject.triggers == 2, "destroyed-unity-object-is-recreated");
            Check(lifetime.coinIdByObject.Count == 1 && !lifetime.coinIdByObject.ContainsKey(first.GetInstanceID()),
                "destroyed-object-reverse-registration-is-removed");

            EtgMultiplayerPlugin terminal = CoinClient();
            terminal.InstallCoinPacket(one);
            terminal.coinTerminals.MarkTerminal(14, CoinTerminalState.Collected, 1);
            terminal.InstallCoinPacket(one);
            Check(!terminal.worldCoins.ContainsKey(14) && SpawnManager.calls == 1
                && terminal.liveCoinsInstalled, "terminal-before-baseline-never-revives-grounded-copy");
            EtgMultiplayerPlugin empty = CoinClient();
            PickupObjectDatabase.source = null;
            empty.InstallCoinPacket(new byte[0]);
            Check(empty.recoveryReadiness.GameplayAllowed && SpawnManager.calls == 0,
                "empty-baseline-needs-no-native-asset");
            empty.InstallCoinPacket(CoinPacket(15, 2));
            Check(empty.worldCoins.Count == 0 && empty.liveCoinsInstalled, "different-floor-row-does-not-materialize");
            EtgMultiplayerPlugin stale = CoinClient();
            stale.InstallCoinPacket(one);
            stale.worldCoins[20] = new WorldCoin { coinId = 20, phase = 2 };
            stale.InstallCoinPacket(new byte[0]);
            Check(!stale.worldCoins.ContainsKey(14) && stale.worldCoins.ContainsKey(20),
                "pruning-removes-grounded-but-preserves-collecting-animation");
            stale.InstallCoinPacket(CoinPacket(20, 1));
            Check(stale.worldCoins[20].phase == 2 && stale.worldCoins[20].pickup == null
                && stale.liveCoinsInstalled && SpawnManager.calls == 1,
                "baseline-does-not-recreate-collecting-phase");

            EtgMultiplayerPlugin partial = CoinClient();
            byte[] pair = new byte[CoinBaselineCoinSize * 2];
            CoinPacket(31, 1).CopyTo(pair, 0);
            CoinPacket(32, 1).CopyTo(pair, CoinBaselineCoinSize);
            SpawnManager.onSpawn = () => SpawnManager.mode = SpawnManager.calls == 2 ? 1 : 0;
            partial.InstallCoinPacket(pair);
            CurrencyPickup retained = partial.worldCoins[31].pickup;
            Check(retained != null && partial.worldCoins[32].pickup == null && partial.worldCoins.Count == 2
                && partial.coinIdByObject.Count == 1 && !partial.liveCoinsInstalled
                && !partial.recoveryReadiness.GameplayAllowed,
                "partial-baseline-retains-success-but-does-not-publish-ready");
            SpawnManager.onSpawn = null; SpawnManager.mode = 0;
            partial.InstallCoinPacket(pair);
            Check(ReferenceEquals(retained, partial.worldCoins[31].pickup)
                && partial.worldCoins[32].pickup != null && partial.coinIdByObject.Count == 2
                && SpawnManager.calls == 3 && DebrisObject.triggers == 2,
                "partial-baseline-retry-creates-only-missing-member");
            Check(partial.liveCoinsInstalled && partial.recoveryReadiness.GameplayAllowed
                && partial.worldCoins[31].pickup != null && partial.worldCoins[32].pickup != null
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 133,
                "partial-baseline-retry-publishes-ready-without-recredit");
            int pairCalls = SpawnManager.calls;
            partial.InstallCoinPacket(pair);
            Check(SpawnManager.calls == pairCalls && partial.worldCoins.Count == 2
                && partial.coinIdByObject.Count == 2,
                "partial-baseline-completed-duplicate-is-idempotent");
            EtgMultiplayerPlugin revocation = CoinClient();
            revocation.InstallCoinPacket(one);
            UnityEngine.Object.Destroy(revocation.worldCoins[14].pickup.gameObject);
            SpawnManager.mode = 1;
            revocation.InstallCoinPacket(one);
            Check(!revocation.liveCoinsInstalled && !revocation.incomeBaselineInstalled
                && !revocation.recoveryReadiness.GameplayAllowed,
                "nonthrowing-failure-revokes-previous-ready-latch");
            SpawnManager.mode = 0;
            revocation.InstallCoinPacket(one);
            Check(revocation.liveCoinsInstalled && revocation.recoveryReadiness.GameplayAllowed
                && revocation.worldCoins[14].pickup != null && revocation.coinIdByObject.Count == 1
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 133,
                "revoked-ready-reinstalls-same-namespace-without-recredit");

            EtgMultiplayerPlugin throwing = CoinClient();
            throwing.InstallCoinPacket(new byte[0]);
            SpawnManager.mode = 3;
            bool threw = false, guardSeen = false;
            SpawnManager.onSpawn = () => guardSeen = throwing.spawningSharedPickup;
            try { throwing.InstallCoinPacket(one); }
            catch (InvalidOperationException ex) { threw = ex.Message == "injected coin spawn failure"; }
            Check(threw && guardSeen && !throwing.spawningSharedPickup,
                "spawn-exception-propagates-and-restores-observation-guard");
            Check(!throwing.incomeBaselineInstalled && !throwing.liveCoinsInstalled
                && !throwing.recoveryReadiness.GameplayAllowed,
                "exception-does-not-retain-prior-success-flags");
            SpawnManager.mode = 0;
            throwing.InstallCoinPacket(one);
            Check(throwing.liveCoinsInstalled && throwing.worldCoins[14].pickup != null
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 133,
                "exception-retry-repairs-without-extra-income");
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
    public static class RecoveryLiveCoinTests { public static int Main() { return EtgMultiplayerPlugin.LiveCoinCases(); } }
}
