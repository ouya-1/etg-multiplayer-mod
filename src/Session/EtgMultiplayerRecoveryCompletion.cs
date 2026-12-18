using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int ClientRecoveryCompletionCapacity = 8;
        private readonly CoopRecoveryInteractionCore coopRecoveryInteraction = new CoopRecoveryInteractionCore();
        private readonly Dictionary<PlayerController, ClientRecoveryCompletion> clientRecoveryCompletions =
            new Dictionary<PlayerController, ClientRecoveryCompletion>();
        private readonly ClientRecoveryCompletionGateCore clientRecoveryCompletionGate = new ClientRecoveryCompletionGateCore();
        private bool clientRecoveryCompletionActive { get { return clientRecoveryCompletionGate.Active; } }

        private sealed class ClientRecoveryCompletionGateCore
        {
            private bool clientRecoveryCompletionActive;
            internal bool Active { get { return clientRecoveryCompletionActive; } }

            internal bool TryBegin(EtgMultiplayerPlugin owner, byte[] packet, PeerHandle source)
            {
                if (clientRecoveryCompletionActive || !owner.ClientRecoveryHandshakeMatches(packet, source)) return false;
                clientRecoveryCompletionActive = true;
                return true;
            }

            internal void Clear() { clientRecoveryCompletionActive = false; }
        }

        private sealed class ClientRecoveryCompletion
        {
            public ClientRecoveryHandshake handshake;
            public Guid nonce;
            public PlayerController player, recoveryOwner, coopOwner;
            public HealthHaver health;
            public UnityEngine.Object body, gun, secondGun, knockback, sprite, animator, firstHand, secondHand;
            public ClientJournalRestore journalReceipt;
            public ClientInventoryPreparation preparation;
            public PlayerVitals vitals, before, after;
            public CoopLife life, lifeBefore;
            public uint hit, rescue, shot, mesh, completedEpoch, hostCompletedEpoch;
            public uint nextHit, nextRescue, nextShot, nextMesh;
            public int drop, nextDrop, deaths, coopOwnerId, playerId;
            public bool prepared, downed, recoveryDamage, coopDamage, coopCollisions;
            public bool debug, godMode, godMember, suppressAnimation, forceZero, started, completed, failed;
            public bool nextDowned, nextCoopDamage, nextCoopCollisions, restoredAlive;
            public Color coopColor, nextCoopColor;
            public byte phase;
            public float recoveryStart, sendTimer, nativeHealth, nativeArmor, nativeMaximum, completedAt;
            public bool nativeDamage;
        }

        private static CoopLife CopyRecoveryLife(CoopLife source)
        {
            return new CoopLife {
                identity = source.identity, deaths = source.deaths, revivedDeaths = source.revivedDeaths,
                reviveFloor = source.reviveFloor, revival = source.revival, downed = source.downed, rescuer = source.rescuer,
                progress = source.progress, phase = source.phase, reason = source.reason, profile = source.profile,
                lifeRevision = source.lifeRevision, anchor = source.anchor, anchorFloor = source.anchorFloor, ghostSpeed = source.ghostSpeed,
                committedPublished = source.committedPublished, episodeStart = source.episodeStart,
                episodeTicks = source.episodeTicks, recoveryStart = source.recoveryStart };
        }

        private static bool RecoveryLifeSame(CoopLife left, CoopLife right)
        {
            return left != null && right != null && left.identity == right.identity
                && left.deaths == right.deaths && left.revivedDeaths == right.revivedDeaths
                && left.reviveFloor == right.reviveFloor && left.revival == right.revival && left.downed == right.downed
                && left.rescuer == right.rescuer && left.progress.Equals(right.progress)
                && left.phase == right.phase && left.reason == right.reason && left.profile == right.profile
                && left.lifeRevision == right.lifeRevision && left.anchor.Equals(right.anchor)
                && left.anchorFloor == right.anchorFloor
                && left.ghostSpeed.Equals(right.ghostSpeed)
                && left.committedPublished == right.committedPublished
                && left.episodeStart.Equals(right.episodeStart) && left.episodeTicks.Equals(right.episodeTicks)
                && left.recoveryStart.Equals(right.recoveryStart);
        }

        private static bool RecoveryCompletionObjectCurrent(UnityEngine.Object value, UnityEngine.Object expected)
        {
            return ReferenceEquals(value, expected) && (ReferenceEquals(expected, null) || expected != null);
        }

        private ClientRecoveryCompletion CaptureClientRecoveryCompletion(byte[] packet)
        {
            ClientRecoveryHandshake handshake = clientRecoveryHandshake;
            RequireRecovery(ClientRecoveryHandshakeCurrent(handshake), "Recovery acknowledgement owner is unavailable.");
            PlayerController player = handshake.player;
            CoopLife life = null;
            RequireRecovery(localVitals != null && coopLives.TryGetValue(mySlot, out life) && life != null
                && life.identity == participantId && player.specRigidbody != null
                && ReferenceEquals(recoveryProtectedPlayer, player) && player.healthHaver.PreventAllDamage
                && !settlementPending && !settlementFinalized,
                "Recovery acknowledgement has no protected native owner.");
            ClientJournalRestore receipt = null;
            if (!handshake.hostResume)
                RequireRecovery(clientJournalRestores.TryGetValue(player, out receipt) && receipt.completed
                    && !receipt.failed && ReferenceEquals(receipt.journal, handshake.journal),
                    "Recovery acknowledgement has no exact committed journal.");
            PlayerVitals authoritative = ReadVitalsCoreRecord(packet, RecoveryHandshakeVitalsOffset);
            if (authoritative == null)
            {
                for (int i = RecoveryHandshakeVitalsOffset; i < RecoveryHandshakeTailOffset; i++)
                    RequireRecovery(packet[i] == 0, "Recovery acknowledgement has malformed vitals.");
            }
            else RequireRecovery(packet[RecoveryHandshakeVitalsOffset] == mySlot,
                "Recovery acknowledgement vitals belong to another slot.");
            int nextDrop = BitConverter.ToInt32(packet, 36);
            RequireRecovery(nextDrop > 0, "Recovery acknowledgement has an invalid drop counter.");
            HealthHaver health = player.healthHaver;
            ClientRecoveryCompletion completion = new ClientRecoveryCompletion {
                handshake = handshake, nonce = handshake.nonce, player = player, health = health,
                body = player.specRigidbody, gun = player.inventory.CurrentGun, secondGun = player.inventory.CurrentSecondaryGun,
                knockback = player.knockbackDoer, sprite = player.sprite, animator = player.spriteAnimator,
                firstHand = player.primaryHand, secondHand = player.secondaryHand,
                recoveryOwner = recoveryProtectedPlayer, recoveryDamage = recoverySavedPreventDamage,
                coopOwner = coopProtectedPlayer, coopOwnerId = coopProtectedPlayerId, playerId = player.GetInstanceID(),
                coopDamage = coopSavedPreventDamage, coopCollisions = coopSavedCollisions, coopColor = coopSavedColor,
                preparation = clientInventoryPreparation, prepared = clientRecoveryInventoryPrepared,
                journalReceipt = receipt, vitals = localVitals, before = CopyRecoveryVitals(localVitals),
                after = CopyRecoveryVitals(localVitals), life = life, lifeBefore = CopyRecoveryLife(life),
                hit = nextHitSequence, drop = nextDropId, rescue = localRescueSequence,
                shot = playerShotLifecycleCounters.CurrentId, mesh = nextPlayerMeshId, deaths = player.DeathsThisRun,
                nextHit = Math.Max(nextHitSequence, BitConverter.ToUInt32(packet, 32)),
                nextDrop = Math.Max(nextDropId, nextDrop),
                nextRescue = Math.Max(localRescueSequence, BitConverter.ToUInt32(packet, 96)),
                nextShot = Math.Max(playerShotLifecycleCounters.CurrentId, BitConverter.ToUInt32(packet, 100)),
                nextMesh = Math.Max(nextPlayerMeshId, BitConverter.ToUInt32(packet, 104)),
                completedEpoch = clientRecoveryCompletedEpoch, hostCompletedEpoch = clientHostResumeCompletedEpoch,
                downed = localDowned, phase = localLifePhase, recoveryStart = localRecoveryStart,
                sendTimer = vitalsSendTimer, debug = DebugModeEnabled, godMode = DebugGodModeSelected,
                godMember = godModePlayers.Contains(player), suppressAnimation = coopLifeReplication.WipeDeathAnimationSuppressed,
                forceZero = player.ForceZeroHealthState, nativeHealth = health.GetCurrentHealth(),
                nativeArmor = health.Armor, nativeMaximum = health.GetMaxHealth(),
                nativeDamage = health.PreventAllDamage };
            if (authoritative != null)
            {
                if (unchecked((int)(authoritative.sequence - completion.after.sequence)) > 0)
                    completion.after.sequence = authoritative.sequence;
                completion.after.damageTaken = Math.Max(completion.after.damageTaken, authoritative.damageTaken);
                completion.after.armorLost = Math.Max(completion.after.armorLost, authoritative.armorLost);
                completion.after.deaths = Math.Max(completion.after.deaths, authoritative.deaths);
            }
            completion.after.sequence++;
            if (completion.after.sequence == 0) completion.after.sequence = 1;
            return completion;
        }

        private void RequireClientRecoveryCompletion(ClientRecoveryCompletion completion)
        {
            RequireRecovery(completion != null && !completion.failed && !completion.completed
                && ReferenceEquals(clientRecoveryHandshake, completion.handshake)
                && completion.handshake.nonce == completion.nonce
                && ClientRecoveryHandshakeCurrent(completion.handshake),
                "Recovery acknowledgement changed during native completion.");
            PlayerController player = completion.player;
            RequireRecovery(player != null && completion.health != null
                && RecoveryCompletionObjectCurrent(player.specRigidbody, completion.body)
                && RecoveryCompletionObjectCurrent(player.inventory.CurrentGun, completion.gun)
                && RecoveryCompletionObjectCurrent(player.inventory.CurrentSecondaryGun, completion.secondGun)
                && RecoveryCompletionObjectCurrent(player.knockbackDoer, completion.knockback)
                && RecoveryCompletionObjectCurrent(player.sprite, completion.sprite)
                && RecoveryCompletionObjectCurrent(player.spriteAnimator, completion.animator)
                && RecoveryCompletionObjectCurrent(player.primaryHand, completion.firstHand)
                && RecoveryCompletionObjectCurrent(player.secondaryHand, completion.secondHand)
                && player.ForceZeroHealthState == completion.forceZero && player.DeathsThisRun == completion.deaths
                && completion.health.GetCurrentHealth().Equals(completion.nativeHealth)
                && completion.health.Armor.Equals(completion.nativeArmor)
                && completion.health.GetMaxHealth().Equals(completion.nativeMaximum)
                && completion.health.PreventAllDamage == completion.nativeDamage,
                "Recovery native state changed during completion.");
            CoopLife life;
            RequireRecovery(coopLives.TryGetValue(mySlot, out life) && ReferenceEquals(life, completion.life)
                && RecoveryLifeSame(life, completion.lifeBefore)
                && ReferenceEquals(localVitals, completion.vitals) && RecoveryVitalsSame(localVitals, completion.before)
                && nextHitSequence == completion.hit && nextDropId == completion.drop
                && localRescueSequence == completion.rescue && playerShotLifecycleCounters.CurrentId == completion.shot
                && nextPlayerMeshId == completion.mesh && clientRecoveryCompletedEpoch == completion.completedEpoch
                && clientHostResumeCompletedEpoch == completion.hostCompletedEpoch
                && ReferenceEquals(clientInventoryPreparation, completion.preparation)
                && clientRecoveryInventoryPrepared == completion.prepared
                && ReferenceEquals(recoveryProtectedPlayer, completion.recoveryOwner)
                && recoverySavedPreventDamage == completion.recoveryDamage
                && coopProtection.MatchesRecoverySnapshot(completion.coopOwner, completion.coopOwnerId,
                    completion.coopDamage, completion.coopCollisions, completion.coopColor)
                && localDowned == completion.downed && localLifePhase == completion.phase
                && localRecoveryStart.Equals(completion.recoveryStart) && vitalsSendTimer.Equals(completion.sendTimer)
                && DebugModeEnabled == completion.debug && DebugGodModeSelected == completion.godMode
                && godModePlayers.Contains(player) == completion.godMember
                && coopLifeReplication.WipeDeathAnimationSuppressed == completion.suppressAnimation
                && !settlementPending && !settlementFinalized,
                "Recovery managed state changed during completion.");
            if (completion.journalReceipt != null)
            {
                ClientJournalRestore receipt;
                RequireRecovery(clientJournalRestores.TryGetValue(player, out receipt)
                    && ReferenceEquals(receipt, completion.journalReceipt) && receipt.completed && !receipt.failed
                    && ReferenceEquals(receipt.journal, completion.handshake.journal),
                    "Recovery journal receipt changed during completion.");
            }
        }

        private void SetClientRecoveryHealth(ClientRecoveryCompletion completion, float value)
        {
            RequireClientRecoveryCompletion(completion);
            completion.nativeHealth = Mathf.Min(value, completion.nativeMaximum);
            completion.health.ForceSetCurrentHealth(value);
            RequireClientRecoveryCompletion(completion);
        }

        private void SetClientRecoveryArmor(ClientRecoveryCompletion completion, float value)
        {
            RequireClientRecoveryCompletion(completion);
            float restoreHealth = completion.nativeHealth;
            bool reviveForArmor = value > 0f && !completion.forceZero && completion.health.IsDead;
            if (reviveForArmor)
            {
                RequireRecovery(completion.nativeMaximum > 0f, "Recovery armor has no native health capacity.");
                // Native Armor ignores a dead non-robot player; retain recovery protection throughout.
                SetClientRecoveryHealth(completion, Mathf.Min(1f, completion.nativeMaximum));
            }
            completion.nativeArmor = value;
            completion.health.Armor = value;
            RequireClientRecoveryCompletion(completion);
            if (reviveForArmor) SetClientRecoveryHealth(completion, restoreHealth);
        }

        private void ApplyClientRecoveryCompletion(ClientRecoveryCompletion completion, PlayerVitals authoritative)
        {
            PlayerController player = completion.player;
            Action validate = delegate { RequireClientRecoveryCompletion(completion); };
            if (authoritative != null
                && !clientRecoveryProgress.ArkFactoryReset
                && clientGunSoulRecoverySequence == 0
                && unchecked((int)(authoritative.sequence - completion.before.sequence)) > 0)
            {
                SetClientRecoveryHealth(completion, authoritative.health);
                SetClientRecoveryArmor(completion, authoritative.armor);
            }
            CoopLife life = completion.lifeBefore;
            bool hostMidRunGhostWait = life.downed && life.reason == LifeReasonMidRunWait
                && life.anchorFloor == completion.handshake.floor;
            bool hostDown = life.downed && life.deaths > life.revivedDeaths;
            if (hostDown)
            {
                SetClientRecoveryHealth(completion, 0f);
                SetClientRecoveryArmor(completion, 0f);
            }
            bool ownsSnapshot = ReferenceEquals(completion.coopOwner, player)
                && completion.coopOwnerId == completion.playerId;
            bool heal = completion.health.IsDead && !hostDown && !life.downed
                && life.revivedDeaths >= completion.after.deaths;
            bool pendingRevival = heal && life.deaths == completion.after.deaths
                && life.revivedDeaths == completion.after.deaths && life.reviveFloor == completion.handshake.floor
                && (life.revival == CoopRevivalKind.Chest || life.revival == CoopRevivalKind.ChestImmediate
                    || life.revival == CoopRevivalKind.Boss || life.revival == CoopRevivalKind.FriendshipCookie);
            heal = heal && !pendingRevival;
            completion.nextDowned = (completion.health.IsDead && !heal) || hostMidRunGhostWait;
            completion.nextCoopDamage = ownsSnapshot ? completion.coopDamage : completion.recoveryDamage;
            completion.nextCoopCollisions = ownsSnapshot ? completion.coopCollisions : player.specRigidbody.CollideWithOthers;
            completion.nextCoopColor = ownsSnapshot ? completion.coopColor
                : player.sprite != null ? player.sprite.color : Color.white;
            if (completion.nextDowned)
            {
                coopLifeReplication.AnchorDownedPlayerAt(life.anchor);
                localRecoveryVitals.RestoreGhostSpeed(life.ghostSpeed, player);
                RecoverCoopPitFall(player);
                if (!completion.downed || !ownsSnapshot || !player.IsGhost) ApplyCoopDowningNative(player, validate);
            }
            else if (heal || completion.downed || ownsSnapshot || player.IsGhost)
            {
                // Health writes use the completion lease; the shared helper restores presentation.
                if (heal)
                {
                    if (completion.forceZero || completion.nativeMaximum <= 0f)
                        SetClientRecoveryArmor(completion, Mathf.Max(2f, completion.nativeArmor));
                    else SetClientRecoveryHealth(completion, Mathf.Min(1f, completion.nativeMaximum));
                    completion.health.IsVulnerable = true;
                    validate();
                }
                RestoreCoopPlayerNative(player, false, ownsSnapshot, completion.nativeDamage,
                    completion.coopCollisions, completion.coopColor, validate);

                if (heal)
                {
                    completion.health.TriggerInvulnerabilityPeriod(2f);
                    validate();
                }
                completion.restoredAlive = true;
            }

            completion.after.health = completion.nativeHealth;
            completion.after.maximum = completion.nativeMaximum;
            completion.after.armor = completion.nativeArmor;
            completion.after.flags = (byte)((completion.after.flags & ~1) | (completion.nextDowned ? 1 : 0));
            if (completion.journalReceipt != null)
            {
                ClientRecoveryJournal journal = completion.handshake.journal;
                bool cloneWaiting = completion.nextDowned && (journal.vitals.flags & 5) == 5
                    && journal.floor == completion.handshake.floor
                    && completion.before.deaths == journal.vitals.deaths
                    && completion.after.deaths == journal.vitals.deaths
                    && life.deaths <= journal.vitals.deaths && life.revivedDeaths < journal.vitals.deaths;
                completion.after.flags = (byte)((completion.after.flags & ~4) | (cloneWaiting ? 4 : 0));
                bool gunSoulWaiting = completion.nextDowned && journal.gunSoul != null && journal.gunSoul.waiting
                    && journal.floor == completion.handshake.floor
                    && completion.before.deaths == journal.vitals.deaths
                    && completion.after.deaths == journal.vitals.deaths
                    && life.deaths <= journal.vitals.deaths && life.revivedDeaths < journal.vitals.deaths;
                completion.after.flags = (byte)((completion.after.flags & ~32) | (gunSoulWaiting ? 32 : 0));
            }
            completion.completedAt = Time.unscaledTime;
            validate();
        }

        // No native input or damage lease is released during the staged restore.
        // Keep the recovery gate closed across release callbacks, then publish only
        // if the same native player and ACK are still current.
        private void ReleaseCompletedClientRecoveryProtection(ClientRecoveryCompletion completion)
        {
            RequireClientRecoveryCompletion(completion);
            if (completion.restoredAlive)
            {
                completion.player.CurrentInputState = PlayerInputState.AllInput;
                RequireClientRecoveryCompletion(completion);
            }
            completion.player.ClearInputOverride(RecoveryInput);
            RequireClientRecoveryCompletion(completion);
            bool ownsSnapshot = ReferenceEquals(completion.coopOwner, completion.player)
                && completion.coopOwnerId == completion.playerId;
            completion.nativeDamage = completion.nextDowned
                || (ownsSnapshot ? completion.coopDamage : completion.recoveryDamage)
                || (completion.debug && completion.godMode);
            completion.health.PreventAllDamage = completion.nativeDamage;
            RequireClientRecoveryCompletion(completion);
        }

        private bool OwnsClientRecoveryAcknowledgement(ClientRecoveryHandshake attempt)
        {
            return attempt != null && ReferenceEquals(clientRecoveryHandshake, attempt)
                && ClientRecoveryHandshakeCurrent(attempt);
        }

        private bool ClientRecoveryPublicationCurrent(ClientRecoveryCompletion completion)
        {
            ClientRecoveryHandshake attempt = completion.handshake;
            return completion.completed && Instance == this
                && RecoveryIdentityMatches(true, attempt.slot, attempt.wire, attempt.run, attempt.participant,
                    attempt.epoch, attempt.binding) && myFloor == attempt.floor && manualPeer.Equals(attempt.connection)
                && clientRecoveryCompletedEpoch == attempt.epoch && clientRecoveryHandshake == null
                && GameManager.HasInstance && ReferenceEquals(GameManager.Instance, attempt.manager)
                && completion.player != null && ReferenceEquals(attempt.manager.PrimaryPlayer, completion.player);
        }

        private void PublishClientRecoveryCompletion(ClientRecoveryCompletion completion)
        {
            RequireClientRecoveryCompletion(completion);
            combatProgress.RestorePublishedHitSequence(completion.nextHit);
            pickupGrantAndIdentity.RestoreDropId(completion.nextDrop);
            coopLifeReplication.ResumeRescueSequence(completion.nextRescue);
            playerShotLifecycleCounters.ResumeRecoveredId(completion.nextShot);
            playerMeshIdCursor.PublishRecoveredId(completion.nextMesh);
            localVitals.sequence = completion.after.sequence; localVitals.flags = completion.after.flags;
            localVitals.health = completion.after.health; localVitals.maximum = completion.after.maximum;
            localVitals.armor = completion.after.armor; localVitals.damageTaken = completion.after.damageTaken;
            localVitals.armorLost = completion.after.armorLost; localVitals.deaths = completion.after.deaths;
            completion.player.DeathsThisRun = completion.after.deaths;
            SetLocalDowned(completion.nextDowned);
            if (completion.journalReceipt != null) teamCloneWaitSlot.RestoreJournalWait(completion.after.flags);
            if (completion.journalReceipt != null) localRecoveryVitals.RestoreJournalWait(completion.after.flags);
            if (completion.nextDowned)
            {
                coopLifeReplication.AnchorDownedPlayerAt(completion.lifeBefore.anchor);
                localRecoveryVitals.RestoreGhostSpeed(completion.lifeBefore.ghostSpeed, completion.player);
                midRunGhostWait.PublishDownedRecovery(completion.lifeBefore, completion.handshake.floor);
                coopProtection.PublishDownedRecovery(completion.player, completion.playerId,
                    completion.nextCoopDamage, completion.nextCoopCollisions, completion.nextCoopColor);
                SetLocalLifePhase(completion.lifeBefore.phase);
            }
            else
            {
                midRunGhostWait.EndWait();
                coopProtection.ClearIdentity();
                if (completion.restoredAlive || completion.lifeBefore.reason == LifeReasonFloorLoad)
                {
                    if (completion.lifeBefore.phase == LifePhaseAlive)
                        SetLocalAliveAndClearRecoveryStart();
                    else
                        BeginLocalRecoveryAt(completion.completedAt);
                }
            }
            clientRecoveryProgress.ReleaseProtection();
            if (completion.debug && completion.godMode) godModePlayers.Add(completion.player);
            if (completion.journalReceipt != null) clientJournalRestores.Remove(completion.player);
            ClearClientInventoryPreparation();
            clientRecoveryGate.ClearRequirement();
            if (completion.handshake.hostResume)
            {
                coopRecoveryInteraction.ClearHostResumeRequirement();
                checkpointHandoff.CompleteClientResume(sessionEpoch);
            }
            clientRecoveryProgress.PublishCompletion(sessionEpoch);
            RequireRecovery(clientRecoveryGate.TryConsumePublishedHandshake(completion.handshake), "client recovery publication owner");
            CompleteGunSoulWorldRecovery();
            localRecoveryVitals.RequestImmediateReport();
            completion.completed = true;
            clientRecoveryCompletions.Remove(completion.player);
        }

        private void CompleteClientRecoveryHandshake(byte[] packet, PeerHandle source)
        {
            if (!clientRecoveryCompletionGate.TryBegin(this, packet, source)) return;
            ClientRecoveryHandshake attempt = clientRecoveryHandshake;
            ClientRecoveryCompletion completion = null;
            try
            {
                byte[] frozen = (byte[])packet.Clone();
                PlayerController player = clientRecoveryHandshake.player;
                RequireRecovery(!clientRecoveryCompletions.ContainsKey(player),
                    "This native recovery completion cannot be replayed.");
                List<PlayerController> retired = new List<PlayerController>();
                foreach (PlayerController owner in clientRecoveryCompletions.Keys)
                    if (owner == null) retired.Add(owner);
                foreach (PlayerController owner in retired) clientRecoveryCompletions.Remove(owner);
                RequireRecovery(clientRecoveryCompletions.Count < ClientRecoveryCompletionCapacity,
                    "Recovery completion capacity exhausted.");
                completion = CaptureClientRecoveryCompletion(frozen);
                RequireClientRecoveryCompletion(completion);
                clientRecoveryCompletions.Add(player, completion);
                completion.started = true;
                ApplyClientRecoveryCompletion(completion, ReadVitalsCoreRecord(frozen, RecoveryHandshakeVitalsOffset));
                ReleaseCompletedClientRecoveryProtection(completion);
                PublishClientRecoveryCompletion(completion);
            }
            catch (Exception error)
            {
                string failure = error.Message;
                if (completion != null && completion.started && !completion.completed)
                {
                    try
                    {
                        // Native output validation can fail while this still owns the player.
                        // Reprotect only that exact owner; do not touch a callback-installed replacement.
                        if (OwnsClientRecoveryAcknowledgement(attempt))
                        {
                            completion.player.SetInputOverride(RecoveryInput);
                            if (OwnsClientRecoveryAcknowledgement(attempt))
                                completion.health.PreventAllDamage = true;
                        }
                    }
                    catch (Exception protectionError) { failure += "; recovery protection: " + protectionError.Message; }
                    finally { completion.failed = true; }
                }
                if (OwnsClientRecoveryAcknowledgement(attempt))
                    SetRecoveryError("Recovery acknowledgement remains blocked: " + failure);
                else LogBoth("Discarded retired recovery acknowledgement: " + failure);
            }
            finally { clientRecoveryCompletionGate.Clear(); }
            if (completion == null || !ClientRecoveryPublicationCurrent(completion)) return;
            if (steamLobby != null) steamLobby.NoteBaselineInstalled();
            if (!ClientRecoveryPublicationCurrent(completion)) return;
            PersistClientRecovery();
            if (ClientRecoveryPublicationCurrent(completion))
                LogBoth("Client recovery acknowledged; original slot " + attempt.slot + " is playable.");
        }
    }
}
