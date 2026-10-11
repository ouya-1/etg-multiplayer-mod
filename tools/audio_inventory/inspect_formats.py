"""Bounded read-only format probe; prints derived schemas, never resource/source bodies."""
import argparse
import collections
import json
import struct
from pathlib import Path
from xml.parsers import expat


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--game', type=Path, required=True)
    ap.add_argument('--audit', type=Path, required=True)
    ap.add_argument('--out', type=Path, required=True)
    args = ap.parse_args()
    result = {'mode': 'format_inspection_only', 'xml': [], 'tables': [], 'banks': [], 'evidenceSchemas': []}
    audio = args.game / 'EtG_Data/StreamingAssets/Audio/GeneratedSoundBanks/Windows'
    for path in sorted(audio.iterdir()):
        if path.suffix.lower() == '.xml':
            tags = collections.Counter()
            shapes = collections.defaultdict(set)
            root_attrs = {}
            bank_fields = []
            stack = []
            parser = expat.ParserCreate()
            def start(name, attrs):
                tags[name] += 1
                shapes[name].update(attrs)
                stack.append(name)
                if len(stack) == 1:
                    root_attrs.update({k: v for k, v in attrs.items() if 'Version' in k})
                if name == 'SoundBank':
                    bank_fields.append({'attributes': attrs, 'fields': {}})
            def text(value):
                if len(stack) >= 2 and stack[-2] == 'SoundBank' and stack[-1] in ('Path', 'ShortName'):
                    bank_fields[-1]['fields'][stack[-1]] = bank_fields[-1]['fields'].get(stack[-1], '') + value
            parser.StartElementHandler = start
            parser.CharacterDataHandler = text
            parser.EndElementHandler = lambda name: stack.pop()
            parser.StartDoctypeDeclHandler = lambda *a: (_ for _ in ()).throw(ValueError('DTD forbidden'))
            with path.open('rb') as f:
                parser.ParseFile(f)
            result['xml'].append({'path': str(path), 'tags': dict(tags), 'rootVersion': root_attrs, 'banks': bank_fields,
                                  'attributes': {k: sorted(v) for k, v in shapes.items()}})
        elif path.suffix.lower() == '.txt':
            headings = []
            with path.open('r', encoding='utf-8-sig') as f:
                for lineno, line in enumerate(f, 1):
                    if line and line[0] not in '\t\r\n ':
                        headings.append({'line': lineno, 'headerColumns': line.rstrip('\r\n').split('\t')})
            result['tables'].append({'path': str(path), 'headings': headings})
        elif path.suffix.lower() == '.bnk':
            chunks = []
            with path.open('rb') as f:
                total = path.stat().st_size
                while f.tell() < total:
                    offset = f.tell()
                    head = f.read(8)
                    if len(head) != 8:
                        raise ValueError('Truncated chunk header')
                    tag, size = struct.unpack('<4sI', head)
                    chunks.append({'type': tag.decode('ascii'), 'offset': offset, 'size': size})
                    if size > total - f.tell():
                        raise ValueError('Truncated chunk')
                    f.seek(size, 1)
            result['banks'].append({'path': str(path), 'chunks': chunks})
    for name in ('inputs.json', 'code-inventory.jsonl', 'resource-inventory.jsonl',
                 'resource-details.jsonl', 'artifact-inventory.jsonl', 'derived-inventory.jsonl'):
        path = args.audit / name
        with path.open('rb') as f:
            if path.suffix == '.jsonl':
                raw = f.readline(4 * 1024 * 1024 + 1)
                if len(raw) > 4 * 1024 * 1024:
                    raise ValueError('Record exceeds probe bound')
                obj = json.loads(raw)
            else:
                if path.stat().st_size > 16 * 1024 * 1024:
                    raise ValueError('Document exceeds probe bound')
                obj = json.load(f)
        def shape(value, depth=0):
            if depth > 3:
                return type(value).__name__
            if isinstance(value, dict):
                return {k: shape(v, depth + 1) for k, v in value.items()}
            if isinstance(value, list):
                return {'length': len(value), 'firstShape': shape(value[0], depth + 1) if value else None}
            return type(value).__name__
        result['evidenceSchemas'].append({'path': str(path), 'shape': shape(obj)})
    with args.out.open('x', encoding='utf-8') as f:
        json.dump(result, f, indent=2)
        f.write('\n')
    print(json.dumps({'formatProbe': str(args.out), 'bankCount': len(result['banks'])}))


if __name__ == '__main__':
    main()
