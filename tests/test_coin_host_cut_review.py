"""Verify host-cut product execution, exact retry extraction and compiled mutants."""
import argparse
import json
from pathlib import Path
import re
import subprocess
import sys

from test_authored_audio_review import identity, verify, project
from test_recovery_durability_review import extraction, read_run
from review import COIN_HOST_CUT_SHAPES, coin_host_cut_state


def retry_extraction(directory, source):
    path = directory / "CoinRemoveResendProduct.cs.identity.json"
    manifest = json.loads(path.read_text(encoding="utf-8-sig"))
    for key in ("source", "extractor", "output"):
        verify(manifest[key])
    assert Path(manifest["source"]["path"]).resolve() == (source / "EtgMultiplayerCurrency.cs").resolve()
    with Path(manifest["source"]["path"]).open(encoding="utf-8-sig", newline="") as stream:
        text = stream.read().encode("utf-16-le")
    start, length = manifest["start"], manifest["length"]
    assert type(start) is int and type(length) is int and start >= 0 and length > 0
    span = text[start * 2:(start + length) * 2].decode("utf-16-le")
    assert "if (hosting && coinRemoveResends.Count > 0)" in span
    with Path(manifest["output"]["path"]).open(encoding="utf-8-sig", newline="") as stream:
        assert stream.read() == manifest["prefix"] + span + manifest["suffix"]
    return identity(path)


def mutations(result, out):
    paths = {Path(row["path"]).name: Path(row["path"]) for row in result["sources"]}
    transfer = paths["EtgMultiplayerCoinBaselineTransfer.cs"]
    product = paths["RecoveryProductMembers.cs"]
    retry = paths["CoinRemoveResendProduct.cs"]
    cut = "private bool TryAdvanceHostCoinCut("
    queue = "private void QueueCoinBaseline("
    native = "private void RegisterHostWorldCoin("
    announce = "private void HandleCoinAnnounce("
    removal = "private void HostAnnounceCoinRemoval("
    changes = [
        ("no-reclamation", transfer, cut, "coinTerminals.CompactBehindCut(frontier);", "",
         "requested-complete-cut-reclaims-terminal-capacity"),
        ("no-wire-cut", transfer, cut, "Array.Copy(BitConverter.GetBytes(frontier), 0, payload, 38, 4);", "",
         "complete-cut-installs-explicit-live-survivors"),
        ("only-requesting-peer", transfer, cut, "slot <= 3", "slot <= 1", "cut-queues-all-connected-peers"),
        ("ignore-grounded-revision", transfer, cut, "|| coin.revision != record.Revision", "",
         "invalid-complete-proof-0-cannot-reclaim"),
        ("ignore-grounded-floor", transfer, cut, "|| coin.floor != hostFloorCounter", "",
         "invalid-complete-proof-1-cannot-reclaim"),
        ("ignore-nonfinite-position", transfer, cut,
         "|| float.IsNaN(coin.position.x) || float.IsInfinity(coin.position.x)", "",
         "invalid-complete-proof-2-cannot-reclaim"),
        ("no-request-cut", transfer, queue, "TryAdvanceHostCoinCut();", "",
         "cut-supersedes-older-partial-snapshot-for-requesting-peer"),
        ("no-native-cut", product, native, "TryAdvanceHostCoinCut();", "",
         "native-admission-reclaims-before-allocation-peers-0"),
        ("no-announcement-cut", product, announce, "TryAdvanceHostCoinCut();", "",
         "announcement-admission-reclaims-before-allocation"),
        ("rebuild-removal-after-cut", retry, "private void ExecuteRemovalRetryBlock(",
         "BroadcastWorldPacket(resend.packet);",
         "BroadcastWorldPacket(BuildCoinRemove(pair.Key, coinTerminals.RevisionOf(pair.Key), 1));",
         "remove-retry-retains-authoritative-revision-after-cut"),
        ("zero-revision-removal", product, removal, "if (revision == 0u) return;", "",
         "retired-remove-without-receipt-cannot-publish-zero-revision"),
        ("native-id-wrap", product, native, "if (worldCoins.Count >= 1024 || nextCoinId == 0u)",
         "if (nextCoinId == 0u) nextCoinId = 1u;\n            if (worldCoins.Count >= 1024)",
         "native-id-exhaustion-never-wraps-or-replaces"),
        ("announcement-id-wrap", product, announce, "if (worldCoins.Count >= 1024 || nextCoinId == 0u)",
         "if (nextCoinId == 0u) nextCoinId = 1u;\n            if (worldCoins.Count >= 1024)",
         "announcement-id-exhaustion-never-wraps-or-replaces"),
        ("native-refusal-consumes-id", product, native, "coinTerminalCapacityHolds++;",
         "nextCoinId++; coinTerminalCapacityHolds++;", "native-refusal-does-not-consume-identity"),
        ("announcement-refusal-consumes-id", product, announce, "coinTerminalCapacityHolds++;",
         "nextCoinId++; coinTerminalCapacityHolds++;", "announcement-refusal-does-not-consume-identity"),
    ]
    rows = []
    for label, path, start, old, new, expected in changes:
        text = path.read_text(encoding="utf-8-sig")
        begin = text.index(start)
        finish = len(text) if path == retry else text.index("\n        }", begin) + 10
        body = text[begin:finish]
        assert body.count(old) == 1, (label, body.count(old))
        directory = out / label
        directory.mkdir()
        changed = directory / path.name
        changed.write_text(text[:begin] + body.replace(old, new) + text[finish:], encoding="utf-8")
        artifact = directory / "CoinHostCutMutation.exe"
        arguments = [line.strip().strip('"') for line in Path(result["response"]["path"]).read_text(
            encoding="utf-8-sig").splitlines()]
        assert arguments.count(str(path)) == 1
        arguments = [str(changed) if arg == str(path) else "-out:" + str(artifact)
                     if arg.startswith("-out:") else arg for arg in arguments]
        command = [result["compiler"]["path"], "-noconfig", *arguments]
        compiled = subprocess.run(command, capture_output=True, text=True, encoding="utf-8", check=False)
        compile_log = directory / "compile.log"
        compile_log.write_text(compiled.stdout + compiled.stderr, encoding="utf-8")
        assert compiled.returncode == 0, (label, compiled.stdout, compiled.stderr)
        run = subprocess.run([str(artifact)], capture_output=True, text=True, encoding="utf-8", check=False)
        log = directory / "tests.log"
        log.write_text(run.stdout + run.stderr, encoding="utf-8")
        cases = re.findall(r"^(PASS|FAIL) (\S+)", run.stdout, re.MULTILINE)
        failures = sum(state == "FAIL" for state, _ in cases)
        assert run.returncode == 1 and len(cases) == len({name for _, name in cases}) == 35, (
            label, run.stdout, run.stderr)
        assert ("FAIL", expected) in cases and f"SUMMARY checks=35 failures={failures}" in run.stdout, label
        rows.append({"label": label, "command": command, "compileExit": compiled.returncode,
                     "testCommand": [str(artifact)], "testExit": run.returncode, "expectedFailure": expected,
                     "failures": failures, "source": identity(changed), "artifact": identity(artifact),
                     "compileLog": identity(compile_log), "testLog": identity(log)})
    return rows


def main():
    parser = argparse.ArgumentParser()
    for name in ("before", "current", "before-run", "after-run", "build", "out"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    args.out.mkdir(parents=True, exist_ok=False)
    report = {"passed": False, "command": sys.argv, "nativeUnityExecution": False, "itemsClosed": 0}
    try:
        runs, states = [], []
        for directory, source, failures in ((args.before_run, args.before, 21), (args.after_run, args.current, 0)):
            result, cases = read_run(directory, 35, failures)
            provenance = extraction(directory, source)
            retry = retry_extraction(directory, source)
            for row in result["sources"]:
                name = Path(row["path"]).name
                if name.startswith("EtgMultiplayer"):
                    assert row["sha256"] == identity(source / name)["sha256"], name
            states.append(coin_host_cut_state({name: (source / name).read_text(encoding="utf-8-sig")
                                              for name in COIN_HOST_CUT_SHAPES}))
            runs.append({"result": identity(directory / "result.json"), "extraction": provenance,
                         "retryExtraction": retry, "cases": cases})
        assert states[0]["state"] == "original_host_capacity_without_cut"
        assert states[1]["state"] == "complete_host_cut_and_immutable_remove_retry_only"
        assert [name for _, name in runs[0]["cases"]] == [name for _, name in runs[1]["cases"]]
        before_result = json.loads((args.before_run / "result.json").read_text(encoding="utf-8-sig"))
        for name in ("runner", "compiler"):
            assert before_result[name]["sha256"] == result[name]["sha256"]
        for row in result["sources"]:
            if Path(row["path"]).parent == project / "tests":
                assert next(old["sha256"] for old in before_result["sources"]
                            if Path(old["path"]).name == Path(row["path"]).name) == row["sha256"]
        assert result["references"] == before_result["references"]
        build = json.loads(args.build.read_text(encoding="utf-8-sig"))
        assert build["compileExit"] == 0 and not build["nativeRuntime"]
        for row in build["sources"] + build["references"]:
            verify(row)
        for name in ("compiler", "runner", "response", "log", "artifact"):
            verify(build[name])
        assert {Path(row["path"]).resolve() for row in build["sources"]} == set((project / "src").glob("*.cs"))
        assert identity(args.before / "EtgMultiplayerProtocol.cs")["sha256"] == identity(
            args.current / "EtgMultiplayerProtocol.cs")["sha256"]
        report.update({"states": states, "runs": runs, "build": identity(args.build),
                       "sourceCount": len(build["sources"]), "checks": 35,
                       "beforeFailures": 21, "afterFailures": 0,
                       "productMutations": mutations(result, args.out),
                       "rule": identity(project / "tools/sync_audit/review.py"),
                       "helpers": [identity(project / "tests" / name) for name in (
                           "test_recovery_durability_review.py", "test_authored_audio_review.py")],
                       "verifier": identity(__file__), "protocol": 124, "protocolUnchanged": True,
                       "scope": states[1]["scope"], "comparisonBoundary":
                       "Same fixtures, protocol, compiler, references and 35 case identities. Actual host registration, "
                       "announcement, complete transfer/receiver and exact Roslyn TickCurrency removal retry statement. "
                       "Unity allocation, native pickup, transport delivery and journal I/O are fixture boundaries.",
                       "passed": True})
    except Exception as error:
        report["error"] = repr(error)
        raise
    finally:
        with (args.out / "result.json").open("x", encoding="utf-8") as stream:
            json.dump(report, stream, indent=2)
    print(json.dumps({"passed": True, "checks": 35, "beforeFailures": 21,
                      "productMutations": len(report["productMutations"]), "out": str(args.out)}))


if __name__ == "__main__":
    main()
