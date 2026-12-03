using System;
using System.Collections;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static bool operator ==(Object left, Object right)
        {
            bool leftNull = ReferenceEquals(left, null) || left.destroyed;
            bool rightNull = ReferenceEquals(right, null) || right.destroyed;
            return leftNull || rightNull ? leftNull == rightNull : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    public class GameObject : Object { }
    public struct Vector2 { public float x, y; }
    public class WaitForSeconds { public WaitForSeconds(float seconds) { } }
}
public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    public static IntVector2 operator +(IntVector2 left, IntVector2 right)
    { return new IntVector2(left.x + right.x, left.y + right.y); }
    public Vector2 ToVector2() { return new Vector2 { x = x, y = y }; }
}
namespace Dungeonator
{
    public class Dungeon { }
    public class RoomArea { public IntVector2 basePosition = new IntVector2(30, 40); }
    public class RoomHandler { public RoomArea area = new RoomArea(); }
}
public class PlayerController : UnityEngine.Object
{
    public int warps, reunions;
    public Vector2 point;
    public void WarpToPoint(Vector2 destination) { warps++; point = destination; }
    public void ReuniteWithOtherPlayer(PlayerController player) { reunions++; }
}
public class GameManager
{
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public static GameManager Instance;
    public Dungeon Dungeon = new Dungeon();
    public bool IsLoadingLevel;
    public GameType CurrentGameType;
    public PlayerController other = new PlayerController();
    public PlayerController GetOtherPlayer(PlayerController player) { return other; }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool sessionStarted = true, IsClient;
        private uint sessionEpoch = 3;
        private int myFloor = 5, hostFloorCounter = 2;
        private Guid wireSessionId = Guid.NewGuid();
        private sealed class Peer { public uint originBinding = 9; }
        private readonly Peer peer = new Peer();
        private Peer WeaponOwnerForSlot(int slot) { return peer; }
        private sealed class RemoteReloadSceneEntry
        {
            public int floor, slot;
            public uint epoch, originBinding;
            public Guid wireSession;
            public GameObject ghost;
        }
        private static int checks, failures;
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }
        private static void ReloadFloors()
        {
            foreach (bool client in new[] { false, true })
            {
                var plugin = new EtgMultiplayerPlugin { IsClient = client };
                int floor = client ? plugin.myFloor : plugin.hostFloorCounter;
                var entry = new RemoteReloadSceneEntry { floor = floor, epoch = plugin.sessionEpoch,
                    wireSession = plugin.wireSessionId, ghost = new GameObject(), originBinding = 9 };
                Check(plugin.ReloadSceneRoutineCurrent(plugin.sessionEpoch, plugin.wireSessionId, floor, 0, 9)
                    && plugin.ReloadSceneIdentityCurrent(entry), "reload current floor accepted " + client);
                if (client) plugin.myFloor++; else plugin.hostFloorCounter++;
                Check(!plugin.ReloadSceneRoutineCurrent(plugin.sessionEpoch, plugin.wireSessionId, floor, 0, 9)
                    && !plugin.ReloadSceneIdentityCurrent(entry), "reload previous floor retired " + client);
            }
        }
        private static void TeleporterEye()
        {
            foreach (bool client in new[] { false, true })
            {
                for (int invalidation = 0; invalidation <= 8; invalidation++)
                {
                    GameManager.Instance = new GameManager { CurrentGameType = GameManager.GameType.COOP_2_PLAYER };
                    var plugin = new EtgMultiplayerPlugin { IsClient = client };
                    var player = new PlayerController();
                    IEnumerator routine = plugin.EnterRemoteTeleporterEye(player, new RoomHandler());
                    Check(routine.MoveNext() && player.warps == 0, "eye waits before warp " + client + "/" + invalidation);
                    if (invalidation == 1) plugin.sessionEpoch++;
                    if (invalidation == 2) { if (client) plugin.myFloor++; else plugin.hostFloorCounter++; }
                    if (invalidation == 3) GameManager.Instance.Dungeon = new Dungeon();
                    if (invalidation == 4) GameManager.Instance.IsLoadingLevel = true;
                    if (invalidation == 5) player.destroyed = true;
                    if (invalidation == 6) plugin.sessionStarted = false;
                    if (invalidation == 7) GameManager.Instance = null;
                    if (invalidation == 8) GameManager.Instance.Dungeon = null;
                    Check(!routine.MoveNext() && player.warps == (invalidation == 0 ? 1 : 0),
                        "eye respects lifetime " + client + "/" + invalidation);
                    if (invalidation == 0)
                        Check(player.point.x == 42 && player.point.y == 44 && GameManager.Instance.other.reunions == 1,
                            "eye valid landing and coop reunion " + client);
                }
            }
        }
        public static int Main()
        {
            ReloadFloors();
            TeleporterEye();
            Console.WriteLine("H3_LIFECYCLE checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
