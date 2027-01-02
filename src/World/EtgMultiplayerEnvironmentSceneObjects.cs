using System;
using System.Collections.Generic;
using System.Net;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {

        private void PublishFlamePipeBurst(ForgeFlamePipeController pipe)
        {
            if (pipe == null || !sessionStarted || IsClient) return;
            int id = EnvironmentId(EnvironmentTrap, pipe);
            if (id <= 0) return;
            EnvironmentState state;
            if (!environmentState.environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentTrap, position = pipe.transform.position };
                environmentState.environmentStates[id] = state;
            }
            if (state.terminalTrigger) return;
            state.terminalTrigger = true;
            state.kind = EnvironmentTrap;
            state.position = pipe.transform.position;
            // HandleBurst advances elapsed before its first yield on both host trigger paths.
            state.flamePipeEndsAt = BraveTime.ScaledTimeSinceStartup - BraveTime.DeltaTime + pipe.TimeToSpew;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            if (verboseLogs) LogBoth("Environment publish id=" + id + " kind=" + EnvironmentTrap + " flamePipeBurst revision=" + state.revision);
            PublishEnvironmentState(state, EnvironmentTriggered);
        }

        private void PublishBrazierState(BrazierController brazier, byte action, bool terminal)
        {
            if (brazier == null || !sessionStarted || IsClient) return;
            int id = EnvironmentId(EnvironmentTrap, brazier);
            if (id <= 0) return;
            EnvironmentState state;
            if (!environmentState.environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentTrap, position = brazier.transform.position };
                environmentState.environmentStates[id] = state;
            }
            if (state.lastStatus == EnvironmentTriggered && state.switchDirection == action && state.terminalTrigger == terminal)
                return;
            state.kind = EnvironmentTrap;
            state.position = brazier.transform.position;
            state.switchDirection = action;
            state.terminalTrigger = state.terminalTrigger || terminal;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            if (verboseLogs)
                LogBoth("Environment publish id=" + id + " kind=" + EnvironmentTrap + " brazierAction=" + action
                    + " revision=" + state.revision);
            PublishEnvironmentState(state, EnvironmentTriggered, action);
        }

        private void PublishMineCartSwitchState(MineCartSwitch sw, bool useAlternate)
        {
            if (sw == null || !sessionStarted || IsClient) return;
            int id = EnvironmentId(EnvironmentTrap, sw);
            if (id <= 0) return;
            EnvironmentState state;
            if (!environmentState.environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentTrap, position = sw.transform.position };
                environmentState.environmentStates[id] = state;
            }
            state.kind = EnvironmentTrap;
            state.position = sw.transform.position;
            state.switchDirection = EncodeMineCartSwitchDirection(useAlternate);
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            if (verboseLogs)
                LogBoth("Environment publish id=" + id + " kind=" + EnvironmentTrap + " mineSwitch alt="
                    + (useAlternate ? 1 : 0) + " revision=" + state.revision);
            PublishEnvironmentState(state, EnvironmentTriggered, state.switchDirection);
        }

        private void PublishTrapTriggered(Component trap, uint moduleShotHash = 0)
        {
            if (trap == null || !sessionStarted || IsClient) return;
            int id = EnvironmentId(EnvironmentTrap, trap);
            if (id <= 0) return;
            EnvironmentState state;
            if (!environmentState.environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentTrap, position = trap.transform.position };
                environmentState.environmentStates[id] = state;
            }
            state.kind = EnvironmentTrap;
            state.position = trap.transform.position;
            state.moduleShotHash = moduleShotHash;
            if (trap is ProjectileTrapController) state.moduleTriggerFrame = Time.frameCount;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            if (verboseLogs)
                EnvironmentLogThrottled("trap-pub", "Environment publish id=" + id + " kind=" + EnvironmentTrap
                    + " triggered revision=" + state.revision + " pos=" + state.position);
            PublishEnvironmentState(state, EnvironmentTriggered);
        }

        // D（第 22 轮裁定）：悬挂物触发事件的**主机发布**。id 口径与别的环境对象一致（kind=6 + 位置哈希，
        // 悬挂物不移动 => id 稳定，不需要进冻结表）；`index` 走已预留的 `packet[26]`（`PublishEnvironmentState`
        // :1999 本来就会在 `direction != 0` 时写它）=> **零升版、不动字节布局**。
        // 说明（如实记）：原生 `Trigger(int index)` 自己**并不使用** index（`decompiled/HangingObjectController.cs:118-124`
        // 只判断 `triggerObjectPrefab`），所以这个字节在这里是"照接口带上、重放端不依赖它"。
        public static bool HangingObjectTriggerPrefix(HangingObjectController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.environmentState.replayingTrap) return true;
            return !plugin.IsClient;
        }

        public static void HangingObjectTriggerPostfix(HangingObjectController __instance, int __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return;
            plugin.PublishHangingTriggered(__instance, (byte)Mathf.Clamp(__0, 0, 255));
        }

        public static void HangingObjectInteractPostfix(HangingObjectController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return;
            plugin.PublishHangingTriggered(__instance, 0);
        }

        private void PublishHangingTriggered(HangingObjectController hanging, byte index)
        {
            if (hanging == null || !sessionStarted || IsClient) return;
            if (!hanging.m_hasFallen) return;
            int id = EnvironmentId(EnvironmentTrap, hanging);
            if (id <= 0) return;
            EnvironmentState state;
            if (!environmentState.environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentTrap, position = hanging.transform.position };
                environmentState.environmentStates[id] = state;
            }
            if (state.terminalTrigger) return;
            state.terminalTrigger = true;
            state.kind = EnvironmentTrap;
            state.position = hanging.transform.position;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            environmentState.hangingTriggerPublishes++;
            if (verboseLogs)
                EnvironmentLogThrottled("hanging-trigger", "Environment publish id=" + id + " kind=" + EnvironmentTrap
                    + " triggered(hanging) revision=" + state.revision + " index=" + index);
            PublishEnvironmentState(state, EnvironmentTriggered, index);
        }

        // D-3：客户端重放。原生 `TriggerFallInteracted()`（`decompiled/HangingObjectController.cs:384-404`）
        // 是两条路的公共落点（销毁触发物 + `Fall()`），且天然被 `m_hasFallen` 守成幂等 ⇒ 重放端只调它一个。
        private bool CallHangingFall(HangingObjectController hanging)
        {
            if (hanging == null) return false;
            if (hangingFallInteracted == null)
                hangingFallInteracted = AccessTools.Method(typeof(HangingObjectController), "TriggerFallInteracted");
            if (hangingFallInteracted == null) return false;
            hangingFallInteracted.Invoke(hanging, null);
            environmentState.hangingTriggerReplays++;
            return true;
        }

        private void PublishSimpleSecretSwitch(SimpleSecretRoomTrigger sw)
        {
            if (sw == null || !sessionStarted || IsClient) return;
            int id = EnvironmentId(EnvironmentTrap, sw);
            if (id <= 0) return;
            EnvironmentState state;
            if (!environmentState.environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentTrap, position = sw.transform.position };
                environmentState.environmentStates[id] = state;
            }
            if (state.terminalTrigger) return;
            state.terminalTrigger = true;
            state.kind = EnvironmentTrap;
            state.position = sw.transform.position;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            LogBoth("Environment publish id=" + id + " kind=" + EnvironmentTrap + " secretSwitchOpen revision=" + state.revision);
            PublishEnvironmentState(state, EnvironmentTriggered);
        }

        private void PublishAlarmMushroomTriggered(AlarmMushroom mushroom)
        {
            if (mushroom == null || !sessionStarted || IsClient) return;
            int id = EnvironmentId(EnvironmentTrap, mushroom);
            if (id <= 0) return;
            EnvironmentState state;
            if (!environmentState.environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentTrap, position = mushroom.transform.position };
                environmentState.environmentStates[id] = state;
            }
            if (state.terminalTrigger) return;
            state.terminalTrigger = true;
            state.kind = EnvironmentTrap;
            state.position = mushroom.transform.position;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            LogBoth("Environment publish id=" + id + " kind=" + EnvironmentTrap + " alarmMushroom revision=" + state.revision);
            PublishEnvironmentState(state, EnvironmentTriggered);
        }

        private void PublishBabyDragunJailState(BabyDragunJailController jail, int itemsEaten, bool released)
        {
            if (jail == null || !sessionStarted || IsClient) return;
            int id = EnvironmentId(EnvironmentTrap, jail);
            if (id <= 0) return;
            byte action = EncodeBabyDragunJailAction(itemsEaten, released);
            EnvironmentState state;
            if (!environmentState.environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentTrap, position = jail.transform.position };
                environmentState.environmentStates[id] = state;
            }
            if (state.lastStatus == EnvironmentTriggered && state.switchDirection == action && state.terminalTrigger == released)
                return;
            state.kind = EnvironmentTrap;
            state.position = jail.transform.position;
            state.switchDirection = action;
            state.terminalTrigger = state.terminalTrigger || released;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            LogBoth("Environment publish id=" + id + " kind=" + EnvironmentTrap + " babyDragun action=" + action
                + " revision=" + state.revision);
            PublishEnvironmentState(state, EnvironmentTriggered, action);
        }

        private static AlarmMushroom FindAlarmMushroom(int id, Vector2 position, float lookupRefreshAt = float.NaN)
        {
            return FindFloorTrap(cachedAlarmMushrooms, id, position, false, lookupRefreshAt);
        }

        private static bool TryStartHostAlarmMushroom(AlarmMushroom mushroom)
        {
            if (mushroom == null) return false;
            if (mushroom.m_triggered) return true;
            mushroom.StartCoroutine(mushroom.Trigger());
            return true;
        }

        private static bool TryReplayAlarmMushroomVisuals(AlarmMushroom mushroom)
        {
            if (mushroom == null) return false;
            if (mushroom.m_triggered) return true;
            mushroom.m_triggered = true;
            if (mushroom.spriteAnimator != null) mushroom.spriteAnimator.Play("alarm_mushroom_alarm");
            if (mushroom.TriggerVFX != null && mushroom.specRigidbody != null)
                SpawnManager.SpawnVFX(mushroom.TriggerVFX, mushroom.specRigidbody.UnitCenter + new Vector2(0f, 2f), Quaternion.identity);
            mushroom.StartCoroutine(ClientAlarmMushroomDestroyRoutine(mushroom));
            return true;
        }

        private static System.Collections.IEnumerator ClientAlarmMushroomDestroyRoutine(AlarmMushroom mushroom)
        {
            yield return new WaitForSeconds(2f);
            if (mushroom != null)
                mushroom.DestroyMushroom();
        }

        private static readonly Func<Component, int> extraTrapNetworkId =
            delegate(Component item) { return EnvironmentId(EnvironmentTrap, item); };

        private static bool EnsureExtraTrapLookupCache()
        {
            Dungeon dungeon = GameManager.HasInstance ? GameManager.Instance.Dungeon : null;
            return EnsureHiddenFloorSceneCache(dungeon);
        }

        private static BabyDragunJailController FindBabyDragunJail(int id, Vector2 position)
        {
            if (!EnsureExtraTrapLookupCache()) return null;
            BabyDragunJailController jail = ExtraTrapLookupCache.Find(
                ExtraTrapLookupCache.BabyDragunJails, id, position, 4f, false, extraTrapNetworkId);
            return jail != null && extraTrapNetworkId(jail) == id ? jail : null;
        }

        private static bool ApplyBabyDragunJailState(BabyDragunJailController jail, int itemsEaten, bool released)
        {
            if (jail == null) return false;
            int prev = jail.m_itemsEaten;
            if (itemsEaten > prev)
            {
                jail.m_itemsEaten = itemsEaten;
                if (jail.CagedBabyDragun != null && jail.CagedBabyDragun.spriteAnimator != null)
                    jail.CagedBabyDragun.spriteAnimator.PlayForDuration("baby_dragun_weak_eat", -1f, "baby_dragun_weak_idle");
                AkSoundEngine.PostEvent("Play_NPC_BabyDragun_Munch_01", jail.gameObject);
            }
            if (released)
            {
                if (jail.CagedBabyDragun != null) LootEngine.DoDefaultPurplePoof(jail.CagedBabyDragun.WorldCenter);
                UnityEngine.Object.Destroy(jail.gameObject);
            }
            return true;
        }

        private static bool HasExactSceneTrap(int id, Vector2 position)
        {
            if (!EnsureExtraTrapLookupCache()) return false;
            // Probe the cache directly: the host finders can wake a nearby object's room.
            SimpleSecretRoomTrigger sw = ExtraTrapLookupCache.Find(
                ExtraTrapLookupCache.SimpleSecretSwitches, id, position, 4f, true, extraTrapNetworkId);
            if (sw != null && extraTrapNetworkId(sw) == id) return true;
            InteractableDoorController door = ExtraTrapLookupCache.Find(
                ExtraTrapLookupCache.InteractableDoors, id, position, 4f, true, extraTrapNetworkId);
            if (door != null && extraTrapNetworkId(door) == id) return true;
            return HasExactComplexTriggerOrBridge(id, position);
        }

        private static SimpleSecretRoomTrigger FindSimpleSecretSwitch(int id, Vector2 position)
        {
            if (!EnsureExtraTrapLookupCache()) return null;
            EtgMultiplayerPlugin plugin = Instance;
            bool includeSleeping = plugin != null && plugin.sessionStarted && (plugin.IsClient || plugin.hosting);
            SimpleSecretRoomTrigger candidate = ExtraTrapLookupCache.Find(ExtraTrapLookupCache.SimpleSecretSwitches,
                id, position, 4f, includeSleeping, extraTrapNetworkId);
            if (candidate == null || extraTrapNetworkId(candidate) == id) return candidate;

            // Reject a neighboring switch before the Harmony postfix wakes its room on the host.
            if (HasExactComplexTriggerOrBridge(id, position)) return null;
            InteractableDoorController door = FindInteractableDoor(id, position);
            return door != null && extraTrapNetworkId(door) == id ? null : candidate;
        }

        private static bool ApplySimpleSecretSwitch(SimpleSecretRoomTrigger sw)
        {
            if (sw == null || sw.referencedSecretRoom == null) return false;
            if (sw.parentRoom != null) sw.parentRoom.DeregisterInteractable(sw);
            if (!sw.referencedSecretRoom.IsOpen)
            {
                if (sw.spriteAnimator != null) sw.spriteAnimator.Play();
                sw.referencedSecretRoom.OpenDoor();
            }
            return true;
        }

        private void PublishInteractableDoor(InteractableDoorController door)
        {
            if (door == null || !sessionStarted || IsClient) return;
            int id = EnvironmentId(EnvironmentTrap, door);
            if (id <= 0) return;
            EnvironmentState state;
            if (!environmentState.environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentTrap, position = door.transform.position };
                environmentState.environmentStates[id] = state;
            }
            if (state.terminalTrigger) return;
            state.terminalTrigger = true;
            state.kind = EnvironmentTrap;
            state.position = door.transform.position;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            LogBoth("Environment publish id=" + id + " kind=" + EnvironmentTrap + " interactableDoorOpen revision=" + state.revision);
            PublishEnvironmentState(state, EnvironmentTriggered);
        }

        private static InteractableDoorController FindInteractableDoor(int id, Vector2 position)
        {
            if (!EnsureExtraTrapLookupCache()) return null;
            InteractableDoorController door = ExtraTrapLookupCache.Find(ExtraTrapLookupCache.InteractableDoors,
                id, position, 4f, true, extraTrapNetworkId);
            if (door == null || extraTrapNetworkId(door) == id) return door;
            return HasExactComplexTriggerOrBridge(id, position) ? null : door;
        }

        private static bool HasExactComplexTriggerOrBridge(int id, Vector2 position)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return false;
            if (plugin.IsClient)
            {
                ComplexSecretRoomTrigger trigger = FindComplexSecretTrigger(id, position);
                return trigger != null && extraTrapNetworkId(trigger) == id;
            }
            // Probe without waking a bridge that might only be a distance fallback.
            if (!plugin.hosting || !plugin.sessionStarted) return false;
            InvisibleBridgeMaker bridge = ExtraTrapLookupCache.Find(
                ExtraTrapLookupCache.InvisibleBridges, id, position, 4f, true, extraTrapNetworkId);
            return bridge != null && extraTrapNetworkId(bridge) == id;
        }

        private bool ApplyInteractableDoor(InteractableDoorController door)
        {
            if (door == null) return false;
            if (!InteractableDoorIsOpen(door))
            {
                bool prev = environmentState.replayingTrap;
                environmentState.replayQueue.BeginTrapReplay();
                try
                {
                    door.Open();
                }
                finally { environmentState.replayQueue.EndTrapReplay(prev); }
            }
            else if (door.specRigidbody != null && door.specRigidbody.enabled)
            {
                door.specRigidbody.enabled = false;
            }
            return true;
        }

        private void PublishComplexSecretTrigger(ComplexSecretRoomTrigger trigger)
        {
            if (trigger == null || !sessionStarted || IsClient) return;
            int id = EnvironmentId(EnvironmentTrap, trigger);
            if (id <= 0) return;
            EnvironmentState state;
            if (!environmentState.environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentTrap, position = trigger.transform.position };
                environmentState.environmentStates[id] = state;
            }
            if (state.terminalTrigger) return;
            state.terminalTrigger = true;
            state.kind = EnvironmentTrap;
            state.position = trigger.transform.position;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            LogBoth("Environment publish id=" + id + " kind=" + EnvironmentTrap + " complexSecretOpen revision=" + state.revision);
            PublishEnvironmentState(state, EnvironmentTriggered);
        }

        private static ComplexSecretRoomTrigger FindComplexSecretTriggerForRoom(SecretRoomManager room)
        {
            if (room == null || !EnsureExtraTrapLookupCache()) return null;
            for (int i = 0; i < ExtraTrapLookupCache.ComplexSecretTriggers.Count; i++)
            {
                ComplexSecretRoomTrigger trigger = ExtraTrapLookupCache.ComplexSecretTriggers[i];
                if (trigger == null || !trigger.gameObject.scene.IsValid()) continue;
                if (trigger.referencedSecretRoom == room) return trigger;
            }
            return null;
        }

        private static ComplexSecretRoomTrigger FindComplexSecretTrigger(int id, Vector2 position)
        {
            if (!EnsureExtraTrapLookupCache()) return null;
            return ExtraTrapLookupCache.Find(ExtraTrapLookupCache.ComplexSecretTriggers, id, position, 4f, true, extraTrapNetworkId);
        }

        private bool ApplyComplexSecretTrigger(ComplexSecretRoomTrigger trigger)
        {
            if (trigger == null || trigger.referencedSecretRoom == null) return false;
            if (trigger.parentRoom != null) trigger.parentRoom.DeregisterInteractable(trigger);
            if (!trigger.referencedSecretRoom.IsOpen)
            {
                bool prev = environmentState.replayingTrap;
                environmentState.replayQueue.BeginTrapReplay();
                try { trigger.referencedSecretRoom.OpenDoor(); }
                finally { environmentState.replayQueue.EndTrapReplay(prev); }
            }
            return true;
        }

        private void AdvanceHostInvisibleBridge(InvisibleBridgeMaker bridge)
        {
            if (bridge == null || !sessionStarted || IsClient) return;
            int id = EnvironmentId(EnvironmentTrap, bridge);
            if (id <= 0) return;
            int prev = 0;
            environmentState.invisibleBridgeGeneration.TryGetValue(id, out prev);
            int next = (prev + 1) % InvisibleBridgeGenMod;
            environmentState.invisibleBridgeGeneration[id] = next;
            bridge.RegenerateBridge();
            EnvironmentState state;
            if (!environmentState.environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentTrap, position = bridge.transform.position };
                environmentState.environmentStates[id] = state;
            }
            state.kind = EnvironmentTrap;
            state.position = bridge.transform.position;
            state.switchDirection = EncodeInvisibleBridgeGeneration(next);
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            LogBoth("Environment publish id=" + id + " kind=" + EnvironmentTrap + " invisibleBridgeGen=" + next
                + " revision=" + state.revision);
            PublishEnvironmentState(state, EnvironmentTriggered, state.switchDirection);
        }

        private void PublishGungeonEggHatched(GungeonEggItem egg)
        {
            if (egg == null || !sessionStarted || IsClient) return;
            int id = EnvironmentId(EnvironmentTrap, egg);
            if (id <= 0) return;
            EnvironmentState state;
            if (!environmentState.environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentTrap, position = egg.transform.position };
                environmentState.environmentStates[id] = state;
            }
            if (state.terminalTrigger) return;
            state.terminalTrigger = true;
            state.kind = EnvironmentTrap;
            state.position = egg.transform.position;
            state.switchDirection = GungeonEggActionHatch;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            LogBoth("Environment publish id=" + id + " kind=" + EnvironmentTrap + " gungeonEggHatched revision=" + state.revision);
            PublishEnvironmentState(state, EnvironmentTriggered, GungeonEggActionHatch);
        }

        private static InvisibleBridgeMaker FindInvisibleBridge(int id, Vector2 position)
        {
            if (!EnsureExtraTrapLookupCache()) return null;
            EtgMultiplayerPlugin plugin = Instance;
            bool includeSleeping = plugin != null && !plugin.IsClient && plugin.hosting && plugin.sessionStarted;
            InvisibleBridgeMaker bridge = ExtraTrapLookupCache.Find(
                ExtraTrapLookupCache.InvisibleBridges, id, position, 4f, includeSleeping, extraTrapNetworkId);
            if (includeSleeping && bridge != null && !bridge.gameObject.activeInHierarchy)
            {
                GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                if (gm != null && gm.Dungeon != null && gm.Dungeon.data != null)
                    plugin.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(bridge, gm.Dungeon), bridge.transform);
            }
            return bridge;
        }

        private bool ApplyClientInvisibleBridge(InvisibleBridgeMaker bridge, int id, int gen)
        {
            if (bridge == null || extraTrapNetworkId(bridge) != id) return false;
            int curGen = 0;
            if (environmentState.invisibleBridgeGeneration.TryGetValue(id, out curGen) && curGen == gen) return true;
            environmentState.invisibleBridgeGeneration[id] = gen;
            bridge.RegenerateBridge();
            return true;
        }

        private static GungeonEggItem FindGungeonEgg(int id, Vector2 position)
        {
            if (!EnsureExtraTrapLookupCache()) return null;
            for (int i = 0; i < ExtraTrapLookupCache.GungeonEggs.Count; i++)
            {
                GungeonEggItem egg = ExtraTrapLookupCache.GungeonEggs[i];
                if (egg == null || egg.transform == null || !egg.gameObject.activeInHierarchy) continue;
                if (EnvironmentId(EnvironmentTrap, egg) == id) return egg;
            }
            return null;
        }

        private bool TryReplayGungeonEggHatch(GungeonEggItem egg)
        {
            if (egg == null) return false;
            if (egg.m_isBroken) return true;
            try
            {
                environmentState.replayQueue.BeginTrapReplay();
                egg.HatchToDragun();
                return true;
            }
            finally { environmentState.replayQueue.EndTrapReplay(); }
        }

        private static ForgeFlamePipeController FindFlamePipe(int id, Vector2 position, float lookupRefreshAt = float.NaN)
        {
            return FindFloorTrap(cachedFlamePipes, id, position, false, lookupRefreshAt);
        }

        private static bool TryBurstFlamePipe(ForgeFlamePipeController pipe, float? remaining = null)
        {
            if (pipe == null) return false;
            if (pipe.m_hasBurst) return true;
            pipe.m_hasBurst = true;
            if (remaining <= 0f)
            {
                if (!string.IsNullOrEmpty(pipe.EndSpriteName)) pipe.sprite.SetSprite(pipe.EndSpriteName);
                foreach (var animator in pipe.vfxAnimators)
                    if (animator.renderer.enabled) animator.PlayAndDisableRenderer(pipe.OutAnimationName);
                return true;
            }
            // The replay deadline already includes this frame. HandleBurst counts it on startup.
            if (remaining.HasValue) pipe.TimeToSpew = remaining.Value + BraveTime.DeltaTime;
            pipe.StartCoroutine(pipe.HandleBurst());
            return true;
        }

        private static BrazierController FindBrazier(int id, Vector2 position, float lookupRefreshAt = float.NaN)
        {
            return FindFloorTrap(cachedBraziers, id, position, false, lookupRefreshAt, dedicatedAction: true);
        }

        private static bool ApplyBrazierFlip(BrazierController brazier, Vector2 dir, bool spawnGoop)
        {
            if (brazier == null) return false;
            if (brazier.m_flipped) return true;
            if (dir.sqrMagnitude <= 0.0001f) dir = Vector2.right;
            else dir.Normalize();
            brazier.m_flipped = true;
            brazier.m_cachedFlipVector = dir;
            brazier.m_flipTime = Time.realtimeSinceStartup;
            if (GameManager.HasInstance && GameManager.Instance.Dungeon != null)
            {
                RoomHandler room = GameManager.Instance.Dungeon.GetRoomFromPosition(brazier.transform.position.IntXY());
                if (room != null && room.IsRegistered(brazier)) room.DeregisterInteractable(brazier);
            }
            if (brazier.spriteAnimator != null && brazier.directionalAnimationInfo != null)
                brazier.spriteAnimator.Play(brazier.directionalAnimationInfo.GetAnimationForVector(dir));
            if (brazier.specRigidbody != null
                && GameManager.Options.ShaderQuality != GameOptions.GenericHighMedLowOption.LOW
                && GameManager.Options.ShaderQuality != GameOptions.GenericHighMedLowOption.VERY_LOW)
            {
                GlobalSparksDoer.DoRandomParticleBurst(UnityEngine.Random.Range(25, 40),
                    brazier.specRigidbody.UnitBottomLeft.ToVector3ZisY(),
                    brazier.specRigidbody.UnitTopRight.ToVector3ZisY(),
                    Vector3.up, 120f, 0.5f, null, null, null, GlobalSparksDoer.SparksType.EMBERS_SWIRLING);
            }
            if (spawnGoop && brazier.specRigidbody != null && brazier.goop != null)
            {
                Vector2 majorAxis = BraveUtility.GetMajorAxis(dir).normalized;
                Vector2 startPos = brazier.specRigidbody.UnitCenter + majorAxis;
                DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(brazier.goop).TimedAddGoopLine(
                    startPos, startPos + majorAxis * brazier.goopLength, brazier.goopWidth / 2f, brazier.goopTime);
                DeadlyDeadlyGoopManager.IgniteGoopsCircle(startPos, 1.5f);
            }
            return true;
        }

        private static bool ApplyBrazierBreak(BrazierController brazier)
        {
            if (brazier == null) return false;
            if (brazier.specRigidbody == null || !brazier.specRigidbody.enabled) return true;
            bool flipped = brazier.m_flipped;
            Vector2 cachedVec = brazier.m_cachedFlipVector;
            if (brazier.spriteAnimator != null)
            {
                string clip = flipped && brazier.directionalBreakAnims != null
                    ? brazier.directionalBreakAnims.GetAnimationForVector(cachedVec)
                    : brazier.BreakAnimName;
                if (!string.IsNullOrEmpty(clip)) brazier.spriteAnimator.Play(clip);
            }
            if (brazier.sprite != null)
            {
                brazier.sprite.IsPerpendicular = false;
                brazier.sprite.HeightOffGround = -1.25f;
                brazier.sprite.UpdateZDepth();
            }
            brazier.specRigidbody.enabled = false;
            RoomHandler room = brazier.transform.position.GetAbsoluteRoom();
            if (room != null && room.IsRegistered(brazier)) room.DeregisterInteractable(brazier);
            return true;
        }

        private static MineCartSwitch FindMineCartSwitch(int id, Vector2 position, float lookupRefreshAt = float.NaN)
        {
            return FindFloorTrap(cachedMineCartSwitches, id, position, false, lookupRefreshAt, dedicatedAction: true);
        }

        private static bool ApplyMineCartSwitchRoomState(MineCartSwitch sw, bool useAlternate)
        {
            if (sw == null) return false;
            RoomHandler room = sw.GetAbsoluteParentRoom();
            if (room == null) return false;
            List<PathMover> movers = room.GetComponentsInRoom<PathMover>();
            bool applied = false;
            for (int i = 0; i < movers.Count; i++)
            {
                PathMover mover = movers[i];
                if (mover == null) continue;
                mover.IsUsingAlternateTargets = useAlternate;
                applied = true;
            }
            return applied;
        }

        private void PublishChestFuseState(Chest chest, byte status)
        {
            if (chest == null || !sessionStarted || IsClient || !IsChestFuseStatus(status)) return;
            if (IsNpcPersonalReward(chest)) return;
            int id = EnvironmentId(EnvironmentChest, chest);
            if (id <= 0 || IsChestCarrySourceTerminal(id)) return;
            EnvironmentState state;
            if (!environmentState.environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentChest, position = chest.transform.position };
                environmentState.environmentStates[id] = state;
            }
            if (state.lastStatus == status) return;
            // RoomEntered starts one fuse per chest. Water can end it before TriggerCountdownTimer returns.
            if (status == EnvironmentChestFuseLit && state.lastStatus == EnvironmentChestFuseKilled
                && state.fuseChest == chest) return;
            if (!ShouldApplyChestFuseTransition(chest.IsBroken && status != EnvironmentChestFuseExploded,
                chest.IsOpen, state.lastStatus, status)) return;
            state.kind = EnvironmentChest;
            state.position = chest.transform.position;
            state.fuseChest = chest;
            // StartCoroutine has already consumed the first BraveTime.DeltaTime in TriggerCountdownTimer.
            if (status == EnvironmentChestFuseLit)
                state.fuseEndsAt = BraveTime.ScaledTimeSinceStartup - BraveTime.DeltaTime + ChestFuseDuration;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            if (status == EnvironmentChestFuseExploded) state.destroyed = true;
            if (verboseLogs)
                LogBoth("Environment publish id=" + id + " kind=" + EnvironmentChest + " fuseStatus=" + status
                    + " revision=" + state.revision);
            PublishEnvironmentState(state, status);
        }

        private bool TryReplayChestFuse(int id, Vector2 position, byte status)
        {
            int resolvedAliasId = ResolveChestIdAlias(id);
            if (!IsChestFuseStatus(status) || IsChestCarrySourceTerminal(id)) return true;
            EnvironmentState state = environmentState.environmentStates[id];
            Chest chest = state.fuseChest ?? FindTruthChest(resolvedAliasId) ?? FindChestCarrySource(resolvedAliasId, position);
            if (ReferenceEquals(chest, null))
            {
                // A frozen ID tolerates drift only when it identifies one distinct chest.
                foreach (Chest candidate in StaticReferenceManager.AllChests)
                {
                    if (candidate == null) continue;
                    int cid = EnvironmentId(EnvironmentChest, candidate);
                    if (cid != id && cid != resolvedAliasId) continue;
                    if (chest != null && !ReferenceEquals(chest, candidate)) return false;
                    chest = candidate;
                }
            }
            if (chest == null) return false;
            ChestEnd current = CurrentChestEnd(chest, id);
            if (current == ChestEnd.Retired || (current != ChestEnd.Live && status != EnvironmentChestFuseExploded))
                return true;
            if (status == EnvironmentChestFuseLit)
            {
                if (chest.IsBroken || chest.IsOpen || chest.pickedUp) return true;
                chest.m_hasBeenCheckedForFuses = true;
                state.fuseChest = chest;
                if (chest.extantFuse != null) return true;
                environmentState.lightingClientChest = state;
                try { chest.TriggerCountdownTimer(); }
                finally { environmentState.lightingClientChest = null; }
                AkSoundEngine.PostEvent("Play_OBJ_fuse_loop_01", chest.gameObject);
                return true;
            }
            if (status == EnvironmentChestFuseKilled)
            {
                chest.ForceKillFuse();
                return true;
            }
            if (chest.IsBroken) return TrackChestEnd(chest, ChestEnd.Broken, null, false);
            StopChestIdle(chest);
            chest.ForceKillFuse();
            try
            {
                environmentState.replayQueue.BeginChestFuseReplay();
                chest.ExplodeInSadness();
                return TrackChestEnd(chest, ChestEnd.Broken, null, true);
            }
            catch (Exception e) { LogBoth("Chest fuse explode replay failed: " + e.Message); return false; }
            finally { environmentState.replayQueue.EndChestFuseReplay(); }
        }

        private bool TryStartCrushDoor(ForgeCrushDoorController door)
        {
            if (door == null) return false;
            if (door.m_isCrushing) return true;
            door.m_isCrushing = true;
            door.StartCoroutine(door.HandleCrush());
            PublishTrapTriggered(door);
            return true;
        }

        private bool IsDrillInProgress(Chest chest)
        {
            if (chest == null) return false;
            foreach (DrillTransitionContext ctx in drillHostRooms.Values)
            {
                if (ctx != null && ctx.Chest == chest && !ctx.Completed) return true;
            }
            return false;
        }

        private static bool HasVisibleLockAnimator(Chest chest)
        {
            return chest != null && chest.LockAnimator != null
                && chest.LockAnimator.renderer != null && chest.LockAnimator.renderer.enabled;
        }

        private int ResolveChestIdAlias(int id)
        {
            int lookupId = id;
            int hops = 0;
            int aliased;
            while (hops < 4 && environmentState.chestIdAliases.TryGetValue(lookupId, out aliased) && aliased > 0 && aliased != lookupId)
            {
                lookupId = aliased;
                hops++;
            }
            return lookupId;
        }

        private Chest ResolveAuthoritativeChest(int id, Vector2 position, out int resolvedId, out ChestRejectReason reason)
        {
            resolvedId = id;
            reason = ChestRejectReason.None;
            int lookupId = ResolveChestIdAlias(id);
            resolvedId = lookupId;

            // L0: BossRewardChest instance + TruthChest
            EnvironmentState envState;
            if (environmentState.environmentStates.TryGetValue(lookupId, out envState)
                && envState.bossRewardChestInstance != null)
            {
                return envState.bossRewardChestInstance;
            }
            Chest truth = FindTruthChest(lookupId);
            if (truth != null) return truth;

            // L1: Index loop over StaticReferenceManager.AllChests matching exact ID
            if (StaticReferenceManager.AllChests != null)
            {
                Chest bestL1 = null;
                float bestL1Sqr = float.MaxValue;
                bool ambiguousL1 = false;
                for (int i = 0; i < StaticReferenceManager.AllChests.Count; i++)
                {
                    Chest c = StaticReferenceManager.AllChests[i];
                    if (c == null || c.gameObject == null) continue;
                    if (EnvironmentId(EnvironmentChest, c) != lookupId) continue;
                    float sqr = ((Vector2)c.transform.position - position).sqrMagnitude;
                    if (bestL1 == null || sqr < bestL1Sqr)
                    {
                        bestL1 = c;
                        bestL1Sqr = sqr;
                        ambiguousL1 = false;
                    }
                    else if (sqr == bestL1Sqr && !ReferenceEquals(c, bestL1))
                    {
                        ambiguousL1 = true;
                    }
                }
                if (ambiguousL1)
                {
                    reason = ChestRejectReason.Busy;
                    LogChestDiagThrottled("l1-ambig", "[chest-diag][host] L1 ambiguous nearest chests id=" + id + " pos=" + position);
                    return null;
                }
                if (bestL1 != null) return bestL1;

                // A late request for a vanished chest must replay its terminal, not adopt a neighbor.
                if (ChestLedgerEnd(lookupId, EnvironmentChest) != ChestEnd.Live)
                {
                    reason = ChestRejectReason.Terminal;
                    return null;
                }

                // L2: Same-room unique-neighbor fallback within <= 1.5f (sqr <= 2.25f)
                RoomHandler reqRoom = position.GetAbsoluteRoom();
                Chest uniqueNeighbor = null;
                int neighborId = 0;
                for (int i = 0; i < StaticReferenceManager.AllChests.Count; i++)
                {
                    Chest c = StaticReferenceManager.AllChests[i];
                    if (c == null || c.gameObject == null) continue;
                    if (reqRoom != null && c.transform.position.GetAbsoluteRoom() != reqRoom) continue;
                    float sqr = ((Vector2)c.transform.position - position).sqrMagnitude;
                    if (sqr <= 2.25f)
                    {
                        int candidateId = EnvironmentId(EnvironmentChest, c);
                        if (candidateId <= 0) continue;
                        if (uniqueNeighbor != null && !ReferenceEquals(c, uniqueNeighbor))
                        {
                            reason = ChestRejectReason.Busy;
                            LogChestDiagThrottled("l2-ambig", "[chest-diag][host] L2 ambiguous neighbors=2 id=" + id + " pos=" + position);
                            return null;
                        }
                        uniqueNeighbor = c;
                        neighborId = candidateId;
                    }
                }
                if (uniqueNeighbor != null)
                {
                    resolvedId = neighborId;
                    LogChestDiagThrottled("l2", "[chest-diag][host] L2 unique-neighbor id=" + id
                        + " -> resolvedId=" + resolvedId + " pos=" + position);
                    return uniqueNeighbor;
                }
            }

            // L3: Sleeping / Mirror chest wake via FindChestCarrySource
            Chest sleeping = FindChestCarrySource(lookupId, position);
            if (sleeping != null)
            {
                int actualId = EnvironmentId(EnvironmentChest, sleeping);
                if (actualId > 0) resolvedId = actualId;
                return sleeping;
            }
            reason = ChestRejectReason.NotFound;
            return null;
        }

        private sealed class RemoteChestAcquisition
        {
            public PeerHandle source;
            public int slot, id;
            public uint txn, binding;
            public bool triggered, deferred;
        }

        private readonly Dictionary<Chest, RemoteChestAcquisition> remoteChestAcquisitions = new Dictionary<Chest, RemoteChestAcquisition>();
        private readonly HashSet<uint> appliedChestAcquisitions = new HashSet<uint>();

        private static void ChestSynergyStarted(Chest __instance)
        {
            RemoteChestAcquisition action;
            if (Instance != null && Instance.remoteChestAcquisitions.TryGetValue(__instance, out action)) action.deferred = true;
        }

        private static void ChestItemAcquisition(PlayerController player, Chest chest)
        {
            EtgMultiplayerPlugin plugin = Instance;
            RemoteChestAcquisition action;
            if (plugin == null || !plugin.remoteChestAcquisitions.TryGetValue(chest, out action))
            {
                player.TriggerItemAcquisition();
                return;
            }
            action.triggered = true;
            if (!action.deferred) return;
            plugin.remoteChestAcquisitions.Remove(chest);
            plugin.SendChestAcquisition(action);
        }

        private byte OpenChestForClient(int id, Vector2 position, bool hasPaidKey, int slot, uint txn, PeerHandle source,
            out int resolvedId, out ChestRejectReason reason)
        {
            Chest chest = ResolveAuthoritativeChest(id, position, out resolvedId, out reason);
            if (chest == null)
            {
                LogChestDiagThrottled("missing", "[chest-diag][host] reject id=" + id
                    + " reason=" + reason + " pos=" + position);
                return EnvironmentAckBusy;
            }
            int instId = chest.GetInstanceID();
            if (!environmentState.hostOpeningChestInstances.Add(instId))
            {
                reason = ChestRejectReason.Busy;
                LogChestDiagThrottled("busy", "[chest-diag][host] reject id=" + resolvedId + " reason=Busy");
                return EnvironmentAckBusy;
            }
            RemoteChestAcquisition action = null;
            try
            {
                if (chest.TemporarilyUnopenable)
                {
                    reason = ChestRejectReason.TemporarilyUnopenable;
                    LogChestDiagThrottled("temp-unopen", "[chest-diag][host] reject id=" + resolvedId + " reason=TemporarilyUnopenable");
                    return EnvironmentAckTerminal;
                }
                if (IsDrillInProgress(chest))
                {
                    reason = ChestRejectReason.DrillInProgress;
                    LogChestDiagThrottled("drill", "[chest-diag][host] reject id=" + resolvedId + " reason=DrillInProgress");
                    return EnvironmentAckTerminal;
                }
                if (chest.pickedUp || chest.IsOpen || chest.IsBroken)
                {
                    reason = ChestRejectReason.Terminal;
                    LogChestDiagThrottled("term", "[chest-diag][host] reject id=" + resolvedId + " reason=Terminal");
                    return EnvironmentAckTerminal;
                }
                if (chest.IsSealed)
                {
                    reason = ChestRejectReason.Sealed;
                    LogChestDiagThrottled("sealed", "[chest-diag][host] reject id=" + resolvedId + " reason=Sealed");
                    return EnvironmentAckTerminal;
                }
                if (chest.IsLockBroken)
                {
                    reason = ChestRejectReason.LockBroken;
                    LogChestDiagThrottled("lockbroken", "[chest-diag][host] reject id=" + resolvedId + " reason=LockBroken");
                    return EnvironmentAckTerminal;
                }
                if (chest.IsLocked && !hasPaidKey && HasVisibleLockAnimator(chest))
                {
                    reason = ChestRejectReason.KeyRequired;
                    LogChestDiagThrottled("keyreq", "[chest-diag][host] reject id=" + resolvedId + " reason=KeyRequired");
                    return EnvironmentAckTerminal;
                }
                GameManager gm = GameManager.Instance;
                PlayerController opener = gm != null ? gm.PrimaryPlayer : null;
                if (opener == null)
                {
                    reason = ChestRejectReason.Busy;
                    return EnvironmentAckUnknown;
                }
                if (!CompatCustomChestAdapters.AllowsClientOpen(chest, opener))
                {
                    reason = ChestRejectReason.CustomBlocked;
                    LogChestDiagThrottled("custom", "[chest-diag][host] reject id=" + resolvedId + " reason=CustomBlocked");
                    return EnvironmentAckTerminal;
                }
                // The old wire bit expresses intent, not proof of a debit.
                SharedKeyTxOutcome hold = new SharedKeyTxOutcome();
                if (chest.IsLocked && chest.ChestIdentifier != Chest.SpecialChestIdentifier.RAT
                    && HasVisibleLockAnimator(chest))
                {
                    Vector2 at;
                    if (!TryCoopPosition(slot, out at) || (at - (Vector2)chest.transform.position).sqrMagnitude > 36f
                        || !ReserveSharedKeys(slot, SharedKeyTarget(SharedKeyCategory.Chest, resolvedId),
                            1, SharedKeyCategory.Chest, true, out hold))
                    {
                        reason = ChestRejectReason.KeyRequired;
                        return EnvironmentAckTerminal;
                    }
                }
                try
                {
                    if (chest.IsLocked) chest.Unlock();
                    PrepareRatChestBeforeClientOpen(chest);
                    action = new RemoteChestAcquisition { source = source, slot = slot, id = resolvedId,
                        txn = txn, binding = peers[source].originBinding };
                    remoteChestAcquisitions.Add(chest, action);
                    chest.Open(opener);
                }
                finally
                {
                    // Charge the actual unlock once even if a native Open callback throws.
                    SettleSharedKeys(hold, chest != null && !chest.IsLocked);
                }
                if (!chest.pickedUp && !chest.IsOpen && !chest.IsGlitched && !ChestBecameMimic(chest))
                {
                    reason = ChestRejectReason.Terminal;
                    LogChestDiagThrottled("open-noop", "[chest-diag][host] open-noop id=" + resolvedId + " reason=Terminal");
                    return EnvironmentAckTerminal;
                }
                if (chest.IsGlitched)
                {
                    EnvironmentState glitchState;
                    if (!environmentState.environmentStates.TryGetValue(resolvedId, out glitchState))
                    {
                        glitchState = new EnvironmentState { id = resolvedId, kind = EnvironmentChest, position = chest.transform.position };
                        environmentState.environmentStates[resolvedId] = glitchState;
                    }
                    glitchState.lastStatus = EnvironmentOpened;
                    glitchState.revision++;
                    if (glitchState.revision == 0) glitchState.revision = 1;
                }
                reason = ChestRejectReason.None;
                if (action != null && action.triggered && !action.deferred) SendChestAcquisition(action);
                LogBoth("Chest opened for remote participant id=" + resolvedId + (resolvedId != id ? " (alias of " + id + ")" : ""));
                return EnvironmentAckApplied;
            }
            catch (Exception e)
            {
                if (action != null) action.deferred = false;
                reason = ChestRejectReason.Busy;
                LogBoth("Chest request failed: " + e.Message);
                return EnvironmentAckUnknown;
            }
            finally
            {
                if (action != null && !action.deferred) remoteChestAcquisitions.Remove(chest);
                environmentState.hostOpeningChestInstances.Remove(instId);
            }
        }

        private static IEnumerable<CodeInstruction> RatChestInteractTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo hasPickup = AccessTools.Method(typeof(PlayerController), "HasPickupID", new Type[] { typeof(int) });
            MethodInfo replace = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ShouldReplaceWholeRatChest");
            foreach (CodeInstruction instruction in instructions)
            {
                if (hasPickup != null && replace != null && instruction.Calls(hasPickup))
                {
                    // Supply the actual chest as well as the queried player and ID.
                    yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = replace;
                }
                yield return instruction;
            }
        }

        private static bool ShouldReplaceWholeRatChest(PlayerController player, int pickupId, Chest chest)
        {
            if (pickupId > 0 && Instance != null && Instance.sessionStarted && !Instance.IsClient
                && !Instance.environmentState.replayingEnvironment && FixedRatChestPiece(chest) == pickupId
                && NpcPersonalSource(chest) == null)
                return false;
            return player.HasPickupID(pickupId);
        }

        private static void PrepareRatChestBeforeClientOpen(Chest chest)
        {
            if (chest == null || chest.ChestIdentifier != Chest.SpecialChestIdentifier.RAT
                || chest.forceContentIds == null || chest.forceContentIds.Count != 1
                || !GameManager.HasInstance || GameManager.Instance == null
                || GameManager.Instance.AllPlayers == null || GameManager.Instance.RewardManager == null)
            {
                return;
            }
            PlayerController[] players = GameManager.Instance.AllPlayers;
            for (int i = 0; i < players.Length; i++)
            {
                PlayerController p = players[i];
                if (p != null && ShouldReplaceWholeRatChest(p, chest.forceContentIds[0], chest))
                {
                    chest.forceContentIds.Clear();
                    chest.ChestType = SelectRatChestDuplicateTable(chest.lootTable);
                    break;
                }
            }
        }

        private static Chest.GeneralChestType SelectRatChestDuplicateTable(LootData loot)
        {
            bool weapon = UnityEngine.Random.value < 0.5f;
            RewardManager rewards = GameManager.Instance.RewardManager;
            loot.lootTable = weapon ? rewards.GunsLootTable : rewards.ItemsLootTable;
            return weapon ? Chest.GeneralChestType.WEAPON : Chest.GeneralChestType.ITEM;
        }

        private static int FixedRatChestPiece(Chest chest)
        {
            if (chest == null || chest.ChestIdentifier != Chest.SpecialChestIdentifier.RAT
                || chest.IsRainbowChest || chest.IsGlitched
                || chest.forceContentIds == null || chest.forceContentIds.Count != 1) return 0;
            int pieceId = chest.forceContentIds[0];
            return PersonalLootDedupRules.IsRatChestExactCopyItem(pieceId) ? pieceId : 0;
        }

        private static bool ChestBecameMimic(Chest chest)
        {
            return chest == null || chest.IsMimic;
        }

        public static Exception ChestSharedKeyFinalizer(Chest __instance, SharedKeyTxOutcome __state, Exception __exception)
        {
            if (Instance != null && __state.Phase == SharedKeyPhase.Reserved)
                Instance.SettleSharedKeys(__state, __instance != null && !__instance.IsLocked);
            return __exception;
        }

        public static bool ChestKeyInteractPrefix(Chest __instance, PlayerController __0, out SharedKeyTxOutcome __state)
        {
            __state = new SharedKeyTxOutcome();
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.environmentState.replayingEnvironment
                || __instance == null || NpcPersonalSource(__instance) != null) return true;
            if (!plugin.IsClient)
            {
                if (!plugin.SharedKeysActive || !__instance.IsLocked || __instance.IsLockBroken || __instance.IsSealed
                    || __instance.ChestIdentifier == Chest.SpecialChestIdentifier.RAT
                    || !HasVisibleLockAnimator(__instance)) return true;
                if (__0 == null || !GameManager.HasInstance || __0 != GameManager.Instance.PrimaryPlayer
                    || __instance.pickedUp || __instance.IsOpen || __instance.IsBroken || __instance.TemporarilyUnopenable)
                    return false;
                if (__0.carriedConsumables.KeyBullets <= 0 && !__0.carriedConsumables.InfiniteKeys)
                    return true; // Preserve the no-key animation.
                return plugin.ReserveSharedKeys(0, SharedKeyTarget(SharedKeyCategory.Chest,
                    EnvironmentId(EnvironmentChest, __instance)), 1, SharedKeyCategory.Chest, true, out __state);
            }
            if (__instance.TemporarilyUnopenable)
            {
                plugin.LogChestDiagThrottled("client-temp", "[chest-diag][client] blocked TemporarilyUnopenable");
                return false;
            }
            int id = EnvironmentId(EnvironmentChest, __instance);
            if (plugin.IsChestCarrySourceTerminal(id))
            {
                plugin.LogChestDiagThrottled("client-term", "[chest-diag][client] blocked terminal id=" + id);
                return false;
            }
            foreach (ChestKeyEscrow escrow in plugin.environmentState.chestKeyEscrows.Values)
            {
                if (escrow.id == id)
                {
                    plugin.LogChestDiagThrottled("client-escrow", "[chest-diag][client] blocked escrow-in-flight id=" + id);
                    return false;
                }
            }
            if (!__instance.IsLocked || __instance.IsSealed || __instance.IsLockBroken) return true;
            if (__instance.pickedUp || __instance.IsOpen || __instance.IsBroken || !DrillChestInteractPrefix(__instance))
            {
                plugin.LogChestDiagThrottled("client-state", "[chest-diag][client] blocked state/drill id=" + id);
                return false;
            }
            if (!CompatCustomChestAdapters.AllowsClientOpen(__instance, __0))
            {
                plugin.LogChestDiagThrottled("client-custom", "[chest-diag][client] blocked custom-adapter id=" + id);
                return false;
            }

            PlayerConsumables payer = __0.carriedConsumables;
            bool ratKey = __instance.ChestIdentifier == Chest.SpecialChestIdentifier.RAT;
            bool phantomLock = false;
            if (ratKey)
            {
                if (payer.ResourcefulRatKeys <= 0) return true;
            }
            else if (!HasVisibleLockAnimator(__instance))
            {
                // PhantomLock: locked chest without visible LockAnimator; never return true to vanilla Unlock(),
                // route to host with hasPaidKey=false for authoritative adjudication.
                phantomLock = true;
            }
            else if (!payer.InfiniteKeys && payer.KeyBullets <= 0)
            {
                return true;
            }

            if (id <= 0 || !plugin.ChestRequestConnectionReady
                || plugin.environmentState.pendingEnvironmentSends.Count >= PendingEnvironmentSendsCapacity)
            {
                plugin.LogChestDiagThrottled("client-conn", "[chest-diag][client] blocked id=" + id
                    + " connReady=" + plugin.ChestRequestConnectionReady
                    + " queue=" + plugin.environmentState.pendingEnvironmentSends.Count);
                return false;
            }
            Vector2 position = __instance.transform.position;
            if (!IsFinite(position.x) || !IsFinite(position.y)) return false;
            uint txn = plugin.ResolveEnvironmentTransaction();
            byte[] pkt = plugin.BuildEnvironmentRequestPacket(id, EnvironmentChest, 1f, position, txn);
            bool hasPaidKey = !phantomLock;
            if (phantomLock) plugin.LogChestDiagThrottled("phantom", "[chest-diag][client] phantom lock id="
                + id + " txn=" + txn + " prefab=" + __instance.name);
            pkt[6] = hasPaidKey ? (byte)1 : (byte)0;
            plugin.environmentState.pendingEnvironmentSends.Add(pkt);
            plugin.environmentState.replayQueue.RecordPacedSend();
            if (hasPaidKey)
            {
                // For ordinary keys retain only the in-flight request marker.
                plugin.environmentState.chestKeyEscrows.Add(txn, new ChestKeyEscrow { id = id, payer = ratKey ? payer : null,
                    ratKey = ratKey, queuedAt = Time.unscaledTime });
                if (ratKey) payer.ResourcefulRatKeys--;
            }
            return false;
        }

        private bool ChestRequestConnectionReady
        {
            get { return sessionStarted && TransportReady && HasManualPeer && link == LinkState.Connected && mySlot != 0; }
        }

        private bool HasChestKeyEscrow(uint txn)
        {
            return environmentState.chestKeyEscrows.ContainsKey(txn);
        }

        private bool TrySendQueuedEnvironmentRequest(byte[] packet)
        {
            if (packet[25] == EnvironmentChest && HasChestKeyEscrow(BitConverter.ToUInt32(packet, 12)))
            {
                SendResult result = TrySendWorldPacketToPeer(packet, manualPeer);
                return result == SendResult.Sent || result == SendResult.BufferConsumed;
            }
            SendWorldPacket(packet, manualPeer);
            return true;
        }

        public static bool ChestOpenPrefix(Chest __instance, PlayerController __0 = null)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return true;
            NpcPersonalRewardSource personalSource = NpcPersonalSource(__instance);
            if (personalSource != null)
            {
                if (personalSource.variantApplying && !plugin.IsClient) return true;
                if (personalSource.variantRequest != 0) return false;
                if (personalSource.player != __0 || !plugin.CanUseLocalNpc(__0)) return false;
                if (plugin.IsClient && __instance.IsGlitched)
                {
                    plugin.RequestNpcPersonalVariant(__instance, null, true);
                    return false;
                }
                return true;
            }
            if (plugin.IsChestCarrySourceTerminal(EnvironmentId(EnvironmentChest, __instance))) return false;
            if (plugin.environmentState.replayingEnvironment) return true;
            if (!plugin.IsClient)
            {
                // OpenChestForClient also passes PrimaryPlayer. Never let that proxy
                // replace the shared source. Remember the ID before native Open consumes it.
                int pieceId = FixedRatChestPiece(__instance);
                if (pieceId != 0) plugin.pendingRatChests[__instance] = pieceId;
                plugin.UpdateCoopChestMode();
                int id = EnvironmentId(EnvironmentChest, __instance);
                EnvironmentState state;
                if (!plugin.environmentState.environmentStates.TryGetValue(id, out state))
                {
                    state = new EnvironmentState { id = id, kind = EnvironmentChest, position = __instance.transform.position };
                    plugin.environmentState.environmentStates[id] = state;
                }
                state.chestRevival = plugin.coopChestMode && !__instance.IsGlitched
                    && __instance.ChestIdentifier == Chest.SpecialChestIdentifier.NORMAL;
                return true;
            }
            if (__instance.TemporarilyUnopenable)
            {
                plugin.LogChestDiagThrottled("open-temp", "[chest-diag][client] ChestOpenPrefix blocked TemporarilyUnopenable");
                return false;
            }
            int clientOpenId = EnvironmentId(EnvironmentChest, __instance);
            float openUntil;
            if (plugin.environmentState.pendingUnlockedChestOpens.TryGetValue(clientOpenId, out openUntil)
                && Time.unscaledTime < openUntil)
                return false;
            if (!CompatCustomChestAdapters.AllowsClientOpen(__instance, __0)) return false;
            if (clientOpenId <= 0 || !plugin.ChestRequestConnectionReady
                || plugin.environmentState.pendingEnvironmentSends.Count >= PendingEnvironmentSendsCapacity)
                return false;
            plugin.environmentState.pendingUnlockedChestOpens[clientOpenId] = Time.unscaledTime + 1.5f;
            plugin.LogChestDiagThrottled("direct-open", "[chest-diag][client] direct open id=" + clientOpenId
                + " locked=" + __instance.IsLocked + " prefab=" + __instance.name);
            plugin.SendEnvironmentRequest(__instance, EnvironmentChest, 1f);
            return false;
        }

        public static void ChestOpenPostfix(Chest __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted
                || __instance == null || !__instance.IsOpen) return;
            if (IsNpcPersonalReward(__instance)) return;
            int id = EnvironmentId(EnvironmentChest, __instance);
            if (id <= 0 || plugin.IsChestCarrySourceTerminal(id)) return;
            EnvironmentState state;
            if (!plugin.environmentState.environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentChest,
                    position = __instance.transform.position };
                plugin.environmentState.environmentStates[id] = state;
            }
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            state.coopChest = __instance.overrideOpenAnimName == "coop_chest_open";
            state.truthChest = __instance.IsTruthChest;
            plugin.PublishEnvironmentState(state, EnvironmentOpened);
            plugin.NotifyCustomChestOpenChanged(id, true);
            plugin.NotifyCompatChestReconnectOpenChanged(id, true);
        }

        private bool TryReplayChestMimicTransformed(int id, Vector2 position)
        {
            if (environmentState.completedMimicChestSources.Contains(id)) return true;
            if (IsChestCarrySourceTerminal(id)) return true;
            // A successful remote open can transform the chest instead of opening it.
            int localId = id;
            Vector2 requestedPosition;
            if (environmentState.confirmedChestOpenPositions.TryGetValue(id, out requestedPosition))
            {
                localId = ResolveChestIdAlias(id);
                position = requestedPosition;
            }
            Chest chest = FindTruthChest(localId) ?? FindChestCarrySource(localId, position);
            if (chest == null) return false;
            try
            {
                if (chest.specRigidbody != null && chest.specRigidbody.PrimaryPixelCollider != null
                    && GameManager.HasInstance && GameManager.Instance != null
                    && GameManager.Instance.Dungeon != null && GameManager.Instance.Dungeon.data != null)
                {
                    IntVector2 bl = chest.specRigidbody.UnitBottomLeft.ToIntVector2(VectorConversions.Floor);
                    IntVector2 tr = chest.specRigidbody.UnitTopRight.ToIntVector2(VectorConversions.Floor);
                    for (int x = bl.x; x <= tr.x; x++)
                        for (int y = bl.y; y <= tr.y; y++)
                            if (GameManager.Instance.Dungeon.data.CheckInBoundsAndValid(x, y))
                                GameManager.Instance.Dungeon.data[x, y].isOccupied = false;
                }
            }
            catch (Exception) { }
            try
            {
                TrackChestEnd(chest, ChestEnd.Retired, null, false);
                chest.DeregisterChestOnMinimap();
                UnityEngine.Object.Destroy(chest.gameObject);
                environmentState.completedMimicChestSources.Add(id);
            }
            catch (Exception) { return false; }
            return true;
        }

        private RewardPedestal FindNativeRewardPedestal(int id)
        {
            if (id <= 0) return null;
            RewardPedestal[] all = UnityEngine.Object.FindObjectsOfType<RewardPedestal>();
            RewardPedestal found = null;
            for (int i = 0; i < all.Length; i++)
            {
                RewardPedestal candidate = all[i];
                if (candidate == null || candidate.pickedUp || IsNpcPersonalReward(candidate)
                    || IsReplicaOrConvertedPedestal(candidate)) continue;
                if (EnvironmentId(EnvironmentPedestal, candidate) != id) continue;
                if (found != null) return null;
                found = candidate;
            }
            return found;
        }

        private bool TryReplayPedestalMimicTransformed(int id, Vector2 position)
        {
            if (environmentState.completedMimicPedestalSources.Contains(id)) return true;
            RewardPedestal pedestal = FindNativeRewardPedestal(id);
            if (pedestal == null) return false;
            try
            {
                if (pedestal.specRigidbody != null && pedestal.specRigidbody.PrimaryPixelCollider != null
                    && GameManager.HasInstance && GameManager.Instance != null
                    && GameManager.Instance.Dungeon != null && GameManager.Instance.Dungeon.data != null)
                {
                    IntVector2 bl = pedestal.specRigidbody.UnitBottomLeft.ToIntVector2(VectorConversions.Floor);
                    IntVector2 tr = pedestal.specRigidbody.UnitTopRight.ToIntVector2(VectorConversions.Floor);
                    for (int x = bl.x; x <= tr.x; x++)
                        for (int y = bl.y; y <= tr.y; y++)
                            if (GameManager.Instance.Dungeon.data.CheckInBoundsAndValid(x, y))
                                GameManager.Instance.Dungeon.data[x, y].isOccupied = false;
                }
            }
            catch (Exception) { }
            try
            {
                pedestal.pickedUp = true;
                RoomHandler room = pedestal.transform.position.GetAbsoluteRoom();
                if (room != null && room.IsRegistered(pedestal)) room.DeregisterInteractable(pedestal);
                UnityEngine.Object.Destroy(pedestal.gameObject);
                environmentState.completedMimicPedestalSources.Add(id);
            }
            catch (Exception) { return false; }
            return true;
        }

        // SpawnBehavior_CR can resume after an open/break and re-enable collision,
        // register the interactable or play the idle/knock clip. Stop just this
        // iterator, never the chest's unrelated revival or reward coroutines.
        public static void ChestTerminalSpawnPostfix(Chest __instance, ref System.Collections.IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && plugin.IsClient && __instance != null
                && __result != null && !IsNpcPersonalReward(__instance))
                __result = plugin.GuardChestSpawn(__instance, __result);
        }

        private System.Collections.IEnumerator GuardChestSpawn(Chest chest, System.Collections.IEnumerator spawn)
        {
            try
            {
                while (chest != null)
                {
                    ChestTerminalView view;
                    if (environmentState.chestTerminalViews.TryGetValue(chest, out view) && view.end != ChestEnd.Live)
                    {
                        if (chest.TemporarilyUnopenable && ChestSpawnPending != null)
                            ChestSpawnPending.SetValue(chest, false);
                        if (chest.majorBreakable != null && view.end != ChestEnd.Retired)
                            chest.majorBreakable.TemporarilyInvulnerable = false;
                        if (chest.VFX_PreSpawn != null) chest.VFX_PreSpawn.SetActive(false);
                        RepairChestView(chest, view);
                        yield break;
                    }
                    if (!spawn.MoveNext()) yield break;
                    yield return spawn.Current;
                }
            }
            finally
            {
                IDisposable disposable = spawn as IDisposable;
                if (disposable != null) disposable.Dispose();
            }
        }

        private static string ChestBreakAnimation(Chest chest)
        {
            string name = ChestBreakOverride == null ? null : ChestBreakOverride.GetValue(chest) as string;
            return string.IsNullOrEmpty(name) ? chest.breakAnimName : name;
        }

        private static tk2dSpriteAnimationClip ChestClip(Chest chest, string name)
        {
            return chest.spriteAnimator != null && !string.IsNullOrEmpty(name)
                ? chest.spriteAnimator.GetClipByName(name) : null;
        }

        // A visual adapter may replace the animation library with a shell which
        // only has closed/open clips. Retain the actual instance's break art.
        private ChestTerminalView ChestView(Chest chest)
        {
            ChestTerminalView view;
            if (!environmentState.chestTerminalViews.TryGetValue(chest, out view))
            {
                view = new ChestTerminalView { originalBreak = ChestClip(chest, ChestBreakAnimation(chest)) };
                environmentState.chestTerminalViews.Add(chest, view);
            }
            return view;
        }

        private static void StopChestIdle(Chest chest)
        {
            if (chest.IsMimic && ChestIsMimicField != null) ChestIsMimicField.SetValue(chest, false);
            if (chest.spriteAnimator != null && chest.spriteAnimator.Playing) chest.spriteAnimator.Stop();
        }

        private bool TrackChestEnd(Chest chest, ChestEnd end, string animation, bool animate)
        {
            ChestTerminalView view = ChestView(chest);
            if (view.end > end) return true;
            if (view.end < end)
            {
                view.end = end;
                view.finishAt = 0f;
                view.animation = end == ChestEnd.Broken ? ChestBreakAnimation(chest) : animation;
                tk2dSpriteAnimationClip clip = ChestClip(chest, view.animation);
                if (animate && clip != null && clip.frames != null && clip.frames.Length > 0 && clip.fps > 0f)
                {
                    // Preserve a native break already in progress. A replay never
                    // restarts the intro, even when the first render was interrupted.
                    view.finishAt = BraveTime.ScaledTimeSinceStartup + clip.frames.Length / clip.fps;
                    if (!chest.spriteAnimator.IsPlaying(clip))
                    {
                        StopChestIdle(chest);
                        chest.spriteAnimator.Play(clip);
                    }
                }
            }
            else if (end == ChestEnd.Opened && !string.IsNullOrEmpty(animation))
                view.animation = animation;
            return RepairChestView(chest, view);
        }

        private static bool RepairChestView(Chest chest, ChestTerminalView view)
        {
            // No native Open, Break, explosion, key transaction, loot, sound or
            // revival here. This also runs after the environment receipt is sent.
            if (chest.IsMimic && ChestIsMimicField != null) ChestIsMimicField.SetValue(chest, false);
            chest.pickedUp = true;
            chest.IsLocked = false;
            chest.m_hasBeenCheckedForFuses = true;
            if (chest.extantFuse != null) chest.ForceKillFuse();
            if (chest.LockAnimator != null && chest.LockAnimator.gameObject != chest.gameObject
                && chest.LockAnimator.gameObject.activeSelf) chest.LockAnimator.gameObject.SetActive(false);
            RoomHandler room = chest.transform.position.GetAbsoluteRoom();
            if (room != null && room.IsRegistered(chest)) room.DeregisterInteractable(chest);
            bool open = view.end == ChestEnd.Opened;
            if (chest.specRigidbody != null && !chest.IsMirrorChest && chest.specRigidbody.enabled != open)
                chest.specRigidbody.enabled = open;
            if (view.end == ChestEnd.Retired)
            {
                StopChestIdle(chest);
                return true;
            }
            if (open)
            {
                chest.IsOpen = true;
                if (chest.majorBreakable != null) chest.majorBreakable.usesTemporaryZeroHitPointsState = false;
            }
            else chest.IsBroken = true;

            tk2dSpriteAnimator animator = chest.spriteAnimator;
            if (animator == null || chest.sprite == null)
            {
                StopChestIdle(chest);
                return false;
            }
            if (!chest.IsMirrorChest && chest.sprite.renderer != null && !chest.sprite.renderer.enabled)
                chest.sprite.renderer.enabled = true;
            tk2dSpriteAnimationClip clip = ChestClip(chest, view.animation);
            if (clip == null && !open) clip = view.originalBreak;
            if (animator.Playing)
            {
                if (BraveTime.ScaledTimeSinceStartup < view.finishAt && animator.IsPlaying(clip)) return false;
                animator.Stop();
            }
            view.finishAt = 0f;
            return CompatChestReconnectApplier.ApplyStaticFrame(chest, clip, true);
        }

        private void RepairTerminalChests()
        {
            foreach (KeyValuePair<Chest, ChestTerminalView> entry in environmentState.chestTerminalViews)
            {
                Chest chest = entry.Key;
                ChestTerminalView view = entry.Value;
                if (chest == null || view.end == ChestEnd.Live || view.end == ChestEnd.Retired
                    || !chest.gameObject.activeInHierarchy) continue;
                // A stronger deferred event owns its own native work. Never paint
                // the weaker view over it, even for one maintenance tick.
                ChestEnd strongest = CurrentChestEnd(chest, 0);
                if (strongest > view.end)
                {
                    // A completed native break needs no second Break call or packet.
                    if (strongest == ChestEnd.Broken && (chest.IsBroken
                        || (chest.majorBreakable != null && chest.majorBreakable.IsDestroyed)))
                        TrackChestEnd(chest, ChestEnd.Broken, null, false);
                    continue;
                }
                RepairChestView(chest, view);
            }
        }

        private bool ReplayRetiredChestCarry(int id, Vector2 position)
        {
            Chest chest = FindChestCarrySource(id, position);
            if (!TryReplayChestCarrySource(id, position)) return false;
            if (chest != null) TrackChestEnd(chest, ChestEnd.Retired, null, false);
            return true;
        }

        private bool TryReplayBrokenChest(int id, Vector2 position)
        {
            int resolved = ResolveChestIdAlias(id);
            Chest chest = environmentState.environmentStates[id].fuseChest
                ?? FindTruthChest(resolved) ?? FindChestCarrySource(resolved, position);
            if (chest == null) return false;
            if (CurrentChestEnd(chest, id) == ChestEnd.Retired) return true;
            return TrackChestEnd(chest, ChestEnd.Broken, null, !chest.IsBroken);
        }

        private bool TryReplayChestOpen(int id, Vector2 position)
        {
            if (IsChestCarrySourceTerminal(id) || environmentState.completedMimicChestSources.Contains(id)) return true;
            int resolvedId = ResolveChestIdAlias(id);
            // The host can accept a unique neighbor. Match the original local request
            // with the same strict position check used for unaliased chests.
            Vector2 requestedPosition;
            if (resolvedId != id && environmentState.confirmedChestOpenPositions.TryGetValue(id, out requestedPosition))
                position = requestedPosition;
            EnvironmentState chestState;
            environmentState.environmentStates.TryGetValue(id, out chestState);
            if (chestState == null && resolvedId > 0 && resolvedId != id)
                environmentState.environmentStates.TryGetValue(resolvedId, out chestState);
            // A late replay cannot adopt the next nearby unopened chest once
            // the original has been transformed or carried away.
            Chest litChest = resolvedId == id && chestState != null ? chestState.fuseChest : null;
            Chest chest = litChest ?? FindTruthChest(resolvedId) ?? FindChestCarrySource(resolvedId, position);
            if (chest == null) return false;
            ChestEnd strongest = CurrentChestEnd(chest, id);
            if (strongest == ChestEnd.Retired) return true;
            if (strongest == ChestEnd.Broken)
            {
                // If a break is still queued, it owns the transition.
                if (!chest.IsBroken && (chest.majorBreakable == null || !chest.majorBreakable.IsDestroyed))
                    return true;
                return TrackChestEnd(chest, ChestEnd.Broken, null, false);
            }
            bool isCoopChest = chestState != null && chestState.coopChest;
            if (ChangeCoopChest(chest, isCoopChest).routine != null) return false;
            try
            {
                bool first = !chest.IsOpen && !chest.pickedUp;
                if (first)
                {
                    if (chest.IsTruthChest) ApplyTruthChestUnseal(chest);
                    if (chest.ChestIdentifier == Chest.SpecialChestIdentifier.SECRET_RAINBOW)
                        chest.RevealSecretRainbow();
                    StopChestIdle(chest);
                    chest.DeregisterChestOnMinimap();
                }
                string anim = string.IsNullOrEmpty(chest.overrideOpenAnimName)
                    ? chest.openAnimName : chest.overrideOpenAnimName;
                string custom;
                if (first && !isCoopChest
                    && (TryApplyCustomChestOpenVisual(id, chest, out custom)
                        || (resolvedId > 0 && resolvedId != id && TryApplyCustomChestOpenVisual(resolvedId, chest, out custom))))
                    anim = custom;
                bool verified = TrackChestEnd(chest, ChestEnd.Opened, anim, first);
                if (first)
                {
                    if (chestState != null && chestState.chestRevival) chest.StartCoroutine(RunChestExchange(chest, true));
                    else AkSoundEngine.PostEvent("play_obj_chest_open_01", chest.gameObject);
                    if (chest.ChestIdentifier == Chest.SpecialChestIdentifier.RAT && chest.SubAnimators != null)
                        foreach (tk2dSpriteAnimator sub in chest.SubAnimators) if (sub != null) sub.Play();
                }
                return verified;
            }
            catch (Exception e) { LogBoth("Chest replay failed: " + e.Message); return false; }
        }
    }
}
