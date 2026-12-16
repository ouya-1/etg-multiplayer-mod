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
    public partial class EtgMultiplayerPlugin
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

    }
}
