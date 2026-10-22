'use strict';
/*
 * alloc291.js — 旧 Mono 托管分配事件 + 调用栈采集 agent（票 #291 / lane 291-b1）
 *
 * 目标运行时：Unity 2017.4.27 内嵌 mono.dll（2,633,160B / SHA256 B94968FF…B50A8，x64）
 * 事件 schema：etgm-alloc291/1
 *
 * 本 lane（离线阶段）**不执行**本文件真机路径：只做离线语法 / 加载 / 逻辑 dry-run。
 * 真机 attach 需 PREREG-291-b1 冻结 + sisyphus 单槽窗口 + 单一执行者。
 *
 * 两条互斥事件轨（不可相加）：
 *  - track=profiler：mono_profiler_install_allocation + mono_profiler_set_events(MONO_PROFILE_ALLOCATIONS=0x80)
 *    每托管分配一条事件；大小=mono_object_get_size(obj)；类型=class 指针（回调外解析）。
 *  - track=entries：Interceptor 挂导出分配入口，按「每线程最外层」计事件；
 *    大小=onLeave retval 的 mono_object_get_size；栈=this.context。
 * 入口 hook 在两条轨下都安装：profiler 轨只用其**采样栈**做归属（t='site'），不另计事件。
 *
 * 回调纪律：profiler 回调内不做文件写、不做字符串解析、不做 unwinding；只取 size/class 指针入 ring。
 * 栈采集只发生在 Interceptor 的 onLeave（有 this.context），采样率有界。
 *
 * ABI 声明：old Mono 2.x profiler ABI 为**暂定**，由 rpc.probeInstall() / rpc.posctl() 自证验证；
 * 不通过记 UNCOVERED/BLOCKED，不替换运行时、不硬改事件掩码以外的运行时状态。
 */

var SCHEMA = 'etgm-alloc291/1';
var MONO_PROFILE_ALLOCATIONS = 0x80;

var ENTRY_NAMES = [
  'mono_object_new_alloc_specific', 'mono_object_new_specific', 'mono_object_new_fast', 'mono_object_new',
  'mono_array_new_specific', 'mono_array_new_full', 'mono_array_new',
  'mono_string_new_size', 'mono_string_new_len', 'mono_string_new_utf16', 'mono_string_new'
];

var EXPORT_NAMES = [
  'mono_pmip', 'mono_object_get_size', 'mono_object_get_class', 'mono_class_get_name', 'mono_class_get_namespace',
  'mono_gc_collect', 'mono_gc_get_used_size', 'mono_get_root_domain', 'mono_thread_attach', 'mono_gc_enable_events',
  'mono_profiler_install', 'mono_profiler_install_allocation', 'mono_profiler_set_events',
  'mono_get_corlib', 'mono_class_from_name', 'mono_array_class_get', 'mono_array_new_specific',
  'mono_array_new', 'mono_class_vtable', 'mono_domain_get'
];

var DEFAULTS = {
  moduleNames: ['mono.dll', 'mono-2.0-bdwgc.dll'],
  track: 'profiler',
  ringCapacity: 20000,
  flushMs: 1000,
  aggMs: 5000,
  maxSendBatch: 400,
  stackDepth: 14,
  siteSampleEvery: 256,      /* 入口采样栈：每 N 次最外层入口一条 site 记录 */
  maxSites: 4000,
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
    seq: 0, ring: [], ringCount: 0, dropped: 0, sent: 0,
    events: 0, bytes: 0,
    perEntry: {}, perEntryOuter: {}, entryOutermost: 0,
    siteCount: 0, stacksCaptured: 0,
    stackResolve: { managed: 0, native: 0, unmapped: 0, pmip: 0, error: 0 },
    classCache: new Map(), classesResolved: 0, classesUnresolved: 0,
    aggByClass: {}, aggByEntry: {}, lastAgg: null,
    timers: [], stopped: false, inCallback: false, reentrant: 0,
    threadAttached: false, posctlRuns: 0, config: cfg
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
      getCorlib: nativeFn(fn.mono_get_corlib, 'pointer', []),
      classFromName: nativeFn(fn.mono_class_from_name, 'pointer', ['pointer', 'pointer', 'pointer']),
      arrayClassGet: nativeFn(fn.mono_array_class_get, 'pointer', ['pointer', 'uint32']),
      /* 旧 Mono 数组分配 ABI：mono_array_new(domain, eclass, n)；mono_array_new_specific 需要 MonoVTable*（不是 MonoClass*）。
       * 两条路径都由 P1/P2 自证验证；不假定其中一条一定可用。 */
      arrayNew: nativeFn(fn.mono_array_new, 'pointer', ['pointer', 'pointer', 'uintptr']),
      arrayNewSpecific: nativeFn(fn.mono_array_new_specific, 'pointer', ['pointer', 'uintptr']),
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
      raw.threadAttach(dom);
      ST.threadAttached = true;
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
    ST.stacksCaptured++;
    return out;
  }

  function pushEvent(rec) {
    if (ST.ringCount >= cfg.ringCapacity) { ST.dropped++; return false; }
    ST.ring.push(rec);
    ST.ringCount++;
    return true;
  }

  /* profiler 回调：只做最少工作 */
  function onProfilerAlloc(objPtr) {
    ST.profiler.callbacks++;
    var raw = ST.raw, size = 0, clsPtr = null;
    if (ST.inCallback) { ST.reentrant++; return; }
    ST.inCallback = true;
    try {
      if (raw.objectGetSize) { try { size = raw.objectGetSize(objPtr); } catch (e) { size = -1; } }
      if (raw.objectGetClass) { try { clsPtr = raw.objectGetClass(objPtr); } catch (e) { clsPtr = null; } }
    } finally { ST.inCallback = false; }
    ST.events++;
    if (size > 0) ST.bytes += size;
    pushEvent({ schema: SCHEMA, t: 'ev', seq: ST.seq++, ts: nowMs(), wall: host.now(), tid: curTid(),
      track: 'profiler', entry: 'profiler-alloc', cls: clsPtr ? ptrStr(clsPtr) : '0x0', size: size });
  }

  function installProfilerTrack() {
    var raw = ST.raw;
    if (!raw.profilerInstallAlloc || !raw.profilerSetEvents) {
      ST.status = 'UNCOVERED(profiler-exports-missing)';
      send({ t: 'status', code: ST.status, missing: ['mono_profiler_install_allocation', 'mono_profiler_set_events'] });
      return false;
    }
    try {
      if (raw.profilerInstall) { try { raw.profilerInstall(host.ptr(0), host.ptr(0)); ST.profiler.installCalled = true; } catch (e) { } }
      ST.profilerCb = new host.NativeCallback(function (profPtr, objPtr) {
        try { onProfilerAlloc(objPtr); } catch (e) { ST.profiler.lastErr = String(e); }
      }, 'void', ['pointer', 'pointer']);
      raw.profilerInstallAlloc(ST.profilerCb);
      raw.profilerSetEvents(MONO_PROFILE_ALLOCATIONS);
      ST.profiler.installed = true;
      ST.profiler.flagsSet = true;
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
      ST.perEntry[name] = 0; ST.perEntryOuter[name] = 0;
      try {
        host.Interceptor.attach(addr, {
          onEnter: function (args) {
            ST.perEntry[name]++;
            var tid = curTid();
            var d = (depthByTid[tid] || 0) + 1;
            depthByTid[tid] = d;
            this._d = d; this._tid = tid;
            if (d !== 1) return;
            ST.entryOutermost++;
            ST.perEntryOuter[name]++;
            this._site = (ST.siteCount < cfg.maxSites) && (ST.perEntryOuter[name] % cfg.siteSampleEvery === 0);
          },
          onLeave: function (retval) {
            var tid = this._tid;
            depthByTid[tid] = (depthByTid[tid] || 1) - 1;
            if (this._d !== 1) return;
            var raw = ST.raw, size = 0;
            try { if (raw.objectGetSize && retval && !retval.isNull()) size = raw.objectGetSize(retval); } catch (e) { size = -1; }
            if (size > 0) ST.bytes += size;
            if (this._site) {
              ST.siteCount++;
              send({ t: 'site', schema: SCHEMA, ts: nowMs(), wall: host.now(), tid: tid, entry: name,
                size: size, stack: captureStack(this.context) });
            }
            if (ST.track !== 'entries') return;
            ST.events++;
            pushEvent({ schema: SCHEMA, t: 'ev', seq: ST.seq++, ts: nowMs(), wall: host.now(), tid: tid,
              track: 'entries', entry: name, cls: 'entry:' + name, size: size });
          }
        });
        ST.entryHooks.push(name);
        attached++;
      } catch (e) { ST.entriesMissing.push(name + ':attach-error'); }
    });
    return attached;
  }

  function classLabelForEvent(ev) {
    if (ev.track === 'entries') return ev.cls;
    if (!ev.cls || ev.cls === '0x0') return 'class:null';
    try { return labelForClassPtr(host.ptr(ev.cls)); } catch (e) { return 'class@' + ev.cls; }
  }

  function flush() {
    if (ST.ringCount === 0) return;
    var batch = [];
    var n = Math.min(ST.ringCount, cfg.maxSendBatch);
    for (var i = 0; i < n; i++) {
      var ev = ST.ring.shift();
      ST.ringCount--;
      ev.clsName = classLabelForEvent(ev);
      var b = ST.aggByClass[ev.clsName] || (ST.aggByClass[ev.clsName] = { events: 0, bytes: 0 });
      b.events++; if (ev.size > 0) b.bytes += ev.size;
      var e2 = ST.aggByEntry[ev.entry] || (ST.aggByEntry[ev.entry] = { events: 0, bytes: 0 });
      e2.events++; if (ev.size > 0) e2.bytes += ev.size;
      batch.push(ev);
    }
    ST.sent += batch.length;
    send({ t: 'events', schema: SCHEMA, n: batch.length, ev: batch });
  }

  function topClasses(limit) {
    var rows = [];
    for (var k in ST.aggByClass) rows.push([k, ST.aggByClass[k]]);
    rows.sort(function (a, b) { return b[1].bytes - a[1].bytes; });
    return rows.slice(0, limit || 20);
  }

  function aggregate() {
    var snap = {
      t: 'agg', schema: SCHEMA, ts: nowMs(), wall: host.now(), track: ST.track,
      eventsTotal: ST.events, bytesTotal: ST.bytes, eventsSent: ST.sent,
      dropped: ST.dropped, ringCount: ST.ringCount,
      entryOutermost: ST.entryOutermost, perEntry: ST.perEntry, perEntryOuter: ST.perEntryOuter,
      profilerCallbacks: ST.profiler.callbacks, sites: ST.siteCount, stacksCaptured: ST.stacksCaptured,
      stackResolve: ST.stackResolve, classesResolved: ST.classesResolved, classesUnresolved: ST.classesUnresolved,
      topClasses: topClasses(20)
    };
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

  /* 旧 Mono 数组分配：优先 mono_array_new(domain, eclass, n)；
   * 备选 mono_class_vtable(domain, klass) + mono_array_new_specific(vtable, n)。
   * 返回 {obj, path} 或 {obj:null, path:'none', reason}。 */
  function allocateByteArray(arrKlass, size) {
    var raw = ST.raw;
    var domain = null;
    try { if (raw.domainGet) domain = raw.domainGet(); } catch (e) { }
    if (!domain || domain.isNull()) { try { if (raw.getRootDomain) domain = raw.getRootDomain(); } catch (e) { } }
    if (raw.arrayNew && domain && !domain.isNull()) {
      try { return { obj: raw.arrayNew(domain, arrKlass, size), path: 'mono_array_new(domain,eclass,n)' }; }
      catch (e) { }
    }
    if (raw.classVtable && raw.arrayNewSpecific && domain && !domain.isNull()) {
      try {
        var vt = raw.classVtable(domain, arrKlass);
        if (vt && !vt.isNull()) return { obj: raw.arrayNewSpecific(vt, size), path: 'mono_array_new_specific(vtable,n)' };
      } catch (e) { }
    }
    return { obj: null, path: 'none', reason: 'array-abi-unavailable' };
  }

  function counters() { return { events: ST.events, bytes: ST.bytes, profilerCallbacks: ST.profiler.callbacks, outermost: ST.entryOutermost }; }

  function posctl(opts) {
    var o = opts || {};
    var count = Math.max(1, Math.min(5000, o.count || cfg.posctlDefaultCount));
    var size = Math.max(1, Math.min(65536, o.size || cfg.posctlDefaultSize));
    var gcMid = !!o.gcMid;
    ST.posctlRuns++;
    if (!ensureThreadAttached()) return { ok: false, error: 'thread-attach-failed' };
    var arrKlass = ensureByteArrayClass();
    if (!arrKlass) return { ok: false, error: 'posctl-class-unresolved' };
    var before = counters();
    var half = Math.floor(count / 2);
    var made = 0, errs = 0, sizes = {}, gcRan = false, usedPath = null;
    function loop(n) {
      for (var i = 0; i < n; i++) {
        var alloc = allocateByteArray(arrKlass, size);
        usedPath = alloc.path;
        var obj = alloc.obj;
        if (!obj || obj.isNull()) { errs++; continue; }
        made++;
        var sz = 0;
        try { if (ST.raw.objectGetSize) sz = ST.raw.objectGetSize(obj); } catch (e) { }
        if (sz > 0) sizes[sz] = (sizes[sz] || 0) + 1;
      }
    }
    loop(half);
    if (gcMid && ST.raw.gcCollect) { try { ST.raw.gcCollect(2); gcRan = true; } catch (e) { } }
    loop(count - half);
    flush();
    var after = counters();
    var uniqueSizes = Object.keys(sizes).map(Number);
    var reported = uniqueSizes.length ? uniqueSizes[0] : 0;
    return {
      ok: made === count && errs === 0, track: ST.track, requested: count, created: made, errors: errs,
      allocPath: usedPath,
      requestedSize: size, sizeFromGetSize: uniqueSizes, headerBytes: reported > size ? reported - size : null,
      eventsDelta: after.events - before.events, bytesDelta: after.bytes - before.bytes,
      profilerCallbacksDelta: after.profilerCallbacks - before.profilerCallbacks,
      outermostDelta: after.outermost - before.outermost,
      gcMidRequested: gcMid, gcRan: gcRan,
      monotonic: after.events >= before.events && after.bytes >= before.bytes,
      dropped: ST.dropped, reentrant: ST.reentrant
    };
  }

  function probeInstall() {
    var raw = ST.raw;
    var out = {
      ok: false, module: ST.module, missing: ST.missing,
      profilerInstall: !!(raw && raw.profilerInstall),
      profilerInstallAlloc: !!(raw && raw.profilerInstallAlloc),
      profilerSetEvents: !!(raw && raw.profilerSetEvents),
      installCalled: ST.profiler.installCalled,
      callbacksBefore: ST.profiler.callbacks, threadAttached: ST.threadAttached
    };
    if (!ST.profiler.installed) { out.error = 'profiler-not-installed'; out.verdict = 'BLOCKED(profiler-not-installed)'; return out; }
    var p = posctl({ count: 4, size: 64 });
    out.posctl = p;
    out.callbacksAfter = ST.profiler.callbacks;
    out.callbackFired = ST.profiler.callbacks > out.callbacksBefore;
    out.ok = out.callbackFired;
    out.verdict = out.ok ? 'OBSERVED(profiler-callback-fires)' : 'UNCOVERED(profiler-callback-silent)';
    return out;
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
      profiler: ST.profiler, events: ST.events, bytes: ST.bytes, sent: ST.sent, dropped: ST.dropped,
      ringCount: ST.ringCount, ringCapacity: cfg.ringCapacity, sites: ST.siteCount,
      stacksCaptured: ST.stacksCaptured, stackResolve: ST.stackResolve,
      classesResolved: ST.classesResolved, classesUnresolved: ST.classesUnresolved,
      entryOutermost: ST.entryOutermost, perEntry: ST.perEntry, perEntryOuter: ST.perEntryOuter, reentrant: ST.reentrant,
      threadAttached: ST.threadAttached, posctlRuns: ST.posctlRuns, stopped: ST.stopped, config: cfg
    };
  }

  function stop() {
    ST.stopped = true;
    for (var i = 0; i < ST.timers.length; i++) { try { host.clearInterval(ST.timers[i]); } catch (e) { } }
    ST.timers = [];
    try { flush(); } catch (e) { }
    disableProfilerTrack();
    try { host.Interceptor.detachAll(); } catch (e) { }
    var s = status();
    send({ t: 'stopped', schema: SCHEMA, status: s });
    return s;
  }

  function start() {
    if (!setup()) return status();
    var entryAttached = installEntryHooks();
    if (ST.track === 'profiler') {
      var ok = installProfilerTrack();
      if (!ok) { ST.track = 'entries'; ST.status = 'UNCOVERED(profiler-track-unavailable)'; }
    }
    startTimers();
    if (ST.status === 'OBSERVED(MONO)') ST.status = 'HOOKS-READY';
    send({ t: 'ready', schema: SCHEMA, status: ST.status, track: ST.track, entryHooks: ST.entryHooks,
      entriesMissing: ST.entriesMissing, profiler: ST.profiler, module: ST.module, ringCapacity: cfg.ringCapacity });
    return status();
  }

  return {
    start: start, stop: stop, status: status,
    flush: function () { flush(); return { ringCount: ST.ringCount, sent: ST.sent }; },
    aggregate: aggregate,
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

if (typeof __ETGM291_TEST__ === 'undefined') {
  var AGENT = createAllocAgent(realHost(), (typeof __ETGM291_CFG__ !== 'undefined') ? __ETGM291_CFG__ : null);
  rpc.exports = {
    start: function () { return AGENT.start(); },
    stop: function () { return AGENT.stop(); },
    status: function () { return AGENT.status(); },
    flush: function () { return AGENT.flush(); },
    aggregate: function () { return AGENT.aggregate(); },
    posctl: function (o) { return AGENT.posctl(o || {}); },
    probeInstall: function () { return AGENT.probeInstall(); },
    forceGc: function (g) { return AGENT.forceGc(g); },
    gcUsedSize: function () { return AGENT.gcUsedSize(); }
  };
}
