"""Streaming, metadata-only evidence primitives for the resource variant inventory."""
from __future__ import annotations

from collections import Counter
from datetime import datetime, timezone
import hashlib
import json
from pathlib import Path
from typing import Iterator

SCHEMA = "etg.resource-variant-inventory/1"
INITIAL = {"syncRequired": True, "terminal": False,
           "currentProductRegression": "pending", "localIndependent": "unconfirmed"}
INPUT_NAMES = ("inputs.json", "inventory.jsonl", "relations.jsonl",
               "resource-details.jsonl", "enemy-boss-index.jsonl")


def utc() -> str:
    return datetime.now(timezone.utc).isoformat()


def canonical(value) -> str:
    return json.dumps(value, ensure_ascii=True, sort_keys=True, separators=(",", ":"), allow_nan=False)


def value_hash(value) -> str:
    return hashlib.sha256(canonical(value).encode("utf-8")).hexdigest()


def identity(kind: str, *parts) -> str:
    return "vi1:" + kind + ":" + value_hash(parts)


def file_hash(path: Path) -> dict:
    digest, size = hashlib.sha256(), 0
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
            size += len(block)
    return {"sha256": digest.hexdigest(), "bytes": size}


def unique_object(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError("duplicate_json_key")
        result[key] = value
    return result


def decode(data: bytes | str):
    return json.loads(data, object_pairs_hook=unique_object,
                      parse_constant=lambda _: (_ for _ in ()).throw(ValueError("nonfinite_json_number")))


def write_json(path: Path, value) -> None:
    with path.open("x", encoding="utf-8", newline="\n") as stream:
        json.dump(value, stream, ensure_ascii=True, sort_keys=True, indent=2, allow_nan=False)
        stream.write("\n")


def source_rows(path: Path, max_bytes: int) -> Iterator[tuple[dict, dict | None, str | None]]:
    """One bounded physical JSONL row at a time, including malformed/oversized rows.

    An oversized row is hashed and drained in bounded pieces, never silently skipped.
    Provenance points to the exact original bytes; no input body is included in errors.
    """
    with path.open("rb") as stream:
        line_number = 0
        while True:
            offset = stream.tell()
            data = stream.readline(max_bytes + 1)
            if not data:
                return
            line_number += 1
            digest, length = hashlib.sha256(data), len(data)
            oversized = len(data) > max_bytes
            if oversized and not data.endswith(b"\n"):
                while True:
                    rest = stream.readline(1024 * 1024)
                    digest.update(rest)
                    length += len(rest)
                    if not rest or rest.endswith(b"\n"):
                        break
            provenance = {"input": path.name, "line": line_number, "byteOffset": offset,
                          "byteLength": length, "rowSha256": digest.hexdigest()}
            if oversized:
                yield provenance, None, "row_byte_limit_exceeded"
                continue
            try:
                row = decode(data.decode("utf-8-sig" if line_number == 1 else "utf-8"))
                if not isinstance(row, dict):
                    raise ValueError("jsonl_row_not_object")
            except (UnicodeError, ValueError, RecursionError):
                yield provenance, None, "malformed_jsonl_row"
            else:
                yield provenance, row, None


class ChunkWriter:
    def __init__(self, output: "Output", name: str):
        self.output, self.name = output, name
        self.count = self.part = self.bytes = self.part_rows = self.part_bytes = 0
        self.stream = None
        self.digest = None
        self.path = None

    def append(self, row: dict) -> None:
        data = (canonical({"schema": SCHEMA, **INITIAL, **row}) + "\n").encode("utf-8")
        if self.stream is not None and (self.part_rows >= self.output.chunk_rows or
                                       self.part_bytes + len(data) > self.output.chunk_bytes):
            self.close_part()
        if self.stream is None:
            if self.part == 0:
                (self.output.path / self.name).mkdir(exist_ok=False)
            self.part += 1
            self.path = self.output.path / self.name / ("part-%06d.jsonl" % self.part)
            self.stream = self.path.open("xb")
            self.digest = hashlib.sha256()
            self.part_rows = self.part_bytes = 0
        self.stream.write(data)
        self.digest.update(data)
        self.part_rows += 1
        self.part_bytes += len(data)
        self.count += 1
        self.bytes += len(data)

    def close_part(self) -> None:
        if self.stream is None:
            return
        self.stream.close()
        self.output.chunks.write(canonical({"schema": SCHEMA, "collection": self.name,
            "path": self.path.relative_to(self.output.path).as_posix(), "rows": self.part_rows,
            "bytes": self.part_bytes, "sha256": self.digest.hexdigest()}) + "\n")
        self.output.chunk_count += 1
        self.stream = None


class Output:
    def __init__(self, path: Path, chunk_rows: int, chunk_bytes: int):
        self.path = path
        path.mkdir(parents=True, exist_ok=False)
        self.chunk_rows, self.chunk_bytes = chunk_rows, chunk_bytes
        self.chunks = (path / "chunks.jsonl").open("x", encoding="utf-8", newline="\n")
        self.writers: dict[str, ChunkWriter] = {}
        self.chunk_count = 0
        self.counts = Counter()
        self.gap_counts = Counter()
        self.fatal_counts = Counter()

    def emit(self, collection: str, row: dict) -> None:
        if collection not in self.writers:
            self.writers[collection] = ChunkWriter(self, collection)
        self.writers[collection].append(row)

    def gap(self, code: str, source: dict | None = None, subject: str | None = None,
            *, fatal: bool = False, action: str, **metadata) -> None:
        self.gap_counts[code] += 1
        if fatal:
            self.fatal_counts[code] += 1
        self.emit("gaps", {"recordType": "denominator_gap", "id": identity("gap", code, source,
                  subject, metadata, self.gap_counts[code]), "code": code, "source": source,
                  "subjectId": subject, "invalidatesEnumeration": fatal,
                  "action": action, **metadata})

    def finish_chunks(self) -> dict:
        for writer in self.writers.values():
            writer.close_part()
        self.chunks.close()
        return {"manifest": "chunks.jsonl", **file_hash(self.path / "chunks.jsonl"),
                "chunks": self.chunk_count,
                "collections": {name: {"rows": writer.count, "chunks": writer.part,
                                        "bytes": writer.bytes}
                                for name, writer in sorted(self.writers.items())}}
