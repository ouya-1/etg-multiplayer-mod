using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Net;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // Blank synchronization as a reliable, idempotent transaction
    // (docs/host-stutter-sync-plan-v2.md section 5 "游戏事务"; adversarial
    // review 2026-09-11, action 2).
    //
    // Wire format, MsgBlankUsed (0x80), inside the world envelope:
    //   [4] type  [5] slot  [6] flags  [7] ProtocolRevision
    //   [8..11] center.x   [12..15] center.y
    //   [16..19] radius    [20..23] timeAtMaxRadius
    //   [24..27] uint transaction id (client request) / uint relay sequence (host)
    //   [28..31] uint capability revision (digest of the named ids; 0 = none)
    //   [32] capability id count  [33..35] reserved
    //   [36..] int32 capability item ids in inventory order; minimum packet size is 52 bytes
    // Flags: bit0 silent, bit1 breaksWalls, bit2 breaksObjects,
    //        bit3 host-authored relay, bit4 this is the host's own blank.
    //
    // The capability block is protocol 29 (R9, plan 12.4): it names the initiator's blank-modification
    // items by id only.  The host resolves those ids against its own database and recomputes every
    // number, so no strength value is ever taken from the wire.
    //
    // MsgBlankAck (0x84):
    //   [4] type  [5] slot  [6] status (0 rejected, 1 accepted, 2 executed)
    //   [7] ProtocolRevision  [8..11] uint transaction id  [12] reason
    //
    // Semantics:
    //   * A client's local blank already played natively; it then requests the
    //     authoritative run at the same center and parameters and retransmits
    //     until the host acknowledges.  Acceptance is registered only after the
    //     request is admitted, so a full queue does not poison the retry.
    //   * The host dedupes by (connection generation, session epoch, floor,
    //     transaction), applies the effect with the *source* parameters, and
    //     never reads the host's own passive items for a remote blank.
    //   * Receivers replay the effect without running their local player's
    //     items, without radial damage and without breaking props: that is the
    //     authoritative host's job.  They still clear their enemy-projectile
    //     replicas (that is the visual the user reported missing).
    //   * Silent blanks (the coop revive puff) are replicated too: no VFX and
    //     no sound, but the authoritative clear (including the small radial
    //     damage and knockback the native call performs) and the replica
    //     cleanup still happen, so every process ends with the same live
    //     bullets and the same enemy health.  Without this a silent revive left
    //     bullets alive on the other screens; the deliberate consequence is
    //     that a revive puff now damages nearby enemies authoritatively once,
    //     on the host, instead of only on the reviving client's own screen.
    public partial class EtgMultiplayerPlugin
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct BlankWireBits
        {
            [FieldOffset(0)] public uint UINT;
            [FieldOffset(0)] public int INT;
            [FieldOffset(0)] public float FLOAT;
            [FieldOffset(0)] public byte B0;
            [FieldOffset(1)] public byte B1;
            [FieldOffset(2)] public byte B2;
            [FieldOffset(3)] public byte B3;
        }

        private static void WriteBlankBits(byte[] data, int offset, uint value)
        {
            BlankWireBits bits = new BlankWireBits { UINT = value };
            if (data == null) throw new ArgumentNullException("destinationArray");
            if (offset < 0) throw new ArgumentOutOfRangeException("destinationIndex");
            if (offset > data.Length - 4) throw new ArgumentException();
            data[offset] = bits.B0;
            data[offset + 1] = bits.B1;
            data[offset + 2] = bits.B2;
            data[offset + 3] = bits.B3;
        }

        private static void WriteBlankBits(byte[] data, int offset, int value)
        {
            BlankWireBits bits = new BlankWireBits { INT = value };
            if (data == null) throw new ArgumentNullException("destinationArray");
            if (offset < 0) throw new ArgumentOutOfRangeException("destinationIndex");
            if (offset > data.Length - 4) throw new ArgumentException();
            data[offset] = bits.B0;
            data[offset + 1] = bits.B1;
            data[offset + 2] = bits.B2;
            data[offset + 3] = bits.B3;
        }

        private static void WriteBlankBits(byte[] data, int offset, float value)
        {
            BlankWireBits bits = new BlankWireBits { FLOAT = value };
            data[offset] = bits.B0;
            data[offset + 1] = bits.B1;
            data[offset + 2] = bits.B2;
            data[offset + 3] = bits.B3;
        }

        private const byte MsgBlankUsed = 0x80;
        private const byte MsgBlankAck = 0x84;
        // Minimum layout retains the original four ID slots; longer requests carry the full count.
        private const int BlankDatagramSize = 52;
        private const int BlankCapabilityRevisionOffset = 28;
        private const int BlankCapabilityCountOffset = 32;
        private const int BlankCapabilityIdsOffset = 36;
        private const int BlankAckDatagramSize = 16;
        private const byte BlankFlagSilent = 0x01;
        private const byte BlankFlagBreaksWalls = 0x02;
        private const byte BlankFlagBreaksObjects = 0x04;
        private const byte BlankFlagRelay = 0x08;
        private const byte BlankFlagReflectsBullets = 0x20;
        private const byte BlankAckRejected = 0;
        private const byte BlankAckAccepted = 1;
        private const byte BlankAckExecuted = 2;
        private const byte BlankReasonNone = 0;
        private const byte BlankReasonBusy = 1;
        private const byte BlankReasonStale = 2;
        private const byte BlankReasonInvalid = 3;
        private static Action<SilencerInstance, BlankModificationItem, Vector2, PlayerController> blankAdditionalEffects;
        private static SilencerInstance blankDamageSilencer;
        private static BlankEffectSpec blankDamageCapability;

        private const int PendingBlankCapacity = 32;         // total queued replays
        private const int BlankRequestsPerConnection = 8;    // accepted, not yet executed
        private const float BlankRequestRetryInterval = 0.4f;
        private const float BlankRequestDeadline = 3.0f;
        private const float BlankReplayExpiry = 2.5f;
        private const int BlankRelayRetransmits = 6;
        private const float BlankRelayRetransmitInterval = 0.5f;

        private int environmentActorSlot = -1;
        private float environmentActorExpiresAt = -1f;
        private long blanksBroadcastReceived;
        // Accepted blank requests per requesting slot (host side).
        private readonly long[] blankRequestsBySlot = new long[4];
        private long blankReplays;
        private bool replayingBlank;
        // Suppresses the Table Tech blank emission while a host flip is being
        // replayed locally: that flip's blank is replicated by the host.
        private float remoteTableFlipUntil = -1f;
        // Set by the environment replay paths right before they replay a
        // remote table flip, so the Table Tech blank of a replayed flip is not
        // sent back to the network (the flipping player's copy is).
        public void MarkRemoteTableFlip() { remoteTableFlipUntil = Time.unscaledTime + 1.5f; }

        // ---- diagnostics (read by the four-player fixtures) ----
        private long blankRequestsSent, blankRequestRetries, blankRequestFailures;
        // R9 (plan 12.4) enhanced Blank: what the initiator's capabilities did.  These are the numbers
        // the fixtures read to prove the capability path was really taken (and not silently skipped).
        private long blankCapabilitySent, blankCapabilityAccepted, blankCapabilityRejected;
        private long blankCapabilityItems;
        private string blankCapabilityLast = "none", blankCapabilityLastRefusal = "none";
        private long blankRequestsAccepted, blankRequestsDuplicate, blankRequestsStale;
        private long blankQueueRejects, blankAcksReceived, blankExecutedAcks;
        private long blankExecutions, blankDuplicateRelays, blankStaleRelays;
        private long blankReplaySkips, blankReplayExpired, blankInvalidDatagrams;
        // Protocol 23: relays of this slot's own blanks, committed on receipt
        // without a replay (the effect already ran natively here).
        private long blankRelayOwnEchoes;
        // R6-P03: control-class reservations refused in a frame (should stay 0:
        // control owns its share).
        private long blankAckReserveRefusals;
        // F7: host-side queued blanks dropped because their connection was
        // replaced or discarded before execution.
        private long blankStaleGenerationRejects;
        private uint blankTransactionCounter;
        // Last host-executed transaction and how often it was really executed:
        // a reliable transaction must execute exactly once no matter how many
        // copies of the request arrive, and the fixtures assert it per txn
        // instead of by a process-wide counter that other native blanks (a
        // MinorBreakable MINOR_BLANKABLES proc, for one) can move.
        private uint blankLastExecutedTxn;
        private long blankLastTxnExecutions;
        // Bounded per-transaction execution history: "executed exactly once"
        // must be answerable for a *named* transaction even when an unrelated
        // native blank (a MINOR_BLANKABLES pot proc) lands in between.
        private readonly Dictionary<uint, long> blankExecutionCounts = new Dictionary<uint, long>();
        private readonly List<uint> blankExecutionOrder = new List<uint>();
        // Client side, the same idea for a relayed event: the last relay
        // sequence this process replayed and how often it replayed it.
        private uint blankLastReplayedSeq;
        private long blankLastSeqReplays;
        private readonly float[] blankServiceAt = new float[4];

        private sealed class PendingBlankRequest
        {
            public byte[] packet;
            public uint txn;
            public float firstSentAt;
            public float nextRetryAt;
            public int attempts;
        }

        private readonly Dictionary<uint, PendingBlankRequest> blankPendingRequests =
            new Dictionary<uint, PendingBlankRequest>();

        private sealed class PendingBlankReplay
        {            public Vector2 center;
            public float radius;
            public float timeAtMaxRadius;
            public bool silent;
            public bool breaksWalls;
            public bool breaksObjects;
            public byte slot;
            public uint txn;          // request transaction (host) / relay seq (client)
            public int floor;
            public uint epoch;
            public float receivedAt;
            public bool hostReplay;   // host executing a client's request
            public PeerHandle source; // host side: the requesting connection
            // R2: the raw datagram (payload hash for the reliable stream) and the
            // origin namespace it belongs to, so commit/abort land in the same
            // namespace the admission used.
            public byte[] rawPacket;
            public uint originBinding;
            // The namespace floor is pinned when the event is admitted: a queue
            // item must not be looked up under a later floor's namespace.
            public ushort namespaceFloor;
            // F7: identity of the connection that authored the request.  A
            // slot is not a connection; without this check a replaced
            // connection could receive the previous connection's effect and
            // ledger update.
            public uint connectionGeneration;
            // R9 (plan 12.4): the initiator's blank-modification capability, already resolved against
            // this build's own database when the request was admitted.  Null means "no supported
            // capability", which leaves the blank behaving exactly as it did before this feature.
            public BlankEffectSpec capability;
        }

        private readonly List<PendingBlankReplay> pendingBlankReplays = new List<PendingBlankReplay>();
        // R2 (plan 5.2 step 8): the blank counter lives in its own
        // (WireSession, origin incarnation, floor, stream) namespace and starts
        // from 1 there.  A floor change opens a new namespace instead of reusing
        // the old ledger, so "txn 1 on floor 2" is a legal new event while a late
        // packet for floor 1 is answered by floor 1's own record.
        private readonly ReliableStreamRegistry blankStreams = new ReliableStreamRegistry();
        // Client side: relays are deduplicated per origin namespace, so two
        // origins that both number their events from 1 do not collide.
        private Guid runBranchId;
        private uint currentEnvelopeBinding;
        private long blankFloorNamespacesDropped;
        private long blankCausalOrderDeferrals;
        private float blankCausalDiagAt;

        private Guid CurrentBranchId()
        {
            if (runBranchId == Guid.Empty)
                runBranchId = DeriveGuid("etgm-branch|" + participantId.ToString("N") + "|"
                    + sessionSeedCache.ToString() + "|" + sessionEpoch.ToString());
            if (runBranchId == Guid.Empty) runBranchId = Guid.NewGuid();
            return runBranchId;
        }

        private ReliableStreamRegistry.NamespaceKey BlankNamespace(uint binding, ushort floor)
        {
            return new ReliableStreamRegistry.NamespaceKey(wireSessionId, WireProtocol.OriginKey(binding),
                floor, TransactionDomains.Blank);
        }

        private ReliableTransactionReceiver BlankReceiverFor(Peer connection)
        {
            uint binding = connection != null ? connection.originBinding : 0u;
            if (binding == 0u && connection != null) binding = BindPeerOrigin(connection);
            return blankStreams.ReceiverFor(BlankNamespace(binding, NormalizedBlankFloor()));
        }

        // The relay stream is ONE host broadcast stream: the host numbers every
        // relayed event from a single counter, so a client must key its receiver
        // by floor, not by origin.  Keying by origin made each origin's view a
        // sparse subset of the global sequence, which left permanent holes and
        // stalled the causal prefix.
        private ReliableTransactionReceiver BlankRelayReceiver(uint ignoredBinding)
        {
            return blankStreams.ReceiverFor(BlankNamespace(0u, NormalizedBlankFloor()));
        }

        private ushort NormalizedBlankFloor()
        {
            int floor = IsClient ? myFloor : hostFloorCounter;
            return floor <= 0 ? (ushort)0 : (ushort)floor;
        }

        // Called on every floor change: the previous floor's blank namespaces
        // are dropped as a unit (counter, ledger, in-flight), not just the send
        // counter, and their queued work is refused by the apply-time check.
        private void DropBlankFloorNamespaces(ushort floor)
        {
            if (floor == 0) return;
            int dropped = blankStreams.DropWhere(wireSessionId, Guid.Empty, floor, TransactionDomains.Blank);
            if (dropped > 0)
            {
                blankFloorNamespacesDropped += dropped;
                LogBoth("Blank namespaces dropped for floor " + floor + ": " + dropped);
            }
        }

        // One floor transition moves counter, ledger, in-flight and queued work
        // together (plan 5.2 step 8) instead of only zeroing the send counter.
        // The host retransmits a relay six times over ~3s, so a hole is given
        // two retransmission windows before it is declared lost.  The grace is
        // deliberately shorter than the replay deadline: an event that is only
        // WAITING behind a lost predecessor must still run inside its own
        // deadline, otherwise a single lost datagram would expire every event
        // behind it.  The miss itself is recorded, not hidden.
        private const float BlankRelayGapGrace = 1.2f;
        private float blankRelayGapSince = -1f;
        private ulong blankRelayGapSeq;
        private long blankRelayGapsAbandoned;

        private void TickBlankRelayGap()
        {
            if (!IsClient) return;
            ReliableTransactionReceiver relay = BlankRelayReceiver(0u);
            if (relay.TrackedCount == 0) { blankRelayGapSince = -1f; return; }
            ulong head = relay.TerminalPrefix;
            if (relay.StateOfSequence(head) != TxnState.Unknown) { blankRelayGapSince = -1f; return; }
            if (blankRelayGapSeq != head)
            {
                blankRelayGapSeq = head;
                blankRelayGapSince = Time.unscaledTime;
                return;
            }
            if (blankRelayGapSince > 0f && Time.unscaledTime - blankRelayGapSince > BlankRelayGapGrace)
            {
                if (relay.AbandonMissingHead(head, 1u))
                {
                    blankRelayGapsAbandoned++;
                    LogBoth("Blank relay sequence " + head + " never arrived; abandoned so the stream continues.");
                }
                blankRelayGapSince = -1f;
            }
        }

        private void BeginBlankFloorNamespace(int oldFloor, int newFloor)
        {
            if (oldFloor == newFloor) return;
            // V-1 遗留③：换层打点（同一时间轴，见 MarkFrameEvent）。
            MarkFrameEvent("floor " + oldFloor + "->" + newFloor);
            DropBlankFloorNamespaces(oldFloor > 0 ? (ushort)oldFloor : (ushort)0);
            blankTransactionCounter = 0;
            for (int i = pendingBlankReplays.Count - 1; i >= 0; i--)
                if (pendingBlankReplays[i].floor == oldFloor) pendingBlankReplays.RemoveAt(i);
            blankPendingRequests.Clear();
            LogBoth("Blank namespace for floor " + newFloor + " opened (send counter restarts at 1).");
        }

        private ReliableTransactionReceiver BlankReceiverForPending(PendingBlankReplay pending)
        {
            if (pending.hostReplay)
            {
                Peer owner = FindPeerBySlot(pending.slot);
                if (owner == null) return null;
                return blankStreams.ReceiverFor(BlankNamespace(owner.originBinding, pending.namespaceFloor));
            }
            // Client replay: one host broadcast stream for this floor.
            return blankStreams.ReceiverFor(BlankNamespace(0u, pending.namespaceFloor));
        }

        // Strict causal order per namespace: an accepted transaction only runs
        // when every earlier one in its own stream has been decided.  Unrelated
        // peers/domains keep running - this is per stream, not global.
        private bool BlankIsCausalHead(PendingBlankReplay pending)
        {
            ReliableTransactionReceiver receiver = BlankReceiverForPending(pending);
            if (receiver == null) return true;
            ulong head;
            TransactionKey key;
            if (!receiver.TryDequeueReady(out head, out key))
            {
                if (Time.unscaledTime - blankCausalDiagAt > 1f)
                {
                    blankCausalDiagAt = Time.unscaledTime;
                    LogBoth("BLANK-HEAD txn=" + pending.txn + " ns=" + pending.originBinding + "/"
                        + pending.namespaceFloor + " no-head " + receiver.Describe());
                }
                return false;
            }
            if (head != (ulong)pending.txn && Time.unscaledTime - blankCausalDiagAt > 1f)
            {
                blankCausalDiagAt = Time.unscaledTime;
                LogBoth("BLANK-HEAD txn=" + pending.txn + " ns=" + pending.originBinding + "/"
                    + pending.namespaceFloor + " head=" + head + " " + receiver.Describe());
            }
            return head == (ulong)pending.txn;
        }

        // A transaction that will definitely not execute is terminated as
        // Aborted, which is what lets the stream's contiguous prefix advance
        // instead of stalling every later transaction behind it.
        private void AbortBlankTxn(PendingBlankReplay pending, string reason)
        {
            ReliableTransactionReceiver receiver = BlankReceiverForPending(pending);
            if (receiver == null) return;
            uint hash = pending.rawPacket != null ? BlankPayloadHash(pending.rawPacket) : 1u;
            receiver.Abort((ulong)pending.txn, hash);
            LogBoth("Blank txn=" + pending.txn + " aborted (" + reason + ")");
        }

        private static uint BlankPayloadHash(byte[] packet)
        {
            uint hash = 2166136261u;
            for (int i = 6; i < 24 && i < packet.Length; i++) hash = (hash ^ packet[i]) * 16777619u;
            if (packet.Length >= BlankDatagramSize)
            {
                // Requests use the authenticated peer slot. Relays carry the
                // author slot that decides whether this is a commit-only echo.
                if ((packet[6] & BlankFlagRelay) != 0) hash = (hash ^ packet[5]) * 16777619u;
                for (int i = BlankCapabilityRevisionOffset; i <= BlankCapabilityCountOffset; i++)
                    hash = (hash ^ packet[i]) * 16777619u;
                int count = Math.Min((int)packet[BlankCapabilityCountOffset],
                    (packet.Length - BlankCapabilityIdsOffset) / 4);
                // Reserved bytes and unused ID slots have no payload meaning.
                for (int i = BlankCapabilityIdsOffset; i < BlankCapabilityIdsOffset + count * 4; i++)
                    hash = (hash ^ packet[i]) * 16777619u;
            }
            return hash == 0u ? 1u : hash;
        }

        private sealed class BlankRelay
        {
            public byte[] packet;
            public int remaining;
            public float nextSend;
        }

        private readonly List<BlankRelay> blankRelays = new List<BlankRelay>();
        private static readonly HashSet<Projectile> remoteBlankReflections = new HashSet<Projectile>();
        [ThreadStatic]
        private static SilencerInstance activeHandleSilenceInstance;
        private static FieldInfo handleSilenceThisField;

        private void InstallBlankHooks(Harmony harmony)
        {
            MethodInfo additional = AccessTools.Method(typeof(SilencerInstance), "ProcessBlankModificationItemAdditionalEffects");
            harmony.Patch(additional, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin),
                "BlankAdditionalAmmoTranspiler"));
            blankAdditionalEffects = (Action<SilencerInstance, BlankModificationItem, Vector2, PlayerController>)Delegate.CreateDelegate(
                typeof(Action<SilencerInstance, BlankModificationItem, Vector2, PlayerController>), additional);
            harmony.Patch(AccessTools.Method(typeof(SilencerInstance), "HandleSilence"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BlankReflectionPrefix"));
            Type handleSilenceIter = AccessTools.Inner(typeof(SilencerInstance), "<HandleSilence>c__Iterator0");
            if (handleSilenceIter != null)
            {
                handleSilenceThisField = AccessTools.Field(handleSilenceIter, "$this");
                MethodInfo handleSilenceMoveNext = AccessTools.Method(handleSilenceIter, "MoveNext");
                if (handleSilenceMoveNext != null)
                {
                    harmony.Patch(handleSilenceMoveNext,
                        prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "HandleSilenceMoveNextPrefix"),
                        finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "HandleSilenceMoveNextFinalizer"));
                }
            }
            harmony.Patch(AccessTools.Method(typeof(PassiveReflectItem), "ReflectBullet"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BlankReflectionOwnerTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(SilencerInstance), "DestroyBulletsInRange"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BlankRangeTranspiler"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CoopPastDuelBlankRangePostfix"));
            harmony.Patch(AccessTools.Method(typeof(StaticReferenceManager), "RemoveProjectile"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ForgetBlankReflection"));
            harmony.Patch(AccessTools.Method(typeof(StaticReferenceManager), "ForceClearAllStaticMemory"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ClearBlankReflections"));
            harmony.Patch(AccessTools.Method(typeof(SilencerInstance), "TriggerSilencer"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BlankNativeAttributionPrefix"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BlankNativeDamageTranspiler"),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BlankNativeAttributionFinalizer"));
            // ForceBlank is the entry for the consumable blank, the lost-armor
            // blank, the reusable blank and autoblank vest items, blank
            // personality and companion/synergy blanks.
            MethodInfo force = AccessTools.Method(typeof(PlayerController), "ForceBlank");
            if (force != null)
                harmony.Patch(force, postfix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("BlankExecutedPostfix")));
            // Table Tech flips call TableFlipItem.InternalForceBlank directly
            // (SilencerInstance.TriggerSilencer) and never pass through
            // PlayerController.ForceBlank (decompiled TableFlipItem:376).
            MethodInfo tableBlank = AccessTools.Method(typeof(TableFlipItem), "InternalForceBlank");
            if (tableBlank != null)
                harmony.Patch(tableBlank, postfix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("TableBlankPostfix")));
            MethodInfo silencerItemEffect = AccessTools.Method(typeof(SilencerItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            if (silencerItemEffect != null)
                harmony.Patch(silencerItemEffect, postfix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("SilencerItemBlankPostfix")));
            LogBoth("Blank synchronization hooks applied (ForceBlank"
                + (tableBlank != null ? " + TableFlipItem.InternalForceBlank" : "")
                + (silencerItemEffect != null ? " + SilencerItem.DoEffect" : "") + ").");
        }

        public static IEnumerable<CodeInstruction> BlankNativeDamageTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo radialDamage = AccessTools.Method(typeof(Exploder), "DoRadialDamage");
            foreach (CodeInstruction instruction in instructions)
            {
                if (!instruction.Calls(radialDamage))
                {
                    yield return instruction;
                    continue;
                }
                CodeInstruction silencer = new CodeInstruction(OpCodes.Ldarg_0);
                silencer.labels.AddRange(instruction.labels);
                silencer.blocks.AddRange(instruction.blocks);
                yield return silencer;
                yield return new CodeInstruction(OpCodes.Call,
                    AccessTools.Method(typeof(EtgMultiplayerPlugin), "ApplyBlankRadialDamage"));
            }
        }

        public static IEnumerable<CodeInstruction> BlankAdditionalAmmoTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            FieldInfo ammo = AccessTools.Field(typeof(BlankModificationItem), "RegainAmmoFraction");
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.opcode == OpCodes.Ldfld && Equals(instruction.operand, ammo))
                {
                    CodeInstruction user = new CodeInstruction(OpCodes.Ldarg_3);
                    user.labels.AddRange(instruction.labels);
                    user.blocks.AddRange(instruction.blocks);
                    yield return user;
                    yield return new CodeInstruction(OpCodes.Call,
                        AccessTools.Method(typeof(EtgMultiplayerPlugin), "BlankAmmoFraction"));
                }
                else yield return instruction;
            }
        }

        private static float BlankAmmoFraction(BlankModificationItem item, PlayerController user)
        {
            return user != null ? item.RegainAmmoFraction : 0f;
        }

        public static void BlankReflectionPrefix(SilencerInstance __instance, ref bool shouldReflectInstead)
        {
            if (ReferenceEquals(__instance, blankDamageSilencer) && blankDamageCapability != null)
                shouldReflectInstead = blankDamageCapability.reflectsEnemyBullets;
        }

        public static void HandleSilenceMoveNextPrefix(object __instance, out SilencerInstance __state)
        {
            __state = activeHandleSilenceInstance;
            activeHandleSilenceInstance = (__instance != null && handleSilenceThisField != null)
                ? handleSilenceThisField.GetValue(__instance) as SilencerInstance
                : null;
        }

        public static Exception HandleSilenceMoveNextFinalizer(bool __result, SilencerInstance __state, Exception __exception)
        {
            SilencerInstance finished = activeHandleSilenceInstance;
            activeHandleSilenceInstance = __state;
            if ((!__result || __exception != null) && finished != null)
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin != null)
                {
                    plugin.duelBlankerSlots.Remove(finished);
                }
            }
            return __exception;
        }

        public static IEnumerable<CodeInstruction> BlankReflectionOwnerTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo body = AccessTools.PropertyGetter(typeof(BraveBehaviour), "specRigidbody");
            bool ownerLoaded = false;
            foreach (CodeInstruction instruction in instructions)
            {
                if (ownerLoaded && instruction.Calls(body))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "BlankReflectionShooter");
                }
                ownerLoaded = instruction.IsLdarg(2);
                yield return instruction;
            }
        }

        private static IEnumerable<CodeInstruction> BlankRangeTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo immunity = AccessTools.PropertyGetter(typeof(Projectile), "ImmuneToBlanks");
            MethodInfo reflect = AccessTools.Method(typeof(PassiveReflectItem), "ReflectBullet");
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(immunity))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "BlankSkipsProjectile");
                }
                else if (instruction.Calls(reflect))
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ReflectBlankProjectile");
                yield return instruction;
            }
        }

        private static void ReflectBlankProjectile(Projectile projectile, bool retarget, GameActor owner,
            float speed, float scale, float damage, float spread)
        {
            PassiveReflectItem.ReflectBullet(projectile, retarget, owner, speed, scale, damage, spread);
            EtgMultiplayerPlugin plugin = Instance;
            if (owner == null && plugin != null && plugin.hosting && plugin.sessionStarted
                && projectile.Owner == null && !projectile.collidesWithPlayer && projectile.collidesWithEnemies)
            {
                remoteBlankReflections.Add(projectile);
            }
        }

        private static bool BlankSkipsProjectile(Projectile projectile)
        {
            if (projectile.ImmuneToBlanks) return true;
            if (!projectile.collidesWithPlayer && projectile.collidesWithEnemies)
            {
                if (remoteBlankReflections.Count != 0 && projectile.Owner == null && remoteBlankReflections.Contains(projectile))
                    return true;
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin != null && plugin.IsClient && !plugin.hosting && plugin.remoteProjectileIds.ContainsKey(projectile))
                    return true;
            }
            return false;
        }

        private static void ForgetBlankReflection(Projectile __0)
        {
            if (remoteBlankReflections.Count != 0) remoteBlankReflections.Remove(__0);
        }

        private static void ClearBlankReflections()
        {
            remoteBlankReflections.Clear();
        }

        private static SpeculativeRigidbody BlankReflectionShooter(BraveBehaviour newOwner)
        {
            return newOwner != null ? newOwner.specRigidbody : null;
        }

        private static void ApplyBlankRadialDamage(float damage, Vector3 position, float radius,
            bool damagePlayers, bool damageEnemies, bool ignoreDamageCaps, VFXPool hitVFX, SilencerInstance silencer)
        {
            if (ReferenceEquals(silencer, blankDamageSilencer) && blankDamageCapability != null)
            {
                damage += blankDamageCapability.damage;
                radius = Mathf.Max(radius, blankDamageCapability.damageRadius);
            }
            Exploder.DoRadialDamage(damage, position, radius, damagePlayers, damageEnemies, ignoreDamageCaps, hitVFX);
        }

        public static void BlankNativeAttributionPrefix(PlayerController user, ref object __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || !plugin.sessionStarted || user == null
                || user != GameManager.Instance.PrimaryPlayer) return;
            __state = new int[] { plugin.applyingEffectAttributionSlot, plugin.applyingFreezeHitSlot };
            plugin.applyingEffectAttributionSlot = 0;
            plugin.applyingFreezeHitSlot = 0;
        }

        public static void BlankNativeAttributionFinalizer(object __state)
        {
            if (__state == null) return;
            int[] previous = (int[])__state;
            Instance.applyingEffectAttributionSlot = previous[0];
            Instance.applyingFreezeHitSlot = previous[1];
        }

        // Both postfixes take the original arguments through __args instead of
        // by name: Harmony matches by-name arguments against the patched
        // method's parameter names, and a rename in a future game build would
        // silently drop the blank sync.
        public static void BlankExecutedPostfix(PlayerController __instance, object[] __args)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return;
            if (plugin.replayingBlank) return;
            // #20261129-6: Co-op ghost sneeze (PlayerController.cs:2499) calls ForceBlank;
            // dead/ghost players must never relay blanks to teammates.
            if (__instance.IsGhost || plugin.localDowned
                || (__instance.healthHaver != null && __instance.healthHaver.IsDead)
                || IsShadowPlayer(__instance)) return;
            // PlayerController.ForceBlank(float overrideRadius, float
            // overrideTimeAtMaxRadius, bool silent, bool breaksWalls,
            // Vector2? overrideCenter, bool breaksObjects, float overrideForce)
            float radius = ArgFloat(__args, 0, 25f);
            float timeAtMaxRadius = ArgFloat(__args, 1, 0.5f);
            bool silent = ArgBool(__args, 2, false);
            bool breaksWalls = ArgBool(__args, 3, true);
            Vector2? center = __args != null && __args.Length > 4 ? __args[4] as Vector2? : null;
            bool breaksObjects = ArgBool(__args, 5, true);
            Vector2 point = center.HasValue ? center.Value : __instance.CenterPosition;
            plugin.EmitLocalBlank(point, radius, timeAtMaxRadius, silent,
                breaksWalls, breaksObjects, "ForceBlank");
        }

        public static void TableBlankPostfix(TableFlipItem __instance, object[] __args)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return;
            if (plugin.replayingBlank) return;
            // Sibling of #20261129-6: Downed/ghost players must never relay table-flip blanks.
            if (plugin.localDowned || (__instance.Owner != null && __instance.Owner.IsGhost)) return;
            // A host flip replayed locally must not bounce back to the network:
            // the flipping player's own event is the authoritative one.
            if (Time.unscaledTime <= plugin.remoteTableFlipUntil) return;
            // TableFlipItem.InternalForceBlank(Vector2 center, float
            // overrideRadius, float overrideTimeAtMaxRadius, bool silent,
            // bool breaksWalls, bool breaksObjects, float overrideForce,
            // Action<Projectile> customCallback)
            Vector2 center = __args != null && __args.Length > 0 && __args[0] is Vector2
                ? (Vector2)__args[0] : __instance.Owner != null ? __instance.Owner.CenterPosition : Vector2.zero;
            float radius = ArgFloat(__args, 1, 25f);
            float timeAtMaxRadius = ArgFloat(__args, 2, 0.5f);
            bool silent = ArgBool(__args, 3, false);
            bool breaksWalls = ArgBool(__args, 4, true);
            bool breaksObjects = ArgBool(__args, 5, true);
            plugin.EmitLocalBlank(center, radius, timeAtMaxRadius, silent,
                breaksWalls, breaksObjects, "TableTech");
        }

        public static void SilencerItemBlankPostfix(SilencerItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || __0 == null) return;
            if (plugin.replayingBlank) return;
            if (__0.IsGhost || plugin.localDowned
                || (__0.healthHaver != null && __0.healthHaver.IsDead)
                || IsShadowPlayer(__0)) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || __0 != gm.PrimaryPlayer) return;
            plugin.EmitLocalBlank(__0.CenterPosition, __instance.silencerRadius,
                __instance.additionalTimeAtMaxRadius, false, true, true, "SilencerItem");
        }

        private static float ArgFloat(object[] args, int index, float fallback)
        {
            if (args == null || index >= args.Length || !(args[index] is float)) return fallback;
            return (float)args[index];
        }

        private static bool ArgBool(object[] args, int index, bool fallback)
        {
            if (args == null || index >= args.Length || !(args[index] is bool)) return fallback;
            return (bool)args[index];
        }

        private void EmitLocalBlank(Vector2 center, float radius, float timeAtMaxRadius, bool silent,
            bool breaksWalls, bool breaksObjects, string source)
        {
            if (localDowned) return;
            PlayerController localPrimary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (localPrimary != null && (localPrimary.IsGhost
                || (localPrimary.healthHaver != null && localPrimary.healthHaver.IsDead)))
                return;
            blankReplays++;
            if (!IsFinite(center.x) || !IsFinite(center.y)) return;
            if (!(radius > 0f) || radius > 100f || timeAtMaxRadius < 0f || timeAtMaxRadius > 10f)
            {
                blankInvalidDatagrams++;
                LogBoth("Blank " + source + " produced invalid parameters; not replicated (radius="
                    + radius + " time=" + timeAtMaxRadius + ")");
                return;
            }
            if (IsClient)
            {
                BeginBlankRequest(center, radius, timeAtMaxRadius, silent, breaksWalls, breaksObjects,
                    localPrimary != null && localPrimary.HasActiveBonusSynergy(CustomSynergyType.ELDER_BLANK_BULLETS));
            }
            else
            {
                // The host's own blank already ran natively (with the host's
                // items, which is correct for the host).  Relay the same
                // parameters so every client sees and clears the same event.
                environmentActorSlot = 0;
                environmentActorExpiresAt = Time.unscaledTime + 4f;
                LogBoth("Host blank consumed (" + source + "); relaying at " + center);
                BroadcastBlankRelay(center, radius, timeAtMaxRadius, silent, breaksWalls,
                    breaksObjects, 0);
            }
        }

        // ---- client request side ----

        private void BeginBlankRequest(Vector2 center, float radius, float timeAtMaxRadius, bool silent,
            bool breaksWalls, bool breaksObjects, bool reflectsBullets = false)
        {
            uint txn = ++blankTransactionCounter;
            if (txn == 0) txn = ++blankTransactionCounter;
            // What this player's own blank-modification items are: ids and a digest, never numbers.
            // The host recomputes the strength from its own tables, so naming an item it does not
            // have in this build simply contributes nothing.
            uint capabilityRevision;
            GameManager capabilityGame = GameManager.HasInstance ? GameManager.Instance : null;
            int[] capabilityIds = CollectBlankCapabilityIds(
                capabilityGame != null ? capabilityGame.PrimaryPlayer : null, out capabilityRevision);
            byte[] packet = BuildBlankDatagram(center, radius, timeAtMaxRadius, silent, breaksWalls,
                breaksObjects, txn, false, capabilityIds == null ? 0 : capabilityIds.Length, reflectsBullets);
            WriteBlankCapability(packet, capabilityRevision, capabilityIds);
            if (capabilityIds != null && capabilityIds.Length > 0)
            {
                blankCapabilitySent++;
                LogBoth("Blank request txn=" + txn + " names capabilities ["
                    + string.Join(",", Array.ConvertAll(capabilityIds, delegate(int id) { return id.ToString(); }))
                    + "] rev=" + capabilityRevision);
            }
            PendingBlankRequest pending = new PendingBlankRequest();
            pending.packet = packet;
            pending.txn = txn;
            pending.firstSentAt = Time.unscaledTime;
            pending.nextRetryAt = Time.unscaledTime + BlankRequestRetryInterval;
            pending.attempts = 1;
            if (!HasManualPeer)
            {
                // Not connected: nothing to synchronise with.  Counted so a
                // blank that never left the machine is visible.
                blankRequestFailures++;
                LogBoth("Blank request txn=" + txn + " dropped: no host connection");
                return;
            }
            blankPendingRequests[txn] = pending;
            lastBlankRequestPacket = packet;
            SendWorldPacket(packet, manualPeer);
            blankRequestsSent++;
            LogBoth("Blank request txn=" + txn + " (" + DescribeBlank(silent, breaksWalls, breaksObjects)
                + ") at " + center);
        }

        private byte[] lastBlankRequestPacket;

        // Test entry (four-player fixture): retransmits the most recent blank
        // request packet `copies` times over the real socket, exactly as a
        // client whose datagrams were lost would.  Proves the host executes one
        // transaction once no matter how often it is re-sent (review action 2).
        public void ResendLastBlankRequestForTest(int copies)
        {
            if (!IsClient || !HasManualPeer || lastBlankRequestPacket == null) return;
            for (int i = 0; i < copies; i++) SendWorldPacket(lastBlankRequestPacket, manualPeer);
            LogBoth("Blank request txn retransmitted " + copies + " times for the transaction test");
        }

        // Diagnostic accessor for the fixtures: how often the host really
        // executed the named transaction (0 when it is outside the bounded
        // history, i.e. "not in this window").
        public long BlankExecutionsOf(uint txn)
        {
            long count;
            return blankExecutionCounts.TryGetValue(txn, out count) ? count : 0;
        }

        private void TickBlankRequests()
        {
            if (blankPendingRequests.Count == 0) return;
            List<uint> finished = null;
            foreach (KeyValuePair<uint, PendingBlankRequest> pair in blankPendingRequests)
            {
                PendingBlankRequest pending = pair.Value;
                if (Time.unscaledTime < pending.nextRetryAt) continue;
                if (Time.unscaledTime - pending.firstSentAt >= BlankRequestDeadline)
                {
                    if (finished == null) finished = new List<uint>();
                    finished.Add(pair.Key);
                    blankRequestFailures++;
                    LogBoth("Blank request txn=" + pending.txn + " was never acknowledged after "
                        + pending.attempts + " attempts (" + BlankRequestDeadline + "s); the host did not run it");
                    continue;
                }
                SendWorldPacket(pending.packet, manualPeer);
                pending.attempts++;
                pending.nextRetryAt = Time.unscaledTime + BlankRequestRetryInterval;
                blankRequestRetries++;
            }
            if (finished != null)
                for (int i = 0; i < finished.Count; i++) blankPendingRequests.Remove(finished[i]);
        }

        private void HandleBlankAck(byte[] packet)
        {
            if (!IsClient || packet.Length < BlankAckDatagramSize || packet[7] != ProtocolRevision) return;
            uint txn = BitConverter.ToUInt32(packet, 8);
            byte status = packet[6];
            if (status == BlankAckRejected)
            {
                // Rejected because the host was momentarily busy or the request
                // expired: keep the retry alive until the deadline, and never
                // register the transaction as handled here.
                return;
            }
            blankAcksReceived++;
            if (status == BlankAckExecuted) blankExecutedAcks++;
            blankPendingRequests.Remove(txn);
        }

        private static string DescribeBlank(bool silent, bool breaksWalls, bool breaksObjects)
        {
            return (silent ? "silent" : "loud") + (breaksWalls ? " walls" : "")
                + (breaksObjects ? " objects" : "");
        }

        // ---- host request side ----

        private void HandleBlankUsed(byte[] packet, PeerHandle source)
        {
            if (IsClient || !hosting || packet.Length < BlankDatagramSize) return;
            if (packet[7] != ProtocolRevision) { blankInvalidDatagrams++; return; }
            // A request must not carry the relay flag: the direction has to be
            // unambiguous so a client can never inject a host-authored event.
            if ((packet[6] & BlankFlagRelay) != 0) { blankInvalidDatagrams++; return; }
            Peer connection;
            if (!peers.TryGetValue(source, out connection) || connection.assignedSlot <= 0) return;
            if (IsCoopDown(connection.assignedSlot)) return;
            uint txn = BitConverter.ToUInt32(packet, 24);
            if (txn == 0) { blankInvalidDatagrams++; return; }
            float x = BitConverter.ToSingle(packet, 8), y = BitConverter.ToSingle(packet, 12);
            float radius = BitConverter.ToSingle(packet, 16);
            float timeAtMaxRadius = BitConverter.ToSingle(packet, 20);
            if (!IsFinite(x) || !IsFinite(y) || !(radius > 0f) || radius > 100f
                || !IsFinite(timeAtMaxRadius) || timeAtMaxRadius < 0f || timeAtMaxRadius > 10f)
            {
                blankInvalidDatagrams++;
                SendBlankAck((byte)connection.assignedSlot, txn, BlankAckRejected, BlankReasonInvalid, source);
                return;
            }
            ReliableTransactionReceiver ledger = BlankReceiverFor(connection);
            TransactionReceiveResult decision = ledger.Receive((ulong)txn,
                new TransactionKey(CurrentBranchId(), WireProtocol.OriginKey(connection.originBinding),
                    TransactionDomains.Blank, (ulong)txn),
                BlankPayloadHash(packet), Time.unscaledTime,
                pendingBlankReplays.Count < PendingBlankCapacity && ledger.TrackedCount < BlankRequestsPerConnection);
            if (decision.Outcome == ReceiveOutcome.Duplicate)
            {
                // A retransmission (or a re-send under a new delivery number).
                // Answer from the retained state; never execute twice, never
                // resurrect a settled id.
                blankRequestsDuplicate++;
                byte status = decision.State == TxnState.Executed ? BlankAckExecuted
                    : decision.State == TxnState.Accepted || decision.State == TxnState.Executing
                        ? BlankAckAccepted : BlankAckRejected;
                SendBlankAck((byte)connection.assignedSlot, txn, status,
                    status == BlankAckRejected ? BlankReasonStale : BlankReasonNone, source);
                return;
            }
            if (decision.Outcome == ReceiveOutcome.CoveredNeedsBaseline
                || decision.Outcome == ReceiveOutcome.NeedBaseline
                || decision.Outcome == ReceiveOutcome.ProtocolError
                || decision.Outcome == ReceiveOutcome.RejectInvalid)
            {
                blankRequestsStale++;
                SendBlankAck((byte)connection.assignedSlot, txn, BlankAckRejected, BlankReasonStale, source);
                return;
            }
            if (decision.Outcome == ReceiveOutcome.Busy)
            {
                // Overloaded: the stream refused to admit and did NOT register
                // the transaction, so the client's retry is still admissible
                // (plan 7.2: never acknowledge before admission).
                blankQueueRejects++;
                SendBlankAck((byte)connection.assignedSlot, txn, BlankAckRejected, BlankReasonBusy, source);
                return;
            }
            if (connection.assignedSlot < blankRequestsBySlot.Length)
                blankRequestsBySlot[connection.assignedSlot]++;
            blankRequestsAccepted++;
            // The stream already registered the transaction on admission, so it
            // owns the retransmission answer from here on.
            PendingBlankReplay pending = new PendingBlankReplay();
            pending.center = new Vector2(x, y);
            pending.radius = radius;
            pending.timeAtMaxRadius = timeAtMaxRadius;
            pending.silent = (packet[6] & BlankFlagSilent) != 0;
            pending.breaksWalls = (packet[6] & BlankFlagBreaksWalls) != 0;
            pending.breaksObjects = (packet[6] & BlankFlagBreaksObjects) != 0;
            pending.slot = (byte)connection.assignedSlot;
            pending.txn = txn;
            pending.floor = hostFloorCounter;
            pending.epoch = sessionEpoch;
            pending.receivedAt = Time.unscaledTime;
            pending.hostReplay = true;
            pending.source = source;
            pending.rawPacket = packet;
            pending.originBinding = connection.originBinding;
            pending.namespaceFloor = NormalizedBlankFloor();
            // F7: the queued effect belongs to this connection, not to the
            // slot.  If the connection is replaced or discarded while the
            // replay is still inside its validity window, the apply pass
            // drops it instead of executing it against the next peer on the
            // same slot.
            pending.connectionGeneration = connection.connectionGeneration;
            // R9: the initiator's own blank capabilities travel as ids; the host resolved them against
            // its own database above, so what is queued here is already this build's own numbers.
            pending.capability = ReadBlankCapability(packet, connection.assignedSlot);
            pendingBlankReplays.Add(pending);
            SendBlankAck((byte)connection.assignedSlot, txn, BlankAckAccepted, BlankReasonNone, source);
        }

        private Peer FindPeerBySlot(int slot)
        {
            foreach (Peer peer in peers.Values)
                if (peer.assignedSlot == slot) return peer;
            return null;
        }

        // F7: queued host-side blanks are per-connection work.  When a
        // connection is discarded (timeout, teardown, replacement) its not yet
        // executed requests leave the queue with it, so they can neither run
        // later nor attach to whatever peer next occupies the slot.
        private void DiscardHostBlankQueue(Peer connection)
        {
            for (int i = pendingBlankReplays.Count - 1; i >= 0; i--)
            {
                PendingBlankReplay pending = pendingBlankReplays[i];
                if (!pending.hostReplay) continue;
                if (pending.connectionGeneration != connection.connectionGeneration) continue;
                pendingBlankReplays.RemoveAt(i);
                blankStaleGenerationRejects++;
                LogBoth("Discarded queued blank txn=" + pending.txn + " with its connection (slot "
                    + connection.assignedSlot + ", generation " + connection.connectionGeneration + ").");
            }
        }

        private void SendBlankAck(byte slot, uint txn, byte status, byte reason, PeerHandle target)
        {
            if (target.IsValid == false) return;
            // R6-P03: an ACK is control work - it keeps its reserved share even
            // when a bulk transfer has spent the frame, so a client waiting for
            // its blank answer is never starved by a baseline in flight.
            double estimate = workGovernor.WorkEstimateMs(FrameWorkGovernor.WorkClassControl);
            if (!workGovernor.TryReserveWork(FrameWorkGovernor.WorkClassControl, estimate,
                (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency)))
            {
                workGovernor.NoteWorkDeferred(FrameWorkGovernor.WorkClassControl);
                blankAckReserveRefusals++;
            }
            byte[] packet = new byte[BlankAckDatagramSize];
            WriteBlankBits(packet, 0, Magic);
            packet[4] = MsgBlankAck;
            packet[5] = slot;
            packet[6] = status;
            packet[7] = ProtocolRevision;
            WriteBlankBits(packet, 8, txn);
            packet[12] = reason;
            long started = profileClock.ElapsedTicks;
            SendWorldPacket(packet, target);
            workGovernor.SettleWork(FrameWorkGovernor.WorkClassControl, estimate,
                ProfileSeconds(profileClock.ElapsedTicks - started) * 1000.0);
        }

        // ---- client relay side ----

        private void HandleBlankRelay(byte[] packet)
        {
            if (!IsClient || packet.Length < BlankDatagramSize || packet[7] != ProtocolRevision) return;
            // Only the host authors relays; a packet without the flag is not a
            // host event and must not be replayed.
            if ((packet[6] & BlankFlagRelay) == 0) { blankInvalidDatagrams++; return; }
            uint sequence = BitConverter.ToUInt32(packet, 24);
            if (sequence == 0) { blankInvalidDatagrams++; return; }
            float x = BitConverter.ToSingle(packet, 8), y = BitConverter.ToSingle(packet, 12);
            float radius = BitConverter.ToSingle(packet, 16);
            float timeAtMaxRadius = BitConverter.ToSingle(packet, 20);
            if (!IsFinite(x) || !IsFinite(y) || !(radius > 0f) || radius > 100f
                || !IsFinite(timeAtMaxRadius) || timeAtMaxRadius < 0f || timeAtMaxRadius > 10f)
            {
                blankInvalidDatagrams++;
                return;
            }
            ReliableTransactionReceiver relayLedger = BlankRelayReceiver(currentEnvelopeBinding);
            bool ownEcho = packet[5] == mySlot && mySlot != 0;
            bool canAdmit = ownEcho || pendingBlankReplays.Count < PendingBlankCapacity;
            // The relay stream is the host's broadcast counter: a client that
            // joins or reloads legitimately starts at whatever sequence the host
            // is currently on, so the first observed value is the base.  A gap
            // inside the stream is filled by the host's retransmissions.
            if (relayLedger.IsFresh && canAdmit) relayLedger.SetBase((ulong)sequence);
            TransactionReceiveResult relayDecision = relayLedger.Receive((ulong)sequence,
                new TransactionKey(CurrentBranchId(), WireProtocol.OriginKey(0u),
                    TransactionDomains.Blank, (ulong)sequence),
                BlankPayloadHash(packet), Time.unscaledTime, canAdmit);
            if (relayDecision.Outcome == ReceiveOutcome.Duplicate)
            {
                blankRequestsDuplicate++; // duplicate relay
                return;
            }
            if (relayDecision.Outcome == ReceiveOutcome.Busy)
            {
                blankQueueRejects++;
                return;
            }
            if (relayDecision.Outcome != ReceiveOutcome.AcceptedInOrder
                && relayDecision.Outcome != ReceiveOutcome.AcceptedOutOfOrder)
            {
                blankStaleRelays++;
                return;
            }
            // Protocol 23: the relay is delivered back to the slot that authored
            // it.  That process already ran the effect natively when it used the
            // item, so it commits the sequence here - closing the permanent hole
            // its own blank used to leave in this stream - and never executes the
            // replay a second time.
            if (ownEcho)
            {
                relayLedger.Commit((ulong)sequence, BlankPayloadHash(packet));
                blankRelayOwnEchoes++;
                LogBoth("Blank relay seq=" + sequence + " is this slot's own blank; sequence committed without a replay");
                return;
            }
            blanksBroadcastReceived++;
            PendingBlankReplay pending = new PendingBlankReplay();
            pending.center = new Vector2(x, y);
            pending.radius = radius;
            pending.timeAtMaxRadius = timeAtMaxRadius;
            pending.silent = (packet[6] & BlankFlagSilent) != 0;
            pending.breaksWalls = (packet[6] & BlankFlagBreaksWalls) != 0;
            pending.breaksObjects = (packet[6] & BlankFlagBreaksObjects) != 0;
            pending.slot = packet[5];
            pending.txn = sequence;
            pending.floor = myFloor;
            pending.epoch = sessionEpoch;
            pending.receivedAt = Time.unscaledTime;
            pending.hostReplay = false;
            pending.rawPacket = packet;
            pending.originBinding = currentEnvelopeBinding;
            pending.namespaceFloor = NormalizedBlankFloor();
            pendingBlankReplays.Add(pending);
            LogBoth("Blank relay seq=" + sequence + " (" + DescribeBlank(pending.silent,
                pending.breaksWalls, pending.breaksObjects) + ") queued at " + pending.center);
        }

        private void BroadcastBlankRelay(Vector2 center, float radius, float timeAtMaxRadius, bool silent,
            bool breaksWalls, bool breaksObjects, byte originSlot)
        {
            uint sequence = ++blankTransactionCounter;
            if (sequence == 0) sequence = ++blankTransactionCounter;
            byte[] packet = BuildBlankDatagram(center, radius, timeAtMaxRadius, silent, breaksWalls,
                breaksObjects, sequence, true);
            // Byte 5 names the slot that authored the event.  It is what lets the
            // author recognise its own relay and commit the sequence without
            // replaying an effect it already ran natively (protocol 23).
            packet[5] = originSlot;
            int sent = 0;
            foreach (Peer peer in peers.Values)
                if (peer.assignedSlot > 0 && peer.lastRx < PeerTimeout)
                { SendWorldPacket(packet, peer.handle); sent++; }
            LogBoth("Blank relay seq=" + sequence + " named slot " + originSlot + " sent to " + sent + " peers");
            // Terminals are lossy-UDP critical: retransmit a few times and let
            // receivers dedupe by the relay sequence.  The author's copy is a
            // commit-only echo on its side, so every peer is a real receiver.
            BlankRelay relay = new BlankRelay();
            relay.packet = packet;
            relay.remaining = BlankRelayRetransmits;
            relay.nextSend = Time.unscaledTime + BlankRelayRetransmitInterval;
            blankRelays.Add(relay);
        }

        private byte[] BuildBlankDatagram(Vector2 center, float radius, float timeAtMaxRadius, bool silent,
            bool breaksWalls, bool breaksObjects, uint txn, bool relay, int capabilityCount = 0,
            bool reflectsBullets = false)
        {
            byte[] packet = new byte[Math.Max(BlankDatagramSize, BlankCapabilityIdsOffset + capabilityCount * 4)];
            WriteBlankBits(packet, 0, Magic);
            packet[4] = MsgBlankUsed;
            packet[5] = IsClient ? mySlot : (byte)0;
            byte flags = 0;
            if (silent) flags |= BlankFlagSilent;
            if (breaksWalls) flags |= BlankFlagBreaksWalls;
            if (breaksObjects) flags |= BlankFlagBreaksObjects;
            if (relay) flags |= BlankFlagRelay;
            if (reflectsBullets) flags |= BlankFlagReflectsBullets;
            packet[6] = flags;
            packet[7] = ProtocolRevision;
            WriteBlankBits(packet, 8, center.x);
            WriteBlankBits(packet, 12, center.y);
            WriteBlankBits(packet, 16, radius);
            WriteBlankBits(packet, 20, timeAtMaxRadius);
            WriteBlankBits(packet, 24, txn);
            return packet;
        }

        // A client's own blank names its blank-modification capabilities by id; the host resolves them.
        // A host-authored relay carries an empty block; a
        // receiver never applies gameplay from it - the host already did that authoritatively.
        private void WriteBlankCapability(byte[] packet, uint revision, int[] ids)
        {
            WriteBlankBits(packet, BlankCapabilityRevisionOffset, revision);
            int count = ids == null ? 0 : Mathf.Min(ids.Length, BlankCapabilitySlots);
            packet[BlankCapabilityCountOffset] = (byte)count;
            // Revision identifies the sender's inventory snapshot. Map the item references,
            // not the revision, slot or transaction. An unregistered item grants no modifier.
            for (int i = 0; i < count; i++)
                WriteBlankBits(packet, BlankCapabilityIdsOffset + i * 4, pickupWireMap.ToWirePickupId(ids[i]));
        }

        // Reads the capability block a request carries.  Returns null when the sender named nothing,
        // which is the normal case for a player with no blank-modification items.
        private BlankEffectSpec ReadBlankCapability(byte[] packet, int sourceSlot)
        {
            if (packet.Length < BlankCapabilityIdsOffset) return null;
            int count = packet[BlankCapabilityCountOffset];
            bool reflectsBullets = (packet[6] & BlankFlagReflectsBullets) != 0;
            if (count <= 0) return reflectsBullets
                ? new BlankEffectSpec { sourceSlot = sourceSlot, reflectsEnemyBullets = true } : null;
            if (count > BlankCapabilitySlots)
            {
                blankCapabilityRejected++;
                blankCapabilityLastRefusal = "count=" + count;
                return null;
            }
            uint revision = BitConverter.ToUInt32(packet, BlankCapabilityRevisionOffset);
            int[] ids = new int[count];
            for (int i = 0; i < count; i++)
                ids[i] = pickupWireMap.FromWirePickupId(BitConverter.ToInt32(packet, BlankCapabilityIdsOffset + i * 4));
            int rejected;
            BlankEffectSpec spec = ResolveBlankCapability(revision, ids, sourceSlot, out rejected);
            if (rejected > 0)
            {
                blankCapabilityRejected += rejected;
                blankCapabilityLastRefusal = "rejected=" + rejected + " of " + count;
            }
            if (spec == null && reflectsBullets) spec = new BlankEffectSpec { sourceSlot = sourceSlot };
            if (spec == null) return null;
            spec.reflectsEnemyBullets |= reflectsBullets;
            blankCapabilityAccepted++;
            blankCapabilityItems += spec.itemCount;
            blankCapabilityLast = spec.Describe();
            LogBoth("Blank capability from slot " + sourceSlot + ": " + spec.Describe());
            return spec;
        }

        private void TickBlankRelay()
        {
            for (int i = blankRelays.Count - 1; i >= 0; i--)
            {
                BlankRelay relay = blankRelays[i];
                if (Time.unscaledTime < relay.nextSend) continue;
                foreach (Peer peer in peers.Values)
                    if (peer.assignedSlot > 0 && peer.lastRx < PeerTimeout)
                        SendWorldPacket(relay.packet, peer.handle);
                relay.remaining--;
                relay.nextSend = Time.unscaledTime + BlankRelayRetransmitInterval;
                if (relay.remaining <= 0) blankRelays.RemoveAt(i);
            }
            if (blankRelays.Count > 16) blankRelays.RemoveRange(0, blankRelays.Count - 16);
        }

        // Runs from the per-frame tick, never from the receive pump: the native
        // blank effect is the expensive part.  Host executions rotate across
        // connections (least-recently-served first) so one flooding client
        // cannot monopolise the queue; client replays also land here.
        private void TickDeferredBlanks()
        {
            if (IsClient)
            {
                TickBlankRequests();
                TickBlankRelayGap();
            }
            int budget = 2;
            while (budget > 0 && pendingBlankReplays.Count > 0)
            {
                budget--;
                int index = 0;
                float oldest = float.MaxValue;
                for (int i = 0; i < pendingBlankReplays.Count; i++)
                {
                    PendingBlankReplay candidate = pendingBlankReplays[i];
                    int slot = candidate.slot < blankServiceAt.Length ? candidate.slot : 0;
                    if (blankServiceAt[slot] < oldest)
                    {
                        oldest = blankServiceAt[slot];
                        index = i;
                    }
                }
                PendingBlankReplay pending = pendingBlankReplays[index];
                pendingBlankReplays.RemoveAt(index);
                // Isolation re-check at apply time: a queued event from another
                // floor or session must not run against this world.
                if (pending.epoch != sessionEpoch
                    || pending.floor != (IsClient ? myFloor : hostFloorCounter))
                {
                    blankReplaySkips++;
                    AbortBlankTxn(pending, "stale-floor-or-session");
                    continue;
                }
                if (Time.unscaledTime - pending.receivedAt > BlankReplayExpiry)
                {
                    blankReplayExpired++;
                    AbortBlankTxn(pending, "expired");
                    continue;
                }
                // F7: the connection that authored a host-side request must
                // still be the connection on that slot.  A request whose
                // connection was replaced or discarded while queued must not
                // execute, must not update the next peer's ledger and must
                // not answer to the new endpoint.
                if (pending.hostReplay)
                {
                    Peer owner = FindPeerBySlot(pending.slot);
                    if (owner == null || owner.connectionGeneration != pending.connectionGeneration)
                    {
                        blankStaleGenerationRejects++;
                        LogBoth("Dropped blank txn=" + pending.txn + " from a replaced connection (slot "
                            + pending.slot + ", generation " + pending.connectionGeneration + ").");
                        AbortBlankTxn(pending, "replaced-connection");
                        continue;
                    }
                }
                // R2: exactly-once and in-order are decided by the namespace
                // stream, not by queue position.  A transaction that is not the
                // head of its own stream waits; the ones behind it in other
                // streams proceed.
                if (!BlankIsCausalHead(pending))
                {
                    blankCausalOrderDeferrals++;
                    pendingBlankReplays.Add(pending);
                    int guard = 0;
                    while (budget > 0 && guard++ < pendingBlankReplays.Count
                        && !BlankIsCausalHead(pendingBlankReplays[0]))
                    {
                        PendingBlankReplay blocked = pendingBlankReplays[0];
                        pendingBlankReplays.RemoveAt(0);
                        pendingBlankReplays.Add(blocked);
                    }
                    if (budget <= 0) break;
                    continue;
                }
                int serviceSlot = pending.slot < blankServiceAt.Length ? pending.slot : 0;
                blankServiceAt[serviceSlot] = Time.unscaledTime;
                long deferredStart = profileClock.ElapsedTicks;
                if (pending.hostReplay) ExecuteHostBlank(pending);
                else ExecuteClientBlankReplay(pending);
                // The native blank effect is the expensive part and it runs
                // here, not in the pump: report it into the same receive
                // distribution the release gate reads (review P1-06).
                PerfDeferredWork(ProfileSeconds(profileClock.ElapsedTicks - deferredStart) * 1000.0,
                    pending.hostReplay ? "blank-host" : "blank-replay");
                PerfBusinessApplied(pending.receivedAt, "blank");
            }
        }

        private void ExecuteHostBlank(PendingBlankReplay pending)
        {
            environmentActorSlot = pending.slot;
            environmentActorExpiresAt = Time.unscaledTime + 4f;
            // The host's execution of a client's blank is a replay of the
            // effect on this process too: blankReplays counts every path that
            // really executed it (the fixtures compare it process-wide).
            blankReplays++;
            blankExecutions++;
            long executedBefore;
            blankExecutionCounts.TryGetValue(pending.txn, out executedBefore);
            blankExecutionCounts[pending.txn] = executedBefore + 1;
            if (executedBefore == 0)
            {
                blankExecutionOrder.Add(pending.txn);
                if (blankExecutionOrder.Count > 16)
                {
                    blankExecutionCounts.Remove(blankExecutionOrder[0]);
                    blankExecutionOrder.RemoveAt(0);
                }
            }
            blankLastExecutedTxn = pending.txn;
            blankLastTxnExecutions = executedBefore + 1;
            LogBoth("Host replaying slot " + pending.slot + " blank txn=" + pending.txn + " at " + pending.center
                + " (" + DescribeBlank(pending.silent, pending.breaksWalls, pending.breaksObjects) + ")");
            bool previousReplay = replayingBlank;
            int previousAttribution = applyingEffectAttributionSlot;
            int previousFreeze = applyingFreezeHitSlot;
            replayingBlank = true;
            applyingEffectAttributionSlot = pending.slot;
            applyingFreezeHitSlot = pending.slot;
            try
            {
                ExecuteBlankEffect(pending.center, pending.radius, pending.timeAtMaxRadius, pending.silent,
                    pending.breaksWalls, pending.breaksObjects, true, pending.capability, pending.slot);
            }
            finally
            {
                replayingBlank = previousReplay;
                applyingEffectAttributionSlot = previousAttribution;
                applyingFreezeHitSlot = previousFreeze;
            }
            Peer peer = FindPeerBySlot(pending.slot);
            if (peer != null)
            {
                ReliableTransactionReceiver peerLedger = BlankReceiverFor(peer);
                peerLedger.Commit((ulong)pending.txn, BlankPayloadHash(pending.rawPacket));
                SendBlankAck(pending.slot, pending.txn, BlankAckExecuted, BlankReasonNone, pending.source);
            }
            BroadcastBlankRelay(pending.center, pending.radius, pending.timeAtMaxRadius, pending.silent,
                pending.breaksWalls, pending.breaksObjects, pending.slot);
        }

        private void ExecuteClientBlankReplay(PendingBlankReplay pending)
        {
            blankReplays++;
            if (pending.txn == blankLastReplayedSeq) blankLastSeqReplays++;
            else { blankLastReplayedSeq = pending.txn; blankLastSeqReplays = 1; }
            LogBoth("Client replaying slot " + pending.slot + " blank seq=" + pending.txn + " at " + pending.center
                + " (" + DescribeBlank(pending.silent, pending.breaksWalls, pending.breaksObjects) + ")");
            // A replay must never re-enter the blank hooks and bounce back as a
            // *new* local blank request: that would make one remote event
            // execute twice per client (review action 2: each event exactly
            // once on every process).
            bool previousReplay = replayingBlank;
            replayingBlank = true;
            try
            {
                ExecuteBlankEffect(pending.center, pending.radius, pending.timeAtMaxRadius, pending.silent,
                    pending.breaksWalls, pending.breaksObjects, false, null, pending.slot);
            }
            finally { replayingBlank = previousReplay; }
            // R2: the replay commits in the namespace it was admitted to, using
            // the same binding+floor key, so the causal prefix advances and the
            // host stops retransmitting this sequence.
            ReliableTransactionReceiver relayLedger = blankStreams.ReceiverFor(
                BlankNamespace(0u, pending.namespaceFloor));
            relayLedger.Commit((ulong)pending.txn,
                pending.rawPacket != null ? BlankPayloadHash(pending.rawPacket) : 1u);
        }

        // The world effect itself.  authoritative=true is the host running the
        // event for the world: it damages enemies, breaks what the event says
        // and never reads a local player's passive items (user=null), because
        // the blank belongs to the client that sent it.  authoritative=false is
        // a receiver showing the same event: no radial damage, no prop breaks,
        // no wall breaks - the host owns those - but enemy-projectile replicas
        // in range are destroyed so every screen really clears.
        internal static void ExecuteBlankEffect(Vector2 center, float radius, float timeAtMaxRadius,
            bool silent, bool breaksWalls, bool breaksObjects, bool authoritative, BlankEffectSpec capability = null,
            int blankerSlot = -1)
        {
            GameObject silencerObject = null;
            try
            {
                silencerObject = new GameObject("silencer");
                SilencerInstance silencer = silencerObject.AddComponent<SilencerInstance>();
                EtgMultiplayerPlugin duelPlugin = Instance;
                if (duelPlugin != null && blankerSlot >= 0)
                {
                    duelPlugin.RegisterCoopPastDuelBlanker(silencer, blankerSlot);
                }
                GameObject vfx = null;
                if (!silent)
                {
                    vfx = BraveResources.Load("Global VFX/BlankVFX") as GameObject;
                    try
                    {
                        AkSoundEngine.PostEvent("Play_OBJ_silenceblank_use_01", silencerObject);
                        AkSoundEngine.PostEvent("Stop_ENM_attack_cancel_01", silencerObject);
                    }
                    catch (Exception) { }
                }
                bool breakProps = authoritative && breaksObjects;
                bool breakWalls = authoritative && breaksWalls;
                if (!authoritative) silencer.ForceNoDamage = true;
                if (authoritative && capability != null && GameManager.HasInstance
                    && GameManager.Instance.Dungeon != null && GameManager.Instance.Dungeon.data != null
                    && GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(center.ToIntVector2()) != null)
                    foreach (BlankModificationItem item in capability.items)
                    {
                        try { blankAdditionalEffects(silencer, item, center, null); }
                        catch (Exception exception)
                        {
                            EtgMultiplayerPlugin plugin = Instance;
                            if (plugin != null) plugin.LogBoth("Blank modifier failed: " + exception.Message);
                        }
                    }
                SilencerInstance previousSilencer = blankDamageSilencer;
                BlankEffectSpec previousCapability = blankDamageCapability;
                blankDamageSilencer = silencer;
                blankDamageCapability = authoritative ? capability : null;
                try
                {
                    silencer.TriggerSilencer(center, 50f, radius, vfx, silent ? 0f : 0.15f,
                        silent ? 0f : 0.2f, silent ? 0f : 50f, silent ? 0f : 10f,
                        silent ? 0f : 140f * (capability != null ? capability.forceMultiplier : 1f),
                        breakProps ? (silent ? 5f : 15f) : 0f,
                        timeAtMaxRadius, null, breakWalls, !authoritative);
                }
                finally
                {
                    blankDamageSilencer = previousSilencer;
                    blankDamageCapability = previousCapability;
                }
            }
            catch (Exception e)
            {
                if (silencerObject != null) UnityEngine.Object.Destroy(silencerObject);
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin != null) plugin.LogBoth("Blank effect failed: " + e.Message);
            }
        }

        // Flushed from the tick, never from the receive pump: the samples were
        // collected there and a log flush inside the pump would inflate the
        // very receive tail they are meant to explain.
        private void FlushSlowHandlerSamples()
        {
            if (slowHandlerSamples.Count == 0) return;
            for (int i = 0; i < slowHandlerSamples.Count; i++)
                LogBoth("RECV-SLOW handler ms@type " + slowHandlerSamples[i]);
            slowHandlerSamples.Clear();
        }

        private void ClearBlankTransactions()
        {
            blankPendingRequests.Clear();
            pendingBlankReplays.Clear();
            blankStreams.Clear();
            blankRelays.Clear();
            blankExecutionCounts.Clear();
            blankExecutionOrder.Clear();
            blankLastExecutedTxn = 0;
            blankFloorNamespacesDropped = 0;
            blankCausalOrderDeferrals = 0;
            blankRelayGapsAbandoned = 0;
            blankRelayOwnEchoes = 0;
            blankRelayGapSince = -1f;
            blankLastTxnExecutions = 0;
            blankTransactionCounter = 0;
            for (int i = 0; i < blankServiceAt.Length; i++) blankServiceAt[i] = 0f;
            remoteTableFlipUntil = -1f;
            replayingBlank = false;
        }

        // Host-side attribution window for unattributed native enemy damage
        // that follows a player's environment request or blank.
        private int EnvironmentAttributionSlot()
        {
            if (environmentActorSlot < 0 || Time.unscaledTime > environmentActorExpiresAt) return -1;
            return environmentActorSlot;
        }
    }
}
