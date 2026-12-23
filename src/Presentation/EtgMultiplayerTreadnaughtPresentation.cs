using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class TreadnaughtSource
        {
            public uint id;
            public byte kind;
            public tk2dSprite sprite;
            public GameObject instance;
        }
        private sealed class TreadnaughtOwner
        {
            public int id, floor;
            public object generation;
            public AIActor actor;
            public TankTreaderController controller;
            public uint nextId;
            public float sentAt = -1000;
            public readonly List<TreadnaughtSource> sources = new List<TreadnaughtSource>();
        }
        private sealed class TreadnaughtView
        {
            public readonly Dictionary<uint, ReplaySpriteMesh> meshes = new Dictionary<uint, ReplaySpriteMesh>();
            public AIActor actor;
            public int floor;
            public object generation;
            public uint sequence;
            public bool stale;
            public readonly Dictionary<uint, tk2dSprite> sprites = new Dictionary<uint, tk2dSprite>();
            public readonly List<ParticleSystem> particles = new List<ParticleSystem>();
        }
        private sealed class TreadnaughtParticle
        {
            public ParticleSystem system;
            public TreadnaughtPresentationWire.Particle part;
        }

        private sealed class TreadnaughtPresentationState
        {
            internal readonly Dictionary<int, TreadnaughtOwner> treadnaughtOwners = new Dictionary<int, TreadnaughtOwner>();
            internal readonly Dictionary<int, TreadnaughtView> treadnaughtViews = new Dictionary<int, TreadnaughtView>();
            internal readonly List<int> treadnaughtIds = new List<int>();
            internal readonly Dictionary<ulong, TreadnaughtParticle> treadnaughtLocalParticles = new Dictionary<ulong, TreadnaughtParticle>();
            internal readonly List<TreadnaughtPresentationWire.Particle> treadnaughtLocalParts = new List<TreadnaughtPresentationWire.Particle>();
            internal readonly Dictionary<uint, tk2dSprite> treadnaughtSpriteSources = new Dictionary<uint, tk2dSprite>();
            internal readonly Dictionary<uint, tk2dSpriteCollectionData> treadnaughtSpriteCollections = new Dictionary<uint, tk2dSpriteCollectionData>();
            internal readonly Dictionary<uint, Material> treadnaughtSpriteMaterials = new Dictionary<uint, Material>();
            internal readonly List<uint> treadnaughtStaleSpriteKeys = new List<uint>();
            internal readonly TreadnaughtPresentationWire.Replay treadnaughtReplay = new TreadnaughtPresentationWire.Replay();
            internal object treadnaughtGeneration = new object();
            internal uint treadnaughtSequence;
            internal float treadnaughtLogAt;
            internal int treadnaughtTx, treadnaughtRx, treadnaughtApply, treadnaughtMissing, treadnaughtStale;
            internal int treadnaughtFlyer, treadnaughtPop, treadnaughtParticles;
        }

        private readonly TreadnaughtPresentationState treadnaughtState = new TreadnaughtPresentationState();

        private static readonly FieldInfo TreadnaughtExhaust = AccessTools.Field(typeof(TankTreaderController), "m_exhaustParticleSystems");
        [ThreadStatic] private static TreadnaughtOwner treadnaughtScope;
        [ThreadStatic] private static bool treadnaughtPoolScope;

        private void InstallTreadnaughtPresentationHooks(Harmony harmony)
        {
            Type plugin = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(TankTreaderController), "PopHatchCR"),
                postfix: new HarmonyMethod(plugin, "TreadnaughtPopIteratorPostfix"));
            harmony.Patch(AccessTools.Method(typeof(VFXPool), "SpawnAtLocalPosition", new Type[] {
                typeof(Vector3), typeof(float), typeof(Transform), typeof(Vector2?), typeof(Vector2?),
                typeof(bool), typeof(VFXComplex.SpawnMethod), typeof(bool) }),
                prefix: new HarmonyMethod(plugin, "TreadnaughtPoolPrefix"),
                finalizer: new HarmonyMethod(plugin, "TreadnaughtPoolFinalizer"));
            // VFXComplex's default delegate invokes precisely this overload.
            harmony.Patch(AccessTools.Method(typeof(SpawnManager), "SpawnVFX", new Type[] {
                typeof(GameObject), typeof(Vector3), typeof(Quaternion), typeof(bool) }),
                postfix: new HarmonyMethod(plugin, "TreadnaughtPopSpawnPostfix"));
            foreach (Type[] args in new[] { new Type[] { typeof(GameObject) },
                new Type[] { typeof(GameObject), typeof(PathologicalGames.PrefabPool) } })
                harmony.Patch(AccessTools.Method(typeof(SpawnManager), "Despawn", args),
                    prefix: new HarmonyMethod(plugin, "TreadnaughtEffectRetired"));
            harmony.Patch(AccessTools.Method(typeof(PathologicalGames.PrefabPool), "DespawnInstance", new Type[] {
                typeof(Transform), typeof(bool) }), prefix: new HarmonyMethod(plugin, "TreadnaughtPooledRetired"));
            harmony.Patch(AccessTools.Method(typeof(PathologicalGames.PrefabPool), "SpawnInstance", new Type[] {
                typeof(Vector3), typeof(Quaternion) }), postfix: new HarmonyMethod(plugin, "TreadnaughtPooledBorrowed"));
        }
        private void TreadnaughtRejected(string reason)
        {
            if (++treadnaughtState.treadnaughtMissing <= 12) LogBoth("TREADNAUGHT-VISUAL missing=" + treadnaughtState.treadnaughtMissing + " reason=" + reason);
        }
        private bool TreadnaughtCurrent(TreadnaughtOwner owner)
        {
            EnemyState state;
            return owner != null && !IsClient && hosting && sessionStarted && CanCreateEnemyDummies()
                && object.ReferenceEquals(owner.generation, treadnaughtState.treadnaughtGeneration) && owner.floor == hostFloorCounter
                && !IsEnemyTombstoned(owner.id) && enemyStates.TryGetValue(owner.id, out state)
                && state.actor == owner.actor && state.floor == owner.floor && owner.controller != null;
        }
        private TreadnaughtOwner TrackTreadnaught(int id, EnemyState state)
        {
            if (id < 0 || id > ushort.MaxValue || state.actor == null || state.floor != hostFloorCounter
                || IsEnemyTombstoned(id) || state.actor.CompanionOwner != null) return null;
            TankTreaderController controller = state.actor.GetComponent<TankTreaderController>();
            if (controller == null) return null;
            TreadnaughtOwner owner;
            if (treadnaughtState.treadnaughtOwners.TryGetValue(id, out owner) && owner.actor == state.actor
                && owner.controller == controller && object.ReferenceEquals(owner.generation, treadnaughtState.treadnaughtGeneration)) return owner;
            if (!treadnaughtState.treadnaughtOwners.ContainsKey(id) && treadnaughtState.treadnaughtOwners.Count >= TreadnaughtPresentationWire.MaxOwners)
            { TreadnaughtRejected("owner-capacity"); return null; }
            treadnaughtState.treadnaughtOwners[id] = owner = new TreadnaughtOwner { id = id, actor = state.actor,
                controller = controller, floor = state.floor, generation = treadnaughtState.treadnaughtGeneration };
            return owner;
        }
        private static void TreadnaughtPopIteratorPostfix(TankTreaderController __instance, ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted
                || !plugin.CanCreateEnemyDummies() || __instance == null || __result == null) return;
            try
            {
                int id; EnemyState state;
                if (!plugin.TryFindEnemyActor(__instance.GetComponent<AIActor>(), out id)
                    || !plugin.enemyStates.TryGetValue(id, out state)) return;
                TreadnaughtOwner owner = plugin.TrackTreadnaught(id, state);
                if (!plugin.TreadnaughtCurrent(owner)) return;
                __result = new TreadnaughtIterator(plugin, owner, __result);
            }
            catch (Exception e) { plugin.TreadnaughtRejected("iterator-" + e.Message); }
        }
        // Never run native logic a second time or suppress its exception. Scope exists
        // only while the original MoveNext is on the stack, including nested iterators.
        private sealed class TreadnaughtIterator : IEnumerator, IDisposable
        {
            private readonly EtgMultiplayerPlugin plugin;
            private readonly TreadnaughtOwner owner;
            private readonly IEnumerator inner;
            private bool first = true;
            private readonly FieldInfo flyerField;
            private readonly List<TreadnaughtSource> saved = new List<TreadnaughtSource>();
            public TreadnaughtIterator(EtgMultiplayerPlugin plugin, TreadnaughtOwner owner, IEnumerator inner)
            {
                this.plugin = plugin; this.owner = owner; this.inner = inner;
                foreach (FieldInfo field in inner.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                    if (field.FieldType == typeof(tk2dSprite) && field.Name.IndexOf("flyingHatch", StringComparison.Ordinal) >= 0)
                    { flyerField = field; break; }
            }
            public object Current { get { return inner.Current; } }
            public bool MoveNext()
            {
                TreadnaughtOwner prior = treadnaughtScope;
                bool priorPool = treadnaughtPoolScope;
                bool current = false;
                try { current = plugin.TreadnaughtCurrent(owner); }
                catch (Exception e) { plugin.TreadnaughtRejected("iterator-owner-" + e.Message); }
                saved.Clear();
                saved.AddRange(owner.sources);
                treadnaughtScope = current ? owner : null;
                treadnaughtPoolScope = false;
                try
                {
                    bool moved = inner.MoveNext();
                    if (first && current)
                        try { if (plugin.TreadnaughtCurrent(owner)) plugin.CaptureTreadnaughtFlyer(owner,
                            flyerField == null ? null : (tk2dSprite)flyerField.GetValue(inner)); }
                        catch (Exception e) { plugin.TreadnaughtRejected("flyer-" + e.Message); }
                    return moved;
                }
                catch
                {
                    owner.sources.RemoveAll(delegate(TreadnaughtSource source) { return !saved.Contains(source); });
                    throw;
                }
                finally { first = false; treadnaughtScope = prior; treadnaughtPoolScope = priorPool; }
            }
            public void Reset() { inner.Reset(); }
            public void Dispose() { IDisposable disposable = inner as IDisposable; if (disposable != null) disposable.Dispose(); }
        }
        private static GameObject TreadnaughtPopPrefab(TankTreaderController controller)
        {
            VFXPool pool = controller == null ? null : controller.hatchPopVfx;
            return pool != null && pool.effects != null && pool.effects.Length == 1 && pool.effects[0] != null
                && pool.effects[0].effects != null && pool.effects[0].effects.Length == 1 && pool.effects[0].effects[0] != null
                ? pool.effects[0].effects[0].effect : null;
        }
        private static void TreadnaughtPoolPrefix(VFXPool __instance, Transform parent, out bool __state)
        {
            __state = treadnaughtPoolScope; treadnaughtPoolScope = false;
            EtgMultiplayerPlugin plugin = Instance;
            try
            {
                if (plugin != null && plugin.TreadnaughtCurrent(treadnaughtScope))
                    treadnaughtPoolScope = object.ReferenceEquals(__instance, treadnaughtScope.controller.hatchPopVfx)
                        && treadnaughtScope.controller.hatch != null && parent == treadnaughtScope.controller.hatch.transform
                        && TreadnaughtPopPrefab(treadnaughtScope.controller) != null;
            }
            catch (Exception e) { if (plugin != null) plugin.TreadnaughtRejected("pool-" + e.Message); }
        }
        private static Exception TreadnaughtPoolFinalizer(Exception __exception, bool __state)
        { treadnaughtPoolScope = __state; return __exception; }
        private static void TreadnaughtPopSpawnPostfix(GameObject prefab, GameObject __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient) return;
            try
            {
                TreadnaughtEffectRetired(__result);
                if (!treadnaughtPoolScope || !plugin.TreadnaughtCurrent(treadnaughtScope)) return;
                if (!object.ReferenceEquals(prefab, TreadnaughtPopPrefab(treadnaughtScope.controller)))
                { plugin.TreadnaughtRejected("undeclared-pop-prefab"); return; }
                plugin.CaptureTreadnaughtSprite(treadnaughtScope, prefab, __result, TreadnaughtPresentationWire.Pop);
            }
            catch (Exception e) { plugin.TreadnaughtRejected("pop-" + e.Message); }
        }
        private static void TreadnaughtEffectRetired(GameObject instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || instance == null) return;
            foreach (TreadnaughtOwner owner in plugin.treadnaughtState.treadnaughtOwners.Values)
                owner.sources.RemoveAll(delegate(TreadnaughtSource source) {
                    return source.instance == instance || source.sprite == null;
                });
        }
        private static void TreadnaughtPooledRetired(Transform xform)
        { TreadnaughtEffectRetired(xform == null ? null : xform.gameObject); }
        private static void TreadnaughtPooledBorrowed(Transform __result)
        { TreadnaughtEffectRetired(__result == null ? null : __result.gameObject); }
        private void CaptureTreadnaughtFlyer(TreadnaughtOwner owner, tk2dSprite found)
        {
            GameObject prefab = owner.controller.hatchPopObject;
            if (prefab == null) { TreadnaughtRejected("flyer-prefab-missing"); return; }
            if (found == null) { TreadnaughtRejected("flyer-instance-missing"); return; }
            CaptureTreadnaughtSprite(owner, prefab, found.gameObject, TreadnaughtPresentationWire.Flyer);
        }
        private void CaptureTreadnaughtSprite(TreadnaughtOwner owner, GameObject prefab, GameObject instance, byte kind)
        {
            if (instance == null || prefab == null || object.ReferenceEquals(instance, prefab))
            { TreadnaughtRejected("sprite-instance-missing"); return; }
            tk2dSprite[] sprites = instance.GetComponentsInChildren<tk2dSprite>(true);
            if (sprites.Length != 1 || sprites[0] == null || sprites[0].IsOutlineSprite)
            { TreadnaughtRejected("sprite-tree-not-unique"); return; }
            foreach (TreadnaughtSource source in owner.sources) if (source.sprite == sprites[0]) return;
            owner.sources.RemoveAll(delegate(TreadnaughtSource source) { return source.sprite == null || !source.sprite.gameObject.activeInHierarchy; });
            if (owner.sources.Count >= TreadnaughtPresentationWire.MaxSprites)
            { TreadnaughtRejected("sprite-capacity"); return; }
            // Zero is a valid source id, including after wrap. Never reuse a live id.
            uint id = owner.nextId++;
            foreach (TreadnaughtSource source in owner.sources)
                if (source.id == id) { TreadnaughtRejected("sprite-id-wrap-conflict"); return; }
            owner.sources.Add(new TreadnaughtSource { id = id, kind = kind, sprite = sprites[0], instance = instance });
        }
        private static string TreadnaughtMaterialName(Material material)
        {
            if (material == null || material.shader == null) return null;
            string name = material.name;
            const string suffix = " (Instance)";
            if (name != null && name.EndsWith(suffix, StringComparison.Ordinal)) name = name.Substring(0, name.Length - suffix.Length);
            return name + "|" + material.shader.name + "|" + (material.mainTexture == null ? "-" : material.mainTexture.name);
        }
        private static uint TreadnaughtMaterialKey(Material material)
        { return TreadnaughtPresentationWire.Key(TreadnaughtMaterialName(material)); }
        private static uint TreadnaughtCollectionKey(tk2dSpriteCollectionData collection, int frame)
        {
            if (collection == null || collection.spriteDefinitions == null || frame < 0 || frame >= collection.spriteDefinitions.Length) return 0;
            tk2dSpriteDefinition definition = collection.spriteDefinitions[frame];
            if (definition == null || definition.colliderType != tk2dSpriteDefinition.ColliderType.None) return 0;
            var text = new StringBuilder(collection.name).Append('|').Append(collection.spriteDefinitions.Length).Append('|')
                .Append(frame).Append('|').Append(definition.name).Append('|').Append(TreadnaughtMaterialName(definition.material));
            if (definition.uvs == null || definition.uvs.Length > 64) return 0;
            foreach (Vector3 position in new[] { definition.position0, definition.position1, definition.position2, definition.position3 })
                text.Append('|').Append(position.x.ToString("R", CultureInfo.InvariantCulture)).Append(',')
                    .Append(position.y.ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(position.z.ToString("R", CultureInfo.InvariantCulture));
            foreach (Vector2 uv in definition.uvs)
                text.Append('|').Append(uv.x.ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(uv.y.ToString("R", CultureInfo.InvariantCulture));
            return TreadnaughtPresentationWire.Key(text.ToString());
        }
        private static bool TreadnaughtResolveSprite(TankTreaderController controller, TreadnaughtPresentationWire.Sprite part,
            out tk2dSprite source, out tk2dSpriteCollectionData collection, out Material material)
        {
            source = null; collection = null; material = null;
            if (part == null || part.Collection == 0 || part.Material == 0 || part.Layer > 31
                || (part.Kind != TreadnaughtPresentationWire.Flyer && part.Kind != TreadnaughtPresentationWire.Pop)) return false;
            GameObject prefab = controller == null ? null : (part.Kind == TreadnaughtPresentationWire.Flyer
                ? controller.hatchPopObject : TreadnaughtPopPrefab(controller));
            if (prefab == null) return false;
            tk2dSprite[] sprites = prefab.GetComponentsInChildren<tk2dSprite>(true);
            // Native pop clones use layer 22 even when the authored VFX is layer 0.
            // Keep authored-layer matching for flyers and reject unrelated pop layers.
            if (sprites.Length != 1 || sprites[0] == null || sprites[0].renderer == null
                || (sprites[0].gameObject.layer != part.Layer && (part.Kind != TreadnaughtPresentationWire.Pop || part.Layer != 22))) return false;
            source = sprites[0];
            var collections = new HashSet<tk2dSpriteCollectionData>();
            collections.Add(source.Collection);
            tk2dSpriteAnimator animator = source.GetComponent<tk2dSpriteAnimator>();
            // A pooled effect declares one default clip, not the entire shared VFX library.
            tk2dSpriteAnimationClip clip = animator == null ? null : animator.DefaultClip;
            if (animator != null && (clip == null || clip.frames == null)) return false;
            int count = 0;
            if (clip != null)
                foreach (tk2dSpriteAnimationFrame frame in clip.frames)
                {
                    if (++count > 512) return false;
                    if (frame != null) collections.Add(frame.spriteCollection);
                }
            if (collections.Count > 8) return false;
            foreach (tk2dSpriteCollectionData candidate in collections)
            {
                if (TreadnaughtCollectionKey(candidate, part.Frame) != part.Collection) continue;
                Material candidateMaterial = source.usesOverrideMaterial ? source.renderer.sharedMaterial : candidate.spriteDefinitions[part.Frame].material;
                if (TreadnaughtMaterialKey(candidateMaterial) != part.Material) continue;
                if (collection != null) return false; // hash/resource conflict, never choose the first.
                collection = candidate; material = candidateMaterial;
            }
            return collection != null && material != null;
        }
        private static string TreadnaughtPath(Transform root, Transform node)
        {
            if (root == node) return ".";
            var names = new List<string>();
            while (node != null && node != root)
            {
                string name = node.gameObject.name;
                if (string.IsNullOrEmpty(name) || name.IndexOf('/') >= 0 || names.Count >= 32) return null;
                names.Add(name); node = node.parent;
            }
            if (node != root) return null;
            names.Reverse(); return string.Join("/", names.ToArray());
        }
        private static uint TreadnaughtParticleResource(ParticleSystem system)
        {
            Renderer renderer = system.GetComponent<Renderer>();
            if (renderer == null || system.GetComponents<Renderer>().Length != 1
                || TreadnaughtMaterialName(renderer.sharedMaterial) == null) return 0;
            ParticleSystem.MainModule main = system.main;
            return TreadnaughtPresentationWire.Key(system.gameObject.name + "|" + main.maxParticles + "|" + main.simulationSpace
                + "|" + main.scalingMode + "|" + main.duration.ToString("R", CultureInfo.InvariantCulture)
                + "|" + main.loop + "|" + renderer.gameObject.layer + "|" + TreadnaughtMaterialName(renderer.sharedMaterial));
        }
        private static bool TreadnaughtMapParticles(TankTreaderController controller, bool native, out List<TreadnaughtParticle> map)
        {
            map = new List<TreadnaughtParticle>();
            if (controller == null || TreadnaughtExhaust == null) return false;
            ParticleSystem[] systems = TreadnaughtExhaust.GetValue(controller) as ParticleSystem[];
            if (systems == null && !native) systems = controller.GetComponentsInChildren<ParticleSystem>(true);
            if (systems == null || systems.Length > TreadnaughtPresentationWire.MaxParticles) return false;
            var identities = new HashSet<ulong>();
            var paths = new Dictionary<uint, string>();
            var nodes = new Dictionary<uint, Transform>();
            foreach (ParticleSystem system in systems)
            {
                if (system == null) return false;
                string path = TreadnaughtPath(controller.transform, system.transform);
                uint key = TreadnaughtPresentationWire.Key(path), resource = TreadnaughtParticleResource(system);
                string priorPath; Transform priorNode;
                if (key == 0 || resource == 0 || (paths.TryGetValue(key, out priorPath) && priorPath != path)
                    || (nodes.TryGetValue(key, out priorNode) && priorNode != system.transform)) return false;
                paths[key] = path; nodes[key] = system.transform;
                ParticleSystem[] components = system.GetComponents<ParticleSystem>();
                int index = Array.IndexOf(components, system);
                if (index < 0 || index >= TreadnaughtPresentationWire.MaxParticles || !identities.Add(((ulong)key << 16) | (ushort)index)) return false;
                Renderer renderer = system.GetComponent<Renderer>();
                map.Add(new TreadnaughtParticle { system = system, part = new TreadnaughtPresentationWire.Particle {
                    Path = key, Component = (ushort)index, Resource = resource,
                    Flags = (byte)((system.emission.enabled ? TreadnaughtPresentationWire.Emission : 0)
                        | (renderer.enabled ? TreadnaughtPresentationWire.Render : 0)
                        | (system.gameObject.activeInHierarchy ? TreadnaughtPresentationWire.Active : 0)) } });
            }
            return true;
        }
        private void SampleTreadnaught(TreadnaughtOwner owner)
        {
            if (!TreadnaughtCurrent(owner) || Time.unscaledTime - owner.sentAt < TreadnaughtPresentationWire.SampleInterval) return;
            // Do not flood visual packets before Treadnaught is actually engaged on the floor.
            if (owner.actor == null || (!owner.actor.HasBeenEngaged && owner.sources.Count == 0)) return;
            List<TreadnaughtParticle> map;
            if (!TreadnaughtMapParticles(owner.controller, true, out map)) { TreadnaughtRejected("host-particle-map"); return; }
            // Each mapped particle contributes exactly one entry. Keep the frame's own array.
            var particles = new TreadnaughtPresentationWire.Particle[map.Count];
            bool particleAlive = owner.actor != null && owner.actor.healthHaver != null && !owner.actor.healthHaver.IsDead;
            bool alive = particleAlive && !owner.actor.IsGone;
            for (int i = 0; i < map.Count; i++)
            {
                TreadnaughtParticle item = map[i];
                if (!particleAlive) item.part.Flags = 0;
                particles[i] = item.part;
            }
            owner.sources.RemoveAll(delegate(TreadnaughtSource source) { return source.sprite == null || !source.sprite.gameObject.activeInHierarchy; });
            var sprites = new List<TreadnaughtPresentationWire.Sprite>();
            if (alive)
                foreach (TreadnaughtSource source in owner.sources)
                {
                    tk2dSprite sprite = source.sprite;
                    if (sprite.renderer == null || !sprite.renderer.enabled) continue;
                    if (sprite.spriteId < 0 || sprite.spriteId > ushort.MaxValue) { TreadnaughtRejected("host-frame-range"); return; }
                    Vector3 pos = sprite.transform.position, scale = sprite.transform.lossyScale;
                    Color32 color = sprite.color;
                    var part = new TreadnaughtPresentationWire.Sprite { Id = source.id, Kind = source.kind,
                        Collection = TreadnaughtCollectionKey(sprite.Collection, sprite.spriteId), Material = TreadnaughtMaterialKey(sprite.renderer.sharedMaterial),
                        Frame = (ushort)sprite.spriteId, Layer = (byte)sprite.gameObject.layer,
                        Flags = (byte)((sprite.FlipX ? 1 : 0) | (sprite.FlipY ? 2 : 0) | (sprite.IsPerpendicular ? 4 : 0) | (sprite.usesOverrideMaterial ? 8 : 0)),
                        X = pos.x, Y = pos.y, Z = pos.z, Angle = sprite.transform.eulerAngles.z,
                        ScaleX = scale.x, ScaleY = scale.y, Height = sprite.HeightOffGround,
                        R = color.r, G = color.g, B = color.b, A = color.a };
                    tk2dSprite template; tk2dSpriteCollectionData collection; Material material;
                    if (!TreadnaughtResolveSprite(owner.controller, part, out template, out collection, out material)
                        || !object.ReferenceEquals(collection, sprite.Collection)) { TreadnaughtRejected("host-sprite-resource"); return; }
                    sprites.Add(part);
                }
            if (++treadnaughtState.treadnaughtSequence == 0) treadnaughtState.treadnaughtSequence++;
            var frame = new TreadnaughtPresentationWire.Frame { Enemy = (ushort)owner.id, Sequence = treadnaughtState.treadnaughtSequence,
                Particles = particles, Sprites = sprites.ToArray(), PathCount = (ushort)particles.Length };
            frame.PathHash = TreadnaughtPresentationWire.PathsHash(frame.Particles);
            byte[] packet = TreadnaughtPresentationWire.Encode(frame, ProtocolRevision);
            if (packet == null) { TreadnaughtRejected("host-invalid-frame"); return; }
            if (BroadcastWorldPacket(packet)) { owner.sentAt = Time.unscaledTime; treadnaughtState.treadnaughtTx++; }
        }
        private void HandleTreadnaughtPresentation(byte[] packet)
        {
            if (!IsClient || !sessionStarted || !CanCreateEnemyDummies()) return;
            TreadnaughtPresentationWire.Frame frame; EnemyState state;
            if (!TreadnaughtPresentationWire.TryRead(packet, ProtocolRevision, out frame)
                || IsEnemyTombstoned(frame.Enemy) || !enemyStates.TryGetValue(frame.Enemy, out state)
                || state.actor == null || state.floor != myFloor) { TreadnaughtRejected("receive-owner-or-wire"); return; }
            if (!treadnaughtState.treadnaughtReplay.Accept(frame, Time.unscaledTime, false)) return;
            treadnaughtState.treadnaughtRx++;
            TreadnaughtView view;
            if (!treadnaughtState.treadnaughtViews.TryGetValue(frame.Enemy, out view) || view.actor != state.actor)
            {
                DestroyTreadnaughtView(frame.Enemy);
                treadnaughtState.treadnaughtViews[frame.Enemy] = new TreadnaughtView { actor = state.actor, floor = state.floor, generation = treadnaughtState.treadnaughtGeneration };
            }
        }
        private static bool TreadnaughtMapContains(List<TreadnaughtParticle> map, ParticleSystem system)
        {
            for (int i = 0; i < map.Count; i++)
            {
                if (map[i].system == system) return true;
            }
            return false;
        }
        private bool DrawTreadnaught(int id, TreadnaughtView view, TreadnaughtPresentationWire.Frame frame)
        {
            TankTreaderController controller = view.actor.GetComponent<TankTreaderController>();
            List<TreadnaughtParticle> map;
            if (!TreadnaughtMapParticles(controller, false, out map))
            { HideTreadnaught(view); TreadnaughtRejected("client-particle-map"); return false; }
            // Retire disappeared local components before adopting the bounded map.
            // Even repeated rejected resource changes cannot grow the managed list.
            for (int i = view.particles.Count - 1; i >= 0; i--)
            {
                ParticleSystem previous = view.particles[i];
                if (previous != null && TreadnaughtMapContains(map, previous)) continue;
                if (previous != null)
                {
                    ParticleSystem.EmissionModule emission = previous.emission; emission.enabled = false;
                    Renderer renderer = previous.GetComponent<Renderer>(); if (renderer != null) renderer.enabled = false;
                }
                view.particles.RemoveAt(i);
            }
            // Adopt only the unambiguous local exhaust map, so even a first bad
            // snapshot stops these known emitters instead of leaving prefab defaults.
            foreach (TreadnaughtParticle item in map)
                if (!view.particles.Contains(item.system)) view.particles.Add(item.system);
            if (map.Count != frame.PathCount)
            { HideTreadnaught(view); TreadnaughtRejected("client-particle-count"); return false; }
            treadnaughtState.treadnaughtLocalParticles.Clear();
            treadnaughtState.treadnaughtLocalParts.Clear();
            foreach (TreadnaughtParticle item in map)
            { treadnaughtState.treadnaughtLocalParticles[((ulong)item.part.Path << 16) | item.part.Component] = item; treadnaughtState.treadnaughtLocalParts.Add(item.part); }
            if (TreadnaughtPresentationWire.PathsHash(treadnaughtState.treadnaughtLocalParts.ToArray()) != frame.PathHash)
            { HideTreadnaught(view); TreadnaughtRejected("client-path-hash"); return false; }
            foreach (TreadnaughtPresentationWire.Particle part in frame.Particles)
            {
                TreadnaughtParticle item;
                if (!treadnaughtState.treadnaughtLocalParticles.TryGetValue(((ulong)part.Path << 16) | part.Component, out item) || item.part.Resource != part.Resource
                    || ((part.Flags & TreadnaughtPresentationWire.Active) != 0 && !item.system.gameObject.activeInHierarchy))
                { HideTreadnaught(view); TreadnaughtRejected("client-particle-resource"); return false; }
            }
            treadnaughtState.treadnaughtSpriteSources.Clear();
            treadnaughtState.treadnaughtSpriteCollections.Clear();
            treadnaughtState.treadnaughtSpriteMaterials.Clear();
            foreach (TreadnaughtPresentationWire.Sprite part in frame.Sprites)
            {
                tk2dSprite source; tk2dSpriteCollectionData collection; Material material;
                if (!TreadnaughtResolveSprite(controller, part, out source, out collection, out material))
                { HideTreadnaught(view); TreadnaughtRejected("client-sprite-resource"); return false; }
                treadnaughtState.treadnaughtSpriteSources[part.Id] = source; treadnaughtState.treadnaughtSpriteCollections[part.Id] = collection; treadnaughtState.treadnaughtSpriteMaterials[part.Id] = material;
            }
            // Validate the entire snapshot before touching any view. On a rejected
            // resource, stop even previously managed emitters, never partially draw.
            foreach (ParticleSystem previous in view.particles)
                if (previous != null && !TreadnaughtMapContains(map, previous))
                { ParticleSystem.EmissionModule emission = previous.emission; emission.enabled = false; previous.GetComponent<Renderer>().enabled = false; }
            view.particles.Clear();
            foreach (TreadnaughtPresentationWire.Particle part in frame.Particles)
            {
                ParticleSystem system = treadnaughtState.treadnaughtLocalParticles[((ulong)part.Path << 16) | part.Component].system;
                bool active = (part.Flags & TreadnaughtPresentationWire.Active) != 0;
                ParticleSystem.EmissionModule emission = system.emission;
                emission.enabled = active && (part.Flags & TreadnaughtPresentationWire.Emission) != 0;
                system.GetComponent<Renderer>().enabled = active && (part.Flags & TreadnaughtPresentationWire.Render) != 0;
                view.particles.Add(system);
            }
            foreach (TreadnaughtPresentationWire.Sprite part in frame.Sprites)
            {
                tk2dSprite sprite;
                if (!view.sprites.TryGetValue(part.Id, out sprite) || sprite == null)
                {
                    // Pure detached view: no prefab, animator, AI, collision or events.
                    GameObject go = new GameObject("EtgmTreadnaught_" + id + "_" + part.Kind + "_" + part.Id);
                    go.layer = part.Layer;
                    sprite = go.AddComponent<tk2dSprite>();
                    sprite.renderer.enabled = false; view.sprites[part.Id] = sprite;
                }
                sprite.SetSprite(treadnaughtState.treadnaughtSpriteCollections[part.Id], part.Frame);
                sprite.usesOverrideMaterial = (part.Flags & 8) != 0;
                sprite.renderer.sharedMaterial = sprite.usesOverrideMaterial ? treadnaughtState.treadnaughtSpriteMaterials[part.Id] : sprite.CurrentSprite.materialInst;
                sprite.gameObject.layer = part.Layer;
                sprite.ignoresTiltworldDepth = treadnaughtState.treadnaughtSpriteSources[part.Id].ignoresTiltworldDepth;
                sprite.transform.position = new Vector3(part.X, part.Y, part.Z);
                sprite.transform.rotation = Quaternion.Euler(0, 0, part.Angle);
                // PopHatchCR scales the detached flying hatch uniformly, not the pooled pop VFX.
                sprite.transform.localScale = new Vector3(part.ScaleX, part.ScaleY,
                    part.Kind == TreadnaughtPresentationWire.Flyer ? part.ScaleX : 1f);
                sprite.HeightOffGround = part.Height;
                sprite.FlipX = (part.Flags & 1) != 0; sprite.FlipY = (part.Flags & 2) != 0;
                ReplaySpriteMesh.For(view.meshes, part.Id).Apply(sprite, (part.Flags & 4) != 0);
                sprite.color = new Color32(part.R, part.G, part.B, part.A);
                sprite.UpdateZDepthAttached(part.Z + part.Height, part.Y, sprite.IsPerpendicular);
                sprite.renderer.enabled = true;
            }
            treadnaughtState.treadnaughtStaleSpriteKeys.Clear();
            foreach (uint key in view.sprites.Keys)
                if (!treadnaughtState.treadnaughtSpriteSources.ContainsKey(key)) treadnaughtState.treadnaughtStaleSpriteKeys.Add(key);
            for (int i = 0; i < treadnaughtState.treadnaughtStaleSpriteKeys.Count; i++)
            {
                uint key = treadnaughtState.treadnaughtStaleSpriteKeys[i];
                DestroyTreadnaughtSprite(view.sprites[key]);
                view.sprites.Remove(key);
                view.meshes.Remove(key);
            }
            if (view.sequence != frame.Sequence)
            {
                treadnaughtState.treadnaughtApply++; treadnaughtState.treadnaughtParticles += frame.Particles.Length;
                foreach (TreadnaughtPresentationWire.Sprite part in frame.Sprites)
                    if (part.Kind == TreadnaughtPresentationWire.Flyer) treadnaughtState.treadnaughtFlyer++; else treadnaughtState.treadnaughtPop++;
                view.sequence = frame.Sequence;
            }
            view.stale = false; return true;
        }
        private static void StopTreadnaughtParticle(ParticleSystem system)
        {
            if (system == null) return;
            ParticleSystem.EmissionModule emission = system.emission; emission.enabled = false;
            Renderer renderer = system.GetComponent<Renderer>(); if (renderer != null) renderer.enabled = false;
        }
        private static void HideTreadnaught(TreadnaughtView view)
        {
            foreach (ParticleSystem system in view.particles) StopTreadnaughtParticle(system);
            // A failed resource map cannot enroll emitters. Stop the known replica's
            // local systems too; no resource is guessed or retained for drawing.
            if (view.actor != null && view.actor.GetComponent<TankTreaderController>() != null)
                foreach (ParticleSystem system in view.actor.GetComponentsInChildren<ParticleSystem>(true))
                    StopTreadnaughtParticle(system);
            foreach (tk2dSprite sprite in view.sprites.Values) if (sprite != null) sprite.renderer.enabled = false;
        }
        private static void DestroyTreadnaughtSprite(tk2dSprite sprite)
        { if (sprite != null) { sprite.renderer.enabled = false; UnityEngine.Object.Destroy(sprite.gameObject); } }
        private void DestroyTreadnaughtView(int id)
        {
            TreadnaughtView view;
            if (treadnaughtState.treadnaughtViews.TryGetValue(id, out view))
            { HideTreadnaught(view); foreach (tk2dSprite sprite in view.sprites.Values) DestroyTreadnaughtSprite(sprite); }
            treadnaughtState.treadnaughtViews.Remove(id);
        }
        private void TickTreadnaughtPresentation(float dt)
        {
            if (!sessionStarted || !CanCreateEnemyDummies())
            { ClearTreadnaughtPresentation(); return; }
            if (!IsClient)
            {
                if (!hosting) { ClearTreadnaughtPresentation(); return; }
                if (!HasLiveBosses && treadnaughtState.treadnaughtOwners.Count == 0) return;
                foreach (KeyValuePair<int, EnemyState> pair in hostBossCandidates)
                    try { TrackTreadnaught(pair.Key, pair.Value); }
                    catch (Exception e) { TreadnaughtRejected("track-" + e.Message); }
                treadnaughtState.treadnaughtIds.Clear();
                treadnaughtState.treadnaughtIds.AddRange(treadnaughtState.treadnaughtOwners.Keys);
                foreach (int id in treadnaughtState.treadnaughtIds)
                {
                    TreadnaughtOwner owner = treadnaughtState.treadnaughtOwners[id];
                    if (!TreadnaughtCurrent(owner)) { DropTreadnaughtPresentation(id); continue; }
                    try { SampleTreadnaught(owner); }
                    catch (Exception e) { TreadnaughtRejected("sample-" + e.Message); }
                }
            }
            else
                foreach (KeyValuePair<ushort, TreadnaughtPresentationWire.Replay.Entry> pair in treadnaughtState.treadnaughtReplay.Entries)
                {
                    TreadnaughtView view; EnemyState state;
                    if (!treadnaughtState.treadnaughtViews.TryGetValue(pair.Key, out view)) continue;
                    if (view.generation != treadnaughtState.treadnaughtGeneration || view.floor != myFloor || IsEnemyTombstoned(pair.Key)
                        || !enemyStates.TryGetValue(pair.Key, out state) || state.actor != view.actor || state.floor != myFloor)
                    { DestroyTreadnaughtView(pair.Key); continue; }
                    bool alive = state.visible && state.actor != null && state.actor.gameObject.activeInHierarchy
                        && !state.actor.IsGone && state.actor.healthHaver != null && !state.actor.healthHaver.IsDead;
                    if (!alive || !TreadnaughtPresentationWire.Fresh(pair.Value.At, Time.unscaledTime))
                    {
                        HideTreadnaught(view);
                        if (!view.stale) { view.stale = true; treadnaughtState.treadnaughtStale++; }
                        continue;
                    }
                    if (!view.stale && view.sequence == pair.Value.Frame.Sequence) continue;
                    try { DrawTreadnaught(pair.Key, view, pair.Value.Frame); }
                    catch (Exception e) { HideTreadnaught(view); TreadnaughtRejected("draw-" + e.Message); }
                }
            if (verboseLogs && Time.unscaledTime >= treadnaughtState.treadnaughtLogAt && (treadnaughtState.treadnaughtTx + treadnaughtState.treadnaughtRx + treadnaughtState.treadnaughtMissing > 0))
            {
                treadnaughtState.treadnaughtLogAt = Time.unscaledTime + 1;
                LogBoth("TREADNAUGHT-VISUAL tx=" + treadnaughtState.treadnaughtTx + " rx=" + treadnaughtState.treadnaughtRx + " apply=" + treadnaughtState.treadnaughtApply
                    + " missing=" + treadnaughtState.treadnaughtMissing + " stale=" + treadnaughtState.treadnaughtStale + " flyer=" + treadnaughtState.treadnaughtFlyer
                    + " pop=" + treadnaughtState.treadnaughtPop + " particles=" + treadnaughtState.treadnaughtParticles);
            }
        }
        private void DropTreadnaughtPresentation(int id)
        {
            TreadnaughtOwner owner;
            if (treadnaughtState.treadnaughtOwners.TryGetValue(id, out owner)) owner.sources.Clear();
            treadnaughtState.treadnaughtOwners.Remove(id); DestroyTreadnaughtView(id);
            if (id >= 0 && id <= ushort.MaxValue) treadnaughtState.treadnaughtReplay.Remove((ushort)id);
        }
        private void ClearTreadnaughtPresentation()
        {
            treadnaughtState.treadnaughtIds.Clear();
            treadnaughtState.treadnaughtIds.AddRange(treadnaughtState.treadnaughtViews.Keys);
            foreach (int id in treadnaughtState.treadnaughtIds) DestroyTreadnaughtView(id);
            foreach (TreadnaughtOwner owner in treadnaughtState.treadnaughtOwners.Values) owner.sources.Clear();
            treadnaughtState.treadnaughtOwners.Clear(); treadnaughtState.treadnaughtReplay.Clear(); treadnaughtState.treadnaughtGeneration = new object();
            treadnaughtState.treadnaughtLocalParticles.Clear();
            treadnaughtState.treadnaughtLocalParts.Clear();
            treadnaughtState.treadnaughtSpriteSources.Clear();
            treadnaughtState.treadnaughtSpriteCollections.Clear();
            treadnaughtState.treadnaughtSpriteMaterials.Clear();
            treadnaughtState.treadnaughtStaleSpriteKeys.Clear();
            // Keep the monotonic watermark across a transient dummy/session gate.
            // The world envelope already separates worlds; a local Clear must not
            // make same-world peers reject every subsequent low sequence.
        }
    }
}
