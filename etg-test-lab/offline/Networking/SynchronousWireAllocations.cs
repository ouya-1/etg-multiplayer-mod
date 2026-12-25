using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;

namespace EtgMultiplayer
{
    public static class SynchronousWireAllocations
    {
        private static void Require(bool passed, string operation)
        {
            if (!passed) throw new InvalidOperationException(operation);
        }

        private static void Measure(string name, Func<bool> operation)
        {
            const int iterations = 12000;
            var bytes = new long[5];
            var times = new long[bytes.Length];
            for (int warm = 0; warm < 1024; warm++) Require(operation(), name);
            for (int trial = 0; trial < bytes.Length; trial++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                for (int step = 0; step < iterations; step++) Require(operation(), name);
                times[trial] = Stopwatch.GetTimestamp() - start;
                bytes[trial] = GC.GetAllocatedBytesForCurrentThread() - before;
            }
            Array.Sort(times);
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "{0} n={1} raw_B={2} median_ns={3:F2} slowest_round_ns_per_op={4:F2}", name, iterations,
                string.Join(",", bytes), times[2] * 1e9 / Stopwatch.Frequency / iterations,
                times[4] * 1e9 / Stopwatch.Frequency / iterations));
            foreach (long delta in bytes) Require(delta == 0, name + " must allocate zero in every round");
        }

        public static void Run()
        {
            var records = new byte[16 + 22 * 52];
            ProjectileWire.WriteUInt32(records, 0, WireProtocol.Magic);
            records[4] = 0x30;
            records[5] = WireProtocol.Revision;
            records[6] = 22;
            for (int row = 0; row < 22; row++)
            {
                ProjectileWire.WriteUInt32(records, 16 + row * 52, (uint)row + 1);
                ProjectileWire.WriteSingle(records, 28 + row * 52, row * 0.5f);
            }
            int mask;
            var packed = new byte[ProjectileWire.GetPackedRecordsLength(records, 16, out mask)];
            var restored = new byte[records.Length];
            Func<bool> roundTrip = delegate {
                int columns;
                int size = ProjectileWire.GetPackedRecordsLength(records, 16, out columns);
                ProjectileWire.PackRecordsInto(records, 16, columns, packed, size);
                ShotRecordLayout.ExpandIntoAt(packed, 0, size, 0x30, restored);
                return restored[6] == 22 && BitConverter.ToUInt32(restored, 16 + 21 * 52) == 22;
            };
            Require(roundTrip() && ShotRecordLayout.IsCompleteAt(packed, 0, packed.Length, 0x30)
                && !ShotRecordLayout.IsCompleteAt(packed, 0, packed.Length - 1, 0x30), "packed length");
            for (int row = 0; row < 22; row++)
                Require(BitConverter.ToUInt32(restored, 16 + row * 52) == row + 1
                    && BitConverter.ToSingle(restored, 28 + row * 52) == row * 0.5f, "packed values");

            var pose = new PoseBufferSlot(96);
            byte[] outer = pose.Rent(96);
            byte[] inner = pose.Rent(96);
            inner[95] = 19;
            pose.Return(inner);
            byte[] shortPose = pose.Rent(95);
            Require(outer[95] == 0 && shortPose.Length == 95, "pose overlap and short fallback");
            pose.Return(shortPose);
            pose.Return(outer);

            Guid session = new Guid("34567891-2345-6789-0000-000000000001");
            outer = EnvelopeCodec.RentForSend(records, WireProtocol.ScopeFloor, 3, 4, session, 5);
            inner = EnvelopeCodec.RentForSend(records, WireProtocol.ScopeFloor, 6, 7, session, 8);
            WireEnvelope envelope;
            string error;
            Require(EnvelopeCodec.TryRead(outer, outer.Length, out envelope, out error) && envelope.Floor == 3
                && envelope.SessionEpoch == 4 && envelope.OriginBindingId == 5 && envelope.WireSessionId == session
                && !EnvelopeCodec.TryRead(outer, outer.Length - 1, out envelope, out error), "envelope isolation");
            EnvelopeCodec.ReturnAfterSend(inner);
            EnvelopeCodec.ReturnAfterSend(outer);

            const int offset = WireProtocol.EnvelopeSize;
            var mesh = new byte[offset + 1072];
            ProjectileWire.WriteUInt32(mesh, offset, WireProtocol.Magic);
            mesh[offset + 4] = 0x79;
            mesh[offset + 6] = mesh[offset + 26] = 72;
            mesh[offset + 7] = WireProtocol.Revision;
            mesh[offset + 20] = 3;
            Func<bool> shape = delegate {
                return CompatBeamMeshWire.IsCompleteShape(PacketInput.Slice(mesh, offset, 1072), WireProtocol.Revision);
            };
            Require(shape() && !CompatBeamMeshWire.IsCompleteShape(PacketInput.Slice(mesh, offset, 1071), WireProtocol.Revision)
                && !CompatBeamMeshWire.IsCompleteShape(PacketInput.Slice(mesh, offset, 1072), 0), "mesh range");

            var operations = new List<GoopOpWire>(14);
            for (int index = 0; index < 14; index++)
                operations.Add(new GoopOpWire { opId = (ulong)index + 1, tick = 6, remainingTicks = 300,
                    kind = GoopWire.OpCircle, ax = index, bx = 1 });
            var buffers = new byte[15][];
            var decoded = new List<GoopOpWire>(14);
            Func<bool> goop = delegate {
                uint sequence;
                GoopWireError reason;
                byte[] data = GoopWire.BuildOps(operations, 1, 6, false, WireProtocol.Revision, buffers);
                return GoopWire.TryReadOpsInto(data, WireProtocol.Revision, null, decoded, out sequence, out reason)
                    && sequence == 1 && decoded.Count == 14 && decoded[13].opId == 14 && decoded[13].ax == 13;
            };
            GoopWireError invalid;
            Require(goop() && !GoopWire.ValidateOps(buffers[14], 0, out invalid), "goop revision");

            Measure("empty", delegate { return true; });
            Measure("projectile_30_pack_expand_22", roundTrip);
            Measure("pose_96", delegate {
                byte[] frame = pose.Rent(96);
                pose.Return(frame);
                return frame.Length == 96;
            });
            Measure("envelope_1160", delegate {
                WireEnvelope read;
                string reason;
                byte[] frame = EnvelopeCodec.RentForSend(records, WireProtocol.ScopeFloor, 3, 4, session, 5);
                bool valid = EnvelopeCodec.TryRead(frame, frame.Length, out read, out reason);
                EnvelopeCodec.ReturnAfterSend(frame);
                return valid && read.InnerLength == records.Length;
            });
            Measure("mesh_79_shape_1072", shape);
            Measure("goop_48_encode_read_14", goop);
        }
    }
}
