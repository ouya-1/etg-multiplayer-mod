using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyQueued;
        public static void Destroy(Object value) { if (value != null) value.destroyQueued = true; }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject != null ? gameObject.transform : null; } }
        public T GetComponent<T>() where T : class { return gameObject != null ? gameObject.GetComponent<T>() : null; }
    }
    public class Transform
    {
        public GameObject gameObject;
        public Transform parent;
        public Vector3 position, localPosition, localEulerAngles, localScale = Vector3.one;
        public Quaternion rotation, localRotation;
        public static implicit operator bool(Transform value) { return value != null; }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 zero { get { return new Vector2(); } }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static implicit operator Vector2(Vector3 v) { return new Vector2(v.x, v.y); }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 one { get { return new Vector3(1f, 1f, 1f); } }
        public Vector3 WithZ(float v) { return new Vector3(x, y, v); }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
    }
    public struct Quaternion
    {
        public float z;
        public static Quaternion identity { get { return new Quaternion(); } }
        public static Quaternion Euler(float x, float y, float z) { return new Quaternion { z = z }; }
    }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
    }
    public sealed class Renderer { public bool enabled = true; }
    public class GameObject : Object
    {
        public string name;
        public readonly Transform transform;
        public bool activeInHierarchy = true;
        private readonly Dictionary<Type, Component> components = new Dictionary<Type, Component>();
        public GameObject(string name = "")
        {
            this.name = name;
            transform = new Transform { gameObject = this };
        }
        public T AddComponent<T>() where T : Component, new()
        {
            T value = new T { gameObject = this };
            components[typeof(T)] = value;
            return value;
        }
        public T GetComponent<T>() where T : class
        {
            foreach (Component c in components.Values) if (c is T) return c as T;
            return null;
        }
    }
    public static class Time { public static float unscaledTime, deltaTime; }
    public static class Mathf
    {
        public static float Abs(float v) { return Math.Abs(v); }
        public static int Clamp(int v, int min, int max) { return Math.Min(max, Math.Max(min, v)); }
        public static int RoundToInt(float v) { return (int)Math.Round(v); }
        public static float Max(float a, float b) { return Math.Max(a, b); }
        public static float Atan2(float y, float x) { return (float)Math.Atan2(y, x); }
        public const float Rad2Deg = 57.29578f;
    }
}

public static class BraveTime { public static float DeltaTime; }

public class tk2dSpriteDefinition { public string name; }
public class tk2dSpriteCollectionData : UnityEngine.Object
{
    public string spriteCollectionName;
    public tk2dSpriteDefinition[] spriteDefinitions;
}
public class tk2dBaseSprite : Component
{
    public tk2dSpriteCollectionData Collection;
    public int spriteId;
    public bool FlipY;
    public readonly Renderer renderer = new Renderer();
    public void SetSprite(tk2dSpriteCollectionData data, int id) { Collection = data; spriteId = id; }
    public void UpdateZDepth() { }
}
public class tk2dSprite : tk2dBaseSprite { }
public class tk2dSpriteAnimationClip { public string name; public float fps; }
public class tk2dSpriteAnimation { public object[] clips; }
public class tk2dSpriteAnimator : Component
{
    public tk2dSpriteAnimation Library;
    public tk2dSpriteAnimationClip GetClipByName(string name)
    {
        if (Library == null || Library.clips == null) return null;
        for (int i = 0; i < Library.clips.Length; i++)
        {
            tk2dSpriteAnimationClip clip = Library.clips[i] as tk2dSpriteAnimationClip;
            if (clip != null && clip.name == name) return clip;
        }
        return null;
    }
}

public enum VFXPoolType { None, All, SequentialGroups, RandomGroups, Single }
public class VFXObject { public GameObject effect; }
public class VFXComplex { public VFXObject[] effects; }
public class VFXPool
{
    public VFXPoolType type = VFXPoolType.All;
    public VFXComplex[] effects;
    public string label;
    public List<string> spawns;
    public Action<VFXPool> onSpawn;
    public void SpawnAtPosition(Vector3 position, float angle, Transform parent, Vector2? velocity,
        Vector2? normal, float? height, bool keepReferences)
    {
        if (spawns != null) spawns.Add(label);
        if (onSpawn != null) onSpawn(this);
    }
    public void RemoveDespawnedVfx() { }
}

public static class SpawnManager
{
    public static readonly SpawnManagerInstance Instance = new SpawnManagerInstance();
    public static int despawnCalls;
    public static bool Despawn(GameObject instance)
    {
        despawnCalls++;
        if (instance != null) instance.activeInHierarchy = false;
        return true;
    }
}
public class SpawnManagerInstance { public readonly Transform VFX = new GameObject("vfx-root").transform; }

public class ProjectileModule
{
    public class ChargeProjectile
    {
        public bool UsesOverrideMuzzleFlashVfxPool;
        public VFXPool OverrideMuzzleFlashVfxPool;
    }
    public List<ChargeProjectile> chargeProjectiles = new List<ChargeProjectile>();
}

public class Gun : UnityEngine.Object
{
    public int PickupObjectId;
    public bool preventRotation;
    public bool usesContinuousMuzzleFlash;
    public Transform muzzleOffset = new GameObject("muzzleOffset").transform;
    public Transform barrelOffset = new GameObject("barrelOffset").transform;
    public Transform reloadOffset = new GameObject("reloadOffset").transform;
    public VFXPool muzzleFlashEffects, finalMuzzleFlashEffects, CriticalMuzzleFlashEffects;
    public VFXPool reloadEffects, emptyReloadEffects;
    public GameObject shellCasing, clipObject;
    public int shellsToLaunchOnReload, reloadShellLaunchFrame, clipsToLaunchOnReload, reloadClipLaunchFrame;
    public string reloadAnimation, emptyReloadAnimation;
    public tk2dSpriteAnimator spriteAnimator;
    public T GetComponent<T>() where T : class { return spriteAnimator as T; }
}

public static class PickupObjectDatabase
{
    public static readonly Dictionary<int, Gun> Guns = new Dictionary<int, Gun>();
    public static object GetById(int id) { Gun gun; return Guns.TryGetValue(id, out gun) ? gun : null; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int PacketSize = 24, MaxPeers = 4;
        private const byte ProtocolRevision = 255;
        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true;
        private Guid wireSessionId = Guid.NewGuid();
        private uint sessionEpoch = 1;
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, RemoteWeaponDescriptor> descriptors =
            new Dictionary<int, RemoteWeaponDescriptor>();
        private readonly Dictionary<int, GunVisualResource> gunResources =
            new Dictionary<int, GunVisualResource>();
        private sealed class Peer
        {
            public int assignedSlot = 1;
            public uint originBinding = 42;
            public ushort remoteGunId, remoteGunSprite, remoteGunAngle, remoteOperationId;
            public byte remoteGunState, remotePhase, remoteOperationFlags;
            public uint remoteMuzzleOverrideAddress;
            public Vector2 remoteGunOffset;
            public readonly RemotePoseGate poseGate = new RemotePoseGate();
        }
        private sealed class RemotePoseGate
        {
            public RemotePoseWatermark Watermark = new RemotePoseWatermark();
        }
        private struct RemotePoseWatermark { public uint PoseSeq; }
        private sealed class ConfigEntry<T> { public T Value; }
        private readonly ConfigEntry<float> cfgSendRateHz = new ConfigEntry<float> { Value = 20f };
        private readonly List<IEnumerator> scheduled = new List<IEnumerator>();
        private int casingSchedules, shellCalls, clipCalls;

        private Peer WeaponOwnerForSlot(int slot)
        {
            Peer peer;
            return remotePlayers.TryGetValue(slot, out peer) ? peer : null;
        }
        private RemoteWeaponDescriptor DescriptorFor(int slot)
        {
            RemoteWeaponDescriptor d;
            return descriptors.TryGetValue(slot, out d) ? d : null;
        }
        private bool WeaponDescriptorOriginCurrent(Peer peer, RemoteWeaponDescriptor d)
        {
            return peer != null && d != null && d.originBinding == peer.originBinding;
        }
        private GunVisualResource ResolveGunVisual(ushort gunId)
        {
            GunVisualResource res;
            return gunResources.TryGetValue(gunId, out res) ? res : null;
        }
        private GunVisualResource ResolveGunVisualByHash(ushort hash, ushort baseSprite) { return null; }
        private GunVisualResource ResolveProvenFormGunVisual(ushort gunId, ushort hash, ushort baseSprite) { return null; }
        private static bool GunSpriteDrawable(GunVisualResource r, ushort spriteId) { return r != null && r.collection != null; }
        private static ushort CollectionHash(tk2dSpriteCollectionData c) { return 1234; }
        private static bool TryGunShotModule(Gun source, byte index, out ProjectileModule module) { module = null; return false; }
        private void TickRemoteGunChildPresentation(int slot) { }
        private void ReplayRemoteReloadScene(Peer peer, RemoteGunVfxLease lease, int slot, RemoteGunVisual visual, byte flags) { }
        private void ReplayRemoteLifeOrb(int slot, Peer peer, RemoteGunVisual visual) { }
        private void RetireRemoteGunChildPresentation(int slot) { }
        private void RetireRemoteReloadSceneTransient(int slot) { }
        private void RetireRemoteLifeOrb(int slot) { }
        private void LogBoth(string message) { }
        private void LogGunVfxFailure(string where, Exception error) { throw new InvalidOperationException(where, error); }
        private bool RemoteCasingWorldPosition(int slot, ushort gunId, string childName, float angle,
            out Vector3 position, out string source, out bool fallback)
        { position = Vector3.zero; source = "secondary-mount"; fallback = false; return true; }
        private void SpawnRemoteShellCasing(GameObject prefab, Vector3 position, float angle) { shellCalls++; }
        private void SpawnRemoteReloadClip(GameObject prefab, Vector3 position, float angle) { clipCalls++; }
        private void StartCoroutine(IEnumerator routine)
        {
            casingSchedules++;
            if (routine.MoveNext()) scheduled.Add(routine);
        }
        private void Advance(float seconds)
        {
            Time.deltaTime = seconds;
            BraveTime.DeltaTime = seconds;
            Time.unscaledTime += seconds;
            for (int i = scheduled.Count - 1; i >= 0; i--)
                if (!scheduled[i].MoveNext()) scheduled.RemoveAt(i);
        }

        private sealed class Rig
        {
            public readonly EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            public readonly Peer peer = new Peer { assignedSlot = 1, remoteGunId = 35 };
            public readonly GameObject ghost = new GameObject("ghost-1");
            public readonly tk2dSpriteCollectionData collection = new tk2dSpriteCollectionData {
                spriteCollectionName = "test-atlas",
                spriteDefinitions = new[] { new tk2dSpriteDefinition { name = "idle" } }
            };
            public readonly List<string> spawns = new List<string>();
            public readonly Gun primaryGun, secondaryGun;
            public readonly GameObject secondaryMuzzlePrefab = new GameObject("sec-muzzle-prefab");
            public readonly GameObject primaryMuzzlePrefab = new GameObject("pri-muzzle-prefab");
            public GameObject lastSecondaryFx, lastPrimaryFx;

            public Rig(bool secondaryContinuous = false)
            {
                Instance = plugin;
                Time.unscaledTime = 10f;
                Time.deltaTime = 0f;
                BraveTime.DeltaTime = 0f;
                SpawnManager.despawnCalls = 0;
                PickupObjectDatabase.Guns.Clear();
                plugin.remoteGunVfxReplay = plugin.ReplayRemoteHandGunVfx;
                plugin.remoteGunVfxRetire = plugin.RetireRemoteGunVfx;
                plugin.remotePlayers[1] = peer;

                primaryGun = BuildGun(35, "pri", primaryMuzzlePrefab, false);
                secondaryGun = BuildGun(22, "sec", secondaryMuzzlePrefab, secondaryContinuous);
                PickupObjectDatabase.Guns[35] = primaryGun;
                PickupObjectDatabase.Guns[22] = secondaryGun;

                plugin.gunResources[35] = new GunVisualResource { nativeGun = primaryGun, collection = collection };
                plugin.gunResources[22] = new GunVisualResource { nativeGun = secondaryGun, collection = collection };
                plugin.descriptors[1] = new RemoteWeaponDescriptor {
                    present = true, kind = WeaponDescriptorKindGun, originBinding = peer.originBinding,
                    gunId = 35, collectionHash = 1234,
                    secondaryGunId = 22, secondaryCollectionHash = 1234, secondaryFlags = 1
                };
                // Place a primary visual so isolation can be checked too.
                plugin.remoteGunVisuals[1] = new RemoteGunVisual {
                    go = new GameObject("EtgmRemoteGun_1"), body = ghost, gunId = 35, drawReady = true
                };
            }

            private Gun BuildGun(int id, string prefix, GameObject muzzlePrefab, bool continuous)
            {
                tk2dSpriteAnimator anim = new GameObject(prefix + "-anim").AddComponent<tk2dSpriteAnimator>();
                anim.Library = new tk2dSpriteAnimation {
                    clips = new object[] { new tk2dSpriteAnimationClip { name = prefix + "_reload", fps = 12f } }
                };
                bool isSec = prefix == "sec";
                Gun g = new Gun {
                    PickupObjectId = id,
                    usesContinuousMuzzleFlash = continuous,
                    muzzleFlashEffects = MakePool(prefix + "-fire", muzzlePrefab, isSec),
                    reloadEffects = MakePool(prefix + "-reload", new GameObject(prefix + "-rld-prefab"), isSec),
                    shellCasing = new GameObject(prefix + "-shell"),
                    shellsToLaunchOnReload = 6,
                    reloadShellLaunchFrame = 2,
                    clipObject = new GameObject(prefix + "-clip"),
                    clipsToLaunchOnReload = 1,
                    reloadClipLaunchFrame = 1,
                    reloadAnimation = prefix + "_reload",
                    spriteAnimator = anim
                };
                return g;
            }

            private VFXPool MakePool(string label, GameObject prefab, bool isSec)
            {
                return new VFXPool {
                    label = label,
                    spawns = spawns,
                    effects = new[] { new VFXComplex { effects = new[] { new VFXObject { effect = prefab } } } },
                    onSpawn = delegate(VFXPool pool) {
                        GameObject spawned = new GameObject(label + "-inst");
                        if (isSec) lastSecondaryFx = spawned;
                        else lastPrimaryFx = spawned;
                        CaptureGunVfxSpawned(prefab, spawned);
                    }
                };
            }

            public void DriveSecondary(byte phase, ushort opId, byte flags = 1, bool present = true)
            {
                plugin.remoteSecondarySamples[1] = new RemoteSecondarySample {
                    present = present, spriteId = 0, angle = 0, phase = phase,
                    operationId = opId, operationFlags = flags
                };
                plugin.UpdateRemoteSecondaryGunVisual(peer, ghost, 1);
            }
        }

        private static int checks, failures, errors;
        private static void Check(bool cond, string name)
        {
            checks++;
            if (!cond) failures++;
            Console.WriteLine((cond ? "PASS " : "FAIL ") + name);
        }
        private static void RunCase(string name, Action body)
        {
            try { body(); }
            catch (Exception e) { errors++; Console.WriteLine("ERROR " + name + " " + e); }
        }

        public static int RunSecondaryGunVfx()
        {
            // Case 1: Secondary PhaseFire replays once on secondary pool (not primary)
            RunCase("secondary-fire-once", delegate {
                Rig rig = new Rig();
                rig.DriveSecondary(PhaseFire, 1);
                Check(rig.spawns.Count == 1 && rig.spawns[0] == "sec-fire",
                    "secondary-fire-triggers-secondary-pool-once");
                Check(rig.plugin.remoteGunVfxLeases.ContainsKey(~1)
                    && rig.plugin.remoteGunVfxLeases[~1].lastFireOperationId == 1
                    && !rig.plugin.remoteGunVfxLeases.ContainsKey(1),
                    "secondary-fire-uses-own-lease-not-primary");
            });

            // Case 2: Duplicate & out-of-order operationId do not re-trigger (negative control)
            RunCase("secondary-fire-dedupe", delegate {
                Rig rig = new Rig();
                rig.DriveSecondary(PhaseFire, 5);
                rig.DriveSecondary(PhaseFire, 5);
                rig.DriveSecondary(PhaseFire, 5);
                Check(rig.spawns.Count == 1, "secondary-fire-same-op-does-not-retrigger");
                rig.DriveSecondary(PhaseFire, 6);
                Check(rig.spawns.Count == 2, "secondary-fire-next-op-triggers-once");
                rig.DriveSecondary(PhaseFire, 5);
                rig.DriveSecondary(PhaseFire, 4);
                Check(rig.spawns.Count == 2, "secondary-fire-stale-op-ignored");
                // Wrap-around: 65535 -> 1 triggers, then stale 65535 ignored
                rig.plugin.remoteGunVfxLeases[~1].lastFireOperationId = ushort.MaxValue;
                rig.DriveSecondary(PhaseFire, 1);
                Check(rig.spawns.Count == 3, "secondary-fire-wrap-triggers");
                rig.DriveSecondary(PhaseFire, ushort.MaxValue);
                Check(rig.spawns.Count == 3, "secondary-fire-stale-prewrap-ignored");
            });

            // Case 3: Secondary PhaseReload triggers reload VFX + reload casings/clips once and dedupes
            RunCase("secondary-reload", delegate {
                Rig rig = new Rig();
                rig.DriveSecondary(PhaseReload, 10);
                Check(rig.spawns.Count == 1 && rig.spawns[0] == "sec-reload",
                    "secondary-reload-triggers-secondary-reload-pool");
                Check(rig.plugin.casingSchedules == 1, "secondary-reload-schedules-casings-once");
                // Duplicate reload sample with same opId must not retrigger VFX or casings
                rig.DriveSecondary(PhaseReload, 10);
                Check(rig.spawns.Count == 1 && rig.plugin.casingSchedules == 1,
                    "secondary-reload-same-op-dedupes");
                // Advance coroutine clock so clip (frame 1) and shells (frame 2) emit
                rig.plugin.Advance(0.25f);
                Check(rig.plugin.shellCalls == 6 && rig.plugin.clipCalls == 1
                    && rig.plugin.scheduled.Count == 0,
                    "secondary-reload-emits-shells-and-clip");
                // Stale opId 9 does not retrigger
                rig.DriveSecondary(PhaseReload, 9);
                Check(rig.spawns.Count == 1 && rig.plugin.casingSchedules == 1,
                    "secondary-reload-stale-op-ignored");
            });

            // Case 4: Continuous muzzle flash retires when leaving fire phase and when secondary disappears
            RunCase("secondary-retire", delegate {
                Rig rig = new Rig(secondaryContinuous: true);
                // Also fire primary to prove retiring secondary never kills primary's lease
                rig.peer.remotePhase = PhaseFire;
                rig.peer.remoteOperationId = 1;
                rig.peer.remoteOperationFlags = FlagFireCaptured;
                rig.plugin.ReplayRemoteHandGunVfx(1);
                rig.DriveSecondary(PhaseFire, 1);
                GameObject secFx1 = rig.lastSecondaryFx;
                GameObject priFx = rig.lastPrimaryFx;
                Check(secFx1 != null && secFx1.activeInHierarchy && priFx != null && priFx.activeInHierarchy,
                    "both-hands-active-independently");
                // Leaving PhaseFire retires continuous secondary muzzle flash, keeps primary
                rig.DriveSecondary(PhaseIdle, 1);
                Check(!secFx1.activeInHierarchy && rig.plugin.remoteGunVfxLeases[~1].spawned.Count == 0
                    && priFx.activeInHierarchy,
                    "secondary-continuous-retires-on-phase-end");
                // Fire again, then remove secondary gun -> entire secondary lease retired, primary untouched
                rig.DriveSecondary(PhaseFire, 2);
                GameObject secFx2 = rig.lastSecondaryFx;
                Check(secFx2 != null && secFx2.activeInHierarchy, "secondary-continuous-refires-on-new-op");
                rig.DriveSecondary(PhaseIdle, 2, 0, present: false);
                Check(!secFx2.activeInHierarchy && !rig.plugin.remoteGunVfxLeases.ContainsKey(~1)
                    && rig.plugin.remoteGunVfxLeases.ContainsKey(1) && priFx.activeInHierarchy,
                    "secondary-disappear-retires-lease-and-keeps-primary");
            });

            Console.WriteLine("SECONDARY_GUN_VFX checks=" + checks + " failures=" + failures
                + " errors=" + errors + " native=false");
            return errors != 0 ? 2 : failures == 0 ? 0 : 1;
        }
    }
}

public static class SecondaryGunVfxEntry
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunSecondaryGunVfx(); }
}
