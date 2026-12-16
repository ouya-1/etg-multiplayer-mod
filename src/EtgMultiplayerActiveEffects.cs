using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Dungeonator;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // R9 (plan 12.3) active-item profiles:
    //   profile 1  projectile / explosion / targeted attack
    //   profile 2  goop circle (a targeted attack's own doesGoop part)
    //   profile 3  goop line (the directional attack family's doesGoop part)
    //   profile 4  radial control / time-stop (room actors and nearby environment, owner clock)
    //   profile 15 room-target action (Empty Bottle fairy capture / Wand of Wonder)
    //   profile 5  shield / immunity (the authoritative window the host's own projectiles obey)
    //   profile 6  heal / supply (the item's own "every player" rule on every body)
    //   profile 7  teleport / escape (the authority picks and validates the destination room)
    //   profile 8  spawn-object entity / turret (the authority creates the actor, owns its lifetime)
    //   profile 9  room object / folding table (the authority creates the object inside the existing
    //              environment contract, so it is flippable and breakable like any other object)
    //
    // What was wrong before them: the world-affecting part of an active item's use ran only on the
    // process that pressed the key, so the authoritative world (and every other player) never saw
    // it.  Measured on the previous candidates as "host hp 400->400" (strike) and as goop cells that
    // existed on the initiator only.
    //
    // Where each part is intercepted, and why there: the game calls PlayerItem.Use -> (second press)
    // DoActiveEffect, which for this family reaches
    //   DoStrike(target)                        -> Exploder.Explode(...)          (profile 1)
    //   HandleEngoopening(worldCenter, radius)  -> TimedAddGoopCircle(...)        (profile 2)
    //   HandleEngoopening(startPoint, direction)-> TimedAddGoopLine(...)          (profile 3)
    // Those are the calls that change the world.  Intercepting exactly them keeps the native
    // consumption, cooldown, reticle, screen flash and audio behaviour as the game implements them
    // and moves only the world-affecting calls to the host - which also means an item that does both
    // a strike and goop produces two coordinated submissions under one native activation.
    //
    // Slice statement, so nothing here claims more than it does:
    //   supported   - the three profiles above on a real item of the matching native family, used by
    //                 a client: the request carries the item id, a monotonic per-process ordinal, the
    //                 native point and the profile.  The host resolves the item against its own
    //                 database (the wire never carries a strength or geometry value), checks the point
    //                 against that item's own reach from the initiator's replicated position, and
    //                 runs the game's own call once: Exploder.Explode / TimedAddGoopCircle /
    //                 TimedAddGoopLine (the line's geometry is derived on the host from its own
    //                 positions and the item's own fields).
    //   consumption - native Use() charges on the first press. Only a definitive rejection of
    //                 every replaced coordinate effect restores that pre-arm charge.
    //   delivery    - the request is retransmitted until the host's answer for that ordinal arrives;
    //                 the host's per-slot retirement window prevents retransmissions from executing twice.
    //   presentation- profile 1 plays the item's own explosion effect object at the accepted point;
    //                 profiles 2/3 need none, because the goop cells themselves are already
    //                 replicated as floor state by the R4 op/cell channel (verified by the fixture
    //                 comparing every peer's real native cells against the host's); profile 8 needs
    //                 none either, because the entity is an ordinary world actor and its whole
    //                 presence on a receiver is the same host->client actor replication every enemy
    //                 already uses.
    //   unsupported - the room-object category beyond the existing FoldingTable contract, cooldown
    //                 state on other peers, persistent effect baselines, cancellation, goop
    //                 splashes/VFX, and the summon items whose own controller needs an *owner object*
    //                 that does not exist on the host for a remote player (the companion family: its
    //                 `CompanionController.Initialize` takes a PlayerController, and the host has none
    //                 for a ghost - see the profile-8 statement below).  Items whose strike data does
    //                 no damage and items with no goop definition are deliberately not managed: there
    //                 would be nothing authoritative to land.
    public partial class EtgMultiplayerPlugin
    {
        // Wire, inside the world envelope.  Both datagrams are 28 bytes so the fault harness models
        // them with one width:
        //   MsgActiveItemUse (0x5B, client -> host): [5] slot, [6] receipt kind, [7] revision,
        //     [8..11] int wire pickup ID, [12..15] uint ordinal, [16..19] float x, [20..23] float y,
    //     [24] profile, [25] result owner for receipts, [26] request flags, [27] line aim low byte
        //   MsgActiveItemUsed (0x5E, host -> everyone): [5] result, [6] reason, [7] revision,
        //     [8..11] wire pickup ID, [12..15] ordinal, [16..19] float x, [20..23] float y,
        //     [24] profile, [25] initiator slot (from protocol 34; a receiver keys its
        //     once-per-activation application by owner+ordinal), [26] request flags,
    //     [27] profile detail: teleporter metadata, line aim low byte, or radial owner gate
        //   MsgDamageCredit (0x5F, host -> everyone, protocol 40; its layout carries a ledger from
        //     protocol 41): [5] ledger generation, [6] reserved, [7] revision, [8..11] uint update
        //     sequence, [12..15] float *cumulative* credited total of that generation, [16..19] int
        //     cumulative credited event count, [20..23] reserved, [24] reserved, [25] sender slot
        //     (the authority), [26..27] reserved.  Cumulative totals make the update idempotent - a
        //     duplicated datagram, a re-ordered older one and a long gap are all handled by "apply the
        //     difference" - and the generation byte is what lets the authority drop its ledger without
        //     a receiver comparing fresh totals against stale ones.
        // R9.14 (plan 12.5): the credited damage is no longer scoped to an activation at all.  The
        // ledger is flushed at a bounded rate, and only when it changed, so a firefight costs at most
        // one small datagram per interval per peer instead of one per damage event - while the amount
        // each owner applies is still the game's own sum (a batch of positive credits is the same
        // arithmetic as applying them one by one, both clamped at zero).
        private const float ActiveDamageCreditInterval = 0.2f;
        private const byte MsgActiveItemUse = 0x5B;
        private const byte MsgActiveItemUsed = 0x5E;
        private const byte MsgDamageCredit = 0x5F;
        private const int ActiveItemUseDatagramSize = 28;

        [StructLayout(LayoutKind.Explicit)]
        private struct ActiveEffectWord
        {
            [FieldOffset(0)] public uint U32;
            [FieldOffset(0)] public int I32;
            [FieldOffset(0)] public float F32;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            public void Put(byte[] packet, int offset)
            {
                if (offset < 0) throw new ArgumentOutOfRangeException("offset");
                if (offset > packet.Length - 4) throw new ArgumentException("Short packet");
                packet[offset] = b0;
                packet[offset + 1] = b1;
                packet[offset + 2] = b2;
                packet[offset + 3] = b3;
            }
        }
        private const int ActiveItemProfileOffset = 24;
        private const byte ActiveProfileStrike = 1;
        private const byte ActiveProfileGoopCircle = 2;
        private const byte ActiveProfileGoopLine = 3;
        private const byte ActiveProfileRadialControl = 4;
        private const byte ActiveProfileShield = 5;
        private const byte ActiveProfileHeal = 6;
        private const byte ActiveProfileEscape = 7;
        private const byte ActiveProfileSummon = 8;
        private const byte ActiveProfileRoomObject = 9;
        private const byte ActiveProfileEscapeRope = 10;
        // R10（计划 13.5「延迟销毁/交互尸体」·尸体玩法）：`CorpseExplodeActiveItem`（item 403）
        // 的 `DoEffect` 遍历**本进程**的 `StaticReferenceManager.AllCorpses`，对用户所在房间的每一具尸体
        // 调带伤害的 `Exploder.Explode` 再 `Destroy` 它。反例（§11.73，`r1-20260917-212530-088`）：
        // 客户端按下它之后，那一具只在按键那一端消失（`corpseNear=0`），A/B/D 仍然持有，
        // 而 mod 的主动道具闸门 `useAccepted=useRejected=0`（完全没看到这次使用）。
        private const byte ActiveProfileCorpseBlast = 11;
        private const byte ActiveProfileDrill = 13;
        private const byte ActiveProfileCheeseWheel = 14;
        private const byte ActiveItemRequestFlagsCheeseEnded = 0x40;
        private const float CheeseWheelLeaseSlackSeconds = 1.5f;
        private const float PendingCheeseEatGraceSeconds = 0.15f;
        private const int PendingCheeseEatSlotCapacity = 8;
        private const float CheeseEatAudioMinInterval = 0.06f;

        private readonly Dictionary<int, CheeseWheelLease> cheeseWheelLeases = new Dictionary<int, CheeseWheelLease>();
        private readonly Dictionary<int, List<PendingCheeseEatRequest>> pendingCheeseEatsBySlot =
            new Dictionary<int, List<PendingCheeseEatRequest>>();
        private readonly HashSet<int> cheeseConsumedEnemies = new HashSet<int>();
        private readonly Dictionary<CheeseWheelItem, uint> activeItemLocalCheeses =
            new Dictionary<CheeseWheelItem, uint>();
        private readonly List<int> cheeseEatSlotScratch = new List<int>();
        private float hostCheeseLastEatAudioAt;
        // 反例（`r1-20260917-213806-417`）：主机执行了那次爆炸（fx=2），三个客户端 fx=0——
        // 尸体是没了，但**表现**没有跨端。这条消息把"炸了哪几具"带过去，接收端只重放表现
        // （那件道具自己的特效预制体 + 它自己的震屏设置），不带任何伤害。
        private const byte MsgCorpseBlastFx = 0x8A;
        private const int CorpseBlastFxHeader = 12;   // [8..12) = wire pickup ID
        // 每一点 12 字节：short x, short y（0.1 单位）、short dx, short dy（补射方向，0.01 单位）、
        // flags、3 字节保留。协议 55 之前是 4 字节（只有位置）——协同分支的"这一具补射了/放了护盾"
        // 必须有地方带（见 `ExplodeCorpsesInRoom`）。
        private const int CorpseBlastFxPointSize = 12;
        private const byte CorpseBlastFxFlagBullet = 1;
        private const byte CorpseBlastFxFlagShield = 2;
        // 0x5B（请求）的 [26]：**发起者自己**对两个协同判据的结论。原生的判据是
        // `user.HasActiveBonusSynergy(...)`——`user` 是真正按道具的那个 PlayerController，而它的
        // 背包只存在于**它自己的进程**里（权威端对远端玩家没有 PlayerController：`AllPlayers`
        // 从不含联机玩家，见 §11.x 与 `ActiveItemHealPrefix` 的说明），所以这两个判据只能在发起端
        // 求值、随请求上报，权威端再据此跑玩法那一半。偏移取 [26] 而不是 [25]：答案 0x5E 的 [25]
        // 已经是发起者 slot，两个布局不共用同一个字节。
        private const int ActiveItemRequestFlagsOffset = 26;
        private const byte CorpseBlastRequestShoot = 1;   // 发起者身上有 CORPSE_EXPLOSHOOT
        private const byte CorpseBlastRequestShield = 2;  // 发起者身上有 CRISIS_ROCK
        private const int CorpseBlastFxMaxPoints = 60;
        private const byte ActiveItemResultRejected = 0;
        private const byte ActiveItemResultExecuted = 1;
        private const byte ActiveItemReasonNone = 0;
        private const byte ActiveItemReasonUnknownItem = 1;
        private const byte ActiveItemReasonRange = 2;
        private const byte ActiveItemReasonAbsentUser = 3;
        private const byte ActiveItemReasonBusy = 4;
        private const byte ActiveItemReasonProfile = 5;
        // R11 (result contract).  `Deferred` is not an outcome: the authority has not admitted the
        // activation (its answer record is full, or the request contradicts a recorded one), so nothing
        // was executed and nothing was lost - the initiator keeps its pending and retries, and the
        // authority slow-resends the unconfirmed answers that hold the space.  `Indeterminate` is the
        // terminal statement that the authority cannot stand behind the outcome (an effect that threw
        // after part of its work): nothing is refunded and nothing is replayed.
        private const byte ActiveItemReasonDeferred = 6;
        private const byte ActiveItemReasonIndeterminate = 7;
        // The receipt subtype on the *request* opcode: the initiator confirms it received the authority's
        // result for one ordinal.  It reuses the accepted ordinal, so an authority that does not know the
        // bit sees an ordinal at or below its watermark and only re-sends the recorded answer - never a
        // second execution.
        private const byte ActiveItemRequestFlagsReceipt = 0x80;
        // A definite rejection has no effect to apply and is not an unknown outcome.
        private const byte ActiveItemReceiptRejected = 3;
        // The wait between slow re-sends of one unconfirmed answer while the record is under pressure:
        // a recovery state machine, not a fast retry.
        private const float ActiveItemAnswerResendInterval = 1f;
        private const int ActiveItemRetryQuota = 8;
        private const int ActiveItemResendQuota = 8;
        private int activeItemRetryCursor, activeItemResendCursor;
        private readonly ActiveItemAnswer.ResendBudget activeItemResendsLeft = new ActiveItemAnswer.ResendBudget();
        private readonly List<KeyValuePair<uint, ActiveItemAnswer>> activeItemResendScratch =
            new List<KeyValuePair<uint, ActiveItemAnswer>>(ActiveItemAnswerCapacityPerSlot * 4);
        private HealPlayerItem activeItemReservedHeal;
        // The owner's own cooldown is the real limit; this only bounds a client that reports uses
        // faster than any native cooldown could allow.
        private const float ActiveItemMinInterval = 0.2f;
        private const int ActiveItemMaxAttempts = 8;
        private const float ActiveItemRetryInterval = 0.15f;
        private const float ActiveItemGiveUpSeconds = 6f;
        // The shield sits on the owner's body; the host has no collider for a remote player, so the
        // authoritative block is a radius test around the replicated position.
        private const float ActiveItemShieldBlockRadius = 1.2f;

        private long activeItemUseSent, activeItemUseAccepted, activeItemUseRejected;
        private long activeItemUseExecuted, activeItemUseDuplicates, activeItemUseInvalid;
        // R11/C10: the answer for an activation is recorded once and replayed verbatim, so a
        // retransmission is answered with the authority's *applied* result (for profiles 7/9/10 the
        // destination the authority itself resolved) instead of the request's own point.  The watermark
        // alone is not evidence that an ordinal ran, so it is never used to answer "executed".
        private long activeItemUseReplays, activeItemUseUnprovenReplay, activeItemUseMismatchedReplay;
        private long activeItemUseUnknown, activeItemAnswerEvicted, activeItemAnswerSlotRebinds;
        // The result contract's own bookkeeping: admissions refused before anything was executed, answers
        // the initiator confirmed, slow re-sends under pressure, terminal unknowns, and requests that
        // contradict a recorded activation.
        private long activeItemUseDeferred, activeItemAnswerConfirmed, activeItemAnswerResends;
        private long activeItemUseConflicts, activeItemUseIndeterminate, activeItemAnswerConfirmationsSent;
        // The client's side of the same contract: answers that kept the pending (deferred) and answers
        // that ended it as a genuine unknown.
        private long activeItemUseDeferredAnswers, activeItemUseIndeterminateAnswers;
        private long activeItemAnswerWouldBlock, activeItemAckRejected, activeItemAnswerAcknowledgements;
        private long activeItemAnswerReacks, activeItemAckReclaims, activeItemUseUnresolved;
        // A consumer slot whose bound connection is a *different* process now must not receive an old
        // result, and a process that is not the bound consumer must not confirm one.
        private long activeItemAnswerStaleIdentity, activeItemPresentationFailed;
        private string activeItemUseLastReplay = "none";
        private string activeItemUseLastUnknown = "none";
        private long activeItemStrikeSuppressed, activeItemPresentationPlayed, activeItemUseAbandoned;
        private long activeItemGoopCircleAccepted, activeItemGoopLineAccepted, activeItemStrikeAccepted;
        private long activeItemRadialControlAccepted, activeItemRadialControlTargets;
        private long activeItemShieldAccepted, activeItemShieldBlocked;
        private long activeItemHealAccepted, activeItemHealApplied;
        private float activeItemHealAmountLast;
        // One application per (initiator slot, activation ordinal) on this process: the activation is
        // announced to every peer, the initiator keeps its native local heal, and retransmissions must
        // not heal a body twice.  The list is bounded and FIFO; ordinals are monotone per session.
        private const int ActiveItemHealKeyCapacity = 64;
        private readonly List<ulong> activeItemHealAppliedKeys = new List<ulong>();
        private long activeItemEscapeAccepted, activeItemEscapeApplied;
        private long activeItemEscapeWorldHalves, activeItemEscapeProjectilesCleared;
        // The destination the authority picked, as the room's own base position: it is what the answer
        // carries and what the fixtures compare against each end's real room.
        private string activeItemEscapeDestination = "none";
        // The destination the authority picked and the destination this process really applied, as the
        // room's own base position.  They are profile-specific on purpose: the shared "last accepted"
        // string belongs to whatever answer arrived last, and a late duplicate answer for an earlier
        // profile really did overwrite it between the escape's answer and the fixture's read.
        private Vector2 activeItemEscapeAuthorityRoom;
        private Vector2 activeItemEscapeAppliedRoom;
        private readonly List<ulong> activeItemEscapeAppliedKeys = new List<ulong>();
        // Host-side preflight result for the *current* accepted profile-7 use: the room the initiator is
        // leaving and the room the authority picked.  Resolved once (the pick consumes randomness) and
        // consumed by the execute step in the same frame, single-threaded.
        private RoomHandler pendingEscapeFrom;
        private RoomHandler pendingEscapeTo;
        // Profile 8 (spawn-object entity) state.  The wire carries nothing but the item id, the ordinal
        // and the initiator's own body point: the entity, its position rule, its own lifetime and its
        // own cleanup all come from this process's copy of the item and this process's world.
        private GameObject pendingSummonPrefab;
        private RoomHandler pendingSummonRoom;
        private readonly List<SummonedEntity> summonedEntities = new List<SummonedEntity>();
        private long activeItemSummonAccepted, activeItemSummonRefused, activeItemSummonGone;
        private long activeItemCorpseBlastAccepted, activeItemCorpseBlastExploded;
        private readonly List<GameObject> corpseBlastScratch = new List<GameObject>(120);
        private readonly List<Vector2> corpseBlastPoints = new List<Vector2>(120);
        private readonly List<byte> corpseBlastFlags = new List<byte>(120);
        private readonly List<Vector2> corpseBlastDirections = new List<Vector2>(120);
        private long corpseBlastSynergyBullets, corpseBlastSynergyShields;
        // 两个前置在**权威端**自己那份模板上就可能缺（`ShieldForCrisisStoneSynergy` 是道具预制体上的
        // 序列化字段、`AIBulletBank` 是组件）：缺了就不是"跑了没效果"，而是"这条分支在这个构建里
        // 跑不了"，所以分开计数，夹具据此判定前置而不是把 0 当成通过。
        private long corpseBlastSynergyShieldMissing, corpseBlastSynergyBankMissing;
        // 补射没能挂上发起者（权威端没有远端玩家的 PlayerController）：伤害是真实的，归属不是。
        private long corpseBlastSynergyUnattributed;
        private long corpseBlastSynergyBulletsPresented, corpseBlastSynergyShieldsPresented;
        private long corpseBlastFxSent, corpseBlastFxPlayed, corpseBlastFxInvalid;
        private long activeItemSummonAnnounced, activeItemSummonFloorDrops;
        private string activeItemSummonGuid = "none", activeItemSummonFacts = "none";
        private Vector2 activeItemSummonAt;
        private int activeItemSummonSlot = -1;
        private float activeItemSummonLifetime;
        // Recomputed from the real ledger every tick (only the host tracks entities, so it stays 0 on a
        // receiver).  A private field for the same reason as the shield's: the fixture bridge reads
        // `Instance|NonPublic` members only, and a public one would silently read as absent.
        private long activeItemSummonLive;
        // Profile 9 (room object).  The object itself belongs to the environment contract from the
        // moment it exists - flips, breaks and chest state are that contract's business - so what is
        // recorded here is the authority's own creation point and the stable environment identity it
        // was published under, plus the counters the case reads.
        private long activeItemRoomObjectAccepted, activeItemRoomObjectRefused, activeItemRoomObjectAnnounced;
        private int activeItemRoomObjectSlot = -1;
        private Vector2 activeItemRoomObjectAt;
        private string activeItemRoomObjectFacts = "none";
        // The cell this accepted profile-9 use resolved to on the authority, consumed by the execute
        // step in the same frame (single-threaded).
        private Vector2? pendingRoomObjectCell;
        // Profile 10 (escape rope).  The item is the escape family's own member - it does *not* derive
        // from the teleporter, so profile 7 never classified it - and its destination is deterministic:
        // the floor's shop under the entrance hierarchy, and otherwise the room the user came from.  What
        // is recorded here is the authority's own decision (the room it resolved and which of the item's
        // two rules produced it), the world half it ran, and - on the initiator - the room its own body
        // was really moved to.
        private long activeItemRopeAccepted, activeItemRopeRefused, activeItemRopeApplied;
        private long activeItemRopeWorldHalves;
        private string activeItemRopeDestination = "none";
        private string activeItemRopeRule = "none";
        private Vector2 activeItemRopeAuthorityRoom;
        private Vector2 activeItemRopeAppliedRoom;
        private readonly List<ulong> activeItemRopeAppliedKeys = new List<ulong>();
        // Host-side preflight result for the *current* accepted profile-10 use, consumed by the execute
        // step in the same frame (single-threaded).
        private RoomHandler pendingRopeFrom;
        private RoomHandler pendingRopeTo;
        // R9.13 (plan 12.5): the attribution window and one authoritative execution's credit record.
        // The window is open only while the item's own effect runs, so what it credits belongs to that
        // activation and to nothing else; the packet is kept so a replayed request can be answered with
        // the same credit instead of a second, applied-twice one.
        // R9.14 (plan 12.5): the authoritative credit ledger.  Every enemy damage event the game
        // credits in this process adds to it, and the difference between it and the total last sent is
        // what a tick flush carries.  `damageCreditGeneration` is the ledger's identity: it changes
        // whenever the ledger is dropped, so a receiver can tell "the authority started over" from "a
        // total that is not newer than what I applied".
        private byte damageCreditGeneration = 1, damageCreditAppliedGeneration;
        private float damageCreditLedgerTotal;
        private long damageCreditLedgerEvents;
        private float damageCreditSentTotal;
        private int damageCreditDirtySlots;
        private float damageCreditNextSendAt;
        private uint damageCreditSequence, damageCreditAppliedSequence;
        // These cuts follow ClearActiveItemState's world, never a transient peer binding.
        private int damageCreditJoinWorld = -1, damageCreditPendingWorld = -1;
        private readonly float[] damageCreditJoinTotals = new float[MaxPeers + 1];
        private readonly byte[] damageCreditSend = new byte[ActiveItemUseDatagramSize];
        private readonly byte[] damageCreditPending = new byte[ActiveItemUseDatagramSize];
        private bool applyingDamageCredit;
        private long damageCreditLogged;
        // The counter names below keep their R9.13 spelling: the fixtures read them by name, and the
        // quantities they name (messages sent, events credited, the last update's amount, its record)
        // are the same evidence under the ledger.
        private long activeItemDamageCreditSent;
        // A `long` like its sibling counters: the fixture bridge reads a counter by its declared type,
        // and a boxed `int` behind a `long` read is not a missing value but a hard cast failure in the
        // fixture (measured on the authority: `InvalidCastException` raised inside `FieldOr[Int64]`, which
        // aborted the case body before this stage could even write its own credit record).
        private long activeItemDamageCreditEvents;
        private float activeItemDamageCreditAmount;

        private DamageCreditDiagnostic damageCreditDiagnostic;

        private string ActiveItemDamageCreditLast
        {
            get
            {
                DamageCreditDiagnostic value = damageCreditDiagnostic;
                if (value.stage == 0) return "none";
                if (value.stage == 1)
                    return "events=" + value.events + " amount=" + value.delta
                        + " ledgerTotal=" + value.total + " fatal=" + value.fatal;
                string origin = value.stage == 3 ? "mySlot=" + value.slot + " " : "";
                return origin + "generation=" + value.generation + " sequence=" + value.sequence
                    + " events=" + value.events + " cumulative=" + value.total + " delta=" + value.delta;
            }
        }
        private long activeItemDamageCreditReceived;
        private float activeItemDamageCreditAppliedAmount;
        private long activeItemDamageCreditIgnored;
        private const float DamageCreditSkipLogIntervalSeconds = 10f;
        private float damageCreditSkipLogAt;
        private int damageCreditSkipLogSuppressed;
        // Receiver side: the ledger generation this process is applying and the total of it that it
        // has already applied.  The cumulative message is what makes duplicates harmless; the last
        // update sequence is kept as evidence, not as a dedupe key.
        private float activeItemDamageCreditAppliedTotal, damageCreditAppliedTotal;
        // Diagnostic accessor for the fixtures: the longest shield window any slot still has open, in
        // seconds (0 when none).  A field, not a property, because the fixture bridge reads fields; it
        // is recomputed from the real window bookkeeping every tick, and only the host tracks windows,
        // so on a client it stays 0.  *Private* on purpose: the bridge looks members up with
        // `Instance|NonPublic`, so a public field is invisible to it and every read of this one returned
        // the callers' fallback - measured as a shield assertion that passed on its own fallback.
        private float activeItemShieldRemainingForTest;
        // slot -> the moment the authoritative shield window ends.  The owner's own shield runs
        // natively; this is the part the host needs in order to stop *its* projectiles at that body.
        private readonly Dictionary<int, ActiveItemShieldWindow> activeItemShieldUntil =
            new Dictionary<int, ActiveItemShieldWindow>();
        private readonly List<uint> activeItemShieldRemovals = new List<uint>();
        private string activeItemUseLast = "none", activeItemUseLastReject = "none";
        // The host's accepted point, kept on every peer so the fixtures can read where the effect was
        // announced without re-deriving it.
        private string activeItemUseLastAccepted = "none";
        private uint activeItemUseOrdinal, activeItemFairyGrants;
        private uint activeItemRestoredOrdinal;
        private int activeItemLocalBoundSlot;
        private byte[] lastActiveItemRequestPacket;
        // The newest request per profile: one activation can produce more than one (a strike and the
        // goop of the same item), so "the last request" is not one packet - measured as a dedupe
        // assertion that sent the wrong profile's bytes 100 times and counted zero replays.
        private readonly byte[][] lastActiveItemRequestByProfile = new byte[16][];
        private readonly Dictionary<int, uint> activeItemWatermarks = new Dictionary<int, uint>();
        private readonly Dictionary<int, ulong> activeItemRetiredBits = new Dictionary<int, ulong>();
        // The recorded answer per (connection incarnation, ordinal).  Keyed by the incarnation and not
        // by the slot alone: a slot can be granted again to another connection, and the new owner's
        // ordinal 1 must never be answered with the previous owner's activation.  A record is released
        // only after every authenticated consumer of its result has confirmed it (or left the session),
        // so a full record defers the next activation instead of dropping a result nobody confirmed; an
        // ordinal with no record is answered with nothing rather than a claim the authority cannot
        // stand behind (that client has its own bounded retry).
        private const int ActiveItemAnswerCapacityPerSlot = 32;
        private readonly Dictionary<Guid, Dictionary<uint, ActiveItemAnswer>> activeItemAnswers =
            new Dictionary<Guid, Dictionary<uint, ActiveItemAnswer>>();
        private readonly Dictionary<Guid, Queue<uint>> activeItemAnswerOrder =
            new Dictionary<Guid, Queue<uint>>();
        private readonly Dictionary<int, Guid> activeItemAnswerIncarnation = new Dictionary<int, Guid>();
        // The initiator's own copy of the receipts it sent, bounded per owner slot: an answer that is
        // replayed after the pending was already retired (its first receipt was lost) is confirmed
        // again from these exact bytes instead of being applied a second time or left unconfirmed.
        private const int ActiveItemAckCapacityPerSlot = 32;
        private readonly Dictionary<int, Dictionary<uint, byte[]>> activeItemAckPackets =
            new Dictionary<int, Dictionary<uint, byte[]>>();
        private readonly Dictionary<int, Queue<uint>> activeItemAckOrder = new Dictionary<int, Queue<uint>>();
        // Every world/session generation has its own records: a record from the floor or session that
        // produced it can never name a destination of the current one.
        private int activeItemAnswerGeneration;
        // Keyed per (slot, item, profile): one native activation can submit two parts (a strike and
        // the goop that belongs to the same item), and a single per-slot interval rejected the second
        // part of the very same use - measured as "profile=2 item=443 ordinal=2 reason=4 [inside the
        // acceptance interval]" on a use whose strike had just been accepted.
        private readonly Dictionary<long, float> activeItemNextAllowed = new Dictionary<long, float>();

        private void RestoreActiveItemOrdinal(uint reservedThrough)
        {
            activeItemUseInFlightBatch = null;
            activeItemPending.Clear();
            activeItemLate.Clear();
            teleporterUses.Clear();
            PendingActiveUseBatch.armed.Clear();
            activeItemFairyGrants = 0;
            activeItemLocalCheeses.Clear();
            activeItemUseOrdinal = Math.Max(activeItemUseOrdinal, reservedThrough);
            activeItemRestoredOrdinal = activeItemUseOrdinal;
        }

        private float activeItemBlockedLogAt;

        private void ClearLocalActiveItemBinding(int oldSlot, int newSlot, bool wireChanged, bool resetOrdinal = false)
        {
            activeItemUseInFlightBatch = null;
            activeItemPending.Clear();
            activeItemLate.Clear();
            teleporterUses.Clear();
            PendingActiveUseBatch.armed.Clear();
            activeItemRetryCursor = 0;
            // A delayed end callback must not close a lease in the new ordinal space.
            activeItemLocalCheeses.Clear();
            activeItemFairyGrants = 0;
            lastActiveItemRequestPacket = null;
            Array.Clear(lastActiveItemRequestByProfile, 0, lastActiveItemRequestByProfile.Length);
            // A binding retires requests, not the owner's ordinal space. Other consumers
            // still remember (slot, ordinal); keep their receipts here as well.
            if (wireChanged)
            {
                activeItemAckPackets.Clear();
                activeItemAckOrder.Clear();
                activeItemHealAppliedKeys.Clear();
            }
            if ((wireChanged || resetOrdinal) && !clientRecoveryRequired) activeItemUseOrdinal = 0u;
            activeItemRestoredOrdinal = activeItemUseOrdinal;
            int previousSlot = oldSlot != 0 ? oldSlot : activeItemLocalBoundSlot;
            if (previousSlot != newSlot && previousSlot != 0) ClearActiveItemSlotReceipts(previousSlot);
            if (previousSlot != newSlot || wireChanged || (resetOrdinal && !clientRecoveryRequired))
                ClearActiveItemSlotReceipts(newSlot);
            activeItemLocalBoundSlot = newSlot;
        }

        private readonly List<long> activeItemRateKeyScratch = new List<long>();

        private readonly List<PendingActiveItemRequest> activeItemPending =
            new List<PendingActiveItemRequest>(),
            activeItemLate = new List<PendingActiveItemRequest>(PendingActiveItemRequest.LateCapacity);
        private PendingActiveUseBatch activeItemUseInFlightBatch;

        private void InstallActiveItemHooks(Harmony harmony)
        {
            ActiveItemAnswer.prepareRoomEffect = PrepareActiveRoomEffect;
            Type hooks = typeof(EtgMultiplayerPlugin);
            foreach (Type type in new[] { typeof(TargetedAttackPlayerItem), typeof(DirectionalAttackActiveItem) })
            {
                harmony.Patch(AccessTools.Method(type, "DoEffect", new[] { typeof(PlayerController) }),
                    prefix: new HarmonyMethod(hooks, "ActiveAimArmPrefix"));
                foreach (string method in new[] { "OnPreDrop", "OnDestroy" })
                    harmony.Patch(AccessTools.Method(type, method),
                        prefix: new HarmonyMethod(hooks, "ActiveAimCancelPrefix"));
            }
            harmony.Patch(AccessTools.PropertySetter(typeof(PlayerItem), "IsCurrentlyActive"),
                postfix: new HarmonyMethod(hooks, "ActiveAimChangedPostfix"));
            harmony.Patch(AccessTools.Method(typeof(TargetedAttackPlayerItem), "UpdateReticlePosition"),
                postfix: new HarmonyMethod(hooks, "ActiveAimReticlePostfix"));
            foreach (string name in new string[] { "DelayedRoomReset", "HandleResetAndRespawn_CR" })
                harmony.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(PlayerController), name)),
                    transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EscapeWorldTranspiler"));
            InstallDrillRoomHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(TeleporterPrototypeItem), "AfterCooldownApplied"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "TeleporterCooldownPrefix"));
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "HandleTeleportToPoint"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "TeleporterMovementStarted"));
            harmony.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(PlayerController), "HandleTeleportToPoint")),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "TeleporterMovementTranspiler"));
            foreach (string method in new[] { "TelefragRandomEnemy", "TelefragRoom" })
                harmony.Patch(AccessTools.Method(typeof(TeleporterPrototypeItem), method),
                    transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "TeleporterTelefragTranspiler"));
            // Every hook below is the single world-affecting call of its family.  A method the game
            // does not have is not silently ignored: the missing hook is logged, because without it a
            // client's use would run locally instead of being submitted to the host.
            int installed = 0;
            MethodInfo strike = AccessTools.Method(typeof(TargetedAttackPlayerItem), "DoStrike",
                new Type[] { typeof(Vector2) });
            if (strike != null)
            {
                harmony.Patch(strike, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ActiveItemStrikePrefix")));
                installed++;
            }
            // Two different native shapes share the name HandleEngoopening: the targeted family's
            // circle and the directional family's line.  Both are patched, because the profile the
            // host executes is decided by the item's own capability at the host, not by the wire.
            MethodInfo circle = AccessTools.Method(typeof(TargetedAttackPlayerItem), "HandleEngoopening",
                new Type[] { typeof(Vector2), typeof(float) });
            if (circle != null)
            {
                harmony.Patch(circle, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ActiveItemGoopCirclePrefix")));
                installed++;
            }
            MethodInfo line = AccessTools.Method(typeof(DirectionalAttackActiveItem), "HandleEngoopening",
                new Type[] { typeof(Vector2), typeof(Vector2) });
            if (line != null)
            {
                harmony.Patch(line, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ActiveItemGoopLinePrefix")));
                installed++;
            }
            // Profile 4 (control/time-stop): the base class's DoEffect is where the native code walks
            // the affected set (enemies, traps, shops, breakables).  The derived RadialSlowItem.DoEffect
            // still runs its own sound and then calls this method directly (base.DoEffect), so patching
            // the declaration intercepts the use while the local audio stays native.
            MethodInfo radial = AccessTools.Method(typeof(AffectEnemiesInRadiusItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            if (radial != null)
            {
                harmony.Patch(radial, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ActiveItemRadialControlPrefix")));
                installed++;
            }
            foreach (Type slowType in new Type[] { typeof(RadialSlowItem), typeof(RadialSlowInterface),
                typeof(InstantlyDamageAllProjectile) })
                harmony.Patch(AccessTools.Method(slowType, "ProcessSlow"),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("NativeRadialSlowPostfix")));
            // Profile 5 (shield/immunity).  Unlike the profiles above this one is *additive*: the
            // owner's shield is its own native behaviour (an attached object, a pose lock and the
            // collision rule that destroys incoming projectiles on this process), and the missing part
            // is the authoritative world's knowledge of the window - the host's own projectile is what
            // has to stop at that body.
            MethodInfo shield = AccessTools.Method(typeof(ActiveShieldItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            if (shield != null)
            {
                harmony.Patch(shield, postfix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ActiveItemShieldPostfix")));
                harmony.Patch(AccessTools.Method(typeof(ActiveShieldItem), "DoActiveEffect",
                    new Type[] { typeof(PlayerController) }), postfix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ActiveItemShieldEndPostfix")));
                installed++;
            }
            // Profile 6 (heal/supply).  Also additive: the heal's own DoEffect heals its user (and, when
            // the item's own rule says so, every player in this process's GameManager.AllPlayers - which
            // never contains a networked player), so the owner's body is correct natively and what the
            // session is missing is the same rule on the other three bodies.
            MethodInfo heal = AccessTools.Method(typeof(HealPlayerItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            if (heal != null)
            {
                harmony.Patch(heal, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ActiveItemHealPrefix")));
                harmony.Patch(AccessTools.Method(typeof(HealPlayerItem), "CanBeUsed"),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "FriendshipCookieCanBeUsed"));
                harmony.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(PlayerController), "CoopResurrectInternal")),
                    transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CookieRevivalTranspiler"));
                installed++;
            }
            // Profile 7 (teleport/escape).  This one *replaces* the local call on a client: the native
            // body picks its destination with this process's own Random state and then escapes locally,
            // which is a per-process decision the session cannot reconcile - the authority has to pick
            // and validate the destination once.
            MethodInfo escape = AccessTools.Method(typeof(TeleporterPrototypeItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            if (escape != null)
            {
                harmony.Patch(escape, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ActiveItemEscapePrefix")));
                installed++;
            }
            // Profile 8 (spawn-object entity).  Like the escape this one *replaces* the local call on a
            // client: the item's own rule creates a real actor and hands it its whole lifetime, so a
            // client that runs it owns the entity inside its own world - and the client's own enemy
            // freeze then disables exactly what it created (measured on the predecessor: the press left
            // a `PortableTurret(Clone)` in the initiator's world with its controller disabled, and
            // nothing at all in the authoritative world).
            MethodInfo summon = AccessTools.Method(typeof(SpawnObjectPlayerItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            if (summon != null)
            {
                harmony.Patch(summon, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ActiveItemSummonPrefix")));
                installed++;
            }
            // Profile 11 (corpse blast).  The native body consumes this process's own corpses, so it is
            // replaced on a client exactly like the escape and the summon: the authority decides once
            // and the destroyed corpses reach every end through the removal broadcast.
            MethodInfo corpseBlast = AccessTools.Method(typeof(CorpseExplodeActiveItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            if (corpseBlast != null)
            {
                harmony.Patch(corpseBlast, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ActiveItemCorpseBlastPrefix")));
                installed++;
            }
            // Profile 9 (room object).  This one is *replacing* on a client for the same reason as the
            // escape and the summon: the item's own DoEffect creates the object and registers it as its
            // room's interactable, so the process that runs it is the process whose world owns the
            // object.  Measured on the predecessor: a client's press left a `Folding_Table_Vertical
            // (Clone)` in its own world with the authoritative world empty, and that object could not
            // even be flipped - clients never decide a flip, and the authority it would have to be
            // flipped by never had the table.
            MethodInfo roomObject = AccessTools.Method(typeof(FoldingTableItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            if (roomObject != null)
            {
                harmony.Patch(roomObject, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ActiveItemRoomObjectPrefix")));
                installed++;
            }
            // Profile 10 (escape rope).  Replacing on a client for the same reason as the escape and the
            // room object: the item's own `DoEffect` is what resolves a destination and what resets the
            // room it leaves, so the process that runs it decides both.  The item does not derive from
            // `TeleporterPrototypeItem`, so this needs a hook on its own type - measured on the
            // predecessor: a client's rope escape ran entirely inside its own world while the
            // authoritative world was never asked and the room it left kept its enemies.
            MethodInfo rope = AccessTools.Method(typeof(EscapeRopeItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            if (rope != null)
            {
                harmony.Patch(rope, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ActiveItemEscapeRopePrefix")));
                installed++;
            }
            MethodInfo playerItemUse = AccessTools.Method(typeof(PlayerItem), "Use",
                new Type[] { typeof(PlayerController), typeof(float).MakeByRefType() });
            if (playerItemUse != null)
            {
                harmony.Patch(playerItemUse,
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ActiveItemUsePrefix")),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ActiveItemUsePostfix")),
                    finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ActiveItemUseFinalizer")));
            }
            // R9.13 (the damage half of the item's own cooldown rule).  The native credit chain runs
            // inside `HealthHaver.ApplyDamage`, on whatever players *this* process has - which is the
            // host alone - so the credited amount is read where the game itself computes it (the
            // method's own parameter) and carried to the owners that live in other processes.  The
            // hook is a prefix on the native notification, so the credited damage is the game's own
            // value and nothing has to be recomputed from a health difference.
            MethodInfo damageCredit = AccessTools.Method(typeof(PlayerController), "OnAnyEnemyTookAnyDamage",
                new Type[] { typeof(float), typeof(bool), typeof(HealthHaver) });
            if (damageCredit != null)
            {
                harmony.Patch(damageCredit, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ActiveItemDamageCreditPrefix")));
                installed++;
            }

            // lane #229 (Life Orb): two read-only observations of the native modifier - the soul
            // stored / soul cleared edges that drive the footer state byte bit6 the gun drive writes
            // - and the A2a confirmed-hit delivery for this machine's own 0x21.  Nothing here changes
            // native behaviour: the postfixes only move the plugin's own footer bit, and the prefix
            // returns true on every path.  A missing native member is counted and logged, never
            // thrown (a missing hook leaves that observation absent, it does not break the item).
            int lifeOrbInstalled = 0;
            try
            {
                MethodInfo lifeOrbStored = AccessTools.Method(typeof(LifeOrbGunModifier),
                    "HandlePlayerDealtDamage",
                    new Type[] { typeof(PlayerController), typeof(float), typeof(bool), typeof(HealthHaver) });
                MethodInfo lifeOrbCleared = AccessTools.Method(typeof(LifeOrbGunModifier), "ClearSoul",
                    new Type[] { typeof(bool) });
                MethodInfo lifeOrbWorldPacket = AccessTools.Method(typeof(EtgMultiplayerPlugin),
                    "HandleWorldPacket", new Type[] { typeof(byte[]), typeof(PeerHandle) });
                if (lifeOrbStored != null)
                {
                    harmony.Patch(lifeOrbStored, postfix: new HarmonyMethod(
                        typeof(EtgMultiplayerPlugin).GetMethod("LifeOrbSoulStoredPostfix")));
                    lifeOrbInstalled++;
                }
                if (lifeOrbCleared != null)
                {
                    harmony.Patch(lifeOrbCleared, postfix: new HarmonyMethod(
                        typeof(EtgMultiplayerPlugin).GetMethod("LifeOrbSoulClearedPostfix")));
                    lifeOrbInstalled++;
                }
                if (lifeOrbWorldPacket != null)
                {
                    harmony.Patch(lifeOrbWorldPacket, prefix: new HarmonyMethod(
                        typeof(EtgMultiplayerPlugin).GetMethod("LifeOrbHitAckPrefix")));
                    lifeOrbInstalled++;
                }
                lifeOrbHooked = lifeOrbInstalled;
                LogBoth(lifeOrbInstalled == 3
                    ? "Life Orb observation hooks installed (soul stored + soul cleared + confirmed-hit ack)."
                    : "Life Orb observation hooks PARTIAL: installed=" + lifeOrbInstalled + "/3"
                        + " (soul-stored=" + (lifeOrbStored != null) + " soul-cleared="
                        + (lifeOrbCleared != null) + " confirmed-hit-ack=" + (lifeOrbWorldPacket != null)
                        + "); a missing hook leaves that observation absent.");
            }
            catch (Exception lifeOrbError)
            {
                LogBoth("Life Orb observation hooks failed: "
                    + (lifeOrbError != null ? lifeOrbError.Message : "unknown"));
            }
            LogBoth(installed == 12
                ? "Active-item profile hooks installed (DoStrike + CorpseBlast + 2x HandleEngoopening + radial control"
                    + " + shield + heal + escape + spawn-object + room-object + escape-rope"
                    + " + damage credit)."
                : "Active-item profile hooks PARTIAL: installed=" + installed + "/12 (targeted strike="
                    + (strike != null) + " corpse-blast=" + (corpseBlast != null)
                    + " goop circle=" + (circle != null) + " goop line=" + (line != null)
                    + " radial control=" + (radial != null) + " shield=" + (shield != null) + " heal="
                    + (heal != null) + " escape=" + (escape != null) + " spawn-object=" + (summon != null)
                    + " room-object=" + (roomObject != null) + " escape-rope=" + (rope != null)
                    + " damage-credit=" + (damageCredit != null)
                    + "); a missing hook leaves that part running locally.");
        }

        // -1 means "this profile is not about the reported point at all".
        private const float ActiveItemNoReachCheck = -1f;

        private void ClearActiveItemState()
        {
            activeItemUseInFlightBatch = null;
            PendingActiveUseBatch.armed.Clear();
            activeItemReservedHeal = null;
            activeItemRetryCursor = activeItemResendCursor = 0;
            activeItemFairyGrants = 0;
            activeItemResendScratch.Clear();
            activeItemPending.Clear();
            activeItemLate.Clear();
            activeItemWatermarks.Clear();
            activeItemRetiredBits.Clear();
            cheeseWheelLeases.Clear();
            // Answers do not survive the floor/session they described: a replayed answer from a
            // previous generation would name a destination that no longer exists.
            activeItemAnswers.Clear();
            activeItemAnswerOrder.Clear();
            activeItemAnswerIncarnation.Clear();
            // The initiator's own receipts describe answers of the world that just ended; they are dropped
            // with it so an ordinal of the new generation can never be confirmed by an old claim.
            activeItemAckPackets.Clear();
            activeItemAckOrder.Clear();
            // The generation moves with the world: a record that described the previous floor or session
            // can never be mistaken for one of this generation (the watermark above moves with it too).
            activeItemAnswerGeneration++;
            activeItemUseLastReplay = "none";
            activeItemUseLastUnknown = "none";
            activeItemNextAllowed.Clear();
            activeItemUseLast = "none";
            activeItemUseLastReject = "none";
            activeItemUseLastAccepted = "none";
            activeItemShieldUntil.Clear();
            activeItemLocalShields.Clear();
            activeItemShieldRemovals.Clear();
            activeItemHealAppliedKeys.Clear();
            activeItemEscapeAppliedKeys.Clear();
            pendingEscapeFrom = null;
            pendingEscapeTo = null;
            pendingTeleporterResult = TeleporterNone;
            teleporterUses.Clear();
            teleporterFlashApplied.Clear();
            pendingSummonPrefab = null;
            pendingSummonRoom = null;
            pendingRoomObjectCell = null;
            activeItemRopeAppliedKeys.Clear();
            pendingRopeFrom = null;
            pendingRopeTo = null;
            activeItemRopeRule = "none";
            // The ledger is dropped with the floor it described, and its generation moves so every
            // receiver drops its own applied total with it instead of comparing across the two.
            damageCreditGeneration++;
            if (damageCreditGeneration == 0) damageCreditGeneration = 1;
            damageCreditLedgerTotal = 0f;
            damageCreditLedgerEvents = 0;
            damageCreditSentTotal = 0f;
            damageCreditDirtySlots = 0;
            damageCreditNextSendAt = 0f;
            damageCreditSequence = 0;
            activeItemDamageCreditEvents = 0;
            activeItemDamageCreditAmount = 0f;
            activeItemDamageCreditAppliedTotal = 0f;
            damageCreditAppliedGeneration = 0;
            damageCreditAppliedTotal = 0f;
            damageCreditAppliedSequence = 0;
            damageCreditSkipLogAt = 0f;
            damageCreditSkipLogSuppressed = 0;
            // The entities themselves belong to the floor the reset is tearing down; the game destroys
            // them with it.  Only the bookkeeping is dropped, so a ledger entry can never outlive the
            // world it describes (nothing here re-creates an entity, which is also the late-join rule:
            // a joiner sees the entity only while the authority's own actor really exists).
            summonedEntities.Clear();
            activeItemSummonLive = 0;
        }

        // ---- lane #229 (Life Orb, gun 595): soul level observation and A2a confirmed-hit delivery --
        //
        // The footer state byte's bit6 (GUN_STATE_FLAGS; the table lives next to lifeOrbStateBits in
        // EtgMultiplayerWeapons.cs) is this process's own Life Orb soul level.  It is set only after
        // the native handler really stored a soul (a fatal damage context for this player's held 595
        // gun) and cleared from ClearSoul - the single native reset path (reload release, OnDisable,
        // losing/disabled gun) - so the latch equals the native truth without polling private fields
        // every frame.  It describes the owner's own process only; a teammate's level arrives in the
        // footer's state byte and is rebuilt by the gun drive.
        private int lifeOrbHooked;
        private long lifeOrbStored, lifeOrbCleared;
        private long lifeOrbConfirmDelivered, lifeOrbConfirmDedup, lifeOrbConfirmMissed;
        private int lifeOrbA2aUnavailable;
        private long lifeOrbHookLogs;
        private readonly uint[] lifeOrbAckRing = new uint[64];
        private int lifeOrbAckCursor;
        private uint lifeOrbAckEpoch = 0;
        private static MethodInfo lifeOrbDealtHandler;
        private static bool lifeOrbDealtHandlerResolved;
        private static DeliverOrbHit deliverOrbHit;
    }
}
