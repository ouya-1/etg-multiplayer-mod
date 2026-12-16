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
            activeEffectsState.damageCreditLedgerTotal += amount;
            activeEffectsState.damageCreditLedgerEvents++;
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
            activeEffectsState.activeItemDamageCreditEvents = activeEffectsState.damageCreditLedgerEvents;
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
            if (now < activeEffectsState.damageCreditNextSendAt) return;
            float delta = activeEffectsState.damageCreditLedgerTotal - activeEffectsState.damageCreditSentTotal;
            activeEffectsState.damageCreditSentTotal = activeEffectsState.damageCreditLedgerTotal;
            activeEffectsState.damageCreditNextSendAt = now + ActiveDamageCreditInterval;
            activeEffectsState.damageCreditSequence++;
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
            activeEffectsState.activeItemDamageCreditEvents = activeEffectsState.damageCreditLedgerEvents;
            activeEffectsState.activeItemDamageCreditAmount = delta;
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
                        if (ParticipantForSlot(slot) != Guid.Empty) activeEffectsState.damageCreditDirtySlots |= 1 << slot;
                foreach (KeyValuePair<PeerHandle, Peer> pair in peers)
                {
                    Peer peer = pair.Value;
                    int slot = peer.assignedSlot;
                    if (slot <= 0 || slot > MaxPeers) continue;
                    int bit = 1 << slot;
                    if (advanced) activeEffectsState.damageCreditDirtySlots |= bit;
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
                        activeEffectsState.damageCreditDirtySlots &= ~bit;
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
                if (activeEffectsState.damageCreditPendingWorld == activeEffectsState.activeItemAnswerGeneration
                    && (generation == activeEffectsState.damageCreditPending[5] ? total <= BitConverter.ToSingle(activeEffectsState.damageCreditPending, 12)
                        : unchecked((sbyte)(generation - activeEffectsState.damageCreditPending[5])) <= 0)) return;
                Array.Copy(packet, activeEffectsState.damageCreditPending, ActiveItemUseDatagramSize);
                activeEffectsState.damageCreditPendingWorld = activeEffectsState.activeItemAnswerGeneration;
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
                activeEffectsState.damageCreditAppliedGeneration = generation;
                activeEffectsState.damageCreditAppliedTotal = 0f;
                activeEffectsState.damageCreditAppliedSequence = 0;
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
                    activeEffectsState.damageCreditAppliedTotal = total;
                    activeEffectsState.damageCreditAppliedSequence = sequence;
                }
                activeEffectsState.activeItemDamageCreditIgnored++;
                float now = Time.unscaledTime;
                if (verboseLogs || now >= activeEffectsState.damageCreditSkipLogAt)
                {
                    LogBoth("Active-item damage credit not applied: local=" + (local != null)
                        + " ghost=" + (local != null && local.IsGhost)
                        + (activeEffectsState.damageCreditSkipLogSuppressed > 0 ? " suppressed=" + activeEffectsState.damageCreditSkipLogSuppressed : ""));
                    activeEffectsState.damageCreditSkipLogSuppressed = 0;
                    activeEffectsState.damageCreditSkipLogAt = now + DamageCreditSkipLogIntervalSeconds;
                }
                else
                {
                    activeEffectsState.damageCreditSkipLogSuppressed++;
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
            activeEffectsState.damageCreditAppliedTotal = total;
            activeEffectsState.damageCreditAppliedSequence = sequence;
            activeEffectsState.activeItemDamageCreditAppliedTotal = total;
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
    }
}
