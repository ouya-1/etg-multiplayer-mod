using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace EtgMultiplayer
{
    // #23 诊断：模组自己到底常驻了多少东西。
    // 卡顿主体已经定位到托管堆（全量回收 140–190 ms，堆 172 MB → 1.2 GB），而当前 Boehm 构建
    // 没有任何可控参数（EtG_Data/Mono/EmbedRuntime/mono.dll 里没有 GC_FREE_SPACE_DIVISOR /
    // GC_INITIAL_HEAP_SIZE / GC_PRINT_STATS / MONO_GC_PARAMS 这些名字，getenv 路径也不存在），
    // 所以只剩一条路：把模组自己的常驻集合压下去。
    // 启用后按原采样周期统计插件直接集合和指定持有者的一级集合，只读 Count，不枚举元素，
    // 用来回答“1 GB 堆里有多少是本模组自己留着的”。ETGM_CACHE_CENSUS=1 时才输出。
    internal static class CacheCensusReporter
    {
        internal interface IHost : IEtgDiagnosticsSink
        {
            bool IsClient { get; }
        }

        private static readonly bool cacheCensusEnabled =
            Environment.GetEnvironmentVariable("ETGM_CACHE_CENSUS") == "1";
        private static CacheCensusPlan cacheCensusPlan;

        private sealed class CacheCensusPlan
        {
            internal readonly CacheCensusLeaf[] Statics;
            internal readonly CacheCensusLeaf[] Direct;
            internal readonly CacheCensusGroup[] Holders;

            internal CacheCensusPlan(CacheCensusLeaf[] statics, CacheCensusLeaf[] direct, CacheCensusGroup[] holders)
            {
                Statics = statics;
                Direct = direct;
                Holders = holders;
            }
        }

        private sealed class CacheCensusGroup
        {
            internal readonly FieldInfo Service;
            internal readonly FieldInfo Root;
            internal readonly CacheCensusLeaf[] Leaves;

            internal CacheCensusGroup(FieldInfo service, FieldInfo root, CacheCensusLeaf[] leaves)
            {
                Service = service;
                Root = root;
                Leaves = leaves;
            }
        }

        private sealed class CacheCensusLeaf
        {
            internal readonly FieldInfo Container;
            internal readonly FieldInfo Field;
            internal readonly string Label;
            internal readonly PropertyInfo Count;

            internal CacheCensusLeaf(FieldInfo field, string label, PropertyInfo count, FieldInfo container = null)
            {
                Container = container;
                Field = field;
                Label = label;
                Count = count;
            }
        }

        private sealed class CacheCensusIdentity : IEqualityComparer<object>
        {
            bool IEqualityComparer<object>.Equals(object x, object y)
            {
                return object.ReferenceEquals(x, y);
            }

            public int GetHashCode(object value)
            {
                return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value);
            }
        }

        internal static void LogCacheCensus(IHost host)
        {
            if (!cacheCensusEnabled) return;
            CacheCensusPlan plan = cacheCensusPlan;
            if (plan == null)
            {
                plan = BuildCacheCensusPlan();
                cacheCensusPlan = plan;
            }

            // 只缓存元数据。每轮重新取单例、根和集合；别名按静态、直接、一级的顺序归属。
            EtgMultiplayerPlugin self = EtgMultiplayerPlugin.Instance;
            var seen = new HashSet<object>(new CacheCensusIdentity());
            var rows = new List<KeyValuePair<string, int>>(plan.Statics.Length + plan.Direct.Length);
            long total = 0L;
            ReadCacheCensusLeaves(plan.Statics, null, seen, rows, ref total);
            if (self != null)
            {
                ReadCacheCensusLeaves(plan.Direct, self, seen, rows, ref total);
                foreach (CacheCensusGroup group in plan.Holders)
                {
                    object holder;
                    try
                    {
                        object owner = group.Service == null ? self : group.Service.GetValue(self);
                        if (owner == null) continue;
                        holder = group.Root.GetValue(owner);
                    }
                    catch (Exception) { continue; }
                    if (holder != null)
                        ReadCacheCensusLeaves(group.Leaves, holder, seen, rows, ref total);
                }
            }
            rows.Sort(delegate (KeyValuePair<string, int> a, KeyValuePair<string, int> b)
            {
                int order = b.Value.CompareTo(a.Value);
                return order != 0 ? order : StringComparer.Ordinal.Compare(a.Key, b.Key);
            });
            System.Text.StringBuilder sb = new System.Text.StringBuilder(320);
            sb.Append("CACHE-CENSUS role=").Append(host.IsClient ? "client" : "host")
              .Append(" heapMB=").Append((GC.GetTotalMemory(false) / 1048576L).ToString())
              .Append(" collections=").Append(rows.Count)
              .Append(" entries=").Append(total);
            for (int i = 0; i < rows.Count && i < 12 && rows[i].Value > 0; i++)
                sb.Append(" ").Append(rows[i].Key).Append('=').Append(rows[i].Value);
            host.LogBoth(sb.ToString());
        }

        private static void ReadCacheCensusLeaves(CacheCensusLeaf[] leaves, object owner,
            HashSet<object> seen, List<KeyValuePair<string, int>> rows, ref long total)
        {
            foreach (CacheCensusLeaf leaf in leaves)
            {
                int count;
                try
                {
                    object target = owner;
                    if (leaf.Container != null)
                    {
                        target = leaf.Container.GetValue(owner);
                        if (target == null) continue;
                    }
                    object value = leaf.Field.GetValue(target);
                    // object / 接口字段也可能挂数组或 Unity 实例，不能把缓冲区长度记成条目数。
                    if (value == null || value is Array || value is UnityEngine.Object) continue;
                    ICollection plain = value as ICollection;
                    if (plain == null && leaf.Count == null) continue;
                    if (!seen.Add(value)) continue;
                    count = plain != null ? plain.Count : (int)leaf.Count.GetValue(value, null);
                }
                catch (Exception) { continue; }
                if (count < 0) continue;
                total += count;
                rows.Add(new KeyValuePair<string, int>(leaf.Label, count));
            }
        }

        private static void AddCacheCensusLeaf(List<CacheCensusLeaf> leaves, FieldInfo field, string prefix)
        {
            Type type = field.FieldType;
            PropertyInfo count = null;
            if (!typeof(ICollection).IsAssignableFrom(type))
            {
                // HashSet<T> 和原有泛型计数器：仅缓存公开、无参、返回 int 的实例 getter。
                if (type.IsGenericType)
                {
                    try
                    {
                        count = type.GetProperty("Count", BindingFlags.Public | BindingFlags.Instance,
                            null, typeof(int), Type.EmptyTypes, null);
                    }
                    catch (AmbiguousMatchException) { return; }
                    if (count != null && count.GetGetMethod() == null) count = null;
                }
                if (count == null && type != typeof(object) && !type.IsInterface) return;
            }
            leaves.Add(new CacheCensusLeaf(field, prefix + "." + field.Name, count));
        }

        private static int CompareCacheCensusFields(FieldInfo a, FieldInfo b)
        {
            return StringComparer.Ordinal.Compare(a.Name, b.Name);
        }

        private static CacheCensusPlan BuildCacheCensusPlan()
        {
            // ec20eb53：冻结根字段名与声明类型全名；不按后缀、运行时类型或对象图自动扩展。
            var allowed = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "activeEffectsState", "EtgMultiplayer.EtgMultiplayerActiveEffectsState" },
                { "adrenalineTailState", "EtgMultiplayer.EtgMultiplayerPlugin+AdrenalineTailState" },
                { "audioCaptureTail", "EtgMultiplayer.EtgMultiplayerPlugin+AuthoredAudioCaptureTailState" },
                { "audioPlaybackTail", "EtgMultiplayer.AuthoredAudioPlaybackRuntime+AuthoredAudioPlaybackTailState" },
                { "authoredAudioTransportState", "EtgMultiplayer.EtgMultiplayerPlugin+AuthoredAudioTransportState" },
                { "babyDragunState", "EtgMultiplayer.EtgMultiplayerPlugin+BabyDragunState" },
                { "bashelliskDeathCaptureState", "EtgMultiplayer.EtgMultiplayerPlugin+BashelliskDeathCaptureState" },
                { "belloReactionTailState", "EtgMultiplayer.EtgMultiplayerPlugin+BelloReactionTailState" },
                { "blankBossCap", "EtgMultiplayer.BlankBossEncounterState" },
                { "blocknerState", "EtgMultiplayer.EtgMultiplayerPlugin+BlocknerState" },
                { "bloodthirstAccumulator", "EtgMultiplayer.EtgMultiplayerBloodthirstAccumulatorCore" },
                { "bossDialoguesState", "EtgMultiplayer.EtgMultiplayerPlugin+BossDialoguesState" },
                { "bossFlagProgressState", "EtgMultiplayer.EtgMultiplayerPlugin+BossFlagProgressState" },
                { "bossRushDrops", "EtgMultiplayer.EtgMultiplayerPlugin+BossRushDropsState" },
                { "bossSilentIntroTailState", "EtgMultiplayer.EtgMultiplayerPlugin+BossSilentIntroTailState" },
                { "bossesState", "EtgMultiplayer.EtgMultiplayerPlugin+BossesState" },
                { "browserUiDisplayState", "EtgMultiplayer.EtgMultiplayerPlugin+BrowserUiDisplayState" },
                { "bulletKingState", "EtgMultiplayer.EtgMultiplayerPlugin+BulletKingPresentationState" },
                { "cannonbalrogSmokeHostState", "EtgMultiplayer.EtgMultiplayerPlugin+CannonbalrogSmokeHostState" },
                { "cannonbalrogSmokeTransportState", "EtgMultiplayer.EtgMultiplayerPlugin+CannonbalrogSmokeTransportState" },
                { "challengeCircleTailState", "EtgMultiplayer.EtgMultiplayerPlugin+ChallengeCircleTailState" },
                { "challengePlaceablesTailState", "EtgMultiplayer.EtgMultiplayerPlugin+ChallengePlaceablesTailState" },
                { "challengeRoomCache", "EtgMultiplayer.EtgMultiplayerPlugin+ChallengeRoomCacheState" },
                { "chestCarryState", "EtgMultiplayer.EtgMultiplayerPlugin+ChestCarryState" },
                { "chestMimicFloor", "EtgMultiplayer.ChestMimicFloorCore" },
                { "childAnimState", "EtgMultiplayer.EtgMultiplayerPlugin+EnemyChildAnimatorState" },
                { "childAnimationState", "EtgMultiplayer.EtgMultiplayerPlugin+EnemyChildAnimationState" },
                { "childPoseState", "EtgMultiplayer.EtgMultiplayerPlugin+EnemyChildPoseState" },
                { "coinAttractLocalState", "EtgMultiplayer.EtgMultiplayerPlugin+CoinAttractLocalState" },
                { "combatState", "EtgMultiplayer.EtgMultiplayerPlugin+CombatState" },
                { "companionPetting", "EtgMultiplayer.EtgMultiplayerPlugin+CompanionPettingState" },
                { "companionsState", "EtgMultiplayer.EtgMultiplayerPlugin+CompanionsState" },
                { "compatChestReconnectTailState", "EtgMultiplayer.EtgMultiplayerPlugin+CompatChestReconnectTailState" },
                { "compatExploderState", "EtgMultiplayer.EtgMultiplayerPlugin+CompatExploderVfxState" },
                { "compatProjectileImpactReceiver", "EtgMultiplayer.CompatProjectileImpactVfxReceiverState" },
                { "compatProjectileImpactSender", "EtgMultiplayer.CompatProjectileImpactVfxSenderState" },
                { "conversationLockState", "EtgMultiplayer.EtgMultiplayerPlugin+ConversationLockState" },
                { "corpsesState", "EtgMultiplayer.EtgMultiplayerPlugin+CorpsesState" },
                { "crestBindings", "EtgMultiplayer.EtgMultiplayerCrestBindingCore" },
                { "crestStateTailState", "EtgMultiplayer.EtgMultiplayerPlugin+CrestStateTailState" },
                { "currencyState", "EtgMultiplayer.EtgMultiplayerCurrencyState" },
                { "customChestState", "EtgMultiplayer.EtgMultiplayerPlugin+CustomChestState" },
                { "daggerState", "EtgMultiplayer.EtgMultiplayerPlugin+DaggerState" },
                { "deathStreamState", "EtgMultiplayer.EtgMultiplayerPlugin+DeathStreamState" },
                { "deathSummaryPages", "EtgMultiplayer.EtgMultiplayerDeathSummaryPagesCore" },
                { "deathSummaryState", "EtgMultiplayer.EtgMultiplayerPlugin+DeathSummaryState" },
                { "demonWallDeathHostState", "EtgMultiplayer.EtgMultiplayerPlugin+DemonWallDeathHostState" },
                { "destroyAudio", "EtgMultiplayer.EtgMultiplayerPlugin+ProjectileDestroyAudioState" },
                { "doorLockState", "EtgMultiplayer.EtgMultiplayerPlugin+DoorLockState" },
                { "doorLordState", "EtgMultiplayer.EtgMultiplayerPlugin+DoorLordSceneState" },
                { "dragunIntroCaptureState", "EtgMultiplayer.EtgMultiplayerPlugin+DragunIntroCaptureState" },
                { "dragunIntroTransportState", "EtgMultiplayer.EtgMultiplayerPlugin+DragunIntroTransportState" },
                { "dropInfoState", "EtgMultiplayer.EtgMultiplayerPlugin+DropInfoPanelState" },
                { "dropInfoTextLocalState", "EtgMultiplayer.DropInfoToggleBinding+DropInfoTextLocalState" },
                { "duelState", "EtgMultiplayer.EtgMultiplayerPlugin+CoopPastDuelState" },
                { "enemyBeamHoldTailState", "EtgMultiplayer.EtgMultiplayerPlugin+EnemyBeamHoldTailState" },
                { "enemyDeathDropState", "EtgMultiplayer.EtgMultiplayerPlugin+EnemyDeathDropState" },
                { "enemyFormState", "EtgMultiplayer.EtgMultiplayerPlugin+EnemyFormState" },
                { "enemyHealthState", "EtgMultiplayer.EtgMultiplayerPlugin+EnemyHealthState" },
                { "enemyKillProgressTailState", "EtgMultiplayer.EtgMultiplayerPlugin+EnemyKillProgressTailState" },
                { "enemyLifecycleState", "EtgMultiplayer.EtgMultiplayerPlugin+EnemyLifecycleState" },
                { "enemyShardFxState", "EtgMultiplayer.EtgMultiplayerPlugin+EnemyShardFxState" },
                { "enemyStatusState", "EtgMultiplayer.EtgMultiplayerPlugin+EnemyStatusState" },
                { "environmentState", "EtgMultiplayer.EtgMultiplayerEnvironmentState" },
                { "exitsState", "EtgMultiplayer.EtgMultiplayerPlugin+ExitsState" },
                { "explosionState", "EtgMultiplayer.EtgMultiplayerPlugin+EnemyExplosionVisualsState" },
                { "fireplaceTailState", "EtgMultiplayer.EtgMultiplayerPlugin+FireplaceTailState" },
                { "foyerLobbyTailState", "EtgMultiplayer.EtgMultiplayerPlugin+FoyerLobbyTailState" },
                { "fuselierTrapsState", "EtgMultiplayer.EtgMultiplayerPlugin+FuselierTrapsState" },
                { "generationTraceTailState", "EtgMultiplayer.EtgMultiplayerPlugin+GenerationTraceTailState" },
                { "ghostCorpseState", "EtgMultiplayer.EtgMultiplayerPlugin+GhostCorpseState" },
                { "ghostShotState", "EtgMultiplayer.EtgMultiplayerPlugin+GhostShotState" },
                { "goopState", "EtgMultiplayer.EtgMultiplayerGoopState" },
                { "gripMasterBanishTailState", "EtgMultiplayer.EtgMultiplayerPlugin+GripMasterBanishTailState" },
                { "gullIntroTail", "EtgMultiplayer.EtgMultiplayerPlugin+GullIntroPresentationTailState" },
                { "gullOutroTailState", "EtgMultiplayer.EtgMultiplayerPlugin+GullOutroTailState" },
                { "gunChildTail", "EtgMultiplayer.EtgMultiplayerPlugin+GunChildPresentationTailState" },
                { "gunGoopIntent", "EtgMultiplayer.EtgMultiplayerPlugin+GunGoopIntentState" },
                { "gunSoulWorldState", "EtgMultiplayer.EtgMultiplayerPlugin+GunSoulWorldRecoveryState" },
                { "heartStorageLocalState", "EtgMultiplayer.EtgMultiplayerPlugin+HeartStorageLocalState" },
                { "helicopterDeathState", "EtgMultiplayer.EtgMultiplayerPlugin+HelicopterDeathState" },
                { "huntProgressTailState", "EtgMultiplayer.EtgMultiplayerPlugin+HuntProgressTailState" },
                { "impactCaptureTail", "EtgMultiplayer.EtgMultiplayerPlugin+AuthoredAudioPlayerImpactCaptureTailState" },
                { "instantSingleVisualState", "EtgMultiplayer.EtgMultiplayerPlugin+InstantSingleVisualState" },
                { "instantSlowTailState", "EtgMultiplayer.EtgMultiplayerPlugin+InstantSlowTailState" },
                { "jammedState", "EtgMultiplayer.EtgMultiplayerPlugin+JammedState" },
                { "keyConflictDisplay", "EtgMultiplayer.KeyConflictDisplayState" },
                { "kickableState", "EtgMultiplayer.EtgMultiplayerPlugin+KickableState" },
                { "laserState", "EtgMultiplayer.EtgMultiplayerPlugin+EnemyLaserSightsState" },
                { "lichCosmicsState", "EtgMultiplayer.EtgMultiplayerPlugin+LichCosmicsState" },
                { "lotjState", "EtgMultiplayer.EtgMultiplayerPlugin+LordOfTheJammedState" },
                { "meduziReplayCore", "EtgMultiplayer.MeduziReplayCore" },
                { "meduziVisualState", "EtgMultiplayer.EtgMultiplayerPlugin+MeduziVisualState" },
                { "meduziVisualsState", "EtgMultiplayer.EtgMultiplayerPlugin+MeduziProjectileVisualsState" },
                { "metersTailState", "EtgMultiplayer.EtgMultiplayerPlugin+MetersTailState" },
                { "midRunCatchUpState", "EtgMultiplayer.EtgMultiplayerMidRunCatchUpState" },
                { "mimicBeamState", "EtgMultiplayer.EtgMultiplayerPlugin+MimicBeamState" },
                { "mineCartSeatsState", "EtgMultiplayer.EtgMultiplayerPlugin+MineCartSeatsState" },
                { "mineCartState", "EtgMultiplayer.EtgMultiplayerPlugin+MineCartState" },
                { "mineFlayerTrailCaptureTailState", "EtgMultiplayer.EtgMultiplayerPlugin+MineFlayerTrailCaptureTailState" },
                { "mineFlayerTrailHostState", "EtgMultiplayer.EtgMultiplayerPlugin+MineFlayerTrailHostState" },
                { "minigameRuntime", "EtgMultiplayer.EtgMultiplayerPlugin+MinigameRuntimeState" },
                { "minimapDisplayState", "EtgMultiplayer.EtgMultiplayerPlugin+MinimapDisplayState" },
                { "minimapDockTooltipDisplayState", "EtgMultiplayer.EtgMultiplayerPlugin+MinimapDockTooltipDisplayState" },
                { "mirrorShatterCore", "EtgMultiplayer.EtgMultiplayerMirrorShatterCore" },
                { "movingHazardsState", "EtgMultiplayer.EtgMultiplayerPlugin+MovingHazardsState" },
                { "muncherCycles", "EtgMultiplayer.EtgMultiplayerPlugin+MuncherCyclesState" },
                { "nativeExplosionLifetime", "EtgMultiplayer.NativeExplosionLifetimeCore" },
                { "npcDoctorPresentationTail", "EtgMultiplayer.EtgMultiplayerPlugin+NpcDoctorPresentationTailState" },
                { "npcGunActionsTail", "EtgMultiplayer.EtgMultiplayerPlugin+NpcGunActionsTailState" },
                { "npcInteractionTail", "EtgMultiplayer.EtgMultiplayerPlugin+NpcInteractionTailState" },
                { "npcOxSourcesTail", "EtgMultiplayer.EtgMultiplayerPlugin+NpcOxSourcesTailState" },
                { "npcResponsesTail", "EtgMultiplayer.EtgMultiplayerPlugin+NpcResponsesTailState" },
                { "npcTradeStorageTail", "EtgMultiplayer.EtgMultiplayerPlugin+NpcTradeStorageTailState" },
                { "npcTutorialTail", "EtgMultiplayer.EtgMultiplayerPlugin+NpcTutorialTailState" },
                { "orbitalsCompanionsDotState", "EtgMultiplayer.EtgMultiplayerPlugin+OrbitalsCompanionsDotState" },
                { "partsState", "EtgMultiplayer.EtgMultiplayerPlugin+EnemySubPartsState" },
                { "pastState", "EtgMultiplayer.EtgMultiplayerPlugin+PastSceneState" },
                { "pendingBlankBossCap", "EtgMultiplayer.BlankBossEncounterState" },
                { "pickupsLocalState", "EtgMultiplayer.EtgMultiplayerPlugin+PickupsLocalState" },
                { "pitSweep", "EtgMultiplayer.EtgMultiplayerPlugin+PitSweepState" },
                { "pitSweepTransaction", "EtgMultiplayer.EtgMultiplayerPlugin+PitSweepTransactionState" },
                { "playerBurnBurstDisplayState", "EtgMultiplayer.EtgMultiplayerPlugin+PlayerBurnBurstDisplayState" },
                { "playerCardboardDisplayState", "EtgMultiplayer.EtgMultiplayerPlugin+PlayerCardboardDisplayState" },
                { "playerCigaretteTailState", "EtgMultiplayer.EtgMultiplayerPlugin+PlayerCigaretteTailState" },
                { "playerCosmicTailState", "EtgMultiplayer.EtgMultiplayerPlugin+PlayerCosmicTailState" },
                { "playerDownwellAfterImageDisplayState", "EtgMultiplayer.EtgMultiplayerPlugin+PlayerDownwellAfterImageDisplayState" },
                { "playerPresentationState", "EtgMultiplayer.PlayerPresentationRuntime+PlayerPresentationState" },
                { "playerRageFaceDisplayState", "EtgMultiplayer.EtgMultiplayerPlugin+PlayerRageFaceDisplayState" },
                { "playerShotsState", "EtgMultiplayer.EtgMultiplayerPlugin+PlayerShotsState" },
                { "profilerState", "EtgMultiplayer.EtgMultiplayerPlugin+ProfilerState" },
                { "projectileReflectionReplicasState", "EtgMultiplayer.EtgMultiplayerPlugin+ProjectileReflectionReplicasState" },
                { "projectilesState", "EtgMultiplayer.EtgMultiplayerProjectilesState" },
                { "ratBossRoomsState", "EtgMultiplayer.EtgMultiplayerPlugin+RatBossRoomsState" },
                { "ratMazeInputCore", "EtgMultiplayer.RatMazeInputCore" },
                { "ratMazeTailState", "EtgMultiplayer.EtgMultiplayerPlugin+RatMazeTailState" },
                { "ratRoomCacheState", "EtgMultiplayer.EtgMultiplayerPlugin+RatRoomCacheState" },
                { "ratTheftTailState", "EtgMultiplayer.EtgMultiplayerPlugin+RatTheftTailState" },
                { "reinforcementState", "EtgMultiplayer.EtgMultiplayerPlugin+ReinforcementVfxState" },
                { "rocketSyncTailState", "EtgMultiplayer.EtgMultiplayerPlugin+RocketSyncTailState" },
                { "roomPresentationState", "EtgMultiplayer.EtgMultiplayerPlugin+RoomPresentationState" },
                { "roomVisTail", "EtgMultiplayer.EtgMultiplayerPlugin+RoomVisibilityDiagnosticsTailState" },
                { "roomsState", "EtgMultiplayer.EtgMultiplayerPlugin+RoomsState" },
                { "scarfMeshDisplayState", "EtgMultiplayer.EtgMultiplayerPlugin+ScarfMeshDisplayState" },
                { "scoreboardState", "EtgMultiplayer.EtgMultiplayerPlugin+ScoreboardState" },
                { "seqPastState", "EtgMultiplayer.EtgMultiplayerPlugin+SequentialPastsState" },
                { "sharedKeysLocalState", "EtgMultiplayer.EtgMultiplayerPlugin+SharedKeysLocalState" },
                { "shrineTransactionsTail", "EtgMultiplayer.EtgMultiplayerPlugin+ShrineTransactionsTailState" },
                { "shrinesState", "EtgMultiplayer.EtgMultiplayerPlugin+ShrinesState" },
                { "spectreState", "EtgMultiplayer.EtgMultiplayerPlugin+SpectreState" },
                { "statsEquipmentPage", "EtgMultiplayer.EtgMultiplayerStatsEquipmentPageCore" },
                { "statsLocalState", "EtgMultiplayer.EtgMultiplayerPlugin+StatsLocalState" },
                { "statueEyeTailState", "EtgMultiplayer.EtgMultiplayerPlugin+StatueEyeTailState" },
                { "statueTrailTailState", "EtgMultiplayer.EtgMultiplayerPlugin+StatueTrailTailState" },
                { "statusCrystalsTailState", "EtgMultiplayer.EtgMultiplayerPlugin+StatusCrystalsTailState" },
                { "statusMorphKillSynergiesTailState", "EtgMultiplayer.EtgMultiplayerPlugin+StatusMorphKillSynergiesTailState" },
                { "steamBridgeState", "EtgMultiplayer.EtgMultiplayerPlugin+SteamBridgeState" },
                { "steamDirectoryTailState", "EtgMultiplayer.EtgMultiplayerPlugin+SteamDirectoryTailState" },
                { "talkingGunTailState", "EtgMultiplayer.EtgMultiplayerPlugin+TalkingGunTailState" },
                { "targetsState", "EtgMultiplayer.EtgMultiplayerPlugin+TargetsState" },
                { "trailsGoopCollisionFxTailState", "EtgMultiplayer.EtgMultiplayerPlugin+TrailsGoopCollisionFxTailState" },
                { "treadnaughtState", "EtgMultiplayer.EtgMultiplayerPlugin+TreadnaughtPresentationState" },
                { "vfxState", "EtgMultiplayer.EtgMultiplayerPlugin+EnemyVfxState" },
                { "visualState", "EtgMultiplayer.EtgMultiplayerPlugin+EnemyVisualsState" },
                { "vitalsLocalState", "EtgMultiplayer.EtgMultiplayerPlugin+VitalsLocalState" },
                { "weaponsState", "EtgMultiplayer.EtgMultiplayerWeaponsState" },
                { "worldCache", "EtgMultiplayer.EtgMultiplayerPlugin+WorldCacheState" },
                { "worldLootTail", "EtgMultiplayer.EtgMultiplayerPlugin+WorldLootTailState" }
            };

            const BindingFlags declared = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic;
            Type plugin = typeof(EtgMultiplayerPlugin);
            var statics = new List<CacheCensusLeaf>();
            var direct = new List<CacheCensusLeaf>();
            var holders = new List<CacheCensusGroup>();
            FieldInfo[] fields = plugin.GetFields(declared | BindingFlags.Static | BindingFlags.Instance);
            Array.Sort(fields, CompareCacheCensusFields);
            foreach (FieldInfo field in fields)
            {
                Type type = field.FieldType;
                if (type.IsArray || type == typeof(string) || type.IsPrimitive || type.IsEnum ||
                    typeof(Delegate).IsAssignableFrom(type) || typeof(UnityEngine.Object).IsAssignableFrom(type)) continue;
                if (field.IsStatic)
                {
                    AddCacheCensusLeaf(statics, field, field.DeclaringType.Name);
                    continue;
                }
                string nested = null;
                switch (field.Name)
                {
                    case "authoredPlayback": nested = "audioPlaybackTail"; break;
                    case "dropInfoBinding": nested = "dropInfoTextLocalState"; break;
                    case "playerPresentationRuntime": nested = "playerPresentationState"; break;
                }
                FieldInfo root = nested == null ? field : type.GetField(nested, declared | BindingFlags.Instance);
                if (root == null || (nested != null && root.FieldType.DeclaringType != type)) continue;
                string expected;
                if (!allowed.TryGetValue(root.Name, out expected))
                {
                    AddCacheCensusLeaf(direct, field, "instance");
                    continue;
                }
                type = root.FieldType;
                if (type.Assembly != plugin.Assembly || type.FullName != expected) continue;

                var leaves = new List<CacheCensusLeaf>();
                FieldInfo[] children = type.GetFields(declared | BindingFlags.Instance);
                Array.Sort(children, CompareCacheCensusFields);
                foreach (FieldInfo child in children)
                {
                    if (!child.FieldType.IsGenericType) continue;
                    Type definition = child.FieldType.GetGenericTypeDefinition();
                    if (definition != typeof(Dictionary<,>) && definition != typeof(List<>) &&
                        definition != typeof(HashSet<>) && definition != typeof(Queue<>) && definition != typeof(Stack<>) &&
                        !(root.Name == "explosionState" && child.Name == "pendingExplosionVisuals" &&
                          definition.Assembly == plugin.Assembly && definition.FullName == "EtgMultiplayer.PendingCreationQueue`2"))
                        continue;
                    AddCacheCensusLeaf(leaves, child, root.Name);
                }
                if (root.Name == "weaponsState")
                {
                    FieldInfo display = type.GetField("lifeOrb", declared | BindingFlags.Instance);
                    if (display != null && display.FieldType.Assembly == plugin.Assembly && display.FieldType.FullName == "EtgMultiplayer.RemoteLifeOrbDisplay")
                    {
                        FieldInfo orbs = display.FieldType.GetField("remoteLifeOrbStates", declared | BindingFlags.Instance);
                        if (orbs != null && orbs.FieldType.IsGenericType && orbs.FieldType.GetGenericTypeDefinition() == typeof(Dictionary<,>))
                        {
                            leaves.Add(new CacheCensusLeaf(orbs, root.Name + "." + orbs.Name, null, display));
                            leaves.Sort((left, right) => StringComparer.Ordinal.Compare(left.Label, right.Label));
                        }
                    }
                }
                holders.Add(new CacheCensusGroup(nested == null ? null : field, root, leaves.ToArray()));
            }
            holders.Sort((left, right) => CompareCacheCensusFields(left.Root, right.Root));
            return new CacheCensusPlan(statics.ToArray(), direct.ToArray(), holders.ToArray());
        }
    }
}
