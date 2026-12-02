using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public static class Object
    {
        public static void Destroy(GameObject target) { target.destroyed = true; }
        public static T FindObjectOfType<T>() where T : new() { return new T(); }
    }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a) { this.r=r; this.g=g; this.b=b; this.a=a; }
    }
    public sealed class Material
    {
        private readonly Dictionary<string, float> floats = new Dictionary<string, float>();
        public void SetFloat(string property, float value) { floats[property]=value; }
        public float GetFloat(string property) { float value; return floats.TryGetValue(property,out value) ? value : 0f; }
        public void SetColor(string property, Color value) { }
        public void EnableKeyword(string keyword) { }
        public void DisableKeyword(string keyword) { }
    }
}

struct Vector2
{
    public float x, y;
    public Vector2(float x, float y) { this.x = x; this.y = y; }
    public static Vector2 zero { get { return new Vector2(); } }
    public float magnitude { get { return (float)Math.Sqrt(x * x + y * y); } }
    public static float Distance(Vector2 left, Vector2 right) { return (left - right).magnitude; }
    public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
    public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
    public static Vector2 operator *(Vector2 value, float factor) { return new Vector2(value.x * factor, value.y * factor); }
    public static Vector2 operator /(Vector2 value, float factor) { return value * (1f / factor); }
}
struct Vector3
{
    public float x, y, z;
    public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0); }
    public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    public static Vector3 zero { get { return new Vector3(); } }
}

static class VectorExtensions
{
    public static float ToAngle(this Vector2 value) { return (float)(Math.Atan2(value.y, value.x) * 180 / Math.PI); }
    public static bool IsWithin(this Vector2 value, Vector2 min, Vector2 max)
    { return value.x >= min.x && value.y >= min.y && value.x <= max.x && value.y <= max.y; }
}

static class Mathf
{
    public static float Clamp(float value, float min, float max) { return Math.Min(max, Math.Max(min, value)); }
    public static float Min(float left, float right) { return Math.Min(left, right); }
    public static int Max(int left, int right) { return Math.Max(left, right); }
    public static int FloorToInt(float value) { return (int)Math.Floor(value); }
}

static class Time { public static float time, unscaledTime; }
static class BraveTime { public static float DeltaTime; }
class Transform
{
    public Vector3 position;
    public ResourcefulRatBossRoomController controller;
    public T GetComponentInChildren<T>() where T : class { return controller as T; }
}
class ResourcefulRatBossRoomController { public tk2dSpriteAnimator grateAnimator = new tk2dSpriteAnimator(); }
class CellArea { public Vector2 UnitBottomLeft; }
class RoomHandler { public Transform hierarchyParent = new Transform(); public CellArea area = new CellArea(); }
struct IntVector2
{
    public int x, y;
    public IntVector2(int x, int y) { this.x = x; this.y = y; }
}
class CellData { public RoomHandler parentRoom, nearestRoom; }
class DungeonData
{
    public CellData ratCell, neighborCell;
    public CellData GetCellSafe(int x, int y) { return x == 83 && y == 50 ? ratCell : neighborCell; }
    public bool CheckInBoundsAndValid(IntVector2 cell) { return GetCellSafe(cell.x, cell.y) != null; }
    public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 cell)
    {
        var data = GetCellSafe(cell.x, cell.y);
        return data.parentRoom ?? data.nearestRoom;
    }
}
class Dungeon { public DungeonData data = new DungeonData(); }
class GameManager
{
    public static GameManager Instance;
    public static GameOptions Options = new GameOptions();
    public static bool HasInstance { get { return Instance != null; } }
    public Dungeon Dungeon = new Dungeon();
}
class GameOptions
{
    public enum GenericHighMedLowOption { HIGH, MEDIUM, LOW, VERY_LOW }
    public GenericHighMedLowOption ShaderQuality = GenericHighMedLowOption.HIGH;
}
public class GameObject
{
    internal readonly Transform transform = new Transform();
    internal bool destroyed;
    internal readonly List<object> components = new List<object>();
    public T GetComponent<T>() where T : class { foreach (object value in components) if (value is T) return value as T; return null; }
    internal GameObject(string name = "") { }
    private static int nextId;
    private readonly int instanceId = ++nextId;
    internal int GetInstanceID() { return instanceId; }
    internal T AddComponent<T>() where T : new() { T value = new T(); components.Add(value); return value; }
    internal bool activeSelf = true;
    internal void SetActive(bool active) { activeSelf = active; }
}
class Renderer
{
    public UnityEngine.Material material = new UnityEngine.Material();
    public UnityEngine.Material sharedMaterial { get { return material; } set { material = value; } }
}
static class OwnedPresentationMaterial
{
    public static UnityEngine.Material Get(Renderer renderer) { return renderer != null ? renderer.material : null; }
    public static void Copy(Renderer renderer, UnityEngine.Material source) { renderer.material = source; }
}
static class ShaderCache
{
    public static readonly List<string> acquired = new List<string>();
    public static void Acquire(string shader) { acquired.Add(shader); }
}
class tk2dBaseSprite
{
    public Renderer renderer = new Renderer();
    public bool usesOverrideMaterial, hasOutline;
    public UnityEngine.Color color;
    public object Collection;
    public int spriteId;
    public bool FlipX, IsPerpendicular;
    public float HeightOffGround;
    public void UpdateZDepth() { }
    public void SetSprite(object collection, int frame) { }
}
class tk2dSprite : tk2dBaseSprite { }
class tk2dSpriteAnimationFrame
{
    public int spriteId;
    public bool triggerEvent;
    public string eventAudio;
}
class tk2dSpriteAnimationClip
{
    public enum WrapMode { Once, Loop, LoopSection }
    public WrapMode wrapMode;
    public tk2dSpriteAnimationFrame[] frames = new tk2dSpriteAnimationFrame[9];
    public string name = "die";
    public int loopStart;
    public float fps = 8f;
    public float BaseClipLength { get { return frames.Length / fps; } }
}
class tk2dSpriteAnimator
{
    public bool enabled, Playing;
    public int CurrentFrame;
    public tk2dSpriteAnimationClip CurrentClip = new tk2dSpriteAnimationClip();
    public tk2dSpriteAnimationClip authored;
    public int plays;
    public readonly List<string> frameAudio = new List<string>();
    public void Play(tk2dSpriteAnimationClip clip)
    {
        plays++;
        if (IsPlaying(clip)) return;
        Playing = true; CurrentClip = clip; CurrentFrame = 0;
    }
    public void AdvanceGrateFrames(int count)
    {
        for (int tick = 0; tick < count && Playing; tick++)
        {
            CurrentFrame++;
            if (CurrentFrame == CurrentClip.frames.Length) CurrentFrame = CurrentClip.loopStart;
            var frame = CurrentClip.frames[CurrentFrame];
            if (frame.triggerEvent && !String.IsNullOrEmpty(frame.eventAudio)) frameAudio.Add(frame.eventAudio);
        }
    }
    public void Play(string name) { Play(GetClipByName(name)); }
    public int playAndDestroyCalls;
    public void PlayAndDestroyObject(string name) { playAndDestroyCalls++; Play(name); }
    public tk2dSpriteAnimationClip GetClipByName(string name) { return authored != null && authored.name == name ? authored : null; }
    public bool IsPlaying(tk2dSpriteAnimationClip clip) { return Playing && CurrentClip == clip; }
}
class AIAnimator
{
    public bool enabled, LockFacingDirection;
    public float FacingDirection, CurrentClipLength = .4f;
    public readonly List<string> clips = new List<string>();
    public tk2dSpriteAnimator spriteAnimator;
    public AIAnimator ChildAnimator;
    public readonly GameObject gameObject = new GameObject();
    public bool playing = true;
    public float CurrentClipProgress { get { return spriteAnimator == null || spriteAnimator.CurrentClip == null
        ? 0f : spriteAnimator.Playing ? (float)spriteAnimator.CurrentFrame / spriteAnimator.CurrentClip.frames.Length : 1f; } }
    public bool IsPlaying(string clip) { return playing; }
    public bool PlayUntilCancelled(string clip, bool suppressHitStates = false) { clips.Add(clip); return true; }
}
enum ColliderType { HitBox }
class SpeculativeRigidbody
{
    public bool enabled = true;
    public Vector2 UnitCenter, hitboxCenter;
    public SpeculativeRigidbody HitboxPixelCollider { get { return this; } }
    public Vector2 UnitTopRight, UnitBottomLeft;
    public Vector2 GetUnitCenter(ColliderType type) { return hitboxCenter; }
}
class VFXPool
{
    public readonly List<Vector2> positions = new List<Vector2>();
    public void SpawnAtPosition(Vector3 pos, float rot, object parent, Vector2 normal, Vector2 velocity) { positions.Add(pos); }
}
class HealthHaver
{
    public object deathEffect = new object();
    public Action<Vector2> OnPreDeath;
}
class AIActor
{
    public readonly GameObject gameObject = new GameObject();
    public Transform transform { get { return gameObject.transform; } }
    public readonly tk2dSprite sprite = new tk2dSprite();
    public readonly AIAnimator aiAnimator = new AIAnimator();
    public readonly tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
    public readonly SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public readonly VFXPool OnCorpseVFX = new VFXPool();
    public readonly HealthHaver healthHaver = new HealthHaver();
    public readonly GameObject ShadowObject = new GameObject();
    public bool StealthDeath;
    public float FacingDirection;
    public bool procedurallyOutlined;
    public DisplacedImageController displacedImageController;
    public Renderer renderer { get { return sprite.renderer; } }
    public AIActor()
    {
        aiAnimator.spriteAnimator = spriteAnimator;
        ShadowObject.AddComponent<tk2dSprite>();
    }
    public T GetComponent<T>() where T : class { return displacedImageController as T ?? spriteAnimator as T; }
    public T GetComponentInChildren<T>() where T : class { return spriteAnimator as T; }
    public void SetOutlines(bool value) { if (procedurallyOutlined) sprite.hasOutline=value; }
}
class DisplacedImageController { }
static class SpriteOutlineManager
{
    public static tk2dSprite[] GetOutlineSprites(tk2dBaseSprite sprite) { return new tk2dSprite[0]; }
    public static UnityEngine.Material GetOutlineMaterial(tk2dBaseSprite sprite)
    { return sprite != null && sprite.hasOutline ? sprite.renderer.material : null; }
}
static class Quaternion { public static readonly object identity = new object(); }
static class SpawnManager
{
    public static int effects;
    public static void SpawnVFX(object effect, Vector3 pos, object rotation) { effects++; }
    public static bool Despawn(GameObject target) { UnityEngine.Object.Destroy(target); return true; }
}
static class GlobalSparksDoer
{
    public enum SparksType { EMBERS_SWIRLING }
    public static int bursts;
    public static void DoRandomParticleBurst(params object[] args) { bursts++; }
}
class RootPlaybackFixture { public int restores; public void Restore() { restores++; } }
class ReplicaFixture { public RootPlaybackFixture rootPlayback = new RootPlaybackFixture(); }
class EnemyState { public AIActor actor; public string guid = "book"; public ushort wireId; public ReplicaFixture replica; public bool displacerImage; }
struct EnemyDeathDescriptor { public byte variant, angle, corpsePolicy, causeFlags, flags; }
static class EnemyDeathProfiles
{
    public const byte AngleUnknown = 255, StatusBurning = 2, VariantNormal = 0, VariantFreeze = 1,
        VariantShatter = 2, VariantDissolve = 4, CorpseVisualOnly = 1, CorpseAuthoritative = 2,
        FlagDisplacerImage = 8;
    public static tk2dSpriteAnimationClip Resolve(AIActor actor, HealthHaver health, tk2dSpriteAnimator anim,
        byte angle, out bool played, out bool directional, out string path, byte flags = 0)
    { played = false; directional = false; path = "override"; return anim.CurrentClip; }
    public static byte QuantiseAngle(float angle) { return 0; }
    public static string VariantName(byte variant) { return variant.ToString(); }
}
static class BraveMathCollege { public static float ClampAngle360(float angle) { return angle; } }
enum RetiringVisualReason { MissingEntry, ClipDone, Timeout, Reset }
class RetiringVisualLedger
{
    public bool Begin(int token, float now) { return true; }
    public void Dispose(int token, RetiringVisualReason reason, float now) { }
    public void ReclaimAll(RetiringVisualReason reason, float now) { }
}

public partial class DeathTimingFixture
{
    private IEnumerator active;
    private readonly List<IEnumerator> scheduled = new List<IEnumerator>();
    private readonly Dictionary<int, GameObject> nativeCorpses = new Dictionary<int, GameObject>();
    private int stopped, dissolveFrames, dissolveWrites;
    private int blackDeathPlaybackCalls;
    private int deathDescriptorsApplied, built, retired;
    private static int failures, checks;
    private int EnemyIdOfInstance(int token) { return 0; }
    private void DropEnemyStatusVfx(int id) { }
    private void LogBoth(string message) { }
    private IEnumerator StartCoroutine(IEnumerator routine)
    {
        if (routine.MoveNext()) scheduled.Add(routine);
        return active = routine;
    }
    private void StopCoroutine(IEnumerator routine) { if (scheduled.Remove(routine)) stopped++; }
    private IEnumerator DissolveTimeline(AIActor actor, Action<bool, float> done)
    {
        for (int frame = 0; frame < dissolveFrames; frame++) { dissolveWrites++; yield return null; }
        done(true, 1f);
    }
    private IEnumerator FadeDeathFxCorpse(GameObject corpse) { yield break; }
    private bool BuildNativeCorpse(AIActor actor, tk2dBaseSprite body, string guid, ushort id, EnemyDeathDescriptor? desc)
    { built++; nativeCorpses[id] = new GameObject(); return true; }
    private void ReleaseNativeCorpses(string reason)
    {
        foreach (GameObject corpse in nativeCorpses.Values) UnityEngine.Object.Destroy(corpse);
        nativeCorpses.Clear();
    }
    private string DeathVariantOf(AIActor actor, tk2dSpriteAnimationClip clip) { return "normal"; }
    private void SpawnVariantVfx(AIActor actor, byte variant) { }
    private void PresentBlackPhantomDeath(AIActor actor, EnemyDeathDescriptor? descriptor) { blackDeathPlaybackCalls++; }
    private tk2dSpriteAnimationClip VariantClip(AIActor actor, tk2dSpriteAnimator anim, byte variant) { return null; }
    private tk2dSpriteAnimationClip FindDeathClip(AIActor actor, tk2dSpriteAnimator anim) { return null; }
    private void ObserveOldKingRetireEntry(int token) { }
    private void DropBossActorVisual(int id) { }
    private readonly Dictionary<int, object> bulletKingNativeShows = new Dictionary<int, object>();
    private void LogBulletKingNativeShow(int token, RetiringVisualReason reason) { }
    private void ObserveOldKingRetired(int token, RetiringVisualReason reason) { retired++; }

    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) { failures++; Console.WriteLine("FAIL " + name); }
    }

    private void Death(bool stealth, bool dissolve, bool hasClip, bool loop = false)
    {
        AIActor actor = new AIActor { StealthDeath = stealth };
        actor.transform.position = new Vector2(2, 3);
        actor.specRigidbody.hitboxCenter = new Vector2(3, 5);
        var anim = actor.spriteAnimator;
        if (!hasClip) anim.CurrentClip = null;
        else if (loop) anim.CurrentClip.wrapMode = tk2dSpriteAnimationClip.WrapMode.Loop;
        SpawnManager.effects = 0;
        var desc = new EnemyDeathDescriptor { variant = (byte)(dissolve ? 4 : 0), corpsePolicy = (byte)(dissolve ? 0 : 2) };
        var replica = new ReplicaFixture();
        ReplayEnemyDeathVisuals(new EnemyState { actor = actor, replica = replica }, desc);
        Check(replica.rootPlayback.restores == 1, "death handoff restores root animation callbacks");
        string tag = String.Format("stealth={0} dissolve={1} clip={2} loop={3}", stealth, dissolve, hasClip, loop);
        Check(SpawnManager.effects == 1, "deathEffect at death entry " + tag);
        if (hasClip || dissolve) Check(actor.OnCorpseVFX.positions.Count == 0, "corpse VFX absent on entry " + tag);
        bool deferred = !actor.gameObject.destroyed;
        actor.specRigidbody.hitboxCenter = new Vector2(6, 8);
        if (hasClip && !dissolve)
        {
            anim.CurrentFrame = 8;
            bool waiting = active.MoveNext();
            Check(waiting == !loop && built == (loop ? 1 : 0), "last displayed frame " + tag);
            if (!loop) Check(actor.OnCorpseVFX.positions.Count == 0 && !actor.gameObject.destroyed, "body held on last frame " + tag);
            anim.Playing = false;
        }
        Check(!active.MoveNext(), "routine finishes " + tag);
        Check(built == (dissolve ? 0 : 1), "corpse completion " + tag);
        var points = actor.OnCorpseVFX.positions;
        bool expect = !stealth && !dissolve;
        Check(points.Count == (expect ? 1 : 0), "corpse VFX count " + tag);
        if (expect) Check(points.Count == 1 && points[0].Equals(deferred ? new Vector2(6,8) : new Vector2(3,5)), "completion HitBox " + tag);
    }

    private void DeathWithoutDescriptor(bool timeout)
    {
        BraveTime.DeltaTime = .05f;
        AIActor actor = new AIActor();
        ReplayEnemyDeathVisuals(new EnemyState { actor = actor }, null);
        var timeline = active;
        actor.spriteAnimator.CurrentFrame = timeout ? 0 : 8;
        Check(timeline.MoveNext() && actor.OnCorpseVFX.positions.Count == 0, "fallback holds body and dust");
        if (!timeout) actor.spriteAnimator.Playing = false;
        for (int frame = 0; frame < 40 && timeline.MoveNext(); frame++) { }
        Check(actor.gameObject.destroyed && deathFxCorpsesBuilt == 1, "fallback retires to visual corpse");
        Check(actor.OnCorpseVFX.positions.Count == (timeout ? 0 : 1)
            && deathTimelineTimeouts == (timeout ? 1 : 0), "only completed fallback emits corpse VFX");
    }

    private void DisplacerDeathVisuals()
    {
        BraveTime.DeltaTime = .01f;
        AIActor image = new AIActor { procedurallyOutlined = true };
        image.renderer.material.SetFloat("_DisplacerFade", 1.2f);
        image.sprite.usesOverrideMaterial = true;
        tk2dSprite shadow = image.ShadowObject.GetComponent<tk2dSprite>();
        shadow.color = new UnityEngine.Color(1f, 1f, 1f, .2f);
        EnemyState state = new EnemyState { actor = image, guid = "45192ff6d6cb43ed8f1a874ab6bef316",
            displacerImage = false };
        ReplayEnemyDeathVisuals(state, new EnemyDeathDescriptor { flags = EnemyDeathProfiles.FlagDisplacerImage });
        Check(image.renderer.material.GetFloat("_DisplacerFade") == 0f && !image.sprite.usesOverrideMaterial
            && shadow.color.a == 1f, "death descriptor identifies an image and applies the native fade reset");
        image.spriteAnimator.CurrentFrame = 4;
        Check(active.MoveNext() && Math.Abs(shadow.color.a - (5f / 9f)) < .001f,
            "Displacer death shadow follows the native death clip progress");
        image.spriteAnimator.CurrentFrame = 8;
        image.spriteAnimator.Playing = false;
        active.MoveNext();
        Check(shadow.color.a == 0f, "Displacer death shadow reaches zero on the terminal frame");

        AIActor unsampledImage = new AIActor { procedurallyOutlined = true,
            displacedImageController = new DisplacedImageController() };
        unsampledImage.renderer.material.SetFloat("_DisplacerFade", .9f);
        Check(IsDisplacerImage(new EnemyState { guid = "45192ff6d6cb43ed8f1a874ab6bef316" }, unsampledImage),
            "native controller identifies an image that died before form sampling");
    }

    private static void Advance(IEnumerator routine, int frames, float realDelta, float scale)
    {
        for (int frame = 0; frame < frames; frame++)
        {
            Time.unscaledTime += realDelta;
            Time.time += realDelta * scale;
            BraveTime.DeltaTime = Math.Min(.1f, realDelta * scale);
            routine.MoveNext();
        }
    }

    private void Rat(bool near)
    {
        GameManager.Instance = new GameManager();
        GameManager.Instance.Dungeon.data.neighborCell = new CellData { parentRoom = new RoomHandler() };
        Time.time = Time.unscaledTime = BraveTime.DeltaTime = 0f;
        AIActor actor = new AIActor();
        Vector2 root = near ? new Vector2(12, 12) : new Vector2(9, 12);
        actor.transform.position = root;
        actor.specRigidbody.UnitCenter = near ? new Vector2(19, 14) : new Vector2(10, 12);
        var clips = actor.aiAnimator.clips;
        var routine = ReplayRatBurrowDeathShowRoutine(actor, 1);
        routine.MoveNext();
        Advance(routine, 50, .1f, 0f);
        Advance(routine, 19, .1f, .5f);
        Check(clips.Count == 0, "warmup waits through .95 scaled seconds " + near);
        Advance(routine, 2, .1f, .5f);
        if (near)
        {
            Check(String.Join(",", clips) == "pitfall" && ((Vector2)actor.transform.position).Equals(root), "inclusive grate corner directly pitfalls");
        }
        else
        {
            Check(String.Join(",", clips) == "move", "far starts move");
            Vector2 stopped = actor.transform.position;
            Advance(routine, 80, .1f, 0f);
            Check(String.Join(",", clips) == "move" && ((Vector2)actor.transform.position).Equals(stopped) && retired == 0, "paused move survives wall deadline");
            Advance(routine, 4, .1f, .5f);
            Check(Math.Abs(Vector2.Distance(stopped, actor.transform.position) - 1.4f) < .001f, "four half-speed ticks move 1.4 units");
            for (int frame = 0; frame < 100 && !clips.Contains("pitfall"); frame++) Advance(routine, 1, .1f, .5f);
            Check(String.Join(",", clips) == "move,dodge,pitfall", "far native clip sequence");
            Check(Vector2.Distance(actor.transform.position, new Vector2(16, 12)) < .001f, "arrival preserves root to center offset");
        }
        Advance(routine, 50, .1f, 0f);
        Advance(routine, 7, .1f, .5f);
        Check(retired == 0, "pitfall holds during pause and .35 scaled seconds " + near);
        Advance(routine, 2, .1f, .5f);
        Check(retired == 1, "pitfall retires after scaled clip length " + near);
        GameManager.Instance = null;
    }

    private void RatGrate(string binding, int playingFrame = -1)
    {
        var authored = new tk2dSpriteAnimationClip { name = "rat_grate", fps = 14, loopStart = 8,
            wrapMode = tk2dSpriteAnimationClip.WrapMode.LoopSection };
        int[] ids = { 7, 10, 11, 3, 12, 13, 14, 5, 14 };
        for (int index = 0; index < ids.Length; index++) authored.frames[index] = new tk2dSpriteAnimationFrame { spriteId = ids[index] };
        authored.frames[1].triggerEvent = true;
        authored.frames[1].eventAudio = "Play_OBJ_floorgrate_open_01";

        var owner = new ResourcefulRatBossRoomController();
        var neighbor = new ResourcefulRatBossRoomController();
        var room = new RoomHandler();
        var otherRoom = new RoomHandler();
        room.area.UnitBottomLeft = new Vector2(67, 38);
        otherRoom.area.UnitBottomLeft = new Vector2(100, 38);
        room.hierarchyParent.controller = binding == "no placeable" ? null : owner;
        otherRoom.hierarchyParent.controller = neighbor;
        owner.grateAnimator.authored = binding == "borrowed animator" ? null : authored;
        neighbor.grateAnimator.authored = authored;
        var grate = owner.grateAnimator;
        if (playingFrame >= 0)
        {
            grate.Play(authored);
            grate.AdvanceGrateFrames(playingFrame);
        }
        int priorPlays = grate.plays;
        GameManager.Instance = new GameManager();
        var data = GameManager.Instance.Dungeon.data;
        data.ratCell = binding == "missing cell" ? null : new CellData {
            parentRoom = binding == "parentless" ? null : room, nearestRoom = otherRoom };
        data.neighborCell = new CellData { parentRoom = otherRoom };
        var actor = new AIActor();
        actor.transform.position = new Vector2(83.75f, 50.25f);
        actor.specRigidbody.UnitCenter = new Vector2(84.5f, 51.25f);
        Time.time = Time.unscaledTime = BraveTime.DeltaTime = 0f;
        var routine = ReplayRatBurrowDeathShowRoutine(actor, 1);
        routine.MoveNext();
        Advance(routine, 1, .65f, 1f);
        Advance(routine, 10, 1f, 0f);
        Check(grate.plays == priorPlays && neighbor.grateAnimator.plays == 0, "grate waits through pause " + binding);
        bool bound = binding == "authored";
        Advance(routine, 1, .10f, 1f);
        Check(grate.plays == priorPlays + (bound ? 1 : 0) && actor.aiAnimator.clips.Count == 0, "grate cue at .75 before body " + binding);
        if (bound)
        {
            Check(grate.CurrentClip == authored && authored.fps == 14 && authored.loopStart == 8
                && authored.wrapMode == tk2dSpriteAnimationClip.WrapMode.LoopSection
                && Array.TrueForAll(authored.frames, frame => frame != null)
                && String.Join(",", Array.ConvertAll(authored.frames, frame => frame.spriteId)) == String.Join(",", ids)
                && authored.frames[1].triggerEvent
                && authored.frames[1].eventAudio == "Play_OBJ_floorgrate_open_01", "play library clip with authored event");
            Check(grate.CurrentFrame == Math.Max(0, playingFrame), "preserve grate playhead at cue " + playingFrame);
            grate.AdvanceGrateFrames(12);
            Check(grate.CurrentFrame == 8 && String.Join(",", grate.frameAudio) == "Play_OBJ_floorgrate_open_01",
                "one native frame sound across cue and terminal loop " + playingFrame);
        }
        Advance(routine, 1, .25f, 1f);
        Check(actor.aiAnimator.clips.Count == 0, "body still waiting at 1.00 " + binding);
        Advance(routine, 1, .08f, 1f);
        bool far = binding == "parentless" || binding == "missing cell";
        Check(String.Join(",", actor.aiAnimator.clips) == (far ? "move" : "pitfall"), "body starts at 1.08 " + binding);
        Advance(routine, 65, .1f, 1f);
        Check(retired == 1 && grate.plays == priorPlays + (bound ? 1 : 0) && neighbor.grateAnimator.plays == 0, "retire without replaying or borrowing adjacent grate " + binding);
        GameManager.Instance = null;
    }

    public static int Run()
    {
        BraveTime.DeltaTime = .016f;
        new DeathTimingFixture().Death(false, false, true);
        new DeathTimingFixture().Death(true, false, true);
        new DeathTimingFixture().Death(false, true, false);
        new DeathTimingFixture().Death(false, false, false);
        new DeathTimingFixture().Death(false, false, true, true);
        new DeathTimingFixture().DeathWithoutDescriptor(false);
        new DeathTimingFixture().DeathWithoutDescriptor(true);
        new DeathTimingFixture().DisplacerDeathVisuals();
        new DeathTimingFixture().Rat(true);
        new DeathTimingFixture().Rat(false);
        foreach (string binding in new[] { "authored", "borrowed animator", "parentless", "missing cell", "no placeable" })
            new DeathTimingFixture().RatGrate(binding);
        new DeathTimingFixture().RatGrate("authored", 4);
        new DeathTimingFixture().RatGrate("authored", 8);
        Console.WriteLine("Checks {0}, failures {1}", checks, failures);
        return failures;
    }
}
