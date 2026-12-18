// #72: CircleBurstChallengeModifier -- the challenge modifier's warn-then-close electric chain ring.
// One ticket, one instance id ("circleburst-challenge-links"), one subject.
//
// Ticket: docs/current/w1-tickets-20261017/issue-72.md, test id challenge-circle-electric-links,
// entry id ATK-CHALLENGE-CIRCLE-LINK.
//
// THE SPAWN POINT, VERIFIED BEFORE WRITING (the ticket demands this and forbids force-fitting this
// modifier into an enemy barrage; it is a ChallengeModifier, not an enemy script):
//
//   decompiled/CircleBurstChallengeModifier.cs:9   `class ... : ChallengeModifier` -- a MonoBehaviour
//                                                  on the `_ChallengeManager` prefab. There is no AIActor.
//   :101  `SpawnBulletScript(null, BulletScript, GetComponent<AIBulletBank>(), pos, ...)` -- owner is
//         NULL, the bank is the modifier's OWN bank, the position is a cell the original's own
//         `GetAppropriateSpawnPointForChallengeBurst` (:74-89) chose.
//   :128-131 the private `SpawnBulletScript` is a one-line `StartCoroutine(HandleSpawnBulletScript(...))`.
//   :133-155 `HandleSpawnBulletScript`, the real sequence:
//             (a) spawn tellVFX and pump `yield return null` while `instanceVFX && instanceVFX.activeSelf`
//                 -- THE WARN. The pump condition is the tell object's own liveness, so that is what
//                 this driver samples.
//             (b) `SpawnManager.SpawnBulletScript(aiActor: null, ...)` -- THE VOLLEY.
//             (c) the two lines that CLOSE THE RING: `m_firstCLM.ForcedLinkProjectile = m_lastCLM.projectile`
//                 and `m_lastCLM.BackLinkProjectile = m_firstCLM.projectile`.
//   :157-181 `OnBulletCreated` attaches `ChainLightningModifier` to every endpoint and chains each
//         new component's ForcedLinkProjectile to the previous endpoint.
//
//   decompiled/SpawnManager.cs:351-390 is where that volley is really built: a new
//   "Temp BulletScript Spawner" GameObject gets a COPY of the source bank with `gameActor = owner`
//   (null here) and `aiActor` only when the owner is an AIActor (not here), plus a fresh
//   `BulletScriptSource` whose `Initialize()` runs synchronously. That identity -- a null gameActor
//   with `ActorName == "#TRAP"` -- is exactly how this driver recognises the challenge's own volley
//   and excludes every enemy and player bank.
//
//   `src/` contains ZERO references to ChainLightning/CircleBurst, and the product's enemy-projectile
//   channel cannot take this volley: `EnemyBankProjectileCreated` (src/EtgMultiplayerProjectiles.cs:135)
//   routes a bank with `aiActor == null` into `HandleTrapBankProjectile`, which returns immediately
//   because (a) `bank.gameActor != null` (the temp spawner's bank HAS a gameActor field, set to the
//   null owner) and (b) the bank is under no CartTurretController/SimpleTurretController. That is a
//   measured claim this driver scores, not an assumption.
//
// HOW THIS DRIVER DRIVES IT -- the game's own path, nothing synthesized:
//   The live prefab's own component is cloned with `UnityEngine.Object.Instantiate(modifier.gameObject)`,
//   which is verbatim what `decompiled/ChallengeManager.cs:341` does when it activates a challenge. The
//   clone carries the prefab's REAL serialized values (tellVFX, ChainLightningVFX, the BulletScript
//   selector, the bank, NearRadius/FarRadius/StartDelay/TimeBetweenWaves), and its own `Start`/`Update`
//   tick the waves on the original's own cadence. This driver never calls the private
//   SpawnBulletScript, never picks a spawn cell itself, never names a script type, never invents a
//   default ring and never re-implements a trajectory. A self-added component is deliberately NOT used:
//   it would carry none of the prefab's serialized values, i.e. exactly the "source default posing as
//   a prefab value" the ticket forbids.
//
// WHAT IS MEASURED, per the ticket's acceptance checklist:
//   * the prefab's own bindings, read off the live component (source defaults never claimed as prefab
//     values; the BulletBank key is never claimed as the prefab name -- both are published separately);
//   * the warn: the tellVFX instance's real spawn frame and the frame it stopped being alive, and that
//     the first endpoint spawned at or after that frame;
//   * the closing ring, read off the live `ForcedLinkProjectile`/`BackLinkProjectile` the original's
//     own OnBulletCreated wrote (first->last and last->first);
//   * the moving link: the segment the original handed to `ApplyLinearDamage` (its own two unit
//     centres) really changes between samples, and its own tk2dTiledSprite exists, carrying the
//     DamagesPlayers material write (ChainLightningModifier.cs:95-101);
//   * one real LINE contact: `ApplyLinearDamage` returns true for a player and the live player's health
//     falls across that very call -- so the damage is proved to be the SEGMENT (BraveUtility
//     .LineIntersectsAABB), not an endpoint collision;
//   * per-id authority/client comparison of existence, trajectory, sprite and renderer, and the honest
//     measurement of whether the product replicates the link component at all (src/EtgMultiplayerProjectiles.cs:1176-1183
//     disables auxiliary MonoBehaviours on replicas);
//   * Motion vs Performance frame percentiles, GC, drops and uncovered items.
//
// INTEGRATOR: this file supplies three call sites inside etg-test-lab/offline/Infrastructure/RealPlayProbe.cs, and the three
// shared registration files take append-only additions (no existing line is changed). The sites are
//   (1) etg-test-lab/offline/Infrastructure/RealPlayProbe.cs, the Awake() diagnostic-install chain:
//           InstallCircleBurstDiagnostics(observation);
//   (2) etg-test-lab/offline/Infrastructure/RealPlayProbe.cs, the LateUpdate() observation block:
//           if (CircleBurstMode) ObserveCircleBurstFrame();
//   (3) etg-test-lab/offline/Infrastructure/RealPlayProbe.cs, the ProjectileInstanceMode check dispatch chain (the else-chain that
//       ends in ProjectileInstanceChecks()):
//           else if (CircleBurstMode) yield return CircleBurstChecks();
//   (4) etg-test-lab/offline/Gameplay/RealPlayProjectileInstanceArena.cs, the Admissions table:
//           new Admission(CircleBurstChallengeInstanceId, Default),
//   (5) etg-test-lab/offline/Infrastructure/run_real_play_probe.ps1, BOTH the copied-source name list and the csc source list:
//           'CircleBurstChallengeInstance.cs'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Brave.BulletScript;
using Dungeonator;
using FullSerializer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    // This ticket's own instance id. Every other id is refused by the shared arena admission and by
    // this driver's own Mode gate, so no neighbour's run can answer this ticket.
    private const string CircleBurstInstanceId = "circleburst-challenge-links";
    private const int CircleBurstIssue = 72;
    private const string CircleBurstProjectileId = "ATK-CHALLENGE-CIRCLE-LINK";

    // Bounds, each with the arithmetic that derives it from the real worst case.
    //
    // CAP A -- endpoints recorded per wave. The selector the prefab names is a prefab value, so the
    // count is discovered, not assumed; but the two Script classes in the game that a
    // CircleBurstChallengeModifier's ring can name (decompiled/ShockwaveChallengeCircleBurst.cs and
    // decompiled/CircleBurst12.cs) both declare `const int NumBullets = 12` and Fire exactly 12. A
    // ceiling of 64 is 5.33x that, so no realistic authored selector is cropped, and a wave that
    // somehow exceeded it is COUNTED (circleBurstWavesTruncated) and named through the uncovered
    // machinery with its true count -- never silently dropped.
    private const int CircleBurstMaxEndpointsPerWave = 64;
    // CAP B -- the whole-observation replica table. Worst case: 32 waves x 12 endpoints = 384 distinct
    // authority world ids, and the client may hold a replica of each; 4096 is 10.7x that. A cap hit is
    // counted (circleBurstRemoteIdsDropped) and named through the unobserved machinery, so a cropped
    // replica table can never be read as a sync gap.
    private const int CircleBurstRemoteMaximumIds = 4096;
    // CAP C -- the per-endpoint series (link segments and replica positions). The link lifetime is the
    // endpoints' flight, which the original gives at most a few hundred 60 Hz physics ticks; 300 keeps
    // a whole short flight and a full second of a long one. A cap hit is counted and named.
    private const int CircleBurstMaximumSamples = 300;
    private const int CircleBurstInFireCaptureLimit = 3;
    private const float CircleBurstInFireCaptureSpacing = 12f;
    // The original writes 0.5f in its own DamagesPlayers branch (ChainLightningModifier.cs:191); this is
    // the value the driver checks the live component against, never a value it writes itself.
    private const float CircleBurstExpectedDamagePerHit = 0.5f;
    private const float CircleBurstPlayerHealthStaged = 100f;

    private bool CircleBurstMode
    {
        get { return String.Equals(projectileInstanceId, CircleBurstInstanceId, StringComparison.Ordinal); }
    }

    // ---------------------------------------------------------------- recorded objects

    private sealed class CircleBurstTell
    {
        public GameObject instance;
        public int wave, spawnFrame = -1, endFrame = -1;
    }

    private sealed class CircleBurstEndpoint
    {
        public Bullet bullet;
        public Projectile projectile;
        public ChainLightningModifier link;
        public CircleBurstWave wave;
        public int ordinal, packetIndex, fireFrame, endTick = -1;
        public uint worldId;
        public string bankKey, prefab, sprite, components, termination;
        public float damage, speed, direction, width, height;
        public bool hitsPlayer, rendererEnabled;
        // The component's own closure state, read from the live object, never recomputed.
        public Projectile forcedLink, backLink;
        public bool linkForced, linkBack;
        // The per-tick link sample, taken from the two unit centres the original itself handed to
        // ApplyLinearDamage (ChainLightningModifier.cs:120) and from the component's own sprite.
        public int linkSamples, linkMovedSamples;
        public bool sawExtantLink, sawBlackBulletMaterial;
        public float blackBulletValue, emissiveColorPower;
        public Vector2 lastLinkStart, lastLinkEnd, linkStart, linkEnd;
        public float maximumLinkLength, totalLinkLength;
        public bool hasLastLink;
        public readonly List<Dictionary<string, object>> linkSeries = new List<Dictionary<string, object>>();
        // The original's own linear-damage verdict, per call.
        public int linearCalls, linearContacts, lineContactDamages;
        public float lineContactHealthDrop;
        public bool lastSegmentDamagedPlayer;
        // Screen evidence, measured separately from rendererEnabled.
        public int screenSamples, onScreenSamples, firstOnScreenTick = -1, lastOnScreenTick = -1;
        public bool cameraSampled, cameraAvailable;
    }

    private sealed class CircleBurstWave
    {
        public int wave, openFrame = -1, closeFrame = -1, firstBulletFrame = -1;
        public CircleBurstTell tell;
        public string scriptTypeName, bankKey, prefab, sprite;
        public int endpoints, endpointDrops, forcedLinks, backLinks;
        public bool ringClosed;
        public readonly List<CircleBurstEndpoint> nodes = new List<CircleBurstEndpoint>();
    }

    private sealed class CircleBurstReplica
    {
        public uint id;
        public int samples, onScreenSamples, missingProjectileSamples, missingSpriteSamples;
        public bool rendererEnabled, linkComponentPresent, linkComponentEnabled;
        public string spriteName, collection;
        public int firstFrame = -1, lastFrame = -1;
        public float firstX, firstY, lastX, lastY;
        public readonly List<Dictionary<string, object>> positions = new List<Dictionary<string, object>>();
    }

    private readonly Dictionary<Bullet, CircleBurstEndpoint> circleBurstNodes =
        new Dictionary<Bullet, CircleBurstEndpoint>();
    private readonly Dictionary<Projectile, CircleBurstEndpoint> circleBurstByProjectile =
        new Dictionary<Projectile, CircleBurstEndpoint>();
    private readonly List<CircleBurstEndpoint> circleBurstNodeList = new List<CircleBurstEndpoint>();
    private readonly List<CircleBurstWave> circleBurstWaves = new List<CircleBurstWave>();
    private readonly List<CircleBurstTell> circleBurstTells = new List<CircleBurstTell>();
    private readonly List<GameObject> circleBurstOwnedObjects = new List<GameObject>();
    private readonly List<Dictionary<string, object>> circleBurstChecks = new List<Dictionary<string, object>>();
    private readonly List<string> circleBurstUncoveredItems = new List<string>();
    private readonly List<string> circleBurstUnobserved = new List<string>();
    private readonly List<string> circleBurstGroupOrder =
        new List<string>(new string[] { "objectExists", "screenVisible", "peersSync", "performance" });
    private readonly Dictionary<string, List<Dictionary<string, object>>> circleBurstGroups =
        new Dictionary<string, List<Dictionary<string, object>>>();
    private readonly Dictionary<uint, CircleBurstReplica> circleBurstReplicaTable =
        new Dictionary<uint, CircleBurstReplica>();
    private readonly List<Dictionary<string, object>> circleBurstInFireCaptures = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> circleBurstCandidateEntries = new List<Dictionary<string, object>>();

    private GameObject circleBurstModifierObject;
    private CircleBurstChallengeModifier circleBurstModifier;
    private AIBulletBank circleBurstBank;
    private CircleBurstWave circleBurstActiveWave;
    private CircleBurstTell circleBurstNextWaveTell;
    private string circleBurstMatchedEntry, circleBurstHarnessReason, circleBurstDiscoveryProblem;
    private string circleBurstScriptTypeName, circleBurstBankKey, circleBurstPrefabName, circleBurstSpriteName;
    private string circleBurstBankActorName, circleBurstComponentList, circleBurstCurrentGroup = "objectExists";
    private bool circleBurstRunning, circleBurstValidated, circleBurstPassed, circleBurstHarnessFailed, circleBurstUncovered;
    private bool circleBurstMotion, circleBurstModifierDiscovered, circleBurstPrefabValuesRead, circleBurstSelectorResolved;
    // F2: the prefab's own selector type lives in Assembly-CSharp, so a bare Type.GetType from this
    // probe assembly cannot see it. These publish which resolution step really found it (and in which
    // assembly) as evidence, never a synthesized type name.
    private string circleBurstSelectorResolution = "not-attempted", circleBurstSelectorAssembly;
    private bool circleBurstSawRoomCameraCertificate, circleBurstCaptureRequested, circleBurstVolleyCoveredWindow;
    private bool circleBurstRegistrationGapNamed;
    private int circleBurstDuplicates, circleBurstWavesTruncated, circleBurstTotalLinks;
    private int circleBurstRemoteIdsDropped, circleBurstSeriesDrops, circleBurstWindowFrames, circleBurstWindowBulletFrames;
    private int circleBurstWindowPeakBullets, circleBurstCaptureFailed, circleBurstHealthRetops, circleBurstNonFinite;
    private int circleBurstCameraFixtureFrames, circleBurstCameraNativeFrames, circleBurstTellInstances;
    private int circleBurstBankEntryCount, circleBurstBankUsableEntryCount, circleBurstBankKeyCandidates;
    private int circleBurstReplicaLinkPresent, circleBurstReplicaLinkEnabled, circleBurstReplicaRendererDisabled;
    private int circleBurstReplicaReceived, circleBurstReplicaSampled, circleBurstReplicaOnScreen;
    private int circleBurstNativeSpawnCalls, circleBurstNativeEndpoints, circleBurstForeignBankSpawns;
    private float circleBurstNextCaptureAt, circleBurstStarted, circleBurstObservedSeconds;
    private bool circleBurstHasTellVfx, circleBurstHasChainVfx, circleBurstHasBulletScript, circleBurstHasBank;
    private float circleBurstNearRadius, circleBurstFarRadius, circleBurstStartDelay, circleBurstTimeBetweenWaves;
    // The linear-damage hook needs the segment and the pre-call health, captured by a prefix and
    // compared by the matching postfix because the original's own bool is only readable there.
    private CircleBurstEndpoint circleBurstLinearNode;
    private Vector2 circleBurstLinearStart, circleBurstLinearEnd;
    private float circleBurstLinearPreHealth = -1f;
    private RoomHandler circleBurstRoom;

    // ---------------------------------------------------------------- harmony install

    private void InstallCircleBurstDiagnostics(Harmony observation)
    {
        if (!CircleBurstMode) return;
        // The tell: this is the exact overload the original calls at CircleBurstChallengeModifier.cs:138.
        observation.Patch(AccessTools.Method(typeof(SpawnManager), "SpawnVFX",
                new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion) }),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "CircleBurstAfterSpawnVfx"));
        // Every endpoint of the challenge's own volley. BulletSpawnedHandler invokes the bank's
        // OnBulletSpawned (which is the modifier's OnBulletCreated, attaching the ChainLightningModifier)
        // BEFORE returning, so this postfix sees a fully wired endpoint.
        observation.Patch(AccessTools.Method(typeof(AIBulletBank), "BulletSpawnedHandler",
                new Type[] { typeof(Bullet) }),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "CircleBurstAfterBulletSpawned"));
        // The link's own per-physics-tick update, read right after the original wrote it.
        observation.Patch(AccessTools.Method(typeof(ChainLightningModifier), "PostRigidbodyUpdate"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "CircleBurstAfterPostRigidbody"));
        // The line-damage decision itself, bracketed so the original's own bool AND the live player's
        // real health change across one call are both observed.
        observation.Patch(AccessTools.Method(typeof(ChainLightningModifier), "ApplyLinearDamage",
                new Type[] { typeof(Vector2), typeof(Vector2) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "CircleBurstBeforeLinearDamage"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "CircleBurstAfterLinearDamage"));
    }

    public static void CircleBurstAfterSpawnVfx(GameObject __result)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.circleBurstRunning || __result == null) return;
        if (p.circleBurstModifier == null || p.circleBurstModifier.tellVFX == null) return;
        // Only the discovered prefab's own tell counts: the arena, the probe and every other VFX spawn
        // share this overload, and attributing someone else's object to this wave would invent an
        // ordering that never happened.
        if (!CircleBurstIsTellInstance(__result, p.circleBurstModifier.tellVFX)) return;
        p.circleBurstTellInstances++;
        p.circleBurstTells.Add(new CircleBurstTell {
            instance = __result, spawnFrame = Time.frameCount,
            wave = p.circleBurstWaves.Count > 0 ? p.circleBurstWaves.Count - 1 : -1
        });
    }

    private static bool CircleBurstIsTellInstance(GameObject candidate, GameObject prefab)
    {
        if (candidate == null || prefab == null) return false;
        if (ReferenceEquals(candidate, prefab)) return true;
        // SpawnVFX instantiates a clone, so the clone carries the prefab's own name.
        string a = candidate.name, b = prefab.name;
        return a != null && b != null && (a == b || a.StartsWith(b, StringComparison.Ordinal));
    }

    public static void CircleBurstAfterBulletSpawned(Bullet __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.circleBurstRunning || __instance == null) return;
        p.circleBurstNativeSpawnCalls++;
        AIBulletBank bank = __instance.BulletBank;
        // The challenge's own volley identity, exactly as SpawnManager.SpawnBulletScript builds it: a
        // cloned bank with the null owner in gameActor and the original's own "#TRAP" actor name.
        // Every enemy bank (gameActor set) and every other ownerless bank is excluded.
        if (bank == null || bank.gameActor != null
            || bank.ActorName != StringTableManager.GetEnemiesString("#TRAP"))
        {
            p.circleBurstForeignBankSpawns++;
            return;
        }
        // THE TELL'S END MUST BE REGISTERED BEFORE ITS VOLLEY IS ATTRIBUTED, and this hook is the only
        // place that can do it in time. The original's own pump is
        // `while (instanceVFX && instanceVFX.activeSelf) { ...; yield return null; }` and the instant that
        // loop exits it calls SpawnManager.SpawnBulletScript synchronously, which reaches this very
        // postfix. So the tell stops being alive and the volley is built in the SAME frame, during the
        // coroutine phase -- which Unity runs BETWEEN Update and LateUpdate. ObserveCircleBurstFrame
        // samples from LateUpdate, i.e. strictly AFTER this hook, so relying on it alone would hang the
        // warn of wave N on the first endpoint of wave N+1 (and leave wave 1 with no tell at all, which
        // the wrapper refuses). Registering the ended tell here pins the warn to the volley it really
        // warned for, and it is idempotent: a tell an earlier LateUpdate already ended is skipped.
        p.ObserveCircleBurstTells();
        p.OnCircleBurstEndpoint(__instance);
    }

    private void OnCircleBurstEndpoint(Bullet bullet)
    {
        Projectile projectile = bullet.Projectile;
        if (projectile == null) return;
        circleBurstNativeEndpoints++;
        if (circleBurstNodes.ContainsKey(bullet)) { circleBurstDuplicates++; return; }
        CircleBurstWave wave = circleBurstActiveWave;
        if (wave == null)
        {
            // The first endpoint after the warn opens the wave the original is about to close. A wave
            // with no tell record is a real case: a prefab whose tellVFX is null skips the warn at
            // :137 and fires straight away, which is recorded, not papered over.
            wave = new CircleBurstWave {
                wave = circleBurstWaves.Count, openFrame = Time.frameCount,
                tell = circleBurstNextWaveTell, scriptTypeName = circleBurstScriptTypeName,
                bankKey = circleBurstBankKey, prefab = circleBurstPrefabName, sprite = circleBurstSpriteName
            };
            if (wave.tell != null) wave.tell.wave = wave.wave;
            circleBurstNextWaveTell = null;
            circleBurstWaves.Add(wave);
            circleBurstActiveWave = wave;
        }
        if (wave.firstBulletFrame < 0) wave.firstBulletFrame = Time.frameCount;
        List<string> components = new List<string>();
        foreach (Component component in projectile.GetComponents<Component>())
            if (component != null) components.Add(component.GetType().FullName);
        AIBulletBank.Entry entry = circleBurstBank == null ? null : circleBurstBank.GetBullet(bullet.BankName);
        CircleBurstEndpoint node = new CircleBurstEndpoint {
            bullet = bullet, projectile = projectile, wave = wave,
            ordinal = circleBurstNodeList.Count, packetIndex = wave.nodes.Count,
            bankKey = bullet.BankName, fireFrame = Time.frameCount,
            direction = bullet.Direction, speed = bullet.Speed,
            damage = projectile.baseData == null ? 0f : projectile.baseData.damage,
            prefab = entry == null || entry.BulletObject == null ? null : entry.BulletObject.name,
            sprite = projectile.sprite == null ? null : projectile.sprite.name,
            width = projectile.sprite == null ? 0f : projectile.sprite.GetBounds().size.x,
            height = projectile.sprite == null ? 0f : projectile.sprite.GetBounds().size.y,
            components = String.Join(";", components.ToArray()),
            hitsPlayer = projectile.collidesWithPlayer,
            rendererEnabled = projectile.sprite != null && projectile.sprite.renderer != null
                && projectile.sprite.renderer.enabled
        };
        // The component the original's own OnBulletCreated attached to this very object.
        node.link = projectile.GetComponent<ChainLightningModifier>();
        // CAP A: a wave that really carried more endpoints than the bound is counted and named through
        // the uncovered machinery; its counted endpoints are still recorded, so the cropped tail can
        // never be read as a complete ring.
        if (wave.nodes.Count >= CircleBurstMaxEndpointsPerWave)
        {
            wave.endpointDrops++;
            circleBurstWavesTruncated++;
            return;
        }
        wave.nodes.Add(node);
        wave.endpoints++;
        circleBurstNodeList.Add(node);
        circleBurstNodes.Add(bullet, node);
        if (node.link != null) circleBurstByProjectile[projectile] = node;
        CircleBurstEndpoint owned = node;
        projectile.OnDestruction += delegate(Projectile ending) {
            if (!circleBurstRunning) return;
            if (owned.endTick < 0)
            {
                owned.endTick = owned.bullet == null ? 0 : owned.bullet.Tick;
                owned.termination = "OnDestruction";
            }
        };
        Log("CIRCLEBURST endpoint wave=" + wave.wave + " index=" + node.packetIndex + " frame=" + node.fireFrame
            + " bank=" + node.bankKey + " prefab=" + node.prefab + " damage=" + node.damage
            + " collidesWithPlayer=" + node.hitsPlayer + " link=" + (node.link != null)
            + " tellSet=" + (wave.tell != null));
    }

    public static void CircleBurstAfterPostRigidbody(ChainLightningModifier __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.circleBurstRunning || __instance == null || __instance.projectile == null) return;
        CircleBurstEndpoint node;
        if (!p.circleBurstByProjectile.TryGetValue(__instance.projectile, out node)) return;
        // The component's own tiled sprite and the material UpdateLinkToProjectile wrote for
        // DamagesPlayers. Read from the live object; nothing here is re-derived from the source text.
        tk2dTiledSprite extant = Member<tk2dTiledSprite>(__instance, "m_extantLink");
        node.linkSamples++;
        node.sawExtantLink = node.sawExtantLink || extant != null;
        if (extant != null)
        {
            Renderer renderer = extant.GetComponent<Renderer>();
            Material material = renderer == null ? null : renderer.material;
            if (material != null)
            {
                if (material.HasProperty("_BlackBullet"))
                {
                    node.blackBulletValue = material.GetFloat("_BlackBullet");
                    if (node.blackBulletValue > .9f) node.sawBlackBulletMaterial = true;
                }
                if (material.HasProperty("_EmissiveColorPower"))
                    node.emissiveColorPower = material.GetFloat("_EmissiveColorPower");
            }
        }
    }

    public static void CircleBurstBeforeLinearDamage(ChainLightningModifier __instance, Vector2 p1, Vector2 p2)
    {
        RealPlayProbe p = instance;
        if (p == null) return;
        p.circleBurstLinearNode = null;
        p.circleBurstLinearPreHealth = -1f;
        if (!p.circleBurstRunning || __instance == null || __instance.projectile == null) return;
        CircleBurstEndpoint node;
        if (!p.circleBurstByProjectile.TryGetValue(__instance.projectile, out node)) return;
        // p1 and p2 are the original's own two unit centres (ChainLightningModifier.cs:120): the exact
        // segment the original is about to test with BraveUtility.LineIntersectsAABB.
        p.circleBurstLinearNode = node;
        p.circleBurstLinearStart = p1;
        p.circleBurstLinearEnd = p2;
        p.circleBurstLinearPreHealth = p.CircleBurstTotalPlayerHealth();
    }

    public static void CircleBurstAfterLinearDamage(ChainLightningModifier __instance, bool __result)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.circleBurstRunning || __instance == null) return;
        CircleBurstEndpoint node = p.circleBurstLinearNode;
        p.circleBurstLinearNode = null;
        if (node == null) return;
        node.linearCalls++;
        Vector2 start = p.circleBurstLinearStart, end = p.circleBurstLinearEnd;
        float length = (end - start).magnitude;
        node.totalLinkLength += length;
        node.maximumLinkLength = Mathf.Max(node.maximumLinkLength, length);
        // The moving link: the segment the original itself rebuilt really changed since the previous
        // sample. This is the original's own geometry moving, not a re-simulated trajectory.
        if (node.hasLastLink && ((start - node.lastLinkStart).sqrMagnitude > 1e-6f
            || (end - node.lastLinkEnd).sqrMagnitude > 1e-6f)) node.linkMovedSamples++;
        node.hasLastLink = true;
        node.lastLinkStart = start;
        node.lastLinkEnd = end;
        node.linkStart = start;
        node.linkEnd = end;
        // CAP C: the per-endpoint link series is bounded and every drop is counted, so a truncated
        // series is visible rather than implied to be the whole flight.
        if (node.linkSeries.Count < CircleBurstMaximumSamples)
            node.linkSeries.Add(ChancebulonObject("tick", node.bullet == null ? 0 : node.bullet.Tick,
                "p1x", start.x, "p1y", start.y, "p2x", end.x, "p2y", end.y,
                "length", length, "damagedPlayer", __result));
        else p.circleBurstSeriesDrops++;
        if (!__result) return;
        // The original's own bool is true: this segment intersected something the component damages.
        // DamagesEnemies is false for this producer, so only the player branch can return true.
        node.linearContacts++;
        float after = p.CircleBurstTotalPlayerHealth();
        if (p.circleBurstLinearPreHealth >= 0f && after >= 0f
            && after < p.circleBurstLinearPreHealth - 1e-4f)
        {
            node.lineContactDamages++;
            node.lineContactHealthDrop += p.circleBurstLinearPreHealth - after;
            node.lastSegmentDamagedPlayer = true;
        }
        else node.lastSegmentDamagedPlayer = false;
        p.Log("CIRCLEBURST-LINE-DAMAGE index=" + node.packetIndex + " drop=" + node.lineContactHealthDrop
            + " contacts=" + node.linearContacts);
    }

    private float CircleBurstTotalPlayerHealth()
    {
        if (GameManager.Instance == null || GameManager.Instance.AllPlayers == null) return -1f;
        float total = 0f;
        bool any = false;
        for (int i = 0; i < GameManager.Instance.AllPlayers.Length; i++)
        {
            PlayerController player = GameManager.Instance.AllPlayers[i];
            if (player == null || player.healthHaver == null) continue;
            total += player.healthHaver.GetCurrentHealth();
            any = true;
        }
        return any ? total : -1f;
    }

    private uint CircleBurstWorldId(Projectile projectile)
    {
        if (projectile == null) return 0;
        IDictionary ids = Field<IDictionary>(role == "A" ? "hostProjectileIds" : "remoteProjectileIds");
        if (ids == null) return 0;
        foreach (DictionaryEntry entry in ids)
            if (ReferenceEquals(entry.Value, projectile)) return Convert.ToUInt32(entry.Key, CultureInfo.InvariantCulture);
        return 0;
    }

    // ---------------------------------------------------------------- discovery

    // The modifier is a ChallengeModifier, i.e. a component on the `_ChallengeManager` prefab: it has
    // no GUID and no EnemyDatabase row, so it is found through the manager's own two tables exactly as
    // the game's own TriggerNewChallenges walks them (decompiled/ChallengeManager.cs:300-360).
    private bool DiscoverCircleBurstModifier(out string problem)
    {
        problem = null;
        circleBurstModifierDiscovered = false;
        List<CircleBurstChallengeModifier> found = new List<CircleBurstChallengeModifier>();
        ChallengeManager manager = null;
        try { manager = ChallengeManager.Instance; } catch (Exception) { manager = null; }
        if (manager != null)
        {
            CollectCircleBurstModifiers(manager, found);
            circleBurstMatchedEntry = "ChallengeManager." + manager.name;
        }
        if (found.Count == 0)
        {
            // The manager prefab asset carries the same tables without the game's challenge mode being on.
            string[] paths = new string[] { "Global Prefabs/_ChallengeManager", "Global Prefabs/_ChallengeMegaManager" };
            foreach (string path in paths)
            {
                GameObject prefab = null;
                try { prefab = (GameObject)BraveResources.Load(path); }
                catch (Exception) { prefab = null; }
                if (prefab == null) continue;
                ChallengeManager holder = prefab.GetComponent<ChallengeManager>();
                if (holder == null) holder = prefab.GetComponentInChildren<ChallengeManager>(true);
                if (holder == null) continue;
                int before = found.Count;
                CollectCircleBurstModifiers(holder, found);
                if (found.Count > before && circleBurstMatchedEntry == null) circleBurstMatchedEntry = path;
            }
        }
        foreach (CircleBurstChallengeModifier candidate in found)
            if (candidate != null)
                circleBurstCandidateEntries.Add(ChancebulonObject("name", candidate.name,
                    "displayName", candidate.DisplayName, "instanceId", candidate.GetInstanceID()));
        if (found.Count == 0)
        {
            problem = "No CircleBurstChallengeModifier could be found in the live ChallengeManager's own"
                + " PossibleChallenges/BossChallenges tables or in the _ChallengeManager/_ChallengeMegaManager"
                + " prefab tables. The modifier has no GUID and no EnemyDatabase row, so those tables are"
                + " its only honest source.";
            circleBurstDiscoveryProblem = problem;
            return false;
        }
        // Multiple matches: the lexicographically smallest object name is used and the rest are
        // registered only. That is the driver contract's rule, not a preference for a nicer prefab.
        found.Sort(delegate(CircleBurstChallengeModifier a, CircleBurstChallengeModifier b) {
            return String.CompareOrdinal(a.name, b.name);
        });
        circleBurstModifier = found[0];
        circleBurstModifierDiscovered = true;
        return true;
    }

    private static int CollectCircleBurstModifiers(ChallengeManager manager, List<CircleBurstChallengeModifier> into)
    {
        if (manager == null) return 0;
        int before = into.Count;
        if (manager.PossibleChallenges != null)
            foreach (ChallengeDataEntry entry in manager.PossibleChallenges)
            {
                if (entry == null) continue;
                CircleBurstChallengeModifier modifier = entry.challenge as CircleBurstChallengeModifier;
                if (modifier != null && !into.Contains(modifier)) into.Add(modifier);
            }
        if (manager.BossChallenges != null)
            foreach (BossChallengeData boss in manager.BossChallenges)
            {
                if (boss == null || boss.Modifiers == null) continue;
                foreach (ChallengeModifier modifier in boss.Modifiers)
                {
                    CircleBurstChallengeModifier circle = modifier as CircleBurstChallengeModifier;
                    if (circle != null && !into.Contains(circle)) into.Add(circle);
                }
            }
        return into.Count - before;
    }

    // ---------------------------------------------------------------- per-frame sampler

    private void ObserveCircleBurstFrame()
    {
        if (!circleBurstRunning) return;
        ObserveCircleBurstTells();
        if (projectileCasePhase == 2)
        {
            int alive = projectileCaseMap == null ? 0 : projectileCaseMap.Count;
            circleBurstWindowFrames++;
            circleBurstWindowPeakBullets = Math.Max(circleBurstWindowPeakBullets, alive);
            if (alive > 0) circleBurstWindowBulletFrames++;
        }
        if (roomCameraEnabled)
        {
            circleBurstSawRoomCameraCertificate = true;
            if (roomCameraApplied != null && GameManager.HasInstance
                && GameManager.Instance.MainCameraController == roomCameraApplied) circleBurstCameraFixtureFrames++;
            else circleBurstCameraNativeFrames++;
        }
        CircleBurstKeepPlayerAlive();
        Camera camera = CircleBurstCamera();
        foreach (CircleBurstEndpoint node in circleBurstNodeList)
        {
            if (node.projectile == null || node.endTick >= 0) continue;
            node.screenSamples++;
            if (!node.cameraSampled) { node.cameraSampled = true; node.cameraAvailable = camera != null; }
            if (CircleBurstOnScreen(camera, node.projectile.transform.position))
            {
                node.onScreenSamples++;
                int tick = node.bullet == null ? 0 : node.bullet.Tick;
                if (node.firstOnScreenTick < 0) node.firstOnScreenTick = tick;
                node.lastOnScreenTick = tick;
            }
        }
        if (role == "B") ObserveCircleBurstReplicas(camera);
    }

    // The original's own warn pump reads exactly this: `while (instanceVFX && instanceVFX.activeSelf)`.
    // Sampling the tell object's liveness is therefore the faithful measurement of the warn's end, and
    // it covers a pooled despawn (activeSelf false) as well as a destroy.
    private void ObserveCircleBurstTells()
    {
        foreach (CircleBurstTell tell in circleBurstTells)
        {
            if (tell.endFrame >= 0) continue;
            if (tell.instance == null || !tell.instance.activeSelf)
            {
                tell.endFrame = Time.frameCount;
                // A tell ending is what arms the volley that belongs to THIS wave: the original's pump
                // exits the instant the tell stops being alive and fires its volley in that same frame
                // (CircleBurstChallengeModifier.cs:141-152). The ended tell is therefore handed to the
                // very next endpoint as its own wave's warn, not to the one after it. This routine is
                // called both from the spawn hook (in time to catch the same-frame hand-off) and from the
                // LateUpdate sampler; ending a tell that is already ended is skipped, so the two callers
                // cannot double-count.
                if (circleBurstActiveWave != null && circleBurstActiveWave.tell != tell)
                    circleBurstActiveWave.closeFrame = Time.frameCount;
                circleBurstActiveWave = null;
                circleBurstNextWaveTell = tell;
                Log("CIRCLEBURST tell ended spawn=" + tell.spawnFrame + " end=" + tell.endFrame
                    + " wave=" + tell.wave + " alive=" + (tell.instance != null));
            }
        }
    }

    // The measurement device must survive its own damage: the ring's line contact is real 0.5-per-hit
    // damage and could kill the observer before every acceptance point is read. The per-call health
    // delta above is taken inside one ApplyLinearDamage invocation, so it is unaffected by any re-top;
    // every re-top is counted and published.
    private void CircleBurstKeepPlayerAlive()
    {
        if (GameManager.Instance == null || GameManager.Instance.AllPlayers == null) return;
        for (int i = 0; i < GameManager.Instance.AllPlayers.Length; i++)
        {
            PlayerController player = GameManager.Instance.AllPlayers[i];
            if (player == null || player.healthHaver == null || !player.healthHaver.IsAlive) continue;
            if (player.healthHaver.GetMaxHealth() != CircleBurstPlayerHealthStaged)
            {
                player.healthHaver.SetHealthMaximum(CircleBurstPlayerHealthStaged);
                player.healthHaver.ForceSetCurrentHealth(CircleBurstPlayerHealthStaged);
                circleBurstHealthRetops++;
            }
        }
    }

    private Camera CircleBurstCamera()
    {
        if (!GameManager.HasInstance) return null;
        CameraController controller = GameManager.Instance.MainCameraController;
        return controller == null ? null : controller.Camera;
    }

    private static bool CircleBurstOnScreen(Camera camera, Vector3 world)
    {
        if (camera == null) return false;
        Vector3 viewport = camera.WorldToViewportPoint(world);
        return viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f
            && viewport.y >= 0f && viewport.y <= 1f;
    }

    // What the client really received, by world id. The link VFX and the line damage are deliberately
    // not demanded of a replica: src/EtgMultiplayerProjectiles.cs:1176-1183 disables every auxiliary
    // MonoBehaviour on a replica, so a client reporting a drawn link would be reporting its own
    // invention. Whether the link component is present and enabled on a replica is MEASURED and
    // published instead of assumed either way.
    private void ObserveCircleBurstReplicas(Camera camera)
    {
        try
        {
            IDictionary worlds = Field<IDictionary>("remoteProjectiles");
            if (worlds == null) return;
            foreach (DictionaryEntry entry in worlds)
            {
                uint id = Convert.ToUInt32(entry.Key, CultureInfo.InvariantCulture);
                CircleBurstReplica replica;
                if (!circleBurstReplicaTable.TryGetValue(id, out replica))
                {
                    // CAP B: a dropped id is an observation this peer was required to take and did not;
                    // it is counted and named by the sync group so the cropped table is never read as a
                    // sync gap.
                    if (circleBurstReplicaTable.Count >= CircleBurstRemoteMaximumIds)
                    {
                        circleBurstRemoteIdsDropped++;
                        continue;
                    }
                    replica = new CircleBurstReplica { id = id, firstFrame = Time.frameCount };
                    circleBurstReplicaTable.Add(id, replica);
                    circleBurstReplicaReceived++;
                }
                replica.lastFrame = Time.frameCount;
                object state = entry.Value;
                Projectile projectile = state == null ? null : Member<Projectile>(state, "projectile");
                if (projectile == null)
                {
                    replica.missingProjectileSamples++;
                    continue;
                }
                tk2dBaseSprite sprite = projectile.sprite;
                if (sprite == null)
                {
                    replica.missingSpriteSamples++;
                    continue;
                }
                replica.spriteName = sprite.name;
                replica.collection = sprite.Collection == null ? null : sprite.Collection.name;
                bool enabled = sprite.renderer != null && sprite.renderer.enabled;
                replica.rendererEnabled = replica.rendererEnabled || enabled;
                if (!enabled) circleBurstReplicaRendererDisabled++;
                // The product's own replica treatment, measured on the replica itself.
                ChainLightningModifier link = projectile.GetComponent<ChainLightningModifier>();
                if (link != null)
                {
                    replica.linkComponentPresent = true;
                    circleBurstReplicaLinkPresent++;
                    if (link.enabled) { replica.linkComponentEnabled = true; circleBurstReplicaLinkEnabled++; }
                }
                replica.samples++;
                circleBurstReplicaSampled++;
                Vector3 world = projectile.transform.position;
                if (replica.samples == 1) { replica.firstX = world.x; replica.firstY = world.y; replica.firstFrame = Time.frameCount; }
                replica.lastX = world.x; replica.lastY = world.y;
                // CAP C: the per-replica series is bounded and every drop is counted.
                if (replica.positions.Count < CircleBurstMaximumSamples)
                    replica.positions.Add(ChancebulonObject("frame", Time.frameCount, "x", world.x, "y", world.y,
                        "onScreen", CircleBurstOnScreen(camera, world)));
                else circleBurstSeriesDrops++;
                if (CircleBurstOnScreen(camera, world))
                {
                    replica.onScreenSamples++;
                    circleBurstReplicaOnScreen++;
                }
            }
        }
        catch (Exception error) { Log("CIRCLEBURST replica observation error=" + error); }
    }

    // ---------------------------------------------------------------- capture

    private bool CircleBurstCaptureDue()
    {
        if (!circleBurstRunning || circleBurstInFireCaptures.Count >= CircleBurstInFireCaptureLimit) return false;
        if (Time.realtimeSinceStartup < circleBurstNextCaptureAt) return false;
        return (projectileCaseMap == null ? 0 : projectileCaseMap.Count) > 0;
    }

    private IEnumerator CaptureCircleBurstInFire(string tag)
    {
        if (!circleBurstRunning) yield break;
        int alive = projectileCaseMap == null ? 0 : projectileCaseMap.Count;
        if (alive <= 0) yield break;
        List<uint> ids = CircleBurstAliveIds();
        int index = circleBurstInFireCaptures.Count + 1;
        string name = "circleburst-links-" + role + "-" + tag + "-"
            + index.ToString("D2", CultureInfo.InvariantCulture) + ".png";
        circleBurstNextCaptureAt = Time.realtimeSinceStartup + CircleBurstInFireCaptureSpacing;
        string path = Path.Combine(output, name);
        if (File.Exists(path)) { circleBurstCaptureFailed++; yield break; }
        Dictionary<string, object> row = ChancebulonObject("file", name, "role", role, "tag", tag,
            "requestFrame", Time.frameCount, "requestUnscaledTime", Time.unscaledTime,
            "liveProjectiles", alive, "worldIds", ids, "bytes", -1L, "sha256", null, "landed", false,
            "note", "request-time metadata; the asynchronous PNG may land on a later frame");
        circleBurstInFireCaptures.Add(row);
        circleBurstCaptureRequested = true;
        try { CaptureProbeScreenshot(path); }
        catch (Exception error) { Log("CIRCLEBURST capture error=" + error); circleBurstCaptureFailed++; yield break; }
        Log("CIRCLEBURST-CAPTURE request role=" + role + " file=" + name + " live=" + alive);
        float until = Time.realtimeSinceStartup + 10f;
        long last = -1;
        while (Time.realtimeSinceStartup < until)
        {
            long bytes = -1;
            try { if (File.Exists(path)) bytes = new FileInfo(path).Length; }
            catch (Exception) { }
            if (bytes > 0 && bytes == last) break;
            last = bytes;
            yield return null;
        }
        long landed = -1;
        try { if (File.Exists(path)) landed = new FileInfo(path).Length; }
        catch (Exception) { }
        row["bytes"] = landed;
        row["landed"] = landed > 0;
        if (landed > 0)
        {
            try { row["sha256"] = CircleBurstFileHash(path); }
            catch (Exception) { }
        }
        else circleBurstCaptureFailed++;
        Log("CIRCLEBURST-CAPTURE landed=" + (landed > 0) + " file=" + name + " bytes=" + landed);
    }

    private static string CircleBurstFileHash(string path)
    {
        using (FileStream stream = File.OpenRead(path))
        using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
        {
            byte[] digest = sha.ComputeHash(stream);
            System.Text.StringBuilder text = new System.Text.StringBuilder(digest.Length * 2);
            foreach (byte value in digest) text.Append(value.ToString("x2", CultureInfo.InvariantCulture));
            return text.ToString();
        }
    }

    private List<uint> CircleBurstAliveIds()
    {
        List<uint> ids = new List<uint>();
        if (role == "A")
        {
            foreach (CircleBurstEndpoint node in circleBurstNodeList)
            {
                uint id = CircleBurstWorldId(node.projectile);
                if (id != 0 && node.endTick < 0 && !ids.Contains(id)) ids.Add(id);
            }
            return ids;
        }
        foreach (uint id in circleBurstReplicaTable.Keys) ids.Add(id);
        return ids;
    }

    // ---------------------------------------------------------------- the entry

    private IEnumerator CircleBurstChecks()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null)
        {
            InstanceFatal(false, "FAIL_HARNESS", "no primary player is available for the circle burst challenge entry");
            yield break;
        }
        float maximum = player.healthHaver.GetMaxHealth(), health = player.healthHaver.GetCurrentHealth();
        bool adjusted = false;
        int oldFps = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        int requestedGroups = int.Parse(Arg("-etgm-projectile-count"), CultureInfo.InvariantCulture);
        int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
        try
        {
            projectileInstanceIssue = CircleBurstIssue;
            circleBurstMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            RoomHandler room = player.CurrentRoom;
            circleBurstRoom = room;
            string problem;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out problem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            if (!instanceArenaIdentityOk)
            {
                InstanceFatal(false, "FAIL_ARENA", "circle burst fixture arena is not established");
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
            player.healthHaver.SetHealthMaximum(CircleBurstPlayerHealthStaged);
            player.healthHaver.ForceSetCurrentHealth(CircleBurstPlayerHealthStaged);
            if (player.healthHaver.GetCurrentHealth() > player.healthHaver.GetMaxHealth() + .0001f)
            {
                InstanceFatal(false, "FAIL_HARNESS", "the player is above its health maximum, so the damage"
                    + " path is not in a usable state");
                yield break;
            }
            adjusted = true;
            if (!DiscoverCircleBurstModifier(out problem))
            {
                InstanceFatal(false, "FAIL_HARNESS", problem);
                WriteCircleBurstEvidence();
                yield break;
            }
            // The prefab's own serialized values, read off the live component. A source default must
            // never be presented as a prefab value, so every one of these is measured here and the ones
            // that are unbound are named individually during validation.
            circleBurstHasTellVfx = circleBurstModifier.tellVFX != null;
            circleBurstHasChainVfx = circleBurstModifier.ChainLightningVFX != null;
            circleBurstHasBulletScript = circleBurstModifier.BulletScript != null
                && !circleBurstModifier.BulletScript.IsNull;
            circleBurstScriptTypeName = circleBurstHasBulletScript
                ? circleBurstModifier.BulletScript.scriptTypeName : null;
            circleBurstNearRadius = circleBurstModifier.NearRadius;
            circleBurstFarRadius = circleBurstModifier.FarRadius;
            circleBurstStartDelay = circleBurstModifier.StartDelay;
            circleBurstTimeBetweenWaves = circleBurstModifier.TimeBetweenWaves;
            circleBurstPrefabValuesRead = true;
            circleBurstBank = circleBurstModifier.GetComponent<AIBulletBank>();
            circleBurstHasBank = circleBurstBank != null;
            if (circleBurstBank != null)
            {
                circleBurstBankActorName = circleBurstBank.ActorName;
                if (circleBurstBank.Bullets != null)
                    foreach (AIBulletBank.Entry entry in circleBurstBank.Bullets)
                    {
                        circleBurstBankEntryCount++;
                        if (entry != null && entry.BulletObject != null) circleBurstBankUsableEntryCount++;
                    }
            }
            // The prefab's own selector must resolve to a real Bullet type, or the original's own
            // CreateInstance would return null and no endpoint could exist. That is a harness fact, not
            // a product verdict.
            if (circleBurstHasBulletScript)
            {
                Type scriptType = CircleBurstResolveScriptType(circleBurstScriptTypeName,
                    out circleBurstSelectorResolution, out circleBurstSelectorAssembly);
                circleBurstSelectorResolved = scriptType != null && typeof(Bullet).IsAssignableFrom(scriptType);
            }
            if (!circleBurstHasBank || circleBurstBankUsableEntryCount == 0)
            {
                InstanceFatal(false, "FAIL_HARNESS", "the discovered CircleBurstChallengeModifier carries no"
                    + " usable AIBulletBank, and the original passes exactly that bank to"
                    + " SpawnManager.SpawnBulletScript (decompiled/CircleBurstChallengeModifier.cs:101);"
                    + " entries=" + circleBurstBankEntryCount + " usable=" + circleBurstBankUsableEntryCount);
                WriteCircleBurstEvidence();
                yield break;
            }
            if (!circleBurstSelectorResolved)
            {
                InstanceFatal(false, "FAIL_HARNESS", "the discovered prefab's own BulletScript selector '"
                    + circleBurstScriptTypeName + "' does not resolve to a Bullet type, so the original's own"
                    + " ring cannot be constructed and no source default may stand in for it");
                WriteCircleBurstEvidence();
                yield break;
            }
            // The bank key the selector's Script names, discovered from the live bank and never assumed.
            // A key that does not resolve to an entry with a real BulletObject cannot produce the volley.
            List<string> keys = new List<string>();
            foreach (AIBulletBank.Entry entry in circleBurstBank.Bullets)
                if (entry != null && entry.Name != null && entry.BulletObject != null && !keys.Contains(entry.Name))
                    keys.Add(entry.Name);
            keys.Sort(StringComparer.Ordinal);
            if (keys.Count == 0)
            {
                InstanceFatal(false, "FAIL_HARNESS", "the discovered bank exposes no named entry with a real BulletObject");
                WriteCircleBurstEvidence();
                yield break;
            }
            circleBurstBankKey = keys[0];
            circleBurstBankKeyCandidates = keys.Count;
            AIBulletBank.Entry chosen = circleBurstBank.GetBullet(circleBurstBankKey);
            circleBurstPrefabName = chosen == null || chosen.BulletObject == null ? null : chosen.BulletObject.name;
            Projectile template = chosen == null || chosen.BulletObject == null ? null : chosen.BulletObject.GetComponent<Projectile>();
            circleBurstSpriteName = template == null || template.sprite == null ? null : template.sprite.name;
            circleBurstComponentList = template == null ? null : CircleBurstComponentNames(template.gameObject);
            // Staging, so the ring's own chosen cell (5..9 units from every player) has room and the
            // whole ring fits the room-camera fixture. Only placement changes; the modifier, its prefab
            // values, its script, its bank, its VFX, damage and collisions are untouched.
            Vector2 center = room.area.UnitCenter;
            Vector2 playerPoint = center + new Vector2(role == "A" ? 5f : 4f, -5f);
            player.WarpToPoint(playerPoint, false, true);
            yield return Barrier("circleburst-ready");
            projectileCaseFrames = new List<ProjectileCaseFrame>(20000);
            projectileCaseFrameDrops = 0;
            projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
            projectileCaseStarted = Time.realtimeSinceStartup;
            BeginProjectileCasePhase(1); yield return new WaitForSeconds(2f);
            yield return Barrier("circleburst-idle");
            BeginProjectileCasePhase(2);
            circleBurstRunning = true;
            circleBurstStarted = Time.realtimeSinceStartup;
            if (role == "A")
            {
                // The original's own component, on its own cloned GameObject, exactly as
                // decompiled/ChallengeManager.cs:341 activates a challenge. Its own Start/Update drive
                // the waves on its own prefab cadence: this driver never fires a wave itself.
                circleBurstModifierObject = UnityEngine.Object.Instantiate(circleBurstModifier.gameObject);
                circleBurstOwnedObjects.Add(circleBurstModifierObject);
                circleBurstModifierObject.name = "etgm-circleburst-live-" + CircleBurstInstanceId;
                circleBurstModifierObject.transform.position = center;
                Log("CIRCLEBURST live modifier instantiated tell=" + circleBurstHasTellVfx + " chain=" + circleBurstHasChainVfx
                    + " script=" + circleBurstScriptTypeName + " startDelay=" + circleBurstStartDelay
                    + " betweenWaves=" + circleBurstTimeBetweenWaves + " near=" + circleBurstNearRadius
                    + " far=" + circleBurstFarRadius + " bankKey=" + circleBurstBankKey);
            }
            yield return Barrier("circleburst-observers-ready");
            float until = Time.realtimeSinceStartup + seconds;
            // The measured window opens before the first wave and stays open while waves keep coming:
            // the window is what must contain the bullets, not the other way round. The original's own
            // StartDelay and TimeBetweenWaves govern the cadence and are never shortened.
            while (Time.realtimeSinceStartup < until)
            {
                if (CircleBurstCaptureDue())
                {
                    yield return StartCoroutine(CaptureCircleBurstInFire("wave"
                        + circleBurstWaves.Count.ToString("D2", CultureInfo.InvariantCulture)));
                    continue;
                }
                if (role == "A" && !circleBurstMotion
                    && circleBurstWaves.Count >= Math.Max(1, requestedGroups)) break;
                // A wave whose endpoints have all retired is closed here while the window keeps
                // sampling whatever is still alive.
                if (circleBurstActiveWave != null && circleBurstActiveWave.nodes.Count > 0)
                {
                    bool ended = true;
                    foreach (CircleBurstEndpoint node in circleBurstActiveWave.nodes) if (node.endTick < 0) ended = false;
                    if (ended) circleBurstActiveWave.closeFrame = Time.frameCount;
                }
                yield return null;
            }
            circleBurstObservedSeconds = Time.realtimeSinceStartup - circleBurstStarted;
            circleBurstVolleyCoveredWindow = circleBurstWindowBulletFrames > 0;
            if (circleBurstActiveWave != null) circleBurstActiveWave.closeFrame = Time.frameCount;
            BeginProjectileCasePhase(3); yield return new WaitForSeconds(3f);
            CircleBurstValidate();
            WriteCircleBurstEvidence();
            yield return Barrier("circleburst-evidence");
            if (circleBurstHarnessFailed)
                InstanceFatal(false, "FAIL_HARNESS", circleBurstHarnessReason ?? "circle burst harness did not produce a usable wave");
            else
                Check(circleBurstPassed, "original CircleBurstChallengeModifier chain-ring observations recorded");
            yield return Barrier("circleburst-complete");
        }
        finally
        {
            circleBurstRunning = false;
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps;
            QualitySettings.vSyncCount = oldVsync;
            // The original's own OnDestroy runs Cleanup(), which force-destroys the wave's links and
            // projectiles; anything it left behind is cleaned here so the arena is not polluted for the
            // next entry. No native effect is restored or rewritten.
            foreach (CircleBurstEndpoint node in circleBurstNodeList)
                if (node.projectile != null && node.endTick < 0) node.projectile.DieInAir();
            foreach (GameObject obj in circleBurstOwnedObjects)
                if (obj != null) UnityEngine.Object.Destroy(obj);
            if (adjusted && player != null && player.healthHaver != null && player.healthHaver.IsAlive)
            {
                player.healthHaver.SetHealthMaximum(maximum);
                player.healthHaver.ForceSetCurrentHealth(Mathf.Min(health, player.healthHaver.GetCurrentHealth()));
            }
            WriteCircleBurstEvidence();
        }
    }

    private static string CircleBurstComponentNames(GameObject obj)
    {
        List<string> names = new List<string>();
        foreach (Component component in obj.GetComponents<Component>())
            if (component != null) names.Add(component.GetType().FullName);
        return String.Join(";", names.ToArray());
    }

    // ---------------------------------------------------------------- checks

    private void CircleBurstCheck(bool passed, string name)
    {
        circleBurstChecks.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        List<Dictionary<string, object>> group;
        if (!circleBurstGroups.TryGetValue(circleBurstCurrentGroup, out group))
        {
            group = new List<Dictionary<string, object>>();
            circleBurstGroups.Add(circleBurstCurrentGroup, group);
        }
        group.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        Log("CIRCLEBURST-CHECK " + passed + " " + name);
    }

    private void CircleBurstGroupCheck(string group, bool passed, string name)
    {
        List<Dictionary<string, object>> checks;
        if (!circleBurstGroups.TryGetValue(group, out checks))
        {
            checks = new List<Dictionary<string, object>>();
            circleBurstGroups.Add(group, checks);
        }
        checks.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        circleBurstChecks.Add(new Dictionary<string, object> {
            { "name", group + ": " + name }, { "passed", passed } });
        Log("CIRCLEBURST-GROUP-" + group + " " + passed + " " + name);
    }

    private void CircleBurstHarnessFailure(string reason)
    {
        circleBurstHarnessFailed = true;
        if (circleBurstHarnessReason == null) circleBurstHarnessReason = reason;
        Log("CIRCLEBURST-HARNESS-FAILURE " + reason);
    }

    private void CircleBurstUncovered(string name, string why)
    {
        circleBurstUncovered = true;
        circleBurstUncoveredItems.Add(name + " -- " + why);
        Log("CIRCLEBURST-UNCOVERED " + name + " (" + why + ")");
    }

    private void CircleBurstUnobserved(string group, string name, string why)
    {
        circleBurstUnobserved.Add(group + ": " + name + " -- " + why);
        Log("CIRCLEBURST-UNOBSERVED " + group + " " + name + " (" + why + ")");
    }

    private bool CircleBurstFinite(float value)
    {
        if (!float.IsNaN(value) && !float.IsInfinity(value)) return true;
        circleBurstNonFinite++;
        return false;
    }

    // ---------------------------------------------------------------- validation

    private void CircleBurstValidate()
    {
        circleBurstValidated = true;
        circleBurstCurrentGroup = "objectExists";
        CircleBurstCheck(circleBurstPrefabValuesRead,
            "the live CircleBurstChallengeModifier's own serialized values were read from the discovered prefab");
        CircleBurstCheck(circleBurstModifierDiscovered,
            "the challenge modifier was discovered from the live ChallengeManager's own tables: " + circleBurstMatchedEntry);
        CircleBurstCheck(circleBurstHasTellVfx,
            "the discovered prefab's tellVFX is bound, so the warn the ticket measures can exist");
        if (!circleBurstHasTellVfx)
            CircleBurstUncovered("the prefab's tellVFX reference",
                "the discovered CircleBurstChallengeModifier has tellVFX == null, so HandleSpawnBulletScript"
                + " skips the warn entirely (decompiled/CircleBurstChallengeModifier.cs:137) and the"
                + " warn-before-fire order has no warn to observe on this prefab");
        CircleBurstCheck(circleBurstHasChainVfx,
            "the discovered prefab's ChainLightningVFX is bound, so the link can be spawned by the component");
        if (!circleBurstHasChainVfx)
            CircleBurstUncovered("the prefab's ChainLightningVFX reference",
                "ChainLightningVFX is unbound, so ChainLightningModifier.LinkVFXPrefab is null and"
                + " UpdateLinkToProjectile (decompiled/ChainLightningModifier.cs:92) would spawn a null"
                + " link; the visible moving link cannot be measured on this prefab");
        CircleBurstCheck(circleBurstHasBulletScript,
            "the discovered prefab's BulletScript selector is bound: " + (circleBurstScriptTypeName ?? "<null>"));
        CircleBurstCheck(circleBurstSelectorResolved,
            "the prefab's own selector resolves to a real Bullet type, so the original ring is really constructible");
        CircleBurstCheck(circleBurstHasBank,
            "the discovered prefab carries the AIBulletBank its own spawn path passes to SpawnManager");
        CircleBurstCheck(circleBurstBankUsableEntryCount > 0,
            "the discovered bank exposes " + circleBurstBankUsableEntryCount + " entry/entries with a real BulletObject");
        CircleBurstCheck(projectileCaseFrameDrops == 0, "bounded frame series has no dropped rows");
        CircleBurstCheck(circleBurstDuplicates == 0, "no endpoint was recorded twice");
        if (role == "B")
        {
            CircleBurstCheck(circleBurstNodeList.Count == 0,
                "client does not execute a second copy of the original ring");
            CircleBurstPublishGroups();
            circleBurstPassed = CircleBurstAllChecks();
            return;
        }
        if (circleBurstWaves.Count == 0)
        {
            CircleBurstHarnessFailure("no wave of the original challenge ring was produced inside the window:"
                + " startDelay=" + circleBurstStartDelay + " timeBetweenWaves=" + circleBurstTimeBetweenWaves
                + " seconds=" + circleBurstObservedSeconds.ToString("F1", CultureInfo.InvariantCulture)
                + " nativeSpawnCalls=" + circleBurstNativeSpawnCalls
                + " endpointDrops=" + circleBurstWavesTruncated);
            CircleBurstPublishGroups();
            return;
        }
        // Each wave is judged on its own endpoints: the closure is a property of ONE invocation, and
        // pooling two waves would let one wave's first/last pair answer for the other.
        foreach (CircleBurstWave wave in circleBurstWaves) CircleBurstValidateWave(wave);
        CircleBurstPublishGroups();
        circleBurstPassed = CircleBurstAllChecks();
    }

    // The ticket's own acceptance points, each measured on this wave's real objects.
    private void CircleBurstValidateWave(CircleBurstWave wave)
    {
        string tag = " (wave " + wave.wave + ")";
        if (wave.tell == null && circleBurstHasTellVfx)
            CircleBurstUncovered("wave " + wave.wave + "'s tell record",
                "the prefab binds tellVFX but no tell instance was attributed to this wave; the volley was"
                + " still driven by the original, its warn simply could not be tied to this wave's endpoints");
        if (wave.endpoints == 0)
        {
            CircleBurstUncovered("wave " + wave.wave + "'s endpoint set",
                "the wave opened but no endpoint was recorded for it; its tell ended at frame "
                + (wave.tell == null ? -1 : wave.tell.endFrame) + " and no bullet followed, which is the"
                + " original's own branch where the volley never ran");
            return;
        }
        CircleBurstCheck(wave.endpoints > 0,
            "the original's own BulletScript really fired endpoints through its own bank: " + wave.endpoints + tag);
        // 1. warn, then volley. Both facts are read off the real tell object's liveness, which is the
        //    original's own pump condition (`instanceVFX && instanceVFX.activeSelf`).
        bool warnObserved = wave.tell != null && wave.tell.spawnFrame >= 0 && wave.tell.endFrame >= 0;
        CircleBurstCheck(warnObserved,
            "the prefab's tellVFX instance really existed and really ended before the volley: spawnFrame="
            + (wave.tell == null ? -1 : wave.tell.spawnFrame) + " endFrame="
            + (wave.tell == null ? -1 : wave.tell.endFrame) + tag);
        bool orderOk = warnObserved && wave.firstBulletFrame >= 0
            && wave.tell.endFrame <= wave.firstBulletFrame;
        CircleBurstCheck(orderOk,
            "the first endpoint spawned at or after the tell ended: tellEndFrame="
            + (wave.tell == null ? -1 : wave.tell.endFrame) + " firstBulletFrame=" + wave.firstBulletFrame + tag);
        if (!warnObserved)
            CircleBurstUncovered("wave " + wave.wave + "'s warn-then-fire order",
                "no tellVFX instance for this wave was observed to spawn and end, so the order between the"
                + " warn and the volley has no warn to be ordered against on this run");
        else if (!orderOk)
            CircleBurstUncovered("wave " + wave.wave + "'s warn-then-fire order",
                "the tell ended after the first endpoint spawned (tellEndFrame=" + wave.tell.endFrame
                + " firstBulletFrame=" + wave.firstBulletFrame + "); either the volley did not follow the"
                + " tell or the frame sampling missed the boundary");
        // 2. the moving link, and the closure, read off the live components.
        bool anySprite = false, moved = false, blackBullet = false, damaged = false, forced = false;
        foreach (CircleBurstEndpoint node in wave.nodes)
        {
            if (node.sawExtantLink) anySprite = true;
            if (node.linkMovedSamples > 0) moved = true;
            if (node.sawBlackBulletMaterial) blackBullet = true;
            if (node.lineContactDamages > 0) damaged = true;
            if (node.link != null && node.link.UseForcedLinkProjectile) forced = true;
        }
        CircleBurstCheck(anySprite,
            "the original's own link sprite (m_extantLink) existed on a live endpoint component" + tag);
        if (!anySprite)
            CircleBurstUncovered("wave " + wave.wave + "'s visible link sprite",
                "no sampled endpoint component ever had a non-null m_extantLink, so the visible electric"
                + " ring was never drawn in this run");
        CircleBurstCheck(moved,
            "the original's own link segment really changed between samples, so the link follows the"
            + " endpoints rather than standing still" + tag);
        if (!moved)
            CircleBurstUncovered("wave " + wave.wave + "'s moving link",
                "no endpoint's link segment changed between two samples; the link geometry the original"
                + " handed to ApplyLinearDamage was static for every observed endpoint");
        CircleBurstCheck(blackBullet,
            "the DamagesPlayers branch really wrote the black-bullet material into the link"
            + " (_BlackBullet=0.995 / _EmissiveColorPower=4.9 per ChainLightningModifier.cs:95-101)" + tag);
        CircleBurstCheck(forced,
            "at least one endpoint links through the original's own UseForcedLinkProjectile wiring" + tag);
        // 3. the closure, in both directions, from the live fields the original's OnBulletCreated wrote.
        if (wave.nodes.Count >= 2)
        {
            CircleBurstEndpoint first = wave.nodes[0];
            CircleBurstEndpoint last = wave.nodes[wave.nodes.Count - 1];
            wave.forcedLinks = 0; wave.backLinks = 0;
            foreach (CircleBurstEndpoint node in wave.nodes)
            {
                if (node.link == null) continue;
                node.forcedLink = node.link.ForcedLinkProjectile;
                node.backLink = node.link.BackLinkProjectile;
                node.linkForced = node.forcedLink != null;
                node.linkBack = node.backLink != null;
                if (node.linkForced) wave.forcedLinks++;
                if (node.linkBack) wave.backLinks++;
            }
            circleBurstTotalLinks += wave.forcedLinks + wave.backLinks;
            wave.ringClosed = first.link != null && last.link != null
                && first.forcedLink != null && last.projectile != null
                && ReferenceEquals(first.forcedLink, last.projectile)
                && last.backLink != null && first.projectile != null
                && ReferenceEquals(last.backLink, first.projectile);
            CircleBurstCheck(wave.ringClosed,
                "the closing ring is closed: the first endpoint's ForcedLinkProjectile is the last"
                + " endpoint's projectile AND the last endpoint's BackLinkProjectile is the first's" + tag);
            if (!wave.ringClosed)
                CircleBurstUncovered("wave " + wave.wave + "'s last-to-first closure",
                    "the two closing links the original writes at decompiled/CircleBurstChallengeModifier.cs:153-154"
                    + " were not both observed: first.ForcedLinkSet=" + first.linkForced
                    + " last.projectile=" + (last.projectile != null)
                    + " last.BackLinkSet=" + last.linkBack
                    + " first.projectile=" + (first.projectile != null));
        }
        else
        {
            CircleBurstUncovered("wave " + wave.wave + "'s last-to-first closure",
                "this wave produced " + wave.nodes.Count + " endpoint(s); the ring closes only when the"
                + " prefab's own selector produced at least two, so a one-endpoint selector cannot"
                + " exhibit the closure");
        }
        // 4. one real LINE contact: the original's own ApplyLinearDamage returned true for a player and
        //    the live player's health fell across that very call. The damage is the SEGMENT
        //    (BraveUtility.LineIntersectsAABB), not an endpoint collision.
        CircleBurstCheck(damaged,
            "the original's own ApplyLinearDamage returned true for a player and the live player's health"
            + " fell across that call, so the line-contact damage path really ran" + tag);
        if (!damaged)
            CircleBurstUncovered("wave " + wave.wave + "'s line-contact damage",
                "no ApplyLinearDamage call returned true with a falling player health; the player may have"
                + " been invulnerable or none of the 12 edge segments crossed a player's hitbox AABB in"
                + " this run (the original's own spawn-cell rule places the ring 5..9 units from every"
                + " player, so the sweep depends on the chosen cell)");
        // 5. per-endpoint identity, damage, network id and visibility.
        foreach (CircleBurstEndpoint node in wave.nodes)
        {
            if (!CircleBurstFinite(node.damage) || !CircleBurstFinite(node.speed)) continue;
            CircleBurstCheck(node.damage >= 0f && node.speed > 0f,
                "endpoint " + node.packetIndex + " carries a moving, damaged projectile: speed=" + node.speed
                + " damage=" + node.damage + tag);
            CircleBurstCheck(node.hitsPlayer,
                "endpoint " + node.packetIndex + " collides with players, which is the ring's own contract" + tag);
            CircleBurstCheck(node.rendererEnabled && node.width > 0f && node.height > 0f,
                "endpoint " + node.packetIndex + " has a real visible resource " + node.width + "x" + node.height + tag);
            if (role == "A")
            {
                node.worldId = CircleBurstWorldId(node.projectile);
                bool registered = node.worldId != 0;
                CircleBurstCheck(registered,
                    "endpoint " + node.packetIndex + " carries a real network world id: " + node.worldId + tag);
                // The ticket exists because this volley's coverage was unverified. The product's
                // enemy-projectile channel cannot take it: EnemyBankProjectileCreated
                // (src/EtgMultiplayerProjectiles.cs:153-156) routes a bank with aiActor == null into
                // HandleTrapBankProjectile, which returns at `bank.gameActor != null` (:199) and again
                // when the bank is under no CartTurretController/SimpleTurretController (:200-201). A
                // zero world id is therefore an OBSERVED product-coverage gap, and it is named as one
                // instead of being read as a probe fault.
                if (!registered && !circleBurstRegistrationGapNamed)
                {
                    circleBurstRegistrationGapNamed = true;
                    CircleBurstUncovered("the challenge ring's world-id registration on the authority",
                        "no endpoint carried a network world id. The volley is produced by"
                        + " SpawnManager.SpawnBulletScript's own temp spawner, whose bank has"
                        + " gameActor != null and sits under no CartTurretController/SimpleTurretController,"
                        + " so the product's ownerless-bank branch (src/EtgMultiplayerProjectiles.cs:199-201)"
                        + " returns without registering it, and EnemyBankProjectileCreated's AIActor branch"
                        + " (:153) never sees an AIActor. This is the ticket's own uncovered coverage"
                        + " question, measured rather than assumed; it is NOT a harness failure, and the"
                        + " per-id client comparison below therefore has no authority side for this run.");
                }
            }
        }
        // 6. the component's own prefab-driven damage contract, read off the live components.
        foreach (CircleBurstEndpoint node in wave.nodes)
        {
            if (node.link == null)
            {
                CircleBurstUncovered("wave " + wave.wave + " endpoint " + node.packetIndex + "'s link component",
                    "the endpoint carried no ChainLightningModifier, so its chain wiring, its damage contract"
                    + " and its link cannot be read");
                continue;
            }
            CircleBurstCheck(node.link.DamagesPlayers && !node.link.DamagesEnemies,
                "endpoint " + node.packetIndex + "'s component carries DamagesPlayers=true and DamagesEnemies=false,"
                + " so the enemy branch of ApplyLinearDamage is off" + tag);
            CircleBurstCheck(Mathf.Abs(node.link.damagePerHit - CircleBurstExpectedDamagePerHit) < 1e-5f,
                "endpoint " + node.packetIndex + "'s component carries damagePerHit=" + node.link.damagePerHit
                + " (the original writes 0.5)" + tag);
            CircleBurstCheck(node.link.damageTypes == CoreDamageTypes.Electric,
                "endpoint " + node.packetIndex + "'s component carries the Electric damage type" + tag);
            CircleBurstCheck(node.link.UseForcedLinkProjectile,
                "endpoint " + node.packetIndex + "'s component is driven by the original's own forced link" + tag);
        }
    }

    private void CircleBurstPublishGroups()
    {
        foreach (string group in circleBurstGroupOrder)
            if (!circleBurstGroups.ContainsKey(group))
                circleBurstGroups.Add(group, new List<Dictionary<string, object>>());
        CircleBurstGroupPerformance();
        CircleBurstGroupSync();
        CircleBurstGroupScreen();
    }

    private void CircleBurstGroupPerformance()
    {
        const string group = "performance";
        CircleBurstGroupCheck(group, circleBurstWindowBulletFrames > 0,
            "the measured window contained frames with live projectiles: " + circleBurstWindowBulletFrames
            + " of " + circleBurstWindowFrames + " frames, peak " + circleBurstWindowPeakBullets);
        if (circleBurstWindowBulletFrames == 0)
        {
            CircleBurstUnobserved(group, "a frame with live bullets inside the measured window",
                "the window sampled " + circleBurstWindowFrames + " frames and none held a projectile, so"
                + " sampleSeconds measured silence");
            CircleBurstHarnessFailure("the measured window contained no frame with live bullets ("
                + circleBurstWindowFrames + " frames sampled)");
        }
        // CAP A and CAP C are published with their real counts, so a truncated collection is named here
        // instead of being read as a complete one.
        CircleBurstGroupCheck(group, circleBurstWavesTruncated == 0,
            "no wave exceeded the per-wave endpoint bound of " + CircleBurstMaxEndpointsPerWave
            + " (waves over the bound: " + circleBurstWavesTruncated + ")");
        if (circleBurstWavesTruncated > 0)
            CircleBurstUnobserved(group, "every endpoint of every wave",
                circleBurstWavesTruncated + " wave(s) carried more than " + CircleBurstMaxEndpointsPerWave
                + " endpoints, so their endpoint lists are truncated and cannot answer the closure or the"
                + " per-endpoint damage question in full");
        CircleBurstGroupCheck(group, circleBurstSeriesDrops == 0,
            "no per-endpoint series exceeded its " + CircleBurstMaximumSamples + "-sample bound"
            + " (drops: " + circleBurstSeriesDrops + ")");
        if (circleBurstSeriesDrops > 0)
            CircleBurstUnobserved(group, "every endpoint's full link series",
                circleBurstSeriesDrops + " sample(s) were discarded after a series reached its "
                + CircleBurstMaximumSamples + "-sample bound, so the published series are truncated");
    }

    private void CircleBurstGroupSync()
    {
        const string group = "peersSync";
        if (role == "A")
        {
            int ids = 0;
            foreach (CircleBurstEndpoint node in circleBurstNodeList) if (node.worldId != 0) ids++;
            CircleBurstGroupCheck(group, ids > 0,
                "the authority published its chain-ring world ids: " + ids + " of " + circleBurstNodeList.Count);
            if (ids == 0)
                CircleBurstUnobserved(group, "the chain-ring world id on the authority",
                    "no recorded endpoint carried a non-zero world id, so no per-id comparison has an"
                    + " authority side");
            return;
        }
        int missingSprite = CountCircleBurstMissingSprite();
        CircleBurstGroupCheck(group, circleBurstReplicaReceived > 0,
            "the client received replicated projectiles in remoteProjectiles: " + circleBurstReplicaReceived);
        CircleBurstGroupCheck(group, circleBurstReplicaSampled > 0,
            "at least one replica resolved a live Projectile and was sampled: " + circleBurstReplicaSampled);
        CircleBurstGroupCheck(group, circleBurstReplicaSampled > missingSprite,
            "at least one sampled replica resolved a real sprite (samples without a sprite: " + missingSprite + ")");
        CircleBurstGroupCheck(group, circleBurstReplicaOnScreen > 0,
            "at least one replica projected inside the camera viewport: " + circleBurstReplicaOnScreen);
        CircleBurstGroupCheck(group, circleBurstReplicaReceived > 0 && circleBurstReplicaRendererDisabled == 0,
            "no sampled replica had a disabled renderer (disabled samples: " + circleBurstReplicaRendererDisabled + ")");
        bool series = false;
        foreach (CircleBurstReplica replica in circleBurstReplicaTable.Values)
            if (replica.positions.Count > 1) series = true;
        CircleBurstGroupCheck(group, series,
            "at least one replica has a per-frame trajectory series longer than one sample");
        if (circleBurstReplicaReceived == 0)
            CircleBurstUnobserved(group, "a replicated projectile received on the client",
                "remoteProjectiles was empty for the whole window, so no received bullet was ever validated");
        if (circleBurstReplicaSampled == 0)
            CircleBurstUnobserved(group, "a replica whose Projectile really existed",
                "every received replica had a null or destroyed Projectile, which is a not-observed state");
        if (circleBurstReplicaOnScreen == 0)
            CircleBurstUnobserved(group, "a received replica seen inside the viewport",
                "no replica projected inside the camera rectangle at any sampled frame");
        if (circleBurstRemoteIdsDropped > 0)
            CircleBurstUnobserved(group, "every replicated projectile id",
                circleBurstRemoteIdsDropped + " replica id(s) were discarded after the table reached its "
                + CircleBurstRemoteMaximumIds + "-entry bound, so the received id set is truncated and"
                + " cannot be compared with the authority's published ids");
    }

    private int CountCircleBurstMissingSprite()
    {
        int missing = 0;
        foreach (CircleBurstReplica replica in circleBurstReplicaTable.Values)
            missing += replica.missingSpriteSamples;
        return missing;
    }

    private void CircleBurstGroupScreen()
    {
        const string group = "screenVisible";
        bool nodeOnScreen = false, cameraRead = false, linkDrawn = false;
        foreach (CircleBurstEndpoint node in circleBurstNodeList)
        {
            if (node.cameraSampled) cameraRead = true;
            if (node.screenSamples > 0 && node.onScreenSamples > 0) nodeOnScreen = true;
            if (node.sawExtantLink) linkDrawn = true;
        }
        if (role == "A")
        {
            CircleBurstGroupCheck(group, nodeOnScreen,
                "a recorded endpoint projected inside the camera rectangle on at least one sampled frame");
            if (!nodeOnScreen)
                CircleBurstUnobserved(group, "a chain-ring endpoint inside the camera viewport",
                    "no sampled frame put an endpoint's centre inside the viewport rectangle, so the run"
                    + " cannot claim any endpoint was ever on screen");
            CircleBurstGroupCheck(group, cameraRead, "the main camera was readable while sampling");
            if (!cameraRead)
                CircleBurstUnobserved(group, "a readable main camera",
                    "GameManager.MainCameraController.Camera was unavailable for the whole window");
            CircleBurstGroupCheck(group, linkDrawn,
                "the original's own link sprite existed on a live endpoint component");
            if (!linkDrawn)
                CircleBurstUnobserved(group, "the original's own link sprite",
                    "no sampled endpoint component ever had a non-null m_extantLink");
        }
        bool landed = false;
        foreach (Dictionary<string, object> row in circleBurstInFireCaptures)
            if ((bool)row["landed"]) landed = true;
        CircleBurstGroupCheck(group, landed, "an in-fire screenshot landed on disk on this peer");
        if (!landed)
            CircleBurstUnobserved(group, "an in-fire screenshot on peer " + role,
                circleBurstCaptureRequested
                    ? "a capture was requested while bullets were alive but no non-empty PNG appeared within the timeout"
                    : "no capture was ever requested: no frame in the window held a live projectile to photograph");
        if (circleBurstCaptureFailed > 0)
            CircleBurstUnobserved(group, "every requested capture landed",
                circleBurstCaptureFailed + " capture request(s) never produced a non-empty file");
        if (circleBurstSawRoomCameraCertificate)
        {
            CircleBurstGroupCheck(group, circleBurstCameraFixtureFrames > 0,
                "the room camera fixture owned the camera while the ring ran: fixtureFrames="
                + circleBurstCameraFixtureFrames + " nativeFrames=" + circleBurstCameraNativeFrames);
            if (circleBurstCameraFixtureFrames == 0)
                CircleBurstUnobserved(group, "the whole-room camera fixture posed the camera",
                    "the fixture was enabled but never owned the camera during the window ("
                    + circleBurstCameraNativeFrames + " frames stayed native), so the picture is a"
                    + " native-zoom view that cannot contain the whole ring");
        }
    }

    private bool CircleBurstAllChecks()
    {
        if (circleBurstHarnessFailed) return false;
        if (circleBurstUnobserved.Count > 0) return false;
        foreach (Dictionary<string, object> item in circleBurstChecks) if (!(bool)item["passed"]) return false;
        foreach (string group in circleBurstGroupOrder)
        {
            List<Dictionary<string, object>> checks;
            if (!circleBurstGroups.TryGetValue(group, out checks)) return false;
            if (checks.Count == 0) return false;
            foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) return false;
        }
        return true;
    }

    private Dictionary<string, object> CircleBurstGroupRow(string group)
    {
        List<Dictionary<string, object>> checks;
        if (!circleBurstGroups.TryGetValue(group, out checks)) checks = new List<Dictionary<string, object>>();
        bool passed = checks.Count > 0;
        foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) passed = false;
        foreach (string item in circleBurstUnobserved)
            if (item.StartsWith(group + ":", StringComparison.Ordinal)) passed = false;
        return ChancebulonObject("passed", passed, "checks", checks);
    }

    // ---------------------------------------------------------------- evidence

    private List<Dictionary<string, object>> CircleBurstEndpointRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (CircleBurstEndpoint node in circleBurstNodeList)
            rows.Add(ChancebulonObject("ordinal", node.ordinal, "wave", node.wave == null ? -1 : node.wave.wave,
                "packetIndex", node.packetIndex, "bankKey", node.bankKey, "prefab", node.prefab,
                "sprite", node.sprite, "components", node.components, "fireFrame", node.fireFrame,
                "endTick", node.endTick, "termination", node.termination,
                "worldId", role == "A" ? node.worldId : 0u,
                "damage", node.damage, "speed", node.speed, "direction", node.direction,
                "width", node.width, "height", node.height, "hitsPlayer", node.hitsPlayer,
                "rendererEnabled", node.rendererEnabled, "linkComponent", node.link != null,
                "linkSamples", node.linkSamples, "linkMovedSamples", node.linkMovedSamples,
                "maximumLinkLength", node.maximumLinkLength, "totalLinkLength", node.totalLinkLength,
                "sawExtantLink", node.sawExtantLink, "sawBlackBulletMaterial", node.sawBlackBulletMaterial,
                "blackBulletValue", node.blackBulletValue, "emissiveColorPower", node.emissiveColorPower,
                "linearCalls", node.linearCalls, "linearContacts", node.linearContacts,
                "lineContactDamages", node.lineContactDamages, "lineContactHealthDrop", node.lineContactHealthDrop,
                "forcedLinkSet", node.linkForced, "backLinkSet", node.linkBack,
                "onScreenSamples", node.onScreenSamples, "screenSamples", node.screenSamples,
                "firstOnScreenTick", node.firstOnScreenTick, "lastOnScreenTick", node.lastOnScreenTick,
                "cameraAvailable", node.cameraAvailable, "linkSeries", node.linkSeries));
        return rows;
    }

    private List<Dictionary<string, object>> CircleBurstReplicaRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (CircleBurstReplica replica in circleBurstReplicaTable.Values)
            rows.Add(ChancebulonObject("id", replica.id, "samples", replica.samples,
                "onScreenSamples", replica.onScreenSamples,
                "missingProjectileSamples", replica.missingProjectileSamples,
                "missingSpriteSamples", replica.missingSpriteSamples,
                "rendererEnabled", replica.rendererEnabled, "spriteName", replica.spriteName,
                "collection", replica.collection,
                "linkComponentPresent", replica.linkComponentPresent,
                "linkComponentEnabled", replica.linkComponentEnabled,
                "firstFrame", replica.firstFrame, "lastFrame", replica.lastFrame,
                "firstX", replica.firstX, "firstY", replica.firstY,
                "lastX", replica.lastX, "lastY", replica.lastY, "positions", replica.positions));
        return rows;
    }

    // F2: a Bullet script type declared in Assembly-CSharp cannot be found by Type.GetType from this
    // probe assembly, which is why the prefab's own selector was reported unresolved even though it
    // exists. This helper only resolves the NAME the prefab's own selector already binds; the
    // original's own BulletScriptSelector still creates the instance, so no script type, spawn cell or
    // trajectory is synthesized here.
    private static Type CircleBurstResolveScriptType(string name, out string resolution, out string assembly)
    {
        resolution = "unresolved";
        assembly = null;
        if (String.IsNullOrEmpty(name)) { resolution = "empty-name"; return null; }
        Type type = Type.GetType(name);
        if (type != null) { resolution = "type-get-type"; assembly = type.Assembly.GetName().Name; return type; }
        type = Type.GetType(name + ", Assembly-CSharp");
        if (type != null) { resolution = "type-get-type-assembly-csharp"; assembly = type.Assembly.GetName().Name; return type; }
        type = AccessTools.TypeByName(name);
        if (type != null) { resolution = "access-tools-type-by-name"; assembly = type.Assembly.GetName().Name; return type; }
        foreach (var candidate in AppDomain.CurrentDomain.GetAssemblies())
        {
            try { type = candidate.GetType(name, false); }
            catch (Exception) { type = null; }
            if (type != null) { resolution = "appdomain-scan"; assembly = candidate.GetName().Name; return type; }
        }
        return null;
    }

    private void WriteCircleBurstEvidence()
    {
        List<Dictionary<string, object>> waves = new List<Dictionary<string, object>>();
        foreach (CircleBurstWave wave in circleBurstWaves)
            waves.Add(ChancebulonObject("wave", wave.wave, "openFrame", wave.openFrame,
                "closeFrame", wave.closeFrame, "firstBulletFrame", wave.firstBulletFrame,
                "endpoints", wave.endpoints, "endpointDrops", wave.endpointDrops,
                "tellSpawnFrame", wave.tell == null ? -1 : wave.tell.spawnFrame,
                "tellEndFrame", wave.tell == null ? -1 : wave.tell.endFrame,
                "tellPresent", wave.tell != null, "forcedLinks", wave.forcedLinks,
                "backLinks", wave.backLinks, "ringClosed", wave.ringClosed,
                "scriptTypeName", wave.scriptTypeName, "bankKey", wave.bankKey,
                "prefab", wave.prefab, "sprite", wave.sprite));
        List<Dictionary<string, object>> tells = new List<Dictionary<string, object>>();
        foreach (CircleBurstTell tell in circleBurstTells)
            tells.Add(ChancebulonObject("spawnFrame", tell.spawnFrame, "endFrame", tell.endFrame,
                "wave", tell.wave, "instanceId", tell.instance == null ? 0 : tell.instance.GetInstanceID()));
        List<float> times = new List<float>();
        int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "circleburst-frames.tsv")))
        {
            writer.WriteLine("seconds\tphase\tframeMs\tworldProjectiles\tgc0\tframe\tstartTick\tendTick");
            List<ProjectileCaseFrame> frames = projectileCaseFrames ?? new List<ProjectileCaseFrame>();
            foreach (ProjectileCaseFrame frame in frames)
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
        List<Dictionary<string, object>> hostIds = new List<Dictionary<string, object>>();
        foreach (CircleBurstEndpoint node in circleBurstNodeList)
            if (node.worldId != 0) hostIds.Add(ChancebulonObject("worldId", node.worldId));
        Dictionary<string, object> groups = new Dictionary<string, object>();
        foreach (string group in circleBurstGroupOrder) groups.Add(group, CircleBurstGroupRow(group));
        int landed = 0;
        foreach (Dictionary<string, object> row in circleBurstInFireCaptures) if ((bool)row["landed"]) landed++;
        Dictionary<string, object> evidence = ChancebulonObject("schema", 1, "issue", CircleBurstIssue,
            "instanceId", projectileInstanceId, "projectileId", CircleBurstProjectileId,
            "role", role, "validated", circleBurstValidated, "passed", circleBurstPassed,
            "harnessFailed", circleBurstHarnessFailed, "harnessReason", circleBurstHarnessReason,
            "status", circleBurstHarnessFailed ? "FAIL_HARNESS"
                : circleBurstPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "selector", typeof(CircleBurstChallengeModifier).FullName,
            "runtimeType", typeof(ChainLightningModifier).FullName,
            "measurement", circleBurstMotion ? "Motion" : "Performance",
            // The prefab facts, measured off the live modifier. A source default is never published as
            // a prefab value, and the bank key is published separately from the prefab name.
            "modifierDiscovered", circleBurstModifierDiscovered,
            "actorEntry", circleBurstMatchedEntry,
            "discoveryProblem", circleBurstDiscoveryProblem,
            "candidateEntries", circleBurstCandidateEntries,
            "prefabValuesRead", circleBurstPrefabValuesRead,
            "hasTellVfx", circleBurstHasTellVfx, "hasChainLightningVfx", circleBurstHasChainVfx,
            "hasBulletScript", circleBurstHasBulletScript, "selectorResolved", circleBurstSelectorResolved,
            "selectorResolution", circleBurstSelectorResolution, "selectorAssembly", circleBurstSelectorAssembly,
            "scriptTypeName", circleBurstScriptTypeName, "hasBank", circleBurstHasBank,
            "bankKey", circleBurstBankKey, "bankKeyCandidates", circleBurstBankKeyCandidates,
            "bankActorName", circleBurstBankActorName,
            "bankEntryCount", circleBurstBankEntryCount, "bankUsableEntryCount", circleBurstBankUsableEntryCount,
            "prefabName", circleBurstPrefabName, "spriteName", circleBurstSpriteName,
            "prefabComponents", circleBurstComponentList,
            "nearRadius", circleBurstNearRadius, "farRadius", circleBurstFarRadius,
            "startDelay", circleBurstStartDelay, "timeBetweenWaves", circleBurstTimeBetweenWaves,
            "wavesRun", circleBurstWaves.Count, "waves", waves, "tells", tells,
            "tellInstances", circleBurstTellInstances,
            "endpoints", circleBurstNodeList.Count, "totalLinks", circleBurstTotalLinks,
            "allNodes", CircleBurstEndpointRows(),
            "nativeSpawnCalls", circleBurstNativeSpawnCalls,
            "nativeChallengeEndpoints", circleBurstNativeEndpoints,
            "foreignBankSpawns", circleBurstForeignBankSpawns,
            "duplicates", circleBurstDuplicates,
            "conclusions", groups,
            "unobserved", circleBurstUnobserved.Count > 0, "unobservedCount", circleBurstUnobserved.Count,
            "unobservedItems", circleBurstUnobserved,
            "hostIds", hostIds,
            "remoteProjectiles", CircleBurstReplicaRows(),
            "remoteReceived", circleBurstReplicaReceived, "remoteSampled", circleBurstReplicaSampled,
            "remoteOnScreenSamples", circleBurstReplicaOnScreen,
            "remoteRendererDisabledSamples", circleBurstReplicaRendererDisabled,
            "remoteLinkComponentPresent", circleBurstReplicaLinkPresent,
            "remoteLinkComponentEnabled", circleBurstReplicaLinkEnabled,
            "remoteIdsDropped", circleBurstRemoteIdsDropped, "remoteIdLimit", CircleBurstRemoteMaximumIds,
            "seriesDrops", circleBurstSeriesDrops, "seriesLimit", CircleBurstMaximumSamples,
            "endpointLimitPerWave", CircleBurstMaxEndpointsPerWave, "wavesTruncated", circleBurstWavesTruncated,
            "windowFrames", circleBurstWindowFrames, "windowBulletFrames", circleBurstWindowBulletFrames,
            "windowPeakBullets", circleBurstWindowPeakBullets, "windowCoveredVolley", circleBurstVolleyCoveredWindow,
            "healthRetops", circleBurstHealthRetops, "fixtureHealth", CircleBurstPlayerHealthStaged,
            "roomCameraCertificateRead", circleBurstSawRoomCameraCertificate,
            "cameraFixtureFrames", circleBurstCameraFixtureFrames, "cameraNativeFrames", circleBurstCameraNativeFrames,
            "nonFiniteMeasurements", circleBurstNonFinite,
            "inFireCaptures", circleBurstInFireCaptures, "inFireCaptureLandings", landed,
            "checks", circleBurstChecks,
            "uncovered", circleBurstUncovered, "uncoveredCount", circleBurstUncoveredItems.Count,
            "uncoveredItems", circleBurstUncoveredItems,
            "frameDrops", projectileCaseFrameDrops,
            "sampleSeconds", circleBurstObservedSeconds, "frames", times.Count,
            "p50Ms", ProjectileCasePercentile(times, .5f), "p95Ms", ProjectileCasePercentile(times, .95f),
            "p99Ms", ProjectileCasePercentile(times, .99f),
            "maximumMs", times.Count == 0 ? 0f : times[times.Count - 1],
            "framesOver50", over50, "framesOver100", over100, "gc0", firstGc < 0 ? 0 : lastGc - firstGc,
            "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
            "arenaLayoutHash", instanceArenaLayoutHash, "arenaRoomIndex", instanceArenaRoomIndex,
            "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            "spawnPoint", "the original's own static GetAppropriateSpawnPointForChallengeBurst"
                + " (decompiled/CircleBurstChallengeModifier.cs:74-89), called by the original's own Update"
                + " at :101 -- this driver never chooses a cell",
            "boundary", "One real wave per prefab cadence, produced by the discovered"
                + " CircleBurstChallengeModifier itself: the live prefab's own component is cloned exactly"
                + " as decompiled/ChallengeManager.cs:341 activates a challenge, and its own Start/Update"
                + " run the original's own tell -> volley -> close sequence through the original's own bank"
                + " and selector. Nothing is cropped, re-ordered or re-weighted, and no trajectory, script"
                + " type, spawn cell or default ring is synthesized. The warn is the tell object's own"
                + " liveness (the original's own pump condition). The closure is read off the live"
                + " ChainLightningModifier fields the original's own OnBulletCreated wrote. The line damage"
                + " is the original's own ApplyLinearDamage verdict plus the live player's health change"
                + " across that same call, because the damage is the SEGMENT"
                + " (BraveUtility.LineIntersectsAABB) and not the endpoints. rendererEnabled is Unity's"
                + " Renderer.enabled flag and is never presented as proof a bullet reached the screen;"
                + " onScreenSamples is the separate, real viewport evidence. The in-fire PNGs are the"
                + " human-checkable artifact. healthRetops is published because the observation device is"
                + " topped up so the ring's real damage cannot kill it before every point is read; the"
                + " per-call damage delta is unaffected by that. NOT covered: the modifier's OnDestroy"
                + " Cleanup path (it needs the challenge torn down mid-wave), the spawn-cell distribution"
                + " over many rooms, and any client-side link VFX, because the product's replica path"
                + " disables auxiliary MonoBehaviours by design; the replica's link component is measured"
                + " (present/enabled) rather than assumed.");
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed)
            throw new InvalidDataException("Circle burst evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"),
            fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
    }
}
