using System;
using System.IO;
using System.Text;

namespace EtgMultiplayer
{
    // #2367 M2: exercise the production codecs without loading Unity.
    internal static class DifficultyRunTests
    {
        private static int checks, failures;

        private static void Check(bool ok, string name)
        {
            checks++;
            if (ok) return;
            failures++;
            Console.Error.WriteLine("FAIL " + name);
        }

        private static void Reject(byte[] block, int length, string label)
        {
            using (BinaryReader reader = new BinaryReader(new MemoryStream(block, 0, length, false)))
            {
                RunDifficultyRules ignored;
                string reason;
                Check(!DifficultyContinuationWire.TryReadDif1Block(reader, out ignored, out reason), label);
            }
        }

        private static void Continuation()
        {
            RunDifficultyRules original = RunDifficultyRules.CreateHard();
            original.ActiveFloorPlayerCount = 3;
            original.ChallengeMode = 2;
            byte[] block;
            using (MemoryStream stream = new MemoryStream())
            {
                using (BinaryWriter writer = new BinaryWriter(stream))
                    DifficultyContinuationWire.WriteDif1Block(writer, original);
                block = stream.ToArray();
            }
            Check(DifficultyContinuationWire.Dif1BlockLength == 36 && block.Length == 36, "DIF1 length");
            Check(DifficultyContinuationWire.Dif1Magic == 0x31464944u
                && Encoding.ASCII.GetString(block, 0, 4) == "DIF1", "DIF1 little-endian magic");
            RunDifficultyRules decoded;
            string reason;
            Check(DifficultyRulesWire.TryRead(block, 4, 32, true, out decoded, out reason)
                && decoded.Equals(original), "DIF1 contains the common rules payload");
            using (BinaryReader reader = new BinaryReader(new MemoryStream(block)))
            {
                Check(DifficultyContinuationWire.TryReadDif1Block(reader, out decoded, out reason)
                    && decoded.Equals(original) && reader.BaseStream.Position == 36, "DIF1 round trip: " + reason);
            }
            for (int length = 0; length < 36; length++)
                Reject(block, length, "DIF1 truncated at " + length);
            byte[] badMagic = (byte[])block.Clone();
            badMagic[0] ^= 1;
            Reject(badMagic, badMagic.Length, "DIF1 bad magic");
            block[4 + 5] = 0;
            Reject(block, block.Length, "DIF1 lobby player count");
        }

        private static void Legacy()
        {
            int[] seats = { 1, 2, 3, 4, 0, 9 };
            byte[] counts = { 1, 2, 3, 4, 1, 4 };
            for (int i = 0; i < seats.Length; i++)
            {
                RunDifficultyRules expected = RunDifficultyRules.CreateNormal();
                expected.ActiveFloorPlayerCount = counts[i];
                RunDifficultyRules migrated = DifficultyContinuationWire.CreateLegacyMigratedRules(seats[i]);
                string reason;
                Check(migrated.TryValidate(true, out reason) && migrated.Equals(expected),
                    "legacy Normal for " + seats[i] + " saved seats");
            }
        }

        private static void FloorLayout(string destination, bool custom, byte[] tail)
        {
            const int header = 28 + DifficultyRulesWire.ByteLength;
            byte[] name = Encoding.ASCII.GetBytes(destination);
            byte[] packet = new byte[header + name.Length + tail.Length];
            packet[4] = 0x0B;
            packet[6] = (byte)name.Length;
            packet[24] = custom ? (byte)4 : (byte)0;
            packet[25] = 1; // Resume is not part of the difficulty payload.
            Array.Copy(name, 0, packet, header, name.Length);
            Array.Copy(tail, 0, packet, header + name.Length, tail.Length);
            RunDifficultyRules rules = RunDifficultyRules.CreateHell();
            rules.ActiveFloorPlayerCount = 4;
            DifficultyRulesWire.Write(packet, 28, rules);

            RunDifficultyRules decoded;
            string reason;
            Check(header == 60 && packet[4] == 0x0B && packet[24] == (custom ? 4 : 0)
                && packet[25] == 1 && packet[26] == 0
                && packet[27] == 0 && packet[33] == 4
                && DifficultyRulesWire.TryRead(packet, 28, 32, true, out decoded, out reason)
                && decoded.Equals(rules), "0x0B rules at +28: " + destination);
            Check(Encoding.ASCII.GetString(packet, 60, packet[6]) == destination
                && packet.Length == 60 + packet[6] + tail.Length, "0x0B destination at +60: " + destination);
            if (tail.Length != 0)
                Check(BitConverter.ToString(packet, 60 + packet[6], 6) == "02-04-06-00-02-04",
                    "0x0B six rat directions follow the scene");
        }

        public static int Main()
        {
            Continuation();
            Legacy();
            FloorLayout("tt_castle", false, new byte[0]);
            FloorLayout("example:branch", true, new byte[0]);
            FloorLayout("ss_resourcefulrat", false, new byte[] { 2, 4, 6, 0, 2, 4 });
            Console.WriteLine("DIFFICULTY_RUN checks={0} passed={1} failed={2}", checks, checks - failures, failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
