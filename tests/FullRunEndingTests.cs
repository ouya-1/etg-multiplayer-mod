using System;
using System.Collections.Generic;

// Native entrance selection is extracted unchanged; only engine objects are substituted.
public enum VectorConversions { Floor }
public struct IntVector2 { public int x, y; public IntVector2(int x, int y) { this.x = x; this.y = y; } }
public struct Vector2
{
    public float x, y;
    public Vector2(float x, float y) { this.x = x; this.y = y; }
    public static Vector2 zero { get { return new Vector2(); } }
    public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }
    public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
    public float sqrMagnitude { get { return x * x + y * y; } }
    public Vector2 normalized { get { float m = (float)Math.Sqrt(sqrMagnitude); return m == 0 ? zero : new Vector2(x / m, y / m); } }
    public IntVector2 ToIntVector2(VectorConversions conversion)
    { return new IntVector2((int)Math.Floor(x), (int)Math.Floor(y)); }
}
public sealed class GameObject { public bool activeInHierarchy = true; }
public sealed class PlayerController
{
    public Vector2 CenterPosition, forcedInput;
    public bool IsInputOverridden, IsDodgeRolling, usingForcedInput;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
}
public sealed class RoomHandler { }
public sealed class DungeonData
{
    public bool InBounds = true;
    public RoomHandler Room;
    public int Queries;
    public bool CheckInBoundsAndValid(int x, int y) { return InBounds; }
    public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 cell) { Queries++; return Room; }
}
public sealed class Dungeon { public DungeonData data = new DungeonData(); }
public sealed class GameManager
{
    public static readonly GameManager Instance = new GameManager();
    public Dungeon Dungeon = new Dungeon();
}
public sealed class WarpPointHandler
{
    public bool enabled = true, OnlyReceiver, DISABLED_TEMPORARILY;
    public Func<PlayerController, float> OnPreWarp, OnWarping, OnWarpDone;
}
public sealed class PixelCollider { public bool Enabled = true, IsTrigger = true; public Vector2 UnitCenter; }
public sealed class SpeculativeRigidbody
{
    public bool enabled = true, CollideWithOthers = true;
    public GameObject gameObject = new GameObject();
    public Vector2 UnitCenter = new Vector2(14.5f, 27.5f);
    public PixelCollider PrimaryPixelCollider = new PixelCollider();
    public List<PixelCollider> PixelColliders = new List<PixelCollider> { new PixelCollider() };
}
public sealed class BulletVeilController
{
    public bool enabled = true;
    public GameObject gameObject = new GameObject();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public WarpPointHandler Warp = new WarpPointHandler();
    public T GetComponent<T>() where T : class { return Warp as T; }
}
public partial class RealPlayProbe
{
    private static int checks, failures;
    private PlayerController combatPlayer;
    private static void Check(bool result, string name)
    {
        if (!result) { Console.WriteLine("FAIL " + name); failures++; }
        checks++;
    }
    private static float ForbiddenCallback(PlayerController player)
    { throw new Exception("Entrance inspection invoked a native callback"); }
    private static BulletVeilController Ready()
    {
        BulletVeilController veil = new BulletVeilController();
        veil.Warp.OnPreWarp = ForbiddenCallback;
        veil.Warp.OnWarping = ForbiddenCallback;
        veil.Warp.OnWarpDone = ForbiddenCallback;
        return veil;
    }
    public static int Main()
    {
        RoomHandler room = new RoomHandler();
        DungeonData data = GameManager.Instance.Dungeon.data;
        data.Room = room;
        BulletVeilController ready = Ready();
        Check(FullRunEndingTrigger(ready, room) == ready.specRigidbody.PixelColliders[0], "ready native veil trigger");
        Check(SelectFullRunEndingVeil(new[] { ready }, room) == ready, "select native veil without invoking warp");
        Check(SelectFullRunEndingVeil(new BulletVeilController[0], room) == null, "missing veil rejected");
        Check(SelectFullRunEndingVeil(new[] { ready, Ready() }, room) == null, "ambiguous veil rejected");
        Check(FullRunEndingTrigger(null, room) == null && FullRunEndingTrigger(ready, null) == null, "missing entrance or room rejected");
        Check(FullRunEndingTrigger(ready, new RoomHandler()) == null, "other room veil rejected");
        data.InBounds = false; int queries = data.Queries;
        Check(FullRunEndingTrigger(ready, room) == null && data.Queries == queries, "outside map cannot select nearest room");
        data.InBounds = true;
        Action<BulletVeilController>[] invalid = {
            v => v.enabled = false,
            v => v.gameObject.activeInHierarchy = false,
            v => v.Warp = null,
            v => v.Warp.enabled = false,
            v => v.Warp.OnlyReceiver = true,
            v => v.Warp.DISABLED_TEMPORARILY = true,
            v => v.Warp.OnPreWarp = null,
            v => v.Warp.OnWarping = null,
            v => v.Warp.OnWarpDone = null,
            v => v.specRigidbody = null,
            v => v.specRigidbody.enabled = false,
            v => v.specRigidbody.gameObject.activeInHierarchy = false,
            v => v.specRigidbody.CollideWithOthers = false,
            v => v.specRigidbody.PixelColliders = null,
            v => v.specRigidbody.PixelColliders.Clear(),
            v => v.specRigidbody.PixelColliders[0] = null,
            v => v.specRigidbody.PixelColliders[0].Enabled = false,
            v => v.specRigidbody.PixelColliders[0].IsTrigger = false
        };
        for (int i = 0; i < invalid.Length; i++)
        {
            BulletVeilController bad = Ready(); invalid[i](bad);
            Check(FullRunEndingTrigger(bad, room) == null, "unready veil rejected " + i);
            Check(SelectFullRunEndingVeil(new[] { bad, ready }, room) == ready, "unready candidate cannot hide valid veil " + i);
        }
        ready.specRigidbody.PixelColliders.Insert(0, new PixelCollider { IsTrigger = false });
        Check(FullRunEndingTrigger(ready, room) == ready.specRigidbody.PixelColliders[1], "non-trigger primary collider skipped");
        RealPlayProbe probe = new RealPlayProbe();
        PlayerController player = probe.combatPlayer = new PlayerController();
        player.CenterPosition = new Vector2(253.3f, 354.4f);
        player.specRigidbody.PrimaryPixelCollider.UnitCenter = new Vector2(253.3f, 354.1f);
        PixelCollider entrance = new PixelCollider { UnitCenter = new Vector2(253f, 354.6f) };
        Vector2 goal = FullRunEndingGoal(player, entrance);
        Check(Math.Abs(goal.x - 253f) < 0.001f && Math.Abs(goal.y - 354.9f) < 0.001f,
            "entrance target compensates player primary center offset");
        probe.DriveFullRunEndingEntry(entrance);
        Check(player.usingForcedInput && player.forcedInput.x < -0.1f && player.forcedInput.y > 0.1f,
            "last leg continues inside old waypoint radius");
        Check(player.CenterPosition.x == 253.3f && player.specRigidbody.PrimaryPixelCollider.UnitCenter.y == 354.1f,
            "last leg never teleports or edits collider");
        foreach (bool rolling in new[] { false, true })
        {
            player.forcedInput = new Vector2(0.25f, 0.5f); player.usingForcedInput = false;
            player.IsInputOverridden = !rolling; player.IsDodgeRolling = rolling;
            probe.DriveFullRunEndingEntry(entrance);
            Check(!player.usingForcedInput && player.forcedInput.x == 0.25f,
                rolling ? "native rolling not overwritten" : "native entrance override not overwritten");
        }
        player.IsInputOverridden = player.IsDodgeRolling = false;
        player.specRigidbody.PrimaryPixelCollider.UnitCenter = new Vector2(250f, 350f);
        probe.DriveFullRunEndingEntry(entrance);
        Check(!player.usingForcedInput && player.forcedInput.x == 0.25f, "far entrance keeps navigation");
        player.specRigidbody.PrimaryPixelCollider.UnitCenter = entrance.UnitCenter;
        probe.DriveFullRunEndingEntry(entrance);
        Check(player.usingForcedInput && player.forcedInput.sqrMagnitude == 0, "centered collider stops input without declaring victory");
        player.specRigidbody.PrimaryPixelCollider = null;
        bool rejected = false;
        try { FullRunEndingGoal(player, entrance); }
        catch (InvalidOperationException) { rejected = true; }
        Check(rejected, "missing primary collider rejected");
        Console.WriteLine("FULLRUN_ENDING checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
