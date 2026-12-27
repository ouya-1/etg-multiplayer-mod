using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // #1459: Host capture and client presentation replay for AIActor.Transmogrify(AIActor, GameObject).
    // Host hooks the native entry directly so all five callers (BulletStatusEffectItem, ChaosBulletsItem,
    // DevolverModifier, Projectile random guid, TargetedAttackPlayerItem null VFX) emit the actual
    // host-selected result once. Clients replay poof (when present), audio, replica swap + IsTransmogrified,
    // and existing silent retirement without invoking native Spawn or EraseFromExistence.
    public partial class EtgMultiplayerPlugin
    {
        public struct EnemyTransmogrifyCapture
        {
            public bool active;
            public int oldWireId;
            public bool wasErasedBefore;
            public bool wasDeadBefore;
            public int prevSpawnedWireId;
            public string prevSpawnedGuid;
            public string newGuid;
            public string prefabName;
            public string vfxName;
            public float posX;
            public float posY;
        }

        [ThreadStatic] private static int transmogrifyCaptureDepth;
        [ThreadStatic] private static int transmogrifySpawnedWireId;
        [ThreadStatic] private static string transmogrifySpawnedGuid;

        private readonly EnemyTransmogrifyTracker enemyTransmogrifyTracker = new EnemyTransmogrifyTracker();
        private readonly HashSet<int> pendingTransmogrifiedIds = new HashSet<int>();
        private ClientTransmogrifyView clientTransmogrifyView;
        private readonly GlitchBeholsterVisuals glitchBeholsterVisuals = new GlitchBeholsterVisuals();

        private void RestoreReplicaGlitchBeholsterVisuals(EnemyState state)
        {
            if (!IsClient) return;
            if (state == null || state.actor == null) return;
            glitchBeholsterVisuals.Restore(state.actor, new GlitchBeholsterReplica(this, state));
        }

        // This value stays on the call stack; no per-body delegate or boxed view.
        private struct GlitchBeholsterReplica : GlitchBeholsterVisuals.IReplica
        {
            private readonly EtgMultiplayerPlugin plugin;
            private readonly EnemyState state;
            internal GlitchBeholsterReplica(EtgMultiplayerPlugin plugin, EnemyState state)
            {
                this.plugin = plugin;
                this.state = state;
            }
            public bool IsClient { get { return plugin.IsClient; } }
            public ushort WireId { get { return state.wireId; } }
            public string Guid { get { return state.guid; } }
            public void LogBoth(string message) { plugin.LogBoth(message); }
        }

        private void InstallEnemyTransmogrifyHooks(Harmony harmony)
        {
            MethodInfo method = AccessTools.Method(typeof(AIActor), "Transmogrify",
                new Type[] { typeof(AIActor), typeof(GameObject) });
            if (method == null)
                throw new MissingMemberException("AIActor.Transmogrify(AIActor, GameObject)");
            harmony.Patch(method,
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EnemyTransmogrifyPrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EnemyTransmogrifyPostfix"),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EnemyTransmogrifyFinalizer"));
            LogBoth("Enemy transmogrify hook installed.");
        }

        public static bool EnemyTransmogrifyPrefix(AIActor __instance, AIActor EnemyPrefab,
            GameObject EffectVFX, ref EnemyTransmogrifyCapture __state)
        {
            if (IsNetworkEnemyReplica(__instance)) return false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted
                || __instance == null || EnemyPrefab == null)
                return true;

            int oldWireId = plugin.EnemyIdForActor(__instance);
            if (oldWireId < 0) return true;

            Vector2 center = __instance.specRigidbody != null
                ? __instance.CenterPosition
                : (Vector2)__instance.transform.position;
            __state.active = true;
            __state.oldWireId = oldWireId;
            __state.wasErasedBefore = plugin.erasedEntities.ContainsKey(oldWireId);
            __state.wasDeadBefore = __instance.healthHaver != null && __instance.healthHaver.IsDead;
            __state.prevSpawnedWireId = transmogrifySpawnedWireId;
            __state.prevSpawnedGuid = transmogrifySpawnedGuid;
            __state.newGuid = EnemyResourceIdentity(EnemyPrefab);
            __state.prefabName = EnemyPrefab.name;
            __state.vfxName = ResolveTransmogrifyVfxWireToken(EffectVFX);
            __state.posX = center.x;
            __state.posY = center.y;

            transmogrifyCaptureDepth++;
            transmogrifySpawnedWireId = -1;
            transmogrifySpawnedGuid = null;
            return true;
        }

        private static void NoteTransmogrifySpawnedEnemy(int wireId, string guid)
        {
            if (transmogrifyCaptureDepth > 0 && transmogrifySpawnedWireId < 0)
            {
                transmogrifySpawnedWireId = wireId;
                transmogrifySpawnedGuid = guid;
            }
        }

        public static void EnemyTransmogrifyPostfix(AIActor __instance, EnemyTransmogrifyCapture __state)
        {
            if (!__state.active) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted) return;

            bool erasedNow = (!__state.wasErasedBefore && plugin.erasedEntities.ContainsKey(__state.oldWireId))
                || (!__state.wasDeadBefore && (__instance == null
                    || (__instance.healthHaver != null && __instance.healthHaver.IsDead)));
            if (!erasedNow) return;

            plugin.silentRetiredEnemyIds.Add(__state.oldWireId);
            plugin.erasedEntities.Remove(__state.oldWireId);
            plugin.finalizedHostDeaths.Remove(__state.oldWireId);

            string finalGuid = !string.IsNullOrEmpty(transmogrifySpawnedGuid)
                ? transmogrifySpawnedGuid
                : __state.newGuid;
            byte[] packet;
            if (plugin.enemyTransmogrifyTracker.TryBuildHostPacket(__state.oldWireId, transmogrifySpawnedWireId,
                finalGuid, __state.prefabName, __state.posX, __state.posY, __state.vfxName,
                ProtocolRevision, out packet))
            {
                plugin.BroadcastWorldPacket(packet);
            }
        }

        public static Exception EnemyTransmogrifyFinalizer(EnemyTransmogrifyCapture __state, Exception __exception)
        {
            if (__state.active)
            {
                if (transmogrifyCaptureDepth > 0) transmogrifyCaptureDepth--;
                transmogrifySpawnedWireId = __state.prevSpawnedWireId;
                transmogrifySpawnedGuid = __state.prevSpawnedGuid;
            }
            return __exception;
        }

        private void HandleEnemyTransmogrify(byte[] data)
        {
            EnemyTransmogrifyFrame frame;
            if (!EnemyTransmogrifyWire.TryRead(data, ProtocolRevision, out frame)) return;
            if ((data[EnemyTransmogrifyWire.FlagsOffset] & EnemyTransmogrifyWire.FlagRegisteredVfx) != 0)
            {
                Peer host;
                if (!peers.TryGetValue(manualPeer, out host) || !host.stablePoof) frame.HasVfx = false;
            }
            if (clientTransmogrifyView == null) clientTransmogrifyView = new ClientTransmogrifyView(this);
            enemyTransmogrifyTracker.ApplyClientFrame(frame, clientTransmogrifyView);
        }

        private void ClearEnemyTransmogrify()
        {
            enemyTransmogrifyTracker.Reset();
            pendingTransmogrifiedIds.Clear();
        }

        private static string ResolveTransmogrifyVfxWireToken(GameObject effectVfx)
        {
            if (effectVfx == null) return null;
            if (effectVfx == ResourceCache.Acquire("Global VFX/" + EnemyTransmogrifyWire.StockPoof))
                return EnemyTransmogrifyWire.StockPoof;
            string assetKey;
            if (!CompatApi.TryGetVisualAssetKey(effectVfx, out assetKey)) return null;
            if (assetKey.Length <= EnemyTransmogrifyWire.MaxVfxLength) return assetKey;
            // Keep the original 96-byte field. '#' cannot begin a registered key.
            return "#" + CompatVisualAssetRegistry.ComputeDigest(assetKey).ToString("X16");
        }

        private static GameObject ResolveTransmogrifyVfxPrefab(string vfxName)
        {
            if (string.IsNullOrEmpty(vfxName)) return null;
            if (vfxName == EnemyTransmogrifyWire.StockPoof)
                return ResourceCache.Acquire("Global VFX/" + EnemyTransmogrifyWire.StockPoof) as GameObject;
            GameObject registered;
            if (vfxName.Length == 17 && vfxName[0] == '#')
            {
                ulong digest;
                return ulong.TryParse(vfxName.Substring(1), System.Globalization.NumberStyles.AllowHexSpecifier,
                    System.Globalization.CultureInfo.InvariantCulture, out digest)
                    && CompatApi.TryResolveVisualAssetDigest(digest, out registered) ? registered : null;
            }
            return CompatApi.TryResolveVisualAsset(vfxName, out registered) ? registered : null;
        }

        private GameObject InstantiateTransmogrifyReplicaObject(int id, AIActor prefab, Vector3 position)
        {
            enemyReplicaAdmission.BeginDummySpawn();
            GameObject go = null;
            try
            {
                go = UnityEngine.Object.Instantiate(prefab.gameObject);
                if (go != null)
                {
                    go.AddComponent<NetworkEnemyReplica>();
                    if (!go.activeSelf) go.SetActive(true);
                }
            }
            finally { enemyReplicaAdmission.EndDummySpawn(); }
            if (go == null) return null;

            go.name = "EtgmEnemy_" + id;
            go.transform.position = position;
            MonoBehaviour[] comps = go.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < comps.Length; i++)
            {
                MonoBehaviour mb = comps[i];
                if (replicaStrictOff) { mb.enabled = false; continue; }
                if (mb is tk2dBaseSprite || mb is PlayParticleSystemDuringBossIntro
                    || mb is AdditionalBraveLight || mb is tk2dSpriteAttachPoint
                    || mb is PowderSkullParticleController) continue;
                mb.enabled = false;
            }
            Collider[] cols = go.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++) cols[i].enabled = false;
            return go;
        }

        private void SwapOrMaterializeTransmogrifiedReplica(int newEntityId, string newGuid, Vector3 position)
        {
            if (newEntityId < 0 || IsEnemyTombstoned(newEntityId)) return;
            AIActor prefab = ResolveEnemyResourcePrefab(newGuid);
            if (prefab == null) return;
            if (prefab is AIActorDummy)
            {
                GameObject realPrefabObject = (prefab as AIActorDummy).realPrefab;
                AIActor realActor = realPrefabObject != null ? realPrefabObject.GetComponent<AIActor>() : null;
                if (realActor == null && realPrefabObject != null)
                    realActor = realPrefabObject.GetComponentInChildren<AIActor>(true);
                if (realActor != null) prefab = realActor;
            }

            EnemyState existing;
            if (enemyStates.TryGetValue(newEntityId, out existing) && existing != null && existing.actor != null)
            {
                if (string.Equals(existing.guid, newGuid, StringComparison.Ordinal))
                {
                    existing.actor.IsTransmogrified = true;
                    return;
                }
                if (!CanCreateEnemyDummies())
                {
                    pendingTransmogrifiedIds.Add(newEntityId);
                    return;
                }
                GameObject oldObject = existing.actor.gameObject;
                GameObject swapped = InstantiateTransmogrifyReplicaObject(newEntityId, prefab, position);
                if (swapped == null) return;
                AIActor swappedActor = swapped.GetComponent<AIActor>();
                if (swappedActor == null) swappedActor = swapped.GetComponentInChildren<AIActor>(true);
                if (swappedActor == null)
                {
                    UnityEngine.Object.Destroy(swapped);
                    return;
                }
                if (swappedActor.forceUsesTrimmedBounds && swappedActor.sprite != null)
                    swappedActor.sprite.depthUsesTrimmedBounds = true;
                swappedActor.IsTransmogrified = true;
                existing.replica = swapped.GetComponent<NetworkEnemyReplica>();
                RebindEnemyActor(existing, swappedActor);
                existing.guid = newGuid;
                existing.bodyHeight = swappedActor.sprite != null ? swappedActor.sprite.HeightOffGround : 0f;
                ConfigureEnemyHitCollider(existing);
                RestoreReplicaNativeVisuals(existing);
                RestoreReplicaGlitchBeholsterVisuals(existing);
                ScheduleReplicaBodyParts(swappedActor);
                if (oldObject != null)
                {
                    DropReplicaBodyPartsFor(oldObject.GetComponent<AIActor>());
                    if (!SpawnManager.Despawn(oldObject)) UnityEngine.Object.Destroy(oldObject);
                }
                return;
            }

            // A queued birth owns the new ID's position sequence and its creation budget.
            if (pendingEnemySpawns.ContainsKey(newEntityId) || !CanCreateEnemyDummies())
            {
                pendingTransmogrifiedIds.Add(newEntityId);
                return;
            }
            GameObject go = InstantiateTransmogrifyReplicaObject(newEntityId, prefab, position);
            if (go == null) return;
            AIActor actor = go.GetComponent<AIActor>();
            if (actor == null) actor = go.GetComponentInChildren<AIActor>(true);
            if (actor == null)
            {
                UnityEngine.Object.Destroy(go);
                return;
            }
            if (actor.forceUsesTrimmedBounds && actor.sprite != null)
                actor.sprite.depthUsesTrimmedBounds = true;
            actor.IsTransmogrified = true;

            EnemyState st = new EnemyState();
            st.replica = go.GetComponent<NetworkEnemyReplica>();
            st.actor = actor;
            st.bodyHeight = actor.sprite != null ? actor.sprite.HeightOffGround : 0f;
            st.guid = newGuid;
            st.floor = myFloor;
            st.wireId = (ushort)newEntityId;
            st.clientTerminal = pendingDeathDescriptors.ContainsKey(newEntityId);
            st.hittable = !st.clientTerminal && !sessionStarted;
            st.prev = st.net = position;
            st.createdAt = Time.unscaledTime;
            st.lastPoseAt = st.createdAt;
            st.visible = true;
            BindEnemyState(newEntityId, st);
            missingEnemyIds.Remove(newEntityId);
            ApplyPendingEnemyStatus(newEntityId, st.actor);
            EnemyFormWire.Record pendingForm;
            if (enemyFormState.Pending.TryTake(newEntityId, Time.unscaledTime, out pendingForm)) ApplyEnemyForm(st, pendingForm);
            ApplyPendingEnemyHealth(newEntityId, st.actor);
            ApplyPendingEnemyChildAnim(newEntityId, st.actor);
            ApplyPendingEnemyChildAnimation(newEntityId, st.actor);
            ApplyPendingLichCosmics();
            if (!ApplyPendingEnemyPoseAfterSpawn(newEntityId, st, go))
            {
                st.history.Add(position.x, position.y, st.createdAt, 0);
                ApplyEnemyVisibility(st);
            }
            ConfigureEnemyHitCollider(st);
            RestoreReplicaNativeVisuals(st);
            ApplyEnemyVisibility(st);
            RestoreReplicaGlitchBeholsterVisuals(st);
            ScheduleReplicaBodyParts(st.actor);
        }

        private void RetireTransmogrifiedReplica(int oldId)
        {
            EnemyState st;
            bool hadState = enemyStates.TryGetValue(oldId, out st);
            string spawnGuid = hadState && st != null ? st.guid : null;
            byte[] deferred;
            if (string.IsNullOrEmpty(spawnGuid) && (enemyDefinitionsById.TryGetValue(oldId, out deferred) || pendingEnemySpawns.TryGetValue(oldId, out deferred)))
                spawnGuid = EnemyGuidFromSpawnPacket(deferred);
            RememberDeadEnemyGuid(oldId, spawnGuid);
            pendingEnemySpawns.Remove(oldId);
            NoteClientRoomClearTerminal(oldId, true);
            DiscardPendingEnemyUpdates(oldId);
            missingEnemyIds.Remove(oldId);
            BuryEnemyId(oldId);
            DropEnemyFlash(oldId, hadState && st != null ? st.actor : null);
            DropEnemyStatusVfx(oldId);
            DropReplicaBodyParts(oldId);
            DropEnemyLaser(oldId);
            DropMeduziRoot(oldId);
            DropBossActorVisual(oldId);
            RestoreLichCosmic(oldId);
            DropMimicBeam(oldId);
            DropDaggerReticles(oldId);
            DropTreadnaughtPresentation(oldId);
            DropBeholsterCharge(oldId);
            SilentRetireCompanionReplica(oldId, st, hadState);
        }

        private sealed class ClientTransmogrifyView : IEnemyTransmogrifyClientView
        {
            private readonly EtgMultiplayerPlugin plugin;

            internal ClientTransmogrifyView(EtgMultiplayerPlugin owner)
            {
                plugin = owner;
            }

            public bool TryResolvePrefab(string guid, out string prefabName, out string actorName)
            {
                prefabName = null;
                actorName = null;
                AIActor prefab = ResolveEnemyResourcePrefab(guid);
                if (prefab == null) return false;
                prefabName = prefab.name;
                actorName = prefab.ActorName;
                return true;
            }

            public bool TryGetReplicaForm(int entityId, out bool isTransmogrified, out string actorName)
            {
                isTransmogrified = false;
                actorName = null;
                EnemyState st;
                if (!plugin.enemyStates.TryGetValue(entityId, out st) || st == null || st.actor == null)
                    return false;
                isTransmogrified = st.actor.IsTransmogrified;
                actorName = st.actor.ActorName;
                return true;
            }

            public void SpawnPoofVfx(string vfxName, float posX, float posY)
            {
                GameObject vfx = ResolveTransmogrifyVfxPrefab(vfxName);
                if (vfx != null) SpawnManager.SpawnVFX(vfx, new Vector3(posX, posY, 0f), Quaternion.identity);
            }

            public void PlayAudio(int entityId, string eventName)
            {
                GameObject emitter = null;
                EnemyState st;
                if (plugin.enemyStates.TryGetValue(entityId, out st) && st != null && st.actor != null)
                    emitter = st.actor.gameObject;
                if (emitter == null && GameManager.HasInstance && GameManager.Instance != null)
                    emitter = GameManager.Instance.gameObject;
                if (emitter != null) AkSoundEngine.PostEvent(eventName, emitter);
            }

            public void SwapReplicaResource(int oldEntityId, int newEntityId, string newGuid, float posX, float posY)
            {
                if (newEntityId >= 0)
                    plugin.SwapOrMaterializeTransmogrifiedReplica(newEntityId, newGuid, new Vector3(posX, posY, 0f));
            }

            public void RetireOldReplica(int oldEntityId)
            {
                plugin.RetireTransmogrifiedReplica(oldEntityId);
            }
        }
    }
}
