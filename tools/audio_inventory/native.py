"""Strict Wwise 128 envelopes/events and explicit generated metadata declarations.

No hash inversion, case folding, neighbor matching, sound decoding, or waveform copies.
Only SoundBanksInfo schema 11/version 128 can bind a named declaration to a bank.
"""
from __future__ import annotations

import os
import struct
from collections import Counter
from pathlib import Path
from xml.parsers import expat

from common import InvalidInput, canonical_path, filesystem_path, identity, within

VERSION = 128
SCHEMA_VERSION = '11'
MAX_XML_TEXT = 65536


def uint(value):
    if not isinstance(value, (str, int)) or isinstance(value, bool):
        raise InvalidInput('invalid_uint32')
    if isinstance(value, str) and not value.isdecimal():
        raise InvalidInput('invalid_uint32')
    number = int(value)
    if not 0 <= number <= 0xffffffff:
        raise InvalidInput('invalid_uint32')
    return number


def read_exact(f, n, end):
    if n < 0 or f.tell() + n > end:
        raise InvalidInput('truncated_bank_object', f.tell())
    data = f.read(n)
    if len(data) != n:
        raise InvalidInput('truncated_bank_read', f.tell())
    return data


def u32(f, end):
    return struct.unpack('<I', read_exact(f, 4, end))[0]


def bank(store, path, inp):
    size = path.stat().st_size
    header = None
    chunks = []
    with path.open('rb') as f:
        while f.tell() < size:
            start = f.tell()
            tag, length = struct.unpack('<4sI', read_exact(f, 8, size))
            if any(x < 32 or x > 126 for x in tag):
                raise InvalidInput('invalid_chunk_tag', start)
            tag = tag.decode('ascii')
            end = f.tell() + length
            if end > size:
                raise InvalidInput('chunk_length_outside_file', start)
            if not chunks and tag != 'BKHD':
                raise InvalidInput('missing_initial_BKHD', start)
            chunk = {'type': tag, 'byte_offset': start, 'payload_offset': start + 8, 'byte_length': length + 8}
            chunks.append(chunk)
            store.fact('native_chunk', inp, **chunk)
            if tag == 'BKHD':
                if header is not None or length < 12:
                    raise InvalidInput('invalid_BKHD', start)
                version, bid, language = struct.unpack('<III', read_exact(f, 12, end))
                if version != VERSION:
                    store.gap('unsupported_bank_version', inp, version=version, offset=start)
                    store.add('unsupported_bank_format', {'input_id': inp, 'version': version}, inp, chunk)
                    store.db.execute("UPDATE inputs SET status='unsupported' WHERE id=?", (inp,))
                    return
                if length not in (28, 32):
                    raise InvalidInput('unsupported_v128_BKHD_length', start)
                header = {'bank_id': bid, 'version': version, 'language_id': language}
            f.seek(end)
        if header is None:
            raise InvalidInput('missing_BKHD', 0)
        bank_item, _ = store.add('bank', {'bank_sha256': store.input(inp)['sha256'], **header}, inp,
                                 {'byte_offset': 8, 'byte_length': 12})
        store.db.execute('INSERT INTO banks VALUES(?,?,?,?)', (inp, str(canonical_path(path)), header['bank_id'], VERSION))
        hirc = [c for c in chunks if c['type'] == 'HIRC']
        if len(hirc) != 1:
            raise InvalidInput('expected_exactly_one_HIRC', 0)
        c = hirc[0]
        f.seek(c['payload_offset'])
        end = c['byte_offset'] + c['byte_length']
        count = u32(f, end)
        if count > (end - f.tell()) // 9:
            raise InvalidInput('impossible_HIRC_count', f.tell() - 4)
        seen = set()
        types = Counter()
        for ordinal in range(count):
            offset = f.tell()
            typ = read_exact(f, 1, end)[0]
            length = u32(f, end)
            obj_end = f.tell() + length
            if length < 4 or obj_end > end:
                raise InvalidInput('invalid_HIRC_object_length', offset)
            oid = u32(f, obj_end)
            if oid in seen:
                raise InvalidInput('duplicate_HIRC_object_id', offset)
            seen.add(oid)
            types[typ] += 1
            loc = {'chunk_offset': c['byte_offset'], 'object_offset': offset, 'byte_length': length + 5,
                   'id_byte_offset': offset + 5, 'object_id': oid, 'object_type': typ, 'object_ordinal': ordinal}
            store.fact('hirc_object', inp, **loc)
            if typ == 4:
                # Wwise 128 CAkEvent: uint32 object ID, Ak variable-width action count, uint32 IDs.
                n = 0
                count_offset = f.tell()
                for width in range(5):
                    value = read_exact(f, 1, obj_end)[0]
                    n = (n << 7) | (value & 127)
                    if not value & 128:
                        if width and n < (1 << (7 * width)):
                            raise InvalidInput('noncanonical_event_action_count', count_offset)
                        break
                else:
                    raise InvalidInput('invalid_event_action_count', count_offset)
                if n > 0xffffffff or n * 4 != obj_end - f.tell():
                    raise InvalidInput('event_action_count_length_mismatch', count_offset)
                item, _ = store.add('numeric_event', {'bank_sha256': store.input(inp)['sha256'],
                    'bank_id': header['bank_id'], 'event_id': oid, 'object_offset': offset}, inp, loc,
                    bank_item_id=bank_item, interpretation='v128_HIRC_type_4_event')
                store.db.execute('INSERT INTO events VALUES(?,?,?,?,?)', (inp, header['bank_id'], oid, item, offset))
                for action in range(n):
                    at = f.tell()
                    aid = u32(f, obj_end)
                    store.fact('event_action_reference', inp, event_item_id=item, action_id=aid, byte_offset=at)
            f.seek(obj_end)
        if f.tell() != end:
            raise InvalidInput('trailing_HIRC_bytes', f.tell())
        for typ, n in sorted(types.items()):
            if typ != 4:
                store.gap('unsupported_hirc_payload_semantics', inp, count=n, object_type=typ,
                          reason='Object identity/envelope indexed; routing/action/switch/state payload not interpreted.')
        for c in chunks:
            if c['type'] not in ('BKHD', 'HIRC', 'DIDX', 'DATA'):
                store.gap('unsupported_chunk_semantics', inp, chunk_type=c['type'], byte_offset=c['byte_offset'],
                          byte_length=c['byte_length'])
        didx = [c for c in chunks if c['type'] == 'DIDX']
        data = [c for c in chunks if c['type'] == 'DATA']
        if len(didx) > 1 or len(data) > 1 or bool(didx) != bool(data):
            raise InvalidInput('invalid_DIDX_DATA_pair')
        if didx:
            c = didx[0]
            end = c['byte_offset'] + c['byte_length']
            if (c['byte_length'] - 8) % 12:
                raise InvalidInput('invalid_DIDX_record_size', c['byte_offset'])
            f.seek(c['payload_offset'])
            while f.tell() < end:
                at = f.tell()
                media_id, relative, length = struct.unpack('<III', read_exact(f, 12, end))
                if relative + length > data[0]['byte_length'] - 8:
                    raise InvalidInput('media_range_outside_DATA', at)
                store.fact('bank_media_dependency', inp, bank_item_id=bank_item, media_id=media_id,
                           index_byte_offset=at, data_byte_offset=data[0]['payload_offset'] + relative, byte_length=length,
                           waveform_read_for_decoding=False, waveform_copied=False)
        store.fact('bank_summary', inp, **header, objects=count, object_type_counts=dict(types))


def xml_metadata(store, path, inp):
    parser = expat.ParserCreate()
    stack = []
    current_bank = None
    supported = False
    is_plugin = False
    tags = Counter()
    text = ''

    def location():
        return {'byte_offset': parser.CurrentByteIndex, 'line': parser.CurrentLineNumber,
                'column_zero_based': parser.CurrentColumnNumber, 'xml_path': '/' + '/'.join(stack)}

    def start(name, attrs):
        nonlocal supported, is_plugin, current_bank, text
        stack.append(name)
        tags[name] += 1
        if len(stack) == 1:
            if name == 'SoundBanksInfo':
                supported = (attrs.get('SchemaVersion') == SCHEMA_VERSION and attrs.get('SoundbankVersion') == str(VERSION))
                store.fact('xml_schema', inp, root=name, schema_version=attrs.get('SchemaVersion'), bank_version=attrs.get('SoundbankVersion'))
                if not supported:
                    store.gap('unsupported_soundbanks_xml_version', inp, attributes={k: attrs.get(k) for k in ('SchemaVersion', 'SoundbankVersion')})
                    store.db.execute("UPDATE inputs SET status='unsupported' WHERE id=?", (inp,))
            elif name == 'PluginInfo':
                is_plugin = True
            else:
                store.gap('unsupported_xml_root', inp, root=name)
                store.db.execute("UPDATE inputs SET status='unsupported' WHERE id=?", (inp,))
        if supported and name == 'SoundBank' and stack == ['SoundBanksInfo', 'SoundBanks', 'SoundBank']:
            if current_bank is not None:
                raise InvalidInput('nested_soundbank', parser.CurrentByteIndex)
            current_bank = {'bank_id': uint(attrs['Id']), 'path': None, 'short_name': None,
                            'language': attrs.get('Language'), 'location': location()}
        if supported and name == 'Event':
            if stack[-2] != 'IncludedEvents' or current_bank is None:
                store.gap('unsupported_xml_event_context', inp, **location())
                return
            eid, event_name = uint(attrs['Id']), attrs['Name']
            if not event_name or '\0' in event_name:
                raise InvalidInput('empty_or_invalid_event_name', parser.CurrentByteIndex)
            loc = {**location(), 'declared_event_id': eid, 'declared_bank_id': current_bank['bank_id'],
                   'object_path': attrs.get('ObjectPath')}
            _, occ = store.add('named_event', {'name': event_name}, inp, loc, reference_kind='xml_event_declaration')
            if current_bank['path']:
                store.db.execute('INSERT INTO claims VALUES(?,?,?,?,?,?,?)',
                    (event_name, eid, current_bank['path'], current_bank['bank_id'], inp, occ, 'xml_schema11'))
            else:
                store.gap('unbound_xml_event_bank_path', inp, **loc)
        if is_plugin and name == 'Plugin':
            store.add('plugin_dependency', {'plugin_id': uint(attrs['ID']), 'name': attrs.get('Name'), 'dll': attrs.get('DLL')},
                      inp, location(), interpretation='declared_plugin_only_not_runtime_dependency_closure')
        text = ''

    def chars(value):
        nonlocal text
        if stack and stack[-1] in ('Path', 'ShortName') and len(stack) > 1 and stack[-2] == 'SoundBank':
            text += value
            if len(text) > MAX_XML_TEXT:
                raise InvalidInput('oversize_xml_scalar', parser.CurrentByteIndex)

    def end(name):
        nonlocal current_bank, text
        if supported and current_bank and len(stack) > 1 and stack[-2] == 'SoundBank':
            if name == 'Path':
                raw = text.strip()
                target = (path.parent / raw.replace('\\', '/')).resolve()
                if not raw or not within(target, path.parent):
                    raise InvalidInput('bank_path_outside_metadata_directory', parser.CurrentByteIndex)
                current_bank['path'] = str(canonical_path(target))
            elif name == 'ShortName':
                current_bank['short_name'] = text.strip()
        if supported and name == 'SoundBank' and current_bank:
            loc = current_bank['location']
            store.add('bank_dependency', {k: current_bank[k] for k in ('bank_id', 'path', 'short_name', 'language')}, inp, loc,
                      reference_kind='xml_declared_bank')
            store.fact('xml_bank_declaration', inp, **{k: v for k, v in current_bank.items() if k != 'location'}, **loc)
            current_bank = None
        stack.pop()
        text = ''

    parser.StartElementHandler = start
    parser.EndElementHandler = end
    parser.CharacterDataHandler = chars
    def forbid(*unused):
        raise InvalidInput('xml_DTD_or_entity_forbidden', parser.CurrentByteIndex)
    parser.StartDoctypeDeclHandler = forbid
    parser.ExternalEntityRefHandler = forbid
    try:
        with path.open('rb') as f:
            while data := f.read(65536):
                parser.Parse(data, False)
            parser.Parse(b'', True)
    except expat.ExpatError as exc:
        raise InvalidInput('malformed_xml', parser.ErrorByteIndex) from exc
    if not tags:
        raise InvalidInput('empty_xml')
    store.fact('xml_element_counts', inp, counts=dict(tags))
    if supported:
        # File/media names are not events; counts explicitly bound the unparsed dependency scope.
        for tag in ('File', 'DialogueEvent', 'Switch', 'State'):
            if tags[tag]:
                store.gap('unsupported_xml_non_event_semantics', inp, count=tags[tag], element=tag)


TABLE_TYPES = {'Event': 'named_event', 'Switch Group': 'switch_group', 'Switch': 'switch',
               'State Group': 'state_group', 'State': 'state', 'Custom State': 'state',
               'Game Parameter': 'game_parameter', 'Audio Bus': 'audio_bus', 'Auxiliary Bus': 'audio_bus',
               'Effect plug-ins': 'plugin_dependency', 'Audio Devices': 'audio_device', 'In Memory Audio': 'media_dependency',
               'Streamed Audio': 'media_dependency'}


def text_metadata(store, path, inp):
    header = None
    sections = Counter()
    with path.open('rb') as f:
        lineno = 0
        while True:
            offset = f.tell()
            raw = f.readline(1024 * 1024 + 1)
            if not raw:
                break
            lineno += 1
            if len(raw) > 1024 * 1024:
                raise InvalidInput('oversize_metadata_table_line', offset)
            line = raw.decode('utf-8-sig' if lineno == 1 else 'utf-8').rstrip('\r\n')
            if not line:
                continue
            cols = line.split('\t')
            if cols[0]:
                if len(cols) < 3 or cols[1:3] != ['ID', 'Name']:
                    raise InvalidInput('unsupported_metadata_table_header', offset)
                header = cols[0]
                store.fact('text_table_section', inp, section=header, line=lineno, byte_offset=offset, columns=cols)
                continue
            if header is None or len(cols) < 3:
                raise InvalidInput('metadata_table_row_without_header', offset)
            value, name = uint(cols[1]), cols[2]
            if not name:
                raise InvalidInput('empty_metadata_table_name', offset)
            sections[header] += 1
            typ = TABLE_TYPES.get(header)
            loc = {'byte_offset': offset, 'byte_length': len(raw), 'line': lineno, 'section': header,
                   'declared_id': value, 'columns': {'id': 1, 'name': 2}}
            if typ is None:
                store.gap('unsupported_metadata_table_section', inp, **loc)
                continue
            if header == 'Event':
                _, occ = store.add('named_event', {'name': name}, inp, loc, reference_kind='text_event_declaration')
                # This is only a *candidate* sibling path. It cannot prove a mapping without an exact XML claim.
                store.db.execute('INSERT INTO claims VALUES(?,?,?,?,?,?,?)',
                    (name, value, str(canonical_path(path.with_suffix('.bnk'))), None, inp, occ, 'text_requires_xml_corroboration'))
            else:
                group = cols[3] if len(cols) > 3 else None
                store.add(typ, {'id': value, 'name': name, 'group': group, 'section': header}, inp, loc,
                          interpretation='explicit_table_metadata_not_event_id_mapping')
    if header is None:
        raise InvalidInput('empty_metadata_table')
    store.fact('text_table_counts', inp, counts=dict(sections))


def discover(store, game, excluded):
    """Traverse the whole named game tree without following reparse/symlink directories.

    Inspect signatures even for renamed banks; inspect all files in audio/bank folders.
    Embedded banks in arbitrary archives/resources are an explicit unsupported boundary.
    """
    selected = []
    skipped = []
    excluded_paths = {os.path.normcase(str(canonical_path(p))) for p in excluded}
    native_ext = {'.bnk', '.pck', '.bank', '.fsb', '.fev', '.wwu', '.wproj'}
    media_ext = {'.wem', '.wav', '.ogg', '.mp3', '.flac', '.aif', '.aiff'}
    def error(exc):
        store.gap('native_discovery_access_failure', severity='integrity',
                  path=str(canonical_path(exc.filename)) if exc.filename else None, error_type=type(exc).__name__)
    for root, dirs, files in os.walk(filesystem_path(game), followlinks=False, onerror=error):
        kept = []
        for name in sorted(dirs):
            p = Path(root) / name
            islink = p.is_symlink() or (hasattr(p, 'is_junction') and p.is_junction())
            if islink:
                store.gap('untraversed_reparse_directory', path=str(canonical_path(p)))
                skipped.append({'path': str(canonical_path(p)), 'reason': 'reparse_or_symlink'})
            elif os.path.normcase(str(canonical_path(p))) in excluded_paths:
                skipped.append({'path': str(canonical_path(p)), 'reason': 'owned_tool_test_or_generated_evidence_not_native'})
            else:
                kept.append(name)
        dirs[:] = kept
        for name in sorted(files):
            p = Path(root) / name
            store.discovery['files_visited'] += 1
            if store.discovery['files_visited'] % 10000 == 0:
                store.progress('native_discovery', files=store.discovery['files_visited'], selected=len(selected))
            suffix = p.suffix.lower()
            store.discovery['suffix:' + suffix] += 1
            if p.is_symlink():
                store.gap('unread_symlink_file', path=str(canonical_path(p)))
                continue
            try:
                with p.open('rb') as f:
                    magic = f.read(4)
            except OSError as exc:
                error(exc)
                continue
            audio_dir = any(x.lower() in ('audio', 'generatedsoundbanks', 'soundbanks') for x in p.parts)
            lname = name.lower()
            role = None
            if suffix == '.bnk' or magic == b'BKHD':
                role = 'native_bank'
            elif lname in ('soundbanksinfo.xml', 'plugininfo.xml'):
                role = 'native_xml'
            elif suffix == '.xml' and audio_dir:
                role = 'native_xml'
            elif suffix == '.txt' and audio_dir:
                role = 'native_table'
            elif suffix in native_ext or magic in (b'AKPK', b'FSB5', b'FSB4'):
                role = 'unsupported_native_format'
            elif suffix in media_ext and audio_dir:
                role = 'waveform_payload_not_copied'
            elif audio_dir:
                role = 'other_audio_directory_input'
            elif lname == 'wwise_ids.h' or lname in ('soundbanksinfo.json', 'wwiseprojectinfo.json'):
                role = 'unsupported_native_format'
            if role:
                selected.append((canonical_path(p), role))
    for row in skipped:
        store.fact('discovery_exclusion', None, **row)
    return sorted(selected, key=lambda x: str(x[0]))
