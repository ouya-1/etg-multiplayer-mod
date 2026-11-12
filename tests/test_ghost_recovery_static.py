from pathlib import Path
import re


ROOT = Path(__file__).resolve().parents[1]
FILES = {
    "Completion": (ROOT / "src/EtgMultiplayerRecoveryCompletion.cs").read_text(encoding="utf-8-sig"),
    "Lifecycle": (ROOT / "src/EtgMultiplayerLifecycle.cs").read_text(encoding="utf-8-sig"),
}


def method(source, name):
    found = re.search(r"(?ms)^        (?:public|private) [^\n]*\b" + name + r"\([^{}]*?\)[^{}]*\{.*?^        \}", source)
    assert found, f"method missing: {name}"
    return found.group()


def entry_exit_contract(files):
    entry = method(files["Lifecycle"], "ApplyCoopDowningNative")
    assert "player.IsGhost = true;" in entry
    assert "new PlayerController" not in entry
    restored = method(files["Lifecycle"], "RestoreCoopPlayerNative")
    for needle in ("if (player.IsGhost)", "player.IsGhost = false;", "ghostFormPlayer = null;"):
        assert needle in restored


def apply_contract(files):
    apply = method(files["Completion"], "ApplyClientRecoveryCompletion")
    for needle in ("bool hostDown = life.downed && life.deaths > life.revivedDeaths;",
                   "SetClientRecoveryHealth(completion, 0f);", "SetClientRecoveryArmor(completion, 0f);",
                   "bool heal = completion.health.IsDead && !hostDown && !life.downed\n"
                   "                && life.revivedDeaths >= completion.after.deaths;",
                   "if (!completion.downed || !ownsSnapshot || !player.IsGhost) ApplyCoopDowningNative(player, validate);",
                   "else if (heal || completion.downed || ownsSnapshot || player.IsGhost)"):
        assert needle in apply, needle
    assert "localDowned =" not in apply
    assert "new PlayerController" not in apply


def publish_contract(files):
    publish = method(files["Completion"], "PublishClientRecoveryCompletion")
    assert "localDowned = completion.nextDowned;" in publish
    assert "localLifePhase = completion.lifeBefore.phase;" in publish
    assert "localLifePhase = LifePhaseDowned;" not in publish
    assert "if (completion.restoredAlive || completion.lifeBefore.reason == LifeReasonFloorLoad)" in publish
    assert "localLifePhase = completion.lifeBefore.phase == LifePhaseAlive\n" \
           "                        ? LifePhaseAlive : LifePhaseRecovering;" in publish
    assert "localRecoveryStart = localLifePhase == LifePhaseAlive ? 0f : completion.completedAt;" in publish
    assert not re.search(r"\bcompletion\.life(?:Before)?\.(?:phase|reason)\s*=(?!=)", publish)


def preserved_guard_contract(files):
    completion = files["Completion"]
    current = method(completion, "RequireClientRecoveryCompletion")
    assert "&& localDowned == completion.downed && localLifePhase == completion.phase" in current
    assert "&& !settlementPending && !settlementFinalized" in current
    complete = method(completion, "CompleteClientRecoveryHandshake")
    assert "if (clientRecoveryCompletionActive || !ClientRecoveryHandshakeMatches(packet, source)) return;" in complete
    assert "PersistClientRecovery();" in complete


CHECKS = (entry_exit_contract, apply_contract, publish_contract, preserved_guard_contract)
MUTATIONS = (
    (entry_exit_contract, "Lifecycle", "player.IsGhost = true;", "player.IsGhost = false;"),
    (entry_exit_contract, "Lifecycle", "player.IsGhost = false;", "player.IsGhost = true;"),
    (apply_contract, "Completion", " || player.IsGhost)", ")"),
    (apply_contract, "Completion", " || !player.IsGhost) ApplyCoopDowningNative(player, validate);",
     ") ApplyCoopDowningNative(player, validate);"),
    (apply_contract, "Completion", " && life.revivedDeaths >= completion.after.deaths;", ";"),
    (apply_contract, "Completion", "life.downed && life.deaths > life.revivedDeaths", "life.downed"),
    (publish_contract, "Completion", "localLifePhase = completion.lifeBefore.phase;", "localLifePhase = LifePhaseDowned;"),
    (publish_contract, "Completion", "localLifePhase = completion.lifeBefore.phase;",
     "completion.lifeBefore.reason = LifeReasonRecovered; localLifePhase = completion.lifeBefore.phase;"),
    (publish_contract, "Completion", " == LifeReasonFloorLoad)", ")"),
    (publish_contract, "Completion", " == LifePhaseAlive ? 0f : completion.completedAt;",
     " == LifePhaseAlive ? completion.completedAt : completion.completedAt;"),
    (publish_contract, "Completion", " == LifePhaseAlive\n                        ? LifePhaseAlive : LifePhaseRecovering;",
     ";\n                    localLifePhase = LifePhaseRecovering;"),
    (preserved_guard_contract, "Completion", " && localDowned == completion.downed && localLifePhase == completion.phase", ""),
    (preserved_guard_contract, "Completion", "PersistClientRecovery();", ""),
)


if __name__ == "__main__":
    for check in CHECKS:
        check(FILES)
    for check, name, before, after in MUTATIONS:
        assert before in FILES[name], f"mutation target absent: {before}"
        changed = dict(FILES)
        changed[name] = changed[name].replace(before, after, 1)
        try:
            check(changed)
        except AssertionError:
            continue
        raise AssertionError(f"negative control not rejected: {check.__name__}")
    print(f"PASS ghost-recovery source contracts={len(CHECKS)}; in-memory source mutations rejected={len(MUTATIONS)}; runtime unverified")
