"""Read-only PE string references; not a native-storage isolation verifier."""

import argparse
import bisect
import hashlib
import json
import re
from pathlib import Path

import capstone
import pefile


def inspect(path, needles, windows=(), call_targets=()):
    data = path.read_bytes()
    digest = hashlib.sha256(data).hexdigest()
    pe = pefile.PE(data=data)
    if pe.FILE_HEADER.Machine != 0x8664:
        raise ValueError("Expected AMD64 PE")
    base = pe.OPTIONAL_HEADER.ImageBase
    strings = []
    for needle in needles:
        for encoding in ("ascii", "utf-16-le"):
            encoded = needle.encode(encoding)
            offset = 0
            while True:
                offset = data.find(encoded, offset)
                if offset < 0:
                    break
                strings.append({
                    "needle": needle, "encoding": encoding,
                    "offset": offset, "rva": pe.get_rva_from_offset(offset),
                    "references": [],
                })
                offset += len(encoded)
    targets = {}
    for record in strings:
        targets.setdefault(base + record["rva"], []).append(record)
    ranges = sorted(
        (entry.struct.BeginAddress, entry.struct.EndAddress)
        for entry in getattr(pe, "DIRECTORY_ENTRY_EXCEPTION", [])
    )
    starts = [start for start, _ in ranges]
    functions = {}
    calls = {hex(target): [] for target in call_targets}
    imports = {
        symbol.address: entry.dll.decode("ascii") + "!" +
        (symbol.name.decode("ascii") if symbol.name else f"ordinal:{symbol.ordinal}")
        for entry in getattr(pe, "DIRECTORY_ENTRY_IMPORT", [])
        for symbol in entry.imports
    }
    annotations = {}

    def annotate(pc, size, op, args):
        match = re.search(r"\[rip ([+-]) (0x[0-9a-f]+)\]", args)
        if not match:
            return
        target = pc + size + int(match[2], 16) * (1 if match[1] == "+" else -1)
        if target in imports:
            annotations[hex(pc - base)] = {"import": imports[target]}
            return
        if op != "lea" or target < base:
            return
        raw = pe.get_data(target - base, 256)
        if b"\0" not in raw:
            return
        text = raw.split(b"\0", 1)[0]
        if len(text) >= 3 and all(32 <= c < 127 for c in text):
            annotations[hex(pc - base)] = {
                "stringRva": hex(target - base), "ascii": text.decode("ascii")
            }

    decoder = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_64)
    decoder.skipdata = True
    for section in pe.sections:
        if not section.Characteristics & 0x20000000:
            continue
        for address, size, mnemonic, operands in decoder.disasm_lite(
            section.get_data(), base + section.VirtualAddress
        ):
            if mnemonic in ("call", "jmp") and operands.startswith("0x"):
                destination = hex(int(operands, 16) - base)
                if destination in calls:
                    calls[destination].append(hex(address - base))
            match = re.search(r"\[rip ([+-]) (0x[0-9a-f]+)\]", operands)
            if not match:
                continue
            displacement = int(match[2], 16) * (1 if match[1] == "+" else -1)
            target = address + size + displacement
            if target not in targets:
                continue
            rva = address - base
            index = bisect.bisect_right(starts, rva) - 1
            owner = None
            if index >= 0 and rva < ranges[index][1]:
                begin, end = ranges[index]
                owner = hex(begin)
                if owner not in functions:
                    functions[owner] = [
                        f"{pc-base:08X} {op} {args}"
                        for pc, _, op, args in decoder.disasm_lite(
                            pe.get_data(begin, end - begin), base + begin
                        )
                    ]
            for record in targets[target]:
                record["references"].append({
                    "rva": hex(rva), "instruction": f"{mnemonic} {operands}",
                    "unwindFunctionRva": owner,
                })
    if hashlib.sha256(path.read_bytes()).hexdigest() != digest:
        raise RuntimeError("Native input changed during inspection")
    disassembly = {}
    for start, length in windows:
        if start < 0 or length <= 0 or length > 0x10000:
            raise ValueError("Invalid bounded RVA window")
        code = pe.get_data(start, length)
        if len(code) != length:
            raise ValueError("Incomplete RVA window")
        disassembly[hex(start)] = []
        for pc, size, op, args in decoder.disasm_lite(code, base + start):
            disassembly[hex(start)].append(f"{pc-base:08X} {op} {args}")
            annotate(pc, size, op, args)
    return {
        "path": str(path), "sha256": digest, "length": len(data),
        "machine": "AMD64", "imageBase": hex(base),
        "strings": strings, "functions": functions, "windows": disassembly,
        "directCallsOrTailJumps": calls,
        "windowAnnotations": annotations,
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game-root", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--unity-window", action="append", default=[],
                        help="Bounded RVA:length, integers may use 0x prefix")
    parser.add_argument("--unity-call-target", action="append", default=[],
                        type=lambda value: int(value, 0))
    args = parser.parse_args()
    game = args.game_root.resolve(strict=True)
    output = args.output.resolve()
    build = Path(__file__).resolve().parents[1] / "build"
    if not output.is_relative_to(build.resolve()):
        raise ValueError("Output must remain inside the project's build directory")
    if output.exists():
        raise FileExistsError(output)
    windows = [tuple(int(n, 0) for n in value.split(":"))
               for value in args.unity_window]
    if any(len(window) != 2 for window in windows):
        raise ValueError("Expected RVA:length")
    results = [
        inspect(game / name, [
            "app.info", "PlayerPrefs", "Software\\", "Analytics",
            "%s/Unity/%s/Analytics", "CompanyName", "companyName",
        ], windows if name == "UnityPlayer.dll" else (),
                args.unity_call_target if name == "UnityPlayer.dll" else ())
        for name in ("EtG.exe", "UnityPlayer.dll")
    ]
    report = {
        "schema": 1, "nativeUnityExecution": False,
        "nativeStorageIsolationVerified": False, "sourceWrites": False,
        "limitations": [
            "Exact string-start RIP-relative references only; absence is not proof.",
            "Unwind ranges are function fragments, not a complete call graph.",
            "Does not prove initialization order, fallback paths or first-write safety.",
        ],
        "tools": {"capstone": capstone.__version__, "pefile": pefile.__version__},
        "inspectorSha256": hashlib.sha256(Path(__file__).read_bytes()).hexdigest(),
        "requestedUnityWindows": windows,
        "requestedUnityCallTargets": args.unity_call_target,
        "binaries": results,
    }
    output.parent.mkdir(parents=True, exist_ok=True)
    with output.open("x", encoding="utf-8") as stream:
        json.dump(report, stream, indent=2)
    print(output)
    for result in results:
        print(Path(result["path"]).name, "strings=", len(result["strings"]),
              "referencedFunctions=", len(result["functions"]))


if __name__ == "__main__":
    main()
