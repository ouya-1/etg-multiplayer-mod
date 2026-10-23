using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using UnityEngine;

[Serializable]
public sealed class GunFixtureRequest
{
    public int schema = 1, issue, gunId, seed = 17317, frameRate = 60;
    public string caseId, variant = "default", ownerRole = "A", observation = "functional", cameraView = "room";
    public string runId, candidateSha256, fixtureSha256, resourceSha256, enemyGuid;
    public float health = 100f, seconds = 2f;
}

[Serializable]
public sealed class GunFixtureResult
{
    public int schema = 1, issue, gunId, frameRows, eventRows, observationDrops;
    public string caseId, variant, role, ownerRole, status, error, runId;
    public string candidateSha256, fixtureSha256, observation, room, cameraView, cameraPostFx;
    public float cameraZoom, cameraViewWidth, cameraViewHeight, cameraRectWidth, cameraRectHeight;
    public int cameraMacroWidth, cameraMacroHeight, cameraAppliedFrames, cameraDeniedFrames;
    public bool cameraCornersInside, cameraBlackBars;
    public bool nativeUnityExecution, inputRestored, collisionAndDamageUnmodified;
    public bool productAcceptance;
    public float diagnosticHealth, sampleSeconds;
    public string[] uncovered;
}

// This plugin is loaded only from a runner-owned BepInEx tree. It never deploys itself.
[BepInPlugin("com.local.etg.gunsyncfixture", "Gun Sync Fixture", "1.0.0")]
[BepInDependency("com.local.etg.multiplayer")]
public sealed partial class GunSyncFixture : BaseUnityPlugin
{
    private const string HarmonyOwner = "com.local.etg.gunsyncfixture";
    private static GunSyncFixture instance;
    private GunFixtureRequest request;
    private PlayerController player;
    private Gun gun;
    private object mod;
    private Type productType;
    private string root, output, role, phase = "startup";
    private Harmony harmony;
    private bool active, finished, inputRestored, forceHeld, previousHeld;
    private float sampleStarted, nextHeartbeat, oldMaximum, oldHealth;
    private Vector2? oldAim;
    private bool oldFire, oldDown, oldUp;
    private readonly List<string> uncovered = new List<string>();
    private readonly List<UnityEngine.Object> ownedObjects = new List<UnityEngine.Object>();
    private readonly List<Action> restorers = new List<Action>();
    private StreamWriter eventWriter;
    private int eventRows, observationDrops;

    private void Awake()
    {
        instance = this;
        root = Arg("-etgm-gun-root");
        role = Arg("-etgm-tag");
        if (String.IsNullOrEmpty(root) || (role != "A" && role != "B"))
        { enabled = false; return; }
        root = Path.GetFullPath(root);
        output = Path.GetFullPath(Path.Combine(Paths.BepInExRootPath, ".."));
        if (!String.Equals(output, Path.Combine(root, role), StringComparison.OrdinalIgnoreCase)
            || !File.Exists(Path.Combine(output, "generation-probe-owned.txt")))
            throw new InvalidOperationException("Gun fixture requires its own runtime tree.");
        request = JsonUtility.FromJson<GunFixtureRequest>(File.ReadAllText(Path.Combine(root, "request.json")));
        if (request == null || request.schema != 1 || String.IsNullOrEmpty(request.runId)
            || (request.ownerRole != "A" && request.ownerRole != "B"))
            throw new InvalidOperationException("Invalid gun fixture request.");
        eventWriter = new StreamWriter(Path.Combine(output, "gun-events.tsv"));
        eventWriter.WriteLine("utcTicks\tframe\tseconds\trole\tphase\tkind\tdetail");
        eventWriter.AutoFlush = true;
        Application.runInBackground = true;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = request.frameRate;
        Foyer.DoIntroSequence = false;
        SaveManager.PreventMidgameSaveDeletionOnExit = true;
        harmony = new Harmony(HarmonyOwner);
        harmony.Patch(AccessTools.Method(typeof(PlayerController), "Update"),
            postfix: new HarmonyMethod(typeof(GunSyncFixture), "ConsumeInput"));
        Require(File.Exists(Path.Combine(output, "save-preloader.txt"))
            && File.Exists(Path.Combine(output, "platform-preloader.txt")),
            "Early save/platform redirects were not loaded.");
        Require(String.Equals(Path.GetFullPath(SaveManager.SavePath), Path.Combine(output, "save"),
            StringComparison.OrdinalIgnoreCase), "SaveManager path is not the fixture path.");
        ProbePlatformIsolation.Install(typeof(Steamworks.SteamUserStats).Assembly);
        ProbePlatformIsolation.Record(output);
        InstallObservers();
        InstallGunSyncRoomCamera(harmony);
        Note("fixture", "controlled resource construction; native storage isolation is not claimed");
    }

    private IEnumerator Start()
    {
        if (!enabled) yield break;
        var stack = new Stack<IEnumerator>();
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
                while (stack.Count != 0)
                {
                    IDisposable disposable = stack.Pop() as IDisposable;
                    if (disposable != null) try { disposable.Dispose(); } catch (Exception) { }
                }
                Finish("FIXTURE_ERROR", failure.ToString());
                yield break;
            }
            yield return next;
        }
        Finish(uncovered.Count == 0 ? "OBSERVED_REVIEW_REQUIRED" : "OBSERVED_PARTIAL", null);
    }

    private IEnumerator Run()
    {
        productType = AccessTools.TypeByName("EtgMultiplayer.EtgMultiplayerPlugin");
        Require(productType != null, "Product type missing.");
        yield return Wait("product instance", delegate {
            mod = ReadStatic(productType, "Instance");
            return mod != null;
        }, 30f);
        yield return Wait("native main menu", delegate {
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            return menu != null && GameManager.HasInstance && !GameManager.Instance.IsLoadingLevel
                && Convert.ToBoolean(Read(menu, "Initialized"));
        }, 70f);
        Invoke(UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>(), "NewGameInternal");
        yield return Wait("native character selector", delegate {
            return Foyer.Instance != null && Foyer.Instance.CurrentSelectedCharacterFlag != null;
        }, 40f);
        FoyerCharacterSelectFlag selected = null;
        foreach (FoyerCharacterSelectFlag flag in UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>())
            if (flag.CharacterPrefabPath == "PlayerRogue" && !flag.IsAlternateCostume && flag.CanBeSelected())
            { selected = flag; break; }
        Require(selected != null, "Native character is not selectable.");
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
        Require(door != null && door.specRigidbody != null, "Native party entrance missing.");
        GameManager.Instance.PrimaryPlayer.WarpToPoint(door.specRigidbody.UnitCenter
            + Vector2.down * 1.5f + Vector2.right * (role == "A" ? -0.3f : 0.3f), false, true);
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
        Require(!player.healthHaver.PreventAllDamage, "Damage must remain enabled.");
        oldMaximum = player.healthHaver.GetMaxHealth();
        oldHealth = player.healthHaver.GetCurrentHealth();
        oldAim = player.forceAimPoint;
        oldFire = player.forceFire; oldDown = player.forceFireDown; oldUp = player.forceFireUp;
        player.healthHaver.SetHealthMaximum(request.health);
        player.healthHaver.ForceSetCurrentHealth(request.health);
        SetAim(6f, 0f);
        Note("diagnostic-health", request.health.ToString(CultureInfo.InvariantCulture)
            + "; this run only; damage/collision/authority unchanged");
        yield return Barrier("floor");
        string layout = Convert.ToUInt32(Invoke(mod, "LocalLayoutHash")).ToString("X8");
        File.WriteAllText(Path.Combine(root, role + "-layout.txt"), layout);
        yield return Barrier("layout");
        Require(File.ReadAllText(Path.Combine(root, "A-layout.txt"))
            == File.ReadAllText(Path.Combine(root, "B-layout.txt")), "Peer layouts differ.");
        if (role == request.ownerRole && request.caseId != "gun-sync/enemy-gun-events")
        {
            gun = GiveGun(request.gunId, true);
            Note("gun-equipped", gun.PickupObjectId + "/" + gun.name);
        }
        yield return Hold(1f);
        yield return Barrier("equipped");
        yield return PrepareActionWorld();
        active = true;
        sampleStarted = Time.realtimeSinceStartup;
        phase = "case";
        if (role == request.ownerRole)
        {
            yield return RunActions();
            ReleaseFire();
            yield return null;
            File.WriteAllText(Path.Combine(root, "actions-complete.txt"), request.runId);
        }
        else
        {
            yield return Wait("owner actions", delegate {
                return File.Exists(Path.Combine(root, "actions-complete.txt"))
                    && File.ReadAllText(Path.Combine(root, "actions-complete.txt")) == request.runId;
            }, 300f);
        }
        phase = "retirement";
        yield return Hold(3f);
        yield return Barrier("observed");
        active = false;
    }

    private void LateUpdate()
    {
        if (request == null || finished) return;
        try
        {
            if (active) SampleObservers();
            if (Time.realtimeSinceStartup >= nextHeartbeat)
            {
                File.WriteAllText(Path.Combine(output, "frame-heartbeat.txt"), Time.frameCount.ToString());
                nextHeartbeat = Time.realtimeSinceStartup + 1f;
            }
        }
        catch (Exception error) { Finish("FIXTURE_ERROR", error.ToString()); }
    }

    public static void ConsumeInput(PlayerController __instance)
    {
        if (instance == null || !instance.active || __instance != instance.player) return;
        __instance.forceFireDown = false;
        __instance.forceFireUp = false;
    }

    private IEnumerator FireFor(float seconds)
    {
        SetTrigger(true);
        yield return Hold(Mathf.Max(0.05f, seconds));
        ReleaseFire();
        yield return null;
    }

    private void SetTrigger(bool held)
    {
        Require(player != null, "Player missing.");
        previousHeld = forceHeld; forceHeld = held;
        player.forceFire = held;
        player.forceFireDown = held && !previousHeld;
        player.forceFireUp = !held && previousHeld;
        Note("input-fire", held ? "press" : "release");
    }

    private void ReleaseFire() { if (player != null) SetTrigger(false); }

    private void SetAim(float x, float y)
    {
        Require(player != null, "Player missing.");
        player.forceAimPoint = player.CenterPosition + new Vector2(x, y);
        Note("input-aim", x.ToString(CultureInfo.InvariantCulture) + "," + y.ToString(CultureInfo.InvariantCulture));
    }

    private Gun GiveGun(int id, bool equip)
    {
        Gun prefab = PickupObjectDatabase.GetById(id) as Gun;
        Require(prefab != null, "Gun resource missing: " + id);
        // 原版 AddGunToInventory(gun, makeActive) 的第二个参数就是“设为当前枪”。
        // 这里以前固定传 true：非 equip 的靶枪 grant 会悄悄把 CurrentGun 切走，
        // 后续 TapAction 的“当前枪==动作枪”前置就会假失败（多靶枪用例必现）。
        // 输入构造只允许 equip 请求切枪，非 equip 必须保持当前枪不变。
        Gun result = player.inventory.AddGunToInventory(prefab, equip);
        Require(result != null, "Native inventory did not add gun " + id);
        if (equip) Equip(result);
        Note("fixture-give", id + "/equip=" + (equip ? 1 : 0) + "/current="
            + (player.CurrentGun != null ? player.CurrentGun.PickupObjectId : -1)
            + "; constructed resource, not natural acquisition");
        return result;
    }

    private void Equip(Gun target)
    {
        Require(target != null, "Cannot equip a null gun.");
        int from = player.inventory.AllGuns.IndexOf(player.inventory.CurrentGun);
        int to = player.inventory.AllGuns.IndexOf(target);
        Require(to >= 0, "Gun is not in the native inventory.");
        player.inventory.ChangeGun(to - from);
        Require(player.inventory.CurrentGun == target, "Native gun switch was refused.");
        gun = target;
        Note("input-equip", target.PickupObjectId.ToString());
    }

    private IEnumerator SwitchAwayAndBack()
    {
        Gun original = gun;
        ReleaseFire();
        GiveGun(original.PickupObjectId == 15 ? 38 : 15, true);
        yield return Hold(1f);
        Equip(original);
        yield return Hold(1f);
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
                    throw new InvalidOperationException("Peer fixture failed: " + peer);
            if (Time.realtimeSinceStartup >= deadline) throw new TimeoutException(label);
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
                if (!File.Exists(path)) return false;
                if (ReadShared(path) != request.runId) return false;
            }
            return true;
        }, 60f);
    }

    // tests/GunSyncFixture.cs:344 Barrier: the peer process writes the .ok file, so a
    // transient sharing violation is retried 20 x 25 ms (<=500 ms) and then surfaces
    // as IOException -> Run() catch -> FIXTURE_ERROR; it never returns a silent false.
    private static string ReadShared(string path)
    {
        for (int attempt = 1; attempt <= 20; attempt++)
        {
            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var reader = new StreamReader(stream))
                    return reader.ReadToEnd();
            }
            catch (IOException)
            {
                if (attempt == 20) break;
                System.Threading.Thread.Sleep(25);
            }
        }
        throw new IOException("Barrier shared read failed after 20 attempts: " + path);
    }

    private void Note(string kind, string detail)
    {
        if (eventWriter == null) return;
        if (eventRows >= 50000) { observationDrops++; return; }
        eventWriter.WriteLine(DateTime.UtcNow.Ticks + "\t" + Time.frameCount + "\t"
            + Time.realtimeSinceStartup.ToString("F6", CultureInfo.InvariantCulture) + "\t"
            + role + "\t" + Clean(phase) + "\t" + Clean(kind) + "\t" + Clean(detail));
        eventRows++;
    }

    private static string Clean(string text)
    { return (text ?? "").Replace("\t", " ").Replace("\r", " ").Replace("\n", " "); }

    private void Uncovered(string text)
    {
        if (!uncovered.Contains(text)) uncovered.Add(text);
        Note("uncovered", text);
    }

    private static void Require(bool condition, string text)
    { if (!condition) throw new InvalidOperationException(text); }

    private static object Read(object target, string name)
    {
        Require(target != null, "Read target missing: " + name);
        FieldInfo field = AccessTools.Field(target.GetType(), name);
        if (field != null) return field.GetValue(target);
        PropertyInfo property = AccessTools.Property(target.GetType(), name);
        if (property != null) return property.GetValue(target, null);
        throw new MissingMemberException(target.GetType().FullName, name);
    }

    private static object ReadStatic(Type type, string name)
    {
        FieldInfo field = AccessTools.Field(type, name);
        if (field != null) return field.GetValue(null);
        PropertyInfo property = AccessTools.Property(type, name);
        if (property != null) return property.GetValue(null, null);
        throw new MissingMemberException(type.FullName, name);
    }

    private static void Write(object target, string name, object value)
    {
        Require(target != null, "Write target missing: " + name);
        FieldInfo field = AccessTools.Field(target.GetType(), name);
        if (field != null) { field.SetValue(target, value); return; }
        PropertyInfo property = AccessTools.Property(target.GetType(), name);
        if (property != null) { property.SetValue(target, value, null); return; }
        throw new MissingMemberException(target.GetType().FullName, name);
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
            if (match != null) throw new AmbiguousMatchException(target.GetType().Name + "." + name);
            match = method;
        }
        if (match == null) throw new MissingMethodException(target.GetType().Name, name);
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
            if (match != null) throw new AmbiguousMatchException(type.Name + "." + name);
            match = method;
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

    private void Finish(string status, string error)
    {
        if (finished || request == null) return;
        finished = true; active = false;
        try
        {
            for (int i = restorers.Count - 1; i >= 0; i--) restorers[i]();
            if (player != null)
            {
                player.forceFire = oldFire; player.forceFireDown = oldDown; player.forceFireUp = oldUp;
                player.forceAimPoint = oldAim;
                if (oldMaximum > 0f)
                {
                    player.healthHaver.SetHealthMaximum(oldMaximum);
                    if (!player.healthHaver.IsDead)
                        player.healthHaver.ForceSetCurrentHealth(Mathf.Min(oldHealth, oldMaximum));
                }
            }
            inputRestored = true;
            FinishGunSyncRoomCamera();
            if (harmony != null) harmony.UnpatchSelf();
            foreach (UnityEngine.Object item in ownedObjects) if (item != null) UnityEngine.Object.Destroy(item);
        }
        catch (Exception cleanup)
        { status = "FIXTURE_ERROR"; error = (error ?? "") + "\ncleanup: " + cleanup; }
        try { CloseObservers(); } catch (Exception close)
        { status = "FIXTURE_ERROR"; error = (error ?? "") + "\nobservers: " + close; }
        if (observationDrops > 0) { status = "FIXTURE_ERROR"; error = (error ?? "") + "\nobservation overflow"; }
        GunFixtureResult result = new GunFixtureResult {
            issue = request.issue, gunId = request.gunId, caseId = request.caseId, variant = request.variant,
            role = role, ownerRole = request.ownerRole, status = status, error = error, runId = request.runId,
            candidateSha256 = request.candidateSha256, fixtureSha256 = request.fixtureSha256,
            nativeUnityExecution = true, productAcceptance = false, inputRestored = inputRestored,
            collisionAndDamageUnmodified = true, diagnosticHealth = request.health,
            observation = request.observation, eventRows = eventRows, frameRows = frameRows,
            observationDrops = observationDrops, uncovered = uncovered.ToArray(),
            room = player != null && player.CurrentRoom != null ? player.CurrentRoom.GetRoomName() : null,
            cameraView = request.cameraView, cameraZoom = gunSyncCameraZoom,
            cameraViewWidth = gunSyncCameraViewWidth, cameraViewHeight = gunSyncCameraViewHeight,
            cameraRectWidth = gunSyncCameraRectWidth, cameraRectHeight = gunSyncCameraRectHeight,
            cameraMacroWidth = gunSyncCameraMacroWidth, cameraMacroHeight = gunSyncCameraMacroHeight,
            cameraAppliedFrames = gunSyncCameraAppliedFrames, cameraDeniedFrames = gunSyncCameraDeniedFrames,
            cameraCornersInside = gunSyncCameraCornersInside, cameraBlackBars = gunSyncCameraBlackBars,
            cameraPostFx = String.IsNullOrEmpty(gunSyncCameraPostFx) ? "unavailable" : gunSyncCameraPostFx,
            sampleSeconds = sampleStarted > 0f ? Time.realtimeSinceStartup - sampleStarted : 0f
        };
        Note("result", status + " " + error);
        if (eventWriter != null) { eventWriter.Dispose(); eventWriter = null; }
        File.WriteAllText(Path.Combine(output, "gun-result.json"), JsonUtility.ToJson(result, true));
        if (status == "FIXTURE_ERROR") File.WriteAllText(Path.Combine(output, "fixture-error.txt"), error ?? status);
        File.WriteAllText(Path.Combine(output, "done.txt"), status);
        Application.Quit();
    }
}
