using System;
using System.Collections.Generic;
using System.Text;

// Frozen pre-R4 goop semantics, reproduced verbatim so every R4 case can show
// the old behaviour failing on the same bytes the new contract accepts.  This
// file is a *reference*, never used by the product: it exists so the batch can
// prove a real counterexample instead of asserting that the old code was wrong.
public static class R4LegacyGoopReference
{
    public const byte Revision = 19;           // pre-R4 protocol revision
    public const uint Magic = 0x4D475445u;     // "ETGM" LE, same inner magic
    public const int HeaderSize = 12;          // magic/type/rev, seq u32, keyLen u16
    public const int OpSize = 21;              // op u8 + 5 x f32
    public const int KeyMax = 48;
    public const byte MsgOps = 0x48;
    public const byte MsgRequest = 0x49;

    // The pre-R4 IsCompletePacket, including the generic "data.Length < 8" floor
    // that ran before the type switch and the self-contradictory Ops contract.
    public static bool AcceptsDatagram(byte[] data)
    {
        if (data == null || data.Length < 8) return false;
        if (BitConverter.ToUInt32(data, 0) != Magic) return false;
        switch (data[4])
        {
            case MsgOps: return AcceptsOps(data);
            case MsgRequest: return data.Length == 6 && data[5] == Revision;
        }
        return false;
    }

    public static bool AcceptsOps(byte[] data)
    {
        if (data == null || data.Length < HeaderSize + 1) return false;
        if (data[5] != Revision || data[11] != 0) return false;
        int keyLen = BitConverter.ToUInt16(data, 10);
        return keyLen > 0 && keyLen <= KeyMax
            && data.Length == HeaderSize + keyLen + 1
            && data[HeaderSize + keyLen] > 0
            && data.Length == HeaderSize + keyLen + 1 + data[HeaderSize + keyLen] * OpSize;
    }

    // The pre-R4 builder: one datagram carried ONE key, taken from the first op
    // of the slice, so a frame that mixed definitions was mislabelled.
    public static byte[] BuildOpsDatagram(string key, int opCount, uint sequence)
    {
        byte[] name = Encoding.UTF8.GetBytes(key);
        if (name.Length > KeyMax) Array.Resize(ref name, KeyMax);
        byte[] packet = new byte[HeaderSize + name.Length + 1 + opCount * OpSize];
        Array.Copy(BitConverter.GetBytes(Magic), 0, packet, 0, 4);
        packet[4] = MsgOps;
        packet[5] = Revision;
        Array.Copy(BitConverter.GetBytes(sequence), 0, packet, 6, 4);
        Array.Copy(BitConverter.GetBytes((ushort)name.Length), 0, packet, 10, 2);
        Array.Copy(name, 0, packet, HeaderSize, name.Length);
        packet[HeaderSize + name.Length] = (byte)opCount;
        for (int i = 0; i < opCount; i++)
        {
            int at = HeaderSize + name.Length + 1 + i * OpSize;
            packet[at] = 0; // op kind circle
            Array.Copy(BitConverter.GetBytes(1f), 0, packet, at + 1, 4);
            Array.Copy(BitConverter.GetBytes(2f), 0, packet, at + 5, 4);
            Array.Copy(BitConverter.GetBytes(3f), 0, packet, at + 9, 4);
        }
        return packet;
    }

    public static string DatagramKey(byte[] data)
    {
        if (data == null || data.Length < HeaderSize + 1) return null;
        int keyLen = BitConverter.ToUInt16(data, 10);
        if (keyLen <= 0 || HeaderSize + keyLen > data.Length) return null;
        return Encoding.UTF8.GetString(data, HeaderSize, keyLen);
    }

    // The pre-R4 journal never assigned op.sequence, so a replay re-sent every
    // still-valid op under fresh sequence numbers and the client's
    // sequence-only watermark accepted all of them, refreshing lifespans.
    public static bool LegacyReplayIsApplied(uint clientWatermark, uint replaySequence)
    {
        return replaySequence > clientWatermark;
    }

    // The pre-R4 definition identity was the raw asset name; a truncated name
    // (or two same-named assets) aliased into one identity.
    public static string LegacyDefinitionKey(string name)
    {
        return name == null ? "" : (name.Length <= KeyMax ? name : name.Substring(0, KeyMax));
    }

    public static bool LegacyKeyAliases(string firstName, string secondName)
    {
        return LegacyDefinitionKey(firstName) == LegacyDefinitionKey(secondName);
    }

    // The pre-R4 capture set was five primitives; ignite/freeze/electrify were
    // never recorded, which is why client cells stayed un-ignited in the first
    // live goop run (20260914-0259xx).
    public const int LegacyPrimitiveCount = 5;

    public static bool LegacyRecordsTransformations()
    {
        return false;
    }

    public static byte[] BuildRequestDatagram()
    {
        byte[] request = new byte[6];
        Array.Copy(BitConverter.GetBytes(Magic), 0, request, 0, 4);
        request[4] = MsgRequest;
        request[5] = Revision;
        return request;
    }

    public static byte[] BuildOpsDatagramWithCount(string key, byte declaredCount)
    {
        byte[] packet = BuildOpsDatagram(key, Math.Max(1, (int)declaredCount), 1u);
        packet[HeaderSize + Encoding.UTF8.GetByteCount(key)] = declaredCount;
        return packet;
    }
}
