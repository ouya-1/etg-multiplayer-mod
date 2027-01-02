using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private enum NpcGunslingPhase : byte { Paid = 1, Active, Failed, Succeeded }

        private sealed class NpcGunslingTask
        {
            public int source, target, gunPrefab = -1, gunIndex = -1;
            public GunslingChallengeType challenge;
            public NpcGunslingPhase phase;
            public uint clearCycleAtEntry;
            public string kingMode = "modeBegin";
            public byte rewardSteps;
            public PickupState groundState;
            public Vector2 groundPosition;
            public PlayMakerFSM king, servant;
            public Gun suppliedGun;
            public PickupObject ground;
            public bool kingInstalled, servantInstalled, recovered;
            public DeferredRewardDeliveryState groundDeliveryState;
        }

        private sealed class NpcGunslingGroundContext
        {
            public NpcGunslingTask task;
            public ClientJournalRestore restore;
        }

        private sealed class NpcGunslingTaskRecoveryTailState
        {
            internal readonly DeferredRewardLedger npcGunslingRewardLedger = new DeferredRewardLedger();
            internal RoomHandler npcGunslingLastWakeRoom;
            internal Func<DeferredRewardEntry, bool> npcGunslingDeliverDelegate;
            internal Action<string> npcGunslingLogDelegate;
        }

        private readonly NpcGunslingTaskRecoveryTailState npcGunslingTaskRecoveryTail = new NpcGunslingTaskRecoveryTailState();

        private sealed class NpcGunslingRewardCall
        {
            public byte step;
            public NpcGunslingTask previous;
        }

        private readonly List<NpcGunslingTask> npcGunslingTasks = new List<NpcGunslingTask>();
        [ThreadStatic] private static NpcGunslingTask npcGunslingRewardSpawning;

        partial void InstallNpcGunslingTaskHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(TakeConsumable), "OnEnter"),
                prefix: new HarmonyMethod(hooks, "NpcGunslingPaymentPrefix"),
                transpiler: new HarmonyMethod(hooks, "NpcGunslingPaymentTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(ModeSwitchboard), "OnEnter"),
                prefix: new HarmonyMethod(hooks, "NpcGunslingSwitchboardPrefix"));
            harmony.Patch(AccessTools.Method(typeof(CheckGunslingChallengeComplete), "OnEnter"),
                postfix: new HarmonyMethod(hooks, "NpcGunslingTaskEntered"));
            foreach (string method in new[] { "Succeed", "Fail" })
                harmony.Patch(AccessTools.Method(typeof(CheckGunslingChallengeComplete), method),
                    postfix: new HarmonyMethod(hooks, "NpcGunslingTaskResolved"));
            harmony.Patch(AccessTools.Method(typeof(SetMode), "OnEnter"),
                postfix: new HarmonyMethod(hooks, "NpcGunslingModeChanged"));
            foreach (Type action in new[] { typeof(SpawnPickup), typeof(GiveConsumable), typeof(ChangeSaveStat) })
                harmony.Patch(AccessTools.Method(action, "OnEnter"),
                    prefix: new HarmonyMethod(hooks, "NpcGunslingRewardPrefix"),
                    postfix: new HarmonyMethod(hooks, "NpcGunslingRewardPostfix"),
                    finalizer: new HarmonyMethod(hooks, "NpcGunslingRewardFinished"));
            harmony.Patch(AccessTools.Method(typeof(LootEngine), "SpewLoot", new[] { typeof(GameObject), typeof(Vector3) }),
                postfix: new HarmonyMethod(hooks, "NpcGunslingRewardSpewed"));
            foreach (string method in new[] { "Start", "OnEnable" })
                harmony.Patch(AccessTools.Method(typeof(PlayMakerFSM), method),
                    postfix: new HarmonyMethod(hooks, "NpcGunslingFsmEnabled"));
            harmony.Patch(AccessTools.Method(typeof(PlayMakerFSM), "OnDestroy"),
                prefix: new HarmonyMethod(hooks, "NpcGunslingFsmDestroyed"));
        }

        private static bool IsNpcGunslingAction(FsmStateAction action, string owner)
        {
            return Instance != null && Instance.sessionStarted && action.Fsm.Name == "Dungeon FSM"
                && (action.Owner.name == owner || action.Owner.name == owner + "(Clone)");
        }

        private NpcGunslingTask FindNpcGunslingTask(FsmStateAction action)
        {
            RoomHandler source = action.Owner.GetComponent<TalkDoerLite>().GetAbsoluteParentRoom();
            int key = NetworkRoomKey(source.area.basePosition);
            return npcGunslingTasks.Find(task => task.source == key);
        }

        private static T NpcGunslingAction<T>(PlayMakerFSM machine) where T : FsmStateAction
        {
            foreach (FsmState state in machine.Fsm.States)
                foreach (FsmStateAction action in state.Actions)
                    if (action is T) return (T)action;
            return null;
        }

        public static IEnumerable<CodeInstruction> NpcGunslingPaymentTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo debit = AccessTools.Method(typeof(BravePlayMakerUtility), "SetConsumableValue");
            foreach (CodeInstruction original in instructions)
            {
                CodeInstruction instruction = new CodeInstruction(original);
                if (Equals(instruction.operand, debit))
                {
                    CodeInstruction load = new CodeInstruction(OpCodes.Ldarg_0);
                    load.labels.AddRange(instruction.labels);
                    instruction.labels.Clear();
                    yield return load;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "NpcGunslingDebit");
                }
                yield return instruction;
            }
        }

        public static void NpcGunslingDebit(PlayerController player, BravePlayMakerUtility.ConsumableType type,
            float value, TakeConsumable action)
        {
            BravePlayMakerUtility.SetConsumableValue(player, type, value);
            RecordNpcWinchesterDebit(action);
            if (!IsNpcGunslingAction(action, "NPC_GunslingKing") || action.State.Name != "Accepted") return;
            EtgMultiplayerPlugin plugin = Instance;
            RoomHandler source = action.Owner.GetComponent<TalkDoerLite>().GetAbsoluteParentRoom();
            PlayMakerFSM king = action.Fsm.FsmComponent;
            CheckGunslingChallengeComplete checker = NpcGunslingAction<CheckGunslingChallengeComplete>(king);
            SelectGunslingGun selected = NpcGunslingAction<SelectGunslingGun>(king);
            NpcGunslingTask task = new NpcGunslingTask {
                source = NetworkRoomKey(source.area.basePosition), target = NetworkRoomKey(source.injectionTarget.area.basePosition),
                challenge = (GunslingChallengeType)action.Fsm.Variables.GetFsmInt("ChallengeType").Value,
                phase = NpcGunslingPhase.Paid, king = king, kingInstalled = true, suppliedGun = checker.GunToUse };
            if (task.challenge == GunslingChallengeType.SPECIFIC_GUN && selected.SelectedObject != null)
                task.gunPrefab = selected.SelectedObject.GetComponent<Gun>().PickupObjectId;
            plugin.npcGunslingTasks.RemoveAll(existing => existing.source == task.source);
            plugin.npcGunslingTasks.Add(task);
            plugin.PersistClientRecovery();
        }

        static partial void RecordNpcWinchesterDebit(TakeConsumable action);

        public static bool NpcGunslingPaymentPrefix(TakeConsumable __instance)
        {
            if (!IsNpcGunslingAction(__instance, "NPC_GunslingKing") || __instance.State.Name != "Accepted") return true;
            NpcGunslingTask task = Instance.FindNpcGunslingTask(__instance);
            if (task == null || task.phase != NpcGunslingPhase.Paid) return true;
            __instance.Finish();
            return false;
        }

        public static bool NpcGunslingSwitchboardPrefix(ModeSwitchboard __instance)
        {
            if (!IsNpcGunslingAction(__instance, "NPC_GunslingKing")) return true;
            NpcGunslingTask task = Instance.FindNpcGunslingTask(__instance);
            if (task == null || task.phase != NpcGunslingPhase.Paid) return true;
            FsmState accepted = Array.Find(__instance.Fsm.States, state => state.Name == "Accepted");
            List<FsmStateAction> actions = new List<FsmStateAction>(accepted.Actions);
            if (!actions.Exists(action => action is BeginConversation))
            {
                BeginConversation begin = new BeginConversation();
                begin.Init(accepted);
                actions.Insert(0, begin);
                accepted.Actions = actions.ToArray();
            }
            __instance.Finish();
            __instance.Fsm.SetState("Accepted");
            return false;
        }

        public static void NpcGunslingTaskEntered(CheckGunslingChallengeComplete __instance)
        {
            if (!IsNpcGunslingAction(__instance, "NPC_GunslingKing")) return;
            NpcGunslingTask task = Instance.FindNpcGunslingTask(__instance);
            if (task == null) return;
            task.clearCycleAtEntry = Instance.networkRoomLedger.ClientClearCycle;
            task.phase = NpcGunslingPhase.Active;
            task.kingMode = "modeQuest";
            Instance.PersistClientRecovery();
        }

        public static void NpcGunslingTaskResolved(CheckGunslingChallengeComplete __instance, MethodBase __originalMethod)
        {
            if (!IsNpcGunslingAction(__instance, "NPC_GunslingKing")) return;
            NpcGunslingTask task = Instance.FindNpcGunslingTask(__instance);
            if (task == null) return;
            bool success = __originalMethod.Name == "Succeed";
            task.phase = success ? NpcGunslingPhase.Succeeded : NpcGunslingPhase.Failed;
            task.kingMode = success ? "modeSucceed" : "modeFail";
            task.suppliedGun = null;
            if (task.recovered && !__instance.Fsm.Active)
            {
                __instance.Fsm.SetState(success ? "Succeed" : "You are a failure");
                __instance.Fsm.SetState("Idle");
                if (success && task.servantInstalled)
                    task.servant.Fsm.Variables.GetFsmString("currentMode").Value = "modeQuest";
            }
            Instance.PersistClientRecovery();
        }

        public static void NpcGunslingModeChanged(SetMode __instance)
        {
            if (!IsNpcGunslingAction(__instance, "NPC_GunslingKing")) return;
            NpcGunslingTask task = Instance.FindNpcGunslingTask(__instance);
            if (task == null) return;
            task.kingMode = __instance.mode.Value;
            if (task.phase == NpcGunslingPhase.Failed || task.phase == NpcGunslingPhase.Succeeded)
                Instance.PersistClientRecovery();
        }

        private static byte NpcGunslingRewardStep(FsmStateAction action)
        {
            if (!IsNpcGunslingAction(action, "NPC_Manservantes") || action.State.Name != "Gift and End") return 0;
            return action is SpawnPickup ? (byte)1 : action is GiveConsumable ? (byte)2
                : action is ChangeSaveStat ? (byte)4 : (byte)0;
        }

        public static bool NpcGunslingRewardPrefix(FsmStateAction __instance, out object __state)
        {
            __state = null;
            byte step = NpcGunslingRewardStep(__instance);
            if (step == 0) return true;
            NpcGunslingTask task = Instance.FindNpcGunslingTask(__instance);
            if (task == null) return true;
            if ((task.rewardSteps & step) != 0)
            {
                __instance.Finish();
                return false;
            }
            __state = new NpcGunslingRewardCall { step = step, previous = npcGunslingRewardSpawning };
            if (step == 1) npcGunslingRewardSpawning = task;
            return true;
        }

        public static void NpcGunslingRewardPostfix(FsmStateAction __instance, object __state)
        {
            NpcGunslingRewardCall call = (NpcGunslingRewardCall)__state;
            if (call == null || !__instance.Finished) return;
            NpcGunslingTask task = Instance.FindNpcGunslingTask(__instance);
            if (task != null)
            {
                task.rewardSteps |= call.step;
                Instance.PersistClientRecovery();
            }
        }

        public static void NpcGunslingRewardSpewed(DebrisObject __result)
        {
            if (npcGunslingRewardSpawning != null && __result != null)
                npcGunslingRewardSpawning.ground = __result.GetComponent<PickupObject>();
        }

        public static void NpcGunslingRewardFinished(object __state)
        {
            NpcGunslingRewardCall call = (NpcGunslingRewardCall)__state;
            if (call != null && call.step == 1) npcGunslingRewardSpawning = call.previous;
        }

        private List<NpcGunslingTask> CaptureNpcGunslingTasks(PlayerController player)
        {
            List<NpcGunslingTask> saved = new List<NpcGunslingTask>();
            foreach (NpcGunslingTask task in npcGunslingTasks)
            {
                NpcGunslingTask snapshot = new NpcGunslingTask {
                    source = task.source, target = task.target, challenge = task.challenge, phase = task.phase,
                    kingMode = task.kingMode, gunPrefab = task.gunPrefab,
                    gunIndex = task.suppliedGun == null ? -1 : player.inventory.AllGuns.IndexOf(task.suppliedGun),
                    rewardSteps = task.rewardSteps };
                if (task.ground != null && IsNpcPersonalReward(task.ground))
                {
                    snapshot.groundState = CaptureNpcPersonalGroundState(task.ground);
                    snapshot.groundPosition = task.ground.transform.position;
                }
                else if (task.groundDeliveryState == DeferredRewardDeliveryState.Pending)
                {
                    snapshot.groundState = task.groundState;
                    snapshot.groundPosition = task.groundPosition;
                }
                saved.Add(snapshot);
            }
            return saved;
        }

        private static void WriteNpcGunslingTasks(BinaryWriter writer, List<NpcGunslingTask> tasks, RecoveryPickupRefs refs = null)
        {
            writer.Write(0x47534b31);
            writer.Write(tasks.Count);
            foreach (NpcGunslingTask task in tasks)
            {
                writer.Write(task.source); writer.Write(task.target); writer.Write((byte)task.challenge);
                writer.Write((byte)task.phase); writer.Write(task.kingMode);
                writer.Write(refs == null || task.gunPrefab == -1 ? task.gunPrefab : refs.WriteId(task.gunPrefab, 1));
                writer.Write(task.gunIndex); writer.Write(task.rewardSteps);
                byte[] ground = task.groundState == null ? new byte[0] : EncodeRecoveryPickupState(task.groundState, refs);
                writer.Write(ground.Length); writer.Write(ground);
                writer.Write(task.groundPosition.x); writer.Write(task.groundPosition.y);
            }
        }

        private static List<NpcGunslingTask> ReadNpcGunslingTasks(BinaryReader reader, RecoveryInventory inventory,
            RecoveryPickupRefs refs = null)
        {
            List<NpcGunslingTask> tasks = new List<NpcGunslingTask>();
            if ((refs == null || !refs.Stamped) && reader.BaseStream.Position == reader.BaseStream.Length) return tasks;
            RequireRecovery(reader.ReadInt32() == 0x47534b31, "Invalid Gunsling task section.");
            int count = reader.ReadInt32();
            RequireRecovery(count >= 0 && count <= reader.BaseStream.Length - reader.BaseStream.Position,
                "Invalid Gunsling task count.");
            HashSet<int> sources = new HashSet<int>();
            for (int index = 0; index < count; index++)
            {
                NpcGunslingTask task = new NpcGunslingTask {
                    source = reader.ReadInt32(), target = reader.ReadInt32(), challenge = (GunslingChallengeType)reader.ReadByte(),
                    phase = (NpcGunslingPhase)reader.ReadByte(), kingMode = reader.ReadString(),
                    gunPrefab = reader.ReadInt32(), gunIndex = reader.ReadInt32(), rewardSteps = reader.ReadByte() };
                if (refs != null && task.gunPrefab != -1) task.gunPrefab = refs.ReadId(task.gunPrefab, 1);
                int length = reader.ReadInt32();
                RequireRecovery(length >= 0 && length <= MaxPickupStateBytes, "Invalid Gunsling ground reward size.");
                if (length != 0)
                {
                    byte[] ground = reader.ReadBytes(length);
                    task.groundState = DecodeRecoveryPickupState(ground, refs);
                    RequireRecovery(task.groundState != null, "Invalid Gunsling ground reward.");
                }
                task.groundPosition = new Vector2(reader.ReadSingle(), reader.ReadSingle());
                RequireRecovery(sources.Add(task.source) && task.challenge >= GunslingChallengeType.NO_DAMAGE
                    && task.challenge <= GunslingChallengeType.DAISUKE_CHALLENGES
                    && task.phase >= NpcGunslingPhase.Paid && task.phase <= NpcGunslingPhase.Succeeded
                    && task.rewardSteps <= 7 && task.gunPrefab >= -1 && task.gunPrefab <= ushort.MaxValue
                    && task.gunIndex >= -1 && task.gunIndex < inventory.guns.Count
                    && IsFinite(task.groundPosition.x) && IsFinite(task.groundPosition.y)
                    && (task.kingMode == "modeBegin" || task.kingMode == "modeQuest" || task.kingMode == "modeFail"
                        || task.kingMode == "modeCompleteFail" || task.kingMode == "modeSucceed" || task.kingMode == "modeComplete"),
                    "Invalid Gunsling task record.");
                if (task.gunIndex >= 0)
                    RequireRecovery(inventory.guns[task.gunIndex].state.pickupId == task.gunPrefab
                        && (inventory.guns[task.gunIndex].state.flags & 16) != 0, "Invalid supplied Gunsling gun binding.");
                tasks.Add(task);
            }
            return tasks;
        }

        private static PlayMakerFSM FindNpcGunslingMachine(int source, string name)
        {
            FloorScenes scenes = RecoveryScenes.Current();
            foreach (PlayMakerFSM machine in Resources.FindObjectsOfTypeAll<PlayMakerFSM>())
            {
                if (!machine.gameObject.scene.IsValid() || !scenes.Contains(machine.gameObject)
                    || machine.FsmName != "Dungeon FSM" || (machine.name != name && machine.name != name + "(Clone)")) continue;
                TalkDoerLite npc = machine.GetComponent<TalkDoerLite>();
                RoomHandler room = npc.GetAbsoluteParentRoom();
                if (room == null || NetworkRoomKey(room.area.basePosition) != source) continue;
                return machine;
            }
            return null;
        }

        private bool NpcGunslingRecoveryReady(ClientRecoveryJournal journal)
        {
            if (journal.floor != myFloor) return true;
            foreach (NpcGunslingTask task in journal.gunslingTasks)
            {
                PlayMakerFSM king = FindNpcGunslingMachine(task.source, "NPC_GunslingKing");
                PlayMakerFSM servant = FindNpcGunslingMachine(task.source, "NPC_Manservantes");
                if (king == null || servant == null || !networkRooms.ContainsKey(task.target)) return false;
            }
            return true;
        }

        private void RestoreNpcGunslingTasks(ClientJournalRestore restore)
        {
            if (restore.snapshot.floor != restore.floor) return;
            foreach (NpcGunslingTask task in restore.snapshot.gunslingTasks)
            {
                NpcGunslingTask previous = npcGunslingTasks.Find(existing => existing.source == task.source);
                if (previous != null)
                {
                    AbandonNpcGunslingGround(previous, "task-replaced");
                    if (previous.king != null && previous.kingInstalled) previous.king.Fsm.SetState("Idle");
                    npcGunslingTasks.Remove(previous);
                }
                task.king = FindNpcGunslingMachine(task.source, "NPC_GunslingKing");
                task.servant = FindNpcGunslingMachine(task.source, "NPC_Manservantes");
                RoomHandler target = GameManager.Instance.Dungeon.data.rooms.Find(
                    room => NetworkRoomKey(room.area.basePosition) == task.target);
                RequireRecovery(task.king != null && task.servant != null && target != null, "Gunsling task world is unavailable.");
                task.king.GetComponent<TalkDoerLite>().GetAbsoluteParentRoom().injectionTarget = target;
                task.suppliedGun = task.gunIndex < 0 ? null : restore.player.inventory.AllGuns[task.gunIndex];
                if (task.groundState != null)
                {
                    if (previous != null && previous.ground != null && IsNpcPersonalReward(previous.ground))
                        task.ground = previous.ground;
                    else RestoreNpcGunslingGround(task, restore);
                }
                npcGunslingTasks.Add(task);
                task.recovered = true;
                NpcGunslingFsmEnabled(task.king);
                NpcGunslingFsmEnabled(task.servant);
            }
        }

        public static void NpcGunslingFsmEnabled(PlayMakerFSM __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            NpcGunslingTask task = plugin.npcGunslingTasks.Find(record => record.king == __instance || record.servant == __instance);
            if (task == null) return;
            if (task.king == __instance)
            {
                if (task.kingInstalled) return;
                if (!__instance.Fsm.Initialized) __instance.Fsm.Init(__instance);
                __instance.Fsm.Variables.GetFsmInt("ChallengeType").Value = (int)task.challenge;
                __instance.Fsm.Variables.GetFsmString("currentMode").Value = task.kingMode;
                CheckGunslingChallengeComplete checker = NpcGunslingAction<CheckGunslingChallengeComplete>(__instance);
                if (task.gunPrefab >= 0 && (task.phase == NpcGunslingPhase.Paid || task.phase == NpcGunslingPhase.Active))
                {
                    Gun prefab = (Gun)PickupObjectDatabase.GetById(task.gunPrefab);
                    NpcGunslingAction<SelectGunslingGun>(__instance).SelectedObject = prefab.gameObject;
                    __instance.Fsm.Variables.GetFsmString("npcReplacementString").Value = prefab.encounterTrackable.journalData.GetPrimaryDisplayName();
                    checker.GunToUsePrefab = task.suppliedGun == null ? null : prefab;
                    checker.GunToUse = task.suppliedGun;
                }
                task.kingInstalled = true;
                __instance.Fsm.RestartOnEnable = false;
                if (!__instance.Fsm.Started) __instance.Fsm.Start();
                __instance.Fsm.SetState(task.phase == NpcGunslingPhase.Active ? "Wait For Quest Complete" : "Idle");
            }
            else
            {
                if (task.servantInstalled || !__instance.enabled || !__instance.gameObject.activeInHierarchy
                    || !__instance.Fsm.Started) return;
                task.servantInstalled = true;
                __instance.Fsm.RestartOnEnable = false;
                __instance.Fsm.Variables.GetFsmString("currentMode").Value = task.phase != NpcGunslingPhase.Succeeded
                    ? "modeBegin" : task.rewardSteps == 7 ? "modeComplete" : "modeQuest";
                __instance.Fsm.SetState("Idle");
            }
        }

        private void TickNpcGunslingTasks(bool late)
        {
            if (!sessionStarted) return;
            foreach (NpcGunslingTask task in npcGunslingTasks)
            {
                if (!task.recovered || task.phase != NpcGunslingPhase.Active || task.king == null
                    || (task.king.enabled && task.king.gameObject.activeInHierarchy)) continue;
                if (late) task.king.Fsm.LateUpdate();
                else task.king.Fsm.Update();
            }
        }

        public static void NpcGunslingFsmDestroyed(PlayMakerFSM __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            NpcGunslingTask task = plugin.npcGunslingTasks.Find(record => record.king == __instance);
            if (task == null || !task.recovered) return;
            plugin.AbandonNpcGunslingGround(task, "npc-removed");
            __instance.Fsm.RestartOnEnable = true;
            __instance.Fsm.Stop();
        }

        private void LogNpcGunslingDeferred(string message)
        {
            LogBoth(message);
        }

        private bool DeliverNpcGunslingEntry(DeferredRewardEntry entry)
        {
            NpcGunslingGroundContext ctx = entry == null ? null : entry.context as NpcGunslingGroundContext;
            if (ctx == null || ctx.task == null || ctx.restore == null) return true;
            NpcGunslingTask task = ctx.task;
            ClientJournalRestore restore = ctx.restore;
            if (task.groundDeliveryState != DeferredRewardDeliveryState.Pending) return true;
            if (!restore.completed || restore.failed) return false;
            if (restore.floor != myFloor || !GameManager.HasInstance
                || !ReferenceEquals(restore.dungeon, GameManager.Instance.Dungeon))
            {
                AbandonNpcGunslingGround(task, "floor-exit");
                return false;
            }
            return RestoreNpcGunslingGround(task, restore);
        }

        private void TickNpcGunslingGroundRecovery()
        {
            if (npcGunslingTaskRecoveryTail.npcGunslingRewardLedger.PendingCount == 0) return;
            if (npcGunslingTaskRecoveryTail.npcGunslingLogDelegate == null)
                npcGunslingTaskRecoveryTail.npcGunslingLogDelegate = LogNpcGunslingDeferred;
            if (npcGunslingTaskRecoveryTail.npcGunslingDeliverDelegate == null)
                npcGunslingTaskRecoveryTail.npcGunslingDeliverDelegate = DeliverNpcGunslingEntry;
            float now = Time.unscaledTime;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController player = gm == null ? null : gm.PrimaryPlayer;
            RoomHandler currentRoom = player == null ? null : player.CurrentRoom;
            if (currentRoom != null && !ReferenceEquals(currentRoom, npcGunslingTaskRecoveryTail.npcGunslingLastWakeRoom))
            {
                bool changed = npcGunslingTaskRecoveryTail.npcGunslingLastWakeRoom != null;
                npcGunslingTaskRecoveryTail.npcGunslingLastWakeRoom = currentRoom;
                if (changed) npcGunslingTaskRecoveryTail.npcGunslingRewardLedger.WakeAll(now);
            }
            // Check floor/dungeon exit even before retryAt expires so abandoned entries retire promptly.
            for (int index = 0; index < npcGunslingTasks.Count; index++)
            {
                NpcGunslingTask task = npcGunslingTasks[index];
                if (task.groundDeliveryState != DeferredRewardDeliveryState.Pending) continue;
                DeferredRewardEntry pending = FindNpcGunslingPendingEntry(task);
                NpcGunslingGroundContext ctx = pending == null ? null : pending.context as NpcGunslingGroundContext;
                if (ctx == null || ctx.restore == null) continue;
                if (!ctx.restore.completed || ctx.restore.failed) continue;
                if (ctx.restore.floor != myFloor || gm == null || !ReferenceEquals(ctx.restore.dungeon, gm.Dungeon))
                    AbandonNpcGunslingGround(task, "floor-exit");
            }
            npcGunslingTaskRecoveryTail.npcGunslingRewardLedger.Tick(myFloor, now, npcGunslingTaskRecoveryTail.npcGunslingDeliverDelegate, npcGunslingTaskRecoveryTail.npcGunslingLogDelegate);
        }

        private DeferredRewardEntry FindNpcGunslingPendingEntry(NpcGunslingTask task)
        {
            if (task == null) return null;
            return npcGunslingTaskRecoveryTail.npcGunslingRewardLedger.FindPendingBySource(
                DeferredRewardSourceKind.GunslingGround, task.source);
        }

        private void AbandonNpcGunslingGround(NpcGunslingTask task, string reason)
        {
            if (task == null || task.groundDeliveryState != DeferredRewardDeliveryState.Pending) return;
            int floor = myFloor;
            DeferredRewardEntry entry = FindNpcGunslingPendingEntry(task);
            if (entry != null)
            {
                NpcGunslingGroundContext ctx = entry.context as NpcGunslingGroundContext;
                if (ctx != null && ctx.restore != null) floor = ctx.restore.floor;
            }
            int pickupId = task.groundState == null ? -1 : task.groundState.pickupId;
            LogBoth("NPC-GUNSLING-RECOVERY-DROP-ABANDONED: source=" + task.source
                + " pickup=" + pickupId + " floor=" + floor + " reason=" + reason);
            task.groundDeliveryState = DeferredRewardDeliveryState.Abandoned;
            if (entry != null)
                npcGunslingTaskRecoveryTail.npcGunslingRewardLedger.AbandonEntry(entry, reason, null);
        }

        private bool RestoreNpcGunslingGround(NpcGunslingTask task, ClientJournalRestore restore)
        {
            TalkDoerLite talk = task.king == null ? null : task.king.GetComponent<TalkDoerLite>();
            RoomHandler room = talk == null ? null : talk.GetAbsoluteParentRoom();
            Vector2 position;
            if (!GroundDropPosition.TryResolve(room, task.groundPosition, true, out position))
            {
                Vector2 fallback = task.groundPosition;
                RoomHandler playerRoom = restore.player == null ? null : restore.player.CurrentRoom;
                if (restore.player != null) fallback = (Vector2)restore.player.transform.position;
                else if (room != null && room.area != null)
                    fallback = new Vector2(room.area.basePosition.x + room.area.dimensions.x * 0.5f,
                        room.area.basePosition.y + room.area.dimensions.y * 0.5f);
                if (!GroundDropPosition.TryResolve(playerRoom != null ? playerRoom : room, fallback, true, out position))
                {
                    if (task.groundDeliveryState != DeferredRewardDeliveryState.Pending)
                    {
                        task.groundDeliveryState = DeferredRewardDeliveryState.Pending;
                        if (npcGunslingTaskRecoveryTail.npcGunslingLogDelegate == null)
                            npcGunslingTaskRecoveryTail.npcGunslingLogDelegate = LogNpcGunslingDeferred;
                        NpcGunslingGroundContext ctx = new NpcGunslingGroundContext { task = task, restore = restore };
                        DeferredRewardEntry entry = npcGunslingTaskRecoveryTail.npcGunslingRewardLedger.Enqueue(
                            restore.floor, DeferredRewardSourceKind.GunslingGround, task.source, 0u,
                            0, null, Time.unscaledTime + DeferredRewardLedger.FastRetrySeconds,
                            ctx, npcGunslingTaskRecoveryTail.npcGunslingLogDelegate);
                        entry.retryAt = Time.unscaledTime + DeferredRewardLedger.FastRetrySeconds;
                    }
                    return false;
                }
            }
            PlayerController previousPlayer = npcPersonalSpawnPlayer;
            bool previousSpawning = spawningSharedPickup;
            npcPersonalSpawnPlayer = restore.player;
            pickupsLocalState.spawn.Enter();
            DebrisObject debris = null;
            bool applied = false;
            try
            {
                GameObject prefab = PickupObjectDatabase.GetById(task.groundState.pickupId).gameObject;
                debris = LootEngine.SpawnItem(prefab, position, Vector2.zero, 0f, false, false, true);
                if (!restore.completed) restore.created.Add(debris.gameObject);
                task.ground = debris.GetComponent<PickupObject>();
                ApplyPickupState(task.ground, task.groundState, false);
                RestoreNpcPersonalGroundKey(task.ground, task.groundState);
                task.groundDeliveryState = DeferredRewardDeliveryState.Spawned;
                DeferredRewardEntry existing = FindNpcGunslingPendingEntry(task);
                if (existing != null) npcGunslingTaskRecoveryTail.npcGunslingRewardLedger.MarkSpawned(existing);
                applied = true;
                return true;
            }
            finally
            {
                npcPersonalSpawnPlayer = previousPlayer;
                pickupsLocalState.spawn.Restore(previousSpawning);
                if (restore.completed && !applied)
                {
                    AbandonNpcGunslingGround(task, "apply-failed");
                    if (debris != null)
                    {
                        restore.player.additionalItems.Remove(task.ground);
                        UnityEngine.Object.Destroy(debris.gameObject);
                    }
                    task.ground = null;
                }
            }
        }

        private void CleanupNpcGunslingRestore(ClientJournalRestore restore)
        {
            foreach (NpcGunslingTask task in restore.snapshot.gunslingTasks)
            {
                AbandonNpcGunslingGround(task, "rollback");
                if (task.king != null && task.kingInstalled) task.king.Fsm.SetState("Idle");
                npcGunslingTasks.Remove(task);
            }
        }
    }
}
