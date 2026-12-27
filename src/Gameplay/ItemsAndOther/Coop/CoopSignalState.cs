using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace EtgMultiplayer
{
    internal enum CoopSignalKind : byte { Ping, Phrase, Chat }

    internal struct CoopSignal
    {
        internal byte Slot, PhraseId;
        internal CoopSignalKind Kind;
        internal uint Sequence;
        internal float X, Y;
        internal string Text;
    }

    // The floor envelope supplies session, generation and author binding. Pings carry a world
    // point, phrases carry a fixed vocabulary index, and chat carries bounded UTF-8 text.
    internal static class CoopSignalWire
    {
        internal const byte Message = 0x37;
        internal const int PhraseCount = 6;
        internal const int MaxChatChars = 80;
        internal const int MaxChatBytes = 160;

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

        internal static string SanitizeChatText(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            StringBuilder sb = new StringBuilder(Math.Min(raw.Length, MaxChatChars));
            int bytes = 0;
            bool lastSpace = false;
            for (int i = 0; i < raw.Length && sb.Length < MaxChatChars; i++)
            {
                char c = raw[i];
                if (char.IsControl(c)) continue;
                if (char.IsWhiteSpace(c))
                {
                    if (sb.Length == 0 || lastSpace) continue;
                    if (bytes + 1 > MaxChatBytes) break;
                    sb.Append(' ');
                    bytes += 1;
                    lastSpace = true;
                    continue;
                }
                if (char.IsHighSurrogate(c))
                {
                    if (i + 1 >= raw.Length || !char.IsLowSurrogate(raw[i + 1])) continue;
                    if (sb.Length + 2 > MaxChatChars || bytes + 4 > MaxChatBytes) break;
                    sb.Append(c);
                    sb.Append(raw[++i]);
                    bytes += 4;
                    lastSpace = false;
                    continue;
                }
                if (char.IsLowSurrogate(c)) continue;
                int charBytes = c <= 0x7F ? 1 : (c <= 0x7FF ? 2 : 3);
                if (bytes + charBytes > MaxChatBytes) break;
                sb.Append(c);
                bytes += charBytes;
                lastSpace = false;
            }
            while (sb.Length > 0 && sb[sb.Length - 1] == ' ') sb.Length--;
            return sb.ToString();
        }

        internal static byte[] Build(CoopSignal signal)
        {
            if (signal.Kind == CoopSignalKind.Chat)
            {
                string clean = SanitizeChatText(signal.Text);
                byte[] utf8 = Encoding.UTF8.GetBytes(clean);
                int len = utf8.Length > MaxChatBytes ? MaxChatBytes : utf8.Length;
                byte[] chatPacket = new byte[13 + len];
                new CoopSignalBytes { U = WireProtocol.Magic }.Write4(chatPacket, 0);
                chatPacket[4] = Message;
                chatPacket[5] = signal.Slot;
                chatPacket[6] = (byte)CoopSignalKind.Chat;
                chatPacket[7] = WireProtocol.Revision;
                new CoopSignalBytes { U = signal.Sequence }.Write4(chatPacket, 8);
                chatPacket[12] = (byte)len;
                if (len > 0) Buffer.BlockCopy(utf8, 0, chatPacket, 13, len);
                return chatPacket;
            }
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
                case CoopSignalKind.Chat:
                    if (packetLength < 14) return false;
                    int textLen = packet[start + 12];
                    return textLen >= 1 && textLen <= MaxChatBytes && packetLength == 13 + textLen;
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
            else if (signal.Kind == CoopSignalKind.Chat)
            {
                int textLen = packet[12];
                signal.Text = SanitizeChatText(Encoding.UTF8.GetString(packet, 13, textLen));
            }
            else signal.PhraseId = packet[12];
            return signal;
        }
    }

    internal sealed class CoopSignalState
    {
        private const float PingSeconds = 6f, PhraseSeconds = 4f, PhraseCooldown = 1.5f;
        internal const float ChatBubbleSeconds = 5.5f;
        private const float ChatCooldown = 0.5f;
        private const int MaxChatHistory = 32;

        internal struct ChatMessage
        {
            internal byte Slot;
            internal uint Sequence;
            internal string Text;
            internal float ReceivedAt;
        }

        private struct Entry { internal CoopSignal Signal; internal int Floor; internal float Since; }
        private readonly Entry[] pings = new Entry[4], phrases = new Entry[4], chats = new Entry[4];
        private readonly List<ChatMessage> chatHistory = new List<ChatMessage>(MaxChatHistory);
        private uint sequence;

        internal uint NextSequence() { return ++sequence; }
        internal int ChatHistoryCount { get { return chatHistory.Count; } }
        internal ChatMessage GetChatMessage(int index) { return chatHistory[index]; }

        // Independently keep the latest point, phrase and chat bubble. A duplicate must not restart
        // its lifetime. Only the author and the host enforce cooldown, not receivers:
        // two admitted messages may arrive back-to-back after a transport delay.
        internal bool Store(CoopSignal signal, int floor, float now, bool limitPhrases)
        {
            if (signal.Kind == CoopSignalKind.Chat)
            {
                if (string.IsNullOrEmpty(signal.Text)) return false;
                Entry prevChat = chats[signal.Slot];
                if (prevChat.Signal.Sequence != 0
                    && (unchecked((int)(signal.Sequence - prevChat.Signal.Sequence)) <= 0
                        || (limitPhrases && now - prevChat.Since < ChatCooldown))) return false;
                chats[signal.Slot] = new Entry { Signal = signal, Since = now, Floor = floor };
                if (chatHistory.Count >= MaxChatHistory) chatHistory.RemoveAt(0);
                chatHistory.Add(new ChatMessage
                {
                    Slot = signal.Slot,
                    Sequence = signal.Sequence,
                    Text = signal.Text,
                    ReceivedAt = now
                });
                return true;
            }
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

        internal bool TryGetChatBubble(int slot, float now, out string text, out float age)
        {
            Entry entry = chats[slot];
            age = now - entry.Since;
            text = entry.Signal.Text;
            return entry.Signal.Sequence != 0 && !string.IsNullOrEmpty(text) && age >= 0f && age < ChatBubbleSeconds;
        }

        internal void Remove(int slot) { pings[slot] = phrases[slot] = chats[slot] = default(Entry); }
        internal void ClearFloor()
        {
            Array.Clear(pings, 0, pings.Length);
            Array.Clear(phrases, 0, phrases.Length);
            Array.Clear(chats, 0, chats.Length);
        }
        internal void Clear()
        {
            ClearFloor();
            chatHistory.Clear();
        }
    }
}
