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
    public partial class EtgMultiplayerPlugin : RemoteLifeOrbDisplay.IHost
    {

        internal struct GunVfxEvent
        {
            public Gun gun;
            public byte kind;
            public uint overrideAddress;
        }

        // Drains at most GunVfxEventsPerSample captured calls into the footer's flag bits; the
        // rest stay queued for the next sample.  Calls captured for a gun that is no longer in
        // hand are dropped - their pools/anchors belong to a gun the receiver has already retired.
        private byte DrainGunVfxEvents(Gun gunInHand, byte phase)
        {
            byte flags = 0;
            weaponsState.operationReplay.BeginVfxSample();
            if (gunInHand == null)
            {
                if (weaponsState.gunVfxEvents.Count > 0)
                {
                    weaponsState.gunVfxDropped += weaponsState.gunVfxEvents.Count;
                    weaponsState.gunVfxEvents.Clear();
                }
                // #228 G-1: an empty hand cannot name a gun, so a pending reload-scene event for
                // the previous gun must never survive into the next gun's footer sample.
                if (weaponsState.operationReplay.PendingBits != 0)
                {
                    weaponsState.gunVfxDropped++;
                    weaponsState.operationReplay.ClearPendingReload();
                }
                return 0;
            }
            int fireCount = 0, reloadCount = 0, emptyReloadCount = 0;
            bool final = false, critical = false;
            byte fireKind = 0;
            bool deferFire = false;
            bool lifeOrbRelease = false;
            bool queuedFire = false;
            foreach (GunVfxEvent captured in weaponsState.gunVfxEvents)
                if (object.ReferenceEquals(captured.gun, gunInHand)
                    && (captured.kind == GunVfxFireNormal || captured.kind == GunVfxFireFinal
                        || captured.kind == GunVfxFireCritical || captured.kind == GunVfxFireOverride))
                { queuedFire = true; break; }
            int drained = 0;
            int pending = weaponsState.gunVfxEvents.Count;
            while (pending-- > 0)
            {
                GunVfxEvent captured = weaponsState.gunVfxEvents.Dequeue();
                if (!object.ReferenceEquals(captured.gun, gunInHand))
                {
                    weaponsState.gunVfxDropped++;
                    continue;
                }
                bool isFire = captured.kind == GunVfxFireNormal || captured.kind == GunVfxFireFinal
                    || captured.kind == GunVfxFireCritical || captured.kind == GunVfxFireOverride;
                if (drained >= GunVfxEventsPerSample
                    || (captured.kind == GunVfxLifeOrbRelease && (phase == PhaseFire || queuedFire || lifeOrbRelease))
                    || (isFire && (deferFire || (fireCount > 0 && (captured.kind != fireKind
                        || captured.overrideAddress != weaponsState.operationReplay.OverrideAddress)))))
                {
                    if (isFire) deferFire = true;
                    weaponsState.gunVfxEvents.Enqueue(captured);
                    continue;
                }
                drained++;
                if (isFire)
                {
                    fireKind = captured.kind;
                    weaponsState.operationReplay.CaptureFireOverride(captured.overrideAddress);
                }
                switch (captured.kind)
                {
                    case GunVfxFireNormal: fireCount++; break;
                    case GunVfxFireFinal: fireCount++; final = true; break;
                    case GunVfxFireCritical: fireCount++; critical = true; break;
                    case GunVfxFireOverride: fireCount++; final = true; critical = true; break;
                    case GunVfxReloadNormal: reloadCount++; break;
                    case GunVfxReloadEmpty: reloadCount++; emptyReloadCount++; break;
                    case GunVfxLifeOrbRelease: lifeOrbRelease = true; break;
                }
            }
            if (lifeOrbRelease) flags |= FlagLifeOrbRelease;
            if (fireCount > 0)
            {
                flags |= FlagFireCaptured;
                if (final) flags |= FlagFinalPool;
                if (critical) flags |= FlagCriticalPool;
                int count = fireCount > GunVfxEventsPerSample ? GunVfxEventsPerSample : fireCount;
                flags |= (byte)(((count - 1) & 3) << 6);
                // "event sample first, native phase second" (plan §6): a receiver dedupes fire
                // events by (operation id, flag bits), and a shot fired between two samples does
                // not always change the native phase the footer reads (a fast gun can be sampled
                // idle every time).  Advancing the operation id on every event-bearing sample
                // keeps two real shots from being mistaken for one repeated sample; bits 0/1 are
                // still written only by UpdateOperation, so their meaning is unchanged.
                if (phase != PhaseReload) weaponsState.operationReplay.AdvancePrimary();
            }
            // bit5 only says "this reload used the empty pool": a normal reload (or the empty-pool
            // fallback to reloadEffects) leaves it clear (plan §2.1); the receiver triggers the
            // reload replay from the phase/opId the footer already carries and uses this bit only
            // to pick the pool.
            if (reloadCount > 0 && emptyReloadCount == reloadCount) flags |= FlagEmptyReload;
            // #228: publish the pending reload-scene event bits on the first sample that the
            // receiver can read as an event sample.  A fire sample keeps bit6/7 as shotCount, so
            // the event waits for a later sample instead of corrupting the count.
            if (weaponsState.operationReplay.PendingBits != 0)
            {
                if (!weaponsState.operationReplay.PendingFor(gunInHand))
                {
                    // #228 G-1: the captured gun left the hand before its event could be written;
                    // the footer cannot name it any more, so the event is dropped (counted on the
                    // existing bounded drop counter) instead of being drawn on the wrong gun.
                    weaponsState.gunVfxDropped++;
                    weaponsState.operationReplay.ClearPendingReload();
                }
                else if (phase == PhaseFire || fireCount > 0)
                {
                    // RF-2: a fire sample owns bit6/7 as the #217 shot count.  The event keeps
                    // waiting (counted via the extracted-visible deferred counter) for the next
                    // non-fire sample instead of corrupting the count.
                    weaponsState.reloadSceneDeferred++;
                }
                else
                {
                    // bit0 -> bit6 (spawn-on-reload), bit1 -> bit7 (shovel-dig).  RF-3(i): both
                    // bits may be set on the same sample by design (independent bits, independent
                    // receiver dispatch); the old "both bits = anomaly / only bit6" wording is
                    // void and must not be reintroduced.
                    flags |= (byte)(weaponsState.operationReplay.PendingBits << 6);
                    weaponsState.operationReplay.ClearPendingReload();
                }
            }
            return flags;
        }

        private byte DrainSecondaryGunVfxEvents(Gun secondaryInHand, byte phase)
        {
            byte flags = 0;
            if (secondaryInHand == null)
            {
                if (weaponsState.secondaryGunVfxEvents.Count > 0)
                {
                    weaponsState.gunVfxDropped += weaponsState.secondaryGunVfxEvents.Count;
                    weaponsState.secondaryGunVfxEvents.Clear();
                }
                return 0;
            }
            int fireCount = 0, reloadCount = 0, emptyReloadCount = 0;
            bool final = false, critical = false;
            byte fireKind = 0;
            bool deferFire = false;
            int drained = 0;
            int pending = weaponsState.secondaryGunVfxEvents.Count;
            while (pending-- > 0)
            {
                GunVfxEvent captured = weaponsState.secondaryGunVfxEvents.Dequeue();
                if (!object.ReferenceEquals(captured.gun, secondaryInHand))
                {
                    weaponsState.gunVfxDropped++;
                    continue;
                }
                bool isFire = captured.kind == GunVfxFireNormal || captured.kind == GunVfxFireFinal
                    || captured.kind == GunVfxFireCritical || captured.kind == GunVfxFireOverride;
                if (drained >= GunVfxEventsPerSample
                    || (isFire && (deferFire || (fireCount > 0 && captured.kind != fireKind))))
                {
                    if (isFire) deferFire = true;
                    weaponsState.secondaryGunVfxEvents.Enqueue(captured);
                    continue;
                }
                drained++;
                if (isFire) fireKind = captured.kind;
                switch (captured.kind)
                {
                    case GunVfxFireNormal: fireCount++; break;
                    case GunVfxFireFinal: fireCount++; final = true; break;
                    case GunVfxFireCritical: fireCount++; critical = true; break;
                    case GunVfxFireOverride: fireCount++; final = true; critical = true; break;
                    case GunVfxReloadNormal: reloadCount++; break;
                    case GunVfxReloadEmpty: reloadCount++; emptyReloadCount++; break;
                }
            }
            if (fireCount > 0)
            {
                flags |= FlagFireCaptured;
                if (final) flags |= FlagFinalPool;
                if (critical) flags |= FlagCriticalPool;
                int count = fireCount > GunVfxEventsPerSample ? GunVfxEventsPerSample : fireCount;
                flags |= (byte)(((count - 1) & 3) << 6);
                if (phase != PhaseReload) weaponsState.operationReplay.AdvanceSecondary();
            }
            if (reloadCount > 0 && emptyReloadCount == reloadCount) flags |= FlagEmptyReload;
            return flags;
        }

        private static bool GuardRailgunChargeDespawn(RailgunChargeEffectController __instance)
        {
            if (__instance == null) return false;
            if (RailgunChildLinesField == null) return true;
            System.Collections.IList lines = RailgunChildLinesField.GetValue(__instance) as System.Collections.IList;
            if (lines == null)
            {
                __instance.StopAllCoroutines();
                return false;
            }
            for (int i = lines.Count - 1; i >= 0; i--)
            {
                tk2dTiledSprite line = lines[i] as tk2dTiledSprite;
                if (line == null || line.gameObject == null) lines.RemoveAt(i);
            }
            return true;
        }

        // Postfix of the overload the gun itself calls.  Only the local player's own gun pools are
        // wire events; replay scopes exclude synthetic calls before comparing native pool references.
        private static void CaptureGunPoolCall(VFXPool __instance)
        {
            try
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null || !plugin.sessionStarted || __instance == null || gunVfxSpawnScope.pool != null) return;
                if (!GameManager.HasInstance) return;
                GameManager gm = GameManager.Instance;
                PlayerController player = gm != null ? gm.PrimaryPlayer : null;
                if (player == null) return;
                Gun gun = player.CurrentGun;
                if (gun != null)
                {
                    byte kind = ClassifyGunVfxPool(gun, __instance);
                    if (kind != 0)
                    {
                        uint address = 0u;
                        if (kind == GunVfxFireOverride && !plugin.TryGunVfxOverrideAddress(gun, __instance, out address))
                        {
                            plugin.weaponsState.gunVfxDropped++;
                            return;
                        }
                        plugin.QueueGunVfxEvent(gun, kind, address);
                        return;
                    }
                }
                Gun secondary = player.CurrentSecondaryGun;
                if (secondary != null && !object.ReferenceEquals(secondary, gun))
                {
                    byte secondaryKind = ClassifyGunVfxPool(secondary, __instance);
                    if (secondaryKind == 0) return;
                    if (secondaryKind == GunVfxFireOverride) secondaryKind = GunVfxFireNormal;
                    plugin.QueueSecondaryGunVfxEvent(secondary, secondaryKind);
                }
            }
            catch (Exception) { }
        }

        private static byte ClassifyGunVfxPool(Gun gun, VFXPool pool)
        {
            if (gun == null || pool == null || pool.type == VFXPoolType.None) return 0;
            if (pool.effects == null || pool.effects.Length == 0) return 0;
            if (object.ReferenceEquals(pool, gun.muzzleFlashEffects))
            {
                // #222 owns continuous Beam loops. Non-Beam loops use the captured pool below
                // and retire only their own roots when this hand leaves Fire.
                bool continuousBeam = false;
                try
                {
                    continuousBeam = gun.usesContinuousMuzzleFlash && gun.DefaultModule != null
                        && gun.DefaultModule.shootStyle == ProjectileModule.ShootStyle.Beam;
                }
                catch (Exception) { }
                if (continuousBeam) return 0;
                return GunVfxFireNormal;
            }
            if (object.ReferenceEquals(pool, gun.finalMuzzleFlashEffects)) return GunVfxFireFinal;
            if (object.ReferenceEquals(pool, gun.CriticalMuzzleFlashEffects)) return GunVfxFireCritical;
            if (object.ReferenceEquals(pool, gun.reloadEffects)) return GunVfxReloadNormal;
            if (object.ReferenceEquals(pool, gun.emptyReloadEffects)) return GunVfxReloadEmpty;
            if (GunVfxChargeMuzzlePool(gun, pool)) return GunVfxFireOverride;
            return 0;
        }

        private static bool GunVfxChargeMuzzlePool(Gun gun, VFXPool pool)
        {
            if (gun.Volley != null && gun.Volley.projectiles != null)
            {
                for (int i = 0; i < gun.Volley.projectiles.Count; i++)
                    if (GunVfxChargeModulePool(gun.Volley.projectiles[i], pool)) return true;
                return false;
            }
            return GunVfxChargeModulePool(gun.DefaultModule, pool);
        }

        private static bool GunVfxChargeModulePool(ProjectileModule module, VFXPool pool)
        {
            if (module == null || module.chargeProjectiles == null) return false;
            for (int i = 0; i < module.chargeProjectiles.Count; i++)
            {
                ProjectileModule.ChargeProjectile charge = module.chargeProjectiles[i];
                if (charge != null && charge.UsesOverrideMuzzleFlashVfxPool
                    && object.ReferenceEquals(charge.OverrideMuzzleFlashVfxPool, pool)) return true;
            }
            return false;
        }

        private bool TryGunVfxOverrideAddress(Gun gun, VFXPool pool, out uint address)
        {
            address = 0u;
            List<int> merged = gun.DuctTapeMergedGunIDs;
            int candidates = 1 + (merged != null ? merged.Count : 0);
            for (int candidate = 0; candidate < candidates; candidate++)
            {
                int gunId = candidate == 0 ? gun.PickupObjectId : merged[candidate - 1];
                ushort wireId = ToWireGunId(gunId);
                if (wireId == NoRemoteGun) continue;
                Gun source = PickupObjectDatabase.GetById(gunId) as Gun;
                if (source == null) continue;
                for (int moduleIndex = 0; moduleIndex <= byte.MaxValue; moduleIndex++)
                {
                    ProjectileModule module;
                    if (!TryGunShotModule(source, moduleIndex, out module)) break;
                    if (module == null || module.chargeProjectiles == null) continue;
                    for (int chargeIndex = 0; chargeIndex < module.chargeProjectiles.Count
                        && chargeIndex <= byte.MaxValue; chargeIndex++)
                    {
                        ProjectileModule.ChargeProjectile charge = module.chargeProjectiles[chargeIndex];
                        if (charge == null || !charge.UsesOverrideMuzzleFlashVfxPool
                            || !GunVfxPoolConfigurationEqual(pool, charge.OverrideMuzzleFlashVfxPool)) continue;
                        address = wireId | ((uint)moduleIndex << 16) | ((uint)chargeIndex << 24);
                        return true;
                    }
                }
            }
            return false;
        }

        private static bool GunVfxPoolConfigurationEqual(VFXPool first, VFXPool second)
        {
            if (object.ReferenceEquals(first, second)) return true;
            if (first == null || second == null || first.type != second.type) return false;
            if (first.effects == null || second.effects == null) return first.effects == second.effects;
            if (first.effects.Length != second.effects.Length) return false;
            for (int group = 0; group < first.effects.Length; group++)
            {
                VFXComplex left = first.effects[group], right = second.effects[group];
                if (object.ReferenceEquals(left, right)) continue;
                if (left == null || right == null) return false;
                if (left.effects == null || right.effects == null)
                {
                    if (left.effects != right.effects) return false;
                    continue;
                }
                if (left.effects.Length != right.effects.Length) return false;
                for (int index = 0; index < left.effects.Length; index++)
                {
                    VFXObject leftEffect = left.effects[index], rightEffect = right.effects[index];
                    if (object.ReferenceEquals(leftEffect, rightEffect)) continue;
                    if (leftEffect == null || rightEffect == null || leftEffect.effect != rightEffect.effect
                        || leftEffect.orphaned != rightEffect.orphaned || leftEffect.attached != rightEffect.attached
                        || leftEffect.persistsOnDeath != rightEffect.persistsOnDeath
                        || leftEffect.usesZHeight != rightEffect.usesZHeight || leftEffect.zHeight != rightEffect.zHeight
                        || leftEffect.alignment != rightEffect.alignment || leftEffect.destructible != rightEffect.destructible)
                        return false;
                }
            }
            return true;
        }

        private void QueueGunVfxEvent(Gun gun, byte kind, uint overrideAddress = 0u)
        {
            if (gun == null || kind == 0) return;
            while (weaponsState.gunVfxEvents.Count >= GunVfxEventQueueCapacity)
            {
                weaponsState.gunVfxEvents.Dequeue();
                weaponsState.gunVfxDropped++;
                weaponsState.gunVfxOverCap++;
            }
            weaponsState.gunVfxEvents.Enqueue(new GunVfxEvent { gun = gun, kind = kind, overrideAddress = overrideAddress });
            weaponsState.gunVfxCaptured++;
        }

        private void QueueSecondaryGunVfxEvent(Gun gun, byte kind)
        {
            if (gun == null || kind == 0) return;
            while (weaponsState.secondaryGunVfxEvents.Count >= GunVfxEventQueueCapacity)
            {
                weaponsState.secondaryGunVfxEvents.Dequeue();
                weaponsState.gunVfxDropped++;
                weaponsState.gunVfxOverCap++;
            }
            weaponsState.secondaryGunVfxEvents.Enqueue(new GunVfxEvent { gun = gun, kind = kind, overrideAddress = 0u });
            weaponsState.gunVfxCaptured++;
        }

        // ---- replay side -----------------------------------------------------------------

        internal struct RemoteGunVfxRoot
        {
            public GameObject instance;
            public bool continuous;
        }

        internal sealed class RemoteGunVfxLease
        {
            public GameObject go;
            public Transform muzzleAnchor;
            public Transform reloadAnchor;
            public readonly List<RemoteGunVfxRoot> spawned = new List<RemoteGunVfxRoot>(GunVfxLeaseCapacity);
            public int continuousRoots;
            public ushort muzzleOperation;
            public bool muzzleEnded;
            public bool alternateMuzzle;
            public ushort lastFireOperationId;
            public byte lastFireFlags;
            public uint lastFireOverrideAddress;
            public ushort lastReloadOperationId;
            public uint? lastReloadSceneSpawnPoseSequence;
            public uint? lastReloadSceneDigPoseSequence;
            // #228: the placed-object reload scene (Gun.ObjectToInstantiateOnReload) triggers on
            // its own reload operation id, independently of the VFXPool replay above.
            public ushort lastReloadScenePlacedOperationId;
            // #228 barrel anchor for the reload-scene spawn (the same Template-gun barrel the
            // native spawn uses); a child of the gun visual so it dies with it.
            public Transform barrelAnchor;
        }

        // Every replay validates its pool before entry. A null pool denotes the default,
        // inactive value; saving/restoring the struct also preserves nested replays.
        private struct GunVfxSpawnScope
        {
            public int slot;
            public VFXPool pool;
            public bool continuous;
        }

        // VFXComplex invokes this delegate for each selected effect. Own the actual returned
        // root, not arbitrary nested SpawnVFX calls or a shared template's spawned-object list.
        private static readonly VFXComplex.SpawnMethod GunVfxRootSpawn = SpawnGunVfxRoot;

        private static GameObject SpawnGunVfxRoot(GameObject prefab, Vector3 position, Quaternion rotation, bool ignoresPools)
        {
            GunVfxSpawnScope scope = gunVfxSpawnScope;
            GameObject root = SpawnManager.SpawnVFX(prefab, position, rotation, ignoresPools);
            if (root == null) return null;
            EtgMultiplayerPlugin plugin = Instance;
            RemoteGunVfxLease lease = plugin.weaponsState.remoteGunVfxLeases[scope.slot];
            EndGunVfxLease(root); // a recycled instance starts a new borrow
            plugin.PruneGunVfxRoots(lease);
            while (lease.spawned.Count >= GunVfxLeaseCapacity)
            {
                int oldest = 0;
                // Do not evict a held loop for a burst of one-shot effects.
                if (lease.continuousRoots < lease.spawned.Count)
                    while (lease.spawned[oldest].continuous) oldest++;
                plugin.RemoveGunVfxRoot(lease, oldest, true);
                plugin.weaponsState.gunVfxOverCap++;
            }
            lease.spawned.Add(new RemoteGunVfxRoot { instance = root, continuous = scope.continuous });
            if (scope.continuous) lease.continuousRoots++;
            plugin.weaponsState.remoteGunVfxOwners[root] = lease;
            return root;
        }

        private static void EndGunVfxLease(GameObject instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            RemoteGunVfxLease lease;
            if (plugin == null || instance == null || !plugin.weaponsState.remoteGunVfxOwners.TryGetValue(instance, out lease)) return;
            for (int i = lease.spawned.Count - 1; i >= 0; i--)
                if (ReferenceEquals(lease.spawned[i].instance, instance))
                {
                    plugin.RemoveGunVfxRoot(lease, i, false);
                    return;
                }
        }

        private void RemoveGunVfxRoot(RemoteGunVfxLease lease, int index, bool despawn)
        {
            RemoteGunVfxRoot root = lease.spawned[index];
            lease.spawned.RemoveAt(index);
            if (root.continuous) lease.continuousRoots--;
            // Unlink first: Despawn itself invokes the pool boundary hooks.
            weaponsState.remoteGunVfxOwners.Remove(root.instance);
            if (despawn && root.instance != null && root.instance.activeSelf) DespawnGunVfx(root.instance);
        }

        private void PruneGunVfxRoots(RemoteGunVfxLease lease)
        {
            for (int i = lease.spawned.Count - 1; i >= 0; i--)
            {
                GameObject root = lease.spawned[i].instance;
                if (root == null || !root.activeSelf) RemoveGunVfxRoot(lease, i, false);
            }
        }

        private void StopContinuousMuzzle(RemoteGunVfxLease lease)
        {
            lease.alternateMuzzle = false;
            while (lease.continuousRoots > 0)
            {
                // A pool callback can remove another root as part of the same despawn.
                int i = lease.spawned.Count - 1;
                while (!lease.spawned[i].continuous) i--;
                RemoveGunVfxRoot(lease, i, true);
            }
        }

        private bool UpdateMuzzlePhase(RemoteGunVfxLease lease, byte phase, ushort operation)
        {
            // A shot pulse can advance the ID without ending Fire. Only a current stop wins.
            if (operation != lease.muzzleOperation)
            {
                if (lease.muzzleOperation != 0 && unchecked((short)(operation - lease.muzzleOperation)) < 0)
                    return false;
                lease.muzzleOperation = operation;
                lease.muzzleEnded = false;
            }
            if (phase != PhaseFire)
            {
                lease.muzzleEnded = true;
                StopContinuousMuzzle(lease);
            }
            return !lease.muzzleEnded;
        }

        private void ObserveRemoteMuzzlePhases(Peer peer, RemoteSecondarySample secondary)
        {
            int slot = peer.assignedSlot;
            if (weaponsState.remoteGunVfxLeases.Count == 0 || !ReferenceEquals(peer, WeaponOwnerForSlot(slot))) return;
            RemoteGunVfxLease lease;
            RemoteGunVisual visual;
            if (weaponsState.remoteGunVfxLeases.TryGetValue(slot, out lease) && (lease.continuousRoots != 0 || lease.alternateMuzzle))
            {
                if (!weaponsState.remoteGunVisuals.TryGetValue(slot, out visual) || visual.gunId != peer.remoteGunId
                    || (peer.remoteGunState & (16 | 32)) != 0 || !WeaponDescriptorOriginCurrent(peer, visual.origin))
                    StopContinuousMuzzle(lease);
                else UpdateMuzzlePhase(lease, peer.remotePhase, peer.remoteOperationId);
            }
            if (weaponsState.remoteGunVfxLeases.TryGetValue(~slot, out lease) && lease.continuousRoots != 0)
            {
                if (!secondary.present || !weaponsState.remoteSecondaryGunVisuals.TryGetValue(slot, out visual)
                    || !WeaponDescriptorOriginCurrent(peer, visual.origin)
                    || (secondary.versioned && !secondary.Matches(visual.origin)))
                    StopContinuousMuzzle(lease);
                // A primary charge override leaves the offhand untagged. Its tick pairs with the
                // latest descriptor, not necessarily the one from when this visual was created.
                else if (secondary.versioned || secondary.Matches(DescriptorFor(slot)))
                    UpdateMuzzlePhase(lease, secondary.phase, secondary.operationId);
            }
        }

        private static void GunVfxPooledDespawned(Transform xform)
        {
            EndGunVfxLease(xform.gameObject);
        }

        private static bool GunVfxPoolUsable(VFXPool pool)
        {
            return pool != null && pool.type != VFXPoolType.None
                && pool.effects != null && pool.effects.Length > 0;
        }

        // Called once per drawn gun visual.  Replays the sample's fire events (captured count and
        // pool class) and the reload start (phase/opId already in the footer; bit5 picks the empty
        // pool).  Dedupe tokens live on the slot lease: fire uses (operation id, flag bits, address) so a
        // deferred sample with a different count is still replayed, reload uses the operation id so
        // a lost "reload started" sample is recovered by the following samples of the same reload.
        private void ReplayRemoteGunVfx(int slot)
        {
            try
            {
                if (!sessionStarted) return;
                Peer peer = WeaponOwnerForSlot(slot);
                if (peer == null) return;
                RemoteGunVisual visual;
                if (!weaponsState.remoteGunVisuals.TryGetValue(slot, out visual) || visual.go == null || visual.body == null) return;
                // #227: rebuild the gun's native child presentation (Tachyon 562 idle VFX,
                // Gunderfury 732 tier idle VFX, Planet 597 particle system) from the receiver's
                // own gun template.  This per-drawn-frame hook runs after the :1854-1865 sprite
                // swap and must not require drawReady (set at :1916, later).  Zero wire.
                try { TickRemoteGunChildPresentation(slot); }
                catch (Exception e) { LogGunVfxFailure("child", e); }
                RemoteGunVfxLease lease = RemoteGunVfxLeaseFor(slot, visual.go);
                if (lease == null) return;
                float angle = visual.aimAngle * 360f / 65535f;
                bool firing = UpdateMuzzlePhase(lease, peer.remotePhase, peer.remoteOperationId);
                byte flags = peer.remoteOperationFlags;
                byte fireFlags = (byte)(flags & (FlagFireCaptured | FlagFinalPool | FlagCriticalPool
                    | FlagShotCountMask));
                if ((flags & FlagFireCaptured) != 0
                    && (peer.remoteOperationId != lease.lastFireOperationId
                        || fireFlags != lease.lastFireFlags
                        || peer.remoteMuzzleOverrideAddress != lease.lastFireOverrideAddress
                        || (peer.remotePhase == PhaseReload
                            && peer.poseGate.Watermark.PoseSeq != visual.lastFirePoseSequence)))
                {
                    lease.lastFireOperationId = peer.remoteOperationId;
                    lease.lastFireFlags = fireFlags;
                    lease.lastFireOverrideAddress = peer.remoteMuzzleOverrideAddress;
                    visual.lastFirePoseSequence = peer.poseGate.Watermark.PoseSeq;
                    weaponsState.remoteGunVisuals[slot] = visual;
                    ReplayRemoteGunFire(peer, lease, slot, angle, visual.footerMirrored, fireFlags, firing);
                }
                // A continuous native pool fires once. A later accepted pose can overwrite that
                // edge before the next draw. Recover only a held non-beam loop, never a shot:
                // both Fire and state bit 0 come from GunFireActive, not the shadow pulse.
                else if (firing && peer.remoteOperationId != 0 && (peer.remoteGunState & 1) != 0
                    && (flags & FlagFireCaptured) == 0 && lease.continuousRoots == 0 && !lease.alternateMuzzle)
                {
                    GunVisualResource resource;
                    Gun template = weaponsState.gunVisualResources.TryGetValue(peer.remoteGunId, out resource) ? resource.nativeGun : null;
                    if (template != null && template.usesContinuousMuzzleFlash
                        && ClassifyGunVfxPool(template, template.muzzleFlashEffects) == GunVfxFireNormal)
                        ReplayRemoteGunFire(peer, lease, slot, angle, visual.footerMirrored, 0, true, template);
                }
                if (peer.remotePhase == PhaseReload && peer.remoteOperationId != 0
                    && peer.remoteOperationId != lease.lastReloadOperationId)
                {
                    lease.lastReloadOperationId = peer.remoteOperationId;
                    ReplayRemoteGunReload(peer, lease, slot, angle, visual.footerMirrored, flags);
                }
                // #228: reload-scene event bits (non-fire samples only) and the placed-object
                // reload scene.  One line keeps the #217 fire/reload replay above untouched.
                ReplayRemoteReloadScene(peer, lease, slot, visual, flags);
                ReplayRemoteLifeOrb(slot, peer, visual);
            }
            catch (Exception e) { LogGunVfxFailure("replay", e); }
        }

        private void ReplayRemoteHandGunVfx(int slot)
        {
            if (slot < 0) ReplayRemoteSecondaryGunVfx(~slot);
            else ReplayRemoteGunVfx(slot);
        }

        // #1512: consumer for the secondary gun's wire phase/operationId/operationFlags.  Uses its
        // own lease key (~slot) and template (visual.gunId) so primary and secondary dedupe and
        // pool ownership never collide.
        private void ReplayRemoteSecondaryGunVfx(int slot)
        {
            try
            {
                if (!sessionStarted) return;
                Peer peer = WeaponOwnerForSlot(slot);
                if (peer == null) return;
                RemoteGunVisual visual;
                if (!weaponsState.remoteSecondaryGunVisuals.TryGetValue(slot, out visual) || visual.go == null || visual.body == null) return;
                RemoteSecondarySample sample;
                if (!weaponsState.remoteSecondarySamples.TryGetValue(slot, out sample) || !sample.Matches(DescriptorFor(slot))) return;
                int leaseKey = ~slot;
                RemoteGunVfxLease lease = RemoteGunVfxLeaseFor(leaseKey, visual.go);
                if (lease == null) return;
                float angle = visual.aimAngle * 360f / 65535f;
                GunVisualResource resource = visual.gunId != NoRemoteGun ? ResolveGunVisual(visual.gunId) : null;
                Gun template = resource != null ? resource.nativeGun : null;
                bool firing = UpdateMuzzlePhase(lease, sample.phase, sample.operationId);
                if ((sample.phase == PhaseFire || (sample.operationFlags & FlagFireCaptured) != 0)
                    && sample.operationId != 0
                    && (lease.lastFireOperationId == 0
                        || unchecked((short)(sample.operationId - lease.lastFireOperationId)) > 0))
                {
                    lease.lastFireOperationId = sample.operationId;
                    if (template != null)
                        ReplayRemoteGunFire(peer, lease, leaseKey, angle, visual.mirrored, sample.operationFlags, firing, template);
                    else weaponsState.gunVfxDropped++;
                }
                if (sample.phase == PhaseReload && sample.operationId != 0
                    && (lease.lastReloadOperationId == 0
                        || unchecked((short)(sample.operationId - lease.lastReloadOperationId)) > 0))
                {
                    lease.lastReloadOperationId = sample.operationId;
                    if (template != null)
                        ReplayRemoteGunReload(peer, lease, leaseKey, angle, visual.mirrored, sample.operationFlags, template);
                    else weaponsState.gunVfxDropped++;
                    try { StartRemoteReloadCasings(slot, peer, true, visual.gunId, sample.operationId); }
                    catch (Exception error)
                    {
                        weaponsState.operationReplay.RecordReloadCancelSkip();
                        if (TakeRemoteReloadLog())
                            LogBoth("[casing] reload cancel slot=" + slot + " op=" + sample.operationId
                                + " gun=" + visual.gunId + " cancel=" + weaponsState.operationReplay.CancelSkips
                                + " cause=exception " + error.Message);
                    }
                }
            }
            catch (Exception e) { LogGunVfxFailure("secondary-replay", e); }
        }

        private void ReplayRemoteGunFire(Peer peer, RemoteGunVfxLease lease, int slot, float angle,
            bool mirrored, byte flags, bool firing, Gun templateOverride = null)
        {
            Gun template = templateOverride != null ? templateOverride : GunTemplateFor(peer);
            if (template == null) { weaponsState.gunVfxDropped++; return; }
            bool final = (flags & FlagFinalPool) != 0;
            bool critical = (flags & FlagCriticalPool) != 0;
            VFXPool pool = template.muzzleFlashEffects;
            // The native selection gates (:3297/:3301) only pick a non-None pool; the receiver
            // repeats the same condition against the template's pools.
            if (final && critical && templateOverride == null)
            {
                uint address = peer.remoteMuzzleOverrideAddress;
                Gun source = pickupWireMap != null ? pickupWireMap.ShadowGun(FromWireGunId((ushort)address)) : null;
                ProjectileModule module;
                int chargeIndex = (byte)(address >> 24);
                if (source == null || !TryGunShotModule(source, (byte)(address >> 16), out module)
                    || module == null || module.chargeProjectiles == null
                    || chargeIndex >= module.chargeProjectiles.Count)
                { weaponsState.gunVfxDropped++; return; }
                ProjectileModule.ChargeProjectile charge = module.chargeProjectiles[chargeIndex];
                if (charge == null || !charge.UsesOverrideMuzzleFlashVfxPool) { weaponsState.gunVfxDropped++; return; }
                pool = charge.OverrideMuzzleFlashVfxPool;
            }
            else if (critical && GunVfxPoolUsable(template.CriticalMuzzleFlashEffects))
                pool = template.CriticalMuzzleFlashEffects;
            else if (!critical && final && GunVfxPoolUsable(template.finalMuzzleFlashEffects))
                pool = template.finalMuzzleFlashEffects;
            if (!GunVfxPoolUsable(pool)) { weaponsState.gunVfxDropped++; return; }
            bool continuous = template.usesContinuousMuzzleFlash && ReferenceEquals(pool, template.muzzleFlashEffects);
            // A selected final/critical/charge pool owns this hold even as shot IDs advance.
            if (firing && template.usesContinuousMuzzleFlash) lease.alternateMuzzle = !continuous;
            if (continuous)
            {
                // A captured flash and Idle/Reload can share a footer. Its loop has already ended.
                if (!firing) return;
                if (lease.continuousRoots != 0) PruneGunVfxRoots(lease);
                if (lease.continuousRoots != 0) return;
            }
            Transform anchor = RemoteGunVfxMuzzleAnchor(lease, template, mirrored);
            if (anchor == null) { weaponsState.gunVfxDropped++; return; }
            int count = continuous ? 1 : ((flags & FlagShotCountMask) >> 6) + 1;
            if (count < 1) count = 1;
            if (count > GunVfxEventsPerSample) count = GunVfxEventsPerSample;
            float signedAngle = angle > 180f ? angle - 360f : angle;
            float zRotation = template.preventRotation ? 0f : signedAngle;
            GunVfxSpawnScope previous = gunVfxSpawnScope;
            gunVfxSpawnScope = new GunVfxSpawnScope { slot = slot, pool = pool, continuous = continuous };
            try
            {
                for (int i = 0; i < count; i++)
                {
                    // decompiled/Gun.cs:3294-3315: position = muzzle/barrel world position with
                    // z -0.1, zRotation = gun angle (0 when preventRotation), parent = the offset
                    // transform, zero normals, heightOffGround -0.05. The hand, not the shared
                    // template's spawned-object list, owns the continuous roots.
                    Vector3 position = anchor.position - new Vector3(0f, 0f, 0.1f);
                    pool.SpawnAtPosition(position, zRotation, anchor, Vector2.zero, Vector2.zero,
                        -0.05f, keepReferences: !continuous, spawnMethod: GunVfxRootSpawn);
                    weaponsState.gunVfxSpawned++;
                    if (critical && !final) weaponsState.gunVfxCriticalSpawned++;
                    else if (final && !critical) weaponsState.gunVfxFinalSpawned++;
                }
                try { pool.RemoveDespawnedVfx(); } catch (Exception) { }
            }
            finally
            {
                gunVfxSpawnScope = previous;
            }
        }

        private void ReplayRemoteGunReload(Peer peer, RemoteGunVfxLease lease, int slot, float angle,
            bool mirrored, byte flags, Gun templateOverride = null)
        {
            Gun template = templateOverride != null ? templateOverride : GunTemplateFor(peer);
            if (template == null) { weaponsState.gunVfxDropped++; return; }
            bool empty = (flags & FlagEmptyReload) != 0;
            // decompiled/Gun.cs:4980: emptyReloadEffects only when the clip is empty *and* the pool
            // is not None; otherwise reloadEffects (the receiver repeats the same fallback).
            VFXPool pool = template.reloadEffects;
            if (empty && GunVfxPoolUsable(template.emptyReloadEffects))
                pool = template.emptyReloadEffects;
            if (pool == null || pool.type == VFXPoolType.None) return;
            if (!GunVfxPoolUsable(pool)) { weaponsState.gunVfxDropped++; return; }
            Transform templateAnchor = template.reloadOffset;
            if (templateAnchor == null) { weaponsState.gunVfxDropped++; return; }
            Transform anchor = RemoteGunVfxReloadAnchor(lease, templateAnchor, mirrored);
            if (anchor == null) { weaponsState.gunVfxDropped++; return; }
            // decompiled/Gun.cs:4978-4985: zRotation = gun angle + the offset's own z rotation, or
            // gun angle - 180 - it when the player sprite is flipped; the offset is unscaled for
            // the spawn and mirrored on x afterwards.
            float localZ = templateAnchor.localEulerAngles.z;
            float signedAngle = angle > 180f ? angle - 360f : angle;
            float zRotation = mirrored ? signedAngle - 180f - localZ : signedAngle + localZ;
            while (zRotation > 180f) zRotation -= 360f;
            while (zRotation <= -180f) zRotation += 360f;
            anchor.localScale = Vector3.one;
            GunVfxSpawnScope previous = gunVfxSpawnScope;
            gunVfxSpawnScope = new GunVfxSpawnScope { slot = slot, pool = pool };
            try
            {
                pool.SpawnAtPosition(anchor.position, zRotation, anchor, Vector2.zero, Vector2.zero,
                    0.0375f, keepReferences: true, spawnMethod: GunVfxRootSpawn);
                if (mirrored) anchor.localScale = new Vector3(-1f, 1f, 1f);
                weaponsState.gunVfxSpawned++;
                weaponsState.gunVfxReloadSpawned++;
                if (empty) weaponsState.gunVfxEmptySpawned++;
                try { pool.RemoveDespawnedVfx(); } catch (Exception) { }
            }
            finally
            {
                gunVfxSpawnScope = previous;
            }
        }

        private void ReplayRemoteLifeOrb(int slot, Peer peer, RemoteGunVisual visual)
        {
            if (peer == null || peer.remoteGunId != LifeOrbGunId || visual.go == null || visual.body == null) return;
            bool level = (peer.remoteGunState & LifeOrbSoulStateBit) != 0;
            bool release = peer.remotePhase != PhaseFire && (peer.remoteOperationFlags & FlagFireCaptured) == 0
                && (peer.remoteOperationFlags & FlagLifeOrbRelease) != 0 && peer.poseGate.Watermark.HasPoseSeq;
            weaponsState.lifeOrb.ReplayRemoteLifeOrb(this, slot, peer.remoteGunId, visual.go, visual.body,
                visual.mirrored, level, release, release ? peer.poseGate.Watermark.PoseSeq : 0u,
                ref peer.hasLifeOrbReleasePose, ref peer.lastLifeOrbReleasePose);
        }

        Gun RemoteLifeOrbDisplay.IHost.GunTemplate(ushort id) { return NativeGunTemplateFor(id); }
        tk2dBaseSprite RemoteLifeOrbDisplay.IHost.BodySprite(int slot, GameObject body) { return BodySpriteFor(slot, body); }
        void RemoteLifeOrbDisplay.IHost.Log(string message) { LogBoth(message); }

        private Gun GunTemplateFor(Peer peer)
        {
            return peer == null ? null : NativeGunTemplateFor(peer.remoteGunId);
        }

        private Gun NativeGunTemplateFor(ushort id)
        {
            try
            {
                GunVisualResource resource = ResolveGunVisual(id);
                return resource != null ? resource.nativeGun : null;
            }
            catch (Exception) { return null; }
        }

        private Transform RemoteGunVfxMuzzleAnchor(RemoteGunVfxLease lease, Gun template, bool mirrored)
        {
            // decompiled/Gun.cs:3294: muzzleOffset when present, barrelOffset otherwise.
            Transform templateAnchor = template.muzzleOffset != null ? template.muzzleOffset : template.barrelOffset;
            if (templateAnchor == null) return null;
            Transform anchor = lease.muzzleAnchor;
            if (anchor == null)
            {
                GameObject go = new GameObject("EtgmRemoteGunMuzzle");
                anchor = go.transform;
                anchor.parent = lease.go.transform;
                lease.muzzleAnchor = anchor;
            }
            Vector3 local = templateAnchor.localPosition;
            if (mirrored) local.y = 0f - local.y;    // Gun.HandleSpriteFlip:1876-1880
            anchor.localPosition = local;
            anchor.localRotation = templateAnchor.localRotation;
            anchor.localScale = templateAnchor.localScale;
            return anchor;
        }

        private Transform RemoteGunVfxReloadAnchor(RemoteGunVfxLease lease, Transform templateAnchor,
            bool mirrored)
        {
            Transform anchor = lease.reloadAnchor;
            if (anchor == null)
            {
                GameObject go = new GameObject("EtgmRemoteGunReload");
                anchor = go.transform;
                anchor.parent = lease.go.transform;
                lease.reloadAnchor = anchor;
            }
            Vector3 local = templateAnchor.localPosition;
            if (mirrored) local.y = 0f - local.y;    // Gun.HandleSpriteFlip:1885-1888
            anchor.localPosition = local;
            anchor.localRotation = templateAnchor.localRotation;
            anchor.localScale = Vector3.one;
            return anchor;
        }

        private RemoteGunVfxLease RemoteGunVfxLeaseFor(int slot, GameObject go)
        {
            RemoteGunVfxLease lease;
            if (weaponsState.remoteGunVfxLeases.TryGetValue(slot, out lease) && lease != null)
            {
                if (object.ReferenceEquals(lease.go, go)) return lease;
                // The visual was rebuilt without a dispose of its predecessor: no old lease may
                // follow the new object.
                RetireGunVfxLease(lease);
            }
            if (weaponsState.remoteGunVfxLeases.Count >= GunVisualCacheCapacity)
            {
                foreach (KeyValuePair<int, RemoteGunVfxLease> kv in weaponsState.remoteGunVfxLeases)
                {
                    if (kv.Key >= 0) RetireRemoteReloadSceneTransient(kv.Key);
                    RetireGunVfxLease(kv.Value);
                }
                weaponsState.remoteGunVfxLeases.Clear();
            }
            lease = new RemoteGunVfxLease { go = go };
            weaponsState.remoteGunVfxLeases[slot] = lease;
            return lease;
        }

        private void RetireRemoteGunVfx(int slot)
        {
            if (slot >= 0)
            {
                // #227: the rebuilt native child presentation (idle VFX/particle system) belongs to
                // this gun visual lease; every teardown path reaches this funnel.
                RetireRemoteGunChildPresentation(slot);
                // #228 RF-9: transient reload-scene copies (flame jet/hole VFX) belong to the gun
                // visual lease and are retired with it.  A scheduled interrupt spawn is NOT cancelled
                // here (native keeps spawning after the gun left the hand); only a session/epoch
                // change discards it, and the new visual's own lease retires later copies.
                RetireRemoteReloadSceneTransient(slot);
                // lane #229: the LifeOrb overhead lease is retired with the gun visual it belongs to.
                weaponsState.lifeOrb.RetireRemoteLifeOrb(slot);
            }
            RemoteGunVfxLease lease;
            if (!weaponsState.remoteGunVfxLeases.TryGetValue(slot, out lease)) return;
            weaponsState.remoteGunVfxLeases.Remove(slot);
            RetireGunVfxLease(lease);
        }

        private void RetireGunVfxLease(RemoteGunVfxLease lease)
        {
            if (lease == null) return;
            while (lease.spawned.Count != 0) RemoveGunVfxRoot(lease, lease.spawned.Count - 1, true);
            // The anchors are children of the gun visual object, which the teardown path destroys.
            lease.muzzleAnchor = null;
            lease.reloadAnchor = null;
            lease.go = null;
        }

        // The same retirement VFXComplex.DestroyAll performs (decompiled/VFXComplex.cs:93-107):
        // the pooled instance is handed back to SpawnManager, which cannot see it while it still
        // hangs under our anchor.
        private void DespawnGunVfx(GameObject instance)
        {
            if (instance == null) return;
            try
            {
                if (SpawnManager.Instance != null) instance.transform.parent = SpawnManager.Instance.VFX;
                SpawnManager.Despawn(instance);
                weaponsState.gunVfxRetired++;
            }
            catch (Exception) { }
        }

        private void LogGunVfxFailure(string where, Exception error)
        {
            weaponsState.gunVfxDropped++;
            if (++weaponsState.gunVfxLogs > 12) return;
            LogBoth("gun vfx " + where + " failed: " + (error != null ? error.Message : "unknown"));
        }
    }
}
