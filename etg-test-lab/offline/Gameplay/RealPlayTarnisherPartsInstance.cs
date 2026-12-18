// #203 native fixture: Tarnisher's own sub-object phase (the `vfx` child's tk2dSpriteAnimator +
// the `shadow` child's tk2dSprite) is independent of the root body. The fixture proves the
// product's additive 0xC3 channel end to end on two real peers:
//   * Role A (authority) discovers the prefab from the live EnemyDatabase by the ticket GUID
//     (475c20c1fd474dfbad54954e7cba29c1), spawns it, reads the live ConsumeTargetBehavior
//     animation names and the vfx/shadow binding truth from the spawned actor, then only calls the
//     original root AIAnimator entries (PlayUntilCancelled / PlayUntilFinished) with those live
//     names plus the native death path. The behaviour state machine is never pumped
//     (behaviourSpeculator stays disabled); every call is recorded in the drive table.
//   * Role B (client) finds the product's replica and records what the product actually applied.
// Rows join on the shared wall clock (one machine, one process pair): every A sample within
// +-100 ms of a B sample must agree on the vfx clip name, frame (<=2), visibility, shadow
// spriteId/visibility and the quantized local transforms, and the vfx phase must never be
// replaced by the root 0x10 clip.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Dungeonator;
using EtgMultiplayer;
using FullSerializer;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string TarnisherPartsPoseInstanceId = "tarnisher-parts-pose";
    private const string TarnisherPartsPoseProjectileId = "PRJ-ENEMY-PRESENTATION-TARNISHER-PARTS-POSE";
    private const int TarnisherPartsPoseIssue = 203;
    private const string TarnisherGuid = "475c20c1fd474dfbad54954e7cba29c1";
    private const string TarnisherVfxPath = "vfx";
    private const string TarnisherShadowPath = "shadow";
    private const int TarnisherMaxSamples = 24000;
    private const int TarnisherStepFrames = 45;
    private const float TarnisherSettleSeconds = 1.5f;
    private const float TarnisherReplicaSeconds = 90f;
    private const float TarnisherPostDeathSeconds = 8f;
    private const float TarnisherWatchExtraSeconds = 45f;

    private bool TarnisherPartsMode { get { return projectileInstanceId == TarnisherPartsPoseInstanceId; } }

    private sealed class TarnisherDriveStep
    {
        public string step;
        public string liveField;
        public string liveValue;
        public string call;
        public bool called;
        public long startWallMs;
        public long endWallMs;
        public string rootClipStart;
        public string rootClipEnd;
        public string vfxClipStart;
        public string vfxClipEnd;
    }

    private sealed class TarnisherPhaseRow
    {
        public string phase;
        public long startWallMs;
        public long endWallMs;
    }

    private bool tarnisherRunning;
    private bool tarnisherSpawned, tarnisherRegistered, tarnisherReplicaFound, tarnisherReplicaGone;
    private bool tarnisherHarnessFailed;
    private string tarnisherHarnessReason;
    private bool tarnisherValidated, tarnisherPassed;
    private string tarnisherSeed;
    private int tarnisherSampleDrops;
    private string tarnisherCurrentPhase = "startup";
    private string tarnisherBindingProblem;

    // Authority side.
    private AIActor tarnisherPrefab;
    private AIActor tarnisherActor;
    private string tarnisherEntryName, tarnisherPrefabName, tarnisherPrefabGuid;
    private int tarnisherEntriesScanned, tarnisherEntriesMatched;
    private readonly List<string> tarnisherEntryScan = new List<string>();
    private bool tarnisherVfxPathFound, tarnisherVfxSpritePresent, tarnisherVfxAnimatorPresent,
        tarnisherVfxAiAnimatorPresent, tarnisherRootChildAnimatorLink, tarnisherShadowPathFound,
        tarnisherShadowSpritePresent, tarnisherShadowIsShadowObject, tarnisherBehaviorFound;
    private string tarnisherLiveTell, tarnisherLiveMove, tarnisherLiveGrab, tarnisherLiveMiss, tarnisherLiveGrabFinish;
    private string tarnisherVfxComponents, tarnisherVfxClipNames, tarnisherRootClipNames;
    private int tarnisherChildAnimatorCount = -1;
    private Transform tarnisherVfxTransform, tarnisherShadowTransform;
    private tk2dSpriteAnimator tarnisherVfxAnimator, tarnisherRootAnimator;
    private tk2dBaseSprite tarnisherVfxSprite, tarnisherShadowSprite;
    private AIAnimator tarnisherVfxAi;
    private readonly List<TarnisherDriveStep> tarnisherDrive = new List<TarnisherDriveStep>();
    private readonly List<TarnisherPhaseRow> tarnisherPhases = new List<TarnisherPhaseRow>();
    private long tarnisherFirstDriveWallMs;
    private long tarnisherDeathWallMs;
    private bool tarnisherDeathObserved;
    private float tarnisherRequestedSeconds = 20f;

    // Client side.
    private AIActor tarnisherReplica;
    private int tarnisherWireId = -1;
    private long tarnisherReplicaFoundWallMs;
    private int tarnisherReplicaFoundFrame = -1;
    private Transform tarnisherReplicaVfxTransform, tarnisherReplicaShadowTransform;
    private tk2dSpriteAnimator tarnisherReplicaVfxAnimator;
    private tk2dBaseSprite tarnisherReplicaVfxSprite, tarnisherReplicaShadowSprite;
    private AIAnimator tarnisherReplicaVfxAi;
    private bool tarnisherReplicaVfxSpritePresent, tarnisherReplicaVfxAnimatorPresent,
        tarnisherReplicaShadowSpritePresent, tarnisherReplicaVfxAiPresent;
    private bool tarnisherReplicaVfxAnimatorEnabledAtBind, tarnisherReplicaVfxAiEnabledAtBind;
    private string tarnisherReplicaBindingProblem;
    private long tarnisherReplicaSpriteSelfChecks, tarnisherReplicaSpriteMismatches;

    private readonly List<Dictionary<string, object>> tarnisherSamples = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> tarnisherChecks = new List<Dictionary<string, object>>();
    private readonly List<string> tarnisherUnobserved = new List<string>();

    private static readonly DateTime TarnisherWallEpoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static long TarnisherWallMs()
    {
        return (long)(DateTime.UtcNow - TarnisherWallEpoch).TotalMilliseconds;
    }

    private void TarnisherCheck(bool passed, string name)
    {
        tarnisherChecks.Add(ChancebulonObject("passed", passed, "name", name));
        Log("TARNISHER-PARTS CHECK " + (passed ? "PASS" : "FAIL") + " " + name);
    }

    private void TarnisherHarnessFailure(string reason)
    {
        if (tarnisherHarnessFailed) return;
        tarnisherHarnessFailed = true;
        tarnisherHarnessReason = reason;
        Log("TARNISHER-PARTS HARNESS-FAIL " + reason);
    }

    private static string TarnisherF(float value)
    {
        return value.ToString("0.######", CultureInfo.InvariantCulture);
    }

    // ---------------------------------------------------------------- discovery / binding truth

    private bool TarnisherPartsPoseDiscover(out string problem)
    {
        problem = null;
        tarnisherPrefab = null;
        tarnisherEntryScan.Clear();
        tarnisherEntriesScanned = 0;
        tarnisherEntriesMatched = 0;
        if (EnemyDatabase.Instance == null)
        {
            problem = "EnemyDatabase is not available.";
            return false;
        }
        List<KeyValuePair<string, AIActor>> matches = new List<KeyValuePair<string, AIActor>>();
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null) continue;
            tarnisherEntriesScanned++;
            string guid = null;
            try { guid = entry.myGuid; } catch (Exception) { guid = null; }
            AIActor prefab = null;
            try { prefab = entry.GetPrefab<AIActor>(); } catch (Exception) { prefab = null; }
            string prefabGuid = prefab == null ? null : prefab.EnemyGuid;
            bool guidMatch = String.Equals(guid, TarnisherGuid, StringComparison.OrdinalIgnoreCase)
                || String.Equals(prefabGuid, TarnisherGuid, StringComparison.OrdinalIgnoreCase);
            if (!guidMatch || prefab == null) continue;
            tarnisherEntriesMatched++;
            matches.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
            tarnisherEntryScan.Add(entry.name + "(guid=" + guid + ", prefabGuid=" + prefabGuid + ")");
        }
        if (matches.Count == 0)
        {
            problem = "no EnemyDatabase entry carries the #203 Tarnisher GUID " + TarnisherGuid;
            return false;
        }
        matches.Sort(delegate(KeyValuePair<string, AIActor> left, KeyValuePair<string, AIActor> right)
        {
            return String.CompareOrdinal(left.Key, right.Key);
        });
        tarnisherEntryName = matches[0].Key;
        tarnisherPrefab = matches[0].Value;
        tarnisherPrefabName = tarnisherPrefab.name;
        tarnisherPrefabGuid = tarnisherPrefab.EnemyGuid;
        if (matches.Count > 1)
            Log("TARNISHER-PARTS DISCOVER multiple matches=" + matches.Count + " chose=" + tarnisherEntryName);
        return true;
    }

    private static object TarnisherBehaviorField(object owner, string name)
    {
        try { return Member<object>(owner, name); } catch (Exception) { return null; }
    }

    private static ConsumeTargetBehavior TarnisherFindConsumeBehavior(object behavior, int depth)
    {
        if (behavior == null || depth > 3) return null;
        ConsumeTargetBehavior consume = behavior as ConsumeTargetBehavior;
        if (consume != null) return consume;
        AttackBehaviorGroup group = behavior as AttackBehaviorGroup;
        if (group == null || group.AttackBehaviors == null) return null;
        for (int i = 0; i < group.AttackBehaviors.Count; i++)
        {
            object nested = TarnisherBehaviorField(group.AttackBehaviors[i], "Behavior");
            ConsumeTargetBehavior found = TarnisherFindConsumeBehavior(nested, depth + 1);
            if (found != null) return found;
        }
        return null;
    }

    private static ConsumeTargetBehavior TarnisherFindConsumeBehavior(AIActor actor)
    {
        if (actor == null || actor.behaviorSpeculator == null || actor.behaviorSpeculator.AttackBehaviors == null)
            return null;
        List<AttackBehaviorBase> attacks = actor.behaviorSpeculator.AttackBehaviors;
        for (int i = 0; i < attacks.Count; i++)
        {
            ConsumeTargetBehavior found = TarnisherFindConsumeBehavior(attacks[i], 0);
            if (found != null) return found;
        }
        return null;
    }

    private static Transform TarnisherFindChild(Transform rootTransform, string path)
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

    private void TarnisherPartsPoseReadBinding()
    {
        tarnisherBindingProblem = null;
        if (tarnisherActor == null)
        {
            tarnisherBindingProblem = "spawned actor is null";
            return;
        }
        tarnisherVfxTransform = TarnisherFindChild(tarnisherActor.transform, TarnisherVfxPath);
        tarnisherVfxPathFound = tarnisherVfxTransform != null;
        tarnisherShadowTransform = TarnisherFindChild(tarnisherActor.transform, TarnisherShadowPath);
        tarnisherShadowPathFound = tarnisherShadowTransform != null;
        if (tarnisherVfxTransform != null)
        {
            try { tarnisherVfxSprite = tarnisherVfxTransform.GetComponent<tk2dBaseSprite>(); }
            catch (Exception) { tarnisherVfxSprite = null; }
            try { tarnisherVfxAnimator = tarnisherVfxTransform.GetComponent<tk2dSpriteAnimator>(); }
            catch (Exception) { tarnisherVfxAnimator = null; }
            try { tarnisherVfxAi = tarnisherVfxTransform.GetComponent<AIAnimator>(); }
            catch (Exception) { tarnisherVfxAi = null; }
            if (tarnisherVfxAnimator == null && tarnisherVfxAi != null)
                tarnisherVfxAnimator = tarnisherVfxAi.spriteAnimator;
            if (tarnisherVfxSprite == null && tarnisherVfxAnimator != null)
                tarnisherVfxSprite = tarnisherVfxAnimator.sprite;
        }
        tarnisherVfxSpritePresent = tarnisherVfxSprite != null;
        tarnisherVfxAnimatorPresent = tarnisherVfxAnimator != null;
        tarnisherVfxAiAnimatorPresent = tarnisherVfxAi != null;
        tarnisherVfxComponents = (tarnisherVfxSprite == null ? "no-sprite" : tarnisherVfxSprite.GetType().Name)
            + "," + (tarnisherVfxAnimator == null ? "no-animator" : "tk2dSpriteAnimator")
            + "," + (tarnisherVfxAi == null ? "no-ai" : "AIAnimator");
        tarnisherChildAnimatorCount = (tarnisherVfxAnimatorPresent ? 1 : 0) + (tarnisherVfxAiAnimatorPresent ? 1 : 0);
        AIAnimator rootAi = null;
        try { rootAi = tarnisherActor.aiAnimator; } catch (Exception) { rootAi = null; }
        AIAnimator rootChild = rootAi == null ? null : rootAi.ChildAnimator;
        tarnisherRootChildAnimatorLink = rootChild != null && tarnisherVfxAi != null
            && (ReferenceEquals(rootChild, tarnisherVfxAi) || rootChild.gameObject == tarnisherVfxAi.gameObject);
        if (tarnisherShadowTransform != null)
        {
            try { tarnisherShadowSprite = tarnisherShadowTransform.GetComponent<tk2dBaseSprite>(); }
            catch (Exception) { tarnisherShadowSprite = null; }
        }
        tarnisherShadowSpritePresent = tarnisherShadowSprite != null;
        GameObject shadowObject = null;
        try { shadowObject = tarnisherActor.ShadowObject; } catch (Exception) { shadowObject = null; }
        tarnisherShadowIsShadowObject = shadowObject != null && tarnisherShadowTransform != null
            && (shadowObject == tarnisherShadowTransform.gameObject
                || shadowObject.transform == tarnisherShadowTransform
                || shadowObject.transform.IsChildOf(tarnisherShadowTransform));
        try { tarnisherRootAnimator = tarnisherActor.spriteAnimator; } catch (Exception) { tarnisherRootAnimator = null; }
        ConsumeTargetBehavior consume = TarnisherFindConsumeBehavior(tarnisherActor);
        tarnisherBehaviorFound = consume != null;
        if (consume != null)
        {
            tarnisherLiveTell = consume.TellAnim;
            tarnisherLiveMove = consume.MoveAnim;
            tarnisherLiveGrab = consume.GrabAnim;
            tarnisherLiveMiss = consume.MissAnim;
            tarnisherLiveGrabFinish = consume.GrabFinishAnim;
        }
        List<string> vfxNames = new List<string>();
        if (tarnisherVfxAnimator != null && tarnisherVfxAnimator.Library != null
            && tarnisherVfxAnimator.Library.clips != null)
        {
            tk2dSpriteAnimationClip[] clips = tarnisherVfxAnimator.Library.clips;
            for (int i = 0; i < clips.Length; i++)
                if (clips[i] != null && clips[i].name != null) vfxNames.Add(clips[i].name);
        }
        tarnisherVfxClipNames = String.Join(",", vfxNames.ToArray());
        List<string> rootNames = new List<string>();
        if (tarnisherRootAnimator != null && tarnisherRootAnimator.Library != null
            && tarnisherRootAnimator.Library.clips != null)
        {
            tk2dSpriteAnimationClip[] clips = tarnisherRootAnimator.Library.clips;
            for (int i = 0; i < clips.Length; i++)
                if (clips[i] != null && clips[i].name != null) rootNames.Add(clips[i].name);
        }
        tarnisherRootClipNames = String.Join(",", rootNames.ToArray());
        if (!tarnisherVfxPathFound) tarnisherBindingProblem = "the spawned actor has no 'vfx' child";
        else if (!tarnisherVfxAnimatorPresent) tarnisherBindingProblem = "the vfx child carries no tk2dSpriteAnimator";
        else if (!tarnisherVfxSpritePresent) tarnisherBindingProblem = "the vfx child carries no sprite";
        else if (!tarnisherShadowPathFound) tarnisherBindingProblem = "the spawned actor has no 'shadow' child";
        else if (!tarnisherShadowSpritePresent) tarnisherBindingProblem = "the shadow child carries no sprite";
        else if (!tarnisherBehaviorFound) tarnisherBindingProblem = "the spawned actor carries no ConsumeTargetBehavior";
    }

    // ---------------------------------------------------------------- sampling

    private void TarnisherSetPhase(string phase)
    {
        if (String.Equals(tarnisherCurrentPhase, phase, StringComparison.Ordinal)) return;
        if (tarnisherPhases.Count > 0)
        {
            TarnisherPhaseRow last = tarnisherPhases[tarnisherPhases.Count - 1];
            last.endWallMs = TarnisherWallMs();
        }
        TarnisherPhaseRow row = new TarnisherPhaseRow();
        row.phase = phase;
        row.startWallMs = TarnisherWallMs();
        row.endWallMs = row.startWallMs;
        tarnisherPhases.Add(row);
        tarnisherCurrentPhase = phase;
    }

    private static string TarnisherClipName(tk2dSpriteAnimator animator)
    {
        try
        {
            if (animator == null) return null;
            tk2dSpriteAnimationClip clip = animator.CurrentClip;
            return clip == null ? null : clip.name;
        }
        catch (Exception) { return null; }
    }

    private static string TarnisherRootClip(AIActor actor)
    {
        if (actor == null) return null;
        return TarnisherClipName(actor.spriteAnimator);
    }

    private object TarnisherFindState(AIActor actor, out int key)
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

    private void TarnisherSampleHost(string phase)
    {
        if (!tarnisherRunning || tarnisherActor == null) return;
        if (tarnisherSamples.Count >= TarnisherMaxSamples) { tarnisherSampleDrops++; return; }
        long wallMs = TarnisherWallMs();
        int rootFrame = -1;
        try { rootFrame = tarnisherRootAnimator == null ? -1 : tarnisherRootAnimator.CurrentFrame; }
        catch (Exception) { rootFrame = -1; }
        string vfxClip = TarnisherClipName(tarnisherVfxAnimator);
        int vfxFrame = -1;
        bool vfxPlaying = false;
        try
        {
            if (tarnisherVfxAnimator != null)
            {
                vfxFrame = tarnisherVfxAnimator.CurrentFrame;
                vfxPlaying = tarnisherVfxAnimator.Playing;
            }
        }
        catch (Exception) { }
        bool vfxVisible = false;
        int vfxSpriteId = -1;
        try
        {
            if (tarnisherVfxSprite != null)
            {
                vfxSpriteId = tarnisherVfxSprite.spriteId;
                vfxVisible = tarnisherVfxSprite.renderer != null && tarnisherVfxSprite.renderer.enabled
                    && tarnisherVfxSprite.gameObject.activeInHierarchy;
            }
        }
        catch (Exception) { }
        bool shadowVisible = false;
        int shadowSpriteId = -1;
        try
        {
            if (tarnisherShadowSprite != null)
            {
                shadowSpriteId = tarnisherShadowSprite.spriteId;
                shadowVisible = tarnisherShadowSprite.renderer != null && tarnisherShadowSprite.renderer.enabled
                    && tarnisherShadowSprite.gameObject.activeInHierarchy;
            }
        }
        catch (Exception) { }
        Vector3 vfxLocal = tarnisherVfxTransform == null ? Vector3.zero : tarnisherVfxTransform.localPosition;
        Vector3 vfxEuler = tarnisherVfxTransform == null ? Vector3.zero : tarnisherVfxTransform.localEulerAngles;
        Vector3 vfxScale = tarnisherVfxTransform == null ? Vector3.one : tarnisherVfxTransform.localScale;
        Vector3 shadowLocal = tarnisherShadowTransform == null ? Vector3.zero : tarnisherShadowTransform.localPosition;
        Vector3 shadowEuler = tarnisherShadowTransform == null ? Vector3.zero : tarnisherShadowTransform.localEulerAngles;
        Vector3 shadowScale = tarnisherShadowTransform == null ? Vector3.one : tarnisherShadowTransform.localScale;
        string trigger = null;
        for (int i = tarnisherDrive.Count - 1; i >= 0; i--)
            if (tarnisherDrive[i].called) { trigger = tarnisherDrive[i].liveValue; break; }
        tarnisherSamples.Add(ChancebulonObject(
            "role", "A", "wallMs", wallMs, "frame", Time.frameCount, "phase", phase,
            "rootClip", TarnisherRootClip(tarnisherActor), "rootFrame", rootFrame,
            "vfxClip", vfxClip, "vfxFrame", vfxFrame, "vfxPlaying", vfxPlaying,
            "vfxSpriteId", vfxSpriteId, "vfxVisible", vfxVisible,
            "vfxX", TarnisherF(vfxLocal.x), "vfxY", TarnisherF(vfxLocal.y),
            "vfxAngle", TarnisherF(vfxEuler.z),
            "vfxScaleX", TarnisherF(vfxScale.x), "vfxScaleY", TarnisherF(vfxScale.y),
            "shadowSpriteId", shadowSpriteId, "shadowVisible", shadowVisible,
            "shadowX", TarnisherF(shadowLocal.x), "shadowY", TarnisherF(shadowLocal.y),
            "shadowAngle", TarnisherF(shadowEuler.z),
            "shadowScaleX", TarnisherF(shadowScale.x), "shadowScaleY", TarnisherF(shadowScale.y),
            "childTrigger", trigger));
    }

    private long TarnisherCounter(string name)
    {
        try { return Field<long>(name); } catch (Exception) { return -1; }
    }

    private void TarnisherSampleClient(string phase)
    {
        if (!tarnisherRunning || tarnisherReplica == null) return;
        if (tarnisherSamples.Count >= TarnisherMaxSamples) { tarnisherSampleDrops++; return; }
        long wallMs = TarnisherWallMs();
        int key;
        TarnisherFindState(tarnisherReplica, out key);
        if (key >= 0) tarnisherWireId = key;
        long applied = TarnisherCounter("enemySubPartsApplied");
        long received = TarnisherCounter("enemySubPartsReceived");
        string vfxClip = TarnisherClipName(tarnisherReplicaVfxAnimator);
        int vfxFrame = -1;
        bool vfxPlaying = false;
        try
        {
            if (tarnisherReplicaVfxAnimator != null)
            {
                vfxFrame = tarnisherReplicaVfxAnimator.CurrentFrame;
                vfxPlaying = tarnisherReplicaVfxAnimator.Playing;
            }
        }
        catch (Exception) { }
        bool spriteConsistent = false;
        int vfxSpriteId = -1;
        bool vfxVisible = false;
        try
        {
            if (tarnisherReplicaVfxSprite != null)
            {
                vfxSpriteId = tarnisherReplicaVfxSprite.spriteId;
                vfxVisible = tarnisherReplicaVfxSprite.renderer != null
                    && tarnisherReplicaVfxSprite.renderer.enabled
                    && tarnisherReplicaVfxSprite.gameObject.activeInHierarchy;
                if (tarnisherReplicaVfxAnimator != null && tarnisherReplicaVfxAnimator.CurrentClip != null)
                {
                    tk2dSpriteAnimationClip clip = tarnisherReplicaVfxAnimator.CurrentClip;
                    if (clip.frames != null && clip.frames.Length > 0)
                    {
                        int frame = Mathf.Clamp(tarnisherReplicaVfxAnimator.CurrentFrame, 0, clip.frames.Length - 1);
                        tarnisherReplicaSpriteSelfChecks++;
                        spriteConsistent = clip.frames[frame].spriteId == vfxSpriteId;
                        if (!spriteConsistent) tarnisherReplicaSpriteMismatches++;
                    }
                }
            }
        }
        catch (Exception) { }
        bool shadowVisible = false;
        int shadowSpriteId = -1;
        try
        {
            if (tarnisherReplicaShadowSprite != null)
            {
                shadowSpriteId = tarnisherReplicaShadowSprite.spriteId;
                shadowVisible = tarnisherReplicaShadowSprite.renderer != null
                    && tarnisherReplicaShadowSprite.renderer.enabled
                    && tarnisherReplicaShadowSprite.gameObject.activeInHierarchy;
            }
        }
        catch (Exception) { }
        Vector3 vfxLocal = tarnisherReplicaVfxTransform == null ? Vector3.zero : tarnisherReplicaVfxTransform.localPosition;
        Vector3 vfxEuler = tarnisherReplicaVfxTransform == null ? Vector3.zero : tarnisherReplicaVfxTransform.localEulerAngles;
        Vector3 vfxScale = tarnisherReplicaVfxTransform == null ? Vector3.one : tarnisherReplicaVfxTransform.localScale;
        Vector3 shadowLocal = tarnisherReplicaShadowTransform == null ? Vector3.zero : tarnisherReplicaShadowTransform.localPosition;
        Vector3 shadowEuler = tarnisherReplicaShadowTransform == null ? Vector3.zero : tarnisherReplicaShadowTransform.localEulerAngles;
        Vector3 shadowScale = tarnisherReplicaShadowTransform == null ? Vector3.one : tarnisherReplicaShadowTransform.localScale;
        tarnisherSamples.Add(ChancebulonObject(
            "role", "B", "wallMs", wallMs, "frame", Time.frameCount, "phase", phase,
            "rootClip", TarnisherRootClip(tarnisherReplica), "rootFrame", -1,
            "vfxClip", vfxClip, "vfxFrame", vfxFrame, "vfxPlaying", vfxPlaying,
            "vfxSpriteId", vfxSpriteId, "vfxVisible", vfxVisible,
            "vfxSpriteSelfConsistent", spriteConsistent,
            "vfxX", TarnisherF(vfxLocal.x), "vfxY", TarnisherF(vfxLocal.y),
            "vfxAngle", TarnisherF(vfxEuler.z),
            "vfxScaleX", TarnisherF(vfxScale.x), "vfxScaleY", TarnisherF(vfxScale.y),
            "shadowSpriteId", shadowSpriteId, "shadowVisible", shadowVisible,
            "shadowX", TarnisherF(shadowLocal.x), "shadowY", TarnisherF(shadowLocal.y),
            "shadowAngle", TarnisherF(shadowEuler.z),
            "shadowScaleX", TarnisherF(shadowScale.x), "shadowScaleY", TarnisherF(shadowScale.y),
            "appliedCounter", applied, "receivedCounter", received));
    }

    // ---------------------------------------------------------------- replica (client)

    private void TarnisherPartsPoseFindReplica()
    {
        if (tarnisherReplica != null) return;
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
            if (!String.Equals(candidate.EnemyGuid, TarnisherGuid, StringComparison.OrdinalIgnoreCase))
                continue;
            float distance = Vector2.Distance(candidate.transform.position, expected);
            if (distance < bestDistance) { bestDistance = distance; best = candidate; }
        }
        if (best == null) return;
        tarnisherReplica = best;
        tarnisherReplicaFound = true;
        tarnisherReplicaFoundWallMs = TarnisherWallMs();
        tarnisherReplicaFoundFrame = Time.frameCount;
        TarnisherPartsPoseReadReplicaBinding();
        Log("TARNISHER-PARTS REPLICA name=" + best.name + " guid=" + best.EnemyGuid
            + " distance=" + bestDistance.ToString("0.###", CultureInfo.InvariantCulture));
    }

    private void TarnisherPartsPoseReadReplicaBinding()
    {
        tarnisherReplicaBindingProblem = null;
        if (tarnisherReplica == null)
        {
            tarnisherReplicaBindingProblem = "replica is null";
            return;
        }
        tarnisherReplicaVfxTransform = TarnisherFindChild(tarnisherReplica.transform, TarnisherVfxPath);
        tarnisherReplicaShadowTransform = TarnisherFindChild(tarnisherReplica.transform, TarnisherShadowPath);
        if (tarnisherReplicaVfxTransform != null)
        {
            try { tarnisherReplicaVfxSprite = tarnisherReplicaVfxTransform.GetComponent<tk2dBaseSprite>(); }
            catch (Exception) { tarnisherReplicaVfxSprite = null; }
            try { tarnisherReplicaVfxAnimator = tarnisherReplicaVfxTransform.GetComponent<tk2dSpriteAnimator>(); }
            catch (Exception) { tarnisherReplicaVfxAnimator = null; }
            try { tarnisherReplicaVfxAi = tarnisherReplicaVfxTransform.GetComponent<AIAnimator>(); }
            catch (Exception) { tarnisherReplicaVfxAi = null; }
            if (tarnisherReplicaVfxAnimator == null && tarnisherReplicaVfxAi != null)
                tarnisherReplicaVfxAnimator = tarnisherReplicaVfxAi.spriteAnimator;
            if (tarnisherReplicaVfxSprite == null && tarnisherReplicaVfxAnimator != null)
                tarnisherReplicaVfxSprite = tarnisherReplicaVfxAnimator.sprite;
        }
        if (tarnisherReplicaShadowTransform != null)
        {
            try { tarnisherReplicaShadowSprite = tarnisherReplicaShadowTransform.GetComponent<tk2dBaseSprite>(); }
            catch (Exception) { tarnisherReplicaShadowSprite = null; }
        }
        tarnisherReplicaVfxSpritePresent = tarnisherReplicaVfxSprite != null;
        tarnisherReplicaVfxAnimatorPresent = tarnisherReplicaVfxAnimator != null;
        tarnisherReplicaVfxAiPresent = tarnisherReplicaVfxAi != null;
        tarnisherReplicaShadowSpritePresent = tarnisherReplicaShadowSprite != null;
        try { tarnisherReplicaVfxAnimatorEnabledAtBind = tarnisherReplicaVfxAnimator != null && tarnisherReplicaVfxAnimator.enabled; }
        catch (Exception) { tarnisherReplicaVfxAnimatorEnabledAtBind = false; }
        try { tarnisherReplicaVfxAiEnabledAtBind = tarnisherReplicaVfxAi != null && tarnisherReplicaVfxAi.enabled; }
        catch (Exception) { tarnisherReplicaVfxAiEnabledAtBind = false; }
        if (tarnisherReplicaVfxTransform == null) tarnisherReplicaBindingProblem = "replica has no 'vfx' child";
        else if (!tarnisherReplicaVfxAnimatorPresent) tarnisherReplicaBindingProblem = "replica vfx child has no tk2dSpriteAnimator";
        else if (!tarnisherReplicaVfxSpritePresent) tarnisherReplicaBindingProblem = "replica vfx child has no sprite";
        else if (tarnisherReplicaShadowTransform == null) tarnisherReplicaBindingProblem = "replica has no 'shadow' child";
        else if (!tarnisherReplicaShadowSpritePresent) tarnisherReplicaBindingProblem = "replica shadow child has no sprite";
    }

    // ---------------------------------------------------------------- session / barriers

    private int TarnisherPeers()
    {
        try
        {
            IDictionary peers = Field<IDictionary>("peers");
            return peers == null ? 0 : peers.Count;
        }
        catch (Exception) { return 0; }
    }

    private int TarnisherExpectedRemotePeers()
    {
        if (roles != null && roles.Length > 1) return roles.Length - 1;
        return 1;
    }

    private int TarnisherRemotePlayers()
    {
        try
        {
            IDictionary remotes = Field<IDictionary>("remotePlayers");
            return remotes == null ? 0 : remotes.Count;
        }
        catch (Exception) { return 0; }
    }

    private bool TarnisherSessionReady()
    {
        int expected = TarnisherExpectedRemotePeers();
        return Field<bool>("sessionStarted") && TarnisherPeers() >= expected
            && TarnisherRemotePlayers() >= expected;
    }

    private bool TarnisherAllPeersAt(string label)
    {
        if (roles == null) return false;
        for (int i = 0; i < roles.Length; i++)
            if (!File.Exists(Path.Combine(root, roles[i] + "-" + label + ".ok"))) return false;
        return true;
    }

    // Barrier + continuous sampling: the entry window is exactly the time before the first drive,
    // so B must sample while it waits (a plain Barrier would leave the window empty on the client).
    private IEnumerator TarnisherBarrier(string label, string phase)
    {
        File.WriteAllText(Path.Combine(root, role + "-" + label + ".ok"), "ready");
        float until = Time.realtimeSinceStartup + 150f;
        while (!TarnisherAllPeersAt(label))
        {
            if (String.Equals(role, "A", StringComparison.Ordinal)) TarnisherSampleHost(phase);
            else TarnisherSampleClient(phase);
            if (Time.realtimeSinceStartup >= until) throw new TimeoutException("tarnisher barrier " + label);
            yield return null;
        }
    }

    // ---------------------------------------------------------------- drive / death / exit

    private IEnumerator TarnisherDrive(string liveValue, bool untilCancelled, string stepName)
    {
        TarnisherDriveStep step = new TarnisherDriveStep();
        step.step = stepName;
        step.liveField = stepName == "tell" ? "TellAnim" : stepName == "move" ? "MoveAnim"
            : stepName == "grab" ? "GrabAnim" : stepName == "grab-finish" ? "GrabFinishAnim" : "MissAnim";
        step.liveValue = liveValue;
        step.call = untilCancelled ? "PlayUntilCancelled" : "PlayUntilFinished";
        step.startWallMs = TarnisherWallMs();
        step.endWallMs = step.startWallMs;
        step.rootClipStart = TarnisherRootClip(tarnisherActor);
        step.vfxClipStart = TarnisherClipName(tarnisherVfxAnimator);
        if (tarnisherActor == null || tarnisherActor.aiAnimator == null || String.IsNullOrEmpty(liveValue))
        {
            TarnisherHarnessFailure("drive step '" + stepName + "' has no live animation name or actor");
        }
        else
        {
            TarnisherSetPhase(stepName);
            try
            {
                if (untilCancelled) tarnisherActor.aiAnimator.PlayUntilCancelled(liveValue, true);
                else tarnisherActor.aiAnimator.PlayUntilFinished(liveValue, true);
                step.called = true;
            }
            catch (Exception error)
            {
                TarnisherHarnessFailure("native animation entry '" + liveValue + "' threw " + error.GetType().Name);
            }
            if (String.Equals(stepName, "tell", StringComparison.Ordinal))
                tarnisherFirstDriveWallMs = step.startWallMs;
            int startFrame = Time.frameCount;
            while (Time.frameCount - startFrame < TarnisherStepFrames)
            {
                TarnisherSampleHost(tarnisherCurrentPhase);
                yield return null;
            }
        }
        step.endWallMs = TarnisherWallMs();
        step.rootClipEnd = TarnisherRootClip(tarnisherActor);
        step.vfxClipEnd = TarnisherClipName(tarnisherVfxAnimator);
        tarnisherDrive.Add(step);
    }

    private IEnumerator TarnisherKill()
    {
        TarnisherSetPhase("death");
        TarnisherDriveStep step = new TarnisherDriveStep();
        step.step = "death";
        step.liveField = "healthHaver.ApplyDamage";
        step.liveValue = "1000000";
        step.call = "HealthHaver.ApplyDamage";
        step.startWallMs = TarnisherWallMs();
        step.endWallMs = step.startWallMs;
        step.rootClipStart = TarnisherRootClip(tarnisherActor);
        step.vfxClipStart = TarnisherClipName(tarnisherVfxAnimator);
        if (tarnisherActor == null || tarnisherActor.healthHaver == null)
        {
            TarnisherHarnessFailure("death step has no HealthHaver");
        }
        else
        {
            try
            {
                tarnisherActor.healthHaver.ApplyDamage(1000000f, Vector2.up, "etgm-t203-fatal",
                    CoreDamageTypes.None, DamageCategory.Normal, true);
                step.called = true;
                tarnisherDeathWallMs = step.startWallMs;
            }
            catch (Exception error)
            {
                TarnisherHarnessFailure("native death path threw " + error.GetType().Name);
            }
            int startFrame = Time.frameCount;
            while (Time.frameCount - startFrame < TarnisherStepFrames)
            {
                if (tarnisherActor != null && tarnisherActor.healthHaver != null && tarnisherActor.healthHaver.IsDead)
                    tarnisherDeathObserved = true;
                TarnisherSampleHost(tarnisherCurrentPhase);
                yield return null;
            }
        }
        step.endWallMs = TarnisherWallMs();
        step.rootClipEnd = TarnisherRootClip(tarnisherActor);
        step.vfxClipEnd = TarnisherClipName(tarnisherVfxAnimator);
        tarnisherDrive.Add(step);
    }

    private IEnumerator TarnisherObserveExit()
    {
        TarnisherSetPhase("exit");
        float deadline = Time.realtimeSinceStartup + Mathf.Max(2f, TarnisherPostDeathSeconds);
        float hardDeadline = Time.realtimeSinceStartup + tarnisherRequestedSeconds;
        while (Time.realtimeSinceStartup < hardDeadline)
        {
            if (tarnisherActor != null && tarnisherActor.healthHaver != null && tarnisherActor.healthHaver.IsDead)
                tarnisherDeathObserved = true;
            TarnisherSampleHost(tarnisherCurrentPhase);
            if (tarnisherDeathObserved && Time.realtimeSinceStartup >= deadline) break;
            if (tarnisherActor == null) break;
            yield return null;
        }
        if (!tarnisherDeathObserved)
            tarnisherUnobserved.Add("death: the native lethal ApplyDamage never observed HealthHaver.IsDead");
    }

    // ---------------------------------------------------------------- checks / evidence

    private IEnumerator TarnisherPartsPoseChecks()
    {
        IEnumerator run = TarnisherPartsPoseRun();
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
                TarnisherHarnessFailure("fixture exception: " + error.GetType().Name + ": " + error.Message);
                Log("TARNISHER-PARTS EXCEPTION " + error);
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
        TarnisherPartsPoseFinish();
    }

    private void TarnisherPartsPoseFinish()
    {
        tarnisherRunning = false;
        if (tarnisherPhases.Count > 0)
            tarnisherPhases[tarnisherPhases.Count - 1].endWallMs = TarnisherWallMs();
        TarnisherPartsPoseChecksCore();
        TarnisherPartsPoseWriteEvidence();
        if (tarnisherActor != null && tarnisherActor.gameObject != null)
        {
            try { UnityEngine.Object.Destroy(tarnisherActor.gameObject); } catch (Exception) { }
            tarnisherActor = null;
        }
    }

    private IEnumerator TarnisherPartsPoseRun()
    {
        projectileInstanceIssue = TarnisherPartsPoseIssue;
        tarnisherSeed = Arg("-etgm-real-seed");
        string secondsArg = Arg("-etgm-projectile-seconds");
        float parsedSeconds;
        if (secondsArg != null && float.TryParse(secondsArg, NumberStyles.Float,
            CultureInfo.InvariantCulture, out parsedSeconds) && parsedSeconds > 0f)
            tarnisherRequestedSeconds = Mathf.Clamp(parsedSeconds, 10f, 90f);
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null || player.CurrentRoom == null)
        {
            TarnisherHarnessFailure("no native current player/room");
            yield break;
        }
        RoomHandler room = player.CurrentRoom;
        RequestFixtureHealth();
        yield return Wait("tarnisher-parts session", delegate { return TarnisherSessionReady(); },
            tarnisherRequestedSeconds + 30f, delegate
            {
                return "sessionStarted=" + Field<bool>("sessionStarted")
                    + " peers=" + TarnisherPeers() + "/" + TarnisherExpectedRemotePeers()
                    + " remotes=" + TarnisherRemotePlayers() + "/" + TarnisherExpectedRemotePeers();
            });
        Log("TARNISHER-PARTS SESSION-READY role=" + role + " seed=" + (tarnisherSeed ?? "<none>")
            + " sessionStarted=" + Field<bool>("sessionStarted"));
        if (role == "A")
        {
            string problem;
            if (!TarnisherPartsPoseDiscover(out problem))
            {
                TarnisherHarnessFailure("Tarnisher discovery: " + problem);
                yield break;
            }
            Log("TARNISHER-PARTS DISCOVER entry=" + tarnisherEntryName + " prefab=" + tarnisherPrefabName
                + " guid=" + tarnisherPrefabGuid + " scanned=" + tarnisherEntriesScanned
                + " matched=" + tarnisherEntriesMatched);
            Vector2 center = room.area.UnitCenter;
            Vector2 point = new Vector2(center.x + 2f, center.y);
            AIActor actor = AIActor.Spawn(tarnisherPrefab, point, room, false,
                AIActor.AwakenAnimationType.Default, true);
            tarnisherActor = actor;
            tarnisherSpawned = actor != null;
            if (actor == null)
            {
                TarnisherHarnessFailure("Tarnisher prefab spawn returned null");
                yield break;
            }
            // The fixture only reproduces the original animation-entry calls; the behaviour state
            // machine is never pumped (no IsReady/TargetRigidbody/consume path).
            if (actor.behaviorSpeculator != null) actor.behaviorSpeculator.enabled = false;
            if (actor.aiShooter != null) actor.aiShooter.enabled = false;
            try { if (!actor.HasBeenEngaged) actor.HasBeenEngaged = true; } catch (Exception) { }
            actor.PlayerTarget = player;
            TarnisherPartsPoseReadBinding();
            float registeredUntil = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < registeredUntil && !tarnisherRegistered)
            {
                int key;
                if (TarnisherFindState(actor, out key) != null) { tarnisherWireId = key; tarnisherRegistered = true; }
                if (!tarnisherRegistered) yield return null;
            }
            Log("TARNISHER-PARTS SPAWN actor=" + actor.name + " key="
                + tarnisherWireId.ToString(CultureInfo.InvariantCulture)
                + " registered=" + (tarnisherRegistered ? 1 : 0));
        }
        else
        {
            float replicaUntil = Time.realtimeSinceStartup + TarnisherReplicaSeconds;
            while (tarnisherReplica == null && Time.realtimeSinceStartup < replicaUntil)
            {
                TarnisherPartsPoseFindReplica();
                if (tarnisherReplica == null) yield return null;
            }
            if (tarnisherReplica == null)
            {
                TarnisherCheck(false, "client replica of the registered Tarnisher exists");
                yield break;
            }
            TarnisherCheck(true, "client replica of the registered Tarnisher exists");
        }
        tarnisherRunning = true;
        yield return TarnisherBarrier("tarnisher-parts-ready", "entry");
        if (role == "A")
        {
            TarnisherSetPhase("entry");
            float settleUntil = Time.realtimeSinceStartup + TarnisherSettleSeconds;
            while (Time.realtimeSinceStartup < settleUntil)
            {
                TarnisherSampleHost(tarnisherCurrentPhase);
                yield return null;
            }
            yield return TarnisherBarrier("tarnisher-parts-observe", tarnisherCurrentPhase);
            yield return TarnisherDrive(tarnisherLiveTell, true, "tell");
            yield return TarnisherDrive(tarnisherLiveMove, true, "move");
            yield return TarnisherDrive(tarnisherLiveGrab, false, "grab");
            yield return TarnisherDrive(tarnisherLiveGrabFinish, false, "grab-finish");
            yield return TarnisherDrive(tarnisherLiveMiss, false, "miss");
            yield return TarnisherKill();
            yield return TarnisherObserveExit();
            yield return TarnisherBarrier("tarnisher-parts-end", "done");
        }
        else
        {
            yield return TarnisherBarrier("tarnisher-parts-observe", "entry");
            string endFile = Path.Combine(root, "A-tarnisher-parts-end.ok");
            float deadline = Time.realtimeSinceStartup + tarnisherRequestedSeconds + TarnisherWatchExtraSeconds;
            while (Time.realtimeSinceStartup < deadline && !File.Exists(endFile))
            {
                if (tarnisherReplica == null) { tarnisherReplicaGone = true; break; }
                TarnisherSampleClient("observe");
                yield return null;
            }
            yield return TarnisherBarrier("tarnisher-parts-end", "done");
        }
    }

    private void TarnisherPartsPoseChecksCore()
    {
        bool isA = String.Equals(role, "A", StringComparison.Ordinal);
        if (isA)
        {
            TarnisherCheck(tarnisherPrefab != null, "EnemyDatabase entry carries the #203 Tarnisher GUID");
            TarnisherCheck(tarnisherSpawned, "the original prefab spawned as a real AIActor");
            TarnisherCheck(tarnisherRegistered, "the spawned actor is registered in the product table");
            TarnisherCheck(tarnisherVfxPathFound, "the actor has the 'vfx' child path");
            TarnisherCheck(tarnisherVfxAnimatorPresent, "the vfx child carries its own tk2dSpriteAnimator");
            TarnisherCheck(tarnisherVfxSpritePresent, "the vfx child carries its own tk2dSprite");
            TarnisherCheck(tarnisherVfxAiAnimatorPresent, "the vfx child carries an AIAnimator (the unnamed child controller)");
            TarnisherCheck(tarnisherRootChildAnimatorLink, "the root AIAnimator.ChildAnimator is the vfx child's AIAnimator");
            TarnisherCheck(tarnisherShadowPathFound, "the actor has the 'shadow' child path");
            TarnisherCheck(tarnisherShadowSpritePresent, "the shadow child carries its own tk2dSprite");
            TarnisherCheck(tarnisherBehaviorFound, "the spawned actor carries ConsumeTargetBehavior (live animation names)");
            TarnisherCheck(!String.IsNullOrEmpty(tarnisherLiveTell) && !String.IsNullOrEmpty(tarnisherLiveMove)
                && !String.IsNullOrEmpty(tarnisherLiveGrab) && !String.IsNullOrEmpty(tarnisherLiveMiss)
                && !String.IsNullOrEmpty(tarnisherLiveGrabFinish),
                "the five live animation fields (Tell/Move/Grab/Miss/GrabFinish) are non-empty");
            TarnisherCheck(tarnisherDrive.Count == 6, "the drive table publishes the five native entries plus the death path");
            bool allCalled = tarnisherDrive.Count == 6;
            for (int i = 0; i < tarnisherDrive.Count; i++) if (!tarnisherDrive[i].called) allCalled = false;
            TarnisherCheck(allCalled, "every drive-table entry was really called on the native root AIAnimator");
            TarnisherCheck(tarnisherFirstDriveWallMs > 0, "the first drive wall time was recorded");
            TarnisherCheck(tarnisherDeathObserved, "the native lethal damage path was observed (HealthHaver.IsDead)");
            TarnisherCheck(tarnisherSamples.Count > 0, "the authority sampled its own sub-object phase");
            TarnisherCheck(tarnisherSampleDrops == 0, "no sub-phase sample was dropped by the sample cap");
            TarnisherCheck(Field<bool>("sessionStarted"), "the session stayed started through the whole window");
        }
        else
        {
            TarnisherCheck(tarnisherReplicaFound, "the product replica of the ticket GUID exists");
            TarnisherCheck(tarnisherReplicaVfxAnimatorPresent, "the replica vfx child carries the same tk2dSpriteAnimator");
            TarnisherCheck(tarnisherReplicaVfxSpritePresent, "the replica vfx child carries its sprite");
            TarnisherCheck(tarnisherReplicaShadowSpritePresent, "the replica shadow child carries its sprite");
            TarnisherCheck(tarnisherSamples.Count > 0, "the client recorded applied sub-phase samples");
            TarnisherCheck(tarnisherSampleDrops == 0, "no sub-phase sample was dropped by the sample cap");
            TarnisherCheck(Field<bool>("sessionStarted"), "the session stayed started through the whole window");
        }
        if (!tarnisherShadowIsShadowObject && isA)
            tarnisherUnobserved.Add("shadowBinding: the 'shadow' child was not proven to be GameActor.ShadowObject (published as evidence only)");
        if (tarnisherReplicaGone)
            tarnisherUnobserved.Add("replicaGone: the product removed the replica before the window end (published as evidence only)");
        bool all = !tarnisherHarnessFailed;
        for (int i = 0; i < tarnisherChecks.Count; i++)
            if (!Convert.ToBoolean(tarnisherChecks[i]["passed"], CultureInfo.InvariantCulture)) all = false;
        tarnisherValidated = true;
        tarnisherPassed = all;
        if (!all) tarnisherUnobserved.Add("one or more fixture-integrity checks failed; see checks[]");
    }

    private Dictionary<string, object> TarnisherIdentityRow()
    {
        Dictionary<string, object> live = new Dictionary<string, object>();
        live.Add("TellAnim", tarnisherLiveTell);
        live.Add("MoveAnim", tarnisherLiveMove);
        live.Add("GrabAnim", tarnisherLiveGrab);
        live.Add("MissAnim", tarnisherLiveMiss);
        live.Add("GrabFinishAnim", tarnisherLiveGrabFinish);
        Dictionary<string, object> components = new Dictionary<string, object>();
        components.Add("vfxSprite", tarnisherVfxSpritePresent);
        components.Add("vfxSpriteAnimator", tarnisherVfxAnimatorPresent);
        components.Add("vfxAiAnimator", tarnisherVfxAiAnimatorPresent);
        components.Add("shadowSprite", tarnisherShadowSpritePresent);
        components.Add("childAnimatorCount", tarnisherChildAnimatorCount);
        components.Add("rootChildAnimatorLink", tarnisherRootChildAnimatorLink);
        components.Add("shadowIsShadowObject", tarnisherShadowIsShadowObject);
        return ChancebulonObject(
            "seed", tarnisherSeed, "role", role,
            "spawnGuid", TarnisherGuid, "prefabName", tarnisherPrefabName, "prefabGuid", tarnisherPrefabGuid,
            "entryName", tarnisherEntryName, "entryScan", tarnisherEntryScan,
            "entriesScanned", tarnisherEntriesScanned, "entriesMatched", tarnisherEntriesMatched,
            "liveFields", live, "components", components,
            "vfxComponents", tarnisherVfxComponents,
            "vfxClipNames", tarnisherVfxClipNames, "rootClipNames", tarnisherRootClipNames,
            "behaviorStateMachinePumped", false,
            "behaviorNote", "only the original root AIAnimator entries were called with the live "
                + "ConsumeTargetBehavior field values; behaviourSpeculator/aiShooter stay disabled",
            "measuredRevision", (int)WireProtocol.Revision,
            "bindingProblem", tarnisherBindingProblem);
    }

    private List<Dictionary<string, object>> TarnisherDriveRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        for (int i = 0; i < tarnisherDrive.Count; i++)
        {
            TarnisherDriveStep step = tarnisherDrive[i];
            rows.Add(ChancebulonObject("step", step.step, "liveField", step.liveField,
                "liveValue", step.liveValue, "call", step.call, "called", step.called,
                "startWallMs", step.startWallMs, "endWallMs", step.endWallMs,
                "rootClipStart", step.rootClipStart, "rootClipEnd", step.rootClipEnd,
                "vfxClipStart", step.vfxClipStart, "vfxClipEnd", step.vfxClipEnd));
        }
        return rows;
    }

    private List<Dictionary<string, object>> TarnisherPhaseRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        for (int i = 0; i < tarnisherPhases.Count; i++)
            rows.Add(ChancebulonObject("phase", tarnisherPhases[i].phase,
                "startWallMs", tarnisherPhases[i].startWallMs,
                "endWallMs", tarnisherPhases[i].endWallMs));
        return rows;
    }

    private Dictionary<string, object> TarnisherCountersRow()
    {
        Dictionary<string, object> counters = new Dictionary<string, object>();
        counters.Add("sent", TarnisherCounter("enemySubPartsSentRecords"));
        counters.Add("received", TarnisherCounter("enemySubPartsReceived"));
        counters.Add("applied", TarnisherCounter("enemySubPartsApplied"));
        counters.Add("invalid", TarnisherCounter("enemySubPartsInvalid"));
        counters.Add("staleSeq", TarnisherCounter("enemySubPartsStaleSeq"));
        counters.Add("missing", TarnisherCounter("enemySubPartsMissing"));
        counters.Add("clipMissing", TarnisherCounter("enemySubPartsClipMissing"));
        counters.Add("animatorEnabled", TarnisherCounter("enemySubPartsAnimatorEnabled"));
        counters.Add("shadowApplied", TarnisherCounter("enemySubPartsShadowApplied"));
        counters.Add("spriteMismatch", TarnisherCounter("enemySubPartsSpriteMismatch"));
        counters.Add("pendingDropped", TarnisherCounter("enemySubPartsPendingDropped"));
        counters.Add("resolveFailed", TarnisherCounter("enemySubPartsResolveFailed"));
        return counters;
    }

    private Dictionary<string, object> TarnisherReplicaBindingRow()
    {
        return ChancebulonObject(
            "replicaName", tarnisherReplica == null ? null : tarnisherReplica.name,
            "wireId", tarnisherWireId,
            "vfxSpritePresent", tarnisherReplicaVfxSpritePresent,
            "vfxAnimatorPresent", tarnisherReplicaVfxAnimatorPresent,
            "vfxAiAnimatorPresent", tarnisherReplicaVfxAiPresent,
            "shadowSpritePresent", tarnisherReplicaShadowSpritePresent,
            "vfxAnimatorEnabledAtBind", tarnisherReplicaVfxAnimatorEnabledAtBind,
            "vfxAiEnabledAtBind", tarnisherReplicaVfxAiEnabledAtBind,
            "spriteSelfChecks", tarnisherReplicaSpriteSelfChecks,
            "spriteMismatches", tarnisherReplicaSpriteMismatches,
            "replicaFoundWallMs", tarnisherReplicaFoundWallMs,
            "replicaFoundFrame", tarnisherReplicaFoundFrame,
            "replicaGone", tarnisherReplicaGone,
            "bindingProblem", tarnisherReplicaBindingProblem);
    }

    private void TarnisherPartsPoseWriteEvidence()
    {
        Dictionary<string, object> conclusions = new Dictionary<string, object>();
        bool isA = String.Equals(role, "A", StringComparison.Ordinal);
        Dictionary<string, object> evidence = ChancebulonObject(
            "schema", 1, "issue", TarnisherPartsPoseIssue, "instanceId", TarnisherPartsPoseInstanceId,
            "projectileId", TarnisherPartsPoseProjectileId, "role", role,
            "measurement", "Native",
            "seed", tarnisherSeed, "measuredRevision", (int)WireProtocol.Revision,
            "wallClock", "DateTimeOffset.UtcNow Unix ms on the shared machine clock (published as wallMs)",
            "behaviorStateMachinePumped", false,
            "validated", tarnisherValidated, "passed", tarnisherPassed,
            "harnessFailed", tarnisherHarnessFailed, "harnessReason", tarnisherHarnessReason,
            "status", tarnisherHarnessFailed ? "FAIL_HARNESS"
                : tarnisherPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "checks", tarnisherChecks,
            "conclusions", conclusions,
            "unobserved", tarnisherUnobserved.Count > 0, "unobservedItems", tarnisherUnobserved,
            "identity", isA ? TarnisherIdentityRow() : null,
            "drive", isA ? TarnisherDriveRows() : new List<Dictionary<string, object>>(),
            "phases", TarnisherPhaseRows(),
            "firstDriveWallMs", tarnisherFirstDriveWallMs,
            "deathWallMs", tarnisherDeathWallMs,
            "deathObserved", tarnisherDeathObserved,
            "samples", tarnisherSamples,
            "sampleCount", tarnisherSamples.Count,
            "sampleDrops", tarnisherSampleDrops,
            "sampleCap", TarnisherMaxSamples,
            "counters", TarnisherCountersRow(),
            "replicaBinding", isA ? null : TarnisherReplicaBindingRow(),
            "requestedSeconds", tarnisherRequestedSeconds,
            "windowRule", "one sample per rendered frame on each peer; rows join on wallMs within "
                + "100 ms; the child phase must never be filled from the root 0x10 clip",
            "boundary", "Original Tarnisher prefab only, discovered from the live EnemyDatabase by the "
                + "ticket GUID and spawned through AIActor.Spawn; role A only calls the original root "
                + "AIAnimator entries with the live ConsumeTargetBehavior names and then the native "
                + "death path (behaviour state machine never pumped); role B never drives native "
                + "animation or AI, it only samples what the product applied.");
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed)
        {
            Log("TARNISHER-PARTS EVIDENCE-SERIALIZE-FAIL " + result.FormattedMessages);
            return;
        }
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"),
            fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
        Log("TARNISHER-PARTS EVIDENCE rows=" + tarnisherSamples.Count.ToString(CultureInfo.InvariantCulture)
            + " passed=" + (tarnisherPassed ? 1 : 0) + " harnessFailed=" + (tarnisherHarnessFailed ? 1 : 0));
    }
}
