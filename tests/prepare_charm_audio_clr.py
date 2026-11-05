"""Prepare actual #537 audio sources with an existing fake-engine boundary."""

import argparse
import json
import subprocess
from pathlib import Path


def source(root, path, revision):
    if revision:
        return subprocess.run(
            ["git", "-C", str(root), "show", revision + ":" + path],
            check=True, capture_output=True, encoding="utf-8",
        ).stdout
    return (root / path).read_text(encoding="utf-8-sig")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repo", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--baseline", required=True)
    options = parser.parse_args()
    root = options.repo.resolve()
    output = options.out.resolve()
    fixture = source(root, "tests/AuthoredAudioCaptureTests.cs", None)
    fixture = fixture[:fixture.index("public static partial class AudioCaptureTests")]
    fixture = fixture.replace(
        "public class AIActor : UnityEngine.Component",
        "public class GameActor : UnityEngine.Component {}\npublic class AIActor : GameActor",
        1,
    )
    template = source(root, "tests/CharmAudioClrHarness.cs.txt", None)
    names = ["EtgMultiplayerAuthoredAudioCapture.cs", "EtgMultiplayerAuthoredAudioEmitterLease.cs",
             "EtgMultiplayerAuthoredAudioJournal.cs", "EtgMultiplayerEnemyScriptAudio.cs"]
    cases = {}
    for label, revision, mutation in [
        ("candidate", None, None),
        ("baseline", options.baseline, None),
        ("null-source", None, ("new CodeInstruction(OpCodes.Ldarg_1)", "new CodeInstruction(OpCodes.Ldnull)")),
        ("wrong-site", None, ("new CodeInstruction(OpCodes.Ldc_I4_3)", "new CodeInstruction(OpCodes.Ldc_I4_4)")),
    ]:
        directory = output / label
        directory.mkdir()
        for name in names:
            text = source(root, "src/" + name, revision)
            if mutation and name == "EtgMultiplayerEnemyScriptAudio.cs":
                if text.count(mutation[0]) != 1:
                    raise ValueError("Mutation site must occur once: " + label)
                text = text.replace(*mutation, 1)
            (directory / name).write_text(text, encoding="utf-8", newline="\n")
        (directory / "ExistingAudioBoundary.cs").write_text(fixture, encoding="utf-8", newline="\n")
        (directory / "CharmAudioClr.cs").write_text(template, encoding="utf-8", newline="\n")
        cases[label] = {"revision": revision or "working-tree", "mutation": label if mutation else None,
                        "completeProductFiles": names,
                        "boundary": "Existing fake-engine types; AIActor base changed to the real GameActor inheritance; no native method body or Harmony installation execution"}
    (output / "inputs.json").write_text(json.dumps(cases, indent=2) + "\n", encoding="utf-8")
    print("PREPARED four actual-source audio cases; no compiler or native execution")


if __name__ == "__main__":
    main()
