using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly MethodInfo NativeCloneEffect = AccessTools.Method(typeof(PlayerController), "HandleCloneEffect");
        private bool localCloneWaiting, clonePreparationPending;
        private int preparedCloneFloor = -1;
        private byte teamCloneSlot, localCloneSlot;

        public static bool NetworkClonePrefix(PlayerController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || GameManager.Instance.PrimaryPlayer != __instance) return true;
            plugin.localCloneWaiting = true;
            return false;
        }

        private bool TryBeginTeamClone()
        {
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if (!CoopSlotConnected(slot)) continue;
                PlayerVitals vitals;
                bool waiting = slot == 0 ? localCloneWaiting
                    : playerVitals.TryGetValue(slot, out vitals) && (vitals.flags & 4) != 0;
                if (!waiting) continue;
                teamCloneSlot = (byte)(slot + 1);
                StartCoroutine(PrepareLocalClone(hostFloorCounter + 1, teamCloneSlot));
                return true;
            }
            return false;
        }

        private IEnumerator PrepareLocalClone(int floor, byte selected)
        {
            if (preparedCloneFloor == floor) yield break;
            preparedCloneFloor = floor;
            localCloneSlot = selected;
            localCloneWaiting = false;
            if (localDowned) RestoreCoopPlayer(false);
            clonePreparationPending = true;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            player.healthHaver.IsVulnerable = true;
            IEnumerator effect = (IEnumerator)NativeCloneEffect.Invoke(player, null);
            while (effect.MoveNext()) yield return effect.Current;
            clonePreparationPending = false;
        }

        public static IEnumerable<CodeInstruction> NetworkCloneTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo setIndex = AccessTools.Method(typeof(GameManager), "SetNextLevelIndex");
            MethodInfo next = AccessTools.Method(typeof(GameManager), "DelayedLoadNextLevel");
            MethodInfo rush = AccessTools.Method(typeof(GameManager), "DelayedLoadBossrushFloor");
            MethodInfo remove = AccessTools.Method(typeof(PlayerController), "RemovePassiveItem");
            foreach (CodeInstruction instruction in instructions)
            {
                MethodInfo target = instruction.operand as MethodInfo;
                string replacement = target == setIndex ? "CloneSetNextLevelIndex"
                    : target == next ? "CloneDelayedNextLevel"
                    : target == rush ? "CloneDelayedBossrushFloor"
                    : target == remove ? "CloneRemovePassiveItem" : null;
                if (replacement != null)
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), replacement);
                }
                yield return instruction;
            }
        }

        public static void CloneSetNextLevelIndex(GameManager manager, int index)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient) manager.SetNextLevelIndex(index);
        }

        public static void CloneDelayedNextLevel(GameManager manager, float delay)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && manager.CurrentGameMode == GameManager.GameMode.SUPERBOSSRUSH)
            {
                CloneDelayedBossrushFloor(manager, delay);
                return;
            }
            if (plugin != null && plugin.sessionStarted && !plugin.IsClient && plugin.teamCloneSlot != 0)
            {
                if (plugin.TryBeginHostCheckpoint(plugin.DescribeNativeDestination(null, true), true, null)) return;
            }
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient) manager.DelayedLoadNextLevel(delay);
        }

        public static void CloneDelayedBossrushFloor(GameManager manager, float delay)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && !plugin.IsClient && plugin.teamCloneSlot != 0)
            {
                int nextIndex = (int)NativeNextFloor.GetValue(manager) + 1;
                string flow, prefab;
                foreach (GameLevelDefinition definition in manager.dungeonFloors)
                    if (BossRushRoutes.TryResolve((byte)manager.CurrentGameMode, nextIndex, definition.dungeonSceneName, out flow, out prefab))
                    {
                        FloorDescriptor floor = new FloorDescriptor {
                            epoch = plugin.sessionEpoch, generation = plugin.hostFloorCounter + 1,
                            seed = DerivedSeed(plugin.hostSeed, plugin.hostFloorCounter + 1),
                            nextIndex = nextIndex, scene = definition.dungeonSceneName,
                            bossRushMode = (byte)manager.CurrentGameMode, cloneSlot = plugin.teamCloneSlot,
                            pastMode = (byte)((GameManager.IsCoopPast ? 1 : 0) | (GameManager.IsGunslingerPast ? 2 : 0))
                        };
                        if (plugin.TryBeginHostCheckpoint(floor, false, floor.scene)) return;
                        break;
                    }
            }
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient) manager.DelayedLoadBossrushFloor(delay);
        }

        public static void CloneRemovePassiveItem(PlayerController player, int id)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted
                || player != GameManager.Instance.PrimaryPlayer
                || plugin.localCloneSlot == (plugin.IsClient ? plugin.mySlot : 0) + 1) player.RemovePassiveItem(id);
        }
    }
}
