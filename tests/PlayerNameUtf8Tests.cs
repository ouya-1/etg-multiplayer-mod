using System;
using System.Text;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private string localPlayerName;
        private bool IsClient;
        private int mySlot;
        private static int checks, failures;

        private static void Check(bool condition, string label)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + label);
        }

        private static void CheckName(string value, string expected, string label)
        {
            string cleaned = SanitizePlayerName(value);
            Check(cleaned == expected, label + " keeps complete characters");
            Check(Encoding.UTF8.GetByteCount(cleaned) <= PlayerNameMaxBytes, label + " respects byte budget");
            Check(SanitizePlayerName(cleaned) == cleaned, label + " sanitizing is stable");
            EtgMultiplayerPlugin sender = new EtgMultiplayerPlugin { localPlayerName = value, IsClient = true, mySlot = 2 };
            byte[] packet = sender.BuildPlayerNamePacket();
            Check(packet.Length == 8 + packet[6] && packet[6] <= PlayerNameMaxBytes,
                label + " packet declares exact bounded payload length");
            Check(packet[5] == 2 && packet[7] == ProtocolRevision, label + " preserves slot and protocol");
            string received = null;
            try { received = new UTF8Encoding(false, true).GetString(packet, 8, packet[6]); }
            catch (DecoderFallbackException) { }
            Check(received == expected, label + " strict UTF8 receiver gets the same name");
        }

        public static int Main()
        {
            CheckName("Player", "Player", "short ascii");
            CheckName(new string('a', 30), new string('a', 24), "long ascii");
            CheckName(new string('地', 9), new string('地', 8), "aligned chinese");
            CheckName("a" + new string('地', 8), "a" + new string('地', 7), "split chinese last byte");
            CheckName("ab" + new string('地', 8), "ab" + new string('地', 7), "split chinese middle byte");
            CheckName(new string('a', 23) + "é", new string('a', 23), "split two byte character");
            CheckName(new string('a', 20) + "😀z", new string('a', 20) + "😀", "complete emoji at limit");
            CheckName(new string('a', 21) + "😀", new string('a', 21), "split emoji at byte three");
            CheckName(new string('a', 22) + "😀", new string('a', 22), "split emoji at byte two");
            CheckName(new string('a', 23) + "😀", new string('a', 23), "split emoji at byte one");
            CheckName(" \t地牢\r\n ", "地牢", "existing whitespace normalization");
            CheckName("", "", "empty name");
            Console.WriteLine("PLAYER_NAME_UTF8 checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
