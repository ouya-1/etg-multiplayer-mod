using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;

public static class MidWorldRange2096Tests
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const int Start = 19;
    private delegate bool Range(byte[] data, int offset, int length, byte opcode, out bool valid);

    private static byte[] Packet(byte opcode, byte revision, int length, params int[] pairs)
    {
        var data = new byte[length];
        BitConverter.GetBytes(0x4D475445u).CopyTo(data, 0);
        data[4] = opcode;
        data[7] = revision;
        for (int index = 0; index < pairs.Length; index += 2)
            data[pairs[index]] = (byte)pairs[index + 1];
        return data;
    }

    private static byte[] Pad(byte[] packet)
    {
        var backing = new byte[Start + packet.Length + 23];
        Array.Fill(backing, (byte)0xA5);
        Buffer.BlockCopy(packet, 0, backing, Start, packet.Length);
        return backing;
    }

    private static IEnumerable<byte[]> Samples(byte revision)
    {
        yield return Packet(0x71, revision, 81, 68, 1);
        yield return Packet(0x72, revision, 208, 68, 96, 70, 32);
        yield return Packet(0x79, revision, 120, 6, 4, 26, 4);
        yield return Packet(0x7B, revision, 44, 5, 1, 23, 1, 38, 128, 39, 63, 42, 128, 43, 63);
        yield return Packet(0x7C, revision, 32, 27, 255);
        yield return Packet(0x7C, revision, 32, 27, 3, 28, 1);
        yield return Packet(0x7C, revision, 32, 6, 1, 27, 254, 28, 1);
        yield return Packet(0x7D, revision, 40);
        yield return Packet(0x7D, revision, 50, 25, 5, 27, 8);
        yield return Packet(0x7D, revision, 56, 8, 1, 12, 1, 24, 4, 25, 16, 52, 1, 54, 4);
        yield return Packet(0x7D, revision, 54, 8, 1, 12, 1, 24, 4, 25, 16, 26, 1);
        yield return Packet(0x7D, revision, 40, 8, 1, 12, 1, 24, 1, 25, 14);
        yield return Packet(0x7D, revision, 40, 5, 3, 8, 1, 12, 1, 24, 7, 25, 14, 26, 1);
        yield return Packet(0x7D, revision, 40, 8, 1, 12, 1, 24, 5, 25, 15);
        yield return Packet(0x7D, revision, 40, 5, 1, 8, 1, 12, 1, 24, 6, 25, 15);
        yield return Packet(0x7D, revision, 40, 8, 1, 12, 1, 24, 5, 25, 17, 28, 1);
        yield return Packet(0x7D, revision, 40, 5, 1, 6, 2, 8, 1, 12, 1, 24, 6, 25, 17,
            28, 1, 36, 255, 37, 255, 38, 255, 39, 255);
        yield return Packet(0x7D, revision, 40, 5, 1, 12, 1, 24, 6, 25, 18);
        yield return Packet(0x7D, revision, 40, 8, 1, 12, 1, 24, 5, 25, 11, 26, 1);
        yield return Packet(0x7D, revision, 40, 5, 3, 8, 1, 12, 1, 24, 7, 25, 11, 26, 3);
        yield return Packet(0x7D, revision, 552, 8, 1, 12, 1, 24, 1, 25, 19, 27, 1, 32, 6, 36, 6);
        yield return Packet(0x7D, revision, 56, 5, 1, 8, 1, 12, 1, 24, 6, 25, 19, 26, 2,
            42, 10, 46, 128, 47, 63, 48, 1, 50, 10, 54, 128, 55, 63);
        yield return Packet(0x7D, revision, 72, 5, 1, 8, 1, 12, 1, 24, 7, 25, 19);
        yield return Packet(0x7D, revision, 40, 5, 1, 8, 1, 12, 1, 24, 8, 25, 19);
        yield return Packet(0x7D, revision, 40, 5, 1, 8, 1, 12, 1, 24, 9, 25, 19);
        yield return Packet(0x7D, revision, 40, 12, 1, 24, 5, 25, 21);
        yield return Packet(0x7D, revision, 40, 12, 1, 24, 7, 25, 21);
        yield return Packet(0x7F, revision, 68, 6, 2, 8, 1, 12, 1, 16, 1, 40, 2, 44, 3, 45, 8, 64, 1);
        yield return Packet(0x82, revision, 8, 5, 4);
        yield return Packet(0x82, revision, 32, 5, 2, 6, 24, 8, 255);
        yield return Packet(0x86, 0, 20, 5, revision, 6, 1, 10, 1, 12, 6, 19, 255);
        yield return Packet(0x8B, revision, 40, 6, 2, 36, 255, 37, 255, 38, 255, 39, 255);
        yield return Packet(0x90, revision, 32, 5, 1);
        yield return Packet(0x91, revision, 22, 5, 1, 6, 2, 12, 1, 13, 2);
        yield return Packet(0x92, revision, 16);
        yield return Packet(0x93, revision, 24, 5, 1);
        yield return Packet(0x96, revision, 32, 8, 1, 12, 1, 24, 1, 28, 1);
        yield return Packet(0x96, revision, 51, 6, 1, 8, 1, 12, 1, 24, 12, 28, 1, 32, 1, 33, 1, 50, 9);
        yield return Packet(0x97, revision, 31, 8, 1, 13, 1, 18, 1);
        yield return Packet(0x97, revision, 31, 12, 5, 18, 1, 23, 1);
        yield return Packet(0x9B, revision, 50, 5, 2, 6, 2, 8, 1, 12, 5, 13, 255, 14, 255);
        yield return Packet(0x9B, revision, 31, 5, 2, 6, 1, 8, 1, 23, 1, 27, 1);
        yield return Packet(0x9C, revision, 20, 6, 2, 8, 1, 12, 1, 14, 5, 15, 255);
        yield return Packet(0x9C, revision, 14, 8, 1, 12, 2);
        yield return Packet(0x9D, revision, 49, 5, 2, 6, 2, 8, 1, 31, 1);
        yield return Packet(0x9E, revision, 116, 6, 4, 12, 1, 16, 1,
            26, 1, 30, 1, 31, 1, 35, 1, 44, 97,
            45, 2, 49, 1, 50, 2, 54, 5, 63, 1, 67, 112,
            68, 3, 72, 17, 73, 4, 77, 12, 86, 1, 97, 1,
            98, 4, 103, 3);
        yield return Packet(0x9F, revision, 28, 6, 2, 12, 1, 16, 1, 20, 1, 24, 2);
    }

    private static Func<byte[], bool> Full(Type plugin)
    {
        return plugin.GetMethod("IsCompletePacket", Static, null, new[] { typeof(byte[]) }, null)
            .CreateDelegate<Func<byte[], bool>>();
    }

    private static IEnumerable<byte[]> CustomChests(byte revision)
    {
        yield return Packet(0x7D, revision, 43, 8, 1, 12, 1, 24, 1, 25, 22, 26, 3,
            40, 'a', 41, ':', 42, 'b');
        yield return Packet(0x7D, revision, 51, 8, 1, 12, 1, 24, 1, 25, 23, 26, 3,
            28, 1, 32, 1, 36, 1, 48, 'a', 49, ':', 50, 'b');
    }

    private static void CheckCustom(Func<byte[], bool> full, Range range, MethodInfo decode, byte revision,
        byte[] packet, bool? known = null)
    {
        bool expected = (bool)decode.Invoke(null, new object[] { packet, revision, null });
        bool handled = range(Pad(packet), Start, packet.Length, 0x7D, out bool valid);
        if (!handled || valid != expected || full(packet) != expected || (known.HasValue && expected != known.Value))
            throw new InvalidOperationException($"Custom chest length={packet.Length}: decoded={expected}, range={valid}, expected={known}");
    }

    private static FieldInfo InstallOfflineNameGate(Type plugin)
    {
        object instance = RuntimeHelpers.GetUninitializedObject(plugin);
        Type unityObject = plugin.BaseType;
        while (unityObject.FullName != "UnityEngine.Object") unityObject = unityObject.BaseType;
        unityObject.GetField("m_CachedPtr", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(instance, new IntPtr(1));
        var field = plugin.GetField("Instance", Static);
        field.SetValue(null, instance);
        return field;
    }

    private static void Check(Func<byte[], bool> oldFull, Func<byte[], bool> newFull, Range range, byte[] packet,
        byte opcode, bool? known = null)
    {
        bool expected = oldFull(packet);
        byte[] backing = Pad(packet);
        bool handled = range(backing, Start, packet.Length, opcode, out bool valid);
        if (!handled || expected != valid || expected != newFull(packet) || (known.HasValue && known.Value != expected))
            throw new InvalidOperationException($"{opcode:X2} length={packet.Length}: old={expected}, range={valid}, handled={handled}, fixture={known}");
    }

    public static void Run(Assembly candidate, Assembly baseline)
    {
        Type plugin = candidate.GetType("EtgMultiplayer.EtgMultiplayerPlugin", true);
        Type oldPlugin = baseline.GetType(plugin.FullName, true);
        var oldFull = Full(oldPlugin);
        var newFull = Full(plugin);
        var range = plugin.GetMethod("TryValidateMidWorldRange", Static).CreateDelegate<Range>();
        byte revision = (byte)baseline.GetType("EtgMultiplayer.WireProtocol", true).GetField("Revision", Static).GetRawConstantValue();
        byte[] name = Packet(0x82, revision, 8);
        Check(oldFull, newFull, range, name, 0x82, false);
        FieldInfo oldGate = InstallOfflineNameGate(oldPlugin), newGate = InstallOfflineNameGate(plugin);
        try
        {
            var validOpcodes = new SortedSet<byte>();
            int count = 0, parity = 0;
            int customChecks = 0;
            foreach (byte[] sample in CustomChests(revision))
            {
                string wire = sample[25] == 22 ? "CompatCustomChestWire" : "CompatChestReconnectWire";
                MethodInfo decode = candidate.GetType("EtgMultiplayer." + wire, true).GetMethod("TryDecodeHeader", Static);
                CheckCustom(newFull, range, decode, revision, sample, true);
                for (int length = 8; length < sample.Length; length++)
                {
                    CheckCustom(newFull, range, decode, revision, sample.AsSpan(0, length).ToArray(), false);
                    customChecks++;
                }
                var extended = new byte[sample.Length + 1];
                sample.CopyTo(extended, 0);
                CheckCustom(newFull, range, decode, revision, extended, false);
                foreach (byte value in new byte[] { 0, 1, 0x7F, 0x80, 0xFF })
                {
                    for (int index = 0; index < sample.Length; index++)
                    {
                        if (index == 25 || index == 4) continue;
                        var changed = (byte[])sample.Clone();
                        changed[index] = value;
                        CheckCustom(newFull, range, decode, revision, changed);
                        customChecks++;
                    }
                }
                int header = sample[25] == 22 ? 40 : 48;
                foreach (string invalidKey in new[] { ":ab", "ab:", "a::", "a b", "journal:a" })
                {
                    var changed = new byte[header + invalidKey.Length];
                    Array.Copy(sample, changed, header);
                    changed[26] = (byte)invalidKey.Length;
                    for (int index = 0; index < invalidKey.Length; index++) changed[header + index] = (byte)invalidKey[index];
                    CheckCustom(newFull, range, decode, revision, changed, false);
                    customChecks++;
                }
            }
            foreach (byte[] sample in Samples(revision))
            {
                byte opcode = sample[4];
                count++;
                validOpcodes.Add(opcode);
                Check(oldFull, newFull, range, sample, opcode, true);
                for (int length = 8; length < sample.Length; length++)
                {
                    Check(oldFull, newFull, range, sample.AsSpan(0, length).ToArray(), opcode);
                    parity++;
                }
                var extended = new byte[sample.Length + 1];
                sample.CopyTo(extended, 0);
                Check(oldFull, newFull, range, extended, opcode);
                parity++;
                foreach (byte value in new byte[] { 0, 1, 0x7F, 0x80, 0xFF })
                {
                    for (int index = 5; index < sample.Length; index++)
                    {
                        var changed = (byte[])sample.Clone();
                        changed[index] = value;
                        Check(oldFull, newFull, range, changed, opcode);
                        parity++;
                    }
                }
            }

            for (int code = 0; code <= byte.MaxValue; code++)
            {
                byte opcode = (byte)code;
                var header = Packet(opcode, revision, 8);
                bool expected = Array.IndexOf(new byte[] { 0x71, 0x72, 0x79, 0x7B, 0x7C, 0x7D, 0x7F, 0x82,
                    0x86, 0x8B, 0x90, 0x91, 0x92, 0x93, 0x96, 0x97, 0x9B, 0x9C, 0x9D, 0x9E, 0x9F }, opcode) >= 0;
                bool handled = range(header, 0, header.Length, opcode, out bool valid);
                if (expected != handled || expected != validOpcodes.Contains(opcode) || (!handled && valid))
                    throw new InvalidOperationException($"Opcode coverage mismatch: {opcode:X2}");
            }

            const int iterations = 10000;
            int calls = 0;
            foreach (byte[] sample in Samples(revision))
            {
                byte opcode = sample[4];
                byte[] backing = Pad(sample);
                long start = GC.GetAllocatedBytesForCurrentThread();
                for (int iteration = 0; iteration < iterations; iteration++)
                    if (!range(backing, Start, sample.Length, opcode, out bool valid) || !valid)
                        throw new InvalidOperationException($"Allocation sample rejected: {opcode:X2}");
                long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
                calls += iterations;
                if (bytes != 0) throw new InvalidOperationException($"Unexpected allocation: {opcode:X2} {bytes} bytes");
            }
            foreach (byte[] sample in CustomChests(revision))
            {
                byte[] backing = Pad(sample);
                long start = GC.GetAllocatedBytesForCurrentThread();
                for (int iteration = 0; iteration < iterations; iteration++)
                    if (!range(backing, Start, sample.Length, 0x7D, out bool valid) || !valid)
                        throw new InvalidOperationException("Custom chest allocation sample rejected");
                long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
                if (bytes != 0) throw new InvalidOperationException($"Custom chest allocated {bytes} bytes");
                calls += iterations;
            }
            var scratch = plugin.GetNestedType("CompletePacketScratch", BindingFlags.NonPublic)?.GetField("buffers", Static);
            if (scratch?.GetValue(null) != null) throw new InvalidOperationException("Legacy packet scratch touched");
            Console.WriteLine($"MID-WORLD-RANGE opcodes={validOpcodes.Count} acceptedSamples={count} parity={parity} customChecks={customChecks} calls={calls} allocatedBytes=0 scratch=unused");
        }
        finally
        {
            oldGate.SetValue(null, null);
            newGate.SetValue(null, null);
        }
    }
}
