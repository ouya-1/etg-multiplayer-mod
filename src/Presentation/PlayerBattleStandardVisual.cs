using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class PlayerBattleStandardVisual
    {
        internal tk2dSprite Sprite;
        private uint instance;
        private tk2dBaseSprite body;
        private Transform anchor;

        internal void Apply(PlayerBattleStandardWire.Frame frame, tk2dBaseSprite finalBody, tk2dSprite template)
        {
            if ((frame.Flags & PlayerBattleStandardWire.Present) == 0)
            {
                Clear();
                return;
            }
            if (body != finalBody || instance != frame.Instance) Clear();
            bool attached = (frame.Flags & PlayerBattleStandardWire.Attached) != 0;
            if (attached)
            {
                tk2dSpriteDefinition.AttachPoint point = null;
                tk2dSpriteDefinition.AttachPoint[] points = finalBody.Collection.GetAttachPoints(finalBody.spriteId);
                if (points != null)
                    foreach (tk2dSpriteDefinition.AttachPoint candidate in points)
                        if (candidate.name == "jetpack") { point = candidate; break; }
                if (point == null) { Clear(); return; }
                if (anchor == null)
                {
                    anchor = new GameObject("EtgmBattleStandardAnchor").transform;
                    anchor.SetParent(finalBody.transform, false);
                }
                anchor.localPosition = Vector3.Scale(point.position, finalBody.scale);
                anchor.localScale = finalBody.scale;
                anchor.localEulerAngles = new Vector3(0f, 0f, point.angle * Mathf.Sign(finalBody.scale.x) * Mathf.Sign(finalBody.scale.y));
            }
            if (Sprite == null)
            {
                Sprite = new GameObject("EtgmBattleStandard_" + frame.Slot).AddComponent<tk2dSprite>();
                Sprite.ignoresTiltworldDepth = true;
                body = finalBody; instance = frame.Instance;
            }
            Sprite.transform.SetParent(attached ? anchor : null, false);
            if (Sprite.Collection != template.Collection || Sprite.spriteId != frame.Sprite)
                Sprite.SetSprite(template.Collection, frame.Sprite);
            Sprite.scale = frame.SpriteScale;
            Sprite.FlipX = (frame.Flags & PlayerBattleStandardWire.FlipX) != 0;
            Sprite.FlipY = (frame.Flags & PlayerBattleStandardWire.FlipY) != 0;
            Sprite.IsPerpendicular = (frame.Flags & PlayerBattleStandardWire.Perpendicular) != 0;
            Sprite.HeightOffGround = frame.Height;
            Sprite.color = frame.Color;
            Sprite.gameObject.layer = frame.Layer;
            Sprite.renderer.sortingLayerID = frame.SortingLayer;
            Sprite.renderer.sortingOrder = frame.SortingOrder;
            Sprite.transform.localPosition = frame.Position;
            Sprite.transform.localRotation = Quaternion.Euler(frame.Euler);
            Sprite.transform.localScale = frame.Scale;
            if (attached)
            {
                Vector3 position = Sprite.transform.position;
                float deltaY = position.y - finalBody.transform.position.y;
                position.z = finalBody.transform.position.z + frame.Depth + (finalBody.IsPerpendicular ? -deltaY : deltaY);
                Sprite.transform.position = position;
            }
            Sprite.ForceRotationRebuild();
            Sprite.renderer.enabled = (frame.Flags & PlayerBattleStandardWire.Visible) != 0
                && finalBody.renderer.enabled && finalBody.gameObject.activeInHierarchy;
        }

        internal void Clear()
        {
            if (Sprite != null)
            {
                Sprite.renderer.enabled = false;
                Object.Destroy(Sprite.gameObject);
                Sprite = null;
            }
            if (anchor != null) { Object.Destroy(anchor.gameObject); anchor = null; }
            body = null; instance = 0;
        }
    }
}
