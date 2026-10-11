import importlib.util
import json
import os
from pathlib import Path
import sys
import tempfile
import unittest

TOOLS = Path(__file__).resolve().parents[2] / "tools/sync_audit"
sys.path.insert(0, str(TOOLS))
spec = importlib.util.spec_from_file_location(
    "summary_under_test", os.environ.get("ETGM_AUDIT_SUMMARY_SOURCE", str(TOOLS / "finalize.py")))
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)


class SummaryTests(unittest.TestCase):
    def render(self, rows):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "findings.jsonl").write_text(
                "".join(json.dumps(r) + "\n" for r in rows), encoding="utf-8")
            return [json.loads(line) for line in module.finding_summary(root)]

    def finding(self, identity, status):
        return dict(id=identity, seedStatus=status, title="Current frozen evidence",
                    condition="Named source boundary only", verificationLevel="source_evidence",
                    notNativeAcceptance=True)

    def test_original_and_candidate_states_not_hardcoded(self):
        for identity in ("F07-recovery-reentry", "F08-clock-budget", "F16-weapon-presentation-gate"):
            for state in ("still_present_static_risk", "candidate_handled", "unrecognized"):
                row = self.finding(identity, state)
                self.assertEqual(self.render([row]), [row])

    def test_scope_and_exception_are_not_promoted(self):
        row = self.finding("F06-gameplay-transaction", "unconfirmed")
        row["condition"] = "Selected harmless definition does not prove harmful variants"
        self.assertEqual(self.render([row]), [row])
        del row["notNativeAcceptance"]
        with self.assertRaises(KeyError):
            self.render([row])

    def test_all_findings_sorted_without_sampling(self):
        data = [self.finding("F%02d" % i, "unconfirmed") for i in range(16, 0, -1)]
        self.assertEqual(self.render(data), list(reversed(data)))

    def test_missing_and_duplicate_findings_fail_closed(self):
        with self.assertRaises(ValueError):
            self.render([])
        row = self.finding("F01", "candidate_handled")
        with self.assertRaises(ValueError):
            self.render([row, row])


if __name__ == "__main__":
    unittest.main()
