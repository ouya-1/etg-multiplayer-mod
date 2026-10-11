using System;
using System.Collections.Generic;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
    public class Transform { public string position = "1,2"; }
}
namespace Dungeonator
{
    public class RoomHandler
    {
        public enum ActiveEnemyType { RoomClear }
        public Area area = new Area();
        public bool IsSealed = true;
        public List<DungeonDoorController> connectedDoors = new List<DungeonDoorController>();
        public string GetRoomName() { return "boss"; }
        public bool UnsealConditionsMet() { return false; }
        public int GetActiveEnemiesCount(ActiveEnemyType type) { return 1; }
    }
    public class Area { public int basePosition = 7; }
}
public class HealthHaver { public bool IsDead; }
public class PlayerController
{
    public Dungeonator.RoomHandler CurrentRoom = new Dungeonator.RoomHandler();
    public UnityEngine.Transform transform = new UnityEngine.Transform();
    public HealthHaver healthHaver = new HealthHaver();
    public bool IsGhost;
    public string CurrentInputState = "AllInput";
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer = new PlayerController();
    public bool IsLoadingLevel, IsFoyer, IsPaused;
}
public class Blocker { public bool isSealed = true; }
public class DungeonDoorController
{
    public UnityEngine.Transform transform = new UnityEngine.Transform();
    public string Mode = "BOSS_DOOR_ONLY_UNSEALS";
    public bool IsSealed = true, isLocked, KeepBossDoorSealed;
    public DungeonDoorController subsidiaryDoor;
    public Blocker subsidiaryBlocker = new Blocker();
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool sessionStarted = true, localDowned, IsClient = true;
        private int mySlot = 1, myFloor = 1, localLifePhase = 5;
        private class NetworkRoom { public int flags = 0, enemies = 0; }
        private class BossAssembly { public DungeonDoorController door; public int phase = 2; }
        private readonly Dictionary<int, NetworkRoom> networkRooms = new Dictionary<int, NetworkRoom>();
        private readonly Dictionary<int, BossAssembly> bossAssemblies = new Dictionary<int, BossAssembly>();
        private readonly List<string> logs = new List<string>();
        private static int NetworkRoomKey(int value) { return value; }
        private bool BossAssemblyHolding(Dungeonator.RoomHandler room) { return false; }
        private bool ClientBossDoorProximityHeld(BossAssembly gate) { return true; }
        private void LogBoth(string text) { logs.Add(text); }
        private static int checks;
        private static void Check(bool condition, string label)
        {
            checks++;
            if (!condition) throw new Exception(label);
        }
        public static void Main()
        {
            var plugin = new EtgMultiplayerPlugin();
            var gm = GameManager.Instance;
            var room = gm.PrimaryPlayer.CurrentRoom;
            var door = new DungeonDoorController();
            room.connectedDoors.Add(door);
            plugin.bossAssemblies[7] = new BossAssembly { door = door };
            plugin.networkRooms[7] = new NetworkRoom();
            plugin.TickRevivalTraversalTrace();
            Check(plugin.logs.Count == 0, "dormant");
            plugin.BeginRevivalTraversalTrace();
            plugin.TickRevivalTraversalTrace();
            Check(plugin.logs.Count == 1 && plugin.revivalTraversalSamples == 19, "immediate sample");
            Check(plugin.logs[0].Contains("netKnown=True") && plugin.logs[0].Contains("netEnemies=0")
                && plugin.logs[0].Contains("localEnemies=1"), "native-authority discrepancy");
            Check(plugin.logs[0].Contains("assemblyPhase:2") && plugin.logs[0].Contains("clientProximityHeld:True")
                && plugin.logs[0].Contains("subBlocker:True"), "door diagnostics");
            plugin.TickRevivalTraversalTrace();
            Check(plugin.logs.Count == 1, "rate limit");
            for (int i = 1; i < 25; i++)
            {
                UnityEngine.Time.unscaledTime = i * 2f;
                plugin.TickRevivalTraversalTrace();
            }
            Check(plugin.logs.Count == 20, "bounded samples");
            Check(room.IsSealed && door.IsSealed && door.subsidiaryBlocker.isSealed
                && !gm.PrimaryPlayer.healthHaver.IsDead, "no gameplay mutation");
            plugin.BeginRevivalTraversalTrace();
            plugin.localDowned = true;
            plugin.TickRevivalTraversalTrace();
            Check(plugin.revivalTraversalSamples == 0, "downed cancels");
            plugin.localDowned = false;
            plugin.BeginRevivalTraversalTrace();
            gm.IsLoadingLevel = true;
            plugin.TickRevivalTraversalTrace();
            Check(plugin.revivalTraversalSamples == 0, "load cancels");
            gm.IsLoadingLevel = false;
            plugin.BeginRevivalTraversalTrace();
            plugin.sessionStarted = false;
            plugin.TickRevivalTraversalTrace();
            Check(plugin.revivalTraversalSamples == 0, "disconnect cancels");
            plugin.sessionStarted = true;
            plugin.BeginRevivalTraversalTrace();
            UnityEngine.Time.unscaledTime += 41f;
            plugin.TickRevivalTraversalTrace();
            Check(plugin.revivalTraversalSamples == 0, "expiry without ticks");
            plugin.BeginRevivalTraversalTrace();
            gm.PrimaryPlayer = null;
            plugin.TickRevivalTraversalTrace();
            Check(plugin.logs[plugin.logs.Count - 1].Contains("missingPlayerOrRoom=true"), "missing player");
            plugin.ClearRevivalTraversalTrace();
            Check(plugin.revivalTraversalSamples == 0 && plugin.revivalTraversalUntil == 0f
                && plugin.revivalTraversalNextAt == 0f, "explicit cleanup");
            Console.WriteLine("REVIVAL-TRAVERSAL checks=" + checks + " failures=0 nativeUnityExecution=false");
        }
    }
}
