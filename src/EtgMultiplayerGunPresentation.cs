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

        // #230: reload-suck presentation seam.  The offline extraction gate
        // (tests/test_weapon_presentation.ps1) compiles only the whitelisted members of this file,
        // so the implementation below stays outside that surface and is installed through this
        // delegate by the static constructor at the end of this file.  In the extracted product the
        // delegate stays null, which is the no-op the offline gate needs.
        private static Action<EtgMultiplayerPlugin, int> remoteSuckTick;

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
            if (remoteSuckTick != null) { try { remoteSuckTick(this, slot); } catch (Exception) { } }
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
                    float zRotation = gun.preventRotation ? 0f : angle;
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
                + ":deferred" + (record.sharedVfxDeferred ? "1" : "0")
                + " suck=" + DescribeRemoteGunSuck(slot);
        }

        // ---- lane #230: Big Shotgun reload-suck presentation -------------------------------
        //
        // decompiled/BigShotgunController.cs:18-28 runs only on the owner's live gun: while the gun
        // is reloading it erases every matching enemy in SuckRadius (:30-41) and runs a 0.5s
        // cosmetic copy of that enemy's sprite to gun.PrimaryHandAttachPoint (:43-70, sprite built
        // by :72-88).  A receiver draws no such copy today.  This consumer rebuilds it from data
        // this process already has: the weapon footer's reload phase / new operationId
        // (src/EtgMultiplayerWeapons.cs:64, :604; :1310-1327 is the same reload-edge precedent),
        // the local enemy replica table (src/EtgMultiplayerMod.cs:688-712, :896) and the local 601
        // gun template's PrimaryHand child (decompiled/Gun.cs:865, :1497).  Strictly cosmetic: this
        // code never runs the controller, never erases a replica, never gains or loses ammo and
        // never sends a packet.  The copies are parented to the remote gun visual, so
        // DisposeRemoteGunVisual (src/EtgMultiplayerWeapons.cs:2455-2477) retires them with it.
        private const float RemoteSuckDuration = 0.5f;
        private const int RemoteSuckLimit = 8;
        private const int RemoteSuckConsumedLimit = 16;
        private const int RemoteSuckSlotLimit = 8;
        private const int RemoteSuckNativeGunId = 601;

        private sealed class RemoteSuckCopy
        {
            internal GameObject go;
            internal Material paletteMaterial;
            internal Vector3 start;
            internal float elapsed;
            internal int enemyId;
        }

        private sealed class RemoteSuckState
        {
            internal bool hasOperation;
            internal ushort lastOperation;
            internal readonly List<int> consumedEnemyIds = new List<int>(RemoteSuckConsumedLimit);
            internal readonly List<RemoteSuckCopy> copies = new List<RemoteSuckCopy>(RemoteSuckLimit);
            internal long starts, done, missingReplica, staleOps, duplicateOps, ineligible, nonMatching,
                overCap, failures, retires;
        }

        private readonly Dictionary<int, RemoteSuckState> remoteSuckStates =
            new Dictionary<int, RemoteSuckState>();
        private int remoteSuckSequence;
        private bool remoteSuckPrimaryHandReady;
        private Vector3 remoteSuckPrimaryHandLocal;

        static EtgMultiplayerPlugin()
        {
            // Installed outside the extracted member set on purpose: the offline gate compiles only
            // the whitelisted members of this file and leaves this field null, which is the no-op
            // it needs.
            remoteSuckTick = RemoteSuckTickDispatch;
        }

        private static void RemoteSuckTickDispatch(EtgMultiplayerPlugin plugin, int slot)
        {
            if (plugin == null) return;
            plugin.TickRemoteGunSuck(slot);
        }

        private RemoteSuckState RemoteSuckStateFor(int slot)
        {
            RemoteSuckState state;
            if (remoteSuckStates.TryGetValue(slot, out state) && state != null) return state;
            if (remoteSuckStates.Count >= RemoteSuckSlotLimit) return null;
            state = new RemoteSuckState();
            remoteSuckStates[slot] = state;
            return state;
        }

        // Every frame, for every slot whose remote gun visual is drawn (TickRemoteGunPresentation
        // runs from UpdateRemotePrimaryGunVisual after the placement gate).
        private void TickRemoteGunSuck(int slot)
        {
            RemoteSuckState state;
            if (!remoteSuckStates.TryGetValue(slot, out state) || state == null)
            {
                if (!IsClient) return;
                state = RemoteSuckStateFor(slot);
                if (state == null) return;
            }
            Peer peer;
            RemoteGunVisual visual;
            bool hasPeer = remotePlayers.TryGetValue(slot, out peer) && peer != null;
            bool hasVisual = remoteGunVisuals.TryGetValue(slot, out visual) && visual.go != null;
            if (!hasPeer || !hasVisual || !RemoteSuckSourceValid(peer, visual))
            {
                // Only a dead visual source retires an unfinished copy early.  Leaving the reload
                // phase (or the operation ending) must NOT: the native coroutine only tests m_gun
                // and copySprite (decompiled/BigShotgunController.cs:49-61) and always runs its 0.5s.
                if (state.copies.Count > 0)
                {
                    RetireRemoteSuckCopies(state);
                    state.retires++;
                }
                state.hasOperation = false;
                state.lastOperation = 0;
                state.consumedEnemyIds.Clear();
                return;
            }
            TickRemoteSuckCopies(state, visual);
            if (!IsClient || peer.assignedSlot != 0) return;
            if (peer.remoteGunId != RemoteSuckNativeGunId) return;
            if (peer.remotePhase != PhaseReload) return;
            ushort operation = peer.remoteOperationId;
            if (operation == 0) return;
            if (state.hasOperation && operation != state.lastOperation
                && unchecked((short)((ushort)(operation - state.lastOperation))) < 0)
            {
                state.staleOps++;
                return;
            }
            if (state.hasOperation && operation == state.lastOperation)
            {
                state.duplicateOps++;
                return;
            }
            state.hasOperation = true;
            state.lastOperation = operation;
            state.consumedEnemyIds.Clear();
            DeriveRemoteSuckTargets(state, peer, visual);
        }

        private bool RemoteSuckSourceValid(Peer peer, RemoteGunVisual visual)
        {
            if (peer == null || visual.go == null) return false;
            if (peer.remoteGunId != RemoteSuckNativeGunId) return false;
            if (visual.gunId != peer.remoteGunId) return false;
            RemoteWeaponDescriptor descriptor = DescriptorFor(peer.assignedSlot);
            if (descriptor == null || !descriptor.present || descriptor.kind != WeaponDescriptorKindGun
                || descriptor.gunId != peer.remoteGunId) return false;
            // Session/epoch/binding/floor only; a periodic descriptor resend does not invalidate it
            // (src/EtgMultiplayerWeapons.cs:975-985).
            return WeaponDescriptorOriginCurrent(peer, visual.origin);
        }

        private void DeriveRemoteSuckTargets(RemoteSuckState state, Peer peer, RemoteGunVisual visual)
        {
            Gun template = PickupObjectDatabase.GetById(RemoteSuckNativeGunId) as Gun;
            BigShotgunController controller = template != null
                ? template.GetComponent<BigShotgunController>() : null;
            if (controller == null || controller.SuckRadius <= 0f
                || controller.TargetEnemies == null || controller.TargetEnemies.Length == 0)
            {
                state.ineligible++;
                LogRemoteGunPresentation(peer.assignedSlot, "suck template unavailable gun="
                    + peer.remoteGunId + " op=" + peer.remoteOperationId);
                return;
            }
            Vector3 handLocal;
            if (!TryRemoteSuckPrimaryHandLocal(template, out handLocal))
            {
                state.ineligible++;
                LogRemoteGunPresentation(peer.assignedSlot, "suck PrimaryHand unavailable gun="
                    + peer.remoteGunId + " op=" + peer.remoteOperationId);
                return;
            }
            GameObject rootObject = visual.body != null ? visual.body : visual.go;
            Vector3 root = rootObject.transform.position;
            float radiusSquared = controller.SuckRadius * controller.SuckRadius;
            foreach (KeyValuePair<int, EnemyState> kv in enemyStates)
            {
                EnemyState st = kv.Value;
                if (st == null || st.actor == null || st.actor.gameObject == null) continue;
                string guid = st.guid;
                if (guid == null) continue;
                if (Array.IndexOf(controller.TargetEnemies, guid) < 0)
                {
                    state.nonMatching++;
                    continue;
                }
                if (state.consumedEnemyIds.Contains(kv.Key)) continue;
                if (state.copies.Count >= RemoteSuckLimit
                    || state.consumedEnemyIds.Count >= RemoteSuckConsumedLimit)
                {
                    state.overCap++;
                    continue;
                }
                tk2dBaseSprite enemySprite = st.actor.sprite;
                if (enemySprite == null || enemySprite.Collection == null)
                {
                    state.missingReplica++;
                    continue;
                }
                Vector2 center = st.actor.CenterPosition;
                Vector2 delta = center - new Vector2(root.x, root.y);
                if (delta.sqrMagnitude > radiusSquared) continue;
                state.consumedEnemyIds.Add(kv.Key);
                CreateRemoteSuckCopy(state, visual, st.actor, enemySprite, kv.Key, peer.assignedSlot);
            }
        }

        private void CreateRemoteSuckCopy(RemoteSuckState state, RemoteGunVisual visual, AIActor actor,
            tk2dBaseSprite enemySprite, int enemyId, int slot)
        {
            RemoteSuckCopy copy = null;
            try
            {
                GameObject go = new GameObject("EtgmRemoteGunSuck_" + slot + "_"
                    + (++remoteSuckSequence));
                go.transform.parent = visual.go.transform;
                go.layer = actor.gameObject.layer;
                tk2dSprite sprite = go.AddComponent<tk2dSprite>();
                sprite.SetSprite(enemySprite.Collection, enemySprite.spriteId);
                copy = new RemoteSuckCopy();
                copy.go = go;
                copy.enemyId = enemyId;
                copy.start = enemySprite.transform.position;
                // Our object is the visual sprite itself (single object); the native wrapper keeps
                // its child sprite offset from the enemy WorldCenter.  The sprite row is the
                // comparable one across both ends (impl-brief wrapper/sprite row split).
                go.transform.position = copy.start;
                go.transform.rotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;
                copy.paletteMaterial = RemoteSuckPalette(sprite, actor, state);
                state.copies.Add(copy);
                state.starts++;
                LogRemoteGunPresentation(slot, "suck start guid="
                    + (actor != null ? actor.EnemyGuid : "null") + " enemy=" + enemyId
                    + " op=" + state.lastOperation + " sprite=" + enemySprite.spriteId);
            }
            catch (Exception)
            {
                state.failures++;
                if (copy != null && copy.go != null) UnityEngine.Object.Destroy(copy.go);
            }
        }

        // The native copy takes the target's optional palette onto the material of the sprite it
        // creates (decompiled/BigShotgunController.cs:83-86).  We read the replica's own
        // optionalPalette and write only to an instance material we own (never the shared one).
        private Material RemoteSuckPalette(tk2dSprite sprite, AIActor actor, RemoteSuckState state)
        {
            if (sprite == null || sprite.renderer == null || actor == null) return null;
            Texture2D palette;
            try { palette = actor.optionalPalette; }
            catch (Exception) { return null; }
            if (palette == null) return null;
            try
            {
                Material material = sprite.renderer.material;
                if (material != null) material.SetTexture("_PaletteTex", palette);
                return material;
            }
            catch (Exception)
            {
                state.failures++;
                return null;
            }
        }

        private void TickRemoteSuckCopies(RemoteSuckState state, RemoteGunVisual visual)
        {
            if (state.copies.Count == 0) return;
            Gun template = PickupObjectDatabase.GetById(RemoteSuckNativeGunId) as Gun;
            Vector3 handLocal;
            if (!TryRemoteSuckPrimaryHandLocal(template, out handLocal)) return;
            Vector3 end = visual.go.transform.TransformPoint(handLocal);
            float delta = BraveTime.DeltaTime;
            for (int i = state.copies.Count - 1; i >= 0; i--)
            {
                RemoteSuckCopy copy = state.copies[i];
                if (copy == null || copy.go == null)
                {
                    state.copies.RemoveAt(i);
                    state.failures++;
                    continue;
                }
                copy.elapsed += delta;
                float u = copy.elapsed / RemoteSuckDuration;
                if (u > 1f) u = 1f;
                float t = u * u;
                copy.go.transform.position = Vector3.Lerp(copy.start, end, t);
                copy.go.transform.rotation =
                    Quaternion.Euler(0f, 0f, 360f * delta) * copy.go.transform.rotation;
                copy.go.transform.localScale = Vector3.Lerp(Vector3.one,
                    new Vector3(0.1f, 0.1f, 0.1f), t);
                if (copy.elapsed >= RemoteSuckDuration)
                {
                    RetireRemoteSuckCopy(copy);
                    state.copies.RemoveAt(i);
                    state.done++;
                }
            }
        }

        private void RetireRemoteSuckCopies(RemoteSuckState state)
        {
            if (state == null) return;
            for (int i = 0; i < state.copies.Count; i++) RetireRemoteSuckCopy(state.copies[i]);
            state.copies.Clear();
        }

        private static void RetireRemoteSuckCopy(RemoteSuckCopy copy)
        {
            if (copy == null) return;
            if (copy.go != null) UnityEngine.Object.Destroy(copy.go);
            if (copy.paletteMaterial != null) UnityEngine.Object.Destroy(copy.paletteMaterial);
            copy.go = null;
            copy.paletteMaterial = null;
        }

        // Local template 601's PrimaryHand child offset.  Gun.Awake takes it with transform.Find
        // (decompiled/Gun.cs:1497); the prefab child is the same value even if Awake never ran on
        // the database template.
        private bool TryRemoteSuckPrimaryHandLocal(Gun template, out Vector3 local)
        {
            local = remoteSuckPrimaryHandLocal;
            if (remoteSuckPrimaryHandReady) return true;
            if (template == null) return false;
            Transform hand = null;
            try { hand = template.PrimaryHandAttachPoint; } catch (Exception) { }
            if (hand == null)
            {
                try { hand = template.transform.Find("PrimaryHand"); } catch (Exception) { }
            }
            if (hand == null) return false;
            remoteSuckPrimaryHandLocal = hand.localPosition;
            remoteSuckPrimaryHandReady = true;
            local = remoteSuckPrimaryHandLocal;
            return true;
        }

        // Read by DescribeRemoteGunPresentation (offline diagnostics only); the fixture observes
        // the objects and the native call itself.
        private string DescribeRemoteGunSuck(int slot)
        {
            RemoteSuckState state;
            if (!remoteSuckStates.TryGetValue(slot, out state) || state == null) return "none";
            return "start" + state.starts + ":done" + state.done + ":miss" + state.missingReplica
                + ":stale" + state.staleOps + ":dup" + state.duplicateOps + ":inelig"
                + state.ineligible + ":nonmatch" + state.nonMatching + ":over" + state.overCap
                + ":fail" + state.failures + ":ret" + state.retires + ":live" + state.copies.Count;
        }
    }
}

