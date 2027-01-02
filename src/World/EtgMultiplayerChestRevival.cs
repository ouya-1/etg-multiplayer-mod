using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo NativeCoopChestMode = AccessTools.Field(typeof(Chest), "m_IsCoopMode");
        private static readonly MethodInfo NativeChestResurrection = AccessTools.Method(typeof(PlayerController), "ResurrectFromChest");
        private static readonly MethodInfo NativeChestTransform = AccessTools.Method(typeof(Chest), "HandleCoopChestTransform");
        private sealed class CoopChestTransform
        {
            public bool coop;
            public IEnumerator routine;
            public MonoBehaviour owner;
        }
        private readonly Dictionary<Chest, CoopChestTransform> coopChestTransforms = new Dictionary<Chest, CoopChestTransform>();
        private sealed class CoopChestRevivalContextCore
        {
            private PlayerController chestRevivingPlayer;
            private IEnumerator chestRevival;
            private bool coopChestMode;

            internal PlayerController Player { get { return chestRevivingPlayer; } }
            internal IEnumerator Routine { get { return chestRevival; } }
            internal bool CoopMode { get { return coopChestMode; } }

            internal void BindAndCreateRoutine(EtgMultiplayerPlugin owner, PlayerController player, Vector2 position, bool delay)
            {
                chestRevivingPlayer = player;
                chestRevival = owner.RunChestRevival(chestRevivingPlayer, position, delay);
            }

            internal void DetachRoutine() { chestRevival = null; }
            internal void UnbindPlayer() { chestRevivingPlayer = null; }

            internal bool ChangeMode(bool enabled)
            {
                if (coopChestMode == enabled) return false;
                coopChestMode = enabled;
                return true;
            }
        }

        private readonly CoopChestRevivalContextCore chestRevivalContext = new CoopChestRevivalContextCore();
        private PlayerController chestRevivingPlayer { get { return chestRevivalContext.Player; } }
        private IEnumerator chestRevival { get { return chestRevivalContext.Routine; } }
        private bool coopChestMode { get { return chestRevivalContext.CoopMode; } }
        private bool replayingCoopChestBreak;
        private IEnumerator chestNativeRevival;

        private int FindChestRevivalTarget(Vector2 origin)
        {
            // Revival chests are disabled: teammates revive via hold-to-revive, boss kills, or floor transitions,
            // so normal chests always drop guns/items instead of being converted into pink co-op revival chests.
            return -1;
        }

        private void UpdateCoopChestMode()
        {
            if (IsClient) return;
            if (!coopChestMode) return;
            SetCoopChestMode(false);
            coopLifeReplication.RequestBroadcast();
        }

        private void SetCoopChestMode(bool enabled)
        {
            if (!chestRevivalContext.ChangeMode(enabled)) return;
            Chest.ToggleCoopChests(enabled);
        }

        public static bool CoopChestTogglePrefix(bool __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            return __0 == plugin.coopChestMode;
        }

        public static void CoopChestBrokenPrefix(Chest __instance)
        {
            if (IsNpcPersonalReward(__instance)) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient) return;
            plugin.UpdateCoopChestMode();
            if (__instance.pickedUp) return;
            int id = EnvironmentId(EnvironmentMajor, __instance.majorBreakable);
            EnvironmentState state;
            if (!plugin.environmentState.environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentMajor, position = __instance.transform.position };
                plugin.environmentState.environmentStates[id] = state;
            }
            state.chestRevival = plugin.coopChestMode;
        }

        public static void CoopChestInitializePrefix(Chest __instance)
        {
            if (IsNpcPersonalReward(__instance)) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return;
            plugin.FreezeEnvironmentId(EnvironmentChest, __instance);
            plugin.FreezeEnvironmentId(EnvironmentMajor, __instance.majorBreakable);
            NativeCoopChestMode.SetValue(null, plugin.coopChestMode);
        }

        public static void CoopChestPlacementPostfix(Chest __instance)
        {
            if (IsNpcPersonalReward(__instance)) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return;
            if (!plugin.IsClient && genDiagOpen && plugin.generationAssemblyOpen && !__instance.IsMirrorChest)
            {
                genDiagSeen[GeneratedChestKey(__instance)] = (byte)__instance.ChestIdentifier + ","
                    + ChestInitializationFlags(__instance) + "," + (HasVisibleLockAnimator(__instance) ? "1" : "0");
            }
            if (!plugin.coopChestMode) return;
            AccessTools.Method(typeof(Chest), "BecomeCoopChest").Invoke(__instance, null);
        }

        public static bool CoopChestTransformPrefix(Chest __instance, MethodBase __originalMethod)
        {
            if (IsNpcPersonalReward(__instance)) return false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            plugin.FreezeEnvironmentId(EnvironmentChest, __instance);
            plugin.FreezeEnvironmentId(EnvironmentMajor, __instance.majorBreakable);
            plugin.ChangeCoopChest(__instance, __originalMethod.Name == "BecomeCoopChest");
            return false;
        }

        private CoopChestTransform ChangeCoopChest(Chest chest, bool coop)
        {
            CoopChestTransform transform;
            bool applied = (string)AccessTools.Field(typeof(Chest), "overrideOpenAnimName").GetValue(chest) == "coop_chest_open";
            if (!coopChestTransforms.TryGetValue(chest, out transform))
            {
                transform = new CoopChestTransform { coop = applied, owner = GameManager.Instance.Dungeon };
                coopChestTransforms[chest] = transform;
            }
            if (transform.coop == coop) return transform;
            if (transform.routine != null)
            {
                transform.owner.StopCoroutine(transform.routine);
                ((IDisposable)transform.routine).Dispose();
            }
            transform.coop = coop;
            if (applied == coop) return transform;
            IEnumerator native = (IEnumerator)NativeChestTransform.Invoke(chest, new object[] { !coop });
            transform.routine = RunCoopChestTransform(chest, transform, native);
            transform.owner = GameManager.Instance.Dungeon;
            transform.owner.StartCoroutine(transform.routine);
            return transform;
        }

        private IEnumerator RunCoopChestTransform(Chest chest, CoopChestTransform transform, IEnumerator native)
        {
            try
            {
                while (native.MoveNext()) yield return native.Current;
                RestoreTruthChestUnseal(chest);
            }
            finally
            {
                transform.routine = null;
                IDisposable disposable = native as IDisposable;
                if (disposable != null) disposable.Dispose();
            }
        }

        public static IEnumerable<CodeInstruction> CoopChestTranspiler(IEnumerable<CodeInstruction> instructions,
            MethodBase __originalMethod)
        {
            if (__originalMethod.Name == "OnBroken")
            {
                List<CodeInstruction> code = new List<CodeInstruction>();
                foreach (CodeInstruction instruction in instructions) code.Add(new CodeInstruction(instruction));
                MethodInfo give = AccessTools.Method(typeof(Chest), "GiveCoopPartnerBack", new Type[] { typeof(bool) });
                MethodInfo start = AccessTools.Method(typeof(MonoBehaviour), "StartCoroutine", new Type[] { typeof(IEnumerator) });
                MethodInfo typeFromHandle = AccessTools.Method(typeof(Type), "GetTypeFromHandle");
                MethodInfo flag = AccessTools.Method(typeof(PassiveItem), "IsFlagSetAtAll", new Type[] { typeof(Type) });
                int giveIndex = code.FindIndex(delegate(CodeInstruction instruction) { return instruction.Calls(give); });
                if (giveIndex < 0 || giveIndex + 6 >= code.Count
                    || giveIndex != code.FindLastIndex(delegate(CodeInstruction instruction) { return instruction.Calls(give); })
                    || !code[giveIndex + 1].Calls(start) || code[giveIndex + 2].opcode != OpCodes.Pop
                    || (code[giveIndex + 3].opcode != OpCodes.Br && code[giveIndex + 3].opcode != OpCodes.Br_S)
                    || !(code[giveIndex + 3].operand is Label)
                    || code[giveIndex + 4].opcode != OpCodes.Ldtoken
                    || !Equals(code[giveIndex + 4].operand, typeof(ChestBrokenImprovementItem))
                    || !code[giveIndex + 5].Calls(typeFromHandle) || !code[giveIndex + 6].Calls(flag))
                    throw new InvalidOperationException("Chest.OnBroken reward branch not found");
                int rewardStart = giveIndex + 4;
                Label callback = (Label)code[giveIndex + 3].operand;
                int callbackStart = code.FindIndex(delegate(CodeInstruction instruction) { return instruction.labels.Contains(callback); });
                MethodInfo allPlayers = AccessTools.PropertyGetter(typeof(GameManager), "AllPlayers");
                FieldInfo onChestBroken = AccessTools.Field(typeof(PlayerController), "OnChestBroken");
                if (callbackStart <= rewardStart || code[callbackStart].opcode != OpCodes.Ldc_I4_0
                    || code.FindIndex(callbackStart, delegate(CodeInstruction instruction) { return instruction.Calls(allPlayers); }) < 0
                    || code.FindIndex(callbackStart, delegate(CodeInstruction instruction) {
                        return instruction.opcode == OpCodes.Ldfld && Equals(instruction.operand, onChestBroken);
                    }) < 0)
                    throw new InvalidOperationException("Chest.OnBroken callback initialization not found");
                CodeInstruction load = new CodeInstruction(OpCodes.Ldarg_0);
                load.labels.AddRange(code[rewardStart].labels);
                code[rewardStart].labels.Clear();
                code.InsertRange(rewardStart, new CodeInstruction[] { load,
                    new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "ShouldSkipReplayedChestRewards")),
                    new CodeInstruction(OpCodes.Brtrue, callback) });
                instructions = code;
            }
            MethodInfo gameType = AccessTools.PropertyGetter(typeof(GameManager), "CurrentGameType");
            MethodInfo living = AccessTools.PropertyGetter(typeof(GameManager), "NumberOfLivingPlayers");
            MethodInfo other = AccessTools.Method(typeof(GameManager), "GetOtherPlayer");
            FieldInfo ghost = AccessTools.Field(typeof(PlayerController), "IsGhost");
            foreach (CodeInstruction original in CoopChestModeTranspiler(instructions, __originalMethod))
            {
                CodeInstruction instruction = new CodeInstruction(original);
                string replacement = null;
                if (instruction.Calls(gameType))
                    replacement = __originalMethod.Name == "Initialize" ? "CoopChestInitializationGameType" : "CoopChestGameType";
                else if (instruction.Calls(living)) replacement = "CoopChestLivingPlayers";
                else if (instruction.Calls(other)) replacement = "CoopChestGlitchPartner";
                else if (instruction.opcode == OpCodes.Ldfld && Equals(instruction.operand, ghost)) replacement = "CoopChestGlitchGhost";
                if (replacement != null)
                {
                    if (replacement == "CoopChestGameType")
                    {
                        CodeInstruction load = new CodeInstruction(OpCodes.Ldarg_0);
                        load.labels.AddRange(instruction.labels);
                        instruction.labels.Clear();
                        yield return load;
                    }
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), replacement);
                }
                yield return instruction;
            }
        }

        public static bool ShouldSkipReplayedChestRewards(Chest chest)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin != null && plugin.sessionStarted && plugin.IsClient && plugin.environmentState.replayingEnvironment
                && !plugin.replayingCoopChestBreak && !IsNpcPersonalReward(chest);
        }

        public static GameManager.GameType CoopChestInitializationGameType(GameManager game)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin != null && plugin.sessionStarted ? GameManager.GameType.COOP_2_PLAYER : game.CurrentGameType;
        }

        public static IEnumerable<CodeInstruction> CoopChestModeTranspiler(IEnumerable<CodeInstruction> instructions,
            MethodBase __originalMethod)
        {
            MethodInfo acquisition = AccessTools.Method(typeof(PlayerController), "TriggerItemAcquisition", Type.EmptyTypes);
            FieldInfo chestOwner = null;
            if (__originalMethod.DeclaringType != typeof(Chest))
                foreach (FieldInfo field in __originalMethod.DeclaringType.GetFields(
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
                    if (field.FieldType == typeof(Chest)) chestOwner = field;
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(acquisition))
                {
                    instruction.opcode = OpCodes.Ldarg_0;
                    instruction.operand = null;
                    yield return instruction;
                    if (chestOwner != null) yield return new CodeInstruction(OpCodes.Ldfld, chestOwner);
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "ChestItemAcquisition"));
                    continue;
                }
                yield return instruction;
                if (instruction.opcode != OpCodes.Ldsfld || !Equals(instruction.operand, NativeCoopChestMode)) continue;
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                if (chestOwner != null) yield return new CodeInstruction(OpCodes.Ldfld, chestOwner);
                yield return new CodeInstruction(OpCodes.Call,
                    AccessTools.Method(typeof(EtgMultiplayerPlugin), "CoopChestModeForChest"));
            }
        }

        public static bool CoopChestModeForChest(bool enabled, Chest chest)
        {
            return !IsNpcPersonalReward(chest) && enabled;
        }

        public static GameManager.GameType CoopChestGameType(GameManager game, Chest chest = null)
        {
            if (IsNpcPersonalReward(chest)) return game.CurrentGameType;
            EtgMultiplayerPlugin plugin = Instance;
            return plugin != null && plugin.sessionStarted
                ? (plugin.IsClient ? plugin.replayingCoopChestBreak : plugin.coopChestMode)
                    ? GameManager.GameType.COOP_2_PLAYER : GameManager.GameType.SINGLE_PLAYER
                : game.CurrentGameType;
        }

        public static int CoopChestLivingPlayers(GameManager game)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin != null && plugin.sessionStarted ? 1 : game.NumberOfLivingPlayers;
        }

        public static PlayerController CoopChestGlitchPartner(GameManager game, PlayerController player)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin != null && plugin.sessionStarted ? player : game.GetOtherPlayer(player);
        }

        public static bool CoopChestGlitchGhost(PlayerController player)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin != null && plugin.sessionStarted ? plugin.coopChestMode : player.IsGhost;
        }

        public static bool CoopChestGivePrefix(Chest __instance, bool __0, ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            __result = plugin.RunChestExchange(__instance, __0);
            return false;
        }

        private IEnumerator RunChestExchange(Chest chest, bool delay)
        {
            if (!IsClient)
            {
                Vector2 position = chest.sprite.WorldBottomCenter;
                int target = FindChestRevivalTarget(position);
                if (target >= 0)
                {
                    CoopLife life = GetCoopLife(target);
                    life.anchor = position;
                    CommitCoopRevival(target, life.deaths, -1, hostFloorCounter,
                        delay ? CoopRevivalKind.Chest : CoopRevivalKind.ChestImmediate);
                }
            }
            if (delay) yield return new WaitForSeconds(0.7f);
            AkSoundEngine.PostEvent("play_obj_chest_open_01", chest.gameObject);
            AkSoundEngine.PostEvent("stop_obj_fuse_loop_01", chest.gameObject);
        }

        public static IEnumerable<CodeInstruction> ChestResurrectionTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo start = AccessTools.Method(typeof(MonoBehaviour), "StartCoroutine", new Type[] { typeof(IEnumerator) });
            foreach (CodeInstruction original in instructions)
            {
                CodeInstruction instruction = new CodeInstruction(original);
                if (instruction.Calls(start))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "StartChestNativeRevival");
                }
                yield return instruction;
            }
        }

        public static Coroutine StartChestNativeRevival(MonoBehaviour owner, IEnumerator routine)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.chestRevivingPlayer != owner) return owner.StartCoroutine(routine);
            plugin.chestNativeRevival = routine;
            return null;
        }

        private IEnumerator RunChestRevival(PlayerController player, Vector2 position, bool delay)
        {
            try
            {
                if (delay) yield return new WaitForSeconds(0.7f);
                RecoverCoopPitFall(player);
                RestoreCoopStatusLayer(player);
                player.specRigidbody.enabled = true;
                player.gameObject.SetActive(true);
                player.sprite.renderer.enabled = true;
                NativeChestResurrection.Invoke(player, new object[] { position });
                while (chestNativeRevival.MoveNext()) yield return chestNativeRevival.Current;
                chestRevivalContext.DetachRoutine();
                RestoreCoopPlayer(false);
                BeginLocalRecovery();
                BeginRevivalTraversalTrace();
                LogBoth("Chest native revival completed for slot " + mySlot);
            }
            finally
            {
                IDisposable native = chestNativeRevival as IDisposable;
                if (native != null) native.Dispose();
                chestNativeRevival = null;
                chestRevivalContext.UnbindPlayer();
                chestRevivalContext.DetachRoutine();
                if (player != null)
                {
                    player.ClearInputOverride("revivepause");
                    player.IsCurrentlyCoopReviving = false;
                    player.CurrentInputState = PlayerInputState.AllInput;
                    FieldInfo queuedAnim = AccessTools.Field(typeof(PlayerController), "m_handlingQueuedAnimation");
                    if (queuedAnim != null) queuedAnim.SetValue(player, false);
                    player.ClearDeadFlags();
                    if (player.healthHaver != null) player.healthHaver.IsVulnerable = true;
                }
            }
        }

        private void ClearChestRevival()
        {
            IEnumerator routine = chestRevival;
            if (routine == null) return;
            try
            {
                StopCoroutine(routine);
                IDisposable disposable = routine as IDisposable;
                if (disposable != null) disposable.Dispose();
            }
            finally
            {
                chestRevivalContext.DetachRoutine();
                chestNativeRevival = null;
                chestRevivalContext.UnbindPlayer();
            }
        }
    }
}
