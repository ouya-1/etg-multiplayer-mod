#if !ETGM_DIFFICULTY_OFFLINE_TEST
using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int SeedFloorStride = 7919; // derive(floor) = hostSeed + floor*stride

        private sealed class CurrentRoomSealSnapshotCore
        {
            private bool currentRoomSealed;

            public bool TryAcceptHostSeal(bool sealedNow)
            {
                if (currentRoomSealed == sealedNow) return false;
                currentRoomSealed = sealedNow;
                return true;
            }

            public void ReadBackNativeRoom(RoomHandler room)
            {
                currentRoomSealed = room != null && room.IsSealed;
            }

            public void ClearOnEnemyReset()
            {
                currentRoomSealed = false;
            }
        }

        private readonly CurrentRoomSealSnapshotCore currentRoomSealSnapshot = new CurrentRoomSealSnapshotCore();

        public static bool ClientHasNoActiveEnemies(Dungeonator.RoomHandler __instance,
            Dungeonator.RoomHandler.ActiveEnemyType __0, ref bool __result)
        {
            EtgMultiplayerPlugin inst = Instance;
            if (inst == null) return true;
            if (!inst.IsClient) return true; // host: run original detection
            NetworkRoom room;
            __result = inst.networkRooms.TryGetValue(NetworkRoomKey(__instance.area.basePosition), out room)
                && (__0 == Dungeonator.RoomHandler.ActiveEnemyType.RoomClear ? room.enemies > 0 : (room.flags & 4) != 0);
            return false;
        }

        public static void SealRoomPostfix(Dungeonator.RoomHandler __instance)
        {
            EtgMultiplayerPlugin inst = Instance;
            if (inst != null) inst.PublishNetworkRoom(__instance);
        }

        public static void UnsealRoomPostfix(Dungeonator.RoomHandler __instance, bool __runOriginal)
        {
            EtgMultiplayerPlugin inst = Instance;
            if (!__runOriginal || inst == null || !inst.hosting || !inst.sessionStarted) return;
            if (!__instance.IsSealed && __instance.npcSealState != RoomHandler.NPCSealState.SealAll)
                inst.SetRemoteEntryDoorSealed(__instance, false);
            inst.PublishNetworkRoom(__instance);
        }

        private void HandleRoomSeal(byte[] data)
        {
            if (IsClient && currentFloorDescriptor != null
                && (clientLoadingFloor != null || followLoadTimer >= 0f || pendingStartSeen))
            {
                floorArrival.QueueRoomSeal();
                pendingRoomSealed = data[6] == 1;
                return;
            }
            bool sealedNow = data[6] == 1;
            if (!currentRoomSealSnapshot.TryAcceptHostSeal(sealedNow)) return;
            try
            {
                GameManager gm = GameManager.Instance;
                Dungeonator.RoomHandler room = (gm != null && gm.PrimaryPlayer != null) ? gm.PrimaryPlayer.CurrentRoom : null;
                if (room != null)
                {
                    networkRoomLedger.BeginApply();
                    try { if (sealedNow) room.SealRoom(); else room.UnsealRoom(); }
                    finally { networkRoomLedger.RestoreApply(false); }
                }
                LogBoth("Host " + (sealedNow ? "SEALED" : "UNSEALED") + " the room - following.");
            }
            catch (Exception e) { LogBoth("room seal apply failed: " + e.Message); }
        }

        // F.130 判据（结构信号，不是"某种情况下不会发生"的假设，也不比字符串）：
        // 原生 GameManager 只有两条"我这次要回 Breach（选人界面／主菜单）"的路径，它们各自在
        // 调用 LoadNextLevel() 之前把对应标志置位：
        //   ① LoadCharacterSelect(unloadGameData, doMainMenu)（decompiled/GameManager.cs:1794-1814）
        //      置 IsReturningToBreach = true（同文件 1801/1808），再 SetNextLevelIndex(0)（1811）
        //      并调用 LoadNextLevel()（1813）。层末电梯房保存按钮走的就是这条：
        //      ElevatorDepartureController.cs:252 `DelayedLoadCharacterSelect(delay, true, true)`
        //      （同一个函数里 250 行就是 `GameManager.DoMidgameSave`）；同一入口还有 CrestDoorController.cs:133、
        //      HellDragZoneController.cs:138、SecretFloorInteractableController.cs:185、
        //      暂停菜单的原生退出 PauseMenuController.cs:562。
        //   ② ReturnToFoyer()（decompiled/GameManager.cs:1377-1401）置
        //      IsReturningToFoyerWithPlayer = true（1383）后调用 LoadNextLevel()（1400）；
        //      入口是 ElevatorDepartureController.cs:300-302 的 ReturnToFoyerWithNewInstance 分支
        //      与 FoyerGungeonDoor.cs:110。
        // 这两个标志都只在"本次 LoadNextLevel 就是回 Breach"的窗口内为真：
        //   IsReturningToBreach 只由 LoadCharacterSelect 置位，且只由 IsLoadingLevel=false 清除
        //   （GameManager.cs:423-436），而回 Breach 的装载必然经过 LoadNextLevelAsync_CR 的
        //   IsLoadingLevel = false（2102）或 LoadLevelByIndex 的（1939）；
        //   IsReturningToFoyerWithPlayer 由 Dungeon.PlacePlayerInRoom 在 Breach 里放人时清除
        //   （decompiled/Dungeonator/Dungeon.cs:1777），即同一次装载内。
        // 真正的团队换层（ExitController.cs:45、ElevatorDepartureController.cs:333 的下潜分支、
        // FoyerGungeonDoor.cs:122、Chest.cs:1123 传送、PlayerController.cs:3929 克隆死亡等）走的都是
        // "正常下一层"索引，这两个标志一次都不会为真 ⇒ 判据不会误伤换层。
        // 只读 GameManager 的两个静态标志：hook 挂在 GameManager 的实例方法上，走到这里时
        // GameManager 类型必然已初始化（且没有 GameManager 时两个标志本来就是 false），
        // 因此不需要 HasInstance 守卫；也正因为只读静态标志，这个判据可以离线断言。
        internal static string NativeBreachReturnSignal()
        {
            if (GameManager.IsReturningToBreach) return "IsReturningToBreach";
            if (GameManager.IsReturningToFoyerWithPlayer) return "IsReturningToFoyerWithPlayer";
            return null;
        }

        public static bool LoadNextLevelHook(ref bool __state)
        {
            EtgMultiplayerPlugin inst = Instance;
            // F.130：回 Breach 的那次 LoadNextLevel 不是团队换层，绝不能被接管——主机接管会起
            // 检查点屏障（四端 loading=True 永久卡死），客户端接管会把原生流程整个挡掉。
            string breachReturn = NativeBreachReturnSignal();
            if (breachReturn != null)
            {
                if (inst != null)
                {
                    if (!inst.FlushRecoveryWrites(true, true)) inst.LogBoth("Recovery Breach return flush incomplete; previous durable state retained.");
                    inst.LogBoth("LoadNextLevel passed through: native return to the Breach (" + breachReturn + ").");
                }
                return true;
            }
            if (inst != null && inst.IsClient && inst.sessionStarted && !inst.followingHostLoad) return false;
            if (inst != null && inst.IsClient && inst.coordinatedRestart && inst.clientLoadingFloor != null)
                inst.InitializeSeed(inst.clientLoadingFloor.seed);
            if (inst != null && inst.hosting && !inst.IsClient && inst.sessionStarted && inst.floorArrival.NativeLoadDepth == 0)
            {
                if (inst.hostFloorLoading) return false;
                if (inst.TryBeginHostCheckpoint(inst.DescribeNativeDestination(null, true), true, null)) return false;
                inst.OnBeforeLoadNextLevel();
                inst.floorArrival.EnterNativeLoad();
                __state = true;
            }
            return true;
        }

        public static void LoadNextLevelPostfix(bool __state)
        {
            EtgMultiplayerPlugin inst = Instance;
            if (inst != null)
            {
                if (__state || inst.followingHostLoad) inst.OnAfterLoadNextLevel();
            }
        }

        public static bool FoyerProcessPlayerEnteredPrefix(PlayerController p)
        {
            EtgMultiplayerPlugin inst = Instance;
            if (inst != null && inst.sessionStarted && GameManager.HasInstance && GameManager.Instance != null
                && (!GameManager.Instance.IsFoyer || GameManager.Instance.IsLoadingLevel))
            {
                return false;
            }
            return true;
        }

        internal int UnlockDepartedFoyerGuns(GameManager gm, bool onlyIfLocked = false)
        {
            if (gm == null || gm.AllPlayers == null) return 0;
            int unlocked = 0;
            for (int i = 0; i < gm.AllPlayers.Length; i++)
            {
                PlayerController p = gm.AllPlayers[i];
                if (p == null || p.inventory == null) continue;
                if (onlyIfLocked && !p.inventory.ForceNoGun) continue;
                p.inventory.ForceNoGun = false;
                List<Gun> allGuns = p.inventory.AllGuns;
                Gun current = p.CurrentGun;
                if (current == null && allGuns != null && allGuns.Count > 0)
                {
                    p.inventory.ChangeGun(1, false, true);
                    current = p.CurrentGun;
                }
                if (allGuns != null)
                {
                    for (int g = 0; g < allGuns.Count; g++)
                    {
                        Gun gun = allGuns[g];
                        if (gun == null) continue;
                        bool shouldBeActive = gun == current
                            || (p.inventory.DualWielding && gun == p.CurrentSecondaryGun);
                        gun.gameObject.SetActive(shouldBeActive);
                    }
                }
                else if (current != null)
                {
                    current.gameObject.SetActive(true);
                }
                p.ProcessHandAttachment();
                p.ClearOverrideShader();
                p.AlternateCostumeLibrary = null;
                if (GameUIRoot.HasInstance && GameUIRoot.Instance != null && current != null
                    && p.healthHaver != null && !p.healthHaver.IsDead)
                {
                    GameUIRoot.Instance.UpdateGunData(p.inventory, 0, p);
                }
                unlocked++;
            }
            return unlocked;
        }

        partial void CheckClientPlayerReadyForFloorLoad(PlayerController player, ref bool ready)
        {
            if (player == null || player.inventory == null) ready = false;
        }

        partial void OnClientFloorNativeReady(GameManager gm)
        {
            BeginFadeOutSequentialPastTransitionOverlay(true);
            if (gm == null || gm.IsFoyer || gm.CurrentLevelOverrideState == GameManager.LevelOverrideState.FOYER)
                return;
            int lateUnlocked = UnlockDepartedFoyerGuns(gm, true);
            if (lateUnlocked > 0)
                LogBoth("MIDRUN-GUN-UNLOCK: post-load ForceNoGun cleared for " + lateUnlocked + " player(s).");
        }

        // the normal exit-from-foyer flow (Foyer.OnDepartedFoyer) clears the
        // foyer flag and re-arms every player; calling LoadNextLevel directly
        // skips it, leaving guns force-disabled in the dungeon
        internal void OnAfterLoadNextLevel()
        {
            if (!sessionStarted) return;
            if (IsClient && !followingHostLoad) return;
            try
            {
                GameManager gm = GameManager.Instance;
                if (gm == null) return;
                ClearStalePlayerSupportingPlatforms(gm, null, true);
                if (!gm.IsFoyer) return;
                gm.IsFoyer = false;
                int unlocked = UnlockDepartedFoyerGuns(gm, false);
                LogBoth("Departed foyer - guns unlocked for " + unlocked + " player(s).");
            }
            catch (Exception e) { LogBoth("DepartFoyer failed: " + e.Message); }
        }

        private void InitializeSeed(int seed)
        {
            try { OpenGenerationDiag(); }
            catch (Exception e) { LogBoth("GEN-DIAG open failed: " + e.Message); }
            try { GameManager.Instance.InitializeForRunWithSeed(seed); }
            catch (Exception e) { LogBoth("Seed init failed: " + e.Message); }
        }

        private static int DerivedSeed(int baseSeed, int floor)
        {
            return (baseSeed + floor * SeedFloorStride) & 0x7FFFFFFF;
        }

        // R2 recovery barrier (plan 3.3): the stage machine plus the provider
        // that reports whether this process has really finished installing the
        // current baseline.  R3+ register their own domains (inventory/income,
        // goop, effects, life) on the same object.
        private void BeginRecoveryBarrier(string reason, ushort floor)
        {
            WireSessionKey session = new WireSessionKey(wireSessionId, sessionEpoch);
            if (recoveryReadiness.ProviderCount == 0)
            {
                recoveryReadiness.Register(new RecoveryHandshakeProvider(RecoveryBaselineReady));
                // R3 domains: the income watermark and the live-coin set (with
                // its cut) are installed by one baseline, and each domain reports
                // its own install so "Ready" cannot be a player count or a timer.
                recoveryReadiness.Register(new IncomeDomainProvider(this, "income"));
                recoveryReadiness.Register(new IncomeDomainProvider(this, "live-coins"));
            }
            if (!session.IsValid || floor == 0)
            {
                recoveryReadiness.Suspend("waiting-floor");
                return;
            }
            recoveryReadiness.Bind(session, runId == Guid.Empty ? participantId : runId, IncomeBranch(), floor,
                localOriginBinding);
            LogBoth("Recovery barrier bound (" + reason + "): " + recoveryReadiness.Describe());
        }

        private bool RecoveryNamespaceMatches(RecoveryBaseline baseline)
        {
            return baseline.IsValid && baseline.RunId == (runId == Guid.Empty ? participantId : runId)
                && baseline.WireSessionId == wireSessionId && baseline.SessionEpoch == sessionEpoch
                && baseline.OriginBinding == localOriginBinding && baseline.BranchId == IncomeBranch()
                && baseline.Floor == (IsClient ? myFloor : hostFloorCounter);
        }

        private bool RecoveryBaselineReady(RecoveryBaseline baseline)
        {
            if (!sessionStarted || !RecoveryNamespaceMatches(baseline)) return false;
            if (!hosting) return mySlot > 0 && sinceLastRx <= 2f
                && !clientRecoveryRequired && !clientHostResumeRequired
                && !pendingStartSeen && followLoadTimer < 0f && clientLoadingFloor == null
                && ExplicitFloorRecoveryReady();
            // The host owns the authoritative state: it has no client-side
            // installation to wait for.  R3+ replace this with the per-domain
            // reports (inventory/income, world coins) of the receiving peers.
            return true;
        }

        private void TickRecoveryBarrier()
        {
            if (recoveryReadiness.Stage == RecoveryStage.Disposed) return;
            WireSessionKey session = new WireSessionKey(wireSessionId, sessionEpoch);
            int floor = IsClient ? myFloor : hostFloorCounter;
            if (!sessionStarted || !session.IsValid || floor <= 0 || floor > ushort.MaxValue)
            {
                if (!RecoveryStage.IsFailure(recoveryReadiness.Stage))
                    recoveryReadiness.Suspend("waiting-floor");
                return;
            }
            if (!RecoveryNamespaceMatches(recoveryReadiness.Current)
                || recoveryReadiness.LastReason == "suspended:waiting-floor")
                BeginRecoveryBarrier("tick-namespace", (ushort)floor);
            if (recoveryReadiness.Stage == RecoveryStage.LoadingFloor)
            {
                RecoveryBaseline baseline = recoveryReadiness.Current;
                baseline.InventoryRevision = (uint)currencyState.incomeLedger.CommitSeq;
                baseline.ContentHash = (uint)hostSeed;
                recoveryReadiness.BeginStaging(baseline);
                if (recoveryReadiness.BeginInstalling())
                    recoveryReadiness.TryPublish(baseline);
            }
            if (recoveryReadiness.Stage == RecoveryStage.CatchingUp) recoveryReadiness.Evaluate();
        }

        private void StartSession(bool nativeRestart = false)
        {
            EndHostCheckpoint();
            ClearHostChestCarries();
            byte startingMembers = lobbyMembers;
            GameManager gm = GameManager.Instance;
            int baseSeed = 0;
            try { if (gm != null) baseSeed = gm.CurrentRunSeed; } catch { }
            if (baseSeed == 0) baseSeed = Environment.TickCount & 0x7FFFFFFF;
            if (baseSeed <= 0) baseSeed &= 0x7FFFFFFF;

            sessionFloorFollow.AdoptHostSeed(baseSeed);
            sessionAuthority.InstallEpoch(NextSessionEpoch(sessionEpoch, unchecked((uint)Environment.TickCount)));
            // R2: a new run is a new branch.  The wire session is ensured (a
            // host that opened its lobby before the run keeps the session it is
            // already advertising, so live peers are not invalidated mid-flight;
            // a new host process mints a new one).
            EnsureWireSession();
            runIdentityHello.BindGameplayRun(this);
            gameplayRunBranchIdentity.Clear();
            BeginRecoveryBarrier("session-start", 1);
            TickRecoveryBarrier();
            hostCommittedRecoveryJournals.Clear();
            ResetParticipantRun();
            ResetCombatSession();
            RunDifficultyRules startingRules = lockedRunDifficultyRules;
            ResetFloorDescriptors();
            if (nativeRestart)
            {
                // ResetParticipantRun rebuilt reservations from the remaining connections.
                startingMembers = LobbySeatReservationMask();
                LockRunDifficultyOnSessionStart(FoyerLobbyRules.Count(startingMembers));
            }
            else runFloorDifficulty.RestoreRun(startingRules);
            LockOrGetFloorDifficulty(sessionEpoch, 1u);
            ClearTimedOutFloorGate();
            floorArrival.OpenHostLobby(startingMembers, Time.unscaledTime);
            sessionAuthority.ResetHostFloorCounter();
            ResetSharedKeysForNewRun();
            ResetBlankBossCapForNewRun();
            EnsureHostDeathHooks();
            sessionAuthority.PublishSessionStart();
            lobbyReadiness.EnterSession();
            sessionAuthority.ResetLocalFloor();
            ResetHeartStorageSession();
            // R3: a new run starts a fresh income branch with all four wallets at
            // zero.  Only a checkpoint continuation carries a ledger forward, and
            // it does so as a *new* branch so rolled-back income cannot return.
            ResetIncomeState();
            // The host owns the branch: it starts the run's income namespace at
            // zero.  A client adopts the host's branch from the baseline instead
            // (see AcceptSessionControl), because a per-process branch would be a
            // different namespace and every commit would be refused.
            if (!IsClient) InstallLocalIncomeBaseline(0UL, 0L);
            if (gm != null && !nativeRestart)
            {
                gm.CurrentGameMode = GameManager.GameMode.NORMAL;
                gm.LastShortcutFloorLoaded = 0;
                gm.IsLoadingFirstShortcutFloor = false;
                gm.SetNextLevelIndex(1);
            }
            LogBoth("Session START. hostSeed=" + hostSeed + " - requesting first floor...");

            int seed = DerivedSeed(hostSeed, 1);
            try
            {
                if (gm != null) gm.InitializeForRunWithSeed(seed);
            }
            catch (Exception e) { LogBoth("Seed init failed: " + e.Message); }
            sessionFloorFollow.ScheduleHostStart(nativeRestart || foyerRushFrozen);
        }

        // 2026-09-19（用户实机报"同种子但两侧地图不同"）：每次真正进入一层时，四个端各打一行
        // 布局指纹。项目里早就有 `CheckpointLayoutHash`（房间基点/尺寸/类别/名字的哈希），
        // 但它只用于主机续局校验——**从来没有在正常开局时跨端比对过**，所以这个缺陷躲过了
        // 全部四端回归。这一行让"布局是否一致"变成可 diff 的读数，而不是靠人眼比地图。
        private sealed class ModSessionFloorBridgeTailState
        {
            internal int floorFingerprintLogged = -1;
            internal uint floorFingerprintLastHash;
            internal int floorFingerprintLines;
            internal int floorFingerprintRoomCount;
            internal int floorFingerprintDungeonId;
            internal float nextFloorFingerprintCheck;
        }
        private readonly ModSessionFloorBridgeTailState modSessionFloorBridgeTailState = new ModSessionFloorBridgeTailState();

        private void LogFloorFingerprint()
        {
            if (!sessionStarted) return;
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.IsLoadingLevel || gm.Dungeon == null
                || gm.Dungeon.data == null || gm.Dungeon.data.rooms == null
                || gm.Dungeon.data.rooms.Count == 0) return;
            int floor = IsClient ? myFloor : hostFloorCounter;
            if (floor <= 0) return;
            DungeonData data = gm.Dungeon.data;
            int dungeonId = gm.Dungeon.GetInstanceID();
            bool newFloor = floor != modSessionFloorBridgeTailState.floorFingerprintLogged || dungeonId != modSessionFloorBridgeTailState.floorFingerprintDungeonId;
            float now = Time.realtimeSinceStartup;
            if (!newFloor && (modSessionFloorBridgeTailState.floorFingerprintLines >= 8 ||
                (data.rooms.Count == modSessionFloorBridgeTailState.floorFingerprintRoomCount && now < modSessionFloorBridgeTailState.nextFloorFingerprintCheck))) return;
            modSessionFloorBridgeTailState.floorFingerprintRoomCount = data.rooms.Count;
            modSessionFloorBridgeTailState.nextFloorFingerprintCheck = now + 2f;
            long hashHeapStart = 0L;
            long hashStart = tickSectionAllocEnabled ? TickSectionBegin(out hashHeapStart) : 0L;
            uint hash = CheckpointLayoutHash();
            if (tickSectionAllocEnabled) TickSectionEnd(TickAllocSlotCheckpointLayoutHash, hashStart, hashHeapStart);
            if (newFloor)
            {
                modSessionFloorBridgeTailState.floorFingerprintDungeonId = dungeonId;
                modSessionFloorBridgeTailState.floorFingerprintLogged = floor;
                modSessionFloorBridgeTailState.floorFingerprintLines = 0;
            }
            else if (hash == modSessionFloorBridgeTailState.floorFingerprintLastHash) return;
            modSessionFloorBridgeTailState.floorFingerprintLastHash = hash;
            modSessionFloorBridgeTailState.floorFingerprintLines++;
            int index = 0;
            try
            {
                FieldInfo field = AccessTools.Field(typeof(GameManager), "nextLevelIndex");
                if (field != null) index = (int)field.GetValue(gm);
            }
            catch (Exception) { }
            LogBoth("FLOOR-FINGERPRINT end=" + (IsClient ? "client" : "host") + " floor=" + floor
                + " scene=" + (currentFloorDescriptor == null ? "?" : currentFloorDescriptor.scene)
                + " seed=" + (currentFloorDescriptor == null ? 0 : currentFloorDescriptor.seed)
                + " index=" + index + " foyer=" + (gm.IsFoyer ? 1 : 0)
                + " loading=" + (IsClient ? (clientLoadingFloor != null ? 1 : 0) : (hostFloorLoading ? 1 : 0))
                + " rooms=" + gm.Dungeon.data.rooms.Count
                + " layout=" + hash.ToString("X8"));
        }

        private void TickSession(float dt)
        {
            LogFloorFingerprint();
            TickGenerationDiag();
            // 主机权威生成输入：本层快照的循环轮发（丢包靠下一圈补）。
            TickGenAuthorityBroadcast();
            // P4-1（D17）调试开关：夹具无法通过存档开 Turbo，显式打开时每帧维持该标志，
            // 让 ebs= diag 能读到带 Turbo 的有效敌人子弹速度倍率。默认关，无副作用。
            if (cfgDebugForceTurbo != null && cfgDebugForceTurbo.Value)
            {
                try
                {
                    GameStatsManager stats = GameStatsManager.Instance;
                    if (stats != null && !stats.isTurboMode)
                    {
                        stats.isTurboMode = true;
                        turboForceApplied++;
                    }
                }
                catch (Exception) { }
            }
            TickExplicitFloor(dt);            if (IsClient && currentFloorDescriptor != null) return;
            if (startLoadTimer >= 0f)
            {
                sessionFloorFollow.TickStartDelay(dt);
                GameManager gm = GameManager.Instance;
                if (startLoadTimer <= 0f && gm != null && gm.PrimaryPlayer != null && !gm.IsLoadingLevel)
                {
                    sessionFloorFollow.FinishStartLoad();
                    try { gm.LoadNextLevel(); }
                    catch (Exception e) { LogCritical("Start load failed: " + e); }
                }
            }
            if (followLoadTimer >= 0f)
            {
                sessionFloorFollow.TickLegacyFollowDelay(dt);
                GameManager gm = GameManager.Instance;
                if (followLoadTimer <= 0f && gm != null && gm.PrimaryPlayer != null && !gm.IsLoadingLevel)
                {
                    sessionFloorFollow.CloseFollowWindow();
                    sessionAdmission.BeginHostFloorLoad();
                    try { gm.LoadNextLevel(); }
                    catch (Exception e) { LogCritical("Follow load failed: " + e); }
                    finally { sessionAdmission.EndHostFloorLoad(); }
                }
            }

            // client: session start arrived while we were not in the foyer yet
            if (pendingStartSeen && HasManualPeer && startLoadTimer < 0f && followLoadTimer < 0f)
            {
                GameManager gm = GameManager.Instance;
                if (gm != null && gm.PrimaryPlayer != null && !gm.IsLoadingLevel)
                {
                    sessionFloorFollow.ClaimPendingFloor(myFloor);
                    LogBoth("Entering foyer detected - joining floor " + myFloor + " (seed " + sessionSeedCache + ")");
                    InitializeSeed(sessionSeedCache);
                    sessionFloorFollow.ScheduleFollowRetry();
                }
            }
        }

        private void InvalidateRemoteFloorPosition()
        {
            Peer host;
            if (IsClient && remotePlayers.TryGetValue(0, out host))
            {
                host.hasPos = false;
                host.lastPacketTime = -99f;
                LogPoseAvailability(host, false, "invalidate-floor",
                    host.poseGate.Watermark.HasPoseSeq ? host.poseGate.Watermark.PoseSeq : 0u);
            }
        }

        // 离会的**本地**清理（不碰 UI、不碰 Steam runtime、不碰原生流程）：暂停菜单退出、
        // 主机下发 leave（`HandleRemoteLeave`）、以及规格 B 的原生"保存并退出"三条路**共用这一份**——
        // 清理序列只有一处，不会再漂。调用者各自负责：落盘、通知对端、Steam teardown、linkError 文案、UI 去向。
        private void ResetLocalSessionState()
        {
            stateCoalescer.Clear();
            personalGunSelectSources.Clear();
            peerFloorMismatchSince.Clear();
            RetireSessionRecovery();
            ClearHostChestCarries();
            CloseCrestConversation(crestConversation);
            TickNpcResponses(true);
            TickNpcConversationLocks(true);
            ResetNpcContributions();
            ResetNpcGunActions();
            ResetNpcShopRecovery();
            ResetNpcWinchesterGames();
            ResetCombatSession();
            ClearEnemies();
            ResetFloorDescriptors();
            ClearTimedOutFloorGate();
            hostCommittedRecoveryJournals.Clear();
            ResetSequentialPastQueue();
            ClearPeerState();
            ClearManualPeer();
            PastSceneVisual.ClearShaderCache();
            wireAdmission.Leave();
            ResetGoopWireSession();
            ResetIdentityAnnouncements();
            sessionAuthority.LeaveSessionFlags();
            runIdentityHello.LeaveRun();
            ResetSharedKeysForNewRun();
            ResetBlankBossCapForNewRun();
            OnCultistSessionLeftInFoyer();
            ResetIncomeState();
            ResetHeartStorageSession();
            RefreshHuntProgressRun();
            RefreshEnemyKillProgressRun();
            RefreshBossFlagProgressRun();
            sessionAuthority.ClearFloors();
            sessionFloorFollow.CancelPendingLoads();
            sessionAuthority.ReleaseSlot();
            connectionState.SetSinceLastRx(999f);
            connectionState.SetLink(listenFailed ? LinkState.Idle : LinkState.Listening);
            // 规格 B：离开后本端不再属于任何会话 ⇒ 解除"原生保存退出"的停发表决（新会话可以正常收发）。
            sessionFloorFollow.ReleaseNativeLeave();
            nativeSessionExitTeardownPending = false;
            RotateConnectionProcessId("reset-local-session");
        }

        // 规格 B（用户裁定 2026-09-20）：联机中途"保存并退出"= 离开会话。
        // 原生把这次装载标成 `IsReturningToBreach`（`GameManager.LoadCharacterSelect` 置位；
        // 入口含层末电梯房的保存按钮 `DelayedLoadCharacterSelect`、暂停菜单的原生退出、Crest 门等）
        // 就是那条路 ⇒ 本端从此不属于这一局：给对端发一条 `MsgLeaveSession`（客户端 → 主机；
        // 主机 → 每个已分配槽位），并置 `localSessionLeftNatively` ⇒ **停止一切发送**（姿态与心跳）。
        // 为什么"停心跳"才是关键：保存退出的客户端会停在选人界面，而它的心跳仍按 10Hz 发 ⇒
        // 主机**永远**不判超时（`PeerTimeout` 8s）⇒ 依赖"全员在场"的电梯出口闸门**永久阻塞**。
        // 停发之后即使那条 leave 包丢了，最迟 8s 主机也会走同一条清理路径（`TickPeerMaintenance`
        // 的超时分支）——这也正是主机侧收 `MsgLeaveSession` 要复用的那一条路径。
        // `IsReturningToFoyerWithPlayer`（`ReturnToFoyer`：本局结束回大厅）**不是**离开，按裁定不动
        // （否则"本局结束即被踢出会话"，还会污染 `P5-29` 的重连判定）。
        //
        // 第 24 轮（用户裁定 Q1–Q6）：上面这套"发 leave + 停发"只是**离开的一半**，另一半在主机的
        // `HandlePeerLeaveRequest`：显式离开必须把该玩家从**名单/座位**移除并清掉按槽位的权威读数
        // （`ReleaseDepartedSeat`，见 `EtgMultiplayerSession.cs`），否则
        //   ① 本局此后每次换层的检查点都会因"上一名参与者离线"永久失败、
        //   ② 座位永远不被释放、③ 同一玩家回来时被判成"断线恢复"而不是"新加入"。
        // 停发本身也收口到了 `SendTo`（唯一发送出口）：`TickSend` 的闸门只管姿态/心跳那一路，
        // Hello/检查点/名字/血量各自的 tick 都会绕过它，会让主机认为离开者还活着并把它重新挂回名册。
        // 因此本方法的顺序是：**先发 leave（3 连发）→ 再置 `localSessionLeftNatively` → 再延迟清理**。
        internal void TickNativeSessionExit()
        {
            if (localSessionLeftNatively) return;
            if (!GameManager.HasInstance || !GameManager.IsReturningToBreach) return;
            if (!sessionStarted && !hosting && !HasManualPeer) return;   // 本来就没在会话里
            if (!FlushRecoveryWrites(true, true)) LogBoth("Recovery save-and-exit flush incomplete; previous durable state retained.");
            nativeSessionExitTeardownPending = true;
            byte[] leave = BuildPacket(MsgLeaveSession, 0, Vector3.zero);
            if (IsClient)
            {
                // Q7/M4（第 24 轮）：3 连发抵一次丢包；**停发投票在发完之后才置位**，
                // 因为 `SendTo` 现在是全部上行的唯一收口，先置位会把这条 leave 自己挡掉。
                int sent = 0;
                if (HasManualPeer)
                    for (int attempt = 0; attempt < NativeLeaveSendCount; attempt++)
                    {
                        SendTo(leave, manualPeer);
                        sent++;
                    }
                sessionFloorFollow.SilenceNativeLeave();
                LogBoth("Native save-and-exit (IsReturningToBreach): told the host we left (sends="
                    + sent + "); sends stop here.");
                return;
            }
            int told = 0;
            foreach (KeyValuePair<PeerHandle, Peer> kv in peers)
                if (kv.Value.assignedSlot > 0 && kv.Value.handle.IsValid)
                {
                    for (int send = 0; send < NativeLeaveSendCount; send++) SendTo(leave, kv.Key);
                    told++;
                }
            LogBoth("Native save-and-exit (IsReturningToBreach): session ended, MsgLeaveSession to "
                + told + " peer(s) x" + NativeLeaveSendCount + "; sends stop here.");
            // 第 24 轮（Q7/M4/M1）：停发投票置位放在两个分支的发送之后——`SendTo` 现在是全部上行的
            // 唯一收口（下方 `SendTo` 的首个闸门），先置位会把这条 leave 自己挡掉。这是本次唯一的
            // 行为顺序变化；`TickSend` 的早退闸门（原 `:4741`）保持原样。客户端分支在上面的 `return`
            // 之前已经置位，这里只补主机分支。
            sessionFloorFollow.SilenceNativeLeave();
        }

        // 规格 B 的**延迟**清理：上面的检测跑在原生装载过程中间，那一刻拆 mod 自己的状态
        // （敌人/尸体/楼层描述符/checkpoint 屏障）会与原生流程打架，所以只置待办标志，
        // 等"不在加载中"的时候再执行一次（同样的守卫写法见 `Update` 的菜单分支）。
        private void TickNativeSessionExitTeardown()
        {
            if (!nativeSessionExitTeardownPending) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm != null && (gm.IsLoadingLevel || Dungeonator.Dungeon.IsGenerating)) return;
            nativeSessionExitTeardownPending = false;
            LogBoth("Native save-and-exit: releasing multiplayer session state.");
            DumpFrameSeries();
            ReleaseRecoveryProtection();
            ResetLocalSessionState();
            SteamSessionTeardown("native-save-exit");
            connectionState.ClearLinkError();
        }

        // host-only: every descent derives this floor's seed and syncs clients.
        // Called by the Harmony prefix on GameManager.LoadNextLevel.
        internal void OnBeforeLoadNextLevel()
        {
            if (!hosting || !sessionStarted) return;
            FloorDescriptor destination = DescribeNativeDestination(null, true);
            if (destination != null) BeginHostFloor(destination);
        }

        internal void OnSessionStartPressed()
        {
            RequestLobbyStart();
        }
    }
}
#endif
