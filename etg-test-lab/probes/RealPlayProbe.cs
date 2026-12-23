using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using BepInEx;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

[BepInPlugin("com.local.etg.realplayprobe", "Isolated Real Play Probe", "1.0.0")]
[BepInDependency(EtgMultiplayerPlugin.PluginGuid)]
public sealed partial class RealPlayProbe : BaseUnityPlugin
{
    private string root, output, role;
    private string[] roles;
    private bool tableTesting;
    private float nextHeartbeat;
    private StreamWriter trace, frameTiming;
    // B1/B2 (#259): opt-in per-frame table for projectile-case launches + its status receipt.
    private bool frameTimingEnabled;
    private int frameTimingRows;
    private int frameTimingWrittenRows;
    private int frameTimingFirstFrame = -1;
    private int frameTimingLastFrame = -1;
    private long previousFrameTick;
    private int fullRunFrameRate, fullRunFrameRateFrames, fullRunFrameRateCorrections;
    // #270: probe-side capture profile (Full = legacy; Performance = light; Motion = diagnostic).
    private string captureProfile;
    private bool captureProfileExplicit;
    private bool captureProfileCloseWritten;
    private int teammateCaptureHookCount;
    // #23: GC.GetTotalMemory(false) 在 Unity 旧 Mono 上是 used-size 估计
    // （mono_gc_get_used_size = mono_gc_get_heap_size - GC_get_free_bytes），不是容量。
    // 把 mono.dll 导出的容量单独读一次，和 used 一起写进 frame-times.tsv 的末尾两列，
    // 才能区分"容量扩张"与"占用增长"；不引入 profiler，也不改任何 GC 参数。
    [System.Runtime.InteropServices.DllImport("mono", EntryPoint = "mono_gc_get_heap_size")]
    private static extern long MonoGcHeapSizeNative();
    private static long ProbeHeapSize()
    {
        try { return MonoGcHeapSizeNative(); } catch (Exception) { return -1L; }
    }
    // #23: 夹具自己的 LateUpdate 分块计时。默认关闭（ETGM_PROBE_CHUNKS=1 才采样），
    // 用一条分支换取"哪一块吃掉了那 200-370 ms"的答案。
    private static readonly bool probeChunks = Environment.GetEnvironmentVariable("ETGM_PROBE_CHUNKS") == "1";
    private static readonly long[] probeChunkAt = new long[10];
    private static int probeChunkLines;
    // #272: 归因臂门控（默认关）。off 时下面三处新增都是死分支：不装组件、不开文件、不读产品字段、不打日志。
    private static readonly bool probeLedger = Environment.GetEnvironmentVariable("ETGM_PROBE_FRAME_LEDGER") == "1";
    // #302 帧尾：复用的 WaitForEndOfFrame 实例（协程只在 ETGM_PHASE_TRACE=1 时启动）。
    private static readonly WaitForEndOfFrame PhaseEndOfFrameWait = new WaitForEndOfFrame();
    private static readonly long[] probeChunkHeap = new long[10];
    private long ledgerInAt, ledgerInUsed, ledgerInCap;
    private static void ChunkStamp(int index)
    {
        if (probeChunks) probeChunkAt[index] = System.Diagnostics.Stopwatch.GetTimestamp();
        if (probeLedger) probeChunkHeap[index] = GC.GetTotalMemory(false);
    }
    private EtgMultiplayerPlugin mod;
    private static RealPlayProbe instance;
    // #216/#217/#220/#236: the teammate-presentation recorder this launch feeds. The class itself
    // (tests/TeammatePresentationCapture.cs) is a RECORDER: it never decides pass/fail and every value
    // it publishes is a reflection read of a field the product already maintains. Only the
    // floor-progression entry constructs it (see Start), so no other launch pays for it.
    private TeammatePresentationCapture teammateCapture;
    // #236: a host-side enemy is a native actor ("BulletManHand(Clone)"); only the client's frozen
    // replica is renamed to "EtgmEnemy_<key>" (src/EtgMultiplayerMod.cs:2360), so a host-side VFX or
    // sound owner had no key at all. The key therefore comes from the product's own identity table,
    // enemyStates (src/EtgMultiplayerMod.cs:875: Dictionary<int, EnemyState>, whose `actor` is the
    // native AIActor at :686 and whose int key is the same id the replica name carries). Everything
    // below is read-only reflection state for that lookup: the table is indexed only when its size
    // changes, and a bounded per-Transform cache keeps the ancestry walk off the per-event path.
    private const int TeammateOwnerCacheLimit = 256;
    private const string TeammateEnemyNamePrefix = "EtgmEnemy_";
    private static readonly Dictionary<Transform, TeammateOwnerTagEntry> teammateOwnerTags =
        new Dictionary<Transform, TeammateOwnerTagEntry>(SameInstance<Transform>.Comparer);
    private static Dictionary<GameObject, int> teammateEnemyIndex;
    private static int teammateEnemyIndexCount = -1;
    private static FieldInfo teammateEnemyStatesField, teammateEnemyActorField;
    private static bool teammateEnemyStatesResolved;
    private readonly Dictionary<Component, Vector3> movingPlacements = new Dictionary<Component, Vector3>();
    [Serializable]
    private sealed class GraphicsEvidence
    {
        public string requested, backendRequested, deviceType, deviceName, deviceVersion, unityVersion;
        public bool multithreaded;
    }
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    // #293: Environment.GetCommandLineArgs() rebuilds the argv array on every call; the process
    // command line never changes, so take it once and keep the legacy first-name/next-token semantics.
    private static string[] commandLineArgs;
    private string Arg(string name)
    {
        string[] args = commandLineArgs;
        if (args == null) commandLineArgs = args = Environment.GetCommandLineArgs();
        int at = Array.IndexOf(args, name);
        return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
    }
    private void Awake()
    {
        instance = this;
        output = Path.GetFullPath(Path.Combine(Paths.BepInExRootPath, ".."));
        if (!File.Exists(Path.Combine(output, "generation-probe-owned.txt")))
            throw new InvalidOperationException("Missing isolated probe ownership marker.");
        passiveClient = Arg("-etgm-passive-client") == "true";
        frameTimingPair = Arg("-etgm-frame-timing-pair") == "true";
        lightRecording = passiveClient || frameTimingPair;
        if (probeLedger && !lightRecording)
        {
            RealPlayFrameLedger.Install(output);
            gameObject.AddComponent<FrameLedgerFirst>();
            gameObject.AddComponent<FrameLedgerLast>();
            StartCoroutine(RealPlayCoroAllocSweep.Track(LedgerCoroBoundary()));
        }
        if (!lightRecording && (Environment.GetEnvironmentVariable("ETGM_PROBE_METHOD_ALLOC") == "1"
            || Environment.GetEnvironmentVariable("ETGM_PROBE_CORO_ALLOC") == "1")) RealPlayMethodAllocSweep.Install();
        if (!lightRecording && Environment.GetEnvironmentVariable("ETGM_PROBE_CORO_ALLOC") == "1") RealPlayCoroAllocSweep.Install();
        root = Path.GetFullPath(Arg("-etgm-real-root"));
        role = Arg("-etgm-tag");
        projectileCaseName = Arg(ProjectileInstanceArenaPlan.CaseArgument);
        projectileInstanceId = Arg("-etgm-projectile-instance");
        projectileArenaArgument = Arg(ProjectileInstanceArenaPlan.RequestArgument);
        if (!String.IsNullOrEmpty(projectileCaseName) && !String.IsNullOrEmpty(projectileInstanceId))
        {
            // The case table and the single-instance observation are separate entries; a
            // mixed launch is rejected before any probe work starts.
            File.WriteAllText(Path.Combine(output, "instance-startup-failure.txt"),
                "Projectile case and projectile instance observation are separate entries.");
            Environment.Exit(86);
            return;
        }
        if (ProjectileInstanceArenaPlan.IsRequested(projectileArenaArgument)
            && !ProjectileInstanceArenaPlan.AdmitsRequest(projectileArenaArgument, projectileInstanceId, projectileCaseName))
        {
            // The deterministic fixture arena belongs to exactly the entries it was frozen for (the
            // two admitted instances and g190's heavy-pressure case); asking for it from any other
            // entry, or with an identity of the other kind, is refused instead of being ignored.
            File.WriteAllText(Path.Combine(output, "instance-startup-failure.txt"),
                "The deterministic fixture arena is admitted only for instance '"
                + ProjectileInstanceArenaPlan.InstanceId + "', '" + ProjectileInstanceArenaPlan.RedShotgunInstanceId
                + "' or case '" + ProjectileInstanceArenaPlan.HeavyPressureCaseId + "', not instance '"
                + (projectileInstanceId ?? "<none>") + "' / case '" + (projectileCaseName ?? "<none>") + "'.");
            Environment.Exit(86);
            return;
        }
        roles = (Arg("-etgm-real-roles") ?? "A,B").Split(',');
        try
        {
            if (!File.Exists(Path.Combine(output, "platform-preloader.txt"))
                || !File.Exists(Path.Combine(output, "save-preloader.txt"))
                || !String.Equals(Path.GetFullPath(SaveManager.SavePath), Path.Combine(output, "save"), StringComparison.OrdinalIgnoreCase)
                || !String.Equals(Path.GetFullPath(SaveManager.OldSavePath), Path.Combine(output, "save-legacy"), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Missing early save/platform isolation");
            ProbePlatformIsolation.Install(typeof(Steamworks.SteamUserStats).Assembly);
            ProbePlatformIsolation.Record(output);
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(output, "isolation-startup-failure.txt"), ex.ToString());
            Environment.Exit(86);
            return;
        }
        ProbeIsolationEvidence.EnsureIsolatedSavePath(output);
        ProbeIsolationEvidence.Record(output);
        SaveManager.PreventMidgameSaveDeletionOnExit = true;
        if (lightRecording)
        {
            AwakePassiveClient();
            return;
        }
        TestDesktopGuard.Install();
        Foyer.DoIntroSequence = false;
        Application.runInBackground = true;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = ProjectileCaseMode || ProjectileInstanceMode
            ? int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture) : 30;
        frameTimingEnabled = Arg("-etgm-frame-times") == "true";
        // #270: capture profile is parsed before the status receipt and any install decision.
        captureProfileExplicit = Arg("-etgm-capture-profile") != null;
        captureProfile = CaptureProfilePlan.Parse(Arg("-etgm-capture-profile"));
        if (captureProfile == null)
        {
            try
            {
                File.WriteAllText(Path.Combine(output, "capture-profile-failure.txt"),
                    "unknown -etgm-capture-profile value: " + (Arg("-etgm-capture-profile") ?? ""));
            }
            catch (Exception) { }
            Log("CAPTURE-PROFILE fatal unknown value=" + (Arg("-etgm-capture-profile") ?? ""));
            Environment.Exit(86);
            return;
        }
        if (Arg("-etgm-gen-trace") == "true") DungeonGenerationTrace.Install(output);
        // #293 b1: the three LateUpdate observers, the PlayerController.Update prefix and the combat
        // tick read these flags every frame; the process command line is immutable, so resolve them once.
        fullRunMode = Arg("-etgm-real-full-run") == "true";
        string frameRateArgument = Arg("-etgm-fullrun-fps");
        if (frameRateArgument != null)
        {
            fullRunFrameRate = int.Parse(frameRateArgument, CultureInfo.InvariantCulture);
            Application.targetFrameRate = fullRunFrameRate;
        }
        combatResponseMode = Arg("-etgm-combat-response") == "true";
        trace = new StreamWriter(Path.Combine(output, "realplay.log"));
        trace.AutoFlush = true;
        frameTiming = new StreamWriter(Path.Combine(output, "frame-times.tsv"));
        // Fixture health is captured exactly once here, in Awake and therefore before any driver's setup
        // can raise a player: that ordering is what makes "the captured value is the player's real value"
        // a property of the construction instead of a convention. At this point GameManager may not even
        // exist yet; the shared apply adopts every later player (and captures it) before it raises it.
        InstanceCaptureFixtureHealth();
        // #238: the gen1/gen2 collection counts and the managed heap total are appended after gc0,
        // so every column an older analyzer already knows keeps its name and its meaning.
        // 第 11 列是 mono_gc_get_heap_size()（容量），与第 10 列的 used 同点采样；
        // 之前数据已经有 11 列而表头只写了 10 列，复核时按列位置读会错位。
        frameTiming.WriteLine("seconds	deltaMs	frame	loading	wallClock	clockText	gc0	gc1	gc2	heapBytes	heapSizeBytes");
        WriteFrameTimingStatus("open");
        if (ProjectileInstanceArenaPlan.IsRequested(projectileArenaArgument)
            && !ProjectileInstanceArena.Request(projectileArenaArgument, projectileInstanceId, new Action<string>(Log)))
        {
            // A requested arena that cannot be installed must fail here: continuing would silently
            // fall back to scanning a natural room, which is exactly what this entry replaces.
            Log("PROJECTILE-INSTANCE-ARENA startup-failure " + ProjectileInstanceArena.LastResult);
            File.WriteAllText(Path.Combine(output, "instance-startup-failure.txt"),
                "The deterministic fixture arena could not be installed: " + ProjectileInstanceArena.LastResult);
            Environment.Exit(86);
            return;
        }
        InstallSteamRelayGuard();
        InstallPickupSweepShareKey();
        InstallCombatProbe();
        // g193 (#23): the teammate-straight case drives the real player gun, so its own press/
        // release consumer is installed only when that case is the one this launch selected.
        InstallTeammateProjectileCaseProbe();
        Harmony observation = new Harmony("com.local.etg.realplay.snapshot");
        // #270: Performance short-circuits every heavy collector at install time; the collector
        // never enters its Install method, so no buffer, writer or Harmony patch is created.
        bool motionCapture = CaptureProfilePlan.AllowsMotion(captureProfile);
        if (motionCapture) InstallProjectileMotionTrace(observation); else CaptureProfileRefuse("projectile-motion-trace");
        if (motionCapture) InstallHybridSourceClock(observation); else CaptureProfileRefuse("hybrid-source-clock");
        // #248：出生组 0x30 两阶段呈现观测（ETGM_BIRTH_GROUP_TRACE 门内零行为）。
        if (motionCapture) InstallBirthGroupTrace(observation); else CaptureProfileRefuse("birth-group-trace");
        // #248c T4：出生组定向注入（ETGM_BIRTH_GROUP_FAULT 门内零行为；与 TRACE 同 collector，Performance 档不装）。
        if (motionCapture) InstallBirthGroupFault(observation);
        // task-55：逐帧弹丸位置采样探针（ETGM_STALL_PROBE=1 门内零行为；#266 G1 判据）。
        if (motionCapture) InstallStallProbe(); else CaptureProfileRefuse("stall-probe");
        // #268 P0（lane 269-A1）：本地 CurrentGun 可见性只读 observer（ETGM_GUN_VIS_PROBE=1 门内零行为）。
        if (motionCapture) InstallGunVisibilityProbe(); else CaptureProfileRefuse("gun-visibility-probe");
        // #247：0x77 逐帧 model trace（env 门内零行为；RF-1）。
        if (motionCapture) InstallPlayerShotModelTrace(observation); else CaptureProfileRefuse("player-shot-model-trace");
        InstallProjectileCaseDiagnostics(observation);
        // #302 Phase 0：tests-only 影子计数采集臂（默认关闭，ETGM_MOD_INSTR=1 才安装）。
        RealPlayModInstrumentation.Install(typeof(EtgMultiplayerPlugin), output, role, LogPublic);
        // #302 phase-trace：tests-only 阶段归因臂（默认关闭，ETGM_PHASE_TRACE=1 才安装）。
        RealPlayFramePhase.Install(typeof(EtgMultiplayerPlugin), typeof(GameManager), output, role, LogPublic);
        RealPlayRecoveryTrace.Install(typeof(EtgMultiplayerPlugin), output, role, LogPublic);
        // #307 命中插桩（默认关闭，ETGM_HIT_TRACE=1 才装任何 patch）。安装结果一行 receipt 进日志：
        // patch 数/失败数与首个失败原因都写在这里，探针不因插桩失败退出，也不静默失败。
        try { Log(RealPlayHitTrace.Install(LogPublic)); }
        catch (Exception hitTraceError) { Log("PERF-HITTRACE install-call-failed " + hitTraceError.GetType().Name); }
        if (RealPlayFramePhase.On)
        {
            Camera.onPreRender += PhaseCameraPreRender;
            Camera.onPostRender += PhaseCameraPostRender;
            Application.onBeforeRender += PhaseApplicationBeforeRender;
            StartCoroutine(PhaseTraceEndOfFrameLoop());
            if (ApproachMode)
            {
                // 定向逼近场景：夹具上限 100、掉血不补，teardown 恢复；不改弹丸 baseData.damage。
                RequestFixtureHealth();
                Log("APPROACH-ENABLED fixtureHealth=" + InstanceFixtureHealth.ToString("F1", CultureInfo.InvariantCulture)
                    + " radiusPx=" + ApproachRadiusPx.ToString("F0", CultureInfo.InvariantCulture)
                    + " bulletsPerWave=" + ApproachBulletsPerWave.ToString(CultureInfo.InvariantCulture));
            }
        }
        if (motionCapture) InstallProjectilePacketObservation(observation); else CaptureProfileRefuse("projectile-packet-observation");
        InstallProjectileInstanceDiagnostics(observation);
        InstallChancebulonMouthDiagnostics(observation);
        InstallBoomerangDiagnostics(observation);
        InstallInputGuidedDiagnostics(observation);
        InstallRobotechDiagnostics(observation);
        InstallInstantRoomDiagnostics(observation);
        InstallGrenadeDiagnostics(observation);
        InstallTachyonDiagnostics(observation);
        InstallInstantSingleDiagnostics(observation);
        InstallRaidenBeamDiagnostics(observation);
        InstallBlackHoleDiagnostics(observation);
        InstallTrailZoneDiagnostics(observation);
        InstallPurpleWizardDiagnostics(observation);
        InstallNegativeSpaceDiagnostics(observation);
        InstallShotgrubDiagnostics(observation);
        InstallDemonWallSpewDiagnostics(observation);
        // #73: this ticket's own diagnostics install; it returns immediately unless
        // projectiletrap-aimed-volley is the instance this launch selected.
        InstallProjectileTrapDiagnostics(observation);
        // #70: this ticket's own diagnostics install; it returns immediately when this instance was
        // not the one the launch selected.
        InstallHelicopterLightningDiagnostics(observation);
        // #71: this ticket has its own diagnostics install; it returns immediately when this instance
        // was not the one the launch selected.
        InstallMeduziStoneEyesDiagnostics(observation);

        InstallLeadMaidenDiagnostics(observation);
        InstallTankTreaderDiagnostics(observation);
        InstallBlueShotgunDiagnostics(observation);
        InstallGatlingGullDiagnostics(observation);
        InstallMineFlayerDiagnostics(observation);
        InstallDragunRocketDiagnostics(observation);
        InstallBossIntroBlobulordDiagnostics(observation);
        InstallBossPresentationBulletKingDiagnostics(observation);
        // #78: the Old King presentation entry's own diagnostic install (tests/RealPlayBossPresentationOldKing.cs).
        // It returns immediately unless this launch selected its instance id.
        InstallBossIntroOldKingDiagnostics(observation);
        // #79: native twins audio/VFX observation; no-op for every other instance.
        RealPlayBossPresentationTwinsCase.InstallNativeObservation(observation);
        // #114 Gunon Past-scene fixture: script-direct PostEvent and boss-music callsites.
        InstallGunonPresentationDiagnostics(observation);
        // #82: this entry's own diagnostic install; a no-op unless this launch selected it.
        InstallBossPresentationBeholsterDiagnostics(observation);
        InstallBhProjectileTrace(observation);
        // #84: the Gorgun/Meduzi presentation entry's own diagnostic install (tests/RealPlayBossPresentationGorgun.cs).
        InstallBossPresentationGorgunDiagnostics(observation);
        // #89: the High Priest presentation entry's own darkness observer (tests/RealPlayBossPresentationHighpriest.cs).
        InstallBossPresentationHighpriestDiagnostics(observation);
        // #91: the Wallmonger presentation entry own diagnostic install (tests/RealPlayBossPresentationWallmonger.cs).
        InstallBossPresentationWallmongerDiagnostics(observation);
        // #87: the Mine Flayer presentation entry's own diagnostic install (tests/RealPlayBossPresentationMineflayer.cs).
        // It returns immediately unless this launch selected its instance id.
        InstallBossPresentationMineflayerDiagnostics(observation);
        // #88: the Treadnaught presentation entry's own diagnostic install (tests/RealPlayBossPresentationTreadnaught.cs).
        // It returns immediately unless this launch selected its instance id.
        InstallBossPresentationTreadnaughtDiagnostics(observation);
        // #90: the Kill Pillars / Boss Statues presentation entry's own arming call (no patch inside).
        InstallBossPresentationKillpillarsDiagnostics(observation);
        // #80: the Gatling Gull presentation entry's own diagnostic install (tests/RealPlayBossPresentationGull.cs).
        // It returns immediately unless this launch selected its instance id.
        InstallBossPresentationGullDiagnostics(observation);
        // #74: this entry's own diagnostic install. It returns immediately unless
        // forge-flame-pipe-contact is the instance this launch selected.
        InstallForgeFlamePipeDiagnostics(observation);
        InstallChainGunnerDiagnostics(observation);
        InstallChainGunnerObserver(observation);
        // #72: this entry's own diagnostic install. It returns immediately unless
        // circleburst-challenge-links is the instance this launch selected.
        InstallCircleBurstDiagnostics(observation);
        InstallCoalPartsDiagnostics(observation);
        // #205: Mouser 死亡碎片簇事实的只读驱动安装；不是本实例启动时直接返回。
        InstallMouserPartsDeathDiagnostics(observation);
        // #68: this entry's own diagnostic install. It returns immediately unless this launch selected
        // metalgearrat-laser-hold, so every other launch's hooks are unchanged.
        InstallMetalGearRatLaserDiagnostics(observation);
        // #193: DynamiteGuy vfx/spark 子物体相位的只读诊断安装；不是本实例启动时直接返回。
        InstallDynamitePartsPoseDiagnostics(observation);
        // #216/#217/#220/#236: the teammate-presentation recorder's read-only hooks. They are installed
        // only when the floor-progression entry is the one this launch selected.
        InstallTeammatePresentationObservation(observation);
        InstallProbeMusicTrace(observation);
        // #238: the per-frame phase peaks come from the product's own frame close, via one Harmony
        // prefix; it is installed here with the other read-only observation hooks.
        InstallFrameSpikeProfileHook(observation);
        if (Arg("-etgm-recovery-completion") == "true") Log("RECOVERY startup room-camera");
        InstallProbeRoomCamera(observation);
        if (Arg("-etgm-recovery-completion") == "true") Log("RECOVERY startup obstacle-trace");
        InstallProbeObstacleTrace(observation);
        if (Arg("-etgm-recovery-completion") == "true") Log("RECOVERY startup death-trace");
        InstallProbeDeathTrace(observation);
        if (Arg("-etgm-recovery-completion") == "true") Log("RECOVERY startup statue-bank");
        InstallProbeStatueBankTrace(observation);
        if (Arg("-etgm-recovery-completion") == "true") Log("RECOVERY startup explosion-trace");
        InstallProbeExplosionTrace(observation);
        if (Arg("-etgm-recovery-completion") == "true") Log("RECOVERY startup statue-vfx");
        InstallProbeStatueVfxTrace(observation);
        InstallRecoveryCompletionProbe(observation);
        InstallRecoveryRestartProbe(observation);
        InstallRecoveryFaultProbe(observation);
        InstallHostContinuationFaultProbe(observation);
        InstallHostRestartProbe(observation);
        InstallHostRestartWorldProbe(observation);
        observation.Patch(AccessTools.Method(typeof(GameManager), "DoSetResolution"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "ClampProbeResolution"));
        observation.Patch(AccessTools.Method(typeof(Dungeon), "FloorReached"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "SnapshotGeneratedObjects"));
        foreach (Type[] args in new Type[][] { Type.EmptyTypes, new Type[] { typeof(Vector2) } })
            observation.Patch(AccessTools.Method(typeof(MinorBreakable), "Break", args),
                postfix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveCandleBreak"));
        useProductClock = Arg("-etgm-clock-source") == "product";
        Log("CLOCK SOURCE " + (useProductClock ? "product" : "probe")
            + " frame-log=probe-sample exact-overlay-sample=" + !useProductClock);
        // #270: start receipt after every install decision and before the clock tail, so Awake still
        // ends with probeClockInitialized (tests/test_probe_clock.ps1 substring).
        WriteCaptureProfile("start");
        probeClockInitialized = true;
    }
    public static void ClampProbeResolution(ref int newWidth, ref int newHeight, ref bool newFullscreen)
    {
        RealPlayProbe p = instance;
        if (p == null) return;
        string size = p.Arg("-etgm-window");
        if (string.IsNullOrEmpty(size)) return;
        string[] parts = size.Split('x');
        int width = int.Parse(parts[0]), height = int.Parse(parts[1]);
        if (newWidth != width || newHeight != height || newFullscreen)
            p.Log("WINDOW-REQUEST native=" + newWidth + "x" + newHeight + " fullscreen=" + newFullscreen
                + " isolated-test=" + size);
        newWidth = width; newHeight = height; newFullscreen = false;
    }
    private static object StateOwner(EtgMultiplayerPlugin plugin, string container)
    {
        FieldInfo field = typeof(EtgMultiplayerPlugin).GetField(container, Hidden);
        return field == null ? plugin : field.GetValue(plugin) ?? plugin;
    }
    private T StateField<T>(string container, string name)
    {
        object owner = container == null ? mod : StateOwner(mod, container);
        Type type = container == null ? typeof(EtgMultiplayerPlugin) : owner.GetType();
        FieldInfo field = AccessTools.Field(type, name);
        if (field != null) return (T)field.GetValue(owner);
        PropertyInfo property = type.GetProperty(name, Hidden);
        if (property == null || !property.CanRead) throw new MissingMemberException(type.FullName, name);
        return (T)property.GetValue(owner, null);
    }
    private T Field<T>(string name)
    {
        // Other RealPlayProbe partials still pass these fields by their original names.
        switch (name)
        {
            case "hostProjectiles": case "remoteProjectiles": case "pendingProjectiles":
            case "hostProjectileIds": case "remoteProjectileIds":
            case "projectileCreateTombstoneSkips": case "projectileCreationFailures":
                return StateField<T>("projectilesState", name);
            case "tableFlipPositions": case "tableRevisions":
            case "environmentStates": case "environmentIndex": case "replayingTrap":
            case "pendingEnvironmentRequests": case "pendingEnvironmentSends":
                return StateField<T>("environmentState", name);
            default:
                return StateField<T>(null, name);
        }
    }
    private void LateUpdate()
    {
        if (lightRecording)
        {
            LatePassiveClient();
            return;
        }
        if (fullRunFrameRate != 0)
        {
            if (Application.targetFrameRate != fullRunFrameRate || QualitySettings.vSyncCount != 0)
                fullRunFrameRateCorrections++;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = fullRunFrameRate;
            fullRunFrameRateFrames++;
        }
        ChunkStamp(0);
        if (probeLedger) { ledgerInAt = System.Diagnostics.Stopwatch.GetTimestamp(); ledgerInUsed = GC.GetTotalMemory(false); ledgerInCap = ProbeHeapSize(); }
        long tick = System.Diagnostics.Stopwatch.GetTimestamp();
        // #307/#308：命中计数与 armId 必须在本帧写行之前取走（行 N 覆盖 [lateStart(N-1), lateStart(N))），
        // 放在 PhaseTraceLateStart 之后会把本帧事件写进下一行（off-by-one）。
        if (RealPlayFramePhase.On)
        {
            PhaseTraceHitAndArmTick();
            PhaseTraceLateStart(tick);
        }
        int gc0 = GC.CollectionCount(0);
        if (RealPlayNativeGc.On) RealPlayNativeGc.LateStart(tick);
        double frameMs = RecordFrameTiming(tick, gc0);
        OnScreenAbTick(Time.frameCount, Time.realtimeSinceStartup);
        PerfAbTick(Time.frameCount, Time.realtimeSinceStartup);
        StallProbeObserveFrame();
        // #302 Phase 0：帧尾写 mod-instr 行并在 Tick 内切 on/off 段（仅 Installed 时执行）。
        if (RealPlayModInstrumentation.Installed)
        {
            bool modInstrReady = false;
            try { modInstrReady = GameManager.HasInstance && !GameManager.Instance.IsLoadingLevel; } catch (Exception) { }
            RealPlayModInstrumentation.Tick(Time.frameCount, Time.realtimeSinceStartup, modInstrReady);
        }
        // #268 P0：本地持枪可见性逐帧采样/沿（默认零行为；与 frame-times.tsv 同帧同 real seconds 口径）。
        GunVisibilityObserveFrame();
        if (RealPlayFramePhase.On)
        {
            int enemyProjectiles, playerProjectiles, otherProjectiles;
            float nearestEnemyDistPx;
            int enemyWithin64;
            bool hasEnemyTarget;
            PhaseTraceCountProjectiles(out enemyProjectiles, out playerProjectiles, out otherProjectiles,
                out nearestEnemyDistPx, out enemyWithin64, out hasEnemyTarget);
            RealPlayFramePhase.MarkProjectileCounts(enemyProjectiles, playerProjectiles, otherProjectiles);
            RealPlayFramePhase.MarkProjectileProximity(nearestEnemyDistPx, enemyWithin64, hasEnemyTarget);
            PhaseTraceApproachTick(Time.realtimeSinceStartup);
        }
        previousFrameTick = tick;
        ChunkStamp(1);
        // #241: the stall detector runs every frame (it has to: the first frame after a stall is the
        // only frame that can see the gap), while the periodic FOCUS line is written from the ~1 s
        // heartbeat block below, so the two share the same cadence as the rest of the diagnostics.
        ObserveFrameFocus(Time.realtimeSinceStartup, frameMs);
        ChunkStamp(2);
        // The shared fixture-health path runs here, in the same per-frame dispatch as the observers and
        // with no phase gate: a driver that requested the window (RequestFixtureHealth) keeps every
        // player alive for the whole run, including after the game re-applies real health on a floor or
        // session reset, so a downed player can no longer end an observation window early. It is a no-op
        // until a driver requests it, so launches with no fixture window (full-run acceptance runs) are
        // untouched.
        InstanceApplyFixtureHealth();
        ChunkStamp(3);
        ObserveProjectileCaseFrame(tick, gc0);
        ChainGunnerObserverSampleFrame();
        ObserveProjectileInstanceFrame();
        ObserveChancebulonMouthFrame();
        ObserveBoomerangFrame();
        ObserveInputGuidedFrame();
        ObserveRobotechFrame();
        ObserveInstantRoomFrame();
        ObserveGrenadeFrame();
        ObserveTachyonFrame();
        ObserveInstantSingleFrame();
        ObserveRaidenBeamFrame();
        ObserveBlackHoleFrame();
        ObserveTrailZoneFrame();
        ObserveProjectileMotionFrame();
        SafeObserveResponseFrame();
        ObserveCombatResponseFrame();
        ObserveFullRunBossPresentation();
        ObserveFullRunRushFrames();
        ObserveFullRunBossExit();
        // #270 H10: the 10 Hz enemy-laser re-enumeration is a heavy collector; Performance skips it.
        if (CaptureProfilePlan.AllowsMotion(captureProfile)) ObserveEnemyLaserPresentation();
        ChunkStamp(4);
        // #53/#54/#55/#56: the purple wizard driver's own per-frame sampler. It is called from the
        // same LateUpdate dispatch the other presentation observers use, and it returns
        // immediately when that driver is not the one this launch selected.
        if (PurpleWizardMode) ObservePurpleWizardFrame();
        // #64/#65: the DraGun negative-space driver's own per-frame sampler. It is called from the same
        // LateUpdate dispatch the other presentation observers use and returns immediately when that
        // driver is not the one this launch selected.
        if (NegativeSpaceMode) ObserveNegativeSpaceFrame();
        if (ShotgrubMode) ObserveShotgrubFrame();
        if (DemonWallSpewMode) ObserveDemonWallSpewFrame();
        // #73: this ticket's own per-frame sampler; a no-op unless projectiletrap-aimed-volley is the
        // instance this launch selected.
        if (ProjectileTrapMode) ObserveProjectileTrapFrame();
        if (HelicopterLightningMode) ObserveHelicopterLightningFrame();
        // #71: this ticket has its own per-frame pump and sampler; a no-op unless meduzi-stone-eyes-wave
        // is the instance this launch selected.
        if (MeduziStoneEyesMode) ObserveMeduziStoneEyesFrame();

        if (LeadMaidenMode) ObserveLeadMaidenFrame();
        if (TankTreaderMode) ObserveTankTreaderFrame();
        if (BlueShotgunMode) ObserveBlueShotgunFrame();
        if (GatlingGullMode) ObserveGatlingGullFrame();
        if (MineFlayerMode) ObserveMineFlayerFrame();
        if (DragunRocketMode) ObserveDragunRocketFrame();
        // #74: this entry's own per-frame sampler, dispatched from the same LateUpdate chain and a
        // no-op unless forge-flame-pipe-contact is the instance this launch selected.
        if (ForgeFlamePipeMode) ObserveForgeFlamePipeFrame();
        // #207: the SnakeGuy vfx child-phase entry's own per-frame sampler (a no-op unless the
        // snake-guy-parts-pose instance selected this launch).
        if (SnakeGuyPartsPoseMode) ObserveSnakeGuyPartsPoseFrame();
        // #193: DynamiteGuy vfx/spark 子物体的逐帧采样器（不是本实例启动时为空操作）。
        if (DynamitePartsPoseMode) ObserveDynamitePartsPoseFrame();
        // #68: this entry's own per-frame sampler, dispatched from the same LateUpdate chain and a
        // no-op unless metalgearrat-laser-hold is the instance this launch selected.
        if (MetalGearRatLaserMode) ObserveMetalGearRatLaserFrame();
        if (BossIntroBlobulordMode) ObserveBossIntroBlobulordFrame();
        if (BossPresentationBulletKingMode) ObserveBossPresentationBulletKingFrame();
        // #78: the Old King presentation entry's own per-frame sampler, a no-op unless
        // boss-presentation-old-king is the instance this launch selected.
        if (BossIntroOldKingMode) ObserveBossIntroOldKingFrame();
        if (BossPresentationBeholsterMode) ObserveBossPresentationBeholsterFrame();
        // #83: the glitch beholster pair entry's own per-frame sampler, a no-op unless
        // bossintro-glitchbeholster is the instance this launch selected.
        if (BossIntroGlitchBeholsterMode) ObserveBossIntroGlitchBeholsterFrame();
        if (BossPresentationGorgunMode) ObserveBossPresentationGorgunFrame();
        if (BossPresentationHighpriestMode) ObserveBossPresentationHighpriestFrame();
        if (BossPresentationWallmongerMode) ObserveBossPresentationWallmongerFrame();
        // #87: the Mine Flayer presentation entry's own per-frame sampler, a no-op unless
        // boss-presentation-mineflayer is the instance this launch selected.
        if (MineflayerMode) ObserveBossPresentationMineflayerFrame();
        // #88: the Treadnaught presentation entry's own per-frame sampler, a no-op unless
        // boss-presentation-treadnaught is the instance this launch selected.
        if (BossPresentationTreadnaughtMode) ObserveBossPresentationTreadnaughtFrame();
        // #93: the Advanced Dragun presentation entry's own per-frame sampler, a no-op unless
        // boss-presentation-advanced-dragun is the instance this launch selected.
        if (BossPresentationAdvancedDragunMode) ObserveBossPresentationAdvancedDragunFrame();
        if (BossPresentationKillpillarsMode) ObserveBossPresentationKillpillarsFrame();
        // #94: the Resourceful Rat presentation entry's own per-frame sampler, a no-op unless
        // boss-presentation-rat is the instance this launch selected.
        if (BossPresentationRatMode) ObserveBossPresentationRatFrame();
        // #80: the Gatling Gull presentation entry's own per-frame sampler, a no-op unless
        // bossintro-gull is the instance this launch selected.
        if (GullMode) ObserveBossPresentationGullFrame();
        // #79: the twins presentation entry's own frame-step, a no-op unless boss-presentation-twins is
        // the instance this launch selected; it owns its plan/ready/kill barriers and its receipts.
        if (RealPlayBossPresentationTwinsCase.Mode) RealPlayBossPresentationTwinsCase.Step();
        // #86: the Cannonbalrog presentation entry's own per-frame sampler, a no-op unless
        // boss-presentation-cannonbalrog is the instance this launch selected.
        if (BossPresentationCannonbalrogMode) ObserveBossPresentationCannonbalrogFrame();
        // #85: the Ammoconda presentation entry's own frame-step, a no-op unless
        // boss-presentation-ammoconda is the instance this launch selected.
        if (RealPlayBossPresentationAmmocondaCase.Mode) RealPlayBossPresentationAmmocondaCase.Step();
        // #92: the High Dragun presentation entry's own per-frame sampler, a no-op unless
        // boss-presentation-dragun is the instance this launch selected.
        if (BossPresentationDragunMode) ObserveBossPresentationDragunFrame();
        if (ChainGunnerMode) ObserveChainGunnerFrame();
        // #72: this entry's own per-frame sampler, a no-op unless circleburst-challenge-links is the
        // instance this launch selected.
        if (CircleBurstMode) ObserveCircleBurstFrame();
        if (CoalPartsPoseMode) ObserveCoalPartsPoseFrame();
        if (MouserPartsDeathMode) ObserveMouserPartsDeathFrame();
        // P1 live-like #238 entry "chaingunner-chain-spin-live": two staggered GunNut_Chain actors plus
        // the moving client. The legacy single-enemy entry above keeps its own dispatch untouched.
        if (ChainGunnerLiveMode) ObserveChainGunnerLiveFrame();
        ChunkStamp(5);
        // #216/#217/#220/#236: the recorder's own per-frame dispatch, ahead of the heartbeat. The field
        // is null on every launch that is not the floor-progression entry.
        if (teammateCapture != null) teammateCapture.Tick(Time.unscaledTime, Time.frameCount);
        // #80: the Gatling Gull floor-boss entry/landing/exit sampler
        // (tests/RealPlayBossGullObservation.cs). It is null on every launch that is not the
        // floor-progression entry, so this adds one branch to launches that never arm it.
        if (bossGullRun != null) ObserveBossGullFrame();
        ChunkStamp(6);
        if (Time.realtimeSinceStartup >= nextHeartbeat && output != null)
        {
            File.WriteAllText(Path.Combine(output, "frame-heartbeat.txt"), Time.frameCount.ToString());
            ProbePlatformIsolation.Record(output);
            if (frameTiming != null)
            {
                frameTiming.Flush();
                WriteFrameTimingStatus("heartbeat");
            }
            LogFocus();
            nextHeartbeat = Time.realtimeSinceStartup + 1f;
        }
        ChunkStamp(7);
        if (tableTesting && GameManager.HasInstance && GameManager.Instance.PrimaryPlayer != null)
            GameManager.Instance.PrimaryPlayer.healthHaver.TriggerInvulnerabilityPeriod();
        ChunkStamp(8);
        if (RealPlayFramePhase.On) RealPlayFramePhase.MarkLateEnd(System.Diagnostics.Stopwatch.GetTimestamp());
        if (probeLedger) { RealPlayFrameLedger.Capture(ledgerInAt, ledgerInUsed, ledgerInCap, System.Diagnostics.Stopwatch.GetTimestamp(), GC.GetTotalMemory(false), ProbeHeapSize(), probeChunkHeap); ChunkStamp(9); }
        if (RealPlayMethodAllocSweep.On) { RealPlayMethodAllocSweep.Tick(); }
        if (RealPlayCoroAllocSweep.On) { RealPlayCoroAllocSweep.Tick(); }
        if (probeChunks) LogProbeChunks();
        if (RealPlayNativeGc.On) RealPlayNativeGc.LateEnd();
    }

    private double RecordFrameTiming(long tick, int gc0)
    {
        DateTimeOffset wallClock = DateTimeOffset.Now;
        bool pairWindow = pairFrameTimingSamples != null && Time.frameCount >= pairFrameTimingFirstFrame
            && Time.frameCount < pairFrameTimingFirstFrame + pairFrameTimingSamples.Length;
        if (!pairWindow || !pairFrameTimingBuffered) SampleProbeClock(wallClock);
        double frameMs = previousFrameTick == 0 ? 0.0
            : 1000.0 * (tick - previousFrameTick) / System.Diagnostics.Stopwatch.Frequency;
        if (frameTiming != null && previousFrameTick != 0 && (frameTimingEnabled || !ProjectileCaseMode))
        {
            int gc1 = GC.CollectionCount(1);
            int gc2 = GC.CollectionCount(2);
            long heapBytes = GC.GetTotalMemory(false);
            if (pairWindow)
            {
                FrameTimingSample sample = new FrameTimingSample {
                    seconds = Time.realtimeSinceStartup, deltaMs = frameMs, wallClock = wallClock,
                    frame = Time.frameCount, loading = GameManager.HasInstance && GameManager.Instance.IsLoadingLevel,
                    gc0 = gc0, gc1 = gc1, gc2 = gc2, heapBytes = heapBytes, heapSizeBytes = ProbeHeapSize()
                };
                pairFrameTimingSamples[pairFrameTimingCount++] = sample;
                if (!pairFrameTimingBuffered) WriteFrameTimingSample(sample, probeClockIso, probeClockText);
            }
            else
            {
                frameTiming.WriteLine(Time.realtimeSinceStartup.ToString("F3", CultureInfo.InvariantCulture) + "\t"
                    + frameMs.ToString("F3", CultureInfo.InvariantCulture)
                    + "\t" + Time.frameCount + "\t" + (GameManager.HasInstance && GameManager.Instance.IsLoadingLevel)
                    + "\t" + probeClockIso + "\t" + probeClockText + "\t" + gc0
                    + "\t" + gc1 + "\t" + gc2 + "\t" + heapBytes
                    + "\t" + ProbeHeapSize());
                frameTimingWrittenRows++;
            }
            if (frameTimingRows == 0) frameTimingFirstFrame = Time.frameCount;
            frameTimingLastFrame = Time.frameCount;
            frameTimingRows++;
            if (!lightRecording)
            {
                ObserveFrameSpike(frameMs, gc0, gc1, gc2, heapBytes);
                ObserveHeapSpike(heapBytes, frameMs);
            }
        }
        if (RealPlayRecoveryTrace.On)
            RealPlayRecoveryTrace.MarkLate(Time.frameCount, GameManager.HasInstance && GameManager.Instance.IsLoadingLevel);
        return frameMs;
    }

    private void WriteFrameTimingSample(FrameTimingSample sample, string clockIso, string clockText)
    {
        frameTiming.WriteLine(sample.seconds.ToString("F3", CultureInfo.InvariantCulture) + "\t"
            + sample.deltaMs.ToString("F3", CultureInfo.InvariantCulture) + "\t" + sample.frame + "\t" + sample.loading
            + "\t" + clockIso + "\t" + clockText + "\t" + sample.gc0 + "\t" + sample.gc1 + "\t" + sample.gc2
            + "\t" + sample.heapBytes + "\t" + sample.heapSizeBytes);
        frameTimingWrittenRows++;
    }

    private void FlushFrameTimingBuffer()
    {
        if (!pairFrameTimingBuffered) return;
        while (pairFrameTimingFlushedCount < pairFrameTimingCount)
        {
            FrameTimingSample sample = pairFrameTimingSamples[pairFrameTimingFlushedCount];
            WriteFrameTimingSample(sample, sample.wallClock.ToString("o", CultureInfo.InvariantCulture),
                sample.wallClock.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture));
            pairFrameTimingFlushedCount++;
        }
    }

    // #308：产品 EtgMultiplayer.PerfArms.Current（internal static 字段）的缓存反射句柄；
    // 首次解析后缓存，之后每帧只是一次 GetValue。GetField（不是 GetProperty）。
    private static Type perfArmsType;
    private static FieldInfo perfArmsCurrentField;
    private static bool perfArmsResolved;

    // #307/#308：本帧命中事件计数 + 产品 arm。必须在 PhaseTraceLateStart（写行）之前调用。
    private void PhaseTraceHitAndArmTick()
    {
        if (RealPlayHitTrace.On)
        {
            int damageCalls, dieInAir, dieInAirNear64, postEvents;
            RealPlayHitTrace.TakeFrame(out damageCalls, out dieInAir, out dieInAirNear64, out postEvents);
            RealPlayFramePhase.MarkHitTrace(damageCalls, dieInAir, dieInAirNear64, postEvents);
        }
        else RealPlayFramePhase.MarkHitTrace(-1, -1, -1, -1);
        RealPlayFramePhase.MarkArm(PhaseTraceArmId());
    }

    // 读产品 PerfArms.Current；类型/字段缺失或异常一律 -1（MarkArm(-1) ⇒ 该行 armId=-1 且记
    // UNCOVERED(arm-id-not-observable)），绝不返回一个编造的 arm。
    private int PhaseTraceArmId()
    {
        if (!perfArmsResolved)
        {
            perfArmsResolved = true;
            try
            {
                perfArmsType = typeof(EtgMultiplayerPlugin).Assembly.GetType("EtgMultiplayer.PerfArms");
                if (perfArmsType != null)
                    perfArmsCurrentField = perfArmsType.GetField("Current",
                        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            }
            catch (Exception)
            {
                perfArmsType = null;
                perfArmsCurrentField = null;
            }
            if (perfArmsCurrentField == null)
                Log("PERF-ARMS unresolved type=" + (perfArmsType == null ? "EtgMultiplayer.PerfArms:missing" : "EtgMultiplayer.PerfArms")
                    + " field=Current mode=missing armId=-1");
            else
                Log("PERF-ARMS resolved field=EtgMultiplayer.PerfArms.Current type="
                    + perfArmsCurrentField.FieldType.Name + " mode=field");
        }
        if (perfArmsCurrentField == null) return -1;
        try
        {
            object value = perfArmsCurrentField.GetValue(null);
            if (value == null) return -1;
            return Convert.ToInt32(value, CultureInfo.InvariantCulture);
        }
        catch (Exception) { return -1; }
    }

    // #302 phase-trace：LateUpdate 入口只有静态 bool 判断 + 一次调用（关闭时零开销）。
    private void PhaseTraceLateStart(long tick)
    {
        bool loading = false;
        long heap = -1L;
        try
        {
            loading = GameManager.HasInstance && GameManager.Instance.IsLoadingLevel;
            heap = GC.GetTotalMemory(false);
        }
        catch (Exception) { }
        RealPlayFramePhase.MarkLateStart(tick, Time.frameCount, Time.realtimeSinceStartup, Time.deltaTime * 1000f, loading, heap);
    }

    private static void PhaseCameraPreRender(Camera camera)
    {
        if (!RealPlayFramePhase.On) return;
        try
        {
            if (camera == null || !GameManager.HasInstance || GameManager.Instance.MainCameraController == null) return;
            if (camera != GameManager.Instance.MainCameraController.Camera) return;
            RealPlayFramePhase.MarkPreRender();
        }
        catch (Exception) { }
    }

    private static void PhaseCameraPostRender(Camera camera)
    {
        if (!RealPlayFramePhase.On) return;
        try
        {
            if (camera == null || !GameManager.HasInstance || GameManager.Instance.MainCameraController == null) return;
            if (camera != GameManager.Instance.MainCameraController.Camera) return;
            RealPlayFramePhase.MarkPostRender();
        }
        catch (Exception) { }
    }

    // #302 帧尾：Application.onBeforeRender 每帧渲染前触发（不依赖相机对象）。
    private static void PhaseApplicationBeforeRender()
    {
        if (!RealPlayFramePhase.On) return;
        try { RealPlayFramePhase.MarkBeforeRender(); } catch (Exception) { }
    }

    // #302 每帧弹丸数：只读遍历 StaticReferenceManager.AllProjectiles；Owner 为 PlayerController/AIActor 分类。
    // 开销：一次列表遍历 + Owner 类型判断，不创建/不修改任何对象；异常或列表不可用返回 -1。
    private static void PhaseTraceCountProjectiles(out int enemy, out int player, out int other,
        out float nearestEnemyDistPx, out int enemyWithin64, out bool hasEnemyTarget)
    {
        enemy = -1;
        player = -1;
        other = -1;
        nearestEnemyDistPx = -1f;
        enemyWithin64 = -1;
        hasEnemyTarget = true;
        try
        {
            System.Collections.ObjectModel.ReadOnlyCollection<Projectile> live = StaticReferenceManager.AllProjectiles;
            if (live == null) return;
            int total = live.Count;
            int enemyCount = 0, playerCount = 0;
            PlayerController localPlayer = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            IntVector2 playerPixel = default(IntVector2);
            bool havePlayer = localPlayer != null;
            if (havePlayer) playerPixel = PhysicsEngine.UnitToPixel((Vector2)localPlayer.transform.position);
            float nearest = -1f;
            int within64 = 0;
            bool sawEnemy = false;
            for (int i = 0; i < total; i++)
            {
                Projectile projectile = live[i];
                if (projectile == null) continue;
                GameActor owner = projectile.Owner;
                if (owner is PlayerController) playerCount++;
                else if (owner is AIActor)
                {
                    enemyCount++;
                    if (havePlayer && projectile.transform != null)
                    {
                        IntVector2 projPixel = PhysicsEngine.UnitToPixel((Vector2)projectile.transform.position);
                        float dx = projPixel.x - playerPixel.x;
                        float dy = projPixel.y - playerPixel.y;
                        float dist = (float)Math.Sqrt(dx * dx + dy * dy);
                        sawEnemy = true;
                        if (nearest < 0f || dist < nearest) nearest = dist;
                        if (dist <= 64f) within64++;
                    }
                }
            }
            int otherCount = total - enemyCount - playerCount;
            if (otherCount < 0) return;
            enemy = enemyCount;
            player = playerCount;
            other = otherCount;
            hasEnemyTarget = sawEnemy;
            nearestEnemyDistPx = sawEnemy ? nearest : -1f;
            enemyWithin64 = sawEnemy ? within64 : 0;
        }
        catch (Exception)
        {
            enemy = -1;
            player = -1;
            other = -1;
            nearestEnemyDistPx = -1f;
            enemyWithin64 = -1;
            hasEnemyTarget = true;
        }
    }

    // #302 帧尾：常驻协程仅在 ETGM_PHASE_TRACE=1 时启动；关闭后自然退出。复用同一
    // WaitForEndOfFrame 实例避免每帧分配，渲染+Present 完成后恢复并记 frameEnd。
    private System.Collections.IEnumerator PhaseTraceEndOfFrameLoop()
    {
        while (RealPlayFramePhase.On)
        {
            yield return PhaseEndOfFrameWait;
            RealPlayFramePhase.MarkFrameEnd();
        }
    }

    // 只统计数量，不改动控件；找不到就返回 -1。
    private static int HeartWidgetCount()
    {
        try
        {
            // GameUIRoot 持有的是列表（decompiled/GameUIRoot.cs:16 heartControllers），
            // 每个玩家的心形控件各一套；这里报总数，正是 UpdateHealth 要维护的量。
            if (GameUIRoot.Instance == null || GameUIRoot.Instance.heartControllers == null) return -1;
            int total = 0;
            for (int i = 0; i < GameUIRoot.Instance.heartControllers.Count; i++)
            {
                GameUIHeartController controller = GameUIRoot.Instance.heartControllers[i];
                if (controller == null || controller.extantHearts == null) continue;
                total += controller.extantHearts.Count;
            }
            return total;
        }
        catch (Exception) { return -1; }
    }

    private static float PrimaryPlayerMaxHealth()
    {
        try
        {
            GameManager manager = GameManager.Instance;
            if (manager == null || manager.PrimaryPlayer == null || manager.PrimaryPlayer.healthHaver == null) return -1f;
            return manager.PrimaryPlayer.healthHaver.GetMaxHealth();
        }
        catch (Exception) { return -1f; }
    }

    // 一段一行只在超过阈值时写，且整轮最多 60 行，避免把日志变成新的噪声源。
    private void LogProbeChunks()
    {
        if (probeChunkAt[0] == 0L || probeChunkAt[8] == 0L) return;
        double totalMs = 1000.0 * (probeChunkAt[8] - probeChunkAt[0]) / System.Diagnostics.Stopwatch.Frequency;
        if (totalMs < 60.0 || probeChunkLines >= 60) return;
        probeChunkLines++;
        StringBuilder text = new StringBuilder(200);
        text.Append("PROBE-CHUNK totalMs=").Append(totalMs.ToString("F1", CultureInfo.InvariantCulture));
        // 心形控件数是这一段耗时的直接解释项：GameUIHeartController.UpdateHealth 按
        // CeilToInt(maxHealth) 增减控件，1000 点血就是约 1000 个控件。
        text.Append(" hearts=").Append(HeartWidgetCount())
            .Append(" maxHp=").Append(PrimaryPlayerMaxHealth().ToString("F0", CultureInfo.InvariantCulture));
        string[] names = { "tsv+spike", "focus", "health", "observers", "modes", "recorders", "heartbeat", "tail" };
        for (int i = 0; i < names.Length; i++)
        {
            if (probeChunkAt[i] == 0L || probeChunkAt[i + 1] == 0L) continue;
            double ms = 1000.0 * (probeChunkAt[i + 1] - probeChunkAt[i]) / System.Diagnostics.Stopwatch.Frequency;
            text.Append(' ').Append(names[i]).Append('=')
                .Append(ms.ToString("F1", CultureInfo.InvariantCulture));
        }
        Log(text.ToString());
    }
    private System.Collections.IEnumerator LedgerCoroBoundary() { while (true) { RealPlayFrameLedger.MarkCoroBoundary(); yield return null; } }
    internal static long ReadPluginLong(string name) { return instance == null ? 0L : instance.Field<long>(name); }
    internal static float ReadPluginFloat(string name) { return instance == null ? 0f : instance.Field<float>(name); }
    internal static long ProbeHeapSizePublic() { return ProbeHeapSize(); }
    internal static void LogPublic(string text) { if (instance != null) instance.Log(text); }
    internal static string RolePublic { get { return instance != null ? instance.role : "-"; } }
    private object Call(string name, params object[] args)
    { return AccessTools.Method(typeof(EtgMultiplayerPlugin), name).Invoke(mod, args); }
    private void Log(string text)
    {
        if (trace != null) trace.WriteLine(Time.realtimeSinceStartup.ToString("0.00", CultureInfo.InvariantCulture) + " " + text);
    }
    // #241: focus and stall observation. Symptom: a run hung in the middle and came back the moment the
    // user clicked on the game window. The script itself never touches the window (it never minimizes,
    // focuses or activates it and only reads its position), so the only way to answer "was this a
    // focus/occlusion stall?" is data taken from inside the game.
    //
    // WHAT THIS CANNOT SAY, and the reason it is written down here: while a frame is really stuck being
    // presented, Unity's main thread is not running, so this probe does not run either. The line is
    // therefore only ever printed ON THE FIRST FRAME AFTER THE STALL ENDS. What it reports is "how long
    // the stall lasted (counted from the last frame that actually ran) plus whether the build considered
    // itself focused when it started running again". It is NOT real-time evidence about the frozen
    // window: it cannot say whether focus was lost during the stall, only what the build answered once
    // the stall was over.
    //
    // The detector runs every frame because only the first frame after a stall can see the gap; the
    // periodic FOCUS line is written from the ~1 s heartbeat, i.e. at the same cadence as the rest of
    // the probe diagnostics in this file.
    private const float FocusStallSeconds = 3f;
    // Named lastFrameUtc because that is the name #241 asked for; it holds the Time.realtimeSinceStartup
    // seconds at which the last frame ran, not a UTC timestamp.
    private float lastFrameUtc = -1f;
    private float focusLastDeltaMs;
    private bool focusStallReported;
    private static string FocusState()
    {
        // Application.isFocused is the build's own answer to "does it think it is the active window?".
        // It is reported verbatim: this probe never activates, focuses or restores the window itself.
        return "focused=" + (Application.isFocused ? "true" : "false")
            + " runInBackground=" + (Application.runInBackground ? "true" : "false");
    }
    private void LogFocus()
    {
        Log("FOCUS runInBackground=" + (Application.runInBackground ? "true" : "false")
            + " focused=" + (Application.isFocused ? "true" : "false")
            + " screen=" + Screen.width + "x" + Screen.height
            + " frame=" + Time.frameCount
            + " lastDeltaMs=" + focusLastDeltaMs.ToString("F1", CultureInfo.InvariantCulture));
    }
        // #23：单帧堆增长归因。默认关闭（ETGM_HEAP_SPIKE_MB>0 才开），因为计数要遍历场景对象。
        // 打开后一帧的 GC.GetTotalMemory(false) 涨幅超过阈值就写一行 HEAP-SPIKE，附带碎屑/粒子/
        // 弹丸/敌人数量，用来区分"引擎一次性资源"（爆炸碎屑、贴图）与"弹幕/副本"两类来源。
        private static double heapSpikeThresholdMb = -1.0;
        private static long heapSpikeLastHeap, heapSpikeCount, heapSpikeOmitted;
        private void ObserveHeapSpike(long heapBytes, double frameMs)
        {
            if (heapSpikeThresholdMb < 0.0)
            {
                string raw = Environment.GetEnvironmentVariable("ETGM_HEAP_SPIKE_MB");
                double parsed;
                heapSpikeThresholdMb = raw != null
                    && double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)
                    ? parsed : 0.0;
            }
            long delta = heapBytes - heapSpikeLastHeap;
            heapSpikeLastHeap = heapBytes;
            if (heapSpikeThresholdMb <= 0.0 || delta < (long)(heapSpikeThresholdMb * 1048576.0)) return;
            if (heapSpikeCount >= 40) { heapSpikeOmitted++; return; }
            heapSpikeCount++;
            int debris = UnityEngine.Object.FindObjectsOfType<DebrisObject>().Length;
            int particles = UnityEngine.Object.FindObjectsOfType<ParticleSystem>().Length;
            int projectiles = UnityEngine.Object.FindObjectsOfType<Projectile>().Length;
            Log("HEAP-SPIKE frameMs=" + frameMs.ToString("0.0", CultureInfo.InvariantCulture)
                + " deltaMB=" + (delta / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture)
                + " heapMB=" + (heapBytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture)
                + " debris=" + debris + " particles=" + particles + " projectiles=" + projectiles
                + " enemies=" + combatSeen.Count + " spikes=" + heapSpikeCount);
        }

    private void ObserveFrameFocus(float now, double deltaMs)
    {
        focusLastDeltaMs = (float)deltaMs;
        if (lastFrameUtc >= 0f)
        {
            // 3 s is a detection threshold, not a frame budget: Awake sets Application.targetFrameRate
            // to 30 (33 ms) and the measured interval is ~10-33 ms, so a 3 s gap is ~90 missed frames
            // and cannot be an ordinary frame.
            float stalledMs = (now - lastFrameUtc) * 1000f;
            if (stalledMs > FocusStallSeconds * 1000f)
            {
                // One line per stall segment: the flag is cleared by the next frame that arrives inside
                // the threshold, so consecutive slow frames report once instead of every frame.
                if (!focusStallReported)
                {
                    focusStallReported = true;
                    LogFocusStall(stalledMs);
                }
            }
            else focusStallReported = false;
        }
        lastFrameUtc = now;
    }
    private void LogFocusStall(float stalledMs)
    {
        Log("FOCUS-STALL stalledMs=" + stalledMs.ToString("F0", CultureInfo.InvariantCulture)
            + " " + FocusState() + " frame=" + Time.frameCount);
    }
    private void CloseProbeLogs()
    {
        RealPlayRecoveryTrace.Close();
        if (!lightRecording)
        {
            CloseProjectileMotionTrace();
            // #259 (D3): the explicit close is the main path; the ProcessExit handler stays as a fallback only.
            CloseHybridTrace("probe-close");
            // #248c T3：先关注入（写终态摘要）→ 再关 trace（run.json 读到终态）→ 最后写独立 close 收据。
            CloseBirthGroupFault("probe-close");
            CloseBirthGroupTrace("probe-close");
            WriteBirthGroupCloseCounters("probe-close");
        }
        FlushFrameTimingBuffer();
        StopProbeClock();
        if (!lightRecording) ClearFullRunBarrelObservation();
        StreamWriter log = trace, frames = frameTiming;
        // Native callbacks can still run between Finish and Application.Quit.
        trace = null; frameTiming = null;
        try { if (frames != null) frames.Flush(); } catch { }
        WriteFrameTimingStatus("probe-close");
        try { if (log != null) log.Dispose(); }
        finally { if (frames != null) frames.Dispose(); }
    }
    // B2 (#259): the frame table's state is observable even when the writer buffer was never flushed.
    private void WriteFrameTimingStatus(string closeReason)
    {
        if (output == null) return;
        try
        {
            File.WriteAllText(Path.Combine(output, "frame-times-status.json"),
                "{\"enabled\":" + (frameTimingEnabled ? "true" : "false")
                + ",\"projectileCase\":" + (ProjectileCaseMode ? "true" : "false")
                + ",\"rows\":" + frameTimingRows.ToString(CultureInfo.InvariantCulture)
                + ",\"writtenRows\":" + frameTimingWrittenRows.ToString(CultureInfo.InvariantCulture)
                + ",\"pairFrameBuffered\":" + (pairFrameTimingBuffered ? "true" : "false")
                + ",\"pairSampleRows\":" + pairFrameTimingCount.ToString(CultureInfo.InvariantCulture)
                + ",\"pairFlushedRows\":" + pairFrameTimingFlushedCount.ToString(CultureInfo.InvariantCulture)
                + ",\"writtenAtSeconds\":" + Time.realtimeSinceStartup.ToString("F3", CultureInfo.InvariantCulture)
                + ",\"fullRunFrameRate\":" + fullRunFrameRate.ToString(CultureInfo.InvariantCulture)
                + ",\"frameRateEnforcedFrames\":" + fullRunFrameRateFrames.ToString(CultureInfo.InvariantCulture)
                + ",\"frameRateCorrections\":" + fullRunFrameRateCorrections.ToString(CultureInfo.InvariantCulture)
                + ",\"targetFrameRate\":" + Application.targetFrameRate.ToString(CultureInfo.InvariantCulture)
                + ",\"vSyncCount\":" + QualitySettings.vSyncCount.ToString(CultureInfo.InvariantCulture)
                + ",\"closeReason\":\"" + closeReason + "\""
                + ",\"captureProfile\":\"" + (captureProfile ?? CaptureProfilePlan.Full) + "\""
                + ",\"captureProfileAllowsMotion\":" + (CaptureProfilePlan.AllowsMotion(captureProfile) ? "true" : "false")
                + ",\"captureProfileExplicit\":" + (captureProfileExplicit ? "true" : "false")
                + ",\"collectorsInstalled\":" + CaptureProfileNamesJson(true)
                + ",\"collectorsRefusedByProfile\":" + CaptureProfileNamesJson(false)
                + ",\"dropped\":" + CaptureProfileDroppedFrames().ToString(CultureInfo.InvariantCulture)
                + ",\"droppedKind\":\"estimated-unobserved-frames\"}");
        }
        catch { }
    }
    private void Check(bool ok, string text)
    {
        Log("CHECK " + ok + " " + text);
        if (!ok) throw new InvalidOperationException(text);
    }
    private static bool HasNativeHook(MethodBase native, MethodInfo handler, bool prefix, string owner)
    {
        if (native == null || handler == null) return false;
        Patches patches = Harmony.GetPatchInfo(native);
        if (patches == null) return false;
        foreach (Patch patch in prefix ? patches.Prefixes : patches.Postfixes)
            if (patch.owner == owner && patch.PatchMethod == handler) return true;
        return false;
    }
    private void AuditNativeHook(StreamWriter evidence, Type type, string method, string handlerName, bool prefix)
    {
        MethodInfo native = AccessTools.Method(type, method);
        MethodInfo handler = AccessTools.Method(typeof(EtgMultiplayerPlugin), handlerName);
        string label = type.Name + "." + method + " -> " + handlerName;
        bool found = HasNativeHook(native, handler, prefix, EtgMultiplayerPlugin.PluginGuid);
        Check(found, "native presentation hook " + label);
        // Negative queries leave the actual patch table and gameplay untouched.
        Check(!HasNativeHook(native, handler, !prefix, EtgMultiplayerPlugin.PluginGuid)
            && !HasNativeHook(native, handler, prefix, "com.local.etg.absent-hook-owner"),
            "native presentation hook rejects wrong side/owner " + label);
        evidence.WriteLine(type.FullName + "\t" + method + "\t" + handlerName + "\t"
            + (prefix ? "prefix" : "postfix") + "\t" + found);
    }
    private void AuditNativePresentationHooks()
    {
        using (StreamWriter evidence = new StreamWriter(Path.Combine(output, "native-presentation-hooks.tsv")))
        {
            evidence.WriteLine("type\tmethod\thandler\tside\tregistered");
            MethodInfo inputMethod = AccessTools.Method(typeof(PlayerController), "HandlePlayerInput");
            MethodInfo rescueInput = AccessTools.Method(typeof(EtgMultiplayerPlugin), "CoopInteractionInputTranspiler");
            Patches inputPatches = Harmony.GetPatchInfo(inputMethod);
            bool rescueTranspiler = false;
            if (inputPatches != null)
                foreach (Patch patch in inputPatches.Transpilers)
                    rescueTranspiler |= patch.PatchMethod == rescueInput && patch.owner == EtgMultiplayerPlugin.PluginGuid;
            bool rescueInstalled = rescueTranspiler && Field<bool>("coopInteractionHookInstalled");
            evidence.WriteLine("PlayerController\tHandlePlayerInput\tCoopInteractionInputTranspiler\ttranspiler\t" + rescueInstalled);
            evidence.Flush();
            Check(rescueInstalled, "native rescue input priority hook installed successfully");
            AuditNativeHook(evidence, typeof(ObjectVisibilityManager), "ToggleRenderers",
                "NativeRoomVisibilityEngagementGuard", true);
            AuditNativeHook(evidence, typeof(PlacedBlockerConfigurable), "ConfigureOnPlacement",
                "NativeQuarantineBlockerPrefix", true);
            AuditNativeHook(evidence, typeof(WallMimicController), "ConfigureOnPlacement",
                "QuarantinedPlacementPrefix", true);
            AuditNativeHook(evidence, typeof(DraGunController), "BlockPitTiles", "ReplicaDragunPitPrefix", true);
            AuditNativeHook(evidence, typeof(AIActor), "ForceDeath", "ReplicaDeathAuthorityPrefix", true);
            AuditNativeHook(evidence, typeof(AIActor), "HandleRewards", "ReplicaDeathAuthorityPrefix", true);
            MethodInfo statueDestroy = AccessTools.Method(typeof(BossStatueDeathController), "OnDestroy");
            MethodInfo statuePatch = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ReplicaStatueDestroyTranspiler");
            Patches statuePatches = Harmony.GetPatchInfo(statueDestroy);
            bool statueTranspiler = false;
            if (statuePatches != null)
                foreach (Patch patch in statuePatches.Transpilers)
                    statueTranspiler |= patch.PatchMethod == statuePatch && patch.owner == EtgMultiplayerPlugin.PluginGuid;
            Check(statueTranspiler && !HasNativeHook(statueDestroy, statuePatch, true, EtgMultiplayerPlugin.PluginGuid)
                && !HasNativeHook(statueDestroy, statuePatch, false, EtgMultiplayerPlugin.PluginGuid),
                "native replica statue transpiler exact side and owner");
            evidence.WriteLine("BossStatueDeathController\tOnDestroy\tReplicaStatueDestroyTranspiler\ttranspiler\t" + statueTranspiler);
            AuditNativeHook(evidence, typeof(Gun), "HandleAimRotation", "EnemyGunLaserPostfix", false);
            AuditNativeHook(evidence, typeof(LaserSightController), "UpdateCountdown", "EnemyLaserVisualPostfix", false);
            AuditNativeHook(evidence, typeof(LaserSightController), "ResetCountdown", "EnemyLaserVisualPostfix", false);
            AuditNativeHook(evidence, typeof(BeholsterController), "ChargeFiringLaser", "BeholsterChargePostfix", false);
            foreach (Type type in new Type[] { typeof(ResourcefulRatDaggers1),
                typeof(ResourcefulRatQuickDaggers1), typeof(DraGunKnifeDaggers1) })
            {
                AuditNativeHook(evidence, type, "Top", "DaggerScriptPostfix", false);
                AuditNativeHook(evidence, type, "CleanupReticles", "DaggerEndedPostfix", false);
            }
            AuditNativeHook(evidence, typeof(AmmonomiconPageRenderer), "InitializeDeathPageLeft",
                "DeathSummaryLeftPagePostfix", false);
            AuditNativeHook(evidence, typeof(AmmonomiconPageRenderer), "InitializeDeathPageRight",
                "DeathSummaryPagePostfix", false);
            AuditNativeHook(evidence, typeof(AmmonomiconDeathPageController), "DoInitialize",
                "DeathSummaryInitPrefix", true);
            AuditNativeHook(evidence, typeof(AmmonomiconDeathPageController), "DoInitialize",
                "DeathSummaryInitPostfix", false);
            MethodInfo initialize = AccessTools.Method(typeof(AmmonomiconDeathPageController), "DoInitialize");
            MethodInfo finalizer = AccessTools.Method(typeof(EtgMultiplayerPlugin), "DeathSummaryInitFinalizer");
            Patches patches = Harmony.GetPatchInfo(initialize);
            bool found = false, wrongOwner = false;
            if (patches != null)
                foreach (Patch patch in patches.Finalizers)
                    if (patch.PatchMethod == finalizer)
                    {
                        found |= patch.owner == EtgMultiplayerPlugin.PluginGuid;
                        wrongOwner |= patch.owner == "com.local.etg.absent-hook-owner";
                    }
            Check(found && !wrongOwner && !HasNativeHook(initialize, finalizer, true, EtgMultiplayerPlugin.PluginGuid)
                && !HasNativeHook(initialize, finalizer, false, EtgMultiplayerPlugin.PluginGuid),
                "native death summary finalizer exact side and owner");
            evidence.WriteLine(typeof(AmmonomiconDeathPageController).FullName
                + "\tDoInitialize\tDeathSummaryInitFinalizer\tfinalizer\t" + found);
            Check(Field<bool>("deathSummaryLifecycleHooked"), "native death summary discovery hooks complete");
            MethodInfo register = AccessTools.Method(typeof(Pathfinding.Pathfinder), "RegisterObstacle");
            MethodInfo registration = AccessTools.Method(typeof(RealPlayProbe), "ObserveProbeObstacleRegistration");
            const string probeOwner = "com.local.etg.realplay.snapshot";
            Check(HasNativeHook(register, registration, false, probeOwner)
                && !HasNativeHook(register, registration, true, probeOwner),
                "native obstacle registration observer exact side and owner");
            evidence.WriteLine("Pathfinding.Pathfinder\tRegisterObstacle\tObserveProbeObstacleRegistration\tpostfix\tTrue");
            MethodInfo flagCells = AccessTools.Method(typeof(OccupiedCells), "FlagCells");
            MethodInfo failure = AccessTools.Method(typeof(RealPlayProbe), "ObserveProbeObstacleFailure");
            patches = Harmony.GetPatchInfo(flagCells);
            found = false;
            if (patches != null)
                foreach (Patch patch in patches.Finalizers)
                    found |= patch.PatchMethod == failure && patch.owner == probeOwner;
            Check(found && !HasNativeHook(flagCells, failure, true, probeOwner)
                && !HasNativeHook(flagCells, failure, false, probeOwner),
                "native obstacle failure observer exact side and owner");
            evidence.WriteLine("OccupiedCells\tFlagCells\tObserveProbeObstacleFailure\tfinalizer\t" + found);
            MethodInfo deathEntry = AccessTools.Method(typeof(RealPlayProbe), "ObserveProbeDeathEntry");
            MethodInfo deathFailure = AccessTools.Method(typeof(RealPlayProbe), "ObserveProbeDeathFailure");
            foreach (MethodInfo method in ProbeDeathMethods())
            {
                patches = Harmony.GetPatchInfo(method);
                found = false;
                if (patches != null)
                    foreach (Patch patch in patches.Finalizers)
                        found |= patch.PatchMethod == deathFailure && patch.owner == probeOwner;
                Check(found && HasNativeHook(method, deathEntry, true, probeOwner)
                    && !HasNativeHook(method, deathEntry, false, probeOwner)
                    && !HasNativeHook(method, deathFailure, true, probeOwner)
                    && !HasNativeHook(method, deathFailure, false, probeOwner),
                    "native death diagnostic exact sides and owner " + method.DeclaringType.Name);
                evidence.WriteLine(method.DeclaringType.FullName + "\t" + method.Name
                    + "\tObserveProbeDeathEntry/ObserveProbeDeathFailure\tprefix/finalizer\t" + found);
            }
        }
    }
    private void AuditBeholsterChargeAssets()
    {
        AIActor prefab = EnemyDatabase.GetOrLoadByName("Beholster");
        Check(prefab != null, "Beholster asset exists");
        BeholsterController controller = prefab.GetComponent<BeholsterController>();
        Check(controller != null && controller.beamTransform != null, "Beholster charge owner exists");
        using (StreamWriter evidence = new StreamWriter(Path.Combine(output, "beholster-charge-assets.tsv")))
        {
            evidence.WriteLine("kind\tpool\tgroup\teffect\tpath\tdetail");
            evidence.WriteLine("owner\t-\t-\t-\t" + prefab.name + "\t" + prefab.EnemyGuid);
            AuditBeholsterChargePool(evidence, "up", controller.chargeUpVfx);
            AuditBeholsterChargePool(evidence, "down", controller.chargeDownVfx);
        }
        AuditBeholsterChargeNativeViews(prefab, controller);
    }
    private void AuditBeholsterChargeNativeViews(AIActor prefab, BeholsterController controller)
    {
        Check(Arg("-etgm-isolation-only") == "true", "charge render unit stays outside gameplay");
        const int owner = ushort.MaxValue;
        uint sequence = 0;
        using (StreamWriter evidence = new StreamWriter(Path.Combine(output, "beholster-charge-native-views.tsv")))
        {
            evidence.WriteLine("direction\tclip\tframe\tcollection\tsprite\tvertices\ttriangles\tcolliders\tanimators");
            try
            {
                for (int direction = 0; direction < 2; direction++)
                {
                    VFXPool pool = direction == 0 ? controller.chargeUpVfx : controller.chargeDownVfx;
                    GameObject asset = pool.effects[0].effects[0].effect;
                    tk2dSprite source = asset.GetComponent<tk2dSprite>();
                    tk2dSpriteAnimator animator = asset.GetComponent<tk2dSpriteAnimator>();
                    Check(source != null && animator != null && animator.DefaultClip != null,
                        "native default charge clip available");
                    tk2dSpriteAnimationClip clip = animator.DefaultClip;
                    Check(clip.frames != null && clip.frames.Length != 0, "native default charge frames available");
                    for (int index = 0; index < clip.frames.Length; index++)
                    {
                        tk2dSpriteAnimationFrame native = clip.frames[index];
                        Check(native != null && native.spriteCollection != null && native.spriteId >= 0
                            && native.spriteId <= ushort.MaxValue, "native charge frame resource");
                        var frame = new BeholsterChargeWire.Frame { Enemy = (ushort)owner, Sequence = ++sequence,
                            Sprites = new[] { new BeholsterChargeWire.Sprite { Id = 1,
                                Kind = direction == 0 ? BeholsterChargeWire.Up : BeholsterChargeWire.Down,
                                Collection = BossChildrenWire.Key(native.spriteCollection.name), Frame = (ushort)native.spriteId,
                                X = 1, Y = 2, Z = 3, Height = source.HeightOffGround } } };
                        Check(Convert.ToBoolean(Call("DrawBeholsterCharge", owner, prefab, frame)), "actual charge view draw accepted");
                        IDictionary views = Field<object>("chargeViews") as IDictionary;
                        object view = views[owner];
                        IDictionary sprites = view.GetType().GetField("sprites", Hidden).GetValue(view) as IDictionary;
                        tk2dSprite sprite = sprites[(uint)1] as tk2dSprite;
                        MeshFilter filter = sprite.GetComponent<MeshFilter>();
                        Check(filter != null && filter.sharedMesh != null && filter.sharedMesh.vertexCount > 0
                            && filter.sharedMesh.triangles.Length > 0, "actual charge frame has native mesh");
                        int colliders = sprite.GetComponentsInChildren<Collider>(true).Length
                            + sprite.GetComponentsInChildren<Collider2D>(true).Length
                            + sprite.GetComponentsInChildren<SpeculativeRigidbody>(true).Length;
                        int animators = sprite.GetComponentsInChildren<tk2dSpriteAnimator>(true).Length;
                        Check(colliders == 0 && animators == 0 && sprite.GetComponent<BeholsterController>() == null,
                            "actual charge view has no native damage animation or collision");
                        Check(sprite.renderer.enabled && sprite.renderer.sharedMaterial != null
                            && sprite.Collection == native.spriteCollection && sprite.spriteId == native.spriteId
                            && sprite.transform.parent == null, "actual charge frame and standalone material");
                        evidence.WriteLine((direction == 0 ? "up" : "down") + "\t" + clip.name + "\t" + index
                            + "\t" + native.spriteCollection.name + "\t" + native.spriteId
                            + "\t" + filter.sharedMesh.vertexCount + "\t" + filter.sharedMesh.triangles.Length
                            + "\t" + colliders + "\t" + animators);
                    }
                    // Recreate from the other direction's native template.
                    Call("DropBeholsterCharge", owner);
                }
            }
            finally { Call("DropBeholsterCharge", owner); }
        }
    }
    private void AuditBeholsterChargePool(StreamWriter evidence, string direction, VFXPool pool)
    {
        Check(pool != null && pool.effects != null && pool.effects.Length != 0,
            "Beholster " + direction + " charge pool exists");
        evidence.WriteLine("pool\t" + direction + "\t-\t-\t-\t" + pool.type);
        int count = 0;
        for (int group = 0; group < pool.effects.Length; group++)
        {
            VFXComplex complex = pool.effects[group];
            Check(complex != null && complex.effects != null, "Beholster charge complex exists");
            for (int index = 0; index < complex.effects.Length; index++)
            {
                VFXObject effect = complex.effects[index];
                Check(effect != null && effect.effect != null, "Beholster charge effect exists");
                GameObject asset = effect.effect;
                string prefix = "\t" + direction + "\t" + group + "\t" + index + "\t";
                evidence.WriteLine("effect" + prefix + asset.name + "\torphaned=" + effect.orphaned
                    + " attached=" + effect.attached + " persists=" + effect.persistsOnDeath
                    + " usesZ=" + effect.usesZHeight + " height=" + effect.zHeight);
                foreach (Component component in asset.GetComponentsInChildren<Component>(true))
                {
                    if (component == null) continue;
                    string path = component.transform.name;
                    evidence.WriteLine("component" + prefix + path + "\t" + component.GetType().FullName);
                    tk2dBaseSprite sprite = component as tk2dBaseSprite;
                    if (sprite != null)
                    {
                        count++;
                        Material material = sprite.renderer != null ? sprite.renderer.sharedMaterial : null;
                        evidence.WriteLine("sprite" + prefix + path + "\tcollection="
                            + (sprite.Collection != null ? sprite.Collection.name : "<null>")
                            + " id=" + sprite.spriteId + " height=" + sprite.HeightOffGround
                            + " perpendicular=" + sprite.IsPerpendicular + " override=" + sprite.usesOverrideMaterial
                            + " collider=" + sprite.CurrentSprite.colliderType + " physics=" + sprite.CurrentSprite.physicsEngine
                            + " shader=" + (material != null && material.shader != null ? material.shader.name : "<null>"));
                    }
                    tk2dSpriteAnimator animator = component as tk2dSpriteAnimator;
                    if (animator != null)
                        evidence.WriteLine("default-clip" + prefix + path + "\t"
                            + (animator.DefaultClip != null ? animator.DefaultClip.name : "<null>"));
                    if (animator != null && animator.Library != null && animator.Library.clips != null)
                        foreach (tk2dSpriteAnimationClip clip in animator.Library.clips)
                        {
                            if (clip == null || clip.frames == null) continue;
                            evidence.WriteLine("clip" + prefix + path + "\t" + clip.name + " fps=" + clip.fps
                                + " wrap=" + clip.wrapMode + " frames=" + clip.frames.Length);
                            foreach (tk2dSpriteAnimationFrame frame in clip.frames)
                                if (frame != null)
                                    evidence.WriteLine("frame" + prefix + path + "\t"
                                        + (frame.spriteCollection != null ? frame.spriteCollection.name : "<null>")
                                        + ":" + frame.spriteId + " event=" + frame.triggerEvent);
                        }
                    SpriteAnimatorChanger changer = component as SpriteAnimatorChanger;
                    if (changer != null)
                        evidence.WriteLine("changer" + prefix + path + "\t" + changer.newAnimation + " time=" + changer.time);
                }
            }
        }
        Check(count != 0, "Beholster " + direction + " charge has sprites");
    }
    // A stalled floor transition used to leave exactly one "WAIT <label>" line behind. The runner's
    // 20 s rule reads frame-heartbeat.txt, and that file is written from LateUpdate, so a stall report
    // alone cannot say whether the probe was still being polled every frame or the game had stopped
    // producing frames. This progress line is emitted from inside the waiting coroutine itself: when it
    // keeps advancing, frames are advancing too and the predicate (not the main thread) is what has not
    // become true; when it stops, nothing was polling anymore. Diagnostics only -- the predicate, the
    // per-wait budget and every pass/fail decision are unchanged.
    private const float WaitProgressSeconds = 5f;
    // Test-only foyer hold: the native fixture walks into the party door within a second of the
    // roster barrier, so the pre-run foyer (character-select hall with both peers, live lobby UI and
    // no enemies) never lasts long enough to measure. `-etgm-foyer-dwell N` yields N seconds at two
    // points -- before the host starts the run and again before the door walk -- so the session-off
    // and session-on halves of the foyer each get the same sample. It changes no product state: the
    // probe only stops issuing input and keeps polling frames. Default 0 keeps every other launch
    // doing exactly what it did before.
    private int FoyerDwellSeconds
    {
        get
        {
            int value;
            return int.TryParse(Arg("-etgm-foyer-dwell"), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out value) && value > 0 ? value : 0;
        }
    }
    private IEnumerator DwellFoyer(string label)
    {
        int seconds = FoyerDwellSeconds;
        if (seconds <= 0) yield break;
        Log("FOYER-DWELL begin label=" + label + " seconds=" + seconds
            + " sessionStarted=" + Field<bool>("sessionStarted")
            + " foyer=" + (GameManager.Instance != null && GameManager.Instance.IsFoyer));
        float started = Time.realtimeSinceStartup;
        float until = started + seconds;
        int startedFrame = Time.frameCount;
        // #389：观察期内做一次右上角控件枚举（只在 ETGM_PROBE_UI_SCAN=1 时输出）。
        UiScanWrite("foyer-" + label);
        while (Time.realtimeSinceStartup < until) yield return null;
        Log("FOYER-DWELL end label=" + label
            + " elapsed=" + (Time.realtimeSinceStartup - started).ToString("0.0", CultureInfo.InvariantCulture) + "s"
            + " frames=" + (Time.frameCount - startedFrame));
    }
    private IEnumerator Wait(string label, Func<bool> predicate, float seconds, Func<string> detail = null)
    {
        Log("WAIT " + label);
        float started = Time.realtimeSinceStartup;
        float until = started + seconds;
        int startedFrame = Time.frameCount;
        float nextProgress = started + WaitProgressSeconds;
        while (!predicate())
        {
            if (mod != null && Field<long>("layoutMismatches") != 0)
                throw new InvalidOperationException("Host detected a dungeon layout mismatch while waiting for " + label);
            if (Time.realtimeSinceStartup >= until) throw new TimeoutException(label);
            if (Time.realtimeSinceStartup >= nextProgress)
            {
                nextProgress = Time.realtimeSinceStartup + WaitProgressSeconds;
                Log("WAIT-PROGRESS " + label
                    + " elapsed=" + (Time.realtimeSinceStartup - started).ToString("0.0", CultureInfo.InvariantCulture) + "s"
                    + " frames=" + (Time.frameCount - startedFrame)
                    + " budget=" + seconds.ToString("0", CultureInfo.InvariantCulture) + "s"
                    + (detail == null ? "" : " " + WaitDetail(detail)));
            }
            yield return null;
        }
        Log("READY " + label);
    }
    private static string WaitDetail(Func<string> detail)
    {
        try { return detail() ?? "unavailable"; }
        catch (Exception error) { return "detail-error " + error.GetType().Name; }
    }
    // The two sides enter the arena through the same floor transition, so a wait that names the peer
    // still missing a barrier file separates "this side never got there" from "the other side never
    // arrived" without guessing from process liveness.
    private string BarrierWaitDetail(string label)
    {
        string missing = "";
        foreach (string participant in roles)
            if (!File.Exists(Path.Combine(root, participant + "-" + label + ".ok")))
                missing = missing.Length == 0 ? participant : missing + "," + participant;
        return "barrier=" + label + " missing=" + (missing.Length == 0 ? "none" : missing);
    }
    // The same clauses as the "native floor" predicate, reported one by one so a single stalled line
    // names the clause that stayed false instead of costing another run to find out.
    private string FloorWaitDetail(int expected)
    {
        GameManager gm = GameManager.Instance;
        bool player = gm != null && gm.PrimaryPlayer != null;
        return "expected=" + expected
            + " sessionStarted=" + Field<bool>("sessionStarted")
            + " floorCounter=" + Field<int>(role == "A" ? "hostFloorCounter" : "myFloor")
            + " foyer=" + (gm != null && gm.IsFoyer)
            + " loading=" + (gm != null && gm.IsLoadingLevel)
            + " player=" + player
            + " dungeon=" + (gm != null && gm.Dungeon != null && gm.Dungeon.data != null)
            + " room=" + (player && gm.PrimaryPlayer.CurrentRoom != null)
            + " inputReady=" + (player && !gm.PrimaryPlayer.IsInputOverridden)
            + " falling=" + (player && gm.PrimaryPlayer.IsFalling)
            + " nativeFloorReady=" + Convert.ToBoolean(Call("NativeFloorReady", Field<object>("currentFloorDescriptor")))
            + " " + (role == "A" ? "hostGenAuthorityFloor" : "lastFollowedFloor") + "="
            + Field<int>(role == "A" ? "hostGenAuthorityFloor" : "lastFollowedFloor");
    }
    private IEnumerator Barrier(string label, Func<bool> complete = null)
    {
        File.WriteAllText(Path.Combine(root, role + "-" + label + ".ok"), "ready");
        yield return Wait(label, delegate {
            if (complete != null && complete()) return true;
            foreach (string participant in roles)
                if (!File.Exists(Path.Combine(root, participant + "-" + label + ".ok"))) return false;
            return true;
        }, 150f, delegate { return BarrierWaitDetail(label); });
    }
    // #241: every screenshot point used to `yield return new WaitForEndOfFrame()`. That waits for a
    // frame to be presented with no bound at all, and "only ever satisfied at the end of a presented
    // frame" is exactly the shape of the reported hang. This replaces it with a bounded wait; the bound
    // is 2 s because a normal frame interval is ~10-33 ms (Application.targetFrameRate = 30 in Awake),
    // i.e. 2 s is ~60 missed frames, so nothing that still presents frames can reach it, while a frame
    // counter that never advances fails loudly instead of hanging the whole run.
    //
    // What stays the same: the wait still yields to the player loop and returns as soon as a frame has
    // been presented (Time.frameCount advanced), and every call site still captures the screenshot it
    // captured before. Only "the frame counter did not advance for 2 s" is a failure, and that failure
    // is reported with Check(false, ...) instead of being swallowed or skipped.
    private const float PhotoFrameSeconds = 2f;
    private IEnumerator WaitForPhotoFrame(string label)
    {
        int frameAtStart = Time.frameCount;
        float started = Time.realtimeSinceStartup;
        float deadline = started + PhotoFrameSeconds;
        while (Time.realtimeSinceStartup < deadline && Time.frameCount <= frameAtStart)
            yield return null;
        // A frame was presented (however long it took): the screenshot below is captured as before.
        if (Time.frameCount > frameAtStart) yield break;
        float stalledMs = (Time.realtimeSinceStartup - started) * 1000f;
        // This wait is itself evidence of a stall; mark it reported so the per-frame detector does not
        // print a second line for the same segment. The line is written after the fact (see the note on
        // ObserveFrameFocus): it names how long the counter stood still, not what the window did.
        focusStallReported = true;
        LogFocusStall(stalledMs);
        Check(false, "photo frame never presented " + label + " (waited "
            + stalledMs.ToString("F0", CultureInfo.InvariantCulture) + " ms without the frame counter advancing;"
            + " frame=" + Time.frameCount + " atStart=" + frameAtStart + ")");
    }
    private void ObserveFossilizedGunPrefab()
    {
        try
        {
            Gun gun = PickupObjectDatabase.GetById(196) as Gun;
            if (gun == null || gun.DefaultModule == null || gun.DefaultModule.projectiles == null)
            {
                Log("FOSSILIZED-PREFAB unavailable item=196");
                return;
            }
            Log("FOSSILIZED-PREFAB item=" + gun.PickupObjectId + " name=" + gun.name
                + " scope=default-module projectiles=" + gun.DefaultModule.projectiles.Count);
            foreach (SpawnObjectOnReloadPressed reload in gun.GetComponents<SpawnObjectOnReloadPressed>())
                Log("FOSSILIZED-RELOAD actual=" + reload.RequiresActualReload
                    + " synergy=" + reload.RequiresSynergy + " required=" + reload.RequiredSynergy
                    + " object=" + (reload.SpawnObject == null ? "null" : reload.SpawnObject.name));
            for (int i = 0; i < gun.DefaultModule.projectiles.Count; i++)
            {
                Projectile projectile = gun.DefaultModule.projectiles[i];
                if (projectile == null) { Log("FOSSILIZED-PROJECTILE index=" + i + " null"); continue; }
                BeamController beam = projectile.GetComponent<BeamController>();
                GoopModifier[] modifiers = projectile.GetComponentsInChildren<GoopModifier>(true);
                Log("FOSSILIZED-PROJECTILE index=" + i + " name=" + projectile.name
                    + " beam=" + (beam == null ? "none" : beam.GetType().FullName)
                    + " goopModifiers=" + modifiers.Length);
                foreach (GoopModifier goop in modifiers)
                    Log(String.Format(CultureInfo.InvariantCulture,
                        "FOSSILIZED-GOOP index={0} object={1} definition={2} flight={3} frequency={4:R} radius={5:R} beamEnd={6} endRadius={7:R} collision={8} collisionRadius={9:R} offset=({10:R},{11:R}) synergy={12} required={13}",
                        i, goop.name, goop.goopDefinition == null ? "null" : goop.goopDefinition.name,
                        goop.SpawnGoopInFlight, goop.InFlightSpawnFrequency, goop.InFlightSpawnRadius,
                        goop.SpawnAtBeamEnd, goop.BeamEndRadius, goop.SpawnGoopOnCollision,
                        goop.CollisionSpawnRadius, goop.spawnOffset.x, goop.spawnOffset.y,
                        goop.IsSynergyContingent, goop.RequiredSynergy));
            }
        }
        catch (Exception ex)
        {
            Log("FOSSILIZED-PREFAB observation-error " + ex);
        }
    }

    private IEnumerator Start()
    {
        mod = EtgMultiplayerPlugin.Instance;
        if (!lightRecording)
        {
            OnScreenAbInstall();
            PerfAbInstall();
        }
        // #216/#217/#220/#236: the teammate-presentation recorder is started only for the
        // floor-progression entry. Its window is that entry's own bounded window plus the 30 s its
        // driver's deadline adds, sampled once per second (the recorder's default interval), so
        // maxSamples is exactly maxSeconds. Time.unscaledTime is the clock the product itself uses for
        // Peer.lastPacketTime (src/EtgMultiplayerMod.cs:295), which is what the recorder compares against.
        // A/B allocation control (-etgm-teammate-capture off): the recorder is the only fixture code
        // that allocates per VFX/sound event, so leaving it unstarted isolates its share of the
        // process allocation from the product's. The floor progression itself is untouched.
        bool teammateCaptureOff = string.Compare(Arg("-etgm-teammate-capture"), "off", StringComparison.OrdinalIgnoreCase) == 0;
        // #270 H9: the recorder itself is heavy collection; Performance never constructs or starts it.
        if (FloorProgressionMode && !teammateCaptureOff && CaptureProfilePlan.AllowsMotion(captureProfile))
        {
            int teammateSeconds = (int)FloorProgressionSeconds + 30;
            TeammatePresentationCaptureOptions teammateOptions = new TeammatePresentationCaptureOptions();
            teammateOptions.mode = "floor-progression";
            teammateOptions.role = role ?? "";
            teammateOptions.maxSeconds = teammateSeconds;
            teammateOptions.maxSamples = teammateSeconds;
            teammateCapture = new TeammatePresentationCapture();
            teammateCapture.Start(teammateOptions, mod);
            Log("TEAMMATE-CAPTURE start role=" + teammateOptions.role
                + " seconds=" + teammateSeconds.ToString(CultureInfo.InvariantCulture));
        }
        else if (FloorProgressionMode && teammateCaptureOff)
            Log("TEAMMATE-CAPTURE disabled -etgm-teammate-capture=off (A/B allocation control)");
        else if (FloorProgressionMode)
            Log("TEAMMATE-CAPTURE disabled profile=" + captureProfile);
        Stack<IEnumerator> stack = new Stack<IEnumerator>();
        if (!passiveClient) stack.Push(DrainProbeCaptures());
        stack.Push(frameTimingPair ? RunFrameTimingPair() : passiveClient ? RunPassiveClient() : Run());
        while (stack.Count > 0)
        {
            object next = null;
            Exception failure = null;
            try
            {
                IEnumerator top = stack.Peek();
                if (!top.MoveNext()) { stack.Pop(); continue; }
                next = top.Current;
                IEnumerator nested = next as IEnumerator;
                if (nested != null) { stack.Push(nested); continue; }
            }
            catch (Exception e) { failure = e; }
            if (failure != null)
            {
                if (lightRecording)
                {
                    FinishPassiveClient("failure", "FAIL " + failure);
                    Application.Quit();
                }
                else Finish("FAIL " + failure);
                yield break;
            }
            yield return next;
        }
        if (lightRecording)
        {
            FinishPassiveClient(passiveStopRequested ? "stop-request" : "duration");
            Application.Quit();
        }
        else Finish("PASS real play");
    }
    private void Finish(string result)
    {
        if (!captureProfileCloseWritten) WriteCaptureProfile("close"); // W-SHARED-16: close before teardown can throw; idempotent, :1524 final write kept
        FinishProbeRoomCamera();
        // Every player the fixture raised goes back to its own captured value here as well, so a driver
        // whose own finally block never ran (or that raised through the shared path only) cannot leave a
        // raised player behind. Idempotent: a per-player original applied twice is the same value.
        if (fixtureHealthArmed) fixtureHealthRestored = InstanceRestoreFixtureHealth();
        // g165: the packet observer writes its own receipt only when it was really
        // installed, and an observer failure is converted into a non-PASS verdict
        // here instead of being left as a silent pass.
        if (packetObservationFailed) result = "FAIL packet-observation " + packetObservationFailure;
        WriteProjectilePacketObservation();
        File.WriteAllText(Path.Combine(output, "capture-summary.json"), "{\"schema\":1,\"mode\":\""
            + (Arg("-etgm-screenshot-capture") ?? "unity") + "\",\"requested\":" + captureSequence + "}");
        result = RecordSteamRelayGuard(result);
        result = RecordCombatResponseEvidence(result);
        result = RecordCombatEvidence(result);
        result = RecordResponseEvidence(result);
        ProbePlatformIsolation.Record(output);
        // Fixture-owned arena (prototype + flow + this helper's own Harmony owner) is released here,
        // after the run is decided and before the probe quits. Native assets are never destroyed.
        OnScreenAbFinish();
        PerfAbFinish();
        if (ProjectileInstanceArena.Enabled) ProjectileInstanceArena.Uninstall();
        // #216/#217/#220/#236: the recorder's receipt is written here, i.e. after the floor-progression
        // driver has written its own per-floor receipt (RunFloorProgression runs inside Run) and while
        // realplay.log is still open, so its one line lands in the probe log.
        WriteTeammateCaptureReceipt();
        // #238: the receive/create/defer observer's two bounded tables are guaranteed to land from the
        // shared shutdown point even when the chain-gunner driver did not call the write itself. The
        // observer is fixture-side (read-only, declared overhead); a write failure is logged and the
        // run is not turned into a pass by a missing table (the wrapper requires both tables).
        ChainGunnerObserverFinishWrite();
        // #270: close receipt first, then the independent self-check. Only heavy collectors the
        // profile forbade can fail the run; the light frame table is never part of that predicate.
        WriteCaptureProfile("close");
        if (probeLedger) RealPlayFrameLedger.Close("probe-close");
        if (RealPlayModInstrumentation.Installed) RealPlayModInstrumentation.Close("probe-close");
        if (RealPlayFramePhase.On)
        {
            Camera.onPreRender -= PhaseCameraPreRender;
            Camera.onPostRender -= PhaseCameraPostRender;
            Application.onBeforeRender -= PhaseApplicationBeforeRender;
        }
        PhaseTraceApproachClose();
        RealPlayFramePhase.Close("probe-close");
        if (RealPlayCoroAllocSweep.On) Log(RealPlayCoroAllocSweep.Receipt());
        List<string> captureProfileViolations = CaptureProfileViolations();
        if (captureProfileViolations.Count > 0)
        {
            result = "FAIL capture-profile-violation " + string.Join(",", captureProfileViolations.ToArray());
        }
        Log(result);
        CloseProbeLogs();
        File.WriteAllText(Path.Combine(output, "done.txt"), result);
        Application.Quit();
    }
    private static bool ProbeGraphicsMatches(string threading, string backend, bool multithreaded, string deviceType)
    {
        if ((threading != "default" && threading != "single") || (backend != "native" && backend != "glcore")) return false;
        string expectedDevice = backend == "glcore" ? "OpenGLCore" : "Direct3D11";
        if (backend != "native" && deviceType != expectedDevice) return false;
        return threading != "single" || (!multithreaded && deviceType == expectedDevice);
    }
    private IEnumerator Run()
    {
        string observation = Arg("-etgm-combat-observation-seconds");
        if (observation != null)
            Check(CombatMode && !FullRunMode && !FloorProgressionMode && roles.Length == 2
                && int.TryParse(observation, NumberStyles.None, CultureInfo.InvariantCulture, out combatObservationSeconds)
                && combatObservationSeconds >= 60, "COMBAT-OBSERVATION requires two-role Combat and at least 60 seconds");
        // #91/#315: unconditional dispatch proof. This line is outside every if on purpose: it must be
        // visible in any window so "the sidecar never started" can be told apart from "it started but
        // returned", before any pilot branch is judged.
        string dispatchEntry = Arg("-etgm-boss-room-entry") ?? "<none>";
        Log("PROBE-DISPATCH bossRoomEntry=" + dispatchEntry
            + " floorProgression=" + (Arg("-etgm-floor-progression") ?? "<none>")
            + " probeReady=" + (this != null && !string.IsNullOrEmpty(output))
            + " frame=" + Time.frameCount);
        Logger.LogInfo("PROBE-DISPATCH bossRoomEntry=" + dispatchEntry + " frame=" + Time.frameCount);
        GraphicsEvidence graphics = new GraphicsEvidence {
            requested = Arg("-etgm-graphics-threading") ?? "default",
            backendRequested = Arg("-etgm-graphics-backend") ?? "native",
            multithreaded = SystemInfo.graphicsMultiThreaded,
            deviceType = SystemInfo.graphicsDeviceType.ToString(),
            deviceName = SystemInfo.graphicsDeviceName,
            deviceVersion = SystemInfo.graphicsDeviceVersion,
            unityVersion = Application.unityVersion
        };
        File.WriteAllText(Path.Combine(output, "graphics-runtime.json"), JsonUtility.ToJson(graphics, true));
        Check(ProbeGraphicsMatches(graphics.requested, graphics.backendRequested,
            graphics.multithreaded, graphics.deviceType), "requested native graphics mode");
        yield return Wait("native main menu", delegate {
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            return menu != null && GameManager.HasInstance && !GameManager.Instance.IsLoadingLevel
                && (bool)typeof(MainMenuFoyerController).GetField("Initialized", Hidden).GetValue(menu);
        }, 60f);
        AuditNativePresentationHooks();
        yield return UiNetCaptureMenu();
        if (Arg("-etgm-isolation-only") == "true") AuditBeholsterChargeAssets();
        if (Arg("-etgm-isolation-only") == "true")
        {
            yield return Wait("isolation-only native window placement", delegate {
                return Field<bool>("windowPlacedLogged");
            }, 10f);
            ProbeIsolationEvidence.Record(output);
            ProbePlatformIsolation.Record(output);
            File.WriteAllText(Path.Combine(root, role + "-selected.ok"), "isolation-only");
            yield return Wait("isolation-only window evidence", delegate {
                return File.Exists(Path.Combine(output, "window-layout.json"));
            }, 10f);
            Log("ISOLATION-ONLY native main menu verified; no run started");
            if (DesktopCapture) CaptureProbeScreenshot(Path.Combine(output, "isolation-menu.png"));
            yield break;
        }
        if (HostRestarted)
        {
            yield return OpenHostRestartMenu();
        }
        else if (RecoveryRestarted)
        {
            yield return OpenRecoveryRestartMenu();
        }
        else
        {
        MainMenuFoyerController mainMenu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
        typeof(MainMenuFoyerController).GetMethod("NewGameInternal", Hidden).Invoke(mainMenu, null);
        yield return Wait("native selector", delegate {
            return Foyer.Instance != null && Foyer.Instance.CurrentSelectedCharacterFlag != null;
        }, 30f);
        FoyerCharacterSelectFlag selected = null;
        string character = Arg("-etgm-real-character") ?? "PlayerRogue";
        foreach (FoyerCharacterSelectFlag flag in UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>())
            if (flag.CharacterPrefabPath == character && !flag.IsAlternateCostume && flag.CanBeSelected())
            { selected = flag; break; }
        Check(selected != null, "native character selectable: " + character);
        Foyer.Instance.StartCoroutine(Foyer.Instance.OnSelectedCharacter(0f, selected));
        yield return Wait("native player", delegate {
            return GameManager.Instance.PrimaryPlayer != null && !GameManager.Instance.PrimaryPlayer.IsInputOverridden;
        }, 30f);
        ObserveFossilizedGunPrefab();
        yield return Barrier("selected");
        yield return Wait(roles.Length + "-player foyer roster", delegate {
            byte mask = (byte)((1 << roles.Length) - 1);
            return Field<byte>("lobbyFoyerMask") == mask && Field<byte>("lobbyMembers") == mask;
        }, 45f);
        Log("SAVE-INPUT runs=" + GameStatsManager.Instance.GetPlayerStatValue(TrackedStats.TIMES_REACHED_GUNGEON));
        yield return UiNetCaptureFoyer();
        // Session-off half of the test-only foyer sample (see DwellFoyer). Zero unless requested.
        yield return DwellFoyer("pre-session");
        if (role == "A") GameManager.Instance.InitializeForRunWithSeed(
            int.Parse(Arg("-etgm-real-seed") ?? "892748981", CultureInfo.InvariantCulture));
        // Session-on half: the host has just started the run, the peers are still standing in the
        // foyer, and the party door has not been walked into yet.
        yield return DwellFoyer("post-session");
        if (FullRunBossRush) yield return EnterFullRunBossRush();
        else
        {
        FoyerGungeonDoor door = Field<FoyerGungeonDoor>("foyerPartyDoor");
        Check(door != null && door.specRigidbody != null, "native entrance registered");
        Vector2 entranceGoal = door.specRigidbody.UnitCenter + Vector2.down * 1.5f
            + Vector2.right * ((Array.IndexOf(roles, role) - (roles.Length - 1) * 0.5f) * 0.6f);
        if (combatObservationSeconds > 0)
        {
            combatPlayer = GameManager.Instance.PrimaryPlayer;
            combatPlayer.specRigidbody.OnCollision += ObserveFullRunObstacle;
            float until = Time.realtimeSinceStartup + 60f;
            while (GameManager.Instance.IsFoyer)
            {
                if (Time.realtimeSinceStartup >= until) throw new TimeoutException("Combat observation native entrance walk");
                CombatMoveTo(entranceGoal);
                yield return null;
            }
            combatPlayer.specRigidbody.OnCollision -= ObserveFullRunObstacle;
            ReleaseCombatInput();
        }
        else if (NativeCombatMode)
        {
            combatPlayer = GameManager.Instance.PrimaryPlayer;
            combatPlayer.specRigidbody.OnCollision += ObserveCombatCollision;
            float walkUntil = Time.realtimeSinceStartup + 60f;
            // #21 C21-FIX（fixture-only）：foyer 入场走位的有界恢复。实测（build/issue21-live-a-20261020-
            // 030057/、-030331/）host 在 NPC/facewall 旁卡成 path=0/0 恒定直至 60 s 超时；#245 的
            // room-walk 兜底只在 WalkCombatRoom（CombatWalkArm）内生效，这段 foyer 走位没有恢复路径。
            // 这里只加：连续 ≥5 s path=0/0 且相对窗口起点位移 <0.5 单位 → 垂直侧移一次；再连续
            // ≥5 s 无前进 → WarpToPoint(entranceGoal) 兜底一次（与 :1164 非战斗路径同一个原生调用），
            // 随后等真实进房；60 s 超时保留。不改 RealPlayCombat.cs / runner / 产品 src。
            const float foyerEmptyPathSeconds = 5f;
            const float foyerNoProgressGain = .5f;
            const float foyerSidestepSeconds = .6f;
            const float foyerSidestepReach = 1.4f;
            float foyerEmptyPathSince = -1f;
            Vector2 foyerEmptyPathAt = Vector2.zero;
            bool foyerSidestepDone = false, foyerWarpDone = false;
            int foyerSidesteps = 0, foyerWarps = 0;
            while (GameManager.Instance.IsFoyer
                && (Vector2.Distance(combatPlayer.CenterPosition, entranceGoal) > 0.6f || foyerWarpDone))
            {
                if (Time.realtimeSinceStartup > walkUntil) throw new TimeoutException("Combat native foyer entrance walk");
                if (!foyerWarpDone)
                {
                    Vector2 here = combatPlayer.CenterPosition;
                    float now = Time.realtimeSinceStartup;
                    bool emptyPath = combatPath.Count == 0 && combatPathAt == 0;
                    if (!emptyPath || combatPlayer.IsInputOverridden)
                    {
                        foyerEmptyPathSince = -1f;
                    }
                    else if (foyerEmptyPathSince < 0f)
                    {
                        foyerEmptyPathSince = now; foyerEmptyPathAt = here;
                    }
                    else if (now - foyerEmptyPathSince >= foyerEmptyPathSeconds)
                    {
                        float gained = Vector2.Distance(here, foyerEmptyPathAt);
                        if (gained >= foyerNoProgressGain)
                        {
                            // 仍在挪动：只重新起算窗口，不做恢复。
                            foyerEmptyPathSince = now; foyerEmptyPathAt = here;
                        }
                        else if (!foyerSidestepDone)
                        {
                            // 恢复①：相对目标方向垂直侧移重试一次，优先选清空线的一侧。
                            foyerSidestepDone = true; foyerSidesteps++;
                            Vector2 forward = (entranceGoal - here).normalized;
                            Vector2 side = new Vector2(-forward.y, forward.x);
                            if (!CombatClearLine(here, here + side * foyerSidestepReach)) side = -side;
                            Log("COMBAT-FOYER-WALK-RECOVERY step=sidestep here=" + here + " goal=" + entranceGoal
                                + " path=" + combatPathAt + "/" + combatPath.Count
                                + " emptyFor=" + (now - foyerEmptyPathSince).ToString("F1", CultureInfo.InvariantCulture)
                                + " gained=" + gained.ToString("F2", CultureInfo.InvariantCulture)
                                + " threshold=" + foyerNoProgressGain.ToString("F2", CultureInfo.InvariantCulture)
                                + " dir=" + side
                                + " clear=" + CombatClearLine(here, here + side * foyerSidestepReach)
                                + " sidesteps=" + foyerSidesteps + "/1 warps=" + foyerWarps + "/1");
                            combatPath.Clear(); combatPathAt = 0; combatRepathAt = 0f;
                            combatProgressAt = now; combatAvoidUntil = 0f;
                            combatPlayer.usingForcedInput = true;
                            float sidestepUntil = now + foyerSidestepSeconds;
                            while (Time.realtimeSinceStartup < sidestepUntil)
                            {
                                combatPlayer.forcedInput = side;
                                yield return null;
                                if (!GameManager.Instance.IsFoyer) break;
                            }
                            foyerEmptyPathSince = -1f;
                        }
                        else if (combatObservationSeconds == 0)
                        {
                            // 恢复②：侧移后仍无前进 → 原生 WarpToPoint 兜底一次，随后等真实进房。
                            foyerWarpDone = true; foyerWarps++;
                            Log("COMBAT-FOYER-WALK-RECOVERY step=warp here=" + here + " goal=" + entranceGoal
                                + " path=" + combatPathAt + "/" + combatPath.Count
                                + " emptyFor=" + (now - foyerEmptyPathSince).ToString("F1", CultureInfo.InvariantCulture)
                                + " gained=" + gained.ToString("F2", CultureInfo.InvariantCulture)
                                + " threshold=" + foyerNoProgressGain.ToString("F2", CultureInfo.InvariantCulture)
                                + " dir=none sidesteps=" + foyerSidesteps + "/1 warps=" + foyerWarps + "/1");
                            combatPlayer.WarpToPoint(entranceGoal, false, true);
                            combatPath.Clear(); combatPathAt = 0; combatRepathAt = 0f;
                            combatProgressAt = Time.realtimeSinceStartup; combatAvoidUntil = 0f;
                            foyerEmptyPathSince = -1f;
                        }
                    }
                }
                if (!GameManager.Instance.IsFoyer) break;
                CombatMoveTo(entranceGoal); yield return null;
            }
            ReleaseCombatInput();
        }
        else GameManager.Instance.PrimaryPlayer.WarpToPoint(entranceGoal, false, true);
        }
        }
        if (Arg("-etgm-boss-presentation-fixture") == "true" && BossFixtureMode)
        {
            // Named fixture: native elevator(s), no normal-room combat, unchanged character attack.
            yield return BossFixtureChecks();
            if (BossFixtureProblem != null) throw new InvalidOperationException("BOSS-FIXTURE " + BossFixtureProblem);
            yield break;
        }
        if (BossPresentationGorgunRoomEntryMode)
        {
            // #84 real dedicated floor-2 boss room (tests-only): this entry owns its own native elevator
            // descend, room identity check, boss-door gather, product boarding, native intro and kill, so
            // it replaces the ordinary run flow instead of running beside it.
            yield return BossPresentationGorgunRoomEntryChecks();
            if (bossPresentationGorgunRoomEntryProblem != null)
                throw new InvalidOperationException("GORGUN-ROOM " + bossPresentationGorgunRoomEntryProblem);
            yield break;
        }
        if (BossPresentationWallmongerRoomMode)
        {
            // #91 pilot: the floor-progression driver below owns floor advance (whitelisted dual mode,
            // FI-020), so the pilot runs as a sidecar coroutine instead of competing for this yield chain.
            // DemonWall only appears on floor 4 (CATACOMBGEON), which the pilot cannot reach with a
            // single elevator descent — the multi-floor walk is the progression driver's job.
            StartCoroutine(BossPresentationWallmongerRoomChecks());
        }
        if (FloorProgressionMode)
        {
            // Test-only direct-boss fixture: skip normal room clearing, warp both peers to the
            // product's own boss-door meeting point, let the native assembly board them together,
            // then run the ordinary boss-room fight. It is selected by ETGM_DIRECT_BOSS=1 so the
            // normal floor-progression receipt path is untouched.
            if (Environment.GetEnvironmentVariable("ETGM_DIRECT_BOSS") == "1")
            {
                yield return RunDirectBossFloor();
                yield break;
            }
            // The per-floor driver owns its own 1..5 loop, receipts and native-departure evidence.
            yield return RunFloorProgression();
            yield break;
        }
        int floorCount = int.Parse(Arg("-etgm-real-floors") ?? "2", CultureInfo.InvariantCulture);
        FullRunStage[] stages = FullRunMode ? FullRunStages(FullRunRouteName) : null;
        int worldCount = stages == null ? floorCount : stages.Length;
        for (int floor = HostRestarted ? 3 : 1; floor <= worldCount; floor++)
        {
            if (FullRunMode)
            {
                fullRunStage = stages[floor - 1];
                fullRunStageStatus[floor] = "PENDING";
                fullRunClearedBossRooms.Clear();
                WriteFullRunStages();
            }
            int expected = floor;
            yield return Wait("native floor " + floor, delegate {
                GameManager gm = GameManager.Instance;
                return Field<bool>("sessionStarted") && Field<int>(role == "A" ? "hostFloorCounter" : "myFloor") == expected
                    && gm != null && !gm.IsFoyer && !gm.IsLoadingLevel && gm.PrimaryPlayer != null
                    && gm.Dungeon != null && gm.Dungeon.data != null
                    && gm.PrimaryPlayer.CurrentRoom != null && !gm.PrimaryPlayer.IsInputOverridden
                    && !gm.PrimaryPlayer.IsFalling
                    && Convert.ToBoolean(Call("NativeFloorReady", Field<object>("currentFloorDescriptor")))
                    && (role == "A" ? Field<int>("hostGenAuthorityFloor") == expected
                        : Field<int>("lastFollowedFloor") == expected);
            }, 150f, delegate { return FloorWaitDetail(expected); });
            if (role != "A")
            {
                Check(Field<int>("clientGenAuthorityFloor") == floor && Field<bool>("clientGenAuthComplete"),
                    "host snapshot applied before floor ready");
                Check(Field<long>("genAuthorityOverrides") > 0, "generation consumed host inputs");
            }
            uint layout = Convert.ToUInt32(Call("LocalLayoutHash"));
            if (FullRunMode)
                Check(GameManager.Instance.GetLastLoadedLevelDefinition().dungeonSceneName == fullRunStage.scene,
                    "FULLRUN native route scene world=" + floor + " chapter=" + fullRunStage.chapter
                    + " expected=" + fullRunStage.scene);
            if (FullRunBossRush)
                Check(GameManager.Instance.CurrentGameMode == GameManager.GameMode.BOSSRUSH
                    && Member<byte>(Field<object>("currentFloorDescriptor"), "bossRushMode") == 2
                    && Convert.ToBoolean(Call("NativeBossRushFloorMatches", Field<object>("currentFloorDescriptor"),
                        GameManager.Instance, GameManager.Instance.GetLastLoadedLevelDefinition())),
                    "BOSSRUSH native mode and forced flow match host descriptor");
            DungeonAuthorityCodecChecks.Run(mod, role == "A", Check);
            Check(layout != 0, "nonzero native layout");
            Check(Field<long>(role == "A" ? "dungeonLayoutsCaptured" : "dungeonLayoutsReplayed") >= (HostRestarted ? floor - 1 : floor),
                role == "A" ? "host captured resolved native layout" : "client bypassed native layout builder");
            string state = layout.ToString("X8") + "\t" + GameManager.Instance.Dungeon.data.rooms.Count
                + "\t" + GameManager.Instance.GetLastLoadedLevelDefinition().dungeonSceneName
                + "\t" + TopologyHash();
            File.WriteAllText(Path.Combine(root, role + "-floor" + floor + ".tsv"), state);
            WriteStaticObjects(floor, "ready-objects");
            Log("FLOOR " + floor + " " + state);
            yield return Barrier("floor" + floor);
            yield return new WaitForSeconds(2f);
            WriteStaticObjects(floor);
            yield return Barrier("objects" + floor);
            foreach (string participant in roles)
                Check(File.ReadAllText(Path.Combine(root, "A-generated-objects" + floor + ".tsv"))
                    == File.ReadAllText(Path.Combine(root, participant + "-generated-objects" + floor + ".tsv")),
                    "generated room objects agree " + participant + " floor " + floor);
            foreach (string participant in roles)
                Check(File.ReadAllText(Path.Combine(root, "A-floor" + floor + ".tsv"))
                    == File.ReadAllText(Path.Combine(root, participant + "-floor" + floor + ".tsv")),
                    "different-save layout agrees " + participant + " floor " + floor);
            foreach (string participant in roles)
                Check(File.ReadAllText(Path.Combine(root, "A-objects" + floor + ".tsv"))
                    == File.ReadAllText(Path.Combine(root, participant + "-objects" + floor + ".tsv")),
                    "static room objects agree " + participant + " floor " + floor);
            if (FullRunMode ? fullRunStage.departure == "ending" || fullRunStage.departure == "bossrush-victory" : floor == 5)
            {
                int initialized = 0;
                foreach (RoomHandler room in GameManager.Instance.Dungeon.data.rooms)
                    if (room.hierarchyParent != null)
                        foreach (DraGunRoomPlaceable placeable in room.hierarchyParent.GetComponentsInChildren<DraGunRoomPlaceable>(true))
                        {
                            Check(AccessTools.Field(typeof(DraGunRoomPlaceable), "m_deathBridge").GetValue(placeable) != null,
                                "Dragun room death bridge initialized");
                            Check((Vector2)AccessTools.Field(typeof(DraGunRoomPlaceable), "m_roomMin").GetValue(placeable)
                                == room.area.UnitBottomLeft, "Dragun room bounds initialized");
                            initialized++;
                        }
                Check(initialized > 0, "native Dragun room present on Forge");
            }
            // #241: bounded wait instead of WaitForEndOfFrame (see WaitForPhotoFrame).
            yield return WaitForPhotoFrame("floor" + floor);
            CaptureProbeScreenshot(Path.Combine(output, "floor" + floor + ".png"));
            yield return new WaitForSeconds(1f);
            yield return Barrier("checked" + floor);
            if (floor == 1) yield return CheckSteamRelayGate();
            if (floor == 1) yield return UiNetCaptureFloor();
            if (ProjectileCaseMode)
            {
                // g193 (#23): the teammate-straight entry has its own driver -- it fires the real
                // player gun instead of the authored enemy wave schedule -- and the authored cases
                // keep the branch they had.
                if (TeammateProjectileCaseMode)
                {
                    yield return TeammateProjectileCaseChecks();
                    yield break;
                }
                yield return ProjectileCaseChecks();
                yield break;
            }
            if (ProjectileInstanceMode)
            {
                if (RobotechMode) yield return RobotechLockCounterCurveChecks();
                else if (BoomerangMode) yield return BoomerangReturnChecks();
                else if (InputGuidedMode) yield return InputGuidedOwnerAimChecks();
                else if (GrenadeMode) yield return GrenadeHeightBounceChecks();
                else if (InstantRoomMode) yield return InstantRoomDamageChecks();
                else if (ChancebulonMode) yield return ChancebulonMouthChecks();
                else if (TachyonMode) yield return TachyonEndpointReverseChecks();
                else if (InstantSingleMode) yield return InstantSingleTargetChecks();
                else if (RaidenBeamMode) yield return RaidenBeamChecks();
                else if (BlackHoleMode) yield return BlackHoleBaseFieldChecks();
                else if (TrailZoneMode) yield return TrailZoneDelayedHitChecks();
                else if (PurpleWizardMode) yield return PurpleWizardChecks();
                else if (NegativeSpaceMode) yield return NegativeSpaceChecks();
                else if (ShotgrubMode) yield return ShotgrubChecks();
                else if (DemonWallSpewMode) yield return DemonWallSpewChecks();
                else if (ProjectileTrapMode) yield return ProjectileTrapChecks();
                else if (HelicopterLightningMode) yield return HelicopterLightningChecks();

        else if (LeadMaidenMode) yield return LeadMaidenChecks();
        else if (TankTreaderMode) yield return TankTreaderChecks();
        else if (BlueShotgunMode) yield return BlueShotgunChecks();
        else if (GatlingGullMode) yield return GatlingGullChecks();
        else if (MineFlayerMode) yield return MineFlayerChecks();
                else if (DragunRocketMode) yield return DragunRocketChecks();
                // #74: the flame pipe contact entry's own check group; every other entry keeps its branch.
                else if (ForgeFlamePipeMode) yield return ForgeFlamePipeChecks();
                // #207: the SnakeGuy vfx child-phase entry owns its own check group.
                else if (SnakeGuyPartsPoseMode) yield return SnakeGuyPartsPoseChecks();
                else if (MetalGearRatLaserMode) yield return MetalGearRatLaserChecks();
                else if (BossIntroBlobulordMode) yield return BossIntroBlobulordChecks();
                else if (BossPresentationBulletKingMode) yield return BossPresentationBulletKingChecks();
                // #78: the Old King presentation entry runs its own case/cycle loop and writes one
                // receipt per case.
                else if (BossIntroOldKingMode) yield return BossPresentationOldKingChecks();
                else if (BossPresentationBeholsterMode) yield return BossPresentationBeholsterChecks();
                // #83: the glitch beholster pair entry runs its own case/cycle loop and writes one
                // receipt per case.
                else if (BossIntroGlitchBeholsterMode) yield return BossPresentationGlitchBeholsterChecks();
                else if (BossPresentationGorgunMode) yield return BossPresentationGorgunChecks();
                else if (BossPresentationHighpriestMode) yield return BossPresentationHighpriestChecks();
                else if (BossPresentationWallmongerMode) yield return BossPresentationWallmongerChecks();
                // #91 pilot: the real boss-room entry driver (tests/RealPlayBossPresentationWallmongerRoom.cs).
                else if (BossPresentationWallmongerRoomMode) yield return BossPresentationWallmongerRoomChecks();
                // #87: the Mine Flayer presentation entry drives its own S1a/S1b/S2/S3 stages and writes one
                // receipt per role.
                else if (MineflayerMode) yield return BossPresentationMineflayerChecks();
                // #88: the Treadnaught presentation entry runs its own case/cycle loop and writes one
                // receipt per cycle inside the same two-peer window.
                else if (BossPresentationTreadnaughtMode) yield return BossPresentationTreadnaughtChecks();
                // #93: the Advanced Dragun presentation entry owns its case loop, its barriers and receipts.
                else if (BossPresentationAdvancedDragunMode) yield return BossPresentationAdvancedDragunChecks();
                else if (BossPresentationKillpillarsMode) yield return BossPresentationKillpillarsChecks();
                // #94: the Resourceful Rat presentation entry runs its own dialogue/burrow/mech-transition
                // cases and writes one receipt per case inside the same two-peer window.
                else if (BossPresentationRatMode) yield return BossPresentationRatChecks();
                // #80: the Gatling Gull presentation entry owns its own check group and receipts.
                else if (GullMode) yield return BossPresentationGullChecks();
                else if (ChainGunnerMode) yield return ChainGunnerChecks();
                else if (ChainGunnerLiveMode) yield return ChainGunnerLiveChecks();
                // #72: the challenge modifier's own check group; every other entry keeps its branch.
                else if (CircleBurstMode) yield return CircleBurstChecks();
                else if (CoalPartsPoseMode) yield return CoalPartsPoseChecks();
                // #205: the Mouser death-shard entry owns its own check group.
                else if (MouserPartsDeathMode) yield return MouserPartsDeathChecks();
                // #71: the original Meduzi stone-eyes instance has its own check group.
                else if (MeduziStoneEyesMode) yield return MeduziStoneEyesChecks();
                // #203: the Tarnisher sub-object phase entry owns its own check group.
                else if (TarnisherPartsMode) yield return TarnisherPartsPoseChecks();
                // #193: the DynamiteGuy sub-object phase entry owns its own check group.
                else if (DynamitePartsPoseMode) yield return DynamitePartsPoseChecks();
                // #312: the replica-hit regression owns its own check group; it is an observation
                // fixture only and never changes product collision/damage behavior.
                else if (ReplicaHitMode) yield return ReplicaHitChecks();
                // #79: the twins presentation entry owns its case loop, its barriers and one receipt per case.
                else if (RealPlayBossPresentationTwinsCase.Mode) yield return RealPlayBossPresentationTwinsCase.RunChecks(output, role);
                // #86: the Cannonbalrog presentation entry owns its case loop, its barriers and its receipts.
                else if (BossPresentationCannonbalrogMode) yield return BossPresentationCannonbalrogChecks();
                // #85: the Ammoconda presentation entry owns its case loop, its barriers and one receipt per case.
                else if (RealPlayBossPresentationAmmocondaCase.Mode) yield return RealPlayBossPresentationAmmocondaCase.RunChecks(output, role);
                // #92: the High Dragun presentation entry owns its case loop, its barriers and its receipts.
                else if (BossPresentationDragunMode) yield return BossPresentationDragunChecks();
                else yield return ProjectileInstanceChecks();
                yield break;
            }
            if (floor == 1 && Arg("-etgm-recovery-completion") == "true")
                yield return RecoveryCompletionChecks();
            if (floor == 1 && RecoveryRestartMode)
                yield return RecoveryRestartChecks();
            yield return RunResponseChecks(floor);
            // #239 A: the sweep configures its own controlled setup, so it must not be combined with a
            // scenario that would also drive the same two peers.
            if (Arg("-etgm-pickup-sweep") == "true"
                && (Arg("-etgm-pickup-hotfix") == "true" || Arg("-etgm-recovery-completion") == "true" || NativeCombatMode))
                throw new InvalidOperationException("pickup sweep must run alone (no hotfix/recovery/combat scenario)");
            if (Arg("-etgm-pickup-hotfix") == "true")
            {
                yield return PickupHotfixChecks();
                yield break;
            }
            // #239 A: pickup-sweep-2p lives in tests/RealPlayPickupSweep.cs (floor 1 only: the scenario
            // clears the first combat room and pins its death reward there).
            if (floor == 1 && Arg("-etgm-pickup-sweep") == "true")
            {
                yield return PickupSweepChecks();
                yield break;
            }
            if (NativeCombatMode)
            {
                if (floor == 1) PrepareFullRunPlayer();
                PrepareFullRunMap(floor);
                yield return RunCombatFloor(floor, worldCount);
                if (combatObservationSeconds > 0) yield break;
                if (FullRunMode)
                {
                    fullRunStageStatus[floor] = "PASS";
                    WriteFullRunStages();
                }
                continue;
            }
            if (Arg("-etgm-real-round2") == "true")
            {
                yield return Round2RuntimeChecks(floor);
                if (floor == floorCount)
                {
                    yield return Round2OwnerAdmissionChecks();
                    yield return Round2EnvironmentChecks();
                }
            }
            if (floor == 1 && Arg("-etgm-real-tables") == "true") yield return TablePush();
            if (floor == floorCount && !String.IsNullOrEmpty(RecoveryFaultMode))
                yield return RecoveryFaultChecks(floor);
            if (floor == floorCount && HostContinuationFault)
                yield return HostContinuationFaultChecks(floor);
            if (HostRestartMode && floor == 2)
                yield return HostRestartChecks();
            if (HostRestartMode && floor == 3)
                yield return FinishHostRestartChecks();
            if (floor < floorCount && role == "A") GameManager.Instance.LoadNextLevel();
        }
        yield return UiNetCaptureSettlement();
    }

    private string TopologyHash()
    {
        DungeonData data = GameManager.Instance.Dungeon.data;
        uint hash = 2166136261;
        int cells = 0;
        for (int x = 0; x < data.Width; x++)
            for (int y = 0; y < data.Height; y++)
            {
                CellData cell = data.cellData[x][y];
                if (cell == null) continue;
                cells++;
                unchecked
                {
                    hash = (hash ^ (uint)x) * 16777619;
                    hash = (hash ^ (uint)y) * 16777619;
                    hash = (hash ^ (uint)cell.type) * 16777619;
                    hash = (hash ^ (uint)(data.rooms.IndexOf(cell.parentRoom) + 1)) * 16777619;
                }
            }
        return cells + ":" + hash.ToString("X8");
    }

    public static void SnapshotGeneratedObjects()
    {
        RealPlayProbe p = instance;
        if (p == null || p.mod == null || GameManager.Instance.IsFoyer || !p.Field<bool>("sessionStarted")) return;
        int floor = p.Field<int>(p.role == "A" ? "hostFloorCounter" : "myFloor");
        if (floor > 0)
        {
            p.movingPlacements.Clear();
            foreach (RoomHandler room in GameManager.Instance.Dungeon.data.rooms)
            {
                if (room.hierarchyParent == null) continue;
                foreach (PathMover mover in room.hierarchyParent.GetComponentsInChildren<PathMover>(true))
                {
                    p.CacheMovingPlacement(mover.transform);
                    MineCartController cart = mover.GetComponent<MineCartController>();
                    if (cart != null && cart.carriedCargo != null) p.CacheMovingPlacement(cart.carriedCargo.transform);
                }
            }
            p.WriteStaticObjects(floor, "generated-objects");
        }
    }

    private void CacheMovingPlacement(Transform rootTransform)
    {
        foreach (Component component in rootTransform.GetComponentsInChildren<Component>(true))
            if (component != null) movingPlacements[component] = component.transform.position;
    }

    public static void ObserveCandleBreak(MinorBreakable __instance)
    {
        if (instance == null || __instance == null || !__instance.name.Contains("Candle")) return;
        instance.Log("CANDLE-BREAK generating=" + Dungeon.IsGenerating + " broken=" + __instance.IsBroken
            + " position=" + __instance.transform.position);
    }

    private void WriteStaticObjects(int floor, string stage = "objects")
    {
        List<string> records = new List<string>();
        HashSet<Component> found = new HashSet<Component>();
        foreach (RoomHandler room in GameManager.Instance.Dungeon.data.rooms)
        {
            if (room.hierarchyParent == null) continue;
            foreach (Component component in room.hierarchyParent.GetComponentsInChildren<Component>(true))
            {
                if (!(component is FlippableCover) && !(component is MinorBreakable)
                    && !(component is MajorBreakable) && !(component is DungeonDoorController)) continue;
                if (found.Add(component)) records.Add(StaticObjectRecord(room, component, stage != "generated-objects"));
            }
        }
        foreach (Chest chest in UnityEngine.Object.FindObjectsOfType<Chest>())
        {
            RoomHandler room = chest.GetAbsoluteParentRoom();
            if (room != null && GameManager.Instance.Dungeon.data.rooms.Contains(room))
                records.Add(StaticObjectRecord(room, chest) + "\t" + chest.ChestType + "\t" + chest.IsMimic
                    + "\t" + chest.IsLocked + "\t" + chest.IsRainbowChest);
        }
        foreach (DungeonDoorController door in UnityEngine.Object.FindObjectsOfType<DungeonDoorController>())
        {
            RoomHandler room = door.transform.position.GetAbsoluteRoom();
            if (room != null && GameManager.Instance.Dungeon.data.rooms.Contains(room) && found.Add(door))
                records.Add(StaticObjectRecord(room, door));
        }
        records.Sort(StringComparer.Ordinal);
        string evidenceRole = HostRestartEvidenceRole(floor);
        File.WriteAllLines(Path.Combine(root, evidenceRole + "-" + stage + floor + ".tsv"), records.ToArray());
        List<string> carts = new List<string>();
        foreach (MineCartController cart in UnityEngine.Object.FindObjectsOfType<MineCartController>())
        {
            RoomHandler room = cart.GetAbsoluteParentRoom();
            if (room != null && GameManager.Instance.Dungeon.data.rooms.Contains(room))
                carts.Add(StaticObjectRecord(room, cart) + "\tplaced=" + cart.PlacedPosition);
        }
        foreach (PathMover mover in UnityEngine.Object.FindObjectsOfType<PathMover>())
            if (mover.RoomHandler != null && GameManager.Instance.Dungeon.data.rooms.Contains(mover.RoomHandler))
                carts.Add(StaticObjectRecord(mover.RoomHandler, mover) + "\tstart=" + mover.PathStartNode);
        carts.Sort(StringComparer.Ordinal);
        File.WriteAllLines(Path.Combine(root, evidenceRole + "-" + stage + "-carts" + floor + ".tsv"), carts.ToArray());
        Log("STATIC-OBJECTS stage=" + stage + " floor=" + floor + " count=" + records.Count);
    }

    private static string StaticObjectRecord(RoomHandler room, Component component, bool placementOnly = false)
    {
        Vector3 position = component.transform.position;
        Vector3 initial;
        if (placementOnly && instance.movingPlacements.TryGetValue(component, out initial)) position = initial;
        return room.GetRoomName() + "\t" + component.GetType().Name + "\t" + component.name
            + "\t" + position.x.ToString("F3", CultureInfo.InvariantCulture)
            + "\t" + position.y.ToString("F3", CultureInfo.InvariantCulture);
    }

    private string Vec(Vector2 value) { return value.x.ToString("R", CultureInfo.InvariantCulture) + "," + value.y.ToString("R", CultureInfo.InvariantCulture); }
    private void TableVisual(string stage, FlippableCover table)
    {
        Camera camera = GameManager.Instance.MainCameraController.Camera;
        Log("TABLE-VIS " + stage + " name=" + table.name + " root3=" + table.transform.position
            + " sprite3=" + table.sprite.transform.position + " spriteName=" + table.sprite.GetCurrentSpriteDef().name
            + " color=" + table.sprite.color + " height=" + table.sprite.HeightOffGround
            + " room=" + table.transform.position.GetAbsoluteRoom().GetRoomName()
            + " playerRoom=" + GameManager.Instance.PrimaryPlayer.CurrentRoom.GetRoomName()
            + " camera=" + camera.transform.position + " mask=" + camera.cullingMask);
        foreach (Renderer renderer in table.GetComponentsInChildren<Renderer>(true))
        {
            Bounds bounds = renderer.bounds;
            Log("TABLE-RENDER " + stage + " name=" + renderer.name + " enabled=" + renderer.enabled
                + " active=" + renderer.gameObject.activeInHierarchy + " visible=" + renderer.isVisible
                + " layer=" + renderer.gameObject.layer + " center=" + bounds.center + " size=" + bounds.size
                + " screen=" + camera.WorldToScreenPoint(bounds.center)
                + " shader=" + (renderer.sharedMaterial != null ? renderer.sharedMaterial.shader.name : "none"));
        }
    }
    private void TableSample(string stage, FlippableCover table, int id)
    {
        IDictionary positions = StateField<IDictionary>("environmentState", "tableFlipPositions");
        IDictionary revisions = StateField<IDictionary>("environmentState", "tableRevisions");
        Log("TABLE " + stage + " id=" + id + " root=" + Vec(table.transform.position)
            + " body=" + Vec(table.specRigidbody.transform.position) + " center=" + Vec(table.specRigidbody.UnitCenter)
            + " sprite=" + Vec(table.sprite.WorldCenter) + " pushable=" + table.specRigidbody.CanBePushed
            + " flipped=" + table.IsFlipped + " rec=" + (positions.Contains(id) ? Vec((Vector2)positions[id]) : "missing")
            + " rev=" + (revisions.Contains(id) ? revisions[id].ToString() : "missing"));
    }
    private List<FlippableCover> SceneTables()
    {
        List<FlippableCover> tables = new List<FlippableCover>();
        foreach (RoomHandler room in GameManager.Instance.Dungeon.data.rooms)
            if (room.hierarchyParent != null)
                foreach (FlippableCover table in room.hierarchyParent.GetComponentsInChildren<FlippableCover>(true))
                    if (!tables.Contains(table)) tables.Add(table);
        foreach (FlippableCover table in UnityEngine.Object.FindObjectsOfType<FlippableCover>())
            if (!tables.Contains(table)) tables.Add(table);
        return tables;
    }
    private bool TablePushLane(FlippableCover table, Vector2 axis)
    {
        DungeonData data = GameManager.Instance.Dungeon.data;
        Vector2 origin = table.transform.position;
        for (int step = -3; step <= 4; step++)
        {
            IntVector2 point = (origin + axis * step).ToIntVector2(VectorConversions.Floor);
            if (!data.CheckInBoundsAndValid(point) || data[point].type != CellType.FLOOR) return false;
        }
        return true;
    }
    private IEnumerator ObserveTable(FlippableCover table, Vector2 axis, string stage)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        Vector2 side = new Vector2(-axis.y, axis.x);
        int slot = Array.IndexOf(roles, role);
        Vector2 desired = table.specRigidbody.UnitCenter + side * (slot % 2 == 0 ? 2.5f : -2.5f)
            + axis * (slot / 2);
        IntVector2? cell = table.specRigidbody.UnitCenter.GetAbsoluteRoom()
            .GetNearestAvailableCell(desired, IntVector2.One, CellTypes.FLOOR);
        Check(cell.HasValue, "unobstructed observation cell exists");
        player.WarpToPoint(cell.Value.ToCenterVector2(), false, true);
        yield return new WaitForSeconds(0.75f);
        TableVisual(stage, table);
        Check(table.sprite.renderer.enabled && table.sprite.renderer.isVisible,
            "table renderer visible at " + stage);
        // #241: bounded wait instead of WaitForEndOfFrame (see WaitForPhotoFrame).
        yield return WaitForPhotoFrame("table-" + stage);
        CaptureProbeScreenshot(Path.Combine(output, "table-" + stage + ".png"));
        yield return new WaitForSeconds(0.5f);
    }
    private IEnumerator TablePush()
    {
        FlippableCover table = null;
        Vector2 axis = Vector2.right;
        int id = 0;
        bool preplaced = Arg("-etgm-real-preplaced") == "true";
        string targetFile = Path.Combine(root, "table-id.txt");
        if (role == "A")
        {
            if (!preplaced && UnityEngine.Object.FindObjectsOfType<FlippableCover>().Length == 0)
            {
                FoldingTableItem item = null;
                foreach (PickupObject pickup in PickupObjectDatabase.Instance.Objects)
                    if (pickup is FoldingTableItem) { item = (FoldingTableItem)pickup; break; }
                Check(item != null, "native FoldingTableItem available for collision fixture");
                AccessTools.Method(typeof(FoldingTableItem), "DoEffect").Invoke(item,
                    new object[] { GameManager.Instance.PrimaryPlayer });
                Log("TABLE-SOURCE native FoldingTableItem.DoEffect (no test publish or pose report)");
                yield return new WaitForSeconds(1f);
            }
            foreach (FlippableCover candidate in preplaced ? SceneTables()
                : new List<FlippableCover>(UnityEngine.Object.FindObjectsOfType<FlippableCover>()))
            {
                Log("TABLE-CANDIDATE name=" + candidate.name + " style=" + candidate.flipStyle
                    + " flipped=" + candidate.IsFlipped + " broken=" + candidate.IsBroken);
                if (candidate == null || candidate.IsFlipped || candidate.IsBroken || candidate.specRigidbody == null
                    || candidate.flipStyle == FlippableCover.FlipStyle.NO_FLIPS) continue;
                Vector2 pushAxis = candidate.flipStyle == FlippableCover.FlipStyle.ONLY_FLIPS_UP_DOWN ? Vector2.up : Vector2.right;
                Vector2 center = candidate.specRigidbody.UnitCenter;
                RoomHandler room = center.GetAbsoluteRoom();
                if (room == null || room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS) continue;
                if (preplaced && !TablePushLane(candidate, pushAxis)) continue;
                table = candidate;
                axis = pushAxis;
                id = Convert.ToInt32(Call("TableId", candidate));
                break;
            }
            Check(table != null, "native unbroken flippable table exists");
            if (preplaced) Log("TABLE-SOURCE preplaced room=" + table.transform.position.GetAbsoluteRoom().GetRoomName());
            File.WriteAllText(targetFile, id.ToString(CultureInfo.InvariantCulture) + "\t" + (axis.y > 0 ? "up" : "right"));
        }
        yield return Wait("table identity", delegate { return File.Exists(targetFile); }, 15f);
        string[] targetInfo = File.ReadAllText(targetFile).Split('\t');
        id = int.Parse(targetInfo[0], CultureInfo.InvariantCulture);
        axis = targetInfo[1] == "up" ? Vector2.up : Vector2.right;
        if (role != "A")
        {
            yield return Wait("native table replica", delegate {
                foreach (FlippableCover candidate in SceneTables())
                    if (Convert.ToInt32(Call("TableId", candidate)) == id) { table = candidate; break; }
                return table != null;
            }, 15f);
        }
        Check(table != null && table.specRigidbody != null, "same native table resolves on both ends");
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        tableTesting = true;
        Log("TABLE-ISOLATION repeated native invulnerability during collision fixture only; not combat acceptance");
        player.healthHaver.IsVulnerable = false;
        if (preplaced)
        {
            Vector2 position = (Vector2)table.transform.position - axis * 3f;
            player.WarpToPoint(position, false, true);
            yield return Wait("preplaced table room activated", delegate {
                return table.gameObject.activeInHierarchy && table.sprite != null && table.sprite.renderer.enabled
                    && player.CurrentRoom == table.transform.position.GetAbsoluteRoom();
            }, 15f);
            yield return new WaitForSeconds(1f);
        }
        Vector2 entrance = player.transform.position;
        yield return Barrier("table-found");
        TableVisual("unflipped", table);
        // #241: bounded wait instead of WaitForEndOfFrame (see WaitForPhotoFrame).
        yield return WaitForPhotoFrame("table-unflipped");
        CaptureProbeScreenshot(Path.Combine(output, "table-unflipped.png"));
        yield return new WaitForSeconds(1f);
        if (role == "A")
        {
            float half = Vector2.Dot(table.specRigidbody.UnitDimensions, axis) * 0.5f;
            Vector2 stand = table.specRigidbody.UnitCenter - axis * (half + 0.8f);
            player.WarpToPoint(stand - (player.CenterPosition - (Vector2)player.transform.position), false, true);
            table.Interact(player);
        }
        yield return Wait("native flip replicated", delegate { return table.IsFlipped; }, 15f);
        yield return new WaitForSeconds(1f);
        yield return Barrier("table-flipped");
        yield return ObserveTable(table, axis, "flipped");
        foreach (string leader in roles)
        {
            player.WarpToPoint(entrance, false, true);
            yield return Barrier("away-" + leader);
            TableSample("before-" + leader, table, id);
            string pushedFile = Path.Combine(root, "pushed-" + leader + ".txt");
            if (role == leader)
            {
                float half = Vector2.Dot(table.specRigidbody.UnitDimensions, axis) * 0.5f;
                Vector2 motionAxis = Array.IndexOf(roles, leader) % 2 == 0 ? axis : -axis;
                Vector2 stand = table.specRigidbody.UnitCenter - motionAxis * (half + 0.6f);
                player.WarpToPoint(stand - (player.CenterPosition - (Vector2)player.transform.position), false, true);
                yield return new WaitForSeconds(0.5f);
                Vector2 before = table.specRigidbody.UnitCenter;
                int collisions = 0;
                SpeculativeRigidbody.OnRigidbodyCollisionDelegate collision = delegate(CollisionData data) {
                    if (data.OtherRigidbody == table.specRigidbody) collisions++;
                };
                player.specRigidbody.OnRigidbodyCollision += collision;
                player.usingForcedInput = true;
                player.forcedInput = motionAxis;
                float until = Time.realtimeSinceStartup + 2f;
                float nextLog = 0f;
                while (Time.realtimeSinceStartup < until)
                {
                    if (Time.realtimeSinceStartup >= nextLog)
                    {
                        TableSample("moving-" + leader, table, id);
                        Log("PLAYER center=" + Vec(player.CenterPosition) + " velocity=" + Vec(player.specRigidbody.Velocity) + " collisions=" + collisions);
                        nextLog = Time.realtimeSinceStartup + 0.2f;
                    }
                    yield return null;
                }
                player.usingForcedInput = false;
                player.forcedInput = Vector2.zero;
                player.specRigidbody.OnRigidbodyCollision -= collision;
                TableSample("after-" + leader, table, id);
                Log("PHYSICS leader=" + leader + " collisions=" + collisions + " moved=" + (table.specRigidbody.UnitCenter - before).magnitude);
                Check(collisions > 0, "native player collided with table");
                Check((table.specRigidbody.UnitCenter - before).magnitude > 0.4f, "native collisions physically moved table");
                File.WriteAllText(pushedFile, Vec(table.specRigidbody.UnitCenter));
            }
            yield return Wait("physical push " + leader, delegate { return File.Exists(pushedFile); }, 15f);
            string[] point = File.ReadAllText(pushedFile).Split(',');
            Vector2 target = new Vector2(float.Parse(point[0], CultureInfo.InvariantCulture), float.Parse(point[1], CultureInfo.InvariantCulture));
            float nextObserve = 0f;
            yield return Wait("table convergence " + leader, delegate {
                if (Time.realtimeSinceStartup >= nextObserve)
                {
                    TableSample("observe-" + leader, table, id);
                    nextObserve = Time.realtimeSinceStartup + 0.5f;
                }
                return (table.specRigidbody.UnitCenter - target).magnitude < 0.25f;
            }, 10f);
            yield return Barrier("pushed-" + leader);
            yield return ObserveTable(table, axis, "pushed-" + leader);
        }
        tableTesting = false;
    }

    // ------------------------------------------------------------ #216/#217/#220/#236 teammate capture

    // The read-only hooks that feed the teammate-presentation recorder. Only the floor-progression
    // entry installs them, so every other launch keeps exactly the patch table it had before.
    private void InstallTeammatePresentationObservation(Harmony observation)
    {
        if (!FloorProgressionMode) return;
        // #270 H8: Performance must not install the 15 presentation hooks either; stopping only the
        // recorder would leave every detour running on every teammate VFX/sound event.
        if (!CaptureProfilePlan.AllowsMotion(captureProfile))
        {
            CaptureProfileRefuse("teammate-presentation-hooks");
            return;
        }
        // SpawnManager.SpawnVFX carries two position overloads (Assembly-CSharp.dll, SpawnManager):
        //   SpawnVFX(GameObject prefab, Vector3 position, Quaternion rotation)
        //   SpawnVFX(GameObject prefab, Vector3 position, Quaternion rotation, bool ignoresPools)
        // and the four-argument overload does NOT route through the three-argument one: VFXComplex's
        // default SpawnMethod delegate binds the four-argument shape (decompiled/VFXComplex.cs:194-216,
        // the same note tests/RealPlayPurpleWizardInstance.cs:457-461 records for its own spawn call).
        // Patching only the three-argument overload would therefore never see a pool-created effect.
        TeammateCapturePatch(observation, typeof(SpawnManager), "SpawnVFX",
            new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion) },
            "TeammateCaptureAfterSpawnVfx", false);
        TeammateCapturePatch(observation, typeof(SpawnManager), "SpawnVFX",
            new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion), typeof(bool) },
            "TeammateCaptureAfterSpawnVfx", false);
        TeammateCapturePatch(observation, typeof(VFXPool), "SpawnAtPosition",
            new Type[] { typeof(Vector3), typeof(float), typeof(Transform), typeof(Vector2?),
                typeof(Vector2?), typeof(float?), typeof(bool), typeof(VFXComplex.SpawnMethod),
                typeof(tk2dBaseSprite), typeof(bool) },
            "TeammateCaptureBeforeVfxPool", true);
        // AkSoundEngine.PostEvent is a SWIG surface, not one method: the game calls six name-carrying
        // overloads (/2, /3, /5, /6, /7, /8) and six numeric-id overloads with the same arities
        // (decompiled/AkSoundEngine.cs:930-1044).  Patching only /2 (the overload that was logged in
        // every previous floor-progression run) missed every firing/impact call that passes a
        // callback, external source or playing id.  All twelve existing overloads are attached; the
        // numeric ones are recorded as id:<n> because the engine exposes no reverse name lookup.
        Type[][] namedSoundSignatures = new Type[][]
        {
            new Type[] { typeof(string), typeof(GameObject) },
            new Type[] { typeof(string), typeof(GameObject), typeof(uint) },
            new Type[] { typeof(string), typeof(GameObject), typeof(uint), typeof(AkCallbackManager.EventCallback), typeof(object) },
            new Type[] { typeof(string), typeof(GameObject), typeof(uint), typeof(AkCallbackManager.EventCallback), typeof(object), typeof(uint) },
            new Type[] { typeof(string), typeof(GameObject), typeof(uint), typeof(AkCallbackManager.EventCallback), typeof(object), typeof(uint), typeof(AkExternalSourceInfo) },
            new Type[] { typeof(string), typeof(GameObject), typeof(uint), typeof(AkCallbackManager.EventCallback), typeof(object), typeof(uint), typeof(AkExternalSourceInfo), typeof(uint) }
        };
        Type[][] numericSoundSignatures = new Type[][]
        {
            new Type[] { typeof(uint), typeof(GameObject) },
            new Type[] { typeof(uint), typeof(GameObject), typeof(uint) },
            new Type[] { typeof(uint), typeof(GameObject), typeof(uint), typeof(AkCallbackManager.EventCallback), typeof(object) },
            new Type[] { typeof(uint), typeof(GameObject), typeof(uint), typeof(AkCallbackManager.EventCallback), typeof(object), typeof(uint) },
            new Type[] { typeof(uint), typeof(GameObject), typeof(uint), typeof(AkCallbackManager.EventCallback), typeof(object), typeof(uint), typeof(AkExternalSourceInfo) },
            new Type[] { typeof(uint), typeof(GameObject), typeof(uint), typeof(AkCallbackManager.EventCallback), typeof(object), typeof(uint), typeof(AkExternalSourceInfo), typeof(uint) }
        };
        int named = 0, numeric = 0;
        for (int i = 0; i < namedSoundSignatures.Length; i++)
            if (TeammateCapturePatch(observation, typeof(AkSoundEngine), "PostEvent", namedSoundSignatures[i],
                "TeammateCaptureBeforeSound", true)) named++;
        for (int i = 0; i < numericSoundSignatures.Length; i++)
            if (TeammateCapturePatch(observation, typeof(AkSoundEngine), "PostEvent", numericSoundSignatures[i],
                "TeammateCaptureBeforeSoundId", true)) numeric++;
        Log("TEAMMATE-CAPTURE sound-overloads named=" + named + " numeric=" + numeric
            + " (named arities 2,3,5,6,7,8; numeric arities 2,3,5,6,7,8)");
    }

    // A target that does not resolve is logged and skipped instead of aborting Awake: the recorder then
    // reports that channel as empty instead of the launch dying before its first frame.
    private bool TeammateCapturePatch(Harmony observation, Type type, string name, Type[] signature,
        string handler, bool prefix)
    {
        MethodInfo target = AccessTools.Method(type, name, signature);
        if (target == null)
        {
            Log("TEAMMATE-CAPTURE hook-missing " + type.Name + "." + name + "/" + signature.Length);
            return false;
        }
        HarmonyMethod patch = new HarmonyMethod(AccessTools.Method(typeof(RealPlayProbe), handler));
        if (prefix) observation.Patch(target, prefix: patch);
        else observation.Patch(target, postfix: patch);
        Log("TEAMMATE-CAPTURE hook " + type.Name + "." + name + "/" + signature.Length + " -> " + handler
            + (prefix ? " prefix" : " postfix"));
        teammateCaptureHookCount++;
        return true;
    }

    // Every hook below is wrapped: a failure anywhere in the hook body is counted by NoteHookFailure and
    // never reaches the patched product method, so a broken hook cannot change what the game does and
    // cannot throw into the original. The recorder itself never throws either.
    public static void TeammateCaptureAfterSpawnVfx(GameObject prefab, Vector3 position, GameObject __result)
    {
        RealPlayProbe probe = instance;
        TeammatePresentationCapture capture = probe == null ? null : probe.teammateCapture;
        if (capture == null) return;
        try
        {
            if (prefab == null) return;
            capture.NoteVfx(prefab.name, position.x, position.y, Time.unscaledTime,
                TeammateCaptureOwnerTag(__result == null ? null : __result.transform));
        }
        catch (Exception) { capture.NoteHookFailure(); }
    }

    public static void TeammateCaptureBeforeVfxPool(VFXPool __instance, Vector3 position, Transform parent)
    {
        RealPlayProbe probe = instance;
        TeammatePresentationCapture capture = probe == null ? null : probe.teammateCapture;
        if (capture == null) return;
        try
        {
            if (__instance == null) return;
            // Building a pool label walks VFXPool.effects; the recorder publishes a hint for exactly that
            // (tests/TeammatePresentationCapture.cs:224-226), so a full channel still counts the call
            // without paying for a label it would drop.
            string label = capture.WantsVfxPoolLabel ? TeammateCapturePoolLabel(__instance) : "pool";
            capture.NoteVfxPool(label, position.x, position.y, Time.unscaledTime,
                TeammateCaptureOwnerTag(parent));
        }
        catch (Exception) { capture.NoteHookFailure(); }
    }

    public static void TeammateCaptureBeforeSound(string in_pszEventName, GameObject in_gameObjectID)
    {
        RealPlayProbe probe = instance;
        TeammatePresentationCapture capture = probe == null ? null : probe.teammateCapture;
        if (capture == null) return;
        try
        {
            if (String.IsNullOrEmpty(in_pszEventName)) return;
            Transform emitter = in_gameObjectID == null ? null : in_gameObjectID.transform;
            Vector3 at = emitter == null ? Vector3.zero : emitter.position;
            capture.NoteSound(in_pszEventName, emitter == null ? "" : in_gameObjectID.name,
                at.x, at.y, Time.unscaledTime, TeammateCaptureOwnerTag(emitter));
        }
        catch (Exception) { capture.NoteHookFailure(); }
    }

    // The numeric PostEvent overloads carry no event name: Wwise resolves the uint id internally and
    // the engine exposes no reverse lookup.  They are still recorded (id:<n>) with the same emitter,
    // position and owner tag, so their timing and owner can be paired even though their name cannot.
    public static void TeammateCaptureBeforeSoundId(uint in_eventID, GameObject in_gameObjectID)
    {
        RealPlayProbe probe = instance;
        TeammatePresentationCapture capture = probe == null ? null : probe.teammateCapture;
        if (capture == null) return;
        try
        {
            Transform emitter = in_gameObjectID == null ? null : in_gameObjectID.transform;
            Vector3 at = emitter == null ? Vector3.zero : emitter.position;
            capture.NoteSound("id:" + in_eventID.ToString(CultureInfo.InvariantCulture),
                emitter == null ? "" : in_gameObjectID.name, at.x, at.y, Time.unscaledTime,
                TeammateCaptureOwnerTag(emitter));
        }
        catch (Exception) { capture.NoteHookFailure(); }
    }

    // The recorder's ancestry rule (its Classify vocabulary, tests/TeammatePresentationCapture.cs).
    // The product names its remote objects with EtgmGhost_slot / EtgmRemoteGun_ / EtgmAudio_ prefixes
    // (src/EtgMultiplayerMod.cs:4220,4316, src/EtgMultiplayerWeapons.cs:973,
    // src/EtgMultiplayerAuthoredAudioPlayback.cs:252); the local player root and its gun are the local
    // owners this wiring can name; everything else stays empty so the recorder falls back to its own
    // distance hint (now refreshed every Tick, not once per second). The walk is bounded to 8
    // ancestors and mutates nothing -- a failure escapes to the calling hook, which counts it as
    // NoteHookFailure.
    private static string TeammateCaptureOwnerTag(Transform start)
    {
        Transform player = null;
        Transform gun = null;
        if (GameManager.HasInstance && GameManager.Instance.PrimaryPlayer != null)
        {
            player = GameManager.Instance.PrimaryPlayer.transform;
            if (GameManager.Instance.PrimaryPlayer.CurrentGun != null)
                gun = GameManager.Instance.PrimaryPlayer.CurrentGun.transform;
        }
        Transform cursor = start;
        for (int depth = 0; cursor != null && depth < 8; depth++)
        {
            string name = cursor.name ?? "";
            // Product-owned objects: ghost body (src/EtgMultiplayerMod.cs:4220,4316) and remote gun
            // visual (src/EtgMultiplayerWeapons.cs:973) are remote by construction; EtgmAudio_ is
            // the receiver's relayed-audio emitter (src/EtgMultiplayerAuthoredAudioPlayback.cs:252)
            // and the recorder labels it relayed, not remote.  The old walk knew only the first two.
            if (name.StartsWith("EtgmRemoteGun_", StringComparison.Ordinal)
                || name.StartsWith("EtgmGhost_slot", StringComparison.Ordinal)
                || name.StartsWith("EtgmAudio_", StringComparison.Ordinal)) return name;
            if (gun != null && object.ReferenceEquals(cursor, gun)) return "local:gun";
            // The local player's body/other components: the old walk only recognised the exact gun
            // transform, so local footsteps and local body animation events fell through to the
            // distance hint and could be labelled "remote-near" next to a teammate.
            if (player != null && object.ReferenceEquals(cursor, player)) return "local";
            cursor = cursor.parent;
        }
        // Only now, after all named owners above had their chance, the host's own enemies: this call
        // can only ever replace the empty string, never a name, "local" or "local:gun".
        return TeammateCaptureEnemyOwner(start);
    }

    // The enemy fallback, and the only part of the walk that is cached. The key is the product's own
    // replica id (the int member of enemyStates, the same id "EtgmEnemy_<key>" names on the client),
    // so the one tag format tests/TeammatePresentationCapture.cs:1458-1476 parses is reproduced
    // exactly, including its "prefix with no digits" case being impossible here.
    private static string TeammateCaptureEnemyOwner(Transform start)
    {
        try
        {
            if (start == null) return "";
            // Requested effects are pooled and re-parented, so the answer belongs to a (node, parent)
            // pair, not to the node alone: a stale hit is refused when the immediate parent changed.
            Transform parent = start.parent;
            TeammateOwnerTagEntry cached;
            if (teammateOwnerTags.TryGetValue(start, out cached)
                && object.ReferenceEquals(cached.parent, parent)) return cached.tag;
            string tag = TeammateCaptureEnemyOwnerUncached(start);
            // Bounded, not unbounded: a full cache is dropped rather than grown, so a long run holds
            // at most TeammateOwnerCacheLimit entries and the lookup never accumulates.
            if (teammateOwnerTags.Count >= TeammateOwnerCacheLimit) teammateOwnerTags.Clear();
            TeammateOwnerTagEntry entry = new TeammateOwnerTagEntry();
            entry.parent = parent;
            entry.tag = tag;
            teammateOwnerTags[start] = entry;
            return tag;
        }
        catch (Exception)
        {
            // Same accounting as every other hook failure, and the same empty result the tag had
            // before this fallback existed: the recorder falls back to its distance hint.
            NoteOwnerLookupFailure();
            return "";
        }
    }

    // At most 8 ancestors of the owner, one hash probe per ancestor. No dictionary is rebuilt here:
    // TeammateEnemyIndex only re-indexes when the product's table changed size.
    private static string TeammateCaptureEnemyOwnerUncached(Transform start)
    {
        IDictionary table = TeammateEnemyStates();
        if (table == null) return "";
        Dictionary<GameObject, int> index = TeammateEnemyIndex(table);
        if (index.Count == 0) return "";
        Transform cursor = start;
        for (int depth = 0; cursor != null && depth < 8; depth++)
        {
            GameObject body = cursor.gameObject;
            int key;
            // A child of the actor matches when the walk reaches the actor's own GameObject, which
            // is the reference the table stores (EnemyState.actor.gameObject).
            if (body != null && index.TryGetValue(body, out key))
                return TeammateEnemyNamePrefix + key.ToString(CultureInfo.InvariantCulture);
            cursor = cursor.parent;
        }
        return "";
    }

    // The product's identity table, read the way the recorder reads its fields
    // (tests/TeammatePresentationCapture.cs:1675-1690): one cached FieldInfo, resolved once, and a
    // miss disables the fallback instead of paying a failed reflection per event.
    private static IDictionary TeammateEnemyStates()
    {
        if (!teammateEnemyStatesResolved)
        {
            teammateEnemyStatesResolved = true;
            Type cursor = typeof(EtgMultiplayerPlugin);
            while (cursor != null && teammateEnemyStatesField == null)
            {
                teammateEnemyStatesField = cursor.GetField("enemyStates",
                    Hidden | BindingFlags.DeclaredOnly);
                cursor = cursor.BaseType;
            }
        }
        if (teammateEnemyStatesField == null) return null;
        EtgMultiplayerPlugin plugin = EtgMultiplayerPlugin.Instance;
        if (plugin == null) return null;
        return teammateEnemyStatesField.GetValue(plugin) as IDictionary;
    }

    // Indexed once per table size, never per frame: a spawn or a removal changes Count and pays
    // O(tracked enemies) reads of EnemyState.actor; every other event pays nothing. The tag cache is
    // dropped with the index so a body that stopped being an enemy cannot keep its old key.
    // Boundary: a replacement that leaves the size unchanged (one enemy removed and another spawned
    // in the same step) is picked up at the next size change, not at the replacement itself.
    private static Dictionary<GameObject, int> TeammateEnemyIndex(IDictionary table)
    {
        if (teammateEnemyIndex == null)
            teammateEnemyIndex = new Dictionary<GameObject, int>(SameInstance<GameObject>.Comparer);
        if (teammateEnemyIndexCount == table.Count) return teammateEnemyIndex;
        teammateEnemyIndex.Clear();
        teammateOwnerTags.Clear();
        if (teammateEnemyActorField == null)
        {
            Type keyType = null, stateType = null;
            Type[] arguments = table.GetType().GetGenericArguments();
            if (arguments.Length == 2) { keyType = arguments[0]; stateType = arguments[1]; }
            if (stateType != null && keyType == typeof(int))
                teammateEnemyActorField = stateType.GetField("actor", Hidden);
        }
        if (teammateEnemyActorField != null)
        {
            foreach (DictionaryEntry entry in table)
            {
                AIActor actor = teammateEnemyActorField.GetValue(entry.Value) as AIActor;
                if (actor == null) continue;
                GameObject body = actor.gameObject;
                if (body != null) teammateEnemyIndex[body] = (int)entry.Key;
            }
        }
        teammateEnemyIndexCount = table.Count;
        return teammateEnemyIndex;
    }

    private static void NoteOwnerLookupFailure()
    {
        RealPlayProbe probe = instance;
        TeammatePresentationCapture capture = probe == null ? null : probe.teammateCapture;
        if (capture != null) capture.NoteHookFailure();
    }

    // One cached answer per (owner node, its parent): the parent is what the ancestry walk reads
    // first, so it is the cheapest proof that the cached answer still describes this node.
    private struct TeammateOwnerTagEntry
    {
        public Transform parent;
        public string tag;
    }

    // Unity's own == and Equals call two destroyed objects equal and a destroyed object null, so both
    // caches key on the reference itself: a destroyed body cannot collide with a live one, and the
    // retained keys stay bounded by TeammateOwnerCacheLimit.
    private sealed class SameInstance<T> : IEqualityComparer<T> where T : class
    {
        public static readonly SameInstance<T> Comparer = new SameInstance<T>();
        public bool Equals(T left, T right) { return object.ReferenceEquals(left, right); }
        public int GetHashCode(T value) { return RuntimeHelpers.GetHashCode(value); }
    }

    // A bounded label: the pool's own type plus the prefab names of the first four effects it can spawn.
    private static string TeammateCapturePoolLabel(VFXPool pool)
    {
        string label = pool.type.ToString();
        if (pool.effects == null) return label;
        int names = 0;
        for (int i = 0; i < pool.effects.Length && names < 4; i++)
        {
            VFXComplex complex = pool.effects[i];
            if (complex == null || complex.effects == null) continue;
            for (int e = 0; e < complex.effects.Length && names < 4; e++)
            {
                VFXObject effect = complex.effects[e];
                if (effect == null || effect.effect == null) continue;
                label += "|" + effect.effect.name;
                names++;
            }
        }
        return label;
    }

    // #216/#217/#220/#236: the recorder's receipt, written once at the end of the run. WriteReceipt
    // never throws and stops the capture itself; the one line names path and size so the receipt can be
    // found from realplay.log alone.
    private void WriteTeammateCaptureReceipt()
    {
        if (teammateCapture == null) return;
        TeammateCaptureWriteResult receipt = teammateCapture.WriteReceipt(output);
        teammateCapture.Stop();
        Log("TEAMMATE-CAPTURE " + (receipt.success ? "ok" : "fail")
            + " path=" + (String.IsNullOrEmpty(receipt.path) ? "-" : receipt.path)
            + " bytes=" + receipt.bytes.ToString(CultureInfo.InvariantCulture)
            + " samples=" + receipt.samples.ToString(CultureInfo.InvariantCulture)
            + " vfx=" + receipt.vfxRows.ToString(CultureInfo.InvariantCulture)
            + " sound=" + receipt.soundRows.ToString(CultureInfo.InvariantCulture)
            + (String.IsNullOrEmpty(receipt.error) ? "" : " error=" + receipt.error));
    }

    // ---- #238: frame-spike GC split (observation only) ----------------------------------------
    // The client's GunNut_Chain window shows 430-544ms + 250ms + 250ms frames whose plugin cost is a
    // few ms, so this probe could not say whether a long frame was a managed collection or native
    // materialize/instantiate work: it published GC.CollectionCount(0) only, and the generation that
    // would block for hundreds of ms was invisible.
    //
    // Cost. Three CollectionCount reads plus one GetTotalMemory(false) are the whole per-frame price:
    // none of them allocates and none forces a collection ("false" is the non-collecting overload).
    // A string is built only when a spike is actually logged (interval > 100ms, at most eight per
    // ten-second window), so an ordinary frame pays no formatting and no file write. The per-phase
    // peaks are read from the product's own per-frame table, never recomputed: one prefix on
    // ProfileFrame(Time.realtimeSinceStartup - profileFrameStart) (src/EtgMultiplayerMod.cs:1665)
    // runs after that frame's last ProfileMark (src/EtgMultiplayerMod.cs:1661) and before the table
    // is cleared (src/EtgMultiplayerProfiler.cs:1213). That walk is ten dictionary entries through a
    // struct enumerator - no allocation - and it is the only new per-frame dispatch; nothing is
    // captured for the ~40 other per-frame observers this file installs.
    private const double FrameSpikeMs = 100.0;          // same cutoff the analyzer counts as over100Ms
    private const double FrameSpikeWindowSeconds = 10.0;
    private const int FrameSpikeLogsPerWindow = 8;
    private const int FrameSpikePhaseSlots = 16;
    private const int FrameSpikeFramePhaseSlots = 4;

    private bool frameGcBaseline;
    private int frameGcLast0, frameGcLast1, frameGcLast2;
    private long frameGcLastHeap;
    private double frameSpikeWindowStart = -1.0;
    private int frameSpikeLogCount;
    private double framePluginPeakMs;
    private readonly string[] framePhasePeakName = new string[FrameSpikePhaseSlots];
    private readonly double[] framePhasePeakValueMs = new double[FrameSpikePhaseSlots];
    private int framePhasePeakCount;
    private readonly string[] framePhaseNowName = new string[FrameSpikeFramePhaseSlots];
    private readonly double[] framePhaseNowValueMs = new double[FrameSpikeFramePhaseSlots];
    private int framePhaseNowCount;
    private int framePhaseNowFrame = -1;
    private double framePhaseNowTotalMs;
    private Dictionary<string, double> productPhaseTable;
    private bool framePhaseTableResolved, framePhaseUnavailable;

    private void InstallFrameSpikeProfileHook(Harmony observation)
    {
        // The runtime capability is published once: on a non-generational collector every collection
        // is a full-heap collection, so a constant gc1/gc2 of zero there means "this runtime has no
        // generations", not "no major collection happened".
        Log("FRAME-SPIKE-CAPS maxGeneration=" + GC.MaxGeneration.ToString(CultureInfo.InvariantCulture)
            + " spikeMs=" + FrameSpikeMs.ToString("F0", CultureInfo.InvariantCulture)
            + " logsPerWindow=" + FrameSpikeLogsPerWindow.ToString(CultureInfo.InvariantCulture)
            + " windowSeconds=" + FrameSpikeWindowSeconds.ToString("F0", CultureInfo.InvariantCulture));
        MethodInfo close = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ProfileFrame", new Type[] { typeof(double) });
        if (close == null)
        {
            framePhaseUnavailable = true;
            Log("FRAME-SPIKE phase-source=missing product=EtgMultiplayerPlugin.ProfileFrame phasePeak=unavailable");
            return;
        }
        observation.Patch(close, prefix: new HarmonyMethod(typeof(RealPlayProbe), "FrameSpikeProfilePrefix"));
        Log("FRAME-SPIKE phase-source=EtgMultiplayerPlugin.ProfileFrame(double) phasePeak=enabled");
    }

    // Harmony prefix: it must never throw into the product's frame, so the whole read is guarded and
    // one failure retires the phase peaks instead of repeating the exception every frame.
    private static void FrameSpikeProfilePrefix()
    {
        RealPlayProbe probe = instance;
        if (probe == null) return;
        try { probe.ObserveProductFramePhases(); }
        catch (Exception)
        {
            probe.framePhaseUnavailable = true;
            try { probe.Log("FRAME-SPIKE phase-source=read-failed phasePeak=unavailable"); }
            catch (Exception) { }
        }
    }

    private void ObserveProductFramePhases()
    {
        if (framePhaseUnavailable) return;
        if (!framePhaseTableResolved)
        {
            if (mod == null) return;
            framePhaseTableResolved = true;
            FieldInfo field = AccessTools.Field(typeof(EtgMultiplayerPlugin), "profileFramePhases");
            productPhaseTable = field == null ? null : field.GetValue(mod) as Dictionary<string, double>;
            if (productPhaseTable == null)
            {
                framePhaseUnavailable = true;
                Log("FRAME-SPIKE phase-source=missing product=EtgMultiplayerPlugin.profileFramePhases phasePeak=unavailable");
                return;
            }
        }
        // Rolled before this frame's phases are merged, so a spike line never reports peaks of a
        // window that has already been replaced.
        RollFrameSpikeWindow();
        double total = 0.0;
        framePhaseNowCount = 0;
        foreach (KeyValuePair<string, double> phase in productPhaseTable)
        {
            double ms = phase.Value * 1000.0;
            total += ms;
            if (ms <= 0.0005) continue;
            MergeFramePhasePeak(phase.Key, ms);
            InsertFramePhaseNow(phase.Key, ms);
        }
        framePhaseNowFrame = Time.frameCount;
        framePhaseNowTotalMs = total;
        if (total > framePluginPeakMs) framePluginPeakMs = total;
    }

    private void RollFrameSpikeWindow()
    {
        double now = Time.realtimeSinceStartup;
        if (frameSpikeWindowStart < 0.0) { frameSpikeWindowStart = now; return; }
        if (now - frameSpikeWindowStart < FrameSpikeWindowSeconds) return;
        frameSpikeWindowStart = now;
        frameSpikeLogCount = 0;
        framePluginPeakMs = 0.0;
        for (int i = 0; i < framePhasePeakCount; i++)
        {
            framePhasePeakName[i] = null;
            framePhasePeakValueMs[i] = 0.0;
        }
        framePhasePeakCount = 0;
    }

    // Window maximum per phase, in a fixed table: an unexpected extra phase name is dropped rather
    // than growing the table.
    private void MergeFramePhasePeak(string name, double ms)
    {
        for (int i = 0; i < framePhasePeakCount; i++)
        {
            if (!String.Equals(framePhasePeakName[i], name, StringComparison.Ordinal)) continue;
            if (ms > framePhasePeakValueMs[i]) framePhasePeakValueMs[i] = ms;
            return;
        }
        if (framePhasePeakCount >= FrameSpikePhaseSlots) return;
        framePhasePeakName[framePhasePeakCount] = name;
        framePhasePeakValueMs[framePhasePeakCount] = ms;
        framePhasePeakCount++;
    }

    // The four largest phases of the frame that just closed, kept in descending order by insertion.
    private void InsertFramePhaseNow(string name, double ms)
    {
        int at = framePhaseNowCount;
        if (at >= FrameSpikeFramePhaseSlots)
        {
            int smallest = 0;
            for (int i = 1; i < FrameSpikeFramePhaseSlots; i++)
                if (framePhaseNowValueMs[i] < framePhaseNowValueMs[smallest]) smallest = i;
            if (ms <= framePhaseNowValueMs[smallest]) return;
            at = smallest;
        }
        else framePhaseNowCount++;
        while (at > 0 && framePhaseNowValueMs[at - 1] < ms)
        {
            framePhaseNowValueMs[at] = framePhaseNowValueMs[at - 1];
            framePhaseNowName[at] = framePhaseNowName[at - 1];
            at--;
        }
        framePhaseNowValueMs[at] = ms;
        framePhaseNowName[at] = name;
    }

    // Called from the per-frame writer, so the interval that is published and the counters compared
    // below are the same interval. A counter that went backwards makes the interval unknown instead
    // of publishing a fabricated delta.
    private void ObserveFrameSpike(double frameMs, int gc0, int gc1, int gc2, long heapBytes)
    {
        RollFrameSpikeWindow();
        bool known = frameGcBaseline && gc0 >= frameGcLast0 && gc1 >= frameGcLast1 && gc2 >= frameGcLast2;
        int gc0Delta = known ? gc0 - frameGcLast0 : 0;
        int gc1Delta = known ? gc1 - frameGcLast1 : 0;
        int gc2Delta = known ? gc2 - frameGcLast2 : 0;
        long heapDelta = known ? heapBytes - frameGcLastHeap : 0L;
        frameGcLast0 = gc0;
        frameGcLast1 = gc1;
        frameGcLast2 = gc2;
        frameGcLastHeap = heapBytes;
        frameGcBaseline = true;
        if (frameMs <= FrameSpikeMs || frameSpikeLogCount >= FrameSpikeLogsPerWindow) return;
        frameSpikeLogCount++;
        Log(FrameSpikeLine(frameMs, known, gc0Delta, gc1Delta, gc2Delta, heapDelta, heapBytes));
    }

    private string FrameSpikeLine(double frameMs, bool countersKnown, int gc0Delta, int gc1Delta,
        int gc2Delta, long heapDelta, long heapBytes)
    {
        StringBuilder text = new StringBuilder(220);
        text.Append("FRAME-SPIKE ms=").Append(frameMs.ToString("F1", CultureInfo.InvariantCulture));
        text.Append(" gc0="); AppendFrameCounter(text, countersKnown, gc0Delta);
        text.Append(" gc1="); AppendFrameCounter(text, countersKnown, gc1Delta);
        text.Append(" gc2="); AppendFrameCounter(text, countersKnown, gc2Delta);
        text.Append(" gcAllocDelta=");
        if (countersKnown) text.Append(heapDelta.ToString(CultureInfo.InvariantCulture));
        else text.Append('?');
        text.Append(" heapMB=").Append((heapBytes / 1048576.0).ToString("F1", CultureInfo.InvariantCulture));
        text.Append(" pluginPeak=").Append(framePluginPeakMs.ToString("F1", CultureInfo.InvariantCulture));
        text.Append(" pluginFrame=");
        if (framePhaseNowFrame == Time.frameCount)
            text.Append(framePhaseNowTotalMs.ToString("F2", CultureInfo.InvariantCulture));
        else text.Append('?');
        text.Append(" phasePeak=");
        AppendFramePhaseList(text, framePhasePeakName, framePhasePeakValueMs, framePhasePeakCount);
        text.Append(" phaseFrame=");
        // The gain here is attributed only when the product closed a profiled frame in this interval.
        if (framePhaseNowFrame == Time.frameCount)
            AppendFramePhaseList(text, framePhaseNowName, framePhaseNowValueMs, framePhaseNowCount);
        else text.Append('-');
        return text.ToString();
    }

    private static void AppendFrameCounter(StringBuilder text, bool known, int value)
    {
        if (known) text.Append(value);
        else text.Append('?');
    }

    private static void AppendFramePhaseList(StringBuilder text, string[] names, double[] values, int count)
    {
        bool[] taken = new bool[count];
        bool any = false;
        for (int slot = 0; slot < FrameSpikeFramePhaseSlots; slot++)
        {
            int best = -1;
            for (int i = 0; i < count; i++)
            {
                if (taken[i]) continue;
                if (best < 0 || values[i] > values[best]) best = i;
            }
            if (best < 0) break;
            taken[best] = true;
            if (any) text.Append(',');
            any = true;
            text.Append(names[best]).Append(':')
                .Append(values[best].ToString("F1", CultureInfo.InvariantCulture));
        }
        if (!any) text.Append('-');
    }

    // -----------------------------------------------------------------------------------------
    // #238 chain-gunner minimal receive/create/defer observer (fixture-side, read-only Harmony).
    //
    // Scope (Lead 2026-10-19 narrowed): instance mode only, installed only in ChainGunnerMode, one
    // row per observed call at most, all buffers bounded with counted drops. It provides the two
    // things the ticket's open question needs that neither frame-times.tsv nor FRAME-SPIKE has:
    //   * chaingunner-create-events.tsv: per-id first-event lifecycle rows
    //     stage snapshot_received / replica_created / replica_deferred (client) and
    //     source_created (host), with id/stage/frame/seconds/attack;
    //   * chaingunner-create-frames.tsv: per-frame aggregation
    //     frame/deltaMs/received/created/deferred/createReturnedFalse/pending/liveRemote/liveHost/
    //     createCallCount/createElapsedMsSum/createElapsedMsMax.
    // received counts the ids carried by each received snapshot packet (HandleProjectileSnapshot);
    // created/deferred count CreateRemoteProjectile's own returned bool and the governor's
    // NoteCreateDeferred for the projectile class; createCallCount counts CreateRemoteProjectile
    // entries; createElapsedMsSum/Max are the CreateRemoteProjectile call envelope (native
    // materialize: Instantiate/resources/audio), an envelope that may contain nested calls and other
    // patches' postfix work and is never a labelled-method exclusive cost.
    //
    // Every point is resolved through AccessTools/the product assembly. A missing *required* point
    // (snapshot/create/host-register) is published as installed=false with a reason, never silently
    // skipped; the two optional points (governor create-class gate and NoteCreateDeferred) only
    // disable the defer counters and are published through createObserverDeferCountAvailable, so an
    // unavailable defer counter can never turn a run into a pass or a failure. The observer changes
    // no argument and no return value. Declared overhead, honestly: one object[] Harmony binds per
    // CreateRemoteProjectile call (its __args array), two Stopwatch reads on the same call, one int
    // increment per observed call and one bounded array write per frame. pending/liveRemote/liveHost
    // are sampled in the probe's LateUpdate, i.e. after that frame's Update: a create attempt inside
    // a frame is visible to the per-id events and the per-frame counters, but not to the sampled
    // collection sizes. Frame column deferred counts FrameWorkGovernor.NoteCreateDeferred(projectile)
    // budget denials only; event stage replica_deferred counts every CreateRemoteProjectile false
    // return (template/registry/half-created). Closure: created + createReturnedFalse == createCallCount
    // and deferred <= createReturnedFalse, hence created + deferred <= createCallCount; the three terms
    // must not be summed because one budget-denied call increments both deferred and createReturnedFalse.
    private static readonly string[] ChainGunnerObserverStageNames = {
        "snapshot_received", "replica_created", "replica_deferred", "source_created"
    };
    private struct ChainGunnerObserverFrame
    {
        public int frame;
        public float seconds;
        public double deltaMs;
        public int received, created, deferred, createCallCount, createReturnedFalse;
        public int pending, liveRemote, liveHost;
        public double createElapsedMsSum, createElapsedMsMax;
    }
    private struct ChainGunnerObserverEvent
    {
        public uint id;
        public int stage, frame, attack;
        public float seconds;
    }
    private const int ChainGunnerObserverFrameLimit = 60000;
    private const int ChainGunnerObserverEventLimit = 32768;
    private const int ChainGunnerObserverIdentityLimit = 8192;
    private const int ChainGunnerObserverStageSnapshotReceived = 0;
    private const int ChainGunnerObserverStageReplicaCreated = 1;
    private const int ChainGunnerObserverStageReplicaDeferred = 2;
    private const int ChainGunnerObserverStageSourceCreated = 3;
    private ChainGunnerObserverFrame[] chainGunnerObserverRows;
    private ChainGunnerObserverEvent[] chainGunnerObserverEvents;
    private Dictionary<uint, int> chainGunnerObserverEventMask;
    private int chainGunnerObserverRowCount, chainGunnerObserverRowDrops;
    private int chainGunnerObserverEventCount, chainGunnerObserverEventDrops;
    private int chainGunnerObserverCallbackErrors;
    private ChainGunnerObserverFrame chainGunnerObserverCurrent;
    private bool chainGunnerObserverHasCurrent;
    private bool chainGunnerObserverEnabled;
    private string chainGunnerObserverFailure;
    private string chainGunnerObserverOptionalFailure;
    private bool chainGunnerObserverPointSnapshot, chainGunnerObserverPointCreate, chainGunnerObserverPointHostRegister;
    private bool chainGunnerObserverPointGovernorDeferred;
    private long chainGunnerObserverCreatePrefixTick;
    private bool chainGunnerObserverCreateScopeActive;
    private bool chainGunnerObserverWritten;
    private object chainGunnerObserverProjectiles;
    private FieldInfo chainGunnerObserverProjectileIdField;
    private FieldInfo chainGunnerObserverPendingField, chainGunnerObserverRemoteIdsField, chainGunnerObserverHostIdsField;
    private int chainGunnerObserverProjectileCreateClass = 1;
    private int chainGunnerObserverAttack = -1;
    private long chainGunnerObserverPreviousTick;
    private float chainGunnerObserverStarted;

    private void InstallChainGunnerObserver(Harmony observation)
    {
        if (!ChainGunnerMode && !ChainGunnerLiveMode) return;
        chainGunnerObserverEnabled = true;
        chainGunnerObserverRows = new ChainGunnerObserverFrame[ChainGunnerObserverFrameLimit];
        chainGunnerObserverEvents = new ChainGunnerObserverEvent[ChainGunnerObserverEventLimit];
        chainGunnerObserverEventMask = new Dictionary<uint, int>(ChainGunnerObserverIdentityLimit);
        chainGunnerObserverStarted = UnityEngine.Time.realtimeSinceStartup;
        chainGunnerObserverPreviousTick = System.Diagnostics.Stopwatch.GetTimestamp();
        StringBuilder requiredFailures = new StringBuilder();
        StringBuilder optionalFailures = new StringBuilder();
        try
        {
            Type product = typeof(EtgMultiplayerPlugin);
            // This runs in Awake, before Start assigns mod. Keep the owner with its cached fields.
            chainGunnerObserverProjectiles = StateOwner(EtgMultiplayerPlugin.Instance, "projectilesState");
            Type projectiles = chainGunnerObserverProjectiles.GetType();
            chainGunnerObserverPendingField = AccessTools.Field(projectiles, "pendingProjectiles");
            chainGunnerObserverRemoteIdsField = AccessTools.Field(projectiles, "remoteProjectileIds");
            chainGunnerObserverHostIdsField = AccessTools.Field(projectiles, "hostProjectileIds");
            if (chainGunnerObserverPendingField == null) requiredFailures.Append(" pendingProjectiles=missing");
            MethodInfo snapshot = AccessTools.Method(product, "HandleProjectileSnapshot");
            if (snapshot == null) requiredFailures.Append(" HandleProjectileSnapshot=missing");
            else
            {
                observation.Patch(snapshot, prefix: new HarmonyMethod(typeof(RealPlayProbe), "ChainGunnerObserverSnapshotPrefix"));
                chainGunnerObserverPointSnapshot = true;
            }
            MethodInfo create = AccessTools.Method(product, "CreateRemoteProjectile");
            if (create == null) requiredFailures.Append(" CreateRemoteProjectile=missing");
            else
            {
                Type stateType = create.GetParameters()[0].ParameterType;
                chainGunnerObserverProjectileIdField = AccessTools.Field(stateType, "id");
                if (chainGunnerObserverProjectileIdField == null) requiredFailures.Append(" NetworkProjectile.id=missing");
                observation.Patch(create,
                    prefix: new HarmonyMethod(typeof(RealPlayProbe), "ChainGunnerObserverCreatePrefix"),
                    postfix: new HarmonyMethod(typeof(RealPlayProbe), "ChainGunnerObserverCreatePostfix"));
                chainGunnerObserverPointCreate = true;
            }
            MethodInfo hostRegister = AccessTools.Method(product, "RegisterHostProjectile");
            if (hostRegister == null) requiredFailures.Append(" RegisterHostProjectile=missing");
            else
            {
                observation.Patch(hostRegister, postfix: new HarmonyMethod(typeof(RealPlayProbe), "ChainGunnerObserverHostRegisterPostfix"));
                chainGunnerObserverPointHostRegister = true;
            }
            Type governor = typeof(EtgMultiplayerPlugin).Assembly.GetType("EtgMultiplayer.FrameWorkGovernor", false);
            if (governor == null) governor = AccessTools.TypeByName("FrameWorkGovernor");
            if (governor == null) optionalFailures.Append(" FrameWorkGovernor=missing");
            else
            {
                FieldInfo projectileClass = AccessTools.Field(governor, "CreateClassProjectile");
                if (projectileClass != null) chainGunnerObserverProjectileCreateClass = Convert.ToInt32(projectileClass.GetValue(null), CultureInfo.InvariantCulture);
                MethodInfo deferred = null;
                foreach (MethodInfo candidate in AccessTools.GetDeclaredMethods(governor))
                {
                    if (candidate.Name != "NoteCreateDeferred" || candidate.GetParameters().Length != 1) continue;
                    if (deferred != null) { optionalFailures.Append(" NoteCreateDeferred(ambiguous)"); break; }
                    deferred = candidate;
                }
                if (deferred == null) optionalFailures.Append(" NoteCreateDeferred=missing(defer count unavailable)");
                else
                {
                    observation.Patch(deferred, prefix: new HarmonyMethod(typeof(RealPlayProbe), "ChainGunnerObserverGovernorDeferred"));
                    chainGunnerObserverPointGovernorDeferred = true;
                }
            }
        }
        catch (Exception error)
        {
            if (requiredFailures.Length > 0) requiredFailures.Append(';');
            requiredFailures.Append(' ').Append(error.GetType().Name).Append(':').Append(error.Message);
        }
        if (requiredFailures.Length > 0) chainGunnerObserverFailure = requiredFailures.ToString().Trim();
        if (optionalFailures.Length > 0) chainGunnerObserverOptionalFailure = optionalFailures.ToString().Trim();
        Log("CHAIN-GUNNER-OBSERVER install " + ChainGunnerObserverStatus());
    }

    private void ChainGunnerObserverEnsureFrame()
    {
        if (chainGunnerObserverRows == null) return;
        int frame = UnityEngine.Time.frameCount;
        if (chainGunnerObserverHasCurrent && chainGunnerObserverCurrent.frame == frame) return;
        ChainGunnerObserverFlushFrame();
        chainGunnerObserverCurrent = new ChainGunnerObserverFrame();
        chainGunnerObserverCurrent.frame = frame;
        chainGunnerObserverCurrent.seconds = UnityEngine.Time.realtimeSinceStartup;
        chainGunnerObserverHasCurrent = true;
    }

    private void ChainGunnerObserverFlushFrame()
    {
        if (!chainGunnerObserverHasCurrent) return;
        if (chainGunnerObserverRowCount < chainGunnerObserverRows.Length)
            chainGunnerObserverRows[chainGunnerObserverRowCount++] = chainGunnerObserverCurrent;
        else chainGunnerObserverRowDrops++;
        chainGunnerObserverHasCurrent = false;
    }

    private void ChainGunnerObserverSampleFrame()
    {
        if (!chainGunnerObserverEnabled) return;
        try
        {
            long tick = System.Diagnostics.Stopwatch.GetTimestamp();
            double deltaMs = (tick - chainGunnerObserverPreviousTick) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            chainGunnerObserverPreviousTick = tick;
            ChainGunnerObserverEnsureFrame();
            chainGunnerObserverCurrent.deltaMs = deltaMs;
            chainGunnerObserverCurrent.pending = ChainGunnerObserverCollectionCount(chainGunnerObserverPendingField);
            chainGunnerObserverCurrent.liveRemote = ChainGunnerObserverCollectionCount(chainGunnerObserverRemoteIdsField);
            chainGunnerObserverCurrent.liveHost = ChainGunnerObserverCollectionCount(chainGunnerObserverHostIdsField);
        }
        catch (Exception) { chainGunnerObserverCallbackErrors++; }
    }

    private int ChainGunnerObserverCollectionCount(FieldInfo field)
    {
        if (field == null || mod == null) return -1;
        object value = field.GetValue(chainGunnerObserverProjectiles);
        ICollection collection = value as ICollection;
        if (collection != null) return collection.Count;
        return -1;
    }

    private void ChainGunnerObserverRecordEvent(uint id, int stage)
    {
        if (id == 0u || chainGunnerObserverEventMask == null) return;
        int mask;
        if (!chainGunnerObserverEventMask.TryGetValue(id, out mask) && chainGunnerObserverEventMask.Count >= ChainGunnerObserverIdentityLimit)
        {
            chainGunnerObserverEventDrops++;
            return;
        }
        if ((mask & (1 << stage)) != 0) return;
        chainGunnerObserverEventMask[id] = mask | (1 << stage);
        if (chainGunnerObserverEventCount >= chainGunnerObserverEvents.Length) { chainGunnerObserverEventDrops++; return; }
        chainGunnerObserverEvents[chainGunnerObserverEventCount++] = new ChainGunnerObserverEvent {
            id = id, stage = stage, frame = UnityEngine.Time.frameCount,
            seconds = UnityEngine.Time.realtimeSinceStartup, attack = chainGunnerObserverAttack };
    }

    // Every callback below is reader-only and wrapped: an observer failure is counted, never thrown
    // into the product call it observes.
    public static void ChainGunnerObserverSnapshotPrefix(byte[] __0)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.chainGunnerObserverEnabled) return;
        try
        {
            if (__0 == null || __0.Length < 12 || __0[4] != 0x30) return;
            int count = __0[6];
            if (__0.Length < 12 + count * 48) { probe.chainGunnerObserverEventDrops++; return; }
            probe.ChainGunnerObserverEnsureFrame();
            for (int i = 0; i < count; i++)
            {
                uint id = BitConverter.ToUInt32(__0, 12 + i * 48);
                if (id == 0u) continue;
                probe.chainGunnerObserverCurrent.received++;
                probe.ChainGunnerObserverRecordEvent(id, ChainGunnerObserverStageSnapshotReceived);
            }
        }
        catch (Exception) { probe.chainGunnerObserverCallbackErrors++; }
    }

    public static void ChainGunnerObserverCreatePrefix()
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.chainGunnerObserverEnabled) return;
        try
        {
            probe.chainGunnerObserverCreatePrefixTick = System.Diagnostics.Stopwatch.GetTimestamp();
            probe.chainGunnerObserverCreateScopeActive = true;
            probe.ChainGunnerObserverEnsureFrame();
            probe.chainGunnerObserverCurrent.createCallCount++;
        }
        catch (Exception) { probe.chainGunnerObserverCallbackErrors++; }
    }

    public static void ChainGunnerObserverCreatePostfix(object[] __args, bool __result)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.chainGunnerObserverEnabled || !probe.chainGunnerObserverCreateScopeActive) return;
        try
        {
            probe.chainGunnerObserverCreateScopeActive = false;
            long tick = System.Diagnostics.Stopwatch.GetTimestamp();
            double ms = (tick - probe.chainGunnerObserverCreatePrefixTick) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            probe.ChainGunnerObserverEnsureFrame();
            if (__result) probe.chainGunnerObserverCurrent.created++;
            else probe.chainGunnerObserverCurrent.createReturnedFalse++;
            probe.chainGunnerObserverCurrent.createElapsedMsSum += ms;
            if (ms > probe.chainGunnerObserverCurrent.createElapsedMsMax) probe.chainGunnerObserverCurrent.createElapsedMsMax = ms;
            uint id = 0u;
            if (probe.chainGunnerObserverProjectileIdField != null && __args != null && __args.Length > 0 && __args[0] != null)
            {
                try
                {
                    object value = probe.chainGunnerObserverProjectileIdField.GetValue(__args[0]);
                    if (value is uint) id = (uint)value;
                }
                catch (Exception) { probe.chainGunnerObserverCallbackErrors++; }
            }
            probe.ChainGunnerObserverRecordEvent(id, __result ? ChainGunnerObserverStageReplicaCreated : ChainGunnerObserverStageReplicaDeferred);
        }
        catch (Exception) { probe.chainGunnerObserverCallbackErrors++; }
    }

    public static void ChainGunnerObserverHostRegisterPostfix(Projectile projectile)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.chainGunnerObserverEnabled) return;
        try
        {
            if (projectile == null || probe.chainGunnerObserverHostIdsField == null || probe.mod == null) return;
            object value = probe.chainGunnerObserverHostIdsField.GetValue(probe.chainGunnerObserverProjectiles);
            IDictionary ids = value as IDictionary;
            if (ids == null || !ids.Contains(projectile)) return;
            uint id = Convert.ToUInt32(ids[projectile], CultureInfo.InvariantCulture);
            probe.ChainGunnerObserverRecordEvent(id, ChainGunnerObserverStageSourceCreated);
        }
        catch (Exception) { probe.chainGunnerObserverCallbackErrors++; }
    }

    public static void ChainGunnerObserverGovernorDeferred(int createClass)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.chainGunnerObserverEnabled) return;
        try
        {
            if (createClass != probe.chainGunnerObserverProjectileCreateClass) return;
            probe.ChainGunnerObserverEnsureFrame();
            probe.chainGunnerObserverCurrent.deferred++;
        }
        catch (Exception) { probe.chainGunnerObserverCallbackErrors++; }
    }

    private bool ChainGunnerObserverCoreInstalled
    {
        get
        {
            return chainGunnerObserverEnabled && chainGunnerObserverPointSnapshot
                && chainGunnerObserverPointCreate && chainGunnerObserverPointHostRegister;
        }
    }
    private bool ChainGunnerObserverInstalled { get { return ChainGunnerObserverCoreInstalled && chainGunnerObserverFailure == null; } }
    private bool ChainGunnerObserverSnapshotInstalled { get { return chainGunnerObserverPointSnapshot; } }
    private bool ChainGunnerObserverCreateInstalled { get { return chainGunnerObserverPointCreate; } }
    private bool ChainGunnerObserverHostRegisterInstalled { get { return chainGunnerObserverPointHostRegister; } }
    private bool ChainGunnerObserverGovernorDeferredInstalled { get { return chainGunnerObserverPointGovernorDeferred; } }
    private bool ChainGunnerObserverDeferCountAvailable { get { return chainGunnerObserverPointGovernorDeferred; } }
    private string ChainGunnerObserverInstallFailure { get { return chainGunnerObserverFailure; } }
    private int ChainGunnerObserverFrameRowDrops { get { return chainGunnerObserverRowDrops; } }
    private int ChainGunnerObserverEventDrops { get { return chainGunnerObserverEventDrops; } }

    private string ChainGunnerObserverStatus()
    {
        return "installed=" + (ChainGunnerObserverInstalled ? "1" : "0")
            + " points snapshot=" + (chainGunnerObserverPointSnapshot ? "1" : "0")
            + " create=" + (chainGunnerObserverPointCreate ? "1" : "0")
            + " hostRegister=" + (chainGunnerObserverPointHostRegister ? "1" : "0")
            + " governorDeferred=" + (chainGunnerObserverPointGovernorDeferred ? "1" : "0")
            + " deferCountAvailable=" + (ChainGunnerObserverDeferCountAvailable ? "1" : "0")
            + " failure=" + (chainGunnerObserverFailure == null ? "-" : chainGunnerObserverFailure)
            + " optionalFailure=" + (chainGunnerObserverOptionalFailure == null ? "-" : chainGunnerObserverOptionalFailure)
            + " frames=" + chainGunnerObserverRowCount.ToString(CultureInfo.InvariantCulture)
            + " frameDrops=" + chainGunnerObserverRowDrops.ToString(CultureInfo.InvariantCulture)
            + " events=" + chainGunnerObserverEventCount.ToString(CultureInfo.InvariantCulture)
            + " eventDrops=" + chainGunnerObserverEventDrops.ToString(CultureInfo.InvariantCulture)
            + " callbackErrors=" + chainGunnerObserverCallbackErrors.ToString(CultureInfo.InvariantCulture)
            + " overhead=\"read-only Harmony prefix/postfix; one object[] __args array + Stopwatch.GetTimestamp 2 per"
            + " CreateRemoteProjectile call, one int increment per observed call, one bounded row flush per frame;"
            + " pending/live sampled at LateUpdate after that frame's Update; fixture overhead, not product time\"";
    }

    // Called once per measured window by the driver before phase 2 opens.
    private void ChainGunnerObserverReset()
    {
        chainGunnerObserverRowCount = 0;
        chainGunnerObserverRowDrops = 0;
        chainGunnerObserverEventCount = 0;
        chainGunnerObserverEventDrops = 0;
        chainGunnerObserverCallbackErrors = 0;
        chainGunnerObserverHasCurrent = false;
        chainGunnerObserverCreateScopeActive = false;
        chainGunnerObserverAttack = -1;
        if (chainGunnerObserverEventMask != null) chainGunnerObserverEventMask.Clear();
        chainGunnerObserverPreviousTick = System.Diagnostics.Stopwatch.GetTimestamp();
        chainGunnerObserverStarted = UnityEngine.Time.realtimeSinceStartup;
        Log("CHAIN-GUNNER-OBSERVER reset " + ChainGunnerObserverStatus());
    }

    // Called by the driver at each real attack start (k>=1) and -1 after it ends. Per-id rows carry
    // this value as their attack column; -1 means the observer could not attribute that event.
    private void ChainGunnerObserverSetAttack(int ordinal)
    {
        chainGunnerObserverAttack = ordinal < 1 ? -1 : ordinal;
    }

    private string ChainGunnerObserverFrameRows()
    {
        try { ChainGunnerObserverEnsureFrame(); }
        catch (Exception) { chainGunnerObserverCallbackErrors++; }
        try { ChainGunnerObserverFlushFrame(); }
        catch (Exception) { chainGunnerObserverCallbackErrors++; }
        StringBuilder text = new StringBuilder(chainGunnerObserverRowCount * 110 + 200);
        text.Append("frame\tdeltaMs\treceived\tcreated\tdeferred\tcreateReturnedFalse\tpending\tliveRemote\tliveHost"
            + "\tcreateCallCount\tcreateElapsedMsSum\tcreateElapsedMsMax\n");
        for (int i = 0; i < chainGunnerObserverRowCount; i++)
        {
            ChainGunnerObserverFrame row = chainGunnerObserverRows[i];
            text.Append(row.frame.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(row.deltaMs.ToString("F4", CultureInfo.InvariantCulture)).Append('\t')
                .Append(row.received.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(row.created.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(row.deferred.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(row.createReturnedFalse.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(row.pending.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(row.liveRemote.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(row.liveHost.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(row.createCallCount.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(row.createElapsedMsSum.ToString("F5", CultureInfo.InvariantCulture)).Append('\t')
                .Append(row.createElapsedMsMax.ToString("F5", CultureInfo.InvariantCulture)).Append('\n');
        }
        return text.ToString();
    }

    private string ChainGunnerObserverEventRows()
    {
        StringBuilder text = new StringBuilder(chainGunnerObserverEventCount * 64 + 120);
        text.Append("id\tstage\tframe\tseconds\tattack\n");
        for (int i = 0; i < chainGunnerObserverEventCount; i++)
        {
            ChainGunnerObserverEvent row = chainGunnerObserverEvents[i];
            text.Append(row.id.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(ChainGunnerObserverStageNames[row.stage]).Append('\t')
                .Append(row.frame.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(row.seconds.ToString("F4", CultureInfo.InvariantCulture)).Append('\t')
                .Append(row.attack.ToString(CultureInfo.InvariantCulture)).Append('\n');
        }
        return text.ToString();
    }

    // Called by the chain-gunner driver at evidence time with its own peer output directory, and again
    // (idempotently) from the shared Finish when the driver did not write. Writes the two bounded
    // tables and returns the per-frame row count; -1 means the observer was never installed for this
    // launch, so a missing table is visible instead of looking empty.
    private int ChainGunnerObserverWrite(string directory)
    {
        if (!chainGunnerObserverEnabled || chainGunnerObserverRows == null) return -1;
        // A failed required install publishes installed=false and writes nothing: the evidence gate in
        // the wrapper and in the analyzer must see "not installed", never an empty-but-available table.
        if (!ChainGunnerObserverInstalled) return -1;
        File.WriteAllText(Path.Combine(directory, "chaingunner-create-frames.tsv"), ChainGunnerObserverFrameRows());
        File.WriteAllText(Path.Combine(directory, "chaingunner-create-events.tsv"), ChainGunnerObserverEventRows());
        chainGunnerObserverWritten = true;
        Log("CHAIN-GUNNER-OBSERVER write " + ChainGunnerObserverStatus());
        return chainGunnerObserverRowCount;
    }

    // P round: the live two-actor driver attributes the created replicas to the authority manifest
    // world ids, so it needs the ids the observer actually saw created (bounded, one CSV string).
    private string ChainGunnerObserverCreatedIds()
    {
        if (!chainGunnerObserverEnabled || chainGunnerObserverEvents == null) return null;
        StringBuilder text = new StringBuilder(chainGunnerObserverEventCount * 12 + 16);
        for (int i = 0; i < chainGunnerObserverEventCount; i++)
        {
            if (chainGunnerObserverEvents[i].stage != ChainGunnerObserverStageReplicaCreated) continue;
            if (text.Length > 0) text.Append(',');
            text.Append(chainGunnerObserverEvents[i].id.ToString(CultureInfo.InvariantCulture));
        }
        return text.ToString();
    }

    private void ChainGunnerObserverFinishWrite()
    {
        if (!chainGunnerObserverEnabled || chainGunnerObserverRows == null) return;
        if (chainGunnerObserverWritten) return;
        try
        {
            int rows = ChainGunnerObserverWrite(output);
            Log("CHAIN-GUNNER-OBSERVER shutdown-write rows=" + rows.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception error)
        {
            chainGunnerObserverCallbackErrors++;
            Log("CHAIN-GUNNER-OBSERVER shutdown-write FAILED " + error.GetType().Name + ": " + error.Message);
        }
    }

    // --------------------------------------------------------------------------------------
    // #270 capture-profile helpers. Full keeps the legacy behaviour byte-for-byte; Performance
    // refuses heavy collectors at install time and proves it via the start/close receipts.
    // --------------------------------------------------------------------------------------
    private static readonly string[] CaptureProfileCollectors = {
        "projectile-motion-trace", "hybrid-source-clock", "birth-group-trace", "stall-probe",
        "gun-visibility-probe", "player-shot-model-trace", "projectile-packet-observation",
        "teammate-presentation-hooks", "teammate-presentation-recorder", "enemy-laser-presentation-scan" };
    private static readonly string[] CaptureProfileMotionHandlers = {
        "ProjectileMotionBefore", "ProjectileMotionAfter", "ProjectileMotionLocal",
        "ProjectileMotionWorldPacket", "ProjectileMotionPlayerPacket" };
    private static readonly string[] CaptureProfileMotionTargets = {
        "TickProjectileSync", "HandleProjectileSnapshot", "TickTeammateShots", "HandlePlayerShots",
        "ReadLocalPlayerShot", "EndPlayerShotProduction", "BroadcastWorldPacket", "BuildPlayerShotPacket" };
    private static readonly string[] CaptureProfileHybridHandlers = {
        "HybridStageBefore", "HybridStageAfter", "HybridPlayerPacket" };
    private static readonly string[] CaptureProfileHybridTargets = {
        "TickProjectileSync", "HandleProjectileSnapshot", "TickTeammateShots", "HandlePlayerShots",
        "BuildPlayerShotPacket" };
    private static readonly string[] CaptureProfileBirthHandlers = {
        "BirthGroupDrain", "BirthGroupSealPostfix", "BirthGroupFaultBefore", "BirthGroupFaultSeal", "BirthGroupFaultDrain" };
    private static readonly string[] CaptureProfileBirthTargets = {
        "TickProjectileSync", "HandleBirthGroupSeal", "HandleProjectileSnapshot" };
    private static readonly string[] CaptureProfilePacketHandlers = {
        "PacketOuterBefore", "PacketOuterFinally", "PacketReflectionBefore", "PacketReflectionFinally",
        "PacketDecodeBefore", "PacketDecodeAfter", "PacketDecodeFinally" };

    private void CaptureProfileRefuse(string collector)
    {
        Log("CAPTURE-PROFILE skip " + collector + " reason="
            + CaptureProfilePlan.RefusalReason(captureProfile, CaptureProfileRequested(collector)));
    }
    private bool CaptureProfileRequested(string collector)
    {
        if (collector == "projectile-motion-trace") return Arg("-etgm-projectile-motion") == "true";
        if (collector == "hybrid-source-clock") return Environment.GetEnvironmentVariable("ETGM_SOURCE_CLOCK_TRACE") == "1";
        if (collector == "birth-group-trace") return Environment.GetEnvironmentVariable("ETGM_BIRTH_GROUP_TRACE") == "1";
        if (collector == "stall-probe") return Environment.GetEnvironmentVariable("ETGM_STALL_PROBE") == "1";
        if (collector == "gun-visibility-probe") return Environment.GetEnvironmentVariable("ETGM_GUN_VIS_PROBE") == "1";
        if (collector == "player-shot-model-trace") return Environment.GetEnvironmentVariable("ETGM_PLAYER_SHOT_MODEL_TRACE") == "1";
        if (collector == "projectile-packet-observation") return ProjectileCaseMode && Arg("-etgm-projectile-allocation") == "true";
        if (collector == "teammate-presentation-hooks") return FloorProgressionMode;
        if (collector == "teammate-presentation-recorder") return FloorProgressionMode && !TeammateCaptureOff();
        if (collector == "enemy-laser-presentation-scan") return true;
        return false;
    }
    private bool TeammateCaptureOff()
    {
        return string.Compare(Arg("-etgm-teammate-capture"), "off", StringComparison.OrdinalIgnoreCase) == 0;
    }
    private bool CaptureProfileInstalled(string collector)
    {
        if (collector == "projectile-motion-trace") return projectileMotionRows != null;
        if (collector == "hybrid-source-clock") return hybridInstalled;
        if (collector == "birth-group-trace") return birthGroupInstalled;
        if (collector == "stall-probe") return stallProbeInstalled;
        if (collector == "gun-visibility-probe") return gunVisInstalled;
        if (collector == "player-shot-model-trace") return shotModelInstalled;
        if (collector == "projectile-packet-observation") return packetObservationEnabled;
        if (collector == "teammate-presentation-hooks") return teammateCaptureHookCount > 0;
        if (collector == "teammate-presentation-recorder") return teammateCapture != null && teammateCapture.Started;
        if (collector == "enemy-laser-presentation-scan") return CaptureProfilePlan.AllowsMotion(captureProfile);
        return false;
    }
    private long CaptureProfileExecuted(string collector)
    {
        if (collector == "projectile-motion-trace") return projectileMotionCount;
        if (collector == "hybrid-source-clock") return hybridRowsWritten;
        if (collector == "birth-group-trace") return birthGroupRows;
        if (collector == "stall-probe") return stallProbeRows;
        if (collector == "gun-visibility-probe") return gunVisRows;
        if (collector == "player-shot-model-trace") return shotModelCount;
        if (collector == "projectile-packet-observation") return (long)packetOuterKept + packetReflectionKept + packetDecodeKept;
        if (collector == "teammate-presentation-hooks") return teammateCaptureHookCount;
        if (collector == "teammate-presentation-recorder")
            return teammateCapture == null ? 0L
                : (long)teammateCapture.SampleCount + teammateCapture.VfxTotal + teammateCapture.SoundTotal;
        if (collector == "enemy-laser-presentation-scan") return capturedEnemyLasers.Count;
        return 0;
    }
    private string CaptureProfileSource(string collector)
    {
        if (collector == "projectile-motion-trace") return "argv:-etgm-projectile-motion";
        if (collector == "hybrid-source-clock") return "env:ETGM_SOURCE_CLOCK_TRACE";
        if (collector == "birth-group-trace") return "env:ETGM_BIRTH_GROUP_TRACE";
        if (collector == "stall-probe") return "env:ETGM_STALL_PROBE";
        if (collector == "gun-visibility-probe") return "env:ETGM_GUN_VIS_PROBE";
        if (collector == "player-shot-model-trace") return "env:ETGM_PLAYER_SHOT_MODEL_TRACE";
        if (collector == "projectile-packet-observation") return "argv:-etgm-projectile-allocation";
        if (collector == "teammate-presentation-hooks") return "scenario:floor-progression";
        if (collector == "teammate-presentation-recorder") return "scenario:floor-progression";
        if (collector == "enemy-laser-presentation-scan") return "always";
        return "unknown";
    }
    private string CaptureProfileReason(string collector, bool requested, bool installed)
    {
        if (installed) return "installed";
        if (!CaptureProfilePlan.AllowsMotion(captureProfile))
            return CaptureProfilePlan.RefusalReason(captureProfile, requested);
        if (!requested)
        {
            if (collector == "teammate-presentation-hooks" || collector == "teammate-presentation-recorder")
                return "scenario-inapplicable";
            return "not-requested";
        }
        return "install-failed";
    }
    private int CaptureProfileHarmonyPatchCount(string[] handlerNames, string[] targetNames)
    {
        int total = 0;
        for (int i = 0; i < targetNames.Length; i++)
        {
            MethodInfo target = AccessTools.Method(typeof(EtgMultiplayerPlugin), targetNames[i]);
            if (target == null) return -1;
            total += CaptureProfilePatchCountOn(target, handlerNames);
        }
        return total;
    }
    private static int CaptureProfilePatchCountOn(MethodInfo target, string[] handlerNames)
    {
        Patches info = Harmony.GetPatchInfo(target);
        if (info == null) return 0;
        return CaptureProfileCountPatches(info.Prefixes, handlerNames)
            + CaptureProfileCountPatches(info.Postfixes, handlerNames)
            + CaptureProfileCountPatches(info.Transpilers, handlerNames);
    }
    private static int CaptureProfileCountPatches(IEnumerable<Patch> patches, string[] handlerNames)
    {
        if (patches == null) return 0;
        int count = 0;
        foreach (Patch patch in patches)
        {
            if (patch == null || patch.PatchMethod == null) continue;
            if (patch.PatchMethod.DeclaringType != typeof(RealPlayProbe)) continue;
            for (int i = 0; i < handlerNames.Length; i++)
            {
                if (patch.PatchMethod.Name == handlerNames[i]) { count++; break; }
            }
        }
        return count;
    }
    private static int CaptureProfilePacketPatchCount()
    {
        Type plugin = typeof(EtgMultiplayerPlugin);
        MethodInfo handlePacket = AccessTools.Method(plugin, "HandlePacket");
        MethodInfo handleTransport = AccessTools.Method(plugin, "HandleProjectileReflectionTransport");
        MethodInfo codecRead = AccessTools.Method(typeof(ProjectileReflectionMessageCodec), "TryRead");
        if (handlePacket == null || handleTransport == null || codecRead == null) return -1;
        return CaptureProfilePatchCountOn(handlePacket, CaptureProfilePacketHandlers)
            + CaptureProfilePatchCountOn(handleTransport, CaptureProfilePacketHandlers)
            + CaptureProfilePatchCountOn(codecRead, CaptureProfilePacketHandlers);
    }
    private int CaptureProfilePatchCount(string collector, bool requested, bool installed)
    {
        bool allowed = CaptureProfilePlan.AllowsMotion(captureProfile);
        if (!CaptureProfilePlan.AuditRequired(requested, allowed, installed)) return 0;
        if (collector == "projectile-motion-trace")
            return CaptureProfileHarmonyPatchCount(CaptureProfileMotionHandlers, CaptureProfileMotionTargets);
        if (collector == "hybrid-source-clock")
            return CaptureProfileHarmonyPatchCount(CaptureProfileHybridHandlers, CaptureProfileHybridTargets);
        if (collector == "birth-group-trace")
            return CaptureProfileHarmonyPatchCount(CaptureProfileBirthHandlers, CaptureProfileBirthTargets);
        if (collector == "projectile-packet-observation") return CaptureProfilePacketPatchCount();
        return 0;
    }
    private static string CaptureProfilePatchAuditText(string collector, int patches, bool requested)
    {
        // R5: an unrequested collector is never resolved; report the explicit no-audit label
        // instead of pretending the patch set was audited (patches stays 0).
        if (patches < 0) return "unavailable";
        string kind = CaptureProfilePlan.PatchAuditKind(collector);
        if (!requested && kind == "audited") return "not-requested-no-audit";
        return kind;
    }
    private string CaptureProfileReasonText(string collector)
    {
        return CaptureProfileReason(collector, CaptureProfileRequested(collector), CaptureProfileInstalled(collector));
    }
    private static string CaptureProfileJsonEscape(string value)
    {
        if (value == null) return "";
        return value.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }
    private static void AppendCaptureProfileEnv(StringBuilder json, string name)
    {
        json.Append('"').Append(name).Append("\":");
        string value = Environment.GetEnvironmentVariable(name);
        if (value == null) json.Append("null");
        else json.Append('"').Append(CaptureProfileJsonEscape(value)).Append('"');
    }
    private string CaptureProfileCollectorsJson()
    {
        StringBuilder json = new StringBuilder(4096);
        json.Append('[');
        for (int i = 0; i < CaptureProfileCollectors.Length; i++)
        {
            string collector = CaptureProfileCollectors[i];
            bool requested = CaptureProfileRequested(collector);
            bool allowed = CaptureProfilePlan.AllowsMotion(captureProfile);
            bool installed = CaptureProfileInstalled(collector);
            long executed = CaptureProfileExecuted(collector);
            int patches = CaptureProfilePatchCount(collector, requested, installed);
            if (i > 0) json.Append(',');
            json.Append("{\"name\":\"").Append(collector).Append('"');
            json.Append(",\"kind\":\"heavy\"");
            json.Append(",\"source\":\"").Append(CaptureProfileSource(collector)).Append('"');
            json.Append(",\"requested\":").Append(requested ? "true" : "false");
            json.Append(",\"allowed\":").Append(allowed ? "true" : "false");
            json.Append(",\"installed\":").Append(installed ? "true" : "false");
            json.Append(",\"reason\":\"").Append(CaptureProfileReasonText(collector)).Append('"');
            json.Append(",\"patches\":");
            if (patches < 0) json.Append("null"); else json.Append(patches.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"patchAudit\":\"").Append(CaptureProfilePatchAuditText(collector, patches, requested)).Append('"');
            json.Append(",\"executed\":{");
            if (collector == "projectile-motion-trace" || collector == "hybrid-source-clock"
                || collector == "birth-group-trace" || collector == "stall-probe"
                || collector == "gun-visibility-probe" || collector == "player-shot-model-trace")
                json.Append("\"rows\":").Append(executed.ToString(CultureInfo.InvariantCulture));
            else if (collector == "projectile-packet-observation")
                json.Append("\"rows\":").Append(executed.ToString(CultureInfo.InvariantCulture));
            else if (collector == "teammate-presentation-hooks")
                json.Append("\"hooks\":").Append(executed.ToString(CultureInfo.InvariantCulture));
            else if (collector == "teammate-presentation-recorder")
                json.Append("\"samples\":").Append(teammateCapture == null ? 0 : teammateCapture.SampleCount)
                    .Append(",\"vfx\":").Append(teammateCapture == null ? 0L : teammateCapture.VfxTotal)
                    .Append(",\"sound\":").Append(teammateCapture == null ? 0L : teammateCapture.SoundTotal);
            else if (collector == "enemy-laser-presentation-scan")
                json.Append("\"capturedSamples\":").Append(executed.ToString(CultureInfo.InvariantCulture));
            json.Append('}');
            if (collector == "enemy-laser-presentation-scan")
            {
                json.Append(",\"suppressedSubObservers\":");
                if (!allowed) json.Append("[\"statue-eye-moment\",\"explosion-resources\"]");
                else json.Append("[]");
            }
            json.Append('}');
        }
        json.Append(']');
        return json.ToString();
    }
    private string CaptureProfileNamesJson(bool installed)
    {
        StringBuilder json = new StringBuilder(256);
        json.Append('[');
        bool first = true;
        for (int i = 0; i < CaptureProfileCollectors.Length; i++)
        {
            string collector = CaptureProfileCollectors[i];
            bool include;
            if (installed) include = CaptureProfileInstalled(collector);
            else include = !CaptureProfilePlan.AllowsMotion(captureProfile) && CaptureProfileRequested(collector);
            if (!include) continue;
            if (!first) json.Append(',');
            first = false;
            json.Append('"').Append(collector).Append('"');
        }
        json.Append(']');
        return json.ToString();
    }
    private int CaptureProfileDroppedFrames()
    {
        if (frameTimingFirstFrame < 0 || frameTimingLastFrame < frameTimingFirstFrame) return 0;
        int dropped = (frameTimingLastFrame - frameTimingFirstFrame + 1) - frameTimingRows;
        return dropped < 0 ? 0 : dropped;
    }
    private List<string> CaptureProfileViolations()
    {
        List<string> violations = new List<string>();
        for (int i = 0; i < CaptureProfileCollectors.Length; i++)
        {
            string collector = CaptureProfileCollectors[i];
            bool allowed = CaptureProfilePlan.AllowsMotion(captureProfile);
            bool installed = CaptureProfileInstalled(collector);
            long executed = CaptureProfileExecuted(collector);
            int patches = CaptureProfilePatchCount(collector, CaptureProfileRequested(collector), installed);
            string audit = CaptureProfilePatchAuditText(collector, patches, CaptureProfileRequested(collector));
            if (CaptureProfilePlan.IsViolation(allowed, installed, executed, patches, audit)) violations.Add(collector);
        }
        return violations;
    }
    private void WriteCaptureProfile(string phase)
    {
        if (output == null) return;
        try
        {
            StringBuilder json = new StringBuilder(8192);
            json.Append("{\"schema\":1");
            json.Append(",\"phase\":\"").Append(phase).Append('"');
            json.Append(",\"profile\":\"").Append(captureProfile ?? CaptureProfilePlan.Full).Append('"');
            json.Append(",\"profileSource\":\"").Append(captureProfileExplicit ? "argv" : "default").Append('"');
            json.Append(",\"profileExplicit\":").Append(captureProfileExplicit ? "true" : "false");
            json.Append(",\"profileAllowsMotion\":").Append(CaptureProfilePlan.AllowsMotion(captureProfile) ? "true" : "false");
            json.Append(",\"profileDisposition\":\"").Append(CaptureProfilePlan.Disposition(captureProfile)).Append('"');
            json.Append(",\"diagnosticOnly\":").Append(CaptureProfilePlan.DiagnosticOnly(captureProfile) ? "true" : "false");
            json.Append(",\"role\":\"").Append(CaptureProfileJsonEscape(role ?? "")).Append('"');
            json.Append(",\"writtenAtSeconds\":").Append(Time.realtimeSinceStartup.ToString("F3", CultureInfo.InvariantCulture));
            json.Append(",\"mode\":{\"projectileCase\":");
            if (ProjectileCaseMode == true) json.Append('"').Append(CaptureProfileJsonEscape(projectileCaseName)).Append('"');
            else json.Append("null");
            json.Append(",\"projectileInstance\":");
            string instance = Arg("-etgm-projectile-instance");
            if (string.IsNullOrEmpty(instance)) json.Append("null");
            else json.Append('"').Append(CaptureProfileJsonEscape(instance)).Append('"');
            json.Append(",\"floorProgression\":").Append(FloorProgressionMode ? "true" : "false");
            json.Append(",\"fullRun\":").Append(FullRunMode ? "true" : "false");
            json.Append(",\"combat\":").Append(CombatMode ? "true" : "false");
            json.Append('}');
            json.Append(",\"frameTable\":{\"kind\":\"light\",\"allowed\":true,\"requested\":")
                .Append((frameTimingEnabled || !ProjectileCaseMode) ? "true" : "false")
                .Append(",\"requestedBy\":\"").Append(frameTimingEnabled ? "argv:-etgm-frame-times" : "mode-default").Append('"')
                .Append(",\"rows\":").Append(frameTimingRows.ToString(CultureInfo.InvariantCulture))
                .Append(",\"enabled\":").Append(frameTimingEnabled ? "true" : "false").Append('}');
            json.Append(",\"env\":{");
            AppendCaptureProfileEnv(json, "ETGM_SOURCE_CLOCK_TRACE");
            json.Append(',');
            AppendCaptureProfileEnv(json, "ETGM_BIRTH_GROUP_TRACE");
            json.Append(',');
            AppendCaptureProfileEnv(json, "ETGM_STALL_PROBE");
            json.Append(',');
            AppendCaptureProfileEnv(json, "ETGM_GUN_VIS_PROBE");
            json.Append(',');
            AppendCaptureProfileEnv(json, "ETGM_PLAYER_SHOT_MODEL_TRACE");
            json.Append(',');
            AppendCaptureProfileEnv(json, "ETGM_PROBE_CHUNKS");
            json.Append(',');
            AppendCaptureProfileEnv(json, "ETGM_BIRTH_GROUP_OFF");
            json.Append(',');
            AppendCaptureProfileEnv(json, "ETGM_BIRTH_GROUP_FAULT");
            json.Append(',');
            AppendCaptureProfileEnv(json, "ETGM_BIRTH_GROUP_FAULT_ROLE");
            json.Append(',');
            AppendCaptureProfileEnv(json, "ETGM_STALL_PROBE_STRIDE");
            json.Append(',');
            AppendCaptureProfileEnv(json, "ETGM_STALL_PROBE_RENDER");
            json.Append('}');
            json.Append(",\"collectors\":").Append(CaptureProfileCollectorsJson());
            List<string> violations = CaptureProfileViolations();
            json.Append(",\"violations\":[");
            for (int i = 0; i < violations.Count; i++)
            {
                if (i > 0) json.Append(',');
                json.Append('"').Append(violations[i]).Append('"');
            }
            json.Append(']');
            json.Append(",\"closeReason\":\"").Append(phase == "close" ? "probe-close" : "open").Append('"');
            json.Append('}');
            File.WriteAllText(Path.Combine(output, "capture-profile.json"), json.ToString());
            if (phase == "close") captureProfileCloseWritten = true;
        }
        catch (Exception error)
        {
            Log("CAPTURE-PROFILE write failed " + error.GetType().Name + ": " + error.Message);
        }
    }
}

// #270: pure capture-profile logic. No Unity types, so the offline gate can extract this class
// and compile it with csc /langversion:5 (the same language level as the probe assembly).
public static class CaptureProfilePlan
{
    public const string Full = "Full", Performance = "Performance", Motion = "Motion";
    public static bool IsKnown(string raw)
    {
        return Parse(raw) != null;
    }
    public static string Parse(string raw)
    {
        if (raw == null) return Full;
        string value = raw.Trim();
        if (value.Length == 0) return Full;
        if (string.Equals(value, Full, StringComparison.OrdinalIgnoreCase)) return Full;
        if (string.Equals(value, Performance, StringComparison.OrdinalIgnoreCase)) return Performance;
        if (string.Equals(value, Motion, StringComparison.OrdinalIgnoreCase)) return Motion;
        return null;
    }
    public static bool AllowsMotion(string profile)
    {
        return Parse(profile) != Performance;
    }
    public static string Disposition(string profile)
    {
        string parsed = Parse(profile);
        if (parsed == Performance) return "light";
        if (parsed == Motion) return "diagnostic";
        return "legacy";
    }
    public static bool DiagnosticOnly(string profile)
    {
        return Parse(profile) == Motion;
    }
    public static string RefusalReason(string profile, bool requested)
    {
        if (requested && !AllowsMotion(profile)) return "profile-performance";
        return "not-requested";
    }
    public static bool IsViolation(bool allowed, bool installed, long executed, int patches, string patchAudit)
    {
        if (allowed) return false;
        if (installed) return true;
        if (executed != 0) return true;
        if (patches != 0) return true;
        return "unavailable" == patchAudit;
    }
    public static bool AuditRequired(bool requested, bool allowed, bool installed)
    {
        return requested && allowed && installed;
    }
    public static string PatchAuditKind(string collector)
    {
        if (collector == "projectile-motion-trace" || collector == "hybrid-source-clock"
            || collector == "birth-group-trace" || collector == "projectile-packet-observation")
            return "audited";
        if (collector == "teammate-presentation-hooks") return "hook-counter";
        return "no-harmony";
    }
}

