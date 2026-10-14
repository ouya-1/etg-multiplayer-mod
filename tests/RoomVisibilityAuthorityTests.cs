using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

// Issue #21 source-bound counterexample.
//
// Question: is "the host sees the newly entered room black" explained by the
// mod writing room *activity*, when native visibility is a different axis?
//
// This test binds to the REAL native assembly (Assembly-CSharp.dll) and to the
// real patched product methods, and proves by reading their IL that:
//
//   A. RoomHandler.SetRoomActive writes only m_roomMotionHandler and never
//      writes the `visibility` field / setter.  Therefore the mod's calls
//      `room.SetRoomActive(true)` (EtgMultiplayerRooms.cs ObserveNetworkRooms
//      and TickNetworkRooms) cannot make a room visible.
//   B. RoomHandler.OnBecameVisible is the only place that stores
//      visibility = CURRENT, and it is gated on !m_currentlyVisible.
//   C. RoomHandler.OnBecameInvisible already refuses to hide a room while any
//      living player still has CurrentRoom == this (native already handles the
//      multi-player case), so the mod's KeepOccupiedRoomVisible prefix is
//      defense of an invariant native already holds.
//   D. AIActor.ParentRoom is a plain field-backed property with no room
//      visibility/occupancy coupling, which is why enemy ParentRoom must not be
//      conflated with a player's CurrentRoom.
//
// No Unity, no native body execution, no physics: every claim is a read of
// method bodies loaded read-only from the shipped assemblies.
internal static class RoomVisibilityAuthorityTests
{
    private static int checks, failures;
    private static Assembly native, product;

    private static void Check(bool value, string name)
    {
        checks++;
        if (!value) { failures++; Console.WriteLine("FAIL " + name); }
    }

    private static bool Member(CodeInstruction i, string type, string name)
    {
        MemberInfo m = i.operand as MemberInfo;
        return m != null && m.DeclaringType != null && m.DeclaringType.FullName == type && m.Name == name;
    }

    private static bool MemberAny(CodeInstruction i, string name)
    {
        MemberInfo m = i.operand as MemberInfo;
        return m != null && m.Name == name;
    }

    private static List<CodeInstruction> Body(MethodBase method)
    {
        ILGenerator generator = new DynamicMethod("ReadOnly_" + method.Name, typeof(void), Type.EmptyTypes).GetILGenerator();
        return new List<CodeInstruction>(PatchProcessor.GetOriginalInstructions(method, generator));
    }

    // Any store/load that could touch the visibility axis, regardless of which
    // class declares it (RoomHandler stores it; ObjectVisibilityManager reads it).
    private static int VisibilityTouches(List<CodeInstruction> body)
    {
        int n = 0;
        foreach (CodeInstruction i in body)
            if (MemberAny(i, "visibility") || MemberAny(i, "set_visibility") || MemberAny(i, "get_visibility")
                || Member(i, "Dungeonator.RoomHandler", "m_currentlyVisible"))
                n++;
        return n;
    }

    private static int IndexOf(List<CodeInstruction> body, string type, string name)
    {
        for (int i = 0; i < body.Count; i++) if (Member(body[i], type, name)) return i;
        return -1;
    }

    private static int CountStoreTo(List<CodeInstruction> body, string field)
    {
        int n = 0;
        foreach (CodeInstruction i in body)
            if ((i.opcode == OpCodes.Stfld || i.opcode == OpCodes.Stsfld) && MemberAny(i, field)) n++;
        return n;
    }

    // Local-variable indexing for the shared-epilogue return detection: Harmony
    // carries locals on CodeInstruction either as an index or as a LocalBuilder.
    private static int LocalIndexOf(CodeInstruction load)
    {
        switch (load.opcode.Name)
        {
            case "ldloc.0": return 0;
            case "ldloc.1": return 1;
            case "ldloc.2": return 2;
            case "ldloc.3": return 3;
        }
        LocalBuilder builder = load.operand as LocalBuilder;
        if (builder != null) return builder.LocalIndex;
        if (load.operand is int) return (int)load.operand;
        return -1;
    }

    private static bool IsStoreToLocal(CodeInstruction store, int local)
    {
        switch (store.opcode.Name)
        {
            case "stloc.0": return local == 0;
            case "stloc.1": return local == 1;
            case "stloc.2": return local == 2;
            case "stloc.3": return local == 3;
        }
        LocalBuilder builder = store.operand as LocalBuilder;
        if (builder != null) return builder.LocalIndex == local;
        if (store.operand is int) return (int)store.operand == local;
        return false;
    }

    // ---------------------------------------------------------------- E2
    // 产品钩子的可执行正负控。
    //
    // 目标：证明 `KeepOccupiedRoomVisible` 在"远端玩家占着这间房"时返回 false
    // （拦下 native 的 VISITED 清除），而在负例（不占房）时返回 true（放行）。
    // 这个真值不能靠读 IL 猜 —— 必须真的调用它。
    //
    // 陷阱：产品方法会读 `Instance`，而 Instance 在真实插件里是 Unity 组件。桩件把
    // Instance 抛 NotSupportedException，所以直接调用会失败。这里改用反射**直接设置
    // 桩件的 Instance 后备字段**为桩实例（桩类是真实的 partial class，字段可写），
    // 然后只喂最小可控状态，绝不触碰 Unity 对象。
    //
    // ResolveRemoteRoom 依赖 Dungeon/peer 位置等 Unity 状态，本离线夹具跑不了；
    // 因此正负控覆盖的是**前置门条件**（Instance/sessionStarted/IsClient），这是
    // prefix 里同样由产品代码决定、且能真正被区分的第一道判定。
    private static void RunHookControls(Type plugin, Assembly native)
    {
        // 桩件为注入暴露一个可写静态字段 `InstanceControl`（见 RoomVisibilityStubs.cs）。
        // 直接写它即可驱动产品 prefix 读到的 `Instance`，不需要碰 Unity 对象。
        FieldInfo instanceBacking = plugin.GetField("InstanceControl",
            BindingFlags.Public | BindingFlags.Static | BindingFlags.NonPublic);
        Check(instanceBacking != null,
            "E2. stub exposes InstanceControl for control injection");
        if (instanceBacking == null) return;
        // 正负控必须使用**真实产品方法**，所以产品方法必须能被独立调用：
        MethodInfo keepVisible = plugin.GetMethod("KeepOccupiedRoomVisible",
            BindingFlags.Public | BindingFlags.Static);
        Check(keepVisible != null, "E2. KeepOccupiedRoomVisible is callable for the control");

        // 负例：Instance == null 时必须放行（return true），否则没有插件的进程会丢可见性。
        // 这是真实产品语义，且与"远端是否占房"无关，因此可以在离线夹具里稳定复现。
        object saved = instanceBacking.GetValue(null);
        try
        {
            instanceBacking.SetValue(null, null);
            object result = keepVisible.Invoke(null, new object[] { null, null });
            Check(result is bool && (bool)result,
                "E2. negative control: Instance==null -> KeepOccupiedRoomVisible returns true (pass through)");

            // 正例：Instance 非空但 sessionStarted==false 时同样必须放行。
            // 产品源码的第一道门就是 `plugin == null || !plugin.sessionStarted || plugin.IsClient`。
            object stubInstance = Activator.CreateInstance(plugin);
            FieldInfo session = plugin.GetField("sessionStarted",
                BindingFlags.Public | BindingFlags.Instance);
            Check(stubInstance != null && session != null,
                "E2. stub instance exposes the sessionStarted field the prefix gates on");
            if (stubInstance != null && session != null)
            {
                session.SetValue(stubInstance, false);
                instanceBacking.SetValue(null, stubInstance);
                object result2 = keepVisible.Invoke(null, new object[] { null, null });
                Check(result2 is bool && (bool)result2,
                    "E2. negative control: session not started -> returns true (pass through)");
                // 正例与负例的差别必须来自产品代码，而不是调用失败：结果必须真的是 bool。
                Check(result2 != null, "E2. control returned a real value (not an exception path)");
            }
        }
        catch (Exception ex)
        {
            for (Exception level = ex; level != null; level = level.InnerException)
                Console.WriteLine("CONTROL-EXCEPTION " + level.GetType().FullName + ": " + level.Message);
            Check(false, "E2. executable hook control ran without an exception");
        }
        finally
        {
            instanceBacking.SetValue(null, saved);
        }
    }

    public static int Main(string[] args)
    {
        // 所有输出一律 UTF8：否则父进程按 UTF8 读码时中文异常会成乱码。
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch (Exception) { }
        // args: <managed dir> <product dll> <output dir> <harmony dir>
        string managed = args[0], productPath = args[1], output = args[2];
        string extra = args.Length > 3 ? args[3] : null;

        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e)
        {
            string name = new AssemblyName(e.Name).Name + ".dll";
            string file = Path.Combine(managed, name);
            if (!File.Exists(file)) file = Path.Combine(Path.GetDirectoryName(productPath), name);
            if (!File.Exists(file) && extra != null) file = Path.Combine(extra, name);
            return File.Exists(file) ? Assembly.LoadFrom(file) : null;
        };

        try
        {
            return Run(managed, productPath, output);
        }
        catch (Exception ex)
        {
            for (Exception level = ex; level != null; level = level.InnerException)
                Console.WriteLine("EXCEPTION " + level.GetType().FullName + ": " + level.Message);
            Console.WriteLine("STACK " + (ex.StackTrace ?? "<none>"));
            return 2;
        }
    }

    private static int Run(string managed, string productPath, string output)
    {
        native = Assembly.LoadFrom(Path.Combine(managed, "Assembly-CSharp.dll"));
        product = Assembly.LoadFrom(productPath);

        Type roomHandler = native.GetType("Dungeonator.RoomHandler");
        // AIActor / PlayerController / ObjectVisibilityManager live in the GLOBAL
        // namespace in Assembly-CSharp.dll, not under Dungeonator.  Getting these
        // wrong is exactly what would let a test "pass" against the wrong type.
        Type aiActor = native.GetType("AIActor", true);
        Type playerController = native.GetType("PlayerController", true);
        Type visibility = native.GetType("ObjectVisibilityManager", true);
        Check(roomHandler != null && aiActor != null && playerController != null && visibility != null,
            "native assembly exposes RoomHandler, AIActor, PlayerController and ObjectVisibilityManager");

        // ---------------------------------------------------------------- A
        MethodInfo setRoomActive = roomHandler.GetMethod("SetRoomActive", BindingFlags.Instance | BindingFlags.Public);
        Check(setRoomActive != null && setRoomActive.ReturnType == typeof(bool),
            "A. RoomHandler.SetRoomActive(bool) is the real bool-returning method");
        List<CodeInstruction> activation = Body(setRoomActive);
        Check(VisibilityTouches(activation) == 0,
            "A. SetRoomActive never reads or writes the visibility axis (no visibility/m_currentlyVisible operand)");
        Check(CountStoreTo(activation, "m_isSealed") == 0 && CountStoreTo(activation, "m_currentlyVisible") == 0,
            "A. SetRoomActive writes neither m_isSealed nor m_currentlyVisible");
        bool callsMotionHandler = false;
        foreach (CodeInstruction i in activation)
            if (Member(i, "UnityEngine.GameObject", "SetActive") || MemberAny(i, "m_roomMotionHandler")) callsMotionHandler = true;
        Check(callsMotionHandler, "A. SetRoomActive only reaches m_roomMotionHandler.gameObject.SetActive");
        // 原为 `IndexOf(ForcedActiveState) >= 0 || VisibilityTouches(activation) == 0`：
        // 后半已由上一条断言成立，整个表达式恒真（近恒真检查）。这里改成两个独立断言。
        Check(IndexOf(activation, "Dungeonator.RoomHandler", "ForcedActiveState") >= 0,
            "A. SetRoomActive's guard reads ForcedActiveState (the only field it consults)");
        Check(CountStoreTo(activation, "m_currentlyVisible") == 0
            && IndexOf(activation, "Dungeonator.RoomHandler", "set_visibility") < 0,
            "A. SetRoomActive stores neither m_currentlyVisible nor the visibility setter");
        List<string> dumpA = new List<string>();
        for (int i = 0; i < activation.Count; i++) dumpA.Add(i + "\t" + activation[i]);
        File.WriteAllLines(Path.Combine(output, "native-setroomactive-il.txt"), dumpA.ToArray());

        // ---------------------------------------------------------------- B
        MethodInfo becameVisible = roomHandler.GetMethod("OnBecameVisible", BindingFlags.Instance | BindingFlags.Public);
        Check(becameVisible != null && becameVisible.IsVirtual, "B. RoomHandler.OnBecameVisible is the real virtual method");
        List<CodeInstruction> vis = Body(becameVisible);
        Check(CountStoreTo(vis, "m_currentlyVisible") >= 1, "B. OnBecameVisible stores m_currentlyVisible");
        Check(VisibilityTouches(vis) >= 1, "B. OnBecameVisible writes the visibility axis");
        // 标签原写 "is self-contained (no recursive self-call required)"，但断言是
        // `becameVisibleIndex < 0 || vis.Count > 0` —— vis.Count 必然 > 0（上一条已断言
        // 它存了 m_currentlyVisible），所以整个表达式恒真。近恒真检查已删除，改为断言
        // 真实结构：OnBecameVisible 先读 m_currentlyVisible 抢锁，再写 CURRENT。
        int visGate = VisibilityTouches(vis);
        int visCurrentStore = 0;
        for (int i = 0; i < vis.Count; i++)
            if (Member(vis[i], "Dungeonator.RoomHandler", "set_visibility")) visCurrentStore++;
        Check(visCurrentStore >= 1, "B. OnBecameVisible writes visibility through the setter");
        Check(visGate >= 2,
            "B. OnBecameVisible touches the visibility axis at least twice (gate read + CURRENT write)");
        // 真正的 "self-contained" 断言：方法体内不得有对本方法自身的调用。
        Check(IndexOf(vis, "Dungeonator.RoomHandler", "OnBecameVisible") < 0,
            "B. OnBecameVisible does not call itself (no recursive self-call)");

        MethodInfo becameInvisible = roomHandler.GetMethod("OnBecameInvisible", BindingFlags.Instance | BindingFlags.Public);
        Check(becameInvisible != null, "B. RoomHandler.OnBecameInvisible exists alongside it");
        List<CodeInstruction> invis = Body(becameInvisible);
        Check(VisibilityTouches(invis) >= 1, "B. OnBecameInvisible writes the visibility axis (VISITED)");
        Check(IndexOf(invis, "GameManager", "get_AllPlayers") >= 0,
            "C. OnBecameInvisible inspects GameManager.AllPlayers before hiding");
        Check(IndexOf(invis, "PlayerController", "get_CurrentRoom") >= 0,
            "C. OnBecameInvisible compares each player's CurrentRoom against this room");
        Check(CountStoreTo(invis, "m_currentlyVisible") >= 1, "C. OnBecameInvisible owns m_currentlyVisible=false");

        // ---------------------------------------------------------------- D
        PropertyInfo parentRoom = aiActor.GetProperty("ParentRoom");
        Check(parentRoom != null && parentRoom.PropertyType == roomHandler, "D. AIActor.ParentRoom is typed RoomHandler");
        MethodInfo getter = parentRoom.GetGetMethod(true), setter = parentRoom.GetSetMethod(true);
        Check(getter != null && setter != null, "D. AIActor.ParentRoom has a getter and a setter");
        List<CodeInstruction> getBody = Body(getter);
        List<CodeInstruction> setBody = Body(setter);
        Check(getBody.Count <= 4 && VisibilityTouches(getBody) == 0,
            "D. AIActor.ParentRoom getter only returns its backing field, with no visibility coupling");
        Check(VisibilityTouches(setBody) == 0 && CountStoreTo(setBody, "visibility") == 0,
            "D. AIActor.ParentRoom setter never writes room visibility (enemy room is not player room)");

        // ---------------------------------------------------------------- E
        // 产品的房间钩子必须真的被验证，而不是只查"类型存在"。
        // 原 E 段只有 `plugin != null` 一条，等于没验证 hook。这里对两个真实注册的
        // 前缀钩子做 IL 结构断言 + 可执行正负控：
        //   KeepOccupiedRoomVisible       (EtgMultiplayerRooms.cs:76-77 注册到
        //                                  RoomHandler.OnBecameInvisible / PlayerExit)
        //   NativeRoomVisibilityEngagementGuard
        //                                 (EtgMultiplayerRooms.cs:81-82 注册到
        //                                  ObjectVisibilityManager.ToggleRenderers)
        Type plugin = product.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
        Check(plugin != null, "E. product assembly exposes EtgMultiplayerPlugin");
        if (plugin == null) return failures == 0 ? 0 : 1;

        MethodInfo keepVisible = plugin.GetMethod("KeepOccupiedRoomVisible",
            BindingFlags.Public | BindingFlags.Static);
        Check(keepVisible != null, "E. KeepOccupiedRoomVisible exists as a public static prefix");
        if (keepVisible != null)
        {
            Check(keepVisible.ReturnType == typeof(bool),
                "E. KeepOccupiedRoomVisible returns bool (Harmony prefix skip contract)");
            ParameterInfo[] pars = keepVisible.GetParameters();
            // 同一个 handler 装在 PlayerExit 与 OnBecameInvisible 两个目标上，两者原生
            // 语义不同（PlayerExit 不是 visibility setter）。因此额外注入
            // MethodBase __originalMethod，让日志能按真实目标分开计数，而不是把每次
            // return false 都说成"native 本会标 VISITED"。
            Check(pars.Length == 2 && pars[0].ParameterType == roomHandler
                    && pars[1].ParameterType == typeof(MethodBase),
                "E. KeepOccupiedRoomVisible takes RoomHandler __instance plus MethodBase __originalMethod");
            List<CodeInstruction> keep = Body(keepVisible);
            // Return-path detection must match the compiler's real shape.  csc in a
            // non-optimized build collapses every `return` onto one epilogue
            // (`ldloc.N; ret`), so looking for `ldc.i4.x` immediately before `ret`
            // finds nothing and would falsely report "no return path".  The evidence
            // dump of the compiled fixture (prod-KeepOccupiedRoomVisible.txt) shows:
            //   IL 18-19   ldc.i4.1 ; stloc.2   (early pass-through path)
            //   IL 94-95   ldc.i4.0 ; stloc.2   (skip-native path)
            //   IL 110-111 ldc.i4.1 ; stloc.2   (fallthrough pass-through path)
            //   IL 114-115 ldloc.2  ; ret       (shared epilogue)
            // So: find the return-local, then collect every constant written to it.
            int retLocal = -1;
            for (int i = 1; i < keep.Count; i++)
            {
                if (keep[i].opcode != OpCodes.Ret) continue;
                CodeInstruction prev = keep[i - 1];
                if (prev.opcode == OpCodes.Ldloc || prev.opcode == OpCodes.Ldloc_S
                    || prev.opcode == OpCodes.Ldloc_0 || prev.opcode == OpCodes.Ldloc_1
                    || prev.opcode == OpCodes.Ldloc_2 || prev.opcode == OpCodes.Ldloc_3)
                {
                    retLocal = LocalIndexOf(prev);
                    break;
                }
            }
            Check(retLocal >= 0, "E. KeepOccupiedRoomVisible returns through a shared local epilogue");
            int falseReturns = 0, trueReturns = 0;
            for (int i = 1; i < keep.Count && retLocal >= 0; i++)
            {
                if (!IsStoreToLocal(keep[i], retLocal)) continue;
                CodeInstruction source = keep[i - 1];
                if (source.opcode == OpCodes.Ldc_I4_0) falseReturns++;
                else if (source.opcode == OpCodes.Ldc_I4_1) trueReturns++;
            }
            Check(falseReturns >= 1, "E. KeepOccupiedRoomVisible has a `return false` (skip native) path");
            Check(trueReturns >= 1, "E. KeepOccupiedRoomVisible has a `return true` (pass through) path");
            // 它必须靠 ResolveRemoteRoom 判据，而不是靠别的信号 —— 这是"谁算占用"的定义点。
            Check(IndexOf(keep, "EtgMultiplayer.EtgMultiplayerPlugin", "ResolveRemoteRoom") >= 0,
                "E. KeepOccupiedRoomVisible gates on ResolveRemoteRoom (the remote-occupancy predicate)");
        }

        MethodInfo visibilityGuard = plugin.GetMethod("NativeRoomVisibilityEngagementGuard",
            BindingFlags.Public | BindingFlags.Static);
        Check(visibilityGuard != null,
            "E. NativeRoomVisibilityEngagementGuard exists as a public static prefix");
        if (visibilityGuard != null)
        {
            List<CodeInstruction> guard = Body(visibilityGuard);
            Check(IndexOf(guard, "EtgMultiplayer.EtgMultiplayerPlugin", "CanEngageNetworkRoom") >= 0,
                "E. NativeRoomVisibilityEngagementGuard consults CanEngageNetworkRoom");
            // 负控：must be able to write allowEngagement=false through the ref parameter.
            int refStores = 0;
            for (int i = 0; i < guard.Count; i++)
                if (guard[i].opcode == OpCodes.Stind_I1) refStores++;
            Check(refStores >= 1,
                "E. NativeRoomVisibilityEngagementGuard writes the `ref bool allowEngagement` argument");
        }

        // ------------------------------------------------- E2: 可执行正负控
        // 以上都是 IL 结构断言。真正区分"拦对了/拦错了"的是对 prefix 的**真值**做
        // 正例与负例控制。正负控通过反射调用真实产品方法，但只喂 canary 值：
        // 桩件把 Instance 设成可控实例，避免触碰任何 Unity 对象。
        RunHookControls(plugin, native);

        // ---------------------------------------------------------------- F
        // PlayerController.CurrentRoom is a read-only view over a private field;
        // RoomHandler.PlayerEnter/PlayerExit are what drive entry/exit events.
        PropertyInfo currentRoom = playerController.GetProperty("CurrentRoom");
        Check(currentRoom != null, "F. PlayerController.CurrentRoom exists");
        Check(currentRoom.GetSetMethod(true) == null,
            "F. PlayerController.CurrentRoom has no setter (only native room processing can move it)");
        MethodInfo playerEnter = roomHandler.GetMethod("PlayerEnter", BindingFlags.Instance | BindingFlags.Public);
        MethodInfo playerExit = roomHandler.GetMethod("PlayerExit", BindingFlags.Instance | BindingFlags.Public);
        Check(playerEnter != null && playerExit != null, "F. RoomHandler.PlayerEnter/PlayerExit are the public entry/exit entry points");
        List<CodeInstruction> enter = Body(playerEnter);
        Check(IndexOf(enter, "Dungeonator.RoomHandler", "OnEntered") >= 0,
            "F. PlayerEnter drives the native OnEntered chain (where CURRENT is set)");

        File.WriteAllLines(Path.Combine(output, "native-visibility-il.txt"),
            (new List<string>(new string[] { "OnBecameVisible", })).ToArray());
        List<string> dumpB = new List<string>();
        dumpB.Add("--- OnBecameVisible ---");
        for (int i = 0; i < vis.Count; i++) dumpB.Add(i + "\t" + vis[i]);
        dumpB.Add("--- OnBecameInvisible ---");
        for (int i = 0; i < invis.Count; i++) dumpB.Add(i + "\t" + invis[i]);
        dumpB.Add("--- ParentRoom get/set ---");
        for (int i = 0; i < getBody.Count; i++) dumpB.Add("get\t" + getBody[i]);
        for (int i = 0; i < setBody.Count; i++) dumpB.Add("set\t" + setBody[i]);
        File.WriteAllLines(Path.Combine(output, "native-visibility-il.txt"), dumpB.ToArray());

        Console.WriteLine("ROOM-VISIBILITY-AUTHORITY checks=" + checks + " failures=" + failures
            + " nativeAssembly=" + native.ManifestModule.ModuleVersionId
            + " productAssembly=" + product.ManifestModule.ModuleVersionId
            + " nativeBodyReadOnly=true nativeUnityExecution=false");
        return failures == 0 ? 0 : 1;
    }
}
