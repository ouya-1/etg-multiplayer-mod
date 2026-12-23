using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class PlayerDownwellAfterImageVisual
    {
        internal tk2dSprite Sprite;
        private Material material;
        private string boundGuid;
        private byte boundCharacter, boundShip;
        private tk2dSpriteCollectionData collection;

        internal bool Apply(PlayerDownwellAfterImageWire.Frame frame, tk2dSpriteCollectionData resolved)
        {
            if ((frame.Flags & PlayerDownwellAfterImageWire.NativeDestroyed) != 0) { Clear(); return true; }
            if ((frame.Flags & PlayerDownwellAfterImageWire.Alive) == 0 || resolved == null) return false;
            if (collection == null || boundCharacter != frame.Character || boundShip != frame.Ship || boundGuid != frame.CollectionGuid)
            {
                if (resolved.spriteCollectionGUID != frame.CollectionGuid) return false;
                collection = resolved.inst;
                boundGuid = frame.CollectionGuid;
                boundCharacter = frame.Character;
                boundShip = frame.Ship;
            }
            if (frame.Sprite >= collection.spriteDefinitions.Length || frame.Material >= collection.materialInsts.Length) return false;
            if (Sprite == null)
            {
                Sprite = new GameObject("EtgmPlayerDownwellAfterImage_" + frame.Slot + "_" + frame.Source + "_" + frame.Instance).AddComponent<tk2dSprite>();
                Sprite.ignoresTiltworldDepth = true;
            }
            Sprite.OverrideMaterialMode = tk2dBaseSprite.SpriteMaterialOverrideMode.NONE;
            Sprite.SetSprite(collection, frame.Sprite);
            Material basis = collection.materialInsts[frame.Material];
            if (material == null) material = new Material(basis);
            material.CopyPropertiesFromMaterial(basis);
            material.shader = ShaderCache.Acquire(frame.Shader);
            material.mainTexture = basis.mainTexture;
            material.mainTextureScale = frame.TextureScale;
            material.mainTextureOffset = frame.TextureOffset;
            material.renderQueue = frame.RenderQueue;
            material.SetColor("_DashColor", frame.DashColor);
            material.SetColor("_OverrideColor", frame.OverrideColor);
            material.SetFloat("_Opacity", frame.Opacity);
            material.SetFloat("_EmissivePower", frame.Emission);
            material.SetFloat("_EmissiveColorPower", frame.EmissiveColorPower);
            material.SetFloat("_Perpendicular", frame.PerpendicularValue);
            Sprite.OverrideMaterialMode = tk2dBaseSprite.SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_COMPLEX;
            Sprite.renderer.sharedMaterial = material;
            Sprite.transform.position = frame.Position;
            Sprite.transform.rotation = Quaternion.Euler(frame.Euler);
            Sprite.transform.localScale = frame.TransformScale;
            Sprite.scale = frame.SpriteScale;
            Sprite.color = frame.Color;
            Sprite.HeightOffGround = frame.Height;
            Sprite.FlipX = (frame.Flags & PlayerDownwellAfterImageWire.FlipX) != 0;
            Sprite.FlipY = (frame.Flags & PlayerDownwellAfterImageWire.FlipY) != 0;
            Sprite.IsPerpendicular = (frame.Flags & PlayerDownwellAfterImageWire.Perpendicular) != 0;
            Sprite.gameObject.layer = frame.Layer;
            Sprite.renderer.sortingLayerID = frame.SortingLayer;
            Sprite.renderer.sortingOrder = frame.SortingOrder;
            Sprite.ForceRotationRebuild();
            Sprite.renderer.enabled = (frame.Flags & PlayerDownwellAfterImageWire.Visible) != 0;
            return true;
        }

        internal void Clear()
        {
            if (Sprite != null) UnityEngine.Object.Destroy(Sprite.gameObject);
            if (material != null) UnityEngine.Object.Destroy(material);
            Sprite = null;
            material = null;
        }
    }
}
