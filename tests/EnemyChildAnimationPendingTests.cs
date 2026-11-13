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
    public bool enabled;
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
        private bool BroadcastWorldPacket(byte[] packet) { throw new NotSupportedException("host path not tested"); }
        private void LogBoth(string line) { throw new NotSupportedException("logging path not tested"); }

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
        private static void ReceivePose(EtgMultiplayerPlugin p, ushort id, uint seq, ushort frame, string clip)
        {
            EnemyChildPoseWire.Record record = new EnemyChildPoseWire.Record();
            record.id = id; record.seq = seq; record.frame = frame;
            record.childHash = EnemyChildPoseWire.HashText(EnemyChildPoseWire.VfxPath);
            record.clipHash = EnemyChildPoseWire.HashText(clip);
            record.flags = EnemyChildPoseWire.FlagVisible | EnemyChildPoseWire.FlagEnabled;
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
        private static void PoseNudgeHead()
        {
            UnityEngine.Time.unscaledTime = 1f;
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            AIActor actor = PoseActor("loop"); p.enemyStates[82] = new EnemyState { actor = actor };
            tk2dSpriteAnimator animator = (tk2dSpriteAnimator)actor.transform.children[EnemyChildPoseWire.VfxPath].component;
            ReceivePose(p, 82, 1, 0, "loop");
            ReceivePose(p, 82, 2, 6, "loop");
            Check(animator.CurrentFrame == 0 && animator.setFrameCalls == 0, "Dynamite original greater-than-six threshold retained");
            ReceivePose(p, 82, 3, 7, "loop");
            Check(animator.CurrentFrame == 7 && animator.lastSetFrame == 7, "Dynamite nudge synchronizes head and sprite");
            animator.UpdateAnimation(0.1f);
            Check(animator.CurrentFrame == 8 && animator.lastSetFrame == 8, "Dynamite next Update advances from corrected head");
            ReceivePose(p, 82, 4, 0, "loop");
            Check(animator.CurrentFrame == 8, "Dynamite nudge remains rate limited");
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
        private static void Run(string name, Action body)
        {
            try { body(); Console.WriteLine("PASS " + name); }
            catch (Exception error) { failed++; Console.WriteLine("FAIL " + name + ": " + error.Message); }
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
            Run("dynamite-nudge-playback-head", PoseNudgeHead);
            Run("actual-lookup-diagnostics", AppliedDiagnostics);
            Console.WriteLine("ENEMY_CHILD_PENDING " + (failed == 0 ? "PASS" : "FAIL")
                + " cases=9 failed=" + failed + " checks=" + checks + " (offline; native Unity not run)");
            return failed == 0 ? 0 : 1;
        }
    }
}
