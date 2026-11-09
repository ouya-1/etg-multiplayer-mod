from pathlib import Path
import re
import unittest


ROOT = Path(__file__).resolve().parents[1]


class FullRunExitRetentionWiringTests(unittest.TestCase):
    def setUp(self):
        self.fullrun = (ROOT / "tests/RealPlayFullRun.cs").read_text(encoding="utf-8-sig")
        self.route = self.fullrun.split("private IEnumerator WalkFullRunBossExitRoute(", 1)[1].split(
            "private static string FullRunBodyState(", 1)[0]

    def test_release_follows_actual_arrival_and_stops_live_observation_first(self):
        release = self.route.index("exit.source = null;")
        for prerequisite in ("bool arrived = FullRunBossExitArrived(", "Check(arrived,", 'exit.status = "PASS";',
                             "fullRunBossExit = null;"):
            self.assertLess(self.route.index(prerequisite), release)
        self.assertLess(release, self.route.rindex("WriteFullRunBossExits();"))

    def test_only_finished_non_bossrush_world_references_are_released(self):
        release = re.search(r"if \(!FullRunBossRush\)\s*\{([^}]+)\}", self.route)
        self.assertIsNotNone(release)
        self.assertEqual(re.findall(r"exit\.(\w+) = null;", release[1]), ["source", "target", "data"])
        self.assertEqual(self.route.count("exit.source = null;"), 1)
        self.assertNotIn("fullRunBossExits.Clear(", self.route)
        self.assertNotIn("fullRunBossExits.Remove", self.route)

    def test_receipt_and_mainline_finalization_do_not_consume_released_references(self):
        for name in ("WriteFullRunBossExits", "FinishFullRunBossExits"):
            method = re.search(r"(?ms)^    private [^\n]*\b" + name + r"\([^)]*\).*?^    \}", self.fullrun)[0]
            self.assertIsNone(re.search(r"exit\.(source|target|data)\b", method))
            self.assertIn("exit.sourceName", method)
            self.assertIn("exit.status", method)

    def test_bossrush_retains_its_existing_room_identity_consumer(self):
        source = (ROOT / "tests/RealPlayBossRush.cs").read_text(encoding="utf-8-sig")
        self.assertIn("FullRunRushRoomKey(exit.floor, exit.source)", source)
        self.assertIn("if (!FullRunBossRush)", self.route)
        self.assertNotIn("ApplyDamage", self.route)
        self.assertNotIn("GC.Collect", self.route)


if __name__ == "__main__":
    unittest.main()
