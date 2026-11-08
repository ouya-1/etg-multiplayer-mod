"""Offline ABI and callback-source checks; no Unity or live Mono initialization."""

import ctypes
from pathlib import Path
import unittest


ROOT = Path(__file__).resolve().parents[1]


class GcEvent(ctypes.Structure):
    _fields_ = [("ticks", ctypes.c_int64), ("kind", ctypes.c_int), ("generation", ctypes.c_int),
               ("thread", ctypes.c_uint32), ("active_scopes", ctypes.c_int)]


class FrameMark(ctypes.Structure):
    _fields_ = [("ticks", ctypes.c_int64), ("sample_end", ctypes.c_int64), ("source", ctypes.c_int64),
               ("used", ctypes.c_int64), ("capacity", ctypes.c_int64), ("scope", ctypes.c_int),
               ("frame", ctypes.c_int), ("thread", ctypes.c_uint32), ("camera", ctypes.c_int)]


class GcCpuTime(ctypes.Structure):
    _fields_ = [(name, ctypes.c_int64) for name in ("sample_start", "sample_end", "kernel", "user")] \
        + [("valid", ctypes.c_int)]


class MethodSpan(ctypes.Structure):
    _fields_ = [(name, ctypes.c_int64) for name in ("sample_start", "start", "end", "sample_end", "used_start", "used_end")] \
        + [("scope", ctypes.c_int), ("frame", ctypes.c_int), ("thread", ctypes.c_uint32), ("fault", ctypes.c_int),
           ("message_type", ctypes.c_int), ("packet_bytes", ctypes.c_int)]


class NativeGcObserverTests(unittest.TestCase):
    def test_interop_layout_is_fixed_width_x64(self):
        self.assertEqual(ctypes.sizeof(GcEvent), 24)
        self.assertEqual(ctypes.sizeof(GcCpuTime), 40)
        self.assertEqual(GcCpuTime.valid.offset, 32)
        self.assertEqual(ctypes.sizeof(FrameMark), 56)
        self.assertEqual(GcEvent.thread.offset, 16)
        self.assertEqual(FrameMark.scope.offset, 40)
        self.assertEqual(ctypes.sizeof(MethodSpan), 72)
        self.assertEqual(MethodSpan.scope.offset, 48)
        self.assertEqual(MethodSpan.message_type.offset, 64)
        self.assertEqual(MethodSpan.packet_bytes.offset, 68)

    def test_gc_callback_has_no_managed_or_heap_sampling_calls(self):
        text = (ROOT / "tests/NativeGcObserver.c").read_text(encoding="utf-8-sig")
        body = text.split("static void __cdecl record_gc", 1)[1].split("__declspec(dllexport)", 1)[0]
        for forbidden in ("malloc", "read_used(", "read_capacity(", "WriteFile", "fopen", "EnterCriticalSection",
                          "mono_object_get_size", "LoadLibrary", "printf"):
            self.assertNotIn(forbidden, body)
        self.assertIn("QueryPerformanceCounter", body)
        self.assertIn("InterlockedIncrement", body)
        self.assertIn("GetCurrentThreadId", body)

    def test_thread_cpu_is_opt_in_without_changing_event_layout_or_qpc(self):
        native = (ROOT / "tests/NativeGcObserver.c").read_text(encoding="utf-8-sig")
        managed = (ROOT / "tests/RealPlayNativeGc.cs").read_text(encoding="utf-8-sig")
        callback = native.split("static void __cdecl record_gc", 1)[1].split("__declspec(dllexport)", 1)[0]
        self.assertIn("if (thread_cpu_enabled)", callback)
        self.assertIn("GetThreadTimes(GetCurrentThread()", callback)
        self.assertIn("InterlockedExchange64(&events[index].ticks, event_ticks)", callback)
        self.assertIn("static GcCpuTime cpu_times[EventCapacity]", native)
        self.assertIn('Environment.GetEnvironmentVariable("ETGM_NATIVE_GC_THREAD_CPU") == "1"', managed)
        install = managed.split("threadCpu =", 1)[1].split("etgm_gc_mark_at =", 1)[0]
        self.assertIn("if (threadCpu)", install)
        self.assertIn('"etgm_gc_cpu_at"', install)
        close = managed.split("public static void Close()", 1)[1]
        self.assertLess(close.index("etgm_gc_end();"), close.index("native-gc-thread-cpu.tsv"))

    def test_only_owned_profiler_flags_are_changed(self):
        text = (ROOT / "tests/NativeGcObserver.c").read_text(encoding="utf-8-sig")
        self.assertIn('"mono_profiler_set_profiler_events"', text)
        self.assertNotIn('"mono_profiler_set_events"', text)
        gc_begin = text.split("void __cdecl etgm_gc_begin", 1)[1].split("__declspec(dllexport)", 1)[0]
        self.assertNotIn("1 << 7", gc_begin)
        self.assertIn("set_events(&profiler_token, 1 << 8)", text)
        self.assertNotIn("mono_gc_collect", text)

    def test_active_scope_is_thread_local_and_cleared_by_finalizer(self):
        native = (ROOT / "tests/NativeGcObserver.c").read_text(encoding="utf-8-sig")
        managed = (ROOT / "tests/RealPlayNativeGc.cs").read_text(encoding="utf-8-sig")
        self.assertIn("__declspec(thread) int active_scopes", native)
        self.assertIn("events[index].active_scopes = active_scopes", native)
        self.assertIn("finalizer: new HarmonyMethod", managed)
        self.assertNotIn("ETGM_NATIVE_ALLOC_TRACE", managed)
        self.assertNotIn("AllocateSelfTest", managed)

    def test_allocation_smoke_is_separate_owned_profiler_after_fixed_window(self):
        native = (ROOT / "tests/NativeGcObserver.c").read_text(encoding="utf-8-sig")
        managed = (ROOT / "tests/RealPlayNativeGc.cs").read_text(encoding="utf-8-sig")
        callback = native.split("static void __cdecl record_allocation", 1)[1].split("__declspec(dllexport)", 1)[0]
        for forbidden in ("malloc", "read_used(", "read_capacity(", "fprintf", "WriteFile", "EnterCriticalSection", "mono_class_get_name"):
            self.assertNotIn(forbidden, callback)
        self.assertIn("alloc_object_size(object)", callback)
        self.assertIn("record_allocation(void *profiler, void *object, void *klass)", native)
        self.assertIn("set_events(&alloc_profiler_token, 1 << 7)", native)
        close = managed.split("public static void Close()", 1)[1]
        self.assertLess(close.index("etgm_gc_end();"), close.index('"ETGM_NATIVE_ALLOC_SMOKE"'))
        smoke = managed.split("private static void AllocationSmoke()", 1)[1].split("public static void Close()", 1)[0]
        self.assertIn("new byte[16]", smoke)
        self.assertIn("new byte[4096]", smoke)
        self.assertIn("nativeArray(16)", smoke)
        self.assertIn("nativeArray(4096)", smoke)
        self.assertIn("finally { end(); }", smoke)

    def test_managed_probe_is_disabled_before_loading_native_library(self):
        text = (ROOT / "tests/RealPlayNativeGc.cs").read_text(encoding="utf-8-sig")
        method = text.split("public static void Install", 1)[1].split("private static void UpdateBegin", 1)[0]
        self.assertLess(method.index('"ETGM_NATIVE_GC_TRACE"'), method.index("LoadLibraryW(helper)"))
        self.assertNotIn("GC.Collect", text)
        self.assertNotIn("FreeLibrary", text)

    def test_late_only_uses_existing_buffer_without_render_sampling(self):
        text = (ROOT / "tests/RealPlayNativeGc.cs").read_text(encoding="utf-8-sig")
        self.assertIn('Environment.GetEnvironmentVariable("ETGM_NATIVE_GC_LATE_ONLY") == "1"', text)
        self.assertIn('recording && (!lateOnly || scope == 4)', text)
        begin = text.split("public static void Begin()", 1)[1].split("public static void LateStart", 1)[0]
        self.assertLess(begin.index("if (!lateOnly)"), begin.index("Camera.onPreRender +="))
        self.assertIn("etgm_gc_begin();", begin)

    def test_inventory_finalizes_tags_before_getters_and_runs_after_gc_capture(self):
        native = (ROOT / "tests/NativeGcObserver.c").read_text(encoding="utf-8-sig")
        body = native.split("etgm_gc_heap_inventory", 1)[1]
        self.assertLess(body.index("finalize(state)"), body.index("object_class(heap_objects[index])"))
        self.assertLess(body.index("start_world(state)"), body.index("_wfopen_s"))
        callback = native.split("static void __cdecl record_heap_objects", 1)[1].split("__declspec(dllexport)", 1)[0]
        for forbidden in ("object_class(", "object_size(", "malloc", "fprintf", "mono_object_get_class"):
            self.assertNotIn(forbidden, callback)
        managed = (ROOT / "tests/RealPlayNativeGc.cs").read_text(encoding="utf-8-sig")
        close = managed.split("public static void Close", 1)[1]
        self.assertLess(close.index("etgm_gc_end()"), close.index('"ETGM_NATIVE_HEAP_INVENTORY"'))
        self.assertIn("static-root-reachable-subset-not-whole-heap", managed)

    def test_method_net_trace_is_opt_in_and_uses_preallocated_native_spans(self):
        native = (ROOT / "tests/NativeGcObserver.c").read_text(encoding="utf-8-sig")
        managed = (ROOT / "tests/RealPlayNativeGc.cs").read_text(encoding="utf-8-sig")
        self.assertIn("__declspec(thread) MethodSpan method_starts[ScopeCount]", native)
        self.assertIn("static MethodSpan method_spans[MethodSpanCapacity]", native)
        self.assertIn('"ETGM_NATIVE_METHOD_NET"', managed)
        self.assertIn("projectileNet ? methods.Length : packetNet ? 10 : methodNet ? 6 : 4", managed)
        self.assertIn("return failure;", managed)
        callback = native.split("static void __cdecl record_gc", 1)[1].split("__declspec(dllexport)", 1)[0]
        self.assertNotIn("method_starts", callback)
        self.assertNotIn("read_used", callback)

    def test_packet_spans_require_method_trace_and_preserve_existing_scope_slots(self):
        native = (ROOT / "tests/NativeGcObserver.c").read_text(encoding="utf-8-sig")
        managed = (ROOT / "tests/RealPlayNativeGc.cs").read_text(encoding="utf-8-sig")
        self.assertIn('packetNet = methodNet && Environment.GetEnvironmentVariable("ETGM_NATIVE_PACKET_NET") == "1"', managed)
        self.assertIn("ScopeCount = 14, MethodSpanCapacity = 131072", native)
        self.assertIn("index < 131072", managed)
        self.assertIn('scopeCalls(0) + "," + scopeCalls(1) + "," + scopeCalls(2) + "," + scopeCalls(3)', managed)
        for slot, name in enumerate(("HandlePacket", "HandleWorldEnvelope", "HandleEnemySnap", "HandleProjectileSnapshot"), 6):
            self.assertIn('"' + name + '"', managed)
            if slot in (6, 7):
                self.assertIn("Scope" + str(slot) + "Begin(byte[] __0) { PacketScopeBegin(" + str(slot) + ", __0); }", managed)
            else:
                self.assertIn("Scope" + str(slot) + "Begin() { ScopeBegin(" + str(slot) + "); }", managed)
            self.assertIn("ScopeEnd(" + str(slot) + ", __exception)", managed)

    def test_update_phase_hooks_are_opt_in_and_keep_gc_callback_unchanged(self):
        native = (ROOT / "tests/NativeGcObserver.c").read_text(encoding="utf-8-sig")
        managed = (ROOT / "tests/RealPlayNativeGc.cs").read_text(encoding="utf-8-sig")
        self.assertIn('updatePhases = Environment.GetEnvironmentVariable("ETGM_NATIVE_UPDATE_PHASES") == "1"', managed)
        self.assertIn("if (updatePhases)", managed)
        self.assertIn("MarkCapacity = 262144", native)
        self.assertIn("markCount && index < 262144", managed)
        self.assertIn('"ProfileBegin"', managed)
        self.assertIn('"ProfileMark"', managed)
        for name in ("AllocFrameBegin", "ProfileFrame", "AllocFrameEnd"):
            self.assertIn('"' + name + '"', managed)
        callback = native.split("static void __cdecl record_gc", 1)[1].split("__declspec(dllexport)", 1)[0]
        self.assertNotIn("read_used", callback)
        self.assertNotIn("Mark(", callback)

    def test_profile_mark_hook_parameter_matches_actual_product_parameter(self):
        managed = (ROOT / "tests/RealPlayNativeGc.cs").read_text(encoding="utf-8-sig")
        product = (ROOT / "src/EtgMultiplayerProfiler.cs").read_text(encoding="utf-8-sig")
        self.assertIn("private void ProfileMark(string phase)", product)
        self.assertIn("private static void ProfileMarkBegin(string phase)", managed)
        self.assertIn("private static void ProfileMarkEnd(string phase)", managed)

    def test_projectile_methods_require_packet_trace_and_reflection_records_outermost_only(self):
        managed = (ROOT / "tests/RealPlayNativeGc.cs").read_text(encoding="utf-8-sig")
        self.assertIn('projectileNet = packetNet && Environment.GetEnvironmentVariable("ETGM_NATIVE_PROJECTILE_NET") == "1"', managed)
        self.assertIn("[ThreadStatic]\n    private static int reflectionMethodDepth;", managed)
        self.assertIn("Scope11Begin(out int __state)", managed)
        self.assertIn("__state = reflectionMethodDepth++;", managed)
        self.assertIn("if (__state == 0) ScopeBegin(11);", managed)
        self.assertIn("reflectionMethodDepth--;", managed)
        self.assertIn("if (__state == 0) return ScopeEnd(11, __exception);", managed)
        self.assertIn("return __exception;", managed)
        for name in ("TickProjectileSync", "TickProjectileReflectionTransport", "RefreshResourceTelemetry"):
            self.assertIn('"' + name + '"', managed)

    def test_packet_type_labels_use_existing_slots_and_do_not_copy_payload(self):
        native = (ROOT / "tests/NativeGcObserver.c").read_text(encoding="utf-8-sig")
        managed = (ROOT / "tests/RealPlayNativeGc.cs").read_text(encoding="utf-8-sig")
        self.assertIn('packetTypes = packetNet && Environment.GetEnvironmentVariable("ETGM_NATIVE_PACKET_TYPES") == "1"', managed)
        self.assertIn('AccessTools.Field(pluginType, "WorldEnvelopeSize").GetRawConstantValue()', managed)
        self.assertIn('AccessTools.Field(pluginType, "MsgWorldEnvelope").GetRawConstantValue()', managed)
        self.assertIn("span->message_type = -1;", native)
        body = managed.split("private static void PacketScopeBegin", 1)[1].split("private static void Scope6Begin", 1)[0]
        for forbidden in ("Array.Copy", "new byte", "BitConverter", "Log(", "File."):
            self.assertNotIn(forbidden, body)
        self.assertIn("packet.Length > envelopeSize + 4", body)
        self.assertIn("methodPacket(slot, messageType", body)

    def test_audio_validate_observer_is_disabled_by_default_and_uses_existing_span_shape(self):
        native = (ROOT / "tests/NativeGcObserver.c").read_text(encoding="utf-8-sig")
        managed = (ROOT / "tests/RealPlayNativeGc.cs").read_text(encoding="utf-8-sig")
        self.assertIn('audioValidate = projectileNet && packetTypes && Environment.GetEnvironmentVariable("ETGM_NATIVE_AUDIO_VALIDATE") == "1"', managed)
        self.assertIn('"EtgMultiplayer.AuthoredAudioDeliveryInbox" : "EtgMultiplayer.AuthoredAudioDeliveryWire"', managed)
        self.assertIn('audioInbox ? "Receive" : "Validate"', managed)
        self.assertIn("Scope13Begin(byte[] __0) { PacketScopeBegin(13, __0); }", managed)
        self.assertIn("Scope13End(Exception __exception) { return ScopeEnd(13, __exception); }", managed)
        callback = native.split("static void __cdecl record_gc", 1)[1].split("__declspec(dllexport)", 1)[0]
        self.assertNotIn("read_used", callback)


if __name__ == "__main__":
    unittest.main()
