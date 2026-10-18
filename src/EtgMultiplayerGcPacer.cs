using System;
using System.Globalization;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    // #242 / #23 卡顿：把**全堆回收**从战斗中挪到画面几乎不动的安全窗口。
    //
    // 已实测的根因（不要重测）：
    //   * Unity 2017.4 的 Mono 是**非分代 Boehm**（`GC.MaxGeneration == 0`），
    //     任意一次回收都是**整堆**回收，成本随存活堆线性增长；
    //   * boss 存活期托管分配客机 201 MB/s（2.97 MB/帧）、主机 167.7 MB/s（2.56 MB/帧），
    //     非战斗空档只有 24 MB/s ⇒ 回收节拍由**分配量**决定，实测间隔 0.573~1.130 秒
    //     （不是任何 1Hz 定时器）；
    //   * 每次回收那一帧耗时 100~177ms，尖峰帧里 gc0>=1 的占 61/62（客机 55/57）；
    //   * 回收后存活堆三层持平（客机 449→514→496 MB）⇒ **不是内存泄漏**，
    //     分的快是因为游戏引擎在密集弹幕下自己在造对象，插件侧上限只有约 0.6 MB/帧。
    //
    // 既然分配消不掉，能动的就只有**回收时机**：与其让引擎在战斗中随机收，
    // 不如在"这一帧本来就不连续"的窗口里主动收掉，把 100~177ms 藏进画面静止期。
    // 引擎自己在换层时就是这么做的（`BraveMemory.DoCollect`）。
    //
    // 安全窗口判据（任一成立即可，按代价从低到高判定）：
    //   boss-intro  `GameManager.IsBossIntro` —— boss 入场演出，镜头在运镜、时间缩放被压到 0
    //               （客机侧由 `src/EtgMultiplayerBosses.cs:596` 的 `RegisterTimeScaleMultiplier(0f)` 冻结）
    //   loading     `gm.IsLoadingLevel`        —— 换层加载，本来就在等
    //   frozen      `Time.timeScale <= 0.05`   —— 暂停/死亡页/其它 0 倍缩放窗口
    //   room-clear  当前房没有活跃敌人          —— 清房后的空档，掉一帧不影响手感
    //
    // 反向约束（避免把节拍器本身变成新问题）：
    //   * 只在**累积增长**超过阈值时才考虑收集，否则空窗口里会每帧收一次；
    //   * 收集后把基线重置为回收后的堆大小，所以下一次要重新累积满阈值；
    //   * 两次收集之间强制冷却，杜绝同一窗口内连续收集；
    //   * 战斗中没有安全窗口时**什么都不做**，只把这次"错过"计进 `missed`
    //     —— 该计数就是"没能挪走、仍会卡在战斗里"的次数，看它能直接判断本修复的有效性。
    //   * 未开始会话（`!sessionStarted`）不介入，单机行为完全不变。
    //
    // 观测：每次真正收集打一行 `GC-PACE`（有硬上限），字段含触发原因、回收前/后堆、释放量、
    // 引擎报告的回收次数与本次耗时，可直接与 `FRAME-SPIKE` 的 `ms=` 对齐验证。
    internal static class EtgMultiplayerGcPace
    {
        // 累积增长到多少才值得收一次。客机 2.97 MB/帧 ≈ 53 MB/s、主机 2.56 MB/帧 ≈ 64 MB/s，
        // 取 40 MB 约等于 0.6~0.8 秒的分配量：比引擎自己的节拍略密，才能在安全窗口里抢在它前面。
        internal const long MinGrownBytes = 40L * 1024 * 1024;

        // 堆探测节流：`GC.GetTotalMemory(false)` 很便宜，但没必要每帧问。
        internal const float ProbeIntervalSeconds = 0.2f;

        // 两次主动收集的最小间隔，防止在长窗口里反复收。
        internal const float CooldownSeconds = 1.5f;

        // 日志硬上限，避免长跑刷爆日志。
        internal const int LogBudget = 240;

        internal static long Baseline;
        internal static bool Ready;
        internal static float NextProbeAt;
        internal static float LastCollectAt = -1000f;
        internal static int Logs;
        internal static int Collects;
        internal static long TotalFreed;
        internal static int Missed;      // 阈值已满但当时没有安全窗口
        internal static float TotalPauseMs;
        internal static string LastTrigger = "none";

        internal static void Reset()
        {
            Baseline = 0L;
            Ready = false;
            NextProbeAt = 0f;
            LastCollectAt = -1000f;
            Logs = 0;
            Collects = 0;
            TotalFreed = 0L;
            Missed = 0;
            TotalPauseMs = 0f;
            LastTrigger = "none";
        }

        // 返回安全窗口名字；不在安全窗口返回 null。顺序按"越早被判定越省"。
        internal static string SafeWindow()
        {
            if (GameManager.IsBossIntro) return "boss-intro";
            GameManager gm = GameManager.Instance;
            if (gm == null) return null;
            if (gm.IsLoadingLevel) return "loading";
            if (Time.timeScale <= 0.05f) return "frozen";
            // **刻意不再把"房间无敌人"当安全窗口**。
            // 用户 2026-10-19 报"选角色大厅也卡"：foyer 里永远没有敌人 ⇒ 该判据恒真，
            // 节拍器会在 foyer 每 `CooldownSeconds` 主动收一次全堆，**自己制造周期性卡顿**。
            // 保留的三个窗口都要求"引擎自己就在停顿或画面本来不连续"：
            // 入场演出（时间缩放被压）、加载、以及显式的 0 倍缩放。
            return null;
        }

        // 返回本次是否真的收集了。`log` 由调用方提供，便于进入插件的日志通道。
        internal static bool Tick(Action<string> log)
        {
            float now = Time.realtimeSinceStartup;
            if (!Ready)
            {
                Baseline = GC.GetTotalMemory(false);
                Ready = true;
                NextProbeAt = now + ProbeIntervalSeconds;
                return false;
            }
            if (now < NextProbeAt) return false;
            NextProbeAt = now + ProbeIntervalSeconds;

            long heap = GC.GetTotalMemory(false);
            long grown = heap - Baseline;
            // 堆变小了（例如换层后旧楼层对象被释放，或被引擎自己收过一次）：
            // 把基线拉回当前值，否则要等堆重新长回原高度才可能触发，等于长期失效。
            if (grown < 0L)
            {
                Baseline = heap;
                return false;
            }
            if (grown < MinGrownBytes) return false;

            string reason = SafeWindow();
            if (reason == null)
            {
                Missed++;
                return false;
            }
            if (now - LastCollectAt < CooldownSeconds) return false;

            int collectionsBefore = GC.CollectionCount(0);
            long before = heap;
            float pauseStart = Time.realtimeSinceStartup;
            GC.Collect();
            float pauseMs = (Time.realtimeSinceStartup - pauseStart) * 1000f;
            long after = GC.GetTotalMemory(false);
            int collections = GC.CollectionCount(0) - collectionsBefore;

            Baseline = after;
            LastCollectAt = now;
            Collects++;
            TotalFreed += before - after;
            TotalPauseMs += pauseMs;
            LastTrigger = reason;

            if (Logs < LogBudget && log != null)
            {
                Logs++;
                log("GC-PACE trigger=" + reason
                    + " before=" + (before >> 20) + "MB"
                    + " after=" + (after >> 20) + "MB"
                    + " freed=" + ((before - after) >> 20) + "MB"
                    + " collections=" + collections
                    + " ms=" + pauseMs.ToString("0.0", CultureInfo.InvariantCulture)
                    + " missed=" + Missed
                    + (Logs >= LogBudget ? " (log budget reached)" : ""));
            }
            return true;
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        // 每帧末尾调用。绝大多数帧只做一次 floats 比较（`NextProbeAt` 未到就返回），
        // 不分配托管内存、不拼字符串；字符串只在真正收集时拼一次且受 `LogBudget` 约束。
        private void TickGcPace()
        {
            if (!sessionStarted) return;
            EtgMultiplayerGcPace.Tick(LogBoth);
        }

        // 换层/会话开始重置基线，避免跨层把上一层的堆积算进来。
        private void ResetGcPace()
        {
            EtgMultiplayerGcPace.Reset();
        }
    }
}
