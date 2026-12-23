using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class InstantSlowPending
        {
            internal byte[] packet;
            internal uint epoch;
            internal uint binding;
            internal int floor, enemyId;
            internal float nextSend;
            internal float expires;
        }

        private sealed class InstantSlowDelivery
        {
            internal byte[] packet;
            internal Peer target;
            internal Guid wire;
            internal uint epoch, binding, sequence, targetBinding, generation;
            internal int floor;
            internal byte slot;
            internal float nextSend, expires;
        }

        private sealed class InstantSlowDeferred
        {
            internal InstantSlowFrame frame;
            internal Peer host;
            internal Guid wire;
            internal uint epoch, binding, localBinding, hostBinding, generation;
            internal byte localSlot;
            internal float expires;
        }

        private sealed class InstantSlowTailState
        {
            public readonly Dictionary<ulong, uint> instantSlowHighest =
                new Dictionary<ulong, uint>();
            public readonly List<InstantSlowDelivery> instantSlowDeliveries = new List<InstantSlowDelivery>();
            public readonly List<InstantSlowDeferred> deferredInstantSlow = new List<InstantSlowDeferred>();
            public uint instantSlowSequence;
        }

        private readonly InstantSlowTailState instantSlowTailState = new InstantSlowTailState();
        private readonly Dictionary<uint, InstantSlowPending> pendingInstantSlow =
            new Dictionary<uint, InstantSlowPending>();
        private long instantSlowHostApplied, instantSlowClientApplied,
            instantSlowRelayed, instantSlowDuplicates, instantSlowInvalid,
            instantSlowRejectedClient;

        private void InstallInstantSlowHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(InstantlyDamageAllProjectile), "ApplySlowToEnemy"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ApplySlowToEnemyPostfix"));
        }

        // The native caller only reaches ApplySlowToEnemy from ProcessEnemy, after its own
        // IsNormalEnemy/health/IsGone gate has passed.  This postfix reports the actual slow
        // programme of that call; it does not re-run or replace the native write.
        public static void ApplySlowToEnemyPostfix(InstantlyDamageAllProjectile __instance, AIActor target)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || target == null
                || target.healthHaver == null || !target.healthHaver.IsAlive
                || !target.IsNormalEnemy || !__instance.DoesRadialSlow
                || !IsFinite(__instance.RadialSlowInTime) || !IsFinite(__instance.RadialSlowHoldTime)
                || !IsFinite(__instance.RadialSlowOutTime) || !IsFinite(__instance.RadialSlowTimeModifier)
                || __instance.RadialSlowInTime < 0f || __instance.RadialSlowHoldTime < 0f
                || __instance.RadialSlowOutTime < 0f
                || __instance.RadialSlowTimeModifier < 0f || __instance.RadialSlowTimeModifier > 1f)
                return;
            plugin.SubmitInstantSlow(target, __instance.RadialSlowInTime, __instance.RadialSlowHoldTime,
                __instance.RadialSlowOutTime, __instance.RadialSlowTimeModifier);
        }

        private void SubmitInstantSlow(AIActor target, float inTime, float holdTime, float outTime,
            float modifier)
        {
            int id = EnemyIdForActor(target);
            if (id < 0) return;
            if (IsClient)
            {
                if (!IsNetworkEnemyReplica(target)) return;
                QueueInstantSlow(mySlot, id, myFloor, inTime, holdTime, outTime, modifier);
                return;
            }
            if (!hosting) return;
            uint sequence = NextInstantSlowSequence();
            BroadcastInstantSlow(0, sequence, id, hostFloorCounter, inTime, holdTime, outTime, modifier);
        }

        private void QueueInstantSlow(byte slot, int id, int floor, float inTime, float holdTime,
            float outTime, float modifier)
        {
            uint sequence = NextInstantSlowSequence();
            byte[] packet = InstantSlowWire.Build(slot, sequence, id, floor, inTime, holdTime,
                outTime, modifier, ProtocolRevision);
            if (packet == null) { instantSlowInvalid++; return; }
            byte[] wrapped = WrapWorldPacket(packet);
            if (wrapped == null) { instantSlowInvalid++; return; }
            InstantSlowPending pending = new InstantSlowPending();
            pending.packet = wrapped;
            pending.epoch = sessionEpoch;
            pending.binding = LocalOriginBinding();
            pending.floor = floor;
            pending.enemyId = id;
            pending.nextSend = Time.unscaledTime + 0.15f;
            pending.expires = Time.unscaledTime + 4f;
            pendingInstantSlow[sequence] = pending;
            SendTo(wrapped, manualPeer);
        }

        private void TickInstantSlow()
        {
            for (int index = 0; index < instantSlowTailState.instantSlowDeliveries.Count; index++)
            {
                InstantSlowDelivery delivery = instantSlowTailState.instantSlowDeliveries[index];
                Peer target;
                Peer origin = delivery.slot == 0 ? null : PlayerShotPeer(delivery.slot);
                if (!hosting || IsClient || !sessionStarted || delivery.wire != wireSessionId
                    || delivery.epoch != sessionEpoch || delivery.floor != hostFloorCounter
                    || delivery.binding != (delivery.slot == 0 ? LocalOriginBinding() : origin == null ? 0u : origin.originBinding)
                    || !peers.TryGetValue(delivery.target.handle, out target) || target != delivery.target
                    || target.originBinding != delivery.targetBinding || target.connectionGeneration != delivery.generation
                    || target.lastRx >= PeerTimeout || Time.unscaledTime >= delivery.expires)
                {
                    instantSlowTailState.instantSlowDeliveries.RemoveAt(index--);
                    continue;
                }
                if (Time.unscaledTime < delivery.nextSend) continue;
                int earlier = 0;
                for (; earlier < index; earlier++)
                    if (instantSlowTailState.instantSlowDeliveries[earlier].target == delivery.target
                        && instantSlowTailState.instantSlowDeliveries[earlier].binding == delivery.binding) break;
                if (earlier != index) continue;
                SendResult result = gunSoulReset != null && gunSoulReset.worldStarted && gunSoulReset.frame.phase < 3
                    ? SendResult.WouldBlock : SendTo(delivery.packet, target.handle);
                if (result == SendResult.Sent || result == SendResult.BufferConsumed)
                    instantSlowTailState.instantSlowDeliveries.RemoveAt(index--);
                else delivery.nextSend = Time.unscaledTime + 0.15f;
            }
            for (int index = 0; index < instantSlowTailState.deferredInstantSlow.Count; index++)
            {
                InstantSlowDeferred deferred = instantSlowTailState.deferredInstantSlow[index];
                Peer host;
                if (!IsClient || !sessionStarted || deferred.wire != wireSessionId || deferred.epoch != sessionEpoch
                    || deferred.frame.Floor != myFloor || deferred.localSlot != mySlot
                    || deferred.localBinding != LocalOriginBinding() || !deferred.host.handle.Equals(manualPeer)
                    || !peers.TryGetValue(manualPeer, out host) || host != deferred.host
                    || host.originBinding != deferred.hostBinding
                    || host.connectionGeneration != deferred.generation || host.transportRecoveryPending
                    || Time.unscaledTime >= deferred.expires || InstantSlowBindingRetired(deferred.frame.Slot, deferred.binding))
                {
                    instantSlowTailState.deferredInstantSlow.RemoveAt(index--);
                    continue;
                }
                Peer origin = PlayerShotPeer(deferred.frame.Slot);
                if (!RemoteIdentityAdmitted(deferred.frame.Slot, deferred.binding, origin)) continue;
                instantSlowTailState.deferredInstantSlow.RemoveAt(index--);
                ApplyInstantSlow(deferred.frame, myFloor, deferred.binding);
            }
            if (pendingInstantSlow.Count == 0) return;
            List<uint> done = null;
            foreach (KeyValuePair<uint, InstantSlowPending> pair in pendingInstantSlow)
            {
                InstantSlowPending pending = pair.Value;
                if (!sessionStarted || pending.epoch != sessionEpoch || pending.floor != myFloor
                    || pending.binding != LocalOriginBinding()
                    || Time.unscaledTime >= pending.expires)
                {
                    if (done == null) done = new List<uint>();
                    done.Add(pair.Key);
                    if (Time.unscaledTime >= pending.expires) instantSlowRejectedClient++;
                    continue;
                }
                if (Time.unscaledTime >= pending.nextSend)
                {
                    SendTo(pending.packet, manualPeer);
                    pending.nextSend = Time.unscaledTime + 0.15f;
                }
            }
            if (done != null)
                foreach (uint sequence in done) pendingInstantSlow.Remove(sequence);
        }

        private uint NextInstantSlowSequence()
        {
            uint sequence = ++instantSlowTailState.instantSlowSequence;
            if (sequence == 0) sequence = ++instantSlowTailState.instantSlowSequence;
            return sequence;
        }

        private void BroadcastInstantSlow(byte slot, uint sequence, int enemyId, int floor,
            float inTime, float holdTime, float outTime, float modifier, uint binding = 0)
        {
            byte[] packet = InstantSlowWire.Build(slot, sequence, enemyId, floor, inTime, holdTime,
                outTime, modifier, ProtocolRevision);
            if (packet == null) { instantSlowInvalid++; return; }
            byte[] wrapped = binding == 0 ? WrapWorldPacket(packet)
                : EnvelopeCodec.Write(packet, WireProtocol.ScopeFloor, (ushort)floor, sessionEpoch, wireSessionId, binding);
            if (wrapped == null) { instantSlowInvalid++; return; }
            if (binding == 0) binding = LocalOriginBinding();
            foreach (Peer target in peers.Values)
            {
                if (target.assignedSlot <= 0 || target.lastRx >= PeerTimeout) continue;
                if (instantSlowTailState.instantSlowDeliveries.Exists(delivery => delivery.target == target
                    && delivery.binding == binding && delivery.sequence == sequence)) continue;
                SendResult result = instantSlowTailState.instantSlowDeliveries.Exists(delivery => delivery.target == target && delivery.binding == binding)
                    || (gunSoulReset != null && gunSoulReset.worldStarted && gunSoulReset.frame.phase < 3)
                    ? SendResult.WouldBlock : SendTo(wrapped, target.handle);
                if (result == SendResult.Sent || result == SendResult.BufferConsumed) continue;
                instantSlowTailState.instantSlowDeliveries.Add(new InstantSlowDelivery {
                    packet = wrapped, target = target, wire = wireSessionId, epoch = sessionEpoch,
                    binding = binding, sequence = sequence, slot = slot, floor = floor,
                    targetBinding = target.originBinding, generation = target.connectionGeneration,
                    nextSend = Time.unscaledTime + 0.15f, expires = Time.unscaledTime + 4f });
            }
        }

        private bool InstantSlowBindingRetired(int slot, uint binding)
        {
            if (identityAnnouncementWire != wireSessionId) return false;
            IdentityAnnouncementCursor announced = identityAnnouncements[slot];
            return binding <= retiredIdentityBindings[slot] || (announced != null && binding < announced.binding);
        }

        private void HandleInstantSlow(byte[] packet, PeerHandle source)
        {
            if (!InstantSlowWire.Valid(packet, ProtocolRevision)) { instantSlowInvalid++; return; }
            InstantSlowFrame frame;
            if (!InstantSlowWire.Read(packet, out frame)) { instantSlowInvalid++; return; }
            if (IsClient)
            {
                if (frame.Floor != myFloor) { instantSlowInvalid++; return; }
                Peer relaySource = PlayerShotPeer(frame.Slot);
                uint binding = frame.Slot == mySlot ? LocalOriginBinding()
                    : relaySource == null ? 0u : relaySource.originBinding;
                if (frame.Slot != mySlot && (!RemoteIdentityAdmitted(frame.Slot, currentEnvelopeBinding, relaySource)
                    || instantSlowTailState.deferredInstantSlow.Exists(deferred => deferred.binding == currentEnvelopeBinding)))
                {
                    Peer host;
                    if (currentEnvelopeBinding == 0 || InstantSlowBindingRetired(frame.Slot, currentEnvelopeBinding)
                        || !source.Equals(manualPeer) || !peers.TryGetValue(source, out host)
                        || host.transportRecoveryPending) { instantSlowInvalid++; return; }
                    if (!instantSlowTailState.deferredInstantSlow.Exists(deferred => deferred.binding == currentEnvelopeBinding
                        && deferred.frame.Sequence == frame.Sequence && deferred.frame.Slot == frame.Slot))
                        instantSlowTailState.deferredInstantSlow.Add(new InstantSlowDeferred {
                            frame = frame, binding = currentEnvelopeBinding, host = host, wire = wireSessionId,
                            epoch = sessionEpoch, localBinding = LocalOriginBinding(), localSlot = mySlot,
                            hostBinding = host.originBinding,
                            generation = host.connectionGeneration, expires = Time.unscaledTime + 4f });
                    return;
                }
                if (binding == 0 || currentEnvelopeBinding != binding) { instantSlowInvalid++; return; }
                RetireInstantSlowRequest(frame);
                ApplyInstantSlow(frame, myFloor, binding);
                return;
            }
            Peer origin;
            if (!peers.TryGetValue(source, out origin)
                || origin.assignedSlot != frame.Slot || frame.Slot == 0
                || origin.originBinding == 0 || currentEnvelopeBinding != origin.originBinding
                || frame.Floor != hostFloorCounter) { instantSlowInvalid++; return; }
            if (!InstantSlowTargetValid(frame, hostFloorCounter)) { instantSlowInvalid++; return; }
            ApplyInstantSlow(frame, hostFloorCounter, origin.originBinding);
            instantSlowRelayed++;
            BroadcastInstantSlow(frame.Slot, frame.Sequence, frame.EnemyId, frame.Floor,
                frame.InTime, frame.HoldTime, frame.OutTime, frame.Modifier, origin.originBinding);
        }

        private void RetireInstantSlowRequest(InstantSlowFrame frame)
        {
            InstantSlowPending pending;
            if (frame.Slot == mySlot && pendingInstantSlow.TryGetValue(frame.Sequence, out pending)
                && pending.binding == currentEnvelopeBinding && pending.enemyId == frame.EnemyId)
                pendingInstantSlow.Remove(frame.Sequence);
        }

        private bool ApplyInstantSlow(InstantSlowFrame frame, int expectedFloor, uint binding)
        {
            if (!InstantSlowTargetValid(frame, expectedFloor)) { instantSlowInvalid++; return false; }
            ulong key = ((ulong)binding << 32) | (uint)frame.EnemyId;
            uint highest;
            if (instantSlowTailState.instantSlowHighest.TryGetValue(key, out highest)
                && unchecked((int)(frame.Sequence - highest)) <= 0)
            {
                instantSlowDuplicates++;
                return false;
            }
            instantSlowTailState.instantSlowHighest[key] = frame.Sequence;
            AIActor target = enemyStates[frame.EnemyId].actor;
            StartCoroutine(RadialSlowCompositionHelper.ComposeRadialSlow(target, RadialSlowProgram(target,
                frame.InTime, frame.HoldTime, frame.OutTime, frame.Modifier)));
            if (frame.Slot == 0) instantSlowHostApplied++;
            else instantSlowClientApplied++;
            return true;
        }

        private bool InstantSlowTargetValid(InstantSlowFrame frame, int expectedFloor)
        {
            EnemyState state;
            if (frame.Floor != expectedFloor
                || !enemyStates.TryGetValue(frame.EnemyId, out state) || state == null
                || state.floor != expectedFloor || state.actor == null
                || state.actor.healthHaver == null || !state.actor.healthHaver.IsAlive
                || !state.actor.IsNormalEnemy) return false;
            return true;
        }

        private IEnumerator RadialSlowProgram(AIActor target, float inTime, float holdTime, float outTime,
            float modifier)
        {
            float elapsed = 0f;
            if (inTime > 0f)
                while (elapsed < inTime && SlowTargetAlive(target))
                {
                    elapsed += BraveTime.DeltaTime;
                    target.LocalTimeScale = Mathf.Lerp(1f, modifier, elapsed / inTime);
                    yield return null;
                }
            elapsed = 0f;
            if (holdTime > 0f)
                while (elapsed < holdTime && SlowTargetAlive(target))
                {
                    elapsed += BraveTime.DeltaTime;
                    target.LocalTimeScale = modifier;
                    yield return null;
                }
            elapsed = 0f;
            if (outTime > 0f)
                while (elapsed < outTime && SlowTargetAlive(target))
                {
                    elapsed += BraveTime.DeltaTime;
                    target.LocalTimeScale = Mathf.Lerp(modifier, 1f, elapsed / outTime);
                    yield return null;
                }
            if (target != null) target.LocalTimeScale = 1f;
        }

        private static bool SlowTargetAlive(AIActor target)
        {
            return target != null && target.healthHaver != null && !target.healthHaver.IsDead;
        }

        private void ClearInstantSlow()
        {
            instantSlowTailState.instantSlowHighest.Clear();
            pendingInstantSlow.Clear();
            instantSlowTailState.instantSlowDeliveries.Clear();
            instantSlowTailState.deferredInstantSlow.Clear();
            instantSlowTailState.instantSlowSequence = 0;
            instantSlowHostApplied = instantSlowClientApplied = 0;
            instantSlowRelayed = instantSlowDuplicates = instantSlowInvalid = 0;
            instantSlowRejectedClient = 0;
        }
    }
}
