using System.Collections.Generic;
using UnityEngine;

public partial class GameManager
{
    public static bool HasInstance { get { return Instance != null; } }
    public void RestorePreventPausingForFixture(bool value) { m_preventUnpausing = value; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool pastSceneActive, pastSceneApplyingControl, pastSceneViewAcquired, pastSceneSavedPause;
#if !TERMINAL_COORDINATION
        private bool clientVictoryPageOpening;
#endif
        private int guideEndingMoveNextDepth, convictEndingMoveNextDepth;
        private sealed class EndingReplayLease { public bool NativeVictoryReached; }
        private EndingReplayLease guideEndingReplay, convictEndingReplay;
        private PlayerController pastScenePlayer;
        private bool settlementPending, settlementFinalized, nativeDeathPageOwnsSettlement;
        private bool settlementPanelRetired, settlementVisible, panelOpen;
        private string deathSummaryOpenReport;
        private int clearPastCalls, rawPauseCalls, nativeVictoryOpens, beginSettlementCalls;
        private int clearBossDeathViewCalls, hostVictoryPublications;
        private int portraitCaptures, iconCaptures, controlFreezes;
        private bool victoryOpenAuthorized, victoryOpenPaused, victoryOpenPreventPausing;
        private readonly List<string> victoryTrace = new List<string>();
        private readonly List<string> settlementLogs = new List<string>();

        private void ClearPastScene()
        {
            clearPastCalls++;
            victoryTrace.Add("clear");
            if (pastSceneViewAcquired && pastScenePlayer != null)
            {
                pastScenePlayer.ClearInputOverride(PastSceneInput);
                if (GameManager.HasInstance)
                    GameManager.Instance.RestorePreventPausingForFixture(pastSceneSavedPause);
            }
            pastSceneActive = false;
            pastSceneApplyingControl = false;
            pastSceneViewAcquired = false;
            pastScenePlayer = null;
        }

        private void CaptureSettlementPortraits() { portraitCaptures++; }
        private void ClearBossDeathView() { clearBossDeathViewCalls++; }
        private void PublishHostVictoryOutcome() { hostVictoryPublications++; }
        private void CaptureRuntimeWeaponIcons() { iconCaptures++; }
        private void FreezeLocalRunControls()
        {
            controlFreezes++;
            GameManager.Instance.PrimaryPlayer.locks.Add(CoopResultsInput);
        }
        private void BeginSettlement(byte reason) { beginSettlementCalls++; }
        private void LogBoth(string message) { settlementLogs.Add(message); }

        public static void ObserveVictoryPausePostfix()
        {
            Instance.rawPauseCalls++;
            Instance.victoryTrace.Add("pause");
        }

        public static void ObserveVictoryOpenPrefix(bool isDeath, bool isVictory)
        {
            if (!isDeath || !isVictory) return;
            Instance.nativeVictoryOpens++;
            Instance.victoryTrace.Add("open");
#if TERMINAL_COORDINATION
            Instance.victoryOpenAuthorized = Instance.clientVictoryPageOpening;
#else
            Instance.victoryOpenAuthorized = Instance.pastSceneApplyingControl;
#endif
            Instance.victoryOpenPaused = GameManager.Instance.IsPaused;
            Instance.victoryOpenPreventPausing = GameManager.Instance.PreventPausing;
        }
    }
}
