using System;
using System.Collections.Generic;
using System.Reflection;

namespace EtgMultiplayer
{
    public static class AudioValidationTests
    {
        private static int checks, failures;

        private static void Compare(byte[] packet, byte revision, string name)
        {
            AuthoredAudioDeliveryWire.Frame decoded;
            bool reference = AuthoredAudioDeliveryWire.TryRead(packet, revision, out decoded);
            bool actual = AuthoredAudioDeliveryWire.Validate(packet, revision);
            checks++;
            if (reference != actual)
            {
                failures++;
                Console.WriteLine("FAIL " + name + " expected=" + reference + " actual=" + actual);
            }
        }

        private static byte[] Packet(byte kind, byte site, byte ownerSlot, ushort ownerId, string identity, string name)
        {
            return AuthoredAudioDeliveryWire.Encode(new AuthoredAudioDeliveryWire.Frame {
                Kind = kind, Site = site, OwnerSlot = ownerSlot, OwnerId = ownerId,
                Stream = 1, Sequence = kind == AuthoredAudioDeliveryWire.Open ? 0UL : 1UL,
                CaptureSequence = 2, OwnerLease = 3, EmitterLease = 4, Guid = identity, Name = name,
                CreatedMs = 9, X = 1, Y = -2, Z = 3 }, WireProtocol.Revision);
        }

        private static void Put(byte[] packet, int offset, byte[] bytes)
        {
            Buffer.BlockCopy(bytes, 0, packet, offset, bytes.Length);
        }

        private static void Variants(byte[] packet, string name)
        {
            if (packet == null) throw new InvalidOperationException("Invalid fixture " + name);
            Compare(packet, WireProtocol.Revision, name);
            Compare(packet, unchecked((byte)(WireProtocol.Revision + 1)), name + "-revision");
            for (int length = 0; length < packet.Length; length++)
            {
                byte[] shortPacket = new byte[length];
                Buffer.BlockCopy(packet, 0, shortPacket, 0, length);
                Compare(shortPacket, WireProtocol.Revision, name + "-truncate-" + length);
            }
            byte[] longer = new byte[packet.Length + 1];
            Buffer.BlockCopy(packet, 0, longer, 0, packet.Length);
            Compare(longer, WireProtocol.Revision, name + "-trailing");
            for (int offset = 0; offset < packet.Length; offset++)
            {
                byte[] changed = (byte[])packet.Clone();
                changed[offset] ^= 255;
                Compare(changed, WireProtocol.Revision, name + "-byte-" + offset);
            }
        }

        public static int Main()
        {
            Compare(null, WireProtocol.Revision, "null");
            List<byte[]> valid = new List<byte[]>();
            for (byte kind = 0; kind <= 5; kind++)
            {
                byte[] packet = Packet(kind, 1, 0, 0, "enemy", "Play_Test");
                Variants(packet, "kind-" + kind);
                valid.Add(packet);
            }
            for (byte site = 1; site <= 6; site++)
            {
                byte slot = site <= 4 ? (byte)0 : (byte)3;
                string identity = site <= 4 ? "identity" : "s3:g65535:t9223372036854775807";
                byte[] packet = Packet(1, site, slot, ushort.MaxValue, identity, "音效\uD834\uDD1E");
                Variants(packet, "site-" + site);
                valid.Add(packet);
            }
            foreach (string identity in new string[] { "s0:g0:t0", "s03:g00000:t0000000000000000000", "s3:g65535:t1" })
            {
                byte slot = identity.StartsWith("s3:") ? (byte)3 : (byte)0;
                ushort owner = identity.Contains("65535") ? ushort.MaxValue : (ushort)0;
                byte[] packet = Packet(1, 5, slot, owner, identity, "name");
                if (packet == null && identity.StartsWith("s03"))
                {
                    packet = Packet(1, 1, 0, 0, identity, "name");
                    packet[58] = 5;
                }
                Variants(packet, "gun-" + identity);
                valid.Add(packet);
            }
            byte[] longest = Packet(1, 1, 0, 0, new string('a', 256), new string('b', 254) + "\uD834\uDD1E");
            Variants(longest, "max-strings");
            valid.Add(longest);
            byte[] basePacket = Packet(1, 5, 3, 65535, "s3:g65535:t1", "Play_Test");
            foreach (int offset in new int[] { 16, 24, 32, 40, 48 })
            {
                byte[] changed = (byte[])basePacket.Clone();
                Put(changed, offset, BitConverter.GetBytes(0UL));
                Compare(changed, WireProtocol.Revision, "zero-field-" + offset);
                Put(changed, offset, BitConverter.GetBytes(ulong.MaxValue));
                Compare(changed, WireProtocol.Revision, "max-field-" + offset);
            }
            foreach (float value in new float[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.MaxValue, -0f })
                foreach (int offset in new int[] { 68, 72, 76 })
                {
                    byte[] changed = (byte[])basePacket.Clone();
                    Put(changed, offset, BitConverter.GetBytes(value));
                    Compare(changed, WireProtocol.Revision, "float-" + offset + "-" + value);
                }
            foreach (ushort codeUnit in new ushort[] { 0, 0xD800, 0xDBFF, 0xDC00, 0xDFFF, 0xFEFF, 0xFFFF })
                foreach (int offset in new int[] { 80, basePacket.Length - 2 })
                {
                    byte[] changed = (byte[])basePacket.Clone();
                    Put(changed, offset, BitConverter.GetBytes(codeUnit));
                    Compare(changed, WireProtocol.Revision, "utf16-" + offset + "-" + codeUnit);
                }
            Random random = new Random(892748981);
            for (int sample = 0; sample < 10000; sample++)
            {
                byte[] packet = (byte[])valid[random.Next(valid.Count)].Clone();
                int changes = random.Next(1, 8);
                for (int change = 0; change < changes; change++) packet[random.Next(packet.Length)] = (byte)random.Next(256);
                Compare(packet, WireProtocol.Revision, "mutation-" + sample);
            }
            MethodInfo allocated = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
            if (allocated != null)
            {
                Func<long> readBytes = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), allocated);
                for (int warmup = 0; warmup < 100; warmup++) AuthoredAudioDeliveryWire.Validate(basePacket, WireProtocol.Revision);
                long before = readBytes();
                int accepted = 0;
                for (int sample = 0; sample < 10000; sample++)
                    if (AuthoredAudioDeliveryWire.Validate(basePacket, WireProtocol.Revision)) accepted++;
                long allocatedBytes = readBytes() - before;
                Console.WriteLine("OFFLINE validationCalls=10000 accepted=" + accepted + " allocatedBytes=" + allocatedBytes);
            }
            Console.WriteLine("checks=" + checks + " failures=" + failures + " runtime=" + Environment.Version);
            return failures == 0 ? 0 : 1;
        }
    }
}
