using System;

public enum PlayerInputState { AllInput, NoInput }
public enum VectorConversions { Floor }
public sealed class HealthHaver { public bool IsDead, PreventAllDamage; }
public struct Vector2
{
    public float x, y;
    public Vector2(float x, float y) { this.x = x; this.y = y; }
    public IntVector2 ToIntVector2(VectorConversions conversion)
    { return new IntVector2((int)Math.Floor(x), (int)Math.Floor(y)); }
    public float sqrMagnitude { get { return x * x + y * y; } }
    public Vector2 normalized { get { float length = (float)Math.Sqrt(sqrMagnitude);
        return length > 0f ? new Vector2(x / length, y / length) : zero; } }
    public static readonly Vector2 zero = new Vector2(0f, 0f), right = new Vector2(1f, 0f),
        left = new Vector2(-1f, 0f), up = new Vector2(0f, 1f), down = new Vector2(0f, -1f);
    public static Vector2 operator *(Vector2 value, float scale)
    { return new Vector2(value.x * scale, value.y * scale); }
    public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }
    public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
    public static float Dot(Vector2 a, Vector2 b) { return a.x * b.x + a.y * b.y; }
}
public struct IntVector2
{
    public int x, y;
    public IntVector2(int x, int y) { this.x = x; this.y = y; }
}
public sealed class SpeculativeRigidbody { public Vector2 UnitCenter, Velocity; }
public sealed class CollisionData
{
    public static readonly CollisionPool Pool = new CollisionPool();
    public sealed class CollisionPool
    {
        public int Frees;
        public void Free(ref CollisionData value) { Frees++; value = null; }
    }
}
public sealed class PhysicsEngine
{
    public static readonly PhysicsEngine Instance = new PhysicsEngine();
    public bool Blocked, Throw, Tiles, Bodies;
    public SpeculativeRigidbody Body;
    public IntVector2 Pixels;
    public static IntVector2 UnitToPixel(Vector2 value)
    { return new IntVector2((int)Math.Round(value.x * 16), (int)Math.Round(value.y * 16)); }
    public bool RigidbodyCast(SpeculativeRigidbody body, IntVector2 pixels, out CollisionData result,
        bool collideWithTiles, bool collideWithRigidbodies)
    {
        Body = body; Pixels = pixels; Tiles = collideWithTiles; Bodies = collideWithRigidbodies;
        result = Blocked ? new CollisionData() : null;
        if (Throw) throw new InvalidOperationException("native cast failure");
        return Blocked;
    }
}
public sealed class PlayerController
{
    public Transform transform = new Transform();
    public Room CurrentRoom = new Room();
    public int GetInstanceID() { return 100; }
    public DodgeRollStats rollStats = new DodgeRollStats();
    public PlayerStats stats = new PlayerStats();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public HealthHaver healthHaver = new HealthHaver();
    public PlayerInputState CurrentInputState;
    public bool IsInputOverridden, usingForcedInput, forceFire, forceFireDown, forceFireUp;
    public float? forceAimPoint;
    public bool IsDodgeRolling;
    public Vector2 knockbackComponent, immutableKnockbackComponent, LastCommandedDirection;
}
public sealed class Transform { public Vector2 position; }
public sealed class Room { public Area area = new Area(); }
public sealed class Area { public Vector2 UnitCenter; }
public sealed class WaitForSeconds { public float seconds; public WaitForSeconds(float value) { seconds = value; } }
public sealed class PlayerStats { public float MovementSpeed = 7f; }
public sealed class DodgeRollStats
{
    public float duration = .6f, distance = 5f, preDodgeDelay;
    public bool hasPreDodgeDelay;
    public AnimationCurve speed = new AnimationCurve();
    public float GetModifiedTime(PlayerController owner) { return duration; }
    public float GetModifiedDistance(PlayerController owner) { return distance; }
}
public sealed class AnimationCurve
{
    public Func<float, float> Value = delegate(float time) { return time * time; };
    public float Evaluate(float time) { return Value(time); }
}
public static class Mathf
{
    public static float Clamp01(float value) { return Math.Max(0f, Math.Min(1f, value)); }
}
public static class GameManager { public static bool IsBossIntro; }
public static class Time { public static float timeScale, realtimeSinceStartup; public static int frameCount; }
public sealed class PlayerAction { }
public sealed class PlayerTwoAxisAction { public Vector2 Vector; }
public sealed class ResponseBinding { public float value; }
public sealed class GungeonActions
{
    public readonly PlayerTwoAxisAction Move = new PlayerTwoAxisAction();
    public readonly PlayerAction Right = new PlayerAction(), Left = new PlayerAction(),
        Up = new PlayerAction(), Down = new PlayerAction(), ShootAction = new PlayerAction();
}
public sealed class GameObject { public bool activeInHierarchy = true; }
public sealed class Projectile
{
    public int Id = 200;
    public int GetInstanceID() { return Id; }
    public PlayerController Owner;
    public bool collidesWithPlayer = true;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public GameObject gameObject = new GameObject();
}
public static class StaticReferenceManager
{
    public static readonly System.Collections.Generic.List<Projectile> AllProjectiles =
        new System.Collections.Generic.List<Projectile>();
}

public sealed partial class RealPlayProbe
{
    private PlayerController combatPlayer;
    private bool downed;
    private bool combatResponseActive, combatResponseTravelAllowed;
    private string combatResponseKind = "idle";
    private float combatResponseTravelAt;
    private Vector2 combatResponseTravelDirection;
    private Vector2 combatResponseDirection;
    private Vector2 combatResponseOrigin;
    private IntVector2 combatPathStart;
    private long combatResponseSample;
    private int combatResponseRequestFrame, combatResponseSampleFrame;
    private bool combatResponseRollTracing;
    private bool combatResponseSeekingRoll;
    private float combatResponseCorridorLogAt;
    private System.IO.StreamWriter combatResponseRollMotion;
    private int combatResponseFloor;
    private readonly GungeonActions fullRunActions = new GungeonActions();
    private readonly System.Collections.Generic.Dictionary<PlayerAction, ResponseBinding> fullRunBindings =
        new System.Collections.Generic.Dictionary<PlayerAction, ResponseBinding>();
    private int directionQueries;
    private int combatResponseTrial;
    private Func<Vector2, Vector2, bool> floorClear;
    private bool platformsClear = true;
    private bool CombatClearLine(Vector2 from, Vector2 to)
    { directionQueries++; return floorClear == null || floorClear(from, to); }
    private bool FullRunRollPlatformsClear(Vector2 from, Vector2 to) { return platformsClear; }
    private string ResponseNumber(float value) { return value.ToString(System.Globalization.CultureInfo.InvariantCulture); }
    private void Log(string message) { }
    private void AssertCombatResponseState()
    { if (!CombatResponseInputReady()) throw new InvalidOperationException("input blocked"); }
    private System.Collections.IEnumerator WaitCombatResponseMotion() { yield break; }
    private int checks;
    private T Field<T>(string name) { return (T)(object)downed; }

    private void Check(bool value, string label)
    {
        if (!value) throw new InvalidOperationException("FAIL " + label);
        checks++;
    }
    private void Reset()
    {
        combatPlayer = new PlayerController();
        downed = GameManager.IsBossIntro = false;
        combatResponseActive = combatResponseTravelAllowed = false;
        combatResponseRollTracing = false;
        combatResponseSeekingRoll = false;
        combatResponseCorridorLogAt = 0f;
        combatResponseRollMotion = null;
        combatResponseDirection = Vector2.zero;
        combatPathStart = new IntVector2(90, 91);
        combatResponseFloor = 1;
        Time.frameCount = 0;
        combatResponseKind = "idle";
        combatResponseTravelAt = Time.realtimeSinceStartup = 0f;
        combatResponseTravelDirection = new Vector2(0f, 0f);
        directionQueries = 0;
        combatResponseTrial = 0;
        floorClear = null;
        platformsClear = true;
        PhysicsEngine.Instance.Blocked = PhysicsEngine.Instance.Throw = false;
        StaticReferenceManager.AllProjectiles.Clear();
        fullRunBindings.Clear();
        fullRunActions.Move.Vector = Vector2.zero;
        foreach (PlayerAction action in new[] {
            fullRunActions.Right, fullRunActions.Left, fullRunActions.Up, fullRunActions.Down, fullRunActions.ShootAction })
            fullRunBindings.Add(action, new ResponseBinding());
        Time.timeScale = 1f;
    }
    private void Run()
    {
        Reset();
        Check(CombatResponseInputReady(), "unforced live input accepted");
        Action[] blocked = {
            delegate { combatPlayer = null; },
            delegate { combatPlayer.healthHaver.IsDead = true; },
            delegate { combatPlayer.healthHaver.PreventAllDamage = true; },
            delegate { downed = true; },
            delegate { combatPlayer.IsInputOverridden = true; },
            delegate { GameManager.IsBossIntro = true; },
            delegate { combatPlayer.CurrentInputState = PlayerInputState.NoInput; },
            delegate { Time.timeScale = 0f; },
            delegate { Time.timeScale = .5f; },
            delegate { Time.timeScale = float.NaN; },
            delegate { Time.timeScale = float.PositiveInfinity; },
            delegate { combatPlayer.usingForcedInput = true; },
            delegate { combatPlayer.forceAimPoint = 0f; },
            delegate { combatPlayer.forceFire = true; },
            delegate { combatPlayer.forceFireDown = true; },
            delegate { combatPlayer.forceFireUp = true; }
        };
        for (int i = 0; i < blocked.Length; i++)
        {
            Reset(); blocked[i]();
            Check(!CombatResponseInputReady(), "blocked state " + i);
            Check(!CombatResponseInputReady(), "readiness cannot clear state " + i);
            combatResponseActive = combatResponseTravelAllowed = true;
            Check(!CombatResponseCanTravel(), "travel cannot bypass blocked input " + i);
            fullRunBindings[fullRunActions.Up].value = .25f;
            DriveCombatResponseTravel();
            Check(directionQueries == 0 && fullRunBindings[fullRunActions.Up].value == .25f,
                "driver leaves blocked native input unchanged " + i);
        }
        Reset();
        combatPlayer.IsInputOverridden = true;
        Check(!CombatResponseInputReady(), "peer barrier can precede native unlock");
        combatPlayer.IsInputOverridden = false;
        Check(CombatResponseInputReady(), "native unlock permits sampling");
        combatResponseActive = combatResponseTravelAllowed = true;
        combatResponseTravelDirection = Vector2.right;
        Check(!CombatResponseTravelEstablished(Vector2.zero), "written binding is not established travel");
        fullRunActions.Move.Vector = Vector2.right;
        Check(!CombatResponseTravelEstablished(Vector2.zero), "binding sample alone is not native travel");
        combatPlayer.LastCommandedDirection = Vector2.right;
        Check(!CombatResponseTravelEstablished(Vector2.zero), "native command without displacement is not travel");
        combatPlayer.specRigidbody.UnitCenter = new Vector2(.2f, 0f);
        Check(CombatResponseTravelEstablished(Vector2.zero), "sample command and displacement establish native travel");
        fullRunActions.Move.Vector = Vector2.zero;
        Check(!CombatResponseTravelEstablished(Vector2.zero), "displacement cannot replace binding sample");
        fullRunActions.Move.Vector = Vector2.right;
        combatPlayer.LastCommandedDirection = Vector2.up;
        Check(!CombatResponseTravelEstablished(Vector2.zero), "unrelated native command cannot establish travel");
        combatPlayer.LastCommandedDirection = Vector2.right;
        combatPlayer.specRigidbody.UnitCenter = new Vector2(-.2f, 0f);
        Check(!CombatResponseTravelEstablished(Vector2.zero), "opposite displacement cannot establish travel");
        combatPlayer.specRigidbody.UnitCenter = new Vector2(.1f, 0f);
        Check(!CombatResponseTravelEstablished(Vector2.zero), "travel displacement boundary is strict");
        combatPlayer.specRigidbody.UnitCenter = new Vector2(.2f, 0f);
        Time.timeScale = 0f;
        Check(!CombatResponseTravelEstablished(Vector2.zero), "travel prelude cannot accept hit pause");
        Time.timeScale = 1f;
        combatPlayer.knockbackComponent = Vector2.right;
        Check(!CombatResponseTravelEstablished(Vector2.zero), "travel prelude cannot use knockback");
        combatPlayer.knockbackComponent = Vector2.zero;
        combatResponseActive = false;
        Check(!CombatResponseTravelEstablished(Vector2.zero), "travel prelude requires active strict sampler");
        Reset();
        Check(CombatResponseMotionSettled(), "stationary motion accepted");
        Action[] moving = {
            delegate { combatPlayer = null; },
            delegate { combatPlayer.IsDodgeRolling = true; },
            delegate { combatPlayer.knockbackComponent = new Vector2(.25f, 0f); },
            delegate { combatPlayer.immutableKnockbackComponent = new Vector2(0f, .25f); },
            delegate { combatPlayer.knockbackComponent = new Vector2(.0001f, 0f); },
            delegate { combatPlayer.knockbackComponent = new Vector2(float.NaN, 0f); },
            delegate { combatPlayer.immutableKnockbackComponent = new Vector2(0f, float.PositiveInfinity); }
        };
        for (int i = 0; i < moving.Length; i++)
        {
            Reset(); moving[i]();
            Check(!CombatResponseMotionSettled(), "unsettled native motion " + i);
            Check(!CombatResponseMotionSettled(), "observation cannot clear motion " + i);
        }
        Reset();
        combatPlayer.knockbackComponent = new Vector2(.25f, 0f);
        Check(CombatResponseInputReady() && !CombatResponseMotionSettled(), "idle knockback precedes next request");
        combatPlayer.knockbackComponent = new Vector2(0f, 0f);
        Check(CombatResponseMotionSettled(), "native recovery permits next request");
        Check(CombatResponseProjectileCount() == 0, "empty scene is not projectile load");
        StaticReferenceManager.AllProjectiles.Add(new Projectile { Owner = combatPlayer });
        Check(CombatResponseProjectileCount() == 0, "own shots excluded from nonlocal load");
        StaticReferenceManager.AllProjectiles.Add(new Projectile { Owner = new PlayerController() });
        Check(CombatResponseProjectileCount() == 1, "active nonlocal projectile counted");
        StaticReferenceManager.AllProjectiles.Add(null);
        StaticReferenceManager.AllProjectiles.Add(new Projectile { gameObject = new GameObject { activeInHierarchy = false } });
        Check(CombatResponseProjectileCount() == 1, "missing and inactive projectiles excluded");
        StaticReferenceManager.AllProjectiles.Add(new Projectile());
        Check(CombatResponseProjectileCount() == 2, "unowned projectile is nonlocal, not proof of enemy attack");
        Check(CombatResponseCorridorClear(new Vector2(1f, 0f), 1.5f), "clear native body corridor accepted");
        Check(PhysicsEngine.Instance.Body == combatPlayer.specRigidbody, "query uses player collision geometry");
        Check(PhysicsEngine.Instance.Tiles && PhysicsEngine.Instance.Bodies, "tiles and native bodies both tested");
        Check(PhysicsEngine.Instance.Pixels.x == 24 && PhysicsEngine.Instance.Pixels.y == 0,
            "query covers full movement distance in native pixels");
        PhysicsEngine.Instance.Blocked = true;
        Check(!CombatResponseCorridorClear(new Vector2(0f, -1f), 6f), "native collision rejects ground-only corridor");
        Check(PhysicsEngine.Instance.Pixels.x == 0 && PhysicsEngine.Instance.Pixels.y == -96,
            "query preserves direction and full roll distance");
        Check(CollisionData.Pool.Frees == 2, "both native query results returned to collision pool");
        PhysicsEngine.Instance.Throw = true;
        bool failed = false;
        try { CombatResponseCorridorClear(new Vector2(1f, 0f), 1f); }
        catch (InvalidOperationException ex) { failed = ex.Message == "native cast failure"; }
        Check(failed, "native query failures cannot become clear corridors");
        Check(CollisionData.Pool.Frees == 3, "collision pool released on native query failure");
        Reset();
        Check(!CombatResponseCanTravel(), "inactive sampler cannot drive travel");
        combatResponseActive = true;
        Check(!CombatResponseCanTravel(), "travel requires explicit enable");
        combatResponseTravelAllowed = true;
        foreach (string kind in new[] { "idle", "aim", "fire" })
        {
            combatResponseKind = kind;
            Check(CombatResponseCanTravel(), "native travel permitted during " + kind);
        }
        foreach (string kind in new[] { "move", "roll", "unknown" })
        {
            combatResponseKind = kind;
            Check(!CombatResponseCanTravel(), "travel must not rewrite measured direction during " + kind);
            fullRunBindings[fullRunActions.Up].value = .25f;
            DriveCombatResponseTravel();
            Check(directionQueries == 0 && fullRunBindings[fullRunActions.Up].value == .25f,
                "driver leaves measured native direction unchanged during " + kind);
        }
        combatResponseKind = "idle";
        combatPlayer.IsDodgeRolling = true;
        Check(!CombatResponseCanTravel(), "native roll cannot be steered by travel");
        combatPlayer.IsDodgeRolling = false;
        combatPlayer.knockbackComponent = new Vector2(.01f, 0f);
        Check(!CombatResponseCanTravel(), "travel cannot mask native knockback");
        Check(CombatResponseClosestApproach(new Vector2(3f, 4f), new Vector2(0f, 0f), .35f) == 25f,
            "stationary relative trajectory");
        Check(CombatResponseClosestApproach(new Vector2(1f, 0f), new Vector2(-4f, 0f), .35f) == 0f,
            "incoming trajectory intersects within horizon");
        Check(CombatResponseClosestApproach(new Vector2(1f, 0f), new Vector2(4f, 0f), .35f) == 1f,
            "receding trajectory uses current distance");
        Check(Math.Abs(CombatResponseClosestApproach(new Vector2(3f, 0f), new Vector2(-4f, 0f), .5f) - 1f) < .0001f,
            "prediction is bounded to horizon");
        Check(CombatResponseClosestApproach(new Vector2(1f, 0f), new Vector2(-4f, -6f), .35f) > .5f,
            "lateral native movement improves incoming trajectory clearance");
        Check(float.IsNaN(CombatResponseClosestApproach(new Vector2(float.NaN, 0f), new Vector2(1f, 0f), .35f)),
            "invalid projectile state cannot become finite clearance");
        Check(CombatResponseRollTravel(0f) == 0f, "roll prediction starts at current position");
        Check(Math.Abs(CombatResponseRollTravel(.05f) - .35f) < .0001f,
            "roll preparation uses ordinary movement");
        Check(Math.Abs(CombatResponseRollTravel(.1f) - .7f) < .0001f,
            "roll preparation distance retained");
        Check(Math.Abs(CombatResponseRollTravel(.4f) - 1.95f) < .0001f,
            "roll prediction reads cumulative native curve, not walking speed");
        Check(Math.Abs(CombatResponseRollTravel(.9f) - 5.7f) < .0001f,
            "roll prediction includes stationary landing tail");
        combatPlayer.rollStats.hasPreDodgeDelay = true;
        combatPlayer.rollStats.preDodgeDelay = .2f;
        Check(Math.Abs(CombatResponseRollTravel(.3f) - .7f) < .0001f,
            "native pre-roll delay does not advance roll distance");
        combatPlayer.rollStats.hasPreDodgeDelay = false;
        combatPlayer.rollStats.speed.Value = delegate(float time) { return .2f + .8f * time; };
        Check(Math.Abs(CombatResponseRollTravel(.7f) - 4.7f) < .0001f,
            "native displacement subtracts cumulative curve origin");
        combatPlayer.rollStats.speed.Value = delegate(float time) { return time * 2f; };
        Check(Math.Abs(CombatResponseRollTravel(.7f) - 5.7f) < .0001f,
            "native cumulative curve is clamped");
        foreach (float duration in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
        {
            combatPlayer.rollStats.duration = duration;
            bool rejected = false;
            try { CombatResponseRollTravel(.4f); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected, "invalid native duration rejected " + duration);
        }
        Reset();
        combatPlayer.rollStats.speed = null;
        bool missingCurve = false;
        try { CombatResponseRollTravel(.4f); }
        catch (InvalidOperationException) { missingCurve = true; }
        Check(missingCurve, "missing native roll curve rejected");
        float[] trajectory = { 0f, 2f, 4f, 4f };
        Vector2 right = new Vector2(1f, 0f), zero = new Vector2(0f, 0f);
        Check(CombatResponseTrajectoryClearance(new Vector2(3f, 0f), zero, right, trajectory, 1f) == 0f,
            "late crossing between trajectory samples detected");
        Check(CombatResponseTrajectoryClearance(new Vector2(4f, 3f), new Vector2(0f, -1f),
            right, trajectory, 1f) == 0f, "projectile reaches stationary landing tail");
        Check(Math.Abs(CombatResponseTrajectoryClearance(new Vector2(3f, 2f), zero,
            right, trajectory, 1f) - 4f) < .0001f, "lateral trajectory separation preserved");
        Check(CombatResponseTrajectoryClearance(new Vector2(3f, 0f), zero,
            new Vector2(-1f, 0f), trajectory, 1f) == 9f, "opposite direction recedes from projectile");
        Check(CombatResponseTrajectoryClearance(new Vector2(4f, 4f), new Vector2(0f, -1f),
            right, trajectory, 1f) == 1f, "landing prediction remains bounded");
        Check(float.IsNaN(CombatResponseTrajectoryClearance(new Vector2(float.NaN, 0f), zero,
            right, trajectory, 1f)), "invalid projectile trajectory cannot become safe clearance");
        Reset();
        combatPlayer.specRigidbody.UnitCenter = new Vector2(10f, 20f);
        floorClear = delegate(Vector2 from, Vector2 to) {
            return from.x == 10f && from.y == 20f && to.x >= from.x && to.y == from.y;
        };
        Projectile threat = new Projectile();
        threat.specRigidbody.UnitCenter = new Vector2(14f, 20f);
        StaticReferenceManager.AllProjectiles.Add(threat);
        Vector2 chosen = CombatResponseDirection(6f, true);
        Check(chosen.x == 1f && chosen.y == 0f, "selector uses native body center and supported corridor");
        floorClear = null;
        Projectile nearThreat = new Projectile();
        nearThreat.specRigidbody.UnitCenter = new Vector2(9f, 20f);
        StaticReferenceManager.AllProjectiles.Add(nearThreat);
        chosen = CombatResponseDirection(6f, true);
        Check(chosen.x != 1f, "roll selector avoids late curve crossing missed by short walking horizon");
        threat.collidesWithPlayer = false;
        chosen = CombatResponseDirection(6f, true);
        Check(chosen.x == 1f, "noncolliding projectile cannot steer roll");
        threat.collidesWithPlayer = true;
        threat.Owner = combatPlayer;
        chosen = CombatResponseDirection(6f, true);
        Check(chosen.x == 1f, "own projectile cannot steer roll");
        threat.Owner = null;
        threat.gameObject.activeInHierarchy = false;
        chosen = CombatResponseDirection(6f, true);
        Check(chosen.x == 1f, "inactive projectile cannot steer roll");
        threat.gameObject.activeInHierarchy = true;
        threat.specRigidbody = null;
        chosen = CombatResponseDirection(6f, true);
        Check(chosen.x == 1f, "missing projectile body cannot supply predicted motion");
        PhysicsEngine.Instance.Blocked = true;
        bool noCorridor = false;
        try { CombatResponseDirection(6f, true); }
        catch (InvalidOperationException) { noCorridor = true; }
        Check(noCorridor, "roll score cannot bypass native body obstruction");
        PhysicsEngine.Instance.Blocked = false;
        platformsClear = false;
        noCorridor = false;
        try { CombatResponseDirection(6f, true); }
        catch (InvalidOperationException) { noCorridor = true; }
        Check(noCorridor, "roll score cannot bypass platform obstruction");
        Reset();
        combatResponseTrial = 1;
        chosen = CombatResponseDirection(1.5f);
        Check(chosen.x == -1f, "equal-score choices preserve trial direction ordering");
        Reset();
        combatResponseActive = combatResponseTravelAllowed = true;
        fullRunBindings[fullRunActions.Left].value = 1f;
        fullRunBindings[fullRunActions.ShootAction].value = 1f;
        DriveCombatResponseTravel();
        Check(directionQueries == 4 && fullRunBindings[fullRunActions.Right].value == 1f
            && fullRunBindings[fullRunActions.Left].value == 0f, "driver changes only native movement bindings");
        Check(fullRunBindings[fullRunActions.ShootAction].value == 1f, "travel preserves measured fire binding");
        Time.realtimeSinceStartup = .1f;
        DriveCombatResponseTravel();
        Check(directionQueries == 4, "travel does not rebuild direction every frame");
        Time.realtimeSinceStartup = .2f;
        DriveCombatResponseTravel();
        Check(directionQueries == 8, "travel refreshes after bounded interval");
        Reset();
        combatResponseActive = true;
        floorClear = delegate(Vector2 from, Vector2 to) { return (to - from).sqrMagnitude <= 3f; };
        Vector2 refused;
        Check(!TryCombatResponseDirection(6f, true, out refused) && refused.sqrMagnitude == 0f,
            "unavailable full corridor returns no selection");
        var preparing = PrepareCombatResponseRoll();
        Check(preparing.MoveNext(), "preparation observes native motion before query");
        Check(preparing.MoveNext() && preparing.Current is WaitForSeconds
            && combatResponseTravelAllowed, "blocked full corridor enables idle native reposition");
        DriveCombatResponseTravel();
        Check(fullRunBindings[fullRunActions.Right].value == 1f
            && combatPlayer.specRigidbody.UnitCenter.sqrMagnitude == 0f,
            "reposition changes bindings without moving the body directly");
        Time.realtimeSinceStartup = .15f;
        Check(preparing.MoveNext() && !combatResponseTravelAllowed, "recheck releases travel");
        floorClear = null;
        Check(!preparing.MoveNext() && combatResponseDirection.sqrMagnitude == 1f,
            "reposition finishes only after full corridor becomes available");
        Check(!combatResponseSeekingRoll && !combatResponseTravelAllowed
            && fullRunBindings[fullRunActions.Right].value == 0f, "reposition always clears temporary steering");
        Reset();
        combatResponseActive = true;
        floorClear = delegate(Vector2 from, Vector2 to) { return (to - from).sqrMagnitude <= 3f; };
        preparing = PrepareCombatResponseRoll();
        Check(preparing.MoveNext() && preparing.MoveNext(), "timeout fixture reaches reposition");
        Time.realtimeSinceStartup = 9f;
        Check(preparing.MoveNext(), "timeout checked after native motion");
        bool timedOut = false;
        try { preparing.MoveNext(); } catch (TimeoutException) { timedOut = true; }
        (preparing as IDisposable).Dispose();
        Check(timedOut && !combatResponseSeekingRoll && !combatResponseTravelAllowed,
            "no corridor remains a bounded failure");
        Reset();
        combatPlayer.IsInputOverridden = true;
        preparing = PrepareCombatResponseRoll();
        bool blockedState = false;
        try { preparing.MoveNext(); } catch (InvalidOperationException) { blockedState = true; }
        (preparing as IDisposable).Dispose();
        Check(blockedState && directionQueries == 0, "reposition cannot bypass native input lock");
        Reset();
        combatPlayer.specRigidbody.UnitCenter = new Vector2(-1.25f, 20.75f);
        floorClear = delegate(Vector2 from, Vector2 to) {
            return combatPathStart.x == -2 && combatPathStart.y == 20;
        };
        Check(TryCombatResponseDirection(1.5f, false, out chosen),
            "corridor obstacle escape uses current floored body origin");
        Check(combatPathStart.x == 90 && combatPathStart.y == 91,
            "corridor query restores navigation context");
        floorClear = delegate(Vector2 from, Vector2 to) { throw new InvalidOperationException("query failure"); };
        bool queryFailed = false;
        try { TryCombatResponseDirection(1.5f, false, out chosen); }
        catch (InvalidOperationException) { queryFailed = true; }
        Check(queryFailed && combatPathStart.x == 90 && combatPathStart.y == 91,
            "failed query restores navigation context too");
        Reset();
        combatResponseActive = combatResponseTravelAllowed = true;
        fullRunBindings[fullRunActions.Right].value = 1f;
        fullRunBindings[fullRunActions.ShootAction].value = 1f;
        PhysicsEngine.Instance.Blocked = true;
        DriveCombatResponseTravel();
        Check(combatResponseTravelDirection.sqrMagnitude == 0f
            && fullRunBindings[fullRunActions.Right].value == 0f
            && fullRunBindings[fullRunActions.Down].value == 0f,
            "temporarily blocked travel releases native movement without fabricating a direction");
        Check(fullRunBindings[fullRunActions.ShootAction].value == 1f,
            "blocked travel preserves other sampled bindings");
        Time.realtimeSinceStartup = .1f;
        DriveCombatResponseTravel();
        Check(fullRunBindings[fullRunActions.Down].value == 0f && directionQueries == 4,
            "zero selection stays released until bounded retry");
        PhysicsEngine.Instance.Blocked = false;
        Time.realtimeSinceStartup = .15f;
        DriveCombatResponseTravel();
        Check(directionQueries == 8 && fullRunBindings[fullRunActions.Right].value == 1f,
            "cleared transient obstruction resumes ordinary native input");
        Reset();
        combatResponseActive = combatResponseTravelAllowed = true;
        fullRunBindings[fullRunActions.Left].value = 1f;
        floorClear = delegate(Vector2 from, Vector2 to) { return (to - from).sqrMagnitude < 2f; };
        var movePreparing = PrepareCombatResponseMove();
        Check(movePreparing.MoveNext() && !combatResponseTravelAllowed
            && fullRunBindings[fullRunActions.Left].value == 0f, "move preparation releases prior travel");
        Check(movePreparing.MoveNext(), "move preparation yields corridor wait");
        var moveWaiting = movePreparing.Current as System.Collections.IEnumerator;
        Check(moveWaiting != null && moveWaiting.MoveNext(),
            "move cannot substitute shorter escape distance for full measured corridor");
        floorClear = null;
        Check(!moveWaiting.MoveNext() && combatResponseDirection.sqrMagnitude == 1f
            && !movePreparing.MoveNext(), "move preparation ends only with a valid full corridor");
        Reset();
        PhysicsEngine.Instance.Blocked = true;
        movePreparing = PrepareCombatResponseMove();
        movePreparing.MoveNext(); movePreparing.MoveNext();
        moveWaiting = (System.Collections.IEnumerator)movePreparing.Current;
        Check(moveWaiting.MoveNext(), "permanent obstruction starts bounded move wait");
        Time.realtimeSinceStartup = 2.01f;
        timedOut = false;
        try { moveWaiting.MoveNext(); } catch (TimeoutException) { timedOut = true; }
        Check(timedOut && combatResponseDirection.sqrMagnitude == 0f,
            "permanent obstruction remains a strict two-second failure");
        Reset();
        TraceCombatResponseRoll("inactive");
        using (var memory = new System.IO.MemoryStream())
        using (var writer = new System.IO.StreamWriter(memory))
        {
            combatResponseRollMotion = writer;
            TraceCombatResponseRoll("inactive");
            Check(memory.Length == 0, "inactive trace does not write snapshots");
            combatResponseRollTracing = true;
            combatResponseDirection = Vector2.left;
            Time.frameCount = 42;
            Time.realtimeSinceStartup = 2.5f;
            Time.timeScale = 0f;
            combatPlayer.IsDodgeRolling = true;
            combatPlayer.specRigidbody.UnitCenter = new Vector2(1.25f, -2.5f);
            combatPlayer.specRigidbody.Velocity = new Vector2(3f, 4f);
            threat = new Projectile { Id = 201 };
            threat.specRigidbody.UnitCenter = new Vector2(2f, -1f);
            threat.specRigidbody.Velocity = new Vector2(-6f, 8f);
            StaticReferenceManager.AllProjectiles.Add(threat);
            StaticReferenceManager.AllProjectiles.Add(new Projectile { Owner = combatPlayer });
            StaticReferenceManager.AllProjectiles.Add(new Projectile { collidesWithPlayer = false });
            StaticReferenceManager.AllProjectiles.Add(new Projectile { specRigidbody = null });
            StaticReferenceManager.AllProjectiles.Add(new Projectile {
                gameObject = new GameObject { activeInHierarchy = false } });
            StaticReferenceManager.AllProjectiles.Add(null);
            TraceCombatResponseRoll("rejected");
            string text = System.Text.Encoding.UTF8.GetString(memory.ToArray()).Trim('\uFEFF', '\r', '\n');
            string[] rows = text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
            Check(rows.Length == 2, "trace contains player and every colliding nonlocal active body");
            string[] playerRow = rows[0].Split('\t'), projectileRow = rows[1].Split('\t');
            Check(playerRow.Length == 18 && projectileRow.Length == 18, "motion trace column contract");
            Check(playerRow[0] == "42" && playerRow[3] == "2.5" && playerRow[6] == "rejected",
                "trace keeps frame wall clock and rejection stage");
            Check(playerRow[8] == "0" && playerRow[9] == "1" && playerRow[10] == "-1",
                "trace retains hit pause native roll and direction");
            Check(playerRow[12] == "player" && playerRow[13] == "100"
                && playerRow[14] == "1.25" && playerRow[15] == "-2.5"
                && playerRow[16] == "3" && playerRow[17] == "4",
                "player trace preserves actual body position and velocity");
            Check(projectileRow[12] == "projectile" && projectileRow[13] == "201"
                && projectileRow[14] == "2" && projectileRow[15] == "-1"
                && projectileRow[16] == "-6" && projectileRow[17] == "8",
                "projectile identity position and velocity remain inspectable");
            Check(Time.timeScale == 0f && combatPlayer.IsDodgeRolling
                && combatPlayer.specRigidbody.UnitCenter.x == 1.25f
                && threat.specRigidbody.Velocity.y == 8f && StaticReferenceManager.AllProjectiles.Count == 6,
                "rejection trace cannot change time physics or projectile collection");
            combatPlayer = null;
            long before = memory.Length;
            TraceCombatResponseRoll("missing-player");
            Check(memory.Length == before, "missing player trace is safe");
        }
        Console.WriteLine("PASS combat response readiness checks=" + checks);
    }
    public static int Main()
    {
        try { new RealPlayProbe().Run(); return 0; }
        catch (Exception ex) { Console.Error.WriteLine("FAIL readiness: " + ex.Message); return 1; }
    }
}
