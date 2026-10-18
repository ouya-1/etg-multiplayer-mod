using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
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
    private long previousFrameTick;
    private EtgMultiplayerPlugin mod;
    private static RealPlayProbe instance;
    private readonly Dictionary<Component, Vector3> movingPlacements = new Dictionary<Component, Vector3>();
    [Serializable]
    private sealed class GraphicsEvidence
    {
        public string requested, backendRequested, deviceType, deviceName, deviceVersion, unityVersion;
        public bool multithreaded;
    }
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private string Arg(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        int at = Array.IndexOf(args, name);
        return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
    }
    private void Awake()
    {
        instance = this;
        output = Path.GetFullPath(Path.Combine(Paths.BepInExRootPath, ".."));
        if (!File.Exists(Path.Combine(output, "generation-probe-owned.txt")))
            throw new InvalidOperationException("Missing isolated probe ownership marker.");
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
        TestDesktopGuard.Install();
        Foyer.DoIntroSequence = false;
        Application.runInBackground = true;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = ProjectileCaseMode || ProjectileInstanceMode
            ? int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture) : 30;
        if (Arg("-etgm-gen-trace") == "true") DungeonGenerationTrace.Install(output);
        trace = new StreamWriter(Path.Combine(output, "realplay.log"));
        trace.AutoFlush = true;
        frameTiming = new StreamWriter(Path.Combine(output, "frame-times.tsv"));
        // Fixture health is captured exactly once here, in Awake and therefore before any driver's setup
        // can raise a player: that ordering is what makes "the captured value is the player's real value"
        // a property of the construction instead of a convention. At this point GameManager may not even
        // exist yet; the shared apply adopts every later player (and captures it) before it raises it.
        InstanceCaptureFixtureHealth();
        frameTiming.WriteLine("seconds	deltaMs	frame	loading	wallClock	clockText	gc0");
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
        InstallCombatProbe();
        // g193 (#23): the teammate-straight case drives the real player gun, so its own press/
        // release consumer is installed only when that case is the one this launch selected.
        InstallTeammateProjectileCaseProbe();
        Harmony observation = new Harmony("com.local.etg.realplay.snapshot");
        InstallProjectileMotionTrace(observation);
        InstallProjectileCaseDiagnostics(observation);
        InstallProjectilePacketObservation(observation);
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

        InstallLeadMaidenDiagnostics(observation);
        InstallTankTreaderDiagnostics(observation);
        InstallBlueShotgunDiagnostics(observation);
        InstallGatlingGullDiagnostics(observation);
        InstallMineFlayerDiagnostics(observation);
        InstallDragunRocketDiagnostics(observation);
        InstallBossIntroBlobulordDiagnostics(observation);
        InstallProbeMusicTrace(observation);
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
    private T Field<T>(string name) { return (T)AccessTools.Field(typeof(EtgMultiplayerPlugin), name).GetValue(mod); }
    private void LateUpdate()
    {
        long tick = System.Diagnostics.Stopwatch.GetTimestamp();
        int gc0 = GC.CollectionCount(0);
        SampleProbeClock(DateTimeOffset.Now);
        if (frameTiming != null && previousFrameTick != 0 && !ProjectileCaseMode)
            frameTiming.WriteLine(Time.realtimeSinceStartup.ToString("F3", CultureInfo.InvariantCulture) + "	"
                + (1000.0 * (tick - previousFrameTick) / System.Diagnostics.Stopwatch.Frequency).ToString("F3", CultureInfo.InvariantCulture)
                + "	" + Time.frameCount + "	" + (GameManager.HasInstance && GameManager.Instance.IsLoadingLevel)
                + "	" + probeClockIso + "	" + probeClockText + "	" + gc0);
        previousFrameTick = tick;
        // The shared fixture-health path runs here, in the same per-frame dispatch as the observers and
        // with no phase gate: a driver that requested the window (RequestFixtureHealth) keeps every
        // player alive for the whole run, including after the game re-applies real health on a floor or
        // session reset, so a downed player can no longer end an observation window early. It is a no-op
        // until a driver requests it, so launches with no fixture window (full-run acceptance runs) are
        // untouched.
        InstanceApplyFixtureHealth();
        ObserveProjectileCaseFrame(tick, gc0);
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
        ObserveEnemyLaserPresentation();
        // #53/#54/#55/#56: the purple wizard driver's own per-frame sampler. It is called from the
        // same LateUpdate dispatch the other presentation observers use, and it returns
        // immediately when that driver is not the one this launch selected.
        if (PurpleWizardMode) ObservePurpleWizardFrame();
        // #64/#65: the DraGun negative-space driver's own per-frame sampler. It is called from the same
        // LateUpdate dispatch the other presentation observers use and returns immediately when that
        // driver is not the one this launch selected.
        if (NegativeSpaceMode) ObserveNegativeSpaceFrame();
        if (ShotgrubMode) ObserveShotgrubFrame();

        if (LeadMaidenMode) ObserveLeadMaidenFrame();
        if (TankTreaderMode) ObserveTankTreaderFrame();
        if (BlueShotgunMode) ObserveBlueShotgunFrame();
        if (GatlingGullMode) ObserveGatlingGullFrame();
        if (MineFlayerMode) ObserveMineFlayerFrame();
        if (DragunRocketMode) ObserveDragunRocketFrame();
        if (BossIntroBlobulordMode) ObserveBossIntroBlobulordFrame();
        if (Time.realtimeSinceStartup >= nextHeartbeat && output != null)
        {
            File.WriteAllText(Path.Combine(output, "frame-heartbeat.txt"), Time.frameCount.ToString());
            ProbePlatformIsolation.Record(output);
            if (frameTiming != null) frameTiming.Flush();
            nextHeartbeat = Time.realtimeSinceStartup + 1f;
        }
        if (tableTesting && GameManager.HasInstance && GameManager.Instance.PrimaryPlayer != null)
            GameManager.Instance.PrimaryPlayer.healthHaver.TriggerInvulnerabilityPeriod();
    }
    private object Call(string name, params object[] args)
    { return AccessTools.Method(typeof(EtgMultiplayerPlugin), name).Invoke(mod, args); }
    private void Log(string text)
    {
        if (trace != null) trace.WriteLine(Time.realtimeSinceStartup.ToString("0.00", CultureInfo.InvariantCulture) + " " + text);
    }
    private void CloseProbeLogs()
    {
        CloseProjectileMotionTrace();
        StopProbeClock();
        ClearFullRunBarrelObservation();
        StreamWriter log = trace, frames = frameTiming;
        // Native callbacks can still run between Finish and Application.Quit.
        trace = null; frameTiming = null;
        try { if (log != null) log.Dispose(); }
        finally { if (frames != null) frames.Dispose(); }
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
    private IEnumerator Barrier(string label)
    {
        File.WriteAllText(Path.Combine(root, role + "-" + label + ".ok"), "ready");
        yield return Wait(label, delegate {
            foreach (string participant in roles)
                if (!File.Exists(Path.Combine(root, participant + "-" + label + ".ok"))) return false;
            return true;
        }, 150f, delegate { return BarrierWaitDetail(label); });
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
        Stack<IEnumerator> stack = new Stack<IEnumerator>();
        stack.Push(DrainProbeCaptures());
        stack.Push(Run());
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
                Finish("FAIL " + failure);
                yield break;
            }
            yield return next;
        }
        Finish("PASS real play");
    }
    private void Finish(string result)
    {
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
        if (ProjectileInstanceArena.Enabled) ProjectileInstanceArena.Uninstall();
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
        if (role == "A") GameManager.Instance.InitializeForRunWithSeed(
            int.Parse(Arg("-etgm-real-seed") ?? "892748981", CultureInfo.InvariantCulture));
        if (FullRunBossRush) yield return EnterFullRunBossRush();
        else
        {
        FoyerGungeonDoor door = Field<FoyerGungeonDoor>("foyerPartyDoor");
        Check(door != null && door.specRigidbody != null, "native entrance registered");
        Vector2 entranceGoal = door.specRigidbody.UnitCenter + Vector2.down * 1.5f
            + Vector2.right * ((Array.IndexOf(roles, role) - (roles.Length - 1) * 0.5f) * 0.6f);
        if (NativeCombatMode)
        {
            combatPlayer = GameManager.Instance.PrimaryPlayer;
            combatPlayer.specRigidbody.OnCollision += ObserveCombatCollision;
            float walkUntil = Time.realtimeSinceStartup + 60f;
            while (GameManager.Instance.IsFoyer && Vector2.Distance(combatPlayer.CenterPosition, entranceGoal) > 0.6f)
            {
                if (Time.realtimeSinceStartup > walkUntil) throw new TimeoutException("Combat native foyer entrance walk");
                CombatMoveTo(entranceGoal); yield return null;
            }
            ReleaseCombatInput();
        }
        else GameManager.Instance.PrimaryPlayer.WarpToPoint(entranceGoal, false, true);
        }
        }
        if (FloorProgressionMode)
        {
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
            yield return new WaitForEndOfFrame();
            CaptureProbeScreenshot(Path.Combine(output, "floor" + floor + ".png"));
            yield return new WaitForSeconds(1f);
            yield return Barrier("checked" + floor);
            if (floor == 1) yield return CheckSteamRelayGate();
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

        else if (LeadMaidenMode) yield return LeadMaidenChecks();
        else if (TankTreaderMode) yield return TankTreaderChecks();
        else if (BlueShotgunMode) yield return BlueShotgunChecks();
        else if (GatlingGullMode) yield return GatlingGullChecks();
        else if (MineFlayerMode) yield return MineFlayerChecks();
                else if (DragunRocketMode) yield return DragunRocketChecks();
                else if (BossIntroBlobulordMode) yield return BossIntroBlobulordChecks();
                else yield return ProjectileInstanceChecks();
                yield break;
            }
            if (floor == 1 && Arg("-etgm-recovery-completion") == "true")
                yield return RecoveryCompletionChecks();
            if (floor == 1 && RecoveryRestartMode)
                yield return RecoveryRestartChecks();
            yield return RunResponseChecks(floor);
            if (Arg("-etgm-pickup-hotfix") == "true")
            {
                yield return PickupHotfixChecks();
                yield break;
            }
            if (NativeCombatMode)
            {
                if (floor == 1) PrepareFullRunPlayer();
                PrepareFullRunMap(floor);
                yield return RunCombatFloor(floor, worldCount);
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
        IDictionary positions = Field<IDictionary>("tableFlipPositions");
        IDictionary revisions = Field<IDictionary>("tableRevisions");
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
        yield return new WaitForEndOfFrame();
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
        yield return new WaitForEndOfFrame();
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
}
