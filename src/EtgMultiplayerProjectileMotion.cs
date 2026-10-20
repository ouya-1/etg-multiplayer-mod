using System;

namespace EtgMultiplayer
{
    // BulletScriptBehavior velocity is a one-frame correction, not a trajectory.
    // Keep a short position history without per-sample or per-frame allocations.
    internal struct ProjectileMotionHistory
    {
        internal const float Delay = 0.075f;
        // #23 (2026-10-19): 观测到的复制弹丸快照间隔中位数 50.8 ms、p90 135.5 ms、最长 503 ms
        // （issue25 g180 客机轨迹 866 个间隔）。4 个样本只覆盖约 152 ms，而「75 ms 延迟 + p90 抖动」
        // 需要 210 ms，所以插值在 ~10% 的时间里取不到目标、只能夹在最新样本上——表现就是弹丸停住，
        // 下一个包到了再单帧跳到前面。8 个样本覆盖约 356 ms，是同一张固定数组、零逐帧分配。
        private const int Capacity = 8;
        private struct Sample
        {
            internal float x, y, z, time;
        }
        private Sample a, b, c, d, e, f, g, h;
        private int count;
        private uint sequence;

        internal int Count { get { return count; } }

        // #23 诊断：最新样本的时间戳、被合并（同一帧到达）的样本数。只读，逐帧读取不分配。
        internal float NewestTime { get { return count > 0 ? At(count - 1).time : -1f; } }
        internal int coalescedArrivals;

        // #23：历史窗口内的平均速度（单位/秒）。用来给"单帧修正"设上限，避免把冻结后的
        // 追赶写成一次瞬移；脚本弹（同步速度为 0）也有可用上限。
        internal float RecentSpeed()
        {
            if (count < 2) return 0f;
            Sample first = At(0), last = At(count - 1);
            float span = last.time - first.time;
            if (!(span > 0.0001f)) return 0f;
            float dx = last.x - first.x, dy = last.y - first.y, dz = last.z - first.z;
            return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz) / span;
        }

        private Sample At(int index)
        {
            switch (index)
            {
                case 0: return a;
                case 1: return b;
                case 2: return c;
                case 3: return d;
                case 4: return e;
                case 5: return f;
                case 6: return g;
                default: return h;
            }
        }

        private void Set(int index, Sample value)
        {
            switch (index)
            {
                case 0: a = value; break;
                case 1: b = value; break;
                case 2: c = value; break;
                case 3: d = value; break;
                case 4: e = value; break;
                case 5: f = value; break;
                case 6: g = value; break;
                default: h = value; break;
            }
        }

        internal bool Add(float x, float y, float z, float time, uint incoming)
        {
            if (!Finite(x) || !Finite(y) || !Finite(z) || !Finite(time)) return false;
            if (count > 0 && unchecked((int)(incoming - sequence)) <= 0) return false;
            Sample sample = new Sample { x = x, y = y, z = z, time = time };
            sequence = incoming;
            if (count > 0 && time <= At(count - 1).time)
            {
                // A coalesced arrival has no measured duration. Do not manufacture
                // a future clock or derive a velocity by dividing by near-zero time.
                sample.time = At(count - 1).time;
                Set(count - 1, sample);
                coalescedArrivals++;
            }
            else if (count < Capacity) Set(count++, sample);
            else
            {
                a = b; b = c; c = d; d = e; e = f; f = g; g = h; h = sample;
            }
            return true;
        }

        internal bool TrySample(float time, out float x, out float y, out float z)
        {
            x = y = z = 0;
            if (count == 0) return false;
            Sample result = At(count - 1);
            if (Finite(time))
            {
                if (time <= a.time) result = a;
                else
                {
                    for (int i = 1; i < count; i++)
                    {
                        Sample next = At(i);
                        if (time > next.time) continue;
                        Sample previous = At(i - 1);
                        double t = Math.Max(0, Math.Min(1, (time - previous.time) / (next.time - previous.time)));
                        result.x = (float)(previous.x + ((double)next.x - previous.x) * t);
                        result.y = (float)(previous.y + ((double)next.y - previous.y) * t);
                        result.z = (float)(previous.z + ((double)next.z - previous.z) * t);
                        break;
                    }
                }
            }
            // A missing packet holds the last authoritative point; never free-fly.
            x = result.x; y = result.y; z = result.z;
            return true;
        }

        private static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }

    // #246 hybrid-source-clock：源采样时刻的线量化与跨端映射（Unity-free，便于离线复算）。
    // 口径（plan B.1，sisyphus 已批）：发送端写入 Time.unscaledTime 毫秒（真实时间域，hit-stop
    // 照走；源端冻结时位置不动而时间前进 ⇒ 接收端插值自然表现为冻结，不触发外推）。接收端对每个
    // owner 估计一个常数 offset = min(receivedAt - sourceSeconds)，只取前 N 个包；映射后的时间与
    // 本地真实时间轴同域，可直接与"本地 Time.unscaledTime - Delay"比较。比较一律 wrap-safe。
    internal static class SourceClock
    {
        internal const int SeedPackets = 8;
        // 一次 offset 观察无效（例如源时间回退/超界）时用于忽略，不写入估计。
        internal static uint ToMillis(float seconds)
        {
            if (float.IsNaN(seconds) || float.IsInfinity(seconds) || seconds < 0f) return 0;
            double millis = System.Math.Round((double)seconds * 1000.0);
            if (millis < 0.0) return 0;
            if (millis >= 4294967295.0) return uint.MaxValue;
            return (uint)millis;
        }

        internal static float ToSeconds(uint millis)
        {
            return (float)(millis / 1000.0);
        }

        // 源域毫秒 → 本地真实时间轴（秒）。
        internal static float Map(uint sourceMillis, float offsetSeconds)
        {
            return ToSeconds(sourceMillis) + offsetSeconds;
        }

        // wrap-safe：a 是否严格新于 b（0x30 的 IsProjectileSampleNewer 同口径）。
        internal static bool IsNewer(uint incoming, uint previous)
        {
            return unchecked((int)(incoming - previous)) > 0;
        }
    }
}
