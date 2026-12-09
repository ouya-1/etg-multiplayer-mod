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
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.gunSoulReset != null && plugin.gunSoulReset.running && plugin.IsClient)
            {
                GunSoulResetWire.Step step = plugin.gunSoulReset.steps[plugin.gunSoulReset.stepCursor++];
                GunSoulRoomReward.SetValue(room, step.rewarded);
                return step.reset;
            }
            bool rewarded = (bool)GunSoulRoomReward.GetValue(room);
            bool reset = GameManager.Instance.PrimaryPlayer.CurrentRoom != room
                && (room.visibility != RoomHandler.VisibilityStatus.OBSCURED
                    || (plugin != null && plugin.gunSoulReset != null && plugin.gunSoulReset.running
                        && plugin.gunSoulVisitedRooms.Contains(room)))
                && !(room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS && rewarded);
            if (plugin != null && plugin.gunSoulReset != null && plugin.gunSoulReset.running)
            {
                plugin.gunSoulReset.steps.Add(new GunSoulResetWire.Step { x = (short)room.area.basePosition.x,
                    y = (short)room.area.basePosition.y, reset = reset, rewarded = rewarded });
                if (reset)
                {
                    List<AIActor> actors = (List<AIActor>)GunSoulActiveEnemies.GetValue(room);
                    if (actors != null)
                        foreach (KeyValuePair<int, EnemyState> enemy in plugin.enemyStates)
                            if (actors.Contains(enemy.Value.actor)) plugin.silentRetiredEnemyIds.Add(enemy.Key);
                }
            }
            return reset;
        }

        public static List<AIActor> GunSoulRoomEnemies(RoomHandler room)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin != null && plugin.IsClient && plugin.gunSoulReset != null && plugin.gunSoulReset.running
                ? null : (List<AIActor>)GunSoulActiveEnemies.GetValue(room);
        }

        public static void GunSoulResetRooms(RoomHandler room)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.gunSoulReset == null || !plugin.IsClient || !plugin.gunSoulReset.running)
            { room.ResetPredefinedRoomLikeDarkSouls(); return; }
            GunSoulResetPlan plan = plugin.gunSoulReset;
            if (plan.roomsApplied) return;
            plan.roomsApplied = true;
            bool previous = plugin.applyingNetworkRoom;
            plugin.applyingNetworkRoom = true;
            try
            {
                while (plan.stepCursor < plan.steps.Count)
                {
                    GunSoulResetWire.Step step = plan.steps[plan.stepCursor];
                    if (step.kind != 1) throw new InvalidOperationException("GunSoul room plan order");
                    GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(new IntVector2(step.x, step.y))
                        .ResetPredefinedRoomLikeDarkSouls();
                }
            }
            finally { plugin.applyingNetworkRoom = previous; }
        }

        public static GameObject GunSoulResetPlaceable(DungeonPlaceable placeable, RoomHandler room,
            IntVector2 location, bool onlyActors, bool deferConfiguration)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.IsClient && plugin.gunSoulReset != null && plugin.gunSoulReset.running) return null;
            int variant;
            GameObject result = placeable.InstantiateObject(room, location, out variant, -1, onlyActors, deferConfiguration);
            if (plugin != null && plugin.gunSoulReset != null && plugin.gunSoulReset.running
                && result != null && result.GetComponent<AIActor>() == null)
                plugin.gunSoulReset.capturedObjects[result] = new GunSoulResetWire.Step { kind = 3, spawnKind = 1,
                    x = (short)room.area.basePosition.x, y = (short)room.area.basePosition.y,
                    variant = (short)variant, locationX = (short)location.x, locationY = (short)location.y };
            return result;
        }

        public static GameObject GunSoulResetActors(DungeonPlaceableBehaviour prefab, RoomHandler room,
            IntVector2 location, bool deferConfiguration)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.IsClient && plugin.gunSoulReset != null && plugin.gunSoulReset.running
                && prefab.GetComponent<AIActor>() != null) return null;
            GameObject result = prefab.InstantiateObjectOnlyActors(room, location, deferConfiguration);
            if (plugin != null && !plugin.IsClient && plugin.gunSoulReset != null && plugin.gunSoulReset.running
                && result != null && result.GetComponent<AIActor>() == null)
                plugin.gunSoulReset.capturedObjects[result] = new GunSoulResetWire.Step { kind = 3, spawnKind = 2,
                    x = (short)room.area.basePosition.x, y = (short)room.area.basePosition.y,
                    locationX = (short)location.x, locationY = (short)location.y };
            return result;
        }

        public static GameObject GunSoulResetObjects(DungeonPlaceableBehaviour prefab, RoomHandler room,
            IntVector2 location, bool deferConfiguration)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.IsClient && plugin.gunSoulReset != null && plugin.gunSoulReset.running
                && prefab.GetComponent<AIActor>() != null) return null;
            GameObject result = prefab.InstantiateObject(room, location, deferConfiguration);
            if (plugin != null && !plugin.IsClient && plugin.gunSoulReset != null && plugin.gunSoulReset.running
                && result != null && result.GetComponent<AIActor>() == null)
                plugin.gunSoulReset.capturedObjects[result] = new GunSoulResetWire.Step { kind = 3, spawnKind = 3,
                    x = (short)room.area.basePosition.x, y = (short)room.area.basePosition.y,
                    locationX = (short)location.x, locationY = (short)location.y };
            return result;
        }

        public static void GunSoulResetFields(RoomHandler room, PrototypePlacedObjectData placed, GameObject result)
        {
            room.HandleFields(placed, result);
            EtgMultiplayerPlugin plugin = Instance;
            GunSoulResetWire.Step step;
            if (plugin == null || plugin.gunSoulReset == null || !plugin.gunSoulReset.running
                || !plugin.gunSoulReset.capturedObjects.TryGetValue(result, out step)) return;
            RuntimePrototypeRoomData prototype = room.area.runtimePrototypeData;
            for (int layer = -1; layer < prototype.additionalObjectLayers.Count; layer++)
            {
                List<PrototypePlacedObjectData> objects = layer < 0 ? prototype.placedObjects : prototype.additionalObjectLayers[layer].placedObjects;
                int index = objects.IndexOf(placed);
                if (index < 0) continue;
                step.layer = (short)layer;
                step.objectIndex = (ushort)index;
                step.positionX = result.transform.position.x;
                step.positionY = result.transform.position.y;
                step.positionZ = result.transform.position.z;
                plugin.TrackGunSoulWorldObject(step, result, room);
                plugin.gunSoulReset.steps.Add(step);
                plugin.gunSoulReset.capturedObjects.Remove(result);
                break;
            }
        }

        public static bool GunSoulReplayPlacement(RoomHandler room)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.gunSoulReset == null || !plugin.gunSoulReset.running) return false;
            GunSoulResetPlan plan = plugin.gunSoulReset;
            RuntimePrototypeRoomData prototype = room.area.runtimePrototypeData;
            if (!plugin.IsClient)
            {
                plan.steps.Add(new GunSoulResetWire.Step { kind = 2, x = (short)room.area.basePosition.x, y = (short)room.area.basePosition.y });
                return false;
            }
            GunSoulResetWire.Step marker = plan.steps[plan.stepCursor++];
            if (marker.kind != 2) throw new InvalidOperationException("GunSoul placement plan order");
            while (plan.stepCursor < plan.steps.Count && plan.steps[plan.stepCursor].kind == 3)
            {
                GunSoulResetWire.Step step = plan.steps[plan.stepCursor++];
                PrototypePlacedObjectData placed = step.layer < 0 ? prototype.placedObjects[step.objectIndex]
                    : prototype.additionalObjectLayers[step.layer].placedObjects[step.objectIndex];
                IntVector2 location = new IntVector2(step.locationX, step.locationY);
                GameObject result = step.spawnKind == 1
                    ? DungeonPlaceableUtility.InstantiateDungeonPlaceableOnlyActors(
                        placed.placeableContents.variantTiers[step.variant].GetOrLoadPlaceableObject, room, location, false)
                    : step.spawnKind == 2 ? placed.nonenemyBehaviour.InstantiateObjectOnlyActors(room, location)
                    : placed.nonenemyBehaviour.InstantiateObject(room, location);
                result.transform.position = new Vector3(step.positionX, step.positionY, step.positionZ);
                SpeculativeRigidbody body = result.GetComponent<SpeculativeRigidbody>();
                if (body != null)
                {
                    body.Reinitialize();
                    OnGunSoulWorldObstacleReinitialized(body);
                }
                IPlayerInteractable[] interactables = result.GetInterfacesInChildren<IPlayerInteractable>();
                foreach (IPlayerInteractable interactable in interactables) room.RegisterInteractable(interactable);
                room.HandleFields(placed, result);
                result.transform.parent = room.hierarchyParent;
                plugin.TrackGunSoulWorldObject(step, result, room);
                Dictionary<int, RoomEventTriggerArea> triggers = (Dictionary<int, RoomEventTriggerArea>)GunSoulTriggerMap.GetValue(room);
                if (placed.linkedTriggerAreaIDs != null && triggers != null)
                    foreach (int trigger in placed.linkedTriggerAreaIDs)
                        if (triggers.ContainsKey(trigger)) triggers[trigger].AddGameObject(result);
                PathMover path = result.GetComponent<PathMover>();
                if (placed.assignedPathIDx != -1 && path != null)
                {
                    path.Path = prototype.paths[placed.assignedPathIDx];
                    path.PathStartNode = placed.assignedPathStartNode;
                    path.RoomHandler = room;
                }
            }
            List<PrototypeRoomObjectLayer> reinforcements = (List<PrototypeRoomObjectLayer>)GunSoulReinforcements.GetValue(room);
            if (reinforcements != null) reinforcements.Clear();
            return true;
        }

        public static RoomHandler GunSoulResetTarget(DungeonData data)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.gunSoulReset == null || !plugin.gunSoulReset.running) return data.Entrance;
            if (!plugin.IsClient)
                plugin.gunSoulReset.target = plugin.networkGunSoulBonfire ?? data.Entrance;
            return plugin.gunSoulReset.target;
        }

        public static GameObject GunSoulOriginalBonfire()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin != null && plugin.gunSoulReset != null && plugin.gunSoulReset.running
                ? null : ExtraLifeItem.LastActivatedBonfire;
        }

        public static IntVector2 GunSoulResetCell(RoomHandler room, int width, int height)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.gunSoulReset == null || !plugin.gunSoulReset.running)
                return room.GetCenteredVisibleClearSpot(width, height);
            GunSoulResetWire.Frame frame = plugin.gunSoulReset.frame;
            if (!plugin.IsClient)
            {
                IntVector2 cell = room.GetCenteredVisibleClearSpot(width, height);
                frame.targetX = (short)room.area.basePosition.x;
                frame.targetY = (short)room.area.basePosition.y;
                frame.cellX = (short)cell.x;
                frame.cellY = (short)cell.y;
            }
            return new IntVector2(frame.cellX, frame.cellY);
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
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.gunSoulReset != null && plugin.gunSoulReset.running && reverse)
            {
                plugin.gunSoulReset.fadeDuration = duration;
                plugin.gunSoulReset.fadeHold = hold;
            }
            else pixelator.FadeToBlack(duration, reverse, hold);
        }

        static partial void OnGunSoulWorldObstacleReinitialized(object obstacle);
    }
}
