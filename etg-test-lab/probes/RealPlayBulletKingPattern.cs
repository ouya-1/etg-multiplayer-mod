// #31: read-only observations of the original HomingRing1 root, separate from SmokeBullet motion.
// #31 专项直接选择库存原版类；#30 的配置选择器查找保持不变。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Brave.BulletScript;
using FullSerializer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string BulletKingPatternId = "bulletking-homing-ring-pattern";
    private bool BulletKingPatternMode { get { return projectileInstanceId == BulletKingPatternId; } }
    private bool BulletKingPatternBlank { get { return BulletKingPatternMode && Arg("-etgm-projectile-pattern-scenario") == "blank"; } }
    private sealed class BulletKingRootObservation
    {
        public int group, emissionTick = -1, endLogicalTick = -1, rawEndTick = -1, liveChildrenAtEnd;
        public Bullet root;
        public Transform transform;
        public Vector2 position;
        public bool forced, capturedEnd;
        public long endStopwatch;
        public readonly List<Bullet> children = new List<Bullet>();
        public readonly List<float> angles = new List<float>();
        public readonly List<Vector2> offsets = new List<Vector2>();
    }
    [Serializable]
    private sealed class BulletKingPatternChildEvidence
    {
        public int index, endTick;
        public float angle, offsetX, offsetY;
        public uint worldId;
        public string termination;
    }

    [Serializable]
    private sealed class BulletKingPatternRootEvidence
    {
        public int group, emissionTick, rawEndTick, endLogicalTick, childAliveAtRootEnd;
        public string type;
        public bool forced, capturedEnd;
        public long endStopwatch;
        public float rootX, rootY;
        public List<BulletKingPatternChildEvidence> children;
    }

    [Serializable]
    private sealed class BulletKingPatternEvidence
    {
        public int schema, issue, blankRootTick, unboundChildren, localRootExecutions, groups;
        public string instanceId, role, scenario, waveSchedule, boundary;
        public bool validated, passed, nativeBlankInvoked, worldReappearedInBlankTail;
        public long blankStopwatch;
        public List<BulletKingPatternRootEvidence> roots;
        public List<uint> childWorldIds;
    }

    private readonly Dictionary<Bullet, BulletKingRootObservation> bulletKingPatternRoots = new Dictionary<Bullet, BulletKingRootObservation>();
    private readonly Dictionary<Transform, BulletKingRootObservation> bulletKingPatternTransforms = new Dictionary<Transform, BulletKingRootObservation>();
    private int bulletKingPatternUnbound;
    private bool bulletKingPatternBlankFired, bulletKingPatternRevived, bulletKingPatternValidated, bulletKingPatternPassed;
    private int bulletKingPatternBlankRootTick = -1;
    private long bulletKingPatternBlankStopwatch;

    private static BulletScriptSelector CreateBulletKingPatternSelector()
    {
        // Rare-case construction of the original class, not a replacement Top or authored ring.
        BulletScriptSelector selector = new BulletScriptSelector {
            scriptTypeName = typeof(BulletKingHomingRing1).AssemblyQualifiedName
        };
        Bullet original = selector.CreateInstance();
        if (original == null || original.GetType() != typeof(BulletKingHomingRing1))
            throw new InvalidOperationException("Original HomingRing1 fixture type did not resolve.");
        return selector;
    }

    private void InstallBulletKingPatternDiagnostics(Harmony observation)
    {
        if (!BulletKingPatternMode) return;
        observation.Patch(AccessTools.Method(typeof(BulletScriptSource), "Update"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BulletKingPatternBeforeSourceUpdate"));
        observation.Patch(AccessTools.Method(typeof(Bullet), "DoTick"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "BulletKingPatternAfterRootTick"));
        observation.Patch(AccessTools.Method(typeof(Bullet), "ForceEnd"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BulletKingPatternBeforeForceEnd"));
    }

    public static void BulletKingPatternBeforeSourceUpdate(BulletScriptSource __instance)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.bulletKingRunning || !probe.BulletKingPatternMode || __instance == null ||
            !probe.bulletKingSources.Contains(__instance.gameObject)) return;
        probe.RegisterBulletKingPatternRoot(__instance);
    }

    private void RegisterBulletKingPatternRoot(BulletScriptSource source)
    {
        if (!BulletKingPatternMode || source == null || source.RootBullet == null ||
            bulletKingPatternRoots.ContainsKey(source.RootBullet)) return;
        BulletKingRootObservation entry = new BulletKingRootObservation {
            group = bulletKingPatternRoots.Count, root = source.RootBullet,
            transform = source.RootBullet.RootTransform, position = source.RootBullet.Position
        };
        bulletKingPatternRoots.Add(entry.root, entry);
        bulletKingPatternTransforms.Add(entry.transform, entry);
    }

    private void RecordBulletKingPatternSpawn(Bullet bullet)
    {
        if (!BulletKingPatternMode) return;
        BulletKingRootObservation entry;
        if (bullet == null || bullet.RootTransform == null ||
            !bulletKingPatternTransforms.TryGetValue(bullet.RootTransform, out entry))
        { bulletKingPatternUnbound++; return; }
        if (entry.emissionTick < 0) entry.emissionTick = entry.root.Tick;
        entry.children.Add(bullet);
        entry.angles.Add(Convert.ToSingle(BulletKingAngle.GetValue(bullet)));
        entry.offsets.Add(bullet.Position - entry.root.Position);
    }

    public static void BulletKingPatternAfterRootTick(Bullet __instance)
    {
        RealPlayProbe probe = instance;
        BulletKingRootObservation entry;
        if (probe == null || !probe.BulletKingPatternMode ||
            !probe.bulletKingPatternRoots.TryGetValue(__instance, out entry) || entry.capturedEnd || !__instance.IsEnded) return;
        // DoTick increments Tick after its task executes: this is the actual task-ending tick,
        // not an elapsed wall-clock guess or a number copied from the expected Wait(45).
        probe.CaptureBulletKingRootEnd(entry, __instance.Tick - 1, false);
    }

    public static void BulletKingPatternBeforeForceEnd(Bullet __instance)
    {
        RealPlayProbe probe = instance;
        BulletKingRootObservation entry;
        if (probe == null || !probe.BulletKingPatternMode ||
            !probe.bulletKingPatternRoots.TryGetValue(__instance, out entry) || entry.capturedEnd) return;
        probe.CaptureBulletKingRootEnd(entry, __instance.Tick, true);
    }

    private void CaptureBulletKingRootEnd(BulletKingRootObservation entry, int logicalTick, bool forced)
    {
        entry.capturedEnd = true;
        entry.forced = forced;
        entry.endLogicalTick = logicalTick;
        entry.rawEndTick = entry.root.Tick;
        entry.endStopwatch = Stopwatch.GetTimestamp();
        foreach (Bullet child in entry.children)
            if (!child.Destroyed && child.Projectile != null && child.Projectile.gameObject.activeInHierarchy)
                entry.liveChildrenAtEnd++;
    }

    private void ObserveBulletKingPatternFrame()
    {
        if (!BulletKingPatternMode || !bulletKingRunning || !BulletKingPatternBlank) return;
        if (role == "A" && !bulletKingPatternBlankFired)
        {
            foreach (BulletKingRootObservation entry in bulletKingPatternRoots.Values)
            {
                if (entry.root.Tick < 12 || entry.root.IsEnded) continue;
                bulletKingPatternBlankFired = true;
                bulletKingPatternBlankRootTick = entry.root.Tick;
                bulletKingPatternBlankStopwatch = Stopwatch.GetTimestamp();
                // Native public blank API, owned host player, default radius/VFX/damage/collision.
                // No invulnerability, artificial bullet deletion or permission bypass is installed.
                GameManager.Instance.PrimaryPlayer.ForceBlank();
                Log("BULLETKING_PATTERN native ForceBlank rootTick=" + entry.root.Tick);
                break;
            }
        }
        if (Time.realtimeSinceStartup - bulletKingStarted >= 3f &&
            projectileCaseMap != null && projectileCaseMap.Count != 0)
            bulletKingPatternRevived = true;
    }

    private void ValidateBulletKingPattern()
    {
        if (!BulletKingPatternMode) return;
        int before = bulletKingChecks.Count;
        BulletKingCheck(bulletKingPatternUnbound == 0, "pattern children are bound to their original root transform");
        if (role == "A")
        {
            BulletKingCheck(bulletKingPatternRoots.Count == bulletKingGroups, "one original HomingRing1 root per requested group");
            foreach (BulletKingRootObservation entry in bulletKingPatternRoots.Values)
            {
                BulletKingCheck(entry.root.GetType() == typeof(BulletKingHomingRing1), "configured original HomingRing1 root type");
                BulletKingCheck(entry.children.Count == 24, "original root emits exactly 24 children group " + entry.group);
                bool angles = entry.angles.Count == 24, offset = entry.offsets.Count == 24;
                for (int i = 1; i < entry.angles.Count; i++)
                    if (Mathf.Abs(Mathf.DeltaAngle(entry.angles[0] + i * 15f, entry.angles[i])) > .001f) angles = false;
                foreach (Vector2 value in entry.offsets)
                    if (Vector2.Distance(value, new Vector2(.0625f, 3.5625f)) > .001f) offset = false;
                BulletKingCheck(angles, "single native random phase and 15-degree spacing group " + entry.group);
                BulletKingCheck(offset, "native firing offset is not the expanding ring radius group " + entry.group);
                if (BulletKingPatternBlank)
                    BulletKingCheck(entry.capturedEnd && entry.forced && entry.endLogicalTick < 45,
                        "native blank ends the still-running original root group " + entry.group);
                else
                    BulletKingCheck(entry.capturedEnd && !entry.forced && entry.endLogicalTick - entry.emissionTick == 45
                        && entry.liveChildrenAtEnd > 0, "native 45-tick root ends while its original children remain alive group " + entry.group);
            }
            if (BulletKingPatternBlank)
                BulletKingCheck(bulletKingPatternBlankFired, "host invoked a real native blank before root completion");
        }
        else BulletKingCheck(bulletKingPatternRoots.Count == 0, "client does not execute another random HomingRing1 root");
        if (BulletKingPatternBlank)
            BulletKingCheck(!bulletKingPatternRevived && projectileCaseMap != null && projectileCaseMap.Count == 0,
                "native blank world channel remains empty during the recorded tail");
        bulletKingPatternValidated = true;
        bulletKingPatternPassed = true;
        for (int i = before; i < bulletKingChecks.Count; i++)
            if (!bulletKingChecks[i].passed) bulletKingPatternPassed = false;
    }

    private void WriteBulletKingPatternEvidence()
    {
        if (!BulletKingPatternMode) return;
        List<BulletKingPatternRootEvidence> roots = new List<BulletKingPatternRootEvidence>();
        foreach (BulletKingRootObservation entry in bulletKingPatternRoots.Values)
        {
            List<BulletKingPatternChildEvidence> children = new List<BulletKingPatternChildEvidence>();
            for (int i = 0; i < entry.children.Count; i++)
            {
                BulletKingShot shot;
                if (!bulletKingShots.TryGetValue(entry.children[i], out shot)) continue;
                RefreshBulletKingId(shot);
                children.Add(new BulletKingPatternChildEvidence { index = i, angle = entry.angles[i], offsetX = entry.offsets[i].x,
                    offsetY = entry.offsets[i].y, worldId = shot.worldId, endTick = shot.endTick,
                    termination = shot.termination });
            }
            roots.Add(new BulletKingPatternRootEvidence { group = entry.group, type = entry.root.GetType().FullName,
                emissionTick = entry.emissionTick, rawEndTick = entry.rawEndTick, endLogicalTick = entry.endLogicalTick,
                forced = entry.forced, capturedEnd = entry.capturedEnd, endStopwatch = entry.endStopwatch,
                childAliveAtRootEnd = entry.liveChildrenAtEnd, rootX = entry.position.x, rootY = entry.position.y,
                children = children });
        }
        BulletKingPatternEvidence evidence = new BulletKingPatternEvidence { schema = 1, issue = 31, instanceId = "PATTERN-BOSS-BULLETKING-HOMING-RING",
            role = role, scenario = BulletKingPatternBlank ? "Blank" : "Natural", validated = bulletKingPatternValidated,
            passed = bulletKingPatternPassed, nativeBlankInvoked = bulletKingPatternBlankFired,
            blankRootTick = bulletKingPatternBlankRootTick, blankStopwatch = bulletKingPatternBlankStopwatch,
            worldReappearedInBlankTail = bulletKingPatternRevived, unboundChildren = bulletKingPatternUnbound,
            localRootExecutions = bulletKingPatternRoots.Count, groups = bulletKingGroups, roots = roots,
            childWorldIds = new List<uint>(bulletKingSeenIds),
            waveSchedule = "requested original roots start in the same engine frame; each root independently Wait(45)",
            boundary = "Actual root task ticks, original constructor angles and spawn offsets. Child native trajectory/world/frame evidence is in projectile-instance.json and bulletking-* files. Blank uses native ForceBlank and the recorded three-second tail; no claim beyond this sample." };
        fsData serialized;
        new fsSerializer().TrySerialize(evidence, out serialized);
        File.WriteAllText(Path.Combine(output, "bulletking-pattern.json"), fsJsonPrinter.PrettyJson(serialized));
    }
}
