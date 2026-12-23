using System;

namespace EtgMultiplayer
{
    // 远端玩家的播放缓冲（用户反馈 2026-10-27：「对网络延迟和稳定性要求很高，客机体验不太好」）。
    //
    // 旧渲染以本地"现在"为准、从最新样本外推（PositionSampleHistory.TrySample，最多 0.25s）：
    // 链路一抖，身体先冲过头、下一包到了再被拽回来，掉头时最明显。这里换成标准的插值播放：
    //   * 时间轴：样本只保存相对首个 sourceTick 的源秒数，不把可变偏移烘进历史，保持真实采样间隔；
    //     偏移跟随最近几秒「到达 - 源」的最小值（≈ 最短单程延迟 + 两端时钟差）：更快的路径立即采用，
    //     更慢的路径缓慢跟随，单个迟到包拖不动整条时间轴。
    //   * 延迟：源渲染时刻 = 本地现在 - 播放延迟 - 偏移；延迟 = 一个发送间隔 + 迟到量估计 + 余量，
    //     迟到量快升慢降，夹在 [MinDelay, MaxDelay] —— 链路平稳时自动收窄，抖动时自动放宽。
    //   * 插值：在渲染时刻两侧样本之间线性插值位置；动画/朝向等离散状态取渲染时刻当时那一条，
    //     身体与动画同一时刻。缓冲见底（断流）时按最后一段速度最多外推 MaxExtrapolation 后停住；
    //     单段超过 8 格（传送）不插值，到点直接跳。
    // 纯托管、不碰 Unity：tests/test_playout_temp.ps1 直接编译本文件做离线反例。
    public sealed class PlayoutClock
    {
        public const float MinDelay = 0.018f;
        public const float MaxDelay = 0.15f;
        public const float Margin = 0.008f;
        private const int WindowBuckets = 8;
        private const float BucketSeconds = 0.5f;       // 偏移下界窗口 = 8 x 0.5s = 4s
        private const float SlowFollow = 0.02f;          // 慢路径的偏移跟随率（每样本）
        private const float LateRise = 0.3f, LateFall = 0.01f;
        private const float DelayRise = 0.25f, DelayFall = 0.02f;
        private readonly float[] bucketMin = new float[WindowBuckets];
        private readonly int[] bucketId = new int[WindowBuckets];
        private bool started, hasRenderTime, hasInterval;
        private uint baseTick;
        private float offset, late, interval, delay, lastSource, renderTime;

        public PlayoutClock() { Reset(); }

        public bool Started { get { return started; } }
        public float Offset { get { return offset; } }
        public float Delay { get { return delay; } }
        public float Lateness { get { return late; } }
        public float SourceInterval { get { return interval; } }

        public void Reset()
        {
            started = hasRenderTime = hasInterval = false;
            offset = late = lastSource = renderTime = 0f;
            interval = 1f / 60f;
            delay = MinDelay;
            for (int i = 0; i < WindowBuckets; i++) bucketId[i] = int.MinValue;
        }

        // 吃进一个已准入的样本，返回相对首个 sourceTick 的源秒数，历史不随偏移变化。
        public float Observe(uint sourceTick, float arrival)
        {
            if (!started)
            {
                started = true;
                baseTick = sourceTick;
                offset = arrival;
                lastSource = 0f;
                RecordMin(arrival, arrival);
                return 0f;
            }
            // 有符号差：发送端时钟回绕（49 天）也按前进处理，乱序的旧样本得到更早的源时刻。
            float source = unchecked((int)(sourceTick - baseTick)) * 0.001f;
            float step = source - lastSource;
            if (step > 0.004f && step < 0.5f)
            {
                if (!hasInterval)
                {
                    hasInterval = true;
                    interval = step;
                    float seeded = Math.Max(MinDelay, Math.Min(MaxDelay, interval + Margin));
                    if (seeded > delay) delay = seeded;
                }
                else interval += (step - interval) * 0.1f;
            }
            if (source > lastSource) lastSource = source;
            float raw = arrival - source;
            RecordMin(raw, arrival);
            float floor = WindowMin(arrival);
            if (floor < offset) offset = floor;
            else offset += (floor - offset) * SlowFollow;
            float lateness = Math.Max(0f, raw - offset);
            late += (lateness - late) * (lateness > late ? LateRise : LateFall);
            float want = Math.Max(MinDelay, Math.Min(MaxDelay, interval + late + Margin));
            delay += (want - delay) * (want > delay ? DelayRise : DelayFall);
            return source;
        }

        // 查询时才转换到源时间轴。迟到包增大 delay 时停留，等目标追上，不倒放历史；
        // 同帧身体/动画/诊断重复查询不推进游标。首个源时刻允许为负，Reset 后重新起步。
        public float RenderTime(float now)
        {
            float target = now - delay - offset;
            if (!started) return target;
            if (!hasRenderTime || target > renderTime) renderTime = target;
            hasRenderTime = true;
            return renderTime;
        }

        private static int BucketOf(float now)
        {
            return (int)Math.Floor(now / BucketSeconds);
        }

        private void RecordMin(float value, float now)
        {
            int id = BucketOf(now);
            int slot = ((id % WindowBuckets) + WindowBuckets) % WindowBuckets;
            if (bucketId[slot] != id) { bucketId[slot] = id; bucketMin[slot] = value; }
            else if (value < bucketMin[slot]) bucketMin[slot] = value;
        }

        private float WindowMin(float now)
        {
            int id = BucketOf(now);
            float min = float.MaxValue;
            for (int i = 0; i < WindowBuckets; i++)
                if (bucketId[i] > id - WindowBuckets && bucketId[i] <= id && bucketMin[i] < min) min = bucketMin[i];
            return min == float.MaxValue ? offset : min;
        }
    }

    // 播放缓冲里的一帧：位置 + 与它同一采样时刻的离散表现状态（动画 clip/帧、姿态标志位、精灵锚点）。
    public struct PlayoutFrame
    {
        // Memory only: 0 is a confirmed base costume, not an absent presentation tail.
        public const byte UnknownOverrideAnimKind = byte.MaxValue;
        public float x, y, sprX;
        public byte clip, frame, flags, overrideAnimKind;
        // 首枪只缓冲几何；身份用于换枪时拒用另一把枪的旧角度/手部偏移。
        public ushort gunId, gunAngle;
        public float gunOffsetX, gunOffsetY;
    }

    public sealed class PlayoutHistory
    {
        public const int Capacity = 16;
        public const float MaxExtrapolation = 0.1f;
        private const float TeleportStepSquared = 64f;  // 与幽灵驱动的 8 格 snap 同一边界
        private readonly float[] stamp = new float[Capacity];
        private readonly uint[] seq = new uint[Capacity];
        private readonly PlayoutFrame[] frames = new PlayoutFrame[Capacity];
        private int count, first;

        public int Count { get { return count; } }

        public void Clear()
        {
            count = 0;
            first = 0;
        }

        private int Index(int i) { return (first + i) % Capacity; }

        // 按源序号排序；同序号视为同一样本的修订（只换内容、保留时刻）；更旧的序号拒收。
        public bool Add(float sampleStamp, uint sampleSeq, PlayoutFrame frame)
        {
            if (count > 0)
            {
                int newest = Index(count - 1);
                if (sampleSeq == seq[newest]) { frames[newest] = frame; return true; }
                if (!PositionSampleHistory.IsSeqNewer(sampleSeq, seq[newest])) return false;
                if (sampleStamp <= stamp[newest]) sampleStamp = stamp[newest] + 0.001f;
            }
            if (count == Capacity)
            {
                first = (first + 1) % Capacity;
                count--;
            }
            int slot = Index(count);
            stamp[slot] = sampleStamp;
            seq[slot] = sampleSeq;
            frames[slot] = frame;
            count++;
            return true;
        }

        // renderTime 处的位置与离散状态。extrapolated = 缓冲见底、正在按最后一段外推。
        public bool Sample(float renderTime, out float positionX, out float positionY,
            out PlayoutFrame state, out bool extrapolated)
        {
            positionX = positionY = 0f;
            state = default(PlayoutFrame);
            extrapolated = false;
            if (count == 0) return false;
            int oldest = Index(0), newest = Index(count - 1);
            if (count == 1 || renderTime <= stamp[oldest])
            {
                state = frames[count == 1 ? newest : oldest];
                positionX = state.x;
                positionY = state.y;
                return true;
            }
            if (renderTime >= stamp[newest])
            {
                state = frames[newest];
                positionX = state.x;
                positionY = state.y;
                int previous = Index(count - 2);
                float dt = stamp[newest] - stamp[previous];
                float dx = frames[newest].x - frames[previous].x, dy = frames[newest].y - frames[previous].y;
                if (dt > 0.0001f && dx * dx + dy * dy <= TeleportStepSquared)
                {
                    float ahead = Math.Min(renderTime - stamp[newest], MaxExtrapolation);
                    positionX += dx / dt * ahead;
                    positionY += dy / dt * ahead;
                    extrapolated = ahead > 0f;
                }
                return true;
            }
            for (int i = count - 2; i >= 0; i--)
            {
                int a = Index(i), b = Index(i + 1);
                if (renderTime < stamp[a]) continue;
                state = frames[a];
                float dx = frames[b].x - frames[a].x, dy = frames[b].y - frames[a].y;
                if (dx * dx + dy * dy > TeleportStepSquared)
                {
                    positionX = frames[a].x;
                    positionY = frames[a].y;
                    return true;
                }
                float span = stamp[b] - stamp[a];
                float t = span > 0.0001f ? (renderTime - stamp[a]) / span : 1f;
                positionX = frames[a].x + dx * t;
                positionY = frames[a].y + dy * t;
                return true;
            }
            state = frames[oldest];
            positionX = state.x;
            positionY = state.y;
            return true;
        }
    }
}
