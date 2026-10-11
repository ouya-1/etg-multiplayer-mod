using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine { public struct Vector2 { } }
public sealed class MinorBreakable
{
    public void Break() { }
    public void Break(Vector2 direction) { }
}
namespace HarmonyLib
{
    public sealed class HarmonyMethod
    {
        public readonly string Name;
        public HarmonyMethod(Type type, string name)
        {
            if (type.GetMethod(name) == null) throw new InvalidOperationException("Missing observer.");
            Name = name;
        }
    }
    public sealed class Harmony
    {
        public readonly List<MethodInfo> Methods = new List<MethodInfo>();
        public void Patch(MethodInfo original, HarmonyMethod prefix)
        {
            if (original == null || prefix.Name != "ObserveHostRestartWorldBreak")
                throw new InvalidOperationException("Invalid observed native boundary.");
            Methods.Add(original);
        }
    }
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name, Type[] arguments)
        { return type.GetMethod(name, arguments); }
    }
}
public sealed class RealPlayProbe
{
    public bool HostRestartWorldMutation, HostRestartMode;
    public static void ObserveHostRestartWorldBreak(MinorBreakable value) { }
    /* WORLD_OBSERVER */
    public void Install(Harmony observer) { InstallHostRestartWorldProbe(observer); }
}
public static class HostRestartWorldObserverHarness
{
    public static string[] Run()
    {
        List<string> checks = new List<string>();
        RealPlayProbe probe = new RealPlayProbe();
        Harmony observer = new Harmony();
        probe.Install(observer);
        checks.Add((observer.Methods.Count == 0 ? "PASS " : "FAIL ") + "disabled-mode");
        probe.HostRestartWorldMutation = true;
        bool rejected = false;
        try { probe.Install(observer); } catch (InvalidOperationException) { rejected = true; }
        checks.Add((rejected && observer.Methods.Count == 0 ? "PASS " : "FAIL ") + "requires-host-restart");
        probe.HostRestartMode = true;
        probe.Install(observer);
        checks.Add((observer.Methods.Count == 2 ? "PASS " : "FAIL ") + "both-native-overloads");
        checks.Add((observer.Methods.Contains(typeof(MinorBreakable).GetMethod("Break", Type.EmptyTypes))
            ? "PASS " : "FAIL ") + "client-parameterless-native-break");
        checks.Add((observer.Methods.Contains(typeof(MinorBreakable).GetMethod("Break", new Type[] { typeof(Vector2) }))
            ? "PASS " : "FAIL ") + "host-directional-native-break");
        return checks.ToArray();
    }
}
