#if !ETGM_DIFFICULTY_OFFLINE_TEST
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class ShutdownLogFlow
    {
        internal class State
        {
            internal float logAccumulator;
            internal LinkState lastLoggedLink;
            internal int lastLoggedPeerCount = -1;
            internal readonly StringBuilder datagramLossText = new StringBuilder(48);
            internal readonly StringBuilder peerLinkText = new StringBuilder(256);
        }
        private bool fileLogDirty;
        private float fileLogFlushIn = FileLogFlushSeconds;
        internal const int FileLogBufferSize = 16 * 1024;
        internal const float FileLogFlushSeconds = 1f;
        internal static StreamWriter OpenFileLog()
        {
                string dir = Path.Combine(Paths.PluginPath, "etgm_logs");
                Directory.CreateDirectory(dir);
                string name = "etgm_pid" + Process.GetCurrentProcess().Id + ".log";
                return new StreamWriter(Path.Combine(dir, name), false, Encoding.UTF8, FileLogBufferSize);
        }
        internal static bool ShouldLog(ref string text, ref float repeatAt, string message, float now, bool canRepeat, bool verbose)
        {
            if (verbose || !canRepeat) { text = null; repeatAt = 0f; }
            else
            {
                if (text == message && now < repeatAt) return false;
                text = message; repeatAt = now + 120f;
            }
            return true;
        }
        internal void WriteFileLog(ref StreamWriter fileLog, ManualLogSource Log, string msg, bool immediate)
        {
            if (fileLog == null) return;
            try
            {
                fileLog.Write(DateTime.Now.ToString("HH:mm:ss.fff"));
                fileLog.Write(' ');
                fileLog.WriteLine(msg);
                fileLogDirty = true;
            }
            catch (IOException error) { DisableFileLog(ref fileLog, Log, error); }
            if (immediate) FlushFileLog(ref fileLog, Log);
        }

        internal void TickFileLog(ref StreamWriter fileLog, ManualLogSource Log, float dt)
        {
            if (!fileLogDirty) return;
            fileLogFlushIn -= dt;
            if (fileLogFlushIn <= 0f) FlushFileLog(ref fileLog, Log);
        }

        internal void FlushFileLog(ref StreamWriter fileLog, ManualLogSource Log)
        {
            if (!fileLogDirty) return;
            fileLogDirty = false;
            fileLogFlushIn = FileLogFlushSeconds;
            try { fileLog.Flush(); }
            catch (IOException error) { DisableFileLog(ref fileLog, Log, error); }
        }

        internal void DisableFileLog(ref StreamWriter fileLog, ManualLogSource Log, IOException error)
        {
            StreamWriter writer = fileLog;
            fileLog = null;
            fileLogDirty = false;
            try { writer.Dispose(); } catch (IOException) { }
            Log.LogWarning("File log disabled: " + error.Message);
        }

        internal void CloseFileLog(ref StreamWriter fileLog, ManualLogSource Log, string message)
        {
            WriteFileLog(ref fileLog, Log, message, false);
            if (fileLog == null) return;
            StreamWriter writer = fileLog;
            fileLog = null;
            fileLogDirty = false;
            try { writer.Close(); }
            catch (IOException error) { Log.LogWarning("File log close failed: " + error.Message); }
        }
        internal static string DescribePoseDrops(long[] values, string[] PoseDropTokens)
        {
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < PoseDropTokens.Length; i++)
            {
                if (i > 0) text.Append(':');
                text.Append(PoseDropTokens[i]).Append(values[i]);
            }
            return text.ToString();
        }

        // V-1②：诊断读数 = 自报增量 − 解出增量，钳 0。
        internal static uint DatagramLossOf(EtgMultiplayerPlugin.Peer peer)
        {
            uint sent = peer.peerDatagramsSent > peer.datagramSentBase
                ? peer.peerDatagramsSent - peer.datagramSentBase : 0u;
            uint decoded = peer.peerDatagramsDecoded > peer.datagramDecodedBase
                ? peer.peerDatagramsDecoded - peer.datagramDecodedBase : 0u;
            return sent > decoded ? sent - decoded : 0u;
        }

        // V-1②：`slot:lost` 逐连接列（`0:` = 还没有槽位的对端，客户端到主机那一条就是它）。
        // 自带一块复用缓冲：调用点在 `TickLog` 的同一个 `sb` 链上，绝不能借用那一块。
        internal string DescribeDatagramLoss(State modLoggingShutdownTail, Dictionary<PeerHandle, EtgMultiplayerPlugin.Peer> peers)
        {
            if (peers.Count == 0) return "-";
            modLoggingShutdownTail.datagramLossText.Length = 0;
            bool first = true;
            foreach (KeyValuePair<PeerHandle, EtgMultiplayerPlugin.Peer> kv in peers)
            {
                if (!kv.Value.hasDatagramBaseline) continue;
                if (!first) modLoggingShutdownTail.datagramLossText.Append('/');
                first = false;
                modLoggingShutdownTail.datagramLossText.Append(kv.Value.assignedSlot).Append(':').Append(DatagramLossOf(kv.Value));
            }
            return first ? "-" : modLoggingShutdownTail.datagramLossText.ToString();
        }
        internal bool ShouldReport(State state, float dt, bool detailed, LinkState link, int count, ConfigEntry<float> cfgLogInterval)
        {
            state.logAccumulator -= dt;
            if (state.logAccumulator > 0f && (detailed || (state.lastLoggedLink == link && state.lastLoggedPeerCount == count))) return false;
            state.logAccumulator = detailed ? cfgLogInterval.Value : 30f;
            state.lastLoggedLink = link; state.lastLoggedPeerCount = count;
            return true;
        }
        // 第 16 轮（会话丢失定性，纯读数，不改行为）：一条连接的收发台账。环形缓冲，稳态零分配。
        internal static void NotePeerTrace(EtgMultiplayerPlugin.Peer peer, byte type, byte channel, bool tx, int LinkTraceSize)
        {
            if (peer == null) return;
            int slot = peer.traceWrites % LinkTraceSize;
            peer.trace[slot].at = Time.unscaledTime;
            peer.trace[slot].type = type;
            peer.trace[slot].channel = channel;
            peer.trace[slot].tx = tx;
            peer.traceWrites++;
        }

        internal static string ChannelLabel(byte channel)
        {
            switch ((ChannelId)channel)
            {
                case ChannelId.Control: return "control";
                case ChannelId.State: return "state";
                case ChannelId.Event: return "event";
                case ChannelId.Bulk: return "bulk";
            }
            return "?";
        }

        // 一条连接的最近收发记录，按时间顺序（`rx0x02/control@-1234ms`；负号 = 已经过去多久）。
        internal void AppendPeerTrace(StringBuilder sb, EtgMultiplayerPlugin.Peer peer, int LinkTraceSize)
        {
            if (peer == null || peer.traceWrites == 0) { sb.Append("-"); return; }
            int count = peer.traceWrites < LinkTraceSize ? peer.traceWrites : LinkTraceSize;
            int first = peer.traceWrites - count;
            float now = Time.unscaledTime;
            for (int i = 0; i < count; i++)
            {
                EtgMultiplayerPlugin.LinkTraceEntry entry = peer.trace[(first + i) % LinkTraceSize];
                if (i > 0) sb.Append(',');
                sb.Append(entry.tx ? "tx" : "rx").Append("0x").Append(entry.type.ToString("X2"))
                    .Append('/').Append(ChannelLabel(entry.channel))
                    .Append('@').Append(((entry.at - now) * 1000f).ToString("0")).Append("ms");
            }
        }

        // 一个连接的存活读数（两条边都要看得见）：
        // rxMs = 距最后一次**解出**它的数据报多少 ms（= `lastRx` 倒计时换算），
        // txMs = 距最后一次**成功发给它**多少 ms，
        // sent = 本端累计发给它的数据报数，dec = 本端累计从它解出的数据报数，
        // self = 它自己心跳里自报的累计发送数（V-1②；没有基线时打 `-`）。
        // "我们一直在发、它一条都没到"（sent 涨、dec 平）与"我们根本没在发"（txMs 一直涨）
        // 在这几个读数上是两种完全不同的形状。
        internal void AppendPeerLink(StringBuilder sb, PeerHandle handle, EtgMultiplayerPlugin.Peer peer, float now)
        {
            sb.Append("peer=").Append(handle);
            sb.Append(" slot=").Append(peer.assignedSlot);
            sb.Append(" rxMs=").Append((peer.lastRx * 1000f).ToString("0"));
            // 用户需求（2026-09-21）：这条连接测到的 RTT（心跳 ping/pong），`-1` = 还没测到。
            sb.Append(" rtt=").Append(peer.rttMs < 0f ? "-" : peer.rttMs.ToString("0"));
            sb.Append(" txMs=").Append(peer.lastTxAt < 0f ? "never"
                : ((now - peer.lastTxAt) * 1000f).ToString("0"));
            sb.Append(" sent=").Append(peer.datagramsSentTo);
            sb.Append(" dec=").Append(peer.peerDatagramsDecoded);
            sb.Append(" self=").Append(peer.hasDatagramBaseline ? peer.peerDatagramsSent.ToString() : "-");
        }

        internal string DescribePeerLinks(State modLoggingShutdownTail, Dictionary<PeerHandle, EtgMultiplayerPlugin.Peer> peers)
        {
            if (peers.Count == 0) return "-";
            modLoggingShutdownTail.peerLinkText.Length = 0;
            float now = Time.unscaledTime;
            bool first = true;
            foreach (KeyValuePair<PeerHandle, EtgMultiplayerPlugin.Peer> kv in peers)
            {
                if (!first) modLoggingShutdownTail.peerLinkText.Append(" | ");
                first = false;
                AppendPeerLink(modLoggingShutdownTail.peerLinkText, kv.Key, kv.Value, now);
            }
            return first ? "-" : modLoggingShutdownTail.peerLinkText.ToString();
        }
    }
}
#endif
