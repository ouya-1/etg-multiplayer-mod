"""Verify executable PowerShell entries and a real fresh-directory stage reuse."""
import argparse
import json
from pathlib import Path
import subprocess

from audit import digest, file_record, stable_id, write_json
from finalize import entry_commands
from pipeline import cached_stage_valid, checked_output, STAGES


def run(out, reused):
    inputs = json.loads((out / "inputs.json").read_text())
    project = Path(inputs["project"])
    checked_output(project, out)
    checked_output(project, reused)
    original = json.loads((out / "pipeline-manifest.json").read_text())["stages"]
    copied = json.loads((reused / "pipeline-manifest.json").read_text())["stages"]
    execution = json.loads((reused / "pipeline-execution.json").read_text())
    cecil = next(arg.removeprefix("-p:CecilPath=") for command in execution["commands"]
                 for arg in command["command"] if arg.startswith("-p:CecilPath="))
    entry = entry_commands(out, cecil)
    shell = r"C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe"
    parse = (
        "$tokens=$null\n$errors=$null\n"
        "$null=[System.Management.Automation.Language.Parser]::ParseInput("
        "[Console]::In.ReadToEnd(),[ref]$tokens,[ref]$errors)\n"
        "if($errors.Count){$errors | ConvertTo-Json -Depth 4; exit 1}\n"
        "'PowerShell entry syntax PASS'"
    )
    records = []
    for name, command, stdin in (
        ("syntax", parse, "\n".join(entry["reproduce"] + [entry["dependencyPreparation"]["withoutReuse"]])),
        ("query", entry["query"], None),
    ):
        argv = [shell, "-NoProfile", "-Command", command]
        result = subprocess.run(argv, cwd=project, input=stdin, text=True, capture_output=True, check=False)
        log = out / ("entry-" + name + ".log")
        log.write_text(result.stdout + result.stderr, encoding="utf-8")
        records.append({"command": argv, "stdin": stdin, "exitCode": result.returncode,
                        "log": file_record(log, "entry_validation_log")})
    checks = {stage: cached_stage_valid(reused, stage, copied.get(stage), original[stage]["key"])
              for stage in STAGES}
    passed = all(checks.values()) and all(record["exitCode"] == 0 for record in records)
    report = {"status": "PASS" if passed else "FAIL", "entryKey": stable_id(entry), "commands": records,
              "freshReuse": checks, "reuseOutput": str(reused),
              "reuseManifest": file_record(reused / "pipeline-manifest.json", "fresh_directory_reuse"),
              "helperCopied": digest(reused / "python-deps/typetreegeneratorapi/__init__.py")
                  if (reused / "python-deps/typetreegeneratorapi/__init__.py").exists() else
                  "helper identities verified by matching stage keys",
              "scope": "Offline syntax, actual bounded graph query and all copied stage hashes; no game or product execution."}
    write_json(out / "entry-validation.json", report)
    print(json.dumps({"status": report["status"], "freshReuse": checks}))
    return 0 if passed else 1


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--reuse-check", type=Path, required=True)
    args = parser.parse_args()
    raise SystemExit(run(args.out.resolve(), args.reuse_check.resolve()))
