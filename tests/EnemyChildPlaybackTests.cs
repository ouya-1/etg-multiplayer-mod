using System;
using EtgMultiplayer;

// #369 离线分支回归：桩只复现已读原生方法的状态契约，不替代实机动画、事件钩子或资源验收。
namespace UnityEngine
{
    public static class Mathf
    {
        public static int Clamp(int value, int min, int max) { return Math.Max(min, Math.Min(max, value)); }
    }
}

public sealed class tk2dSpriteAnimationClip
{
    public enum WrapMode { Once, Loop, LoopSection, PingPong, RandomFrame, RandomLoop, LoopFidget, Single }
    public WrapMode wrapMode;
    public object[] frames;
    public float fps = 10f;
    public int loopStart;
}

public sealed class tk2dSpriteAnimator
{
    public tk2dSpriteAnimationClip CurrentClip, DefaultClip;
    public bool Playing, Paused, enabled, playAutomatically, deferNextStartClip, MuteAudio, alwaysUpdateOffscreen;
    public float clipTime;
    public int shownFrame, calls;
    public bool skippedEvents;
    public Action<tk2dSpriteAnimator, tk2dSpriteAnimationClip> OnPlayAnimationCalled, AnimationCompleted;
    public Action<tk2dSpriteAnimator, tk2dSpriteAnimationClip, int> AnimationEventTriggered;
    public int CurrentFrame
    {
        get
        {
            if (CurrentClip.wrapMode == tk2dSpriteAnimationClip.WrapMode.RandomFrame)
                throw new Exception("native CurrentFrame would log Unhandled clip wrap mode");
            int time = (int)clipTime, length = CurrentClip.frames.Length;
            if (CurrentClip.wrapMode == tk2dSpriteAnimationClip.WrapMode.Once) return Math.Min(time, length);
            if (CurrentClip.wrapMode == tk2dSpriteAnimationClip.WrapMode.Single) return 0;
            if (CurrentClip.wrapMode == tk2dSpriteAnimationClip.WrapMode.PingPong)
            {
                int phase = time % (2 * length - 2);
                return phase >= length ? 2 * length - 2 - phase : phase;
            }
            if (CurrentClip.wrapMode == tk2dSpriteAnimationClip.WrapMode.LoopSection && time >= CurrentClip.loopStart)
                return CurrentClip.loopStart + (time - CurrentClip.loopStart) % (length - CurrentClip.loopStart);
            return time % length;
        }
    }
    public void Stop() { Playing = false; }
    public void Pause() { Paused = true; }
    public void Resume() { Paused = false; }
    public void SetFrame(int frame, bool events) { shownFrame = frame; }
    public void Play(tk2dSpriteAnimationClip clip, float start, float overrideFps, bool skipEvents)
    {
        calls++;
        if (start == 0f && Playing && CurrentClip == clip) return;
        CurrentClip = clip;
        Playing = true;
        skippedEvents = skipEvents;
        clipTime = start * clip.fps;
        if (clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.RandomFrame || clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.RandomLoop)
            clipTime = clip.frames.Length - 1; // deliberately different from the authority
        if (clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.RandomFrame || clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.Single)
            Playing = false;
        if (clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.Once && clipTime >= clip.fps * clip.frames.Length)
            Playing = false; // native start-time threshold, including low FPS
        shownFrame = (int)clipTime;
        if (OnPlayAnimationCalled != null) OnPlayAnimationCalled(this, clip);
    }
    public void SimulateStart()
    {
        if (!deferNextStartClip && playAutomatically) Play(DefaultClip, 0f, 0f, false);
        deferNextStartClip = false;
    }
}

public static class EnemyChildPlaybackTests
{
    private static int checks;
    private static void Check(bool value, string label)
    {
        checks++;
        if (!value) throw new Exception("FAIL " + label);
    }
    private static tk2dSpriteAnimationClip Clip(tk2dSpriteAnimationClip.WrapMode mode, int frames)
    {
        return new tk2dSpriteAnimationClip { wrapMode = mode, frames = new object[frames] };
    }
    public static int Main()
    {
        try
        {
            float at = 0f;
            tk2dSpriteAnimationClip once = Clip(tk2dSpriteAnimationClip.WrapMode.Once, 10);
            tk2dSpriteAnimator anim = new tk2dSpriteAnimator { CurrentClip = once, clipTime = 9f, Paused = true };
            Check(EnemyChildPlayback.Apply(anim, once, 0, true, false, ref at, 1f) == "replay", "completed same Once clip is played again");
            Check(anim.Playing && !anim.Paused && anim.CurrentFrame == 0 && anim.shownFrame == 0, "Playing restored, not just Resume");
            anim.clipTime = 8f;
            anim.shownFrame = 8;
            Check(EnemyChildPlayback.Apply(anim, once, 0, true, true, ref at, 1.1f) == "replay", "generation forces a same-clip restart");
            Check(anim.CurrentFrame == 0 && anim.shownFrame == 0, "active Play(clip,0) early-return bypassed by Stop");
            Check(anim.skippedEvents, "initial Play skips native events");
            anim.AnimationCompleted = delegate { throw new Exception("native AI callback"); };
            anim.OnPlayAnimationCalled = delegate { throw new Exception("native play callback"); };
            anim.AnimationEventTriggered = delegate { throw new Exception("native frame callback"); };
            EnemyChildPlayback.Apply(anim, once, 1, true, false, ref at, 1.2f);
            Check(anim.AnimationCompleted == null && anim.OnPlayAnimationCalled == null && anim.AnimationEventTriggered == null,
                "replica callback delegates cleared");
            Check(anim.enabled && anim.MuteAudio && anim.alwaysUpdateOffscreen, "only visual playback enabled");
            Check(!anim.playAutomatically && anim.deferNextStartClip, "Start cannot replace authoritative clip");
            anim.DefaultClip = Clip(tk2dSpriteAnimationClip.WrapMode.Loop, 4);
            anim.SimulateStart();
            Check(anim.CurrentClip == once, "deferred native Start keeps the authority clip");
            Check(EnemyChildPlayback.Apply(anim, once, 3, false, false, ref at, 1.3f) == "hold", "Playing=0 holds");
            Check(anim.Paused && anim.CurrentFrame == 3 && anim.shownFrame == 3 && anim.clipTime == 3f, "hold seeks both sprite and playback head");
            tk2dSpriteAnimationClip slow = Clip(tk2dSpriteAnimationClip.WrapMode.Once, 4);
            slow.fps = 0.5f;
            anim.Stop();
            Check(EnemyChildPlayback.Apply(anim, slow, 3, true, true, ref at, 1.5f) == "play", "low-FPS Once starts at zero before seeking");
            Check(anim.Playing && !anim.Paused && anim.CurrentFrame == 3 && anim.shownFrame == 3,
                "low-FPS start-time threshold cannot clear Playing on restart");
            tk2dSpriteAnimationClip random = Clip(tk2dSpriteAnimationClip.WrapMode.RandomLoop, 10);
            Check(EnemyChildPlayback.Apply(anim, random, 2, true, false, ref at, 2f) == "play", "RandomLoop clip changed");
            Check(anim.CurrentFrame == 2 && anim.shownFrame == 2 && !anim.Paused, "random Play result overwritten by authority frame");
            random = Clip(tk2dSpriteAnimationClip.WrapMode.RandomFrame, 10);
            EnemyChildPlayback.Apply(anim, random, 4, false, false, ref at, 3f);
            Check(EnemyChildPlayback.ReadFrame(anim) == 4 && anim.shownFrame == 4, "RandomFrame never invokes unsupported CurrentFrame getter");
            Check(EnemyChildPlayback.ReadFrame(null) == -1, "missing animator frame is absent");
            tk2dSpriteAnimationClip loop = Clip(tk2dSpriteAnimationClip.WrapMode.Loop, 10);
            Check(EnemyChildPlayback.Drift(9, 0, loop) == 1, "Loop wrap is adjacent");
            loop.wrapMode = tk2dSpriteAnimationClip.WrapMode.LoopFidget;
            Check(EnemyChildPlayback.Drift(9, 0, loop) == 1, "LoopFidget frame wrap is adjacent");
            loop.wrapMode = tk2dSpriteAnimationClip.WrapMode.RandomLoop;
            Check(EnemyChildPlayback.Drift(9, 0, loop) == 1, "RandomLoop frame wrap is adjacent");
            loop.wrapMode = tk2dSpriteAnimationClip.WrapMode.LoopSection;
            loop.loopStart = 4;
            Check(EnemyChildPlayback.Drift(9, 4, loop) == 1, "LoopSection wraps inside its suffix only");
            Check(EnemyChildPlayback.Drift(1, 8, loop) == 7, "LoopSection intro is not part of the ring");
            tk2dSpriteAnimationClip ping = Clip(tk2dSpriteAnimationClip.WrapMode.PingPong, 5);
            Check(EnemyChildPlayback.Drift(4, 0, ping) == 4, "PingPong opposite endpoints are not adjacent");
            anim = new tk2dSpriteAnimator { CurrentClip = ping, Playing = true, clipTime = 6f };
            EnemyChildPlayback.Apply(anim, ping, 4, true, false, ref at, 4f);
            Check(anim.CurrentFrame == 4 && anim.shownFrame == 4, "PingPong drift corrected");
            anim.clipTime = 6f;
            EnemyChildPlayback.Apply(anim, ping, 3, false, false, ref at, 4.1f);
            Check(anim.clipTime == 5f && anim.CurrentFrame == 3, "PingPong seek retains local reverse half");
            anim = new tk2dSpriteAnimator { CurrentClip = once, Playing = true, clipTime = 0f };
            at = 5f;
            Check(EnemyChildPlayback.Apply(anim, once, 3, true, false, ref at, 5.1f) == "keep", "nudge rate limit holds");
            Check(EnemyChildPlayback.Apply(anim, once, 3, true, false, ref at, 5.3f) == "nudge", "nudge after 0.2 seconds");
            Check(anim.CurrentFrame == 3 && anim.shownFrame == 3 && at == 5.3f, "nudge updates clipTime and timestamp");
            tk2dSpriteAnimationClip blank = Clip(tk2dSpriteAnimationClip.WrapMode.Once, 1);
            blank.fps = 100f;
            anim = new tk2dSpriteAnimator();
            for (int sample = 0; sample < 120; sample++)
            {
                anim.Playing = false;
                EnemyChildPlayback.Apply(anim, blank, 0, sample % 2 == 0, true, ref at, 6f + sample / 60f);
            }
            Check(anim.calls == 1 && anim.Paused && anim.shownFrame == 0, "single Once ignores Playing/restart churn and holds static frame");
            blank = Clip(tk2dSpriteAnimationClip.WrapMode.Loop, 1);
            anim = new tk2dSpriteAnimator();
            EnemyChildPlayback.Apply(anim, blank, 0, true, false, ref at, 9f);
            Check(anim.Playing && !anim.Paused, "single Loop retains its original playback contract");
            Console.WriteLine("ENEMY_CHILD_PLAYBACK PASS checks=" + checks);
            return 0;
        }
        catch (Exception error) { Console.WriteLine(error.Message + " checks=" + checks); return 1; }
    }
}
