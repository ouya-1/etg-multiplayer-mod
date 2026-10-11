using System;
using System.Collections.Generic;

namespace EtgMultiplayer.SteamSocketsTests
{
    /// <summary>
    /// 迁移计划 P2.5（§6.4/§6.5/§7.1/§7.2）的离线用例：连接被拆成「开始」与「完成」两半之后，
    /// 中间那段必须稳定的东西由 `SteamConnectFlow` 保管 —— 尝试编号、是否恢复、拿到句柄的时刻、
    /// 以及「完成只认一次」。该类型不碰 Steam、不碰 Unity，所以这些用例是**产品逻辑**的直接断言，
    /// 不是 DTO 假 bridge 的替身断言。
    ///
    /// 用例号沿用 Adapter 段（A39 起）：runner 的 `-Case` 过滤只接受 `^[FCNA]\d{2}$`。
    /// 诚实边界：这里证明的是桥侧状态机的判定，**不**证明桥（`EtgMultiplayerSteamBridge`）的接线；
    /// 后者依赖 UnityEngine/Assembly-CSharp，只能在真机四端场景里验证。
    /// </summary>
    internal static class ConnectFlowTests
    {
        // ---------------------------------------------------------------- 用例清单

        internal static List<TestCase> All()
        {
            List<TestCase> cases = new List<TestCase>();
            cases.Add(new TestCase("A39", "plan-6.4",
                "one attempt is in flight at a time and recovery comes from the record", CaseA39));
            cases.Add(new TestCase("A40", "plan-7.1",
                "the handle is recorded once and the deadline starts at the handle", CaseA40));
            cases.Add(new TestCase("A41", "plan-6.5",
                "completion is accepted once per attempt and a stale id never matches", CaseA41));
            cases.Add(new TestCase("A42", "plan-7.1",
                "a failed or cleared attempt stops answering while the counters survive", CaseA42));
            cases.Add(new TestCase("A43", "plan-7.1",
                "an attempt without a positive timeout cannot be constructed", CaseA43));
            return cases;
        }

        // ---------------------------------------------------------------- 夹具

        private static PeerHandle Handle(int id)
        {
            PeerHandle handle = new PeerHandle();
            handle.id = id;
            return handle;
        }

        // ---------------------------------------------------------------- A39

        // 计划 6.4/7.1：客户端连接拆成「开始」与「完成」之后，"这次是不是恢复"必须读**这条记录**，
        // 不能读某个全局布尔；同时在途期间不允许再开一个尝试（否则就是每帧 ConnectP2P）。
        private static void CaseA39()
        {
            SteamConnectFlow flow = new SteamConnectFlow(20.0);
            Assert.Equal(20.0, flow.TimeoutSeconds, "the flow must report the timeout it was built with");

            SteamConnectFlow.AttemptRecord record;
            Assert.True(!flow.TryGetActive(out record), "a fresh flow must not have an attempt in flight");
            Assert.True(!flow.HasActiveAttempt, "a fresh flow must not claim an attempt");
            Assert.True(!flow.IsRecovery(1L), "an unknown attempt id can never be a recovery");

            string error;
            Assert.Equal(0L, flow.Begin(0UL, 7L, false, out error),
                "an attempt cannot start without a SteamID");
            Assert.True(error.Length > 0, "refusing to start must explain why");
            Assert.True(!flow.HasActiveAttempt, "a refused start must not leave an attempt in flight");

            long first = flow.Begin(7001UL, 7L, false, out error);
            Assert.True(first > 0L, "the first attempt must get a positive id");
            Assert.Equal(1L, flow.StartedCount, "the started attempt must be counted once");
            Assert.True(flow.HasActiveAttempt, "the started attempt is now in flight");
            Assert.True(flow.IsActive(first), "the attempt must answer to its own id");
            Assert.True(flow.MatchesHost(first, 7001UL), "the record must carry the host it was started for");
            Assert.True(!flow.MatchesHost(first, 7002UL), "the record must not match a different host");
            Assert.True(!flow.IsRecovery(first), "a first connect must not report recovery");

            // 计划 7.1：在途期间**不**能再开一个（否则每帧 ConnectP2P），并且要说清是谁在飞。
            Assert.Equal(0L, flow.Begin(7002UL, 7L, true, out error),
                "a second attempt must be refused while one is in flight");
            Assert.True(error.Length > 0, "the refusal must explain which attempt is pending");
            Assert.Equal(1L, flow.StartedCount, "a refused start must not be counted");

            Assert.True(flow.TryGetActive(out record), "the pending attempt must be readable");
            Assert.Equal(first, record.Attempt, "the record must carry the id it was started with");
            Assert.Equal(7001UL, record.Host, "the record must carry the host");
            Assert.Equal(7L, record.Operation, "the record must carry the operation snapshot");
            Assert.True(!record.HasPeer, "no handle is known before BeginConnect returns one");
            Assert.Equal(0d, record.Deadline, "an attempt without a handle has no deadline");
        }

        // ---------------------------------------------------------------- A40

        // 计划 7.1：拿到有效句柄才记 deadline，且同一尝试只记一次；超时判定也必须以那个时刻为准，
        // 不能因为"没有句柄"就把 0 当成超时时刻。
        private static void CaseA40()
        {
            SteamConnectFlow flow = new SteamConnectFlow(20.0);
            string error;
            long attempt = flow.Begin(7001UL, 9L, true, out error);
            Assert.True(flow.IsRecovery(attempt), "this attempt was started as a recovery");

            SteamConnectFlow.AttemptRecord expired;
            Assert.True(!flow.TryExpire(1000d, out expired, out error),
                "an attempt without a handle cannot expire");
            Assert.True(error.Length > 0, "the refusal must explain that there is no deadline yet");
            Assert.True(flow.HasActiveAttempt, "a refused expiry must leave the attempt in flight");

            PeerHandle peer = Handle(4242);
            Assert.True(flow.RecordPeer(attempt, peer, 0d, out error),
                "recording the handle must succeed once");
            Assert.True(error.Length == 0, "a successful record must not report an error");
            Assert.Equal(1L, flow.PeerRecordedCount, "the recorded handle must be counted once");
            PeerHandle stored;
            Assert.True(flow.TryGetPeer(attempt, out stored), "the recorded handle must be readable");
            Assert.Equal(4242, stored.id, "the stored handle must be the one that was recorded");

            Assert.True(!flow.RecordPeer(attempt, Handle(9999), 0d, out error),
                "the handle must not be recorded twice");
            Assert.Equal(1L, flow.RejectedPeerRecords, "a duplicate record must be counted as rejected");
            Assert.Equal(1L, flow.PeerRecordedCount, "a rejected record must not change the handle");
            Assert.True(flow.TryGetPeer(attempt, out stored), "the first handle must survive the rejection");
            Assert.Equal(4242, stored.id, "a rejected record must not overwrite the handle");

            Assert.True(!flow.TryExpire(19.999, out expired, out error),
                "the attempt must not expire before the deadline");
            Assert.True(flow.TryExpire(20.0, out expired, out error),
                "the deadline itself must expire the attempt");
            Assert.Equal(attempt, expired.Attempt, "the expired record must be the one that timed out");
            Assert.True(expired.Recovering, "the expired record must keep its recovery flag");
            Assert.Equal(7001UL, expired.Host, "the expired record must carry the host");
            Assert.Equal(4242, expired.Peer.id, "the expired record must carry the handle to close");
            Assert.Equal(1L, flow.ExpiredCount, "the expiry must be counted once");
            Assert.Equal("connect-timeout", flow.LastFailure, "the expiry must be recorded as a timeout");
            Assert.True(!flow.HasActiveAttempt, "an expired attempt is no longer in flight");
            Assert.True(!flow.TryExpire(20.0, out expired, out error), "an expired attempt cannot expire twice");
        }

        // ---------------------------------------------------------------- A41

        // 计划 6.5/7.1/7.2：完成只认一次；旧编号（迟到的 Connected）永远不再匹配任何当前尝试，
        // 因此它既不能完成、也不能换绑，更不能让正在进行的握手失效。
        private static void CaseA41()
        {
            SteamConnectFlow flow = new SteamConnectFlow(20.0);
            string error;
            long first = flow.Begin(7001UL, 11L, false, out error);
            Assert.True(flow.RecordPeer(first, Handle(5150), 0d, out error),
                "the first attempt must be able to record its handle");

            SteamConnectFlow.AttemptRecord completed;
            Assert.True(flow.CompleteOnce(first, out completed, out error),
                "the first completion must succeed");
            Assert.Equal(first, completed.Attempt, "the completed record must be the current attempt");
            Assert.Equal(7001UL, completed.Host, "the completed record must carry the host");
            Assert.Equal(11L, completed.Operation, "the completed record must carry the operation");
            Assert.Equal(5150, completed.Peer.id, "the completed record must carry the bound handle");
            Assert.True(!completed.Recovering, "a first connect must complete without the recovery flag");
            Assert.Equal(1L, flow.CompletedCount, "the completion must be counted once");
            Assert.True(!flow.HasActiveAttempt, "a completed attempt is no longer in flight");

            // 重复的/迟到的 Connected：完成过一次就不再是"当前尝试"。
            // 注意：走公开 API 时 `active.Completed` 那条分支不可达（完成即清空在途），
            // 它只是纵深防御；可观察的拒绝理由永远是"不再当前"。
            Assert.True(!flow.CompleteOnce(first, out completed, out error),
                "the same attempt must not complete twice");
            Assert.Equal("the attempt is no longer current", error,
                "a repeated completion must be refused as no longer current");
            Assert.Equal(1L, flow.RejectedCompletions, "the refused completion must be counted");
            Assert.Equal(1L, flow.CompletedCount, "a refused completion must not change the count");

            // 下一次尝试拿到的是**新**编号：旧事件（旧编号）永远不再匹配。
            long second = flow.Begin(7001UL, 11L, true, out error);
            Assert.True(second > first, "attempt ids must be monotonic and never reused");
            Assert.True(!flow.IsActive(first), "the old id must not be current any more");
            Assert.True(!flow.IsRecovery(first), "a stale id must not drive the recovery branch");
            Assert.True(!flow.CompleteOnce(first, out completed, out error),
                "a stale Connected must not complete the new attempt");
            Assert.Equal("the attempt is no longer current", error, "a stale completion is no longer current");
            Assert.Equal(2L, flow.RejectedCompletions, "both refusals are counted");
            Assert.True(flow.IsRecovery(second), "the new attempt carries its own recovery flag");
            Assert.True(flow.IsActive(second), "the new attempt is the current one");
        }

        // ---------------------------------------------------------------- A42

        // 计划 6.4/7.1：失败（创建失败、超时、握手前被拒）先把这条记录作废，此后迟到的事件不属于
        // 任何当前尝试；`Clear()`（退出会话/卸载）丢掉在途记录但保留计数，诊断要能看见历史。
        private static void CaseA42()
        {
            SteamConnectFlow flow = new SteamConnectFlow(20.0);
            string error;
            long first = flow.Begin(7001UL, 13L, false, out error);
            PeerHandle peer;
            Assert.True(flow.TryGetPeer(first, out peer) == false, "no handle is known yet");
            Assert.True(flow.Fail(first, "connect-refused"), "failing the current attempt must succeed");
            Assert.Equal("connect-refused", flow.LastFailure, "the failure reason must be kept for diagnosis");
            Assert.True(!flow.HasActiveAttempt, "a failed attempt is no longer in flight");
            Assert.True(!flow.IsActive(first), "a failed attempt must not answer to its id");
            Assert.True(!flow.MatchesHost(first, 7001UL), "a failed attempt must not match its host");
            Assert.True(!flow.Fail(first, "again"), "failing a stale attempt must be refused");
            Assert.Equal("connect-refused", flow.LastFailure, "a refused failure must not overwrite the reason");

            // 失败之后可以立刻开新尝试（退避的下一拍），编号继续单调、恢复标记可以不同。
            long second = flow.Begin(7001UL, 13L, true, out error);
            Assert.True(second > first, "the next attempt must get a fresh id");
            Assert.True(flow.IsRecovery(second), "the next attempt may be a recovery");
            Assert.True(flow.Fail(second, "handshake-refused"), "the new attempt can fail on its own");

            // 超时路径自己就把记录关掉，并写明原因（计划 7.1）。
            long third = flow.Begin(7001UL, 13L, true, out error);
            Assert.True(flow.RecordPeer(third, Handle(6161), 5d, out error), "the third attempt has a handle");
            SteamConnectFlow.AttemptRecord expired;
            Assert.True(flow.TryExpire(25.0, out expired, out error), "the third attempt must expire at its deadline");
            Assert.Equal("connect-timeout", flow.LastFailure, "the expiry must be recorded as a timeout");
            Assert.Equal(1L, flow.ExpiredCount, "the expiry must be counted once");

            // Clear()：丢掉在途记录，但计数是历史事实，必须留着。
            long fourth = flow.Begin(7001UL, 13L, true, out error);
            Assert.True(flow.HasActiveAttempt, "the fourth attempt must be in flight");
            flow.Clear();
            Assert.True(!flow.HasActiveAttempt, "clearing the flow must drop the attempt in flight");
            Assert.True(!flow.IsActive(fourth), "a cleared attempt must not answer to its id");
            Assert.True(!flow.Fail(fourth, "clear"), "a cleared attempt cannot fail");
            Assert.Equal(4L, flow.StartedCount, "clearing must keep the started count");
            Assert.Equal(1L, flow.ExpiredCount, "clearing must keep the expiry count");
            Assert.Equal(1L, flow.PeerRecordedCount, "clearing must keep the recorded handle count");
        }

        // ---------------------------------------------------------------- A43

        // 计划 7.1：没有正超时的尝试等于永远等下去——构造期就必须拒绝，而不是运行时慢慢发现。
        private static void CaseA43()
        {
            Assert.Throws<ArgumentOutOfRangeException>(delegate { new SteamConnectFlow(0.0); },
                "a flow without a positive timeout must be refused");
            Assert.Throws<ArgumentOutOfRangeException>(delegate { new SteamConnectFlow(-1.0); },
                "a negative timeout must be refused");

            SteamConnectFlow flow = new SteamConnectFlow(0.5);
            Assert.Equal(0.5, flow.TimeoutSeconds, "the timeout must be the one that was asked for");
            string error;
            long attempt = flow.Begin(7001UL, 1L, false, out error);
            Assert.True(flow.RecordPeer(attempt, Handle(7), 100d, out error), "the handle arms the deadline");
            SteamConnectFlow.AttemptRecord expired;
            Assert.True(!flow.TryExpire(100.499, out expired, out error), "a sub-second timeout must still be honoured");
            Assert.True(flow.TryExpire(100.5, out expired, out error), "the deadline lands at handle time plus timeout");
        }
    }
}
