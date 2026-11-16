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
            internal int floor;
            internal float nextSend;
            internal float expires;
        }

        private readonly Dictionary<ulong, uint> instantSlowHighest =
            new Dictionary<ulong, uint>();
        private readonly Dictionary<uint, InstantSlowPending> pendingInstantSlow =
            new Dictionary<uint, InstantSlowPending>();
        private uint instantSlowSequence;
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
            pending.floor = floor;
            pending.nextSend = Time.unscaledTime + 0.15f;
            pending.expires = Time.unscaledTime + 4f;
            pendingInstantSlow[sequence] = pending;
            SendTo(wrapped, manualPeer);
        }

        private void TickInstantSlow()
        {
            if (pendingInstantSlow.Count == 0) return;
            List<uint> done = new List<uint>();
            foreach (KeyValuePair<uint, InstantSlowPending> pair in pendingInstantSlow)
            {
                InstantSlowPending pending = pair.Value;
                if (!sessionStarted || pending.epoch != sessionEpoch || pending.floor != myFloor
                    || Time.unscaledTime >= pending.expires)
                {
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
            for (int i = 0; i < done.Count; i++) pendingInstantSlow.Remove(done[i]);
        }

        private uint NextInstantSlowSequence()
        {
            uint sequence = ++instantSlowSequence;
            if (sequence == 0) sequence = ++instantSlowSequence;
            return sequence;
        }

        private void BroadcastInstantSlow(byte slot, uint sequence, int enemyId, int floor,
            float inTime, float holdTime, float outTime, float modifier)
        {
            byte[] packet = InstantSlowWire.Build(slot, sequence, enemyId, floor, inTime, holdTime,
                outTime, modifier, ProtocolRevision);
            if (packet == null) { instantSlowInvalid++; return; }
            BroadcastWorldPacket(packet);
        }

        private void HandleInstantSlow(byte[] packet, PeerHandle source)
        {
            if (!InstantSlowWire.Valid(packet, ProtocolRevision)) { instantSlowInvalid++; return; }
            InstantSlowFrame frame;
            if (!InstantSlowWire.Read(packet, out frame)) { instantSlowInvalid++; return; }
            if (IsClient)
            {
                if (frame.Floor != myFloor) { instantSlowInvalid++; return; }
                if (frame.Slot != 0)
                {
                    Peer relaySource;
                    if (!peers.TryGetValue(source, out relaySource)
                        || relaySource.assignedSlot != frame.Slot) { instantSlowInvalid++; return; }
                }
                RetireInstantSlowRequest(frame);
                ApplyInstantSlow(frame, myFloor);
                return;
            }
            Peer origin;
            if (!peers.TryGetValue(source, out origin)
                || origin.assignedSlot != frame.Slot || frame.Slot == 0
                || frame.Floor != hostFloorCounter) { instantSlowInvalid++; return; }
            if (!InstantSlowTargetValid(frame, hostFloorCounter)) { instantSlowInvalid++; return; }
            ApplyInstantSlow(frame, hostFloorCounter);
            instantSlowRelayed++;
            BroadcastInstantSlow(frame.Slot, frame.Sequence, frame.EnemyId, frame.Floor,
                frame.InTime, frame.HoldTime, frame.OutTime, frame.Modifier);
        }

        private void RetireInstantSlowRequest(InstantSlowFrame frame)
        {
            List<uint> done = new List<uint>();
            foreach (KeyValuePair<uint, InstantSlowPending> pair in pendingInstantSlow)
            {
                byte[] wrapped = pair.Value.packet;
                if (wrapped == null) continue;
                byte[] inner = UnwrapInstantSlowForRetire(wrapped);
                if (inner == null || BitConverter.ToUInt16(inner, InstantSlowWire.EnemyIdOffset)
                        != unchecked((ushort)frame.EnemyId)
                    || BitConverter.ToSingle(inner, InstantSlowWire.InTimeOffset) != frame.InTime
                    || BitConverter.ToSingle(inner, InstantSlowWire.HoldTimeOffset) != frame.HoldTime
                    || BitConverter.ToSingle(inner, InstantSlowWire.OutTimeOffset) != frame.OutTime
                    || BitConverter.ToSingle(inner, InstantSlowWire.ModifierOffset) != frame.Modifier)
                    continue;
                done.Add(pair.Key);
            }
            for (int i = 0; i < done.Count; i++) pendingInstantSlow.Remove(done[i]);
        }

        private static byte[] UnwrapInstantSlowForRetire(byte[] wrapped)
        {
            if (wrapped.Length == InstantSlowWire.Size) return wrapped;
            WireEnvelope envelope;
            string error;
            if (!EnvelopeCodec.TryRead(wrapped, wrapped.Length, out envelope, out error)
                || envelope.InnerLength != InstantSlowWire.Size)
                return null;
            byte[] inner = new byte[InstantSlowWire.Size];
            Array.Copy(wrapped, envelope.InnerOffset, inner, 0, inner.Length);
            return inner;
        }

        private bool ApplyInstantSlow(InstantSlowFrame frame, int expectedFloor)
        {
            if (!InstantSlowTargetValid(frame, expectedFloor)) { instantSlowInvalid++; return false; }
            ulong key = ((ulong)frame.Slot << 32) | (uint)frame.EnemyId;
            uint highest;
            if (instantSlowHighest.TryGetValue(key, out highest)
                && unchecked((int)(frame.Sequence - highest)) <= 0)
            {
                instantSlowDuplicates++;
                return false;
            }
            instantSlowHighest[key] = frame.Sequence;
            AIActor target = enemyStates[frame.EnemyId].actor;
            StartCoroutine(ComposeRadialSlow(target, RadialSlowProgram(target,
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
            instantSlowHighest.Clear();
            pendingInstantSlow.Clear();
            instantSlowSequence = 0;
            instantSlowHostApplied = instantSlowClientApplied = 0;
            instantSlowRelayed = instantSlowDuplicates = instantSlowInvalid = 0;
            instantSlowRejectedClient = 0;
        }
    }
}
