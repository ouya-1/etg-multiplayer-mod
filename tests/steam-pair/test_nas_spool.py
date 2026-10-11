"""Offline NAS stream/ownership tests; never connects to Steam or NAS."""
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import struct
import sys
import tempfile
import threading
import unittest
from unittest.mock import patch

TOOLS = Path(__file__).resolve().parents[2] / 'native/steamnet_bridge/tools'
sys.path.insert(0, str(TOOLS))
from nas_spool import Decoder, NasSpool, frame, CHUNK, MAX_FILE
from nas_forward import request_forward
from live_snapshot import read_snapshot
import run_nas_relay
from guest_lab import Lab


class Channel:
    def __init__(self):
        self.sent = bytearray()
        self.incoming = bytearray()
        self.closed = self.eof_received = False
    def settimeout(self, value): pass
    def sendall(self, value): self.sent.extend(value)
    def recv_ready(self): return bool(self.incoming)
    def recv(self, count):
        value = bytes(self.incoming[:count]); del self.incoming[:count]; return value
    def close(self): self.closed = True


class Tests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name)
        (self.root / 'input.frames').write_bytes(b'')
        self.channel = Channel()
        self.spool = NasSpool(self.channel, self.root, 'run', 'token')
    def tearDown(self):
        self.spool.close()
        self.temp.cleanup()
    def admit(self): self.spool._receive(0, b'ETGM-NAS/1\nrun\ntoken')
    def test_fragmented_frames(self):
        d = Decoder(); packet = frame(3, b'x' * (CHUNK + 8))
        for b in packet[:-1]:
            d.feed(bytes([b])); self.assertIsNone(d.take())
        d.feed(packet[-1:]); self.assertEqual(d.take(), (3, b'x' * (CHUNK + 8)))
        self.assertIsNone(d.take())
    def test_coalesced(self):
        d = Decoder(); d.feed(frame(0, b'a') + frame(2, b'b'))
        self.assertEqual(d.take(), (0, b'a')); self.assertEqual(d.take(), (2, b'b'))
    def test_invalid_headers(self):
        for data in (struct.pack('<BI', 3, CHUNK + 9), struct.pack('<BI', 8, 0)):
            d = Decoder(); d.feed(data)
            with self.assertRaises(ValueError): d.take()
        with self.assertRaises(ValueError): frame(1, b'x' * (CHUNK + 9))
    def test_buffer_bound(self):
        with self.assertRaises(ValueError): Decoder().feed(b'x' * (2 * (CHUNK + 13) + 1))
    def test_wrong_admission_and_replay(self):
        for kind, payload in ((0, b'bad'), (3, b'ETGM-NAS/1\nrun\ntoken')):
            with self.assertRaises(ValueError): self.spool._receive(kind, payload)
        self.admit()
        with self.assertRaises(ValueError): self.admit()
    def test_input_stream_and_control_order(self):
        self.admit(); self.channel.sent.clear()
        payload = b'x' * (CHUNK * 5 + 7)
        (self.root / 'input.frames').write_bytes(payload)
        (self.root / 'stop').touch()
        self.spool.tick()
        self.assertIsNone(self.spool.controls)
        self.spool.tick()
        self.assertEqual(self.spool.controls, 2)
        self.assertEqual(self.spool.sent_hash.hexdigest(), hashlib.sha256(payload).hexdigest())
        d = Decoder(); messages = []
        raw = bytes(self.channel.sent)
        for at in range(0, len(raw), 32768):
            d.feed(raw[at:at+32768])
            while True:
                m = d.take()
                if m is None: break
                messages.append(m)
        self.assertEqual(messages[-1], (2, b'\x02'))
        self.assertEqual(b''.join(x[1][8:] for x in messages[:-1]), payload)
    def test_output_offsets_and_cap(self):
        self.admit(); self.spool._receive(3, struct.pack('<q', 0) + b'abc')
        self.assertEqual((self.root / 'output.frames').read_bytes(), b'abc')
        for offset in (-1, 0, 4):
            with self.assertRaises(ValueError): self.spool._receive(3, struct.pack('<q', offset) + b'x')
        self.spool.received = MAX_FILE
        with self.assertRaises(ValueError): self.spool._receive(3, struct.pack('<q', MAX_FILE) + b'x')
    def test_no_output_overwrite(self):
        self.admit(); (self.root / 'output.frames').write_bytes(b'evidence')
        with self.assertRaises(FileExistsError): self.spool._receive(3, struct.pack('<q', 0) + b'x')
    def test_flags(self):
        self.admit(); self.spool._receive(4, b'\x03')
        self.assertTrue((self.root / 'ready').exists()); self.assertTrue((self.root / 'paused').exists())
        self.spool._receive(4, b'\x01'); self.assertFalse((self.root / 'paused').exists())
        for invalid in (b'', b'\x04', b'\x00\x01'):
            with self.assertRaises(ValueError): self.spool._receive(4, invalid)
    def test_no_post_stop_input_or_revoke(self):
        self.admit(); (self.root / 'stop').touch(); self.spool.tick()
        (self.root / 'stop').unlink()
        with self.assertRaises(ValueError): self.spool.tick()
        (self.root / 'stop').touch(); (self.root / 'input.frames').write_bytes(b'x')
        with self.assertRaises(ValueError): self.spool.tick()
    def test_final_receipt(self):
        self.admit(); (self.root / 'stop').touch(); self.spool.tick()
        h = hashlib.sha256(b'').hexdigest()
        good = dict(exitCode=0, inputBytes=0, outputBytes=0, inputSha256=h, outputSha256=h)
        for key, value in [('exitCode', 1), ('inputBytes', False), ('outputSha256', 'bad')]:
            wrong = dict(good, **{key: value})
            with self.assertRaises(ValueError): self.spool._receive(5, json.dumps(wrong).encode())
        self.spool._receive(5, json.dumps(good).encode()); self.assertEqual(self.spool.complete, good)
        with self.assertRaises(ValueError): self.spool._receive(4, b'\x01')
    def test_status_telemetry(self):
        self.admit()
        value = dict(inputCount=6, sent=5, received=5, sentBytes=72003, receivedBytes=72003,
                     pausedDrops=1, paused=True, verified=True, seconds=1.0)
        self.spool._receive(7, json.dumps(value).encode())
        self.assertEqual(self.spool.remote_status, value)
        for name, bad in [('inputCount', False), ('pausedDrops', -1), ('verified', 1)]:
            with self.assertRaises(ValueError): self.spool._receive(7, json.dumps(dict(value, **{name: bad})).encode())
    def test_live_snapshot_allows_relay_delete_move_while_reading(self):
        path = self.root / 'snapshot.json'; replacement = self.root / 'replacement.json'
        path.write_text('{"counter":1}'); replacement.write_text('{"counter":2}')
        original_loads = json.loads
        def while_open(data):
            # Match SteamGameRelay.Snapshot (Delete then Move), not Win32 replace-in-place.
            path.unlink()
            replacement.rename(path)
            return original_loads(data)
        with patch('live_snapshot.json.loads', side_effect=while_open):
            self.assertEqual(read_snapshot(path), {'counter': 1})
        self.assertEqual(read_snapshot(path), {'counter': 2})
        path.unlink(); self.assertIsNone(read_snapshot(path))
    def test_live_snapshot_cap(self):
        path = self.root / 'snapshot.json'; path.write_bytes(b'x' * 8193)
        with self.assertRaises(ValueError): read_snapshot(path)
    def test_input_truncation(self):
        self.admit(); (self.root / 'input.frames').write_bytes(b'abc'); self.spool.tick()
        (self.root / 'input.frames').write_bytes(b'')
        with self.assertRaises(ValueError): self.spool.tick()
    def test_close_failure_still_closes_channel(self):
        class BadClose:
            def close(self): raise OSError('fixture')
        self.spool.input = BadClose()
        with self.assertRaises(RuntimeError): self.spool.close()
        self.assertTrue(self.channel.closed)
        self.spool.input = None
    def test_no_external_lab_import(self):
        before = list(sys.path)
        with self.assertRaisesRegex(ValueError, 'External lab directories'):
            Lab(self.root)
        self.assertEqual(sys.path, before)
    def test_forward_timeout_closes_dedicated_session(self):
        event = threading.Event()
        class Hung:
            closed = False
            def get_transport(self): return self
            def request_port_forward(self, *args): event.wait(1); return 1234
            def close(self): self.closed = True; event.set()
        client = Hung()
        with self.assertRaises(TimeoutError): request_forward(client, timeout=.01)
        self.assertTrue(client.closed)
    def test_eof_and_partial(self):
        self.channel.incoming.extend(b'\x00\x00'); self.channel.eof_received = True
        with self.assertRaises(EOFError): self.spool.tick()
    def test_default_is_offline(self):
        with patch.object(run_nas_relay, 'verify_package', return_value={}), \
             patch.object(run_nas_relay, 'Lab', side_effect=AssertionError('must not connect')), \
             patch.object(run_nas_relay, 'local_steam', side_effect=AssertionError('must not inspect Steam')):
            self.assertEqual(run_nas_relay.run(self.root, 'unused', live=False), 0)
    def test_unity_option_not_present(self):
        with patch.object(sys, 'argv', ['runner', '--package', 'p', '--lab-directory', 'l', '--game']), \
             patch.object(run_nas_relay, 'run', side_effect=AssertionError('must not run')):
            with self.assertRaises(SystemExit) as caught: run_nas_relay.main()
            self.assertEqual(caught.exception.code, 2)


if __name__ == '__main__': unittest.main()
