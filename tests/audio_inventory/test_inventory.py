"""CLI-level rejection/identity/provenance fixtures. All fixture bytes are synthetic.

Usage: py -3.13 -B tests/audio_inventory/test_inventory.py --out FRESH_EVIDENCE_DIR
       --source-tool ABSOLUTE_AUDIO_SOURCE_REFS_DLL
The test evidence directory and each CLI output must not already exist.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import struct
import subprocess
import sys
import unittest
from pathlib import Path
from xml.sax.saxutils import escape, quoteattr

PROJECT = Path(__file__).resolve().parents[2]
TOOL = PROJECT / 'tools/audio_inventory/inventory.py'
ARGS = None
COMMANDS = []


def sha(path):
    h = hashlib.sha256()
    with path.open('rb') as f:
        for b in iter(lambda: f.read(1024 * 1024), b''):
            h.update(b)
    return h.hexdigest()


def jsonfile(path, data):
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open('x', encoding='utf-8') as f:
        json.dump(data, f, sort_keys=True)
        f.write('\n')


def chunk(tag, data):
    return tag + struct.pack('<I', len(data)) + data


def varint(n):
    values = [n & 127]
    n >>= 7
    while n:
        values.append((n & 127) | 128)
        n >>= 7
    return bytes(reversed(values))


def make_bank(bank_id=10, event_ids=(101,), version=128, action_count=0, duplicate=False):
    header = struct.pack('<7I', version, bank_id, 0, 0, 0, 0, 0)
    objects = []
    for event_id in event_ids:
        payload = struct.pack('<I', event_id) + varint(action_count) + b''.join(struct.pack('<I', 500 + n) for n in range(action_count))
        objects.append(b'\x04' + struct.pack('<I', len(payload)) + payload)
    if duplicate:
        objects.append(objects[0])
    return chunk(b'BKHD', header) + chunk(b'HIRC', struct.pack('<I', len(objects)) + b''.join(objects))


def make_xml(banks, version='128', schema='11'):
    text = [f'<?xml version="1.0"?><SoundBanksInfo SchemaVersion="{schema}" SoundbankVersion="{version}"><SoundBanks>']
    for bid, filename, events in banks:
        text.append(f'<SoundBank Id="{bid}" Language="SFX"><ShortName>{escape(Path(filename).stem)}</ShortName><Path>{escape(filename)}</Path><IncludedEvents>')
        for eid, name in events:
            text.append(f'<Event Id="{eid}" Name={quoteattr(name)} ObjectPath="Synthetic\\Event"/>')
        text.append('</IncludedEvents></SoundBank>')
    text.append('</SoundBanks></SoundBanksInfo>')
    return ''.join(text)


class Fixtures(unittest.TestCase):
    def setUp(self):
        if ARGS is None:
            self.skipTest('CLI fixtures require --out and --source-tool; see tests/audio_inventory/README.md')
        # Keep retained evidence below Windows' non-long-path-enabled tool limit.
        self.root = ARGS.out / hashlib.sha256(self._testMethodName.encode()).hexdigest()[:6]
        self.root.mkdir()
        self.game = self.root / 'g'
        self.project = self.game / 'p'
        self.audit = self.project / 'audit'
        self.audio = self.game / 'Audio'
        for path in (self.project / 'src', self.project / 'decompiled', self.audit, self.audio):
            path.mkdir(parents=True, exist_ok=True)
        self.native = self.audio / 'SFX.bnk'
        self.native.write_bytes(make_bank())
        (self.audio / 'SoundbanksInfo.xml').write_text(make_xml([(10, 'SFX.bnk', [(101, 'Play_One')])]), encoding='utf-8')
        (self.audio / 'SFX.txt').write_text('Event\tID\tName\tNotes\n\t101\tPlay_One\t\n', encoding='utf-8')
        jsonfile(self.audit / 'inputs.json', {'files': []})
        for name in ('resource-inventory', 'resource-details', 'derived-inventory', 'code-inventory', 'code-relations', 'resource-unresolved'):
            (self.audit / (name + '.jsonl')).touch()
        self.catalog = self.root / 'catalog.jsonl'
        self.catalog.touch()
        self.source('AkSoundEngine.PostEvent("Play_One", go);')

    def source(self, body):
        (self.project / 'src/Fixture.cs').write_text('class Fixture { void M(object go, string dynamicName) { ' + body + ' } }', encoding='utf-8')

    def cli(self, label='inventory', expected=None):
        out = self.root / label
        cmd = [sys.executable, '-B', str(TOOL), '--project', str(self.project), '--audit', str(self.audit),
               '--out', str(out), '--source-tool', str(ARGS.source_tool), '--catalog', str(self.catalog), '--chunk-rows', '3']
        log = self.root / (label + '-command.log')
        with log.open('xb') as f:
            result = subprocess.run(cmd, stdin=subprocess.DEVNULL, stdout=f, stderr=subprocess.STDOUT, check=False)
        COMMANDS.append({'test': self._testMethodName, 'argv': cmd, 'exit_code': result.returncode,
                         'log': str(log), 'log_sha256': sha(log)})
        self.assertTrue((out / 'result.json').is_file(), msg=f'No manifest; inspect {log}')
        manifest = json.loads((out / 'result.json').read_text(encoding='utf-8'))
        self.assertEqual(result.returncode, manifest['exit_code'])
        self.assertNotEqual(result.returncode, 1, msg=f'Internal tool failure; inspect {out}')
        if expected is not None:
            self.assertEqual(result.returncode, expected, msg=f'Unexpected status; inspect {out}')
        rows = {}
        for kind, index in manifest['outputs'].items():
            data = []
            for part in index['chunks']:
                path = out / part['path']
                self.assertEqual(sha(path), part['sha256'])
                with path.open('r', encoding='utf-8') as f:
                    data.extend(json.loads(line) for line in f)
            self.assertEqual(len(data), index['rows'])
            rows[kind] = data
        for item in rows['items']:
            self.assertTrue(item['synchronization_required'])
            self.assertFalse(item['terminal'])
            self.assertFalse(item['product_verification'])
            self.assertFalse(item['network_independent_exclusion'])
            self.assertEqual(item['runtime_ownership'], 'unresolved')
        self.assertFalse(manifest['usable_as_sync_coverage'])
        return manifest, rows

    def mappings(self, rows):
        return [r for r in rows['facts'] if r['kind'] == 'exact_name_id_mapping']

    def test_valid_with_provenance_and_stable_repeat(self):
        before = sha(self.native)
        manifest, rows = self.cli(expected=0)
        self.assertEqual(before, sha(self.native))
        self.assertEqual(len(self.mappings(rows)), 1)
        self.assertEqual(manifest['item_counts_by_type']['numeric_event'], 1)
        self.assertGreaterEqual(manifest['occurrence_counts_by_type']['named_event'], 3)
        self.assertTrue(any('utf16_start' in r['provenance'] for r in rows['occurrences']))
        self.assertTrue(any('object_offset' in r['provenance'] for r in rows['occurrences']))
        self.assertTrue(any('byte_offset' in r['provenance'] and 'xml_path' in r['provenance'] for r in rows['occurrences']))
        second, _ = self.cli('repeat', expected=0)
        self.assertEqual([c['sha256'] for c in manifest['outputs']['items']['chunks']],
                         [c['sha256'] for c in second['outputs']['items']['chunks']])
        self.assertEqual([c['sha256'] for c in manifest['outputs']['occurrences']['chunks']],
                         [c['sha256'] for c in second['outputs']['occurrences']['chunks']])

    def test_multiple_banks_duplicate_numeric_ids_preserve_ownership(self):
        (self.audio / 'SECOND.bnk').write_bytes(make_bank(20))
        (self.audio / 'SoundbanksInfo.xml').write_text(make_xml([(10, 'SFX.bnk', [(101, 'Play_One')]),
                                                               (20, 'SECOND.bnk', [(101, 'Play_One')])]), encoding='utf-8')
        manifest, rows = self.cli()
        self.assertEqual(manifest['item_counts_by_type']['numeric_event'], 2)
        self.assertEqual(len(self.mappings(rows)), 2)
        ids = {r['data']['numeric_event_item_id'] for r in self.mappings(rows)}
        self.assertEqual(len(ids), 2)

    def test_exact_duplicate_banks_keep_occurrences(self):
        sandbox = self.game / 'sandbox/Audio'
        sandbox.mkdir(parents=True)
        (sandbox / 'SFX.bnk').write_bytes(self.native.read_bytes())
        manifest, rows = self.cli()
        self.assertEqual(manifest['item_counts_by_type']['numeric_event'], 1)
        self.assertEqual(manifest['occurrence_counts_by_type']['numeric_event'], 2)
        self.assertEqual(len({r['input_id'] for r in rows['occurrences'] if 'object_offset' in r['provenance']}), 2)

    def test_duplicate_id_in_one_bank_is_invalid(self):
        self.native.write_bytes(make_bank(duplicate=True))
        manifest, rows = self.cli(expected=3)
        self.assertNotIn('numeric_event', manifest['item_counts_by_type'])
        self.assertFalse(self.mappings(rows))
        self.assertTrue(any(r['detail'].get('code') == 'duplicate_HIRC_object_id' for r in rows['gaps']))

    def test_malformed_truncated_bank_never_maps(self):
        self.native.write_bytes(make_bank()[:-1])
        manifest, rows = self.cli(expected=3)
        self.assertFalse(self.mappings(rows))
        self.assertNotIn('numeric_event', manifest['item_counts_by_type'])

    def test_malformed_event_vector_never_maps(self):
        data = bytearray(make_bank())
        data[-1] = 2
        self.native.write_bytes(data)
        _, rows = self.cli(expected=3)
        self.assertFalse(self.mappings(rows))
        self.assertTrue(any(r['detail'].get('code') == 'event_action_count_length_mismatch' for r in rows['gaps']))

    def test_multibyte_event_count_exactly_consumed(self):
        self.native.write_bytes(make_bank(action_count=128))
        manifest, rows = self.cli(expected=0)
        self.assertEqual(manifest['fact_counts_by_type']['event_action_reference'], 128)
        self.assertEqual(len(self.mappings(rows)), 1)

    def test_unsupported_bank_version_is_explicit(self):
        self.native.write_bytes(make_bank(version=999))
        manifest, rows = self.cli(expected=2)
        self.assertEqual(manifest['gap_counts_by_type']['unsupported_bank_version'], 1)
        self.assertFalse(self.mappings(rows))
        self.assertNotIn('numeric_event', manifest['item_counts_by_type'])

    def test_unknown_and_similar_names_not_guessed(self):
        self.source('AkSoundEngine.PostEvent("Play_On", go); AkSoundEngine.PostEvent("play_one", go); AkSoundEngine.PostEvent("NeverAuthored", go);')
        _, rows = self.cli(expected=2)
        names = {r['id']: r['identity']['name'] for r in rows['items'] if r['kind'] == 'named_event'}
        mapped = {names[r['data']['named_item_id']] for r in self.mappings(rows)}
        self.assertEqual(mapped, {'Play_One'})
        for name in ('Play_On', 'play_one', 'NeverAuthored'):
            self.assertIn(name, names.values())

    def test_dynamic_name_not_partially_accepted(self):
        self.source('AkSoundEngine.PostEvent("Play_" + dynamicName, go);')
        manifest, rows = self.cli()
        self.assertEqual(manifest['item_counts_by_type']['unbound_reference'], 1)
        names = {r['identity']['name'] for r in rows['items'] if r['kind'] == 'named_event'}
        self.assertNotIn('Play_', names)

    def test_switch_state_not_event_ids(self):
        self.source('AkSoundEngine.SetSwitch(101, 102, go); AkSoundEngine.SetState("Play_One", "Quiet"); AkSoundEngine.PostEvent(101, go);')
        manifest, rows = self.cli()
        self.assertEqual(manifest['item_counts_by_type']['switch_reference'], 1)
        self.assertEqual(manifest['item_counts_by_type']['state_reference'], 1)
        self.assertEqual(manifest['item_counts_by_type']['numeric_event_reference'], 1)
        self.assertEqual(manifest['item_counts_by_type']['numeric_event'], 1)
        state = next(r for r in rows['items'] if r['kind'] == 'state_reference')
        self.assertFalse(any(r['data']['named_item_id'] == state['id'] for r in self.mappings(rows)))

    def test_conflicting_exact_name_declarations_are_ambiguous(self):
        (self.audio / 'SECOND.bnk').write_bytes(make_bank(20, (201,)))
        (self.audio / 'SoundbanksInfo.xml').write_text(make_xml([(10, 'SFX.bnk', [(101, 'Play_One')]),
                                                               (20, 'SECOND.bnk', [(201, 'Play_One')])]), encoding='utf-8')
        manifest, rows = self.cli(expected=2)
        self.assertEqual(manifest['gap_counts_by_type']['ambiguous_exact_name_id_declarations'], 2)
        self.assertFalse(self.mappings(rows))

    def test_text_without_xml_never_binds_by_neighbor(self):
        (self.audio / 'SoundbanksInfo.xml').unlink()
        _, rows = self.cli(expected=2)
        self.assertFalse(self.mappings(rows))

    def test_unsupported_xml_schema_never_binds(self):
        (self.audio / 'SoundbanksInfo.xml').write_text(make_xml([(10, 'SFX.bnk', [(101, 'Play_One')])], schema='99'), encoding='utf-8')
        manifest, rows = self.cli(expected=2)
        self.assertFalse(self.mappings(rows))
        self.assertEqual(manifest['gap_counts_by_type']['unsupported_soundbanks_xml_version'], 1)

    def test_xml_trailing_malformed_rollback(self):
        path = self.audio / 'SoundbanksInfo.xml'
        path.write_text(path.read_text(encoding='utf-8') + '<broken>', encoding='utf-8')
        _, rows = self.cli(expected=3)
        self.assertFalse(self.mappings(rows))

    def test_xml_external_entity_forbidden(self):
        path = self.audio / 'SoundbanksInfo.xml'
        path.write_text('<!DOCTYPE x [<!ENTITY e SYSTEM "file:///does-not-exist">]>' + make_xml([]).split('?>')[1], encoding='utf-8')
        _, rows = self.cli(expected=3)
        self.assertFalse(self.mappings(rows))
        self.assertTrue(any(r['detail'].get('code') == 'xml_DTD_or_entity_forbidden' for r in rows['gaps']))

    def test_missing_required_input_not_empty_success(self):
        (self.audit / 'inputs.json').unlink()
        _, rows = self.cli(expected=3)
        self.assertFalse(self.mappings(rows))
        self.assertTrue(any(r['kind'] == 'missing_input' for r in rows['gaps']))

    def test_hash_drift_fails_closed(self):
        path = self.audit / 'inputs.json'
        path.write_text(json.dumps({'files': [{'path': str(self.native), 'role': 'protected', 'sha256': '0' * 64}]}), encoding='utf-8')
        manifest, rows = self.cli(expected=3)
        self.assertFalse(self.mappings(rows))
        self.assertNotIn('numeric_event', manifest['item_counts_by_type'])
        self.assertEqual(manifest['gap_counts_by_type']['linked_input_hash_drift'], 1)

    def test_missing_declared_bank_is_counted(self):
        (self.audio / 'SoundbanksInfo.xml').write_text(make_xml([(10, 'SFX.bnk', [(101, 'Play_One')]),
                                                               (20, 'MISSING.bnk', [(201, 'Play_Missing')])]), encoding='utf-8')
        manifest, rows = self.cli(expected=2)
        self.assertEqual(manifest['gap_counts_by_type']['declared_bank_missing_or_unparsed'], 1)
        self.assertEqual(len(self.mappings(rows)), 1)

    def test_unknown_text_section_is_a_gap_not_an_event(self):
        with (self.audio / 'SFX.txt').open('a', encoding='utf-8') as f:
            f.write('New Metadata\tID\tName\n\t101\tPlay_NotAnEvent\n')
        manifest, rows = self.cli(expected=2)
        self.assertEqual(manifest['gap_counts_by_type']['unsupported_metadata_table_section'], 1)
        self.assertNotIn('Play_NotAnEvent', {r['identity']['name'] for r in rows['items'] if r['kind'] == 'named_event'})

    def test_unsupported_packed_input_is_counted(self):
        (self.audio / 'unknown.pck').write_bytes(b'AKPKsynthetic-unsupported')
        manifest, _ = self.cli(expected=2)
        self.assertEqual(manifest['gap_counts_by_type']['unsupported_native_input_format'], 1)

    def test_long_native_paths_are_not_silent_discovery_gaps(self):
        # Extended Win32 paths construct the fixture without changing system policy.
        # This is our synthetic data, not a native bank copy.
        normal = self.game / ('long_' + 'a' * 70) / ('deep_' + 'b' * 70) / 'Audio'
        physical = Path('\\\\?\\' + str(normal.absolute())) if os.name == 'nt' else normal
        physical.mkdir(parents=True)
        (physical / 'Long.bnk').write_bytes(make_bank(20, (202,)))
        (physical / 'SoundbanksInfo.xml').write_text(make_xml([(20, 'Long.bnk', [(202, 'Play_Long')])]), encoding='utf-8')
        manifest, rows = self.cli(expected=0)
        self.assertEqual(manifest['input_counts_by_role']['native_bank'], 2)
        self.assertEqual(manifest['item_counts_by_type']['numeric_event'], 2)
        self.assertEqual(len(self.mappings(rows)), 2)
        self.assertNotIn('native_discovery_access_failure', manifest['gap_counts_by_type'])
        native_paths = [r['path'] for r in rows['inputs'] if r['role'] == 'native_bank']
        self.assertTrue(any(len(p) > 260 for p in native_paths))
        self.assertTrue(all(not p.startswith('\\\\?\\') for p in native_paths))

    def test_renamed_bank_discovered_by_signature(self):
        self.native.rename(self.audio / 'renamed.payload')
        (self.audio / 'SoundbanksInfo.xml').write_text(make_xml([(10, 'renamed.payload', [(101, 'Play_One')])]), encoding='utf-8')
        manifest, rows = self.cli()
        self.assertEqual(manifest['input_counts_by_role']['native_bank'], 1)
        self.assertEqual(len(self.mappings(rows)), 1)

    def test_repeated_literal_occurrences_not_lost(self):
        self.source('AkSoundEngine.PostEvent("Play_One", go); AkSoundEngine.PostEvent("Play_One", go);')
        _, rows = self.cli(expected=0)
        occurrences = [r for r in rows['occurrences'] if r['detail'].get('origin') == 'source_call_argument']
        self.assertEqual(len(occurrences), 2)
        self.assertEqual(len({r['item_id'] for r in occurrences}), 1)
        self.assertEqual(len({r['provenance']['utf16_start'] for r in occurrences}), 2)

    def test_source_comments_and_malformed_syntax_not_accepted(self):
        self.source('/* AkSoundEngine.PostEvent("Play_Fake", go); */ AkSoundEngine.PostEvent("Play_One", go);')
        _, rows = self.cli('comments', expected=0)
        self.assertNotIn('Play_Fake', {r['identity']['name'] for r in rows['items'] if r['kind'] == 'named_event'})
        (self.project / 'src/Fixture.cs').write_text('class { AkSoundEngine.PostEvent("Play_Broken", go);', encoding='utf-8')
        manifest, rows = self.cli('malformed', expected=2)
        self.assertEqual(manifest['gap_counts_by_type']['source_syntax_errors'], 1)
        self.assertNotIn('Play_Broken', {r['identity']['name'] for r in rows['items'] if r['kind'] == 'named_event'})

    def test_jsonl_malformed_record_not_accepted(self):
        (self.audit / 'resource-details.jsonl').write_bytes(b'{"id":"x","tree":{"eventAudio":"Play_One"}}\n{broken\n')
        manifest, rows = self.cli(expected=3)
        self.assertEqual(manifest['gap_counts_by_type']['malformed_jsonl_record'], 1)
        self.assertFalse(self.mappings(rows))

    def test_large_jsonl_stream_and_oversize_record(self):
        path = self.audit / 'resource-details.jsonl'
        line = b'{"id":"synthetic","tree":{"nonAudio":"' + b'x' * 2200 + b'"}}\n'
        with path.open('wb') as f:
            for unused in range(10000):
                f.write(line)
            f.write(b'{"id":"audio","tree":{"eventAudio":"Play_One"}}\n')
        manifest, rows = self.cli('stream', expected=0)
        self.assertGreater(path.stat().st_size, 20 * 1024 * 1024)
        self.assertTrue(any(r['kind'] == 'evidence_stream_summary' and r['data']['physical_rows'] == 10001 for r in rows['facts']))
        with path.open('ab') as f:
            f.write(b'{"oversize":"')
            for unused in range(17):
                f.write(b'x' * (1024 * 1024))
            f.write(b'"}\n')
        manifest, rows = self.cli('oversize', expected=3)
        self.assertEqual(manifest['gap_counts_by_type']['oversize_jsonl_record'], 1)
        self.assertFalse(self.mappings(rows))

    def test_exclusive_output_refuses_overwrite(self):
        _, _ = self.cli(expected=0)
        out = self.root / 'inventory'
        before = sha(out / 'result.json')
        cmd = [sys.executable, '-B', str(TOOL), '--project', str(self.project), '--audit', str(self.audit), '--out', str(out)]
        result = subprocess.run(cmd, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, check=False)
        COMMANDS.append({'test': self._testMethodName, 'argv': cmd, 'exit_code': result.returncode})
        self.assertEqual(result.returncode, 4)
        self.assertEqual(before, sha(out / 'result.json'))


def main():
    global ARGS
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--out', type=Path, required=True)
    parser.add_argument('--source-tool', type=Path, required=True)
    ARGS = parser.parse_args()
    ARGS.out = ARGS.out.resolve()
    ARGS.source_tool = ARGS.source_tool.resolve()
    ARGS.out.mkdir(parents=True, exist_ok=False)
    suite = unittest.defaultTestLoader.loadTestsFromTestCase(Fixtures)
    result = unittest.TextTestRunner(verbosity=2).run(suite)
    jsonfile(ARGS.out / 'test-result.json', {'tests_run': result.testsRun, 'successful': result.wasSuccessful() and not result.skipped,
        'skipped': len(result.skipped),
        'failures': [{'test': str(test), 'traceback': error} for test, error in result.failures],
        'errors': [{'test': str(test), 'traceback': error} for test, error in result.errors],
        'commands': COMMANDS, 'test_tool_sha256': sha(Path(__file__).resolve()), 'source_tool_sha256': sha(ARGS.source_tool),
        'fixture_bytes': 'synthetic_only_no_native_copies'})
    return 0 if result.wasSuccessful() and not result.skipped else 1


if __name__ == '__main__':
    raise SystemExit(main())
