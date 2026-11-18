using System;
using UnityEngine;

namespace EtgMultiplayer
{
    public sealed class DemonWallDeathVisual : IDisposable
    {
        private readonly ushort enemy;
        private readonly DemonWallDeathResources resources;
        private readonly tk2dSprite[] sprites = new tk2dSprite[DemonWallDeathWire.PartCount];
        private readonly GameObject[] roots = new GameObject[DemonWallDeathWire.PartCount];
        private readonly Material[] materials = new Material[DemonWallDeathWire.PartCount];
        private readonly uint[] materialKeys = new uint[DemonWallDeathWire.PartCount];
        private readonly ReplaySpriteMesh[] meshes = new ReplaySpriteMesh[DemonWallDeathWire.PartCount];
        private readonly tk2dSpriteCollectionData[] admittedCollections = new tk2dSpriteCollectionData[DemonWallDeathWire.PartCount];
        private readonly Material[] admittedMaterials = new Material[DemonWallDeathWire.PartCount];
        private uint sequence;
        private bool hasSequence, disposed;

        public DemonWallDeathVisual(ushort enemy, DemonWallDeathResources resources)
        {
            if (resources == null) throw new ArgumentNullException("resources");
            this.enemy = enemy; this.resources = resources;
        }

        public bool Apply(DemonWallDeathWire.Frame frame)
        {
            if (disposed || frame == null || frame.Enemy != enemy || frame.Sequence == 0
                || (hasSequence && unchecked((int)(frame.Sequence - sequence)) <= 0)
                || !DemonWallDeathWire.ValidFrame(frame)) return false;
            try
            {
                if (frame.Ended) { Dispose(); return true; }
                // Resolve the whole frame before allocating or changing any sprite.
                for (int i = 0; i < sprites.Length; i++)
                    if (frame.Parts[i].Present && !resources.TryResolve(i, frame.Parts[i].SpriteId,
                        frame.Parts[i].MaterialKey, out admittedCollections[i], out admittedMaterials[i]))
                        throw new InvalidOperationException("DemonWall visual resource unavailable: " + i);
                for (int i = 0; i < sprites.Length; i++)
                {
                    var part = frame.Parts[i];
                    if (!part.Present) { DestroyPart(i); continue; }
                    if (sprites[i] == null)
                    {
                        DestroyPart(i);
                        var go = new GameObject("EtgmDemonWallDeath_" + enemy + "_" + i);
                        roots[i] = go;
                        meshes[i] = new ReplaySpriteMesh();
                        try { sprites[i] = go.AddComponent<tk2dSprite>(); }
                        catch { UnityEngine.Object.Destroy(go); throw; }
                    }
                    var sprite = sprites[i];
                    if (sprite.renderer == null)
                        throw new InvalidOperationException("DemonWall visual renderer unavailable: " + i);
                    sprite.renderer.enabled = false;
                    if (materials[i] == null || materialKeys[i] != part.MaterialKey)
                    {
                        var material = new Material(admittedMaterials[i]);
                        if (materials[i] != null) UnityEngine.Object.Destroy(materials[i]);
                        materials[i] = material;
                        materialKeys[i] = part.MaterialKey;
                    }
                    sprite.OverrideMaterialMode = tk2dBaseSprite.SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_COMPLEX;
                    sprite.renderer.sharedMaterial = materials[i];
                    sprite.ignoresTiltworldDepth = true;
                    sprite.SetSprite(admittedCollections[i], part.SpriteId);
                    sprite.scale = part.SpriteScale;
                    sprite.FlipX = part.FlipX; sprite.FlipY = part.FlipY;
                    // IsPerpendicular rebuilds vertices using world rotation and lossy scale.
                    sprite.transform.rotation = part.Rotation;
                    sprite.transform.localScale = part.TransformScale;
                    meshes[i].Apply(sprite, part.Perpendicular);
                    sprite.HeightOffGround = part.Height;
                    sprite.color = part.Color;
                    sprite.transform.position = part.Position;
                    sprite.UpdateZDepthAttached(part.Position.z + part.Height, part.Position.y, part.Perpendicular);
                    // Preserve the transmitted Z exactly even when Z + height loses float precision.
                    sprite.transform.position = part.Position;
                    sprite.gameObject.layer = part.Layer;
                    sprite.renderer.sortingLayerID = part.SortingLayer;
                    sprite.renderer.sortingOrder = part.SortingOrder;
                }
                for (int i = 0; i < sprites.Length; i++)
                    if (sprites[i] != null) sprites[i].renderer.enabled = frame.Parts[i].Visible;
                sequence = frame.Sequence; hasSequence = true;
                return true;
            }
            catch { Dispose(); throw; }
            finally
            {
                Array.Clear(admittedCollections, 0, admittedCollections.Length);
                Array.Clear(admittedMaterials, 0, admittedMaterials.Length);
            }
        }

        private void DestroyPart(int i)
        {
            if (sprites[i] != null && sprites[i].renderer != null)
                sprites[i].renderer.enabled = false;
            if (roots[i] != null) UnityEngine.Object.Destroy(roots[i]);
            if (materials[i] != null) UnityEngine.Object.Destroy(materials[i]);
            roots[i] = null; sprites[i] = null; materials[i] = null; materialKeys[i] = 0;
            meshes[i] = null;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            for (int i = 0; i < sprites.Length; i++) DestroyPart(i);
        }
    }
}
