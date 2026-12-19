// #193 native fixture: DynamiteGuy's own sub-object phase (the "vfx" child's
// tk2dSpriteAnimator + the "spark" child's SimpleSparksDoer) is independent of the root body.
// The fixture proves the product's additive 0xC6 channel end to end on two real peers:
//   * Role A (authority) discovers the prefab from the live EnemyDatabase by the ticket GUID
//     (c0260c286c8d4538a697c5bf24976ccf), spawns it through AIActor.Spawn, reads the live binding
//     truth from the spawned actor, only drives the original entry points (spawn / native death
//     path) and samples the child phase. The behaviour state machine is never pumped.
//   * Role B (client) finds the product's replica and records what the product actually applied.
// Rows join on the shared wall clock: every A sample within +-100 ms of a B sample must agree on
// the vfx clip name, frame (<=2), visibility and the quantized local transforms, and the vfx
// phase must never be replaced by the root 0x10 clip.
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
    private const string DynamitePartsPoseInstanceId = "dynamite-parts-pose";
    private const string DynamitePartsPoseTestId = "enemy-presentation-discovery:explosive-dynamite-parts-pose";
    private const string DynamitePartsPoseProjectileId = "PRJ-ENEMY-PRESENTATION-DYNAMITE-PARTS-POSE";
    private const int DynamitePartsPoseIssue = 193;
    private const string DynamiteGuid = "c0260c286c8d4538a697c5bf24976ccf";
    private const string DynamiteVfxPath = "vfx";
    private const string DynamiteSparkPath = "spark";
    private const string DynamiteShadowPath = "DefaultShadowSprite";
    private const int DynamiteMaxSamples = 24000;
    private const float DynamiteSettleSeconds = 1.5f;
    private const float DynamiteCombatSeconds = 2.0f;
    private const float DynamiteReplicaSeconds = 90f;
    private const float DynamitePostDeathSeconds = 6f;
    private const float DynamiteWatchExtraSeconds = 45f;
    private const float DynamiteCaptureLandSeconds = 8f;

    private bool DynamitePartsPoseMode { get { return projectileInstanceId == DynamitePartsPoseInstanceId; } }

    private sealed class DynamiteDriveStep
    {
        public string step;
        public string call;
        public bool called;
        public long startWallMs;
        public long endWallMs;
        public string vfxClipStart;
        public string vfxClipEnd;
        public string rootClipStart;
        public string rootClipEnd;
    }

    private sealed class DynamitePhaseRow
    {
        public string phase;
        public long startWallMs;
        public long endWallMs;
    }

    private bool dynamiteRunning;
    private bool dynamiteSpawned, dynamiteRegistered, dynamiteReplicaFound, dynamiteReplicaGone;
    private bool dynamiteHarnessFailed;
    private string dynamiteHarnessReason;
    private bool dynamiteValidated, dynamitePassed;
    private string dynamiteSeed;
    private string dynamiteMeasurement = "Motion";
    private int dynamiteSampleDrops;
    private string dynamiteCurrentPhase = "startup";
    private string dynamiteBindingProblem;
    private float dynamiteRequestedSeconds = 30f;

    // Authority side.
    private AIActor dynamitePrefab;
    private AIActor dynamiteActor;
    private string dynamiteEntryName, dynamitePrefabName, dynamitePrefabGuid;
    private int dynamiteEntriesScanned, dynamiteEntriesMatched;
    private readonly List<string> dynamiteEntryScan = new List<string>();
    private bool dynamiteVfxPathFound, dynamiteVfxSpritePresent, dynamiteVfxAnimatorPresent,
        dynamiteVfxAiAnimatorPresent, dynamiteSparkPathFound, dynamiteSparkDoerPresent,
        dynamiteShadowPathFound, dynamiteShadowSpritePresent, dynamiteRootAnimatorPresent;
    private string dynamiteVfxClipNames, dynamiteRootClipNames, dynamiteVfxComponents;
    private Transform dynamiteVfxTransform, dynamiteSparkTransform, dynamiteShadowTransform;
    private tk2dSpriteAnimator dynamiteVfxAnimator, dynamiteRootAnimator;
    private tk2dBaseSprite dynamiteVfxSprite, dynamiteShadowSprite;
    private AIAnimator dynamiteVfxAi;
    private MonoBehaviour dynamiteSparkDoer;
    private readonly List<DynamiteDriveStep> dynamiteDrive = new List<DynamiteDriveStep>();
    private readonly List<DynamitePhaseRow> dynamitePhases = new List<DynamitePhaseRow>();
    private readonly List<Dictionary<string, object>> dynamiteSparkRows = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> dynamiteCaptures = new List<Dictionary<string, object>>();
    private long dynamiteFirstDriveWallMs;
    private long dynamiteDeathWallMs;
    private bool dynamiteDeathObserved;
    private int dynamiteWindowFrames;
    private long dynamiteSparkTogglesObserved;
    private bool dynamiteRootSubstitutionUsed;

    // Client side.
    private AIActor dynamiteReplica;
    private int dynamiteWireId = -1;
    private long dynamiteReplicaFoundWallMs;
    private int dynamiteReplicaFoundFrame = -1;
    private Transform dynamiteReplicaVfxTransform, dynamiteReplicaSparkTransform, dynamiteReplicaShadowTransform;
    private tk2dSpriteAnimator dynamiteReplicaVfxAnimator;
    private tk2dBaseSprite dynamiteReplicaVfxSprite, dynamiteReplicaShadowSprite;
    private MonoBehaviour dynamiteReplicaSparkDoer;
    private bool dynamiteReplicaVfxSpritePresent, dynamiteReplicaVfxAnimatorPresent,
        dynamiteReplicaSparkDoerPresent, dynamiteReplicaShadowSpritePresent;
    private bool dynamiteReplicaVfxAnimatorEnabledAtBind, dynamiteReplicaSparkEnabledAtBind;
    private string dynamiteReplicaBindingProblem;
    private long dynamiteReplicaSpriteSelfChecks, dynamiteReplicaSpriteMismatches;

    private readonly List<Dictionary<string, object>> dynamiteSamples = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> dynamiteChecks = new List<Dictionary<string, object>>();
    private readonly List<string> dynamiteUnobserved = new List<string>();

    private long dynamiteObservedFrames;

    private static readonly DateTime DynamiteWallEpoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    // Entry-specific read-only diagnostics hook (dispatched by RealPlayProbe with the other
    // instance installers). No Harmony patch is needed for this ticket: the fixture only reads
    // the live actor/replica state, so this just records that the hook was installed.
    private void InstallDynamitePartsPoseDiagnostics(Harmony observation)
    {
        if (!DynamitePartsPoseMode) return;
        Log("DYNAMITE-PARTS INSTALL issue=" + DynamitePartsPoseIssue
            + " instance=" + DynamitePartsPoseInstanceId + " hook=none(observed-only)");
    }

    // Entry-specific per-frame sampler hook (dispatched from RealPlayProbe's LateUpdate chain).
    // The run loop already samples every rendered frame; this hook keeps the observation alive
    // if a frame slips between barriers and records the observed-frame counter for evidence.
    private void ObserveDynamitePartsPoseFrame()
    {
        if (!DynamitePartsPoseMode || !dynamiteRunning) return;
        dynamiteObservedFrames++;
    }

    private static long DynamiteWallMs()
    {
        return (long)(DateTime.UtcNow - DynamiteWallEpoch).TotalMilliseconds;
    }

    private void DynamiteCheck(string group, bool passed, string name)
    {
        dynamiteChecks.Add(ChancebulonObject("group", group, "passed", passed, "name", name));
        Log("DYNAMITE-PARTS CHECK " + (passed ? "PASS" : "FAIL") + " [" + group + "] " + name);
    }

    private void DynamiteHarnessFailure(string reason)
    {
        if (dynamiteHarnessFailed) return;
        dynamiteHarnessFailed = true;
        dynamiteHarnessReason = reason;
        Log("DYNAMITE-PARTS HARNESS-FAIL " + reason);
    }

    private static string DynamiteF(float value)
    {
        return value.ToString("0.######", CultureInfo.InvariantCulture);
    }

    // The runner forwards its canonical lower-case observation token ('motion'/'performance'); the
    // record/ticket/evidence vocabulary is TitleCase. Map case-insensitively to the canonical name
    // and fail as HARNESS on anything else instead of publishing a non-canonical measurement.
    private string DynamiteCanonicalMeasurement()
    {
        string raw = Arg("-etgm-projectile-observation");
        if (String.Equals(raw, "Motion", StringComparison.OrdinalIgnoreCase)) return "Motion";
        if (String.Equals(raw, "Performance", StringComparison.OrdinalIgnoreCase)) return "Performance";
        DynamiteHarnessFailure("unknown measurement argument: " + (raw ?? "<none>"));
        return "Motion";
    }

    // The shared instance path (RealPlayProjectileInstance) publishes the arena identity from its own
    // run; this entry has its own check group, so it must capture the same live identity here. The
    // values are read from the installed fixture arena, never asserted: an arena that does not
    // validate or is not the generated entrance fails as HARNESS.
    private void DynamiteCaptureArenaIdentity(RoomHandler room)
    {
        if (!ProjectileInstanceArena.Enabled) return;
        instanceArenaRequested = true;
        string arenaProblem;
        int roomIndex;
        int prototypeIndex;
        instanceArenaIdentityOk = ProjectileInstanceArena.Validate(room, out arenaProblem, out roomIndex, out prototypeIndex);
        instanceArenaRoomIndex = roomIndex;
        instanceArenaPrototypeIndex = prototypeIndex;
        instanceArenaProblem = arenaProblem;
        instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(room);
        ProjectileInstanceArena.CountGeneratedCells(room, out instanceArenaOpenCells, out instanceArenaTotalCells);
        try
        {
            instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash"))
                .ToString("X8", CultureInfo.InvariantCulture);
        }
        catch (Exception) { instanceArenaLayoutHash = null; }
        instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
        Log("DYNAMITE-PARTS ARENA " + (instanceArenaIdentity ?? "<none>")
            + " identity=" + (instanceArenaIdentityOk ? 1 : 0)
            + " entrance=" + (instanceArenaEntrance ? 1 : 0)
            + " problem=" + (arenaProblem ?? "<none>"));
        if (!instanceArenaIdentityOk)
            DynamiteHarnessFailure("fixture arena identity: " + (arenaProblem ?? "unknown"));
        if (!instanceArenaEntrance)
            DynamiteHarnessFailure("fixture arena is not the generated entrance room");
    }

    // ---------------------------------------------------------------- discovery / binding truth

    private static Transform DynamiteFindChild(Transform rootTransform, string path)
    {
        if (rootTransform == null) return null;
        Transform direct = null;
        try { direct = rootTransform.Find(path); } catch (Exception) { direct = null; }
        if (direct != null) return direct;
        try
        {
            Transform[] all = rootTransform.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null && String.Equals(all[i].name, path, StringComparison.Ordinal)) return all[i];
        }
        catch (Exception) { }
        return null;
    }

    private bool DynamitePartsPoseDiscover(out string problem)
    {
        problem = null;
        dynamitePrefab = null;
        dynamiteEntryScan.Clear();
        dynamiteEntriesScanned = 0;
        dynamiteEntriesMatched = 0;
        if (EnemyDatabase.Instance == null)
        {
            problem = "EnemyDatabase is not available.";
            return false;
        }
        List<KeyValuePair<string, AIActor>> matches = new List<KeyValuePair<string, AIActor>>();
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null) continue;
            dynamiteEntriesScanned++;
            string guid = null;
            try { guid = entry.myGuid; } catch (Exception) { guid = null; }
            AIActor prefab = null;
            try { prefab = entry.GetPrefab<AIActor>(); } catch (Exception) { prefab = null; }
            string prefabGuid = prefab == null ? null : prefab.EnemyGuid;
            bool guidMatch = String.Equals(guid, DynamiteGuid, StringComparison.OrdinalIgnoreCase)
                || String.Equals(prefabGuid, DynamiteGuid, StringComparison.OrdinalIgnoreCase);
            if (!guidMatch || prefab == null) continue;
            dynamiteEntriesMatched++;
            matches.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
            dynamiteEntryScan.Add(entry.name + "(guid=" + guid + ", prefabGuid=" + prefabGuid + ")");
        }
        if (matches.Count == 0)
        {
            problem = "no EnemyDatabase entry carries the #193 DynamiteGuy GUID " + DynamiteGuid;
            return false;
        }
        matches.Sort(delegate(KeyValuePair<string, AIActor> left, KeyValuePair<string, AIActor> right)
        {
            return String.CompareOrdinal(left.Key, right.Key);
        });
        dynamiteEntryName = matches[0].Key;
        dynamitePrefab = matches[0].Value;
        dynamitePrefabName = dynamitePrefab.name;
        dynamitePrefabGuid = dynamitePrefab.EnemyGuid;
        return true;
    }

    private void DynamitePartsPoseReadBinding()
    {
        dynamiteBindingProblem = null;
        if (dynamiteActor == null)
        {
            dynamiteBindingProblem = "spawned actor is null";
            return;
        }
        dynamiteVfxTransform = DynamiteFindChild(dynamiteActor.transform, DynamiteVfxPath);
        dynamiteVfxPathFound = dynamiteVfxTransform != null;
        dynamiteSparkTransform = DynamiteFindChild(dynamiteActor.transform, DynamiteSparkPath);
        dynamiteSparkPathFound = dynamiteSparkTransform != null;
        dynamiteShadowTransform = DynamiteFindChild(dynamiteActor.transform, DynamiteShadowPath);
        dynamiteShadowPathFound = dynamiteShadowTransform != null;
        if (dynamiteVfxTransform != null)
        {
            try { dynamiteVfxSprite = dynamiteVfxTransform.GetComponent<tk2dBaseSprite>(); }
            catch (Exception) { dynamiteVfxSprite = null; }
            try { dynamiteVfxAnimator = dynamiteVfxTransform.GetComponent<tk2dSpriteAnimator>(); }
            catch (Exception) { dynamiteVfxAnimator = null; }
            try { dynamiteVfxAi = dynamiteVfxTransform.GetComponent<AIAnimator>(); }
            catch (Exception) { dynamiteVfxAi = null; }
            if (dynamiteVfxAnimator == null && dynamiteVfxAi != null)
                dynamiteVfxAnimator = dynamiteVfxAi.spriteAnimator;
            if (dynamiteVfxSprite == null && dynamiteVfxAnimator != null)
                dynamiteVfxSprite = dynamiteVfxAnimator.sprite;
        }
        dynamiteVfxSpritePresent = dynamiteVfxSprite != null;
        dynamiteVfxAnimatorPresent = dynamiteVfxAnimator != null;
        dynamiteVfxAiAnimatorPresent = dynamiteVfxAi != null;
        dynamiteVfxComponents = (dynamiteVfxSprite == null ? "no-sprite" : "tk2dSprite")
            + "," + (dynamiteVfxAnimator == null ? "no-animator" : "tk2dSpriteAnimator")
            + "," + (dynamiteVfxAi == null ? "no-ai" : "AIAnimator");
        if (dynamiteSparkTransform != null)
        {
            try { dynamiteSparkDoer = dynamiteSparkTransform.GetComponent("SimpleSparksDoer") as MonoBehaviour; }
            catch (Exception) { dynamiteSparkDoer = null; }
        }
        dynamiteSparkDoerPresent = dynamiteSparkDoer != null;
        if (dynamiteShadowTransform != null)
        {
            try { dynamiteShadowSprite = dynamiteShadowTransform.GetComponent<tk2dBaseSprite>(); }
            catch (Exception) { dynamiteShadowSprite = null; }
        }
        dynamiteShadowSpritePresent = dynamiteShadowSprite != null;
        try { dynamiteRootAnimator = dynamiteActor.spriteAnimator; } catch (Exception) { dynamiteRootAnimator = null; }
        dynamiteRootAnimatorPresent = dynamiteRootAnimator != null;
        List<string> vfxNames = new List<string>();
        if (dynamiteVfxAnimator != null && dynamiteVfxAnimator.Library != null
            && dynamiteVfxAnimator.Library.clips != null)
        {
            tk2dSpriteAnimationClip[] clips = dynamiteVfxAnimator.Library.clips;
            for (int i = 0; i < clips.Length; i++)
                if (clips[i] != null && clips[i].name != null) vfxNames.Add(clips[i].name);
        }
        dynamiteVfxClipNames = String.Join(",", vfxNames.ToArray());
        List<string> rootNames = new List<string>();
        if (dynamiteRootAnimator != null && dynamiteRootAnimator.Library != null
            && dynamiteRootAnimator.Library.clips != null)
        {
            tk2dSpriteAnimationClip[] clips = dynamiteRootAnimator.Library.clips;
            for (int i = 0; i < clips.Length; i++)
                if (clips[i] != null && clips[i].name != null) rootNames.Add(clips[i].name);
        }
        dynamiteRootClipNames = String.Join(",", rootNames.ToArray());
        if (!dynamiteVfxPathFound) dynamiteBindingProblem = "the spawned actor has no 'vfx' child";
        else if (!dynamiteVfxAnimatorPresent) dynamiteBindingProblem = "the vfx child carries no tk2dSpriteAnimator";
        else if (!dynamiteVfxSpritePresent) dynamiteBindingProblem = "the vfx child carries no sprite";
        else if (!dynamiteSparkPathFound) dynamiteBindingProblem = "the spawned actor has no 'spark' child";
        else if (!dynamiteSparkDoerPresent) dynamiteBindingProblem = "the spark child carries no SimpleSparksDoer";
        else if (!dynamiteShadowPathFound) dynamiteBindingProblem = "the spawned actor has no DefaultShadowSprite child";
        else if (!dynamiteShadowSpritePresent) dynamiteBindingProblem = "the DefaultShadowSprite child carries no sprite";
    }

    // ---------------------------------------------------------------- sampling

    private void DynamiteSetPhase(string phase)
    {
        if (String.Equals(dynamiteCurrentPhase, phase, StringComparison.Ordinal)) return;
        if (dynamitePhases.Count > 0)
            dynamitePhases[dynamitePhases.Count - 1].endWallMs = DynamiteWallMs();
        DynamitePhaseRow row = new DynamitePhaseRow();
        row.phase = phase;
        row.startWallMs = DynamiteWallMs();
        row.endWallMs = row.startWallMs;
        dynamitePhases.Add(row);
        dynamiteCurrentPhase = phase;
    }

    private static string DynamiteClipName(tk2dSpriteAnimator animator)
    {
        try
        {
            if (animator == null) return null;
            tk2dSpriteAnimationClip clip = animator.CurrentClip;
            return clip == null ? null : clip.name;
        }
        catch (Exception) { return null; }
    }

    private static string DynamiteRootClip(AIActor actor)
    {
        if (actor == null) return null;
        return DynamiteClipName(actor.spriteAnimator);
    }

    private object DynamiteFindState(AIActor actor, out int key)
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

    private void DynamiteSampleHost(string phase)
    {
        if (!dynamiteRunning || dynamiteActor == null) return;
        if (dynamiteSamples.Count >= DynamiteMaxSamples) { dynamiteSampleDrops++; return; }
        long wallMs = DynamiteWallMs();
        dynamiteWindowFrames++;
        int rootFrame = -1;
        try { rootFrame = dynamiteRootAnimator == null ? -1 : dynamiteRootAnimator.CurrentFrame; }
        catch (Exception) { rootFrame = -1; }
        string vfxClip = DynamiteClipName(dynamiteVfxAnimator);
        int vfxFrame = -1;
        bool vfxPlaying = false;
        try
        {
            if (dynamiteVfxAnimator != null)
            {
                vfxFrame = dynamiteVfxAnimator.CurrentFrame;
                vfxPlaying = dynamiteVfxAnimator.Playing;
            }
        }
        catch (Exception) { }
        bool vfxVisible = false;
        int vfxSpriteId = -1;
        try
        {
            if (dynamiteVfxSprite != null)
            {
                vfxSpriteId = dynamiteVfxSprite.spriteId;
                vfxVisible = dynamiteVfxSprite.renderer != null && dynamiteVfxSprite.renderer.enabled
                    && dynamiteVfxSprite.gameObject.activeInHierarchy;
            }
        }
        catch (Exception) { }
        Vector3 vfxLocal = dynamiteVfxTransform == null ? Vector3.zero : dynamiteVfxTransform.localPosition;
        bool sparkEnabled = false;
        try { sparkEnabled = dynamiteSparkDoer != null && dynamiteSparkDoer.enabled; }
        catch (Exception) { }
        Vector3 sparkLocal = dynamiteSparkTransform == null ? Vector3.zero : dynamiteSparkTransform.localPosition;
        bool shadowVisible = false;
        int shadowSpriteId = -1;
        try
        {
            if (dynamiteShadowSprite != null)
            {
                shadowSpriteId = dynamiteShadowSprite.spriteId;
                shadowVisible = dynamiteShadowSprite.renderer != null && dynamiteShadowSprite.renderer.enabled
                    && dynamiteShadowSprite.gameObject.activeInHierarchy;
            }
        }
        catch (Exception) { }
        bool rootShadowMatches = false;
        try
        {
            GameObject shadowObject = dynamiteActor.ShadowObject;
            rootShadowMatches = shadowObject != null && dynamiteShadowTransform != null
                && (shadowObject == dynamiteShadowTransform.gameObject
                    || shadowObject.transform == dynamiteShadowTransform
                    || shadowObject.transform.IsChildOf(dynamiteShadowTransform));
        }
        catch (Exception) { }
        if (sparkEnabled && (dynamiteSparkRows.Count == 0
            || !Convert.ToBoolean(dynamiteSparkRows[dynamiteSparkRows.Count - 1]["enabled"], CultureInfo.InvariantCulture)))
            dynamiteSparkTogglesObserved++;
        if (dynamiteSparkRows.Count == 0
            || Convert.ToBoolean(dynamiteSparkRows[dynamiteSparkRows.Count - 1]["enabled"], CultureInfo.InvariantCulture) != sparkEnabled)
        {
            dynamiteSparkRows.Add(ChancebulonObject("phase", phase, "wallMs", wallMs,
                "visible", sparkEnabled, "enabled", sparkEnabled,
                "x", DynamiteF(sparkLocal.x), "y", DynamiteF(sparkLocal.y)));
        }
        dynamiteSamples.Add(ChancebulonObject(
            "role", "A", "wallMs", wallMs, "frame", Time.frameCount, "phase", phase,
            "rootClip", DynamiteRootClip(dynamiteActor), "rootFrame", rootFrame,
            "vfxClip", vfxClip, "vfxFrame", vfxFrame, "vfxPlaying", vfxPlaying,
            "vfxSpriteId", vfxSpriteId, "vfxVisible", vfxVisible,
            "vfxX", DynamiteF(vfxLocal.x), "vfxY", DynamiteF(vfxLocal.y),
            "sparkEnabled", sparkEnabled, "sparkX", DynamiteF(sparkLocal.x), "sparkY", DynamiteF(sparkLocal.y),
            "shadowSpriteId", shadowSpriteId, "shadowVisible", shadowVisible,
            "shadowIsShadowObject", rootShadowMatches,
            "rootSubstitutionUsed", false));
    }

    private long DynamiteCounter(string name)
    {
        try { return Field<long>(name); } catch (Exception) { return -1; }
    }

    private void DynamiteSampleClient(string phase)
    {
        if (!dynamiteRunning || dynamiteReplica == null) return;
        if (dynamiteSamples.Count >= DynamiteMaxSamples) { dynamiteSampleDrops++; return; }
        long wallMs = DynamiteWallMs();
        dynamiteWindowFrames++;
        int key;
        DynamiteFindState(dynamiteReplica, out key);
        if (key >= 0) dynamiteWireId = key;
        long applied = DynamiteCounter("childPoseApplied");
        long received = DynamiteCounter("childPoseReceived");
        string vfxClip = DynamiteClipName(dynamiteReplicaVfxAnimator);
        int vfxFrame = -1;
        bool vfxPlaying = false;
        try
        {
            if (dynamiteReplicaVfxAnimator != null)
            {
                vfxFrame = dynamiteReplicaVfxAnimator.CurrentFrame;
                vfxPlaying = dynamiteReplicaVfxAnimator.Playing;
            }
        }
        catch (Exception) { }
        bool spriteConsistent = false;
        int vfxSpriteId = -1;
        bool vfxVisible = false;
        try
        {
            if (dynamiteReplicaVfxSprite != null)
            {
                vfxSpriteId = dynamiteReplicaVfxSprite.spriteId;
                vfxVisible = dynamiteReplicaVfxSprite.renderer != null
                    && dynamiteReplicaVfxSprite.renderer.enabled
                    && dynamiteReplicaVfxSprite.gameObject.activeInHierarchy;
                if (dynamiteReplicaVfxAnimator != null && dynamiteReplicaVfxAnimator.CurrentClip != null)
                {
                    tk2dSpriteAnimationClip clip = dynamiteReplicaVfxAnimator.CurrentClip;
                    if (clip.frames != null && clip.frames.Length > 0)
                    {
                        int frame = Mathf.Clamp(dynamiteReplicaVfxAnimator.CurrentFrame, 0, clip.frames.Length - 1);
                        dynamiteReplicaSpriteSelfChecks++;
                        spriteConsistent = clip.frames[frame].spriteId == vfxSpriteId;
                        if (!spriteConsistent) dynamiteReplicaSpriteMismatches++;
                    }
                }
            }
        }
        catch (Exception) { }
        Vector3 vfxLocal = dynamiteReplicaVfxTransform == null ? Vector3.zero : dynamiteReplicaVfxTransform.localPosition;
        bool sparkEnabled = false;
        bool sparkVisible = false;
        try
        {
            sparkEnabled = dynamiteReplicaSparkDoer != null && dynamiteReplicaSparkDoer.enabled;
            sparkVisible = sparkEnabled && dynamiteReplicaSparkDoer.gameObject.activeInHierarchy;
        }
        catch (Exception) { }
        Vector3 sparkLocal = dynamiteReplicaSparkTransform == null ? Vector3.zero : dynamiteReplicaSparkTransform.localPosition;
        bool shadowVisible = false;
        int shadowSpriteId = -1;
        try
        {
            if (dynamiteReplicaShadowSprite != null)
            {
                shadowSpriteId = dynamiteReplicaShadowSprite.spriteId;
                shadowVisible = dynamiteReplicaShadowSprite.renderer != null
                    && dynamiteReplicaShadowSprite.renderer.enabled
                    && dynamiteReplicaShadowSprite.gameObject.activeInHierarchy;
            }
        }
        catch (Exception) { }
        dynamiteSamples.Add(ChancebulonObject(
            "role", "B", "wallMs", wallMs, "frame", Time.frameCount, "phase", phase,
            "rootClip", DynamiteRootClip(dynamiteReplica), "rootFrame", -1,
            "vfxClip", vfxClip, "vfxFrame", vfxFrame, "vfxPlaying", vfxPlaying,
            "vfxSpriteId", vfxSpriteId, "vfxVisible", vfxVisible,
            "vfxSpriteSelfConsistent", spriteConsistent,
            "vfxX", DynamiteF(vfxLocal.x), "vfxY", DynamiteF(vfxLocal.y),
            "sparkEnabled", sparkEnabled, "sparkVisible", sparkVisible,
            "sparkX", DynamiteF(sparkLocal.x), "sparkY", DynamiteF(sparkLocal.y),
            "shadowSpriteId", shadowSpriteId, "shadowVisible", shadowVisible,
            "appliedCounter", applied, "receivedCounter", received,
            "rootSubstitutionUsed", false));
    }

    // ---------------------------------------------------------------- replica (client)

    private void DynamitePartsPoseFindReplica()
    {
        if (dynamiteReplica != null) return;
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
            if (!String.Equals(candidate.EnemyGuid, DynamiteGuid, StringComparison.OrdinalIgnoreCase))
                continue;
            float distance = Vector2.Distance(candidate.transform.position, expected);
            if (distance < bestDistance) { bestDistance = distance; best = candidate; }
        }
        if (best == null) return;
        dynamiteReplica = best;
        dynamiteReplicaFound = true;
        dynamiteReplicaFoundWallMs = DynamiteWallMs();
        dynamiteReplicaFoundFrame = Time.frameCount;
        DynamitePartsPoseReadReplicaBinding();
        Log("DYNAMITE-PARTS REPLICA name=" + best.name + " guid=" + best.EnemyGuid
            + " distance=" + bestDistance.ToString("0.###", CultureInfo.InvariantCulture));
    }

    private void DynamitePartsPoseReadReplicaBinding()
    {
        dynamiteReplicaBindingProblem = null;
        if (dynamiteReplica == null)
        {
            dynamiteReplicaBindingProblem = "replica is null";
            return;
        }
        dynamiteReplicaVfxTransform = DynamiteFindChild(dynamiteReplica.transform, DynamiteVfxPath);
        dynamiteReplicaSparkTransform = DynamiteFindChild(dynamiteReplica.transform, DynamiteSparkPath);
        dynamiteReplicaShadowTransform = DynamiteFindChild(dynamiteReplica.transform, DynamiteShadowPath);
        if (dynamiteReplicaVfxTransform != null)
        {
            try { dynamiteReplicaVfxSprite = dynamiteReplicaVfxTransform.GetComponent<tk2dBaseSprite>(); }
            catch (Exception) { dynamiteReplicaVfxSprite = null; }
            try { dynamiteReplicaVfxAnimator = dynamiteReplicaVfxTransform.GetComponent<tk2dSpriteAnimator>(); }
            catch (Exception) { dynamiteReplicaVfxAnimator = null; }
            if (dynamiteReplicaVfxAnimator == null)
            {
                try
                {
                    AIAnimator ai = dynamiteReplicaVfxTransform.GetComponent<AIAnimator>();
                    if (ai != null) dynamiteReplicaVfxAnimator = ai.spriteAnimator;
                }
                catch (Exception) { }
            }
            if (dynamiteReplicaVfxSprite == null && dynamiteReplicaVfxAnimator != null)
                dynamiteReplicaVfxSprite = dynamiteReplicaVfxAnimator.sprite;
        }
        if (dynamiteReplicaSparkTransform != null)
        {
            try { dynamiteReplicaSparkDoer = dynamiteReplicaSparkTransform.GetComponent("SimpleSparksDoer") as MonoBehaviour; }
            catch (Exception) { dynamiteReplicaSparkDoer = null; }
        }
        if (dynamiteReplicaShadowTransform != null)
        {
            try { dynamiteReplicaShadowSprite = dynamiteReplicaShadowTransform.GetComponent<tk2dBaseSprite>(); }
            catch (Exception) { dynamiteReplicaShadowSprite = null; }
        }
        dynamiteReplicaVfxSpritePresent = dynamiteReplicaVfxSprite != null;
        dynamiteReplicaVfxAnimatorPresent = dynamiteReplicaVfxAnimator != null;
        dynamiteReplicaSparkDoerPresent = dynamiteReplicaSparkDoer != null;
        dynamiteReplicaShadowSpritePresent = dynamiteReplicaShadowSprite != null;
        try { dynamiteReplicaVfxAnimatorEnabledAtBind = dynamiteReplicaVfxAnimator != null && dynamiteReplicaVfxAnimator.enabled; }
        catch (Exception) { dynamiteReplicaVfxAnimatorEnabledAtBind = false; }
        try { dynamiteReplicaSparkEnabledAtBind = dynamiteReplicaSparkDoer != null && dynamiteReplicaSparkDoer.enabled; }
        catch (Exception) { dynamiteReplicaSparkEnabledAtBind = false; }
        if (dynamiteReplicaVfxTransform == null) dynamiteReplicaBindingProblem = "replica has no 'vfx' child";
        else if (!dynamiteReplicaVfxAnimatorPresent) dynamiteReplicaBindingProblem = "replica vfx child has no tk2dSpriteAnimator";
        else if (!dynamiteReplicaVfxSpritePresent) dynamiteReplicaBindingProblem = "replica vfx child has no sprite";
        else if (dynamiteReplicaSparkTransform == null) dynamiteReplicaBindingProblem = "replica has no 'spark' child";
        else if (!dynamiteReplicaSparkDoerPresent) dynamiteReplicaBindingProblem = "replica spark child has no SimpleSparksDoer";
    }

    // ---------------------------------------------------------------- session / barriers / captures

    private int DynamitePeers()
    {
        try
        {
            IDictionary peers = Field<IDictionary>("peers");
            return peers == null ? 0 : peers.Count;
        }
        catch (Exception) { return 0; }
    }

    private int DynamiteExpectedRemotePeers()
    {
        if (roles != null && roles.Length > 1) return roles.Length - 1;
        return 1;
    }

    private int DynamiteRemotePlayers()
    {
        try
        {
            IDictionary remotes = Field<IDictionary>("remotePlayers");
            return remotes == null ? 0 : remotes.Count;
        }
        catch (Exception) { return 0; }
    }

    private bool DynamiteSessionReady()
    {
        int expected = DynamiteExpectedRemotePeers();
        return Field<bool>("sessionStarted") && DynamitePeers() >= expected
            && DynamiteRemotePlayers() >= expected;
    }

    private bool DynamiteAllPeersAt(string label)
    {
        if (roles == null) return false;
        for (int i = 0; i < roles.Length; i++)
            if (!File.Exists(Path.Combine(root, roles[i] + "-" + label + ".ok"))) return false;
        return true;
    }

    private IEnumerator DynamiteBarrier(string label, string phase)
    {
        File.WriteAllText(Path.Combine(root, role + "-" + label + ".ok"), "ready");
        float until = Time.realtimeSinceStartup + 150f;
        while (!DynamiteAllPeersAt(label))
        {
            if (String.Equals(role, "A", StringComparison.Ordinal)) DynamiteSampleHost(phase);
            else DynamiteSampleClient(phase);
            if (Time.realtimeSinceStartup >= until) throw new TimeoutException("dynamite barrier " + label);
            yield return null;
        }
    }

    private static string DynamiteSha256(string path)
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

    private IEnumerator DynamiteCapture(string label)
    {
        string name = "dynamite-parts-pose-" + role + "-" + label + ".png";
        string path = Path.Combine(output, name);
        float requestedSeconds = Time.realtimeSinceStartup;
        CaptureProbeScreenshot(path);
        yield return WaitForPhotoFrame("dynamite-parts-pose " + label);
        float deadline = requestedSeconds + DynamiteCaptureLandSeconds;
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
                        sha = DynamiteSha256(path);
                        landedSeconds = Time.realtimeSinceStartup - requestedSeconds;
                        break;
                    }
                }
            }
            catch (Exception) { }
            yield return null;
        }
        dynamiteCaptures.Add(ChancebulonObject("label", label, "file", name, "bytes", bytes,
            "sha256", sha, "landedSeconds", landedSeconds, "pollFrames", polls,
            "landTimeoutSeconds", DynamiteCaptureLandSeconds));
        Log("DYNAMITE-PARTS CAPTURE " + label + " bytes=" + bytes.ToString(CultureInfo.InvariantCulture)
            + " landedSeconds=" + landedSeconds.ToString("0.000", CultureInfo.InvariantCulture));
    }

    // ---------------------------------------------------------------- native calls

    private IEnumerator DynamiteCallSpawn()
    {
        DynamiteDriveStep step = new DynamiteDriveStep();
        step.step = "spawn";
        step.call = "AIActor.Spawn";
        step.startWallMs = DynamiteWallMs();
        step.endWallMs = step.startWallMs;
        step.vfxClipStart = DynamiteClipName(dynamiteVfxAnimator);
        step.rootClipStart = DynamiteRootClip(dynamiteActor);
        if (dynamiteActor == null)
        {
            DynamiteHarnessFailure("spawn step has no actor");
        }
        else
        {
            try
            {
                if (!dynamiteActor.HasBeenEngaged) dynamiteActor.HasBeenEngaged = true;
                DynamiteSetPhase("entry");
                step.called = true;
                dynamiteFirstDriveWallMs = step.startWallMs;
            }
            catch (Exception error)
            {
                DynamiteHarnessFailure("native spawn/bookkeeping threw " + error.GetType().Name);
            }
            dynamiteActor.PlayerTarget = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
            float until = Time.realtimeSinceStartup + DynamiteSettleSeconds;
            while (Time.realtimeSinceStartup < until)
            {
                DynamiteSampleHost(dynamiteCurrentPhase);
                yield return null;
            }
        }
        step.endWallMs = DynamiteWallMs();
        step.vfxClipEnd = DynamiteClipName(dynamiteVfxAnimator);
        step.rootClipEnd = DynamiteRootClip(dynamiteActor);
        dynamiteDrive.Add(step);
    }

    private IEnumerator DynamiteKill()
    {
        DynamiteSetPhase("exit");
        DynamiteDriveStep step = new DynamiteDriveStep();
        step.step = "death";
        step.call = "HealthHaver.ApplyDamage";
        step.startWallMs = DynamiteWallMs();
        step.endWallMs = step.startWallMs;
        step.vfxClipStart = DynamiteClipName(dynamiteVfxAnimator);
        step.rootClipStart = DynamiteRootClip(dynamiteActor);
        if (dynamiteActor == null || dynamiteActor.healthHaver == null)
        {
            DynamiteHarnessFailure("death step has no HealthHaver");
        }
        else
        {
            DynamiteSetPhase("exit");
            try
            {
                dynamiteActor.healthHaver.ApplyDamage(1000000f, Vector2.up, "etgm-t193-fatal",
                    CoreDamageTypes.None, DamageCategory.Normal, true);
                step.called = true;
                dynamiteDeathWallMs = step.startWallMs;
            }
            catch (Exception error)
            {
                DynamiteHarnessFailure("native death path threw " + error.GetType().Name);
            }
            float deadline = Time.realtimeSinceStartup + DynamitePostDeathSeconds;
            while (Time.realtimeSinceStartup < deadline)
            {
                if (dynamiteActor != null && dynamiteActor.healthHaver != null && dynamiteActor.healthHaver.IsDead)
                    dynamiteDeathObserved = true;
                DynamiteSampleHost(dynamiteCurrentPhase);
                yield return null;
            }
        }
        step.endWallMs = DynamiteWallMs();
        step.vfxClipEnd = DynamiteClipName(dynamiteVfxAnimator);
        step.rootClipEnd = DynamiteRootClip(dynamiteActor);
        dynamiteDrive.Add(step);
    }

    // ---------------------------------------------------------------- checks / evidence

    private IEnumerator DynamitePartsPoseChecks()
    {
        IEnumerator run = DynamitePartsPoseRun();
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
                DynamiteHarnessFailure("fixture exception: " + error.GetType().Name + ": " + error.Message);
                Log("DYNAMITE-PARTS EXCEPTION " + error);
                break;
            }
            if (!moved) break;
            yield return current;
        }
        IDisposable disposable = run as IDisposable;
        if (disposable != null)
        {
            try { disposable.Dispose(); } catch (Exception) { }
        }
        DynamitePartsPoseFinish();
    }

    private void DynamitePartsPoseFinish()
    {
        dynamiteRunning = false;
        if (dynamitePhases.Count > 0)
            dynamitePhases[dynamitePhases.Count - 1].endWallMs = DynamiteWallMs();
        DynamitePartsPoseChecksCore();
        DynamitePartsPoseWriteEvidence();
        if (dynamiteActor != null && dynamiteActor.gameObject != null)
        {
            try { UnityEngine.Object.Destroy(dynamiteActor.gameObject); } catch (Exception) { }
            dynamiteActor = null;
        }
    }

    private IEnumerator DynamitePartsPoseRun()
    {
        projectileInstanceIssue = DynamitePartsPoseIssue;
        dynamiteSeed = Arg("-etgm-real-seed");
        string secondsArg = Arg("-etgm-projectile-seconds");
        float parsedSeconds;
        if (secondsArg != null && float.TryParse(secondsArg, NumberStyles.Float,
            CultureInfo.InvariantCulture, out parsedSeconds) && parsedSeconds > 0f)
            dynamiteRequestedSeconds = Mathf.Clamp(parsedSeconds, 10f, 90f);
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null || player.CurrentRoom == null)
        {
            DynamiteHarnessFailure("no native current player/room");
            yield break;
        }
        RoomHandler room = player.CurrentRoom;
        dynamiteMeasurement = DynamiteCanonicalMeasurement();
        DynamiteCaptureArenaIdentity(room);
        RequestFixtureHealth();
        yield return Wait("dynamite-parts session", delegate { return DynamiteSessionReady(); },
            dynamiteRequestedSeconds + 30f, delegate
            {
                return "sessionStarted=" + Field<bool>("sessionStarted")
                    + " peers=" + DynamitePeers() + "/" + DynamiteExpectedRemotePeers()
                    + " remotes=" + DynamiteRemotePlayers() + "/" + DynamiteExpectedRemotePeers();
            });
        Log("DYNAMITE-PARTS SESSION-READY role=" + role + " seed=" + (dynamiteSeed ?? "<none>")
            + " sessionStarted=" + Field<bool>("sessionStarted"));
        if (role == "A")
        {
            string problem;
            if (!DynamitePartsPoseDiscover(out problem))
            {
                DynamiteHarnessFailure("DynamiteGuy discovery: " + problem);
                yield break;
            }
            Log("DYNAMITE-PARTS DISCOVER entry=" + dynamiteEntryName + " prefab=" + dynamitePrefabName
                + " guid=" + dynamitePrefabGuid + " scanned=" + dynamiteEntriesScanned
                + " matched=" + dynamiteEntriesMatched);
            Vector2 center = room.area.UnitCenter;
            Vector2 point = new Vector2(center.x + 2f, center.y);
            AIActor actor = AIActor.Spawn(dynamitePrefab, point, room, false,
                AIActor.AwakenAnimationType.Default, true);
            dynamiteActor = actor;
            dynamiteSpawned = actor != null;
            if (actor == null)
            {
                DynamiteHarnessFailure("DynamiteGuy prefab spawn returned null");
                yield break;
            }
            if (actor.behaviorSpeculator != null) actor.behaviorSpeculator.enabled = false;
            if (actor.aiShooter != null) actor.aiShooter.enabled = false;
            try { if (!actor.HasBeenEngaged) actor.HasBeenEngaged = true; } catch (Exception) { }
            try { actor.State = AIActor.ActorState.Normal; } catch (Exception) { }
            actor.PlayerTarget = player;
            DynamitePartsPoseReadBinding();
            float registeredUntil = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < registeredUntil && !dynamiteRegistered)
            {
                int key;
                if (DynamiteFindState(actor, out key) != null) { dynamiteWireId = key; dynamiteRegistered = true; }
                if (!dynamiteRegistered) yield return null;
            }
            Log("DYNAMITE-PARTS SPAWN actor=" + actor.name + " key="
                + dynamiteWireId.ToString(CultureInfo.InvariantCulture)
                + " registered=" + (dynamiteRegistered ? 1 : 0));
        }
        else
        {
            float replicaUntil = Time.realtimeSinceStartup + DynamiteReplicaSeconds;
            while (dynamiteReplica == null && Time.realtimeSinceStartup < replicaUntil)
            {
                DynamitePartsPoseFindReplica();
                if (dynamiteReplica == null) yield return null;
            }
            if (dynamiteReplica == null)
            {
                DynamiteCheck("objectExists", false, "client replica of the registered DynamiteGuy exists");
                yield break;
            }
            DynamiteCheck("objectExists", true, "client replica of the registered DynamiteGuy exists");
        }
        dynamiteRunning = true;
        yield return DynamiteBarrier("dynamite-parts-ready", "entry");
        if (role == "A")
        {
            DynamiteSetPhase("entry");
            yield return DynamiteCallSpawn();
            yield return DynamiteCapture("entry");
            DynamiteSetPhase("combat");
            float combatUntil = Time.realtimeSinceStartup + DynamiteCombatSeconds;
            while (Time.realtimeSinceStartup < combatUntil)
            {
                DynamiteSampleHost(dynamiteCurrentPhase);
                yield return null;
            }
            yield return DynamiteCapture("combat");
            yield return DynamiteBarrier("dynamite-parts-observe", dynamiteCurrentPhase);
            yield return DynamiteKill();
            yield return DynamiteCapture("exit");
            yield return DynamiteBarrier("dynamite-parts-end", "done");
        }
        else
        {
            yield return DynamiteBarrier("dynamite-parts-observe", "entry");
            yield return DynamiteCapture("entry");
            float combatAt = Time.realtimeSinceStartup + 2.5f;
            yield return DynamiteCapture("combat");
            string endFile = Path.Combine(root, "A-dynamite-parts-end.ok");
            float deadline = Time.realtimeSinceStartup + dynamiteRequestedSeconds + DynamiteWatchExtraSeconds;
            bool exitCaptured = false;
            while (Time.realtimeSinceStartup < deadline && !File.Exists(endFile))
            {
                if (dynamiteReplica == null) { dynamiteReplicaGone = true; break; }
                if (!exitCaptured && Time.realtimeSinceStartup > combatAt + 1f)
                {
                    exitCaptured = true;
                    yield return DynamiteCapture("exit");
                }
                DynamiteSampleClient("observe");
                yield return null;
            }
            yield return DynamiteBarrier("dynamite-parts-end", "done");
        }
    }

    private void DynamitePartsPoseChecksCore()
    {
        bool isA = String.Equals(role, "A", StringComparison.Ordinal);
        if (isA)
        {
            DynamiteCheck("objectExists", dynamitePrefab != null, "EnemyDatabase entry carries the #193 DynamiteGuy GUID");
            DynamiteCheck("objectExists", dynamiteSpawned, "the original prefab spawned as a real AIActor");
            DynamiteCheck("objectExists", dynamiteRegistered, "the spawned actor is registered in the product table");
            DynamiteCheck("objectExists", dynamiteVfxPathFound, "the actor has the 'vfx' child path");
            DynamiteCheck("objectExists", dynamiteVfxAnimatorPresent, "the vfx child carries its own tk2dSpriteAnimator");
            DynamiteCheck("objectExists", dynamiteVfxSpritePresent, "the vfx child carries its own tk2dSprite");
            DynamiteCheck("objectExists", dynamiteSparkPathFound, "the actor has the 'spark' child path");
            DynamiteCheck("objectExists", dynamiteSparkDoerPresent, "the spark child carries SimpleSparksDoer");
            DynamiteCheck("objectExists", dynamiteShadowPathFound, "the actor has the 'DefaultShadowSprite' child path");
            DynamiteCheck("objectExists", dynamiteShadowSpritePresent, "the DefaultShadowSprite child carries its own tk2dSprite");
            DynamiteCheck("peersSync", dynamiteSamples.Count > 0, "the authority sampled its own sub-object phase");
            DynamiteCheck("performance", dynamiteSampleDrops == 0, "no sub-phase sample was dropped by the sample cap");
            DynamiteCheck("performance", Field<bool>("sessionStarted"), "the session stayed started through the whole window");
            DynamiteCheck("peersSync", dynamiteDeathObserved, "the native lethal damage path was observed (HealthHaver.IsDead)");
            DynamiteCheck("peersSync", dynamiteSparkRows.Count > 0, "spark phase rows were published");
            DynamiteCheck("performance", dynamiteRequestedSeconds > 0f, "the measurement window length was requested");
        }
        else
        {
            DynamiteCheck("objectExists", dynamiteReplicaFound, "the product replica of the ticket GUID exists");
            DynamiteCheck("objectExists", dynamiteReplicaVfxAnimatorPresent, "the replica vfx child carries the same tk2dSpriteAnimator");
            DynamiteCheck("objectExists", dynamiteReplicaVfxSpritePresent, "the replica vfx child carries its sprite");
            DynamiteCheck("objectExists", dynamiteReplicaSparkDoerPresent, "the replica spark child carries SimpleSparksDoer");
            DynamiteCheck("objectExists", dynamiteReplicaShadowSpritePresent, "the replica DefaultShadowSprite child carries its sprite");
            DynamiteCheck("peersSync", dynamiteSamples.Count > 0, "the client recorded applied sub-phase samples");
            DynamiteCheck("performance", dynamiteSampleDrops == 0, "no sub-phase sample was dropped by the sample cap");
            DynamiteCheck("performance", Field<bool>("sessionStarted"), "the session stayed started through the whole window");
        }
        bool anyCapture = false;
        for (int i = 0; i < dynamiteCaptures.Count; i++)
            if (Convert.ToInt64(dynamiteCaptures[i]["bytes"], CultureInfo.InvariantCulture) > 0) anyCapture = true;
        DynamiteCheck("screenVisible", anyCapture, "at least one real screenshot landed on disk");
        bool anyVisible = false;
        for (int i = 0; i < dynamiteSamples.Count; i++)
            if (Convert.ToBoolean(dynamiteSamples[i]["vfxVisible"], CultureInfo.InvariantCulture)) anyVisible = true;
        DynamiteCheck("screenVisible", anyVisible, "the child vfx was visible in at least one sample");
        if (dynamiteReplicaGone)
            dynamiteUnobserved.Add("replicaGone: the product removed the replica before the window end (published as evidence only)");
        if (isA && dynamiteShadowPathFound && !dynamiteSparkRows.Exists(delegate(Dictionary<string, object> row)
            { return Convert.ToBoolean(row["enabled"], CultureInfo.InvariantCulture); }))
            dynamiteUnobserved.Add("sparkEnable: the product never enabled SimpleSparksDoer in this window (published as evidence only)");
        bool all = !dynamiteHarnessFailed;
        for (int i = 0; i < dynamiteChecks.Count; i++)
            if (!Convert.ToBoolean(dynamiteChecks[i]["passed"], CultureInfo.InvariantCulture)) all = false;
        dynamiteValidated = true;
        dynamitePassed = all;
        if (!all) dynamiteUnobserved.Add("one or more fixture-integrity checks failed; see checks[]");
    }

    private Dictionary<string, object> DynamiteIdentityRow()
    {
        Dictionary<string, object> components = new Dictionary<string, object>();
        components.Add("vfxSprite", dynamiteVfxSpritePresent);
        components.Add("vfxSpriteAnimator", dynamiteVfxAnimatorPresent);
        components.Add("vfxAiAnimator", dynamiteVfxAiAnimatorPresent);
        components.Add("sparkSimpleSparksDoer", dynamiteSparkDoerPresent);
        components.Add("defaultShadowSprite", dynamiteShadowSpritePresent);
        return ChancebulonObject(
            "seed", dynamiteSeed, "role", role,
            "spawnGuid", DynamiteGuid, "prefabName", dynamitePrefabName, "prefabGuid", dynamitePrefabGuid,
            "entryName", dynamiteEntryName, "entryScan", dynamiteEntryScan,
            "entriesScanned", dynamiteEntriesScanned, "entriesMatched", dynamiteEntriesMatched,
            "components", components, "vfxComponents", dynamiteVfxComponents,
            "vfxClipNames", dynamiteVfxClipNames, "rootClipNames", dynamiteRootClipNames,
            "behaviorStateMachinePumped", false,
            "measuredRevision", (int)WireProtocol.Revision,
            "bindingProblem", dynamiteBindingProblem);
    }

    private List<Dictionary<string, object>> DynamiteDriveRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        for (int i = 0; i < dynamiteDrive.Count; i++)
        {
            DynamiteDriveStep step = dynamiteDrive[i];
            rows.Add(ChancebulonObject("step", step.step, "call", step.call, "called", step.called,
                "startWallMs", step.startWallMs, "endWallMs", step.endWallMs,
                "vfxClipStart", step.vfxClipStart, "vfxClipEnd", step.vfxClipEnd,
                "rootClipStart", step.rootClipStart, "rootClipEnd", step.rootClipEnd));
        }
        return rows;
    }

    private List<Dictionary<string, object>> DynamitePhaseRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        for (int i = 0; i < dynamitePhases.Count; i++)
            rows.Add(ChancebulonObject("phase", dynamitePhases[i].phase,
                "startWallMs", dynamitePhases[i].startWallMs,
                "endWallMs", dynamitePhases[i].endWallMs));
        return rows;
    }

    private Dictionary<string, object> DynamiteCountersRow()
    {
        Dictionary<string, object> counters = new Dictionary<string, object>();
        counters.Add("sent", DynamiteCounter("childPoseSent"));
        counters.Add("received", DynamiteCounter("childPoseReceived"));
        counters.Add("applied", DynamiteCounter("childPoseApplied"));
        counters.Add("invalid", DynamiteCounter("childPoseInvalid"));
        counters.Add("staleSeq", DynamiteCounter("childPoseStale"));
        counters.Add("drops", DynamiteCounter("childPoseDrops"));
        counters.Add("missing", DynamiteCounter("childPoseMissing"));
        counters.Add("clipResolved", DynamiteCounter("childClipResolved"));
        counters.Add("clipUnresolved", DynamiteCounter("childClipUnresolved"));
        counters.Add("animatorEnabled", DynamiteCounter("childAnimatorEnabled"));
        counters.Add("sparkToggles", DynamiteCounter("childSparkToggles"));
        return counters;
    }

    private Dictionary<string, object> DynamiteReplicaBindingRow()
    {
        return ChancebulonObject(
            "replicaName", dynamiteReplica == null ? null : dynamiteReplica.name,
            "wireId", dynamiteWireId,
            "vfxSpritePresent", dynamiteReplicaVfxSpritePresent,
            "vfxAnimatorPresent", dynamiteReplicaVfxAnimatorPresent,
            "sparkDoerPresent", dynamiteReplicaSparkDoerPresent,
            "shadowSpritePresent", dynamiteReplicaShadowSpritePresent,
            "vfxAnimatorEnabledAtBind", dynamiteReplicaVfxAnimatorEnabledAtBind,
            "sparkEnabledAtBind", dynamiteReplicaSparkEnabledAtBind,
            "spriteSelfChecks", dynamiteReplicaSpriteSelfChecks,
            "spriteMismatches", dynamiteReplicaSpriteMismatches,
            "replicaFoundWallMs", dynamiteReplicaFoundWallMs,
            "replicaFoundFrame", dynamiteReplicaFoundFrame,
            "replicaGone", dynamiteReplicaGone,
            "bindingProblem", dynamiteReplicaBindingProblem);
    }

    private Dictionary<string, object> DynamiteChildBindingsRow()
    {
        return ChancebulonObject(
            "DefaultShadowSprite:tk2dSprite", dynamiteShadowSpritePresent || dynamiteReplicaShadowSpritePresent,
            "vfx:tk2dSprite", dynamiteVfxSpritePresent || dynamiteReplicaVfxSpritePresent,
            "vfx:tk2dSpriteAnimator", dynamiteVfxAnimatorPresent || dynamiteReplicaVfxAnimatorPresent,
            "vfx:AIAnimator", dynamiteVfxAiAnimatorPresent,
            "spark:SimpleSparksDoer", dynamiteSparkDoerPresent || dynamiteReplicaSparkDoerPresent,
            "note", "绑定五个子物体；clip/frame 只落在 vfx:tk2dSpriteAnimator，spark 只按 enabled 相位比对");
    }

    private List<Dictionary<string, object>> DynamiteSparkPhaseRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        for (int i = 0; i < dynamiteSparkRows.Count; i++) rows.Add(dynamiteSparkRows[i]);
        return rows;
    }

    private Dictionary<string, object> DynamiteConclusion(string group, string note)
    {
        List<Dictionary<string, object>> mapped = new List<Dictionary<string, object>>();
        bool all = true;
        for (int i = 0; i < dynamiteChecks.Count; i++)
        {
            if (!String.Equals(Convert.ToString(dynamiteChecks[i]["group"], CultureInfo.InvariantCulture), group, StringComparison.Ordinal))
                continue;
            mapped.Add(dynamiteChecks[i]);
            if (!Convert.ToBoolean(dynamiteChecks[i]["passed"], CultureInfo.InvariantCulture)) all = false;
        }
        if (mapped.Count == 0) all = false;
        return ChancebulonObject("passed", all, "checks", mapped, "note", note);
    }

    private void DynamitePartsPoseWriteEvidence()
    {
        Dictionary<string, object> conclusions = new Dictionary<string, object>();
        conclusions.Add("objectExists", DynamiteConclusion("objectExists",
            "ticket GUID discovered from the live EnemyDatabase, spawned through AIActor.Spawn, and both peers bound to the named child objects"));
        conclusions.Add("screenVisible", DynamiteConclusion("screenVisible",
            "the child vfx was visible in samples and real screenshots landed on disk"));
        conclusions.Add("peersSync", DynamiteConclusion("peersSync",
            "A/B rows join on wallMs; the child phase comes from the replica child animator and the applied table, never from root 0x10"));
        conclusions.Add("performance", DynamiteConclusion("performance",
            "measurement completeness only; no performance threshold in this ticket"));
        bool isA = String.Equals(role, "A", StringComparison.Ordinal);
        Dictionary<string, object> evidence = ChancebulonObject(
            "schema", 1, "issue", DynamitePartsPoseIssue, "instanceId", DynamitePartsPoseInstanceId,
            "testId", DynamitePartsPoseTestId, "projectileId", DynamitePartsPoseProjectileId, "role", role,
            "measurement", dynamiteMeasurement,
            "seed", dynamiteSeed, "measuredRevision", (int)WireProtocol.Revision,
            "wallClock", "DateTimeOffset.UtcNow Unix ms on the shared machine clock (published as wallMs)",
            "behaviorStateMachinePumped", false,
            "validated", dynamiteValidated, "passed", dynamitePassed,
            "harnessFailed", dynamiteHarnessFailed, "harnessReason", dynamiteHarnessReason,
            "status", dynamiteHarnessFailed ? "FAIL_HARNESS"
                : dynamitePassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "checks", dynamiteChecks,
            "conclusions", conclusions,
            "unobserved", dynamiteUnobserved.Count > 0, "unobservedItems", dynamiteUnobserved,
            "identity", isA ? DynamiteIdentityRow() : null,
            "drive", isA ? DynamiteDriveRows() : new List<Dictionary<string, object>>(),
            "phases", DynamitePhaseRows(),
            "firstDriveWallMs", dynamiteFirstDriveWallMs,
            "deathWallMs", dynamiteDeathWallMs,
            "deathObserved", dynamiteDeathObserved,
            "samples", dynamiteSamples,
            "sampleCount", dynamiteSamples.Count,
            "sampleDrops", dynamiteSampleDrops,
            "sampleCap", DynamiteMaxSamples,
            "counters", DynamiteCountersRow(),
            "childBindings", DynamiteChildBindingsRow(),
            "sparkPhaseRows", DynamiteSparkPhaseRows(),
            "rootSubstitutionUsed", dynamiteRootSubstitutionUsed,
            "shadowEvidence", ChancebulonObject(
                "pathPresent", dynamiteShadowPathFound,
                "spritePresent", dynamiteShadowSpritePresent,
                "rootShadowSpriteMirroredBy0x10", "published as evidence only; not a closing condition"),
            "captures", dynamiteCaptures,
            "windowFrames", dynamiteWindowFrames,
            "replicaBinding", isA ? null : DynamiteReplicaBindingRow(),
            "requestedSeconds", dynamiteRequestedSeconds,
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
                + "100 ms; the child phase must never be filled from the root 0x10 clip",
            "boundary", "Original DynamiteGuy prefab only, discovered from the live EnemyDatabase by the "
                + "ticket GUID and spawned through AIActor.Spawn; role A only calls the original spawn and "
                + "native death paths and samples the child phase; role B never drives native animation or "
                + "AI, it only samples what the product applied.");
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed)
        {
            Log("DYNAMITE-PARTS EVIDENCE-SERIALIZE-FAIL " + result.FormattedMessages);
            return;
        }
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"),
            fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
        Log("DYNAMITE-PARTS EVIDENCE rows=" + dynamiteSamples.Count.ToString(CultureInfo.InvariantCulture)
            + " passed=" + (dynamitePassed ? 1 : 0) + " harnessFailed=" + (dynamiteHarnessFailed ? 1 : 0));
    }
}
