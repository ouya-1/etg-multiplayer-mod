'use strict';
/*
 * alloc291.js — 旧 Mono 托管分配事件 + 调用栈采集 agent（票 #291 / lane 291-b1 / rev R1）
 * 目标运行时：Unity 2017.4.27 内嵌 mono.dll（SHA256 B94968FF…B50A8, 2,633,160B, x64）；schema etgm-alloc291/1
 *
 * R1（metis plan 审 N1–N5 修订）：
 *  N1 容量：回调内全量计数 + 全量字节 + 按 class 指针聚合；明细事件只抽样（1/sampleEvery）入 ring；
 *          ring 满只丢样本（sampleDropped），全量计数不受影响。
 *  N2 窗：rpc.markWindow(label) 打 window-start/window-end，并在标记处发 agg 快照；site 预算按窗重置（每秒令牌 + 每窗预算）。
 *  N3 账本：profilerBytes 与 entryBytes 分开；active bytes 只取当前轨；两轨永不相加。
 *  N4 自证：probeInstall 要求 created=4/errors=0/callbacksDelta≥4/eventsDelta≥4；posctl 返回 delta（含 sampleDroppedDelta）。
 *  N5 停止：stop() 循环排空 ring，残留计入 residualDropped 并上报。
 *
 * 两条互斥事件轨：profiler（mono_profiler_install_allocation + set_events(0x80)）主轨；
 * entries（11 个导出入口，每线程最外层）兜底。入口 hook 两轨都装：profiler 轨只用其采样栈（t='site'）。
 */

var SCHEMA = 'etgm-alloc291/1';
var MONO_PROFILE_ALLOCATIONS = 0x80;
var PROFILER_LIST_HEAD_RVA = 0x267ca8;   /* mono.dll 全局：profiler 链表头（install_allocation 与分派器共用） */
var PROFILER_NODE_EVENTS_OFF = 0x10;     /* node+0x10 事件掩码 byte（分派器 test byte,0x80） */
var PROFILER_NODE_CALLBACK_OFF = 0xf0;   /* node+0xf0 allocation 回调指针 */

function selfProofOk(objNull, delta) { return !objNull && delta >= 1; }   /* entries5：delta=2 也算成功 */

var ENTRY_NAMES = [
  'mono_object_new_alloc_specific', 'mono_object_new_specific', 'mono_object_new_fast', 'mono_object_new',
  'mono_array_new_specific', 'mono_array_new_full', 'mono_array_new',
  'mono_string_new_size', 'mono_string_new_len', 'mono_string_new_utf16', 'mono_string_new'
];

var EXPORT_NAMES = [
  'mono_pmip', 'mono_object_get_size', 'mono_object_get_class', 'mono_class_get_name', 'mono_class_get_namespace',
  'mono_gc_collect', 'mono_gc_get_used_size', 'mono_get_root_domain', 'mono_thread_attach', 'mono_gc_enable_events',
  'mono_profiler_install', 'mono_profiler_install_allocation', 'mono_profiler_set_events',
  'mono_profiler_get_events',
  'mono_get_corlib', 'mono_class_from_name', 'mono_array_class_get', 'mono_array_new_specific',
  'mono_array_new', 'mono_class_vtable', 'mono_domain_get'
];

var DEFAULTS = {
  moduleNames: ['mono.dll', 'mono-2.0-bdwgc.dll'],
  track: 'profiler',
  ringCapacity: 50000,
  flushMs: 1000,
  aggMs: 5000,
  maxSendBatch: 4000,
  maxFlushChunksPerTick: 8,
  stackDepth: 14,
  sampleEvery: 1024,
  entrySampleEvery: 1024,
  sitePerSecond: 40,
  maxSitesPerWindow: 4000,
  posctlDefaultCount: 200,
  posctlDefaultSize: 1024
};

function createAllocAgent(host, cfgIn) {
  var cfg = {};
  for (var k in DEFAULTS) cfg[k] = DEFAULTS[k];
  if (cfgIn) for (var k2 in cfgIn) if (cfgIn[k2] !== undefined) cfg[k2] = cfgIn[k2];

  var ST = {
    schema: SCHEMA, t0: host.now(), status: 'INIT', module: null,
    exports: {}, missing: [], entryHooks: [], entriesMissing: [],
    track: cfg.track,
    profiler: { installed: false, installCalled: false, flagsSet: false, callbacks: 0, lastErr: null },
    seq: 0, ring: [], ringCount: 0, sampleDropped: 0, residualDropped: 0, sent: 0,
    events: 0, profilerBytes: 0, entryBytes: 0,
    perClassPtr: new Map(),
    perEntry: {}, perEntryOuter: {}, perEntryBytes: {},
    sampleEvents: 0,
    sites: 0, sitesSkipped: 0, siteTokens: cfg.sitePerSecond, siteTokenTs: 0,
    stackResolve: { managed: 0, native: 0, unmapped: 0, pmip: 0, error: 0 },
    classCache: new Map(), classesResolved: 0, classesUnresolved: 0,
    markers: [], window: null, lastAgg: null,
    timers: [], stopped: false, inCallback: false, reentrant: 0,
    threadAttached: false, posctlRuns: 0, config: cfg,
    profilerCallbackRefs: [], profilerNodePtr: null, nodeEventsByte: null, nodeCallbackPtr: null,
    entryListeners: [], allocBuckets: new Map(), allocBucketMs: 100, attachBaseMs: 0,
    allocCounts: 0, allocEntries: {}, selfProof: null,
    gcListeners: [], gcEvents: [], gcCount: 0, gcTotalMs: 0, gcMaxMs: 0, gcSelfProof: null, gcError: null
  };

  function send(o) { try { host.send(o); } catch (e) { } }
  function nowMs() { return host.now() - ST.t0; }
  function curTid() { try { return host.tid(); } catch (e) { return -1; } }
  function ptrStr(p) { try { return p.toString(); } catch (e) { return 'ptr?'; } }

  function findExport(mod, name) {
    var p = null;
    try { if (mod && typeof mod.getExportByName === 'function') { p = mod.getExportByName(name); if (p) return p; } } catch (e) { }
    try { if (host.Module && typeof host.Module.getGlobalExportByName === 'function') { p = host.Module.getGlobalExportByName(name); if (p) return p; } } catch (e) { }
    try { if (host.Module && typeof host.Module.getExportByName === 'function') { p = host.Module.getExportByName(mod.name, name); if (p) return p; } } catch (e) { }
    try { if (host.Module && typeof host.Module.findExportByName === 'function') { p = host.Module.findExportByName(mod.name, name); if (p) return p; } } catch (e) { }
    return null;
  }

  function resolveModule() {
    for (var i = 0; i < cfg.moduleNames.length; i++) {
      try { var m = host.Process.getModuleByName(cfg.moduleNames[i]); if (m) return m; } catch (e) { }
    }
    return null;
  }

  function nativeFn(addr, ret, args) {
    if (!addr) return null;
    try { return new host.NativeFunction(addr, ret, args); } catch (e) { return null; }
  }

  function setup() {
    var mod = resolveModule();
    if (!mod) {
      ST.status = 'BLOCKED(NO-MONO-MODULE)';
      send({ t: 'status', code: ST.status, schema: SCHEMA, searched: cfg.moduleNames });
      return false;
    }
    ST.module = { name: mod.name, base: ptrStr(mod.base), size: mod.size };
    var fn = {};
    for (var i = 0; i < EXPORT_NAMES.length; i++) {
      var n = EXPORT_NAMES[i];
      var a = findExport(mod, n);
      if (a) ST.exports[n] = true; else { ST.exports[n] = false; ST.missing.push(n); }
      fn[n] = a;
    }
    ST.raw = {
      pmip: nativeFn(fn.mono_pmip, 'pointer', ['pointer']),
      objectGetSize: nativeFn(fn.mono_object_get_size, 'uint32', ['pointer']),
      objectGetClass: nativeFn(fn.mono_object_get_class, 'pointer', ['pointer']),
      classGetName: nativeFn(fn.mono_class_get_name, 'pointer', ['pointer']),
      classGetNamespace: nativeFn(fn.mono_class_get_namespace, 'pointer', ['pointer']),
      gcCollect: nativeFn(fn.mono_gc_collect, 'void', ['int']),
      getRootDomain: nativeFn(fn.mono_get_root_domain, 'pointer', []),
      threadAttach: nativeFn(fn.mono_thread_attach, 'pointer', ['pointer']),
      gcUsedSize: nativeFn(fn.mono_gc_get_used_size, 'uint64', []),
      profilerInstall: nativeFn(fn.mono_profiler_install, 'void', ['pointer', 'pointer']),
      profilerInstallAlloc: nativeFn(fn.mono_profiler_install_allocation, 'void', ['pointer']),
      profilerSetEvents: nativeFn(fn.mono_profiler_set_events, 'void', ['int']),
      profilerGetEvents: nativeFn(fn.mono_profiler_get_events, 'int', []),
      getCorlib: nativeFn(fn.mono_get_corlib, 'pointer', []),
      classFromName: nativeFn(fn.mono_class_from_name, 'pointer', ['pointer', 'pointer', 'pointer']),
      arrayClassGet: nativeFn(fn.mono_array_class_get, 'pointer', ['pointer', 'uint32']),
      /* Frida 无 'uintptr' 类型；size 参数用 'size_t'，实参传 number（H1 修复） */
      arrayNew: nativeFn(fn.mono_array_new, 'pointer', ['pointer', 'pointer', 'size_t']),
      arrayNewSpecific: nativeFn(fn.mono_array_new_specific, 'pointer', ['pointer', 'size_t']),
      classVtable: nativeFn(fn.mono_class_vtable, 'pointer', ['pointer', 'pointer']),
      domainGet: nativeFn(fn.mono_domain_get, 'pointer', [])
    };
    ST.status = 'OBSERVED(MONO)';
    send({ t: 'status', code: ST.status, schema: SCHEMA, module: ST.module, frida: host.version,
      exports: ST.exports, missing: ST.missing });
    return true;
  }

  function ensureThreadAttached() {
    if (ST.threadAttached) return true;
    var raw = ST.raw;
    if (!raw || !raw.getRootDomain || !raw.threadAttach) return false;
    try {
      var dom = raw.getRootDomain();
      if (!dom || dom.isNull()) return false;
      var thr = raw.threadAttach(dom);
      ST.attachRet = (thr && !thr.isNull()) ? ptrStr(thr) : null;
      if (!thr || thr.isNull()) { ST.threadAttached = false; return false; }
      ST.threadAttached = true;
      var domAfter = null;
      try { if (raw.domainGet) domAfter = raw.domainGet(); } catch (e) { }
      ST.domainAfter = (domAfter && !domAfter.isNull()) ? ptrStr(domAfter) : null;
      return true;
    } catch (e) { return false; }
  }

  function labelForClassPtr(clsPtr) {
    if (!clsPtr || clsPtr.isNull()) return 'class:null';
    var key = ptrStr(clsPtr);
    var hit = ST.classCache.get(key);
    if (hit) return hit;
    var label = null;
    try {
      var raw = ST.raw;
      if (raw.classGetName) {
        var nsPtr = raw.classGetNamespace ? raw.classGetNamespace(clsPtr) : null;
        var namePtr = raw.classGetName(clsPtr);
        var ns = (nsPtr && !nsPtr.isNull()) ? nsPtr.readUtf8String() : '';
        var nm = (namePtr && !namePtr.isNull()) ? namePtr.readUtf8String() : ('0x' + key);
        label = ns ? (ns + '.' + nm) : nm;
      }
    } catch (e) { label = null; }
    if (!label) { label = 'class@' + key; ST.classesUnresolved++; } else ST.classesResolved++;
    ST.classCache.set(key, label);
    return label;
  }

  function resolveAddr(addr) {
    var raw = ST.raw;
    try {
      if (raw && raw.pmip) {
        var s = raw.pmip(addr);
        if (s && !s.isNull()) { ST.stackResolve.pmip++; return 'M:' + s.readUtf8String(); }
      }
    } catch (e) { }
    try {
      var d = host.DebugSymbol.fromAddress(addr);
      if (d && d.name) return 'N:' + (d.moduleName || '?') + '!' + d.name;
    } catch (e) { }
    return 'U:0x' + addr.toString(16);
  }

  function captureStack(ctx) {
    var addrs = [];
    try {
      addrs = ctx ? host.Thread.backtrace(ctx, host.Backtracer.ACCURATE, cfg.stackDepth)
        : host.Thread.backtrace(host.Backtracer.ACCURATE, cfg.stackDepth);
    } catch (e) { ST.stackResolve.error++; return ['E:backtrace']; }
    if (!addrs) addrs = [];
    var out = [];
    for (var i = 0; i < addrs.length; i++) {
      var f = resolveAddr(addrs[i]);
      if (f.charAt(0) === 'M') ST.stackResolve.managed++;
      else if (f.charAt(0) === 'N') ST.stackResolve.native++;
      else ST.stackResolve.unmapped++;
      out.push(f);
    }
    return out;
  }

  function siteBudgetOk() {
    var t = nowMs();
    if (t - ST.siteTokenTs >= 1000) { ST.siteTokenTs = t; ST.siteTokens = cfg.sitePerSecond; }
    if (ST.siteTokens <= 0) { ST.sitesSkipped++; return false; }
    if (ST.window && ST.sites >= cfg.maxSitesPerWindow) { ST.sitesSkipped++; return false; }
    ST.siteTokens--;
    return true;
  }

  function pushSample(rec) {
    if (ST.ringCount >= cfg.ringCapacity) { ST.sampleDropped++; return false; }
    ST.ring.push(rec);
    ST.ringCount++;
    ST.sampleEvents++;
    return true;
  }

  function onProfilerAlloc(objPtr) {
    ST.profiler.callbacks++;
    if (ST.inCallback) { ST.reentrant++; return; }
    ST.inCallback = true;
    var raw = ST.raw, size = 0, clsPtr = null;
    try {
      if (raw.objectGetSize) { try { size = raw.objectGetSize(objPtr); } catch (e) { size = -1; } }
      if (raw.objectGetClass) { try { clsPtr = raw.objectGetClass(objPtr); } catch (e) { clsPtr = null; } }
    } finally { ST.inCallback = false; }
    ST.events++;
    if (size > 0) ST.profilerBytes += size;
    var key = clsPtr ? ptrStr(clsPtr) : '0x0';
    var agg = ST.perClassPtr.get(key);
    if (!agg) { agg = { events: 0, bytes: 0 }; ST.perClassPtr.set(key, agg); }
    agg.events++; if (size > 0) agg.bytes += size;
    if (cfg.sampleEvery > 0 && (ST.events % cfg.sampleEvery) === 0) {
      pushSample({ schema: SCHEMA, t: 'ev', seq: ST.seq++, ts: nowMs(), wall: host.now(), tid: curTid(),
        track: 'profiler', entry: 'profiler-alloc', cls: key, size: size });
    }
  }

  function installProfilerTrack() {
    if (ST.track !== 'profiler') { ST.profilerSkipped = 'UNCOVERED(profiler-readback-skipped)'; return true; }
    var raw = ST.raw;
    if (!raw.profilerInstallAlloc || !raw.profilerSetEvents) {
      ST.status = 'UNCOVERED(profiler-exports-missing)';
      send({ t: 'status', code: ST.status, missing: ['mono_profiler_install_allocation', 'mono_profiler_set_events'] });
      return false;
    }
    try {
      if (raw.profilerInstall) {
        /* 旧 Mono legacy profiler 要求非 NULL MonoProfiler*；传 NULL 会被 install_allocation/set_events 静默丢弃。
           struct 由 runtime 内部写字段，应用只持有指针，4096B 零填充足够覆盖。 */
        var profBuf = host.Memory.alloc(4096);
        profBuf.writeByteArray(new Array(4096).fill(0));
        ST.profilerStruct = profBuf;
        raw.profilerInstall(profBuf, host.ptr(0));
        ST.profiler.installCalled = true;
      }
      ST.profilerCb = new host.NativeCallback(function (profPtr, objPtr) {
        try { onProfilerAlloc(objPtr); } catch (e) { ST.profiler.lastErr = String(e); }
      }, 'void', ['pointer', 'pointer']);
      ST.profilerCallbackRefs.push(ST.profilerCb);   /* 显式保活，防被 GC */
      raw.profilerInstallAlloc(ST.profilerCb);
      raw.profilerSetEvents(MONO_PROFILE_ALLOCATIONS);
      ST.profiler.installed = true;
      ST.profiler.flagsSet = true;
      var evFlag = null;
      try { if (raw.profilerGetEvents) evFlag = raw.profilerGetEvents(); } catch (e) { ST.profiler.lastErr = String(e); }
      ST.profiler.eventsFlag = (typeof evFlag === 'number') ? evFlag : null;
      if (ST.profiler.eventsFlag !== MONO_PROFILE_ALLOCATIONS) {
        ST.status = 'BLOCKED(profiler-install-silent)';
        send({ t: 'status', code: ST.status, eventsFlag: ST.profiler.eventsFlag, structNull: false });
        return false;
      }
      /* 节点读回自证：链表头 → node+0x10 事件 byte、node+0xF0 回调指针 */
      try {
        var basePtr = host.ptr(ST.module.base);
        var headSlot = basePtr.add(PROFILER_LIST_HEAD_RVA);
        /* Frida 的 Memory 无 readPointer/readU8/readU64；这些是 NativePointer 方法（Bug1） */
        var node = headSlot.readPointer();
        ST.profilerNodePtr = (node && !node.isNull()) ? ptrStr(node) : null;
        if (node && !node.isNull()) {
          ST.nodeEventsByte = node.add(PROFILER_NODE_EVENTS_OFF).readU8();
          var cbPtr = node.add(PROFILER_NODE_CALLBACK_OFF).readU64();
          ST.nodeCallbackPtr = (cbPtr && !cbPtr.isNull()) ? ptrStr(cbPtr) : null;
        }
      } catch (e) { ST.profiler.lastErr = 'readback: ' + String(e); }
      if (ST.nodeEventsByte !== MONO_PROFILE_ALLOCATIONS || !ST.nodeCallbackPtr) {
        ST.status = 'BLOCKED(profiler-node-readback-failed)';
        send({ t: 'status', code: ST.status, nodePtr: ST.profilerNodePtr,
          nodeEventsByte: ST.nodeEventsByte, nodeCallbackPtr: ST.nodeCallbackPtr,
          callbackRefs: ST.profilerCallbackRefs.length });
        return false;
      }
      return true;
    } catch (e) {
      ST.profiler.lastErr = String(e);
      ST.status = 'BLOCKED(profiler-install-failed)';
      send({ t: 'status', code: ST.status, error: String(e) });
      return false;
    }
  }

  function disableProfilerTrack() {
    try { if (ST.raw && ST.raw.profilerSetEvents) ST.raw.profilerSetEvents(0); } catch (e) { }
    ST.profiler.flagsSet = false;
  }

  function installEntryHooks() {
    var mod = resolveModule();
    if (!mod) return 0;
    var depthByTid = {};
    var attached = 0;
    ENTRY_NAMES.forEach(function (name) {
      var addr = findExport(mod, name);
      if (!addr) { ST.entriesMissing.push(name); return; }
      ST.perEntry[name] = 0; ST.perEntryOuter[name] = 0; ST.perEntryBytes[name] = 0;
      try {
        var listener = host.Interceptor.attach(addr, {
          onEnter: function (args) {
            if (ST.inSelfProof) return;
            if (name === 'mono_array_new_specific' && args && args[0]) { try { ST.lastVtable = args[0]; } catch (e) { } }
            ST.perEntry[name]++;
            var tid = curTid();
            var d = (depthByTid[tid] || 0) + 1;
            depthByTid[tid] = d;
            this._d = d; this._tid = tid;
            if (d !== 1) return;
            ST.perEntryOuter[name]++;
            this._site = siteBudgetOk();
            this._evSample = (cfg.entrySampleEvery > 0) && (ST.perEntryOuter[name] % cfg.entrySampleEvery === 0);
          },
          onLeave: function (retval) {
            if (ST.inSelfProof) return;
            var tid = this._tid;
            depthByTid[tid] = (depthByTid[tid] || 1) - 1;
            if (this._d !== 1) return;
            var raw = ST.raw, size = 0;
            try { if (raw.objectGetSize && retval && !retval.isNull()) size = raw.objectGetSize(retval); } catch (e) { size = -1; }
            if (size > 0) ST.perEntryBytes[name] += size;
            if (this._site) {
              ST.sites++;
              send({ t: 'site', schema: SCHEMA, ts: nowMs(), wall: host.now(), tid: tid, entry: name,
                size: size, window: ST.window ? ST.window.label : null, stack: captureStack(this.context) });
            }
            if (ST.track !== 'entries') return;
            ST.events++;
            if (size > 0) ST.entryBytes += size;
            if (this._evSample) {
              pushSample({ schema: SCHEMA, t: 'ev', seq: ST.seq++, ts: nowMs(), wall: host.now(), tid: tid,
                track: 'entries', entry: name, cls: 'entry:' + name, size: size });
            }
          }
        });
        ST.entryListeners.push(listener);
        ST.entryHooks.push(name);
        attached++;
      } catch (e) { ST.entriesMissing.push(name + ':attach-error'); }
    });
    return attached;
  }

  function countAllocBucket(entry, bytes) {
    var ts = nowMs();
    var idx = Math.floor((ts - ST.attachBaseMs) / ST.allocBucketMs);
    var b = ST.allocBuckets.get(idx);
    if (!b) { b = { count: 0, bytes: 0, bytesKnown: true }; ST.allocBuckets.set(idx, b); }
    b.count++; ST.allocCounts++;
    ST.allocEntries[entry] = (ST.allocEntries[entry] || 0) + 1;
    if (bytes === null || bytes === undefined || bytes < 0) b.bytesKnown = false;
    else b.bytes += bytes;
    return idx;
  }

  function allocBucketRows() {
    var keys = Array.from(ST.allocBuckets.keys()).sort(function (a, b) { return a - b; });
    var rows = [];
    keys.forEach(function (k) {
      var b = ST.allocBuckets.get(k);
      rows.push({ bucketIndex: k, bucketStartMs: k * ST.allocBucketMs, bucketEndMs: (k + 1) * ST.allocBucketMs,
        count: b.count, bytes: b.bytesKnown ? b.bytes : null });
    });
    return rows;
  }

  var ALLOC_ENTRY_NAMES = ['mono_array_new', 'mono_array_new_specific', 'mono_array_new_1', 'mono_gc_alloc'];
  function installAllocEntryHooks() {
    var mod = resolveModule();
    if (!mod) return 0;
    var attached = 0;
    ALLOC_ENTRY_NAMES.forEach(function (name) {
      var addr = findExport(mod, name);
      if (!addr) { ST.entriesMissing.push('alloc:' + name); return; }
      ST.allocEntries[name] = 0;
      try {
        var l = host.Interceptor.attach(addr, {
          onEnter: function (args) {
            var bytes = null;
            if (name === 'mono_gc_alloc' && args && args[1]) {
              try { bytes = (typeof args[1].toUInt32 === 'function') ? args[1].toUInt32() : Number(args[1]); } catch (e) { bytes = null; }
            }
            countAllocBucket(name, bytes);
          }
        });
        ST.entryListeners.push(l);
        attached++;
      } catch (e) { ST.entriesMissing.push('alloc:' + name + ':attach-error'); }
    });
    return attached;
  }

  function selfProveEntries() {
    var raw = ST.raw;
    var klass = null;
    try { klass = ensureByteArrayClass(); } catch (e) { }
    var idx = Math.floor((nowMs() - ST.attachBaseMs) / ST.allocBucketMs);
    var before = ST.allocBuckets.get(idx) ? ST.allocBuckets.get(idx).count : 0;
    var obj = null, err = null, via = null;
    ensureThreadAttached();
    ST.inSelfProof = true;
    try {
      if (raw.arrayNew && klass) { obj = raw.arrayNew(raw.domainGet(), klass, 8); via = 'mono_array_new'; }
      else if (raw.arrayNewSpecific && ST.lastVtable) { obj = raw.arrayNewSpecific(ST.lastVtable, 8); via = 'mono_array_new_specific'; }
    } catch (e) { err = String(e); }
    ST.inSelfProof = false;
    var after = ST.allocBuckets.get(idx) ? ST.allocBuckets.get(idx).count : 0;
    var delta = after - before;
    var objNull = !(obj && !obj.isNull());
    ST.selfProof = { attempted: true, via: via, err: err, bucketIndex: idx,
      countBefore: before, countAfter: after, delta: delta, objNull: objNull,
      ok: selfProofOk(objNull, delta) };
    if (!ST.selfProof.ok) ST.status = 'BLOCKED(entry-selfproof-failed)';
    return ST.selfProof;
  }

  function activeEvents() { return ST.events; }
  function activeBytes() { return ST.track === 'profiler' ? ST.profilerBytes : ST.entryBytes; }

  function classLabelForEvent(ev) {
    if (ev.track === 'entries') return ev.cls;
    if (!ev.cls || ev.cls === '0x0') return 'class:null';
    try { return labelForClassPtr(host.ptr(ev.cls)); } catch (e) { return 'class@' + ev.cls; }
  }

  function flush(limitChunks) {
    var chunks = 0;
    var maxChunks = (limitChunks === undefined) ? cfg.maxFlushChunksPerTick : limitChunks;
    while (ST.ringCount > 0 && chunks < maxChunks) {
      var batch = [];
      var n = Math.min(ST.ringCount, cfg.maxSendBatch);
      for (var i = 0; i < n; i++) {
        var ev = ST.ring.shift();
        ST.ringCount--;
        ev.clsName = classLabelForEvent(ev);
        batch.push(ev);
      }
      ST.sent += batch.length;
      send({ t: 'events', schema: SCHEMA, n: batch.length, ev: batch });
      chunks++;
    }
    return { ringCount: ST.ringCount, sent: ST.sent, sampleDropped: ST.sampleDropped };
  }

  function topClasses(limit) {
    var rows = [];
    ST.perClassPtr.forEach(function (v, k) { rows.push([k, v]); });
    rows.sort(function (a, b) { return b[1].bytes - a[1].bytes; });
    rows = rows.slice(0, limit || 30);
    return rows.map(function (r) {
      var label = null;
      try { label = labelForClassPtr(host.ptr(r[0])); } catch (e) { label = 'class@' + r[0]; }
      return { ptr: r[0], label: label, events: r[1].events, bytes: r[1].bytes };
    });
  }

  function snapshot(marker) {
    return {
      t: 'agg', schema: SCHEMA, ts: nowMs(), wall: host.now(), track: ST.track, marker: (marker === undefined ? null : marker),
      eventsTotal: activeEvents(), profilerBytes: ST.profilerBytes, entryBytes: ST.entryBytes, bytesTotal: activeBytes(),
      sent: ST.sent, sampleEvents: ST.sampleEvents, sampleDropped: ST.sampleDropped, residualDropped: ST.residualDropped,
      profilerCallbacks: ST.profiler.callbacks,
      sites: ST.sites, sitesSkipped: ST.sitesSkipped, stackResolve: ST.stackResolve,
      perEntry: ST.perEntry, perEntryOuter: ST.perEntryOuter, perEntryBytes: ST.perEntryBytes,
      classesResolved: ST.classesResolved, classesUnresolved: ST.classesUnresolved,
      window: ST.window ? { label: ST.window.label, startTs: ST.window.startTs, endTs: ST.window.endTs } : null,
      topClasses: topClasses(30)
    };
  }

  function aggregate() { var s = snapshot(null); ST.lastAgg = s; send(s); return s; }

  function markWindow(label) {
    var ts = nowMs();
    if (label === 'window-start') {
      ST.window = { label: label, startTs: ts, endTs: null };
      ST.sites = 0; ST.sitesSkipped = 0; ST.siteTokenTs = 0; ST.siteTokens = cfg.sitePerSecond;
    } else if (label === 'window-end' && ST.window) {
      ST.window.endTs = ts;
    }
    ST.markers.push({ label: label, ts: ts, wall: host.now() });
    send({ t: 'marker', schema: SCHEMA, label: label, ts: ts, wall: host.now() });
    var snap = snapshot(label);
    ST.lastAgg = snap;
    send(snap);
    return snap;
  }

  function startTimers() {
    ST.timers.push(host.setInterval(function () { if (!ST.stopped) { try { flush(); } catch (e) { } } }, cfg.flushMs));
    ST.timers.push(host.setInterval(function () { if (!ST.stopped) { try { aggregate(); } catch (e) { } } }, cfg.aggMs));
  }

  function ensureByteArrayClass() {
    var raw = ST.raw;
    if (ST.byteArrayClass) return ST.byteArrayClass;
    if (!raw.getCorlib || !raw.classFromName || !raw.arrayClassGet) return null;
    try {
      var corlib = raw.getCorlib();
      if (!corlib || corlib.isNull()) return null;
      var byteKlass = raw.classFromName(corlib, host.Memory.allocUtf8String('System'), host.Memory.allocUtf8String('Byte'));
      if (!byteKlass || byteKlass.isNull()) return null;
      var arrKlass = raw.arrayClassGet(byteKlass, 1);
      if (!arrKlass || arrKlass.isNull()) return null;
      ST.byteArrayClass = arrKlass;
      return arrKlass;
    } catch (e) { return null; }
  }

  function allocateByteArray(arrKlass, size) {
    var raw = ST.raw;
    var domain = null, errDomain = null, errArrayNew = null, errSpecific = null;
    try { if (raw.domainGet) domain = raw.domainGet(); } catch (e) { errDomain = String(e); }
    if (!domain || domain.isNull()) {
      try { if (raw.getRootDomain) domain = raw.getRootDomain(); } catch (e) { if (!errDomain) errDomain = String(e); }
    }
    var sz = size;   /* size_t 用 JS number（H1：'uintptr' 非法类型会让整个 NativeFunction 变 null） */
    if (raw.arrayNew && domain && !domain.isNull()) {
      try {
        var o1 = raw.arrayNew(domain, arrKlass, sz);
        if (o1 && !o1.isNull()) return { obj: o1, path: 'mono_array_new(domain,eclass,n)' };
        errArrayNew = 'null-return';
      } catch (e) { errArrayNew = String(e); }
    }
    if (raw.classVtable && raw.arrayNewSpecific && domain && !domain.isNull()) {
      try {
        var vt = raw.classVtable(domain, arrKlass);
        if (vt && !vt.isNull()) {
          var o2 = raw.arrayNewSpecific(vt, sz);
          if (o2 && !o2.isNull()) return { obj: o2, path: 'mono_array_new_specific(vtable,n)' };
          errSpecific = 'null-return';
        } else { errSpecific = 'null-vtable'; }
      } catch (e) { errSpecific = String(e); }
    }
    return { obj: null, path: 'none', reason: 'array-abi-unavailable',
      domainPtr: (domain && !domain.isNull()) ? ptrStr(domain) : null,
      errArrayNew: errArrayNew, errSpecific: errSpecific, errDomain: errDomain };
  }

  function counters() {
    return { events: activeEvents(), bytes: activeBytes(), callbacks: ST.profiler.callbacks, sampleDropped: ST.sampleDropped };
  }

  function posctl(opts) {
    var o = opts || {};
    var count = Math.max(1, Math.min(5000, o.count || cfg.posctlDefaultCount));
    var size = Math.max(1, Math.min(65536, o.size || cfg.posctlDefaultSize));
    var gcMid = !!o.gcMid;
    ST.posctlRuns++;
    var bindings = { arrayNew: !!ST.raw.arrayNew, arrayNewSpecific: !!ST.raw.arrayNewSpecific };
    if (!bindings.arrayNew && !bindings.arrayNewSpecific) {
      return { ok: false, error: 'array-bindings-null', bindings: bindings, attachRet: ST.attachRet || null };
    }
    if (!ensureThreadAttached()) return { ok: false, error: 'thread-attach-failed', attachRet: ST.attachRet || null };
    var arrKlass = ensureByteArrayClass();
    if (!arrKlass) return { ok: false, error: 'posctl-class-unresolved' };
    var before = counters();
    var half = Math.floor(count / 2);
    var made = 0, errs = 0, sizes = {}, gcRan = false, usedPath = null, lastAlloc = null;
    function loop(n) {
      for (var i = 0; i < n; i++) {
        var alloc = allocateByteArray(arrKlass, size);
        lastAlloc = alloc;
        usedPath = alloc.path;
        var obj = alloc.obj;
        if (!obj || obj.isNull()) { errs++; continue; }
        made++;
        var sz = 0;
        try { if (ST.raw.objectGetSize) sz = ST.raw.objectGetSize(obj); } catch (e) { }
        if (sz > 0) sizes[sz] = (sizes[sz] || 0) + 1;
      }
    }
    var usedBefore = gcUsedSize();
    loop(half);
    if (gcMid && ST.raw.gcCollect) { try { ST.raw.gcCollect(2); gcRan = true; } catch (e) { } }
    /* mid 快照：GC 之后立即取，用于 before<=mid<=after 三点单调判定 */
    var mid = counters();
    var usedMid = gcUsedSize();
    loop(count - half);
    flush(64);
    var after = counters();
    var usedAfter = gcUsedSize();
    var uniqueSizes = Object.keys(sizes).map(Number);
    var reported = uniqueSizes.length ? uniqueSizes[0] : 0;
    return {
      ok: made === count && errs === 0 && uniqueSizes.length === 1,
      track: ST.track, allocPath: usedPath,
      allocReason: lastAlloc ? lastAlloc.reason || null : null,
      bindings: bindings, attachRet: ST.attachRet || null, domainAfter: ST.domainAfter || null,
      domainPtr: lastAlloc ? lastAlloc.domainPtr || null : null,
      errArrayNew: lastAlloc ? lastAlloc.errArrayNew || null : null,
      errSpecific: lastAlloc ? lastAlloc.errSpecific || null : null,
      errDomain: lastAlloc ? lastAlloc.errDomain || null : null,
      requested: count, created: made, errors: errs,
      requestedSize: size, sizeFromGetSize: uniqueSizes, headerBytes: reported > size ? reported - size : null,
      eventsDelta: after.events - before.events,
      bytesDelta: after.bytes - before.bytes,
      callbacksDelta: after.callbacks - before.callbacks,
      sampleDroppedDelta: after.sampleDropped - before.sampleDropped,
      gcMidRequested: gcMid, gcRan: gcRan,
      midEvents: mid.events, midBytes: mid.bytes, midCaptured: true,
      gcResetDetected: mid.events < before.events,
      gcUsedSizeBefore: usedBefore, gcUsedSizeMid: usedMid, gcUsedSizeAfter: usedAfter,
      monotonicStrict: mid.events >= before.events && after.events > mid.events
        && mid.bytes >= before.bytes && after.bytes >= mid.bytes,
      totalSampleDropped: ST.sampleDropped, reentrant: ST.reentrant
    };
  }

  function probeInstall() {
    var raw = ST.raw;
    ensureThreadAttached();
    var out = {
      ok: false, module: ST.module, missing: ST.missing,
      profilerInstall: !!(raw && raw.profilerInstall),
      profilerInstallAlloc: !!(raw && raw.profilerInstallAlloc),
      profilerSetEvents: !!(raw && raw.profilerSetEvents),
      installCalled: ST.profiler.installCalled,
      callbacksBefore: ST.profiler.callbacks, threadAttached: ST.threadAttached,
      eventsFlag: (typeof ST.profiler.eventsFlag === 'number') ? ST.profiler.eventsFlag : null,
      structPtr: ST.profilerStruct ? ptrStr(ST.profilerStruct) : null,
      attachRet: ST.attachRet || null, domainAfter: ST.domainAfter || null,
      nodePtr: ST.profilerNodePtr || null, nodeEventsByte: (ST.nodeEventsByte === null ? null : ST.nodeEventsByte),
      nodeCallbackPtr: ST.nodeCallbackPtr || null,
      callbackRefs: ST.profilerCallbackRefs.length,
      bindings: { arrayNew: !!raw.arrayNew, arrayNewSpecific: !!raw.arrayNewSpecific }
    };
    if (!ST.profiler.installed) { out.error = 'profiler-not-installed'; out.verdict = 'BLOCKED(profiler-not-installed)'; return out; }
    var p = posctl({ count: 4, size: 64 });
    out.posctl = p;
    out.callbacksAfter = ST.profiler.callbacks;
    out.callbackFired = ST.profiler.callbacks > out.callbacksBefore;
    out.created4 = p.created === 4;
    out.errors0 = p.errors === 0;
    out.callbacksDelta = p.callbacksDelta;
    out.eventsDelta = p.eventsDelta;
    out.ok = !!(out.callbackFired && out.created4 && out.errors0 && p.callbacksDelta >= 4 && p.eventsDelta >= 4
                && out.eventsFlag === MONO_PROFILE_ALLOCATIONS);
    if (out.ok) out.verdict = 'OBSERVED(profiler-callback-fires)';
    else if (out.eventsFlag !== MONO_PROFILE_ALLOCATIONS) out.verdict = 'BLOCKED(profiler-install-silent)';
    else out.verdict = 'UNCOVERED(profiler-callback-silent)';
    return out;
  }

  function installGcHooks() {
    var mod = resolveModule();
    if (!mod) { ST.gcError = 'no-module'; return 0; }
    var addr = findExport(mod, 'mono_gc_collect');
    if (!addr) { ST.gcError = 'mono_gc_collect-missing'; return 0; }
    try {
      var listener = host.Interceptor.attach(addr, {
        onEnter: function (args) {
          this._start = nowMs();
          this._gen = (args && args[0]) ? args[0].toInt32() : -1;
        },
        onLeave: function () {
          var end = nowMs(), start = (this._start === undefined) ? end : this._start;
          var dur = end - start; if (dur < 0) dur = 0;
          if (ST.gcEvents.length < 20000) {
            ST.gcEvents.push({ t: 'gc', startMs: start, endMs: end, durMs: dur, gen: this._gen });
          }
          ST.gcCount++; ST.gcTotalMs += dur; if (dur > ST.gcMaxMs) ST.gcMaxMs = dur;
          ST.events++;
        }
      });
      ST.gcListeners.push(listener);
      return 1;
    } catch (e) { ST.gcError = String(e); return 0; }
  }

  function selfProveGc() {
    var before = ST.gcCount;
    var r = forceGc(0);
    var after = ST.gcCount;
    var delta = after - before;
    ST.gcSelfProof = { attempted: true, before: before, after: after, delta: delta,
      err: (r && r.ok) ? null : ((r && r.error) || null), ok: !!(r && r.ok) && delta >= 1 };
    if (!ST.gcSelfProof.ok) ST.status = 'BLOCKED(gc-selfproof-failed)';
    return ST.gcSelfProof;
  }

  function forceGc(gen) {
    ensureThreadAttached();
    if (!ST.raw.gcCollect) return { ok: false, error: 'mono_gc_collect-missing' };
    try { var g = (gen === undefined) ? 2 : gen; ST.raw.gcCollect(g); return { ok: true, gen: g }; }
    catch (e) { return { ok: false, error: String(e) }; }
  }

  function gcUsedSize() {
    try { if (ST.raw.gcUsedSize) return ST.raw.gcUsedSize(); } catch (e) { }
    return null;
  }

  function status() {
    return {
      schema: SCHEMA, status: ST.status, track: ST.track, module: ST.module, frida: host.version,
      exports: ST.exports, missing: ST.missing, entryHooks: ST.entryHooks, entriesMissing: ST.entriesMissing,
      profiler: ST.profiler,
      events: activeEvents(), profilerBytes: ST.profilerBytes, entryBytes: ST.entryBytes, bytes: activeBytes(),
      sent: ST.sent, sampleEvents: ST.sampleEvents, sampleDropped: ST.sampleDropped, residualDropped: ST.residualDropped,
      ringCount: ST.ringCount, ringCapacity: cfg.ringCapacity,
      sites: ST.sites, sitesSkipped: ST.sitesSkipped,
      stackResolve: ST.stackResolve, classesResolved: ST.classesResolved, classesUnresolved: ST.classesUnresolved,
      perEntry: ST.perEntry, perEntryOuter: ST.perEntryOuter, perEntryBytes: ST.perEntryBytes,
      window: ST.window, markers: ST.markers, reentrant: ST.reentrant,
      threadAttached: ST.threadAttached, posctlRuns: ST.posctlRuns, stopped: ST.stopped, config: cfg,
      allocCounts: ST.allocCounts, allocEntries: ST.allocEntries, allocBuckets: allocBucketRows(),
      listenerRefs: ST.entryListeners.length, selfProof: ST.selfProof, attachBaseMs: ST.attachBaseMs,
      nodePtr: ST.profilerNodePtr || null, nodeEventsByte: (ST.nodeEventsByte === null ? null : ST.nodeEventsByte),
      nodeCallbackPtr: ST.nodeCallbackPtr || null, callbackRefs: ST.profilerCallbackRefs.length,
      profilerSkipped: ST.profilerSkipped || null, startPayload: ST.startPayload,
      trackSource: ST.trackSource || null, profilerInstallAttempted: ST.profilerInstallAttempted === true,
      gc: { count: ST.gcCount, totalMs: ST.gcTotalMs, maxMs: ST.gcMaxMs,
            listenerRefs: ST.gcListeners.length, selfProof: ST.gcSelfProof, error: ST.gcError || null },
      gcEvents: ST.gcEvents, gcCount: ST.gcCount, gcTotalMs: ST.gcTotalMs, gcMaxMs: ST.gcMaxMs,
      profilerInstalled: ST.profiler.installed === true
    };
  }

  function stop() {
    ST.stopped = true;
    for (var i = 0; i < ST.timers.length; i++) { try { host.clearInterval(ST.timers[i]); } catch (e) { } }
    ST.timers = [];
    try {
      var guard = 0;
      while (ST.ringCount > 0 && guard < 1000) { flush(1); guard++; }
      if (ST.ringCount > 0) { ST.residualDropped += ST.ringCount; ST.ringCount = 0; ST.ring.length = 0; }
    } catch (e) { ST.residualDropped += ST.ringCount; ST.ringCount = 0; ST.ring.length = 0; }
    disableProfilerTrack();
    ST.profilerCallbackRefsFreed = ST.profilerCallbackRefs.length;
    ST.profilerCallbackRefs = [];
    ST.listenerRefsFreed = ST.entryListeners.length;
    ST.gcListenerRefsFreed = ST.gcListeners.length;
    try { host.Interceptor.detachAll(); } catch (e) { }
    ST.entryListeners = [];
    ST.gcListeners = [];
    var s = status();
    s.listenerRefsFreed = ST.listenerRefsFreed;
    send({ t: 'stopped', schema: SCHEMA, status: s });
    return s;
  }

  function start(opts) {
    ST.startPayload = opts || null;
    ST.trackSource = (opts && opts.track) ? 'payload' : 'default';
    if (opts && opts.track) cfg.track = opts.track;
    ST.track = cfg.track;
    ST.profilerInstallAttempted = false;
    if (!setup()) return status();
    ST.attachBaseMs = nowMs();
    if (ST.track === 'gc') {
      /* gc 轨：不装 profiler，也不装 entries 入口钩子 */
      ST.profilerSkipped = 'UNCOVERED(gc-track-no-profiler)';
      installGcHooks();
      selfProveGc();
    } else {
      installEntryHooks();
      if (ST.track === 'entries') {
        ST.profilerSkipped = 'UNCOVERED(profiler-readback-skipped)';
        if (ST.status === 'BLOCKED(profiler-node-readback-failed)' || ST.status === 'BLOCKED(profiler-install-silent)') {
          ST.status = 'INIT';
        }
        installAllocEntryHooks();
        selfProveEntries();
      }
      if (ST.track === 'profiler') {
        ST.profilerInstallAttempted = true;
        var ok = installProfilerTrack();
        if (!ok && ST.status !== 'BLOCKED(profiler-install-silent)'
            && ST.status !== 'BLOCKED(profiler-node-readback-failed)') {
          ST.track = 'entries'; ST.status = 'UNCOVERED(profiler-track-unavailable)';
        }
      }
    }
    startTimers();
    if (ST.status === 'OBSERVED(MONO)') ST.status = 'HOOKS-READY';
    send({ t: 'ready', schema: SCHEMA, status: ST.status, track: ST.track, entryHooks: ST.entryHooks,
      entriesMissing: ST.entriesMissing, profiler: ST.profiler, module: ST.module,
      listenerRefs: ST.entryListeners.length, selfProof: ST.selfProof, allocBucketMs: ST.allocBucketMs,
      ringCapacity: cfg.ringCapacity, sampleEvery: cfg.sampleEvery, entrySampleEvery: cfg.entrySampleEvery });
    return status();
  }

  return {
    start: start, stop: stop, status: status,
    flush: function () { return flush(1000); },
    aggregate: aggregate,
    markWindow: markWindow,
    snapshot: snapshot,
    posctl: posctl, probeInstall: probeInstall, forceGc: forceGc, gcUsedSize: gcUsedSize,
    _state: ST, _cfg: cfg
  };
}

function realHost() {
  return {
    send: function (o) { send(o); },
    ptr: ptr, NULL: NULL,
    Module: Module, Process: Process, Thread: Thread, Memory: Memory, Backtracer: Backtracer,
    Interceptor: Interceptor, NativeFunction: NativeFunction, NativeCallback: NativeCallback,
    DebugSymbol: DebugSymbol,
    setInterval: setInterval, clearInterval: clearInterval,
    now: function () { return Date.now(); },
    tid: function () { return Process.getCurrentThreadId(); },
    version: (typeof Frida !== 'undefined' && Frida.version) ? Frida.version : 'unknown'
  };
}

function makeRpcExports(AGENT) {
  /* RPC 包装层必须透传参数（entries4 根因：start 丢 opts） */
  return {
    start: function (opts) { return AGENT.start(opts || {}); },
    stop: function () { return AGENT.stop(); },
    status: function () { return AGENT.status(); },
    flush: function () { return AGENT.flush(); },
    aggregate: function () { return AGENT.aggregate(); },
    markWindow: function (label) { return AGENT.markWindow(label); },
    snapshot: function () { return AGENT.snapshot(null); },
    posctl: function (o) { return AGENT.posctl(o || {}); },
    probeInstall: function () { return AGENT.probeInstall(); },
    forceGc: function (g) { return AGENT.forceGc(g); },
    gcUsedSize: function () { return AGENT.gcUsedSize(); }
  };
}

if (typeof __ETGM291_TEST__ === 'undefined') {
  var AGENT = createAllocAgent(realHost(), (typeof __ETGM291_CFG__ !== 'undefined') ? __ETGM291_CFG__ : null);
  rpc.exports = makeRpcExports(AGENT);
} else if (typeof globalThis !== 'undefined') {
  globalThis.__makeRpcExports = makeRpcExports;
  globalThis.__selfProofOk = selfProofOk;
}
