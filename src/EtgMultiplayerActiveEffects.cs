using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Dungeonator;
using System.Net;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // R9 (plan 12.3) active-item profiles:
    //   profile 1  projectile / explosion / targeted attack
    //   profile 2  goop circle (a targeted attack's own doesGoop part)
    //   profile 3  goop line (the directional attack family's doesGoop part)
    //   profile 4  radial control / time-stop (the radius family's enemy time-scale programme)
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
    //   consumption - the owner's own Use() still runs in full, so numberOfUses/consumable/cooldown
    //                 behave exactly as in the game; a rejected use keeps that consumption (the plan
    //                 allows it: rejection withdraws the prediction, not the item's own rules).
    //   delivery    - the request is retransmitted until the host's answer for that ordinal arrives;
    //                 the host's per-slot watermark makes the retransmissions execute exactly once.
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
        //   MsgActiveItemUse (0x5B, client -> host): [5] slot, [6] flags, [7] revision,
        //     [8..11] int itemId, [12..15] uint ordinal, [16..19] float x, [20..23] float y,
        //     [24] profile, [25..27] reserved
        //   MsgActiveItemUsed (0x5E, host -> everyone): [5] result, [6] reason, [7] revision,
        //     [8..11] itemId, [12..15] ordinal, [16..19] float x, [20..23] float y,
        //     [24] profile, [25] initiator slot (from protocol 34; a receiver keys its
        //     once-per-activation application by owner+ordinal), [26..27] reserved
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
        // 反例（`r1-20260917-213806-417`）：主机执行了那次爆炸（fx=2），三个客户端 fx=0——
        // 尸体是没了，但**表现**没有跨端。这条消息把"炸了哪几具"带过去，接收端只重放表现
        // （那件道具自己的特效预制体 + 它自己的震屏设置），不带任何伤害。
        private const byte MsgCorpseBlastFx = 0x8A;
        private const int CorpseBlastFxHeader = 12;   // [8..12) = itemId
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
        private readonly List<GameObject> corpseBlastScratch = new List<GameObject>();
        private readonly List<Vector2> corpseBlastPoints = new List<Vector2>();
        private readonly List<byte> corpseBlastFlags = new List<byte>();
        private readonly List<Vector2> corpseBlastDirections = new List<Vector2>();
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
        private byte damageCreditGeneration = 1;
        private float damageCreditLedgerTotal;
        private long damageCreditLedgerEvents;
        private float damageCreditSentTotal;
        private float damageCreditNextSendAt;
        private uint damageCreditSequence;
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
        private string activeItemDamageCreditLast = "none";
        private long activeItemDamageCreditReceived;
        private float activeItemDamageCreditAppliedAmount;
        private long activeItemDamageCreditIgnored;
        // Receiver side: the ledger generation this process is applying and the total of it that it
        // has already applied.  The cumulative message is what makes duplicates harmless; the last
        // update sequence is kept as evidence, not as a dedupe key.
        private byte damageCreditAppliedGeneration;
        private float damageCreditAppliedTotal;
        private uint damageCreditAppliedSequence;
        private float activeItemDamageCreditAppliedTotal;
        // Diagnostic accessor for the fixtures: the longest shield window any slot still has open, in
        // seconds (0 when none).  A field, not a property, because the fixture bridge reads fields; it
        // is recomputed from the real window bookkeeping every tick, and only the host tracks windows,
        // so on a client it stays 0.  *Private* on purpose: the bridge looks members up with
        // `Instance|NonPublic`, so a public field is invisible to it and every read of this one returned
        // the callers' fallback - measured as a shield assertion that passed on its own fallback.
        private float activeItemShieldRemainingForTest;
        // slot -> the moment the authoritative shield window ends.  The owner's own shield runs
        // natively; this is the part the host needs in order to stop *its* projectiles at that body.
        private readonly Dictionary<int, float> activeItemShieldUntil = new Dictionary<int, float>();
        private readonly List<uint> activeItemShieldRemovals = new List<uint>();
        private string activeItemUseLast = "none", activeItemUseLastReject = "none";
        // The host's accepted point, kept on every peer so the fixtures can read where the effect was
        // announced without re-deriving it.
        private string activeItemUseLastAccepted = "none";
        private uint activeItemUseOrdinal;
        private byte[] lastActiveItemRequestPacket;
        // The newest request per profile: one activation can produce more than one (a strike and the
        // goop of the same item), so "the last request" is not one packet - measured as a dedupe
        // assertion that sent the wrong profile's bytes 100 times and counted zero replays.
        private readonly byte[][] lastActiveItemRequestByProfile = new byte[16][];
        private readonly Dictionary<int, uint> activeItemWatermarks = new Dictionary<int, uint>();
        // Keyed per (slot, item, profile): one native activation can submit two parts (a strike and
        // the goop that belongs to the same item), and a single per-slot interval rejected the second
        // part of the very same use - measured as "profile=2 item=443 ordinal=2 reason=4 [inside the
        // acceptance interval]" on a use whose strike had just been accepted.
        private readonly Dictionary<long, float> activeItemNextAllowed = new Dictionary<long, float>();

        private static long ActiveItemRateKey(int slot, int itemId, byte profile)
        {
            return ((long)slot << 40) | ((long)(uint)itemId << 8) | profile;
        }

        private sealed class PendingActiveItemRequest
        {
            public int itemId;
            public uint ordinal;
            public byte profile;
            public Vector2 point;
            // Profile 11: the initiator's own two synergy answers (see `ActiveItemRequestFlagsOffset`).
            public byte flags;
            public int attempts;
            public float nextAttemptAt;
            public float deadline;
        }

        private readonly List<PendingActiveItemRequest> activeItemPending =
            new List<PendingActiveItemRequest>();

        private void InstallActiveItemHooks(Harmony harmony)
        {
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
            // Profile 5 (shield/immunity).  Unlike the profiles above this one is *additive*: the
            // owner's shield is its own native behaviour (an attached object, a pose lock and the
            // collision rule that destroys incoming projectiles on this process), and the missing part
            // is the authoritative world's knowledge of the window - the host's own projectile is what
            // has to stop at that body.  So the prefix reports and lets the original run.
            MethodInfo shield = AccessTools.Method(typeof(ActiveShieldItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            if (shield != null)
            {
                harmony.Patch(shield, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ActiveItemShieldPrefix")));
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
            LogBoth(installed == 11
                ? "Active-item profile hooks installed (DoStrike + 2x HandleEngoopening + radial control"
                    + " + shield + heal + escape + spawn-object + room-object + escape-rope"
                    + " + damage credit)."
                : "Active-item profile hooks PARTIAL: installed=" + installed + "/11 (targeted strike="
                    + (strike != null) + " goop circle=" + (circle != null) + " goop line=" + (line != null)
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

        // Profile 3: the directional family's goop line.  The wire carries the native start point;
        // the host derives the direction from its own replicated position (the native code derives it
        // from the same two points), so no geometry value is ever trusted from the wire.
        public static bool ActiveItemGoopLinePrefix(DirectionalAttackActiveItem __instance, Vector2 startPoint)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController owner = plugin == null ? null : plugin.LocalOwnerForActiveItem(__instance);
            if (owner == null) return true;
            if (!plugin.IsManagedActiveProfile(__instance, ActiveProfileGoopLine)) return true;
            plugin.SubmitActiveProfile(__instance, ActiveProfileGoopLine, startPoint);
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
            plugin.SubmitActiveProfile(__instance, ActiveProfileRadialControl, owner.CenterPosition);
            return false;
        }

        // Profile 5: the shield.  The report is additive - the owner keeps its native shield (its own
        // object, pose lock and local collision rule), and the host learns the window so its own
        // projectiles stop at that body instead of passing through a player the host has no collider for.
        public static bool ActiveItemShieldPrefix(ActiveShieldItem __instance, PlayerController user)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController owner = plugin == null ? null : plugin.LocalOwnerForActiveItem(__instance);
            if (owner != null && plugin.IsManagedActiveProfile(__instance, ActiveProfileShield))
                plugin.SubmitActiveProfile(__instance, ActiveProfileShield, owner.CenterPosition, false);
            return true;
        }

        // Profile 6: the heal's own "every player" rule.  The prefix reports and lets the original run:
        // the user's own body is healed by the native code in this process, and every *other* body is
        // healed by its own process when the host's answer arrives, each exactly once per activation.
        public static bool ActiveItemHealPrefix(HealPlayerItem __instance, PlayerController user)
        {
            EtgMultiplayerPlugin plugin = Instance;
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
            plugin.SubmitActiveProfile(__instance, ActiveProfileEscape, owner.CenterPosition);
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
            if (user.IsInMinecart)
            {
                RoomHandler riderRoom = user.CurrentRoom;
                if (riderRoom != null && riderRoom.CompletelyPreventLeaving) return true;
                MineCartController cart = user.currentMineCart;
                if (cart != null) cart.EvacuateSpecificPlayer(user, true);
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
            byte flags)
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
            activeItemUseOrdinal++;
            PendingActiveItemRequest pending = new PendingActiveItemRequest();
            pending.itemId = itemId;
            pending.ordinal = activeItemUseOrdinal;
            pending.profile = profile;
            pending.point = point;
            pending.flags = flags;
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
        private void ApplyHealOnThisProcess(HealPlayerItem heal, int initiatorSlot, uint ordinal)
        {
            ulong key = ActiveItemHealKey(initiatorSlot, ordinal);
            if (activeItemHealAppliedKeys.Contains(key)) return;
            MarkActiveItemHealApplied(initiatorSlot, ordinal);
            if (heal == null) return;
            float amount = heal.healingAmount;
            if (!(amount > 0f)) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController local = gm != null ? gm.PrimaryPlayer : null;
            if (local == null || local.healthHaver == null || !local.healthHaver.IsAlive) return;
            if (heal.IsOrange)
            {
                // The item's own "+1 maximum health" half, exactly as the native DoEffect applies it
                // (an ownerless additive Health modifier, then a recalculation) and *before* the heal,
                // so the heal's own clamp then uses the wider maximum - which is what makes the item's
                // 1000-point healing amount land on the same value on every body.
                StatModifier orange = new StatModifier();
                orange.amount = 1f;
                orange.modifyType = StatModifier.ModifyMethod.ADDITIVE;
                orange.statToBoost = PlayerStats.StatType.Health;
                local.ownerlessStatModifiers.Add(orange);
                local.stats.RecalculateStats(local);
            }
            local.healthHaver.ApplyHealing(amount);
            activeItemHealApplied++;
            activeItemHealAmountLast = amount;
            LogBoth("Authoritative heal " + heal.PickupObjectId + " from slot " + initiatorSlot + " ordinal "
                + ordinal + " applied to this process's own body (+" + amount + ")");
        }

        // Retransmission is what makes the suppressed local effect safe: the owner consumed the item
        // natively already, so a request lost silently would be an item spent with nothing in the
        // world.  The host answers duplicates by re-announcing the executed point, never by
        // executing it twice.
        private void SendActiveItemRequest(PendingActiveItemRequest pending)
        {
            pending.attempts++;
            pending.nextAttemptAt = Time.unscaledTime + ActiveItemRetryInterval;
            activeItemUseSent++;
            if (!HasManualPeer)
            {
                activeItemUseInvalid++;
                activeItemPending.Remove(pending);
                LogBoth("Active-item use profile=" + pending.profile + " item=" + pending.itemId
                    + " dropped: no host connection");
                return;
            }
            SendWorldPacket(BuildActiveItemRequest(pending), manualPeer);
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

        private byte[] BuildActiveItemRequest(PendingActiveItemRequest pending)
        {
            byte[] packet = new byte[ActiveItemUseDatagramSize];
            Array.Copy(BitConverter.GetBytes(Magic), 0, packet, 0, 4);
            packet[4] = MsgActiveItemUse;
            packet[5] = mySlot;
            packet[6] = 0;
            packet[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(pending.itemId), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(pending.ordinal), 0, packet, 12, 4);
            Array.Copy(BitConverter.GetBytes(pending.point.x), 0, packet, 16, 4);
            Array.Copy(BitConverter.GetBytes(pending.point.y), 0, packet, 20, 4);
            packet[ActiveItemProfileOffset] = pending.profile;
            packet[ActiveItemRequestFlagsOffset] = pending.flags;
            lastActiveItemRequestPacket = packet;
            if (pending.profile < lastActiveItemRequestByProfile.Length)
                lastActiveItemRequestByProfile[pending.profile] = packet;
            return packet;
        }

        private void TickActiveItemRequests(float dt)
        {
            if (activeItemPending.Count == 0) return;
            if (!IsClient) { activeItemPending.Clear(); return; }
            float now = Time.unscaledTime;
            for (int i = activeItemPending.Count - 1; i >= 0; i--)
            {
                PendingActiveItemRequest pending = activeItemPending[i];
                if (now >= pending.deadline || pending.attempts >= ActiveItemMaxAttempts)
                {
                    activeItemUseAbandoned++;
                    activeItemPending.RemoveAt(i);
                    LogBoth("Active-item request abandoned profile=" + pending.profile + " item="
                        + pending.itemId + " ordinal=" + pending.ordinal + " attempts=" + pending.attempts
                        + " (the item's own consumption already happened locally)");
                    continue;
                }
                if (now >= pending.nextAttemptAt) SendActiveItemRequest(pending);
            }
        }

        // ---- host side ----

        private void HandleActiveItemUse(byte[] packet, PeerHandle source)
        {
            if (IsClient || !hosting || packet.Length < ActiveItemUseDatagramSize) return;
            if (packet[7] != ProtocolRevision) { activeItemUseInvalid++; return; }
            Peer connection;
            if (!peers.TryGetValue(source, out connection) || connection.assignedSlot <= 0) return;
            int itemId = BitConverter.ToInt32(packet, 8);
            uint ordinal = BitConverter.ToUInt32(packet, 12);
            Vector2 point = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            byte profile = packet[ActiveItemProfileOffset];
            // 发起端对"自己身上有没有这两个协同"的结论（只有 profile 11 读它，见
            // `ActiveItemRequestFlagsOffset`）。
            byte requestFlags = packet[ActiveItemRequestFlagsOffset];
            uint watermark;
            bool replayed = activeItemWatermarks.TryGetValue(connection.assignedSlot, out watermark)
                && ordinal <= watermark;
            if (replayed)
            {
                // A retransmission answers with the same accepted point and never runs the effect
                // again: the owner retries until it hears back, so at-least-once delivery becomes
                // exactly-once execution.
                activeItemUseDuplicates++;
                SendActiveItemUsed(connection.assignedSlot, itemId, ordinal, profile, point,
                    ActiveItemResultExecuted, ActiveItemReasonNone);
                return;
            }
            if (!IsFinite(point.x) || !IsFinite(point.y))
            {
                activeItemUseInvalid++;
                RejectActiveItemUse(connection, itemId, ordinal, profile, ActiveItemReasonRange,
                    "point is not finite");
                return;
            }
            // The item has to exist in this build and really have the capability this profile is
            // about; the numbers come from this process's own database, never from the wire.
            PlayerItem item = null;
            try { item = PickupObjectDatabase.GetById(itemId) as PlayerItem; }
            catch (Exception) { item = null; }
            if (item == null || !IsManagedActiveProfile(item, profile))
            {
                activeItemUseRejected++;
                RejectActiveItemUse(connection, itemId, ordinal, profile, ActiveItemReasonProfile,
                    "item does not provide profile " + profile + " in this build");
                return;
            }
            // The reported point has to be a place this item could really reach from where its user
            // actually is: the reach is the item's own, and the position is the one the session
            // already replicates for that peer.
            Vector2 origin;
            if (!TryCoopPosition(connection.assignedSlot, out origin))
            {
                activeItemUseRejected++;
                RejectActiveItemUse(connection, itemId, ordinal, profile, ActiveItemReasonAbsentUser,
                    "the initiator has no replicated position");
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
                RejectActiveItemUse(connection, itemId, ordinal, profile, ActiveItemReasonRange,
                    "distance=" + distance + " reach=" + reach);
                return;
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
                RoomHandler toRoom = fromRoom != null ? PickEscapeDestination() : null;
                if (fromRoom == null || toRoom == null)
                {
                    activeItemUseRejected++;
                    RejectActiveItemUse(connection, itemId, ordinal, profile, ActiveItemReasonProfile,
                        fromRoom == null ? "the initiator is not in a resolvable room"
                            : "no legal destination room on this floor");
                    return;
                }
                pendingEscapeFrom = fromRoom;
                pendingEscapeTo = toRoom;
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
                    RejectActiveItemUse(connection, itemId, ordinal, profile, ActiveItemReasonProfile,
                        prefab == null ? "the item's own spawn prefab is not an entity in this build"
                            : "the initiator is not in a resolvable room");
                    return;
                }
                if (summon != null && summon.RequireEnemiesInRoom
                    && room.GetActiveEnemiesCount(RoomHandler.ActiveEnemyType.All) == 0)
                {
                    activeItemSummonRefused++;
                    activeItemUseRejected++;
                    RejectActiveItemUse(connection, itemId, ordinal, profile, ActiveItemReasonProfile,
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
                    RejectActiveItemUse(connection, itemId, ordinal, profile, ActiveItemReasonProfile,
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
                    RejectActiveItemUse(connection, itemId, ordinal, profile, ActiveItemReasonProfile,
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
                RejectActiveItemUse(connection, itemId, ordinal, profile, ActiveItemReasonBusy,
                    "inside the acceptance interval");
                return;
            }
            activeItemWatermarks[connection.assignedSlot] = ordinal;
            activeItemNextAllowed[rateKey] = Time.unscaledTime + ActiveItemMinInterval;
            activeItemUseAccepted++;
            // R9.13: the item's own effect is this activation's window.  Everything the game's own
            // damage path credits while this call runs belongs to the initiator's activation; the
            // over-time halves of a family (goop ticks, a summoned entity's shots) run outside it and
            // are not carried, which is stated rather than assumed.
            // The reported point falls back to the requested one if the effect itself threw, so the
            // answer still names where the authority was aiming rather than a zero vector.
            Vector2 applied = point;
            try
            {
                applied = ExecuteAuthoritativeActiveProfile(connection.assignedSlot, itemId, item, profile,
                    point, origin, ordinal, requestFlags);
            }
            catch (Exception error)
            {
                // A family whose effect threw after it already dealt damage still owes its owners the
                // cooldown that damage credited: the ledger already holds those events.
                LogBoth("Active-item execution failed (the damage it already dealt is still credited): "
                    + error.Message);
            }
            activeItemUseExecuted++;
            activeItemUseLast = "profile=" + profile + " item=" + itemId + " ordinal=" + ordinal + " slot="
                + connection.assignedSlot + " point=" + point + " applied=" + applied;
            LogBoth("Active-item use executed: " + activeItemUseLast);
            SendActiveItemUsed(connection.assignedSlot, itemId, ordinal, profile, applied,
                ActiveItemResultExecuted, ActiveItemReasonNone);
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
                || profile == ActiveProfileCorpseBlast)
                return ActiveItemNoReachCheck;
            return 2f;
        }

        private void RejectActiveItemUse(Peer connection, int itemId, uint ordinal, byte profile, byte reason,
            string detail)
        {
            activeItemUseLastReject = "profile=" + profile + " item=" + itemId + " ordinal=" + ordinal
                + " reason=" + reason + " [" + detail + "]";
            LogBoth("Active-item use rejected: " + activeItemUseLastReject);
            SendActiveItemUsed(connection.assignedSlot, itemId, ordinal, profile, Vector2.zero,
                ActiveItemResultRejected, reason);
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
            List<GameObject> corpses = StaticReferenceManager.AllCorpses;
            corpseBlastScratch.Clear();
            for (int i = 0; i < corpses.Count; i++)
            {
                GameObject corpse = corpses[i];
                if (corpse == null) continue;
                if (corpse.GetComponent<tk2dBaseSprite>() == null) continue;
                if (corpse.transform.position.GetAbsoluteRoom() != room) continue;
                corpseBlastScratch.Add(corpse);
            }
            int exploded = corpseBlastScratch.Count;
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
                // 远端发起的补射因此没有归属可挂——记成"未归属的原生伤害"，与尸体爆炸本身同一类，
                // 不假装它计进了发起者的账。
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
                try { Exploder.Explode((Vector3)center, blast.CorpseExplosionData, Vector2.zero, null, true); }
                catch (Exception error) { LogBoth("Corpse blast explosion failed: " + error.Message); }
                try { corpses.Remove(corpse); } catch (Exception) { }
                try { SpawnManager.Despawn(corpse); } catch (Exception) { UnityEngine.Object.Destroy(corpse); }
            }
            activeItemCorpseBlastExploded += exploded;
            corpseBlastScratch.Clear();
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
            int start = 0;
            while (start < corpseBlastPoints.Count)
            {
                int count = Math.Min(CorpseBlastFxMaxPoints, corpseBlastPoints.Count - start);
                byte[] packet = new byte[CorpseBlastFxHeader + count * CorpseBlastFxPointSize];
                Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), 0, packet, 0, 4);
                packet[4] = MsgCorpseBlastFx;
                packet[6] = (byte)count;
                packet[7] = ProtocolRevision;
                Array.Copy(BitConverter.GetBytes(itemId), 0, packet, 8, 4);
                for (int i = 0; i < count; i++)
                {
                    Vector2 point = corpseBlastPoints[start + i];
                    int at = CorpseBlastFxHeader + i * CorpseBlastFxPointSize;
                    Array.Copy(BitConverter.GetBytes(QuantiseCorpsePosition(point.x)), 0, packet, at, 2);
                    Array.Copy(BitConverter.GetBytes(QuantiseCorpsePosition(point.y)), 0, packet, at + 2, 2);
                    Vector2 direction = start + i < corpseBlastDirections.Count
                        ? corpseBlastDirections[start + i] : Vector2.zero;
                    Array.Copy(BitConverter.GetBytes(QuantiseCorpseDirection(direction.x)), 0,
                        packet, at + 4, 2);
                    Array.Copy(BitConverter.GetBytes(QuantiseCorpseDirection(direction.y)), 0,
                        packet, at + 6, 2);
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
            int itemId = BitConverter.ToInt32(data, 8);
            CorpseExplodeActiveItem blast = null;
            try { blast = PickupObjectDatabase.GetById(itemId) as CorpseExplodeActiveItem; }
            catch (Exception) { blast = null; }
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
                    if (fx.doScreenShake && gm != null && gm.MainCameraController != null)
                        gm.MainCameraController.DoScreenShake(fx.ss, point);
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
        // per accepted use.  Returns the point the effect really used.
        private Vector2 ExecuteAuthoritativeActiveProfile(int slot, int itemId, PlayerItem item, byte profile,
            Vector2 point, Vector2 origin, uint ordinal, byte requestFlags)
        {
            // R11（计划 14.1）：这一整段就是"权威端替 slot 跑了一次激活"。同步产生的原生伤害
            // （爆炸、打击、护盾/补射……）因此有**显式因果**：`BeforeEnemyDamage` 先看这里，
            // 再退回那条"最近 4 秒谁按过 Blank"的窗口启发式。try/finally 保证异常路径也复位，
            // 否则一次抛出的激活会把后面所有伤害都记到它头上。
            int previousEffectSlot = applyingEffectSlot;
            string previousEffectCause = applyingEffectCause;
            applyingEffectSlot = slot;
            applyingEffectCause = "profile=" + profile + " item=" + itemId + " ordinal=" + ordinal;
            // 延后的那一半（原生爆炸协程）靠这个有界窗口认领：见 `EffectCauseSeconds`。
            effectCauseSlot = slot;
            effectCauseUntil = Time.unscaledTime + EffectCauseSeconds;
            try
            {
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
                    manager.TimedAddGoopCircle(point, targeted.goopRadius, 1f);
                    activeItemGoopCircleAccepted++;
                    return point;
                }
                // Profile 3: the host derives the line exactly as the item's own code does - from its
                // own replicated position, the reported start point's direction, and the item's own
                // startDistance/attackLength/barrageRadius.  No geometry value is trusted from the wire.
                if (profile == ActiveProfileGoopLine)
                {
                    DirectionalAttackActiveItem directional = (DirectionalAttackActiveItem)item;
                    Vector2 direction = point - origin;
                    float length = direction.magnitude;
                    if (length < 0.01f)
                    {
                        activeItemUseInvalid++;
                        LogBoth("Authoritative goop line for " + itemId + " on slot " + slot
                            + " had no direction; not applied");
                        return origin;
                    }
                    direction = direction / length;
                    Vector2 start = origin + direction * directional.startDistance;
                    Vector2 end = start + direction * directional.attackLength;
                    DeadlyDeadlyGoopManager lineManager =
                        DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(directional.goopDefinition);
                    lineManager.TimedAddGoopLine(start, end, directional.barrageRadius, 1f);
                    activeItemGoopLineAccepted++;
                    return start;
                }
                if (profile == ActiveProfileRadialControl)
                {
                // Profile 4: the control family.  The host selects its own live enemies around the
                // initiator's replicated position (the item's own radius decides) and runs the item's
                // own in/hold/out programme with its own numbers - nothing about the affected set or
                // the strength comes from the wire.
                RadialSlowItem control = (RadialSlowItem)item;
                int affected = 0;
                float radius = control.EffectRadius;
                foreach (KeyValuePair<int, EnemyState> pair in enemyStates)
                {
                    AIActor actor = pair.Value.actor;
                    if (actor == null || pair.Value.floor != hostFloorCounter) continue;
                    if (actor.healthHaver == null || actor.healthHaver.IsDead) continue;
                    if (!actor.IsNormalEnemy) continue;
                    Vector2 at = actor.CenterPosition;
                    if (((at - origin).sqrMagnitude) > radius * radius) continue;
                    StartCoroutine(HostRadialControl(actor, control.InTime, control.HoldTime, control.OutTime,
                        control.MaxTimeModifier));
                    affected++;
                }
                activeItemRadialControlAccepted++;
                activeItemRadialControlTargets += affected;
                LogBoth("Authoritative radial control for " + itemId + " on slot " + slot + " at " + origin
                    + " radius=" + radius + " affected=" + affected + " hold=" + control.HoldTime
                    + " max=" + control.MaxTimeModifier);
                return point;
            }
            // Profile 5: the shield window.  The host does not run the owner's shield (that is the
            // owner's own native behaviour); what it needs is the window, so its own projectiles stop
            // at that body - measured on the previous candidate as a projectile that passed through the
            // shielded player and died on the floor instead.
            if (profile == ActiveProfileShield)
            {
                ActiveShieldItem shield = (ActiveShieldItem)item;
                activeItemShieldUntil[slot] = Time.unscaledTime + shield.MaxShieldTime;
                activeItemShieldAccepted++;
                LogBoth("Authoritative shield window for " + itemId + " on slot " + slot + " until +"
                    + shield.MaxShieldTime + "s at " + origin);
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
                if (from == null || to == null) return origin;
                activeItemEscapeAccepted++;
                activeItemEscapeAuthorityRoom = new Vector2(to.area.basePosition.x, to.area.basePosition.y);
                activeItemEscapeDestination = "slot=" + slot + " from=" + from.area.basePosition
                    + " to=" + to.area.basePosition + " name=" + RoomName(to);
                LogBoth("Authoritative escape for " + itemId + " on slot " + slot + ": "
                    + activeItemEscapeDestination);
                StartCoroutine(HostEscapeWorldHalf(from, to, slot, ordinal));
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
                if (prefab == null || room == null) return origin;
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
                if (!cell.HasValue || folding.TableToSpawn == null) return origin;
                FlippableCover cover = SpawnFoldingTableAuthoritative(cell.Value);
                if (cover == null)
                {
                    activeItemRoomObjectRefused++;
                    LogBoth("Authoritative room object for " + itemId + " on slot " + slot
                        + " could not be created at " + cell.Value);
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
                if (from == null || to == null) return origin;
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
            return origin;
            }
            catch (Exception error)
            {
                activeItemUseInvalid++;
                LogBoth("Authoritative active profile " + profile + " for " + itemId + " on slot " + slot
                    + " failed: " + error.Message);
                return point;
            }
            finally
            {
                applyingEffectSlot = previousEffectSlot;
                applyingEffectCause = previousEffectCause;
            }
        }

        // The item's own destination rule for the plain-room branch (`TeleporterPrototypeItem`'s final
        // else): the first room of a shuffled pass that is a standard, non-trap room that ever had
        // enemies, or a reward room, or the shop.  The floor-changing branches (next floor, secret
        // floor, the creepy eye room, boss foyer) are deliberately *not* part of this profile: a client's
        // press must not change the floor, and the plan's rule is that a teleport may not step over a
        // floor or room the session has not authorised.  Returns null when the floor offers none.
        private RoomHandler PickEscapeDestination()
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null || gm.Dungeon.data.rooms == null)
                return null;
            List<RoomHandler> rooms = new List<RoomHandler>(gm.Dungeon.data.rooms);
            for (int i = rooms.Count - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                RoomHandler swap = rooms[i];
                rooms[i] = rooms[j];
                rooms[j] = swap;
            }
            for (int i = 0; i < rooms.Count; i++)
            {
                RoomHandler room = rooms[i];
                if (room == null || room.area == null) continue;
                bool standard = room.IsStandardRoom
                    && room.area.PrototypeRoomNormalSubcategory != PrototypeDungeonRoom.RoomNormalSubCategory.TRAP
                    && room.EverHadEnemies;
                if (standard || room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.REWARD
                    || room.IsShop)
                    return room;
            }
            return null;
        }

        private string RoomName(RoomHandler room)
        {
            if (room == null || room.area == null) return "none";
            return room.area.PrototypeRoomName != null ? room.area.PrototypeRoomName : "unnamed";
        }

        // The item's own world half, on the authority: the escape clears the live projectiles of the
        // world (the native `DelayedRoomReset` kills every projectile) and resets the room it left when
        // the native condition holds.  It runs after the initiator's replicated body has really
        // arrived, which is what the native coroutine waits for too.
        private IEnumerator HostEscapeWorldHalf(RoomHandler from, RoomHandler to, int slot, uint ordinal)
        {
            float deadline = Time.unscaledTime + 6f;
            while (Time.unscaledTime < deadline)
            {
                Vector2 at;
                if (TryCoopPosition(slot, out at) && at != Vector2.zero)
                {
                    RoomHandler now = GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(at.ToIntVector2());
                    if (now == to) break;
                }
                yield return null;
            }
            int cleared = 0;
            ReadOnlyCollection<Projectile> live = StaticReferenceManager.AllProjectiles;
            for (int i = live.Count - 1; i >= 0; i--)
            {
                Projectile projectile = live[i];
                if (projectile == null) continue;
                try { projectile.DieInAir(); cleared++; }
                catch (Exception) { }
            }
            bool reset = from != null
                && (from.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear) || !from.EverHadEnemies);
            if (reset)
            {
                try { from.ResetPredefinedRoomLikeDarkSouls(); }
                catch (Exception error)
                {
                    LogBoth("Escape room reset for " + RoomName(from) + " failed: " + error.Message);
                }
            }
            activeItemEscapeWorldHalves++;
            activeItemEscapeProjectilesCleared += cleared;
            LogBoth("Authoritative escape world half for slot " + slot + " ordinal " + ordinal + ": cleared "
                + cleared + " projectile(s), reset=" + reset + " left=" + RoomName(from)
                + " arrived=" + RoomName(to));
        }

        // The initiator's own body is the only body an escape moves (the item's own rule), so the
        // receiving end resolves the authority's destination room in its own dungeon and uses the same
        // native teleport the item's own code uses.
        private void ApplyEscapeOnThisProcess(Vector2 destinationBase, int initiatorSlot, uint ordinal)
        {
            ulong key = ActiveItemHealKey(initiatorSlot, ordinal);
            if (activeItemEscapeAppliedKeys.Contains(key)) return;
            activeItemEscapeAppliedKeys.Add(key);
            if (activeItemEscapeAppliedKeys.Count > ActiveItemHealKeyCapacity)
                activeItemEscapeAppliedKeys.RemoveAt(0);
            if (!IsClient || mySlot != initiatorSlot) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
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
                return;
            }
            PlayerController local = gm.PrimaryPlayer;
            if (local == null || local.healthHaver == null || !local.healthHaver.IsAlive) return;
            Vector2 target = room.area.basePosition.ToVector2();
            IntVector2? cell = room.GetRandomAvailableCell(new IntVector2(2, 2), CellTypes.FLOOR);
            if (cell.HasValue) target = cell.Value.ToCenterVector2();
            local.TeleportToPoint(target, true);
            activeItemEscapeAppliedRoom = new Vector2(room.area.basePosition.x, room.area.basePosition.y);
            activeItemEscapeApplied++;
            LogBoth("Authoritative escape applied to this process's own body: " + RoomName(room) + " at "
                + target);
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

        // The item's own world half, on the authority: the escape-spin path
        // (`HandleResetAndRespawn_CR`) ends by resetting the room the escape left, under its own
        // condition - the room has room-clear enemies or never had any, and it is not the entrance.
        // Nothing else in the world is touched here: the projectile sweep belongs to the *teleporter*'s
        // `DelayedRoomReset`, not to this item.  The native call carries the game's own guard about the
        // local player standing in that room, which is why this runs after the initiator's replicated
        // body has really arrived - the order the native coroutine uses too.
        private IEnumerator HostRopeWorldHalf(RoomHandler from, RoomHandler to, int slot, uint ordinal)
        {
            float deadline = Time.unscaledTime + 6f;
            while (Time.unscaledTime < deadline)
            {
                Vector2 at;
                if (TryCoopPosition(slot, out at) && at != Vector2.zero)
                {
                    RoomHandler now = GameManager.Instance.Dungeon.data
                        .GetAbsoluteRoomFromPosition(at.ToIntVector2());
                    if (now == to) break;
                }
                yield return null;
            }
            bool eligible = from != null
                && (from.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear) || !from.EverHadEnemies);
            if (eligible)
            {
                try { from.ResetPredefinedRoomLikeDarkSouls(); }
                catch (Exception error)
                {
                    LogBoth("Escape-rope room reset for " + RoomName(from) + " failed: " + error.Message);
                }
            }
            activeItemRopeWorldHalves++;
            LogBoth("Authoritative escape-rope world half for slot " + slot + " ordinal " + ordinal
                + ": eligible=" + eligible + " left=" + RoomName(from) + " arrived=" + RoomName(to));
        }

        // The initiator's own body is the only body this item moves (the item's own rule), so this
        // process resolves the authority's destination room in its own dungeon and places its own body
        // where the item's own code places it: the target room's centred visible clear spot
        // (`HandleResetAndRespawn_CR`'s own placement call).  The world half stays the authority's.
        private void ApplyEscapeRopeOnThisProcess(Vector2 destinationBase, int initiatorSlot, uint ordinal)
        {
            ulong key = ActiveItemHealKey(initiatorSlot, ordinal);
            if (activeItemRopeAppliedKeys.Contains(key)) return;
            activeItemRopeAppliedKeys.Add(key);
            if (activeItemRopeAppliedKeys.Count > ActiveItemHealKeyCapacity)
                activeItemRopeAppliedKeys.RemoveAt(0);
            if (!IsClient || mySlot != initiatorSlot) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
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
                return;
            }
            PlayerController local = gm.PrimaryPlayer;
            if (local == null || local.healthHaver == null || !local.healthHaver.IsAlive) return;
            Vector2 target = room.GetCenteredVisibleClearSpot(3, 3).ToCenterVector2();
            local.TeleportToPoint(target, true);
            activeItemRopeAppliedRoom = new Vector2(room.area.basePosition.x, room.area.basePosition.y);
            activeItemRopeApplied++;
            LogBoth("Authoritative escape rope applied to this process's own body: " + RoomName(room)
                + " at " + target);
        }

        // The item's own programme, applied to the host's real enemy: this is the native
        // RadialSlowItem.ProcessSlow shape (in -> hold -> out), driven by the item's own fields.
        private IEnumerator HostRadialControl(AIActor target, float inTime, float holdTime, float outTime,
            float maxModifier)
        {
            float elapsed = 0f;
            if (inTime > 0f)
                while (elapsed < inTime && target != null && target.healthHaver != null && !target.healthHaver.IsDead)
                {
                    elapsed += BraveTime.DeltaTime;
                    target.LocalTimeScale = Mathf.Lerp(1f, maxModifier, elapsed / inTime);
                    yield return null;
                }
            elapsed = 0f;
            if (holdTime > 0f)
                while (elapsed < holdTime && target != null && target.healthHaver != null && !target.healthHaver.IsDead)
                {
                    elapsed += BraveTime.DeltaTime;
                    target.LocalTimeScale = maxModifier;
                    yield return null;
                }
            elapsed = 0f;
            if (outTime > 0f)
                while (elapsed < outTime && target != null && target.healthHaver != null && !target.healthHaver.IsDead)
                {
                    elapsed += BraveTime.DeltaTime;
                    target.LocalTimeScale = Mathf.Lerp(maxModifier, 1f, elapsed / outTime);
                    yield return null;
                }
            if (target != null) target.LocalTimeScale = 1f;
        }

        private void SendActiveItemUsed(int slot, int itemId, uint ordinal, byte profile, Vector2 point,
            byte result, byte reason)
        {
            byte[] packet = new byte[ActiveItemUseDatagramSize];
            Array.Copy(BitConverter.GetBytes(Magic), 0, packet, 0, 4);
            packet[4] = MsgActiveItemUsed;
            packet[5] = result;
            packet[6] = reason;
            packet[7] = ProtocolRevision;
            // The answer is broadcast to every peer, so it names the activation's owner in the first
            // reserved byte: a receiver has to key its own once-per-activation application by
            // (initiator, ordinal) and two peers can both start their own ordinals at one.
            packet[25] = (byte)slot;
            Array.Copy(BitConverter.GetBytes(itemId), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(ordinal), 0, packet, 12, 4);
            Array.Copy(BitConverter.GetBytes(point.x), 0, packet, 16, 4);
            Array.Copy(BitConverter.GetBytes(point.y), 0, packet, 20, 4);
            packet[ActiveItemProfileOffset] = profile;
            BroadcastWorldPacket(packet);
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
            // The first events of a session are logged one by one (that is the evidence a fixture
            // reads), and after that only every two-hundredth: a firefight can credit thousands of
            // events and the ledger does not need a log line per bullet.
            if (damageCreditLedgerEvents <= 40 || damageCreditLedgerEvents % 200 == 0)
            {
                damageCreditLogged++;
                LogBoth("Damage credit recorded: events=" + damageCreditLedgerEvents + " amount=" + amount
                    + " ledgerTotal=" + damageCreditLedgerTotal + " fatal=" + fatal);
            }
            activeItemDamageCreditEvents = damageCreditLedgerEvents;
            activeItemDamageCreditLast = "events=" + damageCreditLedgerEvents + " amount=" + amount
                + " ledgerTotal=" + damageCreditLedgerTotal + " fatal=" + fatal;
        }

        // Host side: one message per flush, carrying the ledger's cumulative total.  It is broadcast
        // because the native rule credits every player, not only the one whose action caused the
        // damage.  The flush is coalesced (at most one datagram per interval) and skipped when nothing
        // changed, so a firefight's hundreds of events per second cost a handful of datagrams.
        private void TickDamageCreditLedger()
        {
            if (!hosting) return;
            if (damageCreditLedgerTotal <= damageCreditSentTotal) return;
            float now = Time.unscaledTime;
            if (now < damageCreditNextSendAt) return;
            float delta = damageCreditLedgerTotal - damageCreditSentTotal;
            damageCreditSentTotal = damageCreditLedgerTotal;
            damageCreditNextSendAt = now + ActiveDamageCreditInterval;
            damageCreditSequence++;
            byte[] packet = new byte[ActiveItemUseDatagramSize];
            Array.Copy(BitConverter.GetBytes(Magic), 0, packet, 0, 4);
            packet[4] = MsgDamageCredit;
            packet[5] = damageCreditGeneration;
            packet[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(damageCreditSequence), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(damageCreditLedgerTotal), 0, packet, 12, 4);
            Array.Copy(BitConverter.GetBytes((int)damageCreditLedgerEvents), 0, packet, 16, 4);
            packet[25] = 0;
            activeItemDamageCreditSent++;
            activeItemDamageCreditEvents = damageCreditLedgerEvents;
            activeItemDamageCreditAmount = delta;
            activeItemDamageCreditLast = "generation=" + damageCreditGeneration + " sequence="
                + damageCreditSequence + " events=" + damageCreditLedgerEvents + " cumulative="
                + damageCreditLedgerTotal + " delta=" + delta;
            BroadcastWorldPacket(packet);
            LogBoth("Damage credit sent: " + activeItemDamageCreditLast);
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
            LogBoth("Damage credit received: generation=" + generation + " sequence=" + sequence
                + " events=" + events + " cumulative=" + total);
            if (!IsFinite(total) || total < 0f) { activeItemDamageCreditIgnored++; return; }
            if (generation != damageCreditAppliedGeneration)
            {
                // The authority dropped its ledger (a new floor, a new session): its totals cannot be
                // compared with the ones this process already applied, so it starts a fresh one.  This
                // byte is the difference between "started over" and "an update that is not newer than
                // what I applied" - without it a receiver would discard every later update forever.
                damageCreditAppliedGeneration = generation;
                damageCreditAppliedTotal = 0f;
                damageCreditAppliedSequence = 0;
                LogBoth("Damage credit ledger generation changed: this process starts a fresh ledger at "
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
                activeItemDamageCreditIgnored++;
                LogBoth("Active-item damage credit not applied: local=" + (local != null)
                    + " ghost=" + (local != null && local.IsGhost));
                return;
            }
            // The native chain's own two halves, in the native order: every active item's `DidDamage`
            // (which is where the guard for an item that is currently active lives) and every gun that
            // recharges like an active item.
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
            damageCreditAppliedTotal = total;
            damageCreditAppliedSequence = sequence;
            activeItemDamageCreditAppliedTotal = total;
            activeItemDamageCreditAppliedAmount += delta;
            activeItemDamageCreditReceived++;
            activeItemDamageCreditLast = "mySlot=" + mySlot + " generation=" + generation + " sequence="
                + sequence + " events=" + events + " cumulative=" + total + " delta=" + delta;
            LogBoth("Damage credit applied on this process: " + activeItemDamageCreditLast
                + " (the native chain a frozen dummy never fires for its owner)");
        }

        // ---- receiver side ----

        private void HandleActiveItemUsed(byte[] packet)
        {
            if (!sessionStarted || packet.Length < ActiveItemUseDatagramSize) return;
            if (packet[7] != ProtocolRevision) { activeItemUseInvalid++; return; }
            int itemId = BitConverter.ToInt32(packet, 8);
            uint ordinal = BitConverter.ToUInt32(packet, 12);
            byte profile = packet[ActiveItemProfileOffset];
            // The owner stops retransmitting the moment its own use is answered, whichever way it
            // was answered.
            // The answer is broadcast to every peer, so it may only retire *this* process's pending
            // request when it names this process as the activation's owner: byte 25 is the slot the
            // authority wrote from its own view of the requesting connection.  Without that check a
            // foreign activation that happens to carry the same item and the same ordinal - and two
            // peers really do both start at one - retired a request that had never been answered, so
            // an owner whose request was lost stopped retransmitting and its item was consumed with
            // no world effect at all.
            if (IsClient)
            {
                for (int i = activeItemPending.Count - 1; i >= 0; i--)
                {
                    PendingActiveItemRequest pending = activeItemPending[i];
                    if (pending.itemId != itemId || pending.ordinal != ordinal) continue;
                    if (packet[25] != (byte)mySlot) continue;
                    activeItemPending.RemoveAt(i);
                    LogBoth("Active-item request answered profile=" + pending.profile + " item=" + itemId
                        + " ordinal=" + ordinal + " result=" + packet[5] + " reason=" + packet[6]);
                }
            }
            if (packet[5] != ActiveItemResultExecuted) return;
            float x = BitConverter.ToSingle(packet, 16), y = BitConverter.ToSingle(packet, 20);
            if (!IsFinite(x) || !IsFinite(y)) return;
            int initiatorSlot = packet[25];
            activeItemUseLastAccepted = "profile=" + profile + " item=" + itemId + " ordinal=" + ordinal
                + " slot=" + initiatorSlot + " point=(" + x + ", " + y + ")";
            // Profile 6 on a receiving peer: the item's own "every player" rule for *this* process's own
            // body.  The initiator's body was healed natively in its own process (and marked there), the
            // host's body in the accept path, so this covers each remaining body exactly once.
            if (profile == ActiveProfileHeal)
            {
                HealPlayerItem heal = null;
                try { heal = PickupObjectDatabase.GetById(itemId) as HealPlayerItem; }
                catch (Exception) { heal = null; }
                ApplyHealOnThisProcess(heal, initiatorSlot, ordinal);
                return;
            }
            // Profile 7: only the initiator moves (the item's own rule moves its user), and only to the
            // room the authority picked - the point fields carry that room's own base position.
            if (profile == ActiveProfileEscape)
            {
                ApplyEscapeOnThisProcess(new Vector2(x, y), initiatorSlot, ordinal);
                return;
            }
            // Profile 8: nothing to construct here on purpose.  The entity is an ordinary world actor in
            // the authority's world, so it arrives - and disappears - through the same host->client
            // actor replication every enemy already uses; a peer that built its own copy would be the
            // divergence this profile exists to remove (measured on the predecessor as a
            // `PortableTurret(Clone)` whose controller was disabled by the client-side enemy freeze).
            if (profile == ActiveProfileSummon)
            {
                activeItemSummonAnnounced++;
                return;
            }
            // Profile 9: nothing to construct here either, and for the same reason - the object is a room
            // object in the authority's world and arrives through the environment contract's own spawn
            // state (the same path a host-created folding table already uses), which is what makes it
            // flippable and breakable on every end instead of a local copy with no identity.
            if (profile == ActiveProfileRoomObject)
            {
                activeItemRoomObjectAnnounced++;
                return;
            }
            // Profile 10: only the initiator moves, and only to the room the authority resolved (the
            // point fields carry that room's own base position).
            if (profile == ActiveProfileEscapeRope)
            {
                ApplyEscapeRopeOnThisProcess(new Vector2(x, y), initiatorSlot, ordinal);
                return;
            }
            // Goop profiles need no presentation here: the cells are replicated as floor state by the
            // goop channel.  Only the strike profile owns a visual of its own.
            if (profile != ActiveProfileStrike) return;
            TargetedAttackPlayerItem strike = null;
            try { strike = PickupObjectDatabase.GetById(itemId) as TargetedAttackPlayerItem; }
            catch (Exception) { strike = null; }
            if (strike == null || strike.strikeExplosionData == null) return;
            // Pure presentation: the explosion's own effect object, with no gameplay behind it.  The
            // gameplay ran once, on the host, and its consequences arrive through the ordinary
            // replicated state.
            GameObject effect = strike.strikeExplosionData.effect;
            if (effect == null) return;
            try
            {
                UnityEngine.Object.Instantiate(effect, new Vector3(x, y, 0f), Quaternion.identity);
                activeItemPresentationPlayed++;
            }
            catch (Exception error)
            {
                LogBoth("Active-item presentation for " + itemId + " failed: " + error.Message);
            }
        }

        private void ClearActiveItemState()
        {
            activeItemPending.Clear();
            activeItemWatermarks.Clear();
            activeItemNextAllowed.Clear();
            activeItemUseOrdinal = 0;
            activeItemUseLast = "none";
            activeItemUseLastReject = "none";
            activeItemUseLastAccepted = "none";
            activeItemShieldUntil.Clear();
            activeItemShieldRemovals.Clear();
            activeItemHealAppliedKeys.Clear();
            activeItemEscapeAppliedKeys.Clear();
            pendingEscapeFrom = null;
            pendingEscapeTo = null;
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
            damageCreditNextSendAt = 0f;
            damageCreditSequence = 0;
            activeItemDamageCreditEvents = 0;
            activeItemDamageCreditAmount = 0f;
            activeItemDamageCreditAppliedTotal = 0f;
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
            float now = Time.unscaledTime;
            activeItemShieldRemainingForTest = 0f;
            if (!hosting || activeItemShieldUntil.Count == 0) return;
            List<int> expired = null;
            foreach (KeyValuePair<int, float> pair in activeItemShieldUntil)
                if (now >= pair.Value)
                {
                    if (expired == null) expired = new List<int>();
                    expired.Add(pair.Key);
                }
            if (expired != null)
                for (int i = 0; i < expired.Count; i++)
                {
                    activeItemShieldUntil.Remove(expired[i]);
                    LogBoth("Authoritative shield window for slot " + expired[i] + " ended");
                }
            if (activeItemShieldUntil.Count == 0) return;
            foreach (KeyValuePair<int, float> pair in activeItemShieldUntil)
            {
                float remaining = pair.Value - now;
                if (remaining > activeItemShieldRemainingForTest) activeItemShieldRemainingForTest = remaining;
            }
            foreach (KeyValuePair<int, float> pair in activeItemShieldUntil)
            {
                Vector2 origin;
                if (!TryCoopPosition(pair.Key, out origin)) continue;
                activeItemShieldRemovals.Clear();
                foreach (KeyValuePair<uint, NetworkProjectile> entry in hostProjectiles)
                {
                    NetworkProjectile state = entry.Value;
                    if (state == null || state.projectile == null) continue;
                    Vector2 at = state.projectile.transform.position;
                    if (((at - origin).sqrMagnitude) > ActiveItemShieldBlockRadius * ActiveItemShieldBlockRadius)
                        continue;
                    activeItemShieldRemovals.Add(entry.Key);
                }
                for (int i = 0; i < activeItemShieldRemovals.Count; i++)
                {
                    uint id = activeItemShieldRemovals[i];
                    NetworkProjectile state;
                    if (!hostProjectiles.TryGetValue(id, out state)) continue;
                    Projectile projectile = state.projectile;
                    RemoveHostProjectile(id);
                    if (projectile != null) projectile.DieInAir(false, true, true, false);
                    activeItemShieldBlocked++;
                }
            }
        }
    }
}
