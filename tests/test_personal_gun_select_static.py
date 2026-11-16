import re
import unittest
from pathlib import Path


PROJECT = Path(__file__).resolve().parents[1]


def method_body(source, name):
    pattern = (
        rf"^        (?:private|public) (?:static )?[^\n]+\b{re.escape(name)}\([^;]*?\)"
        rf"\s*\{{(?P<body>.*?)^        \}}"
    )
    match = re.search(pattern, source, re.MULTILINE | re.DOTALL)
    if match is None:
        raise AssertionError(f"Missing C# method: {name}")
    return match.group("body")


class PersonalGunSelectStaticTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.source = (PROJECT / "src" / "EtgMultiplayerPersonalGunSelect.cs").read_text(encoding="utf-8")
        cls.install = method_body(cls.source, "InstallPersonalGunSelectHooks")
        cls.transpiler = method_body(cls.source, "PersonalGunSelectTranspiler")
        cls.register = method_body(cls.source, "RegisterPersonalGunSelectTimeScale")
        cls.clear = method_body(cls.source, "ClearPersonalGunSelectTimeScale")

    def test_installs_on_iterator_move_next(self):
        menu = (PROJECT / "src/EtgMultiplayerMenu.cs").read_text(encoding="utf-8-sig")
        self.assertEqual(method_body(menu, "InstallNetworkMenuHooks").count("InstallPersonalGunSelectHooks(harmony);"), 1)
        self.assertRegex(
            self.install,
            r'AccessTools\.Method\(typeof\(GameUIRoot\), "HandleMetalGearGunSelect",\s*'
            r'new Type\[\] \{ typeof\(PlayerController\), typeof\(int\) \}\)',
        )
        self.assertIn("MethodInfo moveNext = AccessTools.EnumeratorMoveNext(routine);", self.install)
        self.assertRegex(
            self.install,
            r'harmony\.Patch\(moveNext,\s*transpiler: new HarmonyMethod\('
            r'typeof\(EtgMultiplayerPlugin\), "PersonalGunSelectTranspiler"\)\)',
        )
        self.assertRegex(
            self.install,
            r'harmony\.Patch\(moveNext,\s*transpiler: new HarmonyMethod\('
            r'typeof\(EtgMultiplayerPlugin\), "PersonalPauseInputTranspiler"\)\)',
        )
        self.assertEqual(self.source.count("harmony.Patch("), 2)
        self.assertNotIn("TriggerMetalGearGunSelect", self.source)
        self.assertNotIn("prefix:", self.source)

    def test_matches_exact_native_time_signatures(self):
        self.assertRegex(
            self.transpiler,
            r'MethodInfo register = AccessTools\.Method\(typeof\(BraveTime\), "RegisterTimeScaleMultiplier",\s*'
            r'new Type\[\] \{ typeof\(float\), typeof\(GameObject\) \}\)',
        )
        self.assertRegex(
            self.transpiler,
            r'MethodInfo clear = AccessTools\.Method\(typeof\(BraveTime\), "ClearMultiplier",\s*'
            r'new Type\[\] \{ typeof\(GameObject\) \}\)',
        )
        self.assertRegex(self.source, r"static void RegisterPersonalGunSelectTimeScale\(float multiplier, GameObject source\)")
        self.assertRegex(self.source, r"static void ClearPersonalGunSelectTimeScale\(GameObject source\)")

    def test_rewrites_only_call_operands(self):
        self.assertRegex(
            self.transpiler,
            r'AccessTools\.Method\(typeof\(EtgMultiplayerPlugin\), "RegisterPersonalGunSelectTimeScale"\)',
        )
        self.assertRegex(
            self.transpiler,
            r'AccessTools\.Method\(typeof\(EtgMultiplayerPlugin\), "ClearPersonalGunSelectTimeScale"\)',
        )
        self.assertRegex(self.transpiler, r"if \(instruction\.Calls\(register\)\)\s*instruction\.operand = personalRegister;")
        self.assertRegex(self.transpiler, r"else if \(instruction\.Calls\(clear\)\)\s*instruction\.operand = personalClear;")
        self.assertEqual(self.transpiler.count("instruction.operand ="), 2)
        self.assertIn("yield return instruction;", self.transpiler)
        self.assertNotIn("instruction.opcode =", self.transpiler)
        self.assertNotIn("instruction.labels", self.transpiler)
        self.assertNotIn("instruction.blocks", self.transpiler)
        self.assertNotIn("new CodeInstruction", self.transpiler)
        self.assertNotIn("0.05", self.source)

    def test_network_paths_return_before_native_time_writes(self):
        gate = r"if \(plugin != null && plugin\.sessionStarted\)"
        self.assertRegex(self.register, gate)
        self.assertIn("plugin.personalGunSelectSources.Add(source);", self.register)
        for body, native_call in (
            (self.register, "BraveTime.RegisterTimeScaleMultiplier(multiplier, source);"),
            (self.clear, "BraveTime.ClearMultiplier(source);"),
        ):
            with self.subTest(native_call=native_call):
                self.assertEqual(body.count(native_call), 1)
                self.assertLess(body.index("return;"), body.index(native_call))
        self.assertIn("plugin.personalGunSelectSources.Remove(source)", self.clear)
        self.assertNotIn("sessionStarted", self.clear)
        self.assertNotIn("HasManualPeer", self.clear)
        self.assertNotIn("hosting", self.clear)

    def test_readiness_inspects_world_without_only_the_active_network_wheel_lock(self):
        reconnect = (PROJECT / "src/EtgMultiplayerReconnect.cs").read_text(encoding="utf-8-sig")
        readiness = method_body(reconnect, "NativePlayerInputReady")
        for requirement in ("Instance.sessionStarted", "GameUIRoot.Instance.MetalGearActive",
                            "GameManager.Instance.PrimaryPlayer == player"):
            self.assertIn(requirement, readiness)
        self.assertIn('if (gunSelectLock) player.ClearInputOverride("metal gear");', readiness)
        self.assertIn('if (gunSelectLock) player.SetInputOverride("metal gear");', readiness)
        self.assertLess(readiness.index("if (gunSelectLock) player.ClearInputOverride"),
                        readiness.index("PlayerInputState input = player.CurrentInputState;"))
        self.assertGreater(readiness.index("if (gunSelectLock) player.SetInputOverride"),
                           readiness.index("finally"))
        self.assertIn("return onlyCutsceneLock || ReadinessPolicy.InputReady(", readiness)

    def test_notice_reuses_existing_overlay_without_total_clock_promise(self):
        network = self.register[:self.register.index("return;")]
        self.assertIn("plugin.SetSteamNotice(MenuText(", network)
        self.assertIn("联机选枪不提供慢动作，开菜单仍可能受伤。", network)
        self.assertNotIn("BraveTime.", network)

    def test_inputs_animation_and_unrelated_time_sources_stay_native(self):
        for forbidden in (
            "ClearAllMultipliers", "SetTimeScaleMultiplier", "Time.timeScale", "INVARIANT_DELTA_TIME",
            "SetInputOverride", "ClearInputOverride", "ChangeGun(", "DoQuickEquip(", "GunQuickEquipAction",
            "0.175", "StopCoroutine", "StartCoroutine", "SetPaused", "ProtocolRevision", "BroadcastWorldPacket",
        ):
            with self.subTest(forbidden=forbidden):
                self.assertNotIn(forbidden, self.source)


if __name__ == "__main__":
    unittest.main()
