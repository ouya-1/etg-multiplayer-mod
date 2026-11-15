using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool gunslingerRelayPending;
        private QuickRestartOptions gunslingerRelayOptions;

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
            if (plugin.IsClient || !plugin.hosting || plugin.gunslingerRelayPending) return;
            plugin.gunslingerRelayOptions = options;
            plugin.gunslingerRelayPending = true;
        }

        private void TickGunslingerRelay()
        {
            if (!gunslingerRelayPending || !sessionStarted || IsClient || !hosting
                || !GameManager.HasInstance || GameManager.Instance.IsLoadingLevel
                || pendingBossFlagProgress.Count != 0) return;
            GameManager manager = GameManager.Instance;
            QuickRestartOptions options = gunslingerRelayOptions;
            gunslingerRelayPending = false;
            ReleaseRecoveryProtection();
            ClearEnemies();
            ResetRoomCapacityState();
            ResetNpcContributions();
            StartSession(true);
            nextFloorRestartsRun = true;
            if (manager.CurrentGameMode == GameManager.GameMode.SUPERBOSSRUSH)
                manager.CurrentGameMode = GameManager.GameMode.NORMAL;
            int previousTarget = manager.TargetQuickRestartLevel;
            manager.TargetQuickRestartLevel = -1;
            coordinatedRestart = true;
            try { manager.QuickRestart(options); }
            finally
            {
                coordinatedRestart = false;
                manager.TargetQuickRestartLevel = previousTarget;
            }
            LogBoth("Gunslinger relay started a new team run through the native restart destination.");
        }
    }
}
