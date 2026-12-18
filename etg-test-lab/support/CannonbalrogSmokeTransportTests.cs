using System;
using System.Linq;
using EtgMultiplayer;
using UnityEngine;

namespace UnityEngine
{
    public static class Mathf { public static int FloorToInt(float value) { return (int)Math.Floor(value); } }
}
namespace Dungeonator
{
    public class RoomHandler { }
    public class Dungeon
    {
        public DungeonData data = new DungeonData();
    }
    public class DungeonData
    {
        public RoomHandler room = new RoomHandler();
        public bool valid = true;
        public IntVector2 last;
        public bool CheckInBoundsAndValid(IntVector2 cell)
        { last = cell; return valid && cell.x >= 0 && cell.x < 100 && cell.y >= 0 && cell.y < 100; }
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 cell) { return room; }
    }
}
public struct IntVector2
{
    public int x, y;
    public IntVector2(int x, int y) { this.x = x; this.y = y; }
}
public class PlayerController { public Dungeonator.RoomHandler CurrentRoom; }
public class GameManager
{
    public static GameManager Instance;
    public bool IsLoadingLevel;
    public Dungeonator.Dungeon Dungeon = new Dungeonator.Dungeon();
    public PlayerController PrimaryPlayer = new PlayerController();
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = WireProtocol.Revision;
        public int myFloor = 7;
        public AIActor template;
        private UnityEngine.Object ResolveEnemyResourcePrefab(string guid)
        { return guid == CannonbalrogSmokeResources.Guid ? template : null; }
        public void SmokePacket(byte[] bytes) { HandleCannonbalrogSmoke(bytes); }
        public void SmokeTick() { TickCannonbalrogSmokeStreams(); }
        public void SmokeClear() { ClearCannonbalrogSmokeStreams(); }
        // Test-only projection: do not publish the replay, stream map, or mutable
        // records through the production boundary merely for fixture access.
        private static T SmokeField<T>(object owner, string name)
        {
            return (T)owner.GetType().GetField(name, System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public).GetValue(owner);
        }
        private object SmokeState { get { return SmokeField<object>(cannonbalrogSmokeTransport, "cannonbalrogSmokeTransportState"); } }
        private System.Collections.IDictionary SmokeStreamMap
        { get { return SmokeField<System.Collections.IDictionary>(SmokeState, "cannonbalrogSmokeStreams"); } }
        public int SmokeStreams { get { return SmokeStreamMap.Count; } }
        public CannonbalrogSmokeReplay SmokeReplay { get { return SmokeField<CannonbalrogSmokeReplay>(SmokeState, "cannonbalrogSmokeReplay"); } }
        public int SmokeErrors { get { return SmokeField<int>(SmokeState, "cannonbalrogSmokeStreamErrors"); } }
        public float SmokeClock { get { return SmokeField<float>(SmokeState, "cannonbalrogSmokeClientClock"); } }
        public void SmokePosition(int id, Vector3 position) { enemyStates[id].net = position; }
        public CannonbalrogSmokeVisual SmokeView(ushort id)
        {
            object stream = SmokeStreamMap[id];
            return stream == null ? null : SmokeField<CannonbalrogSmokeVisual>(stream, "View");
        }
        public bool SmokeClosed(ushort id)
        {
            object stream = SmokeStreamMap[id];
            return stream != null && SmokeField<bool>(stream, "Closed");
        }
        public bool SmokeReleased(ushort id)
        {
            object stream = SmokeStreamMap[id];
            return stream != null && SmokeField<bool>(stream, "Closed")
                && ReferenceEquals(SmokeField<object>(stream, "Actor"), null)
                && ReferenceEquals(SmokeField<object>(stream, "World"), null)
                && ReferenceEquals(SmokeField<object>(stream, "Room"), null)
                && SmokeField<CannonbalrogSmokeVisual>(stream, "View") == null;
        }
    }
}
public static partial class CannonbalrogSmokeTests
{
    static EtgMultiplayerPlugin SmokeClient(Fixture f, ushort id)
    {
        Time.unscaledTime = 1;
        GameManager.Instance = new GameManager();
        GameManager.Instance.PrimaryPlayer.CurrentRoom = GameManager.Instance.Dungeon.data.room;
        var client = new EtgMultiplayerPlugin { IsClient = true, template = f.actor };
        client.Enroll(id, f.actor, client.myFloor);
        return client;
    }
    static void SmokeDeliver(EtgMultiplayerPlugin client, CannonbalrogSmokeCodec.Frame frame)
    {
        var prepared = SmokePrepare(frame);
        if (prepared == null) return;
        for (int chunk = prepared.Chunks - 1; chunk >= 0; chunk--)
            client.SmokePacket(prepared.Packet(chunk, SmokeRevision));
    }
    static int SmokeUploads(EtgMultiplayerPlugin client, ushort id)
    {
        var view = client.SmokeView(id);
        return view == null ? -1 : ViewField<ParticleSystem[]>(view, "systems").Sum(x => x.sets);
    }
    static void SmokeTransportCases()
    {
        var f = new Fixture(); var client = SmokeClient(f, 12);
        var prepared = SmokePrepare(SmokeFrame(12, 1, 100));
        int clones = UnityEngine.Object.cloneCalls;
        client.SmokePacket(prepared.Packet(0, SmokeRevision)); client.SmokeTick();
        Check(prepared.Chunks > 1 && client.SmokeView(12) == null
            && client.SmokeReplay.PendingCount == 1 && UnityEngine.Object.cloneCalls == clones,
            "transport partial frame never creates view");
        for (int i = prepared.Chunks - 1; i > 0; i--) client.SmokePacket(prepared.Packet(i, SmokeRevision));
        client.SmokeTick();
        Check(client.SmokeView(12) != null && LiveViews() == 1, "transport complete reverse fragments display");
        var view = client.SmokeView(12);
        var drawn = view == null ? new ParticleSystem[0] : ViewField<ParticleSystem[]>(view, "systems");
        Check(drawn.Length == 3 && drawn.All(x => x.live.Length == 100 && x.plays == 0 && x.simulations == 0),
            "transport uses pure visual with all systems");
        int uploads = SmokeUploads(client, 12);
        SmokeDeliver(client, SmokeFrame(12, 1, 100)); client.SmokeTick(); client.SmokeTick();
        Check(SmokeUploads(client, 12) == uploads, "transport once per completed sequence");
        var next = SmokePrepare(SmokeFrame(12, 2, 100));
        Time.unscaledTime = 1.1f; client.SmokePacket(next.Packet(0, SmokeRevision)); client.SmokeTick();
        Check(ReferenceEquals(view, client.SmokeView(12)) && SmokeUploads(client, 12) == uploads,
            "transport pending preserves prior view");
        Time.unscaledTime = 1.36f; client.SmokeTick();
        Check(client.SmokeView(12) == null && LiveViews() == 0 && !client.SmokeClosed(12),
            "transport stale releases visual not owner");
        SmokeDeliver(client, SmokeFrame(12, 1, 100)); client.SmokeTick();
        Check(client.SmokeView(12) == null, "transport stale duplicate cannot resurrect");
        SmokeDeliver(client, SmokeFrame(12, 3, 1)); client.SmokeTick();
        Check(client.SmokeView(12) != null && !ReferenceEquals(view, client.SmokeView(12)),
            "transport newer resumes stale owner");
        SmokeDeliver(client, new CannonbalrogSmokeCodec.Frame { EnemyId = 12, Sequence = 4, Ended = true });
        Check(client.SmokeClosed(12) && client.SmokeView(12) == null, "transport end immediate cleanup");
        SmokeDeliver(client, SmokeFrame(12, 5, 1)); client.SmokeTick();
        Check(client.SmokeView(12) == null && client.SmokeReleased(12), "transport end cannot resurrect");
        client.SmokeClear();
        Check(client.SmokeStreams == 0 && client.SmokeReplay.Count == 0
            && client.SmokeReplay.RetainedBytes == CannonbalrogSmokeReplay.DecoderBytes,
            "transport clear releases replay and streams");
        Time.unscaledTime = .5f; SmokeDeliver(client, SmokeFrame(12, 1, 1)); client.SmokeTick();
        Check(client.SmokeView(12) != null, "transport clear resets clock and sequence");
        client.SmokeClear();

        // Every invalidation is checked both before allocation and after binding.
        for (int condition = 0; condition < 14; condition++)
        {
            f = new Fixture(); client = SmokeClient(f, 7);
            SmokeChange(client, f, condition);
            SmokeDeliver(client, SmokeFrame(7, 1, 1));
            if (condition < 6)
                Check(client.SmokeStreams == 0, "transport early admission " + condition);
            client.SmokeTick();
            Check(client.SmokeView(7) == null && client.SmokeErrors == 0, "transport admission " + condition);
            client.SmokeClear();
            f = new Fixture(); client = SmokeClient(f, 7);
            SmokeDeliver(client, SmokeFrame(7, 1, 1)); client.SmokeTick();
            Check(client.SmokeView(7) != null, "transport invalidation fixture " + condition);
            SmokeChange(client, f, condition); client.SmokeTick();
            Check(client.SmokeView(7) == null && LiveViews() == 0, "transport invalidation " + condition);
            client.SmokeClear();
        }
        for (int condition = 0; condition < 5; condition++)
        {
            f = new Fixture(); client = SmokeClient(f, 9);
            SmokeDeliver(client, SmokeFrame(9, 1, 1)); client.SmokeTick();
            if (condition == 0) client.Remove(9);
            if (condition == 1) client.Enroll(9, new Fixture().actor, client.myFloor);
            if (condition == 2) { UnityEngine.Object.DestroyImmediate(f.actor); client.Enroll(9, new Fixture().actor, client.myFloor); }
            if (condition == 3) GameManager.Instance.PrimaryPlayer.CurrentRoom = new Dungeonator.RoomHandler();
            if (condition == 4) client.SmokePosition(9, new Vector3(1000, 0, 0));
            client.SmokeTick();
            Check(client.SmokeClosed(9) && client.SmokeReleased(9), "transport bound identity closes " + condition);
            client.Enroll(9, f.actor, client.myFloor);
            GameManager.Instance.PrimaryPlayer.CurrentRoom = GameManager.Instance.Dungeon.data.room;
            SmokeDeliver(client, SmokeFrame(9, 2, 1)); client.SmokeTick();
            Check(client.SmokeView(9) == null, "transport bound identity late rejection " + condition);
            client.SmokeClear();
        }

        f = new Fixture(); client = SmokeClient(f, 5); client.Remove(5);
        SmokeDeliver(client, SmokeFrame(5, 1, 1)); client.SmokeTick();
        Check(client.SmokeView(5) == null && !client.SmokeClosed(5), "transport awaits missing descriptor");
        client.Enroll(5, f.actor, client.myFloor); client.SmokePosition(5, new Vector3(12.75f, 3.8f, 0));
        client.template = null; client.SmokeTick();
        Check(client.SmokeView(5) == null && !client.SmokeClosed(5), "transport awaits missing template");
        client.template = f.actor; client.SmokeTick();
        Check(client.SmokeView(5) != null && GameManager.Instance.Dungeon.data.last.x == 12
            && GameManager.Instance.Dungeon.data.last.y == 3, "transport uses authoritative room coordinates");
        client.ready = false; client.SmokeTick();
        Check(client.SmokeView(5) == null && !client.SmokeClosed(5), "transport transient readiness hides only");
        client.ready = true; client.SmokeTick();
        Check(client.SmokeView(5) != null, "transport readiness resumes fresh frame");
        client.SmokeClear();

        f = new Fixture(); client = SmokeClient(f, 6);
        var room = GameManager.Instance.PrimaryPlayer.CurrentRoom;
        GameManager.Instance.PrimaryPlayer.CurrentRoom = new Dungeonator.RoomHandler();
        SmokeDeliver(client, SmokeFrame(6, 1, 1)); client.SmokeTick();
        Check(client.SmokeView(6) == null && !client.SmokeClosed(6), "transport never displays other room");
        GameManager.Instance.PrimaryPlayer.CurrentRoom = room; client.SmokeTick();
        Check(client.SmokeView(6) != null, "transport unbound current room can admit");
        Time.unscaledTime = 1.36f; client.SmokeTick();
        client.Enroll(6, new Fixture().actor, client.myFloor); client.SmokeTick();
        SmokeDeliver(client, SmokeFrame(6, 2, 1)); client.SmokeTick();
        Check(client.SmokeClosed(6) && client.SmokeView(6) == null, "transport replacement during stale closes");
        client.SmokeClear();

        f = new Fixture(); client = SmokeClient(f, 1);
        prepared = SmokePrepare(SmokeFrame(1, 1, 100));
        client.SmokePacket(prepared.Packet(0, SmokeRevision));
        GameManager.Instance.Dungeon = new Dungeonator.Dungeon();
        GameManager.Instance.PrimaryPlayer.CurrentRoom = GameManager.Instance.Dungeon.data.room;
        for (int i = 1; i < prepared.Chunks; i++) client.SmokePacket(prepared.Packet(i, SmokeRevision));
        client.SmokeTick();
        Check(client.SmokeClosed(1) && client.SmokeView(1) == null && client.SmokeReplay.PendingCount == 0,
            "transport binds world before partial assembly");
        client.SmokeClear();

        f = new Fixture(); client = SmokeClient(f, 1);
        prepared = SmokePrepare(SmokeFrame(1, 1, 100));
        client.SmokePacket(prepared.Packet(0, SmokeRevision));
        client.myFloor++; client.Enroll(1, f.actor, client.myFloor);
        for (int i = 1; i < prepared.Chunks; i++) client.SmokePacket(prepared.Packet(i, SmokeRevision));
        client.SmokeTick();
        Check(client.SmokeClosed(1) && client.SmokeView(1) == null && client.SmokeReplay.PendingCount == 0,
            "transport binds floor before partial assembly");
        client.SmokeClear();

        for (int condition = 0; condition < 5; condition++)
        {
            f = new Fixture(); client = SmokeClient(f, 2);
            SmokeDeliver(client, SmokeFrame(2, 1, 1)); client.SmokeTick();
            uploads = SmokeUploads(client, 2);
            Time.unscaledTime = new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, -1, .9f }[condition];
            SmokeDeliver(client, SmokeFrame(2, 2, 1)); client.SmokeTick();
            Check(SmokeUploads(client, 2) == uploads && SmokeHas(client.SmokeReplay, 2, 1)
                && client.SmokeClock == 1,
                "transport invalid clock " + condition);
            client.SmokeClear();
        }
        f = new Fixture(); client = SmokeClient(f, 0);
        client.SmokePacket(null); client.SmokePacket(new byte[100]);
        Check(client.SmokeStreams == 0 && client.SmokeReplay.Count == 0, "transport malformed no allocation");
        for (ushort id = 0; id < 33; id++)
        {
            client.Remove(id);
            SmokeDeliver(client, new CannonbalrogSmokeCodec.Frame { EnemyId = id, Sequence = 1, Ended = true });
        }
        Check(client.SmokeStreams == 32 && client.SmokeReplay.Count == 32
            && LiveViews() == 0, "transport bounded closed owners");
        client.SmokeClear();
        for (ushort id = 0; id < 10; id++)
        {
            client.Enroll(id, f.actor, client.myFloor);
            client.template = new Fixture().actor;
            client.template.EnemyGuid = "wrong";
            SmokeDeliver(client, SmokeFrame(id, 1, 1)); client.SmokeTick();
        }
        Check(client.SmokeErrors == 10 && client.logged == 8 && LiveViews() == 0,
            "transport failed resources close and bounded log");
        client.SmokeClear();
        Check(client.SmokeErrors == 0, "transport clear resets errors");

        f = new Fixture(); client = SmokeClient(f, 3);
        int before = UnityEngine.Object.cloneCalls;
        UnityEngine.Object.failCloneAt = before + 2;
        SmokeDeliver(client, SmokeFrame(3, 1, 1)); client.SmokeTick();
        Check(client.SmokeClosed(3) && LiveViews() == 0 && client.SmokeErrors == 1,
            "transport partial construction failure cleanup");
        UnityEngine.Object.failCloneAt = 0; client.SmokeClear();
        Check(f.actor != null && f.main != null && f.systems.All(x => x.sets == 0 && x.plays == 0),
            "transport source remains untouched");
    }
    static void SmokeChange(EtgMultiplayerPlugin client, Fixture f, int condition)
    {
        if (condition == 0) client.IsClient = false;
        if (condition == 1) client.sessionStarted = false;
        if (condition == 2) client.ready = false;
        if (condition == 3) GameManager.Instance.IsLoadingLevel = true;
        if (condition == 4) GameManager.Instance = null;
        if (condition == 5) GameManager.Instance.Dungeon.data = null;
        if (condition == 6) client.tombstones.Add(7);
        if (condition == 7) f.actor.EnemyGuid = "wrong";
        if (condition == 8) client.Enroll(7, f.actor, client.myFloor + 1);
        if (condition == 9) client.NullState(7);
        if (condition == 10) UnityEngine.Object.DestroyImmediate(f.actor);
        if (condition == 11) GameManager.Instance.PrimaryPlayer = null;
        if (condition == 12) GameManager.Instance.Dungeon.data.valid = false;
        if (condition == 13) client.SmokePosition(7, new Vector3(float.NaN, 0, 0));
    }
}
