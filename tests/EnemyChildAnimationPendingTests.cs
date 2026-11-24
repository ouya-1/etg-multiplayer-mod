using System;
using System.Collections.Generic;

// #826: the runner compiles the complete candidate EnemyChildAnimation/Wire sources.
// Only Unity/tk2d objects and unrelated plugin dependencies are substitutes. These
// stubs observe arguments at the native boundary; they do not prove native playback.
namespace UnityEngine
{
    public static class Time { public static float unscaledTime, unscaledDeltaTime; }
    public static class Mathf
    {
        public static int Clamp(int n, int min, int max) { return Math.Max(min, Math.Min(max, n)); }
        public static int Abs(int n) { return Math.Abs(n); }
        public static float Min(float a, float b) { return Math.Min(a, b); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }
    public sealed class Transform
    {
        public string name;
        public object component;
        public Dictionary<string, Transform> children = new Dictionary<string, Transform>();
        public Vector3 localPosition, localEulerAngles, localScale;
        public Transform Find(string path) { Transform child; return children.TryGetValue(path, out child) ? child : null; }
        public T[] GetComponentsInChildren<T>(bool inactive) { return new T[0]; }
        public T GetComponent<T>() where T : class { return component as T; }
        public object GetComponent(string type) { return component; }
    }
    public sealed class GameObject
    {
        public bool activeSelf = true, activeInHierarchy = true;
        public void SetActive(bool value) { activeSelf = activeInHierarchy = value; }
    }
    public sealed class Renderer { public bool enabled = true; }
    public class MonoBehaviour { public bool enabled; }
}
public sealed class AIAnimator { public tk2dSpriteAnimator spriteAnimator; }
public sealed class AIActor
{
    public CoalGuyController controller;
    public UnityEngine.Transform transform = new UnityEngine.Transform();
    public T GetComponent<T>() where T : class { return controller as T; }
}
public sealed class CoalGuyController { public tk2dSpriteAnimator eyes; }
public sealed class tk2dBaseSprite
{
    public UnityEngine.Renderer renderer = new UnityEngine.Renderer();
    public UnityEngine.GameObject gameObject = new UnityEngine.GameObject();
}
public sealed class tk2dSpriteAnimationClip
{
    public enum WrapMode { Once, Loop, LoopSection, PingPong, RandomFrame, RandomLoop, LoopFidget, Single }
    public WrapMode wrapMode = WrapMode.Loop;
    public int loopStart;
    public string name;
    public object[] frames = new object[16];
    public float fps = 10f;
}
public sealed class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
public sealed class tk2dSpriteAnimator
{
    public UnityEngine.Transform transform = new UnityEngine.Transform();
    public UnityEngine.GameObject gameObject = new UnityEngine.GameObject();
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public tk2dSpriteAnimation Library;
    public tk2dSpriteAnimationClip CurrentClip;
    public int CurrentFrame { get { return (int)clipTime % CurrentClip.frames.Length; } }
    public int playCalls, setFrameCalls, lastSetFrame;
    public float lastStartTime, clipTime;
    private float clipFps;
    public float ClipFps
    {
        get { return clipFps; }
        // 与原生 decompiled/tk2dSpriteAnimator.cs:175-188 逐字同义：
        // 当前没有 clip 时不写；传入 <= 0 时回落成当前 clip 自带的 fps。
        set
        {
            if (CurrentClip != null)
                clipFps = ((!(value > 0f)) ? CurrentClip.fps : value);
        }
    }
    public bool enabled, Playing, Paused, playAutomatically, deferNextStartClip, MuteAudio, alwaysUpdateOffscreen;
    public Action OnPlayAnimationCalled, AnimationCompleted, AnimationEventTriggered;
    public void Stop() { Playing = false; }
    public void Pause() { Paused = true; }
    public void Resume() { Paused = false; }
    public void Play(tk2dSpriteAnimationClip clip, float startTime, float fps, bool skipEvents) { Play(clip, startTime, fps); }
    public T GetComponent<T>() where T : class { return sprite as T; }
    public tk2dSpriteAnimationClip GetClipByName(string name) { return null; }
    // 普通 Loop 的原生边界：Play 设播放头，SetFrame只贴图，Update再按播放头推进。
    public void Play(tk2dSpriteAnimationClip clip, float startTime, float fps)
    {
        CurrentClip = clip;
        clipFps = fps > 0f ? fps : clip.fps;
        clipTime = startTime * clipFps;
        lastSetFrame = CurrentFrame;
        lastStartTime = startTime;
        playCalls++;
    }
    public void SetFrame(int frame, bool events) { lastSetFrame = frame; setFrameCalls++; }
    public void UpdateAnimation(float dt) { clipTime += dt * clipFps; lastSetFrame = CurrentFrame; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // External dependencies only; the cache, handlers, seq comparison, pruning,
        // reset and animation application are all compiled from product source.
        private bool HasManualPeer = true, hosting, sessionStarted;
        private int hostFloorCounter;
        private sealed class EnemyState { public AIActor actor; public string guid; public int floor; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly List<byte[]> hostPackets = new List<byte[]>();
        private readonly List<string> logLines = new List<string>();
        private bool BroadcastWorldPacket(byte[] packet) { hostPackets.Add(packet); return true; }
        private void LogBoth(string line) { logLines.Add(line); }

        private static int checks, failed;
        private static void Check(bool condition, string message)
        {
            checks++;
            if (!condition) throw new Exception(message);
        }
        private static EnemyChildAnimationWire.Record Record(ushort id, uint seq, ushort frame, string name)
        {
            EnemyChildAnimationWire.Record r = new EnemyChildAnimationWire.Record();
            r.id = id; r.slot = EnemyChildAnimationWire.SlotEyes;
            r.flags = EnemyChildAnimationWire.KnownFlags;
            r.x = id + 0.25f; r.y = -id - 0.5f; r.rotZ = id + 12.5f;
            r.scaleX = 0.75f; r.scaleY = 1.5f; r.frame = frame; r.seq = seq;
            Check(EnemyChildAnimationWire.WriteName(r, name), "fixture clip name");
            return r;
        }
        private static void SameRecord(EnemyChildAnimationWire.Record expected,
            EnemyChildAnimationWire.Record actual, string label)
        {
            Check(actual != null, label + " record exists");
            Check(expected.id == actual.id && expected.slot == actual.slot && expected.flags == actual.flags,
                label + " id/slot/flags");
            Check(expected.nameLength == actual.nameLength, label + " nameLength");
            for (int i = 0; i < expected.name.Length; i++)
                Check(expected.name[i] == actual.name[i], label + " name byte " + i);
            Check(expected.x == actual.x && expected.y == actual.y && expected.rotZ == actual.rotZ
                && expected.scaleX == actual.scaleX && expected.scaleY == actual.scaleY, label + " pose");
            Check(expected.frame == actual.frame, label + " frame expected=" + expected.frame + " actual=" + actual.frame);
            Check(expected.seq == actual.seq, label + " seq");
        }
        private static byte[] Receive(EtgMultiplayerPlugin p, params EnemyChildAnimationWire.Record[] records)
        {
            byte[] packet = EnemyChildAnimationWire.Build(ProtocolRevision, records, 0, records.Length);
            Check(packet != null, "wire build");
            p.HandleEnemyChildAnimation(packet);
            return packet;
        }
        private static AIActor Actor(string clipName)
        {
            tk2dSpriteAnimator eyes = new tk2dSpriteAnimator();
            eyes.Library = new tk2dSpriteAnimation { clips = new[] { new tk2dSpriteAnimationClip { name = clipName } } };
            eyes.transform.localPosition = new UnityEngine.Vector3(0f, 0f, 3f);
            eyes.transform.localEulerAngles = new UnityEngine.Vector3(4f, 5f, 0f);
            eyes.transform.localScale = new UnityEngine.Vector3(1f, 1f, 6f);
            return new AIActor { controller = new CoalGuyController { eyes = eyes } };
        }
        private static long Key(ushort id) { return ((long)id << 32) | EnemyChildAnimationWire.SlotEyes; }
        private static void Consume(EtgMultiplayerPlugin p, EnemyChildAnimationWire.Record expected)
        {
            AIActor actor = Actor(EnemyChildAnimationWire.ReadName(expected));
            p.enemyStates[expected.id] = new EnemyState { actor = actor };
            p.ApplyPendingEnemyChildAnimation(expected.id, actor);
            tk2dSpriteAnimator eyes = actor.controller.eyes;
            Check(!p.enemyChildAnimationPending.ContainsKey(expected.id), "pending consumed once actor appears");
            Check(p.enemyChildAnimationAppliedSeq[Key(expected.id)] == expected.seq, "applied watermark");
            // Observe the real consumer's Play argument, not AppliedChildAnimation.frame (a diagnostic field).
            Check(eyes.playCalls == 1 && eyes.lastStartTime == expected.frame / 10f, "frame reaches Play start time");
            Check(eyes.CurrentClip.name == EnemyChildAnimationWire.ReadName(expected), "clip reaches Play");
            Check(eyes.enabled && eyes.gameObject.activeSelf == ((expected.flags & EnemyChildAnimationWire.FlagVisible) != 0),
                "enabled/visibility reaches native boundary");
            Check(eyes.transform.localPosition.x == expected.x && eyes.transform.localPosition.y == expected.y
                && eyes.transform.localPosition.z == 3f && eyes.transform.localEulerAngles.z == expected.rotZ
                && eyes.transform.localEulerAngles.x == 4f && eyes.transform.localEulerAngles.y == 5f
                && eyes.transform.localScale.x == expected.scaleX && eyes.transform.localScale.y == expected.scaleY
                && eyes.transform.localScale.z == 6f, "pose reaches native boundary, untouched axes retained");
            p.ApplyPendingEnemyChildAnimation(expected.id, actor);
            Check(eyes.playCalls == 1, "pending not replayed twice");
        }
        private static void FrameAndScratchCopy()
        {
            UnityEngine.Time.unscaledTime = 10f;
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            EnemyChildAnimationWire.Record first = Record(31, 100, 7, "abcdefghijklmnopqrstuvwx");
            EnemyChildAnimationWire.Record second = Record(32, 200, 3, "idle");
            second.flags = EnemyChildAnimationWire.FlagClipPresent | EnemyChildAnimationWire.FlagPoseValid;
            second.scaleX = 1.25f; second.scaleY = 0.5f;
            byte[] packet = Receive(p, first, second);
            Check(p.childAnimationReceived == 2 && p.childAnimationApplied == 0, "absent actors cache both decoded records");
            SameRecord(first, p.enemyChildAnimationPending[31].record, "first decoded pending");
            SameRecord(second, p.enemyChildAnimationPending[32].record, "second decoded pending");
            Check(!Object.ReferenceEquals(p.enemyChildAnimationPending[31].record, p.enemyChildAnimationScratch)
                && !Object.ReferenceEquals(p.enemyChildAnimationPending[31].record.name, p.enemyChildAnimationScratch.name)
                && !Object.ReferenceEquals(p.enemyChildAnimationPending[31].record.name, p.enemyChildAnimationPending[32].record.name),
                "records and complete name arrays independently owned");
            Array.Clear(packet, 0, packet.Length);
            Receive(p, Record(33, 300, 1, "x"));
            SameRecord(first, p.enemyChildAnimationPending[31].record, "after packet/scratch reuse");
            SameRecord(second, p.enemyChildAnimationPending[32].record, "second after scratch reuse");
            Check(p.enemyChildAnimationPending[31].expiresAt == 16f, "original six-second TTL");
            Consume(p, first);
            Consume(p, second);
        }
        private static void PendingOrdering()
        {
            UnityEngine.Time.unscaledTime = 10f;
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            Receive(p, Record(41, 100, 7, "idle"));
            PendingChildAnimation old = p.enemyChildAnimationPending[41];
            UnityEngine.Time.unscaledTime = 11f;
            EnemyChildAnimationWire.Record latest = Record(41, 102, 8, "fire");
            Receive(p, latest);
            PendingChildAnimation newest = p.enemyChildAnimationPending[41];
            Check(!Object.ReferenceEquals(old, newest) && newest.expiresAt == 17f, "newer replaces and refreshes TTL");
            SameRecord(latest, newest.record, "newer pending");
            UnityEngine.Time.unscaledTime = 12f;
            Receive(p, Record(41, 101, 1, "old"));
            Check(Object.ReferenceEquals(newest, p.enemyChildAnimationPending[41]), "older cannot replace pending");
            UnityEngine.Time.unscaledTime = 13f;
            Receive(p, Record(41, 102, 2, "duplicate"));
            Check(Object.ReferenceEquals(newest, p.enemyChildAnimationPending[41]) && newest.expiresAt == 17f,
                "duplicate cannot replace or extend TTL");
            SameRecord(latest, newest.record, "latest survives old/duplicate");
            Consume(p, latest);
        }
        private static void WrappedOrdering()
        {
            UnityEngine.Time.unscaledTime = 0f;
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            Receive(p, Record(42, UInt32.MaxValue, 7, "before"));
            EnemyChildAnimationWire.Record wrapped = Record(42, 1, 8, "after");
            Receive(p, wrapped);
            Receive(p, Record(42, UInt32.MaxValue, 2, "late"));
            SameRecord(wrapped, p.enemyChildAnimationPending[42].record, "existing wrap-safe seq comparison");
            Consume(p, wrapped);
        }
        private static void AppliedSequenceGuards()
        {
            UnityEngine.Time.unscaledTime = 0f;
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            AIActor actor = Actor("idle");
            p.enemyStates[51] = new EnemyState { actor = actor };
            Receive(p, Record(51, 50, 7, "idle"));
            Check(p.childAnimationApplied == 1 && p.enemyChildAnimationAppliedSeq[Key(51)] == 50, "direct apply seeds watermark");
            p.enemyStates[51].actor = null;
            Receive(p, Record(51, 49, 1, "idle"), Record(51, 50, 2, "idle"));
            Check(p.childAnimationStale == 2 && p.enemyChildAnimationPending.Count == 0, "Handle rejects older/duplicate applied seq");
            Receive(p, Record(51, 51, 3, "idle"));
            p.enemyStates[51].actor = actor;
            Receive(p, Record(51, 52, 4, "idle"));
            p.ApplyPendingEnemyChildAnimation(51, actor);
            Check(p.childAnimationStale == 3 && p.childAnimationApplied == 2 && p.enemyChildAnimationPending.Count == 0
                && p.enemyChildAnimationAppliedSeq[Key(51)] == 52, "ApplyPending discards a cache overtaken by direct apply");

            p.enemyStates.Remove(51);
            Receive(p, Record(51, 53, 5, "idle"));
            p.enemyStates[51] = new EnemyState { actor = actor };
            Receive(p, Record(51, 53, 5, "idle"));
            p.ApplyPendingEnemyChildAnimation(51, actor);
            Check(p.childAnimationStale == 4 && p.childAnimationApplied == 3 && p.enemyChildAnimationPending.Count == 0,
                "ApplyPending rejects duplicate applied seq");
        }
        private static void ExpiryAndPruning()
        {
            UnityEngine.Time.unscaledTime = 20f;
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            EnemyChildAnimationWire.Record boundary = Record(61, 1, 7, "idle");
            Receive(p, boundary);
            UnityEngine.Time.unscaledTime = 26f;
            p.TickPendingEnemyChildAnimation(0f);
            Check(p.enemyChildAnimationPending.ContainsKey(61), "prune retains exact TTL boundary");
            Consume(p, boundary);
            Check(p.childAnimationDrops == 0, "apply accepts exact TTL boundary");
            Receive(p, Record(62, 2, 7, "idle"));
            UnityEngine.Time.unscaledTime = 32.01f;
            p.ApplyPendingEnemyChildAnimation(62, Actor("idle"));
            Check(p.childAnimationDrops == 1 && !p.enemyChildAnimationPending.ContainsKey(62)
                && !p.enemyChildAnimationAppliedSeq.ContainsKey(Key(62)), "expired apply consumes and drops without watermark");
            UnityEngine.Time.unscaledTime = 40f;
            Receive(p, Record(63, 3, 7, "idle"));
            UnityEngine.Time.unscaledTime = 42f;
            Receive(p, Record(64, 4, 7, "idle"));
            UnityEngine.Time.unscaledTime = 46f;
            p.TickPendingEnemyChildAnimation(0f);
            Check(p.enemyChildAnimationPending.Count == 2, "pruning boundary remains strict greater-than");
            UnityEngine.Time.unscaledTime = 46.01f;
            p.TickPendingEnemyChildAnimation(0f);
            Check(!p.enemyChildAnimationPending.ContainsKey(63) && p.enemyChildAnimationPending.ContainsKey(64)
                && p.childAnimationDrops == 2, "prune removes expired only and counts once");
            p.TickPendingEnemyChildAnimation(0f);
            Check(p.childAnimationDrops == 2, "prune does not recount removed entries");
        }
        private static void RoleAndReset()
        {
            UnityEngine.Time.unscaledTime = 0f;
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            p.HasManualPeer = false;
            Receive(p, Record(71, 1, 7, "idle"));
            Check(p.childAnimationReceived == 0 && p.enemyChildAnimationPending.Count == 0, "non-client handler unchanged");
            p.HasManualPeer = true;
            Receive(p, Record(71, 1, 7, "idle"));
            p.ApplyPendingEnemyChildAnimation(71, null);
            p.hosting = true;
            p.ApplyPendingEnemyChildAnimation(71, Actor("idle"));
            Check(p.enemyChildAnimationPending.Count == 1, "missing actor/host does not consume pending");
            p.hosting = false;
            AIActor actor = Actor("idle");
            p.enemyStates[71] = new EnemyState { actor = actor };
            p.ApplyPendingEnemyChildAnimation(71, actor);
            Receive(p, Record(71, 2, 10, "idle"));
            Receive(p, Record(72, 1, 7, "idle"));
            Check(p.enemyChildAnimationViews.Count == 1 && p.enemyChildAnimationApplied.Count == 1
                && p.enemyChildAnimationAppliedSeq.Count == 1 && p.enemyChildAnimationNudgeAt.Count == 1
                && p.enemyChildAnimationPending.Count == 1, "all reset tables populated through real handlers");
            p.ResetEnemyChildAnimationState();
            Check(p.enemyChildAnimationViews.Count == 0 && p.enemyChildAnimationApplied.Count == 0
                && p.enemyChildAnimationAppliedSeq.Count == 0 && p.enemyChildAnimationNudgeAt.Count == 0
                && p.enemyChildAnimationPending.Count == 0, "reset clears existing five tables");
            long applied = p.childAnimationApplied;
            p.ApplyPendingEnemyChildAnimation(72, Actor("idle"));
            Check(p.childAnimationApplied == applied, "cleared cache cannot replay");
        }
        private static AIActor PoseActor(string clipName)
        {
            AIActor actor = new AIActor();
            tk2dSpriteAnimator animator = new tk2dSpriteAnimator();
            animator.Library = new tk2dSpriteAnimation { clips = new[] { new tk2dSpriteAnimationClip { name = clipName } } };
            actor.transform.children[EnemyChildPoseWire.VfxPath] = new UnityEngine.Transform { component = animator };
            actor.transform.children[EnemyChildPoseWire.SparkPath] = new UnityEngine.Transform { component = new UnityEngine.MonoBehaviour() };
            return actor;
        }
        private static void ReceivePose(EtgMultiplayerPlugin p, ushort id, uint seq, ushort frame, string clip, float clipFps = 0f)
        {
            EnemyChildPoseWire.Record record = new EnemyChildPoseWire.Record();
            record.id = id; record.seq = seq; record.frame = frame;
            record.childHash = EnemyChildPoseWire.HashText(EnemyChildPoseWire.VfxPath);
            record.clipHash = EnemyChildPoseWire.HashText(clip);
            record.flags = EnemyChildPoseWire.FlagVisible | EnemyChildPoseWire.FlagEnabled;
            record.clipFps = clipFps;
            byte[] packet = EnemyChildPoseWire.Build(ProtocolRevision, new[] { record }, 0, 1);
            Check(packet != null, "pose fixture wire build");
            p.HandleEnemyChildPose(packet);
        }
        private static void CoalNudgeHead()
        {
            UnityEngine.Time.unscaledTime = 1f;
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            AIActor actor = Actor("loop"); p.enemyStates[81] = new EnemyState { actor = actor };
            tk2dSpriteAnimator eyes = actor.controller.eyes;
            Receive(p, Record(81, 1, 0, "loop"));
            Receive(p, Record(81, 2, 2, "loop"));
            Check(eyes.CurrentFrame == 0 && eyes.setFrameCalls == 0, "Coal original greater-than-two threshold retained");
            Receive(p, Record(81, 3, 7, "loop"));
            Check(eyes.CurrentFrame == 7 && eyes.lastSetFrame == 7, "Coal nudge synchronizes head and sprite");
            eyes.UpdateAnimation(0.1f);
            Check(eyes.CurrentFrame == 8 && eyes.lastSetFrame == 8, "Coal next Update advances from corrected head");
            Receive(p, Record(81, 4, 0, "loop"));
            Check(eyes.CurrentFrame == 8, "Coal nudge remains rate limited");
        }
        private static void CoalLoopBoundary()
        {
            UnityEngine.Time.unscaledTime = 1f;
            var plugin = new EtgMultiplayerPlugin();
            var actor = Actor("hot_move_eyes");
            plugin.enemyStates[85] = new EnemyState { actor = actor };
            var eyes = actor.controller.eyes;
            eyes.Library.clips[0].frames = new object[4];
            Receive(plugin, Record(85, 1, 3, "hot_move_eyes"));
            eyes.clipTime = 3.25f;
            Receive(plugin, Record(85, 2, 0, "hot_move_eyes"));
            Check(eyes.clipTime == 3.25f && eyes.setFrameCalls == 0,
                "Coal four-frame loop 3 to 0 is adjacent and preserves fractional phase");
            eyes.UpdateAnimation(0.1f);
            Check(eyes.CurrentFrame == 0 && eyes.clipTime == 4.25f,
                "Coal continues naturally across the loop boundary");
            UnityEngine.Time.unscaledTime = 2f;
            Receive(plugin, Record(85, 3, 3, "hot_move_eyes"));
            Check(eyes.clipTime == 4.25f && eyes.setFrameCalls == 0,
                "Coal reverse loop boundary does not rewind the playback head");
            Check(!plugin.enemyChildAnimationNudgeAt.ContainsKey(Key(85)),
                "Coal adjacent wrap does not consume the nudge interval");
        }
        private static void PoseNudgeHead()
        {
            UnityEngine.Time.unscaledTime = 1f;
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            AIActor actor = PoseActor("loop"); p.enemyStates[82] = new EnemyState { actor = actor };
            tk2dSpriteAnimator animator = (tk2dSpriteAnimator)actor.transform.children[EnemyChildPoseWire.VfxPath].component;
            ReceivePose(p, 82, 1, 0, "loop");
            ReceivePose(p, 82, 2, 2, "loop");
            Check(animator.CurrentFrame == 0 && animator.setFrameCalls == 0, "Dynamite greater-than-two threshold retained");
            ReceivePose(p, 82, 3, 7, "loop");
            Check(animator.CurrentFrame == 7 && animator.lastSetFrame == 7, "Dynamite nudge synchronizes head and sprite");
            animator.UpdateAnimation(0.1f);
            Check(animator.CurrentFrame == 8 && animator.lastSetFrame == 8, "Dynamite next Update advances from corrected head");
            ReceivePose(p, 82, 4, 0, "loop");
            Check(animator.CurrentFrame == 8, "Dynamite nudge remains rate limited");
            animator.ClipFps = 2.5f;
            Check(animator.ClipFps == 2.5f, "Dynamite ClipFps adopts positive value");
            animator.ClipFps = 0f;
            float fallbackZero = animator.ClipFps;
            animator.ClipFps = 2.5f;
            animator.ClipFps = -1f;
            Check(fallbackZero == animator.CurrentClip.fps && animator.ClipFps == animator.CurrentClip.fps,
                "Dynamite ClipFps falls back to clip.fps when <= 0");
            ReceivePose(p, 82, 5, 8, "loop", 0.001f);
            Check(Math.Abs(animator.ClipFps - 0.001f) < 0.00001f,
                "Dynamite 0xC6 freeze clipFps 0.001 reaches replica animator accurately");
        }
        private static void AppliedDiagnostics()
        {
            UnityEngine.Time.unscaledTime = 1f;
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            p.enemyStates[83] = new EnemyState { actor = Actor("loop") };
            Receive(p, Record(83, 1, 7, "loop"));
            AppliedChildAnimation coal = p.enemyChildAnimationApplied[Key(83)];
            Check(coal.frame == 7 && coal.clipResolved, "Coal diagnostic preserves received frame and successful lookup");
            Receive(p, Record(83, 2, 7, "missing"));
            Check(!p.enemyChildAnimationApplied[Key(83)].clipResolved, "Coal missing clip is not reported resolved");
            p.enemyStates[84] = new EnemyState { actor = PoseActor("loop") };
            ReceivePose(p, 84, 1, 7, "missing");
            long key = ((long)84 << 32) | EnemyChildPoseWire.HashText(EnemyChildPoseWire.VfxPath);
            Check(!p.enemyChildPoseApplied[key].clipResolved, "Dynamite missing clip is not reported resolved");
            ReceivePose(p, 84, 2, 7, "loop");
            Check(p.enemyChildPoseApplied[key].frame == 7 && p.enemyChildPoseApplied[key].clipResolved,
                "Dynamite diagnostic records received frame and actual lookup");
        }
        private static void ShortDynamiteLoops()
        {
            foreach (float fps in new[] { 8f, 10f })
            {
                UnityEngine.Time.unscaledTime = 1f;
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                AIActor actor = PoseActor("move_front_right_vfx");
                plugin.enemyStates[85] = new EnemyState { actor = actor };
                tk2dSpriteAnimator animator = (tk2dSpriteAnimator)actor.transform.children[EnemyChildPoseWire.VfxPath].component;
                animator.Library.clips[0].frames = new object[6]; animator.Library.clips[0].fps = fps;
                ReceivePose(plugin, 85, 1, 0, "move_front_right_vfx");
                ReceivePose(plugin, 85, 2, 5, "move_front_right_vfx");
                Check(animator.CurrentFrame == 0 && animator.setFrameCalls == 0, "six-frame ring wrap is adjacent");
                ReceivePose(plugin, 85, 3, 2, "move_front_right_vfx");
                Check(animator.CurrentFrame == 0 && animator.setFrameCalls == 0, "exact two-frame error remains below correction threshold");
                ReceivePose(plugin, 85, 4, 3, "move_front_right_vfx");
                Check(animator.CurrentFrame == 3 && animator.lastSetFrame == 3, "six-frame Dynamite loop corrects three-frame drift at " + fps + " fps");
                animator.UpdateAnimation(1f / fps);
                Check(animator.CurrentFrame == 4, "short loop advances from corrected playback head");
                UnityEngine.Time.unscaledTime = 1.19f;
                ReceivePose(plugin, 85, 5, 1, "move_front_right_vfx");
                Check(animator.CurrentFrame == 4 && animator.setFrameCalls == 1, "0.2 second throttle prevents early correction");
                UnityEngine.Time.unscaledTime = 1.21f;
                ReceivePose(plugin, 85, 6, 1, "move_front_right_vfx");
                Check(animator.CurrentFrame == 1 && animator.setFrameCalls == 2, "correction resumes beyond throttle");
                animator.Library.clips[0].frames = new object[4];
                animator.clipTime = 0; UnityEngine.Time.unscaledTime = 2f;
                ReceivePose(plugin, 85, 7, 3, "move_front_right_vfx");
                ReceivePose(plugin, 85, 8, 2, "move_front_right_vfx");
                Check(animator.CurrentFrame == 0 && animator.setFrameCalls == 2, "four-frame idle has circular distance at most two");
            }
        }
        private static EtgMultiplayerPlugin CoalHost()
        {
            UnityEngine.Time.unscaledTime = 10f;
            UnityEngine.Time.unscaledDeltaTime = 10f;
            return new EtgMultiplayerPlugin { hosting = true, sessionStarted = true, hostFloorCounter = 7 };
        }
        private static AIActor HostActor(EtgMultiplayerPlugin host, ushort id, string clipName)
        {
            AIActor actor = Actor(clipName);
            tk2dSpriteAnimator eyes = actor.controller.eyes;
            eyes.CurrentClip = clipName == null ? null : eyes.Library.clips[0];
            eyes.clipTime = 7f;
            eyes.gameObject.SetActive(clipName != null);
            eyes.transform.localPosition = new UnityEngine.Vector3(id + 0.25f, -id - 0.5f, 3f);
            eyes.transform.localEulerAngles = new UnityEngine.Vector3(4f, 5f, id + 12.5f);
            eyes.transform.localScale = new UnityEngine.Vector3(0.75f, 1.5f, 6f);
            host.enemyStates[id] = new EnemyState { actor = actor, guid = EnemyChildAnimationWire.CoalGuid, floor = 7 };
            return actor;
        }
        private static void BroadcastCoal(EtgMultiplayerPlugin host, params ushort[] ids)
        {
            Dictionary<int, EnemyState> alive = new Dictionary<int, EnemyState>();
            foreach (ushort id in ids) alive.Add(id, host.enemyStates[id]);
            host.BroadcastEnemyChildAnimation(alive);
        }
        private static EnemyChildAnimationWire.Record HostRecord(byte[] packet, int index,
            ushort id, uint seq, ushort frame, string clipName)
        {
            Check(EnemyChildAnimationWire.Validate(packet, ProtocolRevision), "host packet validates");
            EnemyChildAnimationWire.Record record = new EnemyChildAnimationWire.Record();
            Check(EnemyChildAnimationWire.ReadRecord(packet, index, record),
                "host ReadRecord accepts id=" + id + " flags=" + record.flags + " nameLength=" + record.nameLength);
            Check(EnemyChildAnimationWire.ValidateRecord(record), "host record validates");
            byte flags = clipName == null ? EnemyChildAnimationWire.FlagPoseValid : EnemyChildAnimationWire.KnownFlags;
            Check(record.id == id && record.slot == EnemyChildAnimationWire.SlotEyes && record.flags == flags,
                "host current id/slot/flags");
            Check(record.seq == seq && record.frame == frame, "host per-entity seq/current frame");
            Check(record.nameLength == (clipName == null ? 0 : clipName.Length)
                && EnemyChildAnimationWire.ReadName(record) == (clipName ?? String.Empty), "host current name/length");
            for (int nameIndex = 0; nameIndex < record.name.Length; nameIndex++)
                Check(record.name[nameIndex] == (clipName != null && nameIndex < clipName.Length
                    ? (byte)clipName[nameIndex] : (byte)0), "host name content/padding " + nameIndex);
            Check(record.x == id + 0.25f && record.y == -id - 0.5f && record.rotZ == id + 12.5f
                && record.scaleX == 0.75f && record.scaleY == 1.5f, "host sampled pose");
            return record;
        }
        private static void HostClipTransitions()
        {
            EtgMultiplayerPlugin host = CoalHost();
            AIActor actor = HostActor(host, 91, "abcdefghijklmnopqrstuvwx");
            tk2dSpriteAnimator eyes = actor.controller.eyes;
            tk2dSpriteAnimationClip shortClip = new tk2dSpriteAnimationClip { name = "on" };
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
            AIActor replica = Actor("abcdefghijklmnopqrstuvwx");
            replica.controller.eyes.Library.clips = new[] { replica.controller.eyes.Library.clips[0], shortClip };
            client.enemyStates[91] = new EnemyState { actor = replica };
            EnemyChildAnimationWire.Record pooled = null;
            string[] names = { "abcdefghijklmnopqrstuvwx", null, "on" };
            for (int sample = 0; sample < names.Length; sample++)
            {
                UnityEngine.Time.unscaledTime = 10f + sample;
                if (sample == 1) { eyes.CurrentClip = null; eyes.gameObject.SetActive(false); }
                if (sample == 2) { eyes.CurrentClip = shortClip; eyes.clipTime = 3f; eyes.gameObject.SetActive(true); }
                BroadcastCoal(host, 91);
                Check(host.hostPackets.Count == sample + 1, "each host sample broadcasts once");
                EnemyChildAnimationWire.Record decoded = HostRecord(host.hostPackets[sample], 0, 91,
                    (uint)sample + 1, (ushort)(sample == 1 ? 0 : sample == 2 ? 3 : 7), names[sample]);
                if (pooled == null) pooled = host.enemyChildAnimationBatch[0];
                Check(Object.ReferenceEquals(pooled, host.enemyChildAnimationBatch[0]), "same actor reuses record slot");
                SameRecord(decoded, pooled, "sampled pool matches wire");
                client.HandleEnemyChildAnimation(host.hostPackets[sample]);
                Check(client.childAnimationInvalid == 0 && client.childAnimationReceived == sample + 1
                    && client.childAnimationApplied == sample + 1, "real receiver accepts and applies host sample");
                AppliedChildAnimation applied = client.enemyChildAnimationApplied[Key(91)];
                Check(applied.seq == decoded.seq && applied.flags == decoded.flags && applied.frame == decoded.frame
                    && applied.clipName == (names[sample] ?? String.Empty), "consumer keeps current sample fields");
                Check(replica.controller.eyes.gameObject.activeSelf == (names[sample] != null)
                    && replica.controller.eyes.transform.localPosition.x == decoded.x, "consumer applies visibility/pose");
                if (names[sample] != null)
                    Check(replica.controller.eyes.CurrentClip.name == names[sample]
                        && replica.controller.eyes.CurrentFrame == decoded.frame, "consumer plays current named clip/frame");
            }
            Check(host.logLines.Count > 0 && host.logLines[0].StartsWith("ENEMY-CHILD-ANIM sent="),
                "real host logging reaches capture stub");
            Check(host.childAnimationSent == 3 && host.enemyChildAnimationViews[91].seq == 3,
                "host commits sampled sequence");
        }
        private static void HostCrossInstanceReuse()
        {
            EtgMultiplayerPlugin host = CoalHost();
            HostActor(host, 101, "abcdefghijklmnopqrstuvwx");
            HostActor(host, 102, "on");
            AIActor unlit = HostActor(host, 103, null);
            Check(unlit.controller.eyes.CurrentClip == null && unlit.controller.eyes.playCalls == 0,
                "unlit Coal eyes have never played");
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
            ushort[][] batches = { new ushort[] { 101, 102 }, new ushort[] { 103, 101 }, new ushort[] { 102, 103 } };
            EnemyChildAnimationWire.Record[] slots = null;
            for (int sample = 0; sample < batches.Length; sample++)
            {
                UnityEngine.Time.unscaledTime = 10f + sample;
                BroadcastCoal(host, batches[sample]);
                Check(host.hostPackets.Count == sample + 1
                    && host.hostPackets[sample][EnemyChildAnimationWire.CountOffset] == 2, "two Coal instances share each batch");
                if (slots == null) slots = host.enemyChildAnimationBatch.ToArray();
                for (int slot = 0; slot < 2; slot++)
                {
                    ushort id = batches[sample][slot];
                    string name = id == 103 ? null : id == 101 ? "abcdefghijklmnopqrstuvwx" : "on";
                    EnemyChildAnimationWire.Record decoded = HostRecord(host.hostPackets[sample], slot, id,
                        sample == 0 || id == 103 && sample == 1 ? 1u : 2u, (ushort)(id == 103 ? 0 : 7), name);
                    Check(Object.ReferenceEquals(slots[slot], host.enemyChildAnimationBatch[slot]),
                        "different actors reuse same batch slot " + slot);
                    SameRecord(decoded, slots[slot], "cross-instance pool matches wire");
                }
                client.HandleEnemyChildAnimation(host.hostPackets[sample]);
                Check(client.childAnimationInvalid == 0 && client.childAnimationReceived == (sample + 1) * 2,
                    "real handler accepts every host record into pending");
            }
            Check(host.enemyChildAnimationBatch.Count == 2 && host.childAnimationSent == 6,
                "shared pool stays at two slots across six samples");
            Check(client.enemyChildAnimationPending.Count == 3, "all three instances retain independent pending");
            Consume(client, client.enemyChildAnimationPending[101].record);
            Consume(client, client.enemyChildAnimationPending[102].record);
            AIActor replica = Actor(null);
            client.enemyStates[103] = new EnemyState { actor = replica };
            client.ApplyPendingEnemyChildAnimation(103, replica);
            Check(!client.enemyChildAnimationPending.ContainsKey(103)
                && client.enemyChildAnimationAppliedSeq[Key(103)] == 2 && client.childAnimationApplied == 3,
                "unlit instance consumes latest pending and advances watermark");
            Check(!replica.controller.eyes.gameObject.activeSelf && replica.controller.eyes.playCalls == 0
                && replica.controller.eyes.transform.localPosition.x == 103.25f, "unlit consumer applies visibility/pose");
        }
        private static void Run(string name, Action body)
        {
            try { body(); Console.WriteLine("PASS " + name); }
            catch (Exception error) { failed++; Console.WriteLine("FAIL " + name + ": " + error.Message); }
        }
        private static void EmptyCoalSampling()
        {
            EtgMultiplayerPlugin host = CoalHost();
            UnityEngine.Time.unscaledDeltaTime = 0f;
            for (int id = 0; id < 128; id++) host.enemyStates[id] = new EnemyState { actor = Actor(null), guid = "other", floor = 7 };
            host.TickEnemyChildAnimation();
            Func<long> allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
            long initial = allocated();
            for (int sample = 0; sample < 100; sample++)
            {
                UnityEngine.Time.unscaledTime += 1f;
                host.TickEnemyChildAnimation();
            }
            long bytes = allocated() - initial;
            Check(bytes == 0, "sampling a populated floor without Coal allocated " + bytes + " bytes");
            Check(host.hostPackets.Count == 0, "other enemies do not emit Coal snapshots");
        }
        public static int Main()
        {
            Run("frame7-and-scratch-deep-copy", FrameAndScratchCopy);
            Run("newer-older-duplicate-pending", PendingOrdering);
            Run("uint-wrap-ordering", WrappedOrdering);
            Run("existing-applied-seq-guards", AppliedSequenceGuards);
            Run("ttl-boundaries-and-pruning", ExpiryAndPruning);
            Run("role-guards-and-reset", RoleAndReset);
            Run("coal-nudge-playback-head", CoalNudgeHead);
            Run("coal-native-four-frame-loop-boundary", CoalLoopBoundary);
            Run("dynamite-nudge-playback-head", PoseNudgeHead);
            Run("dynamite-resource-short-loops", ShortDynamiteLoops);
            Run("actual-lookup-diagnostics", AppliedDiagnostics);
            Console.WriteLine("ENEMY_CHILD_PENDING_EXISTING cases=11 failed=" + failed + " checks=" + checks);
            Run("host-long-no-clip-short", HostClipTransitions);
            Run("host-cross-instance-pool-reuse", HostCrossInstanceReuse);
            Run("no-coal-sampling-allocation", EmptyCoalSampling);
            Console.WriteLine("ENEMY_CHILD_PENDING " + (failed == 0 ? "PASS" : "FAIL")
                + " cases=14 failed=" + failed + " checks=" + checks + " (offline; native Unity not run)");
            return failed == 0 ? 0 : 1;
        }
    }
}
