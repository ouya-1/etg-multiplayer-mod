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
    private struct GcCpuTime
    {
        public long sampleStartTicks, sampleEndTicks, kernel100ns, user100ns;
        public int valid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FrameMark
    {
        public long ticks, sampleEndTicks, sourceTicks, usedBytes, capacityBytes;
        public int scope, frame;
        public uint thread;
        public int camera;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MethodSpan
    {
        public long sampleStartTicks, startTicks, endTicks, sampleEndTicks, usedStart, usedEnd;
        public int scope, frame;
        public uint thread;
        public int fault;
        public int messageType, packetBytes;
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
    private delegate int ReadCpuTime(int index, out GcCpuTime sample);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int ReadMark(int index, out FrameMark sample);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void ScopeCall(int slot);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate long ReadScopeCount(int slot);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void MethodCall(int slot, int value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void PacketCall(int slot, int messageType, int packetBytes);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int ReadMethod(int index, out MethodSpan sample);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
    private delegate int HeapInventoryCall([MarshalAs(UnmanagedType.LPWStr)] string path, uint sentinelHandle);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
    private delegate int HeapSnapshotCall([MarshalAs(UnmanagedType.LPWStr)] string path, uint arrayHandle, uint stringHandle);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate uint NewAllocArray(int length);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int ReadAllocSample(int index, out AllocSample sample);
    [StructLayout(LayoutKind.Sequential)]
    private struct AllocSample
    {
        public int phase;
        public uint size;
    }
    private static ReadCount etgm_gc_install, etgm_gc_event_count, etgm_gc_mark_count;
    private static ActionCall etgm_gc_begin, etgm_gc_end;
    private static ReadFrequency etgm_gc_clock_frequency;
    private static WriteMark etgm_gc_mark;
    private static ReadEvent etgm_gc_event_at;
    private static ReadCpuTime cpuAt;
    private static ReadMark etgm_gc_mark_at;
    private static ScopeCall scopeBegin, scopeEnd;
    private static ReadScopeCount scopeCalls;
    private static ScopeCall methodTrace;
    private static MethodCall methodBegin, methodEnd;
    private static PacketCall methodPacket;
    private static ReadCount methodCount;
    private static ReadMethod methodAt;
    private static bool methodNet, packetNet, projectileNet, updatePhases, packetTypes, audioValidate, audioInbox, lateOnly, threadCpu;
    private static int envelopeSize;
    private static byte envelopeType;
    [ThreadStatic]
    private static int reflectionMethodDepth;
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
        lateOnly = Environment.GetEnvironmentVariable("ETGM_NATIVE_GC_LATE_ONLY") == "1";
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
            threadCpu = Environment.GetEnvironmentVariable("ETGM_NATIVE_GC_THREAD_CPU") == "1";
            if (threadCpu)
            {
                ScopeCall enableCpu = (ScopeCall)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_gc_thread_cpu"), typeof(ScopeCall));
                cpuAt = (ReadCpuTime)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_gc_cpu_at"), typeof(ReadCpuTime));
                enableCpu(1);
            }
            etgm_gc_mark_at = (ReadMark)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_gc_mark_at"), typeof(ReadMark));
            scopeBegin = (ScopeCall)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_gc_scope_begin"), typeof(ScopeCall));
            scopeEnd = (ScopeCall)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_gc_scope_end"), typeof(ScopeCall));
            scopeCalls = (ReadScopeCount)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_gc_scope_calls"), typeof(ReadScopeCount));
            methodNet = Environment.GetEnvironmentVariable("ETGM_NATIVE_METHOD_NET") == "1";
            packetNet = methodNet && Environment.GetEnvironmentVariable("ETGM_NATIVE_PACKET_NET") == "1";
            projectileNet = packetNet && Environment.GetEnvironmentVariable("ETGM_NATIVE_PROJECTILE_NET") == "1";
            packetTypes = packetNet && Environment.GetEnvironmentVariable("ETGM_NATIVE_PACKET_TYPES") == "1";
            audioValidate = projectileNet && packetTypes && Environment.GetEnvironmentVariable("ETGM_NATIVE_AUDIO_VALIDATE") == "1";
            audioInbox = audioValidate && Environment.GetEnvironmentVariable("ETGM_NATIVE_AUDIO_INBOX") == "1";
            updatePhases = Environment.GetEnvironmentVariable("ETGM_NATIVE_UPDATE_PHASES") == "1";
            if (methodNet)
            {
                methodTrace = (ScopeCall)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_gc_method_trace"), typeof(ScopeCall));
                methodBegin = (MethodCall)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_gc_method_begin"), typeof(MethodCall));
                methodEnd = (MethodCall)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_gc_method_end"), typeof(MethodCall));
                methodCount = (ReadCount)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_gc_method_count"), typeof(ReadCount));
                methodAt = (ReadMethod)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_gc_method_at"), typeof(ReadMethod));
                methodTrace(1);
            }
            if (packetTypes)
            {
                methodPacket = (PacketCall)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_gc_method_packet"), typeof(PacketCall));
                envelopeSize = (int)AccessTools.Field(pluginType, "WorldEnvelopeSize").GetRawConstantValue();
                envelopeType = (byte)AccessTools.Field(pluginType, "MsgWorldEnvelope").GetRawConstantValue();
            }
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
            string[] methods = { "PumpReceive", "Receive", "TickSession", "Suppress", "ReleaseNativeQuarantineObstacles", "TickEnemyGhosts",
                "HandlePacket", "HandleWorldEnvelope", "HandleEnemySnap", "HandleProjectileSnapshot",
                "TickProjectileSync", "TickProjectileReflectionTransport", "RefreshResourceTelemetry" };
            Type[] owners = { pluginType, pluginType.GetNestedType("UdpTransport", BindingFlags.NonPublic), pluginType,
                pluginType.Assembly.GetType("EtgMultiplayer.NativeEnemyQuarantine"), pluginType, pluginType,
                pluginType, pluginType, pluginType, pluginType, pluginType, pluginType, pluginType };
            for (int slot = 0; slot < (projectileNet ? methods.Length : packetNet ? 10 : methodNet ? 6 : 4); slot++)
                hooks.Patch(AccessTools.Method(owners[slot], methods[slot]),
                    prefix: new HarmonyMethod(typeof(RealPlayNativeGc), "Scope" + slot + "Begin"),
                    finalizer: new HarmonyMethod(typeof(RealPlayNativeGc), "Scope" + slot + "End"));
            if (audioValidate)
                hooks.Patch(AccessTools.Method(pluginType.Assembly.GetType(audioInbox
                        ? "EtgMultiplayer.AuthoredAudioDeliveryInbox" : "EtgMultiplayer.AuthoredAudioDeliveryWire"),
                        audioInbox ? "Receive" : "Validate"),
                    prefix: new HarmonyMethod(typeof(RealPlayNativeGc), "Scope13Begin"),
                    finalizer: new HarmonyMethod(typeof(RealPlayNativeGc), "Scope13End"));
            if (updatePhases)
            {
                hooks.Patch(AccessTools.Method(pluginType, "ProfileBegin"),
                    postfix: new HarmonyMethod(typeof(RealPlayNativeGc), "ProfileBeginEnd"));
                hooks.Patch(AccessTools.Method(pluginType, "ProfileMark"),
                    prefix: new HarmonyMethod(typeof(RealPlayNativeGc), "ProfileMarkBegin"),
                    postfix: new HarmonyMethod(typeof(RealPlayNativeGc), "ProfileMarkEnd"));
                foreach (string name in new string[] { "AllocFrameBegin", "ProfileFrame", "AllocFrameEnd" })
                    hooks.Patch(AccessTools.Method(pluginType, name),
                        prefix: new HarmonyMethod(typeof(RealPlayNativeGc), name + "Begin"),
                        postfix: new HarmonyMethod(typeof(RealPlayNativeGc), name + "End"));
            }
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
    private static void ScopeBegin(int slot)
    {
        if (!recording) return;
        scopeBegin(slot);
        if (methodNet) methodBegin(slot, Time.frameCount);
    }

    private static Exception ScopeEnd(int slot, Exception failure)
    {
        if (recording)
        {
            if (methodNet) methodEnd(slot, failure == null ? 0 : 1);
            scopeEnd(slot);
        }
        return failure;
    }

    private static void Scope0Begin() { ScopeBegin(0); }
    private static Exception Scope0End(Exception __exception) { return ScopeEnd(0, __exception); }
    private static void Scope1Begin() { ScopeBegin(1); }
    private static Exception Scope1End(Exception __exception) { return ScopeEnd(1, __exception); }
    private static void Scope2Begin() { ScopeBegin(2); }
    private static Exception Scope2End(Exception __exception) { return ScopeEnd(2, __exception); }
    private static void Scope3Begin() { ScopeBegin(3); }
    private static Exception Scope3End(Exception __exception) { return ScopeEnd(3, __exception); }
    private static void Scope4Begin() { ScopeBegin(4); }
    private static Exception Scope4End(Exception __exception) { return ScopeEnd(4, __exception); }
    private static void Scope5Begin() { ScopeBegin(5); }
    private static Exception Scope5End(Exception __exception) { return ScopeEnd(5, __exception); }
    private static void PacketScopeBegin(int slot, byte[] packet)
    {
        ScopeBegin(slot);
        if (!recording || !packetTypes) return;
        int messageType = packet != null && packet.Length > 4 ? packet[4] : -1;
        if (messageType == envelopeType)
            messageType = packet.Length > envelopeSize + 4 ? packet[envelopeSize + 4] : -1;
        methodPacket(slot, messageType, packet == null ? 0 : packet.Length);
    }
    private static void Scope6Begin(byte[] __0) { PacketScopeBegin(6, __0); }
    private static Exception Scope6End(Exception __exception) { return ScopeEnd(6, __exception); }
    private static void Scope7Begin(byte[] __0) { PacketScopeBegin(7, __0); }
    private static Exception Scope7End(Exception __exception) { return ScopeEnd(7, __exception); }
    private static void Scope8Begin() { ScopeBegin(8); }
    private static Exception Scope8End(Exception __exception) { return ScopeEnd(8, __exception); }
    private static void Scope9Begin() { ScopeBegin(9); }
    private static Exception Scope9End(Exception __exception) { return ScopeEnd(9, __exception); }
    private static void Scope10Begin() { ScopeBegin(10); }
    private static Exception Scope10End(Exception __exception) { return ScopeEnd(10, __exception); }
    private static void Scope11Begin(out int __state)
    {
        __state = -1;
        if (!recording) return;
        __state = reflectionMethodDepth++;
        if (__state == 0) ScopeBegin(11);
    }
    private static Exception Scope11End(int __state, Exception __exception)
    {
        if (__state >= 0)
        {
            reflectionMethodDepth--;
            if (__state == 0) return ScopeEnd(11, __exception);
        }
        return __exception;
    }
    private static void Scope12Begin() { ScopeBegin(12); }
    private static Exception Scope12End(Exception __exception) { return ScopeEnd(12, __exception); }
    private static void Scope13Begin(byte[] __0) { PacketScopeBegin(13, __0); }
    private static Exception Scope13End(Exception __exception) { return ScopeEnd(13, __exception); }

    private static void AllocFrameBeginBegin() { Mark(9, 0L, 0); }
    private static void AllocFrameBeginEnd() { Mark(10, 0L, 0); }
    private static void ProfileBeginEnd() { Mark(11, 0L, 0); }
    private static void ProfileFrameBegin() { Mark(32, 0L, 0); }
    private static void ProfileFrameEnd() { Mark(33, 0L, 0); }
    private static void AllocFrameEndBegin() { Mark(34, 0L, 0); }
    private static void AllocFrameEndEnd() { Mark(35, 0L, 0); }
    private static int ProfileMarkScope(string phase)
    {
        switch (phase)
        {
            case "window": return 12;
            case "net": return 14;
            case "session": return 16;
            case "ghosts": return 18;
            case "combat": return 20;
            case "vitals": return 22;
            case "rooms": return 24;
            case "world": return 26;
            case "ui": return 28;
            case "tail": return 30;
            default: return -1;
        }
    }
    private static void ProfileMarkBegin(string phase)
    {
        int scope = ProfileMarkScope(phase);
        if (scope >= 0) Mark(scope, 0L, 0);
    }
    private static void ProfileMarkEnd(string phase)
    {
        int scope = ProfileMarkScope(phase);
        if (scope >= 0) Mark(scope + 1, 0L, 0);
    }

    private static void Mark(int scope, long sourceTicks, int camera)
    {
        if (recording && (!lateOnly || scope == 4)) etgm_gc_mark(scope, Time.frameCount, sourceTicks, camera);
    }

    public static void Begin()
    {
        if (!installed) return;
        if (!lateOnly)
        {
            Camera.onPreRender += PreRender;
            Camera.onPostRender += PostRender;
            Application.onBeforeRender += BeforeRender;
        }
        etgm_gc_begin();
        recording = true;
    }

    public static void LateStart(long tick) { Mark(4, tick, 0); }
    public static void LateEnd() { Mark(5, 0L, 0); }

    private static void AllocationSmoke()
    {
        IntPtr module = LoadLibraryW(Environment.GetEnvironmentVariable("ETGM_NATIVE_GC_HELPER"));
        ReadCount install = (ReadCount)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_alloc_install"), typeof(ReadCount));
        if (install() == 0)
        {
            File.WriteAllText(Path.Combine(directory, "native-alloc-smoke.json"), "{\"status\":\"UNCOVERED(allocation-api)\"}");
            return;
        }
        ActionCall begin = (ActionCall)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_alloc_begin"), typeof(ActionCall));
        ActionCall end = (ActionCall)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_alloc_end"), typeof(ActionCall));
        ScopeCall phase = (ScopeCall)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_alloc_phase"), typeof(ScopeCall));
        NewAllocArray nativeArray = (NewAllocArray)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_alloc_native_array"), typeof(NewAllocArray));
        ReadCount count = (ReadCount)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_alloc_sample_count"), typeof(ReadCount));
        ReadAllocSample at = (ReadAllocSample)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_alloc_sample_at"), typeof(ReadAllocSample));
        ReadScopeCount counter = (ReadScopeCount)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_alloc_counter"), typeof(ReadScopeCount));
        ReadCount flags = (ReadCount)Marshal.GetDelegateForFunctionPointer(GetProcAddress(module, "etgm_alloc_flags"), typeof(ReadCount));
        byte[] small, large;
        uint nativeSmall, nativeLarge;
        int beforeFlags = flags();
        begin();
        int duringFlags = flags();
        try
        {
            phase(1);
            small = new byte[16];
            phase(2);
            large = new byte[4096];
            phase(3);
            nativeSmall = nativeArray(16);
            phase(4);
            nativeLarge = nativeArray(4096);
            GC.KeepAlive(small);
            GC.KeepAlive(large);
        }
        finally { end(); }
        int samples = count();
        using (StreamWriter writer = new StreamWriter(Path.Combine(directory, "native-alloc-smoke.tsv")))
        {
            writer.WriteLine("phase\tlogicalSize");
            AllocSample sample;
            for (int index = 0; index < samples && index < 64; index++)
                if (at(index, out sample) != 0) writer.WriteLine(sample.phase + "\t" + sample.size);
        }
        File.WriteAllText(Path.Combine(directory, "native-alloc-smoke.json"), "{\"status\":\"RECORDED\",\"afterFixedWindow\":true"
            + ",\"sampleRows\":" + samples + ",\"sampleCapacity\":64,\"mainCount\":" + counter(0) + ",\"mainLogicalBytes\":" + counter(1)
            + ",\"otherCount\":" + counter(2) + ",\"otherLogicalBytes\":" + counter(3)
            + ",\"flagsBefore\":" + beforeFlags + ",\"flagsDuring\":" + duringFlags + ",\"flagsAfter\":" + flags()
            + ",\"managedLengths\":[16,4096],\"nativeLogicalSizes\":[" + nativeSmall + "," + nativeLarge + "]"
            + ",\"scope\":\"callback-mechanism-only-not-allocation-coverage-live-or-fragmentation\"}");
    }

    public static void Close()
    {
        if (!installed) return;
        bool heapInventory = Environment.GetEnvironmentVariable("ETGM_NATIVE_HEAP_INVENTORY") == "1";
        int gcAtWindowClose = heapInventory ? GC.CollectionCount(0) : 0;
        etgm_gc_end();
        recording = false;
        installed = false;
        Camera.onPreRender -= PreRender;
        Camera.onPostRender -= PostRender;
        Application.onBeforeRender -= BeforeRender;
        hooks.UnpatchSelf();
        if (Environment.GetEnvironmentVariable("ETGM_NATIVE_ALLOC_SMOKE") == "1") AllocationSmoke();
        if (heapInventory)
        {
            string helper = Environment.GetEnvironmentVariable("ETGM_NATIVE_GC_HELPER");
            IntPtr module = LoadLibraryW(helper);
            HeapInventoryCall inventory = (HeapInventoryCall)Marshal.GetDelegateForFunctionPointer(
                GetProcAddress(module, "etgm_gc_heap_inventory"), typeof(HeapInventoryCall));
            heapSentinel = new HeapSentinel();
            GCHandle sentinelHandle = GCHandle.Alloc(heapSentinel);
            int result;
            int gcBeforeInventory = GC.CollectionCount(0);
            try { result = inventory(Path.Combine(directory, "native-heap-types.tsv"), unchecked((uint)GCHandle.ToIntPtr(sentinelHandle).ToInt64())); }
            finally { sentinelHandle.Free(); heapSentinel = null; }
            int gcAfterInventory = GC.CollectionCount(0);
            File.WriteAllText(Path.Combine(directory, "native-heap-status.json"), "{\"status\":\""
                + (result == 1 ? "RECORDED" : result == 0 ? "UNCOVERED(liveness-api)" : "UNCOVERED(heap-output)")
                + "\",\"scope\":\"static-root-reachable-subset-not-whole-heap\",\"afterFixedWindow\":true"
                + ",\"gc0AtWindowClose\":" + gcAtWindowClose + ",\"gc0BeforeInventory\":" + gcBeforeInventory
                + ",\"gc0AfterInventory\":" + gcAfterInventory + "}");
        }
        if (Environment.GetEnvironmentVariable("ETGM_NATIVE_HEAP_SNAPSHOT") == "1")
        {
            IntPtr module = LoadLibraryW(Environment.GetEnvironmentVariable("ETGM_NATIVE_GC_HELPER"));
            HeapSnapshotCall snapshot = (HeapSnapshotCall)Marshal.GetDelegateForFunctionPointer(
                GetProcAddress(module, "etgm_gc_heap_snapshot"), typeof(HeapSnapshotCall));
            int gcAtPreparation = GC.CollectionCount(0);
            GCHandle arrayHandle = GCHandle.Alloc(new byte[4096]);
            GCHandle stringHandle = GCHandle.Alloc(string.Empty);
            int result;
            int gcBeforeSnapshot = GC.CollectionCount(0);
            try { result = snapshot(Path.Combine(directory, "native-heap-snapshot.bin"),
                unchecked((uint)GCHandle.ToIntPtr(arrayHandle).ToInt64()), unchecked((uint)GCHandle.ToIntPtr(stringHandle).ToInt64())); }
            finally { arrayHandle.Free(); stringHandle.Free(); }
            int gcAfterSnapshot = GC.CollectionCount(0);
            File.WriteAllText(Path.Combine(directory, "native-heap-snapshot.json"), "{\"status\":\""
                + (result == 1 ? "RECORDED" : result == 0 ? "UNCOVERED(snapshot-api)" : result == -2 ? "INVALID(snapshot-runtime-layout)" : "UNCOVERED(snapshot-output)")
                + "\",\"afterFixedWindow\":true,\"arraySentinelLength\":4096,\"gc0AtPreparation\":" + gcAtPreparation
                + ",\"gc0BeforeSnapshot\":" + gcBeforeSnapshot + ",\"gc0AfterSnapshot\":" + gcAfterSnapshot
                + ",\"scope\":\"copied-static-and-strong-handle-roots-not-marked-live-free-list-or-all-roots\"}");
        }
        int gcCount = etgm_gc_event_count(), markCount = etgm_gc_mark_count();
        int gcWritten = 0, marksWritten = 0;
        int cpuWritten = 0;
        int methodsCount = methodNet ? methodCount() : 0, methodsWritten = 0;
        if (methodNet)
        {
            using (StreamWriter writer = new StreamWriter(Path.Combine(directory, "native-method-net.tsv")))
            {
                writer.WriteLine("sampleStartTicks\tstartTicks\tendTicks\tsampleEndTicks\tusedStart\tusedEnd\tscope\tframe\tthread\tfault"
                    + (packetTypes ? "\tmessageType\tpacketBytes" : ""));
                MethodSpan sample;
                for (int index = 0; index < methodsCount && index < 131072; index++)
                    if (methodAt(index, out sample) != 0)
                    {
                        writer.WriteLine(sample.sampleStartTicks + "\t" + sample.startTicks + "\t" + sample.endTicks
                            + "\t" + sample.sampleEndTicks + "\t" + sample.usedStart + "\t" + sample.usedEnd + "\t" + sample.scope
                            + "\t" + sample.frame + "\t" + sample.thread + "\t" + sample.fault
                            + (packetTypes ? "\t" + sample.messageType + "\t" + sample.packetBytes : ""));
                        methodsWritten++;
                    }
            }
        }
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
        if (threadCpu)
        {
            using (StreamWriter writer = new StreamWriter(Path.Combine(directory, "native-gc-thread-cpu.tsv")))
            {
                writer.WriteLine("index\tsampleStartTicks\tsampleEndTicks\tkernel100ns\tuser100ns\tvalid");
                GcCpuTime sample;
                for (int index = 0; index < gcCount && index < 8192; index++)
                    if (cpuAt(index, out sample) != 0)
                    {
                        writer.WriteLine(index + "\t" + sample.sampleStartTicks + "\t" + sample.sampleEndTicks
                            + "\t" + sample.kernel100ns + "\t" + sample.user100ns + "\t" + sample.valid);
                        cpuWritten++;
                    }
            }
        }
        using (StreamWriter writer = new StreamWriter(Path.Combine(directory, "native-gc-marks.tsv")))
        {
            writer.WriteLine("index\tticks\tsampleEndTicks\tsourceTicks\tusedBytes\tcapacityBytes\tscope\tframe\tthread\tcamera");
            FrameMark sample;
            for (int index = 0; index < markCount && index < 262144; index++)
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
            + ",\"threadCpuRequested\":" + (threadCpu ? "true" : "false") + ",\"threadCpuWritten\":" + cpuWritten
            + ",\"gcWritten\":" + gcWritten + ",\"marks\":" + markCount + ",\"marksWritten\":" + marksWritten
            + ",\"activeScopeCalls\":[" + scopeCalls(0) + "," + scopeCalls(1) + "," + scopeCalls(2) + "," + scopeCalls(3) + "]"
            + ",\"methodNetRequested\":" + (methodNet ? "true" : "false") + ",\"methodSpans\":" + methodsCount
            + ",\"packetNetRequested\":" + (packetNet ? "true" : "false")
            + ",\"packetTypesRequested\":" + (packetTypes ? "true" : "false")
            + ",\"audioValidateRequested\":" + (audioValidate ? "true" : "false")
            + ",\"audioInboxRequested\":" + (audioInbox ? "true" : "false")
            + ",\"projectileNetRequested\":" + (projectileNet ? "true" : "false")
            + ",\"updatePhasesRequested\":" + (updatePhases ? "true" : "false")
            + ",\"lateOnly\":" + (lateOnly ? "true" : "false")
            + ",\"methodSpansWritten\":" + methodsWritten
            + ",\"counterScope\":\"GC-callback-active-method-not-allocation\"}");
    }
}

public static class RealPlayComponentNet
{
    private struct FrameBucket
    {
        public long calls, signedBytes, positiveBytes, negativeCalls, ticks, maxTicks, gcCalls, faults;
    }

    private struct ComponentSpan
    {
        public int index, gc0;
        public long used, ticks;
        public bool recording;
    }

    private static FrameBucket[] buckets;
    private static System.Collections.Generic.Dictionary<int, int> animatorGroups;
    private static int firstFrame, frameCount;
    private static int[] classified;
    private static string directory, mode;
    private static string[] names;
    private static Harmony hooks;

    public static void Begin(int first, int frames, string output, Type pluginType)
    {
        bool meduzi = Environment.GetEnvironmentVariable("ETGM_NATIVE_MEDUZI_NET") == "1";
        if (!meduzi && Environment.GetEnvironmentVariable("ETGM_NATIVE_COMPONENT_NET") != "1") return;
        firstFrame = first;
        frameCount = frames;
        directory = output;
        buckets = new FrameBucket[frames * 6];
        classified = new int[4];
        mode = meduzi ? "meduzi" : "components";
        names = meduzi ? new string[] { "Meduzi.Apply", "Meduzi.TracePose", "Meduzi.LogBodyFrame", "Meduzi.Tick",
            "LogBoth.Meduzi", "LogBoth.Other" } : new string[] { "Animator.Other", "Animator.Quarantine", "Animator.Replica",
            "Animator.Unclassified", "NativeEnemyQuarantine.Suppress", "TickEnemyGhosts" };
        hooks = new Harmony("com.local.etg.realplay.componentnet");
        if (meduzi)
        {
            string[] methods = { "TryApplyMeduziAnimation", "TraceMeduziUnityPose", "LogMeduziBodyFrame", "TickMeduziAnimations", "LogBoth" };
            string[] prefixes = { "ApplyBegin", "TraceBegin", "BodyLogBegin", "MeduziTickBegin", "LogBegin" };
            for (int index = 0; index < methods.Length; index++)
            {
                MethodInfo target = index == 2 ? AccessTools.Method(pluginType, methods[index], new Type[] {
                    typeof(int), typeof(AIActor), pluginType.GetNestedType("MeduziAnimationSample", BindingFlags.NonPublic), typeof(bool) })
                    : AccessTools.Method(pluginType, methods[index]);
                hooks.Patch(target, prefix: new HarmonyMethod(typeof(RealPlayComponentNet), prefixes[index]),
                    finalizer: new HarmonyMethod(typeof(RealPlayComponentNet), "SpanEnd"));
            }
            return;
        }
        animatorGroups = new System.Collections.Generic.Dictionary<int, int>();
        Type replica = pluginType.Assembly.GetType("EtgMultiplayer.NetworkEnemyReplica");
        Type quarantine = pluginType.Assembly.GetType("EtgMultiplayer.NativeEnemyQuarantine");
        foreach (tk2dSpriteAnimator animator in UnityEngine.Object.FindObjectsOfType<tk2dSpriteAnimator>())
        {
            int group = 0;
            for (Transform owner = animator.transform; owner != null; owner = owner.parent)
            {
                if (owner.GetComponent(replica) != null) { group = 2; break; }
                if (owner.GetComponent(quarantine) != null) { group = 1; break; }
            }
            animatorGroups[animator.GetInstanceID()] = group;
            classified[group]++;
        }
        hooks.Patch(AccessTools.Method(typeof(tk2dSpriteAnimator), "LateUpdate"),
            prefix: new HarmonyMethod(typeof(RealPlayComponentNet), "AnimatorBegin"),
            finalizer: new HarmonyMethod(typeof(RealPlayComponentNet), "SpanEnd"));
        hooks.Patch(AccessTools.Method(quarantine, "Suppress"),
            prefix: new HarmonyMethod(typeof(RealPlayComponentNet), "SuppressBegin"),
            finalizer: new HarmonyMethod(typeof(RealPlayComponentNet), "SpanEnd"));
        hooks.Patch(AccessTools.Method(pluginType, "TickEnemyGhosts"),
            prefix: new HarmonyMethod(typeof(RealPlayComponentNet), "GhostsBegin"),
            finalizer: new HarmonyMethod(typeof(RealPlayComponentNet), "SpanEnd"));
    }

    private static void SpanBegin(int group, out ComponentSpan state)
    {
        state = new ComponentSpan();
        int frame = Time.frameCount - firstFrame;
        if (buckets == null || frame < 0 || frame >= frameCount) return;
        state.index = frame * 6 + group;
        state.gc0 = GC.CollectionCount(0);
        state.used = GC.GetTotalMemory(false);
        state.ticks = System.Diagnostics.Stopwatch.GetTimestamp();
        state.recording = true;
    }

    private static void AnimatorBegin(tk2dSpriteAnimator __instance, out ComponentSpan __state)
    {
        int group;
        if (!animatorGroups.TryGetValue(__instance.GetInstanceID(), out group)) group = 3;
        SpanBegin(group, out __state);
    }

    private static void SuppressBegin(out ComponentSpan __state) { SpanBegin(4, out __state); }
    private static void GhostsBegin(out ComponentSpan __state) { SpanBegin(5, out __state); }
    private static void ApplyBegin(out ComponentSpan __state) { SpanBegin(0, out __state); }
    private static void TraceBegin(out ComponentSpan __state) { SpanBegin(1, out __state); }
    private static void BodyLogBegin(out ComponentSpan __state) { SpanBegin(2, out __state); }
    private static void MeduziTickBegin(out ComponentSpan __state) { SpanBegin(3, out __state); }
    private static void LogBegin(string msg, out ComponentSpan __state)
    {
        SpanBegin(msg.StartsWith("meduzi", StringComparison.Ordinal) ? 4 : 5, out __state);
    }

    private static Exception SpanEnd(ComponentSpan __state, Exception __exception)
    {
        if (!__state.recording) return __exception;
        long ticks = System.Diagnostics.Stopwatch.GetTimestamp() - __state.ticks;
        long delta = GC.GetTotalMemory(false) - __state.used;
        FrameBucket bucket = buckets[__state.index];
        bucket.calls++;
        bucket.signedBytes += delta;
        if (delta > 0) bucket.positiveBytes += delta;
        if (delta < 0) bucket.negativeCalls++;
        bucket.ticks += ticks;
        if (ticks > bucket.maxTicks) bucket.maxTicks = ticks;
        if (GC.CollectionCount(0) != __state.gc0) bucket.gcCalls++;
        if (__exception != null) bucket.faults++;
        buckets[__state.index] = bucket;
        return __exception;
    }

    public static void Close()
    {
        if (buckets == null) return;
        hooks.UnpatchSelf();
        using (StreamWriter writer = new StreamWriter(Path.Combine(directory, "component-net.tsv")))
        {
            writer.WriteLine("frame\tgroup\tcalls\tsignedBytes\tpositiveBytes\tnegativeCalls\tticks\tmaxTicks\tgcCalls\tfaults");
            for (int frame = 0; frame < frameCount; frame++)
                for (int group = 0; group < names.Length; group++)
                {
                    FrameBucket bucket = buckets[frame * 6 + group];
                    writer.WriteLine((firstFrame + frame) + "\t" + group + "\t" + bucket.calls + "\t" + bucket.signedBytes
                        + "\t" + bucket.positiveBytes + "\t" + bucket.negativeCalls + "\t" + bucket.ticks
                        + "\t" + bucket.maxTicks + "\t" + bucket.gcCalls + "\t" + bucket.faults);
                }
        }
        File.WriteAllText(Path.Combine(directory, "component-net-status.json"), "{\"status\":\"RECORDED\",\"firstFrame\":"
            + firstFrame + ",\"frames\":" + frameCount + ",\"clockFrequency\":" + System.Diagnostics.Stopwatch.Frequency
            + ",\"mode\":\"" + mode + "\""
            + ",\"classifiedOther\":" + classified[0] + ",\"classifiedQuarantine\":" + classified[1]
            + ",\"classifiedReplica\":" + classified[2]
            + ",\"groups\":[\"" + string.Join("\",\"", names) + "\"]"
            + ",\"scope\":\"inclusive-QPC-and-net-used-not-actualallocated-or-full-engine\"}");
        buckets = null;
        animatorGroups = null;
        hooks = null;
    }
}

public static class RealPlayClientModules
{
    private struct ModuleBucket
    {
        public long calls, signedBytes, positiveBytes, negativeCalls, ticks, maxTicks, gcCalls, faults;
    }

    private struct ModuleSpan
    {
        public int index, gc0;
        public long used, ticks;
        public bool recording;
    }

    private static ModuleBucket[] buckets;
    private static int firstFrame, frameCount;
    private static string directory;
    private static string[] names;
    private static Harmony hooks;

    public static void Begin(int first, int frames, string output, Type pluginType)
    {
        if (Environment.GetEnvironmentVariable("ETGM_NATIVE_CLIENT_MODULES") != "1") return;
        firstFrame = first;
        frameCount = frames;
        directory = output;
        names = new string[] {
            "PumpReceive", "TickGhosts", "TickEnemySync", "TickEnemyGhosts",
            "TickCombat", "TickProjectileSync", "TickRemoteTargets", "TickPlayerVitals"
        };
        buckets = new ModuleBucket[frames * names.Length];
        hooks = new Harmony("com.local.etg.realplay.clientmodules");
        for (int index = 0; index < names.Length; index++)
        {
            MethodInfo target = AccessTools.Method(pluginType, names[index], new Type[] { typeof(float) });
            if (target == null) target = AccessTools.Method(pluginType, names[index], Type.EmptyTypes);
            if (target == null)
            {
                buckets = null;
                throw new MissingMethodException("client module probe target missing: " + names[index]);
            }
            MethodInfo prefix = typeof(RealPlayClientModules).GetMethod(
                "Begin" + names[index], BindingFlags.Static | BindingFlags.NonPublic);
            if (prefix == null)
            {
                buckets = null;
                throw new MissingMethodException("client module prefix missing: Begin" + names[index]);
            }
            hooks.Patch(target,
                prefix: new HarmonyMethod(prefix),
                finalizer: new HarmonyMethod(typeof(RealPlayClientModules), "EndSpan"));
        }
    }

    private static void BeginPumpReceive(out ModuleSpan __state) { Begin(0, out __state); }
    private static void BeginTickGhosts(out ModuleSpan __state) { Begin(1, out __state); }
    private static void BeginTickEnemySync(out ModuleSpan __state) { Begin(2, out __state); }
    private static void BeginTickEnemyGhosts(out ModuleSpan __state) { Begin(3, out __state); }
    private static void BeginTickCombat(out ModuleSpan __state) { Begin(4, out __state); }
    private static void BeginTickProjectileSync(out ModuleSpan __state) { Begin(5, out __state); }
    private static void BeginTickRemoteTargets(out ModuleSpan __state) { Begin(6, out __state); }
    private static void BeginTickPlayerVitals(out ModuleSpan __state) { Begin(7, out __state); }

    private static void Begin(int group, out ModuleSpan state)
    {
        state = new ModuleSpan();
        if (buckets == null) return;
        int frame = Time.frameCount - firstFrame;
        if (frame < 0 || frame >= frameCount) return;
        state.index = frame * names.Length + group;
        state.gc0 = GC.CollectionCount(0);
        state.used = GC.GetTotalMemory(false);
        state.ticks = System.Diagnostics.Stopwatch.GetTimestamp();
        state.recording = true;
    }

    private static Exception EndSpan(ModuleSpan __state, Exception __exception)
    {
        if (!__state.recording) return __exception;
        long ticks = System.Diagnostics.Stopwatch.GetTimestamp() - __state.ticks;
        long delta = GC.GetTotalMemory(false) - __state.used;
        ModuleBucket bucket = buckets[__state.index];
        bucket.calls++;
        bucket.signedBytes += delta;
        if (delta > 0) bucket.positiveBytes += delta;
        if (delta < 0) bucket.negativeCalls++;
        bucket.ticks += ticks;
        if (ticks > bucket.maxTicks) bucket.maxTicks = ticks;
        if (GC.CollectionCount(0) != __state.gc0) bucket.gcCalls++;
        if (__exception != null) bucket.faults++;
        buckets[__state.index] = bucket;
        return __exception;
    }

    public static void Close()
    {
        if (buckets == null) return;
        hooks.UnpatchSelf();
        using (StreamWriter writer = new StreamWriter(Path.Combine(directory, "client-modules.tsv")))
        {
            writer.WriteLine("frame\tmodule\tcalls\tsignedBytes\tpositiveBytes\tnegativeCalls\tticks\tmaxTicks\tgcCalls\tfaults");
            for (int frame = 0; frame < frameCount; frame++)
                for (int module = 0; module < names.Length; module++)
                {
                    ModuleBucket bucket = buckets[frame * names.Length + module];
                    writer.WriteLine((firstFrame + frame) + "\t" + names[module] + "\t" + bucket.calls
                        + "\t" + bucket.signedBytes + "\t" + bucket.positiveBytes + "\t" + bucket.negativeCalls
                        + "\t" + bucket.ticks + "\t" + bucket.maxTicks + "\t" + bucket.gcCalls + "\t" + bucket.faults);
                }
        }
        File.WriteAllText(Path.Combine(directory, "client-modules-status.json"), "{\"status\":\"RECORDED\",\"firstFrame\":"
            + firstFrame + ",\"frames\":" + frameCount + ",\"clockFrequency\":" + System.Diagnostics.Stopwatch.Frequency
            + ",\"modules\":[\"" + string.Join("\",\"", names)
            + "\"],\"scope\":\"inclusive-QPC-and-net-used-not-actualallocated-or-full-engine\"}");
        buckets = null;
        hooks = null;
    }
}
