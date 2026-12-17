using System;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    internal enum CoopSignalKind : byte { Ping, Phrase }

    internal struct CoopSignal
    {
        internal byte Slot, PhraseId;
        internal CoopSignalKind Kind;
        internal uint Sequence;
        internal float X, Y;
    }

    // The floor envelope supplies session, generation and author binding. Only a world
    // point or a fixed vocabulary index travels here; display language is local.
    internal static class CoopSignalWire
    {
        internal const byte Message = 0x37;
        internal const int PhraseCount = 6;

        [StructLayout(LayoutKind.Explicit)]
        private struct CoopSignalBytes
        {
            [FieldOffset(0)] internal uint U;
            [FieldOffset(0)] internal float F;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            internal void Write4(byte[] packet, int offset)
            {
                packet[offset] = b0;
                packet[offset + 1] = b1;
                packet[offset + 2] = b2;
                packet[offset + 3] = b3;
            }
        }

        internal static byte[] Build(CoopSignal signal)
        {
            byte[] packet = new byte[signal.Kind == CoopSignalKind.Ping ? 20 : 13];
            new CoopSignalBytes { U = WireProtocol.Magic }.Write4(packet, 0);
            packet[4] = Message;
            packet[5] = signal.Slot;
            packet[6] = (byte)signal.Kind;
            packet[7] = WireProtocol.Revision;
            new CoopSignalBytes { U = signal.Sequence }.Write4(packet, 8);
            if (signal.Kind == CoopSignalKind.Ping)
            {
                new CoopSignalBytes { F = signal.X }.Write4(packet, 12);
                new CoopSignalBytes { F = signal.Y }.Write4(packet, 16);
            }
            else packet[12] = signal.PhraseId;
            return packet;
        }

        // IsCompletePacket already checked magic, type and the eight-byte common header.
        internal static bool ValidPayload(byte[] packet)
        {
            return ValidPayloadRange(packet, 0, packet == null ? 0 : packet.Length);
        }

        internal static bool ValidPayloadRange(byte[] packet, int start, int packetLength)
        {
            if (packet[start + 5] > 3 || packet[start + 7] != WireProtocol.Revision || packetLength < 13
                || BitConverter.ToUInt32(packet, start + 8) == 0) return false;
            switch ((CoopSignalKind)packet[start + 6])
            {
                case CoopSignalKind.Ping:
                    return packetLength == 20 && Finite(BitConverter.ToSingle(packet, start + 12))
                        && Finite(BitConverter.ToSingle(packet, start + 16));
                case CoopSignalKind.Phrase:
                    return packetLength == 13 && packet[start + 12] < PhraseCount;
                default: return false;
            }
        }

        internal static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }

        internal static CoopSignal ReadValidated(byte[] packet)
        {
            CoopSignal signal = new CoopSignal { Slot = packet[5], Kind = (CoopSignalKind)packet[6],
                Sequence = BitConverter.ToUInt32(packet, 8) };
            if (signal.Kind == CoopSignalKind.Ping)
            {
                signal.X = BitConverter.ToSingle(packet, 12);
                signal.Y = BitConverter.ToSingle(packet, 16);
            }
            else signal.PhraseId = packet[12];
            return signal;
        }
    }

    internal sealed class CoopSignalState
    {
        private const float PingSeconds = 6f, PhraseSeconds = 4f, PhraseCooldown = 1.5f;
        private struct Entry { internal CoopSignal Signal; internal int Floor; internal float Since; }
        private readonly Entry[] pings = new Entry[4], phrases = new Entry[4];
        private uint sequence;

        internal uint NextSequence() { return ++sequence; }

        // Independently keep the latest point and phrase. A duplicate must not restart
        // its lifetime. Only the author and the host enforce cooldown, not receivers:
        // two admitted phrases may arrive back-to-back after a transport delay.
        internal bool Store(CoopSignal signal, int floor, float now, bool limitPhrases)
        {
            bool phrase = signal.Kind == CoopSignalKind.Phrase;
            Entry[] entries = phrase ? phrases : pings;
            Entry previous = entries[signal.Slot];
            if (previous.Floor == floor && previous.Signal.Sequence != 0
                && (unchecked((int)(signal.Sequence - previous.Signal.Sequence)) <= 0
                    || (phrase && limitPhrases && now - previous.Since < PhraseCooldown))) return false;
            entries[signal.Slot] = new Entry { Signal = signal, Since = now, Floor = floor };
            return true;
        }

        internal bool TryGetPing(int slot, int floor, float now, out float x, out float y)
        {
            Entry entry = pings[slot];
            x = entry.Signal.X; y = entry.Signal.Y;
            return entry.Signal.Sequence != 0 && entry.Floor == floor && now - entry.Since < PingSeconds;
        }

        internal bool TryGetPhrase(int slot, int floor, float now, out byte id)
        {
            Entry entry = phrases[slot];
            id = entry.Signal.PhraseId;
            return entry.Signal.Sequence != 0 && entry.Floor == floor && now - entry.Since < PhraseSeconds;
        }

        internal void Remove(int slot) { pings[slot] = phrases[slot] = default(Entry); }
        internal void Clear() { Array.Clear(pings, 0, pings.Length); Array.Clear(phrases, 0, phrases.Length); }
    }
}
