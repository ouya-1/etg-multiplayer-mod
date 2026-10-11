"""Offline tests for archival log analysis (no Unity/network/production changes)."""
import importlib.util
import json
from pathlib import Path
import tempfile
import unittest

TOOLS = Path(__file__).resolve().parents[1] / "tools"


def load(name):
    spec = importlib.util.spec_from_file_location(name, TOOLS / (name + ".py"))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


indexer = load("analyze_archived_logs")
summary = load("summarize_archived_logs")


class ArchiveAnalysisTests(unittest.TestCase):
    def test_raw_byte_accounting_bom_long_unicode_and_empty(self):
        with tempfile.TemporaryDirectory() as d:
            root = Path(d)
            folder = root / "etgm_logs(主机)"
            folder.mkdir()
            out = root / "out"
            out.mkdir()
            path = folder / "sample.log"
            content = "\ufeff12:00:00.000 Init 中文\r\n12:00:01.000 [diag] scene=ready, card=" + "重复" * 40000
            content += "\r\n12:00:02.000 FRAME-STATS frames=1 window=1 avgMs=16 p95Ms=16 maxMs=16\r\nstack\r\n"
            data = content.encode("utf8")
            path.write_bytes(data)
            result = indexer.scan(path, root, out)
            self.assertEqual(result["bytes"], len(data))
            self.assertEqual(result["lines"], 4)
            self.assertEqual(result["timestampedLines"], 3)
            self.assertEqual(sum(x["bytes"] for x in result["categories"]), len(data))
            self.assertEqual(path.read_bytes(), data)
            rows = json.loads((out / "host-sample-rows.json").read_text(encoding="utf8"))
            self.assertEqual(rows[0]["line"], 3)
            self.assertEqual(rows[0]["sceneAtLastDiag"], "ready")
            path.write_bytes(b"")
            result = indexer.scan(path, root, out)
            self.assertEqual(result["lines"], 0)
            self.assertEqual(result["bytes"], 0)
            self.assertIsNone(result["first"])

    def test_window_summary_not_frame_samples_missing_not_zero(self):
        def row(line, time, category, text, values):
            return {"line": line, "time": time, "category": category, "text": text, "values": values}
        rows = [row(1, "12:00:00.000", "FRAME-STATS", "FRAME-STATS", {"window": 4096, "frames": 5000, "avgMs": 10, "p95Ms": 20, "maxMs": 100}),
                row(2, "12:00:15.000", "FRAME-STATS", "FRAME-STATS", {"window": 4096, "frames": 6000, "avgMs": 20, "p95Ms": 30, "maxMs": 100}),
                row(3, "12:00:16.000", "LINK", "LINK link=Connected peers=1 rtt=- rxMs=10", {"rxMs": 10}),
                row(4, "12:00:21.000", "LINK", "LINK link=Listening peers=0", {}),
                row(5, "12:00:26.000", "LINK", "LINK link=Connected peers=1 rtt=41", {"rtt": 41})]
        result = summary.summarize(rows)
        self.assertEqual(result["windowCount"], 2)
        self.assertEqual(result["rollingWindowValues"]["avgMs"]["median"], 15)
        self.assertEqual(len(result["worstDistinctRollingMaxima"]), 1)
        self.assertEqual(result["worstDistinctRollingMaxima"][0]["line"], 1)
        self.assertEqual(result["linkSampleValues"]["rtt"]["n"], 1)
        self.assertEqual(result["linkSampleValues"]["rtt"]["min"], 41)
        self.assertEqual(len(result["linkTransitions"]), 3)
        self.assertIsNone(result["profileFieldMax"]["invalid"])
        clipped = summary.summarize(rows, "12:00:15", "12:00:17")
        self.assertEqual(clipped["windowCount"], 1)
        self.assertEqual(clipped["linkSampleValues"]["rtt"]["n"], 0)

    def test_statistics_empty_and_nearest_rank(self):
        self.assertEqual(summary.distribution([]), {"n": 0})
        result = summary.distribution(list(range(1, 101)))
        self.assertEqual(result["median"], 50.5)
        self.assertEqual(result["sampleP95"], 95)
        self.assertEqual(summary.seconds("01:02:03.250"), 3723.25)


if __name__ == "__main__":
    unittest.main()
