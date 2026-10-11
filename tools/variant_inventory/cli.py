"""Offline, read-only resource owner/variant occurrence inventory (phase zero)."""
from __future__ import annotations
import argparse
from pathlib import Path
import platform
import sys
import time

sys.dont_write_bytecode = True
from common import INITIAL, SCHEMA, Output, canonical, file_hash, utc, write_json
from inventory import Inventory, Snapshot


def parser():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--audit", type=Path, required=True)
    p.add_argument("--out", type=Path, required=True)
    p.add_argument("--project", type=Path)
    p.add_argument("--chunk-rows", type=int, default=2000)
    p.add_argument("--chunk-bytes", type=int, default=8 * 1024 * 1024)
    p.add_argument("--max-row-bytes", type=int, default=64 * 1024 * 1024)
    p.add_argument("--max-tree-nodes", type=int, default=1000000)
    p.add_argument("--max-tree-depth", type=int, default=256)
    p.add_argument("--max-reachable-nodes", type=int, default=1000000)
    p.add_argument("--max-traversal-edges", type=int, default=10000000)
    p.add_argument("--max-reach-depth", type=int, default=128)
    return p


def main(argv=None):
    if sys.version_info < (3, 10):
        print(canonical({"status": "refused", "error": "python_3_10_or_newer_required", "exitCode": 3}))
        return 3
    args = parser().parse_args(argv)
    audit, target = args.audit.resolve(), args.out.resolve()
    project = args.project.resolve() if args.project else None
    for name, value in vars(args).items():
        if isinstance(value, int) and value <= 0:
            parser().error(name + " must be positive")
    if audit == target or target.is_relative_to(audit) or audit.is_relative_to(target):
        print(canonical({"status": "refused", "error": "output_must_be_disjoint_from_audit", "exitCode": 3}))
        return 3
    if project and any(target.is_relative_to(project / part) for part in ("src", "native", "decompiled", "dist", "assets")):
        print(canonical({"status": "refused", "error": "output_inside_protected_product_path", "exitCode": 3}))
        return 3
    try:
        output = Output(target, args.chunk_rows, args.chunk_bytes)
    except FileExistsError:
        print(canonical({"status": "refused", "error": "output_already_exists", "exitCode": 3}))
        return 3
    started, timer = utc(), time.monotonic()
    snapshot, inv, attempted = Snapshot(audit, output, project), None, False
    try:
        if snapshot.start():
            attempted = True
            inv = Inventory(snapshot, output, args)
            for phase, operation in (("inventory", inv.ingest_inventory), ("relations_index", inv.ingest_relations),
                    ("details", inv.ingest_details), ("relations", inv.emit_audit_relations),
                    ("roots", inv.ingest_roots), ("reference_traversal", inv.traverse), ("emit_items", inv.emit_items)):
                print(canonical({"phase": phase, "startedUtc": utc()}), flush=True)
                operation()
    except Exception as exc:
        # Error messages can contain resource content; retain only the exception type.
        frames, tb = [], exc.__traceback__
        while tb is not None:
            frames.append({"file": Path(tb.tb_frame.f_code.co_filename).name, "line": tb.tb_lineno})
            tb = tb.tb_next
        output.gap("unexpected_tool_failure", fatal=True,
                   action="Review the tool and retained metadata, then rerun in a fresh directory.",
                   exceptionType=type(exc).__name__, toolStack=frames[-12:])
    finally:
        snapshot.finish()
    exit_code = 2 if output.fatal_counts else 0
    summary = {"schema": SCHEMA, "status": "failed_or_incomplete" if exit_code else "enumerated_with_explicit_gaps",
        "exitCode": exit_code, "startedUtc": started, "finishedUtc": utc(),
        "elapsedSeconds": round(time.monotonic() - timer, 3), "audit": str(audit),
        "enumerationAttempted": attempted, "inputEnumerationValid": attempted and not bool(output.fatal_counts),
        "globalDenominatorFinal": False, "mechanismAcceptancePerformed": False, "acceptedMechanisms": 0,
        "terminalItems": 0, "initialState": INITIAL, "counts": dict(sorted(output.counts.items())),
        "gapCounts": dict(sorted(output.gap_counts.items())), "fatalCounts": dict(sorted(output.fatal_counts.items())),
        "rawInputRows": dict(inv.row_counts) if inv else {},
        "itemKinds": dict(inv.item_kinds) if inv else {}, "itemNatures": dict(inv.item_natures) if inv else {},
        "domainHints": dict(inv.domains) if inv else {}, "referenceResolutionCounts": dict(inv.resolutions) if inv else {},
        "itemWitnessRoleCounts": dict(inv.witness_roles) if inv else {},
        "traversal": inv.traversal if inv else None,
        "scope": {"purpose": "phase_zero_resource_owner_variant_enumeration_only",
            "rawMethodsFieldsCountAsVisibleMechanisms": False, "classAncestryCountsAsCoverage": False,
            "domains": ["enemy_boss", "projectile_bullet_script", "item_passive_synergy", "companion", "npc_service",
                        "room_floor_environment", "player_presentation", "material_mesh_trail_particle_vfx", "unclassified_resource"],
            "nativePayloadRead": "hash_only_no_source_or_IL_or_media_extraction", "freshNativeMetadataReads": 0,
            "externalBinding": "full source-file/fileID/pathID candidates retained; old scanner basename-selected externals stay unverified and are never admitted as exact graph edges",
            "occurrencePolicy": "original rows plus every exact typed detail observation/binding; legacy owner/field links never merge contexts or prove configuration identity",
            "observationPolicyVersion": 2,
            "reachability": "bounded union of declared roots with one first shortest witness; not every owner/root pair or runtime path",
            "remainingSemanticGaps": ["actual_runtime_load_and_branch_reachability", "FullInspector_integer_object_field_binding",
                "unresolved_or_ambiguous_PPtrs", "native_external_file_binding_validation", "binary_or_unexported_configuration",
                "domain_hints_require_semantic_review", "current_product_regression_pending", "local_independent_unconfirmed"]},
        "readOnly": {"nativeMutation": False, "gameLaunch": False, "networkRequests": False,
                     "productSourceRead": False, "existingAuditDatabaseRead": False, "codeGraphDatabaseRead": False}}
    if inv:
        inv.close()
    summary["outputs"] = output.finish_chunks()
    command = {"schema": SCHEMA, "argv": [sys.executable, str(Path(__file__).resolve()), *(argv if argv is not None else sys.argv[1:])],
               "cwd": str(Path.cwd()), "startedUtc": started, "finishedUtc": summary["finishedUtc"],
               "exitCode": exit_code, "python": sys.version, "platform": platform.platform()}
    write_json(target / "command.json", command)
    write_json(target / "summary.json", summary)
    write_json(target / "index.json", {"schema": SCHEMA, "summary": {"path": "summary.json", **file_hash(target / "summary.json")},
        "command": {"path": "command.json", **file_hash(target / "command.json")}, "outputs": summary["outputs"],
        "status": summary["status"], "initialState": INITIAL, "globalDenominatorFinal": False,
        "countsAre": "configuration/evidence occurrences, NOT accepted distinct visible mechanisms"})
    with (target / "report.md").open("x", encoding="utf-8", newline="\n") as report:
        report.write("# Resource owner/variant enumeration (phase zero)\n\n")
        report.write("Status: `%s`; exit `%d`. Global denominator final: **false**; accepted mechanisms: **0**.\n\n" % (summary["status"], exit_code))
        for key in ("rawInputRows", "counts", "itemNatures", "itemKinds", "referenceResolutionCounts", "gapCounts", "fatalCounts"):
            report.write("## " + key + "\n\n")
            for name, count in sorted(summary[key].items()):
                report.write("- `%s`: %s\n" % (name, count))
            report.write("\n")
        report.write("## Scope and remaining work\n\n")
        report.write("Every item requires synchronization, is nonterminal, has current-product regression pending and local-independent unconfirmed. Names/types are discovery hints, never identities or inheritance-based coverage proof. Original inventory and relationship occurrences retain source line, byte offset and SHA-256 provenance; chunk manifests carry exact counts/hashes.\n\n")
        report.write("Only hash-matched resource/managed inputs and five audit streams were consumed; no native payload was printed, decoded anew, uploaded, or changed. Cross-file candidates retain full-file identities plus fileID/pathID, but the old scanner used basename candidate lookup, so these bindings are unverified and excluded from exact graph traversal. Runtime reachability, FullInspector integer object bindings, omitted binary/typed metadata and every unresolved row remain review work.\n\n")
        report.write("Traversal is a bounded union with one shortest witness, not every owner/root path. Duplicate roots, aliases, cycles, unresolved candidates and budget frontiers remain explicit. These configuration occurrence totals are not a final global visible-mechanism denominator.\n")
    print(canonical({"status": summary["status"], "exitCode": exit_code, "out": str(target),
                     "items": summary["outputs"]["collections"].get("items", {}).get("rows", 0),
                     "dependencies": summary["outputs"]["collections"].get("dependencies", {}).get("rows", 0),
                     "gapRecords": sum(output.gap_counts.values())}), flush=True)
    return exit_code


if __name__ == "__main__":
    raise SystemExit(main())
