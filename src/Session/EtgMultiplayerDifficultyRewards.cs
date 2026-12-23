using System;
using EtgMultiplayer;
#if !ETGM_DIFFICULTY_OFFLINE_TEST
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;
using EtgMultiplayerMod;
#endif

namespace EtgMultiplayerMod
{
    public static class DifficultyRewardsPolicy
    {
        public static int GetRescueDurationMs(int playerCount, RunDifficultyRules rules)
        {
            return Math.Max(1000, playerCount <= 2 ? (int)rules.DuoRescueMs : (int)rules.TeamRescueMs);
        }

        public static float GetRescueDurationSeconds(int playerCount, RunDifficultyRules rules)
        {
            return GetRescueDurationMs(playerCount, rules) / 1000f;
        }

        public static void GetRescueRecoveryVitals(RunDifficultyRules rules, bool isRobot,
            out float targetHealth, out float targetArmor)
        {
            targetHealth = isRobot ? 0f : Math.Max(0.5f, rules.RescueHalfHearts * 0.5f);
            targetArmor = isRobot ? Math.Max(1f, (float)rules.RescueArmor) : 0f;
        }

        public static bool TryGetBossReviveVitals(RunDifficultyRules rules, bool isRobot, bool isMidRunWait,
            out float targetHealth, out float targetArmor)
        {
            targetHealth = targetArmor = 0f;
            byte amount = isRobot ? rules.BossReviveArmor : rules.BossReviveHalfHearts;
            if (isMidRunWait || amount == RunDifficultyRules.BossReviveVanillaSentinel) return false;
            if (isRobot) targetArmor = amount;
            else targetHealth = amount * 0.5f;
            return true;
        }

        public static int ScaleFloorShellBudget(int rawBudget, RunDifficultyRules rules)
        {
            if (rawBudget <= 0) return rawBudget;
            int effectiveBps = 10000 + 1000 * rules.EvaluateRewardTier();
            return (int)((rawBudget * (long)effectiveBps + 5000L) / 10000L);
        }

        public static int ComputeBossMetaCurrencyReward(int vanillaPositiveAmount, bool isMainBossFinalKill,
            bool isExemptMode, RunDifficultyRules rules)
        {
            if (vanillaPositiveAmount <= 0 || !isMainBossFinalKill || isExemptMode) return vanillaPositiveAmount;
            byte tier = rules.EvaluateRewardTier();
            return tier == 2 ? vanillaPositiveAmount * 2 : tier == 1 ? vanillaPositiveAmount + 1 : vanillaPositiveAmount;
        }

        public static string BuildBossRewardDedupKey(int epoch, int generation, string encounterRoomKey)
        {
            return epoch + ":" + generation + ":" + (encounterRoomKey ?? string.Empty);
        }
    }
}

#if !ETGM_DIFFICULTY_OFFLINE_TEST
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly HashSet<string> bossMetaRewardDedup = new HashSet<string>();

        internal void ResetBossMetaRewardDedup()
        {
            bossMetaRewardDedup.Clear();
        }

        internal void RegisterDifficultyRewardsPatches(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(Dungeon), "AssignCurrencyDrops", Type.EmptyTypes),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DifficultyShellBudgetTranspiler"));
            h.Patch(AccessTools.Method(typeof(AIActor), "HandleLootPinata", new Type[] { typeof(int) }),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DifficultyBossMetaTranspiler"));
        }

        public static IEnumerable<CodeInstruction> DifficultyShellBudgetTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> code = new List<CodeInstruction>(instructions);
            MethodInfo ceil = AccessTools.Method(typeof(Mathf), "CeilToInt", new Type[] { typeof(float) });
            int rounded = 0;
            for (int i = 0; i + 2 < code.Count; i++)
            {
                if (!object.Equals(code[i].operand, ceil) || ++rounded != 2) continue;
                // The second CeilToInt stores the Sherpa override. Both paths join at i+2.
                CodeInstruction store = code[i + 1];
                OpCode op = store.opcode;
                OpCode load;
                if (op == OpCodes.Stloc_0) load = OpCodes.Ldloc_0;
                else if (op == OpCodes.Stloc_1) load = OpCodes.Ldloc_1;
                else if (op == OpCodes.Stloc_2) load = OpCodes.Ldloc_2;
                else if (op == OpCodes.Stloc_3) load = OpCodes.Ldloc_3;
                else if (op == OpCodes.Stloc_S) load = OpCodes.Ldloc_S;
                else if (op == OpCodes.Stloc) load = OpCodes.Ldloc;
                else break;
                CodeInstruction read = new CodeInstruction(load, store.operand);
                read.labels.AddRange(code[i + 2].labels);
                code[i + 2].labels.Clear();
                code.InsertRange(i + 2, new CodeInstruction[] {
                    read, new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "ScaleHostShellBudget")),
                    new CodeInstruction(op, store.operand)
                });
                return code;
            }
            throw new InvalidOperationException("AssignCurrencyDrops: missing Sherpa budget store");
        }

        private static int ScaleHostShellBudget(int budget)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.hosting || plugin.IsClient) return budget;
            return DifficultyRewardsPolicy.ScaleFloorShellBudget(budget, plugin.GetActiveFloorDifficultyRules());
        }

        public static IEnumerable<CodeInstruction> DifficultyBossMetaTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> code = new List<CodeInstruction>(instructions);
            MethodInfo spawn = AccessTools.Method(typeof(LootEngine), "SpawnCurrency",
                new Type[] { typeof(Vector2), typeof(int), typeof(bool), typeof(Vector2?), typeof(float?), typeof(float), typeof(float) });
            int call = code.FindIndex(delegate(CodeInstruction c) { return object.Equals(c.operand, spawn); });
            // SpawnCurrency(center, amount, true, direction?, angle?, force, height).
            // Only adjust the stack's amount, after the native no-hit bonus and zero checks.
            for (int i = call - 1; i >= 0; i--)
            {
                if (code[i].opcode == OpCodes.Ldc_I4_0) break;
                if (code[i].opcode != OpCodes.Ldc_I4_1) continue;
                code.Insert(i, new CodeInstruction(OpCodes.Ldarg_0));
                code.Insert(i + 1, new CodeInstruction(OpCodes.Call,
                    AccessTools.Method(typeof(EtgMultiplayerPlugin), "AdjustBossMetaReward")));
                return code;
            }
            throw new InvalidOperationException("HandleLootPinata: missing meta currency call");
        }

        private static int AdjustBossMetaReward(int amount, AIActor actor)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.hosting || plugin.IsClient || amount <= 0) return amount;
            RoomHandler room = actor.ParentRoom;
            GameManager gm = GameManager.Instance;
            Dungeon dungeon = gm.Dungeon;
            bool finalBoss = actor.healthHaver.IsBoss && !actor.healthHaver.IsSubboss && room != null && !room.HasOtherBoss(actor);
            bool exempt = gm.InTutorial || dungeon.SetTutorialFlag || dungeon.IsGlitchDungeon || dungeon.IsEndTimes
                || gm.CurrentLevelOverrideState != GameManager.LevelOverrideState.NONE
                || GameManager.IsGunslingerPast || GameManager.IsCoopPast || plugin.CoopPastDuelActive()
                || gm.CurrentGameMode == GameManager.GameMode.SHORTCUT || gm.CurrentGameMode == GameManager.GameMode.BOSSRUSH
                || gm.CurrentGameMode == GameManager.GameMode.SUPERBOSSRUSH
                || dungeon.tileIndices.tilesetId == GlobalDungeonData.ValidTilesets.HELLGEON
                || dungeon.tileIndices.tilesetId == GlobalDungeonData.ValidTilesets.RATGEON;
            int reward = DifficultyRewardsPolicy.ComputeBossMetaCurrencyReward(amount, finalBoss, exempt,
                plugin.GetActiveFloorDifficultyRules());
            if (reward == amount) return amount;
            string roomKey = NetworkRoomKey(room.area.basePosition).ToString(System.Globalization.CultureInfo.InvariantCulture);
            string key = DifficultyRewardsPolicy.BuildBossRewardDedupKey(unchecked((int)plugin.sessionEpoch),
                plugin.hostFloorCounter, roomKey);
            return plugin.ConsumeBossMetaReward(key) ? reward : amount;
        }

        // Host checkpoints restore a floor under a fresh epoch but keep the checkpoint id.
        // Store only that floor's room keys alongside the checkpoint, never inside DIF1.
        private const byte RecoveryKindBossRewards = 5;

        private bool ConsumeBossMetaReward(string key)
        {
            if (bossMetaRewardDedup.Contains(key)) return false;
            HostCheckpoint checkpoint = availableHostCheckpoint;
            if (checkpoint == null || checkpoint.epoch != sessionEpoch || checkpoint.floor.generation != hostFloorCounter)
                return bossMetaRewardDedup.Add(key);

            string prefix = DifficultyRewardsPolicy.BuildBossRewardDedupKey(unchecked((int)sessionEpoch),
                hostFloorCounter, string.Empty);
            string id = checkpoint.id.ToString("N");
            string path = hostCheckpointPath + ".boss-rewards";
            try
            {
                byte[] payload = ReadRecoveryFile(path, RecoveryKindBossRewards);
                if (payload != null)
                {
                    string[] parts = System.Text.Encoding.ASCII.GetString(payload).Split('|');
                    if (parts[0] == id)
                        for (int i = 1; i < parts.Length; i++) bossMetaRewardDedup.Add(prefix + parts[i]);
                }
                if (!bossMetaRewardDedup.Add(key)) return false;
                System.Text.StringBuilder ledger = new System.Text.StringBuilder(id);
                foreach (string redeemed in bossMetaRewardDedup)
                    if (redeemed.StartsWith(prefix, StringComparison.Ordinal))
                        ledger.Append('|').Append(redeemed.Substring(prefix.Length));
                WriteRecoveryFile(path, RecoveryKindBossRewards, System.Text.Encoding.ASCII.GetBytes(ledger.ToString()));
            }
            catch (Exception error)
            {
                // A failed disk write must not abort native loot generation.
                bossMetaRewardDedup.Add(key);
                SetHostCheckpointError("Boss reward ledger: " + error.Message);
            }
            return true;
        }
    }
}
#endif
