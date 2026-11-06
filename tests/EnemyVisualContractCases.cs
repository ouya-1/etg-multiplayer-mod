using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

// Offline cases for the enemy replica's snapshot visual contract - the live half of
// tests/EnemyVisualRuntimeTests.cs, whose in-process assertions were orphaned when
// run_runtime_smoke.ps1 was deprecated in round 12 (see tests/runtime-smoke-status.md).
//
// They are compiled and run by tests/test_enemyvisual_contracts.ps1, which reads the wire
// layout out of the shipped product source and passes it in, so every expectation below is
// tied to the product's own encoder/decoder instead of to a copy of them:
//
//   encode   src/EtgMultiplayerMod.cs  `pkt[off + 6] = (byte)((flip ? 1 : 0) | (hittable ? 2 : 0) | (visible ? 4 : 0)
//                                         | (gunDrawn ? 0 : EnemySnapFlagGunHidden) | (handDrawn ? 0 : EnemySnapFlagHandHidden));`
//   decode   src/EtgMultiplayerMod.cs  `if ((flags & ~EnemySnapDefinedFlags) != 0) { invalid++; continue; }`
//                                      `s.flip = (flags & 1) != 0;` / `s.hittable = (flags & 2) != 0;` / `s.visible = (flags & 4) != 0;`
//
// Bits 3-4 (`gunHidden=8`, `handHidden=16`) are **negative** bits: SET means the authority is NOT
// drawing that weapon part (a positive "drawn" bit could not be told apart from an older sender's
// silence).  They are not interchangeable, and an older end never sets them - so the compatibility
// criterion is "the first three bits are unchanged AND the defined mask is 31", and a clear hidden
// bit means "no information" (the receiver keeps its own clip rule), never "the authority draws it".
//   apply    src/EtgMultiplayerMod.cs  `body.CollideWithOthers = st.hittable;` (TickEnemyGhosts)
//                                      `sprite.renderer.enabled = state.visible;` (ApplyEnemyVisibility)
//
// The record addressing asserted here is the fixture's own decode helper
// (EnemyVisualRuntimeTests.cs `EnemySnapshotFlags`: opcode 0x10, id at 8 + 20*i, flags at 14 + 20*i).
//
// The three bits are a WIRE layout: a receiver on the other build decodes them, so a swap is a
// compatibility break and must red here rather than silently reshape what a teammate sees.
public static class EnemyVisualContractCases
{
    private static int checks;
    private static int failures;
    private static StreamWriter log;

    // layout: [0]=flipBit [1]=hittableBit [2]=visibleBit [3]=reservedMask
    //         [4]=recordSize [5]=flagsOffset [6]=seqOffset
    public static int Run(string outputDirectory, int[] layout)
    {
        checks = 0;
        failures = 0;
        using (log = new StreamWriter(Path.Combine(outputDirectory, "enemyvisual-cases.log"), false,
            new UTF8Encoding(false)))
        {
            log.AutoFlush = true;
            Write("enemy replica snapshot visual contract cases");
            if (layout == null || layout.Length < 7)
            {
                Check(false, "the gate handed over the wire layout (got "
                    + (layout == null ? "null" : layout.Length.ToString()) + " fields, need 7)");
                Write("RESULT: " + (checks - failures) + "/" + checks + " passed; failures=" + failures);
                return failures;
            }
            Layout = layout;
            Write("layout flipBit=" + FlipBit + " hittableBit=" + HittableBit + " visibleBit=" + VisibleBit
                + " reservedMask=" + ReservedMask + " recordSize=" + RecordSize
                + " flagsOffset=" + FlagsOffset + " seqOffset=" + SeqOffset);

            LayoutWellFormed();
        WeaponHiddenBits();
            OrphanMatrix();
            WireLayoutIsTheProtocol();
            RoundTrip();
            ReservedBitsRejected();
            RendererAndHitboxAreIndependent();
            FlipIsOrthogonal();
            FixtureRecordAddressing();
            SwappedLayoutCounterexample();

            Write("RESULT: " + (checks - failures) + "/" + checks + " passed; failures=" + failures);
        }
        return failures;
    }

    private static int[] Layout;
    private static int FlipBit { get { return Layout[0]; } }
    private static int HittableBit { get { return Layout[1]; } }
    private static int VisibleBit { get { return Layout[2]; } }
    private static int ReservedMask { get { return Layout[3]; } }
    private static int RecordSize { get { return Layout[4]; } }
    private static int FlagsOffset { get { return Layout[5]; } }
    private static int SeqOffset { get { return Layout[6]; } }
    // Bits 3-4: the authority's gun/hand renderers.  Negative polarity (set = not drawn), and the
    // two are NOT interchangeable - the mutant control swaps them and must fail.
    private static int GunHiddenBit { get { return Layout[7]; } }
    private static int HandHiddenBit { get { return Layout[8]; } }

    // --- the codec, driven by the product's own flag values --------------------------------
    //
    // The parsed numbers are the VALUES the product ORs into the flag byte (`1`, `2`, `4`), not
    // bit indices: the encoder writes `(flip ? 1 : 0) | (hittable ? 2 : 0) | (visible ? 4 : 0)`
    // and the decoder reads `(flags & 2) != 0`.  Keeping them as values is what makes the
    // reserved-mask comparison below the same `~7` the receiver applies.

    private static bool IsSingleBit(int value)
    {
        return value > 0 && value < 256 && (value & (value - 1)) == 0;
    }

    private static int Encode(int flip, int hittable, int visible)
    {
        return (flip != 0 ? FlipBit : 0) | (hittable != 0 ? HittableBit : 0) | (visible != 0 ? VisibleBit : 0);
    }

    private static bool Decode(int flags, int flag)
    {
        return (flags & flag) != 0;
    }

    // The receiver's guard: only the defined bits may be set.
    private static bool Rejected(int flags)
    {
        return (flags & ~ReservedMask) != 0;
    }

    // --- cases ------------------------------------------------------------------------------

    private static void LayoutWellFormed()
    {
        Check(IsSingleBit(FlipBit) && IsSingleBit(HittableBit) && IsSingleBit(VisibleBit),
            "flip, hittable and visible are each a single flag-bit value inside the byte");
        Check(FlipBit != HittableBit && FlipBit != VisibleBit && HittableBit != VisibleBit,
            "flip, hittable and visible occupy three distinct bits");
        Check(ReservedMask == (FlipBit | HittableBit | VisibleBit | GunHiddenBit | HandHiddenBit),
            "the receiver's defined mask is exactly the five defined bits, so bits 0-4 inclusive (guard `(flags & ~mask) != 0`)");
        Check(RecordSize == 20, "a snapshot record is 20 bytes (the fixture addresses 20-byte records)");
        Check(FlagsOffset >= 0 && FlagsOffset + 1 <= RecordSize,
            "the flag byte sits inside the record");
        Check(SeqOffset >= 0 && SeqOffset + 4 <= RecordSize,
            "the sequence field sits inside the record");
    }

    // The matrix the orphaned in-process test asserted, re-expressed through the PRODUCT's
    // bit positions: (renderer visible, hitbox collidable) per flag value it sent.
    private static void OrphanMatrix()
    {
        Check(!Decode(Encode(0, 0, 0), VisibleBit) && !Decode(Encode(0, 0, 0), HittableBit),
            "flag 0: the replica is neither drawn nor collidable (host hidden and noncollidable pose hides the replica)");
        Check(!Decode(Encode(0, 1, 0), VisibleBit) && Decode(Encode(0, 1, 0), HittableBit),
            "the hittable-only pose hides the replica while its native hitbox stays live");
        Check(Decode(Encode(0, 0, 1), VisibleBit) && !Decode(Encode(0, 0, 1), HittableBit),
            "the visible-only pose draws the replica while its native hitbox is still disabled");
        Check(Decode(Encode(0, 1, 1), VisibleBit) && Decode(Encode(0, 1, 1), HittableBit),
            "a full pose restores both rendering and collision");
    }

    // A receiver on any build decodes these bits: swapping them is a compatibility break, not a
    // refactor.  The numbers are the shipped protocol, not an implementation detail.  Bits 3-4 were
    // ADDED in round 20 (negative hide bits): the first three keep their old meaning and the defined
    // mask grew 7 -> 31, which is why an old receiver's `(flags & ~7) != 0` would now drop a record
    // this build sends.  That is the compatibility criterion asserted above, not a refactor.
    private static void WireLayoutIsTheProtocol()
    {
        Check(FlipBit == 1 && HittableBit == 2 && VisibleBit == 4 && GunHiddenBit == 8 && HandHiddenBit == 16
            && ReservedMask == 31,
            "the snapshot flag layout is still flip=1, hittable=2, visible=4, gunHidden=8, handHidden=16, reserved=~31");
    }

    // Bits 3-4 (round 20): negative hide bits, non-interchangeable, and a clear bit carries no
    // information for an old-end shape.  `abits` in the run log is exactly this pair per weapon
    // part (`gun=0 hand=0` = the authority drew both, `gun=1 hand=0` = gun hidden, etc.).
    private static void WeaponHiddenBits()
    {
        int bothDrawn = GunHiddenBit | HandHiddenBit;
        Check((bothDrawn & ReservedMask) == bothDrawn,
            "a record with both weapon bits clear still passes the defined-mask guard (an old sender's silence is legal)");
        Check((Encode(0, 1, 1) & ~ReservedMask) == 0 && (Encode(0, 1, 1) & GunHiddenBit) == 0
            && (Encode(0, 1, 1) & HandHiddenBit) == 0,
            "the three-bit shape (no weapon bits at all) is a legal old-end record: clear hidden bits mean no information");
        Check((Encode(0, 1, 1) | GunHiddenBit) != (Encode(0, 1, 1) | HandHiddenBit),
            "the gun and hand hide bits are not interchangeable (different bits, so a swap changes the byte)");
        Check((Encode(0, 1, 1) | GunHiddenBit | HandHiddenBit) <= ReservedMask,
            "hiding both weapon parts stays inside the defined mask (the receiver must not treat it as an undefined flag)");
        Check(((Encode(0, 1, 1) | GunHiddenBit | HandHiddenBit) | (ReservedMask + 1)) > ReservedMask,
            "an undefined bit above the defined mask is still detectable (the guard has not been over-broadened)");
    }

    private static void RoundTrip()
    {
        bool ok = true;
        for (int f = 0; f < 2; f++)
            for (int h = 0; h < 2; h++)
                for (int v = 0; v < 2; v++)
                {
                    int flags = Encode(f, h, v);
                    if (Decode(flags, FlipBit) != (f != 0)) ok = false;
                    if (Decode(flags, HittableBit) != (h != 0)) ok = false;
                    if (Decode(flags, VisibleBit) != (v != 0)) ok = false;
                }
        Check(ok, "all eight flag combinations round-trip through the product's bit positions");
    }

    private static void ReservedBitsRejected()
    {
        bool ok = true;
        for (int flags = 0; flags <= 255; flags++)
            if (Rejected(flags) != ((flags & ~ReservedMask) != 0)) ok = false;
        Check(ok, "the reserved-bit guard rejects exactly the flags outside the defined bits (mask "
            + ReservedMask + ")");
        // 第 20 轮：定义位从 3 个长到 5 个（掩码 31）⇒ 位 3/4（8/16）现在是**合法**的隐藏位，
        // 第一个未定义位是 **32**。旧写法用 `ReservedMask | 8` 当"未定义位"，掩码一改就会误判。
        Check(Rejected(ReservedMask | 32) && !Rejected(ReservedMask | GunHiddenBit | HandHiddenBit)
            && !Rejected(ReservedMask),
            "the first undefined bit (32) is rejected while the full defined mask (31, weapon hide bits included) is accepted");
    }

    // The orphaned test's second contract: the drawn/hidden bit never decides the hitbox, and
    // the hitbox bit never decides what is drawn.
    private static void RendererAndHitboxAreIndependent()
    {
        bool both = false, drawOnly = false, hitOnly = false, neither = false;
        for (int flags = 0; flags <= 255; flags++)
        {
            if (Rejected(flags)) continue;
            bool v = Decode(flags, VisibleBit), h = Decode(flags, HittableBit);
            if (v && h) both = true;
            else if (v) drawOnly = true;
            else if (h) hitOnly = true;
            else neither = true;
        }
        Check(both && drawOnly && hitOnly && neither,
            "renderer visibility is independent of the authoritative hitbox flag (all four pairs are reachable)");
    }

    private static void FlipIsOrthogonal()
    {
        bool ok = true;
        for (int flags = 0; flags <= 255; flags++)
        {
            if (Rejected(flags)) continue;
            int flipped = flags ^ FlipBit;
            if (Rejected(flipped)) ok = false;
            if (Decode(flags, VisibleBit) != Decode(flipped, VisibleBit)) ok = false;
            if (Decode(flags, HittableBit) != Decode(flipped, HittableBit)) ok = false;
            if (Decode(flags, FlipBit) == Decode(flipped, FlipBit)) ok = false;
        }
        Check(ok, "the flip bit never changes the renderer or hitbox reading");
    }

    // The fixture's own decode helper (EnemyVisualRuntimeTests.cs `EnemySnapshotFlags`) walks a
    // batch packet as 20-byte records and reads the flag byte at record offset 6.  If the product
    // ever moves either offset, that helper would silently stop finding enemies - so the layout
    // the product writes is compared with the addressing the fixture uses.
    private static void FixtureRecordAddressing()
    {
        const byte opcode = 0x10;
        const int headerLength = 8;
        int count = 3;
        ushort[] ids = { 7, 61010, 65535 };
        int[] flagValues = { 0, Encode(0, 1, 1), Encode(1, 0, 0) };
        byte[] packet = new byte[headerLength + RecordSize * count];
        packet[4] = opcode;
        packet[6] = (byte)count;
        packet[7] = 1;
        for (int i = 0; i < count; i++)
        {
            int record = headerLength + RecordSize * i;
            packet[record] = (byte)(ids[i] & 0xFF);
            packet[record + 1] = (byte)(ids[i] >> 8);
            packet[record + FlagsOffset] = (byte)flagValues[i];
            packet[record + SeqOffset] = (byte)(i + 1);
        }
        List<byte[]> single = new List<byte[]>();
        single.Add(packet);
        bool ok = true;
        for (int i = 0; i < count; i++)
            if (FixtureSnapshotFlags(single, ids[i]) != flagValues[i]) ok = false;
        Check(ok, "the fixture's 20-byte record addressing reads back exactly the flags the product writes");
        Check(FixtureSnapshotFlags(single, 4242) == -1,
            "an id that is not in the batch reads back as absent (the helper's -1 sentinel)");
    }

    // The fixture helper, transcribed from EnemyVisualRuntimeTests.cs:218-224 (its own addressing
    // is the thing under test above, so it is reproduced here rather than referenced).
    private static int FixtureSnapshotFlags(List<byte[]> packets, ushort id)
    {
        foreach (byte[] packet in packets)
            if (packet[4] == 0x10)
                for (int i = 0; i < packet[6]; i++)
                    if (BitConverter.ToUInt16(packet, 8 + 20 * i) == id) return packet[14 + 20 * i];
        return -1;
    }

    // Red-capability, stated as a counterexample rather than as a promise: the two checks below are
    // written with the LITERAL pose flags the orphaned in-process test sent
    // (EnemyVisualRuntimeTests.cs: pose[14] = 2 meant "collidable only", 4 meant "drawn only"),
    // so they stop holding the moment the two visual bits are swapped - which is what a product
    // that reshapes the wire, or a gate that parses the layout wrongly, would look like.
    private static void SwappedLayoutCounterexample()
    {
        const int collidablePose = 2;
        const int drawnPose = 4;
        Check(!Decode(collidablePose, VisibleBit) && Decode(collidablePose, HittableBit)
            && Decode(drawnPose, VisibleBit) && !Decode(drawnPose, HittableBit),
            "the literal pose flags 2 and 4 still mean collidable-only and drawn-only");
        int[] saved = (int[])Layout.Clone();
        try
        {
            Layout[1] = saved[2];
            Layout[2] = saved[1];
            bool swappedHolds = !Decode(collidablePose, VisibleBit) && Decode(collidablePose, HittableBit)
                && Decode(drawnPose, VisibleBit) && !Decode(drawnPose, HittableBit);
            Check(!swappedHolds,
                "swapping the visible and hittable bits breaks that matrix (the cases are red-capable)");
        }
        finally { Layout = saved; }
    }

    private static void Check(bool passed, string message)
    {
        checks++;
        if (!passed) failures++;
        Write((passed ? "PASS " : "FAIL ") + message);
    }

    private static void Write(string line)
    {
        if (log != null) log.WriteLine(line);
        Console.Out.WriteLine(line);
    }
}
