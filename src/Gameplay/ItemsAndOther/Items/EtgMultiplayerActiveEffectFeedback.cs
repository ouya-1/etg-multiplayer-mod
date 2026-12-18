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
    public partial class EtgMultiplayerPlugin
    {
        internal struct DamageCreditDiagnostic
        {
            public byte stage, generation, slot;
            public uint sequence;
            public long events;
            public float total, delta;
            public bool fatal;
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
            activeEffectsState.AccumulateDamageCredit(amount);
            activeEffectsState.damageCreditDiagnostic = new DamageCreditDiagnostic { stage = 1, events = activeEffectsState.damageCreditLedgerEvents,
                total = activeEffectsState.damageCreditLedgerTotal, delta = amount, fatal = fatal };
            // The first events of a session are logged one by one (that is the evidence a fixture
            // reads), and after that only every two-hundredth: a firefight can credit thousands of
            // events and the ledger does not need a log line per bullet.
            if (activeEffectsState.damageCreditLedgerEvents <= 40 || activeEffectsState.damageCreditLedgerEvents % 200 == 0)
            {
                activeEffectsState.damageCreditLogged++;
                if (verboseLogs) LogBoth("Damage credit recorded: " + ActiveItemDamageCreditLast);
            }
            activeEffectsState.activeUseLedger.RecordDamageEvents(activeEffectsState.damageCreditLedgerEvents);
        }

        // One cumulative update per recipient per interval. For a new mid-floor seat the
        // same 0x5F total starts at admission, so losing its first packet cannot lose the cut.
        private void TickDamageCreditLedger()
        {
            if (!hosting) return;
            bool advanced = activeEffectsState.damageCreditLedgerTotal > activeEffectsState.damageCreditSentTotal;
            if ((!advanced && activeEffectsState.damageCreditDirtySlots == 0) || !TransportReady) return;
            // Hold the cumulative flush, not an untargeted packet for later broadcast.
            if (gunSoulReset != null && gunSoulReset.worldStarted && gunSoulReset.frame.phase < 3) return;
            float now = Time.unscaledTime;
            float delta;
            if (!activeEffectsState.TryFlushDamageCredit(now, ActiveDamageCreditInterval, out delta)) return;
            byte[] packet = activeEffectsState.damageCreditSend;
            ActiveEffectWord word = new ActiveEffectWord { U32 = unchecked((uint)Magic) };
            word.Put(packet, 0);
            packet[4] = MsgDamageCredit;
            packet[5] = activeEffectsState.damageCreditGeneration;
            packet[7] = ProtocolRevision;
            word.U32 = activeEffectsState.damageCreditSequence;
            word.Put(packet, 8);
            word.F32 = activeEffectsState.damageCreditLedgerTotal;
            word.Put(packet, 12);
            word.I32 = (int)activeEffectsState.damageCreditLedgerEvents;
            word.Put(packet, 16);
            packet[25] = 0;
            activeEffectsState.activeItemDamageCreditSent++;
            activeEffectsState.activeUseLedger.RecordDamageFlush(activeEffectsState.damageCreditLedgerEvents, delta);
            activeEffectsState.damageCreditDiagnostic = new DamageCreditDiagnostic { stage = 2, generation = activeEffectsState.damageCreditGeneration,
                sequence = activeEffectsState.damageCreditSequence, events = activeEffectsState.damageCreditLedgerEvents, total = activeEffectsState.damageCreditLedgerTotal, delta = delta };
            if (activeEffectsState.damageCreditJoinWorld != activeEffectsState.activeItemAnswerGeneration)
                BroadcastWorldPacket(packet);
            else
            {
                // A reserved seat can temporarily have no transport at all. A newer
                // cumulative total supersedes (rather than queues behind) its retry.
                if (advanced)
                    for (int slot = 1; slot <= MaxPeers; slot++)
                        if (ParticipantForSlot(slot) != Guid.Empty) activeEffectsState.activeUseLedger.QueueCredit(1 << slot);
                foreach (KeyValuePair<PeerHandle, Peer> pair in peers)
                {
                    Peer peer = pair.Value;
                    int slot = peer.assignedSlot;
                    if (slot <= 0 || slot > MaxPeers) continue;
                    int bit = 1 << slot;
                    if (advanced) activeEffectsState.activeUseLedger.QueueCredit(bit);
                    if ((activeEffectsState.damageCreditDirtySlots & bit) == 0 || peer.lastRx >= PeerTimeout) continue;
                    if (!PeerSendable(pair.Key))
                    {
                        if (advanced) NoteUntoleratedDrop(peer, MsgDamageCredit, "damage-credit");
                        continue;
                    }
                    word.F32 = activeEffectsState.damageCreditSentTotal - activeEffectsState.damageCreditJoinTotals[slot];
                    word.Put(packet, 12);
                    SendResult result = TrySendWorldPacketToPeer(packet, pair.Key);
                    if (result == SendResult.Sent || result == SendResult.BufferConsumed)
                        activeEffectsState.activeUseLedger.RetireCredit(bit);
                }
            }
            if (verboseLogs) LogBoth("Damage credit sent: " + ActiveItemDamageCreditLast);
        }

        // ---- receiver side ----
        private void HandleDamageCredit(byte[] packet)
        {
            if (!sessionStarted || packet.Length < ActiveItemUseDatagramSize)
            {
                activeEffectsState.activeItemDamageCreditIgnored++;
                return;
            }
            if (packet[7] != ProtocolRevision)
            {
                activeEffectsState.activeItemDamageCreditIgnored++;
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
            if (generation == 0 || !IsFinite(total) || total < 0f) { activeEffectsState.activeItemDamageCreditIgnored++; return; }
            if (clientRecoveryRequired && !clientRecoveryApplied)
            {
                // The native inventory (and therefore its applied total) is not installed yet.
                // Keep only the newest cumulative update, including across a transport rebind.
                activeEffectsState.BufferRecoveryDamageCredit(packet, generation, total);
                return;
            }
            if (generation != activeEffectsState.damageCreditAppliedGeneration)
            {
                // The authority dropped its ledger (a new floor, a new session): its totals cannot be
                // compared with the ones this process already applied, so it starts a fresh one.  This
                // byte is the difference between "started over" and "an update that is not newer than
                // what I applied" - without it a receiver would discard every later update forever.
                if (activeEffectsState.damageCreditAppliedGeneration != 0 && unchecked((sbyte)(generation - activeEffectsState.damageCreditAppliedGeneration)) <= 0)
                {
                    activeEffectsState.activeItemDamageCreditIgnored++;
                    return;
                }
                activeEffectsState.activeUseLedger.BeginGeneration(generation);
                if (verboseLogs) LogBoth("Damage credit ledger generation changed: this process starts a fresh ledger at "
                    + generation);
            }
            float delta = total - activeEffectsState.damageCreditAppliedTotal;
            // Cumulative totals make the update idempotent: a duplicated datagram and a re-ordered older
            // one both carry nothing this process has not applied yet, and a long gap arrives as one
            // larger difference (the same arithmetic as the event-by-event sum, both clamped at zero).
            if (!(delta > 0.0001f)) { activeEffectsState.activeItemDamageCreditIgnored++; return; }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController local = gm != null ? gm.PrimaryPlayer : null;
            if (local == null || local.IsGhost || local.activeItems == null)
            {
                if (local != null && local.IsGhost)
                {
                    activeEffectsState.activeUseLedger.AdvanceWatermark(total, sequence);
                }
                activeEffectsState.activeItemDamageCreditIgnored++;
                float now = Time.unscaledTime;
                if (activeEffectsState.ShouldLogDamageCreditSkip(now, verboseLogs))
                {
                    LogBoth("Active-item damage credit not applied: local=" + (local != null)
                        + " ghost=" + (local != null && local.IsGhost)
                        + (activeEffectsState.damageCreditSkipLogSuppressed > 0 ? " suppressed=" + activeEffectsState.damageCreditSkipLogSuppressed : ""));
                    activeEffectsState.NoteDamageCreditSkipLogged(now, DamageCreditSkipLogIntervalSeconds);
                }
                return;
            }
            // The native chain's own two halves, in the native order: every active item's `DidDamage`
            // (which is where the guard for an item that is currently active lives) and every gun that
            // recharges like an active item.
            activeEffectsState.applyingDamageCredit = true;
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
            finally { activeEffectsState.applyingDamageCredit = false; }
            activeEffectsState.activeUseLedger.RecordAppliedCredit(total, sequence);
            activeEffectsState.activeItemDamageCreditAppliedAmount += delta;
            activeEffectsState.activeItemDamageCreditReceived++;
            activeEffectsState.damageCreditDiagnostic = new DamageCreditDiagnostic { stage = 3, slot = mySlot, generation = generation,
                sequence = sequence, events = events, total = total, delta = delta };
            if (verboseLogs)
                LogBoth("Damage credit applied on this process: " + ActiveItemDamageCreditLast
                    + " (the native chain a frozen dummy never fires for its owner)");
        }
        private delegate void DeliverOrbHit(LifeOrbGunModifier modifier, PlayerController player, float damage,
            bool fatal, HealthHaver target);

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
                plugin.weaponsState.lifeOrbStateBits = LifeOrbSoulStateBit; // 0x40 (see the bit table)
                plugin.activeEffectsState.lifeOrbStored++;
                if (plugin.activeEffectsState.lifeOrbHookLogs++ < 20)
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
                if (plugin.weaponsState.lifeOrbStateBits == 0) return;
                plugin.weaponsState.lifeOrbStateBits = 0;
                plugin.activeEffectsState.lifeOrbCleared++;
                if (plugin.activeEffectsState.lifeOrbHookLogs++ < 20)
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
                if (pending.lifeOrbObserved) { activeEffectsState.lifeOrbConfirmDedup++; return; }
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
            if (LifeOrbAckSeen(sequence)) { activeEffectsState.lifeOrbConfirmDedup++; return; }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController local = gm != null ? gm.PrimaryPlayer : null;
            Gun gun = local != null ? local.CurrentGun : null;
            if (gun == null || gun.PickupObjectId != LifeOrbGunId) { activeEffectsState.lifeOrbConfirmMissed++; return; }
            LifeOrbGunModifier modifier = null;
            try { modifier = gun.GetComponent<LifeOrbGunModifier>(); }
            catch (Exception) { }
            if (modifier == null) { activeEffectsState.lifeOrbConfirmMissed++; return; }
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
                if (activeEffectsState.lifeOrbA2aUnavailable == 0)
                {
                    activeEffectsState.lifeOrbA2aUnavailable = 1;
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
                activeEffectsState.lifeOrbConfirmDelivered++;
                if (activeEffectsState.lifeOrbHookLogs++ < 40)
                    LogBoth("lifeorb confirmed hit delivered: seq=" + sequence + " applied=" + applied
                        + " remaining=" + remaining + " fatal=" + (fatal ? 1 : 0)
                        + " target=" + (target != null));
            }
            catch (Exception error)
            {
                if (activeEffectsState.lifeOrbA2aUnavailable == 0)
                {
                    activeEffectsState.lifeOrbA2aUnavailable = 1;
                    Exception inner = error != null ? error.InnerException : null;
                    LogBoth("Life Orb A2a delivery failed: "
                        + (inner != null ? inner.Message : (error != null ? error.Message : "unknown")));
                }
            }
        }

        private bool LifeOrbAckSeen(uint sequence)
        {
            // Hits are numbered per session. ACK 1 can arrive late, even inside ACK 2's callback.
            if (activeEffectsState.lifeOrbAckEpoch != sessionEpoch)
            {
                Array.Clear(activeEffectsState.lifeOrbAckRing, 0, activeEffectsState.lifeOrbAckRing.Length);
                activeEffectsState.lifeOrbAckCursor = 0;
                activeEffectsState.lifeOrbAckEpoch = sessionEpoch;
            }
            for (int i = 0; i < activeEffectsState.lifeOrbAckRing.Length; i++)
                if (activeEffectsState.lifeOrbAckRing[i] == sequence) return true;
            activeEffectsState.lifeOrbAckRing[activeEffectsState.lifeOrbAckCursor] = sequence;
            activeEffectsState.lifeOrbAckCursor = (activeEffectsState.lifeOrbAckCursor + 1) % activeEffectsState.lifeOrbAckRing.Length;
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

        // Nested request and batch names are consumed by other modules and diagnostics.
        internal sealed class PendingActiveItemRequest
        {
            public const byte RoomTarget = 15; // unknown to earlier hosts: ordinary profile refusal
            public byte lineAimLow;
            public Action<PlayerItem, byte> onExecuted;

            public static bool EncodeLineAim(Vector2 aim, out byte flags, out byte low)
            {
                return global::EtgMultiplayer.ActiveItemProtocolFlow.EncodeLineAim(aim, out flags, out low);
            }

            public static bool ResolveLineAim(byte flags, byte low, Vector2 start, Vector2 origin,
                out Vector2 aim)
            {
                return global::EtgMultiplayer.ActiveItemProtocolFlow.ResolveLineAim(flags, low, start, origin, out aim);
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

        internal sealed class PendingActiveUseBatch
        {
            // Use the actual item, never its pickup ID. Removed on confirmation, cancellation,
            // drop/destruction or world/binding reset. No armed batch is itself a pending request.
            public static readonly Dictionary<PlayerItem, PendingActiveUseBatch> armed =
                new Dictionary<PlayerItem, PendingActiveUseBatch>();

            public static PendingActiveUseBatch Capture(PlayerItem item)
            {
                return global::EtgMultiplayer.ActiveItemProtocolFlow.Capture(item);
            }

            public static PendingActiveUseBatch Begin(PlayerItem item)
            {
                return global::EtgMultiplayer.ActiveItemProtocolFlow.Begin(item);
            }

            public static void Supersede(List<PendingActiveItemRequest> requests, PlayerItem item,
                PendingActiveUseBatch current)
            {
                global::EtgMultiplayer.ActiveItemProtocolFlow.Supersede(requests, item, current);
            }

            public bool Settle(bool definitelyRejected)
            {
                return global::EtgMultiplayer.ActiveItemProtocolFlow.Settle(this, definitelyRejected);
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

        internal static class ActiveItemProtocolLimits
        {
            internal const int ActiveItemMaxAttempts = EtgMultiplayerPlugin.ActiveItemMaxAttempts;
            internal const float ActiveItemGiveUpSeconds = EtgMultiplayerPlugin.ActiveItemGiveUpSeconds;
            internal const int ActiveItemAckCapacityPerSlot = EtgMultiplayerPlugin.ActiveItemAckCapacityPerSlot;
            internal const int ActiveItemRetryQuota = EtgMultiplayerPlugin.ActiveItemRetryQuota;
            internal const byte ActiveItemReceiptRejected = EtgMultiplayerPlugin.ActiveItemReceiptRejected;
            internal const byte TeleporterFlash = EtgMultiplayerPlugin.TeleporterFlash;
        }

        internal byte ProtocolSlot { get { return mySlot; } }
        internal bool ProtocolHasHost { get { return HasManualPeer; } }
        internal global::EtgMultiplayer.CompatPickupWireMap ProtocolItems { get { return pickupWireMap; } }
        internal void ProtocolSendToHost(byte[] packet) { SendWorldPacket(packet, manualPeer); }
        internal System.Guid ProtocolLocalIncarnation() { return EnsureLocalIncarnation(); }
        internal bool ProtocolWaitingForRecovery(bool firstSend, uint ordinal)
        {
            return recoveryRuntimeEnabled && ((firstSend && ClientRecoveryBlocked) || ordinal > DurableActiveItemOrdinal());
        }

        internal void ProtocolClearEscapes() { if (teleporterUses.Count > 0) teleporterUses.Clear(); }
        internal void ProtocolDetachEscape(PendingActiveItemRequest pending)
        {
            teleporterUses.TryGetValue(pending.ordinal, out pending.lateEscape);
            teleporterUses.Remove(pending.ordinal);
        }
        internal void ProtocolRestoreEscape(uint ordinal, TeleporterUse use) { teleporterUses[ordinal] = use; }
        internal void ProtocolForgetEscape(uint ordinal) { teleporterUses.Remove(ordinal); }
        internal void ProtocolConfirmMovement(PendingActiveItemRequest pending, uint ordinal)
        {
            TeleporterUse use;
            if (teleporterUses.TryGetValue(ordinal, out use) && !use.ReceiptPending)
            {
                use.ReceiptPending = true;
                StartCoroutine(ConfirmTeleporterMovement(pending, use));
            }
        }
        internal void ProtocolApplyFlash(uint ordinal)
        {
            ulong key = ActiveItemHealKey(mySlot, ordinal);
            if (teleporterFlashApplied.Contains(key)) return;
            Pixelator.Instance.FadeToColor(0.25f, UnityEngine.Color.white, true);
            teleporterFlashApplied.Add(key);
            if (teleporterFlashApplied.Count > ActiveItemHealKeyCapacity) teleporterFlashApplied.RemoveAt(0);
        }
        internal bool ProtocolDrillEntered(UnityEngine.Vector2 position)
        {
            foreach (DrillTransitionContext context in drillClientRooms.Values)
                if (context.LocalEntered && context.OriginalChestPosition == position) return true;
            return false;
        }
        internal bool ProtocolHandledEnd(byte[] packet, int itemId, uint ordinal, byte profile)
        {
            return HandleActiveItemShieldEndResult(packet, itemId, ordinal, profile)
                || HandleActiveItemCheeseEndResult(packet, itemId, ordinal, profile);
        }
        internal void ProtocolRollback(PendingActiveUseBatch batch) { RollbackRejectedActiveItem(batch); }
        internal bool ProtocolApplyHeal(HealPlayerItem item, int slot, uint ordinal)
        {
            return ApplyHealOnThisProcess(item, slot, ordinal);
        }
        internal bool ProtocolApplyEscape(TeleporterPrototypeItem item, UnityEngine.Vector2 point, int slot, uint ordinal, byte detail)
        {
            return ApplyEscapeOnThisProcess(item, point, slot, ordinal, detail);
        }
        internal bool ProtocolApplyRope(UnityEngine.Vector2 point, int slot, uint ordinal)
        {
            return ApplyEscapeRopeOnThisProcess(point, slot, ordinal);
        }

        // Keep the original native-word overlay for both fixed-size wire records.
        internal static void PutActiveItemFields(byte[] packet, int wireId, uint ordinal, UnityEngine.Vector2 point)
        {
            ActiveEffectWord word = new ActiveEffectWord { U32 = unchecked((uint)Magic) };
            word.Put(packet, 0);
            word.I32 = wireId;
            word.Put(packet, 8);
            word.U32 = ordinal;
            word.Put(packet, 12);
            word.F32 = point.x;
            word.Put(packet, 16);
            word.F32 = point.y;
            word.Put(packet, 20);
        }

        private void SendActiveItemRequest(PendingActiveItemRequest pending)
        {
            global::EtgMultiplayer.ActiveItemProtocolFlow.SendActiveItemRequest(this, pending);
        }

        public void ResendLastActiveItemRequestForTest(int copies)
        {
            global::EtgMultiplayer.ActiveItemProtocolFlow.ResendLastActiveItemRequestForTest(this, copies);
        }

        public void ResendActiveItemRequestForTest(int copies, byte profile)
        {
            global::EtgMultiplayer.ActiveItemProtocolFlow.ResendActiveItemRequestForTest(this, copies, profile);
        }

        private int ActiveItemWireId(int localId)
        {
            return global::EtgMultiplayer.ActiveItemProtocolFlow.ActiveItemWireId(this, localId);
        }

        private PlayerItem ReadActiveItem(int wireId)
        {
            return global::EtgMultiplayer.ActiveItemProtocolFlow.ReadActiveItem(this, wireId);
        }

        private byte[] BuildActiveItemRequest(PendingActiveItemRequest pending)
        {
            return global::EtgMultiplayer.ActiveItemProtocolFlow.BuildActiveItemRequest(this, pending);
        }

        private void SendActiveItemReceipt(PendingActiveItemRequest pending, byte kind)
        {
            global::EtgMultiplayer.ActiveItemProtocolFlow.SendActiveItemReceipt(this, pending, kind);
        }

        private void SendActiveItemConsumerReceipt(PendingActiveItemRequest shared, int ownerSlot, byte kind)
        {
            global::EtgMultiplayer.ActiveItemProtocolFlow.SendActiveItemConsumerReceipt(this, shared, ownerSlot, kind);
        }

        private byte[] ActiveItemAckLookup(int ownerSlot, uint ordinal)
        {
            return global::EtgMultiplayer.ActiveItemProtocolFlow.ActiveItemAckLookup(this, ownerSlot, ordinal);
        }

        private bool RememberActiveItemAck(int ownerSlot, uint ordinal, byte[] packet)
        {
            return global::EtgMultiplayer.ActiveItemProtocolFlow.RememberActiveItemAck(this, ownerSlot, ordinal, packet);
        }

        private void TickActiveItemRequests(float dt)
        {
            global::EtgMultiplayer.ActiveItemProtocolFlow.TickActiveItemRequests(this, dt);
        }

        private void HandleActiveItemAnswerConfirmation(Peer connection, byte[] packet, int itemId,
            uint ordinal, Vector2 point, byte profile, byte requestFlags)
        {
            global::EtgMultiplayer.ActiveItemProtocolFlow.HandleActiveItemAnswerConfirmation(this, connection, packet, itemId, ordinal, point, profile, requestFlags);
        }

        private void SendActiveItemUsed(Peer recipient, int itemId, uint ordinal, byte profile, Vector2 point,
            byte result, byte reason)
        {
            global::EtgMultiplayer.ActiveItemProtocolFlow.SendActiveItemUsed(this, recipient, itemId, ordinal, profile, point, result, reason);
        }

        private byte[] BuildActiveItemUsedPacket(int slot, int itemId, uint ordinal, byte profile, Vector2 point,
            byte result, byte reason)
        {
            return global::EtgMultiplayer.ActiveItemProtocolFlow.BuildActiveItemUsedPacket(this, slot, itemId, ordinal, profile, point, result, reason);
        }

        private void HandleActiveItemUsed(byte[] packet)
        {
            global::EtgMultiplayer.ActiveItemProtocolFlow.HandleActiveItemUsed(this, packet);
        }

        private void MarkActiveItemRetired(int slot, uint ordinal)
        {
            global::EtgMultiplayer.ActiveItemProtocolFlow.MarkActiveItemRetired(this, slot, ordinal);
        }

        // Bridge only data and operations still private to the host; do not expose its mutable state.
        internal static class PlayerPacketAccess
        {
            internal const byte MsgPlayerState = EtgMultiplayerPlugin.MsgPlayerState;
            internal const byte MsgWeaponDescriptor = EtgMultiplayerPlugin.MsgWeaponDescriptor;
            internal const byte MsgWeaponDescriptorRequest = EtgMultiplayerPlugin.MsgWeaponDescriptorRequest;
            internal const byte MsgRunStats = EtgMultiplayerPlugin.MsgRunStats;
            internal const byte MsgVitalsReport = EtgMultiplayerPlugin.MsgVitalsReport;
            internal const byte MsgVitalsSnapshot = EtgMultiplayerPlugin.MsgVitalsSnapshot;
            internal const byte MsgCoopLife = EtgMultiplayerPlugin.MsgCoopLife;
            internal const byte MsgRescuePulse = EtgMultiplayerPlugin.MsgRescuePulse;
            internal const byte MsgPlayerViewport = EtgMultiplayerPlugin.MsgPlayerViewport;
            internal const byte MsgSpectrePhase = EtgMultiplayerPlugin.MsgSpectrePhase;
            internal const byte MsgPlayerName = EtgMultiplayerPlugin.MsgPlayerName;
            internal const byte MsgSuperhotState = EtgMultiplayerPlugin.MsgSuperhotState;
            internal const byte MsgSuperhotReport = EtgMultiplayerPlugin.MsgSuperhotReport;
            internal const byte MsgHuntProgress = EtgMultiplayerPlugin.MsgHuntProgress;
            internal const byte MsgHuntProgressAck = EtgMultiplayerPlugin.MsgHuntProgressAck;
            internal const byte MsgEnemyKillProgress = EtgMultiplayerPlugin.MsgEnemyKillProgress;
            internal const byte MsgEnemyKillProgressAck = EtgMultiplayerPlugin.MsgEnemyKillProgressAck;
            internal const byte MsgBossFlagProgress = EtgMultiplayerPlugin.MsgBossFlagProgress;
            internal const byte MsgBossFlagProgressAck = EtgMultiplayerPlugin.MsgBossFlagProgressAck;
            internal const int PlayerStatePacketSize = EtgMultiplayerPlugin.PlayerStatePacketSize;
            internal const int WeaponFooterOffset = EtgMultiplayerPlugin.WeaponFooterOffset;
            internal const int CoopLifeRecordSize = EtgMultiplayerPlugin.CoopLifeRecordSize;
            internal const int PacketSize = EtgMultiplayerPlugin.PacketSize;

            internal static bool PoseBatch(byte[] data)
            {
                return ValidatePlayerPoseBatchPacket(data);
            }

            internal static bool PoseBatchSlice(byte[] data, int offset, int length)
            {
                return ValidatePlayerPoseBatchPacket(global::EtgMultiplayer.EtgMultiplayerPlugin.CompletePacketScratch.Copy(data, offset, length));
            }

            internal static bool Name(byte[] data, int offset, int length)
            {
                return Instance != null && IsCompletePlayerNamePacketSlice(new global::EtgMultiplayer.PacketSlice(data, offset, length));
            }

            internal static bool Viewport(PacketSlice packet)
            {
                return IsCompletePlayerViewportSlice(packet);
            }

            internal static bool HuntProgress(PacketSlice packet)
            {
                return HuntProgressPacketValidSlice(packet);
            }

            internal static bool EnemyKillProgress(PacketSlice packet)
            {
                return EnemyKillProgressPacketValidSlice(packet);
            }

            internal static bool BossFlagProgress(PacketSlice packet)
            {
                return BossFlagProgressPacketValidSlice(packet);
            }
        }

        // Private, immutable inputs to the economy domain; packet definitions stay with their owners.
        internal static class EconomyPacketAccess
        {
            internal const byte MsgCoinSpawn = EtgMultiplayerPlugin.MsgCoinSpawn;
            internal const byte MsgCoinClaim = EtgMultiplayerPlugin.MsgCoinClaim;
            internal const byte MsgCoinGrant = EtgMultiplayerPlugin.MsgCoinGrant;
            internal const byte MsgCoinRemove = EtgMultiplayerPlugin.MsgCoinRemove;
            internal const byte MsgCoinGrantAck = EtgMultiplayerPlugin.MsgCoinGrantAck;
            internal const byte MsgCoinLedger = EtgMultiplayerPlugin.MsgCoinLedger;
            internal const byte MsgCoinAnnounce = EtgMultiplayerPlugin.MsgCoinAnnounce;
            internal const byte MsgCoinAdopt = EtgMultiplayerPlugin.MsgCoinAdopt;
            internal const byte MsgCoinResult = EtgMultiplayerPlugin.MsgCoinResult;
            internal const byte MsgCoinBaseline = EtgMultiplayerPlugin.MsgCoinBaseline;
            internal const byte MsgPickupDrop = EtgMultiplayerPlugin.MsgPickupDrop;
            internal const byte MsgPickupSpawn = EtgMultiplayerPlugin.MsgPickupSpawn;
            internal const byte MsgPickupRemove = EtgMultiplayerPlugin.MsgPickupRemove;
            internal const byte MsgPickupClaim = EtgMultiplayerPlugin.MsgPickupClaim;
            internal const byte MsgPickupAck = EtgMultiplayerPlugin.MsgPickupAck;
            internal const byte MsgPickupDropAck = EtgMultiplayerPlugin.MsgPickupDropAck;
            internal const byte MsgPickupReject = EtgMultiplayerPlugin.MsgPickupReject;
            internal const byte MsgPickupShare = EtgMultiplayerPlugin.MsgPickupShare;
            internal const byte MsgPickupShareResult = EtgMultiplayerPlugin.MsgPickupShareResult;
            internal const byte MsgPickupRetract = EtgMultiplayerPlugin.MsgPickupRetract;
            internal const byte MsgActiveItemUse = EtgMultiplayerPlugin.MsgActiveItemUse;
            internal const byte MsgActiveItemUsed = EtgMultiplayerPlugin.MsgActiveItemUsed;
            internal const byte MsgDamageCredit = EtgMultiplayerPlugin.MsgDamageCredit;
            internal const byte MsgCloverReport = EtgMultiplayerPlugin.MsgCloverReport;
            internal const byte MsgSellPickup = EtgMultiplayerPlugin.MsgSellPickup;
            internal const byte MsgSellControl = EtgMultiplayerPlugin.MsgSellControl;
            internal const byte MsgMagnificenceState = EtgMultiplayerPlugin.MsgMagnificenceState;
            internal const byte MsgMagnificencePickup = EtgMultiplayerPlugin.MsgMagnificencePickup;
            internal const byte MsgNpcTradeRequest = EtgMultiplayerPlugin.MsgNpcTradeRequest;
            internal const byte MsgNpcTradeReply = EtgMultiplayerPlugin.MsgNpcTradeReply;
            internal const byte MsgSpiceState = EtgMultiplayerPlugin.MsgSpiceState;
            internal const byte RewardPassiveHoldingMask = EtgMultiplayerPlugin.RewardPassiveHoldingMask;
            internal const byte SellBeginAck = EtgMultiplayerPlugin.SellBeginAck;
            internal const byte SellPitAck = EtgMultiplayerPlugin.SellPitAck;
            internal const byte SellPitStage = EtgMultiplayerPlugin.SellPitStage;
            internal const byte EnvironmentTriggered = EtgMultiplayerPlugin.EnvironmentTriggered;
            internal const byte EnvironmentSellPit = EtgMultiplayerPlugin.EnvironmentSellPit;
            internal const int CoinSpawnPacketSize = EtgMultiplayerPlugin.CoinSpawnPacketSize;
            internal const int CoinClaimPacketSize = EtgMultiplayerPlugin.CoinClaimPacketSize;
            internal const int CoinGrantPacketSize = EtgMultiplayerPlugin.CoinGrantPacketSize;
            internal const int CoinRemovePacketSize = EtgMultiplayerPlugin.CoinRemovePacketSize;
            internal const int CoinGrantAckPacketSize = EtgMultiplayerPlugin.CoinGrantAckPacketSize;
            internal const int CoinLedgerPacketSize = EtgMultiplayerPlugin.CoinLedgerPacketSize;
            internal const int CoinAnnouncePacketSize = EtgMultiplayerPlugin.CoinAnnouncePacketSize;
            internal const int CoinAdoptPacketSize = EtgMultiplayerPlugin.CoinAdoptPacketSize;
            internal const int CoinResultPacketSize = EtgMultiplayerPlugin.CoinResultPacketSize;
            internal const int PacketSize = EtgMultiplayerPlugin.PacketSize;
            internal const int PickupSpawnLength = EtgMultiplayerPlugin.PickupSpawnLength;
            internal const int MaxPickupStateBytes = EtgMultiplayerPlugin.MaxPickupStateBytes;
            internal const int PickupHeaderSize = EtgMultiplayerPlugin.PickupHeaderSize;
            internal const int PickupStateMinimum = EtgMultiplayerPlugin.PickupStateMinimum;
            internal const int SellPickupTailSize = EtgMultiplayerPlugin.SellPickupTailSize;
            internal const int MagnificenceStateSize = EtgMultiplayerPlugin.MagnificenceStateSize;
            internal const int MagnificencePickupSize = EtgMultiplayerPlugin.MagnificencePickupSize;

            internal static PacketSlice Slice(byte[] data, int offset, int length)
            {
                return global::EtgMultiplayer.PacketInput.Slice(data, offset, length);
            }

            internal static bool Finite(float value)
            {
                return IsFinite(value);
            }
        }

        // Only the actor domain needs this view of private host definitions.
        internal static class ActorPacketAccess
        {
            internal const byte MsgEnemySnap = EtgMultiplayerPlugin.MsgEnemySnap;
            internal const byte MsgEnemyRemove = EtgMultiplayerPlugin.MsgEnemyRemove;
            internal const byte MsgEnemySpawn = EtgMultiplayerPlugin.MsgEnemySpawn;
            internal const byte MsgEnemyRequest = EtgMultiplayerPlugin.MsgEnemyRequest;
            internal const byte MsgEnemyDeath = EtgMultiplayerPlugin.MsgEnemyDeath;
            internal const byte MsgEnemyShardBurst = EtgMultiplayerPlugin.MsgEnemyShardBurst;
            internal const byte MsgBossState = EtgMultiplayerPlugin.MsgBossState;
            internal const byte MsgBossAssembly = EtgMultiplayerPlugin.MsgBossAssembly;
            internal const byte MsgBossAssemblyAck = EtgMultiplayerPlugin.MsgBossAssemblyAck;
            internal const byte MsgEnemyStatus = EtgMultiplayerPlugin.MsgEnemyStatus;
            internal const byte MsgJammedAssign = EtgMultiplayerPlugin.MsgJammedAssign;
            internal const byte MsgJammedState = EtgMultiplayerPlugin.MsgJammedState;
            internal const byte MsgLotJPulse = EtgMultiplayerPlugin.MsgLotJPulse;
            internal const byte MsgLotJState = EtgMultiplayerPlugin.MsgLotJState;
            internal const int BossAssemblyPacketSize = EtgMultiplayerPlugin.BossAssemblyPacketSize;
            internal const int PacketSize = EtgMultiplayerPlugin.PacketSize;

            internal static byte[] Exact(byte[] data, int offset, int length)
            {
                return global::EtgMultiplayer.PacketInput.Exact(data, offset, length);
            }

            internal static PacketSlice Slice(byte[] data, int offset, int length)
            {
                return global::EtgMultiplayer.PacketInput.Slice(data, offset, length);
            }

            internal static bool EnemySpawn(byte[] data, int offset, int length)
            {
                return IsCompleteEnemySpawn(data, offset, length);
            }

            internal static bool BossState(int length, int count, byte revision)
            {
                return IsCompleteBossState(length, count, revision);
            }

            internal static bool ShardBurst(byte[] data, byte revision, int offset, int length)
            {
                return ValidateEnemyShardBurst(data, revision, offset, length);
            }

            internal static bool EnemyStatus(PacketSlice slice)
            {
                return ValidEnemyStatusPacketSlice(slice);
            }
        }

        // Immutable plugin definitions and private validators still owned by their subsystems.
        internal static class CombatPacketAccess
        {
            internal const byte MsgEnemyHit = EtgMultiplayerPlugin.MsgEnemyHit;
            internal const byte MsgEnemyHitAck = EtgMultiplayerPlugin.MsgEnemyHitAck;
            internal const byte MsgProjectileContact = EtgMultiplayerPlugin.MsgProjectileContact;
            internal const byte MsgProjectileContactAck = EtgMultiplayerPlugin.MsgProjectileContactAck;
            internal const byte MsgProjectileSnapshot = EtgMultiplayerPlugin.MsgProjectileSnapshot;
            internal const byte MsgProjectileRemove = EtgMultiplayerPlugin.MsgProjectileRemove;
            internal const byte MsgRocketState = EtgMultiplayerPlugin.MsgRocketState;
            internal const byte MsgRocketEnd = EtgMultiplayerPlugin.MsgRocketEnd;
            internal const byte MsgRocketAck = EtgMultiplayerPlugin.MsgRocketAck;
            internal const byte MsgPlayerShots = EtgMultiplayerPlugin.MsgPlayerShots;
            internal const byte MsgPlayerShotEnds = EtgMultiplayerPlugin.MsgPlayerShotEnds;
            internal const byte MsgPlayerMesh = EtgMultiplayerPlugin.MsgPlayerMesh;
            internal const byte MsgPlayerMeshEnds = EtgMultiplayerPlugin.MsgPlayerMeshEnds;
            internal const byte MsgBlankUsed = EtgMultiplayerPlugin.MsgBlankUsed;
            internal const byte MsgBlankAck = EtgMultiplayerPlugin.MsgBlankAck;
            internal const byte EnemyHitInstantSingle = EtgMultiplayerPlugin.EnemyHitInstantSingle;
            internal const byte EnemyHitBlackHoleNova = EtgMultiplayerPlugin.EnemyHitBlackHoleNova;
            internal const byte EnemyHitNativeBlueGuon = EtgMultiplayerPlugin.EnemyHitNativeBlueGuon;
            internal const byte EnemyHitWolf = EtgMultiplayerPlugin.EnemyHitWolf;
            internal const byte EnemyHitNativePlayerExplosion = EtgMultiplayerPlugin.EnemyHitNativePlayerExplosion;
            internal const byte EnemyHitFreeze = EtgMultiplayerPlugin.EnemyHitFreeze;
            internal const byte EnemyHitDevolver = EtgMultiplayerPlugin.EnemyHitDevolver;
            internal const byte EnemyHitNativePlayerSword = EtgMultiplayerPlugin.EnemyHitNativePlayerSword;
            internal const int PacketSize = EtgMultiplayerPlugin.PacketSize;
            internal const int BlankDatagramSize = EtgMultiplayerPlugin.BlankDatagramSize;
            internal const int BlankCapabilityCountOffset = EtgMultiplayerPlugin.BlankCapabilityCountOffset;
            internal const int BlankCapabilityIdsOffset = EtgMultiplayerPlugin.BlankCapabilityIdsOffset;
            internal const uint Magic = EtgMultiplayerPlugin.Magic;

            internal static bool ProjectileRemove(byte[] data, int offset, int length)
            {
                return IsCompleteProjectileRemoveRange(data, offset, length);
            }

            internal static bool HitBatch(byte[] data)
            {
                return ValidateEnemyHitBatchPacket(data);
            }

            internal static bool HitBatchAck(byte[] data, int offset, int length)
            {
                return ValidateEnemyHitBatchAckRange(data, offset, length);
            }

            internal static bool Rocket(PacketSlice packet)
            {
                return IsCompleteRocketPacketSlice(packet);
            }

            internal static bool PlayerShots(byte[] data, bool ending, int offset, int length)
            {
                return IsCompletePlayerShotPacket(data, ending, offset, length);
            }

            internal static bool PlayerMesh(PacketSlice packet)
            {
                return IsCompletePlayerMeshSlice(packet);
            }

            internal static bool Finite(float value)
            {
                return IsFinite(value);
            }

            internal static bool FreezeHit(byte[] data, int offset, int length)
            {
                return FreezeHitPacketValid(data, offset, length);
            }
        }

        private static class CompletePacketScratch
        {
            [ThreadStatic] private static byte[][] buffers;

            internal static byte[] Copy(byte[] data, int offset, int length)
            {
                if (buffers == null) buffers = new byte[WireProtocol.DatagramBudget + 1][];
                byte[] scratch = buffers[length];
                if (scratch == null) scratch = buffers[length] = new byte[length];
                Buffer.BlockCopy(data, offset, scratch, 0, length);
                return scratch;
            }
        }

        internal static class PacketValidationValues
        {
            internal const uint Magic = EtgMultiplayerPlugin.Magic;
            internal const byte ProtocolRevision = EtgMultiplayerPlugin.ProtocolRevision;
            internal const int BossRecordSize = EtgMultiplayerPlugin.BossRecordSize;
            internal const int RoomRecordSize = EtgMultiplayerPlugin.RoomRecordSize;
            internal const int StatsMaxRecordsPerPacket = EtgMultiplayerPlugin.StatsMaxRecordsPerPacket;
            internal const int StatsRecordSize = EtgMultiplayerPlugin.StatsRecordSize;
            internal const int PacketSize = EtgMultiplayerPlugin.PacketSize;
            internal const int VitalsRecordSize = EtgMultiplayerPlugin.VitalsRecordSize;
            internal const byte MsgSuperhotReport = EtgMultiplayerPlugin.MsgSuperhotReport;

            internal static bool IsFinite(float value)
            {
                return EtgMultiplayerPlugin.IsFinite(value);
            }
        }

        private static bool IsCompletePacket(byte[] data, int offset, int length)
        {
            return global::EtgMultiplayer.PacketValidationDispatcher.IsCompletePacket(data, offset, length);
        }

        private static bool IsCompletePacketCore(byte[] data, int offset, int length, PacketEntry entry)
        {
            return global::EtgMultiplayer.PacketValidationDispatcher.IsCompletePacketCore(data, offset, length, entry);
        }

        private static byte[] CopyPacket(byte[] data, int offset, int length)
        {
            return global::EtgMultiplayer.PacketValidationDispatcher.CopyPacket(data, offset, length);
        }

        private static bool TryReadPacketOpcode(byte[] data, int offset, int length, out byte opcode)
        {
            return global::EtgMultiplayer.PacketValidationDispatcher.TryReadPacketOpcode(data, offset, length, out opcode);
        }

        private static bool TryValidatePacketRange(byte[] data, int offset, int length, out bool valid)
        {
            return global::EtgMultiplayer.PacketValidationDispatcher.TryValidatePacketRange(data, offset, length, out valid);
        }

        private static bool TryValidatePacketShape(byte[] data, int offset, int length, byte opcode, out bool valid)
        {
            return global::EtgMultiplayer.PacketValidationDispatcher.TryValidatePacketShape(data, offset, length, opcode, out valid);
        }

        private static bool TryValidatePacketCore(byte[] data, int offset, int length, byte opcode,
            PacketEntry entry, out bool valid)
        {
            return global::EtgMultiplayer.PacketValidationDispatcher.TryValidatePacketCore(data, offset, length, opcode, entry, out valid);
        }

        private static bool IsCompleteBossState(int length, int count, byte revision)
        {
            return global::EtgMultiplayer.PacketValidationDispatcher.IsCompleteBossState(length, count, revision);
        }

        private static bool IsCompleteRoomStatePacket(int length, byte roomCount, byte revision)
        {
            return global::EtgMultiplayer.PacketValidationDispatcher.IsCompleteRoomStatePacket(length, roomCount, revision);
        }

        internal static bool IsCompleteRunStatsPacket(int length, byte count, byte revision)
        {
            return global::EtgMultiplayer.PacketValidationDispatcher.IsCompleteRunStatsPacket(length, count, revision);
        }

        internal static bool IsCompleteSpectrePhasePacket(int length, byte revision)
        {
            return global::EtgMultiplayer.PacketValidationDispatcher.IsCompleteSpectrePhasePacket(length, revision);
        }

        internal static bool IsCompleteVitals0x34Packet(int length)
        {
            return global::EtgMultiplayer.PacketValidationDispatcher.IsCompleteVitals0x34Packet(length);
        }

        internal static bool IsCompleteVitals0x35Packet(int length, byte count)
        {
            return global::EtgMultiplayer.PacketValidationDispatcher.IsCompleteVitals0x35Packet(length, count);
        }

        internal static bool IsCompleteSuperhotPacket(byte[] data, int offset, int length, byte opcode)
        {
            return global::EtgMultiplayer.PacketValidationDispatcher.IsCompleteSuperhotPacket(data, offset, length, opcode);
        }

        private static bool IsCompleteEnemySpawn(byte[] data, int offset, int length)
        {
            return global::EtgMultiplayer.PacketValidationDispatcher.IsCompleteEnemySpawn(data, offset, length);
        }

        private static bool IsCompleteProjectileRemoveRange(byte[] data, int offset, int length)
        {
            return global::EtgMultiplayer.PacketValidationDispatcher.IsCompleteProjectileRemoveRange(data, offset, length);
        }
    }
}
