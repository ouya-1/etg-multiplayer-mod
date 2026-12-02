using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace UnityEngine
{
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
    }
    public class Object
    {
        public bool destroyed;
        public static void Destroy(Object value) { if (!ReferenceEquals(value, null)) value.destroyed = true; }
        public static bool operator ==(Object a, Object b)
        {
            bool an = ReferenceEquals(a, null) || a.destroyed;
            bool bn = ReferenceEquals(b, null) || b.destroyed;
            return an || bn ? an == bn : ReferenceEquals(a, b);
        }
        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    public class Component : Object
    {
        private GameObject owner;
        public GameObject gameObject
        {
            get { if (owner == null) owner = new GameObject(); return owner; }
            set { owner = value; }
        }
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : Component { return gameObject.GetComponent(typeof(T)) as T; }
        public T GetComponentInParent<T>() where T : Component
        {
            for (Transform node = transform; node != null; node = node.parent)
            {
                T found = node.GetComponent<T>();
                if (found != null) return found;
            }
            return null;
        }
    }
    public class Transform : Component
    {
        public Transform parent;
        public Vector3 position;
    }
    public class MonoBehaviour : Component
    {
        public bool enabled = true;
        public bool isActiveAndEnabled { get { return enabled && gameObject != null && gameObject.active; } }
    }
    public class GameObject : Object
    {
        public readonly Transform transform;
        public string name;
        public GameObject() { transform = new Transform { gameObject = this }; }
        public GameObject(string value) : this() { name = value; }
        public bool active = true, failAttachment;
        public bool activeInHierarchy { get { return active; } }
        private readonly List<MonoBehaviour> components = new List<MonoBehaviour>();
        public T GetComponent<T>() where T : MonoBehaviour
        {
            foreach (MonoBehaviour component in components)
                if (component != null && component is T) return (T)component;
            return null;
        }
        public T AddComponent<T>() where T : MonoBehaviour, new()
        {
            if (failAttachment) throw new InvalidOperationException("fixture attachment failure");
            T component = new T { gameObject = this };
            components.Add(component);
            if (active) Signal(component, "OnEnable");
            return component;
        }
        public T GetComponentInParent<T>() where T : Component
        {
            return transform.GetComponentInParent<T>();
        }
        private static void Signal(MonoBehaviour component, string message)
        {
            MethodInfo method = component.GetType().GetMethod(message, BindingFlags.Instance | BindingFlags.NonPublic);
            if (method != null) method.Invoke(component, null);
        }
        public void FixtureSignal(string message)
        {
            foreach (MonoBehaviour component in components)
                if (component != null) Signal(component, message);
        }
        public void FixtureEnable(bool value)
        {
            active = value;
            FixtureSignal(value ? "OnEnable" : "OnDisable");
        }
        public void FixtureDisableComponents()
        {
            foreach (MonoBehaviour component in components)
                if (component != null) { component.enabled = false; Signal(component, "OnDisable"); }
        }
        public void FixtureDestroyComponents()
        {
            foreach (MonoBehaviour component in components)
                if (component != null) { Signal(component, "OnDestroy"); component.destroyed = true; }
        }
        public int FixtureComponentCount
        {
            get { int count = 0; foreach (MonoBehaviour c in components) if (c != null) count++; return count; }
        }
        // #257 lane 257-a1: the gun/duck installer probes GameObject.GetComponent(Type) and binds
        // a tenure to the gun component on the native emitter. Generic-only lookup cannot answer it.
        public UnityEngine.Object GetComponent(Type type)
        {
            if (type == null) return null;
            foreach (MonoBehaviour component in components)
                if (component != null && type.IsInstanceOfType(component)) return component;
            foreach (Component component in attached)
                if (component != null && type.IsInstanceOfType(component)) return component;
            return null;
        }
        // #924 probe: an already constructed component (the AIActor a FixtureEnemy registered)
        // must be reachable from its own GameObject, exactly like the native prefab hierarchy.
        // AIActor derives from Component here (GameActor), while the real one is a MonoBehaviour,
        // so the attached instance is kept in its own list and matched by the non-generic lookup.
        private readonly List<Component> attached = new List<Component>();
        public void FixtureAttach(Component component)
        {
            component.gameObject = this;
            attached.Add(component);
        }
    }
}
public class tk2dSpriteAnimationFrame
{
    public string eventInfo = "tag";
    public string eventAudio;
    public int triggerEvent;
}
public class tk2dSpriteAnimationClip
{
    public tk2dSpriteAnimationFrame[] frames = { new tk2dSpriteAnimationFrame() };
    public tk2dSpriteAnimationFrame GetFrame(int index) { return frames[index]; }
}
public class tk2dSpriteAnimator : UnityEngine.MonoBehaviour
{
    public Action<tk2dSpriteAnimator, tk2dSpriteAnimationClip, int> AnimationEventTriggered;
    public tk2dSpriteAnimationClip CurrentClip;
    public AIActor aiActor;
    public string audio = "arbitrary_event";
    public UnityEngine.GameObject emitter = new UnityEngine.GameObject();
    public int callbacks;
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ProcessEvents(int start, int last, int direction)
    {
        callbacks++;
        AkSoundEngine.PostEvent(audio, emitter);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void WarpClipToLocalTime(tk2dSpriteAnimationClip clip, float time, bool skipEvents)
    {
        if (!skipEvents) { callbacks++; AkSoundEngine.PostEvent(audio, emitter); }
    }
}
public class GameActor : UnityEngine.Component { }
public class RuntimeGameActorEffectData { }
public class GameActorCharmEffect
{
    public void OnEffectApplied(GameActor actor, RuntimeGameActorEffectData data, float partialAmount) { }
}
public class AIActor : GameActor
{
    public string EnemyGuid;
    public object CompanionOwner;
    public string EnemySwitchState;
    public string audio = "tag_audio";
    public UnityEngine.GameObject emitter = new UnityEngine.GameObject();
    public int callbacks;
    public HealthHaver healthHaver;
    public bool IsFrozen;
    public float FreezeAmount;
    public int forceDeathCalls;
    public bool forceDeathAllowCorpse;
    public void ForceDeath(UnityEngine.Vector2 direction, bool allowCorpse)
    {
        forceDeathCalls++;
        forceDeathAllowCorpse = allowCorpse;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void HandleAnimationEvent(tk2dSpriteAnimator animator, tk2dSpriteAnimationClip clip, int frameNo)
    {
        callbacks++;
        AkSoundEngine.PostEvent(audio, emitter);
    }
}
public static class EnemyDatabase
{
    public static readonly Dictionary<string, AIActor> Prefabs = new Dictionary<string, AIActor>();
    public static int lookupCalls;
    public static AIActor GetOrLoadByGuid(string guid)
    {
        lookupCalls++;
        AIActor prefab;
        return Prefabs.TryGetValue(guid, out prefab) ? prefab : null;
    }
}
public class GameActorFreezeEffect
{
    public int destroyedCrystals;
    public bool vanishOnDeath = true;
    public void DestroyCrystals() { destroyedCrystals++; }
    public bool ShouldVanishOnDeath(AIActor actor) { return vanishOnDeath; }
}
// #318/g2-direct-audio: the Dragun death controller reaches PostEvent directly, from a
// BraveBehaviour rather than from an anim-event site. Only the members the capture path reads
// are modelled; the native call is not simulated because the prefix never replaces it.
public class HealthHaver
{
    public bool IsBoss, HasHealthBar;
    public float currentHealth = 1f, maxHealth = 1f;
    public bool currentDead;
    public bool IsDead { get { return currentDead; } }
    public float GetCurrentHealth() { return currentHealth; }
}
public class BraveBehaviour : UnityEngine.MonoBehaviour
{
    public AIActor aiActor;
}
public class DraGunDeathController : BraveBehaviour
{
}
public partial class AIBulletBank : BraveBehaviour { }
public partial class GenericIntroDoer : BraveBehaviour { }
public class GunonDeathController : BraveBehaviour { }
// #372：`ZeldaChargeBehavior.BeginState` 是「发射器是玩家」那一声的唯一入口。产品那边按实例读
// `BehaviorBase.m_aiActor`（protected 字段）解析宿主，所以这里的桩只需给出同名的 protected 字段与
// 那条 `BeginState`；原生 PostEvent 不在桩里模拟（prefix 不替换调用）。
public abstract class BehaviorBase
{
    protected AIActor m_aiActor;
}
public abstract class BasicAttackBehavior : BehaviorBase
{
}
public class ZeldaChargeBehavior : BasicAttackBehavior
{
    private enum FireState { Idle, Priming, Charging }
    private void BeginState(FireState state)
    {
    }
}
public partial class DashBehavior : BasicAttackBehavior { }
public class Gun : UnityEngine.MonoBehaviour
{
    public int PickupObjectId;
    public UnityEngine.Object CurrentOwner { get; set; }
}
public class PlayerController : UnityEngine.MonoBehaviour
{
    public Gun CurrentGun;
}
public class GameManager : UnityEngine.MonoBehaviour
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
}
public static partial class AkSoundEngine
{
    public static int calls;
    public static uint result = 42;
    public static Action during;
    public static string lastName;
    public static UnityEngine.GameObject lastEmitter;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static uint PostEvent(string name, UnityEngine.GameObject emitter)
    {
        calls++; lastName = name; lastEmitter = emitter;
        if (during != null) during();
        return result;
    }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        internal long aaHookTicks;
        internal int aaHookCalls;
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, IsClient, hosting = true;
        private uint sessionEpoch = 7;
        private int hostFloorCounter = 2;
        private int myFloor = 2;
        private byte mySlot;
        private Guid wireSessionId = Guid.NewGuid();
        public int enableCalls;
        public Action duringEnable;
        // The harness routes EnemyEnableHook's unrelated Old King observer through this seam so the
        // fixture does not import the whole boss hierarchy. It has to exist here or the sliced
        // product source does not compile (observed as CS1061 on current main).
        internal void OnOldKingEnemyEnabled(AIActor actor) { }
        // Reinforcement visuals are outside this audio-capture fixture.
        private void RememberReinforcementAudio(AIActor actor, string name, ulong sequence) { }
        internal void OnEnemyEnabled(AIActor actor) { enableCalls++; if (duringEnable != null) duringEnable(); }
        private sealed class EnemyState
        {
            public AIActor actor;
            public int floor;
            public string guid;
            public object authoredAudioLease = new object();
        }
        private sealed class FixtureEnemyRoster : Dictionary<int, EnemyState>
        {
            public int lookups, enumerations;

            public new bool TryGetValue(int id, out EnemyState state)
            {
                lookups++;
                return base.TryGetValue(id, out state);
            }

            public new Dictionary<int, EnemyState>.Enumerator GetEnumerator()
            {
                enumerations++;
                return base.GetEnumerator();
            }
        }
        private readonly FixtureEnemyRoster enemyStates = new FixtureEnemyRoster();
        private sealed class EnemyChildSlotTable { public string[] paths; }
        private EnemyChildSlotTable EnemyChildTableFor(string guid)
        {
            if (guid == "spectre") return new EnemyChildSlotTable { paths = new[] { "Spectre Copy#0" } };
            if (guid == "Fusebomb") return new EnemyChildSlotTable { paths = new[] { "flame vfx#0" } };
            return guid == "mech" ? new EnemyChildSlotTable { paths = new[] { "vfx#0" } } : null;
        }
        private static string EnemyChildPath(UnityEngine.Transform root, UnityEngine.Transform child)
        {
            return child.parent == root ? child.gameObject.name + "#0" : null;
        }
        public void FixtureEnemy(int id, AIActor actor, int floor, string guid = null)
        {
            enemyStates[id] = new EnemyState { actor = actor, floor = floor, guid = guid ?? "resource_" + id };
        }
        public void FixtureRemoveEnemy(int id) { enemyStates.Remove(id); }
    }
}
public static partial class AudioCaptureTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly Type Plugin = typeof(EtgMultiplayer.EtgMultiplayerPlugin);
    private static int checks, failures;
    private static FieldInfo Field(string name) { return Plugin.GetField(name, Private); }
    private static FieldInfo RequiredField(string name)
    {
        FieldInfo field = Field(name);
        if (field == null) throw new MissingMemberException(name);
        return field;
    }
    private static void Set(object target, string name, object value) { RequiredField(name).SetValue(target, value); }
    private static object Get(object target, string name) { return RequiredField(name).GetValue(target); }
    private static object Invoke(object target, string name, params object[] values)
    {
        MethodInfo method = Plugin.GetMethod(name, Private);
        if (method == null) throw new MissingMemberException(name);
        try { return method.Invoke(target, values); }
        catch (TargetInvocationException e) { throw e.InnerException; }
    }
    private static EtgMultiplayer.EtgMultiplayerPlugin New()
    {
        var p = new EtgMultiplayer.EtgMultiplayerPlugin();
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = p;
        if (Field("authoredAudioCaptureReady") != null) Set(p, "authoredAudioCaptureReady", true);
        AkSoundEngine.calls = 0; AkSoundEngine.during = null; AkSoundEngine.result = 42;
        return p;
    }
    private static Array Copy(object p) { return (Array)Invoke(p, "CopyAuthoredAudioObservations"); }
    private static object Value(Array a, int index, string name)
    {
        object record = a.GetValue(index);
        return record.GetType().GetField(name).GetValue(record);
    }
    private static MethodInfo Site(int site)
    {
        return site == 1 ? typeof(tk2dSpriteAnimator).GetMethod("ProcessEvents", Private) :
            site == 2 ? typeof(tk2dSpriteAnimator).GetMethod("WarpClipToLocalTime", Private) :
            site == 3 ? typeof(AIActor).GetMethod("HandleAnimationEvent", Private) :
            typeof(AudioAnimatorListener).GetMethod("HandleAnimationEvent", Private);
    }
    private static void Play(object source, int site)
    {
        try { Site(site).Invoke(source, site == 1 ? new object[] { 0, 1, 1 } :
            site == 2 ? new object[] { new tk2dSpriteAnimationClip(), 0f, false } :
            new object[] { new tk2dSpriteAnimator(), new tk2dSpriteAnimationClip(), 0 }); }
        catch (TargetInvocationException e) { throw e.InnerException; }
    }
    private static uint Post(string name, UnityEngine.GameObject emitter, UnityEngine.Object source, int site)
    {
        MethodInfo method = Plugin.GetMethod("PostAuthoredAudio", BindingFlags.Public | BindingFlags.Static);
        if (method == null) return AkSoundEngine.PostEvent(name, emitter);
        try { return (uint)method.Invoke(null, new object[] { name, emitter, source, site }); }
        catch (TargetInvocationException e) { throw e.InnerException; }
    }
    // #257 lane 257-a1: the caller line is the assertion identity in the receipt. It is captured
    // automatically so a red run names the exact check instead of only the test name.
    private static void Require(bool value, string tag = null,
        [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!value)
            throw new Exception("assertion failed @" + (tag == null ? "line" : tag + " line") + line);
    }
    // #257 lane 257-a1: selection/accounting for the residual groups. Declared here (not in the
    // -Playback-only residual file) so Test()/SUMMARY keep compiling in every gate mode.
    internal sealed class BlockedException : Exception
    {
        public BlockedException(string message) : base(message) { }
    }
    internal sealed class UncoveredException : Exception
    {
        public UncoveredException(string message) : base(message) { }
    }
    private static int residualSkipped, residualBlocked, residualUncovered;
    private static string residualOnly;

    private static void Test(string name, Action work)
    {
        // #257 lane 257-a1: -only:<prefix> selects one residual group without compiling again;
        // a missing capture capability is BLOCKED and a designed non-coverage is UNCOVERED, and
        // neither may ever be counted as a passing check (B4 tri-state).
        if (residualOnly != null && !name.StartsWith(residualOnly, StringComparison.Ordinal))
        { residualSkipped++; return; }
        checks++;
        try { work(); Console.WriteLine("PASS " + name); }
        catch (BlockedException e) { residualBlocked++; Console.WriteLine("BLOCKED " + name + " " + e.Message); }
        catch (UncoveredException e) { residualUncovered++; Console.WriteLine("UNCOVERED " + name + " " + e.Message); }
        catch (Exception e) { failures++; Console.WriteLine("FAIL " + name + " " + e.GetType().Name + ": " + e.Message); }
    }
    private static List<CodeInstruction> Transform(List<CodeInstruction> body, MethodInfo site)
    {
        MethodInfo method = Plugin.GetMethod("AuthoredAudioSiteTranspiler");
        if (method == null) throw new MissingMemberException("AuthoredAudioSiteTranspiler");
        try { return new List<CodeInstruction>((IEnumerable<CodeInstruction>)method.Invoke(null, new object[] { body, site })); }
        catch (TargetInvocationException e) { throw e.InnerException; }
    }
    private static CodeInstruction NativeCall()
    {
        return new CodeInstruction(OpCodes.Call, typeof(AkSoundEngine).GetMethod("PostEvent"));
    }
    private static void Reject(Action action)
    {
        try { action(); } catch (InvalidOperationException) { return; }
        throw new Exception("expected strict rejection");
    }
    public static int Main(string[] args)
    {
        if (args != null)
            foreach (string arg in args)
                if (arg.StartsWith("-only:", StringComparison.Ordinal))
                    residualOnly = arg.Substring("-only:".Length);
        var initial = New();
        MethodInfo install = Plugin.GetMethod("InstallAuthoredAudioCaptureHooks", Private);
        if (install != null)
        {
            try { Invoke(initial, "InstallAuthoredAudioCaptureHooks", new Harmony("etgm.audio-capture.tests")); }
            catch (Exception e) { Console.WriteLine("HOOK_ERROR " + e); return 2; }
        }
        Test("control-unrelated-native-post-is-not-captured", delegate {
            var p = New(); AkSoundEngine.PostEvent("outside_authored_sites", new UnityEngine.GameObject());
            Require(AkSoundEngine.calls == 1);
            if (Field("authoredAudioObservationCount") != null) Require((int)Get(p, "authoredAudioObservationCount") == 0);
        });
        Test("control-native-return-with-no-plugin", delegate {
            New(); EtgMultiplayer.EtgMultiplayerPlugin.Instance = null; AkSoundEngine.result = uint.MaxValue;
            Require(Post("outside", new UnityEngine.GameObject(), new tk2dSpriteAnimator(), 1) == uint.MaxValue);
            Require(AkSoundEngine.calls == 1);
        });
        Test("control-native-client-callback-remains-once", delegate {
            var p = New(); Set(p, "IsClient", true); var owner = new tk2dSpriteAnimator();
            Play(owner, 1); Require(owner.callbacks == 1 && AkSoundEngine.calls == 1);
        });
        Test("control-native-failure-preserves-exception-object", delegate {
            New(); var failure = new Exception("native control");
            AkSoundEngine.during = delegate { throw failure; };
            try { Post("failed", new UnityEngine.GameObject(), new tk2dSpriteAnimator(), 1); throw new Exception("missing failure"); }
            catch (Exception e) { Require(ReferenceEquals(e, failure) && AkSoundEngine.calls == 1); }
        });
        for (int site = 1; site <= 3; site++)
        {
            int n = site;
            Test("actual-hook-site-" + n, delegate {
                var p = New();
                object source = n == 3 ? (object)new AIActor() : new tk2dSpriteAnimator();
                Play(source, n);
                Require(AkSoundEngine.calls == 1);
                Require((int)source.GetType().GetField("callbacks").GetValue(source) == 1);
                Array a = Copy(p);
                Require(a.Length == 1 && (byte)Value(a, 0, "site") == n);
                Require(ReferenceEquals(Value(a, 0, "source"), source));
                Require(ReferenceEquals(Value(a, 0, "emitter"), AkSoundEngine.lastEmitter));
                Require((uint)Value(a, 0, "playingId") == 42 && (uint)Value(a, 0, "epoch") == 7);
            });
        }
        Test("native-return-and-custom-emitter", delegate {
            var p = New(); var owner = new tk2dSpriteAnimator(); var emitter = new UnityEngine.GameObject();
            Require(Post("exact_case", emitter, owner, 1) == 42);
            Require(AkSoundEngine.calls == 1 && AkSoundEngine.lastName == "exact_case" && ReferenceEquals(AkSoundEngine.lastEmitter, emitter));
            Require(ReferenceEquals(Value(Copy(p), 0, "emitter"), emitter));
        });
        Test("zero-playing-id-is-observed-not-classified", delegate {
            var p = New(); AkSoundEngine.result = 0; Play(new tk2dSpriteAnimator(), 1);
            Require((uint)Value(Copy(p), 0, "playingId") == 0 && AkSoundEngine.calls == 1);
        });
        Test("native-exception-not-swallowed-or-replayed", delegate {
            var p = New(); var failure = new InvalidOperationException("native failure");
            AkSoundEngine.during = delegate { throw failure; };
            try { Play(new tk2dSpriteAnimator(), 1); throw new Exception("did not throw"); }
            catch (InvalidOperationException e) { Require(ReferenceEquals(e, failure)); }
            Require(AkSoundEngine.calls == 1 && Copy(p).Length == 0);
        });
        Test("skip-events-native-exception", delegate {
            var p = New(); var a = new tk2dSpriteAnimator();
            Site(2).Invoke(a, new object[] { new tk2dSpriteAnimationClip(), 0f, true });
            Require(a.callbacks == 0 && AkSoundEngine.calls == 0 && Copy(p).Length == 0);
        });
        foreach (string gate in new[] { "client", "inactive", "unready", "epoch", "floor", "wire", "no-plugin", "not-host" })
        {
            string g = gate;
            Test("native-preserved-" + g, delegate {
                var p = New();
                if (g == "client") Set(p, "IsClient", true);
                if (g == "not-host") Set(p, "hosting", false);
                if (g == "inactive") Set(p, "sessionStarted", false);
                if (g == "unready" && Field("authoredAudioCaptureReady") != null) Set(p, "authoredAudioCaptureReady", false);
                if (g == "epoch") Set(p, "sessionEpoch", 0u);
                if (g == "floor") Set(p, "hostFloorCounter", 0);
                if (g == "wire") Set(p, "wireSessionId", Guid.Empty);
                if (g == "no-plugin") EtgMultiplayer.EtgMultiplayerPlugin.Instance = null;
                Require(Post("event", new UnityEngine.GameObject(), new tk2dSpriteAnimator(), 1) == 42 && AkSoundEngine.calls == 1);
                Require(Copy(p).Length == 0);
            });
        }
        foreach (string fault in new[] { "floor", "epoch", "wire", "clear", "plugin", "client", "inactive", "host" })
        {
            string f = fault;
            Test("reentrant-origin-invalidated-" + f, delegate {
                var p = New();
                AkSoundEngine.during = delegate {
                    if (f == "floor") Set(p, "hostFloorCounter", 3);
                    if (f == "epoch") Set(p, "sessionEpoch", 8u);
                    if (f == "wire") Set(p, "wireSessionId", Guid.NewGuid());
                    if (f == "clear") Invoke(p, "ClearAuthoredAudioCapture");
                    if (f == "plugin") EtgMultiplayer.EtgMultiplayerPlugin.Instance = new EtgMultiplayer.EtgMultiplayerPlugin();
                    if (f == "client") Set(p, "IsClient", true);
                    if (f == "host") Set(p, "hosting", false);
                    if (f == "inactive") Set(p, "sessionStarted", false);
                };
                Play(new tk2dSpriteAnimator(), 1);
                Require(AkSoundEngine.calls == 1 && (long)Get(p, "authoredAudioRefused") == 1);
                Require(Copy(p).Length == 0);
            });
        }
        Test("bounded-ring-keeps-latest-not-reliable-outbox", delegate {
            var p = New(); var owner = new tk2dSpriteAnimator();
            for (int i = 0; i < 300; i++) Play(owner, 1);
            Array a = Copy(p);
            Require(AkSoundEngine.calls == 300 && a.Length == 256 && (ulong)Value(a, 0, "sequence") == 45);
            Require((ulong)Value(a, 255, "sequence") == 300 && (long)Get(p, "authoredAudioReplaced") == 44);
        });
        Test("playing-id-wrap-and-duplicate-not-event-identity", delegate {
            var p = New(); var owner = new tk2dSpriteAnimator();
            AkSoundEngine.result = uint.MaxValue; Play(owner, 1);
            AkSoundEngine.result = 1; Play(owner, 1); Play(owner, 1);
            Array a = Copy(p); Require(a.Length == 3 && (ulong)Value(a, 2, "sequence") == 3);
            Require((uint)Value(a, 0, "playingId") == uint.MaxValue && (uint)Value(a, 2, "playingId") == 1);
        });
        Test("sequence-exhaustion-refuses-no-wrap-native-continues", delegate {
            var p = New(); Play(new tk2dSpriteAnimator(), 1);
            Set(p, "authoredAudioSequence", ulong.MaxValue); Play(new tk2dSpriteAnimator(), 1);
            Require(AkSoundEngine.calls == 2 && Copy(p).Length == 1 && (long)Get(p, "authoredAudioRefused") == 1);
        });
        foreach (string invalid in new[] { "name", "empty", "emitter", "source", "type", "site" })
        {
            string bad = invalid;
            Test("invalid-metadata-preserves-native-" + bad, delegate {
                var p = New();
                string name = bad == "name" ? new string('x', 257) : bad == "empty" ? "" : "e";
                Post(name, bad == "emitter" ? null : new UnityEngine.GameObject(),
                    bad == "source" ? null : bad == "type" ? (UnityEngine.Object)new AIActor() : new tk2dSpriteAnimator(),
                    bad == "site" ? 0 : 1);
                Require(AkSoundEngine.calls == 1 && Copy(p).Length == 0 && (long)Get(p, "authoredAudioRefused") == 1);
            });
        }
        Test("copy-isolation", delegate {
            var p = New(); Play(new tk2dSpriteAnimator(), 1); Array a = Copy(p);
            a.SetValue(Activator.CreateInstance(a.GetType().GetElementType()), 0);
            Require((ulong)Value(Copy(p), 0, "sequence") == 1);
        });
        Test("clear-releases-owner-references-and-reuse-gets-new-sequence", delegate {
            var p = New(); var owner = new tk2dSpriteAnimator(); Play(owner, 1);
            Array storage = (Array)Get(p, "authoredAudioObservations"); Invoke(p, "ClearAuthoredAudioCapture");
            Require(Value(storage, 0, "source") == null && Value(storage, 0, "emitter") == null);
            Play(owner, 1); Require((ulong)Value(Copy(p), 0, "sequence") == 2);
        });
        Test("changed-namespace-without-new-event-invalidates-snapshot", delegate {
            var p = New(); Play(new tk2dSpriteAnimator(), 1); Set(p, "hostFloorCounter", 3);
            Require(Copy(p).Length == 0);
        });
        Test("diagnostics-bounded-no-per-event-log", delegate {
            var p = New(); Play(new tk2dSpriteAnimator(), 1);
            string text = (string)Invoke(p, "AuthoredAudioCaptureDiagnostics");
            Require(text.Length < 160 && text.Contains("ready/1/1/0/0") && !text.Contains("arbitrary_event"));
        });
        Test("transpiler-rejects-zero-calls", delegate { Reject(delegate { Transform(new List<CodeInstruction>(), Site(1)); }); });
        Test("transpiler-rejects-multiple-calls", delegate {
            Reject(delegate { Transform(new List<CodeInstruction> { NativeCall(), NativeCall() }, Site(1)); });
        });
        Test("transpiler-rejects-unknown-owner-method", delegate {
            Reject(delegate { Transform(new List<CodeInstruction> { NativeCall() }, typeof(AudioCaptureTests).GetMethod("Main")); });
        });
        Test("transpiler-preserves-labels-blocks-and-original-input", delegate {
            CodeInstruction call = NativeCall();
            var dm = new DynamicMethod("labels", typeof(void), Type.EmptyTypes);
            Label label = dm.GetILGenerator().DefineLabel(); call.labels.Add(label);
            call.blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginExceptionBlock));
            call.blocks.Add(new ExceptionBlock(ExceptionBlockType.EndExceptionBlock));
            var changed = Transform(new List<CodeInstruction> { call }, Site(2));
            Require(changed.Count == 3 && changed[0].opcode == OpCodes.Ldarg_0 && (int)changed[1].operand == 2);
            Require(changed[0].labels.Count == 1 && changed[0].labels[0].Equals(label) && changed[2].labels.Count == 0);
            Require(changed[0].blocks[0].blockType == ExceptionBlockType.BeginExceptionBlock);
            Require(changed[2].blocks[0].blockType == ExceptionBlockType.EndExceptionBlock);
            Require(call.labels.Count == 1 && call.blocks.Count == 2 && Equals(call.operand, typeof(AkSoundEngine).GetMethod("PostEvent")));
        });
        for (int site = 1; site <= 3; site++)
        {
            int s = site;
            Test("enemy-owner-bound-at-native-site-" + s, delegate {
                var p = New(); var actor = new AIActor(); p.FixtureEnemy(17, actor, 2);
                UnityEngine.Object source = s == 3 ? (UnityEngine.Object)actor : new tk2dSpriteAnimator { aiActor = actor };
                Play(source, s);
                Array bound = (Array)Invoke(p, "CopyAuthoredAudioEnemyObservations");
                Require(AkSoundEngine.calls == 1 && bound.Length == 1);
                object owner = Value(bound, 0, "owner");
                Require((int)owner.GetType().GetField("id").GetValue(owner) == 17);
                Require(ReferenceEquals(owner.GetType().GetField("actor").GetValue(owner), actor));
                Require(ReferenceEquals(Value(bound, 0, "source"), source));
            });
        }
        // #318/g2-direct-audio: the Dragun thunder is a direct PostEvent inside a death controller,
        // outside the four anim-event call sites. It is captured through its own prefix into the
        // EXISTING enemy channel (Site 3), so the wire contract keeps `Site <= 4`.
        Test("dragun-thunder-captured-into-existing-site", delegate {
            var p = New(); var actor = new AIActor(); p.FixtureEnemy(23, actor, 2);
            actor.healthHaver = new HealthHaver { currentDead = true };
            var behaviour = new DraGunDeathController { aiActor = actor };
            Set(p, "dragunThunderHookInstalled", true);
            EtgMultiplayer.EtgMultiplayerPlugin.DragunThunderPrefix(behaviour);
            Array bound = (Array)Invoke(p, "CopyAuthoredAudioEnemyObservations");
            Require(bound.Length == 1);
            Require((string)Value(bound, 0, "eventName") == "Play_BOSS_dragun_thunder_01");
            Require((byte)Value(bound, 0, "site") == 3);
            object owner = Value(bound, 0, "owner");
            Require((int)owner.GetType().GetField("id").GetValue(owner) == 23);
            // The native call itself is the host's own audio and is never replaced by the prefix.
            Require(AkSoundEngine.calls == 0);
        });
        Test("dragun-thunder-not-captured-while-alive", delegate {
            var p = New(); var actor = new AIActor(); p.FixtureEnemy(23, actor, 2);
            actor.healthHaver = new HealthHaver { currentHealth = 10f, maxHealth = 10f };
            Set(p, "dragunThunderHookInstalled", true);
            EtgMultiplayer.EtgMultiplayerPlugin.DragunThunderPrefix(new DraGunDeathController { aiActor = actor });
            Array bound = (Array)Invoke(p, "CopyAuthoredAudioEnemyObservations");
            Require(bound.Length == 0);
        });
        Test("dragun-thunder-not-captured-on-client", delegate {
            var p = New(); var actor = new AIActor(); p.FixtureEnemy(23, actor, 2);
            actor.healthHaver = new HealthHaver { currentDead = true };
            Set(p, "dragunThunderHookInstalled", true);
            Set(p, "IsClient", true);
            EtgMultiplayer.EtgMultiplayerPlugin.DragunThunderPrefix(new DraGunDeathController { aiActor = actor });
            Array bound = (Array)Invoke(p, "CopyAuthoredAudioEnemyObservations");
            Require(bound.Length == 0);
        });
        // #318: an unnetworked boss must count as SKIPPED, never as captured — otherwise the
        // native log claims a delivery that never happened (independent verification caught this).
        Test("dragun-thunder-unnetworked-counts-as-skipped", delegate {
            var p = New(); var actor = new AIActor();
            actor.healthHaver = new HealthHaver { currentDead = true };
            Set(p, "dragunThunderHookInstalled", true);
            EtgMultiplayer.EtgMultiplayerPlugin.DragunThunderPrefix(new DraGunDeathController { aiActor = actor });
            Array bound = (Array)Invoke(p, "CopyAuthoredAudioEnemyObservations");
            Require(bound.Length == 0);
            Require((long)Get(p, "dragunThunderCaptured") == 0L);
            Require((long)Get(p, "dragunThunderSkipped") == 1L);
        });
        // #924 probe: before the filter, the global PostEvent prefix admits music posted on a boss.
        // SwitchToBossMusic posts Stop_MUS_All and the selected track on its `source` argument
        // (decompiled/DungeonFloorMusicController.cs:185-186), so both enter the enemy SFX route.
        // These names are IncludedEvents; MUS_Lich_Phase_02 without Play_ is an audio object.
        // Play_Mus_State_Reset exercises the shipped mixed-case event name.
        foreach (string music in new[] { "Stop_MUS_All", "Play_MUS_Boss_Theme_Dragun_02",
            "Play_MUS_Boss_Theme_Beholster", "Stop_MUS_Boss_Theme", "Play_Mus_State_Reset" })
        {
            string m = music;
            Test("music-event-must-not-enter-enemy-sfx-lane-" + m, delegate {
                var p = New(); var actor = new AIActor(); p.FixtureEnemy(17, actor, 2);
                // The boss is an AIActor on its own GameObject; the native music call uses that
                // GameObject as the emitter, so the roster lookup really does resolve here.
                actor.gameObject.FixtureAttach(actor);
                Set(p, "enemyScriptAudioHookInstalled", true);
                EtgMultiplayer.EtgMultiplayerPlugin.EnemyScriptAudioPrefix(
                    new object[] { m, actor.gameObject });
                Array bound = (Array)Invoke(p, "CopyAuthoredAudioEnemyObservations");
                Require(bound.Length == 0);
            });
        }
        // Lich Phase 2/3 & transition music are now routed through 0xCF boss music authority and
        // must not double-fire through the enemy SFX lane.
        foreach (string musicEvent in new[] { "Play_MUS_lich_phase_02", "Play_MUS_Lich_Phase_03", "Play_MUS_Lich_Transition_01" })
        {
            string eventName = musicEvent;
            Test("lich-phase-music-filtered-from-enemy-sfx-lane-" + eventName, delegate {
                var plugin = New(); var actor = new AIActor(); plugin.FixtureEnemy(17, actor, 2);
                actor.gameObject.FixtureAttach(actor);
                Set(plugin, "enemyScriptAudioHookInstalled", true);
                EtgMultiplayer.EtgMultiplayerPlugin.EnemyScriptAudioPrefix(
                    new object[] { eventName, actor.gameObject });
                Array bound = (Array)Invoke(plugin, "CopyAuthoredAudioEnemyObservations");
                Require(bound.Length == 0);
            });
        }
        // #924 control: the music filter must not swallow ordinary enemy script events, including
        // names that merely contain "MUS" without the `_MUS_` segment the native events all carry.
        Test("non-music-enemy-sfx-still-captured", delegate {
            var p = New(); var actor = new AIActor(); p.FixtureEnemy(17, actor, 2);
            actor.gameObject.FixtureAttach(actor);
            Set(p, "enemyScriptAudioHookInstalled", true);
            EtgMultiplayer.EtgMultiplayerPlugin.EnemyScriptAudioPrefix(
                new object[] { "Play_ENM_MUSICBOX_01", actor.gameObject });
            Array bound = (Array)Invoke(p, "CopyAuthoredAudioEnemyObservations");
            Require(bound.Length == 1);
            Require((string)Value(bound, 0, "eventName") == "Play_ENM_MUSICBOX_01");
        });
        foreach (string fault in new[] { "roster-replace", "roster-remove", "actor-replace", "enable", "floor", "source-owner", "companion" })
        {
            string f = fault;
            Test("enemy-owner-reentrant-revocation-" + f, delegate {
                var p = New(); var actor = new AIActor(); var source = new tk2dSpriteAnimator { aiActor = actor };
                p.FixtureEnemy(17, actor, 2);
                AkSoundEngine.during = delegate {
                    if (f == "roster-replace") p.FixtureEnemy(17, actor, 2);
                    if (f == "roster-remove") p.FixtureRemoveEnemy(17);
                    if (f == "actor-replace") p.FixtureEnemy(17, new AIActor(), 2);
                    if (f == "enable") EtgMultiplayer.EtgMultiplayerPlugin.EnemyEnableHook(actor);
                    if (f == "floor") p.FixtureEnemy(17, actor, 3);
                    if (f == "source-owner") source.aiActor = new AIActor();
                    if (f == "companion") actor.CompanionOwner = new object();
                };
                Play(source, 1);
                Require(AkSoundEngine.calls == 1);
                Require((long)Get(p, "authoredAudioRefused") == 1 && Copy(p).Length == 0);
            });
            Test("enemy-owner-retained-record-revocation-" + f, delegate {
                var p = New(); var actor = new AIActor(); var source = new tk2dSpriteAnimator { aiActor = actor };
                p.FixtureEnemy(17, actor, 2); Play(source, 1);
                if (f == "roster-replace") p.FixtureEnemy(17, actor, 2);
                if (f == "roster-remove") p.FixtureRemoveEnemy(17);
                if (f == "actor-replace") p.FixtureEnemy(17, new AIActor(), 2);
                if (f == "enable") EtgMultiplayer.EtgMultiplayerPlugin.EnemyEnableHook(actor);
                if (f == "floor") p.FixtureEnemy(17, actor, 3);
                if (f == "source-owner") source.aiActor = new AIActor();
                if (f == "companion") actor.CompanionOwner = new object();
                Require(((Array)Invoke(p, "CopyAuthoredAudioEnemyObservations")).Length == 0);
                Require(Copy(p).Length == 1); // Diagnostic history is not a playback queue.
            });
        }
        foreach (string kind in new[] { "unregistered", "ambiguous", "wrong-floor", "companion", "non-enemy" })
        {
            string k = kind;
            Test("unmapped-owner-remains-observed-not-excluded-" + k, delegate {
                var p = New(); var actor = new AIActor(); var source = new tk2dSpriteAnimator { aiActor = actor };
                if (k != "unregistered") p.FixtureEnemy(17, actor, k == "wrong-floor" ? 3 : 2);
                if (k == "ambiguous") p.FixtureEnemy(18, actor, 2);
                if (k == "companion") actor.CompanionOwner = new object();
                if (k == "non-enemy") source.aiActor = null;
                Play(source, 1);
                Require(AkSoundEngine.calls == 1 && Copy(p).Length == 1);
                Require(((Array)Invoke(p, "CopyAuthoredAudioEnemyObservations")).Length == 0);
            });
        }
        Test("enemy-owner-pooled-reenable-new-lease-same-actor-and-playing-id", delegate {
            var p = New(); var actor = new AIActor(); p.FixtureEnemy(17, actor, 2);
            Play(actor, 3); EtgMultiplayer.EtgMultiplayerPlugin.EnemyEnableHook(actor); Play(actor, 3);
            Array a = (Array)Invoke(p, "CopyAuthoredAudioEnemyObservations");
            Require(a.Length == 1 && (ulong)Value(a, 0, "sequence") == 2);
            Require((uint)Value(a, 0, "playingId") == 42 && Copy(p).Length == 2);
        });
        Test("enemy-owner-custom-emitter-is-not-replaced-with-actor-root", delegate {
            var p = New(); var actor = new AIActor(); p.FixtureEnemy(17, actor, 2);
            var custom = new UnityEngine.GameObject();
            Post("no_name_inference", custom, actor, 3);
            Array a = (Array)Invoke(p, "CopyAuthoredAudioEnemyObservations");
            Require(a.Length == 1 && ReferenceEquals(Value(a, 0, "emitter"), custom));
        });
        Test("enemy-owner-renewal-does-not-revoke-other-owner", delegate {
            var p = New(); var a = new AIActor(); var b = new AIActor();
            p.FixtureEnemy(17, a, 2); p.FixtureEnemy(18, b, 2);
            Play(a, 3); Play(b, 3); EtgMultiplayer.EtgMultiplayerPlugin.EnemyEnableHook(a);
            Array kept = (Array)Invoke(p, "CopyAuthoredAudioEnemyObservations");
            Require(kept.Length == 1 && ReferenceEquals(Value(kept, 0, "source"), b));
        });
        Test("control-enemy-enable-with-no-plugin", delegate {
            New(); EtgMultiplayer.EtgMultiplayerPlugin.Instance = null;
            EtgMultiplayer.EtgMultiplayerPlugin.EnemyEnableHook(new AIActor());
        });
        Test("enemy-enable-lease-revoked-before-native-admission-throws", delegate {
            var p = New(); var actor = new AIActor(); p.FixtureEnemy(17, actor, 2); Play(actor, 3);
            var error = new Exception("native admission");
            p.duringEnable = delegate { throw error; };
            try { EtgMultiplayer.EtgMultiplayerPlugin.EnemyEnableHook(actor); throw new Exception("missing exception"); }
            catch (Exception e) { Require(ReferenceEquals(e, error)); }
            Require(p.enableCalls == 1 && ((Array)Invoke(p, "CopyAuthoredAudioEnemyObservations")).Length == 0);
        });
        Test("enemy-enable-admission-audio-gets-new-lease", delegate {
            var p = New(); var actor = new AIActor(); p.FixtureEnemy(17, actor, 2); Play(actor, 3);
            p.duringEnable = delegate { Play(actor, 3); };
            EtgMultiplayer.EtgMultiplayerPlugin.EnemyEnableHook(actor);
            Array a = (Array)Invoke(p, "CopyAuthoredAudioEnemyObservations");
            Require(p.enableCalls == 1 && a.Length == 1 && (ulong)Value(a, 0, "sequence") == 2);
        });
        Test("enemy-owner-budget-saturation-does-not-revive-revoked-records", delegate {
            var p = New(); var actor = new AIActor(); p.FixtureEnemy(17, actor, 2);
            for (int i = 0; i < 300; i++) Play(actor, 3);
            EtgMultiplayer.EtgMultiplayerPlugin.EnemyEnableHook(actor);
            Require(((Array)Invoke(p, "CopyAuthoredAudioEnemyObservations")).Length == 0);
            Play(actor, 3); Array a = (Array)Invoke(p, "CopyAuthoredAudioEnemyObservations");
            Require(a.Length == 1 && (ulong)Value(a, 0, "sequence") == 301 && Copy(p).Length == 256);
        });
        Test("enemy-owner-clear-and-recovery-do-not-republish-old-history", delegate {
            var p = New(); var actor = new AIActor(); p.FixtureEnemy(17, actor, 2); Play(actor, 3);
            Invoke(p, "ClearAuthoredAudioCapture");
            Require(((Array)Invoke(p, "CopyAuthoredAudioEnemyObservations")).Length == 0);
            Play(actor, 3); Array a = (Array)Invoke(p, "CopyAuthoredAudioEnemyObservations");
            Require(a.Length == 1 && (ulong)Value(a, 0, "sequence") == 2);
        });
        Test("enemy-owner-not-inferred-after-native-late-registration", delegate {
            var p = New(); var actor = new AIActor();
            AkSoundEngine.during = delegate { p.FixtureEnemy(17, actor, 2); };
            Play(actor, 3);
            Require(Copy(p).Length == 1 && ((Array)Invoke(p, "CopyAuthoredAudioEnemyObservations")).Length == 0);
        });
        Test("enemy-owner-conflicting-roster-added-during-native-call", delegate {
            var p = New(); var actor = new AIActor(); p.FixtureEnemy(17, actor, 2);
            AkSoundEngine.during = delegate { p.FixtureEnemy(18, actor, 2); };
            Play(actor, 3);
            Require(AkSoundEngine.calls == 1 && Copy(p).Length == 0 && (long)Get(p, "authoredAudioRefused") == 1);
        });
        foreach (string part in new[] { "actor", "source", "emitter" })
        {
            string key = part;
            Test("enemy-owner-unity-destroyed-during-native-" + key, delegate {
                var p = New(); var actor = new AIActor(); var source = new tk2dSpriteAnimator { aiActor = actor };
                p.FixtureEnemy(17, actor, 2);
                AkSoundEngine.during = delegate {
                    if (key == "actor") actor.destroyed = true;
                    if (key == "source") source.destroyed = true;
                    if (key == "emitter") source.emitter.destroyed = true;
                };
                Play(source, 1);
                Require(AkSoundEngine.calls == 1 && Copy(p).Length == 0 && (long)Get(p, "authoredAudioRefused") == 1);
            });
            Test("enemy-owner-unity-destroyed-retained-" + key, delegate {
                var p = New(); var actor = new AIActor(); var source = new tk2dSpriteAnimator { aiActor = actor };
                p.FixtureEnemy(17, actor, 2); Play(source, 1);
                if (key == "actor") actor.destroyed = true;
                if (key == "source") source.destroyed = true;
                if (key == "emitter") source.emitter.destroyed = true;
                Require(((Array)Invoke(p, "CopyAuthoredAudioEnemyObservations")).Length == 0);
            });
        }
        foreach (string change in new[] { "instance", "host" })
        {
            string changed = change;
            Test("retained-observations-revoked-after-" + changed, delegate {
                var p = New(); Play(new tk2dSpriteAnimator(), 1);
                if (changed == "instance") EtgMultiplayer.EtgMultiplayerPlugin.Instance = new EtgMultiplayer.EtgMultiplayerPlugin();
                else Set(p, "hosting", false);
                Require(Copy(p).Length == 0);
            });
        }
        RunEmitterCases();
        RunQuarantineAudioCases();
        RunListenerCases();
        RunOrderCases();
#if AUTHORED_AUDIO_JOURNAL
        RunJournalCases();
#endif
#if AUTHORED_AUDIO_TRANSPORT
        RunTransportCases();
#endif
#if AUTHORED_AUDIO_PLAYBACK
        RunPlaybackCases();
        RunLifecycleCases();
        RunRecoveryCases();
#if AUTHORED_AUDIO_CHILD
        RunAudioChildCases();
#endif
        // #257 lane 257-a1: install the gun/duck capture hooks once, after the enemy hooks above,
        // then register the residual groups. A missing shape is reported as capability=0 and the
        // dependent group turns BLOCKED instead of silently passing.
        MethodInfo installGun = Plugin.GetMethod("InstallAuthoredAudioGunCaptureHooks", Private);
        if (installGun != null)
        {
            try { installGun.Invoke(initial, new object[] { new Harmony("etgm.audio-gun.tests") }); }
            catch (Exception e) { Console.WriteLine("GUN_HOOK_ERROR " + e.GetType().Name + ": " + e.Message); }
        }
        RegisterResidualTests();
#endif
#if AUTHORED_AUDIO_FREEZE_DEATH
        RunFreezeDeathAudioCases();
#endif
#if ENEMY_AUDIO_R3
        RunEnemyAudioR3Cases();
#endif
        Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures
            + " skipped=" + residualSkipped + " blocked=" + residualBlocked
            + " uncovered=" + residualUncovered
            + " only=" + (residualOnly == null ? "all" : residualOnly)
            + " nativeUnityExecution=false");
        return failures == 0 && residualBlocked == 0 && residualUncovered == 0 ? 0 : 1;
    }
}
