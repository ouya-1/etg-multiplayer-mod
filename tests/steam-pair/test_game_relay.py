"""Boundary tests only; live Steam and native game results remain separate evidence."""
import importlib.util
import json
from pathlib import Path
import struct
import sys
import tempfile
import unittest
from unittest.mock import patch

TOOLS = Path(__file__).resolve().parents[2] / 'native' / 'steamnet_bridge' / 'tools'
sys.path.insert(0, str(TOOLS))
from run_game_relay import LocalBridge, endpoint_configs, guest_command, comparison_arguments


class RelayConfigurationTests(unittest.TestCase):
    def test_comparison_arguments_are_explicit(self):
        for mode in ('legacy', 'bounded'):
            self.assertEqual(comparison_arguments(mode, 892748981),
                             ['-GenerationScheduler', mode, '-Seed', '892748981'])

    def test_comparison_rejects_invalid_inputs(self):
        for seed in (0, -1, 2147483648, True, '1'):
            with self.assertRaisesRegex(ValueError, 'invalid comparison seed'):
                comparison_arguments('bounded', seed)
        with self.assertRaisesRegex(ValueError, 'invalid generation scheduler'):
            comparison_arguments('unknown', 1)

    def test_remote_pose_clock_is_explicit_and_validated(self):
        for mode in ('source', 'arrival'):
            self.assertEqual(comparison_arguments('bounded', 1, mode)[-2:], ['-RemotePoseClock', mode])
        with self.assertRaisesRegex(ValueError, 'invalid remote pose clock'):
            comparison_arguments('bounded', 1, 'unknown')

    def test_policy_mode_reaches_both_serialized_endpoints(self):
        for enabled in (False, True):
            with self.subTest(preserve_policy=enabled):
                host, guest = json.loads(json.dumps(endpoint_configs(
                    'host-id', 'guest-id', 'run-id', Path('relay-example'), 540, enabled)))
                self.assertIs(host['preservePolicy'], enabled)
                self.assertIs(guest['preservePolicy'], enabled)
                self.assertEqual((host['role'], guest['role']), ('host', 'join'))
                self.assertEqual(host['localId'], guest['remoteId'])
                self.assertEqual(host['remoteId'], guest['localId'])
                self.assertEqual(host['ipc'], str(Path('relay-example') / 'A'))
                self.assertEqual(guest['ipc'], r'C:\EtgmOutput\relay-example\B')
                for config in (host, guest):
                    self.assertEqual((config['runId'], config['timeout'], config['virtualPort']),
                                     ('run-id', 540, 27849))

    def test_guest_pwsh_path_with_spaces_is_quoted(self):
        command = guest_command(r'C:\Program Files\PowerShell\7\pwsh.exe', '-File', r'C:\EtgmInput\test.ps1')
        self.assertTrue(command.startswith('"C:\\Program Files\\PowerShell\\7\\pwsh.exe" -NoProfile '))

    def test_guest_shell_never_falls_back_to_windows_powershell(self):
        for shell in ('powershell.exe', r'C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe',
                      'pwsh.exe"\r\n', 'cmd.exe'):
            with self.subTest(shell=shell):
                with self.assertRaisesRegex(ValueError, 'no Windows PowerShell fallback'):
                    guest_command(shell, '-File', 'test.ps1')


class Socket:
    def __init__(self):
        self.incoming = []
        self.outgoing = []
    def setsockopt(self, *args): pass
    def bind(self, value): self.bound = value
    def setblocking(self, value): pass
    def recvfrom(self, size):
        if not self.incoming: raise BlockingIOError()
        return self.incoming.pop(0)
    def sendto(self, data, target): self.outgoing.append((data, target))
    def close(self): pass


class RelayBridgeTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name)
        self.sock = Socket()
        with patch('run_game_relay.socket.socket', return_value=self.sock):
            self.bridge = LocalBridge(self.root, 1)
    def tearDown(self):
        self.bridge.close()
        self.temp.cleanup()
    def output(self, data):
        with (self.root / 'output.frames').open('ab') as f: f.write(data)
    def test_only_own_loopback_endpoint(self):
        self.assertEqual(self.sock.bound, ('127.0.0.1', 19178))
        self.sock.incoming.append((b'game', ('127.0.0.1', 18178)))
        self.bridge.tick()
        self.assertEqual((self.root / 'input.frames').read_bytes(), struct.pack('<i', 4) + b'game')
        self.assertEqual(self.sock.outgoing, [])  # Never directly forward to another game.
    def test_wrong_source_never_enters_spool(self):
        self.sock.incoming.append((b'bypass', ('127.0.0.1', 18177)))
        with self.assertRaisesRegex(ValueError, 'unexpected UDP source'): self.bridge.tick()
        self.assertEqual((self.root / 'input.frames').read_bytes(), b'')
    def test_partial_header_waits(self):
        frame = struct.pack('<i', 3) + b'abc'
        self.output(frame[:2]); self.bridge.tick()
        self.assertEqual(self.sock.outgoing, [])
        self.output(frame[2:]); self.bridge.tick()
        self.assertEqual(self.sock.outgoing, [(b'abc', ('127.0.0.1', 18178))])
    def test_partial_payload_waits(self):
        self.output(struct.pack('<i', 5) + b'ab'); self.bridge.tick()
        self.assertEqual(self.sock.outgoing, [])
        self.output(b'cde'); self.bridge.tick()
        self.assertEqual(self.bridge.received, 1)
        self.assertEqual(self.sock.outgoing[0][0], b'abcde')
    def test_invalid_length_rejected(self):
        self.output(struct.pack('<i', 65508))
        with self.assertRaisesRegex(ValueError, 'invalid IPC output'): self.bridge.tick()
    def test_empty_game_packet_rejected(self):
        self.sock.incoming.append((b'', ('127.0.0.1', 18178)))
        with self.assertRaisesRegex(ValueError, 'IPC input cap'): self.bridge.tick()
    def test_each_record_is_one_datagram(self):
        self.output(struct.pack('<i', 1) + b'a' + struct.pack('<i', 2) + b'bc')
        self.bridge.tick(); self.bridge.tick()
        self.assertEqual(self.sock.outgoing, [(b'a', ('127.0.0.1', 18178)), (b'bc', ('127.0.0.1', 18178))])
        self.assertEqual(self.bridge.received, 2)



# Supplemental capture audit is deliberately unable to accept fixed network samples alone.
from inspect_game_relay_frames import frames, summarize

class RelayCaptureAuditTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.path = Path(self.temp.name) / 'capture.frames'
    def write_frames(self, packets):
        self.path.write_bytes(b''.join(struct.pack('<i', len(p)) + p for p in packets))
    def preflight(self):
        return [bytes(i % 256 for i in range(n)) for n in [1, 1199, 1200, 4096, 65507]]
    def test_fixed_samples_are_not_game_evidence(self):
        self.write_frames(self.preflight())
        with self.assertRaisesRegex(ValueError, 'no game data'): summarize(self.path, 0)
    def test_game_only_counts_exclude_preflight(self):
        self.write_frames(self.preflight() + [b'ETGM\x01\x00\x00\x00'])
        d = summarize(self.path, 0)
        self.assertEqual((d['gamePackets'], d['gameBytes']), (1, 8))
        self.assertEqual(d['messageTypes'], {'0x01': 1})
    def test_non_game_payload_after_preflight_rejected(self):
        self.write_frames(self.preflight() + [b'NOT-A-GAME'])
        with self.assertRaisesRegex(ValueError, 'game-wire'): summarize(self.path, 0)
    def test_wrong_role_preflight_rejected(self):
        self.write_frames(self.preflight() + [b'ETGM\x01\x00\x00\x00'])
        with self.assertRaisesRegex(ValueError, 'prefix'): summarize(self.path, 1)
    def test_truncated_header_rejected(self):
        self.path.write_bytes(b'\x04\x00')
        with self.assertRaisesRegex(ValueError, 'header'): list(frames(self.path))
    def test_truncated_payload_rejected(self):
        self.path.write_bytes(struct.pack('<i', 8) + b'ETGM')
        with self.assertRaisesRegex(ValueError, 'body'): list(frames(self.path))
    def test_bad_envelope_length_rejected(self):
        data = b'ETGM\x0f' + bytes(31) + b'ETGM\x01\x00\x00\x00'
        self.write_frames(self.preflight() + [data])
        with self.assertRaisesRegex(ValueError, 'envelope'): summarize(self.path, 0)

if __name__ == '__main__': unittest.main()
