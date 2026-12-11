namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const uint Magic = WireProtocol.Magic;
        private const byte ProtocolRevision = 255;
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly byte[][] packets = new byte[256][];
        private readonly int[] sends = new int[256];
        private readonly HashSet<int> childCache = new HashSet<int>();
        private readonly bool verboseLogs = false, hosting = true, sessionStarted = true;
        private bool IsClient, sendAllowed = true;
        private int childrenEndFrames, deathViews, clientVisualTicks;
        private Action<byte[]> bossStateTransport;

        private sealed class EnemyState
        {
            private readonly AIActor source;
            public string guid { get { return source.EnemyGuid; } }
            public AIActor actor { get { if (source.Small) AIActor.SmallScans++; return source; } }
            public EnemyState(AIActor actor) { source = actor; }
        }

        private void Add(int id, AIActor actor)
        {
            var state = new EnemyState(actor);
            enemyStates.Add(id, state);
#if CANDIDATE
            TrackHostBossCandidate(id, state);
#endif
        }

        private void Remove(int id)
        {
            enemyStates.Remove(id);
#if CANDIDATE
            RemoveHostBossCandidate(id);
#endif
        }

        private bool BroadcastWorldPacket(byte[] packet)
        {
            if (!sendAllowed) return false;
            packets[packet[4]] = packet;
            sends[packet[4]]++;
            if (packet[4] == MsgBossState && bossStateTransport != null) bossStateTransport(packet);
            return true;
        }

        private static BossFrame ReadFixtureNativeFrame(int id, AIActor actor)
        {
            return new BossFrame { id = id, flags = 2, health = actor.healthHaver.Health, maximum = 100f,
                scale = 1f, zoomTarget = 1f, zoomCurrent = 1f, introSprite = -1, gunSprite = -1 };
        }

        private void BroadcastBossChildrenFrame(int id, AIActor actor, bool ended)
        {
            if (ended) childrenEndFrames++;
            else childCache.Add(id);
        }

        private void BroadcastBossDeathView(int id, BossChildrenRetirement retirement) { deathViews++; }
        private void DropBossChildren(int id, bool dropFrame) { childCache.Remove(id); bossChildrenRetirements.Remove(id); }
        private void PruneBossChildren() { }
        private void LogBoth(string text) { }
        private void TickClientBossActorVisuals() { clientVisualTicks++; }

        private void Step(float delta = .125f)
        {
            Time.unscaledTime += delta;
            TickHostBossSync(delta);
            TickBossActorVisuals(delta);
        }

        private static void Check(bool condition, string failure)
        {
            if (!condition) throw new InvalidOperationException(failure);
        }

        private void MeasureIdle(bool baseline)
        {
            const int smalls = 256, ticks = 4000;
            for (int id = 1; id <= smalls; id++) Add(id, new AIActor { Small = true });
            for (int tick = 0; tick < 128; tick++) Step();
            long scans = AIActor.SmallScans;
            int sendsBefore = sends[MsgBossState];
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            for (int tick = 0; tick < ticks; tick++) Step();
            allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
            scans = AIActor.SmallScans - scans;
            int sent = sends[MsgBossState] - sendsBefore;
            Check(baseline ? scans > 0 && sent == ticks && allocated > 0 : scans == 0 && sent == 0 && allocated == 0,
                "idle scan, packets or allocations differ from the expected runtime");
            Check(sends[BossPartsWire.MsgBossParts] == 0 && sends[BossActorVisualWire.Message] == 0 && childCache.Count == 0,
                "idle published another Boss lane");
            Check(bossActorVisuals.Count == (baseline ? smalls : 0), "normal mobs retained in Boss visuals cache");
            Console.WriteLine($"BOSS-IDLE old={baseline} smalls={smalls} ticks={ticks} smallScans={scans} packets={sent} allocated={allocated}B");
        }

#if CANDIDATE
        private void VerifyLifecycle(bool filteredChildren)
        {
            var hidden = new AIActor();
            Add(900, hidden);
            Check(!HasLiveBosses, "ordinary actor admitted as boss");
            hidden.healthHaver.bossHealthBar = 1;
            RefreshFixtureBoss(new KeyValuePair<int, EnemyState>(900, enemyStates[900]));
            Check(HasLiveBosses && ReferenceEquals(enemyStates[900], hostBossCandidates[900]), "late health bar did not enroll original state");
            Step(.001f);
            Check(packets[MsgBossState][6] == 0, "actor without room/sprite entered frame list");
            hidden.ParentRoom = new object(); hidden.sprite = new tk2dBaseSprite();
            Step();
            Check(packets[MsgBossState][6] == 1 && BitConverter.ToUInt16(packets[MsgBossState], 12) == 900, "first visible frame missing");
            sendAllowed = false;
            int before = sends[MsgBossState];
            Step();
            Check(sends[MsgBossState] == before, "closed transport accepted a state");
            sendAllowed = true;
            Step();
            Check(sends[MsgBossState] == before + 1 && packets[MsgBossState][6] == 1, "periodic state unavailable after receiver reconnects");
            Step();
            Check(sends[MsgBossState] == before + 2 && packets[MsgBossState][6] == 1, "periodic state unavailable to later receivers");

            var bro = new AIActor { Bro = new BroController { m_isEnraged = true } };
            var head = new AIActor { Head = new BashelliskHeadController() };
            var mirrored = new AIActor { EnemyGuid = "5729c8b5ffa7415bb3d01205663a33ef" };
            Add(901, bro); Add(902, head); Add(903, mirrored);
            long scans = AIActor.SmallScans;
            BroadcastBossParts(); BroadcastBossState(); TickBossActorVisuals(.001f);
            Check(AIActor.SmallScans == scans, "live parts/state/Bro lane scanned normal mobs");
            Check(BossPartsWire.Valid(packets[BossPartsWire.MsgBossParts], ProtocolRevision)
                && BitConverter.ToUInt16(packets[BossPartsWire.MsgBossParts], 12) == 902, "barless Bashellisk was not published");
            Check(BossActorVisualWire.Valid(packets[BossActorVisualWire.Message], ProtocolRevision)
                && BossActorVisualWire.IsActive(packets[BossActorVisualWire.Message]), "initial Bro enrage missing");
            bro.Bro.m_isEnraged = false;
            TickBossActorVisuals(.001f);
            Check(!BossActorVisualWire.IsActive(packets[BossActorVisualWire.Message]), "Bro enrage exit transition suppressed");
            scans = AIActor.SmallScans;
            Step();
            Check(childCache.Contains(903), "barless mirrored actor never sampled");
            if (filteredChildren) Check(scans == AIActor.SmallScans, "integrated child lane scanned normal mobs");
            Remove(903);
            Check(!childCache.Contains(903), "ordinary retired child cache retained");
            Remove(901); Remove(902);
            Check(!bossActorVisuals.ContainsKey(901), "retired Bro retained visual state");

            var retirement = new BossChildrenRetirement { lifetime = new BossPresentationLifetime(false, Time.unscaledTime, BraveTime.ScaledTimeSinceStartup) };
            bossChildrenRetirements.Add(900, retirement);
            childCache.Add(900);
            Remove(900);
            Check(!HasLiveBosses && childCache.Contains(900), "live clear discarded streamed retirement");
            sendAllowed = false;
            before = sends[MsgBossState];
            scans = AIActor.SmallScans;
            Step();
            Check(hostBossStateClearRemaining == 3 && sends[MsgBossState] == before && childrenEndFrames == 1 && deathViews > 0,
                "last-boss removal suppressed terminal retry or streamed death");
            sendAllowed = true;
            Step();
            Check(sends[MsgBossState] == before + 1 && packets[MsgBossState].Length == 12 && packets[MsgBossState][6] == 0
                && hostBossStateClearRemaining == 2 && childrenEndFrames == 2, "empty state or streamed terminal did not publish");
            if (filteredChildren) Check(scans == AIActor.SmallScans, "retirement-only lane scanned normal mobs");
            DropBossChildren(900, true);
            Step();
            Step();
            Step();
            Check(sends[MsgBossState] == before + 3 && hostBossStateClearRemaining == 0, "empty state did not go quiet again");

            Add(904, hidden);
            Step();
            ClearHostBossState(); ClearBossActorVisuals(); enemyStates.Clear();
            before = sends[MsgBossState];
            Step();
            Check(!HasLiveBosses && sends[MsgBossState] == before, "floor clear leaked old-floor state");
            Add(904, hidden);
            Step(.001f);
            Check(sends[MsgBossState] == before + 1 && packets[MsgBossState][6] == 1, "new-floor id did not republish immediately");
            IsClient = true;
            TickBossActorVisuals(.001f);
            Check(clientVisualTicks == 1, "client visual playback was gated by host roster");
            Console.WriteLine("BOSS-LIFECYCLE PASS spawn, late-bar, first-visible, periodic resend, Parts, Bro, death/end, floor reset, client visual; filteredChildren=" + filteredChildren);
        }

        private static void VerifyLostBossClear()
        {
            var host = new EtgMultiplayerPlugin();
            var client = new EtgMultiplayerPlugin { IsClient = true };
            var room = new RoomHandler();
            var actor = new AIActor { ParentRoom = room, sprite = new tk2dBaseSprite() };
            actor.healthHaver.bossHealthBar = 1;
            GameUIRoot.Instance = new GameUIRoot();
            var ui = GameUIRoot.Instance.bossController;
            using (var sender = new UdpClient(AddressFamily.InterNetwork))
            using (var relay = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            {
                relay.Client.ReceiveTimeout = 1000;
                var destination = (IPEndPoint)relay.Client.LocalEndPoint;
                var observedSender = new IPEndPoint(IPAddress.Loopback, 0);
                int dropped = 0;
                host.bossStateTransport = packet => {
                    Check(sender.Send(packet, packet.Length, destination) == packet.Length, "UDP send did not succeed");
                    byte[] datagram = relay.Receive(ref observedSender);
                    if (datagram[6] == 0 && dropped < 2) { dropped++; return; }
                    client.HandleBossState(datagram);
                };
                host.Add(77, actor);
                host.Step();
                byte[] livePacket = host.packets[MsgBossState];
                client.RefreshFixtureBossBar(room, actor.healthHaver);
                Check(ui.Active && client.bossRxAccepted == 1, "receiver did not display real live state");
                host.Remove(77);
                float removedAt = Time.unscaledTime;
                host.Step(.001f);
                client.RefreshFixtureBossBar(room, actor.healthHaver);
                Check(ui.Active && dropped == 1 && host.sends[MsgBossState] == 2, "first successful empty packet was not lost");
                host.Step(.05f);
                Check(host.sends[MsgBossState] == 2, "terminal resend bypassed normal cadence");
                host.Step(.051f);
                client.RefreshFixtureBossBar(room, actor.healthHaver);
                Check(ui.Active && dropped == 2 && host.sends[MsgBossState] == 3, "second successful empty packet was not lost");
                host.Step(.101f);
                client.RefreshFixtureBossBar(room, actor.healthHaver);
                float settledAfter = Time.unscaledTime - removedAt;
                Check(!ui.Active && client.bossRxAccepted == 2 && client.bossBarClears == 1
                    && host.sends[MsgBossState] == 4 && settledAfter < .25f, "third empty packet did not clear the active bar before expiry");
                client.HandleBossState(livePacket);
                client.RefreshFixtureBossBar(room, actor.healthHaver);
                Check(!ui.Active && client.bossRxStale == 1, "pre-terminal state revived the cleared bar");
                host.Step();
                long allocated = GC.GetAllocatedBytesForCurrentThread();
                for (int tick = 0; tick < 4000; tick++) host.Step();
                allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
                Check(host.sends[MsgBossState] == 4 && allocated == 0, "terminal steady state was not quiet");
                Console.WriteLine($"BOSS-CLEAR-UDP PASS successfulEmptySends=3 dropped={dropped} barClearSimMs={settledAfter * 1000:F0} staleRejected={client.bossRxStale} quietTicks=4000 quietAllocated={allocated}B");
            }
        }

        private void RefreshFixtureBossBar(RoomHandler room, HealthHaver health)
        {
            var visible = new List<HealthHaver>();
            if (HasActiveBossHealthBarInRoom(room)) visible.Add(health);
            UpdateClientBossBars(visible, room, visible.Count == 0 ? "" : "77");
        }

        private static readonly float[] bossStateFloatScratch = new float[8];
        private static readonly int[] bossStateFiniteOffsets = new int[] { 44, 48, 52, 60, 64, 68, 76, 80, 84, 88, 92, 96, 100 };
        private bool IsHostInAnyFrameRoom(List<BossFrame> frames) { return frames != null && frames.Count > 0; }
        private static GameUIBossHealthController BossController(HealthHaver health) { return GameUIRoot.Instance.bossController; }
        private static string BossHealthBarName(HealthHaver health, RoomHandler room) { return "fixture"; }
        private void LogBossBarDiag(string eventName, int count) { }
        private void BossBarCountFrames(int count) { }
#endif

        public static void Run(bool baseline, bool filteredChildren)
        {
            var plugin = new EtgMultiplayerPlugin();
            plugin.MeasureIdle(baseline);
#if CANDIDATE
            plugin.VerifyLifecycle(filteredChildren);
            VerifyLostBossClear();
#endif
        }
    }

    internal static class WireProtocol { public const uint Magic = 0x4D475445; }
    internal struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } public static implicit operator Vector2(Vector3 value) { return new Vector2 { x = value.x, y = value.y }; } }
    internal struct Vector3 { public float x, y, z; public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; } public static Vector3 operator -(Vector3 left, Vector3 right) { return new Vector3 { x=left.x-right.x, y=left.y-right.y, z=left.z-right.z }; } }
    internal struct IntVector2 { public int x, y; public IntVector2(int x, int y) { this.x = x; this.y = y; } public static bool operator ==(IntVector2 left, IntVector2 right) { return left.x == right.x && left.y == right.y; } public static bool operator !=(IntVector2 left, IntVector2 right) { return !(left == right); } public override bool Equals(object value) { return value is IntVector2 other && this == other; } public override int GetHashCode() { return x ^ y; } }
    internal struct Color { public float r, g, b, a; public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; } }
    internal sealed class RoomHandler { public RoomArea area = new RoomArea(); }
    internal sealed class RoomArea { public IntVector2 basePosition; }
    internal sealed class GameUIRoot
    {
        public static GameUIRoot Instance;
        public readonly GameUIBossHealthController bossController = new GameUIBossHealthController();
        public readonly GameUIBossHealthController bossController2 = new GameUIBossHealthController();
        public readonly GameUIBossHealthController bossControllerSide = new GameUIBossHealthController();
    }
    internal sealed class GameUIBossHealthController
    {
        public bool Active;
        public void RegisterBossHealthHaver(HealthHaver health, string name) { Active = true; }
        public void DeregisterBossHealthHaver(HealthHaver health) { }
        public void DisableBossHealth() { Active = false; }
    }
    internal static class Mathf { public static float Abs(float value) { return Math.Abs(value); } }
    internal struct Color32 { public byte r, g, b, a; }
    internal sealed class Transform { public Vector3 position, lossyScale, eulerAngles; }
    internal sealed class Renderer { public bool enabled; }
    internal class GameObject { public bool activeInHierarchy; public string name; public T GetComponent<T>() where T:class { return null; } }
    internal sealed class tk2dBaseSprite { public Transform transform; public float HeightOffGround; public object Collection; public int spriteId; public Renderer renderer; public GameObject gameObject; public bool FlipX, FlipY, IsPerpendicular; public Color32 color; }
    internal sealed class tk2dSpriteAnimator { public bool Playing; public float ClipTimeSeconds; public tk2dAnimationClip CurrentClip; }
    internal sealed class tk2dAnimationClip { public string name; }
    internal class BashelliskSegment { public tk2dBaseSprite sprite; public string name; }
    internal sealed class BashelliskHeadController : BashelliskSegment { public List<BashelliskSegment> Body = new List<BashelliskSegment>(); public List<GameObject> segmentPrefabs = new List<GameObject>(); }
    internal sealed class BroController { public bool m_isEnraged; public GameObject m_overheadVfxInstance; public float m_overheadVfxTimer; }
    internal sealed class HealthHaver { public int bossHealthBar; public bool IsDead; public float Health = 75f; public bool IsBoss { get { return bossHealthBar != 0; } } public bool HasHealthBar { get { return bossHealthBar == 1; } } }
    internal sealed class AIActor
    {
        public static long SmallScans;
        public bool Small;
        public BroController Bro;
        public BashelliskHeadController Head;
        public string EnemyGuid = "normal";
        public HealthHaver healthHaver = new HealthHaver();
        public object ParentRoom;
        public tk2dBaseSprite sprite;
        public Transform transform;
        public string GetActorName() { return EnemyGuid; }
        public T GetComponent<T>() where T:class { return (Bro as T) ?? (Head as T); }
    }
    internal static class AccessTools { public static FieldInfo Field(Type owner, string name) { return owner.GetField(name); } }
    internal sealed class GameManager { public static bool HasInstance; public static GameManager Instance; public bool IsPaused; public CameraController MainCameraController; }
    internal sealed class CameraController { public bool ManualControl, LockToRoom; }
    internal static class SilencerInstance { public static float? s_MaxRadiusLimiter; }
    internal static class SpawnManager { public static void Despawn(GameObject value) { } }
    internal static class Time { public static float unscaledTime; }
    internal static class BraveTime { public static float ScaledTimeSinceStartup { get { return Time.unscaledTime; } } }
    internal sealed class BulletKingIntroDoer { }
    internal sealed class BossDoorMimicIntroDoer { }
    internal sealed class DraGunIntroDoer { }
    internal sealed class AdvancedDraGunIntroDoer { }
    internal sealed class MetalGearRatController { }
    internal sealed class HighPriestIntroDoer { }
    internal sealed class TankTreaderController { }
    internal sealed class BossStatueController { }
}

namespace UnityEngine { internal static class Object { public static void Destroy(EtgMultiplayer.GameObject value) { } } }
