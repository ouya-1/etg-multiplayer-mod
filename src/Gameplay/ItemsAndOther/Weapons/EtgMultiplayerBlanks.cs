using System;
#if !ETGM_DIFFICULTY_OFFLINE_TEST
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Net;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
#endif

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
    //   [32] capability id count  [33..35] restricted manual only: u24 encounter id LE (zero awaits host id)
    //   [36..] int32 capability item ids in inventory order; minimum packet size is 52 bytes
    // Empty host relays only: unused ID padding may contain a marker at 36,
    // then the first sequence for slots 1, 2 and 3 at 40, 44 and 48. Old
    // readers ignore these bytes; old writers leave the entire block zero.
    // Flags: bit0 silent, bit1 breaksWalls, bit2 breaksObjects,
    //        bit3 host-authored relay, bit4 manual boss use, bit5 reflect enemy bullets.
    //
    // The capability block is protocol 29 (R9, plan 12.4): it names the initiator's blank-modification
    // items by id only.  The host resolves those ids against its own database and recomputes every
    // number, so no strength value is ever taken from the wire.
    //
    // MsgBlankAck (0x84): host transport sender, requester OriginBindingId in
    // the floor envelope. The slot and transaction alone repeat on a rebind.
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
#if !ETGM_DIFFICULTY_OFFLINE_TEST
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
        private static SilencerInstance blankDamageSilencer;
        private static BlankEffectProfiles.BlankEffectSpec blankDamageCapability;

        private const int PendingBlankCapacity = 32;         // total queued replays
        private const int BlankRequestsPerConnection = 8;    // accepted, not yet executed
        private const float BlankRequestRetryInterval = 0.4f;
        private const float BlankRequestDeadline = 3.0f;
        private const float BlankReplayExpiry = 2.5f;
        private const int BlankRelayRetransmits = 6;
        private const float BlankRelayRetransmitInterval = 0.5f;

        private readonly EnvironmentAttributionCore environmentAttribution = new EnvironmentAttributionCore();
        private long blanksBroadcastReceived;
        // Accepted blank requests per requesting slot (host side).
        private readonly long[] blankRequestsBySlot = new long[4];
        private long blankReplays;
        private bool replayingBlank;
        // Table scopes unwind; ordinary world admission leaves its binding in place.
        private readonly WorldReplayOriginContextCore worldReplayOrigin = new WorldReplayOriginContextCore();

        private sealed class WorldReplayOriginContextCore
        {
            private FlippableCover activeBlankTable;
            private uint envelopeOrigin;

            internal FlippableCover ReplayTable { get { return activeBlankTable; } }
            internal uint EnvelopeBinding { get { return envelopeOrigin; } }

            internal void EnterTableReplay(FlippableCover table) { activeBlankTable = table; }
            internal void RestoreTableReplay(FlippableCover previous) { activeBlankTable = previous; }
            internal void ClearTableReplay() { activeBlankTable = null; }

            internal void AdmitWorldEnvelope(uint binding) { envelopeOrigin = binding; }
            internal void EnterRecoveryEnvelope(uint binding) { envelopeOrigin = binding; }
            internal void RestoreRecoveryEnvelope(uint previous) { envelopeOrigin = previous; }
        }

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
        // The synchronous send copies this into its own envelope before entering transport.
        private readonly byte[] blankAckPacket = new byte[BlankAckDatagramSize];
        // F7: host-side queued blanks dropped because their connection was
        // replaced or discarded before execution.
        private long blankStaleGenerationRejects;
        private uint blankTransactionCounter;
        private uint blankRequestBinding;
        private Guid blankRequestSession;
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
        private readonly long[] blankServiceAt = new long[4];
        private long blankServiceOrder;

        private sealed class PendingBlankRequest
        {
            public byte[] packet;
            public uint txn;
            public uint binding;
            public float firstSentAt;
            public float nextRetryAt;
            public int attempts;
        }

        private readonly Dictionary<uint, PendingBlankRequest> blankPendingRequests =
            new Dictionary<uint, PendingBlankRequest>();

        private sealed class PendingBlankReplay
        {
            public ReliableTransactionReceiver receiver;
            public Vector2 center;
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
            public int? bossEncounterId; // null: unmarked; zero: manual before first snapshot
            public PeerHandle source; // host side: the requesting connection
            public uint payloadHash;
            public bool observeReflection;
            public uint originBinding;
            // F7: identity of the connection that authored the request.  A
            // slot is not a connection; without this check a replaced
            // connection could receive the previous connection's effect and
            // ledger update.
            public uint connectionGeneration;
            // R9 (plan 12.4): the initiator's blank-modification capability, already resolved against
            // this build's own database when the request was admitted.  Null means "no supported
            // capability", which leaves the blank behaving exactly as it did before this feature.
            public BlankEffectProfiles.BlankEffectSpec capability;
        }

        private readonly List<PendingBlankReplay> pendingBlankReplays = new List<PendingBlankReplay>();
        // R2 (plan 5.2 step 8): the blank counter lives in its own
        // (WireSession, origin incarnation, floor, stream) namespace and starts
        // from 1 there.  A floor change opens a new namespace instead of reusing
        // the old ledger, so "txn 1 on floor 2" is a legal new event while a late
        // packet for floor 1 is answered by floor 1's own record.
        private readonly ReliableStreamRegistry blankStreams = new ReliableStreamRegistry();
        // Host requests are per origin. All clients consume one broadcast stream.
        private sealed class GameplayRunBranchIdentityCore
        {
            private Guid runBranchId;
            internal Guid Snapshot { get { return runBranchId; } }

            internal Guid GetOrCreate(EtgMultiplayerPlugin plugin)
            {
                if (runBranchId == Guid.Empty)
                    runBranchId = DeriveGuid("etgm-branch|" + plugin.participantId.ToString("N") + "|"
                        + plugin.sessionSeedCache.ToString() + "|" + plugin.sessionEpoch.ToString());
                if (runBranchId == Guid.Empty) runBranchId = Guid.NewGuid();
                return runBranchId;
            }

            internal Guid ReplaceForCheckpoint()
            {
                runBranchId = Guid.NewGuid();
                if (runBranchId == Guid.Empty) runBranchId = Guid.NewGuid();
                return runBranchId;
            }

            internal void Clear() { runBranchId = Guid.Empty; }
        }

        private readonly GameplayRunBranchIdentityCore gameplayRunBranchIdentity = new GameplayRunBranchIdentityCore();
        private Guid runBranchId { get { return gameplayRunBranchIdentity.Snapshot; } }
        private uint currentEnvelopeBinding { get { return worldReplayOrigin.EnvelopeBinding; } }
        private long blankFloorNamespacesDropped;
        private long blankCausalOrderDeferrals;
        private long blankHostGapsAbandoned;

        private Guid CurrentBranchId()
        {
            return gameplayRunBranchIdentity.GetOrCreate(this);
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

        // Leave time for several retries and still execute within the 2.5s
        // replay deadline. Host requests use the same grace, per origin.
        private const float BlankRelayGapGrace = 1.2f;
        private float blankRelayGapSince = -1f;
        private ulong blankRelayGapSeq;
        private long blankRelayGapsAbandoned;

        private void ResetBlankRelayGap()
        {
            blankRelayGapSince = -1f;
            blankRelayGapSeq = 0;
        }

        private void TickBlankRelayGap()
        {
            if (!IsClient) return;
            ReliableTransactionReceiver relay = BlankRelayReceiver(0u);
            ulong head = relay.TerminalPrefix;
            if (relay.TrackedCount == 0 || relay.StateOfSequence(head) != TxnState.Unknown)
            {
                ResetBlankRelayGap();
                return;
            }
            float now = Time.unscaledTime;
            if (blankRelayGapSince < 0f || blankRelayGapSeq != head)
            {
                blankRelayGapSeq = head;
                blankRelayGapSince = relay.OldestTrackedAt;
            }
            if (now - blankRelayGapSince < BlankRelayGapGrace) return;
            // A second gap can already have aged behind an earlier one.
            // Each slot's receivedAt, not another full timer, proves its age.
            int skipped = relay.RecoverMissingHeads(now, BlankRelayGapGrace, 1u);
            if (skipped == 0) return;
            blankRelayGapsAbandoned += skipped;
            ResetBlankRelayGap();
        }

        private void TickHostBlankGaps()
        {
            foreach (Peer peer in peers.Values)
            {
                ReliableTransactionReceiver receiver;
                if (peer.originBinding != 0 && blankStreams.TryGet(
                    BlankNamespace(peer.originBinding, NormalizedBlankFloor()), out receiver))
                    blankHostGapsAbandoned += receiver.RecoverMissingHeads(Time.unscaledTime, BlankRelayGapGrace, 1u);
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
            lastBlankRequestPacket = null;
            blankRelays.Clear();
            Array.Clear(blankAudience, 0, blankAudience.Length);
            ResetBlankRelayGap();
            LogBoth("Blank namespace for floor " + newFloor + " opened (send counter restarts at 1).");
        }

        // Pin the admitted receiver. Looking it up again by slot could create
        // a ledger in a new generation, or abort a replacement's transaction.
        private bool BlankIsCausalHead(PendingBlankReplay pending)
        {
            ulong head;
            TransactionKey key;
            return pending.receiver.TryDequeueReady(out head, out key) && head == pending.txn;
        }

        // A transaction that will definitely not execute is terminated as
        // Aborted, which is what lets the stream's contiguous prefix advance
        // instead of stalling every later transaction behind it.
        private void AbortBlankTxn(PendingBlankReplay pending, string reason)
        {
            pending.receiver.Abort(pending.txn, pending.payloadHash);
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
                // Unmarked requests and all relay padding retain their original digest.
                if ((packet[6] & (BlankFlagRelay | BlankFlagBossManual)) == BlankFlagBossManual)
                    for (int i = 33; i <= 35; i++) hash = (hash ^ packet[i]) * 16777619u;
                for (int i = BlankCapabilityIdsOffset; i < BlankCapabilityIdsOffset + count * 4; i++)
                    hash = (hash ^ packet[i]) * 16777619u;
            }
            return hash == 0u ? 1u : hash;
        }

        // Revision 255 defines a 52-byte minimum even at capability count
        // zero. This optional hint does not change the packet shape, capability
        // revision, or identity hash. It is never read from client requests.
        private const uint BlankBaselineMarker = 0x314C4245u;
        private struct BlankAudience
        {
            public uint binding;
            public uint generation;
            public uint first;
        }
        private readonly BlankAudience[] blankAudience = new BlankAudience[4];

        private sealed class BlankRelay
        {
            public byte[] packet;
            public int remaining;
            public float nextSend;
        }

        private readonly List<BlankRelay> blankRelays = new List<BlankRelay>();
        private static readonly HashSet<SilencerInstance> observingReflectiveBlanks = new HashSet<SilencerInstance>();
        private static readonly HashSet<Projectile> remoteBlankReflections = new HashSet<Projectile>();
        [ThreadStatic]
        private static SilencerInstance activeHandleSilenceInstance;
        private static FieldInfo handleSilenceThisField;

        private void InstallBlankHooks(Harmony harmony)
        {
            MethodInfo additional = AccessTools.Method(typeof(SilencerInstance), "ProcessBlankModificationItemAdditionalEffects");
            harmony.Patch(additional, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin),
                "BlankAdditionalAmmoTranspiler"));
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
                harmony.Patch(force,
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("BlankExecutedPrefix")),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("BlankExecutedPostfix")));
            // Table Tech flips call TableFlipItem.InternalForceBlank directly
            // (SilencerInstance.TriggerSilencer) and never pass through
            // PlayerController.ForceBlank (decompiled TableFlipItem:376).
            MethodInfo tableBlank = AccessTools.Method(typeof(TableFlipItem), "InternalForceBlank");
            if (tableBlank != null)
                harmony.Patch(tableBlank, postfix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("TableBlankPostfix")));
            // InternalForceBlank only receives a point. Capture the flip at
            // coroutine creation, not by guessing which table is near it later.
            foreach (MethodInfo method in typeof(TableFlipItem).GetMethods(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                if (method.ReturnType == typeof(System.Collections.IEnumerator))
                    harmony.Patch(method, postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin),
                        "TableBlankRoutinePostfix"));
            MethodInfo silencerItemEffect = AccessTools.Method(typeof(SilencerItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            if (silencerItemEffect != null)
                harmony.Patch(silencerItemEffect, postfix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("SilencerItemBlankPostfix")));
            LogBoth("Blank synchronization hooks applied (ForceBlank"
                + (tableBlank != null ? " + TableFlipItem.InternalForceBlank" : "")
                + (silencerItemEffect != null ? " + SilencerItem.DoEffect" : "") + ").");
        }

        public static IEnumerable<CodeInstruction> BlankNativeDamageTranspiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            MethodInfo radialDamage = AccessTools.Method(typeof(Exploder), "DoRadialDamage");
            FieldInfo sources = AccessTools.Field(typeof(StaticReferenceManager), "AllBulletScriptSources");
            MethodInfo sourceItem = AccessTools.PropertyGetter(typeof(List<BulletScriptSource>), "Item");
            MethodInfo projectileItem = AccessTools.PropertyGetter(typeof(System.Collections.ObjectModel.ReadOnlyCollection<Projectile>), "Item");
            MethodInfo endOnBlank = AccessTools.PropertyGetter(typeof(Brave.BulletScript.Bullet), "EndOnBlank");
            LocalBuilder room = generator.DeclareLocal(typeof(Dungeonator.RoomHandler));
            LocalBuilder target = generator.DeclareLocal(typeof(UnityEngine.Component));
            foreach (CodeInstruction instruction in instructions)
            {
                if (!instruction.Calls(radialDamage))
                {
                    yield return instruction;
                    if (instruction.opcode == OpCodes.Ldsfld && Equals(instruction.operand, sources))
                    {
                        // Inside the >10 radius branch only. Keep the native list on the stack.
                        yield return new CodeInstruction(OpCodes.Ldarg_1); // centerPoint, including remote replay
                        yield return new CodeInstruction(OpCodes.Ldarg_S, (byte)12); // user
                        yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "BlankEndRoom"));
                        yield return new CodeInstruction(OpCodes.Stloc, room);
                    }
                    else if (instruction.Calls(sourceItem) || instruction.Calls(projectileItem))
                    {
                        yield return new CodeInstruction(OpCodes.Dup);
                        yield return new CodeInstruction(OpCodes.Stloc, target);
                    }
                    else if (instruction.Calls(endOnBlank))
                    {
                        // Refine the original bool before its branch, including the custom callback.
                        yield return new CodeInstruction(OpCodes.Ldloc, target);
                        yield return new CodeInstruction(OpCodes.Ldloc, room);
                        yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "BlankEndInRoom"));
                    }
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

        private static Dungeonator.RoomHandler BlankEndRoom(Vector2 center, PlayerController user)
        {
            if (Instance == null || !Instance.sessionStarted) return null;
            return center.GetAbsoluteRoom() ?? (user != null ? user.CurrentRoom : null);
        }

        private static bool BlankEndInRoom(bool endOnBlank, UnityEngine.Component target, Dungeonator.RoomHandler room)
        {
            if (!endOnBlank) return false;
            if (room == null) return Instance == null || !Instance.sessionStarted;
            return target != null && target.transform.position.GetAbsoluteRoom() == room;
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
            if ((!__result || __exception != null) && !ReferenceEquals(finished, null))
            {
                observingReflectiveBlanks.Remove(finished);
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin != null) plugin.duelBlankerSlots.Remove(finished);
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

        private static IEnumerable<CodeInstruction> BlankRangeTranspiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            MethodInfo immunity = AccessTools.PropertyGetter(typeof(Projectile), "ImmuneToBlanks");
            MethodInfo reflect = AccessTools.Method(typeof(PassiveReflectItem), "ReflectBullet");
            MethodInfo item = AccessTools.PropertyGetter(typeof(List<Projectile>), "Item");
            List<CodeInstruction> code = new List<CodeInstruction>(instructions);
            int call = code.FindIndex(delegate(CodeInstruction op) { return op.Calls(reflect); });
            if (call < 7 || !code[call - 7].Calls(item) || !code[call - 5].IsLdarg(4)
                || code.FindIndex(call + 1, delegate(CodeInstruction op) { return op.Calls(reflect); }) >= 0)
                throw new InvalidOperationException("Unrecognized blank reflection call site.");
            LocalBuilder projectile = generator.DeclareLocal(typeof(Projectile));
            for (int i = 0; i < code.Count; i++)
            {
                CodeInstruction instruction = code[i];
                if (instruction.Calls(immunity))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "BlankSkipsProjectile");
                }
                yield return instruction;
                if (i == call - 7)
                {
                    yield return new CodeInstruction(OpCodes.Dup);
                    yield return new CodeInstruction(OpCodes.Stloc, projectile);
                }
                else if (i == call)
                {
                    yield return new CodeInstruction(OpCodes.Ldloc, projectile);
                    yield return new CodeInstruction(code[call - 5].opcode, code[call - 5].operand);
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "ObserveBlankReflection"));
                }
            }
        }

        private static void ObserveBlankReflection(Projectile projectile, GameActor owner)
        {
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
            // Observer blanks must leave tracked replicas intact until the
            // host sends the reflection state or its real terminal. Otherwise
            // the native destruction path permanently retires the replica ID.
            if (observingReflectiveBlanks.Count != 0
                && observingReflectiveBlanks.Contains(activeHandleSilenceInstance ?? blankDamageSilencer))
            {
                EtgMultiplayerPlugin observer = Instance;
                if (observer != null && observer.IsClient && observer.projectilesState.remoteProjectileIds.ContainsKey(projectile))
                    return true;
            }
            if (!projectile.collidesWithPlayer && projectile.collidesWithEnemies)
            {
                if (remoteBlankReflections.Count != 0 && projectile.Owner == null && remoteBlankReflections.Contains(projectile))
                    return true;
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin != null && plugin.IsClient && !plugin.hosting && plugin.projectilesState.remoteProjectileIds.ContainsKey(projectile))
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
            observingReflectiveBlanks.Clear();
        }

        private static SpeculativeRigidbody BlankReflectionShooter(BraveBehaviour newOwner)
        {
            return newOwner != null ? newOwner.specRigidbody : null;
        }

        // Mirror only the enemy effects. The native callback also runs owner-bound mods and ammo grants.
        private static void ApplyRemoteBlankStatuses(Vector2 center, List<BlankModificationItem> items)
        {
            Dungeonator.RoomHandler room = GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(center.ToIntVector2());
            if (room == null) return;
            List<AIActor> enemies = room.GetActiveEnemies(Dungeonator.RoomHandler.ActiveEnemyType.All);
            if (enemies == null) return;
            foreach (BlankModificationItem item in items)
            {
                for (int i = 0; i < enemies.Count; i++)
                {
                    AIActor enemy = enemies[i];
                    if (Vector2.Distance(center, enemy.CenterPosition) > item.BlankDamageRadius) continue;
                    if (item.BlankStunTime > 0f && enemy.behaviorSpeculator != null)
                        enemy.behaviorSpeculator.Stun(item.BlankStunTime);
                    if (item.BlankFireChance > 0f && UnityEngine.Random.value < item.BlankFireChance)
                        enemy.ApplyEffect(item.BlankFireEffect);
                    if (item.BlankPoisonChance > 0f && UnityEngine.Random.value < item.BlankPoisonChance)
                        enemy.ApplyEffect(item.BlankPoisonEffect);
                    if (item.BlankFreezeChance > 0f && UnityEngine.Random.value < item.BlankFreezeChance)
                        enemy.ApplyEffect(item.BlankFreezeEffect);
                }
            }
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
            __state = new int[] { plugin.BeginEffectAttributionScope(0), plugin.freezeHitAttribution.Current };
            plugin.freezeHitAttribution.EnterHost();
        }

        public static void BlankNativeAttributionFinalizer(object __state)
        {
            if (__state == null) return;
            int[] previous = (int[])__state;
            Instance.EndEffectAttributionScope(previous[0]);
            Instance.freezeHitAttribution.Restore(previous[1]);
        }

        // The standalone blank-stream fixtures also compile this file without the runtime module.
        partial void TakeBlankBossUse(PlayerController player, ref bool manual);
        partial void ConsumeBlankBossCapOnSuccess(PlayerController player, ref int? encounterId);
        partial void ResolveBlankBossCapPlayer(PeerHandle source, int requested, ref Guid playerId, ref int encounterId);
        partial void RecordHostBlankBossCapUse(PeerHandle source, Guid playerId, int encounterId, bool pending);
#endif

        private const byte BlankFlagBossManual = 0x10;

        internal static void WriteBlankBossMarker(byte[] packet, bool silent, int? encounterId)
        {
            if (silent || !encounterId.HasValue) return;
            // Keep the marker even when the host id is not available yet.
            int id = encounterId.Value <= 0xFFFFFF ? encounterId.Value : 0;
            packet[6] |= BlankFlagBossManual;
            packet[33] = (byte)(id & 255);
            packet[34] = (byte)((id >> 8) & 255);
            packet[35] = (byte)(id >> 16);
        }

        internal static int? ReadBlankBossMarker(byte[] packet)
        {
            if ((packet[6] & BlankFlagBossManual) == 0) return null;
            return packet[33] | (packet[34] << 8) | (packet[35] << 16);
        }

        public static void BlankExecutedPrefix(PlayerController __instance, out bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted) plugin.TakeBlankBossUse(__instance, ref __state);
        }

        // Both postfixes take the original arguments through __args instead of
        // by name: Harmony matches by-name arguments against the patched
        // method's parameter names, and a rename in a future game build would
        // silently drop the blank sync.
        public static void BlankExecutedPostfix(PlayerController __instance, object[] __args,
            bool __runOriginal = true, bool __state = false)
        {
            if (!__runOriginal) return;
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
            int? bossEncounterId = null;
            if (__state && !silent)
            {
                plugin.ConsumeBlankBossCapOnSuccess(__instance, ref bossEncounterId);
                if (!bossEncounterId.HasValue) return; // Never downgrade a stale manual token to passive.
            }
            plugin.EmitLocalBlank(point, radius, timeAtMaxRadius, silent,
                breaksWalls, breaksObjects, "ForceBlank", bossEncounterId);
        }

#if !ETGM_DIFFICULTY_OFFLINE_TEST
        // Never hold replay state across a yield: a local callback can run
        // between any two steps, even on the same TableFlipItem instance.
        public static void TableBlankRoutinePostfix(object[] __args, ref System.Collections.IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || __result == null) return;
            FlippableCover table = plugin.worldReplayOrigin.ReplayTable;
            // A completion event may create the coroutine after Flip returns.
            // Prefer its explicit table to any enclosing replay scope.
            for (int i = 0; __args != null && i < __args.Length; i++)
            {
                FlippableCover source = __args[i] as FlippableCover;
                if (source == null) continue;
                table = plugin.IsRemoteBlankTable(source) ? source : null;
                break;
            }
            if (!ReferenceEquals(table, null)) __result = plugin.ReplayTableBlankRoutine(__result, table);
        }

        private System.Collections.IEnumerator ReplayTableBlankRoutine(
            System.Collections.IEnumerator routine, FlippableCover table)
        {
            try
            {
                while (true)
                {
                    FlippableCover previous = worldReplayOrigin.ReplayTable;
                    worldReplayOrigin.EnterTableReplay(table);
                    bool next;
                    try { next = routine.MoveNext(); }
                    finally { worldReplayOrigin.RestoreTableReplay(previous); }
                    if (!next) yield break;
                    yield return routine.Current;
                }
            }
            finally
            {
                IDisposable disposable = routine as IDisposable;
                if (disposable != null) disposable.Dispose();
            }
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
            if (!ReferenceEquals(plugin.worldReplayOrigin.ReplayTable, null)) return;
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
            bool breaksWalls, bool breaksObjects, string source, int? bossEncounterId = null)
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
                    localPrimary != null && localPrimary.HasActiveBonusSynergy(CustomSynergyType.ELDER_BLANK_BULLETS),
                    bossEncounterId);
            }
            else
            {
                // The host's own blank already ran natively (with the host's
                // items, which is correct for the host).  Relay the same
                // parameters so every client sees and clears the same event.
                environmentAttribution.Set(0, Time.unscaledTime);
                LogBoth("Host blank consumed (" + source + "); relaying at " + center);
                BroadcastBlankRelay(center, radius, timeAtMaxRadius, silent, breaksWalls,
                    breaksObjects, 0, LocalBlankReflects(localPrimary));
            }
        }

        private static bool LocalBlankReflects(PlayerController player)
        {
            if (player == null) return false;
            if (player.HasActiveBonusSynergy(CustomSynergyType.ELDER_BLANK_BULLETS)) return true;
            if (player.passiveItems != null)
                foreach (PassiveItem passive in player.passiveItems)
                {
                    BlankModificationItem item = passive as BlankModificationItem;
                    if (item != null && item.BlankReflectsEnemyBullets) return true;
                }
            return false;
        }

        // ---- client request side ----

        // SlotAssign and every outbox entry point share this namespace reset.
        private void EnsureBlankRequestNamespace()
        {
            if (blankRequestBinding == localOriginBinding && blankRequestSession == wireSessionId
                && blankTransactionCounter != 0) return;
            blankPendingRequests.Clear();
            lastBlankRequestPacket = null;
            blankTransactionCounter = 0;
            blankRequestBinding = localOriginBinding;
            blankRequestSession = wireSessionId;
        }

        private void BeginBlankRequest(Vector2 center, float radius, float timeAtMaxRadius, bool silent,
            bool breaksWalls, bool breaksObjects, bool reflectsBullets = false, int? bossEncounterId = null)
        {
            EnsureBlankRequestNamespace();
            uint txn = ++blankTransactionCounter;
            if (txn == 0) txn = ++blankTransactionCounter;
            // What this player's own blank-modification items are: ids and a digest, never numbers.
            // The host recomputes the strength from its own tables, so naming an item it does not
            // have in this build simply contributes nothing.
            uint capabilityRevision;
            GameManager capabilityGame = GameManager.HasInstance ? GameManager.Instance : null;
            int[] capabilityIds = BlankEffectProfiles.CollectBlankCapabilityIds(
                capabilityGame != null ? capabilityGame.PrimaryPlayer : null, out capabilityRevision);
            byte[] packet = BuildBlankDatagram(center, radius, timeAtMaxRadius, silent, breaksWalls,
                breaksObjects, txn, false, capabilityIds == null ? 0 : capabilityIds.Length, reflectsBullets);
            WriteBlankCapability(packet, capabilityRevision, capabilityIds);
            WriteBlankBossMarker(packet, silent, bossEncounterId);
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
            pending.binding = blankRequestBinding;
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
            if (!IsClient || !HasManualPeer) return;
            EnsureBlankRequestNamespace();
            if (lastBlankRequestPacket == null) return;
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
            EnsureBlankRequestNamespace();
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
                        + pending.attempts + " attempts (" + BlankRequestDeadline + "s); host outcome unknown");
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
            EnsureBlankRequestNamespace();
            if (packet[5] != mySlot || currentEnvelopeBinding == 0
                || currentEnvelopeBinding != blankRequestBinding) return;
            byte status = packet[6];
            // A rejection never retires the retry. Count Executed even if Accepted arrived first.
            if (status != BlankAckAccepted && status != BlankAckExecuted) return;
            uint txn = BitConverter.ToUInt32(packet, 8);
            PendingBlankRequest pending;
            if (blankPendingRequests.TryGetValue(txn, out pending))
            {
                if (pending.binding != currentEnvelopeBinding) return;
                blankPendingRequests.Remove(txn);
            }
            blankAcksReceived++;
            if (status == BlankAckExecuted) blankExecutedAcks++;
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
            // An old datagram can already be in flight when SlotAssign
            // reuses the endpoint and restarts its transaction counter.
            if (currentEnvelopeBinding == 0 || currentEnvelopeBinding != connection.originBinding) return;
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
            uint payloadHash = BlankPayloadHash(packet);
            TransactionReceiveResult decision = ledger.Receive((ulong)txn,
                new TransactionKey(CurrentBranchId(), WireProtocol.OriginKey(connection.originBinding),
                    TransactionDomains.Blank, (ulong)txn),
                payloadHash, Time.unscaledTime,
                ledger.CanAdmitWithHeadroom(txn, Math.Min(PendingBlankCapacity - pendingBlankReplays.Count,
                    BlankRequestsPerConnection - ledger.TrackedCount)));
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
            pending.bossEncounterId = ReadBlankBossMarker(packet);
            pending.receivedAt = Time.unscaledTime;
            pending.hostReplay = true;
            pending.source = source;
            pending.payloadHash = payloadHash;
            pending.originBinding = connection.originBinding;
            pending.receiver = ledger;
            // F7: the queued effect belongs to this connection, not to the
            // slot.  If the connection is replaced or discarded while the
            // replay is still inside its validity window, the apply pass
            // drops it instead of executing it against the next peer on the
            // same slot.
            pending.connectionGeneration = connection.connectionGeneration;
            // R9: the initiator's own blank capabilities travel as ids; the host resolved them against
            // its own database above, so what is queued here is already this build's own numbers.
            pending.capability = ReadBlankCapability(packet, connection.assignedSlot);
            // Capability resolution can call back into the game. Never answer its replacement.
            if (!IsCurrentBlankOwner(pending)) return;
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
            byte[] packet = blankAckPacket;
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
            bool canAdmit = ownEcho || relayLedger.CanAdmitWithHeadroom(sequence,
                PendingBlankCapacity - pendingBlankReplays.Count);
            // Normal floors start at one, even when #2 wins the race. A fresh
            // observer can instead install the host's fixed per-connection cut.
            if (relayLedger.IsFresh && canAdmit && mySlot > 0 && mySlot < blankAudience.Length
                && packet[BlankCapabilityCountOffset] == 0
                && BitConverter.ToUInt32(packet, BlankCapabilityIdsOffset) == BlankBaselineMarker)
            {
                uint first = BitConverter.ToUInt32(packet, BlankCapabilityIdsOffset + mySlot * 4);
                if (first > 1 && first <= sequence) relayLedger.SetBase(first);
            }
            uint payloadHash = BlankPayloadHash(packet);
            TransactionReceiveResult relayDecision = relayLedger.Receive((ulong)sequence,
                new TransactionKey(CurrentBranchId(), WireProtocol.OriginKey(0u),
                    TransactionDomains.Blank, (ulong)sequence),
                payloadHash, Time.unscaledTime, canAdmit);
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
                relayLedger.Commit(sequence, payloadHash);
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
            pending.payloadHash = payloadHash;
            pending.observeReflection = (packet[6] & BlankFlagReflectsBullets) != 0;
            pending.receiver = relayLedger;
            pendingBlankReplays.Add(pending);
            LogBoth("Blank relay seq=" + sequence + " (" + DescribeBlank(pending.silent,
                pending.breaksWalls, pending.breaksObjects) + ") queued at " + pending.center);
        }

        private void BroadcastBlankRelay(Vector2 center, float radius, float timeAtMaxRadius, bool silent,
            bool breaksWalls, bool breaksObjects, byte originSlot, bool reflectsBullets = false)
        {
            uint sequence = ++blankTransactionCounter;
            if (sequence == 0) sequence = ++blankTransactionCounter;
            byte[] packet = BuildBlankDatagram(center, radius, timeAtMaxRadius, silent, breaksWalls,
                breaksObjects, sequence, true, 0, reflectsBullets);
            // Byte 5 names the slot that authored the event.  It is what lets the
            // author recognise its own relay and commit the sequence without
            // replaying an effect it already ran natively (protocol 23).
            packet[5] = originSlot;
            WriteBlankBits(packet, BlankCapabilityIdsOffset, BlankBaselineMarker);
            foreach (Peer peer in peers.Values)
            {
                int slot = peer.assignedSlot;
                if (slot <= 0 || slot >= blankAudience.Length || peer.lastRx >= PeerTimeout) continue;
                BlankAudience audience = blankAudience[slot];
                if (audience.first == 0 || audience.generation != peer.connectionGeneration
                    || audience.binding != peer.originBinding)
                {
                    audience.generation = peer.connectionGeneration;
                    audience.binding = peer.originBinding;
                    audience.first = sequence;
                    blankAudience[slot] = audience;
                }
                WriteBlankBits(packet, BlankCapabilityIdsOffset + slot * 4, audience.first);
            }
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
            int count = ids == null ? 0 : Mathf.Min(ids.Length, BlankEffectProfiles.BlankCapabilitySlots);
            packet[BlankCapabilityCountOffset] = (byte)count;
            // Revision identifies the sender's inventory snapshot. Map the item references,
            // not the revision, slot or transaction. An unregistered item grants no modifier.
            for (int i = 0; i < count; i++)
                WriteBlankBits(packet, BlankCapabilityIdsOffset + i * 4, pickupWireMap.ToWirePickupId(ids[i]));
        }

        // Reads the capability block a request carries.  Returns null when the sender named nothing,
        // which is the normal case for a player with no blank-modification items.
        private BlankEffectProfiles.BlankEffectSpec ReadBlankCapability(byte[] packet, int sourceSlot)
        {
            if (packet.Length < BlankCapabilityIdsOffset) return null;
            int count = packet[BlankCapabilityCountOffset];
            bool reflectsBullets = (packet[6] & BlankFlagReflectsBullets) != 0;
            if (count <= 0) return reflectsBullets
                ? new BlankEffectProfiles.BlankEffectSpec { sourceSlot = sourceSlot, reflectsEnemyBullets = true } : null;
            if (count > BlankEffectProfiles.BlankCapabilitySlots)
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
            BlankEffectProfiles.BlankEffectSpec spec = BlankEffectProfiles.ResolveBlankCapability(revision, ids, sourceSlot, out rejected);
            if (rejected > 0)
            {
                blankCapabilityRejected += rejected;
                blankCapabilityLastRefusal = "rejected=" + rejected + " of " + count;
            }
            if (spec == null && reflectsBullets) spec = new BlankEffectProfiles.BlankEffectSpec { sourceSlot = sourceSlot };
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
                {
                    int slot = peer.assignedSlot;
                    if (slot <= 0 || slot >= blankAudience.Length || peer.lastRx >= PeerTimeout) continue;
                    BlankAudience audience = blankAudience[slot];
                    // Retries belong to the original audience, not replacements
                    // or late joiners that happen to occupy the same slot.
                    if (audience.first != 0 && audience.generation == peer.connectionGeneration
                        && audience.binding == peer.originBinding
                        && BitConverter.ToUInt32(relay.packet, BlankCapabilityIdsOffset + slot * 4) == audience.first)
                        SendWorldPacket(relay.packet, peer.handle);
                }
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
            if (IsClient) TickBlankRequests();
            int budget = 2;
            while (budget > 0)
            {
                // Re-evaluate after every execution: committing one head can
                // expose a second ready head (or another already-aged gap).
                if (IsClient) TickBlankRelayGap();
                else TickHostBlankGaps();
                int index = -1;
                long oldest = long.MaxValue;
                for (int i = 0; i < pendingBlankReplays.Count; i++)
                {
                    PendingBlankReplay candidate = pendingBlankReplays[i];
                    string skip = null;
                    if (candidate.epoch != sessionEpoch || candidate.floor != (IsClient ? myFloor : hostFloorCounter))
                    {
                        blankReplaySkips++;
                        skip = "stale-floor-or-session";
                    }
                    else if (candidate.hostReplay && !IsCurrentBlankOwner(candidate))
                    {
                        blankStaleGenerationRejects++;
                        skip = "replaced-connection";
                    }
                    else if (Time.unscaledTime - candidate.receivedAt > BlankReplayExpiry)
                    {
                        blankReplayExpired++;
                        skip = "expired";
                    }
                    if (skip != null)
                    {
                        pendingBlankReplays.RemoveAt(i--);
                        AbortBlankTxn(candidate, skip);
                        continue;
                    }
                    if (!BlankIsCausalHead(candidate))
                    {
                        blankCausalOrderDeferrals++;
                        continue;
                    }
                    int slot = candidate.slot < blankServiceAt.Length ? candidate.slot : 0;
                    if (blankServiceAt[slot] < oldest)
                    {
                        oldest = blankServiceAt[slot];
                        index = i;
                    }
                }
                if (index < 0) break;
                PendingBlankReplay pending = pendingBlankReplays[index];
                pendingBlankReplays.RemoveAt(index);
                long deferredStart = profileClock.ElapsedTicks;
                BlankEffectOutcome outcome = ExecuteDeferredBlank(pending);
                if (outcome != BlankEffectOutcome.FailedBeforeEffect)
                {
                    budget--;
                    int slot = pending.slot < blankServiceAt.Length ? pending.slot : 0;
                    blankServiceAt[slot] = ++blankServiceOrder;
                }
                PerfDeferredWork(ProfileSeconds(profileClock.ElapsedTicks - deferredStart) * 1000.0,
                    pending.hostReplay ? "blank-host" : "blank-replay");
                if (outcome == BlankEffectOutcome.Executed) PerfBusinessApplied(pending.receivedAt, "blank");
            }
        }

        internal enum BlankEffectOutcome { FailedBeforeEffect, Indeterminate, Executed }

        private bool IsCurrentBlankOwner(PendingBlankReplay pending)
        {
            Peer owner;
            return peers.TryGetValue(pending.source, out owner) && owner != null && owner.assignedSlot == pending.slot
                && owner.originBinding == pending.originBinding && owner.connectionGeneration == pending.connectionGeneration;
        }

        // This is also the entry point for the secret-wall wake hook.
        private BlankEffectOutcome ExecuteHostBlank(PendingBlankReplay pending)
        {
            int previousFreeze = freezeHitAttribution.Current;
            EnvironmentAttributionCore.Snapshot previousActor = environmentAttribution.Capture();
            environmentAttribution.Set(pending.slot, Time.unscaledTime);
            int previousAttribution = BeginEffectAttributionScope(pending.slot);
            try
            {
                freezeHitAttribution.EnterSource(pending.slot);
                BlankEffectOutcome outcome = ExecuteBlankEffect(pending.center, pending.radius, pending.timeAtMaxRadius,
                    pending.silent, pending.breaksWalls, pending.breaksObjects, true, pending.capability, pending.slot);
                if (outcome == BlankEffectOutcome.FailedBeforeEffect)
                    environmentAttribution.Restore(previousActor);
                return outcome;
            }
            finally
            {
                EndEffectAttributionScope(previousAttribution);
                freezeHitAttribution.Restore(previousFreeze);
            }
        }

        private BlankEffectOutcome ExecuteClientBlankReplay(PendingBlankReplay pending)
        {
            return ExecuteBlankEffect(pending.center, pending.radius, pending.timeAtMaxRadius, pending.silent,
                pending.breaksWalls, pending.breaksObjects, false, null, pending.slot,
                pending.observeReflection);
        }

        private BlankEffectOutcome ExecuteDeferredBlank(PendingBlankReplay pending)
        {
            bool host = pending.hostReplay;
            Guid bossPlayer = Guid.Empty;
            int bossEncounter = 0;
            if (host && pending.bossEncounterId.HasValue)
            {
                if (!pending.silent && pending.epoch == sessionEpoch && pending.floor == hostFloorCounter
                    && IsCurrentBlankOwner(pending))
                    ResolveBlankBossCapPlayer(pending.source, pending.bossEncounterId.Value, ref bossPlayer, ref bossEncounter);
                bool stillOwner = pending.epoch == sessionEpoch && pending.floor == hostFloorCounter
                    && IsCurrentBlankOwner(pending);
                if (!stillOwner || bossPlayer == Guid.Empty || bossEncounter <= 0)
                {
                    AbortBlankTxn(pending, "boss-cap");
                    if (stillOwner)
                        SendBlankAck(pending.slot, pending.txn, BlankAckRejected, BlankReasonStale, pending.source);
                    return BlankEffectOutcome.FailedBeforeEffect;
                }
            }
            bool previousReplay = replayingBlank;
            pending.receiver.MarkExecuting(pending.txn);
            replayingBlank = true;
            BlankEffectOutcome outcome;
            try { outcome = host ? ExecuteHostBlank(pending) : ExecuteClientBlankReplay(pending); }
            finally { replayingBlank = previousReplay; }
            uint hash = pending.payloadHash;
            bool current = host && pending.epoch == sessionEpoch && pending.floor == hostFloorCounter
                && IsCurrentBlankOwner(pending);
            if (outcome != BlankEffectOutcome.Executed)
            {
                if (outcome == BlankEffectOutcome.FailedBeforeEffect)
                {
                    AbortBlankTxn(pending, "before-effect");
                }
                else
                {
                    // The native call may already have affected the world.
                    // Let normal authoritative snapshots reconcile it. Retire
                    // this identity without replay or a false execution ACK.
                    pending.receiver.MarkIndeterminate(pending.txn);
                    pending.receiver.RetireIndeterminateHead(pending.txn, hash);
                    LogBoth("Blank txn=" + pending.txn + " indeterminate; retired without replay");
                }
                if (current) SendBlankAck(pending.slot, pending.txn, BlankAckRejected, BlankReasonStale, pending.source);
                return outcome;
            }
            pending.receiver.Commit(pending.txn, hash);
            blankReplays++;
            if (!host)
            {
                if (pending.txn == blankLastReplayedSeq) blankLastSeqReplays++;
                else { blankLastReplayedSeq = pending.txn; blankLastSeqReplays = 1; }
                return outcome;
            }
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
            if (current)
            {
                // Commit once, after deduplication, successful replay and the owner recheck.
                if (bossPlayer != Guid.Empty)
                    RecordHostBlankBossCapUse(pending.source, bossPlayer, bossEncounter, pending.bossEncounterId == 0);
                SendBlankAck(pending.slot, pending.txn, BlankAckExecuted, BlankReasonNone, pending.source);
                BroadcastBlankRelay(pending.center, pending.radius, pending.timeAtMaxRadius, pending.silent,
                    pending.breaksWalls, pending.breaksObjects, pending.slot,
                    pending.capability != null && pending.capability.reflectsEnemyBullets);
            }
            return outcome;
        }

        // The world effect itself.  authoritative=true is the host running the
        // event for the world: it damages enemies, breaks what the event says
        // and never reads a local player's passive items (user=null), because
        // the blank belongs to the client that sent it.
        // authoritative=false is
        // a receiver showing the same event: no radial damage, no prop breaks,
        // no wall breaks - the host owns those - but enemy-projectile replicas
        // in range are destroyed for ordinary blanks. A reflective blank
        // leaves them to the authoritative projectile stream instead.
        internal static BlankEffectOutcome ExecuteBlankEffect(Vector2 center, float radius, float timeAtMaxRadius,
            bool silent, bool breaksWalls, bool breaksObjects, bool authoritative, BlankEffectProfiles.BlankEffectSpec capability = null,
            int blankerSlot = -1, bool observeReflection = false)
        {
            GameObject silencerObject = null;
            SilencerInstance silencer = null;
            bool started = false;
            try
            {
                silencerObject = new GameObject("silencer");
                silencer = silencerObject.AddComponent<SilencerInstance>();
                if (silencer == null) throw new InvalidOperationException("No blank silencer");
                if (observeReflection) observingReflectiveBlanks.Add(silencer);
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
                SilencerInstance previousSilencer = blankDamageSilencer;
                BlankEffectProfiles.BlankEffectSpec previousCapability = blankDamageCapability;
                blankDamageSilencer = silencer;
                blankDamageCapability = authoritative ? capability : null;
                try
                {
                    started = true;
                    if (blankDamageCapability != null && blankDamageCapability.items.Count > 0)
                        ApplyRemoteBlankStatuses(center, blankDamageCapability.items);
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
                return BlankEffectOutcome.Executed;
            }
            catch (Exception e)
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (!ReferenceEquals(silencer, null))
                {
                    observingReflectiveBlanks.Remove(silencer);
                    if (plugin != null) plugin.duelBlankerSlots.Remove(silencer);
                }
                if (silencerObject != null) UnityEngine.Object.Destroy(silencerObject);
                if (plugin != null) plugin.LogBoth("Blank effect failed: " + e.Message);
                return started ? BlankEffectOutcome.Indeterminate : BlankEffectOutcome.FailedBeforeEffect;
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
            ResetBlankRelayGap();
            blankHostGapsAbandoned = 0;
            lastBlankRequestPacket = null;
            Array.Clear(blankAudience, 0, blankAudience.Length);
            observingReflectiveBlanks.Clear();
            blankLastTxnExecutions = 0;
            blankTransactionCounter = 0;
            Array.Clear(blankServiceAt, 0, blankServiceAt.Length);
            blankServiceOrder = 0;
            worldReplayOrigin.ClearTableReplay();
            replayingBlank = false;
        }

        // Host-side attribution window for unattributed native enemy damage
        // that follows a player's environment request or blank.
        private int EnvironmentAttributionSlot()
        {
            return environmentAttribution.SlotAt(Time.unscaledTime);
        }
#endif
    }
}
