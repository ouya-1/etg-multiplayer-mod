"""Source-review classifier regression, explicitly not product execution."""
import argparse
import json
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools" / "sync_audit"))
from review import implementation_states

parser = argparse.ArgumentParser()
parser.add_argument("--before", type=Path, required=True)
parser.add_argument("--current", type=Path, required=True)
args = parser.parse_args()
before = args.before.read_text(encoding="utf-8-sig")
current = args.current.read_text(encoding="utf-8-sig")
old = implementation_states(before)
new = implementation_states(current)
assert old["recovery"] == "original_defect_shape", old
assert old["clock"] == "original_apply_clock_shape", old
assert old["enemyDisplay"] == "original_future_stamp_shape", old
assert new["recovery"] == new["clock"] == "candidate_handled", new
assert new["enemyDisplay"] == "candidate_handled", new
mutations = [
    ("if (recoveryReadiness.Stage == RecoveryStage.LoadingFloor)", "recovery"),
    ("baseline.OriginBinding == localOriginBinding", "recovery"),
    ("baseline.WireSessionId == wireSessionId && baseline.SessionEpoch == sessionEpoch", "recovery"),
    ("RecoveryBaseline baseline = recoveryReadiness.Current;", "recovery"),
    ("st.lastPacket = arrivalTime;", "clock"),
    ("st.history.Add(s.x, s.y, arrivalTime, s.seq);", "clock"),
    ("pose.receivedAt = arrivalTime;", "clock"),
    ("Vector3 target = InterpEnemyHistory(st, interval);", "enemyDisplay"),
    ("state.history != null && state.history.Count >= 3", "enemyDisplay"),
    ("state.history.TrySampleFromAge(Time.unscaledTime - state.lastPacket,", "enemyDisplay"),
    ("return InterpEntityHistory(state.history, state.prev, state.net, state.lastPacket, interval);", "enemyDisplay"),
]
for text, group in mutations:
    assert current.count(text) == 1, text
    state = implementation_states(current.replace(text, "/* removed by classifier test */"))
    assert state[group] == "unrecognized", (text, state)
assert implementation_states(before + current)["recovery"] == "original_defect_shape"
assert implementation_states(before + current)["clock"] == "original_apply_clock_shape"
assert implementation_states(before + current)["enemyDisplay"] == "original_future_stamp_shape"
assert new["verificationCeiling"] == "source_evidence"
print(json.dumps({"before": old, "current": new, "mutations": len(mutations),
                  "productExecution": False, "passed": True}, sort_keys=True))
