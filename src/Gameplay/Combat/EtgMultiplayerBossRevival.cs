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
    }
}
