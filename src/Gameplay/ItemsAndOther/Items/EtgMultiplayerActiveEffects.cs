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
        private const byte MsgActiveItemUse = ActiveItemWire.Use;
        private const byte MsgActiveItemUsed = ActiveItemWire.Used;
        private const byte MsgDamageCredit = ActiveItemWire.DamageCredit;
        internal const int ActiveItemUseDatagramSize = ActiveItemWire.DatagramSize;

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

        private readonly EtgMultiplayerActiveEffectsState activeEffectsState = new EtgMultiplayerActiveEffectsState();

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
        // The owner's own cooldown is the real limit; this only bounds a client that reports uses
        // faster than any native cooldown could allow.
        private const float ActiveItemMinInterval = 0.2f;
        private const int ActiveItemMaxAttempts = 8;
        private const float ActiveItemRetryInterval = 0.15f;
        private const float ActiveItemGiveUpSeconds = 6f;
        // The shield sits on the owner's body; the host has no collider for a remote player, so the
        // authoritative block is a radius test around the replicated position.
        private const float ActiveItemShieldBlockRadius = 1.2f;
        // One application per (initiator slot, activation ordinal) on this process: the activation is
        // announced to every peer, the initiator keeps its native local heal, and retransmissions must
        // not heal a body twice.  The list is bounded and FIFO; ordinals are monotone per session.
        private const int ActiveItemHealKeyCapacity = 64;

        private string ActiveItemDamageCreditLast
        {
            get
            {
                DamageCreditDiagnostic value = activeEffectsState.damageCreditDiagnostic;
                if (value.stage == 0) return "none";
                if (value.stage == 1)
                    return "events=" + value.events + " amount=" + value.delta
                        + " ledgerTotal=" + value.total + " fatal=" + value.fatal;
                string origin = value.stage == 3 ? "mySlot=" + value.slot + " " : "";
                return origin + "generation=" + value.generation + " sequence=" + value.sequence
                    + " events=" + value.events + " cumulative=" + value.total + " delta=" + value.delta;
            }
        }
        private const float DamageCreditSkipLogIntervalSeconds = 10f;
        // The recorded answer per (connection incarnation, ordinal).  Keyed by the incarnation and not
        // by the slot alone: a slot can be granted again to another connection, and the new owner's
        // ordinal 1 must never be answered with the previous owner's activation.  A record is released
        // only after every authenticated consumer of its result has confirmed it (or left the session),
        // so a full record defers the next activation instead of dropping a result nobody confirmed; an
        // ordinal with no record is answered with nothing rather than a claim the authority cannot
        // stand behind (that client has its own bounded retry).
        internal const int ActiveItemAnswerCapacityPerSlot = 32;
        // The initiator's own copy of the receipts it sent, bounded per owner slot: an answer that is
        // replayed after the pending was already retired (its first receipt was lost) is confirmed
        // again from these exact bytes instead of being applied a second time or left unconfirmed.
        private const int ActiveItemAckCapacityPerSlot = 32;

        private void RestoreActiveItemOrdinal(uint reservedThrough)
        {
            activeEffectsState.activeUseLedger.EndBatch();
            activeEffectsState.activeItemPending.Clear();
            activeEffectsState.activeItemLate.Clear();
            teleporterUses.Clear();
            PendingActiveUseBatch.armed.Clear();
            activeEffectsState.activeUseLedger.ClearFairies();
            activeEffectsState.activeItemLocalCheeses.Clear();
            activeEffectsState.activeUseLedger.RestoreOrdinal(reservedThrough);
            activeEffectsState.activeItemRestoredOrdinal = activeEffectsState.activeItemUseOrdinal;
        }

        private void ClearLocalActiveItemBinding(int oldSlot, int newSlot, bool wireChanged, bool resetOrdinal = false)
        {
            activeEffectsState.activeUseLedger.EndBatch();
            activeEffectsState.activeItemPending.Clear();
            activeEffectsState.activeItemLate.Clear();
            teleporterUses.Clear();
            PendingActiveUseBatch.armed.Clear();
            activeEffectsState.activeUseLedger.ResetRetries();
            // A delayed end callback must not close a lease in the new ordinal space.
            activeEffectsState.activeItemLocalCheeses.Clear();
            activeEffectsState.activeUseLedger.ClearFairies();
            activeEffectsState.activeUseLedger.ForgetRequest();
            Array.Clear(activeEffectsState.lastActiveItemRequestByProfile, 0, activeEffectsState.lastActiveItemRequestByProfile.Length);
            // A binding retires requests, not the owner's ordinal space. Other consumers
            // still remember (slot, ordinal); keep their receipts here as well.
            if (wireChanged)
            {
                activeEffectsState.activeItemAckPackets.Clear();
                activeEffectsState.activeItemAckOrder.Clear();
                activeEffectsState.activeItemHealAppliedKeys.Clear();
            }
            activeEffectsState.activeUseLedger.RebindOrdinal(wireChanged, resetOrdinal, clientRecoveryRequired);
            activeEffectsState.activeItemRestoredOrdinal = activeEffectsState.activeItemUseOrdinal;
            int previousSlot = oldSlot != 0 ? oldSlot : activeEffectsState.activeItemLocalBoundSlot;
            if (previousSlot != newSlot && previousSlot != 0) ClearActiveItemSlotReceipts(previousSlot);
            if (previousSlot != newSlot || wireChanged || (resetOrdinal && !clientRecoveryRequired))
                ClearActiveItemSlotReceipts(newSlot);
            activeEffectsState.activeItemLocalBoundSlot = newSlot;
        }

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
                activeEffectsState.lifeOrbHooked = lifeOrbInstalled;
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
            activeEffectsState.activeUseLedger.EndBatch();
            PendingActiveUseBatch.armed.Clear();
            activeEffectsState.activeUseLedger.ReleaseHeal();
            activeEffectsState.activeItemResendTrace.ResetCursor();
            activeEffectsState.activeUseLedger.ResetRetries();
            activeEffectsState.activeUseLedger.ClearFairies();
            activeEffectsState.activeItemResendScratch.Clear();
            activeEffectsState.activeItemPending.Clear();
            activeEffectsState.activeItemLate.Clear();
            activeEffectsState.ClearActiveItemRetirement();
            activeEffectsState.cheeseWheelLeases.Clear();
            // Answers do not survive the floor/session they described: a replayed answer from a
            // previous generation would name a destination that no longer exists.
            activeEffectsState.activeItemAnswers.Clear();
            activeEffectsState.activeItemAnswerOrder.Clear();
            activeEffectsState.activeItemAnswerIncarnation.Clear();
            // The initiator's own receipts describe answers of the world that just ended; they are dropped
            // with it so an ordinal of the new generation can never be confirmed by an old claim.
            activeEffectsState.activeItemAckPackets.Clear();
            activeEffectsState.activeItemAckOrder.Clear();
            // The generation moves with the world: a record that described the previous floor or session
            // can never be mistaken for one of this generation (the watermark above moves with it too).
            activeEffectsState.activeItemAnswerGeneration++;
            activeEffectsState.activeItemResendTrace.ClearReplayAndUnknown();
            activeEffectsState.activeItemNextAllowed.Clear();
            activeEffectsState.activeUseLedger.ClearUse();
            activeEffectsState.activeItemResendTrace.ClearReject();
            activeEffectsState.activeUseLedger.ClearAcceptance();
            activeEffectsState.activeItemShieldUntil.Clear();
            activeItemLocalShields.Clear();
            activeEffectsState.activeItemShieldRemovals.Clear();
            activeEffectsState.activeItemHealAppliedKeys.Clear();
            activeEffectsState.activeItemEscapeAppliedKeys.Clear();
            activeEffectsState.activeUseLedger.ClearEscape();
            teleporterResultLatch.ClearDestination();
            teleporterUses.Clear();
            teleporterFlashApplied.Clear();
            activeEffectsState.activeUseLedger.ClearSummon();
            activeEffectsState.activeUseLedger.ClearRoomObject();
            activeEffectsState.activeItemRopeAppliedKeys.Clear();
            activeEffectsState.activeUseLedger.ResetRope();
            // The ledger is dropped with the floor it described, and its generation moves so every
            // receiver drops its own applied total with it instead of comparing across the two.
            activeEffectsState.damageCreditGeneration++;
            if (activeEffectsState.damageCreditGeneration == 0) activeEffectsState.damageCreditGeneration = 1;
            activeEffectsState.ResetDamageCreditTotals();
            activeEffectsState.activeUseLedger.ClearCreditQueue();
            activeEffectsState.ResetDamageCreditDelivery();
            activeEffectsState.activeUseLedger.ResetCredit();
            activeEffectsState.ResetDamageCreditSkipLog();
            // The entities themselves belong to the floor the reset is tearing down; the game destroys
            // them with it.  Only the bookkeeping is dropped, so a ledger entry can never outlive the
            // world it describes (nothing here re-creates an entity, which is also the late-join rule:
            // a joiner sees the entity only while the authority's own actor really exists).
            activeEffectsState.summonedEntities.Clear();
            activeEffectsState.activeUseLedger.BeginSummonCount();
        }
        private static MethodInfo lifeOrbDealtHandler;
        private static bool lifeOrbDealtHandlerResolved;
        private static DeliverOrbHit deliverOrbHit;

        // Record identities are shared by the state owner and the authority's admission table.
        internal sealed class CheeseWheelLease
        {
            public uint sessionEpoch;
            public uint ordinal;
            public uint endedThrough; // One tombstone per slot, including ends that beat their starts.
            public float expiresAt;
        }

        internal sealed class PendingCheeseEatRequest
        {
            public int enemyId;
            public uint txn;
            public PeerHandle source;
            public float expiresAt;
            public uint epoch;
        }
        // The authority's own record of the entities it created for a slot.  It is *bookkeeping*, not a
        // second lifetime: the entity's own controller deploys, fights, undeploys and destroys it (the
        // portable turret's `maxDuration` and its room-clear hook), and this ledger exists so the
        // profile's policy is real rather than implied - a floor change drops what belonged to the old
        // floor, and a late joiner sees the entity only while it is really there (nothing here
        // re-creates one).
        internal sealed class SummonedEntity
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

        // World effects share the active-item ledger. These ports reach only the other
        // owners involved in an effect; none of them caches an owner, callback or session.
        internal static class ActiveWorldValues
        {
            internal const byte ActiveItemRequestFlagsCheeseEnded = global::EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemRequestFlagsCheeseEnded;
            internal const float CheeseWheelLeaseSlackSeconds = global::EtgMultiplayer.EtgMultiplayerPlugin.CheeseWheelLeaseSlackSeconds;
            internal const float PendingCheeseEatGraceSeconds = global::EtgMultiplayer.EtgMultiplayerPlugin.PendingCheeseEatGraceSeconds;
            internal const int PendingCheeseEatSlotCapacity = global::EtgMultiplayer.EtgMultiplayerPlugin.PendingCheeseEatSlotCapacity;
            internal const byte MsgCorpseBlastFx = global::EtgMultiplayer.EtgMultiplayerPlugin.MsgCorpseBlastFx;
            internal const int CorpseBlastFxHeader = global::EtgMultiplayer.EtgMultiplayerPlugin.CorpseBlastFxHeader;
            internal const int CorpseBlastFxPointSize = global::EtgMultiplayer.EtgMultiplayerPlugin.CorpseBlastFxPointSize;
            internal const byte CorpseBlastFxFlagBullet = global::EtgMultiplayer.EtgMultiplayerPlugin.CorpseBlastFxFlagBullet;
            internal const byte CorpseBlastFxFlagShield = global::EtgMultiplayer.EtgMultiplayerPlugin.CorpseBlastFxFlagShield;
            internal const byte CorpseBlastRequestShoot = global::EtgMultiplayer.EtgMultiplayerPlugin.CorpseBlastRequestShoot;
            internal const byte CorpseBlastRequestShield = global::EtgMultiplayer.EtgMultiplayerPlugin.CorpseBlastRequestShield;
            internal const int CorpseBlastFxMaxPoints = global::EtgMultiplayer.EtgMultiplayerPlugin.CorpseBlastFxMaxPoints;
            internal const float ActiveItemGiveUpSeconds = global::EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemGiveUpSeconds;
            internal const float ActiveItemShieldBlockRadius = global::EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemShieldBlockRadius;
            internal const int ActiveItemHealKeyCapacity = global::EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemHealKeyCapacity;
            internal const float CorpsePositionScale = global::EtgMultiplayer.EtgMultiplayerPlugin.CorpsePositionScale;
            internal const byte EnvironmentAckUnknown = global::EtgMultiplayer.EtgMultiplayerPlugin.EnvironmentAckUnknown;
            internal const byte EnvironmentTableSpawn = global::EtgMultiplayer.EtgMultiplayerPlugin.EnvironmentTableSpawn;
            internal const byte TeleporterEye = global::EtgMultiplayer.EtgMultiplayerPlugin.TeleporterEye;
            internal const byte TeleporterNone = global::EtgMultiplayer.EtgMultiplayerPlugin.TeleporterNone;
            internal const byte TeleporterHalfCooldown = global::EtgMultiplayer.EtgMultiplayerPlugin.TeleporterHalfCooldown;
            internal const byte TeleporterSynergy = global::EtgMultiplayer.EtgMultiplayerPlugin.TeleporterSynergy;
        }

        internal byte ActiveWorldLocalSlot { get { return mySlot; } }
        internal int ActiveWorldFloor { get { return hostFloorCounter; } }
        internal CombatHitScopeCore ActiveWorldHitScope { get { return combatHitScope; } }
        internal Dictionary<uint, TeleporterUse> ActiveWorldTeleporters { get { return teleporterUses; } }
        internal TeleporterUse ActiveWorldApplyingTeleporter { set { teleporterApplyingUse = value; } }
        internal Dictionary<uint, NetworkProjectile> ActiveWorldProjectiles { get { return projectilesState.hostProjectiles; } }
        internal PendingEnvironmentRequest ActiveWorldResolvingTrap { get { return environmentState.resolvingEnvironmentTrap; } }

        internal void ActiveWorldSendRequest(PendingActiveItemRequest request) { SendActiveItemRequest(request); }
        internal int ActiveWorldWireId(int id) { return ActiveItemWireId(id); }
        internal void ActiveWorldBroadcast(byte[] packet) { BroadcastWorldPacket(packet); }
        internal bool ActiveWorldRevive(Vector2 origin, int slot) { return ExecuteCookieRevival(origin, slot); }
        internal void ActiveWorldStartDrill(PaydayDrillItem item) { StartRequestedDrill(item, drillRequest.RequestChest); }
        internal void ActiveWorldShield(int slot, uint ordinal, float until) { ApplyActiveItemShieldWindow(slot, ordinal, until); }
        internal RoomHandler ActiveWorldCreateEye() { return CreateTeleporterEyeRoom(); }
        internal IEnumerator ActiveWorldTelefrag(TeleporterPrototypeItem item, RoomHandler room, int slot, uint ordinal, bool all)
        {
            return TeleporterRemoteTelefrag(item, room, slot, ordinal, all);
        }
        internal FlippableCover ActiveWorldSpawnTable(Vector2 cell, FoldingTableItem item) { return SpawnFoldingTableAuthoritative(cell, item); }
        internal static int ActiveWorldTableId(FlippableCover cover) { return TableId(cover); }
        internal void ActiveWorldTeleporterEffect(TeleporterPrototypeItem item, PlayerController player) { PlayRemoteTeleporterEffect(item, player); }
        internal IEnumerator ActiveWorldEnterEye(PlayerController player, RoomHandler room) { return EnterRemoteTeleporterEye(player, room); }
        internal bool ActiveWorldTryPose(int slot, out Peer pose) { return remotePlayers.TryGetValue(slot, out pose); }
        internal bool ActiveWorldIdentityAdmitted(int slot, uint binding, Peer pose) { return RemoteIdentityAdmitted(slot, binding, pose); }
        internal void ActiveWorldRetireProjectile(uint id) { RetireHostProjectileAfterNativeDeath(id); }
        internal void ActiveWorldSend(byte[] packet, PeerHandle source) { SendWorldPacket(packet, source); }
        internal void ActiveWorldEat(int id, int slot, uint txn, PeerHandle source, bool allowGrace) { TryExecuteHostCheeseEat(id, slot, txn, source, allowGrace); }
        internal void ActiveWorldAck(PeerHandle source, byte status, uint txn, int id, float applied) { SendEnvironmentAck(source, status, txn, id, applied); }

        internal static void ActiveWorldWrite32(byte[] packet, int at, uint value)
        {
            global::EtgMultiplayer.EtgMultiplayerPlugin.StatsBytes bits = new global::EtgMultiplayer.EtgMultiplayerPlugin.StatsBytes { U32 = value };
            bits.Put32(packet, at);
        }

        internal static void ActiveWorldWritePosition(byte[] packet, int at, float value)
        {
            global::EtgMultiplayer.EtgMultiplayerPlugin.StatsBytes bits = new global::EtgMultiplayer.EtgMultiplayerPlugin.StatsBytes { U16 = unchecked((ushort)QuantiseCorpsePosition(value)) };
            bits.Put16(packet, at);
        }

        internal static void ActiveWorldWriteDirection(byte[] packet, int at, float value)
        {
            global::EtgMultiplayer.EtgMultiplayerPlugin.StatsBytes bits = new global::EtgMultiplayer.EtgMultiplayerPlugin.StatsBytes { U16 = unchecked((ushort)QuantiseCorpseDirection(value)) };
            bits.Put16(packet, at);
        }

        private PlayerController LocalOwnerForActiveItem(PlayerItem item)
        {
            return global::EtgMultiplayer.ActiveItemWorldFlow.LocalOwnerForActiveItem(this, item);
        }

        private bool IsManagedActiveProfile(PlayerItem item, byte profile)
        {
            return global::EtgMultiplayer.ActiveItemWorldFlow.IsManagedActiveProfile(item, profile);
        }

        private static GameObject SummonEntityPrefab(SpawnObjectPlayerItem spawn)
        {
            return global::EtgMultiplayer.ActiveItemWorldFlow.SummonEntityPrefab(spawn);
        }

        private uint SubmitActiveProfile(PlayerItem item, byte profile, Vector2 point)
        {
            return global::EtgMultiplayer.ActiveItemWorldFlow.SubmitActiveProfile(this, item, profile, point);
        }

        private uint SubmitActiveProfile(PlayerItem item, byte profile, Vector2 point, bool replacedLocalEffect)
        {
            return global::EtgMultiplayer.ActiveItemWorldFlow.SubmitActiveProfile(this, item, profile, point, replacedLocalEffect);
        }

        private bool AnyCorpseInUserRoom(PlayerController user)
        {
            return global::EtgMultiplayer.ActiveItemWorldFlow.AnyCorpseInUserRoom(user);
        }

        private uint SubmitActiveProfile(PlayerItem item, byte profile, Vector2 point, bool replacedLocalEffect,
            byte flags, byte lineAimLow = 0, Action<PlayerItem, byte> onExecuted = null)
        {
            return global::EtgMultiplayer.ActiveItemWorldFlow.SubmitActiveProfile(this, item, profile, point, replacedLocalEffect, flags, lineAimLow, onExecuted);
        }

        private static ulong ActiveItemHealKey(int slot, uint ordinal)
        {
            return global::EtgMultiplayer.ActiveItemWorldFlow.ActiveItemHealKey(slot, ordinal);
        }

        private void MarkActiveItemHealApplied(int slot, uint ordinal)
        {
            global::EtgMultiplayer.ActiveItemWorldFlow.MarkActiveItemHealApplied(activeEffectsState, slot, ordinal);
        }

        private bool ApplyHealOnThisProcess(HealPlayerItem heal, int initiatorSlot, uint ordinal)
        {
            return global::EtgMultiplayer.ActiveItemWorldFlow.ApplyHealOnThisProcess(this, heal, initiatorSlot, ordinal);
        }

        private void CollectCorpseBlastTargets(List<GameObject> corpses, RoomHandler room)
        {
            global::EtgMultiplayer.ActiveItemWorldFlow.CollectCorpseBlastTargets(activeEffectsState, corpses, room);
        }

        private int ExplodeCorpsesInRoom(CorpseExplodeActiveItem blast, Vector2 origin, int slot,
            byte requestFlags)
        {
            return global::EtgMultiplayer.ActiveItemWorldFlow.ExplodeCorpsesInRoom(this, blast, origin, slot, requestFlags);
        }

        private bool PresentCorpseSynergyBullet(CorpseExplodeActiveItem blast, Vector2 point,
            Vector2 direction)
        {
            return global::EtgMultiplayer.ActiveItemWorldFlow.PresentCorpseSynergyBullet(blast, point, direction);
        }

        private void FireCorpseSynergyBullet(CorpseExplodeActiveItem blast, Vector2 shootPoint,
            Vector2 direction, PlayerController owner)
        {
            global::EtgMultiplayer.ActiveItemWorldFlow.FireCorpseSynergyBullet(activeEffectsState, blast, shootPoint, direction, owner);
        }

        private void SendCorpseBlastFx(int itemId)
        {
            global::EtgMultiplayer.ActiveItemWorldFlow.SendCorpseBlastFx(this, itemId);
        }

        private void HandleCorpseBlastFx(byte[] data)
        {
            global::EtgMultiplayer.ActiveItemWorldFlow.HandleCorpseBlastFx(this, data);
        }

        private Vector2 ExecuteAuthoritativeActiveProfile(int slot, int itemId, PlayerItem item, byte profile,
            Vector2 point, Vector2 origin, uint ordinal, byte requestFlags, Func<byte> roomEffect,
            ref byte detail, out bool applied)
        {
            return global::EtgMultiplayer.ActiveItemWorldFlow.ExecuteAuthoritativeActiveProfile(this, slot, itemId, item, profile, point, origin, ordinal, requestFlags, roomEffect, ref detail, out applied);
        }

        private string RoomName(RoomHandler room)
        {
            return global::EtgMultiplayer.ActiveItemWorldFlow.RoomName(room);
        }

        private IEnumerator HostEscapeWorldHalf(RoomHandler from, RoomHandler to, int slot, uint ordinal,
            Action onArrived = null)
        {
            return global::EtgMultiplayer.ActiveItemWorldFlow.HostEscapeWorldHalf(this, from, to, slot, ordinal, onArrived);
        }

        private bool ApplyEscapeOnThisProcess(TeleporterPrototypeItem item, Vector2 destinationBase, int initiatorSlot,
            uint ordinal, byte result)
        {
            return global::EtgMultiplayer.ActiveItemWorldFlow.ApplyEscapeOnThisProcess(this, item, destinationBase, initiatorSlot, ordinal, result);
        }

        private string RopeRefusalReason(RoomHandler from)
        {
            return global::EtgMultiplayer.ActiveItemWorldFlow.RopeRefusalReason(from);
        }

        private RoomHandler ResolveRopeDestination(GameManager gm, RoomHandler from)
        {
            return global::EtgMultiplayer.ActiveItemWorldFlow.ResolveRopeDestination(this, gm, from);
        }

        private IEnumerator HostRopeWorldHalf(RoomHandler from, RoomHandler to, int slot, uint ordinal)
        {
            return global::EtgMultiplayer.ActiveItemWorldFlow.HostRopeWorldHalf(this, from, to, slot, ordinal);
        }

        private bool RopeOwnerCurrent(int slot, Guid incarnation, uint binding)
        {
            return global::EtgMultiplayer.ActiveItemWorldFlow.RopeOwnerCurrent(this, slot, incarnation, binding);
        }

        private IEnumerator AwaitRopeArrival(RoomHandler from, RoomHandler to, int slot, uint ordinal,
            int generation, uint epoch, Guid incarnation, uint binding)
        {
            return global::EtgMultiplayer.ActiveItemWorldFlow.AwaitRopeArrival(this, from, to, slot, ordinal, generation, epoch, incarnation, binding);
        }

        private bool ApplyEscapeRopeOnThisProcess(Vector2 destinationBase, int initiatorSlot, uint ordinal)
        {
            return global::EtgMultiplayer.ActiveItemWorldFlow.ApplyEscapeRopeOnThisProcess(this, destinationBase, initiatorSlot, ordinal);
        }

        private void TickSummonedEntities()
        {
            global::EtgMultiplayer.ActiveItemWorldFlow.TickSummonedEntities(this);
        }

        private void TickActiveItemShieldBlock()
        {
            global::EtgMultiplayer.ActiveItemWorldFlow.TickActiveItemShieldBlock(this);
        }

        private void ClearCheeseWheelLeaseState()
        {
            global::EtgMultiplayer.ActiveItemWorldFlow.ClearCheeseWheelLeaseState(activeEffectsState);
        }

        private void RetireCheeseWheelSlot(int slot)
        {
            global::EtgMultiplayer.ActiveItemWorldFlow.RetireCheeseWheelSlot(activeEffectsState, slot);
        }

        private bool HandleActiveItemCheeseEndRequest(int slot, PeerHandle source, PlayerItem item, uint ordinal,
            byte profile, byte flags, Vector2 point)
        {
            return global::EtgMultiplayer.ActiveItemWorldFlow.HandleActiveItemCheeseEndRequest(this, slot, source, item, ordinal, profile, flags, point);
        }

        private bool HandleActiveItemCheeseEndResult(byte[] packet, int itemId, uint ordinal, byte profile)
        {
            return global::EtgMultiplayer.ActiveItemWorldFlow.HandleActiveItemCheeseEndResult(this, packet, itemId, ordinal, profile);
        }

        private void SendCheeseWheelLeaseEnd(CheeseWheelItem item)
        {
            global::EtgMultiplayer.ActiveItemWorldFlow.SendCheeseWheelLeaseEnd(this, item);
        }

        private bool HasActiveHostCheeseLease(int slot)
        {
            return global::EtgMultiplayer.ActiveItemWorldFlow.HasActiveHostCheeseLease(this, slot);
        }

        private void UpdateHostEnvironmentLedger(int slot, uint txn, byte status)
        {
            global::EtgMultiplayer.ActiveItemWorldFlow.UpdateHostEnvironmentLedger(this, slot, txn, status);
        }

        private bool TryEnqueuePendingCheeseEat(int slot, int enemyId, uint txn, PeerHandle source)
        {
            return global::EtgMultiplayer.ActiveItemWorldFlow.TryEnqueuePendingCheeseEat(this, slot, enemyId, txn, source);
        }

        private void FlushPendingCheeseEatsForSlot(int slot, CheeseWheelLease lease)
        {
            global::EtgMultiplayer.ActiveItemWorldFlow.FlushPendingCheeseEatsForSlot(this, slot, lease);
        }

        private void TickPendingCheeseEats()
        {
            global::EtgMultiplayer.ActiveItemWorldFlow.TickPendingCheeseEats(this);
        }
    }
}
