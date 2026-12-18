using System;
using System.Collections.Generic;

// Native arrival occurs after the boarding call. Movement remains possible only
// when the actual product input override has been released.
public struct Vector2
{
    public float x, y;
    public Vector2(float a, float b) { x = a; y = b; }
    public static Vector2 zero { get { return new Vector2(); } }
    public float sqrMagnitude { get { return x * x + y * y; } }
    public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
    public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
    public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    public IntVector2 ToIntVector2(VectorConversions ignored) { return new IntVector2(); }
}
public struct Vector3
{
    public float x, y, z;
    public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
    public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0f); }
}
public struct IntVector2 { public int x; }
public enum VectorConversions { Floor }
public enum CellType { FLOOR, PIT }
public sealed class Cell { public CellType type = CellType.FLOOR; }
public sealed class RoomHandler
{
    public readonly RoomArea area = new RoomArea();
    public enum VisibilityStatus { CURRENT }
    public enum ActiveEnemyType { RoomClear, All }
    public BossTriggerZone[] bossTriggerZones;
    public bool IsSealed;
    public bool hasActiveEnemies = true;
    public bool HasActiveEnemies(ActiveEnemyType type) { return hasActiveEnemies; }
    public string GetRoomName() { return "fixture-room"; }
}
public sealed class RoomArea
{
    public IntVector2 basePosition;
    public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory = PrototypeDungeonRoom.RoomCategory.BOSS;
}
public static class PrototypeDungeonRoom { public enum RoomCategory { BOSS } }
public class Component
{
    public string name = "fixture-intro";
    public int starts;
    public readonly Dictionary<Type, object> components = new Dictionary<Type, object>();
    public T GetComponent<T>() where T : class
    {
        object value;
        return components.TryGetValue(typeof(T), out value) ? value as T : null;
    }
}
public class AIActor : Component
{
    public RoomHandler ParentRoom;
    public bool IsGone;
    public readonly HealthHaver healthHaver = new HealthHaver();
    public int GetInstanceID() { return 1; }
}
public class HealthHaver { public bool IsDead; }
public class GenericIntroDoer : Component
{
    public enum TriggerType { BossTriggerZone, PlayerEnteredRoom }
    public TriggerType triggerType;
    public int skips;
    public bool m_isRunning, m_hasTriggeredWalkIn;
    public void SkipWalkIn() { skips++; m_hasTriggeredWalkIn = true; }
    public void TriggerSequence(PlayerController player)
    {
        if (player == null) throw new Exception("FAIL: null primary intro player");
        starts++;
    }
}
public class GatlingGullIntroDoer : Component { public void TriggerSequence(PlayerController player) { starts++; } }
public class SpecificIntroDoer { public bool IsIntroFinished; }
public class HelicopterIntroDoer { }
public class MetalGearRatIntroDoer { }
public class MegalichIntroDoer { }
public class InfinilichIntroDoer { }
public class AdvancedDraGunIntroDoer { }
public class ObjectVisibilityManager { public void ChangeToVisibility(RoomHandler.VisibilityStatus status) { } }
public class BossTriggerZone
{
    public RoomHandler ParentRoom;
    public bool HasTriggered;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
}
public class DungeonDoorController
{
    public sealed class DoorObject { public bool activeInHierarchy = true; }
    public sealed class Blocker { public bool isSealed; }
    public bool IsSealed;
    public readonly DoorObject gameObject = new DoorObject();
    public DungeonDoorController subsidiaryDoor;
    public Blocker subsidiaryBlocker;
    public void DoSeal(RoomHandler room) { IsSealed = true; }
    public void DoUnseal(RoomHandler room) { IsSealed = false; }
}
public sealed class DungeonData
{
    public bool valid = true;
    public RoomHandler room;
    public readonly Cell cell = new Cell();
    public readonly List<RoomHandler> rooms = new List<RoomHandler>();
    public bool CheckInBoundsAndValid(IntVector2 ignored) { return valid; }
    public Cell this[IntVector2 ignored] { get { return cell; } }
    public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 ignored) { return room; }
}
public sealed class Dungeon { public static bool IsGenerating; public readonly DungeonData data = new DungeonData(); }
public sealed class Transform { public Vector3 position; }
public class CameraController
{
    public CameraController Camera;
    public Vector3 OverridePosition;
    public readonly Transform transform = new Transform();
}
public enum ColliderType { HitBox }
public sealed class SpeculativeRigidbody
{
    public Vector2 Velocity, UnitCenter, UnitBottomLeft, UnitTopRight;
    public Transform transform;
    public Vector2 GetUnitCenter(ColliderType type) { return transform == null ? UnitCenter : (Vector2)transform.position; }
}
public sealed class PlayerController
{
    public RoomHandler CurrentRoom;
    public bool IsGhost;
    public readonly Transform transform = new Transform();
    public readonly SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public readonly HashSet<string> locks = new HashSet<string>();
    public int warps;
    public PlayerController() { specRigidbody.transform = transform; }
    public void SetInputOverride(string key) { locks.Add(key); }
    public void ClearInputOverride(string key) { locks.Remove(key); }
    public void WarpToPoint(Vector2 point, bool unused, bool unused2) { transform.position = point; warps++; }
}
public sealed class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public readonly Dungeon Dungeon = new Dungeon();
    public PlayerController PrimaryPlayer = new PlayerController();
    public CameraController MainCameraController;
    public bool IsPaused, IsLoadingLevel, PreventPausing;
}
public static class Time { public static float unscaledTime; }

public partial class EtgMultiplayerPlugin
{
    private static bool IsFinalBossDoorAlreadyOpened(DungeonDoorController door) { return false; }
    private static void UnsealFinalBossDoorColliders(DungeonDoorController door, RoomHandler room) { }
    private bool IsClient, localDowned, applyingBossBoarding;
    private bool ClientRecoveryBlocked;
    private bool ready = true;
    private int mySlot, localBossBoardingKey, hostFloorCounter = 1, myFloor = 1;
    private long bossBoardingsApplied;
    private Guid participantId = Guid.NewGuid();
    private object manualPeer;
    private const byte MsgBossAssemblyAck = 0x76;
    private sealed class Peer
    {
        public bool hasPos, recoveryRequired, hostResumeRequired, transportRecoveryPending;
        public int floor, assignedSlot;
        public float lastPacketTime, lastRx;
        public Vector2 netPos;
        public Guid participantId;
    }
    private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
    private readonly List<byte[]> sent = new List<byte[]>();
    private bool LocalVitalsReady() { return ready && GameManager.Instance.PrimaryPlayer != null; }
    private static byte[] BuildPickupControl(byte type, int key)
    {
        byte[] packet = new byte[16];
        packet[4] = type;
        Array.Copy(BitConverter.GetBytes(key), 0, packet, 8, 4);
        return packet;
    }
    private void SendWorldPacket(byte[] packet, object peer) { sent.Add(packet); }
    private static int checks;
    private static void Check(bool ok, string name)
    {
        checks++;
        if (!ok) throw new Exception("FAIL: " + name);
    }
    private BossAssembly Gate(int key, byte phase, uint token)
    {
        BossAssembly gate = new BossAssembly { key = key, room = new RoomHandler(), phase = phase, token = token, mask = 15 };
        for (int i = 0; i < 4; i++)
        {
            gate.landing[i] = new Vector2(20 + 2 * i, 30);
            gate.identities[i] = participantId;
        }
        return gate;
    }
    private static void Sequential(int slot, bool oldLast)
    {
        GameManager.Instance = new GameManager();
        Time.unscaledTime = 10;
        EtgMultiplayerPlugin p = new EtgMultiplayerPlugin { IsClient = slot > 0, mySlot = slot };
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        player.SetInputOverride("unrelated");
        BossAssembly old = p.Gate(1, 2, 1);
        old.localToken = old.token;
        BossAssembly next = p.Gate(2, 1, 2);
        GameManager.Instance.Dungeon.data.room = next.room;
        player.CurrentRoom = old.room;
        p.ApplyBossBoarding(next);
        Check(player.warps == 1 && next.localToken == 2 && p.localBossBoardingKey == 2, "new boarding owns lock");
        Check(next.acknowledgements == 0 && p.sent.Count == 0, "room has not arrived yet");

        // Both dictionary visitation orders must preserve the pending owner's lock.
        player.CurrentRoom = next.room;
        if (!oldLast) p.ApplyBossBoarding(old);
        Check(player.locks.Contains("etgm-boss-assembly"), "completed room cannot release pending room lock");
        if (!player.locks.Contains("etgm-boss-assembly")) player.transform.position = new Vector2(100, 100);
        p.ApplyBossBoarding(next);
        if (oldLast) p.ApplyBossBoarding(old);
        Check(player.locks.Contains("etgm-boss-assembly"), "later completed room cannot release pending room lock");
        Check(p.localBossBoardingKey == next.key && player.warps == 1, "old room neither resets owner nor repeats warp");
        Check(slot == 0 ? next.acknowledgements == 1 : p.sent.Count == 1, "arrival acknowledged without forced ready");
        if (slot > 0)
        {
            Check(BitConverter.ToInt32(p.sent[0], 8) == next.key && BitConverter.ToUInt32(p.sent[0], 12) == next.token,
                "ack carries current room token");
            p.ApplyBossBoarding(next);
            Check(p.sent.Count == 1, "ack throttled");
            Time.unscaledTime += 0.3f;
            p.ApplyBossBoarding(next);
            Check(p.sent.Count == 2, "ack retries while waiting for host");
        }
        next.phase = 2;
        p.ApplyBossBoarding(next);
        Check(!player.locks.Contains("etgm-boss-assembly") && p.localBossBoardingKey == 0, "owner commit releases its lock");
        Check(player.locks.Contains("unrelated"), "commit preserves unrelated lock");
        BossAssembly third = p.Gate(3, 1, 3);
        GameManager.Instance.Dungeon.data.room = third.room;
        p.ApplyBossBoarding(third);
        p.ApplyBossBoarding(old);
        p.ApplyBossBoarding(next);
        Check(player.locks.Contains("etgm-boss-assembly") && p.localBossBoardingKey == 3,
            "two retired rooms preserve third room lock");
    }
    private static void Guards()
    {
        for (int mode = 0; mode < 7; mode++)
        {
            GameManager.Instance = new GameManager();
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin { IsClient = true, mySlot = 1 };
            BossAssembly gate = p.Gate(2, 1, 2);
            GameManager.Instance.Dungeon.data.room = gate.room;
            if (mode == 0)
            {
                gate.token = 0;
                GameManager.Instance.PrimaryPlayer.CurrentRoom = gate.room;
                GameManager.Instance.PrimaryPlayer.transform.position = gate.landing[1];
            }
            if (mode == 1) gate.mask = 1;
            if (mode == 2) gate.identities[1] = Guid.NewGuid();
            if (mode == 3) p.localDowned = true;
            if (mode == 4) p.ready = false;
            if (mode == 5) GameManager.Instance.Dungeon.data.valid = false;
            if (mode == 6) GameManager.Instance.Dungeon.data.cell.type = CellType.PIT;
            p.ApplyBossBoarding(gate);
            Check(GameManager.Instance.PrimaryPlayer.warps == 0 && p.sent.Count == 0
                && p.localBossBoardingKey == 0, "invalid boarding remains rejected " + mode);
        }
    }
    public static int Main()
    {
        try
        {
            for (int slot = 0; slot < 4; slot++) foreach (bool oldLast in new[] { false, true }) Sequential(slot, oldLast);
            Guards();
#if BOARDING_DEADLINE
            BossSoftlockCases();
            H1BossCases();
#endif
            Console.WriteLine("PASS " + checks + " boarding ownership checks; nativeUnityExecution=false");
            return 0;
        }
        catch (Exception e) { Console.WriteLine(e.Message); return 1; }
    }
}
