using System;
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
        private static void FindSleepingChestCarrySourcePostfix(EtgMultiplayerPlugin __instance, int id,
            Vector2 position, ref Chest __result)
        {
            if (__instance == null || !MasteryHiddenFloorRules.ShouldWakeSleepingTargetOnHost(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted, __result != null))
            {
                return;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            Chest[] chests = HiddenFloorCandidates<Chest>();
            for (int i = 0; i < chests.Length; i++)
            {
                Chest chest = chests[i];
                if (chest == null || !chest.gameObject.scene.IsValid()) continue;
                if (EnvironmentId(EnvironmentChest, chest) != id) continue;
                Vector2 actual = chest.transform.position;
                if (Math.Abs(actual.x - position.x) > 1.5f
                    || Math.Abs(actual.y - position.y) > 1.5f) continue;
                __instance.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(chest, gm.Dungeon), chest.transform);
                __result = chest;
                return;
            }
            MirrorController[] mirrors = HiddenFloorCandidates<MirrorController>();
            for (int i = 0; i < mirrors.Length; i++)
            {
                MirrorController mirror = mirrors[i];
                if (mirror == null || !mirror.gameObject.scene.IsValid() || mirror.ChestSprite != null) continue;
                Vector2 mirrorPos = mirror.transform.position;
                if (!MasteryHiddenFloorRules.IsNearExpectedMirrorChestPosition(
                    mirrorPos.x, mirrorPos.y, position.x, position.y))
                {
                    continue;
                }
                __instance.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(mirror, gm.Dungeon), mirror.transform);
                if (MasteryMirrorStartMethod != null)
                {
                    try { MasteryMirrorStartMethod.Invoke(mirror, null); }
                    catch (Exception e) { __instance.LogBoth("Mirror wake Start failed: " + e.Message); }
                }
                if (mirror.ChestSprite == null) continue;
                Chest chest = mirror.ChestSprite.GetComponent<Chest>();
                if (chest == null || EnvironmentId(EnvironmentChest, chest) != id) continue;
                Vector2 actual = chest.transform.position;
                if (Math.Abs(actual.x - position.x) > 1.5f
                    || Math.Abs(actual.y - position.y) > 1.5f)
                {
                    continue;
                }
                __result = chest;
                return;
            }
        }

        private static void FindSleepingTruthChestPostfix(int id, ref Chest __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !MasteryHiddenFloorRules.ShouldWakeSleepingTargetOnHost(
                !plugin.IsClient && plugin.hosting, plugin.sessionStarted, __result != null))
            {
                return;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            Chest[] chests = HiddenFloorCandidates<Chest>();
            for (int i = 0; i < chests.Length; i++)
            {
                Chest chest = chests[i];
                if (chest == null || !chest.gameObject.scene.IsValid() || !chest.IsTruthChest) continue;
                if (EnvironmentId(EnvironmentChest, chest) != id) continue;
                plugin.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(chest, gm.Dungeon), chest.transform);
                __result = chest;
                return;
            }
        }

        private static void WakeRatTrapdoorBeforeRequestPrefix(EtgMultiplayerPlugin __instance, RatTrapdoorMessage value)
        {
            if (__instance == null || value == null) return;
            if (!MasteryHiddenFloorRules.ShouldWakeSleepingTargetOnHost(
                !__instance.IsClient && __instance.hosting,
                __instance.sessionStarted,
                __instance.ratTrapdoors.ContainsKey(value.Id)))
            {
                return;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            ResourcefulRatMinesHiddenTrapdoor[] doors = HiddenFloorCandidates<ResourcefulRatMinesHiddenTrapdoor>();
            for (int i = 0; i < doors.Length; i++)
            {
                ResourcefulRatMinesHiddenTrapdoor door = doors[i];
                if (door == null || !door.gameObject.scene.IsValid()) continue;
                if (EnvironmentId(RatTrapdoorWire.EnvironmentKind, door) != value.Id) continue;
                RoomHandler room = ResolveHiddenFloorRoom(door, gm.Dungeon);
                __instance.WakeHiddenFloorRoom(room, door.transform);
                __instance.BindRatTrapdoor(door);
                return;
            }
        }

        private static void WakeSellCellBeforePickupDropPrefix(EtgMultiplayerPlugin __instance, PeerHandle source)
        {
            if (__instance == null || !__instance.hosting || !__instance.sessionStarted || __instance.IsClient) return;
            Peer connection;
            if (!__instance.peers.TryGetValue(source, out connection) || connection == null || connection.assignedSlot <= 0) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            RoomHandler remoteRoom = RemoteRoomAt(connection, gm.Dungeon);
            if (remoteRoom == null) return;
            __instance.WakeSellCellsInRoom(HiddenFloorCandidates<SellCellController>(), remoteRoom, gm.Dungeon);
        }

        private void WakeSellCellsInRoom(SellCellController[] cells, RoomHandler remoteRoom, Dungeon dungeon)
        {
            for (int i = 0; i < cells.Length; i++)
            {
                SellCellController sell = cells[i];
                if (sell == null || !sell.gameObject.scene.IsValid()) continue;
                RoomHandler sellRoom = sell.GetAbsoluteParentRoom() ?? ResolveHiddenFloorRoom(sell, dungeon);
                if (sellRoom == remoteRoom)
                {
                    WakeHiddenFloorRoom(sellRoom, sell.transform);
                }
            }
        }

        private static void TryResolveSleepingDoorObjectPostfix(EtgMultiplayerPlugin __instance,
            object target, bool __result)
        {
            if (!__result || __instance.IsClient || !__instance.hosting || !__instance.sessionStarted) return;
            BraveBehaviour door = (BraveBehaviour)target;
            if (door.gameObject.activeInHierarchy) return;
            RoomHandler room = ResolveHiddenFloorRoom(door, GameManager.Instance.Dungeon);
            __instance.WakeHiddenFloorRoom(room, door.transform);
        }

        private static void SettleInactiveDoorUnlockPostfix(object target)
        {
            InteractableLock interactableLock = target as InteractableLock;
            if (interactableLock != null && interactableLock.gameObject != null
                && !interactableLock.gameObject.activeInHierarchy && !interactableLock.IsLocked)
            {
                if (interactableLock.spriteAnimator != null)
                {
                    interactableLock.spriteAnimator.AnimationCompleted = null;
                    interactableLock.spriteAnimator.Stop();
                }
                interactableLock.gameObject.SetActive(false);
                return;
            }
            DungeonDoorController door = target as DungeonDoorController;
            if (door != null && door.gameObject != null
                && !door.gameObject.activeInHierarchy && !door.isLocked)
            {
                if (door.LockAnimator != null)
                {
                    door.LockAnimator.AnimationCompleted = null;
                    door.LockAnimator.Stop();
                    if (door.LockAnimator.gameObject != null) door.LockAnimator.gameObject.SetActive(false);
                }
                if (door.ChainsAnimator != null)
                {
                    door.ChainsAnimator.AnimationCompleted = null;
                    door.ChainsAnimator.Stop();
                    if (door.ChainsAnimator.gameObject != null) door.ChainsAnimator.gameObject.SetActive(false);
                }
            }
        }

        private static void WakeSecretWallsBeforeHostBlankPrefix(EtgMultiplayerPlugin __instance, PendingBlankReplay pending)
        {
            if (__instance == null || pending == null) return;
            if (!MasteryHiddenFloorRules.ShouldWakeSecretWallsForHostBlank(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted, pending.breaksWalls))
            {
                return;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            IntVector2 cell = new IntVector2(Mathf.FloorToInt(pending.center.x), Mathf.FloorToInt(pending.center.y));
            if (!gm.Dungeon.data.CheckInBoundsAndValid(cell.x, cell.y)) return;
            RoomHandler blankRoom = gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell);
            if (blankRoom == null) return;

            __instance.WakeHiddenFloorRoom(blankRoom, null);
            MajorBreakable[] breakables = HiddenFloorCandidates<MajorBreakable>();
            for (int i = 0; i < breakables.Length; i++)
            {
                MajorBreakable mb = breakables[i];
                if (mb == null || !mb.gameObject.scene.IsValid() || !mb.IsSecretDoor || mb.gameObject.activeInHierarchy) continue;
                if (ResolveHiddenFloorRoom(mb, gm.Dungeon) == blankRoom)
                {
                    __instance.WakeHiddenFloorRoom(blankRoom, mb.transform);
                }
            }
        }

        private static void WakeFireplaceBeforeRequestPrefix(EtgMultiplayerPlugin __instance, byte[] packet)
        {
            if (__instance == null || packet == null || __instance.IsClient || !__instance.hosting) return;
            if (!__instance.EnvironmentSceneReady()) return;
            FireplaceEvent value = new FireplaceEvent();
            if (!FireplaceWire.TryRead(packet, Magic, ProtocolRevision, true, out value)) return;
            if (!MasteryHiddenFloorRules.ShouldWakeSleepingTargetOnHost(
                true, __instance.sessionStarted, FindFireplaceBinding(value) != null))
            {
                return;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            FireplaceController[] fps = HiddenFloorCandidates<FireplaceController>();
            for (int i = 0; i < fps.Length; i++)
            {
                FireplaceController fp = fps[i];
                if (fp == null || !fp.gameObject.scene.IsValid()) continue;
                if (EnvironmentId(FireplaceWire.EnvironmentKind, fp) != value.Id) continue;
                Vector3 position = fp.transform.position;
                if (Math.Abs(position.x - value.X) > 1f / 16f || Math.Abs(position.y - value.Y) > 1f / 16f) continue;
                RoomHandler room = ResolveHiddenFloorRoom(fp, gm.Dungeon);
                __instance.WakeHiddenFloorRoom(room, fp.transform);
                RegisterFireplaceBinding(fp, gm.Dungeon);
            }
        }

        private static void FindSleepingSimpleSecretSwitchPostfix(int id, Vector2 position, ref SimpleSecretRoomTrigger __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __result != null) return;
            bool hostWake = MasteryHiddenFloorRules.ShouldWakeSleepingTargetOnHost(
                !plugin.IsClient && plugin.hosting, plugin.sessionStarted, __result != null);
            if (!hostWake && !plugin.IsClient) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            SimpleSecretRoomTrigger nearest = null;
            float best = 4f;
            SimpleSecretRoomTrigger[] switches = HiddenFloorCandidates<SimpleSecretRoomTrigger>();
            for (int i = 0; i < switches.Length; i++)
            {
                SimpleSecretRoomTrigger sw = switches[i];
                if (sw == null || !sw.gameObject.scene.IsValid()) continue;
                if (EnvironmentId(EnvironmentTrap, sw) == id)
                {
                    nearest = sw;
                    break;
                }
                float sq = ((Vector2)sw.transform.position - position).sqrMagnitude;
                if (sq <= best)
                {
                    best = sq;
                    nearest = sw;
                }
            }
            if (nearest != null)
            {
                if (hostWake)
                    plugin.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(nearest, gm.Dungeon), nearest.transform);
                __result = nearest;
            }
        }

        private static void FindSleepingBabyDragunJailPostfix(int id, Vector2 position, ref BabyDragunJailController __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !MasteryHiddenFloorRules.ShouldWakeSleepingTargetOnHost(
                !plugin.IsClient && plugin.hosting, plugin.sessionStarted, __result != null))
            {
                return;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            BabyDragunJailController nearest = null;
            float best = 4f;
            BabyDragunJailController[] jails = HiddenFloorCandidates<BabyDragunJailController>();
            for (int i = 0; i < jails.Length; i++)
            {
                BabyDragunJailController jail = jails[i];
                if (jail == null || !jail.gameObject.scene.IsValid()) continue;
                if (EnvironmentId(EnvironmentTrap, jail) == id)
                {
                    nearest = jail;
                    break;
                }
                float sq = ((Vector2)jail.transform.position - position).sqrMagnitude;
                if (sq <= best)
                {
                    best = sq;
                    nearest = jail;
                }
            }
            if (nearest != null)
            {
                plugin.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(nearest, gm.Dungeon), nearest.transform);
                __result = nearest;
            }
        }

        private static T FindSleepingEnvTarget<T>(byte envKind, int id, Vector2 position, float maxSqrDistance,
            bool allowNearestFallback) where T : Component
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !MasteryHiddenFloorRules.ShouldWakeSleepingTargetOnHost(
                !plugin.IsClient && plugin.hosting, plugin.sessionStarted, false))
            {
                return null;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return null;

            T nearest = null;
            float best = maxSqrDistance;
            T[] candidates = HiddenFloorCandidates<T>();
            for (int i = 0; i < candidates.Length; i++)
            {
                T item = candidates[i];
                if (item == null || item.transform == null || !item.gameObject.scene.IsValid()) continue;
                float sq = ((Vector2)item.transform.position - position).sqrMagnitude;
                if (!allowNearestFallback && sq > maxSqrDistance) continue;
                if (EnvironmentId(envKind, item) == id)
                {
                    plugin.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(item, gm.Dungeon), item.transform);
                    return item;
                }
                if (allowNearestFallback && sq <= best)
                {
                    best = sq;
                    nearest = item;
                }
            }
            if (nearest != null)
            {
                plugin.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(nearest, gm.Dungeon), nearest.transform);
            }
            return nearest;
        }

        private static void FindSleepingHangingPostfix(int id, Vector2 position, ref HangingObjectController __result)
        {
            if (__result == null) __result = FindSleepingEnvTarget<HangingObjectController>(EnvironmentTrap, id, position, 64f, false);
        }

        private static void FindSleepingTrapPostfix(int id, Vector2 position, ref BasicTrapController __result)
        {
            if (__result == null) __result = FindSleepingEnvTarget<BasicTrapController>(EnvironmentTrap, id, position, 64f, false);
        }

        private static void FindSleepingCrushDoorPostfix(int id, Vector2 position, ref ForgeCrushDoorController __result)
        {
            if (__result == null) __result = FindSleepingEnvTarget<ForgeCrushDoorController>(EnvironmentTrap, id, position, 4f, true);
        }

        private static void FindSleepingAlarmMushroomPostfix(int id, Vector2 position, ref AlarmMushroom __result)
        {
            if (__result == null) __result = FindSleepingEnvTarget<AlarmMushroom>(EnvironmentTrap, id, position, 4f, true);
        }

        private static void FindSleepingInvisibleBridgePostfix(int id, Vector2 position, ref InvisibleBridgeMaker __result)
        {
            if (__result == null) __result = FindSleepingEnvTarget<InvisibleBridgeMaker>(EnvironmentTrap, id, position, 4f, true);
        }

        private static void FindSleepingGungeonEggPostfix(int id, Vector2 position, ref GungeonEggItem __result)
        {
            if (__result != null) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !MasteryHiddenFloorRules.ShouldWakeSleepingTargetOnHost(
                !plugin.IsClient && plugin.hosting, plugin.sessionStarted, false))
            {
                return;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            GungeonEggItem nearest = null;
            float best = 9f;
            GungeonEggItem[] eggs = HiddenFloorCandidates<GungeonEggItem>();
            for (int i = 0; i < eggs.Length; i++)
            {
                GungeonEggItem egg = eggs[i];
                if (egg == null || egg.transform == null || !egg.gameObject.scene.IsValid()) continue;
                if (EnvironmentId(EnvironmentTrap, egg) == id)
                {
                    plugin.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(egg, gm.Dungeon), egg.transform);
                    __result = egg;
                    return;
                }
                bool broken = GungeonEggBrokenField != null && (bool)GungeonEggBrokenField.GetValue(egg);
                if (broken) continue;
                float sq = ((Vector2)egg.transform.position - position).sqrMagnitude;
                if (sq <= best)
                {
                    best = sq;
                    nearest = egg;
                }
            }
            if (nearest != null)
            {
                plugin.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(nearest, gm.Dungeon), nearest.transform);
                __result = nearest;
            }
        }

        private static void FindSleepingFlamePipePostfix(int id, Vector2 position, ref ForgeFlamePipeController __result)
        {
            if (__result == null) __result = FindSleepingEnvTarget<ForgeFlamePipeController>(EnvironmentTrap, id, position, 4f, true);
        }

        private static void FindSleepingBrazierPostfix(int id, Vector2 position, ref BrazierController __result)
        {
            if (__result == null) __result = FindSleepingEnvTarget<BrazierController>(EnvironmentTrap, id, position, 4f, true);
        }

        private static void FindSleepingMineCartSwitchPostfix(int id, Vector2 position, ref MineCartSwitch __result)
        {
            if (__result == null) __result = FindSleepingEnvTarget<MineCartSwitch>(EnvironmentTrap, id, position, 4f, true);
        }

        private static void FindSleepingColumnPostfix(int id, Vector2 position, ref BreakableColumn __result)
        {
            if (__result == null) __result = FindSleepingEnvTarget<BreakableColumn>(EnvironmentColumn, id, position, 64f, false);
        }

        private static void WakeKickableBeforeRequestPrefix(EtgMultiplayerPlugin __instance, byte[] packet)
        {
            if (__instance == null || packet == null || __instance.IsClient || !__instance.hosting
                || !__instance.EnvironmentSceneReady())
            {
                return;
            }
            KickableEvent value;
            if (!KickableWire.TryRead(packet, Magic, ProtocolRevision, true, out value)) return;
            if (!MasteryHiddenFloorRules.ShouldWakeSleepingTargetOnHost(
                true, __instance.sessionStarted, FindKickable(value.Id) != null))
            {
                return;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            KickableObject[] items = HiddenFloorCandidates<KickableObject>();
            for (int i = 0; i < items.Length; i++)
            {
                KickableObject item = items[i];
                if (item == null || !item.gameObject.scene.IsValid()) continue;
                MinorBreakable minor = item.GetComponent<MinorBreakable>();
                if (minor == null || ComputeEnvironmentId(EnvironmentMinor, minor) != value.Id) continue;
                __instance.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(item, gm.Dungeon), item.transform);
                KickableStartPostfix(item);
                return;
            }
        }

        private static void EnsureTorchBinding(TorchController torch, Dungeon dungeon)
        {
            if (torch == null || dungeon == null) return;
            for (int i = 0; i < torchBindings.Count; i++)
            {
                TorchBinding existing = torchBindings[i];
                if (existing != null && existing.Torch == torch && existing.Dungeon == dungeon) return;
            }
            torchBindings.Add(new TorchBinding
            {
                Torch = torch,
                Dungeon = dungeon,
                Id = EnvironmentId(TorchWire.EnvironmentKind, torch)
            });
        }

        private static void WakeTorchBeforeRequestPrefix(EtgMultiplayerPlugin __instance, TorchEvent value)
        {
            if (__instance == null) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            bool alreadyBound = false;
            for (int i = 0; i < torchBindings.Count; i++)
            {
                TorchBinding binding = torchBindings[i];
                if (binding != null && binding.Torch != null && binding.Dungeon == gm.Dungeon && binding.Id == value.Id)
                {
                    alreadyBound = true;
                    break;
                }
            }
            if (!MasteryHiddenFloorRules.ShouldWakeSleepingTargetOnHost(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted, alreadyBound))
            {
                return;
            }
            TorchController[] torches = HiddenFloorCandidates<TorchController>();
            for (int i = 0; i < torches.Length; i++)
            {
                TorchController torch = torches[i];
                if (torch == null || !torch.gameObject.scene.IsValid()) continue;
                if (EnvironmentId(TorchWire.EnvironmentKind, torch) != value.Id) continue;
                __instance.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(torch, gm.Dungeon), torch.transform);
                EnsureTorchBinding(torch, gm.Dungeon);
                return;
            }
        }

        private static void FindSleepingMineCartHandlePostfix(EtgMultiplayerPlugin __instance, int key,
            Vector2 position, ref MineCartHandle __result)
        {
            if (__instance == null || key <= 0 || !MasteryHiddenFloorRules.ShouldWakeSleepingTargetOnHost(
                !__instance.IsClient && __instance.hosting, __instance.sessionStarted, __result != null))
            {
                return;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            MineCartController[] carts = HiddenFloorCandidates<MineCartController>();
            MineCartController found = null;
            bool exactMatch = false;
            MineCartController nearest = null;
            float best = 1f;
            bool finitePos = IsFinite(position.x) && IsFinite(position.y);
            for (int i = 0; i < carts.Length; i++)
            {
                MineCartController cart = carts[i];
                if (cart == null || !cart.gameObject.scene.IsValid()) continue;
                if (IsMineCartKeyed(cart) && MineCartKey(cart) == key)
                {
                    found = cart;
                    exactMatch = true;
                    break;
                }
                // #1: Forbid binding a cart that already holds a different valid MineCartKey via 1u fallback.
                if (finitePos && !IsMineCartKeyed(cart))
                {
                    float sq = ((Vector2)cart.transform.position - position).sqrMagnitude;
                    if (sq <= best)
                    {
                        best = sq;
                        nearest = cart;
                    }
                }
            }
            if (found == null) found = nearest;
            if (found == null) return;
            __instance.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(found, gm.Dungeon), found.transform);
            MineCartHandle handle = new MineCartHandle
            {
                key = key,
                cart = found,
                mover = found.GetComponent<PathMover>(),
                seat = found.attachTransform,
                verified = exactMatch
            };
            if (__instance.mineCartHandles.Count >= MineCartKeyLimit) __instance.mineCartHandles.Clear();
            __instance.mineCartHandles[key] = handle;
            if (exactMatch) __instance.mineCartMissAt.Remove(key);
            __result = handle;
        }

        private static Dungeon sleepingGunslingCacheDungeon;

        private static TalkDoerLite[] sleepingGunslingCache;

        private static float sleepingGunslingNextEmptyScanAt;

        private static bool HasAliveSleepingGunslingNpc(TalkDoerLite[] cache)
        {
            if (cache == null) return false;
            for (int i = 0; i < cache.Length; i++)
                if (cache[i] != null && cache[i].gameObject.scene.IsValid()) return true;
            return false;
        }

        private static void AcceptSleepingNpcGunslingTargetPostfix(EtgMultiplayerPlugin __instance, int targetKey)
        {
            if (__instance == null || targetKey == 0 || !__instance.sessionStarted) return;
            if (!MasteryHiddenFloorRules.ShouldRetrySleepingGunslingTarget(
                __instance.sessionStarted, targetKey != 0,
                CaptureRecoveryChallengeMode() == (int)ChallengeModeType.None))
            {
                return;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null || gm.Dungeon.data.rooms == null) return;
            RoomHandler target = null;
            System.Collections.Generic.List<RoomHandler> rooms = gm.Dungeon.data.rooms;
            for (int i = 0; i < rooms.Count; i++)
            {
                RoomHandler room = rooms[i];
                if (room != null && NetworkRoomKey(room.area.basePosition) == targetKey)
                {
                    target = room;
                    break;
                }
            }
            if (target == null || !target.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear)) return;
            if (TrapAndNpcLookupRules.NeedsGunslingNpcRescan(
                sleepingGunslingCacheDungeon, gm.Dungeon, sleepingGunslingCache != null,
                HasAliveSleepingGunslingNpc(sleepingGunslingCache),
                Time.unscaledTime, sleepingGunslingNextEmptyScanAt))
            {
                TalkDoerLite[] all = HiddenFloorCandidates<TalkDoerLite>();
                System.Collections.Generic.List<TalkDoerLite> filtered =
                    new System.Collections.Generic.List<TalkDoerLite>(4);
                if (all != null)
                {
                    for (int i = 0; i < all.Length; i++)
                    {
                        TalkDoerLite candidate = all[i];
                        if (candidate == null || !candidate.gameObject.scene.IsValid()) continue;
                        if (candidate.name == "NPC_GunslingKing" || candidate.name == "NPC_GunslingKing(Clone)")
                            filtered.Add(candidate);
                    }
                }
                sleepingGunslingCache = filtered.ToArray();
                sleepingGunslingCacheDungeon = gm.Dungeon;
                sleepingGunslingNextEmptyScanAt = Time.unscaledTime + 5f;
            }
            for (int i = 0; i < sleepingGunslingCache.Length; i++)
            {
                TalkDoerLite npc = sleepingGunslingCache[i];
                if (npc == null || !npc.gameObject.scene.IsValid()) continue;
                RoomHandler source = npc.GetAbsoluteParentRoom() ?? ResolveHiddenFloorRoom(npc, gm.Dungeon);
                if (source == null) continue;
                RoomHandler original = source.injectionTarget;
                bool matches = original == target;
                bool originalExplored = original != null
                    && original.visibility != RoomHandler.VisibilityStatus.OBSCURED
                    && original.visibility != RoomHandler.VisibilityStatus.REOBSCURED;
                __instance.CheckNpcRoomExplored(original, ref originalExplored);
                if (!matches && original != null && originalExplored
                    && !original.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear)
                    && source.distanceFromEntrance > original.distanceFromEntrance)
                {
                    foreach (RoomHandler connected in source.connectedRooms)
                    {
                        if (connected != null && connected.distanceFromEntrance > source.distanceFromEntrance
                            && connected.EverHadEnemies)
                        {
                            matches = connected == target;
                            break;
                        }
                    }
                }
                if (!matches) continue;
                if (ChallengeManager.Instance == null) return;
                ChallengeManager.ChallengeModeType = ChallengeModeType.GunslingKingTemporary;
                ChallengeManager.Instance.GunslingTargetRoom = target;
                target.IsGunslingKingChallengeRoom = true;
                __instance.challengeClock.RequestSnapshot();
                return;
            }
        }
    }
}
