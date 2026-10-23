// #298 Boss 房回卷/Intro/装饰恢复 实机夹具（tests-only，独立 BepInEx 插件）。
// Owner: lane 298-a1 (hephaestus-298-a1). 运行器：tests/run_boss_restore_fixture.ps1；分析器：tests/analyze_boss_restore.py。
// 共享收据 DTO 归 #297（tests/RoomSnapshotReceipt.cs，namespace EtgMultiplayer.Tests）；本文件只 using 其类型，
// 不复制、不改写 DTO。夹具自写，仅使用 vanilla API 与本仓库既有夹具形状；不复制 ETG-Gameplay-Dashboard
// （GPL-3.0-only）的代码/二进制/资源，也不加载其运行时。
//
// 边界：
//   * 不修改产品状态机：不抬血、不改伤害/碰撞/权限、不改 m_hasGivenReward、不写产品配置。
//   * Intro 的 on/mid 跳过是夹具注入 vanilla 私有字段（instrumented），不是产品开关。
//   * 所有观测落在 v1 收据（SnapshotReceiptV1/SuiteReceiptV1），productAcceptance 恒 false。
//   * 夹具自身失败记 INVALID(分类) 一次落盘，不静默重跑。
//
// 一窗多 case：catalog 里 intro-off/intro-on/intro-mid 各自 repeat>=3；每 cycle 同时产出
// baseline/after-rewind/intro 三份快照 + 装饰逐项 diff + Path V 前置仪器行。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using BepInEx;
using Dungeonator;
using EtgMultiplayer.Tests;
using HarmonyLib;
using UnityEngine;

[Serializable]
public sealed class BossRestoreBossV1
{
    public string subcategory;
    public string expectedName;
    public string expectedGuid;
}

[Serializable]
public sealed class BossRestoreDecorV1
{
    public bool damageDecorations = true;
    public float positionToleranceWorld = 1f;
    public int minRows = 3;
}

[Serializable]
public sealed class BossRestoreResetV1
{
    public string path = "V";
    public bool requireRewardNotGiven = true;
}

[Serializable]
public sealed class BossRestoreCaseV1
{
    public string id;
    public string skipPath;
    public int midPhase = 2;
    public int repeats = 3;
}

[Serializable]
public sealed class BossRestoreCaseCatalogV1
{
    public int schema = 1;
    public int issue = 298;
    public string lane = "298-a1";
    public string floorScene = "tt_castle";
    public int seed = 17317;
    public string cameraView = "room";
    public int minRepeats = 3;
    public string action = "rewind";
    public BossRestoreBossV1 boss = new BossRestoreBossV1();
    public BossRestoreDecorV1 decorations = new BossRestoreDecorV1();
    public BossRestoreResetV1 reset = new BossRestoreResetV1();
    public List<BossRestoreCaseV1> cases = new List<BossRestoreCaseV1>();
}

[Serializable]
internal sealed class BossRestoreRequestV1
{
    public int schema = 1;
    public string suiteRunId;
    public string caseFilter = "all";
    public int repeats = 3;
    public string cameraView = "room";
    public int seed = 17317;
    public string floorScene = "tt_castle";
    public float timeoutSeconds = 900f;
    public string candidateSha256;
    public string deployedSha256;
    public string candidatePath;
    public string deployedPath;
    public string mode = "single";
}

// This plugin is loaded only from a runner-owned BepInEx tree. It never deploys itself.
[BepInPlugin("com.local.etg.bossroomrestorefixture", "Boss Room Restore Fixture", "1.0.0")]
public sealed partial class BossRoomRestoreFixture : BaseUnityPlugin
{
    private const string OwnedMarker = "generation-probe-owned.txt";
    private const string IssuedLane = "298-a1";
    private const string InputRestoredNote = "fixture-injects-no-input";

    private BossRestoreCaseCatalogV1 catalog;
    private BossRestoreRequestV1 request;
    private string rootPath;
    private string outputPath;
    private string role;
    private string status = "STARTING";
    private string errorText = "";
    private bool finished;
    private bool exiting;
    private string[] launchArgv;
    private string fixtureSha256;
    private string candidateSha256;
    private string deployedSha256;
    private string suiteRunId;
    private string caseFilter = "all";
    private string cameraView = "room";
    private int repeatsRequested = 3;
    private int seed = 17317;
    private float timeoutSeconds = 900f;
    private DateTime suiteStartedUtc;
    private DateTime launchStartUtc;
    private int windowStartFrame;
    private int windowEndFrame;
    private int observeFramesTotal;
    private int suitesObserved;
    private float nextHeartbeat;
    private PlayerController player;
    private RoomHandler bossRoom;
    private string bossRoomName = "unknown";
    private string bossRoomGuid = "unknown";
    private string bossIntroDoerName = "none";
    private Harmony harmony;
    private readonly List<SuiteCaseV1> suiteCases = new List<SuiteCaseV1>();
    private readonly List<string> globalUncovered = new List<string>();
    private readonly List<NegativeControlV1> suiteNegativeControls = new List<NegativeControlV1>();
    private bool suiteFloorFallbackUsed;
    private string suiteEntryPath = "foyer-door";

    private void Awake()
    {
        try
        {
            Initialize();
        }
        catch (Exception error)
        {
            Logger.LogError("boss-room-restore init failed: " + error);
            try
            {
                WriteDone("INVALID(schema)");
                WriteError(error.ToString());
            }
            catch (Exception)
            {
            }
            enabled = false;
        }
    }

    private void Initialize()
    {
        rootPath = Arg("-etgm-boss-root");
        role = Arg("-etgm-tag");
        if (String.IsNullOrEmpty(rootPath) || role != "A")
        {
            enabled = false;
            return;
        }
        rootPath = Path.GetFullPath(rootPath);
        outputPath = Path.GetFullPath(Path.Combine(Paths.BepInExRootPath, ".."));
        if (!String.Equals(outputPath, Path.Combine(rootPath, role), StringComparison.OrdinalIgnoreCase)
            || !File.Exists(Path.Combine(outputPath, OwnedMarker)))
        {
            throw new InvalidOperationException("Boss restore fixture requires its own runtime tree.");
        }
        string catalogPath = Arg("-etgm-boss-cases");
        if (String.IsNullOrEmpty(catalogPath) || !File.Exists(catalogPath))
        {
            throw new InvalidOperationException("Boss restore catalog missing.");
        }
        catalog = JsonUtility.FromJson<BossRestoreCaseCatalogV1>(File.ReadAllText(catalogPath));
        if (catalog == null || catalog.schema != 1 || catalog.issue != 298 || catalog.cases == null
            || catalog.cases.Count == 0)
        {
            throw new InvalidOperationException("Boss restore catalog invalid.");
        }
        string requestPath = Path.Combine(outputPath, "request.json");
        if (File.Exists(requestPath))
        {
            request = JsonUtility.FromJson<BossRestoreRequestV1>(File.ReadAllText(requestPath));
        }
        string filter = Arg("-etgm-boss-case");
        caseFilter = String.IsNullOrEmpty(filter) ? "all" : filter;
        string repeatArg = Arg("-etgm-boss-repeats");
        if (!String.IsNullOrEmpty(repeatArg))
        {
            int parsed;
            if (Int32.TryParse(repeatArg, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed) && parsed >= 1)
            {
                repeatsRequested = parsed;
            }
        }
        else if (request != null && request.repeats >= 1)
        {
            repeatsRequested = request.repeats;
        }
        if (repeatsRequested < catalog.minRepeats)
        {
            repeatsRequested = catalog.minRepeats;
        }
        cameraView = Arg("-etgm-boss-camera");
        if (String.IsNullOrEmpty(cameraView) && request != null)
        {
            cameraView = request.cameraView;
        }
        if (cameraView != "room")
        {
            throw new InvalidOperationException("Only cameraView=room is admitted by the v1 contract.");
        }
        string seedArg = Arg("-etgm-boss-seed");
        if (!String.IsNullOrEmpty(seedArg))
        {
            int parsedSeed;
            if (Int32.TryParse(seedArg, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedSeed))
            {
                seed = parsedSeed;
            }
        }
        else if (request != null && request.seed != 0)
        {
            seed = request.seed;
        }
        string timeoutArg = Arg("-etgm-boss-timeout");
        float parsedTimeout;
        if (!String.IsNullOrEmpty(timeoutArg)
            && Single.TryParse(timeoutArg, NumberStyles.Float, CultureInfo.InvariantCulture, out parsedTimeout)
            && parsedTimeout >= 60f)
        {
            timeoutSeconds = parsedTimeout;
        }
        suiteRunId = Arg("-etgm-boss-suite");
        if (String.IsNullOrEmpty(suiteRunId))
        {
            suiteRunId = request != null && !String.IsNullOrEmpty(request.suiteRunId)
                ? request.suiteRunId : Guid.NewGuid().ToString("N");
        }
        launchArgv = Environment.GetCommandLineArgs();
        fixtureSha256 = Sha256File(typeof(BossRoomRestoreFixture).Assembly.Location);
        candidateSha256 = ReadIdentity(request != null && !String.IsNullOrEmpty(request.candidateSha256)
            ? request.candidateSha256 : ReadIdentityFile("candidate.sha256"));
        deployedSha256 = ReadIdentity(request != null && !String.IsNullOrEmpty(request.deployedSha256)
            ? request.deployedSha256 : ReadIdentityFile("deployed.sha256"));
        if (String.IsNullOrEmpty(candidateSha256) || String.IsNullOrEmpty(deployedSha256))
        {
            throw new InvalidOperationException("INVALID(identity)");
        }
        globalUncovered.Add("B_SIDE_NOT_OBSERVED");
        globalUncovered.Add("DECORATION_RESTORE_FIDELITY_UNPROVEN");
        globalUncovered.Add("no-coverage");
        if (File.Exists(Path.Combine(outputPath, "external-monitoring.json")))
        {
            globalUncovered.Remove("no-coverage");
        }
        suiteStartedUtc = DateTime.UtcNow;
        launchStartUtc = suiteStartedUtc;
        windowStartFrame = Time.frameCount;
        Application.runInBackground = true;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = 60;
        Logger.LogInfo("boss-room-restore start suite=" + suiteRunId + " cases=" + catalog.cases.Count
            + " repeats=" + repeatsRequested + " seed=" + seed + " floor=" + catalog.floorScene);
        StartCoroutine(Drive());
    }

    private IEnumerator Drive()
    {
        Stack<IEnumerator> stack = new Stack<IEnumerator>();
        stack.Push(Run());
        while (stack.Count > 0)
        {
            object current = null;
            Exception failure = null;
            try
            {
                IEnumerator top = stack.Peek();
                if (!top.MoveNext())
                {
                    stack.Pop();
                    continue;
                }
                current = top.Current;
                IEnumerator child = current as IEnumerator;
                if (child != null)
                {
                    stack.Push(child);
                    continue;
                }
            }
            catch (Exception error)
            {
                failure = error;
            }
            if (failure != null)
            {
                string message = failure.Message ?? failure.GetType().Name;
                if (message.StartsWith("INVALID(", StringComparison.Ordinal))
                {
                    Fail(message);
                }
                else
                {
                    Fail("INVALID(exception): " + message);
                    WriteError(failure.ToString());
                }
                yield break;
            }
            yield return current;
        }
    }

    private IEnumerator Run()
    {
        yield return Wait("native main menu", delegate
        {
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            return menu != null && GameManager.HasInstance && !GameManager.Instance.IsLoadingLevel
                && Convert.ToBoolean(Read(menu, "Initialized"));
        }, 90f);
        yield return StartNewRun();
        yield return WaitFloor();
        bossRoom = FindBossRoom();
        if (bossRoom == null)
        {
            throw new InvalidOperationException("INVALID(no-boss-room)");
        }
        bossRoomName = bossRoom.GetRoomName();
        bossRoomGuid = bossRoomName + "@" + bossRoom.area.basePosition.x.ToString(CultureInfo.InvariantCulture)
            + "," + bossRoom.area.basePosition.y.ToString(CultureInfo.InvariantCulture);
        bossIntroDoerName = FindIntroDoerName();
        int executed = 0;
        for (int caseIndex = 0; caseIndex < catalog.cases.Count; caseIndex++)
        {
            BossRestoreCaseV1 activeCase = catalog.cases[caseIndex];
            if (!CaseSelected(activeCase.id))
            {
                continue;
            }
            for (int repeat = 0; repeat < repeatsRequested; repeat++)
            {
                yield return RunCycle(activeCase, repeat);
                executed++;
                yield return null;
            }
        }
        if (executed == 0)
        {
            throw new InvalidOperationException("INVALID(schema): no case selected");
        }
        WriteSuite("SNAPSHOT_OBSERVED");
        Finish("SNAPSHOT_OBSERVED");
    }

    private IEnumerator StartNewRun()
    {
        MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
        Require(menu != null, "INVALID(no-floor): main menu missing");
        Invoke(menu, "NewGameInternal", new object[0]);
        yield return Wait("native character selector", delegate
        {
            return Foyer.Instance != null && Foyer.Instance.CurrentSelectedCharacterFlag != null;
        }, 40f);
        FoyerCharacterSelectFlag selected = null;
        FoyerCharacterSelectFlag[] flags = UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>();
        for (int index = 0; index < flags.Length; index++)
        {
            FoyerCharacterSelectFlag flag = flags[index];
            if (flag != null && flag.CharacterPrefabPath == "PlayerRogue" && !flag.IsAlternateCostume
                && flag.CanBeSelected())
            {
                selected = flag;
                break;
            }
        }
        Require(selected != null, "INVALID(schema): native character is not selectable");
        Foyer.Instance.StartCoroutine(Foyer.Instance.OnSelectedCharacter(0f, selected));
        yield return Wait("native player", delegate
        {
            return GameManager.Instance.PrimaryPlayer != null;
        }, 40f);
        player = GameManager.Instance.PrimaryPlayer;
        GameManager.Instance.InitializeForRunWithSeed(seed);
        FoyerGungeonDoor door = UnityEngine.Object.FindObjectOfType<FoyerGungeonDoor>();
        Require(door != null && door.specRigidbody != null, "INVALID(no-floor): foyer party entrance missing");
        player.WarpToPoint(door.specRigidbody.UnitCenter + Vector2.down * 1.5f, false, true);
        yield return Wait("native floor", delegate
        {
            GameManager manager = GameManager.Instance;
            return manager != null && !manager.IsFoyer && !manager.IsLoadingLevel
                && manager.PrimaryPlayer != null && manager.PrimaryPlayer.CurrentRoom != null
                && manager.Dungeon != null && manager.Dungeon.data != null
                && manager.Dungeon.data.rooms != null && manager.Dungeon.data.rooms.Count > 0;
        }, 60f, true);
        if (!FloorReady())
        {
            suiteFloorFallbackUsed = true;
            suiteEntryPath = "load-custom-level";
            GameManager.Instance.LoadCustomLevel(catalog.floorScene);
            yield return WaitFloor();
        }
    }

    private IEnumerator WaitFloor()
    {
        yield return Wait("floor ready", delegate
        {
            return FloorReady();
        }, 180f);
        player = GameManager.Instance.PrimaryPlayer;
        Require(player != null, "INVALID(no-floor): primary player missing");
    }

    private bool FloorReady()
    {
        GameManager manager = GameManager.Instance;
        return manager != null && !manager.IsFoyer && !manager.IsLoadingLevel
            && manager.PrimaryPlayer != null && manager.PrimaryPlayer.CurrentRoom != null
            && manager.Dungeon != null && manager.Dungeon.data != null
            && manager.Dungeon.data.rooms != null && manager.Dungeon.data.rooms.Count > 0;
    }

    private RoomHandler FindBossRoom()
    {
        DungeonData data = GameManager.Instance.Dungeon.data;
        for (int index = 0; index < data.rooms.Count; index++)
        {
            RoomHandler room = data.rooms[index];
            if (room == null || room.area == null)
            {
                continue;
            }
            if (room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS
                && room.area.PrototypeRoomBossSubcategory == PrototypeDungeonRoom.RoomBossSubCategory.FLOOR_BOSS)
            {
                return room;
            }
        }
        return null;
    }

    private IEnumerator RunCycle(BossRestoreCaseV1 activeCase, int repeatIndex)
    {
        string runId = suiteRunId + "-" + activeCase.id + "-" + repeatIndex.ToString(CultureInfo.InvariantCulture);
        SnapshotReceiptV1 receipt = NewReceipt(activeCase, repeatIndex, runId);
        List<string> cycleUncovered = new List<string>();
        receipt.uncovered.AddRange(globalUncovered);
        // 1) entry：repeat 0 必须是新 run 的首次进场（自然 Intro）；repeat>0 用 reset 后新实例重放。
        bool pristine = repeatIndex == 0;
        if (pristine && bossRoomEnteredOnce)
        {
            throw new InvalidOperationException("INVALID(pristine-requires-new-run)");
        }
        yield return EnterBossRoom();
        bossRoomEnteredOnce = true;
        if (bossIntroDoerName == "none")
        {
            bossIntroDoerName = FindIntroDoerName();
        }
        int entryFrame = Time.frameCount;
        receipt.windowStartFrame = entryFrame;
        RoomSnapshotV1 baseline = CaptureSnapshot(runId, activeCase.id, repeatIndex, "baseline", cycleUncovered);
        receipt.snapshots.Add(WriteSnapshot(baseline, activeCase.id, repeatIndex, "baseline", cycleUncovered));
        // 2) intro 观测（repeat 0 自然进场；repeat>0 为 fixture-replay，逐份收据记 intro-trigger）
        yield return ObserveIntro(activeCase, runId, repeatIndex, cycleUncovered, !pristine);
        RoomSnapshotV1 introSnapshot = CaptureSnapshot(runId, activeCase.id, repeatIndex, "intro", cycleUncovered);
        introSnapshot.boss = introBossScratch;
        receipt.snapshots.Add(WriteSnapshot(introSnapshot, activeCase.id, repeatIndex, "intro", cycleUncovered));
        receipt.observeFrames = Mathf.Max(1, Time.frameCount - entryFrame);
        observeFramesTotal += receipt.observeFrames;
        // 3) 制造“已破坏装饰”前置（默认开；只为检验恢复保真度，不改产品）
        int damagedCount = 0;
        if (pristine && catalog.decorations.damageDecorations)
        {
            damagedCount = DamageDecorations();
        }
        else if (!pristine)
        {
            cycleUncovered.Add("decoration-baseline-not-pristine");
        }
        // 4) 离房 → 核 Path V 前置 → 反射调用 vanilla reset → 重入
        yield return LeaveBossRoom();
        yield return InvokeVanillaReset(activeCase, cycleUncovered);
        yield return EnterBossRoom();
        RoomSnapshotV1 after = CaptureSnapshot(runId, activeCase.id, repeatIndex, "after-rewind", cycleUncovered);
        receipt.snapshots.Add(WriteSnapshot(after, activeCase.id, repeatIndex, "after-rewind", cycleUncovered));
        // 5) 逐项 diff + 仪器行
        receipt.diffs.AddRange(RecomputeDecorationDiffs(baseline, after, catalog.decorations.positionToleranceWorld));
        receipt.diffs.Add(ResetPreconditionRow());
        receipt.diffs.Add(InjectionRow(activeCase.skipPath));
        receipt.diffs.Add(DecorationDamageRow(damagedCount, pristine));
        receipt.diffs.Add(IntroTriggerRow(repeatIndex));
        receipt.diffs.Add(BossSelectionRow());
        // 6) 负控（schema 两例 + diff 扰动一例）
        receipt.negativeControls.AddRange(RunNegativeControls(baseline, after));
        // 7) 收据落盘
        receipt.windowEndFrame = Time.frameCount;
        receipt.windowFrames = Mathf.Max(1, receipt.windowEndFrame - receipt.windowStartFrame);
        receipt.status = "SNAPSHOT_OBSERVED";
        receipt.uncovered.AddRange(cycleUncovered);
        string receiptPath = WriteReceipt(receipt, activeCase.id, repeatIndex);
        suiteCases.Add(SuiteEntry(receipt, activeCase.id, repeatIndex, receiptPath));
        Logger.LogInfo("cycle done case=" + activeCase.id + " repeat=" + repeatIndex + " phases=" + introBossScratch.phases.Count
            + " diffs=" + receipt.diffs.Count + " damaged=" + damagedCount + " status=" + receipt.status);
        yield return null;
    }

    private SnapshotReceiptV1 NewReceipt(BossRestoreCaseV1 activeCase, int repeatIndex, string runId)
    {
        SnapshotReceiptV1 receipt = new SnapshotReceiptV1();
        receipt.schema = 1;
        receipt.issue = 298;
        receipt.runId = runId;
        receipt.suiteRunId = suiteRunId;
        receipt.caseId = activeCase.id;
        receipt.action = catalog.action;
        receipt.repeatIndex = repeatIndex;
        receipt.repeatsRequested = repeatsRequested;
        receipt.status = "STARTING";
        receipt.error = "";
        receipt.argv = launchArgv;
        receipt.candidateSha256 = candidateSha256;
        receipt.fixtureSha256 = fixtureSha256;
        receipt.deployedSha256 = deployedSha256;
        receipt.cameraView = "room";
        receipt.cameraZoom = ReadCameraZoom();
        receipt.roleMode = "actor";
        receipt.roleA = "A";
        receipt.roleB = null;
        receipt.launchStartUtc = launchStartUtc.ToString("o", CultureInfo.InvariantCulture);
        receipt.launchEndUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        receipt.launchSeconds = (float)(DateTime.UtcNow - launchStartUtc).TotalSeconds;
        receipt.windowStartFrame = Time.frameCount;
        receipt.windowEndFrame = Time.frameCount;
        receipt.windowFrames = 1;
        receipt.observationDrops = 0;
        receipt.inputRestored = "NA";
        receipt.inputRestoredNote = InputRestoredNote;
        receipt.nativeUnityExecution = true;
        receipt.productAcceptance = false;
        receipt.externalMonitoring = BuildExternalMonitoring();
        return receipt;
    }

    private ExternalMonitoringV1 BuildExternalMonitoring()
    {
        ExternalMonitoringV1 monitoring = new ExternalMonitoringV1();
        monitoring.tool = "none";
        monitoring.attached = false;
        monitoring.startedBeforeTargetFrame = false;
        monitoring.durationSeconds = 0f;
        monitoring.samples = 0;
        monitoring.coverageFrames = 0;
        monitoring.covered = false;
        monitoring.note = "extmon off (v1 no sampler); native window records UNCOVERED(no-coverage)";
        return monitoring;
    }

    private IEnumerator EnterBossRoom()
    {
        if (player == null)
        {
            player = GameManager.Instance.PrimaryPlayer;
        }
        if (player == null)
        {
            throw new InvalidOperationException("INVALID(no-floor): player missing");
        }
        if (IsPlayerInBossRoom())
        {
            yield break;
        }
        player.WarpToPoint(bossRoom.area.UnitCenter, false, true);
        yield return Wait("boss room entry", delegate
        {
            return IsPlayerInBossRoom();
        }, 15f);
        yield return null;
    }

    private IEnumerator LeaveBossRoom()
    {
        RoomHandler target = null;
        if (bossRoom.connectedRooms != null)
        {
            for (int index = 0; index < bossRoom.connectedRooms.Count; index++)
            {
                RoomHandler candidate = bossRoom.connectedRooms[index];
                if (candidate != null && candidate != bossRoom)
                {
                    target = candidate;
                    break;
                }
            }
        }
        if (target == null)
        {
            throw new InvalidOperationException("INVALID(no-exit): boss room has no connected room");
        }
        player.WarpToPoint(target.area.UnitCenter, false, true);
        yield return Wait("boss room exit", delegate
        {
            return player.CurrentRoom != null && player.CurrentRoom != bossRoom;
        }, 15f);
        yield return null;
        yield return null;
    }

    private IEnumerator InvokeVanillaReset(BossRestoreCaseV1 activeCase, List<string> cycleUncovered)
    {
        resetPlayerInRoom = IsPlayerInBossRoom();
        resetVisibility = bossRoom.visibility.ToString();
        resetHasGivenReward = Convert.ToBoolean(Read(bossRoom, "m_hasGivenReward"));
        ResetWaitResult wait = new ResetWaitResult();
        yield return WaitVisibilityAdmitsReset(wait);
        resetVisibility = bossRoom.visibility.ToString();
        Require(!resetPlayerInRoom, "INVALID(no-exit): player still inside boss room");
        if (resetVisibility == "OBSCURED" || wait.TimedOut)
        {
            cycleUncovered.Add("reset-gated:visibility-obscured");
            throw new InvalidOperationException("INVALID(visibility): boss room obscured");
        }
        if (resetHasGivenReward && catalog.reset.requireRewardNotGiven)
        {
            cycleUncovered.Add("reset-gated:boss-reward-given");
            throw new InvalidOperationException("INVALID(reset-gated): boss reward already given");
        }
        MethodInfo method = typeof(RoomHandler).GetMethod(
            "ResetPredefinedRoomLikeDarkSouls", BindingFlags.Instance | BindingFlags.Public);
        Require(method != null, "INVALID(schema): ResetPredefinedRoomLikeDarkSouls missing");
        try
        {
            method.Invoke(bossRoom, null);
        }
        catch (TargetInvocationException error)
        {
            string inner = error.InnerException != null ? error.InnerException.Message : error.Message;
            throw new InvalidOperationException("INVALID(exception): reset threw " + inner);
        }
        resetVisibilityAfter = bossRoom.visibility.ToString();
        resetInvoked = true;
        yield return null;
        yield return null;
    }

    private IEnumerator WaitVisibilityAdmitsReset(ResetWaitResult result)
    {
        float deadline = Time.realtimeSinceStartup + 5f;
        while (Time.realtimeSinceStartup < deadline)
        {
            string current = bossRoom.visibility.ToString();
            if (current != "OBSCURED")
            {
                result.TimedOut = false;
                yield break;
            }
            yield return null;
        }
        result.TimedOut = true;
    }

    private IEnumerator Wait(string label, Func<bool> predicate, float seconds)
    {
        yield return Wait(label, predicate, seconds, false);
    }

    private IEnumerator Wait(string label, Func<bool> predicate, float seconds, bool quietTimeout)
    {
        float deadline = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < deadline)
        {
            bool ready = false;
            try
            {
                ready = predicate();
            }
            catch (Exception)
            {
                ready = false;
            }
            if (ready)
            {
                yield break;
            }
            yield return null;
        }
        if (!quietTimeout)
        {
            throw new InvalidOperationException("INVALID(timeout): " + label);
        }
    }

    private void Update()
    {
        if (finished || exiting)
        {
            return;
        }
        if (Time.realtimeSinceStartup >= nextHeartbeat)
        {
            nextHeartbeat = Time.realtimeSinceStartup + 10f;
            Logger.LogInfo("heartbeat suite=" + suiteRunId + " status=" + status + " cases=" + suiteCases.Count
                + " frame=" + Time.frameCount);
        }
        float elapsed = (float)(DateTime.UtcNow - suiteStartedUtc).TotalSeconds;
        if (elapsed > timeoutSeconds)
        {
            Fail("INVALID(timeout): suite wall clock exceeded " + timeoutSeconds.ToString("0", CultureInfo.InvariantCulture) + "s");
        }
    }

    private void WriteSuite(string suiteStatus)
    {
        SuiteReceiptV1 suite = new SuiteReceiptV1();
        suite.schema = 1;
        suite.lane = IssuedLane;
        suite.issue = 298;
        suite.suiteRunId = suiteRunId;
        suite.status = suiteStatus;
        suite.error = errorText;
        suite.argv = launchArgv;
        suite.mode = "native";
        suite.roleMode = "actor";
        suite.roleA = "A";
        suite.roleB = null;
        suite.cameraView = "room";
        suite.candidateSha256 = candidateSha256;
        suite.fixtureSha256 = fixtureSha256;
        suite.deployedSha256 = deployedSha256;
        suite.launchStartUtc = launchStartUtc.ToString("o", CultureInfo.InvariantCulture);
        suite.launchEndUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        suite.launchSeconds = (float)(DateTime.UtcNow - launchStartUtc).TotalSeconds;
        suite.wallClockSeconds = (float)(DateTime.UtcNow - suiteStartedUtc).TotalSeconds;
        suite.windowStartFrame = windowStartFrame;
        suite.windowEndFrame = Time.frameCount;
        suite.windowFrames = Mathf.Max(1, suite.windowEndFrame - suite.windowStartFrame);
        suite.repeatsRequested = repeatsRequested;
        suite.observeFrames = observeFramesTotal;
        suite.inputRestored = "NA";
        suite.inputRestoredNote = InputRestoredNote;
        suite.nativeUnityExecution = true;
        suite.productAcceptance = false;
        suite.externalMonitoring = BuildExternalMonitoring();
        for (int index = 0; index < suiteCases.Count; index++)
        {
            suite.cases.Add(suiteCases[index]);
        }
        for (int index = 0; index < globalUncovered.Count; index++)
        {
            suite.uncovered.Add(globalUncovered[index]);
        }
        WriteJsonAtomic(Path.Combine(outputPath, "suite-result.json"), JsonUtility.ToJson(suite, true));
    }

    private SuiteCaseV1 SuiteEntry(SnapshotReceiptV1 receipt, string caseId, int repeatIndex, string receiptPath)
    {
        SuiteCaseV1 entry = new SuiteCaseV1();
        entry.caseId = caseId;
        entry.action = receipt.action;
        entry.repeatIndex = repeatIndex;
        entry.status = receipt.status;
        entry.receiptPath = RelativeToOutput(receiptPath);
        entry.receiptSha256 = Sha256File(receiptPath);
        entry.snapshotCount = receipt.snapshots.Count;
        entry.diffCount = receipt.diffs.Count;
        int unequal = 0;
        for (int index = 0; index < receipt.diffs.Count; index++)
        {
            if (!receipt.diffs[index].equal)
            {
                unequal++;
            }
        }
        entry.unequalDiffs = unequal;
        entry.uncoveredCount = receipt.uncovered.Count;
        return entry;
    }

    private string WriteReceipt(SnapshotReceiptV1 receipt, string caseId, int repeatIndex)
    {
        string directory = Path.Combine(outputPath, "cycles");
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "cycle-" + caseId + "-"
            + repeatIndex.ToString(CultureInfo.InvariantCulture) + ".json");
        WriteJsonAtomic(path, JsonUtility.ToJson(receipt, true));
        return path;
    }

    private void Finish(string finalStatus)
    {
        if (finished)
        {
            return;
        }
        finished = true;
        status = finalStatus;
        WriteDone(finalStatus);
        Logger.LogInfo("boss-room-restore finish " + finalStatus + " suite=" + suiteRunId + " cycles=" + suiteCases.Count);
        exiting = true;
        StartCoroutine(QuitSoon());
    }

    private void Fail(string failureStatus)
    {
        if (finished)
        {
            return;
        }
        finished = true;
        status = failureStatus;
        errorText = failureStatus;
        try
        {
            WriteError(failureStatus);
            WriteDone(failureStatus);
            WriteSuite(failureStatus);
        }
        catch (Exception error)
        {
            Logger.LogError("boss-room-restore fail write: " + error);
        }
        Logger.LogError("boss-room-restore failed: " + failureStatus);
        exiting = true;
        StartCoroutine(QuitSoon());
    }

    private IEnumerator QuitSoon()
    {
        yield return new WaitForSecondsRealtime(1f);
        Application.Quit();
    }

    private void WriteDone(string finalStatus)
    {
        Directory.CreateDirectory(outputPath);
        File.WriteAllText(Path.Combine(outputPath, "done.txt"), finalStatus + "\n", new UTF8Encoding(false));
    }

    private void WriteError(string text)
    {
        Directory.CreateDirectory(outputPath);
        File.WriteAllText(Path.Combine(outputPath, "fixture-error.txt"), text + "\n", new UTF8Encoding(false));
    }

    private void WriteJsonAtomic(string path, string json)
    {
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, json + "\n", new UTF8Encoding(false));
        if (File.Exists(path))
        {
            File.Delete(path);
        }
        File.Move(temporary, path);
    }

    private string RelativeToOutput(string path)
    {
        string full = Path.GetFullPath(path);
        if (full.StartsWith(outputPath, StringComparison.OrdinalIgnoreCase))
        {
            return full.Substring(outputPath.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Replace(Path.DirectorySeparatorChar, '/');
        }
        return full.Replace(Path.DirectorySeparatorChar, '/');
    }

    private bool CaseSelected(string caseId)
    {
        if (String.IsNullOrEmpty(caseFilter) || caseFilter == "all")
        {
            return true;
        }
        string[] parts = caseFilter.Split(',');
        for (int index = 0; index < parts.Length; index++)
        {
            if (String.Equals(parts[index].Trim(), caseId, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    private float ReadCameraZoom()
    {
        try
        {
            Camera camera = Camera.main;
            if (camera != null)
            {
                return camera.orthographicSize;
            }
        }
        catch (Exception)
        {
        }
        return 0f;
    }

    private string ReadIdentityFile(string fileName)
    {
        string path = Path.Combine(rootPath, fileName);
        if (!File.Exists(path))
        {
            return null;
        }
        return ReadIdentity(File.ReadAllText(path).Trim());
    }

    private static string ReadIdentity(string value)
    {
        if (String.IsNullOrEmpty(value))
        {
            return null;
        }
        string trimmed = value.Trim().ToUpperInvariant();
        if (trimmed.Length != 64)
        {
            return null;
        }
        for (int index = 0; index < trimmed.Length; index++)
        {
            char character = trimmed[index];
            bool hex = (character >= '0' && character <= '9') || (character >= 'A' && character <= 'F');
            if (!hex)
            {
                return null;
            }
        }
        return trimmed;
    }

    private static string Arg(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int index = 0; index < args.Length - 1; index++)
        {
            if (String.Equals(args[index], name, StringComparison.OrdinalIgnoreCase))
            {
                return args[index + 1];
            }
        }
        return null;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static string Sha256File(string path)
    {
        using (FileStream stream = File.OpenRead(path))
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(stream);
                StringBuilder builder = new StringBuilder(hash.Length * 2);
                for (int index = 0; index < hash.Length; index++)
                {
                    builder.Append(hash[index].ToString("X2", CultureInfo.InvariantCulture));
                }
                return builder.ToString();
            }
        }
    }
}
