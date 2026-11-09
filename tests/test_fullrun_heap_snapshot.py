from pathlib import Path
import unittest


ROOT = Path(__file__).resolve().parents[1]


class FullRunHeapSnapshotWiringTests(unittest.TestCase):
    def test_snapshot_window_is_opt_in_after_final_boss_before_ending(self):
        source = (ROOT / "tests/RealPlayCombat.cs").read_text(encoding="utf-8-sig")
        branch = source.split("if (FullRunMode && floor == floorCount)", 1)[1].split("if (floor < floorCount)", 1)[0]
        self.assertIn('Environment.GetEnvironmentVariable("ETGM_NATIVE_HEAP_SNAPSHOT") == "1"', branch)
        self.assertLess(source.index("combatFloors++;"), source.index("string snapshotFrameArgument ="))
        self.assertLess(branch.index("RealPlayNativeGc.Close();"), branch.index("RunFullRunEnding(boss)"))
        self.assertNotIn("ReleaseCombatInput();", branch)
        self.assertIn("CombatTrigger(false);", branch)
        self.assertNotIn("combatActive = false", branch)
        self.assertIn('Barrier("fullrun-heap-window-ready")', branch)
        self.assertIn('GetProperty("IsClient", Hidden).GetGetMethod(true)', branch)
        self.assertIn('passiveClientState = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), mod, clientGetter);', branch)
        self.assertLess(branch.index("passiveClientState ="), branch.index("ReadFrameTimingPairState()"))

    def test_snapshot_and_output_are_outside_continuous_buffered_window(self):
        source = (ROOT / "tests/RealPlayCombat.cs").read_text(encoding="utf-8-sig")
        branch = source.split("string snapshotFrameArgument =", 1)[1].split("yield return RunFullRunEnding(boss);", 1)[0]
        self.assertIn('Arg("-etgm-fullrun-heap-frames")', branch)
        self.assertIn("string.IsNullOrEmpty(snapshotFrameArgument) ? 3120", branch)
        self.assertIn("int.Parse(snapshotFrameArgument, CultureInfo.InvariantCulture)", branch)
        self.assertIn("pairFrameTimingSamples = new FrameTimingSample[snapshotFrames];", branch)
        self.assertIn("pairFrameTimingFirstFrame = Time.frameCount + 1;", branch)
        self.assertIn("lastFrame = pairFrameTimingFirstFrame + snapshotFrames - 1", branch)
        self.assertIn('scenario = "FullRunPostBossIdle"', branch)
        self.assertIn("while (Time.frameCount <= snapshotWindow.lastFrame) yield return null;", branch)
        self.assertLess(branch.index("snapshotWindow.endTicks ="), branch.index("RealPlayNativeGc.Close();"))
        self.assertLess(branch.index('"fullrun-heap-end.json"'), branch.index("RealPlayNativeGc.Close();"))
        self.assertLess(branch.index("RealPlayNativeGc.Close();"), branch.index("FlushFrameTimingBuffer();"))
        self.assertIn('"fullrun-heap-after-snapshot.json"', branch)
        self.assertEqual(branch.count("RealPlayNativeGc.Begin();"), 1)
        self.assertEqual(branch.count("RealPlayNativeGc.Close();"), 1)
        self.assertEqual(branch.count("FlushFrameTimingBuffer();"), 1)
        self.assertNotIn('"frame-timing-pair.json"', branch)
        for prohibited in ("LoadNextLevel", "WarpToPoint", "ForceKill", "ApplyDamage", "ApplyHealing"):
            self.assertNotIn(prohibited, branch)

    def test_fullrun_late_anchor_reuses_frame_clock_and_runner_records_request(self):
        source = (ROOT / "tests/RealPlayProbe.cs").read_text(encoding="utf-8-sig")
        branch = source.split("private void LateUpdate()", 1)[1].split("private double RecordFrameTiming", 1)[0]
        self.assertLess(branch.index("LatePassiveClient();"), branch.index("RealPlayNativeGc.LateStart(tick);"))
        self.assertLess(branch.index("long tick = System.Diagnostics.Stopwatch.GetTimestamp();"),
                        branch.index("RealPlayNativeGc.LateStart(tick);"))
        self.assertLess(branch.index("RealPlayNativeGc.LateStart(tick);"), branch.index("RecordFrameTiming(tick, gc0)"))
        self.assertIn("RealPlayNativeGc.LateEnd();", branch)
        runner = (ROOT / "tests/run_real_play_probe.ps1").read_text(encoding="utf-8-sig")
        self.assertIn("nativeHeapSnapshotRequested=($env:ETGM_NATIVE_HEAP_SNAPSHOT -eq '1')", runner)


if __name__ == "__main__":
    unittest.main()
