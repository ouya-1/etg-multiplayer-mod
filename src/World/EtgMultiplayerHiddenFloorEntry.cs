using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using HutongGames.PlayMaker;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo HellEntryCryo = AccessTools.Field(typeof(HellDragZoneController), "m_cryoBool");
        private static readonly FieldInfo SecretFloorCryo = AccessTools.Field(typeof(SecretFloorInteractableController), "m_cryoBool");
        [ThreadStatic] private static ClientSpecialPit clientSpecialPitScope;

        private sealed class ClientSpecialPit
        {
            public PlayerController player;
            public DungeonData data;
        }

        private void InstallHiddenFloorEntryHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(HellDragZoneController), "ProcessTriggerEntered"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ClientHellEntryPrefix"));
            harmony.Patch(AccessTools.Method(typeof(HellDragZoneController), "ProcessTriggerEntered"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostHiddenFloorEntryPrefix"));
            harmony.Patch(AccessTools.Method(typeof(HellDragZoneController), "ProcessTriggerFrame"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ClientHellEntryPrefix"));
            harmony.Patch(AccessTools.Method(typeof(HellDragZoneController), "ProcessTriggerFrame"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostHiddenFloorEntryPrefix"));
            harmony.Patch(AccessTools.Method(typeof(SecretFloorInteractableController), "HandleFlightCollider"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ClientSecretFloorEntryPrefix"));
            harmony.Patch(AccessTools.Method(typeof(SecretFloorInteractableController), "HandleFlightCollider"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostHiddenFloorEntryPrefix"));
            harmony.Patch(AccessTools.Method(typeof(SecretFloorInteractableController), "HandleTriggerRemain"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ClientSecretFloorTriggerRemainPrefix"));
            harmony.Patch(AccessTools.Method(typeof(SecretFloorInteractableController), "HandleTriggerRemain"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostHiddenFloorEntryPrefix"));
            harmony.Patch(AccessTools.Method(typeof(SecretFloorInteractableController), "Interact"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ClientSecretFloorEntryPrefix"));
            harmony.Patch(AccessTools.Method(typeof(SecretFloorInteractableController), "Interact"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GhostHiddenFloorInteractPrefix"));
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "Fall"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ClientPitfallRouteTranspiler"));
            MethodInfo respawn = AccessTools.Method(typeof(PlayerController), "PitRespawn");
            harmony.Patch(respawn,
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ClientSpecialPitRespawnPostfix"));
            harmony.Patch(AccessTools.EnumeratorMoveNext(respawn),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ClientSpecialPitImmunityTranspiler"));
        }

        public static bool ClientHellEntryPrefix(HellDragZoneController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient) return true;
            FsmBool cryo = (FsmBool)HellEntryCryo.GetValue(__instance);
            return cryo != null && cryo.Value;
        }

        public static bool ClientSecretFloorEntryPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.sessionStarted || !plugin.IsClient;
        }

        public static bool ClientSecretFloorTriggerRemainPrefix(SecretFloorInteractableController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient) return true;
            FsmBool cryo = SecretFloorCryo != null && __instance != null ? (FsmBool)SecretFloorCryo.GetValue(__instance) : null;
            return cryo != null && cryo.Value;
        }

        public static bool GhostHiddenFloorEntryPrefix(SpeculativeRigidbody __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __0 == null) return true;
            PlayerController player = __0.GetComponent<PlayerController>();
            return player == null || !player.IsGhost;
        }

        public static bool GhostHiddenFloorInteractPrefix(PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __0 == null) return true;
            return !__0.IsGhost;
        }

        public static IEnumerable<CodeInstruction> ClientPitfallRouteTranspiler(IEnumerable<CodeInstruction> instructions,
            ILGenerator generator)
        {
            FieldInfo destination = AccessTools.Field(typeof(PlayerController), "LevelToLoadOnPitfall");
            FieldInfo cached = AccessTools.Field(typeof(PlayerController), "m_cachedLevelToLoadOnPitfall");
            MethodInfo filter = AccessTools.Method(typeof(EtgMultiplayerPlugin), "FilterClientPitfallDestination");
            MethodInfo fallDown = AccessTools.Method(typeof(PlayerController), "FallDownCR");
            LocalBuilder special = generator.DeclareLocal(typeof(bool));
            List<CodeInstruction> body = new List<CodeInstruction>(instructions);
            for (int index = 0; index < body.Count; index++)
            {
                CodeInstruction instruction = body[index];
                yield return instruction;
                if (instruction.opcode == OpCodes.Ldfld && Equals(instruction.operand, destination))
                {
                    if (index + 1 < body.Count && body[index + 1].opcode == OpCodes.Stfld
                        && Equals(body[index + 1].operand, cached))
                    {
                        yield return new CodeInstruction(OpCodes.Dup);
                        yield return new CodeInstruction(OpCodes.Call,
                            AccessTools.Method(typeof(EtgMultiplayerPlugin), "IsClientSpecialPitDestination"));
                        yield return new CodeInstruction(OpCodes.Stloc, special);
                    }
                    yield return new CodeInstruction(OpCodes.Call, filter);
                }
                if (instruction.Calls(fallDown))
                {
                    yield return new CodeInstruction(OpCodes.Ldloc, special);
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Call,
                        AccessTools.Method(typeof(EtgMultiplayerPlugin), "BindClientSpecialPitFall"));
                }
            }
        }

        public static bool IsClientSpecialPitDestination(string destination)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin != null && plugin.sessionStarted && plugin.IsClient
                && !string.IsNullOrEmpty(destination) && destination != "midgamesave";
        }

        public static IEnumerator BindClientSpecialPitFall(IEnumerator native, bool special, PlayerController player)
        {
            if (!special) return native;
            return new ScopedNativeIterator<ClientSpecialPit>(native,
                new ClientSpecialPit { player = player, data = GameManager.Instance.Dungeon.data },
                delegate { return clientSpecialPitScope; },
                delegate(ClientSpecialPit scope) { clientSpecialPitScope = scope; }, null);
        }

        public static void ClientSpecialPitRespawnPostfix(PlayerController __instance, ref IEnumerator __result)
        {
            ClientSpecialPit scope = clientSpecialPitScope;
            if (scope != null && scope.player == __instance)
                __result = new ScopedNativeIterator<ClientSpecialPit>(__result, scope,
                    delegate { return clientSpecialPitScope; },
                    delegate(ClientSpecialPit current) { clientSpecialPitScope = current; }, null);
        }

        public static IEnumerable<CodeInstruction> ClientSpecialPitImmunityTranspiler(
            IEnumerable<CodeInstruction> instructions)
        {
            FieldInfo immunity = AccessTools.Field(typeof(PlayerController), "ImmuneToPits");
            MethodInfo value = AccessTools.PropertyGetter(typeof(OverridableBool), "Value");
            CodeInstruction owner = null;
            CodeInstruction previous = null;
            foreach (CodeInstruction instruction in instructions)
            {
                yield return instruction;
                if (previous != null && previous.opcode == OpCodes.Ldfld
                    && Equals(previous.operand, immunity) && instruction.Calls(value))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Ldfld, owner.operand);
                    yield return new CodeInstruction(OpCodes.Call,
                        AccessTools.Method(typeof(EtgMultiplayerPlugin), "ReadClientSpecialPitImmunity"));
                }
                owner = previous;
                previous = instruction;
            }
        }

        public static bool ReadClientSpecialPitImmunity(bool immune, PlayerController player)
        {
            if (immune) return true;
            ClientSpecialPit scope = clientSpecialPitScope;
            if (scope != null && scope.player == player && scope.data == GameManager.Instance.Dungeon.data)
                return true;
            // #9: On R&G Dept (4.5 floor, OFFICEGEON), HelicopterDeathController.HandleFlightPitfall
            // only sets LevelToLoadOnPitfall="tt_forge" on the host. Grant pitfall immunity to players
            // jumping off the cleared boss roof so they never take pitfall damage.
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && player != null
                && GameManager.HasInstance && GameManager.Instance.Dungeon != null
                && GameManager.Instance.Dungeon.tileIndices.tilesetId == GlobalDungeonData.ValidTilesets.OFFICEGEON
                && player.CurrentRoom != null && player.CurrentRoom.area != null
                && player.CurrentRoom.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS)
            {
                if (!plugin.IsClient)
                {
                    if (!player.CurrentRoom.IsSealed && !player.CurrentRoom.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear))
                        return true;
                }
                else
                {
                    NetworkRoom state;
                    int key = NetworkRoomKey(player.CurrentRoom.area.basePosition);
                    if (!plugin.networkRooms.TryGetValue(key, out state) || ((state.flags & 1) == 0 && state.enemies <= 0)
                        || plugin.IsClientOfficegeonBossDefeated(player.CurrentRoom))
                        return true;
                }
            }
            return false;
        }

        public static string FilterClientPitfallDestination(string destination)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin != null && plugin.sessionStarted && plugin.IsClient && destination != "midgamesave"
                ? string.Empty : destination;
        }
    }
}
