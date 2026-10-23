using System;
using System.Globalization;

namespace EtgMultiplayer
{
    // #308 低噪声测量台：产品内运行时 arm 轮换（默认关闭）。
    //
    // 默认（ETGM_PERF_ARMS 未设/非法）：Count=1，Current 恒 0，Candidate(...) 恒 false，
    // 候选 A/B/C/D/E 分支永不进入，行为与未引入本类时一致。
    //
    // 开启（ETGM_PERF_ARMS=2..4，进程内只读一次）：
    //   ETGM_PERF_ARM_SECONDS=1..120（默认 14） 臂段长；
    //   ETGM_PERF_ARM_ITEM=none|A|B|C|D|E（默认 none） 只在对应候选臂上启用该候选。
    //   A/B 为既有候选；C/D/E 是本轮 #310/#311/#312 的独立候选槽（互不复用 A/B）。
    //   armId = floor(Time.realtimeSinceStartup / ETGM_PERF_ARM_SECONDS) % Count，由 Update
    //   帧首的 Tick 写入字段 Current；一帧内所有消费者读同一个值。每窗只带一个候选，
    //   item=A/B/C/D/E 都只在 arm 1 启用（arm 0 = 基线），所以 2 臂即可满足每臂 >=5 段（见 ArmForItem）。
    //
    // 本类不做任何分配：Tick 只做几次浮点/取模与字段写入，Candidate 只比较字符串常量。
    // 探针按字段名反射读取 Current/Ticks/Ready（GetField），所以这三个是普通静态字段。
    internal static class PerfArms
    {
        internal const int MaxArms = 4;

        private const float MinSeconds = 1f;
        private const float MaxSeconds = 120f;
        private const float DefaultSeconds = 14f;

        internal static readonly int Count = ParseCount(ReadEnv("ETGM_PERF_ARMS"));
        internal static readonly float Seconds = ParseSeconds(ReadEnv("ETGM_PERF_ARM_SECONDS"));
        internal static readonly string Item = ParseItem(ReadEnv("ETGM_PERF_ARM_ITEM"));

        // 探针反射读取（字段名固定，不要改成属性）。
        internal static int Current;
        internal static int Ticks;
        internal static bool Ready;

        // 帧首调用一次。now 取 Time.realtimeSinceStartup。
        internal static void Tick(float now)
        {
            Current = ArmAt(now, Count, Seconds);
            Ticks++;
            Ready = true;
        }

        // 纯函数（可离线测）：count<=1 -> 0；now/seconds 为 NaN/负值/零时 -> 0；
        // 否则 floor(now / seconds) % count。
        internal static int ArmAt(float now, int count, float seconds)
        {
            if (count <= 1) return 0;
            if (!IsUsable(now) || !IsUsable(seconds) || seconds <= 0f) return 0;
            double index = Math.Floor((double)now / seconds);
            if (double.IsNaN(index) || double.IsInfinity(index)) return 0;
            int arm = (int)(index % count);
            if (arm < 0) arm = 0;
            return arm;
        }

        internal static bool ActiveArm(int arm)
        {
            return ActiveArmAt(Count, Current, arm);
        }

        internal static bool Candidate(string item)
        {
            return CandidateAt(Item, item, Current, Count);
        }

        // A|B|C|D|E -> arm 1（每窗只带一个候选，2 臂=基线与候选），其余（含 none/null）-> -1。
        internal static int ArmForItem(string item)
        {
            if (item == "A") return 1;
            if (item == "B") return 1;
            if (item == "C") return 1;
            if (item == "D") return 1;
            if (item == "E") return 1;
            return -1;
        }

        // 只输出解析后的配置（不输出原始 env 文本）。
        internal static string ConfigText()
        {
            return "arms=" + Count.ToString(CultureInfo.InvariantCulture)
                + " seconds=" + Seconds.ToString("0.###", CultureInfo.InvariantCulture)
                + " item=" + Item;
        }

        // ---- 以下为可离线测的等价纯函数（Candidate/ActiveArm 都只委托到这里）。----

        internal static bool ActiveArmAt(int count, int current, int arm)
        {
            if (count <= 1 || arm < 0 || arm >= count) return false;
            return current == arm;
        }

        internal static bool CandidateAt(string configuredItem, string item, int current, int count)
        {
            if (count <= 1 || item == null) return false;
            if (current < 0 || current >= count) return false;
            if (!string.Equals(configuredItem, item, StringComparison.Ordinal)) return false;
            return current == ArmForItem(item);
        }

        internal static int ParseCount(string text)
        {
            int value;
            if (!string.IsNullOrEmpty(text)
                && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
                && value >= 1 && value <= MaxArms) return value;
            return 1;
        }

        internal static float ParseSeconds(string text)
        {
            float value;
            if (!string.IsNullOrEmpty(text)
                && float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && IsUsable(value) && value >= MinSeconds && value <= MaxSeconds) return value;
            return DefaultSeconds;
        }

        // 大小写敏感：只接受 A|B|C|D|E，其余（含小写、空串、null）-> "none"。
        internal static string ParseItem(string text)
        {
            if (text == "A") return "A";
            if (text == "B") return "B";
            if (text == "C") return "C";
            if (text == "D") return "D";
            if (text == "E") return "E";
            return "none";
        }

        private static string ReadEnv(string name)
        {
            try { return Environment.GetEnvironmentVariable(name); }
            catch (Exception) { return null; }
        }

        private static bool IsUsable(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) && value >= 0f;
        }
    }
}