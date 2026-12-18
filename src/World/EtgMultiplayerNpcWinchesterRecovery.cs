using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private enum NpcWinchesterPhase : byte { Paid = 1, Playing, Waiting, Reward, Finished }

        private sealed class NpcWinchesterGame
        {
            public int source, gunIndex = -1, ammo = -1, bounces, shots, hits, score, targetMask, rewardStep;
            public float rewardRemaining, waitingRemaining;
            public NpcWinchesterPhase phase;
            public bool silent, shouldSpawnChest, recovered, machineInstalled;
            public string mode = "modeBegin";
            public string victoryText = "", victoryText2 = "", victoryAnim = "";
            public ArtfulDodgerRoomController controller;
            public PlayMakerFSM machine;
            public Gun gun;
            public Projectile lastProjectile;
            public PlayerController waitingOwner;
            public List<NpcWinchesterShot> shotsInFlight = new List<NpcWinchesterShot>();
            public IEnumerator nativeReward, observedReward;
            public IEnumerator observedWaiting;
            public Coroutine resumed;
            public NpcWinchesterChest rewardChest;
            public bool resumeReward;
        }

        private readonly List<NpcWinchesterGame> npcWinchesterGames = new List<NpcWinchesterGame>();
        private bool npcWinchesterRewardAdvancing;
        private static readonly FieldInfo NpcWinchesterRoomFsm =
            AccessTools.Field(typeof(ArtfulDodgerRoomController), "m_fsm");
        private static readonly FieldInfo NpcWinchesterRoomActive =
            AccessTools.Field(typeof(ArtfulDodgerRoomController), "m_hasActivated");
        private static readonly FieldInfo NpcWinchesterRoomReward =
            AccessTools.Field(typeof(ArtfulDodgerRoomController), "m_rewardHandled");
        private static readonly FieldInfo NpcWinchesterRoomTargets =
            AccessTools.Field(typeof(ArtfulDodgerRoomController), "m_targets");
        private static readonly FieldInfo NpcWinchesterRoomCameras =
            AccessTools.Field(typeof(ArtfulDodgerRoomController), "m_cameraZones");
        private static readonly FieldInfo NpcWinchesterLastProjectileField =
            AccessTools.Field(typeof(ArtfulDodgerGunController), "m_lastProjectile");
        private static readonly FieldInfo NpcWinchesterRewardWait =
            AccessTools.Field(typeof(WaitForSeconds), "m_Seconds");

        partial void InstallNpcWinchesterShotHooks(Harmony harmony);

        partial void InstallNpcWinchesterHooks(Harmony harmony)
        {
            InstallNpcWinchesterShotHooks(harmony);
            Type hooks = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(TakeConsumable), "OnEnter"),
                prefix: new HarmonyMethod(hooks, "NpcWinchesterPaymentPrefix"));
            harmony.Patch(AccessTools.Method(typeof(ModeSwitchboard), "OnEnter"),
                prefix: new HarmonyMethod(hooks, "NpcWinchesterSwitchboardPrefix"));
            harmony.Patch(AccessTools.Method(typeof(ArtfulDodgerRoomController), "Activate"),
                postfix: new HarmonyMethod(hooks, "NpcWinchesterActivated"));
            harmony.Patch(AccessTools.Method(typeof(ArtfulDodgerRoomController), "HandleReward"),
                postfix: new HarmonyMethod(hooks, "NpcWinchesterRewardRoutine"));
            harmony.Patch(AccessTools.Method(typeof(ArtfulDodgerRoomController), "LateUpdate"),
                prefix: new HarmonyMethod(hooks, "NpcWinchesterUpdateAllowed"));
            harmony.Patch(AccessTools.Method(typeof(ArtfulDodgerGunController), "Start"),
                prefix: new HarmonyMethod(hooks, "NpcWinchesterGunStartPrefix"),
                postfix: new HarmonyMethod(hooks, "NpcWinchesterGunStarted"));
            harmony.Patch(AccessTools.Method(typeof(ArtfulDodgerGunController), "Update"),
                prefix: new HarmonyMethod(hooks, "NpcWinchesterUpdateAllowed"));
            harmony.Patch(AccessTools.Method(typeof(ArtfulDodgerGunController), "HandleDelayedReward"),
                postfix: new HarmonyMethod(hooks, "NpcWinchesterWaiting"));
            harmony.Patch(AccessTools.Method(typeof(PostShootProjectileModifier), "Start"),
                prefix: new HarmonyMethod(hooks, "NpcWinchesterModifierStart"));
            harmony.Patch(AccessTools.Method(typeof(PlayMakerFSM), "Start"),
                postfix: new HarmonyMethod(hooks, "NpcWinchesterFsmStarted"));
            harmony.Patch(AccessTools.Method(typeof(SetMode), "OnEnter"),
                postfix: new HarmonyMethod(hooks, "NpcWinchesterModeChanged"));
        }

        private static bool IsNpcWinchesterAction(FsmStateAction action)
        {
            return Instance != null && Instance.sessionStarted && action.Fsm.Name == "DODGER Game of Skill FSM"
                && (action.Owner.name == "NPC_Artful_Dodger" || action.Owner.name == "NPC_Artful_Dodger(Clone)");
        }

        private static int NpcWinchesterRoomKey(FsmStateAction action)
        {
            RoomHandler room = action.Owner.GetComponent<TalkDoerLite>().GetAbsoluteParentRoom();
            return room == null ? 0 : NetworkRoomKey(room.area.basePosition);
        }

        private NpcWinchesterGame FindNpcWinchesterGame(int source)
        {
            return npcWinchesterGames.Find(game => game.source == source);
        }

        private static PlayMakerFSM FindNpcWinchesterMachine(int source)
        {
            FloorScenes scenes = RecoveryScenes.Current();
            foreach (PlayMakerFSM machine in Resources.FindObjectsOfTypeAll<PlayMakerFSM>())
            {
                if (!machine.gameObject.scene.IsValid() || !scenes.Contains(machine.gameObject)
                    || machine.FsmName != "DODGER Game of Skill FSM") continue;
                TalkDoerLite npc = machine.GetComponent<TalkDoerLite>();
                RoomHandler room = npc.GetAbsoluteParentRoom();
                if (room != null && NetworkRoomKey(room.area.basePosition) == source) return machine;
            }
            return null;
        }

        private static ArtfulDodgerRoomController FindNpcWinchesterController(int source)
        {
            FloorScenes scenes = RecoveryScenes.Current();
            foreach (ArtfulDodgerRoomController controller in Resources.FindObjectsOfTypeAll<ArtfulDodgerRoomController>())
            {
                if (!controller.gameObject.scene.IsValid() || !scenes.Contains(controller.gameObject)) continue;
                RoomHandler room = controller.GetAbsoluteParentRoom();
                if (room != null && NetworkRoomKey(room.area.basePosition) == source) return controller;
            }
            return null;
        }

        private static List<ArtfulDodgerTargetController> NpcWinchesterTargets(ArtfulDodgerRoomController controller)
        {
            List<ArtfulDodgerTargetController> targets = new List<ArtfulDodgerTargetController>(
                (List<ArtfulDodgerTargetController>)NpcWinchesterRoomTargets.GetValue(controller));
            targets.Sort(delegate(ArtfulDodgerTargetController left, ArtfulDodgerTargetController right)
            {
                int horizontal = left.PlacedPosition.x.CompareTo(right.PlacedPosition.x);
                return horizontal != 0 ? horizontal : left.PlacedPosition.y.CompareTo(right.PlacedPosition.y);
            });
            return targets;
        }

        private static Gun NpcWinchesterFindGun(PlayerController player)
        {
            if (player == null || player.inventory == null) return null;
            foreach (Gun candidate in player.inventory.AllGuns)
                if (candidate != null && candidate.PickupObjectId == 251
                    && candidate.GetComponent<ArtfulDodgerGunController>() != null) return candidate;
            return null;
        }

        static partial void RecordNpcWinchesterDebit(TakeConsumable action)
        {
            if (!IsNpcWinchesterAction(action) || action.State.Name != "Pay") return;
            EtgMultiplayerPlugin plugin = Instance;
            int source = NpcWinchesterRoomKey(action);
            ArtfulDodgerRoomController controller = FindNpcWinchesterController(source);
            if (controller == null) return;
            plugin.npcWinchesterGames.RemoveAll(game => game.source == source);
            plugin.npcWinchesterGames.Add(new NpcWinchesterGame {
                source = source, phase = NpcWinchesterPhase.Paid,
                bounces = Mathf.RoundToInt(controller.NumberBounces),
                shots = Mathf.RoundToInt(controller.NumberShots),
                machine = action.Fsm.FsmComponent, controller = controller });
            plugin.PersistClientRecovery();
        }

        public static bool NpcWinchesterPaymentPrefix(TakeConsumable __instance)
        {
            if (!IsNpcWinchesterAction(__instance) || __instance.State.Name != "Pay") return true;
            NpcWinchesterGame game = Instance.FindNpcWinchesterGame(NpcWinchesterRoomKey(__instance));
            if (game == null || game.phase != NpcWinchesterPhase.Paid) return true;
            __instance.Fsm.Event(__instance.success);
            __instance.Finish();
            return false;
        }

        public static bool NpcWinchesterSwitchboardPrefix(ModeSwitchboard __instance)
        {
            if (!IsNpcWinchesterAction(__instance)) return true;
            NpcWinchesterGame game = Instance.FindNpcWinchesterGame(NpcWinchesterRoomKey(__instance));
            if (game == null || game.phase != NpcWinchesterPhase.Paid) return true;
            FsmState start = Array.Find(__instance.Fsm.States, state => state.Name == "Give Gun & Start");
            if (start == null) return true;
            TalkDoerLite npc = __instance.Owner.GetComponent<TalkDoerLite>();
            npc.TalkingPlayer = GameManager.Instance.PrimaryPlayer;
            BeginConversation begin = new BeginConversation();
            begin.Init(__instance.State);
            begin.OnEnter();
            __instance.Finish();
            __instance.Fsm.SetState(start.Name);
            return false;
        }

        public static void NpcWinchesterActivated(ArtfulDodgerRoomController __instance, Fsm sourceFsm)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return;
            int source = NetworkRoomKey(__instance.GetAbsoluteParentRoom().area.basePosition);
            NpcWinchesterGame game = plugin.FindNpcWinchesterGame(source);
            if (game == null) return;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            if (game.gun == null) game.gun = NpcWinchesterFindGun(player);
            if (game.gun != null)
            {
                game.gunIndex = player.inventory.AllGuns.IndexOf(game.gun);
                game.ammo = game.gun.CurrentAmmo;
                PostShootProjectileModifier modifier =
                    game.gun.GetComponent<PostShootProjectileModifier>();
                if (modifier != null) game.bounces = modifier.NumberBouncesToSet;
            }
            game.phase = NpcWinchesterPhase.Playing;
            game.mode = "modeGame";
            __instance.gamePlayingPlayer = player;
            plugin.PersistClientRecovery();
        }

        public static bool NpcWinchesterGunStartPrefix(ArtfulDodgerGunController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (plugin.ClientRecoveryBlocked) return false;
            Gun gun = __instance.GetComponent<Gun>();
            return !plugin.npcWinchesterGames.Exists(game => game.recovered && game.gun == gun);
        }

        public static void NpcWinchesterGunStarted(ArtfulDodgerGunController __instance, bool __runOriginal)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (!__runOriginal || plugin == null || !plugin.sessionStarted) return;
            Gun gun = __instance.GetComponent<Gun>();
            PlayerController owner = gun == null ? null : gun.CurrentOwner as PlayerController;
            if (gun == null || owner == null) return;
            RoomHandler room = GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(
                gun.transform.position.IntXY());
            List<ArtfulDodgerRoomController> controllers =
                room.GetComponentsAbsoluteInRoom<ArtfulDodgerRoomController>();
            if (controllers.Count == 0) return;
            ArtfulDodgerRoomController controller = controllers[0];
            int source = NetworkRoomKey(controller.GetAbsoluteParentRoom().area.basePosition);
            NpcWinchesterGame game = plugin.FindNpcWinchesterGame(source);
            if (game == null) return;
            game.phase = NpcWinchesterPhase.Playing;
            game.controller = controller;
            game.gun = gun;
            game.gunIndex = owner.inventory.AllGuns.IndexOf(gun);
            game.ammo = gun.CurrentAmmo;
            PostShootProjectileModifier modifier = gun.GetComponent<PostShootProjectileModifier>();
            if (modifier != null) game.bounces = modifier.NumberBouncesToSet;
            controller.gamePlayingPlayer = owner;
            plugin.PersistClientRecovery();
        }

        public static bool NpcWinchesterUpdateAllowed()
        {
            return Instance == null || !Instance.sessionStarted || !Instance.ClientRecoveryBlocked;
        }

        public static void NpcWinchesterWaiting(ArtfulDodgerGunController __instance, ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return;
            Gun gun = __instance.GetComponent<Gun>();
            NpcWinchesterGame game = plugin.npcWinchesterGames.Find(record => record.gun == gun);
            if (game == null || game.phase != NpcWinchesterPhase.Playing) return;
            game.phase = NpcWinchesterPhase.Waiting;
            game.waitingRemaining = 5f;
            game.waitingOwner = game.controller != null ? game.controller.gamePlayingPlayer : null;
            game.lastProjectile = NpcWinchesterLastProjectileField != null
                ? NpcWinchesterLastProjectileField.GetValue(__instance) as Projectile
                : null;
            if (__result != null)
            {
                game.observedWaiting = plugin.ObserveNpcWinchesterWaiting(game, __result);
                __result = game.observedWaiting;
            }
            plugin.PersistClientRecovery();
        }

        private IEnumerator ObserveNpcWinchesterWaiting(NpcWinchesterGame game, IEnumerator native)
        {
            FieldInfo remaining = native == null ? null : AccessTools.Field(native.GetType(), "<elapsed>__0");
            while (game.phase == NpcWinchesterPhase.Waiting && native != null)
            {
                while (ClientRecoveryBlocked) yield return null;
                if (!native.MoveNext()) yield break;
                object rawRemaining = remaining != null ? remaining.GetValue(native) : null;
                if (rawRemaining is float)
                    game.waitingRemaining = Mathf.Max(0f, (float)rawRemaining);
                else
                    game.waitingRemaining = Mathf.Max(0f, game.waitingRemaining - Time.deltaTime);
                yield return native.Current;
            }
        }

        public static bool NpcWinchesterModifierStart(PostShootProjectileModifier __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            Gun gun = __instance.GetComponent<Gun>();
            foreach (NpcWinchesterGame game in plugin.npcWinchesterGames)
                if (game.gun == gun)
                {
                    __instance.NumberBouncesToSet = game.bounces;
                    return true;
                }
            return true;
        }

        public static void NpcWinchesterFsmStarted(PlayMakerFSM __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            NpcWinchesterGame game = plugin.npcWinchesterGames.Find(record =>
                record.recovered && !record.machineInstalled && record.machine == __instance);
            if (game != null) plugin.InstallNpcWinchesterMachine(game);
        }

        public static void NpcWinchesterModeChanged(SetMode __instance)
        {
            if (!IsNpcWinchesterAction(__instance)) return;
            NpcWinchesterGame game = Instance.FindNpcWinchesterGame(NpcWinchesterRoomKey(__instance));
            if (game == null) return;
            game.mode = __instance.mode.Value;
            Instance.PersistClientRecovery();
        }

        public static void NpcWinchesterRewardRoutine(ArtfulDodgerRoomController __instance, ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return;
            RoomHandler room = __instance != null ? __instance.GetAbsoluteParentRoom() : null;
            if (room == null) return;
            int source = NetworkRoomKey(room.area.basePosition);
            NpcWinchesterGame game = plugin.FindNpcWinchesterGame(source);
            if (game == null) return;
            if (__result == null) return;
            if (game.resumeReward)
            {
                game.resumeReward = false;
                Type resultType = __result.GetType();
                FieldInfo pcField = AccessTools.Field(resultType, "$PC");
                if (pcField != null) pcField.SetValue(__result, game.rewardStep);
                FieldInfo brokenField = AccessTools.Field(resultType, "<numBroken>__0");
                if (brokenField != null) brokenField.SetValue(__result, game.score);
            }
            else
            {
                if (__instance.Completed) return;
                game.targetMask = NpcWinchesterTargetMask(NpcWinchesterTargets(__instance));
                game.hits = NpcWinchesterBitCount(game.targetMask);
                game.score = game.hits;
                game.rewardStep = 0;
            }
            game.phase = NpcWinchesterPhase.Reward;
            game.nativeReward = __result;
            IEnumerator native = __result;
            game.observedReward = plugin.ObserveNpcWinchesterReward(game, native);
            __result = game.observedReward;
        }

        private IEnumerator ObserveNpcWinchesterReward(NpcWinchesterGame game, IEnumerator native)
        {
            if (native == null) yield break;
            Type type = native.GetType();
            FieldInfo stepField = AccessTools.Field(type, "$PC");
            FieldInfo scoreField = AccessTools.Field(type, "<numBroken>__0");
            while (true)
            {
                while (ClientRecoveryBlocked) yield return null;
                bool advanced;
                npcWinchesterRewardAdvancing = true;
                try { advanced = native.MoveNext(); }
                finally { npcWinchesterRewardAdvancing = false; }
                if (!advanced) break;
                object rawStep = stepField != null ? stepField.GetValue(native) : null;
                if (rawStep is int) game.rewardStep = (int)rawStep;
                object rawScore = scoreField != null ? scoreField.GetValue(native) : null;
                if (rawScore is int) game.score = (int)rawScore;
                game.phase = NpcWinchesterPhase.Reward;
                game.silent = NpcWinchesterBool(game.machine, "SilentEnd");
                game.shouldSpawnChest = NpcWinchesterBool(game.machine, "ShouldSpawnChest");
                object rawWait = native.Current is WaitForSeconds && NpcWinchesterRewardWait != null
                    ? NpcWinchesterRewardWait.GetValue(native.Current) : null;
                game.rewardRemaining = rawWait is float ? (float)rawWait : 0f;
                PersistClientRecovery();
                if (native.Current is WaitForSeconds)
                {
                    while (game.rewardRemaining > 0f)
                    {
                        yield return null;
                        if (!ClientRecoveryBlocked)
                            game.rewardRemaining = Mathf.Max(0f, game.rewardRemaining - Time.deltaTime);
                    }
                }
                else yield return native.Current;
            }
            game.nativeReward = null;
            game.phase = NpcWinchesterPhase.Finished;
            game.rewardStep = -1;
            game.shouldSpawnChest = NpcWinchesterBool(game.machine, "ShouldSpawnChest");
            PersistClientRecovery();
        }

        private List<NpcWinchesterGame> CaptureNpcWinchesterGames(PlayerController player)
        {
            List<NpcWinchesterGame> saved = new List<NpcWinchesterGame>();
            FloorScenes scenes = RecoveryScenes.Current();
            foreach (NpcWinchesterGame game in npcWinchesterGames)
            {
                if (game.controller == null || !scenes.Contains(game.controller.gameObject))
                    continue;
                List<ArtfulDodgerTargetController> targets = NpcWinchesterTargets(game.controller);
                bool playing = game.phase == NpcWinchesterPhase.Playing || game.phase == NpcWinchesterPhase.Waiting;
                if (playing)
                {
                    game.targetMask = NpcWinchesterTargetMask(targets);
                    game.hits = NpcWinchesterBitCount(game.targetMask);
                }
                PostShootProjectileModifier modifier =
                    game.gun == null ? null : game.gun.GetComponent<PostShootProjectileModifier>();
                NpcWinchesterGame copy = new NpcWinchesterGame {
                    source = game.source, phase = game.phase,
                    gunIndex = game.gun == null ? -1 : player.inventory.AllGuns.IndexOf(game.gun),
                    ammo = game.gun == null || !player.inventory.AllGuns.Contains(game.gun) ? -1 : game.gun.CurrentAmmo,
                    bounces = modifier == null ? game.bounces : modifier.NumberBouncesToSet,
                    shots = game.shots, hits = game.hits,
                    score = game.score, targetMask = game.targetMask,
                    mode = game.phase == NpcWinchesterPhase.Playing || game.phase == NpcWinchesterPhase.Waiting
                        ? "modeGame" : NpcWinchesterString(game.machine, "currentMode"),
                    silent = NpcWinchesterBool(game.machine, "SilentEnd"),
                    shouldSpawnChest = NpcWinchesterBool(game.machine, "ShouldSpawnChest"),
                    rewardStep = game.phase == NpcWinchesterPhase.Reward ? game.rewardStep : -1,
                    rewardRemaining = game.phase == NpcWinchesterPhase.Reward ? game.rewardRemaining : 0f,
                    waitingRemaining = game.waitingRemaining,
                    shotsInFlight = CaptureNpcWinchesterShots(game),
                    victoryText = game.machine.FsmVariables.GetFsmString("VictoryTextKey").Value ?? "",
                    victoryText2 = game.machine.FsmVariables.GetFsmString("VictoryTextKey2").Value ?? "",
                    victoryAnim = game.machine.FsmVariables.GetFsmString("VictoryAnim").Value ?? "",
                    rewardChest = CaptureNpcWinchesterChest(game.rewardChest) };
                saved.Add(copy);
            }
            return saved;
        }

        private static bool NpcWinchesterBool(PlayMakerFSM machine, string name)
        {
            FsmBool value = machine == null ? null : machine.FsmVariables.FindFsmBool(name);
            return value != null && value.Value;
        }

        private static string NpcWinchesterString(PlayMakerFSM machine, string name)
        {
            FsmString value = machine == null ? null : machine.FsmVariables.FindFsmString(name);
            return value == null || string.IsNullOrEmpty(value.Value) ? "modeBegin" : value.Value;
        }

        private static int NpcWinchesterTargetMask(List<ArtfulDodgerTargetController> targets)
        {
            int mask = 0;
            for (int index = 0; index < targets.Count && index < 4; index++)
                if (targets[index].IsBroken) mask |= 1 << index;
            return mask;
        }

        private static void WriteNpcWinchesterGames(BinaryWriter writer, List<NpcWinchesterGame> games, RecoveryPickupRefs refs = null)
        {
            writer.Write(0x574e4332);
            writer.Write(games.Count);
            foreach (NpcWinchesterGame game in games)
            {
                writer.Write(game.source); writer.Write((byte)game.phase); writer.Write(game.gunIndex);
                writer.Write(game.ammo); writer.Write(game.bounces); writer.Write(game.shots);
                writer.Write(game.hits); writer.Write(game.score); writer.Write(game.targetMask);
                writer.Write(game.rewardStep); writer.Write(game.rewardRemaining);
                writer.Write(game.mode);
                writer.Write(game.silent); writer.Write(game.shouldSpawnChest);
                writer.Write(game.victoryText); writer.Write(game.victoryText2); writer.Write(game.victoryAnim);
                WriteNpcWinchesterChest(writer, game.rewardChest, refs);
                writer.Write(game.waitingRemaining);
                WriteNpcWinchesterShots(writer, game.shotsInFlight);
            }
        }

        private static List<NpcWinchesterGame> ReadNpcWinchesterGames(BinaryReader reader,
            RecoveryInventory inventory, RecoveryPickupRefs refs = null)
        {
            List<NpcWinchesterGame> games = new List<NpcWinchesterGame>();
            if ((refs == null || !refs.Stamped) && reader.BaseStream.Position == reader.BaseStream.Length) return games;
            RequireRecovery(reader.ReadInt32() == 0x574e4332, "Invalid Winchester journal section.");
            int count = reader.ReadInt32();
            RequireRecovery(count >= 0 && count <= reader.BaseStream.Length - reader.BaseStream.Position,
                "Invalid Winchester game count.");
            HashSet<int> sources = new HashSet<int>();
            for (int index = 0; index < count; index++)
            {
                NpcWinchesterGame game = new NpcWinchesterGame {
                    source = reader.ReadInt32(), phase = (NpcWinchesterPhase)reader.ReadByte(),
                    gunIndex = reader.ReadInt32(), ammo = reader.ReadInt32(), bounces = reader.ReadInt32(),
                    shots = reader.ReadInt32(), hits = reader.ReadInt32(), score = reader.ReadInt32(),
                    targetMask = reader.ReadInt32(), rewardStep = reader.ReadInt32(),
                    rewardRemaining = reader.ReadSingle() };
                game.mode = reader.ReadString();
                byte silent = reader.ReadByte(), shouldSpawnChest = reader.ReadByte();
                game.victoryText = reader.ReadString(); game.victoryText2 = reader.ReadString();
                game.victoryAnim = reader.ReadString();
                game.rewardChest = ReadNpcWinchesterChest(reader, refs);
                game.waitingRemaining = reader.ReadSingle();
                game.shotsInFlight = ReadNpcWinchesterShots(reader);
                RequireRecovery(sources.Add(game.source)
                    && game.phase >= NpcWinchesterPhase.Paid && game.phase <= NpcWinchesterPhase.Finished
                    && game.gunIndex >= -1 && game.gunIndex < inventory.guns.Count
                    && game.ammo >= -1 && game.ammo <= 251
                    && game.bounces >= 0 && game.bounces <= 10 && game.shots >= 0 && game.shots <= 251
                    && game.hits >= 0 && game.hits <= 4 && game.score >= 0 && game.score <= 4
                    && game.targetMask >= 0 && game.targetMask < 16
                    && game.rewardStep >= -1 && game.rewardStep <= 3
                    && IsFinite(game.rewardRemaining) && game.rewardRemaining >= 0f && game.rewardRemaining <= 1f
                    && IsFinite(game.waitingRemaining) && game.waitingRemaining >= 0f && game.waitingRemaining <= 5f
                    && (game.mode == "modeBegin" || game.mode == "modeGame" || game.mode == "modeComplete")
                    && silent <= 1 && shouldSpawnChest <= 1
                    && game.victoryText.Length <= 128 && game.victoryText2.Length <= 128
                    && game.victoryAnim.Length <= 32,
                    "Invalid Winchester game record.");
                RequireRecovery(game.hits == NpcWinchesterBitCount(game.targetMask),
                    "Winchester hit count does not match the target mask.");
                game.silent = silent != 0; game.shouldSpawnChest = shouldSpawnChest != 0;
                if (game.gunIndex >= 0)
                    RequireRecovery(inventory.guns[game.gunIndex].state.pickupId == 251,
                        "Invalid Winchester gun binding.");
                games.Add(game);
            }
            return games;
        }

        private static int NpcWinchesterBitCount(int value)
        {
            int count = 0;
            for (int index = 0; index < 4; index++) if ((value & (1 << index)) != 0) count++;
            return count;
        }

        private bool NpcWinchesterRecoveryReady(ClientRecoveryJournal journal)
        {
            if (journal.npcWinchesterGames.Count == 0 || journal.floor != myFloor) return true;
            foreach (NpcWinchesterGame game in journal.npcWinchesterGames)
            {
                PlayMakerFSM machine = FindNpcWinchesterMachine(game.source);
                ArtfulDodgerRoomController controller = FindNpcWinchesterController(game.source);
                if (machine == null || controller == null
                    || ((List<ArtfulDodgerTargetController>)NpcWinchesterRoomTargets.GetValue(controller)).Count != 4)
                    return false;
            }
            return true;
        }

        private void RestoreNpcWinchesterGames(ClientJournalRestore restore)
        {
            if (restore.snapshot.floor != restore.floor) return;
            foreach (NpcWinchesterGame saved in restore.snapshot.npcWinchesterGames)
            {
                NpcWinchesterGame previous = FindNpcWinchesterGame(saved.source);
                if (previous != null)
                {
                    if (previous.resumed != null) StopCoroutine(previous.resumed);
                    if (previous.controller != null && previous.observedReward != null)
                        previous.controller.StopCoroutine(previous.observedReward);
                    if (previous.waitingOwner != null && previous.observedWaiting != null)
                        previous.waitingOwner.StopCoroutine(previous.observedWaiting);
                }
                NpcWinchesterGame game = new NpcWinchesterGame {
                    source = saved.source, phase = saved.phase, gunIndex = saved.gunIndex,
                    ammo = saved.ammo, bounces = saved.bounces, shots = saved.shots,
                    hits = saved.hits, score = saved.score, targetMask = saved.targetMask,
                    rewardStep = saved.rewardStep, rewardRemaining = saved.rewardRemaining,
                    waitingRemaining = saved.waitingRemaining, shotsInFlight = saved.shotsInFlight,
                    silent = saved.silent, shouldSpawnChest = saved.shouldSpawnChest, mode = saved.mode,
                    victoryText = saved.victoryText, victoryText2 = saved.victoryText2,
                    victoryAnim = saved.victoryAnim,
                    machine = FindNpcWinchesterMachine(saved.source),
                    controller = FindNpcWinchesterController(saved.source) };
                RequireRecovery(game.machine != null && game.controller != null,
                    "Winchester room is unavailable.");
                List<ArtfulDodgerTargetController> targets = NpcWinchesterTargets(game.controller);
                RequireRecovery(targets.Count == 4, "Winchester room targets are unavailable.");
                game.gun = game.gunIndex < 0 ? null : restore.player.inventory.AllGuns[game.gunIndex];
                if (game.gun != null)
                {
                    RequireRecovery(game.gun.PickupObjectId == 251
                        && game.gun.GetComponent<ArtfulDodgerGunController>() != null,
                        "Winchester gun is unavailable.");
                    game.gun.CurrentAmmo = game.ammo;
                    game.gun.DoubleWideLaserSight = true;
                    PostShootProjectileModifier modifier =
                        game.gun.GetComponent<PostShootProjectileModifier>();
                    if (modifier == null) modifier = game.gun.gameObject.AddComponent<PostShootProjectileModifier>();
                    modifier.NumberBouncesToSet = game.bounces;
                    ArtfulDodgerGunController gunController = game.gun.GetComponent<ArtfulDodgerGunController>();
                    AccessTools.Field(typeof(ArtfulDodgerGunController), "m_startRoom").SetValue(
                        gunController, game.controller.GetAbsoluteParentRoom());
                }
                RestoreNpcWinchesterTargets(targets, game.targetMask, game.phase);
                foreach (ArtfulDodgerCameraManipulator camera in
                    (List<ArtfulDodgerCameraManipulator>)NpcWinchesterRoomCameras.GetValue(game.controller))
                    camera.Active = game.phase != NpcWinchesterPhase.Paid;
                NpcWinchesterRoomActive.SetValue(game.controller, game.phase != NpcWinchesterPhase.Paid);
                NpcWinchesterRoomReward.SetValue(game.controller,
                    game.phase == NpcWinchesterPhase.Reward && game.rewardStep > 0
                    || game.phase == NpcWinchesterPhase.Finished);
                NpcWinchesterRoomFsm.SetValue(game.controller, game.machine.Fsm);
                game.controller.gamePlayingPlayer = restore.player;
                npcWinchesterGames.RemoveAll(existing => existing.source == game.source);
                npcWinchesterGames.Add(game);
                RestoreNpcWinchesterShots(game, previous, restore);
                NpcWinchesterChest previousChest = previous == null ? null : previous.rewardChest;
                game.rewardChest = RestoreNpcWinchesterChest(previousChest != null
                    && previousChest.dungeon == GameManager.Instance.Dungeon.gameObject ? previousChest : saved.rewardChest,
                    game.controller.GetAbsoluteParentRoom(), restore);
                game.recovered = true;
                game.resumed = StartCoroutine(ResumeNpcWinchesterGame(game));
            }
        }

        private static void RestoreNpcWinchesterTargets(List<ArtfulDodgerTargetController> targets, int mask,
            NpcWinchesterPhase phase)
        {
            for (int index = 0; index < targets.Count && index < 4; index++)
            {
                ArtfulDodgerTargetController target = targets[index];
                bool broken = phase == NpcWinchesterPhase.Finished || (mask & (1 << index)) != 0;
                bool active = phase != NpcWinchesterPhase.Paid && !broken;
                target.IsBroken = broken;
                target.specRigidbody.enabled = active;
                if (active && PhysicsEngine.Instance != null)
                    PhysicsEngine.Instance.RegisterOverlappingGhostCollisionExceptions(target.specRigidbody,
                        CollisionMask.LayerToMask(CollisionLayer.PlayerCollider));
                target.sprite.renderer.enabled = active;
                target.ShadowRenderer.enabled = active;
                target.Sparkles.SetActive(active);
                if (!active) SpriteOutlineManager.RemoveOutlineFromSprite(target.sprite);
                else SpriteOutlineManager.AddOutlineToSprite(target.sprite, Color.white);
                PathMover path = target.GetComponent<PathMover>();
                if (path != null) path.Paused = !active;
            }
        }

        private void InstallNpcWinchesterMachine(NpcWinchesterGame game)
        {
            if (ClientRecoveryBlocked || game.machineInstalled || game.machine == null || game.controller == null) return;
            if (!game.machine.Fsm.Initialized) game.machine.Fsm.Init(game.machine);
            game.machine.Fsm.RestartOnEnable = false;
            game.machine.Fsm.Variables.GetFsmString("currentMode").Value = game.mode;
            game.machine.Fsm.Variables.GetFsmBool("SilentEnd").Value = game.silent;
            game.machine.Fsm.Variables.GetFsmBool("ShouldSpawnChest").Value = game.shouldSpawnChest;
            game.machine.Fsm.Variables.GetFsmString("VictoryTextKey").Value = game.victoryText;
            game.machine.Fsm.Variables.GetFsmString("VictoryTextKey2").Value = game.victoryText2;
            game.machine.Fsm.Variables.GetFsmString("VictoryAnim").Value = game.victoryAnim;
            game.machineInstalled = true;
            if (!game.machine.Fsm.Started) game.machine.Fsm.Start();
            TalkDoerLite npc = game.machine.GetComponent<TalkDoerLite>();
            if (game.phase != NpcWinchesterPhase.Paid)
            {
                EndConversation.ForceEndConversation(npc);
                PathMover path = npc.GetComponent<PathMover>();
                path.Paused = true;
                npc.transform.position = path.GetPositionOfNode(path.Path.nodes.Count - 1).ToVector3ZUp();
                SetNpcVisibility.SetVisible(npc, game.mode != "modeComplete");
                npc.specRigidbody.Reinitialize();
                PhysicsEngine.Instance.RegisterOverlappingGhostCollisionExceptions(npc.specRigidbody,
                    CollisionMask.LayerToMask(CollisionLayer.PlayerCollider));
            }
            game.machine.Fsm.SuppressGlobalTransitions = game.phase != NpcWinchesterPhase.Paid
                && game.mode != "modeComplete";
            if (game.mode == "modeComplete")
            {
                FsmState outro = Array.Find(game.machine.Fsm.States, state => state.Name == "Outro");
                foreach (FsmStateAction action in outro.Actions)
                    if (action is Teleport) action.Enabled = false;
                game.machine.Fsm.SetState(outro.Name);
                game.machine.Fsm.SuppressGlobalTransitions = true;
                return;
            }
            game.machine.Fsm.SetState(game.phase == NpcWinchesterPhase.Paid ? "Idle" : "Game Ongoing");
            if (game.phase == NpcWinchesterPhase.Reward && game.rewardStep == 2 && !game.shouldSpawnChest
                || game.phase == NpcWinchesterPhase.Finished && game.mode != "modeComplete")
            {
                npc.TalkingPlayer = GameManager.Instance.PrimaryPlayer;
                game.machine.Fsm.SetState("Successfully Hit Target");
            }
        }

        private IEnumerator ResumeNpcWinchesterGame(NpcWinchesterGame game)
        {
            while (ClientRecoveryBlocked) yield return null;
            if (game.controller == null) yield break;
            InstallNpcWinchesterMachine(game);
            if (game.rewardChest != null && game.rewardChest.resumePresentation && game.rewardChest.chest != null)
            {
                game.rewardChest.resumePresentation = false;
                Chest chest = game.rewardChest.chest;
                chest.StartCoroutine((IEnumerator)AccessTools.Method(typeof(Chest), "PresentItem").Invoke(chest, null));
            }
            yield return ResumeNpcWinchesterShots(game);
            if (game.phase == NpcWinchesterPhase.Waiting && !game.controller.Completed)
            {
                while (game.lastProjectile != null && game.lastProjectile.gameObject != null
                    && game.waitingRemaining > 0f)
                {
                    if (!ClientRecoveryBlocked)
                        game.waitingRemaining = Mathf.Max(0f, game.waitingRemaining - BraveTime.DeltaTime);
                    yield return null;
                }
                while (ClientRecoveryBlocked) yield return null;
                if (!game.controller.Completed) game.controller.DoHandleReward();
            }
            else if (game.phase == NpcWinchesterPhase.Reward)
                yield return ResumeNpcWinchesterReward(game);
        }

        private IEnumerator ResumeNpcWinchesterReward(NpcWinchesterGame game)
        {
            while (ClientRecoveryBlocked) yield return null;
            if (game.phase != NpcWinchesterPhase.Reward) yield break;
            while (game.rewardRemaining > 0f)
            {
                yield return null;
                if (!ClientRecoveryBlocked)
                    game.rewardRemaining = Mathf.Max(0f, game.rewardRemaining - Time.deltaTime);
            }
            game.resumeReward = true;
            yield return game.controller.HandleReward();
        }

        private void TickNpcWinchesterGames()
        {
            if (!sessionStarted || ClientRecoveryBlocked) return;
            foreach (NpcWinchesterGame game in npcWinchesterGames)
            {
                if (!game.recovered || game.controller == null) continue;
                if (game.phase == NpcWinchesterPhase.Playing && !game.controller.Completed
                    && NpcWinchesterTargetMask(NpcWinchesterTargets(game.controller)) == 15)
                    game.controller.StartCoroutine(game.controller.HandleReward());
            }
        }

        private void CleanupNpcWinchesterRestore(ClientJournalRestore restore)
        {
            foreach (NpcWinchesterGame saved in restore.snapshot.npcWinchesterGames)
            {
                NpcWinchesterGame game = FindNpcWinchesterGame(saved.source);
                if (game == null) continue;
                if (game.resumed != null) StopCoroutine(game.resumed);
                if (game.controller != null && game.observedReward != null)
                    game.controller.StopCoroutine(game.observedReward);
                if (game.waitingOwner != null && game.observedWaiting != null)
                    game.waitingOwner.StopCoroutine(game.observedWaiting);
                npcWinchesterGames.Remove(game);
            }
        }

        private void ResetNpcWinchesterGames()
        {
            foreach (NpcWinchesterGame game in npcWinchesterGames)
            {
                if (game.resumed != null) StopCoroutine(game.resumed);
                if (game.controller != null && game.observedReward != null)
                    game.controller.StopCoroutine(game.observedReward);
                if (game.waitingOwner != null && game.observedWaiting != null)
                    game.waitingOwner.StopCoroutine(game.observedWaiting);
            }
            npcWinchesterGames.Clear();
        }
    }
}
