using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class ChargeSource
        {
            public uint id;
            public byte kind;
            public tk2dSprite sprite;
            public bool pending;
            public tk2dSpriteCollectionData collection;
            public readonly BeholsterChargeWire.Sprite sample = new BeholsterChargeWire.Sprite();
        }
        private sealed class ChargeOwner
        {
            public BeholsterController controller;
            public VFXPool meduziPool;
            public VFXPool cannonEyeFlashPool, cannonEyeLoopPool;
            public VFXPool mimicIntroPool;
            public AIActor actor;
            public uint nextId;
            public float sentAt = -1000f, visibleAt = -1000f;
            public int meduziLastSprites = -1;
            public readonly List<ChargeSource> sources = new List<ChargeSource>();
            private readonly List<ChargeSource> observed = new List<ChargeSource>();
            private readonly List<tk2dSprite> children = new List<tk2dSprite>();
            private readonly Action<GameObject> collect;
            private byte discovering;

            public ChargeOwner() { collect = Collect; }

            public void Refresh()
            {
                observed.Clear();
                if (controller != null)
                {
                    Discover(controller.chargeUpVfx, BeholsterChargeWire.Up);
                    Discover(controller.chargeDownVfx, BeholsterChargeWire.Down);
                }
                Discover(cannonEyeFlashPool, BeholsterChargeWire.CannonEyeFlash);
                Discover(cannonEyeLoopPool, BeholsterChargeWire.CannonEyeLoop);
                Discover(mimicIntroPool, BeholsterChargeWire.MimicIntro);
                // Retire objects that left the pool even if they were reused
                // elsewhere and are still active. Keep IDs for surviving sources.
                sources.Clear();
                sources.AddRange(observed);
                observed.Clear();
            }

            private void Discover(VFXPool pool, byte kind)
            {
                if (pool == null || pool.effects == null) return;
                discovering = kind;
                pool.ForEach(collect);
            }

            private void Collect(GameObject go)
            {
                if (go == null || !go.activeInHierarchy) return;
                // Ask the pool for live objects every time: the same hierarchy
                // can acquire a new sprite without changing its child count.
                go.GetComponentsInChildren<tk2dSprite>(true, children);
                foreach (tk2dSprite sprite in children)
                {
                    if (sprite == null || sprite.IsOutlineSprite || !sprite.gameObject.activeInHierarchy) continue;
                    bool known = false;
                    foreach (ChargeSource source in observed)
                        if (source.sprite == sprite) { known = true; break; }
                    if (known) continue;
                    if (observed.Count >= BeholsterChargeWire.MaxSprites)
                        throw new InvalidOperationException("Beholster charge source capacity");
                    ChargeSource cached = null;
                    foreach (ChargeSource source in sources)
                        if (source.kind == discovering && source.sprite == sprite) { cached = source; break; }
                    observed.Add(cached ?? new ChargeSource { id = NextChargeSourceId(this), kind = discovering, sprite = sprite });
                }
                children.Clear();
            }
        }
        private sealed class ChargeTemplate
        {
            public tk2dSprite source;
            public VFXPool pool;
            public GameObject prefab;
            public bool valid = true;
            public readonly Dictionary<uint, tk2dSpriteCollectionData> collections =
                new Dictionary<uint, tk2dSpriteCollectionData>();
        }
        private sealed class ChargeView
        {
            public readonly Dictionary<uint, ReplaySpriteMesh> meshes = new Dictionary<uint, ReplaySpriteMesh>();
            public AIActor actor;
            public uint sequence;
            public readonly Dictionary<uint, tk2dSprite> sprites = new Dictionary<uint, tk2dSprite>();
            public readonly Dictionary<byte, ChargeTemplate> templates = new Dictionary<byte, ChargeTemplate>();
            public readonly HashSet<uint> used = new HashSet<uint>();
            public readonly List<uint> removed = new List<uint>();
        }
        private readonly Dictionary<int, ChargeOwner> chargeOwners = new Dictionary<int, ChargeOwner>();
        private readonly Dictionary<int, ChargeView> chargeViews = new Dictionary<int, ChargeView>();
        private readonly HashSet<int> chargeCandidates = new HashSet<int>();
        private readonly List<int> chargeIds = new List<int>();
        private readonly BeholsterChargeWire.Replay chargeReplay = new BeholsterChargeWire.Replay();
        private sealed class ChargeSamples
        {
            public readonly List<BeholsterChargeWire.Sprite> Items = new List<BeholsterChargeWire.Sprite>();
            private readonly Dictionary<int, BeholsterChargeWire.Sprite[]> arrays = new Dictionary<int, BeholsterChargeWire.Sprite[]>();

            public BeholsterChargeWire.Sprite[] Snapshot()
            {
                int count = Items.Count;
                int key = count;
                BeholsterChargeWire.Sprite[] buffer;
                if (!arrays.TryGetValue(key, out buffer))
                {
                    buffer = new BeholsterChargeWire.Sprite[count];
                    if (count <= BeholsterChargeWire.MaxSprites) arrays.Add(key, buffer);
                }
                Items.CopyTo(buffer);
                return buffer;
            }
        }

        private readonly ChargeSamples chargeSamples = new ChargeSamples();
        private readonly BeholsterChargeWire.Frame chargeFrame = new BeholsterChargeWire.Frame();
        private readonly List<byte[][]> chargeSendBuffers = new List<byte[][]>();
        private int chargeSendDepth;
        private uint chargeSequence;
        private float chargeTimer;
        private int chargeErrors, chargeResourceErrors;

        private void InstallBeholsterChargeHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(BeholsterController), "ChargeFiringLaser"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BeholsterChargePostfix"));
        }
        public static void BeholsterChargePostfix(BeholsterController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted
                || !plugin.CanCreateEnemyDummies() || __instance == null) return;
            try
            {
                AIActor actor = __instance.aiActor;
                int id;
                if (actor == null || actor.CompanionOwner != null || actor.IsGone
                    || actor.healthHaver == null || actor.healthHaver.IsDead
                    || !plugin.TryFindEnemyActor(actor, out id) || id < 0 || id > ushort.MaxValue) return;
                EnemyState state;
                if (!plugin.enemyStates.TryGetValue(id, out state) || state.floor != plugin.hostFloorCounter
                    || plugin.IsEnemyTombstoned(id)) return;
                ChargeOwner owner;
                bool known = plugin.chargeOwners.TryGetValue(id, out owner);
                if (!known || owner.actor != actor || !object.ReferenceEquals(owner.controller, __instance))
                {
                    if (!known && plugin.chargeOwners.Count >= BeholsterChargeWire.MaxOwners) return;
                    uint nextId = known ? owner.nextId : 0;
                    plugin.chargeOwners[id] = owner = new ChargeOwner {
                        controller = __instance, actor = actor, nextId = nextId };
                }
                if (owner.actor == actor) plugin.SampleBeholsterCharge(id, owner, true);
            }
            catch (Exception e) { plugin.ChargeObservationFailed(e); }
        }
        private void ChargeObservationFailed(Exception e)
        {
            if (++chargeErrors <= 8) LogBoth("Beholster charge observation failed: " + e.Message);
        }
        private static uint NextChargeSourceId(ChargeOwner owner)
        {
            for (int attempt = 0; attempt <= owner.sources.Count; attempt++)
            {
                if (++owner.nextId == 0) owner.nextId++;
                bool used = false;
                foreach (ChargeSource source in owner.sources)
                    if (source.id == owner.nextId) { used = true; break; }
                if (!used) return owner.nextId;
            }
            throw new InvalidOperationException("Beholster charge identity capacity");
        }
        private void SampleBeholsterCharge(int id, ChargeOwner owner, bool edge)
        {
            EnemyState state;
            if (IsClient || !hosting || !sessionStarted || !CanCreateEnemyDummies()
                || id < 0 || id > ushort.MaxValue || IsEnemyTombstoned(id)
                || !enemyStates.TryGetValue(id, out state) || state.actor != owner.actor
                || state.floor != hostFloorCounter) return;
            float now = Time.unscaledTime;
            if (!edge && now - owner.sentAt < BeholsterChargeWire.SampleInterval) return;
            bool alive = owner.actor != null && owner.actor.healthHaver != null
                && !owner.actor.healthHaver.IsDead && !owner.actor.IsGone
                && (owner.controller != null || owner.meduziPool != null
                    || owner.cannonEyeFlashPool != null || owner.cannonEyeLoopPool != null
                    || owner.mimicIntroPool != null);
            if (alive) owner.Refresh();
            var sprites = chargeSamples.Items;
            sprites.Clear();
            foreach (ChargeSource source in owner.sources)
            {
                tk2dSprite sprite = source.sprite;
                if (source.pending) continue;
                if (!alive || sprite == null || !sprite.gameObject.activeInHierarchy || sprite.renderer == null
                    || !sprite.renderer.enabled || sprite.Collection == null || sprite.spriteId < 0
                    || sprite.spriteId > ushort.MaxValue) continue;
                Vector3 pos = sprite.transform.position, scale = sprite.transform.lossyScale;
                Color32 color = sprite.color;
                BeholsterChargeWire.Sprite part = source.sample;
                if (!object.ReferenceEquals(source.collection, sprite.Collection))
                {
                    source.collection = sprite.Collection;
                    part.Collection = BossChildrenWire.Key(source.collection.name);
                }
                part.Id = source.id; part.Kind = source.kind; part.Frame = (ushort)sprite.spriteId;
                part.Flags = (byte)((sprite.FlipX ? 1 : 0) | (sprite.FlipY ? 2 : 0) | (sprite.IsPerpendicular ? 4 : 0));
                part.X = pos.x; part.Y = pos.y; part.Z = pos.z; part.Angle = sprite.transform.eulerAngles.z;
                part.ScaleX = scale.x; part.ScaleY = scale.y; part.Height = sprite.HeightOffGround;
                part.R = color.r; part.G = color.g; part.B = color.b; part.A = color.a;
                sprites.Add(part);
            }
            if (sprites.Count != 0) owner.visibleAt = now;
            if (!edge && sprites.Count == 0 && now - owner.visibleAt > BeholsterChargeWire.EndReplayFor) return;
            if (++chargeSequence == 0) chargeSequence++;
            chargeFrame.Enemy = (ushort)id;
            chargeFrame.Sequence = chargeSequence;
            chargeFrame.Sprites = chargeSamples.Snapshot();
            int sampledCount = sprites.Count;
            // Broadcast copies or consumes the packet synchronously. A nested
            // send must not overwrite bytes still in use by its caller.
            if (chargeSendDepth == chargeSendBuffers.Count)
                chargeSendBuffers.Add(new byte[BeholsterChargeWire.MaxSprites + 1][]);
            byte[] packet = BeholsterChargeWire.Encode(chargeFrame, ProtocolRevision, chargeSendBuffers[chargeSendDepth]);
            if (packet != null)
            {
                chargeSendDepth++;
                try { if (BroadcastWorldPacket(packet)) owner.sentAt = now; }
                finally { chargeSendDepth--; }
            }
            if (owner.meduziPool != null && sampledCount != owner.meduziLastSprites)
            {
                owner.meduziLastSprites = sampledCount;
                LogBoth("meduzi muzzle host id=" + id + " sprites=" + sampledCount + " sequence=" + chargeSequence);
            }
        }
        private void HandleBeholsterCharge(byte[] packet)
        {
            if (!IsClient || !sessionStarted || !BeholsterChargeWire.Valid(packet, ProtocolRevision)
                || IsEnemyTombstoned(BitConverter.ToUInt16(packet, 12))) return;
            chargeReplay.AcceptValidated(packet, Time.unscaledTime);
        }
        private static void AddChargeCollection(ChargeTemplate template, tk2dSpriteCollectionData collection)
        {
            if (collection == null) return;
            uint key = BossChildrenWire.Key(collection.name);
            tk2dSpriteCollectionData prior;
            if (key == 0 || (template.collections.TryGetValue(key, out prior) && !object.ReferenceEquals(prior, collection)))
                template.valid = false;
            else template.collections[key] = collection;
        }
        private ChargeOwner TrackMimicIntroOwner(int id, AIActor actor)
        {
            EnemyState state;
            if (IsClient || !hosting || !sessionStarted || !CanCreateEnemyDummies()
                || !MimicIntro.HasMimicIntro(actor) || actor.CompanionOwner != null || actor.IsGone
                || actor.healthHaver == null || actor.healthHaver.IsDead
                || id < 0 || id > ushort.MaxValue || IsEnemyTombstoned(id)
                || !enemyStates.TryGetValue(id, out state) || !object.ReferenceEquals(state.actor, actor)
                || state.floor != hostFloorCounter) return null;
            VFXPool pool = MimicIntro.MimicIntroPool(actor);
            ChargeOwner owner;
            bool known = chargeOwners.TryGetValue(id, out owner);
            if (known && object.ReferenceEquals(owner.actor, actor)
                && object.ReferenceEquals(owner.mimicIntroPool, pool)) return owner;
            if (!known && (pool == null || chargeOwners.Count >= BeholsterChargeWire.MaxOwners)) return null;
            uint nextId = known ? owner.nextId : 0;
            float visibleAt = known ? owner.visibleAt : -1000f;
            chargeOwners[id] = owner = new ChargeOwner {
                actor = actor, mimicIntroPool = pool, nextId = nextId, visibleAt = visibleAt };
            return owner;
        }

        private void ObserveMimicIntro(int id, AIActor actor)
        {
            ChargeOwner owner = TrackMimicIntroOwner(id, actor);
            if (owner == null) return;
            // A completed native PlayVfx starts a new intro effect generation, even
            // when the pool reuses an object that was still active at the last sample.
            owner.sources.Clear();
            SampleBeholsterCharge(id, owner, true);
        }

        private void RegisterChargeCandidate(int id, EnemyState state)
        {
            MimicIntro.RegisterCandidate(chargeCandidates, id, state.actor, CannonbalrogEyeGuid);
        }

        private struct ChargeCandidateOwner : MimicIntro.ICandidateOwner
        {
            private readonly EtgMultiplayerPlugin plugin;
            internal ChargeCandidateOwner(EtgMultiplayerPlugin plugin) { this.plugin = plugin; }
            public AIActor FindActor(int id)
            {
                EnemyState state;
                return plugin.enemyStates.TryGetValue(id, out state) ? state.actor : null;
            }
            public void TrackCannon(int id, AIActor actor) { plugin.TrackCannonbalrogEyeOwner(id, actor); }
            public void TrackMimic(int id, AIActor actor) { plugin.TrackMimicIntroOwner(id, actor); }
            public void ObservationFailed(Exception error) { plugin.ChargeObservationFailed(error); }
        }

        private void TrackChargeCandidates()
        {
            MimicIntro.TrackCandidates(chargeCandidates, chargeIds, CannonbalrogEyeGuid, new ChargeCandidateOwner(this));
        }

        private ChargeTemplate GetChargeTemplate(ChargeView view, byte kind)
        {
            ChargeTemplate template;
            BeholsterController controller = view.actor.GetComponent<BeholsterController>();
            VFXPool pool = kind == BeholsterChargeWire.MeduziMuzzle
                ? null
                : (kind == BeholsterChargeWire.MimicIntro ? MimicIntro.MimicIntroPool(view.actor)
                : (kind == BeholsterChargeWire.CannonEyeFlash || kind == BeholsterChargeWire.CannonEyeLoop
                    ? CannonbalrogEyePool(view.actor, kind)
                    : (controller == null ? null : (kind == BeholsterChargeWire.Up ? controller.chargeUpVfx : controller.chargeDownVfx))));
            GameObject prefab = MimicIntro.SingleChargePrefab(pool);
            if (view.templates.TryGetValue(kind, out template)
                && object.ReferenceEquals(template.pool, pool) && object.ReferenceEquals(template.prefab, prefab))
                return template;
            view.templates[kind] = template = new ChargeTemplate { pool = pool, prefab = prefab };
            // The audited native resources each contain one plain sprite. Do not
            // silently substitute a different prefab if another asset pack changes this.
            if (pool == null || pool.effects == null || pool.effects.Length != 1
                || pool.effects[0] == null || pool.effects[0].effects == null || pool.effects[0].effects.Length != 1
                || pool.effects[0].effects[0] == null || pool.effects[0].effects[0].effect == null)
            { template.valid = false; return template; }
            tk2dBaseSprite[] sprites = prefab.GetComponentsInChildren<tk2dBaseSprite>(true);
            if (sprites.Length != 1 || !(sprites[0] is tk2dSprite) || sprites[0].renderer == null)
            { template.valid = false; return template; }
            template.source = (tk2dSprite)sprites[0];
            AddChargeCollection(template, template.source.Collection);
            tk2dSpriteAnimator animator = template.source.GetComponent<tk2dSpriteAnimator>();
            if (animator != null && animator.Library != null && animator.Library.clips != null)
                foreach (tk2dSpriteAnimationClip clip in animator.Library.clips)
                    if (clip != null && clip.frames != null)
                        foreach (tk2dSpriteAnimationFrame frame in clip.frames)
                            if (frame != null) AddChargeCollection(template, frame.spriteCollection);
            return template;
        }
        private static bool ChargeCreatesCollider(tk2dSpriteDefinition definition)
        {
            // tk2dSprite.Build -> CreateCollider can add a BoxCollider2D.
            return definition.physicsEngine == tk2dSpriteDefinition.PhysicsEngine.Physics2D
                && definition.colliderType == tk2dSpriteDefinition.ColliderType.Box;
        }
        private bool DrawBeholsterCharge(int id, AIActor actor, BeholsterChargeWire.Frame frame)
        {
            ChargeView view;
            if (!chargeViews.TryGetValue(id, out view) || view.actor != actor)
            {
                DestroyChargeView(id);
                chargeViews[id] = view = new ChargeView { actor = actor };

            }
            if (view.sequence == frame.Sequence)
            {
                foreach (tk2dSprite sprite in view.sprites.Values)
                    if (sprite != null) sprite.renderer.enabled = true;
                return true;
            }
            foreach (BeholsterChargeWire.Sprite part in frame.Sprites)
            {
                ChargeTemplate template = GetChargeTemplate(view, part.Kind);
                tk2dSpriteCollectionData collection;
                if (!template.valid || !template.collections.TryGetValue(part.Collection, out collection)
                    || collection == null || collection.spriteDefinitions == null
                    || part.Frame >= collection.spriteDefinitions.Length || collection.spriteDefinitions[part.Frame] == null
                    || ChargeCreatesCollider(collection.spriteDefinitions[part.Frame]))
                {
                    HideChargeView(id);
                    if (++chargeResourceErrors <= 8) LogBoth("Beholster charge resource rejected enemy=" + id);
                    return false;
                }
            }
            view.used.Clear();
            foreach (BeholsterChargeWire.Sprite part in frame.Sprites)
            {
                view.used.Add(part.Id);
                ChargeTemplate template = view.templates[part.Kind];
                tk2dSprite sprite;
                if (!view.sprites.TryGetValue(part.Id, out sprite) || sprite == null)
                {
                    GameObject go = new GameObject("EtgmBeholsterCharge_" + id + "_" + part.Id);
                    go.layer = template.source.gameObject.layer;
                    sprite = go.AddComponent<tk2dSprite>();
                    sprite.renderer.enabled = false;
                    sprite.SetSprite(template.collections[part.Collection], part.Frame);
                    sprite.usesOverrideMaterial = template.source.usesOverrideMaterial;
                    if (sprite.usesOverrideMaterial) sprite.renderer.sharedMaterial = template.source.renderer.sharedMaterial;
                    sprite.ignoresTiltworldDepth = part.Kind == BeholsterChargeWire.MeduziMuzzle
                        || part.Kind == BeholsterChargeWire.CannonEyeFlash || part.Kind == BeholsterChargeWire.CannonEyeLoop
                        || part.Kind == BeholsterChargeWire.MimicIntro
                        ? template.source.ignoresTiltworldDepth : true;
                    view.sprites[part.Id] = sprite;
                }
                sprite.SetSprite(template.collections[part.Collection], part.Frame);
                sprite.transform.position = new Vector3(part.X, part.Y, part.Z);
                sprite.transform.rotation = Quaternion.Euler(0f, 0f, part.Angle);
                sprite.transform.localScale = new Vector3(part.ScaleX, part.ScaleY, 1f);
                sprite.HeightOffGround = part.Height;
                sprite.FlipX = (part.Flags & 1) != 0; sprite.FlipY = (part.Flags & 2) != 0;
                ReplaySpriteMesh.For(view.meshes, part.Id).Apply(sprite, (part.Flags & 4) != 0);
                sprite.color = new Color32(part.R, part.G, part.B, part.A);
                sprite.UpdateZDepthAttached(part.Z + part.Height, part.Y, sprite.IsPerpendicular);
                sprite.renderer.enabled = true;
            }
            view.removed.Clear();
            foreach (uint key in view.sprites.Keys)
                if (!view.used.Contains(key)) view.removed.Add(key);
            foreach (uint key in view.removed)
            {
                DestroyChargeSprite(view.sprites[key]);
                view.sprites.Remove(key);
                view.meshes.Remove(key);
            }
            view.sequence = frame.Sequence;
            return true;
        }
        private static void DestroyChargeSprite(tk2dSprite sprite)
        {
            if (sprite == null) return;
            sprite.renderer.enabled = false; UnityEngine.Object.Destroy(sprite.gameObject);
        }
        private void HideChargeView(int id)
        {
            ChargeView view;
            if (chargeViews.TryGetValue(id, out view))
                foreach (tk2dSprite sprite in view.sprites.Values)
                    if (sprite != null) sprite.renderer.enabled = false;
        }
        private void DestroyChargeView(int id)
        {
            ChargeView view;
            if (chargeViews.TryGetValue(id, out view))
                foreach (tk2dSprite sprite in view.sprites.Values) DestroyChargeSprite(sprite);
            chargeViews.Remove(id);
        }
        private void TickBeholsterCharge(float dt)
        {
            if (!sessionStarted || !CanCreateEnemyDummies())
            {
                foreach (int id in chargeViews.Keys) HideChargeView(id);
                return;
            }
            if (!IsClient)
            {
                if (!hosting) return;
                chargeTimer += dt;
                if (chargeTimer < BeholsterChargeWire.SampleInterval) return;
                chargeTimer = 0f;
                if (chargeCandidates.Count != 0) TrackChargeCandidates();
                if (chargeOwners.Count == 0) return;
                chargeIds.Clear();
                chargeIds.AddRange(chargeOwners.Keys);
                foreach (int id in chargeIds)
                {
                    EnemyState state;
                    ChargeOwner owner = chargeOwners[id];
                    if (!enemyStates.TryGetValue(id, out state) || state.actor != owner.actor
                        || state.floor != hostFloorCounter || IsEnemyTombstoned(id))
                    { DropBeholsterCharge(id); continue; }
                    try { SampleBeholsterCharge(id, owner, false); }
                    catch (Exception e) { ChargeObservationFailed(e); }
                }
                return;
            }
            foreach (BeholsterChargeWire.Replay.Entry entry in chargeReplay.Values)
            {
                int id = entry.Frame.Enemy;
                EnemyState state;
                if (!IsEnemyTombstoned(id) && BeholsterChargeWire.Fresh(entry.At, Time.unscaledTime)
                    && enemyStates.TryGetValue(id, out state) && state.floor == myFloor
                    && state.visible && state.actor != null && state.actor.gameObject.activeInHierarchy
                    && !state.actor.IsGone && state.actor.healthHaver != null && !state.actor.healthHaver.IsDead)
                    DrawBeholsterCharge(id, state.actor, entry.Frame);
                else DestroyChargeView(id);
            }
        }
        private void DropBeholsterCharge(int id)
        {
            chargeOwners.Remove(id);
            if (id >= 0 && id <= ushort.MaxValue) chargeReplay.Remove((ushort)id);
            DestroyChargeView(id);
        }
        private void ClearBeholsterCharge()
        {
            chargeIds.Clear();
            chargeIds.AddRange(chargeViews.Keys);
            foreach (int id in chargeIds) DestroyChargeView(id);
            chargeCandidates.Clear(); chargeOwners.Clear(); chargeReplay.Clear();
            chargeSequence = 0; chargeTimer = 0f;
        }
    }
}
