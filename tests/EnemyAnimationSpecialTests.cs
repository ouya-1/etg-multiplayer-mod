using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime = 1f, unscaledDeltaTime; }
    public static class Mathf
    {
        public static int Clamp(int value, int min, int max) { return Math.Max(min, Math.Min(max, value)); }
        public static int Abs(int value) { return Math.Abs(value); }
        public static float Min(float left, float right) { return Math.Min(left, right); }
    }
    public struct Vector2
    {
        public float x, y;
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2 { x = left.x-right.x, y = left.y-right.y }; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }
}
public class GameObject { public bool activeSelf; public void SetActive(bool value) { activeSelf = value; } }
public class Transform { public Vector3 position; }
public class Renderer { public bool enabled; }
public class HealthHaver { public bool HasHealthBar, IsBoss; }
public static class BraveTime { public static float DeltaTime = 0.1f; }
public static class GameManager { public static float INVARIANT_DELTA_TIME = 0.1f; }
public class BlackPhantomProperties { public float LocalTimeScaleMultiplier = 1f; }
public class NetworkEnemyReplica { public bool engaged; internal EtgMultiplayer.ReplicaRootPlayback rootPlayback; }
internal static class CompanionAdmission { internal static bool ActorIsCompanion(AIActor actor) { return false; } }
public class PositionSampleHistory { public PositionSampleHistory(float interval) { } public void Add(float x, float y, float time, uint seq) { } }
public class AIBeamShooter { }
public class AIActor
{
    public bool IsBlackPhantom;
    public BlackPhantomProperties BlackPhantomProperties = new BlackPhantomProperties();
    public bool procedurallyOutlined;
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public GameObject gameObject = new GameObject(); public Transform transform = new Transform(); public HealthHaver healthHaver = new HealthHaver();
    public tk2dSpriteAnimator animator;
    public void SetOutlines(bool value) { }
    public tk2dSpriteAnimator spriteAnimator { get { return animator; } }
    public AIAnimator aiAnimator;
    public T GetComponent<T>() where T : class { return animator as T; }
    public T GetComponentInChildren<T>() where T : class { return animator as T; }
    public int GetInstanceID() { return GetHashCode(); }
}
public class AIAnimator : AIActor
{
    public bool enabled, idle;
    public string OverrideIdleAnimation, OverrideMoveAnimation;
    public bool IsIdle() { return idle; }
}
public class AIShooter { }
public static class SpriteOutlineManager { public static bool HasOutline(tk2dBaseSprite sprite) { return false; } }
public class SpectreTeleportBehavior { public float HauntDistance = 5f; }
public static class BraveMathCollege
{
    public static Vector2 DegreesToVector(float angle, float distance)
    { double radians = angle * Math.PI / 180d; return new Vector2 { x = (float)Math.Cos(radians)*distance, y = (float)Math.Sin(radians)*distance }; }
}
public class tk2dSpriteCollectionData { public object[] spriteDefinitions = new object[16]; }
public class tk2dSpriteAnimationFrame {
    public enum OutlineModifier { None, TurnOn, TurnOff }
    public bool triggerEvent;
    public OutlineModifier eventOutline;
    public tk2dSpriteCollectionData spriteCollection; public int spriteId;
}
public class tk2dSpriteAnimationClip
{
    public enum WrapMode { Loop, Once, PingPong, RandomFrame, LoopSection, RandomLoop, LoopFidget }
    public WrapMode wrapMode; public tk2dSpriteAnimationFrame[] frames; public int loopStart; public float fps = 10f; public string name;
}
public class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
public class tk2dBaseSprite
{
    public GameObject gameObject; public int spriteId, depthUpdates; public bool FlipX;
    public Renderer renderer = new Renderer(); public tk2dSpriteCollectionData Collection;
    public void UpdateZDepth() { depthUpdates++; }
    public void SetSprite(tk2dSpriteCollectionData collection, int id) { Collection = collection; spriteId = id; }
}
public class tk2dSpriteAnimator
{
    public AIActor aiActor;
    public bool ignoreTimeScale, maximumDeltaOneFrame;
    public float OverrideTimeScale = -1f;
    public GameObject gameObject; public tk2dSpriteAnimation Library; public tk2dSpriteAnimationClip CurrentClip;
    public bool enabled = true, Playing, Paused, playAutomatically, deferNextStartClip, MuteAudio, alwaysUpdateOffscreen;
    public Action<tk2dSpriteAnimator, tk2dSpriteAnimationClip> OnPlayAnimationCalled, AnimationCompleted;
    public Action<tk2dSpriteAnimator, tk2dSpriteAnimationClip, int> AnimationEventTriggered;
    public float clipTime, ClipFps; public int plays, eventfulPlays, shownFrame;
    public int CurrentFrame { get { return CurrentClip.wrapMode == tk2dSpriteAnimationClip.WrapMode.Once ? Math.Min((int)clipTime, CurrentClip.frames.Length) : (int)clipTime % CurrentClip.frames.Length; } }
    public void Play(tk2dSpriteAnimationClip clip, float start, float fps, bool skipEvents = false)
    {
        if (start == 0f && Playing && clip == CurrentClip) return;
        CurrentClip = clip; ClipFps = fps > 0f ? fps : clip.fps; clipTime = start * ClipFps; shownFrame = CurrentFrame; Playing = true; plays++;
        if (!skipEvents) eventfulPlays++;
    }
    public void SetFrame(int frame, bool events) { shownFrame = frame; }
    public void Pause() { Paused = true; } public void Resume() { Paused = false; } public void Stop() { Playing = false; }
    public void Tick(float dt)
    {
        if (!Playing || Paused) return;
        clipTime += dt * CurrentClip.fps;
        if (CurrentClip.wrapMode == tk2dSpriteAnimationClip.WrapMode.Once && CurrentFrame >= CurrentClip.frames.Length) Stop();
        shownFrame = Math.Min(CurrentFrame, CurrentClip.frames.Length - 1);
    }
}
namespace EtgMultiplayer
{
    public static class WireProtocol { public const uint Magic = 0x4d475445; public const int MaxInnerPayload = 1164; }
    public partial class EtgMultiplayerPlugin
    {
        private void ReleaseMeduziRootAudio(int id) { }
        private bool ApplyMeduziRootFrame(int id, EnemyState state, tk2dSpriteAnimator animator,
            tk2dSpriteAnimationClip clip)
        {
            throw new InvalidOperationException("Meduzi requires the dedicated animation sync suite.");
        }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly List<EnemySample> enemySamplePool = new List<EnemySample>();
        private readonly Dictionary<int, PendingEnemyPose> pendingEnemyPoses = new Dictionary<int, PendingEnemyPose>();
        private readonly Dictionary<int, object> pendingEnemySpawns = new Dictionary<int, object>();
        private readonly HashSet<int> missingEnemyIds = new HashSet<int>();
        private const int MaxPendingEnemyPoses = 4096, MaxMissingEnemyIds = 1024, MsgEnemySnap = 0x10;
        private bool listenFailed, sessionStarted = true;
        private int snapRxCount, snapInvalidCount, enemyPoseRejects, enemyMissingClears, enemyStaleRejects, unseenSnapWarnings;
        private int replicaAnimatorLookups, replicaAnimatorEnabled, replicaFrameNudges, enemyBodyFrameInvalid;
        private float enemyBodyDiagAt, enemySubPartsLogTimer, enemySubPartsLastSample;
        private readonly HashSet<int> enemyBodyDiagReported = new HashSet<int>();
        private int hostFloorCounter = 1, enemySubPartsMissing;
        private readonly List<int> scepters = new List<int>(); private readonly List<byte> tarnisherParts = new List<byte>();
        private sealed class SubPartView { }
        private void QueueToadieScepterRecord(int id, AIActor actor) { scepters.Add(id); }
        private bool BindEnemySubPartView(int id, AIActor actor, out SubPartView view) { view = new SubPartView(); return true; }
        private void QueueEnemySubPartRecord(ushort id, byte part, SubPartView view, bool vfx) { tarnisherParts.Add(part); }
        private void LogEnemySubParts() { } private void FlushEnemySubPartsBatch() { } private void PruneEnemySubPartViews() { }
        private static bool IsFinite(float value) { return !float.IsInfinity(value) && !float.IsNaN(value); }
        private bool IsEnemyTombstoned(int id) { return false; } private float SampleArrivalTime() { return Time.unscaledTime; }
        private void ProfileEntityRecords(int count) { } private void ProfileInvalidPacket(int type) { } private void ProfileMergedSample() { }
        private void ProfileStaleSample(int count) { } private void LogBoth(string text) { }
        private static int failures, checks;
        private static void Check(bool ok, string name) { checks++; if (!ok) failures++; Console.WriteLine((ok ? "PASS " : "FAIL ") + name); }
        private static tk2dSpriteAnimationClip Clip(tk2dSpriteAnimationClip.WrapMode mode, params int[] sprites)
        {
            var collection = new tk2dSpriteCollectionData();
            return new tk2dSpriteAnimationClip { wrapMode = mode, frames = Array.ConvertAll(sprites,
                id => new tk2dSpriteAnimationFrame { spriteId = id, spriteCollection = collection }) };
        }
        private void Receive(uint sequence, byte clip, byte frame, float fps = 10f)
        {
            EnemyGunPose emptyPose = new EnemyGunPose();
            int recSize = EnemySnapWire.RecordSizeFor(255, 0f, emptyPose, 0, fps, 1f);
            var packet = new byte[EnemySnapWire.HeaderSize + recSize];
            packet[4] = MsgEnemySnap;
            packet[6] = 1;
            ProjectileWire.WriteUInt32(packet, 8, sequence);
            EnemySnapWire.WriteRecord(packet, EnemySnapWire.HeaderSize, 1, 0, 0, 0, clip, frame, 255, 0f, emptyPose, 0, fps, 1f);
            HandleEnemySnap(packet);
        }
        private void Met()
        {
            var state = enemyStates[1] = new EnemyState { actor = new AIActor(), replica = new NetworkEnemyReplica() };
            var sprite = new tk2dBaseSprite { gameObject = state.actor.gameObject };
            var once = Clip(tk2dSpriteAnimationClip.WrapMode.Once, 0,1,2,3,4,5,6);
            var loop = Clip(tk2dSpriteAnimationClip.WrapMode.Loop, 3,4,5);
            var animator = state.actor.animator = new tk2dSpriteAnimator { gameObject = sprite.gameObject,
                Library = new tk2dSpriteAnimation { clips = new[] { once, loop } } };
            Receive(1,0,5); ApplyEnemyBodyFrame(1,state,sprite); animator.Tick(.24f);
            Check(!animator.Playing && animator.shownFrame == 6, "Met first Once naturally finishes");
            Receive(2,0,6); Receive(3,0,0); Receive(4,0,1); ApplyEnemyBodyFrame(1,state,sprite);
            Check(animator.plays == 2 && animator.Playing && animator.shownFrame == 1, "accepted Once rewind survives a newer sample before render");
            Check(animator.eventfulPlays == 1, "rewind skips native start-frame events");
            animator.Tick(.11f); ApplyEnemyBodyFrame(1,state,sprite); ApplyEnemyBodyFrame(1,state,sprite);
            Check(animator.plays == 2 && animator.shownFrame == 2, "repeated renders advance without restarting");
            Receive(4,0,0); Receive(3,0,0); Receive(5,0,1); ApplyEnemyBodyFrame(1,state,sprite);
            Check(animator.plays == 2 && animator.shownFrame == 2, "stale duplicate and equal authority frame do not restart");
            Receive(6,0,0); ApplyEnemyBodyFrame(1,state,sprite);
            Check(animator.plays == 3 && animator.shownFrame == 0, "same playing Once can restart at zero");
            Receive(7,0,3); Receive(8,0,255); Receive(9,0,1); ApplyEnemyBodyFrame(1,state,sprite);
            Check(animator.plays == 3, "no-clip breaks authority continuity");
            Receive(10,0,0); Receive(11,1,2); ApplyEnemyBodyFrame(1,state,sprite);
            Receive(12,1,0); ApplyEnemyBodyFrame(1,state,sprite);
            Check(animator.plays == 4 && animator.CurrentClip == loop, "clip switch cancels pending restart and Loop wrap stays local");
        }
        private void Spectre()
        {
            var owned = new AIAnimator(); var fallback = new AIAnimator();
            var clip = Clip(tk2dSpriteAnimationClip.WrapMode.Once, 4,5);
            foreach (var copy in new[] { owned, fallback }) copy.animator = new tk2dSpriteAnimator { Library = new tk2dSpriteAnimation { clips = new[] { clip } } };
            owned.sprite.spriteId = 12; enemyChildPresentedSprites.Add(owned.sprite);
            var view = new ClientSpectreView { count = 3, copies = new[] { owned, fallback } };
            var state = new EnemyState { actor = new AIActor(), frameIndex = 1, flip = true };
            SetSpectreCopiesActive(view,true); DriveSpectreHaunt(view,state);
            Check(!owned.gameObject.activeSelf && fallback.gameObject.activeSelf, "phase change respects per-copy active ownership");
            Check(owned.sprite.spriteId == 12 && !owned.sprite.FlipX && !owned.sprite.renderer.enabled, "owned copy retains D2 art flip and renderer");
            Check(fallback.sprite.spriteId == 5 && fallback.sprite.FlipX && fallback.sprite.renderer.enabled, "unbound sibling uses root fallback");
            Check(owned.transform.position.x < -7f && owned.sprite.depthUpdates == 1 && fallback.sprite.depthUpdates == 1, "haunt orbit and depth still update");
            enemyChildPresentedSprites.Remove(owned.sprite); SetSpectreCopiesActive(view,true); DriveSpectreHaunt(view,state);
            Check(owned.gameObject.activeSelf && owned.sprite.spriteId == 5 && owned.sprite.renderer.enabled, "released copy uses 0x81 again");
        }
        private void Scepters()
        {
            enemyStates[1] = new EnemyState { actor = new AIActor(), guid = EnemySubPartsWire.ToadieGuid.ToUpperInvariant(), floor = 1 };
            enemyStates[2] = new EnemyState { actor = new AIActor(), guid = EnemySubPartsWire.AngryToadieGuid, floor = 1 };
            enemyStates[3] = new EnemyState { actor = new AIActor(), guid = EnemySubPartsWire.TarnisherGuid, floor = 1 };
            enemyStates[4] = new EnemyState { actor = new AIActor(), guid = EnemySubPartsWire.ToadieGuid, floor = 2 };
            BroadcastEnemySubParts(); Time.unscaledTime += .2f; BroadcastEnemySubParts();
            Check(scepters.Count == 2 && scepters.TrueForAll(id => id == 1), "C3 samples only attached-scepter species on current floor");
            Check(String.Join(",", tarnisherParts) == "0,1,0,1", "Tarnisher retains both C3 tracks");
        }
        public static int Main()
        {
            new EtgMultiplayerPlugin().Met(); new EtgMultiplayerPlugin().Spectre(); new EtgMultiplayerPlugin().Scepters();
            Console.WriteLine("ANIMATION_SPECIAL checks=" + checks + " failures=" + failures); return failures == 0 ? 0 : 1;
        }
    }
}
