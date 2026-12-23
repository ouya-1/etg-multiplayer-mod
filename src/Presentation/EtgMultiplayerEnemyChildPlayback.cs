using System;
using UnityEngine;

namespace EtgMultiplayer
{
    // #369：只驱动已绑定子动画器的贴图播放；状态分支独立编译，原生回归仍使用游戏的 tk2dSpriteAnimator。
    internal static class EnemyChildPlayback
    {
        public const int DriftFrames = 2;
        public const float NudgeSeconds = 0.2f;

        public static int ReadFrame(tk2dSpriteAnimator animator)
        {
            tk2dSpriteAnimationClip clip = animator != null ? animator.CurrentClip : null;
            if (clip == null || clip.frames == null || clip.frames.Length == 0) return -1;
            // 原生 CurrentFrame 不处理 RandomFrame，会每次读都输出 LogError；它的 clipTime 已是随机选中的帧。
            int frame = clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.RandomFrame
                ? (int)animator.clipTime : animator.CurrentFrame;
            return Mathf.Clamp(frame, 0, clip.frames.Length - 1);
        }

        public static string Apply(tk2dSpriteAnimator animator, tk2dSpriteAnimationClip clip, int frame,
            bool playing, bool restart, ref float nudgeAt, float now)
        {
            frame = Mathf.Clamp(frame, 0, clip.frames.Length - 1);
            if (clip.frames.Length == 1 && clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.Once) playing = false;
            animator.playAutomatically = false;
            animator.deferNextStartClip = true;
            animator.MuteAudio = true;
            animator.alwaysUpdateOffscreen = true;
            animator.OnPlayAnimationCalled = null;
            animator.AnimationCompleted = null;
            animator.AnimationEventTriggered = null;
            if (!animator.enabled) animator.enabled = true;
            bool changed = animator.CurrentClip != clip;
            if (changed || (playing && (restart || !animator.Playing)))
            {
                // Resume 只清 Paused，不会重新置 Playing；Play(同 clip, 0) 在还播放时也会提前返回。
                animator.Stop();
                // 原生 Once 的起播阈值在 fps<1 时也可能清 Playing；统一从零 Play 后再 Seek。
                animator.Play(clip, 0f, 0f, true);
                // RandomFrame/RandomLoop 的 Play 忽略起播时间；即使普通 clip 也避免浮点换算差一帧。
                Seek(animator, frame, false);
                if (playing) animator.Resume();
                else animator.Pause();
                return changed ? "play" : "replay";
            }
            if (!playing)
            {
                if (!animator.Paused) animator.Pause();
                if (ReadFrame(animator) != frame) Seek(animator, frame, true);
                return "hold";
            }
            if (animator.Paused) animator.Resume();
            int drift = Drift(ReadFrame(animator), frame, clip);
            if (drift >= DriftFrames && now - nudgeAt >= NudgeSeconds)
            {
                nudgeAt = now;
                Seek(animator, frame, true);
                return "nudge";
            }
            return "keep";
        }

        // SetFrame 不改变 clipTime，下一次 UpdateAnimation 会跳回旧播放头。
        internal static void Seek(tk2dSpriteAnimator animator, int frame, bool keepDirection)
        {
            tk2dSpriteAnimationClip clip = animator.CurrentClip;
            int phase = frame;
            if (keepDirection && clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.PingPong && clip.frames.Length > 1)
            {
                int period = 2 * clip.frames.Length - 2;
                if ((int)animator.clipTime % period >= clip.frames.Length) phase = period - frame;
            }
            animator.clipTime = phase;
            animator.SetFrame(frame, false);
        }

        public static int Drift(int current, int target, tk2dSpriteAnimationClip clip)
        {
            int drift = Math.Abs(current - target);
            int length = clip.frames.Length;
            bool loops = clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.Loop
                || clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.RandomLoop
                || clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.LoopFidget;
            if (clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.LoopSection
                && current >= clip.loopStart && target >= clip.loopStart)
            {
                length -= clip.loopStart;
                loops = true;
            }
            // PingPong 不是长度为 length 的环；两端 0 与 length-1 不能被当成相邻帧。
            if (loops && length > 0 && drift <= length) drift = Math.Min(drift, length - drift);
            return drift;
        }
    }
}
