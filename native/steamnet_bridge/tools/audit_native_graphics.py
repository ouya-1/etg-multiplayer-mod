"""Cross-check isolated graphics mode without treating it as a product optimization."""
import hashlib
import re

from verify_pair_results import read_json, require


def validate(evidence, launch, log, requested):
    require(requested in ('default', 'single'), 'unknown graphics threading request')
    require(evidence.get('requested') == requested and type(evidence.get('multithreaded')) is bool,
            'graphics runtime receipt mismatch')
    for key in ('deviceType', 'deviceName', 'deviceVersion', 'unityVersion'):
        require(isinstance(evidence.get(key), str) and evidence[key].strip(), 'missing graphics identity')
    args = launch['arguments']
    require(isinstance(args, list) and all(isinstance(arg, str) for arg in args), 'invalid launch arguments')
    marker = '-etgm-graphics-threading'
    require(args.count(marker) == 1 and args.index(marker) + 1 < len(args)
            and args[args.index(marker) + 1] == requested, 'graphics launch request mismatch')
    switches = [arg for arg in args if arg.startswith(('-force-gfx', '-force-d3d', '-force-gl', '-force-opengl'))]
    require(switches == (['-force-gfx-st'] if requested == 'single' else []), 'unexpected graphics override')
    require(re.findall(r'^GfxDevice: creating device client; threaded=([01])\s*$', log, re.M)
            == [str(int(evidence['multithreaded']))], 'graphics native log mismatch')
    if requested == 'single':
        require(evidence['multithreaded'] is False and evidence['deviceType'] == 'Direct3D11',
                'single-thread D3D11 diagnostic not applied')
    return evidence


def audit(runtime, requested):
    names = ('graphics-runtime.json', 'launch.json', 'player.log')
    evidence = validate(read_json(runtime / names[0]), read_json(runtime / names[1]),
                        (runtime / names[2]).read_text(encoding='utf-8-sig'), requested)
    return dict(runtime=evidence, hashes={name: hashlib.sha256((runtime / name).read_bytes()).hexdigest()
                                         for name in names})
