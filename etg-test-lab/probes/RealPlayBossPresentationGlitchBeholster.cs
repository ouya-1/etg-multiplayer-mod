// #83 [Boss表现待核] 故障宝箱双魔眼 Glitch Beholsters：双体与独立故障材质。
// 票面测试 ID "boss-presentation/beholster-glitch-pair"，route：隐藏 Glitch Chest ->
// InjectedFlowPath "Core Game Flows/Secret_DoubleBeholster_Flow" -> DoubleBeholsterRoom01。
//
// 本驱动只做一件事：在既有 peer-identical 夹具 arena 里，用活 EnemyDatabase 发现的真实 Beholster
// prefab，经 AIActor.Spawn 在同一房间生成两具（pair）/一具（single）身体，并在非故障房间名下生成
// 同数量身体作为负控（control）；记录原生端与客机端每具身体的故障材质状态。
//
// 原生触发点（唯一定义，不复制其逻辑）：
//   decompiled/BeholsterController.cs:70-77
//     ParentRoom.area.PrototypeRoomName == "DoubleBeholsterRoom01"
//       -> Dungeon.IsGlitchDungeon = true
//       -> SetHealthMaximum(max * GlitchWorldHealthModifier), ForceSetCurrentHealth(max)
//       -> sprite.usesOverrideMaterial = true
//       -> sprite.renderer.material.shader = ShaderCache.Acquire("Brave/Internal/Glitch")
// 驱动只读这些状态，从不自行设置 shader/材质/血量。
//
// 产品缺口（本 lane 不改 src，仅登记）：客机复制体由产品 Instantiate 后禁用全部 MonoBehaviour
// （src/EtgMultiplayerMod.cs:2474-2499），RestoreReplicaNativeVisuals 只恢复 outline/shadow
// （:2560-2563），因此 BeholsterController.Start 在客机侧从不运行，故障 shader/IsGlitchDungeon
// 不会到达客机。本驱动对客机如实记录观察值并登记
// UNCOVERED(product-gap:client-glitch-material)，不把缺口写成 PASS。
//
// 血量口径（#314）：上限 100、掉血不补，只走 RequestFixtureHealth；死亡只经真实
// HealthHaver.ApplyDamage；清场/复位只属于测试夹具，逐项写进收据。
//
// Cases（固定顺序，control 在每周期最前，保证 IsGlitchDungeon 仍为初始 false）：
//   control：房间名 "etgm-glitch-control"，2 具身体，期望原生/客机都不进入故障；
//   single ：房间名 "DoubleBeholsterRoom01"，1 具身体；
//   pair   ：房间名 "DoubleBeholsterRoom01"，2 具身体（cycle 奇数先 A 后 B，偶数反过来）。
//
// 一窗多 case / N 次重复：argv 由 #78 已合入的通用开关承载
//   -etgm-boss-presentation-cases=<control,single,pair|all>
//   -etgm-boss-presentation-repeats=1..5
//   -etgm-boss-presentation-boss=glitch-beholsters
// 每周期每 case 一份收据 <output>/receipts/cycle-<n>/<case>.json；canonical
// projectile-instance.json 保留 cycle 1，cycle>1 写 projectile-instance-cycle<N>.json。

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Dungeonator;
using FullSerializer;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const int BossIntroGlitchBeholsterIssue = 83;
    private const string BossIntroGlitchBeholsterInstanceId = "bossintro-glitchbeholster";
    private const string BossIntroGlitchBeholsterTestId = "boss-presentation/beholster-glitch-pair";
    private const string BossIntroGlitchBeholsterProjectileId = "PRJ-BOSS-PRESENTATION-GLITCH-BEHOLSTERS";
    private const string BossIntroGlitchBeholsterGapId = "client-glitch-material";
    private const string BossIntroGlitchBeholsterGapSource =
        "decompiled/BeholsterController.cs:70-77; src/EtgMultiplayerMod.cs:2474-2499,2560-2563";
    private const float BossIntroGlitchBeholsterSampleSeconds = 1.2f;
    private const int BossIntroGlitchBeholsterMaximumSamples = 256;
    private const int BossIntroGlitchBeholsterMaximumBodies = 8;
    private const float BossIntroGlitchBeholsterBodyTimeout = 10f;
    private const float BossIntroGlitchBeholsterRemovalTimeout = 10f;
    // A boss death starts the native kill-cam close-up, and BossKillCam.InvariantUpdate calls
    // KillAllEnemies() on EVERY frame while it runs (decompiled/BossKillCam.cs:150, :274-300).
    // Native phase 2 alone holds 3 seconds (:238-242). The old case loop therefore spawned the next
    // case inside a still-running close-up and native killed it instantly with source="Boss Kill"
    // (proven by the OnPreDeath stack in t3). Every case boundary must wait for the sequence to end.
    private const float BossIntroGlitchBeholsterKillCamTimeout = 30f;

    private static readonly string[] BossIntroGlitchBeholsterGroupOrder =
        new string[] { "objectExists", "screenVisible", "peersSync", "performance", "glitchMaterial" };

    // ---- offline-gate pure functions (extracted verbatim by tests/test_glitchbeholster_offline.ps1) ----
    private const string BossIntroGlitchBeholsterShaderName = "Brave/Internal/Glitch";
    internal static readonly string[] BossIntroGlitchBeholsterCaseOrder =
        new string[] { "control", "single", "pair" };

    internal static string[] BossIntroGlitchBeholsterParseCases(string raw, out string problem)
    {
        problem = null;
        if (String.IsNullOrEmpty(raw) || String.Equals(raw, "all", StringComparison.OrdinalIgnoreCase))
            return (string[])BossIntroGlitchBeholsterCaseOrder.Clone();
        List<string> parsed = new List<string>();
        foreach (string part in raw.Split(','))
        {
            string one = part.Trim().ToLowerInvariant();
            if (one.Length == 0) continue;
            bool known = false;
            foreach (string candidate in BossIntroGlitchBeholsterCaseOrder)
                if (candidate == one) { known = true; break; }
            if (!known)
            {
                problem = "unknown case '" + one + "' (admitted: control,single,pair,all)";
                return null;
            }
            if (!parsed.Contains(one)) parsed.Add(one);
        }
        if (parsed.Count == 0) { problem = "no case selected"; return null; }
        return parsed.ToArray();
    }

    // The room-name predicate is the ticket's own trigger, so it is a pure function of the case name.
    // null means "restore the arena's original name": only control/single/pair ever set it.
    internal static string BossIntroGlitchBeholsterRoomNameForCase(string one)
    {
        if (String.Equals(one, "control", StringComparison.Ordinal)) return "etgm-glitch-control";
        if (String.Equals(one, "single", StringComparison.Ordinal)) return "DoubleBeholsterRoom01";
        if (String.Equals(one, "pair", StringComparison.Ordinal)) return "DoubleBeholsterRoom01";
        return null;
    }

    internal static bool BossIntroGlitchBeholsterCaseNeedsGlitch(string one)
    {
        return String.Equals(one, "single", StringComparison.Ordinal)
            || String.Equals(one, "pair", StringComparison.Ordinal);
    }

    internal static int BossIntroGlitchBeholsterCaseBodies(string one)
    {
        if (String.Equals(one, "single", StringComparison.Ordinal)) return 1;
        if (String.Equals(one, "pair", StringComparison.Ordinal)
            || String.Equals(one, "control", StringComparison.Ordinal)) return 2;
        return 0;
    }

    // A per-body material is independent only when it is the renderer's own instance (not the prefab's
    // shared material), not the sibling body's instance, and it really carries the native Glitch shader
    // behind the override flag the original sets. Passing siblingMaterialId = 0 is the single-body case.
    internal static bool BossIntroGlitchBeholsterBodyMaterialIsIndependent(
        int bodyMaterialId, int siblingMaterialId, int prefabMaterialId,
        bool usesOverrideMaterial, string shaderName)
    {
        if (bodyMaterialId == 0 || prefabMaterialId == 0) return false;
        if (bodyMaterialId == prefabMaterialId) return false;
        if (siblingMaterialId != 0 && bodyMaterialId == siblingMaterialId) return false;
        if (!usesOverrideMaterial) return false;
        return String.Equals(shaderName, BossIntroGlitchBeholsterShaderName, StringComparison.Ordinal);
    }

    // The client-side product gap: the ticket expects the native glitch material on the replica, the
    // shipped product never restores it. A pending gap is not a failure of the observation and it is
    // not a pass either; the caller records it as UNCOVERED(product-gap:client-glitch-material).
    internal static bool BossIntroGlitchBeholsterClientGapPending(
        string one, bool usesOverrideMaterial, string shaderName, bool isGlitchDungeon)
    {
        if (!BossIntroGlitchBeholsterCaseNeedsGlitch(one)) return false;
        if (usesOverrideMaterial
            && String.Equals(shaderName, BossIntroGlitchBeholsterShaderName, StringComparison.Ordinal)
            && isGlitchDungeon) return false;
        return true;
    }
    // A presentation assertion is only meaningful on a body that is still alive. Counting a corpse
    // as a passing body is how t1 read a healthy-looking `single` case whose actor was already dead.
    // Death AFTER the fixture's own real ApplyDamage is the normal end of a case, so the caller
    // passes whether it has already killed the bodies.
    internal static bool BossIntroGlitchBeholsterBodyAlive(bool isDead, float health)
    {
        return !isDead && health > 0f;
    }
    // ---- end offline-gate pure functions ----

    private bool BossIntroGlitchBeholsterMode
    {
        get { return projectileInstanceId == BossIntroGlitchBeholsterInstanceId; }
    }

    private bool bossIntroGlitchBeholsterRunning;
    private bool bossIntroGlitchBeholsterHarnessFailed;
    private string bossIntroGlitchBeholsterHarnessReason;
    private bool bossIntroGlitchBeholsterValidated;
    private bool bossIntroGlitchBeholsterPassed;
    private bool bossIntroGlitchBeholsterMotion;
    private string bossIntroGlitchBeholsterCaseArgument = "all";
    private string bossIntroGlitchBeholsterBossArgument = "glitch-beholsters";
    private string[] bossIntroGlitchBeholsterCases = (string[])BossIntroGlitchBeholsterCaseOrder.Clone();
    private int bossIntroGlitchBeholsterRepeats = 3;
    private int bossIntroGlitchBeholsterCycle = 1;
    private string bossIntroGlitchBeholsterCase = "control";
    private int bossIntroGlitchBeholsterReceipts;
    private string bossIntroGlitchBeholsterReceiptProblem;
    private AIActor bossIntroGlitchBeholsterPrefab;
    private string bossIntroGlitchBeholsterEntry;
    private string bossIntroGlitchBeholsterGuid;
    private int bossIntroGlitchBeholsterBankScanned;
    private int bossIntroGlitchBeholsterBankMatches;
    private int bossIntroGlitchBeholsterBankNoController;
    private int bossIntroGlitchBeholsterBankNoHealth;
    private int bossIntroGlitchBeholsterBankNotBoss;
    private int bossIntroGlitchBeholsterBankNoSprite;
    private List<string> bossIntroGlitchBeholsterScan;
    private RoomHandler bossIntroGlitchBeholsterRoom;
    private string bossIntroGlitchBeholsterOriginalRoomName;
    private bool bossIntroGlitchBeholsterOriginalGlitchDungeon;
    private bool bossIntroGlitchBeholsterRoomCaptured;
    private List<AIActor> bossIntroGlitchBeholsterActors;
    // Premature-death forensics. The ticket asserts presentation on LIVING bodies, but t1's
    // `single` case died on its own ~0.11s after spawn (sample hp 825 -> 0 before any fixture
    // ApplyDamage), which both emptied the client replica table and retired the host wire id.
    // Without this hook the only evidence is "health=0", which cannot separate a fixture fault
    // from a product fault. One bounded record per actor; never writes a PASS.
    private readonly Dictionary<int, string> bossIntroGlitchBeholsterDeathNotes =
        new Dictionary<int, string>();
    private readonly HashSet<int> bossIntroGlitchBeholsterDeathHooks = new HashSet<int>();
    private float bossIntroGlitchBeholsterStarted;
    private float bossIntroGlitchBeholsterLastSampleAt;
    private int bossIntroGlitchBeholsterSampleDrops;
    private int bossIntroGlitchBeholsterSampleRows;
    private int bossIntroGlitchBeholsterCaptureFailed;
    private float bossIntroGlitchBeholsterObservedSeconds;
    private List<Dictionary<string, object>> bossIntroGlitchBeholsterSamples;
    private List<Dictionary<string, object>> bossIntroGlitchBeholsterChecks;
    private List<Dictionary<string, object>> bossIntroGlitchBeholsterUnobserved;
    private List<Dictionary<string, object>> bossIntroGlitchBeholsterGaps;
    private List<Dictionary<string, object>> bossIntroGlitchBeholsterCaseRows;
    private Dictionary<string, List<Dictionary<string, object>>> bossIntroGlitchBeholsterCaseCells;
    private Dictionary<string, List<Dictionary<string, object>>> bossIntroGlitchBeholsterCaseChecks;
    private Dictionary<string, List<Dictionary<string, object>>> bossIntroGlitchBeholsterGroups;
    private Dictionary<string, bool> bossIntroGlitchBeholsterCaptures;
    private List<string> bossIntroGlitchBeholsterUncovered;

    private int BossIntroGlitchBeholsterArgInt(string name, int fallback)
    {
        string raw = Arg(name);
        int value;
        if (String.IsNullOrEmpty(raw) || !int.TryParse(raw, NumberStyles.Integer,
            CultureInfo.InvariantCulture, out value)) return fallback;
        return value;
    }

    private string BossIntroGlitchBeholsterEvidenceFile()
    {
        return bossIntroGlitchBeholsterCycle <= 1 ? "projectile-instance.json"
            : "projectile-instance-cycle"
                + bossIntroGlitchBeholsterCycle.ToString(CultureInfo.InvariantCulture) + ".json";
    }

    private void BossIntroGlitchBeholsterResetCycleState()
    {
        bossIntroGlitchBeholsterChecks = new List<Dictionary<string, object>>();
        bossIntroGlitchBeholsterUnobserved = new List<Dictionary<string, object>>();
        bossIntroGlitchBeholsterGaps = new List<Dictionary<string, object>>();
        bossIntroGlitchBeholsterCaseRows = new List<Dictionary<string, object>>();
        bossIntroGlitchBeholsterCaseCells = new Dictionary<string, List<Dictionary<string, object>>>();
        bossIntroGlitchBeholsterCaseChecks = new Dictionary<string, List<Dictionary<string, object>>>();
        bossIntroGlitchBeholsterGroups = new Dictionary<string, List<Dictionary<string, object>>>();
        bossIntroGlitchBeholsterCaptures = new Dictionary<string, bool>();
        bossIntroGlitchBeholsterSamples = new List<Dictionary<string, object>>();
        bossIntroGlitchBeholsterActors = new List<AIActor>();
        BossIntroGlitchBeholsterClearDeathForensics();
        bossIntroGlitchBeholsterSampleDrops = 0;
        bossIntroGlitchBeholsterSampleRows = 0;
        bossIntroGlitchBeholsterCaptureFailed = 0;
        bossIntroGlitchBeholsterObservedSeconds = 0f;
        bossIntroGlitchBeholsterStarted = Time.realtimeSinceStartup;
        bossIntroGlitchBeholsterLastSampleAt = -1f;
        bossIntroGlitchBeholsterUncovered = new List<string>();
        bossIntroGlitchBeholsterUncovered.Add(
            "UNCOVERED(out-of-scope:boss-ui-bars): 本夹具在 ENTRANCE arena 里测材质/双体，Boss 血条 UI 的可见性留给 #82/UI 专项");
        bossIntroGlitchBeholsterUncovered.Add(
            "UNCOVERED(out-of-scope:n3-charge-laser): 票面 N3 为 U/U，驱动不造充能/激光相位");
        bossIntroGlitchBeholsterUncovered.Add(
            "UNCOVERED(out-of-scope:n4-death-vfx-lighting): 死亡表演与房间灯光不做断言");
        bossIntroGlitchBeholsterUncovered.Add(
            "UNCOVERED(out-of-scope:n5-rewards-exit-material-restore): 奖励/出口/材质恢复不做断言");
        bossIntroGlitchBeholsterUncovered.Add(
            "UNCOVERED(out-of-scope:eyes-pupils-tentacles-gun): 魔眼/触手/枪的 child sprite 不在本 lane；src/EtgMultiplayerBossChildren.cs:59-71 白名单无 Beholster");
        bossIntroGlitchBeholsterUncovered.Add("UNCOVERED(product-gap:"
            + BossIntroGlitchBeholsterGapId
            + "): 客机复制体不携带原生 Glitch shader/IsGlitchDungeon（产品缺口，仅登记，见 productGaps）");
    }

    // The dispatch entry (tests/RealPlayProbe.cs). One launch = Repeats cycles over the selected cases.
    private IEnumerator BossPresentationGlitchBeholsterChecks()
    {
        bossIntroGlitchBeholsterCaseArgument = Arg("-etgm-boss-presentation-cases");
        string problem;
        string[] cases = BossIntroGlitchBeholsterParseCases(bossIntroGlitchBeholsterCaseArgument, out problem);
        if (cases == null)
        {
            InstanceFatal(false, "FAIL_HARNESS",
                "the glitch beholster presentation case argument is invalid: " + problem);
            yield break;
        }
        bossIntroGlitchBeholsterCases = cases;
        bossIntroGlitchBeholsterBossArgument = Arg("-etgm-boss-presentation-boss");
        if (String.IsNullOrEmpty(bossIntroGlitchBeholsterBossArgument))
            bossIntroGlitchBeholsterBossArgument = "glitch-beholsters";
        if (!String.Equals(bossIntroGlitchBeholsterBossArgument, "glitch-beholsters", StringComparison.OrdinalIgnoreCase)
            && !String.Equals(bossIntroGlitchBeholsterBossArgument, "beholster-glitch-pair", StringComparison.OrdinalIgnoreCase))
        {
            InstanceFatal(false, "FAIL_HARNESS", "this entry binds glitch-beholsters only, got '"
                + bossIntroGlitchBeholsterBossArgument + "'");
            yield break;
        }
        int repeats = BossIntroGlitchBeholsterArgInt("-etgm-boss-presentation-repeats", 3);
        if (repeats < 1) repeats = 1;
        if (repeats > 5) repeats = 5;
        bossIntroGlitchBeholsterRepeats = repeats;
        bossIntroGlitchBeholsterMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion",
            StringComparison.OrdinalIgnoreCase);
        bossIntroGlitchBeholsterReceipts = 0;
        bossIntroGlitchBeholsterReceiptProblem = null;
        Log("GLITCHBEHOLSTER cases=" + String.Join(",", bossIntroGlitchBeholsterCases) + " repeats="
            + repeats.ToString(CultureInfo.InvariantCulture) + " boss=" + bossIntroGlitchBeholsterBossArgument
            + " role=" + role);

        if (role == "A")
        {
            string discoveryProblem;
            if (!BossIntroGlitchBeholsterDiscover(out discoveryProblem))
            {
                InstanceFatal(false, "FAIL_HARNESS", discoveryProblem);
                yield break;
            }
        }

        for (int cycle = 1; cycle <= repeats; cycle++)
        {
            bossIntroGlitchBeholsterCycle = cycle;
            BossIntroGlitchBeholsterResetCycleState();
            yield return StartCoroutine(BossIntroGlitchBeholsterRunCycle());
            WriteBossIntroGlitchBeholsterReceipts(cycle);
            if (bossIntroGlitchBeholsterHarnessFailed) break;
        }
        bool observed = bossIntroGlitchBeholsterValidated && bossIntroGlitchBeholsterReceipts > 0;
        Check(observed, "glitch beholster pair/single/control cases were observed and receipted");
        if (!observed && !bossIntroGlitchBeholsterHarnessFailed)
            InstanceFatal(false, "FAIL_HARNESS", bossIntroGlitchBeholsterHarnessReason == null
                ? "the glitch beholster presentation evidence was not complete"
                : bossIntroGlitchBeholsterHarnessReason);
    }

    private IEnumerator BossIntroGlitchBeholsterRunCycle()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null)
        {
            bossIntroGlitchBeholsterHarnessFailed = true;
            bossIntroGlitchBeholsterHarnessReason =
                "no primary player is available for the glitch beholster fixture";
            yield break;
        }
        int oldFps = Application.targetFrameRate;
        int oldVsync = QualitySettings.vSyncCount;
        float maximum = player.healthHaver.GetMaxHealth();
        float health = player.healthHaver.GetCurrentHealth();
        bool adjusted = false;
        try
        {
            projectileInstanceIssue = BossIntroGlitchBeholsterIssue;
            Application.targetFrameRate = BossIntroGlitchBeholsterArgInt("-etgm-projectile-fps", 60);
            QualitySettings.vSyncCount = 0;
            RoomHandler room = player.CurrentRoom;
            string problem = null;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            instanceArenaIdentityOk = instanceArenaRequested
                && ProjectileInstanceArena.Validate(room, out problem,
                    out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            if (!instanceArenaIdentityOk)
            {
                bossIntroGlitchBeholsterHarnessFailed = true;
                bossIntroGlitchBeholsterHarnessReason =
                    "the glitch beholster fixture arena is not established: "
                    + (problem == null ? "unknown" : problem);
                yield break;
            }
            instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(room);
            instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash"))
                .ToString("X8", CultureInfo.InvariantCulture);
            RequestFixtureHealth();
            adjusted = true;
            if (player.healthHaver.PreventAllDamage)
            {
                bossIntroGlitchBeholsterHarnessFailed = true;
                bossIntroGlitchBeholsterHarnessReason =
                    "normal damage was disabled, so body death could not be observed";
                yield break;
            }
            if (role == "A" && bossIntroGlitchBeholsterPrefab == null)
            {
                bossIntroGlitchBeholsterHarnessFailed = true;
                bossIntroGlitchBeholsterHarnessReason =
                    "the Beholster prefab was not discovered before spawning";
                yield break;
            }
            bossIntroGlitchBeholsterRoom = room;
            if (!bossIntroGlitchBeholsterRoomCaptured)
            {
                bossIntroGlitchBeholsterRoomCaptured = true;
                bossIntroGlitchBeholsterOriginalRoomName =
                    room.area == null ? null : room.area.PrototypeRoomName;
                bossIntroGlitchBeholsterOriginalGlitchDungeon =
                    GameManager.Instance.Dungeon != null && GameManager.Instance.Dungeon.IsGlitchDungeon;
            }
            player.WarpToPoint(room.area.UnitCenter + new Vector2(-12f, -9f), false, true);
            yield return null;
            BeginProjectileCasePhase(1);
            bossIntroGlitchBeholsterRunning = true;
            Log("GLITCHBEHOLSTER cycle="
                + bossIntroGlitchBeholsterCycle.ToString(CultureInfo.InvariantCulture)
                + " arena=" + instanceArenaIdentity + " role=" + role);
            yield return Barrier("glitchbeholster-ready-c"
                + bossIntroGlitchBeholsterCycle.ToString(CultureInfo.InvariantCulture));

            foreach (string one in BossIntroGlitchBeholsterCaseOrder)
            {
                if (!BossIntroGlitchBeholsterCaseSelected(one)) continue;
                if (bossIntroGlitchBeholsterHarnessFailed) break;
                bossIntroGlitchBeholsterCase = one;
                BossIntroGlitchBeholsterSetRoomName(one);
                yield return Barrier("glitchbeholster-room-" + one + "-c"
                    + bossIntroGlitchBeholsterCycle.ToString(CultureInfo.InvariantCulture));
                // Order matters: the close-up started by the PREVIOUS case's kill must be over
                // before any new body exists, and the previous case's replicas must be gone before
                // this case counts bodies (a lingering corpse would be counted twice).
                yield return StartCoroutine(BossIntroGlitchBeholsterAwaitKillCam(one));
                yield return StartCoroutine(BossIntroGlitchBeholsterAwaitRemoval(one));
                bossIntroGlitchBeholsterActors.Clear();
                if (role == "A") yield return StartCoroutine(BossIntroGlitchBeholsterSpawn(one));
                bool ready = false;
                yield return StartCoroutine(BossIntroGlitchBeholsterAwaitBodies(one,
                    BossIntroGlitchBeholsterBodyTimeout, delegate(bool value) { ready = value; }));
                if (!ready) break;
                BeginProjectileCasePhase(2);
                float sampleUntil = Time.realtimeSinceStartup + BossIntroGlitchBeholsterSampleSeconds;
                while (Time.realtimeSinceStartup < sampleUntil) yield return null;
                BeginProjectileCasePhase(1);
                yield return StartCoroutine(BossIntroGlitchBeholsterTryCapture(one));
                yield return null;
                BossIntroGlitchBeholsterAssertCase(one);
                if (role == "A") yield return StartCoroutine(BossIntroGlitchBeholsterKillBodies(one));
                yield return StartCoroutine(BossIntroGlitchBeholsterAwaitRemoval(one));
                yield return Barrier("glitchbeholster-case-" + one + "-c"
                    + bossIntroGlitchBeholsterCycle.ToString(CultureInfo.InvariantCulture));
            }
            // The last case's close-up is still running here; finish it before the receipts are
            // written so the recorded input/timeScale state is the restored one, not mid-cutscene.
            yield return StartCoroutine(BossIntroGlitchBeholsterAwaitKillCam("teardown"));
            bossIntroGlitchBeholsterRunning = false;
            BossIntroGlitchBeholsterSetRoomName(null);
            if (GameManager.Instance != null && GameManager.Instance.Dungeon != null)
                GameManager.Instance.Dungeon.IsGlitchDungeon = bossIntroGlitchBeholsterOriginalGlitchDungeon;
            yield return Barrier("glitchbeholster-restore-c"
                + bossIntroGlitchBeholsterCycle.ToString(CultureInfo.InvariantCulture));
            BossIntroGlitchBeholsterValidate();
            WriteBossIntroGlitchBeholsterEvidence();
            yield return Barrier("glitchbeholster-evidence-c"
                + bossIntroGlitchBeholsterCycle.ToString(CultureInfo.InvariantCulture));
        }
        finally
        {
            bossIntroGlitchBeholsterRunning = false;
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps;
            QualitySettings.vSyncCount = oldVsync;
            BossIntroGlitchBeholsterRestoreCleanup();
            if (adjusted && player != null && player.healthHaver != null && player.healthHaver.IsAlive)
            {
                player.healthHaver.SetHealthMaximum(maximum);
                player.healthHaver.ForceSetCurrentHealth(Mathf.Min(health, player.healthHaver.GetCurrentHealth()));
            }
        }
    }

    private bool BossIntroGlitchBeholsterCaseSelected(string one)
    {
        foreach (string wanted in bossIntroGlitchBeholsterCases) if (wanted == one) return true;
        return false;
    }

    // ------------------------------------------------------------------ discovery

    // The ticket's own hard constraint: the pair must come from the REAL Beholster prefab, never from an
    // ordinary Beholder look-alike and never from a guessed GUID. GlobalEnemyGuids has no Beholster GUID
    // constant, so the live EnemyDatabase is scanned by the components the original's own Start
    // dereferences: a BeholsterController, a boss HealthHaver and a sprite renderer.
    private bool BossIntroGlitchBeholsterDiscover(out string problem)
    {
        problem = null;
        bossIntroGlitchBeholsterScan = new List<string>();
        bossIntroGlitchBeholsterPrefab = null;
        if (!EnemyDatabase.HasInstance)
        {
            problem = "EnemyDatabase is not available.";
            return false;
        }
        List<KeyValuePair<string, AIActor>> candidates = new List<KeyValuePair<string, AIActor>>();
        int scanned = 0, noController = 0, noHealth = 0, notBoss = 0, noSprite = 0;
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null) continue;
            scanned++;
            AIActor prefab;
            try { prefab = entry.GetPrefab<AIActor>(); }
            catch (Exception) { continue; }
            if (prefab == null) continue;
            if (prefab.GetComponent<BeholsterController>() == null) { noController++; continue; }
            if (prefab.healthHaver == null) { noHealth++; continue; }
            if (!prefab.healthHaver.IsBoss) { notBoss++; continue; }
            if (prefab.sprite == null || prefab.sprite.renderer == null) { noSprite++; continue; }
            candidates.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
        }
        bossIntroGlitchBeholsterBankScanned = scanned;
        bossIntroGlitchBeholsterBankMatches = candidates.Count;
        bossIntroGlitchBeholsterBankNoController = noController;
        bossIntroGlitchBeholsterBankNoHealth = noHealth;
        bossIntroGlitchBeholsterBankNotBoss = notBoss;
        bossIntroGlitchBeholsterBankNoSprite = noSprite;
        if (candidates.Count == 0)
        {
            problem = "No EnemyDatabase prefab carries a BeholsterController on a boss HealthHaver with a"
                + " sprite renderer (scanned=" + scanned.ToString(CultureInfo.InvariantCulture)
                + " noController=" + noController.ToString(CultureInfo.InvariantCulture)
                + " noHealth=" + noHealth.ToString(CultureInfo.InvariantCulture)
                + " notBoss=" + notBoss.ToString(CultureInfo.InvariantCulture)
                + " noSprite=" + noSprite.ToString(CultureInfo.InvariantCulture) + ")";
            return false;
        }
        candidates.Sort(delegate(KeyValuePair<string, AIActor> a, KeyValuePair<string, AIActor> b) {
            return String.CompareOrdinal(a.Key, b.Key);
        });
        for (int i = 0; i < candidates.Count; i++)
            bossIntroGlitchBeholsterScan.Add(candidates[i].Key + (i == 0 ? " (used)" : " (registered, not used)"));
        bossIntroGlitchBeholsterEntry = candidates[0].Key;
        bossIntroGlitchBeholsterPrefab = candidates[0].Value;
        bossIntroGlitchBeholsterGuid = bossIntroGlitchBeholsterPrefab.EnemyGuid;
        Log("GLITCHBEHOLSTER prefab=" + bossIntroGlitchBeholsterEntry + " guid=" + bossIntroGlitchBeholsterGuid
            + " bank=" + scanned.ToString(CultureInfo.InvariantCulture));
        return true;
    }

    // ------------------------------------------------------------------ room name / spawn / kill

    private void BossIntroGlitchBeholsterSetRoomName(string one)
    {
        if (bossIntroGlitchBeholsterRoom == null || bossIntroGlitchBeholsterRoom.area == null) return;
        string desired = BossIntroGlitchBeholsterRoomNameForCase(one);
        if (desired == null) desired = bossIntroGlitchBeholsterOriginalRoomName;
        bossIntroGlitchBeholsterRoom.area.PrototypeRoomName = desired;
    }

    private IEnumerator BossIntroGlitchBeholsterSpawn(string one)
    {
        int count = BossIntroGlitchBeholsterCaseBodies(one);
        Vector2 center = bossIntroGlitchBeholsterRoom.area.UnitCenter;
        bool reverse = (bossIntroGlitchBeholsterCycle % 2) == 0;
        for (int i = 0; i < count; i++)
        {
            int slot = reverse ? (count - 1 - i) : i;
            Vector2 point = center + new Vector2(count == 1 ? 0f : (slot == 0 ? -3f : 3f), 2f);
            AIActor actor = null;
            try
            {
                actor = AIActor.Spawn(bossIntroGlitchBeholsterPrefab, point, bossIntroGlitchBeholsterRoom,
                    false, AIActor.AwakenAnimationType.Default, false);
            }
            catch (Exception error)
            {
                BossIntroGlitchBeholsterUnobserved(one, "objectExists",
                    "the real Beholster prefab could be spawned",
                    "AIActor.Spawn threw " + error.GetType().Name + ": " + error.Message);
                bossIntroGlitchBeholsterHarnessFailed = true;
                bossIntroGlitchBeholsterHarnessReason =
                    "the real Beholster prefab could not be spawned: " + error.Message;
                yield break;
            }
            if (actor == null)
            {
                BossIntroGlitchBeholsterUnobserved(one, "objectExists",
                    "the real Beholster prefab could be spawned", "AIActor.Spawn returned null");
                bossIntroGlitchBeholsterHarnessFailed = true;
                bossIntroGlitchBeholsterHarnessReason =
                    "AIActor.Spawn returned null for the real Beholster prefab";
                yield break;
            }
            actor.PlayerTarget = GameManager.Instance.PrimaryPlayer;
            BossIntroGlitchBeholsterWatchDeath(actor);
            bossIntroGlitchBeholsterActors.Add(actor);
            Log("GLITCHBEHOLSTER spawn case=" + one + " slot=" + slot.ToString(CultureInfo.InvariantCulture)
                + " frame=" + Time.frameCount.ToString(CultureInfo.InvariantCulture)
                + " actor=" + actor.GetInstanceID().ToString(CultureInfo.InvariantCulture));
            yield return null;
        }
        // The original's Start runs on the next frame; give it three before the wait predicate reads shaders.
        yield return null;
        yield return null;
        yield return null;
    }

    private IEnumerator BossIntroGlitchBeholsterAwaitBodies(string one, float seconds, Action<bool> done)
    {
        int expected = BossIntroGlitchBeholsterCaseBodies(one);
        float until = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < until)
        {
            List<Dictionary<string, object>> bodies = BossIntroGlitchBeholsterBodies();
            if (bodies.Count >= expected)
            {
                if (role != "A") { done(true); yield break; }
                if (!BossIntroGlitchBeholsterCaseNeedsGlitch(one)) { done(true); yield break; }
                bool all = true;
                foreach (Dictionary<string, object> body in bodies)
                {
                    if (!(bool)body["usesOverrideMaterial"]
                        || !String.Equals((string)body["shader"], BossIntroGlitchBeholsterShaderName,
                            StringComparison.Ordinal))
                    { all = false; break; }
                }
                if (all) { done(true); yield break; }
            }
            yield return null;
        }
        BossIntroGlitchBeholsterUnobserved(one, "objectExists",
            "the expected " + expected.ToString(CultureInfo.InvariantCulture) + " body/bodies "
                + (BossIntroGlitchBeholsterCaseNeedsGlitch(one)
                    ? "with the native glitch material" : "of the real prefab"),
            "only " + BossIntroGlitchBeholsterBodies().Count.ToString(CultureInfo.InvariantCulture)
                + " body/bodies were visible within " + seconds.ToString("0", CultureInfo.InvariantCulture)
                + "s (role=" + role + ")");
        bossIntroGlitchBeholsterHarnessFailed = true;
        bossIntroGlitchBeholsterHarnessReason =
            "the glitch beholster bodies were not visible inside the measured window";
        done(false);
    }

    private IEnumerator BossIntroGlitchBeholsterAwaitKillCam(string one)
    {
        float until = Time.realtimeSinceStartup + BossIntroGlitchBeholsterKillCamTimeout;
        bool saw = false;
        while (Time.realtimeSinceStartup < until)
        {
            if (BossKillCam.BossDeathCamRunning) { saw = true; yield return null; continue; }
            // Both the static flag and the component itself: the flag is cleared in EndSequence
            // one step before the component is destroyed, and only the component's InvariantUpdate
            // performs the per-frame room wipe.
            if (GameUIRoot.Instance != null
                && GameUIRoot.Instance.GetComponent<BossKillCam>() != null) { saw = true; yield return null; continue; }
            if (saw) Log("GLITCHBEHOLSTER-KILLCAM case=" + one + " role=" + role + " drained");
            yield break;
        }
        BossIntroGlitchBeholsterUnobserved(one, "objectExists",
            "the native boss kill-cam sequence finished before the next case spawned",
            "BossDeathCamRunning was still set after "
                + BossIntroGlitchBeholsterKillCamTimeout.ToString("0", CultureInfo.InvariantCulture)
                + "s; spawning now would let native KillAllEnemies wipe the new bodies");
        bossIntroGlitchBeholsterHarnessFailed = true;
        bossIntroGlitchBeholsterHarnessReason =
            "the previous case's native boss kill-cam never finished, so no living body could be measured";
    }

    private void BossIntroGlitchBeholsterWatchDeath(AIActor actor)
    {
        if (actor == null || actor.healthHaver == null) return;
        int id = actor.GetInstanceID();
        if (!bossIntroGlitchBeholsterDeathHooks.Add(id)) return;
        actor.healthHaver.OnPreDeath += delegate(Vector2 direction)
        {
            try
            {
                string source = actor.healthHaver == null ? "<health gone>"
                    : actor.healthHaver.lastIncurredDamageSource;
                string stack = Environment.StackTrace;
                if (stack != null && stack.Length > 1400) stack = stack.Substring(0, 1400);
                string note = "source=" + (String.IsNullOrEmpty(source) ? "<none>" : source)
                    + " direction=" + direction + " frame=" + Time.frameCount
                    + " hp=" + (actor.healthHaver == null ? -1f : actor.healthHaver.GetCurrentHealth())
                    + " stack=" + stack;
                bossIntroGlitchBeholsterDeathNotes[id] = note;
                Log("GLITCHBEHOLSTER-PREDEATH case=" + bossIntroGlitchBeholsterCase
                    + " actor=" + id + " " + note);
            }
            catch (Exception error)
            {
                Log("GLITCHBEHOLSTER-PREDEATH-READ-FAILED " + error.GetType().Name + " " + error.Message);
            }
        };
    }

    private void BossIntroGlitchBeholsterClearDeathForensics()
    {
        // The handlers are closures over the actor, so dropping the lists is enough; nothing here
        // is a static subscription and no hook can outlive its own actor.
        bossIntroGlitchBeholsterDeathNotes.Clear();
        bossIntroGlitchBeholsterDeathHooks.Clear();
    }

    private string BossIntroGlitchBeholsterDeathNote(int instanceId)
    {
        string note;
        return bossIntroGlitchBeholsterDeathNotes.TryGetValue(instanceId, out note) ? note : "-";
    }

    private IEnumerator BossIntroGlitchBeholsterKillBodies(string one)
    {
        for (int i = 0; i < bossIntroGlitchBeholsterActors.Count; i++)
        {
            AIActor actor = bossIntroGlitchBeholsterActors[i];
            if (actor == null || actor.healthHaver == null) continue;
            HealthHaver bodyHealth = actor.healthHaver;
            float current = bodyHealth.GetCurrentHealth();
            float armor = bodyHealth.Armor;
            // The real damage entry a player's bullet uses; the amount is the only test value.
            bodyHealth.ApplyDamage(current + armor + 100000f, Vector2.right,
                "etgm-glitchbeholster-presentation", CoreDamageTypes.None,
                DamageCategory.Unstoppable, true, null, true);
            Log("GLITCHBEHOLSTER kill case=" + one + " actor="
                + actor.GetInstanceID().ToString(CultureInfo.InvariantCulture)
                + " health=" + current.ToString("R", CultureInfo.InvariantCulture));
            yield return null;
        }
        yield return null;
        yield return null;
    }

    private IEnumerator BossIntroGlitchBeholsterAwaitRemoval(string one)
    {
        float until = Time.realtimeSinceStartup + BossIntroGlitchBeholsterRemovalTimeout;
        while (Time.realtimeSinceStartup < until)
        {
            if (BossIntroGlitchBeholsterBodies().Count == 0) yield break;
            yield return null;
        }
        // Fixture cleanup only: a body that did not leave after real damage + the timeout would contaminate
        // the next case. It is named as a harness shortfall and never counted as an observed removal.
        BossIntroGlitchBeholsterUnobserved(one, "objectExists",
            "the bodies left the room after real damage",
            "the body/bodies were still present after "
                + BossIntroGlitchBeholsterRemovalTimeout.ToString("0", CultureInfo.InvariantCulture) + "s");
        if (role == "A")
        {
            for (int i = 0; i < bossIntroGlitchBeholsterActors.Count; i++)
            {
                AIActor actor = bossIntroGlitchBeholsterActors[i];
                if (actor != null) UnityEngine.Object.Destroy(actor.gameObject);
            }
        }
        bossIntroGlitchBeholsterActors.Clear();
        yield return null;
    }

    private void BossIntroGlitchBeholsterRestoreCleanup()
    {
        try
        {
            BossIntroGlitchBeholsterSetRoomName(null);
            if (bossIntroGlitchBeholsterRoom != null && bossIntroGlitchBeholsterRoom.area != null)
                bossIntroGlitchBeholsterRoom.area.PrototypeRoomName = bossIntroGlitchBeholsterOriginalRoomName;
            if (GameManager.Instance != null && GameManager.Instance.Dungeon != null)
                GameManager.Instance.Dungeon.IsGlitchDungeon = bossIntroGlitchBeholsterOriginalGlitchDungeon;
            if (role == "A")
            {
                for (int i = 0; i < bossIntroGlitchBeholsterActors.Count; i++)
                {
                    AIActor actor = bossIntroGlitchBeholsterActors[i];
                    if (actor != null) UnityEngine.Object.Destroy(actor.gameObject);
                }
            }
            bossIntroGlitchBeholsterActors.Clear();
            BossIntroGlitchBeholsterClearDeathForensics();
        }
        catch (Exception) { }
    }

    // ------------------------------------------------------------------ per-frame sampler

    private void ObserveBossIntroGlitchBeholsterFrame()
    {
        if (!bossIntroGlitchBeholsterRunning) return;
        float now = Time.realtimeSinceStartup;
        if (bossIntroGlitchBeholsterLastSampleAt >= 0f
            && now - bossIntroGlitchBeholsterLastSampleAt < 0.1f) return;
        bossIntroGlitchBeholsterLastSampleAt = now;
        if (bossIntroGlitchBeholsterSamples == null) return;
        if (bossIntroGlitchBeholsterSamples.Count >= BossIntroGlitchBeholsterMaximumSamples)
        {
            bossIntroGlitchBeholsterSampleDrops++;
            return;
        }
        bossIntroGlitchBeholsterSamples.Add(BossIntroGlitchBeholsterSnapshot("window"));
        bossIntroGlitchBeholsterSampleRows = bossIntroGlitchBeholsterSamples.Count;
    }

    private Dictionary<string, object> BossIntroGlitchBeholsterSnapshot(string phase)
    {
        List<Dictionary<string, object>> bodies = BossIntroGlitchBeholsterBodies();
        bool dungeonGlitch = GameManager.Instance != null && GameManager.Instance.Dungeon != null
            && GameManager.Instance.Dungeon.IsGlitchDungeon;
        return ChancebulonObject(
            "phase", phase, "case", bossIntroGlitchBeholsterCase,
            "cycle", bossIntroGlitchBeholsterCycle, "role", role,
            "frame", Time.frameCount,
            "seconds", Time.realtimeSinceStartup - bossIntroGlitchBeholsterStarted,
            "isGlitchDungeon", dungeonGlitch, "bodies", bodies,
            "roomName", bossIntroGlitchBeholsterRoom == null || bossIntroGlitchBeholsterRoom.area == null
                ? null : bossIntroGlitchBeholsterRoom.area.PrototypeRoomName);
    }

    // Both roles enumerate their OWN body table only: the authority reads the actors it spawned, the client
    // reads the product's replica table (enemyStates) and never the authority's numbers.
    private List<Dictionary<string, object>> BossIntroGlitchBeholsterBodies()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        if (role == "A")
        {
            for (int i = 0; i < bossIntroGlitchBeholsterActors.Count; i++)
            {
                AIActor actor = bossIntroGlitchBeholsterActors[i];
                if (actor == null) continue;
                Dictionary<string, object> row = BossIntroGlitchBeholsterBodyRow(actor,
                    BossIntroGlitchBeholsterWireId(actor), i, "spawned");
                if (row != null) rows.Add(row);
            }
            return rows;
        }
        IDictionary states = Field<IDictionary>("enemyStates");
        if (states == null) return rows;
        List<int> ids = new List<int>();
        foreach (DictionaryEntry entry in states)
            if (entry.Key is int) ids.Add((int)entry.Key);
        ids.Sort();
        foreach (int id in ids)
        {
            object state = states[id];
            if (state == null) continue;
            AIActor actor = Member<AIActor>(state, "actor");
            if (actor == null) continue;
            if (actor.GetComponent<BeholsterController>() == null) continue;
            if (!actor.gameObject.activeInHierarchy) continue;
            Vector2 position = actor.transform.position;
            Vector2 center = bossIntroGlitchBeholsterRoom.area.UnitCenter;
            if ((position - center).sqrMagnitude > 900f) continue;
            Dictionary<string, object> row = BossIntroGlitchBeholsterBodyRow(actor, id, rows.Count, "replica");
            if (row != null) rows.Add(row);
            if (rows.Count >= BossIntroGlitchBeholsterMaximumBodies) break;
        }
        return rows;
    }

    private int BossIntroGlitchBeholsterWireId(AIActor actor)
    {
        IDictionary states = Field<IDictionary>("enemyStates");
        if (states == null) return -1;
        foreach (DictionaryEntry entry in states)
        {
            if (!(entry.Key is int)) continue;
            object state = entry.Value;
            if (state == null) continue;
            AIActor candidate = Member<AIActor>(state, "actor");
            if (candidate == actor) return (int)entry.Key;
        }
        return -1;
    }

    private Dictionary<string, object> BossIntroGlitchBeholsterBodyRow(AIActor actor, int wireId, int order,
        string source)
    {
        if (actor == null) return null;
        tk2dBaseSprite sprite = actor.sprite;
        Material material = sprite == null || sprite.renderer == null ? null : sprite.renderer.sharedMaterial;
        string shader = material == null || material.shader == null ? null : material.shader.name;
        bool onScreen = false;
        try
        {
            Camera camera = GameManager.Instance.MainCameraController == null ? null
                : GameManager.Instance.MainCameraController.Camera;
            if (camera != null)
            {
                Vector3 viewport = camera.WorldToViewportPoint(actor.transform.position);
                onScreen = viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f
                    && viewport.y >= 0f && viewport.y <= 1f;
            }
        }
        catch (Exception) { }
        HealthHaver actorHealth = actor.healthHaver;
        return ChancebulonObject(
            "role", role, "source", source, "order", order,
            "instanceId", actor.GetInstanceID(), "wireId", wireId,
            "guid", actor.EnemyGuid, "name", actor.name,
            "shader", shader, "materialInstanceId", material == null ? 0 : material.GetInstanceID(),
            "usesOverrideMaterial", sprite != null && sprite.usesOverrideMaterial,
            "rendererEnabled", sprite != null && sprite.renderer != null && sprite.renderer.enabled,
            "onScreen", onScreen,
            "x", actor.transform.position.x, "y", actor.transform.position.y,
            "health", actorHealth == null ? 0f : actorHealth.GetCurrentHealth(),
            "maxHealth", actorHealth == null ? 0f : actorHealth.GetMaxHealth(),
            "isBoss", actorHealth != null && actorHealth.IsBoss,
            "bossHealthBar", actorHealth == null ? null : actorHealth.bossHealthBar.ToString(),
            "isDead", actorHealth == null || actorHealth.IsDead);
    }

    // ------------------------------------------------------------------ case assertions

    private void BossIntroGlitchBeholsterAssertCase(string one)
    {
        bool host = role == "A";
        int expected = BossIntroGlitchBeholsterCaseBodies(one);
        bool needs = BossIntroGlitchBeholsterCaseNeedsGlitch(one);
        List<Dictionary<string, object>> bodies = BossIntroGlitchBeholsterBodies();
        bool dungeonGlitch = GameManager.Instance != null && GameManager.Instance.Dungeon != null
            && GameManager.Instance.Dungeon.IsGlitchDungeon;
        List<Dictionary<string, object>> cells = new List<Dictionary<string, object>>();
        List<Dictionary<string, object>> checks = new List<Dictionary<string, object>>();
        bossIntroGlitchBeholsterCaseCells[one] = cells;
        bossIntroGlitchBeholsterCaseChecks[one] = checks;

        int alive = 0;
        string deathEvidence = "";
        for (int i = 0; i < bodies.Count; i++)
        {
            if (BossIntroGlitchBeholsterBodyAlive((bool)bodies[i]["isDead"], (float)bodies[i]["health"]))
                alive++;
            else
                deathEvidence += " id=" + bodies[i]["instanceId"] + " "
                    + BossIntroGlitchBeholsterDeathNote((int)bodies[i]["instanceId"]);
        }
        int distinct = BossIntroGlitchBeholsterDistinctInstanceIds(bodies);
        bool allBoss = BossIntroGlitchBeholsterAllBool(bodies, "isBoss");
        bool allGlitchShader = BossIntroGlitchBeholsterAllShader(bodies, BossIntroGlitchBeholsterShaderName);
        bool anyGlitchShader = BossIntroGlitchBeholsterAnyShader(bodies, BossIntroGlitchBeholsterShaderName);
        bool allOverride = BossIntroGlitchBeholsterAllBool(bodies, "usesOverrideMaterial");
        bool allRender = BossIntroGlitchBeholsterAllBool(bodies, "rendererEnabled");
        int prefabMaterial = BossIntroGlitchBeholsterPrefabMaterialId();
        bool independent = host && bodies.Count > 0;
        for (int i = 0; i < bodies.Count && independent; i++)
        {
            int sibling = bodies.Count > 1 ? (int)bodies[(i + 1) % bodies.Count]["materialInstanceId"] : 0;
            bool ok = BossIntroGlitchBeholsterBodyMaterialIsIndependent(
                (int)bodies[i]["materialInstanceId"], sibling, prefabMaterial,
                (bool)bodies[i]["usesOverrideMaterial"], (string)bodies[i]["shader"]);
            if (!ok) independent = false;
        }
        int frames = 0;
        bool rendererAll = false, anyOnScreen = false;
        BossIntroGlitchBeholsterSampleStats(one, out frames, out rendererAll, out anyOnScreen);
        bool captured = bossIntroGlitchBeholsterCaptures.ContainsKey(one)
            && bossIntroGlitchBeholsterCaptures[one];

        BossIntroGlitchBeholsterAddCell(cells, one, "body.count", "objectExists",
            expected.ToString(CultureInfo.InvariantCulture) + " real Beholster body/bodies",
            bodies.Count, bodies.Count == expected, null,
            "authority reads the actors it spawned; client reads the product replica table");
        BossIntroGlitchBeholsterAddCell(cells, one, "body.identity", "objectExists",
            "distinct boss bodies", "count=" + bodies.Count + " distinct=" + distinct
                + " allBoss=" + allBoss, distinct == expected && allBoss, null,
            "two bodies must stay two identities, never a shared id");
        object shaderEqual = host ? (object)(needs ? allGlitchShader : !anyGlitchShader)
            : (needs ? (object)null : (object)(!anyGlitchShader));
        BossIntroGlitchBeholsterAddCell(cells, one, "material.shader", "glitchMaterial",
            needs ? "Brave/Internal/Glitch on every body" : "no Glitch shader on any body",
            BossIntroGlitchBeholsterShaderText(bodies), shaderEqual,
            host ? null : (needs ? "client side: UNCOVERED(product-gap:"
                + BossIntroGlitchBeholsterGapId + ")" : null),
            "read from renderer.sharedMaterial only; .material would instantiate");
        object overrideEqual = host && needs ? (object)allOverride : (object)null;
        BossIntroGlitchBeholsterAddCell(cells, one, "material.overrideUses", "glitchMaterial",
            needs ? "usesOverrideMaterial true on every body" : "usesOverrideMaterial unchanged",
            allOverride, overrideEqual, host || !needs ? null : "client side is the product gap",
            "decompiled/BeholsterController.cs:75");
        // "Independent material instances" is a property OF THE GLITCH OVERRIDE, so it is only a
        // criterion where the native override is expected. In the control case native keeps the
        // shared LitCutoutUber material on purpose: asking for an independent Glitch instance there
        // made the status FAIL_NATIVE even though every real check passed (t4, A control). The
        // value stays recorded as an observation; it is just not asserted where it is inapplicable.
        object independentEqual = host && needs ? (object)independent : (object)null;
        BossIntroGlitchBeholsterAddCell(cells, one, "material.independentInstances", "glitchMaterial",
            "each body has its own material instance, different from the prefab shared material",
            "distinct=" + BossIntroGlitchBeholsterDistinctMaterialIds(bodies) + "/" + expected
                + " prefabShared=" + prefabMaterial + " independent=" + independent,
            independentEqual, host ? null : "client baseline recorded, not asserted",
            "two identical GUIDs must still render through separate material instances");
        object dungeonEqual = host ? (object)(dungeonGlitch == needs) : (needs ? (object)null : (object)!dungeonGlitch);
        BossIntroGlitchBeholsterAddCell(cells, one, "material.dungeonFlag", "glitchMaterial",
            needs ? "Dungeon.IsGlitchDungeon true" : "Dungeon.IsGlitchDungeon unchanged",
            dungeonGlitch, dungeonEqual, host ? null : (needs ? "client side is the product gap" : null),
            "the flag is dungeon-level and restored by the fixture after each cycle");
        bool wireIds = bodies.Count > 0;
        for (int i = 0; i < bodies.Count; i++) if ((int)bodies[i]["wireId"] < 0) wireIds = false;
        BossIntroGlitchBeholsterAddCell(cells, one, "peers.wireIds", "peersSync",
            "every body has its own wire id", BossIntroGlitchBeholsterWireText(bodies),
            wireIds, null, host ? "authority own table" : "client replica table keys");
        BossIntroGlitchBeholsterAddCell(cells, one, "ui.bossBars", "objectExists",
            "boss bar object per body (observation only in the entrance arena)",
            BossIntroGlitchBeholsterBossBarText(bodies), null,
            "UNCOVERED(out-of-scope:boss-ui-bars)", "ticket N1 UI row is not asserted here");
        BossIntroGlitchBeholsterAddCell(cells, one, "screen.renderer", "screenVisible",
            "every body renderer enabled in at least one sampled frame", rendererAll, rendererAll, null,
            "frames=" + frames);
        BossIntroGlitchBeholsterAddCell(cells, one, "screen.onScreen", "screenVisible",
            "at least one body inside the viewport in a sampled frame", anyOnScreen, anyOnScreen, null, null);
        BossIntroGlitchBeholsterAddCell(cells, one, "screen.capture", "screenVisible",
            "a non-empty PNG landed for this case", captured, captured, null,
            bossIntroGlitchBeholsterCaptureFailed
                + " capture request(s) failed in this cycle");
        BossIntroGlitchBeholsterAddCell(cells, one, "perf.window", "performance",
            "at least 3 frames sampled in the measured window", frames, frames >= 3, null,
            "sampleDrops=" + bossIntroGlitchBeholsterSampleDrops);

        BossIntroGlitchBeholsterCheck(one, checks, "objectExists", "body count",
            bodies.Count == expected, expected + " body/bodies", bodies.Count.ToString(CultureInfo.InvariantCulture));
        BossIntroGlitchBeholsterCheck(one, checks, "objectExists", "distinct boss identities",
            distinct == expected && allBoss, expected + " distinct boss bodies",
            "distinct=" + distinct + " allBoss=" + allBoss);
        // Presentation is measured while the case is alive; after the fixture's real kill this check
        // is not re-run, so a body that died on its own can no longer masquerade as a good sample.
        BossIntroGlitchBeholsterCheck(one, checks, "objectExists", "bodies alive during measurement",
            alive == expected, expected + " living body/bodies",
            "alive=" + alive + "/" + bodies.Count + deathEvidence);
        BossIntroGlitchBeholsterCheck(one, checks, "objectExists", "body material state readable",
            allRender || bodies.Count == 0, "renderer readable", allRender.ToString());
        if (host)
        {
            BossIntroGlitchBeholsterCheck(one, checks, "glitchMaterial", "native shader",
                needs ? allGlitchShader : !anyGlitchShader,
                needs ? "Glitch on all bodies" : "no Glitch on any body",
                BossIntroGlitchBeholsterShaderText(bodies));
            if (needs)
            {
                BossIntroGlitchBeholsterCheck(one, checks, "glitchMaterial", "override flag",
                    allOverride, "usesOverrideMaterial on all bodies", allOverride.ToString());
                BossIntroGlitchBeholsterCheck(one, checks, "glitchMaterial", "independent instances",
                    independent, "per-body material != prefab shared and != sibling",
                    "independent=" + independent + " prefabShared=" + prefabMaterial);
                BossIntroGlitchBeholsterCheck(one, checks, "glitchMaterial", "glitch dungeon flag",
                    dungeonGlitch, "IsGlitchDungeon true", dungeonGlitch.ToString());
            }
            else
            {
                BossIntroGlitchBeholsterCheck(one, checks, "glitchMaterial", "control stays native",
                    !anyGlitchShader && dungeonGlitch == bossIntroGlitchBeholsterOriginalGlitchDungeon,
                    "no Glitch and IsGlitchDungeon unchanged",
                    "glitch=" + anyGlitchShader + " flag=" + dungeonGlitch);
            }
            BossIntroGlitchBeholsterCheck(one, checks, "peersSync", "authority wire ids",
                wireIds, "every body registered", BossIntroGlitchBeholsterWireText(bodies));
        }
        else
        {
            BossIntroGlitchBeholsterCheck(one, checks, "peersSync", "replica wire ids",
                wireIds && bodies.Count == expected, "every replica registered",
                BossIntroGlitchBeholsterWireText(bodies));
            if (needs)
            {
                bool gap = false;
                for (int i = 0; i < bodies.Count; i++)
                    if (BossIntroGlitchBeholsterClientGapPending(one,
                        (bool)bodies[i]["usesOverrideMaterial"], (string)bodies[i]["shader"], dungeonGlitch))
                        gap = true;
                BossIntroGlitchBeholsterCheck(one, checks, "glitchMaterial",
                    "client material baseline recorded", bodies.Count == expected,
                    "replica body material state recorded", BossIntroGlitchBeholsterShaderText(bodies));
                if (gap) BossIntroGlitchBeholsterAddGap(one, bodies, dungeonGlitch);
            }
            else
            {
                BossIntroGlitchBeholsterCheck(one, checks, "glitchMaterial", "control stays native",
                    !anyGlitchShader && dungeonGlitch == bossIntroGlitchBeholsterOriginalGlitchDungeon,
                    "no Glitch and IsGlitchDungeon unchanged",
                    "glitch=" + anyGlitchShader + " flag=" + dungeonGlitch);
            }
        }
        BossIntroGlitchBeholsterCheck(one, checks, "screenVisible", "renderer visible",
            rendererAll, "every body renderer enabled in a frame", rendererAll.ToString());
        BossIntroGlitchBeholsterCheck(one, checks, "screenVisible", "body on screen",
            anyOnScreen, "a body in the camera viewport", anyOnScreen.ToString());
        BossIntroGlitchBeholsterCheck(one, checks, "screenVisible", "screenshot landed",
            captured, "non-empty PNG", captured.ToString());
        BossIntroGlitchBeholsterCheck(one, checks, "performance", "frame window sampled",
            frames >= 3, ">=3 frames", frames.ToString(CultureInfo.InvariantCulture));
        BossIntroGlitchBeholsterCheck(one, checks, "performance", "no sample drops",
            bossIntroGlitchBeholsterSampleDrops == 0, "0 drops",
            bossIntroGlitchBeholsterSampleDrops.ToString(CultureInfo.InvariantCulture));

        bossIntroGlitchBeholsterCaseRows.Add(ChancebulonObject(
            "case", one, "role", role, "expectedBodies", expected, "observedBodies", bodies.Count,
            "bodies", bodies, "isGlitchDungeon", dungeonGlitch, "prefabMaterialId", prefabMaterial,
            "frames", frames, "captured", captured,
            "roomName", bossIntroGlitchBeholsterRoom == null || bossIntroGlitchBeholsterRoom.area == null
                ? null : bossIntroGlitchBeholsterRoom.area.PrototypeRoomName));
        Log("GLITCHBEHOLSTER case=" + one + " role=" + role + " bodies="
            + bodies.Count.ToString(CultureInfo.InvariantCulture) + " shader="
            + BossIntroGlitchBeholsterShaderText(bodies) + " glitch=" + dungeonGlitch
            + " gap=" + (bossIntroGlitchBeholsterGaps.Count.ToString(CultureInfo.InvariantCulture)));
    }

    // ------------------------------------------------------------------ check / cell / group plumbing

    private void BossIntroGlitchBeholsterAddCell(List<Dictionary<string, object>> cells, string one,
        string key, string group, string expected, object observed, object equal, string note, string stage)
    {
        cells.Add(ChancebulonObject("case", one, "key", key, "group", group, "stage", stage,
            "expected", expected, "observed", observed, "equal", equal, "note", note));
    }

    private void BossIntroGlitchBeholsterCheck(string one, List<Dictionary<string, object>> checks,
        string group, string name, bool passed, string expected, string observed)
    {
        Dictionary<string, object> row = ChancebulonObject("case", one, "group", group, "name", name,
            "passed", passed, "expected", expected, "observed", observed);
        checks.Add(row);
        bossIntroGlitchBeholsterChecks.Add(row);
        BossIntroGlitchBeholsterGroup(group, passed, name + " [" + one + "]: " + observed);
    }

    private void BossIntroGlitchBeholsterGroup(string group, bool passed, string text)
    {
        if (bossIntroGlitchBeholsterGroups == null)
            bossIntroGlitchBeholsterGroups = new Dictionary<string, List<Dictionary<string, object>>>();
        List<Dictionary<string, object>> rows;
        if (!bossIntroGlitchBeholsterGroups.TryGetValue(group, out rows))
        {
            rows = new List<Dictionary<string, object>>();
            bossIntroGlitchBeholsterGroups[group] = rows;
        }
        rows.Add(ChancebulonObject("passed", passed, "text", text));
    }

    private Dictionary<string, object> BossIntroGlitchBeholsterGroupRow(string group)
    {
        List<Dictionary<string, object>> rows;
        if (bossIntroGlitchBeholsterGroups == null
            || !bossIntroGlitchBeholsterGroups.TryGetValue(group, out rows))
            rows = new List<Dictionary<string, object>>();
        bool passed = rows.Count > 0;
        foreach (Dictionary<string, object> row in rows) if (!(bool)row["passed"]) passed = false;
        foreach (Dictionary<string, object> item in bossIntroGlitchBeholsterUnobserved)
            if (String.Equals((string)item["group"], group, StringComparison.Ordinal)) passed = false;
        return ChancebulonObject("passed", passed, "checks", rows);
    }

    private void BossIntroGlitchBeholsterUnobserved(string one, string group, string required, string reason)
    {
        if (bossIntroGlitchBeholsterUnobserved == null)
            bossIntroGlitchBeholsterUnobserved = new List<Dictionary<string, object>>();
        bossIntroGlitchBeholsterUnobserved.Add(ChancebulonObject("case", one, "group", group,
            "required", required, "reason", reason));
        BossIntroGlitchBeholsterGroup(group, false, "UNOBSERVED " + required + ": " + reason);
        Log("GLITCHBEHOLSTER-UNOBSERVED case=" + one + " group=" + group + " " + required + ": " + reason);
    }

    private void BossIntroGlitchBeholsterAddGap(string one, List<Dictionary<string, object>> bodies,
        bool dungeonGlitch)
    {
        string shader = bodies.Count == 0 ? null : (string)bodies[0]["shader"];
        bool usesOverride = false;
        for (int i = 0; i < bodies.Count; i++) if ((bool)bodies[i]["usesOverrideMaterial"]) usesOverride = true;
        bossIntroGlitchBeholsterGaps.Add(ChancebulonObject(
            "id", BossIntroGlitchBeholsterGapId, "issue", BossIntroGlitchBeholsterIssue,
            "testId", BossIntroGlitchBeholsterTestId, "case", one,
            "cycle", bossIntroGlitchBeholsterCycle, "role", role,
            "criterion", "the client body carries the native Glitch shader, usesOverrideMaterial and IsGlitchDungeon",
            "source", BossIntroGlitchBeholsterGapSource,
            "observedShader", shader, "observedUsesOverrideMaterial", usesOverride,
            "observedIsGlitchDungeon", dungeonGlitch,
            "status", "UNCOVERED(product-gap:" + BossIntroGlitchBeholsterGapId + ")",
            "closureEligible", false));
        Log("GLITCHBEHOLSTER-GAP case=" + one + " shader=" + (shader == null ? "-" : shader)
            + " override=" + usesOverride + " flag=" + dungeonGlitch);
    }

    // ScreenCapture.CaptureScreenshot is asynchronous: the PNG lands on a later frame, so asking
    // File.Exists on the very next frame reported "screenshot landed = false" for all six receipts
    // while every PNG was in fact written (t1: A control/single/pair 388548/210894/397568 bytes).
    // Wait for a non-empty, stable file exactly like the #82 beholster driver does, and only then
    // judge. The wait is bounded; a capture that never lands still fails this check.
    private IEnumerator BossIntroGlitchBeholsterTryCapture(string one)
    {
        bool landed = false;
        string path = null;
        try
        {
            string dir = Path.Combine(Path.Combine(output, "captures"),
                "cycle-" + bossIntroGlitchBeholsterCycle.ToString(CultureInfo.InvariantCulture));
            Directory.CreateDirectory(dir);
            path = Path.Combine(dir, one + ".png");
            CaptureProbeScreenshot(path);
        }
        catch (Exception error)
        {
            Log("GLITCHBEHOLSTER capture error: " + error.Message);
            bossIntroGlitchBeholsterCaptures[one] = false;
            bossIntroGlitchBeholsterCaptureFailed++;
            yield break;
        }
        float until = Time.realtimeSinceStartup + 10f;
        long last = -1;
        while (Time.realtimeSinceStartup < until)
        {
            long bytes = -1;
            try { if (File.Exists(path)) bytes = new FileInfo(path).Length; }
            catch (Exception) { }
            if (bytes > 0 && bytes == last) { landed = true; break; }
            last = bytes;
            yield return null;
        }
        if (!landed)
        {
            long finalBytes = -1;
            try { if (File.Exists(path)) finalBytes = new FileInfo(path).Length; }
            catch (Exception) { }
            landed = finalBytes > 0;
        }
        Log("GLITCHBEHOLSTER-CAPTURE case=" + one + " role=" + role + " landed=" + landed
            + " path=" + path);
        bossIntroGlitchBeholsterCaptures[one] = landed;
        if (!landed) bossIntroGlitchBeholsterCaptureFailed++;
    }

    private int BossIntroGlitchBeholsterPrefabMaterialId()
    {
        if (bossIntroGlitchBeholsterPrefab == null || bossIntroGlitchBeholsterPrefab.sprite == null
            || bossIntroGlitchBeholsterPrefab.sprite.renderer == null) return 0;
        Material material = bossIntroGlitchBeholsterPrefab.sprite.renderer.sharedMaterial;
        return material == null ? 0 : material.GetInstanceID();
    }

    private static bool BossIntroGlitchBeholsterAllBool(List<Dictionary<string, object>> bodies, string field)
    {
        if (bodies.Count == 0) return false;
        foreach (Dictionary<string, object> body in bodies)
            if (!(bool)body[field]) return false;
        return true;
    }

    private static bool BossIntroGlitchBeholsterAllShader(List<Dictionary<string, object>> bodies, string name)
    {
        if (bodies.Count == 0) return false;
        foreach (Dictionary<string, object> body in bodies)
            if (!String.Equals((string)body["shader"], name, StringComparison.Ordinal)) return false;
        return true;
    }

    private static bool BossIntroGlitchBeholsterAnyShader(List<Dictionary<string, object>> bodies, string name)
    {
        foreach (Dictionary<string, object> body in bodies)
            if (String.Equals((string)body["shader"], name, StringComparison.Ordinal)) return true;
        return false;
    }

    private static int BossIntroGlitchBeholsterDistinctInstanceIds(List<Dictionary<string, object>> bodies)
    {
        List<int> ids = new List<int>();
        foreach (Dictionary<string, object> body in bodies)
        {
            int id = (int)body["instanceId"];
            if (!ids.Contains(id)) ids.Add(id);
        }
        return ids.Count;
    }

    private static int BossIntroGlitchBeholsterDistinctMaterialIds(List<Dictionary<string, object>> bodies)
    {
        List<int> ids = new List<int>();
        foreach (Dictionary<string, object> body in bodies)
        {
            int id = (int)body["materialInstanceId"];
            if (!ids.Contains(id)) ids.Add(id);
        }
        return ids.Count;
    }

    private static string BossIntroGlitchBeholsterShaderText(List<Dictionary<string, object>> bodies)
    {
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        foreach (Dictionary<string, object> body in bodies)
        {
            if (text.Length > 0) text.Append(',');
            text.Append(body["shader"] == null ? "-" : (string)body["shader"]);
        }
        return text.Length == 0 ? "-" : text.ToString();
    }

    private static string BossIntroGlitchBeholsterWireText(List<Dictionary<string, object>> bodies)
    {
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        foreach (Dictionary<string, object> body in bodies)
        {
            if (text.Length > 0) text.Append(',');
            text.Append(((int)body["wireId"]).ToString(CultureInfo.InvariantCulture));
        }
        return text.Length == 0 ? "-" : text.ToString();
    }

    private static string BossIntroGlitchBeholsterBossBarText(List<Dictionary<string, object>> bodies)
    {
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        foreach (Dictionary<string, object> body in bodies)
        {
            if (text.Length > 0) text.Append(',');
            text.Append(body["bossHealthBar"] == null ? "-" : (string)body["bossHealthBar"]);
        }
        return text.Length == 0 ? "-" : text.ToString();
    }

    private void BossIntroGlitchBeholsterSampleStats(string one, out int frames,
        out bool rendererAll, out bool anyOnScreen)
    {
        frames = 0; rendererAll = false; anyOnScreen = false;
        if (bossIntroGlitchBeholsterSamples == null) return;
        foreach (Dictionary<string, object> sample in bossIntroGlitchBeholsterSamples)
        {
            if (!String.Equals((string)sample["case"], one, StringComparison.Ordinal)) continue;
            frames++;
            List<Dictionary<string, object>> bodies =
                sample["bodies"] as List<Dictionary<string, object>>;
            if (bodies == null || bodies.Count == 0) continue;
            bool all = true, any = false;
            foreach (Dictionary<string, object> body in bodies)
            {
                if (!(bool)body["rendererEnabled"]) all = false;
                if ((bool)body["onScreen"]) any = true;
            }
            if (all) rendererAll = true;
            if (any) anyOnScreen = true;
        }
    }

    private int BossIntroGlitchBeholsterCaseSampleCount(string one)
    {
        int rows = 0;
        if (bossIntroGlitchBeholsterSamples == null) return 0;
        foreach (Dictionary<string, object> sample in bossIntroGlitchBeholsterSamples)
            if (String.Equals((string)sample["case"], one, StringComparison.Ordinal)) rows++;
        return rows;
    }

    private List<Dictionary<string, object>> BossIntroGlitchBeholsterGapsForCase(string one)
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (Dictionary<string, object> gap in bossIntroGlitchBeholsterGaps)
            if (String.Equals((string)gap["case"], one, StringComparison.Ordinal)) rows.Add(gap);
        return rows;
    }

    private bool BossIntroGlitchBeholsterAllChecks()
    {
        if (bossIntroGlitchBeholsterHarnessFailed) return false;
        if (bossIntroGlitchBeholsterUnobserved != null && bossIntroGlitchBeholsterUnobserved.Count > 0)
            return false;
        foreach (Dictionary<string, object> item in bossIntroGlitchBeholsterChecks)
            if (!(bool)item["passed"]) return false;
        return true;
    }

    private void BossIntroGlitchBeholsterValidate()
    {
        List<string> problems = new List<string>();
        if (bossIntroGlitchBeholsterHarnessFailed)
            problems.Add(bossIntroGlitchBeholsterHarnessReason == null ? "harness failure" : bossIntroGlitchBeholsterHarnessReason);
        if (bossIntroGlitchBeholsterUnobserved != null && bossIntroGlitchBeholsterUnobserved.Count > 0)
            problems.Add(bossIntroGlitchBeholsterUnobserved.Count.ToString(CultureInfo.InvariantCulture)
                + " required observation(s) were not captured");
        int selected = 0;
        foreach (string one in BossIntroGlitchBeholsterCaseOrder)
            if (BossIntroGlitchBeholsterCaseSelected(one)) selected++;
        if (bossIntroGlitchBeholsterCaseRows.Count != selected)
            problems.Add("the measured cases ran " + bossIntroGlitchBeholsterCaseRows.Count
                + " time(s), expected " + selected);
        if (bossIntroGlitchBeholsterSamples == null || bossIntroGlitchBeholsterSamples.Count == 0)
            problems.Add("no frame sample was captured inside the measured window");
        if (bossIntroGlitchBeholsterChecks.Count == 0)
            problems.Add("no check was recorded");
        bossIntroGlitchBeholsterValidated = problems.Count == 0;
        bossIntroGlitchBeholsterPassed = bossIntroGlitchBeholsterValidated
            && bossIntroGlitchBeholsterGaps.Count == 0 && BossIntroGlitchBeholsterAllChecks();
        if (!bossIntroGlitchBeholsterValidated && problems.Count > 0)
            Log("GLITCHBEHOLSTER-INVALID " + String.Join("; ", problems.ToArray()));
    }

    private string BossIntroGlitchBeholsterStatus()
    {
        if (bossIntroGlitchBeholsterHarnessFailed) return "FAIL_HARNESS";
        if (bossIntroGlitchBeholsterValidated && bossIntroGlitchBeholsterGaps.Count > 0
            && BossIntroGlitchBeholsterAllChecks()) return "NATIVE_OBSERVED_PRODUCT_GAP";
        if (bossIntroGlitchBeholsterPassed) return "NATIVE_OBSERVED_REVIEW_REQUIRED";
        return "FAIL_NATIVE";
    }

    // ------------------------------------------------------------------ evidence / receipts

    private void WriteBossIntroGlitchBeholsterEvidence()
    {
        try
        {
            Dictionary<string, object> groups = new Dictionary<string, object>();
            foreach (string group in BossIntroGlitchBeholsterGroupOrder)
                groups[group] = BossIntroGlitchBeholsterGroupRow(group);
            List<string> unobservedNames = new List<string>();
            foreach (Dictionary<string, object> item in bossIntroGlitchBeholsterUnobserved)
                unobservedNames.Add((string)item["group"] + ": " + (string)item["required"]);
            string[] argv = Environment.GetCommandLineArgs();
            Dictionary<string, object> evidence = ChancebulonObject(
                "schema", 1, "issue", BossIntroGlitchBeholsterIssue,
                "testId", BossIntroGlitchBeholsterTestId,
                "instanceId", projectileInstanceId,
                "validated", bossIntroGlitchBeholsterValidated,
                "passed", bossIntroGlitchBeholsterPassed,
                "harnessFailed", bossIntroGlitchBeholsterHarnessFailed,
                "harnessReason", bossIntroGlitchBeholsterHarnessReason,
                "status", BossIntroGlitchBeholsterStatus(),
                "measurement", bossIntroGlitchBeholsterMotion ? "Motion" : "Performance",
                "role", role, "runId", Path.GetFileName(output.TrimEnd(Path.DirectorySeparatorChar)),
                "argv", String.Join(" ", argv),
                "productSha256", Environment.GetEnvironmentVariable("ETGM_CANDIDATE_SHA") ?? "runner-report",
                "productPath", Environment.GetEnvironmentVariable("ETGM_CANDIDATE_PATH") ?? "runner-report",
                "cameraView", Arg("-etgm-camera-view"),
                "observationMode", Arg("-etgm-projectile-observation"),
                "entry", bossIntroGlitchBeholsterEntry,
                "enemyGuid", bossIntroGlitchBeholsterGuid,
                "bankScan", bossIntroGlitchBeholsterScan,
                "bankScanned", bossIntroGlitchBeholsterBankScanned,
                "bankMatches", bossIntroGlitchBeholsterBankMatches,
                "bankNoController", bossIntroGlitchBeholsterBankNoController,
                "bankNoHealth", bossIntroGlitchBeholsterBankNoHealth,
                "bankNotBoss", bossIntroGlitchBeholsterBankNotBoss,
                "bankNoSprite", bossIntroGlitchBeholsterBankNoSprite,
                "arena", ChancebulonObject(
                    "requested", instanceArenaRequested, "identityOk", instanceArenaIdentityOk,
                    "entrance", instanceArenaEntrance, "identity", instanceArenaIdentity,
                    "layoutHash", instanceArenaLayoutHash,
                    "roomIndex", instanceArenaRoomIndex, "prototypeIndex", instanceArenaPrototypeIndex),
                "cases", bossIntroGlitchBeholsterCaseRows,
                "conclusions", groups,
                "unobserved", bossIntroGlitchBeholsterUnobserved.Count > 0,
                "unobservedCount", bossIntroGlitchBeholsterUnobserved.Count,
                "unobservedItems", bossIntroGlitchBeholsterUnobserved,
                "checks", bossIntroGlitchBeholsterChecks,
                "uncovered", bossIntroGlitchBeholsterUncovered.Count > 0,
                "uncoveredCount", bossIntroGlitchBeholsterUncovered.Count,
                "uncoveredItems", bossIntroGlitchBeholsterUncovered,
                "productGaps", bossIntroGlitchBeholsterGaps,
                "productGapCount", bossIntroGlitchBeholsterGaps.Count,
                "samples", bossIntroGlitchBeholsterSamples,
                "sampleLimit", BossIntroGlitchBeholsterMaximumSamples,
                "sampleRows", bossIntroGlitchBeholsterSampleRows,
                "sampleDrops", bossIntroGlitchBeholsterSampleDrops,
                "window", ChancebulonObject("startSeconds", 0f,
                    "seconds", bossIntroGlitchBeholsterObservedSeconds,
                    "cycles", bossIntroGlitchBeholsterRepeats,
                    "cases", String.Join(",", bossIntroGlitchBeholsterCases)),
                "fixtureHealth", InstanceFixtureHealth,
                "fixtureHealthNoRefill", InstanceFixtureHealthNoRefill,
                "fixtureHealthArmed", fixtureHealthArmed,
                "fixtureHealthRestored", fixtureHealthRestored,
                "receipts", bossIntroGlitchBeholsterReceipts,
                "receiptProblem", bossIntroGlitchBeholsterReceiptProblem,
                "cleanup", ChancebulonObject(
                    "roomNameRestored", bossIntroGlitchBeholsterRoom == null
                        || bossIntroGlitchBeholsterRoom.area == null
                        || String.Equals(bossIntroGlitchBeholsterRoom.area.PrototypeRoomName,
                            bossIntroGlitchBeholsterOriginalRoomName, StringComparison.Ordinal),
                    "glitchDungeonRestored", GameManager.Instance == null
                        || GameManager.Instance.Dungeon == null
                        || GameManager.Instance.Dungeon.IsGlitchDungeon
                            == bossIntroGlitchBeholsterOriginalGlitchDungeon));
            fsData data;
            fsResult result = new fsSerializer().TrySerialize(evidence, out data);
            if (result.Failed)
                throw new InvalidDataException(
                    "Glitch Beholster evidence serialization failed: " + result.FormattedMessages);
            File.WriteAllText(Path.Combine(output, BossIntroGlitchBeholsterEvidenceFile()),
                fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
            Log("GLITCHBEHOLSTER-EVIDENCE cycle="
                + bossIntroGlitchBeholsterCycle.ToString(CultureInfo.InvariantCulture)
                + " status=" + BossIntroGlitchBeholsterStatus()
                + " validated=" + bossIntroGlitchBeholsterValidated
                + " gaps=" + bossIntroGlitchBeholsterGaps.Count.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception error)
        {
            InstanceFatal(false, "FAIL_HARNESS",
                "the glitch beholster evidence could not be written: " + error.Message);
        }
    }

    private void WriteBossIntroGlitchBeholsterReceipts(int cycle)
    {
        try
        {
            string dir = Path.Combine(Path.Combine(output, "receipts"),
                "cycle-" + cycle.ToString(CultureInfo.InvariantCulture));
            Directory.CreateDirectory(dir);
            string[] argv = Environment.GetCommandLineArgs();
            for (int i = 0; i < BossIntroGlitchBeholsterCaseOrder.Length; i++)
            {
                string one = BossIntroGlitchBeholsterCaseOrder[i];
                bool selected = BossIntroGlitchBeholsterCaseSelected(one);
                List<Dictionary<string, object>> cells;
                if (!bossIntroGlitchBeholsterCaseCells.TryGetValue(one, out cells))
                    cells = new List<Dictionary<string, object>>();
                List<Dictionary<string, object>> checks;
                if (!bossIntroGlitchBeholsterCaseChecks.TryGetValue(one, out checks))
                    checks = new List<Dictionary<string, object>>();
                List<Dictionary<string, object>> gaps = BossIntroGlitchBeholsterGapsForCase(one);
                bool allEqual = true;
                bool anyFalse = false;
                foreach (Dictionary<string, object> cell in cells)
                {
                    object equal = cell["equal"];
                    if (equal == null) continue;
                    if (!(bool)equal) { allEqual = false; anyFalse = true; }
                }
                string status;
                if (!selected) status = "SKIPPED(not-selected)";
                else if (bossIntroGlitchBeholsterHarnessFailed) status = "INVALID(harness)";
                else if (gaps.Count > 0 && !anyFalse) status = "NATIVE_OBSERVED_PRODUCT_GAP";
                else if (allEqual) status = "NATIVE_OBSERVED_REVIEW_REQUIRED";
                else status = "FAIL_NATIVE";
                List<string> uncovered = new List<string>(bossIntroGlitchBeholsterUncovered);
                Dictionary<string, object> receipt = ChancebulonObject(
                    "schema", 1, "issue", BossIntroGlitchBeholsterIssue,
                    "testId", BossIntroGlitchBeholsterTestId,
                    "instanceId", projectileInstanceId, "case", one, "cycle", cycle,
                    "repeatsPlanned", bossIntroGlitchBeholsterRepeats,
                    "casesRequested", String.Join(",", bossIntroGlitchBeholsterCases),
                    "casesArgument", bossIntroGlitchBeholsterCaseArgument,
                    "boss", bossIntroGlitchBeholsterBossArgument,
                    "selected", selected, "status", status, "role", role,
                    "runId", Path.GetFileName(output.TrimEnd(Path.DirectorySeparatorChar)),
                    "argv", String.Join(" ", argv),
                    "productSha256", Environment.GetEnvironmentVariable("ETGM_CANDIDATE_SHA") ?? "runner-report",
                    "productPath", Environment.GetEnvironmentVariable("ETGM_CANDIDATE_PATH") ?? "runner-report",
                    "cameraView", Arg("-etgm-camera-view"),
                    "observationMode", Arg("-etgm-projectile-observation"),
                    "window", ChancebulonObject("startSeconds", 0f,
                        "seconds", BossIntroGlitchBeholsterSampleSeconds,
                        "samples", BossIntroGlitchBeholsterCaseSampleCount(one),
                        "drops", bossIntroGlitchBeholsterSampleDrops),
                    "fixtureHealth", InstanceFixtureHealth,
                    "fixtureHealthNoRefill", InstanceFixtureHealthNoRefill,
                    "fixtureHealthArmed", fixtureHealthArmed,
                    "fixtureHealthRestored", fixtureHealthRestored,
                    "inputRestored", !GameManager.IsBossIntro,
                    "externalMonitoring", "none",
                    "roomName", bossIntroGlitchBeholsterRoom == null
                        || bossIntroGlitchBeholsterRoom.area == null
                        ? null : bossIntroGlitchBeholsterRoom.area.PrototypeRoomName,
                    "drops", ChancebulonObject("samples", bossIntroGlitchBeholsterSampleDrops,
                        "captures", bossIntroGlitchBeholsterCaptureFailed),
                    "cells", cells, "checks", checks, "uncovered", uncovered,
                    "productGaps", gaps, "receiptProblem", bossIntroGlitchBeholsterReceiptProblem);
                fsData data;
                fsResult result = new fsSerializer().TrySerialize(receipt, out data);
                if (result.Failed)
                    throw new InvalidDataException("Glitch Beholster receipt " + one
                        + " serialization failed: " + result.FormattedMessages);
                File.WriteAllText(Path.Combine(dir, one + ".json"),
                    fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
                bossIntroGlitchBeholsterReceipts++;
                Log("GLITCHBEHOLSTER-RECEIPT cycle=" + cycle.ToString(CultureInfo.InvariantCulture)
                    + " case=" + one + " status=" + status
                    + " cells=" + cells.Count.ToString(CultureInfo.InvariantCulture));
            }
        }
        catch (Exception error)
        {
            bossIntroGlitchBeholsterReceiptProblem = error.ToString();
            InstanceFatal(false, "FAIL_HARNESS",
                "the glitch beholster receipts could not be written: " + error.Message);
        }
    }
}
