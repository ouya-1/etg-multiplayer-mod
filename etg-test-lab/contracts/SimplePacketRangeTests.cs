using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int comparisons;

        private static byte[] SimpleRangeSample(byte opcode, int size)
        {
            byte[] packet = new byte[size];
            Array.Copy(BitConverter.GetBytes(Magic), packet, 4);
            packet[4] = opcode;
            packet[5] = 1;
            packet[6] = 1;
            packet[7] = ProtocolRevision;
            if (size >= 16 && ((opcode >= MsgCoinSpawn && opcode <= MsgCoinAdopt) || opcode == MsgCoinResult || opcode == MsgSellPickup))
                packet[size - 8] = 1;
            if (size > 8) packet[8] = 1;
            if (size >= PickupHeaderSize && (opcode == MsgPickupSpawn || opcode == MsgPickupDrop
                || opcode == MsgPickupRemove || opcode == MsgSellPickup))
            {
                int tail = opcode == MsgSellPickup ? SellPickupTailSize : 0;
                Array.Copy(BitConverter.GetBytes((ushort)(size - PickupHeaderSize - tail)), 0, packet, 20, 2);
                packet[22] = packet[23] = 0;
            }
            if (opcode == MsgSellControl && size >= 16) packet[12] = 1;
            return packet;
        }

        private static byte[] OldAcceptedSimpleRangeSample(byte opcode)
        {
            for (int size = 8; size <= WireProtocol.DatagramBudget; size++)
            {
                byte[] packet = SimpleRangeSample(opcode, size);
                foreach (byte slot in new byte[] { 1, 0, ProtocolRevision })
                    foreach (byte count in new byte[] { 1, 0, 4, ProtocolRevision })
                        foreach (byte revision in new byte[] { ProtocolRevision, 0, 1 })
                        {
                            packet[5] = slot; packet[6] = count; packet[7] = revision;
                            if (Legacy(packet)) return packet;
                        }
            }
            throw new InvalidOperationException("No old acceptance witness for 0x" + opcode.ToString("X2"));
        }

        private static void CompareSimpleRange(byte[] packet, int offset, Random random)
        {
            byte[] carrier = new byte[offset + packet.Length + 41];
            random.NextBytes(carrier);
            Buffer.BlockCopy(packet, 0, carrier, offset, packet.Length);
            bool valid;
            bool handled = ProjectedDomains(carrier, offset, packet.Length, packet[4], PacketEntry.Shape, out valid);
            bool expected = packet[4] == 0x21 ? ValidTerminalSample(packet) : Legacy(packet);
            if (!handled || valid != expected)
                throw new InvalidOperationException("0x" + packet[4].ToString("X2") + " length=" + packet.Length
                    + " offset=" + offset + " old=" + expected + " new=" + valid + " handled=" + handled);
            if (!ProjectedDomains(packet, 0, packet.Length, packet[4], PacketEntry.Whole, out valid) || valid != expected
                || !ProjectedDomains(carrier, offset, packet.Length, packet[4], PacketEntry.Slice, out valid) || valid != expected
                || IsCompletePacket(packet) != expected || IsCompletePacket(carrier, offset, packet.Length) != expected
                || !TryValidatePacketShape(carrier, offset, packet.Length, packet[4], out valid) || valid != expected)
                throw new InvalidOperationException("Entry mismatch for 0x" + packet[4].ToString("X2")
                    + " length=" + packet.Length + " offset=" + offset);
            comparisons++;
        }

        private static void CompareStructuredSimpleRanges(Random random)
        {
            for (int count = 0; count <= byte.MaxValue; count++)
            {
                byte[] death = SimpleRangeSample(MsgEnemyDeath, DeathStreamWire.DeathHeaderSize + count * DeathStreamWire.DeathRecordSize + DeathStreamWire.StreamSeqSize);
                death[6] = (byte)count;
                Array.Clear(death, death.Length - DeathStreamWire.StreamSeqSize, DeathStreamWire.StreamSeqSize);
                CompareSimpleRange(death, 13, random);
                Array.Resize(ref death, death.Length - DeathStreamWire.StreamSeqSize);
                CompareSimpleRange(death, 3, random);
                byte[] removal = SimpleRangeSample(MsgEnemyRemove, 14);
                removal[6] = 2;
                removal[13] = (byte)count;
                CompareSimpleRange(removal, 17, random);
            }
            foreach (float value in new float[] { -0f, -2f, 0f, 1f, float.MaxValue, float.NaN, float.NegativeInfinity, float.PositiveInfinity })
            {
                foreach (int field in new int[] { EnemyHealthWire.CurrentOffset, EnemyHealthWire.MaxOffset })
                {
                    byte[] health = SimpleRangeSample(EnemyHealthWire.Message, EnemyHealthWire.HeaderSize + 2 * EnemyHealthWire.RecordSize);
                    health[6] = 2;
                    Array.Copy(BitConverter.GetBytes(value), 0, health, EnemyHealthWire.HeaderSize + EnemyHealthWire.RecordSize + field, 4);
                    CompareSimpleRange(health, 19, random);
                }
                byte[] sell = SimpleRangeSample(MsgSellPickup, PickupSpawnLength + SellPickupTailSize);
                Array.Copy(BitConverter.GetBytes(value), 0, sell, sell.Length - 4, 4);
                CompareSimpleRange(sell, 23, random);
                byte[] stage = SimpleRangeSample(MsgSellControl, 40);
                stage[6] = SellPitStage; stage[24] = EnvironmentTriggered; stage[25] = EnvironmentSellPit;
                Array.Copy(BitConverter.GetBytes(value), 0, stage, 28, 4);
                CompareSimpleRange(stage, 7, random);
            }
            foreach (int count in new int[] { 0, 1, EnemyHealthWire.MaxRecords, EnemyHealthWire.MaxRecords + 1 })
            {
                byte[] health = SimpleRangeSample(EnemyHealthWire.Message, EnemyHealthWire.HeaderSize + count * EnemyHealthWire.RecordSize);
                health[6] = (byte)count;
                CompareSimpleRange(health, 9, random);
            }
            byte[] terminal = SimpleRangeSample(MsgPickupRemove, PickupSpawnLength);
            terminal[22] = 255; terminal[23] = 1;
            CompareSimpleRange(terminal, 11, random);
            terminal[22] = 254;
            CompareSimpleRange(terminal, 1, random);
        }

        private static bool ValidTerminalSample(byte[] packet)
        {
            if (packet.Length != 26 || packet[5] != 0 || packet[6] != 0 || packet[7] != 0 || BitConverter.ToUInt32(packet, 8) == 0) return false;
            foreach (int field in new[] { 12, 16, 22 })
            {
                float value = BitConverter.ToSingle(packet, field);
                if (float.IsInfinity(value) || float.IsNaN(value) || (field == 22 && value < 0)) return false;
            }
            return true;
        }

        public static string RunSimplePacketRangeTests()
        {
            Random random = new Random(2096);
            List<ArraySegment<byte>> samples = new List<ArraySegment<byte>>();
            HashSet<byte> supported = new HashSet<byte>(Covered);
            if (Covered.Length != 61 || supported.Count != Covered.Length) throw new InvalidOperationException("Duplicate case opcode");
            foreach (byte opcode in Covered)
            {
                byte[] accepted = OldAcceptedSimpleRangeSample(opcode);
                if (opcode == 0x21)
                {
                    CompareSimpleRange(accepted, 7, random);
                    accepted = SimpleRangeSample(opcode, 26);
                    accepted[5] = accepted[6] = accepted[7] = 0;
                }
                byte[] carrier = new byte[accepted.Length + 29];
                Buffer.BlockCopy(accepted, 0, carrier, 13, accepted.Length);
                samples.Add(new ArraySegment<byte>(carrier, 13, accepted.Length));
                CompareSimpleRange(accepted, 0, random);
                CompareSimpleRange(accepted, 31, random);
                for (int length = 8; length <= accepted.Length + 3; length++)
                {
                    byte[] sized = (byte[])accepted.Clone(); Array.Resize(ref sized, length);
                    CompareSimpleRange(sized, 5, random);
                }
                for (int field = 5; field < accepted.Length; field++)
                {
                    byte untouched = accepted[field];
                    int step = field < 8 ? 1 : 17;
                    for (int value = 0; value <= byte.MaxValue; value += step)
                    {
                        accepted[field] = (byte)value;
                        CompareSimpleRange(accepted, 17, random);
                    }
                    accepted[field] = untouched;
                }
                for (int trial = 0; trial < 192; trial++)
                {
                    byte[] packet = (byte[])accepted.Clone();
                    Array.Resize(ref packet, random.Next(8, 1 + WireProtocol.DatagramBudget));
                    if (trial % 2 == 0) packet[random.Next(5, packet.Length)] = (byte)random.Next(256);
                    CompareSimpleRange(packet, random.Next(1, 34), random);
                }
            }
            CompareStructuredSimpleRanges(random);
            for (int opcode = 0; opcode <= byte.MaxValue; opcode++)
            {
                byte[] packet = SimpleRangeSample((byte)opcode, 8);
                bool valid;
                // Scope is the 61-case projection, not all ordinary Shape opcodes.
                bool handled = ProjectedDomains(packet, 0, 8, (byte)opcode, PacketEntry.Shape, out valid);
                if (handled != supported.Contains((byte)opcode) || (!handled && valid))
                    throw new InvalidOperationException("Fallback contract for 0x" + opcode.ToString("X2"));
                handled = TryValidatePacketShape(packet, 0, 8, (byte)opcode, out valid);
                if (handled != supported.Contains((byte)opcode) || (!handled && valid))
                    throw new InvalidOperationException("Shape fallback contract for 0x" + opcode.ToString("X2"));
            }
            foreach (ArraySegment<byte> packet in samples)
                for (int warmup = 0; warmup < 1024; warmup++)
                {
                    bool valid;
                    byte opcode = packet.Array[packet.Offset + 4];
                    ProjectedDomains(packet.Array, packet.Offset, packet.Count, opcode, PacketEntry.Shape, out valid);
                    TryValidatePacketShape(packet.Array, packet.Offset, packet.Count, opcode, out valid);
                    IsCompletePacket(packet.Array, packet.Offset, packet.Count);
                }
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int pass = 0; pass < 4096; pass++)
                foreach (ArraySegment<byte> packet in samples)
                {
                    bool valid;
                    byte opcode = packet.Array[packet.Offset + 4];
                    if (!ProjectedDomains(packet.Array, packet.Offset, packet.Count, opcode, PacketEntry.Shape, out valid) || !valid
                        || !TryValidatePacketShape(packet.Array, packet.Offset, packet.Count, opcode, out valid) || !valid
                        || !IsCompletePacket(packet.Array, packet.Offset, packet.Count))
                        throw new InvalidOperationException("Acceptance changed during allocation check");
                }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            if (allocated != 0) throw new InvalidOperationException("Range allocated " + allocated + " bytes");
            Array.Sort(Covered);
            string[] opcodes = Array.ConvertAll(Covered, opcode => opcode.ToString("X2"));
            return "SIMPLE PACKET RANGE PASS opcodes=" + Covered.Length + " differential=" + comparisons
                + " allocationBytes=" + allocated + " (" + (4096 * Covered.Length) + " calls/path x3)\n" + string.Join(" ", opcodes);
        }
    }
}
