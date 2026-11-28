using System;

namespace EtgMultiplayer
{
    // BulletScriptBehavior velocity is a one-frame correction, not a trajectory.
    // Keep a short position history without per-sample or per-frame allocations.
    internal struct ProjectileMotionHistory
    {
        internal const float Delay = 0.055f;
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

        // #246：从最新样本沿末段速度有界外推（forward 由调用方夹在 ExtrapolationLimit 内）。
        // 末段跨度 <=0（coalesced/单样本）时退回最新点，不制造速度。
        internal void Extrapolate(float forward, out float x, out float y, out float z)
        {
            Sample last = At(count - 1);
            x = last.x; y = last.y; z = last.z;
            if (!(forward > 0f) || count < 2) return;
            Sample previous = At(count - 2);
            float span = last.time - previous.time;
            if (!(span > 0.0001f)) return;
            x = last.x + (last.x - previous.x) / span * forward;
            y = last.y + (last.y - previous.y) / span * forward;
            z = last.z + (last.z - previous.z) / span * forward;
        }

        // Track 2：单样本（count == 1，仅收到出生包）或合并到达（span <= 0）时使用 0x30 包内已解码的
        // fallbackVx/fallbackVy 做连续线性外推 pos + vel * dt，消除出膛冻结与 BirthGroup 回拉抽搐。
        internal void Extrapolate(float forward, float fallbackVx, float fallbackVy, out float x, out float y, out float z)
        {
            if (count < 1) { x = y = z = 0f; return; }
            Sample last = At(count - 1);
            x = last.x; y = last.y; z = last.z;
            if (!(forward > 0f)) return;
            if (count >= 2)
            {
                Sample previous = At(count - 2);
                float span = last.time - previous.time;
                if (span > 0.0001f)
                {
                    x = last.x + (last.x - previous.x) / span * forward;
                    y = last.y + (last.y - previous.y) / span * forward;
                    z = last.z + (last.z - previous.z) / span * forward;
                    return;
                }
            }
            if (Finite(fallbackVx) && Finite(fallbackVy))
            {
                x = last.x + fallbackVx * forward;
                y = last.y + fallbackVy * forward;
            }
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
        // #267：源时刻=对端进程 uptime，启动先后是合法常数偏移；只有明显离谱的 |age| 才视为不可信。
        // 300 s 覆盖进程启动差（实测 12.18 s）；u32 垃圾值落入 ±300 窗口的概率约 0.014%。
        internal const float MaxSeedAge = 300f;
        // #267 F0b：窗口内累计 32 次 Observe 仍无种子 ⇒ 回落到达时间轴（32×~50ms ≈ 1.6 s 有界）。
        // 4×SeedPackets 留出重连/抖动余量，又远小于一次战斗段；回落只在"全部样本不可信"时触发。
        internal const int FallbackAttempts = 32;
        // #267 F0c/F0f：只读诊断快照（不进产品逻辑；估计器/表现钟内更新）。
        internal static float DiagOffset;
        internal static int DiagSamples;
        internal static bool DiagSeeded;
        internal static int DiagRejectedAges;   // 进程累计，Reset 时归零（会话/owner 换绑点）
        internal static bool DiagFallback;      // 粘滞 OR
        internal static long FrozenFrames, AdvanceFrames;
        internal static float FrozenRatio()
        {
            long total = FrozenFrames + AdvanceFrames;
            return total > 0 ? (float)FrozenFrames / (float)total : 0f;
        }
        // A/B 与负控：同 DLL 上完全回到 134 语义（接收端用到达时间、无外推、player-relay 墙钟−Delay）。
        // 只读一次环境变量；默认关（新行为默认开）。
        internal static readonly bool Legacy =
            Environment.GetEnvironmentVariable("ETGM_SOURCE_CLOCK_LEGACY") == "1";
        // #246 诊断（默认关，关时零行为/零分配）：DIAG=有界节流汇总行；TRACE=有界环供新 probe 读取。
        internal static readonly bool Diag =
            Environment.GetEnvironmentVariable("ETGM_SOURCE_CLOCK_DIAG") == "1";
        internal static readonly bool Trace =
            Environment.GetEnvironmentVariable("ETGM_SOURCE_CLOCK_TRACE") == "1";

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

        internal static float InitialDisplayTime(float presentationTime, float wallTime)
        {
            return presentationTime >= 0f ? presentationTime : wallTime - ProjectileMotionHistory.Delay;
        }

        internal static bool IsFutureSampleAnomaly(float sampleTime, float presentationTime, float receivedAt)
        {
            // Require both local playback and wall-time arrival alignment to rule out a local hit-stop.
            return sampleTime - presentationTime > SourceSampleClock.ClockAnomalyLimit
                && sampleTime - (receivedAt - ProjectileMotionHistory.Delay) > SourceSampleClock.ClockAnomalyLimit;
        }

        // wrap-safe：a 是否严格新于 b（0x30 的 IsProjectileSampleNewer 同口径）。
        internal static bool IsNewer(uint incoming, uint previous)
        {
            return unchecked((int)(incoming - previous)) > 0;
        }
    }

    // #246：每个 owner 一份 offset 估计器（0x77 按 slot、0x30 按 host）。只取前 N=8 个包的
    // 最小 age = receivedAt - sourceSeconds；取到后按常数使用、不再修正（异常只走 HOLD，不回写）。
    internal struct SourceOffsetEstimator
    {
        private float offset;
        private int samples;
        private bool has;
        private int attempts;          // 窗口内 Observe 次数（含被拒；闭合后停止增长）
        private int rejectedAges;      // 窗口内不可信 age 次数
        private bool fallback;         // F0b 已回落（一次性）
        internal bool Has { get { return has; } }
        internal int Samples { get { return samples; } }
        internal float Offset { get { return offset; } }
        internal int Attempts { get { return attempts; } }
        internal int RejectedAges { get { return rejectedAges; } }
        internal bool Fallback { get { return fallback; } }
        internal bool Seeded { get { return has; } }   // 诊断口径 = Has（与旧 Has 相同时间点）

        internal void Reset()
        {
            offset = 0f; samples = 0; has = false;
            attempts = 0; rejectedAges = 0; fallback = false;
            SourceClock.DiagOffset = 0f; SourceClock.DiagSamples = 0; SourceClock.DiagSeeded = false;
            SourceClock.DiagRejectedAges = 0; SourceClock.DiagFallback = false;
        }

        internal void Observe(uint sourceMillis, float receivedAt)
        {
            if (has && (fallback || samples >= SourceClock.SeedPackets)) return;   // 窗口闭合（同旧早退语义）
            if (attempts < int.MaxValue) attempts++;
            float age = receivedAt - SourceClock.ToSeconds(sourceMillis);
            bool plausible = !float.IsNaN(age) && !float.IsInfinity(age)
                && age >= -SourceClock.MaxSeedAge && age <= SourceClock.MaxSeedAge;
            if (plausible)
            {
                if (!has || age < offset) { offset = age; has = true; }
                if (samples < int.MaxValue) samples++;
            }
            else
            {
                if (rejectedAges < int.MaxValue) rejectedAges++;
                SourceClock.DiagRejectedAges++;
                // F0b：窗口内 32 次仍无种子且该包 age 有限 ⇒ 用该包 age 作常数 offset（=到达轴）。
                bool fallbackEligible = !float.IsNaN(age) && !float.IsInfinity(age);
                if (fallbackEligible && !has && !fallback && attempts >= SourceClock.FallbackAttempts)
                {
                    offset = age; has = true; fallback = true;
                    SourceClock.DiagFallback = true;
                }
            }
            SourceClock.DiagOffset = has ? offset : 0f;
            SourceClock.DiagSamples = samples;
            SourceClock.DiagSeeded = has;
        }

        // #246 分类（只读计数，plan B.1）：0=none，1=netGap（到达间隔 > 2×EMA 且源时间差≈到达差），
        // 2=sourceStall（样本仍到达但源时间前进≈0）。逐包调用，无分配。
        private float lastArrival, arrivalEma;
        private uint lastSourceMillis;
        private bool arrivalSeeded;

        internal byte Classify(uint sourceMillis, float receivedAt)
        {
            byte kind = 0;
            if (arrivalSeeded)
            {
                float arrivalDelta = receivedAt - lastArrival;
                float sourceDelta = (float)unchecked((int)(sourceMillis - lastSourceMillis)) / 1000f;
                if (arrivalDelta > 0f)
                {
                    float ema = arrivalEma > 0f ? arrivalEma : 0.05f;
                    if (arrivalDelta > ema * 2f && sourceDelta >= arrivalDelta * 0.5f) kind = 1;
                    else if (arrivalDelta < ema * 2f && sourceDelta < 0.002f) kind = 2;
                    arrivalEma = ema * 0.875f + arrivalDelta * 0.125f;
                }
            }
            lastArrival = receivedAt; lastSourceMillis = sourceMillis; arrivalSeeded = true;
            return kind;
        }
    }

    // #246：有界、零分配的源时钟轨迹行（ETGM_SOURCE_CLOCK_TRACE=1 时由接收/渲染点写入；
    // 新 probe 驱动按索引读走并写自己的 CSV；固定容量覆盖写）。
    internal struct SourceClockTraceRow
    {
        internal byte channel;      // 0=0x30 enemy，1=0x77 teammate
        internal int slot;
        internal uint id;
        internal uint sourceMillis;
        internal float receivedAt;
        internal float displayTime;
        internal byte mode;
        internal byte flags;
    }

    // #246：逐实体的表现时钟 + 取样模式（Unity-free；0x77/0x30 共用）。displayTime 在本地真实时间轴
    // 上按调用方给的 gameDelta（BraveTime.DeltaTime）推进 ⇒ 本地 hit-stop 停钟；源端冻结时样本时间
    // 前进而位置不动 ⇒ 插值自然冻结，不进入外推。查询模式：INTERP/EXTRAP/HOLD（RELOCATE 仅 0x30）。
    internal struct SourceSampleClock
    {
        internal const float ExtrapolationLimit = 0.120f;
        internal const float ClockAnomalyLimit = 0.250f;
        internal const byte ModeInterp = 0, ModeExtrap = 1, ModeHold = 2, ModeRelocate = 3, ModeRecover = 4;
        private float displayTime;
        private bool seeded;
        private bool targetSeen;
        private float targetX, targetY, targetDisplayTime;
        internal int interpFrames, extrapFrames, holdFrames, recoverFrames, relocateFrames, anomalyFrames;

        // #279：distance-ring 长帧拆分预算（PLAN-279-A1 rev5 §2.1(c)；顺序冻结，勿调换采样/退出/缩放）。
        // 12 个固定槽 + 静态 scratch 插入排序，无逐帧分配；连续长帧=帧率阶跃交 legacy，60 帧只是安全帽。
        // #279b 统一口径（SPEC-UNIFIED-METRIC-279B §2）：环采样窗口 = PREREG 常态 4–30ms（dt 为本帧 game time）。
        // 旧口径 dt<=0.04 把 31–40ms 灰区天然步长收进预算，N_max 被 v×dt 抬高后 cap=1.05×N_max 越过 P1 gate；
        // 触发仍为 game dt>0.04 且上一帧非长帧，与判定侧 L 的 game dt 同源。
        internal const float SplitCapK = 1.45f;
        internal const float SplitPeakFactor = 1.05f;
        internal const float SplitFloor = 0.02f;
        internal const float SplitTriggerDelta = 0.04f;
        internal const float SplitNormalMinDelta = 0.004f;   // #279b 常态环采样下界（PREREG 常态 4–30ms）
        internal const float SplitNormalMaxDelta = 0.030f;   // #279b 常态环采样上界（31–40ms 灰区不入预算）
        internal const float SplitMinSpeed = 0.05f;
        internal const float WinsorFactor = 4f;
        internal const int SplitMaxFrames = 60;
        private float normalStep0, normalStep1, normalStep2, normalStep3, normalStep4, normalStep5;
        private float normalStep6, normalStep7, normalStep8, normalStep9, normalStep10, normalStep11;
        private int sampleCount, sampleIndex;
        private bool splitActive;
        private int splitFrames;
        private float splitLimit;
        private float lastDt;
        private static readonly float[] MedianScratch = new float[12];

        internal bool Seeded { get { return seeded; } }
        internal float DisplayTime { get { return displayTime; } }

        internal void Reset()
        {
            displayTime = 0f; seeded = false; targetSeen = false;
            interpFrames = extrapFrames = holdFrames = recoverFrames = relocateFrames = anomalyFrames = 0;
            sampleCount = 0; sampleIndex = 0; splitActive = false; splitFrames = 0; splitLimit = 0f; lastDt = 0f;
        }

        internal void Seed(float value)
        {
            displayTime = value; seeded = true; targetSeen = false;
        }

        // 明确重定位（仅 0x30 的 SOURCE_RELOCATED）：时钟直接对齐到该样本，单帧豁免回正限速。
        internal void Relocate(float value)
        {
            displayTime = value; seeded = true; targetSeen = false; relocateFrames++;
        }

        internal void Anomaly()
        {
            anomalyFrames++;
        }

        // A/B 对照（ETGM_REPLICA_LEGACY_CLOCK=1）：查询时刻直接用墙钟（真实时间−Delay），
        // 不按游戏时间推进；历史仍按源时间映射，二者只差时钟推进口径。
        internal void Align(float value)
        {
            displayTime = value; seeded = true;
        }

        // 与现有 replica 表现钟同数值口径：goal=本地 Time.unscaledTime−Delay，1.15×/2× 有界追赶，
        // 落后/超前 >1s 直接重锚（会话恢复）。gameDelta 由调用方传 BraveTime.DeltaTime。
        internal void Advance(float goal, float gameDelta)
        {
            if (!(goal > 0f) || float.IsNaN(goal) || float.IsInfinity(goal)) return;
            if (!seeded) { displayTime = goal; seeded = true; return; }
            if (displayTime > goal + 1f) { displayTime = goal; targetSeen = false; return; }
            float gap = goal - displayTime;
            if (gap <= 0f) { displayTime = goal; return; }
            float step = gameDelta;
            if (float.IsNaN(step) || step < 0f) step = 0f;
            if (step > gap) step = gap;
            float rate = gap > 0.25f ? 2f : 1.15f;
            float advance = step * rate;
            displayTime += advance > gap ? gap : advance;
        }

        // 取当前 displayTime 的目标位置：历史覆盖内插值；超过最新样本则 ≤120ms 有界外推，
        // 超限夹在 newest+120ms（HOLD，不再前进）。返回本帧唯一主模式。
        internal byte SampleTarget(ProjectileMotionHistory history, out float x, out float y, out float z)
        {
            return SampleTarget(history, ExtrapolationLimit, out x, out y, out z);
        }

        internal byte SampleTarget(ProjectileMotionHistory history, float maxExtrapolation, out float x, out float y, out float z)
        {
            x = y = z = 0f;
            if (history.Count == 0) { holdFrames++; return ModeHold; }   // 无 target 不计数
            float newest = history.NewestTime;
            byte mode;
            if (displayTime > newest)
            {
                float forward = displayTime - newest;
                float capped = forward < maxExtrapolation ? forward : maxExtrapolation;
                history.Extrapolate(capped, out x, out y, out z);
                if (forward < maxExtrapolation) { extrapFrames++; mode = ModeExtrap; }
                else { holdFrames++; mode = ModeHold; }
            }
            else if (history.TrySample(displayTime, out x, out y, out z)) { interpFrames++; mode = ModeInterp; }
            else { holdFrames++; mode = ModeHold; }
            CountTargetMotion(x, y);
            return mode;
        }

        internal byte SampleTarget(ProjectileMotionHistory history, float maxExtrapolation,
            float fallbackVx, float fallbackVy, out float x, out float y, out float z)
        {
            x = y = z = 0f;
            if (history.Count == 0) { holdFrames++; return ModeHold; }
            float newest = history.NewestTime;
            byte mode;
            if (displayTime > newest)
            {
                float forward = displayTime - newest;
                float capped = forward < maxExtrapolation ? forward : maxExtrapolation;
                history.Extrapolate(capped, fallbackVx, fallbackVy, out x, out y, out z);
                if (forward < maxExtrapolation) { extrapFrames++; mode = ModeExtrap; }
                else { holdFrames++; mode = ModeHold; }
            }
            else if (history.TrySample(displayTime, out x, out y, out z)) { interpFrames++; mode = ModeInterp; }
            else { holdFrames++; mode = ModeHold; }
            CountTargetMotion(x, y);
            return mode;
        }

        // #267 F0f：只有表现钟前进时才比较 target —— 暂停/hit-stop（gameDelta=0，displayTime 不前进）
        // 不产生 Frozen。位移 ≤1e-4（平方 ≤1e-8）⇒ 冻结帧。首帧/重锚首帧计入 advance。
        private void CountTargetMotion(float x, float y)
        {
            if (!targetSeen)
            {
                targetSeen = true;
                SourceClock.AdvanceFrames++;
            }
            else if (displayTime > targetDisplayTime + 0.000001f)
            {
                float dx = x - targetX, dy = y - targetY;
                if (dx * dx + dy * dy <= 0.00000001f) SourceClock.FrozenFrames++;
                else SourceClock.AdvanceFrames++;
            }
            targetX = x; targetY = y; targetDisplayTime = displayTime;
        }

        // 回正：单帧显示位移上限 = max(recentSpeed×dt×2, 0.02px)（复用 replicaJumpCap 口径），
        // 超限按上限移动、余量后续帧追，不一次补完。
        // #279：distance-ring 长帧拆分预算（PLAN-279-A1 rev5 §2.1(c) 冻结顺序）；#279b 统一采样口径。
        // 常态帧逐位保持旧上限；GC 长帧当帧 target 一次前进 ~0.14 时，用 12 样本距离环的
        // N_med/N_max 给出 max(1.45×N_med, 1.05×N_max, 0.02) 的拆分预算，余量后续帧以同一限制追平。
        // 连续长帧（帧率阶跃）清拆分交 legacy；60 帧安全帽。采样必须在夹前退出之前，否则环永远建不起来。
        internal void ClampCorrection(ref float x, ref float y, float hereX, float hereY,
            float recentSpeed, float dt)
        {
            float dx = x - hereX, dy = y - hereY;
            float distance = (float)System.Math.Sqrt((double)(dx * dx + dy * dy));
            float legacyLimit = recentSpeed * dt * 2f;
            if (!(legacyLimit > SplitFloor)) legacyLimit = SplitFloor;
            bool longFrame = dt > SplitTriggerDelta && lastDt <= SplitTriggerDelta;
            lastDt = dt;
            if (dt > SplitTriggerDelta && !longFrame) { splitActive = false; splitFrames = 0; }
            bool wasSplit = splitActive;
            if (longFrame && sampleCount >= 4 && recentSpeed > SplitMinSpeed)
            {
                splitLimit = SplitCapK * NormalStepMedian();
                float peak = SplitPeakFactor * NormalStepMax();
                if (peak > splitLimit) splitLimit = peak;
                if (splitLimit < SplitFloor) splitLimit = SplitFloor;
                splitActive = true;
                splitFrames = 0;
            }
            float limit = legacyLimit;
            if (splitActive && splitLimit < limit) limit = splitLimit;
            if (!splitActive && !wasSplit && dt >= SplitNormalMinDelta && dt <= SplitNormalMaxDelta
                && recentSpeed > SplitMinSpeed && distance > 0.0001f && distance <= legacyLimit)
            {
                float nm = NormalStepMedian();
                if (!(sampleCount >= 4 && distance > WinsorFactor * nm)) PushNormalStep(distance);
            }
            if (!(distance > limit) || !(limit > 0f))
            {
                splitActive = false; splitFrames = 0;
                return;
            }
            float scale = limit / distance;
            x = hereX + dx * scale;
            y = hereY + dy * scale;
            if (splitActive && ++splitFrames > SplitMaxFrames) { splitActive = false; splitFrames = 0; }
        }

        private float NormalStepAt(int index)
        {
            switch (index)
            {
                case 0: return normalStep0; case 1: return normalStep1; case 2: return normalStep2;
                case 3: return normalStep3; case 4: return normalStep4; case 5: return normalStep5;
                case 6: return normalStep6; case 7: return normalStep7; case 8: return normalStep8;
                case 9: return normalStep9; case 10: return normalStep10; default: return normalStep11;
            }
        }

        private void SetNormalStep(int index, float value)
        {
            switch (index)
            {
                case 0: normalStep0 = value; break; case 1: normalStep1 = value; break;
                case 2: normalStep2 = value; break; case 3: normalStep3 = value; break;
                case 4: normalStep4 = value; break; case 5: normalStep5 = value; break;
                case 6: normalStep6 = value; break; case 7: normalStep7 = value; break;
                case 8: normalStep8 = value; break; case 9: normalStep9 = value; break;
                case 10: normalStep10 = value; break; default: normalStep11 = value; break;
            }
        }

        private void PushNormalStep(float value)
        {
            SetNormalStep(sampleIndex, value);
            sampleIndex++;
            if (sampleIndex >= 12) sampleIndex = 0;
            if (sampleCount < 12) sampleCount++;
        }

        // 中位/最大值：仅 sampleCount 个槽有效；静态 scratch 插入排序，一次性类型初始化、无逐帧分配。
        private float NormalStepMedian()
        {
            int n = sampleCount;
            if (n <= 0) return 0f;
            for (int i = 0; i < n; i++) MedianScratch[i] = NormalStepAt(i);
            for (int i = 1; i < n; i++)
            {
                float value = MedianScratch[i];
                int j = i - 1;
                while (j >= 0 && MedianScratch[j] > value) { MedianScratch[j + 1] = MedianScratch[j]; j--; }
                MedianScratch[j + 1] = value;
            }
            return MedianScratch[n / 2];
        }

        private float NormalStepMax()
        {
            int n = sampleCount;
            if (n <= 0) return 0f;
            for (int i = 0; i < n; i++) MedianScratch[i] = NormalStepAt(i);
            for (int i = 1; i < n; i++)
            {
                float value = MedianScratch[i];
                int j = i - 1;
                while (j >= 0 && MedianScratch[j] > value) { MedianScratch[j + 1] = MedianScratch[j]; j--; }
                MedianScratch[j + 1] = value;
            }
            return MedianScratch[n - 1];
        }
    }
}
