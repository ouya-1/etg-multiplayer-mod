// lane #236-a1 tests-only fixture skeleton (coordinator-authored).
// Scope: #297 room enemy snapshot/rewind/respawn and #298 boss-room decoration/intro snapshot.
// This file is a skeleton: it is NOT compiled or deployed in this order. It must be reviewed,
// compile-checked and gated by sisyphus before any native window.
// Self-written; only vanilla game APIs and this repository fixture shapes are used. No code,
// binary or resource from ETG-Gameplay-Dashboard (GPL-3.0-only) is copied or loaded.
//
// Receipt/snapshot fields follow build/lane-236-a1/FEASIBILITY-236-297-298.md section 4 and
// build/lane-236-a1/metis-plan.md draft-2 (cookie: cameraView=room, inputRestored=null,
// productAcceptance=false, uncovered[] mandatory).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using BepInEx;
using Dungeonator;
using UnityEngine;

[Serializable]
public sealed class RoomSnapshotV1
{
    public int schema = 1;
    public string lane = "236-a1";
    public int issue;
    public string runId;
    public string mode;
    public RoomScopeV1 room = new RoomScopeV1();
    public CameraScopeV1 camera = new CameraScopeV1();
    public EntryScopeV1 entry = new EntryScopeV1();
    public List<EnemySnapshotV1> enemies = new List<EnemySnapshotV1>();
    public List<DecorationSnapshotV1> decorations = new List<DecorationSnapshotV1>();
    public BossIntroSnapshotV1 boss = new BossIntroSnapshotV1();
}

[Serializable]
public sealed class RoomScopeV1
{
    public string name;
    public string guid;
    public string category;
    public int baseX;
    public int baseY;
    public bool procedural;
}

[Serializable]
public sealed class CameraScopeV1
{
    public string view;
    public float zoom;
    public float width;
    public float height;
}

[Serializable]
public sealed class EntryScopeV1
{
    public int frame;
    public float seconds;
    public string phase;
}

[Serializable]
public sealed class EnemySnapshotV1
{
    public int slot;
    public string enemyGuid;
    public string name;
    public int cellX;
    public int cellY;
    public float posX;
    public float posY;
    public float health;
    public float maxHealth;
    public string spawnGroup;
    public int wave;
    public string phase;
    public string clip;
    public bool rendererEnabled;
    public List<string> vfx = new List<string>();
}

[Serializable]
public sealed class DecorationSnapshotV1
{
    public string kind;
    public string name;
    public int cellX;
    public int cellY;
    public float posX;
    public float posY;
    public bool present;
    public bool visible;
    public bool broken;
    public string materialState;
    public string note;
}

[Serializable]
public sealed class BossIntroSnapshotV1
{
    public string introDoer;
    public List<string> phases = new List<string>();
    public List<int> phaseFrames = new List<int>();
    public List<string> clips = new List<string>();
    public List<string> musicEvents = new List<string>();
    public bool bossCardSeen;
    public string skipPath;
}

[Serializable]
public sealed class SnapshotRefV1
{
    public string path;
    public string sha256;
    public string kind;
}

[Serializable]
public sealed class SnapshotDiffV1
{
    public string item;
    public string expected;
    public string observed;
    public bool equal;
    public string reason;
}

[Serializable]
public sealed class ExternalMonitoringV1
{
    public string tool = "none";
    public bool attached;
    public bool startedBeforeTargetFrame;
    public float durationSeconds;
    public int samples;
    public int coverageFrames;
    public bool covered;
    public string note = "offline skeleton; native later requires Very Sleepy attach and coverage record";
}

[Serializable]
public sealed class NegativeControlV1
{
    public string name;
    public bool passed;
    public string detail;
}

[Serializable]
public sealed class SnapshotReceiptV1
{
    public int schema = 1;
    public int issue;
    public string runId;
    public string[] argv;
    public string candidateSha256;
    public string fixtureSha256;
    public string deployedSha256;
    public string cameraView;
    public float cameraZoom;
    public string roleA, roleB;
    public string launchStartUtc, launchEndUtc;
    public float launchSeconds;
    public int windowStartFrame, windowEndFrame, windowFrames;
    public int observationDrops;
    public string inputRestored = "NA";
    public string inputRestoredNote = "fixture-injects-no-input";
    public bool nativeUnityExecution;
    public bool productAcceptance = false;
    public List<SnapshotRefV1> snapshots = new List<SnapshotRefV1>();
    public List<SnapshotDiffV1> diffs = new List<SnapshotDiffV1>();
    public List<NegativeControlV1> negativeControls = new List<NegativeControlV1>();
    public ExternalMonitoringV1 externalMonitoring = new ExternalMonitoringV1();
    public List<string> uncovered = new List<string>();
}

[BepInPlugin("com.local.etg.roomsnapshotfixture", "Room Snapshot Fixture", "0.0.0")]
public sealed class RoomSnapshotFixture : BaseUnityPlugin
{
    private const string OwnedMarker = "generation-probe-owned.txt";
    private static readonly string[] RequiredArgs = new string[]
    {
        "-etgm-snapshot-root", "-etgm-tag", "-etgm-snapshot-mode", "-etgm-snapshot-action"
    };

    private string root, output, role, mode, action, skipPath, error;
    private int repeat = 3, midPhase = 2;
    private float seconds = 8f;
    private bool active, finished, nativeUnityExecution;
    private int stage;
    private string status = "STARTING";
    private string[] argv;
    private string runId;
    private int issue;
    private string fixtureSha256;
    private RoomHandler trackedRoom;
    private readonly List<SnapshotRefV1> snapshots = new List<SnapshotRefV1>();
    private readonly List<SnapshotDiffV1> diffs = new List<SnapshotDiffV1>();
    private readonly List<NegativeControlV1> negativeControls = new List<NegativeControlV1>();
    private readonly List<string> uncovered = new List<string>();
    private int windowStartFrame, windowEndFrame;
    private float launchStartedUtcSeconds;

    private void Awake()
    {
        argv = Environment.GetCommandLineArgs();
        root = Arg("-etgm-snapshot-root");
        role = Arg("-etgm-tag");
        mode = Arg("-etgm-snapshot-mode");
        action = Arg("-etgm-snapshot-action");
        skipPath = Arg("-etgm-snapshot-skip");
        repeat = Math.Max(1, ArgInt("-etgm-snapshot-repeat", 3));
        midPhase = Math.Max(0, ArgInt("-etgm-snapshot-mid-phase", 2));
        seconds = Math.Max(1f, ArgFloat("-etgm-snapshot-seconds", 8f));
        if (String.IsNullOrEmpty(skipPath)) skipPath = "off";
        if (String.IsNullOrEmpty(root) || (role != "A" && role != "B")
            || (mode != "room" && mode != "boss")
            || (action != "snapshot" && action != "rewind" && action != "respawn" && action != "intro"))
        {
            enabled = false;
            return;
        }
        root = Path.GetFullPath(root);
        output = Path.GetFullPath(Path.Combine(Paths.BepInExRootPath, ".."));
        if (!String.Equals(output, Path.Combine(root, role), StringComparison.OrdinalIgnoreCase)
            || !File.Exists(Path.Combine(output, OwnedMarker)))
        {
            throw new InvalidOperationException("Room snapshot fixture requires its own runtime tree.");
        }
        issue = mode == "boss" ? 298 : 297;
        fixtureSha256 = Sha256File(Path.Combine(Path.Combine(Paths.BepInExRootPath, "plugins"), "EtgRoomSnapshotFixture.dll"));
        runId = DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff", CultureInfo.InvariantCulture) + "-" + role;
        launchStartedUtcSeconds = Time.realtimeSinceStartup;
        active = true;
        Logger.LogInfo("room-snapshot fixture armed role=" + role + " mode=" + mode + " action=" + action + " repeat=" + repeat.ToString(CultureInfo.InvariantCulture));
    }

    private void Update()
    {
        if (!active || finished) return;
        if (GameManager.Instance == null || GameManager.Instance.PrimaryPlayer == null) return;
        if (GameManager.Instance.IsLoadingLevel) return;
        if (stage == 0)
        {
            stage = 1;
            StartCoroutine(Run());
        }
    }

    private IEnumerator Run()
    {
            trackedRoom = GameManager.Instance.PrimaryPlayer.CurrentRoom;
            if (trackedRoom == null)
            {
                Finish("INVALID(no-room)", "player has no current room");
                yield break;
            }
            if (!ModeMatchesRoom())
            {
                Finish("INVALID(mode-room-mismatch)", "mode=" + mode + " category=" + RoomCategory());
                yield break;
            }
            windowStartFrame = Time.frameCount;
            if (action == "intro")
            {
                RoomSnapshotV1 introSnap = Capture("intro");
                yield return StartCoroutine(ObserveIntro(introSnap));
                AddSnapshot("intro", introSnap);
            }
            else
            {
                for (int i = 0; i < repeat; i++)
                {
                    RoomSnapshotV1 baseline = Capture("baseline");
                    AddSnapshot("baseline", baseline);
                    if (action == "snapshot")
                    {
                        yield return null;
                        continue;
                    }
                    if (action == "rewind")
                    {
                        bool left = false;
                        yield return StartCoroutine(LeaveRoom(delegate(bool ok) { left = ok; }));
                        if (!left)
                        {
                            Finish("INVALID(no-exit)", "could not leave room for vanilla reset");
                            yield break;
                        }
                        trackedRoom.ResetPredefinedRoomLikeDarkSouls();
                        yield return null;
                        yield return null;
                        bool returned = false;
                        yield return StartCoroutine(EnterRoom(trackedRoom, delegate(bool ok) { returned = ok; }));
                        if (!returned)
                        {
                            Finish("INVALID(no-reentry)", "could not re-enter room after vanilla reset");
                            yield break;
                        }
                    }
                    else if (action == "respawn")
                    {
                        yield return StartCoroutine(ClearActiveEnemies());
                        yield return StartCoroutine(RespawnFromSnapshot(baseline));
                    }
                    RoomSnapshotV1 after = Capture("after-" + action);
                    AddSnapshot("after-" + action, after);
                    Diff(baseline, after);
                }
            }
            windowEndFrame = Time.frameCount;
            RunNegativeControls();
            Finish("SNAPSHOT_OBSERVED", null);
    }

    private bool ModeMatchesRoom()
    {
        bool boss = RoomCategoryEnumIsBoss();
        return mode == "boss" ? boss : !boss;
    }

    private string RoomCategory()
    {
        try { return trackedRoom.area.PrototypeRoomCategory.ToString(); }
        catch (Exception) { return "unknown"; }
    }

    private bool RoomCategoryEnumIsBoss()
    {
        try { return trackedRoom.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS; }
        catch (Exception) { return false; }
    }

    private RoomSnapshotV1 Capture(string kind)
    {
        RoomSnapshotV1 snap = new RoomSnapshotV1();
        snap.issue = issue;
        snap.runId = runId;
        snap.mode = action;
        snap.room = new RoomScopeV1();
        snap.room.name = trackedRoom.GetRoomName();
        snap.room.guid = RoomGuid();
        snap.room.category = RoomCategory();
        snap.room.baseX = trackedRoom.area.basePosition.x;
        snap.room.baseY = trackedRoom.area.basePosition.y;
        snap.room.procedural = trackedRoom.area.IsProceduralRoom;
        snap.camera = new CameraScopeV1();
        snap.camera.view = "room";
        snap.entry = new EntryScopeV1();
        snap.entry.frame = Time.frameCount;
        snap.entry.seconds = Time.time;
        snap.entry.phase = kind;
        snap.enemies = CaptureEnemies();
        snap.decorations = CaptureDecorations();
        snap.boss = CaptureBossIntro();
        return snap;
    }

    private string RoomGuid()
    {
        try
        {
            if (trackedRoom.area.prototypeRoom != null) return trackedRoom.area.prototypeRoom.GUID;
            if (trackedRoom.area.runtimePrototypeData != null) return trackedRoom.area.runtimePrototypeData.GUID;
        }
        catch (Exception) { }
        return null;
    }

    private List<EnemySnapshotV1> CaptureEnemies()
    {
        List<EnemySnapshotV1> result = new List<EnemySnapshotV1>();
        List<AIActor> enemies = trackedRoom.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
        if (enemies == null) return result;
        List<AIActor> ordered = new List<AIActor>(enemies);
        ordered.Sort(CompareActors);
        for (int i = 0; i < ordered.Count; i++)
        {
            AIActor actor = ordered[i];
            if (actor == null) continue;
            EnemySnapshotV1 row = new EnemySnapshotV1();
            row.slot = i;
            row.enemyGuid = SafeGuid(actor);
            row.name = actor.name;
            Vector2 position = actor.transform.position;
            IntVector2 cell = position.ToIntVector2(VectorConversions.Floor);
            row.cellX = cell.x;
            row.cellY = cell.y;
            row.posX = position.x;
            row.posY = position.y;
            row.health = actor.healthHaver != null ? actor.healthHaver.GetCurrentHealth() : 0f;
            row.maxHealth = actor.healthHaver != null ? actor.healthHaver.GetMaxHealth() : 0f;
            row.spawnGroup = "initial";
            row.wave = 0;
            row.phase = actor.IsGone ? "exit" : "combat";
            row.clip = CurrentClip(actor);
            row.rendererEnabled = RendererEnabled(actor);
            result.Add(row);
        }
        return result;
    }

    private static int CompareActors(AIActor left, AIActor right)
    {
        string a = SafeGuid(left);
        string b = SafeGuid(right);
        int byGuid = String.CompareOrdinal(a, b);
        if (byGuid != 0) return byGuid;
        return left.transform.position.x.CompareTo(right.transform.position.x);
    }

    private static string SafeGuid(AIActor actor)
    {
        try { return actor != null && actor.EnemyGuid != null ? actor.EnemyGuid : "unknown"; }
        catch (Exception) { return "unknown"; }
    }

    private static string CurrentClip(AIActor actor)
    {
        try
        {
            tk2dSpriteAnimator animator = actor.GetComponent<tk2dSpriteAnimator>();
            if (animator != null && animator.CurrentClip != null) return animator.CurrentClip.name;
        }
        catch (Exception) { }
        return null;
    }

    private static bool RendererEnabled(AIActor actor)
    {
        try
        {
            tk2dSprite sprite = actor.GetComponent<tk2dSprite>();
            return sprite != null && sprite.renderer != null && sprite.renderer.enabled;
        }
        catch (Exception) { return false; }
    }

    private List<DecorationSnapshotV1> CaptureDecorations()
    {
        List<DecorationSnapshotV1> result = new List<DecorationSnapshotV1>();
        MinorBreakable[] minors = UnityEngine.Object.FindObjectsOfType<MinorBreakable>();
        for (int i = 0; i < minors.Length; i++)
        {
            MinorBreakable minor = minors[i];
            if (minor == null || !InRoom(minor.transform.position)) continue;
            DecorationSnapshotV1 row = NewDecoration("MinorBreakable", minor.name, minor.transform.position);
            row.broken = minor.IsBroken;
            row.visible = minor.gameObject.activeInHierarchy;
            result.Add(row);
        }
        FlippableCover[] covers = UnityEngine.Object.FindObjectsOfType<FlippableCover>();
        for (int i = 0; i < covers.Length; i++)
        {
            FlippableCover cover = covers[i];
            if (cover == null || !InRoom(cover.transform.position)) continue;
            DecorationSnapshotV1 row = NewDecoration("FlippableCover", cover.name, cover.transform.position);
            row.visible = cover.gameObject.activeInHierarchy;
            result.Add(row);
        }
        TallGrassPatch[] grasses = UnityEngine.Object.FindObjectsOfType<TallGrassPatch>();
        for (int i = 0; i < grasses.Length; i++)
        {
            TallGrassPatch grass = grasses[i];
            if (grass == null || !InRoom(grass.transform.position)) continue;
            DecorationSnapshotV1 row = NewDecoration("TallGrassPatch", grass.name, grass.transform.position);
            row.visible = grass.gameObject.activeInHierarchy;
            result.Add(row);
        }
        DecalObject[] decals = UnityEngine.Object.FindObjectsOfType<DecalObject>();
        for (int i = 0; i < decals.Length; i++)
        {
            DecalObject decal = decals[i];
            if (decal == null || !InRoom(decal.transform.position)) continue;
            DecorationSnapshotV1 row = NewDecoration("DecalObject", decal.name, decal.transform.position);
            row.visible = decal.gameObject.activeInHierarchy;
            result.Add(row);
        }
        Light[] lights = UnityEngine.Object.FindObjectsOfType<Light>();
        for (int i = 0; i < lights.Length; i++)
        {
            Light light = lights[i];
            if (light == null || !InRoom(light.transform.position)) continue;
            DecorationSnapshotV1 row = NewDecoration("Light", light.name, light.transform.position);
            row.visible = light.enabled;
            row.materialState = light.intensity.ToString("0.###", CultureInfo.InvariantCulture);
            result.Add(row);
        }
        return result;
    }

    private bool InRoom(Vector2 position)
    {
        IntVector2 cell = position.ToIntVector2(VectorConversions.Floor);
        IntVector2 origin = trackedRoom.area.basePosition;
        IntVector2 size = trackedRoom.area.dimensions;
        return cell.x >= origin.x && cell.y >= origin.y && cell.x < origin.x + size.x && cell.y < origin.y + size.y;
    }

    private static DecorationSnapshotV1 NewDecoration(string kind, string name, Vector2 position)
    {
        DecorationSnapshotV1 row = new DecorationSnapshotV1();
        row.kind = kind;
        row.name = name;
        IntVector2 cell = position.ToIntVector2(VectorConversions.Floor);
        row.cellX = cell.x;
        row.cellY = cell.y;
        row.posX = position.x;
        row.posY = position.y;
        row.present = true;
        row.visible = true;
        return row;
    }

    private BossIntroSnapshotV1 CaptureBossIntro()
    {
        BossIntroSnapshotV1 snap = new BossIntroSnapshotV1();
        snap.skipPath = skipPath;
        GenericIntroDoer doer = FindIntroDoer();
        if (doer == null)
        {
            snap.introDoer = "none";
            return snap;
        }
        snap.introDoer = "GenericIntroDoer";
        int phase = GetIntField(doer, "m_currentPhase", -1);
        if (phase >= 0)
        {
            snap.phases.Add(phase.ToString(CultureInfo.InvariantCulture));
            snap.phaseFrames.Add(Time.frameCount);
        }
        if (!String.IsNullOrEmpty(doer.BossMusicEvent)) snap.musicEvents.Add(doer.BossMusicEvent);
        if (!String.IsNullOrEmpty(doer.introAnim)) snap.clips.Add(doer.introAnim);
        if (!String.IsNullOrEmpty(doer.preIntroAnim)) snap.clips.Add(doer.preIntroAnim);
        return snap;
    }

    private GenericIntroDoer FindIntroDoer()
    {
        try
        {
            List<GenericIntroDoer> doers = trackedRoom.GetComponentsInRoom<GenericIntroDoer>();
            if (doers != null && doers.Count > 0) return doers[0];
        }
        catch (Exception) { }
        return null;
    }

    private IEnumerator ObserveIntro(RoomSnapshotV1 snapshot)
    {
        GenericIntroDoer doer = FindIntroDoer();
        if (doer == null)
        {
            snapshot.boss.introDoer = "none";
            uncovered.Add("INTRO_DOER_NOT_FOUND");
            yield break;
        }
        int lastPhase = -2;
        bool requested = false;
        float started = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - started < seconds)
        {
            doer = FindIntroDoer();
            if (doer == null) break;
            int phase = GetIntField(doer, "m_currentPhase", -1);
            if (phase != lastPhase)
            {
                snapshot.boss.phases.Add(phase.ToString(CultureInfo.InvariantCulture));
                snapshot.boss.phaseFrames.Add(Time.frameCount);
                lastPhase = phase;
            }
            if (phase == 3) snapshot.boss.bossCardSeen = true;
            if (skipPath == "on" && !requested) requested = RequestSkip(doer);
            if (skipPath == "mid" && !requested && phase >= midPhase) requested = RequestSkip(doer);
            if (phase > 5) break;
            yield return null;
        }
        if (skipPath != "off" && !requested) uncovered.Add("INTRO_SKIP_FIELD_UNAVAILABLE");
    }

    private bool RequestSkip(GenericIntroDoer doer)
    {
        try
        {
            FieldInfo field = typeof(GenericIntroDoer).GetField("m_singleFrameSkipDelay", BindingFlags.Instance | BindingFlags.NonPublic);
            if (field == null) return false;
            Type triboolType = field.FieldType;
            FieldInfo ready = triboolType.GetField("Ready", BindingFlags.Static | BindingFlags.Public);
            if (ready == null) return false;
            field.SetValue(doer, ready.GetValue(null));
            return true;
        }
        catch (Exception) { return false; }
    }

    private int GetIntField(object target, string name, int fallback)
    {
        try
        {
            FieldInfo field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            if (field == null) return fallback;
            object value = field.GetValue(target);
            if (value is int) return (int)value;
            if (value is Enum) return Convert.ToInt32(value, CultureInfo.InvariantCulture);
        }
        catch (Exception) { }
        return fallback;
    }

    private IEnumerator LeaveRoom(Action<bool> done)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        RoomHandler destination = null;
        try
        {
            for (int i = 0; i < trackedRoom.connectedRooms.Count; i++)
            {
                if (trackedRoom.connectedRooms[i] != null && trackedRoom.connectedRooms[i] != trackedRoom)
                {
                    destination = trackedRoom.connectedRooms[i];
                    break;
                }
            }
        }
        catch (Exception) { }
        if (destination == null)
        {
            done(false);
            yield break;
        }
        player.AttemptTeleportToRoom(destination, true, true);
        int frames = 0;
        while (player.CurrentRoom == trackedRoom && frames < 300)
        {
            frames++;
            yield return null;
        }
        done(player.CurrentRoom != trackedRoom);
    }

    private IEnumerator EnterRoom(RoomHandler room, Action<bool> done)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        player.AttemptTeleportToRoom(room, true, true);
        int frames = 0;
        while (player.CurrentRoom != room && frames < 300)
        {
            frames++;
            yield return null;
        }
        done(player.CurrentRoom == room);
    }

    private IEnumerator ClearActiveEnemies()
    {
        List<AIActor> enemies = trackedRoom.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
        if (enemies == null) yield break;
        List<AIActor> copy = new List<AIActor>(enemies);
        for (int i = 0; i < copy.Count; i++)
        {
            if (copy[i] != null) UnityEngine.Object.Destroy(copy[i].gameObject);
            yield return null;
        }
        uncovered.Add("RESPAWN_CLEAR_USES_DESTROY_WITHOUT_DEREGISTER");
    }

    private IEnumerator RespawnFromSnapshot(RoomSnapshotV1 snapshot)
    {
        for (int i = 0; i < snapshot.enemies.Count; i++)
        {
            EnemySnapshotV1 row = snapshot.enemies[i];
            if (String.IsNullOrEmpty(row.enemyGuid) || row.enemyGuid == "unknown")
            {
                uncovered.Add("RESPAWN_PREFAB_MISSING:" + row.slot.ToString(CultureInfo.InvariantCulture));
                continue;
            }
            AIActor prefab = LoadEnemyPrefab(row.enemyGuid);
            if (prefab == null)
            {
                uncovered.Add("RESPAWN_PREFAB_MISSING:" + row.enemyGuid);
                continue;
            }
            AIActor.Spawn(prefab, new Vector2(row.posX, row.posY), trackedRoom, true);
            yield return null;
        }
    }

    private AIActor LoadEnemyPrefab(string enemyGuid)
    {
        try
        {
            DungeonPlaceableBehaviour behaviour = EnemyDatabase.GetOrLoadByGuid(enemyGuid);
            if (behaviour == null) return null;
            return behaviour.GetComponent<AIActor>();
        }
        catch (Exception) { return null; }
    }

    private void Diff(RoomSnapshotV1 expected, RoomSnapshotV1 observed)
    {
        DiffEnemies(expected, observed);
        DiffDecorations(expected, observed);
        SnapshotDiffV1 room = new SnapshotDiffV1();
        room.item = "room";
        room.expected = expected.room.name + "/" + expected.room.category;
        room.observed = observed.room.name + "/" + observed.room.category;
        room.equal = expected.room.name == observed.room.name && expected.room.category == observed.room.category;
        room.reason = room.equal ? null : "room identity changed";
        diffs.Add(room);
    }

    private void DiffEnemies(RoomSnapshotV1 expected, RoomSnapshotV1 observed)
    {
        List<bool> matched = new List<bool>();
        for (int i = 0; i < observed.enemies.Count; i++) matched.Add(false);
        for (int i = 0; i < expected.enemies.Count; i++)
        {
            EnemySnapshotV1 want = expected.enemies[i];
            int found = -1;
            for (int j = 0; j < observed.enemies.Count; j++)
            {
                if (matched[j]) continue;
                EnemySnapshotV1 have = observed.enemies[j];
                if (have.enemyGuid != want.enemyGuid) continue;
                float dx = have.posX - want.posX;
                float dy = have.posY - want.posY;
                if (Math.Sqrt(dx * dx + dy * dy) <= 0.25f) { found = j; break; }
            }
            SnapshotDiffV1 row = new SnapshotDiffV1();
            row.item = "enemy[" + want.slot.ToString(CultureInfo.InvariantCulture) + "]:" + want.enemyGuid;
            row.expected = want.posX.ToString("0.###", CultureInfo.InvariantCulture) + "," + want.posY.ToString("0.###", CultureInfo.InvariantCulture);
            if (found >= 0)
            {
                matched[found] = true;
                EnemySnapshotV1 have = observed.enemies[found];
                row.observed = have.posX.ToString("0.###", CultureInfo.InvariantCulture) + "," + have.posY.ToString("0.###", CultureInfo.InvariantCulture);
                row.equal = true;
            }
            else
            {
                row.observed = "missing-or-mismatched";
                row.equal = false;
                row.reason = "enemy guid/position not restored";
            }
            diffs.Add(row);
        }
        for (int j = 0; j < observed.enemies.Count; j++)
        {
            if (matched[j]) continue;
            EnemySnapshotV1 have = observed.enemies[j];
            SnapshotDiffV1 row = new SnapshotDiffV1();
            row.item = "enemy-extra[" + have.slot.ToString(CultureInfo.InvariantCulture) + "]:" + have.enemyGuid;
            row.expected = "absent";
            row.observed = have.posX.ToString("0.###", CultureInfo.InvariantCulture) + "," + have.posY.ToString("0.###", CultureInfo.InvariantCulture);
            row.equal = false;
            row.reason = "enemy not present in baseline";
            diffs.Add(row);
        }
    }

    private void DiffDecorations(RoomSnapshotV1 expected, RoomSnapshotV1 observed)
    {
        List<bool> matched = new List<bool>();
        for (int i = 0; i < observed.decorations.Count; i++) matched.Add(false);
        for (int i = 0; i < expected.decorations.Count; i++)
        {
            DecorationSnapshotV1 want = expected.decorations[i];
            int found = -1;
            for (int j = 0; j < observed.decorations.Count; j++)
            {
                if (matched[j]) continue;
                DecorationSnapshotV1 have = observed.decorations[j];
                if (have.kind != want.kind) continue;
                float dx = have.posX - want.posX;
                float dy = have.posY - want.posY;
                if (Math.Sqrt(dx * dx + dy * dy) <= 1f) { found = j; break; }
            }
            SnapshotDiffV1 row = new SnapshotDiffV1();
            row.item = "decor[" + want.kind + "]:" + want.name;
            row.expected = "present=" + want.present + " visible=" + want.visible + " broken=" + want.broken;
            if (found >= 0)
            {
                matched[found] = true;
                DecorationSnapshotV1 have = observed.decorations[found];
                row.observed = "present=" + have.present + " visible=" + have.visible + " broken=" + have.broken;
                row.equal = want.present == have.present && want.visible == have.visible && want.broken == have.broken;
                row.reason = row.equal ? null : "decoration state not restored";
            }
            else
            {
                row.observed = "missing";
                row.equal = false;
                row.reason = "decoration missing after restore";
            }
            diffs.Add(row);
        }
    }

    private void AddSnapshot(string kind, RoomSnapshotV1 snapshot)
    {
        string directory = Path.Combine(output, "snapshots");
        Directory.CreateDirectory(directory);
        string file = Path.Combine(directory, "snap-");
        file += kind + "-" + (snapshots.Count + 1).ToString(CultureInfo.InvariantCulture) + ".json";
        string json = JsonUtility.ToJson(snapshot, true);
        File.WriteAllText(file, json, new UTF8Encoding(false));
        SnapshotRefV1 reference = new SnapshotRefV1();
        reference.path = file;
        reference.sha256 = Sha256Text(json);
        reference.kind = kind;
        snapshots.Add(reference);
    }

    private void RunNegativeControls()
    {
        SnapshotReceiptV1 probe = BuildReceipt();
        probe.candidateSha256 = "";
        negativeControls.Add(Negative("schema-missing-candidate-sha", !ValidateReceipt(probe)));
        SnapshotReceiptV1 probe2 = BuildReceipt();
        probe2.runId = "";
        negativeControls.Add(Negative("schema-missing-run-id", !ValidateReceipt(probe2)));
        if (snapshots.Count > 0)
        {
            RoomSnapshotV1 baseline = JsonUtility.FromJson<RoomSnapshotV1>(File.ReadAllText(snapshots[0].path));
            RoomSnapshotV1 perturbed = JsonUtility.FromJson<RoomSnapshotV1>(JsonUtility.ToJson(baseline));
            if (perturbed.enemies.Count > 0)
            {
                perturbed.enemies[0].posX += 1f;
                int before = diffs.Count;
                Diff(baseline, perturbed);
                bool detected = false;
                for (int i = before; i < diffs.Count; i++) if (!diffs[i].equal) detected = true;
                negativeControls.Add(Negative("diff-detects-perturbation", detected));
            }
            else
            {
                uncovered.Add("NEGATIVE_CONTROL_DIFF_SKIPPED:no-enemies");
            }
        }
        for (int i = 0; i < negativeControls.Count; i++)
        {
            if (!negativeControls[i].passed) uncovered.Add("NEGATIVE_CONTROL_FAILED:" + negativeControls[i].name);
        }
    }

    private static NegativeControlV1 Negative(string name, bool passed)
    {
        NegativeControlV1 control = new NegativeControlV1();
        control.name = name;
        control.passed = passed;
        control.detail = passed ? "failed-as-expected" : "fixture accepted an invalid artifact";
        return control;
    }

    private bool ValidateReceipt(SnapshotReceiptV1 receipt)
    {
        if (receipt == null) return false;
        if (String.IsNullOrEmpty(receipt.runId)) return false;
        if (receipt.argv == null || receipt.argv.Length == 0) return false;
        if (!IsSha256(receipt.candidateSha256)) return false;
        if (!IsSha256(receipt.fixtureSha256)) return false;
        if (String.IsNullOrEmpty(receipt.cameraView)) return false;
        if (receipt.snapshots == null || receipt.snapshots.Count == 0) return false;
        return true;
    }

    private static bool IsSha256(string value)
    {
        if (String.IsNullOrEmpty(value) || value.Length != 64) return false;
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            bool hex = (c >= 48 && c <= 57) || (c >= 65 && c <= 70) || (c >= 97 && c <= 102);
            if (!hex) return false;
        }
        return true;
    }

    private SnapshotReceiptV1 BuildReceipt()
    {
        SnapshotReceiptV1 receipt = new SnapshotReceiptV1();
        receipt.issue = issue;
        receipt.runId = runId;
        receipt.argv = argv;
        receipt.candidateSha256 = candidateSha256();
        receipt.fixtureSha256 = fixtureSha256;
        receipt.deployedSha256 = deployedSha256();
        receipt.cameraView = "room";
        receipt.roleA = role == "A" ? role : null;
        receipt.roleB = role == "B" ? role : null;
        receipt.launchStartUtc = launchStartedUtcSeconds.ToString("0.000", CultureInfo.InvariantCulture);
        receipt.launchEndUtc = Time.realtimeSinceStartup.ToString("0.000", CultureInfo.InvariantCulture);
        receipt.launchSeconds = Time.realtimeSinceStartup - launchStartedUtcSeconds;
        receipt.windowStartFrame = windowStartFrame;
        receipt.windowEndFrame = windowEndFrame;
        receipt.windowFrames = Math.Max(0, windowEndFrame - windowStartFrame);
        receipt.observationDrops = 0;
        receipt.nativeUnityExecution = nativeUnityExecution;
        receipt.productAcceptance = false;
        receipt.snapshots = snapshots;
        receipt.diffs = diffs;
        receipt.negativeControls = negativeControls;
        receipt.uncovered = uncovered;
        return receipt;
    }

    private string candidateSha256()
    {
        return deployedSha256();
    }

    private string deployedSha256()
    {
        try
        {
            string plugin = Path.Combine(Path.Combine(Paths.BepInExRootPath, "plugins"), "EtgMultiplayerMod.dll");
            if (File.Exists(plugin)) return Sha256File(plugin);
        }
        catch (Exception) { }
        return null;
    }

    private void Finish(string finalStatus, string finalError)
    {
        if (finished) return;
        finished = true;
        active = false;
        status = finalStatus;
        error = finalError;
        try
        {
            SnapshotReceiptV1 receipt = BuildReceipt();
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "result.json"), JsonUtility.ToJson(receipt, true), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(output, "done.txt"), status, new UTF8Encoding(false));
            if (!String.IsNullOrEmpty(error)) File.WriteAllText(Path.Combine(output, "fixture-error.txt"), error, new UTF8Encoding(false));
            Logger.LogInfo("room-snapshot fixture finished status=" + status);
        }
        catch (Exception writeError)
        {
            Logger.LogError("room-snapshot receipt write failed: " + writeError.ToString());
        }
        Application.Quit();
    }

    private static string Sha256File(string path)
    {
        try
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
            {
                byte[] hash = sha.ComputeHash(stream);
                StringBuilder text = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) text.Append(hash[i].ToString("X2", CultureInfo.InvariantCulture));
                return text.ToString();
            }
        }
        catch (Exception) { return null; }
    }

    private static string Sha256Text(string text)
    {
        using (SHA256 sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(new UTF8Encoding(false).GetBytes(text));
            StringBuilder builder = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++) builder.Append(hash[i].ToString("X2", CultureInfo.InvariantCulture));
            return builder.ToString();
        }
    }

    private static string Arg(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (String.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
        }
        return null;
    }

    private static int ArgInt(string name, int fallback)
    {
        int value;
        return Int32.TryParse(Arg(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out value) ? value : fallback;
    }

    private static float ArgFloat(string name, float fallback)
    {
        float value;
        return Single.TryParse(Arg(name), NumberStyles.Float, CultureInfo.InvariantCulture, out value) ? value : fallback;
    }
}
