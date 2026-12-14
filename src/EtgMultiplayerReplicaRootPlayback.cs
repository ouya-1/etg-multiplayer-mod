using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class ReplicaRootPlayback
    {
        private static readonly Dictionary<AIActor, ReplicaRootPlayback> active =
            new Dictionary<AIActor, ReplicaRootPlayback>();
        private readonly tk2dSpriteAnimator animator;
        private readonly AIActor actor;
        private readonly bool muteAudio, playAutomatically, alwaysUpdateOffscreen;
        private bool restored, pausedForFreeze;
        private readonly Action<tk2dSpriteAnimator, tk2dSpriteAnimationClip> onPlay, onCompleted;
        private readonly Action<tk2dSpriteAnimator, tk2dSpriteAnimationClip, int> onFrame;
        private bool entryOutline, appliedOutline;
        internal float timeScale = 1f;

        internal ReplicaRootPlayback(tk2dSpriteAnimator animator, AIActor actor)
        {
            this.animator = animator;
            this.actor = actor;
            alwaysUpdateOffscreen = animator.alwaysUpdateOffscreen;
            animator.alwaysUpdateOffscreen = true;
            muteAudio = animator.MuteAudio;
            playAutomatically = animator.playAutomatically;
            onPlay = animator.OnPlayAnimationCalled;
            onFrame = animator.AnimationEventTriggered;
            onCompleted = animator.AnimationCompleted;
            animator.MuteAudio = true;
            animator.playAutomatically = false;
            animator.OnPlayAnimationCalled = null;
            animator.AnimationEventTriggered = ApplyFrameOutline;
            animator.AnimationCompleted = null;
            active[actor] = this;
        }

        internal static bool TryGetDeltaTime(tk2dSpriteAnimator animator, out float deltaTime)
        {
            ReplicaRootPlayback playback;
            deltaTime = 0f;
            AIActor owner = animator.aiActor;
            if (owner == null || !active.TryGetValue(owner, out playback)) return false;
            if (!ReferenceEquals(playback.animator, animator)) return false;
            // ClipFps is already resolved by tk2d (zero override means authored FPS).
            if (playback.timeScale == 0f || (animator.CurrentClip != null && animator.ClipFps <= 0.001f))
                return true;
            deltaTime = BraveTime.DeltaTime * playback.timeScale;
            if (playback.actor.IsBlackPhantom)
                deltaTime *= playback.actor.BlackPhantomProperties.LocalTimeScaleMultiplier;
            if (animator.OverrideTimeScale > 0f) deltaTime *= animator.OverrideTimeScale;
            if (animator.ignoreTimeScale) deltaTime = GameManager.INVARIANT_DELTA_TIME;
            if (animator.maximumDeltaOneFrame && animator.CurrentClip != null)
                deltaTime = Mathf.Min(deltaTime, 1f / animator.CurrentClip.fps);
            return true;
        }

        internal bool Owns(tk2dSpriteAnimator candidate)
        {
            return !restored && ReferenceEquals(animator, candidate);
        }

        // tk2d still reflects PingPong to frame zero in UpdateAnimation(0).
        // Release only a pause we introduced, including on a clip change or teardown.
        internal void SetFreezePause(bool hold)
        {
            if (hold)
            {
                if (!animator.Playing || animator.Paused) return;
                animator.Pause();
                pausedForFreeze = true;
            }
            else if (pausedForFreeze)
            {
                pausedForFreeze = false;
                if (animator.Paused) animator.Resume();
            }
        }

        internal void BeginClip()
        {
            entryOutline = actor.procedurallyOutlined && SpriteOutlineManager.HasOutline(actor.sprite);
            appliedOutline = false;
        }

        private void ApplyFrameOutline(tk2dSpriteAnimator sender, tk2dSpriteAnimationClip clip, int frame)
        {
            ApplyOutline(clip.frames[frame].eventOutline);
        }

        private bool ApplyOutline(tk2dSpriteAnimationFrame.OutlineModifier outline)
        {
            bool visible = outline == tk2dSpriteAnimationFrame.OutlineModifier.TurnOn;
            if (!visible && outline != tk2dSpriteAnimationFrame.OutlineModifier.TurnOff) return false;
            actor.SetOutlines(visible);
            appliedOutline = true;
            return true;
        }

        internal void RestoreOutlineAt(tk2dSpriteAnimationClip clip, int frameIndex)
        {
            for (int index = frameIndex; index >= 0; index--)
            {
                var frame = clip.frames[index];
                if (frame != null && frame.triggerEvent && ApplyOutline(frame.eventOutline)) return;
            }
            if (appliedOutline)
            {
                actor.SetOutlines(entryOutline);
                appliedOutline = false;
            }
        }

        internal void Restore()
        {
            if (restored) return;
            restored = true;
            ReplicaRootPlayback current;
            if (active.TryGetValue(actor, out current) && ReferenceEquals(current, this)) active.Remove(actor);
            if (animator == null) return;
            SetFreezePause(false);
            animator.alwaysUpdateOffscreen = alwaysUpdateOffscreen;
            animator.MuteAudio = muteAudio;
            animator.playAutomatically = playAutomatically;
            animator.OnPlayAnimationCalled += onPlay;
            animator.AnimationEventTriggered -= ApplyFrameOutline;
            animator.AnimationEventTriggered += onFrame;
            animator.AnimationCompleted += onCompleted;
        }
    }
}
