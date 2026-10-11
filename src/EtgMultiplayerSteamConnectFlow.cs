using System;
using System.Globalization;

namespace EtgMultiplayer
{
    // 迁移计划 6.4 / 6.5 / 7.1：客户端连接被拆成「开始」与「完成」两半，中间隔着若干帧和
    // 若干次 SDK 事件。本类只保存这一段时间里**必须稳定**的东西，不碰 Steam、不碰 Unity、
    // 不写日志，因此可以在离线夹具里逐条验证：
    //   * 本次尝试的编号（与 SDK 侧 token 一一对应；永不复用、永不回绕，计划 5.4）；
    //   * 它是恢复尝试还是新会话——要读**这条记录**，不能读某个全局布尔（计划 6.4）；
    //   * `BeginConnect` 返回的句柄以及它的超时时刻（计划 7.1：拿到有效句柄才记 deadline）；
    //   * 「完成只认一次」：重复的、迟到的 Connected 不得再绑定一次 peer，也不得再换一次
    //     admission id 让正在进行的握手失效（计划 6.5 / T02 / T03）。
    //
    // 这里**不**决定何时重试（退避节奏在 lobby 状态机里），也不发起任何 SDK 调用：
    // 它只回答"现在能不能开始 / 这条事件属不属于当前尝试 / 能不能算完成"。
    internal sealed class SteamConnectFlow
    {
        internal struct AttemptRecord
        {
            internal long Operation;   // 本次尝试对应的 steamLobby.OperationGeneration 快照
            internal long Attempt;     // 本次尝试编号（>0，进程内单调）
            internal ulong Host;       // 目标 host 的 SteamID
            internal bool Recovering;  // 本次是否为恢复尝试（完成分支必须读它）
            internal bool HasPeer;     // BeginConnect 是否已经返回句柄
            internal PeerHandle Peer;  // BeginConnect 返回的句柄；成功后不再改变
            internal bool Completed;   // 已经走过一次完成分支
            internal double Deadline;  // 超时时刻（秒，来自调用方的时钟）
        }

        private readonly double timeoutSeconds;
        private AttemptRecord active;
        private bool hasActive;
        private long lastAttempt;

        // 用例与诊断用的计数（不参与判定）。
        internal long StartedCount;
        internal long PeerRecordedCount;
        internal long CompletedCount;
        internal long ExpiredCount;
        internal long RejectedCompletions;
        internal long RejectedPeerRecords;
        internal string LastFailure = "";

        internal SteamConnectFlow(double connectTimeoutSeconds)
        {
            if (!(connectTimeoutSeconds > 0d))
                throw new ArgumentOutOfRangeException("connectTimeoutSeconds",
                    "a connect attempt needs a positive timeout; without one it would wait forever (plan 7.1)");
            timeoutSeconds = connectTimeoutSeconds;
        }

        internal double TimeoutSeconds { get { return timeoutSeconds; } }

        internal bool HasActiveAttempt { get { return hasActive; } }

        internal bool TryGetActive(out AttemptRecord record)
        {
            record = active;
            return hasActive;
        }

        // 计划 7.1：有未超时的当前尝试就等它，**不**每帧再发一次 ConnectP2P。
        // 返回 0 表示这次不开始（error 说明原因），否则返回新的尝试编号。
        internal long Begin(ulong host, long operation, bool recovering, out string error)
        {
            error = "";
            if (host == 0UL)
            {
                error = "a connect attempt needs a SteamID";
                return 0L;
            }
            if (hasActive)
            {
                error = "a connect attempt for " + active.Host.ToString(CultureInfo.InvariantCulture)
                    + " is still pending (attempt " + active.Attempt.ToString(CultureInfo.InvariantCulture) + ")";
                return 0L;
            }
            if (lastAttempt == long.MaxValue)
            {
                // 计划 5.4：编号耗尽就明确失败，绝不回绕——回绕会让旧事件看起来像新尝试。
                throw new InvalidOperationException(
                    "connect attempt ids are exhausted; the process must not wrap around (plan 5.4)");
            }
            long id = ++lastAttempt;
            active = new AttemptRecord();
            active.Operation = operation;
            active.Attempt = id;
            active.Host = host;
            active.Recovering = recovering;
            active.HasPeer = false;
            active.Completed = false;
            active.Deadline = 0d;
            hasActive = true;
            StartedCount++;
            return id;
        }

        internal bool IsActive(long attempt)
        {
            return hasActive && attempt != 0L && active.Attempt == attempt;
        }

        internal bool MatchesHost(long attempt, ulong host)
        {
            return IsActive(attempt) && active.Host == host;
        }

        // 计划 6.4：恢复与否只能来自事件匹配到的那条记录，不能来自与事件无关的全局标志。
        internal bool IsRecovery(long attempt)
        {
            return IsActive(attempt) && active.Recovering;
        }

        // BeginConnect 成功之后才记录句柄；同一尝试只记一次（重复记说明调用方搞错了代次）。
        internal bool RecordPeer(long attempt, PeerHandle peer, double now, out string error)
        {
            error = "";
            if (!IsActive(attempt))
            {
                RejectedPeerRecords++;
                error = "the attempt is not current";
                return false;
            }
            if (active.HasPeer)
            {
                RejectedPeerRecords++;
                error = "this attempt already has a peer handle";
                return false;
            }
            active.HasPeer = true;
            active.Peer = peer;
            // 计划 7.1：创建返回有效句柄才记录 deadline，仍在 Connecting。
            active.Deadline = now + timeoutSeconds;
            PeerRecordedCount++;
            return true;
        }

        internal bool TryGetPeer(long attempt, out PeerHandle peer)
        {
            peer = default(PeerHandle);
            if (!IsActive(attempt) || !active.HasPeer) return false;
            peer = active.Peer;
            return true;
        }

        // 计划 6.5 / T02 / T03：完成只认一次。重复的与已经过期的尝试都被拒绝，
        // 并且**不**改动当前尝试的任何状态。
        internal bool CompleteOnce(long attempt, out AttemptRecord completed, out string error)
        {
            completed = new AttemptRecord();
            error = "";
            if (!IsActive(attempt))
            {
                RejectedCompletions++;
                error = "the attempt is no longer current";
                return false;
            }
            if (active.Completed)
            {
                RejectedCompletions++;
                error = "this attempt was already completed";
                return false;
            }
            active.Completed = true;
            completed = active;
            hasActive = false;
            CompletedCount++;
            return true;
        }

        internal bool Fail(long attempt, string reason)
        {
            if (!IsActive(attempt)) return false;
            LastFailure = reason == null ? "" : reason;
            hasActive = false;
            return true;
        }

        // 计划 7.1：超时 → 关掉本尝试、安排下一次退避。返回 true 时 expired 带着要关的句柄。
        internal bool TryExpire(double now, out AttemptRecord expired, out string error)
        {
            expired = new AttemptRecord();
            error = "";
            if (!hasActive) return false;
            if (!active.HasPeer)
            {
                error = "an attempt without a peer handle has no deadline yet";
                return false;
            }
            if (now < active.Deadline) return false;
            expired = active;
            ExpiredCount++;
            LastFailure = "connect-timeout";
            hasActive = false;
            return true;
        }

        // 退出会话 / 关闭链路：丢掉当前尝试，但保留计数（用例与诊断要能看见历史）。
        internal void Clear()
        {
            hasActive = false;
            active = new AttemptRecord();
        }
    }
}
