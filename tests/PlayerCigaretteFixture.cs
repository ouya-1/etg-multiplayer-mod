using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Mono.Cecil;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        internal bool destroyed;
        internal float scheduledDestroy;
        public static implicit operator bool(Object value) { return value != null; }
        public static void Destroy(Object value, float delay) { value.scheduledDestroy = delay; }
        public static void Destroy(Object value)
        {
            value.destroyed = true;
            GameObject gameObject = value as GameObject;
            if (ReferenceEquals(gameObject, null)) return;
            gameObject.SetActive(false);
            foreach (Component component in gameObject.components) component.destroyed = true;
        }
        public static bool operator ==(Object left, Object right)
        {
            bool absentLeft = ReferenceEquals(left, null) || left.destroyed;
            bool absentRight = ReferenceEquals(right, null) || right.destroyed;
            return absentLeft || absentRight ? absentLeft == absentRight : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public class MonoBehaviour : Component { }
    public class GameObject : Object
    {
        public readonly string name;
        public int layer;
        public bool activeInHierarchy = true;
        public readonly Transform transform = new Transform();
        internal readonly List<Component> components = new List<Component>();
        public GameObject(string name) { this.name = name; }
        public void SetActive(bool active) { activeInHierarchy = active; }
        public void SetLayerRecursively(int value) { layer = value; }
        public T AddComponent<T>() where T : Component, new()
        {
            T component = new T { gameObject = this };
            components.Add(component);
            if (component is tk2dSprite) AddComponent<Renderer>();
            if (component is ParticleSystem) AddComponent<ParticleSystemRenderer>();
            return component;
        }
        public T GetComponent<T>() where T : class
        { return components.FirstOrDefault(component => component is T) as T; }
    }
    public class Transform
    {
        public Transform parent;
        public Vector3 position, eulerAngles, localScale = new Vector3(1f, 1f, 1f);
        public Vector3 lossyScale { get { return localScale; } }
        public Quaternion rotation { set { eulerAngles = value.value; } }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
    }
    public struct Quaternion
    {
        internal Vector3 value;
        public static Quaternion Euler(Vector3 value) { return new Quaternion { value = value }; }
    }
    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte red, byte green, byte blue, byte alpha) { r = red; g = green; b = blue; a = alpha; }
    }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float red, float green, float blue, float alpha) { r = red; g = green; b = blue; a = alpha; }
        public static Color black { get { return new Color(0f, 0f, 0f, 1f); } }
        public static Color Lerp(Color a, Color b, float t)
        { return new Color(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t, a.a + (b.a - a.a) * t); }
    }
    public static class Mathf
    {
        public static float Clamp01(float value) { return Math.Max(0f, Math.Min(1f, value)); }
        public static float SmoothStep(float from, float to, float value)
        { float fraction = Clamp01(value); return from + (to - from) * fraction * fraction * (3f - 2f * fraction); }
    }
    public class Texture : Object { public string name; }
    public class Shader : Object
    {
        public string name;
        public static implicit operator Shader(string name) { return new Shader { name = name }; }
    }
    public class Material : Object
    {
        public Shader shader;
        public Texture mainTexture;
        public Vector2 mainTextureScale = new Vector2(1f, 1f), mainTextureOffset;
        public int renderQueue = 3000;
        private Color overrideColor;
        public Material() { }
        public Material(Material basis) { CopyPropertiesFromMaterial(basis); }
        public void CopyPropertiesFromMaterial(Material basis)
        {
            shader = basis.shader; mainTexture = basis.mainTexture; renderQueue = basis.renderQueue;
            mainTextureScale = basis.mainTextureScale; mainTextureOffset = basis.mainTextureOffset;
            overrideColor = basis.overrideColor;
        }
        public Color GetColor(string property) { return overrideColor; }
        public void SetColor(string property, Color value) { overrideColor = value; }
    }
    public class Renderer : Component
    {
        public bool enabled = true;
        public int sortingLayerID, sortingOrder;
        public Material sharedMaterial;
        private bool ownsMaterial;
        public Material material
        {
            get
            {
                if (!ownsMaterial) { sharedMaterial = new Material(sharedMaterial); ownsMaterial = true; }
                return sharedMaterial;
            }
        }
    }
    public class ParticleSystemRenderer : Renderer
    {
        public int renderMode, alignment, sortMode;
        public float minParticleSize, maxParticleSize, normalDirection, sortingFudge;
        public Vector3 pivot;
    }
    public enum ParticleSystemSimulationSpace { Local, World, Custom }
    public sealed class ParticleSystem : Component
    {
        public sealed class MainModule
        {
            public bool playOnAwake = true;
            public int maxParticles = 1000, scalingMode;
            public ParticleSystemSimulationSpace simulationSpace = ParticleSystemSimulationSpace.World;
        }
        public sealed class EmissionModule { public bool enabled = true; }
        public sealed class ShapeModule { public bool enabled = true; }
        public readonly MainModule main = new MainModule();
        public readonly EmissionModule emission = new EmissionModule();
        public readonly ShapeModule shape = new ShapeModule();
        public bool paused;
        public float evaluatedSize = 0.06f;
        public Color32 evaluatedColor = new Color32(160, 159, 158, 41);
        public Particle[] particles = new Particle[0];
        public int GetParticles(Particle[] output) { Array.Copy(particles, output, particles.Length); return particles.Length; }
        public void SetParticles(Particle[] input, int count) { particles = input.Take(count).ToArray(); }
        public void Pause(bool children) { paused = true; }
        public void Stop(bool children) { paused = false; }
        public void Clear(bool children) { particles = new Particle[0]; }
        public struct Particle
        {
            public Vector3 position;
            public float startSize, rotation, startLifetime, remainingLifetime;
            public Color32 startColor;
            public uint randomSeed;
            public float GetCurrentSize(ParticleSystem system) { return system.evaluatedSize; }
            public Color32 GetCurrentColor(ParticleSystem system) { return system.evaluatedColor; }
        }
    }
    public static class Time { public static float unscaledTime; }
    public static class LayerMask { public static int NameToLayer(string name) { return 12; } }
}

public class tk2dBaseSprite : Component
{
    public enum SpriteMaterialOverrideMode { NONE, OVERRIDE_MATERIAL_SIMPLE, OVERRIDE_MATERIAL_COMPLEX }
}
public sealed class tk2dSprite : tk2dBaseSprite
{
    public int spriteId;
    public tk2dSpriteCollectionData Collection;
    public bool ignoresTiltworldDepth, IsPerpendicular, FlipX, FlipY;
    public float HeightOffGround;
    public Vector3 scale = new Vector3(1f, 1f, 1f);
    public Color32 color = new Color32(255, 255, 255, 255);
    public SpriteMaterialOverrideMode OverrideMaterialMode;
    public bool usesOverrideMaterial { set { OverrideMaterialMode = value ? SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_SIMPLE : SpriteMaterialOverrideMode.NONE; } }
    public Vector2 WorldCenter { get { return new Vector2(transform.position.x, transform.position.y); } }
    public Renderer renderer { get { return GetComponent<Renderer>(); } }
    public void SetSprite(tk2dSpriteCollectionData collection, int sprite)
    { Collection = collection; spriteId = sprite; renderer.sharedMaterial = collection.materialInsts[0]; }
    public void ForceRotationRebuild() { }
    public void UpdateZDepth() { transform.position = new Vector3(transform.position.x, transform.position.y, transform.position.y - HeightOffGround); }
}
public sealed class tk2dSpriteCollectionData
{
    public tk2dSpriteCollectionData inst { get { return this; } }
    public object[] spriteDefinitions = new object[500];
    public Material[] materialInsts = { new Material { shader = "tk2d/CutoutVertexColorTintableTilted",
        mainTexture = new Texture { name = "installed-cigarette-atlas--4685422255494667243" } } };
}
public sealed class tk2dSpriteAnimationFrame { public tk2dSpriteCollectionData spriteCollection; public int spriteId; }
public sealed class tk2dSpriteAnimationClip { public string name; public tk2dSpriteAnimationFrame[] frames; }
public sealed class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
public sealed class tk2dSpriteAnimator : Component
{
    public tk2dSpriteAnimation Library;
    public tk2dSpriteAnimationClip CurrentClip;
    public int CurrentFrame;
    public bool Playing = true;
    public int GetClipIdByName(string name) { return Array.FindIndex(Library.clips, clip => clip != null && clip.name == name); }
}
public sealed class CigaretteItem : Component { public GameObject smokeSystem; }
public sealed class PlayerController : Component { }
public sealed class SpawnObjectPlayerItem
{
    public int PickupObjectId = 203;
    public bool IsCigarettes = true, IsCurrentlyActive;
    public GameObject spawnedPlayerObject, objectToSpawn;
    private void DoSpawn(PlayerController user, float angleFromAim) { }
}
public static class PickupObjectDatabase
{
    public static SpawnObjectPlayerItem item;
    public static object GetById(int id) { return id == 203 ? item : null; }
}
public static class SpawnManager
{
    public static bool Despawn(GameObject instance)
    {
        foreach (Component component in instance.components)
        {
            var callback = component.GetType().GetMethod("OnDespawned", System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            if (callback != null) callback.Invoke(component, new object[0]);
        }
        instance.SetActive(false);
        return true;
    }
}
public sealed partial class GameManager
{
    public static readonly GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer;
    public bool IsLoadingLevel, IsFoyer;
    public readonly CigaretteDungeonBoundary Dungeon = new CigaretteDungeonBoundary();
}
public sealed class CigaretteDungeonBoundary
{
    public bool IsEndTimes;
    public readonly CigaretteTileBoundary tileIndices = new CigaretteTileBoundary();
}
public sealed class CigaretteTileBoundary { public bool PitAtPositionIsWater(Vector2 position) { return false; } }
public static class ShaderCache { public static Shader Acquire(string name) { return new Shader { name = name }; } }
public static class BraveTime { public static float DeltaTime = 0.0625f; }
public static class DepthLookupManager
{
    public enum GungeonSortingLayer { BACKGROUND }
    public static void AssignRendererToSortingLayer(Renderer renderer, GungeonSortingLayer layer) { renderer.sortingLayerID = 17; }
}
public sealed class PitFallPoint { }
public sealed class NPCCellKeyItem : Component { public bool IsBeingDestroyed; }
public class CigaretteDebrisBoundary : Component { public tk2dSprite sprite { get { return GetComponent<tk2dSprite>(); } } }
public partial class DebrisObject : CigaretteDebrisBoundary
{
    public Renderer m_renderer;
    public bool isFalling, animatePitFall;
    public Vector2 m_velocity;
    public float additionalHeightBoost;
    public readonly List<IEnumerator> routines = new List<IEnumerator>();
    private void StartCoroutine(IEnumerator routine) { routines.Add(routine); }
    private void StartAnimatedPitFall(PitFallPoint[] cells, Vector2 velocity) { throw new InvalidOperationException("Animated pitfall is outside this cigarette input."); }
    private void MaybeRespawnIfImportant() { }
    private IEnumerator HandleSplashDeath() { yield break; }
    public void EnterActualPitfall() { FallIntoPit(); }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class Peer { internal int assignedSlot; internal uint originBinding; internal PeerHandle handle; }
        private static EtgMultiplayerPlugin Instance;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private const float ProjectileSnapshotInterval = 0.05f;
        private bool IsClient, sessionStarted = true;
        private byte mySlot;
        private int hostFloorCounter = 2, myFloor = 2;
        private uint currentEnvelopeBinding, localBinding = 51;
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, int> playerItemPoofSeen = new Dictionary<int, int>(), kickableKickAudioSeen = new Dictionary<int, int>();
        private readonly Queue<int> playerItemPoofQueue = new Queue<int>(), kickableKickAudioQueue = new Queue<int>();
        private long playerItemPoofSendNotConnected, kickableKickAudioSendNotConnected;
        private sealed class KickablePending { internal int count; }
        private KickablePending kickableKickAudioPending;
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly List<PeerHandle> targets = new List<PeerHandle>();
        private readonly Guid session = Guid.Parse("12345678-1234-1234-1234-123456789012");
        private PeerHandle manualPeer;
        // Other presentations have no objects in this fixture. ClearRemotePlayers, the
        // cigarette slot cleanup, and the queues checked by CheckBatchDisconnect are real.
        private readonly HashSet<int> coopSignals = new HashSet<int>(); // Signals are outside the smoke fixture.
        private void ClearPlayerDownwellAfterImageSlot(int slot) { }
        private void ClearCompanionPetting() { }
        private void ClearPlayerBurnBurst() { }
        private void ClearPlayerCosmic() { }
        private void ClearPlayerBattleStandard() { }
        private void ClearPlayerRageFace() { }
        private void ClearPlayerJetpack() { }
        private void ClearGunLight() { }
        private void ClearTalkingGun() { }
        private void ClearBlackHolePresentation() { }
        private void ClearInstantSingleVisual() { }
        private void ClearCompatPersistentVisuals() { }
        private void ClearCompatProjectileImpactVfx() { }
        private void ClearCompatAttachedVfx() { }
        private void ResetCompatWorldPointVfxState(bool clearCache) { }
        private bool LocalVitalsReady() { return sessionStarted; }
        private Peer PlayerShotPeer(int slot) { Peer owner; return remotePlayers.TryGetValue(slot, out owner) ? owner : null; }
        private void SendWorldPacket(byte[] packet, PeerHandle target)
        { sent.Add(EnvelopeCodec.Write(packet, WireProtocol.ScopeFloor, (ushort)myFloor, 1, session, localBinding)); targets.Add(target); }
        private bool BroadcastWorldPacket(byte[] packet) { SendWorldPacket(packet, new PeerHandle()); return true; }
        private byte[] WrapPoseForOrigin(byte[] packet, ushort floor, uint binding)
        { return EnvelopeCodec.Write(packet, WireProtocol.ScopeFloor, floor, 1, session, binding); }
        private void SendTo(byte[] packet, PeerHandle target) { sent.Add(packet); targets.Add(target); }
        private static int checks, failures;
        private static void Check(bool condition, string label)
        { checks++; if (!condition) { failures++; Console.WriteLine("FAIL " + label); } }

        private static GameObject Source(int count, tk2dSpriteCollectionData collection)
        {
            var root = new GameObject("Cigarette");
            root.transform.position = new Vector3(12.5f, 7f, -1.25f);
            root.layer = 22;
            tk2dSprite sprite = root.AddComponent<tk2dSprite>();
            sprite.SetSprite(collection, 494);
            sprite.HeightOffGround = 0.75f;
            var clip = new tk2dSpriteAnimationClip { name = "cig_loosey_fling", frames = new tk2dSpriteAnimationFrame[4] };
            int[] sprites = { 496, 497, 494, 495 };
            for (int index = 0; index < 4; index++) clip.frames[index] = new tk2dSpriteAnimationFrame { spriteCollection = collection, spriteId = sprites[index] };
            tk2dSpriteAnimator animator = root.AddComponent<tk2dSpriteAnimator>();
            animator.Library = new tk2dSpriteAnimation { clips = new tk2dSpriteAnimationClip[50] };
            animator.Library.clips[49] = clip; animator.CurrentClip = clip; animator.CurrentFrame = 2;
            var smoke = new GameObject("CigSmokeTrail");
            smoke.transform.position = new Vector3(12.5f, 7.1f, -1.25f);
            smoke.transform.eulerAngles = new Vector3(-90f, 0f, 0f);
            ParticleSystem system = smoke.AddComponent<ParticleSystem>();
            system.GetComponent<ParticleSystemRenderer>().sharedMaterial = new Material { shader = "Sprites/Default" };
            system.particles = new ParticleSystem.Particle[count];
            for (int index = 0; index < count; index++)
                system.particles[index] = new ParticleSystem.Particle { position = new Vector3(index * 0.02f, index * 0.01f, 1.2f),
                    startSize = 0.1f, startColor = new Color32(161, 161, 161, 255), rotation = index,
                    startLifetime = 2.5f, remainingLifetime = 0.75f, randomSeed = (uint)(100 + index) };
            root.AddComponent<CigaretteItem>().smokeSystem = smoke;
            return root;
        }

        private static byte[] Inner(byte[] packet)
        {
            WireEnvelope envelope; string reason;
            Check(EnvelopeCodec.TryRead(packet, packet.Length, out envelope, out reason), "real envelope codec accepts floor-scoped sample");
            Check(envelope.Floor == 2 && envelope.SessionEpoch == 1 && envelope.OriginBindingId == 51, "real envelope keeps source binding floor and session");
            return packet.Skip(WireProtocol.EnvelopeSize).ToArray();
        }

        private static void Deliver(EtgMultiplayerPlugin sender, EtgMultiplayerPlugin observer, bool reverse)
        {
            var packets = sender.sent.Select(Inner).ToList();
            if (reverse) packets.Reverse();
            observer.currentEnvelopeBinding = sender.localBinding;
            foreach (byte[] packet in packets)
            {
                Check(packet.Length + WireProtocol.EnvelopeSize <= 1200 && PlayerCigaretteWire.Valid(packet, ProtocolRevision), "real fragment validator and 1200B transport budget");
                observer.ReceivePlayerCigarette(packet);
            }
            sender.sent.Clear(); sender.targets.Clear();
        }

        private static PlayerCigaretteVisual View(EtgMultiplayerPlugin plugin, uint instance, int slot = 1)
        { CigaretteView view; return plugin.cigaretteViews.TryGetValue(((ulong)slot << 32) | instance, out view) ? view.Visual : null; }

        private static void Sample(EtgMultiplayerPlugin sender, EtgMultiplayerPlugin observer)
        { Time.unscaledTime += 1f; sender.TickPlayerCigarette(); Deliver(sender, observer, true); }

        private static int Run(string mode, string gameRoot, string productPath, string selectedCase)
        {
            CheckNativeIl(gameRoot, productPath, mode);
            Time.unscaledTime = 0f;
            var sender = new EtgMultiplayerPlugin { IsClient = true, mySlot = 1 };
            var observer = new EtgMultiplayerPlugin();
            observer.remotePlayers[1] = new Peer { assignedSlot = 1, originBinding = 51 };
            GameManager.Instance.PrimaryPlayer = new GameObject("owner").AddComponent<PlayerController>();
            var collection = new tk2dSpriteCollectionData();
            if (selectedCase == "Pitfall") { CheckActualPitfall(collection); return Summary(); }
            if (selectedCase == "Disconnect") { CheckBatchDisconnect(collection); return Summary(); }
            GameObject first = Source(61, collection);
            GameObject second = Source(3, collection);
            var item = new SpawnObjectPlayerItem { objectToSpawn = Source(0, collection), spawnedPlayerObject = first };
            PickupObjectDatabase.item = item;
            Instance = sender;
            if (mode != "Original") PlayerCigaretteSpawnPostfix(item, GameManager.Instance.PrimaryPlayer);
            Check(sender.cigaretteSources.Count == 1 && ReferenceEquals(sender.cigaretteSources[0].Root, first), "captured actual spawn source and detached smoke");
            if (sender.cigaretteSources.Count == 0) return Summary();
            Check(ReferenceEquals(sender.cigaretteSources[0].Smoke.gameObject, first.GetComponent<CigaretteItem>().smokeSystem)
                && sender.cigaretteSources[0].Smoke.transform.parent == null, "captures detached reference instead of root child search");
            var other = new GameObject("other").AddComponent<PlayerController>();
            PlayerCigaretteSpawnPostfix(item, other);
            Check(sender.cigaretteSources.Count == 1, "source ownership follows actual local player");
            sender.TickPlayerCigarette();
            Check(sender.sent.Count > 1 && sender.sent.All(packet => packet[WireProtocol.EnvelopeSize + 4] == PlayerCigaretteWire.EventMessage), "birth event fragments are reliable lane candidates");
            Deliver(sender, observer, true);
            PlayerCigaretteVisual visual = View(observer, 1);
            Check(visual != null && visual.Root != null && visual.Smoke != null && visual.Smoke.particles.Length == 61, "observer consumes both root and independent smoke");
            if (visual == null || visual.Root == null || visual.Smoke == null) return Summary();
            Check(visual.Root.spriteId == 494 && visual.Root.transform.position.z == -1.25f
                && visual.Root.HeightOffGround == 0.75f && visual.Root.gameObject.layer == 22, "actual sprite phase world pose height and runtime layer");
            Check(visual.Root.GetComponent<tk2dSpriteAnimator>() == null && visual.Root.GetComponent<CigaretteItem>() == null
                && visual.Smoke.gameObject.components.Count == 2, "observer constructs visual components without native cigarette or debris controllers");
            Check(visual.Smoke.paused && !visual.Smoke.emission.enabled && !visual.Smoke.main.playOnAwake
                && visual.Smoke.GetComponent<ParticleSystemRenderer>().sharedMaterial.shader.name == "Sprites/Default", "paused particle presentation uses actual smoke material without local emission");
            Check(visual.Smoke.particles[60].randomSeed == 160 && Math.Abs(visual.Smoke.particles[60].position.x - 1.2f) < 0.00001f
                && visual.Smoke.particles[60].startColor.a == 41 && visual.Smoke.particles[60].startSize == 0.06f
                && visual.Smoke.particles[60].remainingLifetime == 0.75f, "actual per-particle pose evaluated alpha size seed and life survive transport");
            Check(visual.Smoke.transform.eulerAngles.x == -90f && visual.Smoke.transform.parent == null, "independent smoke keeps native transform and simulation space");
            tk2dSprite rootIdentity = visual.Root;
            ParticleSystem smokeIdentity = visual.Smoke;
            first.SetActive(false);
            first.GetComponent<CigaretteItem>().smokeSystem.SetActive(false);
            Sample(sender, observer);
            Check(ReferenceEquals(visual.Root, rootIdentity) && ReferenceEquals(visual.Smoke, smokeIdentity)
                && !visual.Root.renderer.enabled && !visual.Smoke.GetComponent<ParticleSystemRenderer>().enabled,
                "hiding does not end root or detached smoke identity");
            if (visual.Root == null || visual.Smoke == null) return Summary();
            first.SetActive(true);
            first.GetComponent<CigaretteItem>().smokeSystem.SetActive(true);
            Sample(sender, observer);
            Check(ReferenceEquals(visual.Root, rootIdentity) && ReferenceEquals(visual.Smoke, smokeIdentity)
                && visual.Root.renderer.enabled && visual.Smoke.GetComponent<ParticleSystemRenderer>().enabled,
                "reactivation restores the same source-bound visuals");
            first.transform.position = new Vector3(14f, 8f, -1.75f);
            first.GetComponent<CigaretteItem>().smokeSystem.GetComponent<ParticleSystem>().evaluatedColor = new Color32(160, 159, 158, 9);
            first.GetComponent<tk2dSprite>().spriteId = 495;
            first.GetComponent<tk2dSpriteAnimator>().CurrentFrame = 3;
            item.IsCurrentlyActive = false;
            Time.unscaledTime += 1f; sender.TickPlayerCigarette();
            Check(sender.sent.All(packet => packet[WireProtocol.EnvelopeSize + 4] == PlayerCigaretteWire.StateMessage), "unchanged lifecycle uses state fragments");
            Deliver(sender, observer, false);
            Check(visual.Root.spriteId == 495 && visual.Root.transform.position.x == 14f && visual.Smoke.particles.Length == 61, "inactive item preserves actual flying root and particles");
            Check(visual.Smoke.particles[0].startColor.a == 9, "actual source alpha changes continue after independent smoke detachment");
            first.GetComponent<tk2dSpriteAnimator>().Playing = false;
            ParticleSystem smoke = first.GetComponent<CigaretteItem>().smokeSystem.GetComponent<ParticleSystem>();
            smoke.emission.enabled = false;
            Sample(sender, observer);
            Check(visual.Root != null && visual.Root.spriteId == 495 && visual.Smoke != null && visual.Smoke.particles.Length == 61,
                "ground stop preserves root last frame and natural tail");
            item.spawnedPlayerObject = second;
            PlayerCigaretteSpawnPostfix(item, GameManager.Instance.PrimaryPlayer);
            Sample(sender, observer);
            Check(View(observer, 1) != View(observer, 2) && View(observer, 2).Smoke.particles.Length == 3,
                "normal repeated use keeps distinct actual instances");
            smoke.particles = new ParticleSystem.Particle[0];
            Time.unscaledTime = 10000f;
            sender.TickPlayerCigarette(); Deliver(sender, observer, false);
            Check(visual.Root != null && visual.Smoke != null && visual.Smoke.particles.Length == 0, "zero particles and arbitrary elapsed time do not invent retirement");
            SpawnManager.Despawn(smoke.gameObject);
            Sample(sender, observer);
            Check(visual.Root != null && visual.Smoke == null && View(observer, 2).Smoke != null && smoke != null,
                "real pooled smoke retirement leaves root and other instance intact");
            smoke.gameObject.SetActive(true);
            smoke.particles = new[] { new ParticleSystem.Particle { position = new Vector3(900f, 800f, 700f),
                startLifetime = 3f, remainingLifetime = 2f, randomSeed = 987 } };
            smoke.emission.enabled = true;
            Sample(sender, observer);
            Check(visual.Smoke == null && View(observer, 2).Smoke.particles.Length == 3,
                "reborrowed smoke cannot reattach the old source instance");
            GameObject borrower = Source(0, collection);
            borrower.GetComponent<CigaretteItem>().smokeSystem = smoke.gameObject;
            item.spawnedPlayerObject = borrower;
            PlayerCigaretteSpawnPostfix(item, GameManager.Instance.PrimaryPlayer);
            Sample(sender, observer);
            Check(View(observer, 3).Smoke.particles[0].randomSeed == 987 && visual.Smoke == null,
                "same pooled object can bind a later real spawn without reviving former instance");
            UnityEngine.Object.Destroy(second);
            Sample(sender, observer);
            Check(View(observer, 2).Root == null && View(observer, 2).Smoke != null, "root source retirement keeps independent trailing smoke");
            UnityEngine.Object.Destroy(first);
            Sample(sender, observer);
            Check(visual.Root == null && visual.Smoke == null, "real independent source terminals clear respective visuals");
            CheckWireAndRelay(sender, observer, item, collection);
            observer.ClearPlayerCigaretteSlot(1);
            Check(observer.cigaretteViews.Count == 0, "disconnect cleanup retires only owned slot");
            GameManager.Instance.IsLoadingLevel = true;
            sender.TickPlayerCigarette(); observer.TickPlayerCigarette();
            Check(sender.cigaretteSources.Count == 0 && observer.cigaretteViews.Count == 0, "normal floor teardown clears sources and partial assemblies");
            GameManager.Instance.IsLoadingLevel = false;
            CheckActualPitfall(collection);
            CheckBatchDisconnect(collection);
            return Summary();
        }

        private static void CheckActualPitfall(tk2dSpriteCollectionData collection)
        {
            Time.unscaledTime += 1f;
            var sender = new EtgMultiplayerPlugin { IsClient = true, mySlot = 1 };
            var observer = new EtgMultiplayerPlugin();
            observer.remotePlayers[1] = new Peer { assignedSlot = 1, originBinding = 51 };
            GameObject source = Source(3, collection);
            var item = new SpawnObjectPlayerItem { objectToSpawn = Source(0, collection), spawnedPlayerObject = source };
            PickupObjectDatabase.item = item;
            Instance = sender;
            PlayerCigaretteSpawnPostfix(item, GameManager.Instance.PrimaryPlayer);
            Sample(sender, observer);
            PlayerCigaretteVisual visual = View(observer, 1);
            Material basis = collection.materialInsts[0];
            DebrisObject debris = source.AddComponent<DebrisObject>();
            debris.m_renderer = source.GetComponent<tk2dSprite>().renderer;
            debris.EnterActualPitfall();
            Check(debris.isFalling && !ReferenceEquals(debris.m_renderer.sharedMaterial, basis)
                && Array.IndexOf(collection.materialInsts, debris.m_renderer.sharedMaterial) == -1,
                "actual extracted FallIntoPit creates the missing collection material instance");
            Check(debris.m_renderer.sharedMaterial.shader.name == PlayerCigaretteWire.PitfallShader
                && debris.m_renderer.sharedMaterial.renderQueue == 2450 && source.scheduledDestroy > 0f,
                "actual native pitfall assigns shader queue and its own delayed destruction");
            Check(debris.routines.Count == 1 && debris.routines[0].MoveNext(), "actual override fade coroutine provides first sampled color");
            Material actual = debris.m_renderer.sharedMaterial;
            float firstAlpha = actual.GetColor("_OverrideColor").a;
            ParticleSystem smoke = source.GetComponent<CigaretteItem>().smokeSystem.GetComponent<ParticleSystem>();
            smoke.particles[0].randomSeed = 901;
            smoke.evaluatedColor = new Color32(160, 159, 158, 33);
            Sample(sender, observer);
            Check(visual.Root != null && visual.Root.renderer.sharedMaterial.shader.name == PlayerCigaretteWire.PitfallShader
                && visual.Root.renderer.sharedMaterial.renderQueue == 2450,
                "actual pitfall shader and queue survive source wire and root presentation");
            Check(visual.Root.renderer.sharedMaterial.GetColor("_OverrideColor").a == firstAlpha
                && firstAlpha > 0.5f && firstAlpha < 1f,
                "actual override color is sampled without replacing its alpha by a fixed clock");
            Check(ReferenceEquals(visual.Root.renderer.sharedMaterial.mainTexture, actual.mainTexture)
                && visual.Root.renderer.sharedMaterial.mainTextureScale.x == actual.mainTextureScale.x
                && visual.Root.renderer.sharedMaterial.mainTextureOffset.y == actual.mainTextureOffset.y,
                "actual pitfall preserves original texture binding scale and offset");
            Check(visual.Smoke.particles[0].randomSeed == 901 && visual.Smoke.particles[0].startColor.a == 33,
                "actual pitfall frame advances independent smoke");
            debris.routines[0].MoveNext();
            smoke.particles[0].randomSeed = 902;
            Sample(sender, observer);
            Check(visual.Root.renderer.sharedMaterial.GetColor("_OverrideColor").a == actual.GetColor("_OverrideColor").a
                && actual.GetColor("_OverrideColor").a > firstAlpha && visual.Smoke.particles[0].randomSeed == 902,
                "actual native fade advances with independent smoke across later snapshots");
            collection.materialInsts = new[] { new Material { shader = basis.shader, mainTexture = new Texture { name = "distinct-atlas-binding-variant" } }, basis };
            actual.mainTextureScale = new Vector2(0.5f, 0.75f);
            actual.mainTextureOffset = new Vector2(0.125f, 0.25f);
            PlayerCigaretteWire.Frame captured = sender.CapturePlayerCigarette(sender.cigaretteSources[0]);
            Sample(sender, observer);
            Check(captured.Material == 1 && ReferenceEquals(visual.Root.renderer.sharedMaterial.mainTexture, basis.mainTexture)
                && visual.Root.renderer.sharedMaterial.mainTextureOffset.x == 0.125f,
                "instanced pitfall uses its actual atlas binding instead of material zero");
            Check(basis.shader.name == "tk2d/CutoutVertexColorTintableTilted" && basis.renderQueue == 3000
                && basis.GetColor("_OverrideColor").a == 0f, "root instance does not mutate installed collection material");
            captured = sender.CapturePlayerCigarette(sender.cigaretteSources[0]);
            captured.Material = ushort.MaxValue;
            captured.Particles[0].Seed = 999;
            observer.currentEnvelopeBinding = 51;
            foreach (byte[] packet in PlayerCigaretteWire.Encode(captured, ProtocolRevision, false)) observer.ReceivePlayerCigarette(packet);
            Check(visual.Smoke.particles[0].randomSeed == 999, "rejected root resource still consumes independent smoke");
            Check(observer.cigaretteViews[((ulong)1 << 32) | 1].Applied == captured.Sequence,
                "partial root presentation cannot leave the complete frame sequence unapplied");
            UnityEngine.Object.Destroy(source);
            Sample(sender, observer);
            Check(visual.Root == null && visual.Smoke != null, "actual pitfall root end does not retire detached smoke");
            observer.ClearPlayerCigarette(); sender.ClearPlayerCigarette();
        }

        private static void CheckBatchDisconnect(tk2dSpriteCollectionData collection)
        {
            var host = new EtgMultiplayerPlugin();
            var client = new EtgMultiplayerPlugin { IsClient = true, mySlot = 1, localBinding = 82 };
            client.remotePlayers[0] = new Peer { assignedSlot = 0, originBinding = 51 };
            client.remotePlayers[2] = new Peer { assignedSlot = 2, originBinding = 72 };
            GameObject hostSource = Source(3, collection);
            var item = new SpawnObjectPlayerItem { objectToSpawn = Source(0, collection), spawnedPlayerObject = hostSource };
            PickupObjectDatabase.item = item;
            Instance = host;
            PlayerCigaretteSpawnPostfix(item, GameManager.Instance.PrimaryPlayer);
            Sample(host, client);
            PlayerCigaretteVisual oldHostView = View(client, 1, 0);
            PlayerCigaretteWire.Frame teammate = host.CapturePlayerCigarette(host.cigaretteSources[0]);
            teammate.Slot = 2; teammate.Instance = 52;
            client.currentEnvelopeBinding = 72;
            foreach (byte[] packet in PlayerCigaretteWire.Encode(teammate, ProtocolRevision, true)) client.ReceivePlayerCigarette(packet);
            GameObject localSource = Source(2, collection);
            item.spawnedPlayerObject = localSource;
            Instance = client;
            PlayerCigaretteSpawnPostfix(item, GameManager.Instance.PrimaryPlayer);
            ParticleSystem hostSmoke = hostSource.GetComponent<CigaretteItem>().smokeSystem.GetComponent<ParticleSystem>();
            SpawnManager.Despawn(hostSmoke.gameObject);
            UnityEngine.Object.Destroy(hostSource);
            Time.unscaledTime += 1f; host.TickPlayerCigarette();
            Check(host.cigaretteSources.Count == 0 && host.sent.Count != 0 && oldHostView.Smoke != null,
                "disconnect input loses the final terminal after the actual source leaves its table");
            host.sent.Clear();
            client.playerItemPoofSeen[0] = 1; client.kickableKickAudioSeen[2] = 1;
            client.playerItemPoofQueue.Enqueue(1); client.kickableKickAudioQueue.Enqueue(1);
            client.kickableKickAudioPending = new KickablePending { count = 2 };
            client.ClearRemotePlayers();
            Check(client.remotePlayers.Count == 0 && client.cigaretteViews.Count == 0
                && oldHostView.Root == null && oldHostView.Smoke == null,
                "actual batch disconnect clears retired remote views");
            Check(client.cigaretteSources.Count == 1 && ReferenceEquals(client.cigaretteSources[0].Root, localSource)
                && client.cigaretteSources[0].Smoke != null && localSource.activeInHierarchy,
                "actual batch disconnect preserves local cigarette source and native objects");
            Check(client.playerItemPoofSeen.Count == 0 && client.kickableKickAudioSeen.Count == 0
                && client.playerItemPoofQueue.Count == 0 && client.kickableKickAudioQueue.Count == 0
                && client.playerItemPoofSendNotConnected == 1 && client.kickableKickAudioSendNotConnected == 3
                && client.kickableKickAudioPending == null, "actual batch disconnect preserves existing queue cleanup behavior");
            client.remotePlayers[0] = new Peer { assignedSlot = 0, originBinding = 99 };
            Time.unscaledTime += 1f; client.TickPlayerCigarette();
            Check(client.sessionStarted && client.cigaretteViews.Count == 0 && host.cigaretteSources.Count == 0,
                "recovery without a surviving old source cannot leave paused remote particles");
            client.ClearPlayerCigarette();
        }

        private static void CheckWireAndRelay(EtgMultiplayerPlugin sender, EtgMultiplayerPlugin observer,
            SpawnObjectPlayerItem item, tk2dSpriteCollectionData collection)
        {
            var frame = new PlayerCigaretteWire.Frame { Slot = 1, Instance = 99, Sequence = 100, SourceTick = 401,
                Flags = PlayerCigaretteWire.RootAlive | PlayerCigaretteWire.SmokeAlive,
                Root = new PlayerCigaretteWire.Pose { Scale = new Vector3(1f, 1f, 1f) },
                SpriteScale = new Vector3(1f, 1f, 1f), Sprite = 494, Clip = 49, AnimationFrame = 2,
                Particles = new[] { new PlayerCigaretteWire.Particle { StartLifetime = 3f, RemainingLifetime = 2f } } };
            byte[] valid = PlayerCigaretteWire.Encode(frame, ProtocolRevision, false)[0];
            var assembly = new PlayerCigaretteWire.Assembly();
            Check(assembly.Add(valid) != null && assembly.Add(valid) == null, "same sequence duplicates cannot replay a completed frame");
            byte[] shortPacket = valid.Take(valid.Length - 1).ToArray();
            Check(!PlayerCigaretteWire.Valid(shortPacket, ProtocolRevision), "truncated fragment rejected at external boundary");
            byte[] invalid = (byte[])valid.Clone();
            ProjectileWire.WriteSingle(invalid, PlayerCigaretteWire.HeaderSize + 20, float.NaN);
            Check(PlayerCigaretteWire.Valid(invalid, ProtocolRevision) && new PlayerCigaretteWire.Assembly().Add(invalid) == null, "complete body rejects invalid float before presentation");
            var direct = new PlayerCigaretteVisual(item.objectToSpawn);
            frame.Sprite = 600;
            Check(!direct.Apply(frame) && direct.Root == null, "wrong resource sprite rejected before visible construction");
            frame.Sprite = 494;
            frame.Particles = new PlayerCigaretteWire.Particle[1000];
            frame.Flags |= PlayerCigaretteWire.SmokeAlive;
            for (int index = 0; index < frame.Particles.Length; index++)
                frame.Particles[index] = new PlayerCigaretteWire.Particle { StartLifetime = 3f, RemainingLifetime = 2f };
            byte[][] fragmented = PlayerCigaretteWire.Encode(frame, ProtocolRevision, false);
            Check(fragmented.Length == 32 && fragmented.All(packet => PlayerCigaretteWire.Valid(packet, ProtocolRevision)), "authored maximum particle count fits 32 bounded fragments without truncation");
            assembly = new PlayerCigaretteWire.Assembly();
            for (int index = fragmented.Length - 1; index > 0; index--) Check(assembly.Add(fragmented[index]) == null, "incomplete particle frame never partially draws");
            Check(assembly.Add(fragmented[0]).Particles.Length == 1000, "out of order full particle frame reconstructs all particles");
            observer.peers[1] = observer.remotePlayers[1];
            observer.peers[2] = new Peer { assignedSlot = 2, originBinding = 72 };
            observer.currentEnvelopeBinding = 51;
            observer.HandlePlayerCigaretteUplink(valid, observer.remotePlayers[1]);
            Check(observer.sent.Count == 1, "host relay forwards only to other connected player");
            if (observer.sent.Count != 0) Inner(observer.sent[0]);
            observer.sent.Clear(); observer.targets.Clear();
            frame.Sequence = 102;
            observer.ReceivePlayerCigarette(PlayerCigaretteWire.Encode(frame, ProtocolRevision, false)[0]);
            frame.Sequence = 101; frame.Flags = PlayerCigaretteWire.RootAlive;
            frame.Particles = new PlayerCigaretteWire.Particle[0];
            observer.ReceivePlayerCigarette(PlayerCigaretteWire.Encode(frame, ProtocolRevision, true)[0]);
            Check(View(observer, 99).Smoke == null && View(observer, 99).Root != null,
                "reliable terminal survives a newer incomplete state frame");
            item.spawnedPlayerObject = Source(1, collection);
            PlayerCigaretteSpawnPostfix(item, GameManager.Instance.PrimaryPlayer);
            Sample(sender, observer);
            Check(View(observer, 4) != null && View(observer, 4).Smoke.particles.Length == 1, "later source starts cleanly after unrelated terminals");
            UnityEngine.Object.Destroy(item.spawnedPlayerObject.GetComponent<CigaretteItem>().smokeSystem);
            Sample(sender, observer);
            Check(View(observer, 4).Root != null && View(observer, 4).Smoke == null,
                "nonpooled actual smoke destruction keeps its root alive");
        }

        private static void CheckNativeIl(string gameRoot, string productPath, string mode)
        {
            using (var native = ModuleDefinition.ReadModule(Path.Combine(gameRoot, "EtG_Data/Managed/Assembly-CSharp.dll")))
            using (var product = ModuleDefinition.ReadModule(productPath))
            {
                TypeDefinition item = native.Types.Single(type => type.Name == "SpawnObjectPlayerItem");
                MethodDefinition spawn = item.Methods.Single(method => method.Name == "DoSpawn");
                Check(spawn.Parameters.Count == 2 && spawn.Parameters[0].ParameterType.Name == "PlayerController"
                    && spawn.Parameters[1].ParameterType.FullName == "System.Single", "shipping DoSpawn postfix binds exact native signature");
                Check(spawn.Body.Instructions.Any(instruction => instruction.Operand is FieldReference
                    && ((FieldReference)instruction.Operand).Name == "spawnedPlayerObject")
                    && Calls(spawn, "LootEngine", "DropItemWithoutInstantiating"), "shipping toss assigns actual spawned source and native debris result");
                TypeDefinition cigarette = native.Types.Single(type => type.Name == "CigaretteItem");
                MethodDefinition ground = cigarette.Methods.Single(method => method.Name == "OnHitGround");
                Check(Calls(ground, "BraveUtility", "EnableEmission") && Calls(ground, "tk2dSpriteAnimator", "Stop")
                    && ground.Body.Instructions.Any(instruction => instruction.Operand is FieldReference
                        && ((FieldReference)instruction.Operand).Name == "DestroyOnGrounded"), "shipping landing disables emission stops animation and conditions root destroy");
                MethodDefinition fall = native.Types.Single(type => type.Name == "DebrisObject").Methods.Single(method => method.Name == "FallIntoPit");
                Check(Calls(fall, "Renderer", "get_material") && Calls(fall, "Material", "set_renderQueue")
                    && Calls(fall, "Material", "set_shader") && Calls(fall, "DebrisObject", "FadeToOverrideColor")
                    && fall.Body.Instructions.Any(instruction => Equals(instruction.Operand, PlayerCigaretteWire.PitfallShader)),
                    "shipping FallIntoPit metadata confirms instanced material queue shader and fade input");
                TypeDefinition killer = native.Types.Single(type => type.Name == "ParticleKiller");
                MethodDefinition update = killer.Methods.Single(method => method.Name == "Update");
                Check(Calls(killer.Methods.Single(method => method.Name == "ForceInit"), "Transform", "set_parent")
                    && Calls(update, "ParticleSystem", "get_particleCount") && Calls(update, "SpawnManager", "Despawn"), "shipping detached smoke retires from actual particle count");
                TypeDefinition spawnManager = native.Types.Single(type => type.Name == "SpawnManager");
                MethodDefinition despawn = spawnManager.Methods.Single(method => method.Name == "Despawn" && method.Parameters.Count == 1);
                Check(despawn.ReturnType.FullName == "System.Boolean" && Calls(despawn, "Object", "Destroy")
                    && despawn.Body.Instructions.Any(instruction => instruction.Operand is MethodReference
                        && ((MethodReference)instruction.Operand).Name == "Despawn"),
                    "shipping despawn either pools or destroys and both are actual retirement");
                TypeDefinition plugin = product.Types.Single(type => type.Name == "EtgMultiplayerPlugin");
                if (mode == "Original")
                {
                    Check(!plugin.Methods.Any(method => method.Name == "PlayerCigaretteSpawnPostfix" || method.Name == "ReceivePlayerCigarette"),
                        "actual original product lacks cigarette source and consumer");
                    return;
                }
                MethodDefinition postfix = plugin.Methods.Single(method => method.Name == "PlayerCigaretteSpawnPostfix");
                MethodDefinition drop = plugin.Methods.Single(method => method.Name == "DropConnection");
                MethodDefinition bulk = plugin.Methods.Single(method => method.Name == "ClearRemotePlayers");
                Check(Calls(drop, "EtgMultiplayerPlugin", "ClearRemotePlayers") && Calls(drop, "EtgMultiplayerPlugin", "ClearGhosts")
                    && Calls(bulk, "EtgMultiplayerPlugin", "ClearPlayerCigaretteSlot")
                    && !Calls(bulk, "EtgMultiplayerPlugin", "ClearPlayerCigarette"),
                    "actual DropConnection bulk path reaches slot-only cigarette cleanup");
                Check(postfix.Parameters.Select(parameter => parameter.ParameterType.Name).SequenceEqual(new[] { "SpawnObjectPlayerItem", "PlayerController" }),
                    "compiled postfix uses real item and player types");
                MethodDefinition install = plugin.Methods.Single(method => method.Name == "InstallPlayerCigaretteHooks");
                TypeDefinition reference = product.Types.Single(type => type.Name == "PlayerCigarettePoolReference");
                Check(install.Body.Instructions.Any(instruction => Equals(instruction.Operand, "DoSpawn"))
                    && reference.Methods.Single(method => method.Name == "OnDespawned").Body.Instructions.Any(instruction =>
                        instruction.Operand is FieldReference && ((FieldReference)instruction.Operand).Name == "Smoke")
                    && !reference.Methods.Any(method => method.Name == "OnDisable"),
                    "compiled source releases pooled smoke only at real OnDespawned callback");
                TypeDefinition pool = native.GetTypes().Single(type => type.FullName == "PathologicalGames.PrefabPool");
                Check(pool.Methods.Any(method => method.Name == "DespawnInstance" && method.Body.Instructions.Any(instruction =>
                    Equals(instruction.Operand, "OnDespawned")) && Calls(method, "GameObject", "BroadcastMessage")),
                    "shipping pool broadcasts real retirement callback before reuse");
                string[] methods = { "PlayerCigaretteSpawnPostfix", "CapturePlayerCigarette", "TickPlayerCigarette", "ReceivePlayerCigarette" };
                Check(plugin.Methods.Where(method => methods.Contains(method.Name)).All(method => method.Body.Instructions.All(instruction =>
                {
                    MethodReference call = instruction.Operand as MethodReference;
                    return call == null || (call.DeclaringType.Name != "AkSoundEngine" && call.DeclaringType.Name != "HealthHaver"
                        && call.DeclaringType.Name != "DeadlyDeadlyGoopManager" && call.DeclaringType.Name != "LootEngine"
                        && call.Name != "DoEffect" && call.Name != "DoSpawn");
                })), "compiled observer closure never invokes native damage rewards ignition toss or sound");
            }
        }

        private static bool Calls(MethodDefinition method, string owner, string name)
        {
            return method.Body.Instructions.Any(instruction => instruction.Operand is MethodReference
                && ((MethodReference)instruction.Operand).DeclaringType.Name == owner && ((MethodReference)instruction.Operand).Name == name);
        }

        private static int Summary()
        { Console.WriteLine("PLAYER_CIGARETTE checks=" + checks + " failures=" + failures); return failures == 0 ? 0 : 1; }

        public static int Main(string[] arguments)
        {
            try { return Run(arguments[0], arguments[1], arguments[2], arguments[3]); }
            catch (Exception error) { Console.WriteLine(error); return 2; }
        }
    }
}
