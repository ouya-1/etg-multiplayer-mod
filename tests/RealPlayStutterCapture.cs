// stutter-a1 (docs/current/STUTTER-CAPTURE-KIT.md): tests-only "enemy bullets approaching client B"
// observation for the original BulletKing HomingRing1 fixture.
//  - Aim: on the authority (role A) the fixture selects the remote client's native target proxy as
//    bulletKingActor.OverrideTarget. AIActor.TargetRigidbody then resolves that proxy and the original
//    HomingRing1 turns toward BulletManager.PlayerPosition() (which reads TargetRigidbody) by <=1 degree
//    per logical tick. No Direction, bank, pattern angle or offset is modified (aimOverride=false).
//  - Distance: every frame the live projectiles of this peer are compared with B's hitbox centre and
//    written to <peer>/projectile-distance.tsv; the first frame inside the approach radius opens the
//    15 s approach window recorded in <peer>/stutter-capture.json (+ approach-window.json copy).
//  - Everything is report-only. Nothing here feeds a BulletKingCheck gate, and no file is created and
//    no sampling happens unless the runner forwarded -etgm-projectile-aim-role / -etgm-projectile-distance-trace.
// C# 5 only (csc -langversion:5): no string interpolation, no null-conditional operator, no expression bodies.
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
    private const string StutterAimArgument = "-etgm-projectile-aim-role";
    private const string StutterDistanceArgument = "-etgm-projectile-distance-trace";
    private const string StutterApproachArgument = "-etgm-projectile-approach-window";
    private const int StutterDistanceRowCap = 200000;
    private const float StutterApproachSeconds = 15f;
    // Published verbatim in the receipt; the plan freezes this exact wording for "the aim is provable".
    private const string StutterAimSource = "native-AIActor.TargetRigidbody(OverrideTarget→remote proxy)";

    private bool stutterPrepared, stutterArmed, stutterAimRequested, stutterTraceArmed, stutterEvidenceWritten;
    private string stutterAimRole = "";
    private AIActor stutterActor;
    private SpeculativeRigidbody stutterProxy, stutterPreviousOverride;
    private GameActor stutterPlayerTargetBefore; // AIActor.PlayerTarget is GameActor; PlayerController is a subclass
    private string stutterAimStatus = "OFF";
    private int stutterProxySlot = -1, stutterProxyCount, stutterReassertFrames, stutterReassertRepairs;
    private bool stutterOverrideApplied, stutterRestored, stutterTargetIsProxy;
    private string stutterProxyName = "", stutterOverrideName = "", stutterPlayerTargetName = "", stutterTargetName = "";
    private Vector2 stutterProxyAppliedPoint, stutterProxyLastPoint, stutterOverrideAppliedPoint, stutterPlayerTargetPoint, stutterTargetPoint;

    private readonly List<string> stutterDistanceRows = new List<string>();
    private readonly List<string> stutterFramePosRows = new List<string>();
    private int stutterDistanceDrops, stutterTraceFrames, stutterFramePosDrops;
    private float stutterDistanceMin = float.MaxValue, stutterDistanceMinSeconds;
    private uint stutterDistanceMinWorldId;
    private string stutterTargetSource = "";
    private float stutterApproachN;
    private bool stutterWindowOpened;
    private float stutterWindowStartSeconds, stutterWindowLastSampleSeconds;
    private int stutterWindowStartFrame, stutterWindowSamples;

    [Serializable]
    private sealed class StutterCaptureAimEvidence
    {
        public string requested, status, source, proxyName, overrideBeforeName, playerTargetName, targetRigidbodyName;
        public int proxySlot, proxyCount, reasserts, reassertRepairs;
        public bool overrideApplied, playerTargetPresent, targetIsProxy, restored, aimOverride;
        public float proxyAppliedX, proxyAppliedY, proxyLastX, proxyLastY, overrideX, overrideY, playerX, playerY, targetX, targetY;
    }

    [Serializable]
    private sealed class StutterCaptureDistanceEvidence
    {
        public bool armed;
        public string targetSource;
        public int frames, rows, drops, framePosRows, framePosDrops;
        public float minDistance, minDistanceSeconds;
        public uint minWorldId;
    }

    [Serializable]
    private sealed class StutterApproachWindowEvidence
    {
        public int schema;
        public string role, aimRole, targetSource, status;
        public float N, startSeconds, endSeconds, windowSeconds, minDistance, minDistanceSeconds;
        public int startFrame, sampleCount, rows, drops;
        public uint minWorldId;
    }

    [Serializable]
    private sealed class StutterCaptureEvidence
    {
        public int schema;
        public string kind, instanceId, role, aimRole, aimSource, aimStatus;
        public bool aimOverride, distanceArmed;
        public StutterCaptureAimEvidence aim;
        public StutterCaptureDistanceEvidence distance;
        public StutterApproachWindowEvidence approachWindow;
    }

    // Called once on both peers before the role branch: option parsing must not depend on the authority.
    private void StutterCaptureBegin()
    {
        if (stutterPrepared) return;
        stutterPrepared = true;
        string aim = Arg(StutterAimArgument);
        stutterAimRole = aim == null ? "" : aim.Trim().ToUpperInvariant();
        string trace = Arg(StutterDistanceArgument);
        stutterTraceArmed = String.Equals(trace, "true", StringComparison.OrdinalIgnoreCase);
        string approach = Arg(StutterApproachArgument);
        float parsed;
        if (!String.IsNullOrEmpty(approach) && Single.TryParse(approach, NumberStyles.Float,
                CultureInfo.InvariantCulture, out parsed)) stutterApproachN = parsed;
        if (stutterApproachN < 0f) stutterApproachN = 0f;
        if (stutterAimRole.Length == 0 && !stutterTraceArmed) return;
        stutterArmed = true;
        if (stutterAimRole.Length == 0) { stutterAimStatus = "OFF"; return; }
        stutterAimRequested = true;
        if (stutterAimRole != "B") { stutterAimStatus = "UNCOVERED(AIM-ROLE-NOT-B)"; return; }
        if (role != "A") { stutterAimStatus = "UNCOVERED(ROLE-NOT-AUTHORITY)"; return; }
        if (roles == null || roles.Length != 2) { stutterAimStatus = "UNCOVERED(ROLE-COUNT-NOT-2)"; return; }
        stutterAimStatus = "PENDING(PROXY-NOT-RESOLVED)";
    }

    // Called on the authority right after the original actor/bank exist and before the sources fire.
    private void StutterCaptureActorSpawned(AIActor actor)
    {
        if (!stutterArmed || !stutterAimRequested) return;
        if (stutterAimStatus.StartsWith("UNCOVERED", StringComparison.Ordinal)) return;
        if (actor == null) { stutterAimStatus = "UNCOVERED(ACTOR-MISSING)"; return; }
        stutterActor = actor;
        StutterCaptureTryStage();
    }

    private void StutterCaptureTryStage()
    {
        if (stutterActor == null || stutterProxy != null) return;
        IDictionary<int, SpeculativeRigidbody> bodies;
        try { bodies = Field<IDictionary<int, SpeculativeRigidbody>>("remoteTargetBodies"); }
        catch (Exception) { bodies = null; }
        if (bodies == null) { stutterProxyCount = 0; stutterAimStatus = "UNCOVERED(AIM-B-NO-PROXY)"; return; }
        List<int> live = new List<int>();
        List<int> remote = new List<int>();
        foreach (KeyValuePair<int, SpeculativeRigidbody> pair in bodies)
        {
            if (pair.Value == null) continue;
            live.Add(pair.Key);
            if (pair.Key != 0) remote.Add(pair.Key);
        }
        stutterProxyCount = live.Count;
        // A two-peer run publishes exactly one body; otherwise prefer the remote (slot != 0) entry.
        List<int> slots = live.Count == 1 ? live : remote;
        if (slots.Count != 1) { stutterAimStatus = "UNCOVERED(AIM-B-NO-PROXY)"; return; }
        slots.Sort();
        stutterProxySlot = slots[0];
        stutterProxy = bodies[stutterProxySlot];
        stutterProxyName = StutterRigName(stutterProxy);
        stutterProxyAppliedPoint = stutterProxy.GetUnitCenter(ColliderType.HitBox);
        stutterProxyLastPoint = stutterProxyAppliedPoint;
        stutterPreviousOverride = stutterActor.OverrideTarget;
        stutterPlayerTargetBefore = stutterActor.PlayerTarget;
        stutterOverrideName = StutterRigName(stutterPreviousOverride);
        stutterOverrideAppliedPoint = stutterPreviousOverride == null
            ? new Vector2(-1f, -1f) : stutterPreviousOverride.GetUnitCenter(ColliderType.HitBox);
        stutterPlayerTargetName = stutterPlayerTargetBefore == null ? "" : stutterPlayerTargetBefore.name;
        stutterPlayerTargetPoint = stutterPlayerTargetBefore == null || stutterPlayerTargetBefore.specRigidbody == null
            ? new Vector2(-1f, -1f) : stutterPlayerTargetBefore.specRigidbody.GetUnitCenter(ColliderType.HitBox);
        stutterActor.OverrideTarget = stutterProxy;
        stutterOverrideApplied = true;
        stutterTargetIsProxy = ReferenceEquals(stutterActor.TargetRigidbody, stutterProxy);
        stutterTargetName = StutterRigName(stutterActor.TargetRigidbody);
        stutterTargetPoint = stutterActor.TargetRigidbody == null
            ? new Vector2(-1f, -1f) : stutterActor.TargetRigidbody.GetUnitCenter(ColliderType.HitBox);
        stutterAimStatus = stutterTargetIsProxy ? "STAGED" : "UNVERIFIED(TARGET-RIGIDBODY-MISMATCH)";
        Log("STUTTER-AIM staged requested=" + stutterAimRole + " role=" + role + " proxySlot=" + stutterProxySlot
            + " proxy=" + stutterProxyName + " proxyCenter=" + F(stutterProxyAppliedPoint.x) + "," + F(stutterProxyAppliedPoint.y)
            + " proxyCount=" + stutterProxyCount
            + " overrideBefore=" + (stutterOverrideName.Length == 0 ? "<null>" : stutterOverrideName)
            + " playerTarget=" + (stutterPlayerTargetName.Length == 0 ? "<null>" : stutterPlayerTargetName)
            + " targetRigidbody=" + (stutterTargetName.Length == 0 ? "<null>" : stutterTargetName)
            + " targetStaged=" + stutterTargetIsProxy + " aimSource=" + StutterAimSource);
    }

    // Called once per window frame by the walk loop: the product never overwrites a foreign OverrideTarget,
    // but re-asserting keeps the selection explicit even if another test hook clears it.
    private void StutterCaptureReassert()
    {
        if (!stutterArmed || !stutterAimRequested) return;
        if (stutterActor == null) return;
        if (stutterProxy == null) { StutterCaptureTryStage(); return; }
        stutterReassertFrames++;
        if (!ReferenceEquals(stutterActor.OverrideTarget, stutterProxy))
        {
            stutterActor.OverrideTarget = stutterProxy;
            stutterReassertRepairs++;
        }
        stutterProxyLastPoint = stutterProxy.GetUnitCenter(ColliderType.HitBox);
        stutterTargetIsProxy = ReferenceEquals(stutterActor.TargetRigidbody, stutterProxy);
    }

    private void StutterCaptureRestore()
    {
        if (!stutterOverrideApplied || stutterActor == null) return;
        stutterActor.OverrideTarget = stutterPreviousOverride;
        stutterOverrideApplied = false;
        stutterRestored = true;
        Log("STUTTER-AIM restored overrideTarget=" + (stutterPreviousOverride == null ? "<null>" : StutterRigName(stutterPreviousOverride))
            + " repairs=" + stutterReassertRepairs);
    }

    // Called once per frame while the fixture window is running, on both peers.
    private void StutterCaptureObserveFrame()
    {
        if (!stutterTraceArmed) return;
        Vector2 target;
        string source;
        if (!StutterCaptureTargetPoint(out target, out source)) return;
        stutterTargetSource = source;
        IDictionary<Projectile, uint> ids;
        try { ids = Field<IDictionary<Projectile, uint>>(role == "A" ? "hostProjectileIds" : "remoteProjectileIds"); }
        catch (Exception) { ids = null; }
        if (ids == null) return;
        float seconds = Time.realtimeSinceStartup;
        stutterTraceFrames++;
        float frameMin = float.MaxValue;
        Vector2 frameMinPoint = Vector2.zero;
        uint frameMinId = 0;
        foreach (KeyValuePair<Projectile, uint> pair in ids)
        {
            Vector2 point;
            if (!StutterLiveProjectilePoint(pair.Key, out point)) continue;
            float distance = Vector2.Distance(point, target);
            if (distance < frameMin) { frameMin = distance; frameMinId = pair.Value; frameMinPoint = point; }
        }
        if (frameMin < float.MaxValue)
        {
            if (frameMin < stutterDistanceMin)
            {
                stutterDistanceMin = frameMin;
                stutterDistanceMinSeconds = seconds;
                stutterDistanceMinWorldId = frameMinId;
            }
            if (stutterApproachN > 0f && !stutterWindowOpened && frameMin <= stutterApproachN)
            {
                stutterWindowOpened = true;
                stutterWindowStartSeconds = seconds;
                stutterWindowStartFrame = Time.frameCount;
                Log("APPROACH-WINDOW open role=" + role + " N=" + F(stutterApproachN) + " minDist=" + F(frameMin)
                    + " worldId=" + frameMinId + " seconds=" + F(seconds));
            }
        }
        bool inWindow = stutterWindowOpened
            && seconds <= stutterWindowStartSeconds + StutterApproachSeconds;
        if (inWindow) stutterWindowSamples++;
        // diag#5 frame-position rows: one row per sampled frame, the frame's nearest projectile and the
        // target centre it was compared with (empty nearest fields use -1/0, minDist=-1 when no bullet is live).
        string framePosRow;
        if (frameMin < float.MaxValue)
            framePosRow = F(seconds) + "\t" + Time.frameCount.ToString(CultureInfo.InvariantCulture) + "\t"
                + F(target.x) + "\t" + F(target.y) + "\t" + F(frameMinPoint.x) + "\t" + F(frameMinPoint.y) + "\t"
                + frameMinId.ToString(CultureInfo.InvariantCulture) + "\t" + F(frameMin);
        else
            framePosRow = F(seconds) + "\t" + Time.frameCount.ToString(CultureInfo.InvariantCulture) + "\t"
                + F(target.x) + "\t" + F(target.y) + "\t-1\t-1\t0\t-1";
        if (stutterFramePosRows.Count >= StutterDistanceRowCap) stutterFramePosDrops++;
        else stutterFramePosRows.Add(framePosRow);
        Dictionary<Projectile, int> indexes = role == "A" ? StutterShotIndexes() : null;
        foreach (KeyValuePair<Projectile, uint> pair in ids)
        {
            Vector2 point;
            if (!StutterLiveProjectilePoint(pair.Key, out point)) continue;
            if (stutterDistanceRows.Count >= StutterDistanceRowCap) { stutterDistanceDrops++; continue; }
            float distance = Vector2.Distance(point, target);
            int index = -1;
            if (indexes != null) indexes.TryGetValue(pair.Key, out index);
            stutterDistanceRows.Add(F(seconds) + "	" + pair.Value.ToString(CultureInfo.InvariantCulture) + "	"
                + index.ToString(CultureInfo.InvariantCulture) + "	" + F(distance) + "	" + (inWindow ? "1" : "0"));
        }
        stutterWindowLastSampleSeconds = seconds;
    }

    private bool StutterCaptureTargetPoint(out Vector2 point, out string source)
    {
        point = Vector2.zero;
        source = "";
        if (role == "A")
        {
            if (stutterProxy == null) return false;
            point = stutterProxy.GetUnitCenter(ColliderType.HitBox);
            source = "remoteTargetBodies[" + stutterProxySlot + "] hitbox center";
            return true;
        }
        if (role != "B") return false;
        if (GameManager.Instance == null || GameManager.Instance.PrimaryPlayer == null
            || GameManager.Instance.PrimaryPlayer.specRigidbody == null) return false;
        point = GameManager.Instance.PrimaryPlayer.specRigidbody.GetUnitCenter(ColliderType.HitBox);
        source = "local PrimaryPlayer hitbox center";
        return true;
    }

    private static bool StutterLiveProjectilePoint(Projectile projectile, out Vector2 point)
    {
        point = Vector2.zero;
        if (projectile == null || projectile.specRigidbody == null || projectile.gameObject == null) return false;
        if (!projectile.gameObject.activeInHierarchy) return false;
        point = projectile.specRigidbody.UnitCenter;
        return true;
    }

    private Dictionary<Projectile, int> StutterShotIndexes()
    {
        Dictionary<Projectile, int> indexes = new Dictionary<Projectile, int>();
        foreach (BulletKingShot shot in bulletKingShots.Values)
        {
            if (shot == null || shot.projectile == null) continue;
            if (!indexes.ContainsKey(shot.projectile)) indexes.Add(shot.projectile, shot.index);
        }
        return indexes;
    }

    private static string StutterRigName(SpeculativeRigidbody body)
    {
        if (body == null) return "";
        if (body.gameObject != null && !String.IsNullOrEmpty(body.gameObject.name)) return body.gameObject.name;
        return body.name == null ? "" : body.name;
    }

    private float StutterApproachEndSeconds()
    {
        if (!stutterWindowOpened) return 0f;
        float end = stutterWindowStartSeconds + StutterApproachSeconds;
        return stutterWindowLastSampleSeconds < end ? stutterWindowLastSampleSeconds : end;
    }

    private string StutterApproachStatus()
    {
        if (!stutterTraceArmed || stutterApproachN <= 0f) return "OFF";
        if (stutterWindowOpened) return "OBSERVED";
        if (stutterTraceFrames == 0) return "UNCOVERED(NO-DISTANCE-SAMPLES)";
        return "UNCOVERED(NO-BULLET-WITHIN-N)";
    }

    private float StutterRawMinDistance()
    {
        return stutterDistanceMin == float.MaxValue ? -1f : stutterDistanceMin;
    }

    // The BulletKing instance receipt publishes these fields; they are report-only.
    private void StutterCapturePublish(BulletKingEvidence evidence)
    {
        if (!stutterArmed) return;
        evidence.stutterAimRole = stutterAimRequested ? stutterAimRole : "";
        evidence.stutterAimStatus = stutterAimStatus;
        evidence.stutterAimSource = stutterOverrideApplied ? StutterAimSource : "";
        evidence.stutterAimOverride = false;
        evidence.stutterAimProxySlot = stutterProxySlot;
        evidence.stutterAimProxyCount = stutterProxyCount;
        evidence.stutterAimReasserts = stutterReassertFrames;
        evidence.stutterAimRepairs = stutterReassertRepairs;
        evidence.stutterAimRestored = stutterRestored;
        evidence.stutterAimTargetIsProxy = stutterTargetIsProxy;
        evidence.stutterAimOverrideTarget = stutterOverrideName;
        evidence.stutterAimPlayerTarget = stutterPlayerTargetName;
        evidence.stutterAimTargetRigidbody = stutterTargetName;
        evidence.stutterDistanceArmed = stutterTraceArmed;
        evidence.stutterDistanceRows = stutterDistanceRows.Count;
        evidence.stutterDistanceDrops = stutterDistanceDrops;
        evidence.stutterDistanceMin = StutterRawMinDistance();
        evidence.stutterDistanceMinSeconds = stutterDistanceMinSeconds;
        evidence.stutterApproachN = stutterApproachN;
        evidence.stutterApproachStatus = StutterApproachStatus();
        evidence.stutterApproachStartSeconds = stutterWindowOpened ? stutterWindowStartSeconds : 0f;
        evidence.stutterApproachEndSeconds = StutterApproachEndSeconds();
    }

    private void StutterCaptureWriteEvidence()
    {
        if (!stutterArmed || stutterEvidenceWritten) return;
        stutterEvidenceWritten = true;
        bool appliedBeforeRestore = stutterOverrideApplied;
        StutterCaptureRestore();
        StutterCaptureEvidence evidence = new StutterCaptureEvidence();
        evidence.schema = 1;
        evidence.kind = "STUTTER_CAPTURE";
        evidence.instanceId = projectileInstanceId;
        evidence.role = role;
        evidence.aimRole = stutterAimRequested ? stutterAimRole : "";
        evidence.aimSource = appliedBeforeRestore ? StutterAimSource : "";
        evidence.aimStatus = stutterAimStatus;
        evidence.aimOverride = false;
        evidence.distanceArmed = stutterTraceArmed;
        evidence.aim = new StutterCaptureAimEvidence
        {
            requested = evidence.aimRole,
            status = stutterAimStatus,
            source = evidence.aimSource,
            proxyName = stutterProxyName,
            overrideBeforeName = stutterOverrideName,
            playerTargetName = stutterPlayerTargetName,
            targetRigidbodyName = stutterTargetName,
            proxySlot = stutterProxySlot,
            proxyCount = stutterProxyCount,
            reasserts = stutterReassertFrames,
            reassertRepairs = stutterReassertRepairs,
            overrideApplied = appliedBeforeRestore,
            playerTargetPresent = stutterPlayerTargetBefore != null,
            targetIsProxy = stutterTargetIsProxy,
            restored = stutterRestored,
            aimOverride = false,
            proxyAppliedX = stutterProxyAppliedPoint.x,
            proxyAppliedY = stutterProxyAppliedPoint.y,
            proxyLastX = stutterProxyLastPoint.x,
            proxyLastY = stutterProxyLastPoint.y,
            overrideX = stutterOverrideAppliedPoint.x,
            overrideY = stutterOverrideAppliedPoint.y,
            playerX = stutterPlayerTargetPoint.x,
            playerY = stutterPlayerTargetPoint.y,
            targetX = stutterTargetPoint.x,
            targetY = stutterTargetPoint.y
        };
        evidence.distance = new StutterCaptureDistanceEvidence
        {
            armed = stutterTraceArmed,
            targetSource = stutterTargetSource,
            frames = stutterTraceFrames,
            rows = stutterDistanceRows.Count,
            drops = stutterDistanceDrops,
            minDistance = StutterRawMinDistance(),
            minDistanceSeconds = stutterDistanceMinSeconds,
            minWorldId = stutterDistanceMinWorldId,
            framePosRows = stutterFramePosRows.Count,
            framePosDrops = stutterFramePosDrops
        };
        evidence.approachWindow = new StutterApproachWindowEvidence
        {
            schema = 1,
            role = role,
            aimRole = evidence.aimRole,
            targetSource = stutterTargetSource,
            status = StutterApproachStatus(),
            N = stutterApproachN,
            startSeconds = stutterWindowOpened ? stutterWindowStartSeconds : 0f,
            endSeconds = StutterApproachEndSeconds(),
            windowSeconds = stutterWindowOpened ? StutterApproachEndSeconds() - stutterWindowStartSeconds : 0f,
            minDistance = StutterRawMinDistance(),
            minDistanceSeconds = stutterDistanceMinSeconds,
            startFrame = stutterWindowStartFrame,
            sampleCount = stutterWindowSamples,
            rows = stutterDistanceRows.Count,
            drops = stutterDistanceDrops,
            minWorldId = stutterDistanceMinWorldId
        };
        fsData serialized;
        new fsSerializer().TrySerialize(evidence, out serialized);
        File.WriteAllText(Path.Combine(output, "stutter-capture.json"), fsJsonPrinter.PrettyJson(serialized));
        if (stutterTraceArmed)
        {
            fsData windowData;
            new fsSerializer().TrySerialize(evidence.approachWindow, out windowData);
            File.WriteAllText(Path.Combine(output, "approach-window.json"), fsJsonPrinter.PrettyJson(windowData));
            using (StreamWriter rows = new StreamWriter(Path.Combine(output, "projectile-distance.tsv")))
            {
                rows.WriteLine("time	worldId	index	distToTarget	inApproachWindow");
                foreach (string row in stutterDistanceRows) rows.WriteLine(row);
            }
            using (StreamWriter positions = new StreamWriter(Path.Combine(output, "frame-pos.tsv")))
            {
                positions.WriteLine("time\tframe\ttargetX\ttargetY\tnearestX\tnearestY\tnearestWorldId\tminDist");
                foreach (string row in stutterFramePosRows) positions.WriteLine(row);
            }
        }
        Log("STUTTER-CAPTURE role=" + role + " aimStatus=" + stutterAimStatus + " aimSource=" + evidence.aimSource
            + " traceRows=" + stutterDistanceRows.Count + " traceDrops=" + stutterDistanceDrops
            + " minDist=" + (stutterDistanceMin == float.MaxValue ? "<none>" : F(stutterDistanceMin))
            + " approach=" + evidence.approachWindow.status + " approachStart=" + F(evidence.approachWindow.startSeconds)
            + " approachEnd=" + F(evidence.approachWindow.endSeconds)
            + " framePosRows=" + stutterFramePosRows.Count + " framePosDrops=" + stutterFramePosDrops
            + " instrumented=true");
    }
}
