using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace UnityEngine
{
    public class Object { public static void Destroy(Object value) { throw new NotSupportedException("Lute VFX destruction not exercised by source-flip fixture"); } }
    public class MonoBehaviour : Object { }
    public class GameObject : Object
    {
        public Transform transform = new Transform();
        public T GetComponent<T>() where T : class { throw new NotSupportedException("Lute VFX component not exercised by source-flip fixture"); }
    }
    public class Transform
    {
        public Vector3 position;
        public Transform parent;
        public Quaternion rotation, localRotation;
    }
    public class Renderer { public bool enabled = true; }
    public struct Quaternion
    {
        public float z;
        public static Quaternion identity { get { return new Quaternion(); } }
        public static Quaternion Euler(float x, float y, float z) { return new Quaternion { z = z }; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 operator +(Vector3 left, Vector3 right)
        { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
        public Vector2 normalized { get { return this / magnitude; } }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public static Vector2 operator *(Vector2 value, float scale) { return new Vector2(value.x * scale, value.y * scale); }
        public static Vector2 operator /(Vector2 value, float scale) { return new Vector2(value.x / scale, value.y / scale); }
        public static float Distance(Vector2 left, Vector2 right) { return (left - right).magnitude; }
        public static Vector2 Lerp(Vector2 left, Vector2 right, float amount) { return left + (right - left) * Mathf.Clamp(amount, 0f, 1f); }
    }
    public static class Mathf
    {
        public const float PI = (float)Math.PI, Deg2Rad = PI / 180f, Rad2Deg = 180f / PI;
        public static int Clamp(int value, int minimum, int maximum) { return Math.Max(minimum, Math.Min(maximum, value)); }
        public static float Clamp(float value, float minimum, float maximum) { return Math.Max(minimum, Math.Min(maximum, value)); }
        public static float Abs(float value) { return Math.Abs(value); }
        public static int Abs(int value) { return Math.Abs(value); }
        public static float Min(float left, float right) { return Math.Min(left, right); }
        public static int Min(int left, int right) { return Math.Min(left, right); }
        public static int Max(int left, int right) { return Math.Max(left, right); }
        public static float Sin(float value) { return (float)Math.Sin(value); }
        public static float Cos(float value) { return (float)Math.Cos(value); }
        public static float Atan2(float vertical, float horizontal) { return (float)Math.Atan2(vertical, horizontal); }
        public static float Round(float value) { return (float)Math.Round(value); }
        public static float Lerp(float left, float right, float amount) { return left + (right - left) * Clamp(amount, 0f, 1f); }
    }
    public static class Time { public static float unscaledTime = 10f, time; }
}

public class tk2dBaseSprite
{
    public bool FlipX, FlipY;
    public int spriteId, setCalls, depthCalls;
    public Transform transform = new Transform();
    public Renderer renderer = new Renderer();
    public tk2dSpriteCollectionData Collection;
    public void SetSprite(tk2dSpriteCollectionData collection, int sprite)
    {
        Collection = collection; spriteId = sprite; setCalls++;
    }
    public void UpdateZDepth() { depthCalls++; }
    public Vector2 WorldCenter { get { return transform.position; } }
    public float HeightOffGround;
    public void AttachRenderer(tk2dBaseSprite sprite) { throw new NotSupportedException("Lute attachment not exercised by source-flip fixture"); }
}
public class tk2dSpriteCollectionData { public object[] spriteDefinitions = new object[16]; }
public class tk2dSpriteAnimationFrame { public tk2dSpriteCollectionData spriteCollection; public int spriteId; }
public class tk2dSpriteAnimationClip
{
    public enum WrapMode { Loop, Once, Single, RandomFrame, PingPong, LoopSection }
    public string name;
    public int loopStart;
    public float fps = 10f;
    public WrapMode wrapMode;
    public tk2dSpriteAnimationFrame[] frames;
}
public class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
public class tk2dSpriteAnimator
{
    public tk2dSpriteAnimation Library;
    public tk2dSpriteAnimationClip CurrentClip;
    public int CurrentFrame;
}
public class SpeculativeRigidbody { public Vector2 Velocity; }
public class CompanionController : UnityEngine.Object { private GameObject m_luteOverheadVfx; }
public class AIActor : UnityEngine.Object
{
    public Transform transform = new Transform();
    public tk2dBaseSprite sprite;
    public tk2dSpriteAnimator spriteAnimator;
    public SpeculativeRigidbody specRigidbody;
    public T GetComponent<T>() where T : class { return null; }
}
public class PlayerOrbital : UnityEngine.Object
{
    private GameObject m_luteOverheadVfx;
    public tk2dBaseSprite sprite;
    public tk2dSpriteAnimator spriteAnimator;
    public Transform transform = new Transform();
}
public static class CompanionVectorExtensions
{
    public static Vector3 ToVector3ZisY(this Vector2 value) { return new Vector3(value.x, value.y, value.y); }
    public static Vector3 Quantize(this Vector3 value, float step)
    {
        return new Vector3((float)Math.Round(value.x / step) * step,
            (float)Math.Round(value.y / step) * step, (float)Math.Round(value.z / step) * step);
    }
}
public class PlayerController { public Vector2 CenterPosition; }
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer = new PlayerController();
}
public static class BraveTime { public static float ScaledTimeSinceStartup = 10f; }
public static class ResourceCache
{
    public static UnityEngine.Object Acquire(string name) { throw new NotSupportedException("Lute resource not exercised by source-flip fixture"); }
}
public static class SpawnManager
{
    public static GameObject SpawnVFX(GameObject prefab) { throw new NotSupportedException("Lute spawn not exercised by source-flip fixture"); }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class BabyDragunIdentity { public int ownerSlot; public uint companionKey; }
        private BabyDragunIdentity babyDragunHost, babyDragunView;
        private float companionStateTimer;
        private readonly Dictionary<int, Dictionary<uint, CompanionProxy>> companionProxies =
            new Dictionary<int, Dictionary<uint, CompanionProxy>>();
        private int companionStateRejected, companionDefinitionPending, hoverSourceDispatches;
        private uint fixtureSequence;
        private static int checks, failures;
        private static readonly tk2dSpriteCollectionData collection = new tk2dSpriteCollectionData();
        private static readonly tk2dSpriteAnimationClip[] resourceClips = {
            new tk2dSpriteAnimationClip { name = "junk_move_right", frames = new[] {
                new tk2dSpriteAnimationFrame { spriteCollection = collection, spriteId = 1 },
                new tk2dSpriteAnimationFrame { spriteCollection = collection, spriteId = 2 } } },
            new tk2dSpriteAnimationClip { name = "junk_move_left", frames = new[] {
                new tk2dSpriteAnimationFrame { spriteCollection = collection, spriteId = 3 },
                new tk2dSpriteAnimationFrame { spriteCollection = collection, spriteId = 4 } } }
        };

        private void ReadLocalCompanionHoverState(LocalCompanion entry) { hoverSourceDispatches++; }
        private bool TryCompanionAnchor(int slot, out Vector2 anchor) { anchor = Vector2.zero; return true; }
        private bool TryCompanionHoverAnchor(int slot, out Vector2 anchor) { anchor = Vector2.zero; return true; }
        private bool TryResolveCompanionPrefab(byte kind, string guid, int itemId, string variant, out GameObject prefab)
        {
            prefab = new GameObject(); return true;
        }
        private void BuildCompanionProxy(CompanionProxy proxy, GameObject prefab)
        {
            proxy.go = prefab;
            proxy.sprite = new tk2dBaseSprite { Collection = collection };
            proxy.clips = resourceClips;
        }
        private void BuildCompanionHoverProxy(CompanionProxy proxy)
        {
            proxy.go = new GameObject();
            proxy.sprite = new tk2dBaseSprite { Collection = collection };
        }
        private void DestroyCompanionProxy(Dictionary<uint, CompanionProxy> map, uint key, CompanionProxy proxy, string reason)
        {
            proxy.go = null; proxy.sprite = null; proxy.clip = null; proxy.clips = null;
            if (map != null) map.Remove(key);
        }
        private void SetCompanionProxyVisible(CompanionProxy proxy, bool visible)
        {
            proxy.visible = visible;
            if (proxy.sprite != null) proxy.sprite.renderer.enabled = visible;
        }
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) { failures++; Console.WriteLine("FAIL " + name); }
        }
        private static bool Near(float left, float right) { return Math.Abs(left - right) < 0.0001f; }

        private CompanionProxy SampleAndDeliver(bool flip, int clipIndex, int frameIndex, uint key, byte kind,
            bool visible = true)
        {
            var sprite = new tk2dBaseSprite { FlipX = flip, Collection = collection };
            sprite.renderer.enabled = visible;
            var animator = new tk2dSpriteAnimator {
                Library = new tk2dSpriteAnimation { clips = resourceClips },
                CurrentClip = resourceClips[clipIndex], CurrentFrame = frameIndex
            };
            UnityEngine.Object source = kind == CompanionKindActor
                ? (UnityEngine.Object)new AIActor { sprite = sprite, spriteAnimator = animator,
                    specRigidbody = new SpeculativeRigidbody { Velocity = new Vector2(-1f, 0f) } }
                : new PlayerOrbital { sprite = sprite, spriteAnimator = animator,
                    transform = new Transform { position = new Vector3(1f, 0f, 0f) } };
            var local = new LocalCompanion { target = source, kind = kind };
            ReadLocalCompanionState(local, kind);
            string label = "key=" + key + " kind=" + kind + " flip=" + flip;
            Check(((local.flags & CompanionsWire.FlagFlip) != 0) == flip, "capture actual flip " + label);
            Check(local.clip == clipIndex && local.frame == frameIndex, "capture actual clip/frame " + label);
            byte[] definition = kind == CompanionKindActor
                ? Encoding.ASCII.GetBytes("c6c8e59d0f5d41969c74e802c9d67d07") : BitConverter.GetBytes(100);
            var record = new byte[CompanionsWire.StateHeader + CompanionsWire.RecordHeaderSize + definition.Length];
            BitConverter.GetBytes(++fixtureSequence).CopyTo(record, 8);
            BitConverter.GetBytes(fixtureSequence * 120u).CopyTo(record, 22);
            int end = CompanionsWire.WriteRecord(record, CompanionsWire.StateHeader, key, (byte)(local.flags | CompanionsWire.FlagDefinition),
                kind, local.clip, local.frame, local.angle, definition, definition.Length, local.position.x, local.position.y);
            int parsedKey, parsedClip, parsedFrame, parsedAngle, defOffset, defLength, next;
            byte parsedFlags, parsedKind;
            bool parsed = CompanionsWire.TryReadRecord(record, CompanionsWire.StateHeader, out parsedKey, out parsedFlags, out parsedKind,
                out parsedClip, out parsedFrame, out parsedAngle, out defOffset, out defLength, out next);
            Check(parsed && end == next && next == record.Length, "production record roundtrip " + label);
            Check(unchecked((uint)parsedKey) == key && parsedKind == kind && parsedClip == clipIndex
                && parsedFrame == frameIndex, "record retains identity and clip/frame " + label);
            ApplyCompanionRecord(0, unchecked((uint)parsedKey), parsedFlags, parsedKind, parsedClip, parsedFrame,
                parsedAngle, record, defOffset, defLength);
            CompanionProxy proxy = companionProxies[0][key];
            Check(proxy.flip == flip, "receive source flip " + label);
            Check(proxy.clip == resourceClips[clipIndex] && proxy.frame == frameIndex, "receive source clip/frame " + label);
            return proxy;
        }

        public static int Main()
        {
            var plugin = new EtgMultiplayerPlugin();
            uint key = 1;
            foreach (bool sourceFlip in new[] { false, true })
            {
                foreach (int motionSign in new[] { -1, 1 })
                {
                    int clipIndex = motionSign < 0 ? 1 : 0;
                    CompanionProxy proxy = plugin.SampleAndDeliver(sourceFlip, clipIndex, 1, key++, CompanionKindActor);
                    proxy.pos = new Vector2(-2f * motionSign, 0f);
                    float previousX = proxy.pos.x;
                    plugin.DriveCompanionProxy(proxy, Vector2.zero, 0.01f);
                    string label = "source=" + sourceFlip + " motion=" + motionSign;
                    Check((proxy.pos.x - previousX) * motionSign > 0f && Near(proxy.pos.x, 0f), "sampled source position moves proxy " + label);
                    Check(proxy.flip == sourceFlip, "follower preserves received flip " + label);
                    Check(proxy.sprite.FlipX == sourceFlip, "render source flip not motion " + label);
                    Check(proxy.sprite.spriteId == resourceClips[clipIndex].frames[1].spriteId,
                        "render independent directional frame " + label);
                    Check(Near(proxy.go.transform.position.x, proxy.pos.x) && proxy.sprite.depthCalls == 1,
                        "root and depth still applied " + label);
                }
            }

            CompanionProxy sameFrame = plugin.SampleAndDeliver(false, 1, 1, key, CompanionKindActor);
            sameFrame.pos = new Vector2(3f, 0f);
            sameFrame.sprite.spriteId = 4; sameFrame.appliedFrame = 1;
            for (int tick = 0; tick < 3; tick++)
            {
                plugin.DriveCompanionProxy(sameFrame, Vector2.zero, 0.01f);
                Check(!sameFrame.sprite.FlipX && !sameFrame.flip, "same-frame left clip stays unmirrored tick=" + tick);
                Check(sameFrame.sprite.setCalls == 0, "same-frame avoids texture rebuild tick=" + tick);
            }
            sameFrame = plugin.SampleAndDeliver(true, 1, 1, key++, CompanionKindActor);
            sameFrame.pos = new Vector2(-3f, 0f);
            plugin.DriveCompanionProxy(sameFrame, Vector2.zero, 0.01f);
            Check(sameFrame.sprite.FlipX && sameFrame.sprite.setCalls == 0,
                "new source flip applies before same-frame return despite right motion");

            CompanionProxy catchUp = plugin.SampleAndDeliver(false, 1, 0, key++, CompanionKindActor);
            catchUp.pos = new Vector2(12f, 0f);
            plugin.DriveCompanionProxy(catchUp, Vector2.zero, 0.01f);
            Check(Near(catchUp.pos.x, 0f), "distant proxy returns to actual source sample");
            Check(!catchUp.flip && !catchUp.sprite.FlipX, "catch-up cannot add mirror to left clip");

            foreach (bool sourceFlip in new[] { false, true })
            {
                CompanionProxy stationary = plugin.SampleAndDeliver(sourceFlip, 0, 0, key++, CompanionKindActor);
                plugin.DriveCompanionProxy(stationary, Vector2.zero, 0.02f);
                Check(stationary.sprite.FlipX == sourceFlip && Near(stationary.pos.magnitude, 0f),
                    "stationary retains source flip=" + sourceFlip);
                CompanionProxy vertical = plugin.SampleAndDeliver(sourceFlip, 0, 0, key++, CompanionKindActor);
                vertical.pos = new Vector2(0f, -3f);
                plugin.DriveCompanionProxy(vertical, Vector2.zero, 0.02f);
                Check(vertical.sprite.FlipX == sourceFlip && vertical.pos.y > -3f,
                    "vertical retains source flip=" + sourceFlip);
                CompanionProxy warp = plugin.SampleAndDeliver(sourceFlip, 0, 0, key++, CompanionKindActor);
                warp.pos = new Vector2(31f, 0f);
                plugin.DriveCompanionProxy(warp, Vector2.zero, 0.02f);
                Check(warp.sprite.FlipX == sourceFlip && Near(warp.pos.magnitude, 0f),
                    "warp retains source flip=" + sourceFlip);
            }

            foreach (byte kind in new[] { CompanionKindOrbital, CompanionKindOrbitalUpgrade })
            {
                foreach (bool sourceFlip in new[] { false, true })
                {
                    CompanionProxy orbital = plugin.SampleAndDeliver(sourceFlip, 1, 0, key++, kind);
                    plugin.DriveCompanionProxy(orbital, Vector2.zero, 0.02f);
                    Check(orbital.sprite.FlipX == sourceFlip && orbital.orbitPhaseSet && !orbital.orbitSamplePending
                        && orbital.positionHistory.Count == 1
                        && Near(orbital.pos.x, 1f) && Near(orbital.pos.y, 0f),
                        "orbital source position drive preserves flip kind=" + kind + " source=" + sourceFlip);
                }
            }

            CompanionProxy hover = new CompanionProxy { key = key, kind = CompanionKindHover,
                go = new GameObject(), sprite = new tk2dBaseSprite { FlipX = true },
                flip = true, clip = resourceClips[1], hoverGunId = 100, hoverSpriteId = 5 };
            plugin.companionProxies[0][key] = hover;
            var hoverDefinition = new byte[CompanionsWire.HoverPoseLength];
            CompanionsWire.WriteHoverPose(hoverDefinition, 100, 5, 90f, 1.5f, -2.5f, 0,
                CompanionsWire.HoverCreatorKindWeapon);
            foreach (bool verticalFlip in new[] { true, false })
            {
                byte flags = (byte)(CompanionsWire.FlagDefinition | CompanionsWire.FlagVisible
                    | (verticalFlip ? CompanionsWire.FlagHoverYFlip : 0));
                plugin.ApplyCompanionRecord(0, key, flags, CompanionKindHover, 0, 0, 0,
                    hoverDefinition, 0, hoverDefinition.Length);
                plugin.DriveCompanionHoverProxy(hover, new Vector2(4f, 5f), 0.02f);
                Check(hover.sprite.FlipY == verticalFlip && hover.flip && hover.sprite.FlipX,
                    "hover keeps dedicated vertical flip=" + verticalFlip);
                Check(hover.clip == resourceClips[1] && Near(hover.pos.x, 5.5f) && Near(hover.pos.y, 2.5f)
                    && Near(hover.go.transform.rotation.z, 90f), "hover dispatch bypasses actor state=" + verticalFlip);
            }
            plugin.ReadLocalCompanionState(new LocalCompanion(), CompanionKindHover);
            Check(plugin.hoverSourceDispatches == 1, "hover source sampling retains separate boundary");
            Check(plugin.companionStateRejected == 0 && plugin.companionDefinitionPending == 0,
                "all fixture records parsed without rejected or pending identities");
            Console.WriteLine("COMPANION_SOURCE_FLIP_STATIC_CLR checks=" + checks + " failures=" + failures + " native=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
