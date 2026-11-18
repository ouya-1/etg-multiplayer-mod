using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public static class Object { public static void Destroy(GameObject target) { target.destroyed = true; } }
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
}

static class Time { public static float time, unscaledTime; }
static class BraveTime { public static float DeltaTime; }
class Transform { public Vector3 position; }
public class GameObject
{
    internal readonly Transform transform = new Transform();
    internal bool destroyed;
    internal GameObject(string name = "") { }
    internal int GetInstanceID() { return 1; }
    internal T AddComponent<T>() where T : new() { return new T(); }
}
class Renderer { public object material; }
class tk2dBaseSprite
{
    public Renderer renderer = new Renderer();
    public object Collection;
    public int spriteId;
    public bool FlipX, IsPerpendicular;
    public float HeightOffGround;
    public void UpdateZDepth() { }
    public void SetSprite(object collection, int frame) { }
}
class tk2dSprite : tk2dBaseSprite { }
class tk2dSpriteAnimationClip
{
    public enum WrapMode { Once, Loop }
    public WrapMode wrapMode;
    public readonly int[] frames = new int[9];
    public string name = "die";
    public float BaseClipLength = 9f / 8f;
}
class tk2dSpriteAnimator
{
    public bool enabled, Playing;
    public int CurrentFrame;
    public tk2dSpriteAnimationClip CurrentClip = new tk2dSpriteAnimationClip();
    public void Play(tk2dSpriteAnimationClip clip) { Playing = true; CurrentClip = clip; CurrentFrame = 0; }
    public void Play(string name) { }
    public tk2dSpriteAnimationClip GetClipByName(string name) { return null; }
    public bool IsPlaying(tk2dSpriteAnimationClip clip) { return Playing && CurrentClip == clip; }
}
class AIAnimator
{
    public bool enabled, LockFacingDirection;
    public float FacingDirection, CurrentClipLength = .4f;
    public readonly List<string> clips = new List<string>();
    public bool PlayUntilCancelled(string clip, bool suppressHitStates) { clips.Add(clip); return true; }
}
enum ColliderType { HitBox }
class SpeculativeRigidbody
{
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
class HealthHaver { public object deathEffect = new object(); }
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
    public bool StealthDeath;
    public float FacingDirection;
    public T GetComponent<T>() where T : class { return spriteAnimator as T; }
    public T GetComponentInChildren<T>() where T : class { return spriteAnimator as T; }
}
static class Quaternion { public static readonly object identity = new object(); }
static class SpawnManager
{
    public static int effects;
    public static void SpawnVFX(object effect, Vector3 pos, object rotation) { effects++; }
}
static class GlobalSparksDoer
{
    public enum SparksType { EMBERS_SWIRLING }
    public static void DoRandomParticleBurst(params object[] args) { }
}
class RootPlaybackFixture { public int restores; public void Restore() { restores++; } }
class ReplicaFixture { public RootPlaybackFixture rootPlayback = new RootPlaybackFixture(); }
class EnemyState { public AIActor actor; public string guid = "book"; public ushort wireId; public ReplicaFixture replica; }
struct EnemyDeathDescriptor { public byte variant, angle, corpsePolicy, causeFlags; }
static class EnemyDeathProfiles
{
    public const byte AngleUnknown = 255, StatusBurning = 2, VariantNormal = 0, VariantFreeze = 1,
        VariantShatter = 2, VariantDissolve = 4, CorpseVisualOnly = 1, CorpseAuthoritative = 2;
    public static tk2dSpriteAnimationClip Resolve(AIActor actor, HealthHaver health, tk2dSpriteAnimator anim,
        byte angle, out bool played, out bool directional, out string path)
    { played = false; directional = false; path = "override"; return anim.CurrentClip; }
    public static byte QuantiseAngle(float angle) { return 0; }
    public static string VariantName(byte variant) { return variant.ToString(); }
}
static class BraveMathCollege { public static float ClampAngle360(float angle) { return angle; } }
enum RetiringVisualReason { MissingEntry, ClipDone, Timeout }
class RetiringVisualLedger
{
    public bool Begin(int token, float now) { return true; }
    public void Dispose(int token, RetiringVisualReason reason, float now) { }
}

public partial class DeathTimingFixture
{
    private IEnumerator active;
    private int deathDescriptorsApplied, built, retired;
    private static int failures, checks;
    private int EnemyIdOfInstance(int token) { return 0; }
    private void DropEnemyStatusVfx(int id) { }
    private void LogBoth(string message) { }
    private IEnumerator StartCoroutine(IEnumerator routine) { routine.MoveNext(); return active = routine; }
    private IEnumerator DissolveTimeline(AIActor actor, Action<bool, float> done) { done(true, 1f); yield break; }
    private IEnumerator FadeDeathFxCorpse(GameObject corpse) { yield break; }
    private bool BuildNativeCorpse(AIActor actor, tk2dBaseSprite body, string guid, ushort id, EnemyDeathDescriptor? desc)
    { built++; return true; }
    private string DeathVariantOf(AIActor actor, tk2dSpriteAnimationClip clip) { return "normal"; }
    private void SpawnVariantVfx(AIActor actor, byte variant) { }
    private tk2dSpriteAnimationClip VariantClip(AIActor actor, tk2dSpriteAnimator anim, byte variant) { return null; }
    private tk2dSpriteAnimationClip FindDeathClip(AIActor actor, tk2dSpriteAnimator anim) { return null; }
    private Vector2 RatBurrowTarget(AIActor actor, Vector2 origin) { return new Vector2(17, 12); }
    private void RetireBossBody(AIActor actor, int token, RetiringVisualReason reason) { retired++; }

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
        if (expect) Check(points.Count == 1 && points[0].Equals(hasClip ? new Vector2(6,8) : new Vector2(3,5)), "completion HitBox " + tag);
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
        Check(clips.Count == 0, "warmup waits for scaled .99s " + near);
        Advance(routine, 1, .1f, .5f);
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
        new DeathTimingFixture().Rat(true);
        new DeathTimingFixture().Rat(false);
        Console.WriteLine("Checks {0}, failures {1}", checks, failures);
        return failures;
    }
}
