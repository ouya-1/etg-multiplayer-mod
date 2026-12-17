using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class NetworkEnemyReplica : MonoBehaviour
    {
        public bool engaged;
        internal ushort wireId;
        internal ReplicaRootPlayback rootPlayback;

        private void OnDestroy()
        {
            EtgMultiplayerPlugin plugin = EtgMultiplayerPlugin.Instance;
            if (plugin != null) plugin.ClearReplicaTargetRooms();
            if (rootPlayback != null) rootPlayback.Restore();
        }
    }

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
            harmony.Patch(AccessTools.Method(typeof(tk2dSpriteAnimator), "GetDeltaTime"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ReplicaRootDeltaTimePrefix"));
            harmony.Patch(AccessTools.Method(typeof(BossStatueDeathController), "OnDestroy"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ReplicaStatueDestroyTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(DraGunController), "BlockPitTiles"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ReplicaDragunPitPrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "HostDragunPitTilesPostfix"));
            harmony.Patch(AccessTools.Method(typeof(MegalichIntroDoer), "BlockPitTiles"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ReplicaMegalichPitPrefix"));
            foreach (string method in new string[] { "ForceDeath", "HandleRewards" })
                harmony.Patch(AccessTools.Method(typeof(AIActor), method),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ReplicaDeathAuthorityPrefix"));

            // Frozen replicas move in these passes, possibly between two queries in one Unity frame.
            foreach (string method in new string[] { "TickEnemyGhosts", "ApplyPendingEnemyPoseAfterSpawn", "HandleEnemyRemove" })
                harmony.Patch(AccessTools.Method(typeof(EtgMultiplayerPlugin), method),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BeginReplicaMovement"),
                    finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EndReplicaMovement"));
        }

        private int replicaMovementDepth;

        private static void BeginReplicaMovement(EtgMultiplayerPlugin __instance)
        {
            __instance.replicaMovementDepth++;
        }

        private static void EndReplicaMovement(EtgMultiplayerPlugin __instance)
        {
            __instance.replicaMovementDepth--;
            __instance.enemyReplicaRecovery.InvalidateTargetFrame();
        }

        public static bool ReplicaRootDeltaTimePrefix(tk2dSpriteAnimator __instance, ref float __result)
        {
            return !ReplicaRootPlayback.TryGetDeltaTime(__instance, out __result);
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

        public static bool ReplicaMegalichPitPrefix(MegalichIntroDoer __instance)
        {
            if (__instance == null || IsNetworkEnemyReplica(__instance)) return false;
            if (__instance.aiActor == null || __instance.aiActor.ParentRoom == null
                || __instance.aiActor.ParentRoom.area == null) return false;
            if (!GameManager.HasInstance || GameManager.Instance.Dungeon == null
                || GameManager.Instance.Dungeon.data == null) return false;
            return true;
        }

        public static void HostDragunPitTilesPostfix(DraGunController __instance, bool value)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient || !plugin.hosting || __instance == null) return;
            if (value)
            {
                if (__instance.aiActor != null && __instance.aiActor.ParentRoom != null)
                {
                    plugin.hostBossPitTilesRoom = __instance.aiActor.ParentRoom.area.basePosition;
                    plugin.hostBossPitTilesBlocked = true;
                }
            }
            else plugin.hostBossPitTilesBlocked = false;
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
