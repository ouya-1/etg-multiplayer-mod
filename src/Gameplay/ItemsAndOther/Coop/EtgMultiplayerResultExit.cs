using System;
using System.Collections;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool settlementCursorClipReleased;

        private void InstallResultExitHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(AmmonomiconDeathPageController), "InitializeLeftPage"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ResultPageExitLabelsPostfix"));
            harmony.Patch(AccessTools.Method(typeof(AmmonomiconDeathPageController), "DoQuickRestart"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ResultSuperBossRushQuickRestartPrefix"));
            harmony.Patch(AccessTools.Method(typeof(AmmonomiconDeathPageController), "DoMainMenu"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ResultMainMenuPrefix"));
            harmony.Patch(AccessTools.Method(typeof(GameManager), "QuickRestart", new[] { typeof(QuickRestartOptions) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CoordinatedRestartBookCleanupPrefix"));
            harmony.Patch(AccessTools.Method(typeof(GameCursorController), "DrawCursor"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "TeamSettlementCursorPrefix"));
        }

        internal bool IsCustomTeamSettlementCursorActive()
        {
            return SettlementFlowRules.ShouldForceCustomSettlementSystemCursor(
                settlementVisible, settlementPending, settlementFinalized, deathSummaryPages.Page != null);
        }

        public static bool TeamSettlementCursorPrefix(GameCursorController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return true;
            if (plugin.IsCustomTeamSettlementCursorActive() || plugin.panelOpen)
            {
                if (!plugin.settlementCursorClipReleased)
                {
                    if (__instance != null)
                    {
                        try { __instance.ToggleClip(false); } catch (Exception) { }
                    }
                    plugin.settlementCursorClipReleased = true;
                }
                UnityEngine.Cursor.visible = true;
                UnityEngine.Cursor.lockState = UnityEngine.CursorLockMode.None;
                return false;
            }
            if (plugin.settlementCursorClipReleased)
            {
                plugin.settlementCursorClipReleased = false;
                if (GameManager.HasInstance && GameManager.Instance != null
                    && (GameManager.Instance.Dungeon == null || BraveUtility.isLoadingLevel))
                    UnityEngine.Cursor.visible = false;
                bool ammonomiconOpen = AmmonomiconController.HasInstance && AmmonomiconController.Instance != null
                    && (AmmonomiconController.Instance.IsOpen || AmmonomiconController.Instance.IsOpening);
                if (__instance != null
                    && GameManager.HasInstance && GameManager.Instance != null
                    && !GameManager.Instance.IsPaused && !plugin.personalPauseActive && !ammonomiconOpen
                    && GameManager.Options != null
                    && GameManager.Options.CurrentFullscreenStyle == GameOptions.FullscreenStyle.BORDERLESS)
                {
                    try { __instance.ToggleClip(true); } catch (Exception) { }
                }
            }
            return true;
        }

        public static void ResultPageExitLabelsPostfix(dfButton ___quickRestartButton, dfButton ___mainMenuButton)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            if (SettlementFlowRules.ShouldInterceptResultMainMenu(
                    plugin.sessionStarted, plugin.HasManualPeer, plugin.hosting)
                && ___mainMenuButton != null)
            {
                ___mainMenuButton.Text = SettlementFlowRules.ResultMainMenuLabel(plugin.hosting, plugin.IsClient);
            }
            bool isSuperBossRush = GameManager.HasInstance && GameManager.Instance != null
                && GameManager.Instance.CurrentGameMode == GameManager.GameMode.SUPERBOSSRUSH;
            if (SettlementFlowRules.ShouldShowSuperBossRushQuickRestartButton(
                    plugin.sessionStarted, plugin.coordinatedRestart, isSuperBossRush)
                && ___quickRestartButton != null)
            {
                ___quickRestartButton.IsVisible = true;
                ___quickRestartButton.Text = SettlementFlowRules.ResultQuickRestartLabel(plugin.IsClient);
                ___quickRestartButton.Focus();
            }
        }

        public static bool ResultSuperBossRushQuickRestartPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return true;
            bool isSuperBossRush = GameManager.HasInstance && GameManager.Instance != null
                && GameManager.Instance.CurrentGameMode == GameManager.GameMode.SUPERBOSSRUSH;
            if (SettlementFlowRules.ShouldOverrideSuperBossRushQuickRestart(
                    plugin.sessionStarted, plugin.coordinatedRestart, plugin.IsClient, isSuperBossRush))
            {
                plugin.RestartToFoyer();
                return false;
            }
            return true;
        }

        public static bool ResultMainMenuPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return true;
            if (!SettlementFlowRules.ShouldInterceptResultMainMenu(
                    plugin.sessionStarted, plugin.HasManualPeer, plugin.hosting))
            {
                return true;
            }
            plugin.CloseAmmonomiconForFoyerExit();
            plugin.LeaveMultiplayerToMainMenu();
            return false;
        }

        public static void CoordinatedRestartBookCleanupPrefix(GameManager __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !SettlementFlowRules.IsCoordinatedFoyerRestart(
                    plugin.coordinatedRestart, __instance.TargetQuickRestartLevel)) return;
            plugin.CloseAmmonomiconForFoyerExit();
            if (__instance.CurrentGameMode == GameManager.GameMode.SUPERBOSSRUSH)
                __instance.CurrentGameMode = GameManager.GameMode.NORMAL;
        }

        private void CloseAmmonomiconForFoyerExit()
        {
            try
            {
                if (AmmonomiconController.HasInstance)
                {
                    AmmonomiconController book = AmmonomiconController.ForceInstance;
                    if (book != null && (book.IsOpen || book.IsOpening || book.IsClosing))
                    {
                        book.StopAllCoroutines();
                        if (book.Ammonomicon != null) book.Ammonomicon.StopAllCoroutines();
                        PersonalBookOpening.SetValue(book, false);
                        book.HandlingQueuedUnlocks = false;
                        PersonalBookQueued.SetValue(book, false);
                        PersonalBookStopClosing.Invoke(book, null);
                        AmmonomiconPageRenderer left = book.CurrentLeftPageRenderer;
                        AmmonomiconPageRenderer right = book.CurrentRightPageRenderer;
                        foreach (AmmonomiconPageRenderer page in new[] {
                            left, right, book.ImpendingLeftPageRenderer, book.ImpendingRightPageRenderer })
                        {
                            if (page != null && page.targetRenderer != null
                                && page.targetRenderer.sharedMaterial != null)
                            {
                                page.targetRenderer.sharedMaterial.shader =
                                    ShaderCache.Acquire("Custom/AmmonomiconPageShader");
                            }
                        }
                        IEnumerator closing = PersonalBookClose.Invoke(book, new object[] { false }) as IEnumerator;
                        if (closing != null) closing.MoveNext();
                        if (left != null) { left.Disable(); left.Dispose(); }
                        if (right != null) { right.Disable(); right.Dispose(); }
                        PersonalBookLeft.SetValue(book, null);
                        PersonalBookRight.SetValue(book, null);
                        AkSoundEngine.PostEvent("Stop_UI_ammonomicon_open_01", book.gameObject);
                    }
                    for (int index = personalBookCards.Count - 1; index >= 0; index--)
                    {
                        System.Collections.Generic.KeyValuePair<AmmonomiconController, UnityEngine.GameObject> card =
                            personalBookCards[index];
                        if (card.Value == null) personalBookCards.RemoveAt(index);
                        else if (card.Key == book)
                        {
                            card.Value.SetActive(false);
                            UnityEngine.Object.Destroy(card.Value);
                            personalBookCards.RemoveAt(index);
                        }
                    }
                }
            }
            catch (Exception) { }
            try
            {
                if (Pixelator.HasInstance && Pixelator.Instance != null)
                {
                    Pixelator.Instance.ClearCachedFrame();
                    Pixelator.Instance.DoFinalNonFadedLayer = false;
                }
            }
            catch (Exception) { }
            UnbindDeathSummary("foyer-exit");
            RestoreDeathSummaryGameType();
        }

        /// <summary>
        /// Captures portraits/weapons and freezes local controls when the client receives a Co-op Past Duel settlement.
        /// </summary>
        private void ApplyClientCoopPastDuelSettlement()
        {
            if (!SettlementFlowRules.ShouldApplyClientCoopPastDuelSettlement(IsClient, settlementReason))
                return;
            nativeDeathPageOwnsSettlement = false;
            deathSummaryOpenReport = "custom-coop-past-duel";
            if (victorySettlementRequested) return;
            victorySettlementRequested = true;
            try
            {
                CaptureSettlementPortraits();
                CaptureRuntimeWeaponIcons();
                FreezeLocalRunControls();
                if (GameManager.HasInstance && GameManager.Instance != null)
                    GameManager.Instance.PauseRaw(true);
                LogBoth("Client CoopPast duel entered custom multiplayer settlement (reason=3).");
            }
            catch (Exception e)
            {
                LogBoth("Client CoopPast duel settlement setup failed: " + e.GetType().Name + " " + e.Message);
            }
        }

        partial void OnCustomVictorySettlementCleanup()
        {
            ClearPastScene();
            ClearBossDeathView();
            ClearSequentialPastTransitionOverlay();
            TimeTubeCreditsController.IsTimeTubing = false;
            try { UnityEngine.Shader.SetGlobalFloat("_Tubiness", 0f); } catch (Exception) { }
            try
            {
                if (GameUIRoot.HasInstance && GameUIRoot.Instance != null)
                {
                    GameUIRoot.Instance.ToggleUICamera(true);
                    if (GameUIRoot.Instance.Manager != null)
                    {
                        UnityEngine.Transform uiRoot = GameUIRoot.Instance.Manager.transform;
                        string[] panelNames = new[] {
                            "PastGameCompletePanel", "StandardGameCompletePanel",
                            "CreditsPanel", "CreditsTopBar", "CreditsBottomBar"
                        };
                        for (int i = 0; i < panelNames.Length; i++)
                        {
                            UnityEngine.Transform found = uiRoot.Find(panelNames[i]);
                            if (found != null) found.gameObject.SetActive(false);
                        }
                        for (int i = 0; i < uiRoot.childCount; i++)
                        {
                            UnityEngine.Transform child = uiRoot.GetChild(i);
                            if (child == null) continue;
                            string n = child.name;
                            if (n != null && (n.StartsWith("PastGameCompletePanel", StringComparison.Ordinal)
                                || n.StartsWith("StandardGameCompletePanel", StringComparison.Ordinal)))
                            {
                                child.gameObject.SetActive(false);
                            }
                        }
                    }
                    try { GameCursorController.CursorOverride.RemoveOverride("ark"); } catch (Exception) { }
                    GameCursorController cursor = GameUIRoot.Instance.GetComponent<GameCursorController>();
                    if (cursor != null)
                    {
                        cursor.ToggleClip(false);
                        settlementCursorClipReleased = true;
                    }
                }
            }
            catch (Exception) { }
            try
            {
                if (Pixelator.HasInstance && Pixelator.Instance != null)
                {
                    Pixelator.Instance.ClearFreezeFrame();
                    Pixelator.Instance.ClearCachedFrame();
                    Pixelator.Instance.DoFinalNonFadedLayer = false;
                    Pixelator.Instance.AdditionalCoreStackRenderPass = null;
                    Pixelator.Instance.FadeToBlack(0f, true);
                }
            }
            catch (Exception) { }
            try
            {
                UnityEngine.Cursor.lockState = UnityEngine.CursorLockMode.None;
                UnityEngine.Cursor.visible = true;
            }
            catch (Exception) { }
        }
    }
}
