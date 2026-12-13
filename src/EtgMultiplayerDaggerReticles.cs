using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Brave.BulletScript;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class DaggerSource
        {
            public uint id;
            public byte kind;
            public tk2dSlicedSprite sprite;
        }
        private sealed class DaggerOwner
        {
            public AIActor actor;
            public uint nextId;
            public float sentAt = -1000f, visibleAt = -1000f;
            public readonly List<DaggerSource> sources = new List<DaggerSource>();
        }
        private sealed class DaggerTemplate
        {
            public tk2dSlicedSprite source;
            public bool valid = true;
            public readonly Dictionary<uint, tk2dSpriteCollectionData> collections =
                new Dictionary<uint, tk2dSpriteCollectionData>();
        }
        private sealed class DaggerView
        {
            public AIActor actor;
            public uint sequence;
            public readonly Dictionary<uint, tk2dSlicedSprite> sprites = new Dictionary<uint, tk2dSlicedSprite>();
            public readonly Dictionary<uint, ReplaySpriteMesh> meshes = new Dictionary<uint, ReplaySpriteMesh>();
            public readonly Dictionary<byte, DaggerTemplate> templates = new Dictionary<byte, DaggerTemplate>();
        }
        private static readonly Dictionary<Type, FieldInfo> DaggerLists = new Dictionary<Type, FieldInfo>();
        private readonly Dictionary<int, DaggerOwner> daggerOwners = new Dictionary<int, DaggerOwner>();
        private readonly Dictionary<int, DaggerView> daggerViews = new Dictionary<int, DaggerView>();
        private readonly DaggerReticleWire.Replay daggerReplay = new DaggerReticleWire.Replay();
        // Detach scratch across callbacks so nested calls get independent collections.
        private sealed class DaggerSamples
        {
            public readonly List<DaggerReticleWire.Line> Items = new List<DaggerReticleWire.Line>();
            private readonly Dictionary<int, DaggerReticleWire.Line[]> arrays = new Dictionary<int, DaggerReticleWire.Line[]>();

            public DaggerReticleWire.Line[] Snapshot()
            {
                int count = Items.Count;
                int key = count;
                DaggerReticleWire.Line[] buffer;
                if (!arrays.TryGetValue(key, out buffer))
                {
                    buffer = new DaggerReticleWire.Line[count];
                    if (count <= DaggerReticleWire.MaxLines) arrays.Add(key, buffer);
                }
                Items.CopyTo(buffer);
                return buffer;
            }
        }

        private DaggerSamples daggerSamples = new DaggerSamples();
        private HashSet<uint> daggerUsed;
        private List<uint> daggerKeys;
        private List<int> daggerIds;
        private uint daggerSequence;
        private float daggerTimer;
        private int daggerObservationErrors, daggerResourceErrors, daggerBegins;

        private void InstallDaggerReticleHooks(Harmony harmony)
        {
            foreach (Type type in new Type[] { typeof(ResourcefulRatDaggers1),
                typeof(ResourcefulRatQuickDaggers1), typeof(DraGunKnifeDaggers1) })
            {
                FieldInfo list = AccessTools.Field(type, "m_reticles");
                MethodInfo top = AccessTools.Method(type, "Top");
                // QuickDaggers cleans and fires within one MoveNext. This edge
                // must be observed before control returns to the firing loop.
                MethodInfo ended = AccessTools.Method(type, "CleanupReticles");
                if (list == null || top == null || ended == null)
                    throw new MissingMemberException("Dagger reticle observation: " + type.Name);
                DaggerLists[type] = list;
                harmony.Patch(top, postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DaggerScriptPostfix"));
                harmony.Patch(ended, postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DaggerEndedPostfix"));
            }
        }
        public static void DaggerScriptPostfix(Script __instance, ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted || __result == null) return;
            __result = plugin.ObserveDaggerRoutine(__instance, __result);
        }
        private IEnumerator ObserveDaggerRoutine(Script script, IEnumerator native)
        {
            // Keep every native yield and disposal. Observe only after MoveNext,
            // when the source has finished configuring its position and geometry.
            try
            {
                while (true)
                {
                    bool more = native.MoveNext();
                    ObserveDaggerScript(script);
                    if (!more) yield break;
                    yield return native.Current;
                }
            }
            finally
            {
                IDisposable disposable = native as IDisposable;
                if (disposable != null) disposable.Dispose();
            }
        }
        public static void DaggerEndedPostfix(Script __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.ObserveDaggerScript(__instance);
        }
        private void ObserveDaggerScript(Script script)
        {
            if (IsClient || !hosting || !sessionStarted || !CanCreateEnemyDummies() || script == null) return;
            try
            {
                AIActor actor = script.BulletBank != null ? script.BulletBank.aiActor : null;
                int id;
                if (actor == null || actor.CompanionOwner != null || !TryFindEnemyActor(actor, out id)) return;
                EnemyState authority;
                if (!enemyStates.TryGetValue(id, out authority) || authority.actor != actor
                    || authority.floor != hostFloorCounter) return;
                DaggerOwner owner;
                if (!daggerOwners.TryGetValue(id, out owner))
                {
                    if (daggerOwners.Count >= DaggerReticleWire.MaxOwners) return;
                    daggerOwners[id] = owner = new DaggerOwner { actor = actor };
                }
                if (owner.actor != actor) return;
                // Recycled pooled objects must get a fresh line identity after an end.
                owner.sources.RemoveAll(delegate(DaggerSource s) { return s.sprite == null || !s.sprite.gameObject.activeInHierarchy; });
                FieldInfo field;
                if (!DaggerLists.TryGetValue(script.GetType(), out field)) return;
                IEnumerable list = field.GetValue(script) as IEnumerable;
                if (list == null) return;
                foreach (object item in list)
                {
                    GameObject go = item as GameObject;
                    Component component = item as Component;
                    if (go == null && component != null) go = component.gameObject;
                    tk2dSlicedSprite sprite = go != null ? go.GetComponent<tk2dSlicedSprite>() : null;
                    if (sprite == null || !go.activeInHierarchy) continue;
                    bool known = false;
                    foreach (DaggerSource source in owner.sources) if (source.sprite == sprite) { known = true; break; }
                    if (known) continue;
                    if (owner.sources.Count >= DaggerReticleWire.MaxLines)
                        throw new InvalidOperationException("Dagger reticle source capacity");
                    if (++owner.nextId == 0) owner.nextId++;
                    owner.sources.Add(new DaggerSource { id = owner.nextId, sprite = sprite,
                        kind = script is DraGunKnifeDaggers1 ? DaggerReticleWire.Knife : DaggerReticleWire.Rat });
                    if (++daggerBegins <= 32) LogBoth("Dagger reticle begin enemy=" + id + " line=" + owner.nextId
                        + " script=" + script.GetType().Name);
                }
                SampleDaggerOwner(id, owner, true);
            }
            catch (Exception e)
            {
                if (++daggerObservationErrors <= 8) LogBoth("Dagger reticle observation failed: " + e.Message);
            }
        }
        private void SampleDaggerOwner(int id, DaggerOwner owner, bool edge)
        {
            EnemyState state;
            if (IsClient || !hosting || !sessionStarted || id < 0 || id > ushort.MaxValue
                || !enemyStates.TryGetValue(id, out state) || state.actor != owner.actor
                || state.floor != hostFloorCounter) return;
            float now = Time.unscaledTime;
            if (!edge && now - owner.sentAt < DaggerReticleWire.SampleInterval) return;
            var samples = daggerSamples ?? new DaggerSamples();
            var lines = samples.Items;
            lines.Clear();
            daggerSamples = null;
            try
            {
                bool alive = owner.actor != null && owner.actor.healthHaver != null
                    && !owner.actor.healthHaver.IsDead && !owner.actor.IsGone;
                foreach (DaggerSource source in owner.sources)
                {
                    tk2dSlicedSprite sprite = source.sprite;
                    if (!alive || sprite == null || !sprite.gameObject.activeInHierarchy || sprite.renderer == null
                        || !sprite.renderer.enabled || sprite.Collection == null || sprite.spriteId < 0
                        || sprite.spriteId > ushort.MaxValue) continue;
                    Vector3 pos = sprite.transform.position, scale = sprite.transform.lossyScale;
                    Color32 color = sprite.color;
                    lines.Add(new DaggerReticleWire.Line { Id = source.id, Kind = source.kind,
                        Collection = BossChildrenWire.Key(sprite.Collection.name), Sprite = (ushort)sprite.spriteId,
                        Flags = (byte)((sprite.FlipX ? 1 : 0) | (sprite.FlipY ? 2 : 0) | (sprite.IsPerpendicular ? 4 : 0)),
                        X = pos.x, Y = pos.y, Z = pos.z, Angle = sprite.transform.eulerAngles.z,
                        ScaleX = scale.x, ScaleY = scale.y, Height = sprite.HeightOffGround,
                        Length = sprite.dimensions.x, Width = sprite.dimensions.y,
                        R = color.r, G = color.g, B = color.b, A = color.a });
                }
                owner.sources.RemoveAll(delegate(DaggerSource s) { return s.sprite == null || !s.sprite.gameObject.activeInHierarchy; });
                if (lines.Count != 0) owner.visibleAt = now;
                if (!edge && lines.Count == 0 && now - owner.visibleAt > DaggerReticleWire.EndReplayFor) return;
                if (++daggerSequence == 0) daggerSequence++;
                byte[] packet = DaggerReticleWire.Encode(new DaggerReticleWire.Frame {
                    Enemy = (ushort)id, Sequence = daggerSequence, Lines = samples.Snapshot() }, ProtocolRevision);
                if (packet != null && BroadcastWorldPacket(packet)) owner.sentAt = now;
            }
            finally
            {
                lines.Clear();
                daggerSamples = samples;
            }
        }
        private void HandleDaggerReticles(byte[] packet)
        {
            if (!IsClient || !sessionStarted) return;
            DaggerReticleWire.Frame frame;
            if (DaggerReticleWire.TryRead(packet, ProtocolRevision, out frame))
                daggerReplay.Accept(frame, Time.unscaledTime, IsEnemyTombstoned(frame.Enemy));
        }
        private static void AddDaggerCollection(DaggerTemplate template, tk2dSpriteCollectionData collection)
        {
            if (collection == null) return;
            uint key = BossChildrenWire.Key(collection.name);
            tk2dSpriteCollectionData prior;
            if (key == 0 || (template.collections.TryGetValue(key, out prior) && prior.name != collection.name))
                template.valid = false;
            else template.collections[key] = collection;
        }
        private DaggerTemplate GetDaggerTemplate(DaggerView view, byte kind)
        {
            DaggerTemplate template;
            if (view.templates.TryGetValue(kind, out template)) return template;
            view.templates[kind] = template = new DaggerTemplate();
            GameObject prefab = null;
            ResourcefulRatController rat = view.actor.GetComponent<ResourcefulRatController>();
            DraGunKnifeController knife = view.actor.GetComponent<DraGunKnifeController>();
            if (kind == DaggerReticleWire.Rat && rat != null) prefab = rat.ReticleQuad;
            if (kind == DaggerReticleWire.Knife && knife != null) prefab = knife.ReticleQuad;
            template.source = prefab != null ? prefab.GetComponent<tk2dSlicedSprite>() : null;
            if (template.source == null) { template.valid = false; return template; }
            AddDaggerCollection(template, template.source.Collection);
            tk2dSpriteAnimator animator = prefab.GetComponent<tk2dSpriteAnimator>();
            if (animator != null && animator.Library != null && animator.Library.clips != null)
                foreach (tk2dSpriteAnimationClip clip in animator.Library.clips)
                    if (clip != null && clip.frames != null)
                        foreach (tk2dSpriteAnimationFrame frame in clip.frames)
                            if (frame != null) AddDaggerCollection(template, frame.spriteCollection);
            return template;
        }
        private bool DrawDaggerFrame(int id, AIActor actor, DaggerReticleWire.Frame frame)
        {
            DaggerView view;
            if (!daggerViews.TryGetValue(id, out view) || view.actor != actor)
            {
                DestroyDaggerView(id);
                daggerViews[id] = view = new DaggerView { actor = actor };
            }
            if (view.sequence == frame.Sequence)
            {
                foreach (tk2dSlicedSprite sprite in view.sprites.Values)
                    if (sprite != null) sprite.renderer.enabled = true;
                return true;
            }
            // Resolve the entire set before showing it; unknown assets cannot leave a partial tell.
            foreach (DaggerReticleWire.Line line in frame.Lines)
            {
                DaggerTemplate template = GetDaggerTemplate(view, line.Kind);
                tk2dSpriteCollectionData collection;
                if (!template.valid || !template.collections.TryGetValue(line.Collection, out collection)
                    || collection == null || collection.spriteDefinitions == null
                    || line.Sprite >= collection.spriteDefinitions.Length || collection.spriteDefinitions[line.Sprite] == null)
                {
                    HideDaggerView(id);
                    if (++daggerResourceErrors <= 8) LogBoth("Dagger reticle resource rejected enemy=" + id);
                    return false;
                }
            }
            HashSet<uint> used = daggerUsed ?? new HashSet<uint>();
            List<uint> keys = daggerKeys ?? new List<uint>();
            daggerUsed = null;
            daggerKeys = null;
            try
            {
                foreach (DaggerReticleWire.Line line in frame.Lines)
                {
                    used.Add(line.Id);
                    DaggerTemplate template = GetDaggerTemplate(view, line.Kind);
                    tk2dSlicedSprite sprite;
                    if (!view.sprites.TryGetValue(line.Id, out sprite) || sprite == null)
                    {
                        GameObject go = new GameObject("EtgmDaggerReticle_" + id + "_" + line.Id);
                        go.layer = template.source.gameObject.layer;
                        sprite = go.AddComponent<tk2dSlicedSprite>();
                        sprite.renderer.enabled = false;
                        sprite.CreateBoxCollider = false;
                        sprite.SetSprite(template.collections[line.Collection], line.Sprite);
                        sprite.anchor = template.source.anchor;
                        sprite.anchorOffset = template.source.anchorOffset;
                        sprite.BorderOnly = template.source.BorderOnly;
                        sprite.TileStretchedSprites = template.source.TileStretchedSprites;
                        sprite.borderTop = template.source.borderTop; sprite.borderBottom = template.source.borderBottom;
                        sprite.borderLeft = template.source.borderLeft; sprite.borderRight = template.source.borderRight;
                        sprite.borderCornerBottom = template.source.borderCornerBottom;
                        sprite.usesOverrideMaterial = template.source.usesOverrideMaterial;
                        if (sprite.usesOverrideMaterial) sprite.renderer.sharedMaterial = template.source.renderer.sharedMaterial;
                        sprite.ignoresTiltworldDepth = true;
                        view.sprites[line.Id] = sprite;
                    }
                    sprite.SetSprite(template.collections[line.Collection], line.Sprite);
                    sprite.transform.position = new Vector3(line.X, line.Y, line.Z);
                    sprite.transform.rotation = Quaternion.Euler(0f, 0f, line.Angle);
                    sprite.transform.localScale = new Vector3(line.ScaleX, line.ScaleY, 1f);
                    sprite.dimensions = new Vector2(line.Length, line.Width);
                    sprite.HeightOffGround = line.Height;
                    sprite.FlipX = (line.Flags & 1) != 0; sprite.FlipY = (line.Flags & 2) != 0;
                    ReplaySpriteMesh.For(view.meshes, line.Id).Apply(sprite, (line.Flags & 4) != 0);
                    sprite.color = new Color32(line.R, line.G, line.B, line.A);
                    sprite.UpdateZDepthAttached(line.Z + line.Height, line.Y, sprite.IsPerpendicular);
                    sprite.renderer.enabled = true;
                }
                keys.AddRange(view.sprites.Keys);
                foreach (uint line in keys)
                    if (!used.Contains(line))
                    {
                        DestroyDaggerSprite(view.sprites[line]); view.sprites.Remove(line); view.meshes.Remove(line);
                    }
                view.sequence = frame.Sequence;
                return true;
            }
            finally
            {
                used.Clear();
                daggerUsed = used;
                keys.Clear();
                daggerKeys = keys;
            }
        }
        private static void DestroyDaggerSprite(tk2dSlicedSprite sprite)
        {
            if (sprite == null) return;
            sprite.renderer.enabled = false; UnityEngine.Object.Destroy(sprite.gameObject);
        }
        private void HideDaggerView(int id)
        {
            DaggerView view;
            if (daggerViews.TryGetValue(id, out view))
                foreach (tk2dSlicedSprite sprite in view.sprites.Values)
                    if (sprite != null) sprite.renderer.enabled = false;
        }
        private void DestroyDaggerView(int id)
        {
            DaggerView view;
            if (daggerViews.TryGetValue(id, out view))
            {
                foreach (tk2dSlicedSprite sprite in view.sprites.Values) DestroyDaggerSprite(sprite);
                view.meshes.Clear();
            }
            daggerViews.Remove(id);
        }
        private void TickDaggerReticles(float dt)
        {
            if (!sessionStarted || !CanCreateEnemyDummies())
            {
                foreach (int id in daggerViews.Keys) HideDaggerView(id);
                return;
            }
            if (!IsClient)
            {
                if (!hosting) return;
                daggerTimer += dt;
                if (daggerTimer < DaggerReticleWire.SampleInterval) return;
                daggerTimer = 0f;
                List<int> ids = daggerIds ?? new List<int>();
                daggerIds = null;
                try
                {
                    foreach (KeyValuePair<int, DaggerOwner> pair in daggerOwners)
                    {
                        if (!enemyStates.ContainsKey(pair.Key)) ids.Add(pair.Key);
                        else SampleDaggerOwner(pair.Key, pair.Value, false);
                    }
                    foreach (int id in ids) DropDaggerReticles(id);
                }
                finally
                {
                    ids.Clear();
                    daggerIds = ids;
                }
                return;
            }
            foreach (KeyValuePair<ushort, DaggerReticleWire.Replay.Entry> pair in daggerReplay.Entries)
            {
                EnemyState state;
                if (!IsEnemyTombstoned(pair.Key) && DaggerReticleWire.Fresh(pair.Value.At, Time.unscaledTime)
                    && enemyStates.TryGetValue(pair.Key, out state) && state.floor == myFloor
                    && state.visible && state.actor != null && state.actor.gameObject.activeInHierarchy
                    && !state.actor.IsGone && state.actor.healthHaver != null && !state.actor.healthHaver.IsDead)
                    DrawDaggerFrame(pair.Key, state.actor, pair.Value.Frame);
                else DestroyDaggerView(pair.Key);
            }
        }
        private void DropDaggerReticles(int id)
        {
            daggerOwners.Remove(id);
            if (id >= 0 && id <= ushort.MaxValue) daggerReplay.Remove((ushort)id);
            DestroyDaggerView(id);
        }
        private void ClearDaggerReticles()
        {
            List<int> ids = daggerIds ?? new List<int>();
            daggerIds = null;
            try
            {
                ids.AddRange(daggerViews.Keys);
                foreach (int id in ids) DestroyDaggerView(id);
            }
            finally
            {
                ids.Clear();
                daggerIds = ids;
            }
            daggerOwners.Clear(); daggerReplay.Clear();
            daggerSequence = 0; daggerTimer = 0f;
        }
    }
}
