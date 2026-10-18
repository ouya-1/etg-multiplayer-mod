// Offline self-check for tests/TeammatePresentationCapture.cs.
//
// This file compiles with csc alone (System.dll + System.Core.dll, langversion 5), no Unity and no
// product assembly.  It builds a tiny fake world whose member names match the product members the
// capture reads by reflection, drives Tick/Note*/WriteReceipt and asserts:
//   * one sample row per second, maxSeconds and maxSamples bounds
//   * local and remote actor extraction (body clip/frame/flip/visibility, gun sprite/angle/state/
//     visibility/drawReady, charge progress)
//   * event counts, attribution labels and per-channel row/name caps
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
    public FakeGameObject(string name) { this.name = name; }
}

public sealed class FakeAnimator
{
    public FakeClip CurrentClip;
    public int CurrentFrame;
    public FakeGameObject gameObject;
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
