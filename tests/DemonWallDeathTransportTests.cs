using System;
using System.Linq;
using EtgMultiplayer;
using UnityEngine;
using U = UnityEngine.Object;

namespace UnityEngine
{
    public struct Vector2 { public float x, y; public static Vector2 zero { get { return new Vector2(); } } }
    public static class Mathf {
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
        public static float Max(float a, float b) { return Math.Max(a,b); }
    }
}
public struct IntVector2 { public int x,y; public IntVector2(int x,int y) { this.x=x; this.y=y; } }
namespace Dungeonator
{
    public class RoomHandler { }
    public class DungeonData {
        public RoomHandler room = new RoomHandler();
        public bool valid = true;
        public IntVector2 queried;
        public bool CheckInBoundsAndValid(IntVector2 cell) { queried = cell; return valid; }
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 cell) { return room; }
    }
}
public class PlayerController : U { public Dungeonator.RoomHandler CurrentRoom; }
public class SpeculativeRigidbody : Component {
    public Vector2 Velocity = new Vector2 { x=1, y=2 };
    public bool enabled = true, CollideWithOthers = true, CollideWithTileMap = true;
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public void WallReceive(byte[] packet, float now) { Time.unscaledTime = now; HandleDemonWallDeath(packet); }
        public void WallTick(float now) { Time.unscaledTime = now; TickDemonWallDeathStreams(); }
        public bool WallTerminal(int id, float now) {
            Time.unscaledTime = now;
            EnemyState state; enemyStates.TryGetValue(id, out state);
            tombstones.Add(id);
            bool result = TryRetainDemonWallDeath(id, state);
            enemyStates.Remove(id);
            return result;
        }
        public void WallClear() { ClearDemonWallDeathStreams(); }
        public void WallPosition(int id, Vector3 net) { enemyStates[id].net = net; }
        public int WallCount { get { return demonWallDeathStreams.Count; } }
        public int WallErrors { get { return demonWallDeathErrors; } }
        public float WallClock { get { return demonWallDeathClock; } }
        public bool WallClosed(ushort id) {
            DemonWallDeathStream s; return demonWallDeathStreams.TryGetValue(id, out s) && s.Closed;
        }
        public bool WallReleased(ushort id) {
            DemonWallDeathStream s;
            return demonWallDeathStreams.TryGetValue(id, out s) && s.Closed && s.Resources == null
                && s.View == null && object.ReferenceEquals(s.Actor,null) && s.Room == null;
        }
    }
}
public static partial class DemonWallDeathTests
{
    private static EtgMultiplayerPlugin WallClient()
    {
        var h = Host(); h.IsClient = true; h.hosting = false;
        h.testPrefab = new Fixture().actor;
        GameManager.Instance.PrimaryPlayer = new PlayerController { CurrentRoom = GameManager.Instance.Dungeon.data.room };
        return h;
    }
    private static byte[] WallViewPacket(ushort id, uint sequence, bool end = false)
    {
        var f = WallFrame(id, sequence);
        for (int i=0; i<6; i++) {
            f.Parts[i].MaterialKey = 1; f.Parts[i].SpriteId = i + 10;
            f.Parts[i].SortingOrder = i; f.Parts[i].Visible = true;
        }
        f.Parts[6] = new DemonWallDeathWire.Part();
        if (end) { f.Ended = true; f.Parts = null; }
        return DemonWallDeathWire.Encode(f, WireProtocol.Revision);
    }
    private static Fixture WallEnroll(EtgMultiplayerPlugin h, int id = 0)
    { var f = new Fixture(); h.Enroll(id, f.actor); return f; }

    private static void WallTransportCases()
    {
        var h = WallClient(); var f = WallEnroll(h); var body = f.root.Add<SpeculativeRigidbody>();
        h.WallReceive(WallViewPacket(0,1),1); h.WallTick(1);
        Check(h.WallCount == 1 && !h.WallClosed(0) && WallViews().Length == 0 && f.actor != null && body.enabled,
            "transport frame cannot kill alive replica");
        h.WallPosition(0, new Vector3(3.75f,5.5f,0));
        Check(h.WallTerminal(0,1.1f), "transport exact wall consumed");
        Check(f.root == null && !body.enabled && !body.CollideWithOthers && !body.CollideWithTileMap
            && body.Velocity.x == 0 && body.Velocity.y == 0 && f.sprites.All(s => !s.rendererEnabled()),
            "transport synchronous collision and render disposal");
        Check(GameManager.Instance.Dungeon.data.queried.x == 3 && GameManager.Instance.Dungeon.data.queried.y == 5,
            "transport authoritative room position");
        h.WallTick(1.1f);
        Check(WallViews().Length == 6 && !h.WallClosed(0) && h.WallErrors == 0, "transport packet before terminal");
        var views = WallViews();
        h.WallReceive(WallViewPacket(0,1),1.2f); h.WallTick(1.2f);
        Check(views.SequenceEqual(WallViews()), "transport duplicate does not reallocate");
        h.WallReceive(WallViewPacket(0,1),1.36f); h.WallTick(1.36f);
        Check(WallViews().Length == 0 && !h.WallClosed(0), "transport duplicate cannot renew lease");
        h.WallReceive(WallViewPacket(0,2),1.4f); h.WallTick(1.4f);
        Check(WallViews().Length == 6, "transport newer resumes stale corpse");
        h.WallReceive(WallViewPacket(0,3),500); h.WallTick(500);
        Check(WallViews().Length == 6 && !h.WallClosed(0), "transport no artificial corpse deadline");
        h.WallReceive(WallViewPacket(0,4,true),500.1f); h.WallTick(500.1f);
        Check(WallViews().Length == 0 && h.WallReleased(0), "transport explicit end releases");
        h.WallReceive(WallViewPacket(0,5),500.2f); h.WallTick(500.2f);
        Check(WallViews().Length == 0 && h.WallClosed(0), "transport end never reopens");
        h.WallClear();

        h = WallClient(); f = WallEnroll(h);
        Check(h.WallTerminal(0,1), "transport terminal without packet consumed");
        h.WallTick(1); Check(WallViews().Length == 0, "transport terminal waits for frame");
        h.WallReceive(WallViewPacket(0,1),1.1f); h.WallTick(1.1f);
        Check(WallViews().Length == 6, "transport terminal before packet");
        h.ready = false; h.WallTick(1.15f);
        Check(WallViews().Length == 0 && !h.WallClosed(0), "transport readiness hides without retirement");
        h.ready = true; h.WallTick(1.2f);
        Check(WallViews().Length == 6, "transport readiness recovers fresh frame");
        h.WallClear(); Check(WallViews().Length == 0 && h.WallCount == 0 && h.WallClock == 0, "transport clear resets");

        Action<EtgMultiplayerPlugin>[] blocked = {
            x => x.IsClient = false, x => x.sessionStarted = false, x => x.sessionEpoch = 0,
            x => x.wireSessionId = Guid.Empty, x => GameManager.Instance = null,
            x => GameManager.Instance.IsLoadingLevel = true, x => GameManager.Instance.Dungeon = null,
            x => x.ready = false
        };
        for (int i=0; i<blocked.Length; i++) {
            h = WallClient(); blocked[i](h); h.WallReceive(WallViewPacket(0,1),1);
            Check(h.WallCount == 0 && h.WallErrors == 0, "transport ingress admission " + i); h.WallClear();
        }
        h = WallClient();
        h.WallReceive(new byte[0],1);
        Check(h.WallCount == 0 && h.WallClock == 0, "transport malformed before allocation"); h.WallClear();
        float[] badClocks = { float.NaN, float.PositiveInfinity, float.NegativeInfinity, -1, .5f };
        for (int i=0; i<badClocks.Length; i++) {
            h = WallClient(); h.WallReceive(WallViewPacket(0,1),1);
            h.WallReceive(WallViewPacket(1,1),badClocks[i]);
            Check(h.WallCount == 1 && h.WallClock == 1, "transport invalid clock " + i); h.WallClear();
        }
        Action<EtgMultiplayerPlugin>[] changes = {
            x => GameManager.Instance.Dungeon = new Dungeonator.Dungeon(),
            x => x.myFloor++, x => x.sessionEpoch++, x => x.wireSessionId = Guid.NewGuid(),
            x => x.IsClient = false, x => x.sessionStarted = false,
            x => GameManager.Instance.IsLoadingLevel = true, x => GameManager.Instance = null
        };
        for (int i=0; i<changes.Length; i++) {
            h = WallClient(); WallEnroll(h); h.WallTerminal(0,1);
            h.WallReceive(WallViewPacket(0,1),1); h.WallTick(1); changes[i](h); h.WallTick(1.1f);
            Check(WallViews().Length == 0 && h.WallCount == 0, "transport scope cleanup " + i); h.WallClear();
        }
        Action<EtgMultiplayerPlugin>[] badTerminal = {
            x => x.myFloor = 2,
            x => GameManager.Instance.Dungeon.data = null,
            x => GameManager.Instance.Dungeon.data.valid = false,
            x => GameManager.Instance.Dungeon.data.room = null,
            x => GameManager.Instance.PrimaryPlayer = null,
            x => GameManager.Instance.PrimaryPlayer.CurrentRoom = new Dungeonator.RoomHandler(),
            x => x.WallPosition(0,new Vector3(float.NaN,1,0)),
            x => x.WallPosition(0,new Vector3(1,float.PositiveInfinity,0))
        };
        for (int i=0; i<badTerminal.Length; i++) {
            h = WallClient(); f = WallEnroll(h); badTerminal[i](h);
            bool consumed = h.WallTerminal(0,1); h.WallReceive(WallViewPacket(0,1),1.1f); h.WallTick(1.1f);
            Check(consumed && f.root == null && h.WallClosed(0) && WallViews().Length == 0 && h.WallErrors == 0,
                "transport terminal admission " + i); h.WallClear();
        }
        h = WallClient(); f = WallEnroll(h); f.actor.EnemyGuid = "other";
        Check(!h.WallTerminal(0,1) && f.root != null, "transport other boss untouched"); h.WallClear();
        h = WallClient(); f = WallEnroll(h); h.IsClient = false;
        Check(!h.WallTerminal(0,1) && f.root != null, "transport host terminal untouched"); h.WallClear();
        h = WallClient(); f = WallEnroll(h); h.sessionStarted = false;
        Check(h.WallTerminal(0,1) && f.root == null && h.WallCount == 0, "transport failed scope never native fallback");
        h.WallClear();
        h = WallClient(); WallEnroll(h); h.WallTerminal(0,1);
        h.WallReceive(WallViewPacket(0,1),1); h.WallTick(1);
        GameManager.Instance.PrimaryPlayer.CurrentRoom = new Dungeonator.RoomHandler(); h.WallTick(1.1f);
        Check(h.WallReleased(0) && WallViews().Length == 0, "transport room exit retires"); h.WallClear();
        h = WallClient(); WallEnroll(h); h.WallTerminal(0,1);
        h.WallReceive(WallViewPacket(0,1),1); h.WallTick(1); WallEnroll(h); h.WallTick(1.1f);
        Check(h.WallReleased(0) && WallViews().Length == 0, "transport actor replacement retires"); h.WallClear();
        h = WallClient(); h.tombstones.Add(0); h.WallReceive(WallViewPacket(0,1),1);
        Check(h.WallClosed(0) && WallViews().Length == 0, "transport unproven tombstone rejected"); h.WallClear();
        h = WallClient(); f = WallEnroll(h); f.actor.EnemyGuid = "other"; h.WallReceive(WallViewPacket(0,1),1);
        Check(h.WallClosed(0) && h.WallErrors == 0, "transport wrong descriptor rejected"); h.WallClear();
        h = WallClient(); WallEnroll(h); h.Enroll(0,new Fixture().actor,2); h.WallReceive(WallViewPacket(0,1),1);
        Check(h.WallClosed(0) && h.WallErrors == 0, "transport wrong descriptor floor rejected"); h.WallClear();

        h = WallClient(); var prefab = h.testPrefab; h.testPrefab = null; WallEnroll(h); h.WallTerminal(0,1);
        h.WallReceive(WallViewPacket(0,1),1); h.WallTick(1);
        Check(WallViews().Length == 0 && !h.WallClosed(0), "transport missing template waits");
        h.testPrefab = prefab; h.WallTick(1.1f);
        Check(WallViews().Length == 6, "transport late template resumes"); h.WallClear();
        h = WallClient(); WallEnroll(h); h.WallReceive(WallViewPacket(0,1,true),1); h.WallTerminal(0,1.1f);
        h.WallReceive(WallViewPacket(0,2),1.2f); h.WallTick(1.2f);
        Check(h.WallReleased(0) && WallViews().Length == 0, "transport end before terminal"); h.WallClear();
        h = WallClient();
        for (ushort i=0; i<33; i++) h.WallReceive(WallViewPacket(i,1),1);
        f = WallEnroll(h,33);
        Check(h.WallCount == 32 && h.WallTerminal(33,1) && f.root == null && h.WallCount == 32,
            "transport capacity still consumes terminal"); h.WallClear();
        h = WallClient(); h.testPrefab.EnemyGuid = "bad";
        for (ushort i=0; i<10; i++) { WallEnroll(h,i); h.WallTerminal(i,1); h.WallReceive(WallViewPacket(i,1),1); }
        h.WallTick(1);
        Check(h.WallErrors == 10 && h.messages.Count == 8 && WallViews().Length == 0, "transport errors bounded");
        h.WallClear();
        h = WallClient(); WallEnroll(h); h.WallTerminal(0,1); h.WallReceive(WallViewPacket(0,1),1);
        tk2dBaseSprite.failSprite = 12; h.WallTick(1); tk2dBaseSprite.failSprite = -1;
        Check(h.WallReleased(0) && h.WallErrors == 1 && WallViews().Length == 0, "transport upload failure cleans");
        h.WallClear();
        h = WallClient(); h.WallReceive(WallViewPacket(0,1),1); h.WallTick(1);
        Check(!h.WallClosed(0) && WallViews().Length == 0, "transport missing descriptor waits");
        WallEnroll(h); h.WallTerminal(0,1.1f); h.WallTick(1.1f);
        Check(WallViews().Length == 6, "transport late descriptor resumes"); h.WallClear();
        foreach (int id in new[] { -1, 65536 }) {
            h = WallClient(); f = WallEnroll(h,id);
            Check(h.WallTerminal(id,1) && f.root == null && h.WallCount == 0,
                "transport invalid terminal id consumed " + id); h.WallClear();
        }
        h = WallClient(); WallEnroll(h); h.WallTerminal(0,1); h.WallReceive(WallViewPacket(0,1),1);
        h.WallTick(1); GameManager.Instance.Dungeon.data = null; h.WallTick(1.1f);
        // Room identity is already bound; native corpse display needs no live tile data.
        Check(WallViews().Length == 6 && !h.WallClosed(0), "transport retained corpse independent of tile lookup");
        h.WallClear();
    }
}
public static class WallTestSpriteExtensions
{
    public static bool rendererEnabled(this tk2dSprite sprite)
    { return sprite.gameObject.components.OfType<Renderer>().Any(r => r.enabled); }
}
