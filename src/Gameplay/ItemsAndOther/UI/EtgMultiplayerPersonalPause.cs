using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const string PersonalPauseSource = "etgm_personal_pause";
        private bool personalPauseActive;
        private sealed class PersonalPauseTailState
        {
            internal bool personalPauseSynthesizingUnpause;
            internal bool personalPauseNotifiedUnpause;
            internal bool personalPauseDeferredRollback;
            internal int personalPauseClosedFrame = -1;
            internal dfLabel personalPauseNotice;
        }
        private readonly PersonalPauseTailState personalPauseTailState = new PersonalPauseTailState();
        private PlayerController personalPausePlayer;

        private void InstallPersonalPauseHooks(Harmony harmony)
        {
            InstallPersonalBookHooks(harmony);
            System.Type hooks = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(GameManager), "Pause"),
                prefix: new HarmonyMethod(hooks.GetMethod("PersonalPausePrefix")));
            harmony.Patch(AccessTools.Method(typeof(GameManager), "Unpause"),
                prefix: new HarmonyMethod(hooks.GetMethod("PersonalPauseUnpausePrefix")));
            MethodInfo forceUnpause = AccessTools.Method(typeof(GameManager), "ForceUnpause");
            if (forceUnpause != null)
            {
                harmony.Patch(forceUnpause,
                    postfix: new HarmonyMethod(hooks.GetMethod("PersonalPauseForceUnpausePostfix")));
            }
            harmony.Patch(AccessTools.Method(typeof(GameManager), "InvariantUpdate"),
                prefix: new HarmonyMethod(hooks.GetMethod("PersonalPauseInputPrefix")),
                transpiler: new HarmonyMethod(hooks.GetMethod("PersonalPauseInputTranspiler")));
            foreach (MethodInfo target in new MethodInfo[] {
                AccessTools.Method(typeof(PauseMenuController), "DoReturnToGame"),
                AccessTools.Method(typeof(InControlInputAdapter), "Update"),
                AccessTools.Method(typeof(GameCursorController), "DrawCursor"),
                AccessTools.Method(typeof(ConversationBarController), "LateUpdate"),
                AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(Foyer), "HandleCharacterSelect")),
                AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(GameUIRoot), "HandlePlayerConversationResponse")),
                AccessTools.PropertyGetter(typeof(GameUIRoot), "GameUIScalar") })
                harmony.Patch(target,
                    transpiler: new HarmonyMethod(hooks.GetMethod("PersonalPauseInputTranspiler")));
            harmony.Patch(AccessTools.Method(typeof(GameUIRoot), "ShowPauseMenu"),
                transpiler: new HarmonyMethod(hooks.GetMethod("PersonalPauseUiTranspiler")));
            harmony.Patch(AccessTools.Method(typeof(GameUIRoot), "HidePauseMenu"),
                postfix: new HarmonyMethod(hooks.GetMethod("PersonalPauseHiddenPostfix")));
            harmony.Patch(AccessTools.Method(typeof(GameManager), "ClearPerLevelData"),
                prefix: new HarmonyMethod(hooks.GetMethod("PersonalPauseLevelPrefix")));
            foreach (string target in new string[] { "DoShowBestiary", "DoShowBestiaryToTarget" })
                harmony.Patch(AccessTools.Method(typeof(PauseMenuController), target),
                    prefix: new HarmonyMethod(hooks.GetMethod("PersonalPauseBestiaryPrefix")));
            foreach (string target in new string[] { "HandleOptionHover", "HandleOptionClick" })
                harmony.Patch(AccessTools.Method(typeof(ConversationBarController), target),
                    prefix: new HarmonyMethod(hooks.GetMethod("PersonalPauseConversationInputPrefix")));
            harmony.Patch(AccessTools.Method(typeof(BraveInput), "WasAdvanceDialoguePressed",
                new System.Type[] { typeof(bool).MakeByRefType() }),
                prefix: new HarmonyMethod(hooks.GetMethod("PersonalPauseDialogueAdvancePrefix")));
            LogBoth("Personal multiplayer menu hooks installed; manual menus do not pause the world.");
        }

        public static void PersonalPauseForceUnpausePostfix()
        {
            if (GameUIRoot.HasInstance && GameUIRoot.Instance != null)
                GameUIRoot.Instance.ToggleAllDefaultLabels(true, "pause");
        }

        public static bool PersonalPauseConversationInputPrefix()
        {
            return Instance == null || (!Instance.personalPauseActive && !Instance.panelOpen && !Instance.IsChatInputActive()
                && !Instance.IsMinimapTeamEquipmentOverlayOpen());
        }

        public static bool PersonalPauseDialogueAdvancePrefix(ref bool __0, ref bool __result)
        {
            if (Instance == null || (!Instance.personalPauseActive && !Instance.panelOpen && !Instance.IsChatInputActive()
                && !Instance.IsMinimapTeamEquipmentOverlayOpen())) return true;
            __0 = false;
            __result = false;
            return false;
        }

        public static bool PersonalPauseUnpausePrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.personalPauseTailState.personalPauseSynthesizingUnpause)
                return false;
            return true;
        }

        private bool NotifyPersonalPauseUnpause(GameManager gm)
        {
            if (gm == null || gm.IsPaused || personalPauseTailState.personalPauseSynthesizingUnpause)
                return false;
            personalPauseTailState.personalPauseSynthesizingUnpause = true;
            try
            {
                gm.Unpause();
                return true;
            }
            finally
            {
                personalPauseTailState.personalPauseSynthesizingUnpause = false;
            }
        }

        private void TickPersonalPauseCompat()
        {
            if (!personalPauseTailState.personalPauseDeferredRollback) return;
            if (personalPauseActive && personalPauseTailState.personalPauseClosedFrame < 0)
            {
                personalPauseTailState.personalPauseDeferredRollback = false;
                return;
            }
            personalPauseTailState.personalPauseDeferredRollback = false;
            if (GameManager.HasInstance && GameManager.Instance != null
                && !GameManager.Instance.IsPaused)
                NotifyPersonalPauseUnpause(GameManager.Instance);
        }

        public static bool PersonalPausePrefix(GameManager __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || (!plugin.sessionStarted && !plugin.hosting && !plugin.HasManualPeer))
                return true;
            // 换层装载期间原生 InvariantUpdate 早退，暂停菜单没有恢复路径；也别让原生 Pause 冻结装载。
            if (__instance.IsLoadingLevel || plugin.hostFloorLoading)
            {
                if (!__instance.IsLoadingLevel && plugin.hostFloorLoading
                    && !plugin.personalPauseActive && !__instance.IsPaused && !__instance.PreventPausing)
                    plugin.personalPauseTailState.personalPauseDeferredRollback = true;
                return false;
            }
            if (plugin.personalPauseActive || __instance.IsPaused || __instance.PreventPausing)
            {
                // 若在个人暂停关闭尾帧（已通知 Unpause 但 personalPauseActive 尚未清零）再次收到 Pause()，
                // 外层 Hook 已重新切入暂停态；延迟一帧补发对称 Unpause 避免永久卡死。
                if (plugin.personalPauseActive && plugin.personalPauseTailState.personalPauseClosedFrame >= 0
                    && !__instance.IsPaused && !__instance.PreventPausing)
                    plugin.personalPauseTailState.personalPauseDeferredRollback = true;
                return false;
            }

            PlayerController player = __instance.PrimaryPlayer;
            foreach (PlayerController candidate in __instance.AllPlayers)
            {
                if (candidate.PlayerIDX == __instance.LastPausingPlayerID)
                {
                    player = candidate;
                    break;
                }
            }
            if (Minimap.HasInstance && Minimap.Instance != null)
                Minimap.Instance.ToggleMinimap(false);
            plugin.personalPausePlayer = player;
            plugin.personalPauseTailState.personalPauseClosedFrame = -1;
            plugin.personalPauseActive = true;
            plugin.personalPauseTailState.personalPauseNotifiedUnpause = false;
            plugin.personalPauseTailState.personalPauseDeferredRollback = false;
            if (player != null) player.SetInputOverride(PersonalPauseSource);
            GameUIRoot root = GameUIRoot.Instance;
            root.ShowPauseMenu();
            root.ToggleAllDefaultLabels(false, PersonalPauseSource);

            PauseMenuController menu = root.PauseMenuPanel.GetComponent<PauseMenuController>();
            dfButton source = menu.ReturnToGameButton;
            if (plugin.personalPauseTailState.personalPauseNotice == null)
            {
                dfButton font = FirstFontedPauseRow(menu, source);
                dfLabel notice = source.Parent.AddControl<dfLabel>();
                notice.transform.localScale = source.transform.localScale;
                notice.name = "EtgmPersonalPauseNotice";
                if (font != null && font.Font != null) LabelFont.Apply(notice, font.Font);
                notice.TextScale = ApplyNetworkMenuTextScale(source.TextScale * 0.65f);
                notice.AutoSize = false;
                notice.WordWrap = true;
                notice.ProcessMarkup = false;
                notice.Color = source.TextColor;
                notice.Shadow = source.Shadow;
                notice.ShadowColor = source.ShadowColor;
                notice.ShadowOffset = source.ShadowOffset;
                notice.TextAlignment = source.TextAlignment;
                notice.Pivot = source.Pivot;
                notice.IsInteractive = false;
                notice.CanFocus = false;
                SetLayerRecursive(notice, source.gameObject.layer);
                plugin.personalPauseTailState.personalPauseNotice = notice;
            }
            plugin.personalPauseTailState.personalPauseNotice.Text = System.AppDomain.CurrentDomain.GetData("ETGM_UI_EN") != null
                ? "Co-op pause does not freeze gameplay; you can still take damage"
                : "联机菜单不暂停游戏，仍会受伤";
            plugin.personalPauseTailState.personalPauseNotice.Size = source.Size;
            plugin.personalPauseTailState.personalPauseNotice.RelativePosition = source.RelativePosition
                - new Vector3(0f, source.Size.y, 0f);
            plugin.personalPauseTailState.personalPauseNotice.IsVisible = true;

            if (GameManager.Options.CurrentFullscreenStyle == GameOptions.FullscreenStyle.BORDERLESS)
            {
                GameCursorController cursor = root.GetComponent<GameCursorController>();
                if (cursor != null) cursor.ToggleClip(false);
            }
            return false;
        }

        public static bool PersonalPauseInputActive(GameManager manager)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return manager.IsPaused || (plugin != null && plugin.personalPauseActive);
        }

        public static bool PersonalPausePreventInput(GameManager manager)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return manager.PreventPausing && (plugin == null || !plugin.personalPauseActive);
        }

        public static void PersonalPauseClose(GameManager manager)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.personalPauseActive)
            {
                if (plugin.personalPauseTailState.personalPauseClosedFrame < 0) GameUIRoot.Instance.HidePauseMenu();
                return;
            }
            manager.Unpause();
        }

        public static bool PersonalPauseBestiaryPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || (!plugin.sessionStarted && !plugin.hosting && !plugin.HasManualPeer))
                return true;
            GameManager manager = GameManager.Instance;
            return !manager.IsLoadingLevel && !plugin.hostFloorLoading
                && PersonalPauseInputActive(manager);
        }

        public static string PersonalPauseUiReason()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin != null && plugin.personalPauseActive ? PersonalPauseSource : "gm_pause";
        }

        public static void PersonalPauseHiddenPostfix(GameUIRoot __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.personalPauseActive || plugin.personalPauseTailState.personalPauseClosedFrame >= 0)
                return;
            plugin.personalPauseTailState.personalPauseClosedFrame = Time.frameCount;
            __instance.ToggleLowerPanels(true, false, PersonalPauseSource);
            __instance.ShowCoreUI(PersonalPauseSource);
            __instance.ToggleAllDefaultLabels(true, PersonalPauseSource);
            if (!plugin.personalPauseTailState.personalPauseNotifiedUnpause
                && GameManager.HasInstance && GameManager.Instance != null
                && plugin.NotifyPersonalPauseUnpause(GameManager.Instance))
                plugin.personalPauseTailState.personalPauseNotifiedUnpause = true;
            if (plugin.personalPauseTailState.personalPauseNotice != null) plugin.personalPauseTailState.personalPauseNotice.IsVisible = false;
            if (!GameManager.Instance.IsPaused
                && GameManager.Options.CurrentFullscreenStyle == GameOptions.FullscreenStyle.BORDERLESS)
            {
                GameCursorController cursor = __instance.GetComponent<GameCursorController>();
                if (cursor != null) cursor.ToggleClip(true);
            }
        }

        public static bool PersonalPauseInputPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return true;
            if (plugin.personalPauseActive && plugin.personalPauseTailState.personalPauseClosedFrame >= 0)
            {
                if (Time.frameCount <= plugin.personalPauseTailState.personalPauseClosedFrame) return false;
                if (plugin.personalPausePlayer != null)
                {
                    BraveInput input;
                    if (TryGetBraveInput(plugin.personalPausePlayer, out input)) input.Flush();
                    plugin.personalPausePlayer.ClearInputOverride(PersonalPauseSource);
                }
                plugin.personalPausePlayer = null;
                plugin.personalPauseActive = false;
                plugin.personalPauseTailState.personalPauseClosedFrame = -1;
            }
            if (plugin.TryConsumeNetworkPanelEscape() || plugin.panelOpen || plugin.IsChatInputActive()
                || plugin.TryConsumeMinimapTeamEquipmentEscape())
                return false;
            return true;
        }

        public static void PersonalPauseLevelPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            if (plugin.personalPauseActive || plugin.sessionStarted || plugin.hosting || plugin.HasManualPeer)
                plugin.EndPersonalBook();
            plugin.HandoffPersonalPause();
            plugin.ReleaseNetworkPanelInputLock();
            plugin.CloseMinimapTeamEquipmentOverlay();
            plugin.CloseCoopChat();
            plugin.personalGunSelectSources.Clear();
            plugin.ResetMapTeleportPending();
            plugin.personalPauseTailState.personalPauseNotice = null;
        }

        private void HandoffPersonalPause()
        {
            if (personalPauseActive && GameUIRoot.Instance != null)
                GameUIRoot.Instance.HidePauseMenu();
            bool needsUnpause = (personalPauseActive && !personalPauseTailState.personalPauseNotifiedUnpause)
                || personalPauseTailState.personalPauseDeferredRollback;
            if (needsUnpause && GameManager.HasInstance && GameManager.Instance != null
                && NotifyPersonalPauseUnpause(GameManager.Instance))
                personalPauseTailState.personalPauseNotifiedUnpause = true;
            if (personalPausePlayer != null)
                personalPausePlayer.ClearInputOverride(PersonalPauseSource);
            personalPausePlayer = null;
            personalPauseActive = false;
            personalPauseTailState.personalPauseNotifiedUnpause = false;
            personalPauseTailState.personalPauseDeferredRollback = false;
            personalPauseTailState.personalPauseClosedFrame = -1;
        }

        public static IEnumerable<CodeInstruction> PersonalPauseInputTranspiler(
            IEnumerable<CodeInstruction> original)
        {
            FieldInfo paused = AccessTools.Field(typeof(GameManager), "m_paused");
            FieldInfo prevent = AccessTools.Field(typeof(GameManager), "m_preventUnpausing");
            MethodInfo getter = AccessTools.PropertyGetter(typeof(GameManager), "IsPaused");
            MethodInfo unpause = AccessTools.Method(typeof(GameManager), "Unpause");
            foreach (CodeInstruction native in original)
            {
                CodeInstruction instruction = new CodeInstruction(native);
                bool call = instruction.opcode == OpCodes.Call || instruction.opcode == OpCodes.Callvirt;
                string replacement = null;
                if ((instruction.opcode == OpCodes.Ldfld && Equals(instruction.operand, paused))
                    || (call && Equals(instruction.operand, getter)))
                    replacement = "PersonalPauseInputActive";
                else if (instruction.opcode == OpCodes.Ldfld && Equals(instruction.operand, prevent))
                    replacement = "PersonalPausePreventInput";
                else if (call && Equals(instruction.operand, unpause))
                    replacement = "PersonalPauseClose";
                if (replacement != null)
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), replacement);
                }
                yield return instruction;
            }
        }

        public static IEnumerable<CodeInstruction> PersonalPauseUiTranspiler(
            IEnumerable<CodeInstruction> original)
        {
            foreach (CodeInstruction native in original)
            {
                CodeInstruction instruction = new CodeInstruction(native);
                if (instruction.opcode == OpCodes.Ldstr && Equals(instruction.operand, "gm_pause"))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "PersonalPauseUiReason");
                }
                yield return instruction;
            }
        }
    }
}
