using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Net;
#if !ETGM_DIFFICULTY_OFFLINE_TEST
using UnityEngine;
#endif

namespace EtgMultiplayer
{
    public static class DifficultySettlementFormat
    {
        public const byte ModeBitRainbow = 1 << 0;
        public const byte ModeBitTurbo = 1 << 1;
        public const byte ModeBitChallengeStandard = 1 << 2;
        public const byte ModeBitChallengeDouble = 1 << 3;
        public const byte ModeBitBlessedHint = 1 << 4;

        public static byte PackModesMask(RunDifficultyRules rules)
        {
            byte mask = 0;
            if (rules.HasFlag(RunDifficultyRules.FlagRainbow)) mask |= ModeBitRainbow;
            if (rules.HasFlag(RunDifficultyRules.FlagTurbo)) mask |= ModeBitTurbo;
            if (rules.ChallengeMode == 1) mask |= ModeBitChallengeStandard;
            else if (rules.ChallengeMode == 2) mask |= ModeBitChallengeDouble;
            if (rules.HasFlag(RunDifficultyRules.FlagBlessedHint)) mask |= ModeBitBlessedHint;
            return mask;
        }

        public static string FormatPresetLabel(byte presetId, bool chinese)
        {
            switch ((DifficultyPresetId)presetId)
            {
                case DifficultyPresetId.Normal: return chinese ? "普通" : "Normal";
                case DifficultyPresetId.Hard: return chinese ? "困难" : "Hard";
                case DifficultyPresetId.Hell: return chinese ? "地狱" : "Hell";
                case DifficultyPresetId.Custom: return chinese ? "自定义" : "Custom";
                default: return chinese ? "未知" : "Unknown";
            }
        }

        public static string FormatSettlementBadge(byte presetId, byte modesMask, bool chinese)
        {
            string preset = FormatPresetLabel(presetId, chinese);
            if (modesMask == 0) return preset;
            var text = new System.Text.StringBuilder(preset, 72);
            if ((modesMask & ModeBitRainbow) != 0) AppendMode(text, preset.Length, chinese ? "彩虹" : "Rainbow");
            if ((modesMask & ModeBitTurbo) != 0) AppendMode(text, preset.Length, chinese ? "涡轮" : "Turbo");
            if ((modesMask & ModeBitChallengeStandard) != 0)
                AppendMode(text, preset.Length, chinese ? "标准挑战" : "Challenge");
            if ((modesMask & ModeBitChallengeDouble) != 0)
                AppendMode(text, preset.Length, chinese ? "双倍挑战" : "Double Challenge");
            if ((modesMask & ModeBitBlessedHint) != 0)
                AppendMode(text, preset.Length, chinese ? "祝福提示" : "Blessed (hint)");
            return text.ToString();
        }

        private static void AppendMode(System.Text.StringBuilder text, int presetLength, string mode)
        {
            text.Append(text.Length == presetLength ? " · " : " / ").Append(mode);
        }
    }

#if !ETGM_DIFFICULTY_OFFLINE_TEST
    internal sealed class SettlementScoreboard
    {
        private bool pending, finalized, visible, nativePage;
        private byte[] packet;

        internal bool Pending { get { return pending; } }
        internal bool Finalized { get { return finalized; } }
        internal bool Visible { get { return visible; } }
        internal bool NativePage { get { return nativePage; } }
        internal bool HasPacket { get { return packet != null; } }

        internal void AwaitHostPacket() { pending = true; }
        internal void BeginDisplay() { pending = true; RefreshPageVisibility(); }
        internal void CommitFinalRows() { pending = false; finalized = true; }
        internal void RefreshPageVisibility() { visible = !nativePage; }
        internal void SelectResultPage(bool customPage) { nativePage = !customPage; visible = customPage; }
        internal void ReleaseNativePage() { nativePage = false; }
        internal void Hide() { visible = false; }
        internal void TogglePendingPage()
        {
            if (nativePage) Hide();
            else if (pending && !finalized) visible = !visible;
        }

        // The receive buffer and send callback both belong to the caller.
        // Keep the accepted bytes immutable across retries and corrections.
        internal void CacheFinalPacket(byte[] bytes) { packet = (byte[])bytes.Clone(); }
        internal byte[] CopyFinalPacket() { return packet == null ? null : (byte[])packet.Clone(); }
        internal void ForgetFinalPacket() { packet = null; }

        internal void BeginNextPast() { pending = false; finalized = false; }
        internal void ResetClientTerminal() { ForgetFinalPacket(); BeginNextPast(); }
        internal void ResetDisplayFlags() { pending = finalized = visible = false; }

        internal bool CanDrawResult { get { return visible && (pending || finalized); } }
        internal static bool HasCompleteRoster(int count) { return count == 4; }
        internal int IncomingRevisionDelta(uint revision, uint previous) { return unchecked((int)(revision - previous)); }
        internal bool CorrectionAdvances(bool alreadyPublished, long cut, long previous) { return !alreadyPublished || cut > previous; }
        internal bool CorrectionReady(long deferred) { return deferred == 0; }
        internal bool RememberAck(HashSet<Guid> acknowledged, Guid participant) { return acknowledged.Add(participant); }
        internal void DrawTeam<T>(TeamSettlementRenderer renderer, T page) where T : TeamSettlementRenderer.IPage
        {
            renderer.DrawTeamSettlement(page);
        }

        private const int MaxPeers = EtgMultiplayerPlugin.ScoreboardPeerLimit;
        private const uint Magic = EtgMultiplayerPlugin.ScoreboardMagic;
        private const byte ProtocolRevision = EtgMultiplayerPlugin.ScoreboardProtocol;

        internal interface IWireHost
        {
            void WriteSettlementRow(byte[] packet, int offset, int slot);
            byte settlementReason { get; }
            uint settlementRevision { get; }
            byte settlementConnectedMask { get; }
            byte settlementIntegrity { get; }
            uint settlementFreezeTick { get; }
            long settlementCommitCut { get; }
            uint settlementMembershipRevision { get; }
            Guid settlementId { get; }
            Guid settlementBranch { get; }
            long settlementIncompleteBacklog { get; }
            byte settlementUnconfirmedSlots { get; }
            byte settlementMissingSlots { get; }
            long settlementBossesKilled { get; }
            float settlementDurationSeconds { get; }
            byte FrozenDifficultyPresetId { get; }
            byte FrozenDifficultyModesMask { get; }
        }

        internal const byte MsgSettlement = 0x54;
        internal const int SettlementRecordSize = EtgMultiplayerPlugin.ScoreboardRowSize;
        internal const int SettlementHeaderSize = 92;
        internal const int SettlementChecksumOffset = 16;
        internal const int SettlementProtocolOffset = 13;
        internal const int SettlementIntegrityOffset = 14;
        internal const int SettlementFreezeTickOffset = 20;
        internal const int SettlementCommitCutOffset = 24;
        internal const int SettlementMembershipOffset = 32;
        internal const int SettlementIdOffset = 36;
        internal const int SettlementBranchOffset = 52;
        internal const int SettlementBacklogOffset = 68;
        internal const int SettlementBossesOffset = 76;
        internal const int SettlementDurationOffset = 84;
        internal const int SettlementDifficultyPresetOffset = 88;
        internal const int SettlementDifficultyModesOffset = 89;
        internal const int SettlementUnconfirmedOffset = 72;
        internal const int SettlementMissingOffset = 73;

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct SettlementBytes
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public uint Word;
            [System.Runtime.InteropServices.FieldOffset(0)] public float Seconds;
            [System.Runtime.InteropServices.FieldOffset(0)] public long Wide;
            [System.Runtime.InteropServices.FieldOffset(0)] private byte b0;
            [System.Runtime.InteropServices.FieldOffset(1)] private byte b1;
            [System.Runtime.InteropServices.FieldOffset(2)] private byte b2;
            [System.Runtime.InteropServices.FieldOffset(3)] private byte b3;
            [System.Runtime.InteropServices.FieldOffset(4)] private byte b4;
            [System.Runtime.InteropServices.FieldOffset(5)] private byte b5;
            [System.Runtime.InteropServices.FieldOffset(6)] private byte b6;
            [System.Runtime.InteropServices.FieldOffset(7)] private byte b7;

            public void CopyTo(byte[] packet, int offset, int size)
            {
                if (offset < 0) throw new ArgumentOutOfRangeException("offset");
                if (offset > packet.Length - size) throw new ArgumentException("packet");
                packet[offset] = b0;
                packet[offset + 1] = b1;
                packet[offset + 2] = b2;
                packet[offset + 3] = b3;
                if (size == 4) return;
                packet[offset + 4] = b4;
                packet[offset + 5] = b5;
                packet[offset + 6] = b6;
                packet[offset + 7] = b7;
            }
        }

        internal static void WriteSettlementValue(byte[] packet, int offset, uint value)
        {
            SettlementBytes bytes = new SettlementBytes();
            bytes.Word = value;
            bytes.CopyTo(packet, offset, 4);
        }

        internal static void WriteSettlementValue(byte[] packet, int offset, int value)
        {
            SettlementBytes bytes = new SettlementBytes();
            bytes.Word = unchecked((uint)value);
            bytes.CopyTo(packet, offset, 4);
        }

        internal static void WriteSettlementValue(byte[] packet, int offset, float value)
        {
            SettlementBytes bytes = new SettlementBytes();
            bytes.Seconds = value;
            bytes.CopyTo(packet, offset, 4);
        }

        internal static void WriteSettlementValue(byte[] packet, int offset, long value)
        {
            SettlementBytes bytes = new SettlementBytes();
            bytes.Wide = value;
            bytes.CopyTo(packet, offset, 8);
        }

        internal byte[] BuildSettlementPacket<T>(T host) where T : struct, IWireHost
        {
            byte[] packet = new byte[SettlementHeaderSize + 4 * SettlementRecordSize];
            WriteSettlementValue(packet, 0, Magic);
            packet[4] = MsgSettlement;
            packet[6] = 4;
            packet[7] = host.settlementReason;
            WriteSettlementValue(packet, 8, host.settlementRevision);
            packet[12] = host.settlementConnectedMask;
            packet[SettlementProtocolOffset] = ProtocolRevision;
            packet[SettlementIntegrityOffset] = host.settlementIntegrity;
            WriteSettlementValue(packet, SettlementFreezeTickOffset, host.settlementFreezeTick);
            WriteSettlementValue(packet, SettlementCommitCutOffset, host.settlementCommitCut);
            WriteSettlementValue(packet, SettlementMembershipOffset, host.settlementMembershipRevision);
            Array.Copy(host.settlementId.ToByteArray(), 0, packet, SettlementIdOffset, 16);
            Array.Copy(host.settlementBranch.ToByteArray(), 0, packet, SettlementBranchOffset, 16);
            // 未落地事务的**数量**也要上线：只标一位"不完整"，客户端那一侧就只能显示
            // "不完整（未落地事务 0）"——那正是这一批实测里三个客户端红掉的那两条。
            uint backlog = host.settlementIncompleteBacklog < 0L ? 0u
                : host.settlementIncompleteBacklog > uint.MaxValue ? uint.MaxValue
                : (uint)host.settlementIncompleteBacklog;
            WriteSettlementValue(packet, SettlementBacklogOffset, backlog);
            packet[SettlementUnconfirmedOffset] = host.settlementUnconfirmedSlots;
            packet[SettlementMissingOffset] = host.settlementMissingSlots;
            WriteSettlementValue(packet, SettlementBossesOffset, host.settlementBossesKilled);
            WriteSettlementValue(packet, SettlementDurationOffset, host.settlementDurationSeconds);
            packet[SettlementDifficultyPresetOffset] = host.FrozenDifficultyPresetId;
            packet[SettlementDifficultyModesOffset] = host.FrozenDifficultyModesMask;
            // 新建的 packet[90..92) 保持为零。
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                int offset = SettlementHeaderSize + slot * SettlementRecordSize;
                host.WriteSettlementRow(packet, offset, slot);
            }
            WriteSettlementValue(packet, SettlementChecksumOffset, SettlementChecksum(packet));
            return packet;
        }

        internal static uint SettlementChecksum(byte[] packet)
        {
            uint hash = 2166136261u;
            int end = SettlementHeaderSize + 4 * SettlementRecordSize;
            for (int i = 0; i < end && i < packet.Length; i++)
            {
                if (i >= SettlementChecksumOffset && i < SettlementChecksumOffset + 4) continue;
                hash ^= packet[i];
                hash *= 16777619u;
            }
            return hash;
        }

    }
#endif
}
