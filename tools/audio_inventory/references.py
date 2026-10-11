"""Conservative source/authored references with linked, verified snapshot provenance."""
from __future__ import annotations

import hashlib
import json
import os
import re
import subprocess
from pathlib import Path

from common import InvalidInput, canonical, canonical_path, digest, filesystem_path, identity, jsonl_rows, within

PRIMARY_STREAMS = ('resource-inventory.jsonl', 'resource-details.jsonl', 'derived-inventory.jsonl',
                   'code-inventory.jsonl', 'code-relations.jsonl', 'resource-unresolved.jsonl')
AUDIO_KEY = re.compile(r'audio.?event|event.?audio|sound.?event|wwise.?event', re.I)
CONVENTIONAL = re.compile(r'^(?:Play|Stop|Pause|Resume)_')
PROVENANCE_KEYS = ('container', 'file', 'pathId', 'byteStart', 'byteSize', 'version', 'property', 'path',
                   'hash', 'token', 'ilOffset', 'line', 'start', 'length', 'endLine')
APIS = ('PostEvent', 'ExecuteActionOnEvent', 'SetSwitch', 'SetState', 'LoadBank', 'UnloadBank', 'SetRTPCValue')


def load_audit(store, audit, game):
    inp = store.register(audit / 'inputs.json', 'audit_identity_manifest')
    if not store.valid(inp):
        return {}, {}, []
    if store.input(inp)['size'] > 32 * 1024 * 1024:
        store.gap('oversize_audit_identity_manifest', inp, severity='integrity')
        return {}, {}, []
    manifest = {}
    def parse(path, unused):
        nonlocal manifest
        with path.open('r', encoding='utf-8-sig') as f:
            manifest = json.load(f)
        if not isinstance(manifest, dict) or not isinstance(manifest.get('files'), list):
            raise InvalidInput('invalid_audit_identity_manifest')
    store.run_parser(inp, parse)
    if store.input(inp)['status'] != 'parsed':
        return {}, {}, []
    records = {}
    for record in manifest['files']:
        if not isinstance(record, dict) or not isinstance(record.get('path'), str):
            store.gap('malformed_audit_input_identity', inp, severity='integrity')
            continue
        p = Path(record['path'])
        if not p.is_absolute():
            p = audit / p
        p = canonical_path(p)
        records[str(p)] = record
    linked = {}
    sources = []
    linked_count = 0
    for path, record in sorted(records.items()):
        role = record.get('role')
        if role not in ('resource_container', 'managed_assembly', 'reused_decompilation'):
            continue
        resolved = filesystem_path(path).resolve()
        if not within(resolved, game):
            store.gap('audit_link_outside_named_game_directory', inp, path=path)
            continue
        linked_count += 1
        if linked_count % 250 == 0:
            store.progress('audit_link_hash_verification', inputs=linked_count)
            store.db.commit()
        expected = record.get('sha256')
        if not isinstance(expected, str) or not re.fullmatch('[0-9a-fA-F]{64}', expected):
            store.gap('missing_audit_link_hash', inp, severity='integrity', path=path)
            continue
        linked_id = store.register(path, 'audit_linked_' + role, expected)
        linked[path] = linked_id
        store.fact('audit_input_identity_link', inp, linked_input_id=linked_id, expected_sha256=expected.lower(), role=role)
        if store.valid(linked_id):
            store.db.execute("UPDATE inputs SET status='linked_verified' WHERE id=?", (linked_id,))
            if role == 'reused_decompilation' and Path(path).suffix.lower() == '.cs':
                sources.append(Path(path))
    store.db.commit()
    store.progress('audit_links_complete', linked_inputs=linked_count, reused_sources=len(sources))
    return records, linked, sources


def walk(value, path='$', depth=0):
    if depth > 64:
        yield path, None, 'depth_limit'
    elif isinstance(value, dict):
        for key, child in value.items():
            # JSON pointer, unlike dotted paths, remains exact when a key contains dots/brackets.
            loc = path + '/' + str(key).replace('~', '~0').replace('/', '~1')
            if isinstance(child, (dict, list)):
                yield from walk(child, loc, depth + 1)
            else:
                yield loc, child, str(key)
    elif isinstance(value, list):
        for index, child in enumerate(value):
            loc = path + '/' + str(index)
            if isinstance(child, (dict, list)):
                yield from walk(child, loc, depth + 1)
            else:
                yield loc, child, str(index)


def evidence(store, path, inp, linked):
    n = 0
    invalid = False
    for row, line_loc in jsonl_rows(path):
        n += 1
        if n % 100000 == 0:
            store.progress('evidence_stream', stream=path.name, physical_rows=n)
        if row is None:
            invalid = True
            store.gap(line_loc['error'], inp, severity='integrity', **{k: v for k, v in line_loc.items() if k != 'error'})
            continue
        evidence_value = row.get('evidence')
        evidence_value = evidence_value if isinstance(evidence_value, dict) else {}
        loc = {**line_loc, 'audit_row_id': row.get('id'),
               'upstream_evidence': {k: evidence_value[k] for k in PROVENANCE_KEYS if k in evidence_value}}
        original_path = evidence_value.get('container') or evidence_value.get('path')
        linked_id = linked.get(str(canonical_path(original_path))) if isinstance(original_path, str) else None
        link_status = store.input(linked_id)['status'] if linked_id else 'not_verified'
        if linked_id:
            loc['linked_input_id'] = linked_id
        loc['linked_input_status'] = link_status
        if path.name == 'resource-unresolved.jsonl':
            store.gap('upstream_resource_scope_unresolved', inp, upstream_kind=row.get('kind'),
                      upstream_subject=row.get('subject'), **line_loc)
            continue
        script = row.get('script')
        if path.name == 'resource-inventory.jsonl' and isinstance(script, dict) and script.get('class'):
            store.db.execute('INSERT OR REPLACE INTO resource_classes VALUES(?,?,?)',
                             (row.get('id'), script['class'], inp))
        found = store.db.execute('SELECT class FROM resource_classes WHERE id=?', (row.get('id'),)).fetchone()
        class_name = found[0] if found else (script.get('class') if isinstance(script, dict) else None)
        tree = row.get('tree')
        if class_name in ('AkEvent', 'AkAmbient') and isinstance(tree, dict):
            for key in ('eventID', 'eventId', 'ID'):
                value = tree.get(key)
                if isinstance(value, int) and not isinstance(value, bool) and 0 <= value <= 0xffffffff:
                    store.add('numeric_event_reference', {'id': value}, inp, {**loc, 'json_pointer': '$/tree/' + key},
                              reference_kind='authored_Wwise_component', component_class=class_name,
                              ownership='serialized_component_known_runtime_owner_unresolved')
            for key in ('eventName', 'eventNameInternal'):
                value = tree.get(key)
                if isinstance(value, str) and value:
                    store.add('named_event', {'name': value}, inp, {**loc, 'json_pointer': '$/tree/' + key},
                              reference_kind='authored_Wwise_component_name')
        if class_name in ('AkSwitch', 'AkState') and isinstance(tree, dict):
            group = tree.get('groupID')
            value = tree.get('valueID')
            if isinstance(group, int) and isinstance(value, int):
                store.add('switch_reference' if class_name == 'AkSwitch' else 'state_reference',
                          {'group_id': group, 'value_id': value}, inp, {**loc, 'json_pointer': '$/tree'},
                          reference_kind='authored_Wwise_component_no_name_ID_guess')
        for pointer, value, key in walk(row):
            if key == 'depth_limit':
                store.gap('evidence_json_depth_limit', inp, json_pointer=pointer, **line_loc)
                continue
            if not isinstance(value, str) or not value:
                continue
            is_audio = bool(AUDIO_KEY.search(key))
            is_event_literal = bool(CONVENTIONAL.match(value))
            is_bank = key.lower() == 'bankname' and class_name in ('AkBank', 'Bank')
            if not (is_audio or is_event_literal or is_bank):
                continue
            if len(value) > 4096:
                store.add('unbound_reference', {'input_id': inp, 'record_offset': line_loc['byte_offset'], 'json_pointer': pointer},
                          inp, {**loc, 'json_pointer': pointer}, reason='audio_scalar_exceeds_4096_characters',
                          value_sha256=hashlib.sha256(value.encode('utf-8')).hexdigest())
                continue
            store.add('bank_dependency' if is_bank else 'named_event', {'name': value}, inp,
                      {**loc, 'json_pointer': pointer}, reference_kind='authored_audio_field' if is_audio else 'conventional_event_literal_candidate',
                      metadata_owner=row.get('owner'), component_class=class_name,
                      ownership='serialized_owner_if_present_not_runtime_owner_proof')
        if path.name == 'code-relations.jsonl':
            target = row.get('to')
            if isinstance(target, str) and ('AkSoundEngine' in target or 'AkBankManager' in target) and any(api in target for api in APIS):
                store.add('unbound_reference', {'input_id': inp, 'row_offset': line_loc['byte_offset'], 'target': target}, inp, loc,
                          reason='audit_call_target_without_argument_value_flow', upstream_from=row.get('from'), upstream_kind=row.get('kind'))
    if invalid:
        store.db.execute("UPDATE inputs SET status='invalid' WHERE id=?", (inp,))
    store.fact('evidence_stream_summary', inp, physical_rows=n)


def scan_evidence(store, audit, catalogs, linked):
    store.db.execute('CREATE TABLE resource_classes(id TEXT PRIMARY KEY,class TEXT,input_id TEXT)')
    wanted = [audit / name for name in PRIMARY_STREAMS] + catalogs
    for path in wanted:
        if not filesystem_path(path).is_file():
            store.gap('missing_optional_evidence_stream', path=str(path), reason='No invented empty result; scope remains open.')
            continue
        store.progress('evidence_stream_begin', stream=path.name)
        inp = store.register(path, 'catalog_evidence' if path in catalogs else 'audit_evidence')
        store.run_parser(inp, lambda p, i: evidence(store, p, i, linked))
        store.progress('evidence_stream_end', stream=path.name, status=store.input(inp)['status'])
    for path in sorted(filesystem_path(audit).iterdir()):
        if path.is_file() and path.name not in PRIMARY_STREAMS + ('inputs.json',):
            store.fact('audit_stream_scope_exclusion', None, path=str(canonical_path(path)), size=path.stat().st_size,
                       reason='Not a primary authored/source reference stream; no coverage/disposition claims consumed.')


def sources(store, project, reused, source_tool, dotnet):
    paths = set(reused)
    for root in (project / 'src', project / 'decompiled'):
        if not filesystem_path(root).is_dir():
            store.gap('missing_source_root', path=str(root))
            continue
        paths.update(canonical_path(p.resolve()) for p in filesystem_path(root).rglob('*.cs') if p.is_file() and not p.is_symlink())
    inputs_path = store.out / 'source-inputs.jsonl'
    raw_path = store.out / 'source-tool-output.jsonl'
    log_path = store.out / 'source-tool.log'
    source_ids = set()
    with inputs_path.open('x', encoding='utf-8', newline='\n') as f:
        for index, path in enumerate(sorted(paths)):
            if index % 1000 == 0:
                store.progress('source_input_hashes', files=index)
                store.db.commit()
            role = 'current_product_source' if within(path, project / 'src') else 'decompiled_source_reference'
            inp = store.register(path, role)
            record = store.input(inp)
            if not store.valid(inp):
                continue
            source_ids.add(inp)
            f.write(canonical({'id': inp, 'path': str(path), 'sha256': record['sha256']}) + '\n')
    if not paths:
        return
    if not source_tool or not filesystem_path(source_tool).is_file() or not dotnet:
        store.gap('missing_Roslyn_source_extractor', count=len(paths), path=str(source_tool))
        return
    args = [str(dotnet), str(source_tool), '--inputs', str(inputs_path), '--out', str(raw_path)]
    store.progress('source_extractor_begin', files=len(source_ids))
    with log_path.open('xb') as log:
        completed = subprocess.run(args, stdin=subprocess.DEVNULL, stdout=log, stderr=subprocess.STDOUT, check=False)
    store.progress('source_extractor_end', exit_code=completed.returncode)
    store.commands.append({'argv': args, 'exit_code': completed.returncode, 'log': log_path.name,
                           'log_sha256': digest(log_path), 'input_manifest': inputs_path.name,
                           'input_manifest_sha256': digest(inputs_path)})
    if completed.returncode not in (0, 2) or not raw_path.is_file():
        store.gap('source_extractor_failed', severity='integrity', exit_code=completed.returncode, count=len(paths))
        return
    store.fact('source_extractor_output', None, path=raw_path.name, sha256=digest(raw_path))
    ended = set()
    failed = set()
    for row, loc in jsonl_rows(raw_path):
        if row is None:
            store.gap('malformed_source_extractor_record', severity='integrity', **loc)
            continue
        inp = row.get('input_id')
        if inp not in source_ids:
            store.gap('source_extractor_unknown_input_identity', severity='integrity', **loc)
            continue
        if row['record_type'] == 'reference':
            store.add(row['kind'], row['key'], inp, row['provenance'], **row['detail'])
        elif row['record_type'] == 'gap':
            code = row['code']
            severity = 'integrity' if 'hash_drift' in code else 'gap'
            store.gap(code, inp, severity=severity, evidence=row.get('evidence'))
            if code != 'unscanned_disabled_preprocessor_text':
                failed.add(inp)
        elif row['record_type'] == 'file_end':
            ended.add(inp)
    for inp in source_ids:
        if inp not in ended:
            store.gap('source_extractor_missing_file_end', inp, severity='integrity')
            failed.add(inp)
        store.db.execute('UPDATE inputs SET status=? WHERE id=?', ('invalid' if inp in failed else 'parsed', inp))
    store.db.commit()
