using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Reflection;
using BepInEx;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct ReconnectBits
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public uint vuint;
            [System.Runtime.InteropServices.FieldOffset(0)] public int vint;
            [System.Runtime.InteropServices.FieldOffset(0)] public byte b0;
            [System.Runtime.InteropServices.FieldOffset(1)] public byte b1;
            [System.Runtime.InteropServices.FieldOffset(2)] public byte b2;
            [System.Runtime.InteropServices.FieldOffset(3)] public byte b3;

            public void Copy4(byte[] buffer, int offset)
            {
                buffer[offset] = b0;
                buffer[offset + 1] = b1;
                buffer[offset + 2] = b2;
                buffer[offset + 3] = b3;
            }
        }

        private static void ReconnectWrite(byte[] buffer, int offset, uint value)
        {
            ReconnectBits bits = new ReconnectBits();
            bits.vuint = value;
            bits.Copy4(buffer, offset);
        }

        private static void ReconnectWrite(byte[] buffer, int offset, int value)
        {
            ReconnectBits bits = new ReconnectBits();
            bits.vint = value;
            bits.Copy4(buffer, offset);
        }

        private const byte MsgRecoveryHandshake = 0x0D;
        // 124 字节的定长包：头 32 + 命中序号 32、投掷序号 36、vitals 核心记录 40..95、
        // 救援序号 96、子弹序号 100、外观序号 104。**vitals 区只放核心 56 字节**
        // （见 `VitalsCoreSize` 的注释：协议 64 把完整记录加长到 104 字节时，
        // 这里没有跟着长大，主机回包直接抛 `IndexOutOfRangeException`）。
        // Protocol 131 appends a per-attempt nonce after the three tail counters.
        private const int RecoveryHandshakeNonceOffset = 108;
        private const int RecoveryHandshakeSize = RecoveryHandshakeNonceOffset + 16;
        private const string RecoveryInput = "etgm-reconnect";
        private Guid connectionProcessId = Guid.NewGuid();

        private void RotateConnectionProcessId(string reason)
        {
            connectionProcessId = Guid.NewGuid();
            LogBoth("Rotated connectionProcessId (" + reason + "): " + connectionProcessId.ToString("N"));
        }

        public static void LoadMainMenuPostfix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && !plugin.hosting && !plugin.IsClient && !plugin.sessionStarted)
                plugin.RotateConnectionProcessId("load-main-menu");
        }
        private bool recoveryRuntimeEnabled = true;
        private string recoveryDirectory, clientRecoveryPath, recoveryError = "";
        private SaveManager.SaveSlot? recoverySaveSlot;
        private ClientRecoveryJournal availableClientJournal;
        private byte[] lastClientJournalBytes, bufferedClientJournal;
        private Foyer recoveryFlagSearchFoyer;
        private ClientRecoveryJournal recoveryFlagSearchJournal;
        private float recoveryFlagSearchAt;
        private bool clientRecoveryInventoryPrepared;
        private ClientInventoryPreparation clientInventoryPreparation, clientInventoryPreparationInFlight;
        private uint clientGunSoulRecoverySequence;
        private bool clientRecoveryDirty;
        private bool clientRecoveryReloadRequired;
        private readonly Dictionary<string, byte[]> failedClientRecoveryWrites = new Dictionary<string, byte[]>();
        private sealed class ReconnectTailState
        {
            internal RecoveryFileWriter.Write clientRecoveryWrite;
            internal ClientRecoveryJournal writingClientJournal;
            internal byte[] writingClientJournalBytes;
            internal string recoveryHandshakeRejectReason = "";
            internal float recoveryHandshakeRejectTimer;
            // F4: escrow entries removed by the quarantine sweep.
            internal long recoveryInvalidEscrow;
            internal long recoveryCeaseSkipped, recoveryCeaseFailures;
        }
        private readonly ReconnectTailState reconnectTailState = new ReconnectTailState();
        private long clientRecoveryWrites, clientRecoveryRestores;
        private PeerHandle pendingRecoveryHandshakePeer;

        private sealed class ClientRecoveryHandshake
        {
            public Guid nonce, wire, run, participant, host, transportParticipant, transfer, checkpointId;
            public uint epoch, binding, transportBinding, transportGeneration, identityBinding, identityGeneration;
            public uint checkpointEpoch, checkpointLayout;
            public byte slot;
            public int floor;
            public bool hostResume;
            public PeerHandle connection;
            public Peer transport, identity;
            public GameManager manager;
            public PlayerController player;
            public object inventory, consumables, health, dungeon, data, descriptor;
            public ClientRecoveryJournal journal;
            public HostCheckpoint checkpoint;
        }

        private bool RecoveryHandshakeOwnerReady()
        {
            if (Instance != this || !recoveryRuntimeEnabled || !IsClient || !sessionStarted
                || clientJournalRestoreActive || mySlot == 0 || wireSessionId == Guid.Empty
                || participantId == Guid.Empty || localOriginBinding == 0
                || sessionEpoch == 0 || !GameManager.HasInstance || currentFloorDescriptor == null
                || clientLoadingFloor != null || lastFollowedFloor != myFloor) return false;
            GameManager manager = GameManager.Instance;
            PlayerController player = manager.PrimaryPlayer;
            if (manager.IsFoyer || manager.IsLoadingLevel || manager.Dungeon == null
                || manager.Dungeon.data == null || player == null || player.inventory == null
                || player.carriedConsumables == null || player.healthHaver == null) return false;
            CoopLife life;
            if (!coopLives.TryGetValue(mySlot, out life) || life == null || life.identity != participantId)
                return false;
            return clientHostResumeRequired
                ? !clientRecoveryRequired && clientHostResumeApplied && clientHostResumePrepared
                    && clientHostCheckpoint != null && clientHostCheckpoint.id != Guid.Empty
                : clientRecoveryRequired && clientRecoveryApplied && pendingClientJournal != null
                    && ClientJournalRestoreCommitted(pendingClientJournal);
        }

        private bool ClientRecoveryHandshakeCurrent(ClientRecoveryHandshake pending)
        {
            if (pending == null || !RecoveryHandshakeOwnerReady()
                || !ReferenceEquals(GameManager.Instance, pending.manager) || pending.player == null
                || !ReferenceEquals(GameManager.Instance.PrimaryPlayer, pending.player)
                || !ReferenceEquals(pending.player.inventory, pending.inventory)
                || !ReferenceEquals(pending.player.carriedConsumables, pending.consumables)
                || !ReferenceEquals(pending.player.healthHaver, pending.health)
                || !ReferenceEquals(GameManager.Instance.Dungeon, pending.dungeon)
                || !ReferenceEquals(GameManager.Instance.Dungeon.data, pending.data)
                || !ReferenceEquals(currentFloorDescriptor, pending.descriptor)
                || wireSessionId != pending.wire || runId != pending.run || participantId != pending.participant
                || sessionEpoch != pending.epoch || localOriginBinding != pending.binding
                || mySlot != pending.slot || myFloor != pending.floor || ParticipantForSlot(0) != pending.host
                || !manualPeer.Equals(pending.connection) || clientHostResumeRequired != pending.hostResume
                || !ReferenceEquals(pendingClientJournal, pending.journal)
                || !ReferenceEquals(clientHostCheckpoint, pending.checkpoint)
                || clientHostTransfer != pending.transfer) return false;
            if (pending.checkpoint != null && (pending.checkpoint.id != pending.checkpointId
                || pending.checkpoint.epoch != pending.checkpointEpoch
                || pending.checkpoint.layout != pending.checkpointLayout)) return false;
            Peer current;
            return peers.TryGetValue(pending.connection, out current) && ReferenceEquals(current, pending.transport)
                && current != null && current.handle.Equals(pending.connection) && current.assignedSlot == 0
                && !current.transportRecoveryPending && current.connectionGeneration == pending.transportGeneration
                && current.originBinding == pending.transportBinding && current.participantId == pending.transportParticipant
                && remotePlayers.TryGetValue(0, out current) && ReferenceEquals(current, pending.identity)
                && current != null && current.handle.Equals(pending.connection) && current.assignedSlot == 0
                && current.connectionGeneration == pending.identityGeneration
                && current.originBinding == pending.identityBinding && current.participantId == pending.host
                && RemoteIdentityAdmitted(0, pending.identityBinding, current);
        }

        private void SendClientRecoveryHandshake()
        {
            if (clientRecoveryCompletionActive) return;
            if (!RecoveryHandshakeOwnerReady())
            {
                clientRecoveryGate.InvalidateHandshake();
                return;
            }
            if (!ClientRecoveryHandshakeCurrent(clientRecoveryHandshake))
            {
                clientRecoveryGate.InvalidateHandshake();
                Peer transport, identity;
                if (!peers.TryGetValue(manualPeer, out transport) || transport == null
                    || !remotePlayers.TryGetValue(0, out identity) || identity == null) return;
                GameManager manager = GameManager.Instance;
                PlayerController player = manager.PrimaryPlayer;
                ClientRecoveryHandshake pending = new ClientRecoveryHandshake {
                    nonce = Guid.NewGuid(), wire = wireSessionId, run = runId, participant = participantId,
                    host = ParticipantForSlot(0), epoch = sessionEpoch, binding = localOriginBinding,
                    slot = mySlot, floor = myFloor, connection = manualPeer, transport = transport, identity = identity,
                    transportParticipant = transport.participantId, transportBinding = transport.originBinding,
                    transportGeneration = transport.connectionGeneration, identityBinding = identity.originBinding,
                    identityGeneration = identity.connectionGeneration, manager = manager, player = player,
                    inventory = player.inventory, consumables = player.carriedConsumables, health = player.healthHaver,
                    dungeon = manager.Dungeon, data = manager.Dungeon.data, descriptor = currentFloorDescriptor,
                    hostResume = clientHostResumeRequired, journal = pendingClientJournal,
                    checkpoint = clientHostCheckpoint, transfer = clientHostTransfer,
                    checkpointId = clientHostCheckpoint == null ? Guid.Empty : clientHostCheckpoint.id,
                    checkpointEpoch = clientHostCheckpoint == null ? 0u : clientHostCheckpoint.epoch,
                    checkpointLayout = clientHostCheckpoint == null ? 0u : clientHostCheckpoint.layout };
                if (pending.host == Guid.Empty || !ClientRecoveryHandshakeCurrent(pending)) return;
                clientRecoveryGate.BindValidatedHandshake(pending);
            }
            byte[] packet = BuildRecoveryHandshake(1, mySlot, sessionEpoch, myFloor, connectionProcessId);
            Array.Copy(clientRecoveryHandshake.nonce.ToByteArray(), 0, packet, RecoveryHandshakeNonceOffset, 16);
            SendTo(packet, manualPeer);
        }

        private bool ClientRecoveryHandshakeMatches(byte[] packet, PeerHandle source)
        {
            return source.Equals(manualPeer) && ClientRecoveryHandshakeCurrent(clientRecoveryHandshake)
                && ReadParticipantId(packet, RecoveryHandshakeNonceOffset) == clientRecoveryHandshake.nonce;
        }

        private bool ClientRecoveryBlocked
        {
            get { return recoveryRuntimeEnabled && IsClient && sessionStarted
                && (clientRecoveryRequired || clientHostResumeRequired || gunSoulWorldRecovering
                    || mySlot == 0 || sinceLastRx > 2f); }
        }

        // 2026-10-27（客机体验）：只有真正的恢复/续局流程才让客机整体静音。下行短暂静默
        // （sinceLastRx > 2s，Wi-Fi/路由抖一下就会出现）时，姿态与心跳照发：它们是可替换的最新状态，
        // 照发既保活 NAT 映射，也让主机和队友继续看到客机在动，而不是冻在原地。
        // 拾取、射击租约、NPC/祭坛等事务类操作仍按 ClientRecoveryBlocked 整体挡住，语义不变。
        private bool ClientUplinkMuted
        {
            get { return recoveryRuntimeEnabled && IsClient && sessionStarted
                && (clientRecoveryRequired || clientHostResumeRequired || mySlot == 0); }
        }

        private void InitializeRecovery()
        {
            // 定长包布局自检（§11.91 的教训在这一条链上又犯了一次）：握手的 vitals 区必须装得下
            // 核心记录，且核心记录的末尾不能压到握手自己的尾部字段（救援/子弹/外观序号从 96 起）。
            // 改坏了下一次开局就在日志里点名，而不是等到某一次恢复握手才抛异常。
            if (RecoveryHandshakeVitalsOffset + VitalsCoreSize > RecoveryHandshakeTailOffset
                || RecoveryHandshakeTailOffset + 12 > RecoveryHandshakeNonceOffset
                || RecoveryHandshakeNonceOffset + 16 != RecoveryHandshakeSize)
                SetRecoveryError("Recovery handshake layout does not fit: size=" + RecoveryHandshakeSize
                    + " vitals=" + RecoveryHandshakeVitalsOffset + "+" + VitalsCoreSize
                    + " tail=" + RecoveryHandshakeTailOffset);
            recoveryDirectory = Path.Combine(Paths.ConfigPath, "EtgMultiplayerRecovery");
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
                if (args[i] == "-etgm-recovery-dir") recoveryDirectory = args[i + 1];
            recoveryDirectory = Path.GetFullPath(recoveryDirectory);
            if (GameStatsManager.HasInstance) RefreshRecoverySaveSlot();
        }

        public static void RecoverySaveSlotLoadedPostfix()
        {
            if (Instance != null) Instance.RefreshRecoverySaveSlot();
        }

        private string RecoverySlotPath(string role, SaveManager.SaveSlot saveSlot)
        {
            return Path.Combine(recoveryDirectory, role + "-" + participantId.ToString("N")
                + "-slot-" + saveSlot + ".bin");
        }

        private void RefreshRecoverySaveSlot()
        {
            SaveManager.SaveSlot saveSlot = SaveManager.CurrentSaveSlot;
            if (recoverySaveSlot == saveSlot) return;
            CompleteClientRecoveryWrite(true);
            WaitForIncomeRecoveryWrite();
            ReleaseRecoveryProtection();
            checkpointHandoff.ResetSlotCheckpoints();
            checkpointRelease.ReleaseHostBarrier();
            checkpointHandoff.RetireNativeRestores();
            checkpointNativeRestores.Clear();
            ResetClientHostContinuation();
            ReleaseClientCheckpoint();
            checkpointRelease.ForgetPreviousSlot();
            clientRecoveryGate.DiscardJournal();
            availableClientJournal = null;
            clientRecoveryReloadRequired = false;
            lastClientJournalBytes = bufferedClientJournal = null;
            clientRecoveryProgress.Retire(clientRecoveryGate.ClearRequirement);
            ClearClientInventoryPreparation();
            clientJournalRestores.Clear();
            clientRecoveryCompletions.Clear();
            clientRecoveryCompletionGate.Clear();
            clientJournalRestoreGuard.Clear();
            checkpointHandoff.ClearError();
            recoveryError = "";
            checkpointHandoff.ResetTimers();
            recoverySaveSlot = saveSlot;
            clientRecoveryPath = RecoverySlotPath("client", saveSlot);
            RetryFailedClientRecoveryWrite(clientRecoveryPath);
            try
            {
                bufferedClientJournal = ReadRecoveryFile(clientRecoveryPath, 2);
                if (File.Exists(clientRecoveryPath) && bufferedClientJournal == null)
                    SetRecoveryError("Recovery file is damaged or incompatible.");
                else if (!File.Exists(clientRecoveryPath)
                    && File.Exists(Path.Combine(recoveryDirectory, "client-" + participantId.ToString("N") + ".bin")))
                    SetRecoveryError(MenuText(
                        "Legacy co-op recovery file has no save slot info and cannot be migrated automatically.",
                        "旧联机续局记录没有存档槽信息，无法判定归属，不会自动迁移。"));
            }
            catch (Exception error) { SetRecoveryError("Cannot read recovery file: " + error.Message); }
            InitializeHostCheckpoint();
            if (bufferedClientJournal != null) TryLoadBufferedClientJournal();
            else if (HasManualPeer) PrepareClientRecovery(manualPeer);
        }

        // A save slot can be loaded before the first menu content prewarm. Its
        // journal may contain wire-format drop escrows that need the installed map.
        private void TryLoadBufferedClientJournal()
        {
            if (bufferedClientJournal == null || pickupWireMap == null) return;
            if (clientRecoveryPath != null && failedClientRecoveryWrites.ContainsKey(clientRecoveryPath))
            {
                bufferedClientJournal = null;
                return;
            }
            LoadBufferedClientJournal();
            if (HasManualPeer && availableClientJournal != null && !availableClientJournal.ended
                && ConnectionMatches(manualPeer, availableClientJournal.address))
                clientRecoveryGate.StageJournal(availableClientJournal);
        }

        private void LoadBufferedClientJournal()
        {
            if (bufferedClientJournal == null || pickupWireMap == null) return;
            byte[] payload = bufferedClientJournal;
            bufferedClientJournal = null;
            try
            {
                ClientRecoveryJournal journal = DecodeClientJournal(payload);
                if (journal == null) SetRecoveryError("Recovery journal is damaged or incompatible.");
                else if (journal.nativeSaveSlot != recoverySaveSlot)
                    SetRecoveryError(MenuText(
                        "This co-op recovery journal belongs to a different save slot; switch back to its original slot.",
                        "这份联机续局记录不属于当前存档槽，请在原槽继续。"));
                else if (journal.identity == participantId && !journal.ended)
                {
                    availableClientJournal = journal;
                    clientRecoveryReloadRequired = false;
                }
            }
            catch (Exception error) { SetRecoveryError("Cannot read recovery file: " + error.Message); }
        }

        private void SetRecoveryError(string error)
        {
            if (recoveryError != error) LogBoth("Recovery: " + error);
            recoveryError = error;
        }

        private bool TryMatchCrossTransportClientJournal()
        {
            if (pendingClientJournal != null || availableClientJournal == null || availableClientJournal.ended)
                return pendingClientJournal != null;
            if (!IsClient || mySlot <= 0 || sessionEpoch == 0u) return false;
            Guid hostIdentity = ParticipantForSlot(0);
            if (hostIdentity == Guid.Empty) return false;
            if (availableClientJournal.identity != participantId
                || availableClientJournal.slot != mySlot
                || availableClientJournal.epoch != sessionEpoch
                || availableClientJournal.host != hostIdentity)
                return false;
            clientRecoveryGate.StageJournal(availableClientJournal);
            LogBoth("Recovery: matched cross-transport client journal epoch=" + sessionEpoch
                + " slot=" + mySlot + " host=" + hostIdentity);
            return true;
        }

        private void PrepareClientRecovery(PeerHandle target)
        {
            CompleteClientRecoveryWrite(true);
            WaitForIncomeRecoveryWrite();
            ClearBossRevival();
            ClearChestRevival();
            ClearCookieRevival();
            SetCoopChestMode(false);
            ClearHeroSacrifice();
            ResetClientHostContinuation();
            ReleaseRecoveryProtection();
            clientRecoveryGate.DiscardJournal();
            clientRecoveryProgress.Retire(delegate
            {
                clientRecoveryGate.ClearRequirement();
                ClearClientInventoryPreparation();
            });
            lastClientJournalBytes = null;
            if (clientRecoveryPath != null && (clientRecoveryReloadRequired || availableClientJournal == null
                || failedClientRecoveryWrites.ContainsKey(clientRecoveryPath)))
            {
                bufferedClientJournal = null;
                RetryFailedClientRecoveryWrite(clientRecoveryPath);
                if (failedClientRecoveryWrites.ContainsKey(clientRecoveryPath)) return;
                try { bufferedClientJournal = ReadRecoveryFile(clientRecoveryPath, 2); }
                catch (Exception error)
                {
                    SetRecoveryError("Cannot read recovery file: " + error.Message);
                    return;
                }
                availableClientJournal = null;
                LoadBufferedClientJournal();
            }
            // R13.3：恢复存档记的是**连接身份文本**（UDP 是 ip:port，Steam 是 steam:<id>），
            // 所以匹配走 transport-neutral 的比较，而不是把文本解析回 IP。
            if (availableClientJournal != null && !availableClientJournal.ended
                && ConnectionMatches(target, availableClientJournal.address))
                clientRecoveryGate.StageJournal(availableClientJournal);
        }

        private void ProtectForRecovery()
        {
            if (!GameManager.HasInstance) return;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            if (player == null || player.healthHaver == null || player.specRigidbody == null) return;
            if (recoveryProtectedPlayer != player)
            {
                ReleaseRecoveryProtection();
                clientRecoveryProgress.Protect(player, coopProtectedPlayer, coopSavedPreventDamage);
            }
            player.SetInputOverride(RecoveryInput);
            player.healthHaver.PreventAllDamage = true;
            player.specRigidbody.Velocity = Vector2.zero;
            // A gun that is prepped for a throw has no owner any more, and the native CeaseAttack
            // dereferences the owner on its throw branch: calling it there throws a
            // NullReferenceException once per frame (a T02-08 run produced a 63 MB log and left the
            // instance unable to shut down).  The protection only needs firing to stop, so a
            // prepped/ownerless gun is skipped and counted, and any other failure is contained to
            // one line instead of one per frame.
            Gun current = player.CurrentGun;
            if (current == null) return;
            if (current.IsPreppedForThrow || current.CurrentOwner == null)
            {
                reconnectTailState.recoveryCeaseSkipped++;
                return;
            }
            try
            {
                current.CeaseAttack(false);
            }
            catch (Exception error)
            {
                reconnectTailState.recoveryCeaseFailures++;
                if (reconnectTailState.recoveryCeaseFailures == 1)
                    LogBoth("recovery cease-attack failed once and is now counted: " + error.Message);
            }
        }

        // The loaded floor's own scene controller, when that scene is a Past: those controllers lock
        // input from their first frame and only release it at the very end of the authored ending, so
        // the lock says nothing about whether the floor finished loading.
        private bool IsPastSceneCutsceneScene()
        {
            FloorDescriptor floor = currentFloorDescriptor;
            return floor != null && IsPastScene(floor.scene);
        }

        private void ReleaseRecoveryProtection()
        {
            PlayerController player = clientRecoveryProgress.ReleaseProtection();
            if (player == null) return;
            player.ClearInputOverride(RecoveryInput);
            if (player.healthHaver != null)
            {
                bool protect = recoverySavedPreventDamage || (localDowned && coopProtectedPlayer == player);
                if (!protect && DebugModeEnabled && DebugGodModeSelected)
                {
                    protect = true;
                    godModePlayers.Add(player);
                }
                player.healthHaver.PreventAllDamage = protect;
            }
        }

        private static bool NativePlayerInputReady(PlayerController player)
        {
            bool ownLock = Instance != null && Instance.recoveryProtectedPlayer == player;
            bool lobbyLock = Instance != null && Instance.lobbyLoadLockedPlayer == player;
            bool gunSelectLock = Instance != null && Instance.sessionStarted && GameUIRoot.Instance != null
                && GameUIRoot.Instance.MetalGearActive && GameManager.HasInstance
                && GameManager.Instance.PrimaryPlayer == player;
            bool pauseLock = Instance != null && Instance.personalPauseActive
                && Instance.personalPausePlayer == player;
            bool panelLock = Instance != null && Instance.panelInputLockedPlayer == player;
            // The boss-door gather holds native input on purpose between the landing warp and the intro
            // commit (EtgMultiplayerBossAssembly.ApplyBossBoarding). It is *our* gameplay lock, not a
            // readiness problem: counting it here made NativeFloorReady()/ExplicitFloorRecoveryReady()
            // false for as long as the handshake was pending, which armed pendingStartSeen ->
            // TryGetLocalPlayerPosition() stopped the client pose stream and CanCreateEnemyDummies()
            // stopped TickBossAssemblies, so the acknowledgement that would have released the lock could
            // never be produced or validated. Hide it for this inspection only, like the locks above.
            bool boardingLock = Instance != null && Instance.localBossBoardingKey != 0
                && GameManager.HasInstance && GameManager.Instance.PrimaryPlayer == player;
            // #282: 客机本地合作倒地（localDowned）不是“楼层未就绪”。把它算进 readiness 会武装
            // pendingStartSeen -> TickRemoteProjectiles() 停 materialize 敌弹、TryGetLocalPlayerPosition()
            // 停姿态（同上 boss-assembly 自锁缺陷）。只在客机、非结算、非读盘时按意图放行；结算不进谓词（C9）。
            bool downLock = Instance != null && Instance.IsClient && Instance.localDowned
                && !Instance.settlementPending && !Instance.settlementFinalized
                && GameManager.HasInstance && GameManager.Instance.PrimaryPlayer == player;
            // #111: a Past scene's own controller locks input before any floor readiness question can
            // be answered. ConvictPastController.Start sets "past" on both players
            // (ConvictPastController.cs:67-72); PilotPastController does the same
            // (PilotPastController.cs:80-83, 288-291) and CoopPastController locks everyone
            // (CoopPastController.cs:47). CurrentInputState then reads NoInput, so NativeFloorReady
            // never became true: the host never published gen authority for that floor
            // ("GEN-DIAG floor=2 closed=timeout layout=00000000") and the client could never report
            // ready either. That is the authored cutscene's own lock, not a readiness problem - the
            // same distinction the boss-boarding lock above makes.
            //
            // Read it, never touch it: clearing and re-adding the key around the probe would undo the
            // scene's own PastCameraUtility.UnlockConversation (PastCameraUtility.cs:7-10), which is
            // what finally hands the player back so the walk-in gates at ConvictPastController.cs:196
            // can be satisfied. A per-frame re-add pins the player in place for the whole scene.
            bool pastCutsceneLock = Instance != null && Instance.IsPastSceneCutsceneScene();
            // #20261129-7: Foyer.cs:605 sets "extra foyer delay" before dungeon transition;
            // reconnecting directly from the foyer into an active floor can skip Foyer.cs:607
            // and leave "extra foyer delay" stuck on the player, deadlocking NativePlayerInputReady.
            if (GameManager.HasInstance && !GameManager.Instance.IsFoyer && !GameManager.Instance.IsLoadingLevel)
            {
                player.ClearInputOverride("extra foyer delay");
                player.ClearInputOverride(FoyerLobbyInput);
            }
            // Inspect native readiness without our own lock, without advancing a frame or releasing other locks.
            if (ownLock) player.ClearInputOverride(RecoveryInput);
            if (lobbyLock) player.ClearInputOverride(LobbyLoadInput);
            if (boardingLock) player.ClearInputOverride("etgm-boss-assembly");
            if (gunSelectLock) player.ClearInputOverride("metal gear");
            if (pauseLock) player.ClearInputOverride(PersonalPauseSource);
            if (panelLock) player.ClearInputOverride(NetworkPanelInputSource);
            bool waiting = Instance != null && Instance.reconnectWait.LockedPlayer == player;
            if (waiting) player.ClearInputOverride(ReconnectWait.InputKey);
            bool coopPastDuelLock = Instance != null && Instance.coopPastDuelInputLocked
                && GameManager.HasInstance && GameManager.Instance.PrimaryPlayer == player;
            if (coopPastDuelLock) player.ClearInputOverride("coop_past_duel");
            bool seqPastLock = Instance != null && Instance.seqPastInputLocked
                && GameManager.HasInstance && GameManager.Instance.PrimaryPlayer == player;
            if (seqPastLock) player.ClearInputOverride("seq_past_transition");
            bool hydrateLock = Instance != null && Instance.midRunHydrateLockedPlayer == player;
            if (hydrateLock) player.ClearInputOverride(MidRunHydrateInput);
            try
            {
                PlayerInputState input = player.CurrentInputState;
                // The scene's own cutscene lock is neither ours nor a load problem: when it is the only
                // thing holding input, the floor is as ready as this scene ever reports.
                //
                // 客机上压住输入的不是原生 "past"，而是产品自己的 Past 场景锁
                // `etgm-host-past-scene`（EtgMultiplayerPastScene.cs:13）：客机走
                // `ApplyPastSceneFrame` 按主机的 lock 位重设该键（`:1011-1014`），而原生
                // Past `Start` 在客机被整体跳过（`PastSceneStartPrefix`/`PastSceneRobotStartPrefix`
                // 都 `return false`/`return !IsClient`，`:195-197`/`:205`），所以客机根本
                // 不会有字面键 "past"。只认 "past" 会让这个谓词在客机恒假：
                // NativeFloorReady 永不成 ⇒ 不发 FLOOR-NATIVE-READY ⇒ lastFollowedFloor 不推进
                // ⇒ 客机在整个 Past 场景里永远不就绪。两个键都是「场景自己的过场锁」，
                // 对就绪判定同样不该算作未就绪。
                bool onlyCutsceneLock = pastCutsceneLock && input == PlayerInputState.NoInput
                    && (PlayerHasOnlyInputOverride(player, "past")
                        || PlayerHasOnlyInputOverride(player, PastSceneInput));
                return onlyCutsceneLock || ReadinessPolicy.InputReady(
                    input == PlayerInputState.AllInput,
                    input == PlayerInputState.FoyerInputOnly,
                    input == PlayerInputState.OnlyMovement,
                    GameManager.HasInstance && GameManager.Instance.IsFoyer,
                    GameManager.HasInstance && GameManager.Instance.IsLoadingLevel,
                    downLock);
            }
            finally
            {
                if (hydrateLock) player.SetInputOverride(MidRunHydrateInput);
                if (seqPastLock) player.SetInputOverride("seq_past_transition");
                if (coopPastDuelLock) player.SetInputOverride("coop_past_duel");
                if (waiting) player.SetInputOverride(ReconnectWait.InputKey);
                if (panelLock) player.SetInputOverride(NetworkPanelInputSource);
                if (pauseLock) player.SetInputOverride(PersonalPauseSource);
                if (gunSelectLock) player.SetInputOverride("metal gear");
                if (boardingLock) player.SetInputOverride("etgm-boss-assembly");
                if (lobbyLock) player.SetInputOverride(LobbyLoadInput);
                if (ownLock) player.SetInputOverride(RecoveryInput);
            }
        }

        // True when `key` is the one and only reason this player's input is overridden.
        private static bool PlayerHasOnlyInputOverride(PlayerController player, string key)
        {
            try
            {
                FieldInfo disable = typeof(PlayerController).GetField("m_disableInput",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                object holder = disable == null ? null : disable.GetValue(player);
                if (holder == null) return false;
                FieldInfo list = holder.GetType().GetField("m_overrides",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                System.Collections.IList overrides = list == null ? null
                    : list.GetValue(holder) as System.Collections.IList;
                if (overrides == null || overrides.Count != 1) return false;
                object entry = overrides[0];
                FieldInfo field = entry == null ? null : entry.GetType().GetField("key",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                return field != null && string.Equals(Convert.ToString(field.GetValue(entry)), key,
                    StringComparison.Ordinal);
            }
            catch (Exception) { return false; }
        }

        private void ResetClientRecoveryForEpoch(uint epoch)
        {
            if ((sessionStarted && epoch != sessionEpoch)
                || (pendingClientJournal != null && pendingClientJournal.epoch != epoch))
            {
                ResetNpcContributions();
                ResetNpcWinchesterGames();
                clientRecoveryProgress.Retire(delegate
                {
                    clientRecoveryGate.ClearRequirement();
                    ClearClientInventoryPreparation();
                    clientRecoveryGate.DiscardJournal();
                });
                ResetClientHostContinuation();
                ReleaseRecoveryProtection();
            }
        }

        // F4: a journal with one invalid escrow entry (the old client currency
        // drop used kind=4 with the owned bit unset) fails validation as a
        // whole, so every later save - and every equipment operation that
        // persists first - kept failing.  Quarantine removes the invalid
        // entries and returns the hidden escrow objects to the world, so the
        // save path recovers instead of staying blocked for the session.
        private bool QuarantineInvalidEscrows()
        {
            List<int> invalid = null;
            foreach (KeyValuePair<int, PendingDrop> pair in pendingDrops)
            {
                PickupState state = pair.Value != null ? pair.Value.state : null;
                if (IsHeartStorageDrop(state)) continue;
                // The escrow journal accepts owned equipment (kind 1-3 with the
                // picked-up bit); anything else poisons the whole journal.
                if (state == null || state.kind > 3 || (state.flags & 1) == 0)
                {
                    if (invalid == null) invalid = new List<int>();
                    invalid.Add(pair.Key);
                }
            }
            if (invalid == null) return false;
            foreach (int id in invalid)
            {
                PendingDrop pending;
                if (!pendingDrops.TryGetValue(id, out pending)) continue;
                pendingDrops.Remove(id);
                reconnectTailState.recoveryInvalidEscrow++;
                if (pending.escrow != null && pending.escrow.pickup != null)
                {
                    // The object returns to the visible world instead of being
                    // lost inside an escrow no host accepts.
                    pending.escrow.pickup.gameObject.SetActive(true);
                }
                LogBoth("Quarantined invalid escrow drop " + id
                    + " kind=" + (pending.state != null ? (int)pending.state.kind : -1)
                    + " (recoveryInvalidEscrow=" + reconnectTailState.recoveryInvalidEscrow + ")");
            }
            return true;
        }

        private enum ClientRecoverySaveResult
        {
            NotRequired,
            Unavailable,
            Pending,
            RetryRequired,
            Failed,
            Durable
        }

        private bool PersistClientRecovery()
        {
            ClientRecoverySaveResult result = SaveClientRecovery(true);
            return result == ClientRecoverySaveResult.Durable || result == ClientRecoverySaveResult.NotRequired;
        }

        private void MarkClientRecoveryDirty()
        {
            clientRecoveryDirty = true;
        }

        private bool CompleteClientRecoveryWrite(bool wait)
        {
            if (reconnectTailState.clientRecoveryWrite == null)
                return clientRecoveryPath == null || !failedClientRecoveryWrites.ContainsKey(clientRecoveryPath);
            if (wait) recoveryFileWriter.Wait(reconnectTailState.clientRecoveryWrite);
            else if (!recoveryFileWriter.IsCompleted(reconnectTailState.clientRecoveryWrite)) return false;
            var write = reconnectTailState.clientRecoveryWrite;
            var journal = reconnectTailState.writingClientJournal;
            byte[] payload = reconnectTailState.writingClientJournalBytes;
            reconnectTailState.clientRecoveryWrite = null;
            reconnectTailState.writingClientJournal = null;
            reconnectTailState.writingClientJournalBytes = null;
            if (write.Error != null)
            {
                failedClientRecoveryWrites[write.Path] = payload;
                if (write.Path == clientRecoveryPath && (IsClient || !hosting))
                {
                    clientRecoveryDirty = true;
                    SetRecoveryError("Cannot save client state: " + write.Error.Message);
                }
                else LogBoth("Retired client journal write failed: " + write.Path + ": " + write.Error.Message);
                return false;
            }
            failedClientRecoveryWrites.Remove(write.Path);
            clientRecoveryWrites++;
            if (journal == null && write.Path == clientRecoveryPath) clientRecoveryReloadRequired = true;
            if (write.Path == clientRecoveryPath || failedClientRecoveryWrites.Count == 0) recoveryError = "";
            if (journal != null && write.Path == clientRecoveryPath && journal.identity == participantId
                && journal.epoch == sessionEpoch && journal.host == ParticipantForSlot(0))
            {
                if (availableClientJournal == null || availableClientJournal.inventory.currency != journal.inventory.currency)
                    currencyState.walletPersistAfterLocalChange++;
                lastClientJournalBytes = payload;
                availableClientJournal = journal.ended ? null : journal;
                clientRecoveryReloadRequired = false;
                recoveryError = "";
                AcknowledgeDurablePickupGrants(journal);
            }
            return true;
        }

        private void RetryFailedClientRecoveryWrite(string path)
        {
            byte[] payload;
            if (!failedClientRecoveryWrites.TryGetValue(path, out payload)) return;
            reconnectTailState.writingClientJournal = null;
            reconnectTailState.writingClientJournalBytes = payload;
            reconnectTailState.clientRecoveryWrite = recoveryFileWriter.Enqueue(path, 2, payload);
            CompleteClientRecoveryWrite(true);
        }

        private ClientRecoverySaveResult SaveClientRecovery(bool waitForWrite, bool allowDisconnected = false)
        {
            CompleteClientRecoveryWrite(waitForWrite);
            if (reconnectTailState.clientRecoveryWrite != null) return ClientRecoverySaveResult.Pending;
            if (!recoveryRuntimeEnabled || !IsClient || !sessionStarted)
                return (IsClient || !hosting) && clientRecoveryPath != null && failedClientRecoveryWrites.ContainsKey(clientRecoveryPath)
                    ? ClientRecoverySaveResult.RetryRequired : ClientRecoverySaveResult.NotRequired;
            if (applyingRecovery || activeEffectsState.applyingDamageCredit || npcShopPurchasing != 0 || npcWinchesterRewardAdvancing
                || (ClientRecoveryBlocked && !(allowDisconnected && sinceLastRx > 2f
                    && !clientRecoveryRequired && !clientHostResumeRequired && !gunSoulWorldRecovering && mySlot > 0))
                || pendingLocalDrops.Count > 0 || currentFloorDescriptor == null
                || !GameManager.HasInstance || !CanCreateEnemyDummies() || clientLoadingFloor != null
                || lastFollowedFloor != myFloor || GameManager.Instance.PrimaryPlayer == null
                || localVitals.sequence == 0 || ParticipantForSlot(0) == Guid.Empty)
                return ClientRecoverySaveResult.Unavailable;
            try
            {
                ClientRecoveryJournal journal = CaptureClientJournal();
                byte[] payload = EncodeClientJournal(journal);
                bool same = lastClientJournalBytes != null && lastClientJournalBytes.Length == payload.Length;
                if (same)
                    for (int i = 0; i < payload.Length; i++)
                        if (payload[i] != lastClientJournalBytes[i]) { same = false; break; }
                if (!same || failedClientRecoveryWrites.ContainsKey(clientRecoveryPath))
                {
                    reconnectTailState.writingClientJournal = journal;
                    reconnectTailState.writingClientJournalBytes = payload;
                    reconnectTailState.clientRecoveryWrite = recoveryFileWriter.Enqueue(clientRecoveryPath, 2, payload);
                    clientRecoveryDirty = false;
                    clientRecoveryProgress.DeferPersistence();
                    return CompleteClientRecoveryWrite(waitForWrite) ? ClientRecoverySaveResult.Durable
                        : reconnectTailState.clientRecoveryWrite != null ? ClientRecoverySaveResult.Pending : ClientRecoverySaveResult.Failed;
                }
                availableClientJournal = journal.ended ? null : journal;
                AcknowledgeDurablePickupGrants(journal);
                clientRecoveryDirty = false;
                clientRecoveryProgress.DeferPersistence();
                recoveryError = "";
                return ClientRecoverySaveResult.Durable;
            }
            catch (Exception error)
            {
                if (QuarantineInvalidEscrows())
                {
                    try
                    {
                        ClientRecoveryJournal journal = CaptureClientJournal();
                        byte[] payload = EncodeClientJournal(journal);
                        reconnectTailState.writingClientJournal = journal;
                        reconnectTailState.writingClientJournalBytes = payload;
                        reconnectTailState.clientRecoveryWrite = recoveryFileWriter.Enqueue(clientRecoveryPath, 2, payload);
                        clientRecoveryDirty = false;
                        clientRecoveryProgress.DeferPersistence();
                        return CompleteClientRecoveryWrite(waitForWrite) ? ClientRecoverySaveResult.Durable
                            : reconnectTailState.clientRecoveryWrite != null ? ClientRecoverySaveResult.Pending : ClientRecoverySaveResult.Failed;
                    }
                    catch (Exception retryError) { error = retryError; }
                }
                SetRecoveryError("Cannot save client state: " + error.Message);
                return ClientRecoverySaveResult.Failed;
            }
        }

        // F.115/P5-29 (B) "该选哪个角色"的判定单独抽出来：存档角色 ⇒ 大厅里那面可选的旗标。
        // ——`Foyer.SetUpCharacterCallbacks()` 会**销毁**本机没解锁的旗标，
        // 不补这一条就会在"旗标还没被清掉"的更早一帧把没解锁的角色当成可用。
        private static FoyerCharacterSelectFlag ResolveFoyerCharacterFlag(
            IList<FoyerCharacterSelectFlag> flags, byte character)
        {
            if (!CompatShadowCharacter.IsCustomIdentity(character))
            {
                string path = CharacterSelectController.GetCharacterPathFromIdentity((PlayableCharacters)character);
                foreach (FoyerCharacterSelectFlag flag in flags)
                    if (flag != null && flag.CharacterPrefabPath == path && !flag.IsAlternateCostume
                        && flag.PrerequisitesFulfilled()) return flag;
                return null;
            }
            foreach (FoyerCharacterSelectFlag flag in flags)
            {
                if (flag == null || flag.IsAlternateCostume || !flag.PrerequisitesFulfilled()
                    || string.IsNullOrEmpty(flag.CharacterPrefabPath)) continue;
                GameObject prefab = BraveResources.Load(flag.CharacterPrefabPath) as GameObject;
                PlayerController pc = prefab != null ? prefab.GetComponent<PlayerController>() : null;
                if (pc != null && (byte)pc.characterIdentity == character) return flag;
            }
            return null;
        }

        private static FoyerCharacterSelectFlag RecoveredCharacterFlag(
            IList<FoyerCharacterSelectFlag> flags, RecoveryInventory inventory)
        {
            return ResolveFoyerCharacterFlag(flags, inventory.character);
        }

        private void SelectRecoveredCharacter()
        {
            if (pendingClientJournal == null || clientRecoveryProgress.SelectingCharacter || Foyer.DoMainMenu
                || Foyer.Instance == null || GameManager.Instance.PrimaryPlayer != null) return;
            float now = Time.unscaledTime;
            if (recoveryFlagSearchFoyer == Foyer.Instance && ReferenceEquals(recoveryFlagSearchJournal, pendingClientJournal)
                && now < recoveryFlagSearchAt) return;
            recoveryFlagSearchFoyer = Foyer.Instance;
            recoveryFlagSearchJournal = pendingClientJournal;
            recoveryFlagSearchAt = now + 0.25f;
            PrepareCultistFoyerFlagForRecovery(pendingClientJournal.inventory.character);
            FoyerCharacterSelectFlag[] flags = UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>();
            // 一面旗标都找不到 = 大厅还没把选人界面摆出来。这一帧既不该选人，也不该报
            // "角色不可用"（那是把"还没准备好"误判成"本机没有这个角色"），等下一帧再看。
            if (flags.Length == 0) return;
            FoyerCharacterSelectFlag saved = RecoveredCharacterFlag(flags, pendingClientJournal.inventory);
            if (saved == null)
            {
                // 存档角色在本机确实不可用：这里给可读错误（装备的"摧毁前中止"由
                // ApplyRecoveryInventory 顶部的角色一致性断言保证 —— 它在那之前没有任何改动）。
                SetRecoveryError("Recovery: saved character "
                    + (PlayableCharacters)pendingClientJournal.inventory.character
                    + " is not available in this installation.");
                return;
            }
            FoyerCharacterSelectFlag selected = Foyer.Instance.CurrentSelectedCharacterFlag;
            clientRecoveryProgress.BeginCharacterSelection();
            // 大厅里已经选过（玩家手动点了别的角色）但与存档不符：强制纠正回断线前的角色，
            // 与主机权威保持一致；否则进关时 ApplyRecoveryInventory 会因为角色不符整包中止。
            if (selected != null && selected != saved)
                LogBoth("Recovery: 强制回到断线前角色 " + (PlayableCharacters)pendingClientJournal.inventory.character);
            StartRecoveryCharacterSelection(saved);
        }

        private void StartRecoveryCharacterSelection(FoyerCharacterSelectFlag saved)
        {
            bool eevee = saved.IsEevee;
            bool gunslinger = saved.IsGunslinger;
            saved.IsEevee = saved.IsGunslinger = false;
            Foyer.Instance.StartCoroutine(Foyer.Instance.OnSelectedCharacter(0f, saved));
            saved.IsEevee = eevee;
            saved.IsGunslinger = gunslinger;
        }

        private void ClearClientInventoryPreparation()
        {
            recoveryFlagSearchFoyer = null;
            recoveryFlagSearchJournal = null;
            recoveryFlagSearchAt = 0f;
            clientGunSoulRecoverySequence = 0;
            clientRecoveryInventoryPrepared = false;
            clientRecoveryProgress.ClearInventoryPreparation();
            clientInventoryPreparation = null;
        }

        private void RetireClientInventoryPreparation(ClientInventoryPreparation prepared)
        {
            if (!ReferenceEquals(clientInventoryPreparation, prepared)) return;
            if (prepared != null) prepared.phase = ClientInventoryPreparationPhase.Retired;
            clientRecoveryInventoryPrepared = false;
        }

        private bool ClientInventoryPreparationOwnerMatches(ClientInventoryPreparation prepared,
            ClientRecoveryJournal journal, PlayerController player)
        {
            if (prepared == null || !ReferenceEquals(clientInventoryPreparation, prepared)
                || prepared.phase == ClientInventoryPreparationPhase.Retired
                || Instance != this || !IsClient || !sessionStarted
                || player == null || !GameManager.HasInstance || GameManager.Instance == null
                || !ReferenceEquals(GameManager.Instance.PrimaryPlayer, player)
                || !ReferenceEquals(prepared.player, player)
                || !ReferenceEquals(prepared.inventory, player.inventory)
                || !ReferenceEquals(prepared.consumables, player.carriedConsumables)
                || !ReferenceEquals(prepared.journal, journal)
                || !ReferenceEquals(pendingClientJournal, journal)
                || !ReferenceEquals(prepared.destination, currentFloorDescriptor)
                || prepared.wire != wireSessionId || prepared.run != runId
                || prepared.participant != participantId || prepared.host != ParticipantForSlot(0)
                || prepared.epoch != sessionEpoch || prepared.slot != mySlot || prepared.floor != myFloor)
                return false;
            return true;
        }

        private bool ClientInventoryPreparationMatches(ClientInventoryPreparation prepared,
            ClientRecoveryJournal journal, PlayerController player)
        {
            if (!ClientInventoryPreparationOwnerMatches(prepared, journal, player)) return false;
            byte[] bytes = EncodeClientJournal(journal);
            if (bytes.Length != prepared.bytes.Length) return false;
            for (int i = 0; i < bytes.Length; i++)
                if (bytes[i] != prepared.bytes[i]) return false;
            return true;
        }

        private void RequireClientInventoryPreparation(ClientRecoveryJournal journal, PlayerController player)
        {
            RequireRecovery(clientRecoveryInventoryPrepared && clientInventoryPreparation != null
                && clientInventoryPreparation.phase == ClientInventoryPreparationPhase.Prepared
                && ClientInventoryPreparationMatches(clientInventoryPreparation, journal, player),
                "Prepared recovery inventory no longer belongs to this player, floor or snapshot.");
        }

        private bool PrepareRecoveryForFloorLoad()
        {
            if (!recoveryRuntimeEnabled || !clientRecoveryRequired || clientRecoveryApplied) return true;
            if (clientInventoryPreparationInFlight != null) return false;
            TryMatchCrossTransportClientJournal();
            ClientRecoveryJournal journal = pendingClientJournal;
            if (clientRecoveryInventoryPrepared || clientInventoryPreparation != null)
            {
                try
                {
                    RequireClientInventoryPreparation(journal,
                        GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null);
                    return true;
                }
                catch (Exception error) { SetRecoveryError("Client pre-load restore failed: " + error.Message); return false; }
            }
            if (journal == null || journal.epoch != sessionEpoch || journal.identity != participantId
                || journal.slot != mySlot || journal.host != ParticipantForSlot(0) || journal.floor > myFloor)
                return false;
            PrepareNpcOxRecovery(journal);
            if (journal.floor == myFloor) return true;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            if (player == null || !NativePlayerInputReady(player)) return false;
            ClientInventoryPreparation prepared = null;
            try
            {
                ValidateClientRecoveryAssets(journal);
                // Character selection can still finish; do not consume an attempt before this check.
                if ((byte)player.characterIdentity != journal.inventory.character)
                    throw new InvalidDataException("The saved character must be instantiated before restoring inventory: saved="
                        + (PlayableCharacters)journal.inventory.character + " actual=" + player.characterIdentity + ".");
                // A quarantined player can be replaced before any native restore starts.
                CheckRecoveryInventoryQuarantine(player);
                prepared = new ClientInventoryPreparation {
                    player = player, inventory = player.inventory, consumables = player.carriedConsumables,
                    journal = journal, destination = currentFloorDescriptor,
                    wire = wireSessionId, run = runId, participant = participantId,
                    host = ParticipantForSlot(0), epoch = sessionEpoch, slot = mySlot, floor = myFloor,
                    bytes = EncodeClientJournal(journal), phase = ClientInventoryPreparationPhase.Restoring };
                // Consume the attempt before any native inventory/crest/shop/Ark callback can re-enter.
                clientInventoryPreparation = clientInventoryPreparationInFlight = prepared;
                RequireRecovery(ClientInventoryPreparationOwnerMatches(prepared, journal, player),
                    "Recovery preparation owner is unavailable.");
                // Let the normal transition apply refills and equipment floor callbacks to the saved inventory.
                ApplyRecoveryInventory(player, journal.inventory, journal.gunSoul);
                RequireRecovery(ClientInventoryPreparationOwnerMatches(prepared, journal, player),
                    "Recovery preparation changed during native inventory restoration.");
                RestoreCrestRecovery(journal.crest, player);
                RequireRecovery(ClientInventoryPreparationOwnerMatches(prepared, journal, player),
                    "Recovery preparation changed during native crest restoration.");
                if (journal.shop != null)
                {
                    RestoreNpcShopPersonal(player, journal.shop.personal);
                    RequireRecovery(ClientInventoryPreparationOwnerMatches(prepared, journal, player),
                        "Recovery preparation changed during native shop restoration.");
                }
                bool arkFactoryReset = false;
                if (!clientHostResumeRequired && currentFloorDescriptor.arkReset != 0
                    && (journal.vitals.flags & 1) == 0 && player.healthHaver.IsAlive)
                {
                    byte arkReset = currentFloorDescriptor.arkReset;
                    ResetArkPlayer(player, arkReset);
                    arkFactoryReset = arkReset == 1;
                }
                RequireRecovery(ClientInventoryPreparationMatches(prepared, journal, player),
                    "Recovery preparation changed during native inventory restoration.");
                if (arkFactoryReset) clientRecoveryProgress.RecordArkFactoryReset();
                prepared.phase = ClientInventoryPreparationPhase.Prepared;
                clientRecoveryInventoryPrepared = true;
                LogBoth("Client recovery inventory prepared before native floor transition: "
                    + journal.floor + " -> " + myFloor);
                return true;
            }
            catch (Exception error)
            {
                RetireClientInventoryPreparation(prepared);
                RetainMountedCrestBindings(player);
                SetRecoveryError("Client pre-load restore failed: " + error.Message);
                return false;
            }
            finally
            {
                if (ReferenceEquals(clientInventoryPreparationInFlight, prepared)) clientInventoryPreparationInFlight = null;
            }
        }

        private readonly RecoveryReceiveQueue<Peer> recoveryReceiveQueue =
            new RecoveryReceiveQueue<Peer>(delegate(Peer peer) { return peer.originBinding; });

        private void QueueRecoveryReceive(byte[] packet, PeerHandle source)
        {
            Peer peer;
            if (!peers.TryGetValue(source, out peer)) return;
            recoveryReceiveQueue.Enqueue(packet, source, peer, wireSessionId, sessionEpoch,
                currentEnvelopeBinding, IsClient ? myFloor : hostFloorCounter, IsClient);
        }

        private void TickRecoveryReceive()
        {
            int budget = recoveryReceiveQueue.Count;
            while (budget-- > 0 && recoveryReceiveQueue.Count > 0)
            {
                RecoveryReceiveQueue<Peer>.Delivery work;
                if (!recoveryReceiveQueue.TakeCurrent(sessionStarted, IsClient, wireSessionId, sessionEpoch,
                    peers, manualPeer, IsClient ? myFloor : hostFloorCounter, out work)) continue;
                uint previousBinding = currentEnvelopeBinding;
                worldReplayOrigin.EnterRecoveryEnvelope(work.binding);
                try
                {
                    switch (work.packet[4])
                    {
                        case MsgNpcTradeRequest: ProcessReceivedNpcTradeRequest(work.packet, work.source); break;
                        case MsgNpcTradeReply: ProcessReceivedNpcTradeReply(work.packet); break;
                        case CrestOfferingWire.Message: ProcessReceivedCrestOffering(work.packet, work.source); break;
                        case NpcOxSourceWire.Message: ProcessReceivedNpcOxSource(work.packet); break;
                    }
                }
                finally { worldReplayOrigin.RestoreRecoveryEnvelope(previousBinding); }
            }
        }

        private void TickClientRecovery(float dt)
        {
            TickRecoveryReceive();
            TickPendingRecoveryHandshake();
            TickRecoveryFloor();
            CompleteClientRecoveryWrite(false);
            TryLoadBufferedHostCheckpoint();
            TryLoadBufferedClientJournal();
            if (clientJournalRestoreActive || clientRecoveryCompletionActive) return;
            TickNpcHostJournal(dt);
            if (!recoveryRuntimeEnabled) return;
            if (!IsClient || !sessionStarted)
            {
                if (CheckpointLocalBlocked) ProtectForRecovery();
                else ReleaseRecoveryProtection();
                return;
            }
            if (ClientRecoveryBlocked || CheckpointLocalBlocked) ProtectForRecovery();
            else ReleaseRecoveryProtection();
            if (clientHostResumeRequired) return;
            TickNpcGunslingGroundRecovery();
            if (GunSoulWorldRecoveryReady) TickGunSoulRecoveryWorld();
            if (clientRecoveryRequired)
            {
                if (currentFloorDescriptor == null || mySlot == 0) return;
                TryMatchCrossTransportClientJournal();
                if (pendingClientJournal == null || pendingClientJournal.epoch != sessionEpoch
                    || pendingClientJournal.identity != participantId || pendingClientJournal.slot != mySlot)
                {
                    SetRecoveryError("This run requires a matching client recovery file.");
                    return;
                }
                SelectRecoveredCharacter();
                Guid hostIdentity = ParticipantForSlot(0);
                if (hostIdentity == Guid.Empty) return;
                if (pendingClientJournal.host != hostIdentity)
                {
                    SetRecoveryError("The recovery file belongs to a different host.");
                    return;
                }
                if (pendingClientJournal.floor > myFloor)
                {
                    SetRecoveryError("The host has not reached the saved recovery floor.");
                    return;
                }
                bool floorReady = clientLoadingFloor == null && lastFollowedFloor == myFloor
                    && NativeFloorReady(currentFloorDescriptor);
                uint? topologyCut = GunSoulWorldRecoveryTopologyCut;
                TickGunSoulWorldRecovery(floorReady,
                    topologyCut.HasValue && drillRoomAppliedSequence >= topologyCut.Value);
                bool worldReady = floorReady && GunSoulWorldRecoveryReady
                    && NpcGunslingRecoveryReady(pendingClientJournal)
                    && NpcShopRecoveryReady(pendingClientJournal)
                    && NpcWinchesterRecoveryReady(pendingClientJournal);
                if (!clientRecoveryApplied && worldReady)
                {
                    try
                    {
                        RestoreClientJournal(pendingClientJournal);
                        RequireRecovery(ClientJournalRestoreCommitted(pendingClientJournal),
                            "Client recovery completion no longer belongs to this owner.");
                        ResetRatMazeRecoveryBaseline();
                        clientRecoveryProgress.AcceptJournalRestore();
                        if (activeEffectsState.ClaimRecoveryDamageCredit())
                            HandleDamageCredit(activeEffectsState.damageCreditPending);
                        clientRecoveryRestores++;
                        clientRecoveryProgress.RequestHandshake();
                        TickGunSoulRecoveryWorld();
                    }
                    catch (Exception error) { SetRecoveryError("Client restore failed: " + error.Message); return; }
                }
                CoopLife life;
                if (!clientRecoveryApplied || !worldReady
                    || !coopLives.TryGetValue(mySlot, out life) || life.identity != participantId) return;
                // Between sends only the live owner/world can change the receipt.
                // Installation, rebind, handshake send and ACK still compare the frozen payload.
                if (!ClientJournalRestoreCommitted(pendingClientJournal, false) && !TryRebindClientJournal(pendingClientJournal))
                {
                    clientRecoveryProgress.RejectJournalReceipt();
                    SetRecoveryError("Client recovery receipt no longer belongs to this owner.");
                    return;
                }
                GunSoulRecovery savedGunSoul = pendingClientJournal.gunSoul;
                uint requestedSequence = 0;
                Vector3 requestedPosition = Vector3.zero;
                GunSoulResetWire.Frame latestWorldResult = null;
                foreach (GunSoulResetWire.Frame frame in gunSoulRecoveryResults)
                {
                    if (pendingClientJournal.floor == myFloor && pendingClientJournal.gunSoulWorldSequence.HasValue
                        && gunSoulOnlineReceipt.AcceptsWorldResult(frame, mySlot)
                        && (latestWorldResult == null || frame.sequence > latestWorldResult.sequence))
                        latestWorldResult = frame;
                    if (frame.participant == participantId && frame.deaths == pendingClientJournal.vitals.deaths
                        && (savedGunSoul == null || frame.sequence > savedGunSoul.personalSequence)
                        && frame.sequence > requestedSequence)
                    {
                        requestedSequence = frame.sequence;
                        requestedPosition = new Vector3(frame.cellX + 0.5f, frame.cellY + 0.5f, -0.1f);
                    }
                }
                if (!PrepareGunSoulRecoveryRevival(savedGunSoul,
                    pendingClientJournal.vitals.deaths, pendingClientJournal.floor,
                    requestedSequence, requestedPosition, out clientGunSoulRecoverySequence)) return;
                if (latestWorldResult != null)
                {
                    if (latestWorldResult.sequence != clientGunSoulRecoverySequence)
                    {
                        PlayerController player = GameManager.Instance.PrimaryPlayer;
                        deferredTeleporterPosition.Cancel();
                        player.transform.position = new Vector3(latestWorldResult.cellX + 0.5f, latestWorldResult.cellY + 0.5f, -0.1f);
                        player.Reinitialize();
                        player.ForceChangeRoom(player.transform.position.GetAbsoluteRoom());
                        GameManager.Instance.MainCameraController.ForceToPlayerPosition(player);
                    }
                    gunSoulOnlineReceipt.CommitWorldResult(latestWorldResult);
                }
                if (!ApplyRatMazeBaseline()) return;
                if (clientRecoveryProgress.TakeHandshakeRetry(dt)) SendClientRecoveryHandshake();
                return;
            }
            if (pendingClientJournal != null && pendingClientJournal.epoch != sessionEpoch)
                clientRecoveryGate.DiscardJournal();
            TickClientRecoveryPersistence(dt);
        }

        private void TickClientRecoveryPersistence(float dt)
        {
            if (!clientRecoveryProgress.IsPersistenceDue(dt)) return;
            clientRecoveryDirty = true;
            clientRecoveryProgress.DeferPersistence();
            SaveClientRecovery(false);
        }

        private bool FlushRecoveryWrites(bool captureClient = true, bool allowDisconnected = false)
        {
            TickRecoveryReceive();
            CompleteClientRecoveryWrite(true);
            ClientRecoverySaveResult result = ClientRecoverySaveResult.NotRequired;
            if (captureClient && (clientRecoveryDirty || (IsClient && sessionStarted))) result = SaveClientRecovery(true, allowDisconnected);
            if (result != ClientRecoverySaveResult.Failed && failedClientRecoveryWrites.Count > 0)
                foreach (string path in new List<string>(failedClientRecoveryWrites.Keys))
                    RetryFailedClientRecoveryWrite(path);
            if (currencyState.incomePersistPending || currencyState.failedIncomeJournalBytes != null)
                currencyState.incomeBaselinePersistence.MakePersistDue();
            TickIncomePersist(Time.unscaledTime);
            WaitForIncomeRecoveryWrite();
            if (currencyState.incomePersistPending && currencyState.incomePersistAttempts == 0)
            {
                currencyState.incomeBaselinePersistence.MakePersistDue();
                TickIncomePersist(Time.unscaledTime);
                WaitForIncomeRecoveryWrite();
            }
            return result != ClientRecoverySaveResult.Failed && result != ClientRecoverySaveResult.Pending
                && ((!IsClient && hosting) || clientRecoveryPath == null || !failedClientRecoveryWrites.ContainsKey(clientRecoveryPath))
                && (currencyState.failedIncomeJournalBytes == null || currencyState.failedIncomeJournalBranch != LocalWallet().BranchId)
                && !currencyState.incomePersistPending && currencyState.incomeRecoveryWrite == null;
        }

        private void ShutdownRecoveryWriter()
        {
            if (!FlushRecoveryWrites(true, true)) LogBoth("Recovery shutdown flush incomplete; see recovery write errors.");
            recoveryFileWriter.Stop();
        }

        private void TickPendingRecoveryHandshake()
        {
            clientRecoveryProgress.DispatchPendingHandshake(this);
        }

        private void ProcessPendingRecoveryHandshake(byte[] packet)
        {
            if (!ClientRecoveryHandshakeMatches(packet, pendingRecoveryHandshakePeer)) return;
            CompleteClientRecoveryHandshake(packet, pendingRecoveryHandshakePeer);
            if (!clientRecoveryRequired && !clientHostResumeRequired) RepublishLocalDoctorPresentation();
        }

        private static byte[] BuildRecoveryHandshake(byte kind, byte slot, uint epoch, int floor, Guid process)
        {
            byte[] packet = new byte[RecoveryHandshakeSize];
            ReconnectWrite(packet, 0, Magic);
            packet[4] = MsgRecoveryHandshake; packet[5] = slot; packet[6] = kind; packet[7] = ProtocolRevision;
            ReconnectWrite(packet, 8, epoch);
            ReconnectWrite(packet, 12, floor);
            Array.Copy(process.ToByteArray(), 0, packet, 16, 16);
            if (kind == 1)
                Array.Copy(Guid.NewGuid().ToByteArray(), 0, packet, RecoveryHandshakeNonceOffset, 16);
            return packet;
        }

        private void HandleRecoveryHandshake(byte[] packet, PeerHandle source)
        {
            if (packet == null || packet.Length != RecoveryHandshakeSize || !source.IsValid
                || BitConverter.ToUInt32(packet, 0) != Magic || packet[4] != MsgRecoveryHandshake
                || packet[7] != ProtocolRevision || !sessionStarted
                || BitConverter.ToUInt32(packet, 8) != sessionEpoch
                || BitConverter.ToInt32(packet, 12) != (IsClient ? myFloor : hostFloorCounter)
                || ReadParticipantId(packet, RecoveryHandshakeNonceOffset) == Guid.Empty) return;
            Guid process = ReadParticipantId(packet, 16);
            if (IsClient)
            {
                if (packet[6] != 2 || process != connectionProcessId || packet[5] != mySlot
                    || !(clientRecoveryRequired && clientRecoveryApplied
                        || clientHostResumeRequired && clientHostResumeApplied)
                    || !ClientRecoveryHandshakeMatches(packet, source)) return;
                clientRecoveryProgress.StageHandshake(packet);
                pendingRecoveryHandshakePeer = source;
                return;
            }
            Peer peer;
            bool found = peers.TryGetValue(source, out peer) && peer != null;
            if (packet[6] != 1 || !hosting || hostFloorLoading || hostContinuationPending || !found
                || peer.processIdentity != process || process == Guid.Empty || peer.assignedSlot <= 0
                || packet[5] != peer.assignedSlot || peer.transportRecoveryPending)
            {
                // 主机为什么没认这条握手，必须能从日志读出来：幸存客户端在主机续局后卡住时，
                // 光看客户端一侧分不清"包没到"和"到了被状态挡下"。
                reconnectTailState.recoveryHandshakeRejectReason = packet[6] != 1 ? "kind" : !hosting ? "not-hosting"
                    : hostFloorLoading ? "host-floor-loading" : hostContinuationPending ? "continuation-pending"
                    : !found ? "unknown-peer" : peer.processIdentity != process ? "process-mismatch"
                    : process == Guid.Empty ? "empty-process" : peer.assignedSlot <= 0 ? "slot-zero"
                    : packet[5] != peer.assignedSlot ? "slot-mismatch" : "transport-recovery";
                reconnectTailState.recoveryHandshakeRejectTimer -= Time.unscaledDeltaTime;
                if (reconnectTailState.recoveryHandshakeRejectTimer <= 0f)
                {
                    reconnectTailState.recoveryHandshakeRejectTimer = 2f;
                    LogBoth("HOST-RESUME-DIAG handshake refused reason=" + reconnectTailState.recoveryHandshakeRejectReason
                        + " from=" + source + " identity=" + process.ToString("N"));
                }
                return;
            }
            if (peer.recoveryRequired)
            {
                if (!peer.hostResumeRequired && !GunSoulPeerWorldRecoveryReady(peer))
                {
                    reconnectTailState.recoveryHandshakeRejectReason = "gunsoul-world-recovery";
                    reconnectTailState.recoveryHandshakeRejectTimer -= Time.unscaledDeltaTime;
                    if (reconnectTailState.recoveryHandshakeRejectTimer <= 0f)
                    {
                        reconnectTailState.recoveryHandshakeRejectTimer = 2f;
                        LogBoth("HOST-RESUME-DIAG handshake refused reason=" + reconnectTailState.recoveryHandshakeRejectReason
                            + " from=" + source + " identity=" + process.ToString("N"));
                    }
                    return;
                }
                peer.recoveryRequired = false;
                foreach (PickupOutcome outcome in pickupOutcomes.Values) outcome.acknowledged.Remove(peer.participantId);
            }
            MarkHostCommittedRecoveryJournal(peer.participantId);
            // E7 fix (2026-09-19): replay what this peer missed while `BroadcastPacket` was skipping
            // it (stale `lastRx`).  W-1 起死亡半边由水位补发天然覆盖（peer 重连 ⇒ ACK 水位清零 ⇒
            // 环内 15s 全量重推），本调用现在只补播移除包。
            ReplayRecentDeathDescriptors();
            bool wasResuming = peer.hostResumeRequired;
            peer.loadedFloor = hostFloorCounter;
            peer.floorReplayedFloor = 0;
            BeginDrillRoomReplay(peer);
            peer.hostResumeRequired = false;
            peer.hostResumeSender = null;
            peer.lastRx = 0f;
            SendHeartStorageFull();
            byte[] ack = BuildRecoveryHandshake(2, (byte)peer.assignedSlot, sessionEpoch, hostFloorCounter, process);
            Array.Copy(packet, RecoveryHandshakeNonceOffset, ack, RecoveryHandshakeNonceOffset, 16);
            HitHistory history;
            if (hitHistories.TryGetValue(peer, out history) && history.hasHighest)
                ReconnectWrite(ack, 32, history.highest);
            ReconnectWrite(ack, 36, Math.Max(1, peer.lastDropOperation + 1));
            uint rescue;
            if (rescueSequences.TryGetValue(peer.assignedSlot, out rescue))
                ReconnectWrite(ack, 96, rescue);
            ReconnectWrite(ack, 100, peer.highestPlayerShotId);
            ReconnectWrite(ack, 104, peer.highestPlayerMeshId);
            PlayerVitals vitals;
            if (playerVitals.TryGetValue(peer.assignedSlot, out vitals))
                WriteVitalsCoreRecord(ack, RecoveryHandshakeVitalsOffset, peer.assignedSlot, vitals);
            SendTo(ack, source);
            ReplayFloorStateToPeer(peer);
            if (wasResuming)
                LogBoth("Host acknowledged recovery handshake: slot=" + peer.assignedSlot
                    + " to=" + source + " vitals=" + (vitals != null) + " bytes=" + ack.Length);
        }

        private bool ReconnectCurrentClient(PeerHandle target)
        {
            if (!recoveryRuntimeEnabled || !IsClient || !sessionStarted || !manualPeer.Equals(target)) return false;
            FlushRecoveryWrites();
            ResetCurrentClientForReconnect();
            return true;
        }

        // R05（细则 §6.2）：恢复重置的公共尾部。两个入口（同句柄重连、Sockets 换绑到新句柄）必须走
        // **同一份**代码——否则"换绑后哪些状态被清、哪些被保留"会在两条路径上悄悄分叉。
        private void ResetCurrentClientForReconnect()
        {
            coopSignals.Clear();
            const string cleanupPhase = "reconnect";
            RunCleanupStepIsolated(cleanupPhase, "ResetRatMazeRecoveryBaseline", ResetRatMazeRecoveryBaseline);
            if (gunSoulReset != null) RunCleanupStepIsolated(cleanupPhase, "BeginGunSoulWorldRecovery", BeginGunSoulWorldRecovery);
            ClearTransientRevivals(cleanupPhase);
            RunCleanupStepIsolated(cleanupPhase, "ClearHeroSacrifice", delegate { ClearHeroSacrifice(); });
            RunCleanupStepIsolated(cleanupPhase, "CancelLocalClone", delegate { CancelLocalClone(); });
            sessionAdmission.BeginAdmissionAttempt();
            pendingDrillRoomEvents.Clear();
            RunCleanupStepIsolated(cleanupPhase, "ReleaseDrillRoomsOnDisconnect", delegate { ReleaseDrillRoomsOnDisconnect(); });
            RunCleanupStepIsolated(cleanupPhase, "ClearBossAssemblies", delegate { ClearBossAssemblies(); });
            RunCleanupStepIsolated(cleanupPhase, "ClearPastScene", delegate { ClearPastScene(); });
            RunCleanupStepIsolated(cleanupPhase, "ClearPingSnapshot", delegate { ClearPingSnapshot(); });
            ClearClientLinkEffects(cleanupPhase);
            RunCleanupStepIsolated(cleanupPhase, "ClearClientInventoryPreparation", delegate { ClearClientInventoryPreparation(); });
            if (personalPauseActive)
            {
                RunCleanupStepIsolated(cleanupPhase, "EndPersonalBook", delegate { EndPersonalBook(); });
                RunCleanupStepIsolated(cleanupPhase, "HandoffPersonalPause", delegate { HandoffPersonalPause(); });
            }
            clientRecoveryGate.InvalidateHandshake();
            // 原生表现已在连接内逐项隔离。其余错误不能当成成功换绑；先退完其余连接再报告。
            InvalidOperationException retirementFailure = null;
            foreach (Peer existing in new System.Collections.Generic.List<Peer>(peers.Values))
            {
                try { DiscardConnectionWork(existing); }
                catch (Exception error)
                {
                    if (retirementFailure == null)
                        retirementFailure = new InvalidOperationException("Failed to retire reconnect peer.", error);
                    else
                        retirementFailure.Data[retirementFailure.Data.Count] = error;
                }
            }
            peers.Clear();
            if (retirementFailure != null) throw retirementFailure;
            foreach (int slot in new System.Collections.Generic.List<int>(remotePlayers.Keys))
                RunCleanupStepIsolated(cleanupPhase, "RemoveRemotePlayer", delegate { RemoveRemotePlayer(slot); });
            RunCleanupStepIsolated(cleanupPhase, "ClearGhosts", delegate { ClearGhosts(); });
            RunCleanupStepIsolated(cleanupPhase, "ResetMidRunJoinState", delegate { ResetMidRunJoinState(localDowned && localMidRunGhostWaiting); });
            ClearClientLinkPresentation(cleanupPhase);
            sessionAuthority.ReleaseSlot();
            RunCleanupStepIsolated(cleanupPhase, "ClearPendingEnemyHits", ClearPendingEnemyHits);
            rosterAnnouncements.InvalidateReceivedRoster();
            connectionState.SetSinceLastRx(PeerTimeout);
            runIdentityHello.RequestImmediateHello();
            connectionState.SetLinkWithError(LinkState.Connecting, "");
            ProtectForRecovery();
        }

        // R05（细则 §6.2）：Sockets 专用换绑。调用方（`CompleteSteamClientBinding` 的 recovering
        // 分支）已经核验事件对端就是稳定 host；这里再用传输层读数核验一次，然后复用恢复重置。
        // **禁止**改调 `PrepareClientRecovery()`/`ClearPeerState()`：二者会清掉超出本连接范围的会话
        // 状态（participantId、connectionProcessId、session/floor identity、有效 journal），而重连必须
        // 保住它们；只有 `admissionAttemptId` 因新连接重新分配（`SetManualPeer` 负责）。
        private bool RebindSteamClientForReconnect(PeerHandle target, ulong host)
        {
            if (!IsClient || !HasManualPeer || !target.IsValid
                || activeTransportKind != TransportKind.Steam
                || SelectedSteamBackendKind() != SteamBackendKind.Sockets
                || steamSocketsBoundHost == 0UL || steamSocketsBoundHost != host
                || steamSocketsTransport == null
                || !steamSocketsTransport.IsPeerConnected(target))
                return false;

            ulong actualHost;
            if (!steamSocketsTransport.TryGetSteamId(target, out actualHost)
                || actualHost != host) return false;

            PeerHandle old = manualPeer;
            // 恢复日志写盘失败时保留现有有效 journal，不清成"首次加入"。
            if (sessionStarted && recoveryRuntimeEnabled) FlushRecoveryWrites();
            SetManualPeer(target);
            steamBoundPeerHandle.Bind(target);
            DropDeferredPacketsFrom(old);

            if (sessionStarted && recoveryRuntimeEnabled) ResetCurrentClientForReconnect();
            else ResetUnstartedClientForRebind();
            return true;
        }

        // Without a recoverable run, reset only link/peer state; do not acquire recovery protection.
        private void ResetUnstartedClientForRebind()
        {
            CancelLocalClone();
            peers.Clear();
            foreach (int slot in new System.Collections.Generic.List<int>(remotePlayers.Keys)) RemoveRemotePlayer(slot);
            ClearGhosts();
            ResetMapTeleportPending();
            sessionAuthority.ReleaseSlot();
            rosterAnnouncements.InvalidateReceivedRoster();
            connectionState.SetSinceLastRx(PeerTimeout);
            runIdentityHello.RequestImmediateHello();
            connectionState.SetLinkWithError(LinkState.Connecting, "");
        }

        private void DrawRecoveryNotice()
        {
            if (!recoveryRuntimeEnabled || !IsClient || !sessionStarted
                || (!ClientRecoveryBlocked && string.IsNullOrEmpty(recoveryError))) return;
            string message = !string.IsNullOrEmpty(recoveryError) ? recoveryError
                : clientHostResumeRequired ? MenuText("RESTORING HOST CHECKPOINT", "\u6b63\u5728\u6062\u590d\u4e3b\u673a\u68c0\u67e5\u70b9")
                : clientRecoveryRequired ? MenuText("RESTORING PLAYER STATE", "\u6b63\u5728\u6062\u590d\u89d2\u8272")
                : MenuText("RECONNECTING TO HOST", "\u6b63\u5728\u91cd\u8fde\u4e3b\u673a");
            // P5-27：本横幅与主机检查点横幅靠固定数值分层，两者必须乘**同一系数**：
            // 本条 top=32×s、高 62×s（底 94×s），检查点 top=100×s + 高 44×s，间隙恒为 6×s ≥ 6px，高分辨率下不会重叠。
            float scale = HudScale();
            float width = Mathf.Min(520f * scale, Screen.width - 32f * scale);
            float top = 32f * scale;
            UiSkin.DrawBanner(UiSkin.BannerRect(Screen.width * 0.5f, top, width, 62f * scale), message,
                Mathf.Max(16, Mathf.RoundToInt(16f * scale)));
        }
    }
}
