// tests/RealPlayHitTrace.cs
// #307 命中机制插桩（tests-only，默认关闭：只有 ETGM_HIT_TRACE=1 才安装任何 Harmony patch）。
//
// 只装三类每帧计数器，供 phase-trace 的 4 个命中列（hitDamageCalls / hitEnemyDieInAir /
// hitEnemyDieInAirNear64 / hitPostEvents）读取；探针每帧在 LateUpdate 入口 TakeFrame 取走并清零，
// 所以行 N 的计数覆盖 [lateStart(N-1), lateStart(N))。
//
// 目标方法（精确签名，AccessTools.Method + 显式 Type[]）：
//   Projectile.HandleDamage(SpeculativeRigidbody, PixelCollider, out bool, PlayerController, bool)
//   Projectile.DieInAir(bool, bool, bool, bool)
//   AkSoundEngine.PostEvent(string, GameObject)
//   AkSoundEngine.PostEvent(uint, GameObject)
//
// 前缀只计数并返回 true/void：不改参数、不改返回值、不发事件、不吞 Harmony 安装异常。
// 钩子内部异常只丢当次计数（try/catch），绝不让探针打断游戏；一个目标都装不上时 On=false，
// 探针据此把 4 列写 -1 并记 UNCOVERED(hit-trace-not-observable)，不写假的 0。
using System;
using System.Globalization;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

public static class RealPlayHitTrace
{
    internal const string HarmonyId = "com.local.etg.realplay.hittrace";
    // 近距阈值：事件时刻弹丸到本地玩家（PrimaryPlayer）的像素距离 ≤64px 记近距消失。
    internal const float NearRadiusPx = 64f;
    private const int PatchTargetCount = 4;

    internal static bool On;
    internal static int FrameDamage;
    internal static int FrameDieInAir;
    internal static int FrameDieInAirNear;
    internal static int FramePostEvents;

    private static Harmony harmony;
    private static Action<string> logSink;
    private static int patches;
    private static int failures;
    private static bool installed;

    // 读取并清零：一帧一次，调用点固定在 LateUpdate 入口（先取帧、再 MarkHitTrace、后 MarkLateStart 写行）。
    internal static void TakeFrame(out int damageCalls, out int dieInAir, out int dieInAirNear64, out int postEvents)
    {
        damageCalls = FrameDamage;
        dieInAir = FrameDieInAir;
        dieInAirNear64 = FrameDieInAirNear;
        postEvents = FramePostEvents;
        FrameDamage = 0;
        FrameDieInAir = 0;
        FrameDieInAirNear = 0;
        FramePostEvents = 0;
    }

    // 返回一行 receipt（安装数/失败数/首个失败原因）。未开启时不装任何 patch，返回同一行格式的说明。
    internal static string Install(Action<string> log)
    {
        logSink = log;
        string requested = Environment.GetEnvironmentVariable("ETGM_HIT_TRACE");
        if (requested != "1")
        {
            installed = true;
            return Receipt("disabled", requested == null ? "<null>" : requested);
        }
        if (installed) return Receipt("already-installed", requested);
        installed = true;
        try
        {
            harmony = new Harmony(HarmonyId);
            Patch(typeof(Projectile), "HandleDamage",
                new Type[] { typeof(SpeculativeRigidbody), typeof(PixelCollider), typeof(bool).MakeByRefType(),
                    typeof(PlayerController), typeof(bool) }, "HandleDamagePrefix");
            Patch(typeof(Projectile), "DieInAir",
                new Type[] { typeof(bool), typeof(bool), typeof(bool), typeof(bool) }, "DieInAirPrefix");
            Patch(typeof(AkSoundEngine), "PostEvent",
                new Type[] { typeof(string), typeof(GameObject) }, "PostEventPrefix");
            Patch(typeof(AkSoundEngine), "PostEvent",
                new Type[] { typeof(uint), typeof(GameObject) }, "PostEventPrefix");
        }
        catch (Exception e)
        {
            failures++;
            Report("install-exception " + e.GetType().Name + ": " + FirstLine(e.Message));
        }
        On = patches == PatchTargetCount && failures == 0;
        return Receipt(On ? "installed" : "incomplete", requested);
    }

    private static void Patch(Type type, string name, Type[] parameters, string prefixName)
    {
        MethodInfo target;
        try { target = AccessTools.Method(type, name, parameters); }
        catch (Exception e)
        {
            failures++;
            Report("target-resolve-exception " + name + " " + e.GetType().Name + ": " + FirstLine(e.Message));
            return;
        }
        if (target == null)
        {
            failures++;
            Report("target-missing " + type.FullName + "." + name + "(" + Describe(parameters) + ")");
            return;
        }
        try
        {
            MethodInfo prefix = typeof(RealPlayHitTrace).GetMethod(prefixName, BindingFlags.Static | BindingFlags.NonPublic);
            if (prefix == null)
            {
                failures++;
                Report("prefix-missing " + prefixName);
                return;
            }
            harmony.Patch(target, prefix: new HarmonyMethod(prefix), postfix: null);
            patches++;
        }
        catch (Exception e)
        {
            failures++;
            Report("patch-failed " + type.FullName + "." + name + " " + e.GetType().Name + ": " + FirstLine(e.Message));
        }
    }

    // player != null 恰好表示"这发弹结算到了玩家"：按游戏自己传入的 player 归因，不按距离猜。
    private static void HandleDamagePrefix(Projectile __instance, PlayerController player)
    {
        if (!On) return;
        try { if (player != null) FrameDamage++; }
        catch (Exception) { }
    }

    // Owner 为 AIActor ⇒ 这发是敌弹；它在空中消失就是"敌弹消失"事件。
    private static void DieInAirPrefix(Projectile __instance)
    {
        if (!On) return;
        try
        {
            if (__instance == null) return;
            GameActor owner = __instance.Owner;
            if (!(owner is AIActor)) return;
            FrameDieInAir++;
            if (WithinNear64(__instance)) FrameDieInAirNear++;
        }
        catch (Exception) { }
    }

    // 事件时刻（DieInAir 前缀内）弹丸与本地玩家的像素距离 ≤64px。
    // 像素口径与 phase-trace 的 enemyProjWithin64px 一致（PhysicsEngine.UnitToPixel + 欧氏距离）。
    private static bool WithinNear64(Projectile projectile)
    {
        try
        {
            if (projectile == null || projectile.transform == null) return false;
            if (!GameManager.HasInstance) return false;
            PlayerController local = GameManager.Instance.PrimaryPlayer;
            if (local == null || local.transform == null) return false;
            IntVector2 playerPixel = PhysicsEngine.UnitToPixel((Vector2)local.transform.position);
            IntVector2 projPixel = PhysicsEngine.UnitToPixel((Vector2)projectile.transform.position);
            float dx = projPixel.x - playerPixel.x;
            float dy = projPixel.y - playerPixel.y;
            return dx * dx + dy * dy <= NearRadiusPx * NearRadiusPx;
        }
        catch (Exception) { return false; }
    }

    // 两个 2 参数重载共用同一前缀：只计本帧 PostEvent 调用数（命中音效代理）。
    private static void PostEventPrefix()
    {
        if (!On) return;
        try { FramePostEvents++; }
        catch (Exception) { }
    }

    private static string Describe(Type[] parameters)
    {
        if (parameters == null || parameters.Length == 0) return "";
        string text = "";
        for (int i = 0; i < parameters.Length; i++)
        {
            if (i > 0) text += ",";
            text += parameters[i].Name;
        }
        return text;
    }

    private static string Receipt(string state, string requested)
    {
        return "HIT-TRACE " + state + " env=" + requested + " on=" + (On ? "1" : "0")
            + " patches=" + patches.ToString(CultureInfo.InvariantCulture)
            + "/" + PatchTargetCount.ToString(CultureInfo.InvariantCulture)
            + " failed=" + failures.ToString(CultureInfo.InvariantCulture)
            + " counters=hitDamageCalls,hitEnemyDieInAir,hitEnemyDieInAirNear64,hitPostEvents";
    }

    private static string FirstLine(string message)
    {
        if (string.IsNullOrEmpty(message)) return "";
        int at = message.IndexOfAny(new char[] { '\r', '\n' });
        return at < 0 ? message : message.Substring(0, at);
    }

    private static void Report(string text)
    {
        try { if (logSink != null) logSink("PERF-HITTRACE " + text); }
        catch (Exception) { }
    }
}
