using System;
using EtgMultiplayer;

// #369 离线：0xD2 通用敌人子动画器帧的布局与校验（真源 src/EtgMultiplayerEnemyChildAnimatorWire.cs）。
public static class EnemyChildAnimatorWireTests
{
    private const byte Revision = 145;
    private static int checks;

    private static void Check(bool value, string label)
    {
        checks++;
        if (!value) throw new Exception("FAIL " + label);
    }

    private static EnemyChildAnimatorWire.Record Full()
    {
        EnemyChildAnimatorWire.Record record = new EnemyChildAnimatorWire.Record();
        record.id = 0xBEEF;
        record.slot = 3;
        record.flags = (byte)(EnemyChildAnimatorWire.HasClip | EnemyChildAnimatorWire.Visible
            | EnemyChildAnimatorWire.FlipX | EnemyChildAnimatorWire.Playing | EnemyChildAnimatorWire.HasTransform
            | EnemyChildAnimatorWire.Dying | EnemyChildAnimatorWire.Active | EnemyChildAnimatorWire.EmissiveOverride);
        record.pathHash = EnemyChildAnimatorWire.HashText("vfx/bullet limbs");
        record.clipHash = EnemyChildAnimatorWire.HashText("twirl_left_vfx");
        record.clipIndex = 0x1234;
        record.frame = 255;
        record.generation = 173;
        record.x = -32768;
        record.y = 32767;
        record.z = -16;
        record.rotation = -17999;
        record.scaleX = -1000;
        record.scaleY = 1000;
        record.seq = 0xFFFFFFFEu;
        record.clipFps = 0.001f;
        record.height = -0.05f;
        record.emissivePower = 45f;
        return record;
    }

    private static EnemyChildAnimatorWire.Record Bare()
    {
        EnemyChildAnimatorWire.Record record = new EnemyChildAnimatorWire.Record();
        record.id = 0;
        record.slot = 0;
        record.flags = EnemyChildAnimatorWire.Visible;
        record.pathHash = EnemyChildAnimatorWire.HashText("shadow");
        record.seq = 1u;
        return record;
    }

    private static byte[] Frame(EnemyChildAnimatorWire.Record record)
    {
        return EnemyChildAnimatorWire.Build(new[] { record }, 0, 1, Revision);
    }

    private static byte[] Mutate(byte[] data, int at, byte value)
    {
        byte[] copy = (byte[])data.Clone();
        copy[at] = value;
        return copy;
    }

    private static bool Same(EnemyChildAnimatorWire.Record a, EnemyChildAnimatorWire.Record b)
    {
        return a.id == b.id && a.slot == b.slot && a.flags == b.flags && a.pathHash == b.pathHash
            && a.clipHash == b.clipHash && a.clipIndex == b.clipIndex && a.frame == b.frame
            && a.generation == b.generation && a.x == b.x
            && a.y == b.y && a.z == b.z && a.rotation == b.rotation && a.scaleX == b.scaleX && a.scaleY == b.scaleY
            && a.seq == b.seq && a.clipFps == b.clipFps && a.height == b.height && a.emissivePower == b.emissivePower;
    }

    private static byte[] allocationSink;

    private static void CheckPacketAllocation(EnemyChildAnimatorWire.Record[] records, int count)
    {
        const int iterations = 1000;
        var method = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread");
        if (method == null) throw new NotSupportedException("allocation counter unavailable");
        var allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), method);
        int length = EnemyChildAnimatorWire.HeaderSize + count * EnemyChildAnimatorWire.RecordSize;
        for (int i = 0; i < 100; i++)
            allocationSink = EnemyChildAnimatorWire.Build(records, 0, count, Revision);
        long before = allocated();
        for (int i = 0; i < iterations; i++)
            allocationSink = EnemyChildAnimatorWire.Build(records, 0, count, Revision);
        long encoded = allocated() - before;
        before = allocated();
        for (int i = 0; i < iterations; i++) allocationSink = new byte[length];
        long packetOnly = allocated() - before;
        Console.WriteLine("ALLOCATION records=" + count + " encoded=" + encoded + " packetOnly=" + packetOnly);
        Check(encoded == packetOnly, "encoding allocates only its returned packet for " + count + " records");
        GC.KeepAlive(allocationSink);
    }

    public static int Main()
    {
        try
        {
            const int H = EnemyChildAnimatorWire.HeaderSize;
            Check(H + EnemyChildAnimatorWire.MaxRecords * EnemyChildAnimatorWire.RecordSize
                <= WireProtocol.MaxInnerPayload, "a full frame fits the inner payload budget");
            Check(H + (EnemyChildAnimatorWire.MaxRecords + 1) * EnemyChildAnimatorWire.RecordSize
                > WireProtocol.MaxInnerPayload, "MaxRecords is the largest count that fits");
            Check(EnemyChildAnimatorWire.MaxRecords <= 255, "count fits its header byte");
            Check(EnemyChildAnimatorWire.MaxSlots <= 16, "slot fits the client's 4-bit pending key");

            // FNV-1a 32 over UTF-16 code units; the published vectors for ASCII "a" and "foobar".
            Check(EnemyChildAnimatorWire.HashText("a") == 0xE40C292Cu, "FNV-1a vector a");
            Check(EnemyChildAnimatorWire.HashText("foobar") == 0xBF9CF968u, "FNV-1a vector foobar");
            Check(EnemyChildAnimatorWire.HashText(null) == 0u && EnemyChildAnimatorWire.HashText("") == 0u,
                "no text hashes to 0");
            Check(EnemyChildAnimatorWire.HashText("Spectre Copy") != EnemyChildAnimatorWire.HashText("Spectre Copy#1"),
                "the same-name ordinal changes the path hash");

            string decoded;
            int ordinal;
            string[] names = { "Eye#1", "a/b", "vfx%2Feyes", "two words", "", "中文|眼睛", "a#0/b%#2" };
            for (int i = 0; i < names.Length; i++)
                Check(EnemyChildAnimatorWire.TryPathSegment(EnemyChildAnimatorWire.PathSegment(names[i], i),
                    out decoded, out ordinal) && decoded == names[i] && ordinal == i, "path name and ordinal round trip " + i);
            Check(EnemyChildAnimatorWire.PathSegment("Eye#1", 0) != EnemyChildAnimatorWire.PathSegment("Eye", 1),
                "literal #1 is not a same-name ordinal");
            Check(!EnemyChildAnimatorWire.TryPathSegment("Eye#-1", out decoded, out ordinal), "negative ordinal rejected");
            Check(!EnemyChildAnimatorWire.TryPathSegment("Eye#01", out decoded, out ordinal), "noncanonical ordinal rejected");
            Check(!EnemyChildAnimatorWire.TryPathSegment("Eye%23x#0", out decoded, out ordinal)
                || decoded == "Eye#x", "encoded hash cannot change ordinal");
            Check(!EnemyChildAnimatorWire.TryPathSegment("a/b#0", out decoded, out ordinal), "unescaped slash rejected");
            Check(!EnemyChildAnimatorWire.TryPathSegment("eye%2fchild#0", out decoded, out ordinal), "noncanonical escape rejected");

            // Round trip and byte layout of a record with every field set.
            EnemyChildAnimatorWire.Record full = Full();
            byte[] data = Frame(full);
            Check(data != null && data.Length == H + EnemyChildAnimatorWire.RecordSize, "one-record frame length");
            Check(BitConverter.ToUInt32(data, 0) == WireProtocol.Magic, "magic at 0");
            Check(data[4] == 0xD2 && data[5] == 1 && data[6] == Revision && data[7] == 0, "header bytes");
            Check(EnemyChildAnimatorWire.Valid(data, Revision), "full record validates");
            Check(EnemyChildAnimatorWire.Count(data) == 1, "count reads back");
            EnemyChildAnimatorWire.Record read;
            Check(EnemyChildAnimatorWire.TryRead(data, 0, out read) && Same(read, full), "full record round trip");
            Check(BitConverter.ToUInt16(data, H + 0) == 0xBEEF, "id at +0");
            Check(data[H + 2] == 3 && data[H + 3] == full.flags, "slot at +2, flags at +3");
            Check(BitConverter.ToUInt32(data, H + 4) == full.pathHash, "path hash at +4");
            Check(BitConverter.ToUInt32(data, H + 8) == full.clipHash, "clip hash at +8");
            Check(BitConverter.ToUInt16(data, H + 12) == 0x1234 && data[H + 14] == 255 && data[H + 15] == 173,
                "clip index at +12, frame at +14, playback generation +15");
            Check(BitConverter.ToInt16(data, H + 16) == -32768 && BitConverter.ToInt16(data, H + 18) == 32767
                && BitConverter.ToInt16(data, H + 20) == -16, "position at +16/+18/+20");
            Check(BitConverter.ToInt16(data, H + 22) == -17999, "rotation at +22");
            Check(BitConverter.ToInt16(data, H + 24) == -1000 && BitConverter.ToInt16(data, H + 26) == 1000,
                "scale at +24/+26");
            Check(BitConverter.ToUInt32(data, H + 28) == 0xFFFFFFFEu, "seq at +28");
            Check(data[H + 32] == 0x6f && data[H + 33] == 0x12 && data[H + 34] == 0x83 && data[H + 35] == 0x3a, "D2 little-endian 0.001f at +32");
            byte[] previous = new byte[H + 32];
            Array.Copy(data, previous, previous.Length);
            Check(!EnemyChildAnimatorWire.Valid(previous, Revision), "compat318 D2 length rejected");
            previous = new byte[H + 36];
            Array.Copy(data, previous, previous.Length);
            Check(!EnemyChildAnimatorWire.Valid(previous, Revision), "compat325 D2 length rejected");
            Check(EnemyChildAnimatorWire.MaxRecords == 26 && H + 26 * EnemyChildAnimatorWire.RecordSize == 1152, "D2 full packet size");
            Check(BitConverter.ToSingle(data, H + 36) == -0.05f && BitConverter.ToSingle(data, H + 40) == 45f,
                "signed sprite height at +36 and actual emission at +40");
            Check(data[H + 36] == 0xcd && data[H + 37] == 0xcc && data[H + 38] == 0x4c && data[H + 39] == 0xbd
                && data[H + 40] == 0 && data[H + 41] == 0 && data[H + 42] == 0x34 && data[H + 43] == 0x42,
                "height and emission use little endian floats");
            foreach (float invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                foreach (int offset in new[] { 36, 40 })
                {
                    byte[] malformed = (byte[])data.Clone();
                    Array.Copy(BitConverter.GetBytes(invalid), 0, malformed, H + offset, 4);
                    Check(!EnemyChildAnimatorWire.Valid(malformed, Revision), "nonfinite visual float rejected at " + offset);
                }
            }
            EnemyChildAnimatorWire.Record precise = full;
            precise.clipFps = 7.123456f;
            Check(EnemyChildAnimatorWire.TryRead(Frame(precise), 0, out read) && read.clipFps == precise.clipFps, "normal float precision");
            precise.clipFps = float.NaN;
            Check(Frame(precise) == null, "nonfinite speed rejected");

            byte[] bare = Frame(Bare());
            Check(bare != null && EnemyChildAnimatorWire.Valid(bare, Revision), "visible-only record validates");
            Check(EnemyChildAnimatorWire.TryRead(bare, 0, out read) && Same(read, Bare()), "bare record round trip");

            // Header rejections.
            Check(!EnemyChildAnimatorWire.Valid(data, (byte)(Revision + 1)), "other revision rejected");
            Check(!EnemyChildAnimatorWire.Valid(Mutate(data, 0, 0), Revision), "bad magic rejected");
            Check(!EnemyChildAnimatorWire.Valid(Mutate(data, 4, 0xD1), Revision), "other message rejected");
            Check(!EnemyChildAnimatorWire.Valid(Mutate(data, 5, 0), Revision), "count 0 rejected");
            Check(!EnemyChildAnimatorWire.Valid(Mutate(data, 5, 2), Revision), "count beyond length rejected");
            Check(!EnemyChildAnimatorWire.Valid(Mutate(data, 7, 1), Revision), "header reserved byte rejected");
            byte[] longer = new byte[data.Length + 1];
            Array.Copy(data, longer, data.Length);
            Check(!EnemyChildAnimatorWire.Valid(longer, Revision), "trailing byte rejected");
            Check(!EnemyChildAnimatorWire.Valid(null, Revision), "null rejected");
            byte[] tooMany = new byte[H + EnemyChildAnimatorWire.RecordSize * (EnemyChildAnimatorWire.MaxRecords + 1)];
            Array.Copy(data, tooMany, H);
            tooMany[5] = (byte)(EnemyChildAnimatorWire.MaxRecords + 1);
            Check(!EnemyChildAnimatorWire.Valid(tooMany, Revision), "count above MaxRecords rejected");

            // Record rejections, by bytes.
            Check(EnemyChildAnimatorWire.Valid(Mutate(data, H + 15, 1), Revision), "playback generation is persistent state, not reserved");
            EnemyChildAnimatorWire.Record active = Bare();
            active.flags |= EnemyChildAnimatorWire.Active;
            Check(EnemyChildAnimatorWire.Valid(Frame(active), Revision), "active node bit6 validates");
            active.flags |= EnemyChildAnimatorWire.EmissiveOverride;
            Check(EnemyChildAnimatorWire.Valid(Frame(active), Revision), "bit7 preserves native emission material override even without clip");
            Check(!EnemyChildAnimatorWire.Valid(Mutate(data, H + 2, EnemyChildAnimatorWire.MaxSlots), Revision),
                "slot at MaxSlots rejected");
            byte[] noPath = (byte[])data.Clone();
            Array.Clear(noPath, H + 4, 4);
            Check(!EnemyChildAnimatorWire.Valid(noPath, Revision), "path hash 0 rejected");
            byte[] noSeq = (byte[])data.Clone();
            Array.Clear(noSeq, H + 28, 4);
            Check(!EnemyChildAnimatorWire.Valid(noSeq, Revision), "seq 0 rejected");
            byte[] noClipHash = (byte[])data.Clone();
            Array.Clear(noClipHash, H + 8, 4);
            Check(!EnemyChildAnimatorWire.Valid(noClipHash, Revision), "clip flag with clip hash 0 rejected");
            Check(!EnemyChildAnimatorWire.Valid(Mutate(bare, H + 14, 1), Revision), "frame without clip rejected");
            Check(!EnemyChildAnimatorWire.Valid(Mutate(bare, H + 12, 1), Revision), "clip index without clip rejected");
            Check(!EnemyChildAnimatorWire.Valid(Mutate(bare, H + 8, 1), Revision), "clip hash without clip rejected");
            Check(!EnemyChildAnimatorWire.Valid(Mutate(bare, H + 3,
                (byte)(EnemyChildAnimatorWire.Visible | EnemyChildAnimatorWire.Playing)), Revision),
                "playing without clip rejected");
            for (int at = 16; at < 28; at++)
                Check(!EnemyChildAnimatorWire.Valid(Mutate(bare, H + at, 1), Revision),
                    "transform byte +" + at + " without transform flag rejected");

            // Build refuses what Valid would refuse, and bad ranges.
            EnemyChildAnimatorWire.Record bad = Full();
            bad.seq = 0;
            Check(Frame(bad) == null, "build refuses seq 0");
            bad = Full();
            bad.slot = EnemyChildAnimatorWire.MaxSlots;
            Check(Frame(bad) == null, "build refuses an out-of-range slot");
            bad = Bare();
            bad.frame = 2;
            Check(Frame(bad) == null, "build refuses a frame without clip");
            EnemyChildAnimatorWire.Record[] many = new EnemyChildAnimatorWire.Record[EnemyChildAnimatorWire.MaxRecords + 1];
            for (int i = 0; i < many.Length; i++)
            {
                many[i] = Bare();
                many[i].id = (ushort)i;
                many[i].seq = (uint)(i + 1);
            }
            byte[] max = EnemyChildAnimatorWire.Build(many, 0, EnemyChildAnimatorWire.MaxRecords, Revision);
            Check(max != null && EnemyChildAnimatorWire.Valid(max, Revision)
                && max.Length <= WireProtocol.MaxInnerPayload, "a full frame builds and validates");
            Check(EnemyChildAnimatorWire.TryRead(max, EnemyChildAnimatorWire.MaxRecords - 1, out read)
                && read.id == EnemyChildAnimatorWire.MaxRecords - 1, "last record of a full frame reads back");
            Check(EnemyChildAnimatorWire.Build(many, 0, EnemyChildAnimatorWire.MaxRecords + 1, Revision) == null,
                "build refuses more than MaxRecords");
            Check(EnemyChildAnimatorWire.Build(many, 1, EnemyChildAnimatorWire.MaxRecords + 1, Revision) == null,
                "build refuses a range past the array");
            Check(EnemyChildAnimatorWire.Build(many, 0, 0, Revision) == null, "build refuses an empty frame");
            Check(EnemyChildAnimatorWire.Build(null, 0, 1, Revision) == null, "build refuses null");
            Check(!EnemyChildAnimatorWire.TryRead(data, 1, out read), "reading past the last record fails");

            // Quantization.
            Check(EnemyChildAnimatorWire.QuantizePosition(1.5f) == 24
                && EnemyChildAnimatorWire.DequantizePosition(24) == 1.5f, "position is 1/16 unit");
            Check(EnemyChildAnimatorWire.QuantizePosition(-0.03125f) == -1, "position rounds half away from zero");
            Check(EnemyChildAnimatorWire.QuantizePosition(1e9f) == short.MaxValue
                && EnemyChildAnimatorWire.QuantizePosition(-1e9f) == short.MinValue, "position clamps");
            Check(EnemyChildAnimatorWire.QuantizePosition(float.NaN) == 0, "NaN position is 0");
            Check(EnemyChildAnimatorWire.QuantizeScale(-1f) == -1000
                && EnemyChildAnimatorWire.DequantizeScale(-1000) == -1f, "negative scale keeps its sign");
            Check(EnemyChildAnimatorWire.QuantizeRotation(190f) == -17000, "rotation folds above 180");
            Check(EnemyChildAnimatorWire.QuantizeRotation(-190f) == 17000, "rotation folds below -180");
            Check(EnemyChildAnimatorWire.QuantizeRotation(360f) == 0, "full turn folds to 0");
            Check(EnemyChildAnimatorWire.QuantizeRotation(180f) == 18000
                && EnemyChildAnimatorWire.QuantizeRotation(-180f) == 18000, "the half turn has one encoding");
            Check(EnemyChildAnimatorWire.QuantizeRotation(float.PositiveInfinity) == 0, "infinite rotation is 0");
            Check(Math.Abs(EnemyChildAnimatorWire.DequantizeRotation(-4550) + 45.5f) < 1e-4f, "rotation is 1/100 degree");

            // seq ordering, including wraparound.
            Check(EnemyChildAnimatorWire.IsNewer(2u, 1u) && !EnemyChildAnimatorWire.IsNewer(1u, 2u), "newer seq");
            Check(!EnemyChildAnimatorWire.IsNewer(5u, 5u), "equal seq is not newer");
            Check(EnemyChildAnimatorWire.IsNewer(1u, 0xFFFFFFFFu), "seq wraps");
            Check(!EnemyChildAnimatorWire.IsNewer(0xFFFFFFFFu, 1u), "pre-wrap seq is older");

            CheckPacketAllocation(many, 1);
            CheckPacketAllocation(many, EnemyChildAnimatorWire.MaxRecords);
            Console.WriteLine("ENEMY_CHILD_ANIMATOR_WIRE PASS checks=" + checks);
            return 0;
        }
        catch (Exception e)
        {
            Console.WriteLine(e.Message + " after " + checks + " checks");
            return 1;
        }
    }
}
