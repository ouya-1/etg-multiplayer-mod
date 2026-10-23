using System;
using System.Globalization;

namespace EtgMultiplayer
{
    // #308 离线用例（无 Unity / 无游戏进程）：ArmAt 边界、env 解析、Candidate/ActiveArm 真值表、
    // Count=1 恒 0、Tick/Current/Ticks/Ready 集成。由 tests/test_perf_arms_offline.ps1 以 11 组
    // env 配置分别启动本 exe；每组都跑同一套用例，并核对静态配置确实是该组 env 解析出来的值。
    internal static class PerfArmsTests
    {
        private static int checks;
        private static int failures;

        private static int Main(string[] args)
        {
            string mode = args != null && args.Length > 0 ? args[0] : "default";
            int wantArms;
            float wantSeconds;
            string wantItem;
            switch (mode)
            {
                case "default": wantArms = 1; wantSeconds = 14f; wantItem = "none"; break;
                case "arms2a": wantArms = 2; wantSeconds = 5f; wantItem = "A"; break;
                case "arms2b": wantArms = 2; wantSeconds = 5f; wantItem = "B"; break;
                case "arms2c": wantArms = 2; wantSeconds = 5f; wantItem = "C"; break;
                case "arms2d": wantArms = 2; wantSeconds = 5f; wantItem = "D"; break;
                case "arms2e": wantArms = 2; wantSeconds = 5f; wantItem = "E"; break;
                case "arms3b": wantArms = 3; wantSeconds = 5f; wantItem = "B"; break;
                case "arms4b": wantArms = 4; wantSeconds = 5f; wantItem = "B"; break;
                case "bounds-hi": wantArms = 4; wantSeconds = 120f; wantItem = "A"; break;
                case "invalid": wantArms = 1; wantSeconds = 14f; wantItem = "none"; break;
                case "invalid2": wantArms = 1; wantSeconds = 14f; wantItem = "none"; break;
                default:
                    Console.WriteLine("PERF-ARMS-TESTS-FAIL unknown-mode " + mode);
                    return 2;
            }

            Check(!PerfArms.Ready, "ready-false-before-first-tick");
            Check(PerfArms.Ticks == 0, "ticks-zero-before-first-tick");

            ParsingTests();
            ArmAtTests();
            MappingTests();
            CandidateTableTests();
            ActiveArmTableTests();
            ConfigTests(wantArms, wantSeconds, wantItem);
            TickTests();
            GateIntegrationTests();
            CountOneIsInertTests();

            string secondsText = PerfArms.Seconds.ToString("0.###", CultureInfo.InvariantCulture);
            Console.WriteLine("PERF-ARMS-TESTS mode=" + mode
                + " arms=" + PerfArms.Count.ToString(CultureInfo.InvariantCulture)
                + " seconds=" + secondsText
                + " item=" + PerfArms.Item
                + " cases=" + checks.ToString(CultureInfo.InvariantCulture)
                + " failures=" + failures.ToString(CultureInfo.InvariantCulture));
            return failures == 0 ? 0 : 1;
        }

        private static void Check(bool condition, string name)
        {
            checks++;
            if (condition)
            {
                Console.WriteLine("PASS " + name);
                return;
            }
            failures++;
            Console.WriteLine("FAIL " + name);
        }

        // ---- env 文本解析（纯函数，不依赖进程 env）----
        private static void ParsingTests()
        {
            Check(PerfArms.ParseCount("1") == 1, "parse-count-1");
            Check(PerfArms.ParseCount("4") == 4, "parse-count-4");
            Check(PerfArms.ParseCount("2") == 2, "parse-count-2");
            Check(PerfArms.ParseCount(" 2 ") == 2, "parse-count-spaces");
            Check(PerfArms.ParseCount("0") == 1, "parse-count-zero->1");
            Check(PerfArms.ParseCount("5") == 1, "parse-count-5->1");
            Check(PerfArms.ParseCount("-1") == 1, "parse-count-negative->1");
            Check(PerfArms.ParseCount("2.0") == 1, "parse-count-float->1");
            Check(PerfArms.ParseCount("abc") == 1, "parse-count-text->1");
            Check(PerfArms.ParseCount("") == 1, "parse-count-empty->1");
            Check(PerfArms.ParseCount(null) == 1, "parse-count-null->1");

            Check(PerfArms.ParseSeconds("14") == 14f, "parse-seconds-14");
            Check(PerfArms.ParseSeconds("1") == 1f, "parse-seconds-min");
            Check(PerfArms.ParseSeconds("120") == 120f, "parse-seconds-max");
            Check(PerfArms.ParseSeconds("14.5") == 14.5f, "parse-seconds-fraction");
            Check(PerfArms.ParseSeconds(" 6 ") == 6f, "parse-seconds-spaces");
            Check(PerfArms.ParseSeconds("0.999") == 14f, "parse-seconds-below-min->14");
            Check(PerfArms.ParseSeconds("121") == 14f, "parse-seconds-above-max->14");
            Check(PerfArms.ParseSeconds("0") == 14f, "parse-seconds-zero->14");
            Check(PerfArms.ParseSeconds("-5") == 14f, "parse-seconds-negative->14");
            Check(PerfArms.ParseSeconds("NaN") == 14f, "parse-seconds-nan->14");
            Check(PerfArms.ParseSeconds("Infinity") == 14f, "parse-seconds-inf->14");
            Check(PerfArms.ParseSeconds("abc") == 14f, "parse-seconds-text->14");
            Check(PerfArms.ParseSeconds("") == 14f, "parse-seconds-empty->14");
            Check(PerfArms.ParseSeconds(null) == 14f, "parse-seconds-null->14");

            Check(PerfArms.ParseItem("none") == "none", "parse-item-none");
            Check(PerfArms.ParseItem("A") == "A", "parse-item-A");
            Check(PerfArms.ParseItem("B") == "B", "parse-item-B");
            Check(PerfArms.ParseItem("C") == "C", "parse-item-C");
            Check(PerfArms.ParseItem("D") == "D", "parse-item-D");
            Check(PerfArms.ParseItem("E") == "E", "parse-item-E");
            Check(PerfArms.ParseItem("a") == "none", "parse-item-lowercase->none");
            Check(PerfArms.ParseItem("c") == "none", "parse-item-lowercase-c->none");
            Check(PerfArms.ParseItem("F") == "none", "parse-item-other->none");
            Check(PerfArms.ParseItem("") == "none", "parse-item-empty->none");
            Check(PerfArms.ParseItem(null) == "none", "parse-item-null->none");
        }

        // ---- ArmAt 纯函数边界 ----
        private static void ArmAtTests()
        {
            Check(PerfArms.ArmAt(0f, 1, 14f) == 0, "armat-count1-zero");
            Check(PerfArms.ArmAt(1000f, 1, 14f) == 0, "armat-count1-huge");
            Check(PerfArms.ArmAt(5f, 0, 14f) == 0, "armat-count0");
            Check(PerfArms.ArmAt(5f, -2, 14f) == 0, "armat-count-negative");

            Check(PerfArms.ArmAt(-1f, 2, 5f) == 0, "armat-now-negative");
            Check(PerfArms.ArmAt(-0.001f, 2, 5f) == 0, "armat-now-small-negative");
            Check(PerfArms.ArmAt(float.NaN, 2, 5f) == 0, "armat-now-nan");
            Check(PerfArms.ArmAt(float.PositiveInfinity, 2, 5f) == 0, "armat-now-inf");
            Check(PerfArms.ArmAt(float.NegativeInfinity, 2, 5f) == 0, "armat-now-negative-inf");

            Check(PerfArms.ArmAt(100f, 2, 0f) == 0, "armat-seconds-zero");
            Check(PerfArms.ArmAt(100f, 2, -5f) == 0, "armat-seconds-negative");
            Check(PerfArms.ArmAt(100f, 2, float.NaN) == 0, "armat-seconds-nan");
            Check(PerfArms.ArmAt(100f, 2, float.PositiveInfinity) == 0, "armat-seconds-inf");

            Check(PerfArms.ArmAt(0f, 2, 5f) == 0, "armat-c2s5-0");
            Check(PerfArms.ArmAt(4.999f, 2, 5f) == 0, "armat-c2s5-4.999");
            Check(PerfArms.ArmAt(5f, 2, 5f) == 1, "armat-c2s5-5");
            Check(PerfArms.ArmAt(9.999f, 2, 5f) == 1, "armat-c2s5-9.999");
            Check(PerfArms.ArmAt(10f, 2, 5f) == 0, "armat-c2s5-10");
            Check(PerfArms.ArmAt(14.999f, 2, 5f) == 0, "armat-c2s5-14.999");
            Check(PerfArms.ArmAt(15f, 2, 5f) == 1, "armat-c2s5-15");

            Check(PerfArms.ArmAt(0f, 4, 5f) == 0, "armat-c4s5-0");
            Check(PerfArms.ArmAt(5f, 4, 5f) == 1, "armat-c4s5-5");
            Check(PerfArms.ArmAt(10f, 4, 5f) == 2, "armat-c4s5-10");
            Check(PerfArms.ArmAt(15f, 4, 5f) == 3, "armat-c4s5-15");
            Check(PerfArms.ArmAt(20f, 4, 5f) == 0, "armat-c4s5-20-wrap");
            Check(PerfArms.ArmAt(25f, 4, 5f) == 1, "armat-c4s5-25");

            // 预注册 §1 的默认段长口径（14s 两臂）：0..13.99 -> 0，14 -> 1，28 -> 0。
            Check(PerfArms.ArmAt(0f, 2, 14f) == 0, "armat-c2s14-0");
            Check(PerfArms.ArmAt(13.999f, 2, 14f) == 0, "armat-c2s14-13.999");
            Check(PerfArms.ArmAt(14f, 2, 14f) == 1, "armat-c2s14-14");
            Check(PerfArms.ArmAt(27.999f, 2, 14f) == 1, "armat-c2s14-27.999");
            Check(PerfArms.ArmAt(28f, 2, 14f) == 0, "armat-c2s14-28");

            Check(PerfArms.ArmAt(5.49f, 2, 5.5f) == 0, "armat-fraction-seconds-5.49");
            Check(PerfArms.ArmAt(5.5f, 2, 5.5f) == 1, "armat-fraction-seconds-5.5");
            Check(PerfArms.ArmAt(10.999f, 2, 5.5f) == 1, "armat-fraction-seconds-10.999");
            Check(PerfArms.ArmAt(11f, 2, 5.5f) == 0, "armat-fraction-seconds-11");
        }

        private static void MappingTests()
        {
            Check(PerfArms.ArmForItem("A") == 1, "arm-for-item-A");
            Check(PerfArms.ArmForItem("B") == 1, "arm-for-item-B");
            Check(PerfArms.ArmForItem("none") == -1, "arm-for-item-none");
            Check(PerfArms.ArmForItem("") == -1, "arm-for-item-empty");
            Check(PerfArms.ArmForItem("a") == -1, "arm-for-item-lowercase");
            Check(PerfArms.ArmForItem("C") == 1, "arm-for-item-C");
            Check(PerfArms.ArmForItem("D") == 1, "arm-for-item-D");
            Check(PerfArms.ArmForItem("E") == 1, "arm-for-item-E");
            Check(PerfArms.ArmForItem("F") == -1, "arm-for-item-other");
            Check(PerfArms.ArmForItem(null) == -1, "arm-for-item-null");
        }

        private static int ArmForItemManual(string item)
        {
            if (item == "A") return 1;
            if (item == "B") return 1;
            if (item == "C") return 1;
            if (item == "D") return 1;
            if (item == "E") return 1;
            return -1;
        }

        // Candidate 真值表：configured(none/A/B/C/D/E/null) × item(none/A/B/C/D/E) × count(0..4) × current(-1..5)。
        private static void CandidateTableTests()
        {
            string[] items = new string[] { "none", "A", "B", "C", "D", "E" };
            string[] configured = new string[] { "none", "A", "B", "C", "D", "E", null };
            int mismatches = 0;
            int cases = 0;
            for (int ci = 0; ci < configured.Length; ci++)
            {
                for (int ii = 0; ii < items.Length; ii++)
                {
                    for (int count = 0; count <= 4; count++)
                    {
                        for (int current = -1; current <= 5; current++)
                        {
                            cases++;
                            bool want;
                            if (count <= 1) want = false;
                            else if (current < 0 || current >= count) want = false;
                            else
                                want = string.Equals(configured[ci], items[ii], StringComparison.Ordinal)
                                    && current == ArmForItemManual(items[ii]);
                            bool got = PerfArms.CandidateAt(configured[ci], items[ii], current, count);
                            if (got != want) mismatches++;
                        }
                    }
                }
            }
            Check(mismatches == 0, "candidate-table cases=" + cases.ToString(CultureInfo.InvariantCulture)
                + " mismatches=" + mismatches.ToString(CultureInfo.InvariantCulture));
            Check(!PerfArms.CandidateAt("A", null, 1, 2), "candidate-null-item");
            Check(!PerfArms.CandidateAt(null, "A", 1, 2), "candidate-null-configured");
            Check(PerfArms.CandidateAt("A", "A", 1, 2), "candidate-A-hit");
            Check(!PerfArms.CandidateAt("A", "A", 0, 2), "candidate-A-wrong-arm");
            Check(PerfArms.CandidateAt("B", "B", 1, 2), "candidate-B-hit-arm1");
            Check(!PerfArms.CandidateAt("B", "B", 2, 3), "candidate-B-arm2-false");
            Check(!PerfArms.CandidateAt("B", "B", 2, 2), "candidate-B-current-out-of-count");
        }

        private static void ActiveArmTableTests()
        {
            Check(!PerfArms.ActiveArmAt(1, 0, 0), "active-at-count1");
            Check(!PerfArms.ActiveArmAt(0, 0, 0), "active-at-count0");
            Check(PerfArms.ActiveArmAt(2, 1, 1), "active-at-hit");
            Check(!PerfArms.ActiveArmAt(2, 1, 0), "active-at-other-arm");
            Check(!PerfArms.ActiveArmAt(2, 0, 1), "active-at-current-other");
            Check(!PerfArms.ActiveArmAt(2, 2, 2), "active-at-arm-out-of-count");
            Check(!PerfArms.ActiveArmAt(2, -1, -1), "active-at-negative");
            Check(PerfArms.ActiveArmAt(3, 2, 2), "active-at-c3-hit");
            Check(PerfArms.ActiveArmAt(4, 3, 3), "active-at-c4-hit");
        }

        private static void ConfigTests(int wantArms, float wantSeconds, string wantItem)
        {
            Check(PerfArms.Count == wantArms, "config-count=" + PerfArms.Count.ToString(CultureInfo.InvariantCulture)
                + " expected=" + wantArms.ToString(CultureInfo.InvariantCulture));
            Check(Math.Abs(PerfArms.Seconds - wantSeconds) < 0.0001f, "config-seconds="
                + PerfArms.Seconds.ToString("0.###", CultureInfo.InvariantCulture)
                + " expected=" + wantSeconds.ToString("0.###", CultureInfo.InvariantCulture));
            Check(PerfArms.Item == wantItem, "config-item=" + PerfArms.Item + " expected=" + wantItem);
            string want = "arms=" + wantArms.ToString(CultureInfo.InvariantCulture)
                + " seconds=" + wantSeconds.ToString("0.###", CultureInfo.InvariantCulture)
                + " item=" + wantItem;
            Check(PerfArms.ConfigText() == want, "config-text=" + PerfArms.ConfigText()
                + " expected=" + want);
        }

        // 用真实配置跑 Tick：段边界 = 明确算术值，不反算 ArmAt（ArmAt 已在别处逐点测）。
        private static void TickTests()
        {
            int count = PerfArms.Count;
            float seconds = PerfArms.Seconds;
            PerfArms.Tick(0f);
            Check(PerfArms.Ready, "tick-ready");
            Check(PerfArms.Current == 0, "tick-now0");
            Check(PerfArms.Ticks == 1, "tick-count-1");

            PerfArms.Tick(seconds - 0.001f);
            Check(PerfArms.Current == 0, "tick-before-boundary");
            PerfArms.Tick(seconds);
            int boundaryArm = count > 1 ? 1 : 0;
            Check(PerfArms.Current == boundaryArm, "tick-boundary-arm");
            PerfArms.Tick(seconds * count);
            Check(PerfArms.Current == 0, "tick-wrap");
            PerfArms.Tick(seconds * count + seconds * 0.5f);
            Check(PerfArms.Current == 0, "tick-wrap-half");
            PerfArms.Tick(float.NaN);
            Check(PerfArms.Current == 0, "tick-nan");
            PerfArms.Tick(-1f);
            Check(PerfArms.Current == 0, "tick-negative");
            Check(PerfArms.Ticks == 7, "tick-count-7");
            Check(PerfArms.Ready, "tick-ready-stays-true");
        }

        // 用真实配置逐 arm 验证 Candidate/ActiveArm；期望值由 Count/Item/arm 手算，不调用被测实现。
        private static void GateIntegrationTests()
        {
            int count = PerfArms.Count;
            float seconds = PerfArms.Seconds;
            string item = PerfArms.Item;
            int armA = 1;
            int armB = 1;
            for (int arm = 0; arm < count; arm++)
            {
                PerfArms.Tick(arm * seconds + seconds * 0.5f);
                Check(PerfArms.Current == arm, "gate-current-arm" + arm.ToString(CultureInfo.InvariantCulture));
                bool wantA = count > 1 && item == "A" && arm == armA;
                bool wantB = count > 1 && item == "B" && arm == armB;
                bool wantC = count > 1 && item == "C" && arm == armA;
                bool wantD = count > 1 && item == "D" && arm == armA;
                bool wantE = count > 1 && item == "E" && arm == armA;
                Check(PerfArms.Candidate("A") == wantA, "gate-A-arm" + arm.ToString(CultureInfo.InvariantCulture));
                Check(PerfArms.Candidate("B") == wantB, "gate-B-arm" + arm.ToString(CultureInfo.InvariantCulture));
                Check(PerfArms.Candidate("C") == wantC, "gate-C-arm" + arm.ToString(CultureInfo.InvariantCulture));
                Check(PerfArms.Candidate("D") == wantD, "gate-D-arm" + arm.ToString(CultureInfo.InvariantCulture));
                Check(PerfArms.Candidate("E") == wantE, "gate-E-arm" + arm.ToString(CultureInfo.InvariantCulture));
                Check(PerfArms.ActiveArm(0) == (count > 1 && arm == 0),
                    "gate-active0-arm" + arm.ToString(CultureInfo.InvariantCulture));
                Check(PerfArms.ActiveArm(arm) == (count > 1),
                    "gate-active-current-arm" + arm.ToString(CultureInfo.InvariantCulture));
                Check(!PerfArms.ActiveArm(count), "gate-active-out-of-count-arm" + arm.ToString(CultureInfo.InvariantCulture));
            }
        }

        // 默认/非法 env（Count==1）：即使有人把 Current 写成别的值，候选门控也必须恒 false；
        // Tick 也永远写回 0（行为与未引入 PerfArms 时等价）。
        private static void CountOneIsInertTests()
        {
            if (PerfArms.Count != 1) return;
            for (int fake = 0; fake < 4; fake++)
            {
                PerfArms.Current = fake;
                Check(!PerfArms.Candidate("A"), "count1-candidateA-current" + fake.ToString(CultureInfo.InvariantCulture));
                Check(!PerfArms.Candidate("B"), "count1-candidateB-current" + fake.ToString(CultureInfo.InvariantCulture));
                Check(!PerfArms.Candidate("C"), "count1-candidateC-current" + fake.ToString(CultureInfo.InvariantCulture));
                Check(!PerfArms.Candidate("D"), "count1-candidateD-current" + fake.ToString(CultureInfo.InvariantCulture));
                Check(!PerfArms.Candidate("E"), "count1-candidateE-current" + fake.ToString(CultureInfo.InvariantCulture));
                Check(!PerfArms.ActiveArm(fake), "count1-activeArm-current" + fake.ToString(CultureInfo.InvariantCulture));
            }
            float[] nows = new float[] { 0f, 14f, 28f, 140f };
            for (int i = 0; i < nows.Length; i++)
            {
                PerfArms.Tick(nows[i]);
                Check(PerfArms.Current == 0, "count1-tick-zero-" + i.ToString(CultureInfo.InvariantCulture));
            }
            PerfArms.Tick(0f);
        }
    }
}