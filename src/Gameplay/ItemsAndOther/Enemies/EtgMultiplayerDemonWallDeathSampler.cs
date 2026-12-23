using System;
using System.Text;
using UnityEngine;

namespace EtgMultiplayer
{
    // Local host observations only. No native death entry, animation, or gameplay writes.
    public sealed class DemonWallDeathSampler
    {
        public const string Guid = "f3b04a067a65492f8b279130323b41f0";
        public const string CollectionName = "Boss_Demonwall_Collection";
        public const string ShadowCollectionName = "Shadow_Collection";
        public const int PartCount = 7;
        public enum Part { Body, DeathEyes, DeathOil, Eyes, Mouth, Spew, Shadow }

        public struct SpriteState
        {
            public bool Present, Visible, FlipX, FlipY, Perpendicular;
            public tk2dSpriteCollectionData Collection;
            public Material Material;
            public int SpriteId, Layer, SortingLayer, SortingOrder;
            public Vector3 Position, TransformScale, SpriteScale;
            public Quaternion Rotation;
            public Color Color;
            public float Height;
        }

        public sealed class Frame
        {
            public float SampledAt;
            public bool Ended;
            public readonly SpriteState[] Parts = new SpriteState[PartCount];
        }

        private readonly GameObject root;
        private readonly tk2dSpriteCollectionData collection;
        private readonly tk2dSpriteCollectionData shadowCollection;
        private readonly tk2dBaseSprite[] sources;
        private Frame current = new Frame(), scratch = new Frame();
        private float lastSample = -1f;

        // Borrowed until the next successful sample. Resource references are process-local,
        // not a wire contract. Keep the sprite objects independently of the retiring AIActor.
        public Frame Current { get { return current; } }

        public DemonWallDeathSampler(AIActor actor)
        {
            if (actor == null || actor.EnemyGuid != Guid || actor.sprite == null)
                throw new InvalidOperationException("DemonWall capture actor unavailable");
            DemonWallDeathController death = actor.GetComponent<DemonWallDeathController>();
            if (death == null || death.deathEyes == null || death.deathOil == null)
                throw new InvalidOperationException("DemonWall death references unavailable");
            root = actor.gameObject;
            collection = actor.sprite.Collection;
            if (collection == null || collection.name != CollectionName)
                throw new InvalidOperationException("DemonWall collection unavailable");
            tk2dBaseSprite shadowPrefab = AuthoredShadow(actor);
            shadowCollection = shadowPrefab.Collection;
            sources = new tk2dBaseSprite[] {
                actor.sprite, Resolve("death eyes"), Resolve("death"),
                Resolve("eyes"), Resolve("mouth"), Resolve("spew"), ResolveShadow(actor, shadowPrefab)
            };
            if (sources[0].gameObject != root
                || sources[1].gameObject != death.deathEyes || sources[2].gameObject != death.deathOil)
                throw new InvalidOperationException("DemonWall death references differ from authored children");
            for (int i = 0; i < PartCount; i++)
            {
                tk2dBaseSprite source = sources[i];
                if (i == (int)Part.Shadow && source == null) continue;
                if (source.GetType() != typeof(tk2dSprite) || source.Collection != CollectionFor(i)
                    || source.renderer == null || source.renderer.sharedMaterial == null || source.IsOutlineSprite)
                    throw new InvalidOperationException("DemonWall sprite resource unavailable: " + (Part)i);
            }
            // Do not silently omit an unexpected native sprite or particle renderer,
            // but ignore transient status/debuff VFX children (e.g. VFX_Poison_Status)
            // attached dynamically during combat so death capture never aborts (#22).
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                tk2dBaseSprite sprite = renderer.GetComponent<tk2dBaseSprite>();
                if (sprite != null && sprite.IsOutlineSprite && sprite.renderer == renderer) continue;
                if (IsTransientStatusVfxRenderer(renderer, sprite)) continue;
                bool found = false;
                foreach (tk2dBaseSprite source in sources)
                    if (source != null && source.renderer == renderer) { found = true; break; }
                if (!found) throw new InvalidOperationException(
                    "DemonWall renderer not represented: " + DescribeRenderer(renderer));
            }
        }

        internal static bool IsTransientStatusVfxName(string goName, string collectionName)
        {
            if (!string.IsNullOrEmpty(collectionName)
                && collectionName.IndexOf("VFX", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            if (!string.IsNullOrEmpty(goName)
                && (goName.StartsWith("VFX_", StringComparison.OrdinalIgnoreCase)
                    || goName.IndexOf("Status", StringComparison.OrdinalIgnoreCase) >= 0
                    || goName.IndexOf("Poison", StringComparison.OrdinalIgnoreCase) >= 0
                    || goName.IndexOf("Fire", StringComparison.OrdinalIgnoreCase) >= 0
                    || goName.IndexOf("Freeze", StringComparison.OrdinalIgnoreCase) >= 0))
                return true;
            return false;
        }

        private static bool IsTransientStatusVfxRenderer(Renderer renderer, tk2dBaseSprite sprite)
        {
            if (renderer == null) return true;
            string colName = sprite != null && sprite.Collection != null ? sprite.Collection.name : null;
            string goName = renderer.gameObject != null ? renderer.gameObject.name : null;
            return IsTransientStatusVfxName(goName, colName);
        }

        internal static tk2dBaseSprite AuthoredShadow(AIActor actor)
        {
            if (!actor.HasShadow || actor.ShadowPrefab == null || actor.ShadowPrefab.name != "DemonWallShadow")
                throw new InvalidOperationException("DemonWall authored shadow unavailable");
            var sprite = ShadowSprite(actor.ShadowPrefab);
            if (sprite.Collection == null || sprite.Collection.name != ShadowCollectionName
                || sprite.spriteId != 0 || sprite.Collection.spriteDefinitions == null
                || sprite.Collection.spriteDefinitions.Length == 0
                || sprite.Collection.spriteDefinitions[0] == null
                || sprite.Collection.spriteDefinitions[0].name != "demonwall_shadow_001")
                throw new InvalidOperationException("DemonWall authored shadow identity differs");
            return sprite;
        }

        private static tk2dBaseSprite ShadowSprite(GameObject node)
        {
            var sprites = node.GetComponents<tk2dBaseSprite>();
            var renderers = node.GetComponents<Renderer>();
            if (node.transform.childCount != 0 || sprites.Length != 1
                || sprites[0].GetType() != typeof(tk2dSprite) || sprites[0].IsOutlineSprite
                || renderers.Length != 1 || renderers[0] != sprites[0].renderer
                || renderers[0].sharedMaterial == null)
                throw new InvalidOperationException("DemonWall shadow structure differs");
            return sprites[0];
        }

        private tk2dBaseSprite ResolveShadow(AIActor actor, tk2dBaseSprite prefab)
        {
            // The database prefab has no live shadow. Never sample it as a runtime instance.
            if (actor.ShadowObject == null) return null;
            if (actor.ShadowObject == actor.ShadowPrefab || actor.ShadowObject.transform.parent != root.transform)
                throw new InvalidOperationException("DemonWall shadow instance differs");
            var sprite = ShadowSprite(actor.ShadowObject);
            if (sprite.Collection != prefab.Collection || sprite.spriteId != prefab.spriteId)
                throw new InvalidOperationException("DemonWall shadow resource differs");
            return sprite;
        }

        private tk2dSpriteCollectionData CollectionFor(int part)
        { return part == (int)Part.Shadow ? shadowCollection : collection; }

        // Only on rejected enrollment: shared references avoid material instantiation.
        private string DescribeRenderer(Renderer renderer)
        {
            StringBuilder text = new StringBuilder();
            text.Append("rootId=").Append(root.GetInstanceID());
            text.Append(" rendererId=").Append(renderer.GetInstanceID());
            text.Append(" type=").Append(DiagnosticName(renderer.GetType().FullName));
            text.Append(" enabled=").Append(renderer.enabled);
            text.Append(" active=").Append(renderer.gameObject.activeInHierarchy);
            text.Append(" layer=").Append(renderer.gameObject.layer);
            text.Append(" pathLeafToRoot=");
            Transform node = renderer.transform;
            int depth = 0;
            while (node != null && depth++ < 16)
            {
                text.Append('/').Append(DiagnosticName(node.name));
                text.Append('#').Append(node.GetInstanceID());
                if (node == root.transform) break;
                node = node.parent;
            }
            if (node != root.transform) text.Append("/...");
            text.Append(" components=");
            Component[] components = renderer.GetComponents<Component>();
            for (int i = 0; i < components.Length && i < 12; i++)
            {
                if (i != 0) text.Append(',');
                text.Append(components[i] == null ? "missing" : DiagnosticName(components[i].GetType().FullName));
            }
            if (components.Length > 12) text.Append(",...");
            tk2dBaseSprite sprite = renderer.GetComponent<tk2dBaseSprite>();
            if (sprite != null)
            {
                text.Append(" sprite=").Append(sprite.spriteId);
                text.Append(" collection=").Append(DiagnosticName(sprite.Collection == null ? null : sprite.Collection.name));
                text.Append(" outline=").Append(sprite.IsOutlineSprite);
                text.Append(" ownsRenderer=").Append(sprite.renderer == renderer);
            }
            Material material = renderer.sharedMaterial;
            text.Append(" materialId=").Append(material == null ? 0 : material.GetInstanceID());
            text.Append(" material=").Append(DiagnosticName(material == null ? null : material.name));
            text.Append(" shader=").Append(DiagnosticName(material == null || material.shader == null ? null : material.shader.name));
            return text.ToString();
        }

        private static string DiagnosticName(string name)
        {
            if (name == null) return "none";
            if (name.Length > 96) name = name.Substring(0, 96) + "...";
            return name.Replace('\r', '?').Replace('\n', '?').Replace('\t', '?');
        }

        private tk2dBaseSprite Resolve(string name)
        {
            tk2dBaseSprite result = null;
            for (int i = 0; i < root.transform.childCount; i++)
            {
                Transform child = root.transform.GetChild(i);
                if (child.name != name) continue;
                tk2dBaseSprite[] sprites = child.GetComponents<tk2dBaseSprite>();
                if (result != null || sprites.Length != 1 || child.childCount != 0)
                    throw new InvalidOperationException("DemonWall child ambiguous: " + name);
                result = sprites[0];
            }
            if (result == null) throw new InvalidOperationException("DemonWall child missing: " + name);
            return result;
        }

        public void Sample(float now)
        {
            if (!Finite(now) || now < 0f || now < lastSample)
                throw new ArgumentOutOfRangeException("now");
            bool ended = root == null;
            for (int i = 0; i < PartCount; i++)
            {
                tk2dBaseSprite source = sources[i];
                SpriteState state = new SpriteState();
                if (!ended && source != null)
                {
                    if (source.Collection != CollectionFor(i) || source.renderer == null
                        || source.renderer.sharedMaterial == null || source.spriteId < 0
                        || source.Collection.spriteDefinitions == null
                        || source.spriteId >= source.Collection.spriteDefinitions.Length
                        || source.Collection.spriteDefinitions[source.spriteId] == null)
                        throw new InvalidOperationException("DemonWall live sprite unavailable: " + (Part)i);
                    Transform transform = source.transform;
                    Renderer renderer = source.renderer;
                    state = new SpriteState {
                        Present = true, Visible = renderer.enabled && source.gameObject.activeInHierarchy,
                        Collection = source.Collection, Material = renderer.sharedMaterial,
                        SpriteId = source.spriteId, Layer = source.gameObject.layer,
                        SortingLayer = renderer.sortingLayerID, SortingOrder = renderer.sortingOrder,
                        Position = transform.position, Rotation = transform.rotation,
                        TransformScale = transform.lossyScale, SpriteScale = source.scale,
                        Color = source.color, Height = source.HeightOffGround,
                        FlipX = source.FlipX, FlipY = source.FlipY, Perpendicular = source.IsPerpendicular
                    };
                    if (!Valid(state)) throw new InvalidOperationException("DemonWall nonfinite sprite pose: " + (Part)i);
                }
                scratch.Parts[i] = state;
            }
            scratch.SampledAt = now;
            scratch.Ended = ended;
            Frame previous = current;
            current = scratch;
            scratch = previous;
            lastSample = now;
        }

        private static bool Valid(SpriteState state)
        {
            return Finite(state.Position) && Finite(state.TransformScale) && Finite(state.SpriteScale)
                && Finite(state.Rotation.x) && Finite(state.Rotation.y)
                && Finite(state.Rotation.z) && Finite(state.Rotation.w)
                && Finite(state.Color.r) && Finite(state.Color.g)
                && Finite(state.Color.b) && Finite(state.Color.a) && Finite(state.Height);
        }

        private static bool Finite(Vector3 value) { return Finite(value.x) && Finite(value.y) && Finite(value.z); }
        private static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
    }
}
