using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

public static class TopWorldRange2096Tests
{
    private const BindingFlags HiddenStatic = BindingFlags.NonPublic | BindingFlags.Static;
    private const int SliceOffset = 13;
    private delegate bool Shape(byte[] data, int offset, int length, byte opcode, out bool valid);
    private delegate bool Range(byte[] data, int offset, int length);
    private static uint magic;
    private static byte revision;

    public static void Run(Assembly candidate, Assembly baseline)
    {
        var current = candidate.GetType("TopRangeCandidate.EtgMultiplayer.EtgMultiplayerPlugin", true);
        var prior = baseline.GetType("TopRangeBaseline.EtgMultiplayer.EtgMultiplayerPlugin", true);
        magic = (uint)prior.GetField("Magic", HiddenStatic).GetRawConstantValue();
        revision = (byte)prior.GetField("ProtocolRevision", HiddenStatic).GetRawConstantValue();
        var newShape = (Shape)current.GetMethod("TryValidateTopWorldRange", HiddenStatic).CreateDelegate(typeof(Shape));
        var oldWhole = (Func<byte[], bool>)prior.GetMethod("IsCompletePacket", HiddenStatic, null,
            new[] { typeof(byte[]) }, null).CreateDelegate(typeof(Func<byte[], bool>));
        var oldRange = (Range)prior.GetMethod("IsCompletePacket", HiddenStatic, null,
            new[] { typeof(byte[]), typeof(int), typeof(int) }, null).CreateDelegate(typeof(Range));
        var samples = new List<byte[]>(Samples(prior, baseline));
        bool valid;
        var opcodes = new HashSet<byte>();
        foreach (byte[] sample in samples) opcodes.Add(sample[4]);
        for (int opcode = 0xE0; opcode <= 0xFF; opcode++)
        {
            byte[] header = Packet((byte)opcode, 8);
            bool handled = newShape(header, 0, header.Length, (byte)opcode, out valid);
            if (handled != opcodes.Contains((byte)opcode))
                throw new Exception("Uncovered or out-of-scope opcode: " + opcode.ToString("X2"));
        }

        int checks = 0;
        foreach (byte[] sample in samples)
        {
            if (!oldWhole(sample)) throw new Exception("Invalid positive seed: " + sample[4].ToString("X2") + "/" + sample.Length);
            Check(sample, oldWhole, newShape, ref checks);
            for (int length = 8; length < sample.Length; length++)
                Check(sample.AsSpan(0, length).ToArray(), oldWhole, newShape, ref checks);
            byte[] extended = new byte[sample.Length + 1];
            sample.CopyTo(extended, 0);
            Check(extended, oldWhole, newShape, ref checks);
            byte[] mutated = (byte[])sample.Clone();
            for (int index = 5; index < sample.Length; index++)
            {
                foreach (byte value in new byte[] { 0, 1, 127, 255, (byte)(sample[index] ^ 0x80) })
                {
                    mutated[index] = value;
                    Check(mutated, oldWhole, newShape, ref checks);
                }
                mutated[index] = sample[index];
            }
        }

        var slices = new List<byte[]>();
        foreach (byte[] sample in samples) slices.Add(Shift(sample));
        Range newRange = delegate(byte[] data, int offset, int length)
        {
            bool result;
            return newShape(data, offset, length, data[offset + 4], out result) && result;
        };
        Measure(oldRange, slices, 64);
        Measure(newRange, slices, 64);
        const int iterations = 2000;
        long priorBytes = Measure(oldRange, slices, iterations);
        long currentBytes = Measure(newRange, slices, iterations);
        if (currentBytes != 0 || priorBytes <= currentBytes)
            throw new Exception("Unexpected allocations: " + priorBytes + " -> " + currentBytes);
        Console.WriteLine("TOP_WORLD_RANGE opcodes={0} seeds={1} parity={2} failures=0 calls={3} old_bytes={4} new_bytes={5}",
            opcodes.Count, samples.Count, checks, iterations * samples.Count, priorBytes, currentBytes);
    }

    private static long Measure(Range validate, List<byte[]> slices, int iterations)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int repeat = 0; repeat < iterations; repeat++)
            foreach (byte[] slice in slices)
                if (!validate(slice, SliceOffset, slice.Length - SliceOffset - 7)) throw new Exception("Allocation input rejected");
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    private static void Check(byte[] sample, Func<byte[], bool> old, Shape current, ref int checks)
    {
        bool expected = old(sample);
        bool valid;
        byte[] shift = Shift(sample);
        if (!current(sample, 0, sample.Length, sample[4], out valid) || valid != expected
            || !current(shift, SliceOffset, sample.Length, sample[4], out valid) || valid != expected)
            throw new Exception("Parity failure at opcode " + sample[4].ToString("X2") + " bytes " + BitConverter.ToString(sample));
        checks += 2;
    }

    private static byte[] Shift(byte[] packet)
    {
        byte[] sliced = new byte[packet.Length + SliceOffset + 7];
        Array.Fill(sliced, (byte)0xA5);
        packet.CopyTo(sliced, SliceOffset);
        return sliced;
    }

    private static byte[] Packet(byte opcode, int length, byte kind = 0)
    {
        byte[] packet = new byte[length];
        BitConverter.GetBytes(magic).CopyTo(packet, 0);
        packet[4] = opcode;
        packet[5] = kind;
        packet[7] = revision;
        return packet;
    }

    private static int FirstEnum(Type plugin, string field)
    {
        foreach (object value in (IEnumerable)plugin.GetField(field, HiddenStatic).GetValue(null))
            return Convert.ToInt32(value);
        throw new Exception("Empty validator field: " + field);
    }

    private static IEnumerable<byte[]> Samples(Type plugin, Assembly baseline)
    {
        var grip = baseline.GetType("TopRangeBaseline.EtgMultiplayer.GripMasterBanishWire", true);
        yield return Packet(0xE0, (int)grip.GetField("Size", BindingFlags.Public | HiddenStatic).GetRawConstantValue());
        byte[] armor = Packet(0xE1, 32); armor[8] = 1; yield return armor;
        byte[] hunt = Packet(0xE5, 48); hunt[8] = hunt[12] = 1;
        for (int index = 16; index < hunt.Length; index++) hunt[index] = (byte)'a';
        yield return hunt;
        byte[] statue = Packet(0xE5, 16); statue[6] = statue[8] = statue[12] = 1; yield return statue;
        byte[] kill = Packet(0xE7, 20); kill[8] = kill[12] = 1;
        BitConverter.GetBytes(FirstEnum(plugin, "sharedKillProgressStats")).CopyTo(kill, 16);
        yield return kill;
        byte[] boss = Packet(0xE9, 20); boss[8] = boss[12] = 1;
        BitConverter.GetBytes(FirstEnum(plugin, "sharedBossFlags")).CopyTo(boss, 16);
        yield return boss;
        foreach (byte opcode in new byte[] { 0xE6, 0xE8, 0xEA })
        { byte[] ack = Packet(opcode, 12); ack[8] = 1; yield return ack; }

        byte[] room = Packet(0xEC, 30); room[6] = room[7] = room[16] = room[20] = 1; yield return room;
        yield return Packet(0xEC, 32, 1);
        byte[] placeable = Packet(0xEC, 72, 5);
        placeable[6] = placeable[8] = placeable[12] = placeable[20] = placeable[28] = placeable[29] = 1;
        yield return placeable;
        byte[] adrenaline = Packet(0xED, 20, 1); adrenaline[12] = adrenaline[16] = 1; yield return adrenaline;
        byte[] adrenalineSnapshot = Packet(0xED, 20); adrenalineSnapshot[6] = adrenalineSnapshot[8] = 1;
        BitConverter.GetBytes(1f).CopyTo(adrenalineSnapshot, 16); yield return adrenalineSnapshot;
        yield return Packet(0xEE, 28);
        byte[] friendly = Packet(0xEF, 109); friendly[39] = 1; yield return friendly;

        yield return Packet(0xF0, 56);
        byte[] fuselier = Packet(0xF3, 28, 3); fuselier[6] = revision; fuselier[7] = 0; fuselier[12] = 1; yield return fuselier;
        byte[] dragun = Packet(0xF4, 24, 3); dragun[8] = dragun[12] = dragun[16] = 1; yield return dragun;
        byte[] birth = Packet(0xF4, 36, 1); birth[6] = birth[8] = birth[12] = birth[16] = birth[24] = 1; yield return birth;
        var past = baseline.GetType("TopRangeBaseline.EtgMultiplayer.PastSceneWire", true);
        var frameType = past.GetNestedType("Frame");
        foreach (byte kind in new byte[] { 1, 6 })
        {
            var frame = Activator.CreateInstance(frameType);
            frameType.GetField("Kind").SetValue(frame, kind);
            frameType.GetField("Sequence").SetValue(frame, 1u);
            frameType.GetField("Text").SetValue(frame, new string('x', 1250));
            foreach (byte[] fragment in (byte[][])past.GetMethod("Encode").Invoke(null, new[] { frame, (object)revision }))
                yield return fragment;
        }
        byte[] door = Packet(0xF6, 64, 1); door[10] = door[12] = 1; yield return door;
        byte[] helicopter = Packet(0xF7, 123, revision);
        helicopter[7] = 0;
        helicopter[6] = helicopter[12] = helicopter[57] = helicopter[64] = 1;
        helicopter[59] = 3; helicopter[120] = 0xF0; helicopter[121] = 0x80; helicopter[122] = 0xFF;
        yield return helicopter;
        byte[] minigame = Packet(0xF9, 40); minigame[6] = minigame[8] = minigame[15] = 1;
        minigame[13] = 3; yield return minigame;
        byte[] duel = Packet(0xFB, 64, 4); duel[8] = 1; duel[14] = duel[15] = duel[19] = 255; yield return duel;
        byte[] cosmic = Packet(0xFC, 20); cosmic[6] = cosmic[10] = cosmic[11] = cosmic[15] = cosmic[16] = 1;
        cosmic[18] = (byte)'a'; cosmic[19] = (byte)'b'; yield return cosmic;
        byte[] reinforcement = Packet(0xFD, 92, 1); reinforcement[8] = reinforcement[12] = reinforcement[28] = reinforcement[48] = 1;
        BitConverter.GetBytes(1f).CopyTo(reinforcement, 56); yield return reinforcement;
    }
}
