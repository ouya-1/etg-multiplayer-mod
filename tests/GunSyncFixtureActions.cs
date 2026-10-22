using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Dungeonator;
using FullSerializer;
using HarmonyLib;
using UnityEngine;

[Serializable]
public sealed class GunActionCatalog
{
    public int schema;
    public GunActionCase[] cases;
}

[Serializable]
public sealed class GunActionCase
{
    public string id, key;
    public int issue;
    public int[] gunIds;
    public string[] variants, ownerRoles;
    public GunActionBinding[] variantBindings;
}

[Serializable]
public sealed class GunActionBinding
{
    public string variant, controller, resourceIdentity, enemyClass, enemyName, enemyGuid;
    public int gunId, controllerIndex, moduleIndex, levelIndex, synergy, targetGunId, partnerGunId;
    public int sourceGunId, trigger, fireType, aimType, numToTrigger, shouldUseGunReload, tier, friendshipRank;
    public int[] targetGunIds;
    public bool usesMultipleGuns, onlyOnEmptyReload;
    public float chargeTime, duration, fireDuration;
}

[Serializable]
public sealed class GunActionWorld
{
    public int schema = 1, roomIndex;
    public string runId, caseId, variant;
    public GunActionTarget[] targets;
}

[Serializable]
public sealed class GunActionTarget
{
    public string guid, name, purpose;
    public float x, y, health;
    public int hostInstanceId;
}

[Serializable]
public sealed class GunActionHandoff
{
    public int schema = 1, gunId, sourceGunId, ammo, clip, sourceInventoryIndex;
    public string runId, caseId, variant, ownerRole, operation, nextAction;
    public int[] inventoryGunIds;
    public string[] nativeExtraTypes, nativeExtraValues;
    public bool nativeInitialized, gunLocked, reconnectExecuted, sourceReferenceOwned, mimicImplementsInheritable;
    public float damageDealt, damageRequired;
}

public sealed partial class GunSyncFixture
{
    private GunActionCase actionCase;
    private GunActionBinding actionBinding;
    private GunActionWorld actionWorld;
    private AIActor[] actionTargets = new AIActor[0];
    private readonly HashSet<Gun> actionRememberedGuns = new HashSet<Gun>();
    private readonly HashSet<CustomSynergyType> actionSynergies = new HashSet<CustomSynergyType>();
    private bool actionWorldPrepared;

    private void LoadActionSelection()
    {
        if (actionCase != null) return;
        // Unity JsonUtility maps scalars but drops arrays of custom classes (measured on
        // cases.json and gun-action-world.json), so both go through the game's FullSerializer;
        // the trimmed action-case.json is still preferred when it is the exact selected case.
        GunActionCatalog catalog = null;
        Exception parseError = null;
        string parseErrorText = null;
        string path = Path.Combine(root, "action-case.json");
        string text = null;
        string actionCaseReason = null;
        if (File.Exists(path))
        {
            try { text = File.ReadAllText(path); }
            catch (Exception error)
            {
                parseError = error;
                actionCaseReason = "read: " + error.GetType().Name + ": " + error.Message;
            }
            if (text != null)
            {
                string parseFailure;
                catalog = ParseJsonSerialized<GunActionCatalog>(text, out parseFailure);
                if (catalog == null)
                {
                    actionCaseReason = "parse: " + parseFailure;
                    parseErrorText = parseFailure;
                }
                else if (catalog.schema != 1 || catalog.cases == null || catalog.cases.Length != 1
                    || catalog.cases[0] == null || catalog.cases[0].id != request.caseId
                    || catalog.cases[0].issue != request.issue)
                {
                    actionCaseReason = "condition: schema=" + catalog.schema + " cases="
                        + (catalog.cases == null ? -1 : catalog.cases.Length) + " id="
                        + (catalog.cases != null && catalog.cases.Length > 0 && catalog.cases[0] != null
                            ? catalog.cases[0].id : "null");
                    catalog = null;
                }
            }
        }
        if (catalog == null)
        {
            text = null;
            Note("action-catalog-fallback", "action-case rejected: " + (actionCaseReason ?? "file missing"));
            path = Path.Combine(root, "cases.json");
            Require(File.Exists(path), "Runner must copy tests/gun-sync/cases.json to the run root.");
            text = File.ReadAllText(path);
            string parseFailure;
            catalog = ParseJsonSerialized<GunActionCatalog>(text, out parseFailure);
            if (parseFailure != null) parseErrorText = parseFailure;
            if (catalog == null || catalog.schema != 1 || catalog.cases == null)
            {
                throw new InvalidOperationException("Invalid action catalog: path=" + path
                    + " bytes=" + new FileInfo(path).Length
                    + " firstChar=" + (text.Length > 0 ? (int)text[0] : -1)
                    + " catalogNull=" + (catalog == null)
                    + " schema=" + (catalog == null ? -1 : catalog.schema)
                    + " casesNull=" + (catalog == null || catalog.cases == null)
                    + " caseId=" + request.caseId
                    + " parseError=" + (parseErrorText ?? "none"), parseError);
            }
        }
        Note("action-catalog", Path.GetFileName(path) + "/sha=" + CatalogSha256(text) + "/parser=fullserializer");
        foreach (GunActionCase candidate in catalog.cases)
            if (candidate.id == request.caseId) { actionCase = candidate; break; }
        Require(actionCase != null && actionCase.issue == request.issue, "Case/issue not in action catalog.");
        Require(Array.IndexOf(actionCase.gunIds, request.gunId) >= 0, "Gun outside selected case.");
        Require(Array.IndexOf(actionCase.variants, request.variant) >= 0, "Unknown action variant.");
        Require(Array.IndexOf(actionCase.ownerRoles, request.ownerRole) >= 0, "Owner role outside selected case.");
        foreach (GunActionBinding binding in actionCase.variantBindings)
            if (binding.variant == request.variant && binding.gunId == request.gunId)
            { actionBinding = binding; break; }
        Require(actionBinding != null, "This variant is not bound to this gunId.");
        Note("action-selection", request.caseId + "/" + request.variant + "/gun=" + request.gunId
            + "/resource=" + actionBinding.resourceIdentity);
    }

    private static string CatalogSha256(string text)
    {
        using (SHA256 sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text)))
                .Replace("-", "").ToLowerInvariant();
    }

    private static T ParseJsonSerialized<T>(string text, out string error) where T : class
    {
        error = null;
        try
        {
            fsData data = fsJsonParser.Parse(text);
            T value = null;
            fsResult result = new fsSerializer().TryDeserialize<T>(data, ref value);
            if (result.Failed)
            {
                error = result.FormattedMessages;
                return null;
            }
            return value;
        }
        catch (Exception e) { error = e.GetType().Name + ": " + e.Message; return null; }
    }

    private static string SerializeJsonSerialized(object value, out string error)
    {
        error = null;
        if (value == null) { error = "null value"; return null; }
        try
        {
            fsData data;
            fsResult result = new fsSerializer().TrySerialize(value.GetType(), value, out data);
            if (result.Failed) { error = result.FormattedMessages; return null; }
            return fsJsonPrinter.CompressedJson(data);
        }
        catch (Exception e) { error = e.GetType().Name + ": " + e.Message; return null; }
    }

    // Both peers call this after equipped, before sampling. Only A may create world actors.
    private IEnumerator PrepareActionWorld()
    {
        LoadActionSelection();
        var before = new HashSet<int>();
        foreach (AIActor actor in UnityEngine.Object.FindObjectsOfType<AIActor>())
            before.Add(actor.GetInstanceID());
        yield return Barrier("action-world-baseline");
        if (role == "A")
        {
            var prefabs = new List<AIActor>();
            var purposes = new List<string>();
            var health = new List<float>();
            BuildActionTargets(prefabs, purposes, health);
            actionWorld = new GunActionWorld {
                runId = request.runId, caseId = request.caseId, variant = request.variant,
                roomIndex = GameManager.Instance.Dungeon.data.rooms.IndexOf(player.CurrentRoom),
                targets = new GunActionTarget[prefabs.Count]
            };
            actionTargets = new AIActor[prefabs.Count];
            var occupied = new List<Vector2>();
            for (int i = 0; i < prefabs.Count; i++)
            {
                AIActor prefab = prefabs[i];
                Vector2 ideal = player.CenterPosition + new Vector2(5f, (i - (prefabs.Count - 1) * 0.5f) * 3f);
                Pathfinding.CellValidator validator = delegate(IntVector2 cell) {
                    Vector2 point = cell.ToCenterVector2();
                    if (Vector2.Distance(point, player.CenterPosition) < 2.5f) return false;
                    foreach (Vector2 used in occupied) if (Vector2.Distance(point, used) < 2.5f) return false;
                    return true;
                };
                IntVector2? cellPosition = player.CurrentRoom.GetNearestAvailableCell(ideal,
                    prefab.Clearance, prefab.PathableTiles, false, validator);
                Require(cellPosition.HasValue, "No legal native cell for target " + i + "; do not alter room/collision.");
                AIActor actor = AIActor.Spawn(prefab, cellPosition.Value, player.CurrentRoom,
                    true, AIActor.AwakenAnimationType.Default, true);
                Require(actor != null && actor.healthHaver != null, "Native target spawn failed: " + prefab.name);
                ownedObjects.Add(actor.gameObject);
                occupied.Add(actor.CenterPosition);
                if (health[i] > 0f)
                {
                    actor.healthHaver.SetHealthMaximum(health[i]);
                    actor.healthHaver.ForceSetCurrentHealth(health[i]);
                }
                actionTargets[i] = actor;
                actionWorld.targets[i] = new GunActionTarget {
                    guid = actor.EnemyGuid, name = prefab.name, purpose = purposes[i],
                    x = actor.CenterPosition.x, y = actor.CenterPosition.y,
                    hostInstanceId = actor.GetInstanceID(), health = actor.healthHaver.GetCurrentHealth()
                };
                Note("world-host-spawn", i + "/" + actor.EnemyGuid + "/" + prefab.name + "/"
                    + purposes[i] + "/health=" + actionWorld.targets[i].health
                    + "; native AIActor.Spawn; damage/collision/authority unchanged");
            }
            string worldJsonError;
            string worldJson = SerializeJsonSerialized(actionWorld, out worldJsonError);
            Require(worldJson != null, "World manifest serialize failed: " + worldJsonError);
            File.WriteAllText(Path.Combine(root, "gun-action-world.json"), worldJson);
        }
        yield return Barrier("action-world-created");
        if (role == "B")
        {
            string worldText = File.ReadAllText(Path.Combine(root, "gun-action-world.json"));
            string worldParseError;
            actionWorld = ParseJsonSerialized<GunActionWorld>(worldText, out worldParseError);
            Require(actionWorld != null, "World manifest parse failed: " + worldParseError);
            Require(actionWorld != null && actionWorld.runId == request.runId
                && actionWorld.caseId == request.caseId && actionWorld.variant == request.variant,
                "World manifest does not belong to this action.");
            Require(GameManager.Instance.Dungeon.data.rooms.IndexOf(player.CurrentRoom) == actionWorld.roomIndex,
                "Owner/observer are not in the same native room.");
            actionTargets = new AIActor[actionWorld.targets.Length];
            if (actionTargets.Length > 0)
            {
                // 目标由 A 端原生 AIActor.Spawn 生成；B 端看到的是产品的网络复制体。
                // 复制体是裸 Object.Instantiate 建的（src/EtgMultiplayerMod.cs 的 HandleEnemySpawn），
                // 不走原生房间注册，ParentRoom 恒为 null（产品注释亦写明：复制体没有原版 ParentRoom 注册）。
                // 这里只按 guid/距离/产品复制体标记匹配，不再要求 ParentRoom==player.CurrentRoom；
                // 房间一致性已由上面的 actionWorld.roomIndex 校验保证；25s 超时不放宽。
                float deadline = Time.realtimeSinceStartup + 25f;
                while (true)
                {
                    foreach (string peer in new string[] { "A", "B" })
                        if (File.Exists(Path.Combine(Path.Combine(root, peer), "fixture-error.txt")))
                            throw new InvalidOperationException("Peer fixture failed: " + peer);
                    if (TryBindActionTargets(before)) break;
                    if (Time.realtimeSinceStartup >= deadline)
                    {
                        NoteActionTargetCandidates(before, "timeout");
                        throw new TimeoutException("host target network replicas");
                    }
                    yield return null;
                }
                Note("ready", "host target network replicas");
            }
            for (int i = 0; i < actionTargets.Length; i++)
                Note("world-network-target", i + "/" + actionTargets[i].EnemyGuid
                    + "/localInstance=" + actionTargets[i].GetInstanceID()
                    + "/root=" + actionTargets[i].transform.root.name
                    + "/parentRoom=" + (actionTargets[i].ParentRoom != null ? "native" : "null")
                    + "; matched product replica; no observer-side construction");
        }
        actionWorldPrepared = true;
        yield return Barrier("action-world-ready");
    }

    // 产品复制体的判别：HandleEnemySpawn 给根对象 add NetworkEnemyReplica，并命名为 EtgmEnemy_<id>。
    // 用字符串查组件，避免 probe 对产品内部类型的编译依赖。
    private static bool LooksLikeProductReplica(AIActor candidate)
    {
        if (candidate == null) return false;
        Transform root = candidate.transform.root;
        if (root.GetComponent("NetworkEnemyReplica") != null) return true;
        if (root.name.StartsWith("EtgmEnemy_", StringComparison.Ordinal)) return true;
        return candidate.GetComponent("NetworkEnemyReplica") != null
            || candidate.name.StartsWith("EtgmEnemy_", StringComparison.Ordinal);
    }

    private bool TryBindActionTargets(HashSet<int> before)
    {
        var claimed = new HashSet<int>();
        for (int i = 0; i < actionTargets.Length; i++)
        {
            GunActionTarget expected = actionWorld.targets[i];
            AIActor best = null;
            float distance = Single.MaxValue;
            foreach (AIActor candidate in UnityEngine.Object.FindObjectsOfType<AIActor>())
            {
                if (candidate == null || before.Contains(candidate.GetInstanceID())
                    || claimed.Contains(candidate.GetInstanceID())
                    || candidate.EnemyGuid != expected.guid
                    || !LooksLikeProductReplica(candidate)) continue;
                float next = Vector2.Distance(candidate.CenterPosition, new Vector2(expected.x, expected.y));
                if (next < distance) { best = candidate; distance = next; }
            }
            if (best == null) return false;
            actionTargets[i] = best;
            claimed.Add(best.GetInstanceID());
        }
        return true;
    }

    // 超时只留 bounded 证据（最多 8 条候选），不改判定、不放宽时限。
    private void NoteActionTargetCandidates(HashSet<int> before, string reason)
    {
        int rows = 0;
        GunActionTarget expected = actionWorld.targets.Length > 0 ? actionWorld.targets[0] : null;
        foreach (AIActor candidate in UnityEngine.Object.FindObjectsOfType<AIActor>())
        {
            if (candidate == null) continue;
            bool isReplica = LooksLikeProductReplica(candidate);
            bool inBaseline = before.Contains(candidate.GetInstanceID());
            if (!inBaseline && !isReplica) continue;
            if (rows >= 8) break;
            Note("world-network-target-candidate", reason + "/" + candidate.name
                + "/guid=" + candidate.EnemyGuid
                + "/root=" + candidate.transform.root.name
                + "/replica=" + (isReplica ? 1 : 0)
                + "/before=" + (inBaseline ? 1 : 0)
                + "/parentRoom=" + (candidate.ParentRoom != null ? "native" : "null")
                + (expected != null
                    ? "/distance=" + Vector2.Distance(candidate.CenterPosition,
                        new Vector2(expected.x, expected.y)).ToString("F2", CultureInfo.InvariantCulture)
                    : string.Empty));
            rows++;
        }
        if (rows == 0) Note("world-network-target-candidate", reason + "/none");
    }

    private AIActor OrdinaryActionTarget()
    {
        AIActor prefab = EnemyDatabase.GetOrLoadByName("BulletMan");
        Require(prefab != null && prefab.IsNormalEnemy, "Native BulletMan target is unavailable.");
        return prefab;
    }

    private void BuildActionTargets(List<AIActor> prefabs, List<string> purposes, List<float> health)
    {
        string id = request.caseId;
        int count = 0;
        float targetHealth = 200f;
        if (id == "gun-sync/life-orb-soul" && request.variant != "empty-soul") { count = 1; targetHealth = 10f; }
        else if (id == "gun-sync/predator-lock") { count = 2; targetHealth = 500f; }
        else if (id == "gun-sync/punchout-stars")
        {
            count = request.variant == "stars-0" ? 0 : request.variant == "default" ? 5 : 3;
            targetHealth = 1f;
        }
        else if (id == "gun-sync/mimic-recovery"
            || (id == "gun-sync/mimic-cycle" && request.variant == "damage-release"))
        { count = 1; targetHealth = 1000f; }
        else if (id == "gun-sync/hover-constant" || id == "gun-sync/hover-lifetime")
        { count = 1; targetHealth = 2000f; }
        else if (id == "gun-sync/audio-player-impact")
        {
            // enemy 变体需要 1 个原生 AIActor；object/tile/air-end/default 不需要 AIActor 目标。
            count = request.variant == "enemy" ? 1 : 0;
            targetHealth = 500f;
        }
        if (id == "gun-sync/big-shotgun-reload")
        {
            Gun template = PickupObjectDatabase.GetById(601) as Gun;
            BigShotgunController controller = template.GetComponent<BigShotgunController>();
            Require(controller != null && controller.TargetEnemies.Length > 0, "Big Shotgun target binding missing.");
            if (request.variant != "nonmatching-control")
            {
                Require(Array.IndexOf(controller.TargetEnemies, actionBinding.enemyGuid) >= 0,
                    "Catalog target is not in native BigShotgun.TargetEnemies.");
                AIActor target = EnemyDatabase.GetOrLoadByGuid(actionBinding.enemyGuid);
                Require(target != null, "Native Big Shotgun target missing: " + actionBinding.enemyGuid);
                prefabs.Add(target); purposes.Add("matching"); health.Add(200f);
            }
            if (request.variant == "default" || request.variant == "nonmatching-control")
            {
                AIActor control = OrdinaryActionTarget();
                Require(Array.IndexOf(controller.TargetEnemies, control.EnemyGuid) < 0, "Negative target unexpectedly matches.");
                prefabs.Add(control); purposes.Add("nonmatching"); health.Add(200f);
            }
            return;
        }
        if (id == "gun-sync/enemy-gun-events")
        {
            AIActor prefab = String.IsNullOrEmpty(request.enemyGuid)
                ? EnemyDatabase.GetOrLoadByName(actionBinding.enemyClass == "BeholsterTentacleController"
                    ? "Beholster" : actionBinding.enemyName)
                : EnemyDatabase.GetOrLoadByGuid(request.enemyGuid);
            Require(prefab != null, "Enemy owner not resolvable; supply its actual enemyGuid: " + actionBinding.enemyName);
            if (actionBinding.enemyClass == "AIShooter")
            {
                AIShooter shooter = prefab.GetComponent<AIShooter>();
                Require(shooter != null && shooter.equippedGunId == request.gunId
                    && shooter.shouldUseGunReload == (actionBinding.shouldUseGunReload == 1)
                    && String.Equals(prefab.name, actionBinding.enemyName, StringComparison.OrdinalIgnoreCase),
                    "enemyGuid/name does not match catalog AIShooter/gun/reload binding.");
            }
            else
            {
                bool matched = false;
                foreach (BeholsterTentacleController tentacle in prefab.GetComponentsInChildren<BeholsterTentacleController>(true))
                    if (tentacle.name == actionBinding.enemyName && tentacle.GunId == request.gunId) matched = true;
                Require(matched, "enemyGuid has no matching native Beholster tentacle.");
            }
            prefabs.Add(prefab); purposes.Add("enemy-gun-owner"); health.Add(0f);
            return;
        }
        for (int i = 0; i < count; i++)
        {
            prefabs.Add(OrdinaryActionTarget());
            purposes.Add("context-" + i);
            health.Add(targetHealth);
        }
    }

    private IEnumerator RunActions()
    {
        Require(role == request.ownerRole, "Only the local owner may run gun actions.");
        LoadActionSelection();
        Require(actionWorldPrepared, "Core must call PrepareActionWorld on both peers before RunActions.");
        RememberActionGun(gun);
        Note("action-begin", request.caseId + "/" + request.variant + "; no product PASS emitted");
        switch (request.caseId)
        {
            case "gun-sync/cycle-magazine": yield return ActionMagazine(); break;
            case "gun-sync/cycle-sequence": yield return ActionSequence(); break;
            case "gun-sync/cycle-trick": yield return ActionTrick(); break;
            case "gun-sync/pose-lock": yield return ActionPoseLock(); break;
            case "gun-sync/pose-cooldown": yield return ActionPoseCooldown(); break;
            case "gun-sync/pose-hands": yield return ActionHands(); break;
            case "gun-sync/vfx-fire": yield return ActionFireVfx(); break;
            case "gun-sync/vfx-reload":
            case "gun-sync/casing-reload":
            case "gun-sync/reload-object": yield return ActionReloadVariants(); break;
            case "gun-sync/casing-host-client": yield return ActionCasing(); break;
            case "gun-sync/light-charge":
            case "gun-sync/charge-levels": yield return ActionChargeLevels(); break;
            case "gun-sync/light-steady": yield return ActionSteadyLight(); break;
            case "gun-sync/screen-gun-scope": yield return ActionScreen(); break;
            case "gun-sync/audio-core": yield return ActionAudioCore(); break;
            case "gun-sync/audio-custom": yield return ActionAudioCustom(); break;
            case "gun-sync/audio-duck": yield return ActionAudioDuck(); break;
            case "gun-sync/audio-player-impact": yield return ActionPlayerImpact(); break;
            case "gun-sync/charge-retire": yield return ActionRetire(false); break;
            case "gun-sync/beam-switch": yield return ActionBeam(); break;
            case "gun-sync/beam-reconnect": yield return ActionRetire(true); break;
            case "gun-sync/melee-hero": yield return ActionMelee(); break;
            case "gun-sync/atlas-synergy": yield return ActionAtlas(); break;
            case "gun-sync/atlas-control": yield return ActionAtlasControl(); break;
            case "gun-sync/dual-pair": yield return ActionDual(false); break;
            case "gun-sync/dual-break": yield return ActionDual(true); break;
            case "gun-sync/hover-constant":
            case "gun-sync/hover-lifetime": yield return ActionHover(); break;
            case "gun-sync/child-tachyon": yield return ActionChild(); break;
            case "gun-sync/child-gunderfury": yield return ActionGunderfury(); break;
            case "gun-sync/child-planet": yield return ActionPlanet(); break;
            case "gun-sync/reload-fossil": yield return ActionFossil(); break;
            case "gun-sync/reload-shovel": yield return ActionShovel(); break;
            case "gun-sync/life-orb-soul": yield return ActionLifeOrb(); break;
            case "gun-sync/big-shotgun-reload": yield return ActionBigShotgun(); break;
            case "gun-sync/punchout-stars": yield return ActionPunchout(); break;
            case "gun-sync/predator-lock": yield return ActionPredator(); break;
            case "gun-sync/mask-dialog": yield return ActionTalking(); break;
            case "gun-sync/mimic-cycle": yield return ActionMimic(false); break;
            case "gun-sync/mimic-recovery": yield return ActionMimic(true); break;
            case "gun-sync/enemy-gun-events": yield return ActionEnemyGun(); break;
            default: throw new InvalidOperationException("No native action dispatcher for " + request.caseId);
        }
        ReleaseFire();
        Note("action-end", request.caseId + "/" + request.variant + "; inspect native observations");
    }

    private void ActionStage(string value)
    {
        phase = value;
        Note("action-stage", value);
    }

    private Component ActionController(string type)
    {
        Type nativeType = AccessTools.TypeByName(type);
        Require(nativeType != null && gun != null, "Native controller type unavailable: " + type);
        Component result = gun.GetComponent(nativeType);
        Require(result != null, "Native controller not present on this gun instance: " + type);
        return result;
    }

    private void SetActionField(object target, string name, object value)
    {
        object before = Read(target, name);
        UnityEngine.Object unityTarget = target as UnityEngine.Object;
        bool isUnityTarget = target is UnityEngine.Object;
        restorers.Add(delegate {
            if (!isUnityTarget || unityTarget != null) Write(target, name, before);
        });
        Write(target, name, value);
        Note("setup-field", target.GetType().Name + "." + name + "="
            + Convert.ToString(value, CultureInfo.InvariantCulture) + "; previous="
            + Convert.ToString(before, CultureInfo.InvariantCulture) + "; this run; restored");
    }

    private void RememberActionGun(Gun value)
    {
        if (value == null || !actionRememberedGuns.Add(value)) return;
        int ammo = value.ammo;
        restorers.Add(delegate { if (value != null) value.ammo = ammo; });
        Note("native-gun-config", value.PickupObjectId + "/modules=" + ActionModules(value).Count
            + "/ammo=" + value.ammo + "/clip=" + value.ClipShotsRemaining
            + "/capacity=" + value.ClipCapacity + "/reload=" + value.AdjustedReloadTime
            + "/infinite=" + value.InfiniteAmmo);
    }

    private List<ProjectileModule> ActionModules(Gun value)
    {
        return value.Volley != null ? new List<ProjectileModule>(value.Volley.projectiles)
            : new List<ProjectileModule>(new ProjectileModule[] { value.DefaultModule });
    }

    private void PrimeActionGun(Gun value)
    {
        RememberActionGun(value);
        int before = value.ammo;
        value.ammo = value.AdjustedMaxAmmo;
        value.ForceImmediateReload(false);
        Note("setup-ammo", value.PickupObjectId + "/" + before + "->" + value.ammo
            + "; native immediate reload is setup only, not a reload sample");
    }

    private void StageActionClip(Gun value, int remaining)
    {
        RememberActionGun(value);
        IDictionary data = Read(value, "m_moduleData") as IDictionary;
        Require(data != null, "Native module data missing.");
        foreach (ProjectileModule module in ActionModules(value))
        {
            int capacity = module.GetModNumberOfShotsInClip(value.CurrentOwner);
            if (capacity <= 0 || module.ignoredForReloadPurposes) continue;
            Require(data.Contains(module), "Native active module has no shoot state.");
            object state = data[module];
            int clipped = Mathf.Clamp(remaining, 0, capacity);
            SetActionField(state, "numberShotsFired", capacity - clipped);
            SetActionField(state, "needsReload", clipped == 0);
        }
        Note("setup-clip", value.PickupObjectId + "/all-reload-modules/remaining=" + remaining
            + "; staged instance input, not a shot sample");
    }

    private void PressActionReload(Gun value)
    {
        Require(value != null && value.CurrentOwner == player, "Reload owner mismatch.");
        bool accepted = value.Reload();
        if (value.OnReloadPressed != null) value.OnReloadPressed(player, value, true);
        Note("input-reload", value.PickupObjectId + "/accepted=" + accepted
            + "/reloading=" + value.IsReloading + "/clip=" + value.ClipShotsRemaining
            + "; PlayerController reload-button order");
    }

    private IEnumerator FinishActionReload(Gun value)
    {
        float deadline = Time.realtimeSinceStartup + Mathf.Max(4f, value.AdjustedReloadTime * 4f + 1f);
        while (value != null && value.IsReloading && Time.realtimeSinceStartup < deadline) yield return null;
        if (value != null && value.IsReloading)
            Uncovered("Native reload has not ended inside the sample window; inspect reload observations.");
        yield return Hold(0.15f);
    }

    // A1: the monotonic id the product assigns to its next captured local 0x77 shot.  A zero
    // delta across the empty press is the "no shot was produced" owner evidence; read-only.
    private long SourceShotCount()
    {
        try { return Convert.ToInt64(Read(mod, "nextPlayerShotId")); }
        catch (Exception) { return -1L; }
    }

    private float ActionCooldown(Gun value)
    {
        if (value == null) return 0.1f;
        float duration = 0.05f;
        foreach (ProjectileModule module in ActionModules(value))
        {
            duration = Mathf.Max(duration, module.cooldownTime);
            if (module.shootStyle == ProjectileModule.ShootStyle.Burst)
                duration = Mathf.Max(duration, module.burstShotCount * module.burstCooldownTime + module.cooldownTime);
        }
        return duration + 0.08f;
    }

    private IEnumerator TapAction()
    {
        Require(gun != null && player.CurrentGun == gun, "Current native gun differs from action gun.");
        SetTrigger(true);
        yield return null;
        ReleaseFire();
        yield return Hold(ActionCooldown(gun));
    }

    private IEnumerator ShootActionOnce()
    {
        List<ProjectileModule> modules = ActionModules(gun);
        int index = modules.FindIndex(delegate(ProjectileModule module) {
            return module.shootStyle == ProjectileModule.ShootStyle.Charged && module.chargeProjectiles.Count > 0;
        });
        if (index >= 0)
        {
            float first = Single.MaxValue;
            foreach (ProjectileModule.ChargeProjectile charge in modules[index].chargeProjectiles)
                if (charge.Projectile != null) first = Mathf.Min(first, charge.ChargeTime);
            Require(first != Single.MaxValue, "No native charged projectile entry.");
            yield return HoldActionCharge(index, first + 0.06f);
            ReleaseFire();
            yield return Hold(ActionCooldown(gun));
        }
        else yield return TapAction();
    }

    private IEnumerator DrainActionClip(int remaining)
    {
        int original = gun.ClipShotsRemaining;
        Require(remaining >= 0 && remaining < original, "Native magazine drain target is not below the current clip.");
        float deadline = Time.realtimeSinceStartup + 75f;
        int presses = 0;
        while (gun != null && gun.ClipShotsRemaining > remaining && Time.realtimeSinceStartup < deadline)
        {
            yield return ShootActionOnce();
            presses++;
            if (gun.IsReloading) break;
        }
        Note("native-magazine-drain", "from=" + original + "/target=" + remaining
            + "/actual=" + (gun == null ? -1 : gun.ClipShotsRemaining) + "/presses=" + presses);
        if (gun != null && gun.ClipShotsRemaining > remaining && !gun.IsReloading)
            Uncovered("Magazine drain did not reach its requested boundary inside 75s.");
    }

    private IEnumerator HoldActionCharge(int moduleIndex, float nativeTime)
    {
        List<ProjectileModule> modules = ActionModules(gun);
        Require(moduleIndex >= 0 && moduleIndex < modules.Count
            && modules[moduleIndex].shootStyle == ProjectileModule.ShootStyle.Charged,
            "Selected runtime module is not charged.");
        ProjectileModule module = modules[moduleIndex];
        IDictionary states = Read(gun, "m_moduleData") as IDictionary;
        Require(states != null && states.Contains(module), "Charge module state unavailable.");
        object state = states[module];
        SetTrigger(true);
        float deadline = Time.realtimeSinceStartup + Mathf.Max(8f, nativeTime * 5f + 3f);
        while (Convert.ToSingle(Read(state, "chargeTime")) < nativeTime && Time.realtimeSinceStartup < deadline)
        {
            if (Convert.ToBoolean(Read(state, "chargeFired")))
            {
                Note("charge-auto-fire", "module=" + moduleIndex + "/maxChargeTime=" + module.maxChargeTime);
                break;
            }
            yield return null;
        }
        float actual = Convert.ToSingle(Read(state, "chargeTime"));
        Note("native-charge-time", "module=" + moduleIndex + "/requested=" + nativeTime
            + "/actual=" + actual + "/multiplier="
            + player.stats.GetStatValue(PlayerStats.StatType.ChargeAmountMultiplier));
        if (actual < nativeTime && !Convert.ToBoolean(Read(state, "chargeFired")))
            Uncovered("Native charge did not reach requested input time; inspect local input/readiness.");
    }

    private CustomSynergyType EnableActionSynergy(int raw)
    {
        CustomSynergyType value = (CustomSynergyType)raw;
        if (!player.CustomEventSynergies.Contains(value))
        {
            player.CustomEventSynergies.Add(value);
            actionSynergies.Add(value);
            PlayerController owner = player;
            restorers.Add(delegate { if (owner != null) owner.CustomEventSynergies.Remove(value); });
        }
        Note("setup-synergy", raw + "/" + value
            + "; native player custom-event gate; real controller consumes; no prefab change");
        return value;
    }

    private void DisableActionSynergy(CustomSynergyType value)
    {
        if (actionSynergies.Remove(value)) player.CustomEventSynergies.Remove(value);
        Note("input-synergy-end", value + "/nativeActive=" + player.HasActiveBonusSynergy(value));
        if (player.HasActiveBonusSynergy(value))
            Uncovered("Inventory still satisfies synergy " + value + "; loss-of-synergy phase not established.");
    }

    private bool ActionSynergyStatsActive(CustomSynergyType value)
    {
        return player != null && player.stats != null && player.stats.ActiveCustomSynergies != null
            && player.stats.ActiveCustomSynergies.Contains(value);
    }

    private void LoseActionSynergyInventory(CustomSynergyType value, List<Gun> granted)
    {
        if (granted == null) return;
        foreach (Gun target in granted)
        {
            if (target == null) continue;
            int gunId = target.PickupObjectId;
            player.inventory.RemoveGunFromInventory(target);
            List<string> remaining = new List<string>();
            foreach (Gun owned in player.inventory.AllGuns) remaining.Add(owned.PickupObjectId.ToString());
            Note("input-synergy-loss-remove", "value=" + (int)value + "/gunId=" + gunId
                + "/remainingInventoryGunIds=" + string.Join(",", remaining.ToArray())
                + "/currentGun=" + (player.CurrentGun == null ? -1 : player.CurrentGun.PickupObjectId)
                + "/nativeActive=" + (player.HasActiveBonusSynergy(value) ? "true" : "false")
                + "/statsActive=" + (ActionSynergyStatsActive(value) ? "true" : "false"));
        }
    }

    private void WithdrawActionSynergyGate(CustomSynergyType value)
    {
        if (actionSynergies.Remove(value)) player.CustomEventSynergies.Remove(value);
        Note("input-synergy-gate-withdraw", "value=" + (int)value
            + "/customEvent=" + (player.CustomEventSynergies.Contains(value) ? "true" : "false")
            + "/nativeActive=" + (player.HasActiveBonusSynergy(value) ? "true" : "false")
            + "/statsActive=" + (ActionSynergyStatsActive(value) ? "true" : "false"));
    }

    private IEnumerator DamageActionPlayer()
    {
        yield return Wait("normal player damage vulnerability", delegate {
            return player != null && !player.healthHaver.IsDead && player.healthHaver.IsVulnerable;
        }, 12f);
        float before = player.healthHaver.GetCurrentHealth();
        player.healthHaver.ApplyDamage(0.5f, Vector2.zero, "GunSyncFixture input",
            CoreDamageTypes.None, DamageCategory.Normal, false, null, false);
        Note("input-damage", "normal HealthHaver.ApplyDamage(0.5)/before=" + before
            + "/after=" + player.healthHaver.GetCurrentHealth() + "; no invulnerability override");
        yield return Hold(0.5f);
    }

    private IEnumerator DropActionGun(Gun value)
    {
        ReleaseFire();
        DebrisObject dropped = player.ForceDropGun(value);
        if (dropped == null)
        {
            Note("native-drop-refused", value.PickupObjectId + "; native permission retained");
            Uncovered("Requested drop was refused by native CanActuallyBeDropped; no drop cleanup sample.");
        }
        else
        {
            ownedObjects.Add(dropped.gameObject);
            Note("input-drop", value.PickupObjectId + "/native ForceDropGun");
        }
        yield return Hold(1f);
        gun = player.CurrentGun;
    }

    private bool LiveActionTarget(AIActor target)
    {
        return target != null && target.healthHaver != null && !target.healthHaver.IsDead && !target.IsGone;
    }

    private void AimActionTarget(AIActor target)
    {
        Require(LiveActionTarget(target), "Native action target no longer exists.");
        Vector2 offset = target.specRigidbody.UnitCenter - player.CenterPosition;
        SetAim(offset.x, offset.y);
    }

    private IEnumerator FireAtActionTarget(AIActor target, float maximumSeconds, bool untilDead)
    {
        float deadline = Time.realtimeSinceStartup + maximumSeconds;
        while (LiveActionTarget(target) && Time.realtimeSinceStartup < deadline)
        {
            if (gun == null || player.CurrentGun != gun) break;
            AimActionTarget(target);
            yield return ShootActionOnce();
            if (!untilDead) break;
        }
        ReleaseFire();
        Note("native-target-after", target == null ? "removed" : target.EnemyGuid
            + "/health=" + target.healthHaver.GetCurrentHealth() + "/gone=" + target.IsGone);
    }

    private void WriteActionHandoff(string operation, Gun source, Component mimic)
    {
        var inventory = new List<int>();
        foreach (Gun owned in player.inventory.AllGuns) inventory.Add(owned.PickupObjectId);
        var extra = new List<object>();
        if (gun != null) gun.MidGameSerialize(extra);
        var extraTypes = new List<string>();
        var extraValues = new List<string>();
        foreach (object value in extra)
        {
            extraTypes.Add(value == null ? "<null>" : value.GetType().FullName);
            extraValues.Add(Convert.ToString(value, CultureInfo.InvariantCulture));
        }
        var handoff = new GunActionHandoff {
            runId = request.runId, caseId = request.caseId, variant = request.variant,
            ownerRole = request.ownerRole, operation = operation,
            gunId = gun == null ? -1 : gun.PickupObjectId,
            sourceGunId = source == null ? -1 : source.PickupObjectId,
            sourceInventoryIndex = source == null ? -1 : player.inventory.AllGuns.IndexOf(source),
            sourceReferenceOwned = source != null && player.inventory.AllGuns.Contains(source)
                && (mimic == null || object.ReferenceEquals(Read(mimic, "m_sourceGun"), source)),
            inventoryGunIds = inventory.ToArray(),
            nativeExtraTypes = extraTypes.ToArray(), nativeExtraValues = extraValues.ToArray(),
            mimicImplementsInheritable = mimic is IGunInheritable,
            ammo = gun == null ? 0 : gun.ammo, clip = gun == null ? 0 : gun.ClipShotsRemaining,
            nativeInitialized = mimic != null && Convert.ToBoolean(Read(mimic, "m_initialized")),
            gunLocked = player.inventory.GunLocked.Value,
            damageDealt = mimic == null ? 0f : Convert.ToSingle(Read(mimic, "m_damageDealt")),
            damageRequired = mimic == null ? 0f : Convert.ToSingle(Read(mimic, "DamageRequired")),
            reconnectExecuted = false,
            nextAction = "Owning runner must restart/reconnect its own peer, retain this run/candidate identity, "
                + "then observe old-operation retirement and one new native input. "
                + "Existing live orchestration: tests/run_real_play_probe.ps1 and tests/ProbeRecoveryRestart.ps1; "
                + "tests/test_probe_recovery_restart.ps1 only validates its restart contract. "
                + "Those entries are not automatically a live two-peer gun fixture."
        };
        File.WriteAllText(Path.Combine(output, "reconnect-handoff.json"), JsonUtility.ToJson(handoff, true));
        Note("reconnect-handoff", operation + "; process control not performed");
        Uncovered("Actual disconnect/reconnect/recovery was not executed by the action layer. "
            + "Use reconnect-handoff.json with the owning runner; no reconnect acceptance claimed.");
    }

    private IEnumerator ActionMagazine()
    {
        string variant = request.variant;
        PrimeActionGun(gun);
        if (variant == "default" || variant == "single")
        {
            ActionStage("magazine-single");
            yield return ShootActionOnce();
        }
        if (variant == "default" || variant == "sustained")
        {
            ActionStage("magazine-sustained");
            yield return FireFor(Mathf.Max(1f, request.seconds));
        }
        if (variant == "default" || variant == "half-reload")
        {
            PrimeActionGun(gun);
            ActionStage("magazine-half-reload");
            yield return DrainActionClip(Mathf.Max(0, gun.ClipShotsRemaining / 2));
            PressActionReload(gun);
            yield return FinishActionReload(gun);
        }
        if (variant == "default" || variant == "empty-reload")
        {
            PrimeActionGun(gun);
            ActionStage("magazine-empty-reload");
            yield return DrainActionClip(0);
            yield return Hold(0.1f);
            PressActionReload(gun);
            yield return FinishActionReload(gun);
        }
        if (variant == "default" || variant == "reload-interrupt")
        {
            PrimeActionGun(gun);
            ActionStage("magazine-reload-interrupt");
            yield return ShootActionOnce();
            PressActionReload(gun);
            yield return Hold(Mathf.Max(0.05f, gun.AdjustedReloadTime * 0.25f));
            yield return SwitchAwayAndBack();
        }
        if (variant == "default")
        {
            // A1 empty-click negative control (momus 口径): put the owner's own game in the
            // out-of-ammo state for this stage only, press/release fire, and record the native
            // readings.  The receiver-side diagnostic is not a judgement input here.
            ActionStage("magazine-empty-click");
            PrimeActionGun(gun);
            int emptyAttacksBefore = AttackResultCount(Gun.AttackResult.Empty);
            long shotsBefore = SourceShotCount();
            SetActionField(gun, "ammo", 0);
            StageActionClip(gun, 0);
            Note("empty-click-setup", "gun=" + gun.PickupObjectId + "/ammo=" + gun.ammo
                + "/clip=" + gun.ClipShotsRemaining + "; instance input staged for this stage only, restored");
            SetTrigger(true);
            yield return null;
            bool firingDuringPress = gun.IsFiring;
            ReleaseFire();
            yield return Hold(0.2f);
            int emptyAttacks = AttackResultCount(Gun.AttackResult.Empty) - emptyAttacksBefore;
            long shotsAfter = SourceShotCount();
            bool firingAfterRelease = gun.IsFiring;
            bool emptyClickObserved = emptyAttacks > 0 && !firingDuringPress && !firingAfterRelease
                && shotsAfter == shotsBefore;
            Note("empty-click-negative", "gun=" + gun.PickupObjectId
                + "/attack-empty=" + emptyAttacks
                + "/isFiring=" + firingDuringPress + "->" + firingAfterRelease
                + "/local-shots=" + shotsBefore + "->" + shotsAfter
                + "/prepped=" + gun.IsPreppedForThrow
                + "/ammo=" + gun.ammo + "/clip=" + gun.ClipShotsRemaining
                + "/observed=" + emptyClickObserved
                + "; owner native evidence (AttackResult/IsFiring/shot count), receiver counter diagnostic only");
            if (!emptyClickObserved)
                Uncovered("Empty-click negative control lacked the native readings (attack-empty="
                    + emptyAttacks + ", isFiring=" + firingDuringPress + "->" + firingAfterRelease
                    + ", local-shots=" + shotsBefore + "->" + shotsAfter + ").");
            PrimeActionGun(gun);
            Note("empty-click-restored", "ammo=" + gun.ammo + "/clip=" + gun.ClipShotsRemaining
                + "; native setup restore, no product acceptance claimed");
        }
    }

    private IEnumerator ActionSequence()
    {
        int count = 1;
        foreach (ProjectileModule module in ActionModules(gun))
        {
            int entries = module.projectiles == null ? 1 : module.projectiles.Count;
            int groups = 0;
            if (module.orderedGroupCounts != null)
                foreach (int group in module.orderedGroupCounts) groups += group;
            count = Math.Max(count, Math.Max(entries, groups));
            Note("native-sequence-config", module.sequenceStyle + "/entries=" + entries
                + "/groups=" + groups + "/burst=" + module.burstShotCount);
        }
        Require(count <= 128, "Sequence exceeds bounded action input; split this resource before running.");
        PrimeActionGun(gun);
        for (int round = 0; round < 2; round++)
        {
            ActionStage("sequence-round-" + round);
            for (int i = 0; i < count; i++)
            {
                Note("sequence-input-index", i.ToString());
                yield return ShootActionOnce();
            }
            if (round == 0)
            {
                PressActionReload(gun);
                yield return FinishActionReload(gun);
            }
        }
    }

    private IEnumerator ActionTrick()
    {
        Require(gun.IsTrickGun, "Selected resource does not enable native IsTrickGun.");
        PrimeActionGun(gun);
        ActionStage("trick-base");
        Note("native-trick-mode", gun.idleAnimation + "/" + gun.shootAnimation);
        yield return ShootActionOnce();
        PressActionReload(gun);
        yield return FinishActionReload(gun);
        ActionStage("trick-after-reload");
        Note("native-trick-mode", gun.idleAnimation + "/" + gun.shootAnimation);
        yield return ShootActionOnce();
    }

    private IEnumerator ActionPoseLock()
    {
        PrimeActionGun(gun);
        ActionStage("pose-aim-sweep");
        Note("native-pose-config", "preventRotation=" + gun.preventRotation
            + "/LockedHorizontalOnCharge=" + gun.LockedHorizontalOnCharge);
        if (gun.LockedHorizontalOnCharge)
        {
            List<ProjectileModule> modules = ActionModules(gun);
            int index = modules.FindIndex(delegate(ProjectileModule m) {
                return m.shootStyle == ProjectileModule.ShootStyle.Charged;
            });
            Require(index >= 0, "Horizontal charge lock has no charged module.");
            yield return HoldActionCharge(index, 0.2f);
        }
        Vector2[] aims = { new Vector2(6f, 0f), new Vector2(1f, 6f),
            new Vector2(-6f, 1f), new Vector2(-1f, -6f), new Vector2(6f, -1f) };
        foreach (Vector2 aim in aims) { SetAim(aim.x, aim.y); yield return Hold(0.35f); }
        if (gun.LockedHorizontalOnCharge) ReleaseFire();
        else yield return ShootActionOnce();
        yield return Hold(ActionCooldown(gun));
        yield return SwitchAwayAndBack();
    }

    private IEnumerator ActionPoseCooldown()
    {
        Require(gun.DisablesRendererOnCooldown, "Gun does not bind cooldown renderer suppression.");
        PrimeActionGun(gun);
        ActionStage("cooldown-native-fire");
        yield return ShootActionOnce();
        yield return Hold(Mathf.Max(1f, request.seconds));
        ActionStage("cooldown-switch");
        yield return SwitchAwayAndBack();
    }

    private IEnumerator ActionHands()
    {
        PrimeActionGun(gun);
        ActionStage("hands-held");
        SetAim(5f, 0f); yield return Hold(0.4f);
        SetAim(-5f, 0f); yield return Hold(0.4f);
        if (request.variant == "default" || request.variant == "stow")
        {
            yield return ShootActionOnce();
            yield return SwitchAwayAndBack();
        }
        if (request.variant == "damage-broken"
            || (request.variant == "default" && gun.GetComponent<OnGunDamagedModifier>() != null))
        {
            ActionStage("hands-native-damage");
            yield return DamageActionPlayer();
            Note("native-hand-state", "additional=" + gun.additionalHandState
                + "/ammo=" + gun.ammo + "/broken=" + gun.GetComponent<OnGunDamagedModifier>().Broken);
            yield return Hold(1f);
        }
        if (request.variant == "ammo-depleted")
        {
            ActionStage("hands-native-depletion");
            SetActionField(gun, "ammo", 1);
            StageActionClip(gun, 1);
            yield return ShootActionOnce();
            yield return Hold(1f);
        }
    }

    private IEnumerator ActionFireVfx()
    {
        PrimeActionGun(gun);
        if (request.variant == "default" || request.variant == "fire")
        {
            ActionStage("vfx-normal-fire");
            yield return ShootActionOnce();
        }
        if (request.variant == "default" || request.variant == "final-round")
        {
            PrimeActionGun(gun);
            StageActionClip(gun, 1);
            ActionStage("vfx-final-round");
            yield return ShootActionOnce();
        }
        if (request.variant == "critical" || (request.variant == "default" && gun.CanCriticalFire))
        {
            Require(gun.CanCriticalFire, "Resource does not bind critical fire.");
            PrimeActionGun(gun);
            SetActionField(gun, "CriticalChance", 1f);
            ActionStage("vfx-critical-fire");
            yield return ShootActionOnce();
        }
    }

    private IEnumerator ActionReloadVariants()
    {
        string variant = request.variant;
        bool all = variant == "default" || variant.StartsWith("casing-config-", StringComparison.Ordinal);
        string[] stages = all ? new string[] { "half-reload", "empty-reload", "reload-interrupt" }
            : new string[] { variant };
        Note("native-casing-config", "shell=" + (gun.shellCasing == null ? "<none>" : gun.shellCasing.name)
            + "/fire=" + gun.shellsToLaunchOnFire + "/fireDelay=" + gun.shellCasingOnFireFrameDelay
            + "/reload=" + gun.shellsToLaunchOnReload + "/reloadFrame=" + gun.reloadShellLaunchFrame
            + "/clip=" + (gun.clipObject == null ? "<none>" : gun.clipObject.name)
            + "/clips=" + gun.clipsToLaunchOnReload + "/clipFrame=" + gun.reloadClipLaunchFrame);
        foreach (string stage in stages)
        {
            PrimeActionGun(gun);
            StageActionClip(gun, stage == "empty-reload" ? 0 : Math.Max(0, gun.ClipCapacity / 2));
            ActionStage(stage);
            PressActionReload(gun);
            if (stage == "reload-interrupt")
            {
                yield return Hold(Mathf.Max(0.04f, gun.AdjustedReloadTime * 0.25f));
                yield return SwitchAwayAndBack();
            }
            else yield return FinishActionReload(gun);
        }
    }

    private IEnumerator ActionCasing()
    {
        PrimeActionGun(gun);
        ActionStage("casing-" + request.ownerRole);
        Note("native-casing-config", "shell=" + (gun.shellCasing == null ? "<none>" : gun.shellCasing.name)
            + "/count=" + gun.shellsToLaunchOnFire + "/delayFrames=" + gun.shellCasingOnFireFrameDelay);
        if (request.variant != "sustained") yield return ShootActionOnce();
        if (request.variant != "single") yield return FireFor(Mathf.Max(1f, request.seconds));
    }

    private IEnumerator ChargeActionSample(int moduleIndex, int levelIndex, bool before)
    {
        PrimeActionGun(gun);
        ProjectileModule module = ActionModules(gun)[moduleIndex];
        Require(levelIndex >= 0 && levelIndex < module.chargeProjectiles.Count, "Charge level absent at runtime.");
        float threshold = module.chargeProjectiles[levelIndex].ChargeTime;
        if (before && threshold <= 0f)
        { Note("na", "No pre-threshold input exists before charge time zero."); yield break; }
        float gap = threshold;
        if (before && levelIndex > 0) gap = threshold - module.chargeProjectiles[levelIndex - 1].ChargeTime;
        if (!before && levelIndex + 1 < module.chargeProjectiles.Count)
            gap = module.chargeProjectiles[levelIndex + 1].ChargeTime - threshold;
        float margin = Mathf.Min(0.075f, Mathf.Max(0.001f, gap * 0.25f));
        float target = before ? Mathf.Max(0f, threshold - margin) : threshold + margin;
        ActionStage("charge-m" + moduleIndex + "-l" + levelIndex + (before ? "-before" : "-after"));
        Note("charge-boundary-input", "threshold=" + threshold + "/targetNativeTime=" + target
            + "/properties=" + module.chargeProjectiles[levelIndex].UsedProperties
            + "/wwise=" + module.chargeProjectiles[levelIndex].AdditionalWwiseEvent);
        yield return HoldActionCharge(moduleIndex, target);
        float actual = Convert.ToSingle(Read(((IDictionary)Read(gun, "m_moduleData"))[module], "chargeTime"));
        if (before && actual >= threshold)
            Uncovered("Frame quantization crossed requested pre-threshold charge sample; repeat at a lower input time.");
        ReleaseFire();
        yield return Hold(ActionCooldown(gun));
    }

    private int LongestActionCharge(out float time)
    {
        int index = -1;
        time = 0f;
        List<ProjectileModule> modules = ActionModules(gun);
        for (int i = 0; i < modules.Count; i++)
        {
            if (modules[i].shootStyle != ProjectileModule.ShootStyle.Charged) continue;
            foreach (ProjectileModule.ChargeProjectile charge in modules[i].chargeProjectiles)
                if (index < 0 || charge.ChargeTime > time) { index = i; time = charge.ChargeTime; }
        }
        return index;
    }

    private IEnumerator ActionChargeLevels()
    {
        string variant = request.variant;
        if (variant.StartsWith("module-", StringComparison.Ordinal))
        {
            ProjectileModule module = ActionModules(gun)[actionBinding.moduleIndex];
            Require(Mathf.Abs(module.chargeProjectiles[actionBinding.levelIndex].ChargeTime - actionBinding.chargeTime) < 0.001f,
                "Catalog/native charge threshold differs.");
            yield return ChargeActionSample(actionBinding.moduleIndex, actionBinding.levelIndex,
                variant.EndsWith("-before", StringComparison.Ordinal));
            yield break;
        }
        if (variant == "default")
        {
            List<ProjectileModule> modules = ActionModules(gun);
            for (int m = 0; m < modules.Count; m++)
            {
                if (modules[m].shootStyle != ProjectileModule.ShootStyle.Charged) continue;
                for (int l = 0; l < modules[m].chargeProjectiles.Count; l++)
                {
                    if (modules[m].chargeProjectiles[l].ChargeTime > 0f) yield return ChargeActionSample(m, l, true);
                    yield return ChargeActionSample(m, l, false);
                }
            }
        }
        float longest;
        int index = LongestActionCharge(out longest);
        Require(index >= 0, "No runtime charge levels on selected resource.");
        if (variant == "default" || variant == "full-charge")
        {
            PrimeActionGun(gun);
            ActionStage("charge-full");
            yield return HoldActionCharge(index, longest + 0.2f);
            ReleaseFire();
            yield return Hold(ActionCooldown(gun));
        }
        if (variant == "default" || variant == "cancel-switch")
        {
            PrimeActionGun(gun);
            ActionStage("charge-cancel-switch");
            yield return HoldActionCharge(index, Mathf.Max(0.05f, longest * 0.65f));
            yield return SwitchAwayAndBack();
        }
    }

    private IEnumerator ActionSteadyLight()
    {
        Require(gun.light != null, "Selected resource does not have a native Gun.light.");
        PrimeActionGun(gun);
        ActionStage("steady-light-held");
        Note("native-light", gun.light.name + "/base=" + gun.baseLightIntensity);
        yield return Hold(1f);
        yield return FireFor(Mathf.Max(1f, request.seconds));
        if (request.variant == "default" || request.variant == "switch") yield return SwitchAwayAndBack();
        if (request.variant == "default" || request.variant == "drop") yield return DropActionGun(gun);
    }

    private IEnumerator ActionScreen()
    {
        PrimeActionGun(gun);
        ActionStage("gun-screen-scope");
        Note("scope", "Native gun-triggered camera/vibration only; no private camera replication assumed.");
        if (request.gunId == 37) yield return ShootActionOnce();
        else yield return FireFor(Mathf.Max(1f, request.seconds));
        if (request.variant != "release") yield return SwitchAwayAndBack();
    }

    private IEnumerator ActionAudioCore()
    {
        string variant = request.variant;
        PrimeActionGun(gun);
        if (variant == "default" || variant == "single") { ActionStage("audio-single"); yield return ShootActionOnce(); }
        if (variant == "default" || variant == "sustained")
        { ActionStage("audio-sustained"); yield return FireFor(Mathf.Max(1f, request.seconds)); }
        if (variant == "default" || variant == "reload")
        {
            PrimeActionGun(gun); StageActionClip(gun, 0);
            ActionStage("audio-reload"); PressActionReload(gun); yield return FinishActionReload(gun);
        }
        if (variant == "default" || variant == "empty")
        {
            SetActionField(gun, "ammo", 0);
            ActionStage("audio-empty"); yield return TapAction();
            PrimeActionGun(gun);
        }
        if (variant == "default" || variant == "charge-cancel")
        {
            float chargeTime;
            int index = LongestActionCharge(out chargeTime);
            if (index >= 0)
            {
                ActionStage("audio-charge-cancel");
                yield return HoldActionCharge(index, Mathf.Max(0.1f, chargeTime * 0.6f));
                yield return SwitchAwayAndBack();
            }
            else Note("na", "This resource has no charge-loop branch.");
        }
        if (variant == "default" || variant == "switch") yield return SwitchAwayAndBack();
        Note("manual-review", "Wwise PostEvent observations require actual output/listening; API call alone is not audio acceptance.");
    }

    // #250 audio-player-impact：owner 端真实开火，命中 enemy/object/tile 三种实际 impact 调用；
    // air-end 是负例，§8.0 未回填前显式 UNCOVERED，不用 tile 正例顶替。
    private IEnumerator ActionPlayerImpact()
    {
        Require(gun != null && player.CurrentGun == gun, "Impact action requires the selected current gun.");
        PrimeActionGun(gun);
        string variant = request.variant;
        if (variant == "enemy")
        {
            Require(actionTargets.Length > 0 && LiveActionTarget(actionTargets[0]),
                "Impact enemy variant requires one native AIActor target.");
            ActionStage("impact-enemy");
            for (int shot = 0; shot < 2 && LiveActionTarget(actionTargets[0]); shot++)
            {
                AimActionTarget(actionTargets[0]);
                yield return ShootActionOnce();
                yield return Hold(ActionCooldown(gun));
            }
            Note("impact-scenario", "enemy/target=" + actionTargets[0].EnemyGuid
                + "/health=" + actionTargets[0].healthHaver.GetCurrentHealth()
                + "/nativeProjectileCollision; damage/collision unchanged");
        }
        else if (variant == "object")
        {
            GameObject target = CreatePlayerImpactObjectTarget();
            if (target == null)
            {
                Uncovered("audio-player-impact/object: no native MinorBreakable/FlippableCover template on the loaded floor; object positive control not built.");
            }
            else
            {
                ActionStage("impact-object");
                string objectName = target.name;
                Vector3 objectPosition = target.transform.position;
                for (int shot = 0; shot < 2; shot++)
                {
                    if (target == null) break;
                    Vector2 delta = (Vector2)target.transform.position - player.CenterPosition;
                    SetAim(delta.x, delta.y);
                    yield return ShootActionOnce();
                    yield return Hold(ActionCooldown(gun));
                }
                Note("impact-scenario", "object/fixture-built native breakable clone=" + objectName
                    + "/pos=" + objectPosition.x.ToString("F2", CultureInfo.InvariantCulture)
                    + "," + objectPosition.y.ToString("F2", CultureInfo.InvariantCulture)
                    + "; fixture-owned and destroyed at finish");
            }
        }
        else if (variant == "tile")
        {
            ActionStage("impact-tile");
            for (int shot = 0; shot < 2; shot++)
            {
                SetAim(12f, 0f);
                yield return ShootActionOnce();
                yield return Hold(ActionCooldown(gun));
            }
            Note("impact-scenario", "tile/horizontal room boundary; no AIActor/object target spawned");
        }
        else if (variant == "air-end")
        {
            Uncovered("audio-player-impact/air-end: §8.0 只读确认的可达无 impact 终止构造尚未回填；不得用 tile 正例顶替，需 sisyphus 书面同意 UNCOVERED。");
            Note("impact-scenario", "air-end/uncovered; no shot executed and no tile substitute");
            yield return Hold(0.5f);
        }
        else if (variant == "default")
        {
            ActionStage("impact-default");
            SetAim(6f, 0f);
            yield return ShootActionOnce();
            yield return Hold(1.5f);
            Note("impact-scenario", "default/admission single shot to world; no explicit target");
        }
        else throw new InvalidOperationException("Unknown audio-player-impact variant: " + variant);
        ReleaseFire();
        yield return Hold(1f);
        Note("manual-review", "impact source ground truth is the native PostEvent stream (wwise-post rows); no product PASS emitted.");
    }

    // fixture 自建 object 正控：克隆已加载楼层上的原生 MinorBreakable/FlippableCover 到玩家前方，
    // 由原生碰撞/伤害路径响应；结束由 ownedObjects 统一 Destroy，不改伤害/碰撞/权限。
    private GameObject CreatePlayerImpactObjectTarget()
    {
        GameObject template = null;
        foreach (MinorBreakable candidate in UnityEngine.Object.FindObjectsOfType<MinorBreakable>())
            if (candidate != null && candidate.specRigidbody != null) { template = candidate.gameObject; break; }
        if (template == null)
            foreach (FlippableCover candidate in UnityEngine.Object.FindObjectsOfType<FlippableCover>())
                if (candidate != null && candidate.specRigidbody != null) { template = candidate.gameObject; break; }
        if (template == null) return null;
        Vector2 ideal = player.CenterPosition + new Vector2(2.6f, 0f);
        IntVector2? cell = player.CurrentRoom.GetNearestAvailableCell(ideal, new IntVector2(1, 1), CellTypes.FLOOR, false,
            delegate(IntVector2 candidate) {
                return Vector2.Distance(candidate.ToCenterVector2(), player.CenterPosition) > 1.5f;
            });
        Vector2 position = cell.HasValue ? cell.Value.ToCenterVector2() : ideal;
        GameObject clone = UnityEngine.Object.Instantiate(template);
        clone.name = "EtgmImpactObjectTarget_" + request.runId;
        clone.transform.position = new Vector3(position.x, position.y, 0f);
        clone.SetActive(true);
        ownedObjects.Add(clone);
        Note("world-impact-object", "template=" + template.name + "/nativeClone=1/pos="
            + position.x.ToString("F2", CultureInfo.InvariantCulture) + ","
            + position.y.ToString("F2", CultureInfo.InvariantCulture)
            + "; fixture-owned, destroyed at finish");
        return clone;
    }

    private IEnumerator ActionAudioCustom()
    {
        if (request.gunId != 577) { yield return ActionSequence(); yield break; }
        Component controller = ActionController("RechargeGunModifier");
        PrimeActionGun(gun); StageActionClip(gun, 0);
        ActionStage("audio-recharge-repeated-press");
        PressActionReload(gun);
        float spacing = Mathf.Max(0.025f, gun.AdjustedReloadTime / 8f);
        for (int i = 0; i < 3; i++)
        {
            yield return Hold(spacing);
            if (!gun.IsReloading) { Note("native-reload-ended", "No extra recharge press injected after completion."); break; }
            PressActionReload(gun);
            Note("native-recharge-counter", Convert.ToString(Read(controller, "m_counter")));
        }
        yield return FinishActionReload(gun);
        yield return ShootActionOnce();
    }

    private IEnumerator ActionAudioDuck()
    {
        Require(gun.lowersAudioWhileFiring, "This resource does not enable lowersAudioWhileFiring.");
        PrimeActionGun(gun);
        ActionStage("audio-duck-start");
        SetTrigger(true); yield return Hold(Mathf.Max(1f, request.seconds));
        if (request.variant == "switch") yield return SwitchAwayAndBack();
        else { ReleaseFire(); yield return Hold(1f); }
        Note("manual-review", "Observe native mixing recovery; this is ducking, not a gun-specific BGM track.");
    }

    private IEnumerator ActionRetire(bool beam)
    {
        PrimeActionGun(gun);
        ActionStage(beam ? "beam-retire-active" : "charge-retire-active");
        if (beam) { SetTrigger(true); yield return Hold(Mathf.Max(1f, request.seconds)); }
        else
        {
            float time;
            int index = LongestActionCharge(out time);
            Require(index >= 0, "Charge-retire resource has no runtime charged module.");
            yield return HoldActionCharge(index, Mathf.Max(0.1f, time * 0.7f));
        }
        if (request.variant != "switch")
        {
            WriteActionHandoff(beam ? "beam-held" : "charge-held", null, null);
            yield return Hold(Mathf.Max(1f, request.seconds));
        }
        yield return SwitchAwayAndBack();
        ActionStage("retire-new-native-operation");
        yield return ShootActionOnce();
    }

    private IEnumerator ActionBeam()
    {
        Require(ActionModules(gun).Exists(delegate(ProjectileModule m) {
            return m.shootStyle == ProjectileModule.ShootStyle.Beam;
        }), "Selected resource has no runtime beam module.");
        if (request.variant == "default" || request.variant == "release")
        {
            PrimeActionGun(gun);
            ActionStage("beam-press-release"); yield return FireFor(Mathf.Max(1f, request.seconds));
            yield return Hold(0.5f);
        }
        if (request.variant == "default" || request.variant == "deplete")
        {
            PrimeActionGun(gun);
            SetActionField(gun, "ammo", 3);
            ActionStage("beam-natural-depletion");
            yield return FireFor(Mathf.Max(4f, request.seconds));
            Note("beam-depletion-after", "ammo=" + gun.ammo + "/firing=" + gun.IsFiring);
            if (gun.ammo > 0) Uncovered("Beam did not exhaust the staged reserve inside this sample duration.");
        }
        if (request.variant == "default" || request.variant == "switch")
        {
            PrimeActionGun(gun);
            ActionStage("beam-held-switch");
            SetTrigger(true); yield return Hold(Mathf.Max(1f, request.seconds));
            yield return SwitchAwayAndBack();
        }
    }

    private IEnumerator ActionMelee()
    {
        Require(gun.IsHeroSword, "Selected resource is not native Hero Sword.");
        PrimeActionGun(gun);
        float maximum = player.healthHaver.GetMaxHealth();
        if (request.variant == "default" || request.variant == "full-health")
        {
            player.healthHaver.ForceSetCurrentHealth(maximum);
            ActionStage("melee-full-health"); yield return TapAction(); yield return Hold(0.6f);
        }
        if (request.variant == "default" || request.variant == "nonfull-health")
        {
            player.healthHaver.ForceSetCurrentHealth(Mathf.Max(0.5f, maximum - 0.5f));
            Note("setup-health", "Nonfull melee input only; damage/collision remain enabled.");
            ActionStage("melee-nonfull-health"); yield return TapAction(); yield return Hold(0.6f);
        }
        if (request.variant == "default" || request.variant == "cooldown")
        {
            ActionStage("melee-cooldown-repeat");
            SetTrigger(true); yield return null; ReleaseFire(); yield return Hold(0.05f);
            SetTrigger(true); yield return null; ReleaseFire(); yield return Hold(0.7f);
        }
        if (request.variant == "default" || request.variant == "switch") yield return SwitchAwayAndBack();
        Note("scope", "Slash input/pose only; reflection authority and projectile flight remain outside this case.");
    }

    private TransformGunSynergyProcessor BoundActionTransform()
    {
        TransformGunSynergyProcessor[] all = gun.GetComponents<TransformGunSynergyProcessor>();
        Require(actionBinding.controllerIndex >= 0 && actionBinding.controllerIndex < all.Length,
            "Transform controller ordinal is absent.");
        TransformGunSynergyProcessor selected = all[actionBinding.controllerIndex];
        Require((int)selected.SynergyToCheck == actionBinding.synergy
            && selected.SynergyGunId == actionBinding.targetGunId
            && selected.NonSynergyGunId == request.gunId,
            "Native transform controller does not match the exact catalog resource configuration.");
        Note("native-transform-binding", "index=" + actionBinding.controllerIndex
            + "/identity=" + actionBinding.resourceIdentity + "/synergy=" + selected.SynergyToCheck
            + "/" + selected.NonSynergyGunId + "->" + selected.SynergyGunId);
        return selected;
    }

    private IEnumerator ActionAtlas()
    {
        TransformGunSynergyProcessor controller = BoundActionTransform();
        PrimeActionGun(gun);
        int baseId = gun.PickupObjectId;
        ActionStage("atlas-base"); yield return ShootActionOnce();
        CustomSynergyType synergy = EnableActionSynergy((int)controller.SynergyToCheck);
        ActionStage("atlas-target"); yield return Hold(1f);
        Note("native-form", "baseId=" + baseId + "/actualId=" + gun.PickupObjectId
            + "/targetResource=" + controller.SynergyGunId + "/collection=" + gun.sprite.Collection.name);
        yield return ShootActionOnce();
        DisableActionSynergy(synergy);
        ActionStage("atlas-return"); yield return Hold(1f);
        yield return ShootActionOnce();
        Note("native-form", "returnedId=" + gun.PickupObjectId + "/collection=" + gun.sprite.Collection.name);
    }

    private IEnumerator ActionAtlasControl()
    {
        if (request.gunId == 2) { yield return ActionAtlas(); yield break; }
        Component controller = ActionController("GunMergeSynergyProcessor");
        int other = Convert.ToInt32(Read(controller, "OtherGunID"));
        int mergedId = Convert.ToInt32(Read(controller, "MergeGunID"));
        Require(other == actionBinding.partnerGunId && mergedId == actionBinding.targetGunId,
            "Native merge input does not match resource binding.");
        ActionStage("atlas-new-id-merge");
        GiveGun(other, false);
        yield return Hold(1f);
        Gun merged = null;
        foreach (Gun candidate in player.inventory.AllGuns)
            if (candidate.PickupObjectId == mergedId) merged = candidate;
        if (merged == null)
        {
            Uncovered("Native merge did not produce its configured gun inside the sample; no replacement was fabricated.");
            yield break;
        }
        Equip(merged);
        Note("native-merge-result", request.gunId + "+" + other + "->" + merged.PickupObjectId);
        yield return ShootActionOnce();
    }

    private IEnumerator ActionDual(bool breaking)
    {
        Component controller = ActionController("DualWieldSynergyProcessor");
        Require(Convert.ToInt32(Read(controller, "PartnerGunID")) == actionBinding.partnerGunId
            && Convert.ToInt32(Read(controller, "SynergyToCheck")) == actionBinding.synergy,
            "Native dual-wield pair differs from catalog.");
        Gun original = gun;
        Gun partner = GiveGun(actionBinding.partnerGunId, false);
        PrimeActionGun(original); PrimeActionGun(partner);
        Equip(original);
        CustomSynergyType synergy = EnableActionSynergy(actionBinding.synergy);
        yield return Wait("native dual-wield pair", delegate {
            return player.inventory.DualWielding && player.CurrentGun != null
                && player.CurrentSecondaryGun != null
                && ((player.CurrentGun == original && player.CurrentSecondaryGun == partner)
                    || (player.CurrentGun == partner && player.CurrentSecondaryGun == original));
        }, 10f);
        gun = player.CurrentGun;
        Note("native-dual-pair", "primary=" + player.CurrentGun.PickupObjectId
            + "/secondary=" + player.CurrentSecondaryGun.PickupObjectId);
        if (!breaking)
        {
            ActionStage("dual-pair-native-fire");
            SetAim(6f, 0f); yield return FireFor(Mathf.Max(1f, request.seconds));
            SetAim(-6f, 0f); yield return ShootActionOnce();
            if (request.variant == "default" || request.variant == "primary-empty-reload")
            {
                ActionStage("dual-primary-empty");
                StageActionClip(player.CurrentGun, 0);
                PressActionReload(player.CurrentGun);
                PressActionReload(player.CurrentSecondaryGun);
                yield return FinishActionReload(player.CurrentGun);
            }
            if (request.variant == "default" || request.variant == "secondary-empty-reload")
            {
                ActionStage("dual-secondary-empty");
                StageActionClip(player.CurrentSecondaryGun, 0);
                PressActionReload(player.CurrentGun);
                PressActionReload(player.CurrentSecondaryGun);
                yield return FinishActionReload(player.CurrentSecondaryGun);
            }
        }
        else
        {
            if (request.variant == "default" || request.variant == "swap")
            {
                ActionStage("dual-native-swap");
                player.inventory.SwapDualGuns(); gun = player.CurrentGun;
                yield return Hold(0.5f); yield return ShootActionOnce();
            }
            if (request.variant == "default" || request.variant == "reconnect-handoff")
                WriteActionHandoff("dual-active", partner, null);
            if (request.variant == "default" || request.variant == "drop-partner")
            {
                ActionStage("dual-drop-partner");
                yield return DropActionGun(player.CurrentSecondaryGun);
                DisableActionSynergy(synergy);
                yield return Hold(1f);
                Note("native-dual-end", "active=" + player.inventory.DualWielding
                    + "/secondary=" + (player.CurrentSecondaryGun == null ? -1 : player.CurrentSecondaryGun.PickupObjectId));
            }
        }
    }

    // encounter 名是本地化文本（本机 m_currentLanguage=CHINESE ⇒ 英文名查不到）。
    // 解析顺序：Unity prefab 名（英文资源名，不随语言变）→ 英文 encounter 名 → journalData
    // 原始 key / prefab 名里含 FRIENDSHIP 的唯一 PlayerItem；失败时报语言，便于区分输入缺陷。
    private static PlayerItem ResolveGunFriendshipPotion()
    {
        const string EnglishName = "Potion of Gun Friendship";
        PlayerItem prefab = PickupObjectDatabase.GetByName(EnglishName) as PlayerItem;
        if (prefab == null) prefab = PickupObjectDatabase.GetByEncounterName(EnglishName) as PlayerItem;
        if (prefab == null)
        {
            foreach (PickupObject candidate in PickupObjectDatabase.Instance.Objects)
            {
                PlayerItem item = candidate as PlayerItem;
                if (item == null) continue;
                string raw = item.name;
                if (item.encounterTrackable != null && item.encounterTrackable.journalData != null)
                    raw += "/" + item.encounterTrackable.journalData.PrimaryDisplayName;
                if (raw.IndexOf("friendship", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    prefab = item;
                    break;
                }
            }
        }
        Require(prefab != null, "Native active input Potion of Gun Friendship cannot be resolved"
            + " (language=" + StringTableManager.CurrentLanguage + "); fixture input, not product.");
        return prefab;
    }

    private IEnumerator ActionHover()
    {
        HoveringGunSynergyProcessor[] processors = gun.GetComponents<HoveringGunSynergyProcessor>();
        Require(actionBinding.controllerIndex >= 0 && actionBinding.controllerIndex < processors.Length,
            "Hover controller ordinal not present.");
        HoveringGunSynergyProcessor controller = processors[actionBinding.controllerIndex];
        Require((int)controller.RequiredSynergy == actionBinding.synergy
            && (int)controller.Trigger == actionBinding.trigger && (int)controller.FireType == actionBinding.fireType
            && controller.UsesMultipleGuns == actionBinding.usesMultipleGuns
            && controller.NumToTrigger == actionBinding.numToTrigger,
            "Native hover trigger/configuration differs from its resource binding.");
        List<Gun> lossTargets = new List<Gun>();
        if (controller.UsesMultipleGuns)
        {
            Require(controller.TargetGunIDs.Length == actionBinding.targetGunIds.Length, "Hover target count differs.");
            for (int i = 0; i < controller.TargetGunIDs.Length; i++)
            {
                Require(controller.TargetGunIDs[i] == actionBinding.targetGunIds[i], "Hover target order differs.");
                lossTargets.Add(GiveGun(controller.TargetGunIDs[i], false));
            }
        }
        else Require(controller.TargetGunID == actionBinding.targetGunId, "Hover target gun differs.");
        PrimeActionGun(gun);
        CustomSynergyType synergy = EnableActionSynergy(actionBinding.synergy);
        yield return Hold(0.6f);
        ActionStage("hover-native-" + controller.Trigger);
        Note("native-hover-input", "controller=" + actionBinding.controllerIndex
            + "/identity=" + actionBinding.resourceIdentity + "/fireType=" + controller.FireType
            + "/count=" + controller.NumToTrigger + "/duration=" + controller.TriggerDuration);
        PlayerItem activeItem = null;
        if (controller.Trigger == HoveringGunSynergyProcessor.TriggerStyle.ON_DAMAGE)
            yield return DamageActionPlayer();
        else if (controller.Trigger == HoveringGunSynergyProcessor.TriggerStyle.ON_ACTIVE_ITEM)
        {
            PlayerItem prefab = ResolveGunFriendshipPotion();
            GameObject instance = (GameObject)UnityEngine.Object.Instantiate(prefab.gameObject,
                player.CenterPosition, Quaternion.identity);
            activeItem = instance.GetComponent<PlayerItem>();
            Require(activeItem != null, "Native active item instantiate lost the PlayerItem component.");
            ownedObjects.Add(activeItem.gameObject);
            activeItem.gameObject.SetActive(true);
            activeItem.ForceAsExtant = true;
            bool hasDebris = activeItem.GetComponent<DebrisObject>() != null;
            StringBuilder activeBefore = new StringBuilder();
            bool duplicateId = false;
            for (int i = 0; i < player.activeItems.Count; i++)
            {
                if (i > 0) activeBefore.Append(',');
                activeBefore.Append(player.activeItems[i].PickupObjectId);
                if (player.activeItems[i].PickupObjectId == prefab.PickupObjectId) duplicateId = true;
            }
            activeItem.Pickup(player);
            StringBuilder activeAfter = new StringBuilder();
            for (int i = 0; i < player.activeItems.Count; i++)
            {
                if (i > 0) activeAfter.Append(',');
                activeAfter.Append(player.activeItems[i].PickupObjectId);
            }
            string mountDetail;
            try
            {
                mountDetail = "itemId=" + prefab.PickupObjectId + "/name=" + prefab.name
                    + "/forceExtant=" + activeItem.ForceAsExtant
                    + "/hasDebris=" + hasDebris
                    + "/m_pickedUp=" + Read(activeItem, "m_pickedUp")
                    + "/duplicateId=" + duplicateId
                    + "/selectedBefore=" + Read(player, "m_selectedItemIndex")
                    + "/activeBefore=[" + activeBefore + "]"
                    + "/activeAfter=[" + activeAfter + "]"
                    + "/language=" + StringTableManager.CurrentLanguage
                    + "/role=" + role
                    + "; fixture input mount path, not product.";
            }
            catch (Exception mountDiagnostic)
            {
                mountDetail = "diag-error=" + mountDiagnostic.GetType().Name + "; fixture input mount path, not product.";
            }
            Note("fixture-active-mount", mountDetail);
            Require(player.activeItems.Contains(activeItem), "Native active item Pickup did not mount the input item. " + mountDetail);
            SetActionField(player, "m_selectedItemIndex", player.activeItems.IndexOf(activeItem));
            activeItem.ClearCooldowns();
            Note("input-active-item", activeItem.PickupObjectId + "/" + activeItem.name + "; native Pickup and UseItem");
            Invoke(player, "UseItem");
            yield return null;
            if (!activeItem.IsActive)
                Uncovered("Native active item did not enter its active interval; inspect item readiness/permission.");
        }
        yield return Hold(0.3f);
        IList hovers = Read(controller, "m_hovers") as IList;
        Note("native-hover-count", hovers == null ? "unavailable" : hovers.Count.ToString());
        if (controller.FireType == HoveringGunController.FireType.ON_RELOAD)
        {
            StageActionClip(gun, controller.OnlyOnEmptyReload ? 0 : Math.Max(0, gun.ClipCapacity / 2));
            PressActionReload(gun);
            yield return FinishActionReload(gun);
        }
        else if (controller.FireType == HoveringGunController.FireType.ON_FIRED_GUN)
        {
            yield return ShootActionOnce();
            yield return FireFor(Mathf.Max(1f, request.seconds));
        }
        else if (controller.FireType == HoveringGunController.FireType.ON_DODGED_BULLET)
        {
            int dodges = 0;
            Action<Projectile> observed = delegate(Projectile projectile) {
                dodges++;
                Note("native-dodged-projectile", projectile == null ? "<none>" : projectile.name);
            };
            player.OnDodgedProjectile += observed;
            PlayerController owner = player;
            restorers.Add(delegate { if (owner != null) owner.OnDodgedProjectile -= observed; });
            for (int i = 0; i < 6 && dodges == 0; i++)
            {
                bool started = player.ForceStartDodgeRoll(i % 2 == 0 ? Vector2.up : Vector2.down);
                Note("input-dodge", "started=" + started + "/attempt=" + i);
                yield return Hold(1.2f);
            }
            if (dodges == 0)
                Uncovered("No native OnDodgedProjectile sample occurred; FireType.ON_DODGED_BULLET remains uncovered.");
        }
        else yield return Hold(Mathf.Max(2f, request.seconds));
        if (controller.Trigger == HoveringGunSynergyProcessor.TriggerStyle.ON_DAMAGE)
        {
            ActionStage("hover-timed-retirement");
            yield return Hold(Mathf.Max(0f, controller.TriggerDuration) + 0.5f);
        }
        else if (activeItem != null)
        {
            ActionStage("hover-active-item-retirement");
            float deadline = Time.realtimeSinceStartup + 30f;
            while (activeItem != null && activeItem.IsActive && Time.realtimeSinceStartup < deadline) yield return null;
            if (activeItem != null && activeItem.IsActive)
                Uncovered("Native active input still active after 30s; expiry retirement not sampled.");
            yield return Hold(0.3f);
        }
        bool lossPhase = request.caseId == "gun-sync/hover-constant"
            && controller.Trigger == HoveringGunSynergyProcessor.TriggerStyle.CONSTANT
            && controller.UsesMultipleGuns;
        if (lossPhase)
        {
            ActionStage("hover-synergy-loss-retirement");
            List<string> preLossInventory = new List<string>();
            foreach (Gun owned in player.inventory.AllGuns) preLossInventory.Add(owned.PickupObjectId.ToString());
            bool beginStatsActive = ActionSynergyStatsActive(synergy);
            bool beginNativeActive = player.HasActiveBonusSynergy(synergy);
            Note("input-synergy-loss-begin", "value=" + (int)synergy + "/guns=" + lossTargets.Count
                + "/customEvent=" + (player.CustomEventSynergies.Contains(synergy) ? "true" : "false")
                + "/nativeActive=" + (beginNativeActive ? "true" : "false")
                + "/statsActive=" + (beginStatsActive ? "true" : "false")
                + "/inventoryGunIds=" + string.Join(",", preLossInventory.ToArray()));
            if (!beginStatsActive || !beginNativeActive)
                Uncovered("pre-loss inventory synergy not established (CustomEvent-only); inventoryGunIds="
                    + string.Join(",", preLossInventory.ToArray()) + "/customEvent="
                    + (player.CustomEventSynergies.Contains(synergy) ? "true" : "false"));
            LoseActionSynergyInventory(synergy, lossTargets);
            yield return null;
            Note("native-synergy-inventory", "value=" + (int)synergy
                + "/statsActive=" + (ActionSynergyStatsActive(synergy) ? "true" : "false")
                + "/customEvent=" + (player.CustomEventSynergies.Contains(synergy) ? "true" : "false")
                + "/nativeActive=" + (player.HasActiveBonusSynergy(synergy) ? "true" : "false"));
            WithdrawActionSynergyGate(synergy);
            yield return Hold(2.5f);
            IList lossHovers = Read(controller, "m_hovers") as IList;
            int lossHoverCount = lossHovers == null ? -1 : lossHovers.Count;
            bool statsActiveAfterLoss = ActionSynergyStatsActive(synergy);
            bool nativeActiveAfterGate = player.HasActiveBonusSynergy(synergy);
            Note("native-hover-loss-count", "count=" + (lossHovers == null ? "unavailable" : lossHoverCount.ToString())
                + "/customEvent=" + (player.CustomEventSynergies.Contains(synergy) ? "true" : "false")
                + "/nativeActive=" + (nativeActiveAfterGate ? "true" : "false")
                + "/statsActive=" + (statsActiveAfterLoss ? "true" : "false"));
            if (statsActiveAfterLoss || nativeActiveAfterGate)
                Uncovered("Loss-of-synergy input did not clear BEHOLD; statsActive="
                    + (statsActiveAfterLoss ? "true" : "false") + "/nativeActive="
                    + (nativeActiveAfterGate ? "true" : "false") + "; inspect inventory/synergy source.");
            if (lossHoverCount != 0)
                Uncovered("HoveringGunController list not cleared after loss; count="
                    + (lossHovers == null ? "unavailable" : lossHoverCount.ToString()));
            Note("input-fire-after-loss", "gun=" + gun.PickupObjectId
                + "/currentGun=" + (player.CurrentGun == null ? -1 : player.CurrentGun.PickupObjectId)
                + "; no switch input");
            yield return ShootActionOnce();
        }
        DisableActionSynergy(synergy);
        ActionStage("hover-switch-retirement");
        yield return SwitchAwayAndBack();
        Note("native-hover-after", hovers == null ? "unavailable" : hovers.Count.ToString()
            + "; list membership alone does not prove live renderers");
    }

    private IEnumerator ActionChild()
    {
        ActionController("GunIdleVFX");
        PrimeActionGun(gun);
        ActionStage("child-idle");
        SetAim(6f, 0f); yield return Hold(0.8f);
        SetAim(-6f, 0f); yield return Hold(0.8f);
        ActionStage("child-fire"); yield return ShootActionOnce();
        ActionStage("child-switch"); yield return SwitchAwayAndBack();
    }

    private IEnumerator ActionGunderfury()
    {
        Require(actionBinding.tier >= 0 && actionBinding.tier < GunderfuryController.expTiers.Length,
            "Catalog Gunderfury tier out of bounds.");
        SetActionField(GameStatsManager.Instance, "CurrentAccumulatedGunderfuryExperience",
            GunderfuryController.expTiers[actionBinding.tier]);
        if (gun.GetComponent<GunderfuryController>() == null) gun = GiveGun(actionBinding.sourceGunId, true);
        GunderfuryController controller = gun.GetComponent<GunderfuryController>();
        Require(controller != null && actionBinding.tier < controller.tiers.Count
            && controller.tiers[actionBinding.tier].GunID == actionBinding.targetGunId,
            "Native Gunderfury tier binding differs.");
        PrimeActionGun(gun);
        ActionStage("gunderfury-tier-" + actionBinding.tier);
        Note("setup-gunderfury", "selectedResource=" + request.gunId + "/nativeControllerGun=" + gun.PickupObjectId
            + "/expectedForm=" + actionBinding.targetGunId + "; runtime experience input, restored");
        yield return Hold(1f);
        SetAim(-6f, 0f); yield return Hold(0.5f);
        SetAim(6f, 0f); yield return ShootActionOnce();
        yield return SwitchAwayAndBack();
        ActionStage("gunderfury-no-vfx-control");
        SetActionField(GameStatsManager.Instance, "CurrentAccumulatedGunderfuryExperience",
            GunderfuryController.expTiers[0]);
        yield return Hold(1f);
    }

    private IEnumerator ActionPlanet()
    {
        GunParticleSystemController controller = gun.GetComponent<GunParticleSystemController>();
        Require(controller != null && controller.TargetSystem != null, "Native Planet particle binding missing.");
        GameOptions.GenericHighMedLowOption quality = GameOptions.GenericHighMedLowOption.HIGH;
        if (request.variant == "quality-medium") quality = GameOptions.GenericHighMedLowOption.MEDIUM;
        if (request.variant == "quality-low") quality = GameOptions.GenericHighMedLowOption.LOW;
        SetActionField(GameManager.Options, "ShaderQuality", quality);
        PrimeActionGun(gun);
        ActionStage("planet-" + quality);
        Note("native-particle-config", controller.TargetSystem.name + "/fire=" + controller.DoesParticlesOnFire
            + "/" + controller.MinParticlesOnFire + ".." + controller.MaxParticlesOnFire
            + "/reload=" + controller.DoesParticlesOnReload
            + "/" + controller.MinParticlesOnReload + ".." + controller.MaxParticlesOnReload);
        SetAim(6f, 0f); yield return ShootActionOnce();
        SetAim(-6f, 0f); yield return ShootActionOnce();
        PressActionReload(gun);
        yield return FinishActionReload(gun);
        yield return SwitchAwayAndBack();
    }

    private IEnumerator ActionFossil()
    {
        SpawnObjectOnReloadPressed controller = gun.GetComponent<SpawnObjectOnReloadPressed>();
        Require(controller != null && controller.SpawnObject != null, "Native reload-spawn binding missing.");
        PrimeActionGun(gun);
        if (request.variant != "full-clip-press") StageActionClip(gun, 0);
        if (controller.RequiresSynergy) EnableActionSynergy((int)controller.RequiredSynergy);
        ActionStage("fossil-reload-input");
        Note("native-reload-spawn-config", controller.SpawnObject.name + "/requiresActual="
            + controller.RequiresActualReload + "/animation=" + controller.AnimToPlay
            + "/delay=" + controller.DelayTime + "/toss=" + controller.tossForce);
        PressActionReload(gun);
        if (request.variant == "reload-interrupt")
        {
            yield return Hold(Mathf.Max(0.025f, controller.DelayTime * 0.5f));
            yield return SwitchAwayAndBack();
        }
        else yield return FinishActionReload(gun);
        yield return Hold(controller.DelayTime + 0.75f);
        Note("scope", "Native reload-spawn object only; spawned projectile flight is handed to projectile cases.");
    }

    private IEnumerator ActionShovel()
    {
        ShovelGunModifier controller = gun.GetComponent<ShovelGunModifier>();
        Require(controller != null && controller.HoleVFX != null, "Shovel HoleVFX binding missing.");
        SetActionField(controller, "m_goodDigsUsed", 0);
        SetActionField(controller, "m_lastRoomDugGood", null);
        UnityEngine.Random.State randomState = UnityEngine.Random.state;
        restorers.Add(delegate { UnityEngine.Random.state = randomState; });
        UnityEngine.Random.InitState(request.seed);
        Note("setup-random", "Shovel seed=" + request.seed + "; Unity random state restored at fixture finish.");
        if (request.variant == "bound-synergy")
        {
            EnableActionSynergy((int)CustomSynergyType.TWO_KINDS_OF_PEOPLE);
            foreach (SpawnObjectOnReloadPressed spawn in gun.GetComponents<SpawnObjectOnReloadPressed>())
                if (spawn.RequiresSynergy) EnableActionSynergy((int)spawn.RequiredSynergy);
        }
        string[] phases = request.variant == "default"
            ? new string[] { "nonempty-control", "empty-reload" }
            : new string[] { request.variant };
        foreach (string input in phases)
        {
            PrimeActionGun(gun);
            StageActionClip(gun, input == "nonempty-control" ? Math.Max(1, gun.ClipCapacity / 2) : 0);
            ActionStage("shovel-" + input);
            Note("native-shovel-input", "OnlyOnEmptyReload=" + controller.OnlyOnEmptyReload
                + "/goodDigs=" + Read(controller, "m_goodDigsUsed") + "/HoleVFX=" + controller.HoleVFX.name);
            PressActionReload(gun);
            yield return Hold(Mathf.Max(1f, gun.AdjustedReloadTime + 0.1f));
            if (input == "nonempty-control" && controller.OnlyOnEmptyReload)
                Note("na", "Resource requires OnAutoReload from empty clip; nonempty press is a negative control.");
        }
        Note("scope", "Native loot may spawn; no duplicate reward is created by the fixture; reward acceptance remains #10.");
    }

    private IEnumerator ActionLifeOrb()
    {
        Component controller = ActionController("LifeOrbGunModifier");
        PrimeActionGun(gun);
        ActionStage("life-orb-empty-control");
        Note("native-soul-before", Convert.ToString(Read(controller, "m_storedSoulDamage")));
        PressActionReload(gun);
        yield return Hold(0.5f);
        if (request.variant != "empty-soul")
        {
            Require(actionTargets.Length == 1, "Life Orb requires one host-owned context target.");
            ActionStage("life-orb-target-damage");
            Note("native-context-input", actionWorld.targets[0].guid + "/hostInstance="
                + actionWorld.targets[0].hostInstanceId + "/initialHealth=" + actionWorld.targets[0].health);
            yield return FireAtActionTarget(actionTargets[0], 20f, true);
            float stored = Convert.ToSingle(Read(controller, "m_storedSoulDamage"));
            Note("native-soul-after-hit", "stored=" + stored + "/lastTarget="
                + Convert.ToString(Read(controller, "m_lastTargetDamaged"))
                + "/targetDamage=" + Convert.ToString(Read(controller, "m_totalDamageDealtToLastTarget")));
            if (stored <= 0f)
                Uncovered("No stored-soul context observed after native target input; no damage/fatal callback was fabricated.");
            ActionStage("life-orb-release"); PressActionReload(gun);
            yield return Hold(1f);
            Note("native-soul-after-release", Convert.ToString(Read(controller, "m_storedSoulDamage")));
        }
        yield return SwitchAwayAndBack();
    }

    private IEnumerator ActionBigShotgun()
    {
        BigShotgunController controller = gun.GetComponent<BigShotgunController>();
        Require(controller != null && actionTargets.Length > 0, "Big Shotgun target setup missing.");
        PrimeActionGun(gun);
        SetActionField(gun, "ammo", Math.Max(1, gun.AdjustedMaxAmmo - 10));
        StageActionClip(gun, 0);
        for (int i = 0; i < actionTargets.Length; i++)
        {
            Require(LiveActionTarget(actionTargets[i])
                && Vector2.Distance(actionTargets[i].CenterPosition, player.CenterPosition) < controller.SuckRadius,
                "Native target is no longer within SuckRadius; fixture setup is not valid.");
            bool matching = Array.IndexOf(controller.TargetEnemies, actionTargets[i].EnemyGuid) >= 0;
            Note("native-suck-input", i + "/" + actionTargets[i].EnemyGuid + "/matching=" + matching);
        }
        int before = gun.ammo;
        ActionStage("big-shotgun-native-reload");
        PressActionReload(gun);
        yield return FinishActionReload(gun);
        yield return Hold(0.8f);
        Note("native-suck-ammo", before + "->" + gun.ammo);
        for (int i = 0; i < actionTargets.Length; i++)
            Note("native-suck-target-after", i + "/" + actionWorld.targets[i].purpose
                + "/live=" + LiveActionTarget(actionTargets[i]));
    }

    private int ActionStars(Component controller)
    {
        IList stars = Read(controller, "m_extantStars") as IList;
        Require(stars != null, "Native Boxing Glove star list unavailable.");
        return stars.Count;
    }

    private IEnumerator GatherActionStars(Component controller, int requested)
    {
        float deadline = Time.realtimeSinceStartup + 25f;
        while (ActionStars(controller) < requested && Time.realtimeSinceStartup < deadline)
        {
            AIActor target = null;
            foreach (AIActor candidate in actionTargets) if (LiveActionTarget(candidate)) { target = candidate; break; }
            if (target == null) break;
            yield return FireAtActionTarget(target, 6f, true);
            Note("native-star-count", ActionStars(controller).ToString());
        }
        if (ActionStars(controller) < requested)
            Uncovered("Native fatal projectile context did not establish " + requested
                + " stars; no UI star or fatal callback was injected.");
    }

    private IEnumerator ActionPunchout()
    {
        PunchoutGunController controller = gun.GetComponent<PunchoutGunController>();
        Require(controller != null, "Native Boxing Glove controller missing.");
        PrimeActionGun(gun);
        ActionStage("punchout-stars-0");
        Note("native-star-count", ActionStars(controller).ToString());
        string variant = request.variant;
        if (variant.StartsWith("stars-", StringComparison.Ordinal))
        {
            int desired = Int32.Parse(variant.Substring("stars-".Length), CultureInfo.InvariantCulture);
            yield return GatherActionStars(controller, desired);
            ActionStage("punchout-stars-" + desired); yield return Hold(0.7f);
            NotePunchoutRebuild();
            yield break;
        }
        if (variant == "default" || variant == "charged")
        {
            for (int desired = 1; desired <= 3; desired++)
            {
                yield return GatherActionStars(controller, desired);
                ActionStage("punchout-stars-" + desired);
                Note("native-star-count", ActionStars(controller).ToString());
                yield return Hold(0.4f);
                if (ActionStars(controller) < desired) yield break;
            }
            ActionStage("punchout-full-star-charge");
            yield return HoldActionCharge(0, controller.ChargeTimeStar + 0.075f);
            ReleaseFire();
            yield return Hold(ActionCooldown(gun));
            Note("native-stars-consumed", ActionStars(controller).ToString());
        }
        if (variant == "default" || variant == "clear-damage")
        {
            yield return GatherActionStars(controller, 1);
            if (ActionStars(controller) < 1) yield break;
            ActionStage("punchout-clear-damage");
            yield return DamageActionPlayer();
            Note("native-star-count", ActionStars(controller).ToString());
        }
        if (variant == "default" || variant == "clear-drop")
        {
            yield return GatherActionStars(controller, 1);
            if (ActionStars(controller) < 1) yield break;
            ActionStage("punchout-clear-drop");
            yield return DropActionGun(gun);
            Note("native-star-count", controller == null ? "controller retired" : ActionStars(controller).ToString());
        }
        // #231: ack-rebuild counters for the client-owner path (host must stay at 0).
        NotePunchoutRebuild();
    }

    private void NotePunchoutRebuild()
    {
        Note("punchout-rebuild", "hooked=" + PunchoutCounter("punchoutHooked")
            + " delivered=" + PunchoutCounter("punchoutAckDelivered")
            + " missed=" + PunchoutCounter("punchoutAckMissed")
            + " dedup=" + PunchoutCounter("punchoutAckDedup")
            + " notFatal=" + PunchoutCounter("punchoutAckNotFatal")
            + " unavailable=" + PunchoutCounter("punchoutAckUnavailable")
            + " errors=" + PunchoutCounter("punchoutAckErrors"));
    }

    private string PunchoutCounter(string name)
    {
        try { object value = Read(mod, name); return Convert.ToString(value, CultureInfo.InvariantCulture); }
        catch (Exception) { return "NA"; }
    }

    private IEnumerator ActionPredator()
    {
        Component controller = ActionController("PredatorGunController");
        Require(actionTargets.Length == 2, "Predator requires two host-owned target actors.");
        PrimeActionGun(gun);
        for (int i = 0; i < 2; i++)
        {
            ActionStage("predator-target-" + i);
            AimActionTarget(actionTargets[i]);
            yield return Hold(0.6f);
            // #232 T1a: the original native-predator-lock row is kept and extended with the actual
            // target's identity/position/product flags; the marker and room rows are sampled in the
            // same frame from the same controller and room.
            PredatorNoteStage("predator-target-" + i, controller, actionTargets[i], actionWorld.targets[i].guid);
            yield return ShootActionOnce();
        }
        ActionStage("predator-aim-away");
        SetAim(-12f, -8f); yield return Hold(0.5f);
        Note("scope", "Native selector uses room-nearest enemy; aiming away does not imply an unbound lock.");
        PredatorNoteStage("predator-aim-away", controller, null, null);
        // Sample before the switch without adding a new action stage: the approved hunk keeps the
        // existing stage sequence and action input unchanged.
        PredatorNoteStage("predator-switch-before", controller, null, null);
        ActionStage("predator-switch");
        yield return SwitchAwayAndBack();
        PredatorNoteStage("predator-switch-after", controller, null, null);
    }

    // #232 T1b: fixture-side, read-only Predator observation helpers.  Nothing here changes the
    // action input, gun state or the native controller; a reflection mismatch is a fixture error
    // on purpose.  The native controller never nulls m_extantLockOnSprite on SpawnManager.Despawn,
    // so marker state is recorded from activeInHierarchy/parent rather than from null.
    private void PredatorNoteStage(string stage, Component controller, AIActor input, string inputGuid)
    {
        AIActor locked = Read(controller, "m_lastLockOnEnemy") as AIActor;
        Note("native-predator-lock", "stage=" + stage
            + "/inputGuid=" + (inputGuid == null ? "-" : inputGuid)
            + "/inputInstance=" + (input == null ? "-" : input.GetInstanceID().ToString(CultureInfo.InvariantCulture))
            + "/actualNull=" + (locked == null ? "1" : "0")
            + "/actualInstance=" + (locked == null ? -1 : locked.GetInstanceID())
            + "/actualGuid=" + (locked == null ? "-" : locked.EnemyGuid)
            + "/actualPos=" + PredatorPosition(locked)
            + "/actualParentRoom=" + (locked == null ? "-" : (locked.ParentRoom != null ? "native" : "null"))
            + "/actualQuarantine=" + PredatorComponentFlag(locked, "NativeEnemyQuarantine")
            + "/actualReplica=" + (locked == null ? "-" : (LooksLikeProductReplica(locked) ? "1" : "0")));
        PredatorNoteMarker(stage, controller);
        PredatorNoteRoomEnemies(stage);
    }

    private void PredatorNoteMarker(string stage, Component controller)
    {
        object raw = Read(controller, "m_extantLockOnSprite");
        bool rawNull = object.ReferenceEquals(raw, null);
        GameObject marker = raw as GameObject;
        if (!rawNull && marker == null)
        {
            Note("native-predator-marker", "stage=" + stage
                + "/markerNull=0/markerObject=destroyed; controller field is a dead Unity object");
            return;
        }
        if (marker == null)
        {
            Note("native-predator-marker", "stage=" + stage + "/markerNull=1");
            return;
        }
        Transform parent = marker.transform.parent;
        AIActor parentActor = parent == null ? null : parent.GetComponentInParent<AIActor>();
        Note("native-predator-marker", "stage=" + stage
            + "/markerNull=0/instance=" + marker.GetInstanceID()
            + "/name=" + marker.name
            + "/activeInHierarchy=" + (marker.activeInHierarchy ? "1" : "0")
            + "/parentInstance=" + (parent == null ? "-" : parent.GetInstanceID().ToString(CultureInfo.InvariantCulture))
            + "/parentName=" + (parent == null ? "-" : parent.name)
            + "/parentGuid=" + (parentActor == null ? "-" : parentActor.EnemyGuid)
            + "/parentReplica=" + PredatorReplicaFlag(parent)
            + "/parentQuarantine=" + PredatorComponentFlag(parent, "NativeEnemyQuarantine")
            + "/worldPos=" + PredatorVector(marker.transform.position));
    }

    private void PredatorNoteRoomEnemies(string stage)
    {
        RoomHandler room = player == null ? null : player.CurrentRoom;
        if (room == null)
        {
            Note("native-predator-room-enemies", "stage=" + stage + "/room=null");
            return;
        }
        List<AIActor> enemies = null;
        // GetNearestEnemy iterates RoomHandler's private activeEnemies list, so the field is read
        // first; the public accessor is only a bounded fallback for a renamed field.
        try { enemies = Read(room, "activeEnemies") as List<AIActor>; }
        catch (MissingMemberException) { enemies = null; }
        if (enemies == null) enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
        int count = enemies == null ? 0 : enemies.Count;
        StringBuilder text = new StringBuilder("stage=" + stage + "/count=" + count);
        int rows = 0;
        for (int i = 0; enemies != null && i < enemies.Count && rows < 8; i++)
        {
            AIActor actor = enemies[i];
            if (actor == null) continue;
            text.Append("|").Append(rows).Append(":instance=").Append(actor.GetInstanceID())
                .Append(",name=").Append(actor.name)
                .Append(",guid=").Append(actor.EnemyGuid)
                .Append(",pos=").Append(PredatorPosition(actor))
                .Append(",quarantine=").Append(PredatorComponentFlag(actor, "NativeEnemyQuarantine"))
                .Append(",replica=").Append(LooksLikeProductReplica(actor) ? "1" : "0")
                .Append(",parentRoom=").Append(actor.ParentRoom != null ? "native" : "null");
            rows++;
        }
        if (count > rows) text.Append("|omitted=").Append(count - rows);
        Note("native-predator-room-enemies", text.ToString());
    }

    private static string PredatorVector(Vector2 value)
    {
        return value.x.ToString("F2", CultureInfo.InvariantCulture) + ","
            + value.y.ToString("F2", CultureInfo.InvariantCulture);
    }

    private static string PredatorPosition(AIActor actor)
    {
        return actor == null ? "-" : PredatorVector(actor.CenterPosition);
    }

    private static string PredatorComponentFlag(Component target, string typeName)
    {
        if (target == null) return "-";
        return target.GetComponent(typeName) != null ? "1" : "0";
    }

    private static string PredatorReplicaFlag(Transform target)
    {
        if (target == null) return "-";
        Transform root = target.root;
        if (root.GetComponent("NetworkEnemyReplica") != null) return "1";
        if (root.name.StartsWith("EtgmEnemy_", StringComparison.Ordinal)) return "1";
        return target.GetComponent("NetworkEnemyReplica") != null ? "1" : "0";
    }

    private IEnumerator ActionTalking()
    {
        TalkingGunModifier controller = gun.GetComponent<TalkingGunModifier>();
        Require(controller != null && controller.talkPoint != null && controller.roomsToRankUp > 0,
            "Native talking-gun binding missing.");
        Require(!player.IsInCombat, "Talking-gun input requires a noncombat native room.");
        SetActionField(controller, "ChanceToGainFriendship", 1f);
        SetActionField(controller, "m_enmityCounter", 0);
        SetActionField(controller, "m_begrudgingCounter", 0);
        SetActionField(controller, "m_friendCounter", 0);
        int first = request.variant == "default" || request.variant == "drop" ? 0 : actionBinding.friendshipRank;
        int last = request.variant == "default" ? 2 : first;
        for (int rank = first; rank <= last; rank++)
        {
            SetActionField(controller, "m_friendship", rank * controller.roomsToRankUp);
            ActionStage("talking-friendship-" + rank);
            Note("input-room-clear", "PlayerController.OnRoomCleared; fixed controller friendship/probability input, not natural combat clear.");
            player.OnRoomCleared();
            yield return Hold(1.2f);
            Note("native-friendship", Read(controller, "m_friendship") + "/talkPoint=" + controller.talkPoint.name
                + "/children=" + controller.talkPoint.childCount);
            SetAim(6f, 0f); yield return Hold(0.6f);
            SetAim(-6f, 0f); yield return Hold(0.6f);
            if (request.variant != "drop") yield return SwitchAwayAndBack();
        }
        if (request.variant == "default" || request.variant == "drop") yield return DropActionGun(gun);
        Note("scope", "Four native friendship integers remain #22 recovery contract; this action does not rerun recovery.");
    }

    private IEnumerator ActionMimic(bool recovery)
    {
        MimicGunController controller = gun.GetComponent<MimicGunController>();
        Require(controller != null && !Convert.ToBoolean(Read(controller, "m_initialized")),
            "Mimic resource is already initialized or controller is missing.");
        Gun mimicGun = gun;
        Gun sourceGun = GiveGun(actionBinding.sourceGunId, false);
        PrimeActionGun(mimicGun);
        Equip(mimicGun);
        ActionStage("mimic-native-initialize");
        controller.Initialize(player, sourceGun);
        restorers.Add(delegate {
            if (controller != null && mimicGun != null && mimicGun.CurrentOwner != null)
                controller.ForceClearMimic(true);
        });
        Note("native-mimic-source", "sourceId=" + sourceGun.PickupObjectId + "/sourceInstance=" + sourceGun.GetInstanceID()
            + "/mimicInstance=" + mimicGun.GetInstanceID() + "/lock=" + player.inventory.GunLocked.Value);
        yield return Hold(1.2f);
        if (recovery)
        {
            Require(actionTargets.Length == 1, "Mimic recovery requires a host-owned damage context target.");
            ActionStage("mimic-partial-damage");
            yield return FireAtActionTarget(actionTargets[0], 3f, false);
            yield return Hold(0.7f);
            WriteActionHandoff("mimic-source-and-partial-damage", sourceGun, controller);
            Note("native-mimic-partial", "damage=" + Read(controller, "m_damageDealt")
                + "/sourceSame=" + object.ReferenceEquals(Read(controller, "m_sourceGun"), sourceGun));
            yield return Hold(Mathf.Max(1f, request.seconds));
            yield break;
        }
        if (request.variant == "default" || request.variant == "self-refill")
        {
            SetActionField(mimicGun, "ammo", 1);
            StageActionClip(mimicGun, 1);
            ActionStage("mimic-self-refill");
            yield return ShootActionOnce();
            yield return Hold(3.3f);
            Note("native-mimic-refill", "ammo=" + mimicGun.ammo + "/lock=" + player.inventory.GunLocked.Value);
        }
        else if (request.variant == "external-refill")
        {
            SetActionField(mimicGun, "ammo", Math.Max(1, mimicGun.AdjustedMaxAmmo / 2));
            ActionStage("mimic-external-refill");
            Note("input-ammo-gain", "native Gun.GainAmmo to configured maximum; not m_selfRefilling");
            mimicGun.GainAmmo(mimicGun.AdjustedMaxAmmo);
            yield return Hold(4f);
            Note("native-mimic-return", "sourceSame=" + (player.CurrentGun == sourceGun)
                + "/lock=" + player.inventory.GunLocked.Value);
            gun = player.CurrentGun;
        }
        else if (request.variant == "damage-release")
        {
            Require(actionTargets.Length == 1, "Mimic damage release requires a host-owned native target.");
            SetActionField(controller, "DamageRequired", 10f);
            ActionStage("mimic-native-damage-release");
            float deadline = Time.realtimeSinceStartup + 20f;
            while (controller != null && player.CurrentGun == mimicGun
                && LiveActionTarget(actionTargets[0]) && Time.realtimeSinceStartup < deadline)
                yield return FireAtActionTarget(actionTargets[0], 3f, false);
            yield return Hold(2f);
            Note("native-mimic-return", "sourceSame=" + (player.CurrentGun == sourceGun)
                + "/lock=" + player.inventory.GunLocked.Value);
            if (player.CurrentGun == mimicGun)
                Uncovered("Native damage input did not release Mimic in this sample; no damage callback was fabricated.");
            gun = player.CurrentGun;
        }
    }

    private IEnumerator ActionEnemyGun()
    {
        Require(role == "A" && actionTargets.Length == 1, "Enemy-gun actions must run only on host A.");
        AIActor actor = actionTargets[0];
        Require(LiveActionTarget(actor), "Native enemy-gun owner did not survive setup.");
        if (actionBinding.enemyClass == "BeholsterTentacleController")
        {
            BeholsterTentacleController selected = null;
            foreach (BeholsterTentacleController candidate in actor.GetComponentsInChildren<BeholsterTentacleController>(true))
                if (candidate.name == actionBinding.enemyName && candidate.GunId == request.gunId) selected = candidate;
            Require(selected != null, "Native selected tentacle absent.");
            yield return Wait("native tentacle gun initialization", delegate { return selected.Gun != null; }, 15f);
            gun = selected.Gun;
            RememberActionGun(gun);
            ActionStage("enemy-tentacle-start-stop");
            Note("input-enemy-gun", actor.EnemyGuid + "/" + selected.name + "/GunId=" + selected.GunId
                + "; native StartFiring/Update/CeaseAttack");
            selected.StartFiring();
            yield return Hold(Mathf.Max(selected.FireTime + 0.2f, request.seconds));
            selected.CeaseAttack();
            Note("na", "Beholster tentacle resource has no shouldUseGunReload; no artificial reload is added.");
        }
        else
        {
            AIShooter shooter = actor.GetComponent<AIShooter>();
            Require(shooter != null, "Native AIShooter absent.");
            yield return Wait("native AIShooter gun initialization", delegate { return shooter.CurrentGun != null; }, 15f);
            Gun nativeGun = shooter.CurrentGun;
            Require(nativeGun.PickupObjectId == request.gunId, "Runtime enemy gun ID differs from binding.");
            gun = nativeGun;
            RememberActionGun(nativeGun);
            ActionStage("enemy-shooter-start-continue-stop");
            Note("input-enemy-gun", actor.EnemyGuid + "/" + actor.name + "/GunId=" + nativeGun.PickupObjectId
                + "; native AIShooter path; autonomous AI remains enabled");
            shooter.ShootAtTarget(player.CenterPosition);
            float deadline = Time.realtimeSinceStartup + Mathf.Max(1f, request.seconds);
            while (LiveActionTarget(actor) && Time.realtimeSinceStartup < deadline)
            {
                shooter.ContinueShoot(player.CenterPosition);
                yield return null;
            }
            nativeGun.CeaseAttack(false, null);
            if (shooter.shouldUseGunReload)
            {
                StageActionClip(nativeGun, 0);
                ActionStage("enemy-shooter-native-reload");
                shooter.Reload();
                Note("input-enemy-reload", "native AIShooter.Reload/acceptedState=" + nativeGun.IsReloading);
                yield return FinishActionReload(nativeGun);
            }
            else Note("na", "Selected AIShooter explicitly disables gun reload.");
        }
        yield return Hold(1f);
    }
}
