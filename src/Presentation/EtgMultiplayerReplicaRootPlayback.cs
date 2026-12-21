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
        private bool restored, pausedForPingPong;
        private readonly Action<tk2dSpriteAnimator, tk2dSpriteAnimationClip> onPlay, onCompleted;
        private readonly Action<tk2dSpriteAnimator, tk2dSpriteAnimationClip, int> onFrame;
        private bool entryOutline, appliedOutline;
        internal float timeScale = 1f;
        internal bool checkOnWake = true;
        private bool inView = true;
        private int lastFrame = -1, lastHost = -1, lastSprite;
        private tk2dSpriteCollectionData lastCollection;
        private float stillHead, staleSprite;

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
            deltaTime = playback.FrameDelta();
            return true;
        }

        private float FrameDelta()
        {
            // ClipFps is already resolved by tk2d (zero override means authored FPS).
            if (timeScale == 0f || (animator.CurrentClip != null && animator.ClipFps <= 0.001f))
                return 0f;
            float deltaTime = BraveTime.DeltaTime * timeScale;
            if (actor.IsBlackPhantom)
                deltaTime *= actor.BlackPhantomProperties.LocalTimeScaleMultiplier;
            if (animator.OverrideTimeScale > 0f) deltaTime *= animator.OverrideTimeScale;
            if (animator.ignoreTimeScale) deltaTime = GameManager.INVARIANT_DELTA_TIME;
            if (animator.maximumDeltaOneFrame && animator.CurrentClip != null)
                deltaTime = Mathf.Min(deltaTime, 1f / animator.CurrentClip.fps);
            return deltaTime;
        }

        internal void ObserveVisibility(bool visible)
        {
            if (visible && !inView && !checkOnWake)
            {
                var clip = animator.CurrentClip;
                int current = animator.Playing && clip != null && clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.Loop
                    ? EnemyChildPlayback.ReadFrame(animator) : -1;
                var frame = current >= 0 ? clip.frames[current] : null;
                checkOnWake = frame == null || frame.spriteId != actor.sprite.spriteId
                    || frame.spriteCollection != actor.sprite.Collection;
            }
            inView = visible;
        }

        internal void ResetProgress(int frame, tk2dBaseSprite sprite)
        {
            lastFrame = lastHost = frame;
            lastSprite = sprite.spriteId;
            lastCollection = sprite.Collection;
            stillHead = staleSprite = 0f;
        }

        // 只有停滞期间主机仍在走帧才绕过漂移容差。播放头与贴图分别计时，
        // 本地仍在走帧的固定相差（例如网络慢一帧）不累计。慢动作仍按有效帧率计。
        internal bool NeedsCorrection(tk2dBaseSprite sprite, int current, int host,
            float interval, out bool restart)
        {
            tk2dSpriteAnimationClip clip = animator.CurrentClip;
            float step = Mathf.Min(BraveTime.DeltaTime, FrameDelta() * animator.ClipFps * interval / 2f);
            bool hostMoved = host != lastHost;
            lastHost = host;
            if (current != lastFrame) stillHead = 0f;
            else if (hostMoved || stillHead > 0f) stillHead += step;
            lastFrame = current;
            int id = sprite.spriteId;
            if (id != lastSprite || sprite.Collection != lastCollection)
            {
                lastSprite = id;
                lastCollection = sprite.Collection;
                staleSprite = 0f;
            }
            // 两帧循环里坏贴图也会隔帧恰好命中。只在实际换图时清掉累计错帧。
            tk2dSpriteAnimationFrame expected = clip.frames[current];
            bool wrongSprite = expected != null && (expected.spriteId != id
                || (expected.spriteCollection != null && expected.spriteCollection != sprite.Collection));
            if (wrongSprite && (hostMoved || staleSprite > 0f)) staleSprite += step;
            // Once 的重播由主机倒带决定。Fidget 和单帧尾环允许合法驻留。
            bool stalled = stillHead >= interval;
            restart = stalled && clip.wrapMode != tk2dSpriteAnimationClip.WrapMode.Once
                && clip.wrapMode != tk2dSpriteAnimationClip.WrapMode.LoopFidget
                && !(clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.LoopSection
                    && clip.loopStart == clip.frames.Length - 1 && current == clip.loopStart);
            return restart || (stalled && current != host) || (wrongSprite && staleSprite >= interval);
        }

        internal bool Owns(tk2dSpriteAnimator candidate)
        {
            return !restored && ReferenceEquals(animator, candidate);
        }

        // tk2d still reflects PingPong to frame zero in UpdateAnimation(0).
        // Release only a pause we introduced, including on a clip change or teardown.
        internal void SetPingPongPause(bool hold)
        {
            if (hold)
            {
                if (!animator.Playing || animator.Paused) return;
                animator.Pause();
                pausedForPingPong = true;
            }
            else if (pausedForPingPong)
            {
                pausedForPingPong = false;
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
            SetPingPongPause(false);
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
