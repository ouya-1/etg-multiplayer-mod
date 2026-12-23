using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class EtgMultiplayerActiveEffectsState
    {
        internal readonly Dictionary<int, EtgMultiplayerPlugin.CheeseWheelLease> cheeseWheelLeases = new Dictionary<int, EtgMultiplayerPlugin.CheeseWheelLease>();
        internal readonly Dictionary<int, List<EtgMultiplayerPlugin.PendingCheeseEatRequest>> pendingCheeseEatsBySlot =
            new Dictionary<int, List<EtgMultiplayerPlugin.PendingCheeseEatRequest>>();
        internal readonly HashSet<int> cheeseConsumedEnemies = new HashSet<int>();
        internal readonly Dictionary<CheeseWheelItem, uint> activeItemLocalCheeses =
            new Dictionary<CheeseWheelItem, uint>();
        internal readonly List<int> cheeseEatSlotScratch = new List<int>();
        internal readonly ActiveUseLedgerCore activeUseLedger = new ActiveUseLedgerCore();
        internal float hostCheeseLastEatAudioAt { get { return activeUseLedger.HostCheeseLastEatAudioAt; } }
        internal int activeItemRetryCursor { get { return activeUseLedger.RetryCursor; } }
        internal readonly ActiveItemResendTraceCore activeItemResendTrace = new ActiveItemResendTraceCore();
        internal int activeItemResendCursor { get { return activeItemResendTrace.Cursor; } }
        internal readonly EtgMultiplayerPlugin.ActiveItemAnswer.ResendBudget activeItemResendsLeft = new EtgMultiplayerPlugin.ActiveItemAnswer.ResendBudget();
        internal readonly List<KeyValuePair<uint, EtgMultiplayerPlugin.ActiveItemAnswer>> activeItemResendScratch =
            new List<KeyValuePair<uint, EtgMultiplayerPlugin.ActiveItemAnswer>>(EtgMultiplayerPlugin.ActiveItemAnswerCapacityPerSlot * 4);
        internal HealPlayerItem activeItemReservedHeal { get { return activeUseLedger.ReservedHeal; } }

        internal long activeItemUseSent, activeItemUseAccepted, activeItemUseRejected;
        internal long activeItemUseExecuted, activeItemUseDuplicates;
        internal long activeItemUseInvalid { get { return activeUseLedger.UseInvalid; } }
        // R11/C10: the answer for an activation is recorded once and replayed verbatim, so a
        // retransmission is answered with the authority's *applied* result (for profiles 7/9/10 the
        // destination the authority itself resolved) instead of the request's own point.  The watermark
        // alone is not evidence that an ordinal ran, so it is never used to answer "executed".
        internal long activeItemUseReplays, activeItemUseUnprovenReplay, activeItemUseMismatchedReplay;
        internal long activeItemUseUnknown, activeItemAnswerEvicted, activeItemAnswerSlotRebinds;
        // The result contract's own bookkeeping: admissions refused before anything was executed, answers
        // the initiator confirmed, slow re-sends under pressure, terminal unknowns, and requests that
        // contradict a recorded activation.
        internal long activeItemUseDeferred, activeItemAnswerConfirmed, activeItemAnswerResends;
        internal long activeItemUseConflicts, activeItemUseIndeterminate, activeItemAnswerConfirmationsSent;
        // The client's side of the same contract: answers that kept the pending (deferred) and answers
        // that ended it as a genuine unknown.
        internal long activeItemUseDeferredAnswers, activeItemUseIndeterminateAnswers;
        internal long activeItemAnswerWouldBlock, activeItemAckRejected, activeItemAnswerAcknowledgements;
        internal long activeItemAnswerReacks, activeItemAckReclaims, activeItemUseUnresolved;
        // A consumer slot whose bound connection is a *different* process now must not receive an old
        // result, and a process that is not the bound consumer must not confirm one.
        internal long activeItemAnswerStaleIdentity, activeItemPresentationFailed;
        internal string activeItemUseLastReplay { get { return activeItemResendTrace.LastReplay; } }
        internal string activeItemUseLastUnknown { get { return activeItemResendTrace.LastUnknown; } }
        internal long activeItemPresentationPlayed, activeItemUseAbandoned;
        internal long activeItemStrikeSuppressed { get { return activeUseLedger.StrikeSuppressed; } }
        internal long activeItemGoopCircleAccepted, activeItemGoopLineAccepted, activeItemStrikeAccepted;
        internal long activeItemRadialControlAccepted, activeItemRadialControlTargets;
        internal long activeItemShieldAccepted, activeItemShieldBlocked;
        internal long activeItemHealAccepted, activeItemHealApplied;
        internal float activeItemHealAmountLast;
        internal readonly List<ulong> activeItemHealAppliedKeys = new List<ulong>();
        internal long activeItemEscapeAccepted, activeItemEscapeApplied;
        internal long activeItemEscapeWorldHalves, activeItemEscapeProjectilesCleared;
        // The destination the authority picked, as the room's own base position: it is what the answer
        // carries and what the fixtures compare against each end's real room.
        internal string activeItemEscapeDestination = "none";
        // The destination the authority picked and the destination this process really applied, as the
        // room's own base position.  They are profile-specific on purpose: the shared "last accepted"
        // string belongs to whatever answer arrived last, and a late duplicate answer for an earlier
        // profile really did overwrite it between the escape's answer and the fixture's read.
        internal Vector2 activeItemEscapeAuthorityRoom;
        internal Vector2 activeItemEscapeAppliedRoom;
        internal readonly List<ulong> activeItemEscapeAppliedKeys = new List<ulong>();
        // Host-side preflight result for the *current* accepted profile-7 use: the room the initiator is
        // leaving and the room the authority picked.  Resolved once (the pick consumes randomness) and
        // consumed by the execute step in the same frame, single-threaded.
        internal RoomHandler pendingEscapeFrom { get { return activeUseLedger.PendingEscapeFrom; } }
        internal RoomHandler pendingEscapeTo { get { return activeUseLedger.PendingEscapeTo; } }
        // Profile 8 (spawn-object entity) state.  The wire carries nothing but the item id, the ordinal
        // and the initiator's own body point: the entity, its position rule, its own lifetime and its
        // own cleanup all come from this process's copy of the item and this process's world.
        internal GameObject pendingSummonPrefab { get { return activeUseLedger.PendingSummonPrefab; } }
        internal RoomHandler pendingSummonRoom { get { return activeUseLedger.PendingSummonRoom; } }
        internal readonly List<EtgMultiplayerPlugin.SummonedEntity> summonedEntities = new List<EtgMultiplayerPlugin.SummonedEntity>();
        internal long activeItemSummonAccepted, activeItemSummonRefused, activeItemSummonGone;
        internal long activeItemCorpseBlastAccepted, activeItemCorpseBlastExploded;
        internal readonly List<GameObject> corpseBlastScratch = new List<GameObject>(120);
        internal readonly List<Vector2> corpseBlastPoints = new List<Vector2>(120);
        internal readonly List<byte> corpseBlastFlags = new List<byte>(120);
        internal readonly List<Vector2> corpseBlastDirections = new List<Vector2>(120);
        internal long corpseBlastSynergyBullets, corpseBlastSynergyShields;
        // 两个前置在**权威端**自己那份模板上就可能缺（`ShieldForCrisisStoneSynergy` 是道具预制体上的
        // 序列化字段、`AIBulletBank` 是组件）：缺了就不是"跑了没效果"，而是"这条分支在这个构建里
        // 跑不了"，所以分开计数，夹具据此判定前置而不是把 0 当成通过。
        internal long corpseBlastSynergyShieldMissing, corpseBlastSynergyBankMissing;
        // 补射没能挂上发起者（权威端没有远端玩家的 PlayerController）：伤害是真实的，归属不是。
        internal long corpseBlastSynergyUnattributed;
        internal long corpseBlastSynergyBulletsPresented, corpseBlastSynergyShieldsPresented;
        internal long corpseBlastFxSent, corpseBlastFxPlayed, corpseBlastFxInvalid;
        internal long activeItemSummonAnnounced, activeItemSummonFloorDrops;
        internal string activeItemSummonGuid = "none", activeItemSummonFacts = "none";
        internal Vector2 activeItemSummonAt;
        internal int activeItemSummonSlot = -1;
        internal float activeItemSummonLifetime;
        // Recomputed from the real ledger every tick (only the host tracks entities, so it stays 0 on a
        // receiver).  A non-public member for the same reason as the shield's: the fixture bridge reads
        // `Instance|NonPublic` members only, and a public one would silently read as absent.
        internal long activeItemSummonLive { get { return activeUseLedger.SummonLive; } }
        // Profile 9 (room object).  The object itself belongs to the environment contract from the
        // moment it exists - flips, breaks and chest state are that contract's business - so what is
        // recorded here is the authority's own creation point and the stable environment identity it
        // was published under, plus the counters the case reads.
        internal long activeItemRoomObjectAccepted, activeItemRoomObjectAnnounced;
        internal long activeItemRoomObjectRefused { get { return activeUseLedger.RoomObjectRefused; } }
        internal int activeItemRoomObjectSlot = -1;
        internal Vector2 activeItemRoomObjectAt;
        internal string activeItemRoomObjectFacts = "none";
        // The cell this accepted profile-9 use resolved to on the authority, consumed by the execute
        // step in the same frame (single-threaded).
        internal Vector2? pendingRoomObjectCell { get { return activeUseLedger.PendingRoomObjectCell; } }
        // Profile 10 (escape rope).  The item is the escape family's own member - it does *not* derive
        // from the teleporter, so profile 7 never classified it - and its destination is deterministic:
        // the floor's shop under the entrance hierarchy, and otherwise the room the user came from.  What
        // is recorded here is the authority's own decision (the room it resolved and which of the item's
        // two rules produced it), the world half it ran, and - on the initiator - the room its own body
        // was really moved to.
        internal long activeItemRopeAccepted, activeItemRopeRefused, activeItemRopeApplied;
        internal long activeItemRopeWorldHalves;
        internal string activeItemRopeDestination = "none";
        internal string activeItemRopeRule { get { return activeUseLedger.RopeRule; } }
        internal Vector2 activeItemRopeAuthorityRoom;
        internal Vector2 activeItemRopeAppliedRoom;
        internal readonly List<ulong> activeItemRopeAppliedKeys = new List<ulong>();
        // Host-side preflight result for the *current* accepted profile-10 use, consumed by the execute
        // step in the same frame (single-threaded).
        internal RoomHandler pendingRopeFrom { get { return activeUseLedger.PendingRopeFrom; } }
        internal RoomHandler pendingRopeTo { get { return activeUseLedger.PendingRopeTo; } }
        // R9.13 (plan 12.5): the attribution window and one authoritative execution's credit record.
        // The window is open only while the item's own effect runs, so what it credits belongs to that
        // activation and to nothing else; the packet is kept so a replayed request can be answered with
        // the same credit instead of a second, applied-twice one.
        // R9.14 (plan 12.5): the authoritative credit ledger.  Every enemy damage event the game
        // credits in this process adds to it, and the difference between it and the total last sent is
        // what a tick flush carries.  `damageCreditGeneration` is the ledger's identity: it changes
        // whenever the ledger is dropped, so a receiver can tell "the authority started over" from "a
        // total that is not newer than what I applied".
        internal byte damageCreditGeneration = 1;
        internal byte damageCreditAppliedGeneration { get { return activeUseLedger.DamageCreditAppliedGeneration; } }
        private readonly DamageCreditLedgerCore damageCreditLedger = new DamageCreditLedgerCore();
        internal int damageCreditDirtySlots { get { return activeUseLedger.DamageCreditDirtySlots; } }
        internal uint damageCreditAppliedSequence { get { return activeUseLedger.DamageCreditAppliedSequence; } }

        // Mid-run admission reads the live (not last-sent) total at its cut.
        internal float damageCreditLedgerTotal { get { return damageCreditLedger.Total; } }
        internal long damageCreditLedgerEvents { get { return damageCreditLedger.Events; } }
        internal float damageCreditSentTotal { get { return damageCreditLedger.SentTotal; } }
        internal uint damageCreditSequence { get { return damageCreditLedger.Sequence; } }
        internal int damageCreditSkipLogSuppressed { get { return damageCreditLedger.Suppressed; } }

        internal void AccumulateDamageCredit(float amount) { damageCreditLedger.Accumulate(amount); }
        internal bool TryFlushDamageCredit(float now, float interval, out float delta)
        {
            return damageCreditLedger.TryFlush(now, interval, out delta);
        }

        internal bool ShouldLogDamageCreditSkip(float now, bool verbose)
        {
            return damageCreditLedger.ShouldLogSkip(now, verbose);
        }

        internal void NoteDamageCreditSkipLogged(float now, float interval)
        {
            damageCreditLedger.NoteSkipLogged(now, interval);
        }

        // Separate boundaries preserve ordering with dirty slots and receiver state on teardown.
        internal void ResetDamageCreditTotals() { damageCreditLedger.ResetTotals(); }
        internal void ResetDamageCreditDelivery() { damageCreditLedger.ResetDelivery(); }
        internal void ResetDamageCreditSkipLog() { damageCreditLedger.ResetSkipLog(); }

        private sealed class DamageCreditLedgerCore
        {
            private float damageCreditLedgerTotal;
            private long damageCreditLedgerEvents;
            private float damageCreditSentTotal;
            private float damageCreditNextSendAt;
            private uint damageCreditSequence;
            private float damageCreditSkipLogAt;
            private int damageCreditSkipLogSuppressed;

            internal float Total { get { return damageCreditLedgerTotal; } }
            internal long Events { get { return damageCreditLedgerEvents; } }
            internal float SentTotal { get { return damageCreditSentTotal; } }
            internal uint Sequence { get { return damageCreditSequence; } }
            internal int Suppressed { get { return damageCreditSkipLogSuppressed; } }

            internal void Accumulate(float amount)
            {
                damageCreditLedgerTotal += amount;
                damageCreditLedgerEvents++;
            }

            // An outstanding seat may need the same cumulative value again, even at zero delta.
            internal bool TryFlush(float now, float interval, out float delta)
            {
                if (now < damageCreditNextSendAt)
                {
                    delta = 0f;
                    return false;
                }
                delta = damageCreditLedgerTotal - damageCreditSentTotal;
                damageCreditSentTotal = damageCreditLedgerTotal;
                damageCreditNextSendAt = now + interval;
                damageCreditSequence++;
                return true;
            }

            internal bool ShouldLogSkip(float now, bool verbose)
            {
                if (verbose || now >= damageCreditSkipLogAt) return true;
                damageCreditSkipLogSuppressed++;
                return false;
            }

            // Only consume the suppression count after the caller's log succeeds.
            internal void NoteSkipLogged(float now, float interval)
            {
                damageCreditSkipLogSuppressed = 0;
                damageCreditSkipLogAt = now + interval;
            }

            internal void ResetTotals()
            {
                damageCreditLedgerTotal = 0f;
                damageCreditLedgerEvents = 0;
                damageCreditSentTotal = 0f;
            }

            internal void ResetDelivery()
            {
                damageCreditNextSendAt = 0f;
                damageCreditSequence = 0;
            }

            internal void ResetSkipLog()
            {
                damageCreditSkipLogAt = 0f;
                damageCreditSkipLogSuppressed = 0;
            }
        }

        // These cuts follow ClearActiveItemState's world, never a transient peer binding.
        internal int damageCreditJoinWorld = -1;
        private readonly ActiveEffectDamageCreditWorldCore pendingDamageCreditWorld = new ActiveEffectDamageCreditWorldCore();
        internal readonly float[] damageCreditJoinTotals = new float[EtgMultiplayerPlugin.MaxPeers + 1];
        internal readonly byte[] damageCreditSend = new byte[EtgMultiplayerPlugin.ActiveItemUseDatagramSize];
        internal readonly byte[] damageCreditPending = new byte[EtgMultiplayerPlugin.ActiveItemUseDatagramSize];
        internal void BufferRecoveryDamageCredit(byte[] packet, byte generation, float total)
        {
            pendingDamageCreditWorld.BufferLatest(activeItemAnswerGeneration, packet, generation, total, damageCreditPending);
        }

        internal bool ClaimRecoveryDamageCredit()
        {
            return pendingDamageCreditWorld.ClaimReplay(activeItemAnswerGeneration);
        }

        private sealed class ActiveEffectDamageCreditWorldCore
        {
            private int damageCreditPendingWorld = -1;

            internal void BufferLatest(int world, byte[] packet, byte generation, float total, byte[] pending)
            {
                if (damageCreditPendingWorld == world
                    && (generation == pending[5] ? total <= BitConverter.ToSingle(pending, 12)
                        : unchecked((sbyte)(generation - pending[5])) <= 0)) return;
                Array.Copy(packet, pending, EtgMultiplayerPlugin.ActiveItemUseDatagramSize);
                damageCreditPendingWorld = world;
            }

            internal bool ClaimReplay(int world)
            {
                if (damageCreditPendingWorld != world) return false;
                damageCreditPendingWorld = -1;
                return true;
            }
        }

        internal bool applyingDamageCredit;
        internal long damageCreditLogged;
        // The counter names below keep their R9.13 spelling: the fixtures read them by name, and the
        // quantities they name (messages sent, events credited, the last update's amount, its record)
        // are the same evidence under the ledger.
        internal long activeItemDamageCreditSent;
        // A `long` like its sibling counters: the fixture bridge reads a counter by its declared type,
        // and a boxed `int` behind a `long` read is not a missing value but a hard cast failure in the
        // fixture (measured on the authority: `InvalidCastException` raised inside `FieldOr[Int64]`, which
        // aborted the case body before this stage could even write its own credit record).
        internal long activeItemDamageCreditEvents { get { return activeUseLedger.DamageCreditEvents; } }
        internal float activeItemDamageCreditAmount { get { return activeUseLedger.DamageCreditAmount; } }

        internal EtgMultiplayerPlugin.DamageCreditDiagnostic damageCreditDiagnostic;
        internal long activeItemDamageCreditReceived;
        internal float activeItemDamageCreditAppliedAmount;
        internal long activeItemDamageCreditIgnored;
        // Receiver side: the ledger generation this process is applying and the total of it that it
        // has already applied.  The cumulative message is what makes duplicates harmless; the last
        // update sequence is kept as evidence, not as a dedupe key.
        internal float activeItemDamageCreditAppliedTotal { get { return activeUseLedger.NativeAppliedTotal; } }
        internal float damageCreditAppliedTotal { get { return activeUseLedger.DamageCreditAppliedTotal; } }
        // Diagnostic accessor for the fixtures: the longest shield window any slot still has open, in
        // seconds (0 when none).  A field, not a property, because the fixture bridge reads fields; it
        // is recomputed from the real window bookkeeping every tick, and only the host tracks windows,
        // so on a client it stays 0.  *Non-public* on purpose: the bridge looks members up with
        // `Instance|NonPublic`, so a public field is invisible to it and every read of this one returned
        // the callers' fallback - measured as a shield assertion that passed on its own fallback.
        internal float activeItemShieldRemainingForTest;
        // slot -> the moment the authoritative shield window ends.  The owner's own shield runs
        // natively; this is the part the host needs in order to stop *its* projectiles at that body.
        internal readonly Dictionary<int, EtgMultiplayerPlugin.ActiveItemShieldWindow> activeItemShieldUntil =
            new Dictionary<int, EtgMultiplayerPlugin.ActiveItemShieldWindow>();
        internal readonly List<uint> activeItemShieldRemovals = new List<uint>();
        internal string activeItemUseLast { get { return activeUseLedger.UseLast; } }
        internal string activeItemUseLastReject { get { return activeItemResendTrace.LastReject; } }
        // The host's accepted point, kept on every peer so the fixtures can read where the effect was
        // announced without re-deriving it.
        internal string activeItemUseLastAccepted { get { return activeUseLedger.UseLastAccepted; } }
        internal uint activeItemUseOrdinal { get { return activeUseLedger.UseOrdinal; } }
        internal uint activeItemFairyGrants { get { return activeUseLedger.FairyGrants; } }
        internal uint activeItemRestoredOrdinal;
        internal int activeItemLocalBoundSlot;
        // The newest request per profile: one activation can produce more than one (a strike and the
        // goop of the same item), so "the last request" is not one packet - measured as a dedupe
        // assertion that sent the wrong profile's bytes 100 times and counted zero replays.
        internal readonly byte[][] lastActiveItemRequestByProfile = new byte[16][];
        private readonly Dictionary<int, uint> activeItemWatermarks = new Dictionary<int, uint>();
        private readonly Dictionary<int, ulong> activeItemRetiredBits = new Dictionary<int, ulong>();

        internal void MarkActiveItemRetired(int slot, uint ordinal)
        {
            uint watermark;
            if (!activeItemWatermarks.TryGetValue(slot, out watermark))
            {
                activeItemWatermarks[slot] = ordinal;
                activeItemRetiredBits[slot] = 1UL;
                return;
            }
            ulong retired = activeItemRetiredBits[slot];
            if (ordinal > watermark)
            {
                uint advance = ordinal - watermark;
                activeItemRetiredBits[slot] = ActiveEffectRetirementRules.Advance(retired, advance);
                activeItemWatermarks[slot] = ordinal;
            }
            else
            {
                uint age = watermark - ordinal;
                if (!ActiveEffectRetirementRules.IsOutside(age)) activeItemRetiredBits[slot] = ActiveEffectRetirementRules.Mark(retired, age);
            }
        }

        internal bool IsActiveItemRetired(int slot, uint ordinal)
        {
            uint watermark;
            if (!activeItemWatermarks.TryGetValue(slot, out watermark) || ordinal > watermark) return false;
            uint age = watermark - ordinal;
            return ActiveEffectRetirementRules.IsOutside(age) || ActiveEffectRetirementRules.IsMarked(activeItemRetiredBits[slot], age);
        }

        internal void ClearActiveItemRetirementForSlot(int slot)
        {
            activeItemWatermarks.Remove(slot);
            activeItemRetiredBits.Remove(slot);
        }

        internal void ClearActiveItemRetirement()
        {
            activeItemWatermarks.Clear();
            activeItemRetiredBits.Clear();
        }

        internal readonly Dictionary<Guid, Dictionary<uint, EtgMultiplayerPlugin.ActiveItemAnswer>> activeItemAnswers =
            new Dictionary<Guid, Dictionary<uint, EtgMultiplayerPlugin.ActiveItemAnswer>>();
        internal readonly Dictionary<Guid, Queue<uint>> activeItemAnswerOrder =
            new Dictionary<Guid, Queue<uint>>();
        internal readonly Dictionary<int, Guid> activeItemAnswerIncarnation = new Dictionary<int, Guid>();
        internal readonly Dictionary<int, Dictionary<uint, byte[]>> activeItemAckPackets =
            new Dictionary<int, Dictionary<uint, byte[]>>();
        internal readonly Dictionary<int, Queue<uint>> activeItemAckOrder = new Dictionary<int, Queue<uint>>();
        // Every world/session generation has its own records: a record from the floor or session that
        // produced it can never name a destination of the current one.
        internal int activeItemAnswerGeneration;
        // Keyed per (slot, item, profile): one native activation can submit two parts (a strike and
        // the goop that belongs to the same item), and a single per-slot interval rejected the second
        // part of the very same use - measured as "profile=2 item=443 ordinal=2 reason=4 [inside the
        // acceptance interval]" on a use whose strike had just been accepted.
        internal readonly Dictionary<long, float> activeItemNextAllowed = new Dictionary<long, float>();

        internal float activeItemBlockedLogAt;

        internal readonly List<long> activeItemRateKeyScratch = new List<long>();

        internal readonly List<EtgMultiplayerPlugin.PendingActiveItemRequest> activeItemPending =
            new List<EtgMultiplayerPlugin.PendingActiveItemRequest>(),
            activeItemLate = new List<EtgMultiplayerPlugin.PendingActiveItemRequest>(EtgMultiplayerPlugin.PendingActiveItemRequest.LateCapacity);
        internal EtgMultiplayerPlugin.PendingActiveUseBatch activeItemUseInFlightBatch { get { return activeUseLedger.UseInFlightBatch; } }

        // ---- lane #229 (Life Orb, gun 595): soul level observation and A2a confirmed-hit delivery --
        //
        // The footer state byte's bit6 (GUN_STATE_FLAGS; the table lives next to lifeOrbStateBits in
        // EtgMultiplayerWeapons.cs) is this process's own Life Orb soul level.  It is set only after
        // the native handler really stored a soul (a fatal damage context for this player's held 595
        // gun) and cleared from ClearSoul - the single native reset path (reload release, OnDisable,
        // losing/disabled gun) - so the latch equals the native truth without polling private fields
        // every frame.  It describes the owner's own process only; a teammate's level arrives in the
        // footer's state byte and is rebuilt by the gun drive.
        internal int lifeOrbHooked;
        internal long lifeOrbStored, lifeOrbCleared;
        internal long lifeOrbConfirmDelivered, lifeOrbConfirmDedup, lifeOrbConfirmMissed;
        internal int lifeOrbA2aUnavailable;
        internal long lifeOrbHookLogs;
        internal readonly uint[] lifeOrbAckRing = new uint[64];
        internal int lifeOrbAckCursor;
        internal uint lifeOrbAckEpoch = 0;
    }
}
