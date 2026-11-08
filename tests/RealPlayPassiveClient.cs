using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Reflection;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private bool passiveClient, passiveRecorderReady, passiveMenuReady, passiveClientFinished, passiveStopRequested;
    private float passiveDuration;
    private int passiveClientFrames, passiveNonClientFrames;
    private Func<bool> passiveClientState;

    [Serializable]
    private sealed class PassiveClientRecording
    {
        public int schema = 1, frames, clientFrames, nonClientFrames;
        public string status, role, stopReason;
        public bool recorderReady, menuReady, productAcceptance, recoveryTraceRequested;
        public float durationSeconds;
        public int targetFrameRate, vSyncCount;
        public bool runInBackground;
    }

    private void AwakePassiveClient()
    {
        if (frameTimingPair) ConfigureFrameTimingPair();
        else passiveDuration = float.Parse(Arg("-etgm-passive-seconds"), CultureInfo.InvariantCulture);
        frameTimingEnabled = true;
        captureProfile = CaptureProfilePlan.Performance;
        captureProfileExplicit = true;
        useProductClock = true;
        probeClockInitialized = true;
        MethodInfo clientGetter = typeof(EtgMultiplayerPlugin).GetProperty("IsClient", Hidden).GetGetMethod(true);
        passiveClientState = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), EtgMultiplayerPlugin.Instance, clientGetter);
        trace = new StreamWriter(Path.Combine(output, "realplay.log"));
        trace.AutoFlush = true;
        frameTiming = new StreamWriter(Path.Combine(output, "frame-times.tsv"));
        frameTiming.WriteLine("seconds\tdeltaMs\tframe\tloading\twallClock\tclockText\tgc0\tgc1\tgc2\theapBytes\theapSizeBytes");
        WriteFrameTimingStatus("open");
        RealPlayRecoveryTrace.Install(typeof(EtgMultiplayerPlugin), output, role, LogPublic);
        RealPlayNativeGc.Install(typeof(EtgMultiplayerPlugin), output, LogPublic);
        if (frameTimingPair)
        {
            RealPlayFramePhase.Install(typeof(EtgMultiplayerPlugin), typeof(GameManager), output, role, LogPublic);
            if (RealPlayFramePhase.On)
            {
                Camera.onPreRender += PhaseCameraPreRender;
                Camera.onPostRender += PhaseCameraPostRender;
                Application.onBeforeRender += PhaseApplicationBeforeRender;
                StartCoroutine(PhaseTraceEndOfFrameLoop());
            }
        }
        WriteCaptureProfile("start");
        WritePassiveClientStatus("STARTING", "");
        Log(frameTimingPair ? "FRAME-TIMING-PAIR native floor=" + pairFloor + " recording; no spawn or teleport; Boss uses explicit initial diagnostic health100"
            : "PASSIVE-CLIENT recording only; manual character selection and connection; no fixture driver or frame-rate override");
    }

    private void LatePassiveClient()
    {
        if (passiveClientFinished) return;
        if (frameTimingPair)
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = pairFrameRate;
        }
        long tick = System.Diagnostics.Stopwatch.GetTimestamp();
        RealPlayNativeGc.LateStart(tick);
        if (RealPlayFramePhase.On) PhaseTraceLateStart(tick);
        double frameMs = RecordFrameTiming(tick, GC.CollectionCount(0));
        if (pairCombat) RecordPairCombatSample();
        RecordSourceGapPositions();
        if (previousFrameTick != 0)
        {
            if (passiveClientState()) passiveClientFrames++;
            else passiveNonClientFrames++;
        }
        previousFrameTick = tick;
        ObserveFrameFocus(Time.realtimeSinceStartup, frameMs);
        if (Time.realtimeSinceStartup >= nextHeartbeat)
        {
            File.WriteAllText(Path.Combine(output, "frame-heartbeat.txt"), Time.frameCount.ToString(CultureInfo.InvariantCulture));
            ProbePlatformIsolation.Record(output);
            frameTiming.Flush();
            WriteFrameTimingStatus("heartbeat");
            LogFocus();
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            if (menu != null && GameManager.HasInstance && !GameManager.Instance.IsLoadingLevel
                && (bool)typeof(MainMenuFoyerController).GetField("Initialized", Hidden).GetValue(menu)) passiveMenuReady = true;
            passiveStopRequested = File.Exists(Path.Combine(output, "passive-stop.txt"));
            nextHeartbeat = Time.realtimeSinceStartup + 1f;
        }
        if (RealPlayFramePhase.On) RealPlayFramePhase.MarkLateEnd(System.Diagnostics.Stopwatch.GetTimestamp());
        RealPlayNativeGc.LateEnd();
    }

    private IEnumerator RunPassiveClient()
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
            graphics.multithreaded, graphics.deviceType), "passive requested graphics mode");
        passiveRecorderReady = true;
        WritePassiveClientStatus("RECORDING", "");
        yield return Wait("passive native window placement", delegate { return Field<bool>("windowPlacedLogged"); }, 10f);
        File.WriteAllText(Path.Combine(root, role + "-passive-ready.ok"), "RECORDING passive-client");
        CaptureProbeScreenshot(Path.Combine(output, "passive-startup.png"));
        float deadline = Time.realtimeSinceStartup + passiveDuration;
        while (Time.realtimeSinceStartup < deadline && !passiveStopRequested) yield return null;
        yield return DrainProbeCaptures();
    }

    private void WritePassiveClientStatus(string status, string stopReason)
    {
        PassiveClientRecording receipt = new PassiveClientRecording {
            status = status, role = role, stopReason = stopReason, recorderReady = passiveRecorderReady, menuReady = passiveMenuReady,
            productAcceptance = false,
            frames = frameTimingRows, clientFrames = passiveClientFrames, nonClientFrames = passiveNonClientFrames,
            durationSeconds = passiveDuration,
            recoveryTraceRequested = Environment.GetEnvironmentVariable("ETGM_RECOVERY_TRACE") == "1",
            targetFrameRate = Application.targetFrameRate, vSyncCount = QualitySettings.vSyncCount,
            runInBackground = Application.runInBackground
        };
        File.WriteAllText(Path.Combine(output, "passive-recording.json"), JsonUtility.ToJson(receipt, true));
    }

    private void FinishPassiveClient(string stopReason, string failure = null)
    {
        if (passiveClientFinished) return;
        passiveClientFinished = true;
        string status = failure != null ? "FAIL" : passiveRecorderReady ? "RECORDED" : "INCOMPLETE";
        string result = failure ?? (status + (frameTimingPair ? " frame-timing-pair" : " passive-client"));
        if (frameTimingPair)
        {
            if (combatPlayer != null && combatPlayer.specRigidbody != null)
                combatPlayer.specRigidbody.OnCollision -= ObserveFullRunObstacle;
            ReleaseCombatInput();
        }
        RealPlayNativeGc.Close();
        if (RealPlayFramePhase.On)
        {
            Camera.onPreRender -= PhaseCameraPreRender;
            Camera.onPostRender -= PhaseCameraPostRender;
            Application.onBeforeRender -= PhaseApplicationBeforeRender;
            RealPlayFramePhase.Close("recording-close");
        }
        WriteCaptureProfile("close");
        ProbePlatformIsolation.Record(output);
        Log(result + " stopReason=" + stopReason);
        CloseProbeLogs();
        WritePassiveClientStatus(status, stopReason);
        File.WriteAllText(Path.Combine(output, "done.txt"), result);
    }

    private void OnApplicationQuit()
    {
        if (lightRecording && !passiveClientFinished) FinishPassiveClient("application-quit");
    }
}
