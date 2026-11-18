using System;
using System.Collections.Generic;

// #937: compile the actual body consumer. The tk2d boundary models normal Loop
// Play/SetFrame/Update contracts only; it is not native Unity or event execution.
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
public sealed class HealthHaver { public bool HasHealthBar; }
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
    public T GetComponent<T>() where T : class { return animator as T; }
    public T GetComponentInChildren<T>() where T : class { return animator as T; }
    public int GetInstanceID() { return GetHashCode(); }
}
public sealed class tk2dSpriteCollectionData { public object[] spriteDefinitions = new object[16]; }
public sealed class tk2dSpriteAnimationFrame { public tk2dSpriteCollectionData spriteCollection; public int spriteId; }
public sealed class tk2dSpriteAnimationClip
{
    public enum WrapMode { Loop, PingPong, Once }
    public tk2dSpriteAnimationFrame[] frames; public float fps = 10f; public WrapMode wrapMode; public string name;
}
public sealed class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
public sealed class tk2dBaseSprite
{
    public object gameObject; public tk2dSpriteCollectionData Collection; public int spriteId;
    public void SetSprite(tk2dSpriteCollectionData collection, int id) { Collection = collection; spriteId = id; }
}
public sealed class tk2dSpriteAnimator
{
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
    public void Stop() { Playing = false; }
    public void Play(tk2dSpriteAnimationClip clip, float start, float fps, bool skipEvents = false)
    { if (skipEvents) restarts++; Playing = true; CurrentClip = clip; ClipFps = fps > 0f ? fps : clip.fps; clipTime = start * ClipFps; shownFrame = CurrentFrame; }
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
    public partial class EtgMultiplayerPlugin
    {
        private sealed class EnemyState
        {
            public AIActor actor; public tk2dSpriteAnimator animator; public byte clipIndex, frameIndex;
            public bool bodyFrameRewound;
            public string guid;
            public float clipFps = 10f;
            public float replicaFrameNudgeAt = -1000f;
        }
        private float replicaFrameNudgeAt = -1000f;
        private long replicaFrameNudges, replicaAnimatorEnabled, replicaAnimatorLookups, enemyBodyFrameInvalid;
        private float enemyBodyDiagAt;
        private bool clientMeduziIntroStarted;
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
        private static void Run(string name, Action action)
        { try { action(); Console.WriteLine("PASS " + name); } catch (Exception e) { failures++; Console.WriteLine(e.Message); } }
        public static int Main()
        {
            Run("corrected-clock", CorrectHead); Run("per-entity-clocks", IndependentClocks); Run("unchanged-branches", ExistingBranches);
            Run("pingpong-direction", PingPongDirection);
            Run("meduzi-dedicated-ownership", MeduziOwnership);
            Run("gunnut-rate", GunNutRate);
            Console.WriteLine("BODY_ANIMATION_CLOCK cases=6 checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
