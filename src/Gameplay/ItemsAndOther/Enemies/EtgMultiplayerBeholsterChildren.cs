using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // #82: Beholster children (eye/pupil/six tentacle bodies/six guns) on the existing 0xAD
    // BossChildren channel. This file is additive on purpose: src/EtgMultiplayerBossChildren.cs
    // is owned by another lane token, so the six integration points are installed here as
    // idempotent Harmony hooks instead of edits to that file.
    //
    // Hooks:
    //   HasMirroredBossChildren   -> true for the normal-floor Beholster GUID only
    //   BossChildSources          -> the ordered 14 sources above
    //   BossChildSourcePath       -> stable "$etgm-beholster/..." paths
    //   GetBossChildren           -> returns a non-cached invalid map until the set is complete
    //   DropBossChildren          -> releases that actor's synthetic client guns
    //   ClearBossChildren         -> releases every Beholster child set on floor clear
    public partial class EtgMultiplayerPlugin
    {
        private const string BeholsterChildHarmonyId = "etgm.beholster.children";
        private const string BeholsterChildGuid = "4b992de5b4274168a8878ef9bf7ea36b";
        private const int BeholsterChildTentacles = 6;
        private const int BeholsterChildParts = 14;
        private const string BeholsterChildPathRoot = "$etgm-beholster/";

        private static Harmony beholsterChildHarmony;
        private static bool beholsterChildInstalled;
        private static bool beholsterChildFailed;
        private static int beholsterChildCurrentId = -1;
        private static int beholsterChildGunLogs;

        private static readonly Dictionary<int, BeholsterChildSet> beholsterChildSets =
            new Dictionary<int, BeholsterChildSet>();
        private static readonly Dictionary<int, List<tk2dSprite>> beholsterClientGuns =
            new Dictionary<int, List<tk2dSprite>>();
        private static readonly List<int> beholsterChildScratch = new List<int>();
        private static readonly List<tk2dBaseSprite> beholsterChildNoSources = new List<tk2dBaseSprite>();

        private sealed class BeholsterChildSet
        {
            public AIActor actor;
            public int enemyId = -1;
            public readonly List<tk2dBaseSprite> sources = new List<tk2dBaseSprite>();
            public readonly List<string> paths = new List<string>();
            public bool ready;
            public float retryAt;
            public int skipLogs;
        }

        // Self-install after the first scene load, matching the project-wide self-install pattern.
        // A failure is contained: every hook stays off and the marker below is the only trace;
        // the class behaves exactly as before this file existed.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void BeholsterChildBootstrap()
        {
            try { InstallBeholsterChildHooks(); }
            catch (Exception error) { BeholsterChildLog("BEHOLSTER-CHILDREN installed=0 " + error.Message); }
        }

        private static void BeholsterChildLog(string message)
        {
            try
            {
                EtgMultiplayerPlugin instance = EtgMultiplayerPlugin.Instance;
                if (instance != null) instance.LogBoth(message);
                else Debug.Log(message);
            }
            catch (Exception) { }
        }

        private static bool InstallBeholsterChildHooks()
        {
            if (beholsterChildInstalled) return true;
            if (beholsterChildFailed) return false;
            try
            {
                Type type = typeof(EtgMultiplayerPlugin);
                MethodInfo mirrored = AccessTools.Method(type, "HasMirroredBossChildren", new Type[] { typeof(AIActor) });
                MethodInfo sources = AccessTools.Method(type, "BossChildSources", new Type[] { typeof(AIActor) });
                MethodInfo path = AccessTools.Method(type, "BossChildSourcePath", new Type[] { typeof(tk2dBaseSprite), typeof(AIActor) });
                MethodInfo get = AccessTools.Method(type, "GetBossChildren", new Type[] { typeof(int), typeof(AIActor) });
                MethodInfo drop = AccessTools.Method(type, "DropBossChildren", new Type[] { typeof(int), typeof(bool) });
                MethodInfo clear = AccessTools.Method(type, "ClearBossChildren", new Type[0]);
                MethodInfo mirroredPrefix = AccessTools.Method(type, "BeholsterChildHasMirroredPrefix");
                MethodInfo sourcesPrefix = AccessTools.Method(type, "BeholsterChildSourcesPrefix");
                MethodInfo pathPrefix = AccessTools.Method(type, "BeholsterChildSourcePathPrefix");
                MethodInfo getPrefix = AccessTools.Method(type, "BeholsterChildGetBossChildrenPrefix");
                MethodInfo getFinalizer = AccessTools.Method(type, "BeholsterChildGetBossChildrenFinalizer");
                MethodInfo dropPostfix = AccessTools.Method(type, "BeholsterChildDropPostfix");
                MethodInfo clearPostfix = AccessTools.Method(type, "BeholsterChildClearPostfix");
                if (mirrored == null || sources == null || path == null || get == null || drop == null || clear == null
                    || mirroredPrefix == null || sourcesPrefix == null || pathPrefix == null
                    || getPrefix == null || getFinalizer == null || dropPostfix == null || clearPostfix == null)
                    throw new MissingMethodException("beholster children hook target missing");

                Harmony harmony = new Harmony(BeholsterChildHarmonyId);
                harmony.Patch(mirrored, prefix: new HarmonyMethod(mirroredPrefix));
                harmony.Patch(sources, prefix: new HarmonyMethod(sourcesPrefix));
                harmony.Patch(path, prefix: new HarmonyMethod(pathPrefix));
                harmony.Patch(get, prefix: new HarmonyMethod(getPrefix), finalizer: new HarmonyMethod(getFinalizer));
                harmony.Patch(drop, postfix: new HarmonyMethod(dropPostfix));
                harmony.Patch(clear, postfix: new HarmonyMethod(clearPostfix));
                beholsterChildHarmony = harmony;
                beholsterChildInstalled = true;
                BeholsterChildLog("BEHOLSTER-CHILDREN installed=1 guid=" + BeholsterChildGuid);
                return true;
            }
            catch (Exception error)
            {
                beholsterChildFailed = true;
                BeholsterChildLog("BEHOLSTER-CHILDREN installed=0 " + error.Message);
                return false;
            }
        }

        // Kept for lifecycle symmetry; the plugin lives for the process, and re-install is a no-op.
        private static void UninstallBeholsterChildHooks()
        {
            try
            {
                if (beholsterChildHarmony != null) beholsterChildHarmony.UnpatchSelf();
            }
            catch (Exception) { }
            beholsterChildHarmony = null;
            beholsterChildInstalled = false;
            beholsterChildFailed = false;
        }

        private static bool IsBeholsterChildActor(AIActor actor)
        {
            if (actor == null || actor.EnemyGuid != BeholsterChildGuid) return false;
            return actor.GetComponent<BeholsterController>() != null;
        }

        private static bool BeholsterChildHasMirroredPrefix(AIActor actor, ref bool __result)
        {
            if (!IsBeholsterChildActor(actor)) return true;
            __result = true;
            return false;
        }

        private static bool BeholsterChildSourcesPrefix(AIActor actor, ref List<tk2dBaseSprite> __result)
        {
            if (!IsBeholsterChildActor(actor)) return true;
            __result = BeholsterChildSources(actor);
            return false;
        }

        private static bool BeholsterChildSourcePathPrefix(tk2dBaseSprite source, AIActor actor, ref string __result)
        {
            if (!IsBeholsterChildActor(actor)) return true;
            __result = BeholsterChildSourcePath(source, actor);
            return false;
        }

        private static bool BeholsterChildGetBossChildrenPrefix(int id, AIActor actor, ref BossChildren __result)
        {
            if (!IsBeholsterChildActor(actor)) return true;
            beholsterChildCurrentId = id;
            if (BeholsterChildReady(actor))
                return true;
            beholsterChildCurrentId = -1;
            // Not ready: return a non-cached invalid map. The caller skips this frame and the
            // next call retries, so an empty or partial map is never cached.
            BossChildren pending = new BossChildren();
            pending.actor = actor;
            pending.valid = false;
            __result = pending;
            return false;
        }

        private static void BeholsterChildGetBossChildrenFinalizer()
        {
            beholsterChildCurrentId = -1;
        }

        private static void BeholsterChildDropPostfix(int id)
        {
            ReleaseBeholsterChildSetByEnemyId(id);
        }

        private static void BeholsterChildClearPostfix()
        {
            ClearBeholsterChildSets();
        }

        private static bool BeholsterChildReady(AIActor actor)
        {
            BeholsterChildSet set = GetBeholsterChildSet(actor);
            return set != null && set.ready;
        }

        private static BeholsterChildSet GetBeholsterChildSet(AIActor actor)
        {
            if (actor == null) return null;
            int instanceId = actor.GetInstanceID();
            BeholsterChildSet set;
            if (beholsterChildSets.TryGetValue(instanceId, out set) && set.actor == actor)
            {
                if (set.ready) return set;
                if (Time.unscaledTime < set.retryAt) return null;
                BuildBeholsterChildSet(actor, set);
                set.retryAt = Time.unscaledTime + 0.5f;
                return set.ready ? set : null;
            }
            set = new BeholsterChildSet();
            set.actor = actor;
            beholsterChildSets[instanceId] = set;
            BuildBeholsterChildSet(actor, set);
            set.retryAt = Time.unscaledTime + 0.5f;
            return set.ready ? set : null;
        }

        private static List<tk2dBaseSprite> BeholsterChildSources(AIActor actor)
        {
            BeholsterChildSet set = GetBeholsterChildSet(actor);
            if (set == null) return beholsterChildNoSources;
            if (beholsterChildCurrentId >= 0) set.enemyId = beholsterChildCurrentId;
            return set.sources;
        }

        private static string BeholsterChildSourcePath(tk2dBaseSprite source, AIActor actor)
        {
            BeholsterChildSet set = GetBeholsterChildSet(actor);
            if (set != null && source != null)
            {
                int index = set.sources.IndexOf(source);
                if (index >= 0 && index < set.paths.Count) return set.paths[index];
            }
            return source != null && actor != null ? BossChildPath(source.transform, actor.transform) : "";
        }

        // Pure path contract. Kept static and dependency-free so the offline test can extract it.
        private static string BeholsterChildPath(int kind, int index)
        {
            switch (kind)
            {
                case 0:
                    return BeholsterChildPathRoot + "eye/";
                case 1:
                    return BeholsterChildPathRoot + "pupil/";
                case 2:
                    return index >= 0 && index < BeholsterChildTentacles
                        ? BeholsterChildPathRoot + "tentacle/" + index + "/body/" : "";
                case 3:
                    return index >= 0 && index < BeholsterChildTentacles
                        ? BeholsterChildPathRoot + "tentacle/" + index + "/gun/" : "";
                default:
                    return "";
            }
        }

        private static void BuildBeholsterChildSet(AIActor actor, BeholsterChildSet set)
        {
            set.ready = false;
            set.sources.Clear();
            set.paths.Clear();
            BeholsterController controller = actor.GetComponent<BeholsterController>();
            if (controller == null || controller.eyeSprite == null || controller.pupilSprite == null)
            {
                BeholsterChildSkip(set, "eye");
                return;
            }
            List<BeholsterTentacleController> tentacles = new List<BeholsterTentacleController>(
                actor.GetComponentsInChildren<BeholsterTentacleController>(true));
            if (tentacles.Count != BeholsterChildTentacles)
            {
                BeholsterChildSkip(set, "tentacles=" + tentacles.Count);
                return;
            }
            tentacles.Sort(delegate(BeholsterTentacleController left, BeholsterTentacleController right)
            {
                return string.CompareOrdinal(BeholsterChildSortKey(left.transform, actor.transform),
                    BeholsterChildSortKey(right.transform, actor.transform));
            });
            bool isClient = EtgMultiplayerPlugin.Instance != null && EtgMultiplayerPlugin.Instance.IsClient;
            List<tk2dSprite> guns = null;
            if (isClient)
            {
                guns = EnsureBeholsterChildGuns(actor, tentacles);
                if (guns == null)
                {
                    BeholsterChildSkip(set, "guns");
                    return;
                }
            }
            List<tk2dBaseSprite> sources = new List<tk2dBaseSprite>();
            List<string> paths = new List<string>();
            sources.Add(controller.eyeSprite);
            paths.Add(BeholsterChildPath(0, 0));
            sources.Add(controller.pupilSprite);
            paths.Add(BeholsterChildPath(1, 0));
            for (int i = 0; i < tentacles.Count; i++)
            {
                tk2dBaseSprite body = tentacles[i].sprite;
                tk2dBaseSprite gun = isClient ? guns[i] : (tentacles[i].Gun != null ? tentacles[i].Gun.sprite : null);
                if (body == null || gun == null)
                {
                    BeholsterChildSkip(set, "part=" + i);
                    return;
                }
                sources.Add(body);
                paths.Add(BeholsterChildPath(2, i));
                sources.Add(gun);
                paths.Add(BeholsterChildPath(3, i));
            }
            HashSet<tk2dBaseSprite> seen = new HashSet<tk2dBaseSprite>();
            HashSet<uint> keys = new HashSet<uint>();
            for (int i = 0; i < sources.Count; i++)
            {
                if (!seen.Add(sources[i]))
                {
                    BeholsterChildSkip(set, "duplicate");
                    return;
                }
                if (!keys.Add(BossChildrenWire.Key(paths[i] + "#0")))
                {
                    BeholsterChildSkip(set, "key");
                    return;
                }
            }
            if (sources.Count != BeholsterChildParts)
            {
                BeholsterChildSkip(set, "count=" + sources.Count);
                return;
            }
            set.sources.AddRange(sources);
            set.paths.AddRange(paths);
            if (!isClient)
            {
                EtgMultiplayerPlugin plugin = EtgMultiplayerPlugin.Instance;
                if (plugin != null) plugin.AttachBeholsterProjectileSources(actor);
            }
            set.ready = true;
            set.enemyId = beholsterChildCurrentId;
            BeholsterChildLog("beholster children ready id=" + (set.enemyId >= 0 ? set.enemyId.ToString() : "?")
                + " owner=" + (isClient ? "client" : "host") + " parts=" + set.sources.Count);
        }

        private static string BeholsterChildSortKey(Transform transform, Transform root)
        {
            if (transform == null || transform == root) return "";
            return BeholsterChildSortKey(transform.parent, root) + "/" + transform.GetSiblingIndex().ToString("D3");
        }

        private static void BeholsterChildSkip(BeholsterChildSet set, string reason)
        {
            if (set.skipLogs >= 3) return;
            set.skipLogs++;
            BeholsterChildLog("beholster children skipped actor="
                + (set.actor != null ? set.actor.name : "?") + " reason=" + reason);
        }

        private static List<tk2dSprite> EnsureBeholsterChildGuns(AIActor actor, List<BeholsterTentacleController> tentacles)
        {
            int instanceId = actor.GetInstanceID();
            List<tk2dSprite> existing;
            if (beholsterClientGuns.TryGetValue(instanceId, out existing) && existing != null
                && existing.Count == tentacles.Count)
            {
                bool complete = true;
                for (int i = 0; i < existing.Count; i++)
                    if (existing[i] == null) { complete = false; break; }
                if (complete) return existing;
                DestroyBeholsterChildGuns(existing);
                beholsterClientGuns.Remove(instanceId);
            }
            List<tk2dSprite> created = new List<tk2dSprite>();
            for (int i = 0; i < tentacles.Count; i++)
            {
                tk2dSprite gun = CreateBeholsterChildGun(actor, tentacles[i], i);
                if (gun == null)
                {
                    DestroyBeholsterChildGuns(created);
                    return null;
                }
                created.Add(gun);
            }
            beholsterClientGuns[instanceId] = created;
            return created;
        }

        private static tk2dSprite CreateBeholsterChildGun(AIActor actor, BeholsterTentacleController tentacle, int index)
        {
            Transform attach = tentacle != null ? tentacle.transform.Find("gun") : null;
            if (attach == null)
            {
                BeholsterChildSkipGun("attach=" + index);
                return null;
            }
            PickupObject prefab = null;
            try { prefab = PickupObjectDatabase.GetById(tentacle.GunId); }
            catch (Exception error) { BeholsterChildSkipGun("prefab=" + index + " " + error.Message); return null; }
            if (prefab == null)
            {
                BeholsterChildSkipGun("prefab=" + index + " gunId=" + tentacle.GunId);
                return null;
            }
            Gun gunAsset = prefab as Gun;
            tk2dBaseSprite asset = gunAsset != null ? gunAsset.sprite : null;
            if (asset == null)
            {
                tk2dSprite child = prefab.GetComponentInChildren<tk2dSprite>(true);
                asset = child;
            }
            if (asset == null || asset.Collection == null || asset.renderer == null)
            {
                BeholsterChildSkipGun("sprite=" + index + " gunId=" + tentacle.GunId);
                return null;
            }
            GameObject go = new GameObject("EtgmBeholsterGun" + index);
            go.layer = actor.gameObject.layer;
            go.transform.SetParent(attach, false);
            Vector3 offset = asset.transform.position;
            Quaternion rotation = asset.transform.rotation;
            if (gunAsset != null && gunAsset.transform != null)
            {
                offset = gunAsset.transform.InverseTransformPoint(asset.transform.position);
                rotation = Quaternion.Inverse(gunAsset.transform.rotation) * asset.transform.rotation;
            }
            go.transform.localPosition = offset;
            go.transform.localRotation = rotation;
            go.transform.localScale = asset.transform.localScale;
            tk2dSprite sprite = tk2dSprite.AddComponent(go, asset.Collection, asset.spriteId);
            sprite.IsPerpendicular = asset.IsPerpendicular;
            sprite.independentOrientation = asset.independentOrientation;
            sprite.ignoresTiltworldDepth = asset.ignoresTiltworldDepth;
            sprite.depthUsesTrimmedBounds = asset.depthUsesTrimmedBounds;
            sprite.HeightOffGround = 0.05f;
            sprite.color = asset.color;
            sprite.renderer.sortingLayerID = asset.renderer.sortingLayerID;
            sprite.renderer.sortingOrder = asset.renderer.sortingOrder;
            if (asset.usesOverrideMaterial)
            {
                sprite.usesOverrideMaterial = true;
                sprite.renderer.sharedMaterial = asset.renderer.sharedMaterial;
            }
            SpriteOutlineManager.AddOutlineToSprite(sprite, Color.black, 0.35f);
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] != null) renderers[i].enabled = false;
            return sprite;
        }

        private static void BeholsterChildSkipGun(string reason)
        {
            if (beholsterChildGunLogs >= 6) return;
            beholsterChildGunLogs++;
            BeholsterChildLog("beholster client guns unavailable " + reason);
        }

        private static void DestroyBeholsterChildGuns(List<tk2dSprite> guns)
        {
            if (guns == null) return;
            for (int i = 0; i < guns.Count; i++)
                if (guns[i] != null && guns[i].gameObject != null)
                    UnityEngine.Object.Destroy(guns[i].gameObject);
        }

        private static void ReleaseBeholsterChildSetByEnemyId(int enemyId)
        {
            beholsterChildScratch.Clear();
            foreach (KeyValuePair<int, BeholsterChildSet> entry in beholsterChildSets)
                if (entry.Value.enemyId == enemyId) beholsterChildScratch.Add(entry.Key);
            for (int i = 0; i < beholsterChildScratch.Count; i++)
                ReleaseBeholsterChildSet(beholsterChildScratch[i]);
            beholsterChildScratch.Clear();
        }

        private static void ReleaseBeholsterChildSet(int actorInstanceId)
        {
            EtgMultiplayerPlugin plugin = EtgMultiplayerPlugin.Instance;
            if (plugin != null) plugin.ReleaseBeholsterProjectileSources(actorInstanceId);
            beholsterChildSets.Remove(actorInstanceId);
            List<tk2dSprite> guns;
            if (beholsterClientGuns.TryGetValue(actorInstanceId, out guns))
            {
                beholsterClientGuns.Remove(actorInstanceId);
                DestroyBeholsterChildGuns(guns);
            }
        }

        private static void ClearBeholsterChildSets()
        {
            EtgMultiplayerPlugin plugin = EtgMultiplayerPlugin.Instance;
            if (plugin != null) plugin.ClearBeholsterProjectileSources();
            beholsterChildScratch.Clear();
            foreach (KeyValuePair<int, BeholsterChildSet> entry in beholsterChildSets)
                beholsterChildScratch.Add(entry.Key);
            foreach (KeyValuePair<int, List<tk2dSprite>> entry in beholsterClientGuns)
                if (!beholsterChildScratch.Contains(entry.Key)) beholsterChildScratch.Add(entry.Key);
            for (int i = 0; i < beholsterChildScratch.Count; i++)
                ReleaseBeholsterChildSet(beholsterChildScratch[i]);
            beholsterChildScratch.Clear();
        }

        // Body-frame and Bro diagnostic fields are inspected on the plugin by native
        // receipts. Keep one table, scratch list and cadence per plugin instance.
        private readonly List<BashelliskSegment> scratchBossParts = new List<BashelliskSegment>();
        private readonly Dictionary<int, ReplicaPartsOrchestrator.ReplicaBodyFrame> replicaBodyFrames = new Dictionary<int, ReplicaPartsOrchestrator.ReplicaBodyFrame>();
        private uint bossPartsSequence;
        private readonly ReplicaPartsOrchestrator.BossReplicaPartSendCadenceCore bossReplicaPartCadence = new ReplicaPartsOrchestrator.BossReplicaPartSendCadenceCore();

        private void RefreshReplicaPartContactGates()
        {
            foreach (ReplicaPartsOrchestrator.ReplicaBodyFrame frame in replicaBodyFrames.Values)
            {
                if (frame == null || frame.parts == null) continue;
                for (int i = 0; i < frame.parts.Count; i++)
                {
                    ReplicaPartsOrchestrator.ReplicaBodyPart part = frame.parts[i];
                    if (part != null && part.body != null) SyncReplicaContactGateForBody(part.body);
                }
            }
        }

        private bool ScheduleReplicaBodyParts(AIActor actor)
        {
            return ReplicaPartsOrchestrator.ScheduleReplicaBodyParts(actor);
        }

        private void BroadcastBossParts()
        {
            if (IsClient || !hosting || !sessionStarted || !HasLiveBosses) return;
            foreach (KeyValuePair<int, EnemyState> pair in hostBossCandidates)
            {
                byte[] packet = ReplicaPartsOrchestrator.CaptureBossParts(pair.Key, pair.Value.actor,
                    scratchBossParts, ref bossPartsSequence, Magic, ProtocolRevision);
                if (packet != null) BroadcastWorldPacket(packet);
            }
        }

        private void HandleBossParts(byte[] packet)
        {
            if (!IsClient || !BossPartsWire.Valid(packet, ProtocolRevision)) return;
            int id = BitConverter.ToUInt16(packet, 12);
            if (IsEnemyTombstoned(id)) return;
            ReplicaPartsOrchestrator.AcceptFrame(replicaBodyFrames, id, packet);
        }

        private struct ReplicaPartsNative : ReplicaPartsOrchestrator.IClientNative<EnemyState>
        {
            private readonly EtgMultiplayerPlugin owner;

            internal ReplicaPartsNative(EtgMultiplayerPlugin owner) { this.owner = owner; }
            public bool Tombstoned(int id) { return owner.IsEnemyTombstoned(id); }
            public AIActor Actor(EnemyState enemy) { return enemy.actor; }
            public bool Hittable(EnemyState enemy) { return enemy.hittable; }
            public tk2dSprite CreateSprite(tk2dBaseSprite source, string name) { return CreateRocketSprite(source, name); }
            public SpeculativeRigidbody CreateHitbox(GameObject template, tk2dSprite sprite, AIActor actor)
            {
                return CreateReplicaBodyHitbox(template, sprite, actor);
            }
        }

        private void TickReplicaBodyParts()
        {
            if (!IsClient) return;
            ReplicaPartsOrchestrator.TickReplicaBodyParts(replicaBodyFrames, enemyStates, new ReplicaPartsNative(this));
        }

        private static SpeculativeRigidbody CreateReplicaBodyHitbox(GameObject template,
            tk2dSprite sprite, AIActor actor)
        {
            SpeculativeRigidbody source = template.GetComponent<SpeculativeRigidbody>();
            if (source == null || source.PixelColliders == null) return null;
            List<PixelCollider> colliders = new List<PixelCollider>();
            foreach (PixelCollider original in source.PixelColliders)
            {
                if (original.CollisionLayer != CollisionLayer.EnemyHitBox) continue;
                colliders.Add(new PixelCollider {
                    Enabled = original.Enabled,
                    CollisionLayer = original.CollisionLayer,
                    IsTrigger = original.IsTrigger,
                    ColliderGenerationMode = original.ColliderGenerationMode,
                    BagleUseFirstFrameOnly = original.BagleUseFirstFrameOnly,
                    SpecifyBagelFrame = original.SpecifyBagelFrame,
                    BagelColliderNumber = original.BagelColliderNumber,
                    ManualOffsetX = original.ManualOffsetX, ManualOffsetY = original.ManualOffsetY,
                    ManualWidth = original.ManualWidth, ManualHeight = original.ManualHeight,
                    ManualDiameter = original.ManualDiameter,
                    ManualLeftX = original.ManualLeftX, ManualLeftY = original.ManualLeftY,
                    ManualRightX = original.ManualRightX, ManualRightY = original.ManualRightY,
                    Sprite = sprite
                });
            }
            if (colliders.Count == 0) return null;
            SpeculativeRigidbody body = sprite.gameObject.AddComponent<SpeculativeRigidbody>();
            body.PixelColliders = colliders;
            body.TK2DSprite = sprite;
            body.healthHaver = actor.healthHaver;
            body.aiActor = actor;
            body.gameActor = actor;
            body.CollideWithTileMap = false;
            body.CollideWithOthers = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.SyncReplicaContactGateForBody(body);
            else body.AddCollisionLayerIgnoreOverride(ReplicaPlayerBodyIgnoreMask);
            body.CanPush = body.CanBePushed = body.CanCarry = body.CanBeCarried = false;
            body.UpdateCollidersOnRotation = source.UpdateCollidersOnRotation;
            body.UpdateCollidersOnScale = source.UpdateCollidersOnScale;
            return body;
        }

        private void DropReplicaBodyPartsFor(AIActor actor)
        {
            if (actor == null) return;
            foreach (KeyValuePair<int, EnemyState> pair in enemyStates)
                if (pair.Value.actor == actor)
                {
                    DropReplicaBodyParts(pair.Key);
                    break;
                }
        }

        private void DropReplicaBodyParts(int id)
        {
            ReplicaPartsOrchestrator.DropReplicaBodyParts(replicaBodyFrames, id);
        }

        private void DropAllReplicaBodyParts()
        {
            ReplicaPartsOrchestrator.ClearFrames(replicaBodyFrames);
            bossPartsSequence = 0;
            bossReplicaPartCadence.Reset();
        }

        // Keep the original diagnostic fields on the plugin: the Twins receipt reads
        // the counters by name. Replay objects are per plugin and per enemy ID.
        private static readonly System.Reflection.FieldInfo BroEnrageActiveField = HarmonyLib.AccessTools.Field(
            typeof(BroController), "m_isEnraged");
        private static readonly System.Reflection.FieldInfo BroOverheadInstanceField = HarmonyLib.AccessTools.Field(
            typeof(BroController), "m_overheadVfxInstance");
        private static readonly System.Reflection.FieldInfo BroOverheadTimerField = HarmonyLib.AccessTools.Field(
            typeof(BroController), "m_overheadVfxTimer");

        private readonly Dictionary<int, BroEnrageVisualReplay.ActorState> bossActorVisuals =
            new Dictionary<int, BroEnrageVisualReplay.ActorState>();
        private long bossActorVisualSent, bossActorVisualReceived;
        internal long bossActorVisualBodySpawned, bossActorVisualOverheadSpawned, bossActorVisualDropped;

        private void TickBossActorVisuals(float dt)
        {
            if (IsClient) { TickClientBossActorVisuals(); return; }
            if (!HasLiveBosses) return;
            foreach (KeyValuePair<int, EnemyState> pair in hostBossCandidates)
            {
                AIActor actor = pair.Value == null ? null : pair.Value.actor;
                if (actor == null) continue;
                BroEnrageVisualReplay.ActorState state = BroEnrageVisualReplay.GetOrCreate(bossActorVisuals, pair.Key);
                byte[] packet = BroEnrageVisualReplay.Capture(state, pair.Key, actor, ProtocolRevision);
                if (packet == null) continue;
                bool active = state.active;
                if (BroadcastWorldPacket(packet)) bossActorVisualSent++;
                if (active) LogBoth("BOSS-ACTOR-VISUAL tx id=" + pair.Key + " seq=" + state.sequence
                    + " sent=" + bossActorVisualSent);
            }
        }

        private void HandleBossActorVisual(byte[] data)
        {
            if (!IsClient || !BossActorVisualWire.Valid(data, ProtocolRevision)) return;
            int id = BossActorVisualWire.ReadId(data);
            if (IsEnemyTombstoned(id)) return;
            uint sequence = BossActorVisualWire.ReadSequence(data);
            BroEnrageVisualReplay.ActorState state = BroEnrageVisualReplay.GetOrCreate(bossActorVisuals, id);
            if (!BroEnrageVisualReplay.Accept(state, sequence, data)) return;
            bossActorVisualReceived++;
            if (state.active) LogBoth("BOSS-ACTOR-VISUAL rx id=" + id + " seq=" + sequence
                + " received=" + bossActorVisualReceived);
            if (!state.active) BroEnrageVisualReplay.DropObjects(state);
        }

        private void TickClientBossActorVisuals()
        {
            List<int> stale = null;
            foreach (KeyValuePair<int, BroEnrageVisualReplay.ActorState> pair in bossActorVisuals)
            {
                int id = pair.Key;
                BroEnrageVisualReplay.ActorState state = pair.Value;
                bool updateOverhead = BroEnrageVisualReplay.AdvanceFace(state);
                EnemyState enemy;
                if (!state.active || !enemyStates.TryGetValue(id, out enemy)
                    || enemy == null || enemy.actor == null)
                {
                    if (BroEnrageVisualReplay.ReleaseMissingOrInactive(state) && !enemyStates.ContainsKey(id))
                    {
                        if (stale == null) stale = new List<int>();
                        stale.Add(id);
                    }
                    continue;
                }
                BroEnrageVisualReplay.Apply(state, id, enemy.actor, updateOverhead, this,
                    ref bossActorVisualBodySpawned, ref bossActorVisualOverheadSpawned);
            }
            if (stale != null) for (int i = 0; i < stale.Count; i++) bossActorVisuals.Remove(stale[i]);
        }

        private void DropBossActorVisual(int id)
        {
            BroEnrageVisualReplay.Drop(bossActorVisuals, id, ref bossActorVisualDropped);
        }

        private void ClearBossActorVisuals()
        {
            BroEnrageVisualReplay.Clear(bossActorVisuals);
        }
    }
}
