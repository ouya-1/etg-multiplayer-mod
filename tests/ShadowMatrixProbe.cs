using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using BepInEx;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

[Serializable]
public sealed class ShadowMatrixRequest
{
    public string runId;
    public int seed = 17317;
    public bool swapExternal;
#if MATRIX_CHARACTERS
    public bool characterVisual;
#endif
}

[BepInPlugin("com.local.etg.shadowmatrixprobe", "Shadow Matrix Probe", "1.0.0")]
[BepInDependency("com.local.etg.multiplayer")]
public sealed partial class ShadowMatrixProbe : BaseUnityPlugin
{
    private const string HarmonyOwner = "com.local.etg.shadowmatrixprobe";
    private static ShadowMatrixProbe instance;

    private string root, output, role, phase = "startup";
    private ShadowMatrixRequest request;
    private PlayerController player;
    private object mod;
    private Type productType;
    private Harmony harmony;
    private StreamWriter eventWriter;
    private bool finished, forceHeld, previousHeld;
    private float nextHeartbeat;
    private readonly List<float> frameTimesMs = new List<float>();
    private readonly List<FrameWindow> frameWindows = new List<FrameWindow>();
    private FrameWindow activeWindow;
    private long lastFrameTick, windowEndTick;
    private int runtimeExceptionCount;

    [Serializable]
    private sealed class FrameWindow
    {
        public string label;
        public float seconds, p50Ms, p95Ms;
        public int count;
        [NonSerialized] public int first;
    }
    private readonly List<string> runtimeExceptions = new List<string>();
    private readonly List<string> weaponReports = new List<string>();
    private readonly List<string> enemyReports = new List<string>();
    private int eventRows, processId;
    private bool unityAudioDisabled, muteConfirmed;

    private int shadowPeersPeak, shadowProjPeak, shadowBeamPeak;
    private int windowProjPeak, windowBeamPeak;
    private ushort windowEquippedId;
    private bool samplingWindow;

    private struct WeaponSpec
    {
        public int id;
        public string label;
        public int mode; // 0=auto/beam hold, 1=charge hold+release, 2=semi-auto taps
        public WeaponSpec(int id, string label, int mode) { this.id = id; this.label = label; this.mode = mode; }
    }

    private static readonly WeaponSpec[] MatrixWeapons = new WeaponSpec[]
    {
        new WeaponSpec(15, "AK-47", 0),
        new WeaponSpec(51, "Regular_Shotgun", 2),
        new WeaponSpec(331, "Disintegrator", 0),
        new WeaponSpec(60, "Demon_Head", 0),
        new WeaponSpec(107, "Raiden_Laser", 0),
        new WeaponSpec(21, "BSG", 1),
        new WeaponSpec(169, "Black_Hole_Gun", 1),
        new WeaponSpec(39, "RPG", 2),
        new WeaponSpec(196, "Fossilized_Gun", 0),
        new WeaponSpec(417, "Blasphemy", 2)
    };

    private void Awake()
    {
        instance = this;
        root = Arg("-etgm-matrix-root");
        role = Arg("-etgm-tag");
        if (String.IsNullOrEmpty(root) || (role != "A" && role != "B"))
        {
            enabled = false;
            return;
        }
        root = Path.GetFullPath(root);
        output = Path.GetFullPath(Path.Combine(Paths.BepInExRootPath, ".."));
        if (!String.Equals(output, Path.Combine(root, role), StringComparison.OrdinalIgnoreCase)
            || !File.Exists(Path.Combine(output, "generation-probe-owned.txt")))
            throw new InvalidOperationException("Matrix probe requires its own runtime tree.");

        request = JsonUtility.FromJson<ShadowMatrixRequest>(
            File.ReadAllText(Path.Combine(root, "matrix-request.json")));
        if (request == null || String.IsNullOrEmpty(request.runId))
            throw new InvalidOperationException("Invalid matrix request.");

        eventWriter = new StreamWriter(Path.Combine(output, "matrix-events.tsv"));
        eventWriter.WriteLine("utcTicks\tframe\tseconds\trole\tphase\tkind\tdetail");
        eventWriter.AutoFlush = true;

        Application.logMessageReceived += OnUnityLog;
        unityAudioDisabled = ShadowMatrixAudio.ReadUnityDisabled(Path.Combine(Application.dataPath, "globalgamemanagers"));
        using (System.Diagnostics.Process process = System.Diagnostics.Process.GetCurrentProcess()) processId = process.Id;
        if (!unityAudioDisabled) AudioListener.volume = 0f;
        Application.runInBackground = true;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = 60;
        Foyer.DoIntroSequence = false;
        SaveManager.PreventMidgameSaveDeletionOnExit = true;

        harmony = new Harmony(HarmonyOwner);
#if MATRIX_EXTERNAL_GUNS
        Type product = AccessTools.TypeByName("EtgMultiplayer.EtgMultiplayerPlugin");
        isShadow = (Func<GameActor, bool>)Delegate.CreateDelegate(typeof(Func<GameActor, bool>), AccessTools.Method(product, "IsShadowPlayer"));
        harmony.Patch(AccessTools.Method(product, "LocalContentFingerprint"), prefix: new HarmonyMethod(typeof(ShadowMatrixProbe), "RegisterMatrixGuns"));
        harmony.Patch(AccessTools.Method(typeof(Gun), "Initialize", new Type[] { typeof(GameActor) }),
            postfix: new HarmonyMethod(typeof(ShadowMatrixProbe), "ObserveMatrixGunOwner"));
        HarmonyMethod observeFire = new HarmonyMethod(typeof(ShadowMatrixProbe), "ObserveMatrixFire");
        harmony.Patch(AccessTools.Method(typeof(Gun), "Attack"), prefix: observeFire);
        harmony.Patch(AccessTools.Method(typeof(Gun), "ContinueAttack"), prefix: observeFire);
        harmony.Patch(AccessTools.Method(product, "TickTeammateShot"), prefix: new HarmonyMethod(typeof(ShadowMatrixProbe), "ObserveRenderStart"),
            postfix: new HarmonyMethod(typeof(ShadowMatrixProbe), "ObserveRenderEnd"));
        harmony.Patch(AccessTools.Method(product, "ResolveWireGun"), postfix: new HarmonyMethod(typeof(ShadowMatrixProbe), "ObserveRelayPrefab"));
#endif
#if MATRIX_SHOT_VISUAL
        InstallShotObservation(product);
#endif
#if !MATRIX_MENU_INPUT
        harmony.Patch(AccessTools.Method(typeof(PlayerController), "Update"),
            postfix: new HarmonyMethod(typeof(ShadowMatrixProbe), "ConsumeInput"));
#endif

        Require(File.Exists(Path.Combine(output, "save-preloader.txt"))
            && File.Exists(Path.Combine(output, "platform-preloader.txt")),
            "Early save/platform redirects were not loaded.");
        Require(String.Equals(Path.GetFullPath(SaveManager.SavePath), Path.Combine(output, "save"),
            StringComparison.OrdinalIgnoreCase), "SaveManager path is not the matrix save path.");

        ProbePlatformIsolation.Install(typeof(Steamworks.SteamUserStats).Assembly);
        ProbePlatformIsolation.Record(output);
        Note("init", "ShadowMatrixProbe initialized");
    }

    private void OnDestroy()
    {
        Application.logMessageReceived -= OnUnityLog;
        if (harmony != null) try { harmony.UnpatchSelf(); } catch { }
        if (eventWriter != null) try { eventWriter.Dispose(); eventWriter = null; } catch { }
    }

    private void OnUnityLog(string condition, string stackTrace, LogType type)
    {
        if (type == LogType.Exception || (type == LogType.Error && !String.IsNullOrEmpty(condition) && condition.IndexOf("Exception", StringComparison.OrdinalIgnoreCase) >= 0))
        {
            string entry = type + ": " + Clean(condition);
            if (!String.IsNullOrEmpty(stackTrace))
            {
                int nl = stackTrace.IndexOf('\n');
                string first = nl > 0 ? stackTrace.Substring(0, nl) : stackTrace;
                entry += " @ " + Clean(first);
            }
            runtimeExceptionCount++;
            if (runtimeExceptions.Count < 40) runtimeExceptions.Add(entry);
            Note("exception", entry);
        }
    }

    public static void ConsumeInput(PlayerController __instance)
    {
        if (instance == null || __instance != instance.player) return;
        __instance.forceFireDown = false;
        __instance.forceFireUp = false;
    }

    private void LateUpdate()
    {
        if ((Time.frameCount & 63) == 0 && (Screen.fullScreen || Screen.width != 960 || Screen.height != 540))
            Screen.SetResolution(960, 540, false);
        if (finished || request == null) return;
        if (muteConfirmed && !unityAudioDisabled)
        {
            float current = AudioListener.volume;
            if (current != 0f)
            {
                ShadowMatrixAudio.Record(output, role, processId, "lost-mute", false, current, current);
                Finish("ERROR", "Unity listener no longer muted; see mute-check.tsv.");
                return;
            }
        }
        if (activeWindow != null)
        {
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            if (lastFrameTick != 0)
            {
                // Actual wall time between rendered-loop callbacks, including a stall across the deadline.
                frameTimesMs.Add((float)((now - lastFrameTick) * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
                activeWindow.count++;
            }
            lastFrameTick = now;
            if (now >= windowEndTick) activeWindow = null;
        }
        if (samplingWindow && mod != null) SampleShadowState();
        if (Time.realtimeSinceStartup >= nextHeartbeat)
        {
            File.WriteAllText(Path.Combine(output, "frame-heartbeat.txt"), Time.frameCount.ToString());
            nextHeartbeat = Time.realtimeSinceStartup + 1f;
        }
    }

    private IEnumerator Start()
    {
        if (!enabled) yield break;
        Stack<IEnumerator> stack = new Stack<IEnumerator>();
        stack.Push(Run());
        while (stack.Count != 0)
        {
            object next = null;
            Exception failure = null;
            try
            {
                IEnumerator top = stack.Peek();
                if (!top.MoveNext()) { stack.Pop(); continue; }
                next = top.Current;
                IEnumerator child = next as IEnumerator;
                if (child != null) { stack.Push(child); continue; }
            }
            catch (Exception error) { failure = error; }
            if (failure != null)
            {
                Finish("ERROR", failure.ToString());
                yield break;
            }
            yield return next;
        }
#if MATRIX_CHARACTERS
        if (request.characterVisual && !characterVisualPassed) { Finish("FAIL", "See character-*.json and screenshots on both receivers."); yield break; }
#endif
#if MATRIX_SHOT_VISUAL
        if (!shotVisualPassed) { Finish("FAIL", "See the matched shot observations and images on both endpoints."); yield break; }
#endif
        Finish("PASS", null);
    }

    private IEnumerator Run()
    {
        productType = AccessTools.TypeByName("EtgMultiplayer.EtgMultiplayerPlugin");
        Require(productType != null, "EtgMultiplayerPlugin type missing.");
        yield return Wait("product instance", delegate {
            mod = ReadStatic(productType, "Instance");
            return mod != null;
        }, 30f);

        yield return Wait("native main menu", delegate {
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            return menu != null && GameManager.HasInstance && !GameManager.Instance.IsLoadingLevel
                && Convert.ToBoolean(Read(menu, "Initialized"));
        }, 70f);

        float listenerBefore = AudioListener.volume;
        if (!unityAudioDisabled) AudioListener.volume = 0f;
        float listenerAfter = AudioListener.volume;
        Require(ShadowMatrixAudio.Record(output, role, processId, "native-menu", unityAudioDisabled, listenerBefore, listenerAfter),
            "Per-instance mute failed; see mute-check.tsv for PID, Wwise and Unity listener readbacks.");
        muteConfirmed = true;
        File.WriteAllText(Path.Combine(output, "muted-pid.txt"), processId.ToString(CultureInfo.InvariantCulture));
        Invoke(UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>(), "NewGameInternal");
        yield return Wait("native character selector", delegate {
            return Foyer.Instance != null && Foyer.Instance.CurrentSelectedCharacterFlag != null;
        }, 40f);

        string selectorPath = "PlayerRogue";
#if MATRIX_CHARACTERS
        // The generic local-body fallback must not be mistaken for the expected Pilot shell.
        if (request.characterVisual) selectorPath = "PlayerConvict";
#endif
        FoyerCharacterSelectFlag selected = null;
        foreach (FoyerCharacterSelectFlag flag in UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>())
        {
            if (flag.CharacterPrefabPath == selectorPath && !flag.IsAlternateCostume && flag.CanBeSelected())
            { selected = flag; break; }
        }
        Require(selected != null, selectorPath + " selector not available.");
        Foyer.Instance.StartCoroutine(Foyer.Instance.OnSelectedCharacter(0f, selected));

        yield return Wait("native player", delegate {
            return GameManager.Instance.PrimaryPlayer != null
                && !GameManager.Instance.PrimaryPlayer.IsInputOverridden;
        }, 40f);

        yield return Barrier("selected");
        yield return Wait("two-player foyer roster", delegate {
            return Convert.ToByte(Read(mod, "lobbyFoyerMask")) == 3
                && Convert.ToByte(Read(mod, "lobbyMembers")) == 3;
        }, 60f);

        if (role == "A") GameManager.Instance.InitializeForRunWithSeed(request.seed);
        FoyerGungeonDoor door = Read(mod, "foyerPartyDoor") as FoyerGungeonDoor;
        Require(door != null && door.specRigidbody != null, "foyerPartyDoor missing.");
#if MATRIX_MENU_INPUT
        yield return WalkToMenuTestEntrance(door);
#else
        GameManager.Instance.PrimaryPlayer.WarpToPoint(door.specRigidbody.UnitCenter
            + Vector2.down * 1.5f + Vector2.right * (role == "A" ? -0.3f : 0.3f), false, true);
#endif

        yield return Wait("native synchronized floor", delegate {
            GameManager gm = GameManager.Instance;
            return Convert.ToBoolean(Read(mod, "sessionStarted"))
                && Convert.ToInt32(Read(mod, role == "A" ? "hostFloorCounter" : "myFloor")) == 1
                && gm != null && !gm.IsFoyer && !gm.IsLoadingLevel && gm.PrimaryPlayer != null
                && gm.PrimaryPlayer.CurrentRoom != null && !gm.PrimaryPlayer.IsInputOverridden
                && Convert.ToBoolean(InvokeStatic("EtgMultiplayer.EtgMultiplayerPlugin", "NativeFloorReady",
                    Read(mod, "currentFloorDescriptor")));
        }, 180f);

        player = GameManager.Instance.PrimaryPlayer;
#if !MATRIX_SHOT_VISUAL && !MATRIX_MENU_INPUT
        player.healthHaver.SetHealthMaximum(500f);
        player.healthHaver.ForceSetCurrentHealth(500f);
        player.healthHaver.Armor = 0f;
#endif

        yield return Barrier("floor");
        string layout = Convert.ToUInt32(Invoke(mod, "LocalLayoutHash")).ToString("X8");
        File.WriteAllText(Path.Combine(root, role + "-layout.txt"), layout);
        yield return Barrier("layout");
        Require(File.ReadAllText(Path.Combine(root, "A-layout.txt"))
            == File.ReadAllText(Path.Combine(root, "B-layout.txt")), "Peer layouts differ.");
        // Let the runner place both real main HWNDs after Unity's startup window forcing ends.
        yield return Wait("startup window arrangement ended", delegate { return Time.realtimeSinceStartup > 20f; }, 25f);
        yield return Barrier("window-ready");
        yield return Wait("both owned windows read back", delegate { return File.Exists(Path.Combine(root, "windows-positioned.ok")); }, 15f);

#if MATRIX_MENU_INPUT
        yield return RunMenuInput();
#else
        RoomHandler room = player.CurrentRoom;
        Vector2 center = room.area.UnitCenter;
        Vector2 spot = center + (role == "A" ? new Vector2(-3.0f, 1.0f) : new Vector2(-3.0f, -1.5f));
        IntVector2? safeSpot = room.GetNearestAvailableCell(spot, IntVector2.One, CellTypes.FLOOR);
        if (safeSpot.HasValue) player.WarpToPoint(safeSpot.Value.ToVector2(), false, true);
        SetAim(6f, 0f);
        yield return Hold(0.5f);

#if MATRIX_CHARACTERS
        if (request.characterVisual) yield return RunCharacterVisuals();
        else yield return RunCharacterCombat();
#elif MATRIX_SHOT_VISUAL
        yield return RunShotVisuals();
#elif MATRIX_STOCK_COMBAT
        yield return RunStockCombat();
#elif MATRIX_EXTERNAL_GUNS
        yield return RunExternalGuns();
#else
        phase = "weapons";
        Note("floor-ready", "layout=" + layout + " shadowEnabled=" + Read(mod, "ShadowPlayerGunsEnabled"));

        // Phase 1A: Host A cycles 10 representative weapon types, B observes its ShadowPlayer rig
        for (int i = 0; i < MatrixWeapons.Length; i++)
        {
            WeaponSpec w = MatrixWeapons[i];
            int exBefore = runtimeExceptionCount;
            int projBefore = Convert.ToInt32(ReadStatic(productType, "shadowProjectilesCreated"));
            int beamBefore = Convert.ToInt32(ReadStatic(productType, "shadowBeamsCreated"));
            ResetWindowSampling();
            yield return Barrier("w-" + w.id + "-start");

            if (role == "A")
            {
                EquipFreshTestGun(w.id);
                SetAim(7f, 0f);
                yield return Hold(0.35f);
                File.WriteAllText(Path.Combine(root, "w-" + w.id + "-armed.ok"), request.runId);
            }
            else
            {
                yield return Wait("w-" + w.id + "-armed", delegate {
                    return File.Exists(Path.Combine(root, "w-" + w.id + "-armed.ok"));
                }, 20f);
            }

            yield return Barrier("w-" + w.id + "-fire");
            BeginFrameWindow("gun-" + w.id, 1.0f);
            samplingWindow = true;
            if (role == "A")
            {
                if (w.mode == 0)
                {
                    SetTrigger(true);
                    yield return Hold(w.id == 331 ? 1.35f : 0.65f);
                    if (w.id == 331) CaptureShot("shot-disintegrator-" + role + ".png");
                    yield return Hold(w.id == 331 ? 0.45f : 0.55f);
                    ReleaseFire();
                    yield return Hold(0.30f);
                }
                else if (w.mode == 1)
                {
                    SetTrigger(true);
                    yield return Hold(2.20f);
                    ReleaseFire();
                    yield return Hold(0.55f);
                    if (w.id == 169) CaptureShot("shot-blackhole-" + role + ".png");
                    yield return Hold(0.45f);
                }
                else
                {
                    for (int shot = 0; shot < 3; shot++)
                    {
                        SetTrigger(true);
                        yield return Hold(0.18f);
                        ReleaseFire();
                        yield return Hold(0.24f);
                    }
                }
                File.WriteAllText(Path.Combine(root, "w-" + w.id + "-done.ok"), request.runId);
            }
            else
            {
                if (w.id == 331)
                {
                    yield return Hold(1.35f);
                    CaptureShot("shot-disintegrator-" + role + ".png");
                }
                else if (w.id == 169)
                {
                    yield return Hold(2.75f);
                    CaptureShot("shot-blackhole-" + role + ".png");
                }
                yield return Wait("w-" + w.id + "-done", delegate {
                    return File.Exists(Path.Combine(root, "w-" + w.id + "-done.ok"));
                }, 30f);
                yield return Hold(0.20f);
            }
            samplingWindow = false;

            int exDelta = runtimeExceptionCount - exBefore;
            int projDelta = Convert.ToInt32(ReadStatic(productType, "shadowProjectilesCreated")) - projBefore;
            int beamDelta = Convert.ToInt32(ReadStatic(productType, "shadowBeamsCreated")) - beamBefore;
            if (role == "B")
            {
                string row = "{\"id\":" + w.id + ",\"name\":\"" + w.label + "\",\"shadowEquipped\":"
                    + (windowEquippedId == (ushort)w.id ? "true" : "false")
                    + ",\"observedGunId\":" + windowEquippedId
                    + ",\"projPeak\":" + windowProjPeak
                    + ",\"beamPeak\":" + windowBeamPeak
                    + ",\"projDelta\":" + projDelta
                    + ",\"beamDelta\":" + beamDelta
                    + ",\"exceptions\":" + exDelta + "}";
                weaponReports.Add(row);
                Note("weapon-check", "B observed gun=" + w.id + " (" + w.label + ") equipped=" + windowEquippedId
                    + " projPeak=" + windowProjPeak + " beamPeak=" + windowBeamPeak
                    + " projDelta=" + projDelta + " beamDelta=" + beamDelta + " ex=" + exDelta);
            }
        }

        // Phase 1B: Client B fires Disintegrator (331) + RPG (39), Host A verifies bidirectional ShadowPlayer
        phase = "b-weapons";
        ResetWindowSampling();
        yield return Barrier("b-fire-start");
        if (role == "B")
        {
            EquipFreshTestGun(331);
            SetAim(7f, 0f);
            yield return Hold(0.35f);
            SetTrigger(true);
            yield return Hold(1.1f);
            ReleaseFire();
            yield return Hold(0.2f);
            EquipFreshTestGun(39);
            yield return Hold(0.3f);
            SetTrigger(true);
            yield return Hold(0.2f);
            ReleaseFire();
            yield return Hold(0.4f);
            File.WriteAllText(Path.Combine(root, "b-fire-done.ok"), request.runId);
        }
        else
        {
            samplingWindow = true;
            yield return Wait("b-fire-done", delegate {
                return File.Exists(Path.Combine(root, "b-fire-done.ok"));
            }, 30f);
            yield return Hold(0.2f);
            samplingWindow = false;
            Note("b-weapon-check", "A observed B shadow equipped=" + windowEquippedId
                + " projPeak=" + windowProjPeak + " beamPeak=" + windowBeamPeak);
        }

        // Phase 2: Enemy Bullet Matrix (0Hz straight bullets + script spread + Bullet King + Shadow Black Hole isolation)
        phase = "enemies";
        List<AIActor> spawned = new List<AIActor>();

        // Wave 1: Bullet Kin (mostly straight shots -> test 0Hz enemy projectiles)
        yield return RunEnemyWave("wave1-bulletkin", new string[] {
            "01972dee89fc4404a5c408d50007dad5",
            "01972dee89fc4404a5c408d50007dad5"
        }, 4.5f, false, room, center, spawned);

        // Wave 2: Red Shotgun Kin (spread patterns)
        yield return RunEnemyWave("wave2-redshotgun", new string[] {
            "128db2f0781141bcb505d8f00f9e4d47",
            "128db2f0781141bcb505d8f00f9e4d47"
        }, 4.5f, false, room, center, spawned);

        // Wave 3: Bullet King + A fires Black Hole Gun (169) + B fires Disintegrator (331) simultaneously
        yield return RunEnemyWave("wave3-bulletking-storm", new string[] {
            "ffca09398635467da3b1f4a54bcfda80"
        }, 5.5f, true, room, center, spawned);

        // Ensure players never drop dead during test
        player.healthHaver.ForceSetCurrentHealth(500f);
#endif
#endif
        yield return Barrier("done");
        yield return Hold(0.5f);
    }

    private IEnumerator RunEnemyWave(string waveName, string[] guids, float duration,
        bool stormFire, RoomHandler room, Vector2 center, List<AIActor> spawned)
    {
        yield return Barrier(waveName + "-start");
        if (player != null && player.healthHaver != null)
        {
            player.healthHaver.PreventAllDamage = true;
            player.healthHaver.IsVulnerable = false;
        }
        long hostSeqBefore = Convert.ToInt64(Read(mod, "projectileSequence"));
        long clientSnapBefore = Convert.ToInt64(Read(mod, "projectileSnapshotsReceived"));
        float bossHpBefore = 0f, bossHpAfter = 0f;

        if (role == "A")
        {
            spawned.Clear();
            Vector2[] offsets = new Vector2[] {
                new Vector2(4.0f, 1.5f),
                new Vector2(4.0f, -1.5f),
                new Vector2(4.5f, 0f)
            };
            for (int i = 0; i < guids.Length; i++)
            {
                AIActor prefab = EnemyDatabase.GetOrLoadByGuid(guids[i]);
                if (prefab == null) continue;
                Vector2 target = center + offsets[i % offsets.Length];
                IntVector2? cell = room.GetNearestAvailableCell(target, prefab.Clearance, CellTypes.FLOOR);
                IntVector2 spawnCell = cell.HasValue ? cell.Value : new IntVector2(Mathf.RoundToInt(target.x), Mathf.RoundToInt(target.y));
                AIActor actor = AIActor.Spawn(prefab, spawnCell, room, true, AIActor.AwakenAnimationType.Default, true);
                if (actor != null)
                {
                    actor.HasBeenEngaged = true;
                    actor.CanDropItems = false;
                    actor.CanDropCurrency = false;
                    if (stormFire && actor.healthHaver != null)
                    {
                        actor.healthHaver.SetHealthMaximum(2000f);
                        actor.healthHaver.ForceSetCurrentHealth(2000f);
                        bossHpBefore = actor.healthHaver.GetCurrentHealth();
                    }
                    spawned.Add(actor);
                }
            }
            if (stormFire)
            {
                EquipFreshTestGun(169);
                SetAim(-6f, 2f);
            }
        }
        else if (stormFire)
        {
            EquipFreshTestGun(331);
            SetAim(7f, 0f);
        }

        yield return Barrier(waveName + "-live");
        BeginFrameWindow(waveName, 4f);
        if (stormFire)
        {
            samplingWindow = true;
            SetTrigger(true);
            yield return Hold(2.20f);
            if (role == "A") ReleaseFire(); // launch black hole!
            yield return Hold(0.80f);
            CaptureShot("shot-boss-storm-" + role + ".png");
            if (role == "A")
            {
                SetTrigger(true);
                yield return Hold(2.20f);
                ReleaseFire();
            }
            else
            {
                yield return Hold(2.20f);
                ReleaseFire();
            }
            yield return Hold(Mathf.Max(0.5f, duration - 5.20f));
            samplingWindow = false;
        }
        else
        {
            yield return Hold(duration);
        }

        yield return Barrier(waveName + "-measure");
        long hostSeqAfter = Convert.ToInt64(Read(mod, "projectileSequence"));
        long clientSnapAfter = Convert.ToInt64(Read(mod, "projectileSnapshotsReceived"));

        if (role == "A")
        {
            for (int i = 0; i < spawned.Count; i++)
            {
                AIActor a = spawned[i];
                if (a != null && a.healthHaver != null)
                {
                    if (stormFire) bossHpAfter = a.healthHaver.GetCurrentHealth();
                    if (!a.healthHaver.IsBoss)
                    {
                        a.EraseFromExistence(true);
                    }
                    else
                    {
                        if (room != null) room.DeregisterEnemy(a, true);
                        StaticReferenceManager.AllEnemies.Remove(a);
                        UnityEngine.Object.Destroy(a.gameObject);
                    }
                }
            }
            spawned.Clear();
            StaticReferenceManager.DestroyAllProjectiles();
        }
        yield return Hold(0.5f);

        string report = "{\"wave\":\"" + waveName + "\",\"hostSeqDelta\":" + (hostSeqAfter - hostSeqBefore)
            + ",\"clientSnapDelta\":" + (clientSnapAfter - clientSnapBefore)
            + ",\"bossHpBefore\":" + bossHpBefore.ToString("F1", CultureInfo.InvariantCulture)
            + ",\"bossHpAfter\":" + bossHpAfter.ToString("F1", CultureInfo.InvariantCulture) + "}";
        enemyReports.Add(report);
        Note("enemy-wave", report);
    }

    private void SampleShadowState()
    {
        try
        {
            object peersObj = Read(mod, "shadowPeers");
            IDictionary dict = peersObj as IDictionary;
            if (dict != null)
            {
                if (dict.Count > shadowPeersPeak) shadowPeersPeak = dict.Count;
                foreach (object rig in dict.Values)
                {
                    if (rig == null) continue;
                    ushort g = Convert.ToUInt16(Read(rig, "activeGunId"));
                    if (g != 0) windowEquippedId = g;
                }
            }
            int projs = CountSet(ReadStatic(productType, "shadowProjectiles"));
            int beams = CountSet(ReadStatic(productType, "shadowBeams"));
            if (projs > shadowProjPeak) shadowProjPeak = projs;
            if (beams > shadowBeamPeak) shadowBeamPeak = beams;
            if (projs > windowProjPeak) windowProjPeak = projs;
            if (beams > windowBeamPeak) windowBeamPeak = beams;
        }
        catch { }
    }

    private void ResetWindowSampling()
    {
        windowProjPeak = 0;
        windowBeamPeak = 0;
        windowEquippedId = 0;
    }

    private static int CountSet(object obj)
    {
        if (obj == null) return 0;
        PropertyInfo prop = obj.GetType().GetProperty("Count");
        return prop != null ? Convert.ToInt32(prop.GetValue(obj, null)) : 0;
    }

    private void EquipFreshTestGun(int id)
    {
        while (player.inventory.AllGuns.Count > 1)
            player.inventory.DestroyCurrentGun();
        Gun prefab = PickupObjectDatabase.GetById(id) as Gun;
        Require(prefab != null, "Gun prefab missing: " + id);
        Gun added = player.inventory.AddGunToInventory(prefab, true);
        Require(added != null, "Failed to add gun " + id);
        int from = player.inventory.AllGuns.IndexOf(player.inventory.CurrentGun);
        int to = player.inventory.AllGuns.IndexOf(added);
        if (to != from && to >= 0) player.inventory.ChangeGun(to - from);
        added.LocalInfiniteAmmo = true;
        added.ammo = Mathf.Max(added.ammo, 500);
    }

    private void CaptureShot(string filename)
    {
        try
        {
            string path = Path.Combine(output, filename);
            ScreenCapture.CaptureScreenshot(path);
            Note("screenshot", filename);
        }
        catch (Exception e) { Note("screenshot-err", e.Message); }
    }

    private void SetTrigger(bool held)
    {
        previousHeld = forceHeld; forceHeld = held;
        player.forceFire = held;
        player.forceFireDown = held && !previousHeld;
        player.forceFireUp = !held && previousHeld;
    }

    private void ReleaseFire() { if (player != null) SetTrigger(false); }

    private void SetAim(float x, float y)
    {
        if (player != null) player.forceAimPoint = player.CenterPosition + new Vector2(x, y);
    }

    private void BeginFrameWindow(string label, float seconds)
    {
        activeWindow = new FrameWindow { label = label, seconds = seconds, first = frameTimesMs.Count };
        frameWindows.Add(activeWindow);
        lastFrameTick = 0;
        windowEndTick = System.Diagnostics.Stopwatch.GetTimestamp() + (long)(seconds * System.Diagnostics.Stopwatch.Frequency);
    }

    private static float Percentile(List<float> sorted, int percent)
    {
        return sorted.Count == 0 ? 0f : sorted[(sorted.Count * percent + 99) / 100 - 1]; // nearest rank
    }

    private void WriteSummary(string status, string error)
    {
        List<float> sorted = new List<float>(frameTimesMs);
        sorted.Sort();
        float p50 = Percentile(sorted, 50), p95 = Percentile(sorted, 95), fmax = sorted.Count == 0 ? 0 : sorted[sorted.Count - 1];
        StringBuilder windows = new StringBuilder();
        foreach (FrameWindow w in frameWindows)
        {
            sorted = frameTimesMs.GetRange(w.first, w.count);
            sorted.Sort();
            w.p50Ms = Percentile(sorted, 50);
            w.p95Ms = Percentile(sorted, 95);
            if (windows.Length > 0) windows.Append(", ");
            windows.Append(JsonUtility.ToJson(w));
        }

        StringBuilder sb = new StringBuilder();
        sb.Append("{\n");
        sb.Append("  \"status\": \"").Append(status).Append("\",\n");
        sb.Append("  \"role\": \"").Append(role).Append("\",\n");
        sb.Append("  \"error\": \"").Append(EscapeJson(error)).Append("\",\n");
        sb.Append("  \"frameWindows\": [").Append(windows).Append("],\n");
        sb.Append("  \"frameCount\": ").Append(frameTimesMs.Count).Append(",\n");
        sb.Append("  \"frameP50Ms\": ").Append(p50.ToString("F2", CultureInfo.InvariantCulture)).Append(",\n");
        sb.Append("  \"frameP95Ms\": ").Append(p95.ToString("F2", CultureInfo.InvariantCulture)).Append(",\n");
        sb.Append("  \"frameMaxMs\": ").Append(fmax.ToString("F2", CultureInfo.InvariantCulture)).Append(",\n");
        sb.Append("  \"shadowPeersPeak\": ").Append(shadowPeersPeak).Append(",\n");
        sb.Append("  \"shadowProjPeak\": ").Append(shadowProjPeak).Append(",\n");
        sb.Append("  \"shadowBeamPeak\": ").Append(shadowBeamPeak).Append(",\n");
        sb.Append("  \"playerShotFramesSent\": ").Append(SafeReadLong("playerShotFramesSent")).Append(",\n");
        sb.Append("  \"playerShotSnapshotsReceived\": ").Append(SafeReadLong("playerShotSnapshotsReceived")).Append(",\n");
        sb.Append("  \"playerMeshSequence\": ").Append(SafeReadLong("playerMeshSequence")).Append(",\n");
        sb.Append("  \"meshChunksSent\": ").Append(SafeReadLong("meshChunksSent")).Append(",\n");
        sb.Append("  \"projectileSequence\": ").Append(SafeReadLong("projectileSequence")).Append(",\n");
        sb.Append("  \"projectileSnapshotsReceived\": ").Append(SafeReadLong("projectileSnapshotsReceived")).Append(",\n");
        sb.Append("  \"runtimeExceptionCount\": ").Append(runtimeExceptionCount).Append(",\n");
        sb.Append("  \"runtimeExceptions\": [");
        for (int i = 0; i < runtimeExceptions.Count; i++)
        {
            if (i > 0) sb.Append(", ");
            sb.Append("\"").Append(EscapeJson(runtimeExceptions[i])).Append("\"");
        }
        sb.Append("],\n  \"weapons\": [");
        for (int i = 0; i < weaponReports.Count; i++)
        {
            if (i > 0) sb.Append(", ");
            sb.Append(weaponReports[i]);
        }
        sb.Append("],\n  \"enemies\": [");
        for (int i = 0; i < enemyReports.Count; i++)
        {
            if (i > 0) sb.Append(", ");
            sb.Append(enemyReports[i]);
        }
        sb.Append("]\n}\n");
        File.WriteAllText(Path.Combine(output, "summary.json"), sb.ToString());
    }

    private long SafeReadLong(string name)
    {
        try { return Convert.ToInt64(Read(mod, name)); }
        catch { return -1L; }
    }

    private static string EscapeJson(string s)
    {
        if (String.IsNullOrEmpty(s)) return "";
        return Clean(s).Replace("\\", "\\\\").Replace("\"", "\\\"");
    }

    private void Finish(string status, string error)
    {
        if (finished) return;
        finished = true;
        samplingWindow = false;
        activeWindow = null;
        try { ReleaseFire(); } catch { }
        try { WriteSummary(status, error); } catch { }
        Note("finish", status + " " + Clean(error));
        if (status == "ERROR")
            File.WriteAllText(Path.Combine(output, "fixture-error.txt"), error ?? "ERROR");
        File.WriteAllText(Path.Combine(output, "done.txt"), status);
        if (eventWriter != null) { eventWriter.Dispose(); eventWriter = null; }
        Application.Quit();
    }

    private IEnumerator Hold(float seconds)
    {
        float until = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < until)
        {
            if (finished) yield break;
            yield return null;
        }
    }

    private IEnumerator Wait(string label, Func<bool> ready, float seconds)
    {
        float deadline = Time.realtimeSinceStartup + seconds;
        while (!ready())
        {
            foreach (string peer in new string[] { "A", "B" })
                if (File.Exists(Path.Combine(Path.Combine(root, peer), "fixture-error.txt")))
                    throw new InvalidOperationException("Peer failed: " + peer);
            if (Time.realtimeSinceStartup >= deadline) throw new TimeoutException("Timeout waiting for: " + label);
            yield return null;
        }
        Note("ready", label);
    }

    private IEnumerator Barrier(string name)
    {
        File.WriteAllText(Path.Combine(root, role + "-" + name + ".ok"), request.runId);
        yield return Wait("barrier " + name, delegate {
            foreach (string peer in new string[] { "A", "B" })
            {
                string path = Path.Combine(root, peer + "-" + name + ".ok");
                if (!File.Exists(path) || ReadShared(path) != request.runId) return false;
            }
            return true;
        }, 60f);
    }

    private static string ReadShared(string path)
    {
        for (int attempt = 1; attempt <= 20; attempt++)
        {
            try
            {
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (StreamReader reader = new StreamReader(stream))
                    return reader.ReadToEnd();
            }
            catch (IOException)
            {
                if (attempt == 20) break;
                System.Threading.Thread.Sleep(25);
            }
        }
        throw new IOException("ReadShared failed: " + path);
    }

    private void Note(string kind, string detail)
    {
        if (eventWriter == null || eventRows >= 50000) return;
        eventWriter.WriteLine(DateTime.UtcNow.Ticks + "\t" + Time.frameCount + "\t"
            + Time.realtimeSinceStartup.ToString("F6", CultureInfo.InvariantCulture) + "\t"
            + role + "\t" + Clean(phase) + "\t" + Clean(kind) + "\t" + Clean(detail));
        eventRows++;
    }

    private static string Clean(string text)
    { return (text ?? "").Replace("\t", " ").Replace("\r", " ").Replace("\n", " "); }

    private static void Require(bool cond, string msg)
    { if (!cond) throw new InvalidOperationException(msg); }

    private static object Read(object target, string name)
    {
        Require(target != null, "Read target missing: " + name);
        FieldInfo field = AccessTools.Field(target.GetType(), name);
        if (field != null) return field.GetValue(target);
        PropertyInfo prop = AccessTools.Property(target.GetType(), name);
        if (prop != null) return prop.GetValue(target, null);
        throw new MissingMemberException(target.GetType().FullName, name);
    }

    private static object ReadStatic(Type type, string name)
    {
        FieldInfo field = AccessTools.Field(type, name);
        if (field != null) return field.GetValue(null);
        PropertyInfo prop = AccessTools.Property(type, name);
        if (prop != null) return prop.GetValue(null, null);
        throw new MissingMemberException(type.FullName, name);
    }

    private static object Invoke(object target, string name, params object[] args)
    {
        Require(target != null, "Call target missing: " + name);
        MethodInfo match = null;
        foreach (MethodInfo method in target.GetType().GetMethods(BindingFlags.Instance
            | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (method.Name != name) continue;
            ParameterInfo[] parameters = method.GetParameters();
            if (parameters.Length != args.Length) continue;
            bool valid = true;
            for (int i = 0; i < args.Length; i++)
                if (args[i] != null && !parameters[i].ParameterType.IsInstanceOfType(args[i])) valid = false;
            if (!valid) continue;
            match = method;
            break;
        }
        if (match == null) throw new MissingMethodException(target.GetType().FullName, name);
        return match.Invoke(target, args);
    }

    private static object InvokeStatic(string typeName, string name, params object[] args)
    {
        Type type = AccessTools.TypeByName(typeName);
        Require(type != null, "Call type missing: " + typeName);
        MethodInfo match = null;
        foreach (MethodInfo method in type.GetMethods(BindingFlags.Static
            | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (method.Name != name) continue;
            ParameterInfo[] parameters = method.GetParameters();
            if (parameters.Length != args.Length) continue;
            bool valid = true;
            for (int i = 0; i < args.Length; i++)
                if (args[i] != null && !parameters[i].ParameterType.IsInstanceOfType(args[i])) valid = false;
            if (!valid) continue;
            match = method;
            break;
        }
        if (match == null) throw new MissingMethodException(type.FullName, name);
        return match.Invoke(null, args);
    }

    private static string Arg(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++) if (args[i] == name) return args[i + 1];
        return null;
    }
}
