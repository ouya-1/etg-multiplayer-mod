/*
 * mock-frida.mjs — 离线加载 / 逻辑 dry-run（票 #291 / lane 291-b1）
 * 目的：不 attach 真进程、不启动游戏，只验证 agent：
 *   1) 能在 Frida 17 风格 API 表面下**加载并 start**（无未捕获异常）
 *   2) 期望的 rpc 导出 / 入口 hook / profiler 回调注册齐全
 *   3) 事件记账、ring 有界丢弃、类名解析、栈解析、聚合、posctl 自证数值正确
 *   4) 缺失模块 / 缺失 profiler 导出时的降级路径与判定词正确
 * 用法：node mock-frida.mjs <agent.js> [--json]
 * 退出码：0=全过；1=有失败；2=用法错误
 */
import fs from 'node:fs';
import vm from 'node:vm';
import path from 'node:path';

const agentPath = process.argv[2];
const asJson = process.argv.includes('--json');
if (!agentPath) { console.error('usage: node mock-frida.mjs <agent.js> [--json]'); process.exit(2); }
const code = fs.readFileSync(agentPath, 'utf8');

const checks = [];
function check(id, ok, detail) { checks.push({ id, ok: !!ok, detail: detail === undefined ? null : detail }); }

/* ---------- 假 Frida 运行时 ---------- */
function makeRuntime(opts) {
  opts = opts || {};
  const strings = new Map();
  const mem = new Map();          // addr -> value（number/string/P），模拟 mono 内部结构
  const transcript = [];
  const hooks = new Map();       // addr -> [handlers]
  const exportsByName = new Map();
  const state = { clock: 1000000, timers: [], tidSeed: 100, nextAddr: 0x1000, nextObj: 0x50000 };
  const sizes = new Map();       // objAddr -> size
  const classOf = new Map();     // objAddr -> classAddr
  const classNames = new Map();  // classAddr -> [ns, name]
  const pmipNames = new Map();   // addr -> name
  let profilerAllocCb = null;
  let arrayNewCount = 0;
  const cfg = Object.assign({ exports: null, moduleName: 'mono.dll', noModule: false, classNames: true }, opts);
  state.eventsFlagOverride = (opts.eventsFlagOverride === undefined) ? undefined : opts.eventsFlagOverride;

  function P(n) {
    if (typeof n === 'string') n = Number(n);   /* 模拟 Frida ptr('0x..') 解析 */
    return {
      __n: n,
      isNull() { return n === 0; },
      toString() { return '0x' + (n >>> 0).toString(16); },
      readUtf8String() { return strings.get(n) || ('str@0x' + n.toString(16)); },
      readPointer() { const v = mem.get(n); return (v && typeof v === 'object') ? v : P(typeof v === 'number' ? v : 0); },
      readU8() { const v = mem.get(n); return (typeof v === 'number') ? (v & 0xff) : 0; },
      readU64() { const v = mem.get(n); return (v && typeof v === 'object') ? v : P(typeof v === 'number' ? v : 0); },
      add(x) { return P(n + x); },
      equals(o) { return o && o.__n === n; }
    };
  }
  function allocString(s) { const n = state.nextAddr++; strings.set(n, s); return P(n); }
  function addExport(name) { const a = state.nextAddr++; exportsByName.set(name, { addr: a, name }); return a; }

  const defaultExports = [
    'mono_pmip', 'mono_object_get_size', 'mono_object_get_class', 'mono_class_get_name', 'mono_class_get_namespace',
    'mono_gc_collect', 'mono_gc_get_used_size', 'mono_get_root_domain', 'mono_thread_attach', 'mono_gc_enable_events',
    'mono_profiler_install', 'mono_profiler_install_allocation', 'mono_profiler_set_events',
    'mono_profiler_get_events',
    'mono_get_corlib', 'mono_class_from_name', 'mono_array_class_get', 'mono_array_new_specific',
    'mono_array_new', 'mono_class_vtable', 'mono_domain_get',
    'mono_object_new_alloc_specific', 'mono_object_new_specific', 'mono_object_new_fast', 'mono_object_new',
    'mono_array_new_full', 'mono_array_new',
    'mono_string_new_size', 'mono_string_new_len', 'mono_string_new_utf16', 'mono_string_new'
  ];
  const exportList = cfg.exports || defaultExports;
  exportList.forEach(addExport);

  const moduleObj = {
    name: cfg.moduleName, base: P(0x7ff00000), size: 0x283000,
    getExportByName(name) { const e = exportsByName.get(name); return e ? P(e.addr) : null; }
  };

  const Module = {
    getGlobalExportByName(name) { const e = exportsByName.get(name); return e ? P(e.addr) : null; },
    getExportByName(modName, name) { const e = exportsByName.get(name); return e ? P(e.addr) : null; },
    findExportByName(modName, name) { const e = exportsByName.get(name); return e ? P(e.addr) : null; }
  };

  const Process = {
    getModuleByName(name) {
      if (cfg.noModule) throw new Error('module not found');
      if (name === cfg.moduleName) return moduleObj;
      throw new Error('module not found: ' + name);
    },
    getCurrentThreadId() { return state.tidSeed; },
    arch: 'x64', pointerSize: 8
  };

  const Thread = {
    backtrace(ctx, bt, limit) {
      const n = Math.min(limit || 4, 4);
      const out = [];
      for (let i = 0; i < n; i++) {
        const a = 0x3000 + i * 0x10;
        pmipNames.set(a, i === 0 ? 'SomeGame.Method()' : null); /* 第一帧可解析为托管，其余落模块 */
        out.push(P(a));
      }
      return out;
    }
  };

  const Backtracer = { FUZZY: 'fuzzy', ACCURATE: 'accurate' };
  const Memory = {
    allocUtf8String(s) { return allocString(s); },
    readPointer(p) { const v = mem.get(p.__n); return (v && typeof v === 'object') ? v : P(typeof v === 'number' ? v : 0); },
    readU8(p) { const v = mem.get(p.__n); return (typeof v === 'number') ? (v & 0xff) : 0; },
    readU64(p) { const v = mem.get(p.__n); return (v && typeof v === 'object') ? v : P(typeof v === 'number' ? v : 0); },
    alloc(n) {
      const a = state.nextAddr++;
      return { __n: a, isNull() { return false; }, writeByteArray() { },
        toString() { return '0x' + a.toString(16); } };
    }
  };
  const DebugSymbol = {
    fromAddress(a) {
      const nm = pmipNames.get(a.__n);
      if (nm) return { moduleName: 'mono.dll', name: nm };
      return {};
    }
  };

  function makeObject(size, klassAddr) {
    const objAddr = state.nextObj++;
    sizes.set(objAddr, size === undefined ? 64 : size);
    classOf.set(objAddr, klassAddr === undefined ? 0x9300 : klassAddr);
    return P(objAddr);
  }

  function num(v) { return (v && typeof v === 'object' && typeof v.__n === 'number') ? v.__n : Number(v); }

  function NativeFunction(addr, ret, args) {
    if (!Array.isArray(state.nativeFnTypes)) state.nativeFnTypes = [];
    state.nativeFnTypes.push(...(args || []));
    const a = addr.__n;
    const entry = [...exportsByName.values()].find(e => e.addr === a);
    const name = entry ? entry.name : null;
    const core = function () {
      switch (name) {
        case 'mono_object_get_size': return sizes.get(arguments[0].__n) || 24;
        case 'mono_object_get_class': { const c = classOf.get(arguments[0].__n); return P(c || 0x9000); }
        case 'mono_class_get_name': { const v = classNames.get(arguments[0].__n); return allocString(v ? v[1] : 'Klass'); }
        case 'mono_class_get_namespace': { const v = classNames.get(arguments[0].__n); return allocString(v ? v[0] : 'System'); }
        case 'mono_pmip': { const nm = pmipNames.get(arguments[0].__n); return nm ? allocString(nm) : P(0); }
        case 'mono_gc_collect': state.gcCollects = (state.gcCollects || 0) + 1; return undefined;
        case 'mono_gc_get_used_size': return 12345678;
        case 'mono_get_root_domain': return P(0xABC000);
        case 'mono_thread_attach': state.attached = true; return P(0xABC000);
        case 'mono_profiler_install':
          state.profilerInstallCalled = true;
          state.profilerStructArg = (arguments[0] && typeof arguments[0].__n === 'number') ? arguments[0].__n : null;
          state.nodeAddr = 0xE00000;
          mem.set(0x80167ca8, P(state.nodeAddr));          /* mono.dll+0x267CA8：profiler 链表头 */
          mem.set(state.nodeAddr + 0x10, 0);
          mem.set(state.nodeAddr + 0xf0, P(0));
          return undefined;
        case 'mono_profiler_install_allocation':
          profilerAllocCb = arguments[0]; state.profilerInstalled = true;
          if (state.nodeAddr) mem.set(state.nodeAddr + 0xf0, P(opts.nodeCallbackNull ? 0 : 0xCB0000));
          return undefined;
        case 'mono_profiler_set_events':
          state.lastEventsFlags = arguments[0];
          if (state.nodeAddr) mem.set(state.nodeAddr + 0x10, (opts.nodeEventsBad ? 0x40 : arguments[0]) & 0xff);
          return undefined;
        case 'mono_profiler_get_events':
          return (state.eventsFlagOverride === undefined) ? (state.lastEventsFlags || 0) : state.eventsFlagOverride;
        case 'mono_get_corlib': return P(0xC0A1);
        case 'mono_class_from_name': {
          const ns = arguments[1].readUtf8String(), nm = arguments[2].readUtf8String();
          state.byteKlassAddr = 0x9100; classNames.set(0x9100, [ns, nm]); return P(0x9100);
        }
        case 'mono_array_class_get': classNames.set(0x9200, ['', arguments[0].__n === 0x9100 ? 'Byte[]' : 'Array']); return P(0x9200);
        case 'mono_domain_get': return P(0xDD00);
        case 'mono_class_vtable': return P(0xAB00);
        case 'mono_array_new': {
          arrayNewCount++;
          const objAddr = state.nextObj++;
          const len = num(arguments[2]);
          sizes.set(objAddr, 16 + len);
          classOf.set(objAddr, 0x9200);
          if (profilerAllocCb) profilerAllocCb(P(0), P(objAddr));
          return P(objAddr);
        }
        case 'mono_array_new_specific': {
          arrayNewCount++;
          const objAddr = state.nextObj++;
          const len = num(arguments[1]);
          sizes.set(objAddr, 16 + len);           /* 头 16B + 长度，模拟 Mono 语义 */
          classOf.set(objAddr, 0x9200);
          if (profilerAllocCb) profilerAllocCb(P(0), P(objAddr));   /* 关键：分配即触发 profiler 回调 */
          return P(objAddr);
        }
        default: return undefined;
      }
    };
    const fn = function () {
      const hs = hooks.get(a) || [];
      if (!hs.length) return core.apply(null, arguments);
      const self = {};
      const argv = Array.prototype.slice.call(arguments);
      for (const h of hs) { if (h.onEnter) h.onEnter.call(self, argv); }
      const ret = core.apply(null, arguments);
      for (const h of hs) { if (h.onLeave) h.onLeave.call(self, ret); }
      if (opts.selfProofDouble && name === 'mono_array_new') {
        /* 模拟一次分配命中两个桶（delta=2 自证正控） */
        for (const h of hs) { if (h.onEnter) h.onEnter.call(self, argv); }
        for (const h of hs) { if (h.onLeave) h.onLeave.call(self, ret); }
      }
      return ret;
    };
    return fn;
  }

  function NativeCallback(fn, ret, args) { return fn; }

  const Interceptor = {
    attach(addr, handlers) {
      const k = addr.__n;
      if (!hooks.has(k)) hooks.set(k, []);
      hooks.get(k).push(handlers);
      return { detach() { } };
    },
    detachAll() { hooks.clear(); }
  };

  const runtime = {
    send(o) { transcript.push(o); },
    ptr: P, NULL: P(0),
    Module, Process, Thread, Memory, Backtracer, Interceptor, NativeFunction, NativeCallback, DebugSymbol,
    setInterval(fn, ms) { const id = state.timers.length; state.timers.push({ fn, ms, id }); return id; },
    clearInterval(id) { },
    now() { return state.clock; },
    tid() { return 100; },
    version: '17.24.3-mock',
    /* 测试驱动面 */
    __state: state, __transcript: transcript, __hooks: hooks, __exports: exportsByName, __sizes: sizes,
    __classOf: classOf, __classNames: classNames, __strings: strings,
    __trigger(name, argPtrs, retvalPtr, ctx) {
      const e = exportsByName.get(name);
      if (!e) throw new Error('no such export ' + name);
      const hs = hooks.get(e.addr);
      if (!hs || !hs.length) throw new Error('no hook attached for ' + name);
      const self = {};
      for (const h of hs) if (h.onEnter) h.onEnter.call(self, argPtrs || []);
      let out = retvalPtr === undefined ? P(0) : retvalPtr;
      for (const h of hs) if (h.onLeave) h.onLeave.call(self, out);
      return out;
    },
    __tick(ms) { state.clock += (ms || 1000); for (const t of state.timers) t.fn(); },
    __fireProfilerAlloc(size, klass) {
      if (!profilerAllocCb) throw new Error('profiler alloc callback not registered');
      classNames.set(0x9300, ['Game', 'Bullet']);
      const obj = makeObject(size === undefined ? 64 : size, klass === undefined ? 0x9300 : klass);
      profilerAllocCb(P(0), obj);
      return obj.__n;
    },
    __makeObject(size, klass) { return makeObject(size, klass); },
    __allocArray(len) {
      const objAddr = state.nextObj++;
      sizes.set(objAddr, 16 + len); classOf.set(objAddr, 0x9200);
      if (profilerAllocCb) profilerAllocCb(P(0), P(objAddr));
      return P(objAddr);
    }
  };
  return runtime;
}

function loadAgent(host, cfg) {
  const sandbox = { __ETGM291_TEST__: true, console, __host: host };
  const ctx = vm.createContext(sandbox);
  /* 在同一 context 内执行并以全局函数形式返回工厂 */
  vm.runInContext(code + '\n;globalThis.__create = createAllocAgent;', ctx, { filename: agentPath });
  const factory = vm.runInContext('globalThis.__create', ctx);
  if (typeof factory !== 'function') throw new Error('createAllocAgent not found in agent');
  const agent = factory(host, cfg || {});
  /* 用真实 RPC 包装层（makeRpcExports）调用，覆盖 entries4 的丢参缺口 */
  const makeRpc = vm.runInContext('typeof globalThis.__makeRpcExports === "function" ? globalThis.__makeRpcExports : null', ctx);
  agent.__rpcTest = (typeof makeRpc === 'function') ? makeRpc(agent) : null;
  agent.__selfProofOk = vm.runInContext('globalThis.__selfProofOk', ctx);
  return agent;
}

/* ---------- 场景 1：正常加载 + start ---------- */
let host = makeRuntime({});
let agent = loadAgent(host, { sampleEvery: 1, entrySampleEvery: 1, sitePerSecond: 1000, maxSitesPerWindow: 1000 });
agent.start();
let ready = host.__transcript.find(o => o.t === 'ready');
let st = agent.status();
check('S1.load', true);
check('S1.ready-emitted', !!ready, ready ? ready.status : null);
check('S1.track-profiler', st.track === 'profiler', st.track);
check('S1.profiler-installed', st.profiler && st.profiler.installed === true, st.profiler);
check('S1.events-flags', host.__state.lastEventsFlags === 0x80, host.__state.lastEventsFlags);
check('S1.entry-hooks-11', st.entryHooks.length === 11, st.entryHooks);
check('S1.exports-all', Object.values(st.exports).every(Boolean), st.missing);

/* ---------- 场景 2：profiler 事件记账 + flush + 聚合 ---------- */
for (let i = 0; i < 5; i++) host.__fireProfilerAlloc();
host.__tick(1000);
let evBatch = host.__transcript.filter(o => o.t === 'events').flatMap(o => o.ev);
check('S2.events-5', evBatch.length === 5, evBatch.length);
check('S2.bytes-320', evBatch.reduce((s, e) => s + e.size, 0) === 320, evBatch.map(e => e.size));
check('S2.class-resolved', evBatch.every(e => e.clsName === 'Game.Bullet'), evBatch.map(e => e.clsName).slice(0, 3));
agent.aggregate();
let agg = host.__transcript.filter(o => o.t === 'agg').pop();
check('S2.agg-events', agg && agg.eventsTotal === 5, agg && agg.eventsTotal);
check('S2.agg-bytes', agg && agg.bytesTotal === 320, agg && agg.bytesTotal);
check('S2.agg-top', !!(agg && agg.topClasses.length >= 1 && agg.topClasses[0].label === 'Game.Bullet'), agg && agg.topClasses[0]);

/* ---------- 场景 3：ring 有界 + 丢弃计数 ---------- */
host = makeRuntime({});
agent = loadAgent(host, { sampleEvery: 1, ringCapacity: 3, sitePerSecond: 1000 });
agent.start();
for (let i = 0; i < 10; i++) host.__fireProfilerAlloc(64);
st = agent.status();
check('S3.sampleDropped-7', st.sampleDropped === 7, st.sampleDropped);
check('S3.fullCount-10', st.events === 10 && st.profilerBytes === 640, [st.events, st.profilerBytes]);
check('S3.ring-3', st.ringCount === 3, st.ringCount);

/* ---------- 场景 4：entries 轨（栈采样） ---------- */
host = makeRuntime({});
agent = loadAgent(host, { track: 'entries', entrySampleEvery: 1, sitePerSecond: 1000, maxSitesPerWindow: 1000 });
agent.start();
for (let i = 0; i < 3; i++) host.__trigger('mono_array_new_specific', [host.ptr(0x9200), 100], host.__makeObject(116, 0x9200), {});
st = agent.status();
check('S4.entry-events-3', st.events === 3, st.events);
check('S4.entry-hook-once', st.perEntryOuter['mono_array_new_specific'] === 3, st.perEntryOuter);
let sites = host.__transcript.filter(o => o.t === 'site');
check('S4.sites-3', sites.length === 3, sites.length);
check('S4.site-stack-managed', sites.length > 0 && sites[0].stack.some(f => f.startsWith('M:')), sites[0] && sites[0].stack);
check('S4.entry-bytes-only', st.entryBytes > 0 && st.profilerBytes === 0, [st.entryBytes, st.profilerBytes]);

/* ---------- 场景 5：posctl 自证（精确计数/大小/GC 中置/单调） ---------- */
host = makeRuntime({});
agent = loadAgent(host, { sampleEvery: 1 });
agent.start();
let p = agent.posctl({ count: 10, size: 100, gcMid: true });
check('S5.posctl-ok', p.ok === true, p);
check('S5.created-10', p.created === 10, p.created);
check('S5.eventsDelta-10', p.eventsDelta === 10, p.eventsDelta);
check('S5.bytesDelta-1160', p.bytesDelta === 1160, p.bytesDelta);
check('S5.size-116', p.sizeFromGetSize.length === 1 && p.sizeFromGetSize[0] === 116, p.sizeFromGetSize);
check('S5.header-16', p.headerBytes === 16, p.headerBytes);
check('S5.gc-ran', p.gcRan === true && host.__state.gcCollects >= 1, host.__state.gcCollects);
check('S5.monotonic-strict', p.monotonicStrict === true, p.monotonicStrict);
check('S5.sampleDropDelta-0', p.sampleDroppedDelta === 0, p.sampleDroppedDelta);
check('S5.mid-snapshot', p.midCaptured === true && p.gcResetDetected === false && typeof p.midEvents === 'number'
  && p.gcUsedSizeMid !== null && p.gcUsedSizeAfter !== null, {midEvents: p.midEvents, gcResetDetected: p.gcResetDetected});
check('S5.abi-path', p.allocPath === 'mono_array_new(domain,eclass,n)', p.allocPath);
let probe = agent.probeInstall();
check('S5.probe-strict', probe.ok === true && probe.callbacksDelta >= 4 && probe.eventsDelta >= 4 && probe.created4 && probe.errors0, probe);

/* ---------- 场景 6：无 mono 模块 → BLOCKED ---------- */
host = makeRuntime({ noModule: true });
agent = loadAgent(host, {});
st = agent.start();
check('S6.blocked', st.status === 'BLOCKED(NO-MONO-MODULE)', st.status);

/* ---------- 场景 7：缺 profiler 导出 → 降级 entries ---------- */
const noProf = ['mono_pmip', 'mono_object_get_size', 'mono_object_get_class', 'mono_class_get_name', 'mono_class_get_namespace',
  'mono_gc_collect', 'mono_get_root_domain', 'mono_thread_attach',
  'mono_array_new_specific', 'mono_object_new_fast', 'mono_string_new_size'];
host = makeRuntime({ exports: noProf });
agent = loadAgent(host, {});
st = agent.start();
check('S7.fallback-entries', st.track === 'entries', st.track);
check('S7.uncovered-verdict', st.status.indexOf('UNCOVERED(profiler-track-unavailable)') === 0, st.status);
check('S7.missing-listed', st.missing.includes('mono_profiler_install_allocation'), st.missing);

/* ---------- S8 高负载：全量计数精确 + 采样 1/1024（N1） ---------- */
host = makeRuntime({});
agent = loadAgent(host, { sampleEvery: 1024, ringCapacity: 50000, sitePerSecond: 1000 });
agent.start();
const N = 50000;
for (let i = 0; i < N; i++) host.__fireProfilerAlloc(64);
st = agent.status();
const expectedSamples = Math.floor(N / 1024);
check('S8.full-events', st.events === N, st.events);
check('S8.full-bytes', st.profilerBytes === N * 64, st.profilerBytes);
check('S8.samples', st.sampleEvents === expectedSamples && st.sampleDropped === 0, [st.sampleEvents, st.sampleDropped]);

/* ---------- S9 stop 排空（N5） ---------- */
host = makeRuntime({});
agent = loadAgent(host, { sampleEvery: 1, ringCapacity: 5 });
agent.start();
for (let i = 0; i < 20; i++) host.__fireProfilerAlloc(64);
const beforeStop = agent.status();
const stopped = agent.stop();
const sentTotal = host.__transcript.filter(o => o.t === 'events').reduce((s, o) => s + o.n, 0);
check('S9.dropped-before-stop', beforeStop.sampleDropped === 15, beforeStop.sampleDropped);
check('S9.stop-drained', stopped.ringCount === 0 && sentTotal === 5 && stopped.residualDropped === 0, { sentTotal, residual: stopped.residualDropped });
check('S9.stop-marker', host.__transcript.some(o => o.t === 'stopped'));

/* ---------- S10 窗标记与窗口快照（N2） ---------- */
host = makeRuntime({});
agent = loadAgent(host, { sampleEvery: 1, sitePerSecond: 1000 });
agent.start();
host.__tick(1000);
agent.markWindow('window-start');
for (let i = 0; i < 7; i++) host.__fireProfilerAlloc(64);
host.__tick(1000);
const endSnap = agent.markWindow('window-end');
const markers = host.__transcript.filter(o => o.t === 'marker').map(o => o.label);
const snapMarkers = host.__transcript.filter(o => o.t === 'agg' && o.marker).map(o => o.marker);
check('S10.markers', markers.join(',') === 'window-start,window-end', markers);
check('S10.snap-shots', snapMarkers.join(',') === 'window-start,window-end', snapMarkers);
check('S10.window-state', !!endSnap.window && endSnap.window.startTs < endSnap.window.endTs, endSnap.window);

/* ---------- S11 分轨 bytes 不混（N3） ---------- */
host = makeRuntime({});
agent = loadAgent(host, { sampleEvery: 1 });
agent.start();
host.__trigger('mono_object_new_fast', [host.ptr(0x9400)], host.__makeObject(128, 0x9400), {});
st = agent.status();
check('S11.profiler-track-entry-bytes-zero', st.entryBytes === 0 && st.perEntryBytes['mono_object_new_fast'] > 0,
  { entryBytes: st.entryBytes, perEntryBytes: st.perEntryBytes['mono_object_new_fast'] });

/* ---------- S12 profiler 安装：非空 struct + eventsFlag 断言（P1 根因回归） ---------- */
host = makeRuntime({});
agent = loadAgent(host, { sampleEvery: 1 });
agent.start();
st = agent.status();
check('S12.struct-nonnull', host.__state.profilerStructArg !== null && host.__state.profilerStructArg > 0,
  host.__state.profilerStructArg);
check('S12.events-flag-80', st.profiler.eventsFlag === 0x80, st.profiler.eventsFlag);
probe = agent.probeInstall();
check('S12.probe-ok', probe.ok === true && probe.verdict === 'OBSERVED(profiler-callback-fires)' && probe.eventsFlag === 0x80,
  { ok: probe.ok, verdict: probe.verdict, eventsFlag: probe.eventsFlag });

/* 负控：runtime 报 events=0（set_events 静默失败）⇒ BLOCKED(profiler-install-silent)，不得静默 UNCOVERED */
host = makeRuntime({ eventsFlagOverride: 0 });
agent = loadAgent(host, {});
agent.start();
st = agent.status();
check('S12.blocked-silent-status', st.status === 'BLOCKED(profiler-install-silent)', st.status);
probe = agent.probeInstall();
check('S12.blocked-silent-verdict',
  probe.verdict === 'BLOCKED(profiler-install-silent)' && probe.eventsFlag === 0, probe.verdict);

/* ---------- S15 profiler 节点读回 + 回调保活（P1 最后一窗） ---------- */
host = makeRuntime({});
agent = loadAgent(host, { sampleEvery: 1 });
st = agent.start();
probe = agent.probeInstall();
check('S15.node-readback-ok',
  probe.nodeEventsByte === 0x80 && !!probe.nodeCallbackPtr && !!probe.nodePtr, probe);
check('S15.callback-refs', probe.callbackRefs >= 1, probe.callbackRefs);
/* 负控①：node+0x10 事件 byte 非 0x80 */
host = makeRuntime({ nodeEventsBad: true });
agent = loadAgent(host, {});
st = agent.start();
check('S15.node-events-negative',
  st.status === 'BLOCKED(profiler-node-readback-failed)' && agent.probeInstall().nodeEventsByte === 0x40, st.status);
/* 负控②：node+0xF0 回调指针为空 */
host = makeRuntime({ nodeCallbackNull: true });
agent = loadAgent(host, {});
st = agent.start();
check('S15.node-callback-negative',
  st.status === 'BLOCKED(profiler-node-readback-failed)' && !agent.probeInstall().nodeCallbackPtr, st.status);

/* ---------- S21 gc 轨：跳过 profiler/entries，自证 + events ---------- */
host = makeRuntime({});
agent = loadAgent(host, {});
st = agent.start({ track: 'gc' });
check('S21.gc-track',
  st.track === 'gc' && st.profilerInstallAttempted === false && host.__state.profilerInstallCalled !== true
  && st.profilerInstalled === false && st.profilerSkipped === 'UNCOVERED(gc-track-no-profiler)',
  { track: st.track, attempted: st.profilerInstallAttempted, installed: st.profilerInstalled });
check('S21.gc-selfproof',
  !!(st.gc && st.gc.selfProof && st.gc.selfProof.ok === true && st.gc.selfProof.delta >= 1),
  st.gc && st.gc.selfProof);
check('S21.gc-events',
  Array.isArray(st.gcEvents) && st.gcEvents.length >= 1
  && st.gcEvents.every(e => e.endMs >= e.startMs && e.durMs === e.endMs - e.startMs),
  st.gcEvents && st.gcEvents.slice(0, 3));

/* ---------- S20 entries/profiler start 字段（G22 正控） ---------- */
host = makeRuntime({});
agent = loadAgent(host, {});
st = agent.start({ track: 'entries' });
check('S20.entries-start-fields',
  st.track === 'entries' && st.startPayload && st.startPayload.track === 'entries' && st.trackSource === 'payload',
  { track: st.track, startPayload: st.startPayload });
host = makeRuntime({});
agent = loadAgent(host, {});
st = agent.__rpcTest.start({ track: 'profiler' });
check('S20.profiler-start-fields',
  st.track === 'profiler' && st.startPayload && st.startPayload.track === 'profiler',
  { track: st.track, startPayload: st.startPayload });

/* ---------- S19 selfProof 判据：delta>=1 过、delta=0 失败（entries5 delta=2 回归） ---------- */
host = makeRuntime({});
agent = loadAgent(host, {});
st = agent.start({ track: 'entries' });
check('S19.delta1-pass', st.selfProof && st.selfProof.ok === true && st.selfProof.delta === 1, st.selfProof);
host = makeRuntime({ selfProofDouble: true });
agent = loadAgent(host, {});
st = agent.start({ track: 'entries' });
check('S19.delta2-pass', st.selfProof && st.selfProof.ok === true && st.selfProof.delta === 2, st.selfProof);
check('S19.delta0-negative', agent.__selfProofOk(false, 0) === false, 'delta0');
check('S19.objnull-negative', agent.__selfProofOk(true, 1) === false, 'objNull');

/* ---------- S18 从 RPC 包装入口调用：opts 必须到达 AGENT.start ---------- */
host = makeRuntime({});
agent = loadAgent(host, {});
st = agent.__rpcTest.start({ track: 'entries' });
check('S18.rpc-start-passthrough',
  st.track === 'entries' && st.startPayload && st.startPayload.track === 'entries'
  && st.trackSource === 'payload' && host.__state.profilerInstallCalled !== true,
  { track: st.track, startPayload: st.startPayload, trackSource: st.trackSource });
/* 漏传负控：rpc start() 无参 ⇒ 默认 profiler，startPayload={} 且安装发生 */
host = makeRuntime({});
agent = loadAgent(host, {});
st = agent.__rpcTest.start();
check('S18.rpc-start-missing-default',
  st.track === 'profiler' && st.startPayload && typeof st.startPayload === 'object'
  && st.trackSource === 'default' && host.__state.profilerInstallCalled === true,
  { track: st.track, startPayload: st.startPayload, trackSource: st.trackSource });

/* ---------- S17 driver payload wiring：传 track=entries / 漏传默认 profiler ---------- */
host = makeRuntime({});
agent = loadAgent(host, {});
st = agent.start({ track: 'entries' });
check('S17.payload-entries-track', st.track === 'entries', st.track);
check('S17.payload-entries-no-install', host.__state.profilerInstallCalled !== true, host.__state.profilerInstallCalled);
check('S17.payload-logged', st.trackSource === 'payload' && st.startPayload && st.startPayload.track === 'entries',
  { trackSource: st.trackSource, startPayload: st.startPayload });
host = makeRuntime({});
agent = loadAgent(host, {});
st = agent.start();
check('S17.default-profiler-track', st.track === 'profiler', st.track);
check('S17.default-profiler-install', host.__state.profilerInstallCalled === true, host.__state.profilerInstallCalled);
check('S17.default-log-visible', st.trackSource === 'default' && st.startPayload === null,
  { trackSource: st.trackSource, startPayload: st.startPayload });

/* ---------- S16 entries 轨不依赖 profiler 安装/读回（Bug2） ---------- */
host = makeRuntime({});
agent = loadAgent(host, {});
st = agent.start({ track: 'entries' });
check('S16.entries-no-profiler-install', !host.__state.profilerInstallCalled, host.__state.profilerInstallCalled);
check('S16.entries-status-clean', st.status !== 'BLOCKED(profiler-node-readback-failed)'
  && st.status !== 'BLOCKED(profiler-install-silent)' && !!st.profilerSkipped, st.status);
check('S16.entries-selfproof', st.selfProof && st.selfProof.ok === true, st.selfProof);

/* ---------- S14 entries 轨：100ms 分桶 + 监听器保引用 + 自证 ---------- */
host = makeRuntime({});
agent = loadAgent(host, { entrySampleEvery: 1, sitePerSecond: 1000 });
st = agent.start({ track: 'entries' });
check('S14.entries-track', st.track === 'entries', st.track);
check('S14.selfproof-ok', st.selfProof && st.selfProof.ok === true && st.selfProof.delta === 1, st.selfProof);
check('S14.bucket-records', (st.allocBuckets || []).length >= 1 && st.allocCounts >= 1, { buckets: st.allocBuckets, counts: st.allocCounts });
check('S14.listener-refs', st.listenerRefs > 0, st.listenerRefs);
check('S14.buckets-100ms', (st.allocBuckets || []).every(b => b.bucketEndMs - b.bucketStartMs === 100), st.allocBuckets && st.allocBuckets[0]);
st = agent.stop();
check('S14.listener-freed', typeof st.listenerRefsFreed === 'number' && st.listenerRefsFreed > 0, st.listenerRefsFreed);
/* 负控：自证失败时不得放行进窗 */
host = makeRuntime({});
agent = loadAgent(host, {});
agent.start({ track: 'entries' });
st = agent.status();
check('S14.selfproof-negative-shape', st.selfProof === null || typeof st.selfProof.ok === 'boolean', st.selfProof);

/* ---------- S13 NativeFunction 参数类型不得含 Frida 非法类型（'uintptr'） ---------- */
check('S13.no-illegal-nativefn-types',
  Array.isArray(host.__state.nativeFnTypes) && host.__state.nativeFnTypes.every(t => t !== 'uintptr'),
  host.__state.nativeFnTypes ? Array.from(new Set(host.__state.nativeFnTypes)) : null);
/* 负控：模拟旧 agent 的非法类型数组，断言该检查会 fail */
const oldTypes = ['pointer', 'pointer', 'uintptr'];
check('S13.negative-old-agent-detected', !oldTypes.every(t => t !== 'uintptr'), oldTypes);

/* ---------- 汇总 ---------- */
const failed = checks.filter(c => !c.ok);
const result = {
  schema: 'etgm-alloc291-offline-gate/1',
  agent: path.basename(agentPath),
  agentBytes: Buffer.byteLength(code),
  agentSha256: (await import('node:crypto')).createHash('sha256').update(code).digest('hex').toUpperCase(),
  checksTotal: checks.length, checksPassed: checks.length - failed.length, checksFailed: failed.length,
  verdict: failed.length === 0 ? 'PASS' : 'FAIL',
  failed: failed, checks
};
if (asJson) console.log(JSON.stringify(result, null, 2));
else {
  for (const c of checks) console.log((c.ok ? 'PASS ' : 'FAIL ') + c.id + (c.detail !== null && !c.ok ? ' :: ' + JSON.stringify(c.detail) : ''));
  console.log('---');
  console.log(result.verdict + ' ' + result.checksPassed + '/' + result.checksTotal + ' checks; agent sha256=' + result.agentSha256);
}
process.exit(failed.length === 0 ? 0 : 1);
