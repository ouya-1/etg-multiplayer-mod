#!/usr/bin/env python
# -*- coding: utf-8 -*-
"""Read a PE file's export table: names, RVAs, containing section, and whether the
target lives in an executable section (i.e. a function rather than a data pointer).

Used by the SteamNetworkingSockets migration to answer one question that must not be
guessed: does this steam_api64.dll export `SteamClient` as a callable function, or as
a data symbol?  Read-only; never writes to the inspected file.

Usage:
    python pe_exports.py <pe file> [name ...]
"""
import struct
import sys


def parse(path):
    data = open(path, 'rb').read()
    if data[:2] != b'MZ':
        raise ValueError('not a PE file: %s' % path)
    e_lfanew = struct.unpack_from('<I', data, 0x3C)[0]
    if data[e_lfanew:e_lfanew + 4] != b'PE\x00\x00':
        raise ValueError('missing PE signature: %s' % path)
    coff = e_lfanew + 4
    nsec = struct.unpack_from('<H', data, coff + 2)[0]
    optsize = struct.unpack_from('<H', data, coff + 16)[0]
    opt = coff + 20
    magic = struct.unpack_from('<H', data, opt)[0]
    is64 = (magic == 0x20B)
    dd = opt + (112 if is64 else 96)
    export_rva, export_size = struct.unpack_from('<II', data, dd)

    sections = []
    so = opt + optsize
    for i in range(nsec):
        raw = data[so + i * 40:so + i * 40 + 40]
        name = raw[:8].rstrip(b'\0').decode('latin1')
        vsize, va, rsize, ra = struct.unpack_from('<IIII', raw, 8)
        chars = struct.unpack_from('<I', raw, 36)[0]
        sections.append({
            'name': name, 'va': va, 'vsize': vsize, 'ra': ra, 'rsize': rsize,
            'chars': chars, 'exec': bool(chars & 0x20000000),
        })

    def rva_to_file(rva):
        for s in sections:
            if s['va'] <= rva < s['va'] + max(s['vsize'], s['rsize']):
                return s['ra'] + (rva - s['va']), s
        return None, None

    def section_of(rva):
        for s in sections:
            if s['va'] <= rva < s['va'] + max(s['vsize'], s['rsize']):
                return s
        return None

    if export_rva == 0:
        return [], sections

    eo, _ = rva_to_file(export_rva)
    n_functions = struct.unpack_from('<I', data, eo + 20)[0]
    n_names = struct.unpack_from('<I', data, eo + 24)[0]
    functions_rva = struct.unpack_from('<I', data, eo + 28)[0]
    names_rva = struct.unpack_from('<I', data, eo + 32)[0]
    ordinals_rva = struct.unpack_from('<I', data, eo + 36)[0]
    functions_off, _ = rva_to_file(functions_rva)
    names_off, _ = rva_to_file(names_rva)
    ordinals_off, _ = rva_to_file(ordinals_rva)
    export_end = export_rva + export_size

    out = []
    for i in range(n_names):
        name_rva = struct.unpack_from('<I', data, names_off + i * 4)[0]
        name_off, _ = rva_to_file(name_rva)
        if name_off is None:
            continue
        name = data[name_off:data.index(b'\0', name_off)].decode('ascii', 'replace')
        ordinal = struct.unpack_from('<H', data, ordinals_off + i * 2)[0]
        if ordinal >= n_functions:
            continue
        func_rva = struct.unpack_from('<I', data, functions_off + ordinal * 4)[0]
        forwarder = export_rva <= func_rva < export_end
        sec = section_of(func_rva)
        foff = None
        if not forwarder:
            foff, _ = rva_to_file(func_rva)
        out.append({
            'name': name,
            'ordinal': ordinal,
            'rva': func_rva,
            'section': sec['name'] if sec else None,
            'exec': bool(sec and sec['exec']),
            'forwarder': forwarder,
            'head': (data[foff:foff + 8].hex() if foff is not None else ''),
            'fwd_text': (data[foff:data.index(b'\0', foff)].decode('ascii', 'replace')
                         if forwarder and foff is not None else ''),
        })
    return out, sections


def main():
    if len(sys.argv) < 2:
        print(__doc__)
        return 2
    exports, sections = parse(sys.argv[1])
    wanted = set(sys.argv[2:])
    print('file: %s' % sys.argv[1])
    print('exports: %d' % len(exports))
    print('sections:')
    for s in sections:
        print('  %-10s va=%08X vsize=%08X ra=%08X rsize=%08X chars=%08X exec=%s'
              % (s['name'], s['va'], s['vsize'], s['ra'], s['rsize'], s['chars'], s['exec']))
    if wanted:
        print()
        print('  %-58s %-8s %-10s %-9s %-6s %-6s %s'
              % ('name', 'ordinal', 'rva', 'section', 'exec', 'fwd', 'head'))
        seen = set()
        for e in exports:
            if e['name'] in wanted:
                seen.add(e['name'])
                print('  %-58s %-8d %08X %-9s %-6s %-6s %s'
                      % (e['name'], e['ordinal'], e['rva'], e['section'],
                         e['exec'], e['forwarder'], e['head']))
        for missing in sorted(wanted - seen):
            print('  %-58s %s' % (missing, 'NOT EXPORTED'))
    return 0


if __name__ == '__main__':
    sys.exit(main())
