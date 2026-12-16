using System;
using System.Collections.Generic;
using UnityEngine;

// Ticket #222 (gun-sync/beam-switch): the receiver-side lifetime of the *continuous* gun
// muzzle presentation.  The remote gun visual is a single tk2dSprite re-sprited from each
// footer sample; it has no consumer for the native continuous muzzle flash pool
// (Gun.usesContinuousMuzzleFlash / Gun.muzzleFlashEffects, decompiled/Gun.cs:238-241).
// This file rebuilds only the continuous muzzle effect locally from data the receiver already has: the weapon
// footer's phase/operation/flags (src/EtgMultiplayerWeapons.cs:848-853), the 0x14 descriptor's
// muzzle anchor (src/EtgMultiplayerWeapons.cs:609) and the native gun resource resolved by
// ResolveGunVisual.  It adds no message, no field and no wire change.
//
// One presentation is keyed by (slot owner, binding, run, operation id). Fire state can restore a missing
// continuous muzzle pool. A phase other than Fire, a gun change,
// an invalidated descriptor origin or a different current operation ends the presentation.  Only
// the operation that is actually active can be retired, so a late stop of the previous
// operation cannot kill the next one.
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const float RemoteGunPresentationLogSeconds = 5f;
        private const int RemoteGunPresentationLimit = 8;

        // One remote slot's continuous-muzzle presentation. The record outlives a single
        // operation on purpose: lastOperation/lastStartOperation make a reordered footer (UDP)
        // or duplicated start a no-op instead of a second VFX spawn.
        private sealed class RemoteGunPresentation
        {
            internal Peer owner;
            internal uint binding, epoch;
            internal Guid wireSession;
            internal bool active;
            internal ushort gunId;
            internal ushort operationId;
            internal ushort lastOperation;
            internal ushort lastStartOperation;
            internal bool hasOperation;
            // The wrapper pool owns only the objects this file spawned.  VFXPool/VFXComplex keep
            // their spawned list in the complex instance, so a fresh VFXComplex around the native
            // VFXObject[] array spawns into a list the native pool cannot see; DestroyAll on that
            // wrapper therefore never reaches the local player's own muzzle flash pool of the same
            // gun (decompiled/VFXComplex.cs:93-107).
            internal VFXPool muzzlePool;
            // #217 互斥守卫 (b): this operation's continuous pool was left to the captured replay,
            // and the counters that make the decision visible in the bounded log/Describe line.
            internal bool sharedVfxDeferred;
            internal long starts, retirements, duplicateStarts, staleOperations, ineligible, failures;
            internal long sharedPoolSkips, sharedPoolLateRetires;
        }

        private readonly Dictionary<int, RemoteGunPresentation> remoteGunPresentations =
            new Dictionary<int, RemoteGunPresentation>();
        private readonly Dictionary<int, float> remoteGunPresentationLogAt =
            new Dictionary<int, float>();

        // One record per remote slot is the working set; the cap is only a hard stop so a bug
        // cannot leak objects per slot.
        private bool GunPresentationOwnerCurrent(RemoteGunPresentation record, Peer peer)
        {
            return peer != null && ReferenceEquals(record.owner, peer) && record.binding == peer.originBinding
                && record.wireSession == wireSessionId && record.epoch == sessionEpoch;
        }

        private void ReleaseRemoteGunPresentation(int slot)
        {
            RetireRemoteGunPresentation(slot, "owner-changed");
            remoteGunPresentations.Remove(slot);
            remoteGunPresentationLogAt.Remove(slot);
        }

        private RemoteGunPresentation RemoteGunPresentationRecord(int slot, Peer peer)
        {
            RemoteGunPresentation record;
            if (remoteGunPresentations.TryGetValue(slot, out record))
            {
                if (GunPresentationOwnerCurrent(record, peer)) return record;
                ReleaseRemoteGunPresentation(slot);
            }
            if (remoteGunPresentations.Count >= RemoteGunPresentationLimit) return null;
            record = new RemoteGunPresentation {
                owner = peer, binding = peer.originBinding, wireSession = wireSessionId, epoch = sessionEpoch
            };
            remoteGunPresentations[slot] = record;
            return record;
        }

        private bool TakeRemoteGunPresentationLog(int slot)
        {
            if (!verboseLogs) return false;
            float now = Time.unscaledTime;
            float last;
            if (remoteGunPresentationLogAt.TryGetValue(slot, out last)
                && now - last < RemoteGunPresentationLogSeconds) return false;
            remoteGunPresentationLogAt[slot] = now;
            return true;
        }

        private void LogRemoteGunPresentation(int slot, string message)
        {
            LogBoth("REMOTE-GUN-LOOP slot=" + slot + " " + message);
        }

        // The native continuous muzzle flash is spawned once per firing operation and destroyed
        // only when the operation ends (Gun.HandleShootEffects / Gun.CeaseAttack / Gun.ClearBeams,
        // decompiled/Gun.cs:3292-3320, :3172-3187, :4816-4845).  This is the receiver equivalent,
        // driven by the current phase and operation the footer already carries.
        private void TickRemoteGunPresentation(int slot, Peer peer, RemoteWeaponDescriptor descriptor,
            RemoteGunVisual visual)
        {
            // A delayed visual cannot take the slot back or advance its new owner's watermark.
            if (visual.go == null || !WeaponDescriptorOriginCurrent(peer, visual.origin)) return;
            try
            {
                RemoteGunPresentation record = RemoteGunPresentationRecord(slot, peer);
                if (record == null) return;
                byte flags = peer.remoteOperationFlags;
                ushort operation = peer.remoteOperationId;
                if (operation != 0)
                {
                    if (record.hasOperation && operation != record.lastOperation
                        && unchecked((short)((ushort)(operation - record.lastOperation))) < 0)
                    {
                        // A reordered footer from an older operation must not retire the current
                        // one, and its flags must not start anything either.
                        record.staleOperations++;
                        if (TakeRemoteGunPresentationLog(slot))
                            LogRemoteGunPresentation(slot, "stale op=" + operation + " last=" + record.lastOperation);
                        return;
                    }
                    if (!record.hasOperation || operation != record.lastOperation)
                    {
                        record.hasOperation = true;
                        record.lastOperation = operation;
                        record.sharedVfxDeferred = false;
                    }
                }
                if (record.active)
                {
                    string reason = null;
                    if (peer.remotePhase != PhaseFire) reason = "phase-ended";
                    else if (peer.remoteGunId != record.gunId) reason = "gun-changed";
                    else if (operation != record.operationId) reason = "operation-changed";
                    // Only the active operation is retired here; an older operation's stop was
                    // already filtered by the stale-operation check above.
                    if (reason != null) RetireRemoteGunPresentation(slot, reason);
                }
                if ((flags & FlagFireCaptured) != 0)
                {
                    if (!record.sharedVfxDeferred)
                    {
                        record.sharedVfxDeferred = true;
                        record.sharedPoolSkips++;
                        if (TakeRemoteGunPresentationLog(slot))
                            LogRemoteGunPresentation(slot, "vfx deferred to captured replay gun=" + peer.remoteGunId
                                + " op=" + operation + " flags=" + flags);
                    }
                    if (record.muzzlePool != null)
                    {
                        try { record.muzzlePool.DestroyAll(); }
                        catch (Exception) { record.failures++; }
                        record.muzzlePool = null;
                        record.sharedPoolLateRetires++;
                        if (TakeRemoteGunPresentationLog(slot))
                            LogRemoteGunPresentation(slot, "vfx late-retire gun=" + peer.remoteGunId
                                + " op=" + operation + " flags=" + flags);
                    }
                }
                if (operation == 0) return;
                if (peer.remotePhase != PhaseFire) return;
                if (peer.remoteGunId == NoRemoteGun || peer.remoteGunId != visual.gunId) return;
                if (descriptor == null || !descriptor.present || descriptor.kind != WeaponDescriptorKindGun
                    || descriptor.gunId != peer.remoteGunId) return;
                if (!WeaponDescriptorOriginCurrent(peer, visual.origin)) return;
                bool startEdge = (flags & 1) != 0 && operation != record.lastStartOperation;
                if ((flags & 1) != 0 && !startEdge) record.duplicateStarts++;
                if (!startEdge)
                {
                    if (record.muzzlePool != null || record.sharedVfxDeferred) return;
                    GunVisualResource resource;
                    if (!weaponsState.gunVisualResources.TryGetValue(peer.remoteGunId, out resource)
                        || resource.nativeGun == null || !resource.nativeGun.usesContinuousMuzzleFlash) return;
                    ProjectileModule module = resource.nativeGun.DefaultModule;
                    if (module == null || module.shootStyle != ProjectileModule.ShootStyle.Beam) return;
                    VFXPool source = resource.nativeGun.muzzleFlashEffects;
                    if (source == null || source.type == VFXPoolType.None || source.effects == null) return;
                    bool hasEffects = false;
                    for (int group = 0; group < source.effects.Length; group++)
                    {
                        VFXComplex complex = source.effects[group];
                        if (complex == null || complex.effects == null || complex.effects.Length == 0) continue;
                        hasEffects = true;
                        break;
                    }
                    if (!hasEffects) return;
                }
                StartRemoteGunPresentation(slot, peer, descriptor, visual, record, operation, startEdge);
            }
            catch (Exception e)
            {
                RemoteGunPresentation record;
                if (remoteGunPresentations.TryGetValue(slot, out record) && record != null) record.failures++;
                if (TakeRemoteGunPresentationLog(slot))
                    LogRemoteGunPresentation(slot, "tick failed: " + e.GetType().Name + " " + e.Message);
            }
        }

        private void StartRemoteGunPresentation(int slot, Peer peer, RemoteWeaponDescriptor descriptor,
            RemoteGunVisual visual, RemoteGunPresentation record, ushort operation, bool startEdge)
        {
            if (startEdge) record.lastStartOperation = operation;
            Gun gun = null;
            GunVisualResource resource = ResolveGunVisual(peer.remoteGunId);
            if (resource != null) gun = resource.nativeGun;
            if (gun == null)
            {
                // A mod gun resolved from its atlas hash has no native Gun on this end: there is
                // no module, shoot style or pool to rebuild from.  Counted, not guessed.
                record.ineligible++;
                if (TakeRemoteGunPresentationLog(slot))
                    LogRemoteGunPresentation(slot, "skip no-native-gun gun=" + peer.remoteGunId + " op=" + operation);
                return;
            }
            bool hasBeamModule = false;
            try
            {
                ProjectileModule module = gun.DefaultModule;
                if (module != null && module.shootStyle == ProjectileModule.ShootStyle.Beam)
                {
                    hasBeamModule = true;
                }
                else if (gun.IsTrickGun && gun.alternateVolley != null && gun.alternateVolley.projectiles != null)
                {
                    for (int i = 0; i < gun.alternateVolley.projectiles.Count; i++)
                    {
                        ProjectileModule altMod = gun.alternateVolley.projectiles[i];
                        if (altMod != null && altMod.shootStyle == ProjectileModule.ShootStyle.Beam)
                        {
                            hasBeamModule = true;
                            break;
                        }
                    }
                }
            }
            catch (Exception) { }
            if (!hasBeamModule)
            {
                // Non-Beam continuous roots belong to the captured per-hand VFX lease in Weapons.
                // Starting a second loop here would give the same muzzle two owners.
                record.ineligible++;
                if (TakeRemoteGunPresentationLog(slot))
                    LogRemoteGunPresentation(slot, "skip non-beam gun=" + peer.remoteGunId + " op=" + operation);
                return;
            }
            bool wantsVfx = false;
            try { wantsVfx = record.muzzlePool == null && !record.sharedVfxDeferred && gun.usesContinuousMuzzleFlash; }
            catch (Exception) { }
            VFXPool pool = null;
            if (wantsVfx)
            {
                try { pool = CreateRemoteMuzzlePool(gun.muzzleFlashEffects); }
                catch (Exception) { pool = null; }
            }
            Vector3 muzzlePosition = RemoteGunMuzzlePosition(descriptor, visual);
            bool vfxSpawned = false;
            if (pool != null)
            {
                try
                {
                    float angle = peer.remoteGunAngle * 360f / 65535f;
                    float zRotation = gun.preventRotation ? 0f : BrakeAngle180(angle);
                    pool.SpawnAtPosition(muzzlePosition, zRotation,
                        visual.go != null ? visual.go.transform : null,
                        Vector2.zero, Vector2.zero, -0.05f, true);
                    vfxSpawned = true;
                }
                catch (Exception)
                {
                    record.failures++;
                    try { pool.DestroyAll(); }
                    catch (Exception) { }
                    pool = null;
                }
            }
            if (pool == null)
            {
                if (record.muzzlePool == null)
                {
                    record.ineligible++;
                    if (TakeRemoteGunPresentationLog(slot))
                        LogRemoteGunPresentation(slot, "skip no-effect gun=" + peer.remoteGunId
                            + " beam=1 continuous=" + (wantsVfx ? "1" : "0"));
                }
                return;
            }
            record.active = true;
            record.gunId = peer.remoteGunId;
            record.operationId = operation;
            if (pool != null) record.muzzlePool = pool;
            record.starts++;
            if (TakeRemoteGunPresentationLog(slot))
                LogRemoteGunPresentation(slot, "start gun=" + record.gunId + " op=" + operation
                    + " vfx=" + (vfxSpawned ? "1" : "0"));
        }

        private void RetireRemoteGunPresentation(int slot, string reason)
        {
            RemoteGunPresentation record;
            if (!remoteGunPresentations.TryGetValue(slot, out record) || record == null || !record.active) return;
            record.active = false;
            try
            {
                if (record.muzzlePool != null) record.muzzlePool.DestroyAll();
            }
            catch (Exception) { record.failures++; }
            record.muzzlePool = null;
            record.retirements++;
            if (TakeRemoteGunPresentationLog(slot))
                LogRemoteGunPresentation(slot, "retire " + reason + " gun=" + record.gunId + " op=" + record.operationId);
        }

        private void RetireAllRemoteGunPresentations(string reason)
        {
            if (remoteGunPresentations.Count == 0) return;
            List<int> slots = new List<int>(remoteGunPresentations.Keys);
            for (int i = 0; i < slots.Count; i++) RetireRemoteGunPresentation(slots[i], reason);
            remoteGunPresentations.Clear();
            remoteGunPresentationLogAt.Clear();
        }

        // The muzzle anchor the descriptor publishes is the source's barrel position relative to
        // the character root at its sample; the footer's mirror decision is the same one the
        // remote gun sprite already uses (src/EtgMultiplayerWeapons.cs:860-865), and the native
        // game mirrors the barrel/muzzle offsets when the sprite flips (decompiled/Gun.cs:1876-1901).
        // The -0.1 z offset and the aim z rotation are the native HandleShootEffects values
        // (decompiled/Gun.cs:3294-3296, :3315).
        private static Vector3 RemoteGunMuzzlePosition(RemoteWeaponDescriptor descriptor, RemoteGunVisual visual)
        {
            Vector3 root = visual.body != null ? visual.body.transform.position : visual.go.transform.position;
            Vector2 muzzle = descriptor != null ? descriptor.muzzleAnchor : Vector2.zero;
            if (visual.mirrored) muzzle.y = -muzzle.y;
            if (muzzle.sqrMagnitude < 1e-4f)
                return new Vector3(visual.go.transform.position.x, visual.go.transform.position.y,
                    visual.go.transform.position.z - 0.1f);
            return new Vector3(root.x + muzzle.x, root.y + muzzle.y, visual.go.transform.position.z - 0.1f);
        }

        private static VFXPool CreateRemoteMuzzlePool(VFXPool source)
        {
            if (source == null || source.type == VFXPoolType.None || source.effects == null) return null;
            List<VFXComplex> wrappers = new List<VFXComplex>();
            for (int i = 0; i < source.effects.Length; i++)
            {
                VFXComplex native = source.effects[i];
                if (native == null || native.effects == null || native.effects.Length == 0) continue;
                VFXComplex wrapper = new VFXComplex();
                wrapper.effects = native.effects;
                wrappers.Add(wrapper);
            }
            if (wrappers.Count == 0) return null;
            VFXPool pool = new VFXPool();
            pool.type = source.type;
            pool.effects = wrappers.ToArray();
            return pool;
        }

        // Read by offline diagnostics only; the fixture observes the native calls themselves.
        internal string DescribeRemoteGunPresentation(int slot)
        {
            RemoteGunPresentation record;
            if (!remoteGunPresentations.TryGetValue(slot, out record) || record == null) return "gunloop=none";
            return "gunloop=" + (record.active ? "on" : "off") + " gun=" + record.gunId
                + " op=" + record.operationId + " starts=" + record.starts
                + " retires=" + record.retirements + " dup=" + record.duplicateStarts
                + " stale=" + record.staleOperations + " skip=" + record.ineligible
                + " fail=" + record.failures
                + " shared=skip" + record.sharedPoolSkips + ":late" + record.sharedPoolLateRetires
                + ":deferred" + (record.sharedVfxDeferred ? "1" : "0");
        }

    }
}

