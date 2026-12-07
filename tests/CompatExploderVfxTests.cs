using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public static readonly Vector2 zero = new Vector2(0f, 0f);
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static bool operator ==(Vector2 a, Vector2 b) { return a.x == b.x && a.y == b.y; }
        public static bool operator !=(Vector2 a, Vector2 b) { return !(a == b); }
        public override bool Equals(object o) { return o is Vector2 && this == (Vector2)o; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
        public float ToAngle() { return (float)(Math.Atan2(y, x) * (180.0 / Math.PI)); }
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }

    public struct Quaternion
    {
        public float x, y, z, w;
        public static readonly Quaternion identity = new Quaternion { w = 1f };
        public static Quaternion Euler(float x, float y, float z) { return new Quaternion { z = z, w = 1f }; }
    }

    public class Object
    {
        public string name = "";
        public static int DestroyCount;
        public static void Destroy(Object obj, float t) { DestroyCount++; }
    }

    public class Component : Object
    {
        public Transform transform;
        public GameObject gameObject;
    }

    public class MonoBehaviour : Component { }

    public class Transform : Component
    {
        public Vector3 position;
        public GameObject scorchChild;
        public Transform Find(string n)
        {
            if (n == "scorch" && scorchChild != null) return scorchChild.transform;
            return null;
        }
    }

    public class GameObject : Object
    {
        public Transform transform;
        public int layer;
        public List<EtgMultiplayer.ExplosionDebrisLauncher> launchers = new List<EtgMultiplayer.ExplosionDebrisLauncher>();
        public List<Component> components = new List<Component>();
        public bool unsafePrefab;
        public GameObject(string n)
        {
            name = n;
            transform = new Transform { gameObject = this };
        }
        public GameObject() : this("go") { }
        public T[] GetComponentsInChildren<T>() where T : class
        {
            return GetComponentsInChildren<T>(false);
        }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        {
            if (typeof(T) == typeof(EtgMultiplayer.ExplosionDebrisLauncher))
                return (T[])(object)launchers.ToArray();
            List<T> found = new List<T>();
            for (int i = 0; i < components.Count; i++)
            {
                T match = components[i] as T;
                if (match != null) found.Add(match);
            }
            return found.ToArray();
        }
        public void SetLayerRecursively(int l) { layer = l; }
    }

    public static class LayerMask
    {
        public static int NameToLayer(string name) { return name == "BG_Critical" ? 17 : 0; }
    }
}

namespace EtgMultiplayer
{
    public enum CoreDamageTypes { None = 0, Ice = 2 }

    public sealed class ScreenShakeSettings
    {
        public float magnitude;
        public float time;
    }

    public sealed class ExplosionData
    {
        public bool useDefaultExplosion;
        public bool doDamage;
        public float damageRadius;
        public bool doForce;
        public bool doDestroyProjectiles;
        public bool breakSecretWalls;
        public bool doScreenShake;
        public ScreenShakeSettings ss;
        public bool isFreezeExplosion;
        public bool playDefaultSFX;
        public bool rotateEffectToNormal;
        public GameObject effect;
    }

    public class GameActor : Component { }
    public sealed class PlayerController : GameActor { }
    public sealed class Projectile : Component { }

    public sealed class ExplosionDebrisLauncher : Component
    {
        public int LaunchCount;
        public Vector2 LastNormal;
        public void Launch() { LaunchCount++; LastNormal = Vector2.zero; }
        public void Launch(Vector2 normal) { LaunchCount++; LastNormal = normal; }
    }

    public sealed class ExplosionModifierStub : Component
    {
        public ExplosionData explosion;
    }

    public static class Exploder
    {
        public static int ExplodeCalls;
        public static int RadialDamageCalls;
        public static int RadialKnockbackCalls;
        public static int BreakableCalls;
        public static void Reset()
        {
            ExplodeCalls = 0;
            RadialDamageCalls = 0;
            RadialKnockbackCalls = 0;
            BreakableCalls = 0;
        }
        public static void Explode(Vector3 position, ExplosionData data, Vector2 sourceNormal,
            Action onExplosionBegin, bool ignoreQueues, CoreDamageTypes damageTypes, bool ignoreDamageCaps)
        {
            ExplodeCalls++;
        }
    }

    public static class SpawnManager
    {
        public static int SpawnVfxCount;
        public static GameObject LastPrefab;
        public static Vector3 LastPosition;
        public static Quaternion LastRotation;
        public static Action OnSpawnVfxCallback;
        public static void Reset()
        {
            SpawnVfxCount = 0;
            LastPrefab = null;
            OnSpawnVfxCallback = null;
        }
        public static GameObject SpawnVFX(GameObject prefab, Vector3 position, Quaternion rotation)
        {
            SpawnVfxCount++;
            LastPrefab = prefab;
            LastPosition = position;
            LastRotation = rotation;
            if (OnSpawnVfxCallback != null) OnSpawnVfxCallback();
            return prefab;
        }
    }

    public static class AkSoundEngine
    {
        public static int PostEventCount;
        public static string LastEvent;
        public static void Reset() { PostEventCount = 0; LastEvent = null; }
        public static uint PostEvent(string evt, GameObject go)
        {
            PostEventCount++;
            LastEvent = evt;
            return 1u;
        }
    }

    public sealed class CameraController
    {
        public int ShakeCount;
        public float LastMag;
        public float LastTime;
        public void Reset() { ShakeCount = 0; LastMag = 0f; LastTime = 0f; }
        public void DoScreenShake(float mag, float speed, float time, float falloff, Vector2? pos)
        {
            ShakeCount++;
            LastMag = mag;
            LastTime = time;
        }
    }

    public sealed class SharedSettingsPrefab
    {
        public ExplosionData DefaultExplosionData;
        public ExplosionData DefaultSmallExplosionData;
    }

    public class PickupObject : MonoBehaviour
    {
    }

    public sealed class PickupObjectDatabase
    {
        public static bool HasInstance = true;
        public static PickupObjectDatabase Instance = new PickupObjectDatabase();
        public List<PickupObject> Objects = new List<PickupObject>();
    }

    public sealed class DungeonStub
    {
        public SharedSettingsPrefab sharedSettingsPrefab = new SharedSettingsPrefab();
    }

    public sealed class GameManager
    {
        public static bool HasInstance = true;
        public static GameManager Instance = new GameManager();
        public DungeonStub Dungeon = new DungeonStub();
        public CameraController MainCameraController = new CameraController();
    }

    public sealed class Peer
    {
        public byte assignedSlot;
    }

    public enum SendResult { Sent = 0 }

    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        public byte ProtocolRevision = 255;
        public bool sessionStarted = true;
        public bool hosting = true;
        public bool IsClient = false;
        public int mySlot = 0;
        public Peer manualPeer = new Peer { assignedSlot = 0 };

        public static readonly HashSet<PlayerController> shadowPlayerSet = new HashSet<PlayerController>();
        public static readonly HashSet<Projectile> shadowProjectiles = new HashSet<Projectile>();
        public static readonly List<UnityEngine.Object> shadowEffectFrames = new List<UnityEngine.Object>();
        public static int shadowActionDepth;
        public static int shadowEffectDepth;

        public sealed class PlayerExplosionSource { public PlayerController player; }
        public static PlayerExplosionSource activePlayerExplosionSource;
        public static PlayerExplosionSource pendingPlayerExplosionSource;
        public static object nativeExplosionScope;

        public readonly List<byte[]> BroadcastedPackets = new List<byte[]>();
        public readonly List<byte[]> UplinkPackets = new List<byte[]>();

        internal static bool IsShadowPlayer(GameActor actor)
        {
            PlayerController pc = actor as PlayerController;
            return pc != null && shadowPlayerSet.Contains(pc);
        }

        internal static bool IsShadowProjectile(Projectile p)
        {
            return p != null && shadowProjectiles.Contains(p);
        }

        private static bool ExplosionVisualPrefabSafe(GameObject prefab, int depth)
        {
            return prefab != null && !prefab.unsafePrefab;
        }

        private bool BroadcastWorldPacket(byte[] packet)
        {
            BroadcastedPackets.Add(packet);
            return true;
        }

        private SendResult TrySendWorldPacketToPeer(byte[] packet, Peer peer)
        {
            UplinkPackets.Add(packet);
            return SendResult.Sent;
        }

        public static void ResetTestState(EtgMultiplayerPlugin plugin)
        {
            Instance = plugin;
            shadowPlayerSet.Clear();
            shadowProjectiles.Clear();
            shadowEffectFrames.Clear();
            shadowActionDepth = 0;
            shadowEffectDepth = 0;
            activePlayerExplosionSource = null;
            pendingPlayerExplosionSource = null;
            nativeExplosionScope = null;
            Exploder.Reset();
            SpawnManager.Reset();
            AkSoundEngine.Reset();
            GameManager.Instance.MainCameraController.Reset();
            UnityEngine.Object.DestroyCount = 0;
            plugin.BroadcastedPackets.Clear();
            plugin.UplinkPackets.Clear();
            plugin.compatExploderEffectPrefabs.Clear();
            plugin.compatExploderPrefabsIndexed = false;
            PickupObjectDatabase.Instance.Objects.Clear();
            GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultSmallExplosionData = null;
            plugin.ClearCompatExploderVfx();
        }

        public static int RunAllTests()
        {
            int passed = 0;
            int failed = 0;
            Action<string, Action> run = delegate(string name, Action body)
            {
                try
                {
                    body();
                    Console.WriteLine("PASS " + name);
                    passed++;
                }
                catch (Exception ex)
                {
                    Console.WriteLine("FAIL " + name + " :: " + ex.Message);
                    failed++;
                }
            };

            run("Wire_RoundTrip_ValidFrame", delegate
            {
                CompatExploderVfxWire.Frame f = new CompatExploderVfxWire.Frame
                {
                    OwnerSlot = 1,
                    Flags = CompatExploderVfxWire.FlagPlayDefaultSfx | CompatExploderVfxWire.FlagRotateToNormal
                        | CompatExploderVfxWire.FlagDoScreenShake | CompatExploderVfxWire.FlagIsFreeze,
                    Sequence = 42u,
                    X = 12.5f,
                    Y = -7.25f,
                    NormalX = 0f,
                    NormalY = 1f,
                    Radius = 3.5f,
                    ShakeMagnitude = 1.2f,
                    ShakeTime = 0.4f,
                    EffectHash = CompatExploderVfxWire.HashEffectName("ModCustomBlastVfx")
                };
                Assert(CompatExploderVfxWire.Message == 0x3D, "opcode must be 0x3D");
                Assert(CompatExploderVfxWire.Message < 0x38 || CompatExploderVfxWire.Message > 0x3A, "must not use 0x38-0x3A");
                Assert(CompatExploderVfxWire.Message != 0xC5, "must not use 0xC5");
                byte[] pkt = CompatExploderVfxWire.Encode(f, 255);
                Assert(pkt != null && pkt.Length == CompatExploderVfxWire.Size, "packet length 44");
                CompatExploderVfxWire.Frame d;
                Assert(CompatExploderVfxWire.TryRead(pkt, 255, out d), "TryRead must succeed");
                Assert(d.OwnerSlot == 1 && d.Flags == f.Flags && d.Sequence == 42u, "header fields match");
                Assert(d.X == 12.5f && d.Y == -7.25f && d.NormalX == 0f && d.NormalY == 1f, "pos/normal match");
                Assert(d.Radius == 3.5f && d.ShakeMagnitude == 1.2f && d.ShakeTime == 0.4f && d.EffectHash == f.EffectHash, "metrics match");
            });

            run("Wire_TryEncode_ZeroGcBufferReuse", delegate
            {
                byte[] buf = new byte[CompatExploderVfxWire.Size];
                CompatExploderVfxWire.Frame f = new CompatExploderVfxWire.Frame
                {
                    OwnerSlot = 0, Flags = CompatExploderVfxWire.FlagUseDefaultExplosion, Sequence = 9u,
                    X = 1f, Y = 2f, NormalX = 1f, NormalY = 0f, Radius = 2.5f, ShakeMagnitude = 0.5f, ShakeTime = 0.2f, EffectHash = 123u
                };
                Assert(CompatExploderVfxWire.TryEncode(ref f, 255, buf), "TryEncode into reusable buffer");
                CompatExploderVfxWire.Frame d;
                Assert(CompatExploderVfxWire.TryRead(buf, 255, out d) && d.Sequence == 9u && d.EffectHash == 123u, "decoded from buffer");
            });

            run("Wire_HashEffectName_DeterministicAndNonZero", delegate
            {
                Assert(CompatExploderVfxWire.HashEffectName(null) == 0u, "null hashes to 0");
                Assert(CompatExploderVfxWire.HashEffectName("") == 0u, "empty hashes to 0");
                uint h1 = CompatExploderVfxWire.HashEffectName("VFX_Custom_Blast_A");
                uint h2 = CompatExploderVfxWire.HashEffectName("VFX_Custom_Blast_A");
                uint h3 = CompatExploderVfxWire.HashEffectName("VFX_Custom_Blast_B");
                Assert(h1 != 0u && h1 == h2 && h1 != h3, "hash deterministic and distinct");
            });

            run("Capture_GenericExploder_EmitsPacket", delegate
            {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin { hosting = true, IsClient = false, mySlot = 0 };
                ResetTestState(p);
                GameObject vfx = new GameObject("ModBlastVfx");
                ExplosionData data = new ExplosionData
                {
                    damageRadius = 4f, playDefaultSFX = true, doScreenShake = true,
                    ss = new ScreenShakeSettings { magnitude = 1.5f, time = 0.3f }, effect = vfx
                };
                CompatExploderVfxPostfix(new Vector3(10f, 20f, 0f), data, new Vector2(0f, 1f), CoreDamageTypes.None);
                Assert(p.BroadcastedPackets.Count == 1, "host emits 1 packet");
                CompatExploderVfxWire.Frame d;
                Assert(CompatExploderVfxWire.TryRead(p.BroadcastedPackets[0], 255, out d), "valid packet");
                Assert(d.Radius == 4f && d.X == 10f && d.Y == 20f, "captured coordinates and radius");
            });

            run("Capture_UseDefaultExplosion_OuterRedirectSkipped", delegate
            {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin { hosting = true, IsClient = false, mySlot = 0 };
                ResetTestState(p);
                ExplosionData def = new ExplosionData { useDefaultExplosion = true, damageRadius = 3f, effect = new GameObject("DefaultBlast") };
                GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultExplosionData = def;
                ExplosionData outer = new ExplosionData { useDefaultExplosion = true, damageRadius = 3f };
                CompatExploderVfxPostfix(new Vector3(5f, 6f, 0f), outer, Vector2.zero, CoreDamageTypes.None);
                Assert(p.BroadcastedPackets.Count == 0, "outer useDefaultExplosion redirect skipped");
                CompatExploderVfxPostfix(new Vector3(5f, 6f, 0f), def, Vector2.zero, CoreDamageTypes.None);
                Assert(p.BroadcastedPackets.Count == 1, "resolved default explosion emits once");
            });

            run("Receiver_PureVisualReplay_ZeroDamageZeroKnockbackZeroBreakZeroRebroadcast", delegate
            {
                EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { hosting = false, IsClient = true, mySlot = 1 };
                ResetTestState(client);
                GameObject vfx = new GameObject("DefaultBlast");
                ExplosionDebrisLauncher launcher = new ExplosionDebrisLauncher();
                vfx.launchers.Add(launcher);
                vfx.transform.scorchChild = new GameObject("scorch");
                GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultExplosionData = new ExplosionData { effect = vfx };

                CompatExploderVfxWire.Frame f = new CompatExploderVfxWire.Frame
                {
                    OwnerSlot = 0,
                    Flags = CompatExploderVfxWire.FlagPlayDefaultSfx | CompatExploderVfxWire.FlagRotateToNormal
                        | CompatExploderVfxWire.FlagDoScreenShake | CompatExploderVfxWire.FlagUseDefaultExplosion,
                    Sequence = 77u, X = 14f, Y = 22f, NormalX = 1f, NormalY = 0f,
                    Radius = 5f, ShakeMagnitude = 1.2f, ShakeTime = 0.35f, EffectHash = 0u
                };
                byte[] pkt = CompatExploderVfxWire.Encode(f, 255);
                client.HandleCompatExploderVfx(pkt);

                Assert(SpawnManager.SpawnVfxCount == 1, "visual VFX spawned once");
                Assert(launcher.LaunchCount == 1 && launcher.LastNormal.x == 1f, "debris launcher fired with normal");
                Assert(vfx.transform.scorchChild.layer == 17, "scorch moved to BG_Critical");
                Assert(AkSoundEngine.PostEventCount == 1 && AkSoundEngine.LastEvent == "Play_WPN_grenade_blast_01", "default SFX played");
                Assert(GameManager.Instance.MainCameraController.ShakeCount == 1, "screen shake played");
                Assert(Exploder.ExplodeCalls == 0, "NEVER calls Exploder.Explode");
                Assert(Exploder.RadialDamageCalls == 0 && Exploder.RadialKnockbackCalls == 0 && Exploder.BreakableCalls == 0, "zero gameplay side effects");
                Assert(client.BroadcastedPackets.Count == 0 && client.UplinkPackets.Count == 0, "zero re-broadcast");
            });

            run("Receiver_ReentrancyGuard_BlocksNestedExplodeCapture", delegate
            {
                EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { hosting = false, IsClient = true, mySlot = 1 };
                ResetTestState(client);
                GameObject vfx = new GameObject("ReentrantVfx");
                GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultExplosionData = new ExplosionData { effect = vfx };
                ExplosionData nested = new ExplosionData { damageRadius = 2f, effect = vfx };
                SpawnManager.OnSpawnVfxCallback = delegate
                {
                    CompatExploderVfxPostfix(new Vector3(1f, 2f, 0f), nested, Vector2.zero, CoreDamageTypes.None);
                };
                CompatExploderVfxWire.Frame f = new CompatExploderVfxWire.Frame
                {
                    OwnerSlot = 0, Flags = CompatExploderVfxWire.FlagUseDefaultExplosion, Sequence = 88u,
                    X = 1f, Y = 2f, Radius = 2f
                };
                client.HandleCompatExploderVfx(CompatExploderVfxWire.Encode(f, 255));
                Assert(SpawnManager.SpawnVfxCount == 1, "visual replayed");
                Assert(client.UplinkPackets.Count == 0 && client.BroadcastedPackets.Count == 0, "reentrant Explode capture blocked");
            });

            run("HostUplink_ClientExplosion_ReplaysAndRelaysOnce", delegate
            {
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting = true, IsClient = false, mySlot = 0 };
                ResetTestState(host);
                GameObject vfx = new GameObject("DefaultBlast");
                GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultExplosionData = new ExplosionData { effect = vfx };
                CompatExploderVfxWire.Frame f = new CompatExploderVfxWire.Frame
                {
                    OwnerSlot = 2, Flags = CompatExploderVfxWire.FlagUseDefaultExplosion, Sequence = 5u,
                    X = 8f, Y = 9f, Radius = 3f
                };
                byte[] pkt = CompatExploderVfxWire.Encode(f, 255);
                host.HandleCompatExploderVfxUplink(pkt, new Peer { assignedSlot = 2 });
                Assert(SpawnManager.SpawnVfxCount == 1 && Exploder.ExplodeCalls == 0, "host replayed pure visual");
                Assert(host.BroadcastedPackets.Count == 1, "host relayed to other peers");

                // Client on slot 2 ignores its own relayed packet
                EtgMultiplayerPlugin senderClient = new EtgMultiplayerPlugin { hosting = false, IsClient = true, mySlot = 2 };
                ResetTestState(senderClient);
                senderClient.HandleCompatExploderVfx(pkt);
                Assert(SpawnManager.SpawnVfxCount == 0, "sender client skips own slot");
            });

            run("Ownership_PR18_vs_PR20_Isolation", delegate
            {
                Assert(CompatExploderVfxGate.ResolveEventOwner(false) == CompatVfxEventOwner.ProjectileHitOrDeath, "non-explosive -> PR18");
                Assert(CompatExploderVfxGate.ResolveEventOwner(true) == CompatVfxEventOwner.ExploderBlast, "explosive -> PR20");

                CompatExploderVfxGate gate = new CompatExploderVfxGate();
                CompatExploderSuppressReason reason;
                CompatExploderVfxWire.Frame blast = new CompatExploderVfxWire.Frame
                {
                    OwnerSlot = 0, Flags = 0, Sequence = 1u, X = 1f, Y = 1f, Radius = 2f
                };
                // Case 1: PR20 claims source 101 -> PR18 must yield
                Assert(gate.TryAcceptSend(ref blast, 101, 1000u, out reason), "PR20 claims source 101");
                Assert(!gate.TryClaimSourceOwner(101, CompatVfxEventOwner.ProjectileHitOrDeath, 1010u), "PR18 blocked on PR20-owned source");

                // Case 2: PR18 claims source 202 -> PR20 must suppress with OwnedByPr18
                Assert(gate.TryClaimSourceOwner(202, CompatVfxEventOwner.ProjectileHitOrDeath, 2000u), "PR18 claims source 202");
                Assert(gate.ShouldSuppressCapture(false, false, 0, 0, 0, false, 202, 2020u, out reason)
                    && reason == CompatExploderSuppressReason.OwnedByPr18, "PR20 suppressed on PR18-owned source");
            });

            run("Guard_ShadowPlayer_Suppressed", delegate
            {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin { hosting = true, IsClient = false, mySlot = 0 };
                ResetTestState(p);
                PlayerController shadow = new PlayerController();
                shadowPlayerSet.Add(shadow);
                activePlayerExplosionSource = new PlayerExplosionSource { player = shadow };
                ExplosionData data = new ExplosionData { damageRadius = 3f, effect = new GameObject("Blast") };
                CompatExploderVfxPostfix(new Vector3(1f, 1f, 0f), data, Vector2.zero, CoreDamageTypes.None);
                Assert(p.BroadcastedPackets.Count == 0, "IsShadowPlayer suppresses broadcast");

                CompatExploderVfxGate gate = new CompatExploderVfxGate();
                CompatExploderSuppressReason r;
                Assert(gate.ShouldSuppressCapture(true, false, 0, 0, 0, false, 0, 100u, out r)
                    && r == CompatExploderSuppressReason.ShadowPlayer, "reason ShadowPlayer");
            });

            run("Guard_ShadowProjectile_Suppressed", delegate
            {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin { hosting = true, IsClient = false, mySlot = 0 };
                ResetTestState(p);
                Projectile sp = new Projectile();
                shadowProjectiles.Add(sp);
                shadowEffectFrames.Add(sp);
                ExplosionData data = new ExplosionData { damageRadius = 3f, effect = new GameObject("Blast") };
                CompatExploderVfxPostfix(new Vector3(2f, 2f, 0f), data, Vector2.zero, CoreDamageTypes.None);
                Assert(p.BroadcastedPackets.Count == 0, "IsShadowProjectile suppresses broadcast");

                CompatExploderVfxGate gate = new CompatExploderVfxGate();
                CompatExploderSuppressReason r;
                Assert(gate.ShouldSuppressCapture(false, true, 0, 0, 0, false, 0, 100u, out r)
                    && r == CompatExploderSuppressReason.ShadowProjectile, "reason ShadowProjectile");
            });

            run("Guard_ShadowActionDepth_Suppressed", delegate
            {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin { hosting = true, IsClient = false, mySlot = 0 };
                ResetTestState(p);
                shadowActionDepth = 1;
                ExplosionData data = new ExplosionData { damageRadius = 3f, effect = new GameObject("Blast") };
                CompatExploderVfxPostfix(new Vector3(3f, 3f, 0f), data, Vector2.zero, CoreDamageTypes.None);
                Assert(p.BroadcastedPackets.Count == 0, "shadowActionDepth suppresses broadcast");

                CompatExploderVfxGate gate = new CompatExploderVfxGate();
                CompatExploderSuppressReason r;
                Assert(gate.ShouldSuppressCapture(false, false, 1, 0, 0, false, 0, 100u, out r)
                    && r == CompatExploderSuppressReason.ShadowActionDepth, "reason ShadowActionDepth");
            });

            run("Guard_ShadowEffectDepth_Suppressed", delegate
            {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin { hosting = true, IsClient = false, mySlot = 0 };
                ResetTestState(p);
                shadowEffectDepth = 1;
                ExplosionData data = new ExplosionData { damageRadius = 3f, effect = new GameObject("Blast") };
                CompatExploderVfxPostfix(new Vector3(4f, 4f, 0f), data, Vector2.zero, CoreDamageTypes.None);
                Assert(p.BroadcastedPackets.Count == 0, "shadowEffectDepth suppresses broadcast");

                CompatExploderVfxGate gate = new CompatExploderVfxGate();
                CompatExploderSuppressReason r;
                Assert(gate.ShouldSuppressCapture(false, false, 0, 1, 0, false, 0, 100u, out r)
                    && r == CompatExploderSuppressReason.ShadowEffectDepth, "reason ShadowEffectDepth");
            });

            run("Guard_DedicatedChannel_NativeExplosionScope_Suppressed", delegate
            {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin { hosting = true, IsClient = false, mySlot = 0 };
                ResetTestState(p);
                nativeExplosionScope = new object();
                ExplosionData data = new ExplosionData { damageRadius = 3f, effect = new GameObject("Blast") };
                CompatExploderVfxPostfix(new Vector3(5f, 5f, 0f), data, Vector2.zero, CoreDamageTypes.None);
                Assert(p.BroadcastedPackets.Count == 0, "nativeExplosionScope (0xB5) suppresses PR20 duplicate");
            });

            run("Dedup_SenderWindow_SuppressesDuplicateWithin40ms", delegate
            {
                CompatExploderVfxGate gate = new CompatExploderVfxGate();
                CompatExploderSuppressReason r;
                CompatExploderVfxWire.Frame f = new CompatExploderVfxWire.Frame
                {
                    OwnerSlot = 0, Sequence = 1u, X = 10f, Y = 20f, Radius = 3f, EffectHash = 99u
                };
                Assert(gate.TryAcceptSend(ref f, 0, 1000u, out r), "first send accepted");
                f.Sequence = 2u;
                Assert(!gate.TryAcceptSend(ref f, 0, 1025u, out r) && r == CompatExploderSuppressReason.DuplicateEvent, "dup within 40ms rejected");
                f.Sequence = 3u;
                Assert(gate.TryAcceptSend(ref f, 0, 1045u, out r), "send after 40ms window accepted");
            });

            run("Dedup_ReceiverWindow_SuppressesDuplicateSequence", delegate
            {
                CompatExploderVfxGate gate = new CompatExploderVfxGate();
                CompatExploderSuppressReason r;
                CompatExploderVfxWire.Frame f = new CompatExploderVfxWire.Frame
                {
                    OwnerSlot = 0, Sequence = 55u, X = 1f, Y = 2f, Radius = 2f
                };
                Assert(gate.TryAcceptReceive(ref f, 1, true, out r), "first receive accepted");
                Assert(!gate.TryAcceptReceive(ref f, 1, true, out r) && r == CompatExploderSuppressReason.DuplicateEvent, "duplicate seq rejected");
            });

            run("Wire_Reject_NaN_CoordinatesAndRadius", delegate
            {
                CompatExploderVfxWire.Frame f = new CompatExploderVfxWire.Frame { OwnerSlot = 0, Sequence = 1u, X = float.NaN, Y = 0f, Radius = 2f };
                Assert(!CompatExploderVfxWire.ValidFrame(ref f), "NaN X rejected");
                f.X = 0f; f.Y = float.NaN;
                Assert(!CompatExploderVfxWire.ValidFrame(ref f), "NaN Y rejected");
                f.Y = 0f; f.Radius = float.NaN;
                Assert(!CompatExploderVfxWire.ValidFrame(ref f), "NaN Radius rejected");
                f.Radius = 2f; f.ShakeMagnitude = float.NaN;
                Assert(!CompatExploderVfxWire.ValidFrame(ref f), "NaN ShakeMagnitude rejected");
            });

            run("Wire_Reject_Infinity_CoordinatesAndRadius", delegate
            {
                CompatExploderVfxWire.Frame f = new CompatExploderVfxWire.Frame { OwnerSlot = 0, Sequence = 1u, X = float.PositiveInfinity, Radius = 2f };
                Assert(!CompatExploderVfxWire.ValidFrame(ref f), "+Inf X rejected");
                f.X = 0f; f.Y = float.NegativeInfinity;
                Assert(!CompatExploderVfxWire.ValidFrame(ref f), "-Inf Y rejected");
                f.Y = 0f; f.Radius = float.PositiveInfinity;
                Assert(!CompatExploderVfxWire.ValidFrame(ref f), "+Inf Radius rejected");
                f.Radius = 2f; f.NormalX = float.NegativeInfinity;
                Assert(!CompatExploderVfxWire.ValidFrame(ref f), "-Inf NormalX rejected");
            });

            run("Wire_Reject_NegativeRadius_And_OversizedRadius", delegate
            {
                CompatExploderVfxWire.Frame neg = new CompatExploderVfxWire.Frame { OwnerSlot = 0, Sequence = 1u, Radius = -0.01f };
                Assert(!CompatExploderVfxWire.ValidFrame(ref neg) && CompatExploderVfxWire.Encode(neg, 255) == null, "negative radius rejected");
                CompatExploderVfxWire.Frame big = new CompatExploderVfxWire.Frame { OwnerSlot = 0, Sequence = 1u, Radius = 64.01f };
                Assert(!CompatExploderVfxWire.ValidFrame(ref big) && CompatExploderVfxWire.Encode(big, 255) == null, "oversized radius rejected");
            });

            run("Wire_Reject_Truncated_And_Oversized_Packets", delegate
            {
                CompatExploderVfxWire.Frame d;
                Assert(!CompatExploderVfxWire.TryRead(null, 255, out d), "null rejected");
                Assert(!CompatExploderVfxWire.TryRead(new byte[0], 255, out d), "0B rejected");
                Assert(!CompatExploderVfxWire.TryRead(new byte[8], 255, out d), "8B rejected");
                Assert(!CompatExploderVfxWire.TryRead(new byte[43], 255, out d), "43B truncated rejected");
                Assert(!CompatExploderVfxWire.TryRead(new byte[45], 255, out d), "45B oversized rejected");
            });

            run("Wire_Reject_ForgedHeader_WrongMagicOpcodeRevisionSlotFlagsSeqZero", delegate
            {
                CompatExploderVfxWire.Frame valid = new CompatExploderVfxWire.Frame { OwnerSlot = 0, Flags = 1, Sequence = 10u, Radius = 2f };
                byte[] basePkt = CompatExploderVfxWire.Encode(valid, 255);
                Assert(basePkt != null, "base packet valid");

                byte[] badMagic = (byte[])basePkt.Clone(); badMagic[0] ^= 0xFF;
                Assert(!CompatExploderVfxWire.Valid(badMagic, 255), "bad magic rejected");

                byte[] badOp = (byte[])basePkt.Clone(); badOp[4] = 0x38;
                Assert(!CompatExploderVfxWire.Valid(badOp, 255), "wrong opcode rejected");

                byte[] badRev = (byte[])basePkt.Clone(); badRev[7] = 254;
                Assert(!CompatExploderVfxWire.Valid(badRev, 255), "wrong revision rejected");

                byte[] badSlot = (byte[])basePkt.Clone(); badSlot[5] = 4;
                Assert(!CompatExploderVfxWire.Valid(badSlot, 255), "invalid slot 4 rejected");

                byte[] badFlags = (byte[])basePkt.Clone(); badFlags[6] = 0x20;
                Assert(!CompatExploderVfxWire.Valid(badFlags, 255), "reserved flag bit rejected");

                byte[] zeroSeq = (byte[])basePkt.Clone(); zeroSeq[8] = 0; zeroSeq[9] = 0; zeroSeq[10] = 0; zeroSeq[11] = 0;
                Assert(!CompatExploderVfxWire.Valid(zeroSeq, 255), "sequence 0 rejected");
            });

            run("HostUplink_Reject_SpoofedOwnerSlot", delegate
            {
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting = true, IsClient = false, mySlot = 0 };
                ResetTestState(host);
                GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultExplosionData = new ExplosionData { effect = new GameObject("Def") };
                CompatExploderVfxWire.Frame f = new CompatExploderVfxWire.Frame { OwnerSlot = 1, Sequence = 7u, Radius = 2f };
                host.HandleCompatExploderVfxUplink(CompatExploderVfxWire.Encode(f, 255), new Peer { assignedSlot = 2 });
                Assert(SpawnManager.SpawnVfxCount == 0 && host.BroadcastedPackets.Count == 0, "spoofed slot rejected");
            });

            run("Receiver_UnsafePrefab_FailClosed", delegate
            {
                EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { hosting = false, IsClient = true, mySlot = 1 };
                ResetTestState(client);
                GameObject unsafeVfx = new GameObject("BadPrefab") { unsafePrefab = true };
                GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultExplosionData = new ExplosionData { effect = unsafeVfx };
                CompatExploderVfxWire.Frame f = new CompatExploderVfxWire.Frame
                {
                    OwnerSlot = 0, Flags = CompatExploderVfxWire.FlagUseDefaultExplosion, Sequence = 99u, Radius = 2f
                };
                client.HandleCompatExploderVfx(CompatExploderVfxWire.Encode(f, 255));
                Assert(SpawnManager.SpawnVfxCount == 0 && Exploder.ExplodeCalls == 0, "unsafe prefab refused");
            });

            run("Receiver_ColdCache_LazyIndexesDatabaseAndSharedPrefabs", delegate
            {
                EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { hosting = false, IsClient = true, mySlot = 1 };
                ResetTestState(client);
                GameObject fallbackVfx = new GameObject("DefaultBlast");
                GameObject smallVfx = new GameObject("SmallSharedBlast");
                GameObject freezeVfx = new GameObject("ModFreezeBlast");
                GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultExplosionData = new ExplosionData { effect = fallbackVfx };
                GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultSmallExplosionData = new ExplosionData { effect = smallVfx };
                PickupObject item = new PickupObject();
                GameObject itemGo = new GameObject("CustomBombItem");
                item.gameObject = itemGo;
                item.transform = itemGo.transform;
                itemGo.components.Add(item);
                ExplosionModifierStub holder = new ExplosionModifierStub { explosion = new ExplosionData { effect = freezeVfx } };
                holder.gameObject = itemGo;
                itemGo.components.Add(holder);
                PickupObjectDatabase.Instance.Objects.Add(item);

                uint freezeHash = CompatExploderVfxWire.HashEffectName("ModFreezeBlast");
                CompatExploderVfxWire.Frame fFreeze = new CompatExploderVfxWire.Frame
                {
                    OwnerSlot = 0, Flags = CompatExploderVfxWire.FlagIsFreeze, Sequence = 100u, Radius = 2f, EffectHash = freezeHash
                };
                client.HandleCompatExploderVfx(CompatExploderVfxWire.Encode(fFreeze, 255));
                Assert(SpawnManager.SpawnVfxCount == 1 && ReferenceEquals(SpawnManager.LastPrefab, freezeVfx), "cold cache resolved custom item explosion");

                uint smallHash = CompatExploderVfxWire.HashEffectName("SmallSharedBlast");
                CompatExploderVfxWire.Frame fSmall = new CompatExploderVfxWire.Frame
                {
                    OwnerSlot = 0, Flags = 0, Sequence = 101u, Radius = 1.5f, EffectHash = smallHash
                };
                client.HandleCompatExploderVfx(CompatExploderVfxWire.Encode(fSmall, 255));
                Assert(SpawnManager.SpawnVfxCount == 2 && ReferenceEquals(SpawnManager.LastPrefab, smallVfx), "resolved sharedSettings small explosion");

                CompatExploderVfxWire.Frame fUnknown = new CompatExploderVfxWire.Frame
                {
                    OwnerSlot = 0, Flags = 0, Sequence = 102u, Radius = 2f, EffectHash = 0x12345678u
                };
                client.HandleCompatExploderVfx(CompatExploderVfxWire.Encode(fUnknown, 255));
                Assert(SpawnManager.SpawnVfxCount == 3 && ReferenceEquals(SpawnManager.LastPrefab, fallbackVfx), "unknown hash falls back cleanly");
            });

            Console.WriteLine("CLR_SUMMARY passed=" + passed + " failed=" + failed + " total=" + (passed + failed));
            return failed == 0 ? 0 : 1;
        }

        private static void Assert(bool cond, string msg)
        {
            if (!cond) throw new InvalidOperationException(msg);
        }

        public static int Main(string[] args)
        {
            return RunAllTests();
        }
    }
}
