"""Verify diagnostic desktop captures; these are not request-frame or photon timings."""
import hashlib
import math
import re
from datetime import datetime, timezone

from verify_pair_results import read_json, require


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def utc(value):
    result = datetime.fromisoformat(value)
    require(result.utcoffset() == timezone.utc.utcoffset(result), 'capture timestamp must be UTC')
    return result


def audit(runtime, mode):
    require(mode in ('unity', 'desktop', 'window'), 'unknown screenshot capture mode')
    launch = read_json(runtime / 'launch.json')
    args = launch['arguments']
    marker = '-etgm-screenshot-capture'
    require(args.count(marker) == 1 and args.index(marker) + 1 < len(args)
            and args[args.index(marker) + 1] == mode, 'capture launch mode mismatch')
    summary = read_json(runtime / 'capture-summary.json')
    require(summary.get('schema') == 1 and summary.get('mode') == mode
            and type(summary.get('requested')) is int, 'capture summary mismatch')
    count = summary['requested']
    require((mode == 'unity' and count == 0) or (mode != 'unity' and 1 <= count <= 1000),
            'capture request count invalid')
    answer = dict(mode=mode, requested=count, summaryHash=digest(runtime / 'capture-summary.json'), captures=[])
    if mode == 'unity':
        return answer
    from PIL import Image
    expected = [f'{i:06}.json' for i in range(1, count + 1)]
    require(sorted(p.name for p in (runtime / 'capture-requests').iterdir()) == expected,
            'capture request sequence missing or extra')
    require(sorted(p.name for p in (runtime / 'captures').glob('*.json')) == expected,
            'capture receipt sequence missing or extra')
    logged = re.findall(r'CAPTURE REQUEST sequence=(\d+) name=([a-zA-Z0-9_-]+\.png) frame=(\d+)',
                        (runtime / 'realplay.log').read_text(encoding='utf-8-sig'))
    require(len(logged) == count, 'capture request log count mismatch')
    images = []
    for sequence, name in enumerate(expected, 1):
        request_path = runtime / 'capture-requests' / name
        receipt_path = runtime / 'captures' / name
        request, receipt = read_json(request_path), read_json(receipt_path)
        require(request.get('schema') == 1 and request.get('sequence') == sequence
                and type(request.get('frame')) is int and request['frame'] >= 0
                and isinstance(request.get('name'), str)
                and re.fullmatch(r'[a-zA-Z0-9_-]+\.png', request['name']), 'invalid capture request')
        require(logged[sequence - 1] == (str(sequence), request['name'], str(request['frame'])),
                'capture request log mismatch')
        image_name = f"{sequence:06}-{request['name']}"
        require(receipt.get('schema') == 1 and receipt.get('sequence') == sequence
                and receipt.get('method') == ('desktop-gdi-client' if mode == 'desktop' else 'window-wgc-client')
                and receipt.get('pid') == launch['pid']
                and receipt.get('unobscured') is (mode == 'desktop') and receipt.get('image') == image_name
                and receipt.get('width') == 960 and receipt.get('height') == 540,
                'invalid desktop capture receipt')
        for field, maximum in (('requestAgeMs', 2000), ('durationMs', 1000)):
            value = receipt.get(field)
            require(type(value) in (int, float) and math.isfinite(value) and 0 <= value <= maximum,
                    'desktop capture timing invalid')
        age = (utc(receipt['capturedUtc']) - utc(request['requestedUtc'])).total_seconds() * 1000
        require(receipt['requestAgeMs'] <= age <= 3500, 'desktop capture timestamp mismatch')
        require(all(type(receipt.get(key)) is int and receipt[key] >= 0 for key in ('left', 'top')),
                'invalid desktop capture origin')
        image_path = runtime / 'captures' / image_name
        require(receipt.get('requestSha256') == digest(request_path)
                and receipt.get('sha256') == digest(image_path), 'capture content hash mismatch')
        with Image.open(image_path) as image:
            require(image.format == 'PNG' and image.size == (960, 540), 'capture PNG dimensions invalid')
            image.verify()
        with Image.open(image_path) as image:
            extrema = image.convert('RGB').getextrema()
        require(max(hi - lo for lo, hi in extrema) > 16, 'desktop capture is blank or nearly uniform')
        images.append(image_name)
        answer['captures'].append(dict(sequence=sequence, requestHash=digest(request_path),
                                       receiptHash=digest(receipt_path), imageHash=digest(image_path),
                                       requestAgeMs=receipt['requestAgeMs'], durationMs=receipt['durationMs']))
    require(sorted(p.name for p in (runtime / 'captures').iterdir()) == sorted(expected + images),
            'unexpected desktop capture artifacts')
    answer['scope'] = 'Owned client pixels captured after request; not exact request frame or hardware latency.'
    return answer
