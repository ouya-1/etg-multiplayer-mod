using System;
using System.Collections;
using System.Collections.Generic;
using EtgMultiplayer;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public string name = "";
        public bool destroyed;
        public static void Destroy(Object value) { if (value != null) value.destroyed = true; }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public Component GetComponent(string type) { return gameObject.GetComponent(type); }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        { return gameObject.GetComponentsInChildren<T>(includeInactive); }
    }
    public class Behaviour : Component { public bool enabled = true; }
    public class MonoBehaviour : Behaviour { }
    public class WaitForSeconds { public WaitForSeconds(float seconds) { } }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float a, float b) { x = a; y = b; }
        public static Vector2 zero { get { return new Vector2(0, 0); } }
        public static Vector2 down { get { return new Vector2(0, -1); } }
        public static bool operator ==(Vector2 a, Vector2 b) { return a.x == b.x && a.y == b.y; }
        public static bool operator !=(Vector2 a, Vector2 b) { return !(a == b); }
        public override bool Equals(object other) { return other is Vector2 && this == (Vector2)other; }
        public override int GetHashCode() { return x.GetHashCode(); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float a, float b, float c) { x = a; y = b; z = c; }
        public static Vector3 zero { get { return new Vector3(0, 0, 0); } }
    }
    public struct Quaternion
    {
        public static Quaternion identity { get { return new Quaternion(); } }
        public static Quaternion Euler(float x, float y, float z) { return new Quaternion(); }
    }
    public class Transform : Component
    {
        public Vector3 position, localPosition, localScale, lossyScale = new Vector3(1, 1, 1);
        public Vector3 eulerAngles;
        public Quaternion rotation;
        public Transform() { gameObject = null; }
    }
    public sealed class GameObject : Object
    {
        public Transform transform;
        public bool activeInHierarchy = true;
        public int GetInstanceID() { return GetHashCode(); }
        public void SetActive(bool value) { activeInHierarchy = value; }
        private readonly List<Component> components = new List<Component>();
        public GameObject(string label) { name = label; transform = new Transform(); transform.gameObject = this; }
        public T Add<T>(T value) where T : Component { value.gameObject = this; components.Add(value); return value; }
        public T GetComponent<T>() where T : class
        {
            for (int index = 0; index < components.Count; index++)
                if (components[index] is T) return components[index] as T;
            return null;
        }
        public Component GetComponent(string type)
        {
            for (int index = 0; index < components.Count; index++)
                if (components[index].GetType().Name == type) return components[index];
            return null;
        }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        {
            List<T> found = new List<T>();
            for (int index = 0; index < components.Count; index++)
                if (components[index] is T) found.Add(components[index] as T);
            return found.ToArray();
        }
    }
    public static class Time { public static float unscaledTime; }
}

public sealed class HealthHaver
{
    public bool ManualDeathHandling;
}
public sealed class Renderer : UnityEngine.Component
{
    public bool enabled = true;
}
public class BraveBehaviour : UnityEngine.MonoBehaviour
{
    public tk2dBaseSprite sprite { get { return gameObject.GetComponent<tk2dBaseSprite>(); } }
    public tk2dSpriteAnimator spriteAnimator { get { return gameObject.GetComponent<tk2dSpriteAnimator>(); } }
    public AIAnimator aiAnimator { get { return gameObject.GetComponent<AIAnimator>(); } }
    public AIActor aiActor { get { return gameObject.GetComponent<AIActor>(); } }
}
public sealed class AIActor : BraveBehaviour
{
    public GameObject ShadowObject;
    public bool activeInHierarchy = true;
    public HealthHaver healthHaver = new HealthHaver();
}
public sealed class AIAnimator : BraveBehaviour
{
    public bool LockFacingDirection;
    public float FacingDirection;
    public bool PlayUntilCancelled(string clip, bool suppressHitStates = false) { return true; }
}
public sealed class tk2dBaseSprite : BraveBehaviour
{
    public Renderer renderer = new Renderer();
    public float HeightOffGround;
    public void AttachRenderer(tk2dBaseSprite child) { }
    public void UpdateZDepth() { }
}
public sealed class tk2dSpriteAnimationClip { public string name = ""; public float fps = 30f; }
public sealed class tk2dSprite { }
public sealed class tk2dSpriteAnimator : BraveBehaviour
{
    public tk2dSpriteAnimationClip CurrentClip;
    public int CurrentFrame;
    public tk2dSpriteAnimationClip GetClipByName(string clip) { return CurrentClip; }
    public void PlayFromFrame(string clip, int frame) { CurrentFrame = frame; }
    public void PlayFromFrame(tk2dSpriteAnimationClip clip, int frame)
    { CurrentClip = clip; CurrentFrame = frame; }
}
public sealed class HelicopterDeathController : BraveBehaviour
{
    public GameObject explosionVfx, bigExplosionVfx;
}
public static class SpawnManager
{
    private static readonly HashSet<GameObject> pooled = new HashSet<GameObject>();
    private static GameObject returnedPrefab, returnedEffect;

    public static bool IsPooled(GameObject effect) { return pooled.Contains(effect); }

    public static GameObject SpawnVFX(GameObject prefab, Vector3 position, Quaternion rotation)
    {
        return SpawnVFX(prefab, position, rotation, false);
    }

    public static GameObject SpawnVFX(GameObject prefab, Vector3 position, Quaternion rotation, bool ignoresPools)
    {
        GameObject instance = null;
        if (!ignoresPools && prefab == returnedPrefab)
        {
            instance = returnedEffect;
            returnedEffect = null;
        }
        if (instance == null)
        {
            instance = new GameObject(prefab.name);
            if (!ignoresPools) pooled.Add(instance);
        }
        instance.transform.position = position;
        instance.transform.rotation = rotation;
        return instance;
    }

    public static void FinishSmallExplosion(GameObject prefab, GameObject effect)
    {
        if (pooled.Contains(effect))
        {
            returnedPrefab = prefab;
            returnedEffect = effect;
        }
        else UnityEngine.Object.Destroy(effect);
    }
}

namespace HarmonyLib
{
    public sealed class Harmony
    {
        public void Patch(object method, HarmonyMethod prefix = null, HarmonyMethod postfix = null,
            HarmonyMethod finalizer = null) { }
    }
    public sealed class HarmonyMethod
    {
        public HarmonyMethod(Type type, string name) { }
    }
    public static class AccessTools
    {
        public static System.Reflection.MethodInfo Method(Type type, string name, Type[] args = null)
        { return type.GetMethod(name, System.Reflection.BindingFlags.Instance
            | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic); }
    }
}

namespace EtgMultiplayer
{
    public static class WireProtocol
    {
        public const uint Magic = 0x4D475445;
        public const int MaxInnerPayload = 1164;
        public const byte Revision = 211;
    }

    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin instance;
        private static int checks;
        private bool IsClient, hosting = true, sessionStarted = true;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private int hostFloorCounter = 2;
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly List<string> logs = new List<string>();
        private readonly RetiringVisualLedger retiringVisuals = new RetiringVisualLedger();
        private void RetireBossBody(AIActor actor, int token, RetiringVisualReason reason)
        {
            if (actor != null && actor.gameObject != null) UnityEngine.Object.Destroy(actor.gameObject);
            retiringVisuals.Dispose(token, reason, Time.unscaledTime);
        }

        private sealed class EnemyState
        {
            public AIActor actor;
            public ushort wireId;
        }

        private static EtgMultiplayerPlugin Instance
        {
            get { return instance; }
        }

        private int EnemyIdForActor(AIActor actor)
        {
            foreach (KeyValuePair<int, EnemyState> pair in enemyStates)
                if (ReferenceEquals(pair.Value.actor, actor)) return pair.Key;
            return -1;
        }

        private bool BroadcastWorldPacket(byte[] packet) { sent.Add(packet); return true; }
        private void LogBoth(string message) { logs.Add(message); }
        private static void Check(bool value, string name)
        {
            ++checks;
            if (!value) throw new Exception("FAIL " + name);
            Console.WriteLine("PASS " + name);
        }

        private static IEnumerator NativeFrame(float value)
        {
            yield return null;
            int frame = 3;
            yield return frame;
            yield return value;
        }

        private static void AssertReplayLifecycle(EtgMultiplayerPlugin plugin)
        {
            AIActor actor = new AIActor();
            actor.gameObject = new GameObject("replay-helicopter");
            actor.gameObject.Add(actor);
            actor.gameObject.Add(new AIAnimator());
            actor.gameObject.Add(new tk2dBaseSprite());
            tk2dSpriteAnimator animator = actor.gameObject.Add(new tk2dSpriteAnimator());
            animator.CurrentClip = new tk2dSpriteAnimationClip { name = "death" };
            HelicopterDeathController controller = actor.gameObject.Add(new HelicopterDeathController());
            controller.bigExplosionVfx = new GameObject("big-explosion");
            controller.explosionVfx = new GameObject("small-explosion");
            actor.ShadowObject = new GameObject("replay-shadow");
            plugin.enemyStates[9] = new EnemyState { actor = actor, wireId = 9 };
            int token = actor.gameObject.GetInstanceID();
            plugin.retiringVisuals.Begin(token, Time.unscaledTime);
            plugin.IsClient = true;
            plugin.helicopterReplayHooksInstalled = true;
            plugin.ReplayHelicopterDeathShow(actor, controller, token);
            HelicopterDeathWire.Frame wire = new HelicopterDeathWire.Frame {
                Enemy = 9, Sequence = 101, Flags = 0, ScaleX = 1, ScaleY = 1,
                Records = new HelicopterDeathWire.Record[] {
                    new HelicopterDeathWire.Record {
                        kind = HelicopterDeathWire.FrameKind, channel = HelicopterDeathWire.ClipDeath,
                        sequence = 102, x = 12, y = 13, angle = 20, scaleX = 1, scaleY = 1,
                        clip = "death", frame = 5
                    },
                    new HelicopterDeathWire.Record {
                        kind = HelicopterDeathWire.Shadow, channel = HelicopterDeathWire.ShadowLocal,
                        sequence = 103, x = 4, y = 5, scaleX = 1, scaleY = 1, visible = true, clip = ""
                    },
                    new HelicopterDeathWire.Record {
                        kind = HelicopterDeathWire.Effect, channel = HelicopterDeathWire.EffectBig,
                        source = 104, sequence = 104, x = 2, y = 3, z = 4, clip = ""
                    },
                    new HelicopterDeathWire.Record {
                        kind = HelicopterDeathWire.Effect, channel = HelicopterDeathWire.EffectSmall,
                        source = 105, sequence = 105, x = 4, y = 5, z = 6, clip = ""
                    }
                }
            };
            plugin.ApplyHelicopterDeath(HelicopterDeathWire.Encode(wire, WireProtocol.Revision));
            Check(Math.Abs(actor.transform.position.x - 12f) < .001f
                && Math.Abs(actor.transform.position.y - 13f) < .001f && animator.CurrentFrame == 5,
                "client replay applies the host body frame");
            HelicopterDeathWire.Frame negWire = new HelicopterDeathWire.Frame {
                Enemy = 9, Sequence = 102, Flags = 0, ScaleX = 1, ScaleY = 1,
                Records = new HelicopterDeathWire.Record[] {
                    new HelicopterDeathWire.Record {
                        kind = HelicopterDeathWire.FrameKind, channel = HelicopterDeathWire.ClipDeath,
                        sequence = 106, x = 99, y = 99, scaleX = 1, scaleY = 1, clip = "death", frame = 2
                    }
                }
            };
            byte[] negPacket = HelicopterDeathWire.Encode(negWire, WireProtocol.Revision);
            Array.Copy(BitConverter.GetBytes(-3), 0, negPacket, HelicopterDeathWire.HeaderSize + 44, 4);
            long invalidBefore = plugin.helicopterInvalid;
            plugin.ApplyHelicopterDeath(negPacket);
            Check(plugin.helicopterInvalid == invalidBefore + 1 && animator.CurrentFrame == 5
                && Math.Abs(actor.transform.position.x - 12f) < .001f,
                "client replay rejects negative frame packet without calling PlayFromFrame");
            Check(Math.Abs(actor.ShadowObject.transform.localPosition.x - 4f) < .001f
                && Math.Abs(actor.ShadowObject.transform.localPosition.y - 5f) < .001f,
                "client replay applies the host shadow sink");
            GameObject replayEffect = plugin.helicopterDeaths[9].Effects[0].Instance;
            GameObject small = plugin.helicopterDeaths[9].Effects[1].Instance;
            SpawnManager.FinishSmallExplosion(controller.explosionVfx, small);
            GameObject otherExplosion = SpawnManager.SpawnVFX(controller.explosionVfx, new Vector3(), new Quaternion());
            Check(replayEffect != null && !replayEffect.destroyed,
                "client replay keeps the host effect instance alive");
            Check(SpawnManager.IsPooled(replayEffect), "ring light and dust use the native pooled-parent spawn path");
            for (int tick = 0; tick < 200; tick++) plugin.StepHelicopterDeaths();
            Func<long> allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
            long before = allocated();
            for (int tick = 0; tick < 10000; tick++) plugin.StepHelicopterDeaths();
            long bytes = allocated() - before;
            Console.WriteLine("HELICOPTER_LIVE ticks=10000 bytes=" + bytes);
            Check(bytes == 0 && plugin.helicopterDeaths.ContainsKey(9) && !replayEffect.destroyed,
                "live lease scan allocates nothing and retains the effect");
            AIActor timeoutActor = new AIActor { gameObject = new GameObject("timeout-body") };
            int timeoutToken = timeoutActor.gameObject.GetInstanceID();
            plugin.retiringVisuals.Begin(timeoutToken, Time.unscaledTime);
            HelicopterDeathLease timeoutLease = new HelicopterDeathLease {
                Actor = timeoutActor, Controller = controller, Token = timeoutToken,
                LastFrameAt = Time.unscaledTime - 21f
            };
            GameObject timeoutEffect = new GameObject("timeout-effect");
            timeoutLease.Effects.Add(new HelicopterDeathEffect { Instance = timeoutEffect });
            plugin.helicopterDeaths[91] = timeoutLease;
            plugin.StepHelicopterDeaths();
            Check(timeoutEffect.destroyed && timeoutLease.Effects.Count == 0
                && !plugin.helicopterDeaths.ContainsKey(91), "timeout clears its residual effect");
            wire.Sequence = 105;
            wire.Flags = HelicopterDeathWire.EndFrame;
            wire.Records = new HelicopterDeathWire.Record[0];
            plugin.ApplyHelicopterDeath(HelicopterDeathWire.Encode(wire, WireProtocol.Revision));
            Check(plugin.helicopterDeaths.Count == 0 && plugin.retiringVisuals.Active == 0,
                "client terminal frame releases the retiring visual");
            Check(!replayEffect.destroyed, "client terminal frame does not destroy the playing effect");
            plugin.ClearHelicopterDeaths();
            Check(!otherExplosion.destroyed, "clearing the helicopter leaves another owner's active pooled explosion alive");
            Check(replayEffect.destroyed, "client cancel cleanup destroys the residual effect");
            plugin.IsClient = false;
        }

        private static void AssertScopeReturnsToOuter(AIActor actor)
        {
            EtgMultiplayerPlugin plugin = instance;
            HelicopterDeathCapture outerCapture = new HelicopterDeathCapture();
            HelicopterDeathCapture nestedCapture = null;
            if (actor != null)
            {
                int id = plugin.EnemyIdForActor(actor);
                if (id < 0) id = 7;
                nestedCapture = new HelicopterDeathCapture {
                    Enemy = id, Actor = actor, Controller = actor.gameObject.GetComponent<HelicopterDeathController>()
                };
                plugin.helicopterCaptures[id] = nestedCapture;
            }
            helicopterCaptureScope = outerCapture;
            IEnumerator native = NativeFrame(10);
            HelicopterDeathController nested = new HelicopterDeathController();
            nested.gameObject = actor == null ? new GameObject("nested") : actor.gameObject;
            HelicopterObserveIterator(nested, 2, ref native);
            bool entered = false;
            while (native.MoveNext()) entered = true;
            Check(entered, "nested iterator performed real native steps");
            if (nestedCapture != null)
                Check(!ReferenceEquals(nestedCapture, outerCapture), "nested iterator acquired its own capture");
            Check(ReferenceEquals(helicopterCaptureScope, outerCapture),
                "nested scope restores the outer capture");
            helicopterCaptureScope = null;
        }

        public static int Main()
        {
            try
            {
                HelicopterDeathWire.Record effect = new HelicopterDeathWire.Record {
                    kind = HelicopterDeathWire.Effect, channel = HelicopterDeathWire.EffectBig,
                    source = 4, sequence = 4, x = 9, y = 8, z = 7, clip = "",
                    scaleX = 1, scaleY = 1
                };
                HelicopterDeathWire.Frame wire = new HelicopterDeathWire.Frame {
                    Enemy = 7, Sequence = 3, Flags = 0,
                    X = 1, Y = 2, Z = -1, Angle = 3, ScaleX = 1, ScaleY = 1, Height = .8f,
                    Records = new HelicopterDeathWire.Record[] { effect }
                };
                byte[] packet = HelicopterDeathWire.Encode(wire, WireProtocol.Revision);
                HelicopterDeathWire.Frame decoded;
                Check(packet != null && HelicopterDeathWire.TryRead(packet, WireProtocol.Revision, out decoded)
                    && decoded.Enemy == 7 && decoded.Records.Length == 1
                    && decoded.Records[0].source == 4
                    && decoded.Flags == 0,
                    "wire preserves cycle breaker and effect identity");
                wire.Flags = HelicopterDeathWire.EndFrame;
                wire.Records = new HelicopterDeathWire.Record[0];
                packet = HelicopterDeathWire.Encode(wire, WireProtocol.Revision);
                Check(packet != null && HelicopterDeathWire.TryRead(packet, WireProtocol.Revision, out decoded)
                    && (decoded.Flags & HelicopterDeathWire.EndFrame) != 0 && decoded.Records.Length == 0,
                    "terminal frame is empty and carries the end bit");
                wire.Records = new HelicopterDeathWire.Record[] { effect };
                Check(HelicopterDeathWire.Encode(wire, WireProtocol.Revision) == null,
                    "terminal frame with records rejected");
                wire.Flags = 0;
                packet = HelicopterDeathWire.Encode(wire, WireProtocol.Revision);
                Check(!HelicopterDeathWire.Valid(packet, (byte)(WireProtocol.Revision - 1)),
                    "mixed revision rejected");
                byte[] trailing = new byte[packet.Length + 1];
                Array.Copy(packet, trailing, packet.Length);
                trailing[trailing.Length - 1] = 0;
                Check(!HelicopterDeathWire.Valid(trailing, WireProtocol.Revision),
                    "trailing bytes rejected");
                HelicopterDeathWire.Record badFrameRecord = new HelicopterDeathWire.Record {
                    kind = HelicopterDeathWire.FrameKind, channel = HelicopterDeathWire.ClipDeath,
                    sequence = 5, x = 1, y = 2, z = 0, scaleX = 1, scaleY = 1, clip = "death", frame = -1
                };
                HelicopterDeathWire.Frame badFrameWire = new HelicopterDeathWire.Frame {
                    Enemy = 7, Sequence = 4, Flags = 0, ScaleX = 1, ScaleY = 1,
                    Records = new HelicopterDeathWire.Record[] { badFrameRecord }
                };
                Check(HelicopterDeathWire.Encode(badFrameWire, WireProtocol.Revision) == null,
                    "negative frame rejected on encode");
                badFrameRecord.frame = 0;
                badFrameWire.Records = new HelicopterDeathWire.Record[] { badFrameRecord };
                byte[] tamperedNegativeFrame = HelicopterDeathWire.Encode(badFrameWire, WireProtocol.Revision);
                Check(tamperedNegativeFrame != null && HelicopterDeathWire.TryRead(tamperedNegativeFrame, WireProtocol.Revision, out decoded)
                    && decoded.Records[0].frame == 0, "zero frame accepted");
                Array.Copy(BitConverter.GetBytes(-1), 0, tamperedNegativeFrame, HelicopterDeathWire.HeaderSize + 44, 4);
                Check(!HelicopterDeathWire.TryRead(tamperedNegativeFrame, WireProtocol.Revision, out decoded)
                    && !HelicopterDeathWire.Valid(tamperedNegativeFrame, WireProtocol.Revision),
                    "tampered negative frame packet rejected by TryRead and Valid");

                EtgMultiplayerPlugin plugin = instance = new EtgMultiplayerPlugin();
                AIActor actor = new AIActor();
                actor.gameObject = new GameObject("helicopter");
                actor.gameObject.Add(actor);
                actor.gameObject.Add(new AIAnimator());
                actor.gameObject.Add(new tk2dBaseSprite());
                tk2dSpriteAnimator animator = actor.gameObject.Add(new tk2dSpriteAnimator());
                animator.CurrentClip = new tk2dSpriteAnimationClip { name = "death" };
                animator.CurrentFrame = 4;
                HelicopterDeathController controller = actor.gameObject.Add(new HelicopterDeathController());
                GameObject shadow = new GameObject("shadow");
                actor.ShadowObject = shadow;
                plugin.enemyStates[7] = new EnemyState { actor = actor, wireId = 7 };
                plugin.PrepareHelicopterDeath(controller);
                plugin.helicopterCaptures[7].Effects.Add(new HelicopterDeathEffect {
                    Instance = actor.gameObject, Channel = HelicopterDeathWire.EffectBig, Source = 0
                });
                IEnumerator native = NativeFrame(5);
                HelicopterObserveIterator(controller, 3, ref native);
                Check(plugin.sent.Count == 0, "factory observation does not synthesize a frame");
                Check(native.MoveNext(), "native first MoveNext preserved");
                Check(plugin.sent.Count == 1, "first native MoveNext publishes one fact frame");
                HelicopterDeathWire.Frame first;
                Check(HelicopterDeathWire.TryRead(plugin.sent[0], WireProtocol.Revision, out first)
                    && Array.Exists(first.Records, delegate(HelicopterDeathWire.Record record) {
                        return record.kind == HelicopterDeathWire.FrameKind
                            && record.channel == HelicopterDeathWire.ClipDeath && record.frame == 4;
                    }),
                    "published frame carries the real native clip and frame");
                Check(Array.Exists(first.Records, delegate(HelicopterDeathWire.Record record) {
                    return record.kind == HelicopterDeathWire.Effect
                        && record.channel == HelicopterDeathWire.EffectBig;
                }), "native VFX spawn is part of the next observed frame");
                Check(Array.Exists(first.Records, delegate(HelicopterDeathWire.Record record) {
                    return record.kind == HelicopterDeathWire.Shadow;
                }), "native shadow sink is part of the same frame");
                Check(native.MoveNext(), "second native MoveNext preserved");
                Check(plugin.sent.Count == 2, "second native MoveNext publishes its own frame");
                plugin.sent.Clear();
                while (native.MoveNext()) { }
                Check(plugin.sent.Count == 2 && HelicopterDeathWire.TryRead(plugin.sent[0],
                    WireProtocol.Revision, out first),
                    "third MoveNext and sink completion each publish a frame");
                Check((first.Flags & HelicopterDeathWire.EndFrame) == 0,
                    "sink completion is not the terminal frame");
                Check(plugin.helicopterCaptures.Count == 1, "capture survives non-terminal coroutines");

                plugin.sent.Clear();
                native = NativeFrame(6);
                HelicopterObserveIterator(controller, 2, ref native);
                while (native.MoveNext()) { }
                Check(plugin.sent.Count == 5,
                    "big explosion publishes three yields, completion, and terminal separately (sent="
                    + plugin.sent.Count + ")");
                Check(HelicopterDeathWire.TryRead(plugin.sent[plugin.sent.Count - 2],
                    WireProtocol.Revision, out first) && first.Records.Length > 0
                    && (first.Flags & HelicopterDeathWire.EndFrame) == 0,
                    "the final big-explosion step publishes the last facts before the empty terminal");
                Check(HelicopterDeathWire.TryRead(plugin.sent[plugin.sent.Count - 1],
                    WireProtocol.Revision, out first)
                    && (first.Flags & HelicopterDeathWire.EndFrame) != 0,
                    "the big-explosion coroutine completion is the terminal frame");
                Check(plugin.helicopterCaptures.Count == 0, "terminal frame closes the host capture");
                Check(plugin.sent.Count > 0 && HelicopterDeathWire.TryRead(plugin.sent[plugin.sent.Count - 1],
                    WireProtocol.Revision, out first) && first.Records.Length == 0,
                    "terminal frame contains no synthesized records");
                plugin.sent.Clear();
                plugin.hosting = false;
                native = NativeFrame(7);
                HelicopterObserveIterator(controller, 2, ref native);
                while (native.MoveNext()) { }
                Check(plugin.sent.Count == 0, "no session publishes nothing");
                plugin.hosting = true;
                plugin.IsClient = true;
                native = NativeFrame(8);
                HelicopterObserveIterator(controller, 2, ref native);
                while (native.MoveNext()) { }
                Check(plugin.sent.Count == 0, "client never publishes death facts");
                plugin.IsClient = false;
                AssertReplayLifecycle(plugin);
                AssertScopeReturnsToOuter(actor);

                instance = null;
                checked
                {
                    Check(!plugin.HelicopterCaptureCurrent(null), "null capture cannot publish");
                }
                Console.WriteLine("HELICOPTER-DEATH-REGRESSION PASS checks=" + checks);
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("HELICOPTER-DEATH-REGRESSION FAIL");
                Console.Error.WriteLine(error.GetType().FullName + ": " + error.Message);
                Console.Error.WriteLine(error.StackTrace);
                return 1;
            }
        }
    }
}
