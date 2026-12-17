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
        private static readonly FieldInfo GunSoulActiveEnemies = AccessTools.Field(typeof(RoomHandler), "activeEnemies");
        private static readonly FieldInfo GunSoulReinforcements = AccessTools.Field(typeof(RoomHandler), "remainingReinforcementLayers");
        private static readonly FieldInfo GunSoulTriggerMap = AccessTools.Field(typeof(RoomHandler), "eventTriggerMap");

        public static IEnumerable<CodeInstruction> GunSoulWorldTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            Dictionary<MemberInfo, string> sites = new Dictionary<MemberInfo, string> {
                { AccessTools.Field(typeof(DungeonData), "Entrance"), "GunSoulResetTarget" },
                { AccessTools.Field(typeof(ExtraLifeItem), "LastActivatedBonfire"), "GunSoulOriginalBonfire" },
                { AccessTools.Method(typeof(RoomHandler), "GetCenteredVisibleClearSpot", new Type[] { typeof(int), typeof(int) }), "GunSoulResetCell" },
                { AccessTools.Method(typeof(RoomHandler), "ResetPredefinedRoomLikeDarkSouls"), "GunSoulResetRooms" },
                { AccessTools.Method(typeof(HealthHaver), "set_Armor"), "GunSoulResetArmor" },
                { AccessTools.Method(typeof(GameManager), "ForceUnpause"), "GunSoulResetUnpause" },
                { AccessTools.Method(typeof(PlayerController), "set_CurrentInputState"), "GunSoulResetInput" },
                { AccessTools.Method(typeof(PlayerController), "DoInitialFallSpawn"), "GunSoulResetFallSpawn" },
                { AccessTools.Method(typeof(Pixelator), "FadeToBlack"), "GunSoulResetFade" }
            };
            foreach (CodeInstruction original in instructions)
            {
                CodeInstruction instruction = new CodeInstruction(original);
                string name;
                MemberInfo member = instruction.operand as MemberInfo;
                if (member != null && sites.TryGetValue(member, out name))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), name);
                }
                yield return instruction;
            }
        }

        public static IEnumerable<CodeInstruction> GunSoulRoomTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> body = new List<CodeInstruction>();
            foreach (CodeInstruction instruction in instructions) body.Add(new CodeInstruction(instruction));
            FieldInfo dependencies = AccessTools.Field(typeof(RoomHandler), "DarkSoulsRoomResetDependencies");
            int skip = body.FindIndex(instruction => instruction.LoadsField(dependencies)) - 1;
            if (skip < 1) throw new MissingMemberException("RoomHandler.DarkSoulsRoomResetDependencies");
            object normal = body[skip - 1].operand;
            CodeInstruction player = new CodeInstruction(OpCodes.Ldarg_0);
            player.labels.AddRange(body[0].labels);
            yield return player;
            yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "GunSoulRoomShouldReset"));
            yield return new CodeInstruction(OpCodes.Brtrue, normal);
            int placement = body.FindIndex(instruction => instruction.operand is FieldInfo
                && ((FieldInfo)instruction.operand).Name == "IsProceduralRoom") - 2;
            if (placement < 0) throw new MissingMemberException("RoomHandler.IsProceduralRoom");
            int occlusion = body.FindIndex(instruction => instruction.operand is MethodInfo
                && ((MethodInfo)instruction.operand).Name == "ProcessOcclusionChange") - 5;
            if (occlusion < 0) throw new MissingMemberException("RoomHandler.ProcessOcclusionChange");
            MethodInfo pixels = AccessTools.PropertyGetter(typeof(Pixelator), "Instance");
            while (occlusion >= 0 && !body[occlusion].Calls(pixels)) occlusion--;
            if (occlusion < 0) throw new MissingMemberException("Pixelator.Instance");
            int placementJump = body.FindIndex(placement, instruction =>
                (instruction.opcode == OpCodes.Br || instruction.opcode == OpCodes.Br_S)
                && instruction.operand is Label
                && body[occlusion].labels.Contains((Label)instruction.operand));
            if (placementJump < 0) throw new MissingMemberException("RoomHandler GunSoul placement branch");
            object placementEnd = body[placementJump].operand;
            MethodInfo placeable = AccessTools.Method(typeof(DungeonPlaceable), "InstantiateObject",
                new Type[] { typeof(RoomHandler), typeof(IntVector2), typeof(bool), typeof(bool) });
            MethodInfo actors = AccessTools.Method(typeof(DungeonPlaceableBehaviour), "InstantiateObjectOnlyActors");
            MethodInfo objects = AccessTools.Method(typeof(DungeonPlaceableBehaviour), "InstantiateObject");
            MethodInfo fields = AccessTools.Method(typeof(RoomHandler), "HandleFields");
            for (int index = skip; index < body.Count; index++)
            {
                CodeInstruction instruction = body[index];
                if (index == placement)
                {
                    CodeInstruction scope = new CodeInstruction(OpCodes.Ldarg_0);
                    scope.labels.AddRange(instruction.labels);
                    instruction.labels.Clear();
                    yield return scope;
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "GunSoulReplayPlacement"));
                    yield return new CodeInstruction(OpCodes.Brtrue, placementEnd);
                }
                string adapter = instruction.LoadsField(GunSoulActiveEnemies) ? "GunSoulRoomEnemies"
                    : instruction.Calls(placeable) ? "GunSoulResetPlaceable"
                    : instruction.Calls(actors) ? "GunSoulResetActors"
                    : instruction.Calls(objects) ? "GunSoulResetObjects"
                    : instruction.Calls(fields) ? "GunSoulResetFields" : null;
                if (adapter != null)
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), adapter);
                }
                yield return instruction;
            }
        }

        public static bool GunSoulRoomShouldReset(RoomHandler room)
        {
            return GunSoulResetOwnershipCore.GunSoulRoomShouldReset(room);
        }

        public static List<AIActor> GunSoulRoomEnemies(RoomHandler room)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin != null && plugin.IsClient && plugin.gunSoulReset != null && plugin.gunSoulReset.running
                ? null : (List<AIActor>)GunSoulActiveEnemies.GetValue(room);
        }

        public static void GunSoulResetRooms(RoomHandler room)
        {
            GunSoulResetOwnershipCore.GunSoulResetRooms(room);
        }

        public static GameObject GunSoulResetPlaceable(DungeonPlaceable placeable, RoomHandler room,
            IntVector2 location, bool onlyActors, bool deferConfiguration)
        {
            return GunSoulResetOwnershipCore.GunSoulResetPlaceable(placeable, room, location, onlyActors, deferConfiguration);
        }

        public static GameObject GunSoulResetActors(DungeonPlaceableBehaviour prefab, RoomHandler room,
            IntVector2 location, bool deferConfiguration)
        {
            return GunSoulResetOwnershipCore.GunSoulResetActors(prefab, room, location, deferConfiguration);
        }

        public static GameObject GunSoulResetObjects(DungeonPlaceableBehaviour prefab, RoomHandler room,
            IntVector2 location, bool deferConfiguration)
        {
            return GunSoulResetOwnershipCore.GunSoulResetObjects(prefab, room, location, deferConfiguration);
        }

        public static void GunSoulResetFields(RoomHandler room, PrototypePlacedObjectData placed, GameObject result)
        {
            GunSoulResetOwnershipCore.GunSoulResetFields(room, placed, result);
        }

        public static bool GunSoulReplayPlacement(RoomHandler room)
        {
            return GunSoulResetOwnershipCore.GunSoulReplayPlacement(room);
        }

        public static RoomHandler GunSoulResetTarget(DungeonData data)
        {
            return GunSoulResetOwnershipCore.GunSoulResetTarget(data);
        }

        public static GameObject GunSoulOriginalBonfire()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin != null && plugin.gunSoulReset != null && plugin.gunSoulReset.running
                ? null : ExtraLifeItem.LastActivatedBonfire;
        }

        public static IntVector2 GunSoulResetCell(RoomHandler room, int width, int height)
        {
            return GunSoulResetOwnershipCore.GunSoulResetCell(room, width, height);
        }

        public static void GunSoulResetArmor(HealthHaver health, float armor)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.gunSoulReset == null || !plugin.gunSoulReset.running
                || plugin.gunSoulReset.frame.selected == (plugin.IsClient ? plugin.mySlot : 0)) health.Armor = armor;
        }

        public static void GunSoulResetUnpause(GameManager manager)
        {
            if (Instance == null || Instance.gunSoulReset == null || !Instance.gunSoulReset.running) manager.ForceUnpause();
        }

        public static void GunSoulResetInput(PlayerController player, PlayerInputState state)
        {
            if (Instance == null || Instance.gunSoulReset == null || !Instance.gunSoulReset.running) player.CurrentInputState = state;
        }

        public static void GunSoulResetFallSpawn(PlayerController player, float delay)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.IsClient && plugin.gunSoulReset != null && plugin.gunSoulReset.running)
            {
                if (plugin.gunSoulReset.frame.selected != plugin.mySlot) return;
                GunSoulRecoveryRevival revival = plugin.gunSoulRecoveryRevival;
                IEnumerator native = (IEnumerator)AccessTools.Method(typeof(PlayerController), "HandleFallSpawn")
                    .Invoke(player, new object[] { delay });
                revival.landing = new GunSoulRecoveryNativeIterator(plugin, revival, native);
                player.StartCoroutine(revival.landing);
                return;
            }
            if (plugin == null || plugin.gunSoulReset == null || !plugin.gunSoulReset.running
                || plugin.gunSoulReset.frame.selected == 0) player.DoInitialFallSpawn(delay);
        }

        public static void GunSoulResetFade(Pixelator pixelator, float duration, bool reverse, float hold)
        {
            GunSoulResetOwnershipCore.GunSoulResetFade(pixelator, duration, reverse, hold);
        }

        static partial void OnGunSoulWorldObstacleReinitialized(object obstacle);
    }
}
