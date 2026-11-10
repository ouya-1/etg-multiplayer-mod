import argparse
import json
import shutil
import subprocess
from pathlib import Path


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--repo", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--baseline", required=True)
    options = parser.parse_args()
    options.out.mkdir()
    product = ["EtgMultiplayerPressureDoorBindings.cs", "EtgMultiplayerPressureDoorWire.cs",
               "EtgMultiplayerPressureDoorContact.cs", "EtgMultiplayerPressureDoorState.cs"]
    boundary = ["PressureDoorBindingTests.cs", "PressureDoorStateTests.cs",
                "PressureDoorContactTests.cs", "PressurePlateTerminalTests.cs"]
    source = {name: (options.repo / "src" / name).read_text(encoding="utf-8-sig") for name in product}
    baseline = {name: subprocess.run(["git", "-C", str(options.repo), "show",
                options.baseline + ":src/" + name], capture_output=True, check=True).stdout.decode("utf-8-sig")
                for name in product}
    variants = {
        "wrong-frame": ("EtgMultiplayerPressureDoorState.cs", "clip.frames[clip.frames.Length - 1]", "clip.frames[0]"),
        "unconsumed-enter": ("EtgMultiplayerPressureDoorContact.cs", "plate == __instance) return false;", "plate == __instance) return true;"),
        "cut-local-clip": ("EtgMultiplayerPressureDoorState.cs", "if (((HashSet<GameObject>)PressureDepressors.GetValue(plate)).Count == 0)", "if (true)")
    }
    for label in ["candidate", "baseline"] + list(variants):
        directory = options.out / label
        directory.mkdir()
        selected = dict(baseline if label == "baseline" else source)
        if label in variants:
            filename, original, replacement = variants[label]
            if selected[filename].count(original) != 1:
                raise ValueError("Mutation target not unique: " + label)
            selected[filename] = selected[filename].replace(original, replacement)
        for filename, text in selected.items():
            (directory / filename).write_text(text, encoding="utf-8", newline="\n")
        for filename in boundary:
            shutil.copyfile(options.repo / "tests" / filename, directory / filename)
    (options.out / "inputs.json").write_text(json.dumps({
        "source": str(options.repo / "src"), "baseline": options.baseline,
        "completeProductFiles": product, "boundaryFiles": boundary,
        "labels": ["candidate", "baseline"] + list(variants),
        "limits": "Whole selected product sources; engine, Harmony installation, room admission and native collision are test doubles."
    }, ensure_ascii=False, indent=2), encoding="utf-8")


if __name__ == "__main__":
    main()
