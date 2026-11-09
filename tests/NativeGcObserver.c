#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>
#include <wchar.h>

typedef void (__cdecl *GcCallback)(void *, int, int);
typedef void (__cdecl *InstallProfiler)(void *, void *);
typedef void (__cdecl *InstallGc)(GcCallback, void *);
typedef void (__cdecl *SetEvents)(void *, int);
typedef int64_t (__cdecl *ReadHeap)(void);
typedef void (__cdecl *AllocCallback)(void *, void *, void *);
typedef void (__cdecl *InstallAlloc)(AllocCallback);
typedef unsigned int (__cdecl *ReadObjectSize)(void *);
typedef void *(__cdecl *ReadRuntimePointer)(void);
typedef void *(__cdecl *FindRuntimeClass)(void *, const char *, const char *);
typedef void *(__cdecl *NewRuntimeArray)(void *, void *, uintptr_t);
typedef int (__cdecl *ReadProfilerEvents)(void);

typedef struct {
    int64_t ticks;
    int event_kind;
    int generation;
    DWORD thread_id;
    int active_scopes;
} GcEvent;

typedef struct {
    int64_t sample_start_ticks;
    int64_t sample_end_ticks;
    int64_t kernel_100ns;
    int64_t user_100ns;
    int valid;
} GcCpuTime;

typedef struct {
    int64_t ticks;
    int64_t sample_end_ticks;
    int64_t source_ticks;
    int64_t used_bytes;
    int64_t capacity_bytes;
    int scope;
    int frame;
    DWORD thread_id;
    int camera_id;
} FrameMark;

typedef struct {
    int64_t sample_start_ticks;
    int64_t start_ticks;
    int64_t end_ticks;
    int64_t sample_end_ticks;
    int64_t used_start;
    int64_t used_end;
    int scope;
    int frame;
    DWORD thread_id;
    int fault;
    int message_type;
    int packet_bytes;
} MethodSpan;

enum { EventCapacity = 8192, MarkCapacity = 262144, ScopeCount = 14, MethodSpanCapacity = 131072 };
static GcEvent events[EventCapacity];
static GcCpuTime cpu_times[EventCapacity];
static FrameMark marks[MarkCapacity];
static MethodSpan method_spans[MethodSpanCapacity];
static volatile LONG event_count;
static volatile LONG mark_count;
static volatile LONG capturing;
static SetEvents set_events;
static ReadHeap read_used, read_capacity;
static int profiler_token;
static int64_t scope_calls[ScopeCount];
static __declspec(thread) int active_scopes;
static __declspec(thread) MethodSpan method_starts[ScopeCount];
static volatile LONG method_span_count;
static int method_trace_enabled;
static int thread_cpu_enabled;

static void __cdecl record_gc(void *profiler, int event_kind, int generation)
{
    LARGE_INTEGER clock;
    int64_t event_ticks;
    LONG index;
    (void)profiler;
    if (!capturing) return;
    QueryPerformanceCounter(&clock);
    event_ticks = clock.QuadPart;
    index = InterlockedIncrement(&event_count) - 1;
    if (index >= EventCapacity) return;
    events[index].event_kind = event_kind;
    events[index].generation = generation;
    events[index].thread_id = GetCurrentThreadId();
    events[index].active_scopes = active_scopes;
    if (thread_cpu_enabled) {
        FILETIME creation, exit_time, kernel, user;
        QueryPerformanceCounter(&clock);
        cpu_times[index].sample_start_ticks = clock.QuadPart;
        cpu_times[index].valid = GetThreadTimes(GetCurrentThread(), &creation, &exit_time, &kernel, &user) != 0;
        if (cpu_times[index].valid) {
            cpu_times[index].kernel_100ns = (int64_t)(((uint64_t)kernel.dwHighDateTime << 32) | kernel.dwLowDateTime);
            cpu_times[index].user_100ns = (int64_t)(((uint64_t)user.dwHighDateTime << 32) | user.dwLowDateTime);
        }
        QueryPerformanceCounter(&clock);
        cpu_times[index].sample_end_ticks = clock.QuadPart;
    }
    InterlockedExchange64(&events[index].ticks, event_ticks);
}

__declspec(dllexport) void __cdecl etgm_gc_thread_cpu(int enabled) { thread_cpu_enabled = enabled; }

__declspec(dllexport) int __cdecl etgm_gc_cpu_at(int index, GcCpuTime *sample)
{
    if (index < 0 || index >= event_count || index >= EventCapacity || !events[index].ticks) return 0;
    *sample = cpu_times[index];
    return 1;
}

__declspec(dllexport) int __cdecl etgm_gc_install(void)
{
    HMODULE mono = GetModuleHandleW(L"mono.dll");
    InstallProfiler install_profiler;
    InstallGc install_gc;
    if (!mono) return 0;
    install_profiler = (InstallProfiler)GetProcAddress(mono, "mono_profiler_install");
    install_gc = (InstallGc)GetProcAddress(mono, "mono_profiler_install_gc");
    set_events = (SetEvents)GetProcAddress(mono, "mono_profiler_set_profiler_events");
    read_used = (ReadHeap)GetProcAddress(mono, "mono_gc_get_used_size");
    read_capacity = (ReadHeap)GetProcAddress(mono, "mono_gc_get_heap_size");
    if (!install_profiler || !install_gc || !set_events || !read_used || !read_capacity) return 0;
    install_profiler(&profiler_token, NULL);
    install_gc(record_gc, NULL);
    set_events(&profiler_token, 0);
    return 1;
}

__declspec(dllexport) void __cdecl etgm_gc_begin(void)
{
    int slot;
    event_count = 0;
    mark_count = 0;
    method_span_count = 0;
    if (thread_cpu_enabled) memset(cpu_times, 0, sizeof(cpu_times));
    memset(method_starts, 0, sizeof(method_starts));
    active_scopes = 0;
    for (slot = 0; slot < ScopeCount; slot++) scope_calls[slot] = 0;
    capturing = 1;
    set_events(&profiler_token, 1 << 8);
}

__declspec(dllexport) void __cdecl etgm_gc_end(void)
{
    set_events(&profiler_token, 0);
    capturing = 0;
}

__declspec(dllexport) void __cdecl etgm_gc_mark(int scope, int frame, int64_t source_ticks, int camera_id)
{
    LARGE_INTEGER clock;
    LONG index;
    FrameMark *mark;
    if (!capturing) return;
    index = InterlockedIncrement(&mark_count) - 1;
    if (index >= MarkCapacity) return;
    mark = &marks[index];
    QueryPerformanceCounter(&clock);
    mark->ticks = clock.QuadPart;
    mark->source_ticks = source_ticks;
    mark->used_bytes = read_used();
    mark->capacity_bytes = read_capacity();
    mark->scope = scope;
    mark->frame = frame;
    mark->thread_id = GetCurrentThreadId();
    mark->camera_id = camera_id;
    QueryPerformanceCounter(&clock);
    InterlockedExchange64(&mark->sample_end_ticks, clock.QuadPart);
}

__declspec(dllexport) void __cdecl etgm_gc_scope_begin(int slot)
{
    if (!capturing) return;
    active_scopes |= 1 << slot;
    InterlockedIncrement64(&scope_calls[slot]);
}

__declspec(dllexport) void __cdecl etgm_gc_scope_end(int slot)
{
    active_scopes &= ~(1 << slot);
}

__declspec(dllexport) int64_t __cdecl etgm_gc_scope_calls(int slot)
{
    return scope_calls[slot];
}

__declspec(dllexport) void __cdecl etgm_gc_method_trace(int enabled)
{
    method_trace_enabled = enabled;
}

__declspec(dllexport) void __cdecl etgm_gc_method_begin(int slot, int frame)
{
    LARGE_INTEGER clock;
    MethodSpan *span;
    if (!capturing || !method_trace_enabled) return;
    span = &method_starts[slot];
    QueryPerformanceCounter(&clock);
    span->sample_start_ticks = clock.QuadPart;
    span->used_start = read_used();
    span->scope = slot;
    span->frame = frame;
    span->thread_id = GetCurrentThreadId();
    span->message_type = -1;
    span->packet_bytes = 0;
    QueryPerformanceCounter(&clock);
    span->start_ticks = clock.QuadPart;
}

__declspec(dllexport) void __cdecl etgm_gc_method_packet(int slot, int message_type, int packet_bytes)
{
    if (!capturing || !method_trace_enabled) return;
    method_starts[slot].message_type = message_type;
    method_starts[slot].packet_bytes = packet_bytes;
}

__declspec(dllexport) void __cdecl etgm_gc_method_end(int slot, int fault)
{
    LARGE_INTEGER clock;
    MethodSpan span;
    LONG index;
    if (!capturing || !method_trace_enabled) return;
    span = method_starts[slot];
    QueryPerformanceCounter(&clock);
    span.end_ticks = clock.QuadPart;
    span.used_end = read_used();
    span.fault = fault;
    QueryPerformanceCounter(&clock);
    span.sample_end_ticks = clock.QuadPart;
    index = InterlockedIncrement(&method_span_count) - 1;
    if (index < MethodSpanCapacity) method_spans[index] = span;
}

__declspec(dllexport) int __cdecl etgm_gc_method_count(void) { return method_span_count; }

__declspec(dllexport) int __cdecl etgm_gc_method_at(int index, MethodSpan *span)
{
    if (index < 0 || index >= method_span_count || index >= MethodSpanCapacity) return 0;
    *span = method_spans[index];
    return 1;
}

__declspec(dllexport) int __cdecl etgm_gc_event_count(void) { return event_count; }
__declspec(dllexport) int __cdecl etgm_gc_mark_count(void) { return mark_count; }
__declspec(dllexport) int64_t __cdecl etgm_gc_clock_frequency(void)
{
    LARGE_INTEGER frequency;
    QueryPerformanceFrequency(&frequency);
    return frequency.QuadPart;
}

__declspec(dllexport) int __cdecl etgm_gc_event_at(int index, GcEvent *event)
{
    if (index < 0 || index >= event_count || index >= EventCapacity || !events[index].ticks) return 0;
    *event = events[index];
    return 1;
}

__declspec(dllexport) int __cdecl etgm_gc_mark_at(int index, FrameMark *mark)
{
    if (index < 0 || index >= mark_count || index >= MarkCapacity || !marks[index].sample_end_ticks) return 0;
    *mark = marks[index];
    return 1;
}

typedef struct {
    int phase;
    unsigned int size;
} AllocSample;

enum { AllocSampleCapacity = 64 };
static AllocSample alloc_samples[AllocSampleCapacity];
static volatile LONG alloc_sample_count;
static volatile LONG64 alloc_main_count, alloc_other_count, alloc_main_bytes, alloc_other_bytes;
static DWORD alloc_main_thread;
static int alloc_profiler_token, alloc_phase;
static volatile LONG alloc_capturing;
static ReadObjectSize alloc_object_size;
static ReadRuntimePointer alloc_domain;
static FindRuntimeClass alloc_find_class;
static NewRuntimeArray alloc_new_array;
static void *alloc_corlib;
static ReadProfilerEvents alloc_events;

static void __cdecl record_allocation(void *profiler, void *object, void *klass)
{
    unsigned int size;
    LONG index;
    (void)profiler;
    (void)klass;
    if (!alloc_capturing) return;
    size = alloc_object_size(object);
    if (GetCurrentThreadId() != alloc_main_thread) {
        InterlockedIncrement64(&alloc_other_count);
        InterlockedExchangeAdd64(&alloc_other_bytes, size);
        return;
    }
    InterlockedIncrement64(&alloc_main_count);
    InterlockedExchangeAdd64(&alloc_main_bytes, size);
    index = InterlockedIncrement(&alloc_sample_count) - 1;
    if (index < AllocSampleCapacity) {
        alloc_samples[index].phase = alloc_phase;
        alloc_samples[index].size = size;
    }
}

__declspec(dllexport) int __cdecl etgm_alloc_install(void)
{
    HMODULE mono = GetModuleHandleW(L"mono.dll");
    InstallProfiler install = (InstallProfiler)GetProcAddress(mono, "mono_profiler_install");
    InstallAlloc install_alloc = (InstallAlloc)GetProcAddress(mono, "mono_profiler_install_allocation");
    ReadRuntimePointer corlib = (ReadRuntimePointer)GetProcAddress(mono, "mono_get_corlib");
    alloc_object_size = (ReadObjectSize)GetProcAddress(mono, "mono_object_get_size");
    alloc_domain = (ReadRuntimePointer)GetProcAddress(mono, "mono_domain_get");
    alloc_find_class = (FindRuntimeClass)GetProcAddress(mono, "mono_class_from_name");
    alloc_new_array = (NewRuntimeArray)GetProcAddress(mono, "mono_array_new");
    alloc_events = (ReadProfilerEvents)GetProcAddress(mono, "mono_profiler_get_events");
    if (!install || !install_alloc || !corlib || !alloc_object_size || !alloc_domain || !alloc_find_class || !alloc_new_array || !alloc_events) return 0;
    alloc_corlib = corlib();
    alloc_main_thread = GetCurrentThreadId();
    install(&alloc_profiler_token, NULL);
    install_alloc(record_allocation);
    return 1;
}

__declspec(dllexport) void __cdecl etgm_alloc_begin(void)
{
    alloc_sample_count = 0;
    alloc_main_count = alloc_other_count = alloc_main_bytes = alloc_other_bytes = 0;
    alloc_phase = 0;
    alloc_capturing = 1;
    set_events(&alloc_profiler_token, 1 << 7);
}

__declspec(dllexport) void __cdecl etgm_alloc_phase(int phase) { alloc_phase = phase; }
__declspec(dllexport) int __cdecl etgm_alloc_flags(void) { return alloc_events(); }

__declspec(dllexport) unsigned int __cdecl etgm_alloc_native_array(int length)
{
    void *klass = alloc_find_class(alloc_corlib, "System", "Byte");
    void *array = alloc_new_array(alloc_domain(), klass, (uintptr_t)length);
    return alloc_object_size(array);
}

__declspec(dllexport) void __cdecl etgm_alloc_end(void)
{
    set_events(&alloc_profiler_token, 0);
    alloc_capturing = 0;
}

__declspec(dllexport) int __cdecl etgm_alloc_sample_count(void) { return alloc_sample_count; }
__declspec(dllexport) int __cdecl etgm_alloc_sample_at(int index, AllocSample *sample)
{
    if (index < 0 || index >= alloc_sample_count || index >= AllocSampleCapacity) return 0;
    *sample = alloc_samples[index];
    return 1;
}

__declspec(dllexport) int64_t __cdecl etgm_alloc_counter(int index)
{
    switch (index) {
        case 0: return alloc_main_count;
        case 1: return alloc_main_bytes;
        case 2: return alloc_other_count;
        case 3: return alloc_other_bytes;
        default: return 0;
    }
}

typedef void (__cdecl *ObjectCallback)(void **, int, void *);
typedef void (__cdecl *WorldCallback)(void);
typedef void *(__cdecl *LivenessBegin)(void *, unsigned int, ObjectCallback, void *, WorldCallback, WorldCallback);
typedef void (__cdecl *LivenessAction)(void *);
typedef void *(__cdecl *ObjectClass)(void *);
typedef unsigned int (__cdecl *ObjectSize)(void *);
typedef const char *(__cdecl *ClassText)(void *);
typedef void *(__cdecl *HandleTarget)(unsigned int);

typedef struct {
    void *klass;
    int64_t objects;
    int64_t bytes;
} ClassInventory;

enum { HeapObjectCapacity = 2097152, HeapClassCapacity = 32768 };
static void **heap_objects;
static ClassInventory *heap_classes;
static int heap_object_count, heap_dropped_objects, heap_dropped_classes, heap_world_restarts;

static void __cdecl heap_world_started(void) { heap_world_restarts++; }
static void __cdecl heap_world_stopped(void) {}

static void __cdecl record_heap_objects(void **objects, int count, void *user_data)
{
    int index;
    (void)user_data;
    for (index = 0; index < count; index++) {
        if (heap_object_count < HeapObjectCapacity) heap_objects[heap_object_count++] = objects[index];
        else heap_dropped_objects++;
    }
}

__declspec(dllexport) int __cdecl etgm_gc_heap_inventory(const wchar_t *path, unsigned int sentinel_handle)
{
    HMODULE mono = GetModuleHandleW(L"mono.dll");
    LivenessBegin begin = (LivenessBegin)GetProcAddress(mono, "mono_unity_liveness_calculation_begin");
    LivenessAction from_statics = (LivenessAction)GetProcAddress(mono, "mono_unity_liveness_calculation_from_statics");
    LivenessAction finalize = (LivenessAction)GetProcAddress(mono, "mono_unity_liveness_finalize");
    LivenessAction start_world = (LivenessAction)GetProcAddress(mono, "mono_unity_liveness_start_gc_world");
    LivenessAction free_state = (LivenessAction)GetProcAddress(mono, "mono_unity_liveness_free_struct");
    ObjectClass object_class = (ObjectClass)GetProcAddress(mono, "mono_object_get_class");
    ObjectSize object_size = (ObjectSize)GetProcAddress(mono, "mono_object_get_size");
    ClassText class_name = (ClassText)GetProcAddress(mono, "mono_class_get_name");
    ClassText class_namespace = (ClassText)GetProcAddress(mono, "mono_class_get_namespace");
    HandleTarget handle_target = (HandleTarget)GetProcAddress(mono, "mono_gchandle_get_target");
    LARGE_INTEGER clock;
    int64_t begin_ticks, end_ticks, used_before, used_after, capacity_before, capacity_after;
    int64_t typed_bytes = 0, sentinel_objects = 0;
    void *state, *sentinel_class;
    void *storage;
    int index, world_restarts;
    FILE *writer;
    if (!begin || !from_statics || !finalize || !start_world || !free_state || !object_class || !object_size
        || !class_name || !class_namespace || !handle_target) return 0;
    sentinel_class = object_class(handle_target(sentinel_handle));
    heap_object_count = heap_dropped_objects = heap_dropped_classes = heap_world_restarts = 0;
    storage = VirtualAlloc(NULL, HeapObjectCapacity * sizeof(void *) + HeapClassCapacity * sizeof(ClassInventory),
        MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    if (!storage) return -1;
    heap_objects = (void **)storage;
    heap_classes = (ClassInventory *)(heap_objects + HeapObjectCapacity);
    used_before = read_used();
    capacity_before = read_capacity();
    QueryPerformanceCounter(&clock);
    begin_ticks = clock.QuadPart;
    state = begin(NULL, HeapObjectCapacity / 4, record_heap_objects, NULL, heap_world_started, heap_world_stopped);
    from_statics(state);
    finalize(state);
    for (index = 0; index < heap_object_count; index++) {
        void *klass = object_class(heap_objects[index]);
        unsigned int slot = (unsigned int)(((uintptr_t)klass >> 4) & (HeapClassCapacity - 1));
        unsigned int attempts = 0;
        while (heap_classes[slot].klass && heap_classes[slot].klass != klass && attempts < HeapClassCapacity) {
            slot = (slot + 1) & (HeapClassCapacity - 1);
            attempts++;
        }
        if (attempts == HeapClassCapacity) heap_dropped_classes++;
        else {
            int64_t bytes = object_size(heap_objects[index]);
            heap_classes[slot].klass = klass;
            heap_classes[slot].objects++;
            heap_classes[slot].bytes += bytes;
            typed_bytes += bytes;
            if (klass == sentinel_class) sentinel_objects++;
        }
    }
    world_restarts = heap_world_restarts;
    start_world(state);
    free_state(state);
    QueryPerformanceCounter(&clock);
    end_ticks = clock.QuadPart;
    used_after = read_used();
    capacity_after = read_capacity();
    memset(heap_objects, 0, HeapObjectCapacity * sizeof(void *));
    _wfopen_s(&writer, path, L"wb");
    if (writer) {
        fprintf(writer, "namespace\tclass\tclassAddress\tobjects\tobjectBytes\n");
        for (index = 0; index < HeapClassCapacity; index++)
            if (heap_classes[index].klass)
                fprintf(writer, "%s\t%s\t%llu\t%lld\t%lld\n", class_namespace(heap_classes[index].klass),
                    class_name(heap_classes[index].klass), (unsigned long long)(uintptr_t)heap_classes[index].klass,
                    (long long)heap_classes[index].objects, (long long)heap_classes[index].bytes);
        if (fclose(writer) != 0) writer = NULL;
    }
    VirtualFree(storage, 0, MEM_RELEASE);
    heap_objects = NULL;
    heap_classes = NULL;
    if (!writer) return -1;
    {
        wchar_t status_path[32768];
        if (swprintf(status_path, 32768, L"%ls.status.tsv", path) < 0) return -1;
        _wfopen_s(&writer, status_path, L"wb");
        if (!writer) return -1;
        fprintf(writer, "beginTicks\tendTicks\tusedBefore\tusedAfter\tcapacityBefore\tcapacityAfter\tobjects\tobjectBytes\tdroppedObjects\tdroppedClasses\tworldRestarts\tsentinelObjects\n");
        fprintf(writer, "%lld\t%lld\t%lld\t%lld\t%lld\t%lld\t%d\t%lld\t%d\t%d\t%d\t%lld\n",
            (long long)begin_ticks, (long long)end_ticks, (long long)used_before, (long long)used_after,
            (long long)capacity_before, (long long)capacity_after, heap_object_count, (long long)typed_bytes,
            heap_dropped_objects, heap_dropped_classes, world_restarts, (long long)sentinel_objects);
        if (fclose(writer) != 0) return -1;
    }
    return 1;
}

typedef struct {
    uint32_t offset, type_index;
    const char *name;
    int is_static;
} SnapshotField;

typedef struct {
    int flags;
    SnapshotField *fields;
    uint32_t field_count, statics_size;
    uint8_t *statics;
    uint32_t base_or_element_index;
    const char *name, *assembly_name;
    uint64_t class_address;
    uint32_t size;
} SnapshotType;

typedef struct {
    uint64_t address;
    uint32_t size;
    uint8_t *bytes;
} SnapshotSection;

typedef struct { uint32_t count; SnapshotSection *sections; } SnapshotSections;
typedef struct { uint32_t count; SnapshotType *types; } SnapshotTypes;
typedef struct { uint32_t count; uint64_t *addresses; } SnapshotHandles;
typedef struct { uint32_t pointer_size, object_header, array_header, array_bounds_offset, array_length_offset, granularity; } SnapshotRuntime;
typedef struct {
    SnapshotSections heap, stacks;
    SnapshotTypes metadata;
    SnapshotHandles handles;
    SnapshotRuntime runtime;
    void *additional;
} HeapSnapshot;

typedef HeapSnapshot *(__cdecl *CaptureSnapshot)(void);
typedef void (__cdecl *FreeSnapshot)(HeapSnapshot *);
typedef int (__cdecl *ArrayElementSize)(void *);

static void write_snapshot_text(FILE *writer, const char *text)
{
    uint32_t length = text ? (uint32_t)strlen(text) : 0;
    fwrite(&length, sizeof(length), 1, writer);
    if (length) fwrite(text, 1, length, writer);
}

__declspec(dllexport) int __cdecl etgm_gc_heap_snapshot(const wchar_t *path, unsigned int array_handle, unsigned int string_handle)
{
    HMODULE mono = GetModuleHandleW(L"mono.dll");
    CaptureSnapshot capture = (CaptureSnapshot)GetProcAddress(mono, "mono_unity_capture_memory_snapshot");
    FreeSnapshot release = (FreeSnapshot)GetProcAddress(mono, "mono_unity_free_captured_memory_snapshot");
    ArrayElementSize element_size = (ArrayElementSize)GetProcAddress(mono, "mono_array_element_size");
    HandleTarget handle_target = (HandleTarget)GetProcAddress(mono, "mono_gchandle_get_target");
    ObjectSize object_size = (ObjectSize)GetProcAddress(mono, "mono_object_get_size");
    HeapSnapshot *snapshot;
    LARGE_INTEGER clock;
    int64_t metrics[6];
    uint64_t sentinels[4];
    uint32_t counts[4], index, field_index;
    int failed;
    FILE *writer;
    if (!capture || !release || !element_size || !handle_target || !object_size) return 0;
    sentinels[0] = (uint64_t)(uintptr_t)handle_target(array_handle);
    sentinels[1] = object_size((void *)(uintptr_t)sentinels[0]);
    sentinels[2] = (uint64_t)(uintptr_t)handle_target(string_handle);
    sentinels[3] = object_size((void *)(uintptr_t)sentinels[2]);
    metrics[0] = read_used();
    metrics[2] = read_capacity();
    QueryPerformanceCounter(&clock);
    metrics[4] = clock.QuadPart;
    snapshot = capture();
    QueryPerformanceCounter(&clock);
    metrics[5] = clock.QuadPart;
    metrics[1] = read_used();
    metrics[3] = read_capacity();
    if (!snapshot) return 0;
    if (snapshot->runtime.pointer_size != 8 || snapshot->runtime.object_header != 16
        || snapshot->runtime.array_header != 32 || snapshot->runtime.array_bounds_offset != 16
        || snapshot->runtime.array_length_offset != 24 || snapshot->runtime.granularity != 16) {
        release(snapshot);
        return -2;
    }
    _wfopen_s(&writer, path, L"wb");
    if (!writer) { release(snapshot); return -1; }
    counts[0] = snapshot->metadata.count;
    counts[1] = snapshot->heap.count;
    counts[2] = snapshot->handles.count;
    counts[3] = snapshot->stacks.count;
    fwrite("ETGMHS01", 1, 8, writer);
    fwrite(&snapshot->runtime, sizeof(snapshot->runtime), 1, writer);
    fwrite(counts, sizeof(counts), 1, writer);
    fwrite(metrics, sizeof(metrics), 1, writer);
    fwrite(sentinels, sizeof(sentinels), 1, writer);
    for (index = 0; index < snapshot->metadata.count; index++) {
        SnapshotType *type = &snapshot->metadata.types[index];
        uint32_t values[6] = { (uint32_t)type->flags, type->size, type->base_or_element_index,
            type->field_count, type->statics_size, (type->flags & 2) ? (uint32_t)element_size((void *)(uintptr_t)type->class_address) : 0 };
        fwrite(values, sizeof(values), 1, writer);
        fwrite(&type->class_address, sizeof(type->class_address), 1, writer);
        write_snapshot_text(writer, type->name);
        write_snapshot_text(writer, type->assembly_name);
        for (field_index = 0; field_index < type->field_count; field_index++) {
            SnapshotField *field = &type->fields[field_index];
            uint32_t fields[3] = { field->offset, field->type_index, (uint32_t)field->is_static };
            fwrite(fields, sizeof(fields), 1, writer);
        }
        if (type->statics_size) fwrite(type->statics, 1, type->statics_size, writer);
    }
    fwrite(snapshot->handles.addresses, sizeof(uint64_t), snapshot->handles.count, writer);
    for (index = 0; index < snapshot->heap.count; index++) {
        SnapshotSection *section = &snapshot->heap.sections[index];
        fwrite(&section->address, sizeof(section->address), 1, writer);
        fwrite(&section->size, sizeof(section->size), 1, writer);
        fwrite(section->bytes, 1, section->size, writer);
    }
    failed = ferror(writer);
    if (fclose(writer) != 0) failed = 1;
    release(snapshot);
    return failed ? -1 : 1;
}
