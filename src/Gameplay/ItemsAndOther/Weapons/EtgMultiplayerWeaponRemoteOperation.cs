using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text;
using Dungeonator;
using HarmonyLib;
using UnityEngine;
using Host = EtgMultiplayer.EtgMultiplayerPlugin.RemoteGunPlaybackHost;
using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer;
using PlayerShotOwnerLease = EtgMultiplayer.EtgMultiplayerPlugin.PlayerShotOwnerLease;
using NetworkProjectile = EtgMultiplayer.EtgMultiplayerPlugin.NetworkProjectile;
using RemoteGunOperation = EtgMultiplayer.EtgMultiplayerPlugin.RemoteGunOperation;
using RemoteReloadOrigin = EtgMultiplayer.EtgMultiplayerPlugin.RemoteReloadOrigin;
using RemoteSecondarySample = EtgMultiplayer.EtgMultiplayerPlugin.RemoteSecondarySample;
using RemoteWeaponDescriptor = EtgMultiplayer.EtgMultiplayerPlugin.RemoteWeaponDescriptor;
using GunVisualResource = EtgMultiplayer.EtgMultiplayerPlugin.GunVisualResource;

namespace EtgMultiplayer
{
    internal static class RemoteGunOperationPlayback
    {
        // ---- plan #215: receiver-side operation phases ------------------------------------

        // The footer already carries the shooter's phase, its operation segment id and the two
        // edges, so a receiver can rebuild "a fire/reload/charge segment ran from A to B" without
        // adding a byte: this is a local reconstruction gated by the same origin rules as the
        // descriptor.  A footer from a replaced connection, another epoch, another binding or
        // another slot record can never move the record the current body is drawn from.
        internal static void IngestRemoteGunOperation(Host host, Peer peer)
        {
            if (peer == null) return;
            int slot = peer.assignedSlot;
            if (slot < 0 || slot > EtgMultiplayerPlugin.MaxPeers) return;
            if (!host.Started || host.Session == Guid.Empty || host.Epoch == 0) return;
            if (peer.originBinding == 0 || !ReferenceEquals(host.Owner(slot), peer)) return;
            RemoteGunOperation operation;
            bool current = host.State.remoteGunOperations.TryGetValue(slot, out operation) && operation != null
                && ReferenceEquals(operation.owner, peer) && operation.wireSession == host.Session
                && operation.epoch == host.Epoch && operation.originBinding == peer.originBinding;
            if (!current)
            {
                operation = new RemoteGunOperation {
                    owner = peer, wireSession = host.Session, epoch = host.Epoch,
                    originBinding = peer.originBinding, slot = slot
                };
                host.State.remoteGunOperations[slot] = operation;
                host.State.operationReplay.RecordOperationReset();
                BeginRemoteGunOperation(host, peer, operation);
                return;
            }
            if (operation.segments == 0)
            {
                BeginRemoteGunOperation(host, peer, operation);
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
                    host.State.remoteGunOperationStale++;
                    return;
                }
                BeginRemoteGunOperation(host, peer, operation);
                return;
            }
            // Same segment: only the phase edge and the "previous operation ended" flag can move
            // inside it, and both mean the same thing here - an open reload window is closed.
            if (peer.remotePhase != operation.phase || (peer.remoteOperationFlags & 2) != 0)
            {
                CloseRemoteGunReload(operation);
                if (operation.phase == Host.Fire) ResolveRemoteGunFire(host, operation);
                operation.phase = peer.remotePhase;
                operation.flags = peer.remoteOperationFlags;
                operation.ingestedAt = Time.unscaledTime;
            }
        }

        private static void BeginRemoteGunOperation(Host host, Peer peer, RemoteGunOperation operation)
        {
            // A new operation id means the previous segment is over even when its own end edge
            // was lost with a pose sample.
            CloseRemoteGunReload(operation);
            if (operation.phase == Host.Fire) ResolveRemoteGunFire(host, operation);
            operation.phase = peer.remotePhase;
            operation.operationId = peer.remoteOperationId;
            operation.flags = peer.remoteOperationFlags;
            operation.ingestedAt = Time.unscaledTime;
            operation.segments++;
            host.State.remoteGunOperationSegments++;
            if (operation.phase == Host.Reload)
            {
                // Edges come from the wire; the duration is the same gun's local reload time
                // because the owner's reload bonuses are not on the wire.  Presentation only:
                // progress is never a judgement input (plan §I).
                operation.reloadStartedAt = Time.unscaledTime;
                operation.reloadDuration = RemoteGunReloadDuration(host, peer.remoteGunId);
                operation.reloadEndedAt = 0f;
                operation.reloads++;
                host.State.remoteGunReloadWindows++;
            }
            else if (operation.phase == Host.Fire)
            {
                // An empty click never produces a Fire segment: Gun.Attack returns Empty from
                // HandleOutOfAmmo before m_isCurrentlyFiring is set (decompiled Gun.cs:2868-2878),
                // so this segment is where the receiver-side inconsistency diagnostic lives.
                operation.fireGunId = peer.remoteGunId;
                operation.fireShotSeen = false;
                operation.fireStartedAt = Time.unscaledTime;
                operation.fireDeadline = operation.fireStartedAt + Host.FireWindow;
                operation.fireCheckAt = operation.fireStartedAt;
                operation.firePending = true;
                operation.fireLease = null;
                for (int i = 0; i < operation.arrivals.Length; i++)
                {
                    RemoteGunOperation.Arrival arrival = operation.arrivals[i];
                    if (arrival.counted || !operation.MatchesFire(arrival) || !host.LeaseCurrent(arrival.lease)) continue;
                    operation.arrivals[i].counted = true;
                    operation.fireLease = arrival.lease;
                    operation.fireShotSeen = true;
                    break;
                }
            }
        }

        private static void CloseRemoteGunReload(RemoteGunOperation operation)
        {
            if (operation.reloadStartedAt <= 0f || operation.reloadEndedAt >= operation.reloadStartedAt)
                return;
            operation.reloadEndedAt = Time.unscaledTime;
        }

        // Diagnostic only (momus 口径): a Fire phase that arrived without a matching 0x77 shot
        // inside its window is counted and nothing else happens - the product never synthesizes a
        // shot or a muzzle event from a phase; the 0x77 channel is the only fire surface here.
        private static void ResolveRemoteGunFire(Host host, RemoteGunOperation operation)
        {
            if (!operation.firePending) return;
            operation.firePending = false;
            if (RemoteGunShotSeen(host, operation)) return;
            operation.emptyGuarded++;
            host.State.remoteGunEmptyGuardedSamples++;
        }

        // A first 0x77 may precede its Fire footer and may already be pooled by
        // the first render probe. Both ingestion and the live fallback use the
        // same lease, shell, wire-to-local gun and segment checks.
        internal static bool LatchRemoteGunShot(Host host, PlayerShotOwnerLease lease, NetworkProjectile frame,
            float firstSeen, RemoteGunOperation probe)
        {
            int slot = frame.owner;
            // Filter unrelated and old live frames before resolving the owner
            // or mapping a wire id, even with a full teammate shot table.
            if (probe != null && (slot != probe.slot || firstSeen > probe.fireDeadline
                || firstSeen < probe.fireStartedAt - Host.FireWindow)) return false;
            if (lease == null || slot != lease.slot || slot < 0 || slot > EtgMultiplayerPlugin.MaxPeers
                || lease.owner == null || !host.LeaseCurrent(lease)
                || lease.session != host.Session || lease.epoch != host.Epoch
                || lease.binding == 0 || lease.binding != lease.owner.originBinding) return false;
            // The host leases 0x77 to peers[handle], but receives the footer on
            // remotePlayers[slot]. host.LeaseCurrent authenticates the former;
            // join the latter by the same slot and live binding, not object identity.
            Peer body = host.Owner(slot);
            if (body == null || body.originBinding != lease.binding
                || (probe != null && !ReferenceEquals(probe.owner, body))) return false;
            ushort gun = host.LocalGun(frame.template);
            if (gun == EtgMultiplayerPlugin.NoRemoteGun) return false;
            RemoteGunOperation operation = probe;
            if (operation == null && (!host.State.remoteGunOperations.TryGetValue(slot, out operation)
                || operation == null || !ReferenceEquals(operation.owner, body)
                || operation.wireSession != lease.session || operation.epoch != lease.epoch
                || operation.originBinding != lease.binding))
            {
                // No pose yet. Seed only the slot lease, never a synthetic phase.
                operation = new RemoteGunOperation {
                    slot = slot, owner = body, wireSession = lease.session,
                    epoch = lease.epoch, originBinding = lease.binding
                };
                host.State.remoteGunOperations[slot] = operation;
                host.State.operationReplay.RecordOperationReset();
            }
            if (operation.segments != 0 && body.remoteOperationId != operation.operationId) return false;
            RemoteGunOperation.Arrival arrival = new RemoteGunOperation.Arrival {
                lease = lease, gun = gun, at = firstSeen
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

        internal static bool RemoteGunShotSeen(Host host, RemoteGunOperation operation)
        {
            if (operation.fireShotSeen)
            {
                operation.fireShotSeen = false;
                PlayerShotOwnerLease lease = operation.fireLease;
                operation.fireLease = null;
                // The next footer can already have changed the peer's operation
                // when resolving this segment. Validate the lease, not the new id.
                if (host.LeaseCurrent(lease)) return true;
            }
            try
            {
                return host.ProbeShots(operation);
            }
            catch (Exception) { return false; }
        }

        private static float RemoteGunReloadDuration(Host host, ushort gunId)
        {
            try
            {
                GunVisualResource resource = host.Visual(gunId);
                Gun gun = resource != null ? resource.nativeGun : null;
                return gun != null && gun.AdjustedReloadTime > 0f ? gun.AdjustedReloadTime : 0f;
            }
            catch (Exception) { return 0f; }
        }

        // Reserve before concatenating any fields, including the coroutine's context.
        internal static bool TakeRemoteReloadLog(Host host)
        {
            if (!host.Verbose || host.State.remoteReloadLogs >= Host.LogLimit) return false;
            float now = Time.unscaledTime;
            if (now - host.State.remoteReloadLogAt < Host.LogSeconds) return false;
            host.State.remoteReloadLogAt = now;
            host.State.remoteReloadLogs++;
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
        private static bool RemoteReloadRoutineCurrent(Host host, int slot, RemoteReloadOrigin origin,
            ushort gunId, ushort operation, bool secondary, ushort revision)
        {
            Peer peer = origin.owner;
            if (!ReferenceEquals(host.State.remoteReloadOrigins[slot], origin)
                || !ReferenceEquals(host.Owner(slot), peer)
                || !host.ReloadSceneCurrent(slot, origin))
                return false;
            if (secondary)
            {
                RemoteSecondarySample sample;
                RemoteWeaponDescriptor descriptor = host.Descriptor(slot);
                return descriptor != null && descriptor.secondaryGunId == gunId && descriptor.equipmentRevision == revision
                    && origin.secondaryOp == operation && origin.secondaryGun == gunId
                    && host.State.remoteSecondarySamples.TryGetValue(slot, out sample) && sample.Matches(descriptor)
                    && sample.phase == Host.Reload && sample.operationId == operation;
            }
            return origin.primaryOp == operation && origin.primaryGun == gunId
                && peer.remotePhase == Host.Reload && peer.remoteGunId == gunId
                && peer.remoteOperationId == operation;
        }

        internal static void StartRemoteReloadCasings(Host host, int slot, Peer peer, bool secondary,
            ushort overrideGunId, ushort overrideOperation)
        {
            if (!host.Started || peer == null || peer.originBinding == 0
                || !ReferenceEquals(host.Owner(slot), peer)) return;
            ushort gunId = secondary ? overrideGunId : peer.remoteGunId;
            ushort operation = secondary ? overrideOperation : peer.remoteOperationId;
            if (operation == 0) return;
            RemoteReloadOrigin origin = host.State.remoteReloadOrigins[slot];
            int floor = host.Floor;
            if (origin == null || !ReferenceEquals(origin.owner, peer) || origin.binding != peer.originBinding
                || origin.epoch != host.Epoch || origin.wire != host.Session || origin.floor != floor)
            {
                host.State.remoteReloadOrigins[slot] = origin = new RemoteReloadOrigin {
                    owner = peer, binding = peer.originBinding, epoch = host.Epoch, wire = host.Session, floor = floor
                };
            }
            if (secondary)
            {
                RemoteWeaponDescriptor descriptor = host.Descriptor(slot);
                RemoteSecondarySample sample;
                if (!host.State.remoteSecondarySamples.TryGetValue(slot, out sample) || !sample.Matches(descriptor)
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
            Gun gun = host.ShadowGun(gunId);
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
                host.State.remoteReloadNoConfig++;
                if (TakeRemoteReloadLog(host))
                    host.Log("[casing] reload slot=" + slot + " op=" + operation + " gun=" + gunId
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
            float fps = Host.ClipFps(gun, clipName, out fpsFallback);
            // The footer is sampled at the pose rate (20Hz by default) and the reload started
            // somewhere inside the last sampling interval: half an interval is subtracted so
            // the debris leaves roughly when the native one did, bounded below by zero.
            float sampleHalf = 0.5f / Mathf.Max(host.SendRate, 1f);
            float shellDelay = wantShell ? Mathf.Max(0f, shellFrame / fps - sampleHalf) : 0f;
            float clipDelay = wantClip ? Mathf.Max(0f, clipFrame / fps - sampleHalf) : 0f;
            if (TakeRemoteReloadLog(host))
                host.Log("[casing] reload slot=" + slot + " op=" + operation + " gun=" + gunId
                    + " nS=" + shellCount + " frameS=" + shellFrame
                    + " nC=" + clipCount + " frameC=" + clipFrame
                    + " wantS=" + (wantShell ? "1" : "0") + " wantC=" + (wantClip ? "1" : "0")
                    + " fps=" + fps + " delayS=" + shellDelay + " delayC=" + clipDelay
                    + " fpsFallback=" + (fpsFallback ? "true" : "false"));
            host.Start(RemoteReloadCasingRoutine(host, slot, origin, gunId, operation,
                shellPrefab, wantShell ? shellCount : 0, shellFrame, shellDelay,
                clipPrefab, wantClip ? clipCount : 0, clipFrame, clipDelay, secondary, origin.secondaryRevision));
        }

        private static IEnumerator RemoteReloadCasingRoutine(Host host, int slot, RemoteReloadOrigin origin, ushort gunId, ushort operation,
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
                if (secondary) host.State.remoteSecondarySamples.TryGetValue(slot, out secSample);
                if (!RemoteReloadRoutineCurrent(host, slot, origin, gunId, operation, secondary, revision))
                {
                    host.State.operationReplay.RecordReloadCancelSkip();
                    if (TakeRemoteReloadLog(host))
                        host.Log("[casing] reload cancel"
                            + RemoteReloadContext(slot, operation, gunId, shellCount, shellFrame, clipCount, clipFrame)
                            + " cancel=" + host.State.operationReplay.CancelSkips
                            + " phase=" + (secondary ? secSample.phase : peer.remotePhase));
                    yield break;
                }
                float aimAngle = (secondary ? secSample.angle : peer.remoteGunAngle) * 360f / 65535f;
                if (!shellDone && elapsed >= shellDelay)
                {
                    Vector3 position;
                    if (!host.Mount(slot, gunId, "Casing", aimAngle,
                            out position, out shellMount, out shellFallback, secondary))
                    {
                        host.State.operationReplay.RecordReloadCancelSkip();
                        if (TakeRemoteReloadLog(host))
                            host.Log("[casing] reload cancel"
                                + RemoteReloadContext(slot, operation, gunId, shellCount, shellFrame, clipCount, clipFrame)
                                + " cancel=" + host.State.operationReplay.CancelSkips
                                + " cause=no-mount");
                        yield break;
                    }
                    for (int i = 0; i < shellCount; i++) host.SpawnShell(shellPrefab, position, aimAngle);
                    host.State.remoteReloadShells += shellCount;
                    shellDone = true;
                }
                if (!clipDone && elapsed >= clipDelay)
                {
                    Vector3 position;
                    if (!host.Mount(slot, gunId, "Clip", aimAngle,
                            out position, out clipMount, out clipFallback, secondary))
                    {
                        host.State.operationReplay.RecordReloadCancelSkip();
                        if (TakeRemoteReloadLog(host))
                            host.Log("[casing] reload cancel"
                                + RemoteReloadContext(slot, operation, gunId, shellCount, shellFrame, clipCount, clipFrame)
                                + " cancel=" + host.State.operationReplay.CancelSkips
                                + " cause=no-mount");
                        yield break;
                    }
                    for (int i = 0; i < clipCount; i++) SpawnRemoteReloadClip(clipPrefab, position, aimAngle);
                    host.State.remoteReloadClips += clipCount;
                    clipDone = true;
                }
            }
            if (TakeRemoteReloadLog(host))
                host.Log("[casing] reload spawn"
                    + RemoteReloadContext(slot, operation, gunId, shellCount, shellFrame, clipCount, clipFrame)
                    + " shells=" + host.State.remoteReloadShells
                    + " clips=" + host.State.remoteReloadClips + " mountS=" + shellMount
                    + " fallbackS=" + (shellFallback ? "true" : "false")
                    + " mountC=" + clipMount + " fallbackC=" + (clipFallback ? "true" : "false"));
        }

        // Native SpawnClipAtPosition: position.WithZ(-0.05f), then DebrisObject.Trigger
        // ((0,-1,0), 0.25f) (decompiled/Gun.cs:3513-3538).
        private static void SpawnRemoteReloadClip(GameObject prefab, Vector3 position, float angle)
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
        internal static bool MirrorGun(bool mirrored, float angle)
        {
            if (!mirrored && Mathf.Abs(BrakeAngle180(angle)) > 105f) return true;
            if (mirrored && Mathf.Abs(BrakeAngle180(angle)) < 75f) return false;
            return mirrored;
        }

        internal static float BrakeAngle180(float angle)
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
        internal static void ConsumeRemoteGunOperation(Host host, Peer peer)
        {
            if (peer == null) return;
            int slot = peer.assignedSlot;
            RemoteGunOperation operation;
            if (!host.State.remoteGunOperations.TryGetValue(slot, out operation) || operation == null) return;
            if (!ReferenceEquals(operation.owner, peer) || operation.wireSession != host.Session
                || operation.epoch != host.Epoch || operation.originBinding != peer.originBinding)
            {
                // The same identity gate that keeps a descriptor current retires an operation
                // record: a replaced owner never inherits the previous segment.
                host.State.remoteGunOperations.Remove(slot);
                host.State.operationReplay.RecordOperationReset();
                return;
            }
            if (!operation.firePending) return;
            // Diagnostic only: probe immediately, then at most twice more before the
            // mandatory final scan on deadline/phase change, regardless of render rate.
            float now = Time.unscaledTime;
            if (now >= operation.fireDeadline) ResolveRemoteGunFire(host, operation);
            else if (now >= operation.fireCheckAt)
            {
                operation.fireCheckAt = now + 0.1f;
                if (RemoteGunShotSeen(host, operation)) operation.firePending = false;
            }
        }

        // The same lease rule the visual prune applies, for records that never got an object:
        // an operation without a live body (or with a replaced owner/session/binding) is an
        // orphan and must not survive its slot.
        internal static void PruneRemoteGunOperations(Host host)
        {
            host.State.scratchGunSlots.Clear();
            foreach (KeyValuePair<int, RemoteGunOperation> kv in host.State.remoteGunOperations)
            {
                Peer owner = host.Owner(kv.Key);
                if (owner == null || !host.HasGhost(kv.Key)
                    || !ReferenceEquals(kv.Value.owner, owner)
                    || kv.Value.wireSession != host.Session || kv.Value.epoch != host.Epoch
                    || kv.Value.originBinding != owner.originBinding) host.State.scratchGunSlots.Add(kv.Key);
            }
            for (int i = 0; i < host.State.scratchGunSlots.Count; i++)
                if (host.State.remoteGunOperations.Remove(host.State.scratchGunSlots[i])) host.State.operationReplay.RecordOperationReset();
        }

        // Plan 11.3 phase witness: what the receiver believes the held weapon is doing, and the
        // operation id that belief belongs to.  Read by the fixture as independent evidence.
        internal static string DescribeRemotePhase(EtgMultiplayerWeaponsState weaponsState, Dictionary<int, Peer> remotePlayers, int slot)
        {
            Peer peer;
            int id = -1;
            foreach (KeyValuePair<int, Peer> kv in remotePlayers)
            {
                if (kv.Value.assignedSlot != slot) continue;
                peer = kv.Value;
                id = kv.Key;
                return "phase=" + peer.remotePhase + " op=" + peer.remoteOperationId + " flags="
                    + peer.remoteOperationFlags + DescribeRemoteGunOperation(weaponsState, slot);
            }
            return "phase=none peer=" + id;
        }

        // Plan #215 C2.3 observer surface: the operation segment this end rebuilt from the
        // footer's phase/opId/flags, plus the locally derived reload window and the diagnostic
        // counters.  Read by the fixture as independent evidence; no product gate reads it.
        private static string DescribeRemoteGunOperation(EtgMultiplayerWeaponsState weaponsState, int slot)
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
