using System;
using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using BepInEx;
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
    void Awake()
    {
        try
        {
            role = Env("ROLE"); scenario = Env("SCENARIO");
            if ((role != "host" && role != "client") || (scenario != "foyer" && scenario != "kickable"))
                throw new InvalidOperationException("Invalid ETG_LAB_ROLE/SCENARIO.");
            output = Path.GetFullPath(Env("OUT_DIR"));
            shared = Path.GetDirectoryName(output);
            if (Path.GetFileName(output) != role || !File.Exists(Path.Combine(shared, "lab-owned.txt"))
                || !File.Exists(Path.Combine(output, "save-preloader.txt"))
                || !String.Equals(Path.GetFullPath(Paths.BepInExRootPath), Path.Combine(output, "BepInEx"), StringComparison.OrdinalIgnoreCase)
                || !String.Equals(Path.GetFullPath(SaveManager.SavePath), Path.Combine(output, "save"), StringComparison.OrdinalIgnoreCase)
                || (!String.Equals(Path.GetFullPath(SaveManager.OldSavePath), Path.Combine(output, "save-legacy"), StringComparison.OrdinalIgnoreCase)
                    && !String.Equals(Path.GetFullPath(SaveManager.OldSavePath), Path.Combine(output, "save"), StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Missing isolated runtime/save preloader.");
            events = OutputFile(Env("EVENTS_FILE"), "events.ndjson");
            state = OutputFile(Env("DRIVER_STATE_FILE"), "driver-state.json");
            key = string.Intern("etg.testlab.events:" + Path.GetFullPath(events).ToUpperInvariant());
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
            if (!quitSent && shared != null && PeerFile("host-done.ok") && PeerFile("client-done.ok"))
            { quitSent = true; Application.Quit(); }
            return;
        }
        try { Advance(); }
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
            string barrelKey = Path.Combine(shared, "barrel-id.txt");
            if (role == "client" && !File.Exists(barrelKey)) return;
            int wanted = role == "host" ? 0 : Int32.Parse(File.ReadAllText(barrelKey), Invariant);
            barrel = FindBarrel(wanted, out barrelId);
            if (barrel == null) return;
            if (role == "host") OwnFile("barrel-id.txt", barrelId.ToString(Invariant));
            barrelAt = lastAt = barrel.transform.position;
            Mark("kickable_spawned", "native bound barrel id=" + barrelId);
            OwnFile(role + "-barrel.ok", barrelId.ToString(Invariant));
            step = 7;
        }
        if (step == 7)
        {
            if (barrel == null) throw new InvalidOperationException("Native barrel lost before interaction.");
            if (!PeerFile("host-barrel.ok") || !PeerFile("client-barrel.ok")) return;
            if (role == "client")
            {
                if (player == null || player.IsInputOverridden) return;
                if (barrel.GetDistanceToPoint(player.CenterPosition) > 5f)
                {
                    player.WarpToPoint((Vector2)barrel.transform.position + Vector2.right * 1.8f, false, false);
                    return;
                }
                OwnFile("client-near-barrel.ok", "1");
                step = 8;
                return;
            }
            if (!PeerFile("client-near-barrel.ok")) return;
            if (player == null || player.IsInputOverridden) return;
            if (barrel.GetDistanceToPoint(player.CenterPosition) > 1.5f)
            {
                if (barrel.GetDistanceToPoint(player.CenterPosition) > 4f)
                    player.WarpToPoint((Vector2)barrel.transform.position + Vector2.down * 0.8f, false, false);
                else
                    Move(player, barrel.transform.position);
                return;
            }
            var nativeRoom = gm.Dungeon.GetRoomFromPosition(barrel.specRigidbody.UnitCenter.ToIntVector2());
            if (nativeRoom == null || !nativeRoom.IsRegistered(barrel))
                throw new InvalidOperationException("Native barrel is not registered for a normal kick.");
            Release();
            barrel.Interact(player);
            step = 8;
        }
        if (step == 8)
        {
            if (barrel == null) throw new InvalidOperationException("Native barrel lost before settling.");
            Vector2 p = barrel.transform.position;
            double now = watch.Elapsed.TotalSeconds;
            if ((p - lastAt).sqrMagnitude > .0004f) { lastAt = p; lastMotion = now; }
            if (!moved && (p - barrelAt).sqrMagnitude > .04f)
            {
                moved = true; lastMotion = now; Mark("kickable_kicked", "observed native displacement id=" + barrelId);
            }
            if (moved && now - lastMotion >= 1.5) Done();
        }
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
        if (walking != null) { walking.usingForcedInput = false; walking.forcedInput = Vector2.zero; }
        walking = null;
    }
    void OnDestroy() { Release(); }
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
            try { Mark("scenario_failed", error.GetBaseException().Message); }
            catch (Exception writeFailure) { Logger.LogError(writeFailure); }
        }
    }
}
