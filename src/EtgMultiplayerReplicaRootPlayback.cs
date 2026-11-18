using System;

namespace EtgMultiplayer
{
    internal sealed class ReplicaRootPlayback
    {
        private readonly tk2dSpriteAnimator animator;
        private readonly AIActor actor;
        private readonly bool muteAudio, playAutomatically;
        private readonly Action<tk2dSpriteAnimator, tk2dSpriteAnimationClip> onPlay, onCompleted;
        private readonly Action<tk2dSpriteAnimator, tk2dSpriteAnimationClip, int> onFrame;

        internal ReplicaRootPlayback(tk2dSpriteAnimator animator, AIActor actor)
        {
            this.animator = animator;
            this.actor = actor;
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
            return true;
        }

        internal void RestoreOutlineAt(tk2dSpriteAnimationClip clip, int frameIndex)
        {
            for (int index = frameIndex; index >= 0; index--)
            {
                var frame = clip.frames[index];
                if (frame != null && frame.triggerEvent && ApplyOutline(frame.eventOutline)) return;
            }
        }

        internal void Restore()
        {
            if (animator == null) return;
            animator.MuteAudio = muteAudio;
            animator.playAutomatically = playAutomatically;
            animator.OnPlayAnimationCalled += onPlay;
            animator.AnimationEventTriggered -= ApplyFrameOutline;
            animator.AnimationEventTriggered += onFrame;
            animator.AnimationCompleted += onCompleted;
        }
    }
}
