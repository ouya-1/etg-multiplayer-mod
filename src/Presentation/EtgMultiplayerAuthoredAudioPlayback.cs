using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : KickableKickAudio.IHost
    {
        // #642：会话清理与销毁仍指向原采集入口所用的同一实例。
        private readonly KickableKickAudio.KickAudioState kickAudio = new KickableKickAudio.KickAudioState();
        private KickableAudioPendingDeliveryCore kickableAudioDelivery { get { return kickAudio.Delivery; } }
        private Dictionary<int, uint> kickableKickAudioSeen { get { return kickAudio.Seen; } }
        private GameObject[] kickableKickAudioEmitters { get { return kickAudio.Emitters; } }

        private void CaptureKickableKickAudio(KickableBinding binding, int requesterSlot)
        {
            KickableKickAudio.Capture(kickAudio, this, sessionEpoch, wireSessionId, hostFloorCounter,
                binding == null ? 0 : binding.id, requesterSlot);
        }

        private void TickKickableKickAudio()
        {
            KickableKickAudio.Tick(kickAudio, this, sessionEpoch, wireSessionId, hostFloorCounter);
        }

        private void HandleKickableKickAudio(byte[] data)
        {
            KickableKickAudio.Handle(kickAudio, this, IsClient, ProtocolRevision, data);
        }

        bool KickableKickAudio.IHost.CanPublish { get { return hosting && !IsClient && sessionStarted; } }
        bool KickableKickAudio.IHost.Buffering
        {
            get { return gunSoulReset != null && gunSoulReset.worldStarted && gunSoulReset.frame.phase < 3; }
        }

        bool KickableKickAudio.IHost.TryGetReplayEmitter(out GameObject emitter, out Vector3 at)
        {
            emitter = null;
            at = default(Vector3);
            Peer primary;
            if (!remotePlayers.TryGetValue(0, out primary) || !primary.hasPos) return false;
            emitter = KickableKickAudio.GetEmitter(kickAudio);
            if (emitter == null) return false;
            at = primary.netPos;
            return true;
        }

        void KickableAudioPendingDeliveryCore.IHost.CountBuildFailure(int count)
        {
            kickAudio.kickableKickAudioSendFailed += count;
        }

        bool KickableAudioPendingDeliveryCore.IHost.Buffer(byte[] packet, int count)
        {
            if (!BroadcastWorldPacket(packet)) return false;
            kickAudio.kickableKickAudioBuffered += count;
            return true;
        }

        List<PeerHandle> KickableAudioPendingDeliveryCore.IHost.CollectTargets()
        {
            List<PeerHandle> targets = new List<PeerHandle>();
            if (TransportReady)
                foreach (KeyValuePair<PeerHandle, Peer> pair in peers)
                    if (pair.Value.assignedSlot > 0 && pair.Value.lastRx < PeerTimeout && PeerSendable(pair.Key))
                        targets.Add(pair.Key);
            return targets;
        }

        bool KickableAudioPendingDeliveryCore.IHost.IsTargetGone(PeerHandle target)
        {
            Peer peer;
            return !peers.TryGetValue(target, out peer) || peer.assignedSlot <= 0 || peer.lastRx >= PeerTimeout;
        }

        bool KickableAudioPendingDeliveryCore.IHost.TrySend(byte[] packet, PeerHandle target, int count)
        {
            if (!TransportReady || !PeerSendable(target)) return false;
            kickAudio.kickableKickAudioSendAttempts += count;
            SendResult result = TrySendWorldPacketToPeer(packet, target);
            if (result == SendResult.Sent || result == SendResult.BufferConsumed)
            {
                kickAudio.kickableKickAudioSent += count;
                return true;
            }
            if (result != SendResult.WouldBlock && result != SendResult.NotConnected)
                kickAudio.kickableKickAudioSendFailed += count;
            return false;
        }

        partial void MarkOwnedAudioEmitterRegistered(GameObject target, bool value);
        private const int AuthoredAudioPlaybackEmitterLimit = 128, AuthoredAudioPlaybackBudget = 32;
        private const int AuthoredAudioPlaybackIdleLimit = 32;
        // The reliable layer acknowledges a frame on receipt and re-acknowledges duplicates, so
        // an acknowledged frame is never retransmitted and only local ticks can retry it. A head
        // frame is retried in place this many times, which keeps the published "a transient
        // native failure keeps the head" contract, and then it moves into the bounded hold below.
        private const int AuthoredAudioPlaybackRetryLimit = 16;
        // Held frames are the receiver's recovery budget: bounded like the delivery window,
        // order preserving per emitter lease, with backoff for refused native playback. The hold
        // budget is served round robin across leases, so a lease that the stream keeps refilling
        // cannot monopolise the front of the order and starve the leases behind it.
        private const int AuthoredAudioPlaybackHoldLimit = 64, AuthoredAudioPlaybackHoldBudget = 8;
        private const int AuthoredAudioOneShotRetryLimit = 6;
        private const float AuthoredAudioOneShotLifetime = 5f;
        private const string AuthoredAudioPlaybackLower = "play_state_volume_lower_01";
        private const string AuthoredAudioPlaybackStop = "stop_state_volume_lower_01";
        private sealed class AuthoredAudioPlaybackEmitter
        {
            internal GameObject gameObject;
            internal ulong ownerLease;
            internal ushort ownerId;
            internal string guid;
            internal bool registrationAttempted, registered, postAttempted, stopped, unregistered;
            internal bool playedEnemySwitchEvent;
            internal object recycleLease;
            // #220: Site 5 switch state is applied through the native SetSwitch; a Site 6 duck
            // entry owns no GameObject and remembers whether the global mix is still lowered.
            internal byte site;
            internal bool duckLowered;
        }
        private readonly Dictionary<ulong, AuthoredAudioPlaybackEmitter> authoredAudioPlaybackEmitters
            = new Dictionary<ulong, AuthoredAudioPlaybackEmitter>();
        private readonly List<AuthoredAudioPlaybackEmitter> authoredAudioPlaybackCleanup
            = new List<AuthoredAudioPlaybackEmitter>();
        private readonly Stack<GameObject> authoredAudioPlaybackIdle = new Stack<GameObject>();
        private readonly Dictionary<string, string> authoredAudioEnemySwitches = new Dictionary<string, string>();
        private readonly Dictionary<ulong, List<byte[]>> authoredAudioPlaybackHold
            = new Dictionary<ulong, List<byte[]>>();
        private readonly List<ulong> authoredAudioPlaybackHoldOrder = new List<ulong>();
        private struct AuthoredAudioHeldRetry
        {
            public int frame, attempts;
            public float due, delay;
        }
        private readonly Dictionary<ulong, AuthoredAudioHeldRetry> authoredAudioPlaybackHoldRetries
            = new Dictionary<ulong, AuthoredAudioHeldRetry>();

        private sealed class AuthoredAudioPlaybackTailState
        {
            internal readonly Dictionary<byte[], float> authoredAudioPlaybackOneShotExpiry = new Dictionary<byte[], float>();
            internal float authoredAudioPlaybackPruneAt = float.PositiveInfinity;
            internal List<byte[]> authoredAudioPlaybackEmptyHold;
            internal byte[] authoredAudioPlaybackHeldPacket;
        }
        private readonly AuthoredAudioPlaybackTailState audioPlaybackTail = new AuthoredAudioPlaybackTailState();

        private object authoredAudioPlaybackLease = new object();
        private bool authoredAudioPlaybackBusy, authoredAudioPlaybackCleaning;
        private long authoredAudioPlaybackFailures;
        // #318 原生取证开关（默认关）：见 AuthoredAudioPlaybackPostEvent。
        private static int authoredAudioTraceMode = -1;
        private int authoredAudioTraceLines;

        private static bool AuthoredAudioTraceAll()
        {
            if (authoredAudioTraceMode < 0)
            {
                string value = null;
                try { value = Environment.GetEnvironmentVariable("ETGM_AUDIO_TRACE"); }
                catch (Exception) { value = null; }
                authoredAudioTraceMode = value == "1" ? 1 : 0;
            }
            return authoredAudioTraceMode == 1;
        }
        private int authoredAudioPlaybackHeld;
        private ulong authoredAudioPlaybackRetrySequence;
        private int authoredAudioPlaybackRetryCount;

        // #220 host-side lane: the host replays the uplink frames of every client in its own
        // bounded lane (the client lane above stays frozen for the host stream). The lane keeps
        // the same per-frame order and native acceptance rules; see ApplyAuthoredAudioUplinkHead.
        private sealed class AuthoredAudioUplinkEmitter
        {
            internal GameObject gameObject;
            internal ulong ownerLease;
            internal ushort ownerId;
            internal string guid;
            internal byte site;
            internal bool registrationAttempted, registered, postAttempted, stopped, unregistered;
            internal bool duckLowered;
        }
        private sealed class AuthoredAudioUplinkLane
        {
            internal readonly Dictionary<ulong, AuthoredAudioUplinkEmitter> emitters
                = new Dictionary<ulong, AuthoredAudioUplinkEmitter>();
            internal readonly List<AuthoredAudioUplinkEmitter> cleanup = new List<AuthoredAudioUplinkEmitter>();
            internal bool busy, cleaning;
            internal long failures;
        }

        private bool AuthoredAudioPlaybackPostEvent(string eventName, GameObject target)
        {
            if (target == null) return false;
            AuthoredAudioBeginNativePlayback();
            try { AkSoundEngine.PostEvent(eventName, target); }
            finally { AuthoredAudioEndNativePlayback(); }
            // #318 原生取证：`ETGM_AUDIO_TRACE=1` 时把客机**真正发出去**的每一条 authored 事件打一行
            // （主机 `dragun thunder captured` 那条的对面）。默认关闭，只读，不改任何播放行为。
            if (AuthoredAudioTraceAll())
            {
                authoredAudioTraceLines++;
                if (authoredAudioTraceLines <= 4096)
                    LogBoth("[audio] client post name=" + eventName + " target=" + target.name
                        + " tc=" + unchecked((uint)Environment.TickCount));
            }
            return true;
        }

        private bool AuthoredAudioPlaybackSetSwitch(string state, GameObject target)
        {
            if (target == null) return false;
            return AuthoredAudioNativeSetSwitch(AuthoredAudioSwitchGroup, state, target);
        }

        private string AuthoredAudioEnemySwitch(AuthoredAudioDeliveryWire.Frame frame)
        {
            EnemyState owner;
            if (enemyStates.TryGetValue(frame.OwnerId, out owner) && owner.floor == myFloor
                && owner.guid == frame.Guid && owner.actor != null)
            {
                string liveSwitch = owner.actor.EnemySwitchState;
                if (!string.IsNullOrEmpty(liveSwitch)) return liveSwitch;
            }
            string prefabSwitch;
            if (!authoredAudioEnemySwitches.TryGetValue(frame.Guid, out prefabSwitch))
            {
                AIActor template = EnemyDatabase.GetOrLoadByGuid(frame.Guid);
                if (template != null)
                    authoredAudioEnemySwitches[frame.Guid] = prefabSwitch = template.EnemySwitchState;
            }
            return prefabSwitch;
        }

        // Bounded once-per-end (or once-per-scope) duck recovery: the native lower/stop pair is
        // the only real mixer state, so a retired lease that never saw its stop must not leave the
        // receiving machine's mix lowered forever.
        private void AuthoredAudioPlaybackDuckRecover(ref bool lowered)
        {
            if (!lowered) return;
            lowered = false;
            GameObject manager = AuthoredAudioGameManagerObject();
            if (manager == null) return;
            AuthoredAudioPlaybackPostEvent(AuthoredAudioPlaybackStop, manager);
        }

        private void StopClientAuthoredAudioForEnemy(ushort ownerId, string stopEvent, string stopEvent2)
        {
            if (authoredAudioPlaybackEmitters.Count == 0) return;
            object lease = authoredAudioPlaybackLease;
            bool wasBusy = authoredAudioPlaybackBusy;
            authoredAudioPlaybackBusy = true;
            try
            {
                foreach (AuthoredAudioPlaybackEmitter emitter in authoredAudioPlaybackEmitters.Values)
                {
                    // Sites 5/6 use pickup IDs, not enemy wire IDs.
                    if (emitter == null || emitter.site < 1 || emitter.site > 4
                        || emitter.ownerId != ownerId || emitter.gameObject == null) continue;
                    try
                    {
                        if (stopEvent != null) AkSoundEngine.PostEvent(stopEvent, emitter.gameObject);
                        if (stopEvent2 != null) AkSoundEngine.PostEvent(stopEvent2, emitter.gameObject);
                        AkSoundEngine.PostEvent("Stop_ENM_attack_cancel_01", emitter.gameObject);
                        AkSoundEngine.StopAll(emitter.gameObject);
                    }
                    catch (Exception) { }
                    if (!object.ReferenceEquals(lease, authoredAudioPlaybackLease)) break;
                }
            }
            finally { authoredAudioPlaybackBusy = wasBusy; }
        }

        private void ClearAuthoredAudioPlayback()
        {
            authoredAudioPlaybackLease = new object();
            while (authoredAudioPlaybackIdle.Count != 0)
                UnityEngine.Object.Destroy(authoredAudioPlaybackIdle.Pop());
            authoredAudioEnemySwitches.Clear();
            authoredAudioPlaybackRetrySequence = 0;
            authoredAudioPlaybackRetryCount = 0;
            // A rebound stream must not inherit anything from the old one: not a held frame of
            // the old sequence space, and not its retry budget.
            authoredAudioPlaybackHold.Clear();
            authoredAudioPlaybackHoldOrder.Clear();
            authoredAudioPlaybackHoldRetries.Clear();
            audioPlaybackTail.authoredAudioPlaybackOneShotExpiry.Clear();
            audioPlaybackTail.authoredAudioPlaybackPruneAt = float.PositiveInfinity;
            authoredAudioPlaybackHeld = 0;
            audioPlaybackTail.authoredAudioPlaybackHeldPacket = null;
            foreach (AuthoredAudioPlaybackEmitter emitter in authoredAudioPlaybackEmitters.Values)
            {
                if (emitter.duckLowered) AuthoredAudioPlaybackDuckRecover(ref emitter.duckLowered);
                authoredAudioPlaybackCleanup.Add(emitter);
            }
            authoredAudioPlaybackEmitters.Clear();
            DrainAuthoredAudioPlaybackCleanup();
        }

        private void DrainAuthoredAudioPlaybackCleanup()
        {
            if (authoredAudioPlaybackBusy || authoredAudioPlaybackCleaning || authoredAudioPlaybackCleanup.Count == 0) return;
            authoredAudioPlaybackCleaning = true;
            try
            {
                // Native calls may reenter Clear and append other owned emitters.
                for (int index = 0, remaining = authoredAudioPlaybackCleanup.Count; remaining > 0; remaining--)
                {
                    AuthoredAudioPlaybackEmitter emitter = authoredAudioPlaybackCleanup[index++];
                    try
                    {
                        if (emitter.gameObject != null)
                        {
                            if (emitter.registered && emitter.postAttempted && !emitter.stopped)
                            {
                                AkSoundEngine.StopAll(emitter.gameObject);
                                emitter.stopped = true;
                            }
                            if (emitter.registrationAttempted && !emitter.unregistered)
                            {
                                if (AkSoundEngine.UnregisterGameObj(emitter.gameObject) != AKRESULT.AK_Success)
                                    continue;
                                emitter.unregistered = true;
                                MarkOwnedAudioEmitterRegistered(emitter.gameObject, false);
                            }
                            if (emitter.unregistered && object.ReferenceEquals(emitter.recycleLease, authoredAudioPlaybackLease)
                                && authoredAudioPlaybackIdle.Count < AuthoredAudioPlaybackIdleLimit)
                                authoredAudioPlaybackIdle.Push(emitter.gameObject);
                            else UnityEngine.Object.Destroy(emitter.gameObject);
                        }
                        authoredAudioPlaybackCleanup.RemoveAt(--index);
                    }
                    catch
                    {
                        authoredAudioPlaybackFailures++;
                        authoredAudioBaselineDebt.RequireBaseline();
                    }
                }
            }
            finally { authoredAudioPlaybackCleaning = false; }
        }

        private bool AuthoredAudioPlaybackCurrent(object lease, ulong stream)
        {
            return EnsureAuthoredAudioDeliveryScope() && IsClient
                && object.ReferenceEquals(Instance, this)
                && object.ReferenceEquals(lease, authoredAudioPlaybackLease)
                && authoredAudioInbox.Stream == stream;
        }

        // Counts consecutive local attempts on the current head frame; any head progress
        // resets it, so only a frame that keeps failing at the head is ever held.
        private bool AuthoredAudioPlaybackRetry(ulong sequence)
        {
            if (authoredAudioPlaybackRetrySequence != sequence)
            {
                authoredAudioPlaybackRetrySequence = sequence;
                authoredAudioPlaybackRetryCount = 0;
            }
            return ++authoredAudioPlaybackRetryCount <= AuthoredAudioPlaybackRetryLimit;
        }

        private bool ConsumeAuthoredAudioPlayback(ulong stream, AuthoredAudioDeliveryWire.Frame frame, bool held)
        {
            if (!held) return authoredAudioInbox.Retire(stream, frame.Sequence);
            // Once a held frame is consumed, an indeterminate native call that follows must never
            // put it back: the marker is what keeps PostEvent from being replayed.
            if (audioPlaybackTail.authoredAudioPlaybackHeldPacket != null) audioPlaybackTail.authoredAudioPlaybackOneShotExpiry.Remove(audioPlaybackTail.authoredAudioPlaybackHeldPacket);
            authoredAudioPlaybackHoldRetries.Remove(frame.EmitterLease);
            audioPlaybackTail.authoredAudioPlaybackHeldPacket = null;
            return true;
        }

        // Moves a frame that exhausted its in-place attempts into the per-emitter hold, keeping
        // its place in that emitter's order. A full hold is real backpressure, not a drop: this
        // frame stays in the inbox, so this side never discards it, and once the inbox itself is
        // full the receive path refuses further frames without acknowledging them, which stops
        // the host's unacknowledged window (src/EtgMultiplayerAuthoredAudioDelivery.cs:234).
        // Recovery of a frame that is already held is local only: receipt acknowledged it, so the
        // host never resends it and the hold retries are the whole recovery path for that frame.
        private bool HoldAuthoredAudioPlayback(ulong stream, AuthoredAudioDeliveryWire.Frame frame, byte[] packet)
        {
            if (authoredAudioPlaybackHeld >= AuthoredAudioPlaybackHoldLimit) return false;
            if (!authoredAudioInbox.Retire(stream, frame.Sequence)) return false;
            List<byte[]> frames;
            if (!authoredAudioPlaybackHold.TryGetValue(frame.EmitterLease, out frames))
            {
                frames = audioPlaybackTail.authoredAudioPlaybackEmptyHold ?? new List<byte[]>();
                audioPlaybackTail.authoredAudioPlaybackEmptyHold = null;
                authoredAudioPlaybackHold.Add(frame.EmitterLease, frames);
                authoredAudioPlaybackHoldOrder.Add(frame.EmitterLease);
            }
            frames.Add(packet);
            if (IsExpirableAuthoredAudioOneShot(frame))
            {
                float expiry = Time.unscaledTime + AuthoredAudioOneShotLifetime;
                audioPlaybackTail.authoredAudioPlaybackOneShotExpiry.Add(packet, expiry);
                audioPlaybackTail.authoredAudioPlaybackPruneAt = Math.Min(audioPlaybackTail.authoredAudioPlaybackPruneAt, expiry);
            }
            authoredAudioPlaybackHeld++;
            return true;
        }

        // Puts a held frame back at the front of its emitter's order and yields this tick to the
        // other held emitters, so one poisoned emitter cannot hold up the rest.
        private void ReholdAuthoredAudioPlayback(ulong emitterLease, byte[] packet)
        {
            DelayAuthoredAudioHold(emitterLease);
            List<byte[]> frames;
            if (!authoredAudioPlaybackHold.TryGetValue(emitterLease, out frames))
            {
                frames = audioPlaybackTail.authoredAudioPlaybackEmptyHold ?? new List<byte[]>();
                audioPlaybackTail.authoredAudioPlaybackEmptyHold = null;
                authoredAudioPlaybackHold.Add(emitterLease, frames);
            }
            frames.Insert(0, packet);
            authoredAudioPlaybackHeld++;
            authoredAudioPlaybackHoldOrder.Remove(emitterLease);
            authoredAudioPlaybackHoldOrder.Add(emitterLease);
            if (object.ReferenceEquals(audioPlaybackTail.authoredAudioPlaybackHeldPacket, packet))
                audioPlaybackTail.authoredAudioPlaybackHeldPacket = null;
        }

        private bool TryTakeAuthoredAudioPlayback(out byte[] packet)
        {
            packet = null;
            int scans = authoredAudioPlaybackHoldOrder.Count;
            while (scans-- > 0 && authoredAudioPlaybackHoldOrder.Count > 0)
            {
                ulong id = authoredAudioPlaybackHoldOrder[0];
                List<byte[]> frames;
                if (!authoredAudioPlaybackHold.TryGetValue(id, out frames) || frames.Count == 0)
                {
                    authoredAudioPlaybackHold.Remove(id);
                    authoredAudioPlaybackHoldRetries.Remove(id);
                    authoredAudioPlaybackHoldOrder.RemoveAt(0);
                    continue;
                }
                AuthoredAudioHeldRetry retry;
                if (authoredAudioPlaybackHoldRetries.TryGetValue(id, out retry)
                    && (retry.frame == Time.frameCount || Time.unscaledTime < retry.due))
                {
                    authoredAudioPlaybackHoldOrder.Add(id);
                    authoredAudioPlaybackHoldOrder.RemoveAt(0);
                    continue;
                }
                packet = frames[0];
                frames.RemoveAt(0);
                authoredAudioPlaybackHeld--;
                if (frames.Count == 0)
                {
                    authoredAudioPlaybackHold.Remove(id);
                    authoredAudioPlaybackHoldOrder.RemoveAt(0);
                    audioPlaybackTail.authoredAudioPlaybackEmptyHold = frames;
                }
                else
                {
                    // Fair rotation: the lease that was just served yields the front of the order
                    // to the leases behind it. A lease that the stream phase refills every tick is
                    // never empty, so without this it would own the front forever and the hold
                    // budget would never reach the leases queued behind it.
                    authoredAudioPlaybackHoldOrder.RemoveAt(0);
                    authoredAudioPlaybackHoldOrder.Add(id);
                }
                return true;
            }
            return false;
        }

        private void DelayAuthoredAudioHold(ulong emitterLease)
        {
            AuthoredAudioHeldRetry retry;
            authoredAudioPlaybackHoldRetries.TryGetValue(emitterLease, out retry);
            retry.frame = Time.frameCount;
            retry.attempts = Math.Min(AuthoredAudioOneShotRetryLimit, retry.attempts + 1);
            retry.delay = retry.delay == 0f ? 0.125f : Math.Min(2f, retry.delay * 2f);
            retry.due = Time.unscaledTime + retry.delay;
            authoredAudioPlaybackHoldRetries[emitterLease] = retry;
        }

        private static bool IsExpirableAuthoredAudioOneShot(AuthoredAudioDeliveryWire.Frame frame)
        {
            return frame.Kind == AuthoredAudioDeliveryWire.Event && frame.Site <= 4
                && (string.Equals(frame.Name, "Play_ENM_hurt", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(frame.Name, "Play_ENM_death", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(frame.Name, "Play_OBJ_crystal_shatter_01", StringComparison.OrdinalIgnoreCase));
        }

        private void PruneExpiredAuthoredAudioOneShots()
        {
            float now = Time.unscaledTime;
            if (now < audioPlaybackTail.authoredAudioPlaybackPruneAt) return;
            audioPlaybackTail.authoredAudioPlaybackPruneAt = float.PositiveInfinity;
            for (int leaseIndex = authoredAudioPlaybackHoldOrder.Count - 1; leaseIndex >= 0; leaseIndex--)
            {
                ulong emitterLease = authoredAudioPlaybackHoldOrder[leaseIndex];
                List<byte[]> frames = authoredAudioPlaybackHold[emitterLease];
                for (int index = frames.Count - 1; index >= 0; index--)
                {
                    float expiry;
                    byte[] packet = frames[index];
                    if (!audioPlaybackTail.authoredAudioPlaybackOneShotExpiry.TryGetValue(packet, out expiry)) continue;
                    if (now < expiry)
                        audioPlaybackTail.authoredAudioPlaybackPruneAt = Math.Min(audioPlaybackTail.authoredAudioPlaybackPruneAt, expiry);
                    else
                    {
                        audioPlaybackTail.authoredAudioPlaybackOneShotExpiry.Remove(packet);
                        frames.RemoveAt(index);
                        authoredAudioPlaybackHeld--;
                        if (index == 0) authoredAudioPlaybackHoldRetries.Remove(emitterLease);
                    }
                }
                if (frames.Count == 0)
                {
                    authoredAudioPlaybackHold.Remove(emitterLease);
                    authoredAudioPlaybackHoldOrder.RemoveAt(leaseIndex);
                    audioPlaybackTail.authoredAudioPlaybackEmptyHold = frames;
                }
            }
        }

        // A native failure refused this frame. While the in-place budget lasts the head stays
        // where it is; after that the frame is held (never dropped), and a held frame simply
        // keeps its place because the hold itself is its retry budget.
        private bool RecoverAuthoredAudioPlayback(ulong stream, AuthoredAudioDeliveryWire.Frame frame,
            byte[] packet, bool held)
        {
            if (held)
            {
                ReholdAuthoredAudioPlayback(frame.EmitterLease, packet);
                return false;
            }
            if (AuthoredAudioPlaybackRetry(frame.Sequence)) return false;
            if (!HoldAuthoredAudioPlayback(stream, frame, packet)) return false;
            DelayAuthoredAudioHold(frame.EmitterLease);
            authoredAudioPlaybackFailures++;
            return true;
        }

        // The playback scope this frame belonged to is gone: the same terminal rule the
        // transport applies to a no-longer-current owner lease, so the frame is not kept.
        private bool AbandonAuthoredAudioPlayback(bool held)
        {
            if (!held) return false;
            audioPlaybackTail.authoredAudioPlaybackHeldPacket = null;
            authoredAudioPlaybackFailures++;
            return false;
        }

        // Applies one frame, either from the stream (held false) or from the hold (held true).
        // Returns true when the frame was consumed (applied, held, or released as not
        // applicable), false when it stays where it is; a held frame that returns false has
        // already been put back in its place.
        private bool ApplyAuthoredAudioPlaybackFrame(object lease, ulong stream,
            AuthoredAudioDeliveryWire.Frame frame, byte[] packet, bool held)
        {
            float expires;
            AuthoredAudioHeldRetry retry;
            if (held && audioPlaybackTail.authoredAudioPlaybackOneShotExpiry.TryGetValue(packet, out expires)
                && (Time.unscaledTime >= expires || (authoredAudioPlaybackHoldRetries.TryGetValue(frame.EmitterLease, out retry)
                    && retry.attempts >= AuthoredAudioOneShotRetryLimit)))
                return ConsumeAuthoredAudioPlayback(stream, frame, true);
            int reinforcement = ReinforcementAudioDisposition(frame);
            if (reinforcement == 2) return ConsumeAuthoredAudioPlayback(stream, frame, held);
            if (reinforcement < 0)
            {
                if (!held)
                {
                    if (!HoldAuthoredAudioPlayback(stream, frame, packet)) return false;
                    DelayAuthoredAudioHold(frame.EmitterLease);
                    return true;
                }
                ReholdAuthoredAudioPlayback(frame.EmitterLease, packet);
                return false;
            }
            // The source machine never dials its own frame back in; on a client only a frame
            // stamped with the local slot could do that, and the relay excludes the source peer.
            if (frame.Site >= 5 && IsClient && frame.OwnerSlot == AuthoredAudioPluginLocalSlot())
                return ConsumeAuthoredAudioPlayback(stream, frame, held);
            AuthoredAudioPlaybackEmitter emitter;
            if (!authoredAudioPlaybackEmitters.TryGetValue(frame.EmitterLease, out emitter))
            {
                if (frame.Kind != AuthoredAudioDeliveryWire.Event && frame.Kind != AuthoredAudioDeliveryWire.Switch)
                {
                    // A lifecycle frame for an emitter this side never built is not applicable
                    // here, and the receiver says so instead of letting it block the stream.
                    authoredAudioBaselineDebt.RequireBaseline();
                    return ConsumeAuthoredAudioPlayback(stream, frame, held);
                }
                if (authoredAudioPlaybackEmitters.Count + authoredAudioPlaybackCleanup.Count
                    >= AuthoredAudioPlaybackEmitterLimit)
                    return RecoverAuthoredAudioPlayback(stream, frame, packet, held);
                emitter = new AuthoredAudioPlaybackEmitter {
                    ownerLease = frame.OwnerLease, ownerId = frame.OwnerId, guid = frame.Guid, site = frame.Site };
                if (frame.Site != 6)
                {
                    string name = "EtgmAudio_" + stream + "_" + frame.EmitterLease;
                    if (frame.Site <= 4 && authoredAudioPlaybackIdle.Count != 0)
                        emitter.gameObject = authoredAudioPlaybackIdle.Pop();
                    if (emitter.gameObject == null) emitter.gameObject = new GameObject(name);
                    else emitter.gameObject.name = name;
                }
                authoredAudioPlaybackEmitters.Add(frame.EmitterLease, emitter);
                if (emitter.gameObject != null)
                {
                    emitter.registrationAttempted = true;
                    try
                    {
                        emitter.registered = AkSoundEngine.RegisterGameObj(emitter.gameObject) == AKRESULT.AK_Success;
                        if (emitter.registered) MarkOwnedAudioEmitterRegistered(emitter.gameObject, true);
                        else emitter.registrationAttempted = false;
                    }
                    catch
                    {
                        QueueAuthoredAudioPlaybackCleanup(frame.EmitterLease, emitter);
                        // The tick-level catch owns exception paths so one attempt is counted once.
                        throw;
                    }
                    if (!emitter.registered)
                    {
                        QueueAuthoredAudioPlaybackCleanup(frame.EmitterLease, emitter);
                        return RecoverAuthoredAudioPlayback(stream, frame, packet, held);
                    }
                }
            }
            if (!AuthoredAudioPlaybackCurrent(lease, stream)) return AbandonAuthoredAudioPlayback(held);
            if (emitter.ownerLease != frame.OwnerLease
                || emitter.ownerId != frame.OwnerId || emitter.guid != frame.Guid)
            {
                // The emitter this side built no longer matches the frame's wire identity. The
                // published contract keeps that frame where it is (it is not posted), and a held
                // frame keeps its place the same way, so nothing is dropped here either.
                authoredAudioBaselineDebt.RequireBaseline();
                if (held) ReholdAuthoredAudioPlayback(frame.EmitterLease, packet);
                return false;
            }
            // A gun lease can first appear as a duck (Site 6) frame, which owns no object; the
            // first gun frame of that same tenure upgrades the entry to a registered emitter.
            if (emitter.gameObject == null && frame.Site != 6
                && (frame.Kind == AuthoredAudioDeliveryWire.Event || frame.Kind == AuthoredAudioDeliveryWire.Switch))
            {
                if (authoredAudioPlaybackEmitters.Count + authoredAudioPlaybackCleanup.Count
                    >= AuthoredAudioPlaybackEmitterLimit)
                    return RecoverAuthoredAudioPlayback(stream, frame, packet, held);
                emitter.gameObject = new GameObject("EtgmAudio_" + stream + "_" + frame.EmitterLease);
                emitter.site = frame.Site;
                emitter.registrationAttempted = true;
                if (AkSoundEngine.RegisterGameObj(emitter.gameObject) != AKRESULT.AK_Success)
                {
                    QueueAuthoredAudioPlaybackCleanup(frame.EmitterLease, emitter);
                    return RecoverAuthoredAudioPlayback(stream, frame, packet, held);
                }
                emitter.registered = true;
                MarkOwnedAudioEmitterRegistered(emitter.gameObject, true);
            }
            if (frame.Kind == AuthoredAudioDeliveryWire.End)
            {
                if (!ConsumeAuthoredAudioPlayback(stream, frame, held)) return false;
                AuthoredAudioPlaybackDuckRecover(ref emitter.duckLowered);
                if (emitter.playedEnemySwitchEvent) emitter.recycleLease = lease;
                QueueAuthoredAudioPlaybackCleanup(frame.EmitterLease, emitter);
                return true;
            }
            if (frame.Kind == AuthoredAudioDeliveryWire.Switch)
            {
                if (emitter.gameObject == null) return RecoverAuthoredAudioPlayback(stream, frame, packet, held);
                if (!AuthoredAudioPlaybackCurrent(lease, stream)) return AbandonAuthoredAudioPlayback(held);
                // SetSwitch is deterministic: a native refusal keeps the head for a retry instead
                // of consuming the switch state the following events depend on.
                if (!AuthoredAudioPlaybackSetSwitch(frame.Name, emitter.gameObject))
                    return RecoverAuthoredAudioPlayback(stream, frame, packet, held);
                if (!ConsumeAuthoredAudioPlayback(stream, frame, held)) return false;
                return AuthoredAudioPlaybackCurrent(lease, stream);
            }
            if (frame.Site == 6)
            {
                // Duck frames are global GameManager events: no per-emitter GameObject, the real
                // Wwise mixer path is the manager object itself.
                if (frame.Kind != AuthoredAudioDeliveryWire.Event) return ConsumeAuthoredAudioPlayback(stream, frame, held);
                GameObject manager = AuthoredAudioGameManagerObject();
                if (manager == null) return RecoverAuthoredAudioPlayback(stream, frame, packet, held);
                if (!AuthoredAudioPlaybackCurrent(lease, stream)) return AbandonAuthoredAudioPlayback(held);
                // Once PostEvent is entered its outcome can be indeterminate. Never retry it blindly.
                if (!ConsumeAuthoredAudioPlayback(stream, frame, held)) return false;
                emitter.postAttempted = true;
                if (frame.Name == AuthoredAudioPlaybackLower) emitter.duckLowered = true;
                else if (frame.Name == AuthoredAudioPlaybackStop) emitter.duckLowered = false;
                AuthoredAudioPlaybackPostEvent(frame.Name, manager);
                return AuthoredAudioPlaybackCurrent(lease, stream);
            }
            // AkGameObj's default 2D projection uses y as the Wwise z coordinate.
            emitter.gameObject.transform.position = new Vector3(frame.X, frame.Y, frame.Z);
            if (AkSoundEngine.SetObjectPosition(emitter.gameObject, frame.X, frame.Y, frame.Y,
                0f, 0f, 1f, 0f, 1f, 0f) != AKRESULT.AK_Success)
                return RecoverAuthoredAudioPlayback(stream, frame, packet, held);
            if (!AuthoredAudioPlaybackCurrent(lease, stream)) return AbandonAuthoredAudioPlayback(held);
            bool enemySwitchEvent = frame.Kind == AuthoredAudioDeliveryWire.Event && frame.Site <= 4
                && (string.Equals(frame.Name, "Play_ENM_hurt", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(frame.Name, "Play_ENM_death", StringComparison.OrdinalIgnoreCase));
            if (enemySwitchEvent)
            {
                string enemySwitch = AuthoredAudioEnemySwitch(frame);
                bool applied = string.IsNullOrEmpty(enemySwitch)
                    || AkSoundEngine.SetSwitch("CHR_Enemy", enemySwitch, emitter.gameObject) == AKRESULT.AK_Success;
                if (!object.ReferenceEquals(lease, authoredAudioPlaybackLease)) return AbandonAuthoredAudioPlayback(held);
                if (!applied)
                    return RecoverAuthoredAudioPlayback(stream, frame, packet, held);
            }
            // Once PostEvent is entered its outcome can be indeterminate. Never retry it blindly.
            if (!ConsumeAuthoredAudioPlayback(stream, frame, held)) return false;
            if (frame.Kind == AuthoredAudioDeliveryWire.Position) return true;
            if (enemySwitchEvent) emitter.playedEnemySwitchEvent = true;
            emitter.postAttempted = true;
            if (string.Equals(frame.Name, AuthoredAudioPlaybackLower, StringComparison.OrdinalIgnoreCase)) emitter.duckLowered = true;
            else if (string.Equals(frame.Name, AuthoredAudioPlaybackStop, StringComparison.OrdinalIgnoreCase)) emitter.duckLowered = false;
            AuthoredAudioPlaybackPostEvent(frame.Name,
                frame.Site == 3 && frame.Name == "Play_OBJ_crystal_shatter_01"
                    && GameManager.HasInstance && GameManager.Instance != null
                    && GameManager.Instance.PrimaryPlayer != null
                    ? GameManager.Instance.PrimaryPlayer.gameObject : emitter.gameObject);
            return AuthoredAudioPlaybackCurrent(lease, stream);
        }

        private void TickAuthoredAudioPlayback()
        {
            if (authoredAudioPlaybackBusy || authoredAudioPlaybackCleaning) return;
            authoredAudioPlaybackBusy = true;
            object lease = authoredAudioPlaybackLease;
            ulong stream = authoredAudioInbox.Stream;
            ulong attempted = 0;
            try
            {
                PruneExpiredAuthoredAudioOneShots();
                for (int i = 0; i < AuthoredAudioPlaybackBudget; i++)
                {
                    byte[] packet;
                    if (!AuthoredAudioPlaybackCurrent(lease, stream) || !authoredAudioInbox.TryBorrowHead(out packet)) break;
                    AuthoredAudioDeliveryWire.Frame frame;
                    if (!AuthoredAudioDeliveryWire.TryRead(packet, ProtocolRevision, out frame)) break;
                    attempted = frame.Sequence;
                    if (authoredAudioPlaybackHold.ContainsKey(frame.EmitterLease))
                    {
                        // This emitter's held frames come first: every later frame of that lease,
                        // including the end of its lease, waits behind them, so its own order is
                        // never inverted and a held event is never deleted by its own end.
                        if (!HoldAuthoredAudioPlayback(stream, frame, packet)) break;
                        continue;
                    }
                    if (!ApplyAuthoredAudioPlaybackFrame(lease, stream, frame, packet, false)) break;
                }
                attempted = 0;
                for (int i = 0; i < AuthoredAudioPlaybackHoldBudget; i++)
                {
                    byte[] packet;
                    if (!TryTakeAuthoredAudioPlayback(out packet)) break;
                    audioPlaybackTail.authoredAudioPlaybackHeldPacket = packet;
                    AuthoredAudioDeliveryWire.Frame frame;
                    if (!AuthoredAudioDeliveryWire.TryRead(packet, ProtocolRevision, out frame))
                    {
                        audioPlaybackTail.authoredAudioPlaybackHeldPacket = null;
                        authoredAudioPlaybackFailures++;
                        continue;
                    }
                    if (!AuthoredAudioPlaybackCurrent(lease, stream))
                    {
                        AbandonAuthoredAudioPlayback(true);
                        break;
                    }
                    ApplyAuthoredAudioPlaybackFrame(lease, stream, frame, packet, true);
                }
            }
            catch
            {
                authoredAudioPlaybackFailures++;
                // Exception paths: a held frame that has not entered PostEvent goes back to its
                // place; one that has is indeterminate and is never replayed. The stream head
                // follows the same in-place-then-hold rule as the returned failures.
                if (audioPlaybackTail.authoredAudioPlaybackHeldPacket != null)
                {
                    AuthoredAudioDeliveryWire.Frame pending;
                    if (AuthoredAudioDeliveryWire.TryRead(audioPlaybackTail.authoredAudioPlaybackHeldPacket, ProtocolRevision, out pending))
                        ReholdAuthoredAudioPlayback(pending.EmitterLease, audioPlaybackTail.authoredAudioPlaybackHeldPacket);
                    audioPlaybackTail.authoredAudioPlaybackHeldPacket = null;
                }
                else if (attempted != 0)
                {
                    byte[] stuck; AuthoredAudioDeliveryWire.Frame head;
                    if (authoredAudioInbox.TryBorrowHead(out stuck)
                        && AuthoredAudioDeliveryWire.TryRead(stuck, ProtocolRevision, out head)
                        && head.Sequence == attempted
                        && !AuthoredAudioPlaybackRetry(attempted)
                        && HoldAuthoredAudioPlayback(stream, head, stuck)) DelayAuthoredAudioHold(head.EmitterLease);
                }
                authoredAudioBaselineDebt.RequireBaseline();
                EnsureAuthoredAudioDeliveryScope();
            }
            finally
            {
                audioPlaybackTail.authoredAudioPlaybackHeldPacket = null;
                authoredAudioPlaybackBusy = false;
                DrainAuthoredAudioPlaybackCleanup();
            }
        }

        private void QueueAuthoredAudioPlaybackCleanup(ulong id, AuthoredAudioPlaybackEmitter emitter)
        {
            AuthoredAudioPlaybackEmitter current;
            if (authoredAudioPlaybackEmitters.TryGetValue(id, out current) && object.ReferenceEquals(current, emitter))
                authoredAudioPlaybackEmitters.Remove(id);
            if (!authoredAudioPlaybackCleanup.Contains(emitter)) authoredAudioPlaybackCleanup.Add(emitter);
        }

        // --- #220 host uplink playback lane -----------------------------------------------------
        private int AuthoredAudioUplinkPlaybackEmitterTotal()
        {
            int total = 0;
            foreach (AuthoredAudioUplinkEndpoint endpoint in authoredAudioUplinks.Values)
                total += endpoint.lane.emitters.Count + endpoint.lane.cleanup.Count;
            return total;
        }

        private void DrainAuthoredAudioUplinkLaneCleanup(AuthoredAudioUplinkLane lane)
        {
            if (lane.cleaning || lane.cleanup.Count == 0) return;
            lane.cleaning = true;
            try
            {
                for (int index = 0, remaining = lane.cleanup.Count; remaining > 0; remaining--)
                {
                    AuthoredAudioUplinkEmitter emitter = lane.cleanup[index++];
                    try
                    {
                        if (emitter.gameObject != null)
                        {
                            if (emitter.registered && emitter.postAttempted && !emitter.stopped)
                            {
                                AkSoundEngine.StopAll(emitter.gameObject);
                                emitter.stopped = true;
                            }
                            if (emitter.registrationAttempted && !emitter.unregistered)
                            {
                                if (AkSoundEngine.UnregisterGameObj(emitter.gameObject) != AKRESULT.AK_Success)
                                    continue;
                                emitter.unregistered = true;
                                MarkOwnedAudioEmitterRegistered(emitter.gameObject, false);
                            }
                            UnityEngine.Object.Destroy(emitter.gameObject);
                        }
                        lane.cleanup.RemoveAt(--index);
                    }
                    catch
                    {
                        lane.failures++;
                        authoredAudioBaselineDebt.RequireBaseline();
                    }
                }
            }
            finally { lane.cleaning = false; }
        }

        private void QueueAuthoredAudioUplinkCleanup(AuthoredAudioUplinkLane lane, ulong id, AuthoredAudioUplinkEmitter emitter)
        {
            AuthoredAudioUplinkEmitter current;
            if (lane.emitters.TryGetValue(id, out current) && object.ReferenceEquals(current, emitter))
                lane.emitters.Remove(id);
            if (!lane.cleanup.Contains(emitter)) lane.cleanup.Add(emitter);
        }

        private void AuthoredAudioUplinkDuckRecover(AuthoredAudioUplinkLane lane, ref bool lowered)
        {
            if (!lowered) return;
            lowered = false;
            GameObject manager = AuthoredAudioGameManagerObject();
            if (manager == null) return;
            AuthoredAudioPlaybackPostEvent(AuthoredAudioPlaybackStop, manager);
        }

        private void ClearAuthoredAudioUplinkLane(AuthoredAudioUplinkLane lane)
        {
            if (lane == null) return;
            foreach (AuthoredAudioUplinkEmitter emitter in lane.emitters.Values)
            {
                if (emitter.duckLowered) AuthoredAudioUplinkDuckRecover(lane, ref emitter.duckLowered);
                lane.cleanup.Add(emitter);
            }
            lane.emitters.Clear();
            DrainAuthoredAudioUplinkLaneCleanup(lane);
        }

        // Returns true when the head was handled (consumed or moved into the lane's cleanup).
        // A false return keeps the head in place for the next tick: a transient native refusal
        // must never drop the record or let a later frame overtake it.
        private bool ApplyAuthoredAudioUplinkHead(AuthoredAudioUplinkEndpoint endpoint,
            AuthoredAudioDeliveryWire.Frame frame, byte[] packet, out bool consumed, out bool held)
        {
            consumed = false;
            held = false;
            AuthoredAudioUplinkLane lane = endpoint.lane;
            if (lane.busy || lane.cleaning) return true;
            lane.busy = true;
            try
            {
                // The relay already excludes the source peer; this is the structural second fence.
                if (frame.OwnerSlot == (byte)AuthoredAudioPluginLocalSlot()) { consumed = true; return true; }
                AuthoredAudioUplinkEmitter emitter;
                if (!lane.emitters.TryGetValue(frame.EmitterLease, out emitter))
                {
                    if (frame.Kind != AuthoredAudioDeliveryWire.Event && frame.Kind != AuthoredAudioDeliveryWire.Switch)
                    {
                        authoredAudioBaselineDebt.RequireBaseline();
                        consumed = true;
                        return true;
                    }
                    if (AuthoredAudioUplinkPlaybackEmitterTotal() >= AuthoredAudioPlaybackEmitterLimit) return false;
                    emitter = new AuthoredAudioUplinkEmitter {
                        ownerLease = frame.OwnerLease, ownerId = frame.OwnerId, guid = frame.Guid, site = frame.Site };
                    if (frame.Site != 6)
                        emitter.gameObject = new GameObject("EtgmAudioUp_" + endpoint.slot + "_" + frame.EmitterLease);
                    lane.emitters.Add(frame.EmitterLease, emitter);
                    if (emitter.gameObject != null)
                    {
                        emitter.registrationAttempted = true;
                        if (AkSoundEngine.RegisterGameObj(emitter.gameObject) != AKRESULT.AK_Success)
                        {
                            QueueAuthoredAudioUplinkCleanup(lane, frame.EmitterLease, emitter);
                            return false;
                        }
                        emitter.registered = true;
                        MarkOwnedAudioEmitterRegistered(emitter.gameObject, true);
                    }
                }
                if (emitter.ownerLease != frame.OwnerLease || emitter.ownerId != frame.OwnerId
                    || emitter.guid != frame.Guid)
                {
                    authoredAudioBaselineDebt.RequireBaseline();
                    return false;
                }
                if (frame.Kind == AuthoredAudioDeliveryWire.End)
                {
                    consumed = true;
                    AuthoredAudioUplinkDuckRecover(lane, ref emitter.duckLowered);
                    QueueAuthoredAudioUplinkCleanup(lane, frame.EmitterLease, emitter);
                    return true;
                }
                if (emitter.gameObject == null && frame.Site != 6
                    && (frame.Kind == AuthoredAudioDeliveryWire.Event || frame.Kind == AuthoredAudioDeliveryWire.Switch))
                {
                    if (AuthoredAudioUplinkPlaybackEmitterTotal() >= AuthoredAudioPlaybackEmitterLimit) return false;
                    emitter.gameObject = new GameObject("EtgmAudioUp_" + endpoint.slot + "_" + frame.EmitterLease);
                    emitter.site = frame.Site;
                    emitter.registrationAttempted = true;
                    if (AkSoundEngine.RegisterGameObj(emitter.gameObject) != AKRESULT.AK_Success)
                    {
                        QueueAuthoredAudioUplinkCleanup(lane, frame.EmitterLease, emitter);
                        return false;
                    }
                    emitter.registered = true;
                    MarkOwnedAudioEmitterRegistered(emitter.gameObject, true);
                }
                if (frame.Site == 6)
                {
                    if (frame.Kind != AuthoredAudioDeliveryWire.Event) { consumed = true; return true; }
                    GameObject manager = AuthoredAudioGameManagerObject();
                    if (manager == null) return false;
                    consumed = true;
                    emitter.postAttempted = true;
                    if (frame.Name == AuthoredAudioPlaybackLower) emitter.duckLowered = true;
                    else if (frame.Name == AuthoredAudioPlaybackStop) emitter.duckLowered = false;
                    AuthoredAudioPlaybackPostEvent(frame.Name, manager);
                    return true;
                }
                if (frame.Kind == AuthoredAudioDeliveryWire.Switch)
                {
                    if (emitter.gameObject == null) return false;
                    if (!AuthoredAudioPlaybackSetSwitch(frame.Name, emitter.gameObject)) return false;
                    consumed = true;
                    return true;
                }
                if (emitter.gameObject == null) return false;
                emitter.gameObject.transform.position = new Vector3(frame.X, frame.Y, frame.Z);
                if (AkSoundEngine.SetObjectPosition(emitter.gameObject, frame.X, frame.Y, frame.Y,
                    0f, 0f, 1f, 0f, 1f, 0f) != AKRESULT.AK_Success) return false;
                consumed = true;
                if (frame.Kind == AuthoredAudioDeliveryWire.Position) return true;
                emitter.postAttempted = true;
                AuthoredAudioPlaybackPostEvent(frame.Name, emitter.gameObject);
                return true;
            }
            catch
            {
                lane.failures++;
                authoredAudioBaselineDebt.RequireBaseline();
                // Sticky consumption: once this frame committed to the native PostEvent it must
                // never be re-posted, even if that call threw (a retry could double the sound).
                // Failures before the commit stay retryable and hit the bounded head retry above.
                return consumed;
            }
            finally
            {
                lane.busy = false;
                DrainAuthoredAudioUplinkLaneCleanup(lane);
            }
        }
    }
}
