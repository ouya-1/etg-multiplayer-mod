using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public Vector3 ToVector3ZUp(float depth) { return new Vector3(x, y, depth); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
    }
    public static class Mathf { public static int FloorToInt(float value) { return (int)Math.Floor(value); } }
    public static class Time { public static float unscaledTime; }
    public sealed class Transform { public Vector3 position; }
    public struct Bounds { public Vector3 center; }
}

namespace Dungeonator
{
    public enum CellType { FLOOR, WALL, PIT }
    public struct IntVector2
    {
        public int x, y;
        public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    }
    public sealed class CellArea { public IntVector2 basePosition, dimensions; }
    public sealed class RoomHandler { public CellArea area; }
    public sealed class CellData
    {
        public CellType type = CellType.PIT;
        public bool isOccupied, containsTrap, isExitCell;
        public RoomHandler parentRoom;
    }
    public sealed class DungeonData
    {
        public readonly CellData[,] cells = new CellData[8, 8];
        public CellData this[int column, int row] { get { return cells[column, row]; } }
        public bool CheckInBoundsAndValid(int column, int row)
        {
            return column >= 0 && column < 8 && row >= 0 && row < 8 && cells[column, row] != null;
        }
    }
    public sealed class Dungeon { public DungeonData data; public TileIndices tileIndices = new TileIndices(); }
}

public static class GlobalDungeonData
{
    public enum ValidTilesets { CASTLEGEON, GUNGEON, MINEGEON, CATACOMBGEON, FORGEGEON }
}
public sealed class TileIndices { public GlobalDungeonData.ValidTilesets tilesetId; }
public sealed class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public Dungeon Dungeon;
}
public sealed class SpeculativeRigidbody { public Vector2 UnitCenter; }
public sealed class AIActor
{
    public RoomHandler ParentRoom;
    public Transform transform = new Transform();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
}
public sealed class Sprite { public Bounds GetBounds() { return new Bounds(); } }
public sealed class PickupObject { public Sprite sprite = new Sprite(); }
public static class GlobalItemIds { public const int RobotArm = 1, RobotBalloons = 2; }
public static class PickupObjectDatabase
{
    private static readonly PickupObject item = new PickupObject();
    public static PickupObject GetById(int id) { return item; }
}

namespace EtgMultiplayer
{
    internal static class WireProtocol { internal const uint Magic = 1u; }
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, IsClient;
        private float npcOxSendTimer;
        private readonly Dictionary<Guid, NpcOxOwner> npcOxOwners = new Dictionary<Guid, NpcOxOwner>();
        private readonly List<string> logs = new List<string>();
        private static int checks, failures;
        private void LogBoth(string message) { logs.Add(message); }
        private static void IgnoreWarning(string message) { }

        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }

        private NpcOxOwner BeginDrop(bool hasRoom)
        {
            RoomHandler room = new RoomHandler { area = new CellArea {
                basePosition = new IntVector2(1, 1), dimensions = new IntVector2(6, 6) } };
            DungeonData data = new DungeonData();
            for (int column = 0; column < 8; column++)
                for (int row = 0; row < 8; row++)
                    data.cells[column, row] = new CellData { parentRoom = room };
            GameManager.Instance = new GameManager { Dungeon = new Dungeon { data = data } };
            Time.unscaledTime = 100f;
            Instance = this;
            AIActor carrier = new AIActor { ParentRoom = hasRoom ? room : null };
            carrier.specRigidbody.UnitCenter = new Vector2(3.25f, 3.75f);
            NpcOxOwner owner = new NpcOxOwner { Progress = new NpcOxProgress {
                Stage = 1, Flags = NpcOxSourceWire.Eligible, Requested = 3 }, ArmCarrier = carrier, BalloonCarrier = carrier };
            owner.Progress.Arm.State = owner.Progress.Balloons.State = 2;
            npcOxOwners.Add(Guid.Empty, owner);
            NpcOxDeathPostfix(carrier);
            Check(owner.PendingArmDrop.Pending && owner.PendingBalloonDrop.Pending
                && owner.Progress.Arm.State == 1 && owner.Progress.Balloons.State == 1,
                "unresolved death preserves both pending drops without publishing ground rewards");
            Check(owner.PendingArmDrop.ExpiresAt == 130f && owner.PendingBalloonDrop.ExpiresAt == 130f,
                "death sets both deadlines from the current unscaled time");
            logs.Clear();
            return owner;
        }

        private void TestTimeout()
        {
            NpcOxOwner owner = BeginDrop(false);
            NpcOxProgress report = owner.Progress.Copy();
            Time.unscaledTime = 129.99f;
            ResolvePendingNpcOxDrops(owner);
            Check(owner.PendingArmDrop.Pending && owner.PendingBalloonDrop.Pending
                && owner.Progress.Arm.State == 1 && owner.Progress.Balloons.State == 1 && logs.Count == 0,
                "room-null drops wait without warning before timeout");
            Time.unscaledTime = 130f;
            ResolvePendingNpcOxDrops(owner);
            Check(!owner.PendingArmDrop.Pending, "Arm room-null drop retires at timeout");
            Check(!owner.PendingBalloonDrop.Pending, "Balloon room-null drop retires at timeout");
            Check(owner.Progress.Arm.State == NpcOxSourceWire.SourceGone && owner.Progress.Balloons.State == NpcOxSourceWire.SourceGone,
                "expired drops reach the SourceGone terminal state");
            Check(logs.Count == 2 && logs[0].Contains("NPC-OX-DROP-ABANDONED: arm room-null timeout")
                && logs[1].Contains("NPC-OX-DROP-ABANDONED: balloons room-null timeout"),
                "each abandoned drop logs its warning");
            GameManager.Instance.Dungeon.data[3, 3].type = CellType.FLOOR;
            for (int retry = 0; retry < 4; retry++) ResolvePendingNpcOxDrops(owner);
            AcceptNpcOxReport(Guid.Empty, Guid.Empty, report);
            Check(owner.Progress.Arm.State == NpcOxSourceWire.SourceGone && owner.Progress.Balloons.State == NpcOxSourceWire.SourceGone
                && !owner.PendingArmDrop.Pending && !owner.PendingBalloonDrop.Pending,
                "floor availability and stale reports cannot revive abandoned rewards");
            Check(logs.Count == 2, "terminal drops do not repeat warnings");
        }

        private void TestRecovery(bool hasRoom)
        {
            NpcOxOwner owner = BeginDrop(hasRoom);
            Time.unscaledTime = 130f;
            DungeonData data = GameManager.Instance.Dungeon.data;
            if (hasRoom)
            {
                ResolvePendingNpcOxDrops(owner);
                Check(owner.PendingArmDrop.Pending && owner.PendingBalloonDrop.Pending && logs.Count == 0,
                    "valid-room pending drops survive room-null deadline");
                data[5, 5].type = CellType.FLOOR;
            }
            else data[3, 3].type = CellType.FLOOR;
            ResolvePendingNpcOxDrops(owner);
            Check(!owner.PendingArmDrop.Pending && !owner.PendingBalloonDrop.Pending
                && owner.Progress.Arm.State == 3 && owner.Progress.Balloons.State == 3,
                "available floor resolves both rewards before considering timeout room=" + hasRoom);
            foreach (NpcOxSource source in new[] { owner.Progress.Arm, owner.Progress.Balloons })
            {
                Check(source.X == (hasRoom ? 5.5f : 3.25f) && source.Y == (hasRoom ? 5.5f : 3.75f)
                    && data[Mathf.FloorToInt(source.X), Mathf.FloorToInt(source.Y)].type == CellType.FLOOR,
                    "published coordinates match the actual resolved FLOOR room=" + hasRoom);
            }
            ResolvePendingNpcOxDrops(owner);
            Check(logs.Count == 0 && owner.Progress.Arm.State == 3 && owner.Progress.Balloons.State == 3,
                "resolved rewards remain complete without abandonment warnings room=" + hasRoom);
        }

        public static int Main()
        {
            new EtgMultiplayerPlugin().TestTimeout();
            new EtgMultiplayerPlugin().TestRecovery(false);
            new EtgMultiplayerPlugin().TestRecovery(true);
            Console.WriteLine("CHECKS " + checks + " FAILURES " + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
