#if !ETGM_DIFFICULTY_OFFLINE_TEST
using System;
using System.Collections.Generic;
using System.Net.Sockets;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class DatagramReceiveFlow
    {
        internal interface IPort
        {
            ITransport Transport { get; }
            SteamSocketsTransport Sockets { get; }
            UdpTransport Udp { get; }
            bool UsesSteam { get; }
            bool UsesUdp { get; }
            bool Ready { get; }
            bool Client { get; }
            EtgMultiplayerPlugin.TransportKind Kind { get; }
            bool Profiling { get; }
            long Ticks { get; }
            double Seconds { get; }
            bool IsSteam(PeerHandle peer);
            bool Authorized(PeerHandle peer, byte[] data, int offset, int count);
            void Unexpected();
            double ProfileSeconds(long ticks);
            void HandlePacket(byte[] data, int offset, int count, PeerHandle from);
            void ProfileDatagram(byte[] data, int offset, int count, long start, long received);
            void ObserveHandler(double ms, byte opcode);
            void ObserveFrame(double ms);
            void PerfFrameItem(double ms);
            void Log(string msg);
            void ProfileKernelPendingBytes(int depth);
            void PerfReceiveBytes(int count);
            void ProfileDeferred();
            void PerfReceive(double ms);
            void NoteOverflow(PeerHandle peer, byte opcode);
        }

        internal long packetsIn;
        // The receive side of the same question, split the way the goop-baseline loss was
        // split: datagrams whose inner type is MsgEnemySnap that were actually read off the
        // socket, versus snapshots that reached their handler.  Equal numbers mean the wire
        // delivered them; a gap means the receive path lost them after the read.
        internal long snapReadFromSocket;
        // 接收侧同理：`Fatal` = adapter 自己不能继续；`Rejected` = 确实消费掉了一个条目但没交给业务层。
        internal long receiveFatal, receiveRejected;
        // §8.3：Sockets 的批量读一次可能读走好几条，物理收包按**读出它们的那一帧**记账；
        // staging 里留到下一帧的条数必须可见，否则"读到了但没处理"会被算成丢包。
        internal long receivePhys, receiveStagedFrames;
        internal int receiveStaged;

        // Per-frame budget for the receive pump.  Datagrams keep queueing in
        // the 4 MiB UDP receive buffer while this budget is exhausted; the next frame
        // continues where this one stopped.  Without the cap, a combat burst
        // (hundreds of datagrams per second) would monopolize the main
        // thread - measured as 97% of frame time on a real session's host.
        internal const int MaxDatagramsPerFrame = 200;
        // Plan 7.1: a 2ms/帧 target for receive+handle, with a 4ms allowance
        // while critical events are backlogged.  Both are enforced per packet;
        // the old code only looked at the clock every 16 packets, which let a
        // handful of expensive handlers run 20ms+ past the budget.
        internal const float ReceiveSoftSeconds = 0.002f;
        // The plan's gate is on the MEASURED cost of the whole receive path,
        // and the deadline is only checked between datagrams, so the handler
        // already in flight when the cap is reached still adds its own time.
        // The headroom covers that in-flight handler: with the cap at 4ms a
        // weak-network run measured 4.25ms, at 3.5ms a busy-machine gameplay run
        // measured 4.50ms, so the cap now leaves a full millisecond.
        internal const float ReceiveHardSeconds = 0.003f;

        // #2363: at 13 fps a fixed 3 ms pump gets only 39 ms per second.
        // After a saturated pump, let a slow UDP client spend at most 15% of
        // the last frame (9 ms ceiling) catching up. Never bank time across
        // frames or extend the deadline mid-pump. Keep the 1 ms control tail.
        // Do not discard state by opcode: batches may cover disjoint entities
        // and even projectile snapshots can include births and group seals.
        internal bool udpClientReceiveLimited;
        internal static double UdpCatchUpSeconds(float frameSeconds)
        {
            if (!(frameSeconds > 0.020f)) return 0.0;
            return Math.Min(0.009, frameSeconds * 0.15) - ReceiveHardSeconds;
        }

        // Bounded backlog for deferred bulk work.  When it is full we stop
        // reading and let the OS socket buffer hold the rest, instead of
        // growing our own queue without limit.
        internal const int DeferredQueueCapacity = 1024;
        // Plan 7.1: the raw receive backlog is bounded by both a datagram count
        // and a byte budget ("最多 1024 包或 2MiB，先到者生效").  The review
        // (P2-12) found only the count existed.
        internal const long DeferredQueueByteCapacity = 2 * 1024 * 1024;
        internal long deferredQueueBytes;
        internal long pumpDeferred;
        internal long pumpOverflow;
        internal long pumpHardStop;
        // P0-2: application-level dropped BYTES (distinct from the kernel pending
        // reading).  pumpOverflow counts datagrams we chose not to accept; this is
        // their byte volume, so "pending bytes in the kernel" and "bytes we dropped
        // ourselves" can never be read as the same number again.
        internal long pumpOverflowBytes;
        // R13.3：读到了包但无法归属到任何对端（Steam 侧 sender 为空/非法）的次数。
        // 这类包不许进业务层，但必须留下读数，否则"收到了却不处理"无法从日志分辨。
        internal long pumpUnattributed;
        // F8: deferred datagrams are physical receives exactly once, when the
        // socket hands them over.  The drain re-runs the handler but must not
        // re-count the packet or its bytes, so the traffic statistics stay
        // equal to what the wire really delivered.
        internal long deferredDrainedPackets;
        internal long deferredDrainedBytes;
        internal float slowPacketLogAt;
        // Sampled (never logged) inside the pump: the first few datagram
        // handlers that took over 2ms, so the receive tail can be attributed
        // by type without paying for a log flush in the hot path.
        internal readonly List<string> slowHandlerSamples = new List<string>();
        // Plan 6.3: the pump records how long a datagram waited in our own
        // backlog, and the handlers that anchor interpolation subtract that
        // wait instead of treating a queued sample as freshly arrived.
        internal readonly PendingDatagramDelayCore pendingDatagramDelay = new PendingDatagramDelayCore();

        internal sealed class PendingDatagramDelayCore
        {
            private double pendingDatagramQueueDelay;

            internal void RecordImmediate(double elapsedSeconds)
            {
                pendingDatagramQueueDelay = Math.Max(0.0, elapsedSeconds);
            }

            internal void RecordDeferred(double elapsedSeconds)
            {
                pendingDatagramQueueDelay = elapsedSeconds;
            }

            internal void BeginPacket(out double currentDelay)
            {
                currentDelay = pendingDatagramQueueDelay;
                pendingDatagramQueueDelay = 0.0;
            }
        }

        internal float SampleArrivalTime(double currentDatagramQueueDelay)
        {
            return Time.unscaledTime - (float)currentDatagramQueueDelay;
        }
        internal struct DeferredDatagram
        {
            internal readonly ReceivedPacket Packet;
            internal readonly long ReceivedTicks;

            internal DeferredDatagram(ReceivedPacket packet, long receivedTicks)
            {
                Packet = packet;
                ReceivedTicks = receivedTicks;
            }
        }

        internal readonly Queue<DeferredDatagram> deferredDatagrams = new Queue<DeferredDatagram>();
        internal bool receivePreferDeferred;

        internal bool AuthorizeReceivedDatagram(IPort p, ReceivedPacket packet)
        {
            return SteamInboundStillAuthorized(p, packet.peer, packet.buffer, packet.offset, packet.count);
        }

        internal void ClearDeferredDatagrams()
        {
            while (deferredDatagrams.Count != 0) deferredDatagrams.Dequeue().Packet.Release();
            deferredQueueBytes = 0;
            receivePreferDeferred = false;
            udpClientReceiveLimited = false;
        }

        // R05（细则 §6.2）：换绑/摘连接时把**属于旧对端**的暂存包一起丢掉。否则重连之后旧连接
        // 排队的数据会在新连接上被重新处理——来源校验只看 handle，而 handle 会复用。
        internal void DropDeferredPacketsFrom(PeerHandle old)
        {
            int count = deferredDatagrams.Count;
            for (int i = 0; i < count; i++)
            {
                DeferredDatagram deferred = deferredDatagrams.Dequeue();
                if (deferred.Packet.peer.Equals(old))
                {
                    deferredQueueBytes -= deferred.Packet.count;
                    deferred.Packet.Release();
                }
                else deferredDatagrams.Enqueue(deferred);
            }
            if (deferredQueueBytes < 0) deferredQueueBytes = 0;
        }

        internal long goopChunkBacklogDrops;
        // R6-P12 pump-side attribution for the goop baseline transfer: deferred into
        // the backlog, dropped on backlog overflow, and datagrams still sitting in
        // the kernel buffer when the pump stopped.  Those three cover every way a
        // delivered datagram can fail to reach the dispatcher.
        internal long goopChunkPumpDeferred;
        // Unwrapped world payloads dropped because the session already started, split
        // by goop family (R6-P12 diagnosis; see HandlePacket).
        internal long goopChunkReadFromSocket;
        internal long goopChunkHandedToPacket;
        internal long goopChunkPumpLeftover;
        internal long pumpFramesWithLeftover;
        internal int pumpLeftoverPeak;
        // Same measurement as `pumpLeftoverPeak`, scoped to the current goop epoch: a global max cannot
        // be split per epoch, and `:epl` (see `DescribeGoopCounters`) has to be comparable with `:epg`.
        internal readonly ReceivePumpBacklogPeakCore receivePumpBacklogPeakCore = new ReceivePumpBacklogPeakCore();

        internal sealed class ReceivePumpBacklogPeakCore
        {
            private int pumpLeftoverEpochPeak;

            internal int EpochPeak { get { return pumpLeftoverEpochPeak; } }

            internal void ObserveLeftover(int left)
            {
                if (left > pumpLeftoverEpochPeak) pumpLeftoverEpochPeak = left;
            }

            internal void ResetEpoch()
            {
                pumpLeftoverEpochPeak = 0;
            }
        }
        internal long goopBaselineBacklogDrops;
        // Round 3: goop op-family datagrams dropped by the receive backlog overflow (see
        // IsBudgetExemptDatagram - the family is exempt now, so this must stay 0 and any non-zero value
        // is a regression of that fix).  Surfaced in the goop counter string as `:obd`.
        internal long goopOpBacklogDrops;

        // The message type of a datagram, unwrapping the world envelope exactly the
        // way IsBudgetExemptDatagram does (R6-P12 uses it for per-type pump counters).
        internal static byte InnerTypeOf(byte[] data)
        {
            return data == null ? (byte)0 : InnerTypeOf(data, 0, data.Length);
        }

        internal static byte InnerTypeOf(byte[] data, int offset, int count)
        {
            if (count < 8) return 0;
            byte type = data[offset + 4];
            if (type == EtgMultiplayerPlugin.ReceiveOpcode.MsgWorldEnvelope)
            {
                if (count < EtgMultiplayerPlugin.ReceiveOpcode.WorldEnvelopeSize + 8) return 0;
                return data[offset + EtgMultiplayerPlugin.ReceiveOpcode.WorldEnvelopeSize + 4];
            }
            return type;
        }

        // Datagrams allowed to jump the receive budget once it is exhausted.
        // The outer message type is never enough: MsgWorldEnvelope also carries
        // damage, pickups, ACKs, environment requests and checkpoints, so the
        // INNER message decides.  Two tiers qualify:
        //   - replaceable high-frequency state (player/enemy/projectile pose),
        //     because bullets visibly slow down when their 20Hz state is late;
        //   - lifecycle birth/terminal events, because a delayed spawn or
        //     removal leaves a ghost or a permanently stuck entity.
        // Bulk work (mesh frames, run stats, recovery blocks, environment
        // requests) stays inside the shared budget.
        internal static bool IsBudgetExemptDatagram(byte[] data, int offset, int count)
        {
            byte type = InnerTypeOf(data, offset, count);
            if (type == 0) return false;
            TransportOpcodePolicy receivePolicy;
            if (type == AuthoredAudioDeliveryWire.Message) return true;
            if (EtgMultiplayerTransportPolicy.ContainsRealtimeState(data, offset, count)) return true;
            if (EtgMultiplayerTransportPolicy.TryGet(type, out receivePolicy)
                && receivePolicy.Channel == ChannelId.Control) return true;
            // R6-P12: the goop cell baseline is floor state with an ordered,
            // bounded transfer contract.  As ordinary deferrable bulk its datagrams
            // were parked in the bounded backlog and DROPPED on overflow - measured
            // on T06: the host sent 576 parts, the proxy delivered 512 chunk
            // datagrams, the receiver accepted 4, and the baseline never installed
            // (the receiver asked for a replay 31 times, which re-sent the whole
            // transfer).  Losing a part in the middle cannot be repaired locally, so
            // the transfer's three message types are delivery-critical; the rate is
            // bounded at the sender by the baseline class's reserved share, which is
            // what makes this safe rather than "bulk pushed the frame out".
            // E7 修复（2026-09-19）：死亡描述符（`MsgEnemyDeath`）此前**不在**豁免清单里，于是它会进有界积压、
            // 在溢出时被丢 —— 而 `MsgEnemySpawn`/`MsgEnemyRemove` 都是豁免的。实测（弱网 80/20/3，
            // `r1-20260920-024007-805`）：主机 `sent2:res4`（初发 + 4 次重播都"发出"了，
            // `rdef0` 说明没有再被会话闸门挡），三个客户端却 `recvTotal=0`（一条都没解析到）、各自 `miss=1`。
            // 描述符是**低频且交付关键**的保真信息（它就是本注释上面那条 goop 基线的同类问题），
            // 因此与 spawn/remove 同等对待、纳入豁免。
            // Round 3 (2026-09-21): the goop *op* channel was still ordinary deferrable bulk, so a
            // datagram carrying op ids entered the bounded backlog and was DROPPED on overflow
            // (`pumpOverflow`).  An op is not replaceable state like a pose sample: losing one leaves the
            // receiver with a hole, and the replay that is supposed to fill it can only answer
            // "expired" once the terrain has aged out (`src/EtgMultiplayerGoop.cs` ApplyGoopOp's
            // sentinel branch), so those cells are never laid there.  Measured on the boss floor
            // (run 20260921-010842-859): host `gp=930` stamps, clients `:ops15543/394` with
            // `dup11627:exp3505` - 536 stamped ops never applied, `applied` frozen for ~10 s while
            // `recv` grew by 13k, and the same three clients differing from the host by the same 192
            // cells.  The op family (ops, the request that drives every repair, and the applied report
            // that ends a transfer) is small (<= 632 B) and delivery-critical, exactly like
            // spawn/remove/death above; the baseline's own three types stay exempt for the same reason
            // they were added in R6-P12.
            return type == EtgMultiplayerPlugin.ReceiveOpcode.MsgPlayerState || type == EtgMultiplayerPlugin.ReceiveOpcode.MsgEnemySnap || type == EtgMultiplayerPlugin.ReceiveOpcode.MsgProjectileSnapshot
                // A pre-fire warning cannot wait behind deferrable bulk until after
                // the shot. Per-sight samples are small and rate-bounded at source.
                || type == EnemyLaserWire.MsgEnemyLaser
                || type == DaggerReticleWire.Message
                || type == TreadnaughtPresentationWire.Message
                || type == BeholsterChargeWire.Message
                || type == BabyDragunWire.Message || type == BabyDragunWire.MsgBabyDragunPose
                || type == EnemyExplosionWire.Message || type == CompatExploderVfxWire.Message || type == StatueEyeWire.Message || type == GullOutroWire.Message
                || type == ReinforcementVfxWire.Message
                || type == ProjectileReflectionTransportWire.Message
                || type == HelicopterDeathWire.Message
                || type == RoomLightingWire.Message
                || type == BashelliskDeathWire.Message
                || type == MimicBeamWire.Message
                || type == DragunIntroWire.Message
                || type == EtgMultiplayerPlugin.ReceiveOpcode.MsgEnemySpawn || type == EtgMultiplayerPlugin.ReceiveOpcode.MsgEnemyRemove || type == EtgMultiplayerPlugin.ReceiveOpcode.MsgEnemyDeath
                // #205：碎片簇事实是低频、一次性、死亡事务的一部分（同 0x1A MsgEnemyDeath），
                // 丢失无法本地重建，因此与死亡描述符同等豁免有界积压。
                || type == EtgMultiplayerPlugin.ReceiveOpcode.MsgEnemyShardBurst
                // #1459：敌人变形一次性事件，丢失无法本地重建。
                || type == EnemyTransmogrifyWire.Message
                // #370：死亡附属物事实是死亡事务的一部分（同 0x1A/0x1B），丢失无法本地重建。
                || type == EnemyDeathDropWire.Message
                || type == EnemyFormWire.Message
                || type == GhostShotWire.MsgGhostShotIntent
                || type == GhostShotWire.MsgGhostShotState
                || type == GhostShotWire.MsgGhostShotEnd
                || type == EtgMultiplayerPlugin.ReceiveOpcode.MsgProjectileRemove
                || type == ProjectileDestroyAudioWire.Message
                || type == EtgMultiplayerPlugin.ReceiveOpcode.MsgRocketEnd || type == EtgMultiplayerPlugin.ReceiveOpcode.MsgPlayerShotEnds || type == EtgMultiplayerPlugin.ReceiveOpcode.MsgPlayerMeshEnds
                || type == EtgMultiplayerPlugin.ReceiveOpcode.MsgGoopBaselineBegin || type == EtgMultiplayerPlugin.ReceiveOpcode.MsgGoopChunk || type == EtgMultiplayerPlugin.ReceiveOpcode.MsgGoopBaselineEnd
                || type == EtgMultiplayerPlugin.ReceiveOpcode.MsgGoopOps || type == EtgMultiplayerPlugin.ReceiveOpcode.MsgGoopRequest || type == EtgMultiplayerPlugin.ReceiveOpcode.MsgGoopBaselineApplied
                || type == EnemyChildPoseWire.Message
                || type == LichCosmicWire.Message;
        }

        // R08（细则 §9.5）：入站授权是**时序**判据——入队时成立不代表排出时仍成立。
        // 主路径与 deferred 排出共用这一个判据；adapter 当前的数值身份记录被释放后不再命中。
        // 返回 false 时把两个既有计数照旧打上：拒收的原因对诊断来说是一样的。
        internal bool SteamInboundStillAuthorized(IPort p, PeerHandle from, byte[] data, int offset, int count)
        {
            if (!p.IsSteam(from)) return true;
            if (!p.Authorized(from, data, offset, count))
            {
                pumpUnattributed++;
                p.Unexpected();
                return false;
            }
            return true;
        }

        // R09（细则 §10.3）：`receivedAt` 是 adapter 用 SDK 时钟对钟后换算出的**本机秒**，
        // 与 `profileClock`（`ProfileSeconds` 用的那口钟）同源，所以能直接换成 ticks。
        // 只用于 Sockets 路径：UDP 的 clock 仍是 Unity 实时钟，未经换算不得混用。
        internal long PacketReceivedTicks(IPort p, ReceivedPacket packet, long fallback)
        {
            if (packet == null) return fallback;
            if (!p.IsSteam(packet.peer) || p.Sockets == null)
                return fallback;
            double value = packet.receivedAt;
            if (double.IsNaN(value) || double.IsInfinity(value)) return fallback;
            double now = p.Seconds;
            return (long)(Math.Min(value, now) * System.Diagnostics.Stopwatch.Frequency);
        }

        internal void CountReceiveHardStop(IPort p)
        {
            IReceiveBacklogProbe probe = p.Transport as IReceiveBacklogProbe;
            if (deferredDatagrams.Count != 0 || (probe != null && probe.HasPendingReceive)) pumpHardStop++;
        }

        internal void PumpReceive(IPort p)
        {
            if (!p.Ready) { ClearDeferredDatagrams(); return; }
            long pumpStartTicks = p.Ticks;
            // §8.3：Sockets adapter 是批量读的——一次 native 调用可能把好几条拷进 staging，
            // 而本帧只交付其中一部分。物理收包要算在读出它们的那一帧，所以这里按帧快照。
            SteamSocketsTransport socketsForReceive = p.UsesSteam
                ? p.Sockets : null;
            long socketsReadBefore = socketsForReceive == null ? 0L : socketsForReceive.ReceiveMessagesReceived;
            ILanDrainReceive lanDrainOwner = null;
            bool lanDrained = false;
            double start = p.ProfileSeconds(pumpStartTicks);
            bool udpClient = p.Kind == EtgMultiplayerPlugin.TransportKind.Udp && p.Client;
            double catchUp = udpClient && udpClientReceiveLimited
                ? UdpCatchUpSeconds(Time.unscaledDeltaTime) : 0.0;
            udpClientReceiveLimited = false;
            double softDeadline = start + ReceiveSoftSeconds + catchUp;
            double hardDeadline = start + ReceiveHardSeconds + catchUp;
            ReceivedPacket received = null;
            try
            {
                // R08（细则 §9.5）：三个互相独立的预算。
                //   attempts        —— 这一帧"试了几次"（native 读 + deferred 排出），
                //                      把**所有**路径都关进同一个条数上限；
                //   nativeRemaining —— 还能从 native 物理读多少条（按 adapter 的消费计数差量扣）；
                //   processed       —— 交给业务层处理了多少条。
                // 旧实现只有 processed：被 native 读掉但拒收/坏身份的包不涨 processed，
                // 一帧就能整批灌进来（审查 R08 的反例）。
                int processed = 0;
                int attempts = 0;
                int nativeRemaining = MaxDatagramsPerFrame;
                bool nativeUnavailable = false;
                // Alternate lanes across frames too: one expensive handler must
                // not permanently prevent either lane from getting a turn.
                while (processed < MaxDatagramsPerFrame && attempts < MaxDatagramsPerFrame)
                {
                    if (received != null)
                    {
                        received.Release();
                        received = null;
                    }
                    if (p.Seconds > hardDeadline) { CountReceiveHardStop(p); break; }
                    bool nativeReady = !nativeUnavailable && p.Transport != null
                        && p.Transport.State != TransportState.Closed
                        && p.Transport.State != TransportState.Failed;
                    // Receive consumes the packet even if our backlog cannot fit
                    // it. Reserve one worst-case datagram before asking the adapter.
                    int nativeMaximum = nativeReady ? p.Transport.MaxDatagramBytes : 0;
                    bool nativeRoom = nativeMaximum > 0 && nativeMaximum <= DeferredQueueByteCapacity
                        && deferredDatagrams.Count < DeferredQueueCapacity
                        && deferredQueueBytes <= DeferredQueueByteCapacity - nativeMaximum;
                    if (deferredDatagrams.Count > 0 && (receivePreferDeferred || !nativeReady || !nativeRoom))
                    {
                        receivePreferDeferred = false;
                        if (DrainDeferredDatagram(p, ref received, ref attempts)) processed++;
                        continue;
                    }
                    if (!nativeReady || !nativeRoom)
                    {
                        if (nativeReady) CountReceiveHardStop(p);
                        break;
                    }
                    receivePreferDeferred = true;
                    NativeReadStep step = ReadNativeDatagram(p, ref received, socketsForReceive,
                        softDeadline, hardDeadline, ref attempts, ref nativeRemaining, ref lanDrainOwner, ref lanDrained);
                    if (step == NativeReadStep.Stop) break;
                    if (step == NativeReadStep.Unavailable) { nativeUnavailable = true; continue; }
                    if (step == NativeReadStep.Rejected) continue;

                    long receivedTicks;
                    byte innerType;
                    if (!AccountReceivedDatagram(p, received, out receivedTicks, out innerType)) continue;
                    if (!DeferOrDropDatagram(p, ref received, receivedTicks, innerType,
                        step == NativeReadStep.PacketPastSoft)) break;
                    if (received != null) HandleImmediateDatagram(p, received, receivedTicks, innerType);
                    // Both dispatch and an accepted handoff to the backlog count as work.
                    processed++;
                }
                // Empty disarms catch-up. A time/count stop without reaching
                // Empty arms only the next pump; PendingBytes stays diagnostic.
                udpClientReceiveLimited = udpClient && p.Transport == p.Udp
                    && !nativeUnavailable && processed > 0;
            }
            catch (SocketException) { }
            catch (ObjectDisposedException) { }
            finally
            {
                if (received != null)
                {
                    received.Release();
                }
            }
            FinishReceiveFrame(p, pumpStartTicks, socketsForReceive, socketsReadBefore, lanDrainOwner, lanDrained);
        }

        internal bool DrainDeferredDatagram(IPort p, ref ReceivedPacket received, ref int attempts)
        {
            attempts++;
            // R12（计划 15.2 第 4 条）：deferred drain **不算物理收包**——
            // 它是把上一帧已经读进来的数据报再处理一遍。物理收包的唯一拥有者是 adapter。
            DeferredDatagram deferred = deferredDatagrams.Dequeue();
            received = deferred.Packet;
            PeerHandle bufferedFrom = received.peer;
            long bufferedReceived = deferred.ReceivedTicks;
            int bufferedCount = received.count;
            if (p.Udp != null && p.UsesUdp && bufferedFrom.endpoint != null)
                p.Udp.DeferredDrains++;
            deferredQueueBytes -= bufferedCount;
            if (deferredQueueBytes < 0) deferredQueueBytes = 0;
            // F8: this datagram was already counted as one physical
            // receive (packetsIn/PerfReceiveBytes) when the socket
            // handed it over; counting it again here inflated the
            // traffic statistics by every deferred packet.  The drain
            // is accounted separately.
            deferredDrainedPackets++;
            deferredDrainedBytes += bufferedCount;
            // R08（细则 §9.5）：入队时通过的授权不代表现在仍成立（peer 可能已离场，
            // 或 lobby 名册已把它移除）。排出前按**当前**状态重新授权；attempts
            // 已经扣过，所以无效 deferred 不能绕过条数上限。
            if (received.Owner != null && received.Owner.IsClosed) return false;
            byte[] buffered = received.buffer;
            int bufferedOffset = received.offset;
            if (!AuthorizeReceivedDatagram(p, received)) return false;
            if (received.connectionToken != 0UL
                && (p.Sockets == null || !p.Sockets.IsCurrentReceivedPacket(received))) return false;
            long bufferedStart = p.Ticks;
            pendingDatagramDelay.RecordDeferred(p.ProfileSeconds(bufferedStart - bufferedReceived));
            p.HandlePacket(buffered, bufferedOffset, bufferedCount, bufferedFrom);
            double bufferedMs = p.ProfileSeconds(p.Ticks - bufferedStart) * 1000.0;
            if (p.Profiling) p.ProfileDatagram(buffered, bufferedOffset, bufferedCount, bufferedStart, bufferedReceived);
            byte bufferedType = InnerTypeOf(buffered, bufferedOffset, bufferedCount);
            p.ObserveHandler(bufferedMs, bufferedType);
            p.PerfFrameItem(bufferedMs);
            if (bufferedMs > 20.0)
                p.Log("SLOW PACKET (deferred) outer=0x"
                    + (bufferedCount > 4 ? buffered[bufferedOffset + 4].ToString("X2") : "??")
                    + " inner=0x" + bufferedType.ToString("X2")
                    + " len=" + bufferedCount + " ms=" + bufferedMs.ToString("0"));
            return true;
        }

        internal enum NativeReadStep { Stop, Unavailable, Rejected, Packet, PacketPastSoft }

        internal NativeReadStep ReadNativeDatagram(IPort p, ref ReceivedPacket received, SteamSocketsTransport socketsForReceive,
            double softDeadline, double hardDeadline, ref int attempts, ref int nativeRemaining,
            ref ILanDrainReceive lanDrainOwner, ref bool lanDrained)
        {
            // R14（计划 5.2）：`PendingBytes` 退出控制流契约后，这里只剩 UDP 专有的
            // "内核里还有多少字节可读"这个**诊断**读数（Sockets 侧没有对应概念，用 0 代替）。
            ILanDrainReceive hybridReceive = p.Transport as ILanDrainReceive;
            if (hybridReceive == null && p.UsesUdp && p.Udp != null)
                p.ProfileKernelPendingBytes(p.Udp.PendingBytes);
            double now = p.Seconds;
            if (now > hardDeadline)
            {
                // Budget spent: leave the rest in the OS socket buffer.
                // Reading on (even just to defer) would keep spending
                // main-thread time we have already decided not to.
                CountReceiveHardStop(p);
                return NativeReadStep.Stop;
            }
            bool pastSoft = now > softDeadline;
            // R12（计划 15.2 第 2/4 条）：接收走 adapter，**物理收包计数由 adapter 拥有**。
            // R13.3：adapter 是**本局选定的那个**（UDP 或 Steam），不是写死的 UDP。
            // R14（计划 5.2）：四态显式区分"没包"/"有包"/"读掉了但拒收"/"adapter 不能继续"。
            long beforeRead = 0L;
            bool trackSocketsBudget = socketsForReceive != null
                && (p.Transport == socketsForReceive || p.UsesUdp);
            if (trackSocketsBudget)
            {
                // R08（细则 §9.5）：native 读预算用完、且 staging 里也没货时停泵；
                // staging 里还有货就继续——那批包已经付过物理读取代价了。
                // 混联模式下仅把 Sockets 拉取额度置 0，保留 UDP 队列正常抽干。
                if (nativeRemaining <= 0 && socketsForReceive.StagedCount == 0)
                {
                    if (p.Transport == socketsForReceive) return NativeReadStep.Unavailable;
                    socketsForReceive.SetReceiveBatchLimit(0);
                }
                else
                {
                    // §8.3：把"这一帧还能读多少条（native 预算）"与"staging 还剩几个空位"
                    // 一起给 adapter，让一次批量读不超过预算、也不把 staging 挤爆。
                    int free = socketsForReceive.StagingCapacity - socketsForReceive.StagedCount;
                    socketsForReceive.SetReceiveBatchLimit(nativeRemaining < free ? nativeRemaining : free);
                }
                beforeRead = socketsForReceive.ReceiveMessagesReceived;
            }
            attempts++;
            if (lanDrainOwner != hybridReceive)
            {
                lanDrainOwner = hybridReceive;
                lanDrained = false;
            }
            ReceiveResult receivedResult = hybridReceive == null ? p.Transport.Receive(out received)
                : hybridReceive.Receive(out received, ref lanDrained);
            if (trackSocketsBudget)
            {
                // 物理收包预算按 adapter 的**消费**计数差量扣减：被流控/校验拒收的槽位
                // 也确实花掉了一次 native 读取机会，所以这里只加回 attempts 之外的
                // 空间——attempts/processed 都不加回（细则 §9.5）。
                long consumed = socketsForReceive.ReceiveMessagesReceived - beforeRead;
                nativeRemaining -= (int)Math.Min((long)nativeRemaining, Math.Max(0L, consumed));
            }
            if (receivedResult == ReceiveResult.Fatal)
            {
                // adapter 自己已经不可继续（UDP：句柄已关/已 Dispose；Steam：adapter 已 Failed）。
                // 这里明确计数后停泵，**不**把"不能继续"静默当成"这一帧没包"。
                receiveFatal++;
                CountReceiveHardStop(p);
                return NativeReadStep.Stop;
            }
            if (receivedResult == ReceiveResult.Rejected)
            {
                // 确实消费掉了一个条目（授权拒绝 / 超限读掉 / sender 无法解析），只是没交给业务层。
                // 本帧继续排空：不计数成"没有进展"，否则剩下的包要等到下一帧。
                receiveRejected++;
                return NativeReadStep.Rejected;
            }
            if (receivedResult != ReceiveResult.Packet || received == null)
            {
                // Empty stops this lane, not the remaining buffered work.
                return NativeReadStep.Unavailable;
            }
            return pastSoft ? NativeReadStep.PacketPastSoft : NativeReadStep.Packet;
        }

        internal bool AccountReceivedDatagram(IPort p, ReceivedPacket received, out long receivedTicks, out byte innerType)
        {
            receivedTicks = 0;
            innerType = 0;
            // R13.3：来源是 transport-neutral 句柄。UDP 实现里它带 endpoint，
            // Steam 实现里它来自 `ReadP2PPacket` 返回的**真实** SteamID。
            PeerHandle from = received.peer;
            byte[] data = received.buffer;
            int offset = received.offset, count = received.count;
            if (data == null || offset < 0 || count < 0 || offset > data.Length - count)
            {
                receiveRejected++;
                return false;
            }
            if (!from.IsValid)
            {
                // 没有可归属来源的包不许进入业务层：身份不明就不是这个会话的包。
                pumpUnattributed++;
                return false;
            }
            // R13.3（计划 16.2 第 6 条）：Steam 会话里 sender 必须来自 lobby 的预期名册。
            // 主机不接受名册外的 P2P 会话，客户端只认 host——这条闸门在业务层之前。
            // R08（细则 §9.5）：与 deferred 排出共用同一个"现在仍授权吗"判据。
            if (!AuthorizeReceivedDatagram(p, received)) return false;
            // R09（细则 §10.3）：adapter 交出来的是用 SDK 时钟换算过的本机秒
            // （与 profileClock 同源），这里一次性转成 ticks——deferred 与立即处理
            // 两条路径都用这一个值，不再各自取"现在"。
            receivedTicks = PacketReceivedTicks(p, received, p.Ticks);
            packetsIn++;
            // R6-P12: how many baseline chunk datagrams were actually read from
            // the socket, so "delivered by the proxy but never handled" can be
            // split into "never read" (wire/buffer) vs "read then lost in the
            // receive path" without guessing.
            innerType = InnerTypeOf(data, offset, count);
            if (innerType == EtgMultiplayerPlugin.ReceiveOpcode.MsgGoopChunk) goopChunkReadFromSocket++;
            if (innerType == EtgMultiplayerPlugin.ReceiveOpcode.MsgEnemySnap) snapReadFromSocket++;
            p.PerfReceiveBytes(count);
            return true;
        }

        // False stops the pump. Only a successful enqueue transfers the lease out of PumpReceive.
        internal bool DeferOrDropDatagram(IPort p, ref ReceivedPacket received, long receivedTicks, byte innerType, bool pastSoft)
        {
            int count = received.count;
            if ((!pastSoft && deferredDatagrams.Count == 0)
                || IsBudgetExemptDatagram(received.buffer, received.offset, count)) return true;

            // Bulk work must not push replaceable state or lifecycle
            // events out of this frame, so it goes to the bounded
            // backlog and the critical traffic behind it keeps
            // flowing up to the hard allowance.
            if (deferredDatagrams.Count >= DeferredQueueCapacity
                || deferredQueueBytes + count > DeferredQueueByteCapacity)
            {
                pumpOverflow++;
                pumpOverflowBytes += count;
                // R6-P12: a dropped datagram that no later retry can
                // reconstruct is counted by type family; the baseline
                // belongs to the retry-able family only because it has a
                // replay path, and that path must stay visible.
                // R6-P12: this must use the UNWRAPPED type - the goop
                // baseline rides the world envelope, so a data[4] test
                // never saw it (the counter was blind to exactly the
                // datagrams it was added for).
                if (innerType == EtgMultiplayerPlugin.ReceiveOpcode.MsgGoopChunk) goopChunkBacklogDrops++;
                if (innerType == EtgMultiplayerPlugin.ReceiveOpcode.MsgGoopBaselineBegin) goopBaselineBacklogDrops++;
                // Round 3: the op family is now exempt above, so this can only fire for a
                // build that predates that change - which is exactly why it is counted:
                // "the receiver never applied these ids" had no per-type number before.
                byte droppedType = innerType;
                if (droppedType == EtgMultiplayerPlugin.ReceiveOpcode.MsgGoopOps || droppedType == EtgMultiplayerPlugin.ReceiveOpcode.MsgGoopRequest
                    || droppedType == EtgMultiplayerPlugin.ReceiveOpcode.MsgGoopBaselineApplied) goopOpBacklogDrops++;
                // P3 §8.4：溢出丢的是**本地排队**，SDK 不会补发 ⇒ 可丢语义（State 快照/
                // 心跳）按设计丢（下一份快照或周期性重发会覆盖），不可丢语义逐连接计数并在
                // 超限时升级。`IsBudgetExemptDatagram` 豁免的家庭进不到这里，所以能到这里的
                // 不可丢家庭说明 backlog 连它们都挤掉了——正是必须可见的那种事故。
                if (!EtgMultiplayerTransportPolicy.IsLossTolerant(droppedType))
                {
                    p.NoteOverflow(received.peer, droppedType);
                }
                CountReceiveHardStop(p);
                return false;
            }
            pumpDeferred++;
            if (innerType == EtgMultiplayerPlugin.ReceiveOpcode.MsgGoopChunk) goopChunkPumpDeferred++;
            p.ProfileDeferred();
            deferredDatagrams.Enqueue(new DeferredDatagram(received, receivedTicks));
            deferredQueueBytes += count;
            received = null;
            return true;
        }

        internal void HandleImmediateDatagram(IPort p, ReceivedPacket received, long receivedTicks, byte innerType)
        {
            byte[] data = received.buffer;
            int offset = received.offset, count = received.count;
            double handleStart = Time.realtimeSinceStartup;
            // R09（细则 §10.3）：同帧立即处理**不等于**零排队——这条包可能在本帧的
            // 批量读取里和别的包一起被读进来，排在前面的包先被处理掉。
            // 以前这里恒写 0，等于把原生批次里的排队时间从延迟统计里删掉。
            pendingDatagramDelay.RecordImmediate(p.ProfileSeconds(p.Ticks - receivedTicks));
            // R6-P12: a chunk datagram that is handed to HandlePacket here but
            // never reaches the dispatcher can only be lost inside HandlePacket
            // (every gate there is counted), so this number splits the
            // "read 512 / dispatched 128" gap definitively.
            if (innerType == EtgMultiplayerPlugin.ReceiveOpcode.MsgGoopChunk) goopChunkHandedToPacket++;
            // R09（细则 §10.3）：处理耗时从"处理开始"算，而 receivedTicks 是这条包真正
            // 到达（native 收到）的时刻——两者分开传，ProfileDatagram 才能把
            // 原生批次排队也计入 receivedAt→appliedAt。
            long handlerStartTicks = p.Ticks;
            p.HandlePacket(data, offset, count, received.peer);
            double handleMs = (Time.realtimeSinceStartup - handleStart) * 1000.0;
            // A single datagram handler can be the whole frame's receive
            // cost (a big snapshot or mesh chunk).  It is a measured
            // item for the per-frame budget classification, so it has to
            // be recorded as one instead of showing up as unexplained
            // over-budget work.
            p.PerfFrameItem(handleMs);
            if (p.Profiling) p.ProfileDatagram(data, offset, count, handlerStartTicks, receivedTicks);
            p.ObserveHandler(handleMs, innerType);
            if (handleMs > 2.0 && slowHandlerSamples.Count < 8)
                slowHandlerSamples.Add(handleMs.ToString("0.00") + "@0x"
                    + innerType.ToString("X2") + " len=" + count);
            if (handleMs > 20.0 && Time.unscaledTime - slowPacketLogAt > 1.0f)
            {
                // Pathological handler only.  A low threshold is a
                // debugging tool, not a shipped one: LogBoth flushes a
                // file and runs inside the receive pump, so logging at
                // 1/s measurably inflates the receive p99 it is meant to
                // explain (a 2ms threshold pushed it to ~5ms).
                slowPacketLogAt = Time.unscaledTime;
                p.Log("SLOW PACKET outer=0x" + (count > 4 ? data[offset + 4].ToString("X2") : "??")
                    + " inner=0x" + innerType.ToString("X2")
                    + " len=" + count + " ms=" + handleMs.ToString("0.00"));
            }
        }

        internal void FinishReceiveFrame(IPort p, long pumpStartTicks, SteamSocketsTransport socketsForReceive,
            long socketsReadBefore, ILanDrainReceive lanDrainOwner, bool lanDrained)
        {
            if (socketsForReceive != null)
            {
                // §8.3：这一帧真正从 native 读出来的条数（含还没交付、留在 staging 的那些）。
                long readNow = socketsForReceive.ReceiveMessagesReceived - socketsReadBefore;
                if (readNow > 0) receivePhys += readNow;
                receiveStaged = socketsForReceive.StagedCount;
                if (receiveStaged > 0) receiveStagedFrames++;
            }
            // R6-P12: datagrams that arrived but were left in the kernel buffer when
            // the pump stopped are the receive-side loss that is otherwise invisible
            // (the kernel drops them on overflow without telling anyone).
            {
                // R12：可读字节数也走 adapter。`udp.Available` 是唯一还能读到 socket 的地方，
                // 留着它就等于留了一条绕过边界的路。
                ILanDrainReceive hybrid = p.Transport as ILanDrainReceive;
                int left = p.Udp == null || (hybrid != null && lanDrained && lanDrainOwner == hybrid)
                    ? 0 : p.Udp.PendingBytes;
                if (left > 0)
                {
                    if (hybrid != null) p.ProfileKernelPendingBytes(left);
                    pumpFramesWithLeftover++;
                    if (left > pumpLeftoverPeak) pumpLeftoverPeak = left;
                    receivePumpBacklogPeakCore.ObserveLeftover(left);
                    goopChunkPumpLeftover += left;
                }
            }
            // Whole receive path for this frame (read + validate + handle):
            // this is the plan's "主线程收包处理" gate.
            double frameReceiveMs = p.ProfileSeconds(p.Ticks - pumpStartTicks) * 1000.0;
            p.PerfReceive(frameReceiveMs);
            p.ObserveFrame(frameReceiveMs);
        }
    }
}
#endif
