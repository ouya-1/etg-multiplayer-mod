// #53/#54/#55/#56: the original WizardPurpleHomingShots1 four-role volley.
// Contract: docs/current/purple-wizard-driver-contract-20261017.md
//
// What this driver is allowed to do, and what it is not:
//   * the bullets are produced by the real WizardPurpleHomingShots1 script running on a real
//     AIBulletBank; the probe never constructs a KnightBullet/MageBullet/BardBullet/RogueBullet and
//     never calls Fire itself.
//   * the root script randomizes its role order and only fires three of the four roles per
//     invocation. Each ticket has to select its own role, so the probe retries with a fresh
//     UnityEngine.Random seed until the requested role appears in a complete, unmodified three-shot
//     volley. It never removes, reorders or re-weights the other roles.
//   * a role that never appears within 32 seeds is FAIL_HARNESS, never a product result.
//   * the bank is discovered from the live EnemyDatabase by bank key (knight/mage/bard/rogue),
//     never by a guessed GUID: WizardPurpleHomingShots1 has no referencers in decompiled/.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using Brave.BulletScript;
using Dungeonator;
using FullSerializer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string PurpleWizardBranchArgument = "-etgm-purple-branch";
    private const string PurpleWizardKnightInstanceId = "purple-wizard-knight";
    private const string PurpleWizardMageInstanceId = "purple-wizard-mage-emitter";
    private const string PurpleWizardBardInstanceId = "purple-wizard-bard-bounce";
    private const string PurpleWizardRogueInstanceId = "purple-wizard-rogue-teleport";
    private const int PurpleWizardMaxSeeds = 32;
    private const int PurpleWizardVolleyLength = 3;
    // One round budget in real seconds: the root fires its three roles at script ticks 43/116/189
    // and each bullet then lives up to 360 more ticks, so a whole volley fits well inside this.
    private const float PurpleWizardRoundSeconds = 14f;

    private bool PurpleWizardMode
    {
        get
        {
            return projectileInstanceId == PurpleWizardKnightInstanceId
                || projectileInstanceId == PurpleWizardMageInstanceId
                || projectileInstanceId == PurpleWizardBardInstanceId
                || projectileInstanceId == PurpleWizardRogueInstanceId;
        }
    }

    // The requested role, spelled exactly as the bank key the original script uses.
    private string PurpleWizardBranch
    {
        get
        {
            string value = Arg(PurpleWizardBranchArgument);
            if (value == "knight" || value == "mage" || value == "bard" || value == "rogue") return value;
            if (projectileInstanceId == PurpleWizardKnightInstanceId) return "knight";
            if (projectileInstanceId == PurpleWizardMageInstanceId) return "mage";
            if (projectileInstanceId == PurpleWizardBardInstanceId) return "bard";
            if (projectileInstanceId == PurpleWizardRogueInstanceId) return "rogue";
            return null;
        }
    }

    private sealed class PurpleWizardShot
    {
        public Bullet bullet;
        public Projectile projectile;
        public string branch;
        public int ordinal, spawnTick = -1, endTick = -1, sampledTicks, samples;
        public uint worldId;
        public string bankKey, prefab, sprite, material, components, termination;
        public float direction, speed, damage, width, height;
        public bool visible, hitsPlayer, hitsTiles;
        public Vector2 origin;
        public List<PurpleWizardSample> motion = new List<PurpleWizardSample>();
        // mage: the original's own mage_fireball children, each with its pixel offset.
        public readonly List<PurpleWizardChild> children = new List<PurpleWizardChild>();
        public int bounces, firstBounceTick = -1, lastBounceTick = -1;
        public bool hasBounceModifier;
        public int teleports, lastTeleportTick = -1;
        public bool teleportEnabledAtSpawn = true;
        // Vanish() reaches BulletManager.DestroyBullet -> Projectile.DieInAir ->
        // HandleBulletDestruction, so a script Vanish and a plain air expiry both report DieInAir and
        // the script_vanish marker cannot tell them apart. The native DestroyType is recorded separately
        // and is the only thing that separates an air death from a collision.
        public string nativeTermination;
    }

    private sealed class PurpleWizardSample
    {
        public int tick;
        public float x, y, direction, speed;
        // signed angle between the observed direction and the original's own offset aim direction
        public float offsetError, aimError, playerDistance;
        // bard: the per-tick turn cap the original script would have used at this tick
        public int turnSpeedObserved, noTurnTimerRemaining;
        public bool teleportEnabled;
        public bool lostTarget;
    }

    private sealed class PurpleWizardChild
    {
        public int tick, ordinal;
        public float pixelOffsetX, pixelOffsetY, worldOffsetX, worldOffsetY, direction, speed, damage;
        public string prefab, sprite;
        public uint worldId;
        public bool visible, hitsPlayer;
    }

    private sealed class PurpleWizardRun
    {
        public int seed, round;
        public string firedBranches;
        public bool targetPresent;
        public List<PurpleWizardShot> shots = new List<PurpleWizardShot>();
    }

    private readonly Dictionary<Bullet, PurpleWizardShot> purpleWizardShots = new Dictionary<Bullet, PurpleWizardShot>();
    private readonly Dictionary<Transform, PurpleWizardRun> purpleWizardSources = new Dictionary<Transform, PurpleWizardRun>();
    private readonly List<PurpleWizardRun> purpleWizardRuns = new List<PurpleWizardRun>();
    private readonly List<GameObject> purpleWizardSourceObjects = new List<GameObject>();
    private readonly List<Dictionary<string, object>> purpleWizardChecks = new List<Dictionary<string, object>>();
    private readonly List<string> purpleWizardBankScan = new List<string>();
    private BulletScriptSource purpleWizardInitializing;
    private PurpleWizardRun purpleWizardPendingRun;
    private Bullet purpleWizardFiringParent;
    private AIActor purpleWizardActor;
    private AIActor purpleWizardPrefabToSpawn;
    private AIBulletBank purpleWizardBank;
    private string purpleWizardMatchedEntry, purpleWizardHarnessReason;
    private int purpleWizardBankMatches, purpleWizardBankScanned, purpleWizardBankNoHealth;
    private bool purpleWizardRunning, purpleWizardMotion, purpleWizardValidated, purpleWizardPassed, purpleWizardHarnessFailed;
    // An uncovered boundary is not a failure and not a pass: the scenario that would have exercised the
    // assertion never happened in this arena, so the assertion is reported as unobserved instead of
    // being silently skipped or answered by a weaker substitute.
    private bool purpleWizardUncovered;
    private readonly List<string> purpleWizardUncoveredItems = new List<string>();
    private int purpleWizardUnbound, purpleWizardDuplicates, purpleWizardSeedsTried;
    private float purpleWizardStarted, purpleWizardObservedSeconds;

    private static readonly FieldInfo PurpleWizardHorizontalOffset =
        AccessTools.Field(typeof(WizardPurpleHomingShots1.StoryBullet), "horizontalOffset");
    private static readonly FieldInfo PurpleWizardNoTurnTimer =
        AccessTools.Field(typeof(WizardPurpleHomingShots1.BardBullet), "m_noTurnTimer");

    private void InstallPurpleWizardDiagnostics(Harmony observation)
    {
        if (!PurpleWizardMode) return;
        purpleWizardMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
        // Bind each BulletScriptSource to the round it belongs to. BulletScriptSource.Initialize
        // assigns RootTransform before it calls Bullet.Initialize, so this read-only prefix sees the
        // source transform; the script's own Top() then runs on its first tick.
        observation.Patch(AccessTools.Method(typeof(Bullet), "Initialize"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "PurpleWizardBeforeInitialize"));
        // The mage's mage_fireball is fired from MageBullet (a Bullet, not a Script), so Fire does not
        // copy RootTransform onto it. This pair records the firing bullet so the child can be attached
        // to its real parent instead of being guessed by proximity or bank name alone.
        observation.Patch(AccessTools.Method(typeof(Bullet), "Fire",
                new Type[] { typeof(Offset), typeof(Direction), typeof(Speed), typeof(Bullet) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "PurpleWizardBeforeFire"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "PurpleWizardAfterFire"));
        observation.Patch(AccessTools.Method(typeof(AIBulletBank), "DestroyBullet", new Type[] { typeof(Bullet), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "PurpleWizardBeforeVanish"));
        observation.Patch(AccessTools.Method(typeof(BulletScriptBehavior), "HandleBulletDestruction",
            new Type[] { typeof(Bullet.DestroyType), typeof(SpeculativeRigidbody), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "PurpleWizardBeforeTermination"));
        if (purpleWizardMotion)
            observation.Patch(AccessTools.Method(typeof(Bullet), "DoTick"),
                postfix: new HarmonyMethod(typeof(RealPlayProbe), "PurpleWizardAfterTick"));
    }

    public static void PurpleWizardBeforeInitialize(Bullet __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.purpleWizardRunning || p.purpleWizardInitializing == null
            || p.purpleWizardPendingRun == null) return;
        if (__instance.GetType() != typeof(WizardPurpleHomingShots1)) return;
        p.purpleWizardSources[p.purpleWizardInitializing.transform] = p.purpleWizardPendingRun;
        p.purpleWizardPendingRun = null;
    }

    public static void PurpleWizardBeforeFire(Bullet __instance)
    {
        if (instance != null) instance.purpleWizardFiringParent = __instance;
    }

    public static void PurpleWizardAfterFire()
    {
        if (instance != null) instance.purpleWizardFiringParent = null;
    }

    public static void PurpleWizardBeforeVanish(Bullet deadBullet)
    {
        if (instance != null) instance.RecordPurpleWizardTermination(deadBullet, "script_vanish");
    }

    public static void PurpleWizardBeforeTermination(BulletScriptBehavior __instance, Bullet.DestroyType destroyType)
    {
        if (instance != null && __instance != null)
            instance.RecordPurpleWizardTermination(__instance.bullet, "native_termination:" + destroyType);
    }

    private void RecordPurpleWizardTermination(Bullet bullet, string reason)
    {
        PurpleWizardShot shot;
        if (!purpleWizardRunning || bullet == null || !purpleWizardShots.TryGetValue(bullet, out shot)) return;
        RefreshPurpleWizardId(shot);
        // Vanish() is DestroyBullet -> DieInAir -> HandleBulletDestruction, so the script_vanish marker
        // and a genuine range expiry both arrive here as DieInAir. Only the native DestroyType can tell
        // a collapse in the air apart from a collision, so it is recorded on its own and always wins.
        if (reason != null && reason.StartsWith("native_termination:", StringComparison.Ordinal))
        {
            shot.nativeTermination = reason.Substring("native_termination:".Length);
            shot.termination = reason;
        }
        if (shot.endTick < 0)
        {
            shot.endTick = bullet.Tick;
            if (shot.termination == null) shot.termination = reason;
        }
    }

    private void OnPurpleWizardSpawned(Bullet bullet, Projectile projectile)
    {
        if (!purpleWizardRunning || bullet == null || projectile == null) return;
        if (purpleWizardShots.ContainsKey(bullet)) { purpleWizardDuplicates++; return; }
        string branch = PurpleWizardBranchOf(bullet);
        if (branch == "mage_fireball")
        {
            RecordPurpleWizardChild(bullet, projectile);
            return;
        }
        if (branch == null) { purpleWizardUnbound++; return; }
        PurpleWizardRun run = null;
        if (bullet.RootTransform != null) purpleWizardSources.TryGetValue(bullet.RootTransform, out run);
        if (run == null) { purpleWizardUnbound++; return; }
        AIBulletBank.Entry bankEntry = purpleWizardBank == null ? null : purpleWizardBank.GetBullet(bullet.BankName);
        List<string> components = new List<string>();
        foreach (Component component in projectile.GetComponents<Component>())
            if (component != null) components.Add(component.GetType().FullName);
        BounceProjModifier bounce = projectile.GetComponent<BounceProjModifier>();
        TeleportProjModifier teleport = projectile.GetComponent<TeleportProjModifier>();
        PurpleWizardShot shot = new PurpleWizardShot
        {
            bullet = bullet,
            projectile = projectile,
            branch = branch,
            ordinal = run.shots.Count,
            bankKey = bullet.BankName,
            origin = bullet.Position,
            direction = bullet.Direction,
            speed = bullet.Speed,
            damage = projectile.baseData.damage,
            spawnTick = bullet.Tick,
            prefab = bankEntry == null || bankEntry.BulletObject == null ? null : bankEntry.BulletObject.name,
            sprite = projectile.sprite == null ? null : projectile.sprite.name,
            material = projectile.sprite == null || projectile.sprite.renderer == null
                || projectile.sprite.renderer.sharedMaterial == null ? null : projectile.sprite.renderer.sharedMaterial.name,
            width = projectile.sprite == null ? 0f : projectile.sprite.GetBounds().size.x,
            height = projectile.sprite == null ? 0f : projectile.sprite.GetBounds().size.y,
            components = String.Join(";", components.ToArray()),
            hitsPlayer = projectile.collidesWithPlayer,
            hitsTiles = projectile.specRigidbody != null && projectile.specRigidbody.CollideWithTileMap,
            visible = projectile.sprite != null && projectile.sprite.renderer != null && projectile.sprite.renderer.enabled,
            hasBounceModifier = bounce != null,
            teleportEnabledAtSpawn = teleport != null && teleport.enabled
        };
        if (bounce != null)
            bounce.OnBounce += delegate {
                if (shot.firstBounceTick < 0) shot.firstBounceTick = bullet.Tick;
                shot.lastBounceTick = bullet.Tick;
                shot.bounces++;
            };
        if (teleport != null)
            teleport.OnTeleport += delegate { shot.teleports++; shot.lastTeleportTick = bullet.Tick; };
        run.shots.Add(shot);
        purpleWizardShots.Add(bullet, shot);
        projectile.OnDestruction += delegate(Projectile ending) {
            if (purpleWizardRunning && shot.endTick < 0) shot.endTick = bullet.Tick;
        };
        Log("PURPLE-WIZARD spawn run=" + run.round + " ordinal=" + shot.ordinal + " branch=" + shot.branch
            + " bank=" + shot.bankKey + " type=" + bullet.GetType().FullName + " prefab=" + shot.prefab
            + " size=" + shot.width + "x" + shot.height + " damage=" + shot.damage
            + " player=" + shot.hitsPlayer + " tiles=" + shot.hitsTiles
            + " bounceMod=" + shot.hasBounceModifier + " teleportMod=" + (teleport != null));
    }

    // The mage's child inherits no RootTransform, so it is attached to the bullet that fired it,
    // recorded by the Fire prefix. Its world offset is the child's spawn position minus the parent's
    // script position at that exact Fire call, which is the Offset the original passed in.
    private void RecordPurpleWizardChild(Bullet bullet, Projectile projectile)
    {
        PurpleWizardShot parent;
        if (purpleWizardFiringParent == null || !purpleWizardShots.TryGetValue(purpleWizardFiringParent, out parent))
        { purpleWizardUnbound++; return; }
        Vector2 offset = bullet.Position - parent.bullet.Position;
        AIBulletBank.Entry bankEntry = purpleWizardBank == null ? null : purpleWizardBank.GetBullet(bullet.BankName);
        PurpleWizardChild child = new PurpleWizardChild
        {
            ordinal = parent.children.Count,
            tick = parent.bullet.Tick,
            pixelOffsetX = offset.x * 16f,
            pixelOffsetY = offset.y * 16f,
            worldOffsetX = offset.x,
            worldOffsetY = offset.y,
            direction = bullet.Direction,
            speed = bullet.Speed,
            damage = projectile.baseData.damage,
            prefab = bankEntry == null || bankEntry.BulletObject == null ? null : bankEntry.BulletObject.name,
            sprite = projectile.sprite == null ? null : projectile.sprite.name,
            visible = projectile.sprite != null && projectile.sprite.renderer != null && projectile.sprite.renderer.enabled,
            hitsPlayer = projectile.collidesWithPlayer
        };
        parent.children.Add(child);
        Projectile owned = projectile;
        RefreshPurpleWizardChildId(child, owned);
        Log("PURPLE-WIZARD child parent=" + parent.ordinal + " ordinal=" + child.ordinal + " tick=" + child.tick
            + " pixel=" + child.pixelOffsetX + "," + child.pixelOffsetY + " speed=" + child.speed
            + " prefab=" + child.prefab);
    }

    private void RefreshPurpleWizardChildId(PurpleWizardChild child, Projectile projectile)
    {
        IDictionary<Projectile, uint> ids = Field<IDictionary<Projectile, uint>>("hostProjectileIds");
        uint id;
        if (ids != null && projectile != null && ids.TryGetValue(projectile, out id)) child.worldId = id;
    }

    // The root's roles and the mage's child share WizardPurpleHomingShots1 as their declaring type,
    // so the branch is identified by the bank key the original constructors pass to base().
    private static string PurpleWizardBranchOf(Bullet bullet)
    {
        if (bullet == null) return null;
        string key = bullet.BankName;
        if (key == "knight" || key == "mage" || key == "bard" || key == "rogue") return key;
        if (key == "mage_fireball") return "mage_fireball";
        return null;
    }

    public static void PurpleWizardAfterTick(Bullet __instance)
    {
        RealPlayProbe p = instance;
        PurpleWizardShot shot;
        if (p == null || !p.purpleWizardRunning || !p.purpleWizardMotion
            || !p.purpleWizardShots.TryGetValue(__instance, out shot) || __instance.Destroyed) return;
        int tick = __instance.Tick;
        if (tick < 1 || tick <= shot.sampledTicks) return;
        PurpleWizardSample sample = new PurpleWizardSample
        {
            tick = tick,
            x = __instance.Position.x,
            y = __instance.Position.y,
            direction = __instance.Direction,
            speed = __instance.Speed,
            lostTarget = PurpleWizardHasLostTarget(__instance)
        };
        float offset = PurpleWizardHorizontalOffset == null || shot.bullet == null ? 0f
            : (float)PurpleWizardHorizontalOffset.GetValue(shot.bullet);
        sample.offsetError = p.PurpleWizardOffsetError(__instance, offset);
        sample.aimError = p.PurpleWizardAimError(__instance);
        sample.playerDistance = p.PurpleWizardPlayerDistance(__instance.Position);
        if (shot.branch == "bard")
        {
            // Read only for the evidence row. The assertion derives the cap from elapsed ticks, so a
            // one-tick lag between the script's read and this post-tick read cannot cause a verdict.
            sample.noTurnTimerRemaining = PurpleWizardNoTurnTimer == null || shot.bullet == null ? 0
                : (int)PurpleWizardNoTurnTimer.GetValue(shot.bullet);
            sample.turnSpeedObserved = -1;
        }
        if (shot.branch == "rogue")
        {
            TeleportProjModifier teleport = shot.projectile == null ? null : shot.projectile.GetComponent<TeleportProjModifier>();
            sample.teleportEnabled = teleport != null && teleport.enabled;
        }
        shot.motion.Add(sample);
        shot.samples++;
        shot.sampledTicks = tick;
        p.RefreshPurpleWizardId(shot);
    }

    // Read-only reimplementation of StoryBullet.OffsetAimDirection, used only to score the observed
    // direction; it never drives the bullet.
    private float PurpleWizardOffsetError(Bullet bullet, float horizontalOffset)
    {
        if (bullet == null || bullet.BulletManager == null) return float.NaN;
        Vector2 target = bullet.BulletManager.PlayerPosition();
        Vector2 position = bullet.Position;
        Vector2 toTarget = target - position;
        Vector2 sideways = toTarget.magnitude < Mathf.Abs(horizontalOffset) * 2f
            ? Vector2.zero : toTarget.Rotate(90f).normalized * horizontalOffset;
        float want = (target + sideways - position).ToAngle();
        return Mathf.DeltaAngle(bullet.Direction, want);
    }

    private float PurpleWizardAimError(Bullet bullet)
    {
        if (bullet == null || bullet.BulletManager == null) return float.NaN;
        float want = (bullet.BulletManager.PlayerPosition() - bullet.Position).ToAngle();
        return Mathf.DeltaAngle(bullet.Direction, want);
    }

    // Same read-only reimplementation of the script's static HasLostTarget; it labels a sample where
    // the original would have vanished, and never terminates the bullet ourselves.
    private static bool PurpleWizardHasLostTarget(Bullet bullet)
    {
        AIActor aiActor = bullet == null || bullet.BulletBank == null ? null : bullet.BulletBank.aiActor;
        return (bool)aiActor && !aiActor.TargetRigidbody && aiActor.CanTargetEnemies && !aiActor.CanTargetPlayers;
    }

    private float PurpleWizardPlayerDistance(Vector2 position)
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null) return float.NaN;
        return Vector2.Distance(player.specRigidbody == null ? (Vector2)player.transform.position
            : player.specRigidbody.UnitCenter, position);
    }

    private void RefreshPurpleWizardId(PurpleWizardShot shot)
    {
        if (shot.worldId != 0 || shot.projectile == null) return;
        IDictionary<Projectile, uint> ids = Field<IDictionary<Projectile, uint>>("hostProjectileIds");
        uint id;
        if (ids != null && ids.TryGetValue(shot.projectile, out id)) shot.worldId = id;
    }

    private void PurpleWizardCheck(bool passed, string name)
    {
        purpleWizardChecks.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        Log("PURPLE-WIZARD-CHECK " + passed + " " + name);
    }

    // A harness failure is not a product verdict: it is recorded, written into the evidence, and
    // never folded into the pass/fail checks.
    private void PurpleWizardHarnessFailure(string reason)
    {
        purpleWizardHarnessFailed = true;
        if (purpleWizardHarnessReason == null) purpleWizardHarnessReason = reason;
        Log("PURPLE-WIZARD-HARNESS-FAILURE " + reason);
    }

    // An uncovered boundary is neither a pass nor a failure: the assertion's scenario never occurred,
    // so it is recorded by name in the evidence and left out of the checks list. It deliberately does
    // not touch purpleWizardPassed or purpleWizardHarnessFailed.
    private void PurpleWizardUncovered(string name, string why)
    {
        purpleWizardUncovered = true;
        purpleWizardUncoveredItems.Add(name + " -- " + why);
        Log("PURPLE-WIZARD-UNCOVERED " + name + " (" + why + ")");
    }

    // Bank discovery: WizardPurpleHomingShots1 has zero referencers in decompiled/, so the only
    // honest way to find the actor that carries it is to ask the live database for a prefab whose
    // real bank exposes all four role keys with a non-null BulletObject. No GUID is guessed.
    private bool DiscoverPurpleWizardBank(out string problem)
    {
        problem = null;
        purpleWizardBankScan.Clear();
        purpleWizardPrefabToSpawn = null;
        List<KeyValuePair<string, AIActor>> candidates = new List<KeyValuePair<string, AIActor>>();
        if (EnemyDatabase.Instance == null)
        {
            problem = "EnemyDatabase is not available.";
            return false;
        }
        int scanned = 0;
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null) continue;
            scanned++;
            AIActor prefab;
            try { prefab = entry.GetPrefab<AIActor>(); }
            catch (Exception) { continue; }
            if (prefab == null || prefab.bulletBank == null) continue;
            // The original Top() dereferences `BulletBank.healthHaver` without a null check before it
            // fires anything, so a prefab without a health haver would only produce an NRE far from
            // its cause. Such a candidate is skipped and counted, never dereferenced.
            if (prefab.healthHaver == null) { purpleWizardBankNoHealth++; continue; }
            if (!PurpleWizardHasBankKey(prefab.bulletBank, "knight")
                || !PurpleWizardHasBankKey(prefab.bulletBank, "mage")
                || !PurpleWizardHasBankKey(prefab.bulletBank, "bard")
                || !PurpleWizardHasBankKey(prefab.bulletBank, "rogue")) continue;
            candidates.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
        }
        purpleWizardBankScanned = scanned;
        purpleWizardBankMatches = candidates.Count;
        if (candidates.Count == 0)
        {
            problem = "No EnemyDatabase prefab exposes all four bank keys knight/mage/bard/rogue with a health haver.";
            return false;
        }
        // Multiple matches: the lexicographically smallest entry name is used and the rest are only
        // registered. This is the contract's rule, not a preference for a nicer actor.
        candidates.Sort(delegate(KeyValuePair<string, AIActor> a, KeyValuePair<string, AIActor> b) {
            return String.CompareOrdinal(a.Key, b.Key);
        });
        for (int i = 0; i < candidates.Count; i++)
            purpleWizardBankScan.Add(candidates[i].Key + (i == 0 ? " (used)" : " (registered, not used)"));
        purpleWizardMatchedEntry = candidates[0].Key;
        purpleWizardPrefabToSpawn = candidates[0].Value;
        return true;
    }

    private static bool PurpleWizardHasBankKey(AIBulletBank bank, string key)
    {
        if (bank == null || bank.Bullets == null) return false;
        foreach (AIBulletBank.Entry entry in bank.Bullets)
            if (entry != null && entry.Name == key && entry.BulletObject != null) return true;
        return false;
    }

    // One round = one complete original volley. The seed is fixed before BulletScriptSource.Initialize
    // so the script's own BraveUtility.RandomizeArray consumes a known stream; the volley itself is
    // never cropped, reordered or re-weighted. After the volley the round's own bullets are given time
    // to reach their native ending before the next seed is tried.
    private IEnumerator PurpleWizardRound(int round, int seed)
    {
        PurpleWizardRun run = new PurpleWizardRun { round = round, seed = seed };
        purpleWizardRuns.Add(run);
        GameObject obj = new GameObject("etgm-purple-wizard-source-" + round);
        purpleWizardSourceObjects.Add(obj);
        obj.transform.position = purpleWizardActor.transform.position;
        BulletScriptSource source = obj.AddComponent<BulletScriptSource>();
        source.BulletManager = purpleWizardBank;
        source.BulletScript = new BulletScriptSelector {
            scriptTypeName = typeof(WizardPurpleHomingShots1).AssemblyQualifiedName
        };
        purpleWizardInitializing = source;
        purpleWizardPendingRun = run;
        UnityEngine.Random.InitState(seed);
        try { source.Initialize(); }
        finally { purpleWizardInitializing = null; purpleWizardPendingRun = null; }
        float until = Time.realtimeSinceStartup + PurpleWizardRoundSeconds;
        while (Time.realtimeSinceStartup < until)
        {
            bool complete = run.shots.Count >= PurpleWizardVolleyLength;
            bool ended = true;
            foreach (PurpleWizardShot shot in run.shots) if (shot.endTick < 0) ended = false;
            if (complete && ended) break;
            yield return null;
        }
        run.firedBranches = PurpleWizardBranchList(run);
        run.targetPresent = PurpleWizardHasBranch(run, PurpleWizardBranch);
        purpleWizardSeedsTried = round + 1;
        Log("PURPLE-WIZARD round=" + round + " seed=" + seed + " fired=" + run.firedBranches
            + " target=" + PurpleWizardBranch + " present=" + run.targetPresent);
    }

    private static string PurpleWizardBranchList(PurpleWizardRun run)
    {
        List<string> names = new List<string>();
        foreach (PurpleWizardShot shot in run.shots) names.Add(shot.branch);
        return String.Join(",", names.ToArray());
    }

    private static bool PurpleWizardHasBranch(PurpleWizardRun run, string branch)
    {
        if (branch == null) return false;
        foreach (PurpleWizardShot shot in run.shots) if (shot.branch == branch) return true;
        return false;
    }

    private IEnumerator PurpleWizardChecks()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null)
        {
            InstanceFatal(false, "FAIL_HARNESS", "no primary player is available for the purple wizard entry");
            yield break;
        }
        float maximum = player.healthHaver.GetMaxHealth(), health = player.healthHaver.GetCurrentHealth();
        bool adjusted = false;
        int oldFps = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        int requestedGroups = int.Parse(Arg("-etgm-projectile-count"), CultureInfo.InvariantCulture);
        int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
        try
        {
            projectileInstanceIssue = PurpleWizardIssue();
            purpleWizardMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            RoomHandler room = player.CurrentRoom;
            string problem;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out problem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            if (!instanceArenaIdentityOk)
            {
                InstanceFatal(false, "FAIL_ARENA", "purple wizard fixture arena is not established");
                yield break;
            }
            instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(room);
            instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash")).ToString("X8", CultureInfo.InvariantCulture);
            if (player.healthHaver.PreventAllDamage)
            {
                InstanceFatal(false, "NOT_OBSERVED", "normal damage must remain enabled");
                yield break;
            }
            player.healthHaver.SetHealthMaximum(1000f);
            player.healthHaver.ForceSetCurrentHealth(1000f);
            adjusted = true;
            Vector2 center = room.area.UnitCenter;
            player.WarpToPoint(center + new Vector2(role == "A" ? 9f : 6f, 0f), false, true);
            if (!DiscoverPurpleWizardBank(out problem))
            {
                InstanceFatal(false, "FAIL_HARNESS", problem + " scanned=" + purpleWizardBankScanned);
                WritePurpleWizardEvidence();
                yield break;
            }
            if (role == "A")
            {
                purpleWizardActor = AIActor.Spawn(purpleWizardPrefabToSpawn, center + new Vector2(-16f, -10f), room,
                    false, AIActor.AwakenAnimationType.Default, false);
                if (purpleWizardActor == null || purpleWizardActor.bulletBank == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "matched purple wizard actor/bank could not be spawned");
                    WritePurpleWizardEvidence();
                    yield break;
                }
                if (purpleWizardActor.behaviorSpeculator != null) purpleWizardActor.behaviorSpeculator.enabled = false;
                if (purpleWizardActor.aiShooter != null) purpleWizardActor.aiShooter.enabled = false;
                purpleWizardActor.State = AIActor.ActorState.Normal;
                purpleWizardActor.IsGone = false;
                // The original script asks the bank for the player position, and AIBulletBank only
                // answers with a real player when the actor actually has a target: with a null
                // TargetRigidbody it falls back to a cached point or the screen centre, which would
                // make every homing measurement meaningless. The target is the live player, set the
                // same way the game's own target behaviour sets it -- no behaviour, damage or
                // collision value is changed.
                purpleWizardActor.PlayerTarget = player;
                if (purpleWizardActor.TargetRigidbody == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "the spawned actor did not accept the live player as its target");
                    WritePurpleWizardEvidence();
                    yield break;
                }
                purpleWizardBank = purpleWizardActor.bulletBank;
                purpleWizardBank.OnBulletSpawned += OnPurpleWizardSpawned;
                yield return Wait("Purple wizard native source registered", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                        if (Member<AIActor>(entry.Value, "actor") == purpleWizardActor) return true;
                    return false;
                }, 10f);
            }
            yield return Barrier("purple-wizard-ready");
            projectileCaseFrames = new List<ProjectileCaseFrame>(20000);
            projectileCaseFrameDrops = 0;
            projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
            projectileCaseStarted = Time.realtimeSinceStartup;
            BeginProjectileCasePhase(1); yield return new WaitForSeconds(2f);
            yield return Barrier("purple-wizard-idle");
            BeginProjectileCasePhase(2);
            purpleWizardRunning = true;
            purpleWizardStarted = Time.realtimeSinceStartup;
            yield return Barrier("purple-wizard-observers-ready");
            if (role == "A")
            {
                // Motion keeps the first volley that really contains the requested role, retrying
                // seeds up to the contract's 32-round cap. Performance runs the requested number of
                // complete volleys, each of which must contain the requested role.
                int wanted = purpleWizardMotion ? 1 : Math.Max(1, requestedGroups);
                int kept = 0, seedRound = 0;
                while (kept < wanted && seedRound < PurpleWizardMaxSeeds)
                {
                    yield return StartCoroutine(PurpleWizardRound(seedRound, 1000003 + seedRound * 7919));
                    PurpleWizardRun run = purpleWizardRuns[purpleWizardRuns.Count - 1];
                    if (run.targetPresent) kept++;
                    else Log("PURPLE-WIZARD round=" + seedRound + " did not contain " + PurpleWizardBranch
                        + "; the complete volley was recorded and discarded, next seed");
                    seedRound++;
                    if (kept < wanted && seedRound < PurpleWizardMaxSeeds) yield return new WaitForSeconds(1f);
                }
                // Fewer complete volleys than requested is a harness shortfall, not a weaker product
                // result: forcing the count later ("at least one volley") would let a run that asked
                // for N volleys pass on 1.
                if (kept < wanted)
                    PurpleWizardHarnessFailure("only " + kept + " of " + wanted
                        + " requested complete volleys contained " + PurpleWizardBranch
                        + " within " + seedRound + " seeds; the seeds and fired branches are in the evidence");
            }
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until) yield return null;
            purpleWizardObservedSeconds = Time.realtimeSinceStartup - purpleWizardStarted;
            BeginProjectileCasePhase(3); yield return new WaitForSeconds(3f);
            ValidatePurpleWizard();
            WritePurpleWizardEvidence();
            yield return Barrier("purple-wizard-evidence");
            if (purpleWizardHarnessFailed)
                InstanceFatal(false, "FAIL_HARNESS", purpleWizardHarnessReason ?? "purple wizard harness did not produce a usable volley");
            else
                Check(purpleWizardPassed, "original WizardPurpleHomingShots1 " + PurpleWizardBranch + " observations recorded");
            yield return Barrier("purple-wizard-complete");
        }
        finally
        {
            purpleWizardRunning = false;
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps;
            QualitySettings.vSyncCount = oldVsync;
            if (purpleWizardBank != null) purpleWizardBank.OnBulletSpawned -= OnPurpleWizardSpawned;
            foreach (PurpleWizardShot shot in purpleWizardShots.Values)
                if (shot.projectile != null) shot.projectile.DieInAir();
            foreach (GameObject obj in purpleWizardSourceObjects)
                if (obj != null) UnityEngine.Object.Destroy(obj);
            if (purpleWizardActor != null) UnityEngine.Object.Destroy(purpleWizardActor.gameObject);
            if (adjusted && player != null && player.healthHaver != null && player.healthHaver.IsAlive)
            {
                player.healthHaver.SetHealthMaximum(maximum);
                player.healthHaver.ForceSetCurrentHealth(Mathf.Min(health, player.healthHaver.GetCurrentHealth()));
            }
            WritePurpleWizardEvidence();
        }
    }

    private int PurpleWizardIssue()
    {
        if (projectileInstanceId == PurpleWizardKnightInstanceId) return 53;
        if (projectileInstanceId == PurpleWizardMageInstanceId) return 54;
        if (projectileInstanceId == PurpleWizardBardInstanceId) return 55;
        return 56;
    }

    private void ValidatePurpleWizard()
    {
        string branch = PurpleWizardBranch;
        if (branch == null)
        {
            PurpleWizardHarnessFailure("requested branch is not one of knight/mage/bard/rogue");
            purpleWizardValidated = true;
            return;
        }
        List<PurpleWizardRun> kept = new List<PurpleWizardRun>();
        foreach (PurpleWizardRun run in purpleWizardRuns) if (run.targetPresent) kept.Add(run);
        // purpleWizardRuns is filled only by PurpleWizardRound, which only the authority runs, so a
        // client has no local volley by construction. Demanding one on the client would fail it here
        // and it would never reach its own branch below.
        PurpleWizardCheck(role != "A" || kept.Count > 0, "at least one complete original volley contained " + branch);
        PurpleWizardCheck(projectileCaseFrameDrops == 0, "bounded frame series has no dropped rows");
        PurpleWizardCheck(role != "A" || purpleWizardUnbound == 0, "every native spawn belonged to a recorded round");
        PurpleWizardCheck(purpleWizardDuplicates == 0, "no bullet was recorded twice");
        if (role == "B")
        {
            // The client must not execute its own randomized copy of the root script.
            PurpleWizardCheck(purpleWizardSources.Count == 0 && purpleWizardShots.Count == 0,
                "client does not execute another random original root");
            purpleWizardValidated = true;
            purpleWizardPassed = PurpleWizardAllChecks();
            return;
        }
        if (kept.Count == 0)
        {
            PurpleWizardHarnessFailure("all " + purpleWizardSeedsTried + " recorded seeds fired without " + branch
                + "; the seeds and fired branches are in the evidence");
            purpleWizardValidated = true;
            return;
        }
        foreach (PurpleWizardRun run in kept)
        {
            PurpleWizardCheck(run.shots.Count == PurpleWizardVolleyLength,
                "complete original volley of three roles, round " + run.round);
            foreach (PurpleWizardShot shot in run.shots)
                if (shot.branch == branch) PurpleWizardValidateTarget(shot, run);
        }
        purpleWizardValidated = true;
        purpleWizardPassed = PurpleWizardAllChecks();
    }

    private bool PurpleWizardAllChecks()
    {
        if (purpleWizardHarnessFailed) return false;
        foreach (Dictionary<string, object> item in purpleWizardChecks) if (!(bool)item["passed"]) return false;
        return true;
    }

    // Per-ticket acceptance. The four tickets share this file's scaffolding, not their verdicts.
    private void PurpleWizardValidateTarget(PurpleWizardShot shot, PurpleWizardRun run)
    {
        string tag = " round " + run.round + " ordinal " + shot.ordinal;
        PurpleWizardCheck(shot.prefab != null && shot.sprite != null && shot.width > 0f && shot.height > 0f && shot.visible,
            "original resource and visible dimensions" + tag);
        PurpleWizardCheck(shot.damage > 0f && shot.hitsPlayer, "normal damage and player collision" + tag);
        PurpleWizardCheck(shot.bankKey == PurpleWizardBranch, "bank key is the requested role" + tag);
        PurpleWizardCheck(shot.endTick >= 0, "native termination observed" + tag);
        // Both roles need a non-zero world id: the authority publishes it, but it is the client that
        // reads the id back out of the replicated map, so a client seeing zero is the louder defect.
        PurpleWizardCheck(shot.worldId != 0, "native world id assigned" + tag);
        float offset = PurpleWizardHorizontalOffset == null || shot.bullet == null ? float.NaN
            : (float)PurpleWizardHorizontalOffset.GetValue(shot.bullet);
        if (shot.branch == "knight")
        {
            PurpleWizardCheck(Math.Abs(offset - 1.5f) < .001f, "KnightBullet horizontalOffset 1.5" + tag);
            if (purpleWizardMotion) PurpleWizardValidateKnight(shot, tag);
        }
        else if (shot.branch == "mage")
        {
            PurpleWizardCheck(Math.Abs(offset - .5f) < .001f, "MageBullet horizontalOffset 0.5" + tag);
            if (purpleWizardMotion) PurpleWizardValidateMage(shot, tag);
        }
        else if (shot.branch == "bard")
        {
            PurpleWizardCheck(Math.Abs(offset + 1f) < .001f, "BardBullet horizontalOffset -1" + tag);
            PurpleWizardCheck(shot.hasBounceModifier, "BounceProjModifier mounted on the real projectile" + tag);
            if (purpleWizardMotion) PurpleWizardValidateBard(shot, tag);
        }
        else if (shot.branch == "rogue")
        {
            PurpleWizardCheck(Math.Abs(offset + 2f) < .001f, "RogueBullet horizontalOffset -2" + tag);
            PurpleWizardCheck(!shot.teleportEnabledAtSpawn, "TeleportProjModifier disabled at spawn" + tag);
            if (purpleWizardMotion) PurpleWizardValidateRogue(shot, tag);
        }
    }

    // Sample ticks: Bullet.DoTick runs the script task FIRST and increments Tick afterwards, and
    // PurpleWizardAfterTick is a postfix on DoTick, so a sample at tick N already reflects the script
    // state after the N-th DoTick. Wait(60) returns 60 and Task.Tick then stores m_wait = 60 - 1, so
    // the script is idle for samples 1..60 and resumes on sample 61. Every "after the wait" assertion
    // therefore samples 61 and every "before the wait" assertion samples 60.
    private void PurpleWizardValidateKnight(PurpleWizardShot shot, string tag)
    {
        PurpleWizardSample before = PurpleWizardAt(shot, 60), after = PurpleWizardAt(shot, 61);
        PurpleWizardCheck(before != null && Math.Abs(before.speed - 1f) < .01f, "speed 1 before the 60-tick wait" + tag);
        PurpleWizardCheck(after != null && Math.Abs(after.speed - 7f) < .01f, "speed 7 after the 60-tick wait" + tag);
        // KnightBullet turns with a 3-degree-per-tick cap, so the observed turn can be smaller but must
        // never exceed it. Only the comparison count makes the assertion meaningful: with no pair to
        // compare, the initialized worstTurn of 0 would pass the check without observing anything.
        float worstTurn = 0f;
        int turnPairs = 0;
        for (int i = 1; i < shot.motion.Count; i++)
        {
            PurpleWizardSample a = shot.motion[i - 1], b = shot.motion[i];
            if (b.tick < 62) continue;
            worstTurn = Mathf.Max(worstTurn, Mathf.Abs(Mathf.DeltaAngle(a.direction, b.direction)));
            turnPairs++;
        }
        if (turnPairs == 0)
            PurpleWizardUncovered("at most 3 degrees of turn per tick" + tag,
                "no consecutive sample pair both after the 60-tick wait was recorded");
        else
            PurpleWizardCheck(worstTurn <= 3f + .01f, "at most 3 degrees of turn per tick" + tag);
        // A 3-degree-per-tick cap means the heading error against the offset aim line shrinks by at
        // most 3 degrees per tick, so within one turn period it has converged to the cap.
        float tracking = PurpleWizardMinOffsetError(shot, 62, 120);
        PurpleWizardCheck(tracking >= 0f && tracking <= 3f + .01f,
            "observed heading converged to the horizontalOffset 1.5 aim heading within one turn period" + tag);
        // The original zeroes the lateral term of OffsetAimDirection once the player is closer than
        // |horizontalOffset| * 2 (3 units for the knight); the offsetError is built from that same
        // lateral term, so below the threshold the two aims coincide and the error must fall to no
        // worse than the best it reached while the term was still active. The original does NOT promise
        // that the plain heading error itself collapses to 3 degrees there: KnightBullet turns at most
        // 3 degrees per tick, so a moving player leaves a larger residual. The assertion is the
        // contract's existential one, so the best close sample is compared, not an arbitrary one.
        float closeBest = float.NaN;
        float farBest = float.NaN;
        bool sawClose = false;
        foreach (PurpleWizardSample sample in shot.motion)
        {
            if (sample.playerDistance < 3f)
            {
                sawClose = true;
                if (float.IsNaN(closeBest) || Math.Abs(sample.offsetError) < Math.Abs(closeBest))
                    closeBest = sample.offsetError;
                continue;
            }
            if (float.IsNaN(farBest) || Math.Abs(sample.offsetError) < Math.Abs(farBest)) farBest = sample.offsetError;
        }
        if (!sawClose || float.IsNaN(farBest))
            PurpleWizardUncovered("lateral offset cancels close to the player" + tag,
                "no sample below |horizontalOffset|*2 (3) player distance was observed, or none above it");
        else
            PurpleWizardCheck(Math.Abs(closeBest) <= Math.Abs(farBest) + .01f,
                "lateral offset cancels close to the player" + tag);
    }

    private void PurpleWizardValidateMage(PurpleWizardShot shot, string tag)
    {
        PurpleWizardSample slow = PurpleWizardAt(shot, 61);
        PurpleWizardCheck(slow != null && Math.Abs(slow.speed - 2f) < .01f, "speed 2 after the 60-tick wait" + tag);
        List<PurpleWizardChild> balls = shot.children;
        PurpleWizardCheck(balls.Count == 3, "exactly three original mage_fireball children" + tag);
        for (int i = 0; i < balls.Count; i++)
        {
            PurpleWizardCheck(balls[i].prefab != null && balls[i].sprite != null && balls[i].visible,
                "child " + i + " real visible resource" + tag);
            PurpleWizardCheck(balls[i].damage > 0f && balls[i].hitsPlayer, "child " + i + " normal damage/collision" + tag);
            // The original passes Offset(PixelToUnit(num2 * 5, 12)): five pixels to either side and
            // twelve pixels up. PixelToUnit divides by 16.
            PurpleWizardCheck(Math.Abs(Math.Abs(balls[i].pixelOffsetX) - 5f) < .01f,
                "child " + i + " pixel offset x is +/-5" + tag);
            PurpleWizardCheck(Math.Abs(balls[i].pixelOffsetY - 12f) < .01f,
                "child " + i + " pixel offset y is 12" + tag);
        }
        // The child tick is read straight from parent.bullet.Tick inside the Fire prefix, not taken
        // from a motion sample, so there is no sampling error to absorb: MageBullet decrements the same
        // cooldown once per script tick, which makes the gap exactly ShotCooldown = 60.
        for (int i = 1; i < balls.Count; i++)
            PurpleWizardCheck(balls[i].tick - balls[i - 1].tick == 60,
                "child " + i + " fired exactly one ShotCooldown after the previous" + tag);
        // Speed 7 is set only after the third child and one more full 60-tick cooldown has elapsed
        // (shotsFired == 3 && cooldown > 0, then cooldown counts 60 down to 0). Anchoring the sample to
        // the third child's own tick keeps a sample taken during an earlier, unrelated phase from
        // satisfying "after the third child" without the extra cooldown ever having run.
        PurpleWizardChild third = balls.Count == 0 ? null : balls[balls.Count - 1];
        PurpleWizardSample fast = null;
        if (third != null)
            foreach (PurpleWizardSample sample in shot.motion)
                if (Math.Abs(sample.speed - 7f) < .01f) { fast = sample; break; }
        PurpleWizardCheck(fast != null && third != null
            && fast.tick >= third.tick + 60 && fast.tick <= third.tick + 62,
            "speed 7 exactly one ShotCooldown after the third child" + tag);
    }

    private void PurpleWizardValidateBard(PurpleWizardShot shot, string tag)
    {
        PurpleWizardSample after = PurpleWizardAt(shot, 61);
        PurpleWizardCheck(after != null && Math.Abs(after.speed - 7f) < .01f, "speed 7 after the 60-tick wait" + tag);
        // This is about the teleport modifier, not about bouncing, so it runs on every flight: leaving
        // it below the bounce early-return would skip it whenever the bullet never bounced.
        PurpleWizardCheck(shot.teleports == 0, "no teleport modifier drive on the bard bullet" + tag);
        if (shot.bounces == 0)
        {
            // The modifier is mounted but the original never bounced on this flight; the ramp is
            // reported as uncovered, never answered by a synthetic bounce or a weaker substitute.
            PurpleWizardUncovered("turn within the post-bounce ramp" + tag,
                "the bard bullet never bounced inside this arena, so no tick after a bounce was observed");
            return;
        }
        int first = shot.firstBounceTick;
        // The original ramps its per-tick turn cap from 0 back to 3 over 60 ticks after a bounce. The
        // cap is derived from the observable elapsed ticks, not from the private timer: the script
        // reads the timer and then decrements it in the same tick, so a post-tick read would be one
        // tick late and could turn a correct ramp into a false failure. With timer set to 60 at the
        // bounce and decremented once per tick, the cap on the k-th tick after the bounce is
        // (int)Lerp(0,3,(k-1)/60). Only the first bounce window is asserted; each later bounce
        // repeats the same ramp, and only the first is guaranteed to have room inside the flight.
        // turnSpeed is the maxFrameDelta the original passes to ChangeDirection, i.e. an upper bound on
        // how far the bullet may turn on that tick, never a turn it must make: an already-aligned
        // bullet legitimately turns 0 degrees for the whole window. Only the bound is asserted, so the
        // window opens one tick past the bounce to keep the bounce's own direction change out of it.
        for (int i = 1; i < shot.motion.Count; i++)
        {
            PurpleWizardSample a = shot.motion[i - 1], b = shot.motion[i];
            if (b.tick < first + 2 || b.tick > first + 60) continue;
            float turn = Mathf.Abs(Mathf.DeltaAngle(a.direction, b.direction));
            float cap = (int)Mathf.Lerp(0f, 3f, (b.tick - first - 1) / 60f);
            PurpleWizardCheck(turn <= cap + .01f,
                "turn within the post-bounce ramp (cap " + cap + ", observed " + turn + ") at tick "
                + (b.tick - first) + " after the bounce" + tag);
        }
    }

    private void PurpleWizardValidateRogue(PurpleWizardShot shot, string tag)
    {
        PurpleWizardSample after = PurpleWizardAt(shot, 61);
        PurpleWizardCheck(after != null && after.teleportEnabled, "TeleportProjModifier enabled after the 60-tick wait" + tag);
        PurpleWizardCheck(after != null && Math.Abs(after.speed - 7f) < .01f, "speed 7 after the 60-tick wait" + tag);
        PurpleWizardCheck(after == null || PurpleWizardFirstEnabledTick(shot) >= 61,
            "TeleportProjModifier stayed disabled through the first 60 ticks" + tag);
        if (shot.teleports == 0)
        {
            PurpleWizardUncovered("the original lifetime ends within 80 ticks of the teleport" + tag,
                "the rogue bullet never teleported inside this arena, so the lifetime clamp was never reset");
            return;
        }
        // The original clamps its own loop counter, not the projectile lifetime field, so the only
        // observable consequence is that the loop ends no later than 80 ticks after the teleport. Each
        // teleport re-arms the clamp, so the last teleport is the right anchor. The end must also be a
        // collapse in the air: the script's own Vanish() reaches DestroyBullet -> DieInAir ->
        // HandleBulletDestruction and is therefore indistinguishable from a plain air expiry, so a
        // collision end (HitRigidbody/HitTile) would otherwise let an unrelated death look like the
        // clamp having fired.
        if (shot.nativeTermination != "DieInAir")
        {
            PurpleWizardUncovered("the original lifetime ends within 80 ticks of the teleport" + tag,
                "the bullet ended by " + (shot.nativeTermination ?? "an unrecorded native termination")
                + " (" + (shot.termination ?? "no hook fired") + ") instead of collapsing in the air, so this"
                + " end cannot be attributed to the script's own Vanish");
            return;
        }
        PurpleWizardCheck(shot.endTick <= shot.lastTeleportTick + 80 + 2,
            "the original lifetime ends within 80 ticks of the teleport" + tag);
    }

    // First tick at which the teleport modifier was observed enabled, or int.MaxValue when it never
    // was; the original enables it once, right after the 60-tick wait.
    private static int PurpleWizardFirstEnabledTick(PurpleWizardShot shot)
    {
        foreach (PurpleWizardSample sample in shot.motion)
            if (sample.teleportEnabled) return sample.tick;
        return int.MaxValue;
    }

    private static PurpleWizardSample PurpleWizardAt(PurpleWizardShot shot, int tick)
    {
        foreach (PurpleWizardSample sample in shot.motion) if (sample.tick == tick) return sample;
        return null;
    }

    private static float PurpleWizardMinOffsetError(PurpleWizardShot shot, int fromTick, int ticks)
    {
        float best = float.NaN;
        foreach (PurpleWizardSample sample in shot.motion)
        {
            if (sample.tick < fromTick || sample.tick > fromTick + ticks) continue;
            if (float.IsNaN(best) || Mathf.Abs(sample.offsetError) < Mathf.Abs(best)) best = sample.offsetError;
        }
        return float.IsNaN(best) ? -1f : Mathf.Abs(best);
    }

    private void WritePurpleWizardEvidence()
    {
        List<Dictionary<string, object>> runs = new List<Dictionary<string, object>>();
        foreach (PurpleWizardRun run in purpleWizardRuns)
        {
            List<Dictionary<string, object>> shots = new List<Dictionary<string, object>>();
            foreach (PurpleWizardShot shot in run.shots)
                shots.Add(ChancebulonObject("ordinal", shot.ordinal, "branch", shot.branch, "bankKey", shot.bankKey,
                    "worldId", shot.worldId, "direction", shot.direction, "speed", shot.speed,
                    "prefab", shot.prefab, "sprite", shot.sprite, "material", shot.material,
                    "components", shot.components, "width", shot.width, "height", shot.height,
                    "visible", shot.visible, "damage", shot.damage, "collidesWithPlayer", shot.hitsPlayer,
                    "collidesWithTileMap", shot.hitsTiles, "spawnTick", shot.spawnTick, "endTick", shot.endTick,
                    "termination", shot.termination, "nativeTermination", shot.nativeTermination,
                    "samples", shot.samples,
                    "hasBounceModifier", shot.hasBounceModifier, "bounces", shot.bounces,
                    "lastBounceTick", shot.lastBounceTick, "teleportEnabledAtSpawn", shot.teleportEnabledAtSpawn,
                    "teleports", shot.teleports, "lastTeleportTick", shot.lastTeleportTick,
                    "children", PurpleWizardChildRows(shot)));
            runs.Add(ChancebulonObject("round", run.round, "seed", run.seed, "firedBranches", run.firedBranches,
                "targetPresent", run.targetPresent, "shots", shots));
        }
        List<float> times = new List<float>(); int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "purple-wizard-frames.tsv")))
        {
            writer.WriteLine("seconds\tphase\tframeMs\tworldProjectiles\tgc0\tframe\tstartTick\tendTick");
            foreach (ProjectileCaseFrame frame in projectileCaseFrames ?? new List<ProjectileCaseFrame>())
            {
                writer.WriteLine(frame.seconds.ToString("R", CultureInfo.InvariantCulture) + "\t" + frame.phase + "\t"
                    + frame.ms.ToString("R", CultureInfo.InvariantCulture) + "\t" + frame.count + "\t" + frame.gc0 + "\t"
                    + frame.frame + "\t" + frame.startTick + "\t" + frame.endTick);
                if (frame.phase != 2) continue;
                times.Add(frame.ms); if (frame.ms > 50f) over50++; if (frame.ms > 100f) over100++;
                if (firstGc < 0) firstGc = frame.gc0; lastGc = frame.gc0;
            }
        }
        times.Sort();
        string branch = PurpleWizardBranch ?? "?";
        Dictionary<string, object> evidence = ChancebulonObject("schema", 1, "issue", PurpleWizardIssue(),
            "instanceId", projectileInstanceId,
            "projectileId", "PRJ-ENEMY-WIZARDPURPLE-" + PurpleWizardBranchSuffix(branch),
            "role", role, "validated", purpleWizardValidated, "passed", purpleWizardPassed,
            "harnessFailed", purpleWizardHarnessFailed, "harnessReason", purpleWizardHarnessReason,
            "status", purpleWizardHarnessFailed ? "FAIL_HARNESS" : purpleWizardPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "selector", typeof(WizardPurpleHomingShots1).FullName, "branch", branch,
            "measurement", purpleWizardMotion ? "Motion" : "Performance",
            "actorEntry", purpleWizardMatchedEntry, "bankMatches", purpleWizardBankMatches,
            "bankScanned", purpleWizardBankScanned, "bankSkippedNoHealthHaver", purpleWizardBankNoHealth,
            "bankScan", purpleWizardBankScan,
            "seedsTried", purpleWizardSeedsTried, "runs", runs,
            "unbound", purpleWizardUnbound, "duplicates", purpleWizardDuplicates, "checks", purpleWizardChecks,
            "uncovered", purpleWizardUncovered, "uncoveredCount", purpleWizardUncoveredItems.Count,
            "uncoveredItems", purpleWizardUncoveredItems,
            "frameDrops", projectileCaseFrameDrops,
            "sampleSeconds", purpleWizardObservedSeconds, "frames", times.Count,
            "p50Ms", ProjectileCasePercentile(times, .5f), "p95Ms", ProjectileCasePercentile(times, .95f),
            "p99Ms", ProjectileCasePercentile(times, .99f), "maximumMs", times.Count == 0 ? 0f : times[times.Count - 1],
            "framesOver50", over50, "framesOver100", over100, "gc0", firstGc < 0 ? 0 : lastGc - firstGc,
            "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
            "arenaLayoutHash", instanceArenaLayoutHash, "arenaRoomIndex", instanceArenaRoomIndex,
            "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            "fixtureHealth", 1000f, "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            "boundary", "One complete original three-role volley per recorded seed; the requested role is selected by reseeding, never by cropping the other roles. Motion re-implements only the original OffsetAimDirection/HasLostTarget for scoring, and that reimplementation only ever scores: it never drives the bullet. A branch whose post-bounce or post-teleport behaviour does not occur inside the arena is recorded as uncovered, not replaced. This is the " + branch + " ticket only.");
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed) throw new InvalidDataException("Purple wizard evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"), fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
    }

    private static string PurpleWizardBranchSuffix(string branch)
    {
        if (branch == "knight") return "KNIGHT";
        if (branch == "mage") return "MAGE";
        if (branch == "bard") return "BARD";
        return "ROGUE";
    }

    private static List<Dictionary<string, object>> PurpleWizardChildRows(PurpleWizardShot shot)
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (PurpleWizardChild child in shot.children)
            rows.Add(ChancebulonObject("ordinal", child.ordinal, "tick", child.tick,
                "pixelOffsetX", child.pixelOffsetX, "pixelOffsetY", child.pixelOffsetY,
                "worldOffsetX", child.worldOffsetX, "worldOffsetY", child.worldOffsetY,
                "direction", child.direction, "speed", child.speed, "damage", child.damage,
                "prefab", child.prefab, "sprite", child.sprite, "visible", child.visible,
                "collidesWithPlayer", child.hitsPlayer, "worldId", child.worldId));
        return rows;
    }
}
