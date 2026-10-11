"""Lossless, content-addressed retention of superseded audit text.

This module never deletes input files. The PowerShell coordinator owns deletion.
Recipes reconstruct original bytes, not regenerated or normalized JSON.
"""
import argparse
import hashlib
import json
from pathlib import Path
import re
import zlib

MIN_CHUNK = 256 * 1024
MAX_CHUNK = 2 * 1024 * 1024
HEX = re.compile(r"[0-9a-f]{64}")


def digest(path):
    with Path(path).open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def fresh_json(path, value):
    with Path(path).open("x", encoding="utf-8", newline="\n") as stream:
        json.dump(value, stream, ensure_ascii=True, separators=(",", ":"))
        stream.write("\n")


def chunks(path):
    # Content-based newline anchors resynchronize after inserted/deleted records.
    # read limits also bound memory for single-line JSON and malformed inputs.
    block = bytearray()
    with Path(path).open("rb") as stream:
        while line := stream.readline(MAX_CHUNK - len(block)):
            block.extend(line)
            if len(block) >= MAX_CHUNK or (
                len(block) >= MIN_CHUNK and zlib.crc32(line) & 127 == 0):
                yield bytes(block)
                block.clear()
        if block:
            yield bytes(block)


def chunk_path(store, key):
    if not isinstance(key, str) or not HEX.fullmatch(key):
        raise ValueError("Invalid chunk identity")
    path = store / "chunks" / key[:2] / key
    for ancestor in (store, store / "chunks", path.parent, path):
        if ancestor.is_symlink() or ancestor.is_junction():
            raise ValueError("Reparse point in content store")
    return path


def reconstruct(recipe, store, output=None):
    if recipe["format"] not in ("audit-content-v1", "audit-content-v2"):
        raise ValueError("Unsupported recipe")
    total = 0
    result = hashlib.sha256()
    for key, size in recipe["chunks"]:
        if not isinstance(size, int) or not 0 < size <= MAX_CHUNK:
            raise ValueError("Invalid chunk size")
        data = chunk_path(store, key).read_bytes()
        if recipe["format"] == "audit-content-v2":
            try:
                decoder = zlib.decompressobj()
                data = decoder.decompress(data, MAX_CHUNK + 1)
                if not decoder.eof or decoder.unused_data or len(data) > MAX_CHUNK:
                    raise ValueError("Invalid compressed chunk")
            except zlib.error as error:
                raise ValueError("Corrupt chunk: " + key) from error
        if len(data) != size or hashlib.sha256(data).hexdigest() != key:
            raise ValueError("Corrupt chunk: " + key)
        total += size
        result.update(data)
        if output is not None:
            output.write(data)
    if total != recipe["size"] or result.hexdigest() != recipe["sha256"]:
        raise ValueError("Reconstructed file does not match original")
    return total


def retain_blocks(blocks, path, expected, store):
    records = []
    total = added = 0
    original = hashlib.sha256()
    for data in blocks:
        original.update(data)
        total += len(data)
        key = hashlib.sha256(data).hexdigest()
        target = chunk_path(store, key)
        target.parent.mkdir(parents=True, exist_ok=True)
        if target.exists():
            try:
                old = zlib.decompress(target.read_bytes())
            except zlib.error as error:
                raise ValueError("Existing chunk is corrupt: " + key) from error
            if len(old) != len(data) or hashlib.sha256(old).hexdigest() != key:
                raise ValueError("Existing chunk is corrupt: " + key)
        else:
            packed = zlib.compress(data, 1)
            with target.open("xb") as stream:
                stream.write(packed)
            added += len(packed)
        records.append([key, len(data)])
    if original.hexdigest() != expected.lower():
        raise ValueError("Input identity drift: " + str(path))
    recipe = dict(format="audit-content-v2", path=str(path), size=total,
                  sha256=original.hexdigest(), chunks=records)
    reconstruct(recipe, store)
    return recipe, added


def retain(path, expected, store):
    return retain_blocks(chunks(path), path, expected, store)


def migrate(args):
    old = json.loads(args.migrate.read_text(encoding="utf-8-sig"))
    source_store = Path(old["store"])
    out = args.migrate.parent / "compressed-migration"
    out.mkdir()
    rows = []
    added = 0
    for index, row in enumerate(old["removals"]):
        recipe = json.loads(Path(row["recipe"]).read_text(encoding="utf-8"))
        reconstruct(recipe, source_store)
        blocks = (chunk_path(source_store, key).read_bytes() for key, _ in recipe["chunks"])
        packed, size = retain_blocks(blocks, recipe["path"], recipe["sha256"], args.store)
        target = out / f"{index:04d}.json"
        fresh_json(target, packed)
        reconstruct(json.loads(target.read_text(encoding="utf-8")), args.store)
        rows.append(dict(path=recipe["path"], sha256=recipe["sha256"], size=recipe["size"],
                         recipe=str(target), recipeSha256=digest(target)))
        added += size
    fresh_json(out / "result.json", dict(status="PASS", store=str(args.store),
               previousPlan=str(args.migrate), previousPlanSha256=digest(args.migrate),
               helperSha256=digest(__file__), removals=rows, newChunkBytes=added,
               boundary="v1 chunks can be restored by decompressing v2 chunks with the "
                        "same raw SHA256 names. Original historical bytes are unchanged."))
    print(json.dumps(dict(status="PASS", out=str(out), newChunkBytes=added)), flush=True)


def prepare(args):
    spec = json.loads(args.prepare.read_text(encoding="utf-8-sig"))
    store = args.store.resolve()
    store.mkdir(parents=True, exist_ok=True)
    out = args.prepare.parent
    recipes = out / "recipes"
    recipes.mkdir()
    rows = []
    added = 0
    for index, row in enumerate(spec["candidates"]):
        path = Path(row["path"])
        recipe, new_bytes = retain(path, row["sha256"], store)
        if recipe["size"] != row["size"]:
            raise ValueError("Input size drift: " + str(path))
        target = recipes / f"{index:04d}.json"
        fresh_json(target, recipe)
        # Verify the actual persisted recipe, not only the in-memory object.
        reconstruct(json.loads(target.read_text(encoding="utf-8")), store)
        rows.append(dict(row, recipe=str(target), recipeSha256=digest(target)))
        added += new_bytes
        print(json.dumps(dict(verified=index + 1, total=len(spec["candidates"]),
                              path=str(path), newBytes=new_bytes)), flush=True)
    plan = dict(format="audit-retention-v1", store=str(store), removals=rows,
                addedLogicalBytes=added, protected=spec["protected"],
                keepAudits=spec["keepAudits"], scripts=spec["scripts"],
                boundary="Restore recipes into fresh scratch before historical replay. "
                         "Do not alter historical manifests or delete chunks.")
    fresh_json(out / "plan.json", plan)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--store", type=Path, required=True)
    modes = parser.add_mutually_exclusive_group(required=True)
    modes.add_argument("--prepare", type=Path)
    modes.add_argument("--verify", type=Path)
    modes.add_argument("--restore", type=Path)
    modes.add_argument("--migrate", type=Path)
    parser.add_argument("--out", type=Path)
    args = parser.parse_args()
    if args.prepare:
        prepare(args)
        return
    if args.migrate:
        migrate(args)
        return
    recipe = json.loads((args.verify or args.restore).read_text(encoding="utf-8"))
    if args.verify:
        print(json.dumps(dict(status="PASS", bytes=reconstruct(recipe, args.store))))
        return
    # Restore only to a new scratch directory in this implementation ledger.
    ledger = Path(__file__).resolve().parent
    target = args.out
    if target is None or target.parent.resolve().parent != ledger or not (
            target.parent.name.startswith("audit-restore-")):
        raise ValueError("Restore requires ledger/audit-restore-*/new-file")
    if target.parent.is_symlink() or target.parent.is_junction():
        raise ValueError("Reparse point in restore directory")
    reconstruct(recipe, args.store)
    target.parent.mkdir(exist_ok=True)
    with target.open("xb") as stream:
        reconstruct(recipe, args.store, stream)
    print(json.dumps(dict(status="PASS", path=str(target), sha256=digest(target))))


if __name__ == "__main__":
    main()
