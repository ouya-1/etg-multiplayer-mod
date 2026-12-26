using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using EtgMultiplayerMod;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class BossRevivalInvocationCore
        {
            private PlayerController bossRevivingPlayer;
            private IEnumerator bossRevival;

            internal PlayerController Player { get { return bossRevivingPlayer; } }
            internal IEnumerator Routine { get { return bossRevival; } }

            internal void BindAndCreateRoutine(EtgMultiplayerPlugin owner, PlayerController player)
            {
                bossRevivingPlayer = player;
                bossRevival = owner.RunBossRevival(bossRevivingPlayer);
            }

            internal void DetachRoutine() { bossRevival = null; }
            internal void ReleasePlayer() { bossRevivingPlayer = null; }
        }

        private readonly BossRevivalInvocationCore bossRevivalInvocation = new BossRevivalInvocationCore();
        private PlayerController bossRevivingPlayer { get { return bossRevivalInvocation.Player; } }
        private IEnumerator bossRevival { get { return bossRevivalInvocation.Routine; } }
        private IEnumerator bossNativeRevival;
        private bool bossRevivalAborted;

        private bool ProcessBossRoomRevival(RoomHandler room, bool commit)
        {
            if (IsClient || !hosting || !LocalVitalsReady() || settlementPending || settlementFinalized) return false;
            bool found = false;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if (!CoopSlotConnected(slot)) continue;
                CoopLife life = GetCoopLife(slot);
                if (!life.downed || life.deaths <= 0 || life.revivedDeaths >= life.deaths || life.reason == LifeReasonMidRunWait) continue;
                Peer remote;
                if (slot != 0 && (!remotePlayers.TryGetValue(slot, out remote) || remote.floor != hostFloorCounter)) continue;
                found = true;
                if (commit) CommitCoopRevival(slot, life.deaths, -1, hostFloorCounter, CoopRevivalKind.Boss);
            }
            return found;
        }

        public static RewardPedestal BossRevivalPedestalCreated(RewardPedestal pedestal, RoomHandler room)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && !plugin.IsClient)
                pedestal.ReturnCoopPlayerOnLand = plugin.ProcessBossRoomRevival(room, false);
            return pedestal;
        }

        public static bool BossPedestalReturnFlag(RewardPedestal pedestal)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return pedestal.ReturnCoopPlayerOnLand;
            if (!plugin.IsClient && pedestal.ReturnCoopPlayerOnLand)
            {
                plugin.ProcessBossRoomRevival(pedestal.GetAbsoluteParentRoom(), true);
                pedestal.ReturnCoopPlayerOnLand = false;
            }
            return false;
        }

        public static GameManager.GameType BossRevivalForgeGameType(GameManager.GameType native, RoomHandler room)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return native;
            plugin.ProcessBossRoomRevival(room, true);
            return GameManager.GameType.SINGLE_PLAYER;
        }

        public static IEnumerable<CodeInstruction> BossRoomRewardTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo spawn = AccessTools.Method(typeof(RewardPedestal), "Spawn",
                new Type[] { typeof(RewardPedestal), typeof(IntVector2), typeof(RoomHandler) });
            MethodInfo gameType = AccessTools.PropertyGetter(typeof(GameManager), "CurrentGameType");
            bool mainPedestal = false;
            int gameTypes = 0;
            foreach (CodeInstruction instruction in instructions)
            {
                yield return instruction;
                if (!mainPedestal && instruction.Calls(spawn))
                {
                    mainPedestal = true;
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Call,
                        AccessTools.Method(typeof(EtgMultiplayerPlugin), "BossRevivalPedestalCreated"));
                }
                else if (instruction.Calls(gameType) && ++gameTypes == 2)
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Call,
                        AccessTools.Method(typeof(EtgMultiplayerPlugin), "BossRevivalForgeGameType"));
                }
            }
        }

        public static IEnumerable<CodeInstruction> BossPedestalRevivalTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            FieldInfo flag = AccessTools.Field(typeof(RewardPedestal), "ReturnCoopPlayerOnLand");
            foreach (CodeInstruction original in instructions)
            {
                CodeInstruction instruction = new CodeInstruction(original);
                if (instruction.opcode == OpCodes.Ldfld && Equals(instruction.operand, flag))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "BossPedestalReturnFlag");
                }
                yield return instruction;
            }
        }

        public static IEnumerable<CodeInstruction> BossResurrectionTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo secondary = AccessTools.PropertyGetter(typeof(GameManager), "SecondaryPlayer");
            MethodInfo start = AccessTools.Method(typeof(MonoBehaviour), "StartCoroutine", new Type[] { typeof(IEnumerator) });
            foreach (CodeInstruction original in instructions)
            {
                CodeInstruction instruction = new CodeInstruction(original);
                if (instruction.Calls(secondary))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "BossRevivalOtherPlayer");
                }
                else if (instruction.Calls(start))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "StartBossNativeRevival");
                }
                yield return instruction;
            }
        }

        public static PlayerController BossRevivalOtherPlayer(GameManager game)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin != null && plugin.bossRevivingPlayer != null ? plugin.bossRevivingPlayer : game.SecondaryPlayer;
        }

        public static Coroutine StartBossNativeRevival(MonoBehaviour owner, IEnumerator routine)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.bossRevivingPlayer != owner) return owner.StartCoroutine(routine);
            plugin.bossNativeRevival = routine;
            return null;
        }

        private static bool IsBossRevivalSafeCell(DungeonData data, IntVector2 key)
        {
            if (data == null || !data.CheckInBounds(key)) return false;
            CellData cell = data[key];
            return cell != null && cell.type == CellType.FLOOR && !cell.IsPlayerInaccessible;
        }

        private void EnsureBossRevivalSafePosition(PlayerController player)
        {
            if (player == null || !GameManager.HasInstance || GameManager.Instance == null) return;
            Dungeon dungeon = GameManager.Instance.Dungeon;
            DungeonData data = dungeon != null ? dungeon.data : null;
            if (data == null) return;
            IntVector2 currentKey = player.transform.position.IntXY(VectorConversions.Floor);
            CoopLife life = GetCoopLife(mySlot);
            bool ratRoomMismatch = dungeon != null && dungeon.tileIndices != null
                && dungeon.tileIndices.tilesetId == GlobalDungeonData.ValidTilesets.RATGEON
                && life != null && life.anchor != Vector2.zero
                && life.anchor.GetAbsoluteRoom() != null
                && life.anchor.GetAbsoluteRoom() != player.CurrentRoom;
            if (!ratRoomMismatch && IsBossRevivalSafeCell(data, currentKey) && player.CurrentRoom != null) return;

            bool found = false;
            Vector2 safePos = Vector2.zero;

            if (life != null && IsFinite(life.anchor.x) && IsFinite(life.anchor.y) && life.anchor != Vector2.zero)
            {
                IntVector2 anchorKey = life.anchor.ToIntVector2(VectorConversions.Floor);
                if (IsBossRevivalSafeCell(data, anchorKey))
                {
                    safePos = life.anchor;
                    found = true;
                }
                else
                {
                    RoomHandler anchorRoom = life.anchor.GetAbsoluteRoom();
                    if (anchorRoom != null)
                    {
                        IntVector2 rewardCell = anchorRoom.GetBestRewardLocation(IntVector2.One);
                        if (IsBossRevivalSafeCell(data, rewardCell))
                        {
                            safePos = rewardCell.ToCenterVector2();
                            found = true;
                        }
                    }
                }
            }

            if (!found)
            {
                for (int slot = 0; slot <= MaxPeers; slot++)
                {
                    if (slot == mySlot || !CoopSlotConnected(slot)) continue;
                    CoopLife peerLife = GetCoopLife(slot);
                    if (peerLife != null && peerLife.downed) continue;
                    Vector2 peerPos;
                    if (!TryCoopPosition(slot, out peerPos)) continue;
                    if (!IsFinite(peerPos.x) || !IsFinite(peerPos.y)) continue;
                    IntVector2 peerKey = peerPos.ToIntVector2(VectorConversions.Floor);
                    if (IsBossRevivalSafeCell(data, peerKey))
                    {
                        safePos = peerPos;
                        found = true;
                        break;
                    }
                    RoomHandler peerRoom = peerPos.GetAbsoluteRoom();
                    if (peerRoom != null)
                    {
                        IntVector2 rewardCell = peerRoom.GetBestRewardLocation(IntVector2.One);
                        if (IsBossRevivalSafeCell(data, rewardCell))
                        {
                            safePos = rewardCell.ToCenterVector2();
                            found = true;
                            break;
                        }
                    }
                }
            }

            if (!found && data.Entrance != null)
            {
                IntVector2 entranceCell = data.Entrance.GetBestRewardLocation(IntVector2.One);
                if (IsBossRevivalSafeCell(data, entranceCell))
                {
                    safePos = entranceCell.ToCenterVector2();
                    found = true;
                }
                else
                {
                    safePos = data.Entrance.GetCenterCell().ToCenterVector2();
                    found = true;
                }
            }

            if (!found) return;
            Vector2 currentCenter = player.specRigidbody != null
                ? player.specRigidbody.GetUnitCenter(ColliderType.HitBox)
                : (Vector2)player.transform.position;
            Vector2 displacement = safePos - currentCenter;
            player.transform.position += (Vector3)displacement;
            if (player.specRigidbody != null) player.specRigidbody.Reinitialize();
            if (!IsBossRevivalSafeCell(data, player.transform.position.IntXY(VectorConversions.Floor)))
            {
                player.transform.position = (Vector3)safePos.ToIntVector2(VectorConversions.Floor).ToCenterVector2();
                if (player.specRigidbody != null) player.specRigidbody.Reinitialize();
            }
            RoomHandler targetRoom = safePos.GetAbsoluteRoom();
            if (targetRoom != null)
            {
                AccessTools.Field(typeof(PlayerController), "m_currentRoom").SetValue(player, targetRoom);
                AccessTools.Field(typeof(PlayerController), "m_roomBeforeExit").SetValue(player, targetRoom);
                AccessTools.Field(typeof(PlayerController), "m_previousExitLinkedRoom").SetValue(player, null);
                AccessTools.Field(typeof(PlayerController), "m_inExitLastFrame").SetValue(player, false);
                player.InExitCell = false;
                player.CurrentExitCell = null;
            }
        }

        private IEnumerator RunBossRevival(PlayerController player)
        {
            bossRevivalAborted = false;
            try
            {
                RecoverCoopPitFall(player);
                RestoreCoopStatusLayer(player);
                player.specRigidbody.enabled = true;
                player.gameObject.SetActive(true);
                player.sprite.renderer.enabled = true;
                CoopLife receipt = GetCoopLife(mySlot);
                bool isMidRunWait = receipt.reason == LifeReasonMidRunWait || localMidRunGhostWaiting;
                EnsureBossRevivalSafePosition(player);
                AccessTools.Method(typeof(PlayerController), "ResurrectFromBossKill").Invoke(player, null);
                if (bossNativeRevival != null)
                {
                    while (bossNativeRevival.MoveNext()) yield return bossNativeRevival.Current;
                    HealthHaver health = player.healthHaver;
                    bool isRobot = player.characterIdentity == PlayableCharacters.Robot
                        || player.ForceZeroHealthState || health.GetMaxHealth() <= 0f;
                    float targetHealth, targetArmor;
                    if (receipt.revival == CoopRevivalKind.Boss && DifficultyRewardsPolicy.TryGetBossReviveVitals(
                        GetActiveFloorDifficultyRules(), isRobot, isMidRunWait, out targetHealth, out targetArmor))
                    {
                        if (!isRobot) health.ForceSetCurrentHealth(Mathf.Min(targetHealth, health.GetMaxHealth()));
                        health.Armor = targetArmor;
                    }
                }
                bossRevivalInvocation.DetachRoutine();
                RestoreCoopPlayer(false);
                BeginLocalRecovery();
                BeginRevivalTraversalTrace();
                LogBoth("Boss native revival completed for slot " + mySlot);
            }
            finally
            {
                IDisposable native = bossNativeRevival as IDisposable;
                if (native != null) native.Dispose();
                bossNativeRevival = null;
                bossRevivalInvocation.ReleasePlayer();
                bossRevivalInvocation.DetachRoutine();
                if (player != null)
                {
                    player.ClearInputOverride("revivepause");
                    player.IsCurrentlyCoopReviving = false;
                    player.CurrentInputState = PlayerInputState.AllInput;
                    FieldInfo queuedAnim = AccessTools.Field(typeof(PlayerController), "m_handlingQueuedAnimation");
                    if (queuedAnim != null) queuedAnim.SetValue(player, false);
                    if (!bossRevivalAborted || (!localDowned && !player.IsGhost))
                    {
                        player.ClearDeadFlags();
                        if (player.healthHaver != null) player.healthHaver.IsVulnerable = true;
                    }
                    else if (player.healthHaver != null && (player.IsGhost || player.healthHaver.IsDead))
                    {
                        player.healthHaver.IsVulnerable = false;
                    }
                }
                if (!bossRevivalAborted && (localDowned || (player != null && player.IsGhost)))
                {
                    RestoreCoopPlayer(false);
                }
            }
        }

        private void ClearBossRevival()
        {
            IEnumerator routine = bossRevival;
            if (routine == null)
            {
                bossRevivalInvocation.ReleasePlayer();
                bossNativeRevival = null;
                return;
            }
            bossRevivalAborted = true;
            try
            {
                StopCoroutine(routine);
                IDisposable disposable = routine as IDisposable;
                if (disposable != null) disposable.Dispose();
            }
            finally
            {
                bossRevivalAborted = false;
                bossRevivalInvocation.DetachRoutine();
                bossNativeRevival = null;
                bossRevivalInvocation.ReleasePlayer();
            }
        }

        // CacheCensus 按嵌套类型标识和其直接声明的集合发现真实状态盒。
        internal sealed class DeathStreamState
        {
            // ---- 主机状态 ----
            // 本层已分配的最后一个流序号（换层归 0；每发一包 ++；seq 0 保留不用）。
            public uint deathStreamSeq;
            // 每槽位已回报的 terminal 与该槽位下一次允许补发的时刻。
            public readonly Dictionary<int, uint> deathAckBySlot = new Dictionary<int, uint>();
            public readonly Dictionary<int, float> deathRedeliverNextAt = new Dictionary<int, float>();

            // ---- 客户端状态 ----
            // 下一个要按序消费的 seq；新流从 1 开始，重连窗口外的基线单独计时。
            public ulong nextDeathConsume = 1UL;
            // 空洞之后整包挂起的载荷（Receive 已按 GapWindow 挡超前，本表天然有界）。
            public readonly Dictionary<ulong, byte[]> deathStreamHold = new Dictionary<ulong, byte[]>();
            // 前缀空洞的起始时刻（-1 = 无洞）。
            public float deathStreamGapSince = -1f;
            public float deathStreamBaselineSince = -1f;
            public ulong deathStreamMinObservedSeq;
            public byte[] deathStreamBaselinePacket;
            // terminal 是否变过 / 下一次允许发 ACK 的时刻 / 上次真正发出的时刻。
            public bool deathAckDirty;
            public float deathAckNextSendAt;
            public float deathAckLastSent = -9999f;

            // ---- 计数（全部有界：计数器进 diag 行，不产生变长日志）----
            public long deathStreamAccepted, deathStreamDuplicates, deathStreamRefused;
            public long deathStreamHeld, deathStreamConsumed, deathStreamAbandons;
            public long deathStreamRedeliveries, deathStreamRedeliverPasses;
            public long deathStreamAcksSent, deathStreamAcksReceived, deathStreamAckRegressions;

            // 复用一个 StringBuilder（diag 每帧拼接，不新增每帧分配）。
            public readonly System.Text.StringBuilder deathStreamDiagScratch = new System.Text.StringBuilder(96);
        }

        private readonly DeathStreamState deathStreamState = new DeathStreamState();

        // 私有敌人/连接表不复制；值类型适配器只借用本局插件，热路径不创建委托。
        internal struct DeathStreamPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal DeathStreamPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal DeathStreamState State { get { return owner.deathStreamState; } }
            internal bool IsClient { get { return owner.IsClient; } }
            internal bool Started { get { return owner.sessionStarted; } }
            internal bool HasManualPeer { get { return owner.HasManualPeer; } }
            internal byte Slot { get { return owner.mySlot; } }
            internal PeerHandle Host { get { return owner.manualPeer; } }
            internal int Floor { get { return owner.IsClient ? owner.myFloor : owner.hostFloorCounter; } }
            internal Guid Session { get { return owner.wireSessionId; } }
            internal Guid CurrentBranchId() { return owner.CurrentBranchId(); }
            internal ReliableStreamRegistry Streams { get { return owner.blankStreams; } }
            internal Dictionary<PeerHandle, Peer>.ValueCollection Peers { get { return owner.peers.Values; } }
            internal const float Timeout = PeerTimeout;
            internal int RecentCount { get { return owner.recentDeathDescriptors.Count; } }
            internal byte[] RecentAt(int index, out uint seq)
            {
                PendingDeathResend entry = owner.recentDeathDescriptors[index];
                seq = entry.seq;
                return entry.packet;
            }
            internal void Parse(byte[] packet) { owner.ParseDeathRecords(packet); }
            internal void Send(byte[] packet, PeerHandle target) { owner.SendWorldPacket(packet, target); }
            internal void CountRedelivery() { owner.deathDescriptorResendsSent++; }
            internal void ClearRecent() { owner.recentDeathDescriptors.Clear(); }
            internal void Log(string line) { owner.LogBoth(line); }
        }

        private uint NextDeathStreamSeq() { return DeathStreamReplication.NextDeathStreamSeq(deathStreamState); }
        private void OfferDeathPacketToStream(byte[] data) { DeathStreamReplication.OfferDeathPacketToStream(new DeathStreamPort(this), data); }
        private void TickDeathStreamGap(float dt) { DeathStreamReplication.TickDeathStreamGap(new DeathStreamPort(this)); }
        private void SendDeathAckIfDue() { DeathStreamReplication.SendDeathAckIfDue(new DeathStreamPort(this)); }
        private void HandleDeathAckPacket(byte[] data, Peer connection)
        {
            DeathStreamReplication.HandleDeathAckPacket(deathStreamState, data, connection, ProtocolRevision);
        }
        private void DrainDeathStreamRedelivery(float now) { DeathStreamReplication.DrainDeathStreamRedelivery(new DeathStreamPort(this), now); }
        private void ForgetDeathAckForSlot(int slot) { DeathStreamReplication.ForgetDeathAckForSlot(deathStreamState, slot); }
        private void ClearDeathStreamState() { DeathStreamReplication.ClearDeathStreamState(new DeathStreamPort(this)); }
        private string DescribeDeathStream() { return DeathStreamReplication.DescribeDeathStream(deathStreamState); }

        // CacheCensus uses this exact nested type and its declared collections.
        internal sealed class EnemyHealthState
        {
            public readonly Dictionary<int, EnemyHealthReplication.EnemyHealthLast> enemyHealthSent =
                new Dictionary<int, EnemyHealthReplication.EnemyHealthLast>();
            public readonly EnemyHealthReplication.EnemyHealthBatch enemyHealthSpawnBatch = new EnemyHealthReplication.EnemyHealthBatch();
            public readonly EnemyHealthReplication.EnemyHealthBatch enemyHealthDeltaBatch = new EnemyHealthReplication.EnemyHealthBatch();
            public readonly EnemyHealthReplication.EnemyHealthBatch enemyHealthSnapshotBatch = new EnemyHealthReplication.EnemyHealthBatch();
            // 接收端：这一具最后一次被主机读数覆盖到的值（Jam 重放改过上限之后按它写回去）。
            public readonly Dictionary<int, EnemyHealthReplication.EnemyHealthLast> enemyHealthMirrored =
                new Dictionary<int, EnemyHealthReplication.EnemyHealthLast>();
            public readonly Dictionary<int, uint> enemyHealthSeqSeen = new Dictionary<int, uint>();
            public readonly Dictionary<int, EnemyHealthReplication.PendingEnemyHealth> enemyHealthPending =
                new Dictionary<int, EnemyHealthReplication.PendingEnemyHealth>();
            public readonly List<int> enemyHealthScratchIds = new List<int>();
            public readonly List<int> enemyHealthPendingScratch = new List<int>();
            public readonly Dictionary<int, float> enemyHealthLogAt = new Dictionary<int, float>();
            public readonly HashSet<int> enemyHealthLoggedOnce = new HashSet<int>();
            public float enemyHealthTimer;
            public float enemyHealthSnapshotTimer;
            public float enemyHealthPendingTimer;
            public long enemyHealthSentRecords, enemyHealthSpawnRecords, enemyHealthDeltaRecords,
                enemyHealthSnapshotRecords;
            public long enemyHealthReceived, enemyHealthApplied, enemyHealthStale, enemyHealthMissing,
                enemyHealthFailed;
            public long enemyHealthDeferred, enemyHealthDeferredApplied, enemyHealthDeferredExpired;
            public long enemyHealthLogLines, enemyHealthHostLogs, enemyHealthReapplied;
            public bool enemyHealthLogCapLogged;
        }

        private readonly EnemyHealthState enemyHealthState = new EnemyHealthState();

        // The registry entry is private to the plugin. Project it without copying the
        // dictionary, boxing its enumerator or capturing a delegate on each frame.
        internal struct EnemyHealthPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal EnemyHealthPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal const byte Revision = ProtocolRevision;
            internal EnemyHealthState State { get { return owner.enemyHealthState; } }
            internal bool IsClient { get { return owner.IsClient; } }
            internal bool Verbose { get { return owner.verboseLogs; } }
            internal int EnemyCount { get { return owner.enemyStates.Count; } }
            internal bool ContainsEnemy(int id) { return owner.enemyStates.ContainsKey(id); }
            internal bool Broadcast(byte[] packet) { return owner.BroadcastWorldPacket(packet); }
            internal void Log(string line) { owner.LogBoth(line); }
            internal bool IsTombstoned(int id) { return owner.IsEnemyTombstoned(id); }
            internal static bool IsNewer(uint seq, uint previous) { return IsEnemySampleNewer(seq, previous); }

            internal AIActor FindActor(int id)
            {
                EnemyState state;
                return owner.enemyStates.TryGetValue(id, out state) && state != null ? state.actor : null;
            }

            internal void SampleEnemies(bool snapshot)
            {
                foreach (KeyValuePair<int, EnemyState> kv in owner.enemyStates)
                {
                    EnemyState state = kv.Value;
                    if (state == null) continue;
                    AIActor actor = state.actor;
                    if (actor == null) continue;
                    if (owner.sessionStarted && state.floor != owner.hostFloorCounter) continue;
                    EnemyHealthReplication.SampleEnemy(owner.enemyHealthState, kv.Key, actor, snapshot);
                }
            }
        }

        private void TickEnemyHealth(float dt) { EnemyHealthReplication.Tick(new EnemyHealthPort(this), dt); }
        private void HandleEnemyHealth(byte[] data) { EnemyHealthReplication.Receive(new EnemyHealthPort(this), data); }
        private void ApplyPendingEnemyHealth(int id, AIActor actor) { EnemyHealthReplication.ApplyPending(new EnemyHealthPort(this), id, actor); }
        private void TickPendingEnemyHealth(float dt) { EnemyHealthReplication.TickPending(new EnemyHealthPort(this), dt); }
        private void ReapplyEnemyHealthMirror(int id, AIActor actor) { EnemyHealthReplication.Reapply(new EnemyHealthPort(this), id, actor); }
        private void ResetEnemyHealthState() { EnemyHealthReplication.Reset(enemyHealthState); }
        private string DescribeEnemyHealth() { return EnemyHealthReplication.Describe(enemyHealthState); }
    }
}
