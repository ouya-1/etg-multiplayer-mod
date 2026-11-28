using UnityEngine;

namespace EtgMultiplayer
{
    // 0x77 kind 3. A template is an optional *art* hint. The high flag distinguishes
    // charged from ordinary module art; neither the projectile nor its scripts are cloned.
    internal static partial class CompatShotShell
    {
        private static tk2dSpriteCollectionData neutral;

        internal static tk2dSprite CreateNeutral(string name)
        {
            if (neutral == null)
            {
                Texture2D white = Texture2D.whiteTexture;
                neutral = tk2dSpriteCollectionData.CreateFromTexture(white,
                    tk2dSpriteCollectionSize.PixelsPerMeter(white.width * 4f), new string[] { "shot" },
                    new Rect[] { new Rect(0, 0, white.width, white.height) },
                    new Vector2[] { new Vector2(white.width * .5f, white.height * .5f) });
            }
            return tk2dSprite.AddComponent(new GameObject(name), neutral, 0);
        }
    }
}
