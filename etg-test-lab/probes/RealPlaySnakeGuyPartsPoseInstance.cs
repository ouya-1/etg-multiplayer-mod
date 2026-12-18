// #207 native fixture: SnakeGuy's own vfx child animation (tk2dSpriteAnimator on the "vfx"
// child) is a phase independent of the root body. The fixture proves the product's new additive
// 0xC4 channel end to end on two real peers:
//   * Role A (authority) discovers the prefab from the live EnemyDatabase by the ticket GUID,
//     spawns it in the deterministic arena, drives the original attack entry
//     (root AIAnimator.PlayUntilCancelled("attack", true) -> child AIAnimator cascade -> the
//     attack_vfx clip on the vfx child), and records what the product actually sent per wave.
//   * Role B (client) finds the product's replica and records what the product actually applied.
// The per-entity seq joins the two row sets: same seq => same child clip name, |frame| <= 2,
// host->apply latency <= 500 ms, and the child phase must never be replaced by the root 0x10
// clip (root clip != child clip on every sampled row).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Dungeonator;
using EtgMultiplayer;
using FullSerializer;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string SnakeGuyPartsPoseInstanceId = "snake-guy-parts-pose";
    private const string SnakeGuyPartsPoseProjectileId = "PRJ-ENEMY-PRESENTATION-SNAKE-GUY-PARTS-POSE";
    private const int SnakeGuyPartsPoseIssue = 207;
    private const int SnakeGuyWaveFrames = 120;
    private const int SnakeGuyMaxRows = 12000;
    private const int SnakeGuyMaxCaptures = 4;
    private const int SnakeGuyMaxFrameRows = 240000;
    // ③ 子/根动画器连续序列采样上限（约 60fps×60s，够覆盖两轴轮次前段；超出记 drops）。
    private const int SnakeGuyMaxAnimatorSamples = 4000;
    private const float SnakeGuySettleSeconds = 2f;
    private const float SnakeGuyReplicaSeconds = 90f;
    private const float SnakeGuyWavesEndSeconds = 150f;
    // ScreenCapture 异步落盘：上一轮实测 PNG 在检查后 2.57–3.03s 才出现，故按帧轮询落盘。
    private const float SnakeGuyCaptureLandSeconds = 8f;
    private const string SnakeGuyChildPath = "vfx";
    private const string SnakeGuyChildClip = "attack_vfx";
    private const string SnakeGuyRootClip = "attack";
    // 票面容差窗口：0xC4 entry 到达瞬间 replica root 允许仍停在 idle_front_left（≤1 个 0x10 body 快照的滞后）。
    private const string SnakeGuyRootIdleClip = "idle_front_left";

    private bool SnakeGuyPartsPoseMode { get { return projectileInstanceId == SnakeGuyPartsPoseInstanceId; } }

    private sealed class SnakeGuyWaveEntry
    {
        public int wave;
        public uint seq;
        public int frame;
        public int frameIndex;
        public string clip;
        public string rootClip;
    }

    private bool snakeGuyRunning;
    private int snakeGuyWavesRequested = 2;
    private float snakeGuySecondsRequested = 40f;
    private AIActor snakeGuyPrefab;
    private AIActor snakeGuyActor;
    private AIActor snakeGuyReplica;
    private int snakeGuyWireId = -1;
    private bool snakeGuySpawned, snakeGuyRegistered, snakeGuyReplicaFound;
    private string snakeGuyDiscoveryProblem;
    private int snakeGuyEntriesScanned, snakeGuyEntriesMatched;
    private readonly List<string> snakeGuyEntryScan = new List<string>();
    private string snakeGuyEntryName, snakeGuyPrefabName, snakeGuyPrefabGuid;

    // Binding truth read from the live spawned actor (never from a decompiled default).
    private bool snakeGuyChildPathFound, snakeGuyChildSpritePresent, snakeGuyChildAnimatorPresent,
        snakeGuyChildAiAnimatorPresent, snakeGuyRootChildAnimatorLink, snakeGuyShadowAnimatorPresent,
        snakeGuyGunPivotPresent, snakeGuyBodyPartControllerPresent;
    private bool snakeGuyReplicaChildAnimatorPresent, snakeGuyReplicaChildAnimatorEnabled,
        snakeGuyReplicaChildAiEnabled;
    private string snakeGuyChildComponents, snakeGuyChildClipNames, snakeGuyRootClipNames,
        snakeGuyBindProblem;
    private int snakeGuyChildAttackFrames = -1, snakeGuyRootAttackFrames = -1, snakeGuyBlankFrames = -1;
    private float snakeGuyChildAttackFps, snakeGuyRootAttackFps;

    private readonly List<Dictionary<string, object>> snakeGuyRows = new List<Dictionary<string, object>>();
    private readonly List<SnakeGuyWaveEntry> snakeGuyWaveEntries = new List<SnakeGuyWaveEntry>();
    private readonly List<int> snakeGuyWaveStarts = new List<int>();
    private int snakeGuyRowDrops;
    private uint snakeGuyLastHostSeq, snakeGuyLastClientSeq;
    private int snakeGuyLastHostFrame, snakeGuyLastClientFrame;
    private int snakeGuyCurrentWave = -1;
    private int snakeGuyClientWaves;
    private int snakeGuyHostRows, snakeGuyClientRows;
    private int snakeGuyChildVisibleSamples, snakeGuyChildOnScreenSamples;
    private int snakeGuyRootEqualsChildSamples;
    private int snakeGuyWrongChildClipSamples;
    private int snakeGuyWrongRootClipSamples;
    private int snakeGuyRootAttackSamples, snakeGuyChildClipSamples;
    private int snakeGuyRootPendingAtEntry, snakeGuyRootSettleMissing, snakeGuyRootSettleOverWindow;
    private int snakeGuyRootSettleWorstMs = -1, snakeGuyRootSettleWorstSampleDelta = -1;
    // ③ 子相位：走原生 engage/awaken 路径后的读数（禁 SetFrame/pump/直接驱子动画器）。
    private int snakeGuyChildFrameMax = -1, snakeGuyChildFrameSamples;
    private string snakeGuyChildStimulus = "not attempted", snakeGuyChildStimulusProblem;
    private string snakeGuyChildFrameProgression = "unknown";
    private readonly List<Dictionary<string, object>> snakeGuyChildWaveProgression = new List<Dictionary<string, object>>();
    private int snakeGuyChildSequenceDistinct = -1, snakeGuyChildSequenceMin = -1, snakeGuyChildSequenceMax = -1;
    private readonly List<Dictionary<string, object>> snakeGuyAnimatorSequence = new List<Dictionary<string, object>>();
    private int snakeGuyAnimatorSequenceDrops;
    private bool snakeGuyEngaged, snakeGuyHasBeenAwoken, snakeGuyInvisibleUntilAwaken;
    private int snakeGuyActorState = -1;

    // Camera / screenshots.
    private bool snakeGuyCameraSampled;
    private float snakeGuyCameraSize, snakeGuyCameraAspect;
    private Vector3 snakeGuyCameraPosition;
    private readonly List<Dictionary<string, object>> snakeGuyCaptures = new List<Dictionary<string, object>>();
    private int snakeGuyCapturesRequested;
    private string snakeGuyCaptureProblem;

    // Frame table + Performance readings.
    private StreamWriter snakeGuyFrameTable;
    private readonly List<float> snakeGuyFrameDeltas = new List<float>();
    private int snakeGuyFrameRowDrops;
    private int snakeGuyGc0Start = -1, snakeGuyGc1Start = -1, snakeGuyGc2Start = -1;
    private int snakeGuyGc0End = -1, snakeGuyGc1End = -1, snakeGuyGc2End = -1;
    private float snakeGuyWindowStartSeconds;

    // Checks / conclusions.
    private readonly List<Dictionary<string, object>> snakeGuyChecks = new List<Dictionary<string, object>>();
    private readonly string[] snakeGuyGroupOrder = new string[] {
        "objectExists", "screenVisible", "peersSync", "performance"
    };
    private readonly Dictionary<string, List<Dictionary<string, object>>> snakeGuyGroups =
        new Dictionary<string, List<Dictionary<string, object>>>();
    private readonly List<string> snakeGuyUnobserved = new List<string>();
    private bool snakeGuyHarnessFailed;
    private string snakeGuyHarnessReason;
    private bool snakeGuyValidated, snakeGuyPassed;

    private void SnakeGuyCheck(string group, bool passed, string name)
    {
        Dictionary<string, object> row = ChancebulonObject("group", group, "passed", passed, "name", name);
        snakeGuyChecks.Add(row);
        List<Dictionary<string, object>> rows;
        if (!snakeGuyGroups.TryGetValue(group, out rows))
        {
            rows = new List<Dictionary<string, object>>();
            snakeGuyGroups.Add(group, rows);
        }
        rows.Add(row);
        Log("SNAKE-GUY-PARTS-POSE CHECK " + group + " " + (passed ? "PASS" : "FAIL") + " " + name);
    }

    private void SnakeGuyHarnessFailure(string reason)
    {
        if (snakeGuyHarnessFailed) return;
        snakeGuyHarnessFailed = true;
        snakeGuyHarnessReason = reason;
        Log("SNAKE-GUY-PARTS-POSE HARNESS-FAIL " + reason);
    }

    private bool SnakeGuyGroupPassed(string group)
    {
        List<Dictionary<string, object>> rows;
        if (!snakeGuyGroups.TryGetValue(group, out rows) || rows.Count == 0) return false;
        for (int i = 0; i < rows.Count; i++)
            if (!Convert.ToBoolean(rows[i]["passed"], CultureInfo.InvariantCulture)) return false;
        return true;
    }

    private Dictionary<string, object> SnakeGuyConclusion(string group, string notes)
    {
        return ChancebulonObject("group", group, "passed", SnakeGuyGroupPassed(group), "notes", notes);
    }

    private static string SnakeGuyF(float value)
    {
        return value.ToString("0.###", CultureInfo.InvariantCulture);
    }

    private static string SnakeGuySha256(string path)
    {
        using (FileStream stream = File.OpenRead(path))
        using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(stream);
            StringBuilder builder = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++)
                builder.Append(hash[i].ToString("X2", CultureInfo.InvariantCulture));
            return builder.ToString();
        }
    }

    private static int SnakeGuySignedLatencyMs(uint hostUtcMs, uint appliedUtcMs)
    {
        return (int)(appliedUtcMs - hostUtcMs);
    }

    private static T SnakeGuyStateMember<T>(object state, string name)
    {
        return Member<T>(state, name);
    }

    // ---------------------------------------------------------------- discovery / binding truth

    private bool SnakeGuyPartsPoseDiscover(out string problem)
    {
        problem = null;
        snakeGuyPrefab = null;
        snakeGuyEntryScan.Clear();
        snakeGuyEntriesScanned = 0;
        snakeGuyEntriesMatched = 0;
        if (EnemyDatabase.Instance == null)
        {
            problem = "EnemyDatabase is not available.";
            return false;
        }
        List<KeyValuePair<string, AIActor>> matches = new List<KeyValuePair<string, AIActor>>();
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null) continue;
            snakeGuyEntriesScanned++;
            string guid = null;
            try { guid = entry.myGuid; } catch (Exception) { guid = null; }
            AIActor prefab = null;
            try { prefab = entry.GetPrefab<AIActor>(); } catch (Exception) { prefab = null; }
            string prefabGuid = prefab == null ? null : prefab.EnemyGuid;
            bool guidMatch = String.Equals(guid, EnemyChildAnimWire.SnakeGuyGuid, StringComparison.OrdinalIgnoreCase)
                || String.Equals(prefabGuid, EnemyChildAnimWire.SnakeGuyGuid, StringComparison.OrdinalIgnoreCase);
            if (!guidMatch || prefab == null) continue;
            snakeGuyEntriesMatched++;
            matches.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
            snakeGuyEntryScan.Add(entry.name + "(guid=" + guid + ", prefabGuid=" + prefabGuid + ")");
        }
        if (matches.Count == 0)
        {
            problem = "no EnemyDatabase entry carries the #207 SnakeGuy GUID " + EnemyChildAnimWire.SnakeGuyGuid;
            return false;
        }
        matches.Sort(delegate(KeyValuePair<string, AIActor> left, KeyValuePair<string, AIActor> right)
        {
            return String.CompareOrdinal(left.Key, right.Key);
        });
        snakeGuyEntryName = matches[0].Key;
        snakeGuyPrefab = matches[0].Value;
        snakeGuyPrefabName = snakeGuyPrefab.name;
        snakeGuyPrefabGuid = snakeGuyPrefab.EnemyGuid;
        if (matches.Count > 1)
            Log("SNAKE-GUY-PARTS-POSE DISCOVER multiple matches=" + matches.Count
                + " chose=" + snakeGuyEntryName);
        return true;
    }

    private void SnakeGuyPartsPoseReadBinding()
    {
        snakeGuyBindProblem = null;
        if (snakeGuyActor == null)
        {
            snakeGuyBindProblem = "spawned actor is null";
            return;
        }
        Transform child = null;
        try { child = snakeGuyActor.transform.Find(SnakeGuyChildPath); } catch (Exception) { child = null; }
        snakeGuyChildPathFound = child != null;
        if (child == null)
        {
            snakeGuyBindProblem = "the spawned actor has no '" + SnakeGuyChildPath + "' child";
            return;
        }
        tk2dBaseSprite sprite = null;
        tk2dSpriteAnimator animator = null;
        AIAnimator ai = null;
        try { sprite = child.GetComponent<tk2dBaseSprite>(); } catch (Exception) { sprite = null; }
        try { animator = child.GetComponent<tk2dSpriteAnimator>(); } catch (Exception) { animator = null; }
        try { ai = child.GetComponent<AIAnimator>(); } catch (Exception) { ai = null; }
        snakeGuyChildSpritePresent = sprite != null;
        snakeGuyChildAnimatorPresent = animator != null;
        snakeGuyChildAiAnimatorPresent = ai != null;
        snakeGuyChildComponents = (sprite == null ? "no-sprite" : sprite.GetType().Name)
            + "," + (animator == null ? "no-animator" : "tk2dSpriteAnimator")
            + "," + (ai == null ? "no-ai" : "AIAnimator");
        AIAnimator rootAi = null;
        try { rootAi = snakeGuyActor.aiAnimator; } catch (Exception) { rootAi = null; }
        AIAnimator rootChild = rootAi == null ? null : rootAi.ChildAnimator;
        snakeGuyRootChildAnimatorLink = ReferenceEquals(rootChild, ai) || (rootChild != null && ai != null
            && rootChild.gameObject == ai.gameObject);
        GameObject shadow = null;
        try { shadow = snakeGuyActor.ShadowObject; } catch (Exception) { shadow = null; }
        tk2dSpriteAnimator shadowAnimator = null;
        if (shadow != null)
        {
            try { shadowAnimator = shadow.GetComponent<tk2dSpriteAnimator>(); } catch (Exception) { shadowAnimator = null; }
        }
        snakeGuyShadowAnimatorPresent = shadowAnimator != null;
        try { snakeGuyGunPivotPresent = snakeGuyActor.GunPivot != null; } catch (Exception) { snakeGuyGunPivotPresent = false; }
        try
        {
            snakeGuyBodyPartControllerPresent = snakeGuyActor.GetComponentInChildren<BodyPartController>(true) != null;
        }
        catch (Exception) { snakeGuyBodyPartControllerPresent = false; }
        List<string> childNames = new List<string>();
        if (animator != null && animator.Library != null && animator.Library.clips != null)
        {
            tk2dSpriteAnimationClip[] clips = animator.Library.clips;
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] == null) continue;
                childNames.Add(clips[i].name);
                if (String.Equals(clips[i].name, SnakeGuyChildClip, StringComparison.Ordinal))
                {
                    snakeGuyChildAttackFrames = clips[i].frames == null ? 0 : clips[i].frames.Length;
                    snakeGuyChildAttackFps = clips[i].fps;
                }
                if (String.Equals(clips[i].name, "blank", StringComparison.Ordinal))
                    snakeGuyBlankFrames = clips[i].frames == null ? 0 : clips[i].frames.Length;
            }
        }
        List<string> rootNames = new List<string>();
        tk2dSpriteAnimator rootAnimator = null;
        try { rootAnimator = snakeGuyActor.spriteAnimator; } catch (Exception) { rootAnimator = null; }
        if (rootAnimator != null && rootAnimator.Library != null && rootAnimator.Library.clips != null)
        {
            tk2dSpriteAnimationClip[] clips = rootAnimator.Library.clips;
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] == null) continue;
                rootNames.Add(clips[i].name);
                if (String.Equals(clips[i].name, SnakeGuyRootClip, StringComparison.Ordinal))
                {
                    snakeGuyRootAttackFrames = clips[i].frames == null ? 0 : clips[i].frames.Length;
                    snakeGuyRootAttackFps = clips[i].fps;
                }
            }
        }
        snakeGuyChildClipNames = String.Join(",", childNames.ToArray());
        snakeGuyRootClipNames = String.Join(",", rootNames.ToArray());
    }

    // ---------------------------------------------------------------- sampling (LateUpdate)

    private void ObserveSnakeGuyPartsPoseFrame()
    {
        if (!snakeGuyRunning) return;
        if (snakeGuyFrameTable != null && snakeGuyFrameDeltas.Count < SnakeGuyMaxFrameRows)
        {
            float deltaMs = Time.unscaledDeltaTime * 1000f;
            snakeGuyFrameDeltas.Add(deltaMs);
            snakeGuyFrameTable.WriteLine(Time.frameCount.ToString(CultureInfo.InvariantCulture)
                + "\t" + SnakeGuyF(Time.realtimeSinceStartup)
                + "\t" + SnakeGuyF(deltaMs)
                + "\t" + GC.CollectionCount(0).ToString(CultureInfo.InvariantCulture)
                + "\t" + GC.CollectionCount(1).ToString(CultureInfo.InvariantCulture)
                + "\t" + GC.CollectionCount(2).ToString(CultureInfo.InvariantCulture));
            if (snakeGuyFrameDeltas.Count % 300 == 0) snakeGuyFrameTable.Flush();
        }
        SnakeGuyPartsPoseSampleAnimatorSequence();
        SnakeGuyPartsPoseSampleCamera();
        if (role == "A") SnakeGuyPartsPoseSampleHost();
        else SnakeGuyPartsPoseSampleClient();
    }

    // ③ 连续序列：每帧记录子/根动画器 enabled/activeInHierarchy/Playing/CurrentFrame 与
    // actor State/HasBeenAwoken/invisibleUntilAwaken；有界、超限只记 drops，不伪造。
    private void SnakeGuyPartsPoseSampleAnimatorSequence()
    {
        AIActor actor = role == "A" ? snakeGuyActor : snakeGuyReplica;
        if (actor == null || actor.gameObject == null) return;
        if (snakeGuyAnimatorSequence.Count >= SnakeGuyMaxAnimatorSamples)
        {
            snakeGuyAnimatorSequenceDrops++;
            return;
        }
        tk2dSpriteAnimator childAnimator = null;
        GameObject childObject = null;
        tk2dSpriteAnimator rootAnimator = null;
        try
        {
            Transform child = actor.transform.Find(SnakeGuyChildPath);
            childObject = child == null ? null : child.gameObject;
            childAnimator = child == null ? null : child.GetComponent<tk2dSpriteAnimator>();
            rootAnimator = actor.spriteAnimator;
        }
        catch (Exception) { }
        bool childEnabled = false, childActive = false, childPlaying = false;
        bool rootEnabled = false, rootActive = false, rootPlaying = false;
        int childFrame = -1, rootFrame = -1, state = -1;
        bool awoken = false, engaged = false, invisible = false;
        try { childEnabled = childAnimator != null && childAnimator.enabled; } catch (Exception) { }
        try { childActive = childObject != null && childObject.activeInHierarchy; } catch (Exception) { }
        try { childPlaying = childAnimator != null && childAnimator.Playing; } catch (Exception) { }
        try { childFrame = childAnimator == null ? -1 : childAnimator.CurrentFrame; } catch (Exception) { }
        try { rootEnabled = rootAnimator != null && rootAnimator.enabled; } catch (Exception) { }
        try { rootActive = actor.gameObject.activeInHierarchy; } catch (Exception) { }
        try { rootPlaying = rootAnimator != null && rootAnimator.Playing; } catch (Exception) { }
        try { rootFrame = rootAnimator == null ? -1 : rootAnimator.CurrentFrame; } catch (Exception) { }
        try { state = (int)actor.State; } catch (Exception) { }
        try { awoken = actor.HasBeenAwoken; } catch (Exception) { }
        try { engaged = actor.HasBeenEngaged; } catch (Exception) { }
        try { invisible = actor.invisibleUntilAwaken; } catch (Exception) { }
        snakeGuyActorState = state;
        snakeGuyHasBeenAwoken = awoken;
        snakeGuyEngaged = engaged;
        snakeGuyInvisibleUntilAwaken = invisible;
        snakeGuyAnimatorSequence.Add(ChancebulonObject(
            "frame", Time.frameCount, "role", role,
            "childEnabled", childEnabled, "childActive", childActive,
            "childPlaying", childPlaying, "childFrame", childFrame,
            "rootEnabled", rootEnabled, "rootActive", rootActive,
            "rootPlaying", rootPlaying, "rootFrame", rootFrame,
            "state", state, "hasBeenAwoken", awoken, "hasBeenEngaged", engaged,
            "invisibleUntilAwaken", invisible));
    }

    private void SnakeGuyPartsPoseSampleCamera()
    {
        if (snakeGuyCameraSampled) return;
        CameraController controller = GameManager.Instance == null ? null : GameManager.Instance.MainCameraController;
        Camera camera = controller == null ? null : controller.Camera;
        if (camera == null) return;
        snakeGuyCameraSampled = true;
        snakeGuyCameraSize = camera.orthographicSize;
        snakeGuyCameraAspect = camera.aspect;
        snakeGuyCameraPosition = camera.transform.position;
    }

    private Camera SnakeGuyPartsPoseCamera()
    {
        CameraController controller = GameManager.Instance == null ? null : GameManager.Instance.MainCameraController;
        return controller == null ? null : controller.Camera;
    }

    private bool SnakeGuyPartsPoseOnScreen(Transform target)
    {
        Camera camera = SnakeGuyPartsPoseCamera();
        if (camera == null || target == null) return false;
        Vector3 viewport = camera.WorldToViewportPoint(target.position);
        return viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f && viewport.y >= 0f && viewport.y <= 1f;
    }

    private object SnakeGuyPartsPoseFindState(AIActor actor, out int key)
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

    private string SnakeGuyPartsPoseResolveClip(tk2dSpriteAnimator animator, uint hash)
    {
        if (animator == null || animator.Library == null || animator.Library.clips == null) return null;
        tk2dSpriteAnimationClip[] clips = animator.Library.clips;
        for (int i = 0; i < clips.Length; i++)
        {
            if (clips[i] == null || clips[i].name == null) continue;
            if (EnemyChildAnimWire.HashText(clips[i].name) == hash) return clips[i].name;
        }
        return null;
    }

    private string SnakeGuyPartsPoseRootClip(AIActor actor)
    {
        // 产品对 B 端副本 root 同样是直接 Play(clip)（不经过 ChildAnimator）：客户端必须读
        // snakeGuyReplica；只读 host 的 snakeGuyActor 会让 B 端每行 rootClip 恒 null。
        try
        {
            if (actor == null || actor.spriteAnimator == null) return null;
            tk2dSpriteAnimationClip clip = actor.spriteAnimator.CurrentClip;
            return clip == null ? null : clip.name;
        }
        catch (Exception) { return null; }
    }

    private void SnakeGuyPartsPoseRecordRow(string peerRole, object state, int key, bool host)
    {
        uint seq = SnakeGuyStateMember<uint>(state, "childAnimSeq");
        if (snakeGuyRows.Count >= SnakeGuyMaxRows) { snakeGuyRowDrops++; return; }
        byte frame = SnakeGuyStateMember<byte>(state, "childAnimFrame");
        byte clipIndex = SnakeGuyStateMember<byte>(state, "childAnimClipIndex");
        uint clipHash = SnakeGuyStateMember<uint>(state, "childAnimClipHash");
        bool visible = SnakeGuyStateMember<bool>(state, "childAnimVisible");
        uint hostUtcMs = SnakeGuyStateMember<uint>(state, "childAnimHostUtcMs");
        uint appliedUtcMs = SnakeGuyStateMember<uint>(state, "childAnimAppliedUtcMs");
        short x = SnakeGuyStateMember<short>(state, "childAnimX");
        short y = SnakeGuyStateMember<short>(state, "childAnimY");
        short z = SnakeGuyStateMember<short>(state, "childAnimZ");
        short rot = SnakeGuyStateMember<short>(state, "childAnimRot");
        short scale = SnakeGuyStateMember<short>(state, "childAnimScale");
        AIActor actor = host ? snakeGuyActor : snakeGuyReplica;
        tk2dSpriteAnimator childAnimator = null;
        try
        {
            AIAnimator childAi = actor == null || actor.aiAnimator == null ? null : actor.aiAnimator.ChildAnimator;
            childAnimator = childAi == null ? null : childAi.spriteAnimator;
        }
        catch (Exception) { childAnimator = null; }
        string childClip = SnakeGuyPartsPoseResolveClip(childAnimator, clipHash);
        string liveChildClip = null;
        try
        {
            if (childAnimator != null && childAnimator.CurrentClip != null) liveChildClip = childAnimator.CurrentClip.name;
        }
        catch (Exception) { liveChildClip = null; }
        string rootClip = SnakeGuyPartsPoseRootClip(actor);
        Transform child = null;
        try { child = actor == null ? null : actor.transform.Find(SnakeGuyChildPath); } catch (Exception) { child = null; }
        bool onScreen = SnakeGuyPartsPoseOnScreen(child);
        if (host) snakeGuyHostRows++; else snakeGuyClientRows++;
        if (visible) snakeGuyChildVisibleSamples++;
        if (onScreen) snakeGuyChildOnScreenSamples++;
        if (String.Equals(childClip, SnakeGuyChildClip, StringComparison.Ordinal)) snakeGuyChildClipSamples++;
        if (childClip != null && rootClip != null && String.Equals(childClip, rootClip, StringComparison.Ordinal))
            snakeGuyRootEqualsChildSamples++;
        if (childClip != null && !String.Equals(childClip, SnakeGuyChildClip, StringComparison.Ordinal))
            snakeGuyWrongChildClipSamples++;
        if (rootClip == null) snakeGuyWrongRootClipSamples++;
        if (String.Equals(rootClip, SnakeGuyRootClip, StringComparison.Ordinal)) snakeGuyRootAttackSamples++;
        int wave = host ? snakeGuyCurrentWave : snakeGuyClientWaves - 1;
        int waveFrame = 0;
        if (wave >= 0)
        {
            int startFrame = host
                ? (wave < snakeGuyWaveStarts.Count ? snakeGuyWaveStarts[wave] : Time.frameCount)
                : snakeGuyLastClientWaveStartFrame;
            waveFrame = Time.frameCount - startFrame;
        }
        if (host && snakeGuyCurrentWave >= 0 && !snakeGuyWaveEntrySeen(snakeGuyCurrentWave))
            snakeGuyAddWaveEntry(snakeGuyCurrentWave, seq, Time.frameCount, (int)frame, childClip, rootClip);
        Dictionary<string, object> row = ChancebulonObject(
            "role", peerRole, "seq", seq, "utcMs", host ? hostUtcMs : appliedUtcMs,
            "hostUtcMs", hostUtcMs, "appliedUtcMs", appliedUtcMs,
            "frame", (int)frame, "appliedFrame", host ? -1 : (int)frame,
            "clipIndex", (int)clipIndex,
            "clipHash", clipHash.ToString("X8", CultureInfo.InvariantCulture),
            "childClip", childClip, "liveChildClip", liveChildClip, "rootClip", rootClip,
            "visible", visible, "onScreen", onScreen,
            "x", x, "y", y, "z", z, "rot", rot, "scale", scale,
            "wave", wave, "waveFrame", waveFrame, "sampleFrame", Time.frameCount,
            "hostFrame", host ? Time.frameCount : 0,
            "latencyMs", host ? 0 : SnakeGuySignedLatencyMs(hostUtcMs, appliedUtcMs),
            "key", key);
        snakeGuyRows.Add(row);
        if (host) { snakeGuyLastHostSeq = seq; snakeGuyLastHostFrame = Time.frameCount; }
        else { snakeGuyLastClientSeq = seq; snakeGuyLastClientFrame = Time.frameCount; }
    }

    private void SnakeGuyPartsPoseSampleHost()
    {
        if (snakeGuyCurrentWave < 0) return;
        int key;
        object state = SnakeGuyPartsPoseFindState(snakeGuyActor, out key);
        if (state == null) return;
        if (snakeGuyWireId < 0) snakeGuyWireId = key;
        uint seq = SnakeGuyStateMember<uint>(state, "childAnimSeq");
        if (seq == 0u || seq == snakeGuyLastHostSeq) return;
        snakeGuyLastHostSeq = seq;
        if (SnakeGuyPartsPoseStateClipName(state, snakeGuyActor) != SnakeGuyChildClip) return;
        SnakeGuyPartsPoseRecordRow("A", state, key, true);
    }

    private string SnakeGuyPartsPoseStateClipName(object state, AIActor actor)
    {
        try
        {
            uint clipHash = SnakeGuyStateMember<uint>(state, "childAnimClipHash");
            tk2dSpriteAnimator animator = null;
            if (actor != null && actor.aiAnimator != null && actor.aiAnimator.ChildAnimator != null)
                animator = actor.aiAnimator.ChildAnimator.spriteAnimator;
            return SnakeGuyPartsPoseResolveClip(animator, clipHash);
        }
        catch (Exception) { return null; }
    }

    private bool snakeGuyWaveEntrySeen(int wave)
    {
        for (int i = 0; i < snakeGuyWaveEntries.Count; i++) if (snakeGuyWaveEntries[i].wave == wave) return true;
        return false;
    }

    private void snakeGuyAddWaveEntry(int wave, uint seq, int frame, int frameIndex, string clip, string rootClip)
    {
        SnakeGuyWaveEntry entry = new SnakeGuyWaveEntry();
        entry.wave = wave;
        entry.seq = seq;
        entry.frame = frame;
        entry.frameIndex = frameIndex;
        entry.clip = clip;
        entry.rootClip = rootClip;
        snakeGuyWaveEntries.Add(entry);
    }

    private int snakeGuyLastClientWaveStartFrame;
    private int snakeGuyLastAppliedFrame = -1;

    private void SnakeGuyPartsPoseSampleClient()
    {
        if (snakeGuyReplica == null) SnakeGuyPartsPoseFindReplica();
        if (snakeGuyReplica == null) return;
        int key;
        object state = SnakeGuyPartsPoseFindState(snakeGuyReplica, out key);
        if (state == null) return;
        uint seq = SnakeGuyStateMember<uint>(state, "childAnimSeq");
        if (seq == 0u || seq == snakeGuyLastClientSeq) return;
        snakeGuyLastClientSeq = seq;
        if (SnakeGuyPartsPoseStateClipName(state, snakeGuyReplica) != SnakeGuyChildClip) return;
        byte frame = SnakeGuyStateMember<byte>(state, "childAnimFrame");
        bool newWave = frame == 0 && (snakeGuyClientWaves == 0 || snakeGuyLastAppliedFrame != 0);
        if (newWave)
        {
            snakeGuyClientWaves++;
            snakeGuyLastClientWaveStartFrame = Time.frameCount;
        }
        snakeGuyLastAppliedFrame = frame;
        SnakeGuyPartsPoseRecordRow("B", state, key, false);
    }

    private void SnakeGuyPartsPoseFindReplica()
    {
        if (snakeGuyReplicaFound && snakeGuyReplica != null) return;
        List<AIActor> all = StaticReferenceManager.AllEnemies;
        if (all == null) return;
        for (int i = 0; i < all.Count; i++)
        {
            AIActor candidate = all[i];
            if (candidate == null || candidate.gameObject == null) continue;
            string name = candidate.name;
            if (name == null || !name.StartsWith("EtgmEnemy_", StringComparison.Ordinal)) continue;
            if (!String.Equals(candidate.EnemyGuid, EnemyChildAnimWire.SnakeGuyGuid, StringComparison.OrdinalIgnoreCase))
                continue;
            snakeGuyReplica = candidate;
            snakeGuyReplicaFound = true;
            try
            {
                Transform child = candidate.transform.Find(SnakeGuyChildPath);
                tk2dSpriteAnimator childAnimator = child == null ? null : child.GetComponent<tk2dSpriteAnimator>();
                AIAnimator childAi = child == null ? null : child.GetComponent<AIAnimator>();
                snakeGuyReplicaChildAnimatorPresent = childAnimator != null;
                snakeGuyReplicaChildAnimatorEnabled = childAnimator != null && childAnimator.enabled;
                snakeGuyReplicaChildAiEnabled = childAi != null && childAi.enabled;
            }
            catch (Exception) { }
            Log("SNAKE-GUY-PARTS-POSE REPLICA name=" + name + " guid=" + candidate.EnemyGuid);
            return;
        }
    }

    // ---------------------------------------------------------------- checks coroutine

    private IEnumerator SnakeGuyPartsPoseChecks()
    {
        // C# 迭代器不允许在带 catch 的 try 里 yield：外层只驱动内层并捕获异常，
        // 收尾/证据固定在驱动结束后执行一次（异常路径也一样）。
        IEnumerator run = SnakeGuyPartsPoseRun();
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
                SnakeGuyHarnessFailure("fixture exception: " + error.GetType().Name + ": " + error.Message);
                Log("SNAKE-GUY-PARTS-POSE EXCEPTION " + error);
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
        SnakeGuyPartsPoseFinish();
    }

    private void SnakeGuyPartsPoseFinish()
    {
        bool restored = false;
        snakeGuyRunning = false;
        SnakeGuyPartsPoseFinishReadings();
        SnakeGuyPartsPoseChecksCore();
        SnakeGuyPartsPoseWriteEvidence();
        if (fixtureHealthArmed) restored = InstanceRestoreFixtureHealth();
        if (snakeGuyActor != null && snakeGuyActor.gameObject != null)
        {
            try { UnityEngine.Object.Destroy(snakeGuyActor.gameObject); } catch (Exception) { }
            snakeGuyActor = null;
        }
        if (!restored && fixtureHealthArmed) Log("SNAKE-GUY-PARTS-POSE fixture health restore did not run");
    }

    private IEnumerator SnakeGuyPartsPoseRun()
    {
        PlayerController player = null;
        projectileInstanceIssue = SnakeGuyPartsPoseIssue;
            snakeGuyWavesRequested = 2;
            string countArg = Arg("-etgm-projectile-count");
            int parsedCount;
            if (countArg != null && int.TryParse(countArg, NumberStyles.Integer,
                CultureInfo.InvariantCulture, out parsedCount) && parsedCount > 0)
                snakeGuyWavesRequested = Math.Min(parsedCount, 12);
            snakeGuySecondsRequested = 40f;
            string secondsArg = Arg("-etgm-projectile-seconds");
            float parsedSeconds;
            if (secondsArg != null && float.TryParse(secondsArg, NumberStyles.Float,
                CultureInfo.InvariantCulture, out parsedSeconds) && parsedSeconds > 0f)
                snakeGuySecondsRequested = Mathf.Min(parsedSeconds, 90f);
            player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
            if (player == null || player.healthHaver == null || player.CurrentRoom == null)
            {
                SnakeGuyHarnessFailure("no native current player/room");
                yield break;
            }
            RoomHandler room = player.CurrentRoom;
            instanceRoomName = room.GetRoomName();
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            string arenaProblem = null;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(
                room, out arenaProblem, out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            instanceArenaProblem = arenaProblem;
            instanceArenaEntrance = instanceArenaRequested && ProjectileInstanceArena.IsGeneratedEntrance(room);
            ProjectileInstanceArena.CountGeneratedCells(room, out instanceArenaOpenCells, out instanceArenaTotalCells);
            instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash")).ToString("X8",
                CultureInfo.InvariantCulture);
            instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            bool arenaOk = instanceArenaRequested && instanceArenaIdentityOk && instanceArenaEntrance;
            Log("SNAKE-GUY-PARTS-POSE ARENA room=" + instanceRoomName + " identity=" + instanceArenaIdentity
                + " roomIndex=" + instanceArenaRoomIndex.ToString(CultureInfo.InvariantCulture)
                + " prototypeIndex=" + instanceArenaPrototypeIndex.ToString(CultureInfo.InvariantCulture)
                + " entrance=" + (instanceArenaEntrance ? 1 : 0) + " layout=" + instanceArenaLayoutHash
                + " openCells=" + instanceArenaOpenCells.ToString(CultureInfo.InvariantCulture)
                + "/" + instanceArenaTotalCells.ToString(CultureInfo.InvariantCulture));
            if (!arenaOk)
                SnakeGuyHarnessFailure("fixture arena identity/entrance is not verified: "
                    + (instanceArenaProblem == null ? "arena not requested" : instanceArenaProblem));
            RequestFixtureHealth();
            // 2 人直连时每端只看到 **1** 个远端连接（实测日志 peers=1/remotes=1）；旧判据
            // `SnakeGuyPeers() >= 2` 把“连接数”当“人数”，必然超时（#207 Motion FAIL_HARNESS
            // 根因）。期望值从 probe 自己的角色表推出：本票只准入 RoleCount=2 ⇒ direct-2p
            // 期望 1 个远端连接 + 1 个远端玩家；将来若准入更大 RoleCount，这里随之变化而不是 2。
            float sessionSeconds = snakeGuySecondsRequested + 20f;
            yield return Wait("snake-guy-parts-pose session",
                delegate { return SnakeGuySessionReady(); }, sessionSeconds,
                delegate
                {
                    return "sessionStarted=" + Field<bool>("sessionStarted")
                        + " peers=" + SnakeGuyPeers() + "/" + SnakeGuyExpectedRemotePeers()
                        + " remotes=" + SnakeGuyRemotePlayers() + "/" + SnakeGuyExpectedRemotePeers();
                });
            Log("SNAKE-GUY-PARTS-POSE SESSION-READY role=" + role
                + " sessionStarted=" + Field<bool>("sessionStarted")
                + " peers=" + SnakeGuyPeers() + "/" + SnakeGuyExpectedRemotePeers()
                + " remotes=" + SnakeGuyRemotePlayers() + "/" + SnakeGuyExpectedRemotePeers());

            if (role == "A")
            {
                string problem;
                if (!SnakeGuyPartsPoseDiscover(out problem))
                {
                    SnakeGuyHarnessFailure("SnakeGuy discovery: " + problem);
                    yield break;
                }
                Log("SNAKE-GUY-PARTS-POSE DISCOVER entry=" + snakeGuyEntryName + " prefab=" + snakeGuyPrefabName
                    + " guid=" + snakeGuyPrefabGuid + " scanned=" + snakeGuyEntriesScanned
                    + " matched=" + snakeGuyEntriesMatched);
                Vector2 center = room.area.UnitCenter;
                Vector2 point = new Vector2(center.x + 2f, center.y);
                AIActor actor = AIActor.Spawn(snakeGuyPrefab, point, room, false,
                    AIActor.AwakenAnimationType.Default, true);
                snakeGuyActor = actor;
                snakeGuySpawned = actor != null;
                if (actor == null)
                {
                    SnakeGuyHarnessFailure("SnakeGuy prefab spawn returned null");
                    yield break;
                }
                // ③ 原生 engage/awaken 路径：放置时 autoEngage=true，随后 HasBeenEngaged=true 触发
                // OnEngaged → ToggleRenderers（打开 vfx 子动画器）与默认 spawn/awaken 动画；不手工改
                // State，也禁 SetFrame/pump/直接驱子 animator 伪造。
                if (actor.behaviorSpeculator != null) actor.behaviorSpeculator.enabled = false;
                if (actor.aiShooter != null) actor.aiShooter.enabled = false;
                try
                {
                    if (!actor.HasBeenEngaged) actor.HasBeenEngaged = true;
                }
                catch (Exception error)
                {
                    snakeGuyChildStimulusProblem = "native engagement threw " + error.GetType().Name;
                }
                actor.PlayerTarget = player;
                snakeGuyChildStimulus = "native AIActor.Spawn(autoEngage=true) + HasBeenEngaged=true"
                    + " -> OnEngaged/ToggleRenderers (decompiled AIActor.cs:2477-2537,2077-2093);"
                    + " no SetFrame/pump/direct child animator drive";
                SnakeGuyPartsPoseReadBinding();
                // 产品在它自己的 Update 里登记新敌人，这里必须让出帧；阻塞主线程只会让登记永远
                // 不发生（曾经用 Thread.Sleep，会把真实的 0 次登记误报成 FAIL_HARNESS）。
                float registeredUntil = Time.realtimeSinceStartup + 10f;
                while (Time.realtimeSinceStartup < registeredUntil && snakeGuyWireId < 0)
                {
                    yield return null;
                    int key;
                    object state = SnakeGuyPartsPoseFindState(actor, out key);
                    if (state != null) { snakeGuyWireId = key; snakeGuyRegistered = true; }
                }
                Log("SNAKE-GUY-PARTS-POSE SPAWN actor=" + actor.name + " key="
                    + snakeGuyWireId.ToString(CultureInfo.InvariantCulture)
                    + " registered=" + (snakeGuyRegistered ? 1 : 0));
            }
            else
            {
                float replicaUntil = Time.realtimeSinceStartup + SnakeGuyReplicaSeconds;
                while (snakeGuyReplica == null && Time.realtimeSinceStartup < replicaUntil)
                {
                    SnakeGuyPartsPoseFindReplica();
                    yield return null;
                }
                if (snakeGuyReplica == null)
                {
                    // Product failure (the replica never appeared), not a fixture refusal.
                    SnakeGuyCheck("objectExists", false, "client replica of the registered SnakeGuy exists");
                    yield break;
                }
                SnakeGuyCheck("objectExists", true, "client replica of the registered SnakeGuy exists");
            }
            snakeGuyRunning = true;
            SnakeGuyPartsPoseOpenFrameTable();
            yield return Barrier("snakeguy-ready");
            if (role == "A")
            {
                yield return SnakeGuyPartsPoseSettle();
                yield return Barrier("snakeguy-observe");
                for (int wave = 0; wave < snakeGuyWavesRequested; wave++)
                {
                    snakeGuyCurrentWave = wave;
                    snakeGuyWaveStarts.Add(Time.frameCount);
                    try
                    {
                        if (snakeGuyActor != null && snakeGuyActor.aiAnimator != null)
                            snakeGuyActor.aiAnimator.PlayUntilCancelled(SnakeGuyRootClip, true);
                    }
                    catch (Exception error)
                    {
                        SnakeGuyHarnessFailure("native attack entry threw: " + error.GetType().Name);
                        break;
                    }
                    int startFrame = Time.frameCount;
                    while (Time.frameCount - startFrame < SnakeGuyWaveFrames) yield return null;
                    if (snakeGuyCapturesRequested < SnakeGuyMaxCaptures)
                        yield return SnakeGuyPartsPoseCapture("wave" + wave);
                }
                snakeGuyCurrentWave = -1;
                yield return Barrier("snakeguy-waves-end");
            }
            else
            {
                yield return Barrier("snakeguy-observe");
                float watchUntil = Time.realtimeSinceStartup + SnakeGuyWavesEndSeconds;
                int capturedWave = 0;
                while (Time.realtimeSinceStartup < watchUntil
                    && !File.Exists(Path.Combine(root, "A-snakeguy-waves-end.ok")))
                {
                    if (snakeGuyClientWaves > capturedWave && snakeGuyCapturesRequested < SnakeGuyMaxCaptures)
                    {
                        yield return SnakeGuyPartsPoseCapture("wave" + (snakeGuyClientWaves - 1));
                        capturedWave = snakeGuyClientWaves;
                    }
                    yield return null;
                }
                yield return Barrier("snakeguy-waves-end");
            }
    }

    private int SnakeGuyPeers()
    {
        try
        {
            IDictionary peers = Field<IDictionary>("peers");
            return peers == null ? 0 : peers.Count;
        }
        catch (Exception) { return 0; }
    }

    // 本票只准入 2 人直连：每端看到的“远端连接/远端玩家”各 1，而不是“人数 2”。
    // 期望值由 probe 自己的角色表给出，避免再次把连接数当成玩家数。
    private int SnakeGuyExpectedRemotePeers()
    {
        if (roles != null && roles.Length > 1) return roles.Length - 1;
        return 1;
    }

    private int SnakeGuyRemotePlayers()
    {
        try
        {
            IDictionary remotes = Field<IDictionary>("remotePlayers");
            return remotes == null ? 0 : remotes.Count;
        }
        catch (Exception) { return 0; }
    }

    private bool SnakeGuySessionReady()
    {
        int expected = SnakeGuyExpectedRemotePeers();
        return Field<bool>("sessionStarted") && SnakeGuyPeers() >= expected
            && SnakeGuyRemotePlayers() >= expected;
    }

    private IEnumerator SnakeGuyPartsPoseSettle()
    {
        float until = Time.realtimeSinceStartup + SnakeGuySettleSeconds;
        while (Time.realtimeSinceStartup < until) yield return null;
    }

    private void SnakeGuyPartsPoseOpenFrameTable()
    {
        snakeGuyFrameTable = new StreamWriter(Path.Combine(output,
            "snake-guy-parts-pose-frames-" + role + ".tsv"));
        snakeGuyFrameTable.WriteLine("frame\tseconds\tdeltaMs\tgc0\tgc1\tgc2");
        snakeGuyFrameTable.Flush();
        snakeGuyWindowStartSeconds = Time.realtimeSinceStartup;
        snakeGuyGc0Start = GC.CollectionCount(0);
        snakeGuyGc1Start = GC.CollectionCount(1);
        snakeGuyGc2Start = GC.CollectionCount(2);
    }

    private IEnumerator SnakeGuyPartsPoseCapture(string label)
    {
        snakeGuyCapturesRequested++;
        string name = "snake-guy-parts-pose-" + role + "-" + label + ".png";
        string path = Path.Combine(output, name);
        float requestedSeconds = Time.realtimeSinceStartup;
        CaptureProbeScreenshot(path);
        yield return WaitForPhotoFrame("snake-guy-parts-pose " + label);
        // ScreenCapture 是异步落盘：上一轮实测 PNG 在检查后 2.57–3.03s 才出现且 bytes>0，
        // 固定等一个 null 帧就检查必然抢跑。这里保留超时门，逐帧轮询“出现且非空”，
        // 并把落盘等待时长/轮询帧数写进证据；落盘慢本身不算失败，只有超时仍为空才记夹具问题。
        float deadline = requestedSeconds + SnakeGuyCaptureLandSeconds;
        long bytes = -1;
        string sha = null;
        int polls = 0;
        float landedSeconds = -1f;
        int landedFrame = -1;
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
                        sha = SnakeGuySha256(path);
                        landedSeconds = Time.realtimeSinceStartup - requestedSeconds;
                        landedFrame = Time.frameCount;
                        break;
                    }
                }
            }
            catch (Exception error) { snakeGuyCaptureProblem = error.GetType().Name; }
            yield return null;
        }
        if (bytes <= 0)
            snakeGuyCaptureProblem = "capture did not land within "
                + SnakeGuyCaptureLandSeconds.ToString("0.#", CultureInfo.InvariantCulture) + "s: " + name;
        snakeGuyCaptures.Add(ChancebulonObject("label", label, "file", name, "bytes", bytes,
            "sha256", sha, "frame", landedFrame < 0 ? Time.frameCount : landedFrame,
            "seconds", Time.realtimeSinceStartup, "landedSeconds", landedSeconds,
            "pollFrames", polls, "landTimeoutSeconds", SnakeGuyCaptureLandSeconds,
            "childVisibleSamples", snakeGuyChildVisibleSamples,
            "childOnScreenSamples", snakeGuyChildOnScreenSamples));
        Log("SNAKE-GUY-PARTS-POSE CAPTURE " + label + " bytes=" + bytes.ToString(CultureInfo.InvariantCulture)
            + " landedSeconds=" + landedSeconds.ToString("0.000", CultureInfo.InvariantCulture)
            + " polls=" + polls.ToString(CultureInfo.InvariantCulture));
    }

    private void SnakeGuyPartsPoseFinishReadings()
    {
        if (snakeGuyFrameTable != null)
        {
            try { snakeGuyFrameTable.Flush(); snakeGuyFrameTable.Dispose(); }
            catch (Exception) { }
            snakeGuyFrameTable = null;
        }
        snakeGuyGc0End = GC.CollectionCount(0);
        snakeGuyGc1End = GC.CollectionCount(1);
        snakeGuyGc2End = GC.CollectionCount(2);
        // ③ 子相位覆盖：走原生 engage/awaken 路径后，按 wave 统计子帧 distinct/推进区间；
        // 同时看连续 animator 序列里子动画器 CurrentFrame 是否推进。能推进→wrapper 补每轮
        // 子帧推进覆盖 + join frame 差；证明原生确实静态→childFrameProgression=static uncovered，
        // 不阻塞 Motion/Performance，也不伪造帧。
        snakeGuyChildFrameMax = -1;
        snakeGuyChildFrameSamples = 0;
        snakeGuyChildWaveProgression.Clear();
        Dictionary<int, HashSet<int>> waveFrames = new Dictionary<int, HashSet<int>>();
        for (int i = 0; i < snakeGuyRows.Count; i++)
        {
            Dictionary<string, object> row = snakeGuyRows[i];
            int frame = Convert.ToInt32(row["frame"], CultureInfo.InvariantCulture);
            if (frame > 0)
            {
                snakeGuyChildFrameSamples++;
                if (frame > snakeGuyChildFrameMax) snakeGuyChildFrameMax = frame;
            }
            int wave = Convert.ToInt32(row["wave"], CultureInfo.InvariantCulture);
            if (wave < 0) continue;
            HashSet<int> frames;
            if (!waveFrames.TryGetValue(wave, out frames))
            {
                frames = new HashSet<int>();
                waveFrames[wave] = frames;
            }
            frames.Add(frame);
        }
        int progressedWaves = 0;
        foreach (KeyValuePair<int, HashSet<int>> pair in waveFrames)
        {
            List<int> sorted = new List<int>(pair.Value);
            sorted.Sort();
            int min = sorted[0], max = sorted[sorted.Count - 1];
            bool progressed = sorted.Count >= 2;
            if (progressed) progressedWaves++;
            snakeGuyChildWaveProgression.Add(ChancebulonObject(
                "wave", pair.Key, "rows", sorted.Count, "distinct", sorted.Count,
                "min", min, "max", max, "range", max - min, "progressed", progressed,
                "frames", string.Join(",", sorted.ConvertAll(delegate(int value) {
                    return value.ToString(CultureInfo.InvariantCulture);
                }).ToArray())));
        }
        HashSet<int> sequenceFrames = new HashSet<int>();
        int sequenceMin = int.MaxValue, sequenceMax = int.MinValue;
        for (int i = 0; i < snakeGuyAnimatorSequence.Count; i++)
        {
            int childFrame = Convert.ToInt32(snakeGuyAnimatorSequence[i]["childFrame"], CultureInfo.InvariantCulture);
            if (childFrame < 0) continue;
            sequenceFrames.Add(childFrame);
            if (childFrame < sequenceMin) sequenceMin = childFrame;
            if (childFrame > sequenceMax) sequenceMax = childFrame;
        }
        snakeGuyChildSequenceDistinct = sequenceFrames.Count;
        snakeGuyChildSequenceMin = sequenceFrames.Count == 0 ? -1 : sequenceMin;
        snakeGuyChildSequenceMax = sequenceFrames.Count == 0 ? -1 : sequenceMax;
        // 票面对象是攻击子相位：推进只看 per-wave 已应用行；spawn/awaken 期序列只作原始证据发布。
        snakeGuyChildFrameProgression = progressedWaves > 0 ? "progressed" : "static";
        if (snakeGuyChildFrameProgression == "static")
        {
            string reason = !String.IsNullOrEmpty(snakeGuyChildStimulusProblem)
                ? snakeGuyChildStimulusProblem
                : "native engage/awaken path ran but no child frame progression was observed";
            snakeGuyUnobserved.Add("childPhase: childFrameProgression=static (" + reason
                + "; per-wave child frames and the raw animator sequence are published)");
        }
    }

    // ---------------------------------------------------------------- checks + evidence

    private void SnakeGuyPartsPoseChecksCore()
    {
        bool isA = role == "A";
        if (isA)
        {
            SnakeGuyCheck("objectExists", snakeGuyPrefab != null, "EnemyDatabase entry carries the #207 GUID");
            SnakeGuyCheck("objectExists", snakeGuySpawned, "the original prefab spawned as a real AIActor");
            SnakeGuyCheck("objectExists", snakeGuyRegistered, "the spawned actor is registered in the product table");
            SnakeGuyCheck("objectExists", snakeGuyChildPathFound, "the actor has the 'vfx' child path");
            SnakeGuyCheck("objectExists", snakeGuyChildAnimatorPresent,
                "the vfx child carries its own tk2dSpriteAnimator");
            SnakeGuyCheck("objectExists", snakeGuyChildAiAnimatorPresent, "the vfx child carries an AIAnimator");
            SnakeGuyCheck("objectExists", snakeGuyRootChildAnimatorLink,
                "the root AIAnimator.ChildAnimator is the vfx child's AIAnimator");
            SnakeGuyCheck("objectExists", !snakeGuyShadowAnimatorPresent,
                "the shadow object has no animator (it cannot stand in for the child phase)");
            SnakeGuyCheck("objectExists", snakeGuyChildAttackFrames == 19,
                "the vfx child clip " + SnakeGuyChildClip + " has 19 frames");
            SnakeGuyCheck("objectExists", snakeGuyRootAttackFrames == 15,
                "the root clip " + SnakeGuyRootClip + " has 15 frames");
            SnakeGuyCheck("objectExists", snakeGuyBlankFrames == 1, "the blank clip has 1 frame");
            SnakeGuyCheck("objectExists", !snakeGuyGunPivotPresent && !snakeGuyBodyPartControllerPresent,
                "there is no named mount (GunPivot/body-part controller) on this actor");
        }
        else
        {
            SnakeGuyCheck("objectExists", snakeGuyReplicaFound, "the product replica of the ticket GUID exists");
            SnakeGuyCheck("objectExists", snakeGuyReplicaChildAnimatorPresent,
                "the replica's vfx child carries the same tk2dSpriteAnimator");
            SnakeGuyCheck("objectExists", !snakeGuyReplicaChildAnimatorEnabled && !snakeGuyReplicaChildAiEnabled,
                "the replica's vfx animator/AIAnimator stay disabled (the channel applies frames by hand)");
        }
        SnakeGuyCheck("screenVisible", snakeGuyCameraSampled, "the main camera was sampled this round");
        SnakeGuyCheck("screenVisible", snakeGuyChildVisibleSamples > 0,
            "the vfx child renderer was visible on at least one sampled row");
        SnakeGuyCheck("screenVisible", snakeGuyChildOnScreenSamples > 0,
            "the vfx child was inside the camera viewport on at least one sampled row");
        bool captureLanded = false;
        for (int i = 0; i < snakeGuyCaptures.Count; i++)
            if (Convert.ToInt64(snakeGuyCaptures[i]["bytes"], CultureInfo.InvariantCulture) > 0) captureLanded = true;
        SnakeGuyCheck("screenVisible", captureLanded, "at least one real screenshot landed on disk");

        if (isA)
        {
            SnakeGuyCheck("peersSync", snakeGuyHostRows > 0, "the authority recorded sent child-phase rows");
            SnakeGuyCheck("peersSync", snakeGuyWaveEntries.Count == snakeGuyWavesRequested,
                "every driven wave has its own entry row (" + snakeGuyWaveEntries.Count
                + "/" + snakeGuyWavesRequested + ")");
            bool entryFrameZero = true;
            bool entryClip = true;
            for (int i = 0; i < snakeGuyWaveEntries.Count; i++)
            {
                if (snakeGuyWaveEntries[i].frameIndex != 0) entryFrameZero = false;
                if (!String.Equals(snakeGuyWaveEntries[i].clip, SnakeGuyChildClip, StringComparison.Ordinal))
                    entryClip = false;
            }
            SnakeGuyCheck("peersSync", entryFrameZero, "every wave entry starts at child frame 0");
            SnakeGuyCheck("peersSync", entryClip, "every wave entry names the " + SnakeGuyChildClip + " clip");
            SnakeGuyCheck("peersSync", snakeGuyWrongChildClipSamples == 0,
                "no sampled row ever shows a non-" + SnakeGuyChildClip + " child clip");
            SnakeGuyCheck("peersSync", snakeGuyWrongRootClipSamples == 0,
                "the root animator always had a current clip while sampling");
            SnakeGuyCheck("peersSync", snakeGuyRootEqualsChildSamples == 0,
                "the child phase is never replaced by the root 0x10 clip (root != child on every row)");
            SnakeGuyCheck("peersSync", snakeGuyRootAttackSamples > 0 && snakeGuyChildClipSamples > 0,
                "the root really played 'attack' while the child independently played 'attack_vfx'");
            bool entryRootAttack = true;
            for (int i = 0; i < snakeGuyWaveEntries.Count; i++)
                if (!String.Equals(snakeGuyWaveEntries[i].rootClip, SnakeGuyRootClip, StringComparison.Ordinal))
                    entryRootAttack = false;
            SnakeGuyCheck("peersSync", entryRootAttack, "every wave entry has the root playing 'attack'");
        }
        else
        {
            SnakeGuyCheck("peersSync", snakeGuyClientRows > 0,
                "the client recorded applied child-phase rows");
            SnakeGuyCheck("peersSync", snakeGuyClientWaves >= 1,
                "the client observed at least one applied wave entry");
            SnakeGuyCheck("peersSync", snakeGuyWrongChildClipSamples == 0,
                "no applied row ever shows a non-" + SnakeGuyChildClip + " child clip");
            SnakeGuyCheck("peersSync", snakeGuyWrongRootClipSamples == 0,
                "the replica root animator always had a current clip while sampling");
            SnakeGuyCheck("peersSync", snakeGuyRootEqualsChildSamples == 0,
                "the applied child phase is never the root 0x10 clip");
            SnakeGuyCheck("peersSync", snakeGuyChildClipSamples > 0,
                "the client applied the independent attack_vfx child clip");
            // 票面条件 1（轮5 裁定）：entry 瞬间 replica root 允许仍是 idle_front_left；settle 门
            // 用 host 帧 —— rootSettleMs<=500 或 hostFrameDelta<=30（30 帧=host 帧，wrapper 用
            // A hostRows.hostFrame 按 seq join 实测并发布）；client sample delta 只记录不判。
            List<Dictionary<string, object>> clientEntries = SnakeGuyPartsPoseClientWaveRows();
            bool clientEntryRootAllowed = true;
            bool clientSettlePresent = true;
            for (int i = 0; i < clientEntries.Count; i++)
            {
                string atEntry = Convert.ToString(clientEntries[i]["rootClipAtEntry"], CultureInfo.InvariantCulture);
                if (!String.Equals(atEntry, SnakeGuyRootClip, StringComparison.Ordinal)
                    && !String.Equals(atEntry, SnakeGuyRootIdleClip, StringComparison.Ordinal))
                    clientEntryRootAllowed = false;
                if (!Convert.ToBoolean(clientEntries[i]["rootSettled"], CultureInfo.InvariantCulture)
                    || Convert.ToInt32(clientEntries[i]["rootSettleMs"], CultureInfo.InvariantCulture) < 0)
                    clientSettlePresent = false;
            }
            SnakeGuyCheck("peersSync", clientEntries.Count > 0 && clientEntryRootAllowed,
                "every applied wave entry's replica root is 'attack' or the tolerated idle_front_left at t0");
            SnakeGuyCheck("peersSync", clientEntries.Count > 0 && clientSettlePresent,
                "every applied wave entry has a replica-root settle sample (ms + host-frame OR gate is applied by the wrapper)");
            long rejected = 0;
            try { rejected = Field<long>("enemyChildAnimRejected"); } catch (Exception) { rejected = 0; }
            SnakeGuyCheck("peersSync", rejected == 0, "the product rejected no 0xC4 shape");
        }
        SnakeGuyCheck("peersSync", snakeGuyRowDrops == 0, "no child-phase row was dropped by the row cap");

        SnakeGuyCheck("performance", snakeGuyFrameDeltas.Count > 0, "the window frame table has samples");
        SnakeGuyCheck("performance", snakeGuyFrameRowDrops == 0, "no window frame row was dropped");
        SnakeGuyCheck("performance", snakeGuyGc0Start >= 0, "GC counters were captured for this window");

        SnakeGuyPartsPoseMeasureLatency();
        bool all = true;
        for (int i = 0; i < snakeGuyGroupOrder.Length; i++) if (!SnakeGuyGroupPassed(snakeGuyGroupOrder[i])) all = false;
        snakeGuyValidated = true;
        snakeGuyPassed = all && !snakeGuyHarnessFailed;
        if (!all) snakeGuyUnobserved.Add("one or more fixture checks failed; see checks[]");
    }

    private void SnakeGuyPartsPoseMeasureLatency()
    {
        if (role == "A" || snakeGuyRows.Count == 0) return;
        int matched = 0, overBudget = 0, negative = 0, worst = int.MinValue;
        for (int i = 0; i < snakeGuyRows.Count; i++)
        {
            Dictionary<string, object> row = snakeGuyRows[i];
            int latency = Convert.ToInt32(row["latencyMs"], CultureInfo.InvariantCulture);
            matched++;
            if (latency > 500) overBudget++;
            if (latency < -50) negative++;
            if (latency > worst) worst = latency;
        }
        SnakeGuyCheck("peersSync", matched == 0 ? false : overBudget == 0,
            "every applied row's host->apply latency is within 500 ms");
        SnakeGuyCheck("peersSync", negative == 0, "no applied row is older than its host send time");
        Log("SNAKE-GUY-PARTS-POSE LATENCY rows=" + matched.ToString(CultureInfo.InvariantCulture)
            + " worst=" + worst.ToString(CultureInfo.InvariantCulture)
            + " over500=" + overBudget.ToString(CultureInfo.InvariantCulture));
    }

    private Dictionary<string, object> SnakeGuyPartsPoseBindingRow()
    {
        return ChancebulonObject(
            "entryName", snakeGuyEntryName, "prefabName", snakeGuyPrefabName, "prefabGuid", snakeGuyPrefabGuid,
            "entriesScanned", snakeGuyEntriesScanned, "entriesMatched", snakeGuyEntriesMatched,
            "entryScan", snakeGuyEntryScan,
            "childPath", SnakeGuyChildPath, "childPathFound", snakeGuyChildPathFound,
            "childSpritePresent", snakeGuyChildSpritePresent,
            "childAnimatorPresent", snakeGuyChildAnimatorPresent,
            "childAiAnimatorPresent", snakeGuyChildAiAnimatorPresent,
            "rootChildAnimatorLink", snakeGuyRootChildAnimatorLink,
            "shadowAnimatorPresent", snakeGuyShadowAnimatorPresent,
            "gunPivotPresent", snakeGuyGunPivotPresent,
            "bodyPartControllerPresent", snakeGuyBodyPartControllerPresent,
            "childComponents", snakeGuyChildComponents,
            "childClipNames", snakeGuyChildClipNames, "rootClipNames", snakeGuyRootClipNames,
            "childAttackFrames", snakeGuyChildAttackFrames, "childAttackFps", snakeGuyChildAttackFps,
            "rootAttackFrames", snakeGuyRootAttackFrames, "rootAttackFps", snakeGuyRootAttackFps,
            "blankFrames", snakeGuyBlankFrames,
            "bindProblem", snakeGuyBindProblem);
    }

    private Dictionary<string, object> SnakeGuyPartsPoseArenaRow()
    {
        return ChancebulonObject("requested", instanceArenaRequested, "identityOk", instanceArenaIdentityOk,
            "entrance", instanceArenaEntrance, "identity", instanceArenaIdentity,
            "layoutHash", instanceArenaLayoutHash, "roomIndex", instanceArenaRoomIndex,
            "prototypeIndex", instanceArenaPrototypeIndex, "roomName", instanceRoomName,
            "openCells", instanceArenaOpenCells, "totalCells", instanceArenaTotalCells,
            "problem", instanceArenaProblem);
    }

    private List<Dictionary<string, object>> SnakeGuyPartsPoseWaveEntryRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        for (int i = 0; i < snakeGuyWaveEntries.Count; i++)
        {
            SnakeGuyWaveEntry entry = snakeGuyWaveEntries[i];
            rows.Add(ChancebulonObject("wave", entry.wave, "seq", entry.seq, "frame", entry.frame,
                "frameIndex", entry.frameIndex, "clip", entry.clip, "rootClip", entry.rootClip));
        }
        return rows;
    }


    private List<Dictionary<string, object>> SnakeGuyPartsPoseClientWaveRows()
    {
        // 票面容差窗口：entry（child frame=0 的首个已应用行）瞬间 replica root 允许滞后一个
        // 0x10 body 快照（idle_front_left）；以 entry.hostUtcMs 为 t0，在同 wave 后续已应用行
        // 找首个 rootClip==attack 的 settle 行，超过 500 ms / 30 帧才算票面条件 1 违反。
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        HashSet<int> seen = new HashSet<int>();
        snakeGuyRootPendingAtEntry = 0;
        snakeGuyRootSettleMissing = 0;
        snakeGuyRootSettleOverWindow = 0;
        snakeGuyRootSettleWorstMs = -1;
        snakeGuyRootSettleWorstSampleDelta = -1;
        for (int i = 0; i < snakeGuyRows.Count; i++)
        {
            Dictionary<string, object> row = snakeGuyRows[i];
            if (Convert.ToInt32(row["frame"], CultureInfo.InvariantCulture) != 0) continue;
            int wave = Convert.ToInt32(row["wave"], CultureInfo.InvariantCulture);
            if (wave < 0 || !seen.Add(wave)) continue;
            int entrySampleFrame = Convert.ToInt32(row["sampleFrame"], CultureInfo.InvariantCulture);
            string rootClipAtEntry = Convert.ToString(row["rootClip"], CultureInfo.InvariantCulture);
            bool settled = String.Equals(rootClipAtEntry, SnakeGuyRootClip, StringComparison.Ordinal);
            int rootSettleMs = settled ? 0 : -1;
            int rootSettleSampleDelta = settled ? 0 : -1;
            uint rootSettleSeq = settled ? Convert.ToUInt32(row["seq"], CultureInfo.InvariantCulture) : 0u;
            int rootSettleSampleFrame = settled ? entrySampleFrame : -1;
            if (!settled)
            {
                for (int j = i + 1; j < snakeGuyRows.Count; j++)
                {
                    Dictionary<string, object> next = snakeGuyRows[j];
                    if (Convert.ToInt32(next["wave"], CultureInfo.InvariantCulture) != wave) break;
                    if (!String.Equals(Convert.ToString(next["rootClip"], CultureInfo.InvariantCulture),
                        SnakeGuyRootClip, StringComparison.Ordinal)) continue;
                    rootSettleMs = SnakeGuySignedLatencyMs(Convert.ToUInt32(row["hostUtcMs"], CultureInfo.InvariantCulture),
                        Convert.ToUInt32(next["appliedUtcMs"], CultureInfo.InvariantCulture));
                    rootSettleSampleDelta = Convert.ToInt32(next["sampleFrame"], CultureInfo.InvariantCulture)
                        - entrySampleFrame;
                    rootSettleSeq = Convert.ToUInt32(next["seq"], CultureInfo.InvariantCulture);
                    rootSettleSampleFrame = Convert.ToInt32(next["sampleFrame"], CultureInfo.InvariantCulture);
                    settled = true;
                    break;
                }
            }
            if (settled)
            {
                if (rootSettleMs > 500 || rootSettleSampleDelta > 30) snakeGuyRootSettleOverWindow++;
                if (rootSettleMs > snakeGuyRootSettleWorstMs) snakeGuyRootSettleWorstMs = rootSettleMs;
                if (rootSettleSampleDelta > snakeGuyRootSettleWorstSampleDelta)
                    snakeGuyRootSettleWorstSampleDelta = rootSettleSampleDelta;
            }
            else snakeGuyRootSettleMissing++;
            bool rootPendingAtEntry = !String.Equals(rootClipAtEntry, SnakeGuyRootClip, StringComparison.Ordinal);
            if (rootPendingAtEntry) snakeGuyRootPendingAtEntry++;
            rows.Add(ChancebulonObject("wave", wave, "seq", row["seq"], "frame", row["frame"],
                "frameIndex", row["frame"], "clip", row["childClip"],
                // rootClip 发布窗口内 settle 后的真值（attack），entry 瞬间真值单独发布；
                // 未 settle 的行保留 entry 真值，让既有 wrapper 门也如实失败。
                "rootClip", settled ? SnakeGuyRootClip : rootClipAtEntry,
                "rootClipAtEntry", rootClipAtEntry,
                "rootPendingAtEntry", rootPendingAtEntry,
                "rootSettled", settled,
                "rootSettleMs", rootSettleMs,
                "rootSettleSampleDelta", rootSettleSampleDelta,
                "rootSettleSeq", rootSettleSeq,
                "rootSettleSampleFrame", rootSettleSampleFrame,
                "sampleFrame", entrySampleFrame,
                "hostUtcMs", row["hostUtcMs"], "appliedUtcMs", row["appliedUtcMs"],
                "latencyMs", row["latencyMs"]));
        }
        return rows;
    }

    private Dictionary<string, object> SnakeGuyPartsPoseCountersRow()
    {
        Dictionary<string, object> counters = new Dictionary<string, object>();
        counters.Add("sent", snakeGuyFieldLong("enemyChildAnimSentRecords"));
        counters.Add("received", snakeGuyFieldLong("enemyChildAnimReceived"));
        counters.Add("applied", snakeGuyFieldLong("enemyChildAnimApplied"));
        counters.Add("staleSeq", snakeGuyFieldLong("enemyChildAnimStaleSeq"));
        counters.Add("unknownPath", snakeGuyFieldLong("enemyChildAnimUnknownPath"));
        counters.Add("unknownClip", snakeGuyFieldLong("enemyChildAnimUnknownClip"));
        counters.Add("missingActor", snakeGuyFieldLong("enemyChildAnimMissingActor"));
        counters.Add("frameDrops", (long)(snakeGuyRowDrops + snakeGuyFrameRowDrops));
        counters.Add("resolveFailed", snakeGuyFieldLong("enemyChildAnimResolveFailed"));
        counters.Add("indexMismatch", snakeGuyFieldLong("enemyChildAnimIndexMismatch"));
        counters.Add("rejected", snakeGuyFieldLong("enemyChildAnimRejected"));
        return counters;
    }

    private long snakeGuyFieldLong(string name)
    {
        try { return Field<long>(name); } catch (Exception) { return -1; }
    }

    private void SnakeGuyPartsPoseWriteEvidence()
    {
        List<float> times = new List<float>(snakeGuyFrameDeltas);
        times.Sort();
        int over50 = 0, over100 = 0;
        for (int i = 0; i < times.Count; i++)
        {
            if (times[i] > 50f) over50++;
            if (times[i] > 100f) over100++;
        }
        float windowSeconds = snakeGuyWindowStartSeconds <= 0f ? 0f
            : Time.realtimeSinceStartup - snakeGuyWindowStartSeconds;
        Dictionary<string, object> conclusions = new Dictionary<string, object>();
        conclusions.Add("objectExists", SnakeGuyConclusion("objectExists",
            "the live prefab/replica and the 'vfx' child path are the natives the ticket names"));
        conclusions.Add("screenVisible", SnakeGuyConclusion("screenVisible",
            "the child phase is visible in the main camera and at least one real screenshot landed"));
        conclusions.Add("peersSync", SnakeGuyConclusion("peersSync",
            "both peers sample the same child clip by name; seq is one logical clock per entity"));
        conclusions.Add("performance", SnakeGuyConclusion("performance",
            "window frame readings only; no threshold is a closing condition for this axis"));
        Dictionary<string, object> evidence = ChancebulonObject(
            "schema", 1, "issue", SnakeGuyPartsPoseIssue, "instanceId", SnakeGuyPartsPoseInstanceId,
            "projectileId", SnakeGuyPartsPoseProjectileId, "role", role,
            "measurement", String.Equals(Arg("-etgm-projectile-observation"), "Motion",
                StringComparison.OrdinalIgnoreCase) ? "Motion" : "Performance",
            "requestedWaves", snakeGuyWavesRequested, "requestedSeconds", snakeGuySecondsRequested,
            // direct-2p 的期望值与实际读数一起发布（连接数 vs 玩家数，防止再次把连接数当人数）。
            "expectedRemotePeers", SnakeGuyExpectedRemotePeers(),
            "remotePeers", SnakeGuyPeers(), "remotePlayers", SnakeGuyRemotePlayers(),
            "validated", snakeGuyValidated, "passed", snakeGuyPassed,
            "harnessFailed", snakeGuyHarnessFailed, "harnessReason", snakeGuyHarnessReason,
            "status", snakeGuyHarnessFailed ? "FAIL_HARNESS"
                : snakeGuyPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "checks", snakeGuyChecks,
            "conclusions", conclusions,
            "unobserved", snakeGuyUnobserved.Count > 0,
            "unobservedItems", snakeGuyUnobserved,
            "arena", SnakeGuyPartsPoseArenaRow(),
            "childBinding", SnakeGuyPartsPoseBindingRow(),
            "hostRows", role == "A" ? snakeGuyRows : new List<Dictionary<string, object>>(),
            "appliedRows", role == "B" ? snakeGuyRows : new List<Dictionary<string, object>>(),
            "hostRowCount", snakeGuyHostRows, "appliedRowCount", snakeGuyClientRows,
            "rowDrops", snakeGuyRowDrops, "rowCap", SnakeGuyMaxRows,
            "waveEntries", role == "A" ? SnakeGuyPartsPoseWaveEntryRows() : SnakeGuyPartsPoseClientWaveRows(),
            "clientWaves", snakeGuyClientWaves,
            // 票面容差窗口汇总（B 侧；A 侧保持默认值）：entry 瞬间 root 允许滞后一个 0x10 快照。
            "rootPendingAtEntry", snakeGuyRootPendingAtEntry,
            "rootSettleMissing", snakeGuyRootSettleMissing,
            "rootSettleOverWindow", snakeGuyRootSettleOverWindow,
            "rootSettleWorstMs", snakeGuyRootSettleWorstMs,
            "rootSettleWorstSampleDelta", snakeGuyRootSettleWorstSampleDelta,
            "rootSettleNote", "0xC4 entry 到达瞬间 replica root 允许仍停在 idle_front_left"
                + "（≤1 个 0x10 body 快照的滞后）；waveEntries[].rootClip 发布同 wave 窗口内"
                + " settle 后的真值 attack，entry 瞬间真值与等待时长见 rootClipAtEntry/"
                + "rootSettleMs/rootSettleSampleDelta；无 settle 或 >500ms/>30 帧才按票面条件 1 失败。",
            "childVisibleSamples", snakeGuyChildVisibleSamples,
            "childOnScreenSamples", snakeGuyChildOnScreenSamples,
            "rootEqualsChildSamples", snakeGuyRootEqualsChildSamples,
            "wrongChildClipSamples", snakeGuyWrongChildClipSamples,
            "wrongRootClipSamples", snakeGuyWrongRootClipSamples,
            "rootAttackSamples", snakeGuyRootAttackSamples,
            "childClipSamples", snakeGuyChildClipSamples,
            // ③ 子相位：原生 engage/awaken 路径的连续动画器序列 + 每 wave 子帧推进区间。
            "childFrameMax", snakeGuyChildFrameMax,
            "childFrameSamples", snakeGuyChildFrameSamples,
            "childFrameProgression", snakeGuyChildFrameProgression,
            "childWaveProgression", snakeGuyChildWaveProgression,
            "childSequenceDistinct", snakeGuyChildSequenceDistinct,
            "childSequenceMin", snakeGuyChildSequenceMin,
            "childSequenceMax", snakeGuyChildSequenceMax,
            "childStimulus", role == "A" ? snakeGuyChildStimulus
                : "passive: role B only reads product-applied rows",
            "childStimulusProblem", snakeGuyChildStimulusProblem,
            "animatorSequence", snakeGuyAnimatorSequence,
            "animatorSequenceDrops", snakeGuyAnimatorSequenceDrops,
            "actorState", snakeGuyActorState,
            "actorHasBeenAwoken", snakeGuyHasBeenAwoken,
            "actorHasBeenEngaged", snakeGuyEngaged,
            "actorInvisibleUntilAwaken", snakeGuyInvisibleUntilAwaken,
            "childFrameNote", "轮5 裁定：子相位走原生 engage/awaken 路径（autoEngage + HasBeenEngaged→"
                + "OnEngaged/ToggleRenderers），禁 SetFrame/pump/直驱子 animator；progressed 时补每轮"
                + "推进覆盖，static 时只记 childPhase uncovered（附原始序列），不阻塞两轴、不冒充。",
            "captures", snakeGuyCaptures, "captureProblem", snakeGuyCaptureProblem,
            "counters", SnakeGuyPartsPoseCountersRow(),
            "windowFrames", snakeGuyFrameDeltas.Count, "windowSeconds", windowSeconds,
            "frameRowDrops", snakeGuyFrameRowDrops,
            "frames", times.Count,
            "p50Ms", ProjectileCasePercentile(times, .5f),
            "p95Ms", ProjectileCasePercentile(times, .95f),
            "p99Ms", ProjectileCasePercentile(times, .99f),
            "maximumMs", times.Count == 0 ? 0f : times[times.Count - 1],
            "framesOver50", over50, "framesOver100", over100,
            "gc0", snakeGuyGc0End < 0 || snakeGuyGc0Start < 0 ? 0 : snakeGuyGc0End - snakeGuyGc0Start,
            "gc1", snakeGuyGc1End < 0 || snakeGuyGc1Start < 0 ? 0 : snakeGuyGc1End - snakeGuyGc1Start,
            "gc2", snakeGuyGc2End < 0 || snakeGuyGc2Start < 0 ? 0 : snakeGuyGc2End - snakeGuyGc2Start,
            "measuredRevision", (int)WireProtocol.Revision,
            "childPhaseRowCount", snakeGuyRows.Count,
            "windowRule", "one row per child-phase change the product actually sent (A) or applied (B);"
                + " rows join on the per-entity seq; no row is fabricated for a missing packet",
            "boundary", "Original SnakeGuy prefab only, discovered from the live EnemyDatabase by the"
                + " ticket GUID and spawned through AIActor.Spawn. Role A drives the native"
                + " AIAnimator.PlayUntilCancelled(attack) entry every " + SnakeGuyWaveFrames
                + " frames and never calls FireBullet or any attack helper; role B never enables a"
                + " replica animator/behavior, it only reads what the product applied. The child clip"
                + " name is resolved through the peer's own tk2d animation library from the product's"
                + " clip-name hash; the product never carries a rendered frame as the only evidence."
                + " Blank clips are not accepted as the child phase and root 0x10 can never satisfy it.");
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed)
        {
            Log("SNAKE-GUY-PARTS-POSE EVIDENCE-SERIALIZE-FAIL " + result.FormattedMessages);
            return;
        }
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"),
            fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
        Log("SNAKE-GUY-PARTS-POSE EVIDENCE rows=" + snakeGuyRows.Count.ToString(CultureInfo.InvariantCulture)
            + " waves=" + snakeGuyWaveEntries.Count.ToString(CultureInfo.InvariantCulture)
            + " passed=" + (snakeGuyPassed ? 1 : 0) + " harnessFailed=" + (snakeGuyHarnessFailed ? 1 : 0));
    }
}
