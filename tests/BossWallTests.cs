using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

namespace UnityEngine
{
    public class Object {}
    public struct Vector2 { public float x, y; }
    public static class Time { public static float unscaledTime; }
}
namespace HarmonyLib
{
    public static class AccessTools
    {
        public static MethodInfo Method(Type t, string n) { return t.GetMethod(n, BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic); }
    }
    public class HarmonyMethod { public HarmonyMethod(Type t, string n) {} }
    public class Harmony { public void Patch(MethodInfo m, HarmonyMethod prefix = null, HarmonyMethod postfix = null) {} }
}
public struct IntVector2 { public int x, y; public IntVector2(int x, int y) { this.x = x; this.y = y; } }
namespace Dungeonator
{
    public class Dungeon { public DungeonData data = new DungeonData(); }
    public class DungeonData { public List<RoomHandler> rooms = new List<RoomHandler>(); }
    public class Area { public IntVector2 basePosition; }
    public class RoomHandler
    {
        public enum ActiveEnemyType { All, RoomClear }
        public enum VisibilityStatus { OBSCURED, CURRENT }
        public Area area = new Area();
        public Action OnEnemiesCleared;
        public bool IsSealed;
        public int enemies, unrelatedCalls;
        public VisibilityStatus visibility;
        public bool HasActiveEnemies(ActiveEnemyType t) { return enemies > 0; }
        public int GetActiveEnemiesCount(ActiveEnemyType t) { return enemies; }
        public string GetRoomName() { return "NativeWallRoom"; }
    }
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public Dungeon Dungeon = new Dungeon();
}
public class PixelCollider { public bool Enabled = true; public Vector2 UnitBottomLeft, UnitTopRight; }
public class SpeculativeRigidbody { public List<PixelCollider> PixelColliders = new List<PixelCollider>(); }
public class Animator { public int plays; public bool fail; public void Play() { if (fail) throw new Exception("animation not ready"); plays++; } }
public class BraveBehaviour
{
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public Animator spriteAnimator = new Animator();
}
public class SpawnManager
{
    public static SpawnManager Instance = new SpawnManager();
    public int clears;
    public void ClearRectOfDecals(Vector2 a, Vector2 b) { clears++; }
}
public partial class BulletKingWallOpenDoer : BraveBehaviour
{
    public BulletKingWallOpenDoer() { for (int i = 0; i < 6; i++) specRigidbody.PixelColliders.Add(new PixelCollider()); }
    public void Subscribe(RoomHandler room)
    {
        room.OnEnemiesCleared += (Action)Delegate.CreateDelegate(typeof(Action), this,
            GetType().GetMethod("OnBossKill", BindingFlags.Instance | BindingFlags.NonPublic));
    }
    public void Start() {}
    public void NativeClear()
    {
        if (!EtgMultiplayerPlugin.BossWallClearPrefix(this)) return;
        OnBossKill();
        EtgMultiplayerPlugin.BossWallClearPostfix(this);
    }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        public bool sessionStarted = true, IsClient, hosting = true, ready = true;
        public const uint Magic = 0xCAFE1234;
        private const int RoomRecordSize = 8;
        private const byte MsgRoomState = 0x74, ProtocolRevision = 102;
        private uint roomStateSequence;
        private readonly Dictionary<int, NetworkRoom> networkRooms = new Dictionary<int, NetworkRoom>();
        private readonly Dictionary<int, int> publishedRoomSignatures = new Dictionary<int, int>();
        public List<byte[]> sent = new List<byte[]>();
        private sealed class NetworkRoom { public IntVector2 origin; public byte flags; public int enemies; public uint sequence; }
        private static int NetworkRoomKey(IntVector2 v) { return v.x * 1000 + v.y; }
        private bool CanCreateEnemyDummies() { return ready; }
        private static int LiveRoomClearEnemies(RoomHandler r) { return r.enemies; }
        private void BroadcastWorldPacket(byte[] p) { sent.Add(p); }
        private static void LogBoth(string s) {}
        private static void EnvironmentLogThrottled(string k, string s) {}
        public byte[] Packet(RoomHandler room, uint sequence) { return BuildRoomStatePacket(new List<RoomHandler> { room }, 0, 1, sequence); }
        public void Accept(byte[] packet) { HandleRoomState(packet); }
        public void Tick() { TickBossWalls(); }
        public void Reset()
        {
            ClearBossWalls();
            networkRooms.Clear();
        }
        public static void Clean()
        {
            bossWallBindings.Clear();
            bossWallReplay = null;
            Time.unscaledTime = 0f;
        }
        public static int Bindings { get { return bossWallBindings.Count; } }
        public static byte Flag(RoomHandler room) { return BossWallRoomFlag(room); }
        public static BulletKingWallOpenDoer Scope { get { return bossWallReplay; } }
        public static bool Complete(BulletKingWallOpenDoer wall)
        {
            foreach (BossWallBinding b in bossWallBindings) if (b.wall == wall) return b.completed;
            return false;
        }
    }
}
public static class BossWallTests
{
    static int checks;
    static void Check(bool condition, string message) { checks++; if (!condition) throw new Exception("FAIL: " + message); }
    static RoomHandler Room(int x)
    {
        var room = new RoomHandler();
        room.area.basePosition = new IntVector2(x, 2);
        room.OnEnemiesCleared += delegate { room.unrelatedCalls++; };
        GameManager.Instance.Dungeon.data.rooms.Add(room);
        return room;
    }
    static BulletKingWallOpenDoer Wall(RoomHandler room)
    {
        var wall = new BulletKingWallOpenDoer();
        wall.Subscribe(room);
        EtgMultiplayerPlugin.BossWallStartPostfix(wall);
        return wall;
    }
    static EtgMultiplayerPlugin Fresh(bool client)
    {
        EtgMultiplayerPlugin.Clean();
        GameManager.Instance = new GameManager();
        var p = new EtgMultiplayerPlugin { IsClient = client };
        EtgMultiplayerPlugin.Instance = p;
        return p;
    }
    static byte[] State(EtgMultiplayerPlugin p, RoomHandler room, uint seq, byte flags, int enemies)
    {
        byte[] packet = p.Packet(room, seq);
        packet[16] = flags;
        Array.Copy(BitConverter.GetBytes((ushort)enemies), 0, packet, 18, 2);
        return packet;
    }
    static bool Open(BulletKingWallOpenDoer wall) { return !wall.specRigidbody.PixelColliders[4].Enabled && !wall.specRigidbody.PixelColliders[5].Enabled; }
    static void HostChecks()
    {
        var p = Fresh(false); var room = Room(1); var wall = Wall(room);
        Check(EtgMultiplayerPlugin.Bindings == 1, "native subscription binds");
        EtgMultiplayerPlugin.BossWallStartPostfix(wall);
        Check(EtgMultiplayerPlugin.Bindings == 1, "duplicate Start binding ignored");
        Check((p.Packet(room, 1)[16] & 8) == 0, "empty room alone cannot authorize a wall");
        room.IsSealed = true; room.enemies = 2;
        wall.NativeClear();
        Check(Open(wall) && EtgMultiplayerPlugin.Complete(wall), "host native callback completes");
        Check((p.Packet(room, 2)[16] & 8) != 0, "native completion is published");
        Check(p.sent.Count == 1 && (p.sent[0][16] & 8) != 0, "postfix publishes terminal immediately");
        var other = Room(2);
        Check((p.Packet(other, 3)[16] & 8) == 0, "terminal does not authorize another room");
        p.Reset();
        Check((p.Packet(room, 4)[16] & 8) != 0, "same-dungeon reset preserves native completion");
        GameManager.Instance.Dungeon = new Dungeon();
        Check(EtgMultiplayerPlugin.Flag(room) == 0, "old dungeon cannot publish terminal");
        p.Reset();
        Check(EtgMultiplayerPlugin.Bindings == 0, "reset prunes old native bindings");

        p = Fresh(false); room = Room(1); wall = Wall(room); var second = Wall(room);
        wall.NativeClear();
        Check(EtgMultiplayerPlugin.Flag(room) == 0, "all subscribed walls must complete");
        second.NativeClear();
        Check(EtgMultiplayerPlugin.Flag(room) == 8, "all wall callbacks authorize the room");
        p = Fresh(false); room = Room(1); wall = Wall(room); wall.spriteAnimator.fail = true;
        try { wall.NativeClear(); } catch (Exception) {}
        Check(EtgMultiplayerPlugin.Flag(room) == 0, "partial native failure is not a completion");
        p = Fresh(false); room = Room(1);
        EtgMultiplayerPlugin.BossWallStartPostfix(new BulletKingWallOpenDoer());
        Check(EtgMultiplayerPlugin.Bindings == 0, "unsubscribed wall cannot bind");
        wall = new BulletKingWallOpenDoer(); wall.Subscribe(room); wall.Subscribe(Room(2));
        EtgMultiplayerPlugin.BossWallStartPostfix(wall);
        Check(EtgMultiplayerPlugin.Bindings == 0, "ambiguous room subscription rejected");
    }
    static void ClientChecks()
    {
        var p = Fresh(true); var room = Room(1); var wall = Wall(room);
        wall.NativeClear();
        Check(!Open(wall), "client native callback requires replay authority");
        p.Accept(State(p, room, 1, 0, 0)); p.Tick();
        Check(!Open(wall), "clear state without wall completion cannot open wall");
        p.Accept(State(p, room, 2, 9, 0)); p.Tick();
        Check(!Open(wall), "current combat seal holds terminal replay");
        p.Accept(State(p, room, 3, 8, 1)); p.Tick();
        Check(!Open(wall), "current enemies hold terminal replay");
        p.Accept(State(p, room, 4, 8, 0));
        p.ready = false; p.Tick(); Check(!Open(wall), "native readiness required");
        p.ready = true; p.sessionStarted = false; p.Tick(); Check(!Open(wall), "session required");
        p.sessionStarted = true; p.Tick();
        Check(Open(wall) && wall.spriteAnimator.plays == 1, "authoritative wall replays native handler");
        Check(room.unrelatedCalls == 0, "replay does not invoke room rewards or progress");
        Check(EtgMultiplayerPlugin.Scope == null, "replay restores scope");
        p.Accept(State(p, room, 5, 8, 0)); Time.unscaledTime = 5f; p.Tick();
        Check(wall.spriteAnimator.plays == 1, "duplicate snapshots do not replay animation");
        p.Reset(); p.Accept(State(p, room, 6, 8, 0)); p.Tick();
        Check(wall.spriteAnimator.plays == 1, "same-dungeon reconnect does not repeat native callback");
        p = Fresh(true); room = Room(1);
        p.Accept(State(p, room, 1, 8, 0)); p.Tick(); wall = Wall(room); p.Tick();
        Check(Open(wall), "late native Start recovers admitted terminal");

        p = Fresh(true); room = Room(1); wall = Wall(room); wall.spriteAnimator.fail = true;
        p.Accept(State(p, room, 1, 8, 0)); p.Tick();
        Check(!EtgMultiplayerPlugin.Complete(wall) && EtgMultiplayerPlugin.Scope == null, "exception keeps pending and releases scope");
        wall.spriteAnimator.fail = false; Time.unscaledTime = 0.1f; p.Tick();
        Check(wall.spriteAnimator.plays == 0, "failed native work observes backoff");
        Time.unscaledTime = 1f; p.Tick();
        Check(EtgMultiplayerPlugin.Complete(wall) && wall.spriteAnimator.plays == 1, "failed callback recovers without repeat rewards");
        p = Fresh(true); room = Room(1); wall = Wall(room);
        p.Accept(State(p, room, 2, 1, 2)); p.Accept(State(p, room, 1, 8, 0)); p.Tick();
        Check(!Open(wall), "stale clear cannot bypass newer combat");
        p.Accept(State(p, room, 3, 16, 0)); p.Tick();
        Check(!Open(wall), "unknown flags rejected");
        p.Accept(State(p, room, 0, 8, 0)); p.Tick();
        Check(!Open(wall), "zero sequence cannot authorize replay");
        var malformed = new byte[28];
        Array.Copy(State(p, room, 4, 8, 0), malformed, 20);
        malformed[6] = 2;
        Array.Copy(BitConverter.GetBytes((short)2), 0, malformed, 20, 2);
        malformed[24] = 16;
        p.Accept(malformed); p.Tick();
        Check(!Open(wall), "invalid later record cannot partially authorize a wall");
        p.Accept(State(p, room, 4, 8, 0)); GameManager.Instance.Dungeon = new Dungeon();
        // Reuse the room reference to isolate dungeon identity from the separate membership guard.
        GameManager.Instance.Dungeon.data.rooms.Add(room);
        p.Tick();
        Check(!Open(wall), "old dungeon binding cannot replay");
        p = Fresh(true); room = Room(1); wall = Wall(room);
        p.Accept(State(p, room, 1, 8, 0)); GameManager.Instance.Dungeon.data.rooms.Remove(room); p.Tick();
        Check(!Open(wall), "removed room cannot replay");
        p = Fresh(true); room = Room(1); wall = Wall(room);
        p.Accept(State(p, room, uint.MaxValue, 1, 1)); p.Accept(State(p, room, 1, 8, 0)); p.Tick();
        Check(Open(wall), "serial wrap accepts newer terminal");
        p = Fresh(true); room = Room(1); var walls = new List<BulletKingWallOpenDoer>();
        for (int i = 0; i < 5; i++) walls.Add(Wall(room));
        p.Accept(State(p, room, 1, 8, 0)); p.Tick();
        Check(walls.FindAll(Open).Count == 4, "native replay budget is four");
        p.Tick(); Check(walls.FindAll(Open).Count == 5, "budget resumes remaining wall");
        p = Fresh(true); room = Room(1);
        for (int i = 0; i < 257; i++) Wall(room);
        Check(EtgMultiplayerPlugin.Bindings == 256, "binding capacity is bounded");
    }
    public static int Main()
    {
        try { HostChecks(); ClientChecks(); Console.WriteLine("BOSS-WALL checks=" + checks + " failures=0"); return 0; }
        catch (Exception error) { Console.WriteLine(error.Message); return 1; }
    }
}
