using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// Engine stand-ins extend the shared laser fixture. Production capture, codec,
// replay and rendering are compiled unchanged; this is not native Unity execution.
public static class ChargeComponentExtensions
{
    public static T GetComponent<T>(this Component component) where T : class { return component.gameObject.GetComponent<T>(); }
    public static T GetComponentInParent<T>(this Transform transform) where T : class
    {
        for (Transform current = transform; current != null; current = current.parent)
        {
            T value = current.gameObject.GetComponent<T>();
            if (value != null) return value;
        }
        return null;
    }
    public static readonly Dictionary<GameObject, List<GameObject>> Children = new Dictionary<GameObject, List<GameObject>>();
    public static T[] GetComponentsInChildren<T>(this GameObject go, bool includeInactive) where T : class
    {
        var values = (Dictionary<Type, Component>)typeof(GameObject).GetField("components", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(go);
        List<T> result = new List<T>();
        foreach (Component component in values.Values) if (component is T) result.Add(component as T);
        List<GameObject> children;
        if (Children.TryGetValue(go, out children))
            foreach (GameObject child in children) result.AddRange(child.GetComponentsInChildren<T>(includeInactive));
        return result.ToArray();
    }
}
namespace HarmonyLib
{
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name) { return type.GetMethod(name); }
        public static MethodInfo Method(Type type, string name, Type[] args) { return type.GetMethod(name, args); }
    }
}
public partial class tk2dSpriteDefinition
{
    public enum ColliderType { None, Box, Mesh }
    public enum PhysicsEngine { Physics3D, Physics2D }
    public ColliderType colliderType;
    public PhysicsEngine physicsEngine;
}
public class tk2dSprite : tk2dBaseSprite
{
    public bool IsOutlineSprite, ignoresTiltworldDepth;
    public int Writes;
    public float DepthZ, DepthY;
    public void SetSprite(tk2dSpriteCollectionData collection, int frame)
    {
        Collection = collection; spriteId = frame; Writes++;
        if (collection.spriteDefinitions[frame].physicsEngine == tk2dSpriteDefinition.PhysicsEngine.Physics2D
            && collection.spriteDefinitions[frame].colliderType == tk2dSpriteDefinition.ColliderType.Box)
            gameObject.AddComponent<BoxCollider>();
    }
    public void UpdateZDepthAttached(float z, float y, bool perpendicular) { DepthZ = z; DepthY = y; }
}
public class VFXObject { public GameObject effect; }
public class VFXComplex { public enum SpawnMethod { Instantiate } public VFXObject[] effects; }
public class VFXPool
{
    public VFXComplex[] effects;
    public readonly List<GameObject> live = new List<GameObject>();
    public int Observations, SpawnCalls;
    public void ForEach(Action<GameObject> action) { Observations++; foreach (GameObject go in live) action(go); }
    public void SpawnAtLocalPosition(Vector3 position, float rotation, Transform parent, Vector2? normal,
        Vector2? velocity, bool keepReferences, VFXComplex.SpawnMethod method, bool audio) { SpawnCalls++; }
}
public class BeholsterController : Component
{
    public AIActor aiActor;
    public VFXPool chargeUpVfx, chargeDownVfx;
    public int NativeChargeCalls;
    public void ChargeFiringLaser(float time) { NativeChargeCalls++; }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        public bool IsClient, hosting, sessionStarted = true, ready = true;
        public int hostFloorCounter = 7, myFloor = 7;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private sealed class EnemyState { public AIActor actor; public int floor = 7; public bool visible = true; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly HashSet<int> tombstones = new HashSet<int>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly List<string> logs = new List<string>();
        private bool CanCreateEnemyDummies() { return ready; }
        private bool IsEnemyTombstoned(int id) { return tombstones.Contains(id); }
        private void LogBoth(string message) { logs.Add(message); }
        private bool BroadcastWorldPacket(byte[] packet) { sent.Add(packet); return true; }
        private bool TryFindEnemyActor(AIActor actor, out int id)
        {
            foreach (var pair in enemyStates) if (pair.Value.actor == actor) { id = pair.Key; return true; }
            id = -1; return false;
        }
        private static int checks, failures;
        private static void Check(bool value, string name)
        { checks++; if (!value) { failures++; Console.WriteLine("FAIL " + name); } }
        private static BeholsterChargeWire.Frame Frame(uint sequence, int count)
        {
            var value = new BeholsterChargeWire.Frame { Enemy = 0, Sequence = sequence,
                Sprites = new BeholsterChargeWire.Sprite[count] };
            for (int i = 0; i < count; i++) value.Sprites[i] = new BeholsterChargeWire.Sprite {
                Id = (uint)i + 1, Kind = i % 2 == 0 ? BeholsterChargeWire.Up : BeholsterChargeWire.Down,
                Collection = BossChildrenWire.Key("charge"), Frame = 1,
                X = 10.5f, Y = -20.5f, Z = 19.5f, Angle = 90, ScaleX = 2, ScaleY = .5f,
                Height = -.5f, Flags = 7, R = 11, G = 22, B = 33, A = 44 };
            return value;
        }
        private static byte[] Packet(uint sequence, int count) { return BeholsterChargeWire.Encode(Frame(sequence, count), ProtocolRevision); }
        private static void WireCases()
        {
            byte[] bytes = Packet(1, 2);
            BeholsterChargeWire.Frame frame;
            Check(bytes.Length == 104 && BeholsterChargeWire.TryRead(bytes, ProtocolRevision, out frame), "two sprites roundtrip");
            BeholsterChargeWire.TryRead(bytes, ProtocolRevision, out frame);
            var part = frame.Sprites[0];
            Check(frame.Enemy == 0 && frame.Sequence == 1 && part.Id == 1 && part.Collection == Frame(1, 1).Sprites[0].Collection
                && part.Kind == 1 && part.Frame == 1, "identity and animation frame");
            Check(part.X == 10.5f && part.Y == -20.5f && part.Z == 19.5f && part.Angle == 90
                && part.ScaleX == 2 && part.ScaleY == .5f && part.Height == -.5f
                && part.Flags == 7 && part.R == 11 && part.G == 22 && part.B == 33 && part.A == 44, "pose depth flags and color");
            Check(Packet(1, 16).Length <= WireProtocol.MaxInnerPayload && Packet(1, 17) == null, "bounded complete set fits envelope");
            for (int size = 0; size < bytes.Length; size++)
            {
                byte[] truncated = new byte[size]; Array.Copy(bytes, truncated, size);
                Check(!BeholsterChargeWire.Valid(truncated, ProtocolRevision), "truncation " + size);
            }
            byte[] extra = new byte[bytes.Length + 1]; Array.Copy(bytes, extra, bytes.Length);
            Check(!BeholsterChargeWire.Valid(extra, ProtocolRevision), "trailing bytes rejected");
            foreach (int offset in new[] { 0, 4, 5, 6, 7, 14, 15 })
            {
                byte[] bad = (byte[])bytes.Clone(); bad[offset] ^= 0x40;
                Check(!BeholsterChargeWire.Valid(bad, ProtocolRevision), "bad header " + offset);
            }
            Check(Packet(0, 1) == null && BeholsterChargeWire.Valid(Packet(2, 0), ProtocolRevision), "nonzero sequence and explicit end");
            var duplicate = Frame(1, 2); duplicate.Sprites[1].Id = 1;
            Check(!BeholsterChargeWire.ValidFrame(duplicate), "duplicate sprite rejected");
            Action<BeholsterChargeWire.Sprite>[] corrupt = {
                p => p.Id = 0, p => p.Collection = 0, p => p.Kind = 7, p => p.Flags = 8,
                p => p.X = float.NaN, p => p.Y = 10001, p => p.Z = float.PositiveInfinity,
                p => p.Angle = 361, p => p.ScaleX = 17, p => p.ScaleY = float.NegativeInfinity, p => p.Height = 129
            };
            foreach (var change in corrupt) { var bad = Frame(1, 1); change(bad.Sprites[0]); Check(!BeholsterChargeWire.ValidFrame(bad), "invalid field"); }
            var replay = new BeholsterChargeWire.Replay();
            Check(replay.Accept(Frame(uint.MaxValue, 1), 10, false) && replay.Accept(Frame(1, 1), 10.1f, false), "sequence wraps");
            Check(!replay.Accept(Frame(1, 1), 10.2f, false), "duplicate cannot refresh lifetime");
            Check(!replay.Accept(Frame(uint.MaxValue, 1), 10.2f, false), "old sequence rejected");
            Check(!BeholsterChargeWire.Fresh(10, 10.36f) && BeholsterChargeWire.Fresh(10, 10.3f), "lost end expires");
            Check(!BeholsterChargeWire.Fresh(10, 9) && !replay.Accept(Frame(2, 1), float.NaN, false), "clock invalid rejected");
            Check(!replay.Accept(Frame(2, 1), 11, true), "tombstone rejected");
            Check(replay.Accept(Frame(2, 0), 11, false) && !replay.Accept(Frame(1, 1), 12, false), "end watermark survives expiry");
            replay.Clear();
            for (int i = 0; i < BeholsterChargeWire.MaxOwners; i++)
            { var next = Frame(1, 0); next.Enemy = (ushort)i; Check(replay.Accept(next, 1, false), "owner slot " + i); }
            var overflow = Frame(1, 0); overflow.Enemy = BeholsterChargeWire.MaxOwners;
            Check(!replay.Accept(overflow, 1, false), "owners bounded without watermark eviction");
            replay.Remove(0); Check(replay.Accept(overflow, 1, false), "explicit remove releases slot");
        }
        private static tk2dSpriteCollectionData Collection(string name)
        {
            return new tk2dSpriteCollectionData { name = name, spriteDefinitions = new[] {
                new tk2dSpriteDefinition(), new tk2dSpriteDefinition(), new tk2dSpriteDefinition() } };
        }
        private static VFXPool Pool(string name)
        {
            var go = new GameObject(name);
            var sprite = go.AddComponent<tk2dSprite>(); sprite.SetSprite(Collection("charge"), 0);
            go.AddComponent<tk2dSpriteAnimator>().Library = new tk2dSpriteAnimation { clips = new[] {
                new tk2dSpriteAnimationClip { frames = new[] { new tk2dSpriteAnimationFrame { spriteCollection = Collection("alternate") } } } } };
            return new VFXPool { effects = new[] { new VFXComplex { effects = new[] { new VFXObject { effect = go } } } } };
        }
        private static EtgMultiplayerPlugin Plugin(bool client)
        {
            Time.unscaledTime = 10;
            var plugin = new EtgMultiplayerPlugin { IsClient = client, hosting = !client };
            Instance = plugin;
            var actor = new GameObject("Beholster").AddComponent<AIActor>();
            var controller = actor.gameObject.AddComponent<BeholsterController>();
            controller.aiActor = actor; controller.chargeUpVfx = Pool("up"); controller.chargeDownVfx = Pool("down");
            plugin.enemyStates[0] = new EnemyState { actor = actor };
            return plugin;
        }
        private static tk2dSprite NativeSprite(VFXPool pool)
        {
            var sprite = new GameObject("native-charge").AddComponent<tk2dSprite>();
            sprite.SetSprite(pool.effects[0].effects[0].effect.GetComponent<tk2dSprite>().Collection, 1);
            sprite.transform.position = new Vector3(5, 6, 7); pool.live.Add(sprite.gameObject);
            return sprite;
        }
        private static BeholsterChargeWire.Frame Last(EtgMultiplayerPlugin plugin)
        {
            BeholsterChargeWire.Frame frame = null;
            if (plugin.sent.Count != 0) BeholsterChargeWire.TryRead(plugin.sent[plugin.sent.Count - 1], ProtocolRevision, out frame);
            return frame;
        }
        private static void HostCases()
        {
            var plugin = Plugin(false); var actor = plugin.enemyStates[0].actor;
            var controller = actor.GetComponent<BeholsterController>();
            var up = NativeSprite(controller.chargeUpVfx); var down = NativeSprite(controller.chargeDownVfx);
            var harmony = new HarmonyLib.Harmony(); plugin.InstallBeholsterChargeHooks(harmony);
            Check(harmony.Patched.Count == 1 && harmony.Patched[0] == "ChargeFiringLaser:postfix", "one read-only postfix");
            BeholsterChargePostfix(controller);
            Check(Last(plugin).Sprites.Length == 2 && Last(plugin).Sprites[0].Kind == 1 && Last(plugin).Sprites[1].Kind == 2, "both native pools observed");
            Check(controller.NativeChargeCalls == 0 && controller.chargeUpVfx.SpawnCalls == 0
                && up.gameObject.GetComponent<tk2dSpriteAnimator>() == null, "observer never spawns or drives native charge");
            uint id = Last(plugin).Sprites[0].Id;
            up.SetSprite(up.Collection, 2); up.transform.position = new Vector3(8, 9, 10); up.HeightOffGround = -1.5f;
            Time.unscaledTime += .06f; plugin.TickBeholsterCharge(.06f);
            Check(Last(plugin).Sprites[0].Frame == 2 && Last(plugin).Sprites[0].X == 8
                && Last(plugin).Sprites[0].Height == -1.5f && Last(plugin).Sprites[0].Id == id, "native frame transform and adjusted height sampled");
            Check(Last(plugin).Sprites.Length == 2, "lifetime not guessed from fire state");
            int before = plugin.sent.Count; plugin.TickBeholsterCharge(.001f);
            Check(plugin.sent.Count == before, "regular samples rate bounded");
            up.renderer.enabled = false; Time.unscaledTime += .06f; plugin.TickBeholsterCharge(.06f);
            Check(Last(plugin).Sprites.Length == 1 && Last(plugin).Sprites[0].Kind == 2, "hidden native sprite omitted");
            down.gameObject.activeInHierarchy = false; up.gameObject.activeInHierarchy = false;
            Time.unscaledTime += .06f; plugin.TickBeholsterCharge(.06f);
            Check(Last(plugin).Sprites.Length == 0, "native disappearance emits end");
            before = plugin.sent.Count; Time.unscaledTime += .1f; plugin.TickBeholsterCharge(.1f);
            Check(plugin.sent.Count > before && Last(plugin).Sprites.Length == 0, "empty set replayed after loss");
            before = plugin.sent.Count; Time.unscaledTime += 1; plugin.TickBeholsterCharge(1);
            Check(plugin.sent.Count == before, "end replay bounded");
            up.gameObject.activeInHierarchy = true; up.renderer.enabled = true; BeholsterChargePostfix(controller);
            Check(Last(plugin).Sprites.Length == 1 && Last(plugin).Sprites[0].Id != id, "pooled reuse gets fresh identity");
            actor.healthHaver.IsDead = true; Time.unscaledTime += .06f; plugin.TickBeholsterCharge(.06f);
            Check(Last(plugin).Sprites.Length == 0, "dead owner cannot keep charge");
            actor.healthHaver.IsDead = false; plugin.enemyStates[0].floor = 6;
            before = plugin.sent.Count; BeholsterChargePostfix(controller);
            Check(plugin.sent.Count == before, "host wrong floor rejected");
            plugin.enemyStates[0].floor = 7; plugin.IsClient = true; BeholsterChargePostfix(controller);
            Check(plugin.sent.Count == before, "client cannot capture charge");
            plugin.IsClient = false; plugin.hosting = false; BeholsterChargePostfix(controller);
            Check(plugin.sent.Count == before, "offline cannot capture charge");
            plugin.hosting = true; actor.CompanionOwner = new object(); BeholsterChargePostfix(controller);
            Check(plugin.sent.Count == before, "companion cannot capture charge");
            actor.CompanionOwner = null; plugin.ready = false; BeholsterChargePostfix(controller);
            Check(plugin.sent.Count == before, "loading cannot capture charge");
            plugin.ClearBeholsterCharge(); Check(plugin.chargeOwners.Count == 0, "host clear releases references");
        }
        private static void ClientCases()
        {
            var plugin = Plugin(true); var actor = plugin.enemyStates[0].actor;
            plugin.HandleBeholsterCharge(Packet(1, 2)); plugin.TickBeholsterCharge(.06f);
            Check(plugin.chargeViews.ContainsKey(0) && plugin.chargeViews[0].sprites.Count == 2, "client draws complete native set");
            var sprite = plugin.chargeViews[0].sprites[1];
            Check(sprite.Collection.name == "charge" && sprite.spriteId == 1 && sprite.FlipX && sprite.FlipY
                && sprite.IsPerpendicular && sprite.color.a == 44, "frame flip perpendicular and tint rendered");
            Check(sprite.transform.position.z == 19.5f && sprite.DepthZ == 19 && sprite.DepthY == -20.5f
                && sprite.HeightOffGround == -.5f, "world depth preserved");
            Check(sprite.transform.parent == null, "charge independent of frozen enemy tree");
            Check(sprite.GetComponent<tk2dSpriteAnimator>() == null && sprite.GetComponent<BeholsterController>() == null
                && sprite.GetComponent<SpeculativeRigidbody>() == null && sprite.GetComponent<BoxCollider>() == null, "visual has no native behavior or collision");
            int writes = sprite.Writes; plugin.TickBeholsterCharge(.06f);
            Check(sprite.Writes == writes, "same sequence avoids geometry rebuild");
            plugin.ready = false; plugin.TickBeholsterCharge(.06f);
            Check(!sprite.renderer.enabled, "loading hides view");
            plugin.ready = true; plugin.TickBeholsterCharge(.06f);
            Check(sprite.renderer.enabled, "loading resume restores unchanged frame");
            var bad = Frame(2, 2); bad.Sprites[1].Collection = 123;
            plugin.HandleBeholsterCharge(BeholsterChargeWire.Encode(bad, ProtocolRevision)); plugin.TickBeholsterCharge(.06f);
            Check(!sprite.renderer.enabled && sprite.Writes == writes, "unknown resource rejects complete set atomically");
            var next = Frame(3, 1); next.Sprites[0].Collection = BossChildrenWire.Key("alternate"); next.Sprites[0].Frame = 2;
            plugin.HandleBeholsterCharge(BeholsterChargeWire.Encode(next, ProtocolRevision)); plugin.TickBeholsterCharge(.06f);
            Check(plugin.chargeViews[0].sprites.Count == 1 && sprite.Collection.name == "alternate" && sprite.spriteId == 2, "animation collection switch and omission");
            Time.unscaledTime += .4f; plugin.HandleBeholsterCharge(BeholsterChargeWire.Encode(next, ProtocolRevision)); plugin.TickBeholsterCharge(.06f);
            Check(!plugin.chargeViews.ContainsKey(0), "duplicate cannot revive expired visual");
            plugin.HandleBeholsterCharge(Packet(4, 1)); plugin.TickBeholsterCharge(.06f);
            plugin.enemyStates[0].visible = false; plugin.TickBeholsterCharge(.06f);
            Check(!plugin.chargeViews.ContainsKey(0), "invisible owner cannot draw");
            plugin.enemyStates[0].visible = true; plugin.enemyStates[0].floor = 6; plugin.TickBeholsterCharge(.06f);
            Check(!plugin.chargeViews.ContainsKey(0), "old floor cannot draw");
            plugin.enemyStates[0].floor = 7; plugin.TickBeholsterCharge(.06f);
            plugin.tombstones.Add(0); plugin.TickBeholsterCharge(.06f);
            Check(!plugin.chargeViews.ContainsKey(0), "stored tombstone cannot draw");
            plugin.tombstones.Clear(); actor.healthHaver.IsDead = true; plugin.TickBeholsterCharge(.06f);
            Check(!plugin.chargeViews.ContainsKey(0), "dead replica cannot draw");
            actor.healthHaver.IsDead = false; plugin.HandleBeholsterCharge(Packet(5, 0)); plugin.TickBeholsterCharge(.06f);
            Check(plugin.chargeViews[0].sprites.Count == 0, "explicit end removes all sprites");
            plugin.DropBeholsterCharge(0); Check(!plugin.chargeViews.ContainsKey(0), "drop destroys view");
            plugin.HandleBeholsterCharge(Packet(6, 1)); plugin.TickBeholsterCharge(.06f); plugin.ClearBeholsterCharge();
            Check(plugin.chargeViews.Count == 0 && !plugin.chargeReplay.Entries.GetEnumerator().MoveNext(), "session clear resets replay and views");
            plugin = Plugin(true);
            var template = plugin.enemyStates[0].actor.GetComponent<BeholsterController>().chargeUpVfx.effects[0].effects[0].effect.GetComponent<tk2dSprite>();
            template.Collection.spriteDefinitions[1].physicsEngine = tk2dSpriteDefinition.PhysicsEngine.Physics2D;
            template.Collection.spriteDefinitions[1].colliderType = tk2dSpriteDefinition.ColliderType.Box;
            plugin.HandleBeholsterCharge(Packet(1, 1)); plugin.TickBeholsterCharge(.06f);
            Check(plugin.chargeViews[0].sprites.Count == 0, "collision-bearing resource rejected before sprite creation");
        }
        public static int Main()
        {
            WireCases(); HostCases(); ClientCases(); MeduziCases(); CannonbalrogEyeCases();
            Console.WriteLine("Beholster charge: " + checks + " checks, " + failures + " failures.");
            return failures == 0 ? 0 : 1;
        }
    }
}
