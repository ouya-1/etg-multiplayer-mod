using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public string name;
        public bool destroyed;
        public static bool operator ==(Object left, Object right)
        {
            bool leftNull = ReferenceEquals(left, null) || left.destroyed;
            bool rightNull = ReferenceEquals(right, null) || right.destroyed;
            return leftNull || rightNull ? leftNull == rightNull : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return base.GetHashCode(); }
        public int GetInstanceID() { return GetHashCode(); }
        public static void Destroy(Object value) { value.destroyed = true; }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public class GameObject : Object
    {
        private readonly Dictionary<Type, object> components = new Dictionary<Type, object>();
        public Transform transform;
        public bool activeInHierarchy = true;
        public bool pooled;
        public int scans, componentReads;
        public GameObject(string value) { name = value; transform = Add(new Transform()); }
        public T Add<T>(T component) where T : Component
        { component.gameObject = this; components[typeof(T)] = component; return component; }
        public T GetComponent<T>() where T : class
        {
            componentReads++;
            foreach (object component in components.Values) if (component is T) return component as T;
            return null;
        }
        public T GetComponentInParent<T>() where T : class { return GetComponent<T>(); }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        { scans++; return new T[] { transform as T }; }
    }
    public class Transform : Component
    {
        public Transform parent;
        public Vector3 position, localPosition, localScale;
        public Quaternion localRotation;
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static bool operator ==(Vector3 left, Vector3 right) { return left.Equals(right); }
        public static bool operator !=(Vector3 left, Vector3 right) { return !left.Equals(right); }
        public override bool Equals(object other) { return base.Equals(other); }
        public override int GetHashCode() { return base.GetHashCode(); }
        public string ToString(string format) { return x.ToString(format); }
    }
    public struct Quaternion
    {
        public static Quaternion identity { get { return new Quaternion(); } }
        public Vector3 eulerAngles { get { return new Vector3(); } }
        public static bool operator ==(Quaternion left, Quaternion right) { return left.Equals(right); }
        public static bool operator !=(Quaternion left, Quaternion right) { return !left.Equals(right); }
        public override bool Equals(object other) { return base.Equals(other); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    public class Renderer : Component { public bool enabled = true; }
    public static class Time { public static float unscaledTime; }
    public class AnimationClip : Object
    {
        public int samples;
        public void SampleAnimation(GameObject target, float time) { samples++; target.transform.localPosition = new Vector3(time, 0, 0); }
    }
    public class AnimationState { public AnimationClip clip = new AnimationClip { name = "fire" }; }
    public class Animation : Component
    {
        public AnimationState state = new AnimationState();
        public AnimationState this[string key] { get { return state; } }
    }
}
public static class BraveTime { public static float DeltaTime; }
public class BroController : Component
{
    public GameObject enrageVfx, overheadVfx;
    public Transform enrageVfxTransform;
    public bool m_isEnraged;
    public GameObject m_overheadVfxInstance;
    public float m_overheadVfxTimer;
}
public class tk2dBaseSprite : Component
{
    public float HeightOffGround;
    public Renderer renderer = new Renderer();
    public void AttachRenderer(tk2dBaseSprite sprite) { }
}
public class tk2dSpriteAnimationClip
{
    public enum WrapMode { Loop, LoopSection, Once }
    public string name;
    public float fps = 10f;
    public object[] frames;
    public int loopStart;
    public WrapMode wrapMode;
    public float BaseClipLength { get { return frames.Length / fps; } }
}
public class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
public class tk2dSpriteAnimator : Component
{
    public bool MuteAudio;
    public bool enabled = true;
    public bool Playing = true;
    public tk2dSpriteAnimationClip CurrentClip;
    public tk2dSpriteAnimation Library;
    public int endCalls, frameReads;
    public string ended;
    private Action onDestroy;
    public bool deferNextStartClip;
    public int VisibleFrame;
    public float clipTime = 2f;
    public float ClipTimeSeconds
    {
        get { return clipTime / (CurrentClip == null ? 10f : CurrentClip.fps); }
        set { clipTime = value * (CurrentClip == null ? 10f : CurrentClip.fps); }
    }
    public int CurrentFrame
    {
        get
        {
            frameReads++;
            if (CurrentClip == null || CurrentClip.frames == null) return 2;
            int frame = (int)(ClipTimeSeconds * CurrentClip.fps);
            if (CurrentClip.wrapMode == tk2dSpriteAnimationClip.WrapMode.LoopSection && frame >= CurrentClip.loopStart)
                return CurrentClip.loopStart + (frame - CurrentClip.loopStart) % (CurrentClip.frames.Length - CurrentClip.loopStart);
            return Math.Min(frame, CurrentClip.frames.Length - 1);
        }
    }
    public tk2dSpriteAnimationClip GetClipByName(string name)
    {
        if (Library != null) foreach (var clip in Library.clips) if (clip.name == name) return clip;
        return null;
    }
    public void Play(tk2dSpriteAnimationClip clip, float time, float fps, bool skipEvents = false)
    {
        if (time == 0f && CurrentClip == clip && Playing) return;
        Playing = true;
        CurrentClip = clip; ClipTimeSeconds = time;
        if (clip.frames != null) VisibleFrame = (int)clipTime % clip.frames.Length;
    }
    public void SetFrame(int frame, bool triggerEvent) { VisibleFrame = frame % CurrentClip.frames.Length; }
    public void Start()
    {
        if (!deferNextStartClip && Library != null && CurrentClip != Library.clips[0])
            Play(Library.clips[0], 0f, Library.clips[0].fps);
        deferNextStartClip = false;
    }
    public void Stop() { Playing = false; }
    public bool IsPlaying(string clip) { return Playing && CurrentClip != null && CurrentClip.name == clip; }
    public void PlayAndDestroyObject(string clip, Action onDestroy = null)
    { endCalls++; ended = clip; this.onDestroy = onDestroy; CurrentClip = GetClipByName(clip); ClipTimeSeconds = 0f; Playing = true; }
    public void UpdateAnimation(float deltaTime)
    {
        if (!Playing) return;
        ClipTimeSeconds += deltaTime;
        if (CurrentClip != null && CurrentClip.frames != null) VisibleFrame = CurrentFrame;
        if (CurrentClip != null && CurrentClip.wrapMode == tk2dSpriteAnimationClip.WrapMode.Once
            && ClipTimeSeconds >= CurrentClip.BaseClipLength && endCalls > 0)
        {
            Playing = false;
            if (onDestroy != null) onDestroy();
            SpawnManager.Despawn(gameObject);
        }
    }
}
public class DirectionalAnimation
{
    public enum DirectionType { None, Single }
    public DirectionType Type = DirectionType.Single;
    public string name;
    public DirectionalAnimation GetInfo(float facing, bool frameUpdate) { return this; }
}
public class AIAnimator : Component
{
    public class NamedDirectionalAnimation { public string name; public DirectionalAnimation anim; }
    public class NamedVfx { public string name; public object vfxPool; }
    public List<NamedDirectionalAnimation> OtherAnimations = new List<NamedDirectionalAnimation>();
    public List<NamedVfx> OtherVFX = new List<NamedVfx>();
    public tk2dSpriteAnimator spriteAnimator;
    public bool enabled = true, LockFacingDirection;
    public float FacingDirection;
    public string OverrideIdleAnimation, OverrideMoveAnimation;
    public int plays, ends, playingReads;
    public bool IsPlaying(string clip) { playingReads++; return spriteAnimator.IsPlaying(clip); }
    public bool PlayUntilFinished(string clip, bool suppressHitStates) { plays++; spriteAnimator.CurrentClip = new tk2dSpriteAnimationClip { name = clip }; return true; }
    public bool PlayUntilCancelled(string clip, bool suppressHitStates) { return PlayUntilFinished(clip, suppressHitStates); }
    public void EndAnimation() { ends++; spriteAnimator.CurrentClip = null; }
    public void EndAnimationIf(string clip) { if (IsPlaying(clip)) EndAnimation(); }
    public string playingVfx, stoppedVfx;
    public void PlayVfx(string key) { playingVfx = key; }
    public void StopVfx(string key) { stoppedVfx = key; playingVfx = null; }
}
public class AIBulletBank
{
    public Animation animation;
    public Animation GetUnityAnimation() { return animation; }
}
public class AIActor : Component
{
    public string EnemyGuid = "c367f00240a64d5d9f3c26484dc35833";
    public tk2dBaseSprite sprite;
    public tk2dSpriteAnimator spriteAnimator;
    public AIAnimator aiAnimator;
    public GameObject ShadowObject;
    public AIShooter aiShooter;
    public AIBulletBank bulletBank;
    public int effectCalls;
    public GameObject lastEffect;
    public GameObject PlayEffectOnActor(GameObject prefab, Vector3 offset, bool attached, bool middle)
    {
        effectCalls++; lastEffect = new GameObject("face");
        tk2dSpriteAnimator source = prefab.GetComponent<tk2dSpriteAnimator>();
        lastEffect.Add(new tk2dSpriteAnimator { Library = source == null ? null : source.Library,
            CurrentClip = source == null ? null : source.CurrentClip, ClipTimeSeconds = 0f });
        return lastEffect;
    }
}
public class AIShooter { public Gun CurrentGun; }
public class Gun { public tk2dBaseSprite sprite; }
public static class SpawnManager
{
    public static int despawns;
    public static GameObject SpawnVFX(GameObject prefab, Vector3 position, Quaternion rotation)
    { GameObject result = new GameObject("aura"); result.Add(new tk2dBaseSprite()); return result; }
    public static void Despawn(GameObject instance)
    {
        despawns++;
        if (instance.pooled)
        {
            tk2dSpriteAnimator animator = instance.GetComponent<tk2dSpriteAnimator>();
            if (animator != null) animator.Stop();
            instance.activeInHierarchy = false;
        }
        else instance.destroyed = true;
    }
}
namespace EtgMultiplayer
{
    public static class AccessTools
    {
        public static FieldInfo Field(Type type, string name)
        { return type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic); }
    }
    public static class WireProtocol { public const uint Magic = 0x4d475445; }
    public static class BossChildrenWire
    {
        public static uint Key(string name) { return name == "fire" ? 1u : name == "dive" ? 2u : 99u; }
    }
#if !TWINS_ENRAGE
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = 255;
        private const string MeduziMuzzleGuid = "c367f00240a64d5d9f3c26484dc35833";
        private sealed class EnemyState { public AIActor actor; }
        private sealed class BossChildView { public string path; public tk2dBaseSprite sprite; }
        private sealed class BossChildren { public AIActor actor; public Dictionary<uint, BossChildView> parts = new Dictionary<uint, BossChildView>(); }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private bool HasLiveBosses { get { return enemyStates.Count != 0; } }
        private Dictionary<int, EnemyState> hostBossCandidates { get { return enemyStates; } }
        private bool clientMeduziIntroStarted;
        private int clientMeduziIntroId;
        private void EndClientMeduziIntro() { clientMeduziIntroStarted = false; }
        private readonly Dictionary<int, BossChildren> bossChildren = new Dictionary<int, BossChildren>();
        private readonly List<string> logs = new List<string>();
        private bool hosting, IsClient = true;
        private static EtgMultiplayerPlugin Instance;
        private int sent;
        private uint meduziSequence;
        private const byte MsgMeduziAnimation = MeduziPresentationWire.AnimationMessage;
        private void LogBoth(string text) { logs.Add(text); }
        private bool BroadcastWorldPacket(byte[] packet) { sent++; return true; }
        private bool IsEnemyTombstoned(int id) { return false; }
        private bool TryGetBossChildrenActor(int id, out AIActor actor)
        { EnemyState state; actor = enemyStates.TryGetValue(id, out state) ? state.actor : null; return actor != null; }
        private bool TryFindEnemyActor(AIActor actor, out int id) { id = 1; return enemyStates[1].actor == actor; }
        private static int MeduziVfxLiveCount(object pool) { return 0; }
        private static AIActor Actor()
        {
            GameObject root = new GameObject("actor");
            AIActor actor = root.Add(new AIActor());
            actor.sprite = root.Add(new tk2dBaseSprite());
            actor.spriteAnimator = root.Add(new tk2dSpriteAnimator());
            actor.aiAnimator = root.Add(new AIAnimator { spriteAnimator = actor.spriteAnimator });
            actor.aiAnimator.OtherAnimations.Add(new AIAnimator.NamedDirectionalAnimation { name = "fire", anim = new DirectionalAnimation { name = "fire" } });
            actor.spriteAnimator.Library = new tk2dSpriteAnimation { clips = new[] { new tk2dSpriteAnimationClip { name = "fire" } } };
            actor.bulletBank = new AIBulletBank { animation = root.Add(new Animation()) };
            return actor;
        }
        private static int failures, assertions;
        private static void Check(bool condition, string name)
        { assertions++; if (!condition) { failures++; Console.WriteLine("FAIL: " + name); } }
        private static EtgMultiplayerPlugin Boss()
        {
            Time.unscaledTime = 10f; BraveTime.DeltaTime = 0f;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            AIActor actor = Actor();
            var facePrefab = new GameObject("face-prefab");
            var hold = new tk2dSpriteAnimationClip { name = "rage_face_vfx", frames = new object[11], fps = 11f,
                wrapMode = tk2dSpriteAnimationClip.WrapMode.LoopSection, loopStart = 9 };
            var exit = new tk2dSpriteAnimationClip { name = "rage_face_vfx_out", frames = new object[5], fps = 12f,
                wrapMode = tk2dSpriteAnimationClip.WrapMode.Once };
            facePrefab.Add(new tk2dSpriteAnimator { CurrentClip = hold, Library = new tk2dSpriteAnimation { clips = new[] { hold, exit } } });
            actor.gameObject.Add(new BroController { enrageVfx = new GameObject("aura-prefab"), overheadVfx = facePrefab, enrageVfxTransform = actor.transform });
            plugin.enemyStates[1] = new EnemyState { actor = actor };
            plugin.HandleBossActorVisual(BossActorVisualWire.Build(1, true, 1, 1, ProtocolRevision, 1, 0f, 0f));
            plugin.TickClientBossActorVisuals();
            return plugin;
        }
        private void Advance(float wall, float game)
        { Time.unscaledTime += wall; BraveTime.DeltaTime = game; TickClientBossActorVisuals(); }
        private static void BossCases()
        {
            EtgMultiplayerPlugin paused = Boss();
            GameObject face = paused.bossActorVisuals[1].overhead;
            GameObject aura = paused.bossActorVisuals[1].body;
            paused.Advance(20f, 0f);
            Check(paused.bossActorVisuals[1].overhead == face, "pause preserves face after twenty wall seconds");
            Check(face.GetComponent<tk2dSpriteAnimator>().endCalls == 0, "pause never starts out animation");
            paused.Advance(1f, .5f); paused.Advance(1f, .5f); paused.Advance(1f, .5f);
            Check(paused.bossActorVisuals[1].overhead == face, "slow motion preserves strict 1.5 game second threshold");
            paused.Advance(.1f, .01f);
            Check(face.GetComponent<tk2dSpriteAnimator>().ended == "rage_face_vfx_out", "face exits after more than 1.5 game seconds");
            paused.Advance(5f, 5f);
            paused.HandleBossActorVisual(BossActorVisualWire.Build(1, true, 1, 2, ProtocolRevision));
            paused.Advance(0f, 0f);
            Check(paused.bossActorVisualOverheadSpawned == 1 && paused.bossActorVisualBodySpawned == 1 && face.GetComponent<tk2dSpriteAnimator>().endCalls == 1, "finished face and aura never respawn on repeated active state");
            Check(paused.bossActorVisuals[1].body == aura && !aura.destroyed, "body aura survives face exit");
            paused.HandleBossActorVisual(BossActorVisualWire.Build(1, false, 1, 3, ProtocolRevision));
            Check(aura.destroyed && !paused.bossActorVisuals[1].active, "deactivation despawns aura");
            paused.HandleBossActorVisual(BossActorVisualWire.Build(1, true, 1, 4, ProtocolRevision, 1, 0f, 0f));
            paused.Advance(.5f, .5f);
            Check(paused.bossActorVisuals[1].overhead != null, "new activation resets timer");
            paused.ClearBossActorVisuals();
            Check(paused.bossActorVisuals.Count == 0, "clear retires visual state");
            EtgMultiplayerPlugin normal = Boss();
            normal.Advance(.5f, .5f); normal.Advance(.5f, .5f); normal.Advance(.5f, .5f);
            Check(normal.bossActorVisuals[1].overhead != null, "normal speed retains face at exact threshold");
            normal.Advance(.01f, .01f);
            Check(normal.bossActorVisuals[1].overhead.GetComponent<tk2dSpriteAnimator>().endCalls == 1, "normal speed starts face exit beyond threshold");
            EtgMultiplayerPlugin slow = Boss();
            for (int frame = 0; frame < 6; frame++) slow.Advance(1f, .25f);
            Check(slow.bossActorVisuals[1].overhead != null, "slow motion alone preserves face after six wall seconds and 1.5 game seconds");
            slow.Advance(.1f, .025f);
            Check(slow.bossActorVisuals[1].overhead.GetComponent<tk2dSpriteAnimator>().endCalls == 1, "slow motion alone starts face exit beyond game threshold");
            EtgMultiplayerPlugin removed = Boss();
            GameObject removedFace = removed.bossActorVisuals[1].overhead;
            removed.enemyStates.Clear(); removed.Advance(0f, 0f);
            Check(removedFace.destroyed && removed.bossActorVisuals.Count == 0, "enemy removal clears face and stale state");
        }
        private static void MeduziCases(bool trace)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin(); Instance = plugin;
            AIActor actor = Actor(); plugin.enemyStates[1] = new EnemyState { actor = actor };
            actor.transform.localPosition = new Vector3(1f, 0f, 0f);
            Time.unscaledTime = 10f;
            plugin.hosting = true;
            MeduziUnityAnimationSamplePostfix(new AnimationClip { name = "MeduziFireLeft" }, actor.gameObject, .25f);
            Check(plugin.sent == 1, "host sampling command remains enabled");
            Check(plugin.logs.Exists(delegate(string text) { return text.StartsWith("meduzi animation host id="); }) == trace, "host sample log follows switch");
            Check(actor.gameObject.scans == (trace ? 1 : 0), "Unity diagnostic gate precedes hierarchy scan");
            Check(plugin.meduziUnityPoses.Count == (trace ? 1 : 0), "disabled Unity trace retains no transform arrays");
            Check(plugin.logs.Exists(delegate(string text) { return text.StartsWith("meduzi unity pose"); }) == trace, "Unity pose log follows switch");
            plugin.logs.Clear(); plugin.hosting = false;
            MeduziAnimationSample unity = new MeduziAnimationSample { kind = MeduziPresentationWire.UnityAnimation, direction = 1, time = .4f, receivedAt = Time.unscaledTime };
            Check(plugin.TryApplyMeduziAnimation(1, actor, unity) && unity.applied && actor.bulletBank.animation.state.clip.samples == 1, "Unity playback samples once with either switch value");
            plugin.TryApplyMeduziAnimation(1, actor, unity);
            Check(actor.bulletBank.animation.state.clip.samples == 1, "Unity sample is not replayed");
            Check(plugin.logs.Exists(delegate(string text) { return text.StartsWith("meduzi animation client kind=unity"); }) == trace, "client sample log follows switch");
            MeduziAnimationSample body = new MeduziAnimationSample { name = "fire" };
            actor.spriteAnimator.CurrentClip = new tk2dSpriteAnimationClip { name = "fire" };
            int reads = actor.spriteAnimator.frameReads;
            int componentReads = actor.gameObject.componentReads;
            plugin.LogMeduziBodyFrame(1, actor, body);
            Check(actor.spriteAnimator.frameReads - reads == (trace ? 1 : 0) && actor.gameObject.componentReads == componentReads, "body logger skips frame and renderer work while disabled");
            Check(plugin.logs.Exists(delegate(string text) { return text.StartsWith("meduzi animation frame"); }) == trace, "body detail log follows switch");
            plugin.logs.Clear();
            plugin.ApplyMeduziBodyCommand(1, actor, MeduziPresentationWire.BodyCancelled, 1, 0, 1);
            Check(actor.spriteAnimator.MuteAudio, "dedicated body owns a muted root during replay");
            actor.aiAnimator.OtherVFX.Add(new AIAnimator.NamedVfx { name = "spin_vfx" });
            uint spinKey = BossChildrenWire.Key("spin_vfx");
            plugin.ApplyMeduziBodyCommand(1, actor, MeduziPresentationWire.VfxPlay, 0, 0f, spinKey);
            Check(actor.aiAnimator.playingVfx == "spin_vfx", "spin command plays authored OtherVFX name");
            plugin.ApplyMeduziBodyCommand(1, actor, MeduziPresentationWire.VfxStop, 0, 0f, spinKey);
            Check(actor.aiAnimator.stoppedVfx == "spin_vfx" && actor.aiAnimator.playingVfx == null, "spin command stops same OtherVFX name");
            MeduziBodyReplay replay = plugin.meduziBodyReplays[1];
            Check(actor.aiAnimator.plays == 1 && replay.name == "fire", "body command plays with either switch value");
            int bodyPlayingReads = actor.aiAnimator.playingReads;
            plugin.TickMeduziBodyAnimations();
            Check(actor.aiAnimator.plays == 1 && actor.aiAnimator.playingReads - bodyPlayingReads == (trace ? 1 : 0),
                "body diagnostic tick queries playback only while tracing without restarting it");
            Check((replay.tracedAt > 0) == trace, "client diagnostic cadence is untouched while disabled");
            plugin.ApplyMeduziBodyCommand(1, actor, MeduziPresentationWire.BodyEnd, 0, 0, 0);
            Check(actor.aiAnimator.ends == 1 && replay.name == "fire", "BodyEnd semantics and retained name unchanged");
            Time.unscaledTime += .1f; plugin.logs.Clear(); plugin.TickMeduziBodyAnimations();
            Check(plugin.logs.Exists(delegate(string text) { return text.StartsWith("meduzi animation frame"); }) == trace, "post-end detail work follows switch");
            plugin.hosting = true; replay.tracedAt = -100f;
            int playingReads = actor.aiAnimator.playingReads;
            plugin.CaptureMeduziBodyAnimatorState(1, actor);
            Check(actor.aiAnimator.playingReads - playingReads == (trace ? 1 : 0), "host diagnostic branch skips IsPlaying while disabled");
            Check(plugin.sent == 2, "host facing command still sent while trace disabled");
            plugin.logs.Clear();
            plugin.ApplyMeduziBodyCommand(1, actor, MeduziPresentationWire.BodyFinished, 0, 0, 99);
            Check(plugin.logs.Exists(delegate(string text) { return text.Contains("missing authored clip"); }), "missing clip error remains enabled");
            plugin.hosting = false;
            MeduziAnimationSample dive = new MeduziAnimationSample { kind = MeduziPresentationWire.UnderwaterDisappear, receivedAt = Time.unscaledTime };
            Dictionary<int, MeduziAnimationSample> pending = new Dictionary<int, MeduziAnimationSample>(); pending[1] = dive;
            plugin.TickMeduziAnimationSamples(pending);
            Check(dive.applied && dive.observedClip && !dive.completed, "underwater playback and observation remain enabled");
            actor.spriteAnimator.CurrentClip = new tk2dSpriteAnimationClip { name = "idle" };
            Time.unscaledTime += .1f; plugin.TickMeduziAnimationSamples(pending);
            Check(dive.completed && pending.Count == 0, "underwater completion and retirement remain enabled");
        }
        private static void MeduziVisualCases(bool trace)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            AIActor actor = Actor(); Time.unscaledTime = 10f;
            actor.spriteAnimator.CurrentClip = new tk2dSpriteAnimationClip { name = "fire" };
            plugin.TraceMeduziVisualBody(1, actor);
            Check(plugin.meduziBodyTraceAt.Count == (trace ? 1 : 0), "visual diagnostic gate precedes cadence update and new sample");
            Check(plugin.logs.Exists(delegate(string text) { return text.StartsWith("meduzi animation frame"); }) == trace, "visual detail output follows switch");
        }
        public static int Main(string[] arguments)
        {
            if (arguments[0] == "boss") BossCases();
            else if (arguments[0] == "meduzi-visual") MeduziVisualCases(arguments[1] == "1");
            else MeduziCases(arguments[1] == "1");
            Console.WriteLine(arguments[0] + " " + arguments[1] + ": " + assertions + " checks, " + failures + " failures; CLR stand-ins, no Unity execution");
            return failures == 0 ? 0 : 1;
        }
    }
#endif
}
