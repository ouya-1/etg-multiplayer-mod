using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class StatueEyeVisualReplay
    {
        internal static List<BeholsterChargeWire.Sprite> Sample(EtgMultiplayerPlugin.StatueEyeOwner owner, float now)
        {
            BossStatuesIntroDoer intro = owner.statue.GetComponentInParent<BossStatuesIntroDoer>();
            foreach (tk2dSprite source in new List<tk2dSprite>(owner.sources.Keys))
                if (source == null || !source.gameObject.activeInHierarchy
                    || source.GetComponentInParent<BossStatueController>() != owner.statue) owner.sources.Remove(source);
            bool alive = owner.actor.healthHaver != null && !owner.actor.healthHaver.IsDead;
            if (alive && intro != null && intro.eyeVfx != null && !intro.IsIntroFinished)
                intro.eyeVfx.ForEach(delegate(GameObject go) {
                    if (go == null || !go.activeInHierarchy) return;
                    foreach (tk2dSprite sprite in go.GetComponentsInChildren<tk2dSprite>(true))
                    {
                        if (sprite == null || sprite.IsOutlineSprite || owner.sources.ContainsKey(sprite)
                            || sprite.GetComponentInParent<BossStatueController>() != owner.statue) continue;
                        if (owner.sources.Count >= 8) throw new InvalidOperationException("Statue eye source capacity");
                        if (++owner.nextId == 0) ++owner.nextId;
                        owner.sources.Add(sprite, owner.nextId);
                    }
                });
            List<BeholsterChargeWire.Sprite> sprites = new List<BeholsterChargeWire.Sprite>();
            foreach (KeyValuePair<tk2dSprite, uint> pair in owner.sources)
            {
                tk2dSprite sprite = pair.Key;
                if (!alive || intro == null || intro.IsIntroFinished || sprite == null || !sprite.gameObject.activeInHierarchy
                    || sprite.renderer == null || !sprite.renderer.enabled || sprite.Collection == null
                    || sprite.spriteId < 0 || sprite.spriteId > ushort.MaxValue) continue;
                Vector3 pos = sprite.transform.position, scale = sprite.transform.lossyScale;
                Color32 color = sprite.color;
                sprites.Add(new BeholsterChargeWire.Sprite { Id = pair.Value, Kind = BeholsterChargeWire.Up,
                    Collection = BossChildrenWire.Key(sprite.Collection.name), Frame = (ushort)sprite.spriteId,
                    Flags = (byte)((sprite.FlipX ? 1 : 0) | (sprite.FlipY ? 2 : 0) | (sprite.IsPerpendicular ? 4 : 0)),
                    X = pos.x, Y = pos.y, Z = pos.z, Angle = sprite.transform.eulerAngles.z,
                    ScaleX = scale.x, ScaleY = scale.y, Height = sprite.HeightOffGround,
                    R = color.r, G = color.g, B = color.b, A = color.a });
            }
            if (sprites.Count > 0) owner.visibleAt = now;
            else if (now - owner.visibleAt > BeholsterChargeWire.EndReplayFor) return null;
            return sprites;
        }

        internal static void Draw(int id, BeholsterChargeWire.Frame frame, bool valid, tk2dSprite source,
            Dictionary<uint, tk2dSpriteCollectionData> collections, Dictionary<uint, tk2dSprite> sprites,
            Dictionary<uint, ReplaySpriteMesh> meshes, Predicate<tk2dSpriteDefinition> createsCollider,
            Action<tk2dSprite> destroySprite)
        {
            foreach (BeholsterChargeWire.Sprite part in frame.Sprites)
            {
                tk2dSpriteCollectionData collection;
                if (!valid || !collections.TryGetValue(part.Collection, out collection)
                    || collection == null || collection.spriteDefinitions == null || part.Frame >= collection.spriteDefinitions.Length
                    || collection.spriteDefinitions[part.Frame] == null || createsCollider(collection.spriteDefinitions[part.Frame]))
                    throw new InvalidOperationException("Statue eye resource rejected enemy=" + id);
            }
            HashSet<uint> used = new HashSet<uint>();
            foreach (BeholsterChargeWire.Sprite part in frame.Sprites)
            {
                used.Add(part.Id);
                tk2dSprite sprite;
                if (!sprites.TryGetValue(part.Id, out sprite) || sprite == null)
                {
                    GameObject go = new GameObject("EtgmStatueEye_" + id + "_" + part.Id);
                    go.layer = source.gameObject.layer;
                    sprite = go.AddComponent<tk2dSprite>();
                    sprite.renderer.enabled = false;
                    sprite.SetSprite(collections[part.Collection], part.Frame);
                    sprite.usesOverrideMaterial = source.usesOverrideMaterial;
                    if (sprite.usesOverrideMaterial) sprite.renderer.sharedMaterial = source.renderer.sharedMaterial;
                    sprite.ignoresTiltworldDepth = true;
                    sprites[part.Id] = sprite;
                }
                sprite.SetSprite(collections[part.Collection], part.Frame);
                sprite.transform.position = new Vector3(part.X, part.Y, part.Z);
                sprite.transform.rotation = Quaternion.Euler(0, 0, part.Angle);
                sprite.transform.localScale = new Vector3(part.ScaleX, part.ScaleY, 1f);
                sprite.HeightOffGround = part.Height;
                sprite.FlipX = (part.Flags & 1) != 0; sprite.FlipY = (part.Flags & 2) != 0;
                ReplaySpriteMesh.For(meshes, part.Id).Apply(sprite, (part.Flags & 4) != 0);
                sprite.color = new Color32(part.R, part.G, part.B, part.A);
                sprite.UpdateZDepthAttached(part.Z + part.Height, part.Y, sprite.IsPerpendicular);
                sprite.renderer.enabled = true;
            }
            foreach (uint key in new List<uint>(sprites.Keys))
                if (!used.Contains(key)) { destroySprite(sprites[key]); sprites.Remove(key); meshes.Remove(key); }
        }

        internal static void Retire(Dictionary<uint, tk2dSprite> sprites, Action<tk2dSprite> destroySprite)
        {
            foreach (tk2dSprite sprite in sprites.Values) destroySprite(sprite);
        }
    }
}
