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
        private struct DaggerSource
        {
            public uint id, collectionKey;
            public byte kind;
            public Script script;
            public object item;
            public tk2dSlicedSprite sprite;
            public tk2dSpriteCollectionData collection;
        }
        private sealed class DaggerOwner
        {
            public AIActor actor;
            public uint nextId;
            public float sentAt = -1000f, visibleAt = -1000f;
            public readonly List<DaggerSource> sources = new List<DaggerSource>();
            public readonly DaggerReticleWire.Frame frame = new DaggerReticleWire.Frame();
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
        private sealed class DaggerState
        {
            internal readonly Dictionary<int, DaggerOwner> daggerOwners = new Dictionary<int, DaggerOwner>();
            internal readonly Dictionary<int, DaggerView> daggerViews = new Dictionary<int, DaggerView>();
            internal readonly DaggerReticleWire.Replay daggerReplay = new DaggerReticleWire.Replay();
            internal DaggerSamples daggerSamples = new DaggerSamples();
            internal HashSet<uint> daggerUsed;
            internal List<uint> daggerKeys;
            internal List<int> daggerIds;
            internal uint daggerSequence;
            internal float daggerTimer;
            internal int daggerObservationErrors, daggerResourceErrors;
        }

        private readonly DaggerState daggerState = new DaggerState();

        // Detach scratch across callbacks so nested calls get independent collections.
        private sealed class DaggerSamples
        {
            public readonly List<DaggerReticleWire.Line> Items = new List<DaggerReticleWire.Line>();
            public readonly DaggerReticleWire.Line[] Pool = new DaggerReticleWire.Line[DaggerReticleWire.MaxLines];
            public readonly byte[][] Packets = new byte[DaggerReticleWire.MaxLines + 1][];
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

        private int daggerBegins;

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
                FieldInfo field;
                if (!DaggerLists.TryGetValue(script.GetType(), out field)) return;
                // Rat uses List<GameObject>, Knife List<LineReticleController>.
                // IList indexing avoids boxing the List<T> enumerator per yield.
                IList list = field.GetValue(script) as IList;
                if (list == null) return;
                DaggerOwner owner;
                if (!daggerState.daggerOwners.TryGetValue(id, out owner))
                {
                    if (list.Count == 0 || daggerState.daggerOwners.Count >= DaggerReticleWire.MaxOwners) return;
                    daggerState.daggerOwners[id] = owner = new DaggerOwner { actor = actor };
                }
                if (owner.actor != actor) return;
                bool edge = false;
                for (int i = owner.sources.Count - 1; i >= 0; i--)
                {
                    DaggerSource prior = owner.sources[i];
                    if (prior.sprite == null || !prior.sprite.gameObject.activeInHierarchy
                        || (prior.script == script && (i >= list.Count || !ReferenceEquals(list[i], prior.item))
                            && !list.Contains(prior.item)))
                    {
                        owner.sources.RemoveAt(i);
                        edge = true;
                    }
                }
                for (int i = 0; i < list.Count; i++)
                {
                    object item = list[i];
                    if (i < owner.sources.Count && ReferenceEquals(owner.sources[i].item, item)) continue;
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
                    edge = true;
                    owner.sources.Add(new DaggerSource { id = owner.nextId, sprite = sprite, script = script, item = item,
                        kind = script is DraGunKnifeDaggers1 ? DaggerReticleWire.Knife : DaggerReticleWire.Rat });
                    if (++daggerBegins <= 32) LogBoth("Dagger reticle begin enemy=" + id + " line=" + owner.nextId
                        + " script=" + script.GetType().Name);
                }
                SampleDaggerOwner(id, owner, edge);
            }
            catch (Exception e)
            {
                if (++daggerState.daggerObservationErrors <= 8) LogBoth("Dagger reticle observation failed: " + e.Message);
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
            var samples = daggerState.daggerSamples ?? new DaggerSamples();
            var lines = samples.Items;
            lines.Clear();
            daggerState.daggerSamples = null;
            try
            {
                bool alive = owner.actor != null && owner.actor.healthHaver != null
                    && !owner.actor.healthHaver.IsDead && !owner.actor.IsGone;
                for (int i = 0; i < owner.sources.Count; i++)
                {
                    DaggerSource source = owner.sources[i];
                    tk2dSlicedSprite sprite = source.sprite;
                    if (!alive || sprite == null || !sprite.gameObject.activeInHierarchy || sprite.renderer == null
                        || !sprite.renderer.enabled || sprite.Collection == null || sprite.spriteId < 0
                        || sprite.spriteId > ushort.MaxValue) continue;
                    Vector3 pos = sprite.transform.position, scale = sprite.transform.lossyScale;
                    Color32 color = sprite.color;
                    if (source.collection != sprite.Collection)
                    {
                        source.collection = sprite.Collection;
                        source.collectionKey = BossChildrenWire.Key(source.collection.name);
                        owner.sources[i] = source;
                    }
                    int slot = lines.Count;
                    DaggerReticleWire.Line line = samples.Pool[slot] ?? (samples.Pool[slot] = new DaggerReticleWire.Line());
                    line.Id = source.id; line.Kind = source.kind;
                    line.Collection = source.collectionKey; line.Sprite = (ushort)sprite.spriteId;
                    line.Flags = (byte)((sprite.FlipX ? 1 : 0) | (sprite.FlipY ? 2 : 0) | (sprite.IsPerpendicular ? 4 : 0));
                    line.X = pos.x; line.Y = pos.y; line.Z = pos.z; line.Angle = sprite.transform.eulerAngles.z;
                    line.ScaleX = scale.x; line.ScaleY = scale.y; line.Height = sprite.HeightOffGround;
                    line.Length = sprite.dimensions.x; line.Width = sprite.dimensions.y;
                    line.R = color.r; line.G = color.g; line.B = color.b; line.A = color.a;
                    lines.Add(line);
                }
                owner.sources.RemoveAll(delegate(DaggerSource s) { return s.sprite == null || !s.sprite.gameObject.activeInHierarchy; });
                if (lines.Count != 0) owner.visibleAt = now;
                if (edge || lines.Count != 0 || now - owner.visibleAt <= DaggerReticleWire.EndReplayFor)
                {
                    if (++daggerState.daggerSequence == 0) daggerState.daggerSequence++;
                    DaggerReticleWire.Frame frame = owner.frame;
                    frame.Enemy = (ushort)id; frame.Sequence = daggerState.daggerSequence; frame.Lines = samples.Snapshot();
                    // Broadcast copies to its envelope, coalescer or reset queue before
                    // returning. The detached scratch covers nested sends as well.
                    byte[] packet = samples.Packets[lines.Count];
                    if (packet == null) samples.Packets[lines.Count] = packet =
                        new byte[DaggerReticleWire.HeaderSize + lines.Count * DaggerReticleWire.RecordSize];
                    if (DaggerReticleWire.TryEncodeInto(frame, ProtocolRevision, packet)) BroadcastWorldPacket(packet);
                }
                // Rate-limit attempts even when no receiver is ready.
                owner.sentAt = now;
            }
            finally
            {
                lines.Clear();
                daggerState.daggerSamples = samples;
            }
        }
        private void HandleDaggerReticles(byte[] packet)
        {
            if (!IsClient || !sessionStarted) return;
            daggerState.daggerReplay.AcceptValidated(packet, Time.unscaledTime, IsEnemyTombstoned(BitConverter.ToUInt16(packet, 12)));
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
            if (!daggerState.daggerViews.TryGetValue(id, out view) || view.actor != actor)
            {
                DestroyDaggerView(id);
                daggerState.daggerViews[id] = view = new DaggerView { actor = actor };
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
                    if (++daggerState.daggerResourceErrors <= 8) LogBoth("Dagger reticle resource rejected enemy=" + id);
                    return false;
                }
            }
            HashSet<uint> used = daggerState.daggerUsed ?? new HashSet<uint>();
            List<uint> keys = daggerState.daggerKeys ?? new List<uint>();
            daggerState.daggerUsed = null;
            daggerState.daggerKeys = null;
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
                daggerState.daggerUsed = used;
                keys.Clear();
                daggerState.daggerKeys = keys;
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
            if (daggerState.daggerViews.TryGetValue(id, out view))
                foreach (tk2dSlicedSprite sprite in view.sprites.Values)
                    if (sprite != null) sprite.renderer.enabled = false;
        }
        private void DestroyDaggerView(int id)
        {
            DaggerView view;
            if (daggerState.daggerViews.TryGetValue(id, out view))
            {
                foreach (tk2dSlicedSprite sprite in view.sprites.Values) DestroyDaggerSprite(sprite);
                view.meshes.Clear();
            }
            daggerState.daggerViews.Remove(id);
        }
        private void TickDaggerReticles(float dt)
        {
            if (!sessionStarted || !CanCreateEnemyDummies())
            {
                foreach (int id in daggerState.daggerViews.Keys) HideDaggerView(id);
                return;
            }
            if (!IsClient)
            {
                if (!hosting) return;
                daggerState.daggerTimer += dt;
                if (daggerState.daggerTimer < DaggerReticleWire.SampleInterval) return;
                daggerState.daggerTimer = 0f;
                List<int> ids = daggerState.daggerIds ?? new List<int>();
                daggerState.daggerIds = null;
                try
                {
                    foreach (KeyValuePair<int, DaggerOwner> pair in daggerState.daggerOwners)
                    {
                        if (!enemyStates.ContainsKey(pair.Key)) ids.Add(pair.Key);
                        else SampleDaggerOwner(pair.Key, pair.Value, false);
                    }
                    foreach (int id in ids) DropDaggerReticles(id);
                }
                finally
                {
                    ids.Clear();
                    daggerState.daggerIds = ids;
                }
                return;
            }
            foreach (KeyValuePair<ushort, DaggerReticleWire.Replay.Entry> pair in daggerState.daggerReplay.frames)
            {
                EnemyState state;
                if (!IsEnemyTombstoned(pair.Key) && DaggerReticleWire.Fresh(pair.Value.At, Time.unscaledTime)
                    && enemyStates.TryGetValue(pair.Key, out state) && state.floor == myFloor
                    && state.visible && state.actor != null && state.actor.gameObject.activeInHierarchy
                    && !state.actor.IsGone && state.actor.healthHaver != null && !state.actor.healthHaver.IsDead)
                {
                    pair.Value.Drawing = true;
                    try { DrawDaggerFrame(pair.Key, state.actor, pair.Value.Frame); }
                    finally { pair.Value.Drawing = false; }
                }
                else DestroyDaggerView(pair.Key);
            }
        }
        private void DropDaggerReticles(int id)
        {
            daggerState.daggerOwners.Remove(id);
            if (id >= 0 && id <= ushort.MaxValue) daggerState.daggerReplay.Remove((ushort)id);
            DestroyDaggerView(id);
        }
        private void ClearDaggerReticles()
        {
            List<int> ids = daggerState.daggerIds ?? new List<int>();
            daggerState.daggerIds = null;
            try
            {
                ids.AddRange(daggerState.daggerViews.Keys);
                foreach (int id in ids) DestroyDaggerView(id);
            }
            finally
            {
                ids.Clear();
                daggerState.daggerIds = ids;
            }
            daggerState.daggerOwners.Clear(); daggerState.daggerReplay.Clear();
            daggerState.daggerSequence = 0; daggerState.daggerTimer = 0f;
        }
    }
}
