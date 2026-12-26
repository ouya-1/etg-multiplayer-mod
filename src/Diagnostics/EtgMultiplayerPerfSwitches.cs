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
                CaptureRegisteredPlayerTrail(pair.Value, trailSprite);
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
#if !ETGM_DIFFICULTY_OFFLINE_TEST
        private BepInEx.Logging.ManualLogSource Log;
        private System.IO.StreamWriter fileLog;
        private const int FileLogBufferSize = EtgMultiplayer.ShutdownLogFlow.FileLogBufferSize;
        private const float FileLogFlushSeconds = EtgMultiplayer.ShutdownLogFlow.FileLogFlushSeconds;
        private bool verboseLogs = Environment.GetEnvironmentVariable("ETGM_VERBOSE_LOGS") == "1";
        private string tag = "";
        private BepInEx.Configuration.ConfigEntry<float> cfgLogInterval;
        private sealed class ModLoggingShutdownTailState : EtgMultiplayer.ShutdownLogFlow.State
        {
            internal readonly EtgMultiplayer.ShutdownLogFlow flow = new EtgMultiplayer.ShutdownLogFlow();
        }
        private readonly ModLoggingShutdownTailState modLoggingShutdownTail = new ModLoggingShutdownTailState();

        private bool applicationQuitting;

        private void OpenFileLog()
        {
            try
            {
                fileLog = EtgMultiplayer.ShutdownLogFlow.OpenFileLog();
                Application.logMessageReceived += CaptureNativeFloorError;
            }
            catch (Exception e)
            {
                Log.LogWarning("File log unavailable: " + e.Message);
            }
        }

        private void LogBoth(string msg)
        {
            ProfileLog();
            WriteFileLog(msg, false);
            Log.LogInfo(msg);
        }

        private struct StatusLogSample
        {
            public string Text;
            public float RepeatAt;
        }

        private void LogStatusSample(ref StatusLogSample sample, string message, float now, bool canRepeat)
        {
            if (EtgMultiplayer.ShutdownLogFlow.ShouldLog(ref sample.Text, ref sample.RepeatAt, message, now, canRepeat, verboseLogs)) LogBoth(message);
        }
        private void LogCritical(string msg)
        {
            ProfileLog();
            WriteFileLog(msg, true);
            Log.LogError(msg);
        }
        private void WriteFileLog(string msg, bool immediate)
        { modLoggingShutdownTail.flow.WriteFileLog(ref fileLog, Log, msg, immediate); }
        private void TickFileLog(float dt)
        { modLoggingShutdownTail.flow.TickFileLog(ref fileLog, Log, dt); }
        private void FlushFileLog()
        { modLoggingShutdownTail.flow.FlushFileLog(ref fileLog, Log); }
        private void DisableFileLog(System.IO.IOException error)
        { modLoggingShutdownTail.flow.DisableFileLog(ref fileLog, Log, error); }
        private void CloseFileLog(string message)
        { modLoggingShutdownTail.flow.CloseFileLog(ref fileLog, Log, message); }
        // Closed set for the [diag] drop group: ExpectedPoseDropTokenCount is an independent
        // literal so deleting a branch must fail the offline gate instead of shrinking it.
        private static readonly string[] PoseDropTokens = new string[]
        { "slot", "foot", "fin", "env", "cHost", "cOwn", "cId", "hLink", "hBind", "hId" };
        private const int ExpectedPoseDropTokenCount = 10;
        private string DescribePoseDrops()
        {
            long[] values = new long[]
            {
                poseDropSlot, poseDropFootprint, poseDropNonFinite, poseDropEnvelope,
                poseDropClientNotHost, poseDropClientOwnSlot, poseDropClientIdentity,
                poseDropHostLink, poseDropHostBinding, poseDropHostIdentity
            };
            return EtgMultiplayer.ShutdownLogFlow.DescribePoseDrops(values, PoseDropTokens);
        }
        private static uint DatagramLossOf(Peer peer)
        { return EtgMultiplayer.ShutdownLogFlow.DatagramLossOf(peer); }
        private string DescribeDatagramLoss()
        { return modLoggingShutdownTail.flow.DescribeDatagramLoss(modLoggingShutdownTail, peers); }
        private void TickLog(float dt)
        {
            bool detailed = verboseLogs || perfReportAlways;
            if (!modLoggingShutdownTail.flow.ShouldReport(modLoggingShutdownTail, dt, detailed, link, peers.Count, cfgLogInterval)) return;
            if (detailed) LogDiagnosticSnapshot();
            LogBoth("LINK tag=" + (tag.Length > 0 ? tag : "-") + " link=" + link
                + " peers=" + peers.Count + " " + DescribePeerLinks());
        }

        private void LogDiagnosticSnapshot()
        {
            GameManager gm = null;
            try { gm = GameManager.Instance; } catch { }

            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.Append("[diag] tag=" + (tag.Length > 0 ? tag : "-"));
            sb.Append(", link=" + link);
            sb.Append(", listen=" + boundPort);
            sb.Append(", hosting=" + hosting);
            sb.Append(", mySlot=" + mySlot);
            sb.Append(", peers=" + peers.Count);
            sb.Append(", remotes=" + remotePlayers.Count + ", ghosts=" + ghosts.Count);
            foreach (KeyValuePair<int, Peer> kv in remotePlayers)
            {
                Peer p = kv.Value;
                sb.Append(" [s").Append(kv.Key).Append(" char=").Append(p.charIdentity);
                if (p.hasPos) sb.Append(" ").Append(p.lastPos.ToString("F1"));
                sb.Append(" seq=").Append(p.poseGate.Watermark.HasPoseSeq
                    ? p.poseGate.Watermark.PoseSeq.ToString() : "-");
                sb.Append(" rx=" + poseRxBySlot[kv.Key]
                    + " rev=" + p.poseGate.Watermark.Revisions
                    + " dup=" + p.poseGate.Watermark.DuplicateRejects
                    + " stale=" + p.poseGate.Watermark.StaleRejects
                    + " nsRej=" + p.poseGate.Watermark.NamespaceRejects
                    + " disc=" + p.poseGate.Watermark.Discontinuities
                    + " rst=" + p.poseGate.Watermark.Resets
                    + " lastReject=" + (p.poseGate.Watermark.LastRejectReason.Length > 0
                        ? p.poseGate.Watermark.LastRejectReason : "-"));
                if (p.originBinding != 0u) sb.Append(" ob=").Append(p.originBinding);
                // 2026-10-27 播放缓冲：当前播放延迟 / 迟到量估计（毫秒）。
                if (p.playoutClock.Started)
                    sb.Append(" po=").Append(Mathf.RoundToInt(p.playoutClock.Delay * 1000f))
                        .Append("/").Append(Mathf.RoundToInt(p.playoutClock.Lateness * 1000f));
                PlayerVitals vitals;
                if (playerVitals.TryGetValue(kv.Key, out vitals))
                    sb.Append(" off=").Append(vitals.hitboxOffset.ToString("F2"));
                sb.Append("]");
            }
            sb.Append(", staleSeq=" + stalePlayerStateRejects);
            // 2026-10-27：远端身体渲染路径帧数（插值/缓冲见底外推/旧外推路径）与断流期间保住的敌人副本次数。
            sb.Append(", playout=" + playoutInterpolatedFrames + "/" + playoutExtrapolatedFrames + "/" + playoutLegacyFrames
                + " heldInOutage=" + enemyReplicasHeldInOutage);
            // 现场闪烁归因：`bodyHidden` = 我上报过多少条"身体被藏"的包，`invuln` = 其中处于无敌帧的条数。
            sb.Append(", bodyHidden=" + bodyHiddenSamples + "/invuln:" + bodyHiddenInvulnSamples);
            // P3-2 诊断：回收请求 / 无描述符销毁 / 移除到达 三个计数，定位 D 端幽灵的最后一环。
            { int recent = 0, total = 0; long maxPoses = 0; float now = Time.unscaledTime;
                foreach (KeyValuePair<int, EnemyState> pe in enemyStates)
                { if (pe.Value == null) continue; total++; if (now - pe.Value.lastPoseAt < 1f) recent++;
                  if (pe.Value.poses > maxPoses) maxPoses = pe.Value.poses; }
                sb.Append(", p32=stale:" + staleReplicaRequests + "/discard:" + enemyReplicasDiscarded
                + "/rmArr:" + enemyRemoveArrivals + "/rmSend:" + enemyRemovalResendsSent
                + "/fb:" + replicaDiscardFallbacks + "/rep:" + total + "/recent:" + recent + "/maxPoses:" + maxPoses
                + "/hostPruned:" + hostDeadReplicaPruned); }
            sb.Append(", " + DescribeBossRx());
            sb.Append(", r2=envRej:" + envelopeRejects + "/sess:" + envelopeSessionRejects
                + "/floor:" + envelopeFloorRejects + "/orig:" + envelopeOriginRejects
                + "/wire:" + wireSessionRejects + " barePose:" + barePoseRejects
                // 按家族细分：goop 操作包在会话/楼层门里被丢了几个（`goop=431/431` 这类"自报已应用"
                // 的读数看不出这一层，而丢掉的 id 一旦被主机 journal 修剪就再也回不来了）。
                + "/goRs:" + envSessionGoopOpRejects + "/goRf:" + envFloorGoopOpRejects
                + " dupSample:" + duplicatePlayerSamples + " poseOrig:" + poseOriginRejects
                + " poseSess:" + poseSessionRejects + " nsReset:" + poseNamespaceResets
                + " poseTx=" + poseTx + " heartbeatAttempts=" + heartbeatAttempts
                + " poseGate=" + poseGate + " sendAccumulator="
                + sendAccumulator.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)
                + " sendTargets=" + sendTargets.Count
                + " sameRev=" + sameRevAccepted
                + " poseDrop=" + DescribePoseDrops()
                + " envPoseIn:" + envelopedPosePacketsIn + "/out:" + envelopedPosePacketsOut);
            sb.Append(", r3=" + DescribeIncomeState());
            sb.Append(", hh=recv" + hostHitRequestsReceived + ":none" + hostHitNoSuchEnemy
                + ":floor" + hostHitWrongFloor + ":gone" + hostHitActorGone + ":dead" + hostHitEnemyDead
                + ":noCol" + hostHitNoCollider + ":unk" + hostHitUnexplained
                + ":nosess" + pendingEnemyHitsDroppedNoSession);
            sb.Append(", is=host" + instantSlowHostApplied + ":client" + instantSlowClientApplied
                + ":relay" + instantSlowRelayed + ":dup" + instantSlowDuplicates
                + ":bad" + instantSlowInvalid + ":exp" + instantSlowRejectedClient
                + ":pend" + pendingInstantSlow.Count);
            if (hostHitUnexplained > 0) sb.Append(" hhLast[").Append(hostHitUnexplainedLast).Append("]");
            // P6-2/P3-1: the death-descriptor counters had no periodic output, so the actual
            // loss rate was invisible (diag only carried dsum=unbound).  They are published
            // here so "the animation played wrong because the descriptor was lost" can be
            // told apart from "the descriptor arrived and was applied".
            sb.Append(" dedx=sent").Append(deathDescriptorsSent)
                // #205：碎片簇事实计数（捕获/发送；接收侧计数见 SHARD-FX 日志行）。
                .Append(":shrd").Append(shardBurstsCaptured)
                // E7 诊断（只读）：`sent` 只在 `BroadcastWorldPacket` 之后无条件累加，
                // 因此它**不能**证明包真的出去了；`ns` 是 `WrapWorldPacket` 因会话闸门返回 null 的次数，
                // `res` 是冗余重播实际发出的次数（F.17 读到 4）。
                .Append(":ns").Append(worldPacketsDroppedNoSession)
                .Append(":res").Append(deathDescriptorResendsSent)
                // E7：被会话/纪元门按类型丢掉的死亡描述符数（永久计数，清会话不清零）。
                .Append(":edr").Append(envDeathEpochRejectsEver)
                .Append(":app").Append(deathDescriptorsApplied)
                .Append(":miss").Append(deathDescriptorMisses)
                .Append(":lgc").Append(deathLegacyPlays)
                .Append(":dir").Append(deathDirectionalPlays)
                .Append(":ang").Append(deathAnglePlays)
                // 第 27 轮续⑭：**无描述符**（死亡包丢了）时按尸体自身朝向解析成功的次数 ——
                // 这些以前一律落进 `lgc`（固定 22.5° 的 legacy 顺序），修好之后应当出现在这里。
                .Append(":fbk").Append(deathFacingPlays)
                .Append(":fbp").Append(deathLastFallbackPath)
                // P3-1 验收的"三类完整度逐类断言"（方向 / 冻结 / 碎裂）：前两类已有 `dir`/`ang`，
                // 冻结/碎裂/快速碎裂原先只有内部计数、周期 diag 读不到 ⇒ 补进这一行（只读、不改变行为）。
                .Append(":frz").Append(deathVariantFreezePlays)
                .Append(":sht").Append(deathVariantShatterPlays)
                .Append(":qsh").Append(deathVariantQuickShatterPlays)
                .Append(":pend").Append(pendingDeathDescriptors.Count)
                // These three only ever grew before this: "the descriptor arrived late and was
                // written off against its own tombstone" and "it never arrived" were one number
                // in a run.  `:grace` is opened/resolved/expired.
                .Append(":tomb").Append(deathDescriptorsTombstoned)
                .Append(":ddrop").Append(deathDescriptorsDropped)
                .Append(":grace").Append(corpseGraceOpened).Append("/").Append(corpseGraceResolved)
                .Append("/").Append(corpseGraceExpired)
                // #205/#212：同步终局的捕获/发布数 —— 两者相等才说明每条捕获都带出了描述符。
                .Append(":fin").Append(finalizedDeathCaptures).Append("/").Append(finalizedDeathPublishes)
                .Append(":disc").Append(enemyReplicasDiscarded)
                .Append(":res").Append(deathDescriptorResendsSent)
                // W-1：死亡可靠流（消费/挂起/去重/拒收/补发/越过 + ACK 三计数），定长无界风险。
                .Append(' ').Append(DescribeDeathStream());
            sb.Append(", card=").Append(cardRefreshDiag)
                .Append(", wipe=").Append(coopWipeReleases).Append("[").Append(coopDeathVerdict).Append("]")
                .Append(", dsum=").Append(deathSummaryReport).Append(" open=").Append(deathSummaryOpenReport)
                .Append(" seen=").Append(deathSummaryPagesSeenMax).Append("/").Append(deathSummaryPagesSeen).Append(" sw=").Append(deathSummarySwitches)
                .Append(" rb=").Append(deathSummaryRebuilds).Append(" slots=").Append(deathSummarySlots);
            sb.Append(" rs=pkt").Append(runStatsPacketsReceived).Append(":after")
                .Append(runStatsPacketsAfterFinal).Append(":hwp").Append(hwpStatsEntered)
                .Append(":disp").Append(runStatsDispatchReached);
            sb.Append(" app=try").Append(statsApplyAttempts).Append(":stale").Append(statsApplyStale)
                .Append(":ok").Append(statsIdentitiesApplied).Append(" last[").Append(statsApplyLast).Append("]");
            sb.Append(" st=bc").Append(statsBroadcasts).Append(":chg").Append(statsChangedRecordsLast)
                .Append("/").Append(statsChangedRecordsMax).Append(":sent").Append(statsRecordsSent);
            sb.Append(" post=calls").Append(damagePostfixCalls).Append(":nost").Append(damagePostfixNoState)
                .Append(":zero").Append(damagePostfixZeroApplied).Append(" last[").Append(damagePostfixLastSeen).Append("]");
            sb.Append(" attr[").Append(hostAttributionLast).Append(" tot=")
                .Append(hostAttributionTotal.ToString("0.##",
                    System.Globalization.CultureInfo.InvariantCulture)).Append("]");
            sb.Append(", r3c=" + DescribeIncomeCounters());
            sb.Append(", g=" + DescribeGoopCounters());
            sb.Append(", cells=" + DescribeGoopCellDigest());
            sb.Append(", " + DescribeEnemyStatus());
            // #240：血量镜像的取证计数（tx 三路 / rx / 落写 / 拒收 / 待定 / 日志行数）。
            sb.Append(", " + DescribeEnemyHealth());
            // #207：子相位通道的取证计数（tx / rx / 落写 / 拒收 / 未知路径·clip / 待定 / 日志行数）。
            sb.Append(", " + DescribeEnemyChildAnim());
            sb.Append(", " + DescribeHelicopterDeath());
            sb.Append(", pkc=" + DescribePickupCounters());
            // #319：销毁路径 parent-room 失效计数。逐次 miss 由 RetirePedestalView 打
            // [diag] pedestal-retire 行；这里进周期收据，值自最近一次 ClearPedestalViews 起算。
            sb.Append(", pdRet=" + pedestalRetireRoomMissing);
            sb.Append(", env=" + DescribeEnvironmentIndex());
            sb.Append(", " + DescribeReplicaPresentation());
            sb.Append(", " + DescribeRemoteGuns());
            sb.Append(", " + DescribePresentation());
            sb.Append(", " + DescribeThrowPath());
            sb.Append(", costume=swaps" + costumeSwaps + ":miss" + costumeMissing);
            sb.Append(", snap=tx" + snapChunksSent + ":rx" + snapRxCount + ":inv" + snapInvalidCount
                + ":unf" + snapUndefinedFlagCount + ":read" + snapReadFromSocket);
            // Sizes of the long-lived containers, so a 20-minute soak's managed growth can be
            // attributed to a map (or ruled out) instead of guessed at.  These are sizes, not
            // cumulative counters - a bounded session shows flat numbers here.
            sb.Append(", maps=es" + enemyStates.Count + ":pp" + pendingEnemyPoses.Count
                + ":ps" + pendingEnemySpawns.Count + ":rp" + projectilesState.remoteProjectiles.Count
                + ":pk" + netPickupsById.Count + ":ts" + teammateShots.Count
                + ":ms" + missingEnemyIds.Count);
            // #282: 客机 DOWN 期间 0x30 记录只进 pending 却不再 materialize（本地玩家倒地 -> 就绪闸）。
            // 有界只读计数：每 5s 的 [diag] 里做一次 <=PendingCapacity(512) 项的扫描，无分配；wire/Rev 不变。
            int pendingStuck = 0, pendingAliveStuck = 0;
            {
                float pendingNow = Time.unscaledTime;
                foreach (KeyValuePair<uint, NetworkProjectile> pendingEntry in projectilesState.pendingProjectiles)
                {
                    NetworkProjectile pendingState = pendingEntry.Value;
                    if (pendingState == null) continue;
                    float pendingAge = pendingNow - pendingState.receivedAt;
                    if (pendingAge <= PendingProjectilePolicy.TemplateDeadlineSeconds) continue;
                    pendingStuck++;
                    if (pendingNow - pendingState.lastPacket <= 0.75f)       // 仍在收包刷新
                        pendingAliveStuck++;
                }
            }
            sb.Append(", t282=down" + (localDowned ? 1 : 0) + ":pst" + (pendingStartSeen ? 1 : 0)
                + ":pend" + projectilesState.pendingProjectiles.Count + ":prep" + projectilesState.preparedProjectiles.Count
                + ":stuck" + pendingStuck + ":alive" + pendingAliveStuck
                + ":cg" + workGovernor.CreateGranted(FrameWorkGovernor.CreateClassProjectile)
                + "/" + workGovernor.CreateDeferredItems(FrameWorkGovernor.CreateClassProjectile)
                + "/" + workGovernor.CreateQuotaFor(FrameWorkGovernor.CreateClassProjectile));
            sb.Append(", shots=tx" + playerShotFramesSent + "/" + playerShotEndsSent
                + ":rx" + playerShotSnapshotsReceived + ":obj" + teammateShotsCreated
                + ":end" + teammateShotsEnded + ":cs" + remoteCasingsSpawned
                // P3-2: why a local projectile did not enter 0x77 (seen-but-not-ready /
                // template-unresolved) and how many tiled sprites are now captured.
                + ":nrdy" + playerShotNotReady + ":unr" + playerShotUnresolved
                + ":tiled" + playerShotTiledCaptured
                // The silently-dropped half: `nospr` is a *player* projectile whose body is not
                // a tk2d sprite at all (no representation in this frame format), `own`/`beam`
                // are the two deliberate skips, `rxpf`/`rxsv` are descriptions that arrived but
                // resolve to no prefab / to a prefab with no sprite on the receiving side.
                + ":nospr" + playerShotNoSprite + ":own" + playerShotForeignOwner
                + ":beam" + playerShotBeamSkipped + ":rxpf" + playerShotNoPrefab
                + ":rxsv" + playerShotNoVisual
                // Frames replayed after a shot ended but before its ending was announced: the
                // recovery a one-snapshot shot (a charged projectile that dies on contact) needs.
                + ":rply" + playerShotReplayFramesSent
                // 第 16 轮：收端三处"能整条丢掉"的闸（此前无计数器 ⇒ "帧没到"与"到了被闸掉"分不开）。
                // 判据（runId 20260921-053137-276 的 `no-replica`/bee 分诊）：任一值在涨 ⇒ 按该闸修；
                // `rx` 在涨而三者恒 0 ⇒ 帧根本没到 ⇒ 走发送/路由。
                + ":frj" + shotFrameRejected + ":latch" + shotEndedLatchDrops + ":cap" + shotCapacityDrops
                // 第 22 轮：收端**剩下的三个静默闸**（头部/乱序/描述变更）——`frj/latch/cap` 全 0 也不再
                // 等于"帧到了"：三者任一在涨就说明帧到了却被闸掉（`:hdr` 还带主机中继的二阶效应）。
                + ":hdr" + shotHeaderRejected + ":seq" + shotStaleSequenceDrops + ":desc" + shotDescriptionDrops);
            // P4-1/P4-2 (D17/D36): the effective global enemy-bullet-speed multiplier and the
            // inputs that decide it.  D17 requires ×1.3 (NOT the ×1.3^4 = ×2.856 the stat
            // product would give if four players carried the modifier in one process) and D36
            // requires the coop 0.9 compensation to be absent.  Reading the game's own
            // effective value (Projectile.EnemyBulletSpeedMultiplier) is what makes this
            // checkable in a live run instead of inferred from the source.
            sb.Append(", ebs=").Append(Projectile.EnemyBulletSpeedMultiplier.ToString("0.###"))
                .Append(":turbo").Append(GameManager.IsTurboMode ? 1 : 0)
                .Append(":type").Append(gm != null ? (int)gm.CurrentGameType : -1)
                .Append(":stat").Append(PlayerStats.GetTotalEnemyProjectileSpeedMultiplier().ToString("0.###"))
                .Append(":coop").Append(gm != null && gm.CurrentGameType == GameManager.GameType.COOP_2_PLAYER
                    ? gm.COOP_ENEMY_PROJECTILE_SPEED_MULTIPLIER.ToString("0.###") : "1")
                .Append(":health").Append(gm != null && gm.CurrentGameType == GameManager.GameType.COOP_2_PLAYER
                    ? gm.COOP_ENEMY_HEALTH_MULTIPLIER.ToString("0.###") : "1")
                // `sec` proves the stat product has a single factor in this topology: the mod
                // never leaves a real SecondaryPlayer behind, so GetTotalEnemyProjectileSpeed
                // Multiplier() cannot become a product of four players' modifiers.
                // `p1` is this machine's own player's modifier - the one the vanilla
                // UpdateTurboModeStats writes when Turbo is on.
                .Append(":sec").Append(gm != null && gm.SecondaryPlayer != null ? 1 : 0)
                .Append(":p1").Append(gm != null && gm.PrimaryPlayer != null
                    ? gm.PrimaryPlayer.stats.GetStatValue(PlayerStats.StatType.EnemyProjectileSpeedMultiplier)
                        .ToString("0.###") : "-");
            // P5-1：每槽位的 Curse 与四人均值（`D34` 的 Mimic 输入；`*` = 该槽位当前不在场，
            // 不计入均值）。放在周期 diag 里，才能从一次实跑里读出"各端 Curse 是否真的分开"。
            sb.Append(", curse=").Append(DescribeCurseAuthority());
            sb.Append(", mimic=").Append(DescribeMimicAuthority());
            // P5-10：Magnificence 的两个分量、降级计数与同步计数（四人共享一个计数器的读数）。
            sb.Append(", mag=").Append(DescribeMagnificence());
            // P5-26：Jammed 的掷点/命中/强制/重放读数（四人 Curse 均值只算一次的缓存命中也在里面）。
            sb.Append(", jam=").Append(DescribeJammed());
            // P5-5：LotJ 的 present/探针/计数（探针把清单那条 A 级争点的实测答案带出来）。
            sb.Append(", lotj=").Append(DescribeLordOfTheJammed());
            // 清单条目：`DescribeShrines()` 此前**零调用点**（四端读不到神龛计数）；`DescribeHeartStorage()`
            // 只在事件点打印过（`EtgMultiplayerHeartStorage.cs:321/448/481`），周期行同样读不到。
            // 两者都是定长计数器（`shrine[...]` + 定长 `shrineLedger` / `heart[...]` + 定长槽位表），
            // 进周期 `[diag]` 行不会产生变长输出。
            sb.Append(", ").Append(DescribeShrines());
            sb.Append(", ").Append(DescribeHeartStorage());
            // P5-19①：地图点选传送的八个只读计数（`maptp=executed/granted/rejected/timeouts/
            // visitedRefused/staleVerdicts/requestsSent/retries`）—— 定长计数器，与上面两条同理
            // 进周期行（四端实跑要能从日志读到"已访问拒绝"与"事务放行"的次数）。
            sb.Append(", ").Append(DescribeMapTeleport());
            // P5-4：本机观测到的属性重算次数 / 其中提前触发上报的次数（离散事件 -> 立即上报）。
            sb.Append(", recalc=").Append(statRecalcObserved).Append('/').Append(statRecalcPushes);
            // P6-1：副本动画器查找次数（改前≈每帧×副本数）与 `Reinitialize()` 次数（改前同上）。
            sb.Append(", replicas=anim").Append(replicaAnimatorLookups).Append(":reinit").Append(replicaReinitializes)
                .Append(":animOn").Append(replicaAnimatorEnabled).Append(":nudge").Append(replicaFrameNudges)
                .Append(":resync").Append(replicaBodyResyncs).Append(":fauOff").Append(replicaForceUpdateCleared);
            sb.Append(", send=try" + sendAttempts + ":err" + sendErrors
                + ":notConn" + sendNotConnected + ":wouldBlk" + sendWouldBlock + ":notAttempted" + sendNotAttempted
                + ":badPkt" + sendInvalidPackets + ":drop" + sendDropped
                + ":unknown" + sendUnknownOpcodes + ":bcast" + broadcastPeerSends + "/skip" + broadcastPeerSkips
                // P3 §8.4：`untolDrop` = 本地丢掉的**不可丢**数据报（SDK 不补发），`untolEsc` = 由此
                // 触发的断开/重同步次数，`bulkPaused` = 因目标连接背压而暂停的新 Bulk 数（不是丢弃）。
                + ":untolDrop" + untoleratedDrops + "/esc" + untoleratedDropEscalations
                + ":bulkPaused" + sendBulkPaused
                // P4 §10.5：`ckptPass` = 检查点整趟交出去的次数，`ckptPassSup` = 被"SDK 会自己重传"
                // 规则抑制掉的重复整趟数（不是丢弃：数据仍在同一传输实体里）。
                + ":ckptPass" + checkpointSenderPasses + "/sup" + checkpointSenderPassSuppressed);
            // 第 24 轮（规格 B②，纯读数，一行可 grep）：`seat`=主机侧已释放的座位数（显式离开），
            // `blk`=本端离开后 `SendTo` 挡下的发送次数（证明"一切上行静默"），
            // `ign`=本端离开后丢掉的入站包数（证明不再被会话内消息驱动/拉回）。
            sb.Append(", leave=seat" + peerSeatsReleased + ":blk" + nativeLeaveSendsBlocked
                + ":ign" + nativeLeaveIgnoredPackets);
            sb.Append(", scene=" + (gm != null ? (gm.IsLoadingLevel ? "loading" : "ready") : "menu"));
            sb.Append(", local=" + (gm != null && gm.PrimaryPlayer != null
                ? "(" + lastLocalPos.x.ToString("F1") + "," + lastLocalPos.y.ToString("F1") + ")"
                  + " off=" + (gm.PrimaryPlayer.specRigidbody != null
                      ? (gm.PrimaryPlayer.specRigidbody.GetUnitCenter(ColliderType.HitBox)
                          - (Vector2)gm.PrimaryPlayer.transform.position).ToString("F2")
                      : "-")
                : "absent"));
            sb.Append(", tp=phys" + (udpTransport == null ? 0 : udpTransport.PhysicalReceives)
                + ":defer" + (udpTransport == null ? 0 : udpTransport.DeferredDrains)
                + ":refused" + (udpTransport == null ? 0 : udpTransport.ReceivesRefusedClosed)
                // 第 16 轮：`WSAECONNRESET` 那条静默分支（会连队列里的数据报一起丢）现在有读数。
                + ":rset" + (udpTransport == null ? 0 : udpTransport.ReceivesConnectionReset)
                + ":sent" + (udpTransport == null ? 0 : udpTransport.SendsSent)
                + ":sfail" + (udpTransport == null ? 0 : udpTransport.SendsFailed)
                + ":notup" + packetsOutDroppedNoTransport);
            sb.Append(", rx=" + packetsIn + "(" + positionPacketsIn + " pos), tx=" + packetsOut);
            sb.Append(", deferred=").Append(deferredDatagrams.Count);
            if (deferredDatagrams.Count != 0)
                sb.Append(" headMs=").Append(Math.Max(0, (long)(ProfileSeconds(profileClock.ElapsedTicks - deferredDatagrams.Peek().ReceivedTicks) * 1000)));
            if (udpTransport != null) udpTransport.AppendReceivePressure(sb);
            ITransport steam = SelectedSteamTransportInstance();
            if (steam is SteamSocketsTransport) ((SteamSocketsTransport)steam).AppendReceivePressure(sb);
            else if (steam is SteamP2PTransport) ((SteamP2PTransport)steam).AppendReceivePressure(sb);
            // V-1②：逐连接的"对端自报发送数 − 本端解出数"（钳 0）。这是内核/网络/解析前丢弃的
            // 唯一用户态口径：Windows 读不到 `SO_RCVBUF` 溢出计数，只能让对端自报。
            sb.Append(", lost=").Append(DescribeDatagramLoss());
            // V-1②：缺计数尾（旧格式 24..27 字节心跳）的**接收次数**。与 `lost=` 必须并排读：
            // `lost=0` 且有 `hbNoCount>0` 说明对端根本没在报数（旧端/旧格式），不是"零丢包"。
            sb.Append(", hbNoCount=").Append(heartbeatCountAbsent);
            LogBoth(sb.ToString());
        }
        private static void NotePeerTrace(Peer peer, byte type, byte channel, bool tx)
        { EtgMultiplayer.ShutdownLogFlow.NotePeerTrace(peer, type, channel, tx, LinkTraceSize); }
        private static string ChannelLabel(byte channel)
        { return EtgMultiplayer.ShutdownLogFlow.ChannelLabel(channel); }
        private void AppendPeerTrace(System.Text.StringBuilder sb, Peer peer)
        { modLoggingShutdownTail.flow.AppendPeerTrace(sb, peer, LinkTraceSize); }
        private void AppendPeerLink(System.Text.StringBuilder sb, PeerHandle handle, Peer peer, float now)
        { modLoggingShutdownTail.flow.AppendPeerLink(sb, handle, peer, now); }
        private string DescribePeerLinks()
        { return modLoggingShutdownTail.flow.DescribePeerLinks(modLoggingShutdownTail, peers); }

        // 第 16 轮：`Connection expired` 那一刻把现场固定下来（**只读**，不改控制流）。
        // 一条日志要答完三个问题：最后一条来自它的消息是什么/什么时候/哪条通道；本端最后一次发给它
        // 是什么时候；这段静默里本端 socket 的真实形状（还在不在收、有没有被拒/reset、内核里还剩多少
        // 字节、有没有源不匹配的包被丢）。第 15 轮 altboss 的线索正是在这一点上断掉的。
        private void DumpLinkLedger(Peer expiring, string reason)
        {
            float now = Time.unscaledTime;
            System.Text.StringBuilder sb = new System.Text.StringBuilder(640);
            sb.Append("LINK-EXPIRED reason=").Append(reason)
                .Append(" tag=").Append(tag.Length > 0 ? tag : "-")
                .Append(" link=").Append(link)
                .Append(" nowMs=").Append((now * 1000f).ToString("0"))
                .Append(" frame=").Append(Time.frameCount)
                .Append(" dtMs=").Append((Time.unscaledDeltaTime * 1000f).ToString("0.0"))
                .Append(" sinceLastRxMs=").Append((sinceLastRx * 1000f).ToString("0"));
            if (expiring != null)
            {
                sb.Append(' ');
                AppendPeerLink(sb, expiring.handle, expiring, now);
                if (expiring.handle.endpoint != null && udpTransport != null)
                    sb.Append(' ').Append(udpTransport.DescribeLink(expiring.handle));
            }
            LogBoth(sb.ToString());
            sb.Length = 0;
            sb.Append("LINK-EXPIRED   local phys=").Append(udpTransport == null ? 0 : udpTransport.PhysicalReceives)
                .Append(" refused=").Append(udpTransport == null ? 0 : udpTransport.ReceivesRefusedClosed)
                .Append(" rset=").Append(udpTransport == null ? 0 : udpTransport.ReceivesConnectionReset)
                .Append(" deferred=").Append(udpTransport == null ? 0 : udpTransport.DeferredDrains)
                .Append(" sendTry=").Append(sendAttempts).Append(" sendErr=").Append(sendErrors)
                .Append(" sendNotConn=").Append(sendNotConnected).Append(" sendWouldBlk=").Append(sendWouldBlock)
                .Append(" sendNotAttempted=").Append(sendNotAttempted)
                .Append(" sendBadPkt=").Append(sendInvalidPackets).Append(" sendDrop=").Append(sendDropped)
                .Append(" sendUnknown=").Append(sendUnknownOpcodes)
                // P3 §8.4：`sendBulkPaused` = 因目标连接被 SDK 回压而暂停的新 Bulk（返回 WouldBlock，
                // 不是丢弃）；`untolDrop` = 本地丢掉的**不可丢**数据报，`untolEsc` = 由此升级的次数。
                .Append(" sendBulkPaused=").Append(sendBulkPaused)
                .Append(" untolDrop=").Append(untoleratedDrops).Append(" untolEsc=").Append(untoleratedDropEscalations)
                // P4 §10.5：检查点整趟数与被抑制的重复整趟数（Sockets + 连接健康时由 SDK 负责重传）。
                .Append(" ckptPass=").Append(checkpointSenderPasses)
                .Append(" ckptPassSuppressed=").Append(checkpointSenderPassSuppressed)
                .Append(" recvFatal=").Append(receiveFatal).Append(" recvRejected=").Append(receiveRejected)
                // §8.3：批量读的物理收包与 staging 残留分开报，二者相加才是"读进本进程"的总量。
                .Append(" recvPhys=").Append(receivePhys).Append(" recvStaged=").Append(receiveStaged)
                .Append(" recvStagedFrames=").Append(receiveStagedFrames)
                .Append(" broadcastSkip=").Append(broadcastPeerSkips)
                .Append(" notransport=").Append(packetsOutDroppedNoTransport)
                // R14：`PendingBytes` 已退出控制流契约，这里只报 UDP 的"内核还剩多少字节"。
                .Append(" pending=").Append(UsesUdpTransport && udpTransport != null
                    ? udpTransport.PendingBytes : 0)
                .Append(" srcMismatch=").Append(srcMismatch)
                // 第 16 轮：这一窗的积压/丢包形状。"先来一大波、然后彻底失聪"与"一直零丢失、
                // 到某一刻戛然而止"是两种不同的机理，这两个计数就是它们的分界线。
                .Append(" pumpOverflow=").Append(pumpOverflow)
                .Append(" pumpHardStop=").Append(pumpHardStop)
                .Append(" kernelPeak=").Append(profileQueueDepthMax)
                .Append(" deferredPeak=").Append(pumpLeftoverPeak)
                .Append(" peers=").Append(peers.Count);
            LogBoth(sb.ToString());
            sb.Length = 0;
            sb.Append("LINK-EXPIRED   trace ");
            AppendPeerTrace(sb, expiring);
            LogBoth(sb.ToString());
            LogBoth("LINK-EXPIRED   ledger " + DescribePeerLinks());
            FlushFileLog();
        }
#endif
    }
}
