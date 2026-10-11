// Executes verbatim product methods. Unity, native physics and Steam are modeled boundaries.
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Steamworks;
using Dungeonator;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static Vector2 operator *(Vector2 a, float b) { return new Vector2(a.x * b, a.y * b); }
        public static Vector2 ClampMagnitude(Vector2 a, float max) { return a.magnitude > max ? a * (max / a.magnitude) : a; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static implicit operator Vector2(Vector3 a) { return new Vector2(a.x, a.y); }
        public static implicit operator Vector3(Vector2 a) { return new Vector3(a.x, a.y, 0); }
    }
    public static class Mathf
    {
        public static float Min(float a, float b) { return Math.Min(a, b); }
        public static float Clamp(float x, float a, float b) { return Math.Min(b, Math.Max(a, x)); }
    }
    public class Transform { public Vector3 position; }
    public class GameObject { public bool activeInHierarchy = true; }
}
namespace Steamworks
{
    public struct CSteamID { public ulong m_SteamID; }
    public static class SteamNetworking
    {
        public static int[] Queue = new int[4];
        public static bool SaturatedState, RefuseRead;
        public static uint ForcedSize;
        public static bool IsP2PPacketAvailable(out uint size, int channel)
        {
            size = Queue[channel] > 0 || (SaturatedState && channel == 0) ? (ForcedSize > 0 ? ForcedSize : 8u) : 0u;
            return size > 0;
        }
        public static bool ReadP2PPacket(byte[] b, uint cap, out uint read, out CSteamID id, int channel)
        {
            id = new CSteamID { m_SteamID = 123 };
            read = ForcedSize > 0 ? ForcedSize : 8u;
            if (RefuseRead || read > cap) return false;
            if (Queue[channel] > 0) Queue[channel]--;
            b[0] = (byte)channel;
            return true;
        }
        public static void CloseP2PSessionWithUser(CSteamID id) { }
    }
}
namespace Dungeonator
{
    public struct IntVector2 { public int x, y; }
    public class CellArea { public IntVector2 basePosition; }
    public class RoomHandler
    {
        public CellArea area = new CellArea();
        public byte flags;
        public ushort enemies;
        public string GetRoomName() { return "fixture"; }
    }
}
public enum RoomEventTriggerCondition { ON_ENTER, ON_ENTER_WITH_ENEMIES }
public enum RoomEventTriggerAction { SEAL_ROOM, BECOME_TERRIFYING_AND_DARK }
public class PlayerController { public RoomHandler CurrentRoom; }
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer = new PlayerController();
}
public class SpeculativeRigidbody
{
    public bool enabled = true;
    public Vector2 Velocity;
    public void Reinitialize() { }
}
public class Projectile
{
    public Transform transform = new Transform();
    public GameObject gameObject = new GameObject();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
}
public class HangingObjectController
{
    public int id = 1;
    public bool m_hasFallen;
    public Transform transform = new Transform();
}
public static class StaticReferenceManager { public static List<Projectile> AllProjectiles = new List<Projectile>(); }

namespace EtgMultiplayer
{
    public enum TransportState { Closed, Failed, Connected }
    public enum DisconnectReason { LocalClose }
    public enum ChannelId { State, Control, Event, Bulk }
    public struct SteamPacket
    {
        public string senderSteamId;
        public ChannelId channel;
        public byte[] buffer;
        public int offset, count;
        public double receivedAt;
        public bool synthetic;
    }
    public static class SteamTransportPolicy
    {
        public const int ChannelCount = 4;
        public static bool AcceptIncomingSize(int size, out string error) { error = ""; return size > 0 && size <= 1200; }
    }
    public static class PendingProjectilePolicy
    {
        public enum Decision { Keep, DropTemplateMissing, DropOverflow }
        public static Decision Decide(bool found, float age, int count) { return Decision.Keep; }
    }
    public partial class EtgMultiplayerPlugin
    {
        public partial class SteamP2PTransport
        {
            private TransportState state = TransportState.Connected;
            private const int ProbeBufferBytes = 2048;
            private int nextReceiveChannel;
            private readonly byte[] probe = new byte[ProbeBufferBytes];
            public long ReceiveErrors, OversizeUnreadable, OversizeDrained, PhysicalReceives;
            public string LastReceiveError;
            public int MaxDatagramBytes { get { return 1200; } }
            public Func<double> Clock = delegate { return 1d; };
            private void CloseAll(DisconnectReason reason) { state = TransportState.Closed; }
        }
        public static EtgMultiplayerPlugin Instance;
        private bool IsClient, hosting = true, sessionStarted = true;
        private int remoteRoomEntryDepth;
        private bool CanCreateEnemyDummies() { return true; }
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly Dictionary<int, int> publishedRoomSignatures = new Dictionary<int, int>();
        private uint roomStateSequence;
        private static int NetworkRoomKey(IntVector2 p) { return (p.x << 16) | (p.y & 65535); }
        private byte[] BuildRoomStatePacket(List<RoomHandler> rooms, int start, int count, uint seq)
        {
            byte[] p = new byte[20];
            p[16] = rooms[start].flags;
            Array.Copy(BitConverter.GetBytes(rooms[start].enemies), 0, p, 18, 2);
            return p;
        }
        private void BroadcastWorldPacket(byte[] p) { sent.Add(p); }
        private void LogBoth(string text) { }
        private sealed class EnvironmentState
        {
            public int id; public byte kind, lastStatus; public uint revision; public Vector2 position;
            public bool terminalTrigger;
        }
        private const byte EnvironmentTrap = 6, EnvironmentTriggered = 5;
        private readonly Dictionary<int, EnvironmentState> environmentStates = new Dictionary<int, EnvironmentState>();
        private static readonly FieldInfo NativeHangingHasFallen = typeof(HangingObjectController).GetField("m_hasFallen");
        private long hangingTriggerPublishes;
        private static int EnvironmentId(byte kind, HangingObjectController h) { return h.id; }
        private void EnvironmentLogThrottled(string a, string b) { }
        private void PublishEnvironmentState(EnvironmentState s, byte status, byte index) { s.lastStatus = status; }
        private const float ProjectileSnapshotInterval = 0.05f;
        private float projectileSendTimer;
        private class NetworkProjectile
        {
            public uint id;
            public Projectile projectile;
            public float lastPacket, receivedAt;
            public int owner;
            public Vector3 position;
            public Vector2 velocity;
        }
        private readonly Dictionary<uint, NetworkProjectile> hostProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<uint, NetworkProjectile> remoteProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<uint, NetworkProjectile> pendingProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly List<uint> scratchRemovedProjectiles = new List<uint>();
        private readonly List<NetworkProjectile> scratchLiveProjectiles = new List<NetworkProjectile>();
        private readonly HashSet<int> missingEnemyIds = new HashSet<int>();
        private long trapBulletIndexMisses, pendingProjectileTemplateDrops, pendingProjectileOverflowDrops, pendingProjectileTemplateRetries;
        private void LogTrapAuthority() { }
        private void CaptureEnemyProjectile(Projectile p) { }
        private void ReadHostProjectile(NetworkProjectile p) { }
        private void RemoveHostProjectile(uint id) { hostProjectiles.Remove(id); }
        private void BroadcastProjectileChunk(List<NetworkProjectile> p, int a, int b) { }
        private Projectile ResolveProjectilePrefab(NetworkProjectile p, object owner) { return new Projectile(); }
        private bool IsTrapOwner(int owner) { return false; }
        private bool CreateRemoteProjectile(NetworkProjectile p) { return false; }
        private void ApplyProjectileVisual(NetworkProjectile p) { }
        private void DestroyRemoteProjectile(uint id, bool tombstone) { remoteProjectiles.Remove(id); }
        private string magnificenceResetReason;
        private float magnificenceItem, magnificenceGenerated;
        private int magnificencePickupsApplied, magnificenceRevision, magnificenceFloor, myFloor, hostFloorCounter;
        private int magnificenceAdoptedEpoch, magnificenceRunEpoch, magnificenceResets;
        private bool magnificenceRunActive, magnificenceHaveState, magnificenceStateDirty;
        private const int MagnificenceSlots = 4;
        private readonly float[] magnificenceAcceptedSum = new float[4];
        private readonly int[] magnificenceAcceptedLedger = new int[4];
        private void ClearMagnificenceLocalLedger() { }
        private int NextMagnificenceId(int n) { return n + 1; }
        private void BroadcastMagnificenceState() { }
        private void MirrorMagnificenceToNative() { }
        private const float PickupRetryInterval = 0.35f;
        private class PickupState { public int pickupId; }
        private class NetPickup { }
        private readonly Dictionary<int, byte[]> pendingPickupSpawns = new Dictionary<int, byte[]>();
        private readonly Dictionary<int, float> pickupSpawnRetryAt = new Dictionary<int, float>();
        private readonly Dictionary<int, NetPickup> netPickupsById = new Dictionary<int, NetPickup>();
        private readonly Dictionary<int, object> pickupOutcomes = new Dictionary<int, object>();
        private readonly HashSet<int> completedPickupGrants = new HashSet<int>();
        private readonly HashSet<int> pickupSpawnFailuresLogged = new HashSet<int>();
        private int pickupSpawnCursor;
        private readonly HashSet<int> attemptedPickupIds = new HashSet<int>();
        private int createAttempts;
        private bool createSucceeds;
        private PickupState ReadPickupMessage(byte[] p, out int id, out Vector2 position)
        {
            id = p[0]; position = Vector2.zero;
            return id == 0 ? null : new PickupState { pickupId = id };
        }
        private Guid ReadParticipantId(byte[] p, int offset) { return Guid.Empty; }
        private NetPickup CreateOwnedSharedPickup(int id, PickupState state, Vector2 p, Guid owner)
        {
            createAttempts++;
            attemptedPickupIds.Add(id);
            if (!createSucceeds) return null;
            return netPickupsById[id] = new NetPickup();
        }
        private static int checks, failures;
        private static void Check(bool ok, string name)
        {
            checks++;
            if (!ok) failures++;
            Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
        }
        private static bool EntryActionAllowed(RoomHandler room, RoomEventTriggerAction action)
        {
            // The old hook vetoed ProcessRoomEvents; the fixed hook gates individual actions.
            MethodInfo guard = typeof(EtgMultiplayerPlugin).GetMethod("RemoteEntrySealGuard");
            object arg = guard.GetParameters()[1].ParameterType == typeof(RoomEventTriggerCondition)
                ? (object)RoomEventTriggerCondition.ON_ENTER_WITH_ENEMIES : (object)action;
            return (bool)guard.Invoke(null, new object[] { room, arg });
        }
        public static int Main()
        {
            var adapter = new SteamP2PTransport();
            SteamNetworking.SaturatedState = true;
            SteamNetworking.Queue = new int[] { 0, 1, 1, 1 };
            var seen = new HashSet<ChannelId>();
            for (int i = 0; i < 4; i++) { SteamPacket p; if (adapter.TryReceiveSteam(out p)) seen.Add(p.channel); }
            Check(seen.Count == 4, "saturated State cannot starve Control/Event/Bulk");
            SteamNetworking.SaturatedState = false;
            SteamNetworking.Queue = new int[] { 0, 0, 2, 0 };
            SteamPacket packet;
            Check(adapter.TryReceiveSteam(out packet) && packet.channel == ChannelId.Event, "sparse Event queue read");
            Check(adapter.TryReceiveSteam(out packet) && packet.channel == ChannelId.Event, "sparse Event FIFO progress");
            SteamNetworking.Queue = new int[4];
            Check(!adapter.TryReceiveSteam(out packet), "empty lanes terminate");
            SteamNetworking.Queue[0] = 1;
            SteamNetworking.RefuseRead = true;
            Check(!adapter.TryReceiveSteam(out packet) && adapter.LastReceiveError == "read-refused", "refused read is not fabricated progress");
            SteamNetworking.RefuseRead = false;
            SteamNetworking.ForcedSize = 2500;
            Check(!adapter.TryReceiveSteam(out packet) && adapter.OversizeUnreadable == 1, "impossible size fails closed");
            var plugin = new EtgMultiplayerPlugin();
            var room = new RoomHandler();
            for (int i = 0; i < 100; i++) plugin.PublishNetworkRoom(room);
            Check(plugin.sent.Count == 1, "100 no-op native room hooks publish only once");
            room.flags = 1; room.enemies = 2;
            int publishedBefore = plugin.sent.Count;
            plugin.PublishNetworkRoom(room);
            Check(plugin.sent.Count == publishedBefore + 1, "real seal transition publishes immediately");
            publishedBefore = plugin.sent.Count; room.enemies = 1; plugin.PublishNetworkRoom(room);
            Check(plugin.sent.Count == publishedBefore + 1, "enemy-count change is not deduped away");
            publishedBefore = plugin.sent.Count;
            room.area.basePosition.x = 20; plugin.PublishNetworkRoom(room);
            Check(plugin.sent.Count == publishedBefore + 1, "room dedupe is per room");
            publishedBefore = plugin.sent.Count;
            plugin.publishedRoomSignatures.Clear(); plugin.PublishNetworkRoom(room);
            Check(plugin.sent.Count == publishedBefore + 1, "new floor can republish same state");
            Instance = plugin; plugin.remoteRoomEntryDepth = 1;
            Check(!EntryActionAllowed(room, RoomEventTriggerAction.SEAL_ROOM), "remote entry cannot lock out host");
            Check(EntryActionAllowed(room, RoomEventTriggerAction.BECOME_TERRIFYING_AND_DARK), "remote entry preserves non-seal actions");
            GameManager.Instance.PrimaryPlayer.CurrentRoom = room;
            Check(EntryActionAllowed(room, RoomEventTriggerAction.SEAL_ROOM), "host inside room retains native seal");
            GameManager.Instance.PrimaryPlayer.CurrentRoom = null; plugin.remoteRoomEntryDepth = 0;
            Check(EntryActionAllowed(room, RoomEventTriggerAction.SEAL_ROOM), "ordinary native entry is untouched");
            var hanging = new HangingObjectController();
            plugin.PublishHangingTriggered(hanging, 0);
            Check(plugin.hangingTriggerPublishes == 0, "no-op native trigger cannot invent a falling object");
            hanging.m_hasFallen = true;
            for (int i = 0; i < 100; i++) plugin.PublishHangingTriggered(hanging, 0);
            Check(plugin.hangingTriggerPublishes == 1, "one physical fall has one revision");
            long hangingBefore = plugin.hangingTriggerPublishes;
            plugin.IsClient = true; hanging.id = 2;
            plugin.PublishHangingTriggered(hanging, 0);
            Check(plugin.hangingTriggerPublishes == hangingBefore, "client cannot author a hanging fall");
            var state = new NetworkProjectile { id = 1, projectile = new Projectile(), velocity = new Vector2(10, 0) };
            plugin.remoteProjectiles[1] = state;
            Time.unscaledTime = 0.05f;
            state.projectile.transform.position = new Vector3(-2, 0, 0);
            plugin.TickProjectileSync(0.01f);
            Check(state.projectile.specRigidbody.Velocity.magnitude <= 11.001f, "late snapshot cannot multiply bullet speed");
            state.projectile.transform.position = new Vector3(2, 0, 0);
            plugin.TickProjectileSync(0.01f);
            Check(state.projectile.specRigidbody.Velocity.x >= 8.999f, "early replica cannot reverse from correction");
            state.projectile.transform.position = new Vector3(3, 0, 0);
            Time.unscaledTime = 0.3f;
            plugin.TickProjectileSync(0.01f);
            Check(Math.Abs(state.projectile.specRigidbody.Velocity.x - 10f) < 0.001f, "300ms gap does not brake against a 100ms frozen target");
            state.velocity = Vector2.zero;
            plugin.TickProjectileSync(0.01f);
            Check(state.projectile.specRigidbody.Velocity.sqrMagnitude == 0f, "stationary authority does not gain correction speed");
            Time.unscaledTime = 1f;
            plugin.TickProjectileSync(0.01f);
            Check(plugin.remoteProjectiles.Count == 0, "stale projectile expiry remains bounded");
            plugin.sessionStarted = false;
            plugin.ResetMagnificenceRun("session ended");
            Check(!plugin.magnificenceRunActive, "session-end reset disarms idle-frame reset loop");
            plugin.sessionStarted = true;
            plugin.ResetMagnificenceRun("new session");
            Check(plugin.magnificenceRunActive, "new session re-arms lifecycle");
            plugin = new EtgMultiplayerPlugin();
            Time.unscaledTime = 0f;
            for (int i = 1; i <= 6; i++) plugin.pendingPickupSpawns[i] = new byte[] { (byte)i };
            plugin.DrainPendingPickupSpawns();
            Check(plugin.createAttempts == 4, "pickup materialization is bounded to four attempts per tick");
            Check(plugin.pendingPickupSpawns.Count == 6, "failed materialization retains definitions");
            plugin.DrainPendingPickupSpawns();
            Check(plugin.createAttempts == 6, "cooling failures do not starve later pending drops");
            plugin.DrainPendingPickupSpawns();
            Check(plugin.createAttempts == 6, "pickup failures cannot retry every frame");
            plugin.createSucceeds = true; Time.unscaledTime = 0.36f;
            plugin.DrainPendingPickupSpawns(); plugin.DrainPendingPickupSpawns();
            Check(plugin.netPickupsById.Count == 6 && plugin.pendingPickupSpawns.Count == 0,
                "all pending drops materialize after transient boundary recovers without another network packet");
            plugin.pendingPickupSpawns[1] = new byte[] { 1 };
            plugin.pendingPickupSpawns[7] = new byte[] { 7 }; plugin.pickupOutcomes[7] = new object();
            plugin.pendingPickupSpawns[8] = new byte[] { 8 }; plugin.completedPickupGrants.Add(8);
            plugin.pendingPickupSpawns[0] = new byte[] { 0 };
            int before = plugin.createAttempts; plugin.DrainPendingPickupSpawns();
            Check(plugin.createAttempts == before && plugin.pendingPickupSpawns.Count == 0,
                "invalid, known and already settled pickups cannot materialize again");
            plugin = new EtgMultiplayerPlugin();
            for (int i = 1; i <= 12; i++) plugin.pendingPickupSpawns[i] = new byte[] { (byte)i };
            for (int i = 0; i < 3; i++) { Time.unscaledTime += 1f; plugin.DrainPendingPickupSpawns(); }
            Check(plugin.attemptedPickupIds.Count == 12, "low frame rate and failed templates cannot starve queue tail");
            Check(plugin.pendingPickupSpawns.Count == 12, "fair retries retain all failed definitions");
            Console.WriteLine("LIVE_REGRESSION checks=" + checks + " failures=" + failures + " realSteam=false realUnity=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
