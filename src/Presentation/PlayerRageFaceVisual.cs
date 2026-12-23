using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class PlayerRageFaceVisual
    {
        internal tk2dSprite Sprite;
        private tk2dBaseSprite body;
        private uint instance;

        internal void Apply(PlayerRageFaceWire.Frame frame, Transform actor, tk2dBaseSprite finalBody, tk2dSprite template)
        {
            if ((frame.Flags & PlayerRageFaceWire.Alive) == 0) { Clear(); return; }
            if (body != finalBody || instance != frame.Instance) Clear();
            if (Sprite == null)
            {
                Sprite = new GameObject("EtgmRageFace_" + frame.Slot + "_" + frame.Instance).AddComponent<tk2dSprite>();
                Sprite.ignoresTiltworldDepth = true;
                body = finalBody; instance = frame.Instance;
            }
            if (Sprite.Collection != template.Collection || Sprite.spriteId != frame.Sprite)
                Sprite.SetSprite(template.Collection, frame.Sprite);
            bool attached = (frame.Flags & PlayerRageFaceWire.Attached) != 0;
            Sprite.transform.SetParent(attached ? actor : null, false);
            Sprite.transform.localPosition = frame.Position;
            Sprite.transform.localRotation = Quaternion.Euler(frame.Euler);
            Sprite.transform.localScale = frame.Scale;
            Sprite.scale = frame.SpriteScale;
            Sprite.FlipX = (frame.Flags & PlayerRageFaceWire.FlipX) != 0;
            Sprite.FlipY = (frame.Flags & PlayerRageFaceWire.FlipY) != 0;
            Sprite.IsPerpendicular = (frame.Flags & PlayerRageFaceWire.Perpendicular) != 0;
            Sprite.HeightOffGround = frame.Height;
            Sprite.color = frame.Color;
            Sprite.gameObject.layer = frame.Layer;
            Sprite.renderer.sortingLayerID = frame.SortingLayer;
            Sprite.renderer.sortingOrder = frame.SortingOrder;
            if (attached)
            {
                Vector3 position = Sprite.transform.position;
                float deltaY = position.y - finalBody.transform.position.y;
                position.z = finalBody.transform.position.z + frame.Depth + (finalBody.IsPerpendicular ? -deltaY : deltaY);
                Sprite.transform.position = position;
            }
            Sprite.ForceRotationRebuild();
            Sprite.renderer.enabled = (frame.Flags & PlayerRageFaceWire.Visible) != 0;
        }

        internal void Clear()
        {
            if (Sprite != null) { Sprite.renderer.enabled = false; Object.Destroy(Sprite.gameObject); Sprite = null; }
            body = null; instance = 0;
        }
    }
}
