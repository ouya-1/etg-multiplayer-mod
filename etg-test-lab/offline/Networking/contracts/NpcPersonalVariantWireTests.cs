using System;

namespace EtgMultiplayer
{
    internal static class NpcPersonalVariantWireTests
    {
        private static int cases;

        private static byte[] Frame(int length, int count)
        {
            byte[] b = new byte[length];
            if (length > 25)
            {
                Buffer.BlockCopy(BitConverter.GetBytes(WireProtocol.Magic), 0, b, 0, 4);
                b[4] = 0x7D; b[7] = WireProtocol.Revision; b[8] = 2; b[12] = 3;
                b[24] = 4; b[25] = 16;
            }
            if (length >= 54) { b[52] = (byte)count; b[53] = (byte)(count >> 8); }
            return b;
        }

        private static byte[] Carrier(byte[] b)
        {
            byte[] carrier = new byte[b.Length + 23];
            for (int i = 0; i < carrier.Length; i++) carrier[i] = 0xa7;
            Buffer.BlockCopy(b, 0, carrier, 11, b.Length);
            return carrier;
        }

        // Recognition and payload validity are independent outputs, not an AND.
        private static void Check(byte[] b, bool? claimed, bool? valid)
        {
            PacketSlice whole = new PacketSlice(b);
            bool expectedClaim = BeforeVariant.Recognizes(whole), expectedValid = BeforeVariant.IsValid(whole);
            if ((claimed.HasValue && claimed.Value != expectedClaim) || (valid.HasValue && valid.Value != expectedValid))
                throw new Exception("Expected contract differs from reference at case " + cases);
            byte[] original = b == null ? null : (byte[])b.Clone();
            if (NpcPersonalVariantWire.Recognizes(whole) != expectedClaim || NpcPersonalVariantWire.IsValid(whole) != expectedValid
                || CurrentByteAdapters.Recognizes(b) != expectedClaim || CurrentByteAdapters.IsValid(b) != expectedValid)
                throw new Exception("Whole or byte[] adapter differs at case " + cases);
            if (b != null)
            {
                byte[] carrier = Carrier(b);
                PacketSlice slice = new PacketSlice(carrier, 11, b.Length);
                if (BeforeVariant.Recognizes(slice) != expectedClaim || BeforeVariant.IsValid(slice) != expectedValid
                    || NpcPersonalVariantWire.Recognizes(slice) != expectedClaim || NpcPersonalVariantWire.IsValid(slice) != expectedValid)
                    throw new Exception("Nonzero slice differs at case " + cases);
                for (int i = 0; i < carrier.Length; i++)
                {
                    int index = i - 11;
                    if (carrier[i] != (index >= 0 && index < b.Length ? original[index] : (byte)0xa7))
                        throw new Exception("Slice or guard bytes changed at case " + cases);
                }
                for (int i = 0; i < b.Length; i++)
                    if (b[i] != original[i]) throw new Exception("Whole bytes changed at case " + cases);
            }
            cases++;
        }

        private static int Repeat(byte[] b, byte[] carrier, int times)
        {
            int yes = 0;
            for (int i = 0; i < times; i++)
            {
                PacketSlice s = new PacketSlice(carrier, 11, b.Length);
                if (NpcPersonalVariantWire.Recognizes(s)) yes++;
                if (NpcPersonalVariantWire.IsValid(s)) yes++;
                if (CurrentByteAdapters.Recognizes(b)) yes++;
                if (CurrentByteAdapters.IsValid(b)) yes++;
            }
            return yes;
        }

        public static void Main()
        {
            Check(null, false, false);
            for (int n = 0; n < 54; n++) Check(Frame(n, 0), n >= 40, false);
            byte[] b = Frame(54, 0);
            Check(b, true, true);
            b[26] = 1; b[27] = 5; Check(b, true, true);
            b[25] = 15; Check(b, false, true); // Kind belongs to recognition, not payload validity.
            b[25] = 16; b[26] = 2; Check(b, true, false);
            b[26] = 0; b[27] = 6; Check(b, true, false);
            b = Frame(56, 1); Check(b, true, true);
            b[26] = 1; Check(b, true, false);
            Check(Frame(55, 0), true, false); Check(Frame(54, 1), true, false);
            Check(Frame(56, 0), true, false); Check(Frame(54, 65535), true, false);
            int max = WireProtocol.MaxInnerPayload, maxCount = (max - 54) / 2;
            Check(Frame(54 + 2 * maxCount, maxCount), true, true);
            Check(Frame(56 + 2 * maxCount, maxCount + 1), true, false);
            foreach (int at in new int[] { 16, 20 })
                foreach (float number in new float[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.MaxValue, -float.Epsilon })
                {
                    b = Frame(54, 0);
                    Buffer.BlockCopy(BitConverter.GetBytes(number), 0, b, at, 4);
                    Check(b, true, !(float.IsNaN(number) || float.IsInfinity(number)));
                }
            b = Frame(54, 0); b[7]--; Check(b, true, false);
            b = Frame(54, 0); b[24] = 5; Check(b, true, false);
            b = Frame(54, 0); b[8] = 0; Check(b, true, false);
            b[11] = 128; Check(b, true, false);
            b = Frame(54, 0); b[12] = 0; Check(b, true, false);

            // Vary every byte, including the unvalidated and payload bytes, through every value.
            b = Frame(56, 1);
            for (int at = 0; at < b.Length; at++)
            {
                byte saved = b[at];
                for (int v = 0; v < 256; v++) { b[at] = (byte)v; Check(b, null, null); }
                b[at] = saved;
            }
            byte[] carrier = Carrier(b);
            Repeat(b, carrier, 4096);
            long start = GC.GetAllocatedBytesForCurrentThread();
            const int rounds = 32768;
            int result = Repeat(b, carrier, rounds);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            if (result != rounds * 4 || bytes != 0) throw new Exception("Warm calls=" + result + " bytes=" + bytes);
            Console.WriteLine("PASS NPC variant: " + cases + " reference/contract vectors, Whole + offset 11 and byte[] adapters; "
                + result + " warmed predicate calls, " + bytes + " B; wire=" + WireProtocol.Revision + " compat=" + WireProtocol.CompatibilityRevision);
        }
    }
}
