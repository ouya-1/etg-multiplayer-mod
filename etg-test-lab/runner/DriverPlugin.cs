using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using BepInEx;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

[BepInPlugin("etg.testlab.driver", "ETG Test Lab Driver", "0.1.0")]
[BepInDependency("com.local.etg.multiplayer", BepInDependency.DependencyFlags.HardDependency)]
public sealed class EtgLabDriver : BaseUnityPlugin
{
    const BindingFlags Instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    const BindingFlags Static = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
    static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
    static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    readonly Stopwatch watch = Stopwatch.StartNew();
    string role, scenario, output, shared, events, state, key;
    int seed, timeout, step, barrelId;
    double dwell, lastMotion;
    bool finished, moved, ready, quitSent;
    KickableObject barrel;
    MinorBreakable barrelMinor;
    HealthHaver bullatHealth;
    int localObjectId;
    double bullatStart, suicideAt = -1;
    bool boundBreak;
    string pendingEnd;
    Vector2 barrelAt, lastAt;
    PlayerController walking;

    static string Env(string name) { return Environment.GetEnvironmentVariable("ETG_LAB_" + name); }
    static string Quote(string value)
    {
        if (value == null) return "null";
        StringBuilder b = new StringBuilder("\"");
        foreach (char c in value)
        {
            if (c == '\\' || c == '"') b.Append('\\').Append(c);
            else if (c < 32) b.Append("\\u").Append(((int)c).ToString("x4", Invariant));
            else b.Append(c);
        }
        return b.Append('"').ToString();
    }
    static object Member(object obj, string name)
    {
        Type type = obj.GetType();
        FieldInfo field = type.GetField(name, Instance);
        if (field != null) return field.GetValue(obj);
        PropertyInfo property = type.GetProperty(name, Instance);
        if (property != null) return property.GetValue(obj, null);
        throw new MissingMemberException(type.FullName, name);
    }
    static void Put(string path, string content)
    {
        string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllText(tmp, content, Utf8);
        if (File.Exists(path)) File.Replace(tmp, path, null);
        else File.Move(tmp, path);
    }
    int Floor()
    {
        EtgMultiplayerPlugin mod = EtgMultiplayerPlugin.Instance;
        return mod == null ? 0 : (int)Member(mod, role == "host" ? "hostFloorCounter" : "myFloor");
    }
    void Mark(string stage, string detail)
    {
        FlushProbe();
        GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
        PlayerController player = gm == null ? null : gm.PrimaryPlayer;
        string room = player == null || player.CurrentRoom == null ? null : player.CurrentRoom.GetRoomName();
        string payload = "{\"stage\":" + Quote(stage) + ",\"detail\":" + Quote(detail) + "}";
        lock (key)
        {
            object previous = AppDomain.CurrentDomain.GetData(key + ":seq");
            long seq = previous == null ? 1L : (long)previous + 1L;
            double ticks = Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
            File.AppendAllText(events, "{\"role\":" + Quote(role) + ",\"seq\":" + seq.ToString(Invariant)
                + ",\"tMonoMs\":" + ticks.ToString("F3", Invariant) + ",\"frame\":" + Time.frameCount
                + ",\"floor\":" + Floor() + ",\"room\":" + Quote(room)
                + ",\"type\":\"driver_milestone\",\"payload\":" + payload + "}\n", Utf8);
            AppDomain.CurrentDomain.SetData(key + ":seq", seq);
        }
        Put(state, "{\"role\":" + Quote(role) + ",\"stage\":" + Quote(stage) + ",\"detail\":" + Quote(detail)
            + ",\"ready\":" + (ready ? "true" : "false") + "}");
    }
    string OutputFile(string value, string fallback)
    {
        string full = Path.GetFullPath(String.IsNullOrEmpty(value) ? Path.Combine(output, fallback) : value);
        if (!String.Equals(Path.GetDirectoryName(full), output, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Output file escapes the owned role directory.");
        return full;
    }
    static string CheckedPath(string path)
    {
        string full = Path.GetFullPath(path).TrimEnd('\\', '/');
        foreach (string part in full.ToLowerInvariant().Split('\\', '/'))
            if (part == ".codex" || part == "steam" || part == "steamapps" || part == "userdata" || part == "steamcloud")
                throw new InvalidOperationException("Forbidden Steam or .codex path.");
        return full;
    }
    static void RequirePath(string actual, string expected)
    {
        string path = CheckedPath(actual);
        if (!String.Equals(path, expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Target escapes isolated runtime: " + path);
        for (string p = path; !String.IsNullOrEmpty(p); p = Path.GetDirectoryName(p))
            if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Unsafe redirected target.");
    }
    static void FlushProbe()
    {
        Type probe = AccessTools.TypeByName("RuntimeDiffProbe");
        MethodInfo flush = probe == null ? null : probe.GetMethod("FlushNow", Static);
        if (flush != null) flush.Invoke(null, null);
    }
    static bool IsRunId(string value)
    {
        if (value == null || value.Length != 32) return false;
        foreach (char c in value)
            if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F')))
                return false;
        return true;
    }
    void Awake()
    {
        try
        {
            role = Env("ROLE"); scenario = Env("SCENARIO");
            string run = Env("RUN_ID");
            if ((role != "host" && role != "client") || !IsRunId(run)
                || Array.IndexOf(new string[] { "foyer", "kickable", "quarantine", "drill", "bullat", "gun_sweep", "synergy_sweep", "item_sweep", "enemy_sweep", "pickup_sweep" }, scenario) < 0)
                throw new InvalidOperationException("Invalid role/run/scenario.");
            shared = CheckedPath(Path.Combine(Environment.GetEnvironmentVariable("TEMP"), "etg-test-lab-" + run.ToLowerInvariant()));
            output = Path.Combine(shared, role);
            RequirePath(Env("OUT_DIR"), output);
            RequirePath(File.ReadAllText(Path.Combine(shared, "lab-owned.txt")), shared);
            RequirePath(File.ReadAllText(Path.Combine(output, "generation-probe-owned.txt")), shared);
            events = OutputFile(Env("EVENTS_FILE"), "events.ndjson");
            state = OutputFile(Env("DRIVER_STATE_FILE"), "driver-state.json");
            if (events != Path.Combine(output, "events.ndjson") || state != Path.Combine(output, "driver-state.json"))
                throw new InvalidOperationException("Unexpected evidence target.");
            key = string.Intern("etg.testlab.events:" + events.ToUpperInvariant());
            string save = Path.Combine(output, "save");
            RequirePath(Paths.BepInExRootPath, Path.Combine(output, "BepInEx"));
            RequirePath(File.ReadAllText(Path.Combine(output, "save-preloader.txt")), save);
            RequirePath(File.ReadAllText(Path.Combine(output, "save-patch.txt")), save);
            RequirePath(SaveManager.SavePath, save);
            RequirePath(SaveManager.OldSavePath, Path.Combine(output, "save-legacy"));
        }
        catch (Exception e)
        {
            try
            {
                Logger.LogError("driver_error: " + e.Message);
                if (key != null) Mark("driver_error", e.Message);
            }
            finally { Environment.Exit(99); }
            return;
        }
        try
        {
            seed = Int32.Parse(Env("SEED") ?? "892748981", Invariant);
            timeout = Int32.Parse(Env("TIMEOUT_SEC") ?? "120", Invariant);
            if (seed < 1 || timeout < 1) throw new InvalidOperationException("Invalid seed/timeout.");
            Application.runInBackground = true;
            Foyer.DoIntroSequence = false;
            InstallHeadlessGuards();
            Mark("driver_started", scenario);
        }
        catch (Exception e) { Failed(e); }
    }
    static void InstallHeadlessGuards()
    {
        if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null) return;
        Harmony h = new Harmony("etg.testlab.driver.headless");
        MethodInfo m1 = AccessTools.Method(typeof(BraveOptionsMenuItem), "UpdateInfoControl");
        if (m1 != null) h.Patch(m1, new HarmonyMethod(typeof(EtgLabDriver), "HeadlessSkipWhenNoResolutions"));
        MethodInfo m2 = AccessTools.Method(typeof(GameOptions), "GetRecommendedResolution");
        if (m2 != null) h.Patch(m2, new HarmonyMethod(typeof(EtgLabDriver), "HeadlessRecommendedResolution"));
        MethodInfo m3 = AccessTools.Method(typeof(GameManager), "LoadResolutionFromOptions");
        if (m3 != null) h.Patch(m3, new HarmonyMethod(typeof(EtgLabDriver), "HeadlessSkipWhenNoResolutions"));
        MethodInfo m4 = AccessTools.Method(typeof(PlatformInterfaceSteam), "OnGetPreferredLanguage");
        if (m4 != null) h.Patch(m4, new HarmonyMethod(typeof(EtgLabDriver), "HeadlessPreferredLanguage"));
    }
    static bool HeadlessPreferredLanguage(ref StringTableManager.GungeonSupportedLanguages __result)
    {
        if (SteamManager.Initialized) return true;
        __result = StringTableManager.GungeonSupportedLanguages.ENGLISH;
        return false;
    }
    static bool sweepGuardInstalled;
    static Gun sweepHoldGun;
    static void InstallSweepGuard()
    {
        if (sweepGuardInstalled) return;
        sweepGuardInstalled = true;
        Harmony h = new Harmony("etg.testlab.driver.sweep");
        MethodInfo m = AccessTools.Method(typeof(PlayerController), "HandleGunFiringInternal");
        if (m != null) h.Patch(m, new HarmonyMethod(typeof(EtgLabDriver), "SweepSkipIdleCease"));
    }
    static bool SweepSkipIdleCease(Gun targetGun)
    {
        return sweepHoldGun == null || !ReferenceEquals(targetGun, sweepHoldGun);
    }
    static void PatchIteratorMoveNext(Harmony h, Type owner, string methodToken)
    {
        foreach (Type nested in owner.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (nested.Name.IndexOf(methodToken, StringComparison.Ordinal) < 0) continue;
            MethodInfo mv = nested.GetMethod("MoveNext", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (mv == null) continue;
            h.Patch(mv,
                prefix: new HarmonyMethod(typeof(EtgLabDriver), "LoadBefore"),
                finalizer: new HarmonyMethod(typeof(EtgLabDriver), "LoadAfter"));
            UnityEngine.Debug.Log("ETGLAB hooked " + owner.Name + "+" + nested.Name + ".MoveNext");
        }
    }
    static bool HeadlessSkipWhenNoResolutions()
    {
        return Screen.resolutions != null && Screen.resolutions.Length > 0;
    }
    static bool HeadlessRecommendedResolution(ref Resolution __result)
    {
        if (Screen.resolutions != null && Screen.resolutions.Length > 0) return true;
        Resolution r = new Resolution(); r.width = 1280; r.height = 720; r.refreshRate = 60;
        __result = r;
        return false;
    }
    static void LoadBefore(object __instance, out int __state)
    {
        __state = -999;
        try { __state = (int)Member(__instance, "$PC"); } catch (Exception) { }
    }
    static Exception LoadAfter(object __instance, int __state, Exception __exception)
    {
        try
        {
            int pc = (int)Member(__instance, "$PC");
            if (__exception != null || pc != __state || Time.frameCount % 120 == 0)
            {
                GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                UnityEngine.Debug.Log("ETGLAB " + __instance.GetType().Name + " pc=" + __state + ">" + pc
                    + " f=" + Time.frameCount + " gen=" + Dungeonator.Dungeon.IsGenerating
                    + " load=" + (gm != null && gm.IsLoadingLevel)
                    + " p=" + (gm != null && gm.PrimaryPlayer != null)
                    + " r=" + (gm != null && gm.PrimaryPlayer != null && gm.PrimaryPlayer.CurrentRoom != null)
                    + " scale=" + Time.timeScale.ToString("F2", Invariant)
                    + " raw=" + Time.unscaledDeltaTime.ToString("F4", Invariant)
                    + " inv=" + GameManager.INVARIANT_DELTA_TIME.ToString("F4", Invariant)
                    + " err=" + (__exception == null ? "none" : __exception.GetType().Name + ":" + __exception.Message));
            }
        }
        catch (Exception) { }
        return __exception;
    }
    bool PeerFile(string name) { return File.Exists(Path.Combine(shared, name)); }
    void OwnFile(string name, string value) { Put(Path.Combine(shared, name), value); }

    KickableObject FindBarrel(int wanted, out int found)
    {
        found = 0;
        KickableObject result = null;
        IDictionary bindings = (IDictionary)typeof(EtgMultiplayerPlugin).GetField("kickableBindings", Static).GetValue(null);
        foreach (DictionaryEntry pair in bindings)
        {
            int id = (int)Member(pair.Value, "id");
            KickableObject item = (KickableObject)Member(pair.Value, "item");
            if (item == null || !item.gameObject.activeInHierarchy || id == 0
                || !ReferenceEquals(Member(pair.Value, "dungeon"), GameManager.Instance.Dungeon)
                || (wanted != 0 && id != wanted) || (result != null && id >= found)) continue;
            if (wanted == 0 && item.name.IndexOf("barrel", StringComparison.OrdinalIgnoreCase) < 0
                && item.name.IndexOf("drum", StringComparison.OrdinalIgnoreCase) < 0) continue;
            result = item; found = id;
        }
        if (result == null && wanted == 0)
        {
            foreach (DictionaryEntry pair in bindings)
            {
                int id = (int)Member(pair.Value, "id");
                KickableObject item = (KickableObject)Member(pair.Value, "item");
                if (item == null || !item.gameObject.activeInHierarchy || id == 0
                    || !ReferenceEquals(Member(pair.Value, "dungeon"), GameManager.Instance.Dungeon)
                    || (result != null && id >= found)) continue;
                result = item; found = id;
            }
        }
        return result;
    }
    void Update()
    {
        if (finished)
        {
            if (!quitSent && shared != null && ((PeerFile("host-done.ok") && PeerFile("client-done.ok"))
                || PeerFile("host-failed.ok") || PeerFile("client-failed.ok")))
            { quitSent = true; FlushProbe(); Application.Quit(); }
            return;
        }
        try {
            if (PeerFile("host-failed.ok") || PeerFile("client-failed.ok")) throw new InvalidOperationException("Peer failed.");
            Advance();
        }
        catch (Exception e) { Failed(e); }
    }
    void Advance()
    {
        EtgMultiplayerPlugin mod = EtgMultiplayerPlugin.Instance;
        if (watch.Elapsed.TotalSeconds > timeout)
        {
            GameManager g = GameManager.HasInstance ? GameManager.Instance : null;
            string diag = "step=" + step + " foyer=" + (g != null && g.IsFoyer) + " loading=" + (g != null && g.IsLoadingLevel)
                + " gen=" + Dungeonator.Dungeon.IsGenerating + " floor=" + Floor()
                + " session=" + (mod != null && (bool)Member(mod, "sessionStarted"))
                + " p=" + (g != null && g.PrimaryPlayer != null)
                + " dungeon=" + (g != null && g.Dungeon != null ? g.Dungeon.tileIndices.tilesetId.ToString() : "null")
                + " room=" + (g != null && g.PrimaryPlayer != null && g.PrimaryPlayer.CurrentRoom != null ? g.PrimaryPlayer.CurrentRoom.GetRoomName() : "null");
            throw new TimeoutException("Milestone timeout at step " + step + " (" + diag + ")");
        }
        if (pendingEnd != null)
        {
            string other = (role == "host" ? "client" : "host") + "-observed.txt";
            if (!PeerFile(other)) return;
            if (File.ReadAllText(Path.Combine(shared, other)) != pendingEnd)
                throw new InvalidOperationException("Peer observed a different target or terminal state: " + pendingEnd);
            Mark(scenario + "_observation_complete", pendingEnd + " objectId=" + localObjectId);
            Done();
            return;
        }
        if (mod == null || !GameManager.HasInstance) return;
        GameManager gm = GameManager.Instance;
        PlayerController player = gm.PrimaryPlayer;
        if (step == 0)
        {
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            if (menu == null || !(bool)Member(menu, "Initialized")) return;
            typeof(MainMenuFoyerController).GetMethod("NewGameInternal", Instance).Invoke(menu, null);
            step = 1; Mark("new_game", role); return;
        }
        if (step == 1)
        {
            if (Foyer.Instance == null || Foyer.Instance.CurrentSelectedCharacterFlag == null) return;
            string wanted = role == "host" ? "PlayerRogue" : "PlayerMarine";
            foreach (FoyerCharacterSelectFlag flag in UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>())
            {
                if (flag.CharacterPrefabPath != wanted || flag.IsAlternateCostume || !flag.CanBeSelected()) continue;
                Foyer.Instance.StartCoroutine(Foyer.Instance.OnSelectedCharacter(0f, flag));
                step = 2; return;
            }
            return;
        }
        if (step == 2)
        {
            if (player == null || player.IsInputOverridden
                || player.characterIdentity != (role == "host" ? PlayableCharacters.Pilot : PlayableCharacters.Soldier)) return;
            if (role == "host")
            {
                if (!(bool)Member(mod, "hosting")) return;
                ready = true; Mark("host_ready", "native foyer host selected");
            }
            step = 3;
        }
        if (step == 3)
        {
            if (!gm.IsFoyer || (byte)Member(mod, "lobbyMembers") != 3 || (byte)Member(mod, "lobbyFoyerMask") != 3) return;
            dwell = watch.Elapsed.TotalSeconds + 2;
            Mark("lobby_synced", "memberMask=3 foyerMask=3");
            OwnFile(role + "-lobby.ok", "3");
            step = 4; return;
        }
        if (step == 4)
        {
            if (watch.Elapsed.TotalSeconds < dwell || !PeerFile("host-lobby.ok") || !PeerFile("client-lobby.ok")) return;
            if (scenario == "foyer") { if (!gm.IsFoyer) throw new InvalidOperationException("Left foyer early."); Done(); return; }
            if (role == "host") gm.InitializeForRunWithSeed(seed);
            step = 5;
        }
        if (step == 5)
        {
            if (gm.IsFoyer)
            {
                FoyerGungeonDoor door = (FoyerGungeonDoor)Member(mod, "foyerPartyDoor")
                    ?? UnityEngine.Object.FindObjectOfType<FoyerGungeonDoor>();
                if (door == null || door.specRigidbody == null || player == null || player.IsInputOverridden) return;
                float xOff = role == "host" ? -0.35f : 0.35f;
                Vector2 target = door.specRigidbody.UnitCenter + new Vector2(xOff, -1.5f);
                if ((target - (Vector2)player.transform.position).sqrMagnitude > 2.25f)
                    player.WarpToPoint(target, false, false);
                else
                    Move(player, target);
                return;
            }
            Release();
            if (!(bool)Member(mod, "sessionStarted")) return;
            if (gm.IsLoadingLevel || gm.Dungeon == null || Floor() != 1
                || !String.Equals(gm.Dungeon.tileIndices.tilesetId.ToString(), "CASTLEGEON", StringComparison.Ordinal)) return;
            Mark("floor1_loaded", "CASTLEGEON seed=" + seed); OwnFile(role + "-floor.ok", "1");
            step = 6;
        }
        if (step == 6)
        {
            if (!PeerFile("host-floor.ok") || !PeerFile("client-floor.ok")) return;
            if (scenario != "kickable")
            {
                if (player == null || player.CurrentRoom == null || gm.IsLoadingLevel || Floor() != 1) return;
                if ((bool)Member(mod, "IsClient") != (role == "client")) throw new InvalidOperationException("Role changed.");
                if (scenario == "synergy_sweep") { SynergySweep(mod, player); return; }
                if (scenario == "gun_sweep") { GunSweep(mod, player); return; }
                if (scenario == "item_sweep") { ItemSweep(mod, player); return; }
                if (scenario == "enemy_sweep") { EnemySweep(mod, player); return; }
                if (scenario == "pickup_sweep") { PickupSweep(mod, player); return; }
                if (scenario == "drill") Drill(mod, player);
                else Enemy(mod, player);
                return;
            }
            string barrelKey = Path.Combine(shared, "barrel-id.txt");
            if (role == "client" && !File.Exists(barrelKey)) return;
            int wanted = role == "host" ? 0 : Int32.Parse(File.ReadAllText(barrelKey), Invariant);
            barrel = FindBarrel(wanted, out barrelId);
            if (barrel == null) return;
            if (role == "host") OwnFile("barrel-id.txt", barrelId.ToString(Invariant));
            barrelAt = lastAt = barrel.transform.position;
            localObjectId = barrel.GetInstanceID();
            barrelMinor = barrel.GetComponent<MinorBreakable>();
            if (barrelMinor == null || barrelMinor.IsBroken)
                throw new InvalidOperationException("Bound kickable is missing its intact breakable.");
            barrelMinor.OnBreakContext += OnBoundBreak;
            Mark("kickable_spawned", "native bound barrel id=" + barrelId);
            sampleStart = File.ReadAllLines(events).Length;
            OwnFile(role + "-barrel.ok", barrelId.ToString(Invariant));
            step = 7;
        }
        if (step == 7)
        {
            if (barrel == null) throw new InvalidOperationException("Native barrel lost before interaction.");
            if (!PeerFile("host-barrel.ok") || !PeerFile("client-barrel.ok")) return;
            if (player == null || player.IsInputOverridden || barrel.specRigidbody == null) return;
            Vector2 centre = barrel.specRigidbody.UnitCenter;
            RoomHandler nativeRoom = gm.Dungeon.GetRoomFromPosition(centre.ToIntVector2());
            if (nativeRoom == null || !nativeRoom.IsRegistered(barrel)) return;
            if (role == "client")
            {
                // Distance alone can be small on the opposite side of a wall.
                // Enter a passable cell in the barrel's actual room before the kick.
                if (player.CurrentRoom != nativeRoom
                    || gm.Dungeon.GetRoomFromPosition(player.CenterPosition.ToIntVector2()) != nativeRoom
                    || barrel.GetDistanceToPoint(player.CenterPosition) > 5f)
                {
                    phase = 0;
                    IntVector2? cell = nativeRoom.GetNearestAvailableCell(centre + Vector2.right * 2f,
                        IntVector2.One * 2, CellTypes.FLOOR);
                    if (!cell.HasValue) throw new InvalidOperationException("No safe floor near bound barrel.");
                    Vector2 stand = cell.Value.ToVector2() + Vector2.one;
                    if (barrel.GetDistanceToPoint(stand) > 5f)
                        throw new InvalidOperationException("No nearby observation cell in barrel room.");
                    player.WarpToPoint(stand + (Vector2)player.transform.position - player.CenterPosition, false, false);
                    return;
                }
                // Let native room processing settle across two probe sampling periods.
                if (phase == 0) { phase = 1; dwell = Time.unscaledTime + .55; return; }
                if (Time.unscaledTime < dwell) return;
                targetRoom = nativeRoom;
                Mark("kickable_observer_ready", "id=" + barrelId + " objectId=" + barrel.GetInstanceID());
                OwnFile("client-near-barrel.ok", barrelId.ToString(Invariant));
                step = 8;
                return;
            }
            if (!PeerFile("client-near-barrel.ok")) return;
            if (barrel.GetDistanceToPoint(player.CenterPosition) > 1.5f)
            {
                if (barrel.GetDistanceToPoint(player.CenterPosition) > 4f)
                    player.WarpToPoint((Vector2)barrel.transform.position + Vector2.down * 0.8f, false, false);
                else
                    Move(player, barrel.transform.position);
                return;
            }
            if (player.CurrentRoom != nativeRoom) return;
            targetRoom = nativeRoom;
            Release();
            barrel.Interact(player);
            step = 8;
        }
        if (step == 8)
        {
            if (player == null || player.CurrentRoom != targetRoom || Floor() != 1 || gm.IsLoadingLevel)
                throw new InvalidOperationException("Left the bound barrel room during observation.");
            if (barrel == null || boundBreak)
            {
                if (!boundBreak || !moved)
                    throw new InvalidOperationException("Barrel lost without observed post-kick break.");
                FinishBarrel("broken");
                return;
            }
            Vector2 p = barrel.transform.position;
            double now = watch.Elapsed.TotalSeconds;
            if ((p - lastAt).sqrMagnitude > .0004f) { lastAt = p; lastMotion = now; }
            if (!moved && (p - barrelAt).sqrMagnitude > .04f)
            {
                moved = true; lastMotion = now; Mark("kickable_kicked", "observed native displacement id=" + barrelId);
            }
            if (moved && now - lastMotion >= 1.5) FinishBarrel("settled");
        }
    }

    void OnBoundBreak(MinorBreakable source)
    {
        // Both native Break overloads signal this before destroying the object.
        if (step == 8 && moved && ReferenceEquals(source, barrelMinor) && source.IsBroken
            && watch.Elapsed.TotalSeconds - lastMotion < 1.5)
            boundBreak = true;
    }

    void PairEnd(string result)
    {
        pendingEnd = result;
        OwnFile(role + "-observed.txt", result);
    }

    static bool RollingEvidence(string[] rows, int start, int localId, string roomName)
    {
        string room = "\"room\":" + Quote(roomName) + ",";
        string id = localId.ToString(Invariant);
        bool registered = false, kicked = false;
        for (int i = start; i < rows.Length; i++)
        {
            string row = rows[i];
            if (!row.Contains("\"floor\":1,") || !row.Contains(room)) continue;
            if (row.Contains("\"type\":\"deregister_call\"") && row.Contains("\"isKickable\":true")
                && row.Contains("\"wasRegistered\":true") && Regex.IsMatch(row, "\"objectId\":" + id + "[,}]"))
                registered = true;
            if (row.Contains("\"type\":\"driver_milestone\"") && row.Contains("\"stage\":\"kickable_kicked\""))
                kicked = true;
            if (!registered || !kicked || !row.Contains("\"type\":\"kickable_snapshot\"")
                || !Regex.IsMatch(row, "\"rollingCount\":[1-9]")) continue;
            Match ids = Regex.Match(row, "\"rollingObjectIds\":\\[([^\\]]*)\\]");
            if (ids.Success && Array.IndexOf(ids.Groups[1].Value.Split(','), id) >= 0) return true;
        }
        return false;
    }

    void FinishBarrel(string end)
    {
        FlushProbe();
        if (!RollingEvidence(File.ReadAllLines(events), sampleStart, localObjectId, targetRoom.GetRoomName()))
            throw new InvalidOperationException("Missing post-kick rolling evidence for objectId=" + localObjectId);
        Mark("kickable_" + end, "id=" + barrelId + " objectId=" + localObjectId);
        PairEnd("kickable id=" + barrelId + " end=" + end);
    }

    int phase, wireId;
    AIActor targetActor;
    RoomHandler targetRoom;
    string identity;
    Chest chest;
    object transition;
    const string BullatGuid = "2feb50a6a40f4f50982e89fd276f6f15";
    AIActor spawnedBullat;
    bool spawnAttempted, triedNatural;
    int sampleStart;

    // Select the real floor object on the host. A client-native quarantined actor is
    // NOT the network replica: match it by GUID and original placement instead.
    void Enemy(EtgMultiplayerPlugin mod, PlayerController player)
    {
        bool client = role == "client", bullat = scenario == "bullat";
        IDictionary states = (IDictionary)Member(mod, "enemyStates");
        if (phase == 0)
        {
            if (client && !PeerFile("target.txt")) return;
            if (client)
            {
                string[] parts = File.ReadAllLines(Path.Combine(shared, "target.txt"));
                wireId = Int32.Parse(parts[0], Invariant);
                if (!states.Contains(wireId)) return;
                AIActor replica = Member(states[wireId], "actor") as AIActor;
                if (replica == null || replica.EnemyGuid != parts[1]) return;
                targetRoom = GameManager.Instance.Dungeon.GetRoomFromPosition(new IntVector2(
                    Int32.Parse(parts[2], Invariant), Int32.Parse(parts[3], Invariant)));
                if (targetRoom == null) return;
                if (bullat)
                {
                    if (replica.EnemyGuid != BullatGuid) throw new InvalidOperationException("Unexpected Bullat identity.");
                    if (GameManager.Instance.Dungeon.GetRoomFromPosition(((Vector2)replica.transform.position).ToIntVector2()) != targetRoom) return;
                    targetActor = replica;
                }
                else
                {
                    Vector2 placed = new Vector2(Single.Parse(parts[4], Invariant), Single.Parse(parts[5], Invariant));
                    foreach (NativeEnemyQuarantine tag in UnityEngine.Object.FindObjectsOfType<NativeEnemyQuarantine>())
                    {
                        AIActor local = tag.GetComponent<AIActor>();
                        if (local == null || local.EnemyGuid != parts[1]) continue;
                        Vector2 original = local.transform.position - tag.ExileOffset;
                        if ((original - placed).sqrMagnitude > .25f) continue;
                        targetActor = local;
                        break;
                    }
                }
                if (targetActor == null) return;
            }
            else
            {
                if (bullat && spawnAttempted && spawnedBullat == null)
                    throw new InvalidOperationException("Spawned Bullat lost before network binding.");
                foreach (DictionaryEntry entry in states)
                {
                    AIActor a = Member(entry.Value, "actor") as AIActor;
                    if (a == null || !a.gameObject.activeInHierarchy || a.healthHaver == null || a.healthHaver.IsDead
                        || a.GetComponent<NativeEnemyQuarantine>() != null || String.IsNullOrEmpty(a.EnemyGuid)) continue;
                    if (bullat && (a.EnemyGuid != BullatGuid
                        || (spawnAttempted && !ReferenceEquals(a, spawnedBullat)))) continue;
                    Vector2 at = a.transform.position;
                    RoomHandler room = GameManager.Instance.Dungeon.GetRoomFromPosition(at.ToIntVector2());
                    if (room == null || room.GetRoomName() == null) continue;
                    targetRoom = room; targetActor = a; wireId = (int)entry.Key;
                    OwnFile("target.txt", String.Format(Invariant, "{0}\n{1}\n{2}\n{3}\n{4:R}\n{5:R}",
                        wireId, a.EnemyGuid, room.Epicenter.x, room.Epicenter.y, at.x, at.y));
                    break;
                }
                if (targetActor == null)
                {
                    if (!bullat || spawnAttempted || player.IsInputOverridden) return;
                    // Wait for native placements first. Spawn only on the host, once;
                    // OnEnemyEnabled and the product's normal spawn queue own replication.
                    if (!triedNatural) { triedNatural = true; dwell = watch.Elapsed.TotalSeconds + 2; return; }
                    if (watch.Elapsed.TotalSeconds < dwell) return;
                    AIActor prefab = EnemyDatabase.GetOrLoadByGuid(BullatGuid);
                    if (prefab == null || prefab.EnemyGuid != BullatGuid)
                        throw new InvalidOperationException("Bullat prefab missing or GUID mismatch.");
                    RoomHandler room = player.CurrentRoom;
                    IntVector2? cell = room.GetNearestAvailableCell(player.CenterPosition + Vector2.right * 8f,
                        prefab.Clearance, CellTypes.FLOOR);
                    if (!cell.HasValue || (cell.Value.ToVector2() - player.CenterPosition).sqrMagnitude < 9f)
                        throw new InvalidOperationException("No clear Bullat spawn cell away from player.");
                    spawnAttempted = true;
                    spawnedBullat = AIActor.Spawn(prefab, cell.Value, room, true);
                    if (spawnedBullat == null || spawnedBullat.EnemyGuid != BullatGuid)
                        throw new InvalidOperationException("Native Bullat spawn failed.");
                    Mark("bullat_native_spawn", "guid=" + BullatGuid + " objectId=" + spawnedBullat.GetInstanceID());
                    return;
                }
            }
            localObjectId = targetActor.GetInstanceID();
            identity = "wireId=" + wireId + " objectId=" + localObjectId + " guid=" + targetActor.EnemyGuid;
            if (bullat)
            {
                AppDomain.CurrentDomain.SetData(key + ":bullatTargetId", localObjectId);
                if (!client)
                {
                    bullatHealth = targetActor.healthHaver;
                    bullatHealth.OnPreDeath += ObserveBullatDeath;
                }
            }
            phase = 1;
        }
        if (bullat && phase == 3)
        {
            ObserveBullat(mod, player, states, client);
            return;
        }
        if (targetActor == null || !targetActor.gameObject.activeInHierarchy)
            throw new InvalidOperationException("Lost selected actor " + identity);
        if (phase == 1)
        {
            if (bullat && player.CurrentRoom != targetRoom)
            {
                if (!player.IsInputOverridden) player.WarpToPoint(targetRoom.Epicenter.ToVector2(), false, false);
                return;
            }
            Mark(scenario + "_target", identity);
            OwnFile(role + "-target.ok", identity);
            phase = 2;
        }
        if (!PeerFile("host-target.ok") || !PeerFile("client-target.ok")) return;
        if (bullat)
        {
            if (player.CurrentRoom != targetRoom || !states.Contains(wireId)
                || !ReferenceEquals(Member(states[wireId], "actor"), targetActor)
                || targetActor.healthHaver == null || targetActor.healthHaver.IsDead
                || GameManager.Instance.Dungeon.GetRoomFromPosition(((Vector2)targetActor.transform.position).ToIntVector2()) != targetRoom)
                throw new InvalidOperationException("Bullat changed room/identity or died.");
        }
        if (phase == 2)
        {
            if (!bullat)
            {
                if ((targetActor.GetComponent<NativeEnemyQuarantine>() != null) != client)
                    throw new InvalidOperationException("Expected native client quarantine and untagged host control.");
                AccessTools.Method(typeof(AIActor), "OnPlayerEntered", new Type[] { typeof(PlayerController) })
                    .Invoke(targetActor, new object[] { player });
                Mark(client ? "quarantine_attempted" : "quarantine_triggered", identity);
            }
            else
            {
                FlushProbe();
                sampleStart = File.ReadAllLines(events).Length;
                bullatStart = watch.Elapsed.TotalSeconds;
            }
            dwell = watch.Elapsed.TotalSeconds + 2.0;
            phase = 3;
            return;
        }
        if (watch.Elapsed.TotalSeconds < dwell) return;
        Mark("quarantine_observation_complete", identity);
        Done();
    }

    void ObserveBullatDeath(Vector2 direction)
    {
        // SuicideShotBehavior reports this source before HealthHaver.OnPreDeath.
        if (phase == 3 && bullatHealth.IsDead && bullatHealth.lastIncurredDamageSource == "Suicide Attack")
            suicideAt = watch.Elapsed.TotalSeconds - bullatStart;
    }

    static int BullatSamples(string[] rows, int start, int localId, string roomName, out bool progressed, out bool charged)
    {
        string room = "\"room\":" + Quote(roomName) + ",";
        string objectPattern = "\"objectId\":" + localId.ToString(Invariant) + "[,}]";
        int samples = 0;
        string phaseName = null, firstFrame = null;
        progressed = charged = false;
        for (int i = start; i < rows.Length; i++)
        {
            string row = rows[i];
            if (!row.Contains("\"type\":\"animator_sample\"") || !row.Contains("\"floor\":1,")
                || !row.Contains(room) || !Regex.IsMatch(row, objectPattern)) continue;
            Match clip = Regex.Match(row, "\"expectedClip\":\"([^\"]+)\"");
            Match frame = Regex.Match(row, "\"expectedDisplayFrame\":([0-9]+)");
            if (!clip.Success || !frame.Success) continue;
            string current = clip.Groups[1].Value;
            if (current == "charge") charged = true;
            if (current != phaseName)
            {
                phaseName = current;
                firstFrame = frame.Groups[1].Value;
                progressed = false;
            }
            else if (frame.Groups[1].Value != firstFrame) progressed = true;
            samples++;
        }
        return samples;
    }

    void ObserveBullat(EtgMultiplayerPlugin mod, PlayerController player, IDictionary states, bool client)
    {
        double elapsed = watch.Elapsed.TotalSeconds - bullatStart;
        if (player.CurrentRoom != targetRoom) throw new InvalidOperationException("Left Bullat room.");
        object state = states[wireId];
        if (state != null && !ReferenceEquals(Member(state, "actor"), targetActor))
            throw new InvalidOperationException("Replaced Bullat binding: " + identity);
        bool terminal = client
            ? (string)((IDictionary)Member(mod, "deadEnemyGuids"))[wireId] == BullatGuid
                || (state != null && (bool)Member(state, "clientTerminal"))
            : suicideAt >= 0;
        if (!terminal)
        {
            if (state == null || targetActor == null || !targetActor.gameObject.activeInHierarchy
                || targetActor.healthHaver == null || targetActor.healthHaver.IsDead
                || GameManager.Instance.Dungeon.GetRoomFromPosition(((Vector2)targetActor.transform.position).ToIntVector2()) != targetRoom)
                throw new InvalidOperationException("Unexplained Bullat loss or room change: " + identity);
            if (elapsed < 2.4) return;
        }
        else if ((client ? elapsed : suicideAt) < 1.5)
            throw new InvalidOperationException("Premature Bullat death: " + identity);

        FlushProbe();
        bool progressed, charged;
        int samples = BullatSamples(File.ReadAllLines(events), sampleStart, localObjectId, targetRoom.GetRoomName(),
            out progressed, out charged);
        // Allow just one extra probe interval for a clip starting at the 2.4 s boundary.
        if (!terminal && samples > 0 && !progressed && elapsed < 2.75) return;
        if (samples < 2 || !progressed || (terminal && !charged))
            throw new InvalidOperationException("Insufficient Bullat phase evidence: " + samples + " " + identity);
        string end = terminal ? "suicide" : "window";
        Mark("bullat_observed", identity + " samples=" + samples + " end=" + end);
        PairEnd("bullat wireId=" + wireId + " guid=" + BullatGuid + " end=" + end);
    }

    // Require actual probe output from this isolated drill run. This is a barrier,
    // not a replacement for the offline comparator or a call into Wwise.
    bool DrillStopObserved()
    {
        FlushProbe();
        string id = null;
        bool stopped = false;
        foreach (string row in File.ReadAllLines(events))
        {
            if (!row.Contains("\"type\":\"audio_event\"")) continue;
            if (row.Contains("\"op\":\"post\"") && row.Contains("\"eventName\":\"Play_OBJ_paydaydrill_loop_01\""))
            {
                int start = row.IndexOf("\"playingId\":", StringComparison.Ordinal);
                if (start < 0) return false;
                start += "\"playingId\":".Length;
                int end = row.IndexOf('}', start);
                if (end <= start) return false;
                id = row.Substring(start, end - start);
                stopped = false;
            }
            else if (id != null && id != "0"
                && ((row.Contains("\"op\":\"stop_name\"") && row.Contains("\"eventName\":\"Stop_OBJ_paydaydrill_loop_01\""))
                    || (row.Contains("\"op\":\"stop_id\"") && row.Contains("\"playingId\":" + id + "}"))))
                stopped = true;
        }
        return stopped;
    }

    // Exercise the product's room-reset cancellation, not combat-wave victory.
    void Drill(EtgMultiplayerPlugin mod, PlayerController player)
    {
        bool client = role == "client";
        if (phase == 0)
        {
            if (client && !PeerFile("chest.txt")) return;
            foreach (Chest found in StaticReferenceManager.AllChests)
            {
                if (found == null || !found.IsLocked || found.IsMimic || !found.gameObject.activeInHierarchy) continue;
                Vector2 at = found.transform.position;
                RoomHandler room = GameManager.Instance.Dungeon.GetRoomFromPosition(at.ToIntVector2());
                if (room == null || !room.IsRegistered(found)) continue;
                string keyName = String.Format(Invariant, "{0:F2},{1:F2}", at.x, at.y);
                if (client && File.ReadAllText(Path.Combine(shared, "chest.txt")) != keyName) continue;
                if (!client) OwnFile("chest.txt", keyName);
                chest = found; targetRoom = room; phase = 1; break;
            }
            if (chest == null) return;
        }
        if (phase == 1)
        {
            if (player.CurrentRoom != targetRoom)
            {
                if (!player.IsInputOverridden) player.WarpToPoint((Vector2)chest.transform.position + Vector2.down, false, false);
                return;
            }
            OwnFile(role + "-chest.ok", "ready");
            phase = 2;
        }
        if (phase == 2)
        {
            if (!PeerFile("host-chest.ok") || !PeerFile("client-chest.ok")) return;
            dwell = watch.Elapsed.TotalSeconds + 1.0;
            phase = 3;
        }
        if (phase == 3)
        {
            if (watch.Elapsed.TotalSeconds < dwell) return;
            PaydayDrillItem item = PickupObjectDatabase.GetById(625) as PaydayDrillItem;
            if (item == null || !chest.IsLocked || player.CurrentRoom != targetRoom)
                throw new InvalidOperationException("Missing live drill, room or locked chest.");
            if (!client) typeof(EtgMultiplayerPlugin).GetMethod("StartRequestedDrill", Instance)
                .Invoke(mod, new object[] { item, chest });
            phase = 4;
        }
        if (phase == 4)
        {
            IDictionary rooms = (IDictionary)Member(mod, client ? "drillClientRooms" : "drillHostRooms");
            foreach (object context in rooms.Values)
                if (ReferenceEquals(Member(context, "Chest"), chest) && (bool)Member(context, "LocalParticipating")
                    && (!client || (bool)Member(context, "ClientLoopPlaying"))) { transition = context; break; }
            if (transition == null) return;
            Mark("drill_participant_entered", "chestId=" + Member(transition, "ChestId"));
            OwnFile(role + "-entered.ok", "entered");
            phase = 5;
        }
        if (phase == 5)
        {
            if (!PeerFile("host-entered.ok") || !PeerFile("client-entered.ok")) return;
            dwell = watch.Elapsed.TotalSeconds + 2.5;
            phase = 6;
        }
        if (phase == 6)
        {
            if (watch.Elapsed.TotalSeconds < dwell) return;
            // Do not force ParticipantReturn: that clears LocalParticipating before
            // the host's native cancellation branch can stop the live loop.
            if (client && !PeerFile("host-drill-stopped.ok")) return;
            IDictionary rooms = (IDictionary)Member(mod, client ? "drillClientRooms" : "drillHostRooms");
            if (rooms.Count != 1 || !(bool)Member(transition, "LocalParticipating"))
                throw new InvalidOperationException("Expected one participating drill before room cleanup.");
            typeof(EtgMultiplayerPlugin).GetMethod("ClearDrillRooms", Instance).Invoke(mod, null);
            if (rooms.Count != 0 || (bool)Member(transition, "ClientLoopPlaying")
                || (!client && (!(bool)Member(transition, "Detached")
                    || (int)Member(Member(mod, "drillTransitions"), "Count") != 0)))
                throw new InvalidOperationException("Product drill cancellation incomplete.");
            if (!DrillStopObserved()) throw new InvalidOperationException("No matching drill stop in probe output.");
            Mark("drill_cancelled", "ClearDrillRooms chestId=" + Member(transition, "ChestId"));
            OwnFile(role + "-drill-stopped.ok", "cancelled");
            phase = 7;
        }
        if (phase == 7)
        {
            if (!PeerFile("host-drill-stopped.ok") || !PeerFile("client-drill-stopped.ok")) return;
            dwell = watch.Elapsed.TotalSeconds + 1.5;
            phase = 8;
        }
        if (watch.Elapsed.TotalSeconds < dwell) return;
        if (!DrillStopObserved()) throw new InvalidOperationException("Drill restarted during recovery.");
        Mark("drill_observation_complete", "room-reset cancellation chestId=" + Member(transition, "ChestId"));
        Done();
    }

    void Move(PlayerController player, Vector2 goal)
    {
        if (player.IsInputOverridden || player.specRigidbody == null) return;
        if (walking != null && !ReferenceEquals(walking, player)) Release();
        Vector2 delta = goal - player.CenterPosition;
        walking = player;
        // 使用 RealPlayCombat 的原生移动输入，不改坐标，不传送。
        player.usingForcedInput = true;
        player.forcedInput = delta.sqrMagnitude <= .0225f ? Vector2.zero : delta.normalized;
    }
    void Release()
    {
        sweepHoldGun = null;
        if (walking != null) { walking.usingForcedInput = false; walking.forcedInput = Vector2.zero; }
        walking = null;
    }
    void OnApplicationQuit() { FlushProbe(); }
    void OnDestroy()
    {
        if (pickupRun != null) StopPickupIterator();
        if (barrelMinor != null) barrelMinor.OnBreakContext -= OnBoundBreak;
        if (bullatHealth != null) bullatHealth.OnPreDeath -= ObserveBullatDeath;
        Release();
    }
    void Done()
    {
        Release();
        Mark("scenario_done", scenario);
        OwnFile(role + "-done.ok", "done");
        finished = true;
    }
    void Failed(Exception error)
    {
        finished = true;
        Release();
        Logger.LogError(error);
        if (key != null)
        {
            try { Mark("scenario_failed", error.GetBaseException().Message); OwnFile(role + "-failed.ok", "failed"); }
            catch (Exception writeFailure) { Logger.LogError(writeFailure); }
            finally { FlushProbe(); Application.Quit(); }
        }
    }

    // Insert inside EtgLabDriver. Add "gun_sweep" to Awake's scenario list.
    // At step 6, after both floor barriers and role validation:
    // if (scenario == "gun_sweep") { GunSweep(mod, player); return; }
    //
    // Runner: set ETG_LAB_SWEEP_IDS and ETG_LAB_SWEEP_CHECKPOINT for both roles.
    // For a persistent <OutDir>\checkpoint.json, after claiming the empty OutDir:
    // Write-NewEvidence (Join-Path $tempRun 'sweep-output.txt') $OutDir
    // This marker must be written by the runner, never inferred from user input.
    // Alternatively use <shared>\checkpoint.json and preserve it before cleanup.

    int[] sweepIds;
    int sweepIndex, sweepPhase;
    double sweepStarted, sweepDue, sweepDeadline, sweepWarmupUntil;
    string sweepCheckpoint, sweepFields, sweepError, sweepNote;
    GunInventory sweepInventory;
    Gun[] sweepOriginal;
    Gun sweepGun;
    bool sweepAttacked, sweepFired, sweepCleaned;
    int sweepEffective;
    static readonly MethodInfo EffectiveMethod =
        typeof(EtgMultiplayerPlugin).GetMethod("EffectiveGunPickupId",
            Instance, null, new Type[] { typeof(Gun) }, null);

    void EmitEvent(string type, string payloadJson)
    {
        FlushProbe();
        GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
        PlayerController pc = gm == null ? null : gm.PrimaryPlayer;
        string room = pc == null || pc.CurrentRoom == null
            ? null : pc.CurrentRoom.GetRoomName();
        lock (key)
        {
            object previous = AppDomain.CurrentDomain.GetData(key + ":seq");
            long seq = previous == null ? 1L : (long)previous + 1L;
            double ticks = Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;
            File.AppendAllText(events, "{\"role\":" + Quote(role)
                + ",\"seq\":" + seq.ToString(Invariant)
                + ",\"tMonoMs\":" + ticks.ToString("F3", Invariant)
                + ",\"frame\":" + Time.frameCount.ToString(Invariant)
                + ",\"floor\":" + Floor().ToString(Invariant)
                + ",\"room\":" + Quote(room)
                + ",\"type\":" + Quote(type)
                + ",\"payload\":" + payloadJson + "}\n", Utf8);
            AppDomain.CurrentDomain.SetData(key + ":seq", seq);
        }
    }

    void InitGunSweep()
    {
        string raw = Env("SWEEP_IDS");
        if (String.IsNullOrEmpty(raw))
            throw new InvalidOperationException("Missing ETG_LAB_SWEEP_IDS.");

        string[] parts = raw.Split(',');
        int[] ids = new int[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            int id;
            if (!Int32.TryParse(parts[i].Trim(), NumberStyles.None, Invariant, out id)
                || id < 0 || Array.IndexOf(ids, id, 0, i) >= 0)
                throw new InvalidOperationException("Invalid or duplicate sweep ID: " + parts[i]);
            ids[i] = id; // ID 0 is valid.
        }

        string path = Env("SWEEP_CHECKPOINT");
        if (String.IsNullOrEmpty(path) || !Regex.IsMatch(path, @"^[A-Za-z]:[\\/]"))
            throw new InvalidOperationException("Absolute sweep checkpoint required.");
        path = Path.GetFullPath(path);
        string dir = Path.GetDirectoryName(path);
        if (Path.GetFileName(path) != "checkpoint.json")
            throw new InvalidOperationException("Unexpected checkpoint filename.");

        RequirePath(shared, shared);
        if (!String.Equals(dir, shared, StringComparison.OrdinalIgnoreCase))
        {
            string marker = Path.Combine(shared, "sweep-output.txt");
            RequirePath(marker, marker);
            string claimed = Path.GetFullPath(File.ReadAllText(marker).Trim());
            string runs = Path.GetFullPath(Path.Combine(Application.dataPath,
                @"..\multiplayer_mod\etg-test-lab\runs"));
            if (!String.Equals(dir, claimed, StringComparison.OrdinalIgnoreCase)
                || !String.Equals(Path.GetDirectoryName(dir), runs, StringComparison.OrdinalIgnoreCase)
                || !Regex.IsMatch(Path.GetFileName(dir), @"^[A-Za-z0-9_-][A-Za-z0-9_.-]*[A-Za-z0-9_-]$")
                || !File.Exists(Path.Combine(dir, ".lab-claim")))
                throw new InvalidOperationException("Checkpoint outside claimed run.");
            for (string p = dir; !String.IsNullOrEmpty(p); p = Path.GetDirectoryName(p))
                if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("Redirected checkpoint directory.");
        }

        if (role == "host" && (File.Exists(path) || Directory.Exists(path)))
            throw new InvalidOperationException("Refusing to reuse a checkpoint.");
        sweepCheckpoint = path;
        sweepIds = ids;
        sweepDeadline = watch.Elapsed.TotalSeconds + 8.0;
    }

    void WriteSweepCheckpoint(bool committed)
    {
        int count = sweepIndex + (committed ? 1 : 0);
        string stage = !committed ? "in_progress"
            : count == sweepIds.Length ? "done" : "completed";
        string phaseName = !committed ? "running"
            : count == sweepIds.Length ? "done" : "between";
        StringBuilder completed = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            if (i != 0) completed.Append(',');
            completed.Append(sweepIds[i].ToString(Invariant));
        }
        if (File.Exists(sweepCheckpoint)
            && (File.GetAttributes(sweepCheckpoint) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("Redirected checkpoint file.");
        Put(sweepCheckpoint, "{\"currentIndex\":" + sweepIndex.ToString(Invariant)
            + ",\"currentId\":" + sweepIds[sweepIndex].ToString(Invariant)
            + ",\"completedIds\":[" + completed + "]"
            + ",\"lastStage\":" + Quote(stage)
            + ",\"phase\":" + Quote(phaseName) + "}");
    }

    bool SweepSignal(string file, string id)
    {
        if (watch.Elapsed.TotalSeconds > sweepDeadline)
            throw new TimeoutException("Sweep handshake timeout: " + file);
        if (!PeerFile(file)) return false;
        string path = Path.Combine(shared, file);
        RequirePath(path, path);
        if (File.ReadAllText(path) != id)
            throw new InvalidOperationException("Sweep ID mismatch: " + file);
        return true;
    }

    void SweepProjectile(Projectile projectile)
    {
        // Actual native projectile callback, not AttackResult.Success alone.
        if (projectile == null || sweepGun == null) return;
        sweepFired = true;
        if (sweepEffective == -2) return;
        try
        {
            PlayerController owner = sweepGun.CurrentOwner as PlayerController;
            EtgMultiplayerPlugin mod = EtgMultiplayerPlugin.Instance;
            if (owner == null || !OwnsSweepGun(owner)
                || !ReferenceEquals(owner.CurrentGun, sweepGun)
                || mod == null || EffectiveMethod == null
                || EffectiveMethod.ReturnType != typeof(int))
                throw new InvalidOperationException();

            int id = (int)EffectiveMethod.Invoke(mod, new object[] { sweepGun });
            if (id < 0 || id >= 65535)
                throw new InvalidOperationException("eff_range:" + id);
            if (id != sweepGun.PickupObjectId || (sweepEffective >= 0 && sweepEffective != id))
            {
                ArmoredGunModifier a = sweepGun.GetComponent<ArmoredGunModifier>();
                if (sweepGun.PickupObjectId != 545 || id != 544
                    || (sweepEffective >= 0 && sweepEffective != 545 && sweepEffective != 544)
                    || a == null || a.ArmoredId != 545 || a.UnarmoredId != 544)
                    throw new InvalidOperationException("eff_mismatch:" + sweepGun.PickupObjectId + ":" + sweepEffective + "->" + id);
            }
            sweepEffective = id;
        }
        catch (Exception ex)
        {
            sweepEffective = -2;
            sweepNote = (sweepNote ?? "") + "; effErr=" + ex.GetBaseException().Message;
        }
    }

    bool OwnsSweepGun(PlayerController player)
    {
        if (sweepGun == null || sweepInventory == null
            || !ReferenceEquals(player.inventory, sweepInventory)
            || !ReferenceEquals(sweepGun.CurrentOwner, player)
            || sweepGun.PickupObjectId != sweepIds[sweepIndex]
            || Array.IndexOf(sweepOriginal, sweepGun) >= 0) return false;

        // Native DestroyGun resolves the first matching pickup ID.
        int matches = 0;
        foreach (Gun g in sweepInventory.AllGuns)
        {
            if (g == null || g.PickupObjectId != sweepGun.PickupObjectId) continue;
            if (!ReferenceEquals(g, sweepGun)) return false;
            matches++;
        }
        return matches == 1;
    }

    void SweepFailure(Exception error)
    {
        string message = error.GetBaseException().Message;
        sweepError = String.IsNullOrEmpty(sweepError)
            ? message : sweepError + "; " + message;
    }

    void EmitSweepEnd(bool client)
    {
        long elapsed = (long)((watch.Elapsed.TotalSeconds - sweepStarted) * 1000.0);
        string detail = client ? "Protocol acknowledgement only; no client gun created."
            : String.IsNullOrEmpty(sweepError) ? sweepNote : sweepError + "; " + sweepNote;
        EmitEvent("case_end", "{" + sweepFields
            + ",\"status\":" + Quote(client || String.IsNullOrEmpty(sweepError) ? "ok" : "error")
            + ",\"fired\":" + (!client && sweepFired ? "true" : "false")
            + ",\"cleaned\":" + (client || sweepCleaned ? "true" : "false")
            + (client || sweepEffective == -1 ? "" : ",\"effectivePickupObjectId\":"
                + (sweepEffective < 0 ? "null" : sweepEffective.ToString(Invariant)))
            + ",\"elapsedMs\":" + elapsed.ToString(Invariant)
            + ",\"detail\":" + Quote(detail) + "}");
    }

    void NextSweepCase()
    {
        sweepIndex++;
        sweepPhase = 0;
        sweepGun = null;
        sweepOriginal = null;
        sweepInventory = null;
        sweepDeadline = watch.Elapsed.TotalSeconds + 8.0;
        if (sweepIndex == sweepIds.Length) Done();
    }

    void GunSweep(EtgMultiplayerPlugin mod, PlayerController player)
    {
        if (sweepIds == null) InitGunSweep();
        if (sweepIndex >= sweepIds.Length) return;

        bool client = role == "client";
        if (player == null || player.inventory == null || player.CurrentRoom == null
            || Floor() != 1 || !(bool)Member(mod, "sessionStarted")
            || (bool)Member(mod, "IsClient") != client)
            throw new InvalidOperationException("Sweep lost its live Floor 1 session.");

        double now = watch.Elapsed.TotalSeconds;
        int id = sweepIds[sweepIndex];
        string textId = id.ToString(Invariant);
        string suffix = sweepIndex.ToString(Invariant) + ".txt";
        string begin = "sweep-begin-" + suffix;
        string end = "sweep-end-" + suffix;
        string ack = "client-end-" + suffix;

        if (sweepPhase == 0)
        {
            if (!client && sweepIndex == 0)
            {
                if (sweepWarmupUntil <= 0.0) sweepWarmupUntil = now + 3.0;
                if (now < sweepWarmupUntil) return;
            }
            if (client && !SweepSignal(begin, textId)) return;
            sweepStarted = now;
            sweepError = null;
            sweepNote = "";
            sweepFired = sweepAttacked = sweepCleaned = false;
            sweepEffective = -1;
            if (!client) WriteSweepCheckpoint(false);

            Gun prefab = null;
            try { prefab = PickupObjectDatabase.GetById(id) as Gun; }
            catch (Exception e) { SweepFailure(e); }

            sweepFields = "\"caseId\":" + Quote("gun_" + textId)
                + ",\"category\":\"guns\",\"id\":" + textId + ",\"pickupObjectId\":" + textId
                + ",\"name\":" + Quote(prefab == null ? null : prefab.name)
                + ",\"index\":" + sweepIndex.ToString(Invariant)
                + ",\"total\":" + sweepIds.Length.ToString(Invariant);
            EmitEvent("case_begin", "{" + sweepFields + "}");

            if (client)
            {
                sweepPhase = 1;
                sweepDeadline = now + 8.0;
                return;
            }

            OwnFile(begin, textId);
            sweepInventory = player.inventory;
            sweepOriginal = sweepInventory.AllGuns.ToArray();
            try
            {
                if (prefab == null || prefab.PickupObjectId != id)
                    throw new InvalidOperationException("ID does not resolve to the requested Gun.");
                if (sweepInventory.ContainsGun(id))
                    throw new InvalidOperationException("Already owned; refusing to modify starter or existing gun.");
                if (sweepInventory.maxGuns > 0
                    && sweepInventory.GunCountModified >= sweepInventory.maxGuns)
                    throw new InvalidOperationException("Inventory full; refusing to drop an existing gun.");

                Gun added = sweepInventory.AddGunToInventory(prefab, true);
                if (added == null || ReferenceEquals(added, prefab)
                    || Array.IndexOf(sweepOriginal, added) >= 0)
                    throw new InvalidOperationException("No new owned clone returned.");
                sweepGun = added;
                if (!OwnsSweepGun(player) || !ReferenceEquals(player.CurrentGun, sweepGun))
                    throw new InvalidOperationException("Clone ownership or equip check failed.");
                sweepGun.PostProcessProjectile += SweepProjectile;
                sweepPhase = 1;
            }
            catch (Exception e)
            {
                SweepFailure(e);
                sweepPhase = 3;
                sweepDue = now;
            }
            return;
        }

        if (client)
        {
            if (sweepPhase == 1)
            {
                if (!SweepSignal(end, textId)) return;
                sweepDue = now + .15;
                sweepPhase = 2;
                return;
            }
            if (now < sweepDue) return;
            EmitSweepEnd(true);
            OwnFile(ack, textId);
            NextSweepCase();
            return;
        }

        if (sweepPhase == 1 || sweepPhase == 2)
        {
            try
            {
                if (!OwnsSweepGun(player) || !ReferenceEquals(player.CurrentGun, sweepGun))
                    throw new InvalidOperationException("Owned clone changed during attack.");
                if (sweepPhase == 1)
                {
                    if (!sweepAttacked)
                    {
                        sweepAttacked = true;
                        InstallSweepGuard();
                        sweepHoldGun = sweepGun;
                        Gun.AttackResult result = sweepGun.Attack();
                        sweepNote = "Attack=" + result;
                        double holdSec = .45;
                        if (sweepGun.DefaultModule != null && sweepGun.DefaultModule.shootStyle == ProjectileModule.ShootStyle.Charged)
                        {
                            double need = 1.4;
                            if (sweepGun.DefaultModule.chargeProjectiles != null)
                            {
                                float minCharge = float.MaxValue;
                                for (int ci = 0; ci < sweepGun.DefaultModule.chargeProjectiles.Count; ci++)
                                {
                                    ProjectileModule.ChargeProjectile cp = sweepGun.DefaultModule.chargeProjectiles[ci];
                                    if (cp != null && cp.Projectile != null && cp.ChargeTime < minCharge)
                                        minCharge = cp.ChargeTime;
                                }
                                if (minCharge < float.MaxValue)
                                    need = Math.Max(.6, Math.Min(4.5, minCharge + .35));
                            }
                            holdSec = need;
                        }
                        sweepDue = now + holdSec;
                        return;
                    }
                    if (now < sweepDue)
                    {
                        sweepGun.ContinueAttack();
                        if (!sweepFired && sweepGun.DefaultModule != null
                            && sweepGun.DefaultModule.shootStyle == ProjectileModule.ShootStyle.Beam
                            && UnityEngine.Object.FindObjectOfType<BeamController>() != null)
                        {
                            sweepFired = true;
                        }
                        return;
                    }
                    sweepPhase = 2;
                }
                sweepHoldGun = null;
                sweepGun.CeaseAttack();
                bool reload = sweepGun.Reload();
                sweepNote += "; Reload=" + reload;
                sweepDue = now + .45;
                sweepPhase = 3;
            }
            catch (Exception e)
            {
                sweepHoldGun = null;
                SweepFailure(e);
                sweepPhase = 3;
                sweepDue = now;
            }
            return;
        }

        if (sweepPhase == 3)
        {
            if (now < sweepDue) return;
            if (!ReferenceEquals(sweepGun, null))
            {
                try
                {
                    if (!OwnsSweepGun(player))
                        throw new InvalidOperationException("Clone lost or ownership ambiguous.");
                    sweepGun.CeaseAttack(false);
                }
                catch (Exception e) { SweepFailure(e); }

                try
                {
                    if (!OwnsSweepGun(player))
                        throw new InvalidOperationException("Refusing to destroy an unverified gun.");
                    sweepGun.PostProcessProjectile -= SweepProjectile;
                    sweepInventory.DestroyGun(sweepGun);
                }
                catch (Exception e) { SweepFailure(e); }
            }
            sweepPhase = 4;
            return; // Unity Destroy is deferred; verify on the next frame.
        }

        if (sweepPhase == 4)
        {
            sweepCleaned = sweepGun == null
                && ReferenceEquals(player.inventory, sweepInventory)
                && sweepInventory.AllGuns.Count == sweepOriginal.Length;
            for (int i = 0; sweepCleaned && i < sweepOriginal.Length; i++)
                sweepCleaned = sweepOriginal[i] != null
                    && ReferenceEquals(sweepInventory.AllGuns[i], sweepOriginal[i]);

            if (!sweepCleaned) SweepFailure(new InvalidOperationException("Inventory cleanup unverified."));
            if (!sweepFired && String.IsNullOrEmpty(sweepError))
                SweepFailure(new InvalidOperationException("No native projectile observed."));
            EmitSweepEnd(false);
            OwnFile(end, textId);
            sweepDeadline = watch.Elapsed.TotalSeconds + 8.0;
            sweepPhase = 5;
            return;
        }

        if (sweepPhase == 5)
        {
            if (!SweepSignal(ack, textId)) return;
            if (!sweepCleaned)
                throw new InvalidOperationException("Unsafe inventory state; aborting shard.");
            // Completed means both case_end records exist, not that the case passed.
            WriteSweepCheckpoint(true);
            NextSweepCase();
        }
    }

    IEnumerator synRun;
    int synProj;
    void SynProjectile(Projectile x) { if (x != null) synProj++; }
    double SynNow { get { return watch.Elapsed.TotalSeconds; } }
    static void CheckSyn(bool ok, string msg)
    {
        if (!ok) throw new InvalidOperationException(msg);
    }
    static string SynBool(bool b) { return b ? "true" : "false"; }

    void SynergySweep(EtgMultiplayerPlugin mod, PlayerController p)
    {
        try
        {
            CheckSyn((bool)Member(mod, "sessionStarted") && p != null && p.inventory != null,
                "Lost synergy session");
            if (synRun == null) synRun = SynCases(mod, p);
            if (!synRun.MoveNext()) Done();
        }
        catch (Exception e)
        {
            sweepHoldGun = null;
            IDisposable d = synRun as IDisposable;
            if (d != null) d.Dispose();
            Failed(e);
        }
    }

    IEnumerator SynCases(EtgMultiplayerPlugin mod, PlayerController p)
    {
        string raw = Env("SYNERGY_SPECS") ?? "";
        string[] specs = raw.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
        CheckSyn(specs.Length > 0 && specs.Length <= 500, "Bad synergy specs count");
        var used = new HashSet<int>();
        bool client = role == "client";
        if (!client)
        {
            double warm = SynNow + 3.0;
            while (SynNow < warm) yield return null;
        }
        for (int i = 0; i < specs.Length; i++)
        {
            string key = specs[i].Trim();
            CheckSyn(Regex.IsMatch(key, @"\A[0-9]+:[0-9]+:[0-9]+\z"), "Bad spec: " + key);
            int[] v = key.Split(':').Select(x => int.Parse(x, Invariant)).ToArray();
            int s = v[0], a = v[1], b = v[2];
            CheckSyn(used.Add(s) && a != b
                && s < GameManager.Instance.SynergyManager.synergies.Length, "Bad IDs: " + key);
            string f = i.ToString(Invariant) + ".txt";
            string j = "{\"caseId\":\"syn_" + s.ToString(Invariant) + "\",\"category\":\"synergies\""
                + ",\"synergyIndex\":" + s.ToString(Invariant) + ",\"primaryGunId\":" + a.ToString(Invariant)
                + ",\"partnerId\":" + b.ToString(Invariant) + ",\"index\":" + i.ToString(Invariant)
                + ",\"total\":" + specs.Length.ToString(Invariant);
            double start = SynNow;
            sweepDeadline = start + 25.0;
            if (client)
            {
                while (!SweepSignal("syn-begin-" + f, key)) yield return null;
                EmitEvent("case_begin", j + "}");
                while (!SweepSignal("syn-action-" + f, key)) yield return null;
                EmitEvent("syn_action", j + "}");
                OwnFile("syn-ready-" + f, key);
                while (!SweepSignal("syn-end-" + f, key)) yield return null;
                double tail = SynNow + 0.15;
                while (SynNow < tail) yield return null;
                EmitEvent("case_end", j + ",\"status\":\"ok\"}");
                OwnFile("syn-ack-" + f, key);
                continue;
            }

            var inv = p.inventory;
            var guns = inv.AllGuns.ToArray();
            var pass = p.passiveItems.ToArray();
            var acts = p.activeItems.ToArray();
            var original = p.CurrentGun;
            var oldSyn = p.ActiveExtraSynergies.OrderBy(x => x).ToArray();
            Gun prefab = PickupObjectDatabase.GetById(a) as Gun;
            PickupObject partner = PickupObjectDatabase.GetById(b);
            CheckSyn(prefab != null && partner != null && original != null && !inv.DualWielding
                && !p.HasPickupID(a) && !p.HasPickupID(b)
                && (partner is Gun || partner is PassiveItem || partner is PlayerItem)
                && (!(partner is PlayerItem) || acts.Length < p.maxActiveItemsHeld)
                && (inv.maxGuns <= 0 || inv.GunCountModified + (partner is Gun ? 2 : 1) <= inv.maxGuns),
                "Unsafe inventory for " + key);
            EmitEvent("case_begin", j + "}");
            OwnFile("syn-begin-" + f, key);
            Gun g = inv.AddGunToInventory(prefab, true);
            CheckSyn(g != null && g != prefab && !guns.Contains(g)
                && g.PickupObjectId == a && p.CurrentGun == g, "Primary not owned");
            Gun other = null;
            PassiveItem pi = null;
            PlayerItem ai = null;
            bool baseline = false, activeSyn = false;
            int baseId = -1, eff = -1, sec = -1, baseCount = 0, beams = 0, hover = 0;
            double due;
            InstallSweepGuard();
            g.PostProcessProjectile += SynProjectile;
            try
            {
                for (int phase = 0; phase < 2; phase++)
                {
                    if (phase == 1)
                    {
                        CheckSyn(!p.HasPickupID(b), "Partner already present");
                        if (partner is Gun)
                        {
                            other = inv.AddGunToInventory((Gun)partner, false);
                            CheckSyn(other != null && other != partner && !guns.Contains(other)
                                && other.PickupObjectId == b, "Partner gun");
                        }
                        else
                        {
                            LootEngine.GivePrefabToPlayer(partner.gameObject, p);
                            if (partner is PassiveItem)
                                pi = p.passiveItems.Except(pass).FirstOrDefault(x => x.PickupObjectId == b);
                            else
                                ai = p.activeItems.Except(acts).FirstOrDefault(x => x.PickupObjectId == b);
                        }
                    }
                    p.stats.RecalculateStats(p, false, false);
                    due = SynNow + 0.35;
                    while (SynNow < due || g.IsReloading) yield return null;
                    if (phase == 1 && inv.DualWielding && other != null
                        && p.CurrentSecondaryGun == g && p.CurrentGun == other)
                    {
                        inv.SwapDualGuns();
                        yield return null;
                    }
                    CheckSyn(g != null && p.CurrentGun == g && g.CurrentOwner == p, "Primary changed");
                    bool on = p.ActiveExtraSynergies != null && p.ActiveExtraSynergies.Contains(s);
                    if (phase == 0)
                    {
                        baseline = on;
                        baseId = (int)EffectiveMethod.Invoke(mod, new object[] { g });
                    }
                    else
                    {
                        activeSyn = on;
                        if (g.GetComponent<GunFormeSynergyProcessor>() != null
                            && g.ClipShotsRemaining == g.ClipCapacity
                            && g.OnReloadPressed != null)
                        {
                            g.OnReloadPressed(p, g, true);
                            yield return null;
                        }
                        eff = (int)EffectiveMethod.Invoke(mod, new object[] { g });
                        sec = p.CurrentSecondaryGun != null ? p.CurrentSecondaryGun.PickupObjectId : -1;
                        OwnFile("syn-action-" + f, key);
                        while (!SweepSignal("syn-ready-" + f, key)) yield return null;
                    }
                    synProj = 0;
                    sweepHoldGun = g;
                    Gun secGun = (phase == 1 && inv.DualWielding) ? p.CurrentSecondaryGun : null;
                    double atkDue = SynNow + 2.5;
                    Gun.AttackResult ar = g.Attack();
                    while ((ar == Gun.AttackResult.OnCooldown || g.IsReloading) && SynNow < atkDue)
                    {
                        yield return null;
                        ar = g.Attack();
                    }
                    CheckSyn(ar == Gun.AttackResult.Success, "Attack " + ar);
                    if (secGun != null) secGun.Attack();
                    due = SynNow + (g.DefaultModule != null && g.DefaultModule.shootStyle == ProjectileModule.ShootStyle.Charged
                        ? 1.4 : (phase == 0 ? 0.35 : 0.45));
                    while (SynNow < due)
                    {
                        g.ContinueAttack();
                        if (secGun != null) secGun.ContinueAttack();
                        if (phase == 1 && g.ActiveBeams != null)
                            beams = Math.Max(beams, g.ActiveBeams.Count);
                        yield return null;
                    }
                    sweepHoldGun = null;
                    g.CeaseAttack(true);
                    if (secGun != null) secGun.CeaseAttack(true);
                    bool hasReloadSyn = phase == 1 && (g.GetComponent<FireOnReloadSynergyProcessor>() != null
                        || (pi != null && pi.GetComponent<FireOnReloadSynergyProcessor>() != null));
                    if (hasReloadSyn && g.ClipShotsRemaining > 0)
                    {
                        g.ClipShotsRemaining = 0;
                    }
                    g.Reload();
                    if (hasReloadSyn && g.IsReloading && g.OnReloadPressed != null)
                    {
                        g.OnReloadPressed(p, g, true);
                    }
                    due = SynNow + (phase == 1 ? 0.5 : 0.35);
                    while (SynNow < due) yield return null;
                    if (phase == 0) baseCount = synProj;
                }
                hover = UnityEngine.Object.FindObjectsOfType<HoveringGunController>().Length;
                OwnFile("syn-end-" + f, key);
                while (!SweepSignal("syn-ack-" + f, key)) yield return null;
            }
            finally
            {
                sweepHoldGun = null;
                if (g != null) g.PostProcessProjectile -= SynProjectile;
            }

            CheckSyn(p.inventory == inv, "Inventory changed");
            if (other != null)
            {
                CheckSyn(inv.AllGuns.Single(x => x.PickupObjectId == b) == other, "Partner changed");
                inv.DestroyGun(other);
            }
            if (pi != null && p.passiveItems.Contains(pi))
            {
                p.RemovePassiveItem(b);
            }
            if (ai != null && p.activeItems.Contains(ai))
            {
                p.RemoveActiveItem(b);
            }
            p.stats.RecalculateStats(p, false, false);
            yield return null;
            yield return null;
            CheckSyn(g != null && inv.AllGuns.Single(x => x.PickupObjectId == a) == g, "Primary changed");
            inv.DestroyGun(g);
            if (original != null && inv.AllGuns.Contains(original) && p.CurrentGun != original)
                inv.ChangeGun(inv.AllGuns.IndexOf(original) - inv.AllGuns.IndexOf(p.CurrentGun));
            p.stats.RecalculateStats(p, false, false);
            due = SynNow + 0.25;
            while (SynNow < due) yield return null;
            bool off = p.ActiveExtraSynergies != null && !p.ActiveExtraSynergies.Contains(s);
            bool clean = g == null && inv.AllGuns.SequenceEqual(guns)
                && p.passiveItems.SequenceEqual(pass) && p.activeItems.SequenceEqual(acts)
                && original != null && p.CurrentGun == original && !inv.DualWielding
                && p.ActiveExtraSynergies != null
                && p.ActiveExtraSynergies.OrderBy(x => x).SequenceEqual(oldSyn);
            bool ok = !baseline && activeSyn && off && clean;
            EmitEvent("case_end", j + ",\"status\":" + Quote(ok ? "ok" : "error")
                + ",\"baselineActive\":" + SynBool(baseline) + ",\"synergyActive\":" + SynBool(activeSyn)
                + ",\"deactivated\":" + SynBool(off) + ",\"cleaned\":" + SynBool(clean)
                + ",\"baseEffId\":" + baseId.ToString(Invariant) + ",\"synEffId\":" + eff.ToString(Invariant)
                + ",\"hostSecondaryId\":" + sec.ToString(Invariant)
                + ",\"baseProjCount\":" + baseCount.ToString(Invariant) + ",\"synProjCount\":" + synProj.ToString(Invariant)
                + ",\"hostBeamCount\":" + beams.ToString(Invariant) + ",\"hostHoverCount\":" + hover.ToString(Invariant)
                + ",\"elapsedMs\":" + ((long)((SynNow - start) * 1000.0)).ToString(Invariant)
                + ",\"detail\":" + Quote(ok ? "" : "Activation or restoration failed") + "}");
            CheckSyn(clean, "Contaminated shard after " + key);
        }
    }

    IEnumerator pickupRun;
    static readonly MethodInfo PickupOwner = AccessTools.Method(typeof(EtgMultiplayerPlugin),
        "ParticipantForSlot", new[] { typeof(int) });
    static readonly MethodInfo PickupRetire = AccessTools.Method(typeof(EtgMultiplayerPlugin), "CommitHostPickup");
    static readonly MethodInfo CoinRetire = AccessTools.Method(typeof(EtgMultiplayerPlugin), "TryExpireWorldCoin");
    static readonly MethodInfo OrdinaryPickupKey = AccessTools.Method(typeof(EtgMultiplayerPlugin),
        "IsOrdinarySharedKey", new[] { typeof(PickupObject) });

    sealed class PickupLabBinding
    {
        internal object Entry;
        internal PickupObject View;
        internal DebrisObject Debris;
        internal int ObjectId;
        internal bool Visible
        {
            get { return View != null && View.gameObject.activeInHierarchy && View.sprite != null
                && View.sprite.renderer != null && View.sprite.renderer.enabled; }
        }
        internal bool Alive { get { return View != null || Debris != null; } }

        internal static PickupLabBinding Read(object entry, int id)
        {
            PickupObject view = Member(entry, "pickup") as PickupObject;
            CheckSyn(view != null && view.PickupObjectId == id, "Wrong native pickup object for ID " + id);
            return new PickupLabBinding { Entry = entry, View = view, ObjectId = view.GetInstanceID(),
                Debris = view.GetComponentInParent<DebrisObject>() };
        }
    }

    sealed class PickupLabResource : IDisposable
    {
        readonly PlayerController player;
        readonly string kind;
        readonly bool actor;
        readonly float savedHealth, savedArmor;
        Gun oldGun, testGun;
        int savedAmmo;
        bool ownTestGun, restoreAmmo;
        internal float Capacity = -1f;

        internal PickupLabResource(PlayerController p, string kind, bool actor)
        {
            player = p; this.kind = kind; this.actor = actor;
            savedHealth = p.healthHaver.GetCurrentHealth(); savedArmor = p.healthHaver.Armor;
        }

        internal void Prepare(float amount, bool full)
        {
            if (!actor) return;
            if (kind == "heart")
            {
                Capacity = player.healthHaver.GetMaxHealth();
                CheckSyn(!player.HealthAndArmorSwapped && Capacity > amount
                    && !player.HasActiveBonusSynergy(CustomSynergyType.COIN_KING_OF_HEARTS),
                    "Unsafe heart fixture");
                // Cap health only in the isolated lab; never damage or kill the player.
                player.healthHaver.ForceSetCurrentHealth(full ? Capacity : Capacity - amount);
            }
            else if (kind == "armor")
                CheckSyn(!player.HealthAndArmorSwapped, "Unsafe armor fixture");
            else if (kind == "ammo")
            {
                oldGun = player.CurrentGun;
                GunInventory inv = player.inventory;
                CheckSyn(inv != null && oldGun != null && !inv.DualWielding, "Unsafe ammo inventory");
                testGun = oldGun;
                if (!FiniteAmmoGun(testGun))
                {
                    const int labGunId = 51; // Regular Shotgun; no shots are fired by this scenario.
                    Gun prefab = PickupObjectDatabase.GetById(labGunId) as Gun;
                    CheckSyn(FiniteAmmoGun(prefab) && !player.HasPickupID(labGunId)
                        && !inv.AllGuns.Any(x => x != null && x.PickupObjectId == labGunId)
                        && (inv.maxGuns <= 0 || inv.GunCountModified < inv.maxGuns), "No safe finite-ammo gun");
                    testGun = inv.AddGunToInventory(prefab, true);
                    ownTestGun = testGun != null && testGun != prefab && testGun != oldGun
                        && testGun.PickupObjectId == labGunId;
                    CheckSyn(ownTestGun && testGun.CurrentOwner == player, "Finite-ammo fixture was not equipped");
                }
                CheckSyn(FiniteAmmoGun(testGun) && player.CurrentGun == testGun
                    && testGun.AdjustedMaxAmmo > 1, "Invalid finite-ammo fixture");
                savedAmmo = testGun.CurrentAmmo;
                restoreAmmo = !ownTestGun;
                Capacity = testGun.AdjustedMaxAmmo;
                testGun.CurrentAmmo = (int)Capacity - (full ? 0 : Math.Min(5, (int)Capacity - 1));
            }
        }

        static bool FiniteAmmoGun(Gun g)
        {
            return g != null && g.CanGainAmmo && !g.InfiniteAmmo && !g.RequiresFundsToShoot;
        }

        internal float Read()
        {
            if (kind == "key") return player.carriedConsumables.KeyBullets;
            if (kind == "coin") return player.carriedConsumables.Currency;
            if (kind == "heart") return player.healthHaver.GetCurrentHealth();
            if (kind == "armor") return player.healthHaver.Armor;
            if (actor) CheckSyn(testGun != null && player.CurrentGun == testGun, "Ammo fixture changed");
            return player.CurrentGun == null ? -1f : player.CurrentGun.CurrentAmmo;
        }

        public void Dispose()
        {
            if (!actor || player == null || player.healthHaver == null) return;
            if (kind == "armor") player.healthHaver.Armor = savedArmor;
            else if (kind == "heart" && !player.healthHaver.IsDead)
                player.healthHaver.ForceSetCurrentHealth(savedHealth);
            else if (kind == "ammo")
            {
                if (restoreAmmo && testGun != null) testGun.CurrentAmmo = savedAmmo;
                if (!ownTestGun || testGun == null) return;
                GunInventory inv = player.inventory;
                CheckSyn(inv != null && oldGun != null && inv.AllGuns.Contains(oldGun)
                    && inv.AllGuns.Contains(testGun) && inv.AllGuns.Count(x =>
                        x != null && x.PickupObjectId == testGun.PickupObjectId) == 1,
                    "Ammo fixture ownership changed; refusing to remove any other gun");
                inv.DestroyGun(testGun);
                if (player.CurrentGun != oldGun)
                {
                    int from = inv.AllGuns.IndexOf(player.CurrentGun);
                    int to = inv.AllGuns.IndexOf(oldGun);
                    CheckSyn(from >= 0 && to >= 0, "Cannot restore former current gun");
                    inv.ChangeGun(to - from);
                }
                CheckSyn(!inv.AllGuns.Contains(testGun) && player.CurrentGun == oldGun,
                    "Ammo fixture not cleaned");
            }
        }
    }

    static object PickupProbe(string name, params object[] args)
    {
        Type type = AccessTools.TypeByName("RuntimeDiffProbe");
        MethodInfo method = type == null ? null : type.GetMethod(name, Static);
        if (method == null) throw new MissingMethodException("RuntimeDiffProbe", name);
        return method.Invoke(null, args);
    }

    void PickupSweep(EtgMultiplayerPlugin mod, PlayerController player)
    {
        try
        {
            if (PeerFile("host-pickup-stop.txt") || PeerFile("client-pickup-stop.txt"))
            {
                StopPickupIterator();
                Done();
                return;
            }
            CheckSyn((bool)Member(mod, "sessionStarted") && !player.IsGhost && player.healthHaver != null
                && !player.healthHaver.IsDead && player.carriedConsumables != null, "Lost pickup test player/session");
            if (pickupRun == null) pickupRun = PickupCases(mod, player);
            if (!pickupRun.MoveNext()) { StopPickupIterator(); Done(); }
        }
        catch (TimeoutException e)
        {
            StopPickupIterator();
            EmitEvent("pickup_incomplete", "{\"detail\":" + Quote(e.Message) + "}");
            OwnFile(role + "-pickup-stop.txt", "incomplete");
            Done();
        }
    }

    void StopPickupIterator()
    {
        IDisposable d = pickupRun as IDisposable;
        pickupRun = null;
        if (d != null) d.Dispose();
        Release();
    }

    IEnumerator PickupCases(EtgMultiplayerPlugin mod, PlayerController player)
    {
        string[] tokens = (Env("PICKUP_IDS") ?? "").Split(',');
        int[] ids = new int[tokens.Length];
        CheckSyn(ids.Length > 0 && ids.Length <= 64, "Invalid pickup roster length");
        var unique = new HashSet<int>();
        for (int i = 0; i < ids.Length; i++)
            CheckSyn(Int32.TryParse(tokens[i], NumberStyles.None, Invariant, out ids[i])
                && unique.Add(ids[i]), "Invalid or repeated pickup ID: " + tokens[i]);
        double warm = SynNow + 3.0;
        while (SynNow < warm) yield return null;
        if (!(bool)PickupProbe("PickupReady")) throw new TimeoutException("Pickup probe hooks are unavailable");
        RoomHandler room = player.CurrentRoom;
        for (int i = 0; i < ids.Length; i++)
        {
            string[] phases = ids[i] == 73 || ids[i] == 78
                ? new[] { "host", "client", "full-host", "full-client" } : new[] { "host", "client" };
            foreach (string phase in phases)
            {
                List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
                CheckSyn(player.CurrentRoom == room && !player.IsInputOverridden && !room.IsSealed
                    && (enemies == null || enemies.Count == 0), "Pickup sweep requires the safe starting room");
                IEnumerator item = PickupPhase(mod, player, room, ids[i], i, phase);
                try { while (item.MoveNext()) yield return null; }
                finally { IDisposable disposable = item as IDisposable; if (disposable != null) disposable.Dispose(); }
            }
        }
    }

    static string PickupNum(float value)
    {
        if (Single.IsNaN(value) || Single.IsInfinity(value)) throw new InvalidOperationException("Non-finite pickup resource");
        return value.ToString("R", Invariant);
    }

    static bool ClosePickup(float a, float b) { return Mathf.Abs(a - b) < 0.001f; }

    string PickupRead(string file)
    {
        if (SynNow > sweepDeadline) throw new TimeoutException("Pickup handshake timeout: " + file);
        if (!PeerFile(file)) return null;
        string path = Path.Combine(shared, file);
        RequirePath(path, path);
        return File.ReadAllText(path);
    }

    static readonly Vector2[] PickupDirections = { Vector2.right, Vector2.left, Vector2.up, Vector2.down,
        new Vector2(1, 1).normalized, new Vector2(-1, 1).normalized,
        new Vector2(1, -1).normalized, new Vector2(-1, -1).normalized };

    static IEnumerable<Vector2> PickupCells(RoomHandler room, Vector2 center, float[] lengths)
    {
        foreach (float length in lengths)
            foreach (Vector2 dir in PickupDirections)
            {
                IntVector2? cell = room.GetNearestAvailableCell(center + dir * length,
                    new IntVector2(1, 1), CellTypes.FLOOR);
                if (!cell.HasValue) continue;
                Vector2 at = cell.Value.ToVector2() + new Vector2(0.5f, 0.5f);
                if (GameManager.Instance.Dungeon.GetRoomFromPosition(at.ToIntVector2()) == room) yield return at;
            }
    }

    static Vector2 PickupSpawnPoint(RoomHandler room, Vector2 actorPos, Vector2 observerPos, bool coin)
    {
        Vector2 center = coin ? actorPos : (actorPos + observerPos) * 0.5f;
        foreach (Vector2 at in PickupCells(room, center, coin ? new[] { 5f, 4.5f, 4f } : new[] { 4f, 3f, 5f }))
        {
            float a = Vector2.Distance(at, actorPos), b = Vector2.Distance(at, observerPos);
            // Keep a native moving coin away until both probes bind, then the
            // designated actor approaches it. Don't touch the production magnet.
            if (coin ? a >= 3.85f && a < 6f && b > a + 0.75f
                : a >= 2.5f && b >= 2.5f && a < 7f && b < 7f) return at;
        }
        throw new TimeoutException("No safe ground cell away from both players");
    }

    static object PickupNetKey(bool coin, long id)
    {
        return coin ? (object)checked((uint)id) : (object)checked((int)id);
    }

    static bool PickupRetired(bool host, bool coin, IDictionary table, long id)
    {
        return host || coin ? !table.Contains(PickupNetKey(coin, id))
            : (bool)PickupProbe("PickupRemoveSeen", checked((int)id));
    }

    void RetireLabPickup(EtgMultiplayerPlugin mod, IDictionary table, bool coin, long id, PickupLabBinding binding)
    {
        object current = table[PickupNetKey(coin, id)];
        if (current == null) return;
        CheckSyn(ReferenceEquals(current, binding.Entry), "Refusing to retire a different world object");
        if (coin) CoinRetire.Invoke(mod, new object[] { current, true });
        else PickupRetire.Invoke(mod, new object[] { current, Byte.MaxValue });
    }

    IEnumerator PickupPhase(EtgMultiplayerPlugin mod, PlayerController player, RoomHandler room,
        int id, int index, string phase)
    {
        bool host = role == "host", full = phase.StartsWith("full-", StringComparison.Ordinal);
        string actorRole = full ? phase.Substring(5) : phase;
        bool actor = role == actorRole;
        string tag = "pickup_" + id.ToString(Invariant) + "_" + phase;
        string other = host ? "client" : "host";
        string fields = "{\"caseId\":" + Quote(tag) + ",\"pickupObjectId\":" + id.ToString(Invariant)
            + ",\"index\":" + index.ToString(Invariant) + ",\"phase\":" + Quote(phase);
        PickupObject prefab = PickupObjectDatabase.GetById(id);
        var keyPickup = prefab as KeyBulletPickup;
        var money = prefab as CurrencyPickup;
        var health = prefab as HealthPickup;
        var ammo = prefab as AmmoPickup;
        bool coin = money != null && !money.IsMetaCurrency && money.currencyValue > 0;
        bool sharedKey = keyPickup != null && (bool)OrdinaryPickupKey.Invoke(null, new object[] { keyPickup });
        string kind = sharedKey ? "key" : coin ? "coin" : health != null && health.armorAmount > 0
            && health.healAmount <= 0f ? "armor" : health != null && health.healAmount > 0f && health.armorAmount == 0
            ? "heart" : ammo != null && ammo.mode == AmmoPickup.AmmoPickupMode.FULL_AMMO ? "ammo" : null;
        if (kind == null) throw new TimeoutException("Unsupported native pickup in sweep: " + id);
        bool personal = kind != "key" && !coin;
        float amount = sharedKey ? keyPickup.numberKeyBullets : coin ? money.currencyValue
            : kind == "armor" ? health.armorAmount : kind == "heart" ? health.healAmount : 0f;
        fields += ",\"kind\":" + Quote(kind) + ",\"actor\":" + Quote(actorRole)
            + ",\"ownership\":" + Quote(personal ? "personal" : "shared");

        IDictionary table = (IDictionary)Member(mod, coin ? "worldCoins" : "netPickupsById");
        IDictionary reverse = (IDictionary)Member(mod, coin ? "coinIdByObject" : "netPickupsByObject");
        Vector2 anchor = player.CenterPosition;
        int slot = host ? 0 : (byte)Member(mod, "mySlot");
        CheckSyn(host || slot > 0, "Missing client's assigned slot");
        sweepDeadline = SynNow + 17.0;
        using (var resource = new PickupLabResource(player, kind, actor))
        {
            resource.Prepare(amount, full);
            // Health uses native collision, not the dispenser's Interact path.
            int stockBefore = HeartDispenser.CurrentHalfHeartsStored;
            if (coin)
            {
                if (actor)
                    OwnFile(tag + ".collector", PickupNum(anchor.x) + "|" + PickupNum(anchor.y));
                else
                {
                    string marker;
                    while ((marker = PickupRead(tag + ".collector")) == null) yield return null;
                    string[] coords = marker.Split('|');
                    CheckSyn(coords.Length == 2, "Invalid coin collector position");
                    Vector2 collectorAt = new Vector2(Single.Parse(coords[0], Invariant), Single.Parse(coords[1], Invariant));
                    CheckSyn(IsFiniteVec(collectorAt), "Non-finite coin collector position");
                    if ((player.CenterPosition - collectorAt).sqrMagnitude < 9f)
                    {
                        Vector2? sideline = null;
                        foreach (Vector2 cell in PickupCells(room, collectorAt, new[] { 3.5f, 4.5f }))
                            if ((cell - collectorAt).sqrMagnitude >= 9f && (cell - anchor).sqrMagnitude < 49f)
                            { sideline = cell; break; }
                        if (!sideline.HasValue) throw new TimeoutException("No safe coin observation position");
                        double until = SynNow + 3.0;
                        while ((player.CenterPosition - sideline.Value).sqrMagnitude > 0.20f)
                        {
                            if (SynNow > until) throw new TimeoutException("Could not reach coin observation position");
                            Move(player, sideline.Value);
                            yield return null;
                        }
                        Release();
                        anchor = player.CenterPosition;
                    }
                }
            }
            float before = resource.Read(), expected = full || (personal && !actor) ? 0f
                : kind == "ammo" ? resource.Capacity - before : amount;
            CheckSyn(full || (personal && !actor) || expected > 0f, "Pickup setup failed to produce a deficit");
            EmitEvent("case_begin", fields + "}");
            OwnFile(tag + "." + role + ".ready", slot.ToString(Invariant) + "|" + PickupNum(anchor.x) + "|" + PickupNum(anchor.y));
            string peer;
            while ((peer = PickupRead(tag + "." + other + ".ready")) == null) yield return null;
            string[] info = peer.Split('|');
            int peerSlot = Int32.Parse(info[0], Invariant);
            int clientSlot = host ? peerSlot : slot;
            int actorSlot = actorRole == "host" ? 0 : clientSlot;
            CheckSyn(info.Length == 3 && clientSlot > 0 && clientSlot < Byte.MaxValue
                && (host || peerSlot == 0), "Wrong role slot in pickup handshake");
            long hostId = 0, clientId = 0;
            PickupLabBinding hostBinding = null, hostChild = null;
            if (host)
            {
                Vector2 peerAt = new Vector2(Single.Parse(info[1], Invariant), Single.Parse(info[2], Invariant));
                CheckSyn(IsFiniteVec(peerAt), "Invalid peer position");
                Vector2 at = PickupSpawnPoint(room, actor ? anchor : peerAt, actor ? peerAt : anchor, coin);
                DebrisObject spawned = LootEngine.SpawnItem(prefab.gameObject, at, Vector2.zero, 0f,
                    true, false, true);
                PickupObject original = spawned == null ? null : spawned.GetComponentInChildren<PickupObject>();
                CheckSyn(original != null && original != prefab && original.PickupObjectId == id, "No real ground drop");
                int originalId = original.GetInstanceID();
                while (hostId == 0 || clientId == 0)
                {
                    if (SynNow > sweepDeadline) throw new TimeoutException("Native pickup did not receive all network IDs: " + id);
                    object record = reverse[originalId];
                    if (record != null)
                    {
                        hostId = coin ? (uint)record : (long)(int)Member(record, "netId");
                        clientId = personal ? (int)PickupProbe("PickupChildNetId", originalId) : hostId;
                        CheckSyn(clientId >= 0, "Ambiguous personal pickup origin");
                    }
                    if (hostId == 0 || clientId == 0) yield return null;
                }
                object hostEntry = table[PickupNetKey(coin, hostId)];
                object clientEntry = table[PickupNetKey(coin, clientId)];
                CheckSyn(hostEntry != null && clientEntry != null, "Prematurely missing native spawn");
                hostBinding = PickupLabBinding.Read(hostEntry, id);
                CheckSyn(ReferenceEquals(hostBinding.View, original), "Wrong host pickup instance");
                if (personal)
                {
                    hostChild = PickupLabBinding.Read(clientEntry, id);
                    Guid hostOwner = (Guid)PickupOwner.Invoke(mod, new object[] { 0 });
                    Guid clientOwner = (Guid)PickupOwner.Invoke(mod, new object[] { clientSlot });
                    CheckSyn(hostId != clientId && hostOwner != Guid.Empty && clientOwner != Guid.Empty
                        && hostOwner != clientOwner && (Guid)Member(hostEntry, "owner") == hostOwner
                        && (Guid)Member(clientEntry, "owner") == clientOwner && !hostChild.Visible,
                        "Personal drop ownership does not match both participants");
                }
                else if (!coin) CheckSyn((Guid)Member(hostEntry, "owner") == Guid.Empty, "Key is not public");
                OwnFile(tag + ".net", hostId.ToString(Invariant) + "|" + clientId.ToString(Invariant));
            }
            else
            {
                string marker;
                while ((marker = PickupRead(tag + ".net")) == null) yield return null;
                string[] pair = marker.Split('|');
                hostId = Int64.Parse(pair[0], Invariant); clientId = Int64.Parse(pair[1], Invariant);
                CheckSyn(pair.Length == 2 && hostId > 0 && clientId > 0 && personal == (hostId != clientId),
                    "Invalid pickup network binding");
            }
            long localId = host ? hostId : clientId, target = actorRole == "host" ? hostId : clientId;
            PickupLabBinding local = hostBinding;
            while (local == null || !local.Visible || (local.Debris != null && !local.Debris.Static))
            {
                if (SynNow > sweepDeadline) throw new TimeoutException("Network pickup is not grounded/visible: " + localId);
                object entry = table[PickupNetKey(coin, localId)];
                if (!host && entry != null && Member(entry, "pickup") as PickupObject != null)
                    local = PickupLabBinding.Read(entry, id);
                yield return null;
            }
            CheckSyn(GameManager.Instance.Dungeon.GetRoomFromPosition(((Vector2)local.View.transform.position).ToIntVector2()) == room,
                "Bound pickup is outside the test room");
            if (!host && personal)
                CheckSyn((Guid)Member(local.Entry, "owner") == (Guid)Member(mod, "participantId")
                    && !table.Contains(PickupNetKey(false, hostId)), "Personal pickup visibility leaked");
            string idsFields = fields + ",\"domain\":" + Quote(coin ? "coin" : "pickup")
                + ",\"hostNetId\":" + hostId.ToString(Invariant) + ",\"clientNetId\":" + clientId.ToString(Invariant)
                + ",\"netId\":" + localId.ToString(Invariant) + ",\"targetNetId\":" + target.ToString(Invariant)
                + ",\"actorSlot\":" + actorSlot.ToString(Invariant) + ",\"objectId\":" + local.ObjectId.ToString(Invariant);
            EmitEvent("pickup_bound", idsFields + ",\"visible\":true,\"before\":" + PickupNum(before)
                + ",\"capacity\":" + PickupNum(resource.Capacity) + ",\"amount\":" + PickupNum(amount)
                + ",\"heartStock\":" + stockBefore.ToString(Invariant) + "}");
            OwnFile(tag + "." + role + ".bound", tag);
            while (!SweepSignal(tag + "." + other + ".bound", tag)) yield return null;

            bool contact = false, activity = false, lostView = false;
            bool presentBefore = local.Visible;
            if (actor)
            {
                EmitEvent("pickup_attempt", idsFields + "}");
                bool interacted = false;
                double moveUntil = SynNow + 4.0;
                while (SynNow < moveUntil)
                {
                    contact = (bool)PickupProbe("PickupContactSeen", local.ObjectId);
                    if (contact || !local.Visible) break;
                    PickupObject view = local.View;
                    Vector2 goal = view.specRigidbody != null ? view.specRigidbody.UnitCenter
                        : (Vector2)view.sprite.WorldCenter;
                    AmmoPickup box = view as AmmoPickup;
                    if (box != null && !interacted && box.GetDistanceToPoint(player.CenterPosition) <= 0.85f
                        && (room.IsRegistered(box) || RoomHandler.unassignedInteractableObjects.Contains(box)))
                    {
                        Release();
                        box.Interact(player);
                        interacted = true;
                    }
                    else if (!interacted) Move(player, goal);
                    yield return null;
                }
                Release();
                contact = (bool)PickupProbe("PickupContactSeen", local.ObjectId);
                OwnFile(tag + ".attempted", tag);
            }
            else while (!SweepSignal(tag + ".attempted", tag)) yield return null;

            double atLeast = SynNow + 1.5, last = SynNow + 4.0;
            while (true)
            {
                float value = resource.Read();
                bool retired = PickupRetired(host, coin, table, target);
                activity |= !ClosePickup(value, before);
                lostView |= !local.Visible;
                bool done = (full || (retired && ClosePickup(value - before, expected)
                    && (localId == target ? !local.Alive : local.Visible)));
                if (SynNow >= atLeast && (done || SynNow >= last)) break;
                yield return null;
            }
            EmitEvent("pickup_observed", idsFields + ",\"contact\":" + SynBool(contact)
                + ",\"presentBefore\":" + SynBool(presentBefore) + ",\"visible\":" + SynBool(local.Visible)
                + ",\"alive\":" + SynBool(local.Alive) + ",\"retired\":" + SynBool(PickupRetired(host, coin, table, target))
                + ",\"value\":" + PickupNum(resource.Read()) + ",\"changed\":" + SynBool(activity)
                + ",\"lostView\":" + SynBool(lostView) + ",\"heartStock\":"
                + HeartDispenser.CurrentHalfHeartsStored.ToString(Invariant) + "}");
            OwnFile(tag + "." + role + ".observed", tag);
            while (!SweepSignal(tag + "." + other + ".observed", tag)) yield return null;

            sweepDeadline = SynNow + 8.0;
            if (host)
            {
                RetireLabPickup(mod, table, coin, hostId, hostBinding);
                if (personal) RetireLabPickup(mod, table, false, clientId, hostChild);
                OwnFile(tag + ".retired", tag);
            }
            else while (!SweepSignal(tag + ".retired", tag)) yield return null;

            while ((table.Contains(PickupNetKey(coin, hostId)) || table.Contains(PickupNetKey(coin, clientId))
                || local.Alive || (hostChild != null && hostChild.Alive)
                || (!host && personal && (!(bool)PickupProbe("PickupRemoveSeen", checked((int)hostId))
                    || !(bool)PickupProbe("PickupRemoveSeen", checked((int)clientId)))))
                && SynNow < sweepDeadline - 3.0) yield return null;
            bool clean = !table.Contains(PickupNetKey(coin, hostId)) && !table.Contains(PickupNetKey(coin, clientId))
                && !local.Alive && (hostChild == null || !hostChild.Alive);
            bool removalSeen = host || !personal || ((bool)PickupProbe("PickupRemoveSeen", checked((int)hostId))
                && (bool)PickupProbe("PickupRemoveSeen", checked((int)clientId)));
            EmitEvent("pickup_cleanup", idsFields + ",\"clean\":" + SynBool(clean)
                + ",\"removalSeen\":" + SynBool(removalSeen) + ",\"value\":" + PickupNum(resource.Read())
                + ",\"heartStock\":" + HeartDispenser.CurrentHalfHeartsStored.ToString(Invariant) + "}");
            CheckSyn(clean, "Remaining case-owned pickup or debris: " + tag);
            OwnFile(tag + "." + role + ".clean", tag);
            while (!SweepSignal(tag + "." + other + ".clean", tag)) yield return null;
        }
        EmitEvent("case_end", fields + ",\"status\":\"ok\"}");
        OwnFile(tag + "." + role + ".end", tag);
        while (!SweepSignal(tag + "." + other + ".end", tag)) yield return null;
    }

    IEnumerator itemRun;
    static readonly MethodInfo UseItemMethod = typeof(PlayerController).GetMethod("UseItem",
        BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, Type.EmptyTypes, null);
    static readonly FieldInfo SelectedItemIndexField = typeof(PlayerController).GetField("m_selectedItemIndex",
        BindingFlags.Instance | BindingFlags.NonPublic);

    void ItemSweep(EtgMultiplayerPlugin mod, PlayerController p)
    {
        try
        {
            CheckSyn((bool)Member(mod, "sessionStarted") && p != null && p.inventory != null,
                "Lost item_sweep session");
            if (itemRun == null) itemRun = ItemCases(mod, p);
            if (!itemRun.MoveNext()) Done();
        }
        catch (Exception e)
        {
            sweepHoldGun = null;
            IDisposable d = itemRun as IDisposable;
            if (d != null) d.Dispose();
            Failed(e);
        }
    }

    IEnumerator ItemCases(EtgMultiplayerPlugin mod, PlayerController p)
    {
        string raw = Env("ITEM_SPEC") ?? "";
        string[] specs = raw.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
        CheckSyn(specs.Length > 0 && specs.Length <= 250, "Bad item specs count");
        string actorRole = (Env("ITEM_ACTOR") ?? "host").Trim().ToLowerInvariant();
        CheckSyn(actorRole == "host" || actorRole == "client", "Bad ITEM_ACTOR: " + actorRole);
        string targetMode = (Env("ITEM_TARGET") ?? "").Trim().ToLowerInvariant();
        bool isActor = role == actorRole;
        StatModifier capMod = null;
        if (isActor)
        {
            capMod = new StatModifier();
            capMod.statToBoost = PlayerStats.StatType.AdditionalItemCapacity;
            capMod.modifyType = StatModifier.ModifyMethod.ADDITIVE;
            capMod.amount = 2f;
            p.ownerlessStatModifiers.Add(capMod);
            p.stats.RecalculateStats(p, false, false);
            double warm = SynNow + 2.5;
            while (SynNow < warm) yield return null;
        }
        try {
        for (int i = 0; i < specs.Length; i++)
        {
            string key = specs[i].Trim();
            CheckSyn(Regex.IsMatch(key, @"\A(active|passive):[0-9]+\z"), "Bad item spec: " + key);
            string[] parts = key.Split(':');
            string kind = parts[0];
            int id = int.Parse(parts[1], Invariant);
            string caseId = kind + "_" + id.ToString(Invariant);
            string f = i.ToString(Invariant);
            string j = "{\"caseId\":" + Quote(caseId) + ",\"kind\":" + Quote(kind)
                + ",\"actorRole\":" + Quote(actorRole)
                + ",\"pickupObjectId\":" + id.ToString(Invariant)
                + ",\"index\":" + i.ToString(Invariant) + ",\"total\":" + specs.Length.ToString(Invariant);
            double start = SynNow;
            sweepDeadline = start + 30.0;
            if (!isActor)
            {
                while (!SweepSignal("item-begin-" + f, key)) yield return null;
                EmitEvent("case_begin", j + "}");
                AIActor targetDummy = null;
                if (role == "host" && (targetMode == "enemy" || targetMode == "corpse"))
                {
                    try
                    {
                        AIActor dummyPrefab = EnemyDatabase.GetOrLoadByGuid("01972dee89fc4404a5c408d50007dad5");
                        Dungeonator.RoomHandler curRoom = p.CurrentRoom;
                        if (dummyPrefab != null && curRoom != null)
                        {
                            IntVector2 cell = curRoom.GetCenteredVisibleClearSpot(2, 2);
                            targetDummy = AIActor.Spawn(dummyPrefab, cell, curRoom, true, AIActor.AwakenAnimationType.Default, true);
                            if (targetDummy != null)
                            {
                                if (targetDummy.behaviorSpeculator != null) targetDummy.behaviorSpeculator.enabled = false;
                                if (targetMode == "corpse" && targetDummy.healthHaver != null)
                                    targetDummy.healthHaver.ApplyDamage(9999f, Vector2.zero, "lab_corpse", CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
                            }
                        }
                    }
                    catch { }
                    if (targetDummy != null)
                    {
                        double tWait = SynNow + (targetMode == "corpse" ? 1.50 : 0.45);
                        while (SynNow < tWait) yield return null;
                    }
                }
                OwnFile("item-ready-" + f, key);
                while (!SweepSignal("item-action-" + f, key)) yield return null;
                double obsDue = SynNow + 1.10;
                while (SynNow < obsDue) yield return null;
                OwnFile("item-observed-" + f, key);
                while (!SweepSignal("item-end-" + f, key)) yield return null;
                if (role == "host" && (targetMode == "enemy" || targetMode == "corpse"))
                {
                    try
                    {
                        if (targetDummy != null) targetDummy.EraseFromExistence(true);
                        if (p.CurrentRoom != null)
                        {
                            List<AIActor> rem = p.CurrentRoom.GetActiveEnemies(Dungeonator.RoomHandler.ActiveEnemyType.All);
                            if (rem != null)
                            {
                                for (int ri = rem.Count - 1; ri >= 0; ri--)
                                    if (rem[ri] != null) rem[ri].EraseFromExistence(true);
                            }
                        }
                        if (StaticReferenceManager.AllCorpses != null)
                        {
                            for (int ci = StaticReferenceManager.AllCorpses.Count - 1; ci >= 0; ci--)
                                if (StaticReferenceManager.AllCorpses[ci] != null)
                                    UnityEngine.Object.Destroy(StaticReferenceManager.AllCorpses[ci]);
                        }
                    }
                    catch { }
                }
                double endDue = SynNow + 0.30;
                while (SynNow < endDue) yield return null;
                EmitEvent("case_end", j + ",\"status\":\"ok\",\"elapsedMs\":"
                    + ((long)((SynNow - start) * 1000.0)).ToString(Invariant) + "}");
                OwnFile("item-ack-" + f, key);
                continue;
            }

            GunInventory inv = p.inventory;
            Gun[] baseGuns = inv.AllGuns.ToArray();
            PassiveItem[] basePass = p.passiveItems.ToArray();
            PlayerItem[] baseActs = p.activeItems.ToArray();
            Gun origGun = p.CurrentGun;
            float origHp = p.healthHaver != null ? p.healthHaver.GetCurrentHealth() : 0f;
            int baseComp = p.companions != null ? p.companions.Count : 0;

            EmitEvent("case_begin", j + "}");
            OwnFile("item-begin-" + f, key);
            while (!SweepSignal("item-ready-" + f, key)) yield return null;

            PickupObject prefab = PickupObjectDatabase.GetById(id);
            bool acquired = false, canUse = false, used = false, hostEffect = false;
            string detail = "";
            PlayerItem addedAct = null;
            PassiveItem addedPass = null;
            int hostCompDelta = 0, hostProj = 0;

            if (prefab == null)
            {
                detail = "Missing prefab";
                OwnFile("item-action-" + f, key);
                while (!SweepSignal("item-observed-" + f, key)) yield return null;
            }
            else
            {
                try
                {
                    LootEngine.GivePrefabToPlayer(prefab.gameObject, p);
                    p.stats.RecalculateStats(p, false, false);
                    double settle = SynNow + 0.35;
                    while (SynNow < settle) yield return null;

                    if (kind == "active")
                    {
                        addedAct = p.activeItems.Except(baseActs).FirstOrDefault(x => x != null && x.PickupObjectId == id);
                        acquired = addedAct != null;
                        if (acquired)
                        {
                            int idx = p.activeItems.IndexOf(addedAct);
                            if (idx >= 0 && SelectedItemIndexField != null)
                                SelectedItemIndexField.SetValue(p, idx);
                            if (addedAct is HealPlayerItem && p.healthHaver != null && origHp > 1.0f)
                                p.healthHaver.ForceSetCurrentHealth(origHp - 0.5f);
                            canUse = p.CurrentItem == addedAct && addedAct.CanBeUsed(p);
                            if (canUse && UseItemMethod != null)
                            {
                                float hpBefore = p.healthHaver != null ? p.healthHaver.GetCurrentHealth() : 0f;
                                UseItemMethod.Invoke(p, null);
                                used = true;
                                if ((addedAct is TargetedAttackPlayerItem || addedAct is DirectionalAttackActiveItem || addedAct is RemoteMineItem)
                                    && addedAct != null && addedAct.IsCurrentlyActive)
                                {
                                    double aimWait = SynNow + 0.20;
                                    while (SynNow < aimWait) yield return null;
                                    if (addedAct != null && addedAct.IsCurrentlyActive)
                                        UseItemMethod.Invoke(p, null);
                                }
                                double waitSec = (addedAct is SpawnObjectPlayerItem && ((SpawnObjectPlayerItem)addedAct).tossForce > 0f) ? 0.90 : 0.25;
                                double afterUse = SynNow + waitSec;
                                while (SynNow < afterUse) yield return null;
                                float hpAfter = p.healthHaver != null ? p.healthHaver.GetCurrentHealth() : 0f;
                                hostEffect = addedAct == null || !p.activeItems.Contains(addedAct)
                                    || addedAct.IsCurrentlyActive || addedAct.IsOnCooldown || hpAfter > hpBefore;
                            }
                            else
                            {
                                detail = canUse ? "Missing UseItemMethod" : "CanBeUsed=false";
                            }
                        }
                        else
                        {
                            detail = "Active item not acquired";
                        }
                        OwnFile("item-action-" + f, key);
                        double holdDue = SynNow + 0.45;
                        while (SynNow < holdDue) yield return null;
                        while (!SweepSignal("item-observed-" + f, key)) yield return null;
                        try
                        {
                            BlackHoleDoer[] bhs = UnityEngine.Object.FindObjectsOfType<BlackHoleDoer>();
                            if (bhs != null)
                            {
                                for (int bi = 0; bi < bhs.Length; bi++)
                                    if (bhs[bi] != null) UnityEngine.Object.Destroy(bhs[bi].gameObject);
                            }
                        }
                        catch { }
                    }
                    else
                    {
                        addedPass = p.passiveItems.Except(basePass).FirstOrDefault(x => x != null && x.PickupObjectId == id);
                        acquired = addedPass != null;
                        double waitComp = SynNow + 0.45;
                        while (SynNow < waitComp) yield return null;
                        hostCompDelta = (p.companions != null ? p.companions.Count : 0) - baseComp;
                        Gun g = p.CurrentGun;
                        if (g != null)
                        {
                            synProj = 0;
                            g.PostProcessProjectile += SynProjectile;
                            try
                            {
                                sweepHoldGun = g;
                                double atkDue = SynNow + 1.5;
                                Gun.AttackResult ar = g.Attack();
                                while ((ar == Gun.AttackResult.OnCooldown || g.IsReloading) && SynNow < atkDue)
                                {
                                    yield return null;
                                    ar = g.Attack();
                                }
                                double fireDue = SynNow + 0.35;
                                while (SynNow < fireDue)
                                {
                                    g.ContinueAttack();
                                    yield return null;
                                }
                                sweepHoldGun = null;
                                g.CeaseAttack(true);
                                hostProj = synProj;
                            }
                            finally
                            {
                                sweepHoldGun = null;
                                g.PostProcessProjectile -= SynProjectile;
                            }
                        }
                        hostEffect = acquired && (hostCompDelta > 0 || hostProj > 0);
                        used = acquired;
                        OwnFile("item-action-" + f, key);
                        while (!SweepSignal("item-observed-" + f, key)) yield return null;
                    }
                }
                finally
                {
                    sweepHoldGun = null;
                }
            }

            if (addedAct != null && p.activeItems.Contains(addedAct)) p.RemoveActiveItem(id);
            if (addedPass != null && p.passiveItems.Contains(addedPass)) p.RemovePassiveItem(id);
            if (p.healthHaver != null && origHp > 0f) p.healthHaver.ForceSetCurrentHealth(origHp);
            if (origGun != null && inv.AllGuns.Contains(origGun) && p.CurrentGun != origGun)
                inv.ChangeGun(inv.AllGuns.IndexOf(origGun) - inv.AllGuns.IndexOf(p.CurrentGun));
            p.stats.RecalculateStats(p, false, false);
            double cleanDue = SynNow + 0.35;
            while (SynNow < cleanDue) yield return null;

            OwnFile("item-end-" + f, key);
            while (!SweepSignal("item-ack-" + f, key)) yield return null;

            bool cleaned = inv.AllGuns.SequenceEqual(baseGuns)
                && p.passiveItems.SequenceEqual(basePass)
                && p.activeItems.SequenceEqual(baseActs);
            bool ok = acquired && cleaned;
            EmitEvent("case_end", j + ",\"status\":" + Quote(ok ? "ok" : "error")
                + ",\"acquired\":" + SynBool(acquired)
                + ",\"canUse\":" + SynBool(canUse)
                + ",\"used\":" + SynBool(used)
                + ",\"hostEffect\":" + SynBool(hostEffect)
                + ",\"hostCompDelta\":" + hostCompDelta.ToString(Invariant)
                + ",\"hostProj\":" + hostProj.ToString(Invariant)
                + ",\"cleaned\":" + SynBool(cleaned)
                + ",\"elapsedMs\":" + ((long)((SynNow - start) * 1000.0)).ToString(Invariant)
                + ",\"detail\":" + Quote(detail) + "}");
            CheckSyn(cleaned, "Contaminated item shard after " + key);
        }
        }
        finally
        {
            if (capMod != null && p != null && p.ownerlessStatModifiers != null)
            {
                p.ownerlessStatModifiers.Remove(capMod);
                if (p.stats != null) p.stats.RecalculateStats(p, false, false);
            }
        }
    }

    IEnumerator enemyRun;

    void EnemySweep(EtgMultiplayerPlugin mod, PlayerController p)
    {
        try
        {
            CheckSyn((bool)Member(mod, "sessionStarted") && p != null && p.CurrentRoom != null,
                "Lost enemy_sweep session");
            if (enemyRun == null) enemyRun = EnemyCases(mod, p);
            if (!enemyRun.MoveNext()) Done();
        }
        catch (Exception e)
        {
            if (p != null && p.healthHaver != null) p.healthHaver.IsVulnerable = true;
            IDisposable d = enemyRun as IDisposable;
            if (d != null) d.Dispose();
            Failed(e);
        }
    }

    static bool IsFiniteVec(Vector2 v)
    {
        return !Single.IsNaN(v.x) && !Single.IsInfinity(v.x) && !Single.IsNaN(v.y) && !Single.IsInfinity(v.y);
    }

    static IntVector2? FindSafeEnemyCell(RoomHandler room, Vector2 playerPos, IntVector2 clearance)
    {
        Vector2[] dirs = new Vector2[] {
            Vector2.right, Vector2.left, Vector2.up, Vector2.down,
            new Vector2(1f, 1f).normalized, new Vector2(-1f, 1f).normalized,
            new Vector2(1f, -1f).normalized, new Vector2(-1f, -1f).normalized
        };
        float[] dists = new float[] { 8f, 6f, 4.5f };
        for (int d = 0; d < dists.Length; d++)
        {
            for (int k = 0; k < dirs.Length; k++)
            {
                IntVector2? cell = room.GetNearestAvailableCell(playerPos + dirs[k] * dists[d], clearance, CellTypes.FLOOR);
                if (cell.HasValue && (cell.Value.ToVector2() - playerPos).sqrMagnitude >= 9f)
                    return cell;
            }
        }
        return null;
    }

    IEnumerator EnemyCases(EtgMultiplayerPlugin mod, PlayerController p)
    {
        string raw = Env("ENEMY_GUIDS") ?? "";
        string[] guids = raw.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
        CheckSyn(guids.Length > 0 && guids.Length <= 250, "Bad enemy guids count");
        bool client = role == "client";
        IDictionary states = (IDictionary)Member(mod, "enemyStates");
        CheckSyn(states != null, "Missing enemyStates");
        bool origVuln = p.healthHaver != null && p.healthHaver.IsVulnerable;
        try
        {
            if (p.healthHaver != null) p.healthHaver.IsVulnerable = false;
            if (!client)
            {
                double warm = SynNow + 2.0;
                while (SynNow < warm) yield return null;
            }
            for (int i = 0; i < guids.Length; i++)
            {
                string guid = guids[i].Trim();
                CheckSyn(Regex.IsMatch(guid, @"\A[0-9a-fA-F]{32}\z"), "Bad guid: " + guid);
                string caseId = "enemy_" + guid;
                string f = i.ToString(Invariant);
                string j = "{\"caseId\":" + Quote(caseId) + ",\"guid\":" + Quote(guid)
                    + ",\"index\":" + i.ToString(Invariant) + ",\"total\":" + guids.Length.ToString(Invariant);
                double start = SynNow;
                sweepDeadline = start + 30.0;

                if (client)
                {
                    while (!SweepSignal("enemy-begin-" + f, guid)) yield return null;
                    EmitEvent("case_begin", j + "}");
                    OwnFile("enemy-ready-" + f, guid);

                    string actionFile = Path.Combine(shared, "enemy-action-" + f);
                    while (!PeerFile("enemy-action-" + f)) yield return null;
                    string actionText = File.ReadAllText(actionFile).Trim();
                    int wireId = -1;
                    string[] ap = actionText.Split(':');
                    if (ap.Length == 2 && ap[0] == guid) Int32.TryParse(ap[1], NumberStyles.Integer, Invariant, out wireId);

                    bool seen = false, guidMatched = false, activeOk = false, finitePos = false, moved = false, spriteVisible = false, removed = false;
                    int samples = 0;
                    long bindMs = -1, retireMs = -1;
                    AIActor replica = null;

                    if (wireId >= 0)
                    {
                        double bindStart = SynNow;
                        double bindDue = bindStart + 3.0;
                        while (SynNow < bindDue)
                        {
                            if (states.Contains(wireId))
                            {
                                replica = Member(states[wireId], "actor") as AIActor;
                                if (replica != null)
                                {
                                    seen = true;
                                    guidMatched = replica.EnemyGuid == guid;
                                    bindMs = (long)((SynNow - bindStart) * 1000.0);
                                    break;
                                }
                            }
                            yield return null;
                        }
                        OwnFile("enemy-seen-" + f, guid);
                        if (seen && replica != null)
                        {
                            Vector2 firstPos = replica.transform.position;
                            for (int s = 0; s < 5; s++)
                            {
                                double nextSample = SynNow + 0.10;
                                while (SynNow < nextSample) yield return null;
                                if (replica == null) break;
                                Vector2 pos = replica.transform.position;
                                if (IsFiniteVec(pos)) finitePos = true;
                                if (replica.gameObject.activeInHierarchy) activeOk = true;
                                if ((pos - firstPos).sqrMagnitude > 0.0025f) moved = true;
                                if (replica.sprite != null && replica.sprite.renderer != null && replica.sprite.renderer.enabled)
                                    spriteVisible = true;
                                samples++;
                            }
                        }
                    }
                    else
                    {
                        OwnFile("enemy-seen-" + f, guid);
                    }

                    while (!SweepSignal("enemy-end-" + f, guid)) yield return null;
                    if (wireId >= 0)
                    {
                        double retStart = SynNow;
                        double retDue = retStart + 3.0;
                        while (SynNow < retDue)
                        {
                            bool gone = !states.Contains(wireId) || replica == null || !replica.gameObject.activeInHierarchy;
                            if (gone)
                            {
                                removed = true;
                                retireMs = (long)((SynNow - retStart) * 1000.0);
                                break;
                            }
                            yield return null;
                        }
                    }
                    else
                    {
                        removed = true;
                    }

                    EmitEvent("enemy_sync_end", j + ",\"wireId\":" + wireId.ToString(Invariant)
                        + ",\"seen\":" + SynBool(seen) + ",\"guidMatched\":" + SynBool(guidMatched)
                        + ",\"active\":" + SynBool(activeOk) + ",\"finitePos\":" + SynBool(finitePos)
                        + ",\"samples\":" + samples.ToString(Invariant) + ",\"moved\":" + SynBool(moved)
                        + ",\"spriteVisible\":" + SynBool(spriteVisible) + ",\"removed\":" + SynBool(removed)
                        + ",\"bindMs\":" + bindMs.ToString(Invariant) + ",\"retireMs\":" + retireMs.ToString(Invariant) + "}");
                    EmitEvent("case_end", j + ",\"status\":\"ok\",\"elapsedMs\":"
                        + ((long)((SynNow - start) * 1000.0)).ToString(Invariant) + "}");
                    OwnFile("enemy-ack-" + f, guid);
                    continue;
                }

                // Host side
                RoomHandler room = p.CurrentRoom;
                HashSet<AIActor> baseActors = new HashSet<AIActor>(UnityEngine.Object.FindObjectsOfType<AIActor>());
                EmitEvent("case_begin", j + "}");
                OwnFile("enemy-begin-" + f, guid);
                while (!SweepSignal("enemy-ready-" + f, guid)) yield return null;

                AIActor prefab = EnemyDatabase.GetOrLoadByGuid(guid);
                bool spawnedOk = false, noSafeCell = false, removedOk = false;
                int hostWireId = -1, childrenLeft = 0;
                string detail = "";
                AIActor spawned = null;

                if (prefab == null)
                {
                    detail = "Prefab not found";
                    OwnFile("enemy-action-" + f, guid + ":-1");
                    while (!SweepSignal("enemy-seen-" + f, guid)) yield return null;
                }
                else
                {
                    IntVector2? cell = FindSafeEnemyCell(room, p.CenterPosition, prefab.Clearance);
                    if (!cell.HasValue)
                    {
                        noSafeCell = true;
                        detail = "NO_SAFE_CELL";
                        OwnFile("enemy-action-" + f, guid + ":-1");
                        while (!SweepSignal("enemy-seen-" + f, guid)) yield return null;
                    }
                    else
                    {
                        spawned = AIActor.Spawn(prefab, cell.Value, room, true);
                        spawnedOk = spawned != null;
                        if (spawnedOk)
                        {
                            double bindDue = SynNow + 3.0;
                            while (SynNow < bindDue && hostWireId < 0)
                            {
                                foreach (DictionaryEntry entry in states)
                                {
                                    AIActor a = Member(entry.Value, "actor") as AIActor;
                                    if (ReferenceEquals(a, spawned))
                                    {
                                        hostWireId = (int)entry.Key;
                                        break;
                                    }
                                }
                                if (hostWireId < 0) yield return null;
                            }
                        }
                        OwnFile("enemy-action-" + f, guid + ":" + hostWireId.ToString(Invariant));
                        double seenDue = SynNow + 3.5;
                        while (!SweepSignal("enemy-seen-" + f, guid) && SynNow < seenDue) yield return null;
                        double tickDue = SynNow + 0.60;
                        while (SynNow < tickDue) yield return null;

                        if (spawned != null)
                        {
                            try { spawned.EraseFromExistence(true); } catch { }
                        }
                        for (int pass = 0; pass < 2; pass++)
                        {
                            foreach (AIActor extra in UnityEngine.Object.FindObjectsOfType<AIActor>())
                            {
                                if (extra != null && !baseActors.Contains(extra))
                                {
                                    try { extra.EraseFromExistence(true); } catch { }
                                }
                            }
                            double cleanWait = SynNow + 0.25;
                            while (SynNow < cleanWait) yield return null;
                        }
                    }
                }

                OwnFile("enemy-end-" + f, guid);
                while (!SweepSignal("enemy-ack-" + f, guid)) yield return null;

                foreach (AIActor rem in UnityEngine.Object.FindObjectsOfType<AIActor>())
                {
                    if (rem != null && !baseActors.Contains(rem) && rem.gameObject.activeInHierarchy)
                        childrenLeft++;
                }
                removedOk = childrenLeft == 0;
                bool ok = (spawnedOk && hostWireId >= 0 && removedOk) || noSafeCell;
                EmitEvent("case_end", j + ",\"status\":" + Quote(ok ? "ok" : "error")
                    + ",\"spawned\":" + SynBool(spawnedOk)
                    + ",\"noSafeCell\":" + SynBool(noSafeCell)
                    + ",\"wireId\":" + hostWireId.ToString(Invariant)
                    + ",\"removed\":" + SynBool(removedOk)
                    + ",\"childrenLeft\":" + childrenLeft.ToString(Invariant)
                    + ",\"elapsedMs\":" + ((long)((SynNow - start) * 1000.0)).ToString(Invariant)
                    + ",\"detail\":" + Quote(detail) + "}");
                CheckSyn(removedOk, "Contaminated enemy shard after " + guid);
            }
        }
        finally
        {
            if (p != null && p.healthHaver != null) p.healthHaver.IsVulnerable = origVuln;
        }
    }
}
