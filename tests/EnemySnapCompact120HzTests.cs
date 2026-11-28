using System;
using EtgMultiplayer;

namespace EtgMultiplayerTests
{
    public static class EnemySnapCompact120HzTests
    {
        private const uint TestMagic = 0x4754454Du;
        private const byte TestRev = 70;
        private const int MaxInnerPayload = 1164;

        private static int passed;
        private static int failed;

        private static void Check(bool cond, string label)
        {
            if (cond)
            {
                passed++;
            }
            else
            {
                failed++;
                Console.Error.WriteLine("FAIL: " + label);
            }
        }

        private static bool Close(float a, float b, float eps)
        {
            return Math.Abs(a - b) <= eps;
        }

        private static byte[] BuildPacket(uint batchSeq, int count, byte[] recordsBuf, int recordsLen, byte rev)
        {
            byte[] pkt = new byte[EnemySnapWire.HeaderSize + recordsLen];
            ProjectileWire.WriteUInt32(pkt, 0, TestMagic);
            pkt[4] = 0x10;
            pkt[5] = 0;
            pkt[6] = (byte)count;
            pkt[7] = rev;
            ProjectileWire.WriteUInt32(pkt, 8, batchSeq);
            Buffer.BlockCopy(recordsBuf, 0, pkt, EnemySnapWire.HeaderSize, recordsLen);
            return pkt;
        }

        private static void TestCompactRoundTrips()
        {
            byte[] buf = new byte[512];

            // 1. Minimal enemy (no optional fields): 10B exactly
            EnemyGunPose emptyPose = new EnemyGunPose();
            int end0 = EnemySnapWire.WriteRecord(buf, 0, 42, -160, 320, 0x07, 3, 5,
                255, 0f, emptyPose, 0, 0f, 1f);
            Check(end0 == 10, "minimal record is 10B (got " + end0 + ")");
            Check(buf[9] == 0, "minimal optMask is 0");

            byte[] pkt0 = BuildPacket(101u, 1, buf, end0, TestRev);
            Check(EnemySnapWire.IsCompletePacket(pkt0, TestRev), "minimal packet IsCompletePacket");
            int off = EnemySnapWire.HeaderSize;
            ushort id; short qx, qy; byte flags, clip, frame, shadow; float height, fps, ts;
            EnemyGunPose gp; bool beam, valid, undef;
            bool ok = EnemySnapWire.TryReadRecord(pkt0, pkt0.Length, ref off,
                out id, out qx, out qy, out flags, out clip, out frame,
                out shadow, out height, out gp, out beam, out fps, out ts, out valid, out undef);
            Check(ok && valid && !undef && off == pkt0.Length, "minimal decode ok");
            Check(id == 42 && qx == -160 && qy == 320 && flags == 0x07 && clip == 3 && frame == 5, "minimal base fields");
            Check(shadow == 255 && height == 0f && gp.IsEmpty && !beam && fps == 0f && ts == 1f, "minimal defaults restored");

            // 2. Typical armed enemy (shadow + gunPose): 10 + 1 + 4 = 15B
            EnemyGunPose armedPose = new EnemyGunPose();
            armedPose.flags = (byte)(EnemyGunPose.Present | EnemyGunPose.FlipY);
            armedPose.rotation = 720; // 45 deg * 16
            armedPose.heightTier = EnemyGunPose.GunHigh;
            int end1 = EnemySnapWire.WriteRecord(buf, 0, 77, 1024, -512, 0x86, 12, 4,
                14, 0f, armedPose, 0, 0f, 1f);
            Check(end1 == 15, "armed enemy with shadow is 15B (got " + end1 + ")");

            byte[] pkt1 = BuildPacket(102u, 1, buf, end1, TestRev);
            Check(EnemySnapWire.IsCompletePacket(pkt1, TestRev), "armed packet IsCompletePacket");
            off = EnemySnapWire.HeaderSize;
            ok = EnemySnapWire.TryReadRecord(pkt1, pkt1.Length, ref off,
                out id, out qx, out qy, out flags, out clip, out frame,
                out shadow, out height, out gp, out beam, out fps, out ts, out valid, out undef);
            Check(ok && valid && !undef && off == pkt1.Length, "armed decode ok");
            Check(shadow == 14 && gp.flags == armedPose.flags && gp.rotation == 720 && gp.heightTier == EnemyGunPose.GunHigh,
                "armed shadow + gunPose restored");

            // 3. Full worst-case enemy (all 6 optional fields): 10 + 1 + 2 + 4 + 1 + 4 + 4 = 26B
            EnemyGunPose pairPose = new EnemyGunPose();
            pairPose.flags = EnemyGunPose.Pair;
            pairPose.left = (ushort)(45 | EnemyGunPose.NodeActive | EnemyGunPose.GunDrawn | EnemyGunPose.InFront);
            pairPose.right = (ushort)(120 | EnemyGunPose.NodeActive | EnemyGunPose.HandDrawn | EnemyGunPose.Behind);
            int end2 = EnemySnapWire.WriteRecord(buf, 0, 999, 32000, -32000, 0xFF, 250, 17,
                4, 1.375f, pairPose, 1, 14.5f, 0.5f);
            Check(end2 == EnemySnapWire.MaxRecordSize && end2 == 26, "full record is 26B (got " + end2 + ")");
            Check(buf[9] == EnemySnapWire.OptDefinedMask, "full optMask is 0x3F");

            byte[] pkt2 = BuildPacket(0xFFFFFFFEu, 1, buf, end2, TestRev);
            Check(EnemySnapWire.IsCompletePacket(pkt2, TestRev), "full packet IsCompletePacket");
            off = EnemySnapWire.HeaderSize;
            ok = EnemySnapWire.TryReadRecord(pkt2, pkt2.Length, ref off,
                out id, out qx, out qy, out flags, out clip, out frame,
                out shadow, out height, out gp, out beam, out fps, out ts, out valid, out undef);
            Check(ok && valid && !undef && off == pkt2.Length, "full decode ok");
            Check(id == 999 && shadow == 4 && Close(height, 1.375f, 1f / 256f) && beam && Close(fps, 14.5f, 0.0001f) && Close(ts, 0.5f, 0.0001f),
                "full optional fields restored");
            Check(gp.flags == EnemyGunPose.Pair && gp.left == pairPose.left && gp.right == pairPose.right,
                "pair gunPose restored");
        }

        private static void TestBoundsAndMalformedRejection()
        {
            byte[] buf = new byte[128];
            EnemyGunPose armedPose = new EnemyGunPose();
            armedPose.flags = EnemyGunPose.Present;
            armedPose.rotation = 160;
            armedPose.heightTier = EnemyGunPose.GunLow;
            int len = EnemySnapWire.WriteRecord(buf, 0, 1, 16, 32, 0x06, 1, 2,
                5, 0.75f, armedPose, 1, 12f, 0.25f);
            byte[] validPkt = BuildPacket(55u, 1, buf, len, TestRev);
            Check(EnemySnapWire.IsCompletePacket(validPkt, TestRev), "baseline valid packet accepted");

            // Every truncation length 0..validPkt.Length-1 must be rejected
            for (int truncLen = 0; truncLen < validPkt.Length; truncLen++)
            {
                byte[] trunc = new byte[truncLen];
                Buffer.BlockCopy(validPkt, 0, trunc, 0, truncLen);
                Check(!EnemySnapWire.IsCompletePacket(trunc, TestRev), "truncated len=" + truncLen + " rejected");
            }

            // Trailing garbage byte rejected
            byte[] trailing = new byte[validPkt.Length + 1];
            Buffer.BlockCopy(validPkt, 0, trailing, 0, validPkt.Length);
            Check(!EnemySnapWire.IsCompletePacket(trailing, TestRev), "trailing byte rejected");

            // Wrong revision rejected
            Check(!EnemySnapWire.IsCompletePacket(validPkt, (byte)(TestRev + 1)), "wrong revision rejected");

            // Non-zero reserved byte [5] rejected
            byte[] badReserved = (byte[])validPkt.Clone();
            badReserved[5] = 1;
            Check(!EnemySnapWire.IsCompletePacket(badReserved, TestRev), "non-zero reserved byte rejected");

            // Undefined optMask bits (0x40 / 0x80) rejected
            byte[] badOpt = (byte[])validPkt.Clone();
            badOpt[EnemySnapWire.HeaderSize + 9] |= 0x40;
            Check(!EnemySnapWire.IsCompletePacket(badOpt, TestRev), "undefined optMask bit 0x40 rejected");
            int off = EnemySnapWire.HeaderSize;
            ushort id; short qx, qy; byte flags, clip, frame, shadow; float height, fps, ts;
            EnemyGunPose gp; bool beam, valid, undef;
            bool ok = EnemySnapWire.TryReadRecord(badOpt, badOpt.Length, ref off,
                out id, out qx, out qy, out flags, out clip, out frame,
                out shadow, out height, out gp, out beam, out fps, out ts, out valid, out undef);
            Check(!ok && undef, "TryReadRecord rejects undefined optMask and sets undefinedFlag");

            // Invalid beamHold high bits rejected as invalid record
            byte[] badBeam = (byte[])validPkt.Clone();
            // layout: header(12) + base(10) + shadow(1) + height(2) + gunPose(4) = offset 29 is beamHold
            badBeam[12 + 10 + 1 + 2 + 4] = 0x02;
            off = EnemySnapWire.HeaderSize;
            ok = EnemySnapWire.TryReadRecord(badBeam, badBeam.Length, ref off,
                out id, out qx, out qy, out flags, out clip, out frame,
                out shadow, out height, out gp, out beam, out fps, out ts, out valid, out undef);
            Check(ok && !valid && undef, "invalid beamHold high bit rejected");

            // Negative timeScale rejected
            byte[] badTs = (byte[])validPkt.Clone();
            ProjectileWire.WriteSingle(badTs, badTs.Length - 4, -0.5f);
            off = EnemySnapWire.HeaderSize;
            ok = EnemySnapWire.TryReadRecord(badTs, badTs.Length, ref off,
                out id, out qx, out qy, out flags, out clip, out frame,
                out shadow, out height, out gp, out beam, out fps, out ts, out valid, out undef);
            Check(ok && !valid, "negative timeScale rejected");

            // NaN clipFps rejected
            byte[] badFps = (byte[])validPkt.Clone();
            ProjectileWire.WriteSingle(badFps, badFps.Length - 8, float.NaN);
            off = EnemySnapWire.HeaderSize;
            ok = EnemySnapWire.TryReadRecord(badFps, badFps.Length, ref off,
                out id, out qx, out qy, out flags, out clip, out frame,
                out shadow, out height, out gp, out beam, out fps, out ts, out valid, out undef);
            Check(ok && !valid, "NaN clipFps rejected");
        }

        private static void TestByteSavingsAndDynamicPacking()
        {
            EnemyGunPose emptyPose = new EnemyGunPose();
            EnemyGunPose armedPose = new EnemyGunPose();
            armedPose.flags = EnemyGunPose.Present;
            armedPose.rotation = 320;
            armedPose.heightTier = EnemyGunPose.GunLow;

            // Compare 20-enemy realistic combat room:
            //   8 unarmed/blob/bat enemies (shadow only, 11B each)
            //   10 standard armed bullet-kin (shadow + gunPose, 15B each)
            //   2 flying/special enemies (shadow + height + gunPose + clipFps, 21B each)
            int nRoom = 20;
            int legacyBytes = 8 + EnemySnapWire.LegacyRecordSize * nRoom;
            int compactRecBytes = 0;
            for (int i = 0; i < 8; i++)
                compactRecBytes += EnemySnapWire.RecordSizeFor(4, 0f, emptyPose, 0, 0f, 1f);
            for (int i = 0; i < 10; i++)
                compactRecBytes += EnemySnapWire.RecordSizeFor(4, 0f, armedPose, 0, 0f, 1f);
            for (int i = 0; i < 2; i++)
                compactRecBytes += EnemySnapWire.RecordSizeFor(4, 0.5f, armedPose, 0, 12f, 1f);
            int compactBytes = EnemySnapWire.HeaderSize + compactRecBytes;
            double savingsPct = (1.0 - (double)compactBytes / legacyBytes) * 100.0;

            int minBytes = EnemySnapWire.RecordSizeFor(255, 0f, emptyPose, 0, 0f, 1f);
            int unarmedShadowBytes = EnemySnapWire.RecordSizeFor(4, 0f, emptyPose, 0, 0f, 1f);
            int armedShadowBytes = EnemySnapWire.RecordSizeFor(4, 0f, armedPose, 0, 0f, 1f);
            double unarmedSavePct = (1.0 - (double)unarmedShadowBytes / 32.0) * 100.0;
            double armedSavePct = (1.0 - (double)armedShadowBytes / 32.0) * 100.0;

            // Dynamic packing capacity inside MaxInnerPayload (1164 B):
            int capMinimal = (MaxInnerPayload - EnemySnapWire.HeaderSize) / minBytes;
            int capUnarmed = (MaxInnerPayload - EnemySnapWire.HeaderSize) / unarmedShadowBytes;
            int capArmed = (MaxInnerPayload - EnemySnapWire.HeaderSize) / armedShadowBytes;

            Console.WriteLine("BYTES_REPORT: legacy_record=32B, compact_min=" + minBytes
                + "B, unarmed_shadow=" + unarmedShadowBytes + "B (save " + unarmedSavePct.ToString("F1")
                + "%), armed_shadow=" + armedShadowBytes + "B (save " + armedSavePct.ToString("F1") + "%)");
            Console.WriteLine("BYTES_REPORT: 20_enemy_room legacy=" + legacyBytes + "B vs compact=" + compactBytes
                + "B (save " + savingsPct.ToString("F1") + "%), single_pkt_cap: min=" + capMinimal
                + ", unarmed=" + capUnarmed + ", armed=" + capArmed + " (legacy=36)");

            Check(savingsPct >= 45.0, "20-enemy room byte savings >= 45% (actual " + savingsPct.ToString("F1") + "%)");
            Check(capArmed >= 70 && capUnarmed >= 100, "single packet packs 70+ armed / 100+ unarmed enemies");
        }

        private static void TestStationaryFrameIdxNotDirty()
        {
            EnemyGunPose pose = new EnemyGunPose();
            pose.flags = EnemyGunPose.Present;
            pose.rotation = 100;

            // Stationary enemy: only frameIdx advances 0 -> 1 -> 2 -> 3 -> 0 within 0.4s window
            for (byte f = 1; f <= 8; f++)
            {
                bool dirty = EnemySnapWire.ShouldMarkDirty(
                    true, 10.10f, 10.00f, 0.4f,
                    false, false,
                    0x06, 0x06,
                    2, 2,
                    f, (byte)(f - 1),
                    4, 4,
                    0, 0,
                    0f, 0f,
                    0f, 0f,
                    1f, 1f,
                    pose, pose);
                Check(!dirty, "stationary frameIdx=" + f + " does NOT mark dirty");
            }

            // Heartbeat at >= 0.4s DOES mark dirty
            bool heartbeatDirty = EnemySnapWire.ShouldMarkDirty(
                true, 10.41f, 10.00f, 0.4f,
                false, false,
                0x06, 0x06,
                2, 2,
                5, 0,
                4, 4,
                0, 0,
                0f, 0f,
                0f, 0f,
                1f, 1f,
                pose, pose);
            Check(heartbeatDirty, "0.4s idle refresh heartbeat marks dirty");

            // Clip change immediately marks dirty
            bool clipDirty = EnemySnapWire.ShouldMarkDirty(
                true, 10.05f, 10.00f, 0.4f,
                false, false,
                0x06, 0x06,
                3, 2,
                0, 0,
                4, 4,
                0, 0,
                0f, 0f,
                0f, 0f,
                1f, 1f,
                pose, pose);
            Check(clipDirty, "clipIdx change immediately marks dirty");

            // Position move immediately marks dirty
            bool posDirty = EnemySnapWire.ShouldMarkDirty(
                true, 10.02f, 10.00f, 0.4f,
                true, false,
                0x06, 0x06,
                2, 2,
                0, 0,
                4, 4,
                0, 0,
                0f, 0f,
                0f, 0f,
                1f, 1f,
                pose, pose);
            Check(posDirty, "position movement immediately marks dirty");

            // 255 sentinel transition marks dirty
            bool sentinelDirty = EnemySnapWire.ShouldMarkDirty(
                true, 10.05f, 10.00f, 0.4f,
                false, false,
                0x06, 0x06,
                2, 2,
                0, 255,
                4, 4,
                0, 0,
                0f, 0f,
                0f, 0f,
                1f, 1f,
                pose, pose);
            Check(sentinelDirty, "255 sentinel transition marks dirty");
        }

        private static void TestAdaptiveRatePolicy()
        {
            Check(Close(EnemySnapRatePolicy.SelectInterval(1, false), 1f / 120f, 1e-6f), "1 enemy -> 120Hz");
            Check(Close(EnemySnapRatePolicy.SelectInterval(6, false), 1f / 120f, 1e-6f), "6 enemies -> 120Hz");
            Check(Close(EnemySnapRatePolicy.SelectInterval(7, false), 1f / 60f, 1e-6f), "7 enemies -> 60Hz");
            Check(Close(EnemySnapRatePolicy.SelectInterval(14, false), 1f / 60f, 1e-6f), "14 enemies -> 60Hz");
            Check(Close(EnemySnapRatePolicy.SelectInterval(15, false), 1f / 30f, 1e-6f), "15 enemies -> 30Hz");
            Check(Close(EnemySnapRatePolicy.SelectInterval(40, false), 1f / 30f, 1e-6f), "40 enemies -> 30Hz");

            // Packet loss / backpressure drops even 1-enemy boss room to 30Hz
            Check(Close(EnemySnapRatePolicy.SelectInterval(1, true), 1f / 30f, 1e-6f), "1 enemy + loss -> 30Hz");
            Check(Close(EnemySnapRatePolicy.SelectInterval(10, true), 1f / 30f, 1e-6f), "10 enemies + loss -> 30Hz");

            // Time-windowed backpressure hold and recovery
            Check(Close(EnemySnapRatePolicy.SelectInterval(2, 10.5f, 10.0f, false), 1f / 30f, 1e-6f),
                "within hold window -> 30Hz");
            Check(Close(EnemySnapRatePolicy.SelectInterval(2, 12.0f, 10.0f, false), 1f / 120f, 1e-6f),
                "after hold window -> recovers to 120Hz");
            Check(Close(EnemySnapRatePolicy.SelectInterval(2, 20.0f, 10.0f, true), 1f / 30f, 1e-6f),
                "peer congested -> 30Hz");
        }

        private static void TestZeroGcHotPath()
        {
            byte[] pkt = new byte[EnemySnapWire.HeaderSize + EnemySnapWire.MaxRecordSize];
            ProjectileWire.WriteUInt32(pkt, 0, TestMagic);
            pkt[4] = 0x10;
            pkt[5] = 0;
            pkt[6] = 1;
            pkt[7] = TestRev;
            ProjectileWire.WriteUInt32(pkt, 8, 1u);

            EnemyGunPose pose = new EnemyGunPose();
            pose.flags = EnemyGunPose.Present;
            pose.rotation = 256;
            pose.heightTier = EnemyGunPose.GunHigh;

            // Warmup JIT
            int recEnd = EnemySnapWire.WriteRecord(pkt, EnemySnapWire.HeaderSize, 7, 100, 200, 0x06, 2, 3,
                4, 0.25f, pose, 0, 0f, 1f);
            byte[] exactPkt = new byte[recEnd];
            Buffer.BlockCopy(pkt, 0, exactPkt, 0, recEnd);
            EnemySnapWire.IsCompletePacket(exactPkt, TestRev);
            int off = EnemySnapWire.HeaderSize;
            ushort id; short qx, qy; byte flags, clip, frame, shadow; float height, fps, ts;
            EnemyGunPose gp; bool beam, valid, undef;
            EnemySnapWire.TryReadRecord(exactPkt, exactPkt.Length, ref off,
                out id, out qx, out qy, out flags, out clip, out frame,
                out shadow, out height, out gp, out beam, out fps, out ts, out valid, out undef);
            EnemySnapRatePolicy.SelectInterval(4, false);
            EnemySnapWire.ShouldMarkDirty(true, 1.1f, 1.0f, 0.4f, false, false, 6, 6, 2, 2, 3, 2, 4, 4, 0, 0, 0f, 0f, 0f, 0f, 1f, 1f, pose, pose);

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            int gen0Before = GC.CollectionCount(0);
            long memBefore = GC.GetTotalMemory(false);

            const int iterations = 20000;
            int sink = 0;
            for (int i = 0; i < iterations; i++)
            {
                int end = EnemySnapWire.WriteRecord(exactPkt, EnemySnapWire.HeaderSize, (ushort)(i & 0xFF), 100, 200,
                    0x06, 2, (byte)(i & 0x3F), 4, 0.25f, pose, 0, 0f, 1f);
                if (EnemySnapWire.IsCompletePacket(exactPkt, TestRev)) sink++;
                off = EnemySnapWire.HeaderSize;
                if (EnemySnapWire.TryReadRecord(exactPkt, end, ref off,
                    out id, out qx, out qy, out flags, out clip, out frame,
                    out shadow, out height, out gp, out beam, out fps, out ts, out valid, out undef) && valid)
                    sink += id;
                if (EnemySnapWire.ShouldMarkDirty(true, 1.1f, 1.0f, 0.4f, false, false,
                    0x06, 0x06, 2, 2, (byte)(i & 0x3F), 0, 4, 4, 0, 0, 0f, 0f, 0f, 0f, 1f, 1f, pose, pose))
                    sink++;
                if (EnemySnapRatePolicy.SelectInterval(i % 20, (i & 31) == 0) > 0f) sink++;
            }

            long memAfter = GC.GetTotalMemory(false);
            int gen0After = GC.CollectionCount(0);
            long deltaBytes = memAfter - memBefore;
            Console.WriteLine("GC_REPORT: iterations=" + iterations + " gen0_delta=" + (gen0After - gen0Before)
                + " mem_delta_bytes=" + deltaBytes + " sink=" + sink);
            Check(gen0After == gen0Before && deltaBytes <= 0,
                "zero GC allocations on 20k hot-path iterations (gen0=" + (gen0After - gen0Before) + ", bytes=" + deltaBytes + ")");
        }

        public static int Main()
        {
            TestCompactRoundTrips();
            TestBoundsAndMalformedRejection();
            TestByteSavingsAndDynamicPacking();
            TestStationaryFrameIdxNotDirty();
            TestAdaptiveRatePolicy();
            TestZeroGcHotPath();

            Console.WriteLine("SUMMARY: passed=" + passed + " failed=" + failed);
            return failed == 0 ? 0 : 1;
        }
    }
}
