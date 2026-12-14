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

        private sealed class CheeseWheelLease
        {
            public uint sessionEpoch;
            public uint ordinal;
            public uint endedThrough; // One tombstone per slot, including ends that beat their starts.
            public float expiresAt;
        }

        private sealed class PendingCheeseEatRequest
        {
            public int enemyId;
            public uint txn;
            public PeerHandle source;
            public float expiresAt;
            public uint epoch;
        }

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
        // The authority's own record of the entities it created for a slot.  It is *bookkeeping*, not a
        // second lifetime: the entity's own controller deploys, fights, undeploys and destroys it (the
        // portable turret's `maxDuration` and its room-clear hook), and this ledger exists so the
        // profile's policy is real rather than implied - a floor change drops what belonged to the old
        // floor, and a late joiner sees the entity only while it is really there (nothing here
        // re-creates one).
        private sealed class SummonedEntity
        {
            public GameObject entity;
            public int slot;
            public int itemId;
            public uint ordinal;
            public string guid;
            public Vector2 at;
            public int floor;
            public float lifetime;
        }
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
        private struct DamageCreditDiagnostic
        {
            public byte stage, generation, slot;
            public uint sequence;
            public long events;
            public float total, delta;
            public bool fatal;
        }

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

        private sealed class ActiveItemAnswer
        {
            // Installed with the native item hooks. Preflight returns null on refusal and never
            // touches the world; only the admitted, once-per-ordinal call invokes the returned action.
            public static Func<EtgMultiplayerPlugin, int, PlayerItem, Vector2, Func<byte>> prepareRoomEffect;
            // The exact bytes that went on the wire (null for a recorded unknown outcome, which is
            // answered with the terminal `Indeterminate` rejection instead).
            public byte[] packet;
            public byte result;
            public byte reason;
            public int itemId;
            public byte profile;
            public bool unknown;
            // The result contract's own state: what the *request* said (so a duplicate that contradicts
            // it is recognised instead of being answered with the old result), which world generation the
            // record describes, whether the initiator confirmed it (only confirmed records may be
            // reclaimed), and when the authority may slow-resend it while it is under pressure.
            public byte flags;
            public Vector2 requestPoint;
            public Vector2 appliedPoint;
            public int generation;
            public bool confirmed;
            // Every authenticated slot that has to be able to see this result (captured when the
            // activation was admitted), which of them already confirmed it, and whether the initiator
            // itself confirmed - a result is settled only when all of them have, so a consumer whose
            // first delivery was refused (`WouldBlock`) keeps the record alive for the slow re-send.
            public readonly HashSet<int> consumers = new HashSet<int>();
            public readonly HashSet<int> acked = new HashSet<int>();
            // Who each consumer was when the result was admitted: a slot that changes hands is a different
            // process, and only that provable rebind - never a temporary gap in the peer map - retires a
            // consumer that has not confirmed yet.
            public readonly Dictionary<int, Guid> consumerIncarnations = new Dictionary<int, Guid>();
            public int ownerSlot;
            public bool ownerAcked;
            public bool escapeWorldPending;
            public bool unknownAcked;
            public float nextResendAt;
            public int resumeAtPeer;

            public struct Delivery
            {
                public int attempts, sent;
                public bool complete; // False when the next consumer must wait for another frame.
            }

            // One bounded ledger for the whole host. Key by answer object, not ordinal:
            // different owners and world generations can both have an ordinal 1.
            public sealed class ResendBudget
            {
                private readonly ActiveItemAnswer[] answers = new ActiveItemAnswer[ActiveItemResendQuota];
                private readonly int[] slots = new int[ActiveItemResendQuota];
                private int used;
                private int? updateFrame;
                private float standaloneTime = float.NaN;

                private void Reset()
                {
                    if (used != 0) Array.Clear(answers, 0, used);
                    used = 0;
                }

                public void BeginFrame()
                {
                    if (updateFrame == Time.frameCount) return;
                    updateFrame = Time.frameCount;
                    Reset();
                }

                public bool HasRoom
                {
                    get
                    {
                        // Standalone simulations have no Update. Once the frame driver
                        // is active only BeginFrame can refill, even across world resets.
                        if (!updateFrame.HasValue && standaloneTime != Time.unscaledTime)
                        {
                            standaloneTime = Time.unscaledTime;
                            Reset();
                        }
                        return used < ActiveItemResendQuota;
                    }
                }

                public enum Charge { Spent, Duplicate, Full }

                public Charge Spend(ActiveItemAnswer answer, int slot, bool ownerOnly)
                {
                    bool room = HasRoom;
                    for (int i = 0; i < used; i++)
                        if (ReferenceEquals(answers[i], answer) && slots[i] == slot) return Charge.Duplicate;
                    // Receive runs before the sweep. Leave it a turn even under continuous retries.
                    if (!room || (ownerOnly && used == ActiveItemResendQuota - 1)) return Charge.Full;
                    answers[used] = answer;
                    slots[used++] = slot;
                    return Charge.Spent;
                }
            }
        }
        // Every world/session generation has its own records: a record from the floor or session that
        // produced it can never name a destination of the current one.
        private int activeItemAnswerGeneration;
        // Keyed per (slot, item, profile): one native activation can submit two parts (a strike and
        // the goop that belongs to the same item), and a single per-slot interval rejected the second
        // part of the very same use - measured as "profile=2 item=443 ordinal=2 reason=4 [inside the
        // acceptance interval]" on a use whose strike had just been accepted.
        private readonly Dictionary<long, float> activeItemNextAllowed = new Dictionary<long, float>();

        private static long ActiveItemRateKey(int slot, int itemId, byte profile)
        {
            return ((long)slot << 40) | ((long)(uint)itemId << 8) | profile;
        }

        private void ClearActiveItemSlotReceipts(int slot)
        {
            activeItemAckPackets.Remove(slot);
            activeItemAckOrder.Remove(slot);
            for (int index = activeItemHealAppliedKeys.Count - 1; index >= 0; index--)
                if ((int)(activeItemHealAppliedKeys[index] >> 32) == slot) activeItemHealAppliedKeys.RemoveAt(index);
            for (int index = activeItemEscapeAppliedKeys.Count - 1; index >= 0; index--)
                if ((int)(activeItemEscapeAppliedKeys[index] >> 32) == slot) activeItemEscapeAppliedKeys.RemoveAt(index);
            for (int index = activeItemRopeAppliedKeys.Count - 1; index >= 0; index--)
                if ((int)(activeItemRopeAppliedKeys[index] >> 32) == slot) activeItemRopeAppliedKeys.RemoveAt(index);
            for (int index = teleporterFlashApplied.Count - 1; index >= 0; index--)
                if ((int)(teleporterFlashApplied[index] >> 32) == slot) teleporterFlashApplied.RemoveAt(index);
        }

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

        private bool IsAnyManagedActiveItem(PlayerItem item)
        {
            if (item == null) return false;
            return IsManagedActiveProfile(item, ActiveProfileRevive)
                || IsManagedActiveProfile(item, ActiveProfileDrill)
                || IsManagedActiveProfile(item, ActiveProfileStrike)
                || IsManagedActiveProfile(item, ActiveProfileGoopCircle)
                || IsManagedActiveProfile(item, ActiveProfileGoopLine)
                || IsManagedActiveProfile(item, ActiveProfileRadialControl)
                || IsManagedActiveProfile(item, PendingActiveItemRequest.RoomTarget)
                || IsManagedActiveProfile(item, ActiveProfileShield)
                || IsManagedActiveProfile(item, ActiveProfileHeal)
                || IsManagedActiveProfile(item, ActiveProfileEscape)
                || IsManagedActiveProfile(item, ActiveProfileSummon)
                || IsManagedActiveProfile(item, ActiveProfileRoomObject)
                || IsManagedActiveProfile(item, ActiveProfileCorpseBlast)
                || IsManagedActiveProfile(item, ActiveProfileEscapeRope)
                || IsManagedActiveProfile(item, ActiveProfileCheeseWheel);
        }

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

        private void ClearActiveItemNextAllowedForSlot(int slot)
        {
            if (activeItemNextAllowed.Count == 0) return;
            activeItemRateKeyScratch.Clear();
            foreach (KeyValuePair<long, float> entry in activeItemNextAllowed)
            {
                if ((int)(entry.Key >> 40) == slot)
                    activeItemRateKeyScratch.Add(entry.Key);
            }
            for (int i = 0; i < activeItemRateKeyScratch.Count; i++)
                activeItemNextAllowed.Remove(activeItemRateKeyScratch[i]);
            activeItemRateKeyScratch.Clear();
        }

        private void RetireActiveItemAnswersForRebind(int slot, Guid incarnation)
        {
            Guid bound;
            if (incarnation == Guid.Empty || (activeItemAnswerIncarnation.TryGetValue(slot, out bound) && bound != incarnation))
            {
                if (activeItemAnswerIncarnation.TryGetValue(slot, out bound))
                {
                    activeItemAnswerIncarnation.Remove(slot);
                    activeItemAnswers.Remove(bound);
                    activeItemAnswerOrder.Remove(bound);
                }
                activeItemWatermarks.Remove(slot);
                activeItemRetiredBits.Remove(slot);
                activeItemShieldUntil.Remove(slot);
                RetireCheeseWheelSlot(slot);
                ClearActiveItemSlotReceipts(slot);
                ClearActiveItemNextAllowedForSlot(slot);
                activeItemAnswerSlotRebinds++;
                LogBoth("Active-item answer cache rebound: slot " + slot
                    + " changed connection, the previous incarnation's answers and watermark are dropped");
            }
        }

        // The answer table of one connection incarnation, rebound whenever a slot changes hands.
        private Dictionary<uint, ActiveItemAnswer> ActiveItemAnswerTable(int slot, Guid incarnation)
        {
            RetireActiveItemAnswersForRebind(slot, incarnation);
            activeItemAnswerIncarnation[slot] = incarnation;
            Dictionary<uint, ActiveItemAnswer> table;
            if (!activeItemAnswers.TryGetValue(incarnation, out table))
            {
                table = new Dictionary<uint, ActiveItemAnswer>();
                activeItemAnswers[incarnation] = table;
            }
            return table;
        }

        // The admission decision happens *before* anything is resolved or executed: a full record refuses
        // the new activation (with a `Deferred` answer, so nothing is claimed and nothing is lost) instead
        // of executing an effect whose result it could not then stand behind.  Only records the initiator
        // confirmed may be reclaimed - an unconfirmed result never disappears to make room.
        private bool EnsureActiveItemAnswerRoom(Guid incarnation, Dictionary<uint, ActiveItemAnswer> table)
        {
            if (table.Count < ActiveItemAnswerCapacityPerSlot) return true;
            // Only a result some consumer has actually confirmed may be reclaimed.  The oldest ordinal is
            // the oldest result: ordinals only ever grow for one connection, and a slot that changed
            // hands starts a table of its own, so the smallest ordinal present is the right victim.
            uint victim = 0;
            bool found = false;
            foreach (KeyValuePair<uint, ActiveItemAnswer> pair in table)
            {
                if (!pair.Value.confirmed || pair.Value.escapeWorldPending) continue;
                if (found && pair.Key >= victim) continue;
                victim = pair.Key;
                found = true;
            }
            if (!found) return false;
            table.Remove(victim);
            PruneActiveItemAnswerOrder(incarnation, table);
            activeItemAnswerEvicted++;
            LogBoth("Active-item answer record reclaimed: ordinal " + victim
                + " was confirmed by its initiator");
            return true;
        }

        // A confirmed victim need not be at the head: keep unresolved older ordinals in order.
        private void PruneActiveItemAnswerOrder(Guid incarnation, Dictionary<uint, ActiveItemAnswer> table)
        {
            Queue<uint> order;
            if (!activeItemAnswerOrder.TryGetValue(incarnation, out order)) return;
            for (int left = order.Count; left > 0; left--)
            {
                uint ordinal = order.Dequeue();
                if (table.ContainsKey(ordinal)) order.Enqueue(ordinal);
            }
        }

        // One fair sweep for the entire host, never one quota per owner or per incoming request.
        // Keep stable positions even when some answers are not due. A partial fan-out resumes
        // before the next answer, so the last recipient cannot starve at low frame rates.
        private void ResendUnconfirmedActiveItemAnswers(float now)
        {
            activeItemResendScratch.Clear();
            foreach (Dictionary<uint, ActiveItemAnswer> table in activeItemAnswers.Values)
                foreach (KeyValuePair<uint, ActiveItemAnswer> pair in table)
                    activeItemResendScratch.Add(pair);
            for (int left = activeItemResendScratch.Count; left > 0 && activeItemResendsLeft.HasRoom; left--)
            {
                if (activeItemResendCursor >= activeItemResendScratch.Count) activeItemResendCursor = 0;
                KeyValuePair<uint, ActiveItemAnswer> pair = activeItemResendScratch[activeItemResendCursor];
                ActiveItemAnswer entry = pair.Value;
                if (!entry.confirmed && entry.packet != null && now >= entry.nextResendAt)
                {
                    ActiveItemAnswer.Delivery delivery = SendActiveItemAnswerToConsumers(entry, pair.Key, true);
                    if (delivery.sent != 0)
                    {
                        activeItemAnswerResends += delivery.sent;
                        if (verboseLogs) LogBoth("Active-item unconfirmed answer re-sent: ordinal " + pair.Key);
                    }
                    if (!delivery.complete) break;
                    entry.nextResendAt = now + ActiveItemAnswerResendInterval;
                }
                activeItemResendCursor++;
            }
            activeItemResendScratch.Clear();
        }

        private bool TryPeerBySlot(int slot, out Peer peer)
        {
            peer = null;
            if (slot <= 0) return false;
            foreach (KeyValuePair<PeerHandle, Peer> pair in peers)
            {
                if (pair.Value != null && pair.Value.assignedSlot == slot) { peer = pair.Value; return true; }
            }
            return false;
        }

        // One recorded outcome is delivered to every consumer that has not confirmed it yet.  A per-peer
        // send is what makes a refused delivery recoverable: the refusal is counted, the record stays
        // alive, and the slow re-send comes back to exactly the consumers that are still missing it.
        private ActiveItemAnswer.Delivery SendActiveItemAnswerToConsumers(ActiveItemAnswer entry, uint ordinal,
            bool retry = false, bool ownerOnly = false)
        {
            ActiveItemAnswer.Delivery delivery = new ActiveItemAnswer.Delivery();
            int resume = retry && !ownerOnly ? entry.resumeAtPeer : 0;
            int index = 0;
            foreach (KeyValuePair<PeerHandle, Peer> pair in peers)
            {
                if (index++ < resume) continue;
                Peer peer = pair.Value;
                if (peer == null || peer.assignedSlot <= 0) continue;
                if (!entry.consumers.Contains(peer.assignedSlot)) continue;
                if (entry.acked.Contains(peer.assignedSlot)) continue;
                // Delivery is bound to the identity that was recorded as this seat's consumer: a slot that
                // now runs a different process must not receive the previous process's result at all.
                Guid boundConsumer;
                if (entry.consumerIncarnations.TryGetValue(peer.assignedSlot, out boundConsumer)
                    && peer.incarnationId != boundConsumer)
                {
                    activeItemAnswerStaleIdentity++;
                    if (!retry) LogBoth("Active-item answer for ordinal " + ordinal + " is not delivered to slot "
                        + peer.assignedSlot + ": a different process holds that seat now");
                    continue;
                }
                // A direct duplicate is answered only to its owner. Other consumers recover on tick.
                if ((entry.unknown || ownerOnly) && peer.assignedSlot != entry.ownerSlot) continue;
                if (retry)
                {
                    // Charge before transport, including WouldBlock. A direct replay must
                    // not suppress other consumers when the scheduled sweep reaches it.
                    ActiveItemAnswer.ResendBudget.Charge charge = activeItemResendsLeft.Spend(entry, peer.assignedSlot, ownerOnly);
                    if (charge == ActiveItemAnswer.ResendBudget.Charge.Duplicate) continue;
                    if (charge == ActiveItemAnswer.ResendBudget.Charge.Full)
                    {
                        if (!ownerOnly) entry.resumeAtPeer = index - 1;
                        return delivery;
                    }
                }
                delivery.attempts++;
                SendResult sent = TrySendWorldPacketToPeer(entry.packet, pair.Key);
                if (sent == SendResult.Sent || sent == SendResult.BufferConsumed)
                {
                    delivery.sent++;
                    continue;
                }
                activeItemAnswerWouldBlock++;
                if (!retry || verboseLogs) LogBoth("Active-item answer for ordinal " + ordinal + " was refused by the transport for slot "
                    + peer.assignedSlot + " (" + sent + "); the record is kept and re-sent");
            }
            if (!ownerOnly) entry.resumeAtPeer = 0;
            delivery.complete = true;
            if (ownerOnly && delivery.sent != 0)
            {
                if (entry.unknown)
                {
                    activeItemUseUnprovenReplay++;
                    activeItemUseIndeterminate++;
                    activeItemUseLastReplay = "indeterminate ordinal=" + ordinal + " slot=" + entry.ownerSlot;
                    LogBoth("Active-item retransmission of ordinal " + ordinal + " on slot "
                        + entry.ownerSlot + " is answered as indeterminate");
                }
                else
                {
                    activeItemUseDuplicates++;
                    activeItemUseReplays++;
                    activeItemUseLastReplay = "ordinal=" + ordinal + " slot=" + entry.ownerSlot
                        + " result=" + entry.result + " reason=" + entry.reason
                        + " item=" + entry.itemId + " profile=" + entry.profile;
                    LogBoth("Active-item retransmission replayed from the recorded answer: "
                        + activeItemUseLastReplay);
                }
            }
            return delivery;
        }

        // A profile whose meaning includes a local half on processes other than the initiator.  The
        // strike's presentation is the reason this is not just the heal: `HandleActiveItemUsed` builds the
        // explosion effect on *every* receiver, so a filtered delivery that only reached the initiator
        // would drop a player-visible effect that used to arrive by broadcast.
        private static bool ActiveProfileHasSharedHalf(byte profile)
        {
            return profile == ActiveProfileHeal || profile == ActiveProfileStrike;
        }

        // Read-only view of the real session roster (`participants`, keyed by participant identity): an
        // explicit `ReleaseDepartedSeat` removes the entry, while a peer that merely times out keeps its
        // seat until the session ends.  This is what tells "temporarily disconnected" apart from
        // "departed", instead of treating every missing peer as gone.
        private bool ParticipantStillHoldsSlot(int slot)
        {
            foreach (KeyValuePair<Guid, Peer> pair in participants)
            {
                Peer seat = pair.Value;
                if (seat != null && seat.assignedSlot == slot) return true;
            }
            return false;
        }

        // A result is settled once every consumer that still exists has confirmed it: the initiator's own
        // receipt is not enough while another authenticated process still has to apply the shared half.
        // A consumer is retired only when its slot is provably a different process now (its connection
        // incarnation changed); a consumer that is merely missing from the peer map for the moment keeps
        // its requirement, so a temporary disconnect is recovered instead of silently releasing the
        // result.  Unknown outcomes have no shared half, so the initiator's terminal receipt releases them.
        private bool IsActiveItemAnswerSettled(ActiveItemAnswer entry)
        {
            if (entry.unknown) return entry.unknownAcked;
            if (!entry.ownerAcked) return false;
            foreach (int slot in entry.consumers)
            {
                if (entry.acked.Contains(slot)) continue;
                Peer peer;
                Guid bound;
                bool boundIdentity = entry.consumerIncarnations.TryGetValue(slot, out bound);
                if (TryPeerBySlot(slot, out peer))
                {
                    // A slot that provably runs a different process now does not inherit the old effect.
                    if (boundIdentity && peer.incarnationId != bound) continue;
                    return false;
                }
                // No live connection for that seat: still a participant (a timed-out peer keeps its seat)
                // means the result has to stay open for it; only a released seat retires the consumer.
                if (ParticipantStillHoldsSlot(slot)) return false;
            }
            return true;
        }

        // Record the outcome of one activation.  The first recorded outcome of an ordinal is the truth
        // and is never replaced: a later packet that reuses the ordinal cannot rewrite what was
        // answered.  `unknown` records an outcome the authority cannot stand behind (its effect threw
        // after possibly doing part of its work): it is remembered so a retransmission is not executed
        // a second time, and it is answered with the terminal `Indeterminate` rejection, never with a
        // claim the authority cannot support.
        private void RememberActiveItemAnswer(int slot, Guid incarnation, int itemId, uint ordinal,
            byte profile, byte flags, Vector2 requestPoint, Vector2 answerPoint, byte result, byte reason,
            bool unknown, byte detail = 0)
        {
            Dictionary<uint, ActiveItemAnswer> table = ActiveItemAnswerTable(slot, incarnation);
            if (table.ContainsKey(ordinal) || table.Count >= ActiveItemAnswerCapacityPerSlot) return;
            ActiveItemAnswer answer = new ActiveItemAnswer();
            answer.nextResendAt = Time.unscaledTime + ActiveItemAnswerResendInterval;
            answer.unknown = unknown;
            answer.result = result;
            answer.reason = reason;
            answer.itemId = itemId;
            answer.profile = profile;
            answer.flags = flags;
            answer.requestPoint = requestPoint;
            answer.appliedPoint = answerPoint;
            answer.ownerSlot = slot;
            answer.generation = activeItemAnswerGeneration;
            // An unknown outcome is recorded with the terminal `Indeterminate` bytes, so a retransmission
            // replays exactly what was sent the first time instead of a claim the authority cannot back.
            answer.packet = BuildActiveItemUsedPacket(slot, itemId, ordinal, profile, answerPoint,
                unknown ? ActiveItemResultRejected : result,
                unknown ? ActiveItemReasonIndeterminate : reason);
            if (answer.packet == null) return;
            if (profile == ActiveProfileGoopLine || profile == ActiveProfileRadialControl)
                answer.packet[27] = detail;
            // Late receipts are reconstructed from the result. Even terminal unknowns
            // need the original flags (including corpse synergies) to match the record.
            answer.packet[ActiveItemRequestFlagsOffset] = flags;
            if (!unknown && result == ActiveItemResultExecuted)
            {
                if (profile == ActiveProfileEscape)
                {
                    answer.packet[27] = pendingTeleporterResult;
                    answer.escapeWorldPending = (pendingTeleporterResult & TeleporterDestinationMask) == TeleporterRoom;
                }
            }
            // Every authenticated process that has to apply the shared half of this result.  A profile
            // that reaches other processes has a local half on *every* process: the heal applies to each
            // body (6), and the strike's explosion presentation is built locally by every receiver (1).
            // For the profiles whose effect is replicated as world state instead (8/9) or that only move
            // their own initiator (7/10) the initiator's receipt is the whole contract, and a consumer
            // that will never apply anything must not keep a record alive.
            foreach (KeyValuePair<PeerHandle, Peer> pair in peers)
            {
                Peer peer = pair.Value;
                if (peer == null || peer.assignedSlot <= 0) continue;
                if (peer.assignedSlot != slot
                    && (unknown || result != ActiveItemResultExecuted || !ActiveProfileHasSharedHalf(profile))) continue;
                answer.consumers.Add(peer.assignedSlot);
                answer.consumerIncarnations[peer.assignedSlot] = peer.incarnationId;
            }
            // The initiator is always a consumer, even if the peer map has no live entry for it right now.
            answer.consumers.Add(slot);
            if (slot == 0 && profile == ActiveProfileHeal)
            {
                answer.ownerAcked = true;
                answer.acked.Add(slot);
            }
            table[ordinal] = answer;
            // A definite rejection is terminal even after its confirmed answer is reclaimed.
            // Keep the rejection retired without treating unseen lower ordinals as executed.
            if (!unknown && result == ActiveItemResultRejected
                && reason >= ActiveItemReasonUnknownItem && reason <= ActiveItemReasonProfile)
                MarkActiveItemRetired(slot, ordinal);
            Queue<uint> order;
            if (!activeItemAnswerOrder.TryGetValue(incarnation, out order))
            {
                order = new Queue<uint>(ActiveItemAnswerCapacityPerSlot);
                activeItemAnswerOrder[incarnation] = order;
            }
            order.Enqueue(ordinal);
        }

        // Answer an activation: record the exact bytes first, then hand them to the tracked consumers.
        private void AnswerActiveItemUse(int slot, Guid incarnation, int itemId, uint ordinal, byte profile,
            byte flags, Vector2 requestPoint, Vector2 applied, byte result, byte reason)
        {
            AnswerActiveItemUse(slot, incarnation, itemId, ordinal, profile, flags, requestPoint, 0,
                applied, result, reason);
        }

        private void AnswerActiveItemUse(int slot, Guid incarnation, int itemId, uint ordinal, byte profile,
            byte flags, Vector2 requestPoint, byte detail, Vector2 applied, byte result, byte reason)
        {
            RememberActiveItemAnswer(slot, incarnation, itemId, ordinal, profile, flags, requestPoint,
                applied, result, reason, false, detail);
            Dictionary<uint, ActiveItemAnswer> table = ActiveItemAnswerTable(slot, incarnation);
            ActiveItemAnswer entry;
            if (table.TryGetValue(ordinal, out entry)) SendActiveItemAnswerToConsumers(entry, ordinal);
        }

        // The two answers that carry no outcome at all: `Deferred` (not admitted yet - keep the pending)
        // and `Indeterminate` (the authority cannot stand behind what happened - terminal, no refund, no
        // replay).  Neither is ever recorded as a result, and neither claims the world changed.
        private void AnswerActiveItemDeferred(Peer connection, int itemId, uint ordinal, byte profile,
            Vector2 requestPoint)
        {
            SendActiveItemUsed(connection, itemId, ordinal, profile, requestPoint,
                ActiveItemResultRejected, ActiveItemReasonDeferred);
        }

        private void AnswerActiveItemIndeterminate(Peer connection, int itemId, uint ordinal, byte profile,
            Vector2 requestPoint)
        {
            SendActiveItemUsed(connection, itemId, ordinal, profile, requestPoint,
                ActiveItemResultRejected, ActiveItemReasonIndeterminate);
        }

        private sealed class PendingActiveItemRequest
        {
            public const byte RoomTarget = 15; // unknown to earlier hosts: ordinary profile refusal
            public byte lineAimLow;
            public Action<PlayerItem, byte> onExecuted;

            // Keep the legacy world start at 16..23. Bit 6 marks a 14-bit turn in the six
            // profile-local flag bits and reserved byte 27. Bit 7 remains receipt-only.
            public static bool EncodeLineAim(Vector2 aim, out byte flags, out byte low)
            {
                flags = low = 0;
                if (!IsFinite(aim.x) || !IsFinite(aim.y) || aim.sqrMagnitude < 0.0001f) return false;
                int turn = (int)Math.Round(Math.Atan2(aim.y, aim.x) * (8192.0 / Math.PI)) & 16383;
                flags = (byte)(0x40 | (turn >> 8));
                low = (byte)(turn & 255);
                return true;
            }

            public static bool ResolveLineAim(byte flags, byte low, Vector2 start, Vector2 origin,
                out Vector2 aim)
            {
                if ((flags & 0x40) != 0)
                {
                    double angle = (((flags & 63) << 8) | low) * (Math.PI / 8192.0);
                    aim = new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle));
                    return true;
                }
                // Old clients sent only a start point. Never take this path for marked requests.
                aim = start - origin;
                float length = aim.magnitude;
                if (flags != 0 || low != 0 || !IsFinite(length) || length < 0.01f) return false;
                aim = aim / length;
                return true;
            }

            public int itemId;
            public uint ordinal;
            public byte profile;
            public Vector2 point;
            // Profile 11: the initiator's own two synergy answers (see `ActiveItemRequestFlagsOffset`).
            public byte flags;
            public int attempts;
            public float nextAttemptAt;
            public float retryInterval = ActiveItemRetryInterval;
            public float deadline;
            public bool waitingForOrdinal;
            public bool releasedFromQueue;
            public bool overtaken;
            public float retireUnprovenAt;
            // One retirement window of settlement-only snapshots. Never retried or used
            // to block a new activation. Move the cooldown out of the live movement map.
            public const int LateCapacity = 64;
            public TeleporterUse lateEscape;
            // Lease-end controls reuse an existing ordinal and never advance retirement.
            public bool IsActivation
            {
                get
                {
                    return !(profile == ActiveProfileShield && flags == ActiveItemRequestFlagsShieldEnded)
                        && !(profile == ActiveProfileCheeseWheel && flags == ActiveItemRequestFlagsCheeseEnded);
                }
            }
            // Set when the authority answered that it had not admitted the activation yet.  A deferral is
            // backpressure, not an outcome: the item was already consumed natively on this machine, so the
            // request keeps retrying until a real outcome (or the session ends) instead of expiring with
            // its visible effect lost.
            public bool deferred;
            public int lastDeferredAttempt = -1;
            public bool replacedLocalEffect;
            public PendingActiveUseBatch useBatch;
        }

        private sealed class PendingActiveUseBatch
        {
            // Use the actual item, never its pickup ID. Removed on confirmation, cancellation,
            // drop/destruction or world/binding reset. No armed batch is itself a pending request.
            public static readonly Dictionary<PlayerItem, PendingActiveUseBatch> armed =
                new Dictionary<PlayerItem, PendingActiveUseBatch>();

            public static PendingActiveUseBatch Capture(PlayerItem item)
            {
                return new PendingActiveUseBatch {
                    itemRef = item, itemId = item.PickupObjectId, preUses = item.numberOfUses,
                    preRoomCooldown = item.CurrentRoomCooldown, preTimeCooldown = item.CurrentTimeCooldown,
                    preDamageCooldown = item.CurrentDamageCooldown
                };
            }

            public static PendingActiveUseBatch Begin(PlayerItem item)
            {
                PendingActiveUseBatch batch;
                if (!armed.TryGetValue(item, out batch)) return Capture(item);
                armed.Remove(item);
                return batch;
            }

            // Only a new submission, not a failed CanBeUsed check, supersedes an
            // earlier spend. Parts of the same native use share one rollback decision.
            public static void Supersede(List<PendingActiveItemRequest> requests, PlayerItem item,
                PendingActiveUseBatch current)
            {
                foreach (PendingActiveItemRequest request in requests)
                {
                    PendingActiveUseBatch prior = request.useBatch;
                    if (prior != null && prior != current && ReferenceEquals(prior.itemRef, item))
                        prior.superseded = true;
                }
            }

            // Indeterminate is terminal but is not evidence of non-execution.
            public bool Settle(bool definitelyRejected)
            {
                if (remainingPending <= 0) return false;
                if (!definitelyRejected) anyExecuted = true;
                remainingPending--;
                if (remainingPending != 0 || anyExecuted || rolledBack || superseded) return false;
                rolledBack = true;
                return true;
            }

            public PlayerItem itemRef;
            public int itemId;
            public int preUses;
            public int preRoomCooldown;
            public float preTimeCooldown;
            public float preDamageCooldown;
            public bool destroyedByThisUse;
            public int remainingPending;
            public bool anyExecuted;
            public bool rolledBack;
            public bool superseded;
        }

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

        // A managed strike on a client never runs its own explosion: it is submitted to the host,
        // which is the only process allowed to change the world (and the only one whose answer
        // every peer's world is derived from).  The parameter name has to match the game's own
        // (currentTarget): Harmony injects by name, and a mismatch fails the whole patch - measured
        // as the client's blast running locally instead of being submitted.
        public static bool ActiveItemStrikePrefix(TargetedAttackPlayerItem __instance, Vector2 currentTarget)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController owner = plugin == null ? null : plugin.LocalOwnerForActiveItem(__instance);
            if (owner == null) return true;
            if (!plugin.IsManagedActiveProfile(__instance, ActiveProfileStrike)) return true;
            plugin.SubmitActiveProfile(__instance, ActiveProfileStrike, currentTarget);
            return false;
        }

        // Profile 2: the targeted family's goop circle (worldCenter, radius).  The radius is not sent;
        // the host reads it from its own copy of the item.
        public static bool ActiveItemGoopCirclePrefix(TargetedAttackPlayerItem __instance, Vector2 startPoint)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController owner = plugin == null ? null : plugin.LocalOwnerForActiveItem(__instance);
            if (owner == null) return true;
            if (!plugin.IsManagedActiveProfile(__instance, ActiveProfileGoopCircle)) return true;
            plugin.SubmitActiveProfile(__instance, ActiveProfileGoopCircle, startPoint);
            return false;
        }

        private static void ActiveAimArmPrefix(PlayerItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __0 == null || plugin.LocalOwnerForActiveItem(__instance) != __0
                || !plugin.IsAnyManagedActiveItem(__instance)) return;
            PendingActiveUseBatch.armed[__instance] = PendingActiveUseBatch.Capture(__instance);
        }

        private static void ActiveAimCancelPrefix(PlayerItem __instance)
        {
            PendingActiveUseBatch.armed.Remove(__instance);
        }

        private static void ActiveAimChangedPostfix(PlayerItem __instance, bool __0)
        {
            if (!__0 && PendingActiveUseBatch.armed.Count != 0)
                PendingActiveUseBatch.armed.Remove(__instance);
        }

        // Native controller movement already respects maxDistance. Clamp the actual sprite centre
        // for mice as well, leaving the host's +1 unit tolerance for pose delivery latency only.
        private static void ActiveAimReticlePostfix(TargetedAttackPlayerItem __instance,
            PlayerController ___m_currentUser, tk2dBaseSprite ___m_extantReticleQuad)
        {
            if (___m_currentUser == null || ___m_extantReticleQuad == null
                || !PendingActiveUseBatch.armed.ContainsKey(__instance)) return;
            Vector2 delta = ___m_extantReticleQuad.WorldCenter - ___m_currentUser.CenterPosition;
            float distance = delta.magnitude;
            if (distance > __instance.maxDistance && distance > 0f)
                ___m_extantReticleQuad.transform.position += (Vector3)(delta * (__instance.maxDistance / distance - 1f));
        }

        // Preserve the native start for older receivers and carry the aim independently of movement.
        public static bool ActiveItemGoopLinePrefix(DirectionalAttackActiveItem __instance, Vector2 startPoint,
            Vector2 direction)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController owner = plugin == null ? null : plugin.LocalOwnerForActiveItem(__instance);
            if (owner == null) return true;
            if (!plugin.IsManagedActiveProfile(__instance, ActiveProfileGoopLine)) return true;
            byte flags, low;
            if (PendingActiveItemRequest.EncodeLineAim(direction, out flags, out low))
                plugin.SubmitActiveProfile(__instance, ActiveProfileGoopLine, startPoint, true, flags, low);
            return false;
        }

        // Profile 4: the radial control family (time stop / slow).  The reported point is the native
        // centre - the user's own position - so the host's selection needs nothing else from the wire.
        public static bool ActiveItemRadialControlPrefix(AffectEnemiesInRadiusItem __instance,
            PlayerController user)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController owner = plugin == null ? null : plugin.LocalOwnerForActiveItem(__instance);
            if (owner == null) return true;
            if (!plugin.IsManagedActiveProfile(__instance, ActiveProfileRadialControl)) return true;
            plugin.SubmitActiveProfile(__instance, ActiveProfileRadialControl, owner.CenterPosition,
                true, 0, 0, StartRadialOwnerClock);
            return false;
        }

        // Profile 5: the shield.  The report is additive - the owner keeps its native shield (its own
        // object, pose lock and local collision rule), and the host learns the window so its own
        // projectiles stop at that body instead of passing through a player the host has no collider for.
        public static void ActiveItemShieldPostfix(ActiveShieldItem __instance, PlayerController user)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController owner = plugin == null ? null : plugin.LocalOwnerForActiveItem(__instance);
            if (owner == null || !__instance.IsCurrentlyActive
                || !plugin.IsManagedActiveProfile(__instance, ActiveProfileShield)) return;
            uint ordinal = plugin.SubmitActiveProfile(__instance, ActiveProfileShield, owner.CenterPosition, false);
            if (ordinal != 0) plugin.activeItemLocalShields[__instance] = ordinal;
        }

        // Reserve before PlayerItem.Use can spend a charge. Only this synchronous use may
        // take the host slot until its heal runs or the finalizer releases the reservation.
        private bool HostHealHasRoom(HealPlayerItem heal, Guid incarnation)
        {
            return activeItemUseOrdinal < uint.MaxValue && ActiveItemWireId(heal.PickupObjectId) >= 0
                && EnsureActiveItemAnswerRoom(incarnation, ActiveItemAnswerTable(0, incarnation));
        }

        // Profile 6: the owner heals natively, each other process applies the shared result once.
        public static bool ActiveItemHealPrefix(HealPlayerItem __instance, PlayerController user)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && __instance.PickupObjectId == 412
                && user == GameManager.Instance.PrimaryPlayer)
            {
                if (plugin.IsClient) plugin.SubmitActiveProfile(__instance, ActiveProfileRevive, user.CenterPosition);
                else plugin.ExecuteCookieRevival(user.CenterPosition, 0);
                return false;
            }
            if (plugin != null && plugin.sessionStarted && plugin.hosting && !plugin.IsClient
                && user == GameManager.Instance.PrimaryPlayer
                && plugin.IsManagedActiveProfile(__instance, ActiveProfileHeal))
            {
                Guid incarnation = plugin.EnsureLocalIncarnation();
                if ((plugin.activeItemReservedHeal != null && !ReferenceEquals(plugin.activeItemReservedHeal, __instance))
                    || !plugin.HostHealHasRoom(__instance, incarnation)) return false;
                plugin.activeItemReservedHeal = null;
                plugin.AnswerActiveItemUse(0, incarnation, __instance.PickupObjectId,
                    ++plugin.activeItemUseOrdinal, ActiveProfileHeal, 0, user.CenterPosition,
                    user.CenterPosition, ActiveItemResultExecuted, ActiveItemReasonNone);
            }
            PlayerController owner = plugin == null ? null : plugin.LocalOwnerForActiveItem(__instance);
            if (owner != null && owner == user && plugin.IsManagedActiveProfile(__instance, ActiveProfileHeal))
            {
                uint ordinal = plugin.SubmitActiveProfile(__instance, ActiveProfileHeal, owner.CenterPosition,
                    false);
                // This process's own body is healed by the native code that runs right after this
                // prefix, so the activation is already applied here - the host's answer must not heal
                // this body a second time.
                if (ordinal != 0) plugin.MarkActiveItemHealApplied(plugin.mySlot, ordinal);
            }
            return true;
        }

        // Profile 7: the escape/teleport press.  Unlike the additive profiles this one suppresses the
        // native call: the destination is drawn from this process's own Random state and applied to this
        // process's own world (including the escape's room reset), so a client that runs it decides for
        // the whole session.  The submission carries the item and the initiator's position; the host
        // picks the destination from its own dungeon state and answers with it, and only then does this
        // process move its own body there.
        public static bool ActiveItemEscapePrefix(TeleporterPrototypeItem __instance, PlayerController user)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController owner = plugin == null ? null : plugin.LocalOwnerForActiveItem(__instance);
            if (owner == null || owner != user) return true;
            if (!plugin.IsManagedActiveProfile(__instance, ActiveProfileEscape)) return true;
            byte flags = 0;
            if (user.HasActiveBonusSynergy(CustomSynergyType.DOUBLE_TELEPORTERS)) flags |= TeleporterSynergy;
            if (user.IsInCombat) flags |= TeleporterInCombat;
            uint ordinal = plugin.SubmitActiveProfile(__instance, ActiveProfileEscape, owner.CenterPosition, true, flags);
            plugin.teleporterUses[ordinal] = new TeleporterUse { Item = __instance };
            AkSoundEngine.PostEvent("Play_OBJ_teleport_depart_01", __instance.gameObject);
            return false;
        }

        // Profile 8: the spawn-object entity press.  Unlike the additive profiles this one suppresses
        // the native call: the item's own `DoEffect` creates the actor *and* sets that actor's owner
        // (`PortableTurretController.sourcePlayer = LastOwner`), so the process that runs it is the
        // process the entity belongs to.  A client that runs it therefore owns a real entity inside its
        // own world - and the client-side enemy freeze then disables it (measured: `PortableTurret`,
        // controller disabled, no authoritative counterpart anywhere).  The submission carries the item
        // and the initiator's position; the authority creates the entity from its own copy of the item's
        // own prefab fields at its own view of that body, and the entity then arrives at every peer
        // through the same actor replication every enemy uses.
        public static bool ActiveItemSummonPrefix(SpawnObjectPlayerItem __instance, PlayerController user)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController owner = plugin == null ? null : plugin.LocalOwnerForActiveItem(__instance);
            if (owner == null || owner != user) return true;
            if (!plugin.IsManagedActiveProfile(__instance, ActiveProfileSummon)) return true;
            plugin.SubmitActiveProfile(__instance, ActiveProfileSummon, owner.CenterPosition);
            return false;
        }

        // Profile 11 (corpse blast).  *Replacing* on a client, like the escape and the summon: the
        // native body walks **this process's** registry and destroys what it finds there, so a client
        // that runs it eats only its own copies (measured: the corpse vanished on the initiator and
        // nowhere else, §11.73).  One rule of the item is still evaluated locally because it is a
        // local fact with a native consequence - "no corpse in the room means the item is not spent"
        // (the native body calls `ClearCooldowns()` in that case), so an empty room keeps the native
        // path and nothing is submitted.
        public static bool ActiveItemCorpseBlastPrefix(CorpseExplodeActiveItem __instance, PlayerController user)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController owner = plugin == null ? null : plugin.LocalOwnerForActiveItem(__instance);
            if (owner == null || owner != user) return true;
            if (!plugin.IsManagedActiveProfile(__instance, ActiveProfileCorpseBlast)) return true;
            if (!plugin.AnyCorpseInUserRoom(user)) return true;
            // 原生的两个协同分支（`CorpseExplodeActiveItem.cs:62,71`）问的是 `user`——按道具的这个
            // 真实玩家。它的背包只有本进程有，所以判据在这里求值、结论随请求走（见
            // `ActiveItemRequestFlagsOffset`）。这是"发起者对自己背包的陈述"，与"我按下了这件道具"
            // 同一类信任；权威端仍然自己校验道具、房间与距离，玩法那一半也仍然只在权威端跑。
            byte flags = 0;
            try
            {
                if (user.HasActiveBonusSynergy(CustomSynergyType.CORPSE_EXPLOSHOOT))
                    flags |= CorpseBlastRequestShoot;
                if (user.HasActiveBonusSynergy(CustomSynergyType.CRISIS_ROCK))
                    flags |= CorpseBlastRequestShield;
            }
            catch (Exception error) { plugin.LogBoth("Corpse blast synergy check failed: " + error.Message); }
            if (flags != 0)
                plugin.LogBoth("Corpse blast synergies on the initiator: shoot="
                    + ((flags & CorpseBlastRequestShoot) != 0 ? 1 : 0) + " shield="
                    + ((flags & CorpseBlastRequestShield) != 0 ? 1 : 0));
            plugin.SubmitActiveProfile(__instance, ActiveProfileCorpseBlast, owner.CenterPosition, true, flags);
            return false;
        }

        // Profile 9: the room-object press (the folding table item).  Replacing, like the escape and the
        // summon.  The report carries the item's own placement point - the point the native code itself
        // computes - so the authority can resolve the same cell from its own dungeon and its own view of
        // the initiator's body; the object is created there and enters the environment contract.
        public static bool ActiveItemRoomObjectPrefix(FoldingTableItem __instance, PlayerController user)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController owner = plugin == null ? null : plugin.LocalOwnerForActiveItem(__instance);
            if (owner == null || owner != user) return true;
            if (!plugin.IsManagedActiveProfile(__instance, ActiveProfileRoomObject)) return true;
            plugin.SubmitActiveProfile(__instance, ActiveProfileRoomObject,
                plugin.RoomObjectPlacementPoint(owner));
            return false;
        }

        // The item's own placement rule, evaluated on the process that owns the aim: the native code
        // uses `user.CenterPosition + (user.unadjustedAimPoint.XY() - user.CenterPosition).normalized`
        // and then asks that room for the nearest available cell.  Only the direction matters there (the
        // native code normalizes it), so this is the same point the native call would use, and the
        // authority re-derives the cell from it with its own room.
        private Vector2 RoomObjectPlacementPoint(PlayerController user)
        {
            Vector2 centre = user.CenterPosition;
            Vector2 direction = user.unadjustedAimPoint.XY() - centre;
            if (direction.sqrMagnitude < 0.0001f) return centre;
            return centre + direction.normalized;
        }

        // Profile 10: the escape rope.  Replacing on a client, like the teleporter: the item's own
        // `DoEffect` resolves the destination from this process's own floor and then resets the room it
        // leaves, so the process that runs it decides both for the session.  The submission carries the
        // item and the initiator's position; the authority resolves the destination with the item's own
        // rule against its own floor and answers with the room's own base position, and only then does
        // this process move its own body.
        public static bool ActiveItemEscapeRopePrefix(EscapeRopeItem __instance, PlayerController user)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController owner = plugin == null ? null : plugin.LocalOwnerForActiveItem(__instance);
            if (owner == null || owner != user) return true;
            if (!plugin.IsManagedActiveProfile(__instance, ActiveProfileEscapeRope)) return true;
            // A rider's press runs the item's own *cart* half first
            // (`currentMineCart.EvacuateSpecificPlayer(user, usePitfallLogic: true)`).  That half stays a
            // local act here - the cart a rider sits in is occupied only in that rider's own world, so
            // this process is the only one that can run it.  It runs here, in the item's own order (a room
            // that completely prevents leaving returns before the cart half, exactly as the item's own
            // `DoEffect` does), and the escape half below stays the authority's business.
            //
            // D27（矿车契约，`src/EtgMultiplayerMineCart.cs`）：矿车本身**已经**有契约了 ——
            // 容量 4、驾驶者唯一（最早上车者）、host 持有 `cartKey -> 乘员表 + 驾驶位`、乘员由 mod 钉住。
            // 所以这次 `EvacuateSpecificPlayer` 不再是"mod 看不见的一次本地动作"：本进程本来就是这辆车的
            // 权威端（每端只有自己的本地玩家会上原生车），它的驾驶者层下一拍就会发现原生车没了，
            // 把"我下车了"上报给 host，由 host 把驾驶权顺延给车上最早的那一位。这里不需要额外做什么，
            // 只要**按原生顺序**把这半段跑完（玩家从原生 rider 槽里出得来），上面那条上报才有得可看。
            if (user.IsInMinecart || plugin.LocalCartKey() != 0)
            {
                RoomHandler riderRoom = user.CurrentRoom;
                if (riderRoom != null && riderRoom.CompletelyPreventLeaving) return true;
                MineCartController cart = user.currentMineCart;
                if (cart != null) cart.EvacuateSpecificPlayer(user, true);
                else if (plugin.LocalCartKey() != 0)
                {
                    plugin.SendOrApplyCartLeave(plugin.LocalCartKey(), null);
                    plugin.ReleaseLocalCartRole(user);
                }
            }
            plugin.SubmitActiveProfile(__instance, ActiveProfileEscapeRope, owner.CenterPosition);
            return false;
        }

        // The client-side decision every profile prefix shares: this must be a started session, a
        // client, and this process's own primary player using the item.  The host's own use is the
        // authority and is never intercepted.
        private PlayerController LocalOwnerForActiveItem(PlayerItem item)
        {
            if (!sessionStarted || item == null) return null;
            if (!IsClient) return null;
            PlayerController owner = item.LastOwner;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (owner == null && gm != null) owner = gm.PrimaryPlayer;
            if (gm == null || owner == null || gm.PrimaryPlayer != owner) return null;
            return owner;
        }

        // The managed profile set of this slice, resolved from the live item itself (never a name).
        private bool IsManagedActiveProfile(PlayerItem item, byte profile)
        {
            if (profile == PendingActiveItemRequest.RoomTarget)
                return item != null && !item.consumable && (item is EmptyBottleItem || item is WandOfWonderItem);
            if (profile == ActiveProfileRevive) return item is HealPlayerItem && item.PickupObjectId == 412;
            if (profile == ActiveProfileDrill) return item is PaydayDrillItem;
            if (profile == ActiveProfileStrike || profile == ActiveProfileGoopCircle)
            {
                TargetedAttackPlayerItem targeted = item as TargetedAttackPlayerItem;
                if (targeted == null) return false;
                if (profile == ActiveProfileStrike)
                    return targeted.strikeExplosionData != null && targeted.strikeExplosionData.damage > 0f;
                return targeted.doesGoop && targeted.goopDefinition != null && targeted.goopRadius > 0f;
            }
            if (profile == ActiveProfileGoopLine)
            {
                DirectionalAttackActiveItem directional = item as DirectionalAttackActiveItem;
                return directional != null && directional.doesGoop && directional.goopDefinition != null
                    && directional.attackLength > 0f;
            }
            if (profile == ActiveProfileRadialControl)
            {
                // Only the immediate form is managed: the native over-time variant applies its effect
                // from a coroutine over EffectTime (a different, still unsupported slice).
                RadialSlowItem slow = item as RadialSlowItem;
                return slow != null && slow.EffectRadius > 0f && slow.EffectTime <= 0f;
            }
            if (profile == ActiveProfileShield)
            {
                ActiveShieldItem shield = item as ActiveShieldItem;
                return shield != null && shield.MaxShieldTime > 0f;
            }
            if (profile == ActiveProfileEscape)
            {
                // The teleporter family: its destination set is the floor's rooms, which is exactly what
                // the authority can resolve on its own.  The floor-changing branches (next floor, secret
                // floor, the creepy eye room) are deliberately not managed - see the host side.
                return item is TeleporterPrototypeItem;
            }
            if (profile == ActiveProfileHeal)
            {
                // Only the "every player" form is managed, and only the plain form of it: the amount has
                // to be a number every process can resolve from its own copy of the item (the synergy
                // variant's amount depends on the *initiator's* active synergies and would have to cross
                // the wire), and the revive and temporary-buff variants change state this profile does
                // not carry (revive is the R10 slice).  The "+1 maximum health" half some of them have
                // is carried: it is a field every process can read and the native rule is two lines.
                HealPlayerItem heal = item as HealPlayerItem;
                return heal != null && heal.HealsBothPlayers && heal.healingAmount > 0f
                    && !heal.HasHealingSynergy && !heal.DoesRevive && !heal.ProvidesTemporaryDamageBuff;
            }
            if (profile == ActiveProfileSummon)
            {
                // The spawn-object family, and only its *entity* form: a prefab that is a real `AIActor`
                // (the portable turret), created at the user's own body and living on its own.  The
                // family's other forms are deliberately not managed here - cigarettes and the
                // kage-bunshin copies are their own effects, the radial-copy form is a different shape,
                // and the synergy-override form would need the *initiator's* active synergies, which the
                // host must not read from its own passive inventory (plan 12.4).
                SpawnObjectPlayerItem spawn = item as SpawnObjectPlayerItem;
                if (spawn == null) return false;
                if (spawn.IsCigarettes || spawn.IsKageBunshinItem || spawn.SpawnRadialCopies) return false;
                if (spawn.HasOverrideSynergyItem) return false;
                return SummonEntityPrefab(spawn) != null;
            }
            if (profile == ActiveProfileRoomObject)
            {
                // The environment family's own item: the folding table.  Managed only when the item
                // really carries the object it creates - an item whose prefab is missing would have
                // nothing authoritative to create, and the plan's rule is that the existing
                // FoldingTable contract is what the created object has to join.
                FoldingTableItem folding = item as FoldingTableItem;
                return folding != null && folding.TableToSpawn != null;
            }
            if (profile == ActiveProfileCorpseBlast)
            {
                // 只有真的带着爆炸数据的这一件才算被管理：主机要拿它自己的那份数据去炸，
                // 数据缺失时应当让原生路径照旧（而不是接受一次什么都炸不掉的提交）。
                CorpseExplodeActiveItem blast = item as CorpseExplodeActiveItem;
                return blast != null && blast.CorpseExplosionData != null;
            }
            if (profile == ActiveProfileEscapeRope)
            {
                // The family's own item, which is *not* a `TeleporterPrototypeItem` (measured: the
                // delivered profile-7 hook never saw a rope press).  Its destination set is the floor the
                // authority already owns, so it is managed as the plain escape it is; the item's own
                // refusals (a room that prevents leaving, the rat floor, a hellgeon boss room, and the
                // wild-west entrance, whose branch does not escape at all) are evaluated on the host
                // against that room and are refusals - never an accepted use that moves nobody.
                return item is EscapeRopeItem;
            }
            if (profile == ActiveProfileCheeseWheel)
            {
                return item is CheeseWheelItem;
            }
            return false;
        }

        // The item's own prefab field, resolved exactly the way the native `DoSpawn` resolves it (the
        // explicit enemy guid first, then the serialized object).  Managed only when the result is a
        // real actor: the profiles's subject is a world entity that lives on its own, not a projectile
        // or a piece of debris.
        private static GameObject SummonEntityPrefab(SpawnObjectPlayerItem spawn)
        {
            if (spawn == null) return null;
            GameObject prefab = null;
            if (!string.IsNullOrEmpty(spawn.enemyGuidToSpawn))
            {
                try
                {
                    AIActor fromDatabase = EnemyDatabase.GetOrLoadByGuid(spawn.enemyGuidToSpawn);
                    if (fromDatabase != null) prefab = fromDatabase.gameObject;
                }
                catch (Exception) { prefab = null; }
            }
            if (prefab == null) prefab = spawn.objectToSpawn;
            if (prefab == null) return null;
            return prefab.GetComponent<AIActor>() != null ? prefab : null;
        }

        // -1 means "this profile is not about the reported point at all".
        private const float ActiveItemNoReachCheck = -1f;

        private uint SubmitActiveProfile(PlayerItem item, byte profile, Vector2 point)
        {
            return SubmitActiveProfile(item, profile, point, true, 0);
        }

        private uint SubmitActiveProfile(PlayerItem item, byte profile, Vector2 point, bool replacedLocalEffect)
        {
            return SubmitActiveProfile(item, profile, point, replacedLocalEffect, 0);
        }

        // 本地事实："这一端的世界里，用户所在房间还有没有可炸的尸体"。原生的 `DoEffect` 在没有尸体时
        // 走 `ClearCooldowns()`（道具不被消耗），客户端按同一条规则决定要不要提交这次使用。
        private bool AnyCorpseInUserRoom(PlayerController user)
        {
            if (user == null || user.CurrentRoom == null) return false;
            try
            {
                List<GameObject> corpses = StaticReferenceManager.AllCorpses;
                for (int i = 0; i < corpses.Count; i++)
                {
                    GameObject corpse = corpses[i];
                    if (corpse == null) continue;
                    if (corpse.transform.position.GetAbsoluteRoom() != user.CurrentRoom) continue;
                    if (corpse.GetComponent<tk2dBaseSprite>() == null) continue;
                    return true;
                }
            }
            catch (Exception) { }
            return false;
        }

        private uint SubmitActiveProfile(PlayerItem item, byte profile, Vector2 point, bool replacedLocalEffect,
            byte flags, byte lineAimLow = 0, Action<PlayerItem, byte> onExecuted = null)
        {
            if (replacedLocalEffect) activeItemStrikeSuppressed++;
            int itemId = item.PickupObjectId;
            if (!IsFinite(point.x) || !IsFinite(point.y))
            {
                activeItemUseInvalid++;
                LogBoth("Active-item profile " + profile + " for " + itemId
                    + " had a non-finite point; not replicated");
                return 0;
            }
            if (activeItemUseOrdinal == uint.MaxValue) return 0u;
            activeItemUseOrdinal++;
            PendingActiveItemRequest pending = new PendingActiveItemRequest();
            pending.itemId = itemId;
            pending.ordinal = activeItemUseOrdinal;
            pending.profile = profile;
            pending.point = point;
            pending.flags = flags;
            pending.lineAimLow = lineAimLow;
            pending.onExecuted = onExecuted;
            pending.replacedLocalEffect = replacedLocalEffect;
            if (replacedLocalEffect && item != null)
            {
                PendingActiveUseBatch batch = activeItemUseInFlightBatch;
                if (batch == null || !ReferenceEquals(batch.itemRef, item))
                {
                    batch = PendingActiveUseBatch.Begin(item);
                    activeItemUseInFlightBatch = batch;
                }
                batch.remainingPending++;
                pending.useBatch = batch;
            }
            PendingActiveUseBatch.Supersede(activeItemPending, item, activeItemUseInFlightBatch);
            PendingActiveUseBatch.Supersede(activeItemLate, item, activeItemUseInFlightBatch);
            // A success awaiting a ready world or native movement may outlive both
            // lists. Keep its movement/receipt intact, not credit for a newer cooldown.
            if (item is TeleporterPrototypeItem)
                foreach (TeleporterUse use in teleporterUses.Values)
                    if (ReferenceEquals(use.Item, item)) use.Item = null;
            pending.nextAttemptAt = 0f;
            pending.deadline = Time.unscaledTime + ActiveItemGiveUpSeconds;
            activeItemPending.Add(pending);
            SendActiveItemRequest(pending);
            activeItemUseLast = "profile=" + profile + " item=" + itemId + " ordinal=" + pending.ordinal
                + " point=" + point;
            LogBoth("Active-item use " + (replacedLocalEffect ? "submitted (local effect replaced) " : "reported (owner keeps its native effect) ")
                + activeItemUseLast);
            return pending.ordinal;
        }

        private static ulong ActiveItemHealKey(int slot, uint ordinal)
        {
            return ((ulong)(uint)slot << 32) | ordinal;
        }

        private void MarkActiveItemHealApplied(int slot, uint ordinal)
        {
            ulong key = ActiveItemHealKey(slot, ordinal);
            if (activeItemHealAppliedKeys.Contains(key)) return;
            activeItemHealAppliedKeys.Add(key);
            if (activeItemHealAppliedKeys.Count > ActiveItemHealKeyCapacity)
                activeItemHealAppliedKeys.RemoveAt(0);
        }

        // The item's own "every player" rule applied to *this* process's own body: the amount and the
        // set come from the item's own fields (resolved against this process's database), and the heal
        // itself is the game's own ApplyHealing, so the maximum-health clamp stays the game's.  Only the
        // user's own body is a local act; every other body is this same call on that body's own process.
        private bool ApplyHealOnThisProcess(HealPlayerItem heal, int initiatorSlot, uint ordinal)
        {
            ulong key = ActiveItemHealKey(initiatorSlot, ordinal);
            // Dead and ghost bodies have a final outcome for this activation. A body or
            // health component that has not loaded yet is still retryable, not proof of death.
            if (activeItemHealAppliedKeys.Contains(key)) return true;
            if (heal == null) return false;
            float amount = heal.healingAmount;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController local = gm != null ? gm.PrimaryPlayer : null;
            if (local == null) return false;
            if (local.IsGhost || (local.healthHaver != null && local.healthHaver.IsDead))
            {
                MarkActiveItemHealApplied(initiatorSlot, ordinal);
                return true;
            }
            if (local.healthHaver == null || !local.healthHaver.IsAlive) return false;
            if (!(amount > 0f))
            {
                // Nothing to add is the item's own data saying "already whole": that is a completed
                // local outcome, not an unproven one.
                MarkActiveItemHealApplied(initiatorSlot, ordinal);
                return true;
            }
            if (heal.IsOrange && initiatorSlot == (IsClient ? mySlot : 0))
            {
                StatModifier orange = new StatModifier();
                orange.amount = 1f;
                orange.modifyType = StatModifier.ModifyMethod.ADDITIVE;
                orange.statToBoost = PlayerStats.StatType.Health;
                local.ownerlessStatModifiers.Add(orange);
                local.stats.RecalculateStats(local);
            }
            local.healthHaver.ApplyHealing(amount);
            MarkActiveItemHealApplied(initiatorSlot, ordinal);
            activeItemHealApplied++;
            activeItemHealAmountLast = amount;
            LogBoth("Authoritative heal " + heal.PickupObjectId + " from slot " + initiatorSlot + " ordinal "
                + ordinal + " applied to this process's own body (+" + amount + ")");
            return true;
        }

        // Retransmission is what makes the suppressed local effect safe: the owner consumed the item
        // natively already, so a request lost silently would be an item spent with nothing in the
        // world.  The host answers duplicates by re-announcing the executed point, never by
        // executing it twice.
        private void SendActiveItemRequest(PendingActiveItemRequest pending)
        {
            bool firstSend = pending.attempts == 0 && !pending.deferred;
            bool blocked = recoveryRuntimeEnabled
                && ((firstSend && ClientRecoveryBlocked) || pending.ordinal > DurableActiveItemOrdinal());
            // Queued releases must stay within 63 of every pending activation, even
            // before its first retry. Remember released requests so a fresh submission
            // just after the queue drains cannot push one out of the window either.
            bool waitingForWindow = false;
            if (!blocked && firstSend && pending.IsActivation)
            {
                foreach (PendingActiveItemRequest earlier in activeItemPending)
                {
                    if (ReferenceEquals(earlier, pending)) break;
                    if (!earlier.IsActivation || earlier.ordinal >= pending.ordinal) continue;
                    // Retain the fast-burst grace only for two immediate submissions.
                    bool unresolved = pending.waitingForOrdinal || earlier.releasedFromQueue
                        || earlier.onExecuted != null || earlier.deferred || earlier.overtaken
                        || earlier.attempts >= ActiveItemMaxAttempts || Time.unscaledTime >= earlier.deadline;
                    if (earlier.waitingForOrdinal || (unresolved && pending.ordinal - earlier.ordinal >= 64u))
                    {
                        waitingForWindow = true;
                        break;
                    }
                }
            }
            if (blocked || waitingForWindow)
            {
                if (firstSend && !pending.waitingForOrdinal)
                {
                    pending.waitingForOrdinal = true;
                    LogBoth((waitingForWindow ? "Active-item request waiting for an earlier ordinal: ordinal "
                        : "Active-item request waiting for recovery or a durable ordinal reservation: ordinal ") + pending.ordinal);
                }
                // Recheck only the head on tick. A real outcome may have opened the
                // window immediately; durable reservation polling stays rate limited.
                pending.nextAttemptAt = Time.unscaledTime + (blocked ? ActiveItemAnswerResendInterval : 0f);
                return;
            }
            if (pending.waitingForOrdinal)
            {
                pending.waitingForOrdinal = false;
                pending.releasedFromQueue = true;
                pending.deadline = Time.unscaledTime + ActiveItemGiveUpSeconds;
            }
            pending.attempts++;
            pending.nextAttemptAt = Time.unscaledTime + pending.retryInterval;
            activeItemUseSent++;
            if (!HasManualPeer)
            {
                activeItemUseInvalid++;
                activeItemPending.Remove(pending);
                LogBoth("Active-item use profile=" + pending.profile + " item=" + pending.itemId
                    + " dropped: no host connection");
                return;
            }
            byte[] packet = BuildActiveItemRequest(pending);
            if (packet == null)
            {
                activeItemUseInvalid++;
                activeItemPending.Remove(pending);
                LogBoth("Active-item request dropped: no wire ID for local item " + pending.itemId);
                return;
            }
            if (pending.profile == ActiveProfileGoopLine) packet[27] = pending.lineAimLow;
            SendWorldPacket(packet, manualPeer);
            if (pending.attempts == 1)
                LogBoth("Active-item request sent profile=" + pending.profile + " item=" + pending.itemId
                    + " ordinal=" + pending.ordinal + " point=" + pending.point);
        }

        // Diagnostic hook for the fixture: the submission whose loss would spend a client's item
        // without anything happening in the world is retransmitted on purpose, so the host's
        // exactly-once answer can be measured instead of assumed.  profile 0 means "the newest
        // request of any profile".
        public void ResendLastActiveItemRequestForTest(int copies)
        {
            ResendActiveItemRequestForTest(copies, 0);
        }

        public void ResendActiveItemRequestForTest(int copies, byte profile)
        {
            if (!IsClient || !HasManualPeer) return;
            byte[] request = null;
            if (profile == 0)
            {
                for (int i = lastActiveItemRequestByProfile.Length - 1; i >= 0; i--)
                    if (lastActiveItemRequestByProfile[i] != null) { request = lastActiveItemRequestByProfile[i]; break; }
            }
            else if (profile < lastActiveItemRequestByProfile.Length)
                request = lastActiveItemRequestByProfile[profile];
            if (request == null) return;
            for (int i = 0; i < copies; i++) SendWorldPacket(request, manualPeer);
            LogBoth("Active-item request profile=" + profile + " retransmitted " + copies
                + " times for the exactly-once test");
        }

        private int ActiveItemWireId(int localId)
        {
            return pickupWireMap != null ? pickupWireMap.ToWirePickupId(localId) : -1;
        }

        private PlayerItem ReadActiveItem(int wireId)
        {
            int localId = pickupWireMap != null ? pickupWireMap.FromWirePickupId(wireId) : -1;
            if (localId < 0) return null;
            try { return PickupObjectDatabase.GetById(localId) as PlayerItem; }
            catch (Exception) { return null; }
        }

        private byte[] BuildActiveItemRequest(PendingActiveItemRequest pending)
        {
            int wireId = ActiveItemWireId(pending.itemId);
            if (wireId < 0) return null;
            byte[] packet = new byte[ActiveItemUseDatagramSize];
            ActiveEffectWord word = new ActiveEffectWord { U32 = unchecked((uint)Magic) };
            word.Put(packet, 0);
            packet[4] = MsgActiveItemUse;
            packet[5] = mySlot;
            packet[6] = 0;
            packet[7] = ProtocolRevision;
            word.I32 = wireId;
            word.Put(packet, 8);
            word.U32 = pending.ordinal;
            word.Put(packet, 12);
            word.F32 = pending.point.x;
            word.Put(packet, 16);
            word.F32 = pending.point.y;
            word.Put(packet, 20);
            packet[ActiveItemProfileOffset] = pending.profile;
            packet[ActiveItemRequestFlagsOffset] = pending.flags;
            lastActiveItemRequestPacket = packet;
            if (pending.profile < lastActiveItemRequestByProfile.Length)
                lastActiveItemRequestByProfile[pending.profile] = packet;
            return packet;
        }

        // The receipt the initiator sends back for an accepted result.  It reuses the request opcode and
        // the accepted ordinal together with the receipt flag: an authority that does not know the flag
        // sees an ordinal at or below its watermark and only re-sends the recorded answer, so a receipt
        // can never be executed as a second activation.  `packet[6]` says what is being confirmed: 1 the
        // shared result was applied here, 2 a terminal unknown was received, 3 a definite rejection
        // was received. Nothing is ever confirmed before it happened.
        private void SendActiveItemReceipt(PendingActiveItemRequest pending, byte kind)
        {
            if (!IsClient || !HasManualPeer) return;
            byte[] packet = BuildActiveItemRequest(pending);
            if (packet == null) return;
            packet[ActiveItemRequestFlagsOffset] = (byte)(pending.flags | ActiveItemRequestFlagsReceipt);
            packet[6] = kind;
            if (pending.profile == ActiveProfileGoopLine) packet[27] = pending.lineAimLow;
            // Byte 25 names the result's owner.  A request never used it, so an authority that does not
            // know the receipt flag reads exactly the request it always read.
            packet[25] = (byte)mySlot;
            if (!RememberActiveItemAck(mySlot, pending.ordinal, packet)) return;
            SendWorldPacket(packet, manualPeer);
            activeItemAnswerConfirmationsSent++;
        }

        // A process that has to apply the shared half of somebody else's result confirms that result too:
        // the authority keeps the record until every consumer that still exists has confirmed, so a
        // refused first delivery is recovered instead of the record being released too early.
        private void SendActiveItemConsumerReceipt(PendingActiveItemRequest shared, int ownerSlot, byte kind)
        {
            if (!IsClient || !HasManualPeer) return;
            byte[] packet = BuildActiveItemRequest(shared);
            if (packet == null) return;
            packet[ActiveItemRequestFlagsOffset] = (byte)(shared.flags | ActiveItemRequestFlagsReceipt);
            packet[6] = kind;
            packet[25] = (byte)ownerSlot;
            if (!RememberActiveItemAck(ownerSlot, shared.ordinal, packet)) return;
            SendWorldPacket(packet, manualPeer);
            activeItemAnswerConfirmationsSent++;
        }

        // The receipts this process sent, keyed by the result's owner slot and ordinal: an answer that
        // arrives again is confirmed from these bytes (for its owner) instead of being applied twice.
        private byte[] ActiveItemAckLookup(int ownerSlot, uint ordinal)
        {
            Dictionary<uint, byte[]> table;
            if (!activeItemAckPackets.TryGetValue(ownerSlot, out table)) return null;
            byte[] packet;
            return table.TryGetValue(ordinal, out packet) ? packet : null;
        }

        // The first receipt for an ordinal is the one repeated forever (the same bytes), and the ring is
        // bounded per owner: a replay of a result that old cannot be produced by the authority either,
        // because its own record of that ordinal is gone.
        private bool RememberActiveItemAck(int ownerSlot, uint ordinal, byte[] packet)
        {
            Dictionary<uint, byte[]> table;
            if (!activeItemAckPackets.TryGetValue(ownerSlot, out table))
            {
                table = new Dictionary<uint, byte[]>();
                activeItemAckPackets[ownerSlot] = table;
            }
            if (table.ContainsKey(ordinal)) return false;
            table[ordinal] = packet;
            Queue<uint> order;
            if (!activeItemAckOrder.TryGetValue(ownerSlot, out order))
            {
                order = new Queue<uint>();
                activeItemAckOrder[ownerSlot] = order;
            }
            order.Enqueue(ordinal);
            while (order.Count > ActiveItemAckCapacityPerSlot)
            {
                uint oldest = order.Dequeue();
                table.Remove(oldest);
                activeItemAckReclaims++;
            }
            return true;
        }

        private void TickActiveItemRequests(float dt)
        {
            // Only the host tick drives scheduled recovery; admission pressure cannot refill its quota.
            if (!IsClient)
            {
                activeItemUseInFlightBatch = null;
                if (activeItemPending.Count > 0) activeItemPending.Clear();
                if (activeItemLate.Count > 0) activeItemLate.Clear();
                if (teleporterUses.Count > 0) teleporterUses.Clear();
                if (hosting)
                {
                    ResendUnconfirmedActiveItemAnswers(Time.unscaledTime);
                    // A consumer whose slot provably changed hands has retired its requirement; the record
                    // is re-evaluated here so it can be reclaimed without waiting for another receipt.
                    foreach (Dictionary<uint, ActiveItemAnswer> table in activeItemAnswers.Values)
                    {
                        foreach (KeyValuePair<uint, ActiveItemAnswer> pair in table)
                        {
                            if (pair.Value.confirmed || !IsActiveItemAnswerSettled(pair.Value)) continue;
                            pair.Value.confirmed = true;
                            activeItemAnswerConfirmed++;
                            LogBoth("Active-item result settled with no consumer left to confirm it: ordinal "
                                + pair.Key);
                        }
                    }
                }
                return;
            }
            if (activeItemPending.Count == 0) return;
            float now = Time.unscaledTime;
            PendingActiveItemRequest firstWaiter = null;
            for (int i = 0; i < activeItemPending.Count; i++)
            {
                PendingActiveItemRequest pending = activeItemPending[i];
                if (pending.waitingForOrdinal)
                {
                    if (firstWaiter == null) firstWaiter = pending;
                    continue;
                }
                if (pending.retireUnprovenAt > 0f && now >= pending.retireUnprovenAt)
                {
                    // Silence ends retransmission, not settlement. Do not spend space
                    // on purely additive effects that can use the ordinary late path.
                    activeItemPending.RemoveAt(i--);
                    if (pending.useBatch == activeItemUseInFlightBatch) activeItemUseInFlightBatch = null;
                    if (pending.profile == ActiveProfileEscape)
                    {
                        teleporterUses.TryGetValue(pending.ordinal, out pending.lateEscape);
                        teleporterUses.Remove(pending.ordinal);
                    }
                    if (pending.useBatch != null || pending.lateEscape != null || pending.profile == ActiveProfileGoopLine)
                    {
                        if (activeItemLate.Count == PendingActiveItemRequest.LateCapacity)
                        {
                            // An evicted part is unknown: its siblings cannot prove a refund.
                            PendingActiveUseBatch oldest = activeItemLate[0].useBatch;
                            if (oldest != null) oldest.Settle(false);
                            activeItemLate.RemoveAt(0);
                        }
                        activeItemLate.Add(pending);
                    }
                    activeItemUseAbandoned++;
                    continue;
                }
                if (!pending.deferred
                    && (now >= pending.deadline || pending.attempts >= ActiveItemMaxAttempts))
                {
                    // No age-only expiry: capacity backpressure or silence alone must
                    // never drop an activation still admissible inside the host window.
                    pending.deferred = true;
                    pending.attempts = 0;
                    pending.retryInterval = ActiveItemAnswerResendInterval;
                    pending.nextAttemptAt = now + pending.retryInterval;
                    pending.deadline = now + ActiveItemGiveUpSeconds;
                    activeItemUseUnresolved++;
                    LogBoth("Active-item request is unresolved after the fast retry budget profile="
                        + pending.profile + " item=" + pending.itemId + " ordinal=" + pending.ordinal
                        + " (kept pending; the native consumption already happened)");
                    continue;
                }
            }
            // Walk from the last stopping point, not always the newest eight entries. Preserve
            // one place for durable-ordinal waiters, whose first sends must stay in order.
            int budget = ActiveItemRetryQuota;
            for (int left = activeItemPending.Count; left > 0 && budget > 0 && activeItemPending.Count > 0; left--)
            {
                // Keep the existing reverse retry order, resuming where this tick's quota ran out.
                if (activeItemRetryCursor <= 0 || activeItemRetryCursor > activeItemPending.Count)
                    activeItemRetryCursor = activeItemPending.Count;
                PendingActiveItemRequest pending = activeItemPending[--activeItemRetryCursor];
                if (!pending.waitingForOrdinal && now >= pending.nextAttemptAt)
                {
                    if (budget == 1 && firstWaiter != null)
                    {
                        // Offer the final slot to the FIFO head. A closed window or a
                        // durable poll sends nothing, so this due retry keeps the slot.
                        if (now >= firstWaiter.nextAttemptAt) SendActiveItemRequest(firstWaiter);
                        if (!firstWaiter.waitingForOrdinal)
                        {
                            activeItemRetryCursor++; // resume with the displaced retry
                            return;
                        }
                        firstWaiter = null;
                    }
                    SendActiveItemRequest(pending);
                    budget--;
                }
            }
            if (firstWaiter == null) return;
            for (int index = 0; index < activeItemPending.Count && budget > 0;)
            {
                PendingActiveItemRequest pending = activeItemPending[index];
                if (pending.waitingForOrdinal)
                {
                    if (now < pending.nextAttemptAt) break;
                    SendActiveItemRequest(pending);
                    budget--;
                    if (pending.waitingForOrdinal) break;
                }
                if (index < activeItemPending.Count && ReferenceEquals(activeItemPending[index], pending)) index++;
            }
        }

        // ---- host side ----

        // A receipt claims something about a *recorded* result, so it is verified before it releases
        // anything.  It names the result's initiator (`packet[25]`), the kind of claim (`packet[6]`:
        // 1 = the sender applied the shared result, 2 = the sender received the terminal unknown,
        // 3 = the owner received a definite rejection. It must agree with the record's item, profile,
        // request point and request flags. A receipt
        // about another activation, an ordinal that was never recorded, a kind the record does not have,
        // a stale world generation, or a sender that is not one of this activation's consumers can never
        // confirm a legitimate result - each of those is counted as a rejected confirmation.
        private void HandleActiveItemAnswerConfirmation(Peer connection, byte[] packet, int itemId,
            uint ordinal, Vector2 point, byte profile, byte requestFlags)
        {
            int ownerSlot = packet[25];
            Peer owner;
            Guid incarnation;
            if (ownerSlot == 0 && profile == ActiveProfileHeal)
                incarnation = EnsureLocalIncarnation();
            else if (TryPeerBySlot(ownerSlot, out owner))
                incarnation = owner.incarnationId;
            else
            {
                activeItemAckRejected++;
                return;
            }
            // A delayed receipt is a lookup, never an admission or a slot rebind.
            Guid boundOwner;
            Dictionary<uint, ActiveItemAnswer> table;
            ActiveItemAnswer entry;
            if (!activeItemAnswerIncarnation.TryGetValue(ownerSlot, out boundOwner) || boundOwner != incarnation
                || !activeItemAnswers.TryGetValue(incarnation, out table)
                || !table.TryGetValue(ordinal, out entry) || entry.ownerSlot != ownerSlot
                || entry.generation != activeItemAnswerGeneration)
            {
                activeItemAckRejected++;
                if (verboseLogs) LogBoth("Active-item receipt rejected: ordinal " + ordinal
                    + " is not a recorded result of slot " + ownerSlot);
                return;
            }
            // A receipt echoes the fields it really saw: the initiator repeats its own request (the
            // request point), a consumer only ever saw the answer (the applied point).  Both name this
            // activation; anything else is a claim about a different one.
            bool namesTheRequestPoint = entry.requestPoint.x == point.x && entry.requestPoint.y == point.y;
            bool namesTheAppliedPoint = entry.appliedPoint.x == point.x && entry.appliedPoint.y == point.y;
            if (entry.itemId != itemId || entry.profile != profile
                || (profile == ActiveProfileGoopLine && entry.packet[27] != packet[27])
                || (!namesTheRequestPoint && !namesTheAppliedPoint)
                || (entry.flags & ~ActiveItemRequestFlagsReceipt)
                    != (requestFlags & ~ActiveItemRequestFlagsReceipt))
            {
                activeItemAckRejected++;
                LogBoth("Active-item receipt rejected: it does not describe the recorded activation, ordinal "
                    + ordinal + " slot " + ownerSlot);
                return;
            }
            if (!entry.consumers.Contains(connection.assignedSlot))
            {
                activeItemAckRejected++;
                LogBoth("Active-item receipt rejected: slot " + connection.assignedSlot
                    + " is not a consumer of ordinal " + ordinal);
                return;
            }
            // The receipt is only worth anything from the identity that was recorded as that seat's
            // consumer: a replacement connection on the same slot cannot confirm the result the process
            // before it was supposed to apply.
            Guid boundConsumer;
            if (entry.consumerIncarnations.TryGetValue(connection.assignedSlot, out boundConsumer)
                && connection.incarnationId != boundConsumer)
            {
                activeItemAckRejected++;
                LogBoth("Active-item receipt rejected: slot " + connection.assignedSlot
                    + " is a different process than the one bound to ordinal " + ordinal);
                return;
            }
            byte kind = packet[6];
            if (kind == 2)
            {
                // "I received a terminal unknown."  Only the initiator can say this, and only about an
                // outcome that really is unknown: it never claims the effect ran.
                if (!entry.unknown || connection.assignedSlot != ownerSlot)
                {
                    activeItemAckRejected++;
                    return;
                }
                if (entry.unknownAcked) return;
                entry.unknownAcked = true;
            }
            else if (kind == ActiveItemReceiptRejected)
            {
                // Only the owner can acknowledge a definite rejection; no effect is claimed.
                if (entry.unknown || entry.result != ActiveItemResultRejected
                    || entry.reason < ActiveItemReasonUnknownItem || entry.reason > ActiveItemReasonProfile
                    || connection.assignedSlot != ownerSlot)
                {
                    activeItemAckRejected++;
                    return;
                }
                entry.ownerAcked = true;
                if (!entry.acked.Add(connection.assignedSlot)) return;
            }
            else if (kind == 1)
            {
                if (entry.unknown || entry.result != ActiveItemResultExecuted)
                {
                    activeItemAckRejected++;
                    return;
                }
                if (connection.assignedSlot == ownerSlot) entry.ownerAcked = true;
                // A duplicate receipt is a no-op, not a second release.
                if (!entry.acked.Add(connection.assignedSlot)) return;
            }
            else
            {
                // Only the three defined kinds may release anything: an unknown kind is a claim about
                // nothing, so it is rejected instead of being read as "applied".
                activeItemAckRejected++;
                LogBoth("Active-item receipt rejected: unknown kind " + kind + " for ordinal " + ordinal);
                return;
            }
            entry.nextResendAt = Time.unscaledTime + ActiveItemAnswerResendInterval;
            activeItemAnswerAcknowledgements++;
            LogBoth("Active-item result confirmed by slot " + connection.assignedSlot + " (kind=" + kind
                + "): ordinal " + ordinal + " owner=" + ownerSlot);
            if (!entry.confirmed && IsActiveItemAnswerSettled(entry))
            {
                entry.confirmed = true;
                activeItemAnswerConfirmed++;
                LogBoth("Active-item result settled and reclaimable: ordinal " + ordinal
                    + " slot " + ownerSlot);
            }
        }

        private void HandleActiveItemUse(byte[] packet, PeerHandle source)
        {
            if (IsClient || !hosting || !sessionStarted || packet == null
                || packet.Length != ActiveItemUseDatagramSize) return;
            Peer connection;
            if (!peers.TryGetValue(source, out connection) || connection == null
                || connection.assignedSlot <= 0 || connection.assignedSlot > MaxPeers) return;
            // Validate before receipts, lease ends or answer admission can change state.
            if (packet[4] != MsgActiveItemUse || packet[7] != ProtocolRevision
                || packet[5] != connection.assignedSlot || BitConverter.ToUInt32(packet, 12) == 0
                || !IsFinite(BitConverter.ToSingle(packet, 16)) || !IsFinite(BitConverter.ToSingle(packet, 20)))
            {
                activeItemUseInvalid++;
                return;
            }
            PlayerItem item = ReadActiveItem(BitConverter.ToInt32(packet, 8));
            if (item == null) { activeItemUseInvalid++; return; }
            int itemId = item.PickupObjectId;
            uint ordinal = BitConverter.ToUInt32(packet, 12);
            Vector2 point = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            byte profile = packet[ActiveItemProfileOffset];
            // 发起端对"自己身上有没有这两个协同"的结论（只有 profile 11 读它，见
            // `ActiveItemRequestFlagsOffset`）。
            byte requestFlags = packet[ActiveItemRequestFlagsOffset];
            byte detail = profile == ActiveProfileGoopLine ? packet[27] : (byte)0;
            // The initiator's receipt for one result.  It reuses the accepted ordinal and this opcode, so
            // it only confirms that result - nothing is resolved or executed here.
            if ((requestFlags & ActiveItemRequestFlagsReceipt) != 0)
            {
                HandleActiveItemAnswerConfirmation(connection, packet, itemId, ordinal, point, profile,
                    requestFlags);
                return;
            }
            // A retransmission is answered from the outcome actually recorded for this activation - the
            // authority's applied result, byte for byte - and never runs the effect again.  The
            // watermark is consulted only to recognise an ordinal this authority has no record of: it
            // proves an ordinal was reached, not that it ran, and it carries no point at all, so such a
            // request is answered with nothing rather than with a claim the authority cannot support.
            Dictionary<uint, ActiveItemAnswer> answers = ActiveItemAnswerTable(connection.assignedSlot,
                connection.incarnationId);
            if (HandleActiveItemShieldEndRequest(connection.assignedSlot, source, item, ordinal,
                profile, requestFlags, point)) return;
            if (HandleActiveItemCheeseEndRequest(connection.assignedSlot, source, item, ordinal,
                profile, requestFlags, point)) return;
            ActiveItemAnswer recorded;
            if (answers.TryGetValue(ordinal, out recorded) && recorded.generation != activeItemAnswerGeneration)
            {
                // A record of a previous world generation is not a record of this one.
                answers.Remove(ordinal);
                PruneActiveItemAnswerOrder(connection.incarnationId, answers);
                recorded = null;
            }
            if (recorded != null)
            {
                if (!recorded.unknown && (recorded.itemId != itemId || recorded.profile != profile
                    || recorded.flags != requestFlags
                    || (profile == ActiveProfileGoopLine && recorded.packet[27] != detail)
                    || recorded.requestPoint.x != point.x || recorded.requestPoint.y != point.y))
                {
                    // The same ordinal with a different activation is a contradiction, not a
                    // retransmission: answering it with the recorded result would hand the initiator a
                    // result of something it never asked for.  It is deferred instead, so the initiator's
                    // legal pending keeps retrying its own unchanged request and converges on the record.
                    activeItemUseConflicts++;
                    activeItemUseLastReplay = "conflict ordinal=" + ordinal + " slot="
                        + connection.assignedSlot;
                    LogBoth("Active-item ordinal " + ordinal + " on slot " + connection.assignedSlot
                        + " contradicts the recorded activation; deferred instead of answered");
                    AnswerActiveItemDeferred(connection, itemId, ordinal, profile, point);
                    return;
                }
                SendActiveItemAnswerToConsumers(recorded, ordinal, true, true);
                return;
            }
            uint watermark;
            if (activeItemWatermarks.TryGetValue(connection.assignedSlot, out watermark) && ordinal <= watermark
                && (watermark - ordinal >= 64
                    || (activeItemRetiredBits[connection.assignedSlot] & (1UL << (int)(watermark - ordinal))) != 0))
            {
                activeItemUseUnprovenReplay++;
                activeItemUseLastReplay = "unproven ordinal=" + ordinal + " slot=" + connection.assignedSlot;
                LogBoth("Active-item retransmission of ordinal " + ordinal + " on slot "
                    + connection.assignedSlot + " is retired or outside the retirement window with no recorded outcome;"
                    + " it is neither executed nor answered as executed");
                return;
            }
            // Admission: the answer slot is reserved before any part of the activation is resolved (the
            // escape pick consumes randomness) or executed.  A record full of unconfirmed results defers
            // the activation instead of running an effect whose result could not be stood behind, and the
            // authority slow-resends those unconfirmed answers so their initiators can confirm them.
            if (!EnsureActiveItemAnswerRoom(connection.incarnationId, answers))
            {
                activeItemUseDeferred++;
                activeItemUseLastReplay = "deferred-full ordinal=" + ordinal + " slot="
                    + connection.assignedSlot;
                LogBoth("Active-item activation deferred: the answer record of slot "
                    + connection.assignedSlot + " is full of unconfirmed results");
                AnswerActiveItemDeferred(connection, itemId, ordinal, profile, point);
                return;
            }
            // The item has to exist in this build and really have the capability this profile is
            // about; the numbers come from this process's own database, never from the wire.
            if (!IsManagedActiveProfile(item, profile))
            {
                activeItemUseRejected++;
                RejectActiveItemUse(connection, itemId, ordinal, profile, requestFlags, point, ActiveItemReasonProfile,
                    "item does not provide profile " + profile + " in this build", detail);
                return;
            }
            CheeseWheelLease lease;
            if (profile == ActiveProfileCheeseWheel && cheeseWheelLeases.TryGetValue(connection.assignedSlot, out lease)
                && lease.sessionEpoch == sessionEpoch && (ordinal <= lease.endedThrough || ordinal <= lease.ordinal))
            {
                activeItemUseRejected++;
                RejectActiveItemUse(connection, itemId, ordinal, profile, requestFlags, point, ActiveItemReasonBusy,
                    "cheese wheel already ended or superseded");
                return;
            }
            // The reported point has to be a place this item could really reach from where its user
            // actually is: the reach is the item's own, and the position is the one the session
            // already replicates for that peer.
            Vector2 origin;
            if (!TryCoopPosition(connection.assignedSlot, out origin))
            {
                activeItemUseRejected++;
                RejectActiveItemUse(connection, itemId, ordinal, profile, requestFlags, point, ActiveItemReasonAbsentUser,
                    "the initiator has no replicated position", detail);
                return;
            }
            float reach = ActiveItemReach(item, profile);
            float distance = (point - origin).magnitude;
            // A negative reach means this profile is slot-scoped and the reported point is not part of
            // its meaning: the shield is centred on the owner's own body, so the window is what matters
            // (the host's replicated pose can legitimately lag a teleport by more than the body's width,
            // measured as "profile=5 item=447 ordinal=5 reason=2 [distance=25 reach=2]").
            if (reach >= 0f && distance > reach)
            {
                activeItemUseRejected++;
                RejectActiveItemUse(connection, itemId, ordinal, profile, requestFlags, point, ActiveItemReasonRange,
                    "distance=" + distance + " reach=" + reach, detail);
                return;
            }
            Vector2 effectPoint = point;
            if (profile == ActiveProfileGoopLine
                && !PendingActiveItemRequest.ResolveLineAim(requestFlags, detail, point, origin, out effectPoint))
            {
                activeItemUseRejected++;
                RejectActiveItemUse(connection, itemId, ordinal, profile, requestFlags, point,
                    ActiveItemReasonRange, "invalid line aim", detail);
                return;
            }
            if (profile == ActiveProfileDrill)
            {
                pendingDrillRequestChest = null;
                Peer remote;
                RoomHandler room = remotePlayers.TryGetValue(connection.assignedSlot, out remote)
                    ? ResolveRemoteRoom(remote) : null;
                foreach (DrillTransitionContext running in drillHostRooms.Values)
                    if (running.Source == room)
                    {
                        RejectActiveItemUse(connection, itemId, ordinal, profile, requestFlags, point,
                            ActiveItemReasonBusy, "the source room already has its shared drill battle");
                        return;
                    }
                if (room != null && !room.CompletelyPreventLeaving && !room.area.PrototypeLostWoodsRoom)
                    foreach (IPlayerInteractable interactable in room.GetRoomInteractables())
                    {
                        Chest chest = interactable as Chest;
                        if (chest == null || chest.transform.position.XY() != point || !chest.IsLocked
                            || chest.IsLockBroken || chest.IsMimic) continue;
                        float maximum = chest.GetOverrideMaxDistance();
                        if (chest.GetDistanceToPoint(origin) < (maximum > 0f ? maximum : 1f))
                            pendingDrillRequestChest = chest;
                        break;
                    }
                if (pendingDrillRequestChest == null)
                {
                    RejectActiveItemUse(connection, itemId, ordinal, profile, requestFlags, point,
                        ActiveItemReasonProfile, "the original drill chest/range/room rule refused the request");
                    return;
                }
            }
            // Profile 7 needs its destination resolved *before* the use is accepted: picking it
            // consumes randomness, so it happens once, and an unresolvable destination is a rejection
            // (never an accepted use that does nothing).
            if (profile == ActiveProfileEscape)
            {
                pendingEscapeFrom = null;
                pendingEscapeTo = null;
                GameManager gmEscape = GameManager.HasInstance ? GameManager.Instance : null;
                RoomHandler fromRoom = gmEscape != null && gmEscape.Dungeon != null && gmEscape.Dungeon.data != null
                    ? gmEscape.Dungeon.data.GetAbsoluteRoomFromPosition(origin.ToIntVector2()) : null;
                if (fromRoom == null)
                {
                    activeItemUseRejected++;
                    RejectActiveItemUse(connection, itemId, ordinal, profile, requestFlags, point, ActiveItemReasonProfile,
                        "the initiator is not in a resolvable room");
                    return;
                }
                pendingEscapeFrom = fromRoom;
                pendingEscapeTo = PickTeleporterDestination((TeleporterPrototypeItem)item, fromRoom, requestFlags);
            }
            // Profile 8 needs its creation site resolved before the use is accepted, too: the item's own
            // "enemies in the room" precondition is part of the item's own rule, and an accepted use
            // that then creates nothing would be an item consumed for no entity.  The room and the
            // prefab come from the authority's own dungeon and its own copy of the item.
            if (profile == ActiveProfileSummon)
            {
                pendingSummonPrefab = null;
                pendingSummonRoom = null;
                SpawnObjectPlayerItem summon = item as SpawnObjectPlayerItem;
                GameObject prefab = SummonEntityPrefab(summon);
                GameManager gmSummon = GameManager.HasInstance ? GameManager.Instance : null;
                RoomHandler room = gmSummon != null && gmSummon.Dungeon != null && gmSummon.Dungeon.data != null
                    ? gmSummon.Dungeon.data.GetAbsoluteRoomFromPosition(origin.ToIntVector2()) : null;
                if (prefab == null || room == null)
                {
                    activeItemSummonRefused++;
                    activeItemUseRejected++;
                    RejectActiveItemUse(connection, itemId, ordinal, profile, requestFlags, point, ActiveItemReasonProfile,
                        prefab == null ? "the item's own spawn prefab is not an entity in this build"
                            : "the initiator is not in a resolvable room");
                    return;
                }
                if (summon != null && summon.RequireEnemiesInRoom
                    && room.GetActiveEnemiesCount(RoomHandler.ActiveEnemyType.All) == 0)
                {
                    activeItemSummonRefused++;
                    activeItemUseRejected++;
                    RejectActiveItemUse(connection, itemId, ordinal, profile, requestFlags, point, ActiveItemReasonProfile,
                        "the initiator's room has no enemies and the item requires one");
                    return;
                }
                pendingSummonPrefab = prefab;
                pendingSummonRoom = room;
            }
            // Profile 9 resolves its cell before the use is accepted, because "the item's own placement
            // rule finds an available cell next to that body" is part of the item's own `CanBeUsed`:
            // accepting a use whose object cannot be created would spend the item for nothing.
            if (profile == ActiveProfileRoomObject)
            {
                pendingRoomObjectCell = null;
                GameManager gmRoom = GameManager.HasInstance ? GameManager.Instance : null;
                RoomHandler room = gmRoom != null && gmRoom.Dungeon != null && gmRoom.Dungeon.data != null
                    ? gmRoom.Dungeon.data.GetAbsoluteRoomFromPosition(origin.ToIntVector2()) : null;
                IntVector2? cell = room != null
                    ? room.GetNearestAvailableCell(point, IntVector2.One, CellTypes.FLOOR) : null;
                if (room == null || !cell.HasValue)
                {
                    activeItemRoomObjectRefused++;
                    activeItemUseRejected++;
                    RejectActiveItemUse(connection, itemId, ordinal, profile, requestFlags, point, ActiveItemReasonProfile,
                        room == null ? "the initiator is not in a resolvable room"
                            : "the item's own placement rule finds no available cell at the reported point");
                    return;
                }
                pendingRoomObjectCell = cell.Value.ToVector2();
            }
            // Profile 10 resolves the item's own destination before the use is accepted, for the same
            // reason profile 7 does: the destination *is* the item's meaning, and the item's own room
            // preconditions are part of its own `CanBeUsed`/`DoEffect`.
            if (profile == ActiveProfileEscapeRope)
            {
                pendingRopeFrom = null;
                pendingRopeTo = null;
                activeItemRopeRule = "none";
                GameManager gmRope = GameManager.HasInstance ? GameManager.Instance : null;
                RoomHandler fromRoom = gmRope != null && gmRope.Dungeon != null && gmRope.Dungeon.data != null
                    ? gmRope.Dungeon.data.GetAbsoluteRoomFromPosition(origin.ToIntVector2()) : null;
                string refusal = RopeRefusalReason(fromRoom);
                RoomHandler toRoom = refusal == null ? ResolveRopeDestination(gmRope, fromRoom) : null;
                if (fromRoom == null || toRoom == null)
                {
                    activeItemRopeRefused++;
                    activeItemUseRejected++;
                    RejectActiveItemUse(connection, itemId, ordinal, profile, requestFlags, point, ActiveItemReasonProfile,
                        refusal != null ? refusal
                            : fromRoom == null ? "the initiator is not in a resolvable room"
                                : "the item's own rule resolves no destination on this floor");
                    return;
                }
                pendingRopeFrom = fromRoom;
                pendingRopeTo = toRoom;
            }
            long rateKey = ActiveItemRateKey(connection.assignedSlot, itemId, profile);
            float allowed;
            if (activeItemNextAllowed.TryGetValue(rateKey, out allowed)
                && Time.unscaledTime < allowed)
            {
                activeItemUseRejected++;
                RejectActiveItemUse(connection, itemId, ordinal, profile, requestFlags, point, ActiveItemReasonBusy,
                    "inside the acceptance interval", detail);
                return;
            }
            Func<byte> roomEffect = null;
            if (profile == ActiveProfileRadialControl || profile == PendingActiveItemRequest.RoomTarget)
            {
                roomEffect = ActiveItemAnswer.prepareRoomEffect(this, connection.assignedSlot, item, origin);
                if (roomEffect == null)
                {
                    activeItemUseRejected++;
                    RejectActiveItemUse(connection, itemId, ordinal, profile, requestFlags, point,
                        ActiveItemReasonProfile, "no eligible target or current room");
                    return;
                }
            }
            MarkActiveItemRetired(connection.assignedSlot, ordinal);
            // Reserve before callbacks. Revival and corpse blast can still prove
            // they did nothing if an earlier use took the last target.
            activeItemNextAllowed[rateKey] = Time.unscaledTime + ActiveItemMinInterval;
            bool needsTarget = profile == ActiveProfileRevive || profile == ActiveProfileCorpseBlast;
            if (!needsTarget) activeItemUseAccepted++;
            // R9.13: the item's own effect is this activation's window.  Everything the game's own
            // damage path credits while this call runs belongs to the initiator's activation; the
            // over-time halves of a family (goop ticks, a summoned entity's shots) run outside it and
            // are not carried, which is stated rather than assumed.
            // The outcome is the answer only if the effect itself completed: a family that threw has
            // performed a part of its work that this process cannot enumerate, so the activation is
            // recorded as unknown and nothing is announced as executed.  It is not turned into a
            // rejection either - the item really was spent and the damage it already dealt stays in
            // the ledger - so no answer claims either outcome.  The client's own bounded retry ends
            // without applying anything, and a retransmission is not executed a second time.
            Vector2 applied;
            bool appliedOk;
            try
            {
                applied = ExecuteAuthoritativeActiveProfile(connection.assignedSlot, itemId, item, profile,
                    effectPoint, origin, ordinal, requestFlags, roomEffect, ref detail, out appliedOk);
            }
            catch (Exception error)
            {
                if (needsTarget) activeItemUseAccepted++;
                ReportActiveItemUnknown(connection, itemId, ordinal, profile, requestFlags, point,
                    "error=" + error.Message, detail);
                return;
            }
            if (needsTarget)
            {
                // Only a definite no-op is refundable. A partial failure took the unknown path above.
                if (!appliedOk)
                {
                    activeItemNextAllowed.Remove(rateKey);
                    activeItemUseRejected++;
                    RejectActiveItemUse(connection, itemId, ordinal, profile, requestFlags, point,
                        ActiveItemReasonProfile, profile == ActiveProfileCorpseBlast
                            ? "no eligible corpse in room" : "no eligible rescuer or revival target");
                    return;
                }
                activeItemUseAccepted++;
            }
            else if (!appliedOk)
            {
                // The profile's own preflight refused (no destination room, no cell, no prefab, no
                // direction) so nothing ran here: the request point must not be announced as the point
                // an effect used.  The activation is spent natively on the initiator's own copy, so the
                // outcome is indeterminate rather than a rejection - nothing is refunded and nothing is
                // claimed.
                ReportActiveItemUnknown(connection, itemId, ordinal, profile, requestFlags, point,
                    "the effect was not applied at any point", detail);
                return;
            }
            activeItemUseExecuted++;
            activeItemUseLast = "profile=" + profile + " item=" + itemId + " ordinal=" + ordinal + " slot="
                + connection.assignedSlot + " point=" + point + " applied=" + applied;
            LogBoth("Active-item use executed: " + activeItemUseLast);
            AnswerActiveItemUse(connection.assignedSlot, connection.incarnationId, itemId, ordinal, profile,
                requestFlags, point, detail, applied, ActiveItemResultExecuted, ActiveItemReasonNone);
            if (profile == ActiveProfileEscape)
            {
                byte destination = (byte)(pendingTeleporterResult & TeleporterDestinationMask);
                if (destination == TeleporterNextFloor || destination == TeleporterSewer || destination == TeleporterCathedral)
                {
                    GameManager manager = GameManager.Instance;
                    Pixelator.Instance.FadeToBlack(0.5f);
                    if (destination == TeleporterNextFloor) manager.DelayedLoadNextLevel(0.5f);
                    else
                    {
                        GameManager.DoMidgameSave(GlobalDungeonData.ValidTilesets.CATHEDRALGEON);
                        manager.DelayedLoadCustomLevel(0.5f, destination == TeleporterSewer ? "tt_sewer" : "tt_cathedral");
                    }
                }
            }
        }

        // One place decides what a spent activation with no provable outcome looks like: counted, recorded
        // as a terminal unknown (so its retransmission is answered indeterminate instead of being run a
        // second time), logged, and delivered through the tracked send so a refused datagram is recovered
        // by the slow re-send.  Neither a success nor a rejection is invented for it.
        private void ReportActiveItemUnknown(Peer connection, int itemId, uint ordinal, byte profile,
            byte requestFlags, Vector2 point, string detail, byte profileDetail)
        {
            activeItemUseUnknown++;
            activeItemUseIndeterminate++;
            activeItemUseLastUnknown = "profile=" + profile + " item=" + itemId + " ordinal=" + ordinal
                + " slot=" + connection.assignedSlot + " " + detail;
            if (profile == ActiveProfileGoopLine)
                RememberActiveItemAnswer(connection.assignedSlot, connection.incarnationId, itemId, ordinal,
                    profile, requestFlags, point, point, ActiveItemResultExecuted, ActiveItemReasonNone, true, profileDetail);
            else
                RememberActiveItemAnswer(connection.assignedSlot, connection.incarnationId, itemId, ordinal,
                    profile, requestFlags, point, point, ActiveItemResultExecuted, ActiveItemReasonNone, true);
            LogBoth("Active-item execution outcome is indeterminate (the damage it already dealt is still"
                + " credited and no answer claims it ran): " + activeItemUseLastUnknown);
            // The terminal unknown goes out through the same tracked delivery as every other outcome,
            // so a refused send or a lost datagram is recovered by the slow re-send and the record is
            // released as soon as its initiator confirms it received the unknown.
            Dictionary<uint, ActiveItemAnswer> unknownTable =
                ActiveItemAnswerTable(connection.assignedSlot, connection.incarnationId);
            ActiveItemAnswer unknownEntry;
            if (unknownTable.TryGetValue(ordinal, out unknownEntry))
                SendActiveItemAnswerToConsumers(unknownEntry, ordinal);
            else
                AnswerActiveItemIndeterminate(connection, itemId, ordinal, profile, point);
        }

        // The item's own reach for the profile in question, read from the same fields the native code
        // uses (never from the wire).
        private float ActiveItemReach(PlayerItem item, byte profile)
        {
            if (profile == ActiveProfileStrike || profile == ActiveProfileGoopCircle)
            {
                TargetedAttackPlayerItem targeted = item as TargetedAttackPlayerItem;
                return targeted != null ? targeted.maxDistance + 1f : 0f;
            }
            // The native line starts exactly startDistance in front of the user, so that is the whole
            // reach of the point the request carries; the line's own length stays the item's business.
            DirectionalAttackActiveItem directional = item as DirectionalAttackActiveItem;
            if (directional != null) return directional.startDistance + 1f;
            // The shield and heal profiles are slot-scoped (see ActiveItemNoReachCheck): their centre is
            // the initiator's own body, so the reported point carries no meaning to check; everything
            // else here is a body-centred report and only the slack of the replicated pose is allowed.
            if (profile == ActiveProfileShield || profile == ActiveProfileHeal
                || profile == ActiveProfileEscape || profile == ActiveProfileSummon
                || profile == ActiveProfileCorpseBlast || profile == ActiveProfileRevive
                || profile == ActiveProfileDrill || profile == ActiveProfileCheeseWheel)
                return ActiveItemNoReachCheck;
            return 2f;
        }

        private void RejectActiveItemUse(Peer connection, int itemId, uint ordinal, byte profile, byte flags,
            Vector2 requestPoint, byte reason, string detail, byte profileDetail = 0)
        {
            activeItemUseLastReject = "profile=" + profile + " item=" + itemId + " ordinal=" + ordinal
                + " reason=" + reason + " [" + detail + "]";
            LogBoth("Active-item use rejected: " + activeItemUseLastReject);
            AnswerActiveItemUse(connection.assignedSlot, connection.incarnationId, itemId, ordinal, profile,
                flags, requestPoint, profileDetail, requestPoint, ActiveItemResultRejected, reason);
        }

        // Compact the registry before any effect callback can append new corpses. Survivors
        // and selected targets both retain their original order; the only trim is at the tail.
        private void CollectCorpseBlastTargets(List<GameObject> corpses, RoomHandler room)
        {
            corpseBlastScratch.Clear();
            int keep = 0;
            for (int i = 0; i < corpses.Count; i++)
            {
                GameObject corpse = corpses[i];
                if (corpse != null && corpse.GetComponent<tk2dBaseSprite>() != null
                    && corpse.transform.position.GetAbsoluteRoom() == room)
                {
                    corpseBlastScratch.Add(corpse);
                    continue;
                }
                if (i != keep) corpses[keep] = corpse;
                keep++;
            }
            if (keep < corpses.Count) corpses.RemoveRange(keep, corpses.Count - keep);
        }

        // 主机侧：把原生 `DoEffect` 的循环照做到**自己那份**注册表上（房间由发起者的复制位置解析），
        // 并且比原生多一步——把尸体从 `AllCorpses` 里摘掉再销毁。原生只 `Destroy`，注册表里会
        // 留一个已销毁条目（§11.71 记过这是原生行为）；这里由我们控制这条路径，摘干净之后
        // "绑定的那一具没了"就立刻成为 §11.69 那套移除广播的依据。
        private int ExplodeCorpsesInRoom(CorpseExplodeActiveItem blast, Vector2 origin, int slot,
            byte requestFlags)
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            RoomHandler room = gm != null && gm.Dungeon != null && gm.Dungeon.data != null
                ? gm.Dungeon.data.GetAbsoluteRoomFromPosition(origin.ToIntVector2()) : null;
            if (room == null || blast == null || blast.CorpseExplosionData == null) return 0;
            CollectCorpseBlastTargets(StaticReferenceManager.AllCorpses, room);
            int exploded = 0;
            Exception firstFailure = null;
            // 三个列表是**一份**逐点记录，必须一起清：只清位置而留下上一炸的 flags/direction，
            // 下一次发送就会按同一个下标读到**上一次**的协同标志（实测 `r1-20260918-005840-611`：
            // 第一次按键（无协同）留下 flags=0，第二次按键权威端 `bullets=1 shields=1`、
            // `fxSent` 也发了，客户端 `fxPlayed` 2→3 说明消息确实到了，但 `presentedBullets=
            // presentedShields=0`——收到的是上一次那份 0 标志）。
            corpseBlastPoints.Clear();
            corpseBlastFlags.Clear();
            corpseBlastDirections.Clear();
            for (int i = 0; i < corpseBlastScratch.Count; i++)
            {
                GameObject corpse = corpseBlastScratch[i];
                tk2dBaseSprite sprite = corpse.GetComponent<tk2dBaseSprite>();
                Vector2 center = sprite != null ? sprite.WorldCenter : (Vector2)corpse.transform.position;
                // R10（计划 13.5「交互尸体」的协同分支，§11.74 记过"仍不带"）：原生
                // `CorpseExplodeActiveItem.DoEffect` 在每一具尸体上还跑两个协同分支
                // （`decompiled/CorpseExplodeActiveItem.cs:62-74`）：
                //   * `CORPSE_EXPLOSHOOT`：朝**最近的一个敌人**补射一发（`FireBullet`，
                //     伤害归权威端）；
                //   * `CRISIS_ROCK`：在尸体位置放一个护盾物件（`ShieldForCrisisStoneSynergy`）。
                // 两个都是玩法，所以由**权威端**照原生跑；表现那一半由 `SendCorpseBlastFx`
                // 把"这一具补射了/放了护盾"连同方向送到各端。
                // 判据本身不是权威端能自己算的：原生问的是 `user.HasActiveBonusSynergy(...)`，而
                // `user` 的背包只在发起者自己的进程里（权威端这边 `item` 是数据库模板，
                // `LastOwner` 是空的——§11.84 实测），所以结论由发起端上报、权威端照它跑玩法。
                byte synergyFlags = 0;
                Vector2 bulletDirection = Vector2.zero;
                // 补射的发射者：原生 `FireBullet` 用 `LastOwner` 做 `SetOwnerSafe`（击杀归属）。权威端
                // 只在自己就是发起者时才有这个 PlayerController（`AllPlayers` 从不含联机玩家），
                // 远端补射没有可挂的原生玩家；尸体爆炸则由 HandleExplosion 的协程单独保留发起者。
                PlayerController shooter = slot == 0 ? GameManager.Instance.PrimaryPlayer : null;
                try
                {
                    if ((requestFlags & CorpseBlastRequestShoot) != 0)
                    {
                        float nearestDistance = -1f;
                        AIActor nearest = room.GetNearestEnemy(center, out nearestDistance);
                        if (nearest != null)
                        {
                            bulletDirection = nearest.CenterPosition - center;
                            FireCorpseSynergyBullet(blast, center, bulletDirection, shooter);
                            synergyFlags |= CorpseBlastFxFlagBullet;
                            corpseBlastSynergyBullets++;
                        }
                    }
                }
                catch (Exception error) { LogBoth("Corpse blast shoot synergy failed: " + error.Message); }
                try
                {
                    if ((requestFlags & CorpseBlastRequestShield) != 0)
                    {
                        if (blast.ShieldForCrisisStoneSynergy == null)
                        {
                            corpseBlastSynergyShieldMissing++;
                        }
                        else
                        {
                            UnityEngine.Object.Instantiate(blast.ShieldForCrisisStoneSynergy,
                                (Vector3)center, Quaternion.identity);
                            synergyFlags |= CorpseBlastFxFlagShield;
                            corpseBlastSynergyShields++;
                        }
                    }
                }
                catch (Exception error) { LogBoth("Corpse blast shield synergy failed: " + error.Message); }
                corpseBlastPoints.Add(center);
                corpseBlastFlags.Add(synergyFlags);
                corpseBlastDirections.Add(bulletDirection);
                try
                {
                    Exploder.Explode((Vector3)center, blast.CorpseExplosionData, Vector2.zero, null, true);
                    exploded++;
                }
                catch (Exception error)
                {
                    // All targets are already detached. Finish the batch before reporting Unknown.
                    if (firstFailure == null) firstFailure = error;
                }
                try { SpawnManager.Despawn(corpse); } catch (Exception) { UnityEngine.Object.Destroy(corpse); }
            }
            int failed = corpseBlastScratch.Count - exploded;
            activeItemCorpseBlastExploded += exploded;
            corpseBlastScratch.Clear();
            if (firstFailure != null)
            {
                corpseBlastPoints.Clear();
                corpseBlastFlags.Clear();
                corpseBlastDirections.Clear();
                throw new InvalidOperationException("Corpse blast failed on " + failed + " target(s): "
                    + firstFailure.Message, firstFailure);
            }
            return exploded;
        }
        // 接收端：把补射那一发**当表现**造出来（同一串原生调用，然后把碰撞与伤害都关掉）。
        // 造的是同一发原生子弹，所以外观/速度/轨迹与权威端一致；不同的是它在这端不再改任何状态。
        private bool PresentCorpseSynergyBullet(CorpseExplodeActiveItem blast, Vector2 point,
            Vector2 direction)
        {
            try
            {
                AIBulletBank bank = blast.GetComponent<AIBulletBank>();
                if (bank == null) return false;
                GameObject bullet = bank.CreateProjectileFromBank((Vector3)point,
                    BraveMathCollege.Atan2Degrees(direction), "default");
                if (bullet == null) return false;
                Projectile projectile = bullet.GetComponent<Projectile>();
                if (projectile != null)
                {
                    // 纯表现：不打玩家、不打敌人、不撞地形——它只按同样的方向飞出去给这一端看。
                    projectile.collidesWithPlayer = false;
                    projectile.collidesWithEnemies = false;
                    if (projectile.specRigidbody != null)
                        projectile.specRigidbody.CollideWithTileMap = false;
                }
                return true;
            }
            catch (Exception) { return false; }
        }

        // 权威端：照原生 `CorpseExplodeActiveItem.FireBullet` 的同一串调用补射一发
        // （`decompiled/CorpseExplodeActiveItem.cs:100-115`）：从尸体的 `AIBulletBank` 取弹、
        // 设成不打玩家只打敌人、并把发射者记成道具持有者。伤害因此只发生在权威端。
        private void FireCorpseSynergyBullet(CorpseExplodeActiveItem blast, Vector2 shootPoint,
            Vector2 direction, PlayerController owner)
        {
            AIBulletBank bank = blast.GetComponent<AIBulletBank>();
            if (bank == null)
            {
                corpseBlastSynergyBankMissing++;
                return;
            }
            GameObject bullet = bank.CreateProjectileFromBank((Vector3)shootPoint,
                BraveMathCollege.Atan2Degrees(direction), "default");
            if (bullet == null) return;
            Projectile projectile = bullet.GetComponent<Projectile>();
            if (projectile == null) return;
            projectile.collidesWithPlayer = false;
            projectile.collidesWithEnemies = true;
            // 原生还做三件事，但它们都要一个 `PlayerController`：`SetOwnerSafe`、`SetNewShooter` 与
            // "忽略敌方子弹阻挡层"。权威端手上只有发起者 slot 是 0（自己）时才有这个对象，其余
            // 情况这三步挂不上去——补射照样飞、照样伤敌人，只是不记在谁的账上。这个差额单独计数。
            if (owner == null)
            {
                corpseBlastSynergyUnattributed++;
                return;
            }
            projectile.SetOwnerSafe(owner, owner.ActorName);
            projectile.SetNewShooter(owner.specRigidbody);
            projectile.specRigidbody.AddCollisionLayerIgnoreOverride(
                CollisionMask.LayerToMask(CollisionLayer.EnemyBulletBlocker));
        }

        // 主机：把这一炸的位置列表广播给所有端（表现用；接收端不重放伤害）。
        private void SendCorpseBlastFx(int itemId)
        {
            if (corpseBlastPoints.Count == 0) return;
            int wireId = ActiveItemWireId(itemId);
            if (wireId < 0) return;
            int start = 0;
            while (start < corpseBlastPoints.Count)
            {
                int count = Math.Min(CorpseBlastFxMaxPoints, corpseBlastPoints.Count - start);
                byte[] packet = new byte[CorpseBlastFxHeader + count * CorpseBlastFxPointSize];
                StatsBytes bits = new StatsBytes { U32 = WireProtocol.Magic };
                bits.Put32(packet, 0);
                packet[4] = MsgCorpseBlastFx;
                packet[6] = (byte)count;
                packet[7] = ProtocolRevision;
                bits.I32 = wireId;
                bits.Put32(packet, 8);
                for (int i = 0; i < count; i++)
                {
                    Vector2 point = corpseBlastPoints[start + i];
                    int at = CorpseBlastFxHeader + i * CorpseBlastFxPointSize;
                    bits.U16 = unchecked((ushort)QuantiseCorpsePosition(point.x));
                    bits.Put16(packet, at);
                    bits.U16 = unchecked((ushort)QuantiseCorpsePosition(point.y));
                    bits.Put16(packet, at + 2);
                    Vector2 direction = start + i < corpseBlastDirections.Count
                        ? corpseBlastDirections[start + i] : Vector2.zero;
                    bits.U16 = unchecked((ushort)QuantiseCorpseDirection(direction.x));
                    bits.Put16(packet, at + 4);
                    bits.U16 = unchecked((ushort)QuantiseCorpseDirection(direction.y));
                    bits.Put16(packet, at + 6);
                    packet[at + 8] = start + i < corpseBlastFlags.Count
                        ? corpseBlastFlags[start + i] : (byte)0;
                    packet[at + 9] = 0;
                    packet[at + 10] = 0;
                    packet[at + 11] = 0;
                }
                BroadcastWorldPacket(packet);
                corpseBlastFxSent += count;
                start += count;
            }
        }

        // 接收端：只重放表现。用的是那件道具自己的 `CorpseExplosionData.effect` 预制体
        // （原生 `Exploder` 生成的就是它，见 `decompiled/Exploder.cs:505`）与它自己的震屏设置，
        // **不跑 `Exploder`**，因此没有伤害、推力或破坏。
        private void HandleCorpseBlastFx(byte[] data)
        {
            int count = data[6];
            if (count <= 0 || data.Length < CorpseBlastFxHeader + count * CorpseBlastFxPointSize)
            {
                corpseBlastFxInvalid++;
                return;
            }
            CorpseExplodeActiveItem blast = ReadActiveItem(BitConverter.ToInt32(data, 8)) as CorpseExplodeActiveItem;
            ExplosionData fx = blast != null ? blast.CorpseExplosionData : null;
            if (fx == null) { corpseBlastFxInvalid++; return; }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            for (int i = 0; i < count; i++)
            {
                int off = CorpseBlastFxHeader + i * CorpseBlastFxPointSize;
                Vector2 point = new Vector2(BitConverter.ToInt16(data, off) / CorpsePositionScale,
                    BitConverter.ToInt16(data, off + 2) / CorpsePositionScale);
                if (!IsFinite(point.x) || !IsFinite(point.y)) { corpseBlastFxInvalid++; continue; }
                Vector2 direction = new Vector2(BitConverter.ToInt16(data, off + 4) / 100f,
                    BitConverter.ToInt16(data, off + 6) / 100f);
                byte flags = data[off + 8];
                try
                {
                    if (fx.effect != null)
                        SpawnManager.SpawnVFX(fx.effect, (Vector3)point, Quaternion.identity);
                    // #20261129-9: Remote teammate corpse-explosion replay should not shake other players' cameras.
                    // 协同分支的**表现**那一半（伤害与玩法已经在权威端发生）：
                    //   * 护盾：在本端放一份同样的物件（静态防御物，客户端不跑伤害结算）；
                    //   * 补射：在本端照同一串原生调用造一发，但**立刻改成纯表现**——不打玩家、
                    //     不打敌人、无伤害，只让它按同样的方向飞出去（各端看到的是同一道弹道）。
                    if ((flags & CorpseBlastFxFlagShield) != 0 && blast != null
                        && blast.ShieldForCrisisStoneSynergy != null)
                    {
                        UnityEngine.Object.Instantiate(blast.ShieldForCrisisStoneSynergy,
                            (Vector3)point, Quaternion.identity);
                        corpseBlastSynergyShieldsPresented++;
                    }
                    if ((flags & CorpseBlastFxFlagBullet) != 0 && blast != null
                        && IsFinite(direction.x) && IsFinite(direction.y)
                        && (direction.sqrMagnitude > 0.0001f))
                    {
                        if (PresentCorpseSynergyBullet(blast, point, direction))
                            corpseBlastSynergyBulletsPresented++;
                    }
                    corpseBlastFxPlayed++;
                }
                catch (Exception error)
                {
                    corpseBlastFxInvalid++;
                    LogBoth("Corpse blast presentation failed: " + error.Message);
                }
            }
        }


        // The authoritative gameplay: the item's own data and the game's own call, on the host, once
        // per accepted use.  Returns the point the effect really used and reports through `applied`
        // whether any effect ran at all: a preflight that refuses (no destination room, no cell, no
        // prefab, no direction) has not applied anything, and neither has a family that threw.  The
        // caller must not announce an outcome for a profile that did not apply - a refusal is not an
        // "executed at the request point".
        private Vector2 ExecuteAuthoritativeActiveProfile(int slot, int itemId, PlayerItem item, byte profile,
            Vector2 point, Vector2 origin, uint ordinal, byte requestFlags, Func<byte> roomEffect,
            ref byte detail, out bool applied)
        {
            applied = true;
            if (profile == ActiveProfileRevive)
            {
                applied = ExecuteCookieRevival(origin, slot);
                return origin;
            }
            // R11（计划 14.1）：这一整段就是"权威端替 slot 跑了一次激活"。同步产生的原生伤害
            // （爆炸、打击、护盾/补射……）因此有**显式因果**：`BeforeEnemyDamage` 先看这里，
            // 再退回那条"最近 4 秒谁按过 Blank"的窗口启发式。try/finally 保证异常路径也复位，
            // 否则一次抛出的激活会把后面所有伤害都记到它头上。
            int previousEffectSlot = applyingEffectSlot;
            string previousEffectCause = applyingEffectCause;
            applyingEffectSlot = slot;
            applyingEffectCause = "profile=" + profile + " item=" + itemId + " ordinal=" + ordinal;
            try
            {
                if (profile == ActiveProfileDrill)
                {
                    StartRequestedDrill((PaydayDrillItem)item, pendingDrillRequestChest);
                    return point;
                }
                if (profile == ActiveProfileStrike)
                {
                    TargetedAttackPlayerItem targeted = (TargetedAttackPlayerItem)item;
                    Exploder.Explode(point, targeted.strikeExplosionData, Vector2.zero);
                    activeItemStrikeAccepted++;
                    return point;
                }
                if (profile == ActiveProfileGoopCircle)
                {
                    TargetedAttackPlayerItem targeted = (TargetedAttackPlayerItem)item;
                    DeadlyDeadlyGoopManager manager =
                        DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(targeted.goopDefinition);
                    RunWithFriendlyGoopAuthor(() => manager.TimedAddGoopCircle(point, targeted.goopRadius, 1f));
                    activeItemGoopCircleAccepted++;
                    return point;
                }
                // The validated input for profile 3 is a unit vector, not a position.
                if (profile == ActiveProfileGoopLine)
                {
                    DirectionalAttackActiveItem directional = (DirectionalAttackActiveItem)item;
                    Vector2 direction = point;
                    Vector2 start = origin + direction * directional.startDistance;
                    Vector2 end = start + direction * directional.attackLength;
                    DeadlyDeadlyGoopManager lineManager =
                        DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(directional.goopDefinition);
                    RunWithFriendlyGoopAuthor(() => lineManager.TimedAddGoopLine(start, end, directional.barrageRadius, 1f));
                    activeItemGoopLineAccepted++;
                    return start;
                }
                if (roomEffect != null)
                {
                    detail = roomEffect();
                    return point;
                }
            // Profile 5: the shield window.  The host does not run the owner's shield (that is the
            // owner's own native behaviour); what it needs is the window, so its own projectiles stop
            // at that body - measured on the previous candidate as a projectile that passed through the
            // shielded player and died on the floor instead.
            if (profile == ActiveProfileShield)
            {
                ActiveShieldItem shield = (ActiveShieldItem)item;
                ApplyActiveItemShieldWindow(slot, ordinal, BraveTime.ScaledTimeSinceStartup + shield.MaxShieldTime);
                activeItemShieldAccepted++;
                LogBoth("Authoritative shield window for " + itemId + " on slot " + slot + " until +"
                    + shield.MaxShieldTime + "s at " + origin);
                return point;
            }
            if (profile == ActiveProfileCheeseWheel)
            {
                CheeseWheelItem cw = (CheeseWheelItem)item;
                float leaseSeconds = (cw.duration > 1f ? cw.duration : 1f) + CheeseWheelLeaseSlackSeconds;
                CheeseWheelLease lease;
                if (!cheeseWheelLeases.TryGetValue(slot, out lease) || lease.sessionEpoch != sessionEpoch)
                {
                    lease = new CheeseWheelLease();
                    cheeseWheelLeases[slot] = lease;
                }
                lease.sessionEpoch = sessionEpoch;
                lease.ordinal = ordinal;
                lease.expiresAt = Time.unscaledTime + leaseSeconds;
                FlushPendingCheeseEatsForSlot(slot, lease);
                return point;
            }
            // Profile 6: the heal's own "every player" rule, applied here to the host's own body (the
            // initiator is a client, so nothing has healed the host's player yet) and announced so that
            // every other process applies the same rule to its own body.  The amount is the item's own
            // field resolved in this process's database; the wire still carries no strength value.
            // Profile 7: the authority picked the destination in the preflight (this branch consumes
            // what it resolved), answers with the room's own base position and runs the item's world
            // half here - the escape's own room reset and the projectile clear are world effects, and a
            // client that runs them only changes its own world.
            if (profile == ActiveProfileEscape)
            {
                RoomHandler from = pendingEscapeFrom;
                RoomHandler to = pendingEscapeTo;
                pendingEscapeFrom = null;
                pendingEscapeTo = null;
                byte destination = (byte)(pendingTeleporterResult & TeleporterDestinationMask);
                if (destination == TeleporterEye)
                {
                    to = CreateTeleporterEyeRoom();
                }
                activeItemEscapeAccepted++;
                if (to == null) return origin;
                activeItemEscapeAuthorityRoom = new Vector2(to.area.basePosition.x, to.area.basePosition.y);
                activeItemEscapeDestination = "slot=" + slot + " from=" + from.area.basePosition
                    + " to=" + to.area.basePosition + " name=" + RoomName(to);
                LogBoth("Authoritative escape for " + itemId + " on slot " + slot + ": "
                    + activeItemEscapeDestination);
                if (destination == TeleporterRoom)
                {
                    to.EnsureUpstreamLocksUnlocked();
                    if (to.IsSecretRoom && to.secretRoomManager != null && to.secretRoomManager.doorObjects.Count > 0)
                        to.secretRoomManager.doorObjects[0].BreakOpen();
                    StartCoroutine(HostEscapeWorldHalf(from, to, slot, ordinal, delegate {
                        StartCoroutine(TeleporterRemoteTelefrag((TeleporterPrototypeItem)item, to, slot, ordinal,
                            (requestFlags & TeleporterSynergy) != 0));
                    }));
                }
                return new Vector2(to.area.basePosition.x, to.area.basePosition.y);
            }
            if (profile == ActiveProfileHeal)
            {
                HealPlayerItem heal = (HealPlayerItem)item;
                activeItemHealAccepted++;
                LogBoth("Authoritative heal for " + itemId + " on slot " + slot + " +" + heal.healingAmount
                    + " (the item's own every-player rule)");
                ApplyHealOnThisProcess(heal, slot, ordinal);
                return point;
            }
            // Profile 8: the entity itself.  Created from the item's own prefab field at the authority's
            // own view of the initiator's body, with the game's own `Instantiate`, so the prefab's whole
            // native behaviour comes up on the authority: its controller runs, its AI engages, and its
            // own lifetime rules - the portable turret's timed undeploy and its room-clear hook - decide
            // when it ends.  Two substitutions are stated rather than faked: the item's toss (its
            // velocity comes from the owner's aim, which is not replicated) is replaced by placing the
            // entity at the body, and the entity's own `sourcePlayer` stays null for a remote owner
            // because the host has no PlayerController for a ghost - so the turret fights with its own
            // base numbers and no owner-only damage modifiers are invented from the host's own stats.
            if (profile == ActiveProfileSummon)
            {
                SpawnObjectPlayerItem spawn = (SpawnObjectPlayerItem)item;
                GameObject prefab = pendingSummonPrefab;
                RoomHandler room = pendingSummonRoom;
                pendingSummonPrefab = null;
                pendingSummonRoom = null;
                if (prefab == null || room == null)
                {
                    LogBoth("Authoritative summon for " + itemId + " on slot " + slot
                        + " has no prefab or room; not applied");
                    applied = false;
                    return origin;
                }
                Vector2 at = origin;
                GameObject entity = UnityEngine.Object.Instantiate(prefab, at, Quaternion.identity);
                AIActor actor = entity.GetComponent<AIActor>();
                if (actor == null) actor = entity.GetComponentInChildren<AIActor>(true);
                float lifetime = 0f;
                PortableTurretController turret = entity.GetComponentInChildren<PortableTurretController>(true);
                if (turret != null) lifetime = turret.maxDuration;
                SummonedEntity record = new SummonedEntity();
                record.entity = entity;
                record.slot = slot;
                record.itemId = itemId;
                record.ordinal = ordinal;
                record.guid = actor != null && !string.IsNullOrEmpty(actor.EnemyGuid) ? actor.EnemyGuid
                    : spawn.enemyGuidToSpawn;
                record.at = at;
                record.floor = hostFloorCounter;
                record.lifetime = lifetime;
                summonedEntities.Add(record);
                activeItemSummonAccepted++;
                activeItemSummonSlot = slot;
                activeItemSummonAt = at;
                activeItemSummonGuid = string.IsNullOrEmpty(record.guid) ? "none" : record.guid;
                activeItemSummonLifetime = lifetime;
                activeItemSummonFacts = "item=" + itemId + " name=" + spawn.name + " guid="
                    + activeItemSummonGuid + " prefab=" + prefab.name + " at=" + at + " room="
                    + RoomName(room) + " requireEnemies=" + spawn.RequireEnemiesInRoom + " toss="
                    + spawn.tossForce + " lifetime=" + lifetime;
                LogBoth("Authoritative summon for " + itemId + " on slot " + slot + ": " + activeItemSummonFacts);
                return at;
            }
            // Profile 9: the room object itself, created on the authority at the cell the item's own
            // placement rule resolves there, and published through the environment contract that already
            // owns its flips and breaks.  No owner-only state is invented: the object is the item's own
            // prefab with the item's own setup calls, and everything that happens to it afterwards is
            // the existing contract's business.
            if (profile == ActiveProfileRoomObject)
            {
                FoldingTableItem folding = (FoldingTableItem)item;
                Vector2? cell = pendingRoomObjectCell;
                pendingRoomObjectCell = null;
                if (!cell.HasValue || folding.TableToSpawn == null)
                {
                    LogBoth("Authoritative room object for " + itemId + " on slot " + slot
                        + " has no cell or prefab; not applied");
                    applied = false;
                    return origin;
                }
                FlippableCover cover = SpawnFoldingTableAuthoritative(cell.Value, folding);
                if (cover == null)
                {
                    activeItemRoomObjectRefused++;
                    LogBoth("Authoritative room object for " + itemId + " on slot " + slot
                        + " could not be created at " + cell.Value);
                    applied = false;
                    return origin;
                }
                activeItemRoomObjectAccepted++;
                activeItemRoomObjectSlot = slot;
                activeItemRoomObjectAt = cover.transform.position;
                activeItemRoomObjectFacts = "item=" + itemId + " name=" + folding.name + " prefab="
                    + folding.TableToSpawn.name + " cell=" + cell.Value + " at=" + cover.transform.position
                    + " envId=" + TableId(cover) + " kind=" + EnvironmentTableSpawn;
                LogBoth("Authoritative room object for " + itemId + " on slot " + slot + ": "
                    + activeItemRoomObjectFacts);
                return cover.transform.position;
            }
            // Profile 10: the escape rope.  The destination and the rule that produced it come from the
            // preflight (the item's own shop walk, and the native fallback the item's own null target
            // would have reached); the world half - the reset of the room the escape leaves - runs here,
            // on the authority, and the answer carries the room's own base position for the initiator's
            // body, exactly as the teleport profile's answer does.
            if (profile == ActiveProfileEscapeRope)
            {
                RoomHandler from = pendingRopeFrom;
                RoomHandler to = pendingRopeTo;
                pendingRopeFrom = null;
                pendingRopeTo = null;
                if (from == null || to == null)
                {
                    LogBoth("Authoritative escape rope for " + itemId + " on slot " + slot
                        + " has no destination room; not applied");
                    applied = false;
                    return origin;
                }
                activeItemRopeAccepted++;
                activeItemRopeAuthorityRoom = new Vector2(to.area.basePosition.x, to.area.basePosition.y);
                activeItemRopeDestination = "slot=" + slot + " from=" + from.area.basePosition
                    + " to=" + to.area.basePosition + " name=" + RoomName(to) + " rule=" + activeItemRopeRule;
                LogBoth("Authoritative escape rope for " + itemId + " on slot " + slot + ": "
                    + activeItemRopeDestination);
                StartCoroutine(HostRopeWorldHalf(from, to, slot, ordinal));
                return activeItemRopeAuthorityRoom;
            }
            // Profile 11: the corpse blast.  The authority runs the item's own rule over **its own**
            // registry - every corpse of the initiator's room explodes with the item's own
            // `CorpseExplosionData` and is destroyed - so the world has one decision and one set of
            // corpses.  The clients' copies disappear through the existing removal broadcast
            // (MsgCorpseRemove, the tombstone resend of §11.69) instead of each client eating its own.
            // The item's own two synergy branches (`CorpseExplodeActiveItem.cs:62,71`) run here too,
            // but their predicate is a fact of the *initiator's* inventory and arrives as
            // `requestFlags` (see `ActiveItemRequestFlagsOffset`).
            if (profile == ActiveProfileCorpseBlast)
            {
                CorpseExplodeActiveItem blast = (CorpseExplodeActiveItem)item;
                int exploded = ExplodeCorpsesInRoom(blast, origin, slot, requestFlags);
                if (exploded == 0)
                {
                    applied = false;
                    return origin;
                }
                SendCorpseBlastFx(itemId);
                activeItemCorpseBlastAccepted++;
                LogBoth("Authoritative corpse blast for " + itemId + " on slot " + slot + " at " + origin
                    + " exploded=" + exploded + " synergyFlags=" + requestFlags);
                return origin;
            }
            // Unreachable through the accept path (the profile is checked against the item's own
            // capabilities first), and deliberately not a silent fall-through: a profile with no
            // authoritative implementation must not accidentally do one of the implemented ones.
            activeItemUseInvalid++;
            LogBoth("Authoritative active profile " + profile + " for " + itemId + " on slot " + slot
                + " has no implementation");
            applied = false;
            return origin;
            }
            catch (Exception error)
            {
                activeItemUseInvalid++;
                // An exception after removal or FX is not an empty registry.
                if (profile == ActiveProfileCorpseBlast) throw;
                LogBoth("Authoritative active profile " + profile + " for " + itemId + " on slot " + slot
                    + " failed: " + error.Message);
                applied = false;
                return point;
            }
            finally
            {
                applyingEffectSlot = previousEffectSlot;
                applyingEffectCause = previousEffectCause;
            }
        }

        private string RoomName(RoomHandler room)
        {
            if (room == null || room.area == null) return "none";
            return room.area.PrototypeRoomName != null ? room.area.PrototypeRoomName : "unnamed";
        }

        private IEnumerator HostEscapeWorldHalf(RoomHandler from, RoomHandler to, int slot, uint ordinal,
            Action onArrived = null)
        {
            Peer owner;
            if (!TryPeerBySlot(slot, out owner)) yield break;
            Guid incarnation = owner.incarnationId;
            int generation = activeItemAnswerGeneration;
            // Admission created the table before starting the effect. Bind to that
            // exact ledger, not a future reuse of the same slot and ordinal.
            Dictionary<uint, ActiveItemAnswer> admitted;
            if (!activeItemAnswers.TryGetValue(incarnation, out admitted)) yield break;
            ActiveItemAnswer pending = null;
            // The answer is recorded just after the effect starts. Its pending bit pins it
            // until both independent proofs arrive, even during a pause or lost receipt.
            yield return null;
            bool arrived = false;
            while (true)
            {
                Dictionary<uint, ActiveItemAnswer> answers;
                ActiveItemAnswer answer;
                if (generation != activeItemAnswerGeneration
                    || !activeItemAnswers.TryGetValue(incarnation, out answers)
                    || !ReferenceEquals(answers, admitted)
                    || !answers.TryGetValue(ordinal, out answer) || !answer.escapeWorldPending
                    || (pending != null && !ReferenceEquals(answer, pending)))
                    yield break;
                pending = answer;
                if (TryPeerBySlot(slot, out owner))
                {
                    if (owner.incarnationId != incarnation) yield break;
                    Vector2 at;
                    // A temporarily unavailable world is not cancellation. Keep
                    // the observed arrival even if the owner has since walked on.
                    var manager = GameManager.Instance;
                    if (manager == null || manager.Dungeon == null || manager.Dungeon.data == null)
                    {
                        yield return null;
                        continue;
                    }
                    if (!arrived && TryCoopPosition(slot, out at) && at != Vector2.zero)
                        arrived = manager.Dungeon.data.GetAbsoluteRoomFromPosition(at.ToIntVector2()) == to;
                    if (arrived && answer.ownerAcked)
                    {
                        // Claim once before any callback can re-enter.
                        answer.escapeWorldPending = false;
                        break;
                    }
                }
                yield return null;
            }
            if (onArrived != null) onArrived();
            bool reset = from != null
                && (from.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear) || !from.EverHadEnemies);
            if (reset)
            {
                try { EscapeWorldReset(from, PlayerController.EscapeSealedRoomStyle.TELEPORTER); }
                catch (Exception error)
                {
                    LogBoth("Escape room reset for " + RoomName(from) + " failed: " + error.Message);
                }
            }
            int cleared = 0;
            ReadOnlyCollection<Projectile> live = EscapeWorldProjectiles(from,
                PlayerController.EscapeSealedRoomStyle.TELEPORTER);
            for (int i = live.Count - 1; i >= 0; i--)
            {
                Projectile projectile = live[i];
                if (projectile == null) continue;
                try { projectile.DieInAir(); cleared++; }
                catch (Exception) { }
            }
            activeItemEscapeWorldHalves++;
            activeItemEscapeProjectilesCleared += cleared;
            LogBoth("Authoritative escape world half for slot " + slot + " ordinal " + ordinal + ": cleared "
                + cleared + " projectile(s), eligible=" + reset + " left=" + RoomName(from)
                + " arrived=" + RoomName(to));
        }

        // The initiator's own body is the only body an escape moves (the item's own rule), so the
        // receiving end resolves the authority's destination room in its own dungeon and uses the same
        // native teleport the item's own code uses.
        private bool ApplyEscapeOnThisProcess(TeleporterPrototypeItem item, Vector2 destinationBase, int initiatorSlot,
            uint ordinal, byte result)
        {
            ulong key = ActiveItemHealKey(initiatorSlot, ordinal);
            if (activeItemEscapeAppliedKeys.Contains(key)) return true;
            if (!IsClient || mySlot != initiatorSlot) return true;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            // Not-ready means exactly that: nothing was applied, so this call proves nothing and the
            // key stays absent - the authority's re-send tries again once the world exists.
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return false;
            PlayerController local = gm.PrimaryPlayer;
            if (local == null || local.healthHaver == null || !local.healthHaver.IsAlive) return false;
            byte destination = (byte)(result & TeleporterDestinationMask);
            TeleporterUse use;
            if (destination != TeleporterRoom && destination != TeleporterEye)
            {
                if (destination != TeleporterNone) PlayRemoteTeleporterEffect(item, local);
                if (teleporterUses.TryGetValue(ordinal, out use) && (result & TeleporterHalfCooldown) != 0 && use.Item != null)
                    use.Item.DidDamage(local, use.DamageCooldown * 0.5f);
                activeItemEscapeAppliedKeys.Add(key);
                if (activeItemEscapeAppliedKeys.Count > ActiveItemHealKeyCapacity)
                    activeItemEscapeAppliedKeys.RemoveAt(0);
                teleporterUses.Remove(ordinal);
                return true;
            }
            IntVector2 wanted = new IntVector2(Mathf.RoundToInt(destinationBase.x),
                Mathf.RoundToInt(destinationBase.y));
            RoomHandler room = null;
            List<RoomHandler> rooms = gm.Dungeon.data.rooms;
            for (int i = 0; i < rooms.Count; i++)
            {
                if (rooms[i] == null || rooms[i].area == null) continue;
                if (rooms[i].area.basePosition.x == wanted.x && rooms[i].area.basePosition.y == wanted.y)
                {
                    room = rooms[i];
                    break;
                }
            }
            if (room == null)
            {
                activeItemUseInvalid++;
                LogBoth("Escape destination " + wanted + " from the authority is not a room in this dungeon");
                return false;
            }
            if (destination == TeleporterEye)
            {
                PlayRemoteTeleporterEffect(item, local);
                AkSoundEngine.PostEvent("Play_OBJ_teleport_depart_01", local.gameObject);
                GameStatsManager.Instance.SetFlag(GungeonFlags.ITEMSPECIFIC_YELLOW_CHAMBER, true);
                StartCoroutine(EnterRemoteTeleporterEye(local, room));
            }
            else
            {
                if (!teleporterUses.TryGetValue(ordinal, out use))
                {
                    use = new TeleporterUse();
                    teleporterUses.Add(ordinal, use);
                }
                use.Player = local;
                teleporterApplyingUse = use;
                try { local.EscapeRoom(PlayerController.EscapeSealedRoomStyle.TELEPORTER, true, room); }
                finally { teleporterApplyingUse = null; }
                if (room.IsSecretRoom && room.secretRoomManager != null && room.secretRoomManager.doorObjects.Count > 0)
                    room.secretRoomManager.doorObjects[0].BreakOpen();
            }
            if (teleporterUses.TryGetValue(ordinal, out use))
            {
                if ((result & TeleporterHalfCooldown) != 0 && use.Item != null)
                    use.Item.DidDamage(local, use.DamageCooldown * 0.5f);
                if (destination != TeleporterRoom) teleporterUses.Remove(ordinal);
            }
            activeItemEscapeAppliedKeys.Add(key);
            if (activeItemEscapeAppliedKeys.Count > ActiveItemHealKeyCapacity)
                activeItemEscapeAppliedKeys.RemoveAt(0);
            activeItemEscapeAppliedRoom = new Vector2(room.area.basePosition.x, room.area.basePosition.y);
            activeItemEscapeApplied++;
            LogBoth("Authoritative escape applied to this process's own body: " + RoomName(room) + " at "
                + destinationBase);
            return true;
        }

        // The escape rope's own refusals, in the item's own order (`CanBeUsed` first, then `DoEffect`),
        // evaluated against the room the initiator's replicated body is in: a room that completely
        // prevents leaving, the rat floor, a hellgeon boss room, and the wild-west entrance - whose
        // branch the item's own `DoEffect` takes *without* escaping, so the profile refuses it rather
        // than teleporting a body the item's own rule never moved.  Null means the item's own rule
        // proceeds.
        private string RopeRefusalReason(RoomHandler from)
        {
            if (from == null) return null;
            if (from.CompletelyPreventLeaving) return "the room completely prevents leaving";
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            Dungeon dungeon = gm != null ? gm.Dungeon : null;
            if (dungeon != null && dungeon.tileIndices != null)
            {
                if (dungeon.tileIndices.tilesetId == GlobalDungeonData.ValidTilesets.RATGEON)
                    return "the item's own rule refuses the rat floor";
                if (dungeon.tileIndices.tilesetId == GlobalDungeonData.ValidTilesets.HELLGEON
                    && from.area != null
                    && from.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS)
                    return "the item's own rule refuses a hellgeon boss room";
            }
            if (from.IsWildWestEntrance)
                return "the item's own rule does not escape from a wild-west entrance";
            return null;
        }

        // The item's own destination rule, resolved on the authority's floor: the first shop room under
        // the floor entrance's grandparent when the floor has one, and otherwise the fallback the native
        // code reaches with a null target - `PlayerController.GetPreviousRoom`, invoked here because it
        // is the game's own private method and the walk belongs to the game - with
        // `Dungeon.data.Entrance` as that method's own last resort.  Which rule answered is kept in
        // `activeItemRopeRule` for the record.
        private RoomHandler ResolveRopeDestination(GameManager gm, RoomHandler from)
        {
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null || from == null) return null;
            DungeonData data = gm.Dungeon.data;
            Transform root = data.Entrance != null && data.Entrance.hierarchyParent != null
                ? data.Entrance.hierarchyParent.parent : null;
            if (root != null)
            {
                BaseShopController[] shops = root.GetComponentsInChildren<BaseShopController>(true);
                if (shops != null && shops.Length > 0 && shops[0] != null)
                {
                    RoomHandler shop = data.GetAbsoluteRoomFromPosition(shops[0].transform.position.IntXY());
                    if (shop != null)
                    {
                        activeItemRopeRule = "shop";
                        return shop;
                    }
                }
            }
            MethodInfo previous = AccessTools.Method(typeof(PlayerController), "GetPreviousRoom");
            PlayerController local = gm.PrimaryPlayer;
            if (previous != null && local != null)
            {
                try
                {
                    RoomHandler room = previous.Invoke(local, new object[] { from }) as RoomHandler;
                    if (room != null)
                    {
                        activeItemRopeRule = "previous";
                        return room;
                    }
                }
                catch (Exception error)
                {
                    LogBoth("Escape-rope previous-room resolution failed: " + error.Message);
                }
            }
            activeItemRopeRule = "entrance";
            return data.Entrance;
        }

        private IEnumerator HostRopeWorldHalf(RoomHandler from, RoomHandler to, int slot, uint ordinal)
        {
            // Snapshot values now, before the first MoveNext. A connection can
            // be rebound in place, and remotePlayers owns a separate pose record.
            Peer owner;
            bool found = TryPeerBySlot(slot, out owner);
            return AwaitRopeArrival(from, to, slot, ordinal, activeItemAnswerGeneration, sessionEpoch,
                found ? owner.incarnationId : Guid.Empty, found ? owner.originBinding : 0u);
        }

        private bool RopeOwnerCurrent(int slot, Guid incarnation, uint binding)
        {
            Peer owner, pose;
            Guid admitted;
            return incarnation != Guid.Empty && binding != 0u
                && activeItemAnswerIncarnation.TryGetValue(slot, out admitted) && admitted == incarnation
                && TryPeerBySlot(slot, out owner) && owner.incarnationId == incarnation
                && owner.originBinding == binding
                && remotePlayers.TryGetValue(slot, out pose) && pose != null && pose.originBinding == binding
                && RemoteIdentityAdmitted(slot, binding, pose);
        }

        private IEnumerator AwaitRopeArrival(RoomHandler from, RoomHandler to, int slot, uint ordinal,
            int generation, uint epoch, Guid incarnation, uint binding)
        {
            float deadline = Time.unscaledTime + 6f;
            bool arrived = false;
            while (Time.unscaledTime < deadline)
            {
                GameManager manager = GameManager.Instance;
                if (!sessionStarted || generation != activeItemAnswerGeneration || epoch != sessionEpoch
                    || manager == null || manager.Dungeon == null || manager.Dungeon.data == null
                    || !RopeOwnerCurrent(slot, incarnation, binding)) yield break;
                Vector2 at;
                if (TryCoopPosition(slot, out at) && at != Vector2.zero)
                {
                    RoomHandler now = GameManager.Instance.Dungeon.data
                        .GetAbsoluteRoomFromPosition(at.ToIntVector2());
                    if (now == to) { arrived = true; break; }
                }
                yield return null;
            }
            if (!arrived) yield break;
            GameManager landedManager = GameManager.Instance;
            arrived = sessionStarted && generation == activeItemAnswerGeneration && epoch == sessionEpoch
                && landedManager != null && landedManager.Dungeon != null && landedManager.Dungeon.data != null;
            if (!arrived || !RopeOwnerCurrent(slot, incarnation, binding)) yield break;
            bool eligible = from != null
                && from != GameManager.Instance.Dungeon.data.Entrance
                && (from.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear) || !from.EverHadEnemies);
            if (eligible)
            {
                try { EscapeWorldReset(from, PlayerController.EscapeSealedRoomStyle.ESCAPE_SPIN); }
                catch (Exception error)
                {
                    LogBoth("Escape-rope room reset for " + RoomName(from) + " failed: " + error.Message);
                }
            }
            // Reset may run game callbacks that retire the original seat.
            if (!RopeOwnerCurrent(slot, incarnation, binding)) yield break;
            ReadOnlyCollection<Projectile> live = EscapeWorldProjectiles(from,
                PlayerController.EscapeSealedRoomStyle.ESCAPE_SPIN);
            for (int index = live.Count - 1; index >= 0; index--)
                if (live[index] != null) live[index].DieInAir();
            activeItemRopeWorldHalves++;
            LogBoth("Authoritative escape-rope world half for slot " + slot + " ordinal " + ordinal
                + ": eligible=" + eligible + " left=" + RoomName(from) + " arrived=" + RoomName(to));
        }

        // The initiator's own body is the only body this item moves (the item's own rule), so this
        // process resolves the authority's destination room in its own dungeon and places its own body
        // where the item's own code places it: the target room's centred visible clear spot
        // (`HandleResetAndRespawn_CR`'s own placement call).  The world half stays the authority's.
        private bool ApplyEscapeRopeOnThisProcess(Vector2 destinationBase, int initiatorSlot, uint ordinal)
        {
            ulong key = ActiveItemHealKey(initiatorSlot, ordinal);
            if (activeItemRopeAppliedKeys.Contains(key)) return true;
            if (!IsClient || mySlot != initiatorSlot) return true;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return false;
            IntVector2 wanted = new IntVector2(Mathf.RoundToInt(destinationBase.x),
                Mathf.RoundToInt(destinationBase.y));
            RoomHandler room = null;
            List<RoomHandler> rooms = gm.Dungeon.data.rooms;
            for (int i = 0; i < rooms.Count; i++)
            {
                if (rooms[i] == null || rooms[i].area == null) continue;
                if (rooms[i].area.basePosition.x == wanted.x && rooms[i].area.basePosition.y == wanted.y)
                {
                    room = rooms[i];
                    break;
                }
            }
            if (room == null)
            {
                activeItemUseInvalid++;
                LogBoth("Escape-rope destination " + wanted + " from the authority is not a room in this"
                    + " dungeon");
                return false;
            }
            PlayerController local = gm.PrimaryPlayer;
            if (local == null || local.healthHaver == null || !local.healthHaver.IsAlive) return false;
            Vector2 target = room.GetCenteredVisibleClearSpot(3, 3).ToCenterVector2();
            local.TeleportToPoint(target, true);
            activeItemRopeAppliedKeys.Add(key);
            if (activeItemRopeAppliedKeys.Count > ActiveItemHealKeyCapacity)
                activeItemRopeAppliedKeys.RemoveAt(0);
            activeItemRopeAppliedRoom = new Vector2(room.area.basePosition.x, room.area.basePosition.y);
            activeItemRopeApplied++;
            LogBoth("Authoritative escape rope applied to this process's own body: " + RoomName(room)
                + " at " + target);
            return true;
        }

        private void SendActiveItemUsed(Peer recipient, int itemId, uint ordinal, byte profile, Vector2 point,
            byte result, byte reason)
        {
            byte[] packet = BuildActiveItemUsedPacket(recipient.assignedSlot, itemId, ordinal, profile,
                point, result, reason);
            if (packet == null) return;
            foreach (KeyValuePair<PeerHandle, Peer> pair in peers)
            {
                if (!ReferenceEquals(pair.Value, recipient)) continue;
                TrySendWorldPacketToPeer(packet, pair.Key);
                return;
            }
        }

        // One activation answer as bytes.  Recorded answers are replayed from these very bytes, so a
        // retransmission cannot differ from the answer that was already sent.
        private byte[] BuildActiveItemUsedPacket(int slot, int itemId, uint ordinal, byte profile, Vector2 point,
            byte result, byte reason)
        {
            int wireId = ActiveItemWireId(itemId);
            if (wireId < 0) return null;
            byte[] packet = new byte[ActiveItemUseDatagramSize];
            ActiveEffectWord word = new ActiveEffectWord { U32 = unchecked((uint)Magic) };
            word.Put(packet, 0);
            packet[4] = MsgActiveItemUsed;
            packet[5] = result;
            packet[6] = reason;
            packet[7] = ProtocolRevision;
            // A shared result names the activation's owner in the first
            // reserved byte: a receiver has to key its own once-per-activation application by
            // (initiator, ordinal) and two peers can both start their own ordinals at one.
            packet[25] = (byte)slot;
            word.I32 = wireId;
            word.Put(packet, 8);
            word.U32 = ordinal;
            word.Put(packet, 12);
            word.F32 = point.x;
            word.Put(packet, 16);
            word.F32 = point.y;
            word.Put(packet, 20);
            packet[ActiveItemProfileOffset] = profile;
            return packet;
        }

        // R9.13 (plan 12.5, the damage half of the item's own cooldown rule).  A managed effect is
        // carried out by the authority, so the damage it deals is dealt in the authority's world - and
        // the native chain that recharges a damage cooldown only ever runs for the players that exist
        // there (`HealthHaver.ApplyDamage` credits every player of its own process).  The owner's own
        // copy of the item therefore never recharged from the effect it paid for.  This prefix reads
        // the amount the game itself credits, while the authority is inside an initiator's activation,
        // and the message below applies the same native chain on every other owner's process.
        //
        // The guard mirrors the native one for the halves that describe the *target* (only normal
        // enemies credit at all, and a target that asks not to grant cooldown never does): those exist
        // where the target really is.  The credited player's own half (`IsGhost`) is deliberately not
        // evaluated here - it belongs to the receiving process, where that player really is.
        public static void ActiveItemDamageCreditPrefix(PlayerController __instance, float damageDone,
            bool fatal, HealthHaver target)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting) return;
            if (!target) return;
            // Enemies only.  A breakable's damage is *replayed* inside the damaging client's own world
            // (the environment replay path applies it with the game's own call), so the native chain
            // already credits that client's own items there; carrying the same event over the wire
            // would credit it a second time.  Nothing else about the native rule is narrowed: this is
            // every damage event of this process, whether an item, a gun, the environment, goop or a
            // summoned entity caused it.
            AIActor actor = target.aiActor;
            if (actor == null) return;
            if (!actor.IsNormalEnemy) return;
            if (target.PreventCooldownGainFromDamage) return;
            if (!(damageDone > 0f)) return;
            plugin.RecordDamageCredit(damageDone, fatal);
        }

        private void RecordDamageCredit(float amount, bool fatal)
        {
            damageCreditLedgerTotal += amount;
            damageCreditLedgerEvents++;
            damageCreditDiagnostic = new DamageCreditDiagnostic { stage = 1, events = damageCreditLedgerEvents,
                total = damageCreditLedgerTotal, delta = amount, fatal = fatal };
            // The first events of a session are logged one by one (that is the evidence a fixture
            // reads), and after that only every two-hundredth: a firefight can credit thousands of
            // events and the ledger does not need a log line per bullet.
            if (damageCreditLedgerEvents <= 40 || damageCreditLedgerEvents % 200 == 0)
            {
                damageCreditLogged++;
                if (verboseLogs) LogBoth("Damage credit recorded: " + ActiveItemDamageCreditLast);
            }
            activeItemDamageCreditEvents = damageCreditLedgerEvents;
        }

        // One cumulative update per recipient per interval. For a new mid-floor seat the
        // same 0x5F total starts at admission, so losing its first packet cannot lose the cut.
        private void TickDamageCreditLedger()
        {
            if (!hosting) return;
            bool advanced = damageCreditLedgerTotal > damageCreditSentTotal;
            if ((!advanced && damageCreditDirtySlots == 0) || !TransportReady) return;
            // Hold the cumulative flush, not an untargeted packet for later broadcast.
            if (gunSoulReset != null && gunSoulReset.worldStarted && gunSoulReset.frame.phase < 3) return;
            float now = Time.unscaledTime;
            if (now < damageCreditNextSendAt) return;
            float delta = damageCreditLedgerTotal - damageCreditSentTotal;
            damageCreditSentTotal = damageCreditLedgerTotal;
            damageCreditNextSendAt = now + ActiveDamageCreditInterval;
            damageCreditSequence++;
            byte[] packet = damageCreditSend;
            ActiveEffectWord word = new ActiveEffectWord { U32 = unchecked((uint)Magic) };
            word.Put(packet, 0);
            packet[4] = MsgDamageCredit;
            packet[5] = damageCreditGeneration;
            packet[7] = ProtocolRevision;
            word.U32 = damageCreditSequence;
            word.Put(packet, 8);
            word.F32 = damageCreditLedgerTotal;
            word.Put(packet, 12);
            word.I32 = (int)damageCreditLedgerEvents;
            word.Put(packet, 16);
            packet[25] = 0;
            activeItemDamageCreditSent++;
            activeItemDamageCreditEvents = damageCreditLedgerEvents;
            activeItemDamageCreditAmount = delta;
            damageCreditDiagnostic = new DamageCreditDiagnostic { stage = 2, generation = damageCreditGeneration,
                sequence = damageCreditSequence, events = damageCreditLedgerEvents, total = damageCreditLedgerTotal, delta = delta };
            if (damageCreditJoinWorld != activeItemAnswerGeneration)
                BroadcastWorldPacket(packet);
            else
            {
                // A reserved seat can temporarily have no transport at all. A newer
                // cumulative total supersedes (rather than queues behind) its retry.
                if (advanced)
                    for (int slot = 1; slot <= MaxPeers; slot++)
                        if (ParticipantForSlot(slot) != Guid.Empty) damageCreditDirtySlots |= 1 << slot;
                foreach (KeyValuePair<PeerHandle, Peer> pair in peers)
                {
                    Peer peer = pair.Value;
                    int slot = peer.assignedSlot;
                    if (slot <= 0 || slot > MaxPeers) continue;
                    int bit = 1 << slot;
                    if (advanced) damageCreditDirtySlots |= bit;
                    if ((damageCreditDirtySlots & bit) == 0 || peer.lastRx >= PeerTimeout) continue;
                    if (!PeerSendable(pair.Key))
                    {
                        if (advanced) NoteUntoleratedDrop(peer, MsgDamageCredit, "damage-credit");
                        continue;
                    }
                    word.F32 = damageCreditSentTotal - damageCreditJoinTotals[slot];
                    word.Put(packet, 12);
                    SendResult result = TrySendWorldPacketToPeer(packet, pair.Key);
                    if (result == SendResult.Sent || result == SendResult.BufferConsumed)
                        damageCreditDirtySlots &= ~bit;
                }
            }
            if (verboseLogs) LogBoth("Damage credit sent: " + ActiveItemDamageCreditLast);
        }

        // ---- receiver side ----
        private void HandleDamageCredit(byte[] packet)
        {
            if (!sessionStarted || packet.Length < ActiveItemUseDatagramSize)
            {
                activeItemDamageCreditIgnored++;
                return;
            }
            if (packet[7] != ProtocolRevision)
            {
                activeItemDamageCreditIgnored++;
                LogBoth("Damage credit refused: revision=" + packet[7] + " this build speaks "
                    + ProtocolRevision);
                return;
            }
            // The authority's own player is credited by the game's own chain, which is the very call
            // this message mirrors, so only a peer applies it.  Every *peer* applies it, though: the
            // native rule credits every player of the process, so the credited cooldown belongs to
            // every owner, not only to the one whose item caused the damage (measured on the
            // predecessor: a per-initiator gate left every other owner's copy standing still while the
            // initiator's own was already credited by the message).
            if (!IsClient) return;
            byte generation = packet[5];
            uint sequence = BitConverter.ToUInt32(packet, 8);
            float total = BitConverter.ToSingle(packet, 12);
            int events = BitConverter.ToInt32(packet, 16);
            if (verboseLogs)
                LogBoth("Damage credit received: generation=" + generation + " sequence=" + sequence
                    + " events=" + events + " cumulative=" + total);
            if (generation == 0 || !IsFinite(total) || total < 0f) { activeItemDamageCreditIgnored++; return; }
            if (clientRecoveryRequired && !clientRecoveryApplied)
            {
                // The native inventory (and therefore its applied total) is not installed yet.
                // Keep only the newest cumulative update, including across a transport rebind.
                if (damageCreditPendingWorld == activeItemAnswerGeneration
                    && (generation == damageCreditPending[5] ? total <= BitConverter.ToSingle(damageCreditPending, 12)
                        : unchecked((sbyte)(generation - damageCreditPending[5])) <= 0)) return;
                Array.Copy(packet, damageCreditPending, ActiveItemUseDatagramSize);
                damageCreditPendingWorld = activeItemAnswerGeneration;
                return;
            }
            if (generation != damageCreditAppliedGeneration)
            {
                // The authority dropped its ledger (a new floor, a new session): its totals cannot be
                // compared with the ones this process already applied, so it starts a fresh one.  This
                // byte is the difference between "started over" and "an update that is not newer than
                // what I applied" - without it a receiver would discard every later update forever.
                if (damageCreditAppliedGeneration != 0 && unchecked((sbyte)(generation - damageCreditAppliedGeneration)) <= 0)
                {
                    activeItemDamageCreditIgnored++;
                    return;
                }
                damageCreditAppliedGeneration = generation;
                damageCreditAppliedTotal = 0f;
                damageCreditAppliedSequence = 0;
                if (verboseLogs) LogBoth("Damage credit ledger generation changed: this process starts a fresh ledger at "
                    + generation);
            }
            float delta = total - damageCreditAppliedTotal;
            // Cumulative totals make the update idempotent: a duplicated datagram and a re-ordered older
            // one both carry nothing this process has not applied yet, and a long gap arrives as one
            // larger difference (the same arithmetic as the event-by-event sum, both clamped at zero).
            if (!(delta > 0.0001f)) { activeItemDamageCreditIgnored++; return; }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController local = gm != null ? gm.PrimaryPlayer : null;
            if (local == null || local.IsGhost || local.activeItems == null)
            {
                if (local != null && local.IsGhost)
                {
                    damageCreditAppliedTotal = total;
                    damageCreditAppliedSequence = sequence;
                }
                activeItemDamageCreditIgnored++;
                float now = Time.unscaledTime;
                if (verboseLogs || now >= damageCreditSkipLogAt)
                {
                    LogBoth("Active-item damage credit not applied: local=" + (local != null)
                        + " ghost=" + (local != null && local.IsGhost)
                        + (damageCreditSkipLogSuppressed > 0 ? " suppressed=" + damageCreditSkipLogSuppressed : ""));
                    damageCreditSkipLogSuppressed = 0;
                    damageCreditSkipLogAt = now + DamageCreditSkipLogIntervalSeconds;
                }
                else
                {
                    damageCreditSkipLogSuppressed++;
                }
                return;
            }
            // The native chain's own two halves, in the native order: every active item's `DidDamage`
            // (which is where the guard for an item that is currently active lives) and every gun that
            // recharges like an active item.
            applyingDamageCredit = true;
            try
            {
                for (int i = 0; i < local.activeItems.Count; i++)
                {
                    PlayerItem item = local.activeItems[i];
                    if (item == null) continue;
                    try { item.DidDamage(local, delta); }
                    catch (Exception error) { LogBoth("Active-item damage credit item failed: " + error.Message); }
                }
                if (local.inventory != null && local.inventory.AllGuns != null)
                    for (int j = 0; j < local.inventory.AllGuns.Count; j++)
                    {
                        Gun gun = local.inventory.AllGuns[j];
                        if (gun == null || !gun.UsesRechargeLikeActiveItem) continue;
                        try { gun.ApplyActiveCooldownDamage(local, delta); }
                        catch (Exception error) { LogBoth("Active-item damage credit gun failed: " + error.Message); }
                    }
            }
            finally { applyingDamageCredit = false; }
            damageCreditAppliedTotal = total;
            damageCreditAppliedSequence = sequence;
            activeItemDamageCreditAppliedTotal = total;
            activeItemDamageCreditAppliedAmount += delta;
            activeItemDamageCreditReceived++;
            damageCreditDiagnostic = new DamageCreditDiagnostic { stage = 3, slot = mySlot, generation = generation,
                sequence = sequence, events = events, total = total, delta = delta };
            if (verboseLogs)
                LogBoth("Damage credit applied on this process: " + ActiveItemDamageCreditLast
                    + " (the native chain a frozen dummy never fires for its owner)");
        }

        // ---- receiver side ----

        private void HandleActiveItemUsed(byte[] packet)
        {
            if (!sessionStarted || !IsClient || packet == null || packet.Length != ActiveItemUseDatagramSize) return;
            // Do not settle a pending use (or run a special result) on an invalid answer.
            float x = BitConverter.ToSingle(packet, 16), y = BitConverter.ToSingle(packet, 20);
            if (packet[4] != MsgActiveItemUsed || packet[7] != ProtocolRevision
                || packet[25] > MaxPeers || (packet[25] == 0 && packet[ActiveItemProfileOffset] != ActiveProfileHeal)
                || BitConverter.ToUInt32(packet, 12) == 0 || !IsFinite(x) || !IsFinite(y)
                || (packet[5] == ActiveItemResultExecuted ? packet[6] != ActiveItemReasonNone
                    : packet[5] != ActiveItemResultRejected || packet[6] < ActiveItemReasonUnknownItem
                        || packet[6] > ActiveItemReasonIndeterminate))
            {
                activeItemUseInvalid++;
                return;
            }
            int wireId = BitConverter.ToInt32(packet, 8);
            PlayerItem item = ReadActiveItem(wireId);
            if (item == null) { activeItemUseInvalid++; return; }
            int itemId = item.PickupObjectId;
            uint ordinal = BitConverter.ToUInt32(packet, 12);
            byte profile = packet[ActiveItemProfileOffset];
            bool oldOwnResult = IsClient && mySlot != 0 && packet[25] == mySlot && ordinal <= activeItemRestoredOrdinal;
            if (HandleActiveItemShieldEndResult(packet, itemId, ordinal, profile)) return;
            if (HandleActiveItemCheeseEndResult(packet, itemId, ordinal, profile)) return;
            TeleporterPrototypeItem teleporter = item as TeleporterPrototypeItem;
            if (profile == ActiveProfileEscape && teleporter == null && packet[5] == ActiveItemResultExecuted) return;
            if (profile == ActiveProfileEscape && packet[27] == TeleporterFlash)
            {
                if (oldOwnResult || !IsClient || packet[25] != mySlot || packet[5] != ActiveItemResultExecuted) return;
                ulong key = ActiveItemHealKey(mySlot, ordinal);
                if (teleporterFlashApplied.Contains(key)) return;
                Pixelator.Instance.FadeToColor(0.25f, Color.white, true);
                teleporterFlashApplied.Add(key);
                if (teleporterFlashApplied.Count > ActiveItemHealKeyCapacity) teleporterFlashApplied.RemoveAt(0);
                return;
            }
            bool ordinaryRejection = packet[5] == ActiveItemResultRejected
                && packet[6] >= ActiveItemReasonUnknownItem && packet[6] <= ActiveItemReasonProfile;
            // Shared answers reach other peers, but only the named owner may retire a pending
            // request: byte 25 is the slot the
            // authority wrote from its own view of the requesting connection.  Without that check a
            // foreign activation that happens to carry the same item and the same ordinal - and two
            // peers really do both start at one - retired a request that had never been answered, so
            // an owner whose request was lost stopped retransmitting and its item was consumed with
            // no world effect at all.
            // The confirmation this process owes for the result below is sent only after the result has
            // really been dealt with locally: `ackFrom` is the request whose fields name it, and the
            // label at the end of the apply section is where a receipt that says "applied" is allowed to
            // exist.  A result this process cannot apply right now is simply never confirmed - the
            // authority's own per-frame re-send is what brings it back.
            bool ackPending = false;
            PendingActiveItemRequest ackFrom = null;
            int ackOwnerSlot = 0;
            if (IsClient)
            {
                // A result this process already received, applied and confirmed - only its receipt was
                // lost.  It is confirmed again from the recorded bytes and nothing is applied twice;
                // this is what lets an authority release a record whose confirmation never arrived.  The
                // recorded receipt is only repeated when the replayed packet really describes it: a
                // reused ordinal carrying another activation is never confirmed from an old receipt.
                if (packet[25] > 0 || profile == ActiveProfileHeal)
                {
                    byte[] replayedReceipt = ActiveItemAckLookup(packet[25], ordinal);
                    if (replayedReceipt != null)
                    {
                        byte expectedKind = packet[5] == ActiveItemResultExecuted ? (byte)1
                            : ordinaryRejection ? ActiveItemReceiptRejected
                            : packet[5] == ActiveItemResultRejected && packet[6] == ActiveItemReasonIndeterminate
                                ? (byte)2 : (byte)0;
                        bool namesThisResult = BitConverter.ToInt32(replayedReceipt, 8) == wireId
                            && replayedReceipt[ActiveItemProfileOffset] == profile
                            && replayedReceipt[6] == expectedKind
                            && (replayedReceipt[ActiveItemRequestFlagsOffset] & ~ActiveItemRequestFlagsReceipt)
                                == packet[ActiveItemRequestFlagsOffset]
                            && (profile != ActiveProfileGoopLine || replayedReceipt[27] == packet[27])
                            && replayedReceipt[25] == packet[25];
                        if (namesThisResult)
                        {
                            if (HasManualPeer)
                            {
                                SendWorldPacket(replayedReceipt, manualPeer);
                                activeItemAnswerReacks++;
                                if (verboseLogs) LogBoth("Active-item result of ordinal " + ordinal
                                    + " was already confirmed; the receipt is sent again");
                            }
                            return;
                        }
                        // A conflicting replay is not a new activation. In particular, it
                        // must not fall through to a second shared effect or presentation.
                        activeItemUseInvalid++;
                        return;
                    }
                }
                if (oldOwnResult) return;
                // A lost drill receipt can be replayed after the room has closed.
                // Only the first application still needs proof of local entry.
                if (profile == ActiveProfileDrill && packet[5] == ActiveItemResultExecuted)
                {
                    bool entered = false;
                    foreach (DrillTransitionContext context in drillClientRooms.Values)
                        if (context.LocalEntered && context.OriginalChestPosition == new Vector2(x, y))
                        {
                            entered = true;
                            break;
                        }
                    if (!entered) return;
                }
                bool terminal = ordinaryRejection || packet[5] == ActiveItemResultExecuted
                    || (packet[5] == ActiveItemResultRejected && packet[6] == ActiveItemReasonIndeterminate);
                int liveCount = packet[25] != (byte)mySlot ? 0 : activeItemPending.Count;
                int lateCount = packet[25] != (byte)mySlot ? 0 : activeItemLate.Count;
                bool matchedNewer = false;
                // Retired snapshots share the terminal path, but never restart a retry
                // or advance the retirement window a second time.
                for (int i = liveCount + lateCount - 1; i >= 0; i--)
                {
                    bool retired = i >= liveCount;
                    PendingActiveItemRequest pending = retired ? activeItemLate[i - liveCount] : activeItemPending[i];
                    if (!pending.IsActivation) continue;
                    // Even if Deferred itself was lost, a matched response to a later
                    // submission exposes older holes. Do not change their retry cadence.
                    if (matchedNewer && pending.ordinal < ordinal)
                    {
                        pending.overtaken = true;
                        // A fast burst may already be on the wire before the first reply.
                        // Only a matched terminal outcome proves the host advanced its
                        // watermark. Give recorded answers a final, non-sliding replay grace.
                        if (ordinal - pending.ordinal >= 64u && !pending.waitingForOrdinal
                            && pending.retireUnprovenAt == 0f && terminal)
                            pending.retireUnprovenAt = Time.unscaledTime + ActiveItemGiveUpSeconds;
                    }
                    if (pending.ordinal != ordinal) continue;
                    // A mismatched answer must not fall through to a synthetic late
                    // receipt. Deferred carries no aim; every terminal line result does.
                    if (pending.itemId != itemId || pending.profile != profile) return;
                    if (terminal && (packet[ActiveItemRequestFlagsOffset] != pending.flags
                        || (profile == ActiveProfileGoopLine && packet[27] != pending.lineAimLow)))
                        return;
                    if (!terminal && (retired || packet[5] != ActiveItemResultRejected
                        || packet[6] != ActiveItemReasonDeferred)) return;
                    matchedNewer = !retired;
                    // The result contract: `Deferred` is not an outcome - the authority has not admitted
                    // the activation yet - so the pending stays and keeps retrying (the authority answers
                    // again once the record has room).  `Indeterminate` is terminal: the authority cannot
                    // stand behind what happened, so nothing is applied, nothing is refunded and the
                    // request is never replayed.
                    if (packet[5] == ActiveItemResultRejected && packet[6] == ActiveItemReasonDeferred)
                    {
                        // A repeated deferral of the same attempt neither restores the fast
                        // budget nor postpones that retry forever. Stagger consecutive ordinals.
                        pending.deferred = true;
                        if (pending.lastDeferredAttempt != pending.attempts)
                        {
                            pending.lastDeferredAttempt = pending.attempts;
                            float slow = ActiveItemAnswerResendInterval + (pending.ordinal & 7u) * 0.0625f;
                            pending.retryInterval = Math.Max(pending.retryInterval, slow);
                            pending.nextAttemptAt = Math.Max(pending.nextAttemptAt,
                                Time.unscaledTime + pending.retryInterval);
                        }
                        activeItemUseDeferredAnswers++;
                        LogBoth("Active-item request deferred by the authority (kept pending) profile="
                            + pending.profile + " item=" + itemId + " ordinal=" + ordinal);
                        continue;
                    }
                    if (packet[5] == ActiveItemResultRejected && packet[6] == ActiveItemReasonIndeterminate)
                    {
                        activeItemUseIndeterminateAnswers++;
                        LogBoth("Active-item request answered indeterminate profile=" + pending.profile
                            + " item=" + itemId + " ordinal=" + ordinal
                            + " (no application, no refund, no replay)");
                    }
                    if (retired)
                    {
                        activeItemLate.RemoveAt(i - liveCount);
                        if (packet[5] == ActiveItemResultExecuted && pending.lateEscape != null
                            && (pending.useBatch == null || !pending.useBatch.superseded))
                            teleporterUses[ordinal] = pending.lateEscape;
                    }
                    else activeItemPending.RemoveAt(i);
                    if (profile == ActiveProfileEscape && packet[5] == ActiveItemResultRejected)
                        teleporterUses.Remove(ordinal);
                    LogBoth("Active-item request answered profile=" + pending.profile + " item=" + itemId
                        + " ordinal=" + ordinal + " result=" + packet[5] + " reason=" + packet[6]);
                    // The owner confirms the outcome it really holds - after it has dealt with it below.
                    // A terminal unknown has nothing to apply, so "I received the unknown" is the whole
                    // confirmation and goes out here.
                    if (packet[5] == ActiveItemResultExecuted)
                    {
                        if (pending.useBatch != null)
                        {
                            pending.useBatch.Settle(false);
                            if (pending.onExecuted != null && !pending.useBatch.superseded)
                                pending.onExecuted(pending.useBatch.itemRef, packet[27]);
                        }
                        ackPending = true;
                        ackFrom = pending;
                        ackOwnerSlot = mySlot;
                    }
                    else if (packet[5] == ActiveItemResultRejected
                        && packet[6] == ActiveItemReasonIndeterminate)
                    {
                        if (pending.useBatch != null) pending.useBatch.Settle(false);
                        SendActiveItemReceipt(pending, 2);
                    }
                    else if (ordinaryRejection)
                    {
                        if (pending.useBatch != null && pending.useBatch.Settle(true))
                            RollbackRejectedActiveItem(pending.useBatch);
                        SendActiveItemReceipt(pending, ActiveItemReceiptRejected);
                    }
                }
                // A first answer can also arrive after its pending was already abandoned; it is still
                // applied below and confirmed here from the packet itself.
                if (!ackPending && packet[25] == (byte)mySlot && HasManualPeer
                    && ActiveItemAckLookup(mySlot, ordinal) == null
                    && terminal)
                {
                    PendingActiveItemRequest late = new PendingActiveItemRequest();
                    late.itemId = itemId;
                    late.ordinal = ordinal;
                    late.profile = profile;
                    if (profile == ActiveProfileGoopLine) late.lineAimLow = packet[27];
                    late.point = new Vector2(BitConverter.ToSingle(packet, 16),
                        BitConverter.ToSingle(packet, 20));
                    late.flags = (byte)(packet[ActiveItemRequestFlagsOffset]
                        & ~ActiveItemRequestFlagsReceipt);
                    if (packet[5] == ActiveItemResultExecuted)
                    {
                        ackPending = true;
                        ackFrom = late;
                        ackOwnerSlot = mySlot;
                    }
                    else
                    {
                        SendActiveItemReceipt(late, ordinaryRejection ? ActiveItemReceiptRejected : (byte)2);
                    }
                }
                // A shared result this process has to apply is confirmed as well: the authority keeps the
                // record until every consumer that still exists has confirmed, so a consumer whose first
                // delivery was refused is recovered instead of the record being released too early.
                if (packet[25] != (byte)mySlot && (packet[25] > 0 || profile == ActiveProfileHeal) && HasManualPeer
                    && packet[5] == ActiveItemResultExecuted && ActiveProfileHasSharedHalf(profile)
                    && ActiveItemAckLookup(packet[25], ordinal) == null)
                {
                    PendingActiveItemRequest shared = new PendingActiveItemRequest();
                    shared.itemId = itemId;
                    shared.ordinal = ordinal;
                    shared.profile = profile;
                    shared.point = new Vector2(BitConverter.ToSingle(packet, 16),
                        BitConverter.ToSingle(packet, 20));
                    shared.flags = (byte)(packet[ActiveItemRequestFlagsOffset]
                        & ~ActiveItemRequestFlagsReceipt);
                    ackPending = true;
                    ackFrom = shared;
                    ackOwnerSlot = packet[25];
                }
            }
            if (packet[5] != ActiveItemResultExecuted) return;
            int initiatorSlot = packet[25];
            activeItemUseLastAccepted = "profile=" + profile + " item=" + itemId + " ordinal=" + ordinal
                + " slot=" + initiatorSlot + " point=(" + x + ", " + y + ")";
            if (profile == ActiveProfileDrill) goto applied;
            // Profile 6 on a receiving peer: the item's own "every player" rule for *this* process's own
            // body.  The initiator's body was healed natively in its own process (and marked there), the
            // host's body in the accept path, so this covers each remaining body exactly once.
            if (profile == ActiveProfileHeal)
            {
                if (!ApplyHealOnThisProcess(item as HealPlayerItem, initiatorSlot, ordinal))
                {
                    // The item is not resolvable here, or this process's own body is not ready: the result
                    // is *not* confirmed, so the authority's re-send brings it back once it can land.
                    activeItemPresentationFailed++;
                    LogBoth("Active-item heal result ordinal=" + ordinal + " item=" + itemId
                        + " cannot be applied on this process yet; it stays unconfirmed");
                    return;
                }
                goto applied;
            }
            // Profile 7: only the initiator moves (the item's own rule moves its user), and only to the
            // room the authority picked - the point fields carry that room's own base position.
            if (profile == ActiveProfileEscape)
            {
                if (!ApplyEscapeOnThisProcess(teleporter, new Vector2(x, y), initiatorSlot, ordinal, packet[27]))
                {
                    activeItemPresentationFailed++;
                    LogBoth("Active-item escape result ordinal=" + ordinal
                        + " cannot be applied on this process yet; it stays unconfirmed");
                    return;
                }
                goto applied;
            }
            // Profile 8: nothing to construct here on purpose.  The entity is an ordinary world actor in
            // the authority's world, so it arrives - and disappears - through the same host->client
            // actor replication every enemy already uses; a peer that built its own copy would be the
            // divergence this profile exists to remove (measured on the predecessor as a
            // `PortableTurret(Clone)` whose controller was disabled by the client-side enemy freeze).
            if (profile == ActiveProfileSummon)
            {
                activeItemSummonAnnounced++;
                goto applied;
            }
            // Profile 9: nothing to construct here either, and for the same reason - the object is a room
            // object in the authority's world and arrives through the environment contract's own spawn
            // state (the same path a host-created folding table already uses), which is what makes it
            // flippable and breakable on every end instead of a local copy with no identity.
            if (profile == ActiveProfileRoomObject)
            {
                activeItemRoomObjectAnnounced++;
                goto applied;
            }
            // Profile 10: only the initiator moves, and only to the room the authority resolved (the
            // point fields carry that room's own base position).
            if (profile == ActiveProfileEscapeRope)
            {
                if (!ApplyEscapeRopeOnThisProcess(new Vector2(x, y), initiatorSlot, ordinal))
                {
                    activeItemPresentationFailed++;
                    LogBoth("Active-item rope result of ordinal " + ordinal
                        + " cannot be applied on this process yet; it is left unconfirmed");
                    return;
                }
                goto applied;
            }
            // Goop profiles need no presentation here: the cells are replicated as floor state by the
            // goop channel.  Only the strike profile owns a visual of its own.
            if (profile != ActiveProfileStrike) goto applied;
            TargetedAttackPlayerItem strike = item as TargetedAttackPlayerItem;
            if (strike == null || strike.strikeExplosionData == null)
            {
                // The asset is not resolvable here and never will be: retrying cannot change that, so this
                // is a semantic terminal rejection rather than a silent success.
                activeItemStrikeSuppressed++;
                LogBoth("Active-item strike presentation unavailable on this process for item=" + itemId
                    + " ordinal=" + ordinal + " (no presentation asset); the strike result is closed here");
                goto applied;
            }
            // Pure presentation: the explosion's own effect object, with no gameplay behind it.  The
            // gameplay ran once, on the host, and its consequences arrive through the ordinary
            // replicated state.
            GameObject effect = strike.strikeExplosionData.effect;
            if (effect == null)
            {
                activeItemStrikeSuppressed++;
                LogBoth("Active-item strike presentation has no effect object for item=" + itemId
                    + " ordinal=" + ordinal + "; the strike result is closed here");
                goto applied;
            }
            try
            {
                UnityEngine.Object.Instantiate(effect, new Vector3(x, y, 0f), Quaternion.identity);
                activeItemPresentationPlayed++;
            }
            catch (Exception error)
            {
                // Creating the effect failed for a reason that may be transient (the scene is not ready):
                // this is an unknown local result, so it is never confirmed as applied.  The authority
                // re-sends and the presentation is retried - and the play counter above is only reached
                // once it really exists, so a retry can never produce two effects.
                activeItemPresentationFailed++;
                LogBoth("Active-item presentation for " + itemId + " ordinal=" + ordinal
                    + " failed and the result stays unconfirmed: " + error.Message);
                return;
            }
        applied:
            // Confirm only now: the result has been dealt with locally - applied, or legitimately nothing
            // to do because its world half arrives through replication.  A result this process could not
            // apply is never confirmed, and the authority's own per-frame re-send brings it back.
            if (ackPending && ackFrom != null)
            {
                if (ackOwnerSlot == mySlot && profile == ActiveProfileEscape
                    && (packet[27] & TeleporterDestinationMask) == TeleporterRoom)
                {
                    TeleporterUse use;
                    if (teleporterUses.TryGetValue(ordinal, out use) && !use.ReceiptPending)
                    {
                        use.ReceiptPending = true;
                        StartCoroutine(ConfirmTeleporterMovement(ackFrom, use));
                    }
                    return;
                }
                if (ackOwnerSlot == mySlot) SendActiveItemReceipt(ackFrom, 1);
                else SendActiveItemConsumerReceipt(ackFrom, ackOwnerSlot, 1);
            }
        }

        private void MarkActiveItemRetired(int slot, uint ordinal)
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
                activeItemRetiredBits[slot] = advance >= 64 ? 1UL : (retired << (int)advance) | 1UL;
                activeItemWatermarks[slot] = ordinal;
            }
            else
            {
                uint age = watermark - ordinal;
                if (age < 64) activeItemRetiredBits[slot] = retired | (1UL << (int)age);
            }
        }

        public static bool ActiveItemUsePrefix(PlayerItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (__instance == null || __0 == null) return true;
            if (!GameManager.HasInstance || GameManager.Instance == null || __0 != GameManager.Instance.PrimaryPlayer)
                return true;
            if (!plugin.IsClient)
            {
                HealPlayerItem heal = __instance as HealPlayerItem;
                if (!plugin.hosting || heal == null || heal.PickupObjectId == 412
                    || !plugin.IsManagedActiveProfile(heal, ActiveProfileHeal)) return true;
                if (heal.IsCurrentlyActive || heal.IsOnCooldown || !heal.CanBeUsed(__0)) return true;
                if (plugin.activeItemReservedHeal != null
                    || !plugin.HostHealHasRoom(heal, plugin.EnsureLocalIncarnation())) return false;
                plugin.activeItemReservedHeal = heal;
                return true;
            }
            // Do not let a later charge on the same instance race a pending snapshot.
            foreach (PendingActiveItemRequest request in plugin.activeItemPending)
                if (request.useBatch != null && ReferenceEquals(request.useBatch.itemRef, __instance)
                    && (request.profile == PendingActiveItemRequest.RoomTarget
                        || request.profile == ActiveProfileStrike || request.profile == ActiveProfileGoopCircle
                        || request.profile == ActiveProfileGoopLine || request.profile == ActiveProfileRadialControl))
                    return false;
            bool confirming = __instance.IsCurrentlyActive && PendingActiveUseBatch.armed.ContainsKey(__instance);
            if (!confirming && (__instance.IsCurrentlyActive || __instance.IsOnCooldown || !__instance.CanBeUsed(__0)))
                return true;
            if (!plugin.IsAnyManagedActiveItem(__instance)) return true;
            if (plugin.clientGameplayReadiness == ClientGameplayReadiness.Ready
                && plugin.activeItemUseOrdinal < uint.MaxValue)
                return true;
            float now = Time.unscaledTime;
            if (now >= plugin.activeItemBlockedLogAt)
            {
                plugin.activeItemBlockedLogAt = now + 1f;
                plugin.LogBoth("ACTIVE-BLOCK-NOT-READY readiness=" + plugin.clientGameplayReadiness
                    + " mask=" + (int)plugin.clientReadinessBlockMask
                    + " item=" + __instance.PickupObjectId
                    + " ordinal=" + plugin.activeItemUseOrdinal);
            }
            return false;
        }

        public static void ActiveItemUsePostfix(PlayerItem __instance, bool __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            PendingActiveUseBatch batch = plugin.activeItemUseInFlightBatch;
            if (batch != null && ReferenceEquals(batch.itemRef, __instance))
            {
                batch.destroyedByThisUse = __result;
                plugin.activeItemUseInFlightBatch = null;
            }
        }

        public static Exception ActiveItemUseFinalizer(PlayerItem __instance, Exception __exception)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && ReferenceEquals(plugin.activeItemReservedHeal, __instance))
                plugin.activeItemReservedHeal = null;
            if (plugin != null && plugin.activeItemUseInFlightBatch != null
                && ReferenceEquals(plugin.activeItemUseInFlightBatch.itemRef, __instance))
            {
                plugin.activeItemUseInFlightBatch = null;
            }
            return __exception;
        }

        private void RollbackRejectedActiveItem(PendingActiveUseBatch batch)
        {
            if (batch == null) return;
            PlayerController local = GameManager.HasInstance && GameManager.Instance != null
                ? GameManager.Instance.PrimaryPlayer : null;
            if (local == null || local.activeItems == null) return;
            if (batch.itemRef != null && local.activeItems.Contains(batch.itemRef))
            {
                batch.itemRef.numberOfUses = batch.preUses;
                batch.itemRef.CurrentRoomCooldown = batch.preRoomCooldown;
                batch.itemRef.CurrentTimeCooldown = batch.preTimeCooldown;
                batch.itemRef.CurrentDamageCooldown = batch.preDamageCooldown;
                return;
            }
            if (!batch.destroyedByThisUse) return;
            if (local.activeItems.Count >= local.maxActiveItemsHeld) return;
            PlayerItem prefab = PickupObjectDatabase.GetById(batch.itemId) as PlayerItem;
            if (prefab == null || prefab.gameObject == null) return;
            Vector3 spawnPos = local.gameObject != null && local.gameObject.transform != null
                ? local.gameObject.transform.position : Vector3.zero;
            GameObject cloneGo = UnityEngine.Object.Instantiate(prefab.gameObject, spawnPos, Quaternion.identity);
            if (cloneGo == null) return;
            PlayerItem clone = cloneGo.GetComponent<PlayerItem>();
            if (clone == null)
            {
                UnityEngine.Object.Destroy(cloneGo);
                return;
            }
            clone.numberOfUses = batch.preUses > 0 ? batch.preUses : 1;
            clone.CurrentRoomCooldown = batch.preRoomCooldown;
            clone.CurrentTimeCooldown = batch.preTimeCooldown;
            clone.CurrentDamageCooldown = batch.preDamageCooldown;
            local.GetEquippedWith(clone, false);
            if (!local.activeItems.Contains(clone))
            {
                UnityEngine.Object.Destroy(cloneGo);
            }
        }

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

        // Profile 8's bookkeeping, recomputed every tick from the real ledger: an entity whose
        // GameObject is gone (its own controller destroyed it - the timed undeploy or the room-clear
        // hook) is dropped and counted, and an entity that belonged to a floor the session has left is
        // dropped separately, because those are different events.
        private void TickSummonedEntities()
        {
            activeItemSummonLive = 0;
            if (!hosting || summonedEntities.Count == 0) return;
            for (int i = summonedEntities.Count - 1; i >= 0; i--)
            {
                SummonedEntity record = summonedEntities[i];
                if (record.entity != null && record.floor == hostFloorCounter)
                {
                    activeItemSummonLive++;
                    continue;
                }
                summonedEntities.RemoveAt(i);
                if (record.floor != hostFloorCounter)
                {
                    activeItemSummonFloorDrops++;
                    LogBoth("Summoned entity " + record.guid + " (item " + record.itemId + " on slot "
                        + record.slot + ") dropped with floor " + record.floor);
                }
                else
                {
                    activeItemSummonGone++;
                    LogBoth("Summoned entity " + record.guid + " (item " + record.itemId + " on slot "
                        + record.slot + ", ordinal " + record.ordinal + ") is gone after "
                        + record.lifetime + "s of its own lifetime at " + record.at);
                }
            }
        }

        // The authoritative half of profile 5: while a slot's shield window is open, the host's own
        // projectiles stop at that player's replicated body.  Without it the bullet passes through a
        // body the host has no collider for and dies on the floor behind it, which is what the previous
        // candidate measured.
        private void TickActiveItemShieldBlock()
        {
            float now = BraveTime.ScaledTimeSinceStartup;
            activeItemShieldRemainingForTest = 0f;
            if (!hosting || activeItemShieldUntil.Count == 0) return;
            foreach (KeyValuePair<int, ActiveItemShieldWindow> pair in activeItemShieldUntil)
            {
                float remaining = pair.Value.until - now;
                if (remaining <= 0f) continue;
                if (remaining > activeItemShieldRemainingForTest) activeItemShieldRemainingForTest = remaining;
                Vector2 origin;
                if (!TryCoopPosition(pair.Key, out origin)) continue;
                activeItemShieldRemovals.Clear();
                foreach (KeyValuePair<uint, NetworkProjectile> entry in hostProjectiles)
                {
                    NetworkProjectile state = entry.Value;
                    if (state == null || state.projectile == null) continue;
                    // Match HandleProjectileContact: reflections now hit enemies, not players.
                    if (!state.projectile.collidesWithPlayer && state.projectile.collidesWithEnemies) continue;
                    Vector2 at = state.projectile.transform.position;
                    if (((at - origin).sqrMagnitude) > ActiveItemShieldBlockRadius * ActiveItemShieldBlockRadius)
                        continue;
                    activeItemShieldRemovals.Add(entry.Key);
                }
                for (int i = 0; i < activeItemShieldRemovals.Count; i++)
                {
                    uint id = activeItemShieldRemovals[i];
                    NetworkProjectile state;
                    if (!hostProjectiles.TryGetValue(id, out state) || state == null || state.projectile == null) continue;
                    // Retiring a previous projectile can run native callbacks.
                    if (!state.projectile.collidesWithPlayer && state.projectile.collidesWithEnemies) continue;
                    RetireHostProjectileAfterNativeDeath(id);
                    activeItemShieldBlocked++;
                }
            }
        }

        private void ClearCheeseWheelLeaseState()
        {
            cheeseWheelLeases.Clear();
            pendingCheeseEatsBySlot.Clear();
            cheeseConsumedEnemies.Clear();
            activeItemLocalCheeses.Clear();
            hostCheeseLastEatAudioAt = 0f;
        }

        private void RetireCheeseWheelSlot(int slot)
        {
            cheeseWheelLeases.Remove(slot);
            pendingCheeseEatsBySlot.Remove(slot);
        }

        private bool HandleActiveItemCheeseEndRequest(int slot, PeerHandle source, PlayerItem item, uint ordinal,
            byte profile, byte flags, Vector2 point)
        {
            if (profile != ActiveProfileCheeseWheel || flags != ActiveItemRequestFlagsCheeseEnded) return false;
            if (!IsManagedActiveProfile(item, profile)) { activeItemUseInvalid++; return true; }
            CheeseWheelLease lease;
            if (!cheeseWheelLeases.TryGetValue(slot, out lease) || lease.sessionEpoch != sessionEpoch)
            {
                lease = new CheeseWheelLease { sessionEpoch = sessionEpoch };
                cheeseWheelLeases[slot] = lease;
            }
            lease.endedThrough = Math.Max(lease.endedThrough, ordinal);
            if (lease.ordinal <= lease.endedThrough) lease.expiresAt = 0f;
            byte[] answer = BuildActiveItemUsedPacket(slot, item.PickupObjectId, ordinal, profile, point,
                ActiveItemResultExecuted, ActiveItemReasonNone);
            if (answer == null) return true;
            answer[ActiveItemRequestFlagsOffset] = ActiveItemRequestFlagsCheeseEnded;
            SendWorldPacket(answer, source);
            return true;
        }

        private bool HandleActiveItemCheeseEndResult(byte[] packet, int itemId, uint ordinal, byte profile)
        {
            if (profile != ActiveProfileCheeseWheel
                || packet[ActiveItemRequestFlagsOffset] != ActiveItemRequestFlagsCheeseEnded) return false;
            if (!IsClient || packet[25] != mySlot || packet[5] != ActiveItemResultExecuted) return true;
            for (int i = activeItemPending.Count - 1; i >= 0; i--)
            {
                PendingActiveItemRequest pending = activeItemPending[i];
                if (pending.itemId == itemId && pending.ordinal == ordinal && pending.profile == profile
                    && pending.flags == ActiveItemRequestFlagsCheeseEnded)
                    activeItemPending.RemoveAt(i);
            }
            return true;
        }

        private void SendCheeseWheelLeaseEnd(CheeseWheelItem item)
        {
            if (item == null) return;
            uint ordinal;
            if (!activeItemLocalCheeses.TryGetValue(item, out ordinal)) return;
            activeItemLocalCheeses.Remove(item);
            if (!IsClient || !sessionStarted || ordinal <= activeItemRestoredOrdinal
                || ordinal > activeItemUseOrdinal) return;
            PendingActiveItemRequest pending = new PendingActiveItemRequest();
            pending.itemId = item.PickupObjectId;
            pending.ordinal = ordinal;
            pending.profile = ActiveProfileCheeseWheel;
            pending.flags = ActiveItemRequestFlagsCheeseEnded;
            pending.deadline = Time.unscaledTime + ActiveItemGiveUpSeconds;
            activeItemPending.Add(pending);
            SendActiveItemRequest(pending);
        }

        private bool HasActiveHostCheeseLease(int slot)
        {
            CheeseWheelLease lease;
            return cheeseWheelLeases.TryGetValue(slot, out lease)
                && lease != null
                && lease.sessionEpoch == sessionEpoch && lease.ordinal > lease.endedThrough
                && Time.unscaledTime <= lease.expiresAt;
        }

        private void UpdateHostEnvironmentLedger(int slot, uint txn, byte status)
        {
            Peer peer;
            if (TryPeerBySlot(slot, out peer) && peer != null && peer.environmentLedger != null)
            {
                peer.environmentLedger.Update(txn, status);
            }
        }

        private bool TryEnqueuePendingCheeseEat(int slot, int enemyId, uint txn, PeerHandle source)
        {
            List<PendingCheeseEatRequest> list;
            if (!pendingCheeseEatsBySlot.TryGetValue(slot, out list))
            {
                list = new List<PendingCheeseEatRequest>();
                pendingCheeseEatsBySlot[slot] = list;
            }
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].txn == txn || list[i].enemyId == enemyId)
                {
                    if (resolvingEnvironmentTrap != null && resolvingEnvironmentTrap.txn == txn)
                        resolvingEnvironmentTrap.trapDeferredToExternalQueue = true;
                    return true;
                }
            }
            if (list.Count >= PendingCheeseEatSlotCapacity) return false;
            list.Add(new PendingCheeseEatRequest {
                enemyId = enemyId,
                txn = txn,
                source = source,
                expiresAt = Time.unscaledTime + PendingCheeseEatGraceSeconds,
                epoch = sessionEpoch
            });
            if (resolvingEnvironmentTrap != null && resolvingEnvironmentTrap.txn == txn)
                resolvingEnvironmentTrap.trapDeferredToExternalQueue = true;
            return true;
        }

        private void FlushPendingCheeseEatsForSlot(int slot, CheeseWheelLease lease)
        {
            List<PendingCheeseEatRequest> list;
            if (!pendingCheeseEatsBySlot.TryGetValue(slot, out list)) return;
            pendingCheeseEatsBySlot.Remove(slot);
            if (list == null || list.Count == 0) return;
            float now = Time.unscaledTime;
            for (int i = 0; i < list.Count; i++)
            {
                PendingCheeseEatRequest req = list[i];
                if (req.epoch == sessionEpoch && now <= req.expiresAt && lease != null && now <= lease.expiresAt)
                {
                    TryExecuteHostCheeseEat(req.enemyId, slot, req.txn, req.source, false);
                }
                else
                {
                    SendEnvironmentAck(req.source, EnvironmentAckUnknown, req.txn, req.enemyId, 0f);
                    UpdateHostEnvironmentLedger(slot, req.txn, EnvironmentAckUnknown);
                }
            }
        }

        private void TickPendingCheeseEats()
        {
            if (!hosting || pendingCheeseEatsBySlot.Count == 0) return;
            cheeseEatSlotScratch.Clear();
            foreach (int slot in pendingCheeseEatsBySlot.Keys) cheeseEatSlotScratch.Add(slot);
            float now = Time.unscaledTime;
            for (int s = 0; s < cheeseEatSlotScratch.Count; s++)
            {
                int slot = cheeseEatSlotScratch[s];
                List<PendingCheeseEatRequest> list;
                if (!pendingCheeseEatsBySlot.TryGetValue(slot, out list) || list == null) continue;
                bool hasLease = HasActiveHostCheeseLease(slot);
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    PendingCheeseEatRequest req = list[i];
                    if (req.epoch != sessionEpoch || now > req.expiresAt)
                    {
                        list.RemoveAt(i);
                        SendEnvironmentAck(req.source, EnvironmentAckUnknown, req.txn, req.enemyId, 0f);
                        UpdateHostEnvironmentLedger(slot, req.txn, EnvironmentAckUnknown);
                    }
                    else if (hasLease)
                    {
                        list.RemoveAt(i);
                        TryExecuteHostCheeseEat(req.enemyId, slot, req.txn, req.source, false);
                    }
                }
                if (list.Count == 0) pendingCheeseEatsBySlot.Remove(slot);
            }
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
        private delegate void DeliverOrbHit(LifeOrbGunModifier modifier, PlayerController player, float damage,
            bool fatal, HealthHaver target);
        private static DeliverOrbHit deliverOrbHit;

        // The extra member is the footer state byte's bit6 (soul level); it is written/cleared by
        // these two observations only.  An older receiver only masks 16|32, so it reads bit6 as
        // 'no soul': no crash and no wrong path; an older sender leaves it clear, so this build
        // reads 'no soul' for it.  No protocol revision/length/offset changes: only a spare bit in
        // an existing byte of the footer (the rest of the pose payload is untouched).
        public static void LifeOrbSoulStoredPostfix(LifeOrbGunModifier __instance,
            PlayerController source, float damage, bool fatal, HealthHaver target)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return;
            if (!fatal || source == null) return;
            try
            {
                Gun gun = source.CurrentGun;
                if (gun == null) return;
                // The direct truth of a stored soul is the native full-idle switch: only the fatal
                // branch of LifeOrbGunModifier.HandlePlayerDealtDamage sets this exact clip on the
                // gun instance (decompiled/LifeOrbGunModifier.cs:125-131, single-instance guarded),
                // while the burst-damage early-return (:115) never stores a soul and a null
                // OverheadVFX never reaches the full state.  Aligning on the clip means a kill
                // during the reload burst (m_isDealingBurstDamage) cannot set the footer bit, and
                // the bit tracks the state the game's own gun is drawing.
                if (gun.idleAnimation != "life_orb_full_idle") return;
                if (gun.GetComponent<LifeOrbGunModifier>() != __instance) return;
                plugin.lifeOrbStateBits = LifeOrbSoulStateBit; // 0x40 (see the bit table)
                plugin.lifeOrbStored++;
                if (plugin.lifeOrbHookLogs++ < 20)
                    plugin.LogBoth("lifeorb soul stored on this process: gun=" + gun.PickupObjectId
                        + " fatal=1 state-bit=0x40");
            }
            catch (Exception) { }
        }

        // ClearSoul is the only native reset of the stored soul, and the modifier belongs to this
        // player's own 595 gun, so the bit is cleared on every path it takes (reload release,
        // OnDisable while switching away, a lost/disabled gun).  A null current gun is accepted:
        // that is exactly the 'gun gone' case the ticket calls out.
        public static void LifeOrbSoulClearedPostfix(LifeOrbGunModifier __instance, bool disabling, Gun ___m_gun)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            try
            {
                GameManager manager = GameManager.Instance;
                PlayerController player = manager != null ? manager.PrimaryPlayer : null;
                if (!disabling && plugin.sessionStarted && player != null && ___m_gun != null
                    && ___m_gun.PickupObjectId == LifeOrbGunId && ___m_gun.CurrentOwner == player
                    && player.CurrentGun == ___m_gun)
                    plugin.QueueGunVfxEvent(___m_gun, GunVfxLifeOrbRelease);
                if (plugin.lifeOrbStateBits == 0) return;
                plugin.lifeOrbStateBits = 0;
                plugin.lifeOrbCleared++;
                if (plugin.lifeOrbHookLogs++ < 20)
                    plugin.LogBoth("lifeorb soul cleared on this process: disabling="
                        + (disabling ? 1 : 0) + " state-bit=0");
            }
            catch (Exception) { }
        }

        public static bool LifeOrbHitAckPrefix(byte[] data, PeerHandle from)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.ObserveLifeOrbAck(data);
            return true;
        }

        // Read confirmed damage before the dispatcher removes its pending request. The pending
        // retry packet contains the world envelope followed by the original hit payload. Only the
        // burst kind (0x10 after masking off the low two flags) suppresses Life Orb accumulation.
        // Other hits retain the CurrentGun consumer. Fatal still derives from positive applied damage
        // and nonpositive remaining health; the ACK carries no separate fatal bit.
        private void ObserveLifeOrbAck(byte[] data)
        {
            try
            {
                if (!sessionStarted || !IsClient) return;
                if (data == null || data.Length < 22 || data[4] != MsgEnemyHitAck) return;
                uint sequence = BitConverter.ToUInt32(data, 8);
                PendingEnemyHit pending;
                if (!TryGetAckHit(sequence, out pending)) return;
                if ((pending.packet[WorldEnvelopeSize + 6] & 0xFC) == EnemyHitNativePlayerLifeOrbBurst) return;
                if (pending.lifeOrbObserved) { lifeOrbConfirmDedup++; return; }
                pending.lifeOrbObserved = true;
                ConfirmLifeOrbHit(data);
            }
            catch (Exception) { }
        }

        // Terminal ACK: sequence u32@8, applied f32@12, remaining f32@16, target id u16@20.
        // Bind the native handler once, as with Punchout; fall back on older runtimes
        // that cannot open a delegate to the private method.
        private void ConfirmLifeOrbHit(byte[] data)
        {
            uint sequence = BitConverter.ToUInt32(data, 8);
            float applied = BitConverter.ToSingle(data, 12);
            float remaining = BitConverter.ToSingle(data, 16);
            int id = BitConverter.ToUInt16(data, 20);
            if (!(applied > 0f) || !IsFinite(applied) || !IsFinite(remaining)) return;
            // Claim the sequence before the modifier can synchronously dispatch another batch.
            if (LifeOrbAckSeen(sequence)) { lifeOrbConfirmDedup++; return; }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController local = gm != null ? gm.PrimaryPlayer : null;
            Gun gun = local != null ? local.CurrentGun : null;
            if (gun == null || gun.PickupObjectId != LifeOrbGunId) { lifeOrbConfirmMissed++; return; }
            LifeOrbGunModifier modifier = null;
            try { modifier = gun.GetComponent<LifeOrbGunModifier>(); }
            catch (Exception) { }
            if (modifier == null) { lifeOrbConfirmMissed++; return; }
            // momus RF-1: the target is best effort.  A fatal ack often arrives after the 0x1A final
            // state already removed the enemy from enemyStates, and the native handler tolerates a
            // null target (it still stores the soul; the target only feeds its last-target
            // accumulation and the enemy-side kill VFX this ticket does not own).  The hit therefore
            // still gets delivered once, with target=null, and a missing target never counts as a miss.
            HealthHaver target = null;
            EnemyState enemy;
            if (enemyStates.TryGetValue(id, out enemy) && enemy != null && enemy.actor != null)
                target = enemy.actor.healthHaver;
            bool fatal = remaining <= 0f;
            MethodInfo handler = LifeOrbDealtHandler();
            if (handler == null)
            {
                if (lifeOrbA2aUnavailable == 0)
                {
                    lifeOrbA2aUnavailable = 1;
                    LogBoth("Life Orb A2a unavailable: LifeOrbGunModifier.HandlePlayerDealtDamage not"
                        + " resolved; confirmed hits are not delivered (B column falls back to"
                        + " UNCOVERED, not to a claimed pass).");
                }
                return;
            }
            try
            {
                if (deliverOrbHit != null) deliverOrbHit(modifier, local, applied, fatal, target);
                else handler.Invoke(modifier, new object[] { local, applied, fatal, target });
                lifeOrbConfirmDelivered++;
                if (lifeOrbHookLogs++ < 40)
                    LogBoth("lifeorb confirmed hit delivered: seq=" + sequence + " applied=" + applied
                        + " remaining=" + remaining + " fatal=" + (fatal ? 1 : 0)
                        + " target=" + (target != null));
            }
            catch (Exception error)
            {
                if (lifeOrbA2aUnavailable == 0)
                {
                    lifeOrbA2aUnavailable = 1;
                    Exception inner = error != null ? error.InnerException : null;
                    LogBoth("Life Orb A2a delivery failed: "
                        + (inner != null ? inner.Message : (error != null ? error.Message : "unknown")));
                }
            }
        }

        private bool LifeOrbAckSeen(uint sequence)
        {
            // Hits are numbered per session. ACK 1 can arrive late, even inside ACK 2's callback.
            if (lifeOrbAckEpoch != sessionEpoch)
            {
                Array.Clear(lifeOrbAckRing, 0, lifeOrbAckRing.Length);
                lifeOrbAckCursor = 0;
                lifeOrbAckEpoch = sessionEpoch;
            }
            for (int i = 0; i < lifeOrbAckRing.Length; i++)
                if (lifeOrbAckRing[i] == sequence) return true;
            lifeOrbAckRing[lifeOrbAckCursor] = sequence;
            lifeOrbAckCursor = (lifeOrbAckCursor + 1) % lifeOrbAckRing.Length;
            return false;
        }

        private static MethodInfo LifeOrbDealtHandler()
        {
            if (lifeOrbDealtHandlerResolved) return lifeOrbDealtHandler;
            lifeOrbDealtHandlerResolved = true;
            try
            {
                lifeOrbDealtHandler = AccessTools.Method(typeof(LifeOrbGunModifier),
                    "HandlePlayerDealtDamage",
                    new Type[] { typeof(PlayerController), typeof(float), typeof(bool), typeof(HealthHaver) });
            }
            catch (Exception) { lifeOrbDealtHandler = null; }
            if (lifeOrbDealtHandler != null)
            {
                try { deliverOrbHit = (DeliverOrbHit)Delegate.CreateDelegate(typeof(DeliverOrbHit), lifeOrbDealtHandler); }
                catch (Exception) { deliverOrbHit = null; }
            }
            return lifeOrbDealtHandler;
        }
    }
}
