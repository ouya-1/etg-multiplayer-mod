using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using BepInEx;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

[BepInPlugin("com.local.etg.multiplayer.fourtest", "EtG Four Player Scenario", "1.0.0")]
[BepInDependency(EtgMultiplayerPlugin.PluginGuid)]
public sealed partial class FourPlayerScenario : BaseUnityPlugin
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    private string role;
    private string root;
    private string directory;
    private StreamWriter report;
    private EtgMultiplayerPlugin mod;
    private int checks;
    private int failures;
    private bool failed;
    private static FourPlayerScenario activeScenario;
    private readonly HashSet<int> droppedSpawns = new HashSet<int>();
    private readonly HashSet<int> recoveredSpawns = new HashSet<int>();
    private bool droppedSecretFloorRemoval;
    internal bool droppedEnvironmentRequest;
    private static readonly string[] Roles = new string[] { "A", "B", "C", "D" };
    private static readonly string[] Characters = new string[] { "PlayerRogue", "PlayerConvict", "PlayerMarine", "PlayerGuide" };
    private static readonly int[] Identities = new int[] { 0, 1, 5, 6 };
    private static string characterOverrideSpec;
    // Per-role character override ("D=PlayerEevee") for runs that have to put a specific character on
    // a role - the plan names Eevee, whose outline depends on native state a ghost does not carry.
    // The request is applied to the tables every scenario reads, so the selector check, the ghost
    // drawing and the outline pass all see the same character.  An unknown prefab is still
    // requested and shows up as "not selectable" instead of being silently swapped.
    private static void ApplyRoleCharacters(string spec)
    {
        if (string.IsNullOrEmpty(spec) || spec == characterOverrideSpec) return;
        characterOverrideSpec = spec;
        foreach (string part in spec.Split(','))
        {
            string[] kv = part.Split('=');
            if (kv.Length != 2) continue;
            int index = Array.IndexOf(Roles, kv[0].Trim());
            if (index < 0) continue;
            string prefab = kv[1].Trim();
            Characters[index] = prefab;
            Identities[index] = IdentityForPrefab(prefab);
        }
    }
    // PlayableCharacters values read from Assembly-CSharp by reflection and cross-checked against
    // this install's own CharacterSelectController.GetCharacterPathFromIdentity table (offline
    // probe, build/_asm_probe/AsmEnum.cs): Pilot 0 (this install's table maps it to the Rogue
    // prefab), Convict 1, Robot 2, Ninja 3, Cosmonaut 4, Soldier 5 (the Marine prefab), Guide 6,
    // CoopCultist 7, Bullet 8, Eevee 9, Gunslinger 10.  The four defaults keep the mapping this
    // fixture has always used; anything unmapped keeps its previous value and fails the identity
    // check loudly instead of being silently swapped.
    private static int IdentityForPrefab(string prefab)
    {
        if (prefab == "PlayerEevee") return 9;
        if (prefab == "PlayerRogue") return 0;
        if (prefab == "PlayerConvict") return 1;
        if (prefab == "PlayerMarine") return 5;
        if (prefab == "PlayerGuide") return 6;
        if (prefab == "PlayerRobot") return 2;
        if (prefab == "PlayerBullet") return 8;
        if (prefab == "PlayerCoopCultist") return 7;
        if (prefab == "PlayerGunslinger") return 10;
        return -1;
    }
    private static bool RoleCharacterOverridden() { return !string.IsNullOrEmpty(characterOverrideSpec); }
    // Per-role alternate-costume request ("C=1"), the native selector's own "PlayerX (alt)" flag.  A
    // character in its alternate costume is a different animation library and often a different
    // atlas, so the model a teammate is drawn with depends on the receiver applying that costume
    // state - the exact thing the user's "same teammate, different model on different ends" report
    // is about.  Absent means every role keeps the base costume, as every earlier run did.
    private static string roleAltCostumeSpec;
    private static readonly bool[] roleAltCostume = new bool[4];

    private static void ApplyRoleAltCostumes(string spec)
    {
        if (string.IsNullOrEmpty(spec) || spec == roleAltCostumeSpec) return;
        roleAltCostumeSpec = spec;
        for (int i = 0; i < roleAltCostume.Length; i++) roleAltCostume[i] = false;
        foreach (string part in spec.Split(','))
        {
            string[] kv = part.Split('=');
            if (kv.Length != 2) continue;
            int index = Array.IndexOf(Roles, kv[0].Trim());
            if (index < 0) continue;
            roleAltCostume[index] = kv[1].Trim() == "1" || kv[1].Trim() == "true";
        }
    }

    private bool RoleWantsAltCostume() { return roleAltCostume[Array.IndexOf(Roles, role)]; }
    private static bool RoleAltCostumeRequested() { return !string.IsNullOrEmpty(roleAltCostumeSpec); }
    private bool environmentActionSent;

    private void Awake()
    {
        string[] args = Environment.GetCommandLineArgs();
        role = Argument(args, "-etgm-four-role");
        if (Array.IndexOf(Roles, role) < 0) { role = null; return; }
        root = Path.GetFullPath(Argument(args, "-etgm-four-root"));
        string allowed = Path.GetFullPath(Path.Combine(Paths.GameRootPath, "multiplayer_mod/build/four-player"));
        string runtimeRoot = Path.GetFullPath(Path.Combine(Paths.BepInExRootPath, ".."));
        bool isolated = File.Exists(Path.Combine(runtimeRoot, "r1-owned-runtime.json"))
            && string.Equals(runtimeRoot.TrimEnd('\\'),
                Path.GetFullPath(Path.Combine(Path.Combine(root, "runtime"), role)).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        if (Argument(args, "-etgm-isolated-runtime") == "true" && !isolated)
            throw new InvalidOperationException("R1 runtime isolation marker/path did not match.");
        if (!isolated && !root.StartsWith(allowed + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Four-player test output must stay inside its workspace directory.");
        directory = Path.Combine(root, role);
        if (isolated)
        {
            string plugins = Path.GetFullPath(Path.Combine(runtimeRoot, "BepInEx/plugins"));
            string config = Path.GetFullPath(Path.Combine(runtimeRoot, "BepInEx/config"));
            if (!string.Equals(Paths.PluginPath.TrimEnd('\\'), plugins.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)
                || !string.Equals(Paths.ConfigPath.TrimEnd('\\'), config.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)
                || !typeof(FourPlayerScenario).Assembly.Location.StartsWith(plugins + "\\", StringComparison.OrdinalIgnoreCase)
                || !typeof(EtgMultiplayerPlugin).Assembly.Location.StartsWith(plugins + "\\", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("R1 plugin/config/assembly escaped its isolated runtime.");
            if (Argument(args, "-etgm-no-desktop-input") != "true")
                throw new InvalidOperationException("Isolated tests require the desktop cursor guard.");
            TestDesktopGuard.Install();
            isolatedDesktopGuard = true;
            Directory.CreateDirectory(directory);
            R1Evidence.WriteOnce(Path.Combine(directory, "desktop-guard-ready.ok"),
                "cursor hooks installed\nplugins=" + plugins + "\nconfig=" + config + "\n");
        }
        if (!isolatedDesktopGuard)
        {
            TestDesktopGuard.Install();
            isolatedDesktopGuard = true;
        }
        string save = Path.Combine(directory, "save");
        Directory.CreateDirectory(save);
        SaveManager.SavePath = save;
        SaveManager.OldSavePath = Path.Combine(save, "legacy");
        SaveManager.PreventMidgameSaveDeletionOnExit = true;
        Foyer.DoIntroSequence = false;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = 30;
        FourPlayerScenarioBridge.Role = role;
        string roleCountArgument = Argument(args, "-etgm-four-rolecount");
        int parsedRoleCount;
        if (roleCountArgument != null
            && int.TryParse(roleCountArgument, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedRoleCount))
            activeRoleCount = Mathf.Clamp(parsedRoleCount, 1, 4);
        report = new StreamWriter(Path.Combine(directory, "result.log"), false, Encoding.UTF8);
        report.AutoFlush = true;
        activeScenario = this;
        // The per-role character override is applied before any scenario reads the tables, so the
        // selector check, the ghost drawing, the identity check and the model-parity stage all see
        // the same characters.  The dungeon path applies it too; the call is idempotent.
        ApplyRoleCharacters(Argument(args, "-etgm-role-characters"));
        ApplyRoleAltCostumes(Argument(args, "-etgm-role-altcostume"));
        string requestedScenario = Argument(args, "-etgm-four-scenario");
        if (requestedScenario != "dungeon" && requestedScenario != "promo")
        {
        new Harmony("com.local.etg.multiplayer.fourtest.drop").Patch(
            typeof(EtgMultiplayerPlugin).GetMethod("HandleEnemySpawn", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("DropInitialEnemyDefinitions")),
            postfix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("RecordRecoveredEnemyDefinitions")));
        new Harmony("com.local.etg.multiplayer.fourtest.hitack").Patch(
            typeof(EtgMultiplayerPlugin).GetMethod("HandleWorldPacket", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("DropFirstHitAcknowledgement")));
        new Harmony("com.local.etg.multiplayer.fourtest.vitals").Patch(
            typeof(EtgMultiplayerPlugin).GetMethod("HandleWorldPacket", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("DropFirstContactAck")));
        new Harmony("com.local.etg.multiplayer.fourtest.report").Patch(
            typeof(EtgMultiplayerPlugin).GetMethod("SendTo", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("DropFirstDamageVitalsReport")));
        new Harmony("com.local.etg.multiplayer.fourtest.removal").Patch(
            typeof(EtgMultiplayerPlugin).GetMethod("HandleWorldPacket", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("DropSecretFloorRemoval")));
        new Harmony("com.local.etg.multiplayer.fourtest.envreq").Patch(
            typeof(EtgMultiplayerPlugin).GetMethod("SendTo", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("DropFirstEnvironmentRequest")));
        new Harmony("com.local.etg.multiplayer.fourtest.deathdrop").Patch(
            typeof(EtgMultiplayerPlugin).GetMethod("HandleWorldPacket", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("DropFirstDeathDescriptor")));
        new Harmony("com.local.etg.multiplayer.fourtest.removalhold").Patch(
            typeof(EtgMultiplayerPlugin).GetMethod("HandleWorldPacket", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("HoldFirstPickupRemoval")));
        new Harmony("com.local.etg.multiplayer.fourtest.coinresult").Patch(
            typeof(EtgMultiplayerPlugin).GetMethod("HandleWorldPacket", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("DropFirstCoinResult")));
        InstallEquipmentTestHooks();
        InstallLifecycleTestHooks();
        InstallBossTestHooks();
        InstallExplorationTestHooks();
        InstallPlayerShotTestHooks();
        InstallPlayerMeshTestHooks();
        InstallReconnectTestHooks();
        InstallHostContinuationTestHooks();
        InstallSpectreTestHooks();
        InstallStutterTestHooks();
        InstallMineCartTestHooks();
        InstallProgressionTestHooks();
        InstallJammedTestHooks();
        InstallLobbyReliabilityHooks();
        InstallFoyerInteractionHooks();
        }
        else if (requestedScenario == "dungeon")
        {
            InstallLifecycleTestHooks();
            // The dungeon cases carry the weapon mechanisms, and one of them (the beam's ending
            // loss) needs a directed drop on the receive entry.  The installer is inert for a
            // dungeon run until the mechanism arms it, so nothing else changes.
            InstallPlayerShotTestHooks();
        }
        if (requestedScenario == "promo") InstallFoyerInteractionHooks();
        Log("BOOT role=" + role + " pid=" + System.Diagnostics.Process.GetCurrentProcess().Id);
        if (isolated) Log("ISOLATED exe=" + Paths.ExecutablePath + " plugins=" + Paths.PluginPath
            + " config=" + Paths.ConfigPath + " save=" + SaveManager.SavePath);
        Mark("boot");
    }

    private IEnumerator Start()
    {
        if (role == null) yield break;
        Log("START frame=" + Time.frameCount + " time=" + Time.realtimeSinceStartup);
        mod = EtgMultiplayerPlugin.Instance;
        string scenarioName = Argument(Environment.GetCommandLineArgs(), "-etgm-four-scenario");
        IEnumerator scenario = scenarioName == "routes" ? (IEnumerator)RunRoutesScenario()
            : scenarioName == "pickups" ? (IEnumerator)RunPickupsScenario()
            : scenarioName == "lifecycle" ? (IEnumerator)RunLifecycleScenario(false, false)
            : scenarioName == "deaths" ? (IEnumerator)RunLifecycleScenario(true, false)
            : scenarioName == "wipe" ? (IEnumerator)RunLifecycleScenario(false, true)
            : scenarioName == "boss" || scenarioName == "victory" || scenarioName == "twins" || scenarioName == "gorgun"
                || scenarioName == "twins-arena" || scenarioName == "gorgun-arena" ? (IEnumerator)RunBossScenario()
            : scenarioName == "exploration" ? (IEnumerator)RunExplorationScenario()
            : scenarioName == "environment" ? (IEnumerator)RunEnvironmentScenario()
            : scenarioName == "currency" ? (IEnumerator)RunCurrencyScenario()
            : scenarioName == "hearts" ? (IEnumerator)RunHeartScenario()
            : scenarioName == "curse" ? (IEnumerator)RunCurseScenario()
            : scenarioName == "meta" ? (IEnumerator)RunMetaScenario()
            : scenarioName == "txn" ? (IEnumerator)RunTxnScenario()
            : scenarioName == "spectre" ? (IEnumerator)RunSpectreScenario()
            : scenarioName == "pause-exit" || scenarioName == "menu" ? (IEnumerator)RunPauseExitScenario()
            : scenarioName == "saveexit-rejoin" ? (IEnumerator)RunSaveExitRejoinScenario()
            : scenarioName == "foyer" || scenarioName == "lobby-reliability"
                ? (IEnumerator)RunFoyerScenario()
            : scenarioName == "shots" ? (IEnumerator)RunPlayerShotsScenario()
            : scenarioName == "native-range" || scenarioName == "native-cleanup" ? (IEnumerator)RunNativeRangeScenario()
            : scenarioName == "hud" ? (IEnumerator)RunHudScenario()
            : scenarioName == "meshes" ? (IEnumerator)RunPlayerMeshesScenario()
            : scenarioName == "reconnect" ? (IEnumerator)RunReconnectScenario()
            : scenarioName == "host-resume" ? (IEnumerator)RunHostContinuationScenario()
            : scenarioName == "stutter" ? (IEnumerator)RunStutterScenario()
            : scenarioName == "cart" ? (IEnumerator)RunMineCartScenario()
            : scenarioName == "progression" ? (IEnumerator)RunProgressionScenario()
            : scenarioName == "jammed" ? (IEnumerator)RunJammedScenario()
            : scenarioName == "dungeon" ? (IEnumerator)RunDungeonScenario()
            : scenarioName == "trailer" ? (IEnumerator)RunTrailerScenario()
            : scenarioName == "promo" ? (IEnumerator)RunPromoScenario()
            : scenarioName == "paritysweep" ? (IEnumerator)RunParitySweepScenario()
            : RunScenario();
        if (DeathDescriptorDropArmed()) deathDropArmed = true;
        {
            float every;
            if (float.TryParse(Argument(Environment.GetCommandLineArgs(), "-etgm-visual-every"), out every) && every > 0f)
            {
                visualEverySeconds = every;
                nextVisualAt = Time.realtimeSinceStartup + every;
            }
            // R8 同房同机位：`-etgm-visual-intro-only 1` ⇒ 只在**Boss 演出期**发抓帧请求。
            // 演出期四端相机由产品强制成主机的 `frame.camera`（同一机位），是唯一"四端画面可比"的窗口；
            // 演出结束后四端相机各自跟人 ⇒ 同序号帧也不可逐像素比（v2 的 F 项就是卡在这里）。
            visualIntroOnly = Argument(Environment.GetCommandLineArgs(), "-etgm-visual-intro-only") == "1";
        }
        Stack<IEnumerator> routines = new Stack<IEnumerator>();
        routines.Push(scenario);
        try
        {
            while (routines.Count > 0)
            {
                // R1/R8：**引擎帧缓冲**截图（每端自己的画面，不受桌面遮挡/DPI 影响）。开关
                // `-etgm-visual-every <秒>`（默认关）。桌面抓图在遮挡下会拿到假阳性（R1 三坑），帧缓冲不会，
                // 因此四端跑批的可视证据以此为准；判读的是"四个画面是否对得上"。
                // **同步**：主机按节拍写 `visual-request.txt`（递增序号），四端看到新序号就各抓一帧 ⇒
                // 四张图是**同一瞬间**的四个画面，才谈得上"对得上"。
                if (visualEverySeconds > 0f)
                {
                    if (role == "A" && Time.realtimeSinceStartup >= nextVisualAt
                        && (!visualIntroOnly || GameManager.IsBossIntro))
                    {
                        nextVisualAt = Time.realtimeSinceStartup + visualEverySeconds;
                        try
                        {
                            File.WriteAllText(Path.Combine(root, "visual-request.txt"),
                                (++visualShots).ToString() + "\t" + Time.realtimeSinceStartup.ToString("0.00"));
                        }
                        catch (Exception e) { Log("VISUAL-REQUEST write failed: " + e.Message); }
                    }
                    int requested;
                    if (VisualRequestPending(out requested)) yield return VisualShot(requested);
                }
                bool moved = false;
                object next = null;
                try
                {
                    IEnumerator current = routines.Peek();
                    moved = current.MoveNext();
                    if (moved) next = current.Current;
                }
                catch (Exception e) { Check(false, "scenario exception: " + e); break; }
                if (!moved)
                {
                    IDisposable disposable = routines.Pop() as IDisposable;
                    if (disposable != null) disposable.Dispose();
                    continue;
                }
                // #241: every fixture coroutine yields through this pump, so one interception here
                // bounds all of their presented-frame waits. The helper is pushed onto the same stack
                // (below), so a timeout throws from MoveNext (:311) into the existing catch (:314):
                // Check(false) + break, and the tail still writes RESULT/result.ok and quits.
                if (next is WaitForEndOfFrame)
                    next = FourPlayerFrameWaitBound.PresentedFrame(this,
                        "presented-frame " + (lastStage ?? "unknown"), 2f, Log,
                        delegate(string message) { throw new InvalidOperationException(message); });
                IEnumerator nested = next as IEnumerator;
                if (nested != null) routines.Push(nested);
                else yield return next;
            }
        }
        finally
        {
            while (routines.Count > 0)
            {
                IDisposable disposable = routines.Pop() as IDisposable;
                if (disposable != null)
                    try { disposable.Dispose(); }
                    catch (Exception e) { Check(false, "scenario disposal: " + e); }
            }
        }
        if (scenarioName == "dungeon") yield return VerifyTestShutdown();
        string result = "RESULT: " + (checks - failures) + "/" + checks + " passed; failures=" + failures;
        Log(result);
        report.Flush();
        File.WriteAllText(Path.Combine(directory, "result.ok"), result + Environment.NewLine);
        Log("EXIT_REQUESTED");
        report.Flush();
        report.Dispose();
        report = null;
        Application.Quit();
    }

    private IEnumerator RunScenario()
    {
        yield return WaitFor("main menu", delegate
        {
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            return menu != null && GameManager.Instance != null && !GameManager.Instance.IsLoadingLevel
                && (bool)typeof(MainMenuFoyerController).GetField("Initialized", Hidden).GetValue(menu);
        }, 60f);
        if (failed) yield break;
        Screen.SetResolution(960, 540, false);
        MainMenuFoyerController mainMenu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
        typeof(MainMenuFoyerController).GetMethod("NewGameInternal", Hidden).Invoke(mainMenu, null);
        yield return WaitFor("character selector", delegate
        {
            return Foyer.Instance != null && Foyer.Instance.CurrentSelectedCharacterFlag != null;
        }, 20f);
        if (failed) yield break;

        string character = Characters[Array.IndexOf(Roles, role)];
        FoyerCharacterSelectFlag selected = null;
        foreach (FoyerCharacterSelectFlag flag in UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>())
            if (flag.CharacterPrefabPath == character && !flag.IsAlternateCostume && flag.CanBeSelected())
            { selected = flag; break; }
        Check(selected != null, "requested base character is selectable: " + character);
        if (failed) yield break;
        Foyer.Instance.StartCoroutine(Foyer.Instance.OnSelectedCharacter(0f, selected));
        yield return WaitFor("local player", delegate
        {
            return GameManager.Instance.PrimaryPlayer != null && !GameManager.Instance.PrimaryPlayer.IsInputOverridden;
        }, 15f);
        if (failed) yield break;
        GameManager.Instance.PrimaryPlayer.SetInputOverride("etgm-four-test");
        Check((int)GameManager.Instance.PrimaryPlayer.characterIdentity == Identities[Array.IndexOf(Roles, role)],
            "correct local character");
        Mark("selected");
        yield return WaitFor("all four character selections", delegate { return AllMarked("selected"); }, 150f);
        if (failed) yield break;
        yield return WaitFor("three remote players in foyer", delegate { return ReadyPlayers(0); }, 30f);
        if (failed) yield break;
        Check(Map("peers").Count == (role == "A" ? 3 : 1), "physical topology uses only host-client connections");
        Check(Map("ghosts").Count == 3, "three remote ghost objects exist in the foyer");
        Mark("foyer");
        yield return WaitFor("all four foyer acknowledgements", delegate { return AllMarked("foyer"); }, 30f);
        if (failed) yield break;
        yield return WaitFor("authoritative foyer lobby roster", delegate
        {
            return (Field<byte>("lobbyMembers") & 15) == 15 && Field<uint>("lobbyEpoch") != 0;
        }, 30f);
        if (failed) yield break;
        GameManager.Instance.PrimaryPlayer.ClearInputOverride("etgm-four-test");
        yield return AssembleNativeFoyer(438270);
        if (failed) yield break;

        for (int floor = 1; floor <= 3; floor++)
        {
            int targetFloor = floor;
            yield return WaitFor("native floor " + floor, delegate { return FloorReady(targetFloor); }, 60f);
            if (failed) yield break;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            player.SetInputOverride("etgm-four-test");
            byte slot = Field<byte>("mySlot");
            Vector2 spot;
            Check(FindFormationSpot(slot, out spot), "formation has a distinct valid ground cell");
            if (failed) yield break;
            player.WarpToPoint(spot, false, true);
            player.specRigidbody.Velocity = Vector2.zero;
            string stage = "floor" + floor;
            Mark(stage + "-moved");
            yield return WaitFor("all formation moves on " + stage, delegate { return AllMarked(stage + "-moved"); }, 30f);
            if (failed) yield break;
            float settledAfter = Time.unscaledTime + 0.4f;
            yield return WaitFor("fresh relayed positions on " + stage, delegate
            {
                return ReadyPlayers(targetFloor) && GhostsMatch(settledAfter) && Map("pendingEnemySpawns").Count == 0;
            }, 20f);
            if (failed) yield break;
            if (role != "A" && floor == 1)
            {
                yield return WaitFor("dropped enemy definitions recovered over UDP", delegate
                {
                    if (droppedSpawns.Count != 3 || recoveredSpawns.Count == 0
                        || Field<long>("enemyRecoveryRequestsSent") == 0) return false;
                    // The tombstone ledger is a dictionary now (id -> burial time,
                    // with a lifetime) rather than a bare set, so it is read through
                    // IDictionary; the meaning of the check is unchanged.
                    IDictionary removed = Map("removedEnemyIds");
                    foreach (int id in droppedSpawns)
                    {
                        if (removed.Contains(id)) continue;
                        object state = Map("enemyStates")[id];
                        if (state == null || Value<AIActor>(state, "actor") == null
                            || Value<float>(state, "lastPacket") < 0f) return false;
                    }
                    return true;
                }, 20f);
                if (failed) yield break;
            }
            if (floor == 1)
            {
                yield return RunCombatScenario();
                if (failed) yield break;
                yield return RunIncomingAttackScenario();
                if (failed) yield break;
            }
            yield return WaitForEnemyConvergence(stage);
            if (failed) yield break;
            if (role == "D" && floor == 2)
                Check(droppedSecretFloorRemoval, "the secret-floor test actually loses an enemy removal datagram");
            Check(GhostVisualsReady(), "all three ghosts have rendered sprite meshes on " + stage);
            Check(Map("enemyStates").Count > 0, "enemy state exists on " + stage);
            yield return Capture(stage);
            if (failed) yield break;
            WriteState(stage);
            Mark(stage);
            yield return WaitFor("all four checkpoints on " + stage, delegate { return AllMarked(stage); }, 30f);
            if (failed) yield break;
            if (floor < 3)
            {
                player.ClearInputOverride("etgm-four-test");
                if (role == "A")
                {
                    if (floor == 1) GameManager.Instance.LoadCustomLevel("tt_sewer");
                    else GameManager.Instance.LoadNextLevel();
                }
            }
        }
        if (role != "A") Check(Field<long>("nativeDescriptorLoads") == 3,
            "each chosen world causes exactly one native descriptor load");
        else
        {
            yield return WaitFor("all clients acknowledged the final native world", delegate
            {
                foreach (DictionaryEntry entry in Map("peers"))
                    if (Value<int>(entry.Value, "loadedFloor") != 3) return false;
                return true;
            }, 10f);
            if (failed) yield break;
        }
        Mark("complete");
        yield return WaitFor("all four completions", delegate { return AllMarked("complete"); }, 20f);
    }

    private bool FloorReady(int floor)
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || gm.IsFoyer || gm.IsLoadingLevel || gm.PrimaryPlayer == null || gm.Dungeon == null
            || gm.Dungeon.data == null || gm.PrimaryPlayer.specRigidbody == null) return false;
        PlayerController player = gm.PrimaryPlayer;
        if (player.IsFalling || player.CurrentInputState != PlayerInputState.AllInput || player.IsInputOverridden
            || player.CurrentRoom == null || !gm.Dungeon.data.rooms.Contains(player.CurrentRoom)) return false;
        if (Field<int>(role == "A" ? "hostFloorCounter" : "myFloor") != floor) return false;
        if (role != "A" && (Field<float>("followLoadTimer") >= 0f || Field<bool>("pendingStartSeen"))) return false;
        return gm.Dungeon.tileIndices.tilesetId == (floor == 1
            ? GlobalDungeonData.ValidTilesets.CASTLEGEON : floor == 2
                ? GlobalDungeonData.ValidTilesets.SEWERGEON : GlobalDungeonData.ValidTilesets.GUNGEON);
    }

    public static bool DropInitialEnemyDefinitions(byte[] data)
    {
        FourPlayerScenario scenario = activeScenario;
        if (scenario == null || scenario.role == "A" || scenario.mod == null
            || scenario.Field<int>("myFloor") != 1 || scenario.droppedSpawns.Count >= 3) return true;
        int id = BitConverter.ToUInt16(data, 6);
        if (!scenario.droppedSpawns.Add(id)) return true;
        scenario.Log("TEST DROP initial SPAWN id=" + id);
        return false;
    }

    public static void RecordRecoveredEnemyDefinitions(byte[] data)
    {
        FourPlayerScenario scenario = activeScenario;
        if (scenario == null || scenario.mod == null) return;
        int id = BitConverter.ToUInt16(data, 6);
        if (!scenario.droppedSpawns.Contains(id)) return;
        object state = scenario.Map("enemyStates")[id];
        if (state != null && Value<AIActor>(state, "actor") != null && scenario.recoveredSpawns.Add(id))
            scenario.Log("TEST RECOVERED dropped SPAWN id=" + id);
    }

    public static bool DropSecretFloorRemoval(byte[] data)
    {
        FourPlayerScenario scenario = activeScenario;
        if (scenario == null || scenario.mod == null || scenario.role != "D" || data[4] != 0x11
            || data[6] == 0 || scenario.droppedSecretFloorRemoval || scenario.Field<int>("myFloor") != 2
            || Argument(Environment.GetCommandLineArgs(), "-etgm-four-scenario") != "vitals") return true;
        scenario.droppedSecretFloorRemoval = true;
        scenario.Log("TEST DROP first secret-floor enemy removal count=" + data[6]);
        return false;
    }

    private HashSet<int> LiveEnemyIds()
    {
        HashSet<int> ids = new HashSet<int>();
        foreach (DictionaryEntry entry in Map("enemyStates"))
            if (Value<AIActor>(entry.Value, "actor") != null) ids.Add((int)entry.Key);
        return ids;
    }

    private IEnumerator WaitForEnemyConvergence(string stage)
    {
        string manifest = Path.Combine(Path.Combine(root, "A"), stage + "-enemy-manifest.txt");
        HashSet<int> expected = null;
        if (role == "A")
        {
            HashSet<int> previous = LiveEnemyIds();
            float stableSince = Time.unscaledTime;
            yield return WaitFor(stage + " host enemy set stops changing", delegate
            {
                HashSet<int> current = LiveEnemyIds();
                if (!current.SetEquals(previous)) { previous = current; stableSince = Time.unscaledTime; }
                return Time.unscaledTime - stableSince >= 0.5f;
            }, 10f);
            if (failed) yield break;
            expected = previous;
            List<int> ordered = new List<int>(expected);
            ordered.Sort();
            string[] lines = ordered.ConvertAll(delegate(int id) { return id.ToString(CultureInfo.InvariantCulture); }).ToArray();
            File.WriteAllLines(manifest + ".pending", lines);
            File.Move(manifest + ".pending", manifest);
        }
        yield return WaitFor(stage + " host enemy manifest", delegate { return File.Exists(manifest); }, 15f);
        if (failed) yield break;
        if (expected == null)
        {
            expected = new HashSet<int>();
            foreach (string line in File.ReadAllLines(manifest)) expected.Add(int.Parse(line, CultureInfo.InvariantCulture));
        }
        bool loggedMismatch = false;
        float matchedSince = -1f;
        yield return WaitFor(stage + " complete live enemy set converges", delegate
        {
            HashSet<int> observed = LiveEnemyIds();
            bool matching = observed.SetEquals(expected) && Map("pendingEnemySpawns").Count == 0
                && Field<HashSet<int>>("missingEnemyIds").Count == 0;
            if (!matching)
            {
                matchedSince = -1f;
                if (!loggedMismatch)
                {
                    loggedMismatch = true;
                    foreach (int id in observed)
                        if (!expected.Contains(id))
                        {
                            object state = Map("enemyStates")[id];
                            Log("CONVERGENCE " + stage + " extra=" + id + " lastPose=" + Value<float>(state, "lastPacket")
                                + " age=" + (Time.unscaledTime - Value<float>(state, "createdAt")).ToString("0.###"));
                        }
                }
                return false;
            }
            if (matchedSince < 0f) matchedSince = Time.unscaledTime;
            return Time.unscaledTime - matchedSince >= 0.5f;
        }, 12f);
        if (failed) yield break;
        Mark(stage + "-enemies-converged");
        yield return WaitFor(stage + " all enemy mirrors converged",
            delegate { return AllMarked(stage + "-enemies-converged"); }, 20f);
        if (failed) yield break;
        Check(LiveEnemyIds().SetEquals(expected), stage + " authoritative enemy set stays equal through the checkpoint");
    }

    private bool ReadyPlayers(int floor)
    {
        if (role != "A" && Field<byte>("mySlot") == 0) return false;
        IDictionary players = Map("remotePlayers");
        // 期望人数按 activeRoleCount（-etgm-four-rolecount，RoleCount=2 时=2）自适应：
        // 双端只有 1 个 peer，四端 3 个。四端时数值与旧硬编码完全一致，行为不变。
        int expectedPeers = activeRoleCount - 1;
        if (players.Count != expectedPeers || Map("ghosts").Count != expectedPeers) return false;
        HashSet<int> identities = new HashSet<int>();
        identities.Add((int)GameManager.Instance.PrimaryPlayer.characterIdentity);
        foreach (DictionaryEntry entry in players)
        {
            object player = entry.Value;
            if (!Value<bool>(player, "hasPos") || !Value<bool>(player, "hasIdentity")
                || Value<ushort>(player, "floor") != floor
                || Time.unscaledTime - Value<float>(player, "lastPacketTime") > 1.5f) return false;
            identities.Add(Value<byte>(player, "charIdentity"));
        }
        if (identities.Count != activeRoleCount) return false;
        // 只要求前 activeRoleCount 个预期身份都在场（双端=Identities[0..1]，四端=全部四个）。
        for (int i = 0; i < activeRoleCount && i < Identities.Length; i++) if (!identities.Contains(Identities[i])) return false;
        return true;
    }

    private bool GhostsMatch(float after)
    {
        IDictionary ghosts = Map("ghosts");
        foreach (DictionaryEntry entry in Map("remotePlayers"))
        {
            object player = entry.Value;
            if (Value<float>(player, "lastPacketTime") < after) return false;
            GameObject ghost = ghosts[entry.Key] as GameObject;
            if (ghost == null) return false;
            Vector2 expected = Value<Vector3>(player, "netPos");
            if (((Vector2)ghost.transform.position - expected).sqrMagnitude > 0.04f) return false;
        }
        return true;
    }

    private bool GhostVisualsReady()
    {
        foreach (DictionaryEntry entry in Map("ghosts"))
        {
            GameObject ghost = entry.Value as GameObject;
            if (ghost == null) return false;
            bool visible = false;
            foreach (tk2dBaseSprite sprite in ghost.GetComponentsInChildren<tk2dBaseSprite>())
            {
                MeshFilter mesh = sprite.GetComponent<MeshFilter>();
                if (sprite.renderer != null && sprite.renderer.enabled && mesh != null && mesh.sharedMesh != null
                    && mesh.sharedMesh.vertexCount > 0 && sprite.color.a > 0f) visible = true;
            }
            if (!visible) return false;
        }
        return true;
    }

    // 读共享目录里的截图请求序号；比本端已抓过的序号新 ⇒ 需要抓一帧。
    private bool VisualRequestPending(out int index)
    {
        index = visualRequestSeen;
        string path = Path.Combine(root, "visual-request.txt");
        if (!File.Exists(path)) return false;
        try
        {
            string text = File.ReadAllText(path);
            int cut = text.IndexOf('\t');
            int value;
            if (!int.TryParse(cut >= 0 ? text.Substring(0, cut) : text, out value)) return false;
            if (value <= visualRequestSeen) return false;
            visualRequestSeen = value;
            index = value;
            return true;
        }
        catch (Exception) { return false; }
    }

    private int visualRequestSeen;
    private float visualEverySeconds;
    private bool visualIntroOnly;
    private float nextVisualAt;
    private int visualShots;
    // #241: last marked stage, used in the bounded-frame failure label (pump interception).
    private string lastStage;

    // 周期性可视证据：只写图 + 记一行日志，**不做任何产品断言**（加载/过场时的空白帧是合法的，
    // 不能像 `Capture()` 那样把"帧是空白的"记成产品失败）。
    private IEnumerator VisualShot(int index)
    {
        // #241: this coroutine is yielded straight to Unity by the pump (:304), so it bypasses the
        // pump interception and is replaced here. Failure is a harness failure: Check(false) makes
        // the round red without killing the coroutine chain.
        yield return FourPlayerFrameWaitBound.PresentedFrame(this, "visual-shot", 2f, Log,
            delegate(string message) { Check(false, message); });
        string path = Path.Combine(directory, "visual-" + index.ToString("00") + "-f" + Time.frameCount + ".png");
        UnityEngine.ScreenCapture.CaptureScreenshot(path, 1);
        // **不等待文件**：Unity 在帧末异步落盘；等待会阻塞夹具的驱动循环（实测把计时敏感的 announce 轮拖崩，
        // 20260921-210343-136）。文件是否落盘由离线合成脚本 `build/ledger-scan/sheet.py` 校验。
        Log("VISUAL-SHOT requested " + path);
    }

    // P2-4（H3）定向反例：把**客户端收到的那条权威移除**（`MsgPickupRemove` 0x53）扣住，等认领者
    // 真的倒地之后再按网络语义**重放** —— 真实因果就是"认领已在路上、移除还在网上时人倒下了"。
    // 扣住主机侧的认领不行（实测 `20260921-211801-705`）：客户端倒地时会本地销毁自己的共享拾取，
    // 条目没了就不再重发认领，主机也就永远不会再发那条移除。
    private float pickupRemovalHoldUntil;
    private int pickupRemovalHeld;
    private byte[] pickupRemovalHeldPacket;
    public static bool HoldFirstPickupRemoval(byte[] data)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.pickupRemovalHoldUntil <= 0f) return true;
        if (data == null || data.Length < 5 || data[4] != 0x53) return true;
        if (Time.unscaledTime >= test.pickupRemovalHoldUntil) return true;
        if (test.pickupRemovalHeldPacket == null)
        {
            test.pickupRemovalHeldPacket = (byte[])data.Clone();
            test.pickupRemovalHeld++;
            test.Log("P24-HOLD removal held net=" + BitConverter.ToInt32(data, 8));
        }
        return false;
    }

    // 把扣住的那条包**重放**给产品自己的接收入口（与真实网络迟到的包同一条路）。
    private void ReplayHeldPickupRemoval()
    {
        byte[] replay = pickupRemovalHeldPacket;
        pickupRemovalHeldPacket = null;
        pickupRemovalHoldUntil = 0f;
        if (replay == null) return;
        Log("P24-REPLAY removal net=" + BitConverter.ToInt32(replay, 8));
        typeof(EtgMultiplayerPlugin).GetMethod("HandleWorldPacket", Hidden)
            .Invoke(mod, new object[] { replay });
    }

    private bool PickupOutcomeCounterArmed()
    {
        return Argument(Environment.GetCommandLineArgs(), "-etgm-p24") == "1";
    }

    private float PickupClaimSentAt(int netId)
    {
        object entry = Map("netPickupsById")[netId];
        return entry == null ? 0f : Value<float>(entry, "claimSentAt");
    }

    // P3-1 定向反例（开关 `-etgm-p31 1`）：在**客户端**丢掉收到的第一条死亡描述符
    // （`MsgEnemyDeath` 0x1A），看主机的冗余投递是否真的把这次丢失兜住。Revision 65（W-1）起
    // 冗余形态是**水位补发**：客户端没消费 ⇒ ACK 水位停在 0 ⇒ 主机 0.5s 一轮重推环内全部 seq，
    // 被丢的那条由补发送达（不再是 P3-1 时代的固定 6 次盲重发）。
    // 判据不变：客户端 `dedx=…:miss0…:app>=1`（丢掉一条、仍然应用了描述符）。
    private bool deathDropArmed;
    private int deathDropped;

    public static bool DropFirstDeathDescriptor(byte[] data)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || !test.deathDropArmed || test.role == "A") return true;
        if (data == null || data.Length < 5 || data[4] != 0x1A) return true;
        if (test.deathDropped >= 1) return true;
        test.deathDropped++;
        test.Log("P31-DROP enemy death descriptor 1");
        return false;
    }

    private bool DeathDescriptorDropArmed()
    {
        return Argument(Environment.GetCommandLineArgs(), "-etgm-p31") == "1";
    }

    private IEnumerator Capture(string stage)
    {
        yield return new WaitForEndOfFrame();
        Log("CAPTURE-BEGIN " + stage);
        System.Diagnostics.Stopwatch captureClock = System.Diagnostics.Stopwatch.StartNew();
        Texture2D frame = ScreenCapture.CaptureScreenshotAsTexture(1);
        if (frame == null)
        {
            Check(false, "rendered frame is available on " + stage);
            yield break;
        }
        CheckLobbyFrameResolution(frame, stage);
        Color32[] pixels = frame.GetPixels32();
        HashSet<uint> colors = new HashSet<uint>();
        int stride = Math.Max(1, pixels.Length / 4096);
        for (int i = 0; i < pixels.Length; i += stride)
        {
            Color32 pixel = pixels[i];
            colors.Add((uint)(pixel.r << 16 | pixel.g << 8 | pixel.b));
        }
        Check(colors.Count > 32, "rendered frame is nonblank on " + stage + " (colors=" + colors.Count + ")");
        string path = Path.Combine(directory, stage + ".png");
        double readMs = captureClock.Elapsed.TotalMilliseconds;
        try
        {
            // Save the very frame whose pixels were checked, without a second readback.
            byte[] png = frame.EncodeToPNG();
            double encodeMs = captureClock.Elapsed.TotalMilliseconds - readMs;
            File.WriteAllBytes(path, png);
            Log("CAPTURE-END " + stage + " readMs=" + readMs.ToString("F2", CultureInfo.InvariantCulture)
                + " encodeMs=" + encodeMs.ToString("F2", CultureInfo.InvariantCulture)
                + " writeMs=" + (captureClock.Elapsed.TotalMilliseconds - readMs - encodeMs)
                    .ToString("F2", CultureInfo.InvariantCulture));
            Check(File.Exists(path) && new FileInfo(path).Length > 512, "screenshot " + stage);
        }
        finally { UnityEngine.Object.Destroy(frame); }
        yield return null;
    }

    private void WriteState(string stage)
    {
        GameManager gm = GameManager.Instance;
        PlayerController player = gm.PrimaryPlayer;
        List<string> rooms = new List<string>();
        foreach (RoomHandler room in gm.Dungeon.data.rooms)
            rooms.Add(room.area.basePosition.x + "," + room.area.basePosition.y + ","
                + room.area.dimensions.x + "," + room.area.dimensions.y + "," + room.area.PrototypeRoomCategory);
        rooms.Sort(StringComparer.Ordinal);
        uint hash = 2166136261;
        foreach (byte value in Encoding.UTF8.GetBytes(string.Join("|", rooms.ToArray())))
            hash = unchecked((hash ^ value) * 16777619);
        using (StreamWriter file = new StreamWriter(Path.Combine(directory, stage + ".tsv"), false, Encoding.UTF8))
        {
            file.WriteLine("role\tslot\tcharacter\tfloor\tseed\ttileset\tlayout\trooms\tx\ty\tremotes\tghosts\tnativeScene\tnativeNext");
            file.WriteLine(role + "\t" + Field<byte>("mySlot") + "\t" + (int)player.characterIdentity
                + "\t" + Field<int>(role == "A" ? "hostFloorCounter" : "myFloor") + "\t" + gm.CurrentRunSeed
                + "\t" + gm.Dungeon.tileIndices.tilesetId + "\t" + hash + "\t" + rooms.Count
                + "\t" + Number(player.transform.position.x) + "\t" + Number(player.transform.position.y)
                + "\t" + Map("remotePlayers").Count + "\t" + Map("ghosts").Count
                + "\t" + gm.GetLastLoadedLevelDefinition().dungeonSceneName
                + "\t" + typeof(GameManager).GetField("nextLevelIndex", Hidden).GetValue(gm));
        }
        using (StreamWriter file = new StreamWriter(Path.Combine(directory, stage + "-players.tsv"), false, Encoding.UTF8))
        {
            file.WriteLine("slot\tcharacter\tx\ty");
            foreach (DictionaryEntry entry in Map("remotePlayers"))
            {
                Vector3 position = Value<Vector3>(entry.Value, "netPos");
                file.WriteLine(entry.Key + "\t" + Value<byte>(entry.Value, "charIdentity")
                    + "\t" + Number(position.x) + "\t" + Number(position.y));
            }
        }
        List<int> ids = new List<int>();
        foreach (DictionaryEntry entry in Map("enemyStates"))
            if (Value<AIActor>(entry.Value, "actor") != null) ids.Add((int)entry.Key);
        ids.Sort();
        using (StreamWriter file = new StreamWriter(Path.Combine(directory, stage + "-enemies.tsv"), false, Encoding.UTF8))
        {
            file.WriteLine("id");
            foreach (int id in ids) file.WriteLine(id);
        }
        Log("CHECKPOINT " + stage + " slot=" + Field<byte>("mySlot") + " layout=" + hash + " enemies=" + ids.Count
            + " roomcap=" + typeof(EtgMultiplayerPlugin).GetMethod("DescribeRoomCapacity", Hidden)
                .Invoke(mod, new object[] { gm.Dungeon.data }));
        WriteCombatStats(stage);
        WriteVitals(stage);
    }

    private static bool FindFormationSpot(int slot, out Vector2 result)
    {
        DungeonData data = GameManager.Instance.Dungeon.data;
        RoomHandler room = data.Entrance;
        Vector2 center = new Vector2(room.area.basePosition.x + room.area.dimensions.x * 0.5f,
            room.area.basePosition.y + room.area.dimensions.y * 0.5f);
        List<Vector2> candidates = new List<Vector2>();
        for (int x = room.area.basePosition.x; x < room.area.basePosition.x + room.area.dimensions.x - 1; x++)
            for (int y = room.area.basePosition.y; y < room.area.basePosition.y + room.area.dimensions.y - 1; y++)
            {
                bool clear = true;
                for (int dx = 0; dx < 2; dx++)
                    for (int dy = 0; dy < 2; dy++)
                        if (!data.CheckInBoundsAndValid(x + dx, y + dy)
                            || data[x + dx, y + dy].type != CellType.FLOOR) clear = false;
                if (clear) candidates.Add(new Vector2(x + 0.5f, y + 0.5f));
            }
        candidates.Sort(delegate(Vector2 a, Vector2 b)
        {
            int distance = (a - center).sqrMagnitude.CompareTo((b - center).sqrMagnitude);
            if (distance != 0) return distance;
            int x = a.x.CompareTo(b.x);
            return x != 0 ? x : a.y.CompareTo(b.y);
        });
        List<Vector2> selected = new List<Vector2>();
        foreach (Vector2 candidate in candidates)
        {
            bool separated = true;
            foreach (Vector2 other in selected)
                if ((candidate - other).sqrMagnitude < 4f) separated = false;
            if (separated)
            {
                selected.Add(candidate);
                if (selected.Count > slot)
                {
                    result = candidate;
                    return true;
                }
            }
        }
        result = center;
        return false;
    }

    private IEnumerator WaitFor(string label, Func<bool> predicate, float seconds)
    {
        float until = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < until)
        {
            bool ready = false;
            try { ready = predicate(); }
            catch (Exception e) { Check(false, label + " exception: " + e); }
            if (failed) yield break;
            if (ready)
            {
                Check(true, label);
                yield break;
            }
            // R7.1: every scenario's waits feed the same 10s workload windows (the sampler is
            // throttled internally), so a scenario that has no soak loop of its own - the
            // pickup scenario, for example - still produces a load vector with its own
            // pickups/death churn samples instead of none.
            SamplePickupWorkloadTick();
            yield return null;
        }
        Log("WORLD " + DescribeWorld());
        Check(false, "timeout: " + label + " connections=" + Map("peers").Count
            + " remotes=" + Map("remotePlayers").Count + " ghosts=" + Map("ghosts").Count);
    }

    private string DescribeWorld()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null) return "no GameManager";
        PlayerController player = gm.PrimaryPlayer;
        int nativeFloor = -1;
        GameLevelDefinition loadedLevel = null;
        try
        {
            nativeFloor = gm.CurrentFloor;
            loadedLevel = gm.GetLastLoadedLevelDefinition();
        }
        catch (NullReferenceException) { }
        string info = "foyer=" + gm.IsFoyer + " loading=" + gm.IsLoadingLevel + " paused=" + gm.IsPaused
            + " nativeFloor=" + nativeFloor + " networkFloor="
            + Field<int>(role == "A" ? "hostFloorCounter" : "myFloor");
        if (gm.Dungeon != null) info += " tileset=" + gm.Dungeon.tileIndices.tilesetId;
        // 场景名不能当"这一层到了没有"的读数：地下城是**附加加载**的（`LoadingDungeon` 才是活动场景）。
        // 游戏自己记着最后载入的那份层定义（`GetLastLoadedLevelDefinition`），这里就报它。
        info += " level=" + (loadedLevel == null || string.IsNullOrEmpty(loadedLevel.dungeonSceneName)
            ? "-" : loadedLevel.dungeonSceneName)
            + " activeScene=" + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        if (player == null) return info + " no player";
        info += " input=" + player.CurrentInputState + " inputOverride=" + player.IsInputOverridden
            + " falling=" + player.IsFalling + " position=" + player.transform.position
            + " room=" + (player.CurrentRoom != null);
        if (gm.Dungeon != null && gm.Dungeon.data != null)
        {
            int x = Mathf.FloorToInt(player.transform.position.x);
            int y = Mathf.FloorToInt(player.transform.position.y);
            info += " currentRoom=" + gm.Dungeon.data.rooms.Contains(player.CurrentRoom);
            info += " cell=" + (gm.Dungeon.data.CheckInBoundsAndValid(x, y)
                ? gm.Dungeon.data[x, y].type.ToString() : "outside");
        }
        return info;
    }

    private bool AllMarked(string stage)
    {
        foreach (string item in EarlyRoles())
            if (!File.Exists(Path.Combine(Path.Combine(root, item), stage + ".ok"))) return false;
        return true;
    }

    private void Mark(string stage)
    {
        lastStage = stage;
        File.WriteAllText(Path.Combine(directory, stage + ".ok"), DateTime.UtcNow.ToString("O"));
        Log("STAGE " + stage);
    }

    private IDictionary Map(string name) { return Field<IDictionary>(name); }
    private T Field<T>(string name)
    {
        Type type = typeof(EtgMultiplayerPlugin);
        FieldInfo field = type.GetField(name, Hidden | BindingFlags.Public);
        if (field != null) return (T)field.GetValue(mod);
        PropertyInfo property = type.GetProperty(name, Hidden | BindingFlags.Public);
        if (property == null || !property.CanRead) throw new MissingMemberException(type.FullName, name);
        return (T)property.GetValue(mod, null);
    }

    private static bool IsSessionMember(string name)
    {
        return name == "sessionStarted" || name == "hosting" || name == "hostFloorCounter"
            || name == "mySlot" || name == "myFloor" || name == "sessionEpoch";
    }

    // Negative runs pin an older product, so a member that only exists from the
    // current revision on must be optional.  Absence is reported and never
    // silently read as a passing value: the caller decides what it means.
    private T FieldOr<T>(string name, T fallback)
    {
        if (IsSessionMember(name)) return Field<T>(name);
        FieldInfo field = typeof(EtgMultiplayerPlugin).GetField(name, Hidden);
        if (field == null)
        {
            Log("FIXTURE-MEMBER absent: " + name);
            return fallback;
        }
        object value = field.GetValue(mod);
        return value == null ? fallback : (T)value;
    }

    private object InvokeOptional(string name)
    {
        MethodInfo method = typeof(EtgMultiplayerPlugin).GetMethod(name, Hidden);
        if (method == null)
        {
            Log("FIXTURE-MEMBER absent: " + name + "()");
            return null;
        }
        return method.Invoke(mod, null);
    }

    // 带参调用产品内部方法（同样"缺失即记账"，不静默当成功）。
    private object InvokeWith(string name, params object[] args)
    {
        MethodInfo method = typeof(EtgMultiplayerPlugin).GetMethod(name, Hidden);
        if (method == null)
        {
            Log("FIXTURE-MEMBER absent: " + name + "(...)");
            return null;
        }
        return method.Invoke(mod, args);
    }

    private static MethodInfo HandlePacketMethod()
    {
        return typeof(EtgMultiplayerPlugin).GetMethod("HandlePacket", Hidden, null,
            new[] { typeof(byte[]), typeof(int), typeof(int), typeof(PeerHandle) }, null);
    }

    private void InvokeHandlePacket(byte[] data, PeerHandle from)
    {
        HandlePacketMethod().Invoke(mod, new object[] { data, 0, data.Length, from });
    }

    private static bool HasPacketBytes(byte[] data, int offset, int count, int minimum)
    {
        return data != null && count >= minimum && offset >= 0 && offset <= data.Length - count;
    }

    // Nested read for a product object's *property* (NestedField only sees public
    // fields, and a missing member would silently read as default - a check that
    // always passes).  Used for the retiring-visual ledger, whose counters are
    // properties so they cannot be written from outside.
    private T NestedProperty<T>(string field, string property)
    {
        FieldInfo ownerField = typeof(EtgMultiplayerPlugin).GetField(field, Hidden);
        object owner = ownerField == null ? null : ownerField.GetValue(mod);
        if (owner == null) return default(T);
        PropertyInfo member = owner.GetType().GetProperty(property);
        return member == null ? default(T) : (T)member.GetValue(owner, null);
    }

    // R3 income state lives inside the ledger/wallet objects the plugin owns, so
    // the fixture reads the real object graph (and the real native wallet)
    // instead of asking the product for test-only mirrors.
    private T NestedField<T>(string field, string nested)
    {
        object owner = typeof(EtgMultiplayerPlugin).GetField(field, Hidden).GetValue(mod);
        if (owner == null) return default(T);
        FieldInfo member = owner.GetType().GetField(nested);
        return member == null ? default(T) : (T)member.GetValue(owner);
    }

    private WalletApplication LocalWalletForFixture()
    {
        IDictionary wallets = Field<IDictionary>("incomeWallets");
        foreach (DictionaryEntry entry in wallets) return (WalletApplication)entry.Value;
        return null;
    }

    // Shared stage files live in the game root and survive previous runs; a
    // stale file would answer a WaitFor(File.Exists) with the *previous*
    // run's coordinates.  The host deletes the set once and writes a barrier
    // carrying this run's session epoch, so no role can proceed on stale
    // content (an old barrier file carries an old epoch and is ignored).
    private IEnumerator CleanSharedStageFiles(params string[] names)
    {
        string barrier = Path.Combine(root, "stage-files-clean.ok");
        string epoch = Field<uint>("sessionEpoch").ToString(CultureInfo.InvariantCulture);
        if (role == "A")
        {
            foreach (string name in names)
            {
                string path = Path.Combine(root, name);
                if (File.Exists(path)) File.Delete(path);
            }
            if (File.Exists(barrier)) File.Delete(barrier);
            File.WriteAllText(barrier, epoch);
        }
        else
        {
            yield return WaitFor("the host cleared the shared stage files", delegate
            {
                return File.Exists(barrier) && File.ReadAllText(barrier).Trim() == epoch;
            }, 25f);
        }
    }

    private static T Value<T>(object instance, string name)
    { return (T)instance.GetType().GetField(name).GetValue(instance); }
    // 视图枚举是产品私有嵌套类型：夹具以前按"数字 2/4"调 SetNetworkMenuView，枚举一增项就悄悄
    // 指到别的页（4 从 Connecting 变成 SteamBrowser，导致三条断言连挂）。按名字取，杜绝漂移。
    private void SetMenuView(string name)
    {
        Type viewType = typeof(EtgMultiplayerPlugin).GetNestedType("NetworkMenuView", Hidden);
        if (viewType == null) { Check(false, "the native menu view enum exists, wanted " + name); return; }
        typeof(EtgMultiplayerPlugin).GetMethod("SetNetworkMenuView", Hidden)
            .Invoke(mod, new object[] { Enum.Parse(viewType, name) });
    }
    private void Invoke(string name) { typeof(EtgMultiplayerPlugin).GetMethod(name, Hidden).Invoke(mod, null); }
    private static string Number(float value) { return value.ToString("R", CultureInfo.InvariantCulture); }
    private static string Argument(string[] args, string name)
    {
        int index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
    private void Check(bool passed, string message)
    {
        checks++;
        if (!passed) { failures++; failed = true; }
        Log((passed ? "PASS " : "FAIL ") + message);
    }
    private void Log(string message)
    {
        if (report == null) return;
        report.WriteLine(message);
        Logger.LogInfo(role + " " + message);
    }
}
