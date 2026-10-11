#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Generate the managed half of the bridge binding from the C export header.

The bridge header (include/etgm_steamnet_bridge.h) is the single source of truth for
the ABI: constants, enums, DTO layouts, the DTO-id catalogue and the export list.  The
managed side must agree with it *exactly* -- field order, widths and offsets -- or the
runtime layout check in EtgMultiplayerSteamSocketsNative.cs fails at load time.

Hand-transcribing ~38 structs is a transcription-error generator, so the declarations
between the <generated:bridge-dto> markers in

    src/EtgMultiplayerSteamSocketsNative.cs

are produced by this tool instead.  Everything outside the markers is hand-written
(loader, stamp parsing, failure codes) and is never touched.

Usage:
    py -3.13 tools/gen_managed_dto.py [--check]

    --check  report whether the generated region is up to date without writing.

The generated output keeps the native names verbatim (EgmNetXxx types, field names,
EGMT_DTO_* ids) so a reviewer can grep one name across C, C# and the evidence files.
"""

import argparse
import hashlib
import io
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
BRIDGE_ROOT = os.path.dirname(HERE)
HEADER = os.path.join(BRIDGE_ROOT, 'include', 'etgm_steamnet_bridge.h')
PROJECT_ROOT = os.path.dirname(os.path.dirname(BRIDGE_ROOT))
MANAGED = os.path.join(PROJECT_ROOT, 'src', 'EtgMultiplayerSteamSocketsNative.cs')

REGION_BEGIN = '// <generated:bridge-dto>'
REGION_END = '// </generated:bridge-dto>'

SCALAR_TYPES = {
    'char': 'byte',
    'int8_t': 'sbyte',
    'uint8_t': 'byte',
    'int16_t': 'short',
    'uint16_t': 'ushort',
    'int32_t': 'int',
    'uint32_t': 'uint',
    'int64_t': 'long',
    'uint64_t': 'ulong',
    'float': 'float',
    'double': 'double',
}


def strip_comments(text):
    """Remove /* ... */ and // ... comments, keeping line structure intact."""
    out = []
    i = 0
    block = False
    while i < len(text):
        if block:
            if text.startswith('*/', i):
                block = False
                i += 2
            else:
                if text[i] == '\n':
                    out.append('\n')
                i += 1
            continue
        if text.startswith('/*', i):
            block = True
            i += 2
            continue
        if text.startswith('//', i):
            while i < len(text) and text[i] != '\n':
                i += 1
            continue
        out.append(text[i])
        i += 1
    return ''.join(out)


def parse_defines(text):
    constants = []
    for line in text.split('\n'):
        match = re.match(r'^\s*#define\s+(EGMT_[A-Z0-9_]+)\s+([0-9]+)\s*([uUlL]*)\s*$', line)
        if not match:
            continue
        name, value, suffix = match.group(1), int(match.group(2)), match.group(3).lower()
        if 'l' in suffix:
            ctype = 'ulong' if 'u' in suffix else 'long'
        elif 'u' in suffix:
            ctype = 'uint'
        else:
            ctype = 'int' if value <= 2147483647 else 'long'
        constants.append((name, ctype, value))
    return constants


ENUM_RE = re.compile(r'typedef\s+enum\s+(\w+)\s*\{(.*?)\}\s*(\w+)\s*;', re.S)
STRUCT_RE = re.compile(r'typedef\s+struct\s+(\w+)\s*\{(.*?)\}\s*(\w+)\s*;', re.S)


def parse_enums(text):
    enums = []
    for match in ENUM_RE.finditer(text):
        name = match.group(1)
        body = strip_comments(match.group(2))
        entries = []
        value = -1
        for raw in body.split(','):
            item = raw.strip()
            if not item:
                continue
            if '=' in item:
                key, _, literal = item.partition('=')
                key = key.strip()
                value = int(literal.strip(), 0)
            else:
                key = item
                value += 1
            entries.append((key, value))
        enums.append((name, entries))
    return enums


FIELD_RE = re.compile(r'^(const\s+)?([A-Za-z_]\w*)\s*(\*+)?\s*([A-Za-z_]\w*)\s*(\[\s*([A-Za-z_0-9]+)\s*\])?$')


def parse_structs(text, constants):
    known = dict((name, value) for name, _ctype, value in constants)
    structs = []
    for match in STRUCT_RE.finditer(text):
        name = match.group(1)
        body = strip_comments(match.group(2))
        fields = []
        for statement in body.split(';'):
            statement = statement.strip()
            if not statement:
                continue
            item = FIELD_RE.match(statement)
            if not item:
                raise SystemExit('unparsed field in %s: %r' % (name, statement))
            is_const, ctype, stars, field_name, array, array_len = item.groups()
            fields.append({
                'name': field_name,
                'ctype': ctype,
                'pointer': bool(stars),
                'array': (int(array_len) if array_len.isdigit() else int(known[array_len]))
                         if array_len else None,
                'array_len_text': array_len,
            })
        structs.append((name, fields))
    return structs


EXPORT_RE = re.compile(r'EGMT_API\s+([A-Za-z_0-9]+)\s+EGMT_CALL\s+(\w+)\s*\((.*?)\)\s*;', re.S)


def parse_exports(text):
    exports = []
    for match in EXPORT_RE.finditer(text):
        return_type = match.group(1)
        name = match.group(2)
        params = []
        raw = match.group(3).strip()
        if raw and raw != 'void':
            for piece in raw.split(','):
                piece = piece.strip()
                item = re.match(r'^(const\s+)?([A-Za-z_]\w*)\s*(\*+)?\s*([A-Za-z_]\w*)$', piece)
                if not item:
                    raise SystemExit('unparsed parameter in %s: %r' % (name, piece))
                _const, ctype, stars, param_name = item.groups()
                params.append({'name': param_name, 'ctype': ctype, 'pointer': bool(stars)})
        exports.append({'name': name, 'return': return_type, 'params': params})
    return exports


def dto_id_to_struct_name(dto_name):
    parts = dto_name[len('EGMT_DTO_'):].split('_')
    return 'EgmNet' + ''.join(part[:1].upper() + part[1:].lower() for part in parts)


def c_sharp_type(ctype):
    if ctype in SCALAR_TYPES:
        return SCALAR_TYPES[ctype]
    if ctype.startswith('EgmNet'):
        return ctype
    raise SystemExit('unsupported type: %s' % ctype)


def emit_struct(name, fields, lines):
    lines.append('    [StructLayout(LayoutKind.Sequential, Pack = 8)]')
    lines.append('    internal struct %s' % name)
    lines.append('    {')
    for field in fields:
        field_name = field['name']
        if field['pointer']:
            lines.append('        public IntPtr %s;' % field_name)
            continue
        base = c_sharp_type(field['ctype'])
        if field['array'] is None:
            lines.append('        public %s %s;' % (base, field_name))
        else:
            lines.append('        [MarshalAs(UnmanagedType.ByValArray, SizeConst = %d)]'
                         % field['array'])
            lines.append('        public %s[] %s;' % (base, field_name))
    lines.append('    }')
    lines.append('')


def emit_delegate(export, lines):
    params = []
    for param in export['params']:
        base = c_sharp_type(param['ctype'])
        if param['pointer']:
            params.append('ref %s %s' % (base, param['name']))
        else:
            params.append('%s %s' % (base, param['name']))
    lines.append('    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]')
    lines.append('    internal delegate %s %sDelegate(%s);'
                 % (c_sharp_type(export['return']), export['name'],
                    ', '.join(params) if params else ''))


def build_region(header_text, header_digest):
    text = strip_comments(header_text)
    constants = parse_defines(header_text)
    enums = parse_enums(header_text)
    structs = parse_structs(header_text, constants)
    exports = parse_exports(text)

    struct_names = dict((name, fields) for name, fields in structs)
    lines = []

    lines.append('    // 以下内容由 tools/gen_managed_dto.py 从 include/etgm_steamnet_bridge.h 生成。')
    lines.append('    // 源头文件 sha256：%s' % header_digest)
    lines.append('    // 重新生成：py -3.13 native/steamnet_bridge/tools/gen_managed_dto.py')
    lines.append('')

    lines.append('    // bridge 头文件里的常量，名字与 native 侧逐字一致（便于跨语言 grep）。')
    lines.append('    internal static class EgmtConstants')
    lines.append('    {')
    for name, ctype, value in constants:
        if ctype == 'uint':
            lines.append('        internal const uint %s = %du;' % (name, value))
        else:
            lines.append('        internal const %s %s = %d;' % (ctype, name, value))
    lines.append('    }')
    lines.append('')

    for name, entries in enums:
        lines.append('    internal enum %s' % name)
        lines.append('    {')
        for key, value in entries:
            lines.append('        %s = %d,' % (key, value))
        lines.append('    }')
        lines.append('')

    for name, fields in structs:
        emit_struct(name, fields, lines)

    for export in exports:
        emit_delegate(export, lines)
    lines.append('')

    lines.append('    // 导出面：%d 个导出全部按名字解析，缺任何一个都算加载失败（计划 4.4）。' % len(exports))
    lines.append('    internal sealed class EgmNetExports')
    lines.append('    {')
    for export in exports:
        lines.append('        internal %sDelegate %s;' % (export['name'], export['name']))
    lines.append('')
    lines.append('        internal static readonly string[] AllNames = new string[]')
    lines.append('        {')
    for export in exports:
        lines.append('            "%s",' % export['name'])
    lines.append('        };')
    lines.append('')
    lines.append('        internal static bool TryResolve(IntPtr module, out EgmNetExports exports, out string error)')
    lines.append('        {')
    lines.append('            exports = new EgmNetExports();')
    lines.append('            error = null;')
    lines.append('            for (int i = 0; i < AllNames.Length; i++)')
    lines.append('            {')
    lines.append('                if (SteamSocketsPlatform.GetProcAddress(module, AllNames[i]) == IntPtr.Zero)')
    lines.append('                {')
    lines.append('                    error = "bridge export missing: " + AllNames[i];')
    lines.append('                    exports = null;')
    lines.append('                    return false;')
    lines.append('                }')
    lines.append('            }')
    for export in exports:
        lines.append('            exports.%s = (%sDelegate)Marshal.GetDelegateForFunctionPointer('
                     % (export['name'], export['name']))
        lines.append('                SteamSocketsPlatform.GetProcAddress(module, "%s"), typeof(%sDelegate));'
                     % (export['name'], export['name']))
    lines.append('            return true;')
    lines.append('        }')
    lines.append('    }')
    lines.append('')

    dto_entries = []
    for name, entries in enums:
        if name != 'EgmNetDtoId':
            continue
        for key, value in entries:
            if value == 0:
                continue
            struct_name = dto_id_to_struct_name(key)
            if struct_name not in struct_names:
                raise SystemExit('DTO id %s (%d) has no matching struct %s in the header'
                                 % (key, value, struct_name))
            dto_entries.append((key, value, struct_name))

    lines.append('    // DTO 目录：加载时逐个用 EgmNet_GetDtoLayout 与托管声明对照（计划 4.4）。')
    lines.append('    internal static class EgmNetDtoCatalog')
    lines.append('    {')
    lines.append('        internal struct Entry')
    lines.append('        {')
    lines.append('            internal uint id;')
    lines.append('            internal Type type;')
    lines.append('            internal Entry(uint id, Type type)')
    lines.append('            {')
    lines.append('                this.id = id;')
    lines.append('                this.type = type;')
    lines.append('            }')
    lines.append('        }')
    lines.append('')
    lines.append('        internal static readonly Entry[] Entries = new Entry[]')
    lines.append('        {')
    for key, value, struct_name in dto_entries:
        lines.append('            new Entry((uint)EgmNetDtoId.%s, typeof(%s)),' % (key, struct_name))
    lines.append('        };')
    lines.append('    }')

    return '\n'.join(lines), len(constants), len(enums), len(structs), len(exports), len(dto_entries)


def replace_region(path, region):
    with io.open(path, 'r', encoding='utf-8-sig', newline='') as handle:
        original = handle.read()
    had_bom = original.startswith('\ufeff')
    if had_bom:
        original = original[1:]
    lines = original.split('\n')
    begin = None
    end = None
    for index, line in enumerate(lines):
        if line.strip() == REGION_BEGIN:
            begin = index
        elif line.strip() == REGION_END:
            end = index
    if begin is None or end is None or end < begin:
        raise SystemExit('generated region markers not found in %s' % path)
    updated = lines[:begin + 1] + region.split('\n') + lines[end:]
    text = '\n'.join(updated)
    return original, text, had_bom


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()

    with io.open(HEADER, 'r', encoding='utf-8-sig', newline='') as handle:
        header_text = handle.read()
    if header_text.startswith('\ufeff'):
        header_text = header_text[1:]
    digest = hashlib.sha256(header_text.encode('utf-8')).hexdigest()

    region, constants, enums, structs, exports, dtos = build_region(header_text, digest)
    original, updated, had_bom = replace_region(MANAGED, region)

    print('header      : %s' % HEADER)
    print('header sha  : %s' % digest)
    print('constants   : %d' % constants)
    print('enums       : %d' % enums)
    print('structs     : %d' % structs)
    print('exports     : %d' % exports)
    print('dto entries : %d' % dtos)

    if args.check:
        if original == updated:
            print('managed     : up to date')
            return 0
        print('managed     : STALE (re-run without --check)')
        return 1

    if original == updated:
        print('managed     : unchanged (%s)' % MANAGED)
        return 0

    with io.open(MANAGED, 'w', encoding='utf-8-sig' if had_bom else 'utf-8', newline='') as handle:
        handle.write(updated)
    print('managed     : written (%s)' % MANAGED)
    return 0


if __name__ == '__main__':
    sys.exit(main())
