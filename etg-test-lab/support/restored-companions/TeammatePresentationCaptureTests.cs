// Offline self-check for tests/TeammatePresentationCapture.cs.
//
// This file compiles with csc alone (System.dll + System.Core.dll, langversion 5), no Unity and no
// product assembly.  It builds a tiny fake world whose member names match the product members the
// capture reads by reflection, drives Tick/Note*/WriteReceipt and asserts:
//   * one sample row per second, maxSeconds and maxSamples bounds
//   * local and remote actor extraction (body clip/frame/flip/visibility, gun sprite/angle/state/
//     visibility/drawReady, charge progress)
//   * event counts, attribution labels and per-channel row/name caps
//   * the enemy channel: every field of a sampled replica row, the appear/disappear key
//     difference and its ledger, the per-sample enemy row cap, enemy VFX/sound attribution
//     (including an ancestor-chain tag and an unkeyed EtgmEnemy_ tag), and the enemy event caps
//   * the legacy document shape and values: every pre-existing sample/actor/body/gun/event/
//     counter/count/bounds field is asserted present and unchanged next to the additive fields
//   * string truncation and byte/row bookkeeping
//   * a throwing member is counted, never propagated
//   * WriteReceipt never throws (bad path, empty world, before Start)
//   * the produced document is syntactically valid JSON (parsed here) and carries the expected values
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

// ---- fake product surface (member names are the contract the capture reads) --------------------

public class GameManager
{
    public static GameManager Instance;
    public FakePlayer PrimaryPlayer;
}

public sealed class FakePlayer
{
    public FakeGun CurrentGun;
    public FakeAnimator spriteAnimator;
    public FakeSprite sprite;
    public FakeBody specRigidbody = new FakeBody();
    public FakeTransform transform = new FakeTransform();
    public int characterIdentity;
    public bool IsDodgeRolling;
}

public sealed class FakeTransform
{
    public FakeVector3 position;
    public FakeTransform parent;
}

public struct FakeVector3
{
    public float x;
    public float y;
    public float z;
    public FakeVector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
}

public struct FakeVector2
{
    public float x;
    public float y;
    public FakeVector2(float x, float y) { this.x = x; this.y = y; }
}

public sealed class FakeBody
{
    public FakeVector2 Velocity;
}

public sealed class FakeRenderer
{
    public bool enabled = true;
}

public sealed class FakeDefinition
{
    public string name;
    public FakeDefinition(string name) { this.name = name; }
}

public sealed class FakeCollection
{
    public string spriteCollectionName;
    public FakeDefinition[] spriteDefinitions;
    public FakeCollection(string name, params string[] definitions)
    {
        spriteCollectionName = name;
        spriteDefinitions = new FakeDefinition[definitions.Length];
        for (int i = 0; i < definitions.Length; i++)
            spriteDefinitions[i] = new FakeDefinition(definitions[i]);
    }
}

public sealed class FakeSprite
{
    public int spriteId;
    public bool FlipX;
    public FakeCollection collection;
    public FakeRenderer renderer = new FakeRenderer();
}

public sealed class FakeClip
{
    public string name;
    public FakeClip(string name) { this.name = name; }
}

public sealed class FakeGameObject
{
    public string name;
    public bool activeInHierarchy = true;
    public FakeGameObject(string name) { this.name = name; }
}

public sealed class FakeAnimator
{
    public FakeClip CurrentClip;
    public int CurrentFrame;
    public bool enabled = true;
    public FakeGameObject gameObject;
}

public sealed class FakeIntVector2
{
    public int x;
    public int y;
    public FakeIntVector2(int x, int y) { this.x = x; this.y = y; }
}

public sealed class FakeRoomArea
{
    public FakeIntVector2 basePosition;
}

public sealed class FakeRoom
{
    public FakeRoomArea area;
}

public sealed class FakeHealthHaver
{
    public float currentHealth = 100f;
    public float maximumHealth = 100f;
    public bool IsBoss;
    public bool IsDead;
    public bool IsVulnerable = true;
}

public sealed class FakeSpinBehavior
{
}

public sealed class FakeAttackBehaviorGroup
{
    public object CurrentBehavior;
}

public sealed class FakeBehaviorSpeculator
{
    public bool IsStunned;
    public FakeAttackBehaviorGroup AttackBehaviorGroup;
}

public sealed class FakeEnemyActor
{
    public FakeGameObject gameObject;
    public FakeTransform transform = new FakeTransform();
    public FakeSprite sprite;
    public FakeAnimator spriteAnimator;
    public FakeHealthHaver healthHaver;
    public FakeBehaviorSpeculator behaviorSpeculator;
    public FakeRoom ParentRoom;
    public string EnemyGuid = "";
    public string OverrideDisplayName = "";
    public int CurrentPhase;
    public bool IsGone;
    public FakeEnemyActor(string name) { gameObject = new FakeGameObject(name); }
}

public sealed class FakeEnemyState
{
    public FakeEnemyActor actor;
    public string guid = "";
    public int floor = 1;
    public bool hittable = true;
    public bool visible = true;
    public bool gone;
    public bool inactive;
    public int wireId;
    public int clipIndex;
    public int frameIndex;
    public bool flip;
    public float createdAt;
    public float lastPoseAt;
    public int poses;
}

public sealed class FakeModule
{
    public float LongestChargeTime;
    public FakeModule(float longest) { LongestChargeTime = longest; }
}

public sealed class FakeShootData
{
    public float chargeTime;
}

public sealed class FakeGun
{
    public int PickupObjectId;
    public float CurrentAngle;
    public bool IsFiring;
    public bool IsReloading;
    public bool IsCharging;
    public FakeSprite sprite;
    public FakeTransform transform = new FakeTransform();
    public FakeModule DefaultModule;
    private readonly Dictionary<FakeModule, FakeShootData> m_moduleData =
        new Dictionary<FakeModule, FakeShootData>();

    public void SetCharge(float chargeTime, float longest)
    {
        DefaultModule = new FakeModule(longest);
        FakeShootData data = new FakeShootData();
        data.chargeTime = chargeTime;
        m_moduleData[DefaultModule] = data;
    }
}

public sealed class FakePeer
{
    public int assignedSlot;
    public int charIdentity;
    public int floor;
    public bool hasPos;
    public bool hasIdentity;
    public float lastPacketTime;
    public FakeVector3 netPos;
    public FakeVector2 velocity;
    public int clipIndex;
    public int clipFrame;
    public bool flipX;
    public bool remoteBodyHidden;
    public bool remoteStealthed;
    public int remoteGunId = -1;
    public int remoteGunSprite;
    public int remoteGunAngle;
    public int remoteGunState;
    public int remotePhase;
}

public sealed class FakeThrowingPeer
{
    public int assignedSlot;
    public int charIdentity;
    public int floor;
    public bool hasPos;
    public bool hasIdentity;
    public float lastPacketTime;
    public FakeVector3 netPos;
    public FakeVector2 velocity;
    public int clipIndex;
    public int clipFrame;
    public bool flipX;
    public bool remoteBodyHidden;
    public bool remoteStealthed;
    public int remoteGunSprite;
    public int remoteGunAngle;
    public int remoteGunState;
    public int remotePhase;

    public int remoteGunId
    {
        get { throw new InvalidOperationException("remoteGunId-unreadable"); }
    }
}

public sealed class FakeGhostBody
{
    public object ghost;
    public FakeSprite sprite;
    public FakeAnimator animator;
}

public struct FakeGunVisual
{
    public object go;
    public object body;
    public FakeSprite sprite;
    public int gunId;
    public int spriteId;
    public int aimAngle;
    public int stateFlags;
    public bool drawReady;
    public bool mirrored;
}

public sealed class FakeGunResource
{
    public int spriteId;
    public FakeCollection collection;
}

public sealed class FakeCoopLife
{
    public bool downed;
}

public sealed class FakePlugin
{
    public bool IsClient;
    public int myFloor = 1;
    public int hostFloorCounter = 1;
    public bool localDowned;
    public readonly Dictionary<int, object> remotePlayers = new Dictionary<int, object>();
    public readonly Dictionary<int, FakeGameObject> ghosts = new Dictionary<int, FakeGameObject>();
    public readonly Dictionary<int, FakeGhostBody> ghostBodies = new Dictionary<int, FakeGhostBody>();
    public readonly Dictionary<int, FakeGunVisual> remoteGunVisuals = new Dictionary<int, FakeGunVisual>();
    public readonly Dictionary<int, FakeCoopLife> coopLives = new Dictionary<int, FakeCoopLife>();
    public readonly Dictionary<int, FakeEnemyState> enemyStates = new Dictionary<int, FakeEnemyState>();
    public readonly Dictionary<ushort, FakeGunResource> gunVisualResources =
        new Dictionary<ushort, FakeGunResource>();
}

// ---- self-check --------------------------------------------------------------------------------

public static class TeammatePresentationCaptureTests
{
    private static int failures;
    private static int cases;
    private static readonly List<string> tempDirectories = new List<string>();

    private static void Case(string name, Action body)
    {
        cases++;
        try
        {
            body();
            Console.WriteLine("PASS " + name);
        }
        catch (Exception e)
        {
            failures++;
            Console.WriteLine("FAIL " + name + " :: " + e.GetType().Name + ": " + e.Message);
        }
    }

    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    private static void Equal(double expected, double actual, string what)
    {
        if (Math.Abs(expected - actual) > 0.001d)
            throw new InvalidOperationException(what + " expected=" + expected.ToString("R", CultureInfo.InvariantCulture)
                + " actual=" + actual.ToString("R", CultureInfo.InvariantCulture));
    }

    private static string TempDirectory(string label)
    {
        string path = Path.Combine(Path.GetTempPath(), "etgm-teammate-capture-" + label + "-"
            + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        tempDirectories.Add(path);
        return path;
    }

    private sealed class World
    {
        public FakePlugin plugin;
        public TeammatePresentationCapture capture;
        public string directory;
    }

    private static World BuildWorld()
    {
        World world = new World();
        world.directory = TempDirectory("world");
        world.plugin = new FakePlugin();

        FakeCollection playerCollection = new FakeCollection("PlayerCollection",
            "player_body_000", "player_body_001", "player_body_002", "player_body_003",
            "player_body_004", "player_body_005", "player_body_006", "player_body_007");
        FakeCollection gunCollection = new FakeCollection("GunCollection",
            "gun_local_000", "gun_local_001", "gun_remote_000", "gun_remote_001",
            "gun_remote_002", "gun_remote_003");

        FakeSprite localBody = new FakeSprite();
        localBody.spriteId = 3;
        localBody.collection = playerCollection;
        localBody.FlipX = false;
        localBody.renderer.enabled = true;

        FakeSprite localGunSprite = new FakeSprite();
        localGunSprite.spriteId = 1;
        localGunSprite.collection = gunCollection;
        localGunSprite.renderer.enabled = true;

        FakeGun localGun = new FakeGun();
        localGun.PickupObjectId = 38;
        localGun.CurrentAngle = 42.5f;
        localGun.IsCharging = true;
        localGun.sprite = localGunSprite;
        localGun.SetCharge(1.0f, 2.0f);

        FakePlayer player = new FakePlayer();
        player.characterIdentity = 2;
        player.CurrentGun = localGun;
        player.sprite = localBody;
        player.spriteAnimator = new FakeAnimator();
        player.spriteAnimator.CurrentClip = new FakeClip("idle_forward");
        player.spriteAnimator.CurrentFrame = 2;
        player.spriteAnimator.gameObject = new FakeGameObject("PlayerSprite");
        player.specRigidbody.Velocity = new FakeVector2(0f, 0f);
        player.transform.position = new FakeVector3(10f, 20f, 0f);
        localGun.transform.parent = player.transform;
        GameManager.Instance = new GameManager();
        GameManager.Instance.PrimaryPlayer = player;

        FakePeer peer = new FakePeer();
        peer.assignedSlot = 1;
        peer.charIdentity = 3;
        peer.floor = 1;
        peer.hasPos = true;
        peer.hasIdentity = true;
        peer.lastPacketTime = 0f;
        peer.netPos = new FakeVector3(1.5f, 2.5f, 0f);
        peer.velocity = new FakeVector2(0.3f, 0.4f);
        peer.clipIndex = 7;
        peer.clipFrame = 4;
        peer.flipX = true;
        peer.remoteGunId = 38;
        peer.remoteGunSprite = 4;
        peer.remoteGunAngle = 32768;
        peer.remoteGunState = 1;
        peer.remotePhase = 1;
        world.plugin.remotePlayers[1] = peer;

        FakeGhostBody ghostBody = new FakeGhostBody();
        ghostBody.ghost = new FakeGameObject("EtgmGhost_slot1");
        ghostBody.sprite = new FakeSprite();
        ghostBody.sprite.spriteId = 7;
        ghostBody.sprite.collection = playerCollection;
        ghostBody.sprite.FlipX = true;
        ghostBody.sprite.renderer.enabled = true;
        ghostBody.animator = new FakeAnimator();
        ghostBody.animator.CurrentClip = new FakeClip("walk_right");
        ghostBody.animator.CurrentFrame = 4;
        ghostBody.animator.gameObject = new FakeGameObject("PlayerSprite");
        world.plugin.ghostBodies[1] = ghostBody;

        FakeGunVisual visual = new FakeGunVisual();
        visual.go = new FakeGameObject("EtgmRemoteGun_1");
        visual.body = ghostBody.ghost;
        visual.sprite = new FakeSprite();
        visual.sprite.spriteId = 4;
        visual.sprite.collection = gunCollection;
        visual.sprite.renderer.enabled = true;
        visual.gunId = 38;
        visual.spriteId = 4;
        visual.aimAngle = 32768;
        visual.stateFlags = 1;
        visual.drawReady = true;
        visual.mirrored = false;
        world.plugin.remoteGunVisuals[1] = visual;

        world.plugin.coopLives[1] = new FakeCoopLife();

        FakeGunResource resource = new FakeGunResource();
        resource.spriteId = 1;
        resource.collection = gunCollection;
        world.plugin.gunVisualResources[38] = resource;

        world.capture = new TeammatePresentationCapture();
        TeammatePresentationCaptureOptions options = new TeammatePresentationCaptureOptions();
        options.mode = "offline-selfcheck";
        options.role = "A";
        options.maxSeconds = 30;
        options.maxSamples = 30;
        options.sampleIntervalSeconds = 1f;
        world.capture.Start(options, world.plugin);
        return world;
    }

    // One fake enemy in the replica cache with every member the capture reads.  Keys also fix the
    // row order (entries are sorted by key), so tests can address rows positionally.
    private static FakeEnemyState AddEnemy(World world, int key, string actorName, float x, float y)
    {
        FakeEnemyActor actor = new FakeEnemyActor(actorName);
        actor.transform.position = new FakeVector3(x, y, 0f);
        actor.EnemyGuid = "guid-" + key.ToString(CultureInfo.InvariantCulture);
        actor.OverrideDisplayName = "Enemy " + key.ToString(CultureInfo.InvariantCulture);
        actor.CurrentPhase = 2;
        actor.healthHaver = new FakeHealthHaver();
        actor.healthHaver.currentHealth = 40f;
        actor.healthHaver.maximumHealth = 80f;
        actor.behaviorSpeculator = new FakeBehaviorSpeculator();
        actor.behaviorSpeculator.AttackBehaviorGroup = new FakeAttackBehaviorGroup();
        actor.behaviorSpeculator.AttackBehaviorGroup.CurrentBehavior = new FakeSpinBehavior();
        actor.ParentRoom = new FakeRoom();
        actor.ParentRoom.area = new FakeRoomArea();
        actor.ParentRoom.area.basePosition = new FakeIntVector2(12, 34);

        actor.sprite = new FakeSprite();
        actor.sprite.spriteId = 2;
        actor.sprite.collection = new FakeCollection("EnemyCollection",
            "enemy_body_000", "enemy_body_001", "enemy_body_002", "enemy_body_003");
        actor.sprite.FlipX = true;
        actor.sprite.renderer.enabled = true;

        actor.spriteAnimator = new FakeAnimator();
        actor.spriteAnimator.CurrentClip = new FakeClip("attack_charge");
        actor.spriteAnimator.CurrentFrame = 3;
        actor.spriteAnimator.enabled = false;
        actor.spriteAnimator.gameObject = new FakeGameObject(actorName);

        FakeEnemyState state = new FakeEnemyState();
        state.actor = actor;
        state.guid = "guid-" + key.ToString(CultureInfo.InvariantCulture);
        state.floor = 3;
        state.wireId = key;
        state.clipIndex = 5;
        state.frameIndex = 6;
        state.flip = true;
        state.createdAt = 0f;
        state.lastPoseAt = 1f;
        state.poses = 4;
        world.plugin.enemyStates[key] = state;
        return state;
    }

    private static void RequireKeys(Dictionary<string, object> parent, params string[] names)
    {
        for (int i = 0; i < names.Length; i++)
            if (!parent.ContainsKey(names[i]))
                throw new InvalidOperationException("missing key " + names[i]);
    }

    private static Dictionary<string, object> Receipt(World world)
    {
        TeammateCaptureWriteResult result = world.capture.WriteReceipt(world.directory);
        Require(result.success, "write failed: " + result.error);
        string path = Path.Combine(world.directory, "teammate-presentation.json");
        Require(File.Exists(path), "receipt file missing");
        string text = File.ReadAllText(path, new UTF8Encoding(false));
        object parsed = MiniJson.Parse(text);
        Dictionary<string, object> root = (Dictionary<string, object>)parsed;
        Require(Num(root["bytesWritten"]) == new FileInfo(path).Length, "bytesWritten mismatch");
        return root;
    }

    private static Dictionary<string, object> Obj(object value)
    {
        Dictionary<string, object> result = value as Dictionary<string, object>;
        if (result == null) throw new InvalidOperationException("not an object");
        return result;
    }

    private static List<object> Arr(object value)
    {
        List<object> result = value as List<object>;
        if (result == null) throw new InvalidOperationException("not an array");
        return result;
    }

    private static double Num(object value)
    {
        if (value is double) return (double)value;
        if (value is string) return double.Parse((string)value, CultureInfo.InvariantCulture);
        throw new InvalidOperationException("not a number: " + (value == null ? "null" : value.GetType().Name));
    }

    private static string Str(object value)
    {
        string result = value as string;
        if (result == null) throw new InvalidOperationException("not a string");
        return result;
    }

    private static bool Bool(object value)
    {
        if (value is bool) return (bool)value;
        throw new InvalidOperationException("not a bool");
    }

    private static Dictionary<string, object> Field(Dictionary<string, object> parent, string name)
    {
        object value;
        if (!parent.TryGetValue(name, out value)) throw new InvalidOperationException("missing key " + name);
        return Obj(value);
    }

    public static int Main()
    {
        try
        {
            Run();
        }
        finally
        {
            GameManager.Instance = null;
            for (int i = 0; i < tempDirectories.Count; i++)
            {
                try { Directory.Delete(tempDirectories[i], true); }
                catch (Exception) { }
            }
        }
        Console.WriteLine("TEAMMATE-PRESENTATION-OFFLINE cases=" + cases + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }

    private static void Run()
    {
        Case("sample cadence and maxSamples bound", delegate
        {
            World world = BuildWorld();
            TeammatePresentationCaptureOptions options = new TeammatePresentationCaptureOptions();
            options.maxSamples = 3;
            options.maxSeconds = 30;
            world.capture.Start(options, world.plugin);
            world.capture.Tick(0f);
            world.capture.Tick(0.5f);
            world.capture.Tick(1f);
            world.capture.Tick(2f);
            Require(world.capture.SampleCount == 3, "expected 3 samples, got " + world.capture.SampleCount);
            world.capture.Tick(3f);
            Require(world.capture.SampleCount == 3, "maxSamples did not stop sampling");
            Require(world.capture.Bounded, "bounded flag not set");
            Dictionary<string, object> root = Receipt(world);
            Require(Arr(root["samples"]).Count == 3, "receipt sample count");
            Require(Bool(Field(root, "bounds")["bounded"]), "receipt bounded flag");
        });

        Case("timestamps are relative to the capture start", delegate
        {
            World world = BuildWorld();
            TeammatePresentationCaptureOptions options = new TeammatePresentationCaptureOptions();
            options.maxSeconds = 1;
            world.capture.Start(options, world.plugin);
            world.capture.Tick(100f);
            world.capture.Tick(101f);
            world.capture.Tick(102f);
            Dictionary<string, object> root = Receipt(world);
            List<object> samples = Arr(root["samples"]);
            Require(samples.Count == 2, "expected 2 samples in the capture window");
            Require(Num(Obj(samples[0])["second"]) == 0, "first second is relative");
            Require(Num(Obj(samples[0])["at"]) == 0, "first at is relative");
            Require(Num(Obj(samples[1])["second"]) == 1, "second second is relative");
            Equal(2.0, Num(root["captureSeconds"]), "captureSeconds is the last tick relative to the start");
            Require(Bool(Field(root, "bounds")["bounded"]), "absolute time must not stop the window");
        });

        Case("maxSeconds stops sampling", delegate
        {
            World world = BuildWorld();
            TeammatePresentationCaptureOptions options = new TeammatePresentationCaptureOptions();
            options.maxSeconds = 1;
            options.maxSamples = 30;
            world.capture.Start(options, world.plugin);
            world.capture.Tick(0f);
            world.capture.Tick(1f);
            world.capture.Tick(2f);
            Require(world.capture.SampleCount == 2, "expected 2 samples, got " + world.capture.SampleCount);
            Require(world.capture.Bounded, "bounded flag not set");
        });

        Case("local and remote actor fields", delegate
        {
            World world = BuildWorld();
            world.capture.Tick(0f);
            Dictionary<string, object> root = Receipt(world);
            List<object> samples = Arr(root["samples"]);
            Require(samples.Count == 1, "one sample");
            Dictionary<string, object> sample = Obj(samples[0]);
            Require(Num(sample["second"]) == 0, "sample second");

            Dictionary<string, object> local = Field(sample, "local");
            Require(Str(local["role"]) == "local", "local role");
            Dictionary<string, object> localBody = Field(local, "body");
            Require(Str(localBody["clip"]) == "idle_forward", "local clip");
            Require(Num(localBody["frame"]) == 2, "local frame");
            Require(Str(localBody["sprite"]) == "player_body_003", "local body sprite name");
            Require(Bool(localBody["visible"]), "local body visible");
            Dictionary<string, object> localGun = Field(local, "gun");
            Require(Bool(localGun["present"]), "local gun present");
            Require(Num(localGun["gunId"]) == 38, "local gun id");
            Require(Num(localGun["angle"]) == 42.5, "local gun angle");
            Require(Str(localGun["sprite"]) == "gun_local_001", "local gun sprite name");
            Require(Str(localGun["collection"]) == "GunCollection", "local gun collection");
            Require(Bool(localGun["charging"]), "local gun charging");
            Equal(0.5, Num(localGun["chargeProgress"]), "local charge progress");
            Require(Bool(localGun["visible"]), "local gun visible");
            Require(Bool(localGun["inHand"]), "local gun in hand");

            List<object> remotes = Arr(sample["remotes"]);
            Require(remotes.Count == 1, "one remote");
            Dictionary<string, object> remote = Obj(remotes[0]);
            Require(Str(remote["role"]) == "remote", "remote role");
            Require(Num(remote["slot"]) == 1, "remote slot");
            Require(Num(remote["floor"]) == 1, "remote floor");
            Require(Bool(remote["hasPos"]), "remote hasPos");
            Equal(1.5, Num(remote["x"]), "remote x");
            Equal(2.5, Num(remote["y"]), "remote y");
            Equal(0.5, Num(remote["speed"]), "remote speed");
            Require(Bool(remote["walking"]), "remote walking");
            Require(Bool(remote["firing"]), "remote firing");
            Require(!Bool(remote["dodgeRolling"]), "remote dodge");
            Dictionary<string, object> remoteBody = Field(remote, "body");
            Require(Str(remoteBody["clip"]) == "walk_right", "remote clip");
            Require(Num(remoteBody["frame"]) == 4, "remote frame");
            Require(Bool(remoteBody["flipX"]), "remote flip");
            Require(Bool(remoteBody["visible"]), "remote body visible");
            Require(Str(remoteBody["sprite"]) == "player_body_007", "remote body sprite name");
            Require(Str(remoteBody["animator"]) == "PlayerSprite", "remote animator name");
            Require(Num(remoteBody["clipIndex"]) == 7, "remote raw clip index");
            Dictionary<string, object> remoteGun = Field(remote, "gun");
            Require(Bool(remoteGun["present"]), "remote gun present");
            Require(Num(remoteGun["gunId"]) == 38, "remote gun id");
            Require(Str(remoteGun["sprite"]) == "gun_remote_002", "remote gun sprite name");
            Equal(180.0027, Num(remoteGun["angle"]), "remote gun angle");
            Require(Num(remoteGun["stateFlags"]) == 1, "remote state flags");
            Require(Bool(remoteGun["firing"]), "remote gun firing");
            Require(Bool(remoteGun["drawReady"]), "remote gun drawReady");
            Require(Bool(remoteGun["visible"]), "remote gun visible");
            Require(!Bool(remoteGun["mirrored"]), "remote gun mirrored");
            Require(Bool(remoteGun["inHand"]), "remote gun in hand");
            Equal(-1.0, Num(remoteGun["chargeProgress"]), "remote charge progress is not on the wire");
        });

        Case("event counts and attribution", delegate
        {
            World world = BuildWorld();
            world.capture.Tick(0f);
            world.capture.NoteVfx("muzzle_flash_001", 1.6f, 2.4f, 0.2f);
            world.capture.NoteVfx("muzzle_flash_001", 1.6f, 2.4f, 0.3f, "EtgmRemoteGun_1");
            world.capture.NoteVfx("distant_effect", 50f, 50f, 0.4f);
            world.capture.NoteVfxPool("BlobulordTeleport", 1.6f, 2.4f, 0.5f);
            world.capture.NoteSound("Play_WPN_gun_shot_01", "Gun", 1.6f, 2.4f, 0.6f);
            world.capture.NoteSound("Play_UI_cooldown_ready_01", "EtgmGhost_slot1", 0f, 0f, 0.7f);
            Require(world.capture.VfxTotal == 3, "vfx total");
            Require(world.capture.VfxRemote == 2, "vfx remote");
            Require(world.capture.SoundTotal == 2, "sound total");
            Require(world.capture.SoundRemote == 2, "sound remote");
            Dictionary<string, object> root = Receipt(world);
            Dictionary<string, object> counters = Field(root, "counters");
            Require(Num(counters["vfxTotal"]) == 3, "receipt vfx total");
            Require(Num(counters["vfxRemote"]) == 2, "receipt vfx remote");
            Require(Num(counters["vfxPoolTotal"]) == 1, "receipt pool total");
            Require(Num(counters["vfxPoolRemote"]) == 1, "receipt pool remote");
            Require(Num(counters["soundTotal"]) == 2, "receipt sound total");
            Require(Num(counters["soundRemote"]) == 2, "receipt sound remote");
            Dictionary<string, object> events = Field(root, "events");
            List<object> vfx = Arr(events["vfx"]);
            Require(vfx.Count == 3, "vfx rows");
            Dictionary<string, object> first = Obj(vfx[0]);
            Require(Str(first["owner"]) == "remote-near", "near attribution");
            Dictionary<string, object> second = Obj(vfx[1]);
            Require(Str(second["owner"]) == "remote", "name attribution");
            Dictionary<string, object> third = Obj(vfx[2]);
            Require(Str(third["owner"]) == "other", "far attribution");
            List<object> pools = Arr(events["vfxPools"]);
            Require(pools.Count == 1, "pool rows");
            Require(Str(Obj(pools[0])["name"]) == "BlobulordTeleport", "pool name");
            List<object> sounds = Arr(events["sound"]);
            Require(sounds.Count == 2, "sound rows");
        });

        Case("event rows are bounded per channel", delegate
        {
            World world = BuildWorld();
            TeammatePresentationCaptureOptions options = new TeammatePresentationCaptureOptions();
            options.maxEventRowsPerChannel = 2;
            world.capture.Start(options, world.plugin);
            for (int i = 0; i < 5; i++) world.capture.NoteVfx("vfx_" + i, 0f, 0f, i);
            Dictionary<string, object> root = Receipt(world);
            Dictionary<string, object> counters = Field(root, "counters");
            Require(Num(counters["vfxTotal"]) == 5, "all calls counted");
            Require(Num(counters["vfxRows"]) == 2, "rows capped");
            Require(Num(counters["vfxRowsDropped"]) == 3, "dropped counted");
        });

        Case("name tables are bounded", delegate
        {
            World world = BuildWorld();
            TeammatePresentationCaptureOptions options = new TeammatePresentationCaptureOptions();
            options.maxPrefabNames = 2;
            options.maxEventRowsPerChannel = 0;
            world.capture.Start(options, world.plugin);
            world.capture.NoteVfx("a", 0f, 0f, 0f);
            world.capture.NoteVfx("b", 0f, 0f, 1f);
            world.capture.NoteVfx("c", 0f, 0f, 2f);
            world.capture.NoteVfx("c", 0f, 0f, 3f);
            Dictionary<string, object> root = Receipt(world);
            Dictionary<string, object> counters = Field(root, "counters");
            Require(Num(counters["vfxNamesDropped"]) == 2, "name overflow counted");
            Dictionary<string, object> counts = Field(root, "counts");
            Require(Arr(counts["vfxByPrefab"]).Count == 2, "two names kept");
        });

        Case("long strings are truncated", delegate
        {
            World world = BuildWorld();
            TeammatePresentationCaptureOptions options = new TeammatePresentationCaptureOptions();
            options.maxStringLength = 8;
            world.capture.Start(options, world.plugin);
            string longName = "prefab_name_that_is_much_longer_than_eight";
            world.capture.NoteVfx(longName, 0f, 0f, 0f);
            Dictionary<string, object> root = Receipt(world);
            List<object> rows = Arr(Field(root, "events")["vfx"]);
            string name = Str(Obj(rows[0])["name"]);
            Require(name.Length == 11, "truncated length=" + name.Length);
            Require(name.EndsWith("...", StringComparison.Ordinal), "truncation suffix");
            Require(Num(Field(root, "counters")["truncatedStrings"]) > 0, "truncation counted");
        });

        Case("a throwing member is counted and never propagated", delegate
        {
            World world = BuildWorld();
            FakeThrowingPeer bad = new FakeThrowingPeer();
            bad.assignedSlot = 2;
            bad.charIdentity = 4;
            bad.floor = 1;
            bad.hasPos = true;
            bad.hasIdentity = true;
            bad.lastPacketTime = 0f;
            bad.netPos = new FakeVector3(3f, 4f, 0f);
            bad.velocity = new FakeVector2(0f, 0f);
            bad.remoteGunSprite = 1;
            bad.remoteGunAngle = 100;
            bad.remoteGunState = 0;
            bad.remotePhase = 0;
            world.plugin.remotePlayers[2] = bad;
            world.capture.Tick(0f);
            Dictionary<string, object> root = Receipt(world);
            Dictionary<string, object> counters = Field(root, "counters");
            Require(Num(counters["readFailures"]) >= 1, "read failure counted");
            List<object> remotes = Arr(Obj(Arr(root["samples"])[0])["remotes"]);
            bool sawSlot2 = false;
            for (int i = 0; i < remotes.Count; i++)
            {
                Dictionary<string, object> row = Obj(remotes[i]);
                if (Num(row["slot"]) != 2) continue;
                sawSlot2 = true;
                Require(Num(Field(row, "gun")["gunId"]) == -1, "unreadable gun id is absent");
            }
            Require(sawSlot2, "throwing peer still produced a row");
        });

        Case("write failure returns a result instead of throwing", delegate
        {
            World world = BuildWorld();
            string file = Path.Combine(world.directory, "occupied");
            File.WriteAllText(file, "x");
            TeammateCaptureWriteResult result = world.capture.WriteReceipt(file);
            Require(!result.success, "expected failure");
            Require(result.error.Length > 0, "error text");
        });

        Case("write before Start produces an empty but valid receipt", delegate
        {
            TeammatePresentationCapture capture = new TeammatePresentationCapture();
            string directory = TempDirectory("empty");
            TeammateCaptureWriteResult result = capture.WriteReceipt(directory);
            Require(result.success, "empty receipt failed: " + result.error);
            Dictionary<string, object> root = (Dictionary<string, object>)MiniJson.Parse(
                File.ReadAllText(Path.Combine(directory, "teammate-presentation.json")));
            Require(Arr(root["samples"]).Count == 0, "no samples");
            Require(Num(Field(root, "counters")["ticks"]) == 0, "no ticks");
        });

        Case("events noted before the first Tick survive", delegate
        {
            TeammatePresentationCapture capture = new TeammatePresentationCapture();
            string directory = TempDirectory("before-tick");
            capture.NoteVfx("before_tick", 0f, 0f, 0f);
            capture.Tick(0f);
            TeammateCaptureWriteResult result = capture.WriteReceipt(directory);
            Require(result.success, "write failed");
            Dictionary<string, object> root = (Dictionary<string, object>)MiniJson.Parse(
                File.ReadAllText(Path.Combine(directory, "teammate-presentation.json")));
            Require(Num(Field(root, "counters")["vfxTotal"]) == 1, "pre-tick event lost");
        });

        Case("json escapes quotes and control characters", delegate
        {
            World world = BuildWorld();
            TeammatePresentationCapture capture = new TeammatePresentationCapture();
            TeammatePresentationCaptureOptions options = new TeammatePresentationCaptureOptions();
            options.role = "A\"\n\tB";
            capture.Start(options, world.plugin);
            capture.Tick(0f);
            string directory = TempDirectory("escape");
            TeammateCaptureWriteResult result = capture.WriteReceipt(directory);
            Require(result.success, "write failed");
            Dictionary<string, object> root = (Dictionary<string, object>)MiniJson.Parse(
                File.ReadAllText(Path.Combine(directory, "teammate-presentation.json")));
            Require(Str(root["role"]) == "A\"\n\tB", "role round trip");
        });

        Case("empty world stays valid", delegate
        {
            GameManager.Instance = null;
            FakePlugin plugin = new FakePlugin();
            TeammatePresentationCapture capture = new TeammatePresentationCapture();
            capture.Start(new TeammatePresentationCaptureOptions(), plugin);
            capture.Tick(0f);
            string directory = TempDirectory("null-world");
            TeammateCaptureWriteResult result = capture.WriteReceipt(directory);
            Require(result.success, "write failed: " + result.error);
            Dictionary<string, object> root = (Dictionary<string, object>)MiniJson.Parse(
                File.ReadAllText(Path.Combine(directory, "teammate-presentation.json")));
            Dictionary<string, object> local = Field(Obj(Arr(root["samples"])[0]), "local");
            Require(!Bool(local["present"]), "local absent");
            Require(!Bool(Field(local, "gun")["present"]), "local gun absent");
        });

        Case("byte cap stops adding event rows", delegate
        {
            World world = BuildWorld();
            TeammatePresentationCaptureOptions options = new TeammatePresentationCaptureOptions();
            options.maxBytes = 65536;
            options.maxEventRowsPerChannel = 4096;
            options.maxPrefabNames = 48;
            world.capture.Start(options, world.plugin);
            string prefix = new string('x', 90);
            for (int i = 0; i < 2000; i++)
                world.capture.NoteVfx(prefix + i, 0f, 0f, i * 0.001f);
            string directory = TempDirectory("bytes");
            TeammateCaptureWriteResult result = world.capture.WriteReceipt(directory);
            Require(result.success, "write failed: " + result.error);
            string path = Path.Combine(directory, "teammate-presentation.json");
            long bytes = new FileInfo(path).Length;
            Require(bytes < 65536, "file exceeds maxBytes: " + bytes);
            Dictionary<string, object> root = (Dictionary<string, object>)MiniJson.Parse(
                File.ReadAllText(path));
            Require(Num(Field(root, "bounds")["eventRowsOmittedByBytes"]) > 0, "byte cap not recorded");
            Require(Num(Field(root, "counters")["vfxTotal"]) == 2000, "all calls counted");
        });

        Case("remote gun fallback names come from the resource cache", delegate
        {
            World world = BuildWorld();
            world.plugin.remoteGunVisuals.Clear();
            world.capture.Tick(0f);
            Dictionary<string, object> root = Receipt(world);
            List<object> remotes = Arr(Obj(Arr(root["samples"])[0])["remotes"]);
            Dictionary<string, object> gun = Field(Obj(remotes[0]), "gun");
            Require(Str(gun["sprite"]) == "gun_remote_002", "resource fallback sprite");
            Require(Str(gun["collection"]) == "GunCollection", "resource fallback collection");
            Require(!Bool(gun["visible"]), "no drawn gun means not visible");
            Require(!Bool(gun["drawReady"]), "no visual means not drawReady");
        });

        Case("enemy channel fields", delegate
        {
            World world = BuildWorld();
            AddEnemy(world, 7, "EtgmEnemy_7", 11.5f, -4.25f);
            FakeEnemyState boss = AddEnemy(world, 9, "EtgmEnemy_9", 0f, 0f);
            boss.actor.healthHaver.IsBoss = true;
            world.capture.Tick(2f);
            Dictionary<string, object> root = Receipt(world);
            Dictionary<string, object> sample = Obj(Arr(root["samples"])[0]);
            List<object> enemies = Arr(sample["enemies"]);
            Require(enemies.Count == 2, "two enemy rows");
            Require(Num(sample["enemiesTotal"]) == 2, "enemiesTotal");
            Dictionary<string, object> first = Obj(enemies[0]);
            Require(Num(first["key"]) == 7, "enemy key");
            Require(Str(first["name"]) == "EtgmEnemy_7", "enemy name");
            Require(Bool(first["activeInHierarchy"]), "actor active in hierarchy");
            Require(Str(first["actorName"]) == "EtgmEnemy_7", "actor name");
            Require(Str(first["actorType"]) == "FakeEnemyActor", "actor type");
            Require(Str(first["guid"]) == "guid-7", "enemy guid");
            Require(Str(first["displayName"]) == "Enemy 7", "display name");
            Require(Num(first["floor"]) == 3, "enemy floor");
            Require(Num(first["wireId"]) == 7, "wire id");
            Require(Num(first["roomX"]) == 12 && Num(first["roomY"]) == 34, "room cell");
            Require(Bool(first["hasRoom"]), "has room");
            Equal(11.5, Num(first["x"]), "enemy x");
            Equal(-4.25, Num(first["y"]), "enemy y");
            Require(Bool(first["hasPos"]), "enemy hasPos");
            Require(Bool(first["appeared"]), "first sample appears");
            Dictionary<string, object> body = Field(first, "body");
            Require(Bool(body["present"]), "enemy body present");
            Require(Str(body["animator"]) == "EtgmEnemy_7", "enemy animator name");
            Require(Str(body["clip"]) == "attack_charge", "enemy clip");
            Require(Num(body["frame"]) == 3, "enemy frame");
            Require(Bool(body["flipX"]), "enemy flipX");
            Require(Bool(body["visible"]), "enemy renderer visible");
            Require(Num(body["spriteId"]) == 2, "enemy sprite id");
            Require(Str(body["sprite"]) == "enemy_body_002", "enemy sprite name");
            Require(Num(body["clipIndex"]) == 5, "raw clip index");
            Require(Num(body["clipFrame"]) == 6, "raw clip frame");
            Require(!Bool(body["enabled"]), "replica animator disabled");
            Require(Bool(body["activeInHierarchy"]), "animator active in hierarchy");
            Dictionary<string, object> combat = Field(first, "combat");
            Equal(40, Num(combat["health"]), "enemy health");
            Equal(80, Num(combat["maxHealth"]), "enemy max health");
            Require(!Bool(combat["boss"]), "small enemy is not boss");
            Require(!Bool(combat["dead"]), "enemy not dead");
            Require(Bool(combat["vulnerable"]), "enemy vulnerable");
            Require(Bool(combat["targetable"]), "enemy targetable");
            Require(!Bool(combat["gone"]), "enemy not gone");
            Require(Bool(combat["hittable"]), "enemy hittable");
            Require(Bool(combat["stateVisible"]), "enemy state visible");
            Require(!Bool(combat["inactive"]), "enemy not inactive");
            Dictionary<string, object> behavior = Field(first, "behavior");
            Require(Num(behavior["phase"]) == 2, "enemy current phase");
            Require(Str(behavior["name"]) == "FakeSpinBehavior", "enemy behavior name");
            Require(!Bool(behavior["stunned"]), "enemy not stunned");
            Equal(2.0, Num(first["age"]), "enemy age");
            Require(Num(first["poses"]) == 4, "enemy pose count");
            Equal(1.0, Num(first["lastPose"]), "seconds since last pose");
            Dictionary<string, object> second = Obj(enemies[1]);
            Require(Num(second["key"]) == 9, "second enemy key");
            Require(Bool(Field(second, "combat")["boss"]), "boss flag");
            Dictionary<string, object> counters = Field(root, "counters");
            Require(Num(counters["enemySamples"]) == 2, "enemySamples");
            Require(Num(counters["enemyActorsPeak"]) == 2, "enemyActorsPeak");
            Require(Num(counters["enemiesAppeared"]) == 2, "both enemies appeared");
            Require(Num(counters["enemiesDisappeared"]) == 0, "none disappeared");
        });

        Case("a full channel truncates only itself (#237)", delegate
        {
            World world = BuildWorld();
            TeammatePresentationCaptureOptions options = new TeammatePresentationCaptureOptions();
            options.maxBytes = 1000000;
            options.maxEventRowsPerChannel = 4096;
            options.maxPrefabNames = 256;
            world.capture.Start(options, world.plugin);
            string prefix = new string('v', 90);
            for (int i = 0; i < 5000; i++)
                world.capture.NoteVfx(prefix + i, 0f, 0f, i * 0.001f);
            for (int i = 0; i < 100; i++)
                world.capture.NoteSound("Play_WPN_kept_" + i, "EtgmGhost_slot1", 1.6f, 2.4f,
                    i * 0.01f);
            Dictionary<string, object> root = Receipt(world);
            Dictionary<string, object> channels = Field(Field(root, "bounds"), "channels");
            Dictionary<string, object> vfx = Field(channels, "vfx");
            Dictionary<string, object> sound = Field(channels, "sound");
            Require((long)Num(vfx["omittedByBytes"]) > 0, "vfx must report its own byte omission");
            Require((long)Num(vfx["rows"]) < 4096, "vfx rows must be truncated by its quota");
            Require((long)Num(sound["rows"]) == 100, "sound rows are not crowded out by vfx");
            Require((long)Num(sound["omittedByBytes"]) == 0, "sound channel still has room");
        });

        Case("delta samples keep field definitions and omit unchanged values (#237)", delegate
        {
            World world = BuildWorld();
            TeammatePresentationCaptureOptions options = new TeammatePresentationCaptureOptions();
            options.maxSeconds = 3;
            options.maxSamples = 3;
            world.capture.Start(options, world.plugin);
            AddEnemy(world, 7, "EtgmEnemy_7", 11.5f, -4.25f);
            world.capture.Tick(0f);
            world.capture.Tick(1f);
            Dictionary<string, object> root = Receipt(world);
            Require(Num(root["schema"]) == 2, "schema 2 marks the delta encoding");
            Dictionary<string, object> encoding = Field(root, "sampleEncoding");
            Require(Num(encoding["version"]) == 2, "sampleEncoding.version");
            Dictionary<string, object> fields = Field(encoding, "fields");
            Require(Arr(fields["actor"]).Count == 18, "all actor fields are declared");
            Require(Arr(fields["actorBody"]).Count == 10, "all actor body fields are declared");
            Require(Arr(fields["actorGun"]).Count == 17, "all actor gun fields are declared");
            Require(Arr(fields["enemy"]).Count == 20, "all enemy fields are declared");
            Require(Arr(fields["enemyBody"]).Count == 12, "all enemy body fields are declared");
            Require(Arr(fields["combat"]).Count == 10, "all combat fields are declared");
            Require(Arr(fields["behavior"]).Count == 3, "all behavior fields are declared");
            List<object> samples = Arr(root["samples"]);
            Require(samples.Count == 2, "two samples");
            Dictionary<string, object> second = Obj(samples[1]);
            Dictionary<string, object> local = Field(second, "local");
            Require(Bool(local["unchanged"]), "an unchanged local actor is a marker");
            Require(!local.ContainsKey("body") && !local.ContainsKey("gun"),
                "unchanged actor groups are omitted");
            Dictionary<string, object> remote = Obj(Arr(second["remotes"])[0]);
            Require(Num(remote["staleSeconds"]) == 1, "only the changed remote field is written");
            Require(!remote.ContainsKey("body") && !remote.ContainsKey("gun"),
                "unchanged remote groups are omitted");
            Dictionary<string, object> enemy = Obj(Arr(second["enemies"])[0]);
            Require(Num(enemy["key"]) == 7, "enemy rows are aligned by key");
            Require(Num(enemy["age"]) == 1, "changed enemy age is written");
            Require(!enemy.ContainsKey("body") && !enemy.ContainsKey("combat")
                && !enemy.ContainsKey("behavior"), "unchanged enemy groups are omitted");
        });

        Case("remote audio emitters and live positions are attributed to remote (#237)", delegate
        {
            World world = BuildWorld();
            world.capture.Tick(0f);
            // The receiver's relayed-audio emitter replays the HOST's enemy/companion events; it is
            // a relayed source, not the remote teammate's own gun.
            world.capture.NoteSound("Play_ENM_relayed_01", "EtgmAudio_2_4", 100f, 100f, 0.5f,
                "EtgmAudio_2_4");
            // An emitter that could not be resolved has no position and must not be distance-matched
            // against the world origin (0,0) as if it were an event near the actors.
            world.capture.NoteSound("Play_AMB_far_01", "", 0f, 0f, 0.6f);
            // The live remote position is refreshed on Tick, not only at the 1 Hz sample boundary.
            world.capture.NoteVfx("VFX_near_remote", 1.7f, 2.6f, 0.7f);
            // The wiring now returns the local player root itself (not only "local:gun").
            world.capture.NoteVfx("VFX_local_body", 50f, 50f, 0.8f, "local");
            Dictionary<string, object> root = Receipt(world);
            List<object> sounds = Arr(Field(root, "events")["sound"]);
            Require(Str(Obj(sounds[0])["owner"]) == "relayed", "EtgmAudio_ emitter is relayed, not a teammate");
            Require(Str(Obj(sounds[1])["owner"]) == "other", "positionless sound is not near");
            Require(Str(Obj(Arr(Field(root, "events")["vfx"])[0])["owner"]) == "remote-near",
                "live remote position still drives the distance hint");
            Require(Str(Obj(Arr(Field(root, "events")["vfx"])[1])["owner"]) == "local",
                "a local player-root tag is labelled local");
        });

        Case("budget partition keeps 210 samples and 1000 events inside 4 MB (#237)", delegate
        {
            World world = BuildWorld();
            TeammatePresentationCaptureOptions options = new TeammatePresentationCaptureOptions();
            options.mode = "budget-selfcheck";
            options.maxSeconds = 210;
            options.maxSamples = 210;
            options.maxBytes = 4000000;
            options.maxEventRowsPerChannel = 4096;
            options.maxEnemyEventRowsPerChannel = 4096;
            options.maxEnemyLifecycleRows = 4096;
            world.capture.Start(options, world.plugin);
            List<FakeEnemyState> enemies = new List<FakeEnemyState>();
            for (int i = 0; i < 59; i++)
                enemies.Add(AddEnemy(world, 100 + i, "EtgmEnemy_" + (100 + i), i * 0.5f, -i * 0.5f));
            for (int second = 0; second < 210; second++)
            {
                // Move and animate the synthetic enemies so the delta rows really differ from the
                // previous sample; an unchanged world would trivially fit and prove nothing.
                for (int i = 0; i < enemies.Count; i++)
                {
                    FakeEnemyState state = enemies[i];
                    state.actor.transform.position = new FakeVector3(
                        i * 0.5f + second * 0.125f, -i * 0.5f + second * 0.0625f, 0f);
                    state.actor.spriteAnimator.CurrentFrame = (second + i) % 8;
                    state.actor.spriteAnimator.CurrentClip = new FakeClip(
                        (second + i) % 2 == 0 ? "attack_charge" : "attack_recover");
                    state.actor.healthHaver.currentHealth = 100f - (second % 10);
                    state.lastPoseAt = second;
                }
                world.capture.Tick(second);
                for (int i = 0; i < 6; i++)
                    world.capture.NoteSound("Play_WPN_budget_shot_0" + (i % 2), "EtgmGhost_slot1",
                        1.6f, 2.4f);
                for (int i = 0; i < 2; i++)
                    world.capture.NoteVfx("VFX_Budget_Muzzle_" + (i % 2), 1.6f, 2.4f, second);
            }
            TeammateCaptureWriteResult result = world.capture.WriteReceipt(world.directory);
            Require(result.success, "write failed: " + result.error);
            string path = Path.Combine(world.directory, "teammate-presentation.json");
            long bytes = new FileInfo(path).Length;
            Dictionary<string, object> root = (Dictionary<string, object>)MiniJson.Parse(
                File.ReadAllText(path, new UTF8Encoding(false)));
            Require(bytes < 4000000, "file exceeds maxBytes: " + bytes);
            Require(Num(root["schema"]) == 2, "schema is the delta version");
            Require(Num(Field(root, "sampleEncoding")["version"]) == 2, "sampleEncoding version");
            Require(Arr(root["samples"]).Count == 210, "all 210 samples landed");
            Dictionary<string, object> bounds = Field(root, "bounds");
            Require(Num(bounds["samplesOmittedByBytes"]) == 0, "no sample was omitted by bytes");
            Dictionary<string, object> channels = Field(bounds, "channels");
            Dictionary<string, object> soundChannel = Field(channels, "sound");
            long soundRows = (long)Num(soundChannel["rows"]);
            Require(soundRows >= 1000, "fewer than 1000 sound rows: " + soundRows);
            Require((long)Num(soundChannel["usedBytes"]) <= (long)Num(soundChannel["budgetBytes"]),
                "sound exceeded its own budget");
            long vfxRows = (long)Num(Field(channels, "vfx")["rows"]);
            Require(vfxRows >= 400, "fewer than 400 vfx rows: " + vfxRows);
            Require((long)Num(Field(channels, "samples")["usedBytes"]) <=
                (long)Num(Field(channels, "samples")["budgetBytes"]), "samples exceeded its own budget");
            Console.WriteLine("BUDGET bytes=" + bytes + " samples=" + Arr(root["samples"]).Count
                + " soundRows=" + soundRows + " vfxRows=" + vfxRows);
            string[] channelNames = new string[] { "samples", "vfx", "vfxPools", "sound", "enemyVfx",
                "enemyVfxPools", "enemySound", "enemyLifecycle" };
            for (int i = 0; i < channelNames.Length; i++)
            {
                Dictionary<string, object> channel = Field(channels, channelNames[i]);
                double used = Num(channel["usedBytes"]);
                double budget = Num(channel["budgetBytes"]);
                Require(Bool(channel["withinBudget"]), channelNames[i] + " exceeded its budget");
                Console.WriteLine("BUDGET channel=" + channelNames[i] + " used=" + used
                    + " budget=" + budget + " pct=" + (budget > 0 ? (100.0 * used / budget) : 0)
                    + " rows=" + Num(channel["rows"]) + " omittedByBytes=" + Num(channel["omittedByBytes"]));
            }
            double eventUsed = 0;
            for (int i = 1; i < channelNames.Length; i++)
                eventUsed += Num(Field(channels, channelNames[i])["usedBytes"]);
            double eventBudget = Num(bounds["eventBudgetBytes"]);
            double sampleUsed = Num(Field(channels, "samples")["usedBytes"]);
            double sampleBudget = Num(Field(channels, "samples")["budgetBytes"]);
            Console.WriteLine("BUDGET aggregate samples=" + sampleUsed + "/" + sampleBudget
                + " pct=" + (100.0 * sampleUsed / sampleBudget) + " events=" + eventUsed + "/"
                + eventBudget + " pct=" + (100.0 * eventUsed / eventBudget)
                + " document=" + (100.0 * bytes / 4000000.0));
        });

        Case("enemy lifecycle appearance and disappearance", delegate
        {
            World world = BuildWorld();
            AddEnemy(world, 1, "EtgmEnemy_1", 0f, 0f);
            world.capture.Tick(0f);
            AddEnemy(world, 2, "EtgmEnemy_2", 1f, 0f);
            world.capture.Tick(1f);
            world.plugin.enemyStates.Remove(1);
            world.capture.Tick(2f);
            Dictionary<string, object> root = Receipt(world);
            Dictionary<string, object> counters = Field(root, "counters");
            Require(Num(counters["enemiesAppeared"]) == 2, "two appearances");
            Require(Num(counters["enemiesDisappeared"]) == 1, "one disappearance");
            List<object> samples = Arr(root["samples"]);
            Require(samples.Count == 3, "three samples");
            Require(Arr(Obj(samples[0])["enemies"]).Count == 1, "sample 0 has one enemy");
            Require(Arr(Obj(samples[1])["enemies"]).Count == 2, "sample 1 has two enemies");
            Require(Arr(Obj(samples[2])["enemies"]).Count == 1, "sample 2 has one enemy");
            List<object> secondRow = Arr(Obj(samples[1])["enemies"]);
            Require(!Bool(Obj(secondRow[0])["appeared"]), "old key is not new");
            Require(Bool(Obj(secondRow[1])["appeared"]), "new key is flagged");
            Require(Bool(Obj(secondRow[1])["added"]), "a key absent from the previous sample is marked added");
            List<object> removed = Arr(Obj(samples[2])["removed"]);
            Require(removed.Count == 1 && Num(removed[0]) == 1, "a disappeared key is listed in removed");
            List<object> lifecycle = Arr(root["enemyLifecycle"]);
            Require(lifecycle.Count == 3, "lifecycle entries, got " + lifecycle.Count);
            Dictionary<string, object> appear1 = Obj(lifecycle[0]);
            Require(Str(appear1["event"]) == "appear" && Num(appear1["key"]) == 1
                && Num(appear1["second"]) == 0, "appear 1 at second 0");
            Dictionary<string, object> appear2 = Obj(lifecycle[1]);
            Require(Str(appear2["event"]) == "appear" && Num(appear2["key"]) == 2
                && Num(appear2["second"]) == 1, "appear 2 at second 1");
            Dictionary<string, object> disappear1 = Obj(lifecycle[2]);
            Require(Str(disappear1["event"]) == "disappear" && Num(disappear1["key"]) == 1
                && Num(disappear1["second"]) == 2, "disappear 1 at second 2");
            Require(Str(disappear1["name"]) == "EtgmEnemy_1", "lifecycle name");
            Equal(2.0, Num(disappear1["at"]), "disappear seconds");
        });

        Case("enemy rows are bounded per sample", delegate
        {
            World world = BuildWorld();
            TeammatePresentationCaptureOptions options = new TeammatePresentationCaptureOptions();
            options.maxEnemiesPerSample = 2;
            world.capture.Start(options, world.plugin);
            for (int i = 1; i <= 4; i++) AddEnemy(world, i, "EtgmEnemy_" + i, i, 0f);
            world.capture.Tick(0f);
            Dictionary<string, object> root = Receipt(world);
            Dictionary<string, object> sample = Obj(Arr(root["samples"])[0]);
            Require(Arr(sample["enemies"]).Count == 2, "stored enemy rows capped");
            Require(Num(sample["enemiesTotal"]) == 4, "tracked total recorded");
            Dictionary<string, object> counters = Field(root, "counters");
            Require(Num(counters["enemyRowsDropped"]) == 2, "dropped rows counted");
            Require(Num(counters["enemySamples"]) == 2, "enemySamples counts stored rows");
            Require(Num(counters["enemyActorsPeak"]) == 4, "peak is the tracked count");
            Require(Num(counters["enemiesAppeared"]) == 4, "lifecycle uses every tracked key");
        });

        Case("enemy events are attributed to the enemy", delegate
        {
            World world = BuildWorld();
            world.capture.Tick(0f);
            world.capture.NoteVfx("enemy_muzzle", 10f, 20f, 0.2f, "EtgmEnemy_7");
            world.capture.NoteVfx("enemy_charge", 10f, 20f, 0.3f, "BulletManHand(Clone)<-EtgmEnemy_9");
            world.capture.NoteVfx("enemy_odd", 10f, 20f, 0.4f, "EtgmEnemy_");
            world.capture.NoteVfxPool("EnemyPool", 10f, 20f, 0.5f, "EtgmEnemy_7");
            world.capture.NoteSound("Play_enemy_shot", "EtgmEnemy_7", 10f, 20f, 0.6f, "EtgmEnemy_7");
            Dictionary<string, object> root = Receipt(world);
            Dictionary<string, object> counters = Field(root, "counters");
            Require(Num(counters["enemyVfxTotal"]) == 3, "enemy vfx total");
            Require(Num(counters["enemyVfxPoolTotal"]) == 1, "enemy pool total");
            Require(Num(counters["enemySoundTotal"]) == 1, "enemy sound total");
            Require(Num(counters["enemyUnkeyedEvents"]) == 1, "prefix without digits still counted");
            Require(Num(counters["vfxTotal"]) == 3, "owner vfx total unchanged");
            Require(Num(counters["vfxPoolTotal"]) == 1, "owner pool total unchanged");
            Require(Num(counters["soundTotal"]) == 1, "owner sound total unchanged");
            Dictionary<string, object> counts = Field(root, "counts");
            Require(Arr(counts["enemyVfxByPrefab"]).Count == 3, "three enemy vfx names");
            Dictionary<string, object> events = Field(root, "events");
            List<object> enemyVfx = Arr(events["enemyVfx"]);
            Require(enemyVfx.Count == 3, "enemy vfx rows");
            Require(Num(Obj(enemyVfx[0])["enemy"]) == 7, "row attributed to 7");
            Require(Num(Obj(enemyVfx[1])["enemy"]) == 9, "ancestor chain attributed to 9");
            Require(Num(Obj(enemyVfx[2])["enemy"]) == -1, "unkeyed tag uses -1");
            List<object> vfxRows = Arr(events["vfx"]);
            Require(vfxRows.Count == 3, "legacy vfx rows unchanged");
            Require(Str(Obj(vfxRows[0])["owner"]) == "local-near", "owner label unchanged");
            Require(Num(Obj(vfxRows[0])["enemy"]) == 7, "legacy row carries enemy");
            Require(Arr(events["enemyVfxPools"]).Count == 1, "enemy pool rows");
            Require(Arr(events["enemySound"]).Count == 1, "enemy sound rows");
            List<object> enemyKeys = Arr(counts["enemyEventsByKey"]);
            Require(enemyKeys.Count == 2, "two keyed enemies");
            Dictionary<string, object> key7 = Obj(enemyKeys[0]);
            Require(Num(key7["enemy"]) == 7 && Num(key7["vfx"]) == 1 && Num(key7["vfxPools"]) == 1
                && Num(key7["sound"]) == 1 && Num(key7["total"]) == 3, "key 7 event counts");
            Dictionary<string, object> key9 = Obj(enemyKeys[1]);
            Require(Num(key9["enemy"]) == 9 && Num(key9["vfx"]) == 1
                && Num(key9["total"]) == 1, "key 9 event counts");
            List<object> soundNames = Arr(counts["enemySoundByEvent"]);
            Require(soundNames.Count == 1 && Str(Obj(soundNames[0])["name"]) == "Play_enemy_shot",
                "enemy sound name table");
        });

        Case("enemy event rows are bounded", delegate
        {
            World world = BuildWorld();
            TeammatePresentationCaptureOptions options = new TeammatePresentationCaptureOptions();
            options.maxEnemyEventRowsPerChannel = 1;
            world.capture.Start(options, world.plugin);
            for (int i = 0; i < 3; i++)
                world.capture.NoteVfx("enemy_vfx_" + i, 0f, 0f, i, "EtgmEnemy_1");
            world.capture.NoteSound("enemy_sound_a", "x", 0f, 0f, 0.1f, "EtgmEnemy_1");
            world.capture.NoteSound("enemy_sound_b", "x", 0f, 0f, 0.2f, "EtgmEnemy_1");
            Dictionary<string, object> root = Receipt(world);
            Dictionary<string, object> counters = Field(root, "counters");
            Require(Num(counters["enemyVfxTotal"]) == 3, "all enemy vfx counted");
            Require(Num(counters["enemyVfxRows"]) == 1, "enemy vfx rows capped");
            Require(Num(counters["enemyVfxRowsDropped"]) == 2, "enemy vfx drops counted");
            Require(Num(counters["enemySoundTotal"]) == 2, "all enemy sound counted");
            Require(Num(counters["enemySoundRows"]) == 1, "enemy sound rows capped");
            Require(Num(counters["enemySoundRowsDropped"]) == 1, "enemy sound drops counted");
            Require(Arr(Field(root, "events")["enemyVfx"]).Count == 1, "one stored enemy vfx row");
        });

        Case("enemy name and key tables are bounded", delegate
        {
            World world = BuildWorld();
            TeammatePresentationCaptureOptions options = new TeammatePresentationCaptureOptions();
            options.maxEnemyNames = 1;
            options.maxEnemyAttributionKeys = 1;
            world.capture.Start(options, world.plugin);
            world.capture.NoteVfx("enemy_a", 0f, 0f, 0.1f, "EtgmEnemy_1");
            world.capture.NoteVfx("enemy_b", 0f, 0f, 0.2f, "EtgmEnemy_1");
            world.capture.NoteVfx("enemy_c", 0f, 0f, 0.3f, "EtgmEnemy_2");
            world.capture.NoteSound("enemy_s", "x", 0f, 0f, 0.4f, "EtgmEnemy_2");
            Dictionary<string, object> root = Receipt(world);
            Dictionary<string, object> counters = Field(root, "counters");
            Require(Num(counters["enemyVfxTotal"]) == 3, "every enemy vfx counted");
            Require(Num(counters["enemySoundTotal"]) == 1, "every enemy sound counted");
            Require(Num(counters["enemyVfxNamesDropped"]) == 2, "enemy vfx name overflow counted");
            Require(Num(counters["enemyAttributionKeysDropped"]) == 2,
                "events whose enemy key was not admitted are counted");
            Dictionary<string, object> counts = Field(root, "counts");
            Require(Arr(counts["enemyVfxByPrefab"]).Count == 1, "one enemy vfx name kept");
            Require(Arr(counts["enemyEventsByKey"]).Count == 1, "one enemy key kept");
        });

        Case("legacy fields are unchanged (regression)", delegate
        {
            World world = BuildWorld();
            world.capture.Tick(0f);
            world.capture.NoteVfx("muzzle_flash_001", 1.6f, 2.4f, 0.2f);
            world.capture.NoteVfx("muzzle_flash_001", 1.6f, 2.4f, 0.3f, "EtgmRemoteGun_1");
            world.capture.NoteVfx("distant_effect", 50f, 50f, 0.4f);
            world.capture.NoteVfxPool("BlobulordTeleport", 1.6f, 2.4f, 0.5f);
            world.capture.NoteSound("Play_WPN_gun_shot_01", "Gun", 1.6f, 2.4f, 0.6f);
            world.capture.NoteSound("Play_UI_cooldown_ready_01", "EtgmGhost_slot1", 0f, 0f, 0.7f);
            Dictionary<string, object> root = Receipt(world);
            RequireKeys(root, "schema", "kind", "mode", "role", "note", "startedUtc", "completedUtc",
                "captureSeconds", "autoStarted", "attribution", "counters", "samples", "events",
                "counts", "bounds", "uncovered");
            List<object> samples = Arr(root["samples"]);
            Require(samples.Count == 1, "one sample");
            Dictionary<string, object> sample = Obj(samples[0]);
            RequireKeys(sample, "second", "at", "frame", "local", "remotes");
            Dictionary<string, object> local = Field(sample, "local");
            RequireKeys(local, "role", "slot", "key", "present", "character", "floor", "x", "y",
                "hasPos", "staleSeconds", "speed", "hasSpeed", "downed", "bodyHidden", "stealthed",
                "firing", "walking", "dodgeRolling", "body", "gun");
            RequireKeys(Field(local, "body"), "present", "animator", "clip", "frame", "flipX",
                "visible", "spriteId", "sprite", "clipIndex", "clipFrame");
            RequireKeys(Field(local, "gun"), "present", "gunId", "spriteId", "sprite", "collection",
                "angle", "angleRaw", "stateFlags", "phase", "firing", "charging", "reloading",
                "chargeProgress", "visible", "drawReady", "mirrored", "inHand");
            Dictionary<string, object> remote = Obj(Arr(sample["remotes"])[0]);
            RequireKeys(remote, "role", "slot", "key", "present", "character", "floor", "x", "y",
                "hasPos", "staleSeconds", "speed", "hasSpeed", "downed", "bodyHidden", "stealthed",
                "firing", "walking", "dodgeRolling", "body", "gun");
            RequireKeys(Field(remote, "body"), "present", "animator", "clip", "frame", "flipX",
                "visible", "spriteId", "sprite", "clipIndex", "clipFrame");
            RequireKeys(Field(remote, "gun"), "present", "gunId", "spriteId", "sprite", "collection",
                "angle", "angleRaw", "stateFlags", "phase", "firing", "charging", "reloading",
                "chargeProgress", "visible", "drawReady", "mirrored", "inHand");
            Require(Str(Field(local, "body")["clip"]) == "idle_forward", "local clip unchanged");
            Require(Str(Field(local, "body")["sprite"]) == "player_body_003", "local body sprite unchanged");
            Require(Num(Field(local, "gun")["gunId"]) == 38, "local gun id unchanged");
            Equal(42.5, Num(Field(local, "gun")["angle"]), "local gun angle unchanged");
            Require(Str(Field(local, "gun")["sprite"]) == "gun_local_001", "local gun sprite unchanged");
            Equal(0.5, Num(Field(local, "gun")["chargeProgress"]), "local charge progress unchanged");
            Require(Str(Field(remote, "body")["clip"]) == "walk_right", "remote clip unchanged");
            Require(Str(Field(remote, "body")["animator"]) == "PlayerSprite", "remote animator unchanged");
            Require(Str(Field(remote, "gun")["sprite"]) == "gun_remote_002", "remote gun sprite unchanged");
            Equal(180.0027, Num(Field(remote, "gun")["angle"]), "remote gun angle unchanged");
            Dictionary<string, object> events = Field(root, "events");
            List<object> vfx = Arr(events["vfx"]);
            Require(vfx.Count == 3, "legacy vfx rows unchanged");
            Require(Str(Obj(vfx[0])["owner"]) == "remote-near", "near label unchanged");
            Require(Str(Obj(vfx[1])["owner"]) == "remote", "name label unchanged");
            Require(Str(Obj(vfx[2])["owner"]) == "other", "far label unchanged");
            Require(Str(Obj(Arr(events["vfxPools"])[0])["name"]) == "BlobulordTeleport", "pool name unchanged");
            Require(Arr(events["sound"]).Count == 2, "sound rows unchanged");
            Dictionary<string, object> counters = Field(root, "counters");
            RequireKeys(counters, "ticks", "samples", "ticksAfterStop", "exceptions", "readFailures",
                "reflectionMisses", "truncatedStrings", "invalidNumbers", "vfxTotal", "vfxRemote",
                "vfxRows", "vfxRowsDropped", "vfxNamesDropped", "vfxPoolTotal", "vfxPoolRemote",
                "vfxPoolRows", "vfxPoolRowsDropped", "vfxPoolNamesDropped", "soundTotal",
                "soundRemote", "soundRows", "soundRowsDropped", "soundNamesDropped");
            Require(Num(counters["ticks"]) == 1, "tick count unchanged");
            Require(Num(counters["samples"]) == 1, "sample counter unchanged");
            Require(Num(counters["vfxTotal"]) == 3, "vfx total unchanged");
            Require(Num(counters["vfxRemote"]) == 2, "vfx remote unchanged");
            Require(Num(counters["vfxPoolTotal"]) == 1, "pool total unchanged");
            Require(Num(counters["soundTotal"]) == 2, "sound total unchanged");
            Require(Num(counters["soundRemote"]) == 2, "sound remote unchanged");
            Dictionary<string, object> counts = Field(root, "counts");
            RequireKeys(counts, "vfxByPrefab", "vfxPoolsByPrefab", "soundByEvent", "byOwner");
            Require(Arr(counts["vfxByPrefab"]).Count == 2, "vfx name table unchanged");
            List<object> byOwner = Arr(counts["byOwner"]);
            Require(byOwner.Count == 3, "owner table unchanged");
            Require(Str(Obj(byOwner[0])["name"]) == "other" && Num(Obj(byOwner[0])["count"]) == 1,
                "other owner count unchanged");
            Require(Str(Obj(byOwner[1])["name"]) == "remote" && Num(Obj(byOwner[1])["count"]) == 2,
                "remote owner count unchanged");
            Require(Str(Obj(byOwner[2])["name"]) == "remote-near" && Num(Obj(byOwner[2])["count"]) == 3,
                "remote-near owner count unchanged");
            Dictionary<string, object> bounds = Field(root, "bounds");
            RequireKeys(bounds, "maxSeconds", "sampleIntervalSeconds", "maxSamples",
                "maxEventRowsPerChannel", "maxPrefabNames", "maxStringLength", "maxBytes",
                "tailReserveBytes", "attributionRadius", "bounded", "samples",
                "samplesOmittedByBytes", "eventRowsOmittedByBytes", "countsOmittedByBytes",
                "sampleSlotsMissed");
            Require(Num(bounds["maxSamples"]) == 30, "bounds maxSamples unchanged");
            Require(!Bool(bounds["bounded"]), "bounds bounded unchanged");
            // The new channel exists but is empty in an enemy-free, tag-free capture and must not
            // have altered any of the values above.
            Require(Arr(sample["enemies"]).Count == 0, "no enemies in the legacy world");
            Require(Num(sample["enemiesTotal"]) == 0, "enemiesTotal is zero");
            Require(Num(counters["enemySamples"]) == 0, "enemySamples is zero");
            Require(Num(counters["enemyVfxTotal"]) == 0, "enemyVfxTotal is zero");
            Require(Num(counters["enemySoundTotal"]) == 0, "enemySoundTotal is zero");
            Require(Arr(events["enemyVfx"]).Count == 0, "no enemy vfx rows");
            Require(Arr(root["enemyLifecycle"]).Count == 0, "no lifecycle rows");
        });
    }
}

// ---- minimal JSON parser (validation + navigation) ---------------------------------------------

internal static class MiniJson
{
    public static object Parse(string text)
    {
        int at = 0;
        object value = ParseValue(text, ref at);
        Skip(text, ref at);
        if (at != text.Length)
            throw new InvalidOperationException("trailing characters at " + at);
        return value;
    }

    private static void Skip(string text, ref int at)
    {
        while (at < text.Length)
        {
            char c = text[at];
            if (c == ' ' || c == '\t' || c == '\n' || c == '\r') at++;
            else break;
        }
    }

    private static object ParseValue(string text, ref int at)
    {
        Skip(text, ref at);
        if (at >= text.Length) throw new InvalidOperationException("unexpected end");
        char c = text[at];
        if (c == '{') return ParseObject(text, ref at);
        if (c == '[') return ParseArray(text, ref at);
        if (c == '"') return ParseString(text, ref at);
        if (c == 't') { Expect(text, ref at, "true"); return true; }
        if (c == 'f') { Expect(text, ref at, "false"); return false; }
        if (c == 'n') { Expect(text, ref at, "null"); return null; }
        return ParseNumber(text, ref at);
    }

    private static void Expect(string text, ref int at, string literal)
    {
        if (at + literal.Length > text.Length
            || string.CompareOrdinal(text, at, literal, 0, literal.Length) != 0)
            throw new InvalidOperationException("expected " + literal + " at " + at);
        at += literal.Length;
    }

    private static Dictionary<string, object> ParseObject(string text, ref int at)
    {
        Dictionary<string, object> result = new Dictionary<string, object>(StringComparer.Ordinal);
        at++;
        Skip(text, ref at);
        if (at < text.Length && text[at] == '}') { at++; return result; }
        while (true)
        {
            Skip(text, ref at);
            string name = ParseString(text, ref at);
            Skip(text, ref at);
            if (at >= text.Length || text[at] != ':') throw new InvalidOperationException("missing colon at " + at);
            at++;
            result[name] = ParseValue(text, ref at);
            Skip(text, ref at);
            if (at >= text.Length) throw new InvalidOperationException("unterminated object");
            if (text[at] == ',') { at++; continue; }
            if (text[at] == '}') { at++; return result; }
            throw new InvalidOperationException("bad object at " + at);
        }
    }

    private static List<object> ParseArray(string text, ref int at)
    {
        List<object> result = new List<object>();
        at++;
        Skip(text, ref at);
        if (at < text.Length && text[at] == ']') { at++; return result; }
        while (true)
        {
            result.Add(ParseValue(text, ref at));
            Skip(text, ref at);
            if (at >= text.Length) throw new InvalidOperationException("unterminated array");
            if (text[at] == ',') { at++; continue; }
            if (text[at] == ']') { at++; return result; }
            throw new InvalidOperationException("bad array at " + at);
        }
    }

    private static string ParseString(string text, ref int at)
    {
        if (at >= text.Length || text[at] != '"') throw new InvalidOperationException("string expected at " + at);
        at++;
        StringBuilder builder = new StringBuilder();
        while (at < text.Length)
        {
            char c = text[at++];
            if (c == '"') return builder.ToString();
            if (c != '\\') { builder.Append(c); continue; }
            if (at >= text.Length) throw new InvalidOperationException("bad escape");
            char escape = text[at++];
            if (escape == '"') builder.Append('"');
            else if (escape == '\\') builder.Append('\\');
            else if (escape == '/') builder.Append('/');
            else if (escape == 'b') builder.Append('\b');
            else if (escape == 'f') builder.Append('\f');
            else if (escape == 'n') builder.Append('\n');
            else if (escape == 'r') builder.Append('\r');
            else if (escape == 't') builder.Append('\t');
            else if (escape == 'u')
            {
                if (at + 4 > text.Length) throw new InvalidOperationException("bad unicode escape");
                string hex = text.Substring(at, 4);
                at += 4;
                builder.Append((char)int.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
            }
            else throw new InvalidOperationException("unknown escape " + escape);
        }
        throw new InvalidOperationException("unterminated string");
    }

    private static double ParseNumber(string text, ref int at)
    {
        int start = at;
        if (at < text.Length && (text[at] == '-' || text[at] == '+')) at++;
        while (at < text.Length)
        {
            char c = text[at];
            if ((c >= '0' && c <= '9') || c == '.' || c == 'e' || c == 'E' || c == '+' || c == '-') at++;
            else break;
        }
        string token = text.Substring(start, at - start);
        double value;
        if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            throw new InvalidOperationException("bad number '" + token + "' at " + start);
        return value;
    }
}
