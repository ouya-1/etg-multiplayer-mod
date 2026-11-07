using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class NetworkEnemyReplica : MonoBehaviour { }

    public partial class EtgMultiplayerPlugin
    {
        internal static bool IsNetworkEnemyReplica(Component component)
        {
            if (component == null) return false;
            for (Transform owner = component.transform; owner != null; owner = owner.parent)
                if (owner.GetComponent<NetworkEnemyReplica>() != null) return true;
            return false;
        }

        private void InstallEnemyReplicaLifecycleHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(BossStatueDeathController), "OnDestroy"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ReplicaStatueDestroyTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(DraGunController), "BlockPitTiles"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ReplicaDragunPitPrefix"));
            harmony.Patch(AccessTools.Method(typeof(DemonWallController), "OnDestroy"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ReplicaDemonWallDestroyPrefix"));
            foreach (string method in new string[] { "ForceDeath", "HandleRewards" })
                harmony.Patch(AccessTools.Method(typeof(AIActor), method),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ReplicaDeathAuthorityPrefix"));
        }

        public static bool ReplicaDemonWallDestroyPrefix(DemonWallController __instance)
        {
            // `DemonWallController.OnDestroy` 会先 `RestrictMotion`/`ModifyCamera` 再 `MarkInaccessible`，
            // 而后者解引用 `m_room`（`decompiled/DemonWallController.cs:246`）——`m_room` 只在 `Start()` 里赋值
            // （`:47`）。挑战墙里那两具狙击手是复制体的子对象，复制体不跑 `Start`，所以 teardown 时必抛 NRE
            // （窗口 b612dw-native-3/4 的 B 端实测）。原生那一具由原生生成路径跑过 `Start`，不受影响。
            return !IsNetworkEnemyReplica(__instance);
        }

        public static bool ReplicaDeathAuthorityPrefix(AIActor __instance)
        {
            // Native death shows finish through HealthHaver, but display clones must not
            // re-enter enemy rewards, floor clearing or duplicate corpse presentation.
            return !IsNetworkEnemyReplica(__instance);
        }

        public static bool ReplicaDragunPitPrefix(DraGunController __instance)
        {
            // The display clone never owns dungeon pit flags; retain all other OnDestroy cleanup.
            return !IsNetworkEnemyReplica(__instance);
        }

        public static GameObject ReplicaStatueDestroyTarget(BossStatueDeathController owner)
        {
            Transform parent = owner.transform.parent;
            if (parent == null && IsNetworkEnemyReplica(owner)) return null;
            return parent.gameObject;
        }

        public static IEnumerable<CodeInstruction> ReplicaStatueDestroyTranspiler(IEnumerable<CodeInstruction> original)
        {
            MethodInfo transform = AccessTools.PropertyGetter(typeof(BraveBehaviour), "transform");
            MethodInfo parent = AccessTools.PropertyGetter(typeof(Transform), "parent");
            MethodInfo gameObject = AccessTools.PropertyGetter(typeof(Component), "gameObject");
            MethodInfo target = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ReplicaStatueDestroyTarget");
            List<CodeInstruction> instructions = new List<CodeInstruction>(original);
            int matches = 0;
            for (int i = 1; i + 2 < instructions.Count; i++)
            {
                if (instructions[i - 1].opcode != OpCodes.Ldarg_0
                    || !Equals(instructions[i].operand, transform)
                    || !Equals(instructions[i + 1].operand, parent)
                    || !Equals(instructions[i + 2].operand, gameObject)) continue;
                for (int j = i; j <= i + 2; j++)
                    if (instructions[j].labels.Count != 0 || instructions[j].blocks.Count != 0)
                        throw new InvalidOperationException("Unexpected replica statue destroy branch.");
                instructions[i].opcode = OpCodes.Call;
                instructions[i].operand = target;
                instructions[i + 1].opcode = instructions[i + 2].opcode = OpCodes.Nop;
                instructions[i + 1].operand = instructions[i + 2].operand = null;
                matches++;
            }
            if (matches != 1) throw new InvalidOperationException("Unexpected replica statue destroy IL.");
            return instructions;
        }
    }
}
