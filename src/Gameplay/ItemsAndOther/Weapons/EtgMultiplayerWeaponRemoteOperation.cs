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

        // Plan #215 C2.1: the bounded per-slot operation record.  It is rebuilt only from the
        // footer's existing phase / operationId / flags bytes (C1): no wire field, byte or opcode
        // is added and the protocol revision is untouched.  The record exists before a gun can be
        // drawn (the descriptor gate is a drawing gate) and is retired with the slot lease.
        internal sealed class RemoteGunOperation
        {
            public Peer owner;
            public Guid wireSession;
            public uint epoch, originBinding;
            public int slot;
            public byte phase;
            public ushort operationId;
            public byte flags;
            public float ingestedAt;
            public float reloadStartedAt, reloadDuration, reloadEndedAt;
            public float fireStartedAt, fireDeadline, fireCheckAt;
            public bool firePending, fireShotSeen;
            public ushort fireGunId;
            public int emptyGuarded, staleDrops, segments, reloads;

            // At most one timestamp per recent gun, scoped to this slot's owner.
            // Never retain a mutable PlayerShot or its pooled frame.
            internal struct Arrival
            {
                internal PlayerShotOwnerLease lease;
                internal ushort gun;
                internal float at;
                internal bool counted;
            }

            internal readonly Arrival[] arrivals = new Arrival[8];
            internal PlayerShotOwnerLease fireLease;
            private int nextArrival;

            internal bool MatchesFire(Arrival arrival)
            {
                PlayerShotOwnerLease lease = arrival.lease;
                return lease != null && phase == PhaseFire && arrival.gun == fireGunId
                    && fireGunId != NoRemoteGun && slot == lease.slot && owner.originBinding == originBinding
                    && wireSession == lease.session && epoch == lease.epoch && originBinding == lease.binding
                    && owner.remoteGunId == fireGunId && owner.remoteOperationId == operationId
                    && arrival.at >= fireStartedAt - RemoteGunFireSampleWindow && arrival.at <= fireDeadline;
            }

            internal bool AlreadyCounted(Arrival arrival)
            {
                for (int i = 0; i < arrivals.Length; i++)
                    if (arrivals[i].gun == arrival.gun && ReferenceEquals(arrivals[i].lease, arrival.lease)
                        && arrivals[i].counted && arrivals[i].at >= arrival.at) return true;
                return false;
            }

            internal void Remember(Arrival arrival)
            {
                for (int i = 0; i < arrivals.Length; i++)
                {
                    if (arrivals[i].lease == null || arrivals[i].gun != arrival.gun) continue;
                    arrivals[i] = arrival;
                    return;
                }
                arrivals[nextArrival] = arrival;
                nextArrival = (nextArrival + 1) % arrivals.Length;
            }
        }

        // ---- plan #215: receiver-side operation phases ------------------------------------

        // The footer already carries the shooter's phase, its operation segment id and the two
        // edges, so a receiver can rebuild "a fire/reload/charge segment ran from A to B" without
        // adding a byte: this is a local reconstruction gated by the same origin rules as the
        // descriptor.  A footer from a replaced connection, another epoch, another binding or
        // another slot record can never move the record the current body is drawn from.
        private void IngestRemoteGunOperation(Peer peer)
        {
            if (peer == null) return;
            int slot = peer.assignedSlot;
            if (slot < 0 || slot > MaxPeers) return;
            if (!sessionStarted || wireSessionId == Guid.Empty || sessionEpoch == 0) return;
            if (peer.originBinding == 0 || !ReferenceEquals(WeaponOwnerForSlot(slot), peer)) return;
            RemoteGunOperation operation;
            bool current = weaponsState.remoteGunOperations.TryGetValue(slot, out operation) && operation != null
                && ReferenceEquals(operation.owner, peer) && operation.wireSession == wireSessionId
                && operation.epoch == sessionEpoch && operation.originBinding == peer.originBinding;
            if (!current)
            {
                operation = new RemoteGunOperation {
                    owner = peer, wireSession = wireSessionId, epoch = sessionEpoch,
                    originBinding = peer.originBinding, slot = slot
                };
                weaponsState.remoteGunOperations[slot] = operation;
                weaponsState.operationReplay.RecordOperationReset();
                BeginRemoteGunOperation(peer, operation);
                return;
            }
            if (operation.segments == 0)
            {
                BeginRemoteGunOperation(peer, operation);
                return;
            }
            if (peer.remoteOperationId != operation.operationId)
            {
                // The id is the shooter's operation-segment counter (wrap 0 -> 1, see
                // UpdateOperation).  An older id is delayed traffic: counted and dropped, never
                // applied to the current segment surface.
                if (unchecked((short)(peer.remoteOperationId - operation.operationId)) <= 0)
                {
                    operation.staleDrops++;
                    weaponsState.remoteGunOperationStale++;
                    return;
                }
                BeginRemoteGunOperation(peer, operation);
                return;
            }
            // Same segment: only the phase edge and the "previous operation ended" flag can move
            // inside it, and both mean the same thing here - an open reload window is closed.
            if (peer.remotePhase != operation.phase || (peer.remoteOperationFlags & 2) != 0)
            {
                CloseRemoteGunReload(operation);
                if (operation.phase == PhaseFire) ResolveRemoteGunFire(operation);
                operation.phase = peer.remotePhase;
                operation.flags = peer.remoteOperationFlags;
                operation.ingestedAt = Time.unscaledTime;
            }
        }

        private void BeginRemoteGunOperation(Peer peer, RemoteGunOperation operation)
        {
            // A new operation id means the previous segment is over even when its own end edge
            // was lost with a pose sample.
            CloseRemoteGunReload(operation);
            if (operation.phase == PhaseFire) ResolveRemoteGunFire(operation);
            operation.phase = peer.remotePhase;
            operation.operationId = peer.remoteOperationId;
            operation.flags = peer.remoteOperationFlags;
            operation.ingestedAt = Time.unscaledTime;
            operation.segments++;
            weaponsState.remoteGunOperationSegments++;
            if (operation.phase == PhaseReload)
            {
                // Edges come from the wire; the duration is the same gun's local reload time
                // because the owner's reload bonuses are not on the wire.  Presentation only:
                // progress is never a judgement input (plan §I).
                operation.reloadStartedAt = Time.unscaledTime;
                operation.reloadDuration = RemoteGunReloadDuration(peer.remoteGunId);
                operation.reloadEndedAt = 0f;
                operation.reloads++;
                weaponsState.remoteGunReloadWindows++;
            }
            else if (operation.phase == PhaseFire)
            {
                // An empty click never produces a Fire segment: Gun.Attack returns Empty from
                // HandleOutOfAmmo before m_isCurrentlyFiring is set (decompiled Gun.cs:2868-2878),
                // so this segment is where the receiver-side inconsistency diagnostic lives.
                operation.fireGunId = peer.remoteGunId;
                operation.fireShotSeen = false;
                operation.fireStartedAt = Time.unscaledTime;
                operation.fireDeadline = operation.fireStartedAt + RemoteGunFireSampleWindow;
                operation.fireCheckAt = operation.fireStartedAt;
                operation.firePending = true;
                operation.fireLease = null;
                for (int i = 0; i < operation.arrivals.Length; i++)
                {
                    RemoteGunOperation.Arrival arrival = operation.arrivals[i];
                    if (arrival.counted || !operation.MatchesFire(arrival) || !PlayerShotOwnerCurrent(arrival.lease)) continue;
                    operation.arrivals[i].counted = true;
                    operation.fireLease = arrival.lease;
                    operation.fireShotSeen = true;
                    break;
                }
            }
        }

        private void CloseRemoteGunReload(RemoteGunOperation operation)
        {
            if (operation.reloadStartedAt <= 0f || operation.reloadEndedAt >= operation.reloadStartedAt)
                return;
            operation.reloadEndedAt = Time.unscaledTime;
        }

        // Diagnostic only (momus 口径): a Fire phase that arrived without a matching 0x77 shot
        // inside its window is counted and nothing else happens - the product never synthesizes a
        // shot or a muzzle event from a phase; the 0x77 channel is the only fire surface here.
        private void ResolveRemoteGunFire(RemoteGunOperation operation)
        {
            if (!operation.firePending) return;
            operation.firePending = false;
            if (RemoteGunShotSeen(operation)) return;
            operation.emptyGuarded++;
            weaponsState.remoteGunEmptyGuardedSamples++;
        }

        // A first 0x77 may precede its Fire footer and may already be pooled by
        // the first render probe. Both ingestion and the live fallback use the
        // same lease, shell, wire-to-local gun and segment checks.
        private bool LatchRemoteGunShot(PlayerShot shot, RemoteGunOperation probe = null)
        {
            if (shot == null || shot.frame == null || shot.shell || shot.derivedVisual) return false;
            PlayerShotOwnerLease lease = shot.ownerLease;
            int slot = shot.frame.owner;
            // Filter unrelated and old live frames before resolving the owner
            // or mapping a wire id, even with a full teammate shot table.
            if (probe != null && (slot != probe.slot || shot.firstSeen > probe.fireDeadline
                || shot.firstSeen < probe.fireStartedAt - RemoteGunFireSampleWindow)) return false;
            if (lease == null || slot != lease.slot || slot < 0 || slot > MaxPeers
                || lease.owner == null || !PlayerShotOwnerCurrent(lease)
                || lease.session != wireSessionId || lease.epoch != sessionEpoch
                || lease.binding == 0 || lease.binding != lease.owner.originBinding) return false;
            // The host leases 0x77 to peers[handle], but receives the footer on
            // remotePlayers[slot]. PlayerShotOwnerCurrent authenticates the former;
            // join the latter by the same slot and live binding, not object identity.
            Peer body = WeaponOwnerForSlot(slot);
            if (body == null || body.originBinding != lease.binding
                || (probe != null && !ReferenceEquals(probe.owner, body))) return false;
            ushort gun = FromWireGunId(shot.frame.template);
            if (gun == NoRemoteGun) return false;
            RemoteGunOperation operation = probe;
            if (operation == null && (!weaponsState.remoteGunOperations.TryGetValue(slot, out operation)
                || operation == null || !ReferenceEquals(operation.owner, body)
                || operation.wireSession != lease.session || operation.epoch != lease.epoch
                || operation.originBinding != lease.binding))
            {
                // No pose yet. Seed only the slot lease, never a synthetic phase.
                operation = new RemoteGunOperation {
                    slot = slot, owner = body, wireSession = lease.session,
                    epoch = lease.epoch, originBinding = lease.binding
                };
                weaponsState.remoteGunOperations[slot] = operation;
                weaponsState.operationReplay.RecordOperationReset();
            }
            if (operation.segments != 0 && body.remoteOperationId != operation.operationId) return false;
            RemoteGunOperation.Arrival arrival = new RemoteGunOperation.Arrival {
                lease = lease, gun = gun, at = shot.firstSeen
            };
            if (probe != null)
            {
                if (!operation.MatchesFire(arrival) || operation.AlreadyCounted(arrival)) return false;
                arrival.counted = true;
            }
            else if (operation.firePending && operation.MatchesFire(arrival))
            {
                operation.fireShotSeen = true;
                operation.fireLease = lease;
                arrival.counted = true;
            }
            operation.Remember(arrival);
            return arrival.counted;
        }

        private bool RemoteGunShotSeen(RemoteGunOperation operation)
        {
            if (operation.fireShotSeen)
            {
                operation.fireShotSeen = false;
                PlayerShotOwnerLease lease = operation.fireLease;
                operation.fireLease = null;
                // The next footer can already have changed the peer's operation
                // when resolving this segment. Validate the lease, not the new id.
                if (PlayerShotOwnerCurrent(lease)) return true;
            }
            try
            {
                foreach (KeyValuePair<ulong, PlayerShot> pair in teammateShots)
                    if (LatchRemoteGunShot(pair.Value, operation)) return true;
            }
            catch (Exception) { }
            return false;
        }

        private float RemoteGunReloadDuration(ushort gunId)
        {
            try
            {
                GunVisualResource resource = ResolveGunVisual(gunId);
                Gun gun = resource != null ? resource.nativeGun : null;
                return gun != null && gun.AdjustedReloadTime > 0f ? gun.AdjustedReloadTime : 0f;
            }
            catch (Exception) { return 0f; }
        }

        // ---- #218 reload casings/clips ---------------------------------------------------
        // The footer only reports "a reload operation started" (phase + operation id); the
        // native reload coroutine (decompiled/Gun.cs:5069-5132) then waits until the reload
        // animation reaches reloadShellLaunchFrame / reloadClipLaunchFrame to eject
        // shellsToLaunchOnReload shells / clipsToLaunchOnReload clips from the prefab's
        // Casing / Clip attach points.  These rebuild that from the gun resource the footer
        // names. Bind both hands to the actual slot incarnation. Rebuilding a
        // visual is not a new reload; a new floor or binding can reuse the id.
        internal sealed class RemoteReloadOrigin
        {
            public Peer owner;
            public uint binding, epoch;
            public Guid wire;
            public int floor;
            public ushort primaryOp, secondaryOp, primaryGun, secondaryGun, secondaryRevision;
        }

        // Reserve before concatenating any fields, including the coroutine's context.
        private bool TakeRemoteReloadLog()
        {
            if (!verboseLogs || weaponsState.remoteReloadLogs >= RemoteReloadLogLimit) return false;
            float now = Time.unscaledTime;
            if (now - weaponsState.remoteReloadLogAt < RemoteReloadLogSeconds) return false;
            weaponsState.remoteReloadLogAt = now;
            weaponsState.remoteReloadLogs++;
            return true;
        }

        private static string RemoteReloadContext(int slot, ushort operation, ushort gunId,
            int shellCount, int shellFrame, int clipCount, int clipFrame)
        {
            return " slot=" + slot + " op=" + operation + " gun=" + gunId
                + " nS=" + shellCount + " frameS=" + shellFrame
                + " nC=" + clipCount + " frameC=" + clipFrame;
        }

        // Momus #4: the same reload phase can carry a second operation (an interrupt that
        // starts a new reload without an idle sample in between), so a routine locked to the
        // previous operation id has to retire instead of racing the new one.
        private bool RemoteReloadRoutineCurrent(int slot, RemoteReloadOrigin origin,
            ushort gunId, ushort operation, bool secondary, ushort revision)
        {
            Peer peer = origin.owner;
            if (!ReferenceEquals(weaponsState.remoteReloadOrigins[slot], origin)
                || !ReferenceEquals(WeaponOwnerForSlot(slot), peer)
                || !ReloadSceneRoutineCurrent(origin.epoch, origin.wire, origin.floor, slot, origin.binding))
                return false;
            if (secondary)
            {
                RemoteSecondarySample sample;
                RemoteWeaponDescriptor descriptor = DescriptorFor(slot);
                return descriptor != null && descriptor.secondaryGunId == gunId && descriptor.equipmentRevision == revision
                    && origin.secondaryOp == operation && origin.secondaryGun == gunId
                    && weaponsState.remoteSecondarySamples.TryGetValue(slot, out sample) && sample.Matches(descriptor)
                    && sample.phase == PhaseReload && sample.operationId == operation;
            }
            return origin.primaryOp == operation && origin.primaryGun == gunId
                && peer.remotePhase == PhaseReload && peer.remoteGunId == gunId
                && peer.remoteOperationId == operation;
        }

        private void StartRemoteReloadCasings(int slot, Peer peer, bool secondary = false,
            ushort overrideGunId = NoRemoteGun, ushort overrideOperation = 0)
        {
            if (!sessionStarted || peer == null || peer.originBinding == 0
                || !ReferenceEquals(WeaponOwnerForSlot(slot), peer)) return;
            ushort gunId = secondary ? overrideGunId : peer.remoteGunId;
            ushort operation = secondary ? overrideOperation : peer.remoteOperationId;
            if (operation == 0) return;
            RemoteReloadOrigin origin = weaponsState.remoteReloadOrigins[slot];
            int floor = IsClient ? myFloor : hostFloorCounter;
            if (origin == null || !ReferenceEquals(origin.owner, peer) || origin.binding != peer.originBinding
                || origin.epoch != sessionEpoch || origin.wire != wireSessionId || origin.floor != floor)
            {
                weaponsState.remoteReloadOrigins[slot] = origin = new RemoteReloadOrigin {
                    owner = peer, binding = peer.originBinding, epoch = sessionEpoch, wire = wireSessionId, floor = floor
                };
            }
            if (secondary)
            {
                RemoteWeaponDescriptor descriptor = DescriptorFor(slot);
                RemoteSecondarySample sample;
                if (!weaponsState.remoteSecondarySamples.TryGetValue(slot, out sample) || !sample.Matches(descriptor)
                    || descriptor.secondaryGunId != gunId || sample.operationId != operation) return;
                if (origin.secondaryOp == operation && origin.secondaryGun == gunId
                    && origin.secondaryRevision == descriptor.equipmentRevision) return;
                origin.secondaryRevision = descriptor.equipmentRevision;
                origin.secondaryOp = operation;
                origin.secondaryGun = gunId;
            }
            else
            {
                if (origin.primaryOp == operation && origin.primaryGun == gunId) return;
                origin.primaryOp = operation;
                origin.primaryGun = gunId;
            }
            Gun gun = pickupWireMap != null ? pickupWireMap.ShadowGun(gunId) : null;
            GameObject shellPrefab = gun != null ? gun.shellCasing : null;
            GameObject clipPrefab = gun != null ? gun.clipObject : null;
            int shellCount = gun != null ? gun.shellsToLaunchOnReload : 0;
            int shellFrame = gun != null ? gun.reloadShellLaunchFrame : 0;
            int clipCount = gun != null ? gun.clipsToLaunchOnReload : 0;
            int clipFrame = gun != null ? gun.reloadClipLaunchFrame : 0;
            bool wantShell = shellCount > 0 && shellPrefab != null;
            bool wantClip = clipCount > 0 && clipPrefab != null;
            if (!wantShell && !wantClip)
            {
                // Gun 2 (clipsToLaunchOnReload = 1 but clipObject is null) and gun 51 (all
                // zero) land here: their configured reload ejects nothing, and that is N/A
                // with config, not a missing effect.
                weaponsState.remoteReloadNoConfig++;
                if (TakeRemoteReloadLog())
                    LogBoth("[casing] reload slot=" + slot + " op=" + operation + " gun=" + gunId
                        + " nS=" + shellCount + " frameS=" + shellFrame
                        + " nC=" + clipCount + " frameC=" + clipFrame
                        + " wantS=0 wantC=0 cause=no-config");
                return;
            }
            bool fpsFallback;
            // The native coroutine plays emptyReloadAnimation only when it is set and the gun
            // is empty; the footer has no empty/half bit, so reloadAnimation is the primary
            // (momus note: 2/38/51 have no emptyReloadAnimation, so T1 has no difference).
            string clipName = gun != null && !string.IsNullOrEmpty(gun.reloadAnimation)
                ? gun.reloadAnimation : gun != null ? gun.emptyReloadAnimation : null;
            float fps = RemoteGunClipFps(gun, clipName, out fpsFallback);
            // The footer is sampled at the pose rate (20Hz by default) and the reload started
            // somewhere inside the last sampling interval: half an interval is subtracted so
            // the debris leaves roughly when the native one did, bounded below by zero.
            float sampleHalf = 0.5f / Mathf.Max(cfgSendRateHz.Value, 1f);
            float shellDelay = wantShell ? Mathf.Max(0f, shellFrame / fps - sampleHalf) : 0f;
            float clipDelay = wantClip ? Mathf.Max(0f, clipFrame / fps - sampleHalf) : 0f;
            if (TakeRemoteReloadLog())
                LogBoth("[casing] reload slot=" + slot + " op=" + operation + " gun=" + gunId
                    + " nS=" + shellCount + " frameS=" + shellFrame
                    + " nC=" + clipCount + " frameC=" + clipFrame
                    + " wantS=" + (wantShell ? "1" : "0") + " wantC=" + (wantClip ? "1" : "0")
                    + " fps=" + fps + " delayS=" + shellDelay + " delayC=" + clipDelay
                    + " fpsFallback=" + (fpsFallback ? "true" : "false"));
            StartCoroutine(RemoteReloadCasingRoutine(slot, origin, gunId, operation,
                shellPrefab, wantShell ? shellCount : 0, shellFrame, shellDelay,
                clipPrefab, wantClip ? clipCount : 0, clipFrame, clipDelay, secondary, origin.secondaryRevision));
        }

        private IEnumerator RemoteReloadCasingRoutine(int slot, RemoteReloadOrigin origin, ushort gunId, ushort operation,
            GameObject shellPrefab, int shellCount, int shellFrame, float shellDelay,
            GameObject clipPrefab, int clipCount, int clipFrame, float clipDelay, bool secondary, ushort revision)
        {
            Peer peer = origin.owner;
            bool shellDone = shellPrefab == null || shellCount <= 0;
            bool clipDone = clipPrefab == null || clipCount <= 0;
            string shellMount = "none", clipMount = "none";
            bool shellFallback = false, clipFallback = false;
            float elapsed = 0f;
            while (!shellDone || !clipDone)
            {
                yield return null;
                elapsed += BraveTime.DeltaTime;
                RemoteSecondarySample secSample = default(RemoteSecondarySample);
                if (secondary) weaponsState.remoteSecondarySamples.TryGetValue(slot, out secSample);
                if (!RemoteReloadRoutineCurrent(slot, origin, gunId, operation, secondary, revision))
                {
                    weaponsState.operationReplay.RecordReloadCancelSkip();
                    if (TakeRemoteReloadLog())
                        LogBoth("[casing] reload cancel"
                            + RemoteReloadContext(slot, operation, gunId, shellCount, shellFrame, clipCount, clipFrame)
                            + " cancel=" + weaponsState.operationReplay.CancelSkips
                            + " phase=" + (secondary ? secSample.phase : peer.remotePhase));
                    yield break;
                }
                float aimAngle = (secondary ? secSample.angle : peer.remoteGunAngle) * 360f / 65535f;
                if (!shellDone && elapsed >= shellDelay)
                {
                    Vector3 position;
                    if (!RemoteCasingWorldPosition(slot, gunId, "Casing", aimAngle,
                            out position, out shellMount, out shellFallback, secondary))
                    {
                        weaponsState.operationReplay.RecordReloadCancelSkip();
                        if (TakeRemoteReloadLog())
                            LogBoth("[casing] reload cancel"
                                + RemoteReloadContext(slot, operation, gunId, shellCount, shellFrame, clipCount, clipFrame)
                                + " cancel=" + weaponsState.operationReplay.CancelSkips
                                + " cause=no-mount");
                        yield break;
                    }
                    for (int i = 0; i < shellCount; i++) SpawnRemoteShellCasing(shellPrefab, position, aimAngle);
                    weaponsState.remoteReloadShells += shellCount;
                    shellDone = true;
                }
                if (!clipDone && elapsed >= clipDelay)
                {
                    Vector3 position;
                    if (!RemoteCasingWorldPosition(slot, gunId, "Clip", aimAngle,
                            out position, out clipMount, out clipFallback, secondary))
                    {
                        weaponsState.operationReplay.RecordReloadCancelSkip();
                        if (TakeRemoteReloadLog())
                            LogBoth("[casing] reload cancel"
                                + RemoteReloadContext(slot, operation, gunId, shellCount, shellFrame, clipCount, clipFrame)
                                + " cancel=" + weaponsState.operationReplay.CancelSkips
                                + " cause=no-mount");
                        yield break;
                    }
                    for (int i = 0; i < clipCount; i++) SpawnRemoteReloadClip(clipPrefab, position, aimAngle);
                    weaponsState.remoteReloadClips += clipCount;
                    clipDone = true;
                }
            }
            if (TakeRemoteReloadLog())
                LogBoth("[casing] reload spawn"
                    + RemoteReloadContext(slot, operation, gunId, shellCount, shellFrame, clipCount, clipFrame)
                    + " shells=" + weaponsState.remoteReloadShells
                    + " clips=" + weaponsState.remoteReloadClips + " mountS=" + shellMount
                    + " fallbackS=" + (shellFallback ? "true" : "false")
                    + " mountC=" + clipMount + " fallbackC=" + (clipFallback ? "true" : "false"));
        }

        // Native SpawnClipAtPosition: position.WithZ(-0.05f), then DebrisObject.Trigger
        // ((0,-1,0), 0.25f) (decompiled/Gun.cs:3513-3538).
        private void SpawnRemoteReloadClip(GameObject prefab, Vector3 position, float angle)
        {
            if (prefab == null) return;
            GameObject go = SpawnManager.SpawnDebris(prefab, position.WithZ(-0.05f),
                Quaternion.Euler(0f, 0f, angle));
            if (go == null) return;
            DebrisObject debris = go.GetComponent<DebrisObject>();
            if (debris == null) return;
            debris.Trigger(new Vector3(0f, -1f, 0f), 0.25f);
        }

        // Gun.HandleAimRotation's own mirror rule, hysteresis included: the sprite flips to the
        // mirrored form once the quantised aim passes 105 degrees and back below 75.  Reproducing
        // the rule (instead of a single threshold) is what keeps a gun aimed straight up or down
        // from flickering between its two forms.
        private static bool MirrorGun(bool mirrored, float angle)
        {
            if (!mirrored && Mathf.Abs(BrakeAngle180(angle)) > 105f) return true;
            if (mirrored && Mathf.Abs(BrakeAngle180(angle)) < 75f) return false;
            return mirrored;
        }

        private static float BrakeAngle180(float angle)
        {
            angle = angle % 360f;
            if (angle > 180f) angle -= 360f;
            if (angle < -180f) angle += 360f;
            return angle;
        }

        // Plan #215 C2.3 (after the drawing gates): the descriptor gate has accepted this peer,
        // so read the operation record the same sample describes.  Reload progress and the
        // fire-phase check stay presentation-side bookkeeping - no sprite sample is changed, no
        // shot is synthesized, and the gun keeps drawing exactly what the shooter's game drew.
        private void ConsumeRemoteGunOperation(Peer peer)
        {
            if (peer == null) return;
            int slot = peer.assignedSlot;
            RemoteGunOperation operation;
            if (!weaponsState.remoteGunOperations.TryGetValue(slot, out operation) || operation == null) return;
            if (!ReferenceEquals(operation.owner, peer) || operation.wireSession != wireSessionId
                || operation.epoch != sessionEpoch || operation.originBinding != peer.originBinding)
            {
                // The same identity gate that keeps a descriptor current retires an operation
                // record: a replaced owner never inherits the previous segment.
                weaponsState.remoteGunOperations.Remove(slot);
                weaponsState.operationReplay.RecordOperationReset();
                return;
            }
            if (!operation.firePending) return;
            // Diagnostic only: probe immediately, then at most twice more before the
            // mandatory final scan on deadline/phase change, regardless of render rate.
            float now = Time.unscaledTime;
            if (now >= operation.fireDeadline) ResolveRemoteGunFire(operation);
            else if (now >= operation.fireCheckAt)
            {
                operation.fireCheckAt = now + 0.1f;
                if (RemoteGunShotSeen(operation)) operation.firePending = false;
            }
        }

        // The same lease rule the visual prune applies, for records that never got an object:
        // an operation without a live body (or with a replaced owner/session/binding) is an
        // orphan and must not survive its slot.
        private void PruneRemoteGunOperations()
        {
            weaponsState.scratchGunSlots.Clear();
            foreach (KeyValuePair<int, RemoteGunOperation> kv in weaponsState.remoteGunOperations)
            {
                Peer owner = WeaponOwnerForSlot(kv.Key);
                GameObject ghost;
                if (owner == null || !ghosts.TryGetValue(kv.Key, out ghost) || ghost == null
                    || !ReferenceEquals(kv.Value.owner, owner)
                    || kv.Value.wireSession != wireSessionId || kv.Value.epoch != sessionEpoch
                    || kv.Value.originBinding != owner.originBinding) weaponsState.scratchGunSlots.Add(kv.Key);
            }
            for (int i = 0; i < weaponsState.scratchGunSlots.Count; i++)
                if (weaponsState.remoteGunOperations.Remove(weaponsState.scratchGunSlots[i])) weaponsState.operationReplay.RecordOperationReset();
        }

        // Plan 11.3 phase witness: what the receiver believes the held weapon is doing, and the
        // operation id that belief belongs to.  Read by the fixture as independent evidence.
        internal string DescribeRemotePhase(int slot)
        {
            Peer peer;
            int id = -1;
            foreach (KeyValuePair<int, Peer> kv in remotePlayers)
            {
                if (kv.Value.assignedSlot != slot) continue;
                peer = kv.Value;
                id = kv.Key;
                return "phase=" + peer.remotePhase + " op=" + peer.remoteOperationId + " flags="
                    + peer.remoteOperationFlags + DescribeRemoteGunOperation(slot);
            }
            return "phase=none peer=" + id;
        }

        // Plan #215 C2.3 observer surface: the operation segment this end rebuilt from the
        // footer's phase/opId/flags, plus the locally derived reload window and the diagnostic
        // counters.  Read by the fixture as independent evidence; no product gate reads it.
        private string DescribeRemoteGunOperation(int slot)
        {
            RemoteGunOperation operation;
            if (!weaponsState.remoteGunOperations.TryGetValue(slot, out operation) || operation == null)
                return " opstate=none";
            float progress = 0f;
            if (operation.reloadStartedAt > 0f)
            {
                float end = operation.reloadEndedAt >= operation.reloadStartedAt
                    ? operation.reloadEndedAt : Time.unscaledTime;
                progress = operation.reloadDuration > 0f
                    ? Mathf.Clamp01((end - operation.reloadStartedAt) / operation.reloadDuration) : 0f;
            }
            return " opstate=seg" + operation.segments
                + ":op" + operation.operationId + ":phase" + operation.phase + ":flags" + operation.flags
                + ":rld" + operation.reloads + ":" + progress.ToString("F2", CultureInfo.InvariantCulture)
                + ":fire" + (operation.firePending ? 1 : 0)
                + ":empty" + operation.emptyGuarded + ":stale" + operation.staleDrops
                + ":at" + (operation.ingestedAt > 0f
                    ? Mathf.RoundToInt((Time.unscaledTime - operation.ingestedAt) * 1000f) : -1);
        }
    }
}
