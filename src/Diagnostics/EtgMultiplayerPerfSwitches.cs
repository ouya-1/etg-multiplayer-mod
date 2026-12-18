using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // #304 P2 (plan B4260D5B, section 2): scan cadence + allocation-free sprite enumeration.
    //
    // DEFAULT (ETGM_PERF_P2 unset): InstallPerfP2 returns before touching Harmony, so the original
    // TickPlayerMeshes/DiscoverLocalPlayerMeshes byte code and its 0.05 s call cadence are not
    // patched and the hot path carries no extra branch. playerMeshTimer is never modified.
    //
    // ENABLED (ETGM_PERF_P2=1, read once at startup): two Harmony prefixes are installed by
    // InstallPerfP2 at the same point as the existing player-mesh hooks:
    //   * TickPlayerMeshes  -> PerfP2TickPrefix runs an INDEPENDENT 0.10 s scan timer
    //                          (playerMeshScanTimer) that calls DiscoverLocalPlayerMeshesListReuse.
    //   * DiscoverLocalPlayerMeshes -> PerfP2DiscoverPrefix returns false, so the legacy 0.05 s
    //                          discovery call inside TickPlayerMeshes is suppressed; the send
    //                          pass and the 0x7A ends pass still run on the untouched
    //                          playerMeshTimer = ProjectileSnapshotInterval (0.05 s) cadence.
    //
    // F3: the shipped UnityEngine.dll exposes GetComponentsInChildren<T>(bool, List<T>); that was
    // verified with a minimal C# compile against EtG_Data\Managed (evidence:
    // build/lane-304/probe-api/ApiProbe.cs + ApiProbe.dll + compile log), so the scan writes into
    // the reused list and allocates no per-projectile array. No sprite content is cached (F2):
    // every scan re-enumerates the children, so a Beam/trail child added after warm-up is seen at
    // the next scan; the only P2 cache is the per-trail tk2dBaseSprite memo in PlayerTrailSource.
    //
    // F4: install/uninstall entry points are InstallPerfP2(Harmony) (startup, fail-closed),
    // SetPerfP2Patched(bool) (A/B segment boundary, cold path) and PerfP2Receipt() (one receipt
    // line for probe/minos). A failed unpatch is reported as BLOCKED(p2-unpatch-failed) and the
    // caller must stop (SetPerfP2Patched returns false).
    //
    // F1: the trail memo is cleared by PerfP2ForgetTrailSprites from ForgetReusedPlayerMeshes
    // BEFORE its own early return, and ForgetLocalPlayerMesh counts PerfP2MeshForgets before its
    // TryGetValue return. Both counters are exported by PerfP2Receipt.
    public partial class EtgMultiplayerPlugin : FloorTransitionTrace.IOutput,
        TickSectionObserver.ITiming, TickSectionObserver.IHeapProbe, TickSectionObserver.IWindowOutput
    {
        internal const float PerfP2ScanInterval = 0.10f;
        internal static readonly bool PerfP2Requested = ReadPerfSwitch("ETGM_PERF_P2");
        internal static readonly bool PerfP2EquivRequested = ReadPerfSwitch("ETGM_PERF_P2_EQUIV");

        // Cold-path state: read by tests/RealPlayPerfAb.cs and PerfP2Receipt only.
        private static Harmony perfP2Harmony;
        private static bool perfP2Patched;
        private static bool perfP2InstallFailed;
        private static bool perfP2UnpatchBlocked;
        private static int perfP2InstallAttempts;
        private static int perfP2InstallFailures;
        internal static long PerfP2Scans;
        internal static long PerfP2SuppressedLegacyScans;
        internal static long PerfP2ReuseInvalidations;
        internal static long PerfP2MeshForgets;
        private static long perfP2ScanErrors;
        private static string perfP2LastScanException = "";
        private static string perfP2LastInstallException = "";
        private static string perfP2LastUnpatchException = "";

        // Only read/written by the patched scan pass (and the equivalence sampler).
        private float playerMeshScanTimer;
        private readonly List<tk2dBaseSprite> perfP2SpriteScratch = new List<tk2dBaseSprite>();

        private static bool ReadPerfSwitch(string name)
        {
            try { return Environment.GetEnvironmentVariable(name) == "1"; }
            catch (Exception) { return false; }
        }

        private static void LogPerfP2(string text)
        {
            EtgMultiplayerPlugin mod = Instance;
            if (mod != null) mod.LogBoth("PERF-P2 " + text);
        }

        // B1-b: never reduce a scan exception to its type name. The receipt carries the type, the
        // original message and the first stack line so the failure is visible without native logs.
        private static string PerfP2ExceptionText(Exception e)
        {
            string stack = e.StackTrace;
            string first = "";
            if (!string.IsNullOrEmpty(stack))
            {
                int end = stack.IndexOfAny(new char[] { '\r', '\n' });
                first = end < 0 ? stack : stack.Substring(0, end);
            }
            return e.GetType().Name + ": " + e.Message + " | " + first;
        }

        private static string PerfP2Escape(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            return value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", " ").Replace("\n", " ");
        }

        private static MethodInfo PerfP2TickTarget()
        {
            return AccessTools.Method(typeof(EtgMultiplayerPlugin), "TickPlayerMeshes");
        }

        private static MethodInfo PerfP2DiscoverTarget()
        {
            return AccessTools.Method(typeof(EtgMultiplayerPlugin), "DiscoverLocalPlayerMeshes");
        }

        private static bool PerfP2PrefixOwned(MethodInfo target)
        {
            if (perfP2Harmony == null || target == null) return false;
            Patches info = Harmony.GetPatchInfo(target);
            if (info == null || info.Prefixes == null) return false;
            foreach (Patch patch in info.Prefixes)
                if (patch.owner == perfP2Harmony.Id) return true;
            return false;
        }

        private static bool PerfP2PatchesPresent()
        {
            return PerfP2PrefixOwned(PerfP2TickTarget()) || PerfP2PrefixOwned(PerfP2DiscoverTarget());
        }

        private static void ApplyPerfP2Patches()
        {
            MethodInfo prefix = typeof(EtgMultiplayerPlugin).GetMethod("PerfP2TickPrefix",
                BindingFlags.Static | BindingFlags.NonPublic);
            MethodInfo discoverPrefix = typeof(EtgMultiplayerPlugin).GetMethod("PerfP2DiscoverPrefix",
                BindingFlags.Static | BindingFlags.NonPublic);
            if (prefix == null || discoverPrefix == null) throw new MissingMethodException("PerfP2 prefix");
            perfP2Harmony.Patch(PerfP2TickTarget(), prefix: new HarmonyMethod(prefix));
            perfP2Harmony.Patch(PerfP2DiscoverTarget(), prefix: new HarmonyMethod(discoverPrefix));
        }

        // Idempotent unpatch: returns true only when none of our prefixes remain. Every failure keeps
        // type+message+stack-first-line in perfP2LastUnpatchException so the probe receipt can show it.
        private static bool RemovePerfP2Patches()
        {
            if (perfP2Harmony == null) return true;
            string error = "";
            MethodInfo tick = PerfP2TickTarget();
            MethodInfo discover = PerfP2DiscoverTarget();
            try
            {
                if (tick != null) perfP2Harmony.Unpatch(tick, HarmonyPatchType.Prefix, perfP2Harmony.Id);
            }
            catch (Exception e) { error = PerfP2ExceptionText(e); }
            try
            {
                if (discover != null) perfP2Harmony.Unpatch(discover, HarmonyPatchType.Prefix, perfP2Harmony.Id);
            }
            catch (Exception e) { if (error.Length == 0) error = PerfP2ExceptionText(e); }
            bool present;
            try { present = PerfP2PatchesPresent(); }
            catch (Exception e) { present = true; if (error.Length == 0) error = PerfP2ExceptionText(e); }
            if (present)
            {
                perfP2LastUnpatchException = error.Length > 0 ? error : "patches-still-present";
                return false;
            }
            if (error.Length > 0) perfP2LastUnpatchException = "warning: " + error;
            return true;
        }

        // F4 startup entry: called once from InstallPlayerMeshHooks. Unset switch = no patch.
        internal static void InstallPerfP2(Harmony harmony)
        {
            if (!PerfP2Requested) return;
            perfP2Harmony = harmony;
            perfP2InstallAttempts++;
            try
            {
                ApplyPerfP2Patches();
                perfP2Patched = true;
                LogPerfP2("install=patched scanInterval=" + PerfP2ScanInterval.ToString("F2", CultureInfo.InvariantCulture)
                    + " sendIntervalUnchanged=0.05");
            }
            catch (Exception e)
            {
                perfP2InstallFailures++;
                perfP2InstallFailed = true;
                perfP2Patched = false;
                perfP2LastInstallException = PerfP2ExceptionText(e);
                try { RemovePerfP2Patches(); } catch (Exception) { }
                LogPerfP2("installFailed failClosed=true error=" + perfP2LastInstallException);
            }
        }

        // F4 A/B entry: toggle at a cold segment boundary. Never throws; false means the caller
        // must stop (install failed, or BLOCKED(p2-unpatch-failed)).
        internal static bool SetPerfP2Patched(bool enabled)
        {
            if (!PerfP2Requested || perfP2InstallFailed) return false;
            if (enabled == perfP2Patched) return true;
            try
            {
                if (enabled)
                {
                    if (PerfP2PatchesPresent()) { perfP2Patched = true; return true; }
                    ApplyPerfP2Patches();
                    perfP2Patched = true;
                }
                else
                {
                    if (!PerfP2PatchesPresent()) { perfP2Patched = false; return true; }
                    if (!RemovePerfP2Patches())
                    {
                        perfP2UnpatchBlocked = true;
                        perfP2Patched = true;
                        LogPerfP2("BLOCKED(p2-unpatch-failed) " + perfP2LastUnpatchException);
                        return false;
                    }
                    perfP2Patched = false;
                }
                EtgMultiplayerPlugin mod = Instance;
                if (mod != null) mod.playerMeshScanTimer = 0f;
                return true;
            }
            catch (Exception e)
            {
                perfP2InstallFailures++;
                perfP2InstallFailed = true;
                perfP2Patched = false;
                perfP2LastInstallException = PerfP2ExceptionText(e);
                try { RemovePerfP2Patches(); } catch (Exception) { }
                LogPerfP2("switchFailed failClosed=true error=" + perfP2LastInstallException);
                return false;
            }
        }

        internal static string PerfP2Receipt()
        {
            string state = perfP2UnpatchBlocked ? "BLOCKED(p2-unpatch-failed)"
                : perfP2InstallFailed ? "installFailed"
                : perfP2Patched ? "patched"
                : PerfP2Requested ? "not-installed" : "off";
            return "PERF-P2 state=" + state
                + " requested=" + (PerfP2Requested ? "1" : "0")
                + " equiv=" + (PerfP2EquivRequested ? "1" : "0")
                + " patched=" + (perfP2Patched ? "1" : "0")
                + " installFailed=" + (perfP2InstallFailed ? "1" : "0")
                + " installAttempts=" + perfP2InstallAttempts.ToString(CultureInfo.InvariantCulture)
                + " installFailures=" + perfP2InstallFailures.ToString(CultureInfo.InvariantCulture)
                + " scans=" + PerfP2Scans.ToString(CultureInfo.InvariantCulture)
                + " suppressedLegacyScans=" + PerfP2SuppressedLegacyScans.ToString(CultureInfo.InvariantCulture)
                + " reuseInvalidations=" + PerfP2ReuseInvalidations.ToString(CultureInfo.InvariantCulture)
                + " meshForgets=" + PerfP2MeshForgets.ToString(CultureInfo.InvariantCulture)
                + " scanErrors=" + perfP2ScanErrors.ToString(CultureInfo.InvariantCulture)
                + " lastScanException=\"" + PerfP2Escape(perfP2LastScanException) + "\""
                + " lastInstallException=\"" + PerfP2Escape(perfP2LastInstallException) + "\""
                + " lastUnpatchException=\"" + PerfP2Escape(perfP2LastUnpatchException) + "\"";
        }

        // Runs before TickPlayerMeshes. The original body still executes (sends/ends stay on
        // playerMeshTimer = 0.05 s); only the discovery cadence is driven from here.
        private static bool PerfP2TickPrefix(EtgMultiplayerPlugin __instance, float dt)
        {
            if (!perfP2Patched || __instance == null) return true;
            try
            {
                if (!__instance.sessionStarted || !__instance.CanCreateEnemyDummies()) return true;
                __instance.playerMeshScanTimer -= dt;
                if (__instance.playerMeshScanTimer > 0f) return true;
                __instance.playerMeshScanTimer = PerfP2ScanInterval;
                PerfP2Scans++;
                if (__instance.LocalVitalsReady()) __instance.DiscoverLocalPlayerMeshesListReuse();
            }
            catch (Exception e)
            {
                perfP2ScanErrors++;
                perfP2LastScanException = PerfP2ExceptionText(e);
                LogPerfP2("scanError keptOriginalPath=true error=" + perfP2LastScanException);
            }
            return true;
        }

        // Suppresses the legacy 0.05 s discovery call while the optimized scan is installed.
        private static bool PerfP2DiscoverPrefix()
        {
            if (!perfP2Patched) return true;
            PerfP2SuppressedLegacyScans++;
            return false;
        }

        // P2 scan body: unified with Batch 2 (#12/#10) event-driven localBeamRegistry +
        // non-beam trail/tiled-sprite reuse pass, fixing the missing !customBody guard.
        private void DiscoverLocalPlayerMeshesListReuse()
        {
            DiscoverLocalPlayerMeshesFromRegistry(true);
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            foreach (Projectile projectile in StaticReferenceManager.AllProjectiles)
            {
                if (projectile == null || !projectile.gameObject.activeInHierarchy || projectile.Owner != player
                    || ShadowDrawsPlayerShot(player, projectile)) continue;
                if (projectile.GetComponent<BeamController>() != null) continue;
                tk2dBaseSprite body = PlayerShotSprite(projectile);
                bool customBody = body is tk2dTiledSprite;
                NetworkProjectile description = null;
                perfP2SpriteScratch.Clear();
                projectile.GetComponentsInChildren<tk2dBaseSprite>(true, perfP2SpriteScratch);
                for (int i = 0; i < perfP2SpriteScratch.Count; i++)
                {
                    tk2dBaseSprite sprite = perfP2SpriteScratch[i];
                    if (sprite == null) continue;
                    if ((!customBody && sprite == body) || (!customBody && (body == null || body.Collection == null))) continue;
                    CaptureLocalPlayerMesh(projectile, sprite, ref description);
                }
            }
            scratchTrailSnapshot.Clear();
            foreach (KeyValuePair<TrailController, PlayerTrailSource> entry in localPlayerTrails) scratchTrailSnapshot.Add(entry);
            foreach (KeyValuePair<TrailController, PlayerTrailSource> pair in scratchTrailSnapshot)
            {
                if (pair.Key == null) { localPlayerTrails.Remove(pair.Key); continue; }
                tk2dBaseSprite trailSprite = pair.Value.trailSprite;
                if (trailSprite == null)
                {
                    trailSprite = pair.Key.GetComponent<tk2dBaseSprite>();
                    pair.Value.trailSprite = trailSprite;
                }
                CaptureLocalPlayerMesh(pair.Value.projectile, trailSprite, ref pair.Value.description);
            }
            perfP2SpriteScratch.Clear();
        }

        // F1 hook body: clear the trail-sprite memo for a pooled projectile. Called from
        // ForgetReusedPlayerMeshes before its "no local meshes" early return.
        private void PerfP2ForgetTrailSprites(Projectile projectile)
        {
            PerfP2ReuseInvalidations++;
            foreach (KeyValuePair<TrailController, PlayerTrailSource> pair in localPlayerTrails)
                if (pair.Value.projectile == projectile) pair.Value.trailSprite = null;
        }

        // ---- slot 定义 -------------------------------------------------------
        // slot id 的**数值顺序就是 Update 里的调用顺序**，也是输出顺序：两条链上
        // 每个 tick 都占一行（即使 n=0 也打），这样主机与客机的日志可以逐行对齐 diff。
        // 区间口径与 `EtgMultiplayerMod.cs` 的 `ProfileMark` 边界严格一致：
        //   session = `ProfileMark("net")` 之后到 `ProfileMark("session")` 之前的全部 tick；
        //   tail    = `ProfileMark("world")` 之后到 `ProfileMark("tail")` 之前的全部 tick。
        // `tests/test_tick_sections.ps1` 会校验"区间内每个 tick 都被埋点、顺序与名字一致"。
        private const int TickSlotNativeSessionExit = 0;
        private const int TickSlotNativeSessionExitTeardown = 1;
        private const int TickSlotPeerMaintenance = 2;
        private const int TickSlotRecoveryBarrier = 3;
        private const int TickSlotParticipantHello = 4;
        private const int TickSlotClientRecovery = 5;
        private const int TickSlotHostCheckpoints = 6;
        private const int TickSlotNetworkEmulation = 7;
        private const int TickSlotSend = 8;
        private const int TickSlotSession = 9;
        private const int TickSlotSteamBridge = 10;
        private const int TickSlotGroundLootSweep = 11;
        private const int TickSlotFoyerLobby = 12;
        private const int TickSlotFoyerGate = 13;
        private const int TickSlotPlayerName = 14;
        private const int TickSlotPauseMenuLabel = 15;
        private const int TickSlotReopenNetworkMenu = 16;
        private const int TickSlotFoyerRestart = 17;
        private const int TickSlotNativeKeyRebind = 18;
        private const int TickSlotExitGate = 19;
        private const int TickSlotMasteryAndHiddenFloor = 20;
        private const int TickSlotSharedPickups = 21;
        private const int TickSlotCurrency = 22;
        private const int TickSlotGoop = 23;
        private const int TickSlotGoopResend = 24;
        private const int TickSlotGoopRequest = 25;
        private const int TickSlotGoopRepair = 26;
        private const int TickSlotGoopBaselineOutbox = 27;
        private const int TickSlotServiceCatalogBroadcast = 28;
        private const int TickSlotGoopBaselineInstall = 29;
        private const int TickSlotPickupSharingInput = 30;
        private const int TickSlotDropInfoText = 31;
        private const int TickSlotPickupHighlight = 32;
        private const int TickSlotSettlement = 33;
        private const int TickSlotFlipMonitor = 34;
        private const int TickSlotProcessTransportRecovery = 35;
        // session 段是 [0, SessionCount)，tail 段是 [SessionCount, Count)。
        private const int TickSlotSessionCount = TickSectionObserver.TickSlotSessionCount;
        private const int TickSlotCount = TickSectionObserver.TickSlotCount;
        private const int TickAllocSlotWindow = 36;
        private const int TickAllocSlotKeyConflictNotice = 37;
        private const int TickAllocSlotGodMode = 38;
        private const int TickAllocSlotSteamSocketsFlow = 39;
        private const int TickAllocSlotRecoveryBeforeReceive = 40;
        private const int TickAllocSlotPumpReceive = 41;
        private const int TickAllocSlotRecoveryAfterReceive = 42;
        private const int TickSectionNonNestedSlotCount = TickSectionObserver.TickSectionNonNestedSlotCount;
        private const int TickAllocSlotCheckpointLayoutHash = TickSectionObserver.TickAllocSlotCheckpointLayoutHash;
        private const int TickSectionSlotCount = TickSectionObserver.TickSectionSlotCount;
        private static readonly bool tickSectionAllocEnabled =
            Environment.GetEnvironmentVariable("ETGM_TICK_ALLOC") == "1";
        private const double TickSectionBucketMs = TickSectionObserver.TickSectionBucketMs;
        private const int TickSectionBuckets = TickSectionObserver.TickSectionBuckets;
        // 明细行的累计行数上限：400 行可容纳 10 个窗口 × 37 行。用完即只留汇总行。
        // `ETGM_TICK_DETAIL_LINES` 只决定运行时用哪个上限，不设时逐位等于本常量（#272m / C1）。
        private const int TickSectionDetailLineBudget = 400;
        private static readonly int tickSectionDetailLineBudget = ResolveTickDetailLineBudget();
        private static int ResolveTickDetailLineBudget()
        {
            string raw = Environment.GetEnvironmentVariable("ETGM_TICK_DETAIL_LINES");
            int lines;
            if (!string.IsNullOrEmpty(raw) && int.TryParse(raw, out lines) && lines >= 0 && lines <= 4000)
                return lines;
            return TickSectionDetailLineBudget;
        }

        // ---- world 段（#272m / C2-c；默认关：ETGM_TICK_WORLD=1 才启用） --------------------
        // session|tail 的 slot、名字表、明细预算与 `worst=` 语义独立：这里是
        // 一套平行结构，输出独立的 `TICKSW …` 行。env 未设 ⇒ 不读时钟、不记账、不出行。
        // 只覆盖 `ProfileMark("rooms")` -> `ProfileMark("world")` 之间的 tick。`TickNetworkRooms` /
        // `TickRoomVisibilityDiagnostic` 落在上一段 `rooms` 相位，**不在此段**（否则 residualW 偏小）。
        // 常量名以 `WorldTickSlot` 开头，名字表用 `worldSlotNames`：两者都不含 `TickSlot`/
        // `tickSectionNames` 字样，避免被 `tests/test_tick_sections.ps1` 的形状检查误命中。
        private static readonly bool worldTickSectionEnabled =
            Environment.GetEnvironmentVariable("ETGM_TICK_WORLD") == "1";
        private const int WorldTickSlotBossAssemblies = 0;
        private const int WorldTickSlotRoomPresentation = 1;
        private const int WorldTickSlotEnvironment = 2;
        private const int WorldTickSlotShrines = 3;
        private const int WorldTickSlotHeartStorage = 4;
        private const int WorldTickSlotMineCart = 5;
        private const int WorldTickSlotDoorLock = 6;
        private const int WorldTickSlotChestCarry = 7;
        private const int WorldTickSlotMapTeleport = 8;
        private const int WorldTickSlotDeferredBlanks = 9;
        private const int WorldTickSlotActiveItemRequests = 10;
        private const int WorldTickSlotActiveItemShield = 11;
        private const int WorldTickSlotDamageCredit = 12;
        private const int WorldTickSlotPrune = 13;
        private const int WorldTickSlotSummonedEntities = 14;
        private const int WorldTickSlotFlushSlowHandler = 15;
        private const int WorldTickSlotBlankRelay = 16;
        private const int WorldTickSlotSpectrePhase = 17;
        private const int WorldTickSlotCount = TickSectionObserver.WorldTickSlotCount;
        private const int WorldTickSectionBuckets = TickSectionObserver.WorldTickSectionBuckets;
        private const double WorldTickSectionBucketMs = TickSectionObserver.WorldTickSectionBucketMs;
        private const int WorldTickDetailLineBudget = TickSectionObserver.WorldTickDetailLineBudget;   // 19 行/窗 ⇒ 21 窗；独立于既有预算

        // Native diagnostic readers look these names up on the plugin itself.
        private static readonly string[] preTickSectionNames = TickSectionObserver.preTickSectionNames;
        private static readonly string[] tickSectionNames = TickSectionObserver.tickSectionNames;
        private static readonly string[] worldSlotNames = TickSectionObserver.worldSlotNames;

        // Keep the instance and reflected tickTail.<counter> paths, including the floor trace.
        private sealed class TickSectionsTailState : TickSectionObserver.State
        {
            internal readonly FloorTransitionTrace.State floorTrace = new FloorTransitionTrace.State();
        }
        private readonly TickSectionsTailState tickTail = new TickSectionsTailState();

        long TickSectionObserver.ITiming.ElapsedTicks { get { return profileClock.ElapsedTicks; } }
        int TickSectionObserver.ITiming.Frame { get { return Time.frameCount; } }
        float TickSectionObserver.ITiming.Realtime { get { return Time.realtimeSinceStartup; } }
        double TickSectionObserver.ITiming.Milliseconds(long ticks) { return ProfileSeconds(ticks) * 1000.0; }
        long TickSectionObserver.IHeapProbe.ReadUsedBytes() { return GC.GetTotalMemory(false); }
        bool TickSectionObserver.IWindowOutput.IsClient { get { return IsClient; } }
        int TickSectionObserver.IWindowOutput.Frames { get { return profileFrames; } }
        void TickSectionObserver.IWindowOutput.WriteLine(string line) { LogBoth(line); }

        // 既有 `ProfileMark` 聚合相位的窗口值（秒 -> ms）；未记录时为 0。
        double TickSectionObserver.IWindowOutput.PhaseMilliseconds(string phase)
        {
            double seconds;
            return profileTotals.TryGetValue(phase, out seconds) ? seconds * 1000.0 : 0.0;
        }

        // 关闭时连时钟都不读：env 与 `profileEnabled` 的判断在读取之前（同一表达式短路）。
        private long WorldTickSectionBegin()
        {
            return TickSectionObserver.WorldBegin(worldTickSectionEnabled && profileEnabled, this);
        }

        private void WorldTickSectionEnd(int slot, long startTicks)
        {
            TickSectionObserver.WorldEnd(tickTail, slot, startTicks, worldTickSectionEnabled && profileEnabled, this);
        }

        private double WorldTickQuantile(int slot, double quantile)
        {
            return TickSectionObserver.WorldTickQuantile(tickTail, slot, quantile);
        }

        private void ReportWorldTickSection(double window)
        {
            TickSectionObserver.ReportWorld(tickTail, window, worldTickSectionEnabled && profileEnabled, this, this);
        }

        // Keep the nested overload calls: the native span probe patches the out/three-argument pair.
        private long TickSectionBegin()
        {
            return TickSectionBegin(out tickTail.tickSectionHeapStart);
        }

        private long TickSectionBegin(out long heapStart)
        {
            return TickSectionObserver.Begin(tickTail, profileEnabled, tickSectionAllocEnabled, this, this, out heapStart);
        }

        private void TickSectionEnd(int slot, long startTicks)
        {
            TickSectionEnd(slot, startTicks, tickTail.tickSectionHeapStart);
        }

        private void TickSectionEnd(int slot, long startTicks, long heapStart)
        {
            TickSectionObserver.End(tickTail, slot, startTicks, heapStart, profileEnabled, tickSectionAllocEnabled, this, this);
        }

        private double TickSectionQuantile(int slot, double quantile)
        {
            return TickSectionObserver.TickSectionQuantile(tickTail, slot, quantile);
        }

        private void ReportTickSections(double window)
        {
            TickSectionObserver.Report(tickTail, window, profileEnabled, tickSectionAllocEnabled, tickSectionDetailLineBudget, this, this);
        }

        private void ResetTickSectionWindow()
        {
            TickSectionObserver.Reset(tickTail, worldTickSectionEnabled);
        }

        private void BeginFloorTransitionTrace(FloorDescriptor floor)
        {
            TraceFloorTransition("superseded", true);
            if (!IsClient || !sessionStarted || floor == null) return;
            FloorTransitionTrace.Begin(tickTail.floorTrace, floor.epoch, floor.generation, floor.scene, wireSessionId);
            TraceFloorTransition("descriptor-accepted");
        }

        private void TraceFloorTransitionPacket(byte type, FloorPacketTraceGate gate)
        {
            FloorTransitionTrace.Packet(tickTail.floorTrace, type, gate);
        }

        private void TraceFloorTransition(string stage, bool terminal = false)
        {
            FloorTransitionTrace.Record(tickTail.floorTrace, stage, terminal, this);
        }

        void FloorTransitionTrace.IOutput.WriteFloorTransition(string line, int tracedFloor)
        {
            string details;
            try
            {
                details = " snapshotFloor=" + clientGenAuthFloor + " snapshotEpoch=" + clientGenAuthEpoch
                    + " chunks=" + clientGenAuthReceived + "/" + (clientGenAuthChunks == null ? 0 : clientGenAuthChunks.Length)
                    + " snapshotComplete=" + clientGenAuthComplete
                    + " snapshotReady=" + ClientGenAuthorityReadyForFloor(tracedFloor)
                    + FloorTransitionTrace.MissingChunks(clientGenAuthChunks)
                    + " followDelay=" + followLoadTimer.ToString("0.000", CultureInfo.InvariantCulture)
                    + " nativeLoad=" + (clientLoadingFloor != null)
                    + " lastFollowed=" + lastFollowedFloor + " pendingStart=" + pendingStartSeen
                    + " " + NativeFloorReadyBreakdown(currentFloorDescriptor)
                    + " nativeStages=[" + NativeGenerationTraceSummary() + "]";
            }
            catch (Exception error) { details = " detailError=" + error.GetType().Name; }
            LogBoth(line + details);
        }
    }
}
