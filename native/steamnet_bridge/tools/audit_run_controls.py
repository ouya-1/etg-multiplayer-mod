"""Revalidate requested launch controls; no process, gameplay or save operations."""
from pathlib import Path

from verify_pair_results import file_hash, read_json, require


CONTROL_CHOICES = {
    'graphicsThreading': ('default', 'single'),
    'graphicsBackend': ('native', 'glcore'),
    'cameraView': ('native', 'room'),
    'screenshotCapture': ('unity', 'desktop', 'window'),
}
CONTROL_KEYS = tuple(CONTROL_CHOICES) + ('perfCounters',)
MARKERS = {
    'graphicsThreading': '-etgm-graphics-threading',
    'graphicsBackend': '-etgm-graphics-backend',
    'cameraView': '-etgm-camera-view',
    'screenshotCapture': '-etgm-screenshot-capture',
}


def validate_values(record):
    require(isinstance(record, dict), 'invalid run controls record')
    for key, choices in CONTROL_CHOICES.items():
        require(type(record.get(key)) is str and record[key] in choices,
                'missing or invalid run control: ' + key)
    require(type(record.get('perfCounters')) is bool, 'missing or invalid run control: perfCounters')
    return {key: record[key] for key in CONTROL_KEYS}


def runner_arguments(record):
    controls = validate_values(record)
    args = []
    for key in CONTROL_CHOICES:
        args += ['-' + key[0].upper() + key[1:], controls[key]]
    if controls['perfCounters']:
        args.append('-PerfCounters')
    return args


def validate_launch(launch, controls):
    controls = validate_values(controls)
    require(isinstance(launch, dict), 'invalid launch receipt')
    args = launch.get('arguments')
    require(isinstance(args, list) and all(type(arg) is str for arg in args), 'invalid launch arguments')
    lowered = [arg.lower() for arg in args]
    for key, marker in MARKERS.items():
        require(lowered.count(marker) == 1 and args.count(marker) == 1,
                'missing or duplicate launch control: ' + key)
        index = args.index(marker)
        require(index + 1 < len(args) and args[index + 1] == controls[key],
                'launch control mismatch: ' + key)
    require(lowered.count('-etgm-perf') == int(controls['perfCounters'])
            and args.count('-etgm-perf') == int(controls['perfCounters']),
            'launch control mismatch: perfCounters')
    return controls


def validate_graphics_request(evidence, controls):
    controls = validate_values(controls)
    require(isinstance(evidence, dict), 'invalid graphics runtime receipt')
    require(evidence.get('requested') == controls['graphicsThreading'],
            'runtime control mismatch: graphicsThreading')
    require(evidence.get('backendRequested') == controls['graphicsBackend'],
            'runtime control mismatch: graphicsBackend')
    # Actual device/native log verification remains in audit_native_graphics;
    # these requested fields cannot substitute for that independent evidence.


def audit(game, record, report):
    controls = validate_values(record)
    claimed = validate_values(report)
    snapshot = report.get('gameResult')
    require(isinstance(snapshot, dict), 'relay game result snapshot missing')
    try:
        validate_values(snapshot)
    except ValueError as error:
        raise ValueError('invalid relay game result snapshot: ' + str(error)) from error
    require(snapshot == record, 'relay game result snapshot mismatch')
    for key in CONTROL_KEYS:
        require(controls[key] == claimed[key], 'relay run control mismatch: ' + key)
    current = read_json(game / 'result.json')
    validate_values(current)
    require(current == record, 'run result changed during control audit')
    roles = {}
    for role in ('A', 'B'):
        runtime = game / role
        validate_launch(read_json(runtime / 'launch.json'), controls)
        validate_graphics_request(read_json(runtime / 'graphics-runtime.json'), controls)
        roles[role] = {name: file_hash(runtime / name)
                       for name in ('launch.json', 'graphics-runtime.json')}
    return dict(schema=1, controls=controls, roles=roles,
                auditorSha256=file_hash(Path(__file__)),
                scope='Requested settings and per-role launch/runtime receipts; not FPS, gameplay or isolation proof.')
