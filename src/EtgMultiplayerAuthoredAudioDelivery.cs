using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace EtgMultiplayer
{
    internal static class AuthoredAudioDeliveryWire
    {
        internal const int SackSize = 40;
        private const byte OpenSack = 1; // Open byte 9, bit 0; all other reserved bits stay zero.
        internal const byte Message = 0xBF, AckMessage = 0xC0;
        internal const byte Open = 0, Event = 1, Ack = 2, Position = 3, End = 4, Switch = 5;
        internal const int HeaderSize = 32, EventHeaderSize = 80, StringLimit = 256;
        private static readonly Encoding Text = new UnicodeEncoding(false, false, true);

        internal struct Frame
        {
            internal byte Kind, Site, OwnerSlot;
            internal bool SackOffered, Cumulative;
            internal ulong Sack;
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
                || (f.Kind == Open && f.Sequence != 0) || (f.SackOffered && f.Kind != Open)
                || (IsDelivery(f.Kind) && (f.Sequence == 0 || !ValidEvent(f)))) return null;
            if (f.Cumulative && (f.Kind != Ack || !ValidMask(f.Sequence, f.Sack))) return null;
            byte[] packet = new byte[IsDelivery(f.Kind) ? EventHeaderSize + (f.Guid.Length + f.Name.Length) * 2
                : f.Cumulative ? SackSize : HeaderSize];
            WriteUInt32(packet, 0, WireProtocol.Magic);
            packet[4] = f.Kind == Ack ? AckMessage : Message;
            packet[7] = revision;
            packet[8] = f.Kind;
            if (f.SackOffered) packet[9] = OpenSack;
            WriteUInt64(packet, 16, f.Stream);
            WriteUInt64(packet, 24, f.Sequence);
            if (f.Cumulative) WriteUInt64(packet, HeaderSize, f.Sack);
            if (!IsDelivery(f.Kind)) return packet;
            WriteUInt64(packet, 32, f.CaptureSequence);
            WriteUInt64(packet, 40, f.OwnerLease);
            WriteUInt64(packet, 48, f.EmitterLease);
            packet[56] = (byte)f.OwnerId;
            packet[57] = (byte)(f.OwnerId >> 8);
            packet[58] = f.Site;
            // Site 5/6 carry the source machine's local slot here; Site 1..4 must leave it zero.
            packet[59] = f.OwnerSlot;
            WriteUInt32(packet, 60, f.CreatedMs);
            WriteUInt32(packet, 64, (uint)(f.Guid.Length | (f.Name.Length << 16)));
            WriteSingle(packet, 68, f.X);
            WriteSingle(packet, 72, f.Y);
            WriteSingle(packet, 76, f.Z);
            Text.GetBytes(f.Guid, 0, f.Guid.Length, packet, EventHeaderSize);
            Text.GetBytes(f.Name, 0, f.Name.Length, packet, EventHeaderSize + f.Guid.Length * 2);
            return packet;
        }
        private static void WriteUInt32(byte[] packet, int offset, uint value)
        {
            packet[offset] = (byte)value;
            packet[offset + 1] = (byte)(value >> 8);
            packet[offset + 2] = (byte)(value >> 16);
            packet[offset + 3] = (byte)(value >> 24);
        }
        private static void WriteUInt64(byte[] packet, int offset, ulong value)
        {
            WriteUInt32(packet, offset, (uint)value);
            WriteUInt32(packet, offset + 4, (uint)(value >> 32));
        }
        // Match BitConverter's native byte order. Encode owns the entire 80-byte event header.
        [StructLayout(LayoutKind.Explicit)]
        private struct FloatBytes
        {
            [FieldOffset(0)] public float Value;
            [FieldOffset(0)] public byte B0;
            [FieldOffset(1)] public byte B1;
            [FieldOffset(2)] public byte B2;
            [FieldOffset(3)] public byte B3;
        }
        private static void WriteSingle(byte[] packet, int offset, float value)
        {
            FloatBytes bytes = new FloatBytes { Value = value };
            packet[offset] = bytes.B0;
            packet[offset + 1] = bytes.B1;
            packet[offset + 2] = bytes.B2;
            packet[offset + 3] = bytes.B3;
        }

        internal static bool TryRead(byte[] packet, byte revision, out Frame f)
        {
            return TryRead(packet, revision, false, out f);
        }
        internal static bool TryRead(byte[] packet, byte revision, bool cumulative, out Frame f)
        {
            return TryRead(packet, 0, packet == null ? 0 : packet.Length, revision, true, cumulative, out f);
        }
        internal static bool TryInspect(byte[] packet, byte revision, out Frame f)
        {
            return TryRead(packet, 0, packet == null ? 0 : packet.Length, revision, false, false, out f);
        }

        private static bool ValidMask(ulong watermark, ulong mask)
        {
            ulong remaining = ulong.MaxValue - 1 - watermark;
            return remaining >= 64 || (mask >> (int)remaining) == 0;
        }
        private static bool TryRead(byte[] packet, int offset, int length, byte revision, bool materialize, bool cumulative, out Frame f)
        {
            f = default(Frame);
            if (packet == null || offset < 0 || length < HeaderSize || length > WireProtocol.MaxInnerPayload
                || offset > packet.Length - length
                || BitConverter.ToUInt32(packet, offset) != WireProtocol.Magic || packet[offset + 7] != revision
                || packet[offset + 5] != 0 || packet[offset + 6] != 0) return false;
            f.Kind = packet[offset + 8];
            f.SackOffered = f.Kind == Open && packet[offset + 9] == OpenSack;
            if (!f.SackOffered && packet[offset + 9] != 0) return false;
            for (int index = 10; index < 16; index++) if (packet[offset + index] != 0) return false;
            f.Stream = BitConverter.ToUInt64(packet, offset + 16);
            f.Sequence = BitConverter.ToUInt64(packet, offset + 24);
            if (f.Stream == 0 || f.Sequence == ulong.MaxValue || f.Kind > Switch
                || packet[offset + 4] != (f.Kind == Ack ? AckMessage : Message)) return false;
            if (f.Kind == Ack && cumulative && length == SackSize)
            {
                f.Cumulative = true;
                f.Sack = BitConverter.ToUInt64(packet, offset + HeaderSize);
                return ValidMask(f.Sequence, f.Sack);
            }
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
        {
            // Envelope validation is structural. Only the stream sender can authorize a 40 B ACK.
            Frame ignored;
            return TryRead(packet, offset, length, revision, false, true, out ignored);
        }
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
            internal bool Attempted, Sent, AckDuringSend;
            internal float LastAttempt;
        }
        private readonly SortedDictionary<ulong, Pending> pending = new SortedDictionary<ulong, Pending>();
        private readonly Pending open;
        private readonly bool sackEnabled;
        private Pending sending;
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
                // Live emitters poll every tick. Avoid the tree enumerator's stack on an empty outbox.
                if (pending.Count == 0) return true;
                // Keep every possible retry inside the receiver's retired identity window.
                foreach (ulong first in pending.Keys) return nextSequence - first < (ulong)Capacity;
                return true;
            }
        }
        internal ulong NextSequence { get { return nextSequence; } }

        internal AuthoredAudioDeliverySender(ulong stream, byte revision, bool sackEnabled = false)
        {
            if (stream == 0) throw new ArgumentOutOfRangeException("stream");
            Stream = stream; Revision = revision;
            this.sackEnabled = sackEnabled;
            open = new Pending { Packet = AuthoredAudioDeliveryWire.Encode(new AuthoredAudioDeliveryWire.Frame {
                Kind = AuthoredAudioDeliveryWire.Open, Stream = stream, SackOffered = sackEnabled }, revision) };
        }
        internal bool Enqueue(byte[] packet)
        {
            return EnqueueOwned(packet == null ? null : (byte[])packet.Clone());
        }
        internal bool EnqueueOwned(byte[] packet)
        {
            AuthoredAudioDeliveryWire.Frame f;
            if (!CanEnqueue || !AuthoredAudioDeliveryWire.TryInspect(packet, Revision, out f)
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
            if (sending != null || !AuthoredAudioDeliveryWire.Finite(now)) return false;
            if (!opened)
            {
                if (!Due(open, now)) return false;
                packet = open.Packet;
                return true;
            }
            if (pending.Count == 0) return false;
            foreach (KeyValuePair<ulong, Pending> pair in pending)
                if (Due(pair.Value, now))
                {
                    sequence = pair.Key; packet = pair.Value.Packet; return true;
                }
            return false;
        }
        internal bool TryBeginSend(float now, out ulong sequence, out byte[] packet)
        {
            if (!TryBorrowSend(now, out sequence, out packet)) return false;
            sending = sequence == 0 ? open : pending[sequence];
            return true;
        }
        private static bool Due(Pending p, float now)
        { return !p.Attempted || now < p.LastAttempt || now - p.LastAttempt >= RetrySeconds; }
        internal void Sent(ulong sequence, float now, bool acceptedByTransport)
        {
            Pending p;
            if (sequence == 0) { if (opened) return; p = open; }
            else if (!pending.TryGetValue(sequence, out p)) return;
            if (object.ReferenceEquals(sending, p)) sending = null;
            p.Attempted = true; p.LastAttempt = now;
            p.Sent |= acceptedByTransport;
            if (p.AckDuringSend)
            {
                p.AckDuringSend = false;
                if (p.Sent) Acknowledge(Stream, sequence);
            }
        }
        // Snapshot keys before retirement; preserve the existing in-flight send guard.
        private readonly ulong[] acknowledged = new ulong[Capacity];
        internal bool ReceiveAck(byte[] packet)
        {
            AuthoredAudioDeliveryWire.Frame f;
            if (!AuthoredAudioDeliveryWire.TryRead(packet, Revision, sackEnabled, out f)
                || f.Kind != AuthoredAudioDeliveryWire.Ack || f.Stream != Stream) return false;
            if (!f.Cumulative) return Acknowledge(f.Stream, f.Sequence);
            if (!opened) return f.Sequence == 0 && f.Sack == 0 && Acknowledge(Stream, 0);
            if (f.Sequence >= nextSequence) return false;
            ulong available = nextSequence - 1 - f.Sequence;
            if (available < 64 && (f.Sack >> (int)available) != 0) return false;
            int count = 0;
            foreach (KeyValuePair<ulong, Pending> pair in pending)
            {
                if (pair.Key > f.Sequence)
                {
                    ulong bit = pair.Key - f.Sequence - 1;
                    if (bit >= 64 || (f.Sack & (1UL << (int)bit)) == 0) continue;
                }
                if (!pair.Value.Sent && !object.ReferenceEquals(pair.Value, sending)) return false;
                acknowledged[count++] = pair.Key;
            }
            for (int i = 0; i < count; i++) Acknowledge(Stream, acknowledged[i]);
            return true;
        }
        internal bool Acknowledge(ulong stream, ulong sequence)
        {
            if (stream != Stream) return false;
            Pending p;
            if (sequence == 0) p = open;
            else if (!opened || !pending.TryGetValue(sequence, out p)) return false;
            if (object.ReferenceEquals(sending, p)) { p.AckDuringSend = true; return true; }
            if (!p.Sent) return false;
            if (sequence == 0) opened = true;
            else pending.Remove(sequence);
            return true;
        }
    }

    internal sealed class AuthoredAudioDeliveryInbox
    {
        internal const int Capacity = 1024;
        private readonly SortedDictionary<ulong, byte[]> packets = new SortedDictionary<ulong, byte[]>();
        private readonly SortedDictionary<ulong, byte[]> retired = new SortedDictionary<ulong, byte[]>();
        private readonly Dictionary<ulong, bool> ackedThisFrame = new Dictionary<ulong, bool>();
        private int ackFrame;
        private ulong stream, nextSequence = 1;
        private ulong sack;
        private bool peerSackOffered, cumulative, ackPending, hasAttempt;
        private int lastAttemptFrame;

        internal bool TryTakeAck(int frame, byte revision, out byte[] ack)
        {
            ack = null;
            if (!cumulative || !ackPending || (hasAttempt && lastAttemptFrame == frame)) return false;
            ack = AuthoredAudioDeliveryWire.Encode(new AuthoredAudioDeliveryWire.Frame {
                Kind = AuthoredAudioDeliveryWire.Ack, Stream = stream, Sequence = nextSequence - 1,
                Cumulative = true, Sack = sack }, revision);
            if (ack == null) return false;
            hasAttempt = true; lastAttemptFrame = frame; ackPending = false;
            return true;
        }
        internal void RetryAck(ulong expectedStream)
        {
            if (stream == expectedStream && cumulative) ackPending = true;
        }
        public int Count { get { return packets.Count; } }
        public int RetiredCount { get { return retired.Count; } }
        internal ulong Stream { get { return stream; } }
        public bool NeedsBaseline { get; private set; }
        internal bool Receive(byte[] packet, byte revision, out byte[] ack)
        {
            ack = null;
            ulong sequence;
            if (!ReceiveSequence(packet, revision, out sequence)) return false;
            ack = BuildAck(sequence, revision);
            return true;
        }
        internal bool TryTakeSingleAck(int frame, ulong sequence, byte revision, out byte[] ack)
        {
            ack = null;
            if (cumulative || stream == 0 || !TryMarkAck(frame, sequence)) return false;
            ack = BuildAck(sequence, revision);
            return ack != null;
        }
        internal byte[] BuildAck(ulong sequence, byte revision)
        {
            if (cumulative) return null;
            return AuthoredAudioDeliveryWire.Encode(new AuthoredAudioDeliveryWire.Frame {
                Kind = AuthoredAudioDeliveryWire.Ack, Stream = stream, Sequence = sequence }, revision);
        }
        internal bool TryMarkAck(int frame, ulong sequence)
        {
            if (ackFrame != frame) { ackedThisFrame.Clear(); ackFrame = frame; }
            if (ackedThisFrame.ContainsKey(sequence)) return false;
            ackedThisFrame.Add(sequence, true);
            return true;
        }
        internal void UnmarkAck(ulong expectedStream, int frame, ulong sequence)
        {
            if (expectedStream == stream && ackFrame == frame) ackedThisFrame.Remove(sequence);
        }
        internal bool ReceiveSequence(byte[] packet, byte revision, out ulong sequence)
        {
            return ReceiveCore(packet, revision, false, false, out sequence);
        }
        // Exclusive arrays only: a new packet stays immutable through the retired duplicate window.
        internal bool ReceiveOwnedSequence(byte[] packet, byte revision, out ulong sequence)
        {
            return ReceiveCore(packet, revision, true, false, out sequence);
        }
        internal bool ReceiveNegotiated(byte[] packet, byte revision, bool enabled, out ulong sequence)
        {
            return ReceiveCore(packet, revision, true, enabled, out sequence);
        }
        private bool ReceiveCore(byte[] packet, byte revision, bool owned, bool enabled, out ulong sequence)
        {
            sequence = 0;
            AuthoredAudioDeliveryWire.Frame f;
            if (!AuthoredAudioDeliveryWire.TryInspect(packet, revision, out f) || f.Kind == AuthoredAudioDeliveryWire.Ack) return false;
            if (f.Kind == AuthoredAudioDeliveryWire.Open)
            {
                // Retransmissions must repeat the original offer and cannot renegotiate in place.
                if (f.Stream < stream || (f.Stream == stream && f.SackOffered != peerSackOffered)) return false;
                if (f.Stream != stream)
                {
                    packets.Clear(); retired.Clear(); ackedThisFrame.Clear(); stream = f.Stream; nextSequence = 1;
                    peerSackOffered = f.SackOffered;
                    cumulative = enabled && peerSackOffered;
                    sack = 0; ackPending = false;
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
                    // Share storage with the playback queue, reserving one slot for
                    // the missing head so a full reorder window cannot deadlock.
                    if (f.Sequence < nextSequence || packets.Count >= Capacity) return false;
                    ulong distance = f.Sequence - nextSequence;
                    if (distance != 0 && (!cumulative || distance >= 64 || packets.Count >= Capacity - 1)) return false;
                    packets.Add(f.Sequence, owned ? packet : (byte[])packet.Clone());
                    sack |= 1UL << (int)distance;
                    while ((sack & 1UL) != 0) { sack >>= 1; nextSequence++; }
                }
            }
            sequence = f.Sequence;
            if (cumulative) ackPending = true;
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
            foreach (KeyValuePair<ulong, byte[]> pair in packets)
            {
                if (pair.Key >= nextSequence) return false;
                packet = pair.Value; return true;
            }
            return false;
        }
        internal bool Retire(ulong expectedStream, ulong sequence)
        {
            if (expectedStream != stream) return false;
            ulong first = 0;
            foreach (ulong key in packets.Keys) { first = key; break; }
            if (first == 0 || first != sequence || first >= nextSequence) return false;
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
            packets.Clear(); retired.Clear(); ackedThisFrame.Clear(); stream = 0; nextSequence = 1; NeedsBaseline = true;
            sack = 0; peerSackOffered = cumulative = ackPending = hasAttempt = false;
        }
    }
}
