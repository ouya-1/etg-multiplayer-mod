import hashlib
from pathlib import Path
import struct
import sys
import tempfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / 'native' / 'steamnet_bridge' / 'tools'))
from analyze_latency_capture import distribution, frame_summary, generation_summary


class LatencyCaptureTests(unittest.TestCase):
    def capture(self, payloads, digest=None):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        path = Path(folder.name) / 'input.frames'
        whole = b'x' * 1101
        digest = digest or hashlib.sha256(whole).digest()
        packets = [bytes(i % 256 for i in range(size)) for size in (1, 1199, 1200, 4096, 65507)]
        packets.append(b'NEGATIVE-CONTROL')
        for floor, offset, body in payloads:
            header = b'ETGM' + bytes([0xAE, 0, 0, 68]) + struct.pack('<iIii', floor, 7, 1101, offset)
            inner = header + digest + body
            envelope = bytearray(36)
            envelope[:5] = b'ETGM\x0f'
            struct.pack_into('<H', envelope, 6, floor)
            struct.pack_into('<H', envelope, 32, len(inner))
            packets.append(bytes(envelope) + inner)
        path.write_bytes(b''.join(struct.pack('<i', len(p)) + p for p in packets))
        return path

    def test_duplicates_and_complete_digest(self):
        path = self.capture([(1, 0, b'x' * 1100), (1, 1100, b'x'), (1, 0, b'x' * 1100)])
        row, = generation_summary(path, 0, True)['snapshots']
        self.assertEqual((row['uniqueChunks'], row['duplicatePackets']), (2, 1))
        self.assertEqual(row['duplicateWireBytes'], 1192)
        self.assertTrue(row['completeDigestVerified'])

    def test_missing_chunks_are_not_complete(self):
        path = self.capture([(1, 0, b'x' * 1100)])
        self.assertFalse(generation_summary(path, 0, True)['snapshots'][0]['completeDigestVerified'])

    def test_floors_do_not_merge(self):
        path = self.capture([(1, 0, b'x' * 1100), (2, 1100, b'x')])
        rows = generation_summary(path, 0, True)['snapshots']
        self.assertEqual(len(rows), 2)
        self.assertTrue(all(not row['completeDigestVerified'] for row in rows))

    def test_conflicting_duplicate_rejected(self):
        path = self.capture([(1, 1100, b'x'), (1, 1100, b'y')])
        with self.assertRaisesRegex(ValueError, 'conflicting duplicate'):
            generation_summary(path, 0, True)

    def test_origin_bindings_do_not_merge(self):
        path = self.capture([(1, 0, b'x' * 1100), (1, 1100, b'x')])
        data = bytearray(path.read_bytes())
        cursor = 0
        packet_index = 0
        while cursor < len(data):
            size, = struct.unpack_from('<i', data, cursor)
            if packet_index == 7:
                struct.pack_into('<I', data, cursor + 4 + 28, 99)
            cursor += 4 + size
            packet_index += 1
        path.write_bytes(data)
        rows = generation_summary(path, 0, True)['snapshots']
        self.assertEqual(len(rows), 2)
        self.assertTrue(all(not row['completeDigestVerified'] for row in rows))

    def test_bad_digest_rejected(self):
        path = self.capture([(1, 0, b'x' * 1100), (1, 1100, b'x')], bytes(32))
        with self.assertRaisesRegex(ValueError, 'digest mismatch'):
            generation_summary(path, 0, True)

    def test_frame_startup_is_not_combat(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / 'frames.tsv'
            path.write_text('seconds\tdeltaMs\tframe\tloading\n'
                            '3\t2000\t2\tFalse\n4\t100\t11\tTrue\n5\t8\t12\tFalse\n')
            result = frame_summary(path)
            self.assertEqual(result['startupFrames']['maximum'], 2000)
            self.assertEqual(result['loadingFlagTrue']['maximum'], 100)
            self.assertEqual(result['otherNotProvenCombat']['maximum'], 8)
        self.assertEqual(distribution([]), dict(count=0))


if __name__ == '__main__':
    unittest.main()
