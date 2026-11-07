using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using HarmonyLib;
using UnityEngine;

public static class RealPlayNativeGc
{
    [StructLayout(LayoutKind.Sequential)]
    private struct GcEvent
    {
        public long ticks;
        public int kind, generation;
        public uint thread;
        public int activeScopes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FrameMark
    {
        public long ticks, sampleEndTicks, sourceTicks, usedBytes, capacityBytes;
        public int scope, frame;
        public uint thread;
        public int camera;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadLibraryW(string path);
    [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
    private static extern IntPtr GetProcAddress(IntPtr module, string name);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int ReadCount();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void ActionCall();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate long ReadFrequency();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void WriteMark(int scope, int frame, long sourceTicks, int camera);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int ReadEvent(int index, out GcEvent sample);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int ReadMark(int index, out FrameMark sample);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void ScopeCall(int slot);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate long ReadScopeCount(int slot);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
    private delegate int HeapInventoryCall([MarshalAs(UnmanagedType.LPWStr)] string path, uint sentinelHandle);
    private static ReadCount etgm_gc_install, etgm_gc_event_count, etgm_gc_mark_count;
    private static ActionCall etgm_gc_begin, etgm_gc_end;
    private static ReadFrequency etgm_gc_clock_frequency;
    private static WriteMark etgm_gc_mark;
    private static ReadEvent etgm_gc_event_at;
    private static ReadMark etgm_gc_mark_at;
    private static ScopeCall scopeBegin, scopeEnd;
    private static ReadScopeCount scopeCalls;
    private static HeapSentinel heapSentinel;

    private sealed class HeapSentinel
    {
        public byte[] payload = new byte[4096];
    }

    private static bool installed, recording;
    private static string directory;
    private static Harmony hooks;
    public static bool On { get { return installed; } }

    public static void Install(Type pluginType, string output, Action<string> log)
    {
        if (Environment.GetEnvironmentVariable("ETGM_NATIVE_GC_TRACE") != "1") return;
        directory = output;
        string helper = Environment.GetEnvironmentVariable("ETGM_NATIVE_GC_HELPER");
        IntPtr module = string.IsNullOrEmpty(helper) ? IntPtr.Zero : LoadLibraryW(helper);
        if (module == IntPtr.Zero)
        {
            File.WriteAllText(Path.Combine(output, "native-gc-status.json"), "{\"status\":\"BLOCKED(native-helper-load)\"}");
            log("NATIVE-GC BLOCKED native-helper-load");
            return;
        }
        try
        {
            etgm_gc_install = (ReadCount)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_gc_install"), typeof(ReadCount));
            etgm_gc_begin = (ActionCall)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_gc_begin"), typeof(ActionCall));
            etgm_gc_end = (ActionCall)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_gc_end"), typeof(ActionCall));
            etgm_gc_mark = (WriteMark)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_gc_mark"), typeof(WriteMark));
            etgm_gc_event_count = (ReadCount)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_gc_event_count"), typeof(ReadCount));
            etgm_gc_mark_count = (ReadCount)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_gc_mark_count"), typeof(ReadCount));
            etgm_gc_clock_frequency = (ReadFrequency)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_gc_clock_frequency"), typeof(ReadFrequency));
            etgm_gc_event_at = (ReadEvent)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_gc_event_at"), typeof(ReadEvent));
            etgm_gc_mark_at = (ReadMark)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_gc_mark_at"), typeof(ReadMark));
            scopeBegin = (ScopeCall)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_gc_scope_begin"), typeof(ScopeCall));
            scopeEnd = (ScopeCall)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_gc_scope_end"), typeof(ScopeCall));
            scopeCalls = (ReadScopeCount)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_gc_scope_calls"), typeof(ReadScopeCount));
            if (etgm_gc_install() != 1)
            {
                File.WriteAllText(Path.Combine(output, "native-gc-status.json"), "{\"status\":\"UNCOVERED(mono-profiler-api)\"}");
                log("NATIVE-GC UNCOVERED mono-profiler-api");
                return;
            }
            hooks = new Harmony("com.local.etg.realplay.nativegc");
            foreach (string name in new string[] { "Update", "LateUpdate" })
            {
                MethodInfo target = AccessTools.Method(pluginType, name, Type.EmptyTypes);
                hooks.Patch(target, prefix: new HarmonyMethod(typeof(RealPlayNativeGc), name + "Begin"),
                    postfix: new HarmonyMethod(typeof(RealPlayNativeGc), name + "End"));
            }
            string[] methods = { "PumpReceive", "Receive", "TickSession", "Suppress" };
            Type[] owners = { pluginType, pluginType.GetNestedType("UdpTransport", BindingFlags.NonPublic), pluginType,
                pluginType.Assembly.GetType("EtgMultiplayer.NativeEnemyQuarantine") };
            for (int slot = 0; slot < methods.Length; slot++)
                hooks.Patch(AccessTools.Method(owners[slot], methods[slot]),
                    prefix: new HarmonyMethod(typeof(RealPlayNativeGc), "Scope" + slot + "Begin"),
                    finalizer: new HarmonyMethod(typeof(RealPlayNativeGc), "Scope" + slot + "End"));
            installed = true;
            log("NATIVE-GC installed callbacks=native-only scope=collector-envelope/active-method-not-allocation");
        }
        catch (Exception failure)
        {
            File.WriteAllText(Path.Combine(output, "native-gc-status.json"), "{\"status\":\"UNCOVERED(native-install)\",\"exception\":\""
                + failure.GetType().Name + "\"}");
            log("NATIVE-GC install failed " + failure.GetType().Name);
        }
    }

    private static void UpdateBegin() { Mark(0, 0L, 0); }
    private static void UpdateEnd() { Mark(1, 0L, 0); }
    private static void LateUpdateBegin() { Mark(2, 0L, 0); }
    private static void LateUpdateEnd() { Mark(3, 0L, 0); }
    private static void BeforeRender() { Mark(6, 0L, 0); }
    private static void PreRender(Camera camera) { Mark(7, 0L, camera.GetInstanceID()); }
    private static void PostRender(Camera camera) { Mark(8, 0L, camera.GetInstanceID()); }
    private static void Scope0Begin() { if (recording) scopeBegin(0); }
    private static void Scope0End() { if (recording) scopeEnd(0); }
    private static void Scope1Begin() { if (recording) scopeBegin(1); }
    private static void Scope1End() { if (recording) scopeEnd(1); }
    private static void Scope2Begin() { if (recording) scopeBegin(2); }
    private static void Scope2End() { if (recording) scopeEnd(2); }
    private static void Scope3Begin() { if (recording) scopeBegin(3); }
    private static void Scope3End() { if (recording) scopeEnd(3); }

    private static void Mark(int scope, long sourceTicks, int camera)
    {
        if (recording) etgm_gc_mark(scope, Time.frameCount, sourceTicks, camera);
    }

    public static void Begin()
    {
        if (!installed) return;
        Camera.onPreRender += PreRender;
        Camera.onPostRender += PostRender;
        Application.onBeforeRender += BeforeRender;
        etgm_gc_begin();
        recording = true;
    }

    public static void LateStart(long tick) { Mark(4, tick, 0); }
    public static void LateEnd() { Mark(5, 0L, 0); }

    public static void Close()
    {
        if (!installed) return;
        etgm_gc_end();
        recording = false;
        installed = false;
        Camera.onPreRender -= PreRender;
        Camera.onPostRender -= PostRender;
        Application.onBeforeRender -= BeforeRender;
        hooks.UnpatchSelf();
        if (Environment.GetEnvironmentVariable("ETGM_NATIVE_HEAP_INVENTORY") == "1")
        {
            string helper = Environment.GetEnvironmentVariable("ETGM_NATIVE_GC_HELPER");
            IntPtr module = LoadLibraryW(helper);
            HeapInventoryCall inventory = (HeapInventoryCall)Marshal.GetDelegateForFunctionPointer(
                GetProcAddress(module, "etgm_gc_heap_inventory"), typeof(HeapInventoryCall));
            heapSentinel = new HeapSentinel();
            GCHandle sentinelHandle = GCHandle.Alloc(heapSentinel);
            int result;
            try { result = inventory(Path.Combine(directory, "native-heap-types.tsv"), unchecked((uint)GCHandle.ToIntPtr(sentinelHandle).ToInt64())); }
            finally { sentinelHandle.Free(); heapSentinel = null; }
            File.WriteAllText(Path.Combine(directory, "native-heap-status.json"), "{\"status\":\""
                + (result == 1 ? "RECORDED" : result == 0 ? "UNCOVERED(liveness-api)" : "UNCOVERED(heap-output)")
                + "\",\"scope\":\"static-root-reachable-subset-not-whole-heap\",\"afterFixedWindow\":true}");
        }
        int gcCount = etgm_gc_event_count(), markCount = etgm_gc_mark_count();
        int gcWritten = 0, marksWritten = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(directory, "native-gc-events.tsv")))
        {
            writer.WriteLine("index\tticks\tkind\tgeneration\tthread\tactiveScopes");
            GcEvent sample;
            for (int index = 0; index < gcCount && index < 8192; index++)
                if (etgm_gc_event_at(index, out sample) != 0)
                {
                    writer.WriteLine(index + "\t" + sample.ticks + "\t" + sample.kind + "\t" + sample.generation + "\t" + sample.thread
                        + "\t" + sample.activeScopes);
                    gcWritten++;
                }
        }
        using (StreamWriter writer = new StreamWriter(Path.Combine(directory, "native-gc-marks.tsv")))
        {
            writer.WriteLine("index\tticks\tsampleEndTicks\tsourceTicks\tusedBytes\tcapacityBytes\tscope\tframe\tthread\tcamera");
            FrameMark sample;
            for (int index = 0; index < markCount && index < 131072; index++)
                if (etgm_gc_mark_at(index, out sample) != 0)
                {
                    writer.WriteLine(index + "\t" + sample.ticks + "\t" + sample.sampleEndTicks + "\t" + sample.sourceTicks
                        + "\t" + sample.usedBytes + "\t" + sample.capacityBytes + "\t" + sample.scope + "\t" + sample.frame
                        + "\t" + sample.thread + "\t" + sample.camera);
                    marksWritten++;
                }
        }
        File.WriteAllText(Path.Combine(directory, "native-gc-status.json"), "{\"status\":\"RECORDED\",\"clockFrequency\":"
            + etgm_gc_clock_frequency().ToString(CultureInfo.InvariantCulture) + ",\"gcEvents\":" + gcCount
            + ",\"gcWritten\":" + gcWritten + ",\"marks\":" + markCount + ",\"marksWritten\":" + marksWritten
            + ",\"activeScopeCalls\":[" + scopeCalls(0) + "," + scopeCalls(1) + "," + scopeCalls(2) + "," + scopeCalls(3) + "]"
            + ",\"counterScope\":\"GC-callback-active-method-not-allocation\"}");
    }
}
