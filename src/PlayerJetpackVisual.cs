using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class PlayerJetpackVisual
    {
        internal GameObject Root;
        internal tk2dSprite[] Sprites;
        private TileSpriteClipper floorClipper;
        private Transform anchor;
        private tk2dBaseSprite body;
        private uint instance;

        internal void Apply(PlayerJetpackWire.Frame frame, tk2dBaseSprite finalBody, GameObject template)
        {
            if ((frame.Flags & PlayerJetpackWire.Present) == 0) { Clear(); return; }
            if (body != finalBody || instance != frame.Instance) Clear();
            bool attached = (frame.Flags & PlayerJetpackWire.Attached) != 0;
            tk2dSpriteDefinition.AttachPoint point = null;
            if (attached)
            {
                tk2dSpriteDefinition.AttachPoint[] points = finalBody.Collection.GetAttachPoints(finalBody.spriteId);
                if (points != null)
                    foreach (tk2dSpriteDefinition.AttachPoint candidate in points)
                        if (candidate.name == "jetpack") { point = candidate; break; }
                if (point == null) { Clear(); return; }
            }
            if (anchor == null) anchor = new GameObject("EtgmJetpackAnchor_" + frame.Slot).transform;
            anchor.SetParent(attached ? finalBody.transform : null, false);
            anchor.localPosition = attached ? Vector3.Scale(point.position, finalBody.scale) : Vector3.zero;
            anchor.localScale = attached ? finalBody.scale : Vector3.one;
            anchor.localEulerAngles = attached
                ? new Vector3(0f, 0f, point.angle * Mathf.Sign(finalBody.scale.x) * Mathf.Sign(finalBody.scale.y)) : Vector3.zero;
            if (Root == null)
            {
                Root = Object.Instantiate(template);
                Root.transform.SetParent(anchor, false);
                Sprites = new[] { Root.GetComponent<tk2dSprite>(), Root.transform.Find("exhaust").GetComponent<tk2dSprite>(),
                    Root.transform.Find("floor").GetComponent<tk2dSprite>() };
                foreach (tk2dSpriteAnimator animator in Root.GetComponentsInChildren<tk2dSpriteAnimator>(true))
                {
                    animator.enabled = false;
                    Object.Destroy(animator);
                }
                floorClipper = Sprites[2].GetComponent<TileSpriteClipper>();
                floorClipper.enabled = false;
                foreach (tk2dSprite sprite in Sprites)
                {
                    sprite.ignoresTiltworldDepth = true;
                    sprite.gameObject.SetActive(true);
                }
                body = finalBody; instance = frame.Instance;
            }
            ApplyPart(Sprites[0], frame.Root);
            ApplyPart(Sprites[1], frame.Exhaust);
            ApplyPart(Sprites[2], frame.Floor);
            if (attached)
            {
                ApplyDepth(Sprites[0], frame.Root.Depth);
                ApplyDepth(Sprites[1], frame.Exhaust.Depth);
                ApplyDepth(Sprites[2], frame.Floor.Depth);
            }
            floorClipper.DoClip();
        }

        private void ApplyPart(tk2dSprite sprite, PlayerJetpackWire.Part part)
        {
            if (sprite.spriteId != part.Sprite) sprite.SetSprite(sprite.Collection, part.Sprite);
            sprite.scale = part.SpriteScale;
            sprite.FlipX = (part.Flags & PlayerJetpackWire.FlipX) != 0;
            sprite.FlipY = (part.Flags & PlayerJetpackWire.FlipY) != 0;
            sprite.IsPerpendicular = (part.Flags & PlayerJetpackWire.Perpendicular) != 0;
            sprite.HeightOffGround = part.Height;
            sprite.color = part.Color;
            sprite.gameObject.layer = part.Layer;
            sprite.renderer.sortingLayerID = part.SortingLayer;
            sprite.renderer.sortingOrder = part.SortingOrder;
            sprite.transform.localPosition = part.Position;
            sprite.transform.localRotation = Quaternion.Euler(part.Euler);
            sprite.transform.localScale = part.Scale;
            sprite.ForceRotationRebuild();
            sprite.renderer.enabled = (part.Flags & PlayerJetpackWire.Visible) != 0
                && body.renderer.enabled && body.gameObject.activeInHierarchy;
        }

        private void ApplyDepth(tk2dSprite sprite, float residual)
        {
            Vector3 position = sprite.transform.position;
            float deltaY = position.y - body.transform.position.y;
            position.z = body.transform.position.z + residual + (body.IsPerpendicular ? -deltaY : deltaY);
            sprite.transform.position = position;
        }

        internal void Clear()
        {
            if (Root != null)
            {
                foreach (tk2dSprite sprite in Sprites) sprite.renderer.enabled = false;
                Object.Destroy(Root);
            }
            if (anchor != null) Object.Destroy(anchor.gameObject);
            Root = null; Sprites = null; floorClipper = null; anchor = null; body = null; instance = 0;
        }
    }
}
