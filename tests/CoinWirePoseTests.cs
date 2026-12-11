using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // #355: coin wire-pose contract. Only the Unity surface is stubbed; no product state machine.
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
    public static class Mathf
    {
        public static int Clamp(int v, int min, int max) { return Math.Max(min, Math.Min(max, v)); }
    }
    public class SpeculativeRigidbody { public int initializations; public void Reinitialize() { initializations++; } }
    public class CurrencyPickup
    {
        public Transform transform = new Transform();
        public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
        public GameObject gameObject = new GameObject();
        internal void AddComponent(object value) { gameObject.AddComponent(value); }
    }
    public class DebrisObject { public bool Static; }
    public class PickupMover { public bool enabled; }
    public class Renderer { public bool enabled = true; }
    public class tk2dBaseSprite { }

    public partial class EtgMultiplayerPlugin
    {
        private static int checks, failures;
        private static void Check(bool ok, string name)
        {
            checks++;
            if (ok) return;
            failures++;
            Console.WriteLine("FAIL " + name);
        }
        private static WorldCoin Coin(Vector2 entry, CurrencyPickup pickup)
        {
            WorldCoin coin = new WorldCoin();
            coin.coinId = 7u; coin.pickupObjectId = 297; coin.amount = 1;
            coin.position = entry; coin.phase = CoinPhaseGrounded; coin.revision = 3u;
            coin.sourceEventId = 11UL; coin.ordinal = 2u; coin.pickup = pickup;
            return coin;
        }
        private static Vector2 WirePose(byte[] packet)
        {
            return new Vector2(BitConverter.ToSingle(packet, 14), BitConverter.ToSingle(packet, 18));
        }

        public static int RunWirePoseCases()
        {
            CurrencyPickup moved = new CurrencyPickup();
            moved.transform.position = new Vector3(176.75f, 22.25f, 0f);
            WorldCoin live = Coin(new Vector2(174.5f, 20.125f), moved);
            Vector2 pose = WirePose(new EtgMultiplayerPlugin().BuildCoinSpawn(live));
            Check(Math.Abs(pose.x - 176.75f) < 0.001f && Math.Abs(pose.y - 22.25f) < 0.001f,
                "rebroadcast carries the host's current landing pose");
            Check(Math.Abs(pose.x - 174.5f) > 1f, "rebroadcast is not the entry pose");

            WorldCoin orphan = Coin(new Vector2(174.5f, 20.125f), null);
            Vector2 fallback = WirePose(new EtgMultiplayerPlugin().BuildCoinSpawn(orphan));
            Check(Math.Abs(fallback.x - 174.5f) < 0.001f && Math.Abs(fallback.y - 20.125f) < 0.001f,
                "missing display copy falls back to the recorded pose");

            CurrencyPickup broken = new CurrencyPickup();
            broken.transform.position = new Vector3(Single.NaN, 20f, 0f);
            WorldCoin nan = Coin(new Vector2(174.5f, 20.125f), broken);
            Vector2 safe = WirePose(new EtgMultiplayerPlugin().BuildCoinSpawn(nan));
            Check(Math.Abs(safe.x - 174.5f) < 0.001f, "non-finite live pose is never sent");

            CurrencyPickup target = new CurrencyPickup();
            target.transform.position = new Vector3(174.5f, 20.125f, 0f);
            target.AddComponent(new DebrisObject { Static = true });
            WorldCoin follower = Coin(new Vector2(174.5f, 20.125f), target);
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.FollowCoinWirePose(follower, new Vector2(176.75f, 22.25f));
            Check(Math.Abs(target.transform.position.x - 176.75f) < 0.001f
                && Math.Abs(target.transform.position.y - 22.25f) < 0.001f, "uncollected replica follows the new pose");
            Check(Math.Abs(follower.position.x - 176.75f) < 0.001f, "recorded pose follows too");
            Check(target.specRigidbody.initializations == 1, "collider reinitialized after the move");

            CurrencyPickup still = new CurrencyPickup();
            still.transform.position = new Vector3(174.5f, 20.125f, 0f);
            still.AddComponent(new DebrisObject { Static = true });
            WorldCoin steady = Coin(new Vector2(174.5f, 20.125f), still);
            plugin.FollowCoinWirePose(steady, new Vector2(174.6f, 20.2f));
            Check(still.transform.position.x == 174.5f && still.specRigidbody.initializations == 0,
                "dead-zone jitter does not move the replica");

            CurrencyPickup collected = new CurrencyPickup();
            collected.transform.position = new Vector3(174.5f, 20.125f, 0f);
            collected.AddComponent(new DebrisObject { Static = true });
            WorldCoin gone = Coin(new Vector2(174.5f, 20.125f), collected);
            gone.phase = CoinPhaseCollected;
            plugin.FollowCoinWirePose(gone, new Vector2(180f, 30f));
            Check(collected.transform.position.x == 174.5f, "collected coin is never dragged back");

            CurrencyPickup bouncing = new CurrencyPickup();
            bouncing.transform.position = new Vector3(174.5f, 20.125f, 0f);
            bouncing.AddComponent(new DebrisObject { Static = false });
            WorldCoin airborne = Coin(new Vector2(174.5f, 20.125f), bouncing);
            plugin.FollowCoinWirePose(airborne, new Vector2(180f, 30f));
            Check(bouncing.transform.position.x == 174.5f, "a still-bouncing local copy is left alone");

            Console.WriteLine("COIN-WIRE-POSE " + (failures == 0 ? "PASS" : "FAIL")
                + " checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
    public static class CoinWirePoseProgram
    {
        public static int Main() { return EtgMultiplayerPlugin.RunWirePoseCases(); }
    }
}
