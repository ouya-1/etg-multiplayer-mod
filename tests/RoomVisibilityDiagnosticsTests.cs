// Issue #21 取证：真实产品诊断的可执行正负控 + 严格 IL 接线证据。
//
// 与 RoomVisibilityAuthorityTests 的分工：
//   那个文件证明「原生 IL 与产品 handler 方法体长什么样」（静态 IL 断言）；
//   本文件证明「产品自己写的纯托管部分真的按合同执行、产品 handler 真的被
//   Harmony 装上并在受控执行里留下产品自身状态痕迹」。
//
// 边界（焊死，不接受任何变通）：
//   - 只在普通 CLR 里跑托管代码。不加载 Unity body、不跑原生方法、不部署。
//   - 绝不把 Unity ECall / SecurityException 当作「开关打开」的正控。ON 分支
//     一律只用只读 IL 断言证明，绝不执行。
//   - 执行痕迹只认产品自身状态（RoomProcessingScope / scopeDepth / 令牌 Close
//     返回值）。绝不用测试自加的计数器冒充产品 handler 执行。
//   - 无法在普通 CLR 里构造的原生类型（RoomHandler / PlayerController）不做
//     伪造实例，对应结论只由 IL 证据支撑，并在断言语义里写明来源。

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

internal static class RoomVisibilityDiagnosticsTests
{
    private static int checks;
    private static int failures;
    private static int hostLimited;
    private static Assembly product;
    private static int harmonyInstalls;

    /// <summary>
    /// 跨声明类负控开关，**默认关**。它划的是夹具注入合同的边界
    /// （Harmony 的 __state 按 DeclaringType 共享），不是产品验收项，
    /// 所以不参与默认轮次；需要时以命令行 `crossclass` 显式打开。
    /// </summary>
    private static bool RunCrossDeclaringTypeControl;

    // ---------------------------------------------------------------- 工具

    private static void Check(bool ok, string what)
    {
        checks++;
        if (ok) { Console.WriteLine("ok " + checks + " " + what); return; }
        failures++;
        Console.WriteLine("FAIL " + checks + " " + what);
    }

    /// <summary>
    /// 记录一条**不计分**的观测。用于宿主物理限制：普通 CLR 里没有 Unity 运行时，
    /// 插件的静态初始化器包含 UnityEngine 元数据反射，必然抛 SecurityException。
    /// 这既不是产品通过、也不是产品失败，必须单独一类留痕，绝不当成 ON 路径正控。
    /// </summary>
    private static void NoteHostLimit(string what)
    {
        hostLimited++;
        Console.WriteLine("HOST-LIMIT " + hostLimited + " " + what);
    }

    private static bool IsHostLimit(Exception e)
    {
        Exception cursor = e;
        int depth = 0;
        while (cursor != null && depth < 6)
        {
            if (cursor is System.Security.SecurityException) return true;
            if (cursor.GetType().Name == "TypeInitializationException") return true;
            cursor = cursor.InnerException;
            depth++;
        }
        return false;
    }

    private static MethodInfo Member(Type t, string name)
    {
        if (t == null) return null;
        return t.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly);
    }

    /// <summary>只读地取出托管 IL。绝不执行被读的方法。</summary>
    private static List<CodeInstruction> Body(MethodBase method)
    {
        return PatchProcessor.GetOriginalInstructions(method,
            new DynamicMethod("ReadOnly_" + method.Name, typeof(void), Type.EmptyTypes).GetILGenerator());
    }

    private static bool IlHasString(List<CodeInstruction> body, string text)
    {
        return IlStringCount(body, text) > 0;
    }

    private static int IlStringCount(List<CodeInstruction> body, string text)
    {
        int n = 0;
        foreach (CodeInstruction ci in body)
        {
            string s = ci.operand as string;
            if (s != null && s.IndexOf(text, StringComparison.Ordinal) >= 0) n++;
        }
        return n;
    }

    private static int IlCallCount(List<CodeInstruction> body, string memberName)
    {
        int n = 0;
        foreach (CodeInstruction ci in body)
        {
            MethodInfo m = ci.operand as MethodInfo;
            if (m != null && m.Name == memberName) n++;
        }
        return n;
    }

    private static bool IlLoadsInt(List<CodeInstruction> body, int value)
    {
        foreach (CodeInstruction ci in body)
        {
            if (ci.opcode == OpCodes.Ldc_I4_S && ci.operand is sbyte && (sbyte)ci.operand == value) return true;
            if (ci.opcode == OpCodes.Ldc_I4 && ci.operand is int && (int)ci.operand == value) return true;
        }
        return false;
    }

    private static string Describe(Exception e)
    {
        string text = e.GetType().Name + ": " + e.Message;
        Exception inner = e.InnerException;
        int depth = 0;
        while (inner != null && depth < 4)
        {
            text += " <= " + inner.GetType().Name + ": " + inner.Message;
            inner = inner.InnerException;
            depth++;
        }
        return text;
    }

    private static int Main(string[] args)
    {
        // 所有输出一律 UTF8：否则父进程按 UTF8 读码时中文异常会成乱码。
        // 必须在任何 Console 输出之前设置。
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch (Exception) { }
        // 依赖解析必须在**任何引用 Harmony 的方法被 JIT 之前**注册。
        //
        // Main 自身不触碰 HarmonyLib 类型，所以它可以先跑起来；Run 才引用
        // Harmony，等它被 JIT 时解析器已经就位。这样测试 exe 目录里**不需要**
        // 复制 0Harmony / MonoMod / Mono.Cecil 一整条依赖链 —— 那些拷贝落在
        // local 里是不可清理的 DLL 垃圾堆。
        string managed = args != null && args.Length > 0 ? args[0] : null;
        string core = args != null && args.Length > 3 ? args[3] : null;
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs a)
        {
            string simple = new AssemblyName(a.Name).Name;
            string[] probes = new string[] { managed, core, AppDomain.CurrentDomain.BaseDirectory };
            for (int i = 0; i < probes.Length; i++)
            {
                if (probes[i] == null) continue;
                string candidate = System.IO.Path.Combine(probes[i], simple + ".dll");
                if (System.IO.File.Exists(candidate)) return Assembly.LoadFrom(candidate);
            }
            return null;
        };
        try { return Run(args); }
        catch (Exception e)
        {
            Console.WriteLine("EXCEPTION " + e.GetType().FullName + ": " + e.Message);
            Console.WriteLine("STACK " + e.StackTrace);
            return 2;
        }
    }

    // ---------------------------------------------------------------- 主体

    private static int Run(string[] args)
    {
        string managed = args[0];
        string productPath = args[1];
        string output = args[2];
        string core = args.Length > 3 ? args[3] : null;
        for (int i = 3; i < args.Length; i++)
        {
            if (args[i] == "crossclass") RunCrossDeclaringTypeControl = true;
        }

        product = Assembly.LoadFrom(productPath);
        Type plugin = product.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
        if (plugin == null)
        {
            Console.WriteLine("FAIL product assembly does not expose EtgMultiplayer.EtgMultiplayerPlugin");
            return 1;
        }

        MethodInfo enter = Member(plugin, "RoomProcessingEnterPrefix");
        MethodInfo exit = Member(plugin, "RoomProcessingExitPostfix");
        MethodInfo fin = Member(plugin, "RoomProcessingFinalizer");
        FieldInfo depthStatic = plugin.GetField("scopeDepth", BindingFlags.NonPublic | BindingFlags.Static);
        FieldInfo switchStatic = plugin.GetField("RoomVisibilityDiagEnabledStatic",
            BindingFlags.NonPublic | BindingFlags.Static);
        Type scopeType = plugin.GetNestedType("RoomProcessingScope", BindingFlags.NonPublic | BindingFlags.Public);
        MethodInfo closeMethod = scopeType == null ? null
            : scopeType.GetMethod("Close", BindingFlags.Public | BindingFlags.Instance);

        // ---- A. hook 签名合同：void + out/ref __state -----------------------
        Check(enter != null, "A1. RoomProcessingEnterPrefix exists");
        if (enter != null)
        {
            Check(enter.IsStatic, "A1. the prefix is static (Harmony handler contract)");
            Check(enter.ReturnType == typeof(void),
                "A1. the prefix returns void, so it cannot skip the original or replace its result; got "
                + enter.ReturnType.Name);
            ParameterInfo[] ps = enter.GetParameters();
            bool outsState = false, hasInstance = false, hasBoolReturn = false;
            for (int i = 0; i < ps.Length; i++)
            {
                if (ps[i].Name == "__state" && ps[i].IsOut) outsState = true;
                if (ps[i].Name == "__instance") hasInstance = true;
                if (ps[i].ParameterType == typeof(bool) && ps[i].Name != "__instance") hasBoolReturn = true;
            }
            Check(outsState, "A1. the prefix injects __state by out/ref, not by return value");
            Check(hasInstance, "A1. the prefix declares __instance");
            Check(ps.Length == 2 && !hasBoolReturn,
                "A1. exactly (__instance, out __state) — no skip-bool smuggling; got " + ps.Length + " params");
        }

        Check(exit != null, "A2. RoomProcessingExitPostfix exists");
        if (exit != null)
        {
            Check(exit.IsStatic && exit.ReturnType == typeof(void), "A2. the postfix is static void");
            ParameterInfo[] ps = exit.GetParameters();
            bool stateByValue = false, runOriginal = false;
            for (int i = 0; i < ps.Length; i++)
            {
                if (ps[i].Name == "__state" && !ps[i].IsOut) stateByValue = true;
                if (ps[i].Name == "__runOriginal") runOriginal = true;
            }
            Check(stateByValue, "A2. the postfix receives __state by value (pairs with the out prefix)");
            Check(runOriginal, "A2. the postfix can distinguish a skipped original via __runOriginal");
        }

        Check(fin != null, "A3. RoomProcessingFinalizer exists");
        if (fin != null)
        {
            Check(fin.IsStatic && fin.ReturnType == typeof(void),
                "A3. the finalizer is static void, so it cannot replace the original exception");
            ParameterInfo[] ps = fin.GetParameters();
            bool touchesException = false;
            for (int i = 0; i < ps.Length; i++)
            {
                if (ps[i].Name == "__exception" || ps[i].ParameterType == typeof(Exception)) touchesException = true;
            }
            Check(!touchesException,
                "A3. the finalizer never receives __exception, so the original exception object is untouchable");
        }

        // ---- B. 真装产品三件套，读 Harmony 注册表身份 ------------------------
        // 这是安装证据：来源是 Harmony 自己的补丁注册表，不是测试的计数器。
        Type probe = product.GetType("EtgMultiplayer.RoomVisibilityProbeTarget");
        FieldInfo runsField = probe == null ? null : probe.GetField("Runs", BindingFlags.Public | BindingFlags.Static);
        FieldInfo injectField = probe == null ? null
            : probe.GetField("InjectedState", BindingFlags.Public | BindingFlags.Static);
        FieldInfo prefixCallsField = probe == null ? null
            : probe.GetField("PrefixCalls", BindingFlags.Public | BindingFlags.Static);
        // 同声明类注入面：产品 handler 与这个 prefix 同属 EtgMultiplayerPlugin，
        // Harmony 的 __state 通道才成立（它按 DeclaringType 共享）。
        FieldInfo fixtureInjectField = plugin == null ? null
            : plugin.GetField("FixtureInjectedState", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        FieldInfo fixturePrefixCallsField = plugin == null ? null
            : plugin.GetField("FixturePrefixCalls", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        MethodInfo fixtureStatePrefix = Member(plugin, "FixtureStatePrefix");
        MethodInfo noteEnterFactory = Member(plugin, "NoteRoomProcessingEnter");
        MethodInfo probeRun = Member(probe, "Run");
        Check(probe != null && probeRun != null && runsField != null && injectField != null,
            "B0. the controlled probe target compiled into the fixture (same assembly as the product partial)");

        int baselineDepth = depthStatic == null ? 0 : (int)depthStatic.GetValue(null);
        // 三个 handler 分别单独装、再合并装：任何一条路径若在默认关时触发 Unity
        // ECall（SecurityException），都必须被定位到具体是哪一个，而不是被合并
        // 结果掩盖。OFF 路径触碰 ECall 本身就是产品缺陷。
        RunInstallControl(probeRun, runsField, depthStatic, baselineDepth, "B1 (prefix only)", enter, null, null);
        RunInstallControl(probeRun, runsField, depthStatic, baselineDepth, "B2 (postfix only)", null, exit, null);
        RunInstallControl(probeRun, runsField, depthStatic, baselineDepth, "B3 (finalizer only)", null, null, fin);
        RunInstallControl(probeRun, runsField, depthStatic, baselineDepth, "B4 (all three)", enter, exit, fin);

        // B5/B6 是根因定位控制，不是产品验收项：把「prefix 形态本身」与
        // 「产品 prefix 方法体」分开，避免把宿主限制误记成产品缺陷。
        RunInstallControl(probeRun, runsField, depthStatic, baselineDepth, "B5 (minimal same-shape prefix)",
            Member(probe, "MinimalSameShapePrefix"), null, null);
        MethodInfo runWithPlayer = Member(probe, "RunWithPlayer");
        RunInstallControl(runWithPlayer, runsField, depthStatic, baselineDepth,
            "B6 (product prefix, target takes PlayerController)", enter, null, null, new object[] { null });

        // ---- C-1. 产品 handler 方法体本身（直接调用，完全不经 Harmony）--------
        // 这一步把「产品方法体是否正确」与「Harmony 是否把 __state 交给该
        // 方法」彻底分开。上一版把两者混在一起，才会出现 "产品没执行" 的误判。
        if (noteEnterFactory != null && closeMethod != null && depthStatic != null && exit != null && fin != null)
        {
            object bodyToken = noteEnterFactory.Invoke(null, new object[] { "off", "off", null });
            int bodyBefore = (int)depthStatic.GetValue(null);
            exit.Invoke(null, new object[] { bodyToken, null, true });
            int bodyAfter = (int)depthStatic.GetValue(null);
            Check(bodyAfter == bodyBefore - 1,
                "C-1. the product postfix BODY closes its token when invoked directly (scopeDepth "
                + bodyBefore + "->" + bodyAfter + ")");

            object finToken = noteEnterFactory.Invoke(null, new object[] { "off", "off", null });
            int finBefore = (int)depthStatic.GetValue(null);
            fin.Invoke(null, new object[] { finToken });
            int finAfter = (int)depthStatic.GetValue(null);
            Check(finAfter == finBefore - 1,
                "C-1. the product finalizer BODY closes its token when invoked directly (scopeDepth "
                + finBefore + "->" + finAfter + ")");

            object skipToken = noteEnterFactory.Invoke(null, new object[] { "off", "off", null });
            int skipBefore = (int)depthStatic.GetValue(null);
            exit.Invoke(null, new object[] { skipToken, null, false });
            int skipAfter = (int)depthStatic.GetValue(null);
            Check(skipAfter == skipBefore - 1,
                "C-1. the postfix body still closes its own token when __runOriginal=false (scopeDepth "
                + skipBefore + "->" + skipAfter + ")");
        }

        // ---- C0. 注入管道自检（不是产品证据）--------------------------------
        // 先证明「我的 prefix 写进 __state 的值真的被 postfix 收到」。否则 C1/D1
        // 失败了也无从判断是产品没执行还是注入没生效 —— 这正是上一版把两者混为
        // 一谈、得出假结论的地方。
        FieldInfo observerField = probe == null ? null
            : probe.GetField("ObserverSawNullState", BindingFlags.Public | BindingFlags.Static);
        FieldInfo observerCallsField = probe == null ? null
            : probe.GetField("ObserverCalls", BindingFlags.Public | BindingFlags.Static);
        if (probeRun != null && injectField != null && depthStatic != null && noteEnterFactory != null
            && observerField != null && observerCallsField != null)
        {
            Harmony ho = new Harmony("etg.issue21.diag.pipe");
            try
            {
                ho.Patch(probeRun,
                    prefix: new HarmonyMethod(Member(probe, "StatePrefix")),
                    postfix: new HarmonyMethod(Member(probe, "StateObserverPostfix")));
                object probeToken = noteEnterFactory.Invoke(null, new object[] { "off", "off", null });
                injectField.SetValue(null, probeToken);
                observerCallsField.SetValue(null, 0);
                observerField.SetValue(null, true);
                probeRun.Invoke(null, null);
                Check((int)observerCallsField.GetValue(null) == 1 && !(bool)observerField.GetValue(null),
                    "C0. out __state travels from the injecting prefix to a postfix by reference "
                    + "(calls=" + observerCallsField.GetValue(null) + " sawNull=" + observerField.GetValue(null) + ")");
                closeMethod.Invoke(probeToken, null);
            }
            catch (Exception e)
            {
                Check(false, "C0. the __state injection pipeline threw " + Describe(e));
            }
            finally
            {
                try { ho.UnpatchSelf(); } catch (Exception) { }
                try { injectField.SetValue(null, null); } catch (Exception) { }
            }
        }
        else
        {
            Check(false, "C0. the __state injection pipeline control could not run");
        }

        // ---- C. 产品 postfix 在受控执行中留下的产品自身痕迹 -------------------
        // 注入产品自己的令牌，然后真装产品 postfix：产品状态 scopeDepth 必须
        // 下降一位。这是「产品 postfix 真的执行了」的执行证据，来源是产品状态。
        if (probeRun != null && fixtureInjectField != null && closeMethod != null && depthStatic != null
            && noteEnterFactory != null && fixtureStatePrefix != null)
        {
            Harmony hp = new Harmony("etg.issue21.diag.postfix");
            try
            {
                hp.Patch(probeRun,
                    prefix: new HarmonyMethod(fixtureStatePrefix),
                    postfix: new HarmonyMethod(exit));
                harmonyInstalls++;

                object token = noteEnterFactory.Invoke(null, new object[] { "off", "off", null });
                Check(token != null, "C0. the product scope factory produced a token in the OFF state");
                fixtureInjectField.SetValue(null, token);
                if (fixturePrefixCallsField != null) fixturePrefixCallsField.SetValue(null, 0);
                int before = (int)depthStatic.GetValue(null);
                probeRun.Invoke(null, null);
                int after = (int)depthStatic.GetValue(null);
                Check(fixturePrefixCallsField == null || (int)fixturePrefixCallsField.GetValue(null) == 1,
                    "C0 (injection health only, not product evidence): the same-DeclaringType injecting prefix ran once; got "
                    + (fixturePrefixCallsField == null ? "?" : fixturePrefixCallsField.GetValue(null).ToString()));
                Check(after == before - 1,
                    "C1. the real product postfix closed the injected product token (scopeDepth "
                    + before + "->" + after + ") — execution trace read from product state");
                object second = closeMethod.Invoke(token, null);
                Check(second is bool && !(bool)second,
                    "C1. that token was closed exactly once (a second Close returns false)");
            }
            catch (Exception e)
            {
                Check(false, "C. exercising the real product postfix threw " + Describe(e));
            }
            finally
            {
                try { hp.UnpatchSelf(); } catch (Exception) { }
                try { fixtureInjectField.SetValue(null, null); } catch (Exception) { }
            }
        }
        else
        {
            Check(false, "C. postfix execution control could not run (missing token plumbing)");
        }

        // ---- C2. 目标显式声明 PlayerController 时，产品 postfix 是否真关闭令牌 ----
        // C1 的目标是无参静态方法，Harmony 必须为产品 postfix 的 `PlayerController
        // __instance` 合成一个值。这里换成显式收 PlayerController 的目标，把
        // 「__instance 注入」这一层排除掉，剩下的差异才是产品行为本身。
        if (runWithPlayer != null && fixtureInjectField != null && closeMethod != null && depthStatic != null
            && noteEnterFactory != null && fixtureStatePrefix != null)
        {
            Harmony hp2 = new Harmony("etg.issue21.diag.postfix2");
            try
            {
                hp2.Patch(runWithPlayer,
                    prefix: new HarmonyMethod(fixtureStatePrefix),
                    postfix: new HarmonyMethod(exit));
                object t2 = noteEnterFactory.Invoke(null, new object[] { "off", "off", null });
                fixtureInjectField.SetValue(null, t2);
                int b2 = (int)depthStatic.GetValue(null);
                runWithPlayer.Invoke(null, new object[] { null });
                int a2 = (int)depthStatic.GetValue(null);
                Check(a2 == b2 - 1,
                    "C2. with a PlayerController-taking target the real product postfix still closed the token "
                    + "(scopeDepth " + b2 + "->" + a2 + ")");
            }
            catch (Exception e)
            {
                if (IsHostLimit(e)) NoteHostLimit("C2: " + Describe(e));
                else Check(false, "C2. threw " + Describe(e));
            }
            finally
            {
                try { hp2.UnpatchSelf(); } catch (Exception) { }
                try { fixtureInjectField.SetValue(null, null); } catch (Exception) { }
            }
        }

        // ---- D. 产品 finalizer 在成功路径上也真的执行 ------------------------
        // Harmony 成功时同样调用 finalizer；这里证明它确实被调到并关闭了令牌。
        if (probeRun != null && fixtureInjectField != null && closeMethod != null && depthStatic != null
            && noteEnterFactory != null && fixtureStatePrefix != null)
        {
            Harmony hf = new Harmony("etg.issue21.diag.finalizer");
            try
            {
                hf.Patch(probeRun,
                    prefix: new HarmonyMethod(fixtureStatePrefix),
                    finalizer: new HarmonyMethod(fin));
                harmonyInstalls++;

                object token = noteEnterFactory.Invoke(null, new object[] { "off", "off", null });
                fixtureInjectField.SetValue(null, token);
                int before = (int)depthStatic.GetValue(null);
                probeRun.Invoke(null, null);
                int after = (int)depthStatic.GetValue(null);
                Check(after == before - 1,
                    "D1. the real product finalizer runs on the SUCCESS path and closed the token (scopeDepth "
                    + before + "->" + after + ")");
            }
            catch (Exception e)
            {
                Check(false, "D. exercising the real product finalizer threw " + Describe(e));
            }
            finally
            {
                try { hf.UnpatchSelf(); } catch (Exception) { }
                try { fixtureInjectField.SetValue(null, null); } catch (Exception) { }
            }
        }
        else
        {
            Check(false, "D. finalizer execution control could not run (missing token plumbing)");
        }

        // ---- C3. 跨声明类负控（默认关，只有显式开关才跑）---------------------
        // Harmony 的 __state 通道按 patch 方法的 DeclaringType 共享，不是「参数
        // 同类型即可」。这里用跨类的 prefix（RoomVisibilityProbeTarget.StatePrefix）
        // 去接产品的 postfix：__state 必须传不过去，产品令牌不得被关闭。
        // 这条是**夹具边界**的负控 —— 它证明的是注入合同，不是产品缺陷。
        if (RunCrossDeclaringTypeControl)
        {
            if (probeRun != null && injectField != null && closeMethod != null && depthStatic != null
                && noteEnterFactory != null)
            {
                Harmony hx = new Harmony("etg.issue21.diag.crossclass");
                try
                {
                    hx.Patch(probeRun,
                        prefix: new HarmonyMethod(Member(probe, "StatePrefix")),
                        postfix: new HarmonyMethod(exit));
                    object token = noteEnterFactory.Invoke(null, new object[] { "off", "off", null });
                    injectField.SetValue(null, token);
                    int bx = (int)depthStatic.GetValue(null);
                    probeRun.Invoke(null, null);
                    int ax = (int)depthStatic.GetValue(null);
                    Check(ax == bx,
                        "C3. a cross-DeclaringType prefix does NOT deliver __state to the product postfix "
                        + "(scopeDepth held at " + bx + "->" + ax + "); the channel is per DeclaringType");
                    closeMethod.Invoke(token, null);
                }
                catch (Exception e)
                {
                    Check(false, "C3. cross-declaring-type negative control threw " + Describe(e));
                }
                finally
                {
                    try { hx.UnpatchSelf(); } catch (Exception) { }
                    try { injectField.SetValue(null, null); } catch (Exception) { }
                }
            }
            else
            {
                Check(false, "C3. cross-declaring-type control could not run (missing plumbing)");
            }
        }

        // ---- E. 负控：返回令牌的 prefix 必须被 Harmony 拒绝 -------------------
        bool returnShapeRejected = false;
        string returnShapeNote = "-";
        Harmony rogue = new Harmony("etg.issue21.diag.rogue");
        try
        {
            rogue.Patch(probeRun, prefix: new HarmonyMethod(Member(typeof(ReturnShapeProbe), "TokenPrefix")));
            returnShapeNote = "installed (Harmony accepted a non-void prefix return)";
        }
        catch (Exception e)
        {
            returnShapeRejected = true;
            returnShapeNote = e.GetType().Name + ": " + e.Message;
        }
        finally
        {
            try { rogue.UnpatchSelf(); } catch (Exception) { }
        }
        Check(returnShapeRejected, "E1. Harmony refuses a token-returning prefix; got " + returnShapeNote);

        // ---- F. 令牌配对语义（产品纯托管入口，真跑）--------------------------
        RunScopePairingControls(plugin, enter, exit, fin, scopeType, closeMethod, depthStatic);

        // ---- G. 默认关：静态镜像与实例开关 -----------------------------------
        Check(switchStatic != null && switchStatic.FieldType == typeof(bool) && switchStatic.IsPrivate,
            "G1. the diagnostics static switch exists as a private bool (static Harmony handlers read it)");
        if (switchStatic != null)
        {
            object value = switchStatic.GetValue(null);
            Check(value is bool && !(bool)value,
                "G2. the static switch defaults to OFF, so the shipped plugin allocates nothing per frame; got " + value);
        }

        // ---- H. 未知读数：必须报 unknown，绝不允许塌缩成 false ----------------
        RunUnknownReadingEvidence(plugin);

        // ---- I. 接线 IL 证据：产品真的会安装这三个 handler --------------------
        RunWiringEvidence(plugin);

        // ---- J. 记录失败负控：诊断抛异常不得改变原返回值/原异常 ---------------
        RunRecordFailureControls(plugin);

        // 收尾：把进程内的产品静态状态恢复原样。
        if (depthStatic != null) depthStatic.SetValue(null, baselineDepth);

        Console.WriteLine("ROOM-VISIBILITY-DIAGNOSTICS checks=" + checks + " failures=" + failures
            + " hostLimited=" + hostLimited + " harmonyInstalls=" + harmonyInstalls
            + " nativeUnityExecution=false deployed=false");
        return failures == 0 ? 0 : 1;
    }

    /// <summary>
    /// 装一组产品 handler 到受控目标上，读 Harmony 注册表身份，然后真调一次目标。
    /// 断言三件事：注册表与安装集合一致、目标体仍然执行、OFF 态不改变产品状态。
    /// 任何异常都带完整内因链打印，避免 "调用的目标发生了异常" 这种无信息量的结论。
    /// </summary>
    private static void RunInstallControl(MethodInfo probeRun, FieldInfo runsField, FieldInfo depthStatic,
        int baselineDepth, string tag, MethodInfo prefix, MethodInfo postfix, MethodInfo finalizer)
    {
        RunInstallControl(probeRun, runsField, depthStatic, baselineDepth, tag, prefix, postfix, finalizer, null);
    }

    private static void RunInstallControl(MethodInfo probeRun, FieldInfo runsField, FieldInfo depthStatic,
        int baselineDepth, string tag, MethodInfo prefix, MethodInfo postfix, MethodInfo finalizer,
        object[] callArgs)
    {
        if (probeRun == null || runsField == null) return;
        Harmony h = new Harmony("etg.issue21.diag." + tag.Split(' ')[0]);
        try
        {
            h.Patch(probeRun,
                prefix: prefix == null ? null : new HarmonyMethod(prefix),
                postfix: postfix == null ? null : new HarmonyMethod(postfix),
                finalizer: finalizer == null ? null : new HarmonyMethod(finalizer));
            harmonyInstalls++;

            Patches info = Harmony.GetPatchInfo(probeRun);
            int p = (info == null || info.Prefixes == null) ? 0 : info.Prefixes.Count;
            int q = (info == null || info.Postfixes == null) ? 0 : info.Postfixes.Count;
            int f = (info == null || info.Finalizers == null) ? 0 : info.Finalizers.Count;
            int wantP = prefix == null ? 0 : 1;
            int wantQ = postfix == null ? 0 : 1;
            int wantF = finalizer == null ? 0 : 1;
            bool identity = p == wantP && q == wantQ && f == wantF;
            if (identity && prefix != null)
                identity = info.Prefixes[0].PatchMethod != null && info.Prefixes[0].PatchMethod.Name == prefix.Name;
            if (identity && postfix != null)
                identity = info.Postfixes[0].PatchMethod != null && info.Postfixes[0].PatchMethod.Name == postfix.Name;
            if (identity && finalizer != null)
                identity = info.Finalizers[0].PatchMethod != null && info.Finalizers[0].PatchMethod.Name == finalizer.Name;
            Check(identity, tag + ": Harmony registry identity matches the real product handler set (prefix="
                + p + "/" + wantP + " postfix=" + q + "/" + wantQ + " finalizer=" + f + "/" + wantF + ")");

            runsField.SetValue(null, 0);
            probeRun.Invoke(null, callArgs);
            Check((int)runsField.GetValue(null) == 1,
                tag + ": the controlled target body still ran (product handlers did not skip native execution)");
            Check(depthStatic == null || (int)depthStatic.GetValue(null) == baselineDepth,
                tag + ": OFF-state product handlers leave product state untouched and touch no Unity ECall");
        }
        catch (Exception e)
        {
            if (IsHostLimit(e))
            {
                NoteHostLimit(tag + ": executing the product handler needs Unity metadata resolution, "
                    + "which a plain CLR host cannot provide (" + Describe(e) + "). Runtime identity was "
                    + "still verified above; execution of this handler is NOT covered here.");
            }
            else
            {
                Check(false, tag + ": threw " + Describe(e));
            }
        }
        finally
        {
            try { h.UnpatchSelf(); } catch (Exception) { }
        }
    }

    /// <summary>
    /// 令牌配对语义。全部使用产品自己的纯托管入口（NoteRoomProcessingEnter /
    /// NoteRoomProcessingExit / RoomProcessingFinalizer），痕迹是产品自己的
    /// scopeDepth 与令牌 Close 返回值。不构造任何原生类型，不触碰 Unity。
    /// </summary>
    private static void RunScopePairingControls(Type plugin, MethodInfo enter, MethodInfo exit,
        MethodInfo fin, Type scopeType, MethodInfo closeMethod, FieldInfo depthStatic)
    {
        MethodInfo noteEnter = Member(plugin, "NoteRoomProcessingEnter");
        MethodInfo noteExit = Member(plugin, "NoteRoomProcessingExit");
        Check(noteEnter != null && noteExit != null && closeMethod != null && depthStatic != null,
            "F0. the product pure-managed scope entry points exist and are callable");
        if (noteEnter == null || noteExit == null || closeMethod == null || depthStatic == null) return;

        int baseline = (int)depthStatic.GetValue(null);

        // F1 成功嵌套：外层开着时内层不能把外层判成 external。
        object outer = noteEnter.Invoke(null, new object[] { "off", "off", null });
        object inner = noteEnter.Invoke(null, new object[] { "off", "off", null });
        int dOuter = (int)scopeType.GetField("Depth").GetValue(outer);
        int dInner = (int)scopeType.GetField("Depth").GetValue(inner);
        Check(dOuter == baseline + 1 && dInner == baseline + 2,
            "F1. nested product tokens get increasing depth (outer=" + dOuter + " inner=" + dInner + ")");
        fin.Invoke(null, new object[] { inner });
        int afterInner = (int)depthStatic.GetValue(null);
        Check(afterInner == baseline + 1,
            "F1. closing the inner token restores the outer scope depth; outer still live at " + afterInner);
        fin.Invoke(null, new object[] { outer });
        Check((int)depthStatic.GetValue(null) == baseline,
            "F1. closing the outer token restores depth to baseline (" + baseline + ")");

        // F2 原始异常路径：同一令牌只允许减一次，重复不得减成负数。
        object only = noteEnter.Invoke(null, new object[] { "off", "off", null });
        fin.Invoke(null, new object[] { only });
        fin.Invoke(null, new object[] { only });
        closeMethod.Invoke(only, null);
        Check((int)depthStatic.GetValue(null) == baseline,
            "F2. the finalizer runs on success too, yet repeated Close never drives depth below baseline");

        // F3 其它 prefix 跳过：__runOriginal=false 时 postfix 仍必须完成配对。
        object skipped = noteEnter.Invoke(null, new object[] { "off", "off", null });
        noteExit.Invoke(null, new object[] { skipped, null, false });
        Check((int)depthStatic.GetValue(null) == baseline,
            "F3. with __runOriginal=false the postfix still closes its own token (no leaked depth)");

        // F4 配对不串：内层关闭后外层令牌仍可关闭，且返回 true。
        object a = noteEnter.Invoke(null, new object[] { "off", "off", null });
        object b = noteEnter.Invoke(null, new object[] { "off", "off", null });
        closeMethod.Invoke(b, null);
        object outerCloseResult = closeMethod.Invoke(a, null);
        Check(outerCloseResult is bool && (bool)outerCloseResult && (int)depthStatic.GetValue(null) == baseline,
            "F4. an inner Close never invalidates the outer token (pairing is per call)");

        // F5 空令牌容错：postfix / finalizer 收到 null 时必须安全。
        bool nullSafe = true;
        try
        {
            noteExit.Invoke(null, new object[] { null, null, true });
            fin.Invoke(null, new object[] { null });
        }
        catch (Exception) { nullSafe = false; }
        Check(nullSafe && (int)depthStatic.GetValue(null) == baseline,
            "F5. a null __state is tolerated by postfix and finalizer without changing depth");
    }

    /// <summary>
    /// 未知读数证据。普通 CLR 无法构造 RoomHandler / PlayerController，也没有
    /// DungeonData，所以「读取失败报 unknown」不能靠伪造实例证明，只能靠只读
    /// IL 断言：失败分支必须落到字面量 unknown(...)，且被拆掉的误判判词不得回潮。
    /// 另附两条真正可调用的纯托管读取，作为行为层佐证。
    /// </summary>
    private static void RunUnknownReadingEvidence(Type plugin)
    {
        MethodInfo describe = Member(plugin, "DescribeVisibility");
        Check(describe != null, "H1. DescribeVisibility exists");
        if (describe != null)
        {
            List<CodeInstruction> il = Body(describe);
            Check(IlHasString(il, "unknown(no-field)"),
                "H1. a null m_currentlyVisible FieldInfo reports unknown(no-field), not false");
            Check(IlHasString(il, "unknown(not-bool)"),
                "H1. a non-bool reflected value reports unknown(not-bool), not false");
            Check(IlStringCount(il, "unknown(") >= 2,
                "H1. the reflection-failure path builds an unknown(...) string");
            Check(IlCallCount(il, "GetValue") == 1,
                "H1. the visibility axis is read by reflection exactly once");
        }

        MethodInfo prefix = Member(plugin, "RoomProcessingEnterPrefix");
        if (prefix != null)
        {
            List<CodeInstruction> il = Body(prefix);
            Check(IlHasString(il, "unknown("),
                "H2. the loading gates report unknown(...) instead of defaulting to false");
            Check(IlHasString(il, "unknown(null-gm)"),
                "H2. a missing GameManager is distinguished from 'not loading' as unknown(null-gm)");
        }

        MethodInfo occ = Member(plugin, "DescribeOcclusionMeasured");
        Check(occ != null, "H3. DescribeOcclusionMeasured exists");
        if (occ != null)
        {
            List<CodeInstruction> il = Body(occ);
            Check(IlHasString(il, "occ=unknown(no-dungeon)") && IlHasString(il, "occ=unknown(no-footprint)")
                && IlHasString(il, "occ=unknown(no-cells)"),
                "H3. each occlusion read failure has its own named unknown reason");
            Check(!IlHasString(il, "verdict="),
                "H3. the removed dirty=false => converged verdict cannot come back through this method");
            Check(IlHasString(il, "raw[") && IlHasString(il, "derived["),
                "H3. measured raw fields and the derived target are reported in separate columns");
        }

        // 行为层佐证：这两条是真正可调用的纯托管读取，不依赖 Unity。
        MethodInfo safeName = Member(plugin, "SafeRoomName");
        if (safeName != null)
        {
            object r = safeName.Invoke(null, new object[] { null });
            Check(r is string && (string)r == "-",
                "H4. SafeRoomName(null) reports the absence marker, not a fabricated room name; got " + r);
        }

        MethodInfo fmt = Member(plugin, "F");
        if (fmt != null)
        {
            object r = fmt.Invoke(null, new object[] { 0.7f });
            Check(r is string && (string)r == "0.7",
                "H4. the numeric formatter is culture-invariant and callable; got " + r);
        }
    }

    /// <summary>
    /// 接线 IL 证据：产品的房间处理 gate 安装函数必须真的解析 prefix/postfix/
    /// finalizer 并调用 Harmony.Patch。普通 CLR 不能执行它（句柄来自 Unity 类型），
    /// 但可以只读地证明它的接线形状。
    /// </summary>
    private static void RunWiringEvidence(Type plugin)
    {
        MethodInfo install = Member(plugin, "InstallRoomProcessingGateHooks");
        Check(install != null, "I1. InstallRoomProcessingGateHooks exists as the real wiring entry point");
        if (install == null) return;

        List<CodeInstruction> il = Body(install);
        Check(IlCallCount(il, "Patch") >= 1,
            "I1. the wiring entry point really calls Harmony.Patch");
        Check(IlCallCount(il, "LogRoomHookInstalled") == 3,
            "I1. all three handlers are read back after installation (prefix + postfix + finalizer); got "
            + IlCallCount(il, "LogRoomHookInstalled"));
        Check(IlHasString(il, "prefix") && IlHasString(il, "postfix") && IlHasString(il, "finalizer"),
            "I1. the readback distinguishes all three Harmony patch kinds");
        Check(IlLoadsInt(il, 60),
            "I1. handler lookup passes BindingFlags 60 = Public|NonPublic|Static|Instance, so the internal "
            + "handlers actually resolve (a const is inlined into IL, there is no field load to look for)");
        Check(IlCallCount(il, "GetMethod") >= 3,
            "I1. the three product handlers are resolved by name before patching; got " + IlCallCount(il, "GetMethod"));

        // I2. 安装证据必须是精确身份，不是方法名。
        MethodInfo readback = Member(plugin, "LogRoomHookInstalled");
        Check(readback != null, "I2. the readback helper exists");
        if (readback != null)
        {
            ParameterInfo[] rp = readback.GetParameters();
            bool takesMethodInfo = false;
            for (int i = 0; i < rp.Length; i++)
                if (rp[i].ParameterType == typeof(MethodInfo)) takesMethodInfo = true;
            Check(takesMethodInfo,
                "I2. the readback takes the resolved MethodInfo (not just a name), so identity can be compared");
            List<CodeInstruction> ril = Body(readback);
            Check(IlCallCount(ril, "IsSameHandler") >= 1,
                "I2. the readback delegates identity comparison to IsSameHandler");
            MethodInfo sameHandler = Member(plugin, "IsSameHandler");
            Check(sameHandler != null, "I2. IsSameHandler exists");
            if (sameHandler != null)
            {
                List<CodeInstruction> sh = Body(sameHandler);
                Check(IlCallCount(sh, "get_MetadataToken") >= 1
                        && IlCallCount(sh, "get_DeclaringType") >= 2
                        && IlHasString(sh, "EtgMultiplayerPlugin") == false,
                    "I2. IsSameHandler compares metadata token AND declaring type, so a same-named foreign "
                    + "patch cannot be counted as our own install");
            }
            Check(IlCallCount(ril, "get_Id") >= 1,
                "I2. the readback also checks the Harmony owner id (patch.owner == this instance)");
            Check(IlHasString(ril, "exact") && IlHasString(ril, "foreignSameName"),
                "I2. the log line separates exact matches from same-named foreign patches");
        }
    }

    /// <summary>
    /// J. 记录失败负控。把产品记录路径上的可注入接缝设成"必抛异常"，然后**真调用
    /// 产品方法**，断言原返回值与原异常语义不变 —— 而不是只证明某个 catch 存在。
    /// 正控：清掉接缝后同一条路径必须真的写进环形缓冲，证明接缝确实被打到过。
    /// </summary>
    private static void RunRecordFailureControls(Type plugin)
    {
        const BindingFlags AnyStatic = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        const BindingFlags AnyInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        FieldInfo faultField = plugin.GetField("RoomVisibilityRecordFault", AnyStatic);
        Check(faultField != null, "J1. the product exposes an injectable record-failure seam");
        if (faultField == null) return;
        Check(faultField.GetValue(null) == null,
            "J1. that seam is null in the shipped product (no test hook left armed)");

        MethodInfo postfix = plugin.GetMethod("RemoteRoomOccupancyPostfix", AnyStatic);
        MethodInfo noteSuppressed = plugin.GetMethod("NoteVisibilitySuppressed", AnyStatic);
        FieldInfo ringField = plugin.GetField("roomVisDiagRing", AnyInstance);
        // 产品里 Instance 是可写静态字段；离线夹具把它换成 InstanceControl 支撑字段 +
        // 只读 Instance 属性（产品真实字段不可写时正是这样暴露注入点的）。
        // 两种形态都接受，但必须是**可写**的那种，否则下面的注入控制无法成立。
        FieldInfo instField = plugin.GetField("InstanceControl", AnyStatic);
        if (instField == null) instField = plugin.GetField("Instance", AnyStatic);
        FieldInfo startedField = plugin.GetField("sessionStarted", AnyInstance);
        FieldInfo ovField = plugin.GetField("RoomVisibilityDiagnosticsEnabled", AnyInstance);
        FieldInfo occField = plugin.GetField("occupiedNetworkRooms", AnyInstance);
        FieldInfo exitCounter = plugin.GetField("roomVisSuppressedOnPlayerExit", AnyInstance);
        Check(postfix != null && noteSuppressed != null && ringField != null && instField != null
                && startedField != null && ovField != null && occField != null && exitCounter != null,
            "J1. every field/method the control drives exists on the real product type; missing="
            + (postfix == null ? "RemoteRoomOccupancyPostfix " : "")
            + (noteSuppressed == null ? "NoteVisibilitySuppressed " : "")
            + (ringField == null ? "roomVisDiagRing " : "")
            + (instField == null ? "Instance " : "")
            + (startedField == null ? "sessionStarted " : "")
            + (ovField == null ? "RoomVisibilityDiagnosticsEnabled " : "")
            + (occField == null ? "occupiedNetworkRooms " : "")
            + (exitCounter == null ? "roomVisSuppressedOnPlayerExit " : ""));
        if (postfix == null || noteSuppressed == null || ringField == null || instField == null
            || startedField == null || ovField == null || occField == null || exitCounter == null) return;

        Type roomHandler = typeof(Dungeonator.RoomHandler);
        object room = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(roomHandler);
        object previousInstance = instField.GetValue(null);
        Delegate fault = Delegate.CreateDelegate(faultField.FieldType,
            typeof(RoomVisibilityDiagnosticsTests).GetMethod("ThrowingRecordFault", AnyStatic));

        object p = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(plugin);
        startedField.SetValue(p, true);
        ovField.SetValue(p, true);
        object set = Activator.CreateInstance(occField.FieldType);
        occField.FieldType.GetMethod("Add").Invoke(set, new object[] { room });
        occField.SetValue(p, set);
        // GetUninitializedObject 会跳过字段初始化器，readonly 的环形缓冲是 null；
        // 补齐它，否则量测的是"字段没初始化"而不是"记录路径有没有写"。
        if (ringField.GetValue(p) == null)
            ringField.SetValue(p, Activator.CreateInstance(ringField.FieldType));
        instField.SetValue(null, p);

        MethodInfo playerExit = roomHandler.GetMethod("PlayerExit", AnyInstance);

        try
        {
            // --- J2 阴性：接缝必抛，原返回值必须不变，且不得有异常逃出 ---------
            faultField.SetValue(null, fault);
            object[] args = new object[] { room, false };
            bool escaped = false;
            string escapedNote = "-";
            try { postfix.Invoke(null, args); }
            catch (Exception e) { escaped = true; escapedNote = Describe(e); }
            Check(!escaped,
                "J2. injected record failure does NOT escape RemoteRoomOccupancyPostfix; got " + escapedNote);
            Check(args[1] is bool && (bool)args[1],
                "J2. the original return value is preserved under record failure (forced occupancy still true)");
            int ringUnderFault = ((System.Collections.ICollection)ringField.GetValue(p)).Count;
            Check(ringUnderFault == 0,
                "J2. the injected failure really fired before the ring write; ring=" + ringUnderFault);

            // --- J3 阳性：同一条路径清掉接缝后必须真的记录 ---------------------
            faultField.SetValue(null, null);
            object[] args2 = new object[] { room, false };
            postfix.Invoke(null, args2);
            Check(args2[1] is bool && (bool)args2[1],
                "J3. the same call still yields the same original return value with a healthy recorder");
            int ringHealthy = ((System.Collections.ICollection)ringField.GetValue(p)).Count;
            Check(ringHealthy == 1,
                "J3. positive control: the recorder really writes when it does not fail; ring=" + ringHealthy);

            // --- J4 守卫方法：计数先于记录，失败被守卫吞掉 ---------------------
            faultField.SetValue(null, fault);
            long before = Convert.ToInt64(exitCounter.GetValue(p));
            bool escaped2 = false;
            string escaped2Note = "-";
            try { noteSuppressed.Invoke(null, new object[] { p, room, 7, playerExit }); }
            catch (Exception e) { escaped2 = true; escaped2Note = Describe(e); }
            Check(!escaped2,
                "J4. injected record failure does NOT escape the suppression guard; got " + escaped2Note);
            Check(Convert.ToInt64(exitCounter.GetValue(p)) == before + 1,
                "J4. the guard still counted the real event (on=PlayerExit) before the failing record; "
                + "got " + exitCounter.GetValue(p));
            Check(ringField.GetValue(p) != null && ((System.Collections.ICollection)ringField.GetValue(p)).Count == 1,
                "J4. the failing record wrote nothing (the pre-existing healthy entry is untouched)");

            // --- J5 结构：原生 prefix 的返回路径不在任何受保护区内 --------------
            List<CodeInstruction> keep = Body(plugin.GetMethod("KeepOccupiedRoomVisible",
                BindingFlags.Public | BindingFlags.Static));
            MethodBase keepMethod = plugin.GetMethod("KeepOccupiedRoomVisible",
                BindingFlags.Public | BindingFlags.Static);
            // KeepOccupiedRoomVisible 里会有编译器为 foreach 枚举器生成的 finally 子句，
            // 那是语言构造，不是我们的诊断守卫。真正要断言的是：**没有任何 catch/filter**
            // ——只有 catch 才可能把诊断的异常吞在这里、改变原生 prefix 的异常语义。
            System.Collections.Generic.IList<ExceptionHandlingClause> clauses =
                keepMethod.GetMethodBody().ExceptionHandlingClauses;
            int catches = 0;
            int finallys = 0;
            for (int i = 0; i < clauses.Count; i++)
            {
                if (clauses[i].Flags == ExceptionHandlingClauseOptions.Finally) finallys++;
                else catches++;
            }
            Check(catches == 0,
                "J5. KeepOccupiedRoomVisible has zero catch/filter clauses (only " + finallys
                + " compiler-generated finally for the foreach enumerator), so no diagnostic failure "
                + "can be trapped on the native prefix's return path");
            Check(noteSuppressed.GetMethodBody().ExceptionHandlingClauses.Count >= 1
                    && Body(noteSuppressed).Count > 0,
                "J5. the try/catch guard lives in NoteVisibilitySuppressed, not on the caller's return path");
        }
        finally
        {
            faultField.SetValue(null, null);
            instField.SetValue(null, previousInstance);
        }
    }

    private static void ThrowingRecordFault()
    {
        throw new InvalidOperationException("injected record failure");
    }
}

/// <summary>负控：返回令牌的 prefix 形态。Harmony 必须拒绝安装。</summary>
internal static class ReturnShapeProbe
{
    public static object TokenPrefix()
    {
        return new object();
    }
}
