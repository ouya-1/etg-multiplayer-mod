using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const float GunslingerRelayAckSeconds = 3f;
        private readonly GunslingerRelayPendingCore relayAckWait = new GunslingerRelayPendingCore();
        private bool gunslingerRelayPending { get { return relayAckWait.IsPending; } }
        private bool gunslingerRelayStarting;
        private WireSessionKey gunslingerRelayRun;
        private float gunslingerRelayDeadline;
        private QuickRestartOptions gunslingerRelayOptions;
        private RunDifficultyRules gunslingerRelayRules;

        private sealed class GunslingerRelayPendingCore
        {
            private bool gunslingerRelayPending;
            public bool IsPending { get { return gunslingerRelayPending; } }
            public void BeginAckWait() { gunslingerRelayPending = true; }
            public void EndAckWait() { gunslingerRelayPending = false; }
        }

        private void InstallGunslingerRelayHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(InfinilichDeathController), "OnDeathExplosionsCR")),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "GunslingerRelayTranspiler"));
        }

        public static IEnumerable<CodeInstruction> GunslingerRelayTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo restart = AccessTools.Method(typeof(GameManager), "QuickRestart", new[] { typeof(QuickRestartOptions) });
            MethodInfo relay = AccessTools.Method(typeof(EtgMultiplayerPlugin), "QueueGunslingerRelay");
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(restart))
                {
                    CodeInstruction replacement = new CodeInstruction(instruction);
                    replacement.opcode = OpCodes.Call;
                    replacement.operand = relay;
                    yield return replacement;
                }
                else yield return instruction;
            }
        }

        public static void QueueGunslingerRelay(GameManager manager, QuickRestartOptions options)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted)
            {
                manager.QuickRestart(options);
                return;
            }
            if (plugin.IsClient || !plugin.hosting || plugin.gunslingerRelayPending || plugin.gunslingerRelayStarting) return;
            plugin.RefreshBossFlagProgressRun();
            plugin.gunslingerRelayRun = plugin.bossFlagProgressRun;
            plugin.gunslingerRelayDeadline = UnityEngine.Time.unscaledTime + GunslingerRelayAckSeconds;
            plugin.gunslingerRelayOptions = options;
            plugin.relayAckWait.BeginAckWait();
        }

        private void TickGunslingerRelay()
        {
            if (!gunslingerRelayPending) return;
            if (!sessionStarted || IsClient || !hosting
                || !gunslingerRelayRun.Equals(new WireSessionKey(wireSessionId, sessionEpoch)))
            {
                relayAckWait.EndAckWait();
                return;
            }
            if (!GameManager.HasInstance || GameManager.Instance.IsLoadingLevel) return;
            if (pendingGunslingerProgress.Count != 0)
            {
                if (UnityEngine.Time.unscaledTime < gunslingerRelayDeadline) return;
                LogBoth("Gunslinger relay ACK timeout; recovering " + pendingGunslingerProgress.Count
                    + " unconfirmed progress event(s) after restart.");
            }
            GameManager manager = GameManager.Instance;
            QuickRestartOptions options = gunslingerRelayOptions;
            relayAckWait.EndAckWait();
            ReleaseRecoveryProtection();
            ClearEnemies();
            ResetNpcContributions();
            // StartSession resets the floor state before locking the new run.
            gunslingerRelayRules = lockedRunDifficultyRules;
            gunslingerRelayRules.ChallengeMode = (byte)options.ChallengeMode;
            gunslingerRelayStarting = true;
            try
            {
                StartSession(true);
                RefreshBossFlagProgressRun();
            }
            finally { gunslingerRelayStarting = false; }
            restartFlags.MarkRelayNextFloor();
            if (manager.CurrentGameMode == GameManager.GameMode.SUPERBOSSRUSH)
                manager.CurrentGameMode = GameManager.GameMode.NORMAL;
            int previousTarget = manager.TargetQuickRestartLevel;
            manager.TargetQuickRestartLevel = -1;
            restartFlags.BeginNativeRestart();
            try { manager.QuickRestart(options); }
            finally
            {
                restartFlags.EndNativeRestart();
                manager.TargetQuickRestartLevel = previousTarget;
            }
            LogBoth("Gunslinger relay started a new team run through the native restart destination.");
        }
    }
}
