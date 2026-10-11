"""Execute the production relay entry under sentinels; never load Steam or Unity."""
import ast
import copy
from datetime import datetime, timezone
import hashlib
import json
from pathlib import Path
import unittest

PROJECT = Path(__file__).resolve().parents[2]
SOURCE = PROJECT / 'native/steamnet_bridge/tools/run_game_relay.py'
MARKER = 'NATIVE_STORAGE_ISOLATION_UNVERIFIED:'
MODES = (
    dict(live=False), dict(live=True), dict(live=True, combat=True),
    dict(live=True, response=True), dict(live=True, full_run=True),
    dict(live=True, full_run=True, combat_response=True),
    dict(live=True, preserve_policy=True), dict(live=True, seed=0),
)


class EnvironmentBoundary(RuntimeError):
    pass


def production_function():
    tree = ast.parse(SOURCE.read_text(encoding='utf-8-sig'), str(SOURCE))
    functions = [node for node in tree.body if isinstance(node, ast.FunctionDef) and node.name == 'run']
    if len(functions) != 1:
        raise AssertionError('unique production run function missing')
    return functions[0]


def invoke(function, game, options):
    calls = []

    def boundary(*args, **kwargs):
        calls.append('environment/argument boundary')
        raise EnvironmentBoundary('UNIT_ENVIRONMENT_BOUNDARY_REACHED')

    # The actual production body is unmodified. Nothing beyond its first
    # comparison/environment boundary is available; a missing guard fails here
    # instead of accessing paths, subprocesses, accounts, sockets or Sandbox.
    scope = {'comparison_arguments': boundary}
    module = ast.Module(body=[copy.deepcopy(function)], type_ignores=[])
    exec(compile(ast.fix_missing_locations(module), str(SOURCE), 'exec'), scope)
    error = None
    try:
        scope['run'](object(), object(), object(), game=game, **options)
    except Exception as caught:
        error = caught
    return error, calls


def refuses_all_game_modes(function):
    for options in MODES:
        error, calls = invoke(function, True, options)
        if type(error) is not RuntimeError or not str(error).startswith(MARKER) or calls:
            return False
    for live in (False, True):
        error, calls = invoke(function, False, dict(live=live))
        if not isinstance(error, EnvironmentBoundary) or len(calls) != 1:
            return False
    return True


class GameRelayStorageBlockTests(unittest.TestCase):
    def test_game_modes_refuse_before_any_environment_or_argument_access(self):
        function = production_function()
        for options in MODES:
            with self.subTest(**options):
                error, calls = invoke(function, True, options)
                self.assertEqual(calls, [], 'environment/arguments reached before launch block')
                self.assertIs(type(error), RuntimeError)
                self.assertTrue(str(error).startswith(MARKER), repr(error))

    def test_relay_only_keeps_existing_preflight_and_live_path(self):
        # Reaching the sentinel is all that is claimed: no real relay is run.
        for live in (False, True):
            with self.subTest(live=live):
                error, calls = invoke(production_function(), False, dict(live=live))
                self.assertIsInstance(error, EnvironmentBoundary)
                self.assertEqual(len(calls), 1)

    def test_missing_late_inverted_and_live_only_mutants_are_rejected(self):
        original = production_function()
        self.assertTrue(refuses_all_game_modes(original), 'baseline must satisfy behavior before mutation testing')
        self.assertIsInstance(original.body[0], ast.If, 'launch block must precede all validation/side effects')
        for name in ('missing', 'late', 'inverted', 'live-only'):
            with self.subTest(mutation=name):
                mutant = copy.deepcopy(original)
                guard = mutant.body[0]
                if name == 'missing':
                    del mutant.body[0]
                elif name == 'late':
                    mutant.body[0], mutant.body[1] = mutant.body[1], mutant.body[0]
                elif name == 'inverted':
                    guard.test = ast.UnaryOp(op=ast.Not(), operand=guard.test)
                else:
                    guard.test = ast.BoolOp(op=ast.And(), values=[guard.test, ast.Name(id='live', ctx=ast.Load())])
                self.assertFalse(refuses_all_game_modes(mutant), 'mutant escaped completed behavior cases: ' + name)


if __name__ == '__main__':
    result = unittest.TextTestRunner(verbosity=2).run(unittest.defaultTestLoader.loadTestsFromTestCase(GameRelayStorageBlockTests))
    output = PROJECT / 'build' / ('relay-storage-block-' + datetime.now().strftime('%Y%m%d-%H%M%S-%f'))
    output.mkdir(parents=True)
    manifest = {}
    for file in (SOURCE, Path(__file__).resolve()):
        content = file.read_bytes()
        (output / file.name).write_bytes(content)
        manifest[str(file)] = hashlib.sha256(content).hexdigest()
    summary = dict(tests=result.testsRun, failures=len(result.failures), errors=len(result.errors),
                   gameModes=len(MODES), relayOnlySentinelModes=2, mutationCount=4 if result.wasSuccessful() else 0,
                   nativeUnityExecution=False, steamExecution=False, sandboxExecution=False,
                   nativeStorageIsolationVerified=False, liveLaunchPermitted=False,
                   updatedUtc=datetime.now(timezone.utc).isoformat(), sourceSha256=manifest)
    (output / 'summary.json').write_text(json.dumps(summary, indent=2), encoding='utf-8')
    print('RELAY-STORAGE-BLOCK', 'PASS' if result.wasSuccessful() else 'FAIL', output)
    raise SystemExit(0 if result.wasSuccessful() else 1)
