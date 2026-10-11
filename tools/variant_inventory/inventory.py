"""Offline resource/owner occurrence inventory. No game, Unity, network or product execution."""
from __future__ import annotations

import argparse
from collections import Counter
import json
import os
from pathlib import Path
import platform
import sqlite3
import sys
import time

sys.dont_write_bytecode = True
from common import (INPUT_NAMES, INITIAL, SCHEMA, Output, canonical, decode, file_hash,
                    identity, source_rows, utc, value_hash, write_json)
from expansion import Expansion
from policy import (DATABASE_FIELDS, DETAIL_TYPES, RENDER_TYPES, ROOT_CLASSES, STRUCTURAL_TYPES,
                    TYPED_KINDS, base_object, domain, file_identity, json_pointer, legacy_field,
                    object_identity, pptr, record_kind)


class Snapshot:
    def __init__(self, audit, out, project):
        self.audit, self.out, self.project = audit, out, project
        self.initial, self.selected, self.tools = {}, [], []
        self.resource_records = {}
        self.manifest = {}

    def record(self, role, path, expected=None, stage="before"):
        record = {"recordType": "input_identity", "role": role, "path": str(path), "stage": stage}
        if expected:
            record["expectedSha256"] = expected.get("sha256", "").lower()
            record["expectedBytes"] = expected.get("size", expected.get("bytes"))
        try:
            record.update(file_hash(path))
            record["status"] = "matched" if expected else "snapshot"
            if expected and (record["sha256"] != record["expectedSha256"] or
                             record["bytes"] != record["expectedBytes"]):
                record["status"] = "hash_or_size_drift"
        except OSError:
            record["status"] = "missing_or_unreadable"
        self.out.emit("input_identities", record)
        if record["status"] in ("hash_or_size_drift", "missing_or_unreadable"):
            self.out.gap("input_" + record["status"], subject=str(path), fatal=True,
                         action="Restore the exact recorded read-only input or obtain a new authorized baseline; do not reuse this output.",
                         role=role, stage=stage)
        return record

    def start(self):
        for name in INPUT_NAMES:
            self.initial[name] = self.record("audit_input", self.audit / name)
        if self.out.fatal_counts:
            return False
        if self.initial["inputs.json"]["bytes"] > 32 * 1024 * 1024:
            self.out.gap("manifest_byte_limit", fatal=True, action="Provide a bounded inputs.json manifest.")
            return False
        try:
            self.manifest = decode((self.audit / "inputs.json").read_text(encoding="utf-8-sig"))
            if (not isinstance(self.manifest, dict) or self.manifest.get("schema") != 1 or
                    not isinstance(self.manifest.get("files"), list) or
                    not isinstance(self.manifest.get("resourceFiles"), list)):
                raise ValueError("invalid_manifest")
            by_path = {}
            for row in self.manifest["files"]:
                if not isinstance(row, dict) or not isinstance(row.get("path"), str):
                    raise ValueError("invalid_file_record")
                path = self.path(row["path"])
                if str(path) in by_path:
                    raise ValueError("duplicate_file_record")
                by_path[str(path)] = row
            wanted = set()
            for name in self.manifest["resourceFiles"]:
                path = self.path(name)
                row = by_path.get(str(path))
                if row is None or row.get("role") != "resource_container":
                    raise ValueError("resource_without_identity_record")
                self.resource_records[str(path)] = row
                wanted.add(str(path))
            for path, row in by_path.items():
                if row.get("role") == "managed_assembly":
                    wanted.add(path)  # Hash only: these supplied the audit's generated typetrees.
            for name in sorted(wanted):
                row = by_path[name]
                if (not isinstance(row.get("sha256"), str) or len(row["sha256"]) != 64 or
                        type(row.get("size")) is not int):
                    raise ValueError("invalid_file_hash_record")
                self.selected.append((Path(name), row))
                self.record(row["role"], Path(name), row)
        except (ValueError, TypeError, KeyError, OSError, RecursionError):
            self.out.gap("malformed_input_manifest", fatal=True,
                         action="Repair the input identity manifest in a new authorized audit; no source payload was copied.")
            return False
        self.out.counts["verifiedResourceContainers"] = len(self.resource_records)
        self.out.counts["verifiedManagedIdentityFiles"] = len(self.selected) - len(self.resource_records)
        self.out.counts["manifestFilesOutsideReadScope"] = len(by_path) - len(self.selected)
        # Historical scanner hashes are metadata, not instructions to read other reports/tools.
        for row in self.manifest.get("auditToolIdentities", []):
            if Path(row.get("path", "")).name not in ("resources.py", "derive.py", "audit.py"):
                continue
            path = self.path(row["path"])
            record = {"recordType": "scanner_source_identity", "path": str(path),
                      "recordedSha256": row.get("sha256"), "contentRead": False}
            try:
                record.update(file_hash(path))
                record["matchesRecorded"] = record["sha256"] == str(row.get("sha256", "")).lower()
            except OSError:
                record["matchesRecorded"] = False
            self.out.emit("input_identities", record)
        own = self.out.path / "tool-snapshot"
        own.mkdir(exist_ok=False)
        for path in sorted(Path(__file__).parent.glob("*.py")):
            record = file_hash(path)
            data = path.read_bytes()
            with (own / path.name).open("xb") as stream:
                stream.write(data)
            self.tools.append((path, record))
            self.out.emit("input_identities", {"recordType": "tool_identity", "path": str(path),
                          "snapshot": "tool-snapshot/" + path.name, **record})
        # No unsupported assertion that the old manifest attested to subsequently generated JSONL files.
        self.out.gap("audit_output_historical_hash_not_attested",
                     action="This run captures and rechecks exact current audit JSONL hashes; historical authenticity requires the original audit-generation receipt.",
                     historicalBaselineVerified=False, currentSnapshotHashesVerified=True)
        return not self.out.fatal_counts

    def path(self, value):
        path = Path(value)
        return (path if path.is_absolute() else self.audit / path).resolve()

    def finish(self):
        for name, before in self.initial.items():
            if "sha256" in before:
                self.record("audit_input", self.audit / name, before, "after")
        for path, row in self.selected:
            self.record(row["role"], path, row, "after")
        for path, row in self.tools:
            self.record("tool_source", path, row, "after")


class Inventory(Expansion):
    def __init__(self, snapshot, out, args):
        self.snap, self.out, self.args = snapshot, out, args
        self.path = out.path / ".disposable-index.sqlite"
        with self.path.open("xb"):
            pass
        self.db = sqlite3.connect(self.path)
        self.db.execute("PRAGMA cache_size=-16384")
        self.db.execute("PRAGMA temp_store=FILE")
        self.db.execute("PRAGMA journal_mode=DELETE")
        self.db.execute("PRAGMA synchronous=OFF")
        self.db.executescript("""
            CREATE TABLE inv(seq INTEGER PRIMARY KEY, id TEXT, kind TEXT, file TEXT, path_id INTEGER,
                owner TEXT, prop TEXT, unity TEXT, script TEXT, item TEXT, valid INTEGER,
                fingerprint TEXT, source TEXT);
            CREATE INDEX inv_id ON inv(id);
            CREATE INDEX inv_config ON inv(owner,prop);
            CREATE TABLE items(seq INTEGER PRIMARY KEY, id TEXT UNIQUE, subject TEXT, owner TEXT,
                domain TEXT, nature TEXT, kind TEXT, data TEXT);
            CREATE TABLE configs(owner TEXT, prop TEXT, item TEXT, original TEXT);
            CREATE INDEX configs_location ON configs(owner,prop);
            CREATE TABLE bindings(source_file TEXT, file_index INTEGER, target_file TEXT,
                rel_id TEXT, rel_line INTEGER);
            CREATE INDEX bindings_source ON bindings(source_file,file_index);
            CREATE TABLE audit_rel(seq INTEGER PRIMARY KEY, id TEXT, src TEXT, dst TEXT, kind TEXT,
                field TEXT, pointer TEXT, source TEXT, meta TEXT);
            CREATE INDEX audit_rel_field ON audit_rel(src,field);
            CREATE TABLE details(id TEXT, fingerprint TEXT, source TEXT, valid INTEGER);
            CREATE INDEX details_id ON details(id);
            CREATE TABLE edges(seq INTEGER PRIMARY KEY, src TEXT, dst TEXT, dependency TEXT);
            CREATE INDEX edges_source ON edges(src,seq);
            CREATE TABLE roots(seq INTEGER PRIMARY KEY, id TEXT, subject TEXT, data TEXT);
            CREATE TABLE reach(seq INTEGER PRIMARY KEY, vertex TEXT UNIQUE, root TEXT, depth INTEGER,
                via TEXT, expanded INTEGER DEFAULT 0);
            CREATE TABLE frontier(seq INTEGER PRIMARY KEY, vertex TEXT, reason TEXT, dependency TEXT);
        """)
        self.row_counts, self.inventory_kinds = Counter(), Counter()
        self.item_kinds, self.item_natures, self.domains, self.resolutions = Counter(), Counter(), Counter(), Counter()
        self.detail_config_count = 0
        self.witness_roles = Counter()
        self.traversal = {"mode": "union_of_declared_roots_first_shortest_witness",
                          "runtimeReachabilityProven": False, "allRootPathsEnumerated": False}

    def rows(self, name):
        for source, row, error in source_rows(self.snap.audit / name, self.args.max_row_bytes):
            self.row_counts[name] += 1
            if error:
                self.out.gap(error, source, fatal=True,
                             action="Retain this exact row and re-extract its metadata in a new authorized audit.")
                self.add_item("unresolved_input_row", "declared_configuration", None, None, "$", source,
                              original=None, extra={"inputError": error})
            yield source, row

    def add_item(self, kind, nature, subject, owner, field, source, *, original=None,
                 unity="", script="", config=None, extra=None, key=None):
        item_id = identity("item", key if key is not None else (source, original, owner, field, kind))
        tag = domain(unity, script, kind)
        row = {"recordType": "owner_variant_occurrence", "id": item_id, "kind": kind,
               "nature": nature, "domainHint": tag, "classificationIsCoverageProof": False,
               "originalInputId": original, "subjectId": subject, "ownerId": owner,
               "fieldPath": field, "source": source, "unityType": unity or None,
               "configuredType": script or None, "visibleMechanismConfirmed": False,
               "runtimeReachabilityProven": False}
        if config is not None:
            row["configurationSha256"] = value_hash(config)
            row["configurationShape"] = {"type": type(config).__name__,
                                         "members": len(config) if isinstance(config, (dict, list)) else None}
        if extra:
            row.update(extra)
        self.db.execute("INSERT INTO items(id,subject,owner,domain,nature,kind,data) VALUES(?,?,?,?,?,?,?)",
                        (item_id, subject, owner, tag, nature, kind, canonical(row)))
        self.item_kinds[kind] += 1
        self.item_natures[nature] += 1
        self.domains[tag] += 1
        return item_id

    def check_identity(self, row, source):
        oid, kind = row.get("id"), row.get("kind")
        evidence = row.get("evidence")
        evidence = evidence if isinstance(evidence, dict) else {}
        if kind == "resource_file":
            parsed = file_identity(oid)
            fid = oid
        elif kind == "resource_object":
            parsed = object_identity(oid)
            fid = parsed[0] if parsed else None
            if parsed and (type(evidence.get("pathId")) is not int or evidence["pathId"] != parsed[1]):
                parsed = None
        else:
            return True, None, None
        good = bool(parsed and evidence.get("version") == fid)
        fparts = file_identity(fid) if fid else None
        try:
            container = str(self.snap.path(evidence["container"]))
        except (KeyError, TypeError, ValueError):
            container = None
        manifest = self.snap.resource_records.get(container)
        if not manifest or not fparts or fparts[0] != manifest.get("sha256", "").lower():
            good = False
        if kind == "resource_object" and fparts and evidence.get("file") != fparts[1]:
            good = False
        if not good:
            self.out.gap("resource_identity_provenance_mismatch", source, oid, fatal=True,
                         action="Reconcile the full container hash, serialized file identity and pathID with the original source row.")
        return good, fid, parsed[1] if kind == "resource_object" and parsed else None

    def ingest_inventory(self):
        for source, row in self.rows("inventory.jsonl"):
            if row is None:
                self.out.emit("reconciliation", {"recordType": "raw_inventory_accounting", "source": source,
                              "originalInputId": None, "disposition": "malformed_retained_as_gap"})
                continue
            oid, kind = row.get("id"), row.get("kind")
            if not isinstance(oid, str) or not isinstance(kind, str):
                self.out.gap("inventory_schema_invalid", source, fatal=True,
                             action="Inventory rows require their original stable id and kind.")
                self.add_item("unresolved_inventory_row", "declared_configuration", None, None, "$", source,
                              original=oid if isinstance(oid, str) else None)
                self.out.emit("reconciliation", {"recordType": "raw_inventory_accounting", "source": source,
                              "originalInputId": oid if isinstance(oid, str) else None,
                              "disposition": "invalid_schema_retained_as_gap"})
                continue
            self.inventory_kinds[kind] += 1
            if not oid.startswith("resource:"):
                self.out.emit("reconciliation", {"recordType": "raw_inventory_accounting", "source": source,
                              "originalInputId": oid, "rawKind": kind,
                              "disposition": "not_a_resource_occurrence_not_a_visible_mechanism"})
                continue
            valid, fid, path_id = self.check_identity(row, source)
            ev = row.get("evidence") if isinstance(row.get("evidence"), dict) else {}
            field = ev.get("property", "$")
            owner = row.get("owner") or oid
            script_meta = row.get("script") if isinstance(row.get("script"), dict) else {}
            script = script_meta.get("class") if script_meta.get("status") == "resolved" else ""
            unity = row.get("unityType", "")
            if kind in ("resource_object", "resource_file"):
                nature, output_kind = "structural_object", kind
            else:
                nature = "concrete_configured_variant" if kind in TYPED_KINDS else "declared_configuration"
                output_kind = kind
            config = row.get("value", row.get("event"))
            item = self.add_item(output_kind, nature, oid, owner, field, source, original=oid,
                                 unity=unity, script=script, config=config,
                                 extra={"sourceProcessed": row.get("processed"),
                                        "sourceScriptStatus": script_meta.get("status"),
                                        "sourceName": row.get("name"),
                                        "resourceIdentityValidated": valid})
            fingerprint = value_hash({k: row.get(k) for k in ("kind", "unityType", "script", "evidence", "owner", "value", "name")})
            self.db.execute("INSERT INTO inv VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?)",
                            (source["line"], oid, kind, fid, path_id, owner, field, unity, script,
                             item, int(valid), fingerprint, canonical(source)))
            if kind not in ("resource_object", "resource_file"):
                self.db.execute("INSERT INTO configs VALUES(?,?,?,?)", (owner, field, item, oid))
            if row.get("processed") == "failed":
                self.out.gap("original_resource_parse_failed", source, oid,
                             action="Re-extract the failed object's metadata; unavailable configuration is not covered.")
            self.out.emit("reconciliation", {"recordType": "raw_inventory_accounting", "source": source,
                          "originalInputId": oid, "rawKind": kind, "itemId": item,
                          "disposition": "resource_occurrence_preserved"})
        self.db.commit()
        for oid, count, distinct in self.db.execute("SELECT id,count(*),count(DISTINCT fingerprint) FROM inv GROUP BY id HAVING count(*)>1"):
            self.out.gap("duplicate_inventory_identity", subject=oid, fatal=distinct > 1,
                         action="Inspect every original source occurrence; identical duplicate evidence is retained, conflicting identities cannot be resolved.",
                         occurrenceCount=count, distinctConfigurations=distinct)

    def ingest_relations(self):
        for source, row in self.rows("relations.jsonl"):
            if row is None:
                continue
            src, dst, kind = row.get("from"), row.get("to"), row.get("kind")
            if not isinstance(src, str) or not isinstance(dst, str) or not isinstance(kind, str):
                self.out.gap("relation_schema_invalid", source, row.get("id"), fatal=True,
                             action="Retain the malformed relationship and repair typed endpoint metadata.")
                continue
            if not (src.startswith("resource:") or dst.startswith("resource:")):
                self.out.counts["nonResourceRelationsAccounted"] += 1
                continue
            ev = row.get("evidence") if isinstance(row.get("evidence"), dict) else {}
            meta = {"confidence": row.get("confidence"), "externalIndex": ev.get("externalIndex"),
                    "externalPathSha256": value_hash(ev.get("path")) if "path" in ev else None,
                    "externalGuid": ev.get("guid"), "evidenceSha256": value_hash(row.get("evidence"))}
            pointer = ev.get("pointer")
            self.db.execute("INSERT INTO audit_rel VALUES(?,?,?,?,?,?,?,?,?)",
                            (source["line"], row.get("id"), src, dst, kind, ev.get("property", "$"),
                             canonical(pointer) if pointer is not None else None,
                             canonical(source), canonical(meta)))
            if kind == "external_file_reference" and type(ev.get("externalIndex")) is int and ev["externalIndex"] > 0:
                self.db.execute("INSERT INTO bindings VALUES(?,?,?,?,?)",
                                (src, ev["externalIndex"], dst, row.get("id"), source["line"]))
        self.db.commit()

    def object_state(self, oid):
        row = self.db.execute("SELECT count(*),count(DISTINCT fingerprint),min(valid) FROM inv WHERE id=?", (oid,)).fetchone()
        if row[0] == 0:
            return "missing_object", 0
        if row[1] > 1:
            return "ambiguous_object", row[0]
        if not row[2]:
            return "invalid_target_identity", row[0]
        return "resolved", row[0]

    def resolve(self, source_id, pointer):
        parsed, typed = object_identity(source_id), pptr(pointer)
        if typed is None or typed == "malformed" or not parsed:
            return {"status": "malformed_typed_reference", "targetId": None, "candidateCount": 0}
        if typed[1] == 0:
            return {"status": "null_reference", "targetId": None, "candidateCount": 0}
        source_state, _ = self.object_state(source_id)
        if source_state != "resolved":
            return {"status": "invalid_source_identity", "targetId": None, "candidateCount": 0}
        source_file, file_index, path_id = parsed[0], typed[0], typed[1]
        result = {"sourceFileId": source_file, "fileIndex": file_index, "pathId": path_id}
        if file_index == 0:
            target_file, binding = source_file, "local_full_identity"
        else:
            candidates = self.db.execute("SELECT DISTINCT target_file FROM bindings WHERE source_file=? AND file_index=? ORDER BY target_file",
                                         (source_file, file_index)).fetchall()
            if not candidates:
                return {**result, "status": "missing_external_binding", "targetId": None, "candidateCount": 0}
            if len(candidates) > 1:
                return {**result, "status": "ambiguous_external_binding", "targetId": None,
                        "candidateCount": len(candidates)}
            target_file, binding = candidates[0][0], "audit_full_identity_binding_not_native_revalidated"
        fstate, aliases = self.object_state(target_file)
        if fstate != "resolved" or not file_identity(target_file):
            return {**result, "status": "missing_or_invalid_file", "targetFileId": target_file,
                    "targetId": None, "candidateCount": 0, "bindingBasis": binding}
        target = target_file + ":object:" + str(path_id)
        state, aliases = self.object_state(target)
        if state == "resolved" and file_index != 0:
            # The original scanner found externals via basename candidates. Its full-ID
            # assertion is retained as a candidate, NOT promoted into our exact graph.
            state = "unverified_external_binding"
        return {**result, "status": state, "targetId": target, "targetFileId": target_file,
                "candidateCount": aliases, "bindingBasis": binding,
                "provenanceAliases": aliases, "nativeExternalBindingVerified": file_index == 0}

    def dependency(self, src, dst, kind, source, field, *, original=None, resolution=None, extra=None):
        dep_id = identity("dependency", source, src, dst, kind, field, original, extra)
        row = {"recordType": "dependency_occurrence", "id": dep_id, "originalInputId": original,
               "fromId": src, "toId": dst, "kind": kind, "fieldPath": field,
               "source": source, "resolution": resolution or "declared_relationship",
               "runtimeReachabilityProven": False}
        if extra:
            row.update(extra)
        self.resolutions[row["resolution"]] += 1
        self.out.emit("dependencies", row)
        return dep_id

    def pointer_dependency(self, src, pointer, source, field, *, original=None, reported=None, origin="typed_resource_field", extra=None):
        resolution = self.resolve(src, pointer)
        status = resolution.pop("status")
        target = resolution.get("targetId")
        if reported is not None and status == "resolved" and reported != target:
            status = "audit_pointer_target_conflict"
        dep = self.dependency(src, target, origin, source, field, original=original, resolution=status,
                              extra={"pointer": pointer, "reportedTargetId": reported, **resolution, **(extra or {})})
        if status == "resolved":
            self.db.execute("INSERT INTO edges(src,dst,dependency) VALUES(?,?,?)", (src, target, dep))
        elif status != "null_reference":
            self.out.gap(status, source, src, fatal=status in ("malformed_typed_reference", "audit_pointer_target_conflict"),
                         action="Resolve the serialized file binding and exact target pathID from hash-matched metadata; never substitute an object or class name.",
                         dependencyId=dep, fieldPath=field, targetId=target,
                         candidateCount=resolution.get("candidateCount", 0), origin=origin)
        if status == "ambiguous_external_binding":
            for file_id, rel_id, rel_line, binding_source in self.db.execute(
                    "SELECT b.target_file,b.rel_id,b.rel_line,r.source FROM bindings b LEFT JOIN audit_rel r ON r.seq=b.rel_line WHERE b.source_file=? AND b.file_index=? ORDER BY b.target_file,b.rel_line",
                    (resolution["sourceFileId"], resolution["fileIndex"])):
                self.dependency(src, file_id + ":object:" + str(resolution["pathId"]), "unresolved_candidate",
                                source, field, original=rel_id, resolution="ambiguous_candidate_not_selected",
                                extra={"parentDependencyId": dep, "bindingSourceLine": rel_line,
                                       "bindingSource": json.loads(binding_source) if binding_source else None})
        return dep, target, status

    def emit_audit_relations(self):
        for seq, rid, src, dst, kind, field, pointer, raw_source, raw_meta in self.db.execute("SELECT * FROM audit_rel ORDER BY seq"):
            source, meta = json.loads(raw_source), json.loads(raw_meta)
            if pointer is not None:
                dep, target, status = self.pointer_dependency(src, json.loads(pointer), source, field,
                                        original=rid, reported=dst, origin="audit_typed_reference", extra={"auditKind": kind, **meta})
                if not self.db.execute("SELECT 1 FROM details WHERE id=? AND valid=1 LIMIT 1", (src,)).fetchone():
                    self.binding_item(src, target, status, field, source, json.loads(pointer), dep, None, None,
                                      "audit_only_no_detail", source_original=rid)
                continue
            src_state, _ = self.object_state(src)
            dst_state, _ = self.object_state(dst)
            if kind == "external_file_reference":
                status = "audit_external_binding_not_native_revalidated"
                self.out.gap("external_binding_requires_native_metadata_verification", source, src,
                             action="The old scanner selected candidates by basename; verify the source external table and full target identity from hash-matched metadata before admitting this edge.",
                             targetFileId=dst, originalRelationId=rid, fileIndex=meta.get("externalIndex"))
            elif not dst.startswith("resource:") or not src.startswith("resource:"):
                status = "symbolic_declaration_not_reachability_proof"
            elif src_state != "resolved" or dst_state != "resolved":
                status = "missing_or_ambiguous_declared_endpoint"
            else:
                status = "audit_declared_identity_relationship"
            dep = self.dependency(src, dst, "audit_relationship", source, field, original=rid,
                                  resolution=status, extra={"auditKind": kind, **meta})
            if status == "audit_declared_identity_relationship":
                self.db.execute("INSERT INTO edges(src,dst,dependency) VALUES(?,?,?)", (src, dst, dep))
            elif status == "missing_or_ambiguous_declared_endpoint":
                self.out.gap(status, source, src, action="Resolve every exact original endpoint; the assertion remains present but is not a traversal edge.",
                             dependencyId=dep, targetId=dst)
        self.db.commit()
