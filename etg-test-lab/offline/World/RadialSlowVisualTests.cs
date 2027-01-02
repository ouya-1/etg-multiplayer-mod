// Recording game and transport boundaries for the real Harmony callbacks and state writer.
static EtgMultiplayerPlugin Instance;
bool IsClient, hosting, sessionStarted = true;
const byte ProtocolRevision = 255, EnvironmentChestCarried = 8, EnvironmentChestFuseLit = 10,
    EnvironmentChestMimicTransformed = 12, EnvironmentTruthChestUnsealed = 9, EnvironmentDragunBridge = 7, MaxPeers = 4;
const int BossRewardChestPacketSize = 50;
const float ChestFuseDuration = 5f;
const uint Magic = 1;
static bool IsFinite(float value) { return !float.IsInfinity(value) && !float.IsNaN(value); }

static class BraveTime { public static float ScaledTimeSinceStartup; }
static class Mathf {
    public static float Clamp(float value, float min, float max) { return Math.Min(max, Math.Max(min, value)); }
}
struct Vector2 {
    public float x, y;
    public Vector2(float x, float y) { this.x = x; this.y = y; }
    public float sqrMagnitude { get { return x*x + y*y; } }
    public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x-b.x, a.y-b.y); }
}
class RoomHandler { }
class PlayerController { public Vector2 CenterPosition; public RoomHandler CurrentRoom; }
class GameManager {
    public static bool HasInstance = true;
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer = new PlayerController();
}
class Pixelator {
    public static bool HasInstance = true;
    public static Pixelator Instance = new Pixelator();
    readonly List<IEnumerator> active = new List<IEnumerator>();
    public void StartCoroutine(IEnumerator effect) { if (effect.MoveNext()) active.Add(effect); }
    public void Finish() {
        foreach (IEnumerator effect in active) Check(!effect.MoveNext(), "effect completion");
        active.Clear();
    }
}
static class AccessTools {
    public static MethodInfo Method(Type type, string name, Type[] args) {
        return type.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic, null, args, null);
    }
}
class RadialSlowInterface {
    public float EffectRadius = 10, RadialSlowInTime = .5f, RadialSlowHoldTime = 5,
        RadialSlowOutTime = .5f, RadialSlowTimeModifier = .25f;
    public bool UpdatesForNewEnemies = true, DoesCirclePass = true, DoesSepia;
    public static int circles, sepias, nativeCalls;
    public static Vector2 center;
    public static RadialSlowInterface rendered;
    IEnumerator ProcessCirclePass(Vector2 pos) {
        center = pos; rendered = this; circles++;
        yield return null;
        circles--;
    }
    IEnumerator ProcessEnsepia() { sepias++; yield return null; sepias--; }
    public void Invoke(Vector2 pos, RoomHandler room) {
        if (ClientItemAuthorityPrefix()) {
            nativeCalls++;
            if (DoesCirclePass) Pixelator.Instance.StartCoroutine(ProcessCirclePass(pos));
        }
        ClientRadialSlowInterfacePostfix(this, pos, room);
    }
}
class ShrineChestResult { public byte prefab, lootKind, chestType, identifier; public ushort flags; public float z; }
partial class EnvironmentState {
    public readonly Dictionary<int, EnvironmentState> environmentStates = new Dictionary<int, EnvironmentState>();
    public int environmentReplaysDeferred, environmentReplaysPendingMax, environmentReplaysStale,
        environmentReplaysGaveUp, environmentReplaysGiveUpLogged, snapshotReplayCycles;
    public float replayOnSnapshotAt;
    public int id, tableSourceWire, tableMajorId;
    public uint revision, moduleShotHash, chestCarryToken;
    public byte kind, switchDirection, chestCarrySlot;
    public float hitPoints, fuseEndsAt;
    public float? flamePipeEndsAt;
    public bool coopChest, chestRevival, truthChest, replayingTrap;
    public Vector2 position;
    public Vector2? majorBreakDirection;
    public ShrineChestResult bossRewardChest;
}
readonly EnvironmentState environmentState = new EnvironmentState();
static class ProjectileWire {
    public static void WriteUInt32(byte[] data,int offset,uint value) { BitConverter.GetBytes(value).CopyTo(data,offset); }
    public static void WriteSingle(byte[] data,int offset,float value) { BitConverter.GetBytes(value).CopyTo(data,offset); }
    public static void WriteUInt16(byte[] data,int offset,ushort value) { BitConverter.GetBytes(value).CopyTo(data,offset); }
}
int request;
byte[] sent;
bool SendCustomEnvironmentTrapRequest(int id, Vector2 pos, byte action) {
    Check(action == RadialSlowInterfaceTrapAction, "trap request");
    request = id; return true;
}
void PublishEnvironmentState(EnvironmentState state, byte status, byte action) {
    sent = BuildEnvironmentStatePacket(state, status, action);
}
static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
static class Time { public static float unscaledTime; }
readonly System.Diagnostics.Stopwatch profileClock = new System.Diagnostics.Stopwatch();
double ProfileSeconds(long ticks) { return 0; }
void PerfDeferredWork(double elapsed, string name) { }
void LogBoth(string message) { }
void ConfirmEnvironmentApplied(byte[] packet) { }
bool IsColumnTerminalStatus(byte kind, byte status) { return false; }
bool IsChestFuseStatus(byte status) { throw new NotSupportedException(); }
bool TryReplayBossRewardChestBirth(int id) { throw new NotSupportedException(); }
bool TrySpawnFoldingTable(EnvironmentState state) { throw new NotSupportedException(); }
bool TryReplayChestOpen(int id, Vector2 point) { throw new NotSupportedException(); }
bool TryReplayMajorHitPoints(int id, Vector2 point, float hp) { throw new NotSupportedException(); }
uint sessionEpoch = 1;
int myFloor = 1;
bool ready = true, held;
bool ClientRecoveryEnvironmentHeld() { return held; }
bool EnvironmentReplayAllowed() { return ready; }
bool TryReplayEnvironmentState(byte[] packet) {
    bool done = false;
    Check(!TryReplayRadialSlowVisualTrapPrefix(this, packet, ref done), "intercept radial action");
    return done;
}
public static void Run() {
    var client = new EtgMultiplayerPlugin { IsClient = true };
    var host = new EtgMultiplayerPlugin { hosting = true };
    var pos = new Vector2(18, 20);
    var room = new RoomHandler();
    var player = GameManager.Instance.PrimaryPlayer;
    player.CurrentRoom = room;
    player.CenterPosition = pos;
    var slow = new RadialSlowInterface();
    Instance = client;
    slow.Invoke(pos, room);
    Check(client.request == 827337349 && RadialSlowInterface.nativeCalls == 0 && RadialSlowInterface.circles == 0,
        "client prefix suppresses the native slow and pass, postfix sends Trident profile");
    host.PublishRadialSlowVisualTrap(client.request, pos);
    var invalid = (byte[])host.sent.Clone();
    ProjectileWire.WriteSingle(invalid, 16, float.NaN);
    client.Receive(invalid);
    client.held = true;
    client.Receive(host.sent);
    client.held = false;
    Check(RadialSlowInterface.circles == 0, "invalid position and recovery do not consume the event");
    client.Receive(host.sent);
    Check(RadialSlowInterface.circles == 1, "first host return must draw on requesting client");
    var rendered = RadialSlowInterface.rendered;
    Check(rendered.EffectRadius == 10 && rendered.RadialSlowInTime == .5f && rendered.RadialSlowHoldTime == 5
        && rendered.RadialSlowOutTime == .5f && (RadialSlowInterface.center-pos).sqrMagnitude == 0, "profile and center");
    client.Receive(host.sent);
    Check(RadialSlowInterface.circles == 1, "duplicate return");
    Pixelator.Instance.Finish();
    Instance = host;
    slow.Invoke(pos, room);
    Check(RadialSlowInterface.nativeCalls == 1 && RadialSlowInterface.circles == 1, "host native once");
    Pixelator.Instance.Finish();
    byte[] earlier = host.sent;
    host.PublishRadialSlowVisualTrap(client.request, pos);
    client.ready = false;
    client.Receive(host.sent);
    client.Receive(earlier);
    client.Receive(earlier);
    var deferred = client.environmentState.pendingEnvironmentReplays;
    Check(deferred.Count == 2 && !deferred.ContainsKey(client.request), "identical profiles queued independently, including reordered receipt");
    client.ready = true;
    client.DrainEnvironmentReplays(2);
    Check(RadialSlowInterface.circles == 2 && RadialSlowInterface.nativeCalls == 1, "visual only");
    Pixelator.Instance.Finish();
    slow.DoesCirclePass = false;
    slow.DoesSepia = true;
    slow.Invoke(pos, room);
    Pixelator.HasInstance = false;
    client.Receive(host.sent);
    Check(deferred.Count == 1 && RadialSlowInterface.sepias == 0, "wait for Pixelator");
    Pixelator.HasInstance = true;
    client.DrainEnvironmentReplays(1);
    Check(deferred.Count == 0 && RadialSlowInterface.sepias == 1, "sepia only");
    Pixelator.Instance.Finish();
    slow.DoesSepia = false;
    host.sent = null;
    slow.Invoke(pos, room);
    Check(host.sent == null && RadialSlowInterface.circles == 0 && RadialSlowInterface.sepias == 0, "no visual flags");
    host.PublishRadialSlowVisualTrap(client.request, new Vector2(pos.x + 64, pos.y));
    client.Receive(host.sent);
    Check(RadialSlowInterface.circles == 1 && RadialSlowInterface.center.x == pos.x + 64, "64 unit boundary");
    Pixelator.Instance.Finish();
    host.PublishRadialSlowVisualTrap(client.request, new Vector2(pos.x + 64.1f, pos.y));
    client.Receive(host.sent);
    Check(RadialSlowInterface.circles == 0 && deferred.Count == 0, "distant pass");
    client.ready = false;
    host.PublishRadialSlowVisualTrap(client.request, pos);
    client.Receive(host.sent);
    client.myFloor++;
    client.DrainEnvironmentReplays(1);
    Check(client.environmentState.environmentReplaysStale == 1 && RadialSlowInterface.circles == 0, "discard old floor");
    host.PublishRadialSlowVisualTrap(client.request, pos);
    client.Receive(host.sent);
    Check(deferred.Count == 1, "pending before reset");
    client.ClearEnvironmentState();
    client.ready = true;
    host = new EtgMultiplayerPlugin { hosting = true };
    host.PublishRadialSlowVisualTrap(client.request, pos);
    client.Receive(host.sent);
    Check(deferred.Count == 0 && RadialSlowInterface.circles == 1, "new session may reuse event number");
    Pixelator.Instance.Finish();
    Check(RadialSlowInterface.circles == 0 && RadialSlowInterface.sepias == 0, "all passes ended");
    Instance = new EtgMultiplayerPlugin { sessionStarted = false };
    slow.DoesCirclePass = true;
    slow.Invoke(pos, room);
    Check(RadialSlowInterface.circles == 1 && Instance.sent == null && Instance.request == 0, "offline native only");
    Pixelator.Instance.Finish();
}
