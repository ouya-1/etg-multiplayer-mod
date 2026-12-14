using System;
#if !ETGM_DIFFICULTY_OFFLINE_TEST
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
#endif

namespace EtgMultiplayer
{
    public static class DifficultyModesPolicy
    {
        public const byte ChallengeOff = 0;
        public const byte ChallengeStandard = 1;
        public const byte ChallengeDouble = 2;

        public static bool IsChallengeModeUnlocked(byte challengeMode, bool daisukeActiveInFoyer, bool daisukeChallengeComplete)
        {
            switch (challengeMode)
            {
                case ChallengeOff: return true;
                case ChallengeStandard: return daisukeActiveInFoyer;
                case ChallengeDouble: return daisukeActiveInFoyer && daisukeChallengeComplete;
                default: return false;
            }
        }

        public static int ComputeChallengeModeCost(byte requestedMode, byte alreadyPaidFoyerMode, int priorAttempts)
        {
            if (requestedMode == ChallengeOff || alreadyPaidFoyerMode == requestedMode) return 0;
            return priorAttempts < 30 ? (requestedMode == ChallengeDouble ? 12 : 6)
                                      : (requestedMode == ChallengeDouble ? 2 : 1);
        }

        public static bool CanLobbyOverrideAlreadyPaidChallenge(byte requestedMode, byte alreadyPaidFoyerMode)
        {
            return alreadyPaidFoyerMode == ChallengeOff || requestedMode == alreadyPaidFoyerMode;
        }

        public static bool IsConflictWithBossRush(byte requestedChallengeMode, bool foyerRushFrozen, bool isBossRush, bool isSuperBossRush)
        {
            return requestedChallengeMode != ChallengeOff && foyerRushFrozen && (isBossRush || isSuperBossRush);
        }

        public static bool ShouldSuppressCustomDifficultyExtras(bool turboActive, byte challengeMode)
        {
            return turboActive || challengeMode != ChallengeOff;
        }

        public static bool ShouldAcceptChallengeSnapshot(byte authoritativePersistentChallengeMode, byte incomingSnapshotChallengeMode)
        {
            return incomingSnapshotChallengeMode == authoritativePersistentChallengeMode ||
                (authoritativePersistentChallengeMode == ChallengeOff && incomingSnapshotChallengeMode == 3);
        }

        public static int ComputeRollbackRefund(int balanceBefore, int balanceAfter, int expectedCost)
        {
            return Math.Min(expectedCost, Math.Max(0, balanceBefore - balanceAfter));
        }
    }

#if !ETGM_DIFFICULTY_OFFLINE_TEST
    public partial class EtgMultiplayerPlugin
    {
        private readonly HashSet<ChallengeManager> challengeRootsWithoutAttempt = new HashSet<ChallengeManager>();
        private uint challengeTurboEpoch;
        private bool challengeTurboMirror;

        internal void RegisterDifficultyModesPatches(Harmony h)
        {
            MethodInfo moveNext = AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(ChallengeManager), "Start"));
            if (moveNext == null || moveNext.DeclaringType.Name != "<Start>c__Iterator0")
                throw new MissingMethodException("ChallengeManager/<Start>c__Iterator0.MoveNext");
            h.Patch(moveNext, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ChallengeAttemptTranspiler"));
            h.Patch(AccessTools.Method(typeof(MidGameSaveData), "InitializePlayerData"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ChallengeSaveTranspiler"));
            h.Patch(AccessTools.PropertyGetter(typeof(GameManager), "IsTurboMode"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ChallengeClientTurboPostfix"));
            h.Patch(AccessTools.Method(typeof(EtgMultiplayerPlugin), "LayoutRuleCard"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "LayoutLobbyChallengeChoices"));
        }

        private static void ChallengeClientTurboPostfix(ref bool __result)
        {
            EtgMultiplayerPlugin p = Instance;
            if (p == null || !p.IsClient || !p.sessionStarted) return;
            if (p.challengeTurboEpoch != 0 && p.challengeTurboEpoch == p.sessionEpoch)
                __result = p.challengeTurboMirror;
            else if (p.hasLockedFloorDifficulty)
                __result = p.activeFloorDifficultyRules.HasFlag(RunDifficultyRules.FlagTurbo);
        }

        internal void MarkChallengeRootSkipAttemptIncrement(ChallengeManager root)
        {
            challengeRootsWithoutAttempt.Add(root);
        }

        private static bool ConsumeChallengeRootMark(ChallengeManager root)
        {
            return Instance != null && Instance.challengeRootsWithoutAttempt.Remove(root);
        }

        // Start assigns m_instance to this root before setting the active flag.
        // Jump over RegisterStatChange and the unlock threshold only, not the remaining initialization.
        private static IEnumerable<CodeInstruction> ChallengeAttemptTranspiler(
            IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            List<CodeInstruction> code = new List<CodeInstruction>(instructions);
            FieldInfo active = AccessTools.Field(typeof(ChallengeManager), "CHALLENGE_MODE_ACTIVE");
            int start = code.FindIndex(i => i.opcode == OpCodes.Stsfld && active.Equals(i.operand)) + 1;
            int count = code.FindIndex(start, i => i.Calls(AccessTools.Method(typeof(GameStatsManager), "RegisterStatChange")));
            int end = code.FindIndex(start, i => i.Calls(AccessTools.Method(typeof(GameStatsManager), "SetFlag")));
            if (start == 0 || count < start || end <= count || end + 1 >= code.Count)
                throw new InvalidOperationException("Unexpected ChallengeManager.Start attempt block");
            Label resume = generator.DefineLabel();
            code[end + 1].labels.Add(resume);
            code.InsertRange(start, new CodeInstruction[] {
                new CodeInstruction(OpCodes.Ldsfld, AccessTools.Field(typeof(ChallengeManager), "m_instance")),
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "ConsumeChallengeRootMark")),
                new CodeInstruction(OpCodes.Brtrue, resume)
            });
            return code;
        }

        private static IEnumerable<CodeInstruction> ChallengeSaveTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo setter = AccessTools.PropertySetter(typeof(ChallengeManager), "ChallengeModeType");
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(setter))
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ApplyOfflinePlayerChallenge");
                yield return instruction;
            }
        }

        private static void ApplyOfflinePlayerChallenge(ChallengeModeType mode)
        {
            if (Instance == null || (!Instance.sessionStarted && !Instance.hosting && !Instance.IsClient))
                ChallengeManager.ChallengeModeType = mode;
        }
    }
#endif
}
