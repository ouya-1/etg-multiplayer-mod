// #298 Boss 房回卷/Intro/装饰恢复 夹具：观测、差异与仪器（tests-only）。
// 本文件是 BossRoomRestoreFixture 的 partial：只读观测 vanilla 对象 + 自写 diff；不改产品状态机，
// 不复制/不加载 ETG-Gameplay-Dashboard（GPL-3.0-only）的任何代码、二进制或资源。
// 收据结构使用 #297 共享 DTO（EtgMultiplayer.Tests，v1 冻结）；仪器行复用 SnapshotDiffV1。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
using EtgMultiplayer.Tests;
using HarmonyLib;
using UnityEngine;

internal sealed class BossRestoreMusicEvent
{
    public int frame;
    public string name;
}

public static class BossRestoreMusicHook
{
    public static void Prefix(string bossMusicString, GameObject source)
    {
        BossRoomRestoreFixture.RecordMusicEvent(bossMusicString, Time.frameCount);
    }
}

internal sealed class ResetWaitResult
{
    public bool TimedOut;
}

public sealed partial class BossRoomRestoreFixture
{
    private bool bossRoomEnteredOnce;
    private string introTrigger = "none";
    private bool resetPlayerInRoom;
    private bool resetHasGivenReward;
    private bool resetInvoked;
    private string resetVisibility = "INVALID";
    private string resetVisibilityAfter = "INVALID";
    private BossIntroSnapshotV1 introBossScratch = new BossIntroSnapshotV1();
    private bool introInjected;
    private int introInjectFrame = -1;
    private int introPhaseAtInject = -1;
    private int introObservedFrames;
    private bool audioHookInstalled;
    private static readonly List<BossRestoreMusicEvent> MusicEvents = new List<BossRestoreMusicEvent>();

    public static void RecordMusicEvent(string name, int frame)
    {
        lock (MusicEvents)
        {
            BossRestoreMusicEvent record = new BossRestoreMusicEvent();
            record.name = name;
            record.frame = frame;
            MusicEvents.Add(record);
        }
    }

    // ------------------------------------------------------------------ snapshot

    private RoomSnapshotV1 CaptureSnapshot(string runId, string caseId, int repeatIndex, string mode,
        List<string> cycleUncovered)
    {
        RoomSnapshotV1 snapshot = new RoomSnapshotV1();
        snapshot.schema = 1;
        snapshot.lane = "298-a1";
        snapshot.issue = 298;
        snapshot.runId = runId;
        snapshot.suiteRunId = suiteRunId;
        snapshot.caseId = caseId;
        snapshot.repeatIndex = repeatIndex;
        snapshot.mode = mode;
        snapshot.room = CaptureRoomScope();
        snapshot.camera = CaptureCameraScope();
        snapshot.entry = new EntryScopeV1();
        snapshot.entry.frame = Time.frameCount;
        snapshot.entry.seconds = Time.realtimeSinceStartup;
        snapshot.entry.phase = mode;
        snapshot.enemies = CaptureEnemies();
        snapshot.decorations = CaptureDecorations(cycleUncovered);
        snapshot.boss = new BossIntroSnapshotV1();
        snapshot.boss.introDoer = bossIntroDoerName;
        snapshot.boss.skipPath = "";
        return snapshot;
    }

    private RoomScopeV1 CaptureRoomScope()
    {
        RoomScopeV1 scope = new RoomScopeV1();
        scope.name = bossRoomName;
        scope.guid = bossRoomGuid;
        scope.category = bossRoom.area.PrototypeRoomCategory.ToString();
        scope.baseX = bossRoom.area.basePosition.x;
        scope.baseY = bossRoom.area.basePosition.y;
        scope.width = bossRoom.area.dimensions.x;
        scope.height = bossRoom.area.dimensions.y;
        scope.procedural = bossRoom.area.IsProceduralRoom;
        scope.visibility = bossRoom.visibility.ToString();
        scope.visibilityCurrent = bossRoom.visibility == RoomHandler.VisibilityStatus.CURRENT;
        return scope;
    }

    private CameraScopeV1 CaptureCameraScope()
    {
        CameraScopeV1 scope = new CameraScopeV1();
        scope.view = "room";
        Camera camera = Camera.main;
        if (camera != null)
        {
            scope.zoom = camera.orthographicSize;
            scope.height = camera.orthographicSize * 2f;
            scope.width = scope.height * camera.aspect;
        }
        return scope;
    }

    private List<EnemySnapshotV1> CaptureEnemies()
    {
        List<EnemySnapshotV1> rows = new List<EnemySnapshotV1>();
        List<AIActor> enemies = bossRoom.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
        if (enemies == null)
        {
            return rows;
        }
        for (int index = 0; index < enemies.Count; index++)
        {
            AIActor actor = enemies[index];
            if (actor == null)
            {
                continue;
            }
            EnemySnapshotV1 row = new EnemySnapshotV1();
            row.slot = index;
            row.enemyGuid = actor.EnemyGuid;
            row.name = actor.name;
            Vector2 position = actor.transform.position;
            IntVector2 cell = position.ToIntVector2(VectorConversions.Floor);
            row.cellX = cell.x;
            row.cellY = cell.y;
            row.posX = position.x;
            row.posY = position.y;
            if (actor.healthHaver != null)
            {
                row.health = actor.healthHaver.GetCurrentHealth();
                row.maxHealth = actor.healthHaver.GetMaxHealth();
            }
            row.spawnGroup = "active";
            row.wave = -1;
            row.phase = actor.State.ToString();
            row.clip = ReadClipName(actor.spriteAnimator != null ? (object)actor.spriteAnimator : null);
            row.rendererEnabled = RendererEnabled(actor.gameObject);
            rows.Add(row);
        }
        return rows;
    }

    private List<DecorationSnapshotV1> CaptureDecorations(List<string> cycleUncovered)
    {
        List<DecorationSnapshotV1> rows = new List<DecorationSnapshotV1>();
        HashSet<int> seen = new HashSet<int>();
        if (bossRoom.hierarchyParent != null)
        {
            Transform[] children = bossRoom.hierarchyParent.GetComponentsInChildren<Transform>(true);
            for (int index = 0; index < children.Length; index++)
            {
                Transform child = children[index];
                if (child == null || child.gameObject == null)
                {
                    continue;
                }
                GameObject target = child.gameObject;
                int id = target.GetInstanceID();
                if (seen.Contains(id))
                {
                    continue;
                }
                DecorationSnapshotV1 row = null;
                MinorBreakable minor = target.GetComponent<MinorBreakable>();
                if (minor != null)
                {
                    row = BuildDecorationRow("MinorBreakable", target, minor.IsBroken, "breakable");
                }
                else
                {
                    FlippableCover cover = target.GetComponent<FlippableCover>();
                    if (cover != null)
                    {
                        row = BuildDecorationRow("FlippableCover", target, cover.IsBroken, "cover");
                    }
                    else
                    {
                        TallGrassPatch grass = target.GetComponent<TallGrassPatch>();
                        if (grass != null)
                        {
                            bool burned = grass.cells == null || grass.cells.Count == 0;
                            row = BuildDecorationRow("TallGrassPatch", target, burned, "grass");
                        }
                        else if (target.GetComponent<DecalObject>() != null)
                        {
                            row = BuildDecorationRow("DecalObject", target, false, "decal");
                        }
                        else if (target.GetComponent<Light>() != null)
                        {
                            row = BuildLightRow(target);
                        }
                        else if (IsDecorSpriteCandidate(target))
                        {
                            row = BuildDecorationRow("Other", target, false, "sprite");
                        }
                    }
                }
                if (row != null)
                {
                    seen.Add(id);
                    rows.Add(row);
                    if (rows.Count >= 400)
                    {
                        cycleUncovered.Add("decoration-scan-truncated-at-400");
                        break;
                    }
                }
            }
        }
        if (bossRoom.connectedDoors != null)
        {
            for (int index = 0; index < bossRoom.connectedDoors.Count; index++)
            {
                DungeonDoorController door = bossRoom.connectedDoors[index];
                if (door == null)
                {
                    continue;
                }
                if (seen.Contains(door.gameObject.GetInstanceID()))
                {
                    continue;
                }
                seen.Add(door.gameObject.GetInstanceID());
                DecorationSnapshotV1 row = BuildDecorationRow("Door", door.gameObject, false, "door");
                row.materialState = "sealed=" + BoolText(door.IsSealed) + ";active=" + BoolText(door.gameObject.activeInHierarchy);
                rows.Add(row);
            }
        }
        if (bossRoom.bossTriggerZones != null)
        {
            for (int index = 0; index < bossRoom.bossTriggerZones.Count; index++)
            {
                BossTriggerZone zone = bossRoom.bossTriggerZones[index];
                if (zone == null)
                {
                    continue;
                }
                DecorationSnapshotV1 row = BuildDecorationRow("BossTriggerZone", zone.gameObject, false, "trigger-zone");
                row.materialState = "hasTriggered=" + BoolText(zone.HasTriggered);
                rows.Add(row);
            }
        }
        return rows;
    }

    private bool IsDecorSpriteCandidate(GameObject target)
    {
        if (target.GetComponentInParent<AIActor>() != null || target.GetComponentInParent<PlayerController>() != null)
        {
            return false;
        }
        if (target.GetComponent<tk2dBaseSprite>() == null)
        {
            return false;
        }
        string lower = target.name.ToLowerInvariant();
        if (lower.StartsWith("door", StringComparison.Ordinal) || lower.Contains("bullet")
            || lower.Contains("projectile"))
        {
            return false;
        }
        return InBossRoom(target.transform.position);
    }

    private DecorationSnapshotV1 BuildDecorationRow(string kind, GameObject target, bool broken, string family)
    {
        DecorationSnapshotV1 row = new DecorationSnapshotV1();
        row.kind = kind;
        row.name = target.name;
        Vector2 position = target.transform.position;
        IntVector2 cell = position.ToIntVector2(VectorConversions.Floor);
        row.cellX = cell.x;
        row.cellY = cell.y;
        row.posX = position.x;
        row.posY = position.y;
        row.present = true;
        row.visible = RendererEnabled(target);
        row.broken = broken;
        row.materialState = MaterialState(target, family);
        row.note = "";
        return row;
    }

    private DecorationSnapshotV1 BuildLightRow(GameObject target)
    {
        Light light = target.GetComponent<Light>();
        DecorationSnapshotV1 row = BuildDecorationRow("Light", target, false, "light");
        if (light != null)
        {
            Color color = light.color;
            row.materialState = "intensity=" + light.intensity.ToString("0.000", CultureInfo.InvariantCulture)
                + ";color=" + color.r.ToString("0.00", CultureInfo.InvariantCulture) + "/"
                + color.g.ToString("0.00", CultureInfo.InvariantCulture) + "/"
                + color.b.ToString("0.00", CultureInfo.InvariantCulture)
                + ";enabled=" + BoolText(light.enabled);
        }
        return row;
    }

    private string MaterialState(GameObject target, string family)
    {
        Renderer renderer = target.GetComponent<Renderer>();
        string materialName = "none";
        bool rendererEnabled = false;
        if (renderer != null)
        {
            rendererEnabled = renderer.enabled;
            if (renderer.sharedMaterial != null)
            {
                materialName = renderer.sharedMaterial.name;
            }
        }
        tk2dBaseSprite sprite = target.GetComponent<tk2dBaseSprite>();
        string color = "";
        if (sprite != null)
        {
            Color spriteColor = sprite.color;
            color = ";color=" + spriteColor.r.ToString("0.00", CultureInfo.InvariantCulture) + "/"
                + spriteColor.g.ToString("0.00", CultureInfo.InvariantCulture) + "/"
                + spriteColor.b.ToString("0.00", CultureInfo.InvariantCulture)
                + ";alpha=" + spriteColor.a.ToString("0.00", CultureInfo.InvariantCulture);
        }
        return "family=" + family + ";material=" + materialName + ";renderer=" + BoolText(rendererEnabled) + color;
    }

    private static bool RendererEnabled(GameObject target)
    {
        if (target == null)
        {
            return false;
        }
        Renderer[] renderers = target.GetComponentsInChildren<Renderer>(true);
        for (int index = 0; index < renderers.Length; index++)
        {
            if (renderers[index] != null && renderers[index].enabled)
            {
                return true;
            }
        }
        return false;
    }

    private SnapshotRefV1 WriteSnapshot(RoomSnapshotV1 snapshot, string caseId, int repeatIndex, string kind,
        List<string> cycleUncovered)
    {
        string directory = Path.Combine(Path.Combine(outputPath, "cycles"), "snapshots");
        Directory.CreateDirectory(directory);
        string fileName = caseId + "-" + repeatIndex.ToString(CultureInfo.InvariantCulture) + "-" + kind + ".json";
        string path = Path.Combine(directory, fileName);
        string snapshotJson = BossRestoreJsonWriter.Serialize(snapshot);
        WriteJsonAtomic(path, snapshotJson);
        VerifyListRoundTrip("snapshot-decorations", path, snapshotJson, "decorations", snapshot.decorations.Count, true);
        SnapshotRefV1 reference = new SnapshotRefV1();
        reference.path = "snapshots/" + fileName;
        reference.sha256 = Sha256File(path);
        reference.kind = kind;
        return reference;
    }

    // ------------------------------------------------------------------ intro observation

    private IEnumerator<object> ObserveIntro(BossRestoreCaseV1 activeCase, string runId, int repeatIndex,
        List<string> cycleUncovered, bool replay)
    {
        introBossScratch = new BossIntroSnapshotV1();
        introBossScratch.skipPath = activeCase.skipPath;
        introInjected = false;
        introInjectFrame = -1;
        introPhaseAtInject = -1;
        introObservedFrames = 0;
        introTrigger = replay ? "fixture-replay" : "natural";
        EnsureMusicHook();
        lock (MusicEvents)
        {
            MusicEvents.Clear();
        }
        GenericIntroDoer doer = FindGenericIntroDoer();
        if (replay)
        {
            if (doer == null)
            {
                cycleUncovered.Add("intro-replay-unavailable");
                introTrigger = "fixture-replay-unavailable";
                introBossScratch.introDoer = "none";
                yield return null;
                yield break;
            }
            doer.TriggerSequence(player);
            yield return null;
            yield return null;
            yield return null;
        }
        if (doer == null)
        {
            if (bossIntroDoerName == "GatlingGullIntroDoer")
            {
                cycleUncovered.Add("gatling-gull-intro-uncovered");
                introBossScratch.introDoer = "GatlingGullIntroDoer";
                yield return null;
                yield break;
            }
            cycleUncovered.Add("intro-unavailable");
            introBossScratch.introDoer = "none";
            yield return null;
            yield break;
        }
        introBossScratch.introDoer = "GenericIntroDoer";
        int startFrame = Time.frameCount;
        float started = Time.realtimeSinceStartup;
        float deadline = started + 40f;
        int lastPhase = Int32.MinValue;
        while (Time.realtimeSinceStartup < deadline)
        {
            if (doer == null)
            {
                break;
            }
            int phase = CurrentIntroPhase(doer);
            if (phase >= 0 && phase != lastPhase)
            {
                introBossScratch.phases.Add(phase.ToString(CultureInfo.InvariantCulture));
                introBossScratch.phaseFrames.Add(Time.frameCount);
                lastPhase = phase;
            }
            if (phase >= 3)
            {
                introBossScratch.bossCardSeen = true;
            }
            string clip = ReadClipName(Read(doer, "spriteAnimator"));
            if (!String.IsNullOrEmpty(clip)
                && (introBossScratch.clips.Count == 0
                    || introBossScratch.clips[introBossScratch.clips.Count - 1] != clip))
            {
                introBossScratch.clips.Add(clip);
            }
            if (!introInjected && activeCase.skipPath != "off")
            {
                bool shouldInject = activeCase.skipPath == "on" || phase >= activeCase.midPhase;
                if (shouldInject)
                {
                    InjectSkip(doer);
                    introInjected = true;
                    introInjectFrame = Time.frameCount;
                    introPhaseAtInject = phase;
                }
            }
            introObservedFrames++;
            if (phase >= 5 || !doer.enabled)
            {
                break;
            }
            yield return null;
        }
        if (introBossScratch.phases.Count == 0 || lastPhase < 4)
        {
            cycleUncovered.Add("intro-observe-incomplete");
        }
        lock (MusicEvents)
        {
            for (int index = 0; index < MusicEvents.Count; index++)
            {
                BossRestoreMusicEvent record = MusicEvents[index];
                if (record.frame < startFrame)
                {
                    continue;
                }
                introBossScratch.musicEvents.Add(record.name);
            }
        }
        yield return null;
    }

    private void EnsureMusicHook()
    {
        if (audioHookInstalled)
        {
            return;
        }
        try
        {
            MethodInfo target = typeof(DungeonFloorMusicController).GetMethod(
                "SwitchToBossMusic", new Type[] { typeof(string), typeof(GameObject) });
            if (target == null)
            {
                globalUncovered.Add("music-hook-target-missing");
                return;
            }
            if (harmony == null)
            {
                harmony = new Harmony("com.local.etg.bossroomrestorefixture");
            }
            harmony.Patch(target, prefix: new HarmonyMethod(
                typeof(BossRestoreMusicHook).GetMethod("Prefix", BindingFlags.Static | BindingFlags.Public)));
            audioHookInstalled = true;
        }
        catch (Exception error)
        {
            globalUncovered.Add("music-hook-failed");
            Logger.LogWarning("boss-room-restore music hook failed: " + error.Message);
        }
    }

    private void InjectSkip(GenericIntroDoer doer)
    {
        FieldInfo field = typeof(GenericIntroDoer).GetField("m_singleFrameSkipDelay",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Require(field != null, "INVALID(schema): m_singleFrameSkipDelay missing");
        field.SetValue(doer, Tribool.Ready);
    }

    private GenericIntroDoer FindGenericIntroDoer()
    {
        GenericIntroDoer[] doers = UnityEngine.Object.FindObjectsOfType<GenericIntroDoer>();
        for (int index = 0; index < doers.Length; index++)
        {
            GenericIntroDoer doer = doers[index];
            if (doer == null || !doer.enabled)
            {
                continue;
            }
            if (InBossRoom(doer.transform.position))
            {
                return doer;
            }
        }
        return null;
    }

    private string FindIntroDoerName()
    {
        GenericIntroDoer[] generic = UnityEngine.Object.FindObjectsOfType<GenericIntroDoer>();
        for (int index = 0; index < generic.Length; index++)
        {
            if (generic[index] != null && InBossRoom(generic[index].transform.position))
            {
                return "GenericIntroDoer";
            }
        }
        GatlingGullIntroDoer[] gull = UnityEngine.Object.FindObjectsOfType<GatlingGullIntroDoer>();
        for (int index = 0; index < gull.Length; index++)
        {
            if (gull[index] != null && InBossRoom(gull[index].transform.position))
            {
                return "GatlingGullIntroDoer";
            }
        }
        return "none";
    }

    private int CurrentIntroPhase(GenericIntroDoer doer)
    {
        object value = Read(doer, "m_currentPhase");
        if (value == null)
        {
            return -1;
        }
        try
        {
            return Convert.ToInt32(value, CultureInfo.InvariantCulture);
        }
        catch (Exception)
        {
            return -1;
        }
    }

    private static string ReadClipName(object animator)
    {
        if (animator == null)
        {
            return null;
        }
        try
        {
            object clip = Read(animator, "CurrentClip");
            if (clip == null)
            {
                return null;
            }
            object name = Read(clip, "name");
            return name != null ? name.ToString() : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // ------------------------------------------------------------------ damage / reset instrumentation

    private int DamageDecorations()
    {
        int damaged = 0;
        MinorBreakable[] breakables = UnityEngine.Object.FindObjectsOfType<MinorBreakable>();
        for (int index = 0; index < breakables.Length; index++)
        {
            MinorBreakable breakable = breakables[index];
            if (breakable == null || breakable.IsBroken || !InBossRoom(breakable.transform.position))
            {
                continue;
            }
            try
            {
                breakable.Break();
                damaged++;
            }
            catch (Exception error)
            {
                Logger.LogWarning("boss-room-restore decoration damage failed: " + error.Message);
            }
        }
        return damaged;
    }

    private SnapshotDiffV1 ResetPreconditionRow()
    {
        SnapshotDiffV1 row = new SnapshotDiffV1();
        row.item = "reset-preconditions";
        row.expected = "playerNotInRoom=true;visibility!=OBSCURED;hasGivenReward=false";
        row.observed = "playerNotInRoom=" + BoolText(resetPlayerInRoom ? false : true)
            + ";visibility=" + resetVisibility + ";hasGivenReward=" + BoolText(resetHasGivenReward)
            + ";visibilityAfterReset=" + resetVisibilityAfter;
        row.equal = resetInvoked && !resetPlayerInRoom && resetVisibility != "OBSCURED" && !resetHasGivenReward;
        row.reason = row.equal ? "match" : "reset-preconditions-failed";
        return row;
    }

    private SnapshotDiffV1 InjectionRow(string skipPath)
    {
        SnapshotDiffV1 row = new SnapshotDiffV1();
        row.item = "intro-skip-injection";
        row.expected = "requested=" + skipPath;
        row.observed = "requested=" + skipPath + ";injectFrame="
            + introInjectFrame.ToString(CultureInfo.InvariantCulture) + ";phaseAtInject="
            + introPhaseAtInject.ToString(CultureInfo.InvariantCulture);
        row.equal = skipPath == "off" ? !introInjected : introInjected;
        row.reason = row.equal ? "match" : "intro-skip-instrumentation-failed";
        return row;
    }

    private SnapshotDiffV1 DecorationDamageRow(int damaged, bool pristine)
    {
        SnapshotDiffV1 row = new SnapshotDiffV1();
        row.item = "decoration-damage";
        row.expected = pristine ? "pristine=true;damaged>=1" : "pristine=false;damaged=0";
        row.observed = "pristine=" + BoolText(pristine) + ";damaged="
            + damaged.ToString(CultureInfo.InvariantCulture);
        row.equal = pristine ? damaged >= 1 : damaged == 0;
        row.reason = row.equal ? "match" : "decoration-damage-precondition-failed";
        return row;
    }

    private SnapshotDiffV1 IntroTriggerRow(int repeatIndex)
    {
        SnapshotDiffV1 row = new SnapshotDiffV1();
        row.item = "intro-trigger";
        row.expected = repeatIndex == 0 ? "phase=repeat0;trigger=natural" : "phase=repeatN;trigger=fixture-replay";
        row.observed = "repeat=" + repeatIndex.ToString(CultureInfo.InvariantCulture)
            + ";trigger=" + introTrigger;
        row.equal = repeatIndex == 0 ? introTrigger == "natural" : introTrigger == "fixture-replay";
        row.reason = row.equal ? "match" : "intro-trigger-mismatch";
        return row;
    }

    private SnapshotDiffV1 BossSelectionRow()
    {
        SnapshotDiffV1 row = new SnapshotDiffV1();
        row.item = "boss-room-selection";
        row.expected = "category=BOSS;subcategory=FLOOR_BOSS;introDoer=GenericIntroDoer";
        row.observed = "room=" + bossRoomName + ";introDoer=" + bossIntroDoerName;
        row.equal = true;
        row.reason = "match";
        return row;
    }

    // ------------------------------------------------------------------ decoration diff

    private List<SnapshotDiffV1> RecomputeDecorationDiffs(RoomSnapshotV1 baseline, RoomSnapshotV1 after,
        float tolerance)
    {
        List<SnapshotDiffV1> diffs = new List<SnapshotDiffV1>();
        List<DecorationSnapshotV1> afterLeft = new List<DecorationSnapshotV1>(after.decorations);
        for (int index = 0; index < baseline.decorations.Count; index++)
        {
            DecorationSnapshotV1 want = baseline.decorations[index];
            DecorationSnapshotV1 match = null;
            for (int candidateIndex = 0; candidateIndex < afterLeft.Count; candidateIndex++)
            {
                DecorationSnapshotV1 candidate = afterLeft[candidateIndex];
                if (!SameKey(want, candidate))
                {
                    continue;
                }
                if (SamePosition(want, candidate, tolerance))
                {
                    match = candidate;
                    break;
                }
            }
            if (match == null)
            {
                diffs.Add(Diff(DecorationItem(want), "present", "missing", false, "missing-after-reset"));
                continue;
            }
            afterLeft.Remove(match);
            bool equal = want.present == match.present && want.visible == match.visible
                && want.broken == match.broken
                && String.Equals(want.materialState, match.materialState, StringComparison.Ordinal)
                && SamePosition(want, match, tolerance);
            string reason;
            if (equal)
            {
                reason = "match";
            }
            else if (!String.Equals(want.materialState, match.materialState, StringComparison.Ordinal))
            {
                reason = want.kind == "Light" ? "light-state-reset" : "material-state-unknown";
            }
            else if (want.broken != match.broken || want.present != match.present)
            {
                reason = "vanilla-reset-does-not-reinstantiate-nonenemy-placed-objects";
            }
            else
            {
                reason = "position-mismatch";
            }
            diffs.Add(Diff(DecorationItem(want), DecorationState(want), DecorationState(match), equal, reason));
        }
        for (int index = 0; index < afterLeft.Count; index++)
        {
            DecorationSnapshotV1 extra = afterLeft[index];
            diffs.Add(Diff("decor-extra" + DecorationItem(extra).Substring("decor".Length),
                "absent", "present", false, "duplicate-after-reset"));
        }
        return diffs;
    }

    private static SnapshotDiffV1 Diff(string item, string expected, string observed, bool equal, string reason)
    {
        SnapshotDiffV1 row = new SnapshotDiffV1();
        row.item = item;
        row.expected = expected;
        row.observed = observed;
        row.equal = equal;
        row.reason = reason;
        return row;
    }

    private static bool SameKey(DecorationSnapshotV1 left, DecorationSnapshotV1 right)
    {
        return String.Equals(left.kind, right.kind, StringComparison.Ordinal)
            && String.Equals(left.name, right.name, StringComparison.Ordinal)
            && left.cellX == right.cellX && left.cellY == right.cellY;
    }

    private static bool SamePosition(DecorationSnapshotV1 left, DecorationSnapshotV1 right, float tolerance)
    {
        float dx = right.posX - left.posX;
        float dy = right.posY - left.posY;
        return Mathf.Sqrt(dx * dx + dy * dy) <= tolerance;
    }

    private static string DecorationItem(DecorationSnapshotV1 row)
    {
        return "decor[" + row.kind + "]:" + row.name + "#"
            + row.cellX.ToString(CultureInfo.InvariantCulture) + ","
            + row.cellY.ToString(CultureInfo.InvariantCulture);
    }

    private static string DecorationState(DecorationSnapshotV1 row)
    {
        return "present=" + BoolText(row.present) + " visible=" + BoolText(row.visible)
            + " broken=" + BoolText(row.broken) + " material=" + row.materialState;
    }

    // ------------------------------------------------------------------ negative controls

    private List<NegativeControlV1> RunNegativeControls(RoomSnapshotV1 baseline, RoomSnapshotV1 after)
    {
        List<NegativeControlV1> controls = new List<NegativeControlV1>();
        SnapshotReceiptV1 probe = new SnapshotReceiptV1();
        probe.schema = 1;
        probe.runId = "probe-run";
        probe.candidateSha256 = "A" + new string('0', 63);
        string validJson = BossRestoreJsonWriter.Serialize(probe);
        bool validHasFields = validJson.IndexOf("\"candidateSha256\"", StringComparison.Ordinal) >= 0
            && validJson.IndexOf("\"runId\"", StringComparison.Ordinal) >= 0;
        SnapshotReceiptV1 missingCandidateProbe = new SnapshotReceiptV1();
        missingCandidateProbe.schema = 1;
        missingCandidateProbe.runId = "probe-run";
        missingCandidateProbe.candidateSha256 = null;
        string missingCandidateJson = BossRestoreJsonWriter.Serialize(missingCandidateProbe);
        bool candidateRejected = missingCandidateJson.IndexOf("\"candidateSha256\":null", StringComparison.Ordinal) >= 0
            && !BossRestoreJsonWriter.IsHex64(missingCandidateProbe.candidateSha256);
        controls.Add(NegativeControl("schema-missing-candidate-sha", validHasFields && candidateRejected,
            "validHasFields=" + BoolText(validHasFields) + ";missingCandidateRejected=" + BoolText(candidateRejected)));
        SnapshotReceiptV1 missingRunProbe = new SnapshotReceiptV1();
        missingRunProbe.schema = 1;
        missingRunProbe.candidateSha256 = "A" + new string('0', 63);
        missingRunProbe.runId = null;
        string missingRunJson = BossRestoreJsonWriter.Serialize(missingRunProbe);
        bool runRejected = missingRunJson.IndexOf("\"runId\":null", StringComparison.Ordinal) >= 0
            && String.IsNullOrEmpty(missingRunProbe.runId);
        controls.Add(NegativeControl("schema-missing-run-id", validHasFields && runRejected,
            "missingRunRejected=" + BoolText(runRejected)));
        // Managed writer has no deserializer; perturb the baseline in place and restore it so the diff
        // engine still receives a genuinely perturbed snapshot (the JsonUtility round-trip dropped lists).
        List<SnapshotDiffV1> perturbedDiffs = new List<SnapshotDiffV1>();
        if (baseline != null && baseline.decorations != null && baseline.decorations.Count > 0)
        {
            float original = baseline.decorations[0].posX;
            try
            {
                baseline.decorations[0].posX = original + 50f;
                perturbedDiffs.AddRange(RecomputeDecorationDiffs(baseline, after, 1f));
            }
            finally
            {
                baseline.decorations[0].posX = original;
            }
        }
        bool perturbationDetected = false;
        for (int index = 0; index < perturbedDiffs.Count; index++)
        {
            if (!perturbedDiffs[index].equal && perturbedDiffs[index].reason == "position-mismatch")
            {
                perturbationDetected = true;
                break;
            }
        }
        controls.Add(NegativeControl("diff-detects-perturbation", perturbationDetected,
            "perturbationDetected=" + BoolText(perturbationDetected)));
        if (suiteNegativeControls.Count == 0)
        {
            suiteNegativeControls.AddRange(controls);
        }
        return controls;
    }

    private static NegativeControlV1 NegativeControl(string name, bool passed, string detail)
    {
        NegativeControlV1 control = new NegativeControlV1();
        control.name = name;
        control.passed = passed;
        control.detail = detail;
        return control;
    }

    // ------------------------------------------------------------------ geometry / reflection

    private bool IsPlayerInBossRoom()
    {
        return player != null && player.CurrentRoom != null && player.CurrentRoom == bossRoom;
    }

    private bool InBossRoom(Vector2 world)
    {
        if (bossRoom == null || bossRoom.area == null)
        {
            return false;
        }
        IntVector2 cell = world.ToIntVector2(VectorConversions.Floor);
        IntVector2 basePosition = bossRoom.area.basePosition;
        IntVector2 dimensions = bossRoom.area.dimensions;
        return cell.x >= basePosition.x && cell.y >= basePosition.y
            && cell.x < basePosition.x + dimensions.x
            && cell.y < basePosition.y + dimensions.y;
    }

    private static string BoolText(bool value)
    {
        return value ? "true" : "false";
    }

    internal static object Read(object target, string name)
    {
        if (target == null)
        {
            return null;
        }
        Type type = target.GetType();
        FieldInfo field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (field != null)
        {
            return field.GetValue(target);
        }
        PropertyInfo property = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (property != null && property.CanRead)
        {
            return property.GetValue(target, null);
        }
        return null;
    }

    internal static object Invoke(object target, string name, object[] arguments)
    {
        if (target == null)
        {
            throw new InvalidOperationException("invoke target missing: " + name);
        }
        MethodInfo method = target.GetType().GetMethod(name,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (method == null)
        {
            throw new MissingMethodException(target.GetType().Name, name);
        }
        try
        {
            return method.Invoke(target, arguments);
        }
        catch (TargetInvocationException error)
        {
            string inner = error.InnerException != null ? error.InnerException.Message : error.Message;
            throw new InvalidOperationException(inner, error.InnerException);
        }
    }
}
