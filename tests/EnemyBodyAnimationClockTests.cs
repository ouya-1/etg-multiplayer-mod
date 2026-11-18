using System;
using System.Collections.Generic;
using System.Linq;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static int Clamp(int v, int a, int b) { return Math.Max(a, Math.Min(b, v)); }
        public static int Abs(int v) { return Math.Abs(v); }
        public static float Min(float a, float b) { return Math.Min(a, b); }
    }
}
public sealed class HealthHaver { public bool HasHealthBar, IsBoss; }
public sealed class MeduziIntroDoer { }
public sealed class AIAnimator
{
    public bool enabled, idle;
    public string OverrideIdleAnimation, OverrideMoveAnimation;
    public bool IsIdle() { return idle; }
}
public sealed class AIActor
{
    public object gameObject = new object(); public HealthHaver healthHaver = new HealthHaver();
    public tk2dSpriteAnimator animator;
    public AIAnimator aiAnimator;
    public tk2dSpriteAnimator spriteAnimator { get { return animator; } }
    public bool companion;
    public bool procedurallyOutlined = true, outline;
    public int outlineWrites;
    public void SetOutlines(bool visible) { outlineWrites++; if (procedurallyOutlined) outline = visible; }
    public MeduziIntroDoer intro;
    public tk2dBaseSprite sprite;
    public T GetComponent<T>() where T : class { return (intro as T) ?? (animator as T); }
    public T GetComponentInChildren<T>() where T : class { return animator as T; }
    public int GetInstanceID() { return GetHashCode(); }
}
public sealed class tk2dSpriteCollectionData { public object[] spriteDefinitions = new object[16]; }
public sealed class tk2dSpriteAnimationFrame {
    public enum OutlineModifier { None, TurnOn, TurnOff }
    private bool triggers;
    public int triggerReads;
    public bool triggerEvent { get { triggerReads++; return triggers; } set { triggers = value; } }
    public OutlineModifier eventOutline;
    public tk2dSpriteCollectionData spriteCollection; public int spriteId;
}
public sealed class tk2dSpriteAnimationClip
{
    public enum WrapMode { Loop, PingPong, Once }
    public tk2dSpriteAnimationFrame[] frames; public float fps = 10f; public WrapMode wrapMode; public string name;
}
public sealed class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
public sealed class tk2dBaseSprite
{
    public AIActor owner;
    public object gameObject; public tk2dSpriteCollectionData Collection; public int spriteId;
    public void SetSprite(tk2dSpriteCollectionData collection, int id) { Collection = collection; spriteId = id; }
}
public static class SpriteOutlineManager
{
    public static bool HasOutline(tk2dBaseSprite sprite) { return sprite.owner.outline; }
}
public sealed class tk2dSpriteAnimator
{
    public bool MuteAudio, playAutomatically;
    public Action<tk2dSpriteAnimator, tk2dSpriteAnimationClip> OnPlayAnimationCalled, AnimationCompleted;
    public Action<tk2dSpriteAnimator, tk2dSpriteAnimationClip, int> AnimationEventTriggered;
    public int nativePosts;
    public object gameObject; public tk2dSpriteAnimation Library; public tk2dSpriteAnimationClip CurrentClip;
    public float clipTime; public bool enabled = true; public int shownFrame;
    public float ClipFps = 10f;
    public bool Playing = true;
    public tk2dBaseSprite sprite;
    public int CurrentFrame
    {
        get
        {
            int length = CurrentClip.frames.Length;
            if (CurrentClip.wrapMode != tk2dSpriteAnimationClip.WrapMode.PingPong) return (int)clipTime % length;
            int phase = (int)clipTime % (2 * length - 2);
            return phase < length ? phase : 2 * length - 2 - phase;
        }
    }
    public int restarts;
    public void Play(string name) { Play(Array.Find(Library.clips, clip => clip.name == name), 0f, 0f); }
    public void Stop() { Playing = false; }
    public void Play(tk2dSpriteAnimationClip clip, float start, float fps, bool skipEvents = false)
    {
        if (OnPlayAnimationCalled != null) OnPlayAnimationCalled(this, clip);
        if (skipEvents) restarts++;
        Playing = true; CurrentClip = clip; ClipFps = fps > 0f ? fps : clip.fps; clipTime = start * ClipFps; shownFrame = CurrentFrame;
        if (!skipEvents) FrameEvent();
    }
    public void FrameEvent()
    {
        if (CurrentClip.frames[shownFrame].triggerEvent && AnimationEventTriggered != null) AnimationEventTriggered(this, CurrentClip, shownFrame);
        if (!MuteAudio) nativePosts++;
    }
    public void SetFrame(int frame, bool events) { shownFrame = frame; }
    public void UpdateAnimation(float dt)
    {
        if (!enabled || !Playing) return;
        int previous = CurrentFrame;
        clipTime += dt * ClipFps;
        if (CurrentFrame == previous) return;
        shownFrame = CurrentFrame;
        if (sprite != null) sprite.SetSprite(CurrentClip.frames[shownFrame].spriteCollection, CurrentClip.frames[shownFrame].spriteId);
    }
}
namespace EtgMultiplayer
{
    internal static class CompanionAdmission { internal static bool ActorIsCompanion(AIActor actor) { return actor.companion; } }
    internal class NetworkEnemyReplica { internal ReplicaRootPlayback rootPlayback; }
    public partial class EtgMultiplayerPlugin
    {
        private sealed class EnemyState
        {
            public AIActor actor; public tk2dSpriteAnimator animator; public byte clipIndex, frameIndex;
            public bool bodyFrameRewound;
            public string guid;
            public NetworkEnemyReplica replica = new NetworkEnemyReplica();
            public float clipFps = 10f;
            public float replicaFrameNudgeAt = -1000f;
        }
        private float replicaFrameNudgeAt = -1000f;
        private long replicaFrameNudges, replicaAnimatorEnabled, replicaAnimatorLookups, enemyBodyFrameInvalid;
        private float enemyBodyDiagAt;
        private bool clientMeduziIntroStarted;
        private AIActor clientMeduziIntroActor;
        private int clientMeduziIntroId;
        private readonly Dictionary<int, MeduziBodyReplay> meduziBodyReplays = new Dictionary<int, MeduziBodyReplay>();
        private bool hosting, clientBossIntro;
        private class BossFrame { public int id, flags; }
        private readonly HashSet<int> enemyBodyDiagReported = new HashSet<int>();
        private const string MeduziMuzzleGuid = "c367f00240a64d5d9f3c26484dc35833";
        private void LogBoth(string text) { }
        private static int checks, failures;
        private static void Check(bool value, string label) { checks++; if (!value) throw new Exception("FAIL " + label); }
        private static EnemyState State(bool boss, byte target, out tk2dBaseSprite sprite)
        {
            AIActor actor = new AIActor(); actor.healthHaver.HasHealthBar = boss;
            tk2dSpriteCollectionData collection = new tk2dSpriteCollectionData();
            tk2dSpriteAnimationFrame[] frames = new tk2dSpriteAnimationFrame[16];
            for (int i = 0; i < frames.Length; i++) frames[i] = new tk2dSpriteAnimationFrame { spriteCollection = collection, spriteId = i };
            tk2dSpriteAnimationClip clip = new tk2dSpriteAnimationClip { frames = frames };
            tk2dSpriteAnimator animator = new tk2dSpriteAnimator { gameObject = actor.gameObject,
                Library = new tk2dSpriteAnimation { clips = new[] { clip } }, CurrentClip = clip, clipTime = 10f, shownFrame = 10 };
            actor.animator = animator;
            sprite = new tk2dBaseSprite { gameObject = actor.gameObject, Collection = collection, spriteId = 10 };
            sprite.owner = actor; actor.sprite = sprite;
            return new EnemyState { actor = actor, animator = animator, frameIndex = target };
        }
        private static void CorrectHead()
        {
            UnityEngine.Time.unscaledTime = 1f;
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin(); tk2dBaseSprite sprite;
            EnemyState s = State(false, 2, out sprite);
            p.ApplyEnemyBodyFrame(1, s, sprite);
            Check(s.animator.CurrentFrame == 2 && s.animator.shownFrame == 2, "root nudge moves clock and sprite");
            s.animator.UpdateAnimation(0.1f);
            Check(s.animator.CurrentFrame == 3 && s.animator.shownFrame == 3, "next root Update advances from corrected clock");
            s.frameIndex = 12; p.ApplyEnemyBodyFrame(1, s, sprite);
            Check(s.animator.CurrentFrame == 3, "same entity is still rate limited");
        }
        private static void IndependentClocks()
        {
            UnityEngine.Time.unscaledTime = 1f;
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin(); tk2dBaseSprite a, b;
            EnemyState first = State(false, 2, out a), second = State(false, 2, out b);
            p.ApplyEnemyBodyFrame(1, first, a); p.ApplyEnemyBodyFrame(2, second, b);
            Check(p.replicaFrameNudges == 2 && first.animator.shownFrame == 2 && second.animator.shownFrame == 2,
                "each drifting entity receives its own correction in one tick");
        }
        private static void ExistingBranches()
        {
            UnityEngine.Time.unscaledTime = 1f;
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin(); tk2dBaseSprite sprite;
            EnemyState s = State(false, 4, out sprite); p.ApplyEnemyBodyFrame(1, s, sprite);
            Check(s.animator.clipTime == 10f && p.replicaFrameNudges == 0, "original greater-than-six tolerance retained");
            EnemyState boss = State(true, 2, out sprite); p.ApplyEnemyBodyFrame(2, boss, sprite);
            Check(sprite.spriteId == 2 && boss.animator.clipTime == 10f, "Boss keeps authoritative sprite-only path");
            boss.frameIndex = 255; sprite.spriteId = 8; p.ApplyEnemyBodyFrame(2, boss, sprite);
            Check(sprite.spriteId == 8, "no-clip sentinel keeps existing sprite");
        }
        private static void PingPongDirection()
        {
            UnityEngine.Time.unscaledTime = 1f;
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin(); tk2dBaseSprite sprite;
            EnemyState s = State(false, 2, out sprite);
            s.animator.CurrentClip.wrapMode = tk2dSpriteAnimationClip.WrapMode.PingPong;
            s.animator.clipTime = 20f; // current frame 10, descending in a 30-frame period
            p.ApplyEnemyBodyFrame(1, s, sprite);
            Check(s.animator.clipTime == 28f && s.animator.shownFrame == 2, "root seek keeps existing PingPong direction");
            s.animator.UpdateAnimation(0.1f);
            Check(s.animator.CurrentFrame == 1 && s.animator.shownFrame == 1, "PingPong continues descending after correction");
        }
        private static void GunNutRate()
        {
            tk2dBaseSprite sprite;
            EnemyState state = State(false, 4, out sprite);
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            state.animator.CurrentClip = null;
            state.clipFps = 0.001f;
            plugin.ApplyEnemyBodyFrame(1, state, sprite);
            Check(state.animator.CurrentFrame == 4 && state.animator.ClipFps == 0.001f, "changed root clip starts at authority frame and frozen rate");
            state.animator.UpdateAnimation(1f);
            Check(state.animator.CurrentFrame == 4, "frozen clock holds frame over one second");
            float phase = state.animator.clipTime;
            state.clipFps = 3.125f;
            plugin.ApplyEnemyBodyFrame(1, state, sprite);
            Check(state.animator.clipTime == phase && state.animator.ClipFps == 3.125f, "same clip updates rate without restart");
            state.clipFps = state.animator.CurrentClip.fps;
            plugin.ApplyEnemyBodyFrame(1, state, sprite);
            state.animator.UpdateAnimation(0.1f);
            Check(state.animator.CurrentFrame == 5, "thaw restores native clock");
            foreach (float frozenRate in new[] { 0.001f, 0.00001f })
            {
                state.animator.ClipFps = 10f;
                state.animator.clipTime = 5f;
                state.clipFps = frozenRate;
                plugin.ApplyEnemyBodyFrame(1, state, sprite);
                Check(state.animator.CurrentFrame == 4 && state.animator.shownFrame == 4,
                    "entering native frozen rate aligns a one-frame phase difference");
                state.animator.UpdateAnimation(1f);
                float advancing = state.animator.clipTime;
                plugin.ApplyEnemyBodyFrame(1, state, sprite);
                Check(advancing > 4f && advancing == state.animator.clipTime, "repeated freeze tick preserves fractional clock");
            }
            state.animator.CurrentClip.wrapMode = tk2dSpriteAnimationClip.WrapMode.Once;
            state.bodyFrameRewound = true;
            state.frameIndex = 1;
            state.clipFps = 0.001f;
            plugin.ApplyEnemyBodyFrame(1, state, sprite);
            plugin.ApplyEnemyBodyFrame(1, state, sprite);
            Check(state.animator.restarts == 1 && state.animator.CurrentFrame == 1 && state.animator.ClipFps == 0.001f,
                "Met replays Once at latest frame and frozen rate exactly once");
            state.animator.Stop();
            state.animator.clipTime = 15f;
            state.animator.ClipFps = 10f;
            state.frameIndex = 5;
            plugin.ApplyEnemyBodyFrame(1, state, sprite);
            state.clipFps = 10f;
            plugin.ApplyEnemyBodyFrame(1, state, sprite);
            state.animator.UpdateAnimation(0.11f);
            Check(state.animator.Playing && state.animator.CurrentFrame == 6 && state.animator.shownFrame == 6,
                "Once which ended early resumes from the frozen authority frame on thaw");
            state = State(true, 4, out sprite);
            state.clipFps = 0.001f;
            plugin.ApplyEnemyBodyFrame(2, state, sprite);
            Check(state.animator.ClipFps == 10f && sprite.spriteId == 4, "Boss owns its clock during ordinary root freeze");
        }
        private static void MeduziOwnership()
        {
            UnityEngine.Time.unscaledTime = 1f;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin(); tk2dBaseSprite sprite;
            EnemyState state = State(true, 2, out sprite);
            state.guid = MeduziMuzzleGuid;
            state.actor.aiAnimator = new AIAnimator { enabled = true };
            state.animator.sprite = sprite;
            sprite.spriteId = 10;
            plugin.ApplyEnemyBodyFrame(1, state, sprite);
            state.animator.UpdateAnimation(0.01f);
            Check(sprite.spriteId == 10 && state.animator.CurrentFrame == 10,
                "dedicated Meduzi playback keeps displayed frame when LateUpdate does not cross a frame");
            state.animator.UpdateAnimation(0.1f);
            Check(sprite.spriteId == 11, "dedicated Meduzi playback advances native sprite");
            plugin.ApplyEnemyBodyFrame(1, state, sprite);
            state.animator.UpdateAnimation(0.01f);
            Check(sprite.spriteId == 11, "old root snapshot cannot roll back the next dedicated frame");
            state.actor.aiAnimator.idle = true;
            state.actor.aiAnimator.OverrideIdleAnimation = "shoot_idle";
            plugin.ApplyEnemyBodyFrame(1, state, sprite);
            Check(sprite.spriteId == 11, "an active base override retains playback");
            state.actor.aiAnimator.OverrideIdleAnimation = null;
            plugin.ApplyEnemyBodyFrame(1, state, sprite);
            state.animator.UpdateAnimation(0.1f);
            Check(sprite.spriteId == 2 && !state.animator.enabled && !state.actor.aiAnimator.enabled,
                "ended action returns body to snapshots without a late idle write");
            plugin.clientMeduziIntroStarted = true;
            state.animator.enabled = true;
            state.animator.CurrentClip.name = "intro";
            sprite.spriteId = 9;
            plugin.ApplyEnemyBodyFrame(1, state, sprite);
            Check(sprite.spriteId == 9 && state.animator.enabled, "sprite-only intro retains its own frame");
            plugin.clientMeduziIntroStarted = false;
            state.actor.aiAnimator.enabled = false;
            plugin.ApplyEnemyBodyFrame(1, state, sprite);
            Check(sprite.spriteId == 2, "Meduzi without dedicated animator retains root sprite presentation");
            state.actor.aiAnimator.enabled = true;
            state.guid = "another-boss";
            sprite.spriteId = 10;
            plugin.ApplyEnemyBodyFrame(1, state, sprite);
            Check(sprite.spriteId == 2, "other Boss root presentation stays authoritative");
        }
        private static void RootEvents()
        {
            foreach (string kind in new[] { "root", "child-fallback", "Meduzi", "secret-boss", "companion", "unmarked" })
            {
                var plugin = new EtgMultiplayerPlugin(); tk2dBaseSprite sprite;
                EnemyState state = State(kind == "Meduzi", 3, out sprite);
                state.actor.healthHaver.IsBoss = kind == "secret-boss" || kind == "Meduzi";
                state.actor.companion = kind == "companion";
                if (kind == "unmarked") state.replica = null;
                if (kind == "child-fallback") state.actor.gameObject = new object();
                var animator = state.animator;
                int played = 0, finishedSpawning = 0, completed = 0;
                animator.playAutomatically = true;
                animator.OnPlayAnimationCalled += delegate { played++; };
                animator.AnimationEventTriggered += delegate { finishedSpawning++; };
                animator.AnimationCompleted += delegate { completed++; };
                animator.CurrentClip.frames[0].triggerEvent = true;
                animator.CurrentClip.frames[3].triggerEvent = true;
                animator.CurrentClip = null;
                plugin.ApplyEnemyBodyFrame(1, state, sprite);
                if (kind == "Meduzi") animator.Play(animator.Library.clips[0], 0f, 0f);
                animator.FrameEvent();
                if (animator.AnimationCompleted != null) animator.AnimationCompleted(animator, animator.CurrentClip);
                if (kind == "root")
                {
                    animator.CurrentClip.frames[3].eventOutline = tk2dSpriteAnimationFrame.OutlineModifier.TurnOn;
                    animator.FrameEvent();
                    Check(state.actor.outline, "authored outline on while root events are filtered");
                    animator.CurrentClip.frames[3].eventOutline = tk2dSpriteAnimationFrame.OutlineModifier.TurnOff;
                    animator.FrameEvent();
                    Check(!state.actor.outline, "authored outline off while root events are filtered");
                    Check(animator.shownFrame == 3 && !animator.playAutomatically && animator.nativePosts == 0 && played == 0 && finishedSpawning == 0 && completed == 0, "replica root skips native posts, spawn and lifecycle delegates");
                    plugin.ApplyEnemyBodyFrame(1, state, sprite);
                    state.replica.rootPlayback.Restore();
                    animator.Play(animator.CurrentClip, 0f, 0f);
                    animator.AnimationCompleted(animator, animator.CurrentClip);
                    Check(animator.nativePosts == 1 && played == 1 && finishedSpawning == 1 && completed == 1 && animator.playAutomatically, "native death play and completion restored once");
                }
                else Check((state.replica == null || state.replica.rootPlayback == null) && animator.nativePosts == 2 && played == 1 && finishedSpawning == 2 && completed == 1, kind + " keeps native callbacks");
            }
        }
        private static EnemyState BlizzbulonSpawn(byte target, out tk2dBaseSprite sprite)
        {
            EnemyState state = State(false, target, out sprite);
            var spawn = state.animator.CurrentClip;
            spawn.name = "spawn";
            spawn.wrapMode = tk2dSpriteAnimationClip.WrapMode.Once;
            spawn.frames[0].triggerEvent = true;
            spawn.frames[0].eventOutline = tk2dSpriteAnimationFrame.OutlineModifier.TurnOff;
            spawn.frames[5].triggerEvent = true;
            spawn.frames[5].eventOutline = tk2dSpriteAnimationFrame.OutlineModifier.TurnOn;
            state.actor.outline = true;
            state.animator.AnimationEventTriggered += delegate { throw new Exception("FAIL restored native spawn callback"); };
            return state;
        }
        private static void FirstSpawnOutline(bool changeClip)
        {
            var plugin = new EtgMultiplayerPlugin(); tk2dBaseSprite sprite;
            EnemyState state = BlizzbulonSpawn(2, out sprite);
            var animator = state.animator;
            var spawn = animator.CurrentClip;
            spawn.frames[1].eventOutline = tk2dSpriteAnimationFrame.OutlineModifier.TurnOn;
            if (changeClip) animator.CurrentClip = null;
            else animator.clipTime = animator.shownFrame = 2;
            plugin.ApplyEnemyBodyFrame(1, state, sprite);
            Check(!state.actor.outline && animator.shownFrame == 2, "first spawn frame 2 inherits triggered TurnOff at 0");
            int writes = state.actor.outlineWrites;
            plugin.ApplyEnemyBodyFrame(1, state, sprite);
            Check(state.actor.outlineWrites == writes, "stable phase keeps outline without reapplying");
            animator.UpdateAnimation(0.3f);
            animator.FrameEvent();
            Check(state.actor.outline && animator.nativePosts == 0, "natural frame 5 turns on with audio and spawn suppressed");
        }
        private static void SeekSpawnOutline(bool replay)
        {
            var plugin = new EtgMultiplayerPlugin(); tk2dBaseSprite sprite;
            EnemyState state = BlizzbulonSpawn(10, out sprite);
            plugin.ApplyEnemyBodyFrame(1, state, sprite);
            state.bodyFrameRewound = replay;
            state.frameIndex = 2;
            plugin.ApplyEnemyBodyFrame(1, state, sprite);
            Check(state.animator.shownFrame == 2 && !state.actor.outline, "backward jump to 2 restores TurnOff");
            UnityEngine.Time.unscaledTime += 1f;
            state.frameIndex = 12;
            plugin.ApplyEnemyBodyFrame(1, state, sprite);
            Check(state.animator.shownFrame == 12 && state.actor.outline && state.animator.nativePosts == 0,
                "forward correction beyond 5 restores TurnOn without native posts");
        }
        private static void ChangeSpawnClip()
        {
            var plugin = new EtgMultiplayerPlugin(); tk2dBaseSprite sprite;
            EnemyState state = BlizzbulonSpawn(10, out sprite);
            var spawn = state.animator.CurrentClip;
            var idle = new tk2dSpriteAnimationClip { frames = new[] { spawn.frames[6] } };
            state.animator.Library.clips = new[] { spawn, idle };
            state.clipIndex = 1;
            state.frameIndex = 0;
            plugin.ApplyEnemyBodyFrame(1, state, sprite);
            Check(state.actor.outline && state.actor.outlineWrites == 0, "clip without an outline command preserves appearance");
            state.clipIndex = 0;
            state.frameIndex = 2;
            plugin.ApplyEnemyBodyFrame(1, state, sprite);
            Check(!state.actor.outline && state.animator.nativePosts == 0, "switching from idle to spawn frame 2 restores TurnOff");
        }
        private static void FrozenSpawnOutline()
        {
            var plugin = new EtgMultiplayerPlugin(); tk2dBaseSprite sprite;
            EnemyState state = BlizzbulonSpawn(4, out sprite);
            var animator = state.animator;
            animator.clipTime = animator.shownFrame = 4;
            plugin.ApplyEnemyBodyFrame(1, state, sprite);
            Check(!state.actor.outline, "spawn is off before freeze");
            state.frameIndex = 6;
            state.clipFps = 0.001f;
            plugin.ApplyEnemyBodyFrame(1, state, sprite);
            Check(animator.shownFrame == 6 && state.actor.outline && animator.nativePosts == 0,
                "entering freeze seeks across frame 5 and restores TurnOn");
            var frames = animator.CurrentClip.frames;
            int reads = frames.Sum(frame => frame.triggerReads);
            int writes = state.actor.outlineWrites;
            for (int tick = 0; tick < 3; tick++)
            {
                animator.UpdateAnimation(0.1f);
                plugin.ApplyEnemyBodyFrame(1, state, sprite);
            }
            Check(animator.CurrentFrame == 6 && animator.clipTime > 6f && state.actor.outlineWrites == writes
                && frames.Sum(frame => frame.triggerReads) == reads,
                "stable frozen frame advances fractional time without scanning frame events");
        }
        private static void CubuleadRewind()
        {
            var plugin = new EtgMultiplayerPlugin(); tk2dBaseSprite sprite;
            EnemyState state = State(false, 46, out sprite);
            var animator = state.animator;
            var attack = new tk2dSpriteAnimationClip { name = "attack_left", frames = Enumerable.Range(0, 54)
                .Select(index => new tk2dSpriteAnimationFrame { spriteCollection = state.animator.Library.clips[0].frames[0].spriteCollection }).ToArray() };
            attack.frames[47].triggerEvent = attack.frames[53].triggerEvent = true;
            attack.frames[47].eventOutline = tk2dSpriteAnimationFrame.OutlineModifier.TurnOff;
            attack.frames[53].eventOutline = tk2dSpriteAnimationFrame.OutlineModifier.TurnOn;
            state.actor.outline = true;
            animator.Library.clips = new[] { attack };
            plugin.ApplyEnemyBodyFrame(1, state, sprite);
            animator.UpdateAnimation(.1f); animator.FrameEvent();
            Check(animator.shownFrame == 47 && !state.actor.outline, "Cubulead natural 46 to 47 turns off");
            state.clipFps = .001f; plugin.ApplyEnemyBodyFrame(1, state, sprite);
            Check(animator.shownFrame == 46 && state.actor.outline, "Cubulead seek before first instruction restores entry outline");
            state.actor.outline = false;
            animator.CurrentClip = null;
            plugin.ApplyEnemyBodyFrame(1, state, sprite);
            animator.clipTime = animator.shownFrame = 53;
            animator.FrameEvent();
            Check(state.actor.outline, "later entry into attack_left reaches TurnOn");
            UnityEngine.Time.unscaledTime += 1f;
            plugin.ApplyEnemyBodyFrame(1, state, sprite);
            Check(animator.shownFrame == 46 && !state.actor.outline, "new clip entry remembers its own off baseline");
        }
        private static void MeduziIntroAudio()
        {
            foreach (bool originalMute in new[] { false, true })
            foreach (string exit in new[] { "finished", "skip", "remove", "handoff" })
                MeduziIntroExit(originalMute, exit);
        }
        private static void MeduziIntroExit(bool originalMute, string exit)
        {
            var plugin = new EtgMultiplayerPlugin { clientBossIntro = true }; tk2dBaseSprite sprite;
            EnemyState state = State(true, 0, out sprite);
            state.actor.intro = new MeduziIntroDoer();
            var animator = state.animator;
            animator.MuteAudio = originalMute;
            var intro = animator.CurrentClip;
            intro.name = "intro";
            intro.frames = Enumerable.Range(0, 41).Select(index => new tk2dSpriteAnimationFrame()).ToArray();
            plugin.TryStartClientMeduziIntro(new BossFrame { flags = 1, id = 4 }, state.actor);
            animator.nativePosts = 0;
            foreach (int frame in new[] { 17, 29, 40 }) { animator.shownFrame = frame; animator.FrameEvent(); }
            Check(animator.nativePosts == 0, "Meduzi local intro emits no duplicate of the three host BF sounds");
            plugin.DropMeduziRoot(3);
            Check(animator.MuteAudio && plugin.clientMeduziIntroStarted, "unrelated removal preserves intro");
            if (exit == "finished") animator.Stop();
            if (exit == "handoff") animator.CurrentClip = new tk2dSpriteAnimationClip { name = "dive" };
            if (exit == "remove") plugin.DropMeduziRoot(4);
            else plugin.EndClientMeduziIntro();
            if (exit == "handoff")
            {
                Check(animator.MuteAudio && animator.Playing, "next dedicated action keeps mute through intro release");
                state.guid = MeduziMuzzleGuid;
                state.frameIndex = 0;
                plugin.ApplyEnemyBodyFrame(4, state, sprite);
            }
            Check(animator.MuteAudio == originalMute && !plugin.clientMeduziIntroStarted, exit + " restores prior mute");
        }
        private static void Run(string name, Action action)
        { try { action(); Console.WriteLine("PASS " + name); } catch (Exception e) { failures++; Console.WriteLine(e.Message); } }
        public static int Main()
        {
            Run("corrected-clock", CorrectHead); Run("per-entity-clocks", IndependentClocks); Run("unchanged-branches", ExistingBranches);
            Run("pingpong-direction", PingPongDirection);
            Run("meduzi-dedicated-ownership", MeduziOwnership);
            Run("root-events", RootEvents);
            Run("first-spawn-outline", delegate { FirstSpawnOutline(true); });
            Run("same-clip-first-spawn-outline", delegate { FirstSpawnOutline(false); });
            Run("changed-clip-outline", ChangeSpawnClip);
            Run("met-replay-outline", delegate { SeekSpawnOutline(true); });
            Run("clock-nudge-outline", delegate { SeekSpawnOutline(false); });
            Run("gunnut-rate", GunNutRate);
            Run("frozen-spawn-outline", FrozenSpawnOutline);
            Run("Cubulead rewind", CubuleadRewind); Run("Meduzi intro audio", MeduziIntroAudio);
            Console.WriteLine("BODY_ANIMATION_CLOCK cases=15 checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
