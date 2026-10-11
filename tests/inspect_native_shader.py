"""Read-only Unity shader evidence. Install UnityPy outside the game files."""
import argparse
import ctypes
import hashlib
import importlib.metadata
import json
import os
from pathlib import Path
import struct

import UnityPy
from UnityPy.export.ShaderConverter import ShaderProgram
from UnityPy.helpers import CompressionHelper
from UnityPy.streams import EndianBinaryReader


def disassemble_dxbc(code):
    start = code.find(b"DXBC")
    if start < 0 or len(code) - start < 32:
        raise ValueError("Missing DXBC container")
    size, chunks = struct.unpack_from("<II", code, start + 24)
    if size < 32 + 4 * chunks or start + size > len(code):
        raise ValueError("Invalid DXBC container length")
    for index in range(chunks):
        offset = struct.unpack_from("<I", code, start + 32 + 4 * index)[0]
        if offset < 32 + 4 * chunks or offset + 8 > size:
            raise ValueError("Invalid DXBC chunk offset")
        length = struct.unpack_from("<I", code, start + offset + 4)[0]
        if offset + 8 + length > size:
            raise ValueError("Invalid DXBC chunk length")
    container = code[start:start + size]
    compiler = ctypes.WinDLL(str(Path(os.environ["SystemRoot"]) / "System32" / "d3dcompiler_47.dll"))
    function = compiler.D3DDisassemble
    function.argtypes = [ctypes.c_void_p, ctypes.c_size_t, ctypes.c_uint,
                         ctypes.c_char_p, ctypes.POINTER(ctypes.c_void_p)]
    function.restype = ctypes.c_long
    blob = ctypes.c_void_p()
    data = ctypes.create_string_buffer(container)
    status = function(data, len(container), 0, None, ctypes.byref(blob))
    if status < 0 or not blob.value:
        raise RuntimeError("D3DDisassemble failed: " + hex(status & 0xffffffff))
    table = ctypes.cast(blob, ctypes.POINTER(ctypes.POINTER(ctypes.c_void_p))).contents
    release = ctypes.WINFUNCTYPE(ctypes.c_ulong, ctypes.c_void_p)(table[2])
    try:
        pointer = ctypes.WINFUNCTYPE(ctypes.c_void_p, ctypes.c_void_p)(table[3])(blob)
        length = ctypes.WINFUNCTYPE(ctypes.c_size_t, ctypes.c_void_p)(table[4])(blob)
        text = ctypes.string_at(pointer, length).rstrip(b"\0").decode("utf-8")
        return container, text
    finally:
        release(blob)


def export_dxbc(shader, output, stem):
    result = []
    for platform, value in enumerate(shader.platforms):
        # Unity's platform enum 4 is D3D11; subprogram kind still selects the stage.
        if value != 4:
            continue
        offset = shader.offsets[platform]
        size = shader.compressedLengths[platform]
        uncompressed = shader.decompressedLengths[platform]
        if isinstance(offset, list) or isinstance(size, list) or isinstance(uncompressed, list):
            raise ValueError("Segmented shader blobs require a separate format reader")
        raw = CompressionHelper.decompress_lz4(bytes(shader.compressedBlob)[offset:offset + size], uncompressed)
        program = ShaderProgram(EndianBinaryReader(raw, endian="<"), shader.object_reader.version)
        for index, subprogram in enumerate(program.m_SubPrograms):
            container, text = disassemble_dxbc(subprogram.m_ProgramCode)
            name = stem + "-d3d11-" + str(index)
            (output / (name + ".dxbc")).write_bytes(container)
            (output / (name + ".asm")).write_text(text, encoding="utf-8")
            result.append({"index": index, "kind": subprogram.m_ProgramType.name,
                           "keywords": subprogram.m_Keywords,
                           "sha256": hashlib.sha256(container).hexdigest(),
                           "bytecode": name + ".dxbc", "disassembly": name + ".asm"})
    if not result:
        raise ValueError("No D3D11 subprograms found")
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--shader", required=True)
    parser.add_argument("--dxbc", action="store_true")
    parser.add_argument("assets", type=Path, nargs="+")
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=False)
    report = {
        "schema": 1,
        "unityPy": importlib.metadata.version("UnityPy"),
        "shader": args.shader,
        "inputs": [],
        "matches": [],
        "errors": [],
    }
    for path in args.assets:
        with path.open("rb") as stream:
            digest = hashlib.file_digest(stream, "sha256").hexdigest()
        report["inputs"].append({
            "path": str(path.resolve()),
            "sha256": digest,
        })
        environment = UnityPy.load(str(path))
        for obj in environment.objects:
            if obj.type.name != "Shader":
                continue
            try:
                data = obj.read()
                name = data.m_ParsedForm.m_Name
                if name != args.shader:
                    continue
                stem = "shader-" + str(len(report["matches"]))
                tree_file = stem + ".json"
                (args.output / tree_file).write_text(
                    json.dumps(obj.read_typetree(), ensure_ascii=True, indent=2),
                    encoding="utf-8",
                )
                match = {"asset": str(path.resolve()), "pathId": obj.path_id,
                         "name": name, "tree": tree_file}
                report["matches"].append(match)
                if args.dxbc:
                    match["d3d11"] = export_dxbc(data, args.output, stem)
                try:
                    text_file = stem + ".shader"
                    (args.output / text_file).write_text(data.export(), encoding="utf-8")
                    match["export"] = text_file
                except Exception as error:
                    match["exportError"] = repr(error)
            except Exception as error:
                report["errors"].append({
                    "asset": str(path.resolve()), "pathId": obj.path_id, "error": repr(error)
                })
    (args.output / "report.json").write_text(
        json.dumps(report, ensure_ascii=True, indent=2), encoding="utf-8"
    )
    print(json.dumps(report, ensure_ascii=True, indent=2))
    return 0 if report["matches"] and not report["errors"] else 1


if __name__ == "__main__":
    raise SystemExit(main())
