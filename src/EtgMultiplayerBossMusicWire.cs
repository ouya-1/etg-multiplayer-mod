using System;
using System.Text;

namespace EtgMultiplayer
{
    // #332/#236: host-authoritative boss music state. GenericIntroDoer picks the track on the HOST
    // (decompiled/GenericIntroDoer.cs:558-563, including SpecificIntroDoer.OverrideBossMusicEvent),
    // and the client never runs that intro, so without this channel the client either stays silent or
    // gets some other boss's theme. One shared channel for every boss instead of per-boss senders.
    //
    // State, not an event stream: the latest track + start/stop is re-broadcast, so a client that
    // joins late or reconnects lands on the CURRENT music instead of replaying history.
    // Envelope scope is RUN (WireProtocol.RunScopedTypes), not floor: the track is chosen during the
    // intro on one floor and must still be audible after the Past-scene transition.
    // Layout (90 bytes, fixed):
    // [0..3] magic | [4] 0xCF | [5] state(0 stop / 1 playing) | [6] flags(bit0 = victory ending)
    //   [7] revision. bit0 only has meaning on a stop frame: native EndBossMusic posts the victory
    //   theme while EndBossMusicNoVictory returns to the calm floor music, so the client must not
    //   pick one of them unconditionally (R41 used NoVictory for every stop).
    // [8..11] sequence u32 | [12..13] ownerEnemyId u16 (0 = room/global) | [14..15] reserved(=0)
    // [16..19] roomX i32 | [20..23] roomY i32 | [24..25] charCount u16 | [26..89] UTF-8 name (64 B max)
    // 64 bytes, not 22: "Play_MUS_Boss_Theme_Beholster" alone is 29, and the first build of this
    // channel silently produced NO start frame at all because Build() refused the real track name
    // (R40: "boss music host send refused" on every tick). The limit must cover authored Wwise event
    // names, and an over-limit name is logged by the sender instead of vanishing quietly.
    public static class BossMusicWire
    {
        public const byte Message = 0xCF;
        public const int Size = 90;
        public const int NameBytes = 64;
        public const byte Stopped = 0, Playing = 1;
        public const byte FlagVictory = 1;
        // #318/g2-direct-audio: `DraGunController` 在换阶段时**不走** `SwitchToBossMusic`，而是直接调
        // `DungeonMusicController.SwitchToDragunTwo()`（decompiled/DraGunController.cs:440/503），
        // 那个方法自己 `Stop_MUS_All` + `Play_MUS_Boss_Theme_Dragun_02`。同一条 0xCF 通道里用这个标志
        // 告诉客机"这不是一条普通曲目名，而是一次原生直接切曲"，客机就调**同一个原生方法**，
        // 保证 `m_cooldownTimerRemaining = -1`、`m_overrideMusic = true`、以及 emitter（GameManager）都一致。
        public const byte FlagDragunTwo = 2;
        private static readonly Encoding Text = new UTF8Encoding(false, true);

        public static bool Valid(byte[] data, byte revision)
        {
            return ValidRange(data, 0, data == null ? 0 : data.Length, revision);
        }

        internal static bool ValidRange(byte[] data, int packetOffset, int packetLength, byte revision)
        {
            if (data == null || packetLength != Size || BitConverter.ToUInt32(data, packetOffset + 0) != WireProtocol.Magic
                || data[packetOffset + 4] != Message || (data[packetOffset + 5] != Stopped && data[packetOffset + 5] != Playing)
                || (data[packetOffset + 6] & ~(FlagVictory | FlagDragunTwo)) != 0
                // victory 只在 stop 帧、dragunTwo 只在 play 帧，两者互斥（断言在 Build 里同构）。
                || (data[packetOffset + 5] == Playing && (data[packetOffset + 6] & FlagVictory) != 0)
                || (data[packetOffset + 5] == Stopped && (data[packetOffset + 6] & FlagDragunTwo) != 0)
                || data[packetOffset + 7] != revision || data[packetOffset + 14] != 0 || data[packetOffset + 15] != 0) return false;
            if (BitConverter.ToUInt32(data, packetOffset + 8) == 0) return false;
            int roomX = BitConverter.ToInt32(data, packetOffset + 16), roomY = BitConverter.ToInt32(data, packetOffset + 20);
            if (roomX < -10000 || roomX > 10000 || roomY < -10000 || roomY > 10000) return false;
            int count = BitConverter.ToUInt16(data, packetOffset + 24);
            if (count > NameBytes) return false;
            if (data[packetOffset + 5] == Playing && count == 0) return false;
            if (data[packetOffset + 5] == Stopped && count != 0) return false;
            for (int i = 26 + count; i < Size; i++) if (data[packetOffset + i] != 0) return false;
            if (count == 0) return true;
            try
            {
                string name = Text.GetString(data, packetOffset + 26, count);
                if (name.Length == 0 || name.IndexOf('\0') >= 0) return false;
                for (int i = 0; i < name.Length; i++)
                    if (char.IsControl(name[i])) return false;
            }
            catch (DecoderFallbackException) { return false; }
            return true;
        }

        public static byte[] Build(byte state, uint sequence, ushort ownerId, int roomX, int roomY,
            string name, byte revision, bool victory = false, bool dragunTwo = false)
        {
            byte[] packet = new byte[Size];
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), packet, 4);
            packet[4] = Message;
            packet[5] = state;
            packet[6] = (byte)((state == Stopped && victory ? FlagVictory : 0)
                | (state == Playing && dragunTwo ? FlagDragunTwo : 0));
            packet[7] = revision;
            Array.Copy(BitConverter.GetBytes(sequence), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(ownerId), 0, packet, 12, 2);
            Array.Copy(BitConverter.GetBytes(roomX), 0, packet, 16, 4);
            Array.Copy(BitConverter.GetBytes(roomY), 0, packet, 20, 4);
            if (state == Playing && !string.IsNullOrEmpty(name))
            {
                byte[] bytes = Text.GetBytes(name);
                if (bytes.Length > NameBytes) return null;
                Array.Copy(BitConverter.GetBytes((ushort)bytes.Length), 0, packet, 24, 2);
                Array.Copy(bytes, 0, packet, 26, bytes.Length);
            }
            return packet;
        }

        public static string ReadName(byte[] data)
        {
            int count = BitConverter.ToUInt16(data, 24);
            return count <= 0 ? "" : Text.GetString(data, 26, count);
        }
    }
}
