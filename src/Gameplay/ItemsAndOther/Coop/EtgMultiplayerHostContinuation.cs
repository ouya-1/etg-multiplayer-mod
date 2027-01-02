using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly Action<HostCheckpoint> finishCheckpointCapture =
            delegate(HostCheckpoint checkpoint) { checkpoint.floor.cloneSlot = 0; };
        private static readonly Action<HostCheckpoint> captureCheckpointLayout =
            delegate(HostCheckpoint checkpoint) { checkpoint.layout = CheckpointLayoutHash(); };
        private readonly HostCheckpointHandoffCore<HostCheckpoint, CheckpointNativeRestore> checkpointHandoff =
            new HostCheckpointHandoffCore<HostCheckpoint, CheckpointNativeRestore>(finishCheckpointCapture, captureCheckpointLayout);

        private CheckpointNativeRestore activeCheckpointNativeRestore { get { return checkpointHandoff.ActiveCheckpointNativeRestore; } }
        private HostCheckpoint availableHostCheckpoint { get { return checkpointHandoff.AvailableHostCheckpoint; } }
        private CheckpointNativeRestore clientCheckpointNativeRestore { get { return checkpointHandoff.ClientCheckpointNativeRestore; } }
        private HostCheckpoint clientHostCheckpoint { get { return checkpointHandoff.ClientHostCheckpoint; } }
        private uint clientHostResumeCompletedEpoch { get { return checkpointHandoff.ClientHostResumeCompletedEpoch; } }
        private HostCheckpoint continuingHostCheckpoint { get { return checkpointHandoff.ContinuingHostCheckpoint; } }
        private string hostCheckpointError { get { return checkpointHandoff.HostCheckpointError; } }
        private CheckpointNativeRestore hostCheckpointNativeRestore { get { return checkpointHandoff.HostCheckpointNativeRestore; } }
        private float hostCheckpointNoticeUntil { get { return checkpointHandoff.HostCheckpointNoticeUntil; } }
        private float hostCheckpointRetry { get { return checkpointHandoff.HostCheckpointRetry; } }
        private bool hostContinuationPending { get { return checkpointHandoff.HostContinuationPending; } }
        private bool hostContinuationPrepared { get { return checkpointHandoff.HostContinuationPrepared; } }
        private bool hostSelectingCharacter { get { return checkpointHandoff.HostSelectingCharacter; } }
        private HostCheckpoint pendingHostCheckpoint { get { return checkpointHandoff.PendingHostCheckpoint; } }

        private byte[] bufferedHostCheckpoint;
        private ushort bufferedHostCheckpointVersion;
        private string hostCheckpointPath;
        private CheckpointNativeContext checkpointGenerationContext;
        private CheckpointReceiver clientHostReceiver;
        private Guid clientHostTransfer;
        private bool clientHostResumeRequired { get { return coopRecoveryInteraction.HostResumeRequired; } }
        private bool clientHostResumePrepared, clientHostResumeApplied;
        private float clientHostResumeDiagTimer;
        private bool clientHostSelectingCharacter;
        private long hostCheckpointWrites, hostContinuationRestores, clientHostResumeRestores;
        private const int CheckpointNativeRestoreCapacity = 8;
        private readonly Dictionary<PlayerController, CheckpointNativeRestore> checkpointNativeRestores =
            new Dictionary<PlayerController, CheckpointNativeRestore>();

        private sealed class CheckpointNativeRestore
        {
            public GameManager manager;
            public PlayerController player;
            public object inventory, consumables, health, dungeon, data, descriptor, loading;
            public HostCheckpoint checkpoint;
            public CheckpointPlayer saved;
            public Guid wire, run, participant, host, checkpointId, transportParticipant;
            public uint epoch, binding, transportBinding, transportGeneration, identityBinding, identityGeneration;
            public int floor, hostFloor, followedFloor;
            public byte slot;
            public bool client, started, completed, failed, floorLoadStarted;
            public byte[] bytes;
            public PeerHandle connection;
            public Peer transport, identity;
        }

        private CheckpointNativeRestore BeginCheckpointNativeRestore(HostCheckpoint checkpoint, byte slot)
        {
            RequireRecovery(activeCheckpointNativeRestore == null && Instance == this && recoveryRuntimeEnabled
                && sessionStarted && GameManager.HasInstance && checkpoint != null,
                "Checkpoint restore has no current session or is already active.");
            GameManager manager = GameManager.Instance;
            PlayerController player = manager.PrimaryPlayer;
            CheckpointPlayer saved;
            RequireRecovery(player != null && player.inventory != null && player.carriedConsumables != null
                && player.healthHaver != null && !manager.IsLoadingLevel
                && checkpoint.players.TryGetValue(slot, out saved),
                "Checkpoint restore has no complete native player.");
            saved = checkpoint.players[slot];
            ValidateHostCheckpointAssets(checkpoint);
            ValidateNpcCheckpointRestore(saved);
            RequireRecovery((byte)player.characterIdentity == saved.inventory.character,
                "Checkpoint restore has the wrong native character.");
            byte[] bytes = EncodeHostCheckpoint(checkpoint);
            CheckpointNativeRestore restore = new CheckpointNativeRestore {
                manager = manager, player = player, inventory = player.inventory, consumables = player.carriedConsumables,
                health = player.healthHaver, dungeon = manager.Dungeon, data = manager.Dungeon == null ? null : manager.Dungeon.data,
                descriptor = currentFloorDescriptor, loading = clientLoadingFloor, checkpoint = checkpoint, saved = saved,
                wire = wireSessionId, run = runId, participant = participantId, epoch = sessionEpoch, binding = localOriginBinding,
                floor = myFloor, hostFloor = hostFloorCounter, followedFloor = lastFollowedFloor, slot = slot, client = IsClient,
                host = IsClient ? ParticipantForSlot(0) : participantId, checkpointId = checkpoint.id,
                bytes = bytes, connection = manualPeer, started = true
            };
            if (restore.client)
            {
                RequireRecovery(peers.TryGetValue(manualPeer, out restore.transport) && restore.transport != null
                    && remotePlayers.TryGetValue(0, out restore.identity) && restore.identity != null,
                    "Checkpoint restore has no admitted host connection.");
                restore.transportParticipant = restore.transport.participantId;
                restore.transportBinding = restore.transport.originBinding;
                restore.transportGeneration = restore.transport.connectionGeneration;
                restore.identityBinding = restore.identity.originBinding;
                restore.identityGeneration = restore.identity.connectionGeneration;
            }
            RequireRecovery(CheckpointNativeRestoreMatches(restore, true), "Checkpoint restore inputs have retired.");
            List<PlayerController> retired = new List<PlayerController>();
            foreach (PlayerController owner in checkpointNativeRestores.Keys) if (owner == null) retired.Add(owner);
            foreach (PlayerController owner in retired) checkpointNativeRestores.Remove(owner);
            CheckpointNativeRestore previous;
            if (checkpointNativeRestores.TryGetValue(player, out previous))
            {
                RequireRecovery(previous.completed && !previous.failed
                    && (previous.checkpointId != restore.checkpointId || previous.epoch != restore.epoch
                        || previous.participant != restore.participant || previous.host != restore.host),
                    "Checkpoint restore already touched this native player; an uncertain attempt cannot replay.");
                checkpointNativeRestores.Remove(player);
            }
            RequireRecovery(checkpointNativeRestores.Count < CheckpointNativeRestoreCapacity,
                "Too many incomplete native checkpoint restores.");
            checkpointNativeRestores.Add(player, restore);
            checkpointHandoff.EnterRestore(restore);
            return restore;
        }

        private bool CheckpointNativeRestoreMatches(CheckpointNativeRestore restore, bool nativeContext)
        {
            if (restore == null || !restore.started || restore.failed || Instance != this || !recoveryRuntimeEnabled
                || !sessionStarted || !GameManager.HasInstance || IsClient != restore.client
                || !ReferenceEquals(GameManager.Instance, restore.manager) || restore.player == null
                || !ReferenceEquals(restore.manager.PrimaryPlayer, restore.player)
                || !ReferenceEquals(restore.player.inventory, restore.inventory)
                || !ReferenceEquals(restore.player.carriedConsumables, restore.consumables)
                || !ReferenceEquals(restore.player.healthHaver, restore.health)
                || !RecoveryIdentityMatches(restore.client, restore.slot, restore.wire, restore.run,
                    restore.participant, restore.epoch, restore.binding)
                || !ReferenceEquals(restore.client ? clientHostCheckpoint : continuingHostCheckpoint, restore.checkpoint)
                || (restore.client ? !clientHostResumeRequired || mySlot != restore.slot : !hostContinuationPending || restore.slot != 0))
                return false;
            CheckpointPlayer saved;
            if (!restore.checkpoint.players.TryGetValue(restore.slot, out saved) || !ReferenceEquals(saved, restore.saved)
                || restore.checkpoint.id == Guid.Empty || restore.checkpoint.id != restore.checkpointId
                || restore.checkpoint.ended || restore.checkpoint.epoch != restore.epoch
                || restore.checkpoint.host != restore.host || saved.identity != restore.participant || saved.slot != restore.slot
                || !RecoveryBytesSame(EncodeHostCheckpoint(restore.checkpoint), restore.bytes)) return false;
            if (nativeContext && (restore.manager.IsLoadingLevel || myFloor != restore.floor
                || hostFloorCounter != restore.hostFloor || lastFollowedFloor != restore.followedFloor
                || !ReferenceEquals(currentFloorDescriptor, restore.descriptor) || !ReferenceEquals(clientLoadingFloor, restore.loading)
                || !ReferenceEquals(restore.manager.Dungeon, restore.dungeon)
                || !ReferenceEquals(restore.manager.Dungeon == null ? null : restore.manager.Dungeon.data, restore.data)))
                return false;
            if (!restore.client) return true;
            Peer current;
            return manualPeer.Equals(restore.connection) && ParticipantForSlot(0) == restore.host
                && peers.TryGetValue(restore.connection, out current) && ReferenceEquals(current, restore.transport)
                && current != null && current.handle.Equals(restore.connection) && current.assignedSlot == 0
                && current.participantId == restore.transportParticipant && current.originBinding == restore.transportBinding
                && current.connectionGeneration == restore.transportGeneration
                && remotePlayers.TryGetValue(0, out current) && ReferenceEquals(current, restore.identity)
                && current != null && current.handle.Equals(restore.connection) && current.assignedSlot == 0
                && current.participantId == restore.host && current.originBinding == restore.identityBinding
                && current.connectionGeneration == restore.identityGeneration
                && RemoteIdentityAdmitted(0, restore.identityBinding, current);
        }

        private void RequireCheckpointNativeRestore(CheckpointNativeRestore restore, bool nativeContext)
        {
            RequireRecovery(ReferenceEquals(activeCheckpointNativeRestore, restore)
                && CheckpointNativeRestoreMatches(restore, nativeContext), "Checkpoint native restore owner or inputs retired.");
        }

        private string FailCheckpointNativeRestore(CheckpointNativeRestore restore, Exception error)
        {
            string failure = error.Message;
            try
            {
                if (restore != null && ReferenceEquals(activeCheckpointNativeRestore, restore)
                    && CheckpointNativeRestoreMatches(restore, !restore.floorLoadStarted))
                {
                    RetainMountedCrestBindings(restore.player);
                    RequireCheckpointNativeRestore(restore, !restore.floorLoadStarted);
                    restore.player.SetInputOverride(RecoveryInput);
                    RequireCheckpointNativeRestore(restore, !restore.floorLoadStarted);
                    ((HealthHaver)restore.health).PreventAllDamage = true;
                }
            }
            catch (Exception protectionError) { failure += "; recovery protection: " + protectionError.Message; }
            finally { if (restore != null) restore.failed = true; }
            return failure;
        }

        private void ReleaseCheckpointRecoveryProtection(CheckpointNativeRestore restore)
        {
            RequireCheckpointNativeRestore(restore, false);
            PlayerController player = restore.player;
            RequireRecovery(ReferenceEquals(recoveryProtectedPlayer, player), "Checkpoint recovery protection owner changed.");
            bool protect = recoverySavedPreventDamage || (localDowned && coopProtectedPlayer == player);
            if (!protect && DebugModeEnabled && DebugGodModeSelected)
            {
                protect = true;
                godModePlayers.Add(player);
            }
            player.ClearInputOverride(RecoveryInput);
            RequireCheckpointNativeRestore(restore, false);
            ((HealthHaver)restore.health).PreventAllDamage = protect;
            RequireCheckpointNativeRestore(restore, false);
            clientRecoveryProgress.ReleaseProtection();
        }

        private bool HostResumeRosterPending
        {
            get
            {
                if (IsClient || continuingHostCheckpoint == null) return false;
                foreach (Peer peer in participants.Values) if (peer.hostResumeRequired) return true;
                return false;
            }
        }

        private void InstallHostCheckpointHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(GameStatsManager), "Load"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("RecoverySaveSlotLoadedPostfix")));
            harmony.Patch(AccessTools.Method(typeof(GameStatsManager), "GetFlag", new Type[] { typeof(GungeonFlags) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("CheckpointGenerationFlagPrefix")));
            harmony.Patch(AccessTools.Method(typeof(GameStatsManager), "GetPlayerStatValue", new Type[] { typeof(TrackedStats) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("CheckpointGenerationStatPrefix")));
            LogBoth("Coherent floor checkpoint and host continuation hooks installed.");
        }

        public static bool CheckpointGenerationFlagPrefix(GungeonFlags __0, ref bool __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.checkpointGenerationContext == null) return true;
            __result = plugin.checkpointGenerationContext.flags.Contains(__0);
            return false;
        }

        public static bool CheckpointGenerationStatPrefix(TrackedStats __0, ref float __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.checkpointGenerationContext == null) return true;
            __result = plugin.checkpointGenerationContext.generationStats.GetStatValue(__0);
            return false;
        }

        // Once migrated, publish future epochs and checkpoints beside the untouched legacy file.
        private string HostCheckpointSlotPath(SaveManager.SaveSlot slot, bool preserveLegacy)
        {
            string path = RecoverySlotPath("host", slot);
            string current = path + ".hcp19";
            return preserveLegacy || File.Exists(current) ? current : path;
        }

        private void InitializeHostCheckpoint()
        {
            hostCheckpointPath = HostCheckpointSlotPath(SaveManager.CurrentSaveSlot, false);
            bufferedHostCheckpoint = null;
            try
            {
                bufferedHostCheckpoint = ReadVersionedRecoveryFile(hostCheckpointPath, 1, out bufferedHostCheckpointVersion);
                if (bufferedHostCheckpoint != null) TryLoadBufferedHostCheckpoint();
                else if (File.Exists(hostCheckpointPath))
                    SetHostCheckpointError("Host checkpoint is damaged or incompatible.");
                else if (File.Exists(Path.Combine(recoveryDirectory, "host-" + participantId.ToString("N") + ".bin")))
                    SetHostCheckpointError(MenuText(
                        "Legacy host continuation file has no save slot info and cannot be migrated automatically.",
                        "旧主机续局记录没有存档槽信息，无法判定归属，不会自动迁移。"));
            }
            catch (Exception error) { SetHostCheckpointError("Cannot read host checkpoint: " + error.Message); }
        }

        private void TryLoadBufferedHostCheckpoint()
        {
            if (bufferedHostCheckpoint == null || pickupWireMap == null) return;
            byte[] bytes = bufferedHostCheckpoint;
            bufferedHostCheckpoint = null;
            try
            {
                HostCheckpoint checkpoint = DecodeHostCheckpointBody(bytes, bufferedHostCheckpointVersion);
                if (checkpoint == null || checkpoint.host != participantId || checkpoint.layout == 0)
                    SetHostCheckpointError("Host checkpoint is damaged or incompatible.");
                else if (!checkpoint.ended) checkpointHandoff.OfferCheckpoint(checkpoint);
            }
            catch (Exception error) { SetHostCheckpointError("Cannot read host checkpoint: " + error.Message); }
        }

        private void SetHostCheckpointError(string message)
        {
            if (message != hostCheckpointError) LogBoth("Host checkpoint: " + message);
            checkpointHandoff.ReportError(message);
        }

        private HostCheckpoint AssembleHostCheckpoint(HostCheckpointBarrier barrier)
        {
            // Delayed Boss Rush clones can enter the barrier without an earlier floor broadcast.
            barrier.floor.difficultyRules = LockOrGetFloorDifficulty(barrier.floor.epoch, (uint)barrier.floor.generation);
            HostCheckpoint checkpoint = new HostCheckpoint {
                id = barrier.id, host = participantId, created = DateTime.UtcNow.Ticks,
                epoch = sessionEpoch, hostSeed = hostSeed, floor = barrier.floor,
                DifficultyRules = barrier.floor.difficultyRules,
                sharedKeys = ExportSharedKeyCheckpoint(),
                native = CaptureCheckpointNativeContext(), npcTransactions = CaptureHostNpcTrades()
            };
            RequireRecovery(checkpoint.sharedKeys != null, "Shared key ledger is not ready for capture.");
            checkpoint.incomeBranch = CurrentBranchId();
            checkpoint.incomeCommit = currencyState.incomeLedger.CommitSeq;
            checkpoint.incomeCumulative = currencyState.incomeLedger.TotalCommitted;
            checkpoint.lobbyRules = lobbyRules;
            foreach (KeyValuePair<int, CheckpointPlayer> pair in barrier.players)
            {
                checkpoint.players.Add(pair.Key, pair.Value);
                if (barrier.floor.generation > 1 && pair.Value.inventory.mastery > 0) teamMasteryThisRun = true;
                PlayerRunStats stats = CloneRunStats(GetRunStats(pair.Key));
                stats.character = pair.Value.inventory.character;
                checkpoint.stats.Add(pair.Key, stats);
                CoopLife source = GetCoopLife(pair.Key);
                checkpoint.lives.Add(pair.Key, new CoopLife {
                    identity = pair.Value.identity, deaths = source.deaths, revivedDeaths = source.revivedDeaths,
                    reviveFloor = source.reviveFloor, downed = source.downed
                });
            }
            checkpoint.native.teamMastery = teamMasteryThisRun;
            EncodeHostCheckpoint(checkpoint);
            return checkpoint;
        }

        private void EndHostCheckpoint()
        {
            if (!recoveryRuntimeEnabled || IsClient || availableHostCheckpoint == null) return;
            HostCheckpoint ended = DecodeHostCheckpoint(EncodeHostCheckpoint(availableHostCheckpoint));
            ended.ended = true;
            try
            {
                string path = HostCheckpointSlotPath(ended.players[0].nativeSaveSlot, availableHostCheckpoint.DifficultyMigratedFromLegacy);
                WriteRecoveryFile(path, 1, EncodeHostCheckpoint(ended));
                checkpointHandoff.EndCheckpoint();
            }
            catch (Exception error) { SetHostCheckpointError("Cannot close host checkpoint: " + error.Message); }
        }

        private static void ValidateHostCheckpointAssets(HostCheckpoint checkpoint)
        {
            if (!string.IsNullOrEmpty(checkpoint.floor.customFloorKey))
            {
                string localScene;
                RequireRecovery(CompatApi.TryResolveCustomFloorScene(checkpoint.floor.customFloorKey, out localScene),
                    "The checkpoint custom floor is not registered.");
                checkpoint.floor.scene = localScene;
            }
            RequireRecovery(FloorDestinationAvailable(checkpoint.floor, GameManager.Instance),
                "The checkpoint floor is unavailable.");
            foreach (CheckpointPlayer player in checkpoint.players.Values) ValidateRecoveryAssets(player.inventory);
        }

        private static uint NextHostContinuationEpoch(uint previous, uint clock)
        {
            uint next = unchecked((int)(clock - previous)) > 0 ? clock : unchecked(previous + 1u);
            return next == 0 ? 1u : next;
        }

        private string PersistHostContinuationEpoch(HostCheckpoint checkpoint, uint epoch)
        {
            // The decoded candidate is private. Publish no active state until disk has
            // committed its rebased epoch, so a second crash cannot reissue it.
            RebaseNpcCheckpoint(checkpoint, epoch);
            checkpoint.epoch = checkpoint.floor.epoch = epoch;
            string path = HostCheckpointSlotPath(checkpoint.players[0].nativeSaveSlot, checkpoint.DifficultyMigratedFromLegacy);
            WriteRecoveryFile(path, 1, EncodeHostCheckpoint(checkpoint));
            return path;
        }

        private bool BeginHostContinuation()
        {
            bool steamHost = SteamHasLobby && SteamIsHostSide();
            if (!recoveryRuntimeEnabled || availableHostCheckpoint == null || (listenFailed && !steamHost)) return false;
            try
            {
                ushort version;
                byte[] payload = ReadVersionedRecoveryFile(hostCheckpointPath, 1, out version);
                HostCheckpoint checkpoint = DecodeHostCheckpointBody(payload, version);
                RequireRecovery(checkpoint != null && !checkpoint.ended && checkpoint.host == participantId
                    && checkpoint.layout != 0, "No valid unfinished host checkpoint.");
                RequireRecovery(checkpoint.players[0].nativeSaveSlot == SaveManager.CurrentSaveSlot,
                    MenuText("This host continuation save belongs to a different save slot; switch back to its original slot.",
                        "这份主机续局记录不属于当前存档槽，请在原槽继续。"));
                ValidateHostCheckpointAssets(checkpoint);
                RequireRecovery(checkpoint.DifficultyRules.Equals(checkpoint.floor.difficultyRules),
                    "The checkpoint difficulty does not describe its destination.");
                uint epoch = NextHostContinuationEpoch(checkpoint.epoch, unchecked((uint)Environment.TickCount));
                hostCheckpointPath = PersistHostContinuationEpoch(checkpoint, epoch);
                ClearPeerState();
                ClearEnemies();
                ResetCombatSession();
                ResetFloorDescriptors();
                ReleaseClientCheckpoint();
                ResetClientHostContinuation();
                ClearManualPeer();
                if (steamHost)
                {
                    RequireRecovery(UseHybridHostTransport(), "Steam host transport is unavailable.");
                    string listenError = "";
                    RequireRecovery(BeginSteamHostListener(out listenError),
                        "Steam host listener failed: " + listenError);
                    if (SelectedSteamBackendKind() != SteamBackendKind.Sockets && steamTransport != null)
                        steamTransport.Authorize = IsSteamControlPeer;
                }
                sessionAuthority.InstallEpoch(epoch);
                sessionFloorFollow.AdoptHostSeed(checkpoint.hostSeed);
                EnsureWireSession();
                runIdentityHello.BindGameplayRun(this);
                ResetBlankBossCapForNewRun();
                if (checkpoint.sharedKeys == null)
                {
                    // Pre-405 saves had individual wallets. Use the host's once, never add a copy per seat.
                    SharedKeyLedger migrated = new SharedKeyLedger();
                    migrated.ResetForNewRun(runId, checkpoint.players[0].inventory.keys);
                    migrated.AdvanceFloor(checkpoint.floor.generation);
                    checkpoint.sharedKeys = migrated.ExportCheckpoint();
                }
                ImportSharedKeyCheckpoint(checkpoint.sharedKeys);
                ApplyContinuationRunDifficulty(checkpoint.DifficultyRules, checkpoint.DifficultyMigratedFromLegacy);
                if (checkpoint.DifficultyMigratedFromLegacy)
                    LogBoth(MenuText("Legacy checkpoint migrated to Normal; original kept. Saved players: ",
                        "旧版检查点已迁移为普通难度，原档已保留。存档参战人数：") + checkpoint.DifficultyRules.ActiveFloorPlayerCount);
                lobbyRuleSnapshot.ApplySnapshot(checkpoint.lobbyRules);
                EnsureHostDeathHooks();
                sessionAuthority.RestoreHost();
                OnCultistSessionJoinedInFoyer();
                sessionAuthority.RestoreHostFloors(checkpoint.floor.generation);
                sessionFloorFollow.RestoreCheckpointClocks();
                ResetHeartStorageSession();
                // C3/C-T7: the continuation rewinds the world to the checkpoint
                // vintage, so the income generation advances: grants older than
                // this generation are dead, and the checkpoint's own cumulative
                // ledger becomes the new watermark baseline.
                // The restored world is a rollback: income continues on a brand
                // new branch that carries the checkpoint's commit and cumulative
                // forward, so a commit minted before the rollback can never be
                // applied to the restored wallets.
                Guid continuationBranch = gameplayRunBranchIdentity.ReplaceForCheckpoint();
                AdoptIncomeContinuation(continuationBranch, checkpoint.incomeCommit, checkpoint.incomeCumulative);
                RestoreHostNpcTrades(checkpoint);
                checkpointHandoff.BeginContinuation(checkpoint);
                teamMasteryThisRun = checkpoint.native.teamMastery;
                foreach (KeyValuePair<int, CheckpointPlayer> pair in checkpoint.players)
                {
                    // Earlier saves have only personal counts. Recover guest awards for subsequent floors.
                    if (checkpoint.floor.generation > 1 && pair.Value.inventory.mastery > 0) teamMasteryThisRun = true;
                    // R12（计划 14.3.2）：恢复出来的统计记录带着**它自己的参与者身份**。checkpoint
                    // 里记录与玩家是分开编码的，所以只在记录确实没有身份时用玩家那一份补空洞——
                    // 回滚之后这些数字仍然归原来那个人，谁接着坐这张椅子都不会继承。
                    PlayerRunStats restored = CloneRunStats(checkpoint.stats[pair.Key]);
                    if (restored != null)
                    {
                        if (restored.participantId == Guid.Empty) restored.participantId = pair.Value.identity;
                        restored.slot = pair.Key;
                        restored.departed = false;
                        restored.retired = false;
                        if (restored.participantId != Guid.Empty)
                            participantHistory[restored.participantId] = CloneRunStats(restored);
                    }
                    runStats[pair.Key] = restored;
                    CoopLife life = checkpoint.lives[pair.Key];
                    coopLives[pair.Key] = new CoopLife {
                        identity = pair.Value.identity, deaths = life.deaths, revivedDeaths = life.revivedDeaths,
                        reviveFloor = life.reviveFloor, downed = life.downed,
                        phase = life.downed ? LifePhaseDowned : LifePhaseAlive
                    };
                    byte[] vitals = new byte[VitalsRecordSize];
                    WriteVitalsRecord(vitals, 0, pair.Key, pair.Value.vitals);
                    playerVitals[pair.Key] = ReadVitalsRecord(vitals, 0);
                    playerVitals[pair.Key].equipText = pair.Value.vitals.equipText;
                    RecordPersonalSlotEquipmentText(pair.Key, pair.Value.vitals.equipText);
                    if (pair.Key == 0) continue;
                    participants[pair.Value.identity] = new Peer {
                        participantId = pair.Value.identity, assignedSlot = pair.Key, lastRx = PeerTimeout,
                        charIdentity = pair.Value.inventory.character, hasIdentity = true,
                        recoveryRequired = true, hostResumeRequired = true
                    };
                }
                coopLifeReplication.BeginHostContinuation();
                localVitalsCheckpoint.BeginHostContinuation();
                combatProgress.BeginHostContinuation();
                connectionState.SetLinkWithError(LinkState.Listening, "");
                checkpointHandoff.ClearError();
                LogBoth("Host continuation opened: epoch=" + epoch + " checkpoint=" + checkpoint.id
                    + " destination=" + checkpoint.floor.scene + " players=" + checkpoint.players.Count);
                return true;
            }
            catch (Exception error)
            {
                SetHostCheckpointError("Cannot continue host run: " + error.Message);
                return false;
            }
        }

        // F.118/P5-29 (B) 的同型修正：与 EtgMultiplayerReconnect.SelectRecoveredCharacter() 同源。
        // 两边唯一的输入差异是"该用哪个角色"的来源 —— 客户端读 pendingClientJournal（重连/断线
        // 恢复），主机读 HostCheckpoint.players[slot]（检查点继续），所以这里不需要任何客户端日志。
        // 语义必须与那边一致：
        //   (1) 不再因为"玩家已经高亮了某个旗标"就收手：高亮的是别的角色时要把选择纠回检查点角色，
        //       否则 RestoreCheckpointPlayer 里的 ApplyRecoveryInventory 会在角色一致性断言上失败，
        //       整局恢复不了（F.118 的原始症状）。这个函数只等"旗标还没摆出来"，不等玩家动手；
        //   (2) 判据补 PrerequisitesFulfilled()，与大厅自己的可用列表（Foyer.SetUpCharacterCallbacks()
        //       会把本机没解锁的旗标 Destroy 掉）保持一致；
        //   (3) 旗标表为空 = 大厅还没把选人界面搭好，静默等下一帧，不误报"本机没有这个角色"。
        // 刻意与客户端不同的两点：
        //   (i) 不写错误。客户端在 saved == null 时写 SetRecoveryError（那是"这一局确实恢复不了"的
        //       终态），而主机侧的错误通道 hostCheckpointError 只要非空就会在 hostContinuationPending
        //       期间把界面顶成 "HOST CHECKPOINT RESTORE FAILED"；本函数在界面就绪前的帧里本来就会
        //       正常返回 false 重试，写进去就粘住了。真正选错时的可读信息由 ApplyRecoveryInventory
        //       的角色断言 + RestoreCheckpointPlayer 的 catch 给出（见那里的注释）。
        //   (ii) 没有"当前高亮 == 检查点角色就算完成"的早退。客户端每次 tick 都会重入，可以交回给
        //       大厅自己走；主机续局必须由本函数把选择**提交**掉 —— TickHostContinuation 只有
        //       PrimaryPlayer 生成才会继续，而 OnSelectedCharacter(0f, …) 会在本次调用里同步建出玩家，
        //       不能等玩家自己按确认。
        private bool SelectCheckpointCharacter(byte character)
        {
            if (Foyer.DoMainMenu || Foyer.Instance == null || GameManager.Instance.PrimaryPlayer != null) return false;
            // 旗标一面都没摆出来：既不该选人，也不该报"本机没有这个角色"（那是把"还没准备好"
            // 误判成"本机没有这个角色"），等下一帧再看。
            PrepareCultistFoyerFlagForRecovery(character);
            FoyerCharacterSelectFlag[] flags = UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>();
            if (flags.Length == 0) return false;
            FoyerCharacterSelectFlag saved = ResolveFoyerCharacterFlag(flags, character);
            if (saved == null)
            {
                if (character != (byte)PlayableCharacters.Gunslinger || IsClient || !hostContinuationPending
                    || continuingHostCheckpoint == null
                    || continuingHostCheckpoint.players[0].inventory.character != character) return false;
                GameObject selection = new GameObject("CheckpointGunslingerSelection");
                selection.SetActive(false);
                saved = selection.AddComponent<FoyerCharacterSelectFlag>();
                saved.CharacterPrefabPath = CharacterSelectController.GetCharacterPathFromIdentity((PlayableCharacters)character);
                selection.transform.position = flags[0].transform.position;
                StartRecoveryCharacterSelection(saved);
                UnityEngine.Object.Destroy(selection);
                return true;
            }
            FoyerCharacterSelectFlag selected = Foyer.Instance.CurrentSelectedCharacterFlag;
            // 大厅里已经高亮着别的角色（玩家手动点了别的，或者只是大厅的默认高亮）：纠回检查点角色，
            // 与主机权威保持一致。高亮相同也照样提交，理由见上面 (ii)。
            if (selected != null && selected != saved)
                LogBoth("Host continuation: 强制回到检查点角色 " + (PlayableCharacters)character);
            StartRecoveryCharacterSelection(saved);
            return true;
        }

        private void ApplyCheckpointNativeContext(CheckpointNativeContext context)
        {
            GameManager gm = GameManager.Instance;
            checkpointGenerationContext = context;
            gm.CurrentGameMode = (GameManager.GameMode)context.mode;
            gm.LastShortcutFloorLoaded = context.shortcut;
            gm.InjectedFlowPath = context.injectedFlow;
            gm.RunData = new RunData {
                SpawnAngryToadie = context.run.SpawnAngryToadie,
                AgdInjectionRunCounts = (int[])context.run.AgdInjectionRunCounts.Clone()
            };
            BaseShopController.LoadFromMidGameSave(context.shop);
            if (IsClient)
            {
                challengeTurboMirror = context.turbo;
                challengeTurboEpoch = sessionEpoch;
            }
            else
            {
                GameStatsManager.Instance.isTurboMode = context.turbo;
                GameStatsManager.Instance.rainbowRunToggled = context.rainbow;
            }
            // HCP 19/20: restore the run's mode, never the player's journal.
            ChallengeModeType mode = (ChallengeModeType)lockedRunDifficultyRules.ChallengeMode;
            if (ChallengeManager.ChallengeModeType != mode)
            {
                ChallengeManager.ChallengeModeType = mode;
                ChallengeManager root = ChallengeManager.Instance;
                if (root != null && mode != ChallengeModeType.None && root.ChallengeMode == mode)
                    MarkChallengeRootSkipAttemptIncrement(root);
            }
        }

        private void RestoreCheckpointPlayer(CheckpointPlayer saved)
        {
            CheckpointNativeRestore restore = activeCheckpointNativeRestore;
            RequireCheckpointNativeRestore(restore, true);
            RequireRecovery(ReferenceEquals(saved, restore.saved), "Checkpoint player changed during restore.");
            PlayerController player = restore.player;
            // 这里直接用 P5-29 (A) 之后的事务语义，不需要任何改动：ApplyRecoveryInventory 的
            // 第一处可能失败点就是角色一致性断言（`(byte)player.characterIdentity == inventory.character`，
            // 在摧毁任何装备之前），创建阶段整体失败时把已建好的克隆体收掉、玩家现有装备一件不动。
            // 因此本调用的前置依赖是"选进来的玩家必须是 checkpoint.players[slot] 的角色" ——
            // 由 SelectCheckpointCharacter 保证（见那里的注释）。
            ApplyRecoveryInventory(player, saved.inventory, saved.gunSoul);
            RestoreCrestRecovery(saved.crest, player);
            RestoreGunSoulRecoveryAppearance(player, saved.gunSoul);
            RestoreGunSoulPersonalSequence(saved.gunSoul == null ? 0u : saved.gunSoul.personalSequence);
            RequireCheckpointNativeRestore(restore, true);
            RestoreNpcCheckpoint(saved);
            RequireCheckpointNativeRestore(restore, true);
            RestoreCheckpointNativeStats(saved);
            RequireCheckpointNativeRestore(restore, true);
            byte[] vitals = new byte[VitalsRecordSize];
            WriteVitalsRecord(vitals, 0, saved.slot, saved.vitals);
            localVitalsCheckpoint.InstallCheckpointSnapshot(ReadVitalsRecord(vitals, 0));
            localVitals.equipText = saved.vitals.equipText;
            player.DeathsThisRun = saved.vitals.deaths;
            if (player.healthHaver.IsDead) ApplyLocalDowning(player, false);
            RequireCheckpointNativeRestore(restore, true);
        }

        private void TickHostContinuation()
        {
            if (activeCheckpointNativeRestore != null || !sessionStarted
                || !hostContinuationPending || continuingHostCheckpoint == null || IsClient) return;
            HostCheckpoint checkpoint = continuingHostCheckpoint;
            if (!GameManager.HasInstance) return;
            GameManager gm = GameManager.Instance;
            if (gm.PrimaryPlayer == null)
            {
                if (!hostSelectingCharacter)
                    checkpointHandoff.RecordCharacterSelection(SelectCheckpointCharacter(checkpoint.players[0].inventory.character));
                return;
            }
            ProtectForRecovery();
            CheckpointNativeRestore failedAttempt;
            if (checkpointNativeRestores.TryGetValue(gm.PrimaryPlayer, out failedAttempt) && failedAttempt.failed) return;
            if (!hostContinuationPrepared)
            {
                if (gm.IsLoadingLevel || !NativePlayerInputReady(gm.PrimaryPlayer)) return;
                CheckpointNativeRestore restore = null;
                try
                {
                    restore = BeginCheckpointNativeRestore(checkpoint, 0);
                    checkpointHandoff.HoldHostRestore(restore);
                    RestoreCheckpointPlayer(checkpoint.players[0]);
                    ApplyCheckpointNativeContext(checkpoint.native);
                    RestoreNpcShopPersonal(gm.PrimaryPlayer, checkpoint.players[0].shop);
                    RequireCheckpointNativeRestore(restore, true);
                    gm.SetNextLevelIndex(checkpoint.floor.nextIndex);
                    RequireCheckpointNativeRestore(restore, true);
                    restore.floorLoadStarted = true;
                    InvokeNativeFloorDestination(checkpoint.floor);
                    RequireCheckpointNativeRestore(restore, false);
                    restore.completed = true;
                    checkpointHandoff.MarkHostPrepared();
                }
                catch (Exception error)
                {
                    SetHostCheckpointError("Host inventory restore failed: " + FailCheckpointNativeRestore(restore, error));
                }
                finally { checkpointHandoff.LeaveRestore(); }
                return;
            }
            // Keep input protected while the floor loads. Only validate the complete saved image
            // when the native floor can actually be released, not on every loading frame.
            if (!NativeFloorReady(currentFloorDescriptor)) return;
            if (hostCheckpointNativeRestore == null || !hostCheckpointNativeRestore.completed
                || !CheckpointNativeRestoreMatches(hostCheckpointNativeRestore, false))
            {
                SetHostCheckpointError("Host checkpoint native restore receipt retired; gameplay remains locked.");
                return;
            }
            if (CheckpointLayoutHash() != checkpoint.layout)
            {
                SetHostCheckpointError("Restored layout differs from the checkpoint; gameplay remains locked.");
                return;
            }
            CheckpointNativeRestore completion = hostCheckpointNativeRestore;
            checkpointHandoff.EnterRestore(completion);
            try
            {
                ReleaseCheckpointRecoveryProtection(completion);
                RequireCheckpointNativeRestore(completion, false);
                checkpointGenerationContext = null;
                checkpointHandoff.CompleteContinuation();
                hostContinuationRestores++;
                checkpointNativeRestores.Remove(completion.player);
                checkpointHandoff.FinishHostRestore();
                LogBoth("Host continuation restored original inventory, statistics and layout at floor " + hostFloorCounter);
            }
            catch (Exception error)
            {
                SetHostCheckpointError("Host completion remains blocked: " + FailCheckpointNativeRestore(completion, error));
            }
            finally { checkpointHandoff.LeaveRestore(); }
        }

        private void TickHostRestoreTransfers()
        {
            if (IsClient || !hosting || continuingHostCheckpoint == null || currentFloorDescriptor == null) return;
            foreach (Peer peer in peers.Values)
            {
                if (!peer.hostResumeRequired || peer.lastRx >= PeerTimeout || peer.processIdentity == Guid.Empty) continue;
                if (peer.hostResumeSender == null)
                {
                    HostCheckpoint checkpoint = continuingHostCheckpoint;
                    if (checkpoint.restoreRaw == null)
                    {
                        checkpoint.restoreRaw = EncodeHostCheckpoint(checkpoint);
                        checkpoint.restoreDigest = CheckpointSender.PlaintextDigest(checkpoint.restoreRaw);
                    }
                    if (peer.checkpointDeflate && checkpoint.restorePreferred == null)
                        checkpoint.restorePreferred = CheckpointDeflate.TryCompress(checkpoint.restoreRaw, MaxRecoveryBytes) ?? checkpoint.restoreRaw;
                    peer.hostResumeSender = new CheckpointSender(checkpoint.restoreRaw,
                        peer.checkpointDeflate ? checkpoint.restorePreferred : checkpoint.restoreRaw, checkpoint.restoreDigest);
                }
                SendCheckpointChunks(peer.hostResumeSender, CheckpointRestore, (byte)peer.assignedSlot,
                    sessionEpoch, hostFloorCounter, continuingHostCheckpoint.id, participantId, peer.processIdentity, peer.handle);
            }
        }

        private static bool CheckpointDestinationMatches(FloorDescriptor saved, FloorDescriptor current)
        {
            if (string.IsNullOrEmpty(saved.customFloorKey))
                return string.IsNullOrEmpty(current.customFloorKey) && saved.scene == current.scene;
            string localScene;
            return saved.customFloorKey == current.customFloorKey
                && CompatApi.TryResolveCustomFloorScene(saved.customFloorKey, out localScene)
                && localScene == current.scene;
        }

        private void HandleHostRestoreChunk(byte[] packet)
        {
            if (!clientHostResumeRequired || currentFloorDescriptor == null
                || BitConverter.ToUInt32(packet, 8) != sessionEpoch || BitConverter.ToInt32(packet, 12) != myFloor
                || clientHostCheckpoint != null) return;
            Guid id = ReadParticipantId(packet, 16);
            if (clientHostTransfer != Guid.Empty && clientHostTransfer != id) return;
            clientHostTransfer = id;
            if (!ReceiveCheckpointChunk(ref clientHostReceiver, packet)) return;
            byte[] payload = clientHostReceiver.bytes;
            HostCheckpoint checkpoint = DecodeHostCheckpoint(payload);
            CheckpointPlayer player;
            if (checkpoint == null || checkpoint.id != id || checkpoint.host != ParticipantForSlot(0)
                || checkpoint.ended || checkpoint.epoch != sessionEpoch || checkpoint.floor.generation != myFloor
                || !CheckpointDestinationMatches(checkpoint.floor, currentFloorDescriptor)
                || checkpoint.floor.seed != currentFloorDescriptor.seed
                || !checkpoint.DifficultyRules.Equals(currentFloorDescriptor.difficultyRules)
                || checkpoint.floor.bossRushMode != currentFloorDescriptor.bossRushMode
                || checkpoint.floor.pastMode != currentFloorDescriptor.pastMode
                || checkpoint.floor.shortcutFloor != currentFloorDescriptor.shortcutFloor
                || checkpoint.floor.firstShortcutFloor != currentFloorDescriptor.firstShortcutFloor
                || checkpoint.floor.nextIndex != currentFloorDescriptor.nextIndex
                || (checkpoint.floor.scene == ResourcefulRatScene
                    && !RatSolutionMatches(checkpoint.floor.ratSolution, currentFloorDescriptor.ratSolution))
                || !checkpoint.players.TryGetValue(mySlot, out player) || player.identity != participantId
                || checkpoint.layout == 0)
            {
                SetRecoveryError("The host checkpoint does not match this participant or floor.");
                return;
            }
            if (player.nativeSaveSlot != SaveManager.CurrentSaveSlot)
            {
                SetRecoveryError(MenuText(
                    "The host's continuation save for your character belongs to save slot " + player.nativeSaveSlot
                        + "; switch back to that slot to rejoin.",
                    "主机保存的本人续局记录属于存档槽 " + player.nativeSaveSlot + "，请回原槽加入，不会自动换槽。"));
                return;
            }
            checkpoint.floor.scene = currentFloorDescriptor.scene;
            checkpointHandoff.AcceptClientCheckpoint(checkpoint);
            clientHostReceiver = null;
            LogBoth("Received authoritative host checkpoint: slot=" + mySlot + " bytes=" + payload.Length);
        }

        private bool PrepareHostContinuationForFloorLoad(bool nativeLoadFollows)
        {
            if (activeCheckpointNativeRestore != null) return false;
            if (!clientHostResumeRequired) return true;
            if (clientHostResumePrepared)
                return clientCheckpointNativeRestore != null && clientCheckpointNativeRestore.completed
                    && CheckpointNativeRestoreMatches(clientCheckpointNativeRestore, false);
            if (clientHostCheckpoint == null) return false;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            CheckpointNativeRestore failedAttempt;
            if (player != null && checkpointNativeRestores.TryGetValue(player, out failedAttempt) && failedAttempt.failed) return false;
            if (player == null || !NativePlayerInputReady(player)) return false;
            CheckpointNativeRestore restore = null;
            try
            {
                restore = BeginCheckpointNativeRestore(clientHostCheckpoint, mySlot);
                checkpointHandoff.HoldClientRestore(restore);
                RestoreCheckpointPlayer(clientHostCheckpoint.players[mySlot]);
                ApplyCheckpointNativeContext(clientHostCheckpoint.native);
                RestoreNpcShopPersonal(player, clientHostCheckpoint.players[mySlot].shop);
                GameManager.IsCoopPast = (clientHostCheckpoint.floor.pastMode & 1) != 0;
                GameManager.IsGunslingerPast = (clientHostCheckpoint.floor.pastMode & 2) != 0;
                RequireCheckpointNativeRestore(restore, true);
                if (!nativeLoadFollows)
                {
                    ApplyResumeFloorEntryEffects(player);
                    if (clientHostCheckpoint.players[mySlot].shop != null) RestoreNpcShopCheckpointFloor();
                }
                RequireCheckpointNativeRestore(restore, true);
                PrepareCoopFloorLoad(myFloor);
                RequireCheckpointNativeRestore(restore, true);
                restore.completed = true;
                WalletApplication wallet = LocalWallet();
                wallet.Reset(participantId, clientHostCheckpoint.incomeBranch);
                wallet.AdoptBaseline(clientHostCheckpoint.incomeCommit, clientHostCheckpoint.incomeCumulative,
                    baselineIdFrom(wallet.BranchId, clientHostCheckpoint.incomeCommit, clientHostCheckpoint.incomeCumulative));
                currencyState.incomeBaselinePersistence.AdoptLocalIdentity(wallet);
                currencyState.InstallIncome();
                currencyState.SetWalletRestored(true);
                clientHostResumePrepared = true;
                clientHostResumeRestores++;
                LogBoth(nativeLoadFollows
                    ? "Host checkpoint inventory prepared before native loading; later local journal discarded."
                    : "Host checkpoint inventory prepared on the floor this client already stands on; later local journal discarded.");
                return true;
            }
            catch (Exception error)
            {
                SetRecoveryError("Host checkpoint player restore failed: " + FailCheckpointNativeRestore(restore, error));
                return false;
            }
            finally { checkpointHandoff.LeaveRestore(); }
        }

        // R12-U05：检查点里的每名玩家记录是**登梯那一刻**的状态（屏障在换层前就抓拍：实测
        // 记录里 blanks 与当前弹匣都还是入场前的值）。其它三条路（主机续局、重开客户端）
        // 之后都会真的加载楼层，原生 `PlayerController.BraveOnLevelWasLoaded`
        // （decompiled/PlayerController.cs:8646）会补上入场效果；只有"这台客户端本来就站在这一层"
        // 的续局不加载楼层，没人补——队伍里就只剩幸存者停在登梯那一刻
        // （`r12-20260919-020326-335`：B blanks 1 而队里是 2、当前枪弹匣 1 而入场后是 8，
        // D 当前枪弹匣 2 而入场后是 6）。原生入场在这里做的两件**状态**事必须照做：
        // `Blanks = max(Blanks, 本层下限)` 与 `CurrentGun.ForceImmediateReload()`。
        private void ApplyResumeFloorEntryEffects(PlayerController player)
        {
            if (player == null || player.stats == null) return;
            // A surviving client may skip native loading. Mirror only the verified host
            // balance; never import the host ledger or roll back a newer live snapshot.
            SharedKeyCheckpoint keys = clientHostCheckpoint.sharedKeys;
            if (keys != null && (sharedKeyRun == Guid.Empty || sharedKeyRun == keys.RunId))
                ApplySharedKeyMirror(keys.SharedKeyCount, keys.Version);
            GameManager gm = GameManager.Instance;
            int minimum = (gm != null && gm.CurrentGameType != GameManager.GameType.SINGLE_PLAYER
                ? player.stats.NumBlanksPerFloorCoop : player.stats.NumBlanksPerFloor)
                + Mathf.FloorToInt(player.stats.GetStatValue(PlayerStats.StatType.AdditionalBlanksPerFloor));
            int blanks = player.Blanks;
            player.Blanks = Mathf.Max(player.Blanks, minimum);
            Gun gun = player.CurrentGun;
            int clip = gun == null ? -1 : gun.ClipShotsRemaining;
            if (gun != null) gun.ForceImmediateReload();
            LogBoth("Resume floor entry effects without a native reload: blanks " + blanks + "->" + player.Blanks
                + " minimum=" + minimum + " currentGun=" + (gun == null ? "none" : gun.PickupObjectId.ToString())
                + " clip " + clip + "->" + (gun == null ? -1 : gun.ClipShotsRemaining));
        }

        private void TickClientHostContinuation(float dt)
        {
            if (clientRecoveryCompletionActive || activeCheckpointNativeRestore != null) return;
            if (!IsClient || !clientHostResumeRequired || !sessionStarted || mySlot == 0) return;
            ProtectForRecovery();
            if (clientHostCheckpoint == null)
            {
                // 只在"还等着检查点"时按低频率点名，不给正常恢复加噪声：这一段是幸存客户端
                // 在主机续局后最容易卡住的地方，卡在哪一条条件上必须能从日志直接读出来。
                clientHostResumeDiagTimer -= dt;
                if (clientHostResumeDiagTimer <= 0f)
                {
                    clientHostResumeDiagTimer = 2f;
                    LogBoth("HOST-RESUME-DIAG waiting-for-checkpoint"
                        + " required=" + clientHostResumeRequired + " prepared=" + clientHostResumePrepared
                        + " applied=" + clientHostResumeApplied + " epoch=" + sessionEpoch
                        + " myFloor=" + myFloor + " lastFollowed=" + lastFollowedFloor
                        + " loading=" + (clientLoadingFloor != null)
                        + " transferGap=" + (clientHostTransfer == Guid.Empty));
                }
                return;
            }
            if (GameManager.HasInstance && GameManager.Instance.PrimaryPlayer == null && !clientHostSelectingCharacter)
                clientHostSelectingCharacter = SelectCheckpointCharacter(clientHostCheckpoint.players[mySlot].inventory.character);
            if (!clientHostResumePrepared || clientLoadingFloor != null || lastFollowedFloor != myFloor
                || !NativeFloorReady(currentFloorDescriptor))
            {
                clientHostResumeDiagTimer -= dt;
                if (clientHostResumeDiagTimer <= 0f)
                {
                    clientHostResumeDiagTimer = 2f;
                    LogBoth("HOST-RESUME-DIAG waiting-for-floor prepared=" + clientHostResumePrepared
                        + " loading=" + (clientLoadingFloor != null)
                        + " lastFollowed=" + lastFollowedFloor + " myFloor=" + myFloor
                        + " floorReady=" + NativeFloorReady(currentFloorDescriptor)
                        + " descriptor=" + (currentFloorDescriptor == null ? "none"
                            : currentFloorDescriptor.generation + "/" + currentFloorDescriptor.scene)
                        + " [" + NativeFloorReadyBreakdown(clientLoadingFloor != null
                            ? clientLoadingFloor : currentFloorDescriptor) + "]");
                }
                return;
            }
            if (CheckpointLayoutHash() != clientHostCheckpoint.layout)
            {
                SetRecoveryError("The restored floor layout does not match the host checkpoint.");
                return;
            }
            checkpointGenerationContext = null;
            if (!clientHostResumeApplied) ResetRatMazeRecoveryBaseline();
            clientHostResumeApplied = true;
            if (!ApplyRatMazeBaseline()) return;
            CoopLife life;
            if (!coopLives.TryGetValue(mySlot, out life) || life.identity != participantId)
            {
                clientHostResumeDiagTimer -= dt;
                if (clientHostResumeDiagTimer <= 0f)
                {
                    clientHostResumeDiagTimer = 2f;
                    LogBoth("HOST-RESUME-DIAG waiting-for-own-coop-life have=" + (life != null)
                        + " identityMatch=" + (life != null && life.identity == participantId)
                        + " slot=" + mySlot);
                }
                return;
            }
            if (clientRecoveryProgress.TakeHandshakeRetry(dt)) SendClientRecoveryHandshake();
        }

        private void ResetClientHostContinuation()
        {
            clientRecoveryGate.InvalidateHandshake();
            clientHostResumePrepared = clientHostResumeApplied = clientHostSelectingCharacter = false;
            coopRecoveryInteraction.ClearHostResumeRequirement();
            checkpointHandoff.DiscardClientCheckpoint();
            clientHostReceiver = null; clientHostTransfer = Guid.Empty;
            checkpointHandoff.ForgetClientCompletion();
            checkpointGenerationContext = null;
        }

        private void TickHostCheckpoints(float dt)
        {
            if (!recoveryRuntimeEnabled) return;
            HostCheckpointBarrier startingBarrier = hostCheckpointBarrier;
            TickCheckpointBarrier();
            // Normal completion enters BeginHostFloor synchronously and promotes the candidate.
            if (startingBarrier != null && hostCheckpointBarrier == null && hasPendingFloorDifficulty
                && pendingFloorDiffEpoch == startingBarrier.floor.epoch
                && pendingFloorDiffGen == (uint)startingBarrier.floor.generation)
                ClearPendingFloorDifficulty();
            TickHostContinuation();
            TickHostRestoreTransfers();
            TickClientHostContinuation(dt);
            if (IsClient || !hosting || !sessionStarted) return;
            if (settlementFinalized)
            {
                checkpointHandoff.DiscardPending();
                if (availableHostCheckpoint != null && availableHostCheckpoint.epoch == sessionEpoch) EndHostCheckpoint();
                return;
            }
            if (pendingHostCheckpoint == null || pendingHostCheckpoint.epoch != sessionEpoch
                || currentFloorDescriptor == null || pendingHostCheckpoint.floor.generation != hostFloorCounter
                || !CheckpointLayoutReady(currentFloorDescriptor) || Time.unscaledTime < hostCheckpointRetry) return;
            try
            {
                checkpointHandoff.CaptureLayout();
                string path = HostCheckpointSlotPath(pendingHostCheckpoint.players[0].nativeSaveSlot,
                    bufferedHostCheckpointVersion != 0 && bufferedHostCheckpointVersion < HostCheckpointFormatVersion);
                WriteRecoveryFile(path, 1, EncodeHostCheckpoint(pendingHostCheckpoint));
                hostCheckpointPath = path;
                checkpointHandoff.PublishPending();
                hostCheckpointWrites++;
                checkpointHandoff.ReportPublication();
                LogBoth("Complete host checkpoint published: floor=" + hostFloorCounter
                    + " players=" + availableHostCheckpoint.players.Count + " layout=" + availableHostCheckpoint.layout);
            }
            catch (Exception error)
            {
                checkpointHandoff.SchedulePublishRetry();
                SetHostCheckpointError("Cannot publish host checkpoint: " + error.Message);
            }
        }

        private static bool CheckpointLayoutReady(FloorDescriptor floor)
        {
            if (!GameManager.HasInstance) return false;
            GameManager gm = GameManager.Instance;
            GameLevelDefinition definition = gm.GetLastLoadedLevelDefinition();
            return floor != null && !gm.IsFoyer && !gm.IsLoadingLevel && !Dungeonator.Dungeon.IsGenerating
                && gm.Dungeon != null && gm.Dungeon.data != null && gm.PrimaryPlayer != null
                && definition != null && definition.dungeonSceneName == floor.scene;
        }

        private Peer FindAbsentHostSeat(int slot)
        {
            if (!hosting || IsClient || !sessionStarted || slot < 1 || slot > MaxPeers) return null;
            foreach (Peer connected in peers.Values)
                if (connected.assignedSlot == slot) return null;
            foreach (Peer seat in participants.Values)
                if (seat.assignedSlot == slot && seat.hostResumeRequired && seat.participantId != Guid.Empty && seat.participantId != participantId)
                    return seat;
            return null;
        }

        private bool ReleaseAbsentHostSeat(int slot)
        {
            Peer seat = FindAbsentHostSeat(slot);
            if (seat == null) return false;
            ReleaseDepartedSeat(seat, "host-release-missing");
            if (reconnectWait.Slot == slot) reconnectWait.Clear(this);
            else rosterAnnouncements.AdvanceMembershipRevision();
            BroadcastRoster();
            return true;
        }

        private void DrawDepartedSeatReleaseControls()
        {
            for (int slot = 1; slot <= MaxPeers; slot++)
                if (FindAbsentHostSeat(slot) != null && GUILayout.Button(MenuText(
                    "Release absent teammate (seat ", "释放缺席队员（席位 ") + slot + MenuText(")", "）"), GUILayout.Height(26)))
                {
                    ReleaseAbsentHostSeat(slot);
                    return;
                }
        }

        private void DrawHostCheckpointNotice()
        {
            if (!recoveryRuntimeEnabled || Foyer.DoMainMenu) return;
            string text = null;
            if (hostContinuationPending && !string.IsNullOrEmpty(hostCheckpointError))
                text = MenuText("HOST CHECKPOINT RESTORE FAILED", "\u4e3b\u673a\u68c0\u67e5\u70b9\u6062\u590d\u5931\u8d25");
            else if (hostContinuationPending && continuingHostCheckpoint != null && continuingHostCheckpoint.DifficultyMigratedFromLegacy)
                text = MenuText("Legacy save: Normal difficulty, original kept", "旧档按普通难度恢复，原档已保留");
            else if (hostContinuationPending)
                text = MenuText("RESTORING HOST CHECKPOINT", "\u6b63\u5728\u6062\u590d\u4e3b\u673a\u68c0\u67e5\u70b9");
            else if (HostResumeRosterPending)
                text = MenuText("Waiting for teammates; release absent seats in the co-op panel",
                    "等待队友恢复；可在联机面板释放缺席席位");
            else if (hostCheckpointBarrier != null || clientCheckpointBarrier != null)
                text = MenuText("SAVING PARTY CHECKPOINT", "\u6b63\u5728\u4fdd\u5b58\u5168\u961f\u68c0\u67e5\u70b9");
            else if (!IsClient && Time.unscaledTime < hostCheckpointNoticeUntil)
                text = !string.IsNullOrEmpty(hostCheckpointError)
                    ? MenuText("CHECKPOINT NOT UPDATED; PREVIOUS SAVE KEPT",
                        "\u672c\u6b21\u68c0\u67e5\u70b9\u672a\u66f4\u65b0,\u5df2\u4fdd\u7559\u4e0a\u4e00\u4efd\u5b58\u6863")
                    : MenuText("PARTY CHECKPOINT SAVED", "\u5168\u961f\u68c0\u67e5\u70b9\u5df2\u4fdd\u5b58");
            if (text == null) return;
            // P5-27：与重连横幅同系数缩放，保持分层：重连 top=32×s 高 62×s（底 94×s），
            // 本条 top=100×s 高 44×s，间隙恒为 6×s，任何分辨率下都不会压在一起。
            float scale = HudScale();
            float width = Mathf.Min(520f * scale, Screen.width - 32f * scale);
            // 它与重连横幅分层显示（低 68px）。
            float top = 100f * scale;
            UiSkin.DrawBanner(UiSkin.BannerRect(Screen.width * 0.5f, top, width, 44f * scale), text,
                Mathf.Max(14, Mathf.RoundToInt(14f * scale)));
        }

        // 传输实例：与 lobby 一样按需安装（Steam 不可用时不创建，也不注册任何东西）。
        private readonly SteamBackendTransportSlotsCore steamBackendTransportSlots = new SteamBackendTransportSlotsCore();
        private SteamP2PTransport steamTransport { get { return steamBackendTransportSlots.Legacy; } }
        // 计划 5.3：Sockets 后端的传输实例。它与 Legacy 实例**不同时存在**：装哪个由
        // `SelectedSteamBackendKind()` 决定，且只有在 bridge 与 context 都就绪后才建得出来。
        private SteamSocketsTransport steamSocketsTransport { get { return steamBackendTransportSlots.Sockets; } }

        // 计划 5.3/6.1 第 4 步：传输工厂。Sockets 分支只使用已经装好的 bridge/context，
        // 不假装 Listening/Connected，也不在失败时退回 Legacy（计划 4.2）。
        private void InstallSteamTransport()
        {
            if (SelectedSteamBackendKind() == SteamBackendKind.Sockets)
            {
                if (steamSocketsTransport != null) return;
                if (!SteamSocketsBackendReady)
                {
                    LogBoth("Steam sockets transport not installed: the bridge backend is not ready ("
                        + (steamSocketsFailure.Length == 0 ? "not attempted" : steamSocketsFailure) + ").");
                    return;
                }
                // R09（细则 §10.3）：adapter 的 clock 必须与 `ProfileSeconds` 用的是同一口钟
                // （`profileClock` 是 Stopwatch），否则 SDK 时间戳换算出的 `receivedAt`
                // 与 profiler 的 receivedAt→appliedAt 落在两个时间轴上，延迟统计整体偏移。
                steamBackendTransportSlots.InstallSockets(steamSocketsNative.Exports,
                    steamSocketsContextToken, delegate { return profileClock.Elapsed.TotalSeconds; });
                LogBoth("Steam sockets transport installed: backend=" + TransportName(TransportKind.Steam)
                    + " capability=" + ActiveSteamTransportCapability
                    + " limit=" + steamSocketsTransport.MaxDatagramBytes + "B"
                    + " lanes=" + EtgMultiplayerTransportPolicy.LaneCount
                    + " context=" + steamSocketsContextToken);
                return;
            }
            if (steamTransport != null) return;
            steamBackendTransportSlots.InstallLegacy();
            // 后端与能力串都要写进日志：迁移期两种后端同时在世，room metadata 的 `t=` 与实际
            // 收发实现必须是同一处取值，日志里对不上就能立刻看出来（计划 11.1）。
            LogBoth("Steam P2P transport installed: backend=" + TransportName(TransportKind.Steam)
                + " capability=" + ActiveSteamTransportCapability
                + " limit=" + SteamTransportPolicy.StartDatagramBytes
                + "B mode=per-policy"
                + " channels=" + SteamTransportPolicy.ChannelCount);
        }

        // 计划 5.3：当前后端对应的传输实例。**只有一处映射**，UDP/Steam 的切换点
        // （`UseSteamTransport`）与诊断都取它，避免"日志说 sockets、实际发的是 p2p"。
        private ITransport SelectedSteamTransportInstance()
        {
            if (SelectedSteamBackendKind() == SteamBackendKind.Sockets) return steamSocketsTransport;
            return steamTransport;
        }

        // 计划 6.5：身份查询必须是 transport-neutral 的。Sockets 与 Legacy 各自维护自己的
        // 句柄→身份表，上层继续直接读 `steamTransport` 字段会让 Sockets 后端整条链路因为
        // 一个 null 字段而静默失效（"日志说 sockets、实际谁也没认出来"）。
        private string SteamIdOfPeer(PeerHandle handle)
        {
            if (!UsesSteamTransport || !handle.IsValid) return "";
            if (SelectedSteamBackendKind() == SteamBackendKind.Sockets)
            {
                if (steamSocketsTransport == null) return "";
                ulong steamId;
                return steamSocketsTransport.TryGetSteamId(handle, out steamId) && steamId != 0UL
                    ? steamId.ToString(System.Globalization.CultureInfo.InvariantCulture) : "";
            }
            return steamTransport == null ? "" : steamTransport.SteamIdOf(handle);
        }

        // 计划 6.5/7.4：忘记一个 peer 身份（离场、被移除、lobby 清理）。两个后端各自的簿记都要
        // 照顾到，否则重连时旧 id 会把人认成"上一次已经失败过的 peer"。
        private void ForgetSteamPeerRecord(string steamId)
        {
            if (string.IsNullOrEmpty(steamId)) return;
            if (steamSocketsTransport != null)
            {
                ulong id;
                if (ulong.TryParse(steamId, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out id))
                {
                    PeerHandle peer;
                    if (steamSocketsTransport.HasLivePeerForSteamId(id, out peer))
                        steamSocketsTransport.Close(peer, DisconnectReason.LocalClose);
                }
            }
            if (steamTransport != null) steamTransport.ForgetPeer(steamId);
        }
    }
}
