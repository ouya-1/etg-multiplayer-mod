// tests/RealPlayCoroAllocSweep.cs  (#272 T2coro, tests-only; ETGM_PROBE_CORO_ALLOC=1, default OFF)
// 协程 MoveNext 的 depth0 GC 净增桶 + 在飞表。目标：AdditionalBraveLight 的 Start()/HandleBulletBankFade/FadeLight
// 等无 Update/LateUpdate 的组件协程；以及 T2sweep 枚举到的组件声明的 IEnumerator 状态机（白名单来自枚举，不猜）。
// 关闭时：不登记、不 patch、不建桶、不打日志。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;

public sealed class RealPlayCoroAllocSweep
{
    internal static bool On;
    private const int MaxMoveNext = 60, MaxBuckets = 80;
    private static readonly List<string> names = new List<string>(MaxBuckets);
    private static readonly List<long> bytes = new List<long>(MaxBuckets);
    private static readonly List<long> calls = new List<long>(MaxBuckets);
    private static readonly Dictionary<MethodBase, int> index = new Dictionary<MethodBase, int>();
    private static readonly HashSet<Type> patched = new HashSet<Type>();
    private static Harmony harmony;
    private static int depth;
    private static long mark;
    private static long outerCalls;
    private static float reportAt = -100f;
    private static int framesWindow;
    internal static int Installed, Failed, Truncated, Registered;

    internal static void Install()
    {
        On = Environment.GetEnvironmentVariable("ETGM_PROBE_CORO_ALLOC") == "1";
        if (!On) return;
        harmony = new Harmony("com.local.etg.realplay.coroalloc");
        RealPlayProbe.LogPublic("PROBE-CORO-ALLOC-INSTALL moveNext=0 failed=0 registered=0 truncated=0 enumerator=pending");
    }

    // 由 T2sweep 的每波枚举调用：只装"声明类型属于枚举集合"的状态机（含 AdditionalBraveLight 的嵌套状态机）
    internal static void PatchOwner(Type owner)
    {
        if (!On || owner == null) return;
        Type[] nested;
        try { nested = owner.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic); }
        catch (Exception) { Failed++; return; }
        for (int i = 0; i < nested.Length; i++)
        {
            Type t = nested[i];
            if (t == null || !typeof(IEnumerator).IsAssignableFrom(t) || patched.Contains(t)) continue;
            Patch(t);
        }
        // 组件自身声明的方法里返回 IEnumerator 的，其状态机类型通常是嵌套类型，已被上面覆盖；
        // 另外登记组件类型本身，供在飞表 Track() 命名的匹配。
    }

    // 在飞表：probe 自己启动的协程（本夹具的协程边界）也登记，保证"安装后新起的协程"被覆盖
    internal static IEnumerator Track(IEnumerator inner)
    {
        if (!On || inner == null) return inner;
        Type t = inner.GetType();
        if (!patched.Contains(t)) { Registered++; Patch(t); }
        return inner;
    }

    private static void Patch(Type stateMachine)
    {
        if (!On) return;
        if (Installed >= MaxMoveNext) { Truncated++; return; }
        MethodInfo m = null;
        try { m = stateMachine.GetMethod("MoveNext", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null); }
        catch (Exception) { Failed++; return; }
        if (m == null || index.ContainsKey(m)) { Failed++; return; }
        try
        {
            harmony.Patch(m,
                prefix: new HarmonyMethod(typeof(RealPlayCoroAllocSweep).GetMethod("Prefix", BindingFlags.Static | BindingFlags.NonPublic)),
                postfix: new HarmonyMethod(typeof(RealPlayCoroAllocSweep).GetMethod("Postfix", BindingFlags.Static | BindingFlags.NonPublic)));
            int slot = names.Count;
            names.Add((stateMachine.DeclaringType != null ? stateMachine.DeclaringType.Name : "?") + "." + stateMachine.Name + ".MoveNext");
            bytes.Add(0L); calls.Add(0L); index[m] = slot; patched.Add(stateMachine); Installed++;
        }
        catch (Exception) { Failed++; }
    }

    private static void Prefix()
    {
        if (!On) return;
        if (depth == 0) mark = GC.GetTotalMemory(false);
        depth++; outerCalls++;
    }

    private static void Postfix(MethodBase __originalMethod)
    {
        if (!On) return;
        depth--;
        if (depth != 0) return;
        int slot;
        if (!index.TryGetValue(__originalMethod, out slot) || slot < 0 || slot >= names.Count) return;
        long delta = GC.GetTotalMemory(false) - mark;
        if (delta > 0L) bytes[slot] += delta;
        calls[slot]++;
    }

    internal static void Tick()
    {
        if (!On) return;
        framesWindow++;
        if (framesWindow == 1 && Installed == 0)
            RealPlayProbe.LogPublic("PROBE-CORO-ALLOC-SCAN enumerator=" + (Registered > 0 ? "registered-only" : "empty")
                + " moveNext=" + Installed + " registered=" + Registered);
        if (Time.unscaledTime - reportAt < 2f) return;
        double f = framesWindow > 0 ? framesWindow : 1;
        long total = 0L;
        for (int i = 0; i < bytes.Count; i++) total += bytes[i];
        StringBuilder sb = new StringBuilder(400);
        sb.Append("PROBE-CORO-ALLOC role=").Append(RealPlayProbe.RolePublic)
          .Append(" win=").Append((Time.unscaledTime - reportAt).ToString("0.0", CultureInfo.InvariantCulture)).Append("s")
          .Append(" moveNext=").Append(Installed)
          .Append(" registered=").Append(Registered)
          .Append(" outerCalls/f=").Append((outerCalls / f).ToString("0.0", CultureInfo.InvariantCulture))
          .Append(" totalMB/f=").Append((total / 1048576.0 / f).ToString("0.000", CultureInfo.InvariantCulture))
          .Append(" top=");
        int shown = 0;
        bool[] used = new bool[bytes.Count];
        for (int n = 0; n < 5; n++)
        {
            int best = -1;
            for (int i = 0; i < bytes.Count; i++)
            {
                if (used[i] || calls[i] == 0L) continue;
                if (best < 0 || bytes[i] > bytes[best]) best = i;
            }
            if (best < 0) break;
            used[best] = true;
            if (shown++ > 0) sb.Append(',');
            sb.Append(names[best]).Append(':').Append((bytes[best] / 1048576.0).ToString("0.000", CultureInfo.InvariantCulture)).Append("MB");
        }
        if (shown == 0) sb.Append("none");
        RealPlayProbe.LogPublic(sb.ToString());
        reportAt = Time.unscaledTime; framesWindow = 0; outerCalls = 0;
        for (int i = 0; i < bytes.Count; i++) { bytes[i] = 0L; calls[i] = 0L; }
    }

    internal static string Receipt()
    {
        string verdict = Installed > 0 ? "ok" : (Registered > 0 ? "registered-only" : "empty");
        return "PROBE-CORO-ALLOC-RECEIPT moveNext=" + Installed + " registered=" + Registered
            + " failed=" + Failed + " truncated=" + Truncated + " enumerator=" + verdict;
    }
}
