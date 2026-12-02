using System;
using System.Collections.Generic;
using System.Reflection;

public static class HighWorldRangeTests
{
    private delegate bool Range(byte[] data, int offset, int length, byte opcode, out bool valid);
    private delegate bool ExistingRange(byte[] data, int offset, int length, out bool valid);
    private const BindingFlags PrivateStatic = BindingFlags.NonPublic | BindingFlags.Static;
    private static int checks;

    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new InvalidOperationException(message);
    }

    private static T Get<T>(Type type, string name, params Type[] arguments) where T : class
    {
        MethodInfo method = type.GetMethod(name, PrivateStatic, null, arguments, null);
        if (method == null) throw new MissingMethodException(type.FullName, name);
        return Delegate.CreateDelegate(typeof(T), method) as T;
    }

    private static byte[] Packet(byte opcode, int length, params int[] fields)
    {
        byte[] data = new byte[length];
        data[0] = 69; data[1] = 84; data[2] = 71; data[3] = 77;
        data[4] = opcode; data[7] = 255;
        for (int index = 0; index < fields.Length; index += 2) data[fields[index]] = (byte)fields[index + 1];
        return data;
    }

    private static byte[] Put(byte[] packet, int offset, byte[] bytes)
    {
        bytes.CopyTo(packet, offset);
        return packet;
    }

    private static IEnumerable<byte[]> Fixtures()
    {
        yield return Packet(0xA0, 32, 8, 1, 12, 1);
        yield return Packet(0xA1, 32, 12, 1, 24, 255, 26, 1);
        yield return Packet(0xAC, 48, 6, 1, 8, 1);
        yield return Packet(0xAD, 16, 8, 1, 15, 1);
        yield return Packet(0xAD, 88, 5, 1, 6, 1, 8, 1, 15, 1);
        yield return Packet(0xAD, 104, 5, 1, 6, 1, 8, 1, 15, 1, 90, 128, 91, 63);
        yield return Packet(0xAE, 57, 8, 1, 12, 1, 16, 1, 56, 17);
        yield return Put(Put(Packet(0xAF, 48, 8, 1), 32, BitConverter.GetBytes(1f)), 36, BitConverter.GetBytes(1f));
        yield return Packet(0xC3, 38, 6, 1);
        yield return Packet(0xC4, 40, 5, 1, 6, 255, 7, 0);
        uint childHash = 2166136261u;
        foreach (char letter in "vfx") childHash = unchecked((childHash ^ letter) * 16777619u);
        yield return Put(Packet(0xC6, 32, 6, 1, 24, 1), 10, BitConverter.GetBytes(childHash));
        yield return Packet(0xC7, 12);
        yield return Packet(0xC8, 194, 6, 255, 7, 1, 8, 1, 12, 1, 20, 1, 24, 1, 28, 1, 33, 1, 192, 'A', 193, 'B');
        yield return Packet(0xCA, 32, 8, 1);
        yield return Packet(0xCB, 24, 8, 1, 14, 1);
        byte[] distortion = Packet(0xCB, 40, 8, 1, 14, 1);
        foreach (int field in new[] { 16, 32, 36 }) Put(distortion, field, BitConverter.GetBytes(1f));
        yield return distortion;
        yield return Packet(0xCC, 56, 8, 1, 12, 1, 16, 1);
        yield return Packet(0xCD, 24, 8, 1, 14, 3, 15, 1);
        yield return Packet(0xCE, 20, 6, 1, 10, 1, 16, 1);
        yield return Packet(0xCF, 90, 8, 1);
        yield return Packet(0xCF, 90, 5, 1, 8, 1, 24, 3, 26, 0xE6, 27, 0x88, 28, 0x98);
        yield return Packet(0xD0, 24, 5, 1, 10, 1);
        yield return Packet(0xD1, 48, 5, 1, 8, 1, 14, 3);
        yield return Packet(0xD2, 52, 5, 1, 6, 255, 7, 0, 12, 1, 36, 1);
        yield return Put(Packet(0xD2, 52, 5, 1, 6, 255, 7, 0, 11, 1, 12, 1, 16, 1, 36, 1), 40, BitConverter.GetBytes(12f));
        yield return Packet(0xD3, 40, 5, 1, 6, 255, 7, 0, 36, 1);
        yield return Packet(0xD4, 16, 5, 1, 6, 255, 7, 0, 10, 1, 13, 1);
        yield return Put(Packet(0xD5, 24, 8, 1), 16, BitConverter.GetBytes(2166136261u));
        yield return Packet(0xD6, 32, 8, 1, 14, 16);
        yield return Packet(0xD7, 36, 5, 1, 8, 1);
        yield return Packet(0xD8, 56, 5, 1, 8, 1, 12, 1, 16, 1, 32, 'a');
        yield return Packet(0xDA, 24, 5, 1, 8, 1, 12, 1);
        yield return Packet(0xDB, 16, 8, 180, 9, 1, 12, 1);
        yield return Packet(0xDC, 48, 6, 1, 8, 1);
        yield return Packet(0xDD, 108);
        yield return Packet(0xDD, 112, 37, 1);
        yield return Put(Packet(0xDE, 82, 5, 1, 10, 1, 12, 1, 16, 1, 20, 1), 52, BitConverter.GetBytes(1f));
        yield return Packet(0xDF, 20);
    }

    private static int Compare(byte[] payload, Func<byte[], bool> old, Func<byte[], bool> candidateBytes, Range range, bool positive)
    {
        byte opcode = payload[4];
        bool expected = old(payload);
        string label = "0x" + opcode.ToString("X2") + " length=" + payload.Length;
        if (positive) Check(expected, label + " positive fixture rejected by snapshot");
        Check(candidateBytes(payload) == expected, label + " whole-byte validation mismatch");
        foreach (int offset in new[] { 0, 1, 36 })
        {
            byte[] storage = new byte[offset + payload.Length + 13];
            for (int index = 0; index < storage.Length; index++) storage[index] = 255;
            Buffer.BlockCopy(payload, 0, storage, offset, payload.Length);
            bool actual;
            Check(range(storage, offset, payload.Length, opcode, out actual) && actual == expected,
                label + " slice mismatch at offset " + offset);
            for (int index = 0; index < storage.Length; index++)
            {
                byte previous = index >= offset && index < offset + payload.Length ? payload[index - offset] : (byte)255;
                if (storage[index] != previous) throw new InvalidOperationException(label + " mutated backing bytes");
            }
        }
        return expected ? 1 : 0;
    }

    public static string Run(Assembly snapshot, Assembly candidate)
    {
        string plugin = "EtgMultiplayer.EtgMultiplayerPlugin";
        Type first = snapshot.GetType(plugin, true), second = candidate.GetType(plugin, true);
        var old = Get<Func<byte[], bool>>(first, "IsCompletePacket", typeof(byte[]));
        var current = Get<Func<byte[], bool>>(second, "IsCompletePacket", typeof(byte[]));
        var world = Get<Func<byte, bool>>(first, "IsWorldPayload", typeof(byte));
        var existing = Get<ExistingRange>(first, "TryValidatePacketRange", typeof(byte[]), typeof(int), typeof(int), typeof(bool).MakeByRefType());
        var admission = Get<ExistingRange>(second, "TryValidatePacketRange", typeof(byte[]), typeof(int), typeof(int), typeof(bool).MakeByRefType());
        var range = Get<Range>(second, "TryValidateHighWorldRange", typeof(byte[]), typeof(int), typeof(int), typeof(byte), typeof(bool).MakeByRefType());
        Range routed = (byte[] data, int offset, int length, byte opcode, out bool valid) =>
            admission(data, offset, length, out valid) || range(data, offset, length, opcode, out valid);
        var opcodes = new HashSet<byte>();
        for (int index = 0; index <= byte.MaxValue; index++)
        {
            byte opcode = (byte)index;
            byte[] bytes = Packet(opcode, 8);
            bool ignored;
            bool inLane = (opcode >= 0xA0 && opcode <= 0xAF) || (opcode >= 0xC0 && opcode <= 0xDF);
            bool expected = inLane && world(opcode) && !existing(bytes, 0, bytes.Length, out ignored);
            Check(range(bytes, 0, bytes.Length, opcode, out ignored) == expected, "coverage of 0x" + opcode.ToString("X2"));
            if (expected) opcodes.Add(opcode);
        }
        Check(opcodes.Count == 32, "expected 32 snapshot fallback opcodes");
        int positives = 0, edits = 0, accepted = 0;
        var covered = new HashSet<byte>();
        foreach (byte[] packet in Fixtures())
        {
            positives++;
            covered.Add(packet[4]);
            Compare(packet, old, current, routed, true);
            for (int offset = 0; offset < packet.Length; offset++)
            {
                if (offset == 4) continue;
                foreach (byte value in new byte[] { 0, 1, 127, 128, 255 })
                {
                    if (value == packet[offset]) continue;
                    byte[] changed = (byte[])packet.Clone();
                    changed[offset] = value;
                    accepted += Compare(changed, old, current, routed, false);
                    edits++;
                }
            }
            for (int count = 8; count < packet.Length; count++)
            {
                byte[] truncated = new byte[count];
                Buffer.BlockCopy(packet, 0, truncated, 0, count);
                accepted += Compare(truncated, old, current, routed, false);
                edits++;
            }
            byte[] extended = new byte[packet.Length + 1];
            packet.CopyTo(extended, 0);
            accepted += Compare(extended, old, current, routed, false);
            edits++;
        }
        Check(covered.SetEquals(opcodes), "positive fixtures must cover every owned opcode");
        return string.Format("HIGH-WORLD-RANGE opcodes={0} positive={1} edits={2} editsAccepted={3} assertions={4} failures=0",
            opcodes.Count, positives, edits, accepted, checks);
    }
}
