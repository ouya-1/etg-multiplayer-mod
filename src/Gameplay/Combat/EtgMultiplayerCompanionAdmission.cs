using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class CompanionAdmission
    {
        public const byte DeathFlagsSilentRetire = ActorPacketWire.DeathFlagsSilentRetire;
        public const byte DeathFlagsDisplacerImage = ActorPacketWire.DeathFlagsDisplacerImage;

        internal static bool ActorIsCompanion(AIActor actor)
        {
            if (actor == null) return false;
            if (actor.CompanionOwner != null || actor.GetComponent<CompanionController>() != null) return true;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            return gm != null && (ContainsActor(gm.PrimaryPlayer, actor) || ContainsActor(gm.SecondaryPlayer, actor));
        }

        private static bool ContainsActor(PlayerController player, AIActor actor)
        {
            if (player == null || player.companions == null) return false;
            for (int i = 0; i < player.companions.Count; i++)
                if (ReferenceEquals(player.companions[i], actor)) return true;
            return false;
        }

        internal static bool IsRemovalPacket(byte[] packet)
        {
            if (packet == null || packet.Length < 8 || packet.Length != 8 + 3 * packet[6]) return false;
            for (int i = 0; i < packet[6]; i++)
            {
                byte flags = packet[10 + 3 * i];
                if (flags != DeathFlagsSilentRetire
                    && (flags & ~(byte)(3 | DeathFlagsDisplacerImage)) != 0) return false;
            }
            return true;
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private sealed class CompanionInstantiation
        {
            internal EtgMultiplayerPlugin owner;
            internal int floor;
            internal int generation;
            internal readonly List<AIActor> enabled = new List<AIActor>();
        }

        [ThreadStatic] private static CompanionInstantiation companionInstantiation;
        private readonly TombstoneLedger silentRetiredEnemyIds = new TombstoneLedger();
        private int companionAdmissionGeneration;
        private long companionAdmissionErrors;

        private bool DeferCompanionAdmission(AIActor actor)
        {
            CompanionInstantiation scope = companionInstantiation;
            if (scope == null || scope.owner != this || actor == null) return false;
            if (!scope.enabled.Contains(actor)) scope.enabled.Add(actor);
            return true;
        }

        // Only native companion creation call sites use this wrapper. OnEnable runs inside
        // Instantiate, before its exact result exists or Initialize assigns CompanionOwner.
        internal static GameObject InstantiateCompanion(GameObject prefab, Vector3 position, Quaternion rotation)
        {
            EtgMultiplayerPlugin p = Instance;
            if (p == null || !p.sessionStarted) return UnityEngine.Object.Instantiate(prefab, position, rotation);
            CompanionInstantiation previous = companionInstantiation;
            CompanionInstantiation scope = new CompanionInstantiation();
            scope.owner = p;
            scope.floor = p.IsClient ? p.myFloor : p.hostFloorCounter;
            scope.generation = p.companionAdmissionGeneration;
            GameObject result = null;
            companionInstantiation = scope;
            try
            {
                result = UnityEngine.Object.Instantiate(prefab, position, rotation);
                return result;
            }
            finally
            {
                companionInstantiation = previous;
                // Unrelated nested enemies are admitted normally. A previous world's callbacks
                // cannot register after reset. Neither path consumes a native exception.
                if (ReferenceEquals(Instance, p) && p.sessionStarted
                    && (p.IsClient ? p.myFloor : p.hostFloorCounter) == scope.floor
                    && p.companionAdmissionGeneration == scope.generation)
                    for (int i = 0; i < scope.enabled.Count; i++)
                    {
                        try
                        {
                            AIActor actor = scope.enabled[i];
                            if (actor == null) continue;
                            if (result != null && ReferenceEquals(actor.gameObject, result))
                                p.enemyReplicaAdmission.RecordSuppressedCompanion();
                            else p.OnEnemyEnabled(actor);
                        }
                        catch (Exception error)
                        {
                            try
                            {
                                if (++p.companionAdmissionErrors <= 8)
                                    p.LogBoth("Companion admission observation failed: " + error);
                            }
                            catch { }
                        }
                    }
            }
        }

        internal static IEnumerable<CodeInstruction> CompanionCreationTranspiler(
            IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            List<CodeInstruction> result = new List<CodeInstruction>(instructions);
            MethodInfo wrapper = AccessTools.Method(typeof(EtgMultiplayerPlugin), "InstantiateCompanion");
            int count = 0;
            foreach (CodeInstruction instruction in result)
            {
                MethodInfo method = instruction.operand as MethodInfo;
                if (instruction.opcode != OpCodes.Call || method == null
                    || method.DeclaringType != typeof(UnityEngine.Object) || method.Name != "Instantiate"
                    || !method.IsGenericMethod || method.GetGenericArguments().Length != 1
                    || method.GetGenericArguments()[0] != typeof(GameObject)) continue;
                ParameterInfo[] args = method.GetParameters();
                if (args.Length != 3 || args[0].ParameterType != typeof(GameObject)
                    || args[1].ParameterType != typeof(Vector3) || args[2].ParameterType != typeof(Quaternion)) continue;
                instruction.operand = wrapper;
                count++;
            }
            int expected = __originalMethod.DeclaringType == typeof(ActiveSummonItem) ? 2 : 1;
            if (wrapper == null || count != expected)
                throw new InvalidOperationException("Companion Instantiate contract changed: " + __originalMethod + " calls=" + count);
            return result;
        }

        private void InstallCompanionAdmissionHooks(Harmony h)
        {
            Type[] owners = { typeof(CompanionItem), typeof(ActiveSummonItem),
                typeof(CompanionSynergyProcessor), typeof(MulticompanionItem) };
            foreach (Type owner in owners)
            {
                string name = owner == typeof(MulticompanionItem) ? "CreateNewCompanion" : "CreateCompanion";
                MethodInfo target = AccessTools.Method(owner, name, new Type[] { typeof(PlayerController) });
                if (target == null) throw new MissingMethodException(owner.FullName, name);
                h.Patch(target, transpiler: new HarmonyMethod(AccessTools.Method(
                    typeof(EtgMultiplayerPlugin), "CompanionCreationTranspiler")));
            }
            InstallCompanionWorldReadyHooks(h);
        }

        private bool TryRetireCompanionEnemy(int id, EnemyState state)
        {
            if (silentRetiredEnemyIds.Contains(id)) return true;
            if (IsClient || state == null || (sessionStarted && state.floor != hostFloorCounter)
                || !CompanionAdmission.ActorIsCompanion(state.actor)) return false;
            silentRetiredEnemyIds.Add(id);
            companionReplicaRetired++;
            return true;
        }
    }
}
