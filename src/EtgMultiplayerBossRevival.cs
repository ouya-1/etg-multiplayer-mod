using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private PlayerController bossRevivingPlayer;
        private IEnumerator bossRevival;
        private IEnumerator bossNativeRevival;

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

        private IEnumerator RunBossRevival(PlayerController player)
        {
            try
            {
                RecoverCoopPitFall(player);
                RestoreCoopStatusLayer(player);
                player.specRigidbody.enabled = true;
                player.gameObject.SetActive(true);
                player.sprite.renderer.enabled = true;
                AccessTools.Method(typeof(PlayerController), "ResurrectFromBossKill").Invoke(player, null);
                while (bossNativeRevival.MoveNext()) yield return bossNativeRevival.Current;
                bossRevival = null;
                RestoreCoopPlayer(false);
                localLifePhase = LifePhaseRecovering;
                localRecoveryStart = Time.unscaledTime;
                BeginRevivalTraversalTrace();
                LogBoth("Boss native revival completed for slot " + mySlot);
            }
            finally
            {
                IDisposable native = bossNativeRevival as IDisposable;
                if (native != null) native.Dispose();
                bossNativeRevival = null;
                bossRevivingPlayer = null;
                bossRevival = null;
                if (player != null)
                {
                    player.ClearInputOverride("revivepause");
                    player.IsCurrentlyCoopReviving = false;
                    player.ClearDeadFlags();
                    if (player.healthHaver != null) player.healthHaver.IsVulnerable = true;
                }
            }
        }

        private void ClearBossRevival()
        {
            IEnumerator routine = bossRevival;
            if (routine == null) return;
            try
            {
                StopCoroutine(routine);
                IDisposable disposable = routine as IDisposable;
                if (disposable != null) disposable.Dispose();
            }
            finally
            {
                bossRevival = null;
                bossNativeRevival = null;
                bossRevivingPlayer = null;
            }
        }
    }
}
