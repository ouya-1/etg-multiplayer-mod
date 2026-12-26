using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {

        private static string ReloadSceneCaseFor(int gunId)
        {
            switch (gunId)
            {
                case 196: return "reload-fossil";
                case 550: return "reload-shovel";
                case 149: case 380: case 702: case 737: return "reload-object";
                default: return "reload-unknown";
            }
        }

        private static void CaptureReloadSceneDoSpawn(SpawnObjectOnReloadPressed __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            try
            {
                plugin.QueueReloadSceneEvent(__instance.GetComponent<Gun>(), ReloadSceneSpawnPending,
                    "spawn-on-reload");
            }
            catch (Exception e)
            {
                plugin.weaponsState.reloadSceneDropped++;
                if (plugin.weaponsState.reloadSceneLogs++ < ReloadSceneLogLimit)
                    plugin.LogBoth("RELOADSCENE capture-failed kind=spawn-on-reload error=" + e.Message);
            }
        }

        private static void CaptureReloadSceneDig(ShovelGunModifier __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            try
            {
                plugin.QueueReloadSceneEvent(__instance.GetComponent<Gun>(), ReloadSceneDigPending,
                    "shovel-dig");
            }
            catch (Exception e)
            {
                plugin.weaponsState.reloadSceneDropped++;
                if (plugin.weaponsState.reloadSceneLogs++ < ReloadSceneLogLimit)
                    plugin.LogBoth("RELOADSCENE capture-failed kind=shovel-dig error=" + e.Message);
            }
        }

        private void QueueReloadSceneEvent(Gun gun, byte pendingBit, string kind)
        {
            if (!sessionStarted || gun == null) return;
            GameManager gm = GameManager.Instance;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            if (player == null) return;
            if (!object.ReferenceEquals(gun, player.CurrentGun))
            {
                // RF-8(ii): the footer's primary block is the only place the event bits ride;
                // a secondary hand's reload scene is not covered by this ticket.
                if (object.ReferenceEquals(gun, player.CurrentSecondaryGun)) weaponsState.reloadSceneDropped++;
                return;
            }
            if (!gun.IsReloading) weaponsState.operationReplay.AdvancePrimary();
            if (weaponsState.operationReplay.ReplacesPending(gun))
            {
                // The previous pending event belongs to a gun that is no longer in hand; the
                // footer cannot name it, so it is dropped instead of drawn on the wrong gun.
                weaponsState.reloadScenePendingDropped++;
                weaponsState.operationReplay.ClearPendingReload();
            }
            if (weaponsState.operationReplay.CaptureReload(gun, pendingBit))
                weaponsState.reloadSceneCaptured++;
            else
                weaponsState.reloadSceneCoalesced++;
            // RF-6: both ends stamp the same machine clock so the fixture can join the source
            // capture and the receiver spawn by utcTicks.
            if (weaponsState.reloadSceneLogs++ < ReloadSceneLogLimit)
                LogBoth("RELOADSCENE side=sender utcTicks=" + DateTime.UtcNow.Ticks
                    + " t=" + Time.unscaledTime.ToString("F3", CultureInfo.InvariantCulture)
                    + " case=" + ReloadSceneCaseFor(gun.PickupObjectId)
                    + " gun=" + gun.PickupObjectId + " kind=" + kind
                    + " reloading=" + gun.IsReloading + " anchor=native opId=" + weaponsState.operationReplay.PrimaryId
                    + " pending=" + weaponsState.operationReplay.PendingBits);
        }

        // ---- #228 reload-scene replay ------------------------------------------------------
        //
        // The receiver only rebuilds the presentation object from its own template gun:
        //   bit6 spawn-on-reload -> SpawnObjectOnReloadPressed.SpawnObject (+DelayTime)
        //   bit7 shovel-dig      -> ShovelGunModifier.HoleVFX (+0.75s, barrel + (0,-1.125))
        //   reload op edge       -> Gun.ObjectToInstantiateOnReload (Amp replaced / Shield kept)
        // It never reruns a controller, never creates a reward and never recreates a Projectile:
        // the Projectile branch is only counted as a handoff to the projectile channel (#23).
        // RF-3(i): the spawn-on-reload bit (6) and the shovel-dig bit (7) are independent and
        // may coexist on one sample (550 bound-synergy shield + dig); there is no "both bits =
        // anomaly / only bit6" rule any more.

        private struct ReloadSceneSnapshot
        {
            public bool valid;
            public bool mirrored;
            public Vector3 localPosition;
            public Quaternion localRotation;
            public Vector3 localScale;
            public Vector3 ghostRelative;
            public Vector3 position;
            public Quaternion rotation;
            public Vector3 scale;
        }

        internal sealed class RemoteReloadSceneEntry
        {
            public int slot;
            public bool placed;               // Amp/Shield copy (kept across a gun switch)
            public bool shield;               // BreakableShieldController copy: kept while alive
            public float shieldDuration;
            public bool pooled;               // spawned through SpawnManager (despawn, not destroy)
            public GameObject holder;
            public GameObject prefab;
            public GameObject ghost;
            public ushort gunId;
            public Guid wireSession;
            public uint epoch;
            public uint originBinding;
            public int floor;
            public string introClip;
            public string idleClip;
        }

        private static Vector3 ReloadSceneQuantize(Vector3 value, float grid)
        {
            if (grid <= 0f) return value;
            return new Vector3(Mathf.Round(value.x / grid) * grid, Mathf.Round(value.y / grid) * grid,
                Mathf.Round(value.z / grid) * grid);
        }

        private bool ReloadSceneEventFresh(ref uint? lastPoseSequence, uint poseSequence)
        {
            if (!WeaponRefactorRules.TryRecordReloadSceneSequence(ref lastPoseSequence, poseSequence))
            {
                weaponsState.reloadSceneDedup++;
                return false;
            }
            return true;
        }

        private void ReplayRemoteReloadScene(Peer peer, RemoteGunVfxLease lease, int slot,
            RemoteGunVisual visual, byte flags)
        {
            if (peer == null || lease == null || visual.go == null) return;
            // RF-2: the receiver decodes exactly where the sender may encode -- a non-fire phase
            // sample that did not capture a fire pool call.  A fire sample keeps bit6/7 as the
            // #217 shot count and is never read as an event here.
            if (peer.remotePhase != PhaseFire && (flags & FlagFireCaptured) == 0)
            {
                if ((flags & (1 << GunVfxReloadSceneSpawnOnReload)) != 0)
                    ReplayRemoteReloadSceneSpawn(peer, lease, slot, visual);
                if (peer.remoteGunId != LifeOrbGunId && (flags & (1 << GunVfxReloadSceneShovelDig)) != 0)
                    ReplayRemoteReloadSceneDig(peer, lease, slot, visual);
            }
            // Gun.CreateAmp runs at the reload start: its own operation edge (independent of the
            // VFXPool replay above, which is a no-op for these guns) rebuilds the template's
            // ObjectToInstantiateOnReload.
            if (peer.remotePhase == PhaseReload && peer.remoteOperationId != 0
                && peer.remoteOperationId != lease.lastReloadScenePlacedOperationId)
            {
                lease.lastReloadScenePlacedOperationId = peer.remoteOperationId;
                ReplayRemoteReloadScenePlacedObject(peer, slot, visual);
            }
        }

        private void ReplayRemoteReloadSceneSpawn(Peer peer, RemoteGunVfxLease lease, int slot,
            RemoteGunVisual visual)
        {
            if (!ReloadSceneEventFresh(ref lease.lastReloadSceneSpawnPoseSequence,
                peer.poseGate.Watermark.PoseSeq)) return;
            weaponsState.reloadSceneRecv++;
            Gun template = GunTemplateFor(peer);
            SpawnObjectOnReloadPressed trigger = template != null
                ? template.GetComponent<SpawnObjectOnReloadPressed>() : null;
            if (trigger == null || trigger.SpawnObject == null)
            {
                weaponsState.reloadSceneNoRef++;
                LogReloadScene("receiver", slot, template != null ? template.PickupObjectId : 0,
                    "spawn-on-reload", "none", null);
                return;
            }
            GameObject prefab = trigger.SpawnObject;
            int gunId = template.PickupObjectId;
            if (prefab.GetComponent<Projectile>() != null)
            {
                // Native branch: Object.Instantiate on a Projectile prefab.  Everything after the
                // shot boundary belongs to the projectile channel (#23); this ticket only records
                // the handoff and never duplicates the projectile on the receiver.
                weaponsState.reloadSceneHandoff++;
                LogReloadScene("receiver", slot, gunId, "spawn-on-reload", "handoff", prefab);
                return;
            }
            if (trigger.tossForce > 0f)
            {
                // Debris/toss branch (not bound on the three ticket guns): no visual replay.
                weaponsState.reloadSceneDropped++;
                LogReloadScene("receiver", slot, gunId, "spawn-on-reload", "unsupported-toss", prefab);
                return;
            }
            ReloadSceneSnapshot snapshot = CaptureReloadSceneSnapshot(lease, template, visual);
            if (!snapshot.valid)
            {
                weaponsState.reloadSceneNoRef++;
                LogReloadScene("receiver", slot, gunId, "spawn-on-reload", "no-anchor", prefab);
                return;
            }
            StartCoroutine(ReplayRemoteReloadSceneSpawnRoutine(slot, (ushort)gunId, prefab, snapshot,
                visual.body, trigger.DelayTime, trigger.preventRotation));
            LogReloadScene("receiver", slot, gunId, "spawn-on-reload", "scheduled", prefab);
        }

        private void ReplayRemoteReloadSceneDig(Peer peer, RemoteGunVfxLease lease, int slot,
            RemoteGunVisual visual)
        {
            if (!ReloadSceneEventFresh(ref lease.lastReloadSceneDigPoseSequence,
                peer.poseGate.Watermark.PoseSeq)) return;
            weaponsState.reloadSceneRecv++;
            Gun template = GunTemplateFor(peer);
            ShovelGunModifier dig = template != null ? template.GetComponent<ShovelGunModifier>() : null;
            if (dig == null || dig.HoleVFX == null)
            {
                weaponsState.reloadSceneNoRef++;
                LogReloadScene("receiver", slot, template != null ? template.PickupObjectId : 0,
                    "shovel-dig", "none", null);
                return;
            }
            ReloadSceneSnapshot snapshot = CaptureReloadSceneSnapshot(lease, template, visual);
            StartCoroutine(ReplayRemoteReloadSceneDigRoutine(slot, (ushort)template.PickupObjectId,
                dig.HoleVFX, snapshot, visual.body));
            LogReloadScene("receiver", slot, template.PickupObjectId, "shovel-dig", "scheduled",
                dig.HoleVFX);
        }

        private ReloadSceneSnapshot CaptureReloadSceneSnapshot(RemoteGunVfxLease lease, Gun template,
            RemoteGunVisual visual)
        {
            ReloadSceneSnapshot snapshot = new ReloadSceneSnapshot();
            if (lease == null || lease.go == null || template == null || template.barrelOffset == null)
                return snapshot;
            Transform anchor = RemoteReloadSceneBarrelAnchor(lease, template.barrelOffset,
                visual.mirrored);
            if (anchor == null) return snapshot;
            snapshot.valid = true;
            snapshot.mirrored = visual.mirrored;
            snapshot.localPosition = anchor.localPosition;
            snapshot.localRotation = anchor.localRotation;
            snapshot.localScale = anchor.localScale;
            snapshot.position = anchor.position;
            snapshot.rotation = anchor.rotation;
            snapshot.scale = anchor.lossyScale;
            if (visual.body != null)
                snapshot.ghostRelative = snapshot.position - visual.body.transform.position;
            return snapshot;
        }

        private Transform RemoteReloadSceneBarrelAnchor(RemoteGunVfxLease lease, Transform templateAnchor,
            bool mirrored)
        {
            if (lease == null || lease.go == null || templateAnchor == null) return null;
            Transform anchor = lease.barrelAnchor;
            if (anchor == null)
            {
                GameObject go = new GameObject("EtgmRemoteGunReloadSceneBarrel");
                anchor = go.transform;
                anchor.parent = lease.go.transform;
                lease.barrelAnchor = anchor;
            }
            Vector3 local = templateAnchor.localPosition;
            if (mirrored) local.y = 0f - local.y;   // same mirroring口径 as the #217 muzzle anchor
            anchor.localPosition = local;
            anchor.localRotation = templateAnchor.localRotation;
            anchor.localScale = templateAnchor.localScale;
            return anchor;
        }

        private bool ResolveReloadSceneAnchor(int slot, ushort gunId, ReloadSceneSnapshot snapshot,
            GameObject ghost, out Vector3 position, out Quaternion rotation, out Vector3 scale,
            out string anchorKind)
        {
            position = snapshot.position;
            rotation = snapshot.rotation;
            scale = snapshot.scale;
            anchorKind = "none";
            // Addendum (b) tier 1: the same gun's visual/lease is still there -> live barrel
            // anchor (exact, follows the moving ghost).
            RemoteGunVisual liveVisual;
            RemoteGunVfxLease liveLease;
            if (weaponsState.remoteGunVisuals.TryGetValue(slot, out liveVisual) && liveVisual.go != null
                && liveVisual.gunId == gunId
                && weaponsState.remoteGunVfxLeases.TryGetValue(slot, out liveLease) && liveLease != null
                && liveLease.go != null && object.ReferenceEquals(liveLease.go, liveVisual.go)
                && liveLease.barrelAnchor != null)
            {
                Transform anchor = liveLease.barrelAnchor;
                anchor.localPosition = snapshot.localPosition;
                anchor.localRotation = snapshot.localRotation;
                anchor.localScale = snapshot.localScale;
                position = anchor.position;
                rotation = anchor.rotation;
                scale = anchor.lossyScale;
                anchorKind = "live";
                return true;
            }
            // Tier 2: gun switched away (196 reload-interrupt): the event-time ghost-relative
            // barrel offset + the current ghost position.  Movement during the delay is the
            // documented UNCOVERED tolerance (transport delay + 1 sample).
            if (snapshot.valid && ghost != null)
            {
                position = ghost.transform.position + snapshot.ghostRelative;
                rotation = snapshot.rotation;
                scale = snapshot.scale;
                anchorKind = "snapshot-ghost";
                return true;
            }
            // Tier 3: no live anchor and no ghost -> counted miss, nothing fabricated.
            if (snapshot.valid)
            {
                anchorKind = "snapshot-world";
                return true;
            }
            return false;
        }

        private void ReplayRemoteReloadScenePlacedObject(Peer peer, int slot, RemoteGunVisual visual)
        {
            Gun template = GunTemplateFor(peer);
            if (template == null) { weaponsState.reloadSceneNoRef++; return; }
            GameObject prefab = template.ObjectToInstantiateOnReload;
            if (prefab == null) return;
            // Native CreateAmp (:3714-3743): a live BreakableShieldController copy is kept, a
            // ShootProjectileOnGunfireDoer copy is deactivated and rebuilt on every reload.
            BreakableShieldController shieldTemplate = prefab.GetComponent<BreakableShieldController>();
            bool shield = shieldTemplate != null;
            if (shield && FindRemoteReloadScenePlaced(slot, template.PickupObjectId, true) != null)
            {
                weaponsState.reloadSceneKept++;
                LogReloadScene("receiver", slot, template.PickupObjectId, "placed-object", "kept", prefab);
                return;
            }
            RemoteReloadSceneEntry previous = FindRemoteReloadScenePlaced(slot,
                template.PickupObjectId, false);
            if (previous != null)
            {
                RetireRemoteReloadSceneEntry(slot, previous);
                weaponsState.reloadSceneReplaced++;
            }
            GameObject ghost = visual.body;
            Vector3 position = ReloadScenePlacedPosition(slot, ghost, shield);
            string introClip;
            string idleClip;
            GameObject holder = null;
            try
            {
                holder = CreateRemoteReloadSceneClone(prefab, position, shieldTemplate,
                    out introClip, out idleClip);
            }
            catch (Exception e)
            {
                weaponsState.reloadSceneDropped++;
                if (weaponsState.reloadSceneLogs++ < ReloadSceneLogLimit)
                    LogBoth("RELOADSCENE clone-failed gun=" + template.PickupObjectId
                        + " error=" + e.Message);
                return;
            }
            if (holder == null) { weaponsState.reloadSceneDropped++; return; }
            RemoteReloadSceneEntry entry = new RemoteReloadSceneEntry();
            entry.slot = slot;
            entry.placed = true;
            entry.shield = shield;
            if (shield) entry.shieldDuration = shieldTemplate.maxDuration;
            entry.pooled = false;
            entry.holder = holder;
            entry.prefab = prefab;
            entry.ghost = ghost;
            entry.gunId = (ushort)template.PickupObjectId;
            entry.wireSession = wireSessionId;
            entry.epoch = sessionEpoch;
            entry.floor = IsClient ? myFloor : hostFloorCounter;
            Peer placedOwner = WeaponOwnerForSlot(slot);
            entry.originBinding = placedOwner != null ? placedOwner.originBinding : 0u;
            entry.introClip = introClip;
            entry.idleClip = idleClip;
            TrackRemoteReloadScene(slot, entry);
            StartCoroutine(DriveRemoteReloadScenePlaced(entry));
            weaponsState.reloadSceneSpawned++;
            LogReloadScene("receiver", slot, template.PickupObjectId, "placed-object",
                shield ? "shield" : "amp", prefab);
        }

        private Vector3 ReloadScenePlacedPosition(int slot, GameObject ghost, bool shield)
        {
            Vector3 center = ReloadSceneGhostCenter(slot, ghost);
            if (shield)
            {
                // BreakableShieldController.Initialize moves the shield to the owner's center.
                return ReloadSceneQuantize(center, 0.0625f);
            }
            try
            {
                Dungeon dungeon = GameManager.Instance != null ? GameManager.Instance.Dungeon : null;
                if (dungeon != null)
                {
                    IntVector2 cell = new Vector2(center.x, center.y).ToIntVector2(
                        VectorConversions.Floor);
                    RoomHandler room = dungeon.GetRoomFromPosition(cell);
                    if (room != null)
                    {
                        // Native CreateAmp skill: CurrentRoom.GetBestRewardLocation(One,
                        // RewardLocationStyle.PlayerCenter, giveChestBuffer:false); the receiver
                        // has no PlayerController for the remote body, so the ghost center is the
                        // ideal point.  Position is a documented approximation (UNCOVERED).
                        IntVector2 reward = room.GetBestRewardLocation(IntVector2.One,
                            new Vector2(center.x, center.y), false);
                        return ReloadSceneQuantize(reward.ToVector3(), 0.0625f);
                    }
                }
            }
            catch (Exception) { }
            return ReloadSceneQuantize(center, 0.0625f);
        }

        private Vector3 ReloadSceneGhostCenter(int slot, GameObject ghost)
        {
            if (ghost == null) return Vector3.zero;
            try
            {
                tk2dBaseSprite body = BodySpriteFor(slot, ghost);
                if (body != null) return body.WorldCenter;
            }
            catch (Exception) { }
            return ghost.transform.position;
        }

        private IEnumerator ReplayRemoteReloadSceneSpawnRoutine(int slot, ushort gunId,
            GameObject prefab, ReloadSceneSnapshot snapshot, GameObject ghost, float delay,
            bool preventRotation)
        {
            uint startEpoch = sessionEpoch;
            Guid startWire = wireSessionId;
            int startFloor = IsClient ? myFloor : hostFloorCounter;
            Peer startOwner = WeaponOwnerForSlot(slot);
            uint startBinding = startOwner != null ? startOwner.originBinding : 0u;
            // R2/native timebase: decompiled/SpawnObjectOnReloadPressed.cs:100-108 counts the
            // delay with BraveTime.DeltaTime, so the receiver uses the same clock (slow-motion
            // aware) instead of unscaled time.
            float elapsed = 0f;
            float wait = Mathf.Max(0f, delay);
            while (elapsed < wait)
            {
                if (!ReloadSceneRoutineCurrent(startEpoch, startWire, startFloor, slot, startBinding))
                {
                    weaponsState.reloadSceneDropped++;
                    yield break;
                }
                elapsed += BraveTime.DeltaTime;
                yield return null;
            }
            if (!ReloadSceneRoutineCurrent(startEpoch, startWire, startFloor, slot, startBinding))
            {
                weaponsState.reloadSceneDropped++;
                yield break;
            }
            Vector3 position;
            Quaternion rotation;
            Vector3 scale;
            string anchorKind;
            if (!ResolveReloadSceneAnchor(slot, gunId, snapshot, ghost, out position, out rotation,
                out scale, out anchorKind))
            {
                weaponsState.reloadSceneDropped++;
                LogReloadScene("receiver", slot, gunId, "spawn-on-reload", "missing-anchor", prefab);
                yield break;
            }
            GameObject instance = null;
            try
            {
                // decompiled/SpawnObjectOnReloadPressed.cs:120-145 (tossForce==0 branch):
                // Instantiate at the barrel position, PlaceAtPositionByAnchor(MiddleCenter), then
                // the orphaned branch applies the barrel rotation/scale and re-applies the
                // position.  The native ghost-collision registration does not apply here (this
                // process has no collider for the remote body).
                instance = UnityEngine.Object.Instantiate(prefab, position, Quaternion.identity);
                tk2dBaseSprite sprite = instance.GetComponent<tk2dBaseSprite>();
                if (sprite != null)
                {
                    sprite.PlaceAtPositionByAnchor(position, tk2dBaseSprite.Anchor.MiddleCenter);
                    sprite.transform.position = ReloadSceneQuantize(sprite.transform.position, 0.0625f);
                }
                instance.transform.rotation = preventRotation ? Quaternion.identity : rotation;
                instance.transform.localScale = scale;
                instance.transform.position = position;
            }
            catch (Exception e)
            {
                weaponsState.reloadSceneDropped++;
                if (weaponsState.reloadSceneLogs++ < ReloadSceneLogLimit)
                    LogBoth("RELOADSCENE spawn-failed gun=" + gunId + " error=" + e.Message);
                if (instance != null) UnityEngine.Object.Destroy(instance);
                yield break;
            }
            weaponsState.reloadSceneSpawned++;
            RemoteReloadSceneEntry entry = new RemoteReloadSceneEntry();
            entry.slot = slot;
            entry.placed = false;
            entry.pooled = false;
            entry.holder = instance;
            entry.prefab = prefab;
            entry.ghost = ghost;
            entry.gunId = gunId;
            entry.wireSession = startWire;
            entry.epoch = startEpoch;
            entry.floor = startFloor;
            entry.originBinding = startOwner != null ? startOwner.originBinding : 0u;
            TrackRemoteReloadScene(slot, entry);
            LogReloadScene("receiver", slot, gunId, "spawn-on-reload", anchorKind, prefab);
            while (instance != null && instance.activeInHierarchy)
            {
                if (!ReloadSceneRoutineCurrent(startEpoch, startWire, startFloor, slot, startBinding))
                    break;
                yield return null;
            }
            if (instance != null) RetireRemoteReloadSceneEntry(slot, entry);
            else RemoveRemoteReloadSceneEntry(slot, entry);
        }

        private IEnumerator ReplayRemoteReloadSceneDigRoutine(int slot, ushort gunId,
            GameObject holeVfx, ReloadSceneSnapshot snapshot, GameObject ghost)
        {
            uint startEpoch = sessionEpoch;
            Guid startWire = wireSessionId;
            int startFloor = IsClient ? myFloor : hostFloorCounter;
            Peer startOwner = WeaponOwnerForSlot(slot);
            uint startBinding = startOwner != null ? startOwner.originBinding : 0u;
            // Same clock as the native dig coroutine: BraveTime.DeltaTime
            // (decompiled/ShovelGunModifier.cs:94-101).
            float elapsed = 0f;
            while (elapsed < 0.75f)
            {
                if (!ReloadSceneRoutineCurrent(startEpoch, startWire, startFloor, slot, startBinding))
                {
                    weaponsState.reloadSceneDropped++;
                    yield break;
                }
                elapsed += BraveTime.DeltaTime;
                yield return null;
            }
            if (!ReloadSceneRoutineCurrent(startEpoch, startWire, startFloor, slot, startBinding))
            {
                weaponsState.reloadSceneDropped++;
                yield break;
            }
            Vector3 position;
            Quaternion rotation;
            Vector3 scale;
            string anchorKind;
            if (!ResolveReloadSceneAnchor(slot, gunId, snapshot, ghost, out position, out rotation,
                out scale, out anchorKind))
            {
                weaponsState.reloadSceneDropped++;
                LogReloadScene("receiver", slot, gunId, "shovel-dig", "missing-anchor", holeVfx);
                yield break;
            }
            GameObject instance = null;
            try
            {
                // decompiled/ShovelGunModifier.cs:86-146: 0.75s after the empty reload starts,
                // SpawnManager.SpawnVFX(HoleVFX, barrel.position + XY(0,-1.125), identity).
                instance = SpawnManager.SpawnVFX(holeVfx,
                    position + new Vector3(0f, -1.125f, 0f), Quaternion.identity);
            }
            catch (Exception e)
            {
                weaponsState.reloadSceneDropped++;
                if (weaponsState.reloadSceneLogs++ < ReloadSceneLogLimit)
                    LogBoth("RELOADSCENE dig-failed gun=" + gunId + " error=" + e.Message);
                yield break;
            }
            if (instance == null)
            {
                weaponsState.reloadSceneDropped++;
                LogReloadScene("receiver", slot, gunId, "shovel-dig", "spawn-returned-null", holeVfx);
                yield break;
            }
            weaponsState.reloadSceneSpawned++;
            RemoteReloadSceneEntry entry = new RemoteReloadSceneEntry();
            entry.slot = slot;
            entry.placed = false;
            entry.pooled = true;
            entry.holder = instance;
            entry.prefab = holeVfx;
            entry.ghost = ghost;
            entry.gunId = gunId;
            entry.wireSession = startWire;
            entry.epoch = startEpoch;
            entry.floor = startFloor;
            entry.originBinding = startOwner != null ? startOwner.originBinding : 0u;
            TrackRemoteReloadScene(slot, entry);
            LogReloadScene("receiver", slot, gunId, "shovel-dig", anchorKind, holeVfx);
            while (entry.holder != null)
            {
                if (!ReloadSceneRoutineCurrent(startEpoch, startWire, startFloor, slot, startBinding))
                    break;
                yield return null;
            }
            if (instance != null) RetireRemoteReloadSceneEntry(slot, entry);
            else RemoveRemoteReloadSceneEntry(slot, entry);
        }

        private IEnumerator DriveRemoteReloadScenePlaced(RemoteReloadSceneEntry entry)
        {
            // Let the deferred Destroy of the stripped authority components flush before the
            // clone is activated, so no Awake/OnEnable of a gameplay component ever runs.
            yield return null;
            if (entry == null || entry.holder == null) yield break;
            if (!ReloadSceneIdentityCurrent(entry))
            {
                RetireRemoteReloadSceneEntry(entry.slot, entry);
                yield break;
            }
            tk2dSpriteAnimator animator = null;
            bool introPending = false;
            try
            {
                entry.holder.SetActive(true);
                animator = entry.holder.GetComponentInChildren<tk2dSpriteAnimator>(true);
                if (animator != null && !string.IsNullOrEmpty(entry.introClip))
                {
                    animator.Play(entry.introClip);
                    introPending = true;
                }
                else if (animator != null && !string.IsNullOrEmpty(entry.idleClip))
                {
                    animator.Play(entry.idleClip);
                }
            }
            catch (Exception) { }
            // The visual clone has no BreakableShieldController to expire it during Update.
            float elapsed = 0f;
            while (entry != null && entry.holder != null)
            {
                elapsed += BraveTime.DeltaTime;
                if (!ReloadSceneIdentityCurrent(entry) || (entry.shield && elapsed > entry.shieldDuration))
                {
                    RetireRemoteReloadSceneEntry(entry.slot, entry);
                    yield break;
                }
                if (introPending && animator != null && !animator.IsPlaying(entry.introClip))
                {
                    introPending = false;
                    try
                    {
                        if (!string.IsNullOrEmpty(entry.idleClip))
                            animator.Play(entry.idleClip);
                    }
                    catch (Exception) { }
                }
                yield return null;
            }
        }

        private bool ReloadSceneRoutineCurrent(uint epoch, Guid wire, int floor, int slot,
            uint originBinding)
        {
            if (!sessionStarted || sessionEpoch != epoch || wireSessionId != wire
                || (IsClient ? myFloor : hostFloorCounter) != floor) return false;
            // The scheduled spawn/hole may arrive after the slot's body was replaced: a changed
            // origin binding means a different peer body, so the stale coroutine is discarded
            // and counted (RF-9: only a session/epoch change discards a scheduled trigger).
            Peer owner = WeaponOwnerForSlot(slot);
            if (owner == null) return false;
            if (originBinding != 0u && owner.originBinding != originBinding) return false;
            return true;
        }

        private bool ReloadSceneIdentityCurrent(RemoteReloadSceneEntry entry)
        {
            if (entry == null) return false;
            if (!sessionStarted || sessionEpoch != entry.epoch || wireSessionId != entry.wireSession)
                return false;
            if ((IsClient ? myFloor : hostFloorCounter) != entry.floor) return false;
            if (entry.ghost == null) return false;
            // Peer exit / body replacement retires the slot's placed copies too: the same slot
            // with a new origin binding is a different body, not the one that spawned the object.
            Peer owner = WeaponOwnerForSlot(entry.slot);
            if (owner == null) return false;
            if (entry.originBinding != 0 && owner.originBinding != entry.originBinding) return false;
            return true;
        }

        private GameObject CreateRemoteReloadSceneClone(GameObject prefab, Vector3 position,
            BreakableShieldController shieldTemplate, out string introClip, out string idleClip)
        {
            introClip = null;
            idleClip = null;
            // The clone is a pure visual: only rendering/animation components survive.  The
            // template prefab's own controller supplies the clip names; Initialize is never
            // called (RF-8(iii): intro/Deactivate animation semantics stay UNCOVERED).
            bool shield = shieldTemplate != null;
            if (shield)
            {
                introClip = shieldTemplate.introAnimation;
                idleClip = shieldTemplate.idleAnimation;
            }
            else
            {
                ShootProjectileOnGunfireDoer ampTemplate = prefab.GetComponent<ShootProjectileOnGunfireDoer>();
                if (ampTemplate != null)
                {
                    introClip = ampTemplate.inAnimation;
                    idleClip = ampTemplate.idleAnimation;
                }
            }
            GameObject holder = new GameObject("EtgmRemoteReloadScene_" + (shield ? "shield" : "amp"));
            holder.SetActive(false);
            holder.transform.position = position;
            // Same parent-overload pattern as the existing visual staging code
            // (EtgMultiplayerBashelliskDeathVisual.cs:246, EtgMultiplayerDragunIntroVisual.cs:163).
            // The holder is inactive, so the clone's Awake/OnEnable stays deferred until the
            // driving coroutine activates it after the stripped components are destroyed.
            GameObject clone = UnityEngine.Object.Instantiate(prefab, holder.transform);
            if (clone == null)
            {
                UnityEngine.Object.Destroy(holder);
                return null;
            }
            clone.transform.localPosition = Vector3.zero;
            StripReloadSceneAuthority(clone);
            return holder;
        }

        private static bool ReloadSceneComponentKept(Component component)
        {
            if (component == null) return false;
            if (component is Transform) return true;
            if (component is Renderer) return true;
            if (component is MeshFilter) return true;
            if (component is ParticleSystem) return true;
            if (component is tk2dSpriteAnimator) return true;
            if (component is tk2dBaseSprite) return true;
            if (component is tk2dSpriteAttachPoint) return true;
            return false;
        }

        private static void StripReloadSceneAuthority(GameObject root)
        {
            if (root == null) return;
            // Everything that could run gameplay authority (Projectile, SpeculativeRigidbody,
            // HealthHaver, MajorBreakable, BreakableShieldController, ShootProjectileOnGunfireDoer,
            // PickupObject, Gun, AIActor, colliders, rigidbodies, Wwise/AudioSource, PlayMaker ...)
            // is disabled first and then destroyed; only renderers/animators/particles survive.
            Component[] components = root.GetComponentsInChildren<Component>(true);
            for (int i = 0; i < components.Length; i++)
            {
                Component component = components[i];
                if (component == null || ReloadSceneComponentKept(component)) continue;
                try
                {
                    Collider collider = component as Collider;
                    if (collider != null) collider.enabled = false;
                    Collider2D collider2d = component as Collider2D;
                    if (collider2d != null) collider2d.enabled = false;
                    Behaviour behaviour = component as Behaviour;
                    if (behaviour != null) behaviour.enabled = false;
                    UnityEngine.Object.Destroy(component);
                }
                catch (Exception) { }
            }
        }

        private void TrackRemoteReloadScene(int slot, RemoteReloadSceneEntry entry)
        {
            if (entry == null) return;
            List<RemoteReloadSceneEntry> list;
            if (!weaponsState.remoteReloadScenes.TryGetValue(slot, out list) || list == null)
            {
                list = new List<RemoteReloadSceneEntry>();
                weaponsState.remoteReloadScenes[slot] = list;
            }
            while (list.Count >= RemoteReloadSceneCapacity)
            {
                RemoteReloadSceneEntry oldest = list[0];
                list.RemoveAt(0);
                RetireRemoteReloadSceneEntry(slot, oldest);
            }
            list.Add(entry);
        }

        private void RemoveRemoteReloadSceneEntry(int slot, RemoteReloadSceneEntry entry)
        {
            if (entry == null) return;
            List<RemoteReloadSceneEntry> list;
            if (weaponsState.remoteReloadScenes.TryGetValue(slot, out list) && list != null) list.Remove(entry);
        }

        private void RetireRemoteReloadSceneEntry(int slot, RemoteReloadSceneEntry entry)
        {
            if (entry == null) return;
            List<RemoteReloadSceneEntry> list;
            if (weaponsState.remoteReloadScenes.TryGetValue(slot, out list) && list != null) list.Remove(entry);
            if (entry.holder != null)
            {
                try
                {
                    if (entry.pooled) DespawnGunVfx(entry.holder);
                    else UnityEngine.Object.Destroy(entry.holder);
                }
                catch (Exception) { }
                weaponsState.reloadSceneRetired++;
            }
            entry.holder = null;
        }

        private RemoteReloadSceneEntry FindRemoteReloadScenePlaced(int slot, int gunId, bool shield)
        {
            List<RemoteReloadSceneEntry> list;
            if (!weaponsState.remoteReloadScenes.TryGetValue(slot, out list) || list == null) return null;
            for (int i = 0; i < list.Count; i++)
            {
                RemoteReloadSceneEntry entry = list[i];
                if (entry == null || !entry.placed || entry.holder == null) continue;
                if (shield != entry.shield) continue;
                if (gunId != 0 && entry.gunId != gunId) continue;
                return entry;
            }
            return null;
        }

        // RF-9 placement: transient replay copies (flame/hole) belong to the slot's gun visual
        // lease/session and are retired with it; placed Amp/Shield copies keep their own per-slot
        // bounded list and are cleaned by session/epoch/floor/capacity in their driver routine.
        private void RetireRemoteReloadSceneTransient(int slot)
        {
            List<RemoteReloadSceneEntry> list;
            if (!weaponsState.remoteReloadScenes.TryGetValue(slot, out list) || list == null) return;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                RemoteReloadSceneEntry entry = list[i];
                if (entry != null && !entry.placed) RetireRemoteReloadSceneEntry(slot, entry);
            }
        }

        private void LogReloadScene(string side, int slot, int gunId, string kind, string anchor,
            GameObject prefab)
        {
            if (weaponsState.reloadSceneLogs++ >= ReloadSceneLogLimit) return;
            // RF-6: both ends stamp DateTime.UtcNow.Ticks (same machine clock in the fixture), so
            // the source capture line and the receiver spawn line can be joined across processes.
            LogBoth("RELOADSCENE side=" + side + " utcTicks=" + DateTime.UtcNow.Ticks
                + " t=" + Time.unscaledTime.ToString("F3", CultureInfo.InvariantCulture)
                + " slot=" + slot + " case=" + ReloadSceneCaseFor(gunId) + " gun=" + gunId
                + " kind=" + kind + " anchor=" + anchor
                + " prefab=" + (prefab != null ? prefab.name : "<none>"));
        }
    }
}
