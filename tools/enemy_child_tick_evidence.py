"""#369 read-only same-tick evidence instrument for [enemy-child] traces.

usage: python -I tools/enemy_child_tick_evidence.py HOST CLIENT INVENTORY --out OUT.json
       --guid-tag 56f5a0f2 --wire 63 [--slots 0,1] [--max-bytes N] [--max-lines N]
       [--max-expanded-chars N] [--analyzer tools/enemy_child_analyze.py]

It reads both ends' raw [enemy-child] text (plain UTF-8 or gzip, detected by magic bytes), keeps every
event's original line ordinal, raw text and parsed fields, and dumps the raw evidence around each
client observation that the CURRENT v7 ticket frame criterion actually fails. It then runs the current
v7 analyzer itself (loaded by explicit path, no import side effect) and quotes that analyzer's own
`frameDiffTicket` / `verdictTicket` verbatim next to the raw rows.

DIAGNOSTIC ONLY. No PASS/FAIL of its own, no re-sorting of samples, no dropping, no re-assignment of a
client observation to a different host row, and no widening of v7. If the recomputed pairing does not
reproduce v7's own `frameDiffTicket.compared` / `.max`, the slot is UNVERIFIABLE rather than reported
as a different answer.

How v7 pairs (`enemy_child_analyze.compare`, the `frameDiffTicket` loop): client observations are
walked in sorted order with a monotonically advancing host index `hi`; `hi` lands on the last host row
at or before the client ms. Only host rows at the SAME millisecond are same-tick candidates (the
`lo..hi` slice of equal-ms rows); when no host row shares the tick, that slice is the single earlier
host row, which is the strict fallback v7 also counts -- it is NOT a same-tick grant, and it cannot
lower a row that does have a same-tick candidate. Each client row's counted value is the min over the
slice. For the Spectre tick T with host obs (0, 0) and client obs (12, 0), the client row 12 pairs with
the same-tick host 0 and counts 12 while the row 0 counts 0; the per-client-row values are 12 and 0 and
the slot is FAIL. There is no per-tick minimum of 0 that rescues row 12: v7 never takes a per-tick min
across differing client rows, and this tool does not either.

What the raw text cannot show, and this tool does not claim:
  - `obs` lines carry no `seq`; `rx` lines carry id/slot/seq/clip/frame/flags/result/ms and no
    per-frame `applied` field. A missing field is null here, never filled with 0 or a guess;
  - a same-seq `tx`/`rx` pair is a channel fact: a record was applied there, not that a particular
    observed frame was the pre-apply value. Only the client's own apply boundary could establish that;
  - two lines at one ms from ONE end are ordering evidence for that end only ("locally same end"),
    and say nothing about the other end's apply order.

Exit status: 0 when a report was written with status OK/PARTIAL, 1 when it is BLOCKED, 2 when the
requested output path is one of the inputs. A BLOCKED report never claims success.
"""
import argparse
import hashlib
import importlib.util
import io
import json
import os
import re
import sys

SCHEMA = 1
PAIR_MS = 50
SWITCH_MS = 500
MAX_BYTES = 64 * 1024 * 1024
MAX_LINES = 1_000_000
MAX_EXPANDED_CHARS = 64 * 1024 * 1024
MAX_LINE_CHARS = 65536
EVIDENCE_MS = 32
GZIP_MAGIC = b'\x1f\x8b'
MARKER = '[enemy-child] '
# The current v7 analyzer's own raw-line patterns, copied verbatim (enemy_child_analyze.LINE / .PAIR).
# Fields split exactly as v7 splits them: a type ends at ANY whitespace (space, tab, vertical tab,
# form feed) and a value is `\S+`, which may itself contain `=`; a pair with an empty value stays
# unmatched, exactly as the old parse leaves it.
LINE = re.compile(r'\[enemy-child\] (\S+)(.*)$')
PAIR = re.compile(r'(\w+)=(\S+)')
# v7's defaults inside observations(): the values the analyzer itself sees for an absent field.
V7_DEFAULTS = {'frame': -1, 'play': 0, 'vis': 0, 'sid': -1, 'gen': 0}


class Blocked(Exception):
    """An input cannot be read or identified far enough to answer; the report records it, no verdict."""


def digest_bytes(data):
    return hashlib.sha256(data).hexdigest()


def file_sha256(path):
    hasher = hashlib.sha256()
    with open(path, 'rb') as handle:
        for chunk in iter(lambda: handle.read(1024 * 1024), b''):
            hasher.update(chunk)
    return hasher.hexdigest()


def as_int(value):
    if value is None:
        return None
    try:
        return int(value)
    except (TypeError, ValueError):
        return None


def for_analyzer(events):
    """Feed the loaded v7 analyzer without copying anything: it reads `_type`/field keys.

    Our events keep the raw `type` and a `fields` dict; v7 reads `e['_type']` and flat keys. This
    returns a shallow flat view per event that SHARES the same raw text/ordinal objects, so the
    analyzer sees exactly the parsed rows this tool reports and nothing is re-read or re-decoded.
    """
    view = []
    for event in events:
        flat = dict(event['fields'])
        flat['_type'] = event['type']
        view.append(flat)
    return view


def open_stream(path, max_bytes=MAX_BYTES):
    """Open a trace read-only; gzip is detected by magic, never by extension. Returns (raw, mode)."""
    try:
        size = os.path.getsize(path)
    except OSError as error:
        raise Blocked('cannot stat input: %s' % error)
    if size > max_bytes:
        raise Blocked('input is %d bytes, over the %d byte budget' % (size, max_bytes))
    try:
        raw = open(path, 'rb')
    except OSError as error:
        raise Blocked('cannot open input: %s' % error)
    magic = raw.read(2)
    raw.seek(0)
    return raw, ('gzip' if magic == GZIP_MAGIC else 'text')


def parse_line(line, ordinal):
    """Return {'ordinal','text','type','fields','ms'} for an [enemy-child] line, else None.

    Field splitting applies the current v7 analyzer's own raw-line regexp to the same raw line:
    `LINE` takes `\\S+` for the type, so it ends at ANY whitespace (space, tab, vertical tab, form
    feed), and `PAIR` scans `(\\w+)=(\\S+)`, so a value may itself contain `=` (`clip=a=b`). A pair
    with an empty value (`play=`) is not matched and stays missing, never 0 and never invented;
    Unicode word keys, repeated spaces and duplicate keys keep v7's regexp result (last one wins).
    Raw text and the original line ordinal are preserved; nothing v7 does not produce is added.
    """
    match = LINE.search(line.rstrip('\r\n'))
    if not match:
        return None
    fields = dict(PAIR.findall(match.group(2)))
    return {'ordinal': ordinal, 'text': line.rstrip('\r\n'), 'type': match.group(1), 'fields': fields,
            'ms': as_int(fields.get('ms'))}

def read_events(path, max_bytes=MAX_BYTES, max_lines=MAX_LINES, max_expanded_chars=MAX_EXPANDED_CHARS,
                max_line_chars=MAX_LINE_CHARS):
    """Read one end's trace: bounded, strict UTF-8, strict gzip, no decompressed copy on disk.

    Returns {'mode','bytes','sha256','lines','events'}. A decode error, a corrupt gzip stream, an
    over-budget file, line count or line length raises Blocked: nothing is truncated silently.
    """
    import gzip  # imported here, on a file this module opened itself

    raw, mode = open_stream(path, max_bytes)
    events, consumed, ordinal = [], 0, 0
    stream = raw
    try:
        if mode == 'gzip':
            stream = gzip.GzipFile(fileobj=raw, mode='rb')
        text = io.TextIOWrapper(stream, encoding='utf-8', errors='strict', newline='')
        try:
            for line in text:
                ordinal += 1
                if ordinal > max_lines:
                    raise Blocked('input exceeds the %d line budget' % max_lines)
                if len(line) > max_line_chars:
                    raise Blocked('input exceeds the %d character line budget at line %d'
                                  % (max_line_chars, ordinal))
                consumed += len(line)
                if consumed > max_expanded_chars:
                    raise Blocked('input exceeds the %d expanded-character budget' % max_expanded_chars)
                event = parse_line(line, ordinal)
                if event is not None:
                    events.append(event)
        except UnicodeDecodeError as error:
            raise Blocked('input is not valid UTF-8 near line %d: %s' % (ordinal + 1, error))
        except (OSError, EOFError, ValueError) as error:
            raise Blocked('cannot decode the gzip stream near line %d: %s' % (ordinal + 1, error))
        finally:
            try:
                text.detach()
            except (ValueError, OSError):
                pass
    finally:
        try:
            stream.close()
        except (OSError, ValueError):
            pass
        raw.close()
    return {'mode': mode, 'bytes': os.path.getsize(path), 'sha256': file_sha256(path),
            'lines': ordinal, 'events': events}


def load_events(path, **budgets):
    """Public entry used by tests and build_report; see read_events."""
    return read_events(path, **budgets)


def load_analyzer(path):
    """Load the existing v7 analyzer by explicit path and hash the exact bytes that were loaded."""
    with open(path, 'rb') as handle:
        data = handle.read()
    spec = importlib.util.spec_from_file_location('enemy_child_analyze_for_tick_evidence', path)
    if spec is None or spec.loader is None:
        raise Blocked('cannot load the v7 analyzer: %s' % path)
    module = importlib.util.module_from_spec(spec)
    try:
        spec.loader.exec_module(module)
    except Exception as error:  # noqa: BLE001 - a diagnostic reports this instead of crashing
        raise Blocked('v7 analyzer failed to load: %r' % (error,))
    missing = [n for n in ('compare', 'observations', 'entities', 'num', 'cyclic', 'LOOPS')
               if not hasattr(module, n)]
    if missing:
        raise Blocked('v7 analyzer is missing %s' % (', '.join(missing),))
    return module, {'path': os.path.abspath(path), 'bytes': len(data), 'sha256': digest_bytes(data)}


def _owner(table, wire, ms):
    """The analyzer's owner rule: the last entity start at or before ms, with its +1 tolerance."""
    found = None
    for start, guid in table.get(wire, []):
        if start <= ms + 1:
            found = (start, guid)
    return found


def _v7_tuple(flat, raw):
    """The exact 7-tuple v7's observations() builds for this row, defaults included.

    `flat` is the analyzer-facing view (its `num()` fallbacks applied) and `raw` the raw event whose
    absent fields must stay visible as None in the report.
    """
    return (raw['ms'], flat.get('clip', '-'),
            as_int(flat.get('frame')) if flat.get('frame') is not None else V7_DEFAULTS['frame'],
            as_int(flat.get('play')) if flat.get('play') is not None else V7_DEFAULTS['play'],
            as_int(flat.get('vis')) if flat.get('vis') is not None else V7_DEFAULTS['vis'],
            as_int(flat.get('sid')) if flat.get('sid') is not None else V7_DEFAULTS['sid'],
            as_int(flat.get('gen')) if flat.get('gen') is not None else V7_DEFAULTS['gen'])


def series_with_raw(module, events):
    """{(owner, slot): [(v7_tuple, raw_event), ...]} sorted by tuple, exactly as v7 sorts.

    Rows with no id/ms, or with no owner, are skipped, which is also what v7's entities()/owner_at()
    drop; `series_gap` then blocks if a series still differs from v7's own.
    """
    flat_events = for_analyzer(events)
    pairs = list(zip(flat_events, events))
    table = module.entities(flat_events)
    series = {}
    for flat, raw in pairs:
        if flat.get('_type') != 'obs':
            continue
        wire = as_int(flat.get('id'))
        if wire is None or raw['ms'] is None:
            continue
        owner = _owner(table, wire, raw['ms'])
        if owner is None:
            continue
        key = ((wire, owner[0], owner[1]), flat.get('slot'))
        series.setdefault(key, []).append((_v7_tuple(flat, raw), raw))
    for rows in series.values():
        rows.sort(key=lambda pair: pair[0])
    return series


def generation(sample):
    return sample[6] if len(sample) > 6 else 0


def frame_distance(module, info, guid, slot, host, sample):
    """v7's frame distance on tuples (same clip and generation only, otherwise None)."""
    if sample[1] != host[1] or generation(sample) != generation(host):
        return None
    meta = info.get((guid, slot, host[1]), {})
    frames, loops = meta.get('frames', 0), meta.get('loops', False)
    if meta.get('wrap') == 'LoopSection':
        start = meta.get('loopStart', 0)
        if host[2] >= start and sample[2] >= start:
            frames -= start
            loops = True
    return module.cyclic(host[2], sample[2], frames, loops)


def _clipinfo(module, events):
    info = {}
    for event in events:
        if event['type'] != 'clipinfo':
            continue
        fields = event['fields']
        sids = [int(x) for x in (fields.get('sids') or '').split(',') if x.strip().lstrip('-').isdigit()]
        info.setdefault((fields.get('guid'), fields.get('slot'), fields.get('clip')), {
            'frames': module.num(fields, 'frames', 0), 'loops': fields.get('wrap', '') in module.LOOPS,
            'sids': sids, 'wrap': fields.get('wrap', ''), 'loopStart': module.num(fields, 'loopStart', 0)})
    return info


def v7_compare(module, host_flat, client_flat, host_events, client_events, info, wire, guid, slot):
    """Call the current analyzer's own compare for this slot and hand its dict back unchanged."""
    host_obs = module.observations(host_flat, module.entities(host_flat))
    client_obs = module.observations(client_flat, module.entities(client_flat))
    hkey, ckey, reasons = _select(host_obs, client_obs, wire, guid, slot)
    if reasons:
        return None, None, None, reasons
    client_rx = []
    for event in client_events:
        if event['type'] != 'rx':
            continue
        fields = event['fields']
        if as_int(fields.get('id')) != wire or fields.get('slot') != slot:
            continue
        client_rx.append((event['ms'] or 0, fields.get('clip', '-'), fields.get('result', '-'),
                          as_int(fields.get('gen')) or 0))
    return module.compare(guid, slot, host_obs[(hkey, slot)], client_obs[(ckey, slot)],
                          info, client_rx), hkey, ckey, []


def _switch_times(hseries):
    """v7's strict switch list: a change of (clip, generation), not of frame."""
    times, last = [], None
    for sample in hseries:
        key = (sample[1], generation(sample))
        if key != last:
            times.append(sample[0])
            last = key
    return times


def _select(host_obs, client_obs, wire, guid, slot):
    """This slot's owner keys with the analyzer's own rule, refusing to choose among several."""
    hosts = sorted(key for (key, name) in host_obs if name == slot and key[0] == wire and key[2] == guid)
    if not hosts:
        return None, None, ['no host observation series for wire %d guid %s slot %s' % (wire, guid, slot)]
    if len(hosts) > 1:
        return None, None, ['ambiguous host owner for wire %d guid %s slot %s: %s'
                            % (wire, guid, slot, [list(k) for k in hosts])]
    hkey = hosts[0]
    candidates = sorted(key for (key, name) in client_obs
                        if name == slot and key[0] == wire and key[2] == guid
                        and key[1] >= hkey[1] - 2000)
    if not candidates:
        return hkey, None, ['no client observation series for wire %d guid %s slot %s (host start %d)'
                            % (wire, guid, slot, hkey[1])]
    if len(candidates) > 1:
        return hkey, None, ['ambiguous client owner for wire %d guid %s slot %s: %s'
                            % (wire, guid, slot, [list(k) for k in candidates])]
    return hkey, candidates[0], []


def _row(event):
    """One raw observation as JSON: absent fields stay None, never 0 and never a guess."""
    fields = event['fields']
    return {'ordinal': event['ordinal'], 'text': event['text'], 'ms': event['ms'],
            'clip': fields.get('clip'), 'frame': as_int(fields.get('frame')),
            'play': as_int(fields.get('play')), 'vis': as_int(fields.get('vis')),
            'generation': as_int(fields.get('gen')), 'seq': as_int(fields.get('seq')),
            'sid': as_int(fields.get('sid')), 'id': as_int(fields.get('id')), 'slot': fields.get('slot')}


def _channel_rows(events, wire, slot, ms):
    """Raw tx/rx rows for this wire/slot at this ms; a row may lack a field, and it stays None."""
    out = []
    for event in events:
        if event['type'] not in ('tx', 'rx') or event['ms'] != ms:
            continue
        fields = event['fields']
        if as_int(fields.get('id')) != wire or fields.get('slot') != slot:
            continue
        out.append({'ordinal': event['ordinal'], 'text': event['text'], 'type': event['type'],
                    'ms': event['ms'], 'seq': as_int(fields.get('seq')),
                    'clip': fields.get('clip'), 'frame': as_int(fields.get('frame')),
                    'flags': as_int(fields.get('flags')), 'result': fields.get('result'),
                    'generation': as_int(fields.get('gen'))})
    return out


def _window_rows(events, wire, slot, guid_tag, ms, window=EVIDENCE_MS):
    """Every obs/tx/rx of this wire+slot within +-window ms, plus matching ent/table/clipinfo."""
    out = []
    for event in events:
        if event['ms'] is None or abs(event['ms'] - ms) > window:
            continue
        fields, kind = event['fields'], event['type']
        if kind in ('obs', 'tx', 'rx'):
            if as_int(fields.get('id')) != wire or fields.get('slot') != slot:
                continue
        elif kind == 'ent':
            if as_int(fields.get('id')) != wire:
                continue
        elif kind in ('table', 'clipinfo'):
            if not (fields.get('guid') or '').startswith(guid_tag):
                continue
        else:
            continue
        out.append({'ordinal': event['ordinal'], 'type': kind, 'text': event['text'],
                    'ms': event['ms'], 'frame': as_int(fields.get('frame')),
                    'seq': as_int(fields.get('seq')), 'clip': fields.get('clip'),
                    'generation': as_int(fields.get('gen')), 'vis': as_int(fields.get('vis')),
                    'result': fields.get('result')})
    return out


def compare_series(host_series, client_series, info, module, guid, slot):
    """Per-client-row same-tick pairing for one slot, replicating v7's own walk on v7's own series.

    host_series/client_series are [(tuple, raw_event), ...] sorted by tuple. Returns the per-row
    comparison plus the rows that make the current v7 ticket criterion fail: a counted difference
    over 2, or no comparable host candidate outside a switch window (v7's `ticketMismatch`).
    """
    hosts = [pair[0] for pair in host_series]
    switch_times = _switch_times(hosts)
    compared, over_two, mismatches, matched_rows = [], [], [], []
    hi = 0
    for client_tuple, client_event in client_series:
        cms = client_tuple[0]
        while hi + 1 < len(hosts) and hosts[hi + 1][0] <= cms:
            hi += 1
        if not hosts or hosts[hi][0] > cms or cms - hosts[hi][0] > PAIR_MS:
            continue
        lo = hi
        while lo > 0 and hosts[lo - 1][0] == cms:
            lo -= 1
        same_tick = hosts[hi][0] == cms
        slice_tuples = hosts[lo:hi + 1]
        near = [d for d in (frame_distance(module, info, guid, slot, host, client_tuple)
                            for host in slice_tuples) if d is not None]
        recent = any(-PAIR_MS <= cms - t <= SWITCH_MS for t in switch_times)
        if near:
            # v7 only records a value for a row it could pair; an unpaired row is a ticket mismatch.
            counted = min(near)
            compared.append(counted)
            if counted > 2:
                record = _failure_record(host_series, client_series, cms, client_event, same_tick,
                                         slice_tuples, near, recent)
                record['countedDiff'] = counted
                record['countedDiffIsStrictFallback'] = not same_tick
                if not same_tick:
                    record['strictFallbackHostRow'] = _row(host_series[hi][1])
                over_two.append(record)
                matched_rows.append(record)
        elif not recent:
            record = _failure_record(host_series, client_series, cms, client_event, same_tick,
                                     slice_tuples, near, recent)
            record['note'] = ('no host row of the same clip and generation is comparable at or before '
                              'this tick within the pairing window, and no switch window covers it: v7 '
                              'counts this as a ticket mismatch. Nothing is filled in to make it '
                              'comparable.')
            mismatches.append(record)
    return {'compared': compared, 'overTwo': over_two, 'mismatches': mismatches,
            'rows': matched_rows, 'maxDiff': max(compared) if compared else None,
            'switchTimes': switch_times}


def _failure_record(host_series, client_series, cms, client_event, same_tick, slice_tuples, near, recent):
    """Raw evidence for one failing client row: same-ms rows in RAW FILE ORDER (by ordinal).

    The pairing series is sorted by v7's own tuple, but a diagnostic must reproduce the file, so the
    evidence lists are ordered by ordinal. If these two orders differ, that difference is the finding.
    """
    host_same = sorted((e for t, e in host_series if t[0] == cms), key=lambda e: e['ordinal'])
    client_same = sorted((e for t, e in client_series if t[0] == cms), key=lambda e: e['ordinal'])
    return {
        'tickMs': cms,
        'clientRow': _row(client_event),
        'sameTickClientRows': [_row(e) for e in client_same],
        'sameTickHostRows': [_row(e) for e in host_same],
        'hostSameTickFramesInRawOrder': [as_int(e['fields'].get('frame')) for e in host_same],
        'clientSameTickFramesInRawOrder': [as_int(e['fields'].get('frame')) for e in client_same],
        'hostSliceTuples': [list(t) for t in slice_tuples],
        'sameTickCandidateDiffs': near,
        'hasHostRowAtThisTick': same_tick,
        'inSwitchWindow': recent,
        'countedDiff': None,
        'strictFallbackHostRow': None,
    }


def analyze_events(module, host_events, client_events, info, guid, wire, slot):
    """Pure per-row analysis of raw events (this tool's shape); used by tests, touches no file."""
    return analyze_flat(module, for_analyzer(host_events), for_analyzer(client_events), host_events,
                        client_events, info, guid, wire, slot)


def analyze_flat(module, host_flat, client_flat, host_events, client_events, info, guid, wire, slot):
    """Per-row comparison given both the analyzer view and the raw events for the same rows."""
    host_obs = module.observations(host_flat, module.entities(host_flat))
    client_obs = module.observations(client_flat, module.entities(client_flat))
    hkey, ckey, reasons = _select(host_obs, client_obs, wire, guid, slot)
    if reasons:
        return {'status': 'UNVERIFIABLE', 'reasons': reasons, 'overTwo': [], 'mismatches': [],
                'compared': [], 'maxDiff': None}
    host_series = series_with_raw(module, host_events).get((hkey, slot), [])
    client_series = series_with_raw(module, client_events).get((ckey, slot), [])
    gap = series_gap(host_series, host_obs[(hkey, slot)], client_series, client_obs[(ckey, slot)])
    if gap:
        return {'status': 'UNVERIFIABLE', 'reasons': [gap], 'overTwo': [], 'mismatches': [],
                'compared': [], 'maxDiff': None}
    paired = compare_series(host_series, client_series, info, module, guid, slot)
    if not paired['compared'] and not paired['mismatches']:
        return {'status': 'UNVERIFIABLE',
                'reasons': ['no client row pairs with a host row within %d ms and no row records a v7 '
                            'ticket mismatch: zero compared and zero mismatch rows is missing '
                            'evidence, not a clean pairing' % PAIR_MS],
                'overTwo': [], 'mismatches': [], 'compared': [], 'maxDiff': None}
    paired['status'] = 'OK'
    paired['reasons'] = []
    paired['hostOwner'] = list(hkey)
    paired['clientOwner'] = list(ckey)
    return paired


def series_gap(host_series, host_v7, client_series, client_v7):
    """Any drift between the raw rows and the series v7 actually built means UNVERIFIABLE."""
    if [t for t, _ in host_series] != list(host_v7):
        return 'host raw rows do not reconstruct the v7 observation series'
    if [t for t, _ in client_series] != list(client_v7):
        return 'client raw rows do not reconstruct the v7 observation series'
    return None


def source_summary(source):
    return {'mode': source['mode'], 'bytes': source['bytes'], 'sha256': source['sha256'],
            'lines': source['lines'], 'eventCount': len(source['events'])}


def build_report(hostpath, clientpath, inventorypath, guid_tag, wire, slots, analyzer_path,
                 budgets=None, window=EVIDENCE_MS):
    """Build the diagnostic document. Unreadable or ambiguous inputs become BLOCKED/UNVERIFIABLE."""
    budgets = dict(budgets or {})
    module, analyzer_id = load_analyzer(analyzer_path)
    report = {'schema': SCHEMA, 'issue': 369, 'tool': 'enemy_child_tick_evidence',
              'status': 'DIAGNOSTIC_ONLY', 'acceptance': False, 'nativeExecution': False,
              'pixelAcceptance': False, 'productAcceptance': False, 'preapplyClaim': False,
              'filter': {'guidTag': guid_tag, 'wire': wire, 'slots': [str(s) for s in slots]},
              'analyzer': analyzer_id,
              'analyzerAnalysisVersion': getattr(module, 'analysisVersion', None),
              'boundary': ('Read-only raw-line evidence for the current v7 ticket frame criterion. The only '
                           'verdict-like values are the current v7 analyzer\'s own frameDiffTicket and '
                           'verdictTicket, quoted verbatim. This document produces no PASS/FAIL of its own, '
                           'removes no sample, re-sorts no row, promotes no earlier-tick host row to a '
                           'same-tick candidate, and claims no preapply or per-frame apply causality from a '
                           'same-tick observation. Two lines at one ms are local to one end.'),
              'blocks': []}
    try:
        host = load_events(hostpath, **budgets)
        client = load_events(clientpath, **budgets)
        with open(inventorypath, 'rb') as handle:
            inventory_bytes = handle.read()
        inventory = json.loads(inventory_bytes.decode('utf-8'))
    except Blocked as error:
        report['status'] = 'BLOCKED'
        report['blocks'].append({'stage': 'read', 'reason': str(error)})
        return report
    except (OSError, ValueError) as error:
        report['status'] = 'BLOCKED'
        report['blocks'].append({'stage': 'read', 'reason': '%s: %s' % (type(error).__name__, error)})
        return report
    report['source'] = {'host': dict(source_summary(host), path=os.path.abspath(hostpath)),
                        'client': dict(source_summary(client), path=os.path.abspath(clientpath)),
                        'inventory': {'path': os.path.abspath(inventorypath), 'bytes': len(inventory_bytes),
                                      'sha256': digest_bytes(inventory_bytes)}}
    if not isinstance(inventory, dict):
        report['status'] = 'BLOCKED'
        report['blocks'].append({'stage': 'inventory', 'reason': 'inventory is not a guid-keyed object'})
        return report
    names = {g[:8]: (v.get('name', '-') if isinstance(v, dict) else '-') for g, v in inventory.items()}
    issues = {g[:8]: (v.get('issue') if isinstance(v, dict) else None) for g, v in inventory.items()}
    host_events, client_events = host['events'], client['events']
    host_flat, client_flat = for_analyzer(host_events), for_analyzer(client_events)
    info = _clipinfo(module, list(host_events) + list(client_events))
    host_obs = module.observations(host_flat, module.entities(host_flat))
    client_obs = module.observations(client_flat, module.entities(client_flat))
    host_raw = series_with_raw(module, host_events)
    client_raw = series_with_raw(module, client_events)
    # Only the target wire/guid slots: a whole-entity census would be megabytes of non-target data.
    report['availableSlots'] = sorted({slot for ((ow, _start, og), slot) in host_obs
                                       if ow == wire and og.startswith(guid_tag)}, key=str)
    report['otherOwnerCount'] = sum(1 for (owner, _slot) in host_obs
                                    if not (owner[0] == wire and owner[2].startswith(guid_tag)))
    report['slotRows'] = []
    for slot in [str(s) for s in slots]:
        entry = {'slot': slot, 'wire': wire, 'guid': guid_tag,
                 'name': names.get(guid_tag, '-'), 'issue': issues.get(guid_tag)}
        metrics, hkey, ckey, reasons = v7_compare(module, host_flat, client_flat, host_events,
                                                  client_events, info, wire, guid_tag, slot)
        if reasons:
            entry['status'] = 'UNVERIFIABLE'
            entry['reasons'] = reasons
            report['slotRows'].append(entry)
            continue
        host_series = host_raw.get((hkey, slot), [])
        client_series = client_raw.get((ckey, slot), [])
        gap = series_gap(host_series, host_obs[(hkey, slot)], client_series, client_obs[(ckey, slot)])
        paired = compare_series(host_series, client_series, info, module, guid_tag, slot)
        ticket = metrics.get('frameDiffTicket') or {}
        entry['currentV7'] = metrics
        entry['currentV7Ticket'] = {'frameDiffTicket': metrics.get('frameDiffTicket'),
                                    'verdictTicket': metrics.get('verdictTicket')}
        entry['currentV7FailReasons'] = {'ticketGating': metrics.get('ticketGating'),
                                         'ticketMismatch': metrics.get('ticketMismatch'),
                                         'ticketUnverified': metrics.get('ticketUnverified')}
        entry['recomputed'] = {
            'hostOwner': list(hkey), 'clientOwner': list(ckey),
            'hostObs': len(host_series), 'clientObs': len(client_series),
            'comparedRows': len(paired['compared']), 'maxDiff': paired['maxDiff'],
            'overTwoRows': len(paired['overTwo']), 'ticketMismatchRows': len(paired['mismatches']),
            'v7ComparedRows': ticket.get('compared'), 'v7MaxDiff': ticket.get('max'),
            'v7TicketMismatch': metrics.get('ticketMismatch'),
        }
        entry['recomputed']['matchesV7'] = (len(paired['compared']) == ticket.get('compared')
                                            and paired['maxDiff'] == ticket.get('max')
                                            and len(paired['mismatches']) == (metrics.get('ticketMismatch') or 0))
        rows = [e for _, e in host_series] + [e for _, e in client_series]
        entry['fieldsMissingInRaw'] = {
            'generation': sum(1 for e in rows if e['fields'].get('gen') is None),
            'seq': sum(1 for e in rows if e['fields'].get('seq') is None),
            'frame': sum(1 for e in rows if e['fields'].get('frame') is None),
            'play': sum(1 for e in rows if e['fields'].get('play') is None),
            'vis': sum(1 for e in rows if e['fields'].get('vis') is None),
        }
        entry['hiddenVisZeroObsRows'] = sum(1 for e in rows if as_int(e['fields'].get('vis')) == 0)
        entry['tickFrameFailures'] = []
        for record in paired['overTwo']:
            tick = record['tickMs']
            record['hostWindow'] = _window_rows(host_events, wire, slot, guid_tag, tick, window)
            record['clientWindow'] = _window_rows(client_events, wire, slot, guid_tag, tick, window)
            record['hostChannel'] = _channel_rows(host_events, wire, slot, tick)
            record['clientChannel'] = _channel_rows(client_events, wire, slot, tick)
            record['hostChannelHasThisSeq'] = [r['seq'] for r in record['clientChannel'] if r['seq'] is not None]
            record['hiddenVisZeroInTick'] = sum(
                1 for r in record['sameTickHostRows'] + record['sameTickClientRows'] if r.get('vis') == 0)
            record['notes'] = [
                'this client row counted %s against the host row(s) v7 pairs it with at this exact ms only'
                % record['countedDiff'],
                'a host row from an earlier tick is not a same-tick candidate; it cannot lower this value',
                'tx/rx rows carry id/slot/seq/clip/frame/flags/result/ms; there is no per-frame applied field',
                'obs rows carry no seq: a same-seq tx/rx is a channel fact, not proof this row was preapply',
                'two obs lines at one ms are ordering evidence for that one end only',
            ]
            entry['tickFrameFailures'].append(record)
        entry['tickMismatchRows'] = []
        for record in paired['mismatches']:
            tick = record['tickMs']
            record['hostWindow'] = _window_rows(host_events, wire, slot, guid_tag, tick, window)
            record['clientWindow'] = _window_rows(client_events, wire, slot, guid_tag, tick, window)
            record['note'] = ('no host row of the same clip and generation is comparable at or before this '
                              'tick within the pairing window, and no switch window covers it: v7 counts '
                              'this as a ticket mismatch. Nothing is filled in to make it comparable.')
            entry['tickMismatchRows'].append(record)
        entry['status'] = 'OK'
        if gap:
            entry['status'] = 'UNVERIFIABLE'
            entry['reasons'] = [gap]
        elif not entry['recomputed']['matchesV7']:
            entry['status'] = 'UNVERIFIABLE'
            entry['reasons'] = ['recomputed pairing does not match the analyzer\'s own frameDiffTicket / '
                                'ticketMismatch; refusing to report a different answer']
        elif not paired['compared'] and not paired['mismatches']:
            entry['status'] = 'UNVERIFIABLE'
            entry['reasons'] = ['no client row pairs with a host row within %d ms and no row records a v7 '
                                'ticket mismatch: zero compared and zero mismatch rows is missing '
                                'evidence, not a clean pairing' % PAIR_MS]
        elif not paired['overTwo'] and not paired['mismatches']:
            entry['notes'] = ['no client row fails the current v7 ticket frame criterion; nothing to dump']
        report['slotRows'].append(entry)
    report['unverifiableSlots'] = [row['slot'] for row in report['slotRows'] if row['status'] != 'OK']
    if not report['slotRows']:
        report['status'] = 'BLOCKED'
        report['blocks'].append({'stage': 'slots', 'reason': 'no slots requested'})
    elif len(report['unverifiableSlots']) == len(report['slotRows']):
        report['status'] = 'BLOCKED'
    elif report['unverifiableSlots']:
        report['status'] = 'PARTIAL'
    else:
        report['status'] = 'OK'
    return report


def write_fresh(path, document):
    """Write JSON only if `path` does not exist yet; on any failure nothing is left behind."""
    data = (json.dumps(document, ensure_ascii=False, indent=1) + '\n').encode('utf-8')
    try:
        handle = open(path, 'xb')
    except FileExistsError:
        raise Blocked('refusing to overwrite an existing report: %s' % path)
    except OSError as error:
        raise Blocked('cannot create the report: %s' % error)
    try:
        try:
            handle.write(data)
            handle.flush()
            os.fsync(handle.fileno())
        finally:
            handle.close()
    except BaseException:
        try:
            os.remove(path)
        except OSError:
            pass
        raise
    return {'path': os.path.abspath(path), 'bytes': len(data), 'sha256': digest_bytes(data)}


def _same_file(left, right):
    try:
        return os.path.samefile(left, right)
    except OSError:
        return os.path.realpath(left) == os.path.realpath(right)


def main(argv=None):
    parser = argparse.ArgumentParser(description='#369 read-only same-tick evidence instrument')
    parser.add_argument('host')
    parser.add_argument('client')
    parser.add_argument('inventory')
    parser.add_argument('--out', required=True)
    parser.add_argument('--guid-tag', required=True)
    parser.add_argument('--wire', type=int, required=True)
    parser.add_argument('--slots', default='0,1')
    parser.add_argument('--analyzer',
                        default=os.path.join(os.path.dirname(os.path.abspath(__file__)),
                                             'enemy_child_analyze.py'))
    parser.add_argument('--max-bytes', type=int, default=MAX_BYTES)
    parser.add_argument('--max-lines', type=int, default=MAX_LINES)
    parser.add_argument('--max-expanded-chars', type=int, default=MAX_EXPANDED_CHARS)
    parser.add_argument('--max-line-chars', type=int, default=MAX_LINE_CHARS)
    args = parser.parse_args(argv)
    slots = [s for s in args.slots.split(',') if s]
    out = os.path.abspath(args.out)
    for given in (args.host, args.client, args.inventory, args.analyzer):
        if _same_file(given, out) or os.path.abspath(given) == out:
            sys.stderr.write('refusing to write the report over an input: %s\n' % out)
            return 2
    budgets = {'max_bytes': args.max_bytes, 'max_lines': args.max_lines,
               'max_expanded_chars': args.max_expanded_chars, 'max_line_chars': args.max_line_chars}
    try:
        document = build_report(args.host, args.client, args.inventory, args.guid_tag, args.wire,
                                slots, args.analyzer, budgets)
        if document['status'] == 'BLOCKED' and not document.get('slotRows'):
            # Nothing could be read: leave no output at all, so no file can be mistaken for a result.
            sys.stderr.write('BLOCKED: %s\n'
                             % json.dumps(document.get('blocks', []), ensure_ascii=False))
            return 1
        written = write_fresh(out, document)
    except Blocked as error:
        sys.stderr.write('BLOCKED: %s\n' % error)
        return 1
    print(json.dumps({'status': document['status'], 'out': written['path'],
                      'outSha256': written['sha256'],
                      'slots': [{'slot': row['slot'], 'status': row['status'],
                                 'ticket': row.get('currentV7Ticket'),
                                 'overTwoRows': row.get('recomputed', {}).get('overTwoRows'),
                                 'mismatchRows': row.get('recomputed', {}).get('ticketMismatchRows')}
                                for row in document['slotRows']]}, ensure_ascii=False))
    return 0 if document['status'] in ('OK', 'PARTIAL') else 1


if __name__ == '__main__':
    raise SystemExit(main())
