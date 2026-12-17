#if !ETGM_DIFFICULTY_OFFLINE_TEST
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class LocalPoseRefsCore
        {
            private tk2dBaseSprite localPoseSprite;
            private tk2dSpriteAnimator localPoseAnimator;
            private tk2dSpriteAnimationClip localPoseClip;
            private tk2dSpriteAnimationClip[] localPoseClips;

            internal tk2dSpriteAnimator ResolveAnimator(tk2dBaseSprite ps)
            {
                // Unity null includes destroyed objects. A missing sample is not a reset.
                if (ps != null && (localPoseSprite != ps || localPoseAnimator == null))
                {
                    localPoseSprite = ps;
                    localPoseAnimator = ps.GetComponent<tk2dSpriteAnimator>();
                }
                return ps != null ? localPoseAnimator : null;
            }

            internal bool ClipChanged(tk2dSpriteAnimationClip current, tk2dSpriteAnimationClip[] clips)
            {
                return localPoseClip != current || localPoseClips != clips;
            }

            internal void RememberClip(tk2dSpriteAnimationClip current, tk2dSpriteAnimationClip[] clips)
            {
                localPoseClip = current;
                localPoseClips = clips;
            }

            internal void ClearRefs()
            {
                localPoseSprite = null;
                localPoseAnimator = null;
                localPoseClip = null;
                localPoseClips = null;
            }
        }
    }
}
#endif
