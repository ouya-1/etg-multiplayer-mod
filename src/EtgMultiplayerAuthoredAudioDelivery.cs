using System;
using System.Collections.Generic;
using System.Text;

namespace EtgMultiplayer
{
    internal static class AuthoredAudioDeliveryWire
    {
        internal const byte Message = 0xBF, AckMessage = 0xC0;
        internal const byte Open = 0, Event = 1, Ack = 2, Position = 3, End = 4, Switch = 5;
        internal const int HeaderSize = 32, EventHeaderSize = 80, StringLimit = 256;
        private static readonly Encoding Text = new UnicodeEncoding(false, false, true);

        internal struct Frame
        {
            internal byte Kind, Site, OwnerSlot;
            internal ulong Stream, Sequence, CaptureSequence, OwnerLease, EmitterLease;
            internal ushort OwnerId;
            internal uint CreatedMs;
            internal float X, Y, Z;
            internal string Guid, Name;
        }

        internal static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        internal static bool IsDelivery(byte kind) { return kind == Event || kind == Position || kind == End || kind == Switch; }
        private static bool ValidText(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > StringLimit || value.IndexOf('\0') >= 0) return false;
            try { return Text.GetByteCount(value) == value.Length * 2; }
            catch (EncoderFallbackException) { return false; }
        }
        // Site 5/6 frames are owned by a gun tenure. Their Guid is the identity string
        // "s<slot>:g<gunId>:t<tenureToken>" and the same slot/gunId must be repeated in the
        // header bytes; a legacy enemy frame with only Site rewritten therefore stays invalid.
        private static char CodeUnit(string text, byte[] packet, int start, int index)
        {
            if (text != null) return text[index];
            int at = start + index * 2;
            return (char)(packet[at] | (packet[at + 1] << 8));
        }
        private static bool ReadDigits(string text, byte[] packet, int start, int length, ref int index,
            int limit, out ulong value)
        {
            value = 0;
            int first = index;
            for (; index < length; index++)
            {
                int digit = CodeUnit(text, packet, start, index) - '0';
                if (digit < 0 || digit > 9) break;
                if (index - first == limit) return false;
                value = value * 10 + (uint)digit;
            }
            return index != first;
        }
        private static bool ValidGunIdentity(Frame f, string text, byte[] packet, int start, int length)
        {
            if (length < 8 || CodeUnit(text, packet, start, 0) != 's') return false;
            int index = 1;
            ulong number;
            if (!ReadDigits(text, packet, start, length, ref index, 2, out number) || number != f.OwnerSlot
                || index + 2 > length || CodeUnit(text, packet, start, index) != ':'
                || CodeUnit(text, packet, start, index + 1) != 'g') return false;
            index += 2;
            if (!ReadDigits(text, packet, start, length, ref index, 5, out number) || number != f.OwnerId
                || index + 2 > length || CodeUnit(text, packet, start, index) != ':'
                || CodeUnit(text, packet, start, index + 1) != 't') return false;
            index += 2;
            return ReadDigits(text, packet, start, length, ref index, 19, out number) && index == length;
        }
        private static bool ValidWireText(byte[] packet, int start, int length)
        {
            for (int index = 0; index < length; index++)
            {
                char value = CodeUnit(null, packet, start, index);
                if (value == '\0' || char.IsLowSurrogate(value)) return false;
                if (char.IsHighSurrogate(value)
                    && (++index == length || !char.IsLowSurrogate(CodeUnit(null, packet, start, index)))) return false;
            }
            return true;
        }
        private static bool ValidEventFields(Frame f)
        {
            return f.CaptureSequence != 0 && f.OwnerLease != 0 && f.EmitterLease != 0
                && f.Site >= 1 && f.Site <= 6 && (f.Site <= 4 ? f.OwnerSlot == 0 : f.OwnerSlot <= 3)
                && Finite(f.X) && Finite(f.Y) && Finite(f.Z);
        }
        internal static bool ValidEvent(Frame f)
        {
            return ValidEventFields(f) && ValidText(f.Guid) && ValidText(f.Name)
                && (f.Site <= 4 || ValidGunIdentity(f, f.Guid, null, 0, f.Guid.Length));
        }
        internal static byte[] Encode(Frame f, byte revision)
        {
            if (f.Stream == 0 || f.Kind > Switch || f.Sequence == ulong.MaxValue
                || (f.Kind == Open && f.Sequence != 0)
                || (IsDelivery(f.Kind) && (f.Sequence == 0 || !ValidEvent(f)))) return null;
            byte[] packet = new byte[IsDelivery(f.Kind) ? EventHeaderSize + (f.Guid.Length + f.Name.Length) * 2 : HeaderSize];
            Put(packet, 0, BitConverter.GetBytes(WireProtocol.Magic));
            packet[4] = f.Kind == Ack ? AckMessage : Message;
            packet[7] = revision;
            packet[8] = f.Kind;
            Put(packet, 16, BitConverter.GetBytes(f.Stream));
            Put(packet, 24, BitConverter.GetBytes(f.Sequence));
            if (!IsDelivery(f.Kind)) return packet;
            Put(packet, 32, BitConverter.GetBytes(f.CaptureSequence));
            Put(packet, 40, BitConverter.GetBytes(f.OwnerLease));
            Put(packet, 48, BitConverter.GetBytes(f.EmitterLease));
            Put(packet, 56, BitConverter.GetBytes(f.OwnerId));
            packet[58] = f.Site;
            // Site 5/6 carry the source machine's local slot here; Site 1..4 must leave it zero.
            packet[59] = f.OwnerSlot;
            Put(packet, 60, BitConverter.GetBytes(f.CreatedMs));
            Put(packet, 64, BitConverter.GetBytes((ushort)f.Guid.Length));
            Put(packet, 66, BitConverter.GetBytes((ushort)f.Name.Length));
            Put(packet, 68, BitConverter.GetBytes(f.X));
            Put(packet, 72, BitConverter.GetBytes(f.Y));
            Put(packet, 76, BitConverter.GetBytes(f.Z));
            Put(packet, EventHeaderSize, Text.GetBytes(f.Guid));
            Put(packet, EventHeaderSize + f.Guid.Length * 2, Text.GetBytes(f.Name));
            return packet;
        }
        private static void Put(byte[] packet, int offset, byte[] value)
        { Buffer.BlockCopy(value, 0, packet, offset, value.Length); }

        internal static bool TryRead(byte[] packet, byte revision, out Frame f)
        {
            return TryRead(packet, 0, packet == null ? 0 : packet.Length, revision, true, out f);
        }

        private static bool TryRead(byte[] packet, int offset, int length, byte revision, bool materialize, out Frame f)
        {
            f = default(Frame);
            if (packet == null || offset < 0 || length < HeaderSize || length > WireProtocol.MaxInnerPayload
                || offset > packet.Length - length
                || BitConverter.ToUInt32(packet, offset) != WireProtocol.Magic || packet[offset + 7] != revision
                || packet[offset + 5] != 0 || packet[offset + 6] != 0) return false;
            for (int index = 9; index < 16; index++) if (packet[offset + index] != 0) return false;
            f.Kind = packet[offset + 8];
            f.Stream = BitConverter.ToUInt64(packet, offset + 16);
            f.Sequence = BitConverter.ToUInt64(packet, offset + 24);
            if (f.Stream == 0 || f.Sequence == ulong.MaxValue || f.Kind > Switch
                || packet[offset + 4] != (f.Kind == Ack ? AckMessage : Message)) return false;
            if (!IsDelivery(f.Kind))
                return length == HeaderSize && (f.Kind != Open || f.Sequence == 0);
            if (f.Sequence == 0 || length < EventHeaderSize) return false;
            int guidLength = BitConverter.ToUInt16(packet, offset + 64), nameLength = BitConverter.ToUInt16(packet, offset + 66);
            if (guidLength < 1 || nameLength < 1 || guidLength > StringLimit || nameLength > StringLimit
                || length != EventHeaderSize + (guidLength + nameLength) * 2) return false;
            f.CaptureSequence = BitConverter.ToUInt64(packet, offset + 32);
            f.OwnerLease = BitConverter.ToUInt64(packet, offset + 40);
            f.EmitterLease = BitConverter.ToUInt64(packet, offset + 48);
            f.OwnerId = BitConverter.ToUInt16(packet, offset + 56);
            f.Site = packet[offset + 58];
            f.OwnerSlot = packet[offset + 59];
            f.CreatedMs = BitConverter.ToUInt32(packet, offset + 60);
            f.X = BitConverter.ToSingle(packet, offset + 68);
            f.Y = BitConverter.ToSingle(packet, offset + 72);
            f.Z = BitConverter.ToSingle(packet, offset + 76);
            int guidStart = offset + EventHeaderSize, nameStart = guidStart + guidLength * 2;
            if (!ValidEventFields(f) || !ValidWireText(packet, nameStart, nameLength)
                || !(f.Site <= 4 ? ValidWireText(packet, guidStart, guidLength)
                    : ValidGunIdentity(f, null, packet, guidStart, guidLength))) return false;
            if (materialize)
            {
                f.Guid = Text.GetString(packet, guidStart, guidLength * 2);
                f.Name = Text.GetString(packet, nameStart, nameLength * 2);
            }
            return true;
        }
        internal static bool Validate(byte[] packet, byte revision)
        { return Validate(packet, 0, packet == null ? 0 : packet.Length, revision); }
        internal static bool Validate(byte[] packet, int offset, int length, byte revision)
        { Frame ignored; return TryRead(packet, offset, length, revision, false, out ignored); }
        internal static bool Equal(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }

    // ACKs certify bounded receiver storage, never Wwise execution.
    internal sealed class AuthoredAudioDeliverySender
    {
        internal const int Capacity = 64;
        internal const float RetrySeconds = 0.25f;
        private sealed class Pending
        {
            internal byte[] Packet;
            internal bool Attempted, Sent;
            internal float LastAttempt;
        }
        private readonly SortedDictionary<ulong, Pending> pending = new SortedDictionary<ulong, Pending>();
        private readonly Pending open;
        private ulong nextSequence = 1;
        private bool opened;
        internal readonly ulong Stream;
        internal readonly byte Revision;
        public int Count { get { return pending.Count; } }
        internal bool CanEnqueue
        {
            get
            {
                if (pending.Count >= Capacity || nextSequence == ulong.MaxValue) return false;
                // Keep every possible retry inside the receiver's retired identity window.
                foreach (ulong first in pending.Keys) return nextSequence - first < (ulong)Capacity;
                return true;
            }
        }
        internal ulong NextSequence { get { return nextSequence; } }

        internal AuthoredAudioDeliverySender(ulong stream, byte revision)
        {
            if (stream == 0) throw new ArgumentOutOfRangeException("stream");
            Stream = stream; Revision = revision;
            open = new Pending { Packet = AuthoredAudioDeliveryWire.Encode(new AuthoredAudioDeliveryWire.Frame {
                Kind = AuthoredAudioDeliveryWire.Open, Stream = stream }, revision) };
        }
        internal bool Enqueue(byte[] packet)
        {
            return EnqueueOwned(packet == null ? null : (byte[])packet.Clone());
        }
        internal bool EnqueueOwned(byte[] packet)
        {
            AuthoredAudioDeliveryWire.Frame f;
            if (!CanEnqueue || !AuthoredAudioDeliveryWire.TryRead(packet, Revision, out f)
                || !AuthoredAudioDeliveryWire.IsDelivery(f.Kind) || f.Stream != Stream || f.Sequence != nextSequence) return false;
            pending.Add(nextSequence++, new Pending { Packet = packet });
            return true;
        }
        internal bool TrySend(float now, out ulong sequence, out byte[] packet)
        {
            if (!TryBorrowSend(now, out sequence, out packet)) return false;
            packet = (byte[])packet.Clone();
            return true;
        }
        internal bool TryBorrowSend(float now, out ulong sequence, out byte[] packet)
        {
            sequence = 0; packet = null;
            if (!AuthoredAudioDeliveryWire.Finite(now)) return false;
            if (!opened)
            {
                if (!Due(open, now)) return false;
                packet = open.Packet;
                return true;
            }
            foreach (KeyValuePair<ulong, Pending> pair in pending)
                if (Due(pair.Value, now))
                {
                    sequence = pair.Key; packet = pair.Value.Packet; return true;
                }
            return false;
        }
        private static bool Due(Pending p, float now)
        { return !p.Attempted || now < p.LastAttempt || now - p.LastAttempt >= RetrySeconds; }
        internal void Sent(ulong sequence, float now, bool acceptedByTransport)
        {
            Pending p;
            if (sequence == 0) { if (opened) return; p = open; }
            else if (!pending.TryGetValue(sequence, out p)) return;
            p.Attempted = true; p.LastAttempt = now;
            p.Sent |= acceptedByTransport;
        }
        internal bool Acknowledge(ulong stream, ulong sequence)
        {
            if (stream != Stream) return false;
            if (sequence == 0)
            {
                if (!open.Sent) return false;
                opened = true; return true;
            }
            Pending p;
            if (!opened || !pending.TryGetValue(sequence, out p) || !p.Sent) return false;
            pending.Remove(sequence); return true;
        }
    }

    internal sealed class AuthoredAudioDeliveryInbox
    {
        internal const int Capacity = 1024;
        private readonly SortedDictionary<ulong, byte[]> packets = new SortedDictionary<ulong, byte[]>();
        private readonly SortedDictionary<ulong, byte[]> retired = new SortedDictionary<ulong, byte[]>();
        private ulong stream, nextSequence = 1;
        public int Count { get { return packets.Count; } }
        public int RetiredCount { get { return retired.Count; } }
        internal ulong Stream { get { return stream; } }
        public bool NeedsBaseline { get; private set; }
        internal bool Receive(byte[] packet, byte revision, out byte[] ack)
        {
            ack = null;
            AuthoredAudioDeliveryWire.Frame f;
            if (!AuthoredAudioDeliveryWire.TryRead(packet, revision, out f) || f.Kind == AuthoredAudioDeliveryWire.Ack) return false;
            if (f.Kind == AuthoredAudioDeliveryWire.Open)
            {
                if (f.Stream < stream) return false;
                if (f.Stream != stream)
                {
                    packets.Clear(); retired.Clear(); stream = f.Stream; nextSequence = 1;
                    NeedsBaseline = true;
                }
            }
            else
            {
                if (f.Stream != stream) return false;
                byte[] existing;
                if (packets.TryGetValue(f.Sequence, out existing) || retired.TryGetValue(f.Sequence, out existing))
                {
                    if (!AuthoredAudioDeliveryWire.Equal(existing, packet)) { NeedsBaseline = true; return false; }
                }
                else
                {
                    if (f.Sequence != nextSequence || packets.Count >= Capacity) return false;
                    packets.Add(f.Sequence, (byte[])packet.Clone()); nextSequence++;
                }
            }
            ack = AuthoredAudioDeliveryWire.Encode(new AuthoredAudioDeliveryWire.Frame {
                Kind = AuthoredAudioDeliveryWire.Ack, Stream = stream, Sequence = f.Sequence }, revision);
            return true;
        }
        internal bool TryPeek(out byte[] packet)
        {
            if (!TryBorrowHead(out packet)) return false;
            packet = (byte[])packet.Clone();
            return true;
        }
        internal bool TryBorrowHead(out byte[] packet)
        {
            packet = null;
            if (packets.Count == 0) return false;
            foreach (byte[] value in packets.Values) { packet = value; return true; }
            return false;
        }
        internal bool Retire(ulong expectedStream, ulong sequence)
        {
            if (expectedStream != stream) return false;
            ulong first = 0;
            foreach (ulong key in packets.Keys) { first = key; break; }
            if (first == 0 || first != sequence) return false;
            retired.Add(first, packets[first]);
            packets.Remove(first);
            if (retired.Count > AuthoredAudioDeliverySender.Capacity)
            {
                ulong oldest = 0;
                foreach (ulong key in retired.Keys) { oldest = key; break; }
                retired.Remove(oldest);
            }
            return true;
        }
        internal void Clear()
        {
            packets.Clear(); retired.Clear(); stream = 0; nextSequence = 1; NeedsBaseline = true;
        }
    }
}
