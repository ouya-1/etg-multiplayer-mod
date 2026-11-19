"""#419 source contracts only; no compilation, game execution or acceptance evidence."""

from pathlib import Path
import re
import unittest


ROOT = Path(__file__).resolve().parent.parent
SOURCE = (ROOT / "src/EtgMultiplayerPersonalPause.cs").read_text(encoding="utf-8-sig")
MENU = (ROOT / "src/EtgMultiplayerMenu.cs").read_text(encoding="utf-8-sig")
RECONNECT = (ROOT / "src/EtgMultiplayerReconnect.cs").read_text(encoding="utf-8-sig")


def method_body(name, source=SOURCE):
    signature = re.search(r"\b" + re.escape(name) + r"\s*\([^;{}]*\)\s*\{", source)
    if signature is None:
        raise AssertionError("Missing method: " + name)
    start = signature.end()
    depth = 1
    for index in range(start, len(source)):
        if source[index] == "{":
            depth += 1
        elif source[index] == "}":
            depth -= 1
            if depth == 0:
                return source[start:index]
    raise AssertionError("Unclosed method: " + name)


class PersonalPauseStaticTests(unittest.TestCase):
    def test_conversation_mouse_input_uses_personal_pause(self):
        install = method_body("InstallPersonalPauseHooks")
        self.assertIn('AccessTools.Method(typeof(ConversationBarController), "LateUpdate"),', install)
        self.assertIn('transpiler: new HarmonyMethod(hooks.GetMethod("PersonalPauseInputTranspiler"))', install)

    def test_conversation_choice_iterator_uses_personal_pause(self):
        install = method_body("InstallPersonalPauseHooks")
        self.assertIn('AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(GameUIRoot), '
                      '"HandlePlayerConversationResponse")),', install)
        self.assertIn('replacement = "PersonalPauseInputActive";', method_body("PersonalPauseInputTranspiler"))

    def test_hidden_conversation_bar_cannot_consume_menu_mouse_input(self):
        install = method_body("InstallPersonalPauseHooks")
        self.assertIn('new string[] { "HandleOptionHover", "HandleOptionClick" }', install)
        self.assertIn('AccessTools.Method(typeof(ConversationBarController), target)', install)
        self.assertIn('prefix: new HarmonyMethod(hooks.GetMethod("PersonalPauseConversationInputPrefix"))', install)
        self.assertEqual('return Instance == null || !Instance.personalPauseActive;',
                         method_body("PersonalPauseConversationInputPrefix").strip())

    def test_dialogue_advance_intercepts_only_the_out_bool_input_boundary(self):
        install = method_body("InstallPersonalPauseHooks")
        self.assertIn('AccessTools.Method(typeof(BraveInput), "WasAdvanceDialoguePressed",', install)
        self.assertIn('new System.Type[] { typeof(bool).MakeByRefType() }', install)
        self.assertIn('prefix: new HarmonyMethod(hooks.GetMethod("PersonalPauseDialogueAdvancePrefix"))', install)
        self.assertIn('PersonalPauseDialogueAdvancePrefix(ref bool __0, ref bool __result)', SOURCE)
        prefix = method_body("PersonalPauseDialogueAdvancePrefix")
        self.assertIn('if (Instance == null || !Instance.personalPauseActive) return true;', prefix)
        self.assertIn('__0 = false;', prefix)
        self.assertIn('__result = false;', prefix)
        self.assertTrue(prefix.rstrip().endswith('return false;'))
        self.assertNotIn('DialogueBox', install)

    def test_readiness_ignores_only_the_active_personal_menu_lock(self):
        readiness = method_body("NativePlayerInputReady", RECONNECT)
        self.assertIn("Instance.personalPauseActive", readiness)
        self.assertIn("Instance.personalPausePlayer == player", readiness)
        self.assertIn("if (pauseLock) player.ClearInputOverride(PersonalPauseSource);", readiness)
        self.assertIn("if (pauseLock) player.SetInputOverride(PersonalPauseSource);", readiness)
        self.assertLess(readiness.index("if (pauseLock) player.ClearInputOverride"),
                        readiness.index("PlayerInputState input = player.CurrentInputState;"))
        self.assertGreater(readiness.index("if (pauseLock) player.SetInputOverride"),
                           readiness.index("finally"))
        self.assertIn("return onlyCutsceneLock || ReadinessPolicy.InputReady(", readiness)

    def test_menu_installs_required_native_routes(self):
        install = method_body("InstallPersonalPauseHooks")
        network = method_body("InstallNetworkMenuHooks", MENU)
        self.assertEqual(network.count("InstallPersonalPauseHooks(harmony);"), 1)
        for owner, target in (
            ("GameManager", "Pause"), ("GameManager", "InvariantUpdate"),
            ("PauseMenuController", "DoReturnToGame"), ("InControlInputAdapter", "Update"),
            ("GameCursorController", "DrawCursor"), ("GameUIRoot", "ShowPauseMenu"),
            ("GameUIRoot", "HidePauseMenu"), ("GameManager", "ClearPerLevelData"),
        ):
            self.assertIn(f'AccessTools.Method(typeof({owner}), "{target}")', install)
        self.assertIn('AccessTools.PropertyGetter(typeof(GameUIRoot), "GameUIScalar")', install)
        for hook in ("PersonalPausePrefix", "PersonalPauseInputPrefix", "PersonalPauseInputTranspiler",
                     "PersonalPauseUiTranspiler", "PersonalPauseHiddenPostfix", "PersonalPauseLevelPrefix"):
            self.assertIn(f'hooks.GetMethod("{hook}")', install)
        self.assertNotRegex(install, r"\b(?:try|catch|InstallPatch)\b")
        self.assertNotIn('AccessTools.Method(typeof(GameManager), "Unpause")', install)

    def test_open_is_network_only_and_locks_the_native_input_owner(self):
        opening = method_body("PersonalPausePrefix")
        self.assertRegex(opening, r"!plugin\.sessionStarted\s*&&\s*!plugin\.hosting\s*&&\s*!plugin\.HasManualPeer")
        self.assertIn("return true;", opening)
        self.assertIn("__instance.IsPaused || __instance.PreventPausing", opening)
        self.assertIn("PlayerController player = __instance.PrimaryPlayer;", opening)
        self.assertIn("candidate.PlayerIDX == __instance.LastPausingPlayerID", opening)
        self.assertEqual(opening.count(".SetInputOverride(PersonalPauseSource)"), 1)
        self.assertLess(opening.index("plugin.personalPauseActive = true;"), opening.index("root.ShowPauseMenu();"))
        self.assertLess(opening.index("player.SetInputOverride"), opening.index("root.ShowPauseMenu();"))
        self.assertTrue(opening.rstrip().endswith("return false;"))

    def test_loading_rejects_personal_pause_takeover(self):
        opening = method_body("PersonalPausePrefix")
        self.assertIn(
            "if (__instance.IsLoadingLevel || plugin.hostFloorLoading)",
            opening)
        loading = opening.index("if (__instance.IsLoadingLevel || plugin.hostFloorLoading)")
        self.assertLess(loading, opening.index("plugin.personalPauseActive = true;"))
        self.assertLess(loading, opening.index("player.SetInputOverride(PersonalPauseSource);"))
        self.assertLess(loading, opening.index("root.ShowPauseMenu();"))
        # Refuse the request instead of letting native Pause freeze the loading world.
        self.assertIn("return false;", opening[loading:opening.index("}", loading) + 1])

    def test_no_world_pause_or_damage_mutation(self):
        self.assertNotRegex(SOURCE, r"\b(?:BraveTime|PauseRaw|ForceUnpause|PixelateCR|DepixelateCR|"
                            r"SetManualControl|ClearAllInputOverrides|FlushAll|healthHaver|IsVulnerable|"
                            r"PreventAllDamage|ignoreInvulnerabilityFrames)\b")
        self.assertNotRegex(SOURCE, r"\b(?:m_paused|m_preventUnpausing|IsPaused|PreventPausing|"
                            r"CurrentInputState|WasPausedThisFrame)\s*=")
        self.assertNotRegex(SOURCE, r"\b(?:SendTo|BuildPacket|File|Directory|Process)\s*\.")

    def test_input_reads_and_manual_unpause_calls_are_replaced_not_world_state(self):
        route = method_body("PersonalPauseInputTranspiler")
        for native in ('"m_paused"', '"m_preventUnpausing"', '"IsPaused"', '"Unpause"', '"HasOpenPauseSubmenu"'):
            self.assertIn(native, route)
        for replacement in ("PersonalPauseInputActive", "PersonalPausePreventInput",
                            "PersonalPauseClose", "PersonalPauseHasOpenSubmenu"):
            self.assertIn(f'replacement = "{replacement}";', route)
        self.assertIn("instruction.opcode == OpCodes.Ldfld", route)
        self.assertIn("instruction.opcode == OpCodes.Call || instruction.opcode == OpCodes.Callvirt", route)
        self.assertIn("new CodeInstruction(native)", route)
        self.assertIn("instruction.opcode = OpCodes.Call;", route)
        self.assertIn("yield return instruction;", route)
        self.assertNotIn("OpCodes.Stfld", route)
        self.assertIn("manager.IsPaused || (plugin != null && plugin.personalPauseActive)",
                      method_body("PersonalPauseInputActive"))
        self.assertIn("manager.PreventPausing && (plugin == null || !plugin.personalPauseActive)",
                      method_body("PersonalPausePreventInput"))

    def test_close_does_not_resume_a_world_freeze(self):
        closing = method_body("PersonalPauseClose")
        self.assertIn("plugin != null && plugin.personalPauseActive", closing)
        self.assertIn("plugin.personalPauseClosedFrame < 0", closing)
        self.assertIn("GameUIRoot.Instance.HidePauseMenu();", closing)
        self.assertLess(closing.index("return;"), closing.index("manager.Unpause();"))
        self.assertEqual(SOURCE.count("manager.Unpause();"), 1)
        hidden = method_body("PersonalPauseHiddenPostfix")
        for action in ("ToggleLowerPanels(true, false, PersonalPauseSource)", "ShowCoreUI(PersonalPauseSource)",
                       "ToggleAllDefaultLabels(true, PersonalPauseSource)"):
            self.assertIn(action, hidden)
        self.assertNotIn('"gm_pause"', hidden)
        self.assertNotIn('"pause"', hidden)
        self.assertNotIn("ClearInputOverride", hidden)
        self.assertNotIn("personalPauseActive = false", hidden)

    def test_closing_frame_keeps_input_locked_until_the_next_native_update(self):
        hidden = method_body("PersonalPauseHiddenPostfix")
        release = method_body("PersonalPauseInputPrefix")
        self.assertIn("plugin.personalPauseClosedFrame = Time.frameCount;", hidden)
        self.assertIn("Time.frameCount <= plugin.personalPauseClosedFrame", release)
        self.assertLess(release.index("Time.frameCount <="), release.index(".Flush();"))
        self.assertLess(release.index(".Flush();"), release.index(".ClearInputOverride(PersonalPauseSource);"))
        self.assertLess(release.index(".ClearInputOverride(PersonalPauseSource);"),
                        release.index("plugin.personalPauseActive = false;"))
        self.assertIn("plugin.personalPausePlayer.PlayerIDX", release)

    def test_native_submenu_flow_is_not_reimplemented_or_disabled_during_freeze(self):
        self.assertNotIn("EquipmentMenuAction", SOURCE)
        self.assertNotIn("PauseAction.WasPressed", SOURCE)
        self.assertNotIn("CancelAction.WasPressed", SOURCE)
        self.assertNotIn("CloseAndMaybeApplyChangesWithPrompt", SOURCE)
        self.assertIn("plugin.personalPauseClosedFrame < 0)\n                return true;",
                      method_body("PersonalPauseInputPrefix"))

    def test_native_ui_reasons_are_separate_from_world_pause_reasons(self):
        self.assertIn('private const string PersonalPauseSource = "etgm_personal_pause";', SOURCE)
        reason = method_body("PersonalPauseUiReason")
        self.assertIn('plugin.personalPauseActive ? PersonalPauseSource : "gm_pause"', reason)
        route = method_body("PersonalPauseUiTranspiler")
        self.assertIn('instruction.opcode == OpCodes.Ldstr && Equals(instruction.operand, "gm_pause")', route)
        self.assertIn('"PersonalPauseUiReason"', route)
        self.assertIn("new CodeInstruction(native)", route)

    def test_upload_row_is_not_a_submenu_but_native_options_still_are(self):
        submenu = method_body("PersonalPauseHasOpenSubmenu")
        self.assertIn("return root.HasOpenPauseSubmenu();", submenu)
        for panel in ("menu.OptionsMenu.IsVisible", "menu.OptionsMenu.PreOptionsMenu.IsVisible",
                      "menu.OptionsMenu.ModalKeyBindingDialog.IsVisible"):
            self.assertIn(panel, submenu)
        self.assertIn("plugin.diagnosticRow.gameObject", submenu)
        self.assertIn("foreach (GameObject element in menu.AdditionalMenuElementsToClear)", submenu)
        self.assertIn("if (element != uploadRow) return true;", submenu)
        self.assertIn("TickDiagnosticLogRow(configuredPauseMenu);", MENU)
        self.assertIn('"PauseRoomExitPrefix"', MENU)

    def test_notice_does_not_replace_or_capture_native_menu_controls(self):
        opening = method_body("PersonalPausePrefix")
        self.assertIn("联机菜单不暂停游戏，仍会受伤", opening)
        self.assertIn("notice.IsInteractive = false;", opening)
        self.assertIn("notice.CanFocus = false;", opening)
        self.assertIn("source.Parent.AddControl<dfLabel>();\n                notice.transform.localScale = source.transform.localScale;", opening)
        self.assertNotIn("AdditionalMenuElementsToClear", opening)
        self.assertNotRegex(opening, r"\b(?:ReturnToGameButton|BestiaryButton|OptionsButton|ExitToMainMenuButton)\.Text\s*=")
        self.assertIn("plugin.personalPauseNotice.IsVisible = false;", method_body("PersonalPauseHiddenPostfix"))

    def test_level_transition_releases_only_the_personal_override(self):
        reset = method_body("PersonalPauseLevelPrefix")
        for statement in ("if (plugin.personalPauseActive && GameUIRoot.Instance != null)",
                          "GameUIRoot.Instance.HidePauseMenu();"):
            self.assertIn(statement, reset)
        self.assertLess(reset.index("GameUIRoot.Instance.HidePauseMenu();"),
                        reset.index("ClearInputOverride(PersonalPauseSource);"))
        self.assertIn("plugin.personalPausePlayer.ClearInputOverride(PersonalPauseSource);", reset)
        for statement in ("plugin.personalPausePlayer = null;", "plugin.personalPauseActive = false;",
                          "plugin.personalPauseClosedFrame = -1;", "plugin.personalPauseNotice = null;"):
            self.assertIn(statement, reset)


if __name__ == "__main__":
    print("PERSONAL-PAUSE STATIC SOURCE ONLY: no compile, native execution or product acceptance.")
    unittest.main()
