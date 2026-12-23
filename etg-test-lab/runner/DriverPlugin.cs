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
public sealed partial class EtgLabDriver : BaseUnityPlugin
{
    partial void RunOldKingPerf(EtgMultiplayerPlugin mod, PlayerController player);
    partial void RunHighlight(EtgMultiplayerPlugin mod, PlayerController player);
    partial void RunGunGoop(EtgMultiplayerPlugin mod, PlayerController player);
    partial void RunVolley(EtgMultiplayerPlugin mod, PlayerController player);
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
    static object StateOwner(EtgMultiplayerPlugin plugin, string container)
    {
        FieldInfo field = typeof(EtgMultiplayerPlugin).GetField(container, Instance);
        return field == null ? plugin : field.GetValue(plugin) ?? plugin;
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
                || Array.IndexOf(new string[] { "foyer", "kickable", "quarantine", "drill", "bullat", "gun_sweep", "synergy_sweep", "item_sweep", "enemy_sweep", "pickup_sweep", "shrine_sell_sweep",
                    "shrine_pair_sweep", "chest_key_sweep", "shop_sweep", "boss_arena_sweep", "companion_sweep", "refactor_live_verify",
                    "old_king_perf", "highlight", "gun_goop", "gun_p4", "volley", "site7_trio" }, scenario) < 0)
                throw new InvalidOperationException("Invalid role/run/scenario.");
            shared = CheckedPath(Path.Combine(Environment.GetEnvironmentVariable("TEMP"), "etg-test-lab-" + run.ToLowerInvariant()));
            output = Path.Combine(shared, scenario == "site7_trio" ? TrioInstanceDir() : role);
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
            if (scenario == "site7_trio") sweepDeadline = SynNow + timeout;
            Application.runInBackground = true;
            Foyer.DoIntroSequence = false;
            InstallHeadlessGuards();
            if (scenario == "gun_sweep" || (scenario == "pickup_sweep" && Env("REGRESSION_5BUGS") == "1"))
            {
                var h = new Harmony("etg.testlab.driver.native-starters");
                h.Patch(AccessTools.Method(typeof(PlayerController), "InitializeInventory"),
                    transpiler: new HarmonyMethod(typeof(EtgLabDriver), "BindNativeStarterGrant"));
            }
            if (scenario == "boss_arena_sweep") InstallArenaHooks();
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
            if (!quitSent && shared != null && ((scenario == "site7_trio" ? TrioAll("done.ok") : PeerFile("host-done.ok") && PeerFile("client-done.ok"))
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
        if(scenario=="site7_trio" && Env("TRIO_GEN")=="2" && step>=3){TrioReplacement(mod,player);return;}
        if (step == 0)
        {
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            if (menu == null || !(bool)Member(menu, "Initialized")) return;
            if (GunslingerTest)
            {
                GameStatsManager.Instance.SetFlag(GungeonFlags.GUNSLINGER_UNLOCKED, true);
                GameStatsManager.Instance.SetFlag(GungeonFlags.FLAG_EEVEE_UNLOCKED, true);
                var stats = GameStatsManager.Instance.m_characterStats;
                if (!stats.ContainsKey(PlayableCharacters.Pilot)) stats.Add(PlayableCharacters.Pilot, new GameStats());
                stats[PlayableCharacters.Pilot].IncrementStat(TrackedStats.META_CURRENCY, 12f);
            }
            typeof(MainMenuFoyerController).GetMethod("NewGameInternal", Instance).Invoke(menu, null);
            step = 1; Mark("new_game", role); return;
        }
        if (step == 1)
        {
            if (Foyer.Instance == null || Foyer.Instance.CurrentSelectedCharacterFlag == null) return;
            string wanted = GunslingerTest ? (role == "host" ? "PlayerGunslinger" : "PlayerEevee")
                : (role == "host" ? "PlayerRogue" : "PlayerMarine");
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
            PlayableCharacters expected = GunslingerTest ? (role == "host" ? PlayableCharacters.Gunslinger : PlayableCharacters.Eevee)
                : (role == "host" ? PlayableCharacters.Pilot : PlayableCharacters.Soldier);
            if (player == null || player.IsInputOverridden || player.characterIdentity != expected) return;
            if (role == "host")
            {
                if (!(bool)Member(mod, "hosting")) return;
                ready = true; Mark("host_ready", "native foyer host selected");
            }
            step = 3;
        }
        if (step == 3)
        {
            int roster = scenario == "site7_trio" ? TrioRoster(mod) : 3;
            if (!gm.IsFoyer || roster == 0 || (byte)Member(mod, "lobbyMembers") != roster || (byte)Member(mod, "lobbyFoyerMask") != roster) return;
            dwell = watch.Elapsed.TotalSeconds + 2;
            Mark("lobby_synced", "memberMask=" + roster + " foyerMask=" + roster);
            OwnFile(TrioName + "-lobby.ok", roster.ToString(Invariant));
            step = 4; return;
        }
        if (step == 4)
        {
            if (watch.Elapsed.TotalSeconds < dwell || !(scenario == "site7_trio" ? TrioAll("lobby.ok") : PeerFile("host-lobby.ok") && PeerFile("client-lobby.ok"))) return;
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
            Mark("floor1_loaded", "CASTLEGEON seed=" + seed); OwnFile(TrioName + "-floor.ok", "1");
            step = 6;
        }
        if (step == 6)
        {
            if (scenario == "site7_trio") { if (TrioAll("floor.ok")) TrioTick(mod, player); return; }
            if (!PeerFile("host-floor.ok") || !PeerFile("client-floor.ok")) return;
            if (scenario == "refactor_live_verify") { RefactorTick(mod); return; }
            if (scenario == "boss_arena_sweep") { BossArenaSweep(mod); return; }
            if (scenario != "kickable")
            {
                if (player == null || player.CurrentRoom == null || gm.IsLoadingLevel || Floor() != 1) return;
                if ((bool)Member(mod, "IsClient") != (role == "client")) throw new InvalidOperationException("Role changed.");
                if (scenario == "synergy_sweep") { SynergySweep(mod, player); return; }
                if (scenario == "gun_sweep") { GunSweep(mod, player); return; }
                if (scenario == "item_sweep") { ItemSweep(mod, player); return; }
                if (scenario == "companion_sweep") { CompanionSweep(mod, player); return; }
                if (scenario == "enemy_sweep") { EnemySweep(mod, player); return; }
                if (scenario == "pickup_sweep") { PickupSweep(mod, player); return; }
                if (scenario == "shop_sweep") { ShopSweep(mod, player); return; }
                if (scenario == "shrine_sell_sweep" || scenario == "shrine_pair_sweep" || scenario == "chest_key_sweep")
                { ShrineSellSweep(mod, player); return; }
                if (scenario == "old_king_perf") { RunOldKingPerf(mod, player); return; }
                if (scenario == "highlight") { RunHighlight(mod, player); return; }
                if (scenario == "gun_goop") { RunGunGoop(mod, player); return; }
                if (scenario == "gun_p4") { RunGunP4(mod, player); return; }
                if (scenario == "volley") { RunVolley(mod, player); return; }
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
            if (barrel == null)
            {
                if (!boundBreak || !moved)
                    throw new InvalidOperationException("Barrel lost without observed post-kick break.");
                EmitEvent("barrel_destroyed", "{\"objectId\":" + localObjectId + "}");
                FinishBarrel("broken");
                return;
            }
            TraceBarrel("update");
            Vector2 p = barrel.transform.position;
            if (boundBreak)
            {
                if ((p - lastAt).sqrMagnitude > .0004f)
                    throw new InvalidOperationException("Bound barrel moved after break.");
                return;
            }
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
        {
            boundBreak = true;
            lastAt = barrel.transform.position;
            TraceBarrel("break");
        }
    }

    void TraceBarrel(string phaseName)
    {
        Vector2 position = barrel.transform.position;
        Vector2 velocity = barrel.specRigidbody == null ? Vector2.zero : barrel.specRigidbody.Velocity;
        var clip = barrel.spriteAnimator == null ? null : barrel.spriteAnimator.CurrentClip;
        EmitEvent("barrel_motion", "{\"objectId\":" + localObjectId + ",\"phase\":" + Quote(phaseName)
            + ",\"broken\":" + SynBool(boundBreak) + ",\"x\":" + PickupNum(position.x) + ",\"y\":" + PickupNum(position.y)
            + ",\"vx\":" + PickupNum(velocity.x) + ",\"vy\":" + PickupNum(velocity.y)
            + ",\"playing\":" + SynBool(clip != null && barrel.spriteAnimator.Playing)
            + ",\"clip\":" + Quote(clip == null ? "" : clip.name) + "}");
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
                int end = row.IndexOfAny(new[] { ',', '}' }, start);
                if (end <= start) return false;
                id = row.Substring(start, end - start);
                stopped = false;
            }
            else if (id != null && id != "0"
                && ((row.Contains("\"op\":\"stop_name\"") && row.Contains("\"eventName\":\"Stop_OBJ_paydaydrill_loop_01\""))
                    || (row.Contains("\"op\":\"stop_id\"") && (row.Contains("\"playingId\":" + id + "}") || row.Contains("\"playingId\":" + id + ",")))))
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
        try { StopSweepIterator(); } catch (Exception ex) { Logger.LogError(ex); }
        StopEnemyIterator();
        StopGunP4();
        if (pickupRun != null) StopPickupIterator();
        if (shrineSellRun != null) StopShrineSell();
        if (shopRun != null) StopShop();
        StopBossArena();
        if (barrelMinor != null) barrelMinor.OnBreakContext -= OnBoundBreak;
        if (bullatHealth != null) bullatHealth.OnPreDeath -= ObserveBullatDeath;
        Release();
    }
    void Done()
    {
        Release();
        Mark("scenario_done", scenario);
        OwnFile(TrioName + "-done.ok", "done");
        finished = true;
    }
    void Failed(Exception error)
    {
        finished = true;
        try { StopSweepIterator(); } catch (Exception ex) { Logger.LogError(ex); }
        StopEnemyIterator();
        Release();
        Logger.LogError(error);
        if (key != null)
        {
            try { Mark("scenario_failed", error.GetBaseException().Message); OwnFile(role + "-failed.ok", "failed"); }
            catch (Exception writeFailure) { Logger.LogError(writeFailure); }
            finally { FlushProbe(); Application.Quit(); }
        }
    }

    // One case per fresh duo. Keep ticking across QuickRestart, including frames without a player.
    IEnumerator refactorRun;
    string refactorCase, refactorWait;
    bool refactorStarted, refactorAction;
    static bool refactorInteract;

    void RefactorEvent(string kind, string fields)
    {
        EmitEvent(kind, "{\"caseId\":" + Quote(refactorCase) + ",\"floor\":" + Floor() + fields + "}");
    }

    void RefactorTick(EtgMultiplayerPlugin mod)
    {
        if (refactorRun == null)
        {
            refactorCase = Env("REFACTOR_CASE");
            refactorWait = "paired castle entrance";
            sweepDeadline = SynNow + 25;
            refactorRun = RefactorVerify(mod).GetEnumerator();
        }
        try
        {
            if (PeerFile((role == "host" ? "client" : "host") + "-refactor-stop")) throw new TimeoutException("peer stopped");
            if (SynNow > sweepDeadline) throw new TimeoutException(refactorWait);
            if (refactorRun.MoveNext()) return;
            RefactorEvent("case_end", ",\"status\":\"ok\"");
        }
        catch (TimeoutException e)
        {
            refactorInteract = false;
            string status = refactorAction && e.Message == refactorWait ? "error" : "incomplete";
            Mark("refactor_" + status, e.Message);
            if (refactorStarted) RefactorEvent("case_end", ",\"status\":" + Quote(status) + ",\"detail\":" + Quote(e.Message)
                + (refactorAction && refactorCase == "exit_foyer_cleanup" ? RefactorFoyerState(mod) : ""));
            OwnFile(role + "-refactor-stop", status);
        }
        if (refactorCase == "exit_foyer_cleanup") Application.logMessageReceived -= RefactorBrentTrace;
        Done();
    }

    // Only simulate the held input; product range, identity, channel, receipt and recovery stay intact.
    static void RefactorHeld(ref bool __result) { if (refactorInteract) __result = true; }

    static bool RefactorAlive(EtgMultiplayerPlugin mod, PlayerController p)
    {
        return p != null && p.healthHaver != null && !p.healthHaver.IsDead && p.healthHaver.GetCurrentHealth() > 0f
            && !p.IsGhost && !p.IsInputOverridden && p.CurrentInputState == PlayerInputState.AllInput
            && !(bool)Member(mod, "localDowned") && (byte)Member(mod, "localLifePhase") == 0;
    }

    // Capture the synchronous caller during the return to the foyer. This never suppresses an error.
    void RefactorBrentTrace(string message, string stack, LogType level)
    {
        if (level == LogType.Error && message == "Deregistering an unregistered interactable. Talk to Brent.")
            RefactorEvent("foyer_brent", ",\"caller\":" + Quote(String.IsNullOrEmpty(stack)
                ? new StackTrace(1, false).ToString() : stack));
    }

    // Keep the actual predicate values even when the peer stops or our deadline expires.
    string RefactorFoyerState(EtgMultiplayerPlugin mod)
    {
        GameManager gm = GameManager.Instance;
        PlayerController p = gm.PrimaryPlayer;
        string sequence = role == "host" ? "foyerRestartSequence" : "appliedFoyerRestartSequence";
        return ",\"sequence\":" + Member(Member(mod, "foyerRestartState"), sequence) + ",\"epoch\":" + Member(mod, "sessionEpoch")
            + ",\"hostFloor\":" + Member(mod, "hostFloorCounter") + ",\"myFloor\":" + Member(mod, "myFloor")
            + ",\"members\":" + Member(mod, "lobbyMembers") + ",\"foyerMask\":" + Member(mod, "lobbyFoyerMask")
            + ",\"input\":" + (p == null ? "null" : Quote(p.CurrentInputState.ToString()))
            + ",\"locked\":" + (p == null ? "null" : p.IsInputOverridden ? "true" : "false")
            + ",\"session\":" + ((bool)Member(mod, "sessionStarted") ? "true" : "false")
            + ",\"descriptor\":" + (Member(mod, "currentFloorDescriptor") == null ? "false" : "true")
            + ",\"foyer\":" + (gm.IsFoyer ? "true" : "false") + ",\"loading\":" + (gm.IsLoadingLevel ? "true" : "false")
            + ",\"paused\":" + (gm.IsPaused ? "true" : "false");
    }

    // This is an off-entry invariant, not a claim to have opened a hidden floor.
    static bool RefactorDwellIdle(EtgMultiplayerPlugin mod)
    {
        object state = Member(mod, "hiddenFloorEntryDwell");
        foreach (string field in new[] { "abbey", "secretStairs", "sellPit" })
        {
            float[] slots = (float[])Member(state, field);
            if (slots.Length != 4 || slots.Any(v => v != 0f)) return false;
        }
        return true;
    }

    IEnumerable RefactorVerify(EtgMultiplayerPlugin mod)
    {
        bool host = role == "host";
        int remote = host ? 1 : 0;
        string receipt;
        PlayerController p;
        while ((receipt = ArenaFloorReceipt(mod, "tt_castle")) == null
            || !RefactorAlive(mod, GameManager.Instance.PrimaryPlayer)
            || !(bool)ArenaCall(mod, "CoopSlotConnected", remote) || !(bool)ArenaCall(mod, "LocalVitalsReady"))
            yield return null;
        p = GameManager.Instance.PrimaryPlayer;
        SSSafeRoom(p, p.CurrentRoom);
        string room = SSRoomKey(p.CurrentRoom);
        foreach (object tick in NpcBarrier("refactor-floor", refactorCase + "|" + receipt + "|" + room)) yield return tick;
        refactorStarted = true;
        Mark("refactor_ready", refactorCase);
        RefactorEvent("case_begin", ",\"receipt\":" + Quote(receipt) + ",\"origin\":" + Quote(room));
        uint epoch = (uint)Member(mod, "sessionEpoch");
        sweepDeadline = SynNow + 12;
        if (refactorCase == "deploy_hooks")
        {
            Type plugin = mod.GetType();
            Assembly assembly = plugin.Assembly;
            BepInPlugin info = (BepInPlugin)Attribute.GetCustomAttribute(plugin, typeof(BepInPlugin));
            Type protocol = assembly.GetType("EtgMultiplayer.WireProtocol", true);
            string[] names = { "EnvTransactionCursor", "HiddenFloorEntryDwell", "MapTeleportAdmissionRules",
                "MapTeleportArrivalRules", "MapTeleportRequest", "ClientHitCallbackAckHistory" };
            int owned = Harmony.GetAllPatchedMethods().Count(method => {
                Patches patches = Harmony.GetPatchInfo(method);
                return patches != null && patches.Owners.Contains("com.local.etg.multiplayer");
            });
            RefactorEvent("deploy_hooks", ",\"plugin\":" + Quote(plugin.FullName) + ",\"guid\":" + Quote(info.GUID)
                + ",\"version\":" + Quote(info.Version.ToString()) + ",\"wire\":" + protocol.GetField("Revision", Static).GetValue(null)
                + ",\"compat\":" + protocol.GetField("CompatibilityRevision", Static).GetValue(null)
                + ",\"ownedMethods\":" + owned + ",\"types\":[" + String.Join(",", names.Where(n =>
                    assembly.GetType("EtgMultiplayer." + n) != null).Select(Quote).ToArray()) + "]");
            Mark("deploy_hooks_observed", "ownedMethods=" + owned);
        }
        else if (refactorCase == "lifecycle_revive")
        {
            IDictionary lives = (IDictionary)Member(mod, "coopLives");
            refactorWait = "two fresh life records";
            while (!lives.Contains(0) || !lives.Contains(1) || (host && !p.healthHaver.IsVulnerable)) yield return null;
            if ((int)Member(lives[0], "deaths") != 0 || (bool)Member(lives[1], "downed"))
                throw new TimeoutException("unexpected initial lives");
            if (!host)
            {
                new Harmony("etg.testlab.driver.rescue").Patch(AccessTools.Method(mod.GetType(), "RescueActionHeld"),
                    postfix: new HarmonyMethod(typeof(EtgLabDriver), "RefactorHeld"));
                object[] args = { 0, Vector2.zero };
                while (!(bool)ArenaCall(mod, "TryCoopPosition", args)
                    || ((Vector2)args[1] - p.CenterPosition).sqrMagnitude > 2.25f)
                {
                    if ((Vector2)args[1] != Vector2.zero) Move(p, (Vector2)args[1]);
                    yield return null;
                }
                Release();
            }
            foreach (object tick in NpcBarrier("refactor-life", receipt)) yield return tick;
            if (host)
            {
                if (p.healthHaver.Armor != 0 || !p.healthHaver.IsVulnerable) throw new TimeoutException("host not vulnerable");
                Mark("refactor_damage", "host");
                p.healthHaver.ForceSetCurrentHealth(0.5f);
                p.healthHaver.ApplyDamage(0.5f, Vector2.right, "Lab rescue", CoreDamageTypes.None,
                    DamageCategory.Unstoppable, true, null, true);
            }
            refactorAction = true;
            refactorWait = "host down not observed";
            while (!(bool)Member(lives[0], "downed") || (host && !(bool)Member(mod, "localDowned"))) yield return null;
            int death = (int)Member(lives[0], "deaths");
            RefactorEvent("life_down", ",\"death\":" + death + ",\"phase\":" + Member(lives[0], "phase")
                + ",\"localDowned\":" + ((bool)Member(mod, "localDowned") ? "true" : "false"));
            foreach (object tick in NpcBarrier("refactor-down", death.ToString(Invariant))) yield return tick;
            refactorWait = "rescue channel";
            sweepDeadline = SynNow + 18;
            refactorInteract = !host;
            while ((byte)Member(lives[0], "phase") != 2) yield return null;
            RefactorEvent("life_rescuing", ",\"death\":" + Member(lives[0], "deaths") + ",\"rescuer\":" + Member(lives[0], "rescuer"));
            refactorWait = "alive after rescue";
            while ((bool)Member(lives[0], "downed") || (byte)Member(lives[0], "phase") != 0
                || (byte)Member(lives[1], "phase") != 0 || !RefactorAlive(mod, p)) yield return null;
            refactorInteract = false;
            RefactorEvent("life_alive", ",\"death\":" + Member(lives[0], "deaths") + ",\"revivedDeaths\":" + Member(lives[0], "revivedDeaths")
                + ",\"reviveFloor\":" + Member(lives[0], "reviveFloor") + ",\"phase\":" + Member(lives[0], "phase")
                + ",\"peerPhase\":" + Member(lives[1], "phase") + ",\"localPhase\":" + Member(mod, "localLifePhase")
                + ",\"health\":" + PickupNum(p.healthHaver.GetCurrentHealth()));
            Mark("refactor_alive", "death=" + death);
        }
        else if (refactorCase == "map_teleport_dwell")
        {
            // Only reveal one real, clear pad on the host. The product publishes the reveal
            // in 0x74 and reconciles dormant controllers/icons on both peers.
            refactorWait = "no registered open pad outside entrance";
            sweepDeadline = SynNow + 20;
            while (Minimap.Instance == null) yield return null;
            Minimap map = Minimap.Instance;
            List<RoomHandler> rooms = GameManager.Instance.Dungeon.data.rooms;
            RoomHandler origin = p.CurrentRoom, target = null;
            if (host)
            {
                int lastCount = -1;
                while (target == null)
                {
                    var candidates = rooms.Where(r => r != null && r.area != null && r != origin && !r.IsSecretRoom
                        && r.OverrideTilemap == null && r.area.PrototypeRoomCategory != PrototypeDungeonRoom.RoomCategory.BOSS
                        && r.area.PrototypeRoomCategory != PrototypeDungeonRoom.RoomCategory.EXIT
                        && map.RoomToTeleportMap.ContainsKey(r) && map.RoomToTeleportMap[r] != null).ToList();
                    target = candidates.OrderByDescending(r => r.RevealedOnMap)
                        .ThenByDescending(r => r.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.REWARD)
                        .FirstOrDefault(r => (bool)ArenaCall(mod, "CanGrantMapTeleport", r)
                            && (TeleporterController)Member(ArenaCall(mod, "DiscoverMapPad", r), "pad") != null);
                    if (lastCount != candidates.Count || target != null)
                    {
                        lastCount = candidates.Count;
                        RefactorEvent("map_scan", ",\"registered\":" + map.RoomToTeleportMap.Count
                            + ",\"candidates\":" + lastCount + ",\"target\":" + Quote(target == null ? null : SSRoomKey(target)));
                    }
                    if (target == null)
                    {
                        double retry = SynNow + 0.35;
                        while (SynNow < retry) yield return null;
                    }
                }
                OwnFile("refactor-pad", SSRoomKey(target));
            }
            else
            {
                refactorWait = "host pad selection";
                string id;
                while ((id = PickupRead("refactor-pad")) == null) yield return null;
                target = rooms.FirstOrDefault(r => r != null && r.area != null && SSRoomKey(r) == id);
                if (target == null || target == origin) throw new TimeoutException("missing or same-room host pad " + id);
            }
            string pad = SSRoomKey(target);
            bool reveal = host && !target.RevealedOnMap;
            RefactorEvent("map_discovered", ",\"target\":" + Quote(pad) + ",\"name\":" + Quote(target.GetRoomName())
                + ",\"revealed\":" + SynBool(target.RevealedOnMap) + ",\"revealRequested\":" + SynBool(reveal));
            if (reveal) map.RevealMinimapRoom(target, true, true, false);
            refactorWait = "pad activation and product admission " + pad;
            double nextReport = 0;
            while (true)
            {
                GameObject icon;
                bool registered = map.RoomToTeleportMap.TryGetValue(target, out icon) && icon != null;
                var controller = registered ? (TeleporterController)Member(ArenaCall(mod, "DiscoverMapPad", target), "pad") : null;
                bool active = controller != null && (bool)Member(controller, "m_activated");
                bool clear = (bool)ArenaCall(mod, "IsNetworkRoomAuthoritativelyCleared", target);
                bool canLeave = p.CurrentRoom == origin && !p.IsInCombat && !p.IsInMinecart
                    && !origin.CompletelyPreventLeaving && origin.CanTeleportFromRoom() && RefactorAlive(mod, p);
                bool admitted = host ? (bool)ArenaCall(mod, "CanGrantMapTeleport", target)
                    : (bool)ArenaCall(mod, "CanDispatchMapTeleport", target, null);
                bool canEnter = target.CanTeleportToRoom();
                bool mapBlocked = map.PreventAllTeleports || map.TemporarilyPreventMinimap
                    || (GameUIRoot.Instance != null && GameUIRoot.Instance.DisplayingConversationBar);
                bool readyPad = clear && active && registered && icon.activeSelf && target.RevealedOnMap
                    && canEnter && canLeave && admitted && !mapBlocked;
                if (readyPad || SynNow >= nextReport)
                {
                    string padState = ",\"target\":" + Quote(pad) + ",\"revealed\":" + SynBool(target.RevealedOnMap)
                        + ",\"controller\":" + (controller == null ? "null" : controller.GetInstanceID().ToString(Invariant))
                        + ",\"activated\":" + SynBool(active) + ",\"icon\":" + SynBool(registered && icon.activeSelf)
                        + ",\"teleportersActive\":" + SynBool(target.TeleportersActive) + ",\"clear\":" + SynBool(clear)
                        + ",\"sealed\":" + SynBool(target.IsSealed) + ",\"enemies\":" + target.GetActiveEnemiesCount(RoomHandler.ActiveEnemyType.RoomClear)
                        + ",\"combat\":" + SynBool(p.IsInCombat) + ",\"mapBlocked\":" + SynBool(mapBlocked)
                        + ",\"canLeave\":" + SynBool(canLeave) + ",\"canEnter\":" + SynBool(canEnter)
                        + ",\"admitted\":" + SynBool(admitted) + ",\"dwellIdle\":" + SynBool(RefactorDwellIdle(mod));
                    RefactorEvent(readyPad ? "map_pad" : "map_pad_wait", padState);
                    if (readyPad) break;
                    nextReport = SynNow + 2;
                }
                double retry = SynNow + 0.10;
                while (SynNow < retry) yield return null;
            }
            object mapTail = Member(mod, "mapTeleportTail");
            long grants = (long)Member(mapTail, "mapTeleportGranted"), executed = (long)Member(mapTail, "mapTeleportExecuted");
            long sent = (long)Member(mapTail, "mapTeleportRequestsSent");
            foreach (object tick in NpcBarrier("refactor-map", pad)) yield return tick;
            refactorWait = "map grant, native arrival and stable paired room";
            refactorAction = true;
            sweepDeadline = SynNow + 14;
            if (!host)
            {
                ArenaCall(mod, "RequestMapTeleport", target);
                RefactorEvent("map_request", ",\"target\":" + Quote(pad) + ",\"txn\":" + Member(Member(mod, "mapTeleportRequest"), "Id"));
            }
            else
            {
                // The host authorizes the client, but travels locally through the native path.
                refactorWait = "host grant of client map request";
                while ((long)Member(mapTail, "mapTeleportGranted") == grants) yield return null;
                refactorWait = "host native arrival and stable paired room";
                if (p.CurrentRoom != origin) throw new TimeoutException("host left entrance before dispatch");
                p.AttemptTeleportToRoom(target);
            }
            double stable = -1;
            object[] pose = { remote, Vector2.zero };
            while (true)
            {
                bool arrived = host ? (long)Member(mapTail, "mapTeleportGranted") > grants
                    : (long)Member(mapTail, "mapTeleportExecuted") > executed && Member(mod, "mapTeleportArrival") == null
                        && (uint)Member(Member(mod, "mapTeleportRequest"), "Id") == 0;
                if (!arrived || !RefactorAlive(mod, p) || p.CurrentRoom != target || !(bool)ArenaCall(mod, "TryCoopPosition", pose)
                    || ((Vector2)pose[1]).GetAbsoluteRoom() != target || !RefactorDwellIdle(mod)) stable = -1;
                else if (stable < 0) stable = SynNow;
                else if (SynNow - stable >= 1.0) break;
                yield return null;
            }
            RefactorEvent("map_arrived", ",\"target\":" + Quote(pad) + ",\"local\":" + Quote(SSRoomKey(p.CurrentRoom))
                + ",\"peer\":" + Quote(SSRoomKey(((Vector2)pose[1]).GetAbsoluteRoom())) + ",\"stableMs\":" + (int)((SynNow - stable) * 1000)
                + ",\"grants\":" + ((long)Member(mapTail, "mapTeleportGranted") - grants) + ",\"executed\":" + ((long)Member(mapTail, "mapTeleportExecuted") - executed)
                + ",\"requests\":" + ((long)Member(mapTail, "mapTeleportRequestsSent") - sent) + ",\"dwellIdle\":" + (RefactorDwellIdle(mod) ? "true" : "false"));
            Mark("refactor_arrived", pad);
        }
        else if (refactorCase == "exit_foyer_cleanup")
        {
            string sequence = host ? "foyerRestartSequence" : "appliedFoyerRestartSequence";
            object restartState = Member(mod, "foyerRestartState");
            byte before = (byte)Member(restartState, sequence);
            RefactorEvent("foyer_before", ",\"sequence\":" + before + ",\"epoch\":" + epoch);
            foreach (object tick in NpcBarrier("refactor-exit", receipt)) yield return tick;
            refactorWait = "coordinated 0x83 foyer, run retirement and input release";
            refactorAction = true;
            sweepDeadline = SynNow + 40;
            Application.logMessageReceived += RefactorBrentTrace;
            if (host) { Mark("refactor_restart", "RestartToFoyer"); ArenaCall(mod, "RestartToFoyer"); }
            double stable = -1;
            while (true)
            {
                GameManager gm = GameManager.Instance;
                p = gm.PrimaryPlayer;
                if (!gm.IsFoyer || gm.IsLoadingLevel || gm.IsPaused || p == null || p.IsInputOverridden
                    || (p.CurrentInputState != PlayerInputState.FoyerInputOnly && p.CurrentInputState != PlayerInputState.AllInput)
                    || (bool)Member(mod, "sessionStarted")
                    || (uint)Member(mod, "sessionEpoch") != 0 || Member(mod, "currentFloorDescriptor") != null
                    || (int)Member(mod, "hostFloorCounter") != 0 || (int)Member(mod, "myFloor") != 0
                    || (byte)Member(restartState, sequence) == before || (byte)Member(mod, "lobbyMembers") != 3
                    || (byte)Member(mod, "lobbyFoyerMask") != 3) stable = -1;
                else if (stable < 0) stable = SynNow;
                else if (SynNow - stable >= 1.0) break;
                yield return null;
            }
            RefactorEvent("foyer_clean", RefactorFoyerState(mod) + ",\"stableMs\":" + (int)((SynNow - stable) * 1000));
            Mark("refactor_foyer_clean", "restart=" + Member(restartState, sequence));
            yield break;
        }
        else throw new TimeoutException("unknown refactor case");
        if (Floor() != 1 || (uint)Member(mod, "sessionEpoch") != epoch || !(bool)ArenaCall(mod, "CoopSlotConnected", remote)
            || !RefactorAlive(mod, p)) throw new TimeoutException("lost live floor pair");
    }

    bool GunslingerTest { get { return scenario == "gun_sweep" && PeerFile("gunslinger.test"); } }

    IEnumerator CaptureView(string label)
    {
        if (scenario == "gun_sweep" && !label.EndsWith("_" + role)) yield return new WaitForSecondsRealtime(.09f);
        yield return new WaitForEndOfFrame();
        var image = ScreenCapture.CaptureScreenshotAsTexture(1);
        try
        {
            using (var stream = File.Open(Path.Combine(output, "view_" + label + ".png"), FileMode.CreateNew))
            {
                byte[] data = image.EncodeToPNG();
                stream.Write(data, 0, data.Length);
            }
            EmitEvent("view_frame", "{\"label\":" + Quote(label) + ",\"frame\":" + Time.frameCount + "}");
        }
        finally { UnityEngine.Object.Destroy(image); }
    }

    // Replace only the native InitializeInventory grant call, not general inventory additions.
    // If a game update changes its IL, refuse the binding rather than sampling a later bag.
    static IEnumerable<CodeInstruction> BindNativeStarterGrant(IEnumerable<CodeInstruction> instructions)
    {
        var add = AccessTools.Method(typeof(GunInventory), "AddGunToInventory", new Type[] { typeof(Gun), typeof(bool) });
        var wrapper = AccessTools.Method(typeof(EtgLabDriver), "GrantNativeStarter");
        var code = instructions.ToList();
        var sites = code.Where(i => (i.opcode == System.Reflection.Emit.OpCodes.Callvirt || i.opcode == System.Reflection.Emit.OpCodes.Call)
            && Equals(i.operand, add)).ToArray();
        CheckSyn(add != null && wrapper != null && sites.Length == 1, "Unknown native starter grant site");
        sites[0].opcode = System.Reflection.Emit.OpCodes.Call; sites[0].operand = wrapper;
        return code;
    }
    sealed class StarterLoadout
    {
        internal PlayerController Player;
        internal GunInventory Inventory;
        internal int[] Declared;
        internal readonly List<Gun> Guns = new List<Gun>();
        internal readonly List<int> Ids = new List<int>();
        bool valid;
        internal StarterLoadout(PlayerController p, GunInventory inv)
        {
            Player = p; Inventory = inv;
            var ids = p.UsingAlternateStartingGuns ? p.startingAlternateGunIds : p.startingGunIds;
            Declared = ids == null ? new int[0] : ids.ToArray();
            valid = ReferenceEquals(inv.Owner, p) && ReferenceEquals(p.inventory, inv) && inv.AllGuns.Count == 0;
        }
        internal void Record(Gun prefab, Gun granted, int before)
        {
            int i = Guns.Count;
            valid = valid && i == before && i < Declared.Length && prefab != null && granted != null
                && !ReferenceEquals(prefab, granted) && prefab.PickupObjectId == Declared[i]
                && granted.PickupObjectId == Declared[i] && ReferenceEquals(granted.CurrentOwner, Player)
                && Inventory.AllGuns.Count == i + 1 && ReferenceEquals(Inventory.AllGuns[i], granted)
                && !Guns.Where((g,n) => !ReferenceEquals(g, Inventory.AllGuns[n])).Any();
            Guns.Add(granted); Ids.Add(granted == null ? -1 : granted.PickupObjectId);
        }
        internal bool Proves(PlayerController p, Gun gun, int pos, int id)
        {
            return valid && Guns.Count == Declared.Length && ReferenceEquals(p, Player) && ReferenceEquals(p.inventory, Inventory)
                && pos >= 0 && pos < Guns.Count && ReferenceEquals(Guns[pos], gun) && Ids[pos] == id
                && Declared[pos] == id && Ids.Count(x => x == id) == 1;
        }
    }
    static readonly Dictionary<GunInventory, StarterLoadout> nativeStarters = new Dictionary<GunInventory, StarterLoadout>();
    static Gun GrantNativeStarter(GunInventory inv, Gun prefab, bool active)
    {
        PlayerController p = inv.Owner as PlayerController;
        StarterLoadout anchor = null;
        if (p != null && !nativeStarters.TryGetValue(inv, out anchor))
            nativeStarters.Add(inv, anchor = new StarterLoadout(p, inv));
        int before = inv.AllGuns.Count;
        Gun granted = inv.AddGunToInventory(prefab, active);
        if (anchor != null) anchor.Record(prefab, granted, before);
        return granted;
    }
    static StarterLoadout GrantedStarters(PlayerController p)
    {
        StarterLoadout found;
        return p != null && p.inventory != null && nativeStarters.TryGetValue(p.inventory, out found) ? found : null;
    }

    sealed class SweepFixture
    {
        internal Gun[] Bag;
        internal Gun Gun, Prior;
        internal bool Borrow;
        GunInventory inv;
        PlayerController owner;
        int id, actorSlot, index, priorSlot, ammo, clip;
        bool cloneVerified;
        sealed class ClipModule
        {
            internal ProjectileModule Module;
            internal ModuleShootData Data;
            internal int Shots;
            internal bool NeedsReload;
        }
        ClipModule[] savedModules;
        // Native ClipShotsRemaining cannot restore needsReload, and a volley's modules
        // need not have identical counters. Only borrow a fully mapped fixed layout.
        static ProjectileModule[] ClipLayout(Gun g) { string why; return ClipLayout(g, out why); }
        static ProjectileModule[] ClipLayout(Gun g, out string why)
        {
            why = "gun=" + g.PickupObjectId + " funds=" + g.RequiresFundsToShoot
                + " modifiedFinal=" + (g.modifiedFinalVolley != null) + " optionalReload=" + (g.OptionalReloadVolley != null)
                + " trick=" + g.IsTrickGun + " alternate=" + (g.alternateVolley != null);
            if (g.RequiresFundsToShoot || g.modifiedFinalVolley != null || g.OptionalReloadVolley != null || g.IsTrickGun || g.alternateVolley != null) return null;
            var volley = g.Volley;
            if (volley != null) why += " tiers=" + volley.ModulesAreTiers + " moduleCount=" + (volley.projectiles == null ? -1 : volley.projectiles.Count);
            if (volley != null && (volley.ModulesAreTiers || volley.projectiles == null || volley.projectiles.Count == 0)) return null;
            var modules = volley == null ? new[] { g.singleModule } : volley.projectiles.ToArray();
            var map = g.RuntimeModuleData;
            why += " runtimeCount=" + (map == null ? -1 : map.Count) + " expected=" + modules.Length
                + " firstNull=" + (modules[0] == null) + " defaultMatches=" + ReferenceEquals(modules[0], g.DefaultModule);
            if (map == null || map.Count != modules.Length || modules[0] == null
                || !ReferenceEquals(modules[0], g.DefaultModule)) return null;
            for (int i = 0; i < modules.Length; ++i)
            {
                var m = modules[i];
                ModuleShootData data;
                if (m == null || !map.TryGetValue(m, out data) || data == null
                    || !map.Keys.Any(k => ReferenceEquals(k, m)))
                { why += " missingOrUnmappedModule=" + i + " nullModule=" + (m == null); return null; }
                for (int j = 0; j < i; ++j)
                    if (ReferenceEquals(modules[j], m) || ReferenceEquals(map[modules[j]], data))
                    { why += " duplicateModuleOrData=" + j + "," + i; return null; }
            }
            return modules;
        }
        static ClipModule[] SnapshotModules(Gun g)
        {
            string why;
            var modules = ClipLayout(g, out why);
            CheckSyn(modules != null, "Unrestorable starter module layout: " + why);
            return modules.Select(m => {
                var d = g.RuntimeModuleData[m];
                CheckSyn(!d.onCooldown, "Starter module already on native cooldown");
                return new ClipModule { Module = m, Data = d, Shots = d.numberShotsFired, NeedsReload = d.needsReload };
            }).ToArray();
        }
        // The native clip getter writes to numberShotsFired when it clamps to ammo.
        // Observe the same value without changing the very state we are verifying.
        static int ObserveClip(Gun g)
        {
            var m = g.DefaultModule;
            int capacity = m.GetModNumberOfShotsInClip(g.CurrentOwner);
            return capacity > 0 ? Math.Min(g.ammo, capacity - g.RuntimeModuleData[m].numberShotsFired) : g.ammo;
        }
        bool ModulesOffCooldown() { return savedModules.All(m => !m.Data.onCooldown); }
        bool ModulesMatch(bool checkValues)
        {
            var modules = ClipLayout(Gun);
            if (modules == null || savedModules == null || modules.Length != savedModules.Length) return false;
            for (int i = 0; i < modules.Length; ++i)
            {
                var saved = savedModules[i];
                if (!ReferenceEquals(modules[i], saved.Module) || !ReferenceEquals(Gun.RuntimeModuleData[modules[i]], saved.Data)
                    || (checkValues && (saved.Data.numberShotsFired != saved.Shots || saved.Data.needsReload != saved.NeedsReload))) return false;
            }
            return true;
        }
        Action<Projectile> observer;
        internal void Watch(Action<Projectile> handler)
        {
            var previousObservers = Gun.PostProcessProjectile;
            CheckSyn(handler != null && (previousObservers == null || !previousObservers.GetInvocationList().Contains(handler)), "Fixture observer already attached");
            Gun.PostProcessProjectile += handler; observer = handler;
        }
        internal void Unwatch()
        {
            if (observer == null) return;
            Gun.PostProcessProjectile -= observer;
            CheckSyn(Gun.PostProcessProjectile == null || !Gun.PostProcessProjectile.GetInvocationList().Contains(observer),
                "Fixture observer still attached");
            observer = null;
        }
        internal static void Cleanup(params Action[] steps)
        {
            var errors = new List<string>();
            foreach (var step in steps) try { step(); } catch (Exception e) { errors.Add(e.GetType().Name + ": " + e.Message); }
            if (errors.Count != 0) throw new InvalidOperationException(string.Join("; ", errors.ToArray()));
        }
        static int Slot(Gun[] bag, Gun g) { return Array.FindIndex(bag, x => ReferenceEquals(x, g)); }
        bool SameBag()
        {
            return ReferenceEquals(owner.inventory, inv) && Bag.Length == inv.AllGuns.Count
                && !Bag.Where((g,i) => !ReferenceEquals(g, inv.AllGuns[i])).Any();
        }
        bool Unique()
        {
            return Gun != null && Gun.PickupObjectId == id && ReferenceEquals(Gun.CurrentOwner, owner)
                && inv.AllGuns.Count(g => g != null && g.PickupObjectId == id) == 1
                && inv.AllGuns.Any(g => ReferenceEquals(g, Gun));
        }
        internal void Acquire(StarterLoadout start, PlayerController p, Gun prefab, int requested, int expectedSlot, int liveSlot)
        {
            id = requested; owner = p; inv = p.inventory; actorSlot = expectedSlot;
            CheckSyn(prefab != null && prefab.PickupObjectId == id, "Invalid gun prefab " + id);
            CheckSyn(expectedSlot == liveSlot, "Wrong actor slot");
            CheckSyn(ReferenceEquals(inv.Owner, p), "Wrong inventory owner");
            Bag = inv.AllGuns.ToArray(); Prior = p.CurrentGun; priorSlot = Slot(Bag, Prior);
            var matches = Bag.Where(g => g != null && g.PickupObjectId == id).ToArray();
            CheckSyn(matches.Length <= 1, "Duplicate owned gun " + id);
            if (matches.Length == 1)
            {
                var candidate = matches[0]; index = Slot(Bag, candidate);
                CheckSyn(ReferenceEquals(candidate.CurrentOwner, p), "Wrong candidate owner");
                if (start != null && start.Guns.Any(g => ReferenceEquals(g, candidate)))
                    CheckSyn(start.Guns.FindIndex(g => ReferenceEquals(g, candidate)) == index, "Starter bag slot drift");
                CheckSyn(!ReferenceEquals(candidate, prefab) && start != null && start.Proves(p, candidate, index, id), "Owned gun is not the unique original starter " + id);
                CheckSyn(ReferenceEquals(Prior, candidate) && priorSlot == index && ReferenceEquals(Prior.CurrentOwner, p)
                    && !inv.DualWielding && !candidate.IsReloading && !candidate.IsCharging && !candidate.IsFiring
                    && !candidate.RequiresFundsToShoot, "Unrestorable starter state");
            }
            CheckSyn(inv.maxGuns <= 0 || inv.GunCountModified < inv.maxGuns, "No free gun slot " + id);
            if (matches.Length == 0)
            {
                CheckSyn((Bag.Length == 0 && ReferenceEquals(Prior, null)) || (priorSlot >= 0
                    && ReferenceEquals(Prior.CurrentOwner, owner) && !inv.DualWielding), "Unverified prior selection");
                Gun = inv.AddGunToInventory(prefab, true);
                cloneVerified = Gun != null && !ReferenceEquals(Gun, prefab) && Slot(Bag, Gun) < 0 && Unique();
                CheckSyn(cloneVerified && ReferenceEquals(p.CurrentGun, Gun), "Unverified equipped clone " + id);
            }
            else
            {
                savedModules = SnapshotModules(matches[0]); // fail before publishing or mutating the borrowed gun
                ammo = matches[0].ammo; clip = ObserveClip(matches[0]);
                Borrow = true; Gun = matches[0];
                CheckSyn(Unique() && SameBag() && ReferenceEquals(p.CurrentGun, Gun), "Unverified equipped starter " + id);
            }
        }
        internal void Release(int liveSlot)
        {
            if (ReferenceEquals(Gun, null)) return;
            CheckSyn(liveSlot == actorSlot && ReferenceEquals(owner.inventory, inv) && ReferenceEquals(inv.Owner, owner)
                && Unique(), "Refusing unverified fixture cleanup");
            if (!Borrow)
            {
                CheckSyn(cloneVerified && Slot(Bag, Gun) < 0 && inv.AllGuns.Count == Bag.Length + 1
                    && ReferenceEquals(inv.AllGuns[Bag.Length], Gun)
                    && !Bag.Where((g,i) => !ReferenceEquals(g, inv.AllGuns[i])).Any(), "Clone layout changed before destruction");
                inv.DestroyGun(Gun);
                CheckSyn(SameBag(), "Clone destruction changed original bag");
                RestoreSelection();
                CheckSyn(Restored(), "Clone prior selection not restored");
                return;
            }
            CheckSyn(SameBag() && ReferenceEquals(inv.AllGuns[index], Gun)
                && ReferenceEquals(inv.AllGuns[priorSlot], Prior) && ReferenceEquals(Prior.CurrentOwner, owner),
                "Borrowed starter layout changed");
            CheckSyn(ModulesMatch(false), "Borrowed starter module layout changed");
            if (Gun.IsFiring || Gun.IsCharging) Gun.CeaseAttack(false);
            // Native FinishReload detaches the reload callback and clears m_isReloading;
            // HandleReload checks that flag before finishing, so it cannot rewrite the restored clip.
            if (Gun.IsReloading) Gun.ForceImmediateReload(true);
            CheckSyn(!Gun.IsReloading && !Gun.IsFiring && !Gun.IsCharging, "Starter not idle before ammo restoration");
            RestoreSelection();
            CheckSyn(ModulesMatch(false), "Borrowed starter module layout changed during cleanup");
            Gun.ammo = ammo;
            foreach (var saved in savedModules)
            {
                saved.Data.numberShotsFired = saved.Shots;
                saved.Data.needsReload = saved.NeedsReload;
            }
            // The native coroutine owns onCooldown. Even on abort, restore the inventory,
            // but do not certify readiness until every original module has settled.
            CheckSyn(ModulesOffCooldown(), "Native starter module cooldown still active; restoration not verified");
            CheckSyn(Restored(), "Borrowed starter not restored");
        }
        void RestoreSelection()
        {
            var active = owner.CurrentGun;
            if (!ReferenceEquals(active, Prior))
            {
                int activeSlot = Slot(Bag, active);
                CheckSyn(active != null && activeSlot >= 0 && ReferenceEquals(active.CurrentOwner, owner)
                    && !inv.DualWielding && !active.IsReloading && !active.IsCharging && !active.IsFiring,
                    "Cannot restore selection from unverified active gun");
                inv.ChangeGun(priorSlot - activeSlot);
                CheckSyn(ReferenceEquals(owner.CurrentGun, Prior), "Original gun selection not restored");
            }
        }
        internal bool Restored()
        {
            return observer == null && SameBag() && ReferenceEquals(owner.CurrentGun, Prior)
                && (priorSlot < 0 ? Bag.Length == 0 : ReferenceEquals(inv.AllGuns[priorSlot], Prior) && ReferenceEquals(Prior.CurrentOwner, owner)) && (!Borrow || (Unique() && !inv.DualWielding && ReferenceEquals(owner.CurrentGun, Prior)
                && ReferenceEquals(Prior.CurrentOwner, owner) && ModulesMatch(true) && ModulesOffCooldown() && Gun.ammo == ammo && ObserveClip(Gun) == clip
                && !Gun.IsReloading && !Gun.IsCharging && !Gun.IsFiring));
        }
    }

    int[] sweepIds;
    int sweepIndex;
    double sweepDeadline;
    string sweepCheckpoint, sweepNote;
    GunInventory sweepInventory;
    Gun[] sweepOriginal;
    Gun sweepGun;
    bool sweepFired;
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

        RequirePath(shared, shared);
        string path = Path.Combine(shared, "checkpoint.json");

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
            + ",\"directions\":" + Quote(sweepDirections) + ",\"leg\":" + Quote(sweepLeg)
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
        localBirths++;
        PickupProbe("GunGateBirth", projectile);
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
                var transform = sweepGun.GetComponent<TransformGunSynergyProcessor>();
                bool rifle = sweepGun.PickupObjectId == 59 && id == 699 && (sweepEffective == -1 || sweepEffective == id)
                    && transform != null && transform.NonSynergyGunId == 59 && transform.SynergyGunId == id
                    && owner.HasActiveBonusSynergy(transform.SynergyToCheck);
                if (!rifle && (a == null || a.ArmoredId != sweepGun.PickupObjectId || a.UnarmoredId != id
                    || (sweepEffective >= 0 && sweepEffective != a.ArmoredId && sweepEffective != a.UnarmoredId)))
                    throw new InvalidOperationException("eff_mismatch:" + sweepGun.PickupObjectId + ":" + sweepEffective + "->" + id);
            }
            if (id != sweepGun.PickupObjectId)
                PickupProbe("GunGateFormBirth", projectile, sweepGun, id);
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

    IEnumerator gunRun;
    string sweepLeg, sweepDirections;
    bool gateStop;
    int clientLabSlot, localBirths;

    IEnumerable ReadClientSlot(EtgMultiplayerPlugin mod)
    {
        sweepDeadline = SynNow + 10;
        if (role == "client") OwnFile("gate-slot", Member(mod, "mySlot").ToString());
        string assigned;
        while ((assigned = PickupRead("gate-slot")) == null) yield return null;
        clientLabSlot = Int32.Parse(assigned, Invariant);
        CheckSyn(clientLabSlot > 0 && clientLabSlot < 255, "No assigned client slot");
    }

    void StopSweepIterator()
    {
        IDisposable current = gunRun as IDisposable;
        gunRun = null;
        if (current != null) current.Dispose();
    }
    void GunSweep(EtgMultiplayerPlugin mod, PlayerController player)
    {
        if (gunRun == null)
        {
            InitGunSweep();
            gunRun = GunRounds(mod, player, false).GetEnumerator();
        }
        CheckSyn(player != null && player.inventory != null && player.CurrentRoom != null
            && Floor() == 1 && (bool)Member(mod, "sessionStarted")
            && (bool)Member(mod, "IsClient") == (role == "client"), "Lost live gun session");
        if (!gunRun.MoveNext()) Done();
    }

    IEnumerable GunRounds(EtgMultiplayerPlugin mod, PlayerController p, bool regression)
    {
        sweepDirections = regression ? "both" : (Env("SWEEP_DIRECTIONS") ?? "host").ToLowerInvariant();
        CheckSyn(sweepDirections == "host" || sweepDirections == "client" || sweepDirections == "both", "Bad sweep directions");
        if (regression) sweepIds = new[] { 177, 345, 21 };
        else { double warm = SynNow + 3; while (SynNow < warm) yield return null; }
        if (!regression) foreach (object t in ReadClientSlot(mod)) yield return null;
        InstallSweepGuard();
        for (sweepIndex = 0; sweepIndex < sweepIds.Length; sweepIndex++)
        {
            foreach (string actor in new[] { "host", "client" })
            {
                if (sweepDirections != "both" && sweepDirections != actor) continue;
                sweepLeg = actor;
                if (!regression && role == "host") WriteSweepCheckpoint(false);
                foreach (object t in GunLeg(p, actor, regression)) yield return null;
                if (gateStop) yield break;
            }
            // A completed ID is atomic across its requested directions.
            if (!regression && role == "host") WriteSweepCheckpoint(true);
        }
    }

    int[] Census(string phase, int epoch, bool publish)
    {
        return (int[])PickupProbe("GunGateCensus", phase, epoch, publish);
    }

    // Source and observer live in different processes. A retained birth record alone is
    // not an extension permit: recheck the same detached component after the peer deadline.
    static object TrailProbe(string tag, int slot)
    {
        var p = AccessTools.TypeByName("RuntimeDiffProbe").GetField("active", Static).GetValue(null);
        return (string)Member(p, "gateCase") == tag && (int)Member(p, "gateSlot") == slot ? p : null;
    }
    static string LiveSourceTrail(string tag, int slot, out object witness)
    {
        witness = null;
        try
        {
            object p = TrailProbe(tag, slot);
            if (!(bool)Member(p, "gateLocal")) return null;
            string key = null;
            foreach (DictionaryEntry row in (IDictionary)Member(p, "gateTrails"))
            {
                var t = row.Key as TrailController;
                object w = row.Value;
                if (t == null || !t.gameObject.activeInHierarchy || Member(w, "Terminal") != null) continue;
                var f = t.GetComponent<MeshFilter>(); var r = t.GetComponent<Renderer>();
                var s = Member(w, "Source") as Projectile;
                int born = (int)Member(w, "Gen");
                if ((string)Member(w, "Case") != tag || (int)Member(w, "Slot") != slot || born <= 0
                    || (int)Member(w, "TrailId") != t.GetInstanceID() || !(bool)Member(w, "HadIndices")
                    || f == null || !ReferenceEquals(f, Member(w, "Filter")) || f.GetInstanceID() != (int)Member(w, "FilterId")
                    || r == null || !r.enabled || (s != null && t.transform.IsChildOf(s.transform))) continue;
                uint wire = (uint)Member(w, "Wire"); int part = (int)Member(w, "Part");
                if (wire == 0 || part < 0 || (int)p.GetType().GetMethod("EffectiveTrailIndices", Instance)
                    .Invoke(p, new object[] { f.sharedMesh }) <= 0) continue;
                object capture = ((IDictionary)Member(EtgMultiplayerPlugin.Instance, "localPlayerMeshes"))[f];
                if (capture == null || !ReferenceEquals(capture, Member(w, "Capture"))) return null;
                object frame = Member(capture, "frame");
                if ((uint)Member(Member(frame, "shot"), "id") != wire || Convert.ToInt32(Member(frame, "part")) != part) return null;
                var source = Member(capture, "projectile") as Projectile;
                if (ReferenceEquals(source, null) || !ReferenceEquals(source, s)
                    || (source != null && source.GetInstanceID() != (int)Member(w, "SourceId"))) return null;
                // Mirror the Probe's current verified/retained distinction, not just its birth record.
                var borrows = (Dictionary<Projectile, int>)Member(p, "gateBorrow");
                var others = (Dictionary<Projectile, int>)Member(w, "OtherBirths");
                if (others != null)
                    foreach (var other in others)
                    {
                        int live;
                        if (other.Key != null && other.Key.gameObject.activeInHierarchy
                            && (other.Value == 0 || (borrows.TryGetValue(other.Key, out live) && live == other.Value))) return null;
                    }
                var owner = Member(p, "gateOwner") as GameActor;
                int gen = 0;
                bool sameGen = s != null && borrows.TryGetValue(s, out gen) && gen == born;
                bool ownerMatch = source != null && owner != null && ReferenceEquals(source.Owner, owner);
                bool verified = sameGen && ownerMatch;
                bool retained = (!sameGen || !ownerMatch) && (source == null || gen > born
                    || (!sameGen && !((HashSet<int>)Member(p, "nativeBorrow")).Contains(born))
                    || (owner != null && ReferenceEquals(source.Owner, null) && !source.gameObject.activeInHierarchy));
                if (!verified && !retained) return null;
                if (key != null) return null; // ambiguous: keep the original verdict
                key = wire + ":" + part; witness = w;
            }
            return key;
        }
        catch (Exception) { witness = null; return null; }
    }
    static bool TrailTerminal(object w)
    {
        try { return w != null && Member(w, "Terminal") != null && (bool)Member(w, "TerminalSent"); }
        catch (Exception) { return false; }
    }
    // Reject simultaneous shot, beam, hidden, muzzle or unbound residuals, even when
    // the census maximum happens to be one. End must follow this exact observed mesh.
    static string SolePeerTrail(string tag, int slot, int[] c, out ulong meshKey, out int visual)
    {
        meshKey = 0; visual = 0;
        try
        {
            if (c[3] != 1 || c[0] != 1 || c[1] != 0 || c[4] != 0 || c[8] != 1) return null;
            object p = TrailProbe(tag, slot), mod = EtgMultiplayerPlugin.Instance;
            foreach (object k in ((IDictionary)Member(mod, "teammateShots")).Keys) if ((int)((ulong)k >> 32) == slot) return null;
            object beams = Member(mod, "genericBeamReceiver");
            if (beams != null) foreach (object k in ((IDictionary)Member(beams, "active")).Keys) if ((int)((ulong)k >> 32) == slot) return null;
            string found = null;
            foreach (DictionaryEntry row in (IDictionary)Member(mod, "teammateMeshes"))
            {
                ulong k = (ulong)row.Key;
                if ((int)(k >> 32) != slot) continue;
                var r = Member(row.Value, "renderer") as Renderer;
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (found != null || !((HashSet<int>)Member(p, "gateLive")).SetEquals(new[] { r.gameObject.GetInstanceID() })
                    || ((HashSet<ulong>)Member(p, "gateMeshEnds")).Contains(k)) return null;
                meshKey = k; visual = r.GetInstanceID(); found = (uint)k + ":" + Convert.ToInt32(Member(Member(row.Value, "frame"), "part"));
            }
            return found;
        }
        catch (Exception) { return null; }
    }
    static bool PeerTrailEnded(string tag, int slot, ulong key)
    {
        try { return ((HashSet<ulong>)Member(TrailProbe(tag, slot), "gateMeshEnds")).Contains(key); }
        catch (Exception) { return false; }
    }


    Dictionary<int, Vector2> NativePositions(string tag, int slot, PlayerController owner)
    {
        var result = new Dictionary<int, Vector2>();
        object probe = TrailProbe(tag, slot);
        if (probe == null || !ReferenceEquals(Member(probe, "gateGun"), sweepGun)
            || !ReferenceEquals(Member(probe, "gateOwner"), owner)) return result;
        var native = (HashSet<int>)Member(probe, "nativeBorrow");
        var derived = (HashSet<int>)Member(probe, "derivedBirths");
        foreach (var row in (Dictionary<Projectile, int>)Member(probe, "gateBorrow"))
        {
            Projectile shot = row.Key;
            if (shot == null || !shot.gameObject.activeInHierarchy || !ReferenceEquals(shot.Owner, owner)
                || !SameSource(shot, sweepGun) || row.Value <= 0 || !(derived.Contains(row.Value)
                || (!shot.SpawnedFromOtherPlayerProjectile && native.Contains(row.Value)))) continue;
            result.Add(row.Value, shot.transform.position);
        }
        return result;
    }

    static double NextOwnerWindow(double start, double previousDue, bool moved)
    {
        return moved ? Math.Min(start + 16, previousDue + 1) : previousDue;
    }
    static bool SameSource(Projectile shot, Gun expected)
    {
        return shot != null && expected != null && ReferenceEquals(shot.PossibleSourceGun, expected);
    }
    static bool SawRoot(int[] c) { return c[1] > 0 || c[5] != 0; }
    static bool LatchRoot(ref bool seen, int[] c)
    {
        if (seen || !SawRoot(c)) return false;
        seen = true;
        return true;
    }
    static bool StrictPresentation(int[] before, int[] end)
    {
        return end[7] != 0 && before[5] != 0 && (before[2] != 0 || before[6] != 0);
    }
    static bool MovedNative(Vector2 previous, Vector2 current)
    {
        float d = (current - previous).sqrMagnitude;
        return !Single.IsInfinity(d) && d > .0001f;
    }
    static bool? MergeMuzzle(bool? a, bool? b)
    {
        return a == true || b == true ? (bool?)true : a == false && b == false ? (bool?)false : null;
    }
    static bool? PoolMuzzle(VFXPool pool, out int count)
    {
        count = 0;
        if (pool == null) return null;
        if (pool.type == VFXPoolType.None) return false;
        bool first = pool.type == VFXPoolType.Single || pool.type == VFXPoolType.All;
        if ((!first && pool.type != VFXPoolType.RandomGroups && pool.type != VFXPoolType.SequentialGroups)
            || pool.effects == null) return null;
        bool? found = false;
        for (int i = 0; i < (first ? Math.Min(1, pool.effects.Length) : pool.effects.Length); i++)
        {
            var group = pool.effects[i];
            if (group == null || group.effects == null) return null;
            foreach (var item in group.effects)
            {
                if (item == null) return null;
                if (ReferenceEquals(item.effect, null)) continue;
                if (item.effect == null || item.effect.GetComponentsInChildren<Renderer>(true).Length == 0) return null;
                count = checked(count + 1); found = true;
            }
        }
        return found;
    }
    static bool? PoolMuzzle(VFXPool pool) { int n; return PoolMuzzle(pool, out n); }
    static bool? SourceMuzzle(Gun gun) { string kind; int n; return SourceMuzzle(gun, out kind, out n); }
    static bool? SourceMuzzle(Gun gun, out string kind, out int count)
    {
        kind = null; count = 0;
        try
        {
            if (gun == null || !gun.usesContinuousMuzzleFlash || gun.DefaultModule == null
                || gun.modifiedFinalVolley != null || gun.OptionalReloadVolley != null || gun.alternateVolley != null
                || PoolMuzzle(gun.finalMuzzleFlashEffects) != false || PoolMuzzle(gun.CriticalMuzzleFlashEffects) != false)
                return null;
            var volley = gun.Volley;
            if (volley != null && (volley.projectiles == null || volley.projectiles.Count != 1
                || !ReferenceEquals(volley.projectiles[0], gun.DefaultModule))) return null;
            var m = gun.DefaultModule;
            if (m.usesOptionalFinalProjectile || m.shootStyle == ProjectileModule.ShootStyle.Charged) return null;
            if (m.chargeProjectiles != null)
                foreach (var c in m.chargeProjectiles)
                    if (c == null || (c.UsesOverrideMuzzleFlashVfxPool && PoolMuzzle(c.OverrideMuzzleFlashVfxPool) != false))
                        return null;
            var pool = gun.muzzleFlashEffects;
            if (pool != null && Enum.IsDefined(typeof(VFXPoolType), pool.type)) kind = pool.type.ToString();
            return PoolMuzzle(pool, out count);
        }
        catch (Exception) { kind = null; count = 0; return null; }
    }
    static bool? ReadMuzzle(string proof)
    {
        return proof == "false" ? (bool?)false : proof == "true" ? (bool?)true : null;
    }
    static string MuzzleFields(bool? state)
    {
        return ",\"muzzleSpawnable\":" + (state.HasValue ? SynBool(state.Value) : "null")
            + ",\"muzzleSpawnableReason\":" + Quote(state == true ? "authored_drawable_prefab" :
                state == false ? "current_pools_explicitly_empty" : "no_complete_current_pool_proof");
    }

    string ArmedMuzzleFields(bool local, PlayerController p, bool needMuzzle, out bool? state)
    {
        state = null;
        // Rebind on the emission frame: the baseline loop can yield after the clone was equipped.
        bool current = local && p != null && sweepGun != null && p.CurrentGun == sweepGun && OwnsSweepGun(p);
        bool continuous = needMuzzle || (current && sweepGun.usesContinuousMuzzleFlash);
        string fields = ",\"continuous\":" + SynBool(continuous);
        // Absent is not a negative or an unknown capability claim; the probe can supply its own sample.
        if (!current || !continuous) return fields;
        string pool; int count;
        state = SourceMuzzle(sweepGun, out pool, out count);
        return fields + MuzzleFields(state) + ",\"muzzlePoolType\":" + Quote(pool)
            + ",\"muzzleEffectCount\":" + (state.HasValue ? count.ToString(Invariant) : "null");
    }

    readonly Dictionary<int, BeamController> caseBeamObjects = new Dictionary<int, BeamController>();

    void SampleCaseBeams(PlayerController p, string fields, HashSet<int> liveBeamIds, HashSet<int> nextBeamIds,
                         ref int beamBirths, ref int beamPeak)
    {
        nextBeamIds.Clear();
        if (sweepGun.ActiveBeams != null)
            foreach (var entry in sweepGun.ActiveBeams)
                if (entry.beam != null && entry.beam.gameObject.activeInHierarchy
                    && ReferenceEquals(entry.beam.Owner, p) && ReferenceEquals(entry.beam.Gun, sweepGun))
                {
                    nextBeamIds.Add(entry.beam.GetInstanceID());
                    caseBeamObjects[entry.beam.GetInstanceID()] = entry.beam;
                }
        foreach (int id in liveBeamIds)
        {
            BeamController beam;
            if (caseBeamObjects.TryGetValue(id, out beam) && beam != null && beam.gameObject.activeInHierarchy
                && ReferenceEquals(beam.Owner, p) && ReferenceEquals(beam.Gun, sweepGun)) nextBeamIds.Add(id);
            else caseBeamObjects.Remove(id);
        }
        foreach (int id in liveBeamIds)
            if (!nextBeamIds.Contains(id)) EmitEvent("beam_leave", fields + ",\"instance\":" + id + "}");
        foreach (int id in nextBeamIds)
            if (!liveBeamIds.Contains(id))
            {
                beamBirths++;
                sweepFired = true;
                EmitEvent("beam_enter", fields + ",\"instance\":" + id + "}");
            }
        beamPeak = Math.Max(beamPeak, nextBeamIds.Count);
        liveBeamIds.Clear();
        liveBeamIds.UnionWith(nextBeamIds);
    }

    IEnumerable GunLeg(PlayerController p, string actor, bool regression)
    {
        bool local = role == actor;
        int id = sweepIds[sweepIndex], slot = actor == "host" ? 0 : clientLabSlot;
        Gun definition = PickupObjectDatabase.GetById(id) as Gun;
        bool needMuzzle = definition == null || definition.usesContinuousMuzzleFlash;
        bool bsg = id == 21;
        double start = SynNow;
        // Both roles budget for charge and two possible quiet epochs, not a longer peer tail.
        sweepDeadline = start + (bsg ? 48 : 52); // up to two longer owner epochs, not peer tail time
        string tag = "gun_" + id + "_" + actor;
        string fields = "{\"caseId\":" + Quote(tag) + ",\"pickupObjectId\":" + id
            + ",\"actor\":" + Quote(actor) + ",\"actorSlot\":" + slot + ",\"clientSlot\":" + clientLabSlot
            + ",\"index\":" + sweepIndex + ",\"total\":" + sweepIds.Length
            + ",\"roomKey\":" + Quote(SSRoomKey(p.CurrentRoom)) + ",\"run\":" + Quote(Env("RUN_ID"));
        EmitEvent(regression ? "gun_begin" : "case_begin", fields + ",\"character\":" + Quote(p.characterIdentity.ToString()) + "}");
        sweepGun = null;
        sweepNote = "";
        sweepFired = false;
        sweepEffective = -1;
        localBirths = 0;
        var fixture = new SweepFixture();
        bool gateBegan = false;
        bool? muzzleSpawnable = null;
        bool rootObserved = false;
        Func<string, int, bool, int[]> observe = delegate(string phase, int e, bool publish)
        {
            int[] c = Census(phase, e, publish);
            if (LatchRoot(ref rootObserved, c) && local) OwnFile(tag + ".root-seen", tag);
            return c;
        };
        bool baseline = true, valid = true;
        int epoch = 0;
        int? originalFunds = null;
        try
        {
            if (local)
            {
                int liveSlot = role == "host" ? 0 : (byte)Member(EtgMultiplayerPlugin.Instance, "mySlot");
                fixture.Acquire(GrantedStarters(p), p, definition, id, slot, liveSlot);
                sweepInventory = p.inventory; sweepGun = fixture.Gun;
                // All prior references except the independently proven starter remain forbidden.
                sweepOriginal = fixture.Borrow ? fixture.Bag.Where(g => !ReferenceEquals(g, sweepGun)).ToArray() : fixture.Bag;
                CheckSyn(OwnsSweepGun(p), "Unverified fixture owner " + tag);
                fixture.Watch(SweepProjectile);
            }
            PickupProbe("BeginGunGate", tag, id, slot, local, sweepGun); gateBegan = true;
            if (local && sweepGun.RequiresFundsToShoot)
            {
                originalFunds = p.carriedConsumables.Currency;
                p.carriedConsumables.Currency = sweepGun.CurrencyCostPerShot;
            }
            foreach (object tick in RegressionBarrier(tag + ".equipped")) yield return null;
            // A continuous root is captured on the first real fire edge. Let the
            // receiving primary hand bind before releasing the existing armed barrier.
            double baselineEnd = SynNow + .30, due = SynNow + 3, sample = 0;
            int boundSamples = 0;
            do
            {
                bool log = SynNow >= sample;
                var b = Census("base", 0, log);
                if (log) sample = SynNow + .1;
                baseline &= b[0] == 0 && b[1] == 0 && b[4] == 0;
                valid &= b[3] == 1;
                if (!local && needMuzzle && b[7] == 0) boundSamples = 0;
                else if (log) boundSamples++;
                yield return null;
            } while ((SynNow < baselineEnd || boundSamples < 3) && SynNow < due && valid);
            if (boundSamples < 3 || !valid) throw new TimeoutException("Unbound gun census: " + tag);
            // Sample all three fields together at the armed event, after the binding wait.
            EmitEvent("gun_armed", fields + ArmedMuzzleFields(local, p, needMuzzle, out muzzleSpawnable)
                + (local && sweepGun != null && ReferenceEquals(p.CurrentGun,sweepGun) && OwnsSweepGun(p)
                    ? (string)PickupProbe("GunGateMuzzleCandidates",sweepGun) : "")
                + ",\"baseline\":" + SynBool(baseline) + "}");
            PickupProbe("GunGateFire");
            bool capture = PeerFile("capture.test");
            foreach (object tick in RegressionBarrier(tag + ".armed")) yield return null;
            bool autoReload = false;
            caseBeamObjects.Clear();
            var liveBeamIds = new HashSet<int>();
            var nextBeamIds = new HashSet<int>();
            int beamBirths = 0, beamPeak = 0;
            if (local)
            {
                double hold = needMuzzle ? 1.15 : .45;
                var module = sweepGun.DefaultModule;
                bool charged = module != null && module.shootStyle == ProjectileModule.ShootStyle.Charged;
                // BSG charges on BraveTime, not the driver's wall clock. The cap is a
                // watchdog; only a native ready tier can authorize the release.
                if (bsg || id == 621) hold = 8;
                else if (charged)
                {
                    hold = 1.4;
                    if (module.chargeProjectiles != null)
                    {
                        float minimum = module.chargeProjectiles.Where(x => x != null && x.Projectile != null)
                            .Select(x => x.ChargeTime).DefaultIfEmpty(1f).Min();
                        hold = Math.Max(.6, Math.Min(4.5, minimum + .35));
                    }
                }
                sweepHoldGun = sweepGun;
                double pressed = SynNow;
                needMuzzle |= sweepGun.usesContinuousMuzzleFlash;
                if (needMuzzle) muzzleSpawnable = MergeMuzzle(muzzleSpawnable, SourceMuzzle(sweepGun));
                sweepNote = "Attack=" + sweepGun.Attack();
                needMuzzle |= sweepGun.usesContinuousMuzzleFlash;
                if (needMuzzle) muzzleSpawnable = MergeMuzzle(muzzleSpawnable, SourceMuzzle(sweepGun));
                due = pressed + hold;
                while (SynNow < due && (!bsg || !sweepGun.HasChargedProjectileReady)
                    && (id != 621 || !sweepGun.HasChargedProjectileReady || sweepGun.GetChargeFraction() < 1f))
                {
                    sweepGun.ContinueAttack();
                    needMuzzle |= sweepGun.usesContinuousMuzzleFlash;
                    if (needMuzzle) muzzleSpawnable = MergeMuzzle(muzzleSpawnable, SourceMuzzle(sweepGun));
                    bool log = SynNow >= sample;
                    var b = observe("fire", 0, log);
                    if (capture && !charged && SynNow - pressed >= .12)
                    {
                        StartCoroutine(CaptureView(tag));
                        capture = false;
                    }
                    if (log) sample = SynNow + .1;
                    valid &= b[3] == 1;
                    SampleCaseBeams(p, fields, liveBeamIds, nextBeamIds, ref beamBirths, ref beamPeak);
                    if (liveBeamIds.Count > 0 && b[0] > 0) sweepFired = true;
                    yield return null;
                }
                // Keep idle input suppressed. Do not force a reload, switch or clear effects.
                bool ready = (!bsg && id != 621) || (charged && sweepGun.HasChargedProjectileReady
                    && (id != 621 || sweepGun.GetChargeFraction() >= 1f));
                int beforeRelease = localBirths;
                needMuzzle |= sweepGun.usesContinuousMuzzleFlash;
                if (needMuzzle) muzzleSpawnable = MergeMuzzle(muzzleSpawnable, SourceMuzzle(sweepGun));
                bool released = sweepGun.CeaseAttack(ready);
                SampleCaseBeams(p, fields, liveBeamIds, nextBeamIds, ref beamBirths, ref beamPeak);
                if (originalFunds.HasValue)
                    sweepNote += ";funds=" + sweepGun.CurrencyCostPerShot + "->" + p.carriedConsumables.Currency;
                autoReload = sweepFired && module != null && module.GetModNumberOfShotsInClip(sweepGun.CurrentOwner) == 1;
                if (capture && charged) StartCoroutine(CaptureView(tag));
                string release = "";
                if (bsg || id == 621)
                {
                    valid &= ready && released && beforeRelease == 0 && localBirths > 0;
                    release = ",\"chargeReady\":" + SynBool(ready) + ",\"released\":" + SynBool(released)
                        + ",\"heldMs\":" + (int)((SynNow - pressed) * 1000) + ",\"clipCapacity\":" + sweepGun.ClipCapacity
                        + ",\"beforeRelease\":" + beforeRelease;
                }
                SampleCaseBeams(p, fields, liveBeamIds, nextBeamIds, ref beamBirths, ref beamPeak);
                if (needMuzzle) muzzleSpawnable = MergeMuzzle(muzzleSpawnable, SourceMuzzle(sweepGun));
                OwnFile(tag + ".muzzle", !needMuzzle ? "not_continuous" : muzzleSpawnable == false ? "false" : muzzleSpawnable == true ? "true" : "unknown");
                EmitEvent("gun_stop", fields + MuzzleFields(muzzleSpawnable) + ",\"fired\":" + SynBool(sweepFired) + ",\"births\":" + localBirths
                    + ",\"beamBirths\":" + beamBirths + ",\"beamCount\":" + beamPeak + release + "}");
                OwnFile(tag + ".stop", tag);
            }
            else while (!SweepSignal(tag + ".stop", tag))
            {
                bool log = SynNow >= sample;
                var flight = observe("fire", 0, log);
                valid &= flight[3] == 1;
                if (capture && flight[8] > 0 && !log)
                {
                    StartCoroutine(CaptureView(tag));
                    capture = false;
                }
                if (log) sample = SynNow + .1;
                yield return null;
            }

            if (!local)
            {
                string proof = PickupRead(tag + ".muzzle");
                needMuzzle |= proof != "not_continuous";
                muzzleSpawnable = ReadMuzzle(proof);
            }
            bool strictMuzzle = needMuzzle && muzzleSpawnable != false;

            // Clock domains are independent. Only a matching epoch barrier starts the peer's timer.
            // If a late local birth invalidates quiet, the fixed peer deadline does NOT move.
            bool bsgDrawn = false;
            while (++epoch <= 2)
            {
                string key = tag + "." + epoch;
                string result;
                if (local)
                {
                    int zeros = 0, births = localBirths, observedBeams = beamBirths;
                    bool reloadSeen = false;
                    double settleStart = SynNow;
                    due = settleStart + (bsg ? 12 : 8);
                    Dictionary<int, Vector2> priorNative = null;
                    sample = SynNow + .1;
                    while (zeros < 3)
                    {
                        CheckSyn(OwnsSweepGun(p) && p.CurrentGun == sweepGun, "Owner switched before quiet");
                        bool log = SynNow >= sample;
                        double now = SynNow;
                        if (!bsg && priorNative == null && now >= settleStart + 7 && now < due)
                            priorNative = NativePositions(tag, slot, p);
                        // Finish an existing real zero streak; never move the deadline for a disappearance.
                        bool finishingZeros = now >= due && (zeros == 1 || zeros == 2) && valid && baseline && sweepFired
                            && now < Math.Min(settleStart + 16, due + 1);
                        if (now >= due && !finishingZeros)
                        {
                            if (bsg || !valid || !baseline || !sweepFired || priorNative == null || now >= settleStart + 16) break;
                            var current = NativePositions(tag, slot, p);
                            foreach (int g in current.Keys.ToArray())
                            {
                                Vector2 previous;
                                if (!priorNative.TryGetValue(g, out previous) || !MovedNative(previous, current[g])) current.Remove(g);
                            }
                            due = NextOwnerWindow(settleStart, due, current.Count != 0);
                            if (due <= now) break;
                            priorNative = current;
                        }
                        var c = observe("settle", epoch, log);
                        SampleCaseBeams(p, fields, liveBeamIds, nextBeamIds, ref beamBirths, ref beamPeak);
                        bool reloading = sweepGun.IsReloading;
                        reloadSeen |= reloading;
                        valid &= c[3] == 1 && (!reloading || autoReload);
                        if (c[3] != 1 || reloading || c[0] != 0 || births != localBirths || liveBeamIds.Count != 0 || observedBeams != beamBirths) zeros = 0;
                        else if (log) zeros++;
                        births = localBirths;
                        observedBeams = beamBirths;
                        if (log) sample = SynNow + .1;
                        if (finishingZeros && zeros == 0) break; // revoked even on an unscheduled frame
                        if (zeros < 3) yield return null;
                    }
                    bool quiet = zeros == 3 && valid && baseline && sweepFired;
                    EmitEvent(quiet ? "owner_quiet" : "owner_unproven", fields + MuzzleFields(muzzleSpawnable) + ",\"epoch\":" + epoch
                        + ",\"births\":" + births + ",\"beamBirths\":" + beamBirths + ",\"beamCount\":" + beamPeak + ",\"zeros\":" + zeros + ",\"valid\":" + SynBool(valid)
                        + ",\"reloadSeen\":" + SynBool(reloadSeen) + ",\"reloading\":" + SynBool(sweepGun.IsReloading) + "}");
                    if (quiet) OwnFile(key + ".registered-trails", (string)PickupProbe("RegisteredTrailOffer"));
                    OwnFile(key + ".quiet", quiet ? "quiet" : "unproven");
                    bool revoked = false, trailOffered = false, trailAnswered = false, trailTerminal = false;
                    object trailAccepted = null, offeredWitness = null;
                    string acceptedKey = null;
                    do
                    {
                        bool log = SynNow >= sample;
                        var c = observe("owner_wait", epoch, log);
                        SampleCaseBeams(p, fields, liveBeamIds, nextBeamIds, ref beamBirths, ref beamPeak);
                        if (log) sample = SynNow + .1;
                        valid &= c[3] == 1;
                        revoked |= c[0] != 0 || births != localBirths || sweepGun.IsReloading || liveBeamIds.Count != 0 || observedBeams != beamBirths;
                        CheckSyn(OwnsSweepGun(p) && p.CurrentGun == sweepGun, "Owner switched during tail");
                        if (log && quiet && valid && !revoked && !trailTerminal)
                        {
                            if (!trailAnswered)
                            {
                                object current; string live = LiveSourceTrail(tag, slot, out current);
                                if (live != null && !trailOffered) { offeredWitness = current; OwnFile(key + ".trail-offer", live); trailOffered = true; }
                                string request = trailOffered ? PickupRead(key + ".trail-check") : null;
                                if (request != null)
                                {
                                    // Fresh post-deadline check; a previously terminal source never grants extra time.
                                    trailAccepted = live == request && ReferenceEquals(current, offeredWitness) ? current : null;
                                    acceptedKey = trailAccepted == null ? null : live;
                                    OwnFile(key + ".trail-allow", acceptedKey ?? "none");
                                    trailAnswered = true;
                                }
                            }
                        }
                        if (!trailTerminal && acceptedKey != null && TrailTerminal(trailAccepted))
                        {
                            OwnFile(key + ".trail-end", acceptedKey);
                            trailTerminal = true;
                        }
                        result = PickupRead(key + ".tail");
                        if (result == null) yield return null;
                    } while (result == null);
                    if (quiet && revoked)
                    {
                        EmitEvent("quiet_revoked", fields + ",\"epoch\":" + epoch + "}");
                        result = epoch == 1 ? "retry" : "unproven";
                    }
                    if (!valid || !quiet || (result == "clear" && rootObserved
                        && PickupRead(key + ".root-proof") != "proved")) result = "unproven";
                    OwnFile(key + ".decision", result);
                }
                else
                {
                    string state;
                    while ((state = PickupRead(key + ".quiet")) == null)
                    {
                        bool log = SynNow >= sample;
                        var c = observe("drain", epoch, log);
                        if (capture && c[8] > 0)
                        {
                            StartCoroutine(CaptureView(tag));
                            capture = false;
                        }
                        valid &= c[3] == 1;
                        if (bsg && epoch == 1 && log && c[2] != 0 && c[8] > 0) bsgDrawn = true;
                        if (log) sample = SynNow + .1;
                        yield return null;
                    }
                    result = "unproven";
                    if (state == "quiet")
                    {
                        // Do not accept a first presentation that only appeared in the tail.
                        PickupProbe("ReceiveRegisteredTrailOffer", PickupRead(key + ".registered-trails") ?? "", epoch);
                        var witness = observe("drain", epoch, true);
                        valid &= witness[3] == 1;
                        if (bsg && epoch == 1 && witness[2] != 0 && witness[8] > 0) bsgDrawn = true;
                        double at = SynNow;
                        float sim = BraveTime.ScaledTimeSinceStartup;
                        EmitEvent("tail_begin", fields + ",\"epoch\":" + epoch + "}");
                        int zeros = 0;
                        sample = 0;
                        while (SynNow - at < 2.0 || (BraveTime.ScaledTimeSinceStartup - sim < .8f && SynNow - at < 4.0))
                        {
                            bool log = SynNow >= sample;
                            var c = observe("tail", epoch, log);
                            valid &= c[3] == 1;
                            if (c[0] + c[1] + c[4] != 0) zeros = 0;
                            else if (log) zeros++;
                            if (log) sample = SynNow + .1;
                            yield return null;
                        }
                        bool offered = PeerFile(key + ".trail-offer");
                        var last = offered ? observe("tail_deadline", epoch, true) : null;
                        int ms = (int)((SynNow - at) * 1000), simMs = (int)((BraveTime.ScaledTimeSinceStartup - sim) * 1000);
                        bool tailExtendedForSourceTrail = false, proofComplete = false;
                        double trailDeadline = at + 6.0, retiredAt = -1;
                        ulong meshKey = 0; int visual = 0; string candidate = null;
                        if (offered && valid && baseline && last[3] == 1 && ms >= 2000 && simMs >= 800 && last[0] > 0)
                            candidate = SolePeerTrail(tag, slot, last, out meshKey, out visual);
                        bool freezeResidual = candidate != null && PickupRead(key + ".trail-offer") == candidate;
                        if (freezeResidual)
                        {
                            EmitEvent("source_trail_checkpoint", fields + ",\"epoch\":" + epoch + ",\"realMs\":" + ms + ",\"alive\":" + last[0] + "}");
                            OwnFile(key + ".trail-check", candidate);
                            string answer = null;
                            double handshake = Math.Min(at + 6.0, SynNow + .35);
                            while (SynNow < handshake && (answer = PickupRead(key + ".trail-allow")) == null)
                            {
                                yield return null;
                                var wait = observe("tail_checkpoint", epoch, true);
                                ulong waitKey; int waitVisual;
                                if (SolePeerTrail(tag, slot, wait, out waitKey, out waitVisual) != candidate || waitKey != meshKey || waitVisual != visual) break;
                            }
                            if (answer == candidate && SynNow < at + 6.0)
                            {
                                tailExtendedForSourceTrail = true;
                                double clearAt = -1;
                                zeros = 0; sample = 0;
                                while (SynNow < trailDeadline)
                                {
                                    // The owner's terminal is independent of whether the receiver still draws.
                                    if (retiredAt < 0 && PickupRead(key + ".trail-end") == candidate)
                                    {
                                        retiredAt = SynNow;
                                        trailDeadline = Math.Min(trailDeadline, retiredAt + 1.0);
                                    }
                                    bool log = SynNow >= sample;
                                    last = observe("tail", epoch, log);
                                    valid &= last[3] == 1;
                                    if (!valid || last[1] != 0 || last[4] != 0) break;
                                    if (last[0] > 0)
                                    {
                                        ulong current; int currentVisual;
                                        if (clearAt >= 0 || SolePeerTrail(tag, slot, last, out current, out currentVisual) != candidate || current != meshKey || currentVisual != visual) break;
                                        zeros = 0;
                                    }
                                    else if (retiredAt >= 0 && PeerTrailEnded(tag, slot, meshKey))
                                    {
                                        if (clearAt < 0) clearAt = SynNow;
                                        if (log) zeros++;
                                        if (zeros >= 3 && SynNow - clearAt >= .15 && SynNow + .15 < trailDeadline) { proofComplete = true; break; }
                                    }
                                    if (log) sample = SynNow + .1;
                                    yield return null;
                                }
                            }
                        }
                        last = observe("final", epoch, true);
                        ms = (int)((SynNow - at) * 1000); simMs = (int)((BraveTime.ScaledTimeSinceStartup - sim) * 1000);
                        bool eligible = valid && last[3] == 1 && baseline && ms >= 2000 && simMs >= 800;
                        // Invisible native shots can prove life, never presentation.
                        // These two legs must also have a drawable, bound remote muzzle.
                        // An observed routed root overrides an apparently empty declaration.
                        strictMuzzle |= rootObserved || PeerFile(tag + ".root-seen");
                        bool rootProof = StrictPresentation(witness, last);
                        bool presented = (!bsg || bsgDrawn) && (strictMuzzle ? rootProof : witness[2] != 0);
                        if (eligible && (last[0] > 0 || last[1] > 0 || (freezeResidual && (!proofComplete || SynNow + .15 >= trailDeadline)))) result = "residual";
                        else if (eligible && presented && last[4] == 0 && zeros >= 3) result = "clear";
                        EmitEvent("tail_end", fields + MuzzleFields(muzzleSpawnable) + ",\"epoch\":" + epoch + ",\"alive\":" + last[0]
                            + ",\"muzzle\":" + last[1] + ",\"zeros\":" + zeros + ",\"realMs\":" + ms
                            + ",\"simMs\":" + simMs + ",\"valid\":" + SynBool(eligible)
                            + ",\"presented\":" + SynBool(presented) + ",\"tailExtendedForSourceTrail\":" + SynBool(tailExtendedForSourceTrail) + "}");
                        // Freeze the deadline result first. A resurrection before cleanup
                        // invalidates a clear sample; a late disappearance cannot undo RED.
                        double guard = SynNow + .15;
                        while (result == "clear" && SynNow < guard)
                        {
                            yield return null;
                            if (tailExtendedForSourceTrail && SynNow >= trailDeadline) { result = "residual"; break; }
                            var late = observe("late", epoch, true);
                            strictMuzzle |= rootObserved || PeerFile(tag + ".root-seen");
                            rootProof &= late[7] != 0;
                            if (late[0] > 0 || late[1] > 0) result = "residual";
                            else if (late[3] == 0 || late[4] != 0 || (strictMuzzle && !rootProof))
                                result = "unproven";
                        }
                        OwnFile(key + ".root-proof", rootProof ? "proved" : "none");
                    }
                    OwnFile(key + ".tail", result);
                    while ((result = PickupRead(key + ".decision")) == null) yield return null;
                }
                if (result == "retry") continue;
                gateStop = result != "clear";
                EmitEvent("gun_decision", fields + ",\"epoch\":" + epoch + ",\"outcome\":" + Quote(result) + "}");
                foreach (object tick in RegressionBarrier(tag + ".frozen")) yield return null;
                break;
            }
        }
        finally
        {
            sweepHoldGun = null;
            SweepFixture.Cleanup(
                delegate { fixture.Unwatch(); },
                delegate { if (originalFunds.HasValue) p.carriedConsumables.Currency = originalFunds.Value; },
                delegate { if (gateBegan) PickupProbe("EndGunGate"); },
                delegate { if (local) fixture.Release(role == "host" ? 0 : (byte)Member(EtgMultiplayerPlugin.Instance, "mySlot")); });
        }
        yield return null;
        bool clean = !local || (fixture.Restored() && (fixture.Borrow || sweepGun == null));
        EmitEvent(regression ? "gun_end" : "case_end", fields + ",\"status\":" + Quote(clean ? "ok" : "error")
            + ",\"fired\":" + SynBool(local && sweepFired) + ",\"cleaned\":" + SynBool(clean)
            + ",\"effectivePickupObjectId\":" + (sweepEffective == -1 ? id : sweepEffective)
            + ",\"elapsedMs\":" + (long)((SynNow - start) * 1000) + ",\"detail\":" + Quote(sweepNote) + "}");
        CheckSyn(clean, "Contaminated gun inventory");
        foreach (object tick in RegressionBarrier(tag + ".end")) yield return null;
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
        bool client = role == "client", audioCases = false;
        if (!client)
        {
            double warm = SynNow + 3.0;
            while (SynNow < warm) yield return null;
        }
        for (int i = 0; i < specs.Length; i++)
        {
            string key = specs[i].Trim();
            CheckSyn(key == "347:57:467:468" || Regex.IsMatch(key, @"\A[0-9]+:[0-9]+:[0-9]+\z"), "Bad spec: " + key);
            int[] v = key.Split(':').Select(x => int.Parse(x, Invariant)).ToArray();
            int s = v[0], a = v[1], b = v[2], extra = v.Length == 4 ? v[3] : -1;
            audioCases |= s == 182 || s == 369;
            bool charge169 = key == "145:169:474", damage123 = key == "230:123:421";
            bool active69 = key == "290:18:69", reload58 = key == "437:58:593";
            CheckSyn((s != 145 || charge169) && (s != 230 || damage123) && (s != 290 || active69) && (s != 437 || reload58)
                && (s != 228 || key == "228:176:14") && (s != 229 || key == "229:225:98")
                && (s != 326 || key == "326:377:39") && (s != 347 || key == "347:57:467:468"),
                "Wrong canonical recipe: " + key);
            CheckSyn(used.Add(s) && a != b && extra != a && extra != b
                && s < GameManager.Instance.SynergyManager.synergies.Length, "Bad IDs: " + key);
            string f = i.ToString(Invariant) + ".txt";
            string j = "{\"caseId\":\"syn_" + s.ToString(Invariant) + "\",\"category\":\"synergies\""
                + ",\"synergyIndex\":" + s.ToString(Invariant) + ",\"primaryGunId\":" + a.ToString(Invariant)
                + ",\"partnerId\":" + b.ToString(Invariant) + ",\"extraPartnerId\":" + extra.ToString(Invariant)
                + ",\"index\":" + i.ToString(Invariant)
                + ",\"total\":" + specs.Length.ToString(Invariant);
            double start = SynNow;
            sweepDeadline = start + (charge169 ? 40.0 : 25.0);
            if (client)
            {
                while (!SweepSignal("syn-begin-" + f, key)) yield return null;
                EmitEvent("case_begin", j + "}");
                PickupProbe("SynAudioCase", s);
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
            var originalItem = active69 ? p.CurrentItem : null;
            HoveringGunController[] triggered = null;
            var oldSyn = p.ActiveExtraSynergies.OrderBy(x => x).ToArray();
            Gun prefab = PickupObjectDatabase.GetById(a) as Gun;
            PickupObject partner = PickupObjectDatabase.GetById(b);
            var third = extra >= 0 ? PickupObjectDatabase.GetById(extra) as BasicStatPickup : null;
            float originalHealth = p.healthHaver.GetCurrentHealth();
            float originalArmor = p.healthHaver.Armor;
            int originalMasteries = p.MasteryTokensCollectedThisRun;
            var token = partner as BasicStatPickup;
            CheckSyn(extra < 0 || (third != null && token != null && third.IsMasteryToken && token.IsMasteryToken
                && !p.HasPickupID(extra) && !third.GivesCurrency && !token.GivesCurrency
                && !third.ModifiesDodgeRoll && !token.ModifiesDodgeRoll
                && p.characterIdentity != PlayableCharacters.Robot), "Unsafe third synergy partner for " + key);
            CheckSyn(prefab != null && partner != null && original != null && !inv.DualWielding
                && !p.HasPickupID(a) && !p.HasPickupID(b)
                && (partner is Gun || partner is PassiveItem || partner is PlayerItem)
                && (!(partner is PlayerItem) || acts.Length < p.maxActiveItemsHeld)
                && (inv.maxGuns <= 0 || inv.GunCountModified + (partner is Gun ? 2 : 1) <= inv.maxGuns),
                "Unsafe inventory for " + key);
            EmitEvent("case_begin", j + "}");
            PickupProbe("SynAudioCase", s);
            OwnFile("syn-begin-" + f, key);
            Gun g = inv.AddGunToInventory(prefab, true);
            CheckSyn(g != null && g != prefab && !guns.Contains(g)
                && g.PickupObjectId == a && p.CurrentGun == g, "Primary not owned");
            Gun other = null;
            PassiveItem pi = null, piExtra = null;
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
                        if (third != null)
                        {
                            CheckSyn(pi != null && !p.HasPickupID(extra), "First mastery partner missing or third already present");
                            LootEngine.GivePrefabToPlayer(third.gameObject, p);
                            piExtra = p.passiveItems.Except(pass).Single(x => x.PickupObjectId == extra);
                            CheckSyn(piExtra != third && !ReferenceEquals(piExtra, pi)
                                && p.passiveItems.Except(pass).Count() == 2, "Unexpected mastery partner instance");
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
                        if (damage123)
                        {
                            var hp = p.healthHaver;
                            due = SynNow + 3.0;
                            while (!hp.IsVulnerable && SynNow < due) yield return null;
                            CheckSyn(on && hp.IsVulnerable && !hp.PreventAllDamage && !hp.NextShotKills && !hp.HasCrest
                                && (hp.GetCurrentHealth() > 1f || (!hp.NextDamageIgnoresArmor && hp.Armor > 1f)),
                                "Unsafe #123 damage trigger");
                            bool received = false;
                            Action<PlayerController> hit = owner => received = owner == p;
                            p.OnReceivedDamage += hit;
                            try
                            {
                                hp.ApplyDamage(0.5f, Vector2.zero, "Lab synergy 230", CoreDamageTypes.None, DamageCategory.Normal);
                            }
                            finally
                            {
                                p.OnReceivedDamage -= hit;
                                hp.ForceSetCurrentHealth(originalHealth);
                                hp.Armor = originalArmor;
                            }
                            CheckSyn(received, "Missing native OnReceivedDamage");
                        }
                        if (active69)
                        {
                            CheckSyn(on && ai != null && p.activeItems.Contains(ai) && UseItemMethod != null, "Missing #69");
                            SelectedItemIndexField.SetValue(p, p.activeItems.IndexOf(ai));
                            CheckSyn(p.CurrentItem == ai && ai.CanBeUsed(p) && !ai.IsOnCooldown && !ai.IsActive, "#69 unavailable");
                            bool usedItem = false;
                            Action<PlayerController, PlayerItem> used69 = (owner, item) => usedItem = owner == p && item == ai;
                            p.OnUsedPlayerItem += used69;
                            try { UseItemMethod.Invoke(p, null); }
                            finally { p.OnUsedPlayerItem -= used69; }
                            CheckSyn(usedItem && ai.IsActive, "Missing native #69 activation");
                        }
                        if (damage123 || active69 || reload58)
                        {
                            // Enable runs synchronously on the callback. Keep these exact instances
                            // for the retirement wait; the independent probe measures the drawable peak.
                            Gun target = reload58 ? other : g;
                            triggered = p.GetComponentsInChildren<HoveringGunController>()
                                .Where(h => ReferenceEquals(Member(h, "m_owner"), p)
                                    && ReferenceEquals(Member(h, "m_targetGun"), target)).ToArray();
                            hover = triggered.Length;
                        }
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
                    due = SynNow + (charge169 ? 5.0 : g.DefaultModule != null && g.DefaultModule.shootStyle == ProjectileModule.ShootStyle.Charged
                        ? 1.4 : (phase == 0 ? 0.35 : 0.45));
                    while (SynNow < due && (!charge169 || !g.HasChargedProjectileReady))
                    {
                        g.ContinueAttack();
                        if (secGun != null) secGun.ContinueAttack();
                        if (phase == 1 && g.ActiveBeams != null)
                            beams = Math.Max(beams, g.ActiveBeams.Count);
                        yield return null;
                    }
                    CheckSyn(!charge169 || g.HasChargedProjectileReady, "No live #169 charge tier");
                    sweepHoldGun = null;
                    g.CeaseAttack(true);
                    if (secGun != null) secGun.CeaseAttack(true);
                    bool hasReloadSyn = !reload58 && phase == 1 && (g.GetComponent<FireOnReloadSynergyProcessor>() != null
                        || (pi != null && pi.GetComponent<FireOnReloadSynergyProcessor>() != null));
                    if (hasReloadSyn && g.ClipShotsRemaining > 0)
                    {
                        g.ClipShotsRemaining = 0;
                    }
                    if (reload58)
                    {
                        // HoveringGunController.UpdateFiring observes the real IsReloading interval.
                        CheckSyn(synProj > 0 && (g.IsReloading || g.Reload()), "Missing #58 shot/reload");
                        while (g.IsReloading && SynNow < sweepDeadline) yield return null;
                        CheckSyn(!g.IsReloading, "#58 reload timeout");
                    }
                    else g.Reload();
                    if (hasReloadSyn && g.IsReloading && g.OnReloadPressed != null)
                    {
                        g.OnReloadPressed(p, g, true);
                    }
                    due = SynNow + (phase == 1 ? 0.5 : 0.35);
                    while (SynNow < due) yield return null;
                    if (charge169)
                    {
                        // A live baseline projectile rechecks synergy every Update. Do not
                        // add #474 until the baseline hole has actually expired.
                        Projectile shot = g.LastProjectile;
                        while (shot != null && shot.Owner == p && shot.gameObject.activeInHierarchy && SynNow < sweepDeadline)
                            yield return null;
                        CheckSyn(SynNow < sweepDeadline, "#169 projectile retirement timeout");
                    }
                    if (phase == 0) baseCount = synProj;
                }
                if (damage123 || active69)
                {
                    while (((active69 && ai != null && ai.IsActive) || triggered.Any(h => h != null)) && SynNow < sweepDeadline)
                        yield return null;
                    CheckSyn(SynNow < sweepDeadline, "Transient hover retirement timeout");
                }
                else if (triggered == null) hover = UnityEngine.Object.FindObjectsOfType<HoveringGunController>().Length;
                OwnFile("syn-end-" + f, key);
                while (!SweepSignal("syn-ack-" + f, key)) yield return null;
            }
            finally
            {
                sweepHoldGun = null;
                if (g != null) g.PostProcessProjectile -= SynProjectile;
                if (originalItem != null && p.activeItems.Contains(originalItem))
                    SelectedItemIndexField.SetValue(p, p.activeItems.IndexOf(originalItem));
            }

            CheckSyn(p.inventory == inv, "Inventory changed");
            if (other != null)
            {
                CheckSyn(inv.AllGuns.Single(x => x.PickupObjectId == b) == other, "Partner changed");
                inv.DestroyGun(other);
            }
            if (third != null)
            {
                CheckSyn(pi != null && piExtra != null
                    && p.passiveItems.Single(x => x.PickupObjectId == extra) == piExtra
                    && p.passiveItems.Single(x => x.PickupObjectId == b) == pi, "Mastery partner ownership changed");
                p.RemovePassiveItem(extra);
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
            if (third != null)
            {
                p.healthHaver.ForceSetCurrentHealth(originalHealth);
                p.healthHaver.Armor = originalArmor;
                CheckSyn(p.MasteryTokensCollectedThisRun == originalMasteries, "Synergy fixture changed mastery progression");
            }
            bool off = p.ActiveExtraSynergies != null && !p.ActiveExtraSynergies.Contains(s);
            bool clean = g == null && inv.AllGuns.SequenceEqual(guns)
                && p.passiveItems.SequenceEqual(pass) && p.activeItems.SequenceEqual(acts)
                && (!active69 || p.CurrentItem == originalItem)
                && (!damage123 || (p.healthHaver.GetCurrentHealth() == originalHealth && p.healthHaver.Armor == originalArmor))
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
        PickupProbe("SynAudioCase", -1);
        if (audioCases)
        {
            sweepDeadline = SynNow + 6.0;
            OwnFile(role + "-syn-audio-ready", "yes");
            string peerAudio = (client ? "host" : "client") + "-syn-audio-ready";
            while (!SweepSignal(peerAudio, "yes")) yield return null;
            double due = SynNow + 0.6;
            while (SynNow < due) yield return null;
            PickupProbe("SynAudioSample", 1);
            due = SynNow + 0.25;
            while (SynNow < due) yield return null;
            PickupProbe("SynAudioSample", 2);
        }
    }


    IEnumerator shrineSellRun;
    string shrineSellCaseFields;

    void SSBegin(string fields)
    {
        if (shrineSellCaseFields != null) throw new InvalidOperationException("Overlapping Shrine/SellPit cases.");
        shrineSellCaseFields = fields;
        EmitEvent("case_begin", fields + "}");
    }

    void SSEnd(string status)
    {
        string fields = shrineSellCaseFields;
        if (fields == null) return;
        shrineSellCaseFields = null;
        EmitEvent("case_end", fields + ",\"status\":" + Quote(status) + "}");
    }

    void SSProduct(bool passed, string detail)
    {
        if (passed) return;
        SSEnd("error");
        throw new TimeoutException(detail);
    }

    static long[] SSRead() { return (long[])PickupProbe("SSSnapshot"); }

    void ShrineSellSweep(EtgMultiplayerPlugin mod, PlayerController p)
    {
        try
        {
            if (PeerFile("host-shrine-sell-stop") || PeerFile("client-shrine-sell-stop"))
            {
                SSEnd("incomplete");
                StopShrineSell();
                Done();
                return;
            }
            bool legacy = scenario == "shrine_sell_sweep";
            if (shrineSellRun == null) shrineSellRun = legacy ? ShrineSellCases(mod, p) : NpcCases(mod, p).GetEnumerator();
            else if (!legacy && SynNow > sweepDeadline)
                throw new TimeoutException("NPC sweep deadline: " + (shrineSellCaseFields ?? "readiness"));
            if (!shrineSellRun.MoveNext()) { StopShrineSell(); Done(); }
        }
        catch (TimeoutException e)
        {
            SSEnd("incomplete");
            StopShrineSell();
            EmitEvent(scenario == "shrine_sell_sweep" ? "shrine_sell_incomplete" : "npc_incomplete",
                "{\"detail\":" + Quote(e.Message) + "}");
            OwnFile(role + "-shrine-sell-stop", "incomplete");
            Done();
        }
        catch
        {
            SSEnd("incomplete");
            StopShrineSell();
            throw;
        }
    }

    void StopShrineSell()
    {
        IDisposable run = shrineSellRun as IDisposable;
        shrineSellRun = null;
        try { if (run != null) run.Dispose(); }
        finally { if (scenario == "shrine_sell_sweep") PickupProbe("SSDisarm"); Release(); }
    }

    static GameObject SSRetrieve(string guid, string name, string path)
    {
        EncounterDatabaseEntry entry = EncounterDatabase.GetEntry(guid);
        if (entry == null || !String.Equals(entry.path, path, StringComparison.OrdinalIgnoreCase))
            throw new TimeoutException("Canonical entry absent: " + name);
        if (entry.assetBundle != null && entry.assetBundle.Contains(entry.path))
            return entry.assetBundle.LoadAsset<GameObject>(entry.path);
        // A placeable can be packaged in a shared bundle rather than the encounter index bundle.
        foreach (string bundleName in new[] { "shared_base_001", "shared_auto_001", "shared_auto_002", "brave_resources_001" })
        {
            AssetBundle bundle = ResourceManager.LoadAssetBundle(bundleName);
            if (bundle != null && bundle.Contains(entry.path)) return bundle.LoadAsset<GameObject>(entry.path);
        }
        throw new TimeoutException("Canonical prefab not in loaded native bundles: " + name);
    }

    static void SSSafeRoom(PlayerController p, RoomHandler room)
    {
        List<AIActor> enemies = room == null ? null : room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
        if (room == null || p.CurrentRoom != room || p.IsGhost || p.healthHaver == null || p.healthHaver.IsDead
            || p.IsInputOverridden || p.carriedConsumables == null || room.IsSealed
            || (enemies != null && enemies.Count > 0))
            throw new TimeoutException("Need same unsealed room without enemies or input overrides.");
    }

    string SSRoomKey(RoomHandler room)
    { return room.area.basePosition.x.ToString(Invariant) + "|" + room.area.basePosition.y.ToString(Invariant); }
    static string SSPosition(Vector2 at) { return PickupNum(at.x) + "|" + PickupNum(at.y); }
    static Vector2 SSParsePosition(string value)
    {
        string[] xy = value.Split('|');
        if (xy.Length != 2) throw new TimeoutException("Fixture coordinates missing.");
        Vector2 at = new Vector2(Single.Parse(xy[0], Invariant), Single.Parse(xy[1], Invariant));
        if (!IsFiniteVec(at)) throw new TimeoutException("Non-finite fixture coordinates.");
        return at;
    }

    static bool SSFloor(RoomHandler room, Vector2 at)
    {
        Dungeon dungeon = GameManager.Instance.Dungeon;
        IntVector2 cell = at.ToIntVector2();
        return dungeon.data.CheckInBoundsAndValid(cell) && dungeon.data[cell].type == CellType.FLOOR
            && dungeon.GetRoomFromPosition(cell) == room;
    }

    // The probe owns packet/effect evidence. The driver supplies only fixture,
    // interaction and live state observations, separated by two-sided barriers.
    sealed class NpcFixture
    {
        public EtgMultiplayerPlugin mod;
        public PlayerController player;
        public RoomHandler room;
        public object connection;
        public int slot, id;
        public uint binding;
        public string tag, fields;
        public IntVector2 cell;

        public string Location()
        {
            return ",\"cellX\":" + cell.x + ",\"cellY\":" + cell.y
                + ",\"clientSlot\":" + slot + ",\"binding\":" + binding;
        }
    }

    IEnumerable NpcBarrier(string name, string value)
    {
        OwnFile(role + "-" + name, value);
        string other = (role == "host" ? "client-" : "host-") + name;
        while (!SweepSignal(other, value)) yield return null;
    }

    string BlankFootprintFailure(NpcFixture f, IntVector2 site, out IntVector2 failed)
    {
        Dungeon dungeon = GameManager.Instance.Dungeon;
        failed = site;
        string result = null;
        // Inspect all sixteen cells on each role, even when this proposal already failed.
        for (int x = -1; x <= 2; x++)
        for (int y = -1; y <= 2; y++)
        {
            IntVector2 at = site + new IntVector2(x, y);
            string reason = !dungeon.data.CheckInBoundsAndValid(at) ? "invalid_cell"
                : dungeon.data[at].type != CellType.FLOOR ? "not_floor"
                : dungeon.GetRoomFromPosition(at) != f.room ? "wrong_room"
                : dungeon.data[at].isOccupied ? "occupied" : null;
            if (result == null && reason != null) { result = reason; failed = at; }
        }
        return result;
    }

    IEnumerable BlankShrineSite(NpcFixture f, HashSet<IntVector2> usedSites)
    {
        bool host = role == "host";
        string peer = host ? "client" : "host";
        var candidates = new List<IntVector2>();
        if (host)
        {
            var seen = new HashSet<IntVector2>();
            for (int radius = 5; radius <= 14; radius += 3)
            foreach (Vector2 dir in PickupDirections)
            {
                IntVector2? lower = f.room.GetNearestAvailableCell(f.player.CenterPosition + dir * radius,
                    new IntVector2(4, 4), CellTypes.FLOOR);
                if (!lower.HasValue) continue;
                IntVector2 center = lower.Value + IntVector2.One;
                if ((center.ToVector2() - f.player.CenterPosition).sqrMagnitude >= 9f
                    && !usedSites.Contains(center) && seen.Add(center)) candidates.Add(center);
            }
        }

        for (int n = 0; ; n++)
        {
            string key = f.tag + "-site-" + n.ToString(Invariant);
            if (host) OwnFile(key, n < candidates.Count ? SSPosition(candidates[n].ToVector2()) : "none");
            string value;
            while ((value = PickupRead(key)) == null) yield return null;
            if (value == "none") throw new TimeoutException("No shared safe Blank shrine footprint: " + f.tag);
            IntVector2 site = SSParsePosition(value).ToIntVector2(), bad;
            string failure = BlankFootprintFailure(f, site, out bad);
            string verdict = failure == null ? "ok" : failure + "|" + SSPosition(bad.ToVector2());
            EmitEvent("shrine_fixture_preflight", f.fields + ",\"proposal\":" + n
                + ",\"cellX\":" + site.x + ",\"cellY\":" + site.y + ",\"ok\":" + SynBool(failure == null)
                + ",\"reason\":" + Quote(failure) + ",\"failedX\":" + bad.x + ",\"failedY\":" + bad.y + "}");
            OwnFile(role + "-" + key, verdict);
            string peerVerdict;
            while ((peerVerdict = PickupRead(peer + "-" + key)) == null) yield return null;
            if (failure != null || peerVerdict != "ok") continue;
            f.cell = site;
            yield break;
        }
    }

    IEnumerable NpcCases(EtgMultiplayerPlugin mod, PlayerController p)
    {
        bool pair = scenario == "shrine_pair_sweep", host = role == "host";
        double warm = SynNow + 2.5;
        sweepDeadline = SynNow + 20;
        while (SynNow < warm || !(bool)PickupProbe(pair ? "ShrinePairReady" : "ChestKeyReady")) yield return null;

        NpcFixture f = new NpcFixture { mod = mod, player = p, room = p.CurrentRoom };
        SSSafeRoom(p, f.room);
        foreach (object wait in NpcBarrier("npc-room", Floor() + "|" + SSRoomKey(f.room))) yield return wait;
        if (!host) OwnFile("npc-slot", ((byte)Member(mod, "mySlot")).ToString(Invariant));
        string line;
        while ((line = PickupRead("npc-slot")) == null) yield return null;
        f.slot = Int32.Parse(line, Invariant);
        if (f.slot < 1 || f.slot > 3) throw new TimeoutException("Missing client slot.");
        f.connection = host ? AccessTools.Method(typeof(EtgMultiplayerPlugin), "FindPeerBySlot")
            .Invoke(mod, new object[] { f.slot }) : mod;
        if (f.connection == null) throw new TimeoutException("Client is not connected.");
        f.binding = (uint)Member(f.connection, host ? "originBinding" : "localOriginBinding");
        Guid owner = (Guid)Member(f.connection, "participantId");
        if (owner == Guid.Empty || f.binding == 0 || owner != (Guid)AccessTools.Method(typeof(EtgMultiplayerPlugin),
            "ParticipantForSlot").Invoke(mod, new object[] { f.slot }))
            throw new TimeoutException("Unbound client participant.");
        foreach (object wait in NpcBarrier("npc-owner", owner.ToString("N") + "|" + f.slot + "|" + f.binding))
            yield return wait;

        // Shrine IDs are position-based and the ledger survives fixture destruction.
        var usedSites = new HashSet<IntVector2>();
        int previousId = 0;
        // ETG_LAB_CHEST_MIMIC_WOOD=1 replaces (never appends to) the ordinary C case.
        // The fixed chest analyzer must explicitly support this separate D fixture,
        // status 12 instead of Opened, and the paired conversion/retirement events.
        string wood = pair ? null : Env("CHEST_MIMIC_WOOD");
        if (!String.IsNullOrEmpty(wood) && wood != "0" && wood != "1")
            throw new TimeoutException("ETG_LAB_CHEST_MIMIC_WOOD expects 0 or 1.");
        bool extra = pair && Env("SHRINE_EXTRA") == "1";
        foreach (string tag in pair ? (extra ? new[] { "yv_case", "glass_case", "extra_ammo_client", "extra_ammo_host",
                "extra_dice_client", "extra_dice_host", "extra_blank_client", "extra_blank_host" }
                : new[] { "yv_case", "glass_case" })
            : new[] { wood == "1" ? "chest_mimic_wood_case" : "chest_key_case" })
        {
            sweepDeadline = SynNow + 30;
            SSSafeRoom(p, f.room);
            f.tag = tag;
            f.fields = "{\"caseId\":" + Quote(tag) + ",\"floor\":" + Floor();
            SSBegin(f.fields);
            if (tag.StartsWith("extra_blank_", StringComparison.Ordinal))
            {
                foreach (object wait in BlankShrineSite(f, usedSites)) yield return wait;
            }
            else
            {
                if (host)
                {
                    IntVector2? site = null;
                    foreach (Vector2 dir in PickupDirections)
                    {
                        IntVector2? at = f.room.GetNearestAvailableCell(p.CenterPosition + dir * 5f,
                            new IntVector2(4, 4), CellTypes.FLOOR);
                        if (!at.HasValue) continue;
                        IntVector2 candidate = at.Value + IntVector2.One;
                        if ((candidate.ToVector2() - p.CenterPosition).sqrMagnitude < 9f
                            || usedSites.Contains(candidate)) continue;
                        site = candidate;
                        break;
                    }
                    if (!site.HasValue) throw new TimeoutException("No separate safe fixture cell: " + tag);
                    OwnFile(tag + "-cell", SSPosition(site.Value.ToVector2()));
                }
                while ((line = PickupRead(tag + "-cell")) == null) yield return null;
                f.cell = SSParsePosition(line).ToIntVector2();
                for (int x = -1; x <= 2; x++)
                for (int y = -1; y <= 2; y++)
                {
                    IntVector2 q = f.cell + new IntVector2(x, y);
                    if (!SSFloor(f.room, q.ToVector2()) || GameManager.Instance.Dungeon.data[q].isOccupied)
                        throw new TimeoutException("Peer fixture footprint unavailable: " + tag);
                }
            }
            foreach (object wait in NpcBarrier(tag + "-site", f.Location())) yield return wait;
            foreach (object wait in pair ? (tag.StartsWith("extra_", StringComparison.Ordinal)
                ? ExtraShrine(f, previousId) : PairShrine(f, previousId)) : KeyChest(f)) yield return wait;
            usedSites.Add(f.cell);
            previousId = f.id;
            yield return null; // Unity deferred destruction before closing or starting the next case.
            SSEnd("ok");
        }
    }

    bool NpcNear(NpcFixture f, IPlayerInteractable target)
    {
        return f.player.CurrentRoom == f.room && f.room.IsRegistered(target)
            && target.GetDistanceToPoint(f.player.CenterPosition) < 1f;
    }

    IEnumerable NpcApproach(NpcFixture f, IPlayerInteractable target, Vector2 center)
    {
        while (!NpcNear(f, target))
        {
            SSSafeRoom(f.player, f.room);
            Move(f.player, center);
            yield return null;
        }
        Release();
        yield return null;
        SSSafeRoom(f.player, f.room);
        if (!NpcNear(f, target)) throw new TimeoutException("Lost interaction range: " + f.tag);
    }

    IEnumerable NpcClientRange(NpcFixture f, IPlayerInteractable target, SpeculativeRigidbody body)
    {
        if (role == "client")
        {
            foreach (object wait in NpcApproach(f, target, body.UnitCenter)) yield return wait;
            OwnFile(f.tag + "-near", "yes");
            while (!SweepSignal(f.tag + "-range", "yes")) yield return null;
        }
        else
        {
            while (!SweepSignal(f.tag + "-near", "yes")) yield return null;
            Vector2 site = ((Component)target).transform.position;
            if (target is Chest)
            {
                MethodInfo pose = AccessTools.Method(typeof(EtgMultiplayerPlugin), "TryCoopPosition");
                object[] args = { f.slot, Vector2.zero };
                while (!(bool)pose.Invoke(f.mod, args) || ((Vector2)args[1] - site).sqrMagnitude > 36f)
                    yield return null;
            }
            else
            {
                MethodInfo range = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ShrineRequesterInRange");
                while (!(bool)range.Invoke(f.mod, new object[] { f.slot, site })) yield return null;
            }
            OwnFile(f.tag + "-range", "yes");
        }
    }

    static int GlassItems(PlayerController p)
    { return p.passiveItems.Count(x => x != null && x.PickupObjectId == 565); }

    static GameObject[] GlassViews(NpcFixture f)
    {
        IDictionary map = ((IDictionary)Member(f.mod, "companionProxies"))[f.slot] as IDictionary;
        if (map == null) return new GameObject[0];
        return map.Values.Cast<object>().Where(x => (byte)Member(x, "kind") == 2
                && (bool)Member(x, "hasDefinition") && (int)Member(x, "itemId") == 565)
            .Select(x => Member(x, "go") as GameObject).Where(x => x != null).Distinct().ToArray();
    }

    static uint PairPending(NpcFixture f, AdvancedShrineController shrine)
    {
        foreach (object pending in ((IDictionary)Member(f.mod, "pendingShrineUses")).Values)
            if (ReferenceEquals(Member(pending, "shrine"), shrine) && (int)Member(pending, "shrineId") == f.id)
                return (uint)Member(pending, "txn");
        return 0;
    }

    bool PairSpent(NpcFixture f)
    {
        if (role == "host") return ((ShrineUseLedger)Member(f.mod, "shrineLedger")).IsSpent(f.id);
        object state = ((IDictionary)Member(Member(f.mod, "shrineTransactionsTail"), "appliedSpentShrineStates"))[f.id];
        return state != null && (bool)Member(state, "stateDone");
    }

    uint PairAttempt(NpcFixture f, AdvancedShrineController shrine, string action)
    {
        SSSafeRoom(f.player, f.room);
        bool near = NpcNear(f, shrine);
        if (!near) throw new TimeoutException("Shrine out of reach: " + action);
        MethodInfo effect = AccessTools.Method(typeof(AdvancedShrineController), "DoShrineEffect",
            new[] { typeof(PlayerController) });
        if (effect == null) throw new TimeoutException("Missing native shrine effect.");
        // This boundary arms the probe's step before the synchronous host application.
        EmitEvent("shrine_attempt", f.fields + ",\"step\":" + Quote(action) + ",\"near\":" + SynBool(near)
            + ",\"native\":true,\"pendingTxn\":" + PairPending(f, shrine)
            + ",\"wallet\":" + f.player.carriedConsumables.Currency + "}");
        effect.Invoke(shrine, new object[] { f.player });
        return PairPending(f, shrine);
    }

    IEnumerable PairStage(NpcFixture f, AdvancedShrineController shrine, string phase)
    {
        bool host = role == "host";
        string data = f.fields + ",\"phase\":" + Quote(phase) + ",\"wallet\":" + f.player.carriedConsumables.Currency
            + ",\"modifiers\":" + f.player.ownerlessStatModifiers.Count + ",\"spent\":" + SynBool(PairSpent(f));
        if (host) data += ",\"ledger\":" + ((ShrineUseLedger)Member(f.mod, "shrineLedger")).Grants;
        if (f.tag == "yv_case")
        {
            data += ",\"price\":" + shrine.Costs[0].cost;
            if (!host && phase == "poor") data += ",\"requests\":" + (int)PickupProbe("ShrinePairRequests");
        }
        else data += ",\"used\":" + SynBool((int)Member(shrine, "m_useCount") > 0)
            + ",\"broken\":" + SynBool(!shrine.ShatterSpriteDisable.renderer.enabled)
            + ",\"item565\":" + GlassItems(f.player);
        EmitEvent("shrine_stage", data + "}");
        foreach (object wait in NpcBarrier(f.tag + "-" + phase, f.fields)) yield return wait;
    }

    // Each non-reusable shrine gets two independent native instances, not a reset
    // of the same spent state. Blank is activated through OnBlank, not its spent text.
    IEnumerable ObserveBlankOutcome(NpcFixture f, bool guest)
    {
        var accepted = (IDictionary)Member(f.mod, "acceptedShrineStates");
        var replayed = (IDictionary)Member(f.mod, "replayedShrineOutcomes");
        int slot = guest ? f.slot : 0;
        double until = Math.Min(sweepDeadline - 0.25, SynNow + 5.0);
        do
        {
            foreach (DictionaryEntry row in accepted)
            {
                ShrineTransactionKey key = (ShrineTransactionKey)row.Key;
                if (key.shrineId != f.id || key.slot != slot || key.txn == 0 || key.binding == 0
                    || (guest && key.binding != f.binding)
                    || (ShrineVerdict)Member(row.Value, "verdict") != ShrineVerdict.Granted) continue;
                byte flags = (byte)Member(row.Value, "flags");
                byte outcome = ShrineRules.StateOutcomeOf(flags);
                object replay = replayed[key];
                bool done = replay != null && (bool)Member(replay, "done");
                if (outcome != 0 && !done && SynNow < until) break;
                string data = f.fields + ",\"slot\":" + key.slot + ",\"binding\":" + key.binding
                    + ",\"txn\":" + key.txn + ",\"flags\":" + flags + ",\"outcome\":" + outcome
                    + ",\"replayDone\":" + SynBool(done);
                object result = done ? Member(replay, "chestResult") : null;
                if (result != null)
                {
                    data += ",\"receipt\":" + Quote(
                        Convert.ToByte(Member(result, "prefab"), Invariant) + "|"
                        + Convert.ToByte(Member(result, "identifier"), Invariant) + "|"
                        + Convert.ToUInt16(Member(result, "flags"), Invariant) + "|"
                        + PickupNum((float)Member(result, "x")) + "|"
                        + PickupNum((float)Member(result, "y")) + "|"
                        + PickupNum((float)Member(result, "z")));
                }
                EmitEvent("shrine_blank_outcome", data + "}");
                yield break;
            }
            if (SynNow >= until) yield break;
            yield return null;
        } while (true);
    }

    IEnumerable ExtraShrine(NpcFixture f, int previousId)
    {
        string[] bits = f.tag.Split('_');
        string kind = bits[1], actor = bits[2];
        bool host = role == "host", mine = actor == role, blank = kind == "blank", ammo = kind == "ammo";
        string name = blank ? "Shrine_Blank" : ammo ? "Shrine_Ammo" : "Shrine_Dice";
        string guid = blank ? "b8f0d77edfbd41fbb016b75bc25d395b" : ammo ? "f9f6676ff0f24af4ae0a00dfa219622e"
            : "d2899d5ef27347ce9165a1156fca3f79";
        PlayerController p = f.player;
        RequirePath(SaveManager.SavePath, Path.Combine(output, "save"));
        RequirePath(SaveManager.OldSavePath, Path.Combine(output, "save-legacy"));
        GameObject prefab = SSRetrieve(guid, name, "Assets/Data/Prefabs/Interactable Objects/Shrines/" + name + ".prefab");
        if (prefab == null) throw new TimeoutException("Missing native " + name);
        GameObject root = UnityEngine.Object.Instantiate(prefab, new Vector3(f.cell.x, f.cell.y, f.cell.y), Quaternion.identity) as GameObject;
        AdvancedShrineController shrine = null;
        var mods = p.ownerlessStatModifiers.ToArray();
        int wallet = p.carriedConsumables.Currency, blanks = p.Blanks;
        float curse = p.stats.GetStatValue(PlayerStats.StatType.Curse);
        float hp = p.healthHaver.GetCurrentHealth(), armor = p.healthHaver.Armor;
        Gun originalGun = p.CurrentGun, addedGun = null;
        Gun[] originalGuns = p.inventory.AllGuns.ToArray();
        Gun[] guns = originalGuns.Where(g => g != null && !g.InfiniteAmmo).ToArray();
        int[] beforeAmmo = guns.Select(g => g.CurrentAmmo).ToArray(), clips = guns.Select(g => g.ClipShotsRemaining).ToArray();
        float diceUses = GameStatsManager.Instance.GetSessionStatValue(TrackedStats.DICE_SHRINES_USED);
        try
        {
            // shared_auto_001 puts the advanced controller on a child of the encounter root.
            var controllers = root.GetComponentsInChildren<AdvancedShrineController>(true);
            if (controllers.Length != 1 || root.GetComponentInChildren<ShrineController>(true) != null)
                throw new TimeoutException("Expected one native advanced shrine controller: " + name);
            shrine = controllers[0];
            if (shrine.specRigidbody == null || !shrine.isActiveAndEnabled || shrine.CanBeReused != blank
                || shrine.IsBlankShrine != blank || shrine.IsRNGShrine != (!blank && !ammo)
                || shrine.Costs == null || shrine.Benefits == null
                || (blank && (shrine.Costs.Count != 1 || shrine.Costs[0].costType != ShrineCost.CostType.BLANK))
                || (!blank && !ammo && (shrine.Costs.Count == 0 || shrine.Benefits.Count == 0)))
                throw new TimeoutException("Unexpected native shrine shape: " + name);
            // Ammo has no shell cost. Both the refill and the curse are native benefits.
            if (ammo && (shrine.Costs.Count != 0 || shrine.Benefits.Count != 2
                || !shrine.Benefits.Any(b => b.benefitType == ShrineBenefit.BenefitType.AMMO_PERCENTAGE
                    && b.appliesToAllGuns && ClosePickup(b.amount, 1f))
                || !shrine.Benefits.Any(b => b.benefitType == ShrineBenefit.BenefitType.STATS
                    && b.statMods != null && b.statMods.Length == 1 && b.statMods[0].statToBoost == PlayerStats.StatType.Curse
                    && b.statMods[0].modifyType == StatModifier.ModifyMethod.ADDITIVE && ClosePickup(b.statMods[0].amount, 3.5f))))
                throw new TimeoutException("Expected native Ammo refill and +3.5 curse without a shell cost.");
            AccessTools.Field(typeof(AdvancedShrineController), "m_parentRoom").SetValue(shrine, f.room);
            f.room.RegisterInteractable(shrine);
            yield return null;
            f.id = (int)AccessTools.Method(typeof(EtgMultiplayerPlugin), "ShrineIdOf").Invoke(null, new object[] { shrine });
            if (f.id <= 0 || f.id == previousId || !(bool)AccessTools.Method(typeof(EtgMultiplayerPlugin), "UseShrineAuthority")
                .Invoke(f.mod, new object[] { shrine })) throw new TimeoutException("Extra shrine authority/identity unavailable.");
            f.fields += ",\"shrineId\":" + f.id + ",\"shrine\":" + Quote(name) + ",\"actorRole\":" + Quote(actor);
            object dispatch = Member(f.mod, "shrineDispatch");
            while (Time.unscaledTime < (float)Member(dispatch, "shrineScanAgainAt")) yield return null;
            EmitEvent("shrine_fixture", f.fields + f.Location() + ",\"authority\":true,\"reusable\":" + SynBool(shrine.CanBeReused)
                + ",\"costCount\":" + shrine.Costs.Count + ",\"benefitCount\":" + shrine.Benefits.Count + "}");
            if (ammo && mine)
            {
                if (guns.Length == 0)
                {
                    Gun template = PickupObjectDatabase.GetById(51) as Gun;
                    if (template == null || template.InfiniteAmmo || p.HasPickupID(51))
                        throw new TimeoutException("No finite Ammo fixture gun.");
                    LootEngine.GivePrefabToPlayer(template.gameObject, p);
                    addedGun = p.inventory.AllGuns.SingleOrDefault(g => g != null && !originalGuns.Contains(g) && g.PickupObjectId == 51);
                    if (addedGun == null || originalGuns.Any(g => !p.inventory.AllGuns.Contains(g)))
                        throw new TimeoutException("Native Ammo fixture gun acquisition changed the original inventory.");
                    guns = new[] { addedGun };
                }
                foreach (Gun g in guns) g.CurrentAmmo = Math.Max(0, g.AdjustedMaxAmmo / 3);
            }
            int preparedAmmo = guns.Sum(g => g.CurrentAmmo);
            ShrineUseLedger ledger = (ShrineUseLedger)Member(f.mod, "shrineLedger");
            long grants = ledger.Grants, effects = (long)Member(dispatch, "EffectsRun");
            int nativeUses = (int)Member(shrine, "m_useCount");
            foreach (object tick in NpcBarrier(f.tag + "-extra-armed", f.fields)) yield return tick;
            if (actor == "client")
                foreach (object tick in NpcClientRange(f, shrine, shrine.specRigidbody)) yield return tick;
            if (mine)
            {
                if (host)
                    foreach (object tick in NpcApproach(f, shrine, shrine.specRigidbody.UnitCenter)) yield return tick;
                uint txn;
                if (blank)
                {
                    EmitEvent("shrine_attempt", f.fields + ",\"step\":\"extra_use\",\"native\":true,\"nativeMethod\":\"OnBlank\",\"pendingTxn\":"
                        + PairPending(f, shrine) + "}");
                    shrine.OnBlank();
                    txn = PairPending(f, shrine);
                }
                else txn = PairAttempt(f, shrine, "extra_use");
                if (!host && txn == 0) throw new TimeoutException("Guest native shrine did not enqueue a transaction.");
                OwnFile(f.tag + "-extra-use", "yes");
            }
            while (!SweepSignal(f.tag + "-extra-use", "yes") || PairPending(f, shrine) != 0
                || (host && ledger.Grants != grants + 1) || (!blank && !PairSpent(f))) yield return null;
            float curseDelta = p.stats.GetStatValue(PlayerStats.StatType.Curse) - curse;
            int ammoDelta = guns.Sum(g => g.CurrentAmmo) - preparedAmmo;
            if (ammo && (p.carriedConsumables.Currency != wallet || !ClosePickup(curseDelta, mine ? 3.5f : 0f)
                || (mine ? ammoDelta <= 0 : ammoDelta != 0)))
                throw new InvalidOperationException("Ammo shrine changed the wrong player or did not grant ammunition.");
            float diceDelta = GameStatsManager.Instance.GetSessionStatValue(TrackedStats.DICE_SHRINES_USED) - diceUses;
            if (!ammo && !blank && !Mathf.Approximately(diceDelta, mine ? 1f : 0f))
                throw new TimeoutException("Dice spent was not accompanied by the expected native player activation.");
            // A Blank miss is legal, but an observed roll is not proof of a replicated chest.
            // Keep this case incomplete until the separate item/identity observation exists.
            EmitEvent("shrine_stage", f.fields + ",\"phase\":\"extra_terminal\",\"nativeUses\":"
                + ((int)Member(shrine, "m_useCount") - nativeUses) + ",\"effects\":"
                + ((long)Member(dispatch, "EffectsRun") - effects)
                + ",\"spent\":" + SynBool(PairSpent(f)) + ",\"wallet\":" + p.carriedConsumables.Currency
                + ",\"ammoDelta\":" + ammoDelta + ",\"curseDelta\":" + PickupNum(curseDelta)
                + ",\"diceUsesDelta\":" + PickupNum(diceDelta) + "}");
            if (blank)
                foreach (object tick in ObserveBlankOutcome(f, actor == "client")) yield return tick;
            foreach (object tick in NpcBarrier(f.tag + "-extra-terminal", f.fields)) yield return tick;
            if (blank) { SSEnd("incomplete"); }
        }
        finally
        {
            Release();
            p.carriedConsumables.Currency = wallet;
            if (!blank && !ammo) p.Blanks = blanks; // Dice can spend all blanks before the next fixture.
            for (int i = 0; i < beforeAmmo.Length; i++) if (guns[i] != null)
            { guns[i].CurrentAmmo = beforeAmmo[i]; guns[i].ClipShotsRemaining = clips[i]; }
            if (addedGun != null && p.inventory.AllGuns.Contains(addedGun) && addedGun.CurrentOwner == p)
                p.inventory.DestroyGun(addedGun);
            if (originalGun != null && p.CurrentGun != originalGun && p.inventory.AllGuns.Contains(originalGun))
                p.inventory.ChangeGun(p.inventory.AllGuns.IndexOf(originalGun) - p.inventory.AllGuns.IndexOf(p.CurrentGun));
            if (p.healthHaver != null && !p.healthHaver.IsDead)
            {
                p.healthHaver.Armor = armor;
                p.ownerlessStatModifiers.RemoveAll(m => !mods.Contains(m));
                p.stats.RecalculateStats(p, false, false);
                p.healthHaver.ForceSetCurrentHealth(hp);
            }
            if (shrine != null && f.room.IsRegistered(shrine))
            { shrine.GetRidOfMinimapIcon(); f.room.DeregisterInteractable(shrine); }
            UnityEngine.Object.Destroy(root);
        }
    }

    IEnumerable PairShrine(NpcFixture f, int previousId)
    {
        bool yv = f.tag == "yv_case", host = role == "host";
        string name = yv ? "Shrine_YV" : "Shrine_Glass";
        GameObject prefab = SSRetrieve(yv ? "9cb67cc26e234fadb825c005c255f56d" : "b69a0989b9ff49d8af6afc003dd095f0",
            name, "Assets/Data/Prefabs/Interactable Objects/Shrines/" + name + ".prefab");
        PlayerController p = f.player;
        int wallet = p.carriedConsumables.Currency;
        int modifiers = p.ownerlessStatModifiers.Count;
        if (prefab == null || (!yv && (GlassItems(p) != 0 || (host && GlassViews(f).Length != 0))))
            throw new TimeoutException("Missing prefab or pre-existing Glass items.");
        AdvancedShrineController shrine = null;
        GameObject root = UnityEngine.Object.Instantiate(prefab, new Vector3(f.cell.x, f.cell.y, f.cell.y),
            Quaternion.identity) as GameObject;
        try
        {
            shrine = root.GetComponentsInChildren<AdvancedShrineController>().SingleOrDefault();
            if (shrine == null || shrine.specRigidbody == null || !shrine.isActiveAndEnabled)
                throw new TimeoutException("No active shrine controller with collider.");
            AccessTools.Field(typeof(AdvancedShrineController), "m_parentRoom").SetValue(shrine, f.room);
            f.room.RegisterInteractable(shrine);
            yield return null;
            f.id = (int)AccessTools.Method(typeof(EtgMultiplayerPlugin), "ShrineIdOf")
                .Invoke(null, new object[] { shrine });
            if (f.id <= 0 || f.id == previousId) throw new TimeoutException("Missing or repeated shrine identity.");
            f.fields += ",\"shrineId\":" + f.id;
            bool authority = (bool)AccessTools.Method(typeof(EtgMultiplayerPlugin), "ShrineAuthorityOn")
                .Invoke(f.mod, null);
            string data = f.fields + f.Location() + ",\"authority\":" + SynBool(authority)
                + ",\"reusable\":" + SynBool(shrine.CanBeReused);
            if (!authority || shrine.CanBeReused != yv || shrine.Benefits == null || shrine.IsRNGShrine)
                throw new TimeoutException("Unexpected shrine authority or fixture: " + name);
            if (yv)
            {
                if (!shrine.IncrementMoneyCostEachUse || shrine.Costs.Count != 1
                    || shrine.Costs[0].costType != ShrineCost.CostType.MONEY || shrine.Costs[0].cost != 10
                    || shrine.IncrementMoneyCostAmount != 10 || shrine.Benefits.Count != 1
                    || shrine.Benefits[0].benefitType != ShrineBenefit.BenefitType.STATS
                    || shrine.Benefits[0].statMods.Length != 1)
                    throw new TimeoutException("Expected a native YV 10/+10 stat shrine.");
                data += ",\"costType\":" + Quote(shrine.Costs[0].costType.ToString())
                    + ",\"firstPrice\":" + shrine.Costs[0].cost + ",\"priceStep\":" + shrine.IncrementMoneyCostAmount
                    + ",\"benefit\":" + Quote(shrine.Benefits[0].benefitType.ToString());
                p.carriedConsumables.Currency = host ? 20 : 9;
            }
            else
            {
                // Glass uses a particle system and hides the intact sprite, not a tk2d animation clip.
                bool canBreak = shrine.ShattersOnUse && shrine.ShatterSpriteDisable != null
                    && shrine.ShatterSpriteDisable.renderer != null && shrine.ShatterSystem != null
                    && shrine.ShatterSystem.GetComponent("ParticleSystem") != null;
                int rewards = shrine.Benefits.Count(b => b.benefitType == ShrineBenefit.BenefitType.SPECIFIC_ITEM
                    && b.targetItemID == 565);
                if (!shrine.IsGlassShrine || !canBreak || rewards != 3 || rewards != shrine.Benefits.Count)
                    throw new TimeoutException("Expected breakable Glass shrine with three #565 grants.");
                data += ",\"glass\":" + SynBool(shrine.IsGlassShrine) + ",\"hasBreakAnimator\":" + SynBool(canBreak)
                    + ",\"rewardItemId\":" + shrine.Benefits[0].targetItemID + ",\"rewardCount\":" + rewards;
            }
            // A miss arms a scan cooldown. Do not start a second fixture while the old index is still hot.
            object dispatch = Member(f.mod, "shrineDispatch");
            while (Time.unscaledTime < (float)Member(dispatch, "shrineScanAgainAt")) yield return null;
            EmitEvent("shrine_fixture", data + "}");
            foreach (object wait in PairStage(f, shrine, "initial")) yield return wait;
            foreach (object wait in NpcClientRange(f, shrine, shrine.specRigidbody)) yield return wait;
            ShrineUseLedger ledger = (ShrineUseLedger)Member(f.mod, "shrineLedger");
            long grants = ledger.Grants;
            if (yv)
            {
                if (!host)
                {
                    if (p.carriedConsumables.Currency != 9) throw new TimeoutException("Missing 9-shell fixture.");
                    PairAttempt(f, shrine, "poor");
                    OwnFile("yv-poor-tried", "yes");
                }
                while (!SweepSignal("yv-poor-tried", "yes")) yield return null;
                double settled = SynNow + 0.5;
                while (SynNow < settled) yield return null;
                bool clean = p.carriedConsumables.Currency == (host ? 20 : 9) && shrine.Costs[0].cost == 10
                    && p.ownerlessStatModifiers.Count == modifiers && !PairSpent(f) && PairPending(f, shrine) == 0
                    && (host ? ledger.Grants == grants : (int)PickupProbe("ShrinePairRequests") == 0);
                foreach (object wait in PairStage(f, shrine, "poor")) yield return wait;
                SSProduct(clean, "Unaffordable YV interaction had side effects.");
                if (!host)
                {
                    p.carriedConsumables.Currency = 10;
                    uint txn = PairAttempt(f, shrine, "client_pay");
                    if (txn == 0 || PairAttempt(f, shrine, "client_repeat") != txn)
                        throw new TimeoutException("YV repeat did not retain the pending transaction.");
                }
                while (shrine.Costs[0].cost != 20 || PairPending(f, shrine) != 0 || (host && ledger.Grants == grants))
                    yield return null;
                foreach (object wait in PairStage(f, shrine, "client_paid")) yield return wait;
                if (host)
                {
                    foreach (object wait in NpcApproach(f, shrine, shrine.specRigidbody.UnitCenter)) yield return wait;
                    if (shrine.Costs[0].cost != 20 || p.carriedConsumables.Currency != 20)
                        throw new TimeoutException("YV host quote or wallet changed.");
                    PairAttempt(f, shrine, "host_pay");
                }
                while (shrine.Costs[0].cost != 30 || (host && ledger.Grants < grants + 2)) yield return null;
                foreach (object wait in PairStage(f, shrine, "host_paid")) yield return wait;
            }
            else
            {
                if (!host && PairAttempt(f, shrine, "client_use") == 0)
                    throw new TimeoutException("Glass use did not start a transaction.");
                while (!PairSpent(f) || (int)Member(shrine, "m_useCount") == 0 || shrine.ShatterSpriteDisable.renderer.enabled
                    || PairPending(f, shrine) != 0 || (!host && GlassItems(p) != 3)) yield return null;
                GameObject[] views = null;
                if (host) while ((views = GlassViews(f)).Length != 3) yield return null;
                foreach (object wait in PairStage(f, shrine, "client_used")) yield return wait;
                if (host)
                {
                    foreach (object wait in NpcApproach(f, shrine, shrine.specRigidbody.UnitCenter)) yield return wait;
                    PairAttempt(f, shrine, "host_retry");
                    OwnFile("glass-retried", "yes");
                }
                while (!SweepSignal("glass-retried", "yes")) yield return null;
                yield return null;
                foreach (object wait in PairStage(f, shrine, "host_retry")) yield return wait;
                if (!host)
                {
                    int before = GlassItems(p);
                    if (before != 3) throw new TimeoutException("Glass inventory changed before cleanup.");
                    for (int i = 0; i < before; i++) p.RemovePassiveItem(565);
                    EmitEvent("shrine_remove", f.fields + ",\"itemId\":565,\"count\":" + (before - GlassItems(p)) + "}");
                    OwnFile("glass-removed", "yes");
                }
                while (!SweepSignal("glass-removed", "yes")) yield return null;
                if (host)
                {
                    while (views.Any(go => go != null) || GlassViews(f).Length != 0) yield return null;
                    OwnFile("glass-destroyed", "yes");
                }
                while (!SweepSignal("glass-destroyed", "yes")) yield return null;
                foreach (object wait in PairStage(f, shrine, "cleanup")) yield return wait;
            }
        }
        finally
        {
            Release();
            if (yv)
            {
                p.carriedConsumables.Currency = wallet;
                // STATS adds the clone's modifier references directly to the ownerless list.
                if (shrine != null && shrine.Benefits != null && shrine.Benefits.Count == 1
                    && shrine.Benefits[0].statMods != null)
                {
                    foreach (StatModifier m in shrine.Benefits[0].statMods)
                        while (p.ownerlessStatModifiers.Remove(m)) { }
                    p.stats.RecalculateStats(p, false, false);
                }
            }
            else for (int i = GlassItems(p); i > 0; i--) p.RemovePassiveItem(565);
            if (shrine != null && f.room.IsRegistered(shrine)) f.room.DeregisterInteractable(shrine);
            if (root != null) UnityEngine.Object.Destroy(root);
        }
    }

    static uint ChestOperation(IDictionary escrows, int id)
    {
        uint txn = 0;
        foreach (DictionaryEntry e in escrows)
        {
            if ((int)Member(e.Value, "id") != id) continue;
            if (txn != 0) throw new TimeoutException("Multiple pending operations for one chest.");
            txn = (uint)e.Key;
        }
        return txn;
    }

    static string ChestStateFields(NpcFixture f, Chest box)
    {
        return ",\"runId\":" + Quote(((Guid)Member(f.mod, "sharedKeyRun")).ToString("D"))
            + ",\"keyVersion\":" + (long)Member(f.mod, "sharedKeyVersion")
            + ",\"balance\":" + (int)Member(f.mod, "sharedKeyBalance")
            + ",\"isOpen\":" + SynBool(box.IsOpen) + ",\"pickedUp\":" + SynBool(box.pickedUp)
            + ",\"registered\":" + SynBool(f.room.IsRegistered(box));
    }

    const string WoodMimicGuid = "2ebf8ef6728648089babb507dec4edb7";
    sealed class WoodConversion
    {
        internal Chest source;
        internal AIActor nativeActor;
        internal int sourceId, nativeSpawns, floor;
        internal uint epoch;
        internal HashSet<int> existing;
    }
    static WoodConversion woodWatch;

    // Observe the actual return from the product's DoMimicTransformation spawn
    // adapter, not a nearby enemy selected by name or an extra Driver spawn.
    static void WoodSpawnObserved(Chest __6, AIActor __result, bool __runOriginal)
    {
        if (!__runOriginal || woodWatch == null || !ReferenceEquals(woodWatch.source, __6)) return;
        woodWatch.nativeSpawns++;
        woodWatch.nativeActor = __result;
    }

    IEnumerable WoodChestTerminal(NpcFixture f, uint txn, Guid run, long version, List<CellData> occupied)
    {
        bool host = role == "host";
        object environment = StateOwner(f.mod, "environmentState");
        var env = (IDictionary)Member(environment, "environmentStates");
        var enemies = (IDictionary)Member(f.mod, "enemyStates");
        var escrows = (IDictionary)Member(environment, "chestKeyEscrows");
        var completed = (HashSet<int>)Member(environment, "completedMimicChestSources");
        var proof = woodWatch;
        AIActor actor = null;
        int wire = -1;
        uint epoch = proof.epoch;
        uint revision = 0;
        double until = 0;
        for (;;)
        {
            foreach (DictionaryEntry row in enemies)
            {
                int id = (int)row.Key;
                if (proof.existing.Contains(id) || (string)Member(row.Value, "guid") != WoodMimicGuid) continue;
                AIActor candidate = Member(row.Value, "actor") as AIActor;
                if (!EnemyRoomObject(GameManager.Instance.Dungeon, f.room, candidate)) continue;
                SSProduct(wire < 0 || (wire == id && ReferenceEquals(actor, candidate)), "Multiple Wood Mimic bindings.");
                actor = candidate;
                wire = id;
            }
            SSProduct(proof.nativeSpawns <= (host ? 1 : 0), "Repeated or client-local Mimic birth.");
            if (env.Contains(f.id) && (byte)Member(env[f.id], "lastStatus") == 3)
                SSProduct(false, "Mimic was published as an ordinary opened chest.");
            if (wire >= 0 && proof.source == null && env.Contains(f.id)
                && (byte)Member(env[f.id], "lastStatus") == 12 && (bool)Member(env[f.id], "destroyed")
                && (host || completed.Contains(f.id)) && escrows.Count == 0
                && (long)Member(f.mod, "sharedKeyVersion") > version && f.player.carriedConsumables.KeyBullets == 0)
            {
                if (until == 0)
                {
                    revision = (uint)Member(env[f.id], "revision");
                    until = SynNow + 0.75; // observe retries before retiring the fixture
                }
                if (SynNow >= until) break;
            }
            yield return null;
        }
        if (actor == null || !enemies.Contains(wire) || (host && proof.nativeSpawns == 0))
            throw new TimeoutException("No live source-linked Wood Mimic.");
        object state = enemies[wire];
        Component replica = Member(state, "replica") as Component;
        bool linked = host ? replica == null && ReferenceEquals(proof.nativeActor, actor)
            : replica != null && (replica.transform == actor.transform || actor.transform.IsChildOf(replica.transform));
        int roomActors = UnityEngine.Object.FindObjectsOfType<AIActor>().Count(a => a != null
            && a.EnemyGuid == WoodMimicGuid && EnemyRoomObject(GameManager.Instance.Dungeon, f.room, a));
        bool registered = f.room.IsRegistered(proof.source)
            || StaticReferenceManager.AllChests.Any(x => ReferenceEquals(x, proof.source));
        bool released = occupied.Count > 0 && occupied.All(cell => !cell.isOccupied);
        int rolls = (int)PickupProbe("ChestKeyLootRolls");
        long finalVersion = (long)Member(f.mod, "sharedKeyVersion");
        int balance = (int)Member(f.mod, "sharedKeyBalance");
        string fields = f.fields + ",\"txn\":" + txn + ",\"runId\":" + Quote(run.ToString("D"))
            + ",\"epoch\":" + epoch + ",\"revision\":" + revision + ",\"wireId\":" + wire
            + ",\"guid\":" + Quote(actor.EnemyGuid) + ",\"objectId\":" + actor.GetInstanceID();
        EmitEvent("chest_mimic_terminal", fields + ",\"sourceObjectId\":" + proof.sourceId
            + ",\"status\":" + (byte)Member(env[f.id], "lastStatus") + ",\"sourceDestroyed\":" + SynBool(proof.source == null)
            + ",\"registered\":" + SynBool(registered) + ",\"cellsReleased\":" + SynBool(released)
            + ",\"nativeSpawns\":" + proof.nativeSpawns
            + ",\"linked\":" + SynBool(linked) + ",\"roomActors\":" + roomActors + ",\"lootRolls\":" + rolls
            + ",\"pendingEscrow\":" + escrows.Count + ",\"keyVersion\":" + finalVersion + ",\"balance\":" + balance + "}");
        SSProduct(linked && actor.EnemyGuid == WoodMimicGuid && actor.GetComponent<NativeEnemyQuarantine>() == null
            && ReferenceEquals(Member(state, "actor"), actor) && (ushort)Member(state, "wireId") == wire
            && (string)Member(state, "guid") == WoodMimicGuid && (int)Member(state, "floor") == proof.floor
            && proof.floor == Floor() && epoch != 0 && epoch == (uint)Member(f.mod, "sessionEpoch")
            && f.player.CurrentRoom == f.room && EnemyRoomObject(GameManager.Instance.Dungeon, f.room, actor)
            && roomActors == 1 && !registered && released && revision > 0 && revision == (uint)Member(env[f.id], "revision")
            && run == (Guid)Member(f.mod, "sharedKeyRun") && finalVersion == version + 1 && balance == 0
            && rolls == (host ? 1 : 0), "Mimic source, authority, binding or settlement mismatch.");
        string paired = f.id + "|" + txn + "|" + epoch + "|" + revision + "|" + wire;
        foreach (object wait in NpcBarrier("mimic-terminal", paired)) yield return wait;
        GameObject root = host ? actor.gameObject : replica.gameObject;
        if (root == null) throw new TimeoutException("Wood Mimic root vanished before retirement.");
        if (host && actor != null) actor.EraseFromExistence(true);
        while (root != null || actor != null || enemies.Contains(wire) || !EnemyRoomUnregistered(f.room, actor))
        {
            if (Floor() != proof.floor || (uint)Member(f.mod, "sessionEpoch") != epoch
                || f.player.CurrentRoom != f.room) throw new TimeoutException("Wood Mimic retirement crossed the original room/session.");
            yield return null;
        }
        SSProduct(proof.nativeSpawns == (host ? 1 : 0) && (long)Member(f.mod, "sharedKeyVersion") == finalVersion
            && (uint)Member(env[f.id], "revision") == revision && (int)PickupProbe("ChestKeyLootRolls") == rolls,
            "Late repeated Mimic birth or settlement.");
        EmitEvent("chest_mimic_retired", fields + ",\"objectDestroyed\":" + SynBool(root == null && actor == null)
            + ",\"unregistered\":" + SynBool(EnemyRoomUnregistered(f.room, actor))
            + ",\"wireRetired\":" + SynBool(!enemies.Contains(wire)) + "}");
        foreach (object wait in NpcBarrier("mimic-retired", paired)) yield return wait;
    }

    static Chest SpawnLockedWoodChest(NpcFixture f, RewardManager rewards)
    {
        // Chest.Spawn is the drop/appear path and does not install the D lock.
        // The ordinary native generation path installs both IsLocked and its
        // real lock renderer for a non-Mimic D box. Preserve that lock when the
        // independent native disposition check runs afterward.
        int dFloor = StaticReferenceManager.DChestsSpawnedOnFloor;
        int dRun = StaticReferenceManager.DChestsSpawnedInTotal;
        int items = StaticReferenceManager.ItemChestsSpawnedOnFloor;
        int weapons = StaticReferenceManager.WeaponChestsSpawnedOnFloor;
        try
        {
            return rewards.GenerationSpawnRewardChestAt(f.cell - f.room.area.basePosition, f.room,
                PickupObject.ItemQuality.D, 0f);
        }
        finally
        {
            // Synchronous fixture placement only; do not bias later normal rewards.
            StaticReferenceManager.DChestsSpawnedOnFloor = dFloor;
            StaticReferenceManager.DChestsSpawnedInTotal = dRun;
            StaticReferenceManager.ItemChestsSpawnedOnFloor = items;
            StaticReferenceManager.WeaponChestsSpawnedOnFloor = weapons;
        }
    }

    static string CheckWoodMimicDisposition(Chest box)
    {
        if (box.IsMimic || !box.IsLocked || !WoodLockVisible(box) || box.MimicGuid != WoodMimicGuid)
            throw new TimeoutException("Native generation did not produce a locked D Wood chest before its Mimic check.");
        if (PassiveItem.IsFlagSetAtAll(typeof(MimicToothNecklaceItem))
            || PassiveItem.IsFlagSetAtAll(typeof(MimicRingItem)))
            throw new TimeoutException("Wood Mimic fixture requires no active necklace or ring.");
        var gm = GameManager.Instance;
        var definition = gm.GetLastLoadedLevelDefinition();
        var settings = gm.Dungeon.sharedSettingsPrefab;
        if (definition == null || definition.dungeonSceneName != "tt_castle" || settings == null
            || settings.MimicPrerequisites == null)
            throw new TimeoutException("Wood Mimic fixture needs the native Castle chest settings.");
        bool allowNormalRoll = DungeonPrerequisite.CheckConditionsFulfilled(settings.MimicPrerequisites);
        DungeonFlowLevelEntry savedFlow = definition.lastSelectedFlowEntry;
        float savedChance = box.overrideMimicChance;
        try
        {
            box.overrideMimicChance = 1f;
            // The isolated starter profile can fail the ordinary prerequisite
            // even at 100%. Select the engine's own ALL_MIMICS challenge rule
            // for this one synchronous evaluation, not a forced return or
            // a write to m_isMimic. No global prerequisite/save is edited.
            if (!allowNormalRoll)
                definition.lastSelectedFlowEntry = new DungeonFlowLevelEntry { levelMode = FlowLevelEntryMode.ALL_MIMICS };
            box.MaybeBecomeMimic();
        }
        finally
        {
            definition.lastSelectedFlowEntry = savedFlow;
            box.overrideMimicChance = savedChance;
        }
        return allowNormalRoll ? "native_chance" : "native_all_mimics";
    }

    static bool WoodLockVisible(Chest box)
    {
        return box != null && box.LockAnimator != null && box.LockAnimator.isActiveAndEnabled
            && box.LockAnimator.renderer != null && box.LockAnimator.renderer.enabled
            && box.LockAnimator.renderer.gameObject.activeInHierarchy;
    }

    IEnumerable KeyChest(NpcFixture f)
    {
        bool host = role == "host";
        PlayerController p = f.player;
        EtgMultiplayerPlugin mod = f.mod;
        object environment = StateOwner(mod, "environmentState");
        IDictionary escrows = (IDictionary)Member(environment, "chestKeyEscrows");
        IDictionary states = (IDictionary)Member(environment, "environmentStates");
        SharedKeyLedger keys = (SharedKeyLedger)Member(mod, "sharedKeyLedger");
        // The normal run starts with one team key. Never write a mirror, grant keys or reset the ledger.
        while (!(bool)Member(mod, "SharedKeysActive") || (Guid)Member(mod, "sharedKeyRun") == Guid.Empty
            || (int)Member(mod, "sharedKeyFloor") != Floor() || (long)Member(mod, "sharedKeyVersion") < 0
            || (int)Member(mod, "sharedKeyBalance") != 1 || p.carriedConsumables.KeyBullets != 1)
            yield return null;
        RewardManager rewards = GameManager.Instance.RewardManager;
        bool mimic = f.tag == "chest_mimic_wood_case";
        if (rewards == null || (mimic ? rewards.D_Chest : rewards.C_Chest) == null)
            throw new TimeoutException("Missing requested native chest.");
        Harmony observation = null;
        Chest box = null;
        FloorRewardManifest fixtureManifest = null;
        RoomHandler.OnEnteredEventHandler fixtureEntry = null;
        List<CellData> occupied = new List<CellData>();
        try
        {
            box = mimic ? SpawnLockedWoodChest(f, rewards)
                : Chest.Spawn(rewards.C_Chest, f.cell, f.room, true);
            if (box == null) throw new TimeoutException("Chest spawn failed.");
            if (mimic)
            {
                fixtureManifest = rewards.GetSeededManifestForCurrentFloor();
                var roomEntry = AccessTools.Method(typeof(Chest), "RoomEntered", new[] { typeof(PlayerController) });
                if (roomEntry == null) throw new TimeoutException("Native generated chest room subscription is unavailable.");
                fixtureEntry = (RoomHandler.OnEnteredEventHandler)Delegate.CreateDelegate(
                    typeof(RoomHandler.OnEnteredEventHandler), box, roomEntry);
            }
            // Chest.Initialize marks its collider cells occupied; the site was empty before spawn.
            IntVector2 lo = box.specRigidbody.UnitBottomLeft.ToIntVector2(VectorConversions.Floor);
            IntVector2 hi = box.specRigidbody.UnitTopRight.ToIntVector2(VectorConversions.Floor);
            for (int x = lo.x; x <= hi.x; x++)
            for (int y = lo.y; y <= hi.y; y++)
                if (x >= f.cell.x - 1 && x <= f.cell.x + 2 && y >= f.cell.y - 1 && y <= f.cell.y + 2)
                    occupied.Add(GameManager.Instance.Dungeon.data[new IntVector2(x, y)]);
            while (box.TemporarilyUnopenable || !f.room.IsRegistered(box)
                || (!host && !(bool)Member(mod, "ChestRequestConnectionReady"))) yield return null;
            SSSafeRoom(p, f.room);
            f.id = (int)AccessTools.Method(typeof(EtgMultiplayerPlugin), "EnvironmentId",
                new[] { typeof(byte), typeof(Component) }).Invoke(null, new object[] { (byte)5, box });
            if (f.id <= 0 || states.Contains(f.id) || escrows.Count != 0)
                throw new TimeoutException("Chest has no fresh environment identity.");
            f.fields += ",\"envId\":" + f.id;
            Guid run = (Guid)Member(mod, "sharedKeyRun");
            long version = (long)Member(mod, "sharedKeyVersion");
            bool infinite = p.carriedConsumables.InfiniteKeys
                || (bool)AccessTools.Method(typeof(EtgMultiplayerPlugin), "IsLocalPlayerHoldingInfiniteKey")
                    .Invoke(null, new object[] { p })
                || (host && (bool)AccessTools.Method(typeof(EtgMultiplayerPlugin), "HostVerifiedInfiniteKey")
                    .Invoke(mod, new object[] { f.slot }));
            bool standard = box.ChestIdentifier == Chest.SpecialChestIdentifier.NORMAL
                && !box.IsGlitched && !box.IsRainbowChest && !box.IsMirrorChest && !box.IsTruthChest
                && !box.IsSealed && !box.IsBroken && !box.IsLockBroken && !box.lootTable.CompletesSynergy;
            PickupObject.ItemQuality quality = rewards.GetQualityFromChest(box);
            string mimicSetup = null;
            if (mimic && standard && quality == PickupObject.ItemQuality.D)
                mimicSetup = CheckWoodMimicDisposition(box);
            // Read the live lock after the native Mimic check, not before it.
            bool visible = mimic ? WoodLockVisible(box)
                : box.LockAnimator != null && box.LockAnimator.renderer != null && box.LockAnimator.renderer.enabled;
            bool ordinary = standard && !box.IsMimic;
            EmitEvent("chest_fixture", f.fields + f.Location() + ChestStateFields(f, box)
                + ",\"quality\":" + Quote(quality.ToString()) + ",\"ordinary\":" + SynBool(ordinary)
                + ",\"locked\":" + SynBool(box.IsLocked) + ",\"visibleLock\":" + SynBool(visible)
                + ",\"infiniteKeys\":" + SynBool(infinite)
                + (mimic ? ",\"mimic\":" + SynBool(box.IsMimic) + ",\"mimicGuid\":" + Quote(box.MimicGuid)
                    + ",\"mimicSetup\":" + Quote(mimicSetup) + ",\"sourceObjectId\":" + box.GetInstanceID() : "") + "}");
            bool eligible = mimic ? standard && quality == PickupObject.ItemQuality.D && box.IsMimic
                && box.MimicGuid == WoodMimicGuid : ordinary && quality == PickupObject.ItemQuality.C;
            if (infinite || !eligible || !visible || !box.IsLocked
                || box.IsOpen || box.pickedUp || (int)Member(mod, "sharedKeyBalance") != 1
                || (host && (keys.RunId != run || keys.FloorGeneration != Floor() || keys.SharedKeyCount != 1
                    || keys.Version != version || keys.TotalReserved != 0)))
                throw new TimeoutException(mimic ? "Need a native locked D Wood Mimic and one unreserved key."
                    : "Need an ordinary visible locked C chest and one unreserved key.");
            if (mimic)
            {
                var enemies = (IDictionary)Member(mod, "enemyStates");
                woodWatch = new WoodConversion { source = box, sourceId = box.GetInstanceID(), floor = Floor(),
                    epoch = (uint)Member(mod, "sessionEpoch"),
                    existing = new HashSet<int>(enemies.Keys.Cast<int>()) };
                observation = new Harmony("etg.testlab.driver.wood-mimic");
                observation.Patch(AccessTools.Method(typeof(EtgMultiplayerPlugin), "NpcPersonalSpawnMimic"),
                    postfix: new HarmonyMethod(typeof(EtgLabDriver), "WoodSpawnObserved"));
            }
            foreach (object wait in NpcBarrier("chest-fixture", f.fields + "|" + run.ToString("D") + "|" + version))
                yield return wait;
            foreach (object wait in NpcClientRange(f, box, box.specRigidbody)) yield return wait;
            uint txn = 0;
            if (!host)
            {
                // No yield between native entries: read the real escrow before and after each call.
                for (int attempt = 1; attempt <= 2; attempt++)
                {
                    bool near = NpcNear(f, box);
                    if (!near) throw new TimeoutException("Chest is out of reach.");
                    uint before = ChestOperation(escrows, f.id);
                    box.Interact(p);
                    uint after = ChestOperation(escrows, f.id);
                    EmitEvent("chest_interact", f.fields + ",\"attempt\":" + attempt + ",\"near\":" + SynBool(near)
                        + ",\"native\":true,\"alreadyPending\":" + SynBool(before != 0) + ",\"txn\":" + after + "}");
                    if (after == 0 || before != txn || (attempt == 2 && after != txn))
                        throw new TimeoutException("Chest did not retain the first pending operation.");
                    txn = after;
                }
                OwnFile("chest-txn", txn.ToString(Invariant));
            }
            else
            {
                string raw;
                while ((raw = PickupRead("chest-txn")) == null) yield return null;
                txn = UInt32.Parse(raw, Invariant);
                EnvironmentTransactionLedger ledger = (EnvironmentTransactionLedger)Member(f.connection, "environmentLedger");
                while (ledger.StatusOf(txn) != 1) yield return null;
            }
            if (mimic)
            {
                foreach (object wait in WoodChestTerminal(f, txn, run, version, occupied)) yield return wait;
                yield break;
            }
            while (!states.Contains(f.id) || (byte)Member(states[f.id], "lastStatus") != 3
                || (uint)Member(states[f.id], "revision") == 0 || !box.IsOpen || !box.pickedUp
                || f.room.IsRegistered(box) || escrows.Count != 0 || (long)Member(mod, "sharedKeyVersion") <= version
                || (int)Member(mod, "sharedKeyBalance") != 0 || p.carriedConsumables.KeyBullets != 0)
                yield return null;
            foreach (object wait in NpcBarrier("chest-settled", f.id + "|" + txn)) yield return wait;
            // Let PresentItem finish its scaled-time animation and retire its own temporary VFX.
            float settle = BraveTime.ScaledTimeSinceStartup + 1f;
            while (BraveTime.ScaledTimeSinceStartup < settle) yield return null;
            uint revision = (uint)Member(states[f.id], "revision");
            EmitEvent("chest_terminal", f.fields + ChestStateFields(f, box) + ",\"txn\":" + txn
                + ",\"revision\":" + revision + ",\"pendingEscrow\":" + escrows.Count
                + ",\"lootRolls\":" + (int)PickupProbe("ChestKeyLootRolls") + "}");
            foreach (object wait in NpcBarrier("chest-terminal", f.id + "|" + txn + "|" + revision)) yield return wait;
        }
        finally
        {
            Release();
            if (observation != null) observation.UnpatchSelf();
            if (mimic) woodWatch = null;
            if (fixtureEntry != null) f.room.Entered -= fixtureEntry;
            if (fixtureManifest != null && !ReferenceEquals(box, null))
                fixtureManifest.PregeneratedChestContents.Remove(box);
            if (box != null)
            {
                if (f.room.IsRegistered(box)) f.room.DeregisterInteractable(box);
                box.DeregisterChestOnMinimap();
                UnityEngine.Object.Destroy(box.gameObject);
            }
            if (!mimic || box != null)
                foreach (CellData cell in occupied) cell.isOccupied = false;
        }
    }

    IEnumerator ShrineSellCases(EtgMultiplayerPlugin mod, PlayerController p)
    {
        bool host = role == "host";
        string peer = host ? "client" : "host";
        double warm = SynNow + 2.5;
        while (SynNow < warm) yield return null;
        if (!(bool)PickupProbe("SSReady")) throw new TimeoutException("Required Shrine/SellPit hooks not installed.");
        RoomHandler room = p.CurrentRoom;
        SSSafeRoom(p, room);

        GameObject shrinePrefab = SSRetrieve("2964ce776cc9434ab6ee80d9bdd0e9b6", "Shrine_Cleanse",
            "Assets/Data/Prefabs/Interactable Objects/Shrines/Shrine_Cleanse.prefab");
        AdvancedShrineController[] nativeShrines = shrinePrefab == null ? new AdvancedShrineController[0]
            : shrinePrefab.GetComponentsInChildren<AdvancedShrineController>(true);
        if (nativeShrines.Length != 1) throw new TimeoutException("Cleanse prefab has no unique native controller.");
        AdvancedShrineController native = nativeShrines[0];
        if (!native.IsCleanseShrine || native.IsBlankShrine || native.IsRNGShrine
            || native.IsHealthArmorSwapShrine || native.IsLegendaryHeroShrine || native.ShattersOnUse
            || native.IncrementMoneyCostEachUse)
            throw new TimeoutException("Cleanse prefab has incompatible native action flags.");
        if (native.Costs == null || native.Costs.Count != 1 || native.Costs[0] == null
            || native.Costs[0].costType != ShrineCost.CostType.MONEY_PER_CURSE || native.Costs[0].cost != 5)
            throw new TimeoutException("Cleanse prefab does not charge native 5 shells per curse.");
        if (native.Benefits == null || native.Benefits.Count != 1 || native.Benefits[0] == null
            || native.Benefits[0].benefitType != ShrineBenefit.BenefitType.CLEANSE_CURSE
            || Single.IsNaN(native.Benefits[0].amount) || Single.IsInfinity(native.Benefits[0].amount))
            throw new TimeoutException("Cleanse prefab does not have one finite native curse modifier.");
        if (!EtgMultiplayerPlugin.ShrineAuthorityEnabled)
            throw new TimeoutException("Shrine authority must be enabled.");

        OwnFile(role + "-ss-room", SSRoomKey(room));
        sweepDeadline = SynNow + 22.0;
        while (!SweepSignal(peer + "-ss-room", SSRoomKey(room))) yield return null;
        if (host)
        {
            Vector2? at = null;
            foreach (Vector2 candidate in PickupCells(room, p.CenterPosition, new[] { 4f, 5f, 6f }))
                if ((candidate - p.CenterPosition).sqrMagnitude > 9f && SSFloor(room, candidate))
                { at = candidate; break; }
            if (!at.HasValue) throw new TimeoutException("No safe fixture cell in starting room.");
            OwnFile("ss-site", SSPosition(at.Value));
        }
        string line;
        while ((line = PickupRead("ss-site")) == null) yield return null;
        Vector2 site = SSParsePosition(line);
        if (!SSFloor(room, site)) throw new TimeoutException("Peer fixture cell does not match local room.");
        if (!host)
        {
            uint b = (uint)AccessTools.Method(typeof(EtgMultiplayerPlugin), "LocalOriginBinding",
                Type.EmptyTypes).Invoke(mod, null);
            int s = (byte)Member(mod, "mySlot");
            if (b == 0 || s <= 0) throw new TimeoutException("No current client identity.");
            OwnFile("ss-binding", s.ToString(Invariant) + "|" + b.ToString(Invariant));
        }
        while ((line = PickupRead("ss-binding")) == null) yield return null;
        string[] identity = line.Split('|');
        int slot = Int32.Parse(identity[0], Invariant);
        uint binding = UInt32.Parse(identity[1], Invariant);
        if (slot <= 0 || slot >= Byte.MaxValue || binding == 0) throw new TimeoutException("Invalid identity.");
        MethodInfo resolve = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ParticipantForSlot", new Type[] { typeof(int) });
        if (resolve == null) throw new TimeoutException("Missing participant identity resolver.");
        Guid owner = (Guid)resolve.Invoke(mod, new object[] { slot });
        if (owner == Guid.Empty || (!host && owner != (Guid)Member(mod, "participantId")))
            throw new TimeoutException("Drop/shrine participant is not bound.");
        OwnFile(role + "-ss-owner", owner.ToString("N"));
        while (!SweepSignal(peer + "-ss-owner", owner.ToString("N"))) yield return null;
        IEnumerator sub = SSShrine(mod, p, room, shrinePrefab, site, slot, binding, owner);
        try { while (sub.MoveNext()) yield return null; }
        finally { ((IDisposable)sub).Dispose(); PickupProbe("SSDisarm"); }
        yield return null; // Complete deferred destruction before replacing the fixture.
        sub = SSSale(mod, p, room, site, slot, binding, owner);
        try { while (sub.MoveNext()) yield return null; }
        finally { ((IDisposable)sub).Dispose(); PickupProbe("SSDisarm"); }
    }

    IEnumerator SSShrine(EtgMultiplayerPlugin mod, PlayerController p, RoomHandler room, GameObject prefab,
        Vector2 site, int slot, uint binding, Guid owner)
    {
        const string tag = "shrine_case";
        bool host = role == "host";
        string peer = host ? "client" : "host";
        int savedCurrency = p.carriedConsumables.Currency;
        StatModifier temporary = null;
        StatModifier[] oldModifiers = p.ownerlessStatModifiers.ToArray();
        AdvancedShrineController shrine = null;
        GameObject fixture = UnityEngine.Object.Instantiate(prefab, new Vector3(site.x, site.y, site.y), Quaternion.identity) as GameObject;
        try
        {
            shrine = fixture == null ? null : fixture.GetComponentInChildren<AdvancedShrineController>();
            if (shrine == null || !fixture.activeInHierarchy || shrine.specRigidbody == null)
                throw new TimeoutException("Native Cleanse instance missing collider.");
            // The native ConfigureOnPlacement changes room locks and decor. Bind just this clone.
            AccessTools.Field(typeof(AdvancedShrineController), "m_parentRoom").SetValue(shrine, room);
            room.RegisterInteractable(shrine);
            MethodInfo effect = AccessTools.Method(typeof(AdvancedShrineController), "DoShrineEffect",
                new Type[] { typeof(PlayerController) });
            int id = (int)AccessTools.Method(typeof(EtgMultiplayerPlugin), "ShrineIdOf",
                new Type[] { typeof(Component) }).Invoke(null, new object[] { shrine });
            if (effect == null || id <= 0 || savedCurrency >= 100)
                throw new TimeoutException("Cannot safely stage native shrine state.");
            string fields = "{\"caseId\":" + Quote(tag) + ",\"shrineId\":" + id
                + ",\"slot\":" + slot + ",\"binding\":" + binding.ToString(Invariant);
            SSBegin(fields);
            PickupProbe("SSArm", id, slot, binding, owner, 0, Vector2.zero);
            EmitEvent("shrine_fixture", fields + "}");
            sweepDeadline = SynNow + 16.0;
            if (!host)
            {
                Vector2? stand = null;
                foreach (Vector2 cell in PickupCells(room, site, new[] { 1.5f, 2f, 2.5f }))
                    if ((cell - site).sqrMagnitude >= 1.5f && (cell - site).sqrMagnitude <= 10f)
                    { stand = cell; break; }
                if (!stand.HasValue) throw new TimeoutException("No same-room shrine approach cell.");
                p.WarpToPoint(stand.Value, false, false);
            }
            OwnFile(role + "-ss-shrine", id.ToString(Invariant));
            while (!SweepSignal(peer + "-ss-shrine", id.ToString(Invariant))) yield return null;
            if (host)
            {
                MethodInfo inRange = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ShrineRequesterInRange",
                    new Type[] { typeof(int), typeof(Vector2) });
                while (!Equals(inRange.Invoke(mod, new object[] { slot, site }), true))
                {
                    PickupRead("ss-never");
                    yield return null;
                }
                OwnFile("ss-shrine-range", "yes");
                while (SSRead()[2] != 1 || SSRead()[13] == 0) { PickupRead("ss-never"); yield return null; }
            }
            else
            {
                while (!SweepSignal("ss-shrine-range", "yes")) yield return null;
                if (!ClosePickup(p.stats.GetStatValue(PlayerStats.StatType.Curse), 0f)
                    || GameManager.Instance.SecondaryPlayer != null)
                    throw new TimeoutException("Need a zero-curse local player with no native couch co-op.");
                temporary = new StatModifier { amount = 1f, modifyType = StatModifier.ModifyMethod.ADDITIVE,
                    statToBoost = PlayerStats.StatType.Curse };
                p.ownerlessStatModifiers.Add(temporary);
                p.stats.RecalculateStats(p, false, false);
                p.carriedConsumables.Currency = 4;
                float c0 = p.stats.GetStatValue(PlayerStats.StatType.Curse);
                CheckSyn(ClosePickup(c0, 1f) && p.carriedConsumables.Currency == 4, "Poor shrine fixture changed.");
                effect.Invoke(shrine, new object[] { p }); // Native Harmony-gated method; no forced verdict or UI claim.
                int poorAfter = p.carriedConsumables.Currency;
                float c1 = p.stats.GetStatValue(PlayerStats.StatType.Curse);
                long[] poor = SSRead();
                EmitEvent("shrine_poor", fields + ",\"before\":4,\"after\":" + poorAfter
                    + ",\"curseBefore\":" + PickupNum(c0) + ",\"curseAfter\":" + PickupNum(c1)
                    + ",\"costCalls\":" + poor[3] + ",\"requests\":" + poor[1]
                    + ",\"granted\":" + SynBool(poor[2] == 1) + "}");
                SSProduct(poorAfter == 4 && ClosePickup(c1, 1f) && poor[1] == 0 && poor[3] == 0 && poor[2] == 0,
                    "Unaffordable Cleanse charged, granted or sent a request.");
                p.carriedConsumables.Currency = 5;
                float c2 = p.stats.GetStatValue(PlayerStats.StatType.Curse);
                CheckSyn(ClosePickup(c2, 1f) && p.carriedConsumables.Currency == 5, "Paid shrine fixture changed.");
                effect.Invoke(shrine, new object[] { p });
                long initial = SSRead()[0];
                long firstSends = SSRead()[1];
                effect.Invoke(shrine, new object[] { p }); // Repeat entry while the same production txn is pending.
                bool repeat = initial > 0 && firstSends > 0 && SSRead()[0] == initial && SSRead()[1] == firstSends;
                if (!repeat) throw new TimeoutException("Could not prove same pending transaction on repeat entry.");
                while (SSRead()[2] != 1 || SSRead()[12] < 2 || SSRead()[14] < 1)
                { PickupRead("ss-never"); yield return null; }
                int paid = p.carriedConsumables.Currency;
                float c3 = p.stats.GetStatValue(PlayerStats.StatType.Curse);
                double settle = SynNow + 1.0;
                while (SynNow < settle) yield return null;
                int repeatAfter = p.carriedConsumables.Currency;
                float c4 = p.stats.GetStatValue(PlayerStats.StatType.Curse);
                long count = SSRead()[3];
                EmitEvent("shrine_result", fields + ",\"txn\":" + initial + ",\"poorBefore\":4,\"poorAfter\":" + poorAfter
                    + ",\"poorCurseBefore\":" + PickupNum(c0) + ",\"poorCurseAfter\":" + PickupNum(c1)
                    + ",\"paidBefore\":5,\"paidAfter\":" + paid + ",\"paidCurseBefore\":" + PickupNum(c2)
                    + ",\"paidCurseAfter\":" + PickupNum(c3) + ",\"repeatAfter\":" + repeatAfter
                    + ",\"repeatCurseAfter\":" + PickupNum(c4) + ",\"costCalls\":" + count + ",\"repeatTriggered\":true"
                    + ",\"repeatTxn\":" + initial + ",\"repeatMode\":2}");
                SSProduct(paid == 0 && repeatAfter == 0 && ClosePickup(c3, 0f) && ClosePickup(c4, 0f) && count == 1,
                    "Cleanse result was not an exactly-once native settlement.");
            }
            string txn = SSRead()[0].ToString(Invariant);
            OwnFile(role + "-ss-shrine-done", txn);
            while (!SweepSignal(peer + "-ss-shrine-done", txn)) yield return null;
            SSEnd("ok");
        }
        finally
        {
            if (!host && temporary != null)
            {
                p.ownerlessStatModifiers.Remove(temporary);
                foreach (StatModifier m in p.ownerlessStatModifiers.ToArray())
                    if (m != null && !oldModifiers.Contains(m) && m.statToBoost == PlayerStats.StatType.Curse
                        && shrine != null && m.modifyType == StatModifier.ModifyMethod.ADDITIVE
                        && ClosePickup(m.amount, Mathf.Min(-1f, shrine.Benefits[0].amount)))
                        p.ownerlessStatModifiers.Remove(m);
                p.stats.RecalculateStats(p, false, false);
                p.carriedConsumables.Currency = savedCurrency;
            }
            if (shrine != null && room.IsRegistered(shrine)) room.DeregisterInteractable(shrine);
            if (fixture != null) UnityEngine.Object.Destroy(fixture);
        }
    }

    static bool SSSaleCell(RoomHandler room, Vector2 at)
    {
        Dungeon dungeon = GameManager.Instance.Dungeon;
        IntVector2 cell = at.ToIntVector2();
        if (!dungeon.data.CheckInBoundsAndValid(cell) || dungeon.GetRoomFromPosition(cell) != room) return false;
        CellData data = dungeon.data[cell];
        return data.type == CellType.FLOOR || (data.type == CellType.PIT && data.fallingPrevented);
    }

    static bool SSInset(SellCellController seller, RoomHandler room, Vector2 position)
    {
        if (!SSSaleCell(room, position) || !seller.specRigidbody.ContainsPoint(position, Int32.MaxValue, true)) return false;
        foreach (Vector2 direction in PickupDirections)
            if (!seller.specRigidbody.ContainsPoint(position + 0.18f * direction, Int32.MaxValue, true)) return false;
        return true;
    }

    static Vector2 SSHand(Gun gun)
    { return gun.PrimaryHandAttachPoint != null ? (Vector2)gun.PrimaryHandAttachPoint.position : (Vector2)gun.transform.position; }

    static Vector2? SSFindDropStance(SellCellController seller, RoomHandler room, PlayerController player, Gun gun)
    {
        if (gun == null || gun.sprite == null) return null;
        Vector2 here = player.transform.position, hand = SSHand(gun);
        Vector2 rootOffset = (Vector2)gun.transform.position - hand;
        Vector2 spriteOffset = (Vector2)gun.sprite.WorldCenter - hand;
        Vector2 center = seller.specRigidbody.UnitCenter;
        for (int n = 0; n <= 4; n++)
        foreach (Vector2 dir in PickupDirections)
        {
            Vector2 target = center + (0.25f * n) * dir, stance = here + target - hand;
            if (SSSaleCell(room, stance) && SSInset(seller, room, target)
                && SSInset(seller, room, target + rootOffset) && SSInset(seller, room, target + spriteOffset))
                return stance;
        }
        return null;
    }

    IEnumerator SSSale(EtgMultiplayerPlugin mod, PlayerController p, RoomHandler room,
        Vector2 site, int slot, uint binding, Guid owner)
    {
        const int item = 51; // Ordinary D-quality shotgun, has no sale exception.
        const string tag = "sellpit_case";
        bool host = role == "host";
        string peer = host ? "client" : "host";
        SSSafeRoom(p, room);
        int before = p.carriedConsumables.Currency;
        Gun template = PickupObjectDatabase.GetById(item) as Gun;
        if (before >= 100 || template == null || !template.CanBeSold || !template.CanGainAmmo
            || template.InfiniteAmmo || template.quality != PickupObject.ItemQuality.D
            || p.inventory == null || p.inventory.DualWielding || p.HasPickupID(item)
            || PassiveItem.IsFlagSetAtAll(typeof(BankBagItem)))
            throw new TimeoutException("Sale requires an ordinary isolated pickup/wallet fixture.");
        Gun original = p.CurrentGun, own = null;
        Gun[] inventory = p.inventory.AllGuns.ToArray();
        DebrisObject drop = null;
        GameObject fixture = null;
        // Use exactly the native resolver's live seller when present. Do not disable,
        // retag, relocate or destroy any pre-existing shop object to make a test pass.
        GameObject routed = GameObject.FindGameObjectWithTag("SellCellController");
        try
        {
            if (routed == null)
            {
                GameObject prefab = SSRetrieve("30f8259dbb8c4c4d93d360e376beee01", "SellPit",
                    "Assets/Data/Prefabs/Predefined Room Structures/SellPit.prefab");
                SellCellController[] sources = prefab == null ? new SellCellController[0]
                    : prefab.GetComponentsInChildren<SellCellController>(true);
                if (sources.Length != 1 || sources[0].gameObject.tag != "SellCellController")
                    throw new TimeoutException("SellPit prefab does not expose a unique tagged controller.");
                fixture = UnityEngine.Object.Instantiate(prefab, new Vector3(site.x, site.y, site.y),
                    Quaternion.identity) as GameObject;
                SellCellController clone = fixture == null ? null : fixture.GetComponentInChildren<SellCellController>();
                routed = clone == null ? null : clone.gameObject;
            }
            SellCellController seller = routed == null ? null : routed.GetComponent<SellCellController>();
            if (seller == null || seller.specRigidbody == null || seller.SellPitDweller == null
                || GameObject.FindGameObjectWithTag("SellCellController") != routed)
                throw new TimeoutException("Actual native SellPit resolver has no usable seller.");
            if (fixture != null) seller.specRigidbody.Reinitialize(); // Never reconfigure native floor cells.
            site = seller.transform.position;
            RoomHandler saleRoom = GameManager.Instance.Dungeon.GetRoomFromPosition(site.ToIntVector2());
            if (saleRoom == null || saleRoom.IsSealed)
                throw new TimeoutException("Resolved seller has no unsealed room.");
            List<AIActor> enemies = saleRoom.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            if (enemies != null && enemies.Count != 0)
                throw new TimeoutException("Resolved seller room is occupied by enemies.");
            if (fixture != null && saleRoom != room)
                throw new TimeoutException("Lab-owned seller clone resolved outside its original test room.");
            room = saleRoom;
            sweepDeadline = SynNow + 22.0;
            string sellerKey = (fixture == null ? "scene|" : "fixture|") + SSRoomKey(room) + "|" + SSPosition(site);
            OwnFile(role + "-ss-seller", sellerKey);
            while (!SweepSignal(peer + "-ss-seller", sellerKey)) yield return null;
            if (p.CurrentRoom != room)
            {
                Vector2? entry = null;
                foreach (Vector2 at in PickupCells(room, site, new[] { 3f, 4f, 5f }))
                    if (SSFloor(room, at)) { entry = at; break; }
                if (!entry.HasValue) throw new TimeoutException("No safe floor cell for entry to the resolved seller's room.");
                p.WarpToPoint(entry.Value, false, false);
                while (p.CurrentRoom != room) { PickupRead("ss-never"); yield return null; }
            }
            SSSafeRoom(p, room);
            int expected = Mathf.Clamp(Mathf.CeilToInt(template.PurchasePrice * seller.SellValueModifier), 0, 200);
            int soldBefore = (int)Member(seller, "m_thingsSold");
            if (expected <= 0 || expected > 30 || soldBefore != 0
                || (int)Member(seller, "m_masteryRoundsSold") != 0 || (bool)Member(seller, "m_isExploded"))
                throw new TimeoutException("Seller economics or opening state is out of scope.");
            Vector2 center = seller.specRigidbody.UnitCenter;
            if (!SSSaleCell(room, center) || !seller.specRigidbody.ContainsPoint(center, Int32.MaxValue, true))
                throw new TimeoutException("Seller trigger center is neither floor nor protected pit in the agreed room.");
            sweepDeadline = SynNow + 22.0;
            string text;
            if (!host)
            {
                if (original == null || p.inventory.GunLocked.Value
                    || (p.inventory.maxGuns > 0 && p.inventory.GunCountModified >= p.inventory.maxGuns))
                    throw new TimeoutException("Cannot add ordinary test gun without replacing inventory.");
                p.WarpToPoint(center, false, false);
                own = p.inventory.AddGunToInventory(template, true);
                if (own == null || own == template || own == original || own.CurrentOwner != p
                    || own.PickupObjectId != item || !own.CanActuallyBeDropped(p))
                    throw new TimeoutException("Native test gun could not be equipped and dropped safely.");
                int operation = (int)Member(mod, "nextDropId");
                if (operation <= 0) throw new TimeoutException("Missing client drop operation.");
                OwnFile("ss-sale-operation", operation.ToString(Invariant));
            }
            while ((text = PickupRead("ss-sale-operation")) == null) yield return null;
            int op = Int32.Parse(text, Invariant);
            string fields = "{\"caseId\":" + Quote(tag) + ",\"slot\":" + slot + ",\"binding\":" + binding.ToString(Invariant)
                + ",\"operation\":" + op + ",\"itemId\":" + item + ",\"expected\":" + expected;
            SSBegin(fields);
            PickupProbe("SSArm", 0, slot, binding, owner, op, site);
            OwnFile(role + "-ss-sale-ready", op.ToString(Invariant));
            while (!SweepSignal(peer + "-ss-sale-ready", op.ToString(Invariant))) yield return null;
            if (!host)
            {
                if ((int)Member(mod, "nextDropId") != op || own == null || p.CurrentGun != own
                    || GameObject.FindGameObjectWithTag("SellCellController") != routed)
                    throw new TimeoutException("Client drop ownership changed before attempt.");
                Vector2? stance = SSFindDropStance(seller, room, p, own);
                if (!stance.HasValue) throw new TimeoutException("SellPit has no safe inset for held gun root, hand and sprite.");
                p.WarpToPoint(stance.Value, false, false);
                yield return null;
                Vector2 at = SSHand(own);
                if (own.sprite == null || !SSInset(seller, room, at) || !SSInset(seller, room, own.transform.position)
                    || !SSInset(seller, room, own.sprite.WorldCenter) || (int)Member(mod, "nextDropId") != op
                    || GameObject.FindGameObjectWithTag("SellCellController") != routed)
                    throw new TimeoutException("Actual native drop alignment moved outside the verified SellPit inset.");
                Vector2 spriteAt = own.sprite.WorldCenter;
                EmitEvent("sale_drop_fixture", fields + ",\"handX\":" + PickupNum(at.x) + ",\"handY\":" + PickupNum(at.y)
                    + ",\"spriteX\":" + PickupNum(spriteAt.x) + ",\"spriteY\":" + PickupNum(spriteAt.y) + "}");
                drop = p.ForceDropGun(own);
                if (drop == null) throw new TimeoutException("Native drop did not produce debris.");
            }
            IDictionary live = (IDictionary)Member(mod, "netPickupsById");
            PickupObject localView = null;
            bool sawView = false;
            long[] r;
            int observedId = 0;
            double receiptAt = -1;
            sweepDeadline = SynNow + 18.0;
            while (true)
            {
                SSSafeRoom(p, room);
                r = SSRead();
                if (r[8] == 1 && receiptAt < 0) receiptAt = SynNow;
                if (SynNow > sweepDeadline || (host && receiptAt >= 0 && r[9] == 0 && SynNow - receiptAt >= 3.0))
                {
                    string phase = r[8] == 0 ? "drop_receipt" : host && r[9] == 0 ? "native_sell_entry"
                        : host && r[5] == 0 ? "sell_begin_ack" : (host ? r[6] == 0 : r[7] == 0) ? "sale_remove"
                        : p.carriedConsumables.Currency - before < expected ? "wallet_income" : "view_retire";
                    EmitEvent("sale_timeout", fields + ",\"netId\":" + r[4] + ",\"phase\":" + Quote(phase)
                        + ",\"dropReceipt\":" + SynBool(r[8] == 1) + ",\"nativeSales\":" + r[9]
                        + ",\"beginAck\":" + SynBool(r[5] == 1) + ",\"removeEvidence\":" + SynBool((host ? r[6] : r[7]) == 1)
                        + ",\"viewSeen\":" + SynBool(sawView) + ",\"viewGone\":" + SynBool(localView == null)
                        + ",\"gunGone\":" + SynBool(own == null) + ",\"dropGone\":" + SynBool(drop == null)
                        + ",\"registered\":" + SynBool(live.Contains((int)r[4]))
                        + ",\"walletDelta\":" + (p.carriedConsumables.Currency - before) + "}");
                    throw new TimeoutException("SellPit " + phase + " incomplete; operation=" + op + " netId=" + r[4]);
                }
                int id = (int)r[4];
                // SellBegin can create the replica before DropAck; retain its exact
                // reference even when a later frame removes it before our next poll.
                if (!host && !sawView)
                {
                    PickupObject seen = PickupProbe("SSSaleView") as PickupObject;
                    if (!ReferenceEquals(seen, null))
                    {
                        localView = seen;
                        observedId = (int)PickupProbe("SSSaleViewId");
                        sawView = true;
                    }
                }
                if (id > 0)
                {
                    if (observedId != 0 && observedId != id) throw new TimeoutException("Mismatched SellPit replica.");
                }
                if (id > 0)
                {
                    object entry = live[id];
                    if (entry != null)
                    {
                        PickupObject view = Member(entry, "pickup") as PickupObject;
                        if (view != null && view.PickupObjectId == item) { localView = view; sawView = true; }
                    }
                    bool retired = !live.Contains(id) && localView == null && (host || (own == null && drop == null));
                    int delta = p.carriedConsumables.Currency - before;
                    if (sawView && retired && r[8] == 1 && delta >= expected
                        && (host ? r[5] == 1 && r[6] == 1 : r[7] == 1)) break;
                    if (host && r[10] > 0 && delta < expected)
                    {
                        IDictionary coins = (IDictionary)Member(StateOwner(mod, "currencyState"), "worldCoins");
                        foreach (object coin in coins.Values)
                        {
                            Vector2 pos = (Vector2)Member(coin, "position");
                            if ((pos - site).sqrMagnitude < 25f && SSFloor(room, pos)) { Move(p, pos); break; }
                        }
                    }
                }
                yield return null;
            }
            Release();
            double tail = SynNow + 1.0;
            while (SynNow < tail) yield return null;
            r = SSRead();
            int after = p.carriedConsumables.Currency;
            int sales = (int)Member(seller, "m_thingsSold") - soldBefore;
            bool gone = !live.Contains((int)r[4]) && localView == null && (host || (own == null && drop == null));
            EmitEvent("sale_result", fields + ",\"netId\":" + r[4] + ",\"before\":" + before + ",\"after\":" + after
                + ",\"disappeared\":" + SynBool(gone) + ",\"sales\":" + sales + ",\"spawnCalls\":" + r[10]
                + ",\"spawnAmount\":" + r[11] + "}");
            SSProduct(gone && after - before == expected && sales == (host ? 1 : 0)
                && (!host || (r[9] == 1 && r[10] == 1 && r[11] == expected)), "Wrong native sale or wallet result.");
            if (!host)
            {
                CheckSyn(p.inventory.AllGuns.SequenceEqual(inventory), "Native drop changed unrelated inventory.");
                if (p.CurrentGun != original && original != null && p.CurrentGun != null)
                    p.inventory.ChangeGun(p.inventory.AllGuns.IndexOf(original) - p.inventory.AllGuns.IndexOf(p.CurrentGun));
                CheckSyn(p.CurrentGun == original, "Former equipped gun was not restored.");
            }
            // Give the peer its full settlement budget; do not pre-empt its diagnostic.
            sweepDeadline = SynNow + 22.0;
            string net = op.ToString(Invariant) + "|" + binding.ToString(Invariant) + "|" + r[4].ToString(Invariant);
            OwnFile(role + "-ss-sale-done", net);
            while (!SweepSignal(peer + "-ss-sale-done", net)) yield return null;
            EmitEvent("sale_handshake", fields + ",\"netId\":" + r[4] + "}");
            SSEnd("ok");
        }
        finally
        {
            Release();
            if (!host && own != null && own != template && !inventory.Contains(own) && p.inventory.AllGuns.Contains(own))
                p.inventory.DestroyGun(own);
            // Once native escrow owns the drop, do not destroy or rewrite it from the driver.
            if (fixture != null) UnityEngine.Object.Destroy(fixture);
        }
    }

    const string ArenaHelicopter = "41ee1c8538e8474a82a74c4aff99c712";
    const string ArenaDemonWall = "f3b04a067a65492f8b279130323b41f0";
    const string ArenaPillars = "3f11bbbc439c4086a180eb0fb9990cb4";
    const string ArenaDragun = "465da2bb086a4a88a803f79fe3a27677";
    const string ArenaAdvanced = "05b8afe0b6cc4fffa9dc6036fa24c8ec";
    const string ArenaLich = "cd88c3ce60c442e9aa5b3904d31652bc";
    const string ArenaMegalich = "68a238ed6a82467ea85474c595c49c6e";
    const string ArenaInfinilich = "7c5d5f09911e49b78ae644d2b50ff3bf";
    const string ArenaRogue = "b98b10fca77d469e80fb45f3c5badec5";
    const string ArenaRoomGuid = "db7c0d42-b9f1-4a66-9ec4-d92756447bbb";
    const string ArenaHookId = "etg.testlab.driver.boss-arena";
    static EtgLabDriver arenaOwner;
    static PrototypeDungeonRoom arenaPin;
    Harmony arenaHooks;
    readonly List<UnityEngine.Object> arenaAssets = new List<UnityEngine.Object>();
    string arenaMode, arenaCase, arenaGuid, arenaError;
    List<ArenaEvidence> arenaObserved;
    int arenaPinWrites, arenaAssignments;
    IEnumerator arenaRun;
    bool arenaStarted, arenaEnded, arenaIncomplete;
    sealed class ArenaEvidence
    {
        internal AIActor actor;
        internal GameObject root;
        internal object state;
        internal int wire;
        internal string resource;
        internal int samples;
        internal bool visible, retired;
    }

    void InstallArenaHooks()
    {
        arenaMode = Env("BOSS_ARENA_MODE");
        if (arenaMode != "large_arena" && arenaMode != "catacombs" && arenaMode != "forge"
            && arenaMode != "bullethell" && arenaMode != "past_pilot")
            throw new InvalidOperationException("Invalid ETG_LAB_BOSS_ARENA_MODE");
        arenaOwner = this;
        if (arenaMode != "large_arena" && arenaMode != "catacombs") return;
        arenaHooks = new Harmony(ArenaHookId);
        if (arenaMode == "large_arena")
        {
            var ctor = typeof(LoopDungeonGenerator).GetConstructor(new[] { typeof(Dungeon), typeof(int) });
            if (ctor == null) throw new InvalidOperationException("Native arena generator constructor unavailable");
            arenaHooks.Patch(ctor, postfix: new HarmonyMethod(typeof(EtgLabDriver), "AssignBossArena"));
        }
        else
        {
            var select = AccessTools.Method(typeof(BossManager), "SelectBossRoom");
            if (select == null) throw new InvalidOperationException("Native boss room selection unavailable");
            arenaHooks.Patch(select, prefix: new HarmonyMethod(typeof(EtgLabDriver), "PinArenaBossRoom"));
            string wanted = Env("BOSS_ARENA_GUID");
            if (role == "client" && (String.IsNullOrEmpty(wanted)
                || String.Equals(wanted.Trim(), ArenaDemonWall, StringComparison.OrdinalIgnoreCase)))
            {
                // The isolated client can destroy its quarantined or display wall after arena_end.
                // Keep only this guard until process exit; StopBossArena unpatches the room pin.
                var mark = AccessTools.Method(typeof(DemonWallController), "MarkInaccessible", new[] { typeof(bool) });
                if (mark == null) throw new InvalidOperationException("Native wall cleanup hook unavailable");
                new Harmony(ArenaHookId + ".wall-cleanup").Patch(mark,
                    prefix: new HarmonyMethod(typeof(EtgLabDriver), "ArenaWallCleanup"));
            }
        }
    }

    static bool ArenaWallCleanup(DemonWallController __instance, bool __0, RoomHandler ___m_room)
    {
        // Never suppress an initialized room's cleanup or a real lock. There is
        // nothing to restore if the client-side wall never acquired its room.
        if (__0 || ___m_room != null || __instance == null) return true;
        var a = __instance.GetComponent<AIActor>();
        return a == null || a.EnemyGuid != ArenaDemonWall;
    }

    static void PinArenaBossRoom()
    {
        if (arenaOwner == null || arenaPin == null) return;
        BossManager.PriorFloorSelectedBossRoom = arenaPin;
        arenaOwner.arenaPinWrites++;
    }

    static void AssignBossArena(LoopDungeonGenerator __instance, Dungeon __0)
    {
        var owner = arenaOwner;
        if (owner == null || __0 == null || __instance == null || owner.arenaAssignments > 0
            || __0.name.IndexOf("Base_Castle", StringComparison.OrdinalIgnoreCase) < 0) return;
        try
        {
            DungeonFlow native = __0.PatternSettings.flows[0];
            var exit = Resources.FindObjectsOfTypeAll<PrototypeDungeonRoom>()
                .Where(r => r != null && r.category == PrototypeDungeonRoom.RoomCategory.EXIT
                    && r.name.IndexOf("exit_room", StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(r => r.name.IndexOf("basic", StringComparison.OrdinalIgnoreCase) < 0)
                .ThenBy(r => r.name, StringComparer.Ordinal).ThenBy(r => r.GUID, StringComparer.Ordinal).FirstOrDefault();
            if (exit == null && native != null)
                exit = native.AllNodes.Select(n => n.overrideExactRoom)
                    .FirstOrDefault(r => r != null && r.category == PrototypeDungeonRoom.RoomCategory.EXIT);
            if (exit == null || native == null) throw new InvalidOperationException("No native EXIT");
            var room = ScriptableObject.CreateInstance<PrototypeDungeonRoom>();
            owner.arenaAssets.Add(room);
            room.name = "EtgLab_BossArena_40x30";
            room.GUID = ArenaRoomGuid;
            room.RoomId = 129844052;
            room.category = PrototypeDungeonRoom.RoomCategory.ENTRANCE;
            room.Width = 40; room.Height = 30;
            room.allowFloorDecoration = room.allowWallDecoration = false;
            room.pits = new List<PrototypeRoomPitEntry>();
            room.placedObjects = new List<PrototypePlacedObjectData>();
            room.placedObjectPositions = new List<Vector2>();
            room.eventTriggerAreas = new List<PrototypeEventTriggerArea>();
            room.prerequisites = new List<DungeonPrerequisite>();
            room.excludedOtherRooms = new List<PrototypeDungeonRoom>();
            room.injectionFlags = new RuntimeInjectionFlags();
            room.additionalObjectLayers = new List<PrototypeRoomObjectLayer>();
            room.paths = new List<SerializedPath>();
            room.rectangularFeatures = new List<PrototypeRectangularFeature>();
            room.roomEvents = new List<RoomEventDefinition>();
            var cells = new PrototypeDungeonRoomCellData[1200];
            for (int i = 0; i < cells.Length; i++)
                cells[i] = new PrototypeDungeonRoomCellData(String.Empty, CellType.FLOOR) {
                    appearance = new PrototypeDungeonRoomCellAppearance { OverrideFloorType = CellVisualData.CellFloorType.Stone }
                };
            room.FullCellData = cells;
            room.exitData = new PrototypeRoomExitData { exits = new List<PrototypeRoomExit>() };
            room.exitData.AddExitPosition(19, 0, room);
            room.exitData.AddExitPosition(20, 0, room);
            var random = UnityEngine.Random.state;
            try { room.UpdatePrecalculatedData(); } finally { UnityEngine.Random.state = random; }
            if (room.exitData.exits.Count != 1) throw new InvalidOperationException("Bad arena exit layout");
            var flow = ScriptableObject.CreateInstance<DungeonFlow>();
            owner.arenaAssets.Add(flow);
            flow.name = "EtgLab_BossArenaFlow";
            flow.subtypeRestrictions = new List<DungeonFlowSubtypeRestriction>();
            flow.flowInjectionData = new List<ProceduralFlowModifierData>();
            flow.sharedInjectionData = new List<SharedInjectionData>();
            flow.fallbackRoomTable = native.fallbackRoomTable;
            flow.evolvedRoomTable = native.evolvedRoomTable ?? native.fallbackRoomTable;
            flow.phantomRoomTable = native.phantomRoomTable ?? native.fallbackRoomTable;
            flow.Initialize();
            var a = new DungeonFlowNode(flow) { overrideExactRoom = room, roomCategory = room.category,
                guidAsString = "8c5789c1-6c12-40da-921b-1212f7f493bf", minChildrenToBuild = 1, maxChildrenToBuild = 1 };
            var b = new DungeonFlowNode(flow) { overrideExactRoom = exit, roomCategory = exit.category,
                guidAsString = "02430905-4ad8-485f-b10d-fc2cd35c1cd1", minChildrenToBuild = 0, maxChildrenToBuild = 0 };
            flow.AddNodeToFlow(a, null); flow.FirstNode = a; flow.AddNodeToFlow(b, a);
            __instance.AssignFlow(flow);
            owner.arenaAssignments++;
        }
        catch (Exception e) { owner.arenaError = "Arena flow: " + e.GetBaseException().Message; }
    }

    void StopBossArena()
    {
        var disposable = arenaRun as IDisposable;
        arenaRun = null;
        if (disposable != null) disposable.Dispose();
        if (!ReferenceEquals(arenaOwner, this)) return;
        if (arenaMode == "past_pilot") InControl.InputManager.OnUpdate -= ArenaPilotInput;
        arenaPilot = null;
        ClearArenaPin();
        if (arenaHooks != null) { arenaHooks.UnpatchSelf(); arenaHooks = null; }
        arenaOwner = null;
        foreach (var asset in arenaAssets) if (asset != null) UnityEngine.Object.Destroy(asset);
        arenaAssets.Clear();
        Release();
    }

    static void ClearArenaPin()
    {
        if (arenaPin != null && BossManager.PriorFloorSelectedBossRoom == arenaPin)
            BossManager.PriorFloorSelectedBossRoom = null;
        arenaPin = null;
    }

    static object ArenaCall(object target, string name, params object[] args)
    {
        MethodInfo method = AccessTools.Method(target.GetType(), name);
        if (method == null) throw new InvalidOperationException("Missing native/product " + name);
        return method.Invoke(target, args);
    }

    string ArenaFloorReceipt(EtgMultiplayerPlugin mod, string scene)
    {
        var gm = GameManager.Instance;
        var descriptor = Member(mod, "currentFloorDescriptor");
        bool host = role == "host";
        if (gm == null || gm.IsFoyer || gm.IsLoadingLevel || Dungeon.IsGenerating || gm.Dungeon == null
            || gm.Dungeon.data == null || gm.PrimaryPlayer == null || gm.PrimaryPlayer.CurrentRoom == null
            || gm.PrimaryPlayer.IsFalling || !gm.Dungeon.data.rooms.Contains(gm.PrimaryPlayer.CurrentRoom)
            || descriptor == null || !(bool)Member(mod, "sessionStarted")
            || (bool)Member(mod, "IsClient") == host || !(bool)Member(mod, "lobbyGameplayBegun")) return null;
        int floor = Floor();
        uint epoch = (uint)Member(descriptor, "epoch");
        if (floor < 1 || (int)Member(descriptor, "generation") != floor
            || epoch == 0 || (uint)Member(mod, "sessionEpoch") != epoch
            || (string)Member(descriptor, "scene") != scene
            || floor != (int)Member(mod, host ? "hostGenAuthorityFloor" : "lastFollowedFloor")) return null;
        uint layout = (uint)ArenaCall(mod, "LocalLayoutHash");
        if (layout == 0) return null;
        object peer = host ? ArenaCall(mod, "FindPeerBySlot", 1) : null;
        uint binding;
        if (host)
        {
            byte members = (byte)Member(mod, "lobbyLoadMembers");
            if (floor == 1 && (members == 0 || ((byte)Member(mod, "lobbyLoadAcks") & members) != members)) return null;
            if (peer == null || (bool)Member(peer, "recoveryRequired") || (int)Member(peer, "loadedFloor") != floor
                || (uint)Member(peer, "layoutHash") != layout) return null;
            binding = (uint)Member(peer, "originBinding");
        }
        else
        {
            if ((byte)Member(mod, "mySlot") != 1) return null;
            binding = (uint)Member(mod, "localOriginBinding");
        }
        return binding == 0 ? null : scene + "|" + floor + "|" + epoch + "|" + (int)Member(descriptor, "seed")
            + "|" + layout + "|" + binding;
    }

    IEnumerable ArenaAwaitFloor(EtgMultiplayerPlugin mod, string scene, string stage)
    {
        sweepDeadline = SynNow + 180;
        string receipt;
        while ((receipt = ArenaFloorReceipt(mod, scene)) == null)
        {
            if (arenaError != null) throw new TimeoutException(arenaError);
            PickupRead("arena-floor-wait-" + stage);
            yield return null;
        }
        foreach (object wait in NpcBarrier("arena-floor-" + stage, receipt)) yield return wait;
        string[] parts = receipt.Split('|');
        EmitEvent("boss_arena_floor_sync", "{\"mode\":" + Quote(arenaMode) + ",\"role\":" + Quote(role)
            + ",\"stage\":" + Quote(stage) + ",\"scene\":" + Quote(scene) + ",\"generation\":" + parts[1]
            + ",\"epoch\":" + parts[2] + ",\"seed\":" + parts[3] + ",\"layoutHash\":" + parts[4]
            + ",\"binding\":" + parts[5] + "}");
        // The first side to pass the receipt barrier must not abort or change rooms
        // until both emitters (including the independent probe) observed this floor.
        foreach (object wait in NpcBarrier("arena-emitted-" + stage, receipt)) yield return wait;
    }

    void ArenaResult(string caseId, string guid, ArenaEvidence proof, string status, string detail)
    {
        string name = guid == ArenaHelicopter ? "Helicopter" : guid == EnemyMetalGearRat ? "MetalGearRat"
            : guid == ArenaDemonWall ? "DemonWall" : guid == ArenaPillars ? "KillPillars"
            : guid == ArenaDragun ? "DraGun" : guid == ArenaAdvanced ? "AdvancedDraGun"
            : guid == ArenaLich ? "Lich" : guid == ArenaMegalich ? "Megalich"
            : guid == ArenaInfinilich ? "Infinilich" : guid == ArenaRogue ? "BossFinalRogue" : null;
        bool bound = proof != null && proof.wire >= 0;
        bool spawned = proof != null && !ReferenceEquals(proof.actor, null);
        EmitEvent("boss_arena_case", "{\"caseId\":" + Quote(caseId) + ",\"mode\":" + Quote(arenaMode)
            + ",\"guid\":" + Quote(guid) + ",\"name\":" + Quote(name) + ",\"role\":" + Quote(role)
            + ",\"status\":" + Quote(status) + ",\"spawned\":" + SynBool(spawned)
            + ",\"bound\":" + SynBool(bound) + ",\"wireId\":" + (bound ? proof.wire : -1)
            + ",\"samples\":" + (proof == null ? 0 : proof.samples)
            + ",\"spriteVisible\":" + SynBool(proof != null && proof.visible)
            + ",\"retired\":" + SynBool(proof != null && proof.retired) + ",\"detail\":" + Quote(detail) + "}");
    }

    void BossArenaSweep(EtgMultiplayerPlugin mod)
    {
        if (arenaEnded) return;
        try
        {
            if (!arenaStarted)
            {
                arenaStarted = true;
                EmitEvent("boss_arena_start", "{\"mode\":" + Quote(arenaMode) + ",\"role\":" + Quote(role)
                    + ",\"guidFilter\":" + Quote(Env("BOSS_ARENA_GUID")) + "}");
            }
            if (PeerFile("host-arena-stop") || PeerFile("client-arena-stop"))
                throw new TimeoutException("Peer stopped before completing the arena");
            if (arenaRun == null) arenaRun = BossArenaCases(mod).GetEnumerator();
            if (arenaRun.MoveNext()) return;
            EndBossArena(arenaIncomplete ? "incomplete" : "ok", arenaIncomplete ? "Native terminal evidence incomplete" : "");
        }
        catch (TimeoutException e)
        {
            OwnFile(role + "-arena-stop", "incomplete");
            if (arenaCase != null && arenaObserved != null && arenaObserved.Count > 0)
                foreach (var body in arenaObserved)
                    ArenaResult(arenaCase + (arenaObserved.Count > 1 ? "_" + body.wire : ""),
                        arenaGuid, body, "incomplete", e.Message);
            else if (arenaCase != null) ArenaResult(arenaCase, arenaGuid, null, "incomplete", e.Message);
            EndBossArena("incomplete", e.Message);
        }
        catch (Exception e)
        {
            if (arenaCase != null) ArenaResult(arenaCase, arenaGuid, null, "failed", e.GetBaseException().Message);
            EndBossArena("failed", e.GetBaseException().Message);
            throw;
        }
    }

    void EndBossArena(string status, string detail)
    {
        StopBossArena();
        arenaEnded = true;
        EmitEvent("boss_arena_end", "{\"mode\":" + Quote(arenaMode) + ",\"role\":" + Quote(role)
            + ",\"status\":" + Quote(status) + ",\"detail\":" + Quote(detail) + "}");
        if (status != "failed") Done();
    }

    static int ArenaPlaced(PrototypeDungeonRoom room, string guid)
    {
        if (room == null || room.category != PrototypeDungeonRoom.RoomCategory.BOSS
            || room.subCategoryBoss != PrototypeDungeonRoom.RoomBossSubCategory.FLOOR_BOSS) return 0;
        int count = room.placedObjects == null ? 0 : room.placedObjects.Count(o => o != null && o.enemyBehaviourGuid == guid);
        if (room.additionalObjectLayers != null)
            foreach (var layer in room.additionalObjectLayers)
                if (layer != null && layer.placedObjects != null)
                    count += layer.placedObjects.Count(o => o != null && o.enemyBehaviourGuid == guid);
        return count;
    }

    static string ArenaPrototypeGuid(RoomHandler room)
    {
        var area = room.area;
        string guid = area.prototypeRoom == null ? null : area.prototypeRoom.GUID;
        return !String.IsNullOrEmpty(guid) ? guid : area.runtimePrototypeData == null ? null : area.runtimePrototypeData.GUID;
    }

    static PrototypeDungeonRoom ArenaResolveRoom(string guid)
    {
        var manager = GameManager.Instance.BossManager;
        if (manager == null || manager.BossFloorData == null) return null;
        var tile = GlobalDungeonData.ValidTilesets.CATACOMBGEON;
        return manager.BossFloorData.Where(e => e != null && (e.AssociatedTilesets & tile) != 0 && e.Bosses != null)
            .SelectMany(e => e.Bosses).Where(b => b != null && b.TargetRoomTable != null)
            .SelectMany(b => b.TargetRoomTable.GetCompiledList()).Where(w => w != null && ArenaPlaced(w.room, guid) > 0)
            .Select(w => w.room).OrderBy(r => r.GUID, StringComparer.Ordinal).FirstOrDefault();
    }

    IEnumerable ArenaGather(EtgMultiplayerPlugin mod, RoomHandler room)
    {
        var gm = GameManager.Instance;
        var p = gm.PrimaryPlayer;
        object gate;
        sweepDeadline = SynNow + 28;
        while ((gate = ArenaCall(mod, "GetBossAssembly", room)) == null || p.IsInputOverridden
            || p.IsFalling || p.specRigidbody == null || gm.IsPaused)
        { PickupRead("arena-gate-wait"); yield return null; }
        Vector2 at = (Vector2)Member(gate, "meeting");
        IntVector2 cell = at.ToIntVector2(VectorConversions.Floor);
        if (!IsFiniteVec(at) || !gm.Dungeon.data.CheckInBoundsAndValid(cell)
            || gm.Dungeon.data[cell].type != CellType.FLOOR || gm.Dungeon.data[cell].containsTrap)
            throw new TimeoutException("Native boss meeting point is not a safe floor cell");
        foreach (object wait in NpcBarrier("arena-meeting", SSRoomKey(room) + "|" + SSPosition(at))) yield return wait;
        // Stage at the outside meeting point only. Product boarding owns entry and ACKs.
        p.WarpToPoint(at, false, true);
        // A boarding timeout can commit phase 2 before the room-owned intro starts.
        while (p.CurrentRoom != room || (byte)Member(gate, "phase") != 2
            || (arenaMode == "catacombs" && role == "host" && (bool)Member(gate, "introPending")))
        { PickupRead("arena-boarding-wait"); yield return null; }
        foreach (object wait in NpcBarrier("arena-gather", SSRoomKey(room) + "|" + Member(gate, "token"))) yield return wait;
    }

    bool ArenaRendered(EtgMultiplayerPlugin mod, int wire, AIActor actor)
    {
        if (actor == null || !actor.gameObject.activeInHierarchy || actor.healthHaver == null
            || actor.healthHaver.IsDead) return false;
        Vector3 at = actor.transform.position;
        if (!IsFiniteVec(at) || Single.IsNaN(at.z) || Single.IsInfinity(at.z)) return false;
        if (role == "client" && arenaMode == "forge")
        {
            // TickBossChildren deliberately hides the native dragon tree. Just as
            // the Probe does, accept only this wire's valid map for this actor,
            // and only its actual body/head output, never arbitrary VFX.
            object children = ((IDictionary)Member(mod, "bossChildren"))[wire];
            if (children == null || !ReferenceEquals(Member(children, "actor"), actor)
                || !(bool)Member(children, "valid")) return false;
            object head = Member(children, "dragunHead");
            foreach (object part in ((IDictionary)Member(children, "parts")).Values)
            {
                var source = Member(part, "source") as tk2dBaseSprite;
                if (source == null || (!ReferenceEquals(part, head) && source != actor.sprite)) continue;
                var view = Member(part, "sprite") as tk2dBaseSprite;
                if (view != null && view.spriteId >= 0 && view.isActiveAndEnabled
                    && view.renderer != null && view.renderer.enabled) return true;
            }
            return false;
        }
        return actor.GetComponentsInChildren<tk2dBaseSprite>(true).Any(s => s != null && s.spriteId >= 0
            && s.gameObject.activeInHierarchy && s.renderer != null && s.renderer.enabled
            && s.GetComponentInParent<AIActor>() == actor);
    }

    bool ArenaBindingCurrent(IDictionary states, ArenaEvidence e, int floor)
    {
        if (e.actor == null || e.root == null || Floor() != floor) return false;
        object state = states[e.wire];
        if (!ReferenceEquals(state, e.state) || (int)Member(state, "floor") != floor
            || (ushort)Member(state, "wireId") != e.wire || !ReferenceEquals(Member(state, "actor"), e.actor)
            || (string)Member(state, "guid") != e.resource) return false;
        var replica = Member(state, "replica") as Component;
        return role == "client" ? replica != null && ReferenceEquals(replica.gameObject, e.root)
            : ReferenceEquals(e.actor.gameObject, e.root);
    }

    List<ArenaEvidence> ArenaBindings(IDictionary states, string guid, AIActor exact, int floor)
    {
        var found = new List<ArenaEvidence>();
        foreach (DictionaryEntry row in states)
        {
            object state = row.Value;
            var actor = Member(state, "actor") as AIActor;
            string resource = (string)Member(state, "guid");
            if (actor == null || resource == null || (int)Member(state, "floor") != floor
                || (ushort)Member(state, "wireId") != (int)row.Key || (exact != null && !ReferenceEquals(actor, exact))) continue;
            var replica = Member(state, "replica") as Component;
            bool matchesReplica = replica != null && (replica.transform == actor.transform
                || actor.transform.IsChildOf(replica.transform));
            if (matchesReplica != (role == "client")) continue;
            GameObject root = matchesReplica ? replica.gameObject : actor.gameObject;
            if (root == null) continue;
            var dragon = guid == ArenaAdvanced ? actor.GetComponent<DraGunController>() : null;
            bool identity = guid == ArenaPillars ? actor.GetComponent<BossStatueController>() != null
                && (resource == "etgm-statue:AK47" || resource == "etgm-statue:Shotgun"
                    || resource == "etgm-statue:Uzi" || resource == "etgm-statue:DesertEagle")
                : guid == ArenaAdvanced ? resource == "etgm-dragun-advanced" && dragon != null && dragon.isAdvanced
                : resource == guid && actor.EnemyGuid == guid;
            if (identity) found.Add(new ArenaEvidence { actor = actor, root = root, state = state,
                wire = (int)row.Key, resource = resource });
        }
        return found.OrderBy(e => e.wire).ToList();
    }

    IEnumerable ArenaObserve(IDictionary states, string guid, AIActor exact, List<ArenaEvidence> proof, RoomHandler expected = null)
    {
        sweepDeadline = SynNow + (guid == ArenaRogue ? 70 : 50);
        arenaCase = "boss_" + guid; arenaGuid = guid;
        arenaObserved = proof;
        int count = guid == ArenaPillars ? 4 : 1, floor = Floor();
        string manifest;
        // Publish wire identity independently of intro/dialogue visibility. In particular
        // Pilot binds wire zero while the ship is hidden, before either conversation.
        for (;;)
        {
            var rows = ArenaBindings(states, guid, exact, floor);
            if (rows.Count == count && rows.Select(e => e.resource).Distinct().Count() == count)
            {
                manifest = String.Join(",", rows.Select(e => e.wire + ":" + e.resource).ToArray());
                proof.AddRange(rows);
                break;
            }
            PickupRead("arena-bind-" + guid);
            yield return null;
        }
        foreach (object wait in NpcBarrier("arena-wires-" + guid, manifest)) yield return wait;
        var gm = GameManager.Instance;
        var mod = EtgMultiplayerPlugin.Instance;
        // Later Lich bodies are preloaded. Entering their room precedes the
        // real intro by several seconds; neither is a combat-ready witness.
        SpecificIntroDoer intro = role == "host" && expected != null
            ? proof[0].actor.GetComponent<SpecificIntroDoer>() : null;
        while ((expected != null && gm.PrimaryPlayer.CurrentRoom != expected)
            || (intro != null && !intro.IsIntroFinished)
            || (guid == ArenaRogue && role == "host" && arenaPilot.HegemonyShip.gameObject.activeSelf)
            || !proof.All(e => ArenaBindingCurrent(states, e, floor) && ArenaRendered(mod, e.wire, e.actor)
                && (expected == null || e.actor.ParentRoom == expected
                || (role == "client" && e.actor.ParentRoom == null)))
            || (role == "host" && expected != null && GameManager.IsBossIntro))
        {
            PickupRead("arena-visible-" + guid);
            yield return null;
        }
        foreach (object wait in NpcBarrier("arena-visible-" + guid, manifest)) yield return wait;
        // The independent probe polls at 10 Hz on its own frame boundary.
        const int lastSample = 6;
        for (int sample = 0; sample <= lastSample; sample++)
        {
            foreach (var e in proof)
            {
                if (!ArenaBindingCurrent(states, e, floor)
                    || (expected != null && (gm.PrimaryPlayer.CurrentRoom != expected
                        || (e.actor.ParentRoom != expected && (role == "host" || e.actor.ParentRoom != null))))
                    || !ArenaRendered(mod, e.wire, e.actor) || (exact != null && !MarineGuards(exact)))
                    throw new TimeoutException("Same bound instance was not visible at sample " + sample);
                e.visible = true;
                if (sample > 0) e.samples++;
            }
            if (sample == lastSample) break;
            double next = SynNow + .1;
            while (SynNow < next) yield return null;
        }
        foreach (object wait in NpcBarrier("arena-sampled-" + guid, manifest)) yield return wait;
    }

    void ArenaReportGroup(string guid, List<ArenaEvidence> proof)
    {
        const string incomplete = "Native wire removal, room unregister or original root/actor destruction not observed";
        foreach (var e in proof)
        {
            bool ok = e.retired;
            arenaIncomplete |= !ok;
            ArenaResult("boss_" + guid + (proof.Count > 1 ? "_" + e.wire : ""), guid, e, ok ? "ok" : "incomplete", ok ? "" : incomplete);
        }
        if (ReferenceEquals(arenaObserved, proof)) arenaObserved = null;
        arenaCase = null;
    }

    static AIActor SpawnGuardedBoss(EtgMultiplayerPlugin mod, IDictionary states, AIActor prefab,
        string guid, RoomHandler room, IntVector2 cell, Vector2 peerAt, ref IntVector2 size, out string detail)
    {
        detail = "GUARD_PREFAB_UNAVAILABLE";
        var dummy = prefab as AIActorDummy;
        var real = dummy == null ? prefab.gameObject : dummy.realPrefab;
        if (real == null) return null;
        var stage = new GameObject("EtgLabGuardedBossStage");
        stage.SetActive(false);
        AIActor a = null;
        bool released = false, success = false;
        try
        {
            // Activate this exact copy. A second Instantiate copies serialized fields,
            // not the AIActor.PreventAutoKillOnBossDeath runtime property.
            var root = UnityEngine.Object.Instantiate(real, stage.transform, false) as GameObject;
            a = root == null ? null : root.GetComponent<AIActor>();
            if (a == null || root.activeInHierarchy || !String.Equals(a.EnemyGuid, guid, StringComparison.OrdinalIgnoreCase)
                || root.GetComponent<SpeculativeRigidbody>() == null || root.GetComponent<HealthHaver>() == null) return null;
            var brains = root.GetComponentsInChildren<BehaviorSpeculator>(true);
            if (guid == EnemyMarine && brains.Length == 0) return null;
            a.PreventAutoKillOnBossDeath = true;
            foreach (var x in brains) x.enabled = false;
            foreach (var x in root.GetComponentsInChildren<GenericIntroDoer>(true)) x.enabled = false;
            foreach (var x in root.GetComponentsInChildren<SpecificIntroDoer>(true)) x.enabled = false;
            foreach (var b in root.GetComponentsInChildren<SpeculativeRigidbody>(true))
            { b.CollideWithOthers = false; b.CollideWithTileMap = false; }
            // Model-only fixtures: no Past/fog, helicopter crash or Punchout callbacks.
            foreach (var x in root.GetComponentsInChildren<BossFinalMarineDeathController>(true)) x.enabled = false;
            foreach (var x in root.GetComponentsInChildren<BossFinalMarineLavaController>(true)) x.enabled = false;
            foreach (var x in root.GetComponentsInChildren<HelicopterDeathController>(true)) x.enabled = false;
            foreach (var x in root.GetComponentsInChildren<MetalGearRatDeathController>(true)) x.enabled = false;
            detail = "GUARD_STAGING_UNAVAILABLE";
            root.transform.position = cell.ToVector3(0f);
            root.transform.rotation = Quaternion.identity;
            root.SetActive(true);
            if (root.activeInHierarchy || !MarineGuards(a)) return null;
            detail = "GUARD_ACTIVATION_FAILED";
            root.transform.SetParent(null, true);
            released = true;
            if (!root.activeInHierarchy || !MarineGuards(a) || a.healthHaver == null || a.healthHaver.IsDead) return null;

            // Ground can be generated (Rat). Align the union of real colliders, not ManualOffset.
            var body = a.specRigidbody;
            body.Initialize();
            detail = "GUARD_COLLIDER_UNAVAILABLE";
            var bounds = new[] { body.GroundPixelCollider ?? body.PrimaryPixelCollider, body.PrimaryPixelCollider };
            if (bounds.Any(c => c == null || c.Width <= 0 || c.Height <= 0 || !IsFiniteVec(c.UnitBottomLeft))) return null;
            Vector2 lower = Vector2.Min(bounds[0].UnitBottomLeft, bounds[1].UnitBottomLeft);
            Vector2 upper = Vector2.Max(bounds[0].UnitBottomLeft + bounds[0].UnitDimensions,
                bounds[1].UnitBottomLeft + bounds[1].UnitDimensions);
            if (!IsFiniteVec(upper)) return null;
            var measured = (upper - lower).ToIntVector2(VectorConversions.Ceil);
            if (measured.x > size.x || measured.y > size.y)
            {
                // Never clip the live shape to catalog size. Recheck the whole larger rectangle.
                size = new IntVector2(Math.Max(size.x, measured.x), Math.Max(size.y, measured.y));
                detail = "GUARD_NO_SAFE_LIVE_CELL";
                string scan;
                var fit = FindSafeEnemyCell(room, GameManager.Instance.PrimaryPlayer.CenterPosition, peerAt, size, true, out scan);
                if (!fit.HasValue) return null;
                cell = fit.Value;
            }
            Vector2 start = cell.ToVector2(), end = (cell + size).ToVector2();
            root.transform.position += (Vector3)(start - lower);
            body.Reinitialize();
            detail = "GUARD_FOOTPRINT_EXCEEDED";
            if (bounds.Any(c => !IsFiniteVec(c.UnitBottomLeft) || !IsFiniteVec(c.UnitDimensions)
                || c.UnitBottomLeft.x < start.x - .01f || c.UnitBottomLeft.y < start.y - .01f
                || c.UnitBottomLeft.x + c.UnitDimensions.x > end.x + .01f
                || c.UnitBottomLeft.y + c.UnitDimensions.y > end.y + .01f)) return null;

            // No generic intro/configurable subscriptions and no auto-engagement.
            var visibility = root.GetComponent<ObjectVisibilityManager>();
            if (visibility != null) visibility.Initialize(room, false);
            a.ConfigureOnPlacement(room);
            detail = "GUARD_PLACEMENT_FAILED";
            if (a.ParentRoom != room || !MarineGuards(a)) return null;
            detail = "";
            success = true;
            return a;
        }
        finally
        {
            UnityEngine.Object.Destroy(stage);
            if (released && !success && a != null)
            {
                bool silent;
                RetireEnemyFixture(mod, states, room, a, guid, -1, out silent);
            }
        }
    }

    IEnumerable ArenaLarge(EtgMultiplayerPlugin mod, IDictionary states, string guid)
    {
        var gm = GameManager.Instance;
        var dungeon = gm.Dungeon;
        var room = dungeon.data.Entrance;
        var p = gm.PrimaryPlayer;
        Vector2 hostAt, peerAt;
        bool host = role == "host", silent = false;
        Action restore = null;
        AIActor spawn = null;
        var proof = new List<ArenaEvidence>();
        var before = EnemyResidue(dungeon, room);
        arenaCase = "boss_" + guid; arenaGuid = guid;
        if (arenaAssignments != 1 || arenaError != null || room.area.dimensions != new IntVector2(40, 30)
            || ArenaPrototypeGuid(room) != ArenaRoomGuid || p.CurrentRoom != room || room.IsSealed
            || !EnemyCorner(dungeon, room, out hostAt, out peerAt))
            throw new TimeoutException("No verified empty 40x30 entrance and safe observation cells");
        try
        {
            if (!EnemyPark(p, dungeon, room, host ? hostAt : peerAt, out restore))
                throw new TimeoutException("Could not park the arena observer");
            yield return null;
            if (!EnemyParked(p, dungeon, room, host ? hostAt : peerAt)) throw new TimeoutException("Arena observer did not settle");
            sweepDeadline = SynNow + 12;
            foreach (object wait in NpcBarrier("arena-parked-" + guid, SSPosition(hostAt) + "|" + SSPosition(peerAt))) yield return wait;
            if (host)
            {
                AIActor prefab = EnemyDatabase.GetOrLoadByGuid(guid);
                if (prefab == null) throw new TimeoutException("No authored prefab for " + guid);
                bool zero; string source, scan;
                var c = EnemyFixtureClearance(prefab, guid, EnemyProtectedBossSize(guid), out zero, out source);
                if (c.x < 1 || c.y < 1) throw new TimeoutException("FOOTPRINT_UNVERIFIED: " + source);
                IntVector2? cell = FindSafeEnemyCell(room, p.CenterPosition, peerAt, c, true, out scan);
                if (!cell.HasValue) throw new TimeoutException("NO_SAFE_CELL");
                string reason;
                spawn = SpawnGuardedBoss(mod, states, prefab, guid, room, cell.Value, peerAt, ref c, out reason);
                if (spawn == null) throw new TimeoutException(reason);
            }
            foreach (object wait in ArenaObserve(states, guid, spawn, proof)) yield return wait;
            if (host)
            {
                if (!MarineGuards(spawn)) throw new InvalidOperationException("Guard escaped before retirement");
                RetireEnemyFixture(mod, states, room, spawn, guid, proof[0].wire, out silent);
                if (!silent) throw new InvalidOperationException("No Group A silent-retire mark");
            }
            sweepDeadline = SynNow + 8;
            foreach (object wait in ArenaRetired(states, room, proof)) yield return wait;
            yield return null;
            if (gm.Dungeon != dungeon || p.CurrentRoom != room || room.IsSealed
                || EnemyResidue(dungeon, room).Keys.Any(k => !before.ContainsKey(k)))
                throw new InvalidOperationException("New arena residual objects or room changed");
            foreach (object wait in NpcBarrier("arena-retired-" + guid, "verified")) yield return wait;
            ArenaReportGroup(guid, proof);
        }
        finally
        {
            if (host && spawn != null && !silent) RetireEnemyFixture(mod, states, room, spawn, guid,
                proof.Count == 1 ? proof[0].wire : -1, out silent);
            if (restore != null) restore();
        }
    }

    IEnumerable ArenaRetired(IDictionary states, RoomHandler room, List<ArenaEvidence> proof)
    {
        int floor = Floor();
        var dungeon = GameManager.Instance.Dungeon;
        while (proof.Any(e => !e.retired))
        {
            if (Floor() != floor || GameManager.Instance.Dungeon != dungeon || !dungeon.data.rooms.Contains(room))
                throw new TimeoutException("Floor changed instead of proving retirement");
            foreach (var e in proof)
                e.retired = !states.Contains(e.wire) && EnemyRoomUnregistered(room, e.actor)
                    && !ReferenceEquals(e.root, null) && e.root == null && e.actor == null;
            if (proof.Any(e => !e.retired))
            {
                // Preserve real bind and sample evidence on a native terminal timeout.
                if (arenaMode != "large_arena" && SynNow >= sweepDeadline) yield break;
                PickupRead("arena-retire-wait");
                yield return null;
            }
        }
    }

    static bool ArenaLoaded(Component c)
    { return c != null && c.gameObject.scene.IsValid() && c.gameObject.scene.isLoaded; }

    static RoomHandler ArenaActorRoom(AIActor actor)
    {
        var dungeon = GameManager.Instance.Dungeon;
        if (!ArenaLoaded(actor) || dungeon == null || dungeon.data == null) return null;
        if (actor.ParentRoom != null && dungeon.data.rooms.Contains(actor.ParentRoom)) return actor.ParentRoom;
        Vector2 at = actor.transform.position;
        if (!IsFiniteVec(at)) return null;
        var q = at.ToIntVector2(VectorConversions.Floor);
        if (!dungeon.data.CheckInBoundsAndValid(q)) return null;
        // The layout owns the real room even while a delayed actor has not copied ParentRoom.
        return dungeon.data.GetAbsoluteRoomFromPosition(q);
    }

    RoomHandler ArenaBoundRoom(IDictionary states, string guid)
    {
        var rows = ArenaBindings(states, guid, null, Floor());
        if (rows.Count != (guid == ArenaPillars ? 4 : 1)
            || rows.Select(e => e.resource).Distinct().Count() != rows.Count) return null;
        RoomHandler room = ArenaActorRoom(rows[0].actor);
        return room != null && rows.All(e => ArenaActorRoom(e.actor) == room) ? room : null;
    }

    static DraGunRoomPlaceable ArenaForgePlaceable(RoomHandler room, bool nativeReady)
    {
        var dungeon = GameManager.Instance.Dungeon;
        var actual = Resources.FindObjectsOfTypeAll<DraGunRoomPlaceable>().Where(c => ArenaLoaded(c)
            && (ReferenceEquals(Member(c, "m_room"), room)
                || (Member(c, "m_room") == null
                    && dungeon.data.GetAbsoluteRoomFromPosition(c.transform.position.IntXY(VectorConversions.Floor)) == room)))
            .Take(2).ToArray();
        if (actual.Length != 1) return null;
        if (!nativeReady) return actual[0];
        // The real intro/death index [0] in this active native lookup. An
        // authored but inactive prefab or a dummy without the bridge is not enough.
        var registered = room.GetComponentsAbsoluteInRoom<DraGunRoomPlaceable>();
        var bridge = Member(actual[0], "m_deathBridge") as MovingPlatform;
        return registered.Count == 1 && ReferenceEquals(registered[0], actual[0])
            && ReferenceEquals(Member(actual[0], "m_room"), room)
            && bridge != null && bridge.specRigidbody != null && bridge.spriteAnimator != null ? actual[0] : null;
    }

    bool ArenaLichLink(IDictionary states, ArenaEvidence source, RoomHandler nextRoom, bool second)
    {
        // The next body can still be inactive. Its own LateStart is required only
        // when it becomes the outgoing phase, not when the first room opens.
        var next = ArenaBindings(states, second ? ArenaInfinilich : ArenaMegalich, null, Floor()).SingleOrDefault();
        if (next == null || ArenaActorRoom(next.actor) != nextRoom || source.actor == null) return false;
        if (second)
        {
            var mega = source.actor.GetComponent<MegalichDeathController>();
            var infini = next.actor.GetComponent<InfinilichDeathController>();
            return mega != null && infini != null && ReferenceEquals(Member(mega, "m_infinilich"), infini);
        }
        var lich = source.actor.GetComponent<LichDeathController>();
        var target = next.actor.GetComponent<MegalichDeathController>();
        return lich != null && target != null && ReferenceEquals(Member(lich, "m_megalich"), target);
    }

    PilotPastController arenaPilot;
    double arenaNextPress;
    TalkDoerLite arenaSpeaker;
    bool arenaRelease, arenaPilotAutoTalk;

    void ArenaPilotInput(ulong tick, float dt)
    {
        if (arenaPilot == null || !GameManager.HasInstance) return;
        var p = GameManager.Instance.PrimaryPlayer;
        if (p == null || p.CurrentRoom == null || p.CurrentRoom.GetRoomName() != "Pilot_End_Room") return;
        var input = BraveInput.GetInstanceForPlayer(p.PlayerIDX);
        if (input == null || input.ActiveActions == null) return;
        if (arenaRelease)
        {
            input.ActiveActions.MenuSelectAction.CommitWithState(false, tick, dt);
            arenaRelease = false;
            return;
        }
        if (!arenaPilotAutoTalk) return;
        var talker = arenaPilot.FriendTalker != null && arenaPilot.FriendTalker.IsTalking ? arenaPilot.FriendTalker
            : arenaPilot.HegemonyShip != null && arenaPilot.HegemonyShip.IsTalking ? arenaPilot.HegemonyShip : null;
        if (talker != arenaSpeaker)
        {
            arenaSpeaker = talker;
            // Let the ship's authored clamp animation start before accepting dialogue.
            arenaNextPress = SynNow + (talker == arenaPilot.HegemonyShip ? 1.2 : .25);
        }
        if (talker != null && SynNow >= arenaNextPress)
        {
            // Advance an already-running native conversation, never force an intro or renderer.
            input.ActiveActions.MenuSelectAction.CommitWithState(true, tick, dt);
            arenaRelease = true;
            arenaNextPress = SynNow + .35;
        }
    }

    IEnumerable ArenaDamage(IDictionary states, string guid, RoomHandler room, List<ArenaEvidence> entries)
    {
        // Controlled fixture stimulus, never proof. Let real damage gates, statue
        // transformations, death callbacks, replication and room cleanup run.
        foreach (var e in entries)
        {
            AIActor actor = e.actor;
            if (actor == null || e.samples < 5 || !e.visible)
                throw new TimeoutException("No sampled target for " + e.resource);
            var statue = actor.GetComponent<BossStatueController>();
            HealthHaver health = actor.healthHaver;
            while (actor != null && health != null && !health.IsDead)
            {
                if (GameManager.Instance.PrimaryPlayer.CurrentRoom != room || actor.ParentRoom != room
                    || !states.Contains(e.wire) || !ReferenceEquals(Member(states[e.wire], "actor"), actor)
                    || (string)Member(states[e.wire], "guid") != e.resource)
                    throw new TimeoutException("Lost sampled actor before native damage: " + e.resource);
                if (!GameManager.IsBossIntro && !GameManager.Instance.IsPaused && health.IsVulnerable
                    && !health.PreventAllDamage && (statue == null || !statue.IsTransforming)
                    && (health.CanCurrentlyBeKilled || (guid == ArenaDragun && !actor.GetComponent<DraGunController>().IsNearDeath)))
                {
                    float before = health.GetCurrentHealth();
                    health.ApplyDamage(2f * (before + health.Armor + 1f), Vector2.right,
                        "ETG Lab native phase", CoreDamageTypes.None, DamageCategory.Normal, false, null, true);
                    if (health == null || health.IsDead) break;
                    if (health.GetCurrentHealth() >= before)
                        throw new TimeoutException("Native damage not accepted: " + e.resource);
                }
                PickupRead("arena-vulnerable-" + guid);
                yield return null;
            }
            if (guid == ArenaInfinilich)
                foreach (object wait in ArenaClockhair(actor)) yield return wait;
            // A statue's OnPreDeath levels up all survivors synchronously.
            yield return null;
        }
    }

    IEnumerable ArenaClockhair(AIActor actor)
    {
        // InfinilichDeathController waits for actual aim + hold + release before
        // DeathAnimationComplete. Drive game input only; never edit its target/timer.
        ClockhairController clock;
        while ((clock = UnityEngine.Object.FindObjectOfType<ClockhairController>()) == null)
        { PickupRead("arena-clockhair-spawn"); yield return null; }
        var input = BraveInput.GetInstanceForPlayer(GameManager.Instance.PrimaryPlayer.PlayerIDX);
        var axes = AccessTools.Method(typeof(InControl.TwoAxisInputControl), "UpdateWithAxes");
        if (input == null || input.ActiveActions == null || axes == null || input.IsKeyboardAndMouse())
            throw new TimeoutException("Native clockhair requires the lab's controller input route");
        var actions = input.ActiveActions;
        Vector2 stick = Vector2.zero;
        bool hold = false, released = false;
        Action<ulong, float> drive = delegate(ulong tick, float dt)
        {
            axes.Invoke(actions.Aim, new object[] { stick.x, stick.y, tick, dt });
            actions.InteractAction.CommitWithState(hold, tick, dt);
            if (!hold) released = true;
        };
        InControl.InputManager.OnUpdate += drive;
        try
        {
            float held = 0f;
            while (actor != null && clock != null && held < 4.3f)
            {
                PickupRead("arena-clockhair-hold");
                // Negative speed is set by the native CheckTarget success branch.
                bool onTarget = (float)Member(clock, "m_motionType") < 0f;
                Vector2 delta = actor.CenterPosition + new Vector2(.375f, -1.5f) - (Vector2)clock.transform.position;
                stick = onTarget ? Vector2.zero : Vector2.ClampMagnitude(delta * 3f, 1f);
                hold = onTarget;
                held = hold ? held + BraveTime.DeltaTime : 0f;
                yield return null;
            }
            stick = Vector2.zero;
            hold = released = false;
            while (!released) { PickupRead("arena-clockhair-release"); yield return null; }
        }
        finally { InControl.InputManager.OnUpdate -= drive; }
    }

    IEnumerable BossArenaCases(EtgMultiplayerPlugin mod)
    {
        bool host = role == "host";
        string[] allowed = arenaMode == "large_arena" ? new[] { ArenaHelicopter, EnemyMetalGearRat }
            : arenaMode == "catacombs" ? new[] { ArenaDemonWall, ArenaPillars }
            : arenaMode == "forge" ? new[] { ArenaDragun, ArenaAdvanced }
            : arenaMode == "bullethell" ? new[] { ArenaLich, ArenaMegalich, ArenaInfinilich }
            : new[] { ArenaRogue };
        string raw = Env("BOSS_ARENA_GUID");
        string[] requested = String.IsNullOrEmpty(raw) ? (arenaMode == "catacombs" ? new[] { ArenaDemonWall } : allowed)
            : raw.Split(',').Select(s => s.Trim().ToLowerInvariant()).ToArray();
        if (requested.Any(g => !allowed.Contains(g)) || requested.Distinct().Count() != requested.Length
            || (arenaMode == "catacombs" && requested.Length != 1))
            throw new TimeoutException("Bad boss GUID selection; catacombs requires one native room per run");
        foreach (object wait in ArenaAwaitFloor(mod, "tt_castle", "f1")) yield return wait;
        foreach (object wait in NpcBarrier("arena-plan", arenaMode + "|" + String.Join(",", requested))) yield return wait;
        var states = (IDictionary)Member(mod, "enemyStates");
        if (arenaMode == "large_arena")
        {
            foreach (string guid in requested)
                foreach (object wait in ArenaLarge(mod, states, guid)) yield return wait;
            yield break;
        }

        var gm = GameManager.Instance;
        string scene = arenaMode == "catacombs" ? "tt_catacombs" : arenaMode == "forge" ? "tt_forge"
            : arenaMode == "bullethell" ? "tt_bullethell" : "fs_pilot";
        string pin = null;
        if (arenaMode == "catacombs")
        {
            arenaPin = ArenaResolveRoom(requested[0]);
            if (arenaPin == null) throw new TimeoutException("No authored Catacombs FLOOR_BOSS prototype for selected GUID");
            pin = arenaPin.GUID;
            if (String.IsNullOrEmpty(pin)) throw new TimeoutException("Boss prototype GUID missing");
            foreach (object wait in NpcBarrier("arena-native-pin", pin)) yield return wait;
        }
        if (host)
        {
            if (gm.GetLevelDefinitionFromName(scene) == null) throw new TimeoutException("Native destination unavailable: " + scene);
            gm.LoadCustomLevel(scene);
        }
        foreach (object wait in ArenaAwaitFloor(mod, scene, "destination")) yield return wait;
        var rooms = gm.Dungeon.data.rooms;
        sweepDeadline = SynNow + 25;
        RoomHandler room = null, phase2 = null, phase3 = null;
        if (arenaMode == "past_pilot")
        {
            while (gm.PrimaryPlayer.CurrentRoom == null || gm.PrimaryPlayer.CurrentRoom.GetRoomName() != "Pilot_End_Room")
            { PickupRead("arena-pilot-room"); yield return null; }
            room = gm.PrimaryPlayer.CurrentRoom;
            // PastSceneStartPrefix suppresses the client director and disables its talkers.
            // Only the host needs dialogue input; the client can proceed to the wire barrier.
            if (host)
            {
                while ((arenaPilot = Resources.FindObjectsOfTypeAll<PilotPastController>().FirstOrDefault(c => ArenaLoaded(c)
                    && c.isActiveAndEnabled && c.FriendTalker != null && c.HegemonyShip != null)) == null)
                { PickupRead("arena-pilot-controller"); yield return null; }
                arenaPilotAutoTalk = true;
                InControl.InputManager.OnUpdate += ArenaPilotInput;
            }
        }
        else
        {
            // More than one FLOOR_BOSS can exist. Use the host's actual bound actor
            // (including inactive scene objects) and the same imported room on the peer.
            string first = arenaMode == "catacombs" ? requested[0] : allowed[0];
            string location;
            if (host)
            {
                while ((room = ArenaBoundRoom(states, first)) == null)
                { PickupRead("arena-host-room-" + first); yield return null; }
                if (pin != null && arenaPinWrites == 0)
                    throw new TimeoutException("Host never selected the pinned catacombs room");
                OwnFile("arena-native-room", SSRoomKey(room));
            }
            else
            {
                // The imported layout does not run BossManager.SelectBossRoom.
                while ((location = PickupRead("arena-native-room")) == null) yield return null;
                room = rooms.SingleOrDefault(r => r != null && r.area != null && SSRoomKey(r) == location);
            }
            if (room == null || !rooms.Contains(room) || room.area.dimensions.x < 1 || room.area.dimensions.y < 1
                || room.area.PrototypeRoomCategory != PrototypeDungeonRoom.RoomCategory.BOSS
                || room.area.PrototypeRoomBossSubcategory != PrototypeDungeonRoom.RoomBossSubCategory.FLOOR_BOSS)
                throw new TimeoutException("Bound native FLOOR_BOSS room not found: " + first);
            string localPrototype = ArenaPrototypeGuid(room);
            if (pin != null && (host || !String.IsNullOrEmpty(localPrototype))
                && !String.Equals(localPrototype, pin, StringComparison.OrdinalIgnoreCase))
                throw new TimeoutException("Bound native FLOOR_BOSS prototype disagrees with pin: " + first);
            // Imported clients may not retain the prototype asset/GUID. The
            // exact layout receipt and host-proven room coordinates still must agree.
            foreach (object wait in NpcBarrier("arena-room", SSRoomKey(room) + "|" + room.GetRoomName()
                + "|" + room.area.dimensions.x + "|" + room.area.dimensions.y + "|" + (pin ?? ""))) yield return wait;
            ClearArenaPin();
            if (arenaMode == "bullethell")
            {
                // Native death coroutines use these exact names. LateStart links
                // controllers even while their next-room GameObjects are inactive.
                if (host)
                {
                    while ((phase2 = ArenaBoundRoom(states, ArenaMegalich)) == null
                        || (phase3 = ArenaBoundRoom(states, ArenaInfinilich)) == null)
                    { PickupRead("arena-lich-phase-room-anchors"); yield return null; }
                    // The authored death scripts use exact names. A conflicting
                    // anchor is evidence of a wrong layout, not permission to rename.
                    if (phase2.GetRoomName() != "LichRoom02" || phase3.GetRoomName() != "LichRoom03")
                        throw new TimeoutException("Native Lich phase actor rooms do not match the authored transition");
                    OwnFile("arena-lich-host-rooms", SSRoomKey(phase2) + ";" + SSRoomKey(phase3));
                }
                else
                {
                    while ((location = PickupRead("arena-lich-host-rooms")) == null) yield return null;
                    var keys = location.Split(';');
                    if (keys.Length != 2) throw new TimeoutException("Invalid Lich phase room receipt");
                    phase2 = rooms.SingleOrDefault(r => r != null && SSRoomKey(r) == keys[0] && r.GetRoomName() == "LichRoom02");
                    phase3 = rooms.SingleOrDefault(r => r != null && SSRoomKey(r) == keys[1] && r.GetRoomName() == "LichRoom03");
                }
                if (phase2 == null || phase3 == null || phase2 == room || phase3 == room || phase2 == phase3)
                    throw new TimeoutException("Native LichRoom02/03 missing or aliased");
                foreach (object wait in NpcBarrier("arena-lich-rooms", SSRoomKey(phase2) + "|" + SSRoomKey(phase3))) yield return wait;
            }
            // Lookup before gathering would require the placeable to exist before
            // room activation. Preserve its authored identity if it already exists.
            var authored = arenaMode == "forge" ? ArenaForgePlaceable(room, false) : null;
            foreach (object wait in ArenaGather(mod, room)) yield return wait;
            if (arenaMode == "forge")
            {
                sweepDeadline = SynNow + 25;
                DraGunRoomPlaceable live;
                while ((live = ArenaForgePlaceable(room, true)) == null)
                { PickupRead("arena-forge-native-start-and-bridge"); yield return null; }
                if (authored != null && !ReferenceEquals(authored, live))
                    throw new TimeoutException("Native Forge placeable changed during boarding");
                foreach (object wait in NpcBarrier("arena-forge-room", SSRoomKey(room))) yield return wait;
            }
        }

        string[] phases = arenaMode == "catacombs" ? requested : allowed;
        if (arenaMode == "forge" || arenaMode == "bullethell")
        {
            // A requested later phase still needs earlier native observations to authorize transition.
            phases = phases.Take(Array.IndexOf(phases, phases.Last(g => requested.Contains(g))) + 1).ToArray();
        }
        List<ArenaEvidence> old = null;
        RoomHandler oldRoom = null;
        string oldGuid = null;
        foreach (string guid in phases)
        {
            var entries = new List<ArenaEvidence>();
            RoomHandler current = guid == ArenaMegalich ? phase2 : guid == ArenaInfinilich ? phase3 : room;
            foreach (object wait in ArenaObserve(states, guid, null, entries, current)) yield return wait;
            if (guid == ArenaRogue) arenaPilotAutoTalk = false;
            if (old != null)
            {
                sweepDeadline = SynNow + 18;
                foreach (object wait in ArenaRetired(states, oldRoom, old)) yield return wait;
                ArenaReportGroup(oldGuid, old);
                arenaCase = "boss_" + guid; arenaGuid = guid;
            }
            bool more = guid != phases[phases.Length - 1];
            oldRoom = current;
            sweepDeadline = SynNow + 50;
            if (guid == ArenaLich || guid == ArenaMegalich)
            {
                bool second = guid == ArenaMegalich;
                RoomHandler next = second ? phase3 : phase2;
                while (host && !ArenaLichLink(states, entries[0], next, second))
                { PickupRead("arena-lich-native-link-" + guid); yield return null; }
                foreach (object wait in NpcBarrier("arena-lich-link-" + guid, SSRoomKey(next))) yield return wait;
            }
            if (host && guid == ArenaDragun && more)
            {
                var dragun = entries[0].actor.GetComponent<DraGunController>();
                while (dragun != null && (!dragun.HasDoneIntro || !entries[0].actor.HasBeenEngaged || GameManager.IsBossIntro))
                { PickupRead("arena-dragun-engage"); yield return null; }
                var p = gm.PrimaryPlayer;
                var baby = PickupObjectDatabase.Instance.Objects.OfType<PlayerOrbitalItem>()
                    .Where(x => x.OrbitalPrefab != null
                        && x.OrbitalPrefab.SpecialID == PlayerOrbital.SpecialOrbitalIdentifier.BABY_DRAGUN
                        && x.OrbitalPrefab.GetComponent<BabyDragunController>() != null)
                    .OrderBy(x => x.PickupObjectId).FirstOrDefault();
                if (dragun == null || baby == null || p.CurrentRoom != room || p.HasPassiveItem(baby.PickupObjectId))
                    throw new TimeoutException("Native Baby Dragun conversion prerequisites unavailable");
                p.AcquirePassiveItemPrefabDirectly(baby);
                sweepDeadline = SynNow + 20;
                while (dragun != null && !dragun.HasConvertedBaby)
                { PickupRead("arena-baby-conversion"); yield return null; }
                if (dragun == null || !dragun.HasConvertedBaby || !dragun.MaybeConvertToGold())
                    throw new TimeoutException("Native DraGun gold conversion was not accepted");
            }
            else if (host)
                foreach (object wait in ArenaDamage(states, guid, current, entries)) yield return wait;

            foreach (object wait in NpcBarrier("arena-transition-" + guid, "native")) yield return wait;
            if (!more)
            {
                sweepDeadline = SynNow + 32;
                foreach (object wait in ArenaRetired(states, current, entries)) yield return wait;
                ArenaReportGroup(guid, entries);
                yield break;
            }
            old = entries; oldGuid = guid;
        }
    }

    IEnumerator shopRun;
    string shopCase, shopPhase;

    void StopShop()
    {
        IDisposable run = shopRun as IDisposable;
        shopRun = null;
        if (run != null) run.Dispose();
        Release();
    }

    void ShopEnd(string status, string detail)
    {
        if (shopCase == null) return;
        EmitEvent("shop_case_end", "{\"caseId\":" + Quote(shopCase)
            + ",\"status\":" + Quote(status) + ",\"detail\":" + Quote(detail) + "}");
        shopCase = null;
    }

    void ShopSweep(EtgMultiplayerPlugin mod, PlayerController player)
    {
        try
        {
            if (PeerFile("host-shop-stop") || PeerFile("client-shop-stop"))
                throw new TimeoutException("Peer stopped before terminal shop evidence");
            if (shopRun == null) shopRun = ShopCases(mod, player).GetEnumerator();
            else if (SynNow > sweepDeadline) throw new TimeoutException("Shop deadline: " + (shopCase ?? "setup/restore") + "/" + shopPhase);
            if (!shopRun.MoveNext()) { StopShop(); Done(); }
        }
        catch (TimeoutException e)
        {
            StopShop(); ShopEnd("incomplete", e.Message);
            OwnFile(role + "-shop-stop", "incomplete");
            throw; // A setup failure has no open case. Preserve the reason, never signal scenario_done.
        }
        catch (Exception e)
        {
            StopShop(); ShopEnd("failed", e.GetBaseException().Message);
            throw;
        }
    }

    static void ShopSetMember(object owner, string name, object value)
    {
        FieldInfo f = AccessTools.Field(owner.GetType(), name);
        if (f == null) throw new TimeoutException("Missing shop fixture field " + name);
        f.SetValue(owner, value);
    }

    static BaseShopController ShopRoot(RoomHandler room, Vector2 site, bool flynt, List<GameObject> owned)
    {
        var root = new GameObject(flynt ? "EtgLabFlynt" : "EtgLabShop");
        owned.Add(root);
        root.transform.position = site;
        var shop = root.AddComponent<BaseShopController>();
        shop.enabled = false; // No native Start/DoSetup reroll or merchant AI in the fixture.
        shop.baseShopType = flynt ? BaseShopController.AdditionalShopType.KEY : BaseShopController.AdditionalShopType.NONE;
        shop.spawnPositions = new Transform[0];
        shop.spawnPositionsGroup2 = new Transform[0];
        ShopSetMember(shop, "m_itemControllers", new List<ShopItemController>());
        ShopSetMember(shop, "m_shopItems", new List<GameObject>());
        shop.ConfigureOnPlacement(room);
        StaticReferenceManager.AllShops.Add(shop);
        return shop;
    }

    static ShopItemController ShopShelf(RoomHandler room, BaseShopController shop, Vector2 site, PickupObject item, bool flynt)
    {
        if (item == null || item.PersistsOnPurchase) throw new TimeoutException("Sale item prefab unavailable");
        Transform anchor = new GameObject("EtgLabShelf").transform;
        anchor.SetParent(shop.transform, false);
        anchor.position = site;
        shop.spawnPositions = shop.spawnPositions.Concat(new[] { anchor }).ToArray();
        var holder = new GameObject("Shop item");
        holder.transform.SetParent(anchor, false);
        ShopItemController view = holder.AddComponent<ShopItemController>();
        view.CurrencyType = flynt ? ShopItemController.ShopCurrencyType.KEYS : ShopItemController.ShopCurrencyType.COINS;
        view.PrecludeAllDiscounts = true;
        ((List<GameObject>)Member(shop, "m_shopItems")).Add(item.gameObject);
        ((List<ShopItemController>)Member(shop, "m_itemControllers")).Add(view);
        room.RegisterInteractable(view);
        // Native Initialize drives both stock generation and the product's shop registry.
        view.Initialize(item, shop);
        if (!flynt) view.OverridePrice = 25;
        if (!room.IsRegistered(view) || view.Acquired || view.Locked || view.ModifiedPrice != (flynt ? 1 : 25)
            || view.item != item || !StaticReferenceManager.AllShops.Contains(shop))
            throw new TimeoutException("Native shelf not ready at the agreed price");
        return view;
    }

    static int ShopBalance(EtgMultiplayerPlugin mod) { return (int)Member(mod, "sharedKeyBalance"); }
    static long ShopVersion(EtgMultiplayerPlugin mod) { return (long)Member(mod, "sharedKeyVersion"); }

    void ShopSeedHost(EtgMultiplayerPlugin mod, int balance, string stage)
    {
        if (role != "host") return;
        var ledger = (SharedKeyLedger)Member(mod, "sharedKeyLedger");
        int from = ledger.SharedKeyCount;
        if (from == balance) return;
        if (ledger.TotalReserved != 0 || ledger.FloorGeneration != Floor() || from < 0 || from > 3 || balance < 0 || balance > 3)
            throw new TimeoutException("Cannot restore or seed an isolated team-key fixture");
        // Fixture-only transactions. No mirror writes and no seeded credit counts
        // as a ShopItemController grant or an observed Flynt debit.
        if (from > balance)
        {
            object[] args = { 0, 0x410000007fffffffL, from - balance, SharedKeyCategory.Lock, false, new SharedKeyTxOutcome() };
            if (!(bool)AccessTools.Method(typeof(EtgMultiplayerPlugin), "ReserveSharedKeys").Invoke(mod, args))
                throw new TimeoutException("Could not reserve fixture keys");
            AccessTools.Method(typeof(EtgMultiplayerPlugin), "SettleSharedKeys").Invoke(mod, new[] { args[5], (object)true });
        }
        else
        {
            object ids = Member(mod, "sharedKeyTransactionIds");
            long txn = (long)AccessTools.Method(ids.GetType(), "Allocate").Invoke(ids, null);
            if (!ledger.TryCreditDirect((Guid)Member(mod, "participantId"), txn, balance - from, SharedKeyReason.Direct))
                throw new TimeoutException("Could not grant fixture keys");
            AccessTools.Method(typeof(EtgMultiplayerPlugin), "BroadcastSharedKeySnapshot").Invoke(mod, null);
        }
        if (ledger.SharedKeyCount != balance || ledger.TotalReserved != 0)
            throw new TimeoutException("Team-key fixture did not settle");
        EmitEvent("shop_fixture_key", "{\"stage\":" + Quote(stage) + ",\"before\":" + from
            + ",\"after\":" + balance + ",\"sharedKeyVersion\":" + ledger.Version + "}");
    }

    IEnumerable ShopKeyBarrier(EtgMultiplayerPlugin mod, PlayerController p, string stage, int balance)
    {
        ShopSeedHost(mod, balance, stage);
        while (ShopBalance(mod) != balance || p.carriedConsumables.KeyBullets != balance)
        { PickupRead("shop-key-wait"); yield return null; }
        foreach (object wait in NpcBarrier("shop-key-" + stage, balance + "|" + ShopVersion(mod))) yield return wait;
    }

    static bool ShopPurchased(ShopItemController view)
    { return !ReferenceEquals(view, null) && (bool)Member(view, "pickedUp"); }

    void ShopSnapshot(NpcFixture f, ShopItemController view, string stage)
    {
        bool active = view != null && view.gameObject.activeInHierarchy;
        bool purchased = ShopPurchased(view);
        EmitEvent("shop_snapshot", f.fields + ",\"stage\":" + Quote(stage)
            + ",\"currency\":" + f.player.carriedConsumables.Currency + ",\"keyBullets\":" + f.player.carriedConsumables.KeyBullets
            + ",\"sharedKeyVersion\":" + ShopVersion(f.mod) + ",\"itemAvailable\":"
            + SynBool(active && !purchased && !view.Locked && f.room.IsRegistered(view))
            + ",\"itemActive\":" + SynBool(active) + ",\"purchased\":" + SynBool(purchased) + "}");
    }

    static bool ShopBuyerFloor(RoomHandler room, Vector2 at)
    {
        if (!IsFiniteVec(at)) return false;
        var dungeon = GameManager.Instance.Dungeon;
        var q = at.ToIntVector2(VectorConversions.Floor);
        var c = dungeon.data.CheckInBoundsAndValid(q) ? dungeon.data[q] : null;
        return c != null && dungeon.data.GetAbsoluteRoomFromPosition(q) == room
            && c.type == CellType.FLOOR && c.IsPassable && !c.isOccupied && !c.isExitCell
            && !c.isDoorFrameCell && !c.containsTrap && !c.IsTrapZone
            && Pathfinding.Pathfinder.Instance != null
            && Pathfinding.Pathfinder.Instance.IsPassable(q, IntVector2.One, CellTypes.FLOOR);
    }

    static Vector2? ShopBuyerStand(RoomHandler room, ShopItemController shelf, Vector2 site)
    {
        if (shelf == null || shelf.sprite == null) return null;
        Vector2 center = shelf.sprite.GetBounds().center + shelf.transform.position;
        // Native SOUTH facing excludes the shelf centre. Also admit EAST/WEST
        // fixtures only via their real side and distance function, not a guessed facing.
        foreach (var dir in new[] { Vector2.down, Vector2.left, Vector2.right, Vector2.up })
        foreach (var d in new[] { 1.2f, .9f, 1.5f, 1.8f, 2.15f })
        {
            Vector2 at = center + dir * d;
            if ((at - site).sqrMagnitude < 6.25f && ShopBuyerFloor(room, at)
                && shelf.GetDistanceToPoint(at) < .8f) return at;
        }
        return null;
    }

    static long droppedShopCredit;
    static int receivedShopCredits;

    public static bool LoseFirstShopCredit(byte[] __0, int __1, int __2, ref bool __result)
    {
        SharedKeyPacket packet;
        if (!SharedKeyWire.TryDecode(__0, __1, __2, out packet) || packet.MessageCode != SharedKeyWire.State
            || packet.Reason != SharedKeyReason.ShopPurchase || packet.Category != SharedKeyCategory.Shop
            || packet.Phase != SharedKeyPhase.Committed) return true;
        if (receivedShopCredits == 0) droppedShopCredit = packet.TxId;
        if (packet.TxId != droppedShopCredit || ++receivedShopCredits != 1) return true;
        __result = true;
        return false;
    }

    IEnumerable ShopCases(EtgMultiplayerPlugin mod, PlayerController p)
    {
        string[] tags = { "shop_insuff_shells", "shop_buy_dedup", "shop_key_buy", "shop_flynt_keypay" };
        string raw = Env("SHOP_CASES");
        string[] selected = String.IsNullOrEmpty(raw) ? tags : raw.Split(',').Select(s => s.Trim()).ToArray();
        if (selected.Any(s => Array.IndexOf(tags, s) < 0) || selected.Distinct().Count() != selected.Length)
            throw new TimeoutException("Invalid or duplicate ETG_LAB_SHOP_CASES entry");
        bool host = role == "host";
        // The floor marker predates the client entrance animation, input release and load ACK.
        sweepDeadline = SynNow + 30;
        string floor;
        while (!(bool)PickupProbe("ShopSweepReady") || p.IsInputOverridden || p.IsFalling
            || p.CurrentRoom != GameManager.Instance.Dungeon.data.Entrance
            || (floor = ArenaFloorReceipt(mod, "tt_castle")) == null)
        { PickupRead("shop-entrance-wait"); yield return null; }
        foreach (object wait in NpcBarrier("shop-floor", floor)) yield return wait;
        var f = new NpcFixture { mod = mod, player = p, room = p.CurrentRoom };
        var roots = new List<GameObject>();
        var shops = new List<BaseShopController>();
        var views = new List<ShopItemController>();
        int savedCurrency = p.carriedConsumables.Currency, savedKeys = -1;
        float savedArmor = p.healthHaver.Armor;
        bool savedShop = f.room.IsShop;
        Harmony lostReply = null;
        sweepDeadline = SynNow + 20;
        try
        {
            if (!host && Env("SHOP_DROP_CREDIT") == "1" && selected.Contains("shop_key_buy"))
            {
                lostReply = new Harmony("etg.testlab.driver.lost-credit");
                lostReply.Patch(AccessTools.Method(mod.GetType(), "TryHandleSharedKeyPacketFromHost"),
                    prefix: new HarmonyMethod(typeof(EtgLabDriver), "LoseFirstShopCredit"));
            }
            SSSafeRoom(p, f.room);
            if (f.room != GameManager.Instance.Dungeon.data.Entrance || p.HealthAndArmorSwapped
                || GameManager.Instance.SecondaryPlayer != null || p.carriedConsumables.InfiniteKeys)
                throw new TimeoutException("Need an isolated ordinary Entrance room");
            foreach (object wait in NpcBarrier("shop-room", Floor() + "|" + SSRoomKey(f.room))) yield return wait;
            foreach (object wait in NpcBarrier("shop-case-selection", String.Join(",", selected))) yield return wait;
            while (!(bool)Member(mod, "SharedKeysActive") || (Guid)Member(mod, "sharedKeyRun") == Guid.Empty
                || (int)Member(mod, "sharedKeyFloor") != Floor() || ShopVersion(mod) < 0
                || p.carriedConsumables.KeyBullets != ShopBalance(mod))
            { PickupRead("shop-ready-wait"); yield return null; }
            savedKeys = ShopBalance(mod);
            foreach (object wait in NpcBarrier("shop-ledger", Member(mod, "sharedKeyRun") + "|" + savedKeys + "|" + ShopVersion(mod)))
                yield return wait;
            if (savedKeys < 0 || savedKeys > 2) throw new TimeoutException("Shop key baseline out of scope");
            if (!host) OwnFile("shop-slot", ((byte)Member(mod, "mySlot")).ToString(Invariant));
            string line;
            while ((line = PickupRead("shop-slot")) == null) yield return null;
            f.slot = Int32.Parse(line, Invariant);
            if (f.slot < 1 || f.slot > 3) throw new TimeoutException("Missing real client slot");
            var sites = new List<Vector2>();
            if (host)
            {
                foreach (Vector2 at in PickupCells(f.room, p.CenterPosition, new[] { 3f, 4f, 5f, 6f }))
                    if (SSFloor(f.room, at) && ShopBuyerFloor(f.room, at + Vector2.down)
                        && sites.All(x => (x - at).sqrMagnitude >= 4f))
                    { sites.Add(at); if (sites.Count == 4) break; }
                if (sites.Count != 4) throw new TimeoutException("Four safe distinct shelf cells unavailable");
                OwnFile("shop-sites", String.Join(";", sites.Select(SSPosition).ToArray()));
            }
            else
            {
                while ((line = PickupRead("shop-sites")) == null) yield return null;
                sites.AddRange(line.Split(';').Select(SSParsePosition));
            }
            if (sites.Count != 4 || sites.Distinct().Count() != 4 || sites.Any(x => !SSFloor(f.room, x)))
                throw new TimeoutException("Shop fixture locations disagree");
            shops.Add(ShopRoot(f.room, sites[0], false, roots));
            shops.Add(ShopRoot(f.room, sites[3], true, roots));
            PickupObject armor = PickupObjectDatabase.GetById(120), keyItem = PickupObjectDatabase.GetById(67);
            if (!(armor is HealthPickup) || ((HealthPickup)armor).armorAmount != 1
                || !(keyItem is KeyBulletPickup) || ((KeyBulletPickup)keyItem).numberKeyBullets != 1)
                throw new TimeoutException("Ordinary armor/key fixture types differ");
            for (int i = 0; i != 4; ++i)
                views.Add(ShopShelf(f.room, shops[i == 3 ? 1 : 0], sites[i], i == 2 ? keyItem : armor, i == 3));
            IDictionary runtimes = (IDictionary)Member(mod, "npcShopRuntimes");
            MethodInfo environmentId = AccessTools.Method(typeof(EtgMultiplayerPlugin), "EnvironmentId",
                new[] { typeof(byte), typeof(Component) });
            int[] ids = shops.Select(x => (int)environmentId.Invoke(null, new object[] { (byte)0, x })).ToArray();
            if (ids.Any(x => x <= 0) || ids[0] == ids[1] || shops.Any(x => !runtimes.Contains(x)))
                throw new TimeoutException("Native shop authority registry/identity is missing");
            foreach (object wait in NpcBarrier("shop-bound", ids[0] + "|" + ids[1])) yield return wait;

            foreach (string chosen in selected)
            {
                int i = Array.IndexOf(tags, chosen);
                sweepDeadline = SynNow + 18;
                SSSafeRoom(p, f.room);
                f.tag = tags[i];
                f.fields = "{\"caseId\":" + Quote(f.tag);
                ShopItemController shelf = views[i];
                int startCash = i == 0 ? 10 : i == 3 ? 0 : 25;
                p.carriedConsumables.Currency = startCash;
                if (i == 3)
                    foreach (object wait in ShopKeyBarrier(mod, p, "flynt-zero", 0)) yield return wait;
                int pool = ShopBalance(mod);
                long version = ShopVersion(mod);
                float beforeArmor = p.healthHaver.Armor;
                if (shelf == null || shelf.Locked || shelf.Acquired || !f.room.IsRegistered(shelf)
                    || shops.Any(s => s.IsCapableOfBeingStolenFrom) || p.IsCapableOfStealing)
                    throw new TimeoutException("Shelf is not safely purchasable");
                shopCase = f.tag;
                EmitEvent("shop_case_start", f.fields + ",\"floor\":" + Floor() + ",\"buyer\":\"client\""
                    + ",\"shopId\":" + ids[i == 3 ? 1 : 0] + ",\"price\":" + shelf.ModifiedPrice
                    + ",\"pickupObjectId\":" + shelf.item.PickupObjectId + "}");
                shopPhase = "buyer-position";
                if (!host)
                {
                    var stand = ShopBuyerStand(f.room, shelf, sites[i]);
                    if (!stand.HasValue || p.specRigidbody == null || !IsFiniteVec(p.CenterPosition))
                        throw new TimeoutException("No safe native buyer stance: " + f.tag);
                    Release();
                    // Stay on the same verified cell/room; the product must still
                    // receive the real resulting client pose before the interaction.
                    p.WarpToPoint((Vector2)p.transform.position + stand.Value - p.CenterPosition, false, false);
                    yield return null;
                    SSSafeRoom(p, f.room);
                    if (!NpcNear(f, shelf) || (p.CenterPosition - stand.Value).sqrMagnitude > .25f)
                        throw new TimeoutException("Buyer did not settle in native shelf range: " + f.tag);
                    OwnFile(f.tag + "-buyer-pose", SSPosition(p.CenterPosition));
                }
                foreach (object wait in NpcBarrier(f.tag + "-before", f.tag)) yield return wait;
                sweepDeadline = SynNow + (i == 3 ? 24 : 14);
                if (host)
                {
                    shopPhase = "host-pose";
                    var target = SSParsePosition(PickupRead(f.tag + "-buyer-pose"));
                    var remote = new object[] { f.slot, Vector2.zero };
                    var pose = AccessTools.Method(typeof(EtgMultiplayerPlugin), "TryCoopPosition");
                    while (!(bool)pose.Invoke(mod, remote) || !IsFiniteVec((Vector2)remote[1])
                        || ((Vector2)remote[1] - target).sqrMagnitude > 1f
                        || ((Vector2)remote[1] - sites[i]).sqrMagnitude > 9f)
                    { PickupRead("shop-pose-wait"); yield return null; }
                }
                shopPhase = "native-interaction";
                ShopSnapshot(f, shelf, "before");
                foreach (object wait in NpcBarrier(f.tag + "-act", f.tag)) yield return wait;
                if (!host)
                {
                    if (!NpcNear(f, shelf)) throw new TimeoutException("Buyer left native interaction range");
                    shelf.Interact(p);
                    if (i == 1)
                    {
                        if (shelf == null) throw new TimeoutException("Native shelf ceased to exist before duplicate interaction");
                        shelf.Interact(p); // same instance, no frame in between
                    }
                    OwnFile(f.tag + "-did", f.tag);
                }
                else while (!SweepSignal(f.tag + "-did", f.tag)) yield return null;
                bool good = true;
                if (i == 3)
                {
                    double declineDue = SynNow + 5.75;
                    while (SynNow < declineDue) yield return null;
                    var orders = (IDictionary)Member(mod, "sharedKeyOrders");
                    good = shelf != null && !shelf.Acquired && !shelf.Locked && f.room.IsRegistered(shelf)
                        && ShopBalance(mod) == 0 && ShopVersion(mod) == version && orders.Count == 0
                        && p.carriedConsumables.Currency == startCash && ClosePickup(p.healthHaver.Armor, beforeArmor);
                    ShopSnapshot(f, shelf, "rejected");
                    foreach (object wait in NpcBarrier(f.tag + "-rejected", f.tag)) yield return wait;
                    foreach (object wait in ShopKeyBarrier(mod, p, "flynt-grant", 1)) yield return wait;
                    pool = 1; version = ShopVersion(mod);
                    ShopSnapshot(f, shelf, "funded");
                    foreach (object wait in NpcBarrier(f.tag + "-funded", f.tag)) yield return wait;
                    if (!host && good && NpcNear(f, shelf)) shelf.Interact(p);
                }
                double settle = SynNow + (i >= 2 ? 5.75 : 0.8);
                while (SynNow < settle)
                {
                    if (i >= 2 && ShopBalance(mod) == pool + (i == 2 ? 1 : -1)
                        && ShopVersion(mod) == version + 1 && p.carriedConsumables.KeyBullets == ShopBalance(mod)
                        && ((IDictionary)Member(mod, host ? "sharedKeyLeases" : "sharedKeyOrders")).Count == 0
                        && (host || shelf == null)) break;
                    yield return null;
                }
                foreach (object wait in NpcBarrier(f.tag + "-after", f.tag)) yield return wait;
                ShopSnapshot(f, shelf, "after");
                if (i == 2 && lostReply != null)
                {
                    bool cleared = ((IDictionary)Member(mod, "sharedKeyOrders")).Count == 0;
                    EmitEvent("credit_retry", "{\"tx\":" + droppedShopCredit + ",\"receipts\":" + receivedShopCredits
                        + ",\"cleared\":" + SynBool(cleared) + "}");
                    good &= droppedShopCredit != 0 && receivedShopCredits >= 2 && cleared;
                }
                int change = i == 2 ? 1 : i == 3 ? -1 : 0;
                int expectCash = !host && (i == 1 || i == 2) ? 0 : startCash;
                good &= p.carriedConsumables.Currency == expectCash
                    && ShopBalance(mod) == pool + change && p.carriedConsumables.KeyBullets == pool + change
                    && ShopVersion(mod) == version + (change == 0 ? 0 : 1)
                    && ClosePickup(p.healthHaver.Armor, beforeArmor + (!host && (i == 1 || i == 3) ? 1f : 0f));
                bool sold = ShopPurchased(shelf) && shelf == null && !f.room.IsRegistered(shelf);
                bool kept = shelf != null && !shelf.Acquired && !shelf.Locked && f.room.IsRegistered(shelf);
                // Native stock is personal. Only the buyer's acquired shelf retires;
                // the nonbuyer must have a real, available, unpurchased local shelf.
                bool localSale = i == 0 || host ? kept && !ShopPurchased(shelf) && shelf.gameObject.activeInHierarchy : sold;
                string verdict = !good || !localSale ? "failed" : "ok";
                string detail = verdict == "failed" ? "Native purchase/debit/grant or personal shelf mismatch" : "";
                OwnFile(role + "-" + f.tag + "-result", verdict);
                string peerResult;
                while ((peerResult = PickupRead((host ? "client-" : "host-") + f.tag + "-result")) == null) yield return null;
                if (peerResult == "failed" && verdict != "failed") { verdict = "failed"; detail = "Peer observed state mismatch"; }
                if (peerResult == "incomplete" && verdict == "ok") { verdict = "incomplete"; detail = "Peer personal shelf retained"; }
                p.healthHaver.Armor = savedArmor;
                p.carriedConsumables.Currency = savedCurrency;
                ShopEnd(verdict, detail);
                // Do not seed Flynt or restore shared keys inside the peer's previous case.
                foreach (object wait in NpcBarrier(f.tag + "-closed", f.tag)) yield return wait;
            }
            sweepDeadline = SynNow + 8;
            foreach (object wait in ShopKeyBarrier(mod, p, "restore", savedKeys)) yield return wait;
        }
        finally
        {
            if (lostReply != null) lostReply.UnpatchSelf();
            Release();
            p.carriedConsumables.Currency = savedCurrency;
            if (!p.healthHaver.IsDead) p.healthHaver.Armor = savedArmor;
            if (host && savedKeys >= 0) ShopSeedHost(mod, savedKeys, "restore-finally");
            foreach (ShopItemController view in views)
                if (view != null && f.room.IsRegistered(view)) f.room.DeregisterInteractable(view);
            foreach (BaseShopController shop in shops)
            {
                var method = AccessTools.Method(typeof(BaseShopController), "HandleEnter");
                if (shop != null && method != null)
                    f.room.Entered -= (RoomHandler.OnEnteredEventHandler)Delegate.CreateDelegate(
                        typeof(RoomHandler.OnEnteredEventHandler), shop, method);
            }
            foreach (GameObject root in roots)
                if (root != null) UnityEngine.Object.Destroy(root);
            f.room.IsShop = savedShop;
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
        readonly int savedRat, savedCash;
        readonly bool savedKeyFlag;
        readonly GameStatsManager stats;
        readonly GameStats statSession;
        readonly float savedMeta, savedSessionMeta;
        readonly Dictionary<Gun,int> spreadAmmo = new Dictionary<Gun,int>();
        readonly Dictionary<Gun,int> spreadClips = new Dictionary<Gun,int>();
        readonly List<Gun> spreadOwned = new List<Gun>();
        GunInventory spreadInventory;
        Gun oldGun, testGun, otherGun;
        int spreadOtherCapacity;
        internal int CurrentDelta, OtherBefore, OtherDelta;
        internal float StartMeta { get { return savedMeta; } }
        internal int StartCash { get { return savedCash; } }
        int savedAmmo;
        bool ownTestGun, restoreAmmo;
        internal float Capacity = -1f;

        internal PickupLabResource(PlayerController p, string kind, bool actor)
        {
            player = p; this.kind = kind; this.actor = actor;
            savedHealth = p.healthHaver.GetCurrentHealth(); savedArmor = p.healthHaver.Armor;
            savedRat = p.carriedConsumables.ResourcefulRatKeys;
            savedCash = p.carriedConsumables.Currency;
            savedKeyFlag = p.HasGottenKeyThisRun;
            if (kind == "meta")
            {
                stats = GameStatsManager.Instance;
                statSession = stats == null ? null : Member(stats, "m_sessionStats") as GameStats;
                if (statSession == null) throw new TimeoutException("Isolated in-memory META session is unavailable");
                savedSessionMeta = statSession.GetStatValue(TrackedStats.META_CURRENCY);
                savedMeta = stats.GetPlayerStatValue(TrackedStats.META_CURRENCY);
            }
        }

        internal void Prepare(float amount, bool full, AmmoPickup ammo)
        {
            if (kind == "spread")
            {
                var inv = player.inventory;
                oldGun = player.CurrentGun;
                if (inv == null || oldGun == null || inv.DualWielding || !inv.AllGuns.Contains(oldGun)
                    || GameManager.Instance.SecondaryPlayer != null
                    || inv.AllGuns.Any(g => g == null || g.IsReloading || g.IsFiring))
                    throw new TimeoutException("Unsafe spread-ammo inventory");
                spreadInventory = inv;
                // The native grant may affect every finite gun and reload the
                // equipped gun on either end. Keep the actual per-instance baseline.
                foreach (Gun gun in inv.AllGuns)
                    if (gun.CanGainAmmo && !gun.InfiniteAmmo)
                    {
                        spreadAmmo.Add(gun, gun.CurrentAmmo);
                        spreadClips.Add(gun, gun.ClipShotsRemaining);
                    }
                foreach (int id in new[] { 51, 15 })
                {
                    if (inv.AllGuns.Count(FiniteAmmoGun) >= 2) break;
                    Gun prefab = PickupObjectDatabase.GetById(id) as Gun;
                    if (!FiniteAmmoGun(prefab) || player.HasPickupID(id) || inv.AllGuns.Any(g => g.PickupObjectId == id)
                        || (inv.maxGuns > 0 && inv.GunCountModified >= inv.maxGuns)) continue;
                    Gun added = inv.AddGunToInventory(prefab, false);
                    if (added == null || added == prefab || spreadAmmo.ContainsKey(added)
                        || spreadOwned.Contains(added) || !inv.AllGuns.Contains(added)
                        || added.CurrentOwner != player || added.PickupObjectId != id)
                        throw new TimeoutException("Could not add an isolated finite-ammo gun");
                    spreadOwned.Add(added);
                }
                testGun = FiniteAmmoGun(oldGun) ? oldGun : inv.AllGuns.FirstOrDefault(FiniteAmmoGun);
                otherGun = inv.AllGuns.FirstOrDefault(g => g != testGun && FiniteAmmoGun(g));
                if (testGun == null || otherGun == null) throw new TimeoutException("Spread requires two finite guns");
                if (player.CurrentGun != testGun)
                    inv.ChangeGun(inv.AllGuns.IndexOf(testGun) - inv.AllGuns.IndexOf(player.CurrentGun));
                CheckSyn(player.CurrentGun == testGun, "Spread did not equip the selected gun");
                CheckSyn(testGun.CurrentOwner == player && otherGun.CurrentOwner == player
                    && testGun.PickupObjectId != otherGun.PickupObjectId, "Spread fixture gun identity changed");
                int currentCapacity = testGun.AdjustedMaxAmmo;
                spreadOtherCapacity = otherGun.AdjustedMaxAmmo;
                Capacity = currentCapacity;
                if (currentCapacity < 5 || currentCapacity > 100000 || spreadOtherCapacity < 5 || spreadOtherCapacity > 100000)
                    throw new TimeoutException("Spread needs positive finite ammo and a positive 20% share");
                int currentGrant = actor ? Mathf.CeilToInt(currentCapacity * ammo.SpreadAmmoCurrentGunPercent)
                    : currentCapacity / 5;
                int otherGrant = actor ? Mathf.FloorToInt(spreadOtherCapacity * ammo.SpreadAmmoOtherGunsPercent)
                    : spreadOtherCapacity / 5;
                if (currentGrant <= 0 || otherGrant <= 0)
                    throw new TimeoutException("Unsupported native spread rates");
                // Picker reaches full. For the observer use a bigger deficit than
                // the team share, proving the rate instead of hiding an overgrant
                // behind the cap. The rejected run keeps that observer deficit.
                int currentMissing = actor ? (full ? 0 : Math.Min(currentGrant, currentCapacity - 1)) : currentGrant + 1;
                int otherMissing = actor ? (full ? 0 : Math.Min(otherGrant, spreadOtherCapacity - 1)) : otherGrant + 1;
                testGun.CurrentAmmo = currentCapacity - currentMissing;
                otherGun.CurrentAmmo = spreadOtherCapacity - otherMissing;
                OtherBefore = otherGun.CurrentAmmo;
                CheckSyn(testGun.CurrentAmmo == currentCapacity - currentMissing
                    && OtherBefore == spreadOtherCapacity - otherMissing, "Spread fixture capacity not established");
                CurrentDelta = full ? 0 : Math.Min(currentGrant, currentMissing);
                OtherDelta = full ? 0 : Math.Min(otherGrant, otherMissing);
                return;
            }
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
            if (kind == "rat_key") return player.carriedConsumables.ResourcefulRatKeys;
            if (kind == "meta") return stats.GetPlayerStatValue(TrackedStats.META_CURRENCY);
            if (kind == "coin") return player.carriedConsumables.Currency;
            if (kind == "heart") return player.healthHaver.GetCurrentHealth();
            if (kind == "armor") return player.healthHaver.Armor;
            if (kind == "spread")
                CheckSyn(ReferenceEquals(player.inventory, spreadInventory) && testGun != null && player.CurrentGun == testGun
                    && otherGun != null && ReferenceEquals(spreadInventory.AllGuns.FirstOrDefault(g => g != testGun
                        && FiniteAmmoGun(g)), otherGun) && testGun.AdjustedMaxAmmo == Capacity
                    && otherGun.AdjustedMaxAmmo == spreadOtherCapacity, "Spread fixture gun, order or capacity changed");
            else if (actor) CheckSyn(testGun != null && player.CurrentGun == testGun, "Ammo fixture changed");
            return player.CurrentGun == null ? -1f : player.CurrentGun.CurrentAmmo;
        }

        internal int OtherAmmo { get { return otherGun == null ? -1 : otherGun.CurrentAmmo; } }

        public void Dispose()
        {
            if (kind == "meta")
            {
                // SaveManager redirection was checked before the fixture. Restore only
                // the exact in-memory session counter; do not call Save or platform setters.
                CheckSyn(ReferenceEquals(Member(stats, "m_sessionStats"), statSession), "META session changed");
                statSession.SetStat(TrackedStats.META_CURRENCY, savedSessionMeta);
                CheckSyn(ClosePickup(Read(), savedMeta), "META balance not restored");
                return;
            }
            if (player == null || player.healthHaver == null) return;
            if (kind == "rat_key") player.carriedConsumables.ResourcefulRatKeys = savedRat;
            if (kind == "rat_key") player.HasGottenKeyThisRun = savedKeyFlag;
            if (kind == "spread")
            {
                if (spreadInventory == null) return; // preparation never touched the inventory
                GunInventory inv = player.inventory;
                CheckSyn(ReferenceEquals(inv, spreadInventory) && oldGun != null && inv.AllGuns.Contains(oldGun),
                    "Spread inventory changed; refusing to remove unrelated guns");
                if (player.CurrentGun != oldGun && player.CurrentGun != null)
                    inv.ChangeGun(inv.AllGuns.IndexOf(oldGun) - inv.AllGuns.IndexOf(player.CurrentGun));
                foreach (Gun gun in spreadOwned)
                    if (gun != null && inv.AllGuns.Contains(gun) && gun.CurrentOwner == player) inv.DestroyGun(gun);
                bool restored = player.CurrentGun == oldGun && spreadOwned.All(g => !inv.AllGuns.Contains(g));
                foreach (var entry in spreadAmmo)
                {
                    Gun gun = entry.Key;
                    if (gun == null || !inv.AllGuns.Contains(gun) || gun.CurrentOwner != player)
                    { restored = false; continue; }
                    if (gun.CurrentAmmo != entry.Value) gun.CurrentAmmo = entry.Value;
                    int clip = spreadClips[gun];
                    if (gun.ClipShotsRemaining != clip) gun.ClipShotsRemaining = clip;
                    restored &= gun.CurrentAmmo == entry.Value && gun.ClipShotsRemaining == clip;
                }
                CheckSyn(restored, "Spread ammo, clip or equipped gun not restored");
                return;
            }
            if (!actor) return;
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
        bool five = Env("REGRESSION_5BUGS") == "1";
        bool regression = five || Env("REGRESSION_4BUGS") == "1";
        if (regression)
        {
            CheckSyn(ids.SequenceEqual(five ? new[] { 67, 147, 74 } : new[] { 67, 147 }), "Incorrect regression roster");
            if (five) foreach (object tick in ReadClientSlot(mod)) yield return null;
            EmitEvent(five ? "reg5_begin" : "reg4_begin", "{\"run\":" + Quote(Env("RUN_ID")) + ",\"seed\":" + seed
                + ",\"roomKey\":" + Quote(SSRoomKey(room))
                + (five ? ",\"clientSlot\":" + clientLabSlot : "") + "}");
            if (five)
            {
                foreach (object tick in GunRounds(mod, player, true)) yield return null;
                if (gateStop)
                {
                    EmitEvent("reg5_abort", "{\"after\":" + Quote("gun_" + sweepIds[sweepIndex] + "_" + sweepLeg)
                        + ",\"clientSlot\":" + clientLabSlot + "}");
                    yield break;
                }
            }
        }
        for (int i = 0; i < ids.Length; i++)
        {
            string[] phases = ids[i] == 297 ? new[] { "host" } : ids[i] == 73 || ids[i] == 78 || ids[i] == 600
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
        if (regression)
            foreach (object tick in Regression4(mod, player, room)) yield return null;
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
        bool meta = id == 297 && money != null && money.IsMetaCurrency && money.currencyValue > 0;
        if (meta)
        {
            RequirePath(SaveManager.SavePath, Path.Combine(output, "save"));
            RequirePath(SaveManager.OldSavePath, Path.Combine(output, "save-legacy"));
            RequirePath(File.ReadAllText(Path.Combine(output, "save-patch.txt")), Path.Combine(output, "save"));
            if (GameManager.Instance.SecondaryPlayer != null)
                throw new TimeoutException("META fixture requires an isolated single local character per process");
        }
        bool coin = money != null && (!money.IsMetaCurrency || meta) && money.currencyValue > 0;
        bool sharedKey = keyPickup != null && (bool)OrdinaryPickupKey.Invoke(null, new object[] { keyPickup });
        string kind = sharedKey ? "key" : meta ? "meta" : coin ? "coin"
            : id == 727 && keyPickup != null && keyPickup.IsRatKey ? "rat_key"
            : id == 600 && ammo != null && ammo.mode == AmmoPickup.AmmoPickupMode.SPREAD_AMMO ? "spread"
            : health != null && health.armorAmount > 0
            && health.healAmount <= 0f ? "armor" : health != null && health.healAmount > 0f && health.armorAmount == 0
            ? "heart" : ammo != null && ammo.mode == AmmoPickup.AmmoPickupMode.FULL_AMMO ? "ammo" : null;
        if (kind == null) throw new TimeoutException("Unsupported native pickup in sweep: " + id);
        bool personal = kind != "key" && !coin;
        bool keyWitness = ((id == 67 || id == 147) && sharedKey) || kind == "rat_key";
        float amount = sharedKey ? keyPickup.numberKeyBullets : kind == "rat_key" ? 1f : coin ? money.currencyValue
            : kind == "armor" ? health.armorAmount : kind == "heart" ? health.healAmount : 0f;
        fields += ",\"kind\":" + Quote(kind) + ",\"actor\":" + Quote(actorRole)
            + ",\"ownership\":" + Quote(personal ? "personal" : "shared");

        object pickupOwner = coin ? StateOwner(mod, "currencyState") : mod;
        IDictionary table = (IDictionary)Member(pickupOwner, coin ? "worldCoins" : "netPickupsById");
        IDictionary reverse = (IDictionary)Member(pickupOwner, coin ? "coinIdByObject" : "netPickupsByObject");
        Vector2 anchor = player.CenterPosition;
        int slot = host ? 0 : (byte)Member(mod, "mySlot");
        CheckSyn(host || slot > 0, "Missing client's assigned slot");
        sweepDeadline = SynNow + 17.0;
        bool extraOk = true;
        using (var resource = new PickupLabResource(player, kind, actor))
        {
            resource.Prepare(amount, full, ammo);
            int ordinaryBefore = player.carriedConsumables.KeyBullets, ratBefore = player.carriedConsumables.ResourcefulRatKeys;
            int poolBefore = (int)Member(mod, "sharedKeyBalance");
            long versionBefore = (long)Member(mod, "sharedKeyVersion");
            bool gotKeyBefore = player.HasGottenKeyThisRun;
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
            float before = resource.Read(), expected = kind == "spread" ? resource.CurrentDelta
                : full || ((personal || meta) && !actor) ? 0f : kind == "ammo" ? resource.Capacity - before : amount;
            CheckSyn(kind == "spread" ? (full || (expected > 0f && resource.OtherDelta > 0))
                : full || ((personal || meta) && !actor) || expected > 0f, "Pickup setup failed to produce a deficit");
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
            if (id == 67 || id == 147 || id == 74 || id == 68 || id == 70)
            {
                idsFields += ",\"playerEmitter\":" + player.gameObject.GetInstanceID();
                PickupProbe("BeginPickupAudio", idsFields);
            }
            EmitEvent("pickup_bound", idsFields + ",\"visible\":true,\"before\":" + PickupNum(before)
                + ",\"capacity\":" + PickupNum(resource.Capacity) + ",\"amount\":" + PickupNum(amount)
                + ",\"heartStock\":" + stockBefore.ToString(Invariant)
                + (keyWitness ? ",\"numberKeyBullets\":"
                + ((KeyBulletPickup)local.View).numberKeyBullets.ToString(Invariant) : "") + "}");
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
                bool retired = meta ? !local.Alive : PickupRetired(host, coin, table, target);
                activity |= !ClosePickup(value, before);
                lostView |= !local.Visible;
                bool done = meta ? (actor ? retired : local.Visible) : (full || (retired && ClosePickup(value - before, expected)
                    && (kind != "spread" || resource.OtherAmmo - resource.OtherBefore == resource.OtherDelta)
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

            if (meta)
            {
                var nativeCollected = (HashSet<uint>)Member(pickupOwner, "localCollectedMetaCoins");
                extraOk = actor ? !local.Alive && nativeCollected.Contains((uint)localId)
                    && ClosePickup(resource.Read() - before, amount)
                    : local.Visible && ClosePickup(resource.Read(), before) && !nativeCollected.Contains((uint)localId);
                EmitEvent("pickup_meta_first", idsFields + ",\"localCollected\":" + SynBool(nativeCollected.Contains((uint)localId))
                    + ",\"value\":" + PickupNum(resource.Read()) + ",\"visible\":" + SynBool(local.Visible) + "}");
                if (host) OwnFile(tag + ".meta-host", extraOk ? tag : "incomplete");
                else
                {
                    string first;
                    while ((first = PickupRead(tag + ".meta-host")) == null) yield return null;
                    extraOk &= first == tag;
                    if (extraOk)
                    {
                        double due = Math.Min(sweepDeadline, SynNow + 4.0);
                        while (local.Visible && SynNow < due)
                        {
                            Move(player, local.View.specRigidbody == null ? (Vector2)local.View.sprite.WorldCenter
                                : local.View.specRigidbody.UnitCenter);
                            yield return null;
                        }
                        Release();
                        while (local.Alive && SynNow < due) yield return null;
                        extraOk = !local.Alive && nativeCollected.Contains((uint)localId)
                            && ClosePickup(resource.Read() - before, amount);
                    }
                    OwnFile(tag + ".meta-client", extraOk ? tag : "incomplete");
                }
                if (host)
                {
                    string second;
                    while ((second = PickupRead(tag + ".meta-client")) == null) yield return null;
                    extraOk &= second == tag;
                }
                extraOk &= player.carriedConsumables.Currency == resource.StartCash;
                EmitEvent("pickup_meta_native", idsFields + ",\"metaBefore\":" + PickupNum(resource.StartMeta)
                    + ",\"metaAfter\":" + PickupNum(resource.Read()) + ",\"ordinaryBefore\":" + resource.StartCash
                    + ",\"ordinaryAfter\":" + player.carriedConsumables.Currency
                    + ",\"localCollected\":" + SynBool(nativeCollected.Contains((uint)localId))
                    + ",\"worldGone\":" + SynBool(!local.Alive) + ",\"proved\":" + SynBool(extraOk) + "}");
            }
            if (keyWitness)
            {
                int ordinaryAfter = player.carriedConsumables.KeyBullets, ratAfter = player.carriedConsumables.ResourcefulRatKeys;
                int poolAfter = (int)Member(mod, "sharedKeyBalance");
                long versionAfter = (long)Member(mod, "sharedKeyVersion");
                bool gone = !local.Alive, gotKey = player.HasGottenKeyThisRun;
                bool retired = PickupRetired(host, false, table, target);
                extraOk = retired && (actor ? gone && contact : sharedKey ? gone : local.Visible);
                if (kind == "rat_key")
                    extraOk &= ratAfter - ratBefore == (actor ? 1 : 0) && ordinaryAfter == ordinaryBefore
                        && poolAfter == poolBefore && versionAfter == versionBefore;
                else
                    extraOk &= amount == 1 && ratAfter == ratBefore && ordinaryBefore == poolBefore
                        && ordinaryAfter == poolAfter && poolAfter - poolBefore == 1
                        && versionAfter > versionBefore && (!actor || gotKey);
                EmitEvent("pickup_key_native", idsFields + ",\"numberKeyBullets\":" + PickupNum(keyPickup.numberKeyBullets)
                    + ",\"ordinaryBefore\":" + ordinaryBefore + ",\"ordinaryAfter\":" + ordinaryAfter
                    + ",\"ratBefore\":" + ratBefore + ",\"ratAfter\":" + ratAfter
                    + ",\"poolBefore\":" + poolBefore + ",\"poolAfter\":" + poolAfter + ",\"versionBefore\":" + versionBefore
                    + ",\"versionAfter\":" + versionAfter + ",\"gotKeyBefore\":" + SynBool(gotKeyBefore)
                    + ",\"gotKeyAfter\":" + SynBool(gotKey) + ",\"worldGone\":" + SynBool(gone)
                    + ",\"proved\":" + SynBool(extraOk) + "}");
            }
            if (kind == "spread")
            {
                bool retired = PickupRetired(host, false, table, target);
                extraOk = full ? !retired && local.Visible && (!actor || contact)
                    : retired && (actor ? contact && !local.Alive : local.Visible);
                extraOk &= ClosePickup(resource.Read() - before, expected)
                    && resource.OtherAmmo - resource.OtherBefore == resource.OtherDelta;
                EmitEvent("pickup_spread_native", idsFields + ",\"currentBefore\":" + PickupNum(before)
                    + ",\"currentAfter\":" + PickupNum(resource.Read()) + ",\"currentExpectedDelta\":" + PickupNum(expected)
                    + ",\"otherBefore\":" + resource.OtherBefore + ",\"otherAfter\":" + resource.OtherAmmo
                    + ",\"otherExpectedDelta\":" + resource.OtherDelta + ",\"full\":" + SynBool(full)
                    + ",\"retired\":" + SynBool(retired) + ",\"proved\":" + SynBool(extraOk) + "}");
            }

            // The analyzer anchors retire(slot 255) strictly AFTER each end's
            // native observation. The earlier .observed handshake is not sufficient.
            OwnFile(tag + "." + role + ".native-observed", tag);
            while (!SweepSignal(tag + "." + other + ".native-observed", tag)) yield return null;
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
            if (kind == "spread")
                extraOk &= ClosePickup(resource.Read() - before, expected)
                    && resource.OtherAmmo - resource.OtherBefore == resource.OtherDelta;
            EmitEvent("pickup_cleanup", idsFields + ",\"clean\":" + SynBool(clean)
                + ",\"removalSeen\":" + SynBool(removalSeen) + ",\"value\":" + PickupNum(resource.Read())
                + (kind == "spread" ? ",\"otherAmmo\":" + resource.OtherAmmo.ToString(Invariant) : "")
                + ",\"heartStock\":" + HeartDispenser.CurrentHalfHeartsStored.ToString(Invariant) + "}");
            CheckSyn(clean && removalSeen, "Missing cleanup or removal witness: " + tag);
            OwnFile(tag + "." + role + ".clean", tag);
            while (!SweepSignal(tag + "." + other + ".clean", tag)) yield return null;
        }
        // Dispose restores resources before either side closes this case.
        yield return null;
        OwnFile(tag + "." + role + ".restored", tag);
        while (!SweepSignal(tag + "." + other + ".restored", tag)) yield return null;
        EmitEvent("case_end", fields + ",\"status\":" + Quote(extraOk ? "ok" : "incomplete") + "}");
        PickupProbe("EndPickupAudio");
        OwnFile(tag + "." + role + ".end", tag);
        while (!SweepSignal(tag + "." + other + ".end", tag)) yield return null;
    }

    // Opt in through the *existing* pickup_sweep launch contract. No second launcher,
    // synthetic traffic, pose writes, client-side enemy spawns or injected damage.
    IEnumerable Regression4(EtgMultiplayerPlugin mod, PlayerController p, RoomHandler room)
    {
        sweepDeadline = SynNow + 8;
        if (role == "client") OwnFile("reg4-slot", Member(mod, "mySlot").ToString());
        string assigned;
        while ((assigned = PickupRead("reg4-slot")) == null) yield return null;
        int slot = Int32.Parse(assigned, Invariant);
        CheckSyn(slot > 0 && slot < 255, "Missing client slot");
        string[] bats = { BullatGuid, "2d4f8b5404614e7d8b235006acde427a",
            "b4666cb6ef4f4b038ba8924fd8adf38f", "7ec3e8146f634c559a7d58b19191cd43" };
        foreach (string guid in bats)
            foreach (object tick in RegressionEnemy(mod, p, room, "bat-" + guid, guid, null)) yield return null;

        InstallGlaiveWatch();
        foreach (string actor in new[] { "host", "client" })
            foreach (object tick in RegressionEnemy(mod, p, room, "glaive-" + actor,
                    "01972dee89fc4404a5c408d50007dad5", actor)) yield return null;
        if (Env("REGRESSION_5BUGS") == "1")
        {
            foreach (string kind in new[] { "boomerang", "homing" })
                foreach (object tick in RegressionEnemy(mod, p, room, kind + "-client",
                    "01972dee89fc4404a5c408d50007dad5", "client")) yield return null;
        }
        // The mask can create a companion; run these after both isolated target trials.
        foreach (string actor in new[] { "host", "client" })
            foreach (object tick in RegressionMask(mod, p, room, actor, actor == "host" ? 0 : slot)) yield return null;
        EmitEvent(Env("REGRESSION_5BUGS") == "1" ? "reg5_end" : "reg4_end", "{\"clientSlot\":" + slot + "}");
    }

    IEnumerable RegressionBarrier(string tag)
    {
        OwnFile(tag + "." + role, tag);
        while (!SweepSignal(tag + (role == "host" ? ".client" : ".host"), tag)) yield return null;
    }

    static int ReadSpriteFrame(tk2dSpriteAnimator animator, out tk2dSpriteAnimationClip clip)
    {
        // A replica may bind before its first pose. tk2d's getter dereferences the clip.
        clip = animator == null ? null : animator.CurrentClip;
        return clip != null && clip.frames != null && clip.frames.Length > 0 ? animator.CurrentFrame : -1;
    }

    // Sample the rendered root, not arbitrary animated children, desired frames or pose packets.
    void RegressionBody(string fields, tk2dBaseSprite body, tk2dSpriteAnimator animator,
        tk2dSpriteAnimation mask, string evidence = "reg4_body")
    {
        var clip = animator == null ? null : animator.CurrentClip;
        bool linked = body != null && animator != null && animator.Sprite == body;
        bool visible = linked && body.renderer != null && body.gameObject.activeInHierarchy
            && body.renderer.enabled && body.Collection != null;
        bool inLibrary = animator != null && animator.Library != null && animator.Library.clips != null
            && clip != null && Array.IndexOf(animator.Library.clips, clip) >= 0;
        bool legal = clip != null && clip.frames != null && clip.frames.Length > 0
            && (clip.wrapMode != tk2dSpriteAnimationClip.WrapMode.LoopSection
                || (clip.loopStart >= 0 && clip.loopStart < clip.frames.Length));
        int f = legal ? animator.CurrentFrame : -1;
        if (legal && clip.wrapMode == tk2dSpriteAnimationClip.WrapMode.Once && !animator.Playing && f == clip.frames.Length)
        {
            fields += ",\"terminalCursor\":" + f;
            f--;
        }
        bool valid = legal && f >= 0 && f < clip.frames.Length && clip.frames[f] != null;
        fields += ",\"visible\":" + SynBool(visible) + ",\"inLibrary\":" + SynBool(inLibrary)
            + ",\"simMs\":" + (long)(BraveTime.ScaledTimeSinceStartup * 1000f)
            + ",\"valid\":" + SynBool(valid) + ",\"invalidClip\":" + SynBool(clip != null && !valid);
        if (!visible || !valid)
        {
            EmitEvent(evidence, fields + ",\"currentFrame\":" + f + "}");
            return;
        }
        var expected = clip.frames[f];
        float fps = animator.ClipFps == 0 ? clip.fps : animator.ClipFps;
        Material material = body.renderer.sharedMaterial;
        EmitEvent(evidence, fields + ",\"body\":" + body.GetInstanceID() + ",\"animator\":" + animator.GetInstanceID()
            + ",\"wrap\":" + Quote(clip.wrapMode.ToString()) + ",\"loopStart\":" + clip.loopStart
            + ",\"texture\":" + SynBool(material != null && material.mainTexture != null)
            + ",\"library\":" + (animator.Library == null ? 0 : animator.Library.GetInstanceID())
            + ",\"masked\":" + SynBool(mask != null && animator.Library == mask)
            + ",\"clip\":" + Quote(clip.name) + ",\"frames\":" + clip.frames.Length
            + ",\"currentFrame\":" + f + ",\"spriteId\":" + body.spriteId + ",\"expectedId\":" + expected.spriteId
            + ",\"sameCollection\":" + SynBool(body.Collection == expected.spriteCollection)
            + ",\"fps\":" + PickupNum(fps) + ",\"playing\":" + SynBool(animator.Playing)
            + ",\"paused\":" + SynBool(animator.Paused) + "}");
    }

    sealed class RegressionTarget
    {
        public AIActor actor;
        public string guid;
        public int wire = -1;
    }

    IEnumerable BindRegressionTarget(EtgMultiplayerPlugin mod, RoomHandler room, string tag,
        RegressionTarget target, Vector2 hostAt, Vector2 peerAt, bool preload)
    {
        IDictionary states = (IDictionary)Member(mod, "enemyStates");
        if (role == "host")
        {
            string scan;
            IntVector2? at = null;
            if (preload)
            {
                // Place the dormant body nearer to the thrower than the valid target.
                // Without this challenge, a one-target throw can pass even with no filter.
                var cells = PickupCells(room, peerAt, new[] { 2f, 1.5f, 2.5f });
                // Challenge #284 along the approach, not behind the player. The
                // actual distances are still measured at the first native choice.
                if (tag == "homing-client-hidden") cells = cells.OrderBy(q => (q - hostAt).sqrMagnitude);
                foreach (Vector2 q in cells)
                    if (EnemyStandCell(GameManager.Instance.Dungeon, room, q.ToIntVector2())
                        && Vector2.Distance(q, hostAt) >= 2 && Vector2.Distance(q, peerAt) < Vector2.Distance(hostAt, peerAt))
                    { at = q.ToIntVector2(); break; }
            }
            else if (tag == "boomerang-client" || tag == "homing-client")
            {
                foreach (Vector2 q in PickupCells(room, peerAt, new[] { 4f, 4.5f, 5f }))
                    if (EnemyStandCell(GameManager.Instance.Dungeon, room, q.ToIntVector2())
                        && Vector2.Distance(q, hostAt) >= 2 && Vector2.Distance(q, peerAt) >= 3.5f)
                    { at = q.ToIntVector2(); break; }
            }
            else at = FindSafeEnemyCell(room, hostAt, peerAt, IntVector2.One, true, out scan);
            if (!at.HasValue) throw new TimeoutException("No clear regression cell for " + tag);
            if (preload)
            {
                var data = new PrototypePlacedObjectData { enemyBehaviourGuid = target.guid,
                    fieldData = new List<PrototypePlacedObjectFieldData>() };
                var go = (GameObject)ArenaCall(room, "PreloadReinforcementObject", data, at.Value - room.area.basePosition, true);
                target.actor = go == null ? null : go.GetComponent<AIActor>();
                CheckSyn(target.actor != null && target.actor.IsInReinforcementLayer && !go.activeInHierarchy,
                    "Native reinforcement preload did not leave a dormant enemy");
                target.actor.IsGone = true;
                target.actor.specRigidbody.CollideWithOthers = false;
            }
            else
            {
                target.actor = AIActor.Spawn(EnemyDatabase.GetOrLoadByGuid(target.guid), at.Value, room, false);
                CheckSyn(target.actor != null, "Native spawn failed: " + tag);
                if (!tag.StartsWith("bat-", StringComparison.Ordinal) && target.actor.behaviorSpeculator != null)
                    target.actor.behaviorSpeculator.enabled = false; // stationary normal target; no health/collision overrides
            }
            while (target.wire < 0)
            {
                if (target.actor == null || SynNow > sweepDeadline) throw new TimeoutException("Missing host enemy binding: " + tag);
                foreach (DictionaryEntry pair in states)
                    if (ReferenceEquals(Member(pair.Value, "actor"), target.actor)) { target.wire = (int)pair.Key; break; }
                if (target.wire < 0) yield return null;
            }
            OwnFile(tag + ".wire", target.wire.ToString(Invariant));
        }
        else
        {
            string value;
            while ((value = PickupRead(tag + ".wire")) == null) yield return null;
            target.wire = Int32.Parse(value, Invariant);
        }
        while (true)
        {
            if (SynNow >= sweepDeadline) throw new TimeoutException("Incomplete paired enemy binding: " + tag);
            object state = states[target.wire];
            AIActor a = state == null ? null : Member(state, "actor") as AIActor;
            if (a != null && a.EnemyGuid == target.guid && a.GetComponent<NativeEnemyQuarantine>() == null
                && a.specRigidbody != null && a.healthHaver != null && !a.healthHaver.IsDead
                && GameManager.Instance.Dungeon.GetRoomFromPosition(((Vector2)a.transform.position).ToIntVector2()) == room
                && (preload ? !a.gameObject.activeInHierarchy && a.IsGone : a.gameObject.activeInHierarchy && !a.IsGone
                    && (tag.StartsWith("bat-", StringComparison.Ordinal) || CanCollide(a))))
            {
                CheckSyn(role == "client" || a == target.actor, "Host enemy binding changed");
                target.actor = a;
                break;
            }
            yield return null;
        }
        EmitEvent("reg4_target", "{\"tag\":" + Quote(tag) + ",\"guid\":" + Quote(target.guid) + ",\"wire\":" + target.wire
            + ",\"object\":" + target.actor.GetInstanceID() + ",\"registered\":" + SynBool(!EnemyRoomUnregistered(room, target.actor))
            + ",\"preloaded\":" + SynBool(target.actor.IsInReinforcementLayer)
            + ",\"active\":" + SynBool(target.actor.gameObject.activeInHierarchy) + ",\"gone\":" + SynBool(target.actor.IsGone)
            + ",\"collidable\":" + SynBool(CanCollide(target.actor)) + "}");
    }

    static bool CanCollide(AIActor a)
    {
        return a != null && a.gameObject.activeInHierarchy && a.specRigidbody != null
            && a.specRigidbody.enabled && a.specRigidbody.CollideWithOthers;
    }

    IEnumerable RegressionEnemy(EtgMultiplayerPlugin mod, PlayerController p, RoomHandler room, string tag, string guid, string actor)
    {
        SSSafeRoom(p, room);
        sweepDeadline = SynNow + 22;
        string fields = "{\"tag\":" + Quote(tag);
        EmitEvent("reg4_case_begin", fields + "}");
        OwnFile(tag + ".position." + role, SSPosition(p.CenterPosition));
        string other;
        while ((other = PickupRead(tag + ".position." + (role == "host" ? "client" : "host"))) == null) yield return null;
        var main = new RegressionTarget { guid = guid };
        var hidden = new RegressionTarget { guid = "05cb719e0178478685dc610f8b3e8bfc" };
        bool host = role == "host";
        int damageEvents = 0;
        float measuredHp = -1;
        HealthHaver.OnDamagedEvent onDamage = delegate(float remaining, float maximum, CoreDamageTypes types,
            DamageCategory category, Vector2 direction) { damageEvents++; measuredHp = remaining; };
        try
        {
            foreach (object tick in BindRegressionTarget(mod, room, tag, main, p.CenterPosition, SSParsePosition(other), false))
                yield return null;
            if (actor != null)
                foreach (object tick in BindRegressionTarget(mod, room, tag + "-hidden", hidden,
                        main.actor.CenterPosition, actor == role ? p.CenterPosition : SSParsePosition(other), true))
                    yield return null;
            foreach (object tick in RegressionBarrier(tag + ".bound")) yield return null;
            if (actor == null)
            {
                double stop = SynNow + 1.6;
                while (SynNow < stop && main.actor != null && !main.actor.healthHaver.IsDead)
                {
                    object state = ((IDictionary)Member(mod, "enemyStates"))[main.wire];
                    if (state == null || !ReferenceEquals(Member(state, "actor"), main.actor)) break;
                    RegressionBody(fields + ",\"wire\":" + main.wire + ",\"object\":" + main.actor.GetInstanceID(),
                        main.actor.sprite, main.actor.spriteAnimator, null);
                    yield return null;
                }
            }
            else
            {
                float before = main.actor.healthHaver.GetCurrentHealth();
                float beforeHidden = hidden.actor.healthHaver.GetCurrentHealth();
                if (host) main.actor.healthHaver.OnDamaged += onDamage;
                foreach (object tick in RegressionBarrier(tag + ".armed")) yield return null;
                if (role == actor)
                {
                    IEnumerable trial = tag.StartsWith("glaive-", StringComparison.Ordinal)
                        ? FireRegressionGlaive(p, room, main.actor, hidden.actor, fields)
                        : TargetItem(p, main.actor, hidden.actor, fields, tag == "boomerang-client" ? 448 : 284);
                    foreach (object tick in trial) yield return null;
                    OwnFile(tag + ".fired", tag);
                }
                else while (!SweepSignal(tag + ".fired", tag)) yield return null;
                double settle = SynNow + .8;
                while (SynNow < settle) yield return null;
                if (host)
                {
                    // Despawn alone is never a damage witness.
                    float after = main.actor == null ? measuredHp : main.actor.healthHaver.GetCurrentHealth();
                    EmitEvent("reg4_health", fields + ",\"wire\":" + main.wire
                        + ",\"before\":" + PickupNum(before) + ",\"after\":" + PickupNum(after)
                        + ",\"damageEvents\":" + damageEvents
                        + ",\"hiddenDamaged\":" + SynBool(hidden.actor != null
                            && hidden.actor.healthHaver.GetCurrentHealth() < beforeHidden)
                        + ",\"hiddenDormant\":" + SynBool(hidden.actor != null && hidden.actor.IsGone
                            && !hidden.actor.gameObject.activeInHierarchy && !CanCollide(hidden.actor)) + "}");
                }
            }
            foreach (object tick in RegressionBarrier(tag + ".observed")) yield return null;
        }
        finally
        {
            if (host && hidden.actor != null)
            {
                if (!EnemyRoomUnregistered(room, hidden.actor)) room.DeregisterEnemy(hidden.actor, true);
                UnityEngine.Object.Destroy(hidden.actor.gameObject);
            }
            if (host && main.actor != null)
            {
                if (actor != null) main.actor.healthHaver.OnDamaged -= onDamage;
                if (!main.actor.healthHaver.IsDead) main.actor.EraseFromExistence(true);
            }
        }
        double until = SynNow + 4;
        while ((main.actor != null || hidden.actor != null) && SynNow < until) yield return null;
        EmitEvent("reg4_case_end", fields + ",\"clean\":" + SynBool(main.actor == null && hidden.actor == null
            && EnemyRoomUnregistered(room, main.actor) && (actor == null || EnemyRoomUnregistered(room, hidden.actor))) + "}");
        foreach (object tick in RegressionBarrier(tag + ".end")) yield return null;
    }

    // Observe the actual queue after target selection and before every steering tick.
    // Only the actor's #656 PostProcessProjectile instance can contribute a hit.
    sealed class GlaiveWatch
    {
        public AIActor normal, hidden;
        public PlayerController player;
        public Projectile shot;
        public int count, id, gathers, moves, first, hits, hiddenQueued, unexpected;
        public bool ended, owner, invalidFixture, nearer;
        public double start, finish;

        public void Created(Projectile projectile)
        {
            if (++count != 1 || !(projectile is BoomerangProjectile)) return;
            Track(projectile);
        }

        void Track(Projectile projectile)
        {
            shot = projectile;
            id = shot.GetInstanceID();
            owner = shot.Owner == player;
            start = Time.realtimeSinceStartup;
            shot.OnDestruction += Ended;
            shot.OnHitEnemy += Hit;
        }
        public void Ended(Projectile projectile)
        {
            if (ReferenceEquals(projectile, shot)) { ended = true; finish = Time.realtimeSinceStartup; }
        }
        public void Hit(Projectile projectile, SpeculativeRigidbody body, bool killed)
        {
            if (ReferenceEquals(projectile, shot) && body != null && ReferenceEquals(body.aiActor, normal)) hits++;
            if (ReferenceEquals(projectile, shot) && body != null && ReferenceEquals(body.aiActor, hidden)) hiddenQueued++;
        }
        public void Observe(bool gather)
        {
            if (gather)
            {
                gathers++;
                if (normal != null && hidden != null)
                {
                    Vector2 from = ((BoomerangProjectile)shot).UsesMouseAimPoint ?
                        (Vector2)player.unadjustedAimPoint : (Vector2)shot.transform.position;
                    nearer = (hidden.CenterPosition - from).sqrMagnitude < (normal.CenterPosition - from).sqrMagnitude;
                }
            }
            else moves++;
            if (hidden == null || hidden.gameObject.activeInHierarchy || !hidden.IsGone || CanCollide(hidden))
                invalidFixture = true;
            var queue = (Queue<AIActor>)Member(shot, "RemainingEnemiesToHit");
            if (gather && queue.Count > 0 && queue.Peek() != null) first = queue.Peek().GetInstanceID();
            foreach (AIActor a in queue)
                if (ReferenceEquals(a, hidden)) hiddenQueued++;
                else if (!ReferenceEquals(a, normal)) unexpected++;
        }
    }

    static GlaiveWatch glaiveWatch;

    static void GlaiveGathered(BoomerangProjectile __instance)
    {
        if (glaiveWatch != null && ReferenceEquals(glaiveWatch.shot, __instance)) glaiveWatch.Observe(true);
    }
    static void GlaiveMoving(BoomerangProjectile __instance)
    {
        if (glaiveWatch != null && ReferenceEquals(glaiveWatch.shot, __instance)) glaiveWatch.Observe(false);
    }
    static void GlaiveCollision(BoomerangProjectile __instance, CollisionData __0)
    {
        if (glaiveWatch != null && ReferenceEquals(glaiveWatch.shot, __instance))
            glaiveWatch.Hit(__instance, __0.OtherRigidbody, false);
    }
    static void InstallGlaiveWatch()
    {
        var h = new Harmony("etg.testlab.driver.regression4");
        var gathered = new HarmonyMethod(typeof(EtgLabDriver), "GlaiveGathered");
        gathered.priority = Priority.Last;
        h.Patch(AccessTools.Method(typeof(BoomerangProjectile), "GatherTargetEnemies"), null, gathered);
        h.Patch(AccessTools.Method(typeof(BoomerangProjectile), "Move"),
            new HarmonyMethod(typeof(EtgLabDriver), "GlaiveMoving"));
        h.Patch(AccessTools.Method(typeof(BoomerangProjectile), "HandleRigidbodyCollision"), null,
            new HarmonyMethod(typeof(EtgLabDriver), "GlaiveCollision"));
        InstallSweepGuard();
    }

    IEnumerable TargetItem(PlayerController p, AIActor normal, AIActor hidden, string fields, int id)
    {
        var w = id == 448 ? new GlaiveWatch { normal = normal, hidden = hidden, player = p } : null;
        Vector2? aim = p.forceAimPoint;
        var before = p.activeItems.ToArray();
        var passives = p.passiveItems.ToArray();
        int selected = (int)SelectedItemIndexField.GetValue(p);
        var capacity = new StatModifier { statToBoost = PlayerStats.StatType.AdditionalItemCapacity,
            modifyType = StatModifier.ModifyMethod.ADDITIVE, amount = 1 };
        Gun originalGun = p.CurrentGun, gun = originalGun;
        var inv = p.inventory;
        CheckSyn(!p.HasPassiveItem(id) && !p.HasActiveItem(id), "Pre-owned target item");
        bool acquired = false, used = false;
        try
        {
            if (id == 448)
            {
                glaiveWatch = w;
                p.ownerlessStatModifiers.Add(capacity);
                p.stats.RecalculateStats(p, false, false);
            }
            else
            {
                PickupProbe("InstallHoming");
                // A single-shot ordinary projectile gives #284 its native low-rate
                // chance scalar. Never edit the chance, RNG, projectile or target HP.
                if (!inv.ContainsGun(12) && (inv.maxGuns <= 0 || inv.GunCountModified < inv.maxGuns))
                {
                    Gun prefab = PickupObjectDatabase.GetById(12) as Gun;
                    CheckSyn(prefab != null && prefab.PickupObjectId == 12, "Missing #284 fixture prefab");
                    gun = inv.AddGunToInventory(prefab, true);
                    CheckSyn(gun != null && gun != prefab && gun == p.CurrentGun && gun.CurrentOwner == p,
                        "Missing #284 test gun clone");
                }
            }
            LootEngine.GivePrefabToPlayer(PickupObjectDatabase.GetById(id).gameObject, p);
            p.forceAimPoint = id == 448 ? hidden.CenterPosition : normal.CenterPosition;
            double ready = SynNow + .6;
            while (SynNow < ready) yield return null;
            if (id == 448)
            {
                var item = p.activeItems.OfType<SpawnObjectPlayerItem>().SingleOrDefault(a => a.PickupObjectId == id);
                acquired = item != null;
                if (acquired)
                {
                    SelectedItemIndexField.SetValue(p, p.activeItems.IndexOf(item));
                    if (p.CurrentItem == item && item.CanBeUsed(p))
                    {
                        UseItemMethod.Invoke(p, null);
                        used = true;
                        GameObject go = Member(item, "spawnedPlayerObject") as GameObject;
                        if (go != null && w.count == 0)
                        {
                            var shot = go.GetComponentInChildren<BoomerangProjectile>();
                            if (shot != null) w.Created(shot);
                        }
                    }
                }
            }
            else
            {
                var item = p.passiveItems.OfType<HomingBulletsPassiveItem>().SingleOrDefault(a => a.PickupObjectId == id);
                acquired = item != null;
                PickupProbe("BeginHoming", p, gun, item, normal, hidden);
                double attempts = SynNow + 4;
                while (acquired && gun != null && gun == p.CurrentGun && CanCollide(normal)
                    && !normal.healthHaver.IsDead && SynNow < attempts && !(bool)PickupProbe("HomingBound"))
                {
                    if (gun.Attack() == Gun.AttackResult.Success) used = true;
                    gun.CeaseAttack();
                    if ((bool)PickupProbe("HomingBound")) break;
                    double delay = SynNow + .18;
                    while (SynNow < delay) yield return null;
                }
            }
            double limit = SynNow + 6;
            if (id == 284)
            {
                if ((bool)PickupProbe("HomingBound"))
                    while (SynNow < limit && !(bool)PickupProbe("HomingRetired")) yield return null;
            }
            else while (used && (!w.ended || (w.shot != null && w.shot.gameObject.activeInHierarchy)) && SynNow < limit)
                yield return null;
            string proof = id == 284 ? (string)PickupProbe("HomingResult")
                : ",\"shotId\":" + w.id + ",\"owned\":" + SynBool(w.owner)
                + ",\"gathers\":" + w.gathers + ",\"moves\":" + w.moves + ",\"first\":" + w.first
                + ",\"hiddenNearer\":" + SynBool(w.nearer) + ",\"hiddenQueued\":" + w.hiddenQueued
                + ",\"unexpected\":" + w.unexpected + ",\"normalHit\":" + SynBool(w.hits > 0)
                + ",\"fixture\":" + SynBool(!w.invalidFixture) + ",\"retired\":"
                + SynBool(w.ended && (w.shot == null || !w.shot.gameObject.activeInHierarchy));
            EmitEvent("reg4_selector", fields + ",\"pickupId\":" + id + ",\"acquired\":" + SynBool(acquired)
                + ",\"used\":" + SynBool(used) + proof + "}");
        }
        finally
        {
            glaiveWatch = null;
            p.forceAimPoint = aim;
            if (id == 284) PickupProbe("EndHoming");
            else if (w.shot != null) { w.shot.OnHitEnemy -= w.Hit; w.shot.OnDestruction -= w.Ended; }
            if (id == 448 && p.HasActiveItem(id)) p.RemoveActiveItem(id);
            if (id == 284 && p.HasPassiveItem(id)) p.RemovePassiveItem(id);
            if (gun != null && gun != originalGun && inv.AllGuns.Contains(gun))
            {
                inv.DestroyGun(gun);
                if (p.CurrentGun != originalGun && inv.AllGuns.Contains(originalGun) && inv.AllGuns.Contains(p.CurrentGun))
                    inv.ChangeGun(inv.AllGuns.IndexOf(originalGun) - inv.AllGuns.IndexOf(p.CurrentGun));
            }
            p.ownerlessStatModifiers.Remove(capacity);
            p.stats.RecalculateStats(p, false, false);
            SelectedItemIndexField.SetValue(p, selected);
        }
        CheckSyn(before.SequenceEqual(p.activeItems) && passives.SequenceEqual(p.passiveItems)
            && (id != 284 || (p.CurrentGun == originalGun && (gun == originalGun || !inv.AllGuns.Contains(gun)))),
            "Target item or gun fixture not retired");
    }

    IEnumerable FireRegressionGlaive(PlayerController p, RoomHandler room, AIActor normal, AIActor hidden, string fields)
    {
        Gun prefab = PickupObjectDatabase.GetById(656) as Gun;
        GunInventory inv = p.inventory;
        CheckSyn(prefab != null && !inv.ContainsGun(656) && (inv.maxGuns <= 0 || inv.GunCountModified < inv.maxGuns),
            "Need a free #656 inventory slot");
        Gun gun = inv.AddGunToInventory(prefab, true);
        CheckSyn(gun != null && gun != prefab && gun.PickupObjectId == 656 && gun == p.CurrentGun, "Missing equipped #656");
        Vector2? savedAim = p.forceAimPoint;
        var w = new GlaiveWatch { normal = normal, hidden = hidden, player = p };
        try
        {
            gun.PostProcessProjectile += w.Created;
            glaiveWatch = w;
            p.forceAimPoint = hidden.CenterPosition;
            double readyAt = SynNow + .65;
            while (SynNow < readyAt) yield return null;
            bool fixture = p.CurrentRoom == room && CanCollide(normal) && !normal.IsGone
                && !normal.healthHaver.IsDead && hidden != null && !hidden.gameObject.activeInHierarchy && hidden.IsGone;
            float charge = gun.DefaultModule.chargeProjectiles.Where(x => x != null && x.Projectile != null)
                .Max(x => x.ChargeTime);
            sweepHoldGun = gun;
            gun.Attack();
            float chargeUntil = Time.time + charge + .35f;
            while (Time.time < chargeUntil && SynNow < sweepDeadline && w.count == 0)
            {
                gun.ContinueAttack();
                yield return null;
            }
            sweepHoldGun = null;
            gun.CeaseAttack();
            double due = SynNow + 6;
            while ((!w.ended || (w.shot != null && w.shot.gameObject.activeInHierarchy)) && SynNow < due)
                yield return null;
            bool retired = w.ended && (w.shot == null || !w.shot.gameObject.activeInHierarchy);
            EmitEvent("reg4_glaive", fields + ",\"gunId\":" + gun.PickupObjectId + ",\"shotId\":" + w.id
                + ",\"owned\":" + SynBool(w.owner) + ",\"count\":" + w.count + ",\"gathers\":" + w.gathers
                + ",\"moves\":" + w.moves + ",\"first\":" + w.first + ",\"normalHit\":" + SynBool(w.hits > 0)
                + ",\"hiddenNearer\":" + SynBool(w.nearer)
                + ",\"hiddenQueued\":" + w.hiddenQueued + ",\"unexpected\":" + w.unexpected
                + ",\"fixture\":" + SynBool(fixture && !w.invalidFixture) + ",\"retired\":" + SynBool(retired)
                + ",\"flightMs\":" + (w.ended ? (int)((w.finish - w.start) * 1000) : -1) + "}");
        }
        finally
        {
            sweepHoldGun = null;
            p.forceAimPoint = savedAim;
            glaiveWatch = null;
            if (w.shot != null) { w.shot.OnHitEnemy -= w.Hit; w.shot.OnDestruction -= w.Ended; }
            if (gun != null && inv.AllGuns.Contains(gun))
            {
                gun.PostProcessProjectile -= w.Created;
                inv.DestroyGun(gun);
            }
        }
    }

    static Vector2 MaskWalkGoal(RoomHandler room, Vector2 start)
    {
        foreach (Vector2 dir in PickupDirections)
        {
            bool safe = true;
            for (int i = 1; i <= 12; i++)
                if (!EnemyStandCell(GameManager.Instance.Dungeon, room, (start + dir * (i * .5f)).ToIntVector2()))
                { safe = false; break; }
            if (safe) return start + dir * 5.5f;
        }
        throw new TimeoutException("No clear #607 walk/roll lane");
    }

    IEnumerable RegressionMask(EtgMultiplayerPlugin mod, PlayerController p, RoomHandler room, string actor, int slot)
    {
        string tag = "mask-" + actor;
        bool extended = scenario == "item_sweep" || Env("REGRESSION_5BUGS") == "1";
        bool acting = role == actor;
        sweepDeadline = SynNow + 22;
        string fields = "{\"tag\":" + Quote(tag) + ",\"slot\":" + slot;
        EmitEvent("reg4_case_begin", fields + "}");
        var prefab = PickupObjectDatabase.GetById(607) as BankMaskItem;
        CheckSyn(prefab != null && prefab.OverrideAnimLib != null && !p.HasPassiveItem(607), "Invalid #607 baseline");
        Vector2 start = p.CenterPosition, goal = acting ? MaskWalkGoal(room, start) : start;
        BankMaskItem mask = null;
        float walked = 0;
        bool picked = false, rolled = false, dropped = false;
        try
        {
            foreach (string stage in extended ? new[] { "base", "wear", "walk", "roll", "restore", "rewalk" }
                                              : new[] { "base", "wear", "walk", "roll", "restore" })
            {
                foreach (object tick in RegressionBarrier(tag + "." + stage + ".ready")) yield return null;
                string done = tag + "." + stage + ".done";
                if (acting)
                {
                    if (stage == "wear")
                    {
                        LootEngine.GivePrefabToPlayer(prefab.gameObject, p);
                        mask = p.passiveItems.OfType<BankMaskItem>().SingleOrDefault(x => x.PickupObjectId == 607);
                        picked = mask != null && mask != prefab && p.OverrideAnimationLibrary == prefab.OverrideAnimLib;
                    }
                    if (stage == "roll") rolled = p.ForceStartDodgeRoll((start - p.CenterPosition).normalized);
                    if (stage == "restore" && mask != null)
                    {
                        DebrisObject drop = p.DropPassiveItem(mask);
                        dropped = drop != null && !p.HasPassiveItem(607) && p.OverrideAnimationLibrary == null;
                        if (extended && dropped) UnityEngine.Object.Destroy(drop.gameObject);
                    }
                    bool sawRoll = false;
                    bool walking = stage == "walk" || stage == "rewalk";
                    double until = SynNow + (walking ? 1.15 : stage == "roll" ? 1.05 : .8);
                    while (SynNow < until)
                    {
                        CheckSyn(p.CurrentRoom == room, "Left mask fixture room");
                        if (walking)
                        {
                            Move(p, goal);
                            walked = Mathf.Max(walked, Vector2.Distance(start, p.CenterPosition));
                        }
                        if (stage == "roll" && p.IsDodgeRolling) sawRoll = true;
                        yield return null;
                    }
                    if (walking) Release();
                    if (stage == "roll") rolled &= sawRoll;
                    if (extended)
                        RegressionBody(fields + ",\"stage\":" + Quote(stage) + ",\"requestedMask\":"
                            + SynBool(p.OverrideAnimationLibrary == prefab.OverrideAnimLib), p.sprite, p.spriteAnimator,
                            prefab.OverrideAnimLib, "reg4_actor_pose");
                    OwnFile(done, tag);
                }
                else
                {
                    while (!SweepSignal(done, tag))
                    {
                        var ghost = ((IDictionary)Member(mod, "ghosts"))[slot] as GameObject;
                        object body = ((IDictionary)Member(mod, "ghostBodies"))[slot];
                        if (ghost != null && body != null && ReferenceEquals(Member(body, "ghost"), ghost))
                            RegressionBody(fields + ",\"stage\":" + Quote(stage) + ",\"ghost\":" + ghost.GetInstanceID(),
                                (tk2dBaseSprite)Member(body, "animatorSprite"), (tk2dSpriteAnimator)Member(body, "animator"),
                                prefab.OverrideAnimLib);
                        else if (extended)
                            EmitEvent("reg4_body", fields + ",\"stage\":" + Quote(stage) + ",\"visible\":false}");
                        yield return null;
                    }
                }
            }
            if (acting)
                EmitEvent("reg4_mask", fields + ",\"pickupId\":607,\"picked\":" + SynBool(picked)
                    + ",\"distance\":" + PickupNum(walked) + ",\"rolled\":" + SynBool(rolled)
                    + ",\"dropped\":" + SynBool(dropped) + "}");
        }
        finally { Release(); }
        EmitEvent("reg4_case_end", fields + ",\"clean\":" + SynBool(!p.HasPassiveItem(607)) + "}");
        foreach (object tick in RegressionBarrier(tag + ".end")) yield return null;
    }

    IEnumerator itemRun;
    static readonly MethodInfo UseItemMethod = typeof(PlayerController).GetMethod("UseItem",
        BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, Type.EmptyTypes, null);
    static readonly FieldInfo SelectedItemIndexField = typeof(PlayerController).GetField("m_selectedItemIndex",
        BindingFlags.Instance | BindingFlags.NonPublic);

    // Opt-in companion evidence uses the actual sync route: slot-0 actor proxies,
    // except Portable Turret, whose native AI body uses ordinary enemy replication.
    IEnumerator companionRun;
    string companionFields;
    string[] companionGuids = new string[0];
    int[] companionWires = new int[0];
    int companionSamples;

    string CompanionCaseData(bool retired, string status, string detail)
    {
        return companionFields + ",\"actorGuids\":[" + String.Join(",", companionGuids.Select(Quote).ToArray())
            + "],\"wireIds\":[" + String.Join(",", companionWires.Select(w => w.ToString(Invariant)).ToArray())
            + "],\"visibleSamples\":" + companionSamples + ",\"retired\":" + SynBool(retired)
            + ",\"status\":" + Quote(status) + ",\"detail\":" + Quote(detail) + "}";
    }

    void CompanionSweep(EtgMultiplayerPlugin mod, PlayerController p)
    {
        try
        {
            if (companionRun == null) { sweepDeadline = SynNow + 16; companionRun = CompanionCases(mod, p).GetEnumerator(); }
            if (!(bool)Member(mod, "sessionStarted") || SynNow > sweepDeadline)
                throw new TimeoutException("Companion fixture lost its session or timed out.");
            if (!companionRun.MoveNext()) Done();
        }
        catch (Exception e)
        {
            try { if (companionRun is IDisposable) ((IDisposable)companionRun).Dispose(); }
            finally { companionRun = null; Release(); }
            if (companionFields != null)
                EmitEvent("companion_case_end", CompanionCaseData(false, "incomplete", e.GetBaseException().Message));
            Failed(e);
        }
    }

    static IDictionary CompanionHostViews(EtgMultiplayerPlugin mod)
    { return ((IDictionary)Member(mod, "companionProxies"))[0] as IDictionary; }

    static object CompanionEvidenceRow(EtgMultiplayerPlugin mod, AIActor actor, string guid, int wire, bool host, bool turret)
    {
        if (turret)
        {
            IDictionary states = (IDictionary)Member(mod, "enemyStates");
            if (!host)
            {
                object s = states[wire];
                return s != null && (string)Member(s, "guid") == guid && (ushort)Member(s, "wireId") == wire
                    && (int)Member(s, "floor") == (int)Member(mod, "myFloor")
                    && (Member(s, "replica") as Component) != null ? s : null;
            }
            return states.Values.Cast<object>().SingleOrDefault(s => ReferenceEquals(Member(s, "actor"), actor)
                && (string)Member(s, "guid") == guid && (int)Member(s, "floor") == (int)Member(mod, "hostFloorCounter"));
        }
        if (host)
            return ((IList)Member(mod, "companionLocalLive")).Cast<object>().SingleOrDefault(s =>
                (byte)Member(s, "kind") == 1 && ReferenceEquals(Member(s, "target"), actor)
                && (string)Member(s, "guid") == guid && !(bool)Member(s, "definitionUnresolved"));
        IDictionary map = CompanionHostViews(mod);
        object row = map == null ? null : map[(uint)wire];
        if (row == null || !(bool)AccessTools.Method(typeof(EtgMultiplayerPlugin), "CompanionCursorCurrent")
                .Invoke(mod, new object[] { 0 })) return null;
        return (int)Member(row, "slot") == 0 && (uint)Member(row, "key") == (uint)wire
            && (byte)Member(row, "kind") == 1 && (bool)Member(row, "hasDefinition")
            && (string)Member(row, "guid") == guid ? row : null;
    }

    static bool CompanionDrawable(GameObject go)
    {
        return go != null && go.activeInHierarchy && go.GetComponentsInChildren<tk2dBaseSprite>(false).Any(s =>
            s != null && s.enabled && s.spriteId >= 0 && s.renderer != null
            && s.renderer.enabled && s.renderer.gameObject.activeInHierarchy);
    }

    IEnumerable CompanionCases(EtgMultiplayerPlugin mod, PlayerController p)
    {
        string[] names = { "simple_turtle", "portable_turret", "gatling_gull", "payday" };
        string raw = Env("COMPANION_CASES") ?? "";
        string[] cases = raw.Trim().Length == 0 ? names : raw.Split(',').Select(x => x.Trim()).ToArray();
        if (cases.Distinct().Count() != cases.Length || cases.Any(x => !names.Contains(x)))
            throw new InvalidOperationException("Bad ETG_LAB_COMPANION_CASES.");
        bool host = role == "host";
        // floor1_loaded precedes elevator arrival and the peer's gameplay/load ACK.
        double warm = SynNow + 2.5;
        sweepDeadline = SynNow + 30;
        string receipt;
        while (SynNow < warm || p.IsInputOverridden || p.IsFalling
            || (receipt = ArenaFloorReceipt(mod, "tt_castle")) == null
            || p.CurrentRoom != GameManager.Instance.Dungeon.data.Entrance || p.CurrentRoom.IsSealed)
            yield return null;
        RoomHandler room = p.CurrentRoom;
        foreach (object tick in NpcBarrier("companion-floor", receipt)) yield return tick;
        uint epoch = (uint)Member(mod, "sessionEpoch");
        int floor = Floor();
        SSSafeRoom(p, room);
        sweepDeadline = SynNow + 16;
        foreach (object tick in NpcBarrier("companion-room", floor + "|" + epoch + "|" + SSRoomKey(room)
            + "|" + String.Join(",", cases))) yield return tick;
        foreach (string id in cases)
        {
            SSSafeRoom(p, room);
            bool turret = id == "portable_turret", ticket = id == "gatling_gull", payday = id == "payday";
            int[] items = payday ? new[] { 607, 605, 625 } : new[] { turret ? 201 : ticket ? 320 : 645 };
            companionGuids = payday ? new[] { "2976522ec560460c889d11bb54fbe758", "41ab10778daf4d3692e2bc4b370ab037",
                "45f5291a60724067bd3ccde50f65ac22" } : new[] { turret ? "998807b57e454f00a63d67883fcf90d6"
                : ticket ? "538669d3b2cd4edca2e3699812bcf2b6" : "cc9c41aa8c194e17b44ac45f993dd212" };
            companionWires = new int[0];
            companionSamples = 0;
            companionFields = "{\"caseId\":" + Quote(id) + ",\"ownerSlot\":0,\"route\":"
                + Quote(turret ? "enemy" : "companion") + ",\"floor\":" + floor + ",\"epoch\":" + epoch;
            EmitEvent("companion_case_begin", CompanionCaseData(false, "started", ""));
            sweepDeadline = SynNow + 55;
            foreach (object tick in NpcBarrier(id + "-companion-ready", companionFields)) yield return tick;
            GameObject[] seen = new GameObject[companionGuids.Length];
            AIActor[] actors = new AIActor[seen.Length];
            AIActor target = null;
            PortableTurretController nativeTurret = null;
            bool cleanup = false, nativeUse = false;
            StatModifier cap = null;
            AIActor[] prior = p.companions.ToArray();
            PassiveItem[] pass = p.passiveItems.ToArray();
            PlayerItem[] active = p.activeItems.ToArray();
            PlayerItem cur = p.CurrentItem;
            Action remove = delegate {
                foreach (PassiveItem item in p.passiveItems.ToArray())
                    if (item != null && items.Contains(item.PickupObjectId) && !pass.Contains(item))
                        p.RemovePassiveItem(item.PickupObjectId);
                foreach (PlayerItem item in p.activeItems.ToArray())
                    if (item != null && items.Contains(item.PickupObjectId) && !active.Contains(item))
                        p.RemoveActiveItem(item.PickupObjectId);
                if (cap != null) { p.ownerlessStatModifiers.Remove(cap); cap = null; }
                if (cur != null && p.activeItems.Contains(cur) && SelectedItemIndexField != null)
                    SelectedItemIndexField.SetValue(p, p.activeItems.IndexOf(cur));
                p.stats.RecalculateStats(p, false, false);
            };
            try
            {
                uint binding = 0;
                if (host)
                {
                    if (items.Any(p.HasPickupID) || prior.Any(a => a != null && companionGuids.Contains(a.EnemyGuid)))
                        throw new TimeoutException("Pre-existing fixture item or companion.");
                    binding = (uint)AccessTools.Method(typeof(EtgMultiplayerPlugin), "LocalOriginBinding").Invoke(mod, null);
                    if (binding == 0) throw new TimeoutException("No host owner binding.");
                    if (turret || ticket || payday)
                    {
                        cap = new StatModifier { statToBoost = PlayerStats.StatType.AdditionalItemCapacity,
                            modifyType = StatModifier.ModifyMethod.ADDITIVE, amount = 2f };
                        p.ownerlessStatModifiers.Add(cap);
                        p.stats.RecalculateStats(p, false, false);
                    }
                    foreach (int item in items)
                    {
                        PickupObject prefab = PickupObjectDatabase.GetById(item);
                        if (prefab == null || (item == 607 && !(prefab is BankMaskItem))
                            || (item == 605 && !(prefab is BankBagItem)) || (item == 625 && !(prefab is PaydayDrillItem)))
                            throw new TimeoutException("Missing/wrong native pickup " + item);
                        LootEngine.GivePrefabToPlayer(prefab.gameObject, p);
                        if (!p.HasPickupID(item)) throw new TimeoutException("Native pickup failed " + item);
                    }
                    if (turret || ticket)
                    {
                        PlayerItem item = p.activeItems.Single(a => a.PickupObjectId == items[0]);
                        SpawnObjectPlayerItem gun = item as SpawnObjectPlayerItem;
                        ActiveSummonItem summon = item as ActiveSummonItem;
                        // #201 resolves enemyGuidToSpawn inside DoSpawn; objectToSpawn starts empty.
                        if (turret && (gun == null || (String.IsNullOrEmpty(gun.enemyGuidToSpawn)
                            ? gun.objectToSpawn == null : gun.enemyGuidToSpawn != companionGuids[0])))
                            throw new TimeoutException("Missing or mismatched #201 turret source.");
                        if (ticket && (summon == null || summon.CompanionGuid != companionGuids[0]))
                            throw new TimeoutException("Missing or mismatched #320 Ticket companion.");
                        if (ticket || gun.RequireEnemiesInRoom)
                        {
                            AIActor template = EnemyDatabase.GetOrLoadByGuid("01972dee89fc4404a5c408d50007dad5");
                            Vector2 origin = p.CenterPosition;
                            IntVector2? at = room.GetNearestAvailableCell(origin + Vector2.right * 6f,
                                new IntVector2(2, 2), CellTypes.FLOOR, false,
                                cell => (cell.ToVector2() - origin).sqrMagnitude >= 16f && SSFloor(room, cell.ToVector2()));
                            if (template == null || !at.HasValue)
                                throw new TimeoutException("No safe combat prerequisite for native use.");
                            target = AIActor.Spawn(template, at.Value, room, false, AIActor.AwakenAnimationType.Default, true);
                            if (target == null || target.behaviorSpeculator == null || target.healthHaver == null)
                                throw new TimeoutException("Could not create stationary owned target.");
                            target.behaviorSpeculator.enabled = false;
                            target.CollisionDamage = 0f;
                            target.healthHaver.PreventAllDamage = true;
                        }
                        yield return null;
                        if (!item.CanBeUsed(p) || item.IsOnCooldown || item.IsCurrentlyActive)
                            throw new TimeoutException("Native item use unavailable.");
                        float ignored;
                        item.Use(p, out ignored);
                        nativeUse = true;
                        if (turret)
                        {
                            GameObject spawned = gun.spawnedPlayerObject;
                            nativeTurret = spawned == null ? null : spawned.GetComponent<PortableTurretController>();
                            actors[0] = spawned == null ? null : spawned.GetComponent<AIActor>();
                            if (nativeTurret == null || nativeTurret.sourcePlayer != p
                                || actors[0] == null || actors[0].EnemyGuid != companionGuids[0])
                                throw new TimeoutException("Missing or mismatched #201 spawned turret or owner.");
                        }
                    }
                    while (companionWires.Length == 0)
                    {
                        object[] rows = new object[actors.Length];
                        for (int i = 0; i < rows.Length; i++)
                        {
                            if (!turret)
                                actors[i] = p.companions.SingleOrDefault(a => a != null && !prior.Contains(a)
                                    && a.EnemyGuid == companionGuids[i] && a.CompanionOwner == p);
                            if (actors[i] != null)
                                rows[i] = CompanionEvidenceRow(mod, actors[i], companionGuids[i], 0, true, turret);
                        }
                        if (rows.All(x => x != null))
                            companionWires = rows.Select(x => Convert.ToInt32(Member(x, turret ? "wireId" : "key"), Invariant)).ToArray();
                        else yield return null;
                    }
                    OwnFile(id + "-companion-wires", binding + "|" +
                        String.Join(",", companionWires.Select(x => x.ToString(Invariant)).ToArray()));
                }
                else
                {
                    string line;
                    while ((line = PickupRead(id + "-companion-wires")) == null) yield return null;
                    string[] parts = line.Split('|');
                    binding = UInt32.Parse(parts[0], Invariant);
                    companionWires = parts[1].Split(',').Select(x => Int32.Parse(x, Invariant)).ToArray();
                }
                if (binding == 0 || companionWires.Length != seen.Length
                    || companionWires.Distinct().Count() != seen.Length || companionWires.Any(x => x < 0 || (!turret && x == 0)))
                    throw new TimeoutException("Invalid distinct fixture wire identities.");

                while (companionSamples < 5)
                {
                    if (Floor() != floor || p.CurrentRoom != room || (uint)Member(mod, "sessionEpoch") != epoch)
                        throw new TimeoutException("Companion arena or session changed.");
                    object peer = host ? null : ((IDictionary)Member(mod, "remotePlayers"))[0];
                    if (peer != null && (uint)Member(peer, "originBinding") != binding)
                        throw new TimeoutException("Host binding changed.");
                    bool all = host || peer != null;
                    for (int i = 0; i < seen.Length; i++)
                    {
                        object row = CompanionEvidenceRow(mod, actors[i], companionGuids[i], companionWires[i], host, turret);
                        AIActor body = row != null && (host || turret) ? Member(row, turret ? "actor" : "target") as AIActor : null;
                        GameObject go = row == null ? null : host || turret
                            ? (body == null ? null : body.gameObject) : Member(row, "go") as GameObject;
                        if (go == null || !CompanionDrawable(go)
                            || (host && Convert.ToInt32(Member(row, turret ? "wireId" : "key"), Invariant) != companionWires[i])
                            || (host && (turret ? nativeTurret == null || nativeTurret.sourcePlayer != p : body.CompanionOwner != p))
                            || (seen[i] != null && !ReferenceEquals(go, seen[i]))) all = false;
                        else seen[i] = go;
                    }
                    companionSamples = all ? companionSamples + 1 : 0;
                    double next = SynNow + 0.10;
                    while (SynNow < next) yield return null;
                }
                foreach (object tick in NpcBarrier(id + "-companion-visible", companionFields)) yield return tick;
                if (host)
                {
                    if (target != null) target.EraseFromExistence(true);
                    target = null; // Ticket naturally departs when no RoomClear enemies remain.
                    if (!ticket && !turret) { remove(); cleanup = true; }
                }
                while (true)
                {
                    if (Floor() != floor || p.CurrentRoom != room || (uint)Member(mod, "sessionEpoch") != epoch)
                        throw new TimeoutException("Companion retirement invalidated by an arena/session change.");
                    if (seen.All(go => go == null) && !companionWires.Where((w, i) =>
                    {
                        if (turret) return ((IDictionary)Member(mod, "enemyStates")).Contains(w);
                        if (!host) { IDictionary m = CompanionHostViews(mod); return m != null && m.Contains((uint)w); }
                        return p.companions.Any(x => ReferenceEquals(x, actors[i]))
                            || ((IList)Member(mod, "companionLocalLive")).Cast<object>().Any(r => (uint)Member(r, "key") == (uint)w);
                    }).Any()) break;
                    yield return null;
                }
                if (host && !cleanup) { remove(); cleanup = true; }
                foreach (object tick in NpcBarrier(id + "-companion-retired", companionFields)) yield return tick;
                EmitEvent("companion_case_end", CompanionCaseData(true, "ok",
                    host && nativeUse ? "native active use" : "observed native binding"));
                companionFields = null;
            }
            finally
            {
                if (host)
                {
                    if (target != null) target.EraseFromExistence(true);
                    if (!cleanup) remove();
                }
            }
        }
    }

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
        foreach (object tick in ReadClientSlot(mod)) yield return null;
        int actorSlot = actorRole == "host" ? 0 : clientLabSlot;
        PickupProbe("SetItemObserverSlot", isActor ? -1 : actorSlot);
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
            bool clone820 = kind == "active" && id == 820;
            string f = i.ToString(Invariant);
            string j = "{\"caseId\":" + Quote(caseId) + ",\"kind\":" + Quote(kind)
                + ",\"actorRole\":" + Quote(actorRole)
                + ",\"pickupObjectId\":" + id.ToString(Invariant)
                + ",\"index\":" + i.ToString(Invariant) + ",\"total\":" + specs.Length.ToString(Invariant);
            double start = SynNow;
            sweepDeadline = start + (clone820 ? 45.0 : 30.0);
            if (kind == "passive" && id == 607)
            {
                EmitEvent("case_begin", j + ",\"actorSlot\":" + actorSlot + "}");
                PassiveItem[] beforeMask = p.passiveItems.ToArray();
                foreach (object tick in RegressionMask(mod, p, p.CurrentRoom, actorRole, actorSlot)) yield return null;
                bool restored = beforeMask.SequenceEqual(p.passiveItems);
                EmitEvent("case_end", j + ",\"actorSlot\":" + actorSlot + ",\"cleaned\":" + SynBool(restored)
                    + ",\"status\":" + Quote(restored ? "ok" : "error") + "}");
                CheckSyn(restored, "Mask inventory not restored");
                continue;
            }
            if (!isActor)
            {
                while (!SweepSignal("item-begin-" + f, key)) yield return null;
                EmitEvent("case_begin", j + "}");
                if (clone820) PickupProbe("Clone820Begin", actorRole);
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
                double endDue = SynNow + (clone820 ? 6.0 : 0.30);
                while (SynNow < endDue && (!clone820 || !(bool)PickupProbe("Clone820Settled"))) yield return null;
                if (clone820) PickupProbe("Clone820End");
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
            if (clone820) PickupProbe("Clone820Begin", actorRole);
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

            if (clone820)
            {
                // Removing the item does not end its KageBunshinController.Duration.
                // Keep both probes armed until the local lifetime and kind-5 stream both end.
                double until = SynNow + 28.0;
                bool localLive;
                do
                {
                    localLive = UnityEngine.Object.FindObjectsOfType<KageBunshinController>()
                        .Any(x => x != null && x.Owner == p);
                    if (!localLive && (bool)PickupProbe("Clone820Settled")) break;
                    double next = SynNow + 0.15;
                    while (SynNow < next) yield return null;
                } while (SynNow < until);
                EmitEvent("clone820_local_end", j + ",\"live\":" + SynBool(localLive) + "}");
            }
            OwnFile("item-end-" + f, key);
            while (!SweepSignal("item-ack-" + f, key)) yield return null;

            bool cleaned = inv.AllGuns.SequenceEqual(baseGuns)
                && p.passiveItems.SequenceEqual(basePass)
                && p.activeItems.SequenceEqual(baseActs);
            bool ok = acquired && cleaned;
            if (clone820) PickupProbe("Clone820End");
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

    void StopEnemyIterator()
    {
        IDisposable run = enemyRun as IDisposable;
        enemyRun = null;
        if (run != null) run.Dispose();
    }

    void EnemySweep(EtgMultiplayerPlugin mod, PlayerController p)
    {
        try
        {
            CheckSyn((bool)Member(mod, "sessionStarted") && p != null && p.CurrentRoom != null,
                "Lost enemy_sweep session");
            if (enemyRun == null)
            {
                string route = Env("BAT_ROUTE");
                string charm = Env("ROOM_CHARM");
                if (!String.IsNullOrEmpty(Env("ENEMY_GUIDS"))) enemyRun = EnemyCases(mod, p);
                else if (Env("PROJECTILE_TRAP") == "1") enemyRun = ObserveProjectileTraps(mod, p);
                else if (Env("LOOT_BAG") == "1") enemyRun = ObserveLootBag(mod, p);
                else if (Env("MINOR_BLANK") == "1") enemyRun = ObserveMinorBlank(mod, p);
                else if (!String.IsNullOrEmpty(charm)) enemyRun = ObserveRoomCharm(mod, p, charm);
                else enemyRun = String.IsNullOrEmpty(route) ? EnemyCases(mod, p) : ObserveBatRoute(mod, p, route);
            }
            if (!enemyRun.MoveNext()) Done();
        }
        catch (Exception e)
        {
            if (p != null && p.healthHaver != null) p.healthHaver.IsVulnerable = true;
            Failed(e);
        }
    }

    static bool IsFiniteVec(Vector2 v)
    {
        return !Single.IsNaN(v.x) && !Single.IsInfinity(v.x) && !Single.IsNaN(v.y) && !Single.IsInfinity(v.y);
    }

    const string EnemyDoorMimic = "9189f46c47564ed588b9108965f975c9";
    const string EnemyBunker = "8817ab9de885424d9ba83455ead5ffef";
    const string EnemyGrenade = "4d37ce3d666b4ddda8039929225b7ede";
    const string EnemyMetalGearRat = "4d164ba3f62648809a4a82c90fc22cae";
    const string EnemyMarine = "dc3cd41623d447aeba77c77c99598426";

    // Only the listed fixtures bypass death in addition to Door Mimic.
    // catalog.json: placeableWidth (x), placeableHeight (y), not field order.
    static IntVector2 EnemyProtectedBossSize(string guid)
    {
        switch (guid)
        {
            case "880bbe4ce1014740ba6b4e2ea521e49d": // BossFinalRobot
            case "8b913eea3d174184be1af362d441910d": // BossFinalConvict
            case "2ccaa1b7ae10457396a1796decda9cf6": return new IntVector2(2, 2); // Agunim
            case "39dca963ae2b4688b016089d926308ab": return new IntVector2(3, 3); // Gunon
            case "6868795625bd46f3ae3e4377adce288b": return new IntVector2(1, 2); // ResourcefulRat
            case "8d441ad4e9924d91b6070d5b3438d066": return new IntVector2(6, 6); // BossFinalGuide
            case EnemyMetalGearRat: return new IntVector2(10, 10);
            case EnemyMarine: return new IntVector2(2, 4);
            case "41ee1c8538e8474a82a74c4aff99c712": return new IntVector2(10, 12); // Helicopter
            default: return IntVector2.Zero;
        }
    }

    static float EnemyFootprintDistance(IntVector2 origin, IntVector2 size, Vector2 at)
    {
        Vector2 closest = new Vector2(Mathf.Clamp(at.x, origin.x, origin.x + size.x),
            Mathf.Clamp(at.y, origin.y, origin.y + size.y));
        return (at - closest).sqrMagnitude;
    }

    static IntVector2 EnemyFixtureClearance(AIActor prefab, string guid, IntVector2 bossSize,
        out bool zeroFootprintFallback, out string source)
    {
        zeroFootprintFallback = false;
        source = "missingCollider";
        AIActorDummy dummy = prefab as AIActorDummy;
        GameObject real = dummy == null ? prefab.gameObject : dummy.realPrefab;
        AIActor actor = real == null ? null : real.GetComponent<AIActor>();
        SpeculativeRigidbody body = actor == null ? null : actor.specRigidbody;
        if (body == null || body.PrimaryPixelCollider == null) return IntVector2.Zero;
        bool mimic = guid == EnemyDoorMimic;
        IntVector2 cached = mimic ? IntVector2.Zero : actor.Clearance;
        zeroFootprintFallback = !mimic && cached.x == 0 && cached.y == 0;
        bool protectedBoss = bossSize.x > 0;
        if (guid == EnemyBunker) bossSize = new IntVector2(7, 9);
        if (!mimic && !zeroFootprintFallback && bossSize.x == 0)
        {
            source = "cached";
            return cached;
        }

        // Spawn aligns the real prefab's Ground collider, falling back to Primary.
        // Catalog sizes bound the rectangle but cannot replace a missing native anchor.
        if (body.PixelColliders.Any(c => c == null)) return IntVector2.Zero;
        PixelCollider ground = body.GroundPixelCollider;
        source = "ground";
        if (ground == null && (mimic || protectedBoss))
        {
            ground = body.PrimaryPixelCollider;
            source = "primary";
        }
        if (ground == null) return IntVector2.Zero;
        IntVector2 pixels;
        if (ground.ColliderGenerationMode == PixelCollider.PixelColliderGeneration.Manual)
            pixels = new IntVector2(ground.ManualWidth, ground.ManualHeight);
        else
        {
            // Generated bounds may still be empty until Initialize. Never initialize a shared prefab.
            if (guid != EnemyMetalGearRat || !ground.Enabled) { source += "NotManual"; return IntVector2.Zero; }
            source += "+" + ground.ColliderGenerationMode;
            pixels = ground.Dimensions;
        }
        if (pixels.x <= 0 || pixels.y <= 0)
        {
            if (!protectedBoss || pixels.x < 0 || pixels.y < 0) return IntVector2.Zero;
            source += "+catalog";
        }
        IntVector2 size = PhysicsEngine.PixelToUnit(pixels).ToIntVector2(VectorConversions.Ceil);
        return new IntVector2(Math.Max(cached.x, Math.Max(size.x, bossSize.x)),
            Math.Max(cached.y, Math.Max(size.y, bossSize.y)));
    }

    // Native placement uses ManualOffset even for generated shapes. Anchor only the live copy,
    // before yielding a frame; never let a larger or shifted body run outside the checked rectangle.
    static bool EnemyAlignRat(AIActor actor, IntVector2 origin, IntVector2 clearance)
    {
        SpeculativeRigidbody body = actor.specRigidbody;
        if (body == null || body.PrimaryPixelCollider == null) return false;
        PixelCollider primary = body.PrimaryPixelCollider;
        PixelCollider ground = body.GroundPixelCollider ?? primary;
        if (ground.ColliderGenerationMode == PixelCollider.PixelColliderGeneration.Manual) return true;
        if (ground.Width <= 0 || ground.Height <= 0) return false;
        Vector2 lower = ground.UnitBottomLeft;
        if (primary.Width > 0 && primary.Height > 0) lower = Vector2.Min(lower, primary.UnitBottomLeft);
        actor.transform.position += (Vector3)(origin.ToVector2() - lower);
        body.Reinitialize();
        Vector2 limit = (origin + clearance).ToVector2();
        foreach (PixelCollider collider in new[] { ground, primary })
        {
            if (collider.Width == 0 || collider.Height == 0) continue;
            Vector2 at = collider.UnitBottomLeft, end = at + collider.UnitDimensions;
            if (!IsFiniteVec(at) || !IsFiniteVec(end) || at.x < origin.x || at.y < origin.y
                || end.x > limit.x || end.y > limit.y) return false;
        }
        return true;
    }

    static bool MarineGuards(AIActor actor)
    {
        return actor != null && actor.PreventAutoKillOnBossDeath
            && !actor.GetComponentsInChildren<BehaviorSpeculator>(true).Any(x => x.enabled)
            && !actor.GetComponentsInChildren<GenericIntroDoer>(true).Any(x => x.enabled)
            && !actor.GetComponentsInChildren<SpecificIntroDoer>(true).Any(x => x.enabled)
            && !actor.GetComponentsInChildren<BossFinalMarineDeathController>(true).Any(x => x.enabled)
            && !actor.GetComponentsInChildren<BossFinalMarineLavaController>(true).Any(x => x.enabled)
            && !actor.GetComponentsInChildren<HelicopterDeathController>(true).Any(x => x.enabled)
            && !actor.GetComponentsInChildren<MetalGearRatDeathController>(true).Any(x => x.enabled)
            && !actor.GetComponentsInChildren<SpeculativeRigidbody>(true).Any(x => x.CollideWithOthers || x.CollideWithTileMap);
    }

    static IEnumerable<IntVector2> EnemyCellOrigins(RoomHandler room, Vector2 playerPos,
        IntVector2 clearance, bool exhaustive)
    {
        if (exhaustive)
        {
            IntVector2 last = room.area.dimensions - clearance;
            for (int y = 0; y <= last.y; y++)
            for (int x = 0; x <= last.x; x++)
                yield return room.area.basePosition + new IntVector2(x, y);
            yield break;
        }
        foreach (float radius in new[] { 8f, 10f, 12f, 6f, 4.5f })
        foreach (Vector2 dir in PickupDirections)
        {
            IntVector2? candidate = room.GetNearestAvailableCell(playerPos + dir * radius, clearance, CellTypes.FLOOR);
            if (candidate.HasValue) yield return candidate.Value;
        }
    }

    static bool EnemyStandCell(Dungeon dungeon, RoomHandler room, IntVector2 q)
    {
        CellData c = dungeon.data.CheckInBoundsAndValid(q) ? dungeon.data[q] : null;
        return room == dungeon.data.Entrance && c != null && c.parentRoom == room && c.IsPassable
            && !c.isExitCell && !c.isDoorFrameCell && !c.containsTrap && !c.IsTrapZone && !c.isOccludedByTopWall
            && Pathfinding.Pathfinder.Instance.IsPassable(q, IntVector2.One, CellTypes.FLOOR);
    }

    // Two distinct adjacent cells, nearest the same corner. Never put an observer on the door.
    static bool EnemyCorner(Dungeon dungeon, RoomHandler room, out Vector2 host, out Vector2 peer)
    {
        host = peer = Vector2.zero;
        IntVector2 last = room.area.dimensions - IntVector2.One;
        int best = int.MaxValue;
        foreach (IntVector2 q in EnemyCellOrigins(room, Vector2.zero, IntVector2.One, true))
        {
            IntVector2 local = q - room.area.basePosition;
            int dx = Math.Min(local.x, last.x - local.x), dy = Math.Min(local.y, last.y - local.y);
            if (dx + dy >= best || dx * 2 >= last.x || dy * 2 >= last.y || !EnemyStandCell(dungeon, room, q)) continue;
            IntVector2 next = q + new IntVector2(0, local.y * 2 < last.y ? 1 : -1);
            if (!EnemyStandCell(dungeon, room, next))
                next = q + new IntVector2(local.x * 2 < last.x ? 1 : -1, 0);
            if (!EnemyStandCell(dungeon, room, next)) continue;
            host = q.ToVector2() + new Vector2(.5f, .5f);
            peer = next.ToVector2() + new Vector2(.5f, .5f);
            best = dx + dy;
        }
        return best != int.MaxValue;
    }

    static bool EnemyPark(PlayerController p, Dungeon dungeon, RoomHandler room, Vector2 target, out Action restore)
    {
        restore = null;
        if (p.CurrentRoom != room || GameManager.Instance.Dungeon != dungeon || room.IsSealed || p.IsInputOverridden
            || p.specRigidbody == null || !IsFiniteVec(p.CenterPosition) || !IsFiniteVec(p.transform.position)
            || !EnemyStandCell(dungeon, room, target.ToIntVector2(VectorConversions.Floor))) return false;
        Vector2 home = p.transform.position;
        restore = delegate {
            if (p != null && p.specRigidbody != null && GameManager.HasInstance && !GameManager.Instance.IsLoadingLevel
                && GameManager.Instance.Dungeon == dungeon && p.CurrentRoom == room)
                p.WarpToPoint(home, false, false);
        };
        p.WarpToPoint(home + target - p.CenterPosition, false, false);
        return true;
    }

    static bool EnemyParked(PlayerController p, Dungeon dungeon, RoomHandler room, Vector2 target)
    {
        return p.CurrentRoom == room && GameManager.Instance.Dungeon == dungeon && !room.IsSealed
            && (p.CenterPosition - target).sqrMagnitude < .0625f
            && EnemyStandCell(dungeon, room, p.CenterPosition.ToIntVector2(VectorConversions.Floor));
    }

    static IntVector2? FindSafeEnemyCell(RoomHandler room, Vector2 playerPos, Vector2 peerPos,
        IntVector2 clearance, bool exhaustive, out string scan)
    {
        scan = "";
        Dungeon dungeon = GameManager.Instance.Dungeon;
        if (room == null || dungeon == null || !IsFiniteVec(playerPos) || !IsFiniteVec(peerPos)) return null;
        int tested = 0, host = 0, peer = 0, floor = 0, door = 0, trap = 0, path = 0, valid = 0;
        IntVector2? best = null;
        float bestScore = float.MaxValue;
        foreach (IntVector2 at in EnemyCellOrigins(room, playerPos, clearance, exhaustive))
        {
            // Count one rejection per origin. Distance is to the whole footprint, not its center.
            tested++;
            if (EnemyFootprintDistance(at, clearance, playerPos) < 9f) { host++; continue; }
            if (EnemyFootprintDistance(at, clearance, peerPos) < 9f) { peer++; continue; }
            bool good = true;
            for (int y = 0; y < clearance.y && good; y++)
            for (int x = 0; x < clearance.x && good; x++)
            {
                IntVector2 q = at + new IntVector2(x, y);
                CellData cell = dungeon.data.CheckInBoundsAndValid(q) ? dungeon.data[q] : null;
                if (cell == null || cell.parentRoom != room) { floor++; good = false; }
                else if (cell.isExitCell || cell.isDoorFrameCell) { door++; good = false; }
                else if (cell.containsTrap || (exhaustive && cell.IsTrapZone)) { trap++; good = false; }
                else if (!cell.IsPassable || cell.isOccludedByTopWall) { floor++; good = false; }
            }
            if (!good) continue;
            if (!exhaustive) return at;
            if (!Pathfinding.Pathfinder.Instance.IsPassable(at, clearance, CellTypes.FLOOR)) { path++; continue; }
            valid++;
            // Keep the original first probe as a preference, never as an admission filter.
            float score = (at.ToVector2() + clearance.ToVector2() * 0.5f - (playerPos + Vector2.right * 8f)).sqrMagnitude;
            if (score < bestScore) { best = at; bestScore = score; }
        }
        if (exhaustive)
            scan = ",\"rectangles\":" + tested + ",\"rejectHost\":" + host + ",\"rejectPeer\":" + peer
                + ",\"rejectFloor\":" + floor + ",\"rejectDoor\":" + door + ",\"rejectTrap\":" + trap
                + ",\"rejectPath\":" + path + ",\"validRectangles\":" + valid;
        return best;
    }

    static bool EnemyRoomObject(Dungeon dungeon, RoomHandler room, Component item)
    {
        if (item == null || !item.gameObject.activeInHierarchy) return false;
        Vector2 at = item.transform.position;
        if (!IsFiniteVec(at)) return false;
        IntVector2 cell = at.ToIntVector2();
        return dungeon.data.CheckInBoundsAndValid(cell) && dungeon.GetRoomFromPosition(cell) == room;
    }

    static Dictionary<string, Component> EnemyResidue(Dungeon dungeon, RoomHandler room)
    {
        var found = new Dictionary<string, Component>();
        Action<Component,string> record = delegate(Component c, string label) {
            if (EnemyRoomObject(dungeon, room, c)) found[label + ":" + c.GetInstanceID().ToString(Invariant)] = c;
        };
        foreach (DebrisObject item in UnityEngine.Object.FindObjectsOfType<DebrisObject>()) record(item, "debris");
        foreach (Projectile item in UnityEngine.Object.FindObjectsOfType<Projectile>()) record(item, "projectile");
        foreach (Renderer item in UnityEngine.Object.FindObjectsOfType<Renderer>())
            if (item != null && item.enabled && item.GetComponentInParent<AIActor>() == null) record(item, "renderer");
        foreach (SpeculativeRigidbody item in UnityEngine.Object.FindObjectsOfType<SpeculativeRigidbody>())
            if (item != null && item.enabled && item.GetComponentInParent<AIActor>() == null) record(item, "body");
        return found;
    }

    // Host wire identities already present before spawning are authoritative background,
    // including late-created client replicas. Do not infer ownership from allocation IDs.
    static Dictionary<int, string> EnemyExistingWires(IDictionary states, AIActor except)
    {
        var result = new Dictionary<int, string>();
        foreach (DictionaryEntry entry in states)
        {
            AIActor actor = Member(entry.Value, "actor") as AIActor;
            if (actor != null && !ReferenceEquals(actor, except) && !String.IsNullOrEmpty(actor.EnemyGuid))
                result[(int)entry.Key] = actor.EnemyGuid;
        }
        return result;
    }

    static string EnemyWireManifest(Dictionary<int,string> existing)
    {
        return string.Join(",", existing.OrderBy(x => x.Key).Select(x => x.Key.ToString(Invariant) + "|" + x.Value).ToArray());
    }

    static Dictionary<int,string> EnemyReadManifest(string text)
    {
        var result = new Dictionary<int,string>();
        foreach (string part in text.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string[] pair = part.Split('|');
            int n;
            if (pair.Length != 2 || !Int32.TryParse(pair[0], NumberStyles.Integer, Invariant, out n)
                || !Regex.IsMatch(pair[1], @"\A[0-9a-fA-F]{32}\z") || result.ContainsKey(n))
                throw new InvalidOperationException("Invalid background enemy identity.");
            result.Add(n, pair[1]);
        }
        return result;
    }

    // Native goop chunks are cached by the floor manager, not owned by the
    // enemy. Require the manager's exact renderer reference, not just its name.
    static bool EnemyFleshGoop(Component c)
    {
        if (!(c is MeshRenderer) || c.transform.parent != null || c.transform.childCount != 0
            || !c.gameObject.name.StartsWith("goop_FleshCubeQuickFire_chunk_", StringComparison.Ordinal)
            || c.GetComponent<MeshFilter>() == null || c.GetComponent<Projectile>() != null
            || c.GetComponent<DebrisObject>() != null || c.GetComponent<PickupObject>() != null
            || c.GetComponent<SpeculativeRigidbody>() != null) return false;
        foreach (var manager in StaticReferenceManager.AllGoops)
        {
            if (manager == null || manager.goopDefinition == null || manager.goopDefinition.name != "FleshCubeQuickFire") continue;
            var chunks = (MeshRenderer[,])Member(manager, "m_mrs");
            if (chunks != null)
                foreach (var mesh in chunks)
                    if (ReferenceEquals(mesh, c)) return true;
        }
        return false;
    }

    // Only an unowned, non-interactive decoration and its own mesh may be
    // classified as cosmetic. Never discard an actor, projectile, body or pickup.
    static bool EnemyCosmetic(Component c, string guid)
    {
        if (!(c is DebrisObject) && !(c is MeshRenderer)) return false;
        GameObject go = c.gameObject;
        if (go.name != "candle_knocked_over_01(Clone)"
            && !(guid == EnemyBunker && go.name == "VFX_Bunker_Shard_Small(Clone)")
            && !(guid == "c00390483f394a849c36143eb878998f" && go.name == "VFX_BulletBros_ShadesShades(Clone)"))
            return false;
        DebrisObject debris = go.GetComponent<DebrisObject>();
        return debris != null && !debris.IsCorpse && !debris.IsPickupObject
            && go.transform.parent != null && go.transform.parent.name == "Debris"
            && go.transform.root.name == "_SpawnManager"
            && go.GetComponentInChildren<AIActor>(true) == null && go.GetComponentInChildren<Projectile>(true) == null
            && go.GetComponentInChildren<PickupObject>(true) == null
            && !go.GetComponentsInChildren<SpeculativeRigidbody>(true).Any(b => b != null && b.enabled);
    }

    // Only post-baseline, unowned effects near the observed GrenadeGuy. Never
    // remove shared pool objects or excuse live EtgmExplosion_* view roots.
    static bool EnemyGrenadeDecoration(Component c, Vector2 center)
    {
        GameObject go = c.gameObject;
        Transform parent = go.transform.parent;
        if (parent == null || !SpawnManager.HasInstance || go.transform.root.name != "_SpawnManager"
            || !IsFiniteVec(center)) return false;
        float distance2 = ((Vector2)go.transform.position - center).sqrMagnitude;
        if (distance2 > 100f) return false; // Detached particles can travel with the shards.
        if (parent == SpawnManager.Instance.Debris && parent.name == "Debris"
            && go.name == "VFX_Explosion_Flare_Shard_Small(Clone)" && (c is DebrisObject || c is MeshRenderer))
        {
            DebrisObject debris = go.GetComponent<DebrisObject>();
            if (debris == null || debris.IsCorpse || debris.IsPickupObject) return false;
        }
        else if (parent != SpawnManager.Instance.VFX || parent.name != "VFX" || go.GetComponent<DebrisObject>() != null
            || !((c is MeshRenderer && distance2 <= 4f && (go.name == "scorch" || go.name == "VFX_Big_Dust_Ring"))
                || (c.GetType().FullName == "UnityEngine.ParticleSystemRenderer"
                    && go.name == "vfx_explosion_subsidiary_001"))) return false;
        return go.GetComponentInChildren<AIActor>(true) == null && go.GetComponentInChildren<Projectile>(true) == null
            && go.GetComponentInChildren<PickupObject>(true) == null
            && !go.GetComponentsInChildren<SpeculativeRigidbody>(true).Any(b => b != null && b.enabled);
    }

    static string EnemyResidueFields(Dungeon dungeon, RoomHandler room, IDictionary states,
        Dictionary<string,Component> baseline, HashSet<AIActor> baseActors, Dictionary<int,string> background,
        AIActor specimen, bool spawnedForCase, int caseWire, bool sealedBefore, string guid,
        Dictionary<AIActor,Transform> dormant, out bool clean, out bool attributed,
        List<Component> blockers = null, Vector2? grenadeAt = null)
    {
        var ownerIds = new Dictionary<AIActor,int>();
        foreach (DictionaryEntry ent in states)
        {
            AIActor actor = Member(ent.Value, "actor") as AIActor;
            if (actor != null) ownerIds[actor] = (int)ent.Key;
        }
        var candidates = EnemyResidue(dungeon, room);
        foreach (AIActor actor in UnityEngine.Object.FindObjectsOfType<AIActor>())
            if (actor != null && !baseActors.Contains(actor))
                candidates["actor:" + actor.GetInstanceID().ToString(Invariant)] = actor;
        var unknown = new List<string>();
        var observations = new List<string>();
        var goopChunks = new List<string>();
        int children = 0;
        attributed = false;
        foreach (var rec in candidates.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            Component c = rec.Value;
            Component original;
            if (baseline.TryGetValue(rec.Key, out original) && ReferenceEquals(original, c)) continue;
            if (c == null) continue;
            AIActor actor = c.GetComponentInParent<AIActor>();
            int wire = -1;
            if (actor != null && !ownerIds.TryGetValue(actor, out wire)) wire = -1;
            if (spawnedForCase && guid == "3f2026dc3712490289c4658a2ba4a24b" && actor == null && wire < 0 && EnemyFleshGoop(c))
            {
                goopChunks.Add("{\"id\":" + Quote(rec.Key) + ",\"name\":" + Quote(c.gameObject.name) + "}");
                continue;
            }
            string priorGuid;
            bool foreign = actor != null && wire >= 0 && wire != caseWire && background.TryGetValue(wire, out priorGuid)
                && String.Equals(actor.EnemyGuid, priorGuid, StringComparison.OrdinalIgnoreCase);
            bool owned = spawnedForCase && actor != null && (ReferenceEquals(actor, specimen) || (caseWire >= 0 && wire == caseWire));
            Transform nativeParent;
            bool remote = c is AIActor && actor != null && wire < 0 && dormant.TryGetValue(actor, out nativeParent)
                && nativeParent != null && actor.transform.parent == nativeParent && !EnemyRoomObject(dungeon, room, actor)
                && EnemyFootprintDistance(room.area.basePosition, room.area.dimensions, actor.transform.position) > 9f;
            string origin = !spawnedForCase ? "no_fixture_spawned" : owned ? "fixture" : foreign ? "preexisting_host_wire"
                : remote ? "preexisting_remote_native" : actor == null && wire < 0 && EnemyCosmetic(c, guid)
                ? "cosmetic_debris" : guid == EnemyGrenade && caseWire >= 0 && actor == null && wire < 0
                && grenadeAt.HasValue && EnemyGrenadeDecoration(c, grenadeAt.Value) ? "cosmetic_grenade" : "unknown";
            if (origin == "fixture" || origin == "unknown")
            {
                unknown.Add(rec.Key);
                if (blockers != null) blockers.Add(c);
                if (c is AIActor) children++;
                attributed |= owned;
            }
            Vector2 at = c.transform.position;
            RoomHandler location = IsFiniteVec(at) && dungeon.data.CheckInBoundsAndValid(at.ToIntVector2())
                ? dungeon.GetRoomFromPosition(at.ToIntVector2()) : null;
            observations.Add("{\"id\":" + Quote(rec.Key) + ",\"origin\":" + Quote(origin)
                + ",\"type\":" + Quote(c.GetType().FullName) + ",\"name\":" + Quote(c.gameObject.name)
                + ",\"root\":" + Quote(c.transform.root.gameObject.name) + ",\"parent\":"
                + Quote(c.transform.parent != null ? c.transform.parent.gameObject.name : null)
                + ",\"objectId\":" + c.gameObject.GetInstanceID().ToString(Invariant)
                + ",\"ownerWire\":" + wire.ToString(Invariant)
                + ",\"actorGuid\":" + Quote(actor == null ? null : actor.EnemyGuid)
                + ",\"room\":" + Quote(location == null ? null : location.GetRoomName())
                + ",\"x\":" + (IsFiniteVec(at) ? PickupNum(at.x) : "null")
                + ",\"y\":" + (IsFiniteVec(at) ? PickupNum(at.y) : "null") + "}");
        }
        bool sealedAfter = room.IsSealed, sameDungeon = GameManager.Instance.Dungeon == dungeon;
        clean = sameDungeon && sealedBefore == sealedAfter && unknown.Count == 0;
        return ",\"residualIds\":[" + string.Join(",", unknown.Select(Quote).ToArray()) + "]"
            + ",\"residueObserved\":[" + string.Join(",", observations.ToArray()) + "]"
            + ",\"floorGoopChunks\":[" + string.Join(",", goopChunks.ToArray()) + "]"
            + (grenadeAt.HasValue && IsFiniteVec(grenadeAt.Value)
                ? ",\"grenadeX\":" + PickupNum(grenadeAt.Value.x) + ",\"grenadeY\":" + PickupNum(grenadeAt.Value.y) : "")
            + ",\"childrenLeft\":" + children.ToString(Invariant)
            + ",\"attributedResidue\":" + SynBool(attributed)
            + ",\"sealedBefore\":" + SynBool(sealedBefore) + ",\"sealedAfter\":" + SynBool(sealedAfter)
            + ",\"sameDungeon\":" + SynBool(sameDungeon);
    }

    static List<GameObject> EnemyDeathFxRegistry(EtgMultiplayerPlugin mod)
    {
        FieldInfo field = typeof(EtgMultiplayerPlugin).GetField("deathFxCorpses", Instance);
        return field == null ? null : field.GetValue(mod) as List<GameObject>;
    }

    static List<GameObject> EnemyMimicFxToAwait(string guid, List<Component> blockers,
        List<GameObject> registry, List<GameObject> baseline)
    {
        if (blockers == null || blockers.Count == 0 || registry == null || baseline == null) return null;
        var result = new List<GameObject>();
        foreach (Component component in blockers)
        {
            MeshRenderer renderer = component as MeshRenderer;
            if (renderer == null) return null;
            GameObject obj = renderer.gameObject;
            if (obj.transform.parent != null || obj.name != "EtgmDeathFx_" + guid
                || !registry.Exists(x => ReferenceEquals(x, obj)) || baseline.Exists(x => ReferenceEquals(x, obj)))
                return null;
            tk2dSprite sprite = obj.GetComponent<tk2dSprite>();
            if (sprite == null || sprite.renderer != renderer) return null;
            if (!result.Exists(x => ReferenceEquals(x, obj))) result.Add(obj);
        }
        return result;
    }

    static double BodyWindow(AIActor actor)
    {
        var animator = actor == null ? null : actor.spriteAnimator;
        var clip = animator == null ? null : animator.CurrentClip;
        if (clip == null) return 1.6;
        float fps = animator.ClipFps == 0 ? clip.fps : animator.ClipFps;
        return fps > .0001f ? Math.Min(4.0, Math.Max(1.6, 3.5 / fps)) : 1.6;
    }

    sealed class EnemyFrames
    {
        internal int samples;
        internal bool bindSample, active, finite, moved, visible, childVisible, frameChanged;
        internal Vector2 start;
        internal readonly Dictionary<int, KeyValuePair<string,int>> last = new Dictionary<int, KeyValuePair<string,int>>();
    }

    void SampleEnemy(AIActor replica, EnemyFrames proof, string fields, int wire, int ordinal)
    {
        if (replica == null) return;
        Vector2 at = replica.transform.position;
        bool active = replica.gameObject.activeInHierarchy, finite = IsFiniteVec(at);
        proof.active |= active; proof.finite |= finite;
        bool valid = active && finite;
        if (valid)
        {
            if (proof.samples == 0) proof.start = at;
            proof.moved |= (at - proof.start).sqrMagnitude > 0.0025f;
            proof.samples++;
        }
        proof.bindSample |= ordinal == 0 && valid;
        var nodes = new List<string>();
        var seenAnimators = new HashSet<int>();
        if (valid)
        foreach (tk2dBaseSprite node in replica.GetComponentsInChildren<tk2dBaseSprite>(true))
        {
            if (node == null || node.spriteId < 0 || !node.gameObject.activeInHierarchy || node.renderer == null
                || !node.renderer.enabled || node.GetComponentInParent<AIActor>() != replica) continue;
            bool child = node.transform != replica.transform;
            proof.visible = true;
            proof.childVisible |= child;
            tk2dSpriteAnimator animator = node.GetComponentInParent<tk2dSpriteAnimator>();
            if (animator == null || animator.GetComponentInParent<AIActor>() != replica) animator = null;
            int animatorId = animator != null ? animator.GetInstanceID() : 0;
            tk2dSpriteAnimationClip clip;
            int frame = ReadSpriteFrame(animator, out clip);
            string name = clip == null ? null : clip.name;
            if (animatorId != 0 && frame >= 0 && !String.IsNullOrEmpty(name) && seenAnimators.Add(animatorId))
            {
                KeyValuePair<string,int> before;
                if (proof.last.TryGetValue(animatorId, out before))
                    proof.frameChanged |= before.Key != name || before.Value != frame;
                proof.last[animatorId] = new KeyValuePair<string,int>(name, frame);
            }
            nodes.Add("{\"nodeId\":" + node.GetInstanceID().ToString(Invariant)
                + ",\"spriteId\":" + node.spriteId.ToString(Invariant) + ",\"child\":" + SynBool(child)
                + ",\"animatorId\":" + animatorId.ToString(Invariant) + ",\"clip\":" + Quote(name)
                + ",\"frame\":" + frame.ToString(Invariant) + "}");
        }
        EmitEvent("enemy_replica_sample", fields + ",\"wireId\":" + wire.ToString(Invariant)
            + ",\"ordinal\":" + ordinal.ToString(Invariant) + ",\"valid\":" + SynBool(valid)
            + ",\"nodes\":[" + string.Join(",", nodes.ToArray()) + "]}");
    }

    static bool EnemyRoomUnregistered(RoomHandler room, AIActor actor)
    {
        if (ReferenceEquals(actor, null)) return false;
        List<AIActor> active = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
        return active == null || !active.Any(x => ReferenceEquals(x, actor));
    }

    static bool RetireEnemyFixture(EtgMultiplayerPlugin mod, IDictionary states, RoomHandler room,
        AIActor actor, string guid, int wireId, out bool silent)
    {
        silent = false;
        if (actor == null) return false;
        bool boss = EnemyProtectedBossSize(guid).x > 0;
        if (!boss && guid != EnemyDoorMimic) { actor.EraseFromExistence(true); return false; }
        try
        {
            // Mark only this live Group A binding. The regular host sweep and compensation
            // then both use DeathFlagsSilentRetire, before corpse FX or Past retention.
            // OnEnable can publish a binding before placement validation has returned.
            if (boss && wireId < 0)
                foreach (DictionaryEntry row in states)
                    if (ReferenceEquals(Member(row.Value, "actor"), actor)) { wireId = (int)row.Key; break; }
            object state = boss && wireId >= 0 ? states[wireId] : null;
            if (state != null && ReferenceEquals(Member(state, "actor"), actor)
                && (ushort)Member(state, "wireId") == wireId
                && (int)Member(state, "floor") == (int)Member(mod, "hostFloorCounter")
                && String.Equals(actor.EnemyGuid, guid, StringComparison.OrdinalIgnoreCase)
                && String.Equals((string)Member(state, "guid"), guid, StringComparison.OrdinalIgnoreCase)
                && actor.PreventAutoKillOnBossDeath && actor.healthHaver != null && !actor.healthHaver.IsDead)
            {
                var ledger = (TombstoneLedger)Member(mod, "silentRetiredEnemyIds");
                ledger.Add(wireId);
                silent = ledger.Contains(wireId);
            }
            if (actor.ParentRoom == room || !EnemyRoomUnregistered(room, actor))
                room.DeregisterEnemy(actor, true); // Suppress clear checks, never manufacture a boss death.
        }
        finally { UnityEngine.Object.Destroy(actor.gameObject); }
        return true;
    }

    IEnumerable ObserveControllerAim(PlayerController player, AIActor actor, int wire)
    {
        var input = BraveInput.GetInstanceForPlayer(player.PlayerIDX);
        var axes = AccessTools.Method(typeof(InControl.TwoAxisInputControl), "UpdateWithAxes");
        var aim = AccessTools.Method(typeof(PlayerController), "DetermineAimPointInWorld", Type.EmptyTypes);
        var target = (IAutoAimTarget)actor;
        var actions = input.ActiveActions;
        int corrected = 0;
        Action<ulong, float> drive = delegate(ulong tick, float delta)
        {
            if (actor == null || !target.IsValid) return;
            Vector2 direction = target.AimCenter - player.specRigidbody.HitboxPixelCollider.UnitCenter;
            float angle = Mathf.Atan2(direction.y, direction.x) + .09f;
            axes.Invoke(actions.Aim, new object[] { Mathf.Cos(angle), Mathf.Sin(angle), tick, delta });
        };
        InControl.InputManager.OnUpdate += drive;
        try
        {
            for (int frame = 0; frame < 12 && actor != null; frame++)
            {
                yield return null;
                if (actor == null) break;
                var room = player.CurrentRoom;
                var targets = room.GetAutoAimTargets();
                Vector2 origin = player.specRigidbody.HitboxPixelCollider.UnitCenter;
                Vector2 direction = target.AimCenter - origin;
                float strength = GameManager.Options.controllerAimAssistMultiplier;
                Vector2 off;
                try
                {
                    GameManager.Options.controllerAimAssistMultiplier = 0;
                    off = (Vector3)aim.Invoke(player, null);
                }
                finally { GameManager.Options.controllerAimAssistMultiplier = strength; }
                Vector2 result = (Vector3)aim.Invoke(player, null);
                int registered = targets.Count(entry => ReferenceEquals(entry, actor));
                float unassisted = Vector2.Angle(direction, off - origin);
                float assisted = Vector2.Angle(direction, result - origin);
                if (!input.IsKeyboardAndMouse() && actions.Aim.Vector.sqrMagnitude > .5f && target.IsValid
                    && registered == 1 && unassisted > 1f && assisted < 1f) corrected++;
                EmitEvent("pad_aim", "{\"wire\":" + wire + ",\"objectId\":" + actor.GetInstanceID()
                    + ",\"count\":" + registered
                    + ",\"kbm\":" + SynBool(input.IsKeyboardAndMouse()) + ",\"valid\":" + SynBool(target.IsValid)
                    + ",\"strength\":" + PickupNum(strength) + ",\"stick\":" + PickupNum(actions.Aim.Vector.magnitude)
                    + ",\"off\":" + PickupNum(unassisted)
                    + ",\"raw\":" + PickupNum(Vector2.Angle(direction, (Vector2)player.unadjustedAimPoint - origin))
                    + ",\"assisted\":" + PickupNum(assisted) + "}");
            }
            if (corrected != 12) throw new InvalidOperationException("Controller aim correction not confirmed on all 12 samples");
        }
        finally { InControl.InputManager.OnUpdate -= drive; }
    }

    IEnumerator EnemyCases(EtgMultiplayerPlugin mod, PlayerController p)
    {
        string raw = Env("ENEMY_GUIDS") ?? "";
        string[] guids = raw.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
        CheckSyn(guids.Length > 0 && guids.Length <= 250, "Bad enemy guids count");
        guids = guids.Select(x => x.Trim().ToLowerInvariant()).ToArray();
        var unique = new HashSet<string>(StringComparer.Ordinal);
        foreach (string id in guids) CheckSyn(Regex.IsMatch(id, @"\A[0-9a-f]{32}\z") && unique.Add(id), "Bad enemy GUID " + id);
        bool client = role == "client";
        IDictionary states = (IDictionary)Member(mod, "enemyStates");
        CheckSyn(states != null, "Missing enemyStates");
        Action restore = null;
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
                // Both sides have completed the previous case's retirement and residue checks.
                if (restore != null) { restore(); restore = null; }
                string guid = guids[i], f = i.ToString(Invariant);
                bool mimic = guid == EnemyDoorMimic, marine = guid == EnemyMarine;
                Vector2? grenadeAt = null;
                IntVector2 bossSize = EnemyProtectedBossSize(guid);
                bool nonlethal = mimic || bossSize.x > 0;
                string j = "{\"caseId\":" + Quote("enemy_" + guid) + ",\"guid\":" + Quote(guid)
                    + ",\"index\":" + f + ",\"total\":" + guids.Length.ToString(Invariant);
                double start = SynNow;
                sweepDeadline = start + 30.0;
                if (client) while (!SweepSignal("enemy-begin-" + f, guid)) yield return null;
                // The previous boss camera kills enemies every frame and is
                // destroyed at frame end, after the running flag is cleared.
                double camDue = SynNow + 10.0;
                while (BossKillCam.BossDeathCamRunning || UnityEngine.Object.FindObjectOfType<BossKillCam>() != null)
                {
                    if (SynNow >= camDue) throw new TimeoutException("Boss kill camera still active before " + guid);
                    yield return null;
                }
                if (p.healthHaver != null) p.healthHaver.IsVulnerable = false;
                RoomHandler room = p.CurrentRoom;
                Dungeon dungeon = GameManager.Instance.Dungeon;
                CheckSyn(room != null && dungeon != null, "Missing enemy arena.");
                bool sealedBefore = room.IsSealed;
                Dictionary<string,Component> baseline = EnemyResidue(dungeon, room);
                List<GameObject> deathFx = client && mimic ? EnemyDeathFxRegistry(mod) : null;
                List<GameObject> baseDeathFx = deathFx == null ? null : new List<GameObject>(deathFx);
                Dictionary<int,string> background = client ? null : EnemyExistingWires(states, null);
                var baseActors = new HashSet<AIActor>(UnityEngine.Object.FindObjectsOfType<AIActor>());
                // Room activation can reveal scene actors that were inactive at baseline.
                // Require the very same instance and the same foreign room parent, not just a name.
                var dormant = new Dictionary<AIActor,Transform>();
                foreach (RoomHandler other in dungeon.data.rooms)
                    if (other != null && other != room && other.hierarchyParent != null)
                        foreach (AIActor native in other.hierarchyParent.GetComponentsInChildren<AIActor>(true))
                            if (native != null && !native.gameObject.activeInHierarchy && native.transform.parent == other.hierarchyParent)
                                dormant[native] = other.hierarchyParent;
                EmitEvent("case_begin", j + "}");
                if (client)
                {
                    OwnFile("enemy-position-" + f, SSRoomKey(room) + "|" + SSPosition(p.CenterPosition)
                        + "|" + (sealedBefore ? "sealed" : "open"));
                    OwnFile("enemy-ready-" + f, guid);
                    string action;
                    bool parkAnswered = false;
                    while ((action = PickupRead("enemy-action-" + f)) == null)
                    {
                        string request = !parkAnswered && bossSize.x > 0 ? PickupRead("enemy-park-" + f) : null;
                        if (request != null)
                        {
                            parkAnswered = true;
                            Vector2 target = SSParsePosition(request);
                            double waitInput = Math.Min(sweepDeadline, SynNow + 3.0);
                            while (p.IsInputOverridden && SynNow < waitInput) yield return null;
                            bool parked = EnemyPark(p, dungeon, room, target, out restore);
                            yield return null;
                            OwnFile("enemy-parked-" + f, parked && EnemyParked(p, dungeon, room, target)
                                ? SSPosition(p.CenterPosition) : "unavailable");
                        }
                        yield return null;
                    }
                    string[] ap = action.Split(':');
                    int wire;
                    CheckSyn(ap.Length == 3 && ap[0] == guid && (ap[2] == "spawned" || ap[2] == "not-spawned"),
                        "Enemy action identity mismatch.");
                    if (!Int32.TryParse(ap[1], NumberStyles.Integer, Invariant, out wire) || wire < -1
                        || (wire >= 0 && ap[2] != "spawned"))
                        throw new InvalidOperationException("Invalid enemy wire ID.");
                    bool hostSpawned = ap[2] == "spawned";
                    string known;
                    while ((known = PickupRead("enemy-background-" + f)) == null) yield return null;
                    background = EnemyReadManifest(known);
                    var proof = new EnemyFrames();
                    AIActor replica = null;
                    long bindMs = -1, retireMs = -1;
                    bool seen = false, matched = false;
                    if (wire >= 0)
                    {
                        double bind = SynNow, due = bind + 3.0;
                        while (SynNow < due)
                        {
                            if (states.Contains(wire)) replica = Member(states[wire], "actor") as AIActor;
                            if (replica != null)
                            {
                                seen = true;
                                matched = String.Equals(replica.EnemyGuid, guid, StringComparison.OrdinalIgnoreCase);
                                bindMs = (long)((SynNow - bind) * 1000.0);
                                if (matched && guid == EnemyGrenade) grenadeAt = replica.CenterPosition;
                                SampleEnemy(replica, proof, j, wire, 0);
                                break;
                            }
                            yield return null;
                        }
                    }
                    OwnFile("enemy-seen-" + f, guid);
                    if (seen && matched)
                    {
                        int n = 1;
                        double next = SynNow + .10, until = SynNow + BodyWindow(replica);
                        while (SynNow < until && replica != null && states.Contains(wire)
                            && ReferenceEquals(Member(states[wire], "actor"), replica))
                        {
                            RegressionBody(j + ",\"wireId\":" + wire + ",\"object\":" + replica.GetInstanceID(),
                                replica.sprite, replica.spriteAnimator, null, "body_pose");
                            if (n <= 5 && SynNow >= next)
                            {
                                if (guid == EnemyGrenade) grenadeAt = replica.CenterPosition;
                                SampleEnemy(replica, proof, j, wire, n++);
                                next = SynNow + .10;
                            }
                            yield return null;
                        }
                    }
                    if (Env("PAD_AIM") == "1")
                    {
                        if (!matched || replica == null) throw new InvalidOperationException("Controller target missing");
                        foreach (object wait in ObserveControllerAim(p, replica, wire)) yield return wait;
                    }
                    OwnFile("enemy-sampled-" + f, guid);
                    if (marine && hostSpawned)
                        OwnFile("enemy-marine-proof-" + f, guid + (seen && matched && proof.visible ? ":ok" : ":unverified"));
                    while (!SweepSignal("enemy-end-" + f, guid)) yield return null;
                    double retireStart = SynNow;
                    while (wire >= 0 && SynNow < retireStart + 4.0 && (states.Contains(wire) || replica != null))
                        yield return null;
                    bool wireRetired = wire >= 0 && !states.Contains(wire), objectDestroyed = seen && replica == null;
                    if (Env("PAD_AIM") == "1" && matched)
                    {
                        int remaining = room.GetAutoAimTargets().Count(entry => ReferenceEquals(entry, replica));
                        EmitEvent("pad_retire", "{\"wire\":" + wire + ",\"remaining\":" + remaining + "}");
                        if (remaining != 0) throw new InvalidOperationException("Controller retained retired actor");
                    }
                    bool unregistered = seen && EnemyRoomUnregistered(room, replica);
                    if (wireRetired && objectDestroyed && unregistered)
                        retireMs = (long)((SynNow - retireStart) * 1000.0);
                    double settle = SynNow + 1.8;
                    // A replicated blast expires after six scaled seconds. Let its owner
                    // destroy the staged children, then scan both sides against the original baseline.
                    if (grenadeAt.HasValue && wireRetired && objectDestroyed && unregistered)
                    {
                        float afterFx = BraveTime.ScaledTimeSinceStartup + 7f;
                        double limit = Math.Min(sweepDeadline, SynNow + 10);
                        while (BraveTime.ScaledTimeSinceStartup < afterFx && SynNow < limit) yield return null;
                        yield return null; // deferred Unity destruction
                    }
                    while (SynNow < settle) yield return null;
                    bool clean, attributed;
                    List<Component> blockers = mimic ? new List<Component>() : null;
                    string left = EnemyResidueFields(dungeon, room, states, baseline, baseActors, background,
                        replica, hostSpawned, wire, sealedBefore, guid, dormant, out clean, out attributed, blockers, grenadeAt);
                    List<GameObject> waitFx = !clean && mimic && guids.Length == 1 && matched
                        && wireRetired && objectDestroyed && unregistered && p.CurrentRoom == room
                        && GameManager.Instance.Dungeon == dungeon && room.IsSealed == sealedBefore
                        ? EnemyMimicFxToAwait(guid, blockers, deathFx, baseDeathFx) : null;
                    if (waitFx != null)
                    {
                        string ids = string.Join(",", waitFx.Select(x => x.GetInstanceID().ToString(Invariant)).ToArray());
                        EmitEvent("enemy_retire_first_scan", j + ",\"wireId\":" + wire.ToString(Invariant)
                            + ",\"awaitedFxIds\":[" + ids + "]" + left + "}");
                        // Product fades for 2.2 BraveTime seconds and Destroy is deferred.
                        // Poll the actual Unity objects, not names, alpha or registry removal alone.
                        double waitStart = SynNow, waitUntil = Math.Min(sweepDeadline, waitStart + 6.0);
                        float gameSeconds = 0f;
                        while (SynNow < waitUntil && waitFx.Exists(x => x != null)
                            && GameManager.Instance.Dungeon == dungeon && p.CurrentRoom == room
                            && room.IsSealed == sealedBefore)
                        {
                            yield return null;
                            gameSeconds += BraveTime.DeltaTime;
                        }
                        bool inBudget = SynNow < waitUntil;
                        bool destroyed = !waitFx.Exists(x => x != null);
                        bool registryClear = !waitFx.Exists(obj => deathFx.Exists(x => ReferenceEquals(x, obj)));
                        left = EnemyResidueFields(dungeon, room, states, baseline, baseActors, background,
                            replica, hostSpawned, wire, sealedBefore, guid, dormant, out clean, out attributed);
                        bool scanClean = clean;
                        clean = scanClean && inBudget && destroyed && registryClear && p.CurrentRoom == room;
                        wireRetired = !states.Contains(wire);
                        unregistered = EnemyRoomUnregistered(room, replica);
                        EmitEvent("enemy_retire_rescan", j + ",\"wireId\":" + wire.ToString(Invariant)
                            + ",\"awaitedFxIds\":[" + ids + "],\"inBudget\":" + SynBool(inBudget)
                            + ",\"destroyed\":" + SynBool(destroyed) + ",\"registryClear\":" + SynBool(registryClear)
                            + ",\"scanClean\":" + SynBool(scanClean) + ",\"gameSeconds\":" + PickupNum(gameSeconds)
                            + ",\"waitMs\":" + ((long)((SynNow - waitStart) * 1000.0)).ToString(Invariant) + "}");
                    }
                    bool removed = wireRetired && objectDestroyed && unregistered && clean;
                    EmitEvent("enemy_sync_end", j + ",\"wireId\":" + wire.ToString(Invariant)
                        + ",\"seen\":" + SynBool(seen) + ",\"guidMatched\":" + SynBool(matched)
                        + ",\"active\":" + SynBool(proof.active) + ",\"finitePos\":" + SynBool(proof.finite)
                        + ",\"samples\":" + proof.samples.ToString(Invariant) + ",\"moved\":" + SynBool(proof.moved)
                        + ",\"spriteVisible\":" + SynBool(proof.visible) + ",\"bindSample\":" + SynBool(proof.bindSample)
                        + ",\"childVisible\":" + SynBool(proof.childVisible) + ",\"frameChanged\":" + SynBool(proof.frameChanged)
                        + ",\"objectDestroyed\":" + SynBool(objectDestroyed) + ",\"unregistered\":" + SynBool(unregistered)
                        + ",\"wireRetired\":" + SynBool(wireRetired) + ",\"removed\":" + SynBool(removed)
                        + ",\"hostSpawned\":" + SynBool(hostSpawned)
                        + ",\"bindMs\":" + bindMs.ToString(Invariant) + ",\"retireMs\":" + retireMs.ToString(Invariant) + left + "}");
                    string status = !clean ? (attributed ? "error" : "incomplete") : wire < 0 ? "incomplete" : removed ? "ok" : "error";
                    EmitEvent("case_end", j + ",\"status\":" + Quote(status) + "}");
                    bool safe = clean && (!hostSpawned || removed);
                    OwnFile("enemy-ack-" + f, guid + ":" + (safe ? "continue" : "stop"));
                    string decision;
                    while ((decision = PickupRead("enemy-resolve-" + f)) == null) yield return null;
                    CheckSyn(decision == guid + ":continue" || decision == guid + ":stop", "Invalid enemy disposition");
                    if (!safe || decision == guid + ":stop") yield break;
                    continue;
                }

                OwnFile("enemy-begin-" + f, guid);
                OwnFile("enemy-background-" + f, EnemyWireManifest(background));
                while (!SweepSignal("enemy-ready-" + f, guid)) yield return null;
                string peer;
                while ((peer = PickupRead("enemy-position-" + f)) == null) yield return null;
                string[] pos = peer.Split('|');
                CheckSyn(pos.Length == 5, "Invalid enemy arena witness.");
                Vector2 peerAt = SSParsePosition(pos[2] + "|" + pos[3]);
                bool matchingRoom = pos[0] + "|" + pos[1] == SSRoomKey(room) && pos[4] == "open";
                AIActor prefab = null, spawned = null;
                IntVector2 clearance = IntVector2.Zero;
                bool zeroFootprintFallback = false, silent = false, footprintRejected = false, marineProved = false;
                bool spawnedOk = false, noCell = false, protectedMimic = false, direct = false, retirementStarted = false;
                int wireId = -1;
                string detail = "", footprintSource = "", scan = "";
                try
                {
                    if ((mimic || marine) && guids.Length != 1) detail = "REQUIRES_ISOLATED_PROCESS";
                    else if (!matchingRoom || sealedBefore || p.CurrentRoom != room) detail = "ARENA_NOT_READY";
                    else
                    {
                        prefab = EnemyDatabase.GetOrLoadByGuid(guid);
                        if (prefab == null) detail = "PREFAB_UNAVAILABLE";
                        else
                        {
                            clearance = EnemyFixtureClearance(prefab, guid, bossSize, out zeroFootprintFallback, out footprintSource);
                            bool verified = clearance.x > 0 && clearance.y > 0 && clearance.x <= 32 && clearance.y <= 32;
                            bool large = bossSize.x > 0 && (clearance.x >= 8 || clearance.y >= 8);
                            bool ready = verified;
                            if (large && verified)
                            {
                                double waitInput = Math.Min(sweepDeadline, SynNow + 3.0);
                                while (p.IsInputOverridden && SynNow < waitInput) yield return null;
                                Vector2 hostTarget, peerTarget;
                                ready = EnemyCorner(dungeon, room, out hostTarget, out peerTarget)
                                    && EnemyPark(p, dungeon, room, hostTarget, out restore);
                                if (ready)
                                {
                                    OwnFile("enemy-park-" + f, SSPosition(peerTarget));
                                    yield return null;
                                    string witness;
                                    while ((witness = PickupRead("enemy-parked-" + f)) == null) yield return null;
                                    ready = witness != "unavailable" && EnemyParked(p, dungeon, room, hostTarget);
                                    if (ready)
                                    {
                                        peerAt = SSParsePosition(witness);
                                        ready = (peerAt - peerTarget).sqrMagnitude < .0625f
                                            && EnemyStandCell(dungeon, room, peerAt.ToIntVector2(VectorConversions.Floor));
                                    }
                                }
                            }
                            IntVector2? cell = ready ? FindSafeEnemyCell(room, p.CenterPosition, peerAt, clearance,
                                large, out scan) : null;
                            if (large && ready) scan += ",\"parkedHost\":" + Quote(SSPosition(p.CenterPosition))
                                + ",\"parkedPeer\":" + Quote(SSPosition(peerAt));
                            if (!verified) detail = "FOOTPRINT_UNVERIFIED";
                            else if (!ready) { noCell = true; detail = "PARK_UNAVAILABLE"; }
                            else if (!cell.HasValue) { noCell = true; detail = "NO_SAFE_CELL"; }
                            else
                            {
                                // No built-in wall correction: it could shift a verified footprint to an unchecked position.
                                spawned = marine ? SpawnGuardedBoss(mod, states, prefab, guid, room, cell.Value, peerAt, ref clearance, out detail)
                                    : AIActor.Spawn(prefab, cell.Value, room, false);
                                spawnedOk = spawned != null;
                                if (spawnedOk && guid == EnemyGrenade) grenadeAt = spawned.CenterPosition;
                                if (marine && !spawnedOk) detail = "MARINE_" + detail;
                                if (spawnedOk && nonlethal)
                                {
                                    spawned.PreventAutoKillOnBossDeath = true;
                                    protectedMimic = mimic && spawned.PreventAutoKillOnBossDeath;
                                    if (guid == EnemyMetalGearRat && !EnemyAlignRat(spawned, cell.Value, clearance))
                                    {
                                        // Reject before ticking, binding, or advertising the out-of-bounds fixture.
                                        direct = RetireEnemyFixture(mod, states, room, spawned, guid, -1, out silent);
                                        retirementStarted = true;
                                        footprintRejected = true;
                                        spawnedOk = false;
                                        detail = "FOOTPRINT_EXCEEDS_ROOM";
                                        double rejectedUntil = SynNow + 2.0;
                                        while (spawned != null && SynNow < rejectedUntil) yield return null;
                                        CheckSyn(spawned == null && EnemyRoomUnregistered(room, spawned), "Rejected Rat fixture failed to retire");
                                    }
                                }
                                double bindUntil = SynNow + 3.0;
                                while (spawnedOk && wireId < 0 && SynNow < bindUntil)
                                {
                                    foreach (DictionaryEntry pair in states)
                                        if (ReferenceEquals(Member(pair.Value, "actor"), spawned))
                                        { wireId = (int)pair.Key; break; }
                                    if (wireId < 0) yield return null;
                                }
                            }
                        }
                    }
                    OwnFile("enemy-action-" + f, guid + ":" + wireId.ToString(Invariant)
                        + ":" + (spawnedOk ? "spawned" : "not-spawned"));
                    while (!SweepSignal("enemy-seen-" + f, guid)) yield return null;
                    if (spawnedOk)
                    {
                        double observe = SynNow + BodyWindow(spawned);
                        while (SynNow < observe && spawned != null && wireId >= 0 && states.Contains(wireId)
                            && ReferenceEquals(Member(states[wireId], "actor"), spawned))
                        {
                            RegressionBody(j + ",\"wireId\":" + wireId + ",\"object\":" + spawned.GetInstanceID(),
                                spawned.sprite, spawned.spriteAnimator, null, "body_pose");
                            yield return null;
                        }
                        while (!SweepSignal("enemy-sampled-" + f, guid)) yield return null;
                        if (marine)
                        {
                            string witness;
                            while ((witness = PickupRead("enemy-marine-proof-" + f)) == null) yield return null;
                            var sample = new EnemyFrames();
                            SampleEnemy(spawned, sample, j, wireId, 0);
                            marineProved = wireId >= 0 && witness == guid + ":ok" && sample.visible
                                && MarineGuards(spawned) && p.CurrentRoom == room;
                            EmitEvent("enemy_marine_guard", j + ",\"proved\":" + SynBool(marineProved) + "}");
                            if (!marineProved) detail = "MARINE_RENDER_OR_GUARD_UNVERIFIED";
                        }
                        if (spawned != null && guid == EnemyGrenade) grenadeAt = spawned.CenterPosition;
                        retirementStarted = true;
                        direct = RetireEnemyFixture(mod, states, room, spawned, guid, wireId, out silent);
                        if (bossSize.x > 0 && !silent) detail = "SILENT_RETIRE_UNVERIFIED";
                        double retiring = SynNow + 4.0;
                        while (SynNow < retiring && (spawned != null || (wireId >= 0 && states.Contains(wireId))))
                            yield return null;
                    }
                }
                finally
                {
                    if (!retirementStarted && spawned != null)
                        RetireEnemyFixture(mod, states, room, spawned, guid, wireId, out silent);
                }
                OwnFile("enemy-end-" + f, guid);
                string clientDisposition;
                while ((clientDisposition = PickupRead("enemy-ack-" + f)) == null) yield return null;
                CheckSyn(clientDisposition == guid + ":continue" || clientDisposition == guid + ":stop", "Invalid observer disposition");
                double tail = SynNow + 0.6;
                while (SynNow < tail) yield return null;
                bool hostClean, hostAttributed;
                string residual = EnemyResidueFields(dungeon, room, states, baseline, baseActors, background,
                    spawned, spawnedOk || footprintRejected, wireId, sealedBefore, guid, dormant, out hostClean, out hostAttributed,
                    grenadeAt: grenadeAt);
                bool objectGone = spawnedOk && spawned == null;
                bool roomGone = spawnedOk && EnemyRoomUnregistered(room, spawned);
                bool wireGone = wireId >= 0 && !states.Contains(wireId);
                bool removedOk = objectGone && roomGone && wireGone && hostClean && (bossSize.x == 0 || silent)
                    && (!marine || marineProved);
                EmitEvent("case_end", j + ",\"status\":" + Quote(!hostClean ? (hostAttributed ? "error" : "incomplete")
                    : wireId < 0 ? "incomplete" : removedOk ? "ok" : "error")
                    + ",\"spawned\":" + SynBool(spawnedOk) + ",\"noSafeCell\":" + SynBool(noCell)
                    + ",\"wireId\":" + wireId.ToString(Invariant) + ",\"removed\":" + SynBool(removedOk)
                    + ",\"objectDestroyed\":" + SynBool(objectGone) + ",\"unregistered\":" + SynBool(roomGone)
                    + ",\"wireRetired\":" + SynBool(wireGone)
                    + ",\"clearanceX\":" + clearance.x.ToString(Invariant) + ",\"clearanceY\":" + clearance.y.ToString(Invariant)
                    + ",\"zeroFootprintFallback\":" + SynBool(zeroFootprintFallback)
                    + ",\"footprintSource\":" + Quote(footprintSource) + ",\"silentRetireMarked\":" + SynBool(silent)
                    + ",\"roomWidth\":" + room.area.dimensions.x + ",\"roomHeight\":" + room.area.dimensions.y + scan
                    + ",\"protectedMimic\":" + SynBool(protectedMimic) + ",\"directDeregister\":" + SynBool(direct)
                    + ",\"detail\":" + Quote(detail) + residual + "}");
                bool safeNext = hostClean && (!spawnedOk || removedOk) && clientDisposition == guid + ":continue";
                OwnFile("enemy-resolve-" + f, guid + (safeNext ? ":continue" : ":stop"));
                if (!safeNext) yield break;
            }
        }
        finally
        {
            if (restore != null) restore();
            if (p != null && p.healthHaver != null) p.healthHaver.IsVulnerable = origVuln;
        }
    }
}
