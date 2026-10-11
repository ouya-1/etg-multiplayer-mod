"""Bounded NAS SSH spool adapter. No listener on the local PC or LAN; no Steam API here."""
import hashlib
import hmac
import json
from pathlib import Path
import struct
import time

CHUNK = 65536
MAX_FILE = 256 * 1024 * 1024


def frame(kind, payload):
    if not 0 <= kind <= 7 or len(payload) > CHUNK + 8:
        raise ValueError('NAS frame cap/type')
    return struct.pack('<BI', kind, len(payload)) + payload


class Decoder:
    def __init__(self):
        self.buffer = bytearray()

    def feed(self, data):
        if len(self.buffer) + len(data) > 2 * (CHUNK + 13):
            raise ValueError('NAS receive buffer cap')
        self.buffer.extend(data)

    def take(self):
        if len(self.buffer) < 5:
            return None
        kind, count = struct.unpack_from('<BI', self.buffer)
        if kind > 7 or count > CHUNK + 8:
            raise ValueError('NAS frame cap/type')
        if len(self.buffer) < count + 5:
            return None
        value = kind, bytes(self.buffer[5:5 + count])
        del self.buffer[:5 + count]
        return value


class NasSpool:
    def __init__(self, channel, directory, run_id, token):
        self.channel = channel
        self.path = Path(directory)
        self.decoder = Decoder()
        self.hello = ('ETGM-NAS/1\n' + run_id + '\n' + token).encode('ascii')
        self.admitted = False
        self.complete = None
        self.remote_status = None
        self.input = self.output = None
        self.sent = self.received = 0
        self.sent_hash = hashlib.sha256()
        self.received_hash = hashlib.sha256()
        self.controls = None
        self.channel.settimeout(5)

    def _receive(self, kind, data):
        if not self.admitted:
            if kind != 0 or not hmac.compare_digest(data, self.hello):
                raise ValueError('NAS admission mismatch')
            self.hello = b''
            self.channel.sendall(frame(0, b'OK'))
            self.admitted = True
            return
        if self.complete is not None:
            raise ValueError('NAS traffic after final receipt')
        if kind == 3:
            if len(data) <= 8 or struct.unpack_from('<q', data)[0] != self.received:
                raise ValueError('NAS output offset')
            if self.received + len(data) - 8 > MAX_FILE:
                raise ValueError('NAS output cap')
            if self.output is None:
                self.output = (self.path / 'output.frames').open('xb', buffering=0)
            self.output.write(data[8:])
            self.received_hash.update(data[8:])
            self.received += len(data) - 8
        elif kind == 4:
            if len(data) != 1 or data[0] & ~3:
                raise ValueError('NAS invalid status flags')
            for name, bit in [('ready', 1), ('paused', 2)]:
                p = self.path / name
                if data[0] & bit:
                    if not p.exists():
                        p.write_text('NAS remote acknowledgement', encoding='ascii')
                else:
                    p.unlink(missing_ok=True)
        elif kind == 7:
            status = json.loads(data)
            if not isinstance(status, dict) or len(data) > 8192:
                raise ValueError('NAS invalid status snapshot')
            for name in ('inputCount', 'sent', 'received', 'sentBytes', 'receivedBytes', 'pausedDrops'):
                if type(status.get(name)) is not int or status[name] < 0:
                    raise ValueError('NAS invalid status counter')
            if type(status.get('verified')) is not bool or type(status.get('paused')) is not bool:
                raise ValueError('NAS invalid status state')
            self.remote_status = status
        elif kind == 5:
            result = json.loads(data)
            expected = dict(exitCode=0, inputBytes=self.sent, outputBytes=self.received,
                            inputSha256=self.sent_hash.hexdigest(), outputSha256=self.received_hash.hexdigest())
            if not self.controls or not self.controls & 2 or result != expected:
                raise ValueError('NAS final stream reconciliation failed')
            # bool/int aliases must not satisfy typed final counters.
            if any(type(result[k]) is not int for k in ('exitCode', 'inputBytes', 'outputBytes')):
                raise ValueError('NAS invalid final counter type')
            self.channel.sendall(frame(6, b'\x01'))
            self.complete = result
        else:
            raise ValueError('NAS unexpected guest message')

    def tick(self):
        if self.complete is not None:
            return
        for _ in range(16):
            message = self.decoder.take()
            if message is not None:
                self._receive(*message)
                continue
            if not self.channel.recv_ready():
                break
            data = self.channel.recv(CHUNK)
            if not data:
                raise EOFError('NAS tunnel closed')
            self.decoder.feed(data)
        if self.complete is not None:
            if self.decoder.buffer or self.channel.recv_ready():
                raise ValueError('NAS bytes after completion')
            return
        if self.channel.closed or self.channel.eof_received:
            raise EOFError('NAS tunnel closed before completion')
        if not self.admitted:
            return
        if self.input is None:
            self.input = (self.path / 'input.frames').open('rb', buffering=0)
        length = self.input.seek(0, 2)
        if length > MAX_FILE or length < self.sent:
            raise ValueError('NAS input cap/truncation')
        self.input.seek(self.sent)
        for _ in range(4):
            data = self.input.read(CHUNK)
            if not data:
                break
            if self.controls is not None and self.controls & 2:
                raise ValueError('NAS input after stop')
            self.channel.sendall(frame(1, struct.pack('<q', self.sent) + data))
            self.sent += len(data)
            self.sent_hash.update(data)
        controls = (1 if (self.path / 'pause').exists() else 0) | (2 if (self.path / 'stop').exists() else 0)
        # Stop is ordered after all queued input; never reset a stop transaction.
        if self.controls is not None and self.controls & 2 and not controls & 2:
            raise ValueError('NAS stop revoked')
        if controls != self.controls and (not controls & 2 or self.input.tell() == self.input.seek(0, 2)):
            self.channel.sendall(frame(2, bytes([controls])))
            self.controls = controls

    def close(self):
        errors = []
        for stream in (self.input, self.output, self.channel):
            if stream:
                try:
                    stream.close()
                except Exception as error:
                    errors.append(error)
        if errors:
            raise RuntimeError('NAS close failed') from errors[0]
