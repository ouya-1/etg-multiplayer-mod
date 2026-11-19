using System;
using System.Collections.Generic;
using EtgMultiplayer.SteamSocketsTests;
using Steamworks;

namespace EtgMultiplayer
{
    // 方案 §14.1 T17/T21 的产品入口离线用例：沿用 `test_steam_binding.ps1` 的「产品方法抽取」手法。
    //
    // 缺口：决定「哪一片检查点能推进发送游标」的是 `SendCheckpointChunks`（P4/方案 §10.5），它住在
    // `src/EtgMultiplayerCheckpointTransfer.cs` —— 该文件依赖 UnityEngine（Time/GameManager），离线
    // 编不了。`test_checkpoint_sender.ps1` 把**当前**源码里的
    //   SendCheckpointChunks / BuildCheckpointPacket / CheckpointSender / 五个检查点常量
    // 原样抽出来并校验抽取条数；本文件只补它们引用的成员：`Time` 输入桩、发送边界脚本桩
    // （`TrySendTo`）、以及产品里那两个计数器（`src/EtgMultiplayerCheckpointTransfer.cs:20`）。
    //
    // 诚实边界：这里没有 Steam、没有网络。`SteamSocketsTransport`、`CheckpointRetryPolicy`、
    // `PeerHandle` 都是真实产品代码，native 层是 DTO 级假件，`TrySendTo` 是**脚本桩**。所以 exit 0
    // 只等于「游标推进/重发抑制规则按方案执行」，不等于真机上的检查点恢复可用。

    internal static class Time
    {
        internal static float unscaledTime;
        internal static float realtimeSinceStartup { get { return unscaledTime; } }
    }

    internal static class CheckpointAssert
    {
        internal static void True(bool condition, string message)
        {
            if (!condition) throw new Exception("checkpoint sender assertion failed: " + message);
        }

        internal static void Equal(long expected, long actual, string message)
        {
            if (expected != actual)
                throw new Exception("checkpoint sender assertion failed: " + message
                    + " (expected " + expected.ToString() + ", got " + actual.ToString() + ")");
        }

        internal static void EqualFloat(float expected, float actual, string message)
        {
            if (expected != actual)
                throw new Exception("checkpoint sender assertion failed: " + message
                    + " (expected " + expected.ToString() + ", got " + actual.ToString() + ")");
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        // 抽取的方法会写这两个计数：产品里声明在 `src/EtgMultiplayerCheckpointTransfer.cs:20`，
        // 由 dump（`:sock…`/检查点段）读数。这里按同形声明，供断言。
        internal long checkpointSenderPasses, checkpointSenderPassSuppressed;

        // `src/EtgMultiplayerMod.cs:387` 的同形镜像：被测方法用它判断"这条连接是不是 Sockets"。
        private ITransport activeTransport;
        private TransportKind activeTransportKind;

        // ---------------------------------------------------------------- 发送边界的脚本桩
        internal readonly List<byte[]> checkpointPackets = new List<byte[]>();
        internal readonly List<SendResult> checkpointResults = new List<SendResult>();
        internal int checkpointSends;
        // 每个用例都必须把该次调用会引发的尝试全部脚本化：没脚本化却真的发起了一次尝试，说明用例
        // 对"循环会走几步"的期望写错了。宁可让它可见（并像产品那样停住循环），也不要默认"发成功"
        // 把用例喂过去——默认 Sent 会在一次调用里把整份 payload 走完。
        internal int checkpointUnscriptedSends;

        private SendResult TrySendTo(byte[] pkt, PeerHandle to)
        {
            checkpointSends++;
            checkpointPackets.Add(pkt);
            if (checkpointResults.Count == 0)
            {
                checkpointUnscriptedSends++;
                return SendResult.Failed;
            }
            SendResult result = checkpointResults[0];
            checkpointResults.RemoveAt(0);
            return result;
        }

        // ---------------------------------------------------------------- 场景

        internal sealed class CheckpointScene
        {
            internal EtgMultiplayerPlugin Plugin;
            internal FakeBridge Fake;
            internal SteamSocketsTransport Transport;
            internal PeerHandle Peer;
            internal double ClockSeconds;
        }

        internal static CheckpointScene CheckpointSceneNew(SteamBackendKind backend)
        {
            CheckpointScene scene = new CheckpointScene();
            scene.Fake = new FakeBridge();
            scene.Transport = new SteamSocketsTransport(scene.Fake.Exports, FakeBridge.Token,
                delegate { return scene.ClockSeconds; });
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            scene.Plugin = plugin;
            plugin.activeTransportKind = backend == SteamBackendKind.None ? TransportKind.Udp : TransportKind.Steam;
            if (backend == SteamBackendKind.LegacyP2P)
            {
                SteamP2PTransport legacy = new SteamP2PTransport();
                scene.Peer = legacy.HandleFor(new CSteamID(76561198000000001UL));
                plugin.activeTransport = legacy;
            }
            if (backend == SteamBackendKind.Sockets)
            {
                string error = "";
                PeerHandle peer;
                CheckpointAssert.True(scene.Transport.BeginConnect(76561198000000001UL, 17, 1, 1, out peer, out error),
                    "begin connect: " + error);
                scene.Fake.MakeConnected(scene.Fake.LastConnection());
                scene.Transport.PumpEvents();
                SteamPeerEvent ev;
                CheckpointAssert.True(scene.Transport.TryDequeueEvent(out ev), "the dial never reported Connected");
                scene.Peer = peer;
                plugin.activeTransport = scene.Transport;
            }
            return scene;
        }

        internal static byte[] CheckpointPayload(int size)
        {
            byte[] payload = new byte[size];
            for (int i = 0; i < size; i++) payload[i] = (byte)(i % 251);
            return payload;
        }

        private static void CheckpointSend(EtgMultiplayerPlugin plugin, CheckpointSender sender,
            PeerHandle endpoint, float now)
        {
            Time.unscaledTime = now;
            plugin.SendCheckpointChunks(sender, CheckpointUpload, 1, 7u, 3,
                Guid.Empty, Guid.Empty, Guid.Empty, endpoint);
        }

        // ---------------------------------------------------------------- C01（T17/T21）

        // 游标只在真的交出去（Sent/BufferConsumed）时前进；被拒的四种结果都把这一片留在原处。
        // 每次调用都把"停住循环"的那一次脚本化成 WouldBlock：产品在非 Sent/BufferConsumed 时 break，
        // 所以一次调用引发的尝试次数完全由脚本决定。
        internal static void CheckpointCaseC01()
        {
            CheckpointScene scene = CheckpointSceneNew(SteamBackendKind.None);
            EtgMultiplayerPlugin plugin = scene.Plugin;
            byte[] payload = CheckpointPayload(CheckpointChunkBytes * 3);
            CheckpointSender sender = new CheckpointSender(payload);

            Time.unscaledTime = 0f;
            plugin.checkpointResults.Add(SendResult.Sent);
            plugin.checkpointResults.Add(SendResult.WouldBlock);
            plugin.SendCheckpointChunks(sender, CheckpointUpload, 1, 7u, 3,
                Guid.Empty, Guid.Empty, Guid.Empty, default(PeerHandle));
            CheckpointAssert.Equal(CheckpointChunkBytes, sender.cursor,
                "the first chunk advances the cursor after it was really handed over");
            CheckpointAssert.Equal(2, plugin.checkpointSends, "one chunk goes out, the refusal stops the loop");
            byte[] first = plugin.checkpointPackets[0];
            CheckpointAssert.Equal(CheckpointHeaderSize + CheckpointChunkBytes, first.Length,
                "a full chunk packet carries header + chunk bytes");
            CheckpointAssert.Equal(0, BitConverter.ToInt32(first, 68), "the first chunk starts at offset 0");
            CheckpointAssert.Equal(payload.Length, BitConverter.ToInt32(first, 64),
                "the packet announces the whole payload size the receiver must assemble");
            CheckpointAssert.Equal(CheckpointUpload, first[5], "the checkpoint kind survives into the packet");
            for (int i = 0; i < CheckpointChunkBytes; i++)
                CheckpointAssert.Equal(payload[i], first[CheckpointHeaderSize + i], "the chunk bytes are the payload's");
            CheckpointAssert.Equal(CheckpointChunkBytes, BitConverter.ToInt32(plugin.checkpointPackets[1], 68),
                "the refused chunk is built from the cursor it did not move");

            plugin.checkpointResults.Add(SendResult.BufferConsumed);
            plugin.checkpointResults.Add(SendResult.WouldBlock);
            CheckpointSend(plugin, sender, default(PeerHandle), 1f);
            CheckpointAssert.Equal(CheckpointChunkBytes * 2, sender.cursor,
                "BufferConsumed is a delivery too, so the cursor advances");

            // 四种"没送出去"的结果：游标必须原地不动（否则接收端拿到的基线带洞且补不上）。
            plugin.checkpointResults.Add(SendResult.WouldBlock);
            CheckpointSend(plugin, sender, default(PeerHandle), 2f);
            CheckpointAssert.Equal(CheckpointChunkBytes * 2, sender.cursor,
                "WouldBlock must not advance the cursor (plan 10.1/10.3)");
            plugin.checkpointResults.Add(SendResult.NotConnected);
            CheckpointSend(plugin, sender, default(PeerHandle), 3f);
            CheckpointAssert.Equal(CheckpointChunkBytes * 2, sender.cursor, "NotConnected must not advance the cursor");
            plugin.checkpointResults.Add(SendResult.Dropped);
            CheckpointSend(plugin, sender, default(PeerHandle), 4f);
            CheckpointAssert.Equal(CheckpointChunkBytes * 2, sender.cursor, "a dropped chunk must be retried in place");
            CheckpointAssert.Equal(0, sender.passes, "no pass was completed yet");

            // 同一片重试：偏移量必须还是原来那一片，不是"往前挪一格"。
            CheckpointAssert.Equal(CheckpointChunkBytes * 2, BitConverter.ToInt32(plugin.checkpointPackets[6], 68),
                "the retry re-sends the same chunk that was refused, not the next one");

            // 最后一片交完 ⇒ 游标折回 0 且记一趟完成（折回是"一趟完成"的唯一判据）。
            plugin.checkpointResults.Add(SendResult.Sent);
            CheckpointSend(plugin, sender, default(PeerHandle), 5f);
            CheckpointAssert.Equal(0, sender.cursor, "the cursor wraps around when the whole payload went out");
            CheckpointAssert.Equal(1, sender.passes, "wrapping the cursor completes exactly one pass");
            CheckpointAssert.EqualFloat(5f, sender.passCompletedAt, "the pass completion time is recorded");
            CheckpointAssert.Equal(1, plugin.checkpointSenderPasses, "the dump counter follows the passes");
            CheckpointAssert.Equal(8, plugin.checkpointSends, "the final chunk ends this tick without another send");
            CheckpointAssert.Equal(0, plugin.checkpointUnscriptedSends, "the case scripted every attempt it caused");
        }

        // ---------------------------------------------------------------- C02（T17）

        // 末片可以短于 896B：包长按实际剩余字节走，offset 是当前游标。
        internal static void CheckpointCaseC02()
        {
            CheckpointScene scene = CheckpointSceneNew(SteamBackendKind.None);
            EtgMultiplayerPlugin plugin = scene.Plugin;
            byte[] payload = CheckpointPayload(CheckpointChunkBytes * 2 + 100);
            CheckpointSender sender = new CheckpointSender(payload);
            plugin.checkpointResults.Add(SendResult.Sent);
            plugin.checkpointResults.Add(SendResult.Sent);
            plugin.checkpointResults.Add(SendResult.Sent);
            CheckpointSend(plugin, sender, default(PeerHandle), 0f);
            CheckpointAssert.Equal(3, plugin.checkpointSends,
                "the per-call budget covers exactly the three chunks of this payload");
            CheckpointAssert.Equal(0, sender.cursor, "…and the payload is complete, so the cursor wraps");
            byte[] last = plugin.checkpointPackets[2];
            CheckpointAssert.Equal(CheckpointHeaderSize + 100, last.Length, "the short last chunk sets the packet length");
            CheckpointAssert.Equal(CheckpointChunkBytes * 2, BitConverter.ToInt32(last, 68),
                "…and keeps the cursor offset it was built from");
            for (int i = 0; i < 100; i++)
                CheckpointAssert.Equal(payload[CheckpointChunkBytes * 2 + i], last[CheckpointHeaderSize + i],
                    "the tail bytes are the payload's tail");
            CheckpointAssert.Equal(1, sender.passes, "a two-and-a-bit payload completes one pass");
            CheckpointAssert.Equal(0, plugin.checkpointUnscriptedSends,
                "the budget ends before an unscripted attempt is made");
        }

        // ---------------------------------------------------------------- C03（T17：不忙重试）

        // 0.1s 节流：同一帧内连续调用不会重复发包；节流点之前的调用一律被拒，过了节流点才允许。
        internal static void CheckpointCaseC03()
        {
            CheckpointScene scene = CheckpointSceneNew(SteamBackendKind.None);
            EtgMultiplayerPlugin plugin = scene.Plugin;
            CheckpointSender sender = new CheckpointSender(CheckpointPayload(CheckpointChunkBytes * 4));
            plugin.checkpointResults.Add(SendResult.Sent);
            plugin.checkpointResults.Add(SendResult.WouldBlock);
            CheckpointSend(plugin, sender, default(PeerHandle), 5f);
            CheckpointAssert.Equal(2, plugin.checkpointSends, "one chunk goes out plus the refusal that stops the loop");
            CheckpointAssert.Equal(CheckpointChunkBytes, sender.cursor, "the payload is far from complete");
            CheckpointSend(plugin, sender, default(PeerHandle), 5f);
            CheckpointAssert.Equal(2, plugin.checkpointSends, "a second call in the same frame must not busy-retry");
            float paced = sender.nextSend;
            CheckpointSend(plugin, sender, default(PeerHandle), 5.05f);
            CheckpointAssert.Equal(2, plugin.checkpointSends,
                "a call just before the throttle point must still be refused (no busy retry)");
            CheckpointAssert.EqualFloat(paced, sender.nextSend, "a refused call must not push the throttle out");
            CheckpointAssert.True(paced > 5.05f && paced <= 5.2f,
                "the throttle point sits between the refused call and the paced retry");
            plugin.checkpointResults.Add(SendResult.Sent);
            plugin.checkpointResults.Add(SendResult.WouldBlock);
            CheckpointSend(plugin, sender, default(PeerHandle), 5.2f);
            CheckpointAssert.Equal(4, plugin.checkpointSends, "past the throttle point the paced retry is allowed");
            CheckpointAssert.Equal(CheckpointChunkBytes * 2, sender.cursor, "…and it advances one more chunk");
            CheckpointAssert.Equal(0, plugin.checkpointUnscriptedSends, "the case scripted every attempt it caused");
        }

        // ---------------------------------------------------------------- C04（T17/T19：重复趟抑制）

        // Sockets + 健康连接：整份交完一趟之后不再无脑重发，只保留"丢回执"的安全网（3s）。
        // 这一趟刻意在 `Time.unscaledTime == 0f` 完成：0f 是合法时刻，不能被当成"还没完成过"。
        internal static void CheckpointCaseC04()
        {
            CheckpointScene scene = CheckpointSceneNew(SteamBackendKind.Sockets);
            EtgMultiplayerPlugin plugin = scene.Plugin;
            CheckpointSender sender = new CheckpointSender(CheckpointPayload(CheckpointChunkBytes));
            plugin.checkpointResults.Add(SendResult.Sent);
            CheckpointSend(plugin, sender, scene.Peer, 0f);
            CheckpointAssert.Equal(1, sender.passes, "the single chunk completes one pass");
            CheckpointAssert.EqualFloat(0f, sender.passCompletedAt, "…and records the timestamp it really finished at");
            CheckpointAssert.Equal(1, plugin.checkpointSends, "…and it took one send");

            plugin.checkpointResults.Add(SendResult.Sent);
            CheckpointSend(plugin, sender, scene.Peer, 0.5f);
            CheckpointAssert.Equal(1, plugin.checkpointSends,
                "a healthy Sockets connection must not repeat the pass immediately (plan 10.5)");
            CheckpointAssert.Equal(1, plugin.checkpointSenderPassSuppressed, "…and the suppression is counted");
            CheckpointAssert.Equal(1, plugin.checkpointResults.Count,
                "…without consuming the scripted result (nothing was attempted)");
            CheckpointAssert.Equal(1, sender.passes, "the suppressed call completes no new pass");
            CheckpointAssert.True(!scene.Transport.IsPeerCongested(scene.Peer),
                "the peer must be healthy for this case to mean anything");

            CheckpointSend(plugin, sender, scene.Peer, 3.5f);
            CheckpointAssert.Equal(2, plugin.checkpointSends,
                "past the lost-receipt safety interval the repeat is allowed again");
            CheckpointAssert.Equal(2, sender.passes, "…and it does complete another pass");
            CheckpointAssert.Equal(1, plugin.checkpointSenderPassSuppressed, "no new suppression was counted");
            CheckpointAssert.Equal(0, plugin.checkpointUnscriptedSends, "the case scripted every attempt it caused");
        }

        // ---------------------------------------------------------------- C05（T17/T21）

        internal static void CheckpointCaseC05()
        {
            CheckpointScene udp = CheckpointSceneNew(SteamBackendKind.None);
            EtgMultiplayerPlugin udpPlugin = udp.Plugin;
            CheckpointSender udpSender = new CheckpointSender(CheckpointPayload(CheckpointChunkBytes));
            udpPlugin.checkpointResults.Add(SendResult.Sent);
            CheckpointSend(udpPlugin, udpSender, default(PeerHandle), 0f);
            udpPlugin.checkpointResults.Add(SendResult.Sent);
            CheckpointSend(udpPlugin, udpSender, default(PeerHandle), 0.1f);
            CheckpointAssert.Equal(2, udpPlugin.checkpointSends,
                "a transport that can lose chunks keeps the producer's retry immediately");
            CheckpointAssert.Equal(0, udpPlugin.checkpointSenderPassSuppressed,
                "…and nothing is suppressed on that path");
            CheckpointAssert.Equal(0, udpPlugin.checkpointUnscriptedSends,
                "the case scripted every attempt the UDP path caused");

            CheckpointScene sockets = CheckpointSceneNew(SteamBackendKind.Sockets);
            EtgMultiplayerPlugin plugin = sockets.Plugin;
            CheckpointSender sender = new CheckpointSender(CheckpointPayload(CheckpointChunkBytes));
            plugin.checkpointResults.Add(SendResult.Sent);
            CheckpointSend(plugin, sender, sockets.Peer, 0f);
            CheckpointAssert.Equal(1, sender.passes, "the pass completed on the sockets connection");

            // 真实回压：由 adapter 的 WouldBlock 锁存（P3 §8.4 的拥堵状态机）。
            sockets.Fake.Script_Send = FakeBridge.SendOutcome.LimitExceeded;
            TransportSendPolicy policy = new TransportSendPolicy();
            policy.Channel = ChannelId.Bulk;
            policy.Delivery = DeliveryKind.Reliable;
            CheckpointAssert.Equal((long)SendResult.WouldBlock,
                (long)sockets.Transport.TrySend(sockets.Peer, policy, new byte[8], 0, 8),
                "the scripted limit must surface as WouldBlock");
            CheckpointAssert.True(sockets.Transport.IsPeerCongested(sockets.Peer), "…and latch the peer as congested");

            plugin.checkpointResults.Add(SendResult.Sent);
            CheckpointSend(plugin, sender, sockets.Peer, 0.1f);
            CheckpointAssert.Equal(2, plugin.checkpointSends,
                "a congested connection keeps repeating immediately instead of waiting for the safety interval");
            CheckpointAssert.Equal(0, plugin.checkpointSenderPassSuppressed,
                "…so nothing is suppressed on that path either");
            CheckpointAssert.Equal(0, plugin.checkpointUnscriptedSends,
                "the case scripted every attempt the congested sockets path caused");
        }

        internal static void CheckpointPassMatrix(SteamBackendKind backend, int fullChunks, int tailBytes, byte kind)
        {
            CheckpointScene scene = CheckpointSceneNew(backend);
            EtgMultiplayerPlugin plugin = scene.Plugin;
            byte[] payload = CheckpointPayload(CheckpointChunkBytes * fullChunks + tailBytes);
            CheckpointSender sender = new CheckpointSender(payload);
            int chunkCount = fullChunks + (tailBytes > 0 ? 1 : 0);
            float now = 0f;
            for (int pass = 0; pass < 2; pass++)
            {
                int completedChunks = 0;
                int tick = 0;
                while (completedChunks < chunkCount)
                {
                    tick++;
                    int previousSends = plugin.checkpointSends;
                    for (int attempt = 0; attempt < 24; attempt++) plugin.checkpointResults.Add(SendResult.Sent);
                    Time.unscaledTime = now;
                    plugin.SendCheckpointChunks(sender, kind, 1, 7u, 3,
                        Guid.Empty, Guid.Empty, Guid.Empty, scene.Peer);
                    int expectedSends = Math.Min(24, chunkCount - completedChunks);
                    int actualSends = plugin.checkpointSends - previousSends;
                    List<int> offsets = new List<int>();
                    for (int packetIndex = previousSends; packetIndex < plugin.checkpointSends; packetIndex++)
                        offsets.Add(BitConverter.ToInt32(plugin.checkpointPackets[packetIndex], 68));
                    Console.WriteLine("TRACE backend=" + backend + " fullChunks=" + fullChunks
                        + " tailBytes=" + tailBytes + " kind=" + kind + " pass=" + (pass + 1)
                        + " tick=" + tick + " expected=" + expectedSends + " actual=" + actualSends
                        + " offsets=" + string.Join(",", offsets));
                    CheckpointAssert.Equal(expectedSends, actualSends,
                        "pass " + (pass + 1) + " tick " + tick + " must stop at the tail, without overlapping the next pass");
                    for (int packetIndex = 0; packetIndex < expectedSends; packetIndex++)
                    {
                        byte[] packet = plugin.checkpointPackets[previousSends + packetIndex];
                        int expectedOffset = (completedChunks + packetIndex) * CheckpointChunkBytes;
                        int expectedBytes = Math.Min(CheckpointChunkBytes, payload.Length - expectedOffset);
                        CheckpointAssert.Equal(expectedOffset, BitConverter.ToInt32(packet, 68),
                            "every chunk is sent once, in order, with no gap or overlap");
                        CheckpointAssert.Equal(payload.Length, BitConverter.ToInt32(packet, 64), "whole payload length");
                        CheckpointAssert.Equal(CheckpointHeaderSize + expectedBytes, packet.Length, "chunk length");
                        CheckpointAssert.Equal(kind, packet[5], "upload/restore kind");
                        for (int byteIndex = 0; byteIndex < expectedBytes; byteIndex++)
                            CheckpointAssert.Equal(payload[expectedOffset + byteIndex], packet[CheckpointHeaderSize + byteIndex],
                                "chunk payload content at offset " + (expectedOffset + byteIndex));
                    }
                    completedChunks += expectedSends;
                    bool completed = completedChunks == chunkCount;
                    CheckpointAssert.Equal(completed ? 0 : completedChunks * CheckpointChunkBytes, sender.cursor,
                        "the cursor wraps only after the last accepted chunk");
                    CheckpointAssert.Equal(pass + (completed ? 1 : 0), sender.passes, "one completion per whole payload");
                    CheckpointAssert.Equal(sender.passes, plugin.checkpointSenderPasses, "pass counter");
                    if (completed) CheckpointAssert.EqualFloat(now, sender.passCompletedAt, "completion timestamp");
                    Time.unscaledTime = now;
                    plugin.SendCheckpointChunks(sender, kind, 1, 7u, 3,
                        Guid.Empty, Guid.Empty, Guid.Empty, scene.Peer);
                    CheckpointAssert.Equal(previousSends + expectedSends, plugin.checkpointSends, "same tick remains paced");
                    plugin.checkpointResults.Clear();
                    now = sender.nextSend;
                }
                CheckpointAssert.Equal((pass + 1) * chunkCount, plugin.checkpointSends,
                    "a complete pass contains exactly the payload's chunks");
                CheckpointAssert.Equal(0, plugin.checkpointUnscriptedSends, "all attempts were scripted");
                if (backend != SteamBackendKind.None && pass == 0)
                {
                    int previousSends = plugin.checkpointSends;
                    CheckpointSend(plugin, sender, scene.Peer, sender.nextSend);
                    CheckpointAssert.Equal(previousSends, plugin.checkpointSends, "reliable repeat at 100ms is suppressed");
                    CheckpointAssert.Equal(1, plugin.checkpointSenderPassSuppressed, "reliable suppression counter");
                    now = sender.passCompletedAt + 3f;
                }
            }
        }

        internal static void CheckpointLegacyPolicy()
        {
            CheckpointScene scene = CheckpointSceneNew(SteamBackendKind.LegacyP2P);
            EtgMultiplayerPlugin plugin = scene.Plugin;
            CheckpointAssert.True(plugin.activeTransport is SteamP2PTransport, "Legacy uses the actual product adapter");
            CheckpointAssert.True(!(plugin.activeTransport is SteamSocketsTransport), "Legacy is not a Sockets instance");
            CheckpointSender sender = new CheckpointSender(CheckpointPayload(CheckpointChunkBytes));
            foreach (byte kind in new byte[] { CheckpointUpload, CheckpointRestore })
            {
                byte[] packet = BuildCheckpointPacket(kind, 1, 7u, 3,
                    Guid.Empty, Guid.Empty, Guid.Empty, sender, 0);
                TransportOpcodePolicy row;
                CheckpointAssert.True(EtgMultiplayerTransportPolicy.TryGet(packet[4], out row), "checkpoint policy exists");
                CheckpointAssert.Equal((long)ChannelId.Bulk, (long)row.Channel, "checkpoint policy selects Bulk");
                CheckpointAssert.Equal((long)DeliveryKind.Reliable, (long)row.Delivery, "checkpoint policy selects Reliable");
                TransportSendPolicy policy = new TransportSendPolicy { Channel = row.Channel, Delivery = row.Delivery };
                SteamNetworking.Reset();
                CheckpointAssert.Equal((long)SendResult.Sent,
                    (long)plugin.activeTransport.TrySend(scene.Peer, policy, packet, 0, packet.Length),
                    "the actual Legacy adapter accepts the checkpoint policy");
                CheckpointAssert.Equal(1, SteamNetworking.Sends.Count, "one SDK send");
                CheckpointAssert.Equal((long)EP2PSend.k_EP2PSendReliableWithBuffering,
                    (long)SteamNetworking.Sends[0].SendType, "Legacy maps checkpoint delivery to a reliable SDK mode");
                CheckpointAssert.Equal((long)ChannelId.Bulk, SteamNetworking.Sends[0].Channel, "Legacy Bulk channel");
            }
            plugin.activeTransport.Dispose();
        }

        internal static void CheckpointRepeatBoundary(SteamBackendKind backend, float completedAt, float delay)
        {
            CheckpointScene scene = CheckpointSceneNew(backend);
            EtgMultiplayerPlugin plugin = scene.Plugin;
            CheckpointSender sender = new CheckpointSender(CheckpointPayload(CheckpointChunkBytes));
            plugin.checkpointResults.Add(SendResult.Sent);
            CheckpointSend(plugin, sender, scene.Peer, completedAt);
            CheckpointAssert.Equal(1, sender.passes, "initial pass completes");
            CheckpointAssert.EqualFloat(completedAt, sender.passCompletedAt, "zero and nonzero completion times are valid");
            plugin.checkpointResults.Add(SendResult.Sent);
            CheckpointSend(plugin, sender, scene.Peer, completedAt + delay);
            bool paced = completedAt + delay < completedAt + 0.1f;
            bool repeat = !paced && (backend == SteamBackendKind.None || delay >= 3f);
            CheckpointAssert.Equal(repeat ? 2 : 1, plugin.checkpointSends,
                backend + " repeat boundary at " + delay + " seconds after completion " + completedAt);
            CheckpointAssert.Equal(repeat ? 2 : 1, sender.passes, "suppression cannot complete another pass");
            CheckpointAssert.Equal(!paced && !repeat ? 1 : 0, plugin.checkpointSenderPassSuppressed, "suppression count");
            CheckpointAssert.Equal(repeat ? 0 : 1, plugin.checkpointResults.Count, "suppression consumes no send result");
            CheckpointAssert.EqualFloat(repeat ? completedAt + delay : completedAt, sender.passCompletedAt,
                "suppression preserves the last completed timestamp");
            CheckpointAssert.Equal(0, plugin.checkpointUnscriptedSends, "no unscripted boundary send");
        }

        internal static void CheckpointFailedChunk(SteamBackendKind backend, SendResult failure, bool lastChunk)
        {
            CheckpointScene scene = CheckpointSceneNew(backend);
            EtgMultiplayerPlugin plugin = scene.Plugin;
            CheckpointSender sender = new CheckpointSender(CheckpointPayload(CheckpointChunkBytes * 24 + 100));
            if (lastChunk)
            {
                for (int chunk = 0; chunk < 24; chunk++) plugin.checkpointResults.Add(SendResult.Sent);
                CheckpointSend(plugin, sender, scene.Peer, 0f);
            }
            int previousSends = plugin.checkpointSends;
            int expectedOffset = lastChunk ? CheckpointChunkBytes * 24 : 0;
            float failedAt = sender.nextSend;
            plugin.checkpointResults.Add(failure);
            CheckpointSend(plugin, sender, scene.Peer, failedAt);
            CheckpointAssert.Equal(previousSends + 1, plugin.checkpointSends, "failure stops after one attempt");
            CheckpointAssert.Equal(expectedOffset, sender.cursor, failure + " leaves the refused chunk in place");
            CheckpointAssert.Equal(0, sender.passes, "failure does not complete a pass");
            CheckpointAssert.Equal(0, plugin.checkpointSenderPasses, "failure does not increment the pass counter");
            CheckpointAssert.EqualFloat(-1f, sender.passCompletedAt, "failure does not record a completion time");
            CheckpointAssert.Equal(expectedOffset, BitConverter.ToInt32(plugin.checkpointPackets[previousSends], 68),
                "the refused packet starts at the current cursor");
            float retryAt = sender.nextSend;
            CheckpointSend(plugin, sender, scene.Peer, failedAt);
            CheckpointSend(plugin, sender, scene.Peer, retryAt - 0.001f);
            CheckpointAssert.Equal(previousSends + 1, plugin.checkpointSends, "failure cannot busy-retry before 100ms");
            CheckpointAssert.EqualFloat(retryAt, sender.nextSend, "blocked retries do not postpone the scheduled retry");
            for (int chunk = 0; chunk < 24; chunk++) plugin.checkpointResults.Add(SendResult.BufferConsumed);
            CheckpointSend(plugin, sender, scene.Peer, retryAt);
            CheckpointAssert.Equal(previousSends + 1 + (lastChunk ? 1 : 24), plugin.checkpointSends,
                "retry accepts the remaining chunks without starting another pass");
            CheckpointAssert.Equal(expectedOffset, BitConverter.ToInt32(plugin.checkpointPackets[previousSends + 1], 68),
                "retry starts with the same refused chunk");
            CheckpointAssert.Equal(lastChunk ? 0 : CheckpointChunkBytes * 24, sender.cursor, "retry cursor");
            CheckpointAssert.Equal(lastChunk ? 1 : 0, sender.passes, "retry completion count");
            CheckpointAssert.EqualFloat(lastChunk ? retryAt : -1f, sender.passCompletedAt, "retry completion time");
            CheckpointAssert.Equal(0, plugin.checkpointSenderPassSuppressed, "incomplete first passes are never suppressed");
            CheckpointAssert.Equal(0, plugin.checkpointUnscriptedSends, "no unscripted failure/retry attempts");
        }
    }
}

namespace EtgMultiplayer.SteamSocketsTests
{
    internal static class CheckpointSenderHarness
    {
        private static int Main(string[] args)
        {
            List<KeyValuePair<string, Action>> cases = new List<KeyValuePair<string, Action>>
            {
                new KeyValuePair<string, Action>("C01",
                    EtgMultiplayerPlugin.CheckpointCaseC01),
                new KeyValuePair<string, Action>("C02",
                    EtgMultiplayerPlugin.CheckpointCaseC02),
                new KeyValuePair<string, Action>("C03",
                    EtgMultiplayerPlugin.CheckpointCaseC03),
                new KeyValuePair<string, Action>("C04",
                    EtgMultiplayerPlugin.CheckpointCaseC04),
                new KeyValuePair<string, Action>("C05",
                    EtgMultiplayerPlugin.CheckpointCaseC05),
                new KeyValuePair<string, Action>("C07-Legacy-policy",
                    EtgMultiplayerPlugin.CheckpointLegacyPolicy),
            };
            foreach (SteamBackendKind backend in new SteamBackendKind[] {
                SteamBackendKind.None, SteamBackendKind.LegacyP2P, SteamBackendKind.Sockets })
            {
                SteamBackendKind selectedBackend = backend;
                foreach (int[] shape in new int[][] { new int[] { 24, 0 }, new int[] { 25, 0 },
                    new int[] { 48, 0 }, new int[] { 49, 0 }, new int[] { 24, 100 }, new int[] { 48, 100 } })
                {
                    int fullChunks = shape[0], tailBytes = shape[1];
                    foreach (byte kind in new byte[] { 4, 7 })
                    {
                        byte selectedKind = kind;
                        cases.Add(new KeyValuePair<string, Action>("C06-" + backend + "-" + fullChunks
                            + "+" + tailBytes + "-kind" + kind,
                            delegate { EtgMultiplayerPlugin.CheckpointPassMatrix(selectedBackend, fullChunks, tailBytes, selectedKind); }));
                    }
                }
                foreach (float completedAt in new float[] { 0f, 5f })
                {
                    float selectedCompletion = completedAt;
                    float[] delays = backend == SteamBackendKind.None
                        ? new float[] { 0f, 0.099f, 0.1f }
                        : new float[] { 0.1f, 2.999f, 3f, 3.001f };
                    foreach (float delay in delays)
                    {
                        float selectedDelay = delay;
                        cases.Add(new KeyValuePair<string, Action>("C08-" + backend + "-start" + completedAt + "-delay" + delay,
                            delegate { EtgMultiplayerPlugin.CheckpointRepeatBoundary(selectedBackend, selectedCompletion, selectedDelay); }));
                    }
                }
                foreach (SendResult failure in new SendResult[] { SendResult.WouldBlock, SendResult.NotConnected,
                    SendResult.Dropped, SendResult.Failed, SendResult.InvalidPacket })
                {
                    SendResult selectedFailure = failure;
                    foreach (bool lastChunk in new bool[] { false, true })
                    {
                        bool selectedLastChunk = lastChunk;
                        cases.Add(new KeyValuePair<string, Action>("C09-" + backend + "-" + failure
                            + (lastChunk ? "-last" : "-first"),
                            delegate { EtgMultiplayerPlugin.CheckpointFailedChunk(selectedBackend, selectedFailure, selectedLastChunk); }));
                    }
                }
            }
            string filter = args.Length > 0 ? args[0] : "";
            int pass = 0, fail = 0;
            for (int caseIndex = 0; caseIndex < cases.Count; caseIndex++)
            {
                if (filter.Length > 0 && !cases[caseIndex].Key.StartsWith(filter, StringComparison.Ordinal)) continue;
                try
                {
                    cases[caseIndex].Value();
                    pass++;
                    Console.WriteLine("PASS " + cases[caseIndex].Key);
                }
                catch (Exception error)
                {
                    fail++;
                    Console.WriteLine("FAIL " + cases[caseIndex].Key + " " + error.Message);
                }
            }
            Console.WriteLine("CHECKPOINT_RESULT pass=" + pass.ToString() + " fail=" + fail.ToString());
            return fail == 0 && pass > 0 ? 0 : 1;
        }
    }
}
