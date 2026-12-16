using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static tk2dBaseSprite FindMineFlayerCountdown(AIActor actor)
        {
            if (actor == null || actor.EnemyGuid != "566ecca5f3b04945ac6ce1f26dedbf4f") return null;
            tk2dBaseSprite result = null;
            // R86 native capture identifies this direct child and collection. Do not
            // enroll the body, runtime shadows, or an arbitrary descendant animator.
            foreach (tk2dBaseSprite source in actor.GetComponentsInChildren<tk2dBaseSprite>(true))
            {
                if (source == null || source == actor.sprite || source.IsOutlineSprite
                    || source.transform.parent != actor.transform || source.transform.name != "vfx ring"
                    || source.Collection == null || source.Collection.name != "VFX_Enemy_Collection") continue;
                if (result != null && result != source) return null;
                result = source;
            }
            return result;
        }
    }
}
