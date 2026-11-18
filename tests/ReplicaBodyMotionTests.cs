using System;
using System.Collections.Generic;
using EtgMultiplayer;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static void Destroy(Object value) { if (value != null) value.destroyed = true; }
        public static bool operator ==(Object a, Object b)
        {
            bool absentA = ReferenceEquals(a, null) || a.destroyed;
            bool absentB = ReferenceEquals(b, null) || b.destroyed;
            return absentA || absentB ? absentA && absentB : ReferenceEquals(a, b);
        }
        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public string name { get { return gameObject.name; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public class Transform : Component
    {
        public Vector3 position, localScale = new Vector3(1, 1, 1);
        public Quaternion rotation;
        public Vector3 eulerAngles { get { return new Vector3(0, 0, rotation.z); } }
        public Vector3 lossyScale { get { return localScale; } }
    }
    public class GameObject : Object
    {
        private readonly List<Component> components = new List<Component>();
        public string name;
        public bool activeInHierarchy = true;
        public Transform transform;
        public GameObject(string value = "") { name = value; transform = AddComponent<Transform>(); }
        public T AddComponent<T>() where T : Component, new()
        { T value = new T(); value.gameObject = this; components.Add(value); return value; }
        public T GetComponent<T>() where T : class
        { foreach (Component value in components) if (value is T) return value as T; return null; }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float a, float b) { x = a; y = b; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static implicit operator Vector3(Vector2 a) { return new Vector3(a.x, a.y, 0); }
        public static Vector2 Lerp(Vector2 a, Vector2 b, float t)
        { return new Vector2(Mathf.Lerp(a.x, b.x, t), Mathf.Lerp(a.y, b.y, t)); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float a, float b, float c) { x = a; y = b; z = c; }
        public float sqrMagnitude { get { return x * x + y * y + z * z; } }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z); }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
        public static implicit operator Vector2(Vector3 a) { return new Vector2(a.x, a.y); }
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t)
        { return new Vector3(Mathf.Lerp(a.x, b.x, t), Mathf.Lerp(a.y, b.y, t), Mathf.Lerp(a.z, b.z, t)); }
    }
    public struct Quaternion
    {
        public float x, y, z, w;
        public static Quaternion Euler(float x, float y, float z) { return new Quaternion { z = z }; }
    }
    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte rr, byte gg, byte bb, byte aa) { r = rr; g = gg; b = bb; a = aa; }
    }
    public static class Mathf
    {
        public static float Max(float a, float b) { return Math.Max(a, b); }
        public static float Exp(float value) { return (float)Math.Exp(value); }
        public static float Lerp(float a, float b, float t) { return a + (b - a) * Math.Max(0, Math.Min(1, t)); }
        public static float LerpAngle(float a, float b, float t)
        { float d = (b - a) % 360f; if (d < 0) d += 360f; if (d > 180f) d -= 360f; return a + d * t; }
    }
    public static class Time { public static float unscaledTime; }
    public class Shader : Object { public string name; }
    public class Material : Object
    {
        public Material() { }
        public Material(Material source) { shader = source.shader; }
        public Shader shader;
        public readonly System.Collections.Generic.Dictionary<string, float> floats =
            new System.Collections.Generic.Dictionary<string, float>();
        public bool HasProperty(string key) { return true; }  // 真实 shader 也接受所有 _xxx 属性
        public void SetFloat(string key, float value) { floats[key] = value; }
        // 未设置的属性必须读成 NaN：否则「没设 _ApplyFade」也会被读成 0，断言就是空的。
        public float GetFloat(string key) { float value; return floats.TryGetValue(key, out value) ? value : float.NaN; }
    }
    public class Renderer : Component { public bool enabled = true; public Material material; public Material sharedMaterial { get { return material; } set { material = value; } } }
}

public enum CollisionLayer { EnemyHitBox, Other }
public class PixelCollider
{
    public bool Enabled, IsTrigger, BagleUseFirstFrameOnly, SpecifyBagelFrame;
    public CollisionLayer CollisionLayer;
    public int ColliderGenerationMode, BagelColliderNumber, ManualOffsetX, ManualOffsetY,
        ManualWidth, ManualHeight, ManualDiameter, ManualLeftX, ManualLeftY, ManualRightX, ManualRightY;
    public tk2dSprite Sprite;
}
public class HealthHaver { public bool IsDead; }
public class SpeculativeRigidbody : Component
{
    public List<PixelCollider> PixelColliders;
    public tk2dSprite TK2DSprite;
    public HealthHaver healthHaver;
    public AIActor aiActor, gameActor;
    public bool enabled = true, CollideWithTileMap, CollideWithOthers, CanPush, CanBePushed,
        CanCarry, CanBeCarried, UpdateCollidersOnRotation, UpdateCollidersOnScale;
    public Vector2 Velocity;
    public int reinitializes;
    public void Reinitialize() { reinitializes++; }
}
public class PhysicsEngine
{
    public static bool HasInstance = true;
    public static readonly PhysicsEngine Instance = new PhysicsEngine();
    public void Deregister(SpeculativeRigidbody body) { }
}
public class tk2dSpriteCollectionData { public object[] spriteDefinitions = new object[256]; }
public class tk2dBaseSprite : Component
{
    public tk2dSpriteCollectionData Collection = new tk2dSpriteCollectionData();
    public Renderer renderer;
    public int spriteId;
    public float HeightOffGround;
    public bool FlipX, FlipY;
    private bool perpendicular;
    public int builds, depthUpdates;
    public float renderedHeight;
    public bool IsPerpendicular
    {
        get { return perpendicular; }
        set { perpendicular = value; builds++; }
    }
    public Color32 color;
    public bool usesOverrideMaterial;
    public void SetSprite(int value) { spriteId = value; }
    public void UpdateZDepth() { depthUpdates++; renderedHeight = HeightOffGround; }
}
public class tk2dSprite : tk2dBaseSprite { }
public static class ShaderCache { public static Shader Acquire(string name) { return new Shader { name = name }; } }
public class BlackPhantomProperties { public float GradientScale = 0.5f; public float ContrastPower = 2f; }
public class AIActor : Component
{
    public HealthHaver healthHaver = new HealthHaver();
    public bool blackPhantom;
    public bool IsBlackPhantom { get { return blackPhantom; } }
    public Shader OverrideBlackPhantomShader;
    public BlackPhantomProperties BlackPhantomProperties = new BlackPhantomProperties();
}
public class BashelliskSegment : Component { public tk2dBaseSprite sprite; }
public class BashelliskHeadController : BashelliskSegment
{
    public readonly List<BashelliskSegment> segmentPrefabs = new List<BashelliskSegment>();
    public readonly List<BashelliskSegment> Body = new List<BashelliskSegment>();
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool IsClient = true, hosting, sessionStarted;
        private const uint Magic = 0x11223344;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private sealed class EnemyState { public AIActor actor; public bool hittable = true; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly HashSet<int> dead = new HashSet<int>();
        private bool IsEnemyTombstoned(int id) { return dead.Contains(id); }
        private void BroadcastWorldPacket(byte[] packet) { }
        private static tk2dSprite CreateRocketSprite(tk2dBaseSprite source, string name)
        {
            GameObject go = new GameObject(name);
            tk2dSprite sprite = go.AddComponent<tk2dSprite>();
            sprite.renderer = go.AddComponent<Renderer>();
            // 视图继承源 prefab 的材质名：这样「换 prefab 重建」和「同一个 prefab」在测试里可区分。
            Material sourceMaterial = source != null && source.renderer != null ? source.renderer.material : null;
            sprite.renderer.sharedMaterial = sourceMaterial ?? new Material { shader = new Shader { name = "Sprites/Default" } };
            sprite.Collection = source.Collection;
            return sprite;
        }
        private static int checks;
        private static void Check(bool value, string name)
        { checks++; if (!value) throw new Exception("FAIL " + name); }
        private static bool Near(float a, float b) { return Math.Abs(a - b) < 0.0005f; }
        private static AIActor Actor()
        {
            GameObject go = new GameObject("head");
            AIActor actor = go.AddComponent<AIActor>();
            BashelliskHeadController head = go.AddComponent<BashelliskHeadController>();
            for (int i = 0; i < 2; i++)
            {
                GameObject prefab = new GameObject("segment" + i);
                BashelliskSegment segment = prefab.AddComponent<BashelliskSegment>();
                segment.sprite = prefab.AddComponent<tk2dSprite>();
                segment.sprite.renderer = prefab.AddComponent<Renderer>();
                prefab.AddComponent<SpeculativeRigidbody>().PixelColliders = new List<PixelCollider> {
                    new PixelCollider { CollisionLayer = CollisionLayer.EnemyHitBox, Enabled = true },
                    new PixelCollider { CollisionLayer = CollisionLayer.Other, Enabled = true }
                };
                head.segmentPrefabs.Add(segment);
            }
            return actor;
        }
        private static byte[] Packet(uint seq, float offset, float angle = 0f, int count = 1, byte prefab = 0)
        {
            byte[] data = new byte[BossPartsWire.HeaderSize + count * BossPartsWire.RecordSize];
            data[4] = BossPartsWire.MsgBossParts; data[6] = (byte)count; data[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(seq), 0, data, 8, 4);
            for (int i = 0; i < count; i++)
            {
                int at = BossPartsWire.HeaderSize + i * BossPartsWire.RecordSize;
                data[at] = prefab; data[at + 1] = 1; data[at + 2] = 5;
                float[] values = { offset - i, 0, angle, 1, 1, 0 };
                for (int j = 0; j < values.Length; j++)
                    Array.Copy(BitConverter.GetBytes(values[j]), 0, data, at + 4 + j * 4, 4);
            }
            return data;
        }
        private void Receive(byte[] data, float time)
        { Time.unscaledTime = time; HandleBossParts(data); }
        private void Render(float time) { Time.unscaledTime = time; TickReplicaBodyParts(); }
        private static EtgMultiplayerPlugin Ready()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            p.enemyStates[0] = new EnemyState { actor = Actor() };
            return p;
        }
        private static float FrameRate(float dt)
        {
            EtgMultiplayerPlugin p = Ready();
            p.Receive(Packet(1, 0), 0); p.Render(0);
            p.Receive(Packet(2, 2), 0.01f);
            for (float t = dt; t < 0.10001f; t += dt) p.Render(t);
            return p.replicaBodyFrames[0].parts[0].offset.x;
        }
        private static void ContinuousMotion()
        {
            EtgMultiplayerPlugin p = Ready();
            p.Receive(Packet(1, 0, 0, 2), 0); p.Render(0);
            float previous = 0, latest = 0, legacy = 0, maxStep = 0, legacyMaxStep = 0;
            uint seq = 1;
            for (int i = 1; i <= 240; i++)
            {
                float time = i / 120f;
                if (i % 6 == 0)
                {
                    latest = (float)Math.Sin(time * 6);
                    p.Receive(Packet(++seq, latest, 0, 2), time);
                }
                p.enemyStates[0].actor.transform.position = new Vector3(time, 0, 0);
                p.Render(time);
                ReplicaBodyPart first = p.replicaBodyFrames[0].parts[0];
                ReplicaBodyPart second = p.replicaBodyFrames[0].parts[1];
                Check(Near(first.offset.x - second.offset.x, 1), "coherent chain uses one filter step");
                maxStep = Math.Max(maxStep, Math.Abs(first.offset.x - previous));
                legacyMaxStep = Math.Max(legacyMaxStep, Math.Abs(latest - legacy));
                previous = first.offset.x; legacy = latest;
                Check(Near(first.sprite.transform.position.x, time + first.offset.x),
                    "moving head anchor stays coherent");
            }
            Check(maxStep < legacyMaxStep * .5f, "sample-step discontinuity reduced");
            for (int i = 241; i <= 360; i++) p.Render(i / 120f);
            Check(Near(p.replicaBodyFrames[0].parts[0].offset.x, latest), "packet loss converges without extrapolation");
        }
        public static void RunChecks()
        {
            EtgMultiplayerPlugin parts = Ready();
            int expectedBuilds = 0, samples = 0;
            bool previousOrientation = false;
            foreach (bool upright in new[] { false, true, true, false })
            {
                samples++;
                byte[] packet = Packet((uint)samples, 0);
                packet[BossPartsWire.HeaderSize + 1] = (byte)(upright ? 9 : 1);
                Array.Copy(BitConverter.GetBytes((float)samples), 0, packet, BossPartsWire.HeaderSize + 24, 4);
                parts.Receive(packet, samples); parts.Render(samples);
                tk2dSprite sprite = parts.replicaBodyFrames[0].parts[0].sprite;
                if (samples == 1) expectedBuilds = sprite.builds;
                else if (previousOrientation != upright) expectedBuilds++;
                previousOrientation = upright;
                Check(sprite.IsPerpendicular == upright && sprite.builds == expectedBuilds, "body rebuilds once per orientation transition");
                Check(sprite.depthUpdates == samples && sprite.renderedHeight == samples, "body refreshes depth on every sample");
                Check(sprite.usesOverrideMaterial && sprite.renderer.material.shader.name == "Sprites/Default", "body retains segment material");
            }
            EtgMultiplayerPlugin p = Ready();
            AIActor actor = p.enemyStates[0].actor;
            actor.transform.position = new Vector3(10, 20, 20);
            p.Receive(Packet(1, -2, 350), 0); p.Render(0);
            ReplicaBodyPart part = p.replicaBodyFrames[0].parts[0];
            Check(Near(part.sprite.transform.position.x, 8), "initial pose exact");
            Check(part.body.healthHaver == actor.healthHaver && part.body.PixelColliders.Count == 1,
                "head health and only native enemy hitbox");
            int buildsBeforeRotation = part.sprite.builds;
            p.Receive(Packet(2, 0, 10), 0.05f); p.Render(0.05f);
            Check(part.sprite.builds == buildsBeforeRotation + 1, "interpolated rotation rebuilds at same orientation");
            float blend = 1f - (float)Math.Exp(-16 * .05);
            Check(Near(part.offset.x, -2 + 2 * blend) && part.offset.x < 0, "arrival does not snap body");
            Check(part.angle > 350 && part.angle < 370, "shortest angle path");
            float atArrival = part.offset.x;
            p.Render(.075f);
            Check(part.offset.x > atArrival && part.offset.x < 0, "between packet motion");
            byte[] malformed = Packet(3, -7);
            Array.Copy(BitConverter.GetBytes(float.NaN), 0, malformed, BossPartsWire.HeaderSize + 4, 4);
            p.Receive(malformed, .075f);
            Check(p.replicaBodyFrames[0].sequence == 2, "malformed pose leaves timeline intact");
            actor.transform.position = new Vector3(11, 20, 20);
            p.Render(.075f);
            Check(Near(part.sprite.transform.position.x, 11 + part.offset.x), "head anchor has no second filter");
            p.Receive(Packet(2, -7, 90), .08f);
            p.Receive(Packet(1, -6, 90), .09f);
            Check(Near(p.replicaBodyFrames[0].receivedAt, .05f), "duplicates do not refresh clock");
            p.Render(.1f);
            Check(part.offset.x > atArrival && part.angle > 350, "reordered pose cannot roll back");
            Check(Near(FrameRate(.01f), FrameRate(.02f)), "frame rate independent filter");

            byte[] changed = Packet(3, 0, 10);
            int start = BossPartsWire.HeaderSize;
            changed[start + 1] = 6; changed[start + 2] = 77;
            Array.Copy(BitConverter.GetBytes(-1f), 0, changed, start + 16, 4);
            Array.Copy(BitConverter.GetBytes(2f), 0, changed, start + 24, 4);
            p.enemyStates[0].hittable = false;
            p.Receive(changed, .15f); p.Render(.15f);
            Check(!part.sprite.renderer.enabled && part.sprite.spriteId == 77 && part.sprite.FlipX && part.sprite.FlipY,
                "discrete visibility and animation immediate");
            Check(!part.body.CollideWithOthers, "hittability immediate");
            Check(Near(part.sprite.transform.localScale.x, -1) && Near(part.sprite.HeightOffGround, 2),
                "authored scale and height immediate");
            for (float t = .2f; t < .5f; t += .05f) p.Render(t);
            p.Receive(Packet(4, -4), .5f); p.Render(.5f);
            Check(Near(part.offset.x, -4), "long gap resets pose");
            p.Receive(Packet(5, -1), .55f);
            actor.transform.position = new Vector3(50, 20, 20);
            p.Render(.55f);
            Check(Near(part.offset.x, -1), "head teleport resets pose");
            p.Receive(Packet(6, 20), .6f); p.Render(.6f);
            Check(Near(part.offset.x, 20), "offset teleport resets pose");
            GameObject previous = part.sprite.gameObject;
            p.Receive(Packet(7, 18, 0, 1, 1), .65f); p.Render(.65f);
            Check(previous.destroyed && Near(part.offset.x, 18), "prefab replacement resets pose");
            p.Receive(Packet(8, 16, 0, 2, 1), .7f); p.Render(.7f);
            Check(Near(part.offset.x, 16) && p.replicaBodyFrames[0].parts.Count == 2, "topology resets atomically");
            GameObject last = p.replicaBodyFrames[0].parts[1].sprite.gameObject;
            p.Receive(Packet(9, -1), .75f); p.Render(.75f);
            Check(last.destroyed && p.replicaBodyFrames[0].parts.Count == 1, "removed segment not interpolated");
            p.Receive(Packet(10, 0, 0, 0), .8f); p.Render(.8f);
            Check(p.replicaBodyFrames[0].parts.Count == 0, "empty body removes immediately");

            p = Ready(); p.Receive(Packet(uint.MaxValue, 0), 1); p.Render(1);
            p.Receive(Packet(1, 1), 1.05f); p.Render(1.05f);
            Check(p.replicaBodyFrames[0].sequence == 1, "sequence wrap accepted");
            part = p.replicaBodyFrames[0].parts[0];
            p.enemyStates[0].actor = Actor(); p.Render(1.06f);
            Check(part.sprite == null && p.replicaBodyFrames.Count == 0, "actor replacement drops old pose");
            p.Receive(Packet(2, -1), 1.1f); p.Render(1.1f);
            p.dead.Add(0); p.Render(1.11f);
            Check(p.replicaBodyFrames.Count == 0, "stored tombstone cannot draw");
            p.Receive(Packet(3, 1), 1.2f);
            Check(p.replicaBodyFrames.Count == 0, "late terminal cannot resurrect");
            p = Ready(); p.Receive(Packet(1, 0), 0); p.Render(0);
            part = p.replicaBodyFrames[0].parts[0];
            UnityEngine.Object.Destroy(p.enemyStates[0].actor);
            p.enemyStates[0].actor = Actor(); p.Render(.05f);
            Check(part.sprite == null && p.replicaBodyFrames.Count == 0, "destroyed actor replacement drops old pose");

            p = Ready(); p.Receive(Packet(1, 0), 0); p.Render(0);
            p.Receive(Packet(2, 2), .05f); p.Render(.05f);
            p.Receive(Packet(3, 4), .1f);
            p.Render(.4f);
            Check(Near(p.replicaBodyFrames[0].parts[0].offset.x, 4), "render stall resets pose");

            p = new EtgMultiplayerPlugin();
            for (int i = 0; i < 40; i++)
            {
                byte[] data = Packet(1, 0); data[12] = (byte)i; p.Receive(data, 0);
            }
            Check(p.replicaBodyFrames.Count == 32, "pending bounded");
            p.Render(11);
            Check(p.replicaBodyFrames.Count == 0, "missing head expires");
            p = Ready(); p.Receive(Packet(1, 0), 0); p.Render(0);
            p.DropAllReplicaBodyParts();
            Check(p.replicaBodyFrames.Count == 0, "world reset clears pose");
            p.IsClient = false; p.Receive(Packet(2, 1), .1f);
            Check(p.replicaBodyFrames.Count == 0, "host cannot replay");
            ContinuousMotion();
            // #318 jammed-replica-body-parts：节段是 Bashellisk 的原生 body sprite，黑化时也必须换材质。
            p = Ready();
            actor = p.enemyStates[0].actor;
            foreach (BashelliskSegment seg in actor.GetComponent<BashelliskHeadController>().segmentPrefabs)
                seg.sprite.renderer.material = new Material { shader = new Shader { name = "Sprites/Default" } };
            p.Receive(Packet(1, 0), 0); p.Render(0);
            ReplicaBodyPart plain = p.replicaBodyFrames[0].parts[0];
            var borrowed = actor.GetComponent<BashelliskHeadController>().segmentPrefabs[0].sprite.renderer.sharedMaterial;
            var owned = plain.sprite.renderer.sharedMaterial;
            Check(owned != borrowed, "segment owns a separate material");
            p.Receive(Packet(2, 0), .02f); p.Render(.02f);
            Check(plain.sprite.renderer.material.shader.name == "Sprites/Default", "segment keeps its own shader when not jammed");
            actor.blackPhantom = true;
            p.Receive(Packet(3, 0), .05f); p.Render(.05f);
            Check(plain.sprite.renderer.material.shader.name == "Brave/LitCutoutUberPhantom",
                "jammed segment uses the phantom shader");
            Check(plain.sprite.renderer.material.GetFloat("_ApplyFade") == 0f
                && plain.sprite.renderer.material.GetFloat("_PhantomGradientScale") == actor.BlackPhantomProperties.GradientScale
                && plain.sprite.renderer.material.GetFloat("_PhantomContrastPower") == actor.BlackPhantomProperties.ContrastPower,
                "jammed segment carries the native phantom parameters");
            Check(plain.sprite.usesOverrideMaterial, "jammed segment uses an override material like the native body sprites");
            actor.blackPhantom = false;
            p.Receive(Packet(4, 0), .1f); p.Render(.1f);
            Check(plain.sprite.renderer.material.shader.name == "Sprites/Default", "unjam restores the segment shader");

            // 换 prefab 重建：新视图必须重新捕获**自己**的原始 shader，
            // 否则解除黑化会把上一个 prefab 的 shader 回填到新精灵上。
            BashelliskHeadController headStub = actor.GetComponent<BashelliskHeadController>();
            headStub.segmentPrefabs[0].sprite.renderer.material = new Material { shader = new Shader { name = "Seg0/Default" } };
            headStub.segmentPrefabs[1].sprite.renderer.material = new Material { shader = new Shader { name = "Seg1/Default" } };
            actor.blackPhantom = true;
            p.Receive(Packet(5, 0, 0, 1, 1), .2f); p.Render(.2f);
            ReplicaBodyPart rebuilt = p.replicaBodyFrames[0].parts[0];
            Check(owned.destroyed && !borrowed.destroyed && borrowed.shader.name == "Sprites/Default", "replacement retires only segment material");
            Check(rebuilt.prefab == 1 && rebuilt.sprite.renderer.material.shader.name == "Brave/LitCutoutUberPhantom",
                "rebuilt segment is jammed with the new prefab view");
            actor.blackPhantom = false;
            p.Receive(Packet(6, 0, 0, 1, 1), .3f); p.Render(.3f);
            Check(rebuilt.sprite.renderer.material.shader.name == "Seg1/Default",
                "unjam after a prefab change restores the new sprite's own shader");
            Console.WriteLine("REPLICA-BODY-MOTION PASS checks=" + checks + " nativeUnityExecution=False");
        }
    }
}
public static class ReplicaBodyMotionTests
{
    public static int Main()
    {
        try { EtgMultiplayerPlugin.RunChecks(); return 0; }
        catch (Exception error) { Console.WriteLine(error.Message); return 1; }
    }
}
