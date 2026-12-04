using System;
using System.Collections.Generic;

internal struct Vector3
{
    internal float x, y, z;
    internal static readonly Vector3 zero = new Vector3();
    internal float magnitude { get { return (float)Math.Sqrt(x * x + y * y + z * z); } }
}
internal sealed class Transform { internal Vector3 position, localScale; internal void SetParent(Transform root, bool world) { } }
internal sealed class GameObject
{
    internal GameObject(string name = "") { }
    internal bool activeInHierarchy = true;
    internal int layer;
    internal Transform transform = new Transform();
}
internal static class Time { internal static float unscaledTime, timeScale = 1; internal static int frameCount; }
internal static class BraveTime
{
    internal static float ScaledTimeSinceStartup, multiplier = 1;
    internal static void ClearMultiplier(GameObject owner) { multiplier = 1; }
    internal static void SetTimeScaleMultiplier(float value, GameObject owner) { multiplier = value; }
}
internal static class Mathf
{
    internal static float Clamp01(float value) { return Math.Max(0, Math.Min(1, value)); }
    internal static float Max(float first, float second) { return Math.Max(first, second); }
    internal static float Lerp(float first, float second, float amount) { return first + (second - first) * amount; }
    internal static float Pow(float value, float power) { return (float)Math.Pow(value, power); }
}
internal sealed class GameManager
{
    internal enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    internal static GameManager Instance = new GameManager();
    internal bool IsLoadingLevel, IsFoyer;
    internal PlayerController PrimaryPlayer = new PlayerController();
    internal PlayerController Partner;
    internal GameType CurrentGameType;
    internal PlayerController GetOtherPlayer(PlayerController player) { return Partner; }
}
internal enum PlayerInputState { AllInput, OnlyMovement }
internal enum CustomSynergyType { ELDER_BLANK_BULLETS, MIRROR_SHIELD, LIGHTKNIVES }
internal sealed class PlayerController
{
    internal sealed class Health { internal bool IsDead; }
    internal sealed class Body { internal Vector3 Velocity; }
    internal sealed class Stats { internal float MovementSpeed = 1; }
    internal sealed class Inventory { internal readonly List<Gun> AllGuns = new List<Gun>(); }
    internal Health healthHaver = new Health();
    internal Body specRigidbody = new Body();
    internal Stats stats = new Stats();
    internal Inventory inventory = new Inventory();
    internal bool IsGhost, IsFalling, IsDodgeRolling;
    internal PlayerInputState CurrentInputState;
    internal Gun CurrentGun, CurrentSecondaryGun;
    internal readonly List<PassiveItem> passiveItems = new List<PassiveItem>();
    internal readonly List<PlayerItem> activeItems = new List<PlayerItem>();
    internal readonly HashSet<CustomSynergyType> synergies = new HashSet<CustomSynergyType>();
    internal bool HasActiveBonusSynergy(CustomSynergyType synergy) { return synergies.Contains(synergy); }
    internal T GetComponentInChildren<T>() where T : class { return null; }
}
internal class PassiveItem { internal bool PickedUp = true; internal PlayerController Owner; }
internal sealed class SuperhotItem : PassiveItem { }
internal sealed class PassiveReflectItem : PassiveItem { }
internal sealed class BlankModificationItem : PassiveItem { internal bool BlankReflectsEnemyBullets; }
internal class PlayerItem { internal PlayerController LastOwner; }
internal sealed class ReflectShieldPlayerItem : PlayerItem { }
internal sealed class ActiveShieldItem : PlayerItem { }
internal sealed class KnifeShieldItem : PlayerItem { }
internal sealed class KnifeShieldEffect { }
internal sealed class Gun
{
    internal bool IsHeroSword, HeroSwordDoesntBlank, blankDuringReload, reflectDuringReload;
    internal ProjectileVolleyData Volley, OptionalReloadVolley;
    internal ProjectileModule DefaultModule;
}
internal sealed class ProjectileVolleyData { internal List<ProjectileModule> projectiles = new List<ProjectileModule>(); }
internal sealed class ProjectileModule
{
    internal sealed class ChargeProjectile { internal bool ReflectsIncomingBullets, MegaReflection; }
    internal List<ChargeProjectile> chargeProjectiles;
}
internal sealed class Mesh
{
    internal int vertexCount = 20;
    internal Vector3[] vertices = new Vector3[20];
    internal void GetVertices(List<Vector3> values) { values.Clear(); values.AddRange(vertices); }
}
internal sealed class MeshRenderer { internal bool enabled = true; internal GameObject gameObject = new GameObject(); }
internal sealed class ScarfAttachmentDoer { internal Mesh m_mesh = new Mesh(); internal MeshRenderer m_mr = new MeshRenderer(); }
internal sealed class BlinkPassiveItem : PassiveItem { internal int PickupObjectId = 436; internal ScarfAttachmentDoer m_scarf = new ScarfAttachmentDoer(); }
internal sealed class AIActor
{
    internal enum ReinforceType { FullVfx }
    internal ReinforceType reinforceType;
    internal bool IsInReinforcementLayer = true;
    internal string OverrideSpawnReticleAudio, OverrideSpawnAppearAudio;
}
internal sealed class tk2dBaseSprite { internal GameObject gameObject = new GameObject(); internal Transform transform = new Transform(); internal float HeightOffGround; }
internal sealed class tk2dSpriteAnimationClip { internal float fps = 10; internal int[] frames = new int[10]; }
internal sealed class tk2dSpriteAnimator
{
    internal tk2dSpriteAnimationClip CurrentClip, DefaultClip = new tk2dSpriteAnimationClip();
    internal float clipTime, ClipFps;
    internal bool Paused, enabled = true;
    internal static bool g_Paused;
}
internal sealed class AgunimReflectProjectile { }
internal sealed class Projectile
{
    internal bool agunim;
    internal T[] GetComponents<T>() where T : new() { return agunim ? new T[] { new T() } : new T[0]; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = WireProtocol.Revision;
        private const float ProjectileSnapshotInterval = .05f, PeerTimeout = 10f;
        private readonly Guid wireSessionId = Guid.NewGuid();
        private readonly uint sessionEpoch = 1;
        private bool IsClient, ClientRecoveryBlocked, localSessionLeftNatively, hostFloorLoading, localDowned;
        private bool sessionStarted = true, hosting = true;
        private int hostFloorCounter = 1, myFloor = 1;
        private byte mySlot = 1;
        private const int manualPeer = 1;
        private readonly Transform transform = new Transform();
        private sealed class Rate { internal float Value = 60; }
        private readonly Rate cfgSendRateHz = new Rate();
        private sealed class Peer
        {
            internal int loadedFloor = 1, superhotFloor;
            internal uint superhotSequence;
            internal bool recoveryRequired, transportRecoveryPending;
            internal float lastRx;
            internal SuperhotSample superhot;
        }
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly List<byte[]> packets = new List<byte[]>();
        private long scarfMeshSendFailed, scarfMeshAbsent, scarfMeshCaptured, scarfMeshSent, scarfMeshSendNotConnected;
        private enum SendResult { Sent, BufferConsumed }
        private bool ClientFloorEstablished() { return true; }
        private bool BroadcastWorldPacket(byte[] packet) { packets.Add(packet); return true; }
        private void SendWorldPacket(byte[] packet, int target) { packets.Add(packet); }
        private SendResult TrySendWorldPacketToPeer(byte[] packet, int target) { packets.Add(packet); return SendResult.Sent; }
        private void ApplyReinforcementVfx() { }
        private static byte[] BuildPacket(byte kind, byte slot, Vector3 position, byte flags, byte revision, ushort floor)
        {
            byte[] packet = new byte[24]; packet[4] = kind; packet[5] = slot; packet[6] = flags; packet[7] = revision;
            Array.Copy(BitConverter.GetBytes(floor), 0, packet, 22, 2);
            return packet;
        }

        private sealed class NetworkProjectile
        {
            internal uint id;
            internal Projectile projectile, reflectionLeaseProjectile;
            internal bool reflectionLeaseRetired;
            internal bool? reflectionLeaseNativeSource;
            internal float reflectionLeaseAttemptAt, reflectionLeaseDemandUntil;
            internal ProjectileReflectionMessageDelivery reflectionLeaseChannel;
            internal ProjectileReflectionLeaseLookup reflectionLease;
        }
        private sealed class ProjectileReflectionLeaseLookup { }
        private sealed class ProjectileReflectionMessage
        {
            internal readonly ProjectileReflectionLeaseLookup Lookup = new ProjectileReflectionLeaseLookup();
        }
        private static class ProjectileReflectionMessageCodec
        {
            internal static ProjectileReflectionMessage CreateLeaseQuery(uint id, ulong nonce) { return new ProjectileReflectionMessage(); }
        }
        private static class ProjectileReflectionDeliveryChannel { internal const int Window = 16; internal const float RetrySeconds = .2f; }
        private sealed class ProjectileReflectionMessageDelivery
        {
            internal bool Closed;
            internal ulong Sent;
            internal bool TryEnqueue(ProjectileReflectionMessage message, out ulong sequence) { sequence = ++Sent; return true; }
        }
        private sealed class ReflectionTransportPeer
        {
            internal bool ready = true;
            internal float lastLeaseQuery = float.NaN;
            internal int leaseQueryCursor;
            internal ulong nextLeaseQuery;
            internal readonly Dictionary<uint, PendingReflectionLeaseQuery> leaseQueries = new Dictionary<uint, PendingReflectionLeaseQuery>();
            internal ProjectileReflectionMessageDelivery delivery = new ProjectileReflectionMessageDelivery();
        }
        private readonly Dictionary<uint, NetworkProjectile> remoteProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<Projectile, uint> remoteProjectileIds = new Dictionary<Projectile, uint>();
        private readonly HashSet<uint> removedProjectileIds = new HashSet<uint>();
        private static bool ReflectionTransportPeerCurrent(ReflectionTransportPeer peer) { return true; }
        private static bool NativeReflectionQuarantined(Projectile projectile) { return false; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static bool ReflectionTransportDue(float now, float last, float interval) { return !IsFinite(last) || now - last >= interval; }
        private static bool TryGetProjectileReflectionLease(ReflectionTransportPeer peer, NetworkProjectile state, out ProjectileReflectionLeaseLookup lookup)
        { lookup = state.reflectionLease; return lookup != null; }

        private NetworkProjectile AddProjectile(uint id, bool agunim = false)
        {
            NetworkProjectile world = new NetworkProjectile { id = id, projectile = new Projectile { agunim = agunim } };
            remoteProjectiles.Add(id, world); remoteProjectileIds.Add(world.projectile, id);
            return world;
        }
        private static void Now(float when) { Time.frameCount++; Time.unscaledTime = BraveTime.ScaledTimeSinceStartup = when; }
        private static void Check(bool pass, string label) { if (!pass) throw new Exception(label); }
        private byte[] Latest { get { return packets[packets.Count - 1]; } }
        private byte[] LatestOf(byte kind) { return packets.FindLast(packet => packet[4] == kind); }
        private int Packets(byte kind) { return packets.FindAll(packet => packet[4] == kind).Count; }
        private static void Measure()
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
            ReflectionTransportPeer channel = new ReflectionTransportPeer();
            const int hz = 60;
            for (int tick = 0; tick < hz * 120; tick++)
            {
                Now(1f + (float)tick / hz);
                host.TickReinforcementVfx(); host.TickSuperhot(1f / hz); client.TickSuperhot(1f / hz);
                host.TickScarfMesh(); client.TickScarfMesh();
                if (tick % 12 == 0)
                {
                    client.remoteProjectiles.Clear(); client.remoteProjectileIds.Clear();
                    client.AddProjectile((uint)tick + 1);
                }
#if CANDIDATE
                client.UpdateProjectileReflectionLeasePrefetch();
#endif
                client.QueueProjectileReflectionLeaseQueries(channel, Time.unscaledTime);
            }
            Console.WriteLine("SEND ReinforcementVfx packets=" + host.Packets(ReinforcementVfxWire.Message));
            Console.WriteLine("SEND Superhot packets=" + (host.Packets(MsgSuperhotState) + client.Packets(MsgSuperhotReport)));
            Console.WriteLine("SEND ScarfMesh packets=" + (host.Packets(ScarfMeshWire.Message) + client.Packets(ScarfMeshWire.Message)));
            Console.WriteLine("SEND ProjectileReflectionLeaseDiscovery packets=" + channel.delivery.Sent);
        }
#if CANDIDATE
        private static void ActiveAndRecovery()
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            Now(200f); host.TickScarfMesh(); host.TickReinforcementVfx(); host.TickSuperhot(.05f);
            player.passiveItems.Add(new BlinkPassiveItem { Owner = player });
            player.passiveItems.Add(new SuperhotItem { Owner = player });
            player.specRigidbody.Velocity = new Vector3 { x = 1f };
            host.reinforcementSources.Add(9, new ReinforcementVfxSource { sprite = new tk2dBaseSprite(),
                animator = new tk2dSpriteAnimator(), record = new ReinforcementVfxWire.Record { AudioSequence = 9 } });
            Now(200.1f); host.TickScarfMesh(); host.TickReinforcementVfx(); host.TickSuperhot(.05f);
            byte[] active = host.Latest;
            Check(active[4] == MsgSuperhotState && active[6] == 1 && BitConverter.ToSingle(active, 12) == 1f,
                "held watch advertises activity even at full speed");
            Check(host.Packets(ScarfMeshWire.Message) == 2 && host.Packets(ReinforcementVfxWire.Message) == 2,
                "live scarf and reinforcement wake immediately inside idle period");
            ReinforcementVfxWire.Receiver dropRecovery = new ReinforcementVfxWire.Receiver();
            ReinforcementVfxWire.Snapshot snapshot;
            int start;
            Check(host.LatestOf(ScarfMeshWire.Message)[5] == 20
                && ReinforcementVfxWire.TryRead(host.LatestOf(ReinforcementVfxWire.Message), ProtocolRevision, out snapshot, out start)
                && dropRecovery.Accept(snapshot, start, 1) && dropRecovery.Current.Records[0].AudioSequence == 9,
                "late listeners still receive native data rather than idle placeholders");
            EtgMultiplayerPlugin late = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
            player.passiveItems.Clear(); player.specRigidbody.Velocity = Vector3.zero;
            late.TickSuperhot(.05f); late.HandleSuperhotState(active);
            Now(200.2f); late.TickSuperhot(.05f);
            Check(late.Packets(MsgSuperhotReport) == 2, "late non-holder resumes movement reports on activity");
            host.reinforcementSources[9].sprite.gameObject.activeInHierarchy = false;
            Now(200.25f); host.TickScarfMesh(); host.TickReinforcementVfx(); host.TickSuperhot(.05f);
            Now(200.35f); host.TickScarfMesh(); host.TickReinforcementVfx(); host.TickSuperhot(.05f);
            late.HandleSuperhotState(host.Latest);
            Check(!late.superhotRemoteActive && BraveTime.multiplier == 1f && host.Packets(ScarfMeshWire.Message) == 4
                && host.Packets(ReinforcementVfxWire.Message) == 4, "terminal state repeats after first absence is lost");
            Check(host.LatestOf(ScarfMeshWire.Message)[5] == 0
                && ReinforcementVfxWire.TryRead(host.LatestOf(ReinforcementVfxWire.Message), ProtocolRevision, out snapshot, out start)
                && dropRecovery.Accept(snapshot, start, 0) && dropRecovery.Current.Records.Length == 0,
                "retransmitted terminal retires the previously applied snapshot");
            int before = host.packets.Count;
            Now(200.8f); host.TickScarfMesh(); host.TickReinforcementVfx(); host.TickSuperhot(.05f);
            Check(host.packets.Count == before, "burst decays to quiet");
            host.RememberReinforcementAudio(new AIActor(), "Play_ENM_spawn_reticle_01", 10);
            Now(200.9f); host.TickReinforcementVfx();
            Check(host.Latest[4] == ReinforcementVfxWire.Message && host.packets.Count == before + 1,
                "real audio wake advances watermark without a sprite");
            Now(203f); host.TickScarfMesh(); host.TickReinforcementVfx(); host.TickSuperhot(.05f);
            Check(host.Packets(ScarfMeshWire.Message) == 5 && host.Packets(ReinforcementVfxWire.Message) == 6,
                "sparse refresh recovers a completely lost burst");
            byte[] legacy = (byte[])active.Clone(); legacy[16] = 0; legacy[6] = 0;
            Array.Copy(BitConverter.GetBytes((uint)100), 0, legacy, 8, 4);
            late.HandleSuperhotState(legacy);
            Check(late.superhotRemoteActive, "legacy host keeps non-holder reports even at multiplier one");
            late.HandleSuperhotState(active);
            Check(late.superhotRemoteActive && late.superhotReceivedSequence == 100, "older state cannot overwrite negotiation");

            ReflectionTransportPeer channel = new ReflectionTransportPeer();
            NetworkProjectile target = late.AddProjectile(10);
            late.AddProjectile(12, true);
            late.UpdateProjectileReflectionLeasePrefetch();
            late.QueueProjectileReflectionLeaseQueries(channel, Time.unscaledTime);
            Check(channel.leaseQueries.Count == 1 && channel.leaseQueries.ContainsKey(12), "Agunim source stays eligible without equipment");
            late.NoteProjectileReflectionLeaseDemand(10, target.projectile);
            late.QueueProjectileReflectionLeaseQueries(channel, Time.unscaledTime);
            Check(channel.leaseQueries.ContainsKey(10), "unanticipated caller wakes only its live projection");
            Now(205.1f); late.QueueProjectileReflectionLeaseQueries(channel, Time.unscaledTime);
            Check(channel.leaseQueries[10].queuedAt == Time.unscaledTime, "on-demand query survives one lost reply");
            late.AddProjectile(13);
            player.CurrentSecondaryGun = new Gun { blankDuringReload = true, reflectDuringReload = true };
            late.UpdateProjectileReflectionLeasePrefetch();
            late.QueueProjectileReflectionLeaseQueries(channel, Time.unscaledTime);
            Check(channel.leaseQueries.ContainsKey(13), "already present projection is warmed when a real second gun qualifies");
            ulong queries = channel.delivery.Sent;
            Now(207.2f); late.QueueProjectileReflectionLeaseQueries(channel, Time.unscaledTime);
            Check(channel.delivery.Sent > queries && channel.leaseQueries[13].queuedAt == Time.unscaledTime,
                "active discovery still retries when the reply is lost");
            player.CurrentSecondaryGun = null;
            player.activeItems.Add(new ActiveShieldItem { LastOwner = player });
            late.UpdateProjectileReflectionLeasePrefetch();
            Check(!late.reflectionLeasePrefetch, "ordinary shield does not reflect");
            player.synergies.Add(CustomSynergyType.MIRROR_SHIELD);
            late.UpdateProjectileReflectionLeasePrefetch();
            Check(late.reflectionLeasePrefetch, "mirror shield synergy qualifies");
            player.synergies.Clear();
            PlayerController partner = new PlayerController();
            partner.passiveItems.Add(new BlankModificationItem { Owner = partner, BlankReflectsEnemyBullets = true });
            GameManager.Instance.Partner = partner;
            GameManager.Instance.CurrentGameType = GameManager.GameType.COOP_2_PLAYER;
            late.UpdateProjectileReflectionLeasePrefetch();
            Check(late.reflectionLeasePrefetch, "a native local partner holding reflective blanks qualifies");
            GameManager.Instance.CurrentGameType = GameManager.GameType.SINGLE_PLAYER;
            Console.WriteLine("ACTIVE AND RECOVERY PASS");
        }

        private static void RemoteWatch()
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            EtgMultiplayerPlugin holder = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
            Peer connection = new Peer();
            host.peers.Add(manualPeer, connection);
            PlayerController hostPlayer = new PlayerController(), holderPlayer = new PlayerController { IsDodgeRolling = true };
            holderPlayer.passiveItems.Add(new SuperhotItem { Owner = holderPlayer });
            GameManager.Instance.PrimaryPlayer = holderPlayer;
            Now(300f); holder.TickSuperhot(.05f);
            host.HandleSuperhotReport(holder.Latest, connection);
            GameManager.Instance.PrimaryPlayer = hostPlayer;
            host.TickSuperhot(.05f);
            Check(host.Latest[6] == 1 && BraveTime.multiplier == 1f, "rolling remote holder still wakes other clients");
            holderPlayer.IsDodgeRolling = false;
            GameManager.Instance.PrimaryPlayer = holderPlayer;
            Now(300.05f); holder.TickSuperhot(.05f);
            host.HandleSuperhotReport(holder.Latest, connection);
            GameManager.Instance.PrimaryPlayer = hostPlayer;
            host.TickSuperhot(.05f);
            Check(Math.Abs(BraveTime.multiplier - .01f) < .0001f, "remote watch actually slows host while both are stationary");
            holder.HandleSuperhotState(host.Latest);
            holderPlayer.passiveItems.Clear();
            GameManager.Instance.PrimaryPlayer = holderPlayer;
            Now(300.1f); holder.TickSuperhot(.05f);
            Check(Math.Abs(BraveTime.multiplier - .01f) < .0001f, "client applies the host clock");
            Now(300.15f); holder.TickSuperhot(.05f);
            host.HandleSuperhotReport(holder.Latest, connection);
            GameManager.Instance.PrimaryPlayer = hostPlayer;
            host.TickSuperhot(.05f);
            Check(host.Latest[6] == 0 && BraveTime.multiplier == 1f, "second absent report repairs a lost final-holder drop");
        }
#endif
        public static int Main()
        {
            try
            {
                Measure();
#if CANDIDATE
                ActiveAndRecovery();
                RemoteWatch();
#endif
                return 0;
            }
            catch (Exception error) { Console.WriteLine("FAIL " + error); return 1; }
        }
    }
}
