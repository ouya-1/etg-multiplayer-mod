using System;
using System.Text;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte FoyerShortcutRequestKind = FoyerShortcutShapeWire.KindRequest;
        private const byte FoyerShortcutAnimateFlag = 1 << 0;
        private const byte FoyerShortcutDirRightFlag = 1 << 1;
        private const byte FoyerShortcutBossRushPaidFlag = 1 << 2;
        private const byte FoyerShortcutHasTargetFlag = 1 << 3;

        // Byte 7 carries direction or flags, never a protocol revision.
        internal static class FoyerShortcutWire
        {
            private const byte KindState = FoyerShortcutShapeWire.KindState;
            private const int MaxTargetBytes = FoyerShortcutShapeWire.MaxTargetBytes;

            internal static byte[] BuildRequest(byte slot, bool dirRight)
            {
                byte[] packet = new byte[WireProtocol.BasePacketSize];
                WritePacketHeader(packet, MsgFoyerShortcutSync, slot, Vector3.zero, 0, 0, 0);
                packet[6] = FoyerShortcutRequestKind;
                packet[7] = (byte)(dirRight ? 1 : 2);
                return packet;
            }

            internal static byte[] BuildState(ushort seq, bool animate, bool dirRight,
                bool bossRushPaid, int definedIndex, string targetLevelName)
            {
                byte[] targetBytes = string.IsNullOrEmpty(targetLevelName)
                    ? new byte[0]
                    : Encoding.UTF8.GetBytes(targetLevelName);
                int targetLen = targetBytes.Length > MaxTargetBytes ? MaxTargetBytes : targetBytes.Length;
                byte[] packet = new byte[FoyerShortcutShapeWire.StateLength(targetLen)];
                WritePacketHeader(packet, MsgFoyerShortcutSync, 0, Vector3.zero, 0, 0, 0);
                byte flags = 0;
                if (animate) flags |= FoyerShortcutAnimateFlag;
                if (dirRight) flags |= FoyerShortcutDirRightFlag;
                if (bossRushPaid) flags |= FoyerShortcutBossRushPaidFlag;
                if (definedIndex >= 0 || targetLen > 0) flags |= FoyerShortcutHasTargetFlag;
                packet[6] = KindState;
                packet[7] = flags;
                packet[8] = (byte)(seq & 0xFF);
                packet[9] = (byte)((seq >> 8) & 0xFF);
                int clampedIndex = definedIndex < -1 ? -1 : (definedIndex > 127 ? 127 : definedIndex);
                packet[10] = unchecked((byte)(sbyte)clampedIndex);
                packet[11] = (byte)targetLen;
                if (targetLen > 0) Buffer.BlockCopy(targetBytes, 0, packet, FoyerShortcutShapeWire.StateHeaderSize, targetLen);
                return packet;
            }

            internal static bool TryParseState(byte[] data, out ushort seq, out byte flags,
                out int definedIndex, out string targetLevelName)
            {
                seq = 0;
                flags = 0;
                definedIndex = -1;
                targetLevelName = "";
                if (data == null || data.Length < FoyerShortcutShapeWire.StateHeaderSize || data[4] != MsgFoyerShortcutSync
                    || data[6] != KindState) return false;
                flags = data[7];
                seq = (ushort)(data[8] | (data[9] << 8));
                definedIndex = unchecked((sbyte)data[10]);
                int targetLen = data[11];
                if (targetLen > MaxTargetBytes || FoyerShortcutShapeWire.StateHeaderSize + targetLen > data.Length) return false;
                if (targetLen > 0)
                    targetLevelName = Encoding.UTF8.GetString(data, FoyerShortcutShapeWire.StateHeaderSize, targetLen);
                return true;
            }

            internal static bool IsComplete(byte[] data, int offset, int length)
            {
                return FoyerShortcutShapeWire.IsComplete(data, offset, length);
            }
        }
    }
}
