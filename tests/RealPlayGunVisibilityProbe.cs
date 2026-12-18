// #268 P0（观察器 + test-only 确定性 driver）/ lane #269-A1：本地玩家自己的 CurrentGun 战斗中不可见。
//
// 重建版说明：15:29 的 observer-only 版本（44,948B，sha256 0A7B7ED4…）在 worktree 迁移后的
// 重写中被删除，且编译门 inputs 副本已按清理规则删除，无法逐字节恢复。本文件按同一设计重建，
// 并加入 sisyphus/plan 已批的 test-only driver（E-1）与 RF-7 renderer 权威字段；observer 的
// 采样字段/判据语义保持兼容（列有新增，见 GunVisSampleColumns）。
//
// 只读 observer + 测试专用 driver（产品 0 行、wire 0 字节）。默认零行为/零文件：
//   observer 仅 ETGM_GUN_VIS_PROBE=1 时安装；
//   driver   仅 ETGM_GUN_VIS_DRIVE=1 且 ETGM_GUN_VIS_SCENARIO=A|B 时启用（C 不驱动）。
//
// 入口仍是 tests/run_real_play_probe.ps1（RealPlayProbe Awake +1 行、LateUpdate +1 行），
// 不改 runner 的 launch 语义。判别目标（build/lane-269-a1/probe-spec.md §7 v1.2）：
//   R1 = 原生 PlayerController.m_hideGunRenderers（OverridableBool）残留 override（dodgeroll/
//        postdodgeroll/death/isVisible/道具键…）—— 本文件同帧落盘 base/value/全部 override key；
//   R2 = renderer.enabled=true 但对象/变换/资源层不可见 —— meshRendererEnabled(权威)/spriteRendererEnabled/
//        meshEqSprite/activeSelf/activeInHierarchy/父链/sprite/Collection/sortingOrder；
//   R3 = 本地实际处于 downed / settlement / ghost 抑制态 —— player.IsGhost + mod localDowned/
//        localLifePhase/settlementPending。
//
// RF-7 renderer 权威：meshRendererEnabled = CurrentGun.GetComponent<MeshRenderer>().enabled（判据权威，
// 等同原生 Gun.m_meshRenderer 使用的组件），spriteRendererEnabled = GetSprite().renderer.enabled（旁证），
// meshEqSprite = ReferenceEquals(两者)；hasGun/forceNoGun/noGunReason 分支独立落盘，不用 renderer 字段判 R1/R2。
//
// RF-2 确定性 driver（test-only，sisyphus 已批 tests/ only）：只在 probe 内反射调用产品自身 seam，
// 不直接写产品字段：
//   倒地 = HealthHaver.ForceSetCurrentHealth(0f) → 反射 ApplyLocalDowning(PrimaryPlayer,true)
//          （Lifecycle.cs:500-514，走真实 ForceStopDodgeRoll/ToggleGunRenderers(false,etgm-down)/death_coop）；
//   救起 = 反射读 ProtectCoopPlayer 保存的 coopSavedPreventDamage/coopSavedCollisions/coopSavedColor，
//          调 RestoreCoopPlayerNative(..., ownsSnapshot:false)（Lifecycle.cs:633-682，真实恢复 renderer/
//          hand/input 的路径），随后调产品自身 RestoreCoopPlayer(true) 完成 localDowned=false 的状态机
//          收尾（不依赖 2 进程救援握手；两者都是产品 seam，driver 不写任何产品字段）。
//   A 场景：等 IsDodgeRolling==true 且 hideGunValue==true 且 HasOverride("dodgeroll")（arm 闸门，
//          记录 dodgeAnimation 是否为空）→ 立即倒地 → N 帧（ETGM_GUN_VIS_DOWN_FRAMES，默认30）后救起
//          → 采 >=600 帧；armOk==false ⇒ A INVALID（不当 R1 证伪）。
//   B 场景：不 dodge，直接倒地→救起，其余同 A。
//   driver 每次动作写 edges.tsv（kind=driver-arm/driver-down/driver-revive/driver-invalid/
//   driver-complete，detail 带 armOk/driveFail/phase/keys/localDowned）；失败 ⇒ 场景 INVALID。
//   安全阀（防两进程同时倒地触发全灭结算）：ETGM_GUN_VIS_DRIVE_SIDE=A|B|both（默认 A=host，按本夹具既有
//   role 约定）；未匹配侧零行为。要采 client 端证据用 side=B 另 run，不在同一 run 双端驱动。
//
// 输出（默认 <output>/，或 ETGM_GUN_VIS_DIR 且有 <role>- 前缀）：
//   gun-vis-samples.tsv / gun-vis-edges.tsv / gun-vis-summary.json / gun-vis-receipt.md
// 环境变量：
//   ETGM_GUN_VIS_PROBE=1        总开关；
//   ETGM_GUN_VIS_STRIDE=1       samples 行采样步长 1..30（edges 仍逐帧）；
//   ETGM_GUN_VIS_MAX_ROWS       samples 行上限（默认 400000）；
//   ETGM_GUN_VIS_SECONDS        observer 窗口上限秒（默认 600）；
//   ETGM_GUN_VIS_SCENARIO       C/A/B（driver 只认 A/B；observer 一律用该标签）；
//   ETGM_GUN_VIS_DIR            证据目录（默认 = 本进程 output）；设了则文件名带 <role>- 前缀；
//   ETGM_GUN_VIS_DRIVE=1        driver 总开关（默认关）；
//   ETGM_GUN_VIS_DRIVE_SIDE     A|B|both（默认 A）；
//   ETGM_GUN_VIS_DOWN_FRAMES    倒地→救起等待帧（默认 30，范围 5..600）；
//   ETGM_GUN_VIS_OBSERVE_FRAMES 救起后观察帧（默认 600，范围 60..3600）。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const int GunVisStrideDefault = 1;
    private const int GunVisMaxRowsDefault = 400000;
    private const float GunVisMaxSecondsDefault = 600f;
    private const float GunVisFlushSeconds = 1f;
    private const int GunVisParentDepth = 8;
    private const int GunVisNameLength = 28;
    private const int GunVisDriveDownFramesDefault = 30;
    private const int GunVisDriveObserveFramesDefault = 600;
    private const float GunVisDriveSceneTimeoutSeconds = 240f;

    private static readonly string[] GunVisSampleColumns = {
        "role","frame","seconds","scenario","stride",
        "playerMissing","hasGun","forceNoGun","noGunReason","gunNull","pickupId","currGunId","gunName",
        "gunActiveSelf","gunActiveInHierarchy","spritePresent",
        "meshRendererEnabled","spriteRendererEnabled","meshEqSprite","rendererIsVisible",
        "spriteId","collection","localX","localY","worldX","worldY","sortingOrder","parentChain","clip",
        "hideGunBase","hideGunValue","hideGunOverrides",
        "hideHandBase","hideHandValue","hideHandOverrides","postDodgeTimer","queuedAnimation",
        "isGhost","isDodging","isFalling","playerVisible","inventoryGunId",
        "primaryHandOff","primaryHandRenderer","secondaryGunId","secondaryRenderer",
        "health","isDead","modLocalDowned","modLifePhase","modSettlementPending",
        "loading","foyer","levelOverride","ammo","clipShots",
        "driveState","driveArmOk","driveSide","driveRevived",
        "rollState","inputOverridden","inputState"
    };

    private StreamWriter gunVisSamples, gunVisEdges;
    private StringBuilder gunVisSampleLine, gunVisEdgeLine;
    private string gunVisDir, gunVisError, gunVisScenarioEnv, gunVisRole, gunVisProductHash;
    private bool gunVisInstalled, gunVisStopped;
    private int gunVisRows, gunVisEdgeRows, gunVisStride, gunVisMaxRows, gunVisPlayerMissingRows;
    private int gunVisCombatRows, gunVisNoGunRows, gunVisForceNoGunRows;
    private int gunVisHiddenRows, gunVisHiddenLifecycle, gunVisHiddenWithOverrides;
    private int gunVisHiddenRendererOff, gunVisHiddenInactive, gunVisHiddenSpriteBranch;
    private long gunVisFirstHiddenFrame = -1;
    private float gunVisFirstHiddenSeconds = -1f;
    private string gunVisFirstHiddenScenario = "", gunVisFirstHiddenKeys = "", gunVisFirstHiddenDetail = "";
    private float gunVisStart = -1f, gunVisEnd = -1f, gunVisLastFlush, gunVisMaxSeconds;
    private bool gunVisPrevValid, gunVisSeenDodge, gunVisSeenDown, gunVisSeenRevive;
    private string gunVisPrevGunKey = "", gunVisPrevOverrideText = "";
    private bool gunVisPrevRenderer, gunVisPrevActive, gunVisPrevNullGun;
    private bool gunVisPrevDodging, gunVisPrevGhost, gunVisPrevDowned, gunVisPrevSettlement;
    private float gunVisPrevHealth = -1f;
    private readonly HashSet<string> gunVisOverrideKeys = new HashSet<string>();
    private readonly HashSet<string> gunVisHiddenScenarios = new HashSet<string>();
    private readonly List<string> gunVisHiddenKeyList = new List<string>();

    // 反射只解析一次：缺失即 BLOCKED/INVALID 落盘，不换私有绕法强改。
    private FieldInfo gunVisHideGunField, gunVisHideHandField, gunVisPostDodgeField, gunVisQueuedField;
    private FieldInfo gunVisPlayerVisibleField, gunVisOverridesField, gunVisOverrideKeyField;
    private PropertyInfo gunVisModDownedProperty, gunVisModLifePhaseProperty, gunVisModSettlementProperty;

    // ── test-only driver（RF-2）──────────────────────────────────────────────
    private bool gunVisDriveRequested, gunVisDriveReady, gunVisDriveRoleMatch;
    private string gunVisDriveScenario = "", gunVisDriveSide = "A", gunVisDriveFail = "", gunVisDriveError = "";
    private int gunVisDriveState; // 0 idle 1 wait-arm 2 down-pending 3 downed-wait 4 observe 5 invalid 6 done 7 disabled
    private int gunVisDriveDownFrames = GunVisDriveDownFramesDefault;
    private int gunVisDriveObserveFrames = GunVisDriveObserveFramesDefault;
    private int gunVisDriveDownWaited, gunVisDriveObserved;
    private long gunVisDriveArmFrame = -1, gunVisDriveDownFrame = -1, gunVisDriveReviveFrame = -1;
    private float gunVisDriveStart = -1f, gunVisDriveArmSeconds = -1f, gunVisDriveDownSeconds = -1f, gunVisDriveReviveSeconds = -1f;
    private bool gunVisDriveArmOk, gunVisDriveDodgeAnimationEmpty, gunVisDriveDownApplied, gunVisDriveReviveApplied;
    private bool gunVisDriveLocalDownedAfterRevive;
    private string gunVisDriveKeysAfterDown = "", gunVisDriveKeysAfterRevive = "";
    private string gunVisDrivePhaseAfterDown = "", gunVisDrivePhaseAfterRevive = "";
    private MethodInfo gunVisDriveDownMethod, gunVisDriveRestoreNativeMethod, gunVisDriveRestoreWrapperMethod;
    private PropertyInfo gunVisDriveSavedPreventDamageProperty, gunVisDriveSavedCollisionsProperty, gunVisDriveSavedColorProperty;

    private static readonly string[] GunVisDriveStateNames = {
        "idle","wait-arm","down-pending","downed-wait","observe","invalid","done","disabled"
    };

    private void InstallGunVisibilityProbe()
    {
        if (Environment.GetEnvironmentVariable("ETGM_GUN_VIS_PROBE") != "1") return;
        try
        {
            gunVisStride = GunVisIntEnv("ETGM_GUN_VIS_STRIDE", GunVisStrideDefault, 1, 30);
            gunVisMaxRows = GunVisIntEnv("ETGM_GUN_VIS_MAX_ROWS", GunVisMaxRowsDefault, 100, 4000000);
            gunVisMaxSeconds = GunVisFloatEnv("ETGM_GUN_VIS_SECONDS", GunVisMaxSecondsDefault, 10f, 7200f);
            gunVisScenarioEnv = Environment.GetEnvironmentVariable("ETGM_GUN_VIS_SCENARIO");
            if (gunVisScenarioEnv == null) gunVisScenarioEnv = "";
            gunVisScenarioEnv = gunVisScenarioEnv.Trim().ToUpperInvariant();
            gunVisRole = string.IsNullOrEmpty(role) ? "?" : role.Trim().ToUpperInvariant();
            gunVisHideGunField = GunVisRequired(typeof(PlayerController), "m_hideGunRenderers");
            gunVisHideHandField = GunVisRequired(typeof(PlayerController), "m_hideHandRenderers");
            gunVisPostDodgeField = GunVisOptional(typeof(PlayerController), "m_postDodgeRollGunTimer");
            gunVisQueuedField = GunVisOptional(typeof(PlayerController), "m_handlingQueuedAnimation");
            gunVisPlayerVisibleField = GunVisOptional(typeof(PlayerController), "m_isVisible");
            gunVisOverridesField = GunVisRequired(typeof(OverridableBool), "m_overrides");
            gunVisOverrideKeyField = GunVisRequired(GunVisOverrideEntryType(), "key");
            gunVisModDownedProperty = AccessTools.Property(typeof(EtgMultiplayerPlugin), "localDowned");
            gunVisModLifePhaseProperty = AccessTools.Property(typeof(EtgMultiplayerPlugin), "localLifePhase");
            gunVisModSettlementProperty = AccessTools.Property(typeof(EtgMultiplayerPlugin), "settlementPending");
            string overrideDir = Environment.GetEnvironmentVariable("ETGM_GUN_VIS_DIR");
            bool sharedDir = !string.IsNullOrEmpty(overrideDir);
            gunVisDir = sharedDir ? overrideDir : output;
            if (!Directory.Exists(gunVisDir)) Directory.CreateDirectory(gunVisDir);
            string prefix = sharedDir ? (gunVisRole + "-") : "";
            string samplesPath = Path.Combine(gunVisDir, prefix + "gun-vis-samples.tsv");
            string edgesPath = Path.Combine(gunVisDir, prefix + "gun-vis-edges.tsv");
            gunVisSamples = new StreamWriter(samplesPath, false, new UTF8Encoding(false), 32768);
            gunVisEdges = new StreamWriter(edgesPath, false, new UTF8Encoding(false), 8192);
            gunVisSamples.WriteLine(string.Join("	", GunVisSampleColumns));
            gunVisEdges.WriteLine("role	frame	seconds	scenario	kind	detail	meshRendererEnabled	activeInHierarchy	hideGunOverrides	pickupId	isGhost	downed	settlement	health");
            gunVisSampleLine = new StringBuilder(768);
            gunVisEdgeLine = new StringBuilder(384);
            gunVisProductHash = GunVisSha256(GunVisProductPath());
            gunVisStart = Time.realtimeSinceStartup;
            gunVisLastFlush = gunVisStart;
            gunVisInstalled = true;
            AppDomain.CurrentDomain.ProcessExit += delegate { CloseGunVisibilityProbe("process-exit"); };
            GunVisInstallDriver();
            Log("GUN-VIS enabled role=" + gunVisRole + " stride=" + gunVisStride + " maxRows=" + gunVisMaxRows
                + " seconds=" + gunVisMaxSeconds.ToString("F0", CultureInfo.InvariantCulture)
                + " scenario=" + (gunVisScenarioEnv.Length == 0 ? "auto" : gunVisScenarioEnv)
                + " drive=" + (gunVisDriveRequested ? (gunVisDriveReady ? gunVisDriveSide : "invalid") : "off")
                + " dir=" + gunVisDir + " product=" + gunVisProductHash);
            if (gunVisDriveRequested) Log("GUN-VIS driver requested scenario=" + gunVisDriveScenario
                + " side=" + gunVisDriveSide + " role=" + gunVisRole + " roleMatch=" + (gunVisDriveRoleMatch ? 1 : 0)
                + " reflectOk=" + (gunVisDriveReady ? 1 : 0) + (gunVisDriveError.Length > 0 ? " error=" + gunVisDriveError : ""));
        }
        catch (Exception error)
        {
            gunVisError = error.ToString();
            gunVisStopped = true;
            try
            {
                File.WriteAllText(Path.Combine(output, "gun-vis-error.txt"),
                    "BLOCKED gun visibility observer: " + gunVisError + Environment.NewLine);
            }
            catch (Exception) { }
            Log("GUN-VIS BLOCKED " + error);
        }
    }

    private static Type GunVisOverrideEntryType()
    {
        Type nested = typeof(OverridableBool).GetNestedType("OverrideData", BindingFlags.NonPublic);
        if (nested == null) throw new MissingMemberException(typeof(OverridableBool).FullName, "OverrideData");
        return nested;
    }

    private static FieldInfo GunVisRequired(Type type, string name)
    {
        FieldInfo field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (field == null) throw new MissingFieldException(type.FullName, name);
        return field;
    }

    private static FieldInfo GunVisOptional(Type type, string name)
    {
        return type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    }

    private static int GunVisIntEnv(string name, int fallback, int min, int max)
    {
        string text = Environment.GetEnvironmentVariable(name);
        int value;
        if (string.IsNullOrEmpty(text)) return fallback;
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)) return fallback;
        if (value < min) return min;
        if (value > max) return max;
        return value;
    }

    private static float GunVisFloatEnv(string name, float fallback, float min, float max)
    {
        string text = Environment.GetEnvironmentVariable(name);
        float value;
        if (string.IsNullOrEmpty(text)) return fallback;
        if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return fallback;
        if (value < min) return min;
        if (value > max) return max;
        return value;
    }

    private string GunVisProductPath()
    {
        return Path.Combine(Path.Combine(Path.Combine(output, "BepInEx"), "plugins"), "EtgMultiplayerMod.dll");
    }

    private static string GunVisSha256(string path)
    {
        try
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return "missing";
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
            {
                byte[] digest = sha.ComputeHash(stream);
                StringBuilder text = new StringBuilder(64);
                for (int i = 0; i < digest.Length; i++) text.Append(digest[i].ToString("x2", CultureInfo.InvariantCulture));
                return text.ToString();
            }
        }
        catch (Exception) { return "unreadable"; }
    }

    private void GunVisibilityObserveFrame()
    {
        if (!gunVisInstalled || gunVisStopped) return;
        try { GunVisibilityObserveFrameCore(); }
        catch (Exception error)
        {
            gunVisError = error.ToString();
            CloseGunVisibilityProbe("error");
            Log("GUN-VIS frame failure " + error);
        }
    }

    private void GunVisibilityObserveFrameCore()
    {
        float now = Time.realtimeSinceStartup;
        if (now - gunVisStart >= gunVisMaxSeconds) { CloseGunVisibilityProbe("seconds"); return; }
        if (gunVisRows >= gunVisMaxRows) { CloseGunVisibilityProbe("rows"); return; }
        gunVisEnd = now;
        GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
        PlayerController player = gm != null ? gm.PrimaryPlayer : null;
        bool frameSampled = (Time.frameCount % gunVisStride) == 0;
        if (player == null)
        {
            if (frameSampled) GunVisibilityWriteMissingRow(gm, now);
            GunVisibilityFlush(now);
            return;
        }
        Gun currentGun = null;
        try { currentGun = player.CurrentGun; } catch (Exception) { currentGun = null; }
        bool hasGun = currentGun != null;
        bool forceNoGun = false;
        try { forceNoGun = player.inventory != null && player.inventory.ForceNoGun; } catch (Exception) { forceNoGun = false; }
        Gun inventoryGun = null;
        OverridableBool hideGun = null, hideHand = null;
        try { hideGun = gunVisHideGunField.GetValue(player) as OverridableBool; } catch (Exception) { hideGun = null; }
        try { hideHand = gunVisHideHandField.GetValue(player) as OverridableBool; } catch (Exception) { hideHand = null; }
        string gunOverrides = GunVisibilityOverrides(hideGun);
        bool hideGunValue = hideGun != null && hideGun.Value;
        string noGunReason;
        if (hasGun) noGunReason = "none";
        else if (forceNoGun) noGunReason = "forceNoGun";
        else if (player.inventory != null) noGunReason = "current-gun-null";
        else noGunReason = "no-inventory";
        int currGunId = -1;
        string gunName = "", gunKey = "";
        bool activeSelf = false, activeInHierarchy = false;
        bool spritePresent = false, meshRendererEnabled = false, spriteRendererEnabled = false, meshEqSprite = false;
        bool rendererIsVisible = false;
        int spriteId = -1, sortingOrder = 0, ammo = -1, clipShots = -1;
        string collection = "", parentChain = "", clip = "";
        float localX = 0f, localY = 0f, worldX = 0f, worldY = 0f;
        if (hasGun)
        {
            currGunId = currentGun.PickupObjectId;
            gunName = currentGun.name;
            gunKey = currGunId.ToString(CultureInfo.InvariantCulture) + ":" + gunName;
            GameObject go = currentGun.gameObject;
            activeSelf = go.activeSelf;
            activeInHierarchy = go.activeInHierarchy;
            parentChain = GunVisibilityParentChain(go.transform);
            try { ammo = currentGun.CurrentAmmo; } catch (Exception) { ammo = -1; }
            try { clipShots = currentGun.ClipShotsRemaining; } catch (Exception) { clipShots = -1; }
            MeshRenderer meshRenderer = null;
            try { meshRenderer = currentGun.GetComponent<MeshRenderer>(); } catch (Exception) { meshRenderer = null; }
            meshRendererEnabled = meshRenderer != null && meshRenderer.enabled;
            tk2dBaseSprite sprite = null;
            try { sprite = currentGun.GetSprite(); } catch (Exception) { sprite = null; }
            Renderer spriteRenderer = null;
            if (sprite != null)
            {
                spritePresent = true;
                spriteId = sprite.spriteId;
                try { collection = sprite.Collection != null ? sprite.Collection.name : ""; } catch (Exception) { collection = ""; }
                spriteRenderer = sprite.renderer;
                if (spriteRenderer != null)
                {
                    spriteRendererEnabled = spriteRenderer.enabled;
                    rendererIsVisible = spriteRenderer.isVisible;
                    sortingOrder = spriteRenderer.sortingOrder;
                }
                Vector3 local = sprite.transform.localPosition;
                Vector3 world = sprite.transform.position;
                localX = local.x; localY = local.y; worldX = world.x; worldY = world.y;
            }
            meshEqSprite = ReferenceEquals(meshRenderer, spriteRenderer);
            try
            {
                tk2dSpriteAnimator animator = currentGun.spriteAnimator;
                clip = animator != null && animator.CurrentClip != null ? animator.CurrentClip.name : "";
            }
            catch (Exception) { clip = ""; }
        }
        else if (frameSampled)
        {
            gunVisNoGunRows++;
            if (forceNoGun) gunVisForceNoGunRows++;
        }
        string hideGunBase = hideGun == null ? "missing" : (hideGun.BaseValue ? "1" : "0");
        string hideGunValueText = hideGun == null ? "missing" : (hideGun.Value ? "1" : "0");
        string hideHandBase = hideHand == null ? "missing" : (hideHand.BaseValue ? "1" : "0");
        string hideHandValue = hideHand == null ? "missing" : (hideHand.Value ? "1" : "0");
        string handOverrides = GunVisibilityOverrides(hideHand);
        float postDodge = -1f;
        bool queuedAnimation = false, playerVisible = true;
        if (gunVisPostDodgeField != null)
        {
            try { postDodge = (float)gunVisPostDodgeField.GetValue(player); } catch (Exception) { postDodge = -1f; }
        }
        if (gunVisQueuedField != null)
        {
            try { queuedAnimation = (bool)gunVisQueuedField.GetValue(player); } catch (Exception) { queuedAnimation = false; }
        }
        if (gunVisPlayerVisibleField != null)
        {
            try { playerVisible = (bool)gunVisPlayerVisibleField.GetValue(player); } catch (Exception) { playerVisible = true; }
        }
        float health = -1f;
        bool isDead = false;
        HealthHaver healthHaver = null;
        try { healthHaver = player.healthHaver; } catch (Exception) { healthHaver = null; }
        if (healthHaver != null)
        {
            try { health = healthHaver.GetCurrentHealth(); } catch (Exception) { health = -1f; }
            try { isDead = healthHaver.IsDead; } catch (Exception) { isDead = false; }
        }
        bool isGhost = false, isDodging = false, isFalling = false;
        try { isGhost = player.IsGhost; } catch (Exception) { isGhost = false; }
        try { isDodging = player.IsDodgeRolling; } catch (Exception) { isDodging = false; }
        try { isFalling = player.IsFalling; } catch (Exception) { isFalling = false; }
        // #268 F1b 诊断列（tests-only）：区分 guard 早退原因——AdditionalDelay/None 的 roll state、
        // 输入接管 override、原生 CurrentInputState。均为只读反射/属性读取，异常回落 -1/0。
        int rollState = -1, inputState = -1;
        bool inputOverridden = false;
        try { rollState = (int)player.CurrentRollState; } catch (Exception) { rollState = -1; }
        try { inputOverridden = player.IsInputOverridden; } catch (Exception) { inputOverridden = false; }
        try { inputState = (int)player.CurrentInputState; } catch (Exception) { inputState = -1; }
        bool primaryHandOff = false, primaryHandRenderer = false;
        if (player.primaryHand != null)
        {
            try { primaryHandOff = player.primaryHand.ForceRenderersOff; } catch (Exception) { primaryHandOff = false; }
            try
            {
                tk2dBaseSprite handSprite = player.primaryHand.sprite;
                primaryHandRenderer = handSprite != null && handSprite.renderer != null && handSprite.renderer.enabled;
            }
            catch (Exception) { primaryHandRenderer = false; }
        }
        Gun secondary = null;
        try { secondary = player.CurrentSecondaryGun; } catch (Exception) { secondary = null; }
        bool secondaryRenderer = false;
        if (secondary != null)
        {
            try
            {
                tk2dBaseSprite secondarySprite = secondary.GetSprite();
                secondaryRenderer = secondarySprite != null && secondarySprite.renderer != null && secondarySprite.renderer.enabled;
            }
            catch (Exception) { secondaryRenderer = false; }
        }
        bool modDowned = GunVisModDowned();
        bool modSettlement = GunVisModSettlement();
        byte modLifePhase = GunVisModLifePhase();
        bool loading = gm != null && gm.IsLoadingLevel;
        bool foyer = gm != null && gm.IsFoyer;
        string levelOverride = gm == null ? "missing" : gm.CurrentLevelOverrideState.ToString();
        bool noGunBranch = !hasGun || forceNoGun;
        bool hidden = !noGunBranch && (!meshRendererEnabled || !activeInHierarchy);
        string scenario = GunVisibilityScenario(isDodging, isGhost, modDowned, modSettlement);
        if (frameSampled && !noGunBranch) gunVisCombatRows++;
        if (hidden)
        {
            gunVisHiddenRows++;
            gunVisHiddenScenarios.Add(scenario);
            if (isGhost || modDowned || modSettlement) gunVisHiddenLifecycle++;
            else if (gunOverrides != "none" && gunOverrides != "missing" && gunOverrides != "read-error") gunVisHiddenWithOverrides++;
            else if (!meshRendererEnabled) gunVisHiddenRendererOff++;
            else if (!activeInHierarchy) gunVisHiddenInactive++;
            else gunVisHiddenSpriteBranch++;
            GunVisibilityRememberOverrides(gunOverrides);
            if (gunVisFirstHiddenFrame < 0)
            {
                gunVisFirstHiddenFrame = Time.frameCount;
                gunVisFirstHiddenSeconds = now - gunVisStart;
                gunVisFirstHiddenScenario = scenario;
                gunVisFirstHiddenKeys = gunOverrides;
                gunVisFirstHiddenDetail = "currGunId=" + currGunId + " gun=" + gunName
                    + " activeSelf=" + activeSelf + " activeInHierarchy=" + activeInHierarchy
                    + " meshRendererEnabled=" + meshRendererEnabled + " spriteRendererEnabled=" + spriteRendererEnabled
                    + " meshEqSprite=" + meshEqSprite + " rendererIsVisible=" + rendererIsVisible
                    + " spritePresent=" + spritePresent + " forceNoGun=" + forceNoGun
                    + " isGhost=" + isGhost + " downed=" + modDowned + " settlement=" + modSettlement
                    + " parent=" + parentChain;
                Log("GUN-VIS first-hidden frame=" + Time.frameCount + " scenario=" + scenario
                    + " overrides=" + gunOverrides + " " + gunVisFirstHiddenDetail);
            }
        }
        if (frameSampled)
        {
            gunVisSampleLine.Length = 0;
            GunVisibilityAppend(gunVisSampleLine, gunVisRole);
            GunVisibilityAppend(gunVisSampleLine, Time.frameCount.ToString(CultureInfo.InvariantCulture));
            GunVisibilityAppend(gunVisSampleLine, (now - gunVisStart).ToString("F3", CultureInfo.InvariantCulture));
            GunVisibilityAppend(gunVisSampleLine, scenario);
            GunVisibilityAppend(gunVisSampleLine, gunVisStride.ToString(CultureInfo.InvariantCulture));
            GunVisibilityAppend(gunVisSampleLine, "0");
            GunVisibilityAppend(gunVisSampleLine, hasGun ? "1" : "0");
            GunVisibilityAppend(gunVisSampleLine, forceNoGun ? "1" : "0");
            GunVisibilityAppend(gunVisSampleLine, noGunReason);
            GunVisibilityAppend(gunVisSampleLine, hasGun ? "0" : "1");
            GunVisibilityAppend(gunVisSampleLine, currGunId.ToString(CultureInfo.InvariantCulture));
            GunVisibilityAppend(gunVisSampleLine, currGunId.ToString(CultureInfo.InvariantCulture));
            GunVisibilityAppend(gunVisSampleLine, gunName);
            GunVisibilityAppend(gunVisSampleLine, activeSelf ? "1" : "0");
            GunVisibilityAppend(gunVisSampleLine, activeInHierarchy ? "1" : "0");
            GunVisibilityAppend(gunVisSampleLine, spritePresent ? "1" : "0");
            GunVisibilityAppend(gunVisSampleLine, meshRendererEnabled ? "1" : "0");
            GunVisibilityAppend(gunVisSampleLine, spriteRendererEnabled ? "1" : "0");
            GunVisibilityAppend(gunVisSampleLine, meshEqSprite ? "1" : "0");
            GunVisibilityAppend(gunVisSampleLine, rendererIsVisible ? "1" : "0");
            GunVisibilityAppend(gunVisSampleLine, spriteId.ToString(CultureInfo.InvariantCulture));
            GunVisibilityAppend(gunVisSampleLine, collection);
            GunVisibilityAppend(gunVisSampleLine, localX.ToString("F3", CultureInfo.InvariantCulture));
            GunVisibilityAppend(gunVisSampleLine, localY.ToString("F3", CultureInfo.InvariantCulture));
            GunVisibilityAppend(gunVisSampleLine, worldX.ToString("F3", CultureInfo.InvariantCulture));
            GunVisibilityAppend(gunVisSampleLine, worldY.ToString("F3", CultureInfo.InvariantCulture));
            GunVisibilityAppend(gunVisSampleLine, sortingOrder.ToString(CultureInfo.InvariantCulture));
            GunVisibilityAppend(gunVisSampleLine, parentChain);
            GunVisibilityAppend(gunVisSampleLine, clip);
            GunVisibilityAppend(gunVisSampleLine, hideGunBase);
            GunVisibilityAppend(gunVisSampleLine, hideGunValueText);
            GunVisibilityAppend(gunVisSampleLine, gunOverrides);
            GunVisibilityAppend(gunVisSampleLine, hideHandBase);
            GunVisibilityAppend(gunVisSampleLine, hideHandValue);
            GunVisibilityAppend(gunVisSampleLine, handOverrides);
            GunVisibilityAppend(gunVisSampleLine, postDodge.ToString("F3", CultureInfo.InvariantCulture));
            GunVisibilityAppend(gunVisSampleLine, queuedAnimation ? "1" : "0");
            GunVisibilityAppend(gunVisSampleLine, isGhost ? "1" : "0");
            GunVisibilityAppend(gunVisSampleLine, isDodging ? "1" : "0");
            GunVisibilityAppend(gunVisSampleLine, isFalling ? "1" : "0");
            GunVisibilityAppend(gunVisSampleLine, playerVisible ? "1" : "0");
            GunVisibilityAppend(gunVisSampleLine, inventoryGun == null ? "-1" : inventoryGun.PickupObjectId.ToString(CultureInfo.InvariantCulture));
            GunVisibilityAppend(gunVisSampleLine, primaryHandOff ? "1" : "0");
            GunVisibilityAppend(gunVisSampleLine, primaryHandRenderer ? "1" : "0");
            GunVisibilityAppend(gunVisSampleLine, secondary == null ? "-1" : secondary.PickupObjectId.ToString(CultureInfo.InvariantCulture));
            GunVisibilityAppend(gunVisSampleLine, secondaryRenderer ? "1" : "0");
            GunVisibilityAppend(gunVisSampleLine, health.ToString("F2", CultureInfo.InvariantCulture));
            GunVisibilityAppend(gunVisSampleLine, isDead ? "1" : "0");
            GunVisibilityAppend(gunVisSampleLine, modDowned ? "1" : "0");
            GunVisibilityAppend(gunVisSampleLine, modLifePhase.ToString(CultureInfo.InvariantCulture));
            GunVisibilityAppend(gunVisSampleLine, modSettlement ? "1" : "0");
            GunVisibilityAppend(gunVisSampleLine, loading ? "1" : "0");
            GunVisibilityAppend(gunVisSampleLine, foyer ? "1" : "0");
            GunVisibilityAppend(gunVisSampleLine, levelOverride);
            GunVisibilityAppend(gunVisSampleLine, ammo.ToString(CultureInfo.InvariantCulture));
            GunVisibilityAppend(gunVisSampleLine, clipShots.ToString(CultureInfo.InvariantCulture));
            GunVisibilityAppend(gunVisSampleLine, GunVisDriveStateName());
            GunVisibilityAppend(gunVisSampleLine, gunVisDriveArmOk ? "1" : "0");
            GunVisibilityAppend(gunVisSampleLine, gunVisDriveSide);
            GunVisibilityAppend(gunVisSampleLine, gunVisDriveReviveApplied ? "1" : "0");
            GunVisibilityAppend(gunVisSampleLine, rollState.ToString(CultureInfo.InvariantCulture));
            GunVisibilityAppend(gunVisSampleLine, inputOverridden ? "1" : "0");
            GunVisibilityAppendLast(gunVisSampleLine, inputState.ToString(CultureInfo.InvariantCulture));
            gunVisSamples.WriteLine(gunVisSampleLine.ToString());
            gunVisRows++;
        }
        GunVisibilityEdges(now, scenario, noGunBranch, gunKey, currGunId, meshRendererEnabled, activeInHierarchy,
            gunOverrides, isGhost, modDowned, modSettlement, health, isDodging);
        GunVisibilityDriveFrame(now, player, currentGun, hasGun, forceNoGun, hideGun, hideGunValue, gunOverrides,
            scenario, isGhost, modDowned, modSettlement, loading, foyer, health, meshRendererEnabled, activeInHierarchy, currGunId);
        GunVisibilityFlush(now);
    }

    private void GunVisibilityWriteMissingRow(GameManager gm, float now)
    {
        gunVisPlayerMissingRows++;
        if ((Time.frameCount % gunVisStride) != 0) return;
        gunVisSampleLine.Length = 0;
        GunVisibilityAppend(gunVisSampleLine, gunVisRole);
        GunVisibilityAppend(gunVisSampleLine, Time.frameCount.ToString(CultureInfo.InvariantCulture));
        GunVisibilityAppend(gunVisSampleLine, (now - gunVisStart).ToString("F3", CultureInfo.InvariantCulture));
        GunVisibilityAppend(gunVisSampleLine, gunVisScenarioEnv.Length == 0 ? "no-player" : gunVisScenarioEnv);
        GunVisibilityAppend(gunVisSampleLine, gunVisStride.ToString(CultureInfo.InvariantCulture));
        for (int i = 6; i < GunVisSampleColumns.Length - 1; i++) GunVisibilityAppend(gunVisSampleLine, "");
        GunVisibilityAppendLast(gunVisSampleLine, gm == null ? "no-gamemanager" : gm.CurrentLevelOverrideState.ToString());
        gunVisSamples.WriteLine(gunVisSampleLine.ToString());
        gunVisRows++;
    }

    private static void GunVisibilityAppend(StringBuilder line, string value)
    {
        line.Append(GunVisSanitize(value)).Append('	');
    }

    private static void GunVisibilityAppendLast(StringBuilder line, string value)
    {
        line.Append(GunVisSanitize(value));
    }

    private static string GunVisSanitize(string value)
    {
        if (value == null) return "";
        if (value.IndexOf('	') < 0 && value.IndexOf('\n') < 0 && value.IndexOf('\r') < 0) return value;
        return value.Replace('	', ' ').Replace('\n', ' ').Replace('\r', ' ');
    }

    private static string GunVisibilityParentChain(Transform start)
    {
        StringBuilder text = new StringBuilder(96);
        Transform current = start;
        int depth = 0;
        while (current != null && depth < GunVisParentDepth)
        {
            if (text.Length > 0) text.Append('<');
            string name = current.gameObject.name;
            if (name.Length > GunVisNameLength) name = name.Substring(0, GunVisNameLength);
            text.Append(name).Append(':').Append(current.gameObject.activeSelf ? '1' : '0')
                .Append(current.gameObject.activeInHierarchy ? '1' : '0');
            current = current.parent;
            depth++;
        }
        return text.ToString();
    }

    private string GunVisibilityOverrides(OverridableBool map)
    {
        if (map == null) return "missing";
        try
        {
            IList list = gunVisOverridesField.GetValue(map) as IList;
            if (list == null || list.Count == 0) return "none";
            StringBuilder keys = new StringBuilder();
            for (int i = 0; i < list.Count; i++)
            {
                object entry = list[i];
                if (entry == null) continue;
                object key = gunVisOverrideKeyField.GetValue(entry);
                if (keys.Length > 0) keys.Append(',');
                keys.Append(key == null ? "?" : Convert.ToString(key, CultureInfo.InvariantCulture));
            }
            return keys.Length == 0 ? "none" : keys.ToString();
        }
        catch (Exception) { return "read-error"; }
    }

    private void GunVisibilityRememberOverrides(string overrides)
    {
        if (string.IsNullOrEmpty(overrides) || overrides == "none" || overrides == "missing" || overrides == "read-error") return;
        string[] parts = overrides.Split(',');
        for (int i = 0; i < parts.Length; i++)
        {
            string key = parts[i].Trim();
            if (key.Length > 0 && gunVisOverrideKeys.Add(key)) gunVisHiddenKeyList.Add(key);
        }
    }

    private string GunVisibilityScenario(bool isDodging, bool isGhost, bool downed, bool settlement)
    {
        if (gunVisScenarioEnv.Length > 0) return gunVisScenarioEnv;
        if (settlement) return "auto:settlement";
        if (isGhost || downed) return "auto:down";
        if (isDodging) return "auto:dodge";
        if (gunVisSeenDown || gunVisSeenRevive) return "auto:post-revive";
        if (gunVisSeenDodge) return "auto:post-dodge";
        return "auto:baseline";
    }

    private void GunVisibilityEdges(float now, string scenario, bool nullGun,
        string gunKey, int pickupId, bool rendererEnabled, bool activeInHierarchy, string overrides,
        bool isGhost, bool downed, bool settlement, float health, bool isDodging)
    {
        float seconds = now - gunVisStart;
        if (!gunVisPrevValid)
        {
            gunVisPrevValid = true;
            GunVisibilityEdge(seconds, scenario, "first-sample", "gun=" + pickupId + " overrides=" + overrides, rendererEnabled, activeInHierarchy, overrides, pickupId, isGhost, downed, settlement, health);
        }
        else
        {
            if (nullGun != gunVisPrevNullGun)
                GunVisibilityEdge(seconds, scenario, nullGun ? "gun-null-start" : "gun-null-end", "gun=" + pickupId, rendererEnabled, activeInHierarchy, overrides, pickupId, isGhost, downed, settlement, health);
            if (!nullGun && !gunVisPrevNullGun && gunKey != gunVisPrevGunKey)
                GunVisibilityEdge(seconds, scenario, "gun-identity", gunVisPrevGunKey + "->" + gunKey, rendererEnabled, activeInHierarchy, overrides, pickupId, isGhost, downed, settlement, health);
            if (rendererEnabled != gunVisPrevRenderer)
                GunVisibilityEdge(seconds, scenario, rendererEnabled ? "renderer-visible" : "renderer-hidden", "gun=" + pickupId, rendererEnabled, activeInHierarchy, overrides, pickupId, isGhost, downed, settlement, health);
            if (activeInHierarchy != gunVisPrevActive)
                GunVisibilityEdge(seconds, scenario, activeInHierarchy ? "active-in-hierarchy" : "inactive-in-hierarchy", "gun=" + pickupId, rendererEnabled, activeInHierarchy, overrides, pickupId, isGhost, downed, settlement, health);
            if (overrides != gunVisPrevOverrideText)
                GunVisibilityEdge(seconds, scenario, "hide-gun-overrides", gunVisPrevOverrideText + "->" + overrides, rendererEnabled, activeInHierarchy, overrides, pickupId, isGhost, downed, settlement, health);
            if (isDodging != gunVisPrevDodging)
            {
                if (isDodging) gunVisSeenDodge = true;
                GunVisibilityEdge(seconds, scenario, isDodging ? "dodge-start" : "dodge-end", "", rendererEnabled, activeInHierarchy, overrides, pickupId, isGhost, downed, settlement, health);
            }
            if (isGhost != gunVisPrevGhost)
            {
                if (isGhost) gunVisSeenDown = true;
                GunVisibilityEdge(seconds, scenario, isGhost ? "ghost-start" : "ghost-end", "health=" + health.ToString("F1", CultureInfo.InvariantCulture), rendererEnabled, activeInHierarchy, overrides, pickupId, isGhost, downed, settlement, health);
            }
            if (downed != gunVisPrevDowned)
            {
                if (downed) gunVisSeenDown = true;
                else if (gunVisPrevDowned) gunVisSeenRevive = true;
                GunVisibilityEdge(seconds, scenario, downed ? "downed-start" : "downed-end", "life=" + pickupId, rendererEnabled, activeInHierarchy, overrides, pickupId, isGhost, downed, settlement, health);
            }
            if (settlement != gunVisPrevSettlement)
                GunVisibilityEdge(seconds, scenario, settlement ? "settlement-start" : "settlement-end", "life=" + pickupId, rendererEnabled, activeInHierarchy, overrides, pickupId, isGhost, downed, settlement, health);
            if (gunVisPrevHealth >= 0f && health >= 0f && health < gunVisPrevHealth - 0.001f)
                GunVisibilityEdge(seconds, scenario, "hurt", gunVisPrevHealth.ToString("F2", CultureInfo.InvariantCulture) + "->" + health.ToString("F2", CultureInfo.InvariantCulture), rendererEnabled, activeInHierarchy, overrides, pickupId, isGhost, downed, settlement, health);
            if (gunVisPrevHealth >= 0f && health > gunVisPrevHealth + 0.5f && (gunVisSeenDown || gunVisSeenRevive))
                GunVisibilityEdge(seconds, scenario, "heal", gunVisPrevHealth.ToString("F2", CultureInfo.InvariantCulture) + "->" + health.ToString("F2", CultureInfo.InvariantCulture), rendererEnabled, activeInHierarchy, overrides, pickupId, isGhost, downed, settlement, health);
        }
        gunVisPrevNullGun = nullGun;
        gunVisPrevGunKey = gunKey;
        gunVisPrevRenderer = rendererEnabled;
        gunVisPrevActive = activeInHierarchy;
        gunVisPrevOverrideText = overrides;
        gunVisPrevDodging = isDodging;
        gunVisPrevGhost = isGhost;
        gunVisPrevDowned = downed;
        gunVisPrevSettlement = settlement;
        gunVisPrevHealth = health;
    }

    private void GunVisibilityEdge(float seconds, string scenario, string kind, string detail,
        bool rendererEnabled, bool activeInHierarchy, string overrides, int pickupId,
        bool isGhost, bool downed, bool settlement, float health)
    {
        if (gunVisEdges == null || gunVisEdgeRows >= 200000) return;
        gunVisEdgeLine.Length = 0;
        GunVisibilityAppend(gunVisEdgeLine, gunVisRole);
        GunVisibilityAppend(gunVisEdgeLine, Time.frameCount.ToString(CultureInfo.InvariantCulture));
        GunVisibilityAppend(gunVisEdgeLine, seconds.ToString("F3", CultureInfo.InvariantCulture));
        GunVisibilityAppend(gunVisEdgeLine, scenario);
        GunVisibilityAppend(gunVisEdgeLine, kind);
        GunVisibilityAppend(gunVisEdgeLine, detail);
        GunVisibilityAppend(gunVisEdgeLine, rendererEnabled ? "1" : "0");
        GunVisibilityAppend(gunVisEdgeLine, activeInHierarchy ? "1" : "0");
        GunVisibilityAppend(gunVisEdgeLine, overrides);
        GunVisibilityAppend(gunVisEdgeLine, pickupId.ToString(CultureInfo.InvariantCulture));
        GunVisibilityAppend(gunVisEdgeLine, isGhost ? "1" : "0");
        GunVisibilityAppend(gunVisEdgeLine, downed ? "1" : "0");
        GunVisibilityAppend(gunVisEdgeLine, settlement ? "1" : "0");
        GunVisibilityAppendLast(gunVisEdgeLine, health.ToString("F2", CultureInfo.InvariantCulture));
        gunVisEdges.WriteLine(gunVisEdgeLine.ToString());
        gunVisEdgeRows++;
    }

    // ── test-only driver（RF-2）──────────────────────────────────────────────
    private void GunVisInstallDriver()
    {
        gunVisDriveRequested = Environment.GetEnvironmentVariable("ETGM_GUN_VIS_DRIVE") == "1";
        if (!gunVisDriveRequested) return;
        gunVisDriveScenario = gunVisScenarioEnv;
        string side = Environment.GetEnvironmentVariable("ETGM_GUN_VIS_DRIVE_SIDE");
        gunVisDriveSide = string.IsNullOrEmpty(side) ? "A" : side.Trim().ToUpperInvariant();
        gunVisDriveDownFrames = GunVisIntEnv("ETGM_GUN_VIS_DOWN_FRAMES", GunVisDriveDownFramesDefault, 5, 600);
        gunVisDriveObserveFrames = GunVisIntEnv("ETGM_GUN_VIS_OBSERVE_FRAMES", GunVisDriveObserveFramesDefault, 60, 3600);
        gunVisDriveRoleMatch = gunVisDriveSide == "BOTH" || gunVisDriveSide == gunVisRole;
        if (!gunVisDriveRoleMatch)
        {
            gunVisDriveState = 7;
            gunVisDriveError = "side-mismatch(side=" + gunVisDriveSide + " role=" + gunVisRole + ")";
            return;
        }
        if (gunVisDriveScenario != "A" && gunVisDriveScenario != "B")
        {
            gunVisDriveState = 7;
            gunVisDriveError = "scenario-not-A/B(" + (gunVisDriveScenario.Length == 0 ? "unset" : gunVisDriveScenario) + ")";
            return;
        }
        try
        {
            gunVisDriveDownMethod = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ApplyLocalDowning",
                new Type[] { typeof(PlayerController), typeof(bool) });
            gunVisDriveRestoreNativeMethod = AccessTools.Method(typeof(EtgMultiplayerPlugin), "RestoreCoopPlayerNative",
                new Type[] { typeof(PlayerController), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(Color), typeof(Action), typeof(bool) });
            gunVisDriveRestoreWrapperMethod = AccessTools.Method(typeof(EtgMultiplayerPlugin), "RestoreCoopPlayer",
                new Type[] { typeof(bool), typeof(bool) });
            gunVisDriveSavedPreventDamageProperty = AccessTools.Property(typeof(EtgMultiplayerPlugin), "coopSavedPreventDamage");
            gunVisDriveSavedCollisionsProperty = AccessTools.Property(typeof(EtgMultiplayerPlugin), "coopSavedCollisions");
            gunVisDriveSavedColorProperty = AccessTools.Property(typeof(EtgMultiplayerPlugin), "coopSavedColor");
            if (gunVisDriveDownMethod == null) throw new MissingMethodException("ApplyLocalDowning(PlayerController,bool)");
            if (gunVisDriveRestoreNativeMethod == null) throw new MissingMethodException("RestoreCoopPlayerNative(...)");
            if (gunVisDriveRestoreWrapperMethod == null) throw new MissingMethodException("RestoreCoopPlayer(bool,bool)");
            if (gunVisDriveSavedPreventDamageProperty == null) throw new MissingMemberException("coopSavedPreventDamage");
            if (gunVisDriveSavedCollisionsProperty == null) throw new MissingMemberException("coopSavedCollisions");
            if (gunVisDriveSavedColorProperty == null) throw new MissingMemberException("coopSavedColor");
            if (gunVisModDownedProperty == null) throw new MissingMemberException("localDowned");
            gunVisDriveReady = true;
            gunVisDriveState = 0;
        }
        catch (Exception error)
        {
            gunVisDriveState = 7;
            gunVisDriveError = "reflect-missing: " + error.Message;
        }
    }

    private string GunVisDriveStateName()
    {
        if (!gunVisDriveRequested) return "off";
        int index = gunVisDriveState;
        if (index < 0 || index >= GunVisDriveStateNames.Length) return "?";
        return GunVisDriveStateNames[index];
    }

    private bool GunVisModDowned()
    {
        if (gunVisModDownedProperty == null || mod == null) return false;
        try { return (bool)gunVisModDownedProperty.GetValue(mod, null); } catch (Exception) { return false; }
    }

    private bool GunVisModSettlement()
    {
        if (gunVisModSettlementProperty == null || mod == null) return false;
        try { return (bool)gunVisModSettlementProperty.GetValue(mod, null); } catch (Exception) { return false; }
    }

    private byte GunVisModLifePhase()
    {
        if (gunVisModLifePhaseProperty == null || mod == null) return 0;
        try { return (byte)gunVisModLifePhaseProperty.GetValue(mod, null); } catch (Exception) { return 0; }
    }

    private void GunVisibilityDriveFrame(float now, PlayerController player, Gun currentGun, bool hasGun,
        bool forceNoGun, OverridableBool hideGun, bool hideGunValue, string gunOverrides, string scenario,
        bool isGhost, bool downed, bool settlement, bool loading, bool foyer, float health,
        bool rendererEnabled, bool activeInHierarchy, int currGunId)
    {
        if (!gunVisDriveRequested || !gunVisDriveReady) return;
        if (gunVisDriveState == 5 || gunVisDriveState == 6 || gunVisDriveState == 7) return;
        if (player == null) return;
        if (gunVisDriveStart < 0f) gunVisDriveStart = now;
        if (gunVisDriveState == 0)
        {
            if (loading || foyer || !hasGun || forceNoGun) return;
            if (now - gunVisDriveStart > GunVisDriveSceneTimeoutSeconds) { GunVisDriveInvalid("scene-timeout-before-start", now, scenario, rendererEnabled, activeInHierarchy, gunOverrides, currGunId, isGhost, downed, settlement, health); return; }
            if (gunVisDriveScenario == "A") gunVisDriveState = 1;
            else if (now - gunVisDriveStart >= 2f) gunVisDriveState = 2;
            return;
        }
        if (gunVisDriveState == 1)
        {
            if (now - gunVisDriveStart > GunVisDriveSceneTimeoutSeconds) { GunVisDriveInvalid("arm-timeout", now, scenario, rendererEnabled, activeInHierarchy, gunOverrides, currGunId, isGhost, downed, settlement, health); return; }
            bool arm = player.IsDodgeRolling && hideGunValue && hideGun != null && hideGun.HasOverride("dodgeroll");
            if (!arm) return;
            gunVisDriveArmOk = true;
            gunVisDriveArmFrame = Time.frameCount;
            gunVisDriveArmSeconds = now - gunVisStart;
            gunVisDriveDodgeAnimationEmpty = currentGun == null || string.IsNullOrEmpty(currentGun.dodgeAnimation);
            Log("GUN-VIS driver arm frame=" + Time.frameCount + " seconds=" + gunVisDriveArmSeconds.ToString("F3", CultureInfo.InvariantCulture)
                + " dodgeAnimationEmpty=" + (gunVisDriveDodgeAnimationEmpty ? 1 : 0) + " keys=" + gunOverrides);
            GunVisDriveEdge(now, scenario, "driver-arm", "armOk=1 dodgeAnimationEmpty=" + (gunVisDriveDodgeAnimationEmpty ? "1" : "0") + " keys=" + gunOverrides,
                rendererEnabled, activeInHierarchy, gunOverrides, currGunId, isGhost, downed, settlement, health);
            gunVisDriveState = 2;
            return;
        }
        if (gunVisDriveState == 2)
        {
            GunVisDriveDown(now, player, scenario, rendererEnabled, activeInHierarchy, gunOverrides, currGunId, isGhost, downed, settlement, health);
            return;
        }
        if (gunVisDriveState == 3)
        {
            if (player.healthHaver != null && player.healthHaver.IsAlive && !GunVisModDowned())
            {
                GunVisDriveInvalid("downed-state-lost", now, scenario, rendererEnabled, activeInHierarchy, gunOverrides, currGunId, isGhost, downed, settlement, health);
                return;
            }
            gunVisDriveDownWaited++;
            if (gunVisDriveDownWaited < gunVisDriveDownFrames) return;
            GunVisDriveRevive(now, player, scenario, rendererEnabled, activeInHierarchy, gunOverrides, currGunId, isGhost, downed, settlement, health);
            return;
        }
        if (gunVisDriveState == 4)
        {
            gunVisDriveObserved++;
            if (gunVisDriveObserved >= gunVisDriveObserveFrames)
            {
                GunVisDriveEdge(now, scenario, "driver-complete",
                    "reviveSeconds=" + gunVisDriveReviveSeconds.ToString("F3", CultureInfo.InvariantCulture)
                    + " observedFrames=" + gunVisDriveObserved, rendererEnabled, activeInHierarchy,
                    GunVisibilityOverrides(hideGun), currGunId, isGhost, downed, settlement, health);
                Log("GUN-VIS driver complete observed=" + gunVisDriveObserved + " keys=" + GunVisibilityOverrides(hideGun));
                gunVisDriveState = 6;
            }
            return;
        }
    }

    private void GunVisDriveDown(float now, PlayerController player, string scenario,
        bool rendererEnabled, bool activeInHierarchy, string gunOverrides, int currGunId,
        bool isGhost, bool downed, bool settlement, float health)
    {
        try
        {
            HealthHaver healthHaver = player.healthHaver;
            if (healthHaver == null) { GunVisDriveInvalid("no-healthhaver", now, scenario, rendererEnabled, activeInHierarchy, gunOverrides, currGunId, isGhost, downed, settlement, health); return; }
            healthHaver.Armor = 0f;
            healthHaver.ForceSetCurrentHealth(0f);
            if (!healthHaver.IsDead)
            {
                GunVisDriveInvalid("not-dead-after-force-zero(health=" + healthHaver.GetCurrentHealth().ToString("F2", CultureInfo.InvariantCulture)
                    + " armor=" + healthHaver.Armor.ToString("F2", CultureInfo.InvariantCulture) + ")",
                    now, scenario, rendererEnabled, activeInHierarchy, gunOverrides, currGunId, isGhost, downed, settlement, health);
                return;
            }
            if (gunVisDriveDownMethod == null) { GunVisDriveInvalid("reflect-missing-applylocaldowning", now, scenario, rendererEnabled, activeInHierarchy, gunOverrides, currGunId, isGhost, downed, settlement, health); return; }
            object[] args = new object[] { player, true };
            gunVisDriveDownMethod.Invoke(mod, args);
            bool nowDowned = GunVisModDowned();
            gunVisDriveDownApplied = nowDowned;
            gunVisDriveKeysAfterDown = GunVisibilityOverrides(GunVisibilityHideGunOf(player));
            gunVisDrivePhaseAfterDown = GunVisModLifePhase().ToString(CultureInfo.InvariantCulture);
            gunVisDriveDownFrame = Time.frameCount;
            gunVisDriveDownSeconds = now - gunVisStart;
            Log("GUN-VIS driver down frame=" + Time.frameCount + " seconds=" + gunVisDriveDownSeconds.ToString("F3", CultureInfo.InvariantCulture)
                + " localDowned=" + (nowDowned ? 1 : 0) + " phase=" + gunVisDrivePhaseAfterDown + " keys=" + gunVisDriveKeysAfterDown);
            if (!nowDowned)
            {
                GunVisDriveInvalid("downing-no-effect", now, scenario, rendererEnabled, activeInHierarchy, gunOverrides, currGunId, isGhost, downed, settlement, health);
                return;
            }
            GunVisDriveEdge(now, scenario, "driver-down",
                "armOk=" + (gunVisDriveArmOk ? "1" : "0") + " phase=" + gunVisDrivePhaseAfterDown + " keys=" + gunVisDriveKeysAfterDown,
                rendererEnabled, activeInHierarchy, gunOverrides, currGunId, isGhost, downed, settlement, health);
            gunVisDriveState = 3;
            gunVisDriveDownWaited = 0;
        }
        catch (TargetInvocationException error)
        {
            Exception inner = error.InnerException;
            GunVisDriveInvalid("downing-threw:" + (inner == null ? error.Message : inner.GetType().Name + ":" + inner.Message),
                now, scenario, rendererEnabled, activeInHierarchy, gunOverrides, currGunId, isGhost, downed, settlement, health);
        }
        catch (Exception error)
        {
            GunVisDriveInvalid("downing-error:" + error.GetType().Name + ":" + error.Message,
                now, scenario, rendererEnabled, activeInHierarchy, gunOverrides, currGunId, isGhost, downed, settlement, health);
        }
    }

    private void GunVisDriveRevive(float now, PlayerController player, string scenario,
        bool rendererEnabled, bool activeInHierarchy, string gunOverrides, int currGunId,
        bool isGhost, bool downed, bool settlement, float health)
    {
        try
        {
            if (gunVisDriveRestoreNativeMethod == null) { GunVisDriveInvalid("reflect-missing-restorenative", now, scenario, rendererEnabled, activeInHierarchy, gunOverrides, currGunId, isGhost, downed, settlement, health); return; }
            bool savedPreventDamage = (bool)gunVisDriveSavedPreventDamageProperty.GetValue(mod, null);
            bool savedCollisions = (bool)gunVisDriveSavedCollisionsProperty.GetValue(mod, null);
            Color savedColor = (Color)gunVisDriveSavedColorProperty.GetValue(mod, null);
            object[] nativeArgs = new object[] { player, true, false, savedPreventDamage, savedCollisions, savedColor, null, false };
            gunVisDriveRestoreNativeMethod.Invoke(mod, nativeArgs);
            gunVisDriveReviveApplied = true;
            string keysAfterNative = GunVisibilityOverrides(GunVisibilityHideGunOf(player));
            bool downedAfterNative = GunVisModDowned();
            if (gunVisDriveRestoreWrapperMethod != null)
            {
                object[] wrapperArgs = new object[] { true, false };
                gunVisDriveRestoreWrapperMethod.Invoke(mod, wrapperArgs);
            }
            bool downedAfter = GunVisModDowned();
            gunVisDriveLocalDownedAfterRevive = downedAfter;
            gunVisDriveKeysAfterRevive = GunVisibilityOverrides(GunVisibilityHideGunOf(player));
            gunVisDrivePhaseAfterRevive = GunVisModLifePhase().ToString(CultureInfo.InvariantCulture);
            gunVisDriveReviveFrame = Time.frameCount;
            gunVisDriveReviveSeconds = now - gunVisStart;
            Log("GUN-VIS driver revive frame=" + Time.frameCount + " seconds=" + gunVisDriveReviveSeconds.ToString("F3", CultureInfo.InvariantCulture)
                + " nativeKeys=" + keysAfterNative + " localDownedAfterNative=" + (downedAfterNative ? 1 : 0)
                + " localDownedAfter=" + (downedAfter ? 1 : 0) + " keys=" + gunVisDriveKeysAfterRevive
                + " phase=" + gunVisDrivePhaseAfterRevive);
            GunVisDriveEdge(now, scenario, "driver-revive",
                "heal=1 ownsSnapshot=0 nativeKeys=" + keysAfterNative + " localDownedAfter=" + (downedAfter ? "1" : "0")
                + " keys=" + gunVisDriveKeysAfterRevive,
                rendererEnabled, activeInHierarchy, gunOverrides, currGunId, isGhost, downed, settlement, health);
            if (downedAfter)
            {
                GunVisDriveInvalid("revive-localDowned-still-true", now, scenario, rendererEnabled, activeInHierarchy, gunOverrides, currGunId, isGhost, downed, settlement, health);
                return;
            }
            gunVisDriveState = 4;
            gunVisDriveObserved = 0;
        }
        catch (TargetInvocationException error)
        {
            Exception inner = error.InnerException;
            GunVisDriveInvalid("revive-threw:" + (inner == null ? error.Message : inner.GetType().Name + ":" + inner.Message),
                now, scenario, rendererEnabled, activeInHierarchy, gunOverrides, currGunId, isGhost, downed, settlement, health);
        }
        catch (Exception error)
        {
            GunVisDriveInvalid("revive-error:" + error.GetType().Name + ":" + error.Message,
                now, scenario, rendererEnabled, activeInHierarchy, gunOverrides, currGunId, isGhost, downed, settlement, health);
        }
    }

    private OverridableBool GunVisibilityHideGunOf(PlayerController player)
    {
        if (player == null || gunVisHideGunField == null) return null;
        try { return gunVisHideGunField.GetValue(player) as OverridableBool; } catch (Exception) { return null; }
    }

    private void GunVisDriveInvalid(string reason, float now, string scenario,
        bool rendererEnabled, bool activeInHierarchy, string gunOverrides, int currGunId,
        bool isGhost, bool downed, bool settlement, float health)
    {
        gunVisDriveState = 5;
        gunVisDriveFail = reason;
        Log("GUN-VIS driver INVALID reason=" + reason + " frame=" + Time.frameCount
            + " seconds=" + (now - gunVisStart).ToString("F3", CultureInfo.InvariantCulture));
        GunVisDriveEdge(now, scenario, "driver-invalid", "driveFail=" + reason,
            rendererEnabled, activeInHierarchy, gunOverrides, currGunId, isGhost, downed, settlement, health);
    }

    private void GunVisDriveEdge(float now, string scenario, string kind, string detail,
        bool rendererEnabled, bool activeInHierarchy, string overrides, int pickupId,
        bool isGhost, bool downed, bool settlement, float health)
    {
        GunVisibilityEdge(now - gunVisStart, scenario, kind, detail, rendererEnabled, activeInHierarchy,
            overrides, pickupId, isGhost, downed, settlement, health);
    }

    private void GunVisibilityFlush(float now)
    {
        if (now - gunVisLastFlush < GunVisFlushSeconds) return;
        gunVisLastFlush = now;
        if (gunVisSamples != null) gunVisSamples.Flush();
        if (gunVisEdges != null) gunVisEdges.Flush();
    }

    private void CloseGunVisibilityProbe(string reason)
    {
        if (gunVisStopped) return;
        gunVisStopped = true;
        if (string.IsNullOrEmpty(reason)) reason = "closed";
        try
        {
            if (gunVisSamples != null) { gunVisSamples.Flush(); gunVisSamples.Dispose(); gunVisSamples = null; }
            if (gunVisEdges != null) { gunVisEdges.Flush(); gunVisEdges.Dispose(); gunVisEdges = null; }
            float coverage = gunVisStart > 0f && gunVisEnd >= gunVisStart ? gunVisEnd - gunVisStart : 0f;
            string prefix = Environment.GetEnvironmentVariable("ETGM_GUN_VIS_DIR") == null ? "" : (gunVisRole + "-");
            StringBuilder json = new StringBuilder(4096);
            json.Append("{\"schema\":2,\"issue\":268,\"lane\":\"269-a1\",\"kind\":\"local-gun-visibility\"")
                .Append(",\"role\":\"").Append(GunVisEscape(gunVisRole)).Append("\"")
                .Append(",\"status\":\"").Append(gunVisError == null ? (gunVisDriveFail.Length > 0 ? "DRIVER_INVALID" : "OBSERVED") : "BLOCKED").Append("\"")
                .Append(",\"reason\":\"").Append(GunVisEscape(reason)).Append("\"")
                .Append(",\"productSha256\":\"").Append(GunVisEscape(gunVisProductHash)).Append("\"")
                .Append(",\"commandLine\":\"").Append(GunVisEscape(string.Join(" ", Environment.GetCommandLineArgs()))).Append("\"")
                .Append(",\"roles\":\"").Append(GunVisEscape(roles == null ? "" : string.Join(",", roles))).Append("\"")
                .Append(",\"scenarioEnv\":\"").Append(GunVisEscape(gunVisScenarioEnv)).Append("\"")
                .Append(",\"dir\":\"").Append(GunVisEscape(gunVisDir)).Append("\"")
                .Append(",\"startSeconds\":").Append(gunVisStart.ToString("F3", CultureInfo.InvariantCulture))
                .Append(",\"endSeconds\":").Append(gunVisEnd.ToString("F3", CultureInfo.InvariantCulture))
                .Append(",\"coverageSeconds\":").Append(coverage.ToString("F3", CultureInfo.InvariantCulture))
                .Append(",\"rows\":").Append(gunVisRows)
                .Append(",\"combatRows\":").Append(gunVisCombatRows)
                .Append(",\"playerMissingRows\":").Append(gunVisPlayerMissingRows)
                .Append(",\"noGunRows\":").Append(gunVisNoGunRows)
                .Append(",\"forceNoGunRows\":").Append(gunVisForceNoGunRows)
                .Append(",\"edgeRows\":").Append(gunVisEdgeRows)
                .Append(",\"hiddenRows\":").Append(gunVisHiddenRows)
                .Append(",\"hiddenLifecycleRows\":").Append(gunVisHiddenLifecycle)
                .Append(",\"hiddenWithOverrides\":").Append(gunVisHiddenWithOverrides)
                .Append(",\"hiddenWithoutOverridesRendererOff\":").Append(gunVisHiddenRendererOff)
                .Append(",\"hiddenWithoutOverridesInactive\":").Append(gunVisHiddenInactive)
                .Append(",\"hiddenOtherBranch\":").Append(gunVisHiddenSpriteBranch)
                .Append(",\"firstHiddenFrame\":").Append(gunVisFirstHiddenFrame)
                .Append(",\"firstHiddenSeconds\":").Append(gunVisFirstHiddenSeconds.ToString("F3", CultureInfo.InvariantCulture))
                .Append(",\"firstHiddenScenario\":\"").Append(GunVisEscape(gunVisFirstHiddenScenario)).Append("\"")
                .Append(",\"firstHiddenOverrides\":\"").Append(GunVisEscape(gunVisFirstHiddenKeys)).Append("\"")
                .Append(",\"firstHiddenDetail\":\"").Append(GunVisEscape(gunVisFirstHiddenDetail)).Append("\"")
                .Append(",\"reflectOk\":").Append(gunVisInstalled ? "1" : "0")
                .Append(",\"driver\":{")
                .Append("\"requested\":").Append(gunVisDriveRequested ? "1" : "0")
                .Append(",\"ready\":").Append(gunVisDriveReady ? "1" : "0")
                .Append(",\"roleMatch\":").Append(gunVisDriveRoleMatch ? "1" : "0")
                .Append(",\"scenario\":\"").Append(GunVisEscape(gunVisDriveScenario)).Append("\"")
                .Append(",\"side\":\"").Append(GunVisEscape(gunVisDriveSide)).Append("\"")
                .Append(",\"state\":\"").Append(GunVisDriveStateName()).Append("\"")
                .Append(",\"armOk\":").Append(gunVisDriveArmOk ? "1" : "0")
                .Append(",\"dodgeAnimationEmpty\":").Append(gunVisDriveArmOk ? (gunVisDriveDodgeAnimationEmpty ? "1" : "0") : "-1")
                .Append(",\"armFrame\":").Append(gunVisDriveArmFrame)
                .Append(",\"armSeconds\":").Append(gunVisDriveArmSeconds.ToString("F3", CultureInfo.InvariantCulture))
                .Append(",\"downApplied\":").Append(gunVisDriveDownApplied ? "1" : "0")
                .Append(",\"downFrame\":").Append(gunVisDriveDownFrame)
                .Append(",\"downSeconds\":").Append(gunVisDriveDownSeconds.ToString("F3", CultureInfo.InvariantCulture))
                .Append(",\"downFrames\":").Append(gunVisDriveDownFrames)
                .Append(",\"keysAfterDown\":\"").Append(GunVisEscape(gunVisDriveKeysAfterDown)).Append("\"")
                .Append(",\"phaseAfterDown\":\"").Append(GunVisEscape(gunVisDrivePhaseAfterDown)).Append("\"")
                .Append(",\"reviveApplied\":").Append(gunVisDriveReviveApplied ? "1" : "0")
                .Append(",\"reviveFrame\":").Append(gunVisDriveReviveFrame)
                .Append(",\"reviveSeconds\":").Append(gunVisDriveReviveSeconds.ToString("F3", CultureInfo.InvariantCulture))
                .Append(",\"keysAfterRevive\":\"").Append(GunVisEscape(gunVisDriveKeysAfterRevive)).Append("\"")
                .Append(",\"phaseAfterRevive\":\"").Append(GunVisEscape(gunVisDrivePhaseAfterRevive)).Append("\"")
                .Append(",\"localDownedAfterRevive\":").Append(gunVisDriveReviveApplied ? (gunVisDriveLocalDownedAfterRevive ? "1" : "0") : "-1")
                .Append(",\"observedFrames\":").Append(gunVisDriveObserved)
                .Append(",\"observeFramesTarget\":").Append(gunVisDriveObserveFrames)
                .Append(",\"fail\":\"").Append(GunVisEscape(gunVisDriveFail)).Append("\"")
                .Append(",\"error\":\"").Append(GunVisEscape(gunVisDriveError)).Append("\"}");
            json.Append(",\"hiddenScenarios\":[");
            int scenarioIndex = 0;
            foreach (string value in gunVisHiddenScenarios)
            {
                if (scenarioIndex++ > 0) json.Append(',');
                json.Append("\"").Append(GunVisEscape(value)).Append("\"");
            }
            json.Append("],\"hiddenOverrideKeys\":[");
            for (int i = 0; i < gunVisHiddenKeyList.Count; i++)
            {
                if (i > 0) json.Append(',');
                json.Append("\"").Append(GunVisEscape(gunVisHiddenKeyList[i])).Append("\"");
            }
            json.Append("],\"env\":{\"ETGM_GUN_VIS_PROBE\":\"1\",\"ETGM_GUN_VIS_STRIDE\":\"")
                .Append(gunVisStride).Append("\",\"ETGM_GUN_VIS_SECONDS\":\"")
                .Append(gunVisMaxSeconds.ToString("F0", CultureInfo.InvariantCulture))
                .Append("\",\"ETGM_GUN_VIS_DRIVE\":\"").Append(gunVisDriveRequested ? "1" : "0")
                .Append("\",\"ETGM_GUN_VIS_DRIVE_SIDE\":\"").Append(GunVisEscape(gunVisDriveSide))
                .Append("\"},\"error\":\"").Append(gunVisError == null ? "" : GunVisEscape("see gun-vis-error.txt / realplay.log"))
                .Append("\"}");
            File.WriteAllText(Path.Combine(gunVisDir, prefix + "gun-vis-summary.json"), json.ToString(), new UTF8Encoding(false));
            StringBuilder receipt = new StringBuilder(2400);
            receipt.Append("# gun visibility probe run receipt (auto)\n\n")
                .Append("- role: ").Append(gunVisRole).Append("\n")
                .Append("- issue: #268 (lane 269-a1)\n")
                .Append("- product dll sha256: ").Append(gunVisProductHash).Append("\n")
                .Append("- product dll path: ").Append(GunVisProductPath()).Append("\n")
                .Append("- command line: ").Append(string.Join(" ", Environment.GetCommandLineArgs())).Append("\n")
                .Append("- roles: ").Append(roles == null ? "" : string.Join(",", roles)).Append("\n")
                .Append("- scenario env: ").Append(gunVisScenarioEnv.Length == 0 ? "auto" : gunVisScenarioEnv).Append("\n")
                .Append("- window (seconds): ").Append(gunVisStart.ToString("F3", CultureInfo.InvariantCulture))
                .Append(" .. ").Append(gunVisEnd.ToString("F3", CultureInfo.InvariantCulture))
                .Append(" (coverage ").Append(coverage.ToString("F1", CultureInfo.InvariantCulture)).Append("s)\n")
                .Append("- samples rows: ").Append(gunVisRows).Append(" combat=").Append(gunVisCombatRows)
                .Append(" noGun=").Append(gunVisNoGunRows).Append(" playerMissing=").Append(gunVisPlayerMissingRows).Append("\n")
                .Append("- edge rows: ").Append(gunVisEdgeRows).Append("\n")
                .Append("- hidden rows: ").Append(gunVisHiddenRows).Append(" (lifecycle=").Append(gunVisHiddenLifecycle)
                .Append(" withOverrides=").Append(gunVisHiddenWithOverrides)
                .Append(" rendererOffNoKeys=").Append(gunVisHiddenRendererOff)
                .Append(" inactiveNoKeys=").Append(gunVisHiddenInactive).Append(")\n")
                .Append("- driver: requested=").Append(gunVisDriveRequested ? "1" : "0")
                .Append(" ready=").Append(gunVisDriveReady ? "1" : "0")
                .Append(" scenario=").Append(gunVisDriveScenario.Length == 0 ? "unset" : gunVisDriveScenario)
                .Append(" side=").Append(gunVisDriveSide)
                .Append(" state=").Append(GunVisDriveStateName())
                .Append(" armOk=").Append(gunVisDriveArmOk ? "1" : "0")
                .Append(" downApplied=").Append(gunVisDriveDownApplied ? "1" : "0")
                .Append(" reviveApplied=").Append(gunVisDriveReviveApplied ? "1" : "0")
                .Append(" fail=").Append(gunVisDriveFail.Length == 0 ? "-" : gunVisDriveFail).Append("\n")
                .Append("- driver keys after down: ").Append(gunVisDriveKeysAfterDown.Length == 0 ? "-" : gunVisDriveKeysAfterDown).Append("\n")
                .Append("- driver keys after revive: ").Append(gunVisDriveKeysAfterRevive.Length == 0 ? "-" : gunVisDriveKeysAfterRevive).Append("\n")
                .Append("- evidence dir: ").Append(gunVisDir).Append("\n")
                .Append("- cleanup before/after: recorded by the native runner (prometheus); observer wrote only these files.\n")
                .Append("- blocked: ").Append(gunVisError == null ? "no" : "yes, see gun-vis-error.txt").Append("\n");
            File.WriteAllText(Path.Combine(gunVisDir, prefix + "gun-vis-receipt.md"), receipt.ToString(), new UTF8Encoding(false));
            Log("GUN-VIS closed reason=" + reason + " rows=" + gunVisRows + " combat=" + gunVisCombatRows
                + " edges=" + gunVisEdgeRows + " hidden=" + gunVisHiddenRows
                + " withOverrides=" + gunVisHiddenWithOverrides + " lifecycle=" + gunVisHiddenLifecycle
                + " rendererOff=" + gunVisHiddenRendererOff + " inactive=" + gunVisHiddenInactive
                + " firstHidden=" + gunVisFirstHiddenFrame + " firstKeys=" + gunVisFirstHiddenKeys
                + " drive=" + GunVisDriveStateName() + " armOk=" + (gunVisDriveArmOk ? 1 : 0)
                + " keysAfterRevive=" + gunVisDriveKeysAfterRevive + " dir=" + gunVisDir);
        }
        catch (Exception error)
        {
            gunVisError = error.ToString();
            Log("GUN-VIS close failure " + error);
        }
    }

    private static string GunVisEscape(string value)
    {
        if (value == null) return "";
        return value.Replace("\\", "/").Replace("\"", "'").Replace("\r", " ").Replace("\n", " ");
    }
}
