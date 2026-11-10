import re
import unittest
from pathlib import Path


PROJECT = Path(__file__).resolve().parents[1]


def method_body(source, name):
    match = re.search(
        rf"^        (?:private|public) (?:static )?[^\n]+\b{re.escape(name)}\([^;]*?\)"
        rf"\s*\{{(?P<body>.*?)^        \}}",
        source,
        re.MULTILINE | re.DOTALL,
    )
    if match is None:
        raise AssertionError(f"Missing C# method: {name}")
    return match.group("body")


class PersonalChallengeRevealStaticTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.source = (PROJECT / "src/EtgMultiplayerChallengeReveal.cs").read_text(encoding="utf-8")
        cls.install = method_body(cls.source, "InstallPersonalChallengeRevealHooks")
        cls.transpiler = method_body(cls.source, "PersonalChallengeRevealTranspiler")

    def test_installs_only_on_reveal_iterator(self):
        rooms = (PROJECT / "src/EtgMultiplayerRooms.cs").read_text(encoding="utf-8-sig")
        self.assertEqual(method_body(rooms, "InstallNetworkRoomHooks").count("InstallPersonalChallengeRevealHooks(harmony);"), 1)
        self.assertIn('AccessTools.Method(typeof(ChallengeManager), "HandleNewChallengeAnnouncements")', self.install)
        self.assertIn("AccessTools.EnumeratorMoveNext(routine)", self.install)
        self.assertRegex(self.install, r'harmony\.Patch\(moveNext,\s*transpiler: new HarmonyMethod\(typeof\(EtgMultiplayerPlugin\), "PersonalChallengeRevealTranspiler"\)\)')
        self.assertEqual(self.source.count("harmony.Patch("), 1)

    def test_matches_exact_time_call_signatures(self):
        self.assertRegex(self.transpiler, r'AccessTools\.Method\(typeof\(BraveTime\), "RegisterTimeScaleMultiplier",\s*new Type\[\] \{ typeof\(float\), typeof\(GameObject\) \}\)')
        self.assertRegex(self.transpiler, r'AccessTools\.Method\(typeof\(BraveTime\), "ClearMultiplier",\s*new Type\[\] \{ typeof\(GameObject\) \}\)')
        self.assertIn("static void RegisterPersonalChallengeRevealTimeScale(float multiplier, GameObject source)", self.source)
        self.assertIn("static void ClearPersonalChallengeRevealTimeScale(GameObject source)", self.source)

    def test_only_rewrites_call_operands(self):
        self.assertIn('AccessTools.Method(typeof(EtgMultiplayerPlugin), "RegisterPersonalChallengeRevealTimeScale")', self.transpiler)
        self.assertIn('AccessTools.Method(typeof(EtgMultiplayerPlugin), "ClearPersonalChallengeRevealTimeScale")', self.transpiler)
        self.assertRegex(self.transpiler, r"if \(instruction\.Calls\(register\)\)\s*instruction\.operand = personalRegister;")
        self.assertRegex(self.transpiler, r"else if \(instruction\.Calls\(clear\)\)\s*instruction\.operand = personalClear;")
        self.assertEqual(self.transpiler.count("instruction.operand ="), 2)
        self.assertIn("yield return instruction;", self.transpiler)
        for forbidden in ("instruction.opcode =", "instruction.labels", "instruction.blocks", "new CodeInstruction"):
            self.assertNotIn(forbidden, self.transpiler)

    def test_network_noop_and_offline_native_arguments(self):
        for name, native_call in (
            ("RegisterPersonalChallengeRevealTimeScale", "BraveTime.RegisterTimeScaleMultiplier(multiplier, source);"),
            ("ClearPersonalChallengeRevealTimeScale", "BraveTime.ClearMultiplier(source);"),
        ):
            with self.subTest(method=name):
                body = method_body(self.source, name)
                self.assertEqual(
                    re.sub(r"\s+", " ", body).strip(),
                    "EtgMultiplayerPlugin plugin = Instance; if (plugin == null || !plugin.sessionStarted) " + native_call,
                )

    def test_leaves_ui_options_and_unrelated_clock_sources_native(self):
        for forbidden in (
            "ClearAllMultipliers", "SetTimeScaleMultiplier", "Time.timeScale", "INVARIANT_DELTA_TIME",
            "SLOW_TIME_ON_CHALLENGE_MODE_REVEAL", "IsPaused", "SetPaused", "StopCoroutine", "StartCoroutine",
            "TriggerNewChallenges", "CleanupChallenges", "PrimaryPlayer", "DodgeRoll", "dfLabel", "AkSoundEngine",
            "prefix:", "postfix:", "ProtocolRevision", "BroadcastWorldPacket", "HashSet", "Dictionary", "try", "catch",
        ):
            with self.subTest(forbidden=forbidden):
                self.assertNotIn(forbidden, self.source)

    def test_adds_no_state_or_cleanup_path(self):
        self.assertEqual(self.source.count("private void "), 1)
        self.assertEqual(self.source.count("private static void "), 2)
        self.assertEqual(self.source.count("public static IEnumerable<CodeInstruction> "), 1)
        self.assertNotRegex(self.source, re.compile(r"^        (?:private|public) [^\n(]+;", re.MULTILINE))


if __name__ == "__main__":
    unittest.main()
