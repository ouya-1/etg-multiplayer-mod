using System;
using System.Collections.Generic;
using UnityEngine;

// Ticket #222 (gun-sync/beam-switch): the receiver-side lifetime of the *continuous* gun
// muzzle presentation.  The remote gun visual is a single tk2dSprite re-sprited from each
// footer sample; it has no consumer for the native continuous muzzle flash pool
// (Gun.usesContinuousMuzzleFlash / Gun.muzzleFlashEffects, decompiled/Gun.cs:238-241) and no
// consumer for the loop sound the native gun starts on the first shoot of a beam operation
// (decompiled/Gun.cs:3943-3955) and stops when that operation ends
// (decompiled/Gun.cs:3172-3176, :4840-4844).
//
// This file rebuilds those two effects locally from data the receiver already has: the weapon
// footer's phase/operation/flags (src/EtgMultiplayerWeapons.cs:848-853), the 0x14 descriptor's
// muzzle anchor (src/EtgMultiplayerWeapons.cs:609) and the native gun resource resolved by
// ResolveGunVisual.  It adds no message, no field and no wire change.
//
// One presentation is keyed by (slot, operation id).  Fire state can restore a missing
// continuous muzzle pool; flags&1 starts audio once.  A phase other than Fire, a gun change,
// an invalidated descriptor origin or a different current operation ends the presentation.  Only
// the operation that is actually active can be retired, so a late stop of the previous
// operation cannot kill the next one.
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const float RemoteGunPresentationLogSeconds = 5f;
        private const int RemoteGunPresentationLimit = 8;

        // One remote slot's continuous-muzzle presentation.  The record outlives a single
        // operation on purpose: lastOperation/lastStartOperation are what make a reordered
        // footer (UDP) or a duplicated start a no-op instead of a second spawn/post.
        private sealed class RemoteGunPresentation
        {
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
            internal GameObject audio;
            internal bool audioRegistered;
            internal bool audioPosted;
            internal uint playingId;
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
        private RemoteGunPresentation RemoteGunPresentationRecord(int slot)
        {
            RemoteGunPresentation record;
            if (remoteGunPresentations.TryGetValue(slot, out record) && record != null) return record;
            if (remoteGunPresentations.Count >= RemoteGunPresentationLimit) return null;
            record = new RemoteGunPresentation();
            remoteGunPresentations[slot] = record;
            return record;
        }

        private void LogRemoteGunPresentation(int slot, string message)
        {
            float last;
            if (remoteGunPresentationLogAt.TryGetValue(slot, out last)
                && Time.unscaledTime - last < RemoteGunPresentationLogSeconds) return;
            remoteGunPresentationLogAt[slot] = Time.unscaledTime;
            LogBoth("REMOTE-GUN-LOOP slot=" + slot + " " + message);
        }

        // The native continuous muzzle flash is spawned once per firing operation and destroyed
        // only when the operation ends (Gun.HandleShootEffects / Gun.CeaseAttack / Gun.ClearBeams,
        // decompiled/Gun.cs:3292-3320, :3172-3187, :4816-4845).  This is the receiver equivalent,
        // driven by the current phase and operation the footer already carries.
        private void TickRemoteGunPresentation(int slot, Peer peer, RemoteWeaponDescriptor descriptor,
            RemoteGunVisual visual)
        {
            if (peer == null || visual.go == null) return;
            try
            {
                RemoteGunPresentation record = RemoteGunPresentationRecord(slot);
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
                    else if (!WeaponDescriptorOriginCurrent(peer, visual.origin)) reason = "descriptor-invalid";
                    else if (operation != record.operationId) reason = "operation-changed";
                    if (reason == null)
                        UpdateRemoteGunPresentationAnchor(record, descriptor, visual);
                    // Only the active operation is retired here; an older operation's stop was
                    // already filtered by the stale-operation check above.
                    else RetireRemoteGunPresentation(slot, reason);
                }
                if ((flags & FlagFireCaptured) != 0)
                {
                    if (!record.sharedVfxDeferred)
                    {
                        record.sharedVfxDeferred = true;
                        record.sharedPoolSkips++;
                        LogRemoteGunPresentation(slot, "vfx deferred to captured replay gun=" + peer.remoteGunId
                            + " op=" + operation + " flags=" + flags);
                    }
                    if (record.muzzlePool != null)
                    {
                        try { record.muzzlePool.DestroyAll(); }
                        catch (Exception) { record.failures++; }
                        record.muzzlePool = null;
                        record.sharedPoolLateRetires++;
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
                    if (!gunVisualResources.TryGetValue(peer.remoteGunId, out resource)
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
                LogRemoteGunPresentation(slot, "tick failed: " + e.GetType().Name + " " + e.Message);
            }
        }

        // Keep the loop emitter on the muzzle the way the native gun's own game object moves with
        // the hand; the VFX children follow the gun visual through their parent transform.
        private void UpdateRemoteGunPresentationAnchor(RemoteGunPresentation record,
            RemoteWeaponDescriptor descriptor, RemoteGunVisual visual)
        {
            if (record.audio == null) return;
            Vector3 muzzle = RemoteGunMuzzlePosition(descriptor, visual);
            record.audio.transform.position = muzzle;
            if (!record.audioRegistered) return;
            try { AkSoundEngine.SetObjectPosition(record.audio, record.audio.transform); }
            catch (Exception) { record.failures++; }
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
                LogRemoteGunPresentation(slot, "skip no-native-gun gun=" + peer.remoteGunId + " op=" + operation);
                return;
            }
            ProjectileModule module = null;
            try { module = gun.DefaultModule; }
            catch (Exception) { }
            if (module == null || module.shootStyle != ProjectileModule.ShootStyle.Beam)
            {
                // Non-beam guns are deliberately out of this ticket's scope: their per-shot muzzle
                // flash is not a continuous loop the receiver has to retire.
                record.ineligible++;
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
            // The native beam's first shoot posts the shot event once per operation and its
            // CeaseAttack/ClearBeams posts the loop stop; the same start/stop pair is what this
            // presentation reproduces, independent of isAudioLoop (that flag only latches the
            // *repeated* per-shot audio, which a beam never reaches, decompiled/Gun.cs:3943-3955).
            bool audioEnabled = false;
            try { audioEnabled = GameManager.AUDIO_ENABLED; }
            catch (Exception) { }
            Vector3 muzzlePosition = RemoteGunMuzzlePosition(descriptor, visual);
            GameObject emitter = null;
            bool registered = false, posted = false;
            uint playingId = 0;
            if (startEdge && audioEnabled)
            {
                try
                {
                    emitter = new GameObject("EtgmRemoteGunAudio_" + slot);
                    if (visual.go != null) emitter.transform.parent = visual.go.transform;
                    emitter.transform.position = muzzlePosition;
                    registered = AkSoundEngine.RegisterGameObj(emitter) == AKRESULT.AK_Success;
                    if (!registered)
                    {
                        UnityEngine.Object.Destroy(emitter);
                        emitter = null;
                    }
                    else
                    {
                        // Player gun audio moves with the hand; the native AkGameObj does the same
                        // every frame for the local player's gun.
                        AkSoundEngine.SetObjectPosition(emitter, emitter.transform);
                        if (!string.IsNullOrEmpty(gun.gunSwitchGroup))
                            AkSoundEngine.SetSwitch("WPN_Guns", gun.gunSwitchGroup, emitter);
                        playingId = AkSoundEngine.PostEvent("Play_WPN_gun_shot_01", emitter);
                        posted = true;
                    }
                }
                catch (Exception)
                {
                    if (emitter != null)
                    {
                        try { if (registered) AkSoundEngine.UnregisterGameObj(emitter); }
                        catch (Exception) { }
                        UnityEngine.Object.Destroy(emitter);
                        emitter = null;
                    }
                    registered = false;
                    posted = false;
                    playingId = 0;
                    record.failures++;
                }
            }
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
            if (pool == null && emitter == null)
            {
                if (record.muzzlePool == null && record.audio == null)
                {
                    record.ineligible++;
                    LogRemoteGunPresentation(slot, "skip no-effect gun=" + peer.remoteGunId
                        + " beam=1 continuous=" + (wantsVfx ? "1" : "0") + " audio=" + (audioEnabled ? "1" : "0"));
                }
                return;
            }
            record.active = true;
            record.gunId = peer.remoteGunId;
            record.operationId = operation;
            if (pool != null) record.muzzlePool = pool;
            if (startEdge)
            {
                record.audio = emitter;
                record.audioRegistered = registered;
                record.audioPosted = posted;
                record.playingId = playingId;
            }
            record.starts++;
            LogRemoteGunPresentation(slot, "start gun=" + record.gunId + " op=" + operation
                + " vfx=" + (vfxSpawned ? "1" : "0") + " audio=" + (posted ? "1" : "0")
                + " playingId=" + playingId + " loop=" + (gun.isAudioLoop ? "1" : "0")
                + " switch=" + (gun.gunSwitchGroup != null ? gun.gunSwitchGroup : ""));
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
            try
            {
                if (record.audio != null)
                {
                    if (record.audioRegistered)
                    {
                        try
                        {
                            if (record.audioPosted && record.playingId != 0)
                                AkSoundEngine.StopPlayingID(record.playingId);
                        }
                        catch (Exception) { record.failures++; }
                        try
                        {
                            if (record.audioPosted)
                                AkSoundEngine.PostEvent("Stop_WPN_gun_loop_01", record.audio);
                        }
                        catch (Exception) { record.failures++; }
                        try { AkSoundEngine.UnregisterGameObj(record.audio); }
                        catch (Exception) { record.failures++; }
                    }
                    UnityEngine.Object.Destroy(record.audio);
                }
            }
            catch (Exception) { record.failures++; }
            record.muzzlePool = null;
            record.audio = null;
            record.audioRegistered = false;
            record.audioPosted = false;
            record.playingId = 0;
            record.retirements++;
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

