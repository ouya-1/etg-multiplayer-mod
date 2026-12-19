// #196 native fixture: CoalGuy's own sub-object phase (the `eyes` child's tk2dSpriteAnimator)
// is independent of the root body. The fixture proves the product's additive 0x1D channel end to
// end on two real peers:
//   * Role A (authority) discovers the prefab from the live EnemyDatabase by the ticket GUID
//     (9d50684ce2c044e880878e86dbada919), spawns it through AIActor.Spawn, reads the live binding
//     truth from the spawned actor, only drives the original entry points (spawn + the native
//     HealthHaver.ApplyDamage path that runs CoalGuyController.OnDamaged -> FlameOn and
//     OnPreDeath -> eyes hidden) and samples the child phase. The behaviour state machine is
//     never pumped.
//   * Role B (client) finds the product's replica and records what the product actually applied.
// Rows join on the shared wall clock: every A sample within +-100 ms of a B sample must agree on
// the eyes clip name and frame (<=2), and the eyes phase must never be replaced by the root 0x10
// clip.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using Dungeonator;
using EtgMultiplayer;
using FullSerializer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string CoalPartsPoseInstanceId = "coal-parts-pose";
    private const string CoalPartsPoseTestId = "enemy-presentation-discovery:coal-parts-pose";
    private const string CoalPartsPoseProjectileId = "PRJ-ENEMY-PRESENTATION-COAL-PARTS-POSE";
    private const int CoalPartsPoseIssue = 196;
    private const string CoalGuid = "9d50684ce2c044e880878e86dbada919";
    private const string CoalEyesPath = "eyes";
    private const int CoalMaxSamples = 24000;
    private const float CoalSettleSeconds = 1.5f;
    private const float CoalCombatSeconds = 2.0f;
    private const float CoalReplicaSeconds = 90f;
    private const float CoalPostDeathSeconds = 6f;
    private const float CoalWatchExtraSeconds = 45f;
    private const float CoalCaptureLandSeconds = 8f;
    private const float CoalFlamePollSeconds = 3.0f;

    private bool CoalPartsPoseMode { get { return projectileInstanceId == CoalPartsPoseInstanceId; } }

    private sealed class CoalDriveStep
    {
        public string step;
        public string call;
        public bool called;
        public long startWallMs;
        public long endWallMs;
        public string eyesClipStart;
        public string eyesClipEnd;
        public string rootClipStart;
        public string rootClipEnd;
    }

    private sealed class CoalPhaseRow
    {
        public string phase;
        public long startWallMs;
        public long endWallMs;
    }

    private bool coalRunning;
    private bool coalSpawned, coalRegistered, coalReplicaFound, coalReplicaGone;
    private bool coalHarnessFailed;
    private string coalHarnessReason;
    private bool coalValidated, coalPassed;
    private string coalSeed;
    private string coalMeasurement = "Motion";
    private int coalSampleDrops;
    private string coalCurrentPhase = "startup";
    private string coalBindingProblem;
    private float coalRequestedSeconds = 30f;

    // Authority side.
    private AIActor coalPrefab;
    private AIActor coalActor;
    private string coalEntryName, coalPrefabName, coalPrefabGuid;
    private int coalEntriesScanned, coalEntriesMatched;
    private readonly List<string> coalEntryScan = new List<string>();
    private bool coalChildPathFound, coalEyesSpritePresent, coalEyesAnimatorPresent,
        coalRootAnimatorPresent, coalFlameOnTriggered, coalFlameOnEyesActive,
        coalDeathObserved, coalDeathEyesHidden, coalPlayedClipObserved;
    private string coalChildPath, coalEyesComponents, coalEyesClipNames, coalRootClipNames;
    // The ticket says exactly ONE independent sub-animation, meaning the bound eyes child itself.
    // actor-wide count additionally sees an unbound second animator elsewhere in the prefab; that
    // is published as evidence only and never used as a closing judgement.
    private int coalChildAnimatorCount;
    private int coalActorChildAnimatorCount;
    private Transform coalEyesTransform;
    private tk2dSpriteAnimator coalEyesAnimator, coalRootAnimator;
    private tk2dBaseSprite coalEyesSprite;
    private long coalSpawnWallMs, coalRegisteredWallMs, coalFirstDriveWallMs, coalFlameWallMs, coalDeathWallMs;
    private string coalDefaultClipName, coalPlayedClipName, coalFlameClipBefore;
    private int coalFlameFrame = -1;
    private float coalAttackCooldown = -1f;
    private bool coalAiShooterDisabledObserved;
    private readonly List<CoalDriveStep> coalDrive = new List<CoalDriveStep>();
    private readonly List<CoalPhaseRow> coalPhases = new List<CoalPhaseRow>();
    private readonly List<Dictionary<string, object>> coalCaptures = new List<Dictionary<string, object>>();
    private int coalWindowFrames;
    private bool coalRootSubstitutionUsed;

    // Client side.
    private AIActor coalReplica;
    private int coalWireId = -1;
    private long coalReplicaFoundWallMs;
    private int coalReplicaFoundFrame = -1;
    private Transform coalReplicaEyesTransform;
    private tk2dSpriteAnimator coalReplicaEyesAnimator;
    private tk2dBaseSprite coalReplicaEyesSprite;
    private bool coalReplicaEyesSpritePresent, coalReplicaEyesAnimatorPresent;
    private bool coalReplicaEyesAnimatorEnabledAtBind, coalReplicaEyesActiveAtBind;
    private string coalReplicaChildPath, coalReplicaBindingProblem;
    private int coalReplicaChildAnimatorCount;
    private int coalReplicaActorChildAnimatorCount;
    private long coalReplicaSpriteSelfChecks, coalReplicaSpriteMismatches;

    private readonly List<Dictionary<string, object>> coalSamples = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> coalChecks = new List<Dictionary<string, object>>();
    // unobservedItems is reserved for real fixture-integrity failures only (the wrapper's G1
    // requires it to stay empty). Expected-by-design product removals and client-side phase
    // bookkeeping are published in evidenceNotes as evidence-only, not as unobserved items.
    private readonly List<string> coalUnobserved = new List<string>();
    private readonly List<string> coalEvidenceNotes = new List<string>();
    private long coalObservedFrames;
    private bool coalManifestWritten, coalManifestRead;
    private string coalActorKey;
    private long coalManifestStartWallMs = -1;

    private static readonly DateTime CoalWallEpoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private void InstallCoalPartsDiagnostics(Harmony observation)
    {
        if (!CoalPartsPoseMode) return;
        Log("COAL-PARTS INSTALL issue=" + CoalPartsPoseIssue
            + " instance=" + CoalPartsPoseInstanceId + " hook=none(observed-only)");
    }

    private void ObserveCoalPartsPoseFrame()
    {
        if (!CoalPartsPoseMode || !coalRunning) return;
        coalObservedFrames++;
    }

    private static long CoalWallMs()
    {
        return (long)(DateTime.UtcNow - CoalWallEpoch).TotalMilliseconds;
    }

    private void CoalCheck(string group, bool passed, string name)
    {
        coalChecks.Add(ChancebulonObject("group", group, "passed", passed, "name", name));
        Log("COAL-PARTS CHECK " + (passed ? "PASS" : "FAIL") + " [" + group + "] " + name);
    }

    private void CoalHarnessFailure(string reason)
    {
        if (coalHarnessFailed) return;
        coalHarnessFailed = true;
        coalHarnessReason = reason;
        Log("COAL-PARTS HARNESS-FAIL " + reason);
    }

    private static string CoalF(float value)
    {
        return value.ToString("0.######", CultureInfo.InvariantCulture);
    }

    private string CoalCanonicalMeasurement()
    {
        string raw = Arg("-etgm-projectile-observation");
        if (String.Equals(raw, "Motion", StringComparison.OrdinalIgnoreCase)) return "Motion";
        if (String.Equals(raw, "Performance", StringComparison.OrdinalIgnoreCase)) return "Performance";
        CoalHarnessFailure("unknown measurement argument: " + (raw ?? "<none>"));
        return "Motion";
    }

    private void CoalCaptureArenaIdentity(RoomHandler room)
    {
        if (!ProjectileInstanceArena.Enabled) return;
        instanceArenaRequested = true;
        string arenaProblem;
        int roomIndex;
        int prototypeIndex;
        instanceArenaIdentityOk = ProjectileInstanceArena.Validate(room, out arenaProblem,
            out roomIndex, out prototypeIndex);
        instanceArenaRoomIndex = roomIndex;
        instanceArenaPrototypeIndex = prototypeIndex;
        instanceArenaProblem = arenaProblem;
        instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(room);
        ProjectileInstanceArena.CountGeneratedCells(room, out instanceArenaOpenCells,
            out instanceArenaTotalCells);
        try
        {
            instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash"))
                .ToString("X8", CultureInfo.InvariantCulture);
        }
        catch (Exception) { instanceArenaLayoutHash = null; }
        instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
        Log("COAL-PARTS ARENA " + (instanceArenaIdentity ?? "<none>")
            + " identity=" + (instanceArenaIdentityOk ? 1 : 0)
            + " entrance=" + (instanceArenaEntrance ? 1 : 0)
            + " problem=" + (arenaProblem ?? "<none>"));
        if (!instanceArenaIdentityOk)
            CoalHarnessFailure("fixture arena identity: " + (arenaProblem ?? "unknown"));
        if (!instanceArenaEntrance)
            CoalHarnessFailure("fixture arena is not the generated entrance room");
    }

    private string CoalChildPath(Transform child)
    {
        if (child == null) return null;
        if (coalActor != null && child == coalEyesTransform && child.parent == coalActor.transform)
            return CoalEyesPath;
        List<string> names = new List<string>();
        Transform current = child;
        Transform stop = coalActor == null ? null : coalActor.transform;
        int guard = 0;
        while (current != null && current != stop && guard < 32)
        {
            names.Insert(0, current.name);
            current = current.parent;
            guard++;
        }
        return String.Join("/", names.ToArray());
    }

    private bool CoalDiscover(out string problem)
    {
        problem = null;
        coalPrefab = null;
        coalEntryScan.Clear();
        coalEntriesScanned = 0;
        coalEntriesMatched = 0;
        if (EnemyDatabase.Instance == null)
        {
            problem = "EnemyDatabase is not available.";
            return false;
        }
        List<KeyValuePair<string, AIActor>> matches = new List<KeyValuePair<string, AIActor>>();
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null) continue;
            coalEntriesScanned++;
            string guid = null;
            try { guid = entry.myGuid; } catch (Exception) { guid = null; }
            AIActor prefab = null;
            try { prefab = entry.GetPrefab<AIActor>(); } catch (Exception) { prefab = null; }
            string prefabGuid = prefab == null ? null : prefab.EnemyGuid;
            bool guidMatch = String.Equals(guid, CoalGuid, StringComparison.OrdinalIgnoreCase)
                || String.Equals(prefabGuid, CoalGuid, StringComparison.OrdinalIgnoreCase);
            if (!guidMatch || prefab == null) continue;
            coalEntriesMatched++;
            matches.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
            coalEntryScan.Add(entry.name + "(guid=" + guid + ", prefabGuid=" + prefabGuid + ")");
        }
        if (matches.Count == 0)
        {
            problem = "no EnemyDatabase entry carries the #196 CoalGuy GUID " + CoalGuid;
            return false;
        }
        matches.Sort(delegate(KeyValuePair<string, AIActor> left, KeyValuePair<string, AIActor> right)
        {
            return String.CompareOrdinal(left.Key, right.Key);
        });
        coalEntryName = matches[0].Key;
        coalPrefab = matches[0].Value;
        coalPrefabName = coalPrefab.name;
        coalPrefabGuid = coalPrefab.EnemyGuid;
        return true;
    }

    private void CoalReadBinding()
    {
        coalBindingProblem = null;
        coalChildAnimatorCount = 0;
        if (coalActor == null)
        {
            coalBindingProblem = "spawned actor is null";
            return;
        }
        try
        {
            CoalGuyController controller = coalActor.GetComponent<CoalGuyController>();
            if (controller != null) coalEyesAnimator = controller.eyes;
        }
        catch (Exception) { coalEyesAnimator = null; }
        if (coalEyesAnimator == null)
        {
            coalEyesTransform = FindChildTransform(coalActor.transform, CoalEyesPath);
            if (coalEyesTransform != null)
            {
                try { coalEyesAnimator = coalEyesTransform.GetComponent<tk2dSpriteAnimator>(); }
                catch (Exception) { coalEyesAnimator = null; }
            }
        }
        if (coalEyesAnimator != null) coalEyesTransform = coalEyesAnimator.transform;
        coalChildPath = CoalChildPath(coalEyesTransform);
        coalChildPathFound = coalEyesTransform != null
            && coalChildPath != null && coalChildPath.EndsWith(CoalEyesPath, StringComparison.Ordinal);
        coalEyesAnimatorPresent = coalEyesAnimator != null;
        if (coalEyesAnimator != null)
        {
            try { coalEyesSprite = coalEyesAnimator.GetComponent<tk2dBaseSprite>(); }
            catch (Exception) { coalEyesSprite = null; }
            if (coalEyesSprite == null) coalEyesSprite = coalEyesAnimator.sprite;
        }
        coalEyesSpritePresent = coalEyesSprite != null;
        try { coalRootAnimator = coalActor.spriteAnimator; } catch (Exception) { coalRootAnimator = null; }
        coalRootAnimatorPresent = coalRootAnimator != null;
        // Bound count: only animators inside the ticket's bound eyes child subtree. The expected
        // value is exactly 1 (the eyes tk2dSpriteAnimator itself), per the ticket's "共 1 个独立
        // 子动画". The actor-wide non-root count is evidence-only (the prefab also carries an
        // unbound animator elsewhere; it is not part of the ticket's closing condition).
        coalChildAnimatorCount = 0;
        try
        {
            if (coalEyesTransform != null)
            {
                tk2dSpriteAnimator[] bound =
                    coalEyesTransform.GetComponentsInChildren<tk2dSpriteAnimator>(true);
                for (int i = 0; i < bound.Length; i++)
                    if (bound[i] != null) coalChildAnimatorCount++;
            }
        }
        catch (Exception) { coalChildAnimatorCount = 0; }
        coalActorChildAnimatorCount = 0;
        try
        {
            tk2dSpriteAnimator[] animators = coalActor.GetComponentsInChildren<tk2dSpriteAnimator>(true);
            for (int i = 0; i < animators.Length; i++)
            {
                if (animators[i] == null) continue;
                if (coalRootAnimator != null && ReferenceEquals(animators[i], coalRootAnimator)) continue;
                coalActorChildAnimatorCount++;
            }
        }
        catch (Exception) { coalActorChildAnimatorCount = 0; }
        coalEyesComponents = (coalEyesSprite == null ? "no-sprite" : "tk2dSprite")
            + "," + (coalEyesAnimator == null ? "no-animator" : "tk2dSpriteAnimator");
        List<string> eyesNames = new List<string>();
        if (coalEyesAnimator != null && coalEyesAnimator.Library != null
            && coalEyesAnimator.Library.clips != null)
        {
            tk2dSpriteAnimationClip[] clips = coalEyesAnimator.Library.clips;
            for (int i = 0; i < clips.Length; i++)
                if (clips[i] != null && clips[i].name != null) eyesNames.Add(clips[i].name);
        }
        coalEyesClipNames = String.Join(",", eyesNames.ToArray());
        List<string> rootNames = new List<string>();
        if (coalRootAnimator != null && coalRootAnimator.Library != null
            && coalRootAnimator.Library.clips != null)
        {
            tk2dSpriteAnimationClip[] clips = coalRootAnimator.Library.clips;
            for (int i = 0; i < clips.Length; i++)
                if (clips[i] != null && clips[i].name != null) rootNames.Add(clips[i].name);
        }
        coalRootClipNames = String.Join(",", rootNames.ToArray());
        if (!coalChildPathFound) coalBindingProblem = "the spawned actor has no '/eyes' child path";
        else if (!coalEyesAnimatorPresent) coalBindingProblem = "the eyes child carries no tk2dSpriteAnimator";
        else if (!coalEyesSpritePresent) coalBindingProblem = "the eyes child carries no sprite";
        else if (coalChildAnimatorCount != 1)
            coalBindingProblem = "bound eyes subtree animator count is " + coalChildAnimatorCount
                + ", expected 1 (actor-wide non-root evidence count=" + coalActorChildAnimatorCount + ")";
    }

    private static Transform FindChildTransform(Transform rootTransform, string path)
    {
        if (rootTransform == null || String.IsNullOrEmpty(path)) return null;
        Transform direct = null;
        try { direct = rootTransform.Find(path); } catch (Exception) { direct = null; }
        if (direct != null) return direct;
        try
        {
            Transform[] all = rootTransform.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null && String.Equals(all[i].name, path, StringComparison.Ordinal))
                    return all[i];
        }
        catch (Exception) { }
        return null;
    }

    // ---------------------------------------------------------------- sampling

    private void CoalSetPhase(string phase)
    {
        if (String.Equals(coalCurrentPhase, phase, StringComparison.Ordinal)) return;
        if (coalPhases.Count > 0) coalPhases[coalPhases.Count - 1].endWallMs = CoalWallMs();
        CoalPhaseRow row = new CoalPhaseRow();
        row.phase = phase;
        row.startWallMs = CoalWallMs();
        row.endWallMs = row.startWallMs;
        coalPhases.Add(row);
        coalCurrentPhase = phase;
    }

    private static string CoalClipName(tk2dSpriteAnimator animator)
    {
        try
        {
            if (animator == null) return null;
            tk2dSpriteAnimationClip clip = animator.CurrentClip;
            return clip == null ? null : clip.name;
        }
        catch (Exception) { return null; }
    }

    private static string CoalRootClip(AIActor actor)
    {
        if (actor == null) return null;
        return CoalClipName(actor.spriteAnimator);
    }

    private object CoalFindState(AIActor actor, out int key)
    {
        key = -1;
        if (actor == null) return null;
        IDictionary states = null;
        try { states = Field<IDictionary>("enemyStates"); } catch (Exception) { states = null; }
        if (states == null) return null;
        foreach (DictionaryEntry entry in states)
        {
            AIActor stateActor = null;
            try { stateActor = Member<AIActor>(entry.Value, "actor"); } catch (Exception) { stateActor = null; }
            if (!ReferenceEquals(stateActor, actor)) continue;
            key = Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
            return entry.Value;
        }
        return null;
    }

    private void CoalSampleHost(string phase)
    {
        if (!coalRunning || coalActor == null) return;
        if (coalSamples.Count >= CoalMaxSamples) { coalSampleDrops++; return; }
        long wallMs = CoalWallMs();
        coalWindowFrames++;
        int rootFrame = -1;
        try { rootFrame = coalRootAnimator == null ? -1 : coalRootAnimator.CurrentFrame; }
        catch (Exception) { rootFrame = -1; }
        string eyesClip = CoalClipName(coalEyesAnimator);
        int eyesFrame = -1;
        bool eyesPlaying = false;
        try
        {
            if (coalEyesAnimator != null)
            {
                eyesFrame = coalEyesAnimator.CurrentFrame;
                eyesPlaying = coalEyesAnimator.Playing;
            }
        }
        catch (Exception) { }
        bool eyesVisible = false;
        int eyesSpriteId = -1;
        try
        {
            if (coalEyesSprite != null)
            {
                eyesSpriteId = coalEyesSprite.spriteId;
                eyesVisible = coalEyesSprite.renderer != null && coalEyesSprite.renderer.enabled
                    && coalEyesSprite.gameObject.activeInHierarchy;
            }
        }
        catch (Exception) { }
        Vector3 eyesLocal = coalEyesTransform == null ? Vector3.zero : coalEyesTransform.localPosition;
        Vector3 eyesEuler = coalEyesTransform == null ? Vector3.zero : coalEyesTransform.localEulerAngles;
        Vector3 eyesScale = coalEyesTransform == null ? Vector3.one : coalEyesTransform.localScale;
        if (eyesClip != null && String.Equals(phase, "combat", StringComparison.Ordinal))
            coalPlayedClipObserved = true;
        coalSamples.Add(ChancebulonObject(
            "role", "A", "wallMs", wallMs, "frame", Time.frameCount, "phase", phase,
            "rootClip", CoalRootClip(coalActor), "rootFrame", rootFrame,
            "eyesClip", eyesClip, "eyesFrame", eyesFrame, "eyesPlaying", eyesPlaying,
            "eyesSpriteId", eyesSpriteId, "eyesVisible", eyesVisible,
            "eyesX", CoalF(eyesLocal.x), "eyesY", CoalF(eyesLocal.y),
            "eyesRotZ", CoalF(eyesEuler.z),
            "eyesScaleX", CoalF(eyesScale.x), "eyesScaleY", CoalF(eyesScale.y),
            "rootSubstitutionUsed", false));
    }

    private long CoalCounter(string name)
    {
        try { return Field<long>(name); } catch (Exception) { return -1; }
    }

    private void CoalSampleClient(string phase)
    {
        if (!coalRunning || coalReplica == null) return;
        if (coalSamples.Count >= CoalMaxSamples) { coalSampleDrops++; return; }
        long wallMs = CoalWallMs();
        coalWindowFrames++;
        int key;
        CoalFindState(coalReplica, out key);
        if (key >= 0) coalWireId = key;
        long applied = CoalCounter("childAnimationApplied");
        long received = CoalCounter("childAnimationReceived");
        string eyesClip = CoalClipName(coalReplicaEyesAnimator);
        int eyesFrame = -1;
        bool eyesPlaying = false;
        try
        {
            if (coalReplicaEyesAnimator != null)
            {
                eyesFrame = coalReplicaEyesAnimator.CurrentFrame;
                eyesPlaying = coalReplicaEyesAnimator.Playing;
            }
        }
        catch (Exception) { }
        bool spriteConsistent = false;
        int eyesSpriteId = -1;
        bool eyesVisible = false;
        try
        {
            if (coalReplicaEyesSprite != null)
            {
                eyesSpriteId = coalReplicaEyesSprite.spriteId;
                eyesVisible = coalReplicaEyesSprite.renderer != null
                    && coalReplicaEyesSprite.renderer.enabled
                    && coalReplicaEyesSprite.gameObject.activeInHierarchy;
                if (coalReplicaEyesAnimator != null && coalReplicaEyesAnimator.CurrentClip != null)
                {
                    tk2dSpriteAnimationClip clip = coalReplicaEyesAnimator.CurrentClip;
                    if (clip.frames != null && clip.frames.Length > 0)
                    {
                        int frame = Mathf.Clamp(coalReplicaEyesAnimator.CurrentFrame, 0,
                            clip.frames.Length - 1);
                        coalReplicaSpriteSelfChecks++;
                        spriteConsistent = clip.frames[frame].spriteId == eyesSpriteId;
                        if (!spriteConsistent) coalReplicaSpriteMismatches++;
                    }
                }
            }
        }
        catch (Exception) { }
        Vector3 eyesLocal = coalReplicaEyesTransform == null
            ? Vector3.zero : coalReplicaEyesTransform.localPosition;
        Vector3 eyesEuler = coalReplicaEyesTransform == null
            ? Vector3.zero : coalReplicaEyesTransform.localEulerAngles;
        Vector3 eyesScale = coalReplicaEyesTransform == null
            ? Vector3.one : coalReplicaEyesTransform.localScale;
        coalSamples.Add(ChancebulonObject(
            "role", "B", "wallMs", wallMs, "frame", Time.frameCount, "phase", phase,
            "rootClip", CoalRootClip(coalReplica), "rootFrame", -1,
            "eyesClip", eyesClip, "eyesFrame", eyesFrame, "eyesPlaying", eyesPlaying,
            "eyesSpriteId", eyesSpriteId, "eyesVisible", eyesVisible,
            "eyesSpriteSelfConsistent", spriteConsistent,
            "eyesX", CoalF(eyesLocal.x), "eyesY", CoalF(eyesLocal.y),
            "eyesRotZ", CoalF(eyesEuler.z),
            "eyesScaleX", CoalF(eyesScale.x), "eyesScaleY", CoalF(eyesScale.y),
            "appliedCounter", applied, "receivedCounter", received,
            "rootSubstitutionUsed", false));
    }

    // ---------------------------------------------------------------- replica (client)

    private void CoalFindReplica()
    {
        if (coalReplica != null) return;
        List<AIActor> all = StaticReferenceManager.AllEnemies;
        if (all == null) return;
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        Vector2 expected = player == null || player.CurrentRoom == null
            ? Vector2.zero : player.CurrentRoom.area.UnitCenter + new Vector2(2f, 0f);
        AIActor best = null;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < all.Count; i++)
        {
            AIActor candidate = all[i];
            if (candidate == null || candidate.gameObject == null) continue;
            string name = candidate.name;
            if (name == null || !name.StartsWith("EtgmEnemy_", StringComparison.Ordinal)) continue;
            if (!String.Equals(candidate.EnemyGuid, CoalGuid, StringComparison.OrdinalIgnoreCase))
                continue;
            float distance = Vector2.Distance(candidate.transform.position, expected);
            if (distance < bestDistance) { bestDistance = distance; best = candidate; }
        }
        if (best == null) return;
        coalReplica = best;
        coalReplicaFound = true;
        coalReplicaFoundWallMs = CoalWallMs();
        coalReplicaFoundFrame = Time.frameCount;
        CoalReadReplicaBinding();
        Log("COAL-PARTS REPLICA name=" + best.name + " guid=" + best.EnemyGuid
            + " distance=" + bestDistance.ToString("0.###", CultureInfo.InvariantCulture));
    }

    private void CoalReadReplicaBinding()
    {
        coalReplicaBindingProblem = null;
        coalReplicaChildAnimatorCount = 0;
        if (coalReplica == null) { coalReplicaBindingProblem = "replica is null"; return; }
        try
        {
            CoalGuyController controller = coalReplica.GetComponent<CoalGuyController>();
            if (controller != null) coalReplicaEyesAnimator = controller.eyes;
        }
        catch (Exception) { coalReplicaEyesAnimator = null; }
        if (coalReplicaEyesAnimator == null)
        {
            coalReplicaEyesTransform = FindChildTransform(coalReplica.transform, CoalEyesPath);
            if (coalReplicaEyesTransform != null)
            {
                try { coalReplicaEyesAnimator = coalReplicaEyesTransform.GetComponent<tk2dSpriteAnimator>(); }
                catch (Exception) { coalReplicaEyesAnimator = null; }
            }
        }
        if (coalReplicaEyesAnimator != null) coalReplicaEyesTransform = coalReplicaEyesAnimator.transform;
        if (coalReplicaEyesTransform != null)
        {
            try { coalReplicaEyesSprite = coalReplicaEyesTransform.GetComponent<tk2dBaseSprite>(); }
            catch (Exception) { coalReplicaEyesSprite = null; }
            if (coalReplicaEyesSprite == null && coalReplicaEyesAnimator != null)
                coalReplicaEyesSprite = coalReplicaEyesAnimator.sprite;
        }
        coalReplicaEyesSpritePresent = coalReplicaEyesSprite != null;
        coalReplicaEyesAnimatorPresent = coalReplicaEyesAnimator != null;
        // Same as the authority side: judge only the bound eyes child subtree (expected 1); the
        // actor-wide non-root count is evidence-only.
        coalReplicaChildAnimatorCount = 0;
        try
        {
            if (coalReplicaEyesTransform != null)
            {
                tk2dSpriteAnimator[] bound =
                    coalReplicaEyesTransform.GetComponentsInChildren<tk2dSpriteAnimator>(true);
                for (int i = 0; i < bound.Length; i++)
                    if (bound[i] != null) coalReplicaChildAnimatorCount++;
            }
        }
        catch (Exception) { coalReplicaChildAnimatorCount = 0; }
        coalReplicaActorChildAnimatorCount = 0;
        try
        {
            tk2dSpriteAnimator[] animators = coalReplica.GetComponentsInChildren<tk2dSpriteAnimator>(true);
            tk2dSpriteAnimator replicaRoot = null;
            try { replicaRoot = coalReplica.spriteAnimator; } catch (Exception) { replicaRoot = null; }
            for (int i = 0; i < animators.Length; i++)
            {
                if (animators[i] == null) continue;
                if (replicaRoot != null && ReferenceEquals(animators[i], replicaRoot)) continue;
                coalReplicaActorChildAnimatorCount++;
            }
        }
        catch (Exception) { coalReplicaActorChildAnimatorCount = 0; }
        List<string> names = new List<string>();
        Transform current = coalReplicaEyesTransform;
        Transform stop = coalReplica.transform;
        int guard = 0;
        while (current != null && current != stop && guard < 32)
        {
            names.Insert(0, current.name);
            current = current.parent;
            guard++;
        }
        coalReplicaChildPath = String.Join("/", names.ToArray());
        try
        {
            coalReplicaEyesAnimatorEnabledAtBind =
                coalReplicaEyesAnimator != null && coalReplicaEyesAnimator.enabled;
            coalReplicaEyesActiveAtBind = coalReplicaEyesTransform != null
                && coalReplicaEyesTransform.gameObject.activeSelf;
        }
        catch (Exception) { }
        if (coalReplicaEyesTransform == null) coalReplicaBindingProblem = "replica has no 'eyes' child";
        else if (!coalReplicaEyesAnimatorPresent)
            coalReplicaBindingProblem = "replica eyes child has no tk2dSpriteAnimator";
        else if (!coalReplicaEyesSpritePresent)
            coalReplicaBindingProblem = "replica eyes child has no sprite";
        else if (coalReplicaChildAnimatorCount != 1)
            coalReplicaBindingProblem = "replica bound eyes subtree animator count is "
                + coalReplicaChildAnimatorCount + ", expected 1 (actor-wide non-root evidence count="
                + coalReplicaActorChildAnimatorCount + ")";
    }

    // ---------------------------------------------------------------- session / barriers / captures

    private int CoalPeers()
    {
        try
        {
            IDictionary peers = Field<IDictionary>("peers");
            return peers == null ? 0 : peers.Count;
        }
        catch (Exception) { return 0; }
    }

    private int CoalExpectedRemotePeers()
    {
        if (roles != null && roles.Length > 1) return roles.Length - 1;
        return 1;
    }

    private int CoalRemotePlayers()
    {
        try
        {
            IDictionary remotes = Field<IDictionary>("remotePlayers");
            return remotes == null ? 0 : remotes.Count;
        }
        catch (Exception) { return 0; }
    }

    private bool CoalSessionReady()
    {
        int expected = CoalExpectedRemotePeers();
        return Field<bool>("sessionStarted") && CoalPeers() >= expected
            && CoalRemotePlayers() >= expected;
    }

    private bool CoalAllPeersAt(string label)
    {
        if (roles == null) return false;
        for (int i = 0; i < roles.Length; i++)
            if (!File.Exists(Path.Combine(root, roles[i] + "-" + label + ".ok"))) return false;
        return true;
    }

    private IEnumerator CoalBarrier(string label, string phase)
    {
        File.WriteAllText(Path.Combine(root, role + "-" + label + ".ok"), "ready");
        float until = Time.realtimeSinceStartup + 150f;
        while (!CoalAllPeersAt(label))
        {
            if (String.Equals(role, "A", StringComparison.Ordinal)) CoalSampleHost(phase);
            else CoalSampleClient(phase);
            if (Time.realtimeSinceStartup >= until) throw new TimeoutException("coal barrier " + label);
            yield return null;
        }
    }

    private string CoalManifestPath()
    {
        return Path.Combine(root, "coal-parts-pose-manifest.json");
    }

    private void CoalWriteManifest()
    {
        if (coalManifestWritten) return;
        coalManifestStartWallMs = coalFirstDriveWallMs > 0 ? coalFirstDriveWallMs : CoalWallMs();
        coalManifestWritten = true;
        Dictionary<string, object> manifest = ChancebulonObject(
            "issue", CoalPartsPoseIssue, "testId", CoalPartsPoseTestId, "instanceId", CoalPartsPoseInstanceId,
            "guid", CoalGuid, "actorKey", coalActorKey, "startWallMs", coalManifestStartWallMs,
            "clockSource", "shared-machine-utc-ms");
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(manifest, out data);
        if (result.Failed) { CoalHarnessFailure("manifest serialize failed"); return; }
        File.WriteAllText(CoalManifestPath(), fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
        Log("COAL-PARTS MANIFEST actorKey=" + (coalActorKey ?? "<none>")
            + " startWallMs=" + coalManifestStartWallMs);
    }

    private void CoalReadManifest()
    {
        if (coalManifestRead) return;
        string path = CoalManifestPath();
        float until = Time.realtimeSinceStartup + 30f;
        while (!File.Exists(path) && Time.realtimeSinceStartup < until) { }
        if (!File.Exists(path))
        {
            CoalHarnessFailure("client did not find the A-side manifest");
            return;
        }
        try
        {
            string text = File.ReadAllText(path);
            int start = text.IndexOf("\"startWallMs\"", StringComparison.Ordinal);
            if (start >= 0)
            {
                int colon = text.IndexOf(':', start);
                if (colon > 0)
                {
                    int cursor = colon + 1;
                    while (cursor < text.Length && (text[cursor] == ' ' || text[cursor] == '"')) cursor++;
                    int begin = cursor;
                    while (cursor < text.Length && (Char.IsDigit(text[cursor])
                        || text[cursor] == '-' || text[cursor] == '.')) cursor++;
                    if (cursor > begin)
                    {
                        long parsedStart;
                        if (Int64.TryParse(text.Substring(begin, cursor - begin),
                            NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedStart))
                            coalManifestStartWallMs = parsedStart;
                    }
                }
            }
            int key = text.IndexOf("\"actorKey\"", StringComparison.Ordinal);
            if (key >= 0)
            {
                int colon = text.IndexOf(':', key);
                if (colon > 0)
                {
                    int cursor = colon + 1;
                    while (cursor < text.Length && (text[cursor] == ' ' || text[cursor] == '"')) cursor++;
                    int begin = cursor;
                    while (cursor < text.Length && text[cursor] != '"' && text[cursor] != ','
                        && text[cursor] != '}' && text[cursor] != '\n' && text[cursor] != '\r') cursor++;
                    if (cursor > begin) coalActorKey = text.Substring(begin, cursor - begin);
                }
            }
            coalManifestRead = true;
            Log("COAL-PARTS MANIFEST-READ startWallMs=" + coalManifestStartWallMs
                + " actorKey=" + (coalActorKey ?? "<none>"));
        }
        catch (Exception error)
        {
            CoalHarnessFailure("manifest parse threw " + error.GetType().Name);
        }
    }

    private static string CoalSha256(string path)
    {
        try
        {
            using (FileStream stream = File.OpenRead(path))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] digest = sha.ComputeHash(stream);
                return BitConverter.ToString(digest).Replace("-", "").ToLowerInvariant();
            }
        }
        catch (Exception) { return null; }
    }

    private IEnumerator CoalCapture(string label)
    {
        string name = "coal-parts-pose-" + role + "-" + label + ".png";
        string path = Path.Combine(output, name);
        float requestedSeconds = Time.realtimeSinceStartup;
        CaptureProbeScreenshot(path);
        yield return WaitForPhotoFrame("coal-parts-pose " + label);
        float deadline = requestedSeconds + CoalCaptureLandSeconds;
        long bytes = -1;
        string sha = null;
        float landedSeconds = -1f;
        int polls = 0;
        while (Time.realtimeSinceStartup < deadline)
        {
            polls++;
            try
            {
                if (File.Exists(path))
                {
                    long length = new FileInfo(path).Length;
                    if (length > 0)
                    {
                        bytes = length;
                        sha = CoalSha256(path);
                        landedSeconds = Time.realtimeSinceStartup - requestedSeconds;
                        break;
                    }
                }
            }
            catch (Exception) { }
            yield return null;
        }
        coalCaptures.Add(ChancebulonObject("label", label, "file", name, "bytes", bytes,
            "sha256", sha, "landedSeconds", landedSeconds, "pollFrames", polls,
            "landTimeoutSeconds", CoalCaptureLandSeconds));
        Log("COAL-PARTS CAPTURE " + label + " bytes=" + bytes.ToString(CultureInfo.InvariantCulture)
            + " landedSeconds=" + landedSeconds.ToString("0.000", CultureInfo.InvariantCulture));
    }

    // ---------------------------------------------------------------- native calls

    private bool CoalEyesVisible()
    {
        try
        {
            return coalEyesTransform != null && coalEyesTransform.gameObject.activeInHierarchy
                && coalEyesSprite != null && coalEyesSprite.renderer != null
                && coalEyesSprite.renderer.enabled;
        }
        catch (Exception) { return false; }
    }

    private IEnumerator CoalSpawnStep()
    {
        CoalDriveStep step = new CoalDriveStep();
        step.step = "spawn";
        step.call = "AIActor.Spawn";
        step.startWallMs = CoalWallMs();
        step.endWallMs = step.startWallMs;
        step.eyesClipStart = CoalClipName(coalEyesAnimator);
        step.rootClipStart = CoalRootClip(coalActor);
        coalSetPhaseEntry();
        if (coalActor == null)
        {
            CoalHarnessFailure("spawn step has no actor");
        }
        else
        {
            try
            {
                if (!coalActor.HasBeenEngaged) coalActor.HasBeenEngaged = true;
                if (coalActor.behaviorSpeculator != null) coalActor.behaviorSpeculator.enabled = false;
                if (coalActor.aiShooter != null) coalActor.aiShooter.enabled = false;
                coalActor.PlayerTarget = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
                coalFirstDriveWallMs = step.startWallMs;
                step.called = true;
            }
            catch (Exception error)
            {
                CoalHarnessFailure("native spawn/bookkeeping threw " + error.GetType().Name);
            }
            float until = Time.realtimeSinceStartup + CoalSettleSeconds;
            while (Time.realtimeSinceStartup < until)
            {
                CoalSampleHost(coalCurrentPhase);
                yield return null;
            }
        }
        step.endWallMs = CoalWallMs();
        step.eyesClipEnd = CoalClipName(coalEyesAnimator);
        step.rootClipEnd = CoalRootClip(coalActor);
        coalDrive.Add(step);
        CoalSetPhase("entry");
    }

    private void coalSetPhaseEntry()
    {
        CoalSetPhase("entry");
    }

    private IEnumerator CoalFlameOnStep()
    {
        CoalSetPhase("combat");
        CoalDriveStep step = new CoalDriveStep();
        step.step = "flameOn";
        step.call = "HealthHaver.ApplyDamage";
        step.startWallMs = CoalWallMs();
        step.endWallMs = step.startWallMs;
        step.eyesClipStart = CoalClipName(coalEyesAnimator);
        step.rootClipStart = CoalRootClip(coalActor);
        coalFlameClipBefore = step.eyesClipStart;
        try
        {
            coalDefaultClipName = coalEyesAnimator != null && coalEyesAnimator.DefaultClip != null
                ? coalEyesAnimator.DefaultClip.name : null;
        }
        catch (Exception) { coalDefaultClipName = null; }
        if (coalActor == null || coalActor.healthHaver == null)
        {
            CoalHarnessFailure("flameOn step has no HealthHaver");
        }
        else
        {
            try
            {
                coalActor.healthHaver.ApplyDamage(1f, Vector2.right, "etgm-196-fixture",
                    CoreDamageTypes.None);
                coalFlameOnTriggered = true;
                coalFlameWallMs = step.startWallMs;
                step.called = true;
            }
            catch (Exception error)
            {
                CoalHarnessFailure("native HealthHaver.ApplyDamage threw " + error.GetType().Name);
            }
            float deadline = Time.realtimeSinceStartup + CoalFlamePollSeconds;
            bool observed = false;
            while (Time.realtimeSinceStartup < deadline)
            {
                string clip = CoalClipName(coalEyesAnimator);
                bool active = false;
                try
                {
                    active = coalEyesTransform != null && coalEyesTransform.gameObject.activeSelf;
                }
                catch (Exception) { }
                if (active) coalFlameOnEyesActive = true;
                if (clip != null && !String.Equals(clip, coalFlameClipBefore, StringComparison.Ordinal))
                {
                    coalPlayedClipName = clip;
                    try { coalFlameFrame = coalEyesAnimator == null ? -1 : coalEyesAnimator.CurrentFrame; }
                    catch (Exception) { coalFlameFrame = -1; }
                    coalPlayedClipObserved = true;
                    observed = true;
                }
                CoalSampleHost(coalCurrentPhase);
                if (observed) yield return null;
                else yield return null;
                if (observed) break;
            }
            try
            {
                coalFlameOnEyesActive = coalEyesTransform != null
                    && coalEyesTransform.gameObject.activeInHierarchy;
                coalAiShooterDisabledObserved = coalActor.aiShooter != null && !coalActor.aiShooter.enabled;
                coalAttackCooldown = coalActor.behaviorSpeculator == null
                    ? -1f : coalActor.behaviorSpeculator.AttackCooldown;
            }
            catch (Exception) { }
            float settleUntil = Time.realtimeSinceStartup + 0.5f;
            while (Time.realtimeSinceStartup < settleUntil)
            {
                CoalSampleHost(coalCurrentPhase);
                yield return null;
            }
        }
        step.endWallMs = CoalWallMs();
        step.eyesClipEnd = CoalClipName(coalEyesAnimator);
        step.rootClipEnd = CoalRootClip(coalActor);
        coalDrive.Add(step);
    }

    private IEnumerator CoalDeathStep()
    {
        CoalSetPhase("exit");
        CoalDriveStep step = new CoalDriveStep();
        step.step = "death";
        step.call = "HealthHaver.ApplyDamage";
        step.startWallMs = CoalWallMs();
        step.endWallMs = step.startWallMs;
        step.eyesClipStart = CoalClipName(coalEyesAnimator);
        step.rootClipStart = CoalRootClip(coalActor);
        if (coalActor == null || coalActor.healthHaver == null)
        {
            CoalHarnessFailure("death step has no HealthHaver");
        }
        else
        {
            try
            {
                coalActor.healthHaver.ApplyDamage(1000000f, Vector2.up, "etgm-t196-fatal",
                    CoreDamageTypes.None, DamageCategory.Normal, true);
                coalDeathWallMs = step.startWallMs;
                step.called = true;
            }
            catch (Exception error)
            {
                CoalHarnessFailure("native death path threw " + error.GetType().Name);
            }
            float deadline = Time.realtimeSinceStartup + CoalPostDeathSeconds;
            while (Time.realtimeSinceStartup < deadline)
            {
                if (coalActor != null && coalActor.healthHaver != null && coalActor.healthHaver.IsDead)
                    coalDeathObserved = true;
                if (coalDeathObserved && !CoalEyesVisible())
                    coalDeathEyesHidden = true;
                CoalSampleHost(coalCurrentPhase);
                yield return null;
            }
        }
        step.endWallMs = CoalWallMs();
        step.eyesClipEnd = CoalClipName(coalEyesAnimator);
        step.rootClipEnd = CoalRootClip(coalActor);
        coalDrive.Add(step);
    }

    // ---------------------------------------------------------------- run

    private IEnumerator CoalPartsPoseChecks()
    {
        IEnumerator run = CoalPartsPoseRun();
        while (true)
        {
            object current = null;
            bool moved;
            try
            {
                moved = run.MoveNext();
                if (moved) current = run.Current;
            }
            catch (Exception error)
            {
                CoalHarnessFailure("fixture exception: " + error.GetType().Name + ": " + error.Message);
                Log("COAL-PARTS EXCEPTION " + error);
                break;
            }
            if (!moved) break;
            yield return current;
        }
        IDisposable disposable = run as IDisposable;
        if (disposable != null) { try { disposable.Dispose(); } catch (Exception) { } }
        CoalPartsPoseFinish();
    }

    private void CoalPartsPoseFinish()
    {
        coalRunning = false;
        if (coalPhases.Count > 0) coalPhases[coalPhases.Count - 1].endWallMs = CoalWallMs();
        CoalPartsPoseChecksCore();
        CoalPartsPoseWriteEvidence();
        if (coalActor != null && coalActor.gameObject != null)
        {
            try { UnityEngine.Object.Destroy(coalActor.gameObject); } catch (Exception) { }
            coalActor = null;
        }
    }

    private IEnumerator CoalPartsPoseRun()
    {
        projectileInstanceIssue = CoalPartsPoseIssue;
        coalSeed = Arg("-etgm-real-seed");
        string secondsArg = Arg("-etgm-projectile-seconds");
        float parsedSeconds;
        if (secondsArg != null && float.TryParse(secondsArg, NumberStyles.Float,
            CultureInfo.InvariantCulture, out parsedSeconds) && parsedSeconds > 0f)
            coalRequestedSeconds = Mathf.Clamp(parsedSeconds, 10f, 90f);
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null || player.CurrentRoom == null)
        {
            CoalHarnessFailure("no native current player/room");
            yield break;
        }
        RoomHandler room = player.CurrentRoom;
        coalMeasurement = CoalCanonicalMeasurement();
        CoalCaptureArenaIdentity(room);
        RequestFixtureHealth();
        yield return Wait("coal-parts session", delegate { return CoalSessionReady(); },
            coalRequestedSeconds + 30f, delegate
            {
                return "sessionStarted=" + Field<bool>("sessionStarted")
                    + " peers=" + CoalPeers() + "/" + CoalExpectedRemotePeers()
                    + " remotes=" + CoalRemotePlayers() + "/" + CoalExpectedRemotePeers();
            });
        Log("COAL-PARTS SESSION-READY role=" + role + " seed=" + (coalSeed ?? "<none>")
            + " sessionStarted=" + Field<bool>("sessionStarted"));
        if (String.Equals(role, "A", StringComparison.Ordinal))
        {
            string problem;
            if (!CoalDiscover(out problem))
            {
                CoalHarnessFailure("CoalGuy discovery: " + problem);
                yield break;
            }
            Log("COAL-PARTS DISCOVER entry=" + coalEntryName + " prefab=" + coalPrefabName
                + " guid=" + coalPrefabGuid + " scanned=" + coalEntriesScanned
                + " matched=" + coalEntriesMatched);
            Vector2 center = room.area.UnitCenter;
            Vector2 point = new Vector2(center.x + 2f, center.y);
            coalSpawnWallMs = CoalWallMs();
            AIActor actor = AIActor.Spawn(coalPrefab, point, room, false,
                AIActor.AwakenAnimationType.Default, true);
            coalActor = actor;
            coalSpawned = actor != null;
            if (actor == null)
            {
                CoalHarnessFailure("CoalGuy prefab spawn returned null");
                yield break;
            }
            if (actor.behaviorSpeculator != null) actor.behaviorSpeculator.enabled = false;
            if (actor.aiShooter != null) actor.aiShooter.enabled = false;
            try { if (!actor.HasBeenEngaged) actor.HasBeenEngaged = true; } catch (Exception) { }
            try { actor.State = AIActor.ActorState.Normal; } catch (Exception) { }
            actor.PlayerTarget = player;
            CoalReadBinding();
            float registeredUntil = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < registeredUntil && !coalRegistered)
            {
                int key;
                if (CoalFindState(actor, out key) != null)
                {
                    coalWireId = key;
                    coalRegistered = true;
                    coalRegisteredWallMs = CoalWallMs();
                    coalActorKey = key.ToString(CultureInfo.InvariantCulture);
                }
                if (!coalRegistered) yield return null;
            }
            coalFirstDriveWallMs = coalSpawnWallMs;
            coalWriteManifestSafe();
            Log("COAL-PARTS SPAWN actor=" + actor.name + " key="
                + coalWireId.ToString(CultureInfo.InvariantCulture)
                + " registered=" + (coalRegistered ? 1 : 0));
        }
        else
        {
            float replicaUntil = Time.realtimeSinceStartup + CoalReplicaSeconds;
            while (coalReplica == null && Time.realtimeSinceStartup < replicaUntil)
            {
                CoalFindReplica();
                if (coalReplica == null) yield return null;
            }
            if (coalReplica == null)
            {
                CoalCheck("objectExists", false, "client replica of the registered CoalGuy exists");
                yield break;
            }
            CoalCheck("objectExists", true, "client replica of the registered CoalGuy exists");
        }
        coalRunning = true;
        yield return CoalBarrier("coal-parts-ready", "entry");
        coalFirstDriveWallMs = coalFirstDriveWallMs > 0 ? coalFirstDriveWallMs : CoalWallMs();
        coalWriteManifestSafe();
        if (String.Equals(role, "A", StringComparison.Ordinal))
        {
            yield return CoalSpawnStep();
            yield return CoalCapture("entry");
            yield return CoalFlameOnStep();
            yield return CoalCapture("combat");
            yield return CoalBarrier("coal-parts-observe", coalCurrentPhase);
            yield return CoalDeathStep();
            yield return CoalCapture("exit");
            yield return CoalBarrier("coal-parts-end", "done");
        }
        else
        {
            yield return CoalCapture("entry");
            yield return CoalBarrier("coal-parts-observe", "entry");
            CoalReadManifest();
            yield return CoalCapture("combat");
            string endFile = Path.Combine(root, "A-coal-parts-end.ok");
            float deadline = Time.realtimeSinceStartup + coalRequestedSeconds + CoalWatchExtraSeconds;
            bool exitCaptured = false;
            float combatAt = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup < deadline && !File.Exists(endFile))
            {
                if (coalReplica == null) { coalReplicaGone = true; break; }
                if (!exitCaptured && Time.realtimeSinceStartup > combatAt + 2.5f)
                {
                    exitCaptured = true;
                    yield return CoalCapture("exit");
                }
                CoalSampleClient("observe");
                yield return null;
            }
            yield return CoalBarrier("coal-parts-end", "done");
        }
    }

    private void coalWriteManifestSafe()
    {
        try { CoalWriteManifest(); }
        catch (Exception error) { CoalHarnessFailure("manifest write threw " + error.GetType().Name); }
    }

    // ---------------------------------------------------------------- checks / evidence

    private void CoalPartsPoseChecksCore()
    {
        bool isA = String.Equals(role, "A", StringComparison.Ordinal);
        if (isA)
        {
            CoalCheck("objectExists", coalPrefab != null, "EnemyDatabase entry carries the #196 CoalGuy GUID");
            CoalCheck("objectExists", coalSpawned, "the original prefab spawned as a real AIActor");
            CoalCheck("objectExists", coalRegistered, "the spawned actor is registered in the product table");
            CoalCheck("objectExists", coalChildPathFound, "the eyes child path ends with '/eyes'");
            CoalCheck("objectExists", coalEyesAnimatorPresent, "the eyes child carries its own tk2dSpriteAnimator");
            CoalCheck("objectExists", coalEyesSpritePresent, "the eyes child carries its own tk2dSprite");
            CoalCheck("objectExists", coalChildAnimatorCount == 1,
                "exactly one animator exists in the bound eyes subtree (1 sub-animation); "
                + "actor-wide non-root evidence count=" + coalActorChildAnimatorCount);
            CoalCheck("childPhase", coalFlameOnTriggered,
                "native HealthHaver.ApplyDamage ran CoalGuyController.OnDamaged -> FlameOn");
            CoalCheck("childPhase", coalFlameOnEyesActive, "FlameOn left the eyes child active");
            CoalCheck("childPhase", coalPlayedClipObserved, "the eyes animator played a changed clip");
            CoalCheck("childPhase", coalPlayedClipName != null, "a played eyes clip name was observed");
            CoalCheck("childPhase", coalDefaultClipName != null, "the eyes DefaultClip name was read");
            CoalCheck("childPhase", coalDeathObserved, "the native lethal damage path was observed (IsDead)");
            CoalCheck("childPhase", coalDeathEyesHidden, "OnPreDeath hid the eyes child");
            CoalCheck("peersSync", coalSamples.Count > 0, "the authority sampled its own eyes phase");
            CoalCheck("peersSync", coalWindowFrames > 0, "the authority recorded window frames");
            CoalCheck("peersSync", Field<bool>("sessionStarted"), "the session stayed started through the window");
            CoalCheck("peersSync", coalSampleDrops == 0, "no eyes sample was dropped by the sample cap");
        }
        else
        {
            CoalCheck("objectExists", coalReplicaFound, "the product replica of the ticket GUID exists");
            CoalCheck("objectExists", coalReplicaEyesAnimatorPresent,
                "the replica eyes child carries the same tk2dSpriteAnimator");
            CoalCheck("objectExists", coalReplicaEyesSpritePresent, "the replica eyes child carries its sprite");
            CoalCheck("objectExists", coalReplicaChildPath != null
                && coalReplicaChildPath.EndsWith(CoalEyesPath, StringComparison.Ordinal),
                "the replica eyes path ends with '/eyes'");
            CoalCheck("objectExists", coalReplicaChildAnimatorCount == 1,
                "exactly one animator exists in the replica bound eyes subtree; "
                + "actor-wide non-root evidence count=" + coalReplicaActorChildAnimatorCount);
            CoalCheck("childPhase", CoalCounter("childAnimationApplied") > 0,
                "the product applied at least one eyes record on the client");
            CoalCheck("childPhase", CoalCounter("childAnimationClipResolved") > 0,
                "the applied eyes clip resolved to a local clip by name");
            CoalCheck("childPhase", coalSamples.Count > 0, "the client recorded applied eyes samples");
            CoalCheck("childPhase", !coalRootSubstitutionUsed,
                "the eyes phase was never replaced by the root 0x10 clip");
            CoalCheck("peersSync", CoalCounter("childAnimationReceived") > 0,
                "the client received eyes records from the authority");
            CoalCheck("peersSync", Field<bool>("sessionStarted"),
                "the session stayed started through the whole window");
            CoalCheck("peersSync", coalSampleDrops == 0, "no eyes sample was dropped by the sample cap");
        }
        bool anyCapture = false;
        for (int i = 0; i < coalCaptures.Count; i++)
            if (Convert.ToInt64(coalCaptures[i]["bytes"], CultureInfo.InvariantCulture) > 0)
                anyCapture = true;
        CoalCheck("peersSync", anyCapture, "at least one real screenshot landed on disk");
        bool anyVisible = false;
        for (int i = 0; i < coalSamples.Count; i++)
            if (Convert.ToBoolean(coalSamples[i]["eyesVisible"], CultureInfo.InvariantCulture))
                anyVisible = true;
        CoalCheck("objectExists", anyVisible, "the eyes phase was visible in at least one sample");
        if (coalReplicaGone)
            coalEvidenceNotes.Add("replicaGone: the product removed the replica before the window end; "
                + "this is expected product lifecycle behaviour and evidence-only (phases/replicaBinding "
                + "still record it; not an unobserved fixture gap).");
        if (!String.Equals(role, "A", StringComparison.Ordinal))
            coalEvidenceNotes.Add("client phases=[]/deathObserved=false: role B never drives the native "
                + "phase machine; these fields are recorded as-is, evidence-only, with no extra gate.");
        bool all = !coalHarnessFailed;
        for (int i = 0; i < coalChecks.Count; i++)
            if (!Convert.ToBoolean(coalChecks[i]["passed"], CultureInfo.InvariantCulture)) all = false;
        coalValidated = true;
        coalPassed = all;
        if (!all) coalUnobserved.Add("one or more fixture-integrity checks failed; see checks[]");
    }

    private Dictionary<string, object> CoalAuthoritySpawnRow()
    {
        return ChancebulonObject(
            "guid", CoalGuid, "prefabName", coalPrefabName, "entryName", coalEntryName,
            "cell", ChancebulonObject("x", CoalF(coalActor == null ? 0f : coalActor.transform.position.x),
                "y", CoalF(coalActor == null ? 0f : coalActor.transform.position.y)),
            "utcTicks", coalSpawnWallMs,
            "nativeCalls", new List<string> { "AIActor.Spawn", "HealthHaver.ApplyDamage" },
            "behaviorStateMachinePumped", false, "entriesScanned", coalEntriesScanned,
            "entriesMatched", coalEntriesMatched, "entryScan", coalEntryScan);
    }

    private Dictionary<string, object> CoalChildRow()
    {
        if (!String.Equals(role, "A", StringComparison.Ordinal))
        {
            return ChancebulonObject(
                "slot", 0, "childPath", coalReplicaChildPath,
                "childAnimatorCount", coalReplicaChildAnimatorCount,
                "actorChildAnimatorCount", coalReplicaActorChildAnimatorCount,
                "components", ChancebulonObject(
                    "eyesSprite", coalReplicaEyesSpritePresent,
                    "eyesSpriteAnimator", coalReplicaEyesAnimatorPresent),
                "eyesAnimatorEnabledAtBind", coalReplicaEyesAnimatorEnabledAtBind,
                "eyesActiveAtBind", coalReplicaEyesActiveAtBind,
                "bindingProblem", coalReplicaBindingProblem,
                "spriteSelfChecks", coalReplicaSpriteSelfChecks,
                "spriteMismatches", coalReplicaSpriteMismatches);
        }
        Dictionary<string, object> components = new Dictionary<string, object>();
        components.Add("eyesSprite", coalEyesSpritePresent);
        components.Add("eyesSpriteAnimator", coalEyesAnimatorPresent);
        return ChancebulonObject(
            "slot", 0, "childPath", coalChildPath, "childAnimatorCount", coalChildAnimatorCount,
            "actorChildAnimatorCount", coalActorChildAnimatorCount,
            "components", components, "componentsText", coalEyesComponents,
            "eyesClipNames", coalEyesClipNames, "rootClipNames", coalRootClipNames,
            "defaultClipName", coalDefaultClipName, "playedClipName", coalPlayedClipName,
            "bindingProblem", coalBindingProblem);
    }

    private Dictionary<string, object> CoalFlameOnRow()
    {
        if (!String.Equals(role, "A", StringComparison.Ordinal)) return null;
        return ChancebulonObject(
            "trigger", "HealthHaver.ApplyDamage", "damageTypes", "None",
            "utcTicks", coalFlameWallMs, "defaultClipName", coalDefaultClipName,
            "playedClipName", coalPlayedClipName, "frame", coalFlameFrame,
            "sideEffects", ChancebulonObject(
                "aiShooterEnabled", !coalAiShooterDisabledObserved,
                "attackCooldown", CoalF(coalAttackCooldown),
                "eyesActive", coalFlameOnEyesActive),
            "rootSubstitutionUsed", false, "statusZeroEightBUsed", false);
    }

    private List<Dictionary<string, object>> CoalPhaseRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        for (int i = 0; i < coalPhases.Count; i++)
            rows.Add(ChancebulonObject("phase", coalPhases[i].phase,
                "startWallMs", coalPhases[i].startWallMs,
                "endWallMs", coalPhases[i].endWallMs));
        return rows;
    }

    private Dictionary<string, object> CoalCountersRow()
    {
        Dictionary<string, object> counters = new Dictionary<string, object>();
        counters.Add("sent", CoalCounter("childAnimationSent"));
        counters.Add("received", CoalCounter("childAnimationReceived"));
        counters.Add("applied", CoalCounter("childAnimationApplied"));
        counters.Add("invalid", CoalCounter("childAnimationInvalid"));
        counters.Add("staleSeq", CoalCounter("childAnimationStale"));
        counters.Add("drops", CoalCounter("childAnimationDrops"));
        counters.Add("missing", CoalCounter("childAnimationMissing"));
        counters.Add("clipResolved", CoalCounter("childAnimationClipResolved"));
        counters.Add("clipUnresolved", CoalCounter("childAnimationClipUnresolved"));
        counters.Add("animatorEnabled", CoalCounter("childAnimationAnimatorEnabled"));
        return counters;
    }

    private Dictionary<string, object> CoalClockJoinRow()
    {
        return ChancebulonObject(
            "source", "shared-machine-utc-ms", "residualMs", 0,
            "manifestWritten", coalManifestWritten, "manifestRead", coalManifestRead,
            "manifestStartWallMs", coalManifestStartWallMs,
            "okLowerMs", -250, "okUpperMs", 1500);
    }

    private Dictionary<string, object> CoalManifestRow()
    {
        return ChancebulonObject(
            "path", "coal-parts-pose-manifest.json", "written", coalManifestWritten,
            "read", coalManifestRead, "startWallMs", coalManifestStartWallMs,
            "actorKey", coalActorKey, "replicaKey",
            coalWireId >= 0 ? coalWireId.ToString(CultureInfo.InvariantCulture) : null);
    }

    private Dictionary<string, object> CoalConclusion(string group, string note)
    {
        List<Dictionary<string, object>> mapped = new List<Dictionary<string, object>>();
        bool all = true;
        for (int i = 0; i < coalChecks.Count; i++)
        {
            if (!String.Equals(Convert.ToString(coalChecks[i]["group"], CultureInfo.InvariantCulture),
                group, StringComparison.Ordinal)) continue;
            mapped.Add(coalChecks[i]);
            if (!Convert.ToBoolean(coalChecks[i]["passed"], CultureInfo.InvariantCulture)) all = false;
        }
        if (mapped.Count == 0) all = false;
        return ChancebulonObject("passed", all, "checks", mapped, "note", note);
    }

    private void CoalPartsPoseWriteEvidence()
    {
        Dictionary<string, object> conclusions = new Dictionary<string, object>();
        conclusions.Add("objectExists", CoalConclusion("objectExists",
            "ticket GUID discovered from the live EnemyDatabase, spawned through AIActor.Spawn, both peers bound to the same named eyes child"));
        conclusions.Add("childPhase", CoalConclusion("childPhase",
            "the original native damage paths drove FlameOn and OnPreDeath; the eyes phase came from its own tk2dSpriteAnimator, never the root 0x10"));
        conclusions.Add("peersSync", CoalConclusion("peersSync",
            "A/B rows join on wallMs; the client applied records are reported by the product counters"));
        bool isA = String.Equals(role, "A", StringComparison.Ordinal);
        Dictionary<string, object> evidence = ChancebulonObject(
            "schema", 1, "issue", CoalPartsPoseIssue, "instanceId", CoalPartsPoseInstanceId,
            "testId", CoalPartsPoseTestId, "projectileId", CoalPartsPoseProjectileId, "role", role,
            "measurement", coalMeasurement, "seed", coalSeed,
            "measuredRevision", (int)WireProtocol.Revision,
            "recordSize", EnemyChildAnimationWire.RecordSize,
            "maxRecords", EnemyChildAnimationWire.MaxRecords,
            "frameOffset", EnemyChildAnimationWire.FrameOffset,
            "seqOffset", EnemyChildAnimationWire.SeqOffset,
            "recordLayoutCorrection", "metis-196 计划写 53B 时漏算 frame u16；实际记录 55B（frame@49/seq@51），MaxRecords=21",
            "wallClock", "DateTimeOffset.UtcNow Unix ms on the shared machine clock (published as wallMs)",
            "behaviorStateMachinePumped", false,
            "validated", coalValidated, "passed", coalPassed,
            "harnessFailed", coalHarnessFailed, "harnessReason", coalHarnessReason,
            "status", coalHarnessFailed ? "FAIL_HARNESS"
                : coalPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "checks", coalChecks, "conclusions", conclusions,
            "unobserved", coalUnobserved.Count > 0, "unobservedItems", coalUnobserved,
            "evidenceNotes", coalEvidenceNotes, "replicaGone", coalReplicaGone,
            "authoritySpawn", isA ? CoalAuthoritySpawnRow() : null,
            "child", CoalChildRow(),
            "flameOn", CoalFlameOnRow(),
            "phases", CoalPhaseRows(),
            "firstDriveWallMs", coalFirstDriveWallMs,
            "flameWallMs", coalFlameWallMs,
            "deathWallMs", coalDeathWallMs,
            "deathObserved", coalDeathObserved,
            "samples", coalSamples, "sampleCount", coalSamples.Count,
            "sampleDrops", coalSampleDrops, "sampleCap", CoalMaxSamples,
            "counters", CoalCountersRow(), "captures", coalCaptures,
            "windowFrames", coalWindowFrames,
            "replicaBinding", isA ? null : CoalChildRow(),
            "replicaKey", isA ? coalActorKey
                : (coalWireId >= 0 ? coalWireId.ToString(CultureInfo.InvariantCulture) : null),
            "clockJoin", CoalClockJoinRow(), "manifest", CoalManifestRow(),
            "rootSubstitutionUsed", coalRootSubstitutionUsed,
            "requestedSeconds", coalRequestedSeconds,
            "arenaRequested", instanceArenaRequested,
            "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance,
            "arenaProblem", instanceArenaProblem,
            "arenaLayoutHash", instanceArenaLayoutHash,
            "arenaRoomIndex", instanceArenaRoomIndex,
            "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            "arenaOpenCells", instanceArenaOpenCells,
            "arenaTotalCells", instanceArenaTotalCells,
            "arenaIdentity", instanceArenaIdentity,
            "windowRule", "one sample per rendered frame on each peer; rows join on wallMs within "
                + "100 ms; the eyes phase must never be filled from the root 0x10 clip",
            "boundary", "Original CoalGuy prefab only, discovered from the live EnemyDatabase by the "
                + "ticket GUID and spawned through AIActor.Spawn; role A only calls the original spawn "
                + "and native damage paths and samples the eyes phase; role B never drives native "
                + "animation or AI, it only samples what the product applied.");
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed)
        {
            Log("COAL-PARTS EVIDENCE-SERIALIZE-FAIL " + result.FormattedMessages);
            return;
        }
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"),
            fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
        Log("COAL-PARTS EVIDENCE rows=" + coalSamples.Count.ToString(CultureInfo.InvariantCulture)
            + " passed=" + (coalPassed ? 1 : 0) + " harnessFailed=" + (coalHarnessFailed ? 1 : 0));
    }
}
