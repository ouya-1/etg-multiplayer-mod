#if LIFEORB_DISPLAY_ONLY
namespace Dungeonator { }
namespace UnityEngine
{
    public class Object { public static int destroyed; public static void Destroy(Object obj) { destroyed++; } }
    public class GameObject : Object
    {
        public readonly Transform transform = new Transform();
        public tk2dBaseSprite sprite;
        public GameObject(string name = null) { }
        public T GetComponent<T>() where T : class { return sprite as T; }
    }
    public class Transform
    {
        public Transform parent; public Vector3 localPosition, localScale; public Quaternion localRotation;
        public Vector3 position { get { return localPosition; } set { localPosition = value; } }
    }
    public struct Vector3
    {
        public float y;
        public static Vector3 up { get { return new Vector3 { y = 1 }; } }
        public Vector3 ToVector3ZUp() { return this; }
        public Vector3 QuantizeFloor(float grid) { return this; }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3 { y = a.y + b.y }; }
    }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
}
public class tk2dBaseSprite
{
    public enum Anchor { MiddleCenter }
    public tk2dBaseSprite attachParent;
    public UnityEngine.Vector3 WorldCenter, placed;
    public float HeightOffGround;
    public int attaches, detaches;
    public void PlaceAtPositionByAnchor(UnityEngine.Vector3 p, Anchor a) { placed = p; }
    public void AttachRenderer(tk2dBaseSprite s) { s.attachParent = this; attaches++; }
    public void DetachRenderer(tk2dBaseSprite s) { s.attachParent = null; detaches++; }
}
public class Gun
{
    public int PickupObjectId;
    public string idleAnimation;
    public PlayerController CurrentOwner;
    public UnityEngine.Transform barrelOffset = new UnityEngine.Transform();
    public LifeOrbGunModifier modifier;
    public T GetComponent<T>() where T : class { return modifier as T; }
}
public class LifeOrbGunModifier { public UnityEngine.GameObject OverheadVFX, OnBurstGunVFX; }
public class PlayerController { public Gun CurrentGun; }
public class HealthHaver { }
public class GameManager {
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer;
}
public class SpawnManager
{
    public static readonly SpawnManager Instance = new SpawnManager();
    public readonly UnityEngine.Transform VFX = new UnityEngine.Transform();
    public static int bursts, shows, retired;
    public static float burstY;
    public static string order = "";
    public static bool pooled = true;
    public static UnityEngine.GameObject lastShown;
    public static UnityEngine.GameObject SpawnVFX(UnityEngine.GameObject prefab)
    { shows++; order += "S"; return lastShown = new UnityEngine.GameObject { sprite = new tk2dBaseSprite() }; }
    public static UnityEngine.GameObject SpawnVFX(UnityEngine.GameObject prefab, UnityEngine.Vector3 p, UnityEngine.Quaternion r)
    { bursts++; order += "B"; burstY = p.y; return new UnityEngine.GameObject(); }
    public static bool Despawn(UnityEngine.GameObject go)
    { if (go.transform.parent != Instance.VFX) throw new Exception("pool reparent"); retired++; order += "R"; return pooled; }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly WeaponsFixture weaponsState = new WeaponsFixture();
        private sealed class Peer
        {
            public ushort remoteGunId;
            public byte remoteGunState, remotePhase, remoteOperationFlags;
            public bool hasLifeOrbReleasePose; public uint lastLifeOrbReleasePose;
            public readonly Gate poseGate = new Gate();
        }
        private sealed class Gate { public readonly Mark Watermark = new Mark(); }
        private sealed class Mark { public bool HasPoseSeq; public uint PoseSeq; }
        private struct RemoteGunVisual { public GameObject go, body; public bool mirrored; }
        private sealed class GunVisualResource { public Gun nativeGun; }
        private readonly GunVisualResource resource = new GunVisualResource();
        private int resolves, missingLogs;
        private GunVisualResource ResolveGunVisual(ushort id) { if (id != LifeOrbGunId) throw new Exception(); resolves++; return resource; }
        private tk2dBaseSprite BodySpriteFor(int slot, GameObject body) { return body.sprite; }
        private void LogBoth(string message) { if (message.StartsWith("lifeorb template unavailable")) missingLogs++; }
        private static int checks;
        private static void Check(bool ok, string label) { if (!ok) throw new Exception(label); checks++; }
        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted;
        private int releases;
        private readonly Counters activeEffectsState = new Counters();
        private class Counters { public long lifeOrbStored, lifeOrbCleared, lifeOrbHookLogs; }
        private void QueueGunVfxEvent(Gun gun, byte kind) {
            if (gun == GameManager.Instance.PrimaryPlayer.CurrentGun && kind == GunVfxLifeOrbRelease) releases++;
        }
        private static void VerifySoulOwner() {
            var sender = new EtgMultiplayerPlugin { sessionStarted = true };
            Instance = sender;
            var player = new PlayerController();
            GameManager.Instance.PrimaryPlayer = player;
            var held = new Gun { PickupObjectId = LifeOrbGunId, CurrentOwner = player,
                modifier = new LifeOrbGunModifier(), idleAnimation = "life_orb_full_idle" };
            player.CurrentGun = held;
            LifeOrbSoulStoredPostfix(held.modifier, player, 10f, true, null);
            Check(sender.weaponsState.lifeOrbStateBits == LifeOrbSoulStateBit, "stored soul missing");
            var other = new Gun { PickupObjectId = LifeOrbGunId, modifier = new LifeOrbGunModifier() };
            LifeOrbSoulClearedPostfix(other.modifier, true, other);
            Check(sender.weaponsState.lifeOrbStateBits == LifeOrbSoulStateBit && sender.releases == 0,
                "unrelated Life Orb disable cleared the held soul");
            held.idleAnimation = string.Empty;
            LifeOrbSoulClearedPostfix(held.modifier, false, held);
            Check(sender.weaponsState.lifeOrbStateBits == 0 && sender.releases == 1, "held orb release");
            held.idleAnimation = "life_orb_full_idle";
            LifeOrbSoulStoredPostfix(held.modifier, player, 10f, true, null);
            player.CurrentGun = null;
            held.idleAnimation = string.Empty;
            LifeOrbSoulClearedPostfix(held.modifier, true, held);
            LifeOrbSoulClearedPostfix(held.modifier, true, held);
            Check(sender.weaponsState.lifeOrbStateBits == 0 && sender.releases == 1
                && sender.activeEffectsState.lifeOrbCleared == 2, "unequip must retire once without a burst");
            Instance = null;
        }
        public static string VerifyRemoteOrbDisplay()
        {
            VerifySoulOwner();
            var host = new EtgMultiplayerPlugin(); var display = host.weaponsState.lifeOrb;
            var peer = new Peer { remoteGunId = LifeOrbGunId, remoteGunState = LifeOrbSoulStateBit };
            var sprite = new tk2dBaseSprite { WorldCenter = new Vector3 { y = 3 } };
            var visual = new RemoteGunVisual { go = new GameObject(), body = new GameObject { sprite = sprite }, mirrored = true };
            var gun = new Gun { modifier = new LifeOrbGunModifier { OverheadVFX = new GameObject(), OnBurstGunVFX = new GameObject() } };
            gun.barrelOffset.localPosition = new Vector3 { y = 7 }; host.resource.nativeGun = gun;
            host.ReplayRemoteLifeOrb(1, null, visual);
            peer.remoteGunId = 550; host.ReplayRemoteLifeOrb(1, peer, visual); peer.remoteGunId = LifeOrbGunId;
            host.ReplayRemoteLifeOrb(1, peer, new RemoteGunVisual { go = visual.go });
            host.ReplayRemoteLifeOrb(1, peer, new RemoteGunVisual { body = visual.body });
            Check(display.DescribeLifeOrb() == " lifeorb=show0:rel0:ret0:miss0:smp0:st0", "reject before creating slot");
            host.ReplayRemoteLifeOrb(1, peer, visual); host.ReplayRemoteLifeOrb(1, peer, visual);
            Check(SpawnManager.order == "S" && sprite.attaches == 1 && host.resolves == 1, "held soul shown once");
            Check(SpawnManager.lastShown.transform.parent == visual.body.transform, "body parent");
            Check(SpawnManager.lastShown.sprite.placed.y == 4 && SpawnManager.lastShown.sprite.HeightOffGround == .2f, "center, lift and height");
            peer.remoteOperationFlags = FlagLifeOrbRelease; host.ReplayRemoteLifeOrb(1, peer, visual);
            Check(!peer.hasLifeOrbReleasePose && SpawnManager.bursts == 0, "no accepted pose");
            var mark = peer.poseGate.Watermark; mark.HasPoseSeq = true; mark.PoseSeq = uint.MaxValue;
            peer.remotePhase = PhaseFire; host.ReplayRemoteLifeOrb(1, peer, visual);
            peer.remotePhase = 0; peer.remoteOperationFlags |= FlagFireCaptured; host.ReplayRemoteLifeOrb(1, peer, visual);
            Check(!peer.hasLifeOrbReleasePose && SpawnManager.bursts == 0, "two fire exclusions");
            peer.remoteOperationFlags = FlagLifeOrbRelease; host.ReplayRemoteLifeOrb(1, peer, visual);
            Check(SpawnManager.order == "SBRS" && sprite.detaches == 1 && peer.lastLifeOrbReleasePose == uint.MaxValue, "release before showing new soul");
            Check(SpawnManager.burstY == -7 && peer.hasLifeOrbReleasePose, "mirrored template barrel");
            host.ReplayRemoteLifeOrb(1, peer, visual); Check(SpawnManager.bursts == 1, "duplicate draw");
            display.RetireRemoteLifeOrb(1); host.ReplayRemoteLifeOrb(1, peer, visual);
            Check(SpawnManager.order == "SBRSRS" && SpawnManager.bursts == 1, "visual reset preserves peer consumption");
            mark.PoseSeq = 0; peer.remoteGunState = 0; visual.mirrored = false;
            host.ReplayRemoteLifeOrb(1, peer, visual);
            Check(peer.lastLifeOrbReleasePose == 0 && SpawnManager.bursts == 2 && SpawnManager.burstY == 7, "wrap and unmirrored barrel");
            peer.hasLifeOrbReleasePose = false; host.ReplayRemoteLifeOrb(1, peer, visual);
            Check(SpawnManager.bursts == 3, "session consumption reset");
            mark.PoseSeq++; gun.barrelOffset = null; host.ReplayRemoteLifeOrb(1, peer, visual);
            Check(SpawnManager.bursts == 3 && peer.lastLifeOrbReleasePose == 1, "consume even on missing anchor");
            host.resource.nativeGun = null; peer.remoteGunState = LifeOrbSoulStateBit;
            host.ReplayRemoteLifeOrb(1, peer, visual); host.ReplayRemoteLifeOrb(1, peer, visual);
            Check(host.missingLogs == 1 && display.DescribeLifeOrb().Contains(":miss3:"), "missing template logged once");
            host.resource.nativeGun = gun; peer.remoteOperationFlags = 0;
            host.ReplayRemoteLifeOrb(1, peer, visual);
            for (int i = 0; i < 8192; i++) host.ReplayRemoteLifeOrb(1, peer, visual);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100000; i++) host.ReplayRemoteLifeOrb(1, peer, visual);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Check(bytes == 0 && SpawnManager.bursts == 3, "steady replay allocations and effects");
            SpawnManager.pooled = false; display.RetireRemoteLifeOrb(1); display.RetireRemoteLifeOrb(1);
            Check(UnityEngine.Object.destroyed == 1 && display.DescribeLifeOrb().EndsWith(":st0"), "pool fallback; idempotent retire");
            for (int i = 0; i <= MaxPeers; i++) host.ReplayRemoteLifeOrb(i, peer, visual);
            Check(display.DescribeLifeOrb().EndsWith(":st" + (MaxPeers + 1)), "slot limit inclusive");
            host.ReplayRemoteLifeOrb(MaxPeers + 1, peer, visual);
            Check(display.DescribeLifeOrb().EndsWith(":st1"), "eviction on following insertion");
            Check(new EtgMultiplayerPlugin().weaponsState.lifeOrb.DescribeLifeOrb() == " lifeorb=show0:rel0:ret0:miss0:smp0:st0", "isolated host");
            return "LIFEORB_DISPLAY PASS C#5 CoreCLR checks=" + checks + " draws=100000 allocated=" + bytes + " B native=false";
        }
    }
}
#else
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public static implicit operator bool(Object value) { return !ReferenceEquals(value, null); }
    }
    public class MonoBehaviour : Object
    {
        public Gun attachedGun;
        public GameObject gameObject;
        public readonly Transform transform = new Transform();
        public T GetComponent<T>() where T : class { return attachedGun as T; }
    }
    public class GameObject : Object
    {
        public readonly Transform transform = new Transform();
        public GameObject gameObject { get { return this; } }
    }
    public class Transform { public Vector3 position, localPosition; }
    public struct Vector2 { public float x, y; public static Vector2 zero { get { return new Vector2(); } } }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 up { get { return new Vector3(0f, 1f, 0f); } }
        public Vector2 XY() { return new Vector2 { x = x, y = y }; }
        public Vector3 Quantize(float step) { return this; }
    }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static int Clamp(int value, int minimum, int maximum) { return Math.Max(minimum, Math.Min(maximum, value)); }
    }
}

public class tk2dBaseSprite { }
public class HealthHaver : MonoBehaviour
{
    public AIActor aiActor;
    public void ApplyDamage(float amount, Vector2 direction, string source) { }
}
public class AIActor : MonoBehaviour
{
    public bool IsNormalEnemy = true, IsGone;
    public HealthHaver healthHaver = new HealthHaver();
    public GameObject PlayEffectOnActor(GameObject prefab, Vector3 offset, bool attached = true) { return new GameObject(); }
}
public class Room
{
    public int burstActions;
    public void ApplyActionToNearbyEnemies(Vector2 point, float radius, Action<AIActor, float> callback) { burstActions++; }
}
public class PlayerController : MonoBehaviour
{
    public Gun CurrentGun, CurrentSecondaryGun;
    public readonly Room CurrentRoom = new Room();
    public string ActorName = "fixture";
    public event Action<PlayerController, float, bool, HealthHaver> OnDealtDamageContext;
    public GameObject PlayEffectOnActor(GameObject prefab, Vector3 offset) { return new GameObject(); }
}
public class Gun : MonoBehaviour
{
    public int PickupObjectId = 595;
    public PlayerController CurrentOwner;
    public Action<PlayerController, Gun, bool> OnReloadPressed;
    public bool IsFiring, IsReloading;
    public int ClipShotsRemaining = 10, ClipCapacity = 10;
    public string idleAnimation;
    public readonly Transform barrelOffset = new Transform();
    public void PlayIdleAnimation() { }
    public bool Reload()
    {
        if (IsReloading || ClipShotsRemaining == ClipCapacity) return false;
        IsReloading = true;
        return true;
    }
}
public class GameManager
{
    public static GameManager Instance;
    public PlayerController PrimaryPlayer;
}
public static class SpawnManager
{
    public static int nativeBursts;
    public static GameObject SpawnVFX(GameObject prefab, Vector3 position, Quaternion rotation)
    { nativeBursts++; return new GameObject(); }
    public static bool Despawn(GameObject instance) { return true; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true;
        private const int PacketSize = 24;
        private const byte ProtocolRevision = 255;
        private const int MaxPeers = 4;
        private long lifeOrbCleared, lifeOrbHookLogs;
        private int bursts, shows, retires, digs, reloads;
        private long poseNamespaceResets;
        private Guid wireSessionId = Guid.NewGuid();
        private uint sessionEpoch = 1;
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private static class WireProtocol
        {
            public static Guid OriginKey(uint binding) { return new Guid((int)binding, 0, 0, new byte[8]); }
        }
        private sealed partial class Peer
        {
            public ushort remoteGunId, remoteGunSprite, remoteGunAngle, remoteOperationId;
            public byte remoteGunState, remotePhase, remoteOperationFlags;
            public readonly RemotePoseGate poseGate = new RemotePoseGate();
            public uint originBinding = 1;
            public bool hasPos, hasPoseSourceTick;
            public Vector2 velocity;
            public Vector3 prevNetPos, netPos, lastPos;
            public float lastPacketTime, lastPoseRenderTime, poseUpdatedAt;
            public readonly List<int> history = new List<int>();
        }
        private struct RemoteGunVisual { public GameObject go, body; }
        private sealed class RemoteGunVfxLease
        {
            public ushort lastReloadScenePlacedOperationId;
        }
        private static ushort FromWireGunId(int id) { return (ushort)id; }
        private void LogBoth(string text) { }
        private void LogLifeOrb(string text, int slot, RemoteLifeOrbState state) { }
        private readonly List<object> coopSignals = new List<object>();
        private readonly HashSet<int> playerItemPoofSeen = new HashSet<int>();
        private readonly HashSet<int> kickableKickAudioSeen = new HashSet<int>();
        private int playerItemPoofSendNotConnected;
        private readonly Queue<object> playerItemPoofQueue = new Queue<object>();
        private void ClearSuperhotClock() { }
        private void ClearCompanionPetting() { }
        private void ClearPlayerBurnBurst() { }
        private void ClearPlayerCosmic() { }
        private void ClearCompatPersistentVisuals() { }
        private void ClearCompatProjectileImpactVfx() { }
        private void ResetCompatWorldPointVfxState(bool clearSeen) { }
        private void ClearPlayerBattleStandard() { }
        private void ClearPlayerRageFace() { }
        private void ClearPlayerJetpack() { }
        private void ClearGunLight() { }
        private void ClearTalkingGun() { }
        private void ClearBlackHolePresentation() { }
        private void ClearInstantSingleVisual() { }
        private void ClearCompanionPetSlot(int slot) { }
        private void ClearPlayerBurnBurstSlot(int slot) { }
        private void ClearPlayerCosmicSlot(int slot) { }
        private void ClearPlayerBattleStandardSlot(int slot) { }
        private void ResetRemoteRoomState(Peer peer) { }
        private void LogPoseAvailability(Peer peer, bool available, string reason, uint sequence) { }
        private void ShowRemoteLifeOrb(int slot, Peer peer, RemoteGunVisual visual, RemoteLifeOrbState state)
        { shows++; state.overhead = new GameObject(); }
        private void RetireLifeOrbOverhead(RemoteLifeOrbState state)
        { if (state.overhead != null) retires++; state.overhead = null; }
        private void ReleaseRemoteLifeOrb(int slot, Peer peer, RemoteGunVisual visual, RemoteLifeOrbState state)
        { bursts++; RetireLifeOrbOverhead(state); }
        private void ReplayRemoteReloadSceneSpawn(Peer peer, RemoteGunVfxLease lease, int slot, RemoteGunVisual visual) { }
        private void ReplayRemoteReloadSceneDig(Peer peer, RemoteGunVfxLease lease, int slot, RemoteGunVisual visual) { digs++; }
        private void ReplayRemoteReloadScenePlacedObject(Peer peer, int slot, RemoteGunVisual visual) { reloads++; }

        private sealed class Rig
        {
            public readonly EtgMultiplayerPlugin sender = new EtgMultiplayerPlugin();
            public readonly EtgMultiplayerPlugin receiver = new EtgMultiplayerPlugin();
            public readonly PlayerController player = new PlayerController();
            public readonly Gun gun = new Gun();
            public readonly LifeOrbGunModifier modifier;
            public readonly Peer peer = new Peer();
            private RemoteGunVisual visual = new RemoteGunVisual { go = new GameObject(), body = new GameObject() };
            private readonly RemoteGunVfxLease lease = new RemoteGunVfxLease();
            private byte lastPhase;
            private float phaseStarted;
            public uint sequence;
            public Rig()
            {
                Time.unscaledTime = 10f;
                SpawnManager.nativeBursts = 0;
                GameManager.Instance = new GameManager { PrimaryPlayer = player };
                Instance = sender;
                player.CurrentGun = gun;
                gun.CurrentOwner = player;
                modifier = new LifeOrbGunModifier { attachedGun = gun,
                    OverheadVFX = new GameObject(), OnBurstGunVFX = new GameObject() };
                AccessTools.Method(typeof(LifeOrbGunModifier), "Awake").Invoke(modifier, null);
                receiver.remotePlayers[1] = peer;
                receiver.EnsurePoseNamespace(peer, peer.originBinding);
            }
            public void Soul()
            {
                AccessTools.Method(typeof(LifeOrbGunModifier), "HandlePlayerDealtDamage").Invoke(modifier,
                    new object[] { player, 5f, true, null });
                sender.lifeOrbStateBits = LifeOrbSoulStateBit;
            }
            public bool Press()
            {
                Instance = sender;
                bool reloaded = gun.Reload();
                gun.OnReloadPressed(player, gun, true);
                return reloaded;
            }
            public void Disable()
            { Instance = sender; AccessTools.Method(typeof(LifeOrbGunModifier), "OnDisable").Invoke(modifier, null); }
            public byte[] Sample(byte phase)
            {
                byte[] packet = new byte[87];
                packet[WeaponFooterOffset] = ProtocolRevision;
                uint poseSequence = ++sequence;
                Array.Copy(BitConverter.GetBytes(poseSequence), 0, packet, 24, 4);
                sender.WriteLifeOrbFooterFixture(packet, gun, phase, ref lastPhase, ref phaseStarted);
                return packet;
            }
            public bool Receive(byte[] packet, uint payloadRevision = 0u)
            {
                receiver.EnsurePoseNamespace(peer, peer.originBinding);
                uint poseSequence = BitConverter.ToUInt32(packet, 24);
                float renderTime;
                PoseAcceptResult accepted = peer.poseGate.Ingest(new WireSessionKey(receiver.wireSessionId, receiver.sessionEpoch),
                    WireProtocol.OriginKey(peer.originBinding), peer.originBinding, peer.originBinding,
                    poseSequence, 0, false, unchecked(poseSequence + payloadRevision), 1, Time.unscaledTime, out renderTime);
                if (!accepted.Accepted) return false;
                receiver.ReadLifeOrbFooterFixture(peer, packet);
                return true;
            }
            public void Draw()
            {
                receiver.ReplayRemoteReloadScene(peer, lease, 1, visual, peer.remoteOperationFlags);
                receiver.ReplayRemoteLifeOrb(1, peer, visual);
            }
            public byte[] Deliver(byte phase)
            { byte[] packet = Sample(phase); Require(Receive(packet), "fresh pose rejected"); Draw(); return packet; }
            public void Rebuild()
            {
                receiver.RetireRemoteLifeOrb(1);
                visual = new RemoteGunVisual { go = new GameObject(), body = new GameObject() };
            }
        }

        private static int checks, failures, errors;
        private sealed class AssertionFailure : Exception { public AssertionFailure(string message) : base(message) { } }
        private static void Require(bool condition, string message) { if (!condition) throw new AssertionFailure(message); }
        private static void Case(string name, Action body)
        {
            checks++;
            try { body(); Console.WriteLine("PASS " + name); }
            catch (AssertionFailure failure) { failures++; Console.WriteLine("FAIL " + name + " | " + failure.Message); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + " | " + error); }
        }
        public static int Run()
        {
            try { InstallLifeOrbClearFixture(new Harmony("etgm.lifeorb1038")); }
            catch (Exception error) { Console.WriteLine("ERROR install | " + error); return 2; }
            Case("full-clip-real-release", delegate {
                Rig rig = new Rig(); rig.Soul();
                Require(!rig.Press() && SpawnManager.nativeBursts == 1, "native full-clip fixture did not release");
                rig.Deliver(PhaseIdle);
                Require(rig.receiver.bursts == 1, "full-clip release missing");
                Require(rig.sender.localOperationId == 0 && rig.receiver.digs == 0, "release changed operation or dispatched shovel");
            });
            Case("same-reload-second-release", delegate {
                Rig rig = new Rig(); rig.gun.IsReloading = true;
                rig.Deliver(PhaseReload);
                ushort operation = rig.sender.localOperationId;
                rig.Soul(); rig.Press(); rig.Deliver(PhaseReload);
                rig.Soul(); rig.Press(); rig.Deliver(PhaseReload);
                Require(SpawnManager.nativeBursts == 2 && rig.receiver.bursts == 2, "same-reload releases missing");
                Require(rig.sender.localOperationId == operation && rig.receiver.reloads == 1, "release restarted reload operation");
            });
            Case("two-releases-before-sample", delegate {
                Rig rig = new Rig(); rig.Soul(); rig.Press(); rig.Soul(); rig.Press();
                rig.Deliver(PhaseIdle);
                Require(rig.receiver.bursts == 1 && rig.sender.gunVfxEvents.Count == 1, "queued releases coalesced");
                rig.Deliver(PhaseIdle);
                Require(rig.receiver.bursts == 2 && rig.sender.gunVfxEvents.Count == 0, "second queued release missing");
            });
            Case("no-soul-disable-owner-scope", delegate {
                Rig empty = new Rig(); empty.Press(); empty.Deliver(PhaseIdle);
                Require(empty.receiver.bursts == 0 && SpawnManager.nativeBursts == 0, "no soul invented release");
                Rig disabled = new Rig(); disabled.Soul(); disabled.Deliver(PhaseIdle); disabled.Disable(); disabled.Deliver(PhaseIdle);
                Require(disabled.receiver.bursts == 0 && disabled.receiver.retires == 1, "disable invented burst or retained overhead");
                Rig foreign = new Rig(); foreign.Soul(); foreign.gun.CurrentOwner = new PlayerController(); foreign.Press();
                Require(foreign.sender.gunVfxEvents.Count == 0, "foreign owner captured");
                Rig secondary = new Rig(); secondary.Soul(); secondary.player.CurrentSecondaryGun = secondary.gun;
                secondary.player.CurrentGun = new Gun { CurrentOwner = secondary.player }; secondary.Press();
                Require(secondary.sender.gunVfxEvents.Count == 0, "secondary captured as primary");
                Rig inactive = new Rig(); inactive.Soul(); inactive.sender.sessionStarted = false; inactive.Press();
                Require(inactive.sender.gunVfxEvents.Count == 0, "inactive session captured");
            });
            Case("mixed-fire-defers-release", delegate {
                for (int order = 0; order < 2; order++)
                {
                    Rig rig = new Rig();
                    if (order == 0) rig.sender.QueueGunVfxEvent(rig.gun, GunVfxFireNormal);
                    rig.Soul(); rig.Press();
                    if (order == 1) rig.sender.QueueGunVfxEvent(rig.gun, GunVfxFireNormal);
                    byte[] packet = rig.Deliver(PhaseIdle);
                    Require((packet[WeaponPhaseOffset + 3] & FlagFireCaptured) != 0 && rig.receiver.bursts == 0,
                        "release collided with fire flags");
                    rig.Deliver(PhaseFire);
                    Require(rig.receiver.bursts == 0, "release escaped fire phase deferral");
                    rig.Deliver(PhaseIdle);
                    Require(rig.receiver.bursts == 1, "deferred release missing");
                }
            });
            Case("duplicate-and-visual-rebuild", delegate {
                Rig rig = new Rig(); rig.Soul(); rig.Press(); byte[] packet = rig.Deliver(PhaseIdle);
                Require(rig.receiver.bursts == 1, "release missing before duplicate check");
                Require(!rig.Receive(packet), "duplicate pose accepted");
                rig.Draw(); Time.unscaledTime += 2f; rig.Draw(); rig.Rebuild(); rig.Draw();
                Require(rig.Receive(packet, 1u), "same-pose revision rejected");
                rig.Draw(); rig.Rebuild(); rig.Draw();
                Require(rig.receiver.bursts == 1, "duplicate render or rebuild replayed release");
            });
            Case("new-level-after-release", delegate {
                Rig rig = new Rig(); rig.Soul(); rig.Press(); rig.Soul(); rig.Deliver(PhaseIdle);
                Require(rig.receiver.bursts == 1 && rig.receiver.shows == 1,
                    "release or newly stored overhead missing");
                rig.Draw();
                Require(rig.receiver.shows == 1 && rig.receiver.LifeOrbStateFor(1).overhead != null, "new soul suppressed or duplicated");
            });
            Case("session-binding-resets", delegate {
                Rig rig = new Rig(); rig.Soul(); rig.Press(); byte[] packet = rig.Deliver(PhaseIdle);
                Require(rig.peer.hasLifeOrbReleasePose, "release watermark missing");
                rig.receiver.ResetRemotePoseSpatialState(rig.peer);
                Require(rig.peer.hasLifeOrbReleasePose, "spatial reset cleared consumption");
                rig.receiver.sessionEpoch++; rig.receiver.ResetRemotePoseState("fixture");
                Require(!rig.peer.hasLifeOrbReleasePose && rig.Receive(packet), "session reset did not reset namespace");
                rig.Draw(); Require(rig.receiver.bursts == 2, "new session event suppressed");
                rig.receiver.ReleasePeerPoseNamespace(rig.peer);
                Require(!rig.peer.hasLifeOrbReleasePose, "release reset missed watermark");
                rig.peer.originBinding = 2; rig.receiver.EnsurePoseNamespace(rig.peer, 2);
                Require(!rig.peer.hasLifeOrbReleasePose && rig.Receive(packet), "rebind failed to admit new namespace");
                rig.Draw(); Require(rig.receiver.bursts == 3, "new binding event suppressed");
            });
            Case("queue-budget-old-gun-shovel", delegate {
                Rig rig = new Rig();
                for (int index = 0; index < GunVfxEventsPerSample; index++) rig.sender.QueueGunVfxEvent(rig.gun, GunVfxReloadNormal);
                rig.Soul(); rig.Press(); rig.Deliver(PhaseIdle);
                Require(rig.sender.gunVfxEvents.Count == 1 && rig.receiver.bursts == 0, "release bypassed queue budget");
                rig.Deliver(PhaseIdle); Require(rig.receiver.bursts == 1 && rig.receiver.digs == 0, "release or shovel exclusion wrong");
                rig.Soul(); rig.Press(); Gun other = new Gun { PickupObjectId = 550 };
                Require(rig.sender.DrainGunVfxEvents(other, PhaseIdle) == 0 && rig.sender.gunVfxEvents.Count == 0,
                    "old gun release survived");
                rig.peer.remoteGunId = 550; rig.peer.remoteOperationFlags = 128; rig.Draw();
                Require(rig.receiver.digs == 1 && rig.receiver.bursts == 1, "shovel interpretation changed");
                for (int index = 0; index < GunVfxEventQueueCapacity + 2; index++) rig.sender.QueueGunVfxEvent(rig.gun, GunVfxLifeOrbRelease);
                Require(rig.sender.gunVfxEvents.Count == GunVfxEventQueueCapacity && rig.sender.gunVfxOverCap == 2,
                    "queue capacity changed");
            });
            Case("pulse-loss-and-overwrite-boundaries", delegate {
                Rig lost = new Rig(); lost.Soul(); lost.Press(); lost.Sample(PhaseIdle); lost.Deliver(PhaseIdle);
                Require(lost.receiver.bursts == 0, "lost pulse gained invented replay");
                Rig overwritten = new Rig(); overwritten.Soul(); overwritten.Press();
                overwritten.Receive(overwritten.Sample(PhaseIdle)); overwritten.Receive(overwritten.Sample(PhaseIdle)); overwritten.Draw();
                Require(overwritten.receiver.bursts == 0, "overwritten pulse gained invented replay");
            });
            Console.WriteLine("LIFEORB_RELEASE checks=" + checks + " failures=" + failures + " errors=" + errors + " native=false");
            return errors != 0 ? 2 : failures != 0 ? 1 : 0;
        }
    }
}
public static class LifeOrbReleaseTests
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.Run(); }
}

#endif
