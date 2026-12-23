using System;
using EtgMultiplayer;

public static class BossChildrenWireTests
{
    private static int checks;
    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) throw new Exception(name);
    }

    private static byte[] Packet(int count)
    {
        return Packet(count, 1, 0, 0);
    }

    private static byte[] Packet(int count, uint sequence, ushort boss, int marker)
    {
        byte[] p = new byte[BossChildrenWire.HeaderSize + count * BossChildrenWire.RecordSize];
        Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), p, 4);
        p[4] = BossChildrenWire.MsgBossChildren; p[5] = (byte)count; p[6] = (byte)count;
        p[7] = WireProtocol.Revision;
        Array.Copy(BitConverter.GetBytes(sequence), 0, p, 8, 4);
        Array.Copy(BitConverter.GetBytes(boss), 0, p, 12, 2);
        p[15] = (byte)Math.Max(1, (count + BossChildrenWire.PartsPerPacket - 1)
            / BossChildrenWire.PartsPerPacket);
        for (int i = 0; i < count; i++)
        {
            int at = BossChildrenWire.HeaderSize + i * BossChildrenWire.RecordSize;
            Array.Copy(BitConverter.GetBytes((uint)i), 0, p, at, 4);
            Array.Copy(BitConverter.GetBytes((float)marker), 0, p, at + 12, 4);
        }
        return p;
    }

    private static bool Valid(byte[] p) { return BossChildrenWire.Valid(p, WireProtocol.Revision); }

    private static void CheckFrame(byte[] actual, byte[] expected, string name)
    {
        Check(actual != null && actual.Length == expected.Length, name);
        Check(BossChildrenWire.ValidPayload(actual, WireProtocol.Revision)
            && BitConverter.ToUInt32(actual, 8) == BitConverter.ToUInt32(expected, 8)
            && BitConverter.ToUInt16(actual, 12) == BitConverter.ToUInt16(expected, 12)
            && actual[5] == expected[5] && actual[6] == expected[6], name + " frame identity/count");
        for (int i = 0; i < expected[6]; i++)
        {
            int at = BossChildrenWire.HeaderSize + i * BossChildrenWire.RecordSize;
            Check(BitConverter.ToUInt32(actual, at) == BitConverter.ToUInt32(expected, at)
                && BitConverter.ToSingle(actual, at + 12) == BitConverter.ToSingle(expected, at + 12),
                name + " unmixed record " + i);
        }
        int tail = BossChildrenWire.HeaderSize + expected[6] * BossChildrenWire.RecordSize;
        for (int at = tail; at < expected.Length; at += 4)
            Check(BitConverter.ToSingle(actual, at) == BitConverter.ToSingle(expected, at), name + " override component");
    }

    private static void CheckPending(BossChildrenWire.Assembler assembler, int expected, string name)
    {
        System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance
            | System.Reflection.BindingFlags.NonPublic;
        System.Reflection.FieldInfo newest = assembler.GetType().GetField("newest", flags);
        System.Reflection.FieldInfo older = assembler.GetType().GetField("older", flags);
        Check(newest != null && older != null, "two-slot storage visible to fixture");
        int count = (newest.GetValue(assembler) == null ? 0 : 1)
            + (older.GetValue(assembler) == null ? 0 : 1);
        Check(count == expected && count <= 2, name);
    }

    public static int Main(string[] args)
    {
        try
        {
            Run(args.Length == 1 && args[0] == "--single-pending-baseline");
            Console.WriteLine("BOSS_CHILDREN_WIRE PASS checks=" + checks);
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("BOSS_CHILDREN_WIRE FAIL " + error.Message);
            return 1;
        }
    }

    private static void Run(bool singlePendingBaseline)
    {
        Check(!Valid(null), "null");
        Check(!Valid(new byte[15]), "short");
        for (int i = 0; i <= BossChildrenWire.MaxParts; i++)
        {
            byte[][] chunks = BossChildrenWire.Split(Packet(i));
            BossChildrenWire.Assembler assembler = new BossChildrenWire.Assembler();
            byte[] complete = null;
            for (int n = chunks.Length - 1; n >= 0; n--)
            {
                Check(Valid(chunks[n]), "count/chunk " + i + "/" + n);
                Check(chunks[n].Length + WireProtocol.EnvelopeSize <= WireProtocol.DatagramBudget, "MTU");
                byte[] accepted = assembler.Accept(chunks[n], WireProtocol.Revision);
                if (n > 0) Check(accepted == null, "partial frame invisible");
                else complete = accepted;
            }
            Check(complete != null && complete[6] == i, "atomic complete");
            Check(assembler.Accept(chunks[0], WireProtocol.Revision) == null, "replay");
        }
        foreach (int offset in new int[] { 0, 4, 7 })
        {
            byte[] p = BossChildrenWire.Split(Packet(1))[0]; p[offset]++;
            Check(!Valid(p), "header/reserved " + offset);
        }
        byte[] data = BossChildrenWire.Split(Packet(1))[0]; data[15] = 0;
        Check(!Valid(data), "missing chunk count");
        byte[] badMaterialFlag = BossChildrenWire.Split(Packet(1))[0]; badMaterialFlag[27] = 4;
        Check(!Valid(badMaterialFlag), "unknown material flags");
        data = BossChildrenWire.Split(Packet(1))[0]; data[26] = 16;
        Check(!Valid(data), "unknown flags");
        data = BossChildrenWire.Split(Packet(1))[0]; data[8] = 0;
        Check(!Valid(data), "zero sequence");
        data = BossChildrenWire.Split(Packet(2))[0]; data[16 + BossChildrenWire.RecordSize] = 0;
        Check(!Valid(data), "duplicate paths");
        data = BossChildrenWire.Split(Packet(1))[0]; data[6] = 2;
        Check(!Valid(data), "truncated");
        data = BossChildrenWire.Split(Packet(1))[0];
        data[60] = 1;
        Check(!Valid(data), "material fields without material flag");
        data = BossChildrenWire.Split(Packet(1))[0];
        data[27] = BossChildrenWire.CrackMaterial;
        Array.Copy(BitConverter.GetBytes(1f), 0, data, 16 + 48, 4);
        Array.Copy(BitConverter.GetBytes(50000f), 0, data, 16 + 52, 4);
        Check(Valid(data), "native char and death emission limits");
        foreach (int offset in new int[] { 48, 52, 56, 60, 64, 68 })
            foreach (float bad in new float[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity,
                -0.01f, offset == 48 ? 1.01f : 50001f })
            {
                byte[] invalid = (byte[])data.Clone();
                Array.Copy(BitConverter.GetBytes(bad), 0, invalid, 16 + offset, 4);
                Check(!Valid(invalid), "invalid material " + offset);
            }
        data = BossChildrenWire.Split(Packet(1))[0];
        byte[] withOverride = new byte[data.Length + BossChildrenWire.OverrideColorSize];
        Array.Copy(data, withOverride, data.Length);
        Array.Copy(BitConverter.GetBytes(1f), 0, withOverride, data.Length, 4);
        Array.Copy(BitConverter.GetBytes(1f), 0, withOverride, data.Length + 4, 4);
        Array.Copy(BitConverter.GetBytes(1f), 0, withOverride, data.Length + 8, 4);
        Array.Copy(BitConverter.GetBytes(0.25f), 0, withOverride, data.Length + 12, 4);
        Check(Valid(withOverride), "override color appended payload");
        byte[] missingOverride = new byte[withOverride.Length - 4];
        Array.Copy(withOverride, missingOverride, missingOverride.Length);
        Check(!Valid(missingOverride), "truncated override payload");
        byte[] trailingOverride = new byte[withOverride.Length + 4];
        Array.Copy(withOverride, trailingOverride, withOverride.Length);
        Check(!Valid(trailingOverride), "trailing override payload");
        byte[][] overrideChunks = BossChildrenWire.Split(withOverride);
        BossChildrenWire.Assembler overrideAssembler = new BossChildrenWire.Assembler();
        byte[] overrideComplete = null;
        for (int i = 0; i < overrideChunks.Length; i++)
        {
            Check(Valid(overrideChunks[i]), "override chunk valid " + i);
            overrideComplete = overrideAssembler.Accept(overrideChunks[i], WireProtocol.Revision);
        }
        Check(overrideComplete != null && overrideComplete.Length == withOverride.Length
            && BitConverter.ToSingle(overrideComplete, overrideComplete.Length - 16) == 1f
            && BitConverter.ToSingle(overrideComplete, overrideComplete.Length - 4) == 0.25f,
            "override color survives split and assembly");
        foreach (float bad in new float[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity,
            -0.01f, 1.01f })
        {
            byte[] invalid = (byte[])withOverride.Clone();
            Array.Copy(BitConverter.GetBytes(bad), 0, invalid, invalid.Length - 4, 4);
            Check(!Valid(invalid), "invalid override alpha " + bad);
        }
        byte[] largeFrame = Packet(32);
        byte[] largeOverride = new byte[largeFrame.Length + BossChildrenWire.OverrideColorSize];
        Array.Copy(largeFrame, largeOverride, largeFrame.Length);
        Array.Copy(BitConverter.GetBytes(1f), 0, largeOverride, largeFrame.Length, 4);
        Array.Copy(BitConverter.GetBytes(1f), 0, largeOverride, largeFrame.Length + 4, 4);
        Array.Copy(BitConverter.GetBytes(1f), 0, largeOverride, largeFrame.Length + 8, 4);
        Array.Copy(BitConverter.GetBytes(0.25f), 0, largeOverride, largeFrame.Length + 12, 4);
        Check(BossChildrenWire.ValidPayload(largeOverride, WireProtocol.Revision),
            "large decoded override payload valid");
        Check(!Valid(largeOverride), "large decoded payload is not a datagram");
        byte[][] largeChunks = BossChildrenWire.Split(largeOverride);
        Check(largeChunks.Length == 3, "large override split");
        byte[] earlyTail = new byte[largeChunks[0].Length + BossChildrenWire.OverrideColorSize];
        Array.Copy(largeChunks[0], earlyTail, largeChunks[0].Length);
        Check(!Valid(earlyTail), "override tail is forbidden on a non-final fragment");
        BossChildrenWire.Assembler largeAssembler = new BossChildrenWire.Assembler();
        byte[] largeComplete = null;
        for (int i = largeChunks.Length - 1; i >= 0; i--)
        {
            Check(Valid(largeChunks[i]), "large override chunk valid " + i);
            largeComplete = largeAssembler.Accept(largeChunks[i], WireProtocol.Revision);
        }
        Check(largeComplete != null && largeComplete[5] == 32 && largeComplete[6] == 32
            && largeComplete.Length == largeOverride.Length
            && BitConverter.ToSingle(largeComplete, largeComplete.Length - 16) == 1f
            && BitConverter.ToSingle(largeComplete, largeComplete.Length - 4) == 0.25f,
            "large override survives fragment assembly");
        byte[] end = new byte[BossChildrenWire.HeaderSize];
        Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), end, 4);
        end[4] = BossChildrenWire.MsgBossChildren; end[7] = WireProtocol.Revision; end[8] = 9;
        end[15] = 1;
        BossChildrenWire.Assembler endAssembler = new BossChildrenWire.Assembler();
        Check(endAssembler.Accept(end, WireProtocol.Revision) != null, "empty terminal frame accepted");
        byte[][] endChunks = BossChildrenWire.Split(end);
        Check(endChunks.Length == 1 && endChunks[0].Length == BossChildrenWire.HeaderSize,
            "empty terminal split");
        data[7] = (byte)(WireProtocol.Revision - 1);
        Check(!Valid(data), "old revision refused");
        foreach (float bad in new float[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 10001f })
            for (int offset = 28; offset <= 52; offset += 4)
            {
                data = BossChildrenWire.Split(Packet(1))[0]; Array.Copy(BitConverter.GetBytes(bad), 0, data, offset, 4);
                Check(!Valid(data), "invalid pose " + offset);
            }
        Check(BossChildrenWire.IsNewer(1, 0), "first");
        Check(!BossChildrenWire.IsNewer(0, 0), "zero");
        Check(!BossChildrenWire.IsNewer(10, 10), "duplicate");
        Check(!BossChildrenWire.IsNewer(9, 10), "reordered");
        Check(BossChildrenWire.IsNewer(1, uint.MaxValue), "wrap");
        Check(!BossChildrenWire.IsNewer(uint.MaxValue, 1), "old before wrap");
        Check(BossChildrenWire.Key("seat[0]/King Sprite[0]/#0")
            != BossChildrenWire.Key("seat[0]/King Sprite[1]/#0"), "sibling identity");
        Check(WireProtocol.ScopeOf(BossChildrenWire.MsgBossChildren) == WireProtocol.ScopeFloor, "floor scoped");
        BossChildrenWire.Assembler pending = new BossChildrenWire.Assembler();
        byte[] oldFrame = Packet(28, 1, 7, 1);
        byte[][] old = BossChildrenWire.Split(oldFrame);
        byte[] newerFrame = Packet(28, 2, 7, 2);
        byte[][] newer = BossChildrenWire.Split(newerFrame);
        Check(pending.Accept(old[0], WireProtocol.Revision) == null, "lost tail");
        Check(pending.Accept(newer[1], WireProtocol.Revision) == null, "newer tail");
        byte[] oldComplete = pending.Accept(old[1], WireProtocol.Revision);
        // Only the former single-pending assertion changes for the base negative control.
        // Old completion is allowed now, but its records must not come from the newer frame.
        if (singlePendingBaseline) Check(oldComplete == null, "base single-pending old cannot finish new frame");
        else CheckFrame(oldComplete, oldFrame, "retained old completes independently");
        CheckFrame(pending.Accept(newer[0], WireProtocol.Revision), newerFrame, "new frame completes");
        pending = new BossChildrenWire.Assembler();
        Array.Clear(old[1], 16, 4);
        Check(pending.Accept(old[0], WireProtocol.Revision) == null, "duplicate key first chunk");
        Check(pending.Accept(old[1], WireProtocol.Revision) == null, "cross-chunk duplicate key refused");
        Console.WriteLine("BOSS_CHILDREN_WIRE VALIDATION PASS checks=" + checks
            + " singlePendingBaseline=" + singlePendingBaseline);
        OverlapTrace();
        ReverseOverlap();
        EvictionAndRecovery();
        CompletionAndTerminal();
        WrapAndSharedCounter();
        InvalidOverlap();
    }

    private static void OverlapTrace()
    {
        const int snapshots = 120;
        BossChildrenWire.Assembler assembler = new BossChildrenWire.Assembler();
        byte[][][] packets = new byte[snapshots + 1][][];
        byte[][] frames = new byte[snapshots + 1][];
        for (int i = 0; i <= snapshots; i++)
        {
            frames[i] = Packet(16, (uint)(100 + i), 7, i + 1);
            packets[i] = BossChildrenWire.Split(frames[i]);
            Check(packets[i].Length == 2, "16 parts form two chunks");
        }
        Console.WriteLine("BOSS_CHILDREN_WIRE TRACE 16parts N.0@0 N+1.0@50 N.1@60 period=50ms tailDelay=60ms snapshots="
            + snapshots);
        Check(assembler.Accept(packets[0][0], WireProtocol.Revision) == null, "trace first chunk at 0ms");
        for (int i = 0; i < snapshots; i++)
        {
            Check(assembler.Accept(packets[i + 1][0], WireProtocol.Revision) == null,
                "trace next first chunk at " + ((i + 1) * 50) + "ms");
            CheckFrame(assembler.Accept(packets[i][1], WireProtocol.Revision), frames[i],
                "50/60ms overlap completes frame " + i + " at " + (i * 50 + 60) + "ms");
            CheckPending(assembler, 1, "trace keeps only unfinished newer frame");
        }
        Console.WriteLine("BOSS_CHILDREN_WIRE TRACE COMPLETE published=" + snapshots);
        CheckFrame(assembler.Accept(packets[snapshots][1], WireProtocol.Revision), frames[snapshots],
            "trace final tail drains last pending frame");
        CheckPending(assembler, 0, "trace drained");
    }

    private static void ReverseOverlap()
    {
        BossChildrenWire.Assembler assembler = new BossChildrenWire.Assembler();
        byte[] oldFrame = Packet(64, 300, 7, 30);
        byte[] newFrame = Packet(64, 310, 7, 31);
        byte[][] old = BossChildrenWire.Split(oldFrame);
        byte[][] newer = BossChildrenWire.Split(newFrame);
        Check(old.Length == 5, "64 parts form five chunks");
        Check(assembler.Accept(old[4], WireProtocol.Revision) == null, "old last chunk first");
        Check(assembler.Accept(newer[4], WireProtocol.Revision) == null, "new last chunk first");
        for (int i = 3; i >= 0; i--)
        {
            Check(assembler.Accept(old[i + 1], WireProtocol.Revision) == null, "duplicate old reverse chunk");
            Check(assembler.Accept(newer[i + 1], WireProtocol.Revision) == null, "duplicate new reverse chunk");
            byte[] oldResult = assembler.Accept(old[i], WireProtocol.Revision);
            byte[] newResult = assembler.Accept(newer[i], WireProtocol.Revision);
            if (i > 0)
            {
                Check(oldResult == null && newResult == null, "reverse overlap partial invisible");
                CheckPending(assembler, 2, "two reverse pending frames");
            }
            else
            {
                CheckFrame(oldResult, oldFrame, "old reverse completes");
                CheckFrame(newResult, newFrame, "new reverse completes without regression");
            }
        }
        Check(assembler.Accept(old[0], WireProtocol.Revision) == null, "reverse old replay refused");
        CheckPending(assembler, 0, "reverse completion clears slots");
    }

    private static void EvictionAndRecovery()
    {
        BossChildrenWire.Assembler assembler = new BossChildrenWire.Assembler();
        byte[] first = Packet(16, 400, 7, 40);
        byte[] second = Packet(16, 410, 7, 41);
        byte[] third = Packet(16, 430, 7, 43);
        byte[][] a = BossChildrenWire.Split(first);
        byte[][] b = BossChildrenWire.Split(second);
        byte[][] c = BossChildrenWire.Split(third);
        Check(assembler.Accept(a[0], WireProtocol.Revision) == null, "eviction first pending");
        Check(assembler.Accept(b[0], WireProtocol.Revision) == null, "eviction second pending");
        Check(assembler.Accept(c[0], WireProtocol.Revision) == null, "third sequence evicts oldest");
        CheckPending(assembler, 2, "third sequence retains two slots");
        Check(assembler.Accept(a[1], WireProtocol.Revision) == null, "evicted old tail cannot displace retained frames");
        Check(assembler.Accept(a[0], WireProtocol.Revision) == null, "evicted old first cannot displace retained frames");
        CheckFrame(assembler.Accept(b[1], WireProtocol.Revision), second, "retained middle completes below newest");
        CheckPending(assembler, 1, "middle completion retains newest");
        CheckFrame(assembler.Accept(c[1], WireProtocol.Revision), third, "newest survives old rejected chunks");
        CheckPending(assembler, 0, "eviction recovery clears completed slots");

        assembler = new BossChildrenWire.Assembler();
        for (int i = 0; i < 200; i++)
        {
            byte[][] missing = BossChildrenWire.Split(Packet(64, (uint)(500 + i * 7), 7, i));
            Check(assembler.Accept(missing[0], WireProtocol.Revision) == null, "permanently missing tail");
            CheckPending(assembler, i == 0 ? 1 : 2, "missing traffic remains bounded");
        }
        byte[] recovered = Packet(15, 2000, 7, 99);
        CheckFrame(assembler.Accept(BossChildrenWire.Split(recovered)[0], WireProtocol.Revision), recovered,
            "complete new frame skips missing older frames");
        CheckPending(assembler, 0, "recovery discards obsolete incomplete frames");

        assembler = new BossChildrenWire.Assembler();
        Check(assembler.Accept(c[0], WireProtocol.Revision) == null, "newest observed before older");
        Check(assembler.Accept(b[1], WireProtocol.Revision) == null, "older observed second");
        Check(assembler.Accept(a[0], WireProtocol.Revision) == null, "third but oldest observation is refused");
        CheckFrame(assembler.Accept(b[0], WireProtocol.Revision), second, "older second observation can complete");
        CheckFrame(assembler.Accept(c[1], WireProtocol.Revision), third, "newest is not evicted by old observation");
    }

    private static void CompletionAndTerminal()
    {
        BossChildrenWire.Assembler assembler = new BossChildrenWire.Assembler();
        byte[] first = Packet(16, 2200, 7, 22);
        byte[] newer = Packet(16, 2300, 7, 23);
        byte[][] a = BossChildrenWire.Split(first);
        byte[][] b = BossChildrenWire.Split(newer);
        Check(assembler.Accept(a[0], WireProtocol.Revision) == null, "new first publication old pending");
        Check(assembler.Accept(b[0], WireProtocol.Revision) == null, "new first publication newest pending");
        CheckFrame(assembler.Accept(b[1], WireProtocol.Revision), newer, "new complete bypasses old missing chunk");
        Check(assembler.Accept(a[1], WireProtocol.Revision) == null, "old cannot regress a newer published frame");
        CheckPending(assembler, 0, "new publication clears both obsolete slots");
        byte[] active = Packet(16, 2400, 7, 24);
        byte[][] activeChunks = BossChildrenWire.Split(active);
        Check(assembler.Accept(activeChunks[0], WireProtocol.Revision) == null, "active before terminal pending");
        byte[] end = Packet(0, 2500, 7, 0);
        CheckFrame(assembler.Accept(BossChildrenWire.Split(end)[0], WireProtocol.Revision), end, "zero-part terminal bypasses missing frame");
        Check(assembler.Accept(activeChunks[1], WireProtocol.Revision) == null, "delayed active tail cannot undo terminal");
        CheckPending(assembler, 0, "terminal clears obsolete slots");
    }

    private static void WrapAndSharedCounter()
    {
        BossChildrenWire.Assembler wrapped = new BossChildrenWire.Assembler();
        byte[] before = Packet(16, uint.MaxValue - 2, 7, 70);
        byte[] after = Packet(16, 3, 7, 71);
        byte[][] a = BossChildrenWire.Split(before);
        byte[][] b = BossChildrenWire.Split(after);
        Check(wrapped.Accept(a[0], WireProtocol.Revision) == null, "pre-wrap pending");
        Check(wrapped.Accept(b[0], WireProtocol.Revision) == null, "post-wrap pending");
        CheckFrame(wrapped.Accept(a[1], WireProtocol.Revision), before, "retained pre-wrap completes");
        CheckFrame(wrapped.Accept(b[1], WireProtocol.Revision), after, "post-wrap completes");
        Check(wrapped.Accept(a[1], WireProtocol.Revision) == null, "pre-wrap replay cannot regress");
        CheckPending(wrapped, 0, "wrap clears applied slots");

        wrapped = new BossChildrenWire.Assembler();
        Check(wrapped.Accept(b[1], WireProtocol.Revision) == null, "post-wrap observed first");
        Check(wrapped.Accept(a[1], WireProtocol.Revision) == null, "pre-wrap observed second");
        CheckFrame(wrapped.Accept(a[0], WireProtocol.Revision), before, "older pre-wrap second observation completes");
        CheckFrame(wrapped.Accept(b[0], WireProtocol.Revision), after, "newer post-wrap retained");

        BossChildrenWire.Assembler bossA = new BossChildrenWire.Assembler();
        BossChildrenWire.Assembler bossB = new BossChildrenWire.Assembler();
        byte[] aOld = Packet(16, 3000, 7, 31);
        byte[] bOld = Packet(16, 3001, 8, 81);
        byte[] aNew = Packet(16, 3010, 7, 32);
        byte[] bNew = Packet(16, 3027, 8, 82);
        byte[][] ao = BossChildrenWire.Split(aOld);
        byte[][] bo = BossChildrenWire.Split(bOld);
        byte[][] an = BossChildrenWire.Split(aNew);
        byte[][] bn = BossChildrenWire.Split(bNew);
        Check(bossA.Accept(ao[0], WireProtocol.Revision) == null, "shared counter A old");
        Check(bossB.Accept(bo[0], WireProtocol.Revision) == null, "shared counter B old");
        Check(bossA.Accept(an[0], WireProtocol.Revision) == null, "shared counter A newer gap");
        Check(bossB.Accept(bn[0], WireProtocol.Revision) == null, "shared counter B newer gap");
        CheckFrame(bossA.Accept(ao[1], WireProtocol.Revision), aOld, "shared counter A old completes");
        CheckFrame(bossB.Accept(bo[1], WireProtocol.Revision), bOld, "shared counter B old completes independently");
        CheckFrame(bossB.Accept(bn[1], WireProtocol.Revision), bNew, "shared counter B new completes");
        CheckFrame(bossA.Accept(an[1], WireProtocol.Revision), aNew, "shared counter A new completes independently");
        CheckPending(bossA, 0, "A assembly drained");
        CheckPending(bossB, 0, "B assembly drained");
    }

    private static void InvalidOverlap()
    {
        BossChildrenWire.Assembler assembler = new BossChildrenWire.Assembler();
        byte[] invalidFrame = Packet(16, 4000, 7, 40);
        byte[] goodFrame = Packet(16, 4001, 7, 41);
        byte[][] invalid = BossChildrenWire.Split(invalidFrame);
        byte[][] good = BossChildrenWire.Split(goodFrame);
        Array.Clear(invalid[1], BossChildrenWire.HeaderSize, 4);
        Check(assembler.Accept(invalid[0], WireProtocol.Revision) == null, "invalid older first");
        Check(assembler.Accept(good[0], WireProtocol.Revision) == null, "valid newer first");
        Check(assembler.Accept(invalid[1], WireProtocol.Revision) == null, "overlap cross-chunk duplicate refuses publication");
        CheckFrame(assembler.Accept(good[1], WireProtocol.Revision), goodFrame, "invalid older frame does not block valid newer");
        CheckPending(assembler, 0, "valid publication discards invalid older");

        byte[] baseFrame = Packet(16, 4010, 7, 42);
        byte[] overrideFrame = new byte[baseFrame.Length + BossChildrenWire.OverrideColorSize];
        Array.Copy(baseFrame, overrideFrame, baseFrame.Length);
        for (int i = 0; i < 4; i++)
            Array.Copy(BitConverter.GetBytes(i == 3 ? 0.25f : 1f), 0, overrideFrame, baseFrame.Length + i * 4, 4);
        byte[][] colored = BossChildrenWire.Split(overrideFrame);
        byte[] earlyTail = new byte[colored[0].Length + BossChildrenWire.OverrideColorSize];
        Array.Copy(colored[0], earlyTail, colored[0].Length);
        Check(assembler.Accept(earlyTail, WireProtocol.Revision) == null, "overlap early override tail refused");
        byte[] zeroSequence = (byte[])colored[0].Clone();
        Array.Clear(zeroSequence, 8, 4);
        Check(assembler.Accept(zeroSequence, WireProtocol.Revision) == null, "overlap zero sequence refused before admission");
        CheckPending(assembler, 0, "invalid packets do not occupy slots");
        Check(assembler.Accept(colored[1], WireProtocol.Revision) == null, "override final fragment first");
        byte[] laterFrame = Packet(16, 4020, 7, 43);
        byte[][] later = BossChildrenWire.Split(laterFrame);
        Check(assembler.Accept(later[0], WireProtocol.Revision) == null, "newer while override pending");
        CheckFrame(assembler.Accept(colored[0], WireProtocol.Revision), overrideFrame, "older override tail survives overlap");
        CheckFrame(assembler.Accept(later[1], WireProtocol.Revision), laterFrame, "newer frame has no inherited override tail");
    }
}
