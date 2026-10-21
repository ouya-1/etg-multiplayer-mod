using System;
using System.Globalization;

namespace EtgMultiplayer
{
    // #271 记录仪诊断模式（纯逻辑，不引用 UnityEngine/BepInEx；可离线 csc -langversion:5 编译验证）。
    //
    // 启动时由环境变量 ETGM_RECORDER_MODE 选择：只有显式 heavy（Trim + OrdinalIgnoreCase 精确匹配）
    // 启用重型诊断；缺省、空、light、其他任何非空值一律 light（未知值在回执里追加 reason 警告，
    // 绝不因 full/1/true/on 之类模糊值意外开重型）。只要求启动时选择，不提供热切换或卸载机制。
    //
    // 本文件同时是“未启用/不可用/缺样本字段不伪报 0”的文本口径载体：
    //   disabled = 该模式未启用该项（light 的全部重型字段）；
    //   n/a      = 该模式已启用但本次不可用（探针不存在/安装失败/本帧缺样本）。
    internal static class AllocRecorderMode
    {
        internal const string EnvName = "ETGM_RECORDER_MODE";
        internal const string Light = "light";
        internal const string Heavy = "heavy";
        internal const string Disabled = "disabled";
        internal const string NotAvailable = "n/a";

        internal struct Parsed
        {
            public bool Heavy;
            public string ModeName;
            public string Source;
            public bool UnknownValue;
            public string RawValue;
        }

        internal struct InstallCounts
        {
            public int FrameProbes;
            public int LateProbes;
            public bool CameraRenderAvailable;
            public int CameraRender;
            public bool MethodTimersAvailable;
            public int MethodTimers;
            public int MethodTimersFailed;
            public bool HookTimersAvailable;
            public int HookTimers;
            public bool CameraTripleAvailable;
            public int CameraTriple;
            public bool BeforeRenderAvailable;
            public int BeforeRender;
            public int Stopwatches;
            public int StopwatchesAttempted;
            public bool GapRingAvailable;
        }

        internal static Parsed ParseValue(string raw)
        {
            Parsed p = new Parsed();
            p.ModeName = Light;
            p.Source = "default";
            p.Heavy = false;
            p.UnknownValue = false;
            p.RawValue = null;
            if (raw == null) return p;
            string trimmed = raw.Trim();
            if (trimmed.Length == 0) return p;
            p.Source = "env";
            p.RawValue = trimmed;
            if (string.Equals(trimmed, Heavy, StringComparison.OrdinalIgnoreCase))
            {
                p.Heavy = true;
                p.ModeName = Heavy;
                return p;
            }
            if (!string.Equals(trimmed, Light, StringComparison.OrdinalIgnoreCase)) p.UnknownValue = true;
            return p;
        }

        // 启动回执：每进程恰好一条；light 的重型项一律 disabled（不是 0），heavy 的未安装项 n/a。
        internal static string BuildReceipt(string role, Parsed parsed, InstallCounts counts)
        {
            string cameraRender = counts.CameraRenderAvailable
                ? counts.CameraRender.ToString(CultureInfo.InvariantCulture)
                : NotAvailable;
            System.Text.StringBuilder sb = new System.Text.StringBuilder(220);
            sb.Append("ALLOC-RECORDER role=").Append(string.IsNullOrEmpty(role) ? "-" : role);
            sb.Append(" mode=").Append(parsed.Heavy ? Heavy : Light);
            sb.Append(" source=").Append(string.IsNullOrEmpty(parsed.Source) ? "default" : parsed.Source);
            if (parsed.Source == "env" && parsed.RawValue != null)
                sb.Append(" raw=").Append(parsed.RawValue);
            sb.Append(parsed.Heavy ? " heavy=enabled" : " heavy=disabled");
            sb.Append(" frameProbes=").Append(counts.FrameProbes.ToString(CultureInfo.InvariantCulture));
            sb.Append(" lateProbe=").Append(counts.LateProbes.ToString(CultureInfo.InvariantCulture));
            sb.Append(" cameraRender=").Append(cameraRender);
            if (parsed.Heavy)
            {
                sb.Append(" methodTimers=").Append(CountText(counts.MethodTimersAvailable, counts.MethodTimers));
                sb.Append(" methodTimersFailed=").Append(CountText(counts.MethodTimersAvailable, counts.MethodTimersFailed));
                sb.Append(" hookTimers=").Append(CountText(counts.HookTimersAvailable, counts.HookTimers));
                sb.Append(" cameraTriple=").Append(CountText(counts.CameraTripleAvailable, counts.CameraTriple));
                sb.Append(" beforeRender=").Append(CountText(counts.BeforeRenderAvailable, counts.BeforeRender));
                sb.Append(" stopwatches=").Append((counts.StopwatchesAttempted > 0 && counts.Stopwatches > counts.StopwatchesAttempted)
                    ? counts.StopwatchesAttempted.ToString(CultureInfo.InvariantCulture)
                    : counts.Stopwatches.ToString(CultureInfo.InvariantCulture))
                  .Append('/').Append(counts.StopwatchesAttempted.ToString(CultureInfo.InvariantCulture));
                sb.Append(" gapRing=").Append(counts.GapRingAvailable ? "1" : NotAvailable);
            }
            else
            {
                sb.Append(" methodTimers=disabled hookTimers=disabled cameraTriple=disabled");
                sb.Append(" beforeRender=disabled stopwatches=disabled gapRing=disabled");
            }
            if (parsed.UnknownValue) sb.Append(" reason=unknown-value");
            return sb.ToString();
        }

        private static string CountText(bool available, int value)
        {
            return available ? value.ToString(CultureInfo.InvariantCulture) : NotAvailable;
        }

        internal static string SummarySuffix(bool heavy)
        {
            return heavy ? " diagMode=heavy" : " diagMode=light";
        }

        internal static string FieldText(bool heavy, bool available, string heavyValue)
        {
            if (!heavy) return Disabled;
            if (!available) return NotAvailable;
            return heavyValue == null ? "" : heavyValue;
        }

        // 缺 mark 的桶写 -1（AllocRecorder 内），这里统一显示 n/a；正常帧仍输出整数 KB。
        internal static string KbText(long kb)
        {
            return kb < 0 ? NotAvailable : kb.ToString(CultureInfo.InvariantCulture);
        }

        internal static string SummaryPlaceholders(bool heavy, bool methodReady, bool cameraReady, bool hookReady)
        {
            if (!heavy) return " topMethods=disabled cameraSummary=disabled gapSummary=disabled hookSummary=disabled";
            System.Text.StringBuilder sb = new System.Text.StringBuilder(96);
            if (!methodReady) sb.Append(" topMethods=n/a");
            if (!cameraReady) sb.Append(" cameraSummary=n/a");
            if (!hookReady) sb.Append(" gapSummary=n/a");
            if (!hookReady) sb.Append(" hookSummary=n/a");
            return sb.ToString();
        }
    }
}
