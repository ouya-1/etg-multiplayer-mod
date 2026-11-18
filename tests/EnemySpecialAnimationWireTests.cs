using System;
using System.Collections.Generic;
using System.Reflection;
using EtgMultiplayer;

internal static class EnemySpecialAnimationWireTests
{
    private const byte Revision = 255;
    private static int checks;
    private static int failures;
    private static byte[] allocationSink;

    private static void Check(bool condition, string name)
    {
        checks++;
        if (condition) return;
        failures++;
        Console.WriteLine("FAIL " + name);
    }

    private static bool SameValue(object expected, object actual)
    {
        if (expected is float)
        {
            float left = (float)expected;
            float right = (float)actual;
            return left.Equals(right) && (left != 0f || 1f / left == 1f / right);
        }
        return expected.Equals(actual);
    }

    private static void CheckFields<T>(string label, byte[] packet, int index, int size,
        T expected, T actual, byte knownFlags, string layout)
    {
        foreach (string entry in layout.Split(','))
        {
            string[] parts = entry.Split(':');
            FieldInfo field = typeof(T).GetField(parts[0]);
            int offset = 8 + index * size + Int32.Parse(parts[1]);
            object value = field.GetValue(expected);
            if (field.Name == "flags") value = (byte)((byte)value & knownFlags);
            object encoded;
            if (field.FieldType == typeof(byte)) encoded = packet[offset];
            else if (field.FieldType == typeof(short)) encoded = BitConverter.ToInt16(packet, offset);
            else if (field.FieldType == typeof(ushort)) encoded = BitConverter.ToUInt16(packet, offset);
            else if (field.FieldType == typeof(uint)) encoded = BitConverter.ToUInt32(packet, offset);
            else if (field.FieldType == typeof(float)) encoded = BitConverter.ToSingle(packet, offset);
            else
            {
                string name = System.Text.Encoding.ASCII.GetString((byte[])value);
                Check(name == System.Text.Encoding.ASCII.GetString(packet, offset, 24)
                    && name == System.Text.Encoding.ASCII.GetString((byte[])field.GetValue(actual)),
                    label + " clip name and padding");
                continue;
            }
            Check(SameValue(value, encoded), label + " field offset " + field.Name);
            Check(SameValue(value, field.GetValue(actual)), label + " roundtrip " + field.Name);
        }
    }

    private static void CheckAllocation(string label, Func<byte[]> build, int length, Func<long> allocated)
    {
        const int iterations = 1000;
        for (int iteration = 0; iteration < 100; iteration++) allocationSink = build();
        long before = allocated();
        for (int iteration = 0; iteration < iterations; iteration++) allocationSink = build();
        long encoded = allocated() - before;
        before = allocated();
        for (int iteration = 0; iteration < iterations; iteration++) allocationSink = new byte[length];
        long packetOnly = allocated() - before;
        Console.WriteLine("ALLOCATION " + label + " iterations=" + iterations
            + " encoded=" + encoded + " packetOnly=" + packetOnly);
        Check(encoded == packetOnly, label + " allocates only returned packet");
        GC.KeepAlive(allocationSink);
    }

    private static void CheckCodec<T>(string label, byte message, int size, int maxRecords,
        int countOffset, int revisionOffset, int reservedOffset, byte knownFlags, string layout,
        T[] records, Func<byte, IList<T>, int, int, byte[]> build,
        Func<byte[], int, T, bool> read, Func<byte[], byte, bool> validate, Func<long> allocated)
        where T : class, new()
    {
        Check(maxRecords == (WireProtocol.MaxInnerPayload - 8) / size, label + " maximum batch size");
        foreach (int count in new[] { 1, maxRecords })
        {
            string batch = label + " count=" + count;
            byte[] packet = build(Revision, records, 1, count);
            Check(packet.Length == 8 + size * count, batch + " packet size");
            Check(BitConverter.ToUInt32(packet, 0) == WireProtocol.Magic && packet[4] == message
                && packet[countOffset] == count && packet[revisionOffset] == Revision
                && packet[reservedOffset] == 0, batch + " header layout");
            Check(validate(packet, Revision), batch + " valid packet");
            for (int index = 0; index < count; index++)
            {
                T target = new T();
                Check(read(packet, index, target), batch + " read record " + index);
                CheckFields(batch, packet, index, size, records[index + 1], target, knownFlags, layout);
                if (message == 0xC4) Check(packet[8 + index * size + 13] == 0, batch + " record reserved");
                if (message == 0xC6) Check(packet[8 + index * size + 21] == 0
                    && BitConverter.ToUInt16(packet, 8 + index * size + 22) == 0, batch + " record padding");
            }
            Check(!validate(packet, 254), batch + " revision mismatch");
            Check(!validate(new byte[packet.Length - 1], Revision), batch + " truncated packet");
            byte[] extended = new byte[packet.Length + 1];
            Array.Copy(packet, extended, packet.Length);
            Check(!validate(extended, Revision), batch + " trailing data");
            Check(!read(packet, -1, new T()) && !read(packet, count, new T())
                && !read(packet, 0, null), batch + " read boundaries");
            byte[] truncated = new byte[packet.Length - 1];
            Array.Copy(packet, truncated, truncated.Length);
            Check(!read(truncated, count - 1, new T()), batch + " truncated last record");
            packet[reservedOffset] = 1;
            Check(!validate(packet, Revision), batch + " reserved header rejected");
            packet[reservedOffset] = 0;
            CheckAllocation(batch, () => build(Revision, records, 1, count), packet.Length, allocated);
        }
        Check(build(Revision, null, 0, 1) == null, label + " null list");
        Check(build(Revision, records, 1, 0) == null && build(Revision, records, 1, -1) == null
            && build(Revision, records, 1, maxRecords + 1) == null, label + " invalid counts");
        Check(build(Revision, records, -1, 1) == null
            && build(Revision, records, records.Length, 1) == null, label + " invalid ranges");
        Check(build(Revision, records, 0, 1) == null, label + " null record");
        Check(!validate(null, Revision) && !validate(new byte[7], Revision)
            && !read(null, 0, new T()), label + " missing packet");
    }

    private static void FloatChecks()
    {
        EnemyChildAnimationWire.Record record = new EnemyChildAnimationWire.Record { seq = 1 };
        float[] values = { 0f, -0f, Single.Epsilon, -Single.Epsilon, Single.MaxValue,
            Single.MinValue, Single.PositiveInfinity, Single.NegativeInfinity, Single.NaN };
        foreach (float value in values)
        {
            record.x = value;
            record.y = value;
            record.rotZ = value;
            record.scaleX = value;
            record.scaleY = value;
            byte[] packet = EnemyChildAnimationWire.Build(Revision, new[] { record }, 0, 1);
            EnemyChildAnimationWire.Record target = new EnemyChildAnimationWire.Record();
            Check(EnemyChildAnimationWire.ReadRecord(packet, 0, target), "float without pose flag");
            Check(SameValue(value, target.x) && SameValue(value, target.y)
                && SameValue(value, target.rotZ) && SameValue(value, target.scaleX)
                && SameValue(value, target.scaleY), "all five float values preserved " + value);
            record.flags = EnemyChildAnimationWire.FlagPoseValid;
            packet = EnemyChildAnimationWire.Build(Revision, new[] { record }, 0, 1);
            Check(EnemyChildAnimationWire.ReadRecord(packet, 0, target)
                == (!Single.IsNaN(value) && !Single.IsInfinity(value)), "pose finite validation " + value);
            record.flags = 0;
        }
        record.nameLength = 25;
        Check(EnemyChildAnimationWire.Build(Revision, new[] { record }, 0, 1) == null, "oversized name rejected");
        Check(!EnemyChildAnimationWire.WriteName(record, "abcdefghijklmnopqrstuvwxy"), "name not truncated");
        Check(!EnemyChildAnimationWire.WriteName(record, "非ASCII"), "non ASCII name rejected");
        record.nameLength = 0;
        record.seq = 0;
        byte[] invalid = EnemyChildAnimationWire.Build(Revision, new[] { record }, 0, 1);
        Check(invalid != null && !EnemyChildAnimationWire.Validate(invalid, Revision), "zero sequence still encoded then rejected");
    }

    public static int Main()
    {
        MethodInfo counter = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
        if (counter == null)
        {
            Console.WriteLine("UNVERIFIABLE allocation counter unavailable");
            return 2;
        }
        Func<long> allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), counter);
        short[] signed = { Int16.MinValue, -32000, -1, 0, 1, 32000, Int16.MaxValue };
        float[] scalars = { -0f, Single.Epsilon, -123.75f, 0f, Single.MaxValue, Single.MinValue, 1.25f };
        EnemyChildAnimationWire.Record[] animation = new EnemyChildAnimationWire.Record[EnemyChildAnimationWire.MaxRecords + 2];
        EnemyChildAnimWire.Record[] anim = new EnemyChildAnimWire.Record[EnemyChildAnimWire.MaxRecords + 2];
        EnemyChildPoseWire.Record[] pose = new EnemyChildPoseWire.Record[EnemyChildPoseWire.MaxRecords + 2];
        EnemySubPartsWire.Record[] subParts = new EnemySubPartsWire.Record[EnemySubPartsWire.MaxRecords + 2];
        for (int index = 1; index < animation.Length - 1; index++)
        {
            animation[index] = new EnemyChildAnimationWire.Record {
                id = (ushort)(65536 - index), slot = EnemyChildAnimationWire.SlotEyes, flags = 255,
                x = scalars[(index - 1) % scalars.Length], y = scalars[index % scalars.Length],
                rotZ = scalars[(index + 1) % scalars.Length], scaleX = scalars[(index + 2) % scalars.Length],
                scaleY = scalars[(index + 3) % scalars.Length], frame = (ushort)(65536 - index),
                seq = UInt32.MaxValue - (uint)index + 1 };
            EnemyChildAnimationWire.WriteName(animation[index], index % 2 == 0 ? "abcdefghijklmnopqrstuvwx" : "idle");
        }
        for (int index = 1; index < anim.Length - 1; index++)
            anim[index] = new EnemyChildAnimWire.Record {
                id = (ushort)(65536 - index), pathHash = 0xFEDCBA98u - (uint)index,
                clipHash = 0x89ABCDEFu + (uint)index, clipIndex = (byte)(256 - index), frame = (byte)index,
                flags = 255, x = signed[(index - 1) % signed.Length], y = signed[index % signed.Length],
                z = signed[(index + 1) % signed.Length], rot = signed[(index + 2) % signed.Length],
                scale = signed[(index + 3) % signed.Length], seq = UInt32.MaxValue - (uint)index + 1,
                hostUtcMs = 0x80000000u + (uint)index };
        for (int index = 1; index < pose.Length - 1; index++)
            pose[index] = new EnemyChildPoseWire.Record {
                id = (ushort)(65536 - index), childHash = EnemyChildPoseWire.HashText(index % 2 == 0 ? "vfx" : "spark"),
                clipHash = 0x89ABCDEFu + (uint)index, frame = (ushort)(65536 - index),
                x = signed[(index - 1) % signed.Length], y = signed[index % signed.Length],
                seq = UInt32.MaxValue - (uint)index + 1, flags = 255 };
        for (int index = 1; index < subParts.Length - 1; index++)
            subParts[index] = new EnemySubPartsWire.Record {
                id = (ushort)(65536 - index), part = (byte)(index % 3), flags = 255,
                clipKey = 0xFEDCBA98u - (uint)index, frame = (ushort)(65536 - index), spriteId = (ushort)index,
                x = signed[(index - 1) % signed.Length], y = signed[index % signed.Length],
                angle = signed[(index + 1) % signed.Length], scaleX = (ushort)(65536 - index),
                scaleY = (ushort)index, seq = UInt32.MaxValue - (uint)index + 1,
                clipFps = index % 3 == 0 ? 0.001f : 6.25f };
        CheckCodec("0x1D", 0x1D, 55, EnemyChildAnimationWire.MaxRecords, 6, 7, 5, 7,
            "id:0,slot:2,flags:3,nameLength:4,name:5,x:29,y:33,rotZ:37,scaleX:41,scaleY:45,frame:49,seq:51",
            animation, EnemyChildAnimationWire.Build, EnemyChildAnimationWire.ReadRecord, EnemyChildAnimationWire.Validate, allocated);
        CheckCodec("0xC4", 0xC4, 32, EnemyChildAnimWire.MaxRecords, 5, 6, 7, 7,
            "id:0,pathHash:2,clipHash:6,clipIndex:10,frame:11,flags:12,x:14,y:16,z:18,rot:20,scale:22,seq:24,hostUtcMs:28",
            anim, EnemyChildAnimWire.Build, EnemyChildAnimWire.ReadRecord, EnemyChildAnimWire.Validate, allocated);
        CheckCodec("0xC6", 0xC6, 24, EnemyChildPoseWire.MaxRecords, 6, 7, 5, 3,
            "id:0,childHash:2,clipHash:6,frame:10,x:12,y:14,seq:16,flags:20",
            pose, EnemyChildPoseWire.Build, EnemyChildPoseWire.ReadRecord, EnemyChildPoseWire.Validate, allocated);
        CheckCodec("0xC3", 0xC3, 30, EnemySubPartsWire.MaxRecords, 6, 7, 5, 15,
            "id:0,part:2,flags:3,clipKey:4,frame:8,spriteId:10,x:12,y:14,angle:16,scaleX:18,scaleY:20,seq:22,clipFps:26",
            subParts, EnemySubPartsWire.Build, EnemySubPartsWire.ReadRecord, EnemySubPartsWire.Validate, allocated);
        byte[] c3 = EnemySubPartsWire.Build(Revision, subParts, 1, 1);
        Array.Resize(ref c3, 8 + 26);
        Check(!EnemySubPartsWire.Validate(c3, Revision), "compat319 C3 record rejected");
        foreach (float invalid in new[] { Single.NaN, Single.PositiveInfinity, Single.NegativeInfinity })
        {
            subParts[1].clipFps = invalid;
            c3 = EnemySubPartsWire.Build(Revision, subParts, 1, 1);
            Check(!EnemySubPartsWire.ReadRecord(c3, 0, new EnemySubPartsWire.Record()), "nonfinite C3 rate rejected");
        }
        FloatChecks();
        Console.WriteLine("RESULT checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
