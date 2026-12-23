"""Repeatable offline ETG audio inventory. This is never synchronization coverage."""
from __future__ import annotations

import argparse
import importlib.metadata
import json
import os
import platform
import shutil
import sqlite3
import sys
import time
from collections import Counter
from datetime import datetime, timezone
from pathlib import Path

from common import POLICY, SCHEMA, Store, canonical, digest, identity, within, write_json
import native
import references

LIMITATIONS = [
    'No game launch, deployment, playback, network behavior, product verification, or terminal acceptance was performed.',
    'Every candidate requires synchronization by default; network-independent exclusion requires separate user confirmation.',
    'All candidates have unresolved runtime ownership even when their source object or native bank is known.',
    'Native discovery traverses the named game directory, tests signatures of loose files, and includes sandbox copies; it does not unpack arbitrary encrypted/compressed archives or embedded Unity TextAsset banks.',
    'Only little-endian Wwise BKHD 128 / HIRC type-4 Event identities and action-ID vectors are supported; other object/chunk semantics are separately counted gaps.',
    'Only SoundBanksInfo XML schema 11 / SoundbankVersion 128 binds an exact name/ID declaration to an exact bank path, BKHD bank ID, and parsed event ID; XML has no embedded bank content hash so co-generation is not independently proven.',
    'Text event tables corroborate exact XML pairs but cannot establish a bank binding from a neighboring filename alone; switch/state/RTPC IDs are never treated as event IDs.',
    'No name normalization, fuzzy matching, FNV computation/inversion, neighbor inference, or runtime owner guess is used.',
    'Current product/decompiled source extraction uses local Roslyn syntax only, not semantic callee binding, constant/value-flow evaluation, reflection/delegate resolution, or execution; disabled preprocessor text is an explicit gap.',
    'Authored references reuse primary audit/catalog JSONL evidence, not a new Unity resource scan; original source/resource identities are linked when hashes are available.',
    'Only explicitly identified audio fields and Play_/Stop_/Pause_/Resume_ literal candidates are extracted from generic evidence; dynamically constructed names, unknown field conventions, and unmodeled dataflow remain open.',
    'JSONL is streamed with a 16 MiB per-record bound and depth 64; over-bound/malformed records are explicit invalid inputs, never accepted empty results.',
    'Tool/runtime/dependency files are hashed; the operating system and entire transitive platform runtime are not an immutable VM snapshot.',
    'Bank contents are streamed for immutable hashing, but waveform data is never decoded, exported, copied, or printed.',
]


def reconcile(store):
    # Retain every explicit declaration, including absent-bank dependencies.
    for inp, data in store.db.execute("SELECT input_id,data FROM facts WHERE kind='xml_bank_declaration'").fetchall():
        row = json.loads(data)
        path = row.get('path')
        bank = store.db.execute('SELECT b.bank_id,i.status FROM banks b JOIN inputs i ON i.id=b.input_id WHERE b.path=?', (path,)).fetchone()
        if not bank:
            store.gap('declared_bank_missing_or_unparsed', inp, bank_path=path, bank_id=row['bank_id'])
        elif bank[0] != row['bank_id'] or bank[1] != 'parsed':
            store.gap('declared_bank_identity_mismatch', inp, bank_path=path, declared_bank_id=row['bank_id'], native_bank_id=bank[0])
    integrity = store.db.execute("SELECT count(*) FROM gaps WHERE severity='integrity'").fetchone()[0]
    names = store.db.execute("SELECT id,identity_json FROM items WHERE kind='named_event' ORDER BY id").fetchall()
    for item, key in names:
        name = json.loads(key)['name']
        claims = store.db.execute('''SELECT c.* FROM claims c JOIN inputs i ON i.id=c.input_id
            WHERE c.name=? AND i.status='parsed' ORDER BY c.kind,c.input_id,c.occ_id''', (name,)).fetchall()
        xml = [c for c in claims if c[6] == 'xml_schema11']
        ids = {c[1] for c in xml}
        if integrity:
            store.fact('name_reconciliation', None, named_item_id=item, status='withheld_due_to_input_integrity_gap')
            continue
        if len(ids) > 1:
            store.gap('ambiguous_exact_name_id_declarations', count=len(ids), named_item_id=item, declared_ids=sorted(ids))
            store.fact('name_reconciliation', None, named_item_id=item, status='ambiguous_name_ID')
            continue
        bound = []
        for claim in xml:
            cname, eid, path, bid, inp, occ, kind = claim
            targets = store.db.execute('''SELECT e.item_id,e.input_id,e.object_offset FROM events e
                JOIN banks b ON b.input_id=e.input_id JOIN inputs i ON i.id=e.input_id
                WHERE b.path=? AND e.bank_id=? AND e.event_id=? AND i.status='parsed' ''', (path, bid, eid)).fetchall()
            aliases = store.db.execute('''SELECT DISTINCT c.name FROM claims c JOIN inputs i ON i.id=c.input_id
                WHERE c.kind='xml_schema11' AND c.bank_path=? AND c.bank_id=? AND c.event_id=? AND i.status='parsed' ''',
                (path, bid, eid)).fetchall()
            if len(aliases) > 1:
                store.gap('ambiguous_event_id_name_declarations', inp, event_id=eid, bank_path=path, declared_name_count=len(aliases))
                continue
            if not targets:
                store.gap('unbound_xml_event_declaration', inp, named_item_id=item, bank_path=path, bank_id=bid, event_id=eid)
                continue
            for event_item, native_inp, offset in targets:
                store.fact('exact_name_id_mapping', inp, named_item_id=item, numeric_event_item_id=event_item,
                           event_id=eid, bank_id=bid, native_input_id=native_inp, native_object_offset=offset,
                           xml_occurrence_id=occ, proof='explicit_schema11_pair_and_exact_native_bank_event_identity',
                           co_generation_hash_embedded_in_xml=False)
                bound.append((event_item, eid))
                for text in (c for c in claims if c[6] == 'text_requires_xml_corroboration' and c[1] == eid and c[2] == path):
                    store.fact('text_mapping_corroboration', text[4], named_item_id=item, numeric_event_item_id=event_item,
                               text_occurrence_id=text[5], xml_occurrence_id=occ)
        if bound:
            store.fact('name_reconciliation', None, named_item_id=item, status='exact_metadata_mapping',
                       numeric_event_item_ids=sorted({b[0] for b in bound}), event_ids=sorted({b[1] for b in bound}),
                       runtime_ownership='unresolved')
        else:
            store.gap('name_without_exact_supported_mapping', named_item_id=item)
            store.fact('name_reconciliation', None, named_item_id=item, status='unbound_name',
                       xml_declarations=len(xml), text_declarations=len(claims) - len(xml))
    for item, key in store.db.execute("SELECT id,identity_json FROM items WHERE kind='numeric_event_reference'").fetchall():
        eid = json.loads(key)['id']
        matches = [row[0] for row in store.db.execute('''SELECT DISTINCT e.item_id FROM events e JOIN inputs i ON i.id=e.input_id
            WHERE e.event_id=? AND i.status='parsed' ''', (eid,))]
        store.fact('numeric_reference_reconciliation', None, reference_item_id=item,
                   numeric_event_item_ids=matches if not integrity else [], status='withheld_due_to_input_integrity_gap' if integrity else
                   'numeric_equality_only_runtime_ownership_unresolved' if matches else 'unbound_numeric_id')
        if len(matches) != 1:
            store.gap('unresolved_numeric_reference_bank_ownership', reference_item_id=item, matching_bank_event_identities=len(matches))


def file_hash_record(path, role):
    return {'path': str(path), 'role': role, 'size': path.stat().st_size, 'sha256': digest(path)}


def dependencies(source_tool, dotnet):
    result = []
    paths = {Path(sys.executable).resolve(): 'python_executable'}
    for name, module in list(sys.modules.items()):
        filename = getattr(module, '__file__', None)
        if filename:
            p = Path(filename).resolve()
            if p.is_file() and not within(p, Path(__file__).parent):
                paths[p] = 'loaded_python_module:' + name
    for p in (Path(sys.executable).parent / 'python313.dll', Path(sys.executable).parent / 'DLLs/sqlite3.dll'):
        if p.is_file():
            paths[p] = 'python_native_runtime_dependency'
    if dotnet and Path(dotnet).is_file():
        paths[Path(dotnet).resolve()] = 'dotnet_host'
    if source_tool and source_tool.is_file():
        for p in source_tool.parent.rglob('*'):
            if p.is_file() and p.suffix.lower() in ('.dll', '.json'):
                paths[p.resolve()] = 'source_extractor_build_dependency'
    for p, role in sorted(paths.items(), key=lambda x: str(x[0])):
        result.append(file_hash_record(p, role))
    return result


def run(args, argv):
    project, audit, out = args.project.resolve(), args.audit.resolve(), args.out.resolve()
    game = project.parent
    if out in (project, audit, game) or within(audit, out) or within(project, out):
        print(canonical({'error': 'unsafe_output_ancestor'}))
        return 4
    try:
        out.mkdir(parents=True, exist_ok=False)
    except FileExistsError:
        print(canonical({'error': 'output_already_exists', 'out': str(out)}))
        return 4
    start = datetime.now(timezone.utc).isoformat()
    clock = time.monotonic()
    store = Store(out)
    tool_files = [file_hash_record(p.resolve(), 'inventory_tool') for p in sorted(Path(__file__).parent.iterdir())
                  if p.is_file() and p.suffix in ('.py', '.cs', '.csproj', '.Config', '.md')]
    source_tool = args.source_tool.resolve() if args.source_tool else None
    dotnet = shutil.which(args.dotnet)
    dep_hashes = dependencies(source_tool, dotnet)
    exception = None
    try:
        if not project.is_dir() or not audit.is_dir():
            store.gap('missing_project_or_audit_directory', severity='integrity', project_exists=project.is_dir(), audit_exists=audit.is_dir())
        store.progress('audit_manifest_begin')
        records, linked, reused = references.load_audit(store, audit, game)
        store.progress('native_discovery_begin')
        excluded = {out, (project / 'tools/audio_inventory').resolve(), (project / 'etg-test-lab/support/audio_inventory').resolve()}
        ledger = project / 'local/sync-implementation-20261009-084000'
        if ledger.is_dir():
            excluded.update(p.resolve() for p in ledger.glob('audio-inventory-*') if p.is_dir())
        selected = native.discover(store, game, excluded)
        store.progress('native_discovery_end', selected=len(selected), files=store.discovery['files_visited'])
        if not any(role == 'native_bank' for _, role in selected):
            store.gap('no_native_bank_inputs_found', severity='integrity')
        for path, role in selected:
            store.progress('native_input_begin', role=role)
            expected = records.get(str(path), {}).get('sha256')
            inp = store.register(path, role, expected)
            store.fact('native_input_discovery', inp, role=role, path=str(path))
            if role == 'native_bank':
                store.run_parser(inp, lambda p, i: native.bank(store, p, i))
            elif role == 'native_xml':
                store.run_parser(inp, lambda p, i: native.xml_metadata(store, p, i))
            elif role == 'native_table':
                store.run_parser(inp, lambda p, i: native.text_metadata(store, p, i))
            elif role == 'other_audio_directory_input' and store.input(inp)['size'] == 0:
                store.fact('empty_ancillary_audio_input', inp, size=0)
                store.db.execute("UPDATE inputs SET status='metadata_only' WHERE id=? AND status='registered'", (inp,))
            elif role == 'waveform_payload_not_copied':
                store.fact('media_payload_scope', inp, waveform_copied=False, interpretation='hash_and_file_identity_only')
                store.db.execute("UPDATE inputs SET status='metadata_only' WHERE id=? AND status='registered'", (inp,))
            else:
                store.gap('unsupported_native_input_format', inp, discovery_role=role, suffix=path.suffix.lower())
                store.add('unsupported_bank_format', {'input_id': inp}, inp, {'file_offset': 0}, discovery_role=role)
                store.db.execute("UPDATE inputs SET status='unsupported' WHERE id=? AND status='registered'", (inp,))
        catalogs = sorted({p.resolve() for p in args.catalog} | set(ledger.glob('catalog-*/current-catalog.jsonl')))
        if not catalogs:
            store.gap('no_catalog_evidence_found', path=str(ledger))
        if audit.is_dir():
            references.scan_evidence(store, audit, catalogs, linked)
        references.sources(store, project, reused, source_tool, dotnet)
        store.verify_final()
        store.progress('reconciliation_begin')
        reconcile(store)
        store.progress('reconciliation_end')
    except Exception as exc:
        # Do not serialize exception messages containing source/resource bodies.
        exception = type(exc).__name__
        store.gap('inventory_internal_failure', severity='integrity', error_type=exception)
    store.db.commit()
    type_counts = dict(store.db.execute('SELECT kind,count(*) FROM items GROUP BY kind ORDER BY kind'))
    occurrence_counts = dict(store.db.execute('SELECT i.kind,count(*) FROM occurrences o JOIN items i ON i.id=o.item_id GROUP BY i.kind ORDER BY i.kind'))
    gap_counts = dict(store.db.execute('SELECT kind,sum(count) FROM gaps GROUP BY kind ORDER BY kind'))
    input_counts = dict(store.db.execute('SELECT role,count(*) FROM inputs GROUP BY role ORDER BY role'))
    input_status_counts = dict(store.db.execute('SELECT status,count(*) FROM inputs GROUP BY status ORDER BY status'))
    severity_counts = dict(store.db.execute('SELECT severity,sum(count) FROM gaps GROUP BY severity'))
    fact_counts = dict(store.db.execute('SELECT kind,count(*) FROM facts GROUP BY kind ORDER BY kind'))
    if exception:
        exit_code, status = 1, 'internal_failure'
    elif severity_counts.get('integrity'):
        exit_code, status = 3, 'invalid_or_drifted_inputs'
    elif gap_counts:
        exit_code, status = 2, 'completed_with_explicit_gaps'
    else:
        exit_code, status = 0, 'completed_supported_scope_only'
    exported = store.exports(args.chunk_rows)
    store.db.close()
    for record in tool_files + dep_hashes:
        if digest(record['path']) != record['sha256']:
            exit_code, status = 3, 'tool_or_dependency_hash_drift'
    result = {'schema': SCHEMA, 'status': status, 'exit_code': exit_code, 'inventory_only': True,
              'usable_as_sync_coverage': False, 'input_integrity_valid': exit_code in (0, 2),
              'started_utc': start, 'finished_utc': datetime.now(timezone.utc).isoformat(),
              'elapsed_seconds': round(time.monotonic() - clock, 3),
              'project': str(project), 'audit': str(audit), 'game_directory': str(game), 'out': str(out),
              'invocation': {'argv': [sys.executable, '-B', str(Path(__file__).resolve()), *argv],
                             'cwd': str(Path.cwd()), 'exit_code': exit_code,
                             'shell_contract': 'PowerShell 7 -NoProfile -NonInteractive; argv records are exact, not shell snippets'},
              'subprocesses': store.commands, 'input_counts_by_role': input_counts, 'input_counts_by_status': input_status_counts,
              'item_counts_by_type': type_counts, 'occurrence_counts_by_type': occurrence_counts,
              'gap_counts_by_type': gap_counts, 'gap_counts_by_severity': severity_counts, 'fact_counts_by_type': fact_counts,
              'runtime_ownership_unresolved_items': sum(type_counts.values()), 'discovery_counts': dict(store.discovery),
              'tool_hashes': tool_files, 'dependency_hashes': dep_hashes,
              'versions': {'python': sys.version, 'platform': platform.platform(), 'sqlite': sqlite3.sqlite_version,
                           'bank_parser': 'strict_Wwise128_event_vector_v1', 'xml_parser': 'stdlib_expat_DTD_entities_forbidden'},
              'policy': POLICY, 'scope_limitations': LIMITATIONS, 'outputs': exported,
              'working_metadata_database': file_hash_record(out / 'metadata.sqlite', 'disk_backed_metadata_no_native_bodies')}
    write_json(out / 'result.json', result)
    write_json(out / 'index.json', {'schema': SCHEMA, 'result': {'path': 'result.json', 'sha256': digest(out / 'result.json')},
                                 'chunks': exported, 'exit_code': exit_code, 'scope': 'offline_audio_metadata_only'})
    print(canonical({'status': status, 'exit_code': exit_code, 'out': str(out), 'item_counts': type_counts,
                     'input_counts': input_counts, 'gap_counts': gap_counts}))
    return exit_code


def main(argv=None):
    argv = list(sys.argv[1:] if argv is None else argv)
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--project', type=Path, required=True)
    parser.add_argument('--audit', type=Path, required=True)
    parser.add_argument('--out', type=Path, required=True)
    parser.add_argument('--source-tool', type=Path, help='Locally built AudioSourceRefs.dll; absent dependency is a counted gap.')
    parser.add_argument('--dotnet', default='dotnet')
    parser.add_argument('--catalog', type=Path, action='append', default=[])
    parser.add_argument('--chunk-rows', type=int, default=10000)
    args = parser.parse_args(argv)
    if not 1 <= args.chunk_rows <= 100000:
        parser.error('--chunk-rows must be between 1 and 100000')
    return run(args, argv)


if __name__ == '__main__':
    raise SystemExit(main())
