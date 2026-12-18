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

        // Enemy replica visual storage retains its census and native probe identities.
        internal static readonly System.Reflection.FieldInfo AiShooterHandsField = AccessTools.Field(typeof(AIShooter), "m_attachedHands");
        // 玩家**身体**层。原生对「不该撞玩家」的实体用的就是这两层
        // （`decompiled/CompanionController.cs:102`、`decompiled/ConsumeTargetBehavior.cs:300`）。
        // 子弹是 `CollisionLayer.Projectile`，不在这两层里 ⇒ 本端命中判定一行都没被碰。
        private static readonly int ReplicaPlayerBodyIgnoreMask =
            CollisionMask.LayerToMask(CollisionLayer.PlayerHitBox, CollisionLayer.PlayerCollider);
        // `decompiled/BulletBrosIntroDoer.cs:142/145` 里的字面量：整个开场动画期间枪/手是关着的。
        // 只在双子这对兄弟身上生效（见文件头 (1)），不会借 "intro" 这个通用 clip 名波及别的敌人。
        internal const string BulletBrosIntroClip = "intro";
        // 诊断窗口长度，以及"非双子"副本每窗最多打几行变更日志（双子不受限：它们就是用户在追的那对）。
        internal const float ReplicaDiagSeconds = 30f;
        internal const long ReplicaStackChangeLogCap = 64;
        // 手描边创建日志的上限（每窗；创建只在视图第一次落栈时发生，所以本来就很稀疏）。
        internal const long ReplicaHandOutlineLogCap = 8;
        internal static readonly string[] NoHeldWeaponClips = new string[0];
        internal static readonly ReplicaHand[] NoHands = new ReplicaHand[0];
        internal static readonly tk2dSprite[] NoOutlineSprites = new tk2dSprite[0];
        // 副本上的一只手：它的 renderer 与描边子精灵。
        internal sealed class ReplicaHand
        {
            public PlayerHandController controller;
            public Vector3 restPosition;
            public Renderer renderer;
            public tk2dSprite[] outlines = NoOutlineSprites;
        }
        private static readonly Renderer[] NoRenderers = new Renderer[0];
        // `decompiled/PlayerHandController.cs:13` 的 `OUTLINE_DEPTH = 0.1f`：原生就是拿这一组参数
        // （`Color.black` + 0.1f）在手的 `Start` 里建描边（`:36`）。副本照抄同一组，见 `BuildReplicaHands`。
        internal const float ReplicaHandOutlineDepth = 0.1f;
        // 一具副本的武器栈视图。解析一次后复用；`actor` 换人（id 复用/重建）时重解析。
        internal sealed class ReplicaStackView
        {
            public int id;
            public AIActor actor;
            public AIShooter shooter;
            public tk2dSpriteAnimator animator;
            public string[] heldWeaponClips = NoHeldWeaponClips;
            public ReplicaHand[] hands = NoHands;
            public int handCount = -1;
            // 枪的 renderer 缓存（枪本体 sprite + 它的描边）：只给"修复写入"用 —— 那条路径每帧都可能被
            // `TickBossSync` 覆盖（见 `TickReplicaRenderReassert`），而 `Gun.ToggleRenderers` 与
            // `GetOutlineSprites` 每次都会分配一个数组，不能放在每帧循环里。
            public Gun gun;
            public Gun posedGun;
            public EnemyGunPose lastGunPose;
            // #148/#149：`GunHandController` 那一路（拟态）—— 副本上这两个组件被冻结 ⇒ 它们的枪/手
            // 从来不存在。本端自己造一次（只造表现：枪的 sprite + 手），之后与 `AIShooter` 那一路同效地
            // 按权威位开关 renderer。`null` = 还没试过，`NoHands` = 这一具没有这个组件。
            public GunHandController[] gunHands;
            public tk2dBaseSprite gunHandsGunSprite;
            // 本端造出来的枪/手 renderer（`PrepareReplicaGunHands` 填一次），开关时逐个写 `enabled`。
            public ReplicaGunHandStack[] gunHandStacks;
            public tk2dBaseSprite gunSprite;
            public tk2dSprite[] gunOutlines = NoOutlineSprites;
            public bool primed;
            public bool stackVisible = true;
            // 上一次**实际**贴到 renderer 上的枪/手可见性（含线上那两位）：变更门要比这两个，
            // 而不是只比 clip 规则那一颗位 —— 否则"clip 没变、但权威端把枪关了"这种变化会被跳过。
            public bool gunShown = true;
            public bool handShown = true;
            // 该实体带着"开场期间会藏枪"的介绍组件（`GenericIntroDoer.HideGunAndHand`）。双子那一类
            // （`bulletBro`）不走这一位：它们的窗口由 clip 精确给出，用代理位会多按几秒（见文件头甲(1)）。
            public bool introHidesWeapons;
            // 双子那对兄弟（`BroController` 是**两具共有**的组件）。它们的枪/手由**同一个**
            // `BulletBrosIntroDoer` 驱动，所以两具都必须能认出"开场藏枪"这段窗口。
            public bool bulletBro;
            // 视图解析那一刻**武器 renderer 本来是什么状态**（原生留下的）。诊断用：副本创建时
            // body renderer 是关的（`AIActor.OnEnable` 对 `invisibleUntilAwaken` 的 prefab 会
            // `ToggleRenderers(false)`，见 `decompiled/AIActor.cs:2052-2069`），而 prefab 的枪/手
            // 子节点 renderer 是开的（实测 `dummy[N] tree … root[…,rendered=False] … Magnum[…,rendered=True]`）
            // ⇒ 「武器先亮、本体还没亮」就是这一条。`posed=0` 时插件把栈按掉（见 `TickReplicaStackBody`），
            // 所以这个窗口不会再被画出来，而 `pre=1` 留着证明"当时确实亮着"。
            public bool preWeaponsVisible;
            // 没有武器栈的副本（无 AIShooter，或 volley/近战这类没有 `CurrentGun` 的）：武器栈部分跳过，
            // 但**剪影类**（影子 / 开场黑剪影假人）照旧要对位 —— 那两件与 `AIShooter` 无关。
            public bool noStack;
            // == 剪影类（原生 `ToggleRenderers` 一并开关的那些"黑物件"）==
            // 用户 2026-09-21 实机：「四个画面里三个有黑色武器影子、左上角没有」。实测（见文件头戊）
            // 落在两个 `kind=other` 节点上，都在这里对位：
            //   * `GameActor.ShadowObject`（层级里就是 `/shadow`，一块黑贴片影子）；
            //   * `BulletBrosIntroDoer.shadowDummy`（`/intro shadow dummy`，双子开场那段**黑剪影**，
            //     prefab 里默认就是开的，而唯一会关它的代码在副本上永不执行）。
            public Renderer shadow;
            public Renderer introShadowDummy;
            // 影子的 `tk2dBaseSprite`（同一个 `ShadowObject`，只是要拿 spriteId 而不是 renderer）。
            // v3（DoD §7-3）：影子的**精灵**也要跟 —— 主机上有些敌人的影子由行为脚本播动画
            // （`AttackMoveBehavior.shadowInAnim/shadowOutAnim` 等），复制体不跑行为 ⇒ 只跟着
            // prefab 默认贴片（实测 Bullet Shark：主机 `shadow_east` sid=14、客户端恒 4）。
            // 线上带权威端的 `ShadowObject.spriteId`（`MsgEnemySnap` 的 `[off+9]`，revision 68）。
            public tk2dBaseSprite shadowSprite;
            public int shadowSid = -1;
            public string actorGuid = "-";
            public bool silhouettePrimed;
            public bool shadowShown;
            public bool dummyShown;
            public bool hasShadow;
            public bool hasIntroShadowDummy;
            public bool lastTickCached;
            public uint lastTickSampleSeq;
            public int lastTickClipIndex = -2;
            public int lastTickShadowSprite = -1;
            public byte lastTickBits;
        }

        internal sealed class EnemyVisualsState
        {
            internal readonly MineFlayerTrailTransport.State mineFlayerTrails = new MineFlayerTrailTransport.State();
            internal readonly Dictionary<int, ReplicaStackView> replicaStackViews = new Dictionary<int, ReplicaStackView>();
            internal readonly List<int> scratchReplicaStackIds = new List<int>();
            internal float replicaStackPruneTimer;
            internal float replicaDiagTimer = ReplicaDiagSeconds;
            private StatusLogSample replicaIdleLog;
            internal bool replicaFirstWindowPending = true;
            internal long replicaStackApplied, replicaStackHidden, replicaStackShown;
            internal long replicaTouchDetached;
            internal long replicaBrosUnregistered;
            internal long replicaViewsResolved, replicaSkipSpectre, replicaSkipUnresolved, replicaSkipNoStack;
            internal long replicaStackLogged;
            internal long replicaHandOutlinesCreated, replicaHandOutlineLogged;
            internal long replicaSilhouetteApplied;
            internal long replicaRenderReasserted;
            internal int replicaShadowOn, replicaDummyOn;
            internal long replicaShadowSidApplied, replicaShadowSidFailed;
            internal int replicaLastId = -1;
            internal long replicaLastFlags;
            internal string replicaLastGuid = "-";
            internal string replicaLastClip = "-";
            internal int replicaGunHandLogs;
            internal long replicaGunHandFailures;
            internal readonly EtgMultiplayer.EnemyReplicaVisualFlow Flow;
            internal EnemyVisualsState() { Flow = new EtgMultiplayer.EnemyReplicaVisualFlow(this); }
            internal void LogSample(EtgMultiplayerPlugin owner, string message, float now, bool canRepeat)
            { owner.LogStatusSample(ref replicaIdleLog, message, now, canRepeat); }
        }

        // Keep capture and replica records on the gameplay side. The port borrows
        // the live record (not a copy) and never boxes the per-tick lookup.
        internal struct MineFlayerTrailPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal MineFlayerTrailPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal bool Ready { get { return owner.CanCreateEnemyDummies(); } }
            internal bool IsRemoved(uint id) { return owner.projectilesState.removedProjectileIds.Contains(id); }
            internal string ResourceGuid(int id) { return owner.ResourceGuidFor(id); }
            internal AIActor EnemyTemplate(int id) { return owner.ResolveEnemyTemplate(id); }
            internal void Log(string text) { owner.LogBoth(text); }

            internal struct Replica
            {
                private NetworkProjectile value;
                internal bool Find(MineFlayerTrailPort port, uint id)
                { return port.owner.projectilesState.remoteProjectiles.TryGetValue(id, out value); }
                internal bool Matches(uint id, MineFlayerTrailWire.Frame frame)
                {
                    return value != null && value.id == id && value.kind == 0 && value.module == 0
                        && value.variant == 0 && value.owner == frame.Owner && value.template == frame.Template;
                }
                internal object Identity { get { return value; } }
                internal Projectile Projectile { get { return value.projectile; } }
                internal int Owner { get { return value.owner; } }
                internal ushort Template { get { return value.template; } }
            }
        }

        private void PublishMineFlayerTrailCapture(MineFlayerTrailCapture capture)
        {
            if (IsClient || !hosting || !sessionStarted || capture.floor != hostFloorCounter
                || !MineFlayerTrailHostScope()) return;
            if (!MineFlayerTrailTransport.Publish(mineFlayerTrailPending, capture.id, capture))
                MineFlayerTrailCaptureFailed("Mine Flayer trail pending capacity");
        }

        private void HandleMineFlayerTrail(byte[] data)
        {
            if (!IsClient || !sessionStarted || !CanCreateEnemyDummies()) return;
            visualState.Flow.ReceiveTrail(new EtgMultiplayer.EtgMultiplayerPlugin.MineFlayerTrailPort(this), ProtocolRevision, data);
        }

        private void TickMineFlayerTrailStreams()
        {
            if (!IsClient || !sessionStarted) { ClearMineFlayerTrailStreams(); return; }
            visualState.Flow.TickTrails(new EtgMultiplayer.EtgMultiplayerPlugin.MineFlayerTrailPort(this));
        }

        private void RetireMineFlayerTrail(uint id) { visualState.Flow.RetireTrail(id); }
        private void ClearMineFlayerTrailStreams() { visualState.Flow.ClearTrails(); }

        private readonly EnemyVisualsState visualState = new EnemyVisualsState();
        private long replicaTouchCalls, replicaTouchSkipHost, replicaTouchSkipNoBody;

        // 每 30 秒取样窗口日志。它要能回答四件事：代码到底进没进（client=）、看见了什么
        // （tracked/views）、做了什么（applied/hid/showed）、以及没生效时是哪条分支拦下的（last=）。
        private void LogReplicaVisualWindow()
        {
            string message = "replica visuals: win=" + Mathf.RoundToInt(ReplicaDiagSeconds - visualState.replicaDiagTimer) + "s"
                + " client=" + (IsClient ? 1 : 0)
                + " tracked=" + enemyStates.Count + " views=" + visualState.replicaStackViews.Count
                + " resolved=" + visualState.replicaViewsResolved
                + " noStack=" + visualState.replicaSkipNoStack + " spectre=" + visualState.replicaSkipSpectre
                + " unresolved=" + visualState.replicaSkipUnresolved
                + " applied=" + visualState.replicaStackApplied + " hid=" + visualState.replicaStackHidden + " showed=" + visualState.replicaStackShown
                + " handOutlines=" + visualState.replicaHandOutlinesCreated
                + " silhouettes=" + visualState.replicaSilhouetteApplied
                + " reasserted=" + visualState.replicaRenderReasserted
                + " shadowOn=" + visualState.replicaShadowOn + " dummyOn=" + visualState.replicaDummyOn
                + " shadowSidApplied=" + visualState.replicaShadowSidApplied + " failed=" + visualState.replicaShadowSidFailed
                + " shadowBuild=reflect:" + replicaShadowReflectionOk + "/nomethod:" + replicaShadowReflectionMissing
                + "/built:" + replicaShadowFallbackOk + "/none:" + replicaShadowFallbackFailed
                + "/skipped:" + replicaShadowSkippedNoHasShadow
                + "/innate:" + replicaShadowInnateFlight
                + " outlineBuild=" + replicaOutlinesRestored + "/fail:" + replicaOutlineFailures
                + "/exc:" + replicaOutlineExceptions
                + " touch=calls:" + replicaTouchCalls + "/detached:" + visualState.replicaTouchDetached
                + "/skipHost:" + replicaTouchSkipHost + "/skipNoBody:" + replicaTouchSkipNoBody
                + " brosRemoved=" + visualState.replicaBrosUnregistered
                + " last=" + visualState.Flow.ReplicaLastSummary();
            visualState.LogSample(this, message, Time.unscaledTime, !IsClient && enemyStates.Count == 0
                && visualState.replicaStackViews.Count == 0 && visualState.replicaStackApplied == 0 && visualState.replicaSkipUnresolved == 0
                && visualState.replicaShadowSidFailed == 0 && replicaShadowFallbackFailed == 0
                && replicaOutlineFailures == 0 && replicaOutlineExceptions == 0);
            // 打完清零：每个数描述的是刚过去的那一窗（与 `DescribeReplicaPresentation` 同风格）。
            visualState.replicaStackApplied = 0; visualState.replicaStackHidden = 0; visualState.replicaStackShown = 0;
            visualState.replicaViewsResolved = 0; visualState.replicaSkipSpectre = 0;
            visualState.replicaSkipUnresolved = 0; visualState.replicaSkipNoStack = 0;
            replicaTouchCalls = 0; visualState.replicaTouchDetached = 0;
            replicaTouchSkipHost = 0; replicaTouchSkipNoBody = 0;
            visualState.replicaBrosUnregistered = 0;
            visualState.replicaStackLogged = 0;
            visualState.replicaHandOutlinesCreated = 0;
            visualState.replicaHandOutlineLogged = 0;
            visualState.replicaSilhouetteApplied = 0;
            visualState.replicaRenderReasserted = 0;
            visualState.replicaLastId = -1;
        }

        internal sealed class HostWeaponSampleCache
        {
            public AIActor actor;
            public GunHandController[] gunHands;
            public Gun[] gunHandGuns;
            public PlayerHandController[][] gunHandPlayers;
            public AIShooter shooter;
            public Gun shooterGun;
            public List<PlayerHandController> shooterHands;
        }

        internal static readonly GunHandController[] NoGunHands = new GunHandController[0];
        internal const int ReplicaGunHandLogCap = 12;

        // 原生 `Start` 那一套的逐字复刻（见函数头）。
        // 结构：`<手节点>/gun`（空 Transform）→ `<手节点>/gun/<枪的副本>`，手挂在枪的
        // `PrimaryHandAttachPoint` 位置（原生 `AttachNewHandToTransform` 的 `attachPoint`）。
        // 与原生唯一的差别：`Instantiate` 出来的枪脚本**关掉**（副本的枪不是权威端，不开火、不跟随目标）。
        internal sealed class ReplicaGunHandStack
        {
            public GunHandController controller;
            public int lastSlot = -1;
            public Renderer[] gunDrawn = NoRenderers;
            public Gun gun;
            public tk2dBaseSprite sprite;
            public tk2dSprite hand;
            public Transform handTransform;
            public Transform handAnchor;
            public Vector3 handRestPosition;
            // 这只手自己的 renderer（本体 + 描边），挂点失效时按原生 `ToggleRenderers(false)` 关它。
            public Renderer[] handDrawn = NoRenderers;
        }

        // A value view borrows the private enemy table. Iteration, live state reads and
        // admission never copy a record, box an enumerator or allocate a delegate.
        internal struct EnemyVisualPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal EnemyVisualPort(EtgMultiplayerPlugin owner) { this.owner = owner; }

            internal bool IsClient { get { return owner.IsClient; } }
            internal bool Verbose { get { return owner.verboseLogs; } }
            internal int EnemyCount { get { return owner.enemyStates.Count; } }
            internal long TouchCalls { get { return owner.replicaTouchCalls; } }
            internal float BossReceivedAt { get { return owner.bossReceivedAt; } }
            internal bool HasEnemy(int id) { return owner.enemyStates.ContainsKey(id); }
            internal bool IsSpectre(int id) { return owner.clientSpectreViews.ContainsKey(id); }
            internal bool HasBossFrame(int id) { return owner.bossFrames.ContainsKey(id); }
            internal bool TryBossFlags(int id, out byte flags)
            {
                BossFrame frame;
                if (owner.bossFrames.TryGetValue(id, out frame)) { flags = frame.flags; return true; }
                flags = 0;
                return false;
            }
            internal bool ChildPresents(tk2dBaseSprite sprite) { return owner.enemyChildPresentedSprites.Contains(sprite); }
            internal void SyncStatusBodies(AIActor actor) { owner.SyncRegisteredEnemyStatusBodies(actor); }
            internal void SyncContactGate(SpeculativeRigidbody body) { owner.SyncReplicaContactGateForBody(body); }
            internal void Log(string text) { owner.LogBoth(text); }
            internal void LogWindow() { owner.LogReplicaVisualWindow(); }
            internal static bool IsPositioned(Gun gun) { return NativeEnemyGuns.ContainsKey(gun); }
            internal static EnemyGunPose SampleGunPose(AIActor actor) { return SampleEnemyGunPose(actor); }

            internal struct Enemy
            {
                internal readonly int Id;
                private readonly EnemyState value;
                private Enemy(KeyValuePair<int, EnemyState> row) { Id = row.Key; value = row.Value; }
                internal AIActor actor { get { return value.actor; } }
                internal string guid { get { return value.guid; } }
                internal ushort wireId { get { return value.wireId; } }
                internal bool visible { get { return value.visible; } }
                internal bool hittable { get { return value.hittable; } }
                internal bool gunHidden { get { return value.gunHidden; } }
                internal bool handHidden { get { return value.handHidden; } }
                internal uint sampleSeq { get { return value.sampleSeq; } }
                internal byte clipIndex { get { return value.clipIndex; } }
                internal byte shadowSprite { get { return value.shadowSprite; } }
                internal tk2dSpriteAnimator animator { get { return value.animator; } }
                internal EnemyGunPose gunPose { get { return value.gunPose; } }
                internal void ApplyGunPose(EnemyVisualPort host, ReplicaStackView view, bool handVisible)
                { host.owner.ApplyReplicaEnemyGunPose(view, value, handVisible); }
                internal void NeutralizeTouch(EnemyVisualPort host) { host.owner.NeutralizeReplicaTouchDamage(value); }

                internal struct Cursor : System.IDisposable
                {
                    private Dictionary<int, EnemyState>.Enumerator rows;
                    internal Cursor(EtgMultiplayerPlugin owner) { rows = owner.enemyStates.GetEnumerator(); }
                    public Enemy Current { get { return new Enemy(rows.Current); } }
                    public bool MoveNext() { return rows.MoveNext(); }
                    public void Dispose() { rows.Dispose(); }
                }
            }

            public Enemy.Cursor GetEnumerator() { return new Enemy.Cursor(owner); }
        }

        private EnemyVisualPort EnemyVisualHost
        {
            get { return new EtgMultiplayer.EtgMultiplayerPlugin.EnemyVisualPort(this); }
        }

        private void TickReplicaVisualStack(float dt) { visualState.Flow.TickReplicaVisualStack(EnemyVisualHost, dt); }
        private void TickReplicaRenderReassert() { visualState.Flow.TickReplicaRenderReassert(EnemyVisualHost); }
        private void ClearReplicaStackViews() { visualState.Flow.ClearReplicaStackViews(); }

        private void NeutralizeReplicaTouchDamage(EnemyState state)
        {
            if (!IsClient) { replicaTouchSkipHost++; return; }
            visualState.Flow.NeutralizeReplicaTouchDamage(EnemyVisualHost, state.actor, ref state.touchDamageNeutralized,
                ref replicaTouchCalls, ref replicaTouchSkipNoBody);
        }

        private static EnemyGunPose SampleAuthorityWeaponRenderBits(AIActor actor, out bool gunDrawn, out bool handDrawn)
        {
            object unused = null;
            return EtgMultiplayer.EnemyReplicaVisualFlow.SampleAuthorityWeaponRenderBits(actor, false, ref unused, out gunDrawn, out handDrawn);
        }

        private static EnemyGunPose SampleAuthorityWeaponRenderBits(EnemyState state, AIActor actor, out bool gunDrawn, out bool handDrawn)
        {
            if (state == null) return SampleAuthorityWeaponRenderBits(actor, out gunDrawn, out handDrawn);
            return EtgMultiplayer.EnemyReplicaVisualFlow.SampleAuthorityWeaponRenderBits(actor, true, ref state.hostWeaponCache, out gunDrawn, out handDrawn);
        }

        private static List<PlayerHandController> AttachedReplicaHands(AIShooter shooter)
        {
            return EtgMultiplayer.EnemyReplicaVisualFlow.AttachedReplicaHands(shooter);
        }

        private ReplicaHand[] BuildReplicaHands(List<PlayerHandController> hands, ReplicaStackView view)
        {
            return visualState.Flow.BuildReplicaHands(EnemyVisualHost, hands, view);
        }
    }
}
