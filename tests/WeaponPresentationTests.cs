using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        private static int nextInstanceId;
        private readonly int instanceId = ++nextInstanceId;
        public bool destroyQueued;
        public int GetInstanceID() { return instanceId; }
        public static void Destroy(Object value) { if (value != null) value.destroyQueued = true; }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public class GameObject : Object
    {
        public static readonly List<GameObject> Created = new List<GameObject>();
        public readonly Transform transform = new Transform();
        public string name;
        public bool activeInHierarchy = true;
        private readonly Dictionary<Type, Component> components = new Dictionary<Type, Component>();
        public GameObject(string name) { this.name = name; Created.Add(this); }
        public T AddComponent<T>() where T : Component, new()
        { var value = new T { gameObject = this }; components.Add(typeof(T), value); return value; }
        public T GetComponent<T>() where T : class
        { foreach (var item in components.Values) if (item is T) return item as T; return null; }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        { var result = new List<T>(); foreach (var item in components.Values) if (item is T) result.Add(item as T); return result.ToArray(); }
        public T GetComponentInChildren<T>(bool includeInactive) where T : class { return GetComponent<T>(); }
    }
    public class Transform
    {
        public Vector3 position; public Transform parent; public Quaternion localRotation;
        public Vector3 right { get { return new Vector3(1, 0, 0); } }
        public Quaternion rotation;
        public Vector3 localPosition, localScale, lossyScale;
        public Vector3 InverseTransformPoint(Vector3 value) { return value; }
        public Vector3 TransformPoint(Vector3 value) { return value; }
        public Transform Find(string name) { return null; }
        public int childCount { get { return 0; } }
        public Transform GetChild(int index) { return null; }
        public bool IsChildOf(Transform other)
        { for (Transform t = this; t != null; t = t.parent) if (t == other) return true; return false; }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
        public static Vector3 zero { get { return new Vector3(0, 0, 0); } }
        public static Vector3 one { get { return new Vector3(1, 1, 1); } }
        public float sqrMagnitude { get { return x * x + y * y + z * z; } }
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t) { return a + (b - a) * t; }
        public static Vector3 up { get { return new Vector3(0, 1, 0); } }
        public static Vector3 right { get { return new Vector3(1, 0, 0); } }
        public Vector3 WithZ(float value) { return new Vector3(x, y, value); }
        public static Vector3 operator *(Vector3 a, float f) { return new Vector3(a.x * f, a.y * f, a.z * f); }
        public static Vector3 operator *(float f, Vector3 a) { return new Vector3(a.x * f, a.y * f, a.z * f); }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z); }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
    }
    public struct Quaternion { public float z; public static Quaternion Euler(float x, float y, float z) { return new Quaternion { z = z }; }
        // sisyphus 裁定（2026-10-21，#221 窄修）：本票 charge 消费者产品代码引用的最小 stand-in 声明；不是产品逻辑。
        public static Quaternion identity { get { return new Quaternion(); } }
        public static Vector3 operator *(Quaternion q, Vector3 v) { return v; } }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static Color white { get { return new Color(1, 1, 1, 1); } }
        public static bool operator ==(Color x, Color y) { return x.r == y.r && x.g == y.g && x.b == y.b && x.a == y.a; }
        public static bool operator !=(Color x, Color y) { return !(x == y); }
        public override bool Equals(object other) { return other is Color && this == (Color)other; }
        public override int GetHashCode() { return r.GetHashCode() ^ g.GetHashCode() ^ b.GetHashCode() ^ a.GetHashCode(); }
    }
    public sealed class Renderer { public bool enabled = true; public Material material = new Material(); }
    public sealed class Material
    {
        public Color flat = new Color(0, 0, 0, 0);
        public bool HasProperty(string key) { return key == "_FlatColor"; }
        public Color GetColor(string key) { return flat; }
    }
    public class BoxCollider2D : Component { }
    public static class Time { public static int frameCount; public static float unscaledTime; public static float deltaTime; }
    // sisyphus 裁定（2026-10-21，#221 窄修）：原生 charge 时钟 BraveTime.DeltaTime 的最小 stand-in 声明；不是产品逻辑。
    public static class BraveTime { public static float DeltaTime; }
    // #218 窄修：远端弹壳/弹夹重建调用原生 debris 生成与触发；夹具无 Unity 运行时，
    // 用返回 null 的无声 stand-in 结束该路径（断言不覆盖 #218 原生表现）。
    public static class Random { public static float value; }
    public static class SpawnManager
    {
        public static GameObject SpawnDebris(GameObject prefab, Vector3 position, Quaternion rotation) { return null; }
    }
    public class ShellCasing : Component
    {
        public bool usesCustomTargetHeight;
        public float customTargetHeight;
        public void Trigger() { }
    }
    public class DebrisObject : Component
    {
        public void Trigger(Vector3 velocity, float torque) { }
    }
    public static class Mathf
    {
        public static float Abs(float value) { return Math.Abs(value); }
        public static int Clamp(int value, int min, int max) { return Math.Min(max, Math.Max(min, value)); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public const float Rad2Deg = 57.29578f;
        // sisyphus 裁定（2026-10-21，#221 窄修）：本票 charge 消费者产品代码引用的最小 stand-in 声明；不是产品逻辑。
        public const float Deg2Rad = 0.0174532924f;
        public static float Cos(float value) { return (float)Math.Cos(value); }
        public static float Sin(float value) { return (float)Math.Sin(value); }
        public static float Atan2(float y, float x) { return (float)Math.Atan2(y, x); }
        public static int Max(int a, int b) { return Math.Max(a, b); }
        public static float Max(float a, float b) { return Math.Max(a, b); }
        public static float Exp(float value) { return (float)Math.Exp(value); }
    }
    public static class Resources
    {
        public static readonly List<Object> Catalog = new List<Object>();
        public static int Reads;
        public static Object[] FindObjectsOfTypeAll(Type type) { Reads++; return Catalog.ToArray(); }
    }
}
public class tk2dSpriteDefinition
{
    public enum PhysicsEngine { Physics3D, Physics2D }
    public enum ColliderType { None, Box, Mesh }
    public PhysicsEngine physicsEngine;
    public ColliderType colliderType;
    // #215 窄修：LogRemoteGun 的提取 span 读取 def.name（产品原样），这里补最小字段。
    public string name;
}
public class tk2dSpriteCollectionData : UnityEngine.Object
{
    public string spriteCollectionName;
    public tk2dSpriteDefinition[] spriteDefinitions;
}
public class tk2dBaseSprite : Component
{
    public static bool ThrowSet, ThrowDepth;
    public static int SetCalls, CollisionBuilds;
    public tk2dSpriteCollectionData Collection;
    public int spriteId;
    public bool FlipY;
    public Color color = Color.white;
    public readonly Renderer renderer = new Renderer();
    public void SetSprite(tk2dSpriteCollectionData data, int id)
    {
        SetCalls++;
        if (ThrowSet) throw new InvalidOperationException("sprite-build-injected");
        if (data == null || data.spriteDefinitions == null || id < 0 || id >= data.spriteDefinitions.Length
            || data.spriteDefinitions[id] == null) throw new InvalidOperationException("sprite-definition-invalid");
        Collection = data; spriteId = id;
        if (data.spriteDefinitions[id].physicsEngine == tk2dSpriteDefinition.PhysicsEngine.Physics2D
            && data.spriteDefinitions[id].colliderType == tk2dSpriteDefinition.ColliderType.Box)
        { CollisionBuilds++; if (GetComponent<BoxCollider2D>() == null) gameObject.AddComponent<BoxCollider2D>(); }
    }
    public void UpdateZDepth() { if (ThrowDepth) throw new InvalidOperationException("depth-update-injected"); }
}
public class tk2dSprite : tk2dBaseSprite { }
public class tk2dSpriteAnimator : Component
{
    public tk2dSpriteAnimation Library;
    public string PlayingClip;
    public bool IsPlaying(string clip) { return PlayingClip != null && PlayingClip == clip; }
    public tk2dSpriteAnimationClip GetClipByName(string name)
    {
        if (Library == null || Library.clips == null) return null;
        foreach (object entry in Library.clips)
        {
            tk2dSpriteAnimationClip clip = entry as tk2dSpriteAnimationClip;
            if (clip != null && clip.name == name) return clip;
        }
        return null;
    }
}
public class tk2dSpriteAnimation { public object[] clips; }
public class tk2dSpriteAnimationClip { public string name; public float fps; }
public class Gun : UnityEngine.Object
{
    public tk2dBaseSprite sprite;
    public int DefaultSpriteID;
    public bool PreventOutlines;
    public int PickupObjectId;
    public readonly Transform transform = new Transform();
    public Transform barrelOffset;
    public bool IsFiring, IsReloading, IsCharging, IsPreppedForThrow, DidTransformGunThisFrame;
    public bool IsHeroSword, IsTrickGun;
    public tk2dSpriteAnimator spriteAnimator;
    public string shootAnimation;
    public string reloadAnimation, emptyReloadAnimation;
    public float AdjustedReloadTime;
    public string gunSwitchGroup;
    public bool isAudioLoop;
    public bool preventRotation;
    public bool usesContinuousMuzzleFlash;
    public VFXPool muzzleFlashEffects;
    public GameObject shellCasing, clipObject;
    public int shellsToLaunchOnReload, reloadShellLaunchFrame, clipsToLaunchOnReload, reloadClipLaunchFrame;
    public object CurrentOwner;
    public ProjectileVolleyData Volley;
    public ProjectileModule DefaultModule;
    public tk2dBaseSprite GetSprite() { return sprite; }
    public T GetComponent<T>() where T : class { return spriteAnimator as T; }
}
public class Projectile : Component { }
// #222 窄修：GunPresentation 的远程枪口池只读取/包装这几项；夹具给最小声明（不复制产品行为）。
// #222 窄修：远程枪口循环音走 WWise；夹具只给无副作用的最小 API 声明（记录为边界，不复制音频行为）。
public enum AKRESULT { AK_Success, AK_Fail }
public static class AkSoundEngine
{
#if CONTINUOUS_MUZZLE
    public static int ShotPosts, LoopStops, PlayingStops;
#endif
    public static void SetObjectPosition(GameObject gameObject, Transform transform) { }
    public static AKRESULT RegisterGameObj(GameObject gameObject) { return AKRESULT.AK_Success; }
    public static void SetSwitch(string switchGroup, string switchValue, GameObject gameObject) { }
    public static uint PostEvent(string eventName, GameObject gameObject)
    {
#if CONTINUOUS_MUZZLE
        if (eventName == "Play_WPN_gun_shot_01") return (uint)++ShotPosts;
        if (eventName == "Stop_WPN_gun_loop_01") LoopStops++;
#endif
        return 0u;
    }
    public static void UnregisterGameObj(GameObject gameObject) { }
    public static void StopPlayingID(uint playingId)
    {
#if CONTINUOUS_MUZZLE
        PlayingStops++;
#endif
    }
}
public enum VFXPoolType { None, Muzzle, Single = 4 }
public class VFXComplex { public object[] effects; }
public class VFXPool
{
    public VFXPoolType type;
    public VFXComplex[] effects;
#if CONTINUOUS_MUZZLE
    public static int Created, SpawnCalls, DestroyCalls;
    public int spawns, destroys;
    public Transform lastParent;
    public VFXPool() { Created++; }
#endif
    public void SpawnAtPosition(Vector3 position, float zRotation, Transform parent, Vector2 first, Vector2 second, float depthOffset, bool flag)
    {
#if CONTINUOUS_MUZZLE
        SpawnCalls++; spawns++; lastParent = parent;
#endif
    }
    public void DestroyAll()
    {
#if CONTINUOUS_MUZZLE
        DestroyCalls++; destroys++;
#endif
    }
    // sisyphus 裁定（2026-10-21，#221 窄修）：本票 charge 消费者产品代码引用的最小 stand-in 声明；不是产品逻辑。
    public void ToggleRenderers(bool value) { }
}
public class ProjectileModule
{
    public Projectile projectile;
    public enum ShootStyle { Projectile, Beam, Charged, SemiAutomatic }
    public ShootStyle shootStyle;
    public Projectile GetCurrentProjectile() { return projectile; }
    // sisyphus 裁定（2026-10-21，#221 窄修）：本票 charge 消费者产品代码引用的最小 stand-in 声明；不是产品逻辑。
    public List<ChargeProjectile> chargeProjectiles = new List<ChargeProjectile>();
    public ChargeProjectile GetChargeProjectile(float elapsed) { return chargeProjectiles.Count > 0 ? chargeProjectiles[0] : null; }
    public class ChargeProjectile
    {
        public bool UsesVfx;
        public VFXPool VfxPool;
        public bool DelayedVFXDestruction;
    }
}
public class ProjectileVolleyData { public List<ProjectileModule> projectiles = new List<ProjectileModule>(); }
public class PlayerController : Component
{
    public Gun CurrentGun;
    public Gun CurrentSecondaryGun;
    public Vector3 CenterPosition;
    public Vector2 unadjustedAimPoint;
    public bool IsDodgeRolling;
    public int characterIdentity;
    public tk2dBaseSprite sprite;
    public Color CurrentOverrideColor = new Color(1, 1, 1, 0);
}
public class PlayerSpaceshipController : PlayerController
{
    private float m_aimAngle;
}
namespace HarmonyLib
{
    public static class AccessTools
    {
        public static System.Reflection.FieldInfo Field(Type type, string name)
        {
            return type.GetField(name, System.Reflection.BindingFlags.Public
                | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.Static);
        }
    }
}
public class GameManager
{
    public static GameManager Instance;
    public static bool AUDIO_ENABLED = true;
    public PlayerController PrimaryPlayer;
    public bool IsLoadingLevel;
}
public static class PickupObjectDatabase
{
    public static readonly Dictionary<int, Gun> Guns = new Dictionary<int, Gun>();
    public static int Reads;
    public static object GetById(int id) { Reads++; Gun gun; return Guns.TryGetValue(id, out gun) ? gun : null; }
}
namespace EtgMultiplayer
{
    internal sealed class PlayerShotAfterImage { }

    public partial class EtgMultiplayerPlugin
    {
        private void WriteDeathPresentation(byte[] packet, PlayerController player) { }
        private static void IngestDeathPresentation(Peer peer, byte[] packet) { }
        private static void ApplyRemoteHollowPresentation(RemotePresentation state, tk2dBaseSprite body,
            bool hollow, bool visible) { }
        private static void ReleaseRemoteHollowPresentation(RemotePresentation state) { }
        private const byte ProtocolRevision = /* REVISION */121, MsgWeaponDescriptorRequest = 0x15;
        private const int PacketSize = 24, Magic = 0x47544d50;
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, GameObject> ghosts = new Dictionary<int, GameObject>();
        private readonly List<string> logs = new List<string>();
        private sealed class FixturePickupWireMap
        {
            public int ToWirePickupId(int localId, bool gunOnly) { return localId; }
            public int FromWirePickupId(int wireId, bool gunOnly) { return wireId; }
            public Gun ShadowGun(int localId)
            {
                Gun gun;
                return PickupObjectDatabase.Guns.TryGetValue(localId, out gun) ? gun : null;
            }
        }
        private readonly FixturePickupWireMap pickupWireMap = new FixturePickupWireMap();
        private int sends;
        private readonly List<byte[]> outbound = new List<byte[]>();
        private const int MaxPeers = 4;
        private const byte MsgWeaponDescriptor = 0x18;
        private const float PeerTimeout = 10;
        private bool sessionStarted = true, IsClient, hosting = true, HasManualPeer;
        private PastSceneWire.ViewFlags pastSceneViewFlags = PastSceneWire.ViewFlags.None;
        private int myFloor = 1, hostFloorCounter = 1;
        private Guid wireSessionId = Guid.NewGuid();
        private uint sessionEpoch = 1, localOriginBinding = 55;
        // #215 窄修：LocalOriginBinding 定义在产品的 EtgMultiplayerIdentity.cs（不在本夹具提取的
        // Weapons.cs span 内），这里给最小 stand-in 使已有断言可编译运行；不复制产品逻辑。
        private uint LocalOriginBinding() { return localOriginBinding; }
        // #218 窄修：产品协程（remote shell/clip 重建）在夹具无 Unity 运行时执行，用无声
        // stand-in 满足编译；该夹具断言不覆盖 #218 行为，实机由 native 门覆盖。
        private object StartCoroutine(IEnumerator routine) { return null; }
        // #215 窄修（sisyphus 裁定 = 方案 A 最小 stand-in）：本票在 Weapons.cs 新增的接收端
        // 操作记录只会被已提取的既有 span 调用（IngestWeaponFooter/UpdateRemoteGunVisual/
        // Dispose*/Prune）。该夹具只编译既有 span、其断言也不覆盖新行为，故用无声 stand-in
        // 满足编译；新逻辑由 compile 槽的真实产品产物覆盖，不在此复制实现。
        // #218 窄修：产品 Mod.cs 的 ConfigEntry<float> cfgSendRateHz 被 Weapons.cs span 引用，
        // 本夹具不提取 Mod.cs（BepInEx 类型不可用），用最小 stand-in 提供 20Hz 默认值。
        private sealed class ConfigEntry<T> { public T Value; }
        private readonly ConfigEntry<float> cfgSendRateHz = new ConfigEntry<float> { Value = 20f };
        private long remoteGunOperationResets;
        private readonly Dictionary<int, RemoteGunOperation> remoteGunOperations =
            new Dictionary<int, RemoteGunOperation>();
        private sealed class RemoteGunOperation { }
        private void IngestRemoteGunOperation(Peer peer) { }
        private void ConsumeRemoteGunOperation(Peer peer) { }
        private void PruneRemoteGunOperations() { }
        private static void RestoreRemoteGhostFormMaterial(RemotePresentation presentation) { }
        private byte mySlot;
        private PeerHandle manualPeer;
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly List<byte[]> relays = new List<byte[]>();
        private struct PeerHandle : IEquatable<PeerHandle>
        {
            public int id;
            public bool IsValid { get { return id != 0; } }
            public bool Equals(PeerHandle other) { return id == other.id; }
            public override bool Equals(object other) { return other is PeerHandle && Equals((PeerHandle)other); }
            public override int GetHashCode() { return id; }
        }
        private void SendWorldPacket(byte[] data, PeerHandle target) { relays.Add(data); }
        private sealed partial class Peer
        {
            public bool remoteHollow, remotePetting;
            public int assignedSlot = 1;
            public uint originBinding = 77;
            public float lastRx;
            public bool hasPoseSeq = true, hasPos = true, hasIdentity = true, remoteBodyHidden, remoteStealthed, remoteMetalSkin;
            public uint poseSeq = 1;
            public int floor = 1;
            public float lastPacketTime = 10;
            public PeerHandle handle = new PeerHandle { id = 1 };
            public ushort remoteGunId, remoteGunSprite, remoteGunAngle, remoteOperationId;
            public byte remoteGunState, remotePhase, remoteOperationFlags;
            public uint remoteMuzzleOverrideAddress;
            public Vector2 remoteGunOffset;
            public bool presGunPlayed;
            public ushort presGunId, presGunAngle;
            public Vector2 presGunOffset;
            public Color remoteOverrideColor, remoteFlatColor;
            public bool hasRemoteOverrideColor, hasRemoteFlatColor, remoteGunGated;
            public float lastDescriptorRequestAt = -1000;
        }
        private void ReleasePlayerCosmicBody(int slot) { }
        private bool verboseLogs = true;
        private void LogBoth(string text) { logs.Add(text); }
        private bool BroadcastWorldPacket(byte[] data) { sends++; outbound.Add((byte[])data.Clone()); return true; }
        private static tk2dSpriteCollectionData Atlas(string name)
        {
            var data = new tk2dSpriteCollectionData { spriteCollectionName = name,
                spriteDefinitions = new[] { new tk2dSpriteDefinition(), new tk2dSpriteDefinition(),
                    new tk2dSpriteDefinition(), new tk2dSpriteDefinition() } };
            Resources.Catalog.Add(data); return data;
        }
        private static void Register(ushort id, tk2dSpriteCollectionData atlas)
        {
            var sprite = new GameObject("native-prefab").AddComponent<tk2dSprite>();
            sprite.SetSprite(atlas, 0); PickupObjectDatabase.Guns[id] = new Gun { sprite = sprite, PickupObjectId = id };
        }
        private static byte[] Footer(ushort gun, ushort frame, byte phase = 0, byte state = 0)
        {
            var data = new byte[WeaponFooterOffset + WeaponFooterSize];
            data[WeaponFooterOffset] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(gun), 0, data, WeaponFooterOffset + 1, 2);
            Array.Copy(BitConverter.GetBytes(frame), 0, data, WeaponFooterOffset + 3, 2);
            WriteQuantised(data, WeaponFooterOffset + 8, 1.5f);
            WriteQuantised(data, WeaponFooterOffset + 10, -.5f);
            data[WeaponPhaseOffset] = phase; data[WeaponFooterOffset + 7] = state;
            data[OverrideColorOffset] = 51; data[OverrideColorOffset + 3] = 153;
            data[FlatColorOffset] = 255; data[FlatColorOffset + 3] = 178;
            return data;
        }
        private static byte[] Descriptor(ushort gun, tk2dSpriteCollectionData atlas, ushort revision = 1, ushort baseFrame = 0)
        {
            var data = new byte[WeaponDescriptorSize];
            BitConverter.GetBytes(Magic).CopyTo(data, 0);
            data[4] = MsgWeaponDescriptor; data[5] = 1;
            data[6] = ProtocolRevision;
            // #225: a gun record must name a gun kind and carry the explicit absent-secondary
            // sentinel; zero-filled padding is a refused record, not an empty secondary.
            data[7] = WeaponDescriptorKindGun;
            Array.Copy(BitConverter.GetBytes(NoRemoteGun), 0, data, 40, 2);
            Array.Copy(BitConverter.GetBytes(revision), 0, data, 8, 2);
            Array.Copy(BitConverter.GetBytes(gun), 0, data, 10, 2);
            Array.Copy(BitConverter.GetBytes(baseFrame), 0, data, 12, 2);
            Array.Copy(BitConverter.GetBytes(CollectionHash(atlas)), 0, data, 14, 2);
            WriteQuantised(data, 18, .75f);
            BitConverter.GetBytes((uint)(Time.unscaledTime * 1000)).CopyTo(data, 28);
            BitConverter.GetBytes(1).CopyTo(data, 32);
            BitConverter.GetBytes(77u).CopyTo(data, 36);
            return data;
        }
        private sealed class Rig
        {
            public readonly EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            public readonly Peer peer = new Peer();
            public readonly GameObject ghost = new GameObject("body");
            public readonly tk2dSpriteCollectionData atlas = Atlas("gun-atlas");
            public Rig(bool descriptor = true)
            {
                Register(10, atlas); ghost.transform.position = new Vector3(20, 30, 1);
                p.remotePlayers[1] = peer; p.ghosts[1] = ghost;
                p.IngestWeaponFooter(peer, Footer(10, 2));
                if (descriptor) p.IngestWeaponDescriptor(peer, Descriptor(10, atlas));
            }
            public void Draw() { p.UpdateRemoteGunVisual(peer, ghost); }
            public tk2dBaseSprite Sprite { get { return p.remoteGunVisuals[1].sprite; } }
            public bool Present { get { RemoteGunVisual v; return p.remoteGunVisuals.TryGetValue(1, out v) && v.go != null; } }
        }
        private static int checks, failures;
        private static void Case(string name, Func<bool> run)
        {
            Resources.Catalog.Clear(); Resources.Reads = 0; GameObject.Created.Clear();
            PickupObjectDatabase.Guns.Clear(); PickupObjectDatabase.Reads = 0;
            tk2dBaseSprite.ThrowSet = false; tk2dBaseSprite.ThrowDepth = false;
            tk2dBaseSprite.SetCalls = 0; tk2dBaseSprite.CollisionBuilds = 0;
            Time.unscaledTime = 10;
            GameManager.Instance = null;
            bool passed;
            try { passed = run(); }
            catch (Exception e) { Console.WriteLine("CASE_ERROR " + name + " " + e); passed = false; }
            checks++; if (!passed) failures++;
            Console.WriteLine((passed ? "PASS " : "FAIL ") + name);
        }
        private static bool Near(float a, float b) { return Math.Abs(a - b) < .001f; }
        private static void RemoteGunLogModeCases()
        {
            Case("quiet gun draw leaves diagnostic log and throttle untouched", delegate {
                var r = new Rig();
                r.p.verboseLogs = false;
                r.Draw();
                return r.Present && r.Sprite.spriteId == 2 && r.p.logs.Count == 0 && r.p.remoteGunLogAt.Count == 0;
            });
            Case("verbose gun draw emits one throttled REMOTE-GUN diagnostic", delegate {
                var r = new Rig();
                r.p.verboseLogs = true;
                r.Draw(); r.Draw();
                return r.Present && r.Sprite.spriteId == 2 && r.p.logs.Count == 1
                    && r.p.logs[0].StartsWith("REMOTE-GUN slot=1 gunId=10 spriteId=2 ", StringComparison.Ordinal)
                    && r.p.logs[0].EndsWith(" reason=drawn", StringComparison.Ordinal);
            });
        }
        private static void WeaponLifetimeCases()
        {
            Action<Rig>[] retire = {
                r => r.p.remotePlayers[1] = new Peer(),
                r => r.peer.originBinding++,
                r => r.p.sessionEpoch++,
                r => r.p.wireSessionId = Guid.NewGuid(),
                r => r.p.hostFloorCounter++,
                r => r.p.sessionStarted = false,
                r => r.p.ghosts[1] = new GameObject("replacement-body")
            };
            for (int i = 0; i < retire.Length; i++)
            {
                var change = retire[i];
                Case("prune retires weapon namespace or body lease " + i, delegate {
                    var r = new Rig(); r.Draw(); var old = r.Sprite;
                    change(r); r.p.PruneRemoteGunVisuals();
                    return !r.Present && old.gameObject.destroyQueued && !old.renderer.enabled;
                });
            }
            Case("body replacement draws fresh weapon and hides deferred old one", delegate {
                var r = new Rig(); r.Draw(); var old = r.Sprite;
                var body = new GameObject("replacement-body");
                r.p.ghosts[1] = body; r.p.UpdateRemoteGunVisual(r.peer, body);
                return r.Present && r.Sprite != old && old.gameObject.destroyQueued && !old.renderer.enabled;
            });
            Case("new owner descriptor cannot inherit old weapon object", delegate {
                var r = new Rig(); r.Draw(); var old = r.Sprite;
                var peer = new Peer();
                r.p.remotePlayers[1] = peer;
                r.p.IngestWeaponFooter(peer, Footer(10, 2));
                r.p.IngestWeaponDescriptor(peer, Descriptor(10, r.atlas));
                r.p.UpdateRemoteGunVisual(peer, r.ghost);
                return r.Present && r.Sprite != old && old.gameObject.destroyQueued && !old.renderer.enabled;
            });
            Case("transient body hiding preserves the same weapon lease", delegate {
                var r = new Rig(); r.Draw(); var old = r.Sprite;
                r.ghost.activeInHierarchy = false;
                r.p.PruneRemoteGunVisuals();
                return r.Present && r.Sprite == old && !old.gameObject.destroyQueued;
            });
            Case("stable prune does not recreate a current weapon", delegate {
                var r = new Rig(); r.Draw(); var old = r.Sprite;
                for (int i = 0; i < 1000; i++) { r.p.PruneRemoteGunVisuals(); r.Draw(); }
                return r.Sprite == old && r.p.remoteGunVisualsCreated == 1;
            });
        }
        public static int Main()
        {
            Case("first footer frame is visible immediately", delegate { var r = new Rig(); r.Draw(); return r.Sprite.spriteId == 2; });
            Case("unchanged footer does not rebuild or allocate", delegate {
                var r = new Rig(); r.Draw(); var go = r.Sprite.gameObject; int calls = tk2dBaseSprite.SetCalls;
                for (int i = 0; i < 1000; i++) r.Draw();
                return r.Sprite.gameObject == go && tk2dBaseSprite.SetCalls == calls && r.p.remoteGunVisualsCreated == 1;
            });
            Case("changed footer frame cache converges once", delegate {
                var r = new Rig(); r.Draw(); r.p.IngestWeaponFooter(r.peer, Footer(10, 3)); r.Draw();
                int calls = tk2dBaseSprite.SetCalls; r.Draw();
                return r.Sprite.spriteId == 3 && r.p.remoteGunVisuals[1].spriteId == 3 && calls == tk2dBaseSprite.SetCalls;
            });
            Case("pose-root sampled hand placement", delegate {
                var r = new Rig(); r.Draw(); return Near(r.Sprite.transform.position.x, 21.5f)
                    && Near(r.Sprite.transform.position.y, 29.5f);
            });
            Case("two independent sampled body colors retained", delegate {
                var r = new Rig(); return r.peer.hasRemoteOverrideColor && r.peer.hasRemoteFlatColor
                    && Near(r.peer.remoteOverrideColor.r, .2f) && Near(r.peer.remoteFlatColor.a, 178f / 255);
            });
            Case("missing descriptor gates with bounded request retry", delegate {
                var r = new Rig(false); for (int i = 0; i < 1000; i++) r.Draw();
                return !r.Present && r.p.sends == 1 && r.peer.remoteGunGated;
            });
            Case("lost descriptor later arrival draws current frame", delegate {
                var r = new Rig(false); r.Draw(); r.p.IngestWeaponDescriptor(r.peer, Descriptor(10, r.atlas));
                r.Draw(); return r.Present && r.Sprite.spriteId == 2;
            });
            Case("throw phase removes held gun", delegate {
                var r = new Rig(); r.Draw(); r.p.IngestWeaponFooter(r.peer, Footer(10, 2, PhaseThrownOut));
                r.Draw(); return !r.Present;
            });
            Case("empty hand removes held gun", delegate {
                var r = new Rig(); r.Draw(); r.p.IngestWeaponFooter(r.peer, Footer(NoRemoteGun, 0));
                r.Draw(); return !r.Present;
            });
            Case("removal hides before deferred native destruction", delegate {
                var r = new Rig(); r.Draw(); var s = r.Sprite;
                r.p.IngestWeaponFooter(r.peer, Footer(NoRemoteGun, 0)); r.Draw();
                return s.gameObject.destroyQueued && !s.renderer.enabled;
            });
            Case("owner disappearance sweep removes", delegate {
                var r = new Rig(); r.Draw(); r.p.ghosts.Clear(); r.p.PruneRemoteGunVisuals(); return !r.Present;
            });
            Case("floor recovery disposal is idempotent", delegate {
                var r = new Rig(); r.Draw(); r.p.DisposeAllRemoteGunVisuals("floor");
                r.p.DisposeAllRemoteGunVisuals("recovery"); return !r.Present && r.p.remoteGunVisualsDisposed == 1;
            });
            Case("incompatible footer hides old gun", delegate {
                var r = new Rig(); r.Draw(); var data = Footer(10, 2); data[WeaponFooterOffset]--;
                r.p.IngestWeaponFooter(r.peer, data); r.Draw(); return !r.Present && r.p.remoteGunFooterMisses == 1;
            });
            Case("truncated footer hides old gun", delegate {
                var r = new Rig(); r.Draw(); r.p.IngestWeaponFooter(r.peer, new byte[WeaponFooterOffset]);
                r.Draw(); return !r.Present;
            });
            Case("new gun id replaces old instance", delegate {
                var r = new Rig(); r.Draw(); var old = r.Sprite.gameObject; Register(11, r.atlas);
                r.p.IngestWeaponDescriptor(r.peer, Descriptor(11, r.atlas, 2));
                r.p.IngestWeaponFooter(r.peer, Footer(11, 3)); r.Draw();
                return r.Sprite.gameObject != old && old.destroyQueued && r.Sprite.spriteId == 3;
            });
            Case("native constructor failure leaves no orphan", delegate {
                var r = new Rig(); tk2dBaseSprite.ThrowSet = true; r.Draw();
                foreach (var go in GameObject.Created)
                    if (go.name.StartsWith("EtgmRemoteGun_") && !go.destroyQueued) return false;
                return !r.Present && r.p.logs.Count != 0;
            });
            Case("constructor failure retries after resource recovery", delegate {
                var r = new Rig(); tk2dBaseSprite.ThrowSet = true; r.Draw();
                tk2dBaseSprite.ThrowSet = false; r.Draw(); return r.Present && r.Sprite.spriteId == 2;
            });
            Case("sprite update failure hides stale view and retries", delegate {
                var r = new Rig(); r.Draw(); r.p.IngestWeaponFooter(r.peer, Footer(10, 3));
                tk2dBaseSprite.ThrowSet = true; r.Draw(); bool hidden = !r.Sprite.renderer.enabled;
                tk2dBaseSprite.ThrowSet = false; r.Draw();
                return hidden && r.Sprite.renderer.enabled && r.Sprite.spriteId == 3 && r.p.logs.Count != 0;
            });
            Case("collision-enabled requested sprite never constructs collider", delegate {
                var r = new Rig(); r.atlas.spriteDefinitions[2].physicsEngine = tk2dSpriteDefinition.PhysicsEngine.Physics2D;
                r.atlas.spriteDefinitions[2].colliderType = tk2dSpriteDefinition.ColliderType.Box;
                r.Draw(); return !r.Present && tk2dBaseSprite.CollisionBuilds == 0;
            });
            Case("collision-enabled template frame does not affect safe requested frame", delegate {
                var r = new Rig(); r.atlas.spriteDefinitions[0].physicsEngine = tk2dSpriteDefinition.PhysicsEngine.Physics2D;
                r.atlas.spriteDefinitions[0].colliderType = tk2dSpriteDefinition.ColliderType.Box;
                r.Draw(); return r.Present && r.Sprite.spriteId == 2 && tk2dBaseSprite.CollisionBuilds == 0;
            });
            Case("invalid requested frame hides instead of substituting idle", delegate {
                var r = new Rig(); r.p.IngestWeaponFooter(r.peer, Footer(10, 99)); r.Draw(); return !r.Present;
            });
            Case("vertical mirror hysteresis preserved", delegate {
                return MirrorGun(false, 110) && MirrorGun(true, 90) && !MirrorGun(true, 70) && !MirrorGun(false, 90);
            });
            Case("unknown gun with negotiated native atlas can draw", delegate {
                var r = new Rig(); r.p.IngestWeaponDescriptor(r.peer, Descriptor(999, r.atlas, 2, 1));
                r.p.IngestWeaponFooter(r.peer, Footer(999, 3)); r.Draw(); return r.Present && r.Sprite.spriteId == 3;
            });
            Case("unavailable atlas retains prior descriptor", delegate {
                var r = new Rig(); var data = Descriptor(999, r.atlas, 2);
                data[14] ^= 127; r.p.IngestWeaponDescriptor(r.peer, data);
                return r.p.DescriptorFor(1).gunId == 10 && r.p.descriptorRefused == 1;
            });
            Case("missing pickup catalog can recover later", delegate {
                var r = new Rig(); r.p.ResolveGunVisual(33);
                Register(33, r.atlas); Time.unscaledTime += 2;
                r.p.IngestWeaponDescriptor(r.peer, Descriptor(33, r.atlas, 2));
                r.p.IngestWeaponFooter(r.peer, Footer(33, 3)); r.Draw();
                var resolved = r.p.ResolveGunVisual(33);
                return r.Present && r.Sprite.spriteId == 3 && resolved != null && resolved.collection == r.atlas;
            });
            Case("late loaded atlas recovers unresolved hash", delegate {
                var r = new Rig(); var late = new tk2dSpriteCollectionData { spriteCollectionName = "late-atlas",
                    spriteDefinitions = r.atlas.spriteDefinitions };
                var data = Descriptor(999, late, 2);
                r.p.IngestWeaponDescriptor(r.peer, data);
                Resources.Catalog.Add(late); Time.unscaledTime += 2;
                r.p.IngestWeaponDescriptor(r.peer, data); r.p.IngestWeaponFooter(r.peer, Footer(999, 3)); r.Draw();
                return r.Present && r.Sprite.Collection == late;
            });
            Case("same-id native template replacement refreshes exact collection", delegate {
                var r = new Rig(); r.Draw(); var replacement = Atlas("replacement");
                Register(10, replacement); r.p.IngestWeaponDescriptor(r.peer, Descriptor(10, replacement, 2));
                r.Draw(); return r.Present && r.Sprite.Collection == replacement && r.Sprite.spriteId == 2;
            });
            Case("in-place native template atlas replacement refreshes", delegate {
                var r = new Rig(); r.Draw(); var replacement = Atlas("replacement");
                PickupObjectDatabase.Guns[10].sprite.Collection = replacement;
                r.p.IngestWeaponDescriptor(r.peer, Descriptor(10, replacement, 2));
                r.Draw(); return r.Present && r.Sprite.Collection == replacement;
            });
            Case("ambiguous negotiated atlas hash does not choose first", delegate {
                var r = new Rig(); Atlas("gun-atlas");
                r.p.IngestWeaponDescriptor(r.peer, Descriptor(999, r.atlas, 2));
                r.p.IngestWeaponFooter(r.peer, Footer(999, 3)); r.Draw();
                return !r.Present && r.p.DescriptorFor(1).gunId == 10;
            });
            Case("missing atlas lookup is rate bounded", delegate {
                var r = new Rig(); var absent = new tk2dSpriteCollectionData {
                    spriteCollectionName = "absent", spriteDefinitions = r.atlas.spriteDefinitions };
                var data = Descriptor(999, absent, 2);
                for (int i = 0; i < 1000; i++) r.p.IngestWeaponDescriptor(r.peer, data);
                return Resources.Reads <= 1;
            });
            Case("unresolved pickup ids do not fill permanent cache", delegate {
                var r = new Rig();
                for (ushort i = 100; i < 2000; i++) r.p.ResolveGunVisual(i);
                return r.p.gunVisualResources.Count <= 128;
            });
            Case("positive pickup cache has bounded retained resources", delegate {
                var r = new Rig();
                for (ushort i = 100; i < 400; i++) { Register(i, r.atlas); r.p.ResolveGunVisual(i); }
                return r.p.gunVisualResources.Count <= 128;
            });
            WeaponDescriptorCases();
            WeaponLifetimeCases();
            WeaponPresentationTickCases();
            RemoteGunLogModeCases();
            Console.WriteLine("WEAPON checks=" + checks + " failures=" + failures + " nativeUnityExecution=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
