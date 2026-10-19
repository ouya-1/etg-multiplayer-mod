using System;

namespace EtgMultiplayer
{
    // #23 记录仪保留决策（纯逻辑，不引用 UnityEngine）。
    // 目的：把“这一帧要不要保留、保留到哪个位置”从“生成方法/相机/GAP/hook 摘要”里拆出来，
    // 未入选帧不再构造任何诊断字符串。抽成独立文件不是为了架构好看，而是为了让这套判定
    // 能在离线（无 Unity、无游戏进程）下逐条验证——见 tests/AllocRecorderPlanTests.cs。
    //
    // 三种保留理由互相独立：
    //   Loading  加载桶只留最慢一条；
    //   Top      游戏内合格帧参与 Top20（未满则占新槽，满了按 wallMs 替换最轻的一条）；
    //   HeapMax  最大正向占用变化单独另存，**即使该帧进不了 Top20 也要更新**。
    internal static class AllocRecorderPlan
    {
        internal const int ReasonNone = 0;
        internal const int ReasonLoading = 1;
        internal const int ReasonTop = 2;
        internal const int ReasonHeapMax = 4;

        // 游戏内资格：慢帧或大占用变化。数值与 2026-10-19 之前的实现完全一致。
        internal const float GameplayWallMs = 100f;
        internal const long GameplayHeapDelta = 8L * 1048576L;

        internal struct Decision
        {
            public int Reasons;      // Reason* 的位或
            public int TopSlot;      // 只有 ReasonTop 有效；-1 表示不写 Top
            public bool Qualifies;   // 游戏内合格（用于 allocRecGameplay 计数）

            public bool NeedsSnapshot { get { return Reasons != ReasonNone; } }
            public bool KeepLoading { get { return (Reasons & ReasonLoading) != 0; } }
            public bool KeepTop { get { return (Reasons & ReasonTop) != 0; } }
            public bool KeepHeapMax { get { return (Reasons & ReasonHeapMax) != 0; } }
        }

        // stored        : 当前 Top20 已存条数
        // slots         : Top20 容量
        // lightestWall  : 已存条里最轻的 wallMs（stored == slots 时才读）
        // lightestSlot  : 那条最轻所在的槽（同上）
        internal static Decision Decide(bool loading, float wallMs, long heapDelta,
            int stored, int slots, float lightestWall, int lightestSlot, bool loadSet, float loadMaxWall,
            bool heapSet, long heapMaxHeapDelta)
        {
            Decision d = new Decision();
            d.TopSlot = -1;
            d.Reasons = ReasonNone;
            d.Qualifies = false;
            if (loading)
            {
                if (!loadSet || wallMs > loadMaxWall) d.Reasons |= ReasonLoading;
                return d;
            }
            if (!(wallMs >= GameplayWallMs || heapDelta >= GameplayHeapDelta)) return d;
            d.Qualifies = true;
            if (stored < slots) { d.Reasons |= ReasonTop; d.TopSlot = stored; }
            else if (wallMs > lightestWall)
            {
                d.Reasons |= ReasonTop;
                d.TopSlot = lightestSlot;
            }
            if (!heapSet || heapDelta > heapMaxHeapDelta) d.Reasons |= ReasonHeapMax;
            return d;
        }

        // 记录一次相机回调。条目第一次进入新帧时必须先清掉另外两个端点，否则
        // “上一帧三段齐全、本帧只收到一个回调”会让旧端点被当成这一帧的有效值
        // （复核 2026-10-19 指出；旧实现只刷新 frameId，没清旧时间）。
        internal static void CameraTouch(ref int frameId, ref float cullT, ref float preT, ref float postT,
            int frameIdNow, int phase, float t)
        {
            if (frameId != frameIdNow)
            {
                frameId = frameIdNow;
                cullT = 0f;
                preT = 0f;
                postT = 0f;
            }
            if (phase == 0) cullT = t; else if (phase == 1) preT = t; else postT = t;
        }

        // 相机条目只有在本帧真的收到过回调时才可用于摘要；上一帧出现、本帧缺席的条目
        // 一律不输出（不跨帧拼接耗时）。缺端点输出 n/a 而不是拿旧时间补。
        internal static void CameraEndpoints(int entryFrameId, int frameId,
            float cullT, float preT, float postT,
            out bool cullOk, out bool preOk, out bool postOk)
        {
            bool sameFrame = entryFrameId == frameId && entryFrameId != 0;
            cullOk = sameFrame && cullT > 0f;
            preOk = sameFrame && preT > 0f;
            postOk = sameFrame && postT > 0f;
        }

        internal static bool CameraHasAnyEndpoint(int entryFrameId, int frameId,
            float cullT, float preT, float postT)
        {
            bool cullOk, preOk, postOk;
            CameraEndpoints(entryFrameId, frameId, cullT, preT, postT, out cullOk, out preOk, out postOk);
            return cullOk || preOk || postOk;
        }
    }
}
