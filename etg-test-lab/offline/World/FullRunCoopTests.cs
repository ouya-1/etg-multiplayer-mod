using System;
using System.Reflection;

namespace EtgMultiplayer { public sealed class EtgMultiplayerPlugin { } }
public sealed class HealthHaver
{
    public bool IsDead, IsBoss, PreventAllDamage;
    public float health = 100f, Armor;
    public int writes;
    public float GetCurrentHealth() { return health; }
    public void ForceSetCurrentHealth(float value) { health=value; writes++; }
}
public sealed class PlayerController
{
    public bool IsInputOverridden;
    public Vector2 CenterPosition;
    public HealthHaver healthHaver = new HealthHaver();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public PlayerController() { specRigidbody.player = this; }
}
public sealed class Projectile { }
public sealed class AmmonomiconController { }
public enum ColliderType { HitBox }
public sealed class PixelCollider { }
public sealed class SpeculativeRigidbody
{
    public Vector2 UnitCenter, hitboxOffset;
    public PlayerController player;
    public Vector2 GetUnitCenter(ColliderType type)
    { return player == null ? UnitCenter : player.CenterPosition + hitboxOffset; }
}
public sealed class AIActor
{
    public HealthHaver healthHaver = new HealthHaver { IsBoss=true };
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public bool IsGone;
    public RoomHandler ParentRoom;
    public PlayerController CompanionOwner;
    public CompanionController companion;
    public T GetComponent<T>() where T : class { return companion as T; }
}
public sealed class CompanionController { }
public sealed class KnockbackDoer { }
public struct Vector2
{
    public float x, y;
    public Vector2(float x, float y) { this.x=x; this.y=y; }
    public static Vector2 zero { get { return new Vector2(0, 0); } }
    public static Vector2 down { get { return new Vector2(0, -1); } }
    public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x+b.x, a.y+b.y); }
    public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x-b.x, a.y-b.y); }
    public static float Distance(Vector2 a, Vector2 b) { return (float)Math.Sqrt((a.x-b.x)*(a.x-b.x)+(a.y-b.y)*(a.y-b.y)); }
}
public sealed class PrototypeDungeonRoom
{
    public enum RoomCategory { NORMAL, BOSS }
    public enum RoomBossSubCategory { MINI_BOSS, FLOOR_BOSS }
}
public sealed class RoomArea
{
    public Vector2 UnitCenter;
    public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory;
    public PrototypeDungeonRoom.RoomBossSubCategory PrototypeRoomBossSubcategory;
}
public sealed class RoomHandler
{
    public enum ActiveEnemyType { All, RoomClear }
    public RoomArea area = new RoomArea();
    public System.Collections.Generic.List<AIActor> enemies = new System.Collections.Generic.List<AIActor>();
    public System.Collections.Generic.List<AIActor> GetActiveEnemies(ActiveEnemyType type) { return enemies; }
}
public struct Vector3
{
    public float x, y;
    public Vector3(float x, float y) { this.x=x; this.y=y; }
}
public struct Bounds { public Vector3 min, max; }
public static class Mathf
{
    public static int FloorToInt(float value) { return (int)Math.Floor(value); }
    public static int CeilToInt(float value) { return (int)Math.Ceiling(value); }
}
public enum CellType { FLOOR, WALL, PIT }
public sealed class CellData
{
    public CellType type;
    public bool isOccupied;
    public RoomHandler parentRoom;
}
public sealed class DungeonData
{
    public readonly CellData[,] cells = new CellData[16,16];
    public int invalidX=-1, invalidY=-1, topX=-1, topY=-1;
    public bool CheckInBoundsAndValid(int x, int y)
    { return x >= 0 && y >= 0 && x < 16 && y < 16 && !(x == invalidX && y == invalidY); }
    public CellData this[int x, int y] { get { return cells[x,y]; } }
    public bool isTopWall(int x, int y) { return x == topX && y == topY; }
}
public static class Time { public static float realtimeSinceStartup; public static int frameCount; }
public sealed class AnimationCurve { }
public sealed class Scene
{
    public bool valid;
    public bool IsValid() { return valid; }
}
public sealed class GameObject
{
    public Scene scene = new Scene();
    public KickableObject kickable;
    public T GetComponent<T>() where T : class { return kickable as T; }
}
public sealed class MinorBreakable { }
public sealed class GoopDefinition { public bool CanBeIgnited; }
public sealed class KickableObject
{
    public GameObject gameObject;
    public string name = "Blue Drum";
    public bool leavesGoopTrail = true;
    public GoopDefinition goopType = new GoopDefinition();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public MinorBreakable minor = new MinorBreakable();
    public T GetComponent<T>() where T : class { return minor as T; }
}
public sealed class AssetBundle
{
    public System.Collections.Generic.Dictionary<string, object> assets =
        new System.Collections.Generic.Dictionary<string, object>();
    public T LoadAsset<T>(string name) where T : class
    {
        object asset;
        return assets.TryGetValue(name, out asset) ? asset as T : null;
    }
}
public static class ResourceManager
{
    public static System.Collections.Generic.Dictionary<string, AssetBundle> bundles =
        new System.Collections.Generic.Dictionary<string, AssetBundle>();
    public static AssetBundle LoadAssetBundle(string name)
    {
        AssetBundle bundle;
        return bundles.TryGetValue(name, out bundle) ? bundle : null;
    }
}
public static class AccessTools
{
    public static string Method(Type type, string name, Type[] args = null) { return type.FullName + "." + name; }
    public static string PropertySetter(Type type, string name) { return type.FullName + "." + name; }
}
public sealed class HarmonyMethod { public HarmonyMethod(Type type, string name) { } }
public sealed class Harmony
{
    public static bool sharedKeyPatched;
    public static System.Collections.Generic.HashSet<string> methods = new System.Collections.Generic.HashSet<string>();
    public Harmony(string id) { }
    public void Patch(string method, HarmonyMethod prefix = null, HarmonyMethod postfix = null)
    {
        methods.Add(method);
        sharedKeyPatched |= method == "EtgMultiplayer.EtgMultiplayerPlugin.ReadShareKey";
    }
}
public sealed partial class RealPlayProbe
{
    private bool NativeCombatMode = true, FullRunMode = true;
    private string FullRunRouteName = "Mainline";
    private sealed class FullRunStage { internal string scene; }
    private FullRunStage fullRunStage;
    private readonly System.Collections.Generic.HashSet<string> fullRunCoopRooms =
        new System.Collections.Generic.HashSet<string>();
    private object mod;
    private static RealPlayProbe instance;
    private string role = "B";
    private string[] roles = { "A", "B" };
    private bool fullRunShareInput;
    private int fullRunShareFrame;
    private readonly System.Collections.Generic.Dictionary<string, int> fullRunShareObservations =
        new System.Collections.Generic.Dictionary<string, int>();
    private readonly System.Collections.Generic.List<string> shareLogs = new System.Collections.Generic.List<string>();
    private bool throwShareState, throwLog;
    private string FullRunShareState(int net, int slot)
    {
        if (throwShareState) throw new InvalidOperationException();
        return "state=observed";
    }
    private string output = AppDomain.CurrentDomain.BaseDirectory;
    private System.IO.StreamWriter combatTrace;
    private PlayerController combatPlayer = new PlayerController();
    private static int checkLogs;
    private bool localDowned;
    private byte localLifePhase;
    private HealthHaver fullRunRescueShield;
    private string fullRunRescueShieldCase;
    private static void Check(bool value, string message) { checkLogs++; if (!value) throw new Exception("FAIL: " + message); }
    private T Field<T>(string name)
    {
        if (name == "localDowned") return (T)(object)localDowned;
        if (name == "localLifePhase") return (T)(object)localLifePhase;
        if (name == "mySlot") return (T)(object)(byte)1;
        if (name == "hostFloorCounter") return (T)(object)1;
        if (name == "myFloor") return (T)(object)2;
        return default(T);
    }
    private static T Member<T>(object value, string name) { return (T)value.GetType().GetField(name).GetValue(value); }
    private void CheckFullRunCoopWorld(DungeonData data, RoomHandler room, int world) { }
    private void CheckFullRunPedestalWorld(DungeonData data, RoomHandler room, int world) { }
    private bool sharePositionMissing, shareWrongSelection, shareRemoteDrift;
    private float shareRemoteReadyAt;
    private bool TryFullRunShareSender(int net, int sender, Vector2 ground, out Vector2 position)
    {
        int slot = role == "A" ? 0 : 1;
        position = slot == sender ? combatPlayer.specRigidbody.GetUnitCenter(ColliderType.HitBox)
            : ground + new Vector2(Time.realtimeSinceStartup < shareRemoteReadyAt ? 2.6f
                : shareRemoteDrift && Time.realtimeSinceStartup >= .4f ? 1.3f : 1.2f, 0);
        return FullRunSharePositionReady(!shareWrongSelection, !sharePositionMissing, position, ground);
    }
    private void CombatTrigger(bool held) { }
    private void StopFullRunCoopInput() { }
    private void Log(string message) { if (throwLog) throw new InvalidOperationException(); shareLogs.Add(message); }
    private System.Collections.Generic.List<AIActor> CombatEnemies(RoomHandler room)
    {
        return room.enemies.FindAll(delegate(AIActor actor) { return actor == null || !actor.IsGone; });
    }
    private Vector2 requestedRoomGoal;
    private Vector2? shareRoomGoalOverride;
    private System.Collections.Generic.List<Vector2> shareFloorGoals;
    private Vector2 CombatRoomGoal(RoomHandler room, Vector2 goal)
    {
        requestedRoomGoal=goal;
        if (shareRoomGoalOverride.HasValue) return shareRoomGoalOverride.Value;
        if (shareFloorGoals == null) return goal;
        Vector2 best = combatPlayer.CenterPosition;
        float distance = float.MaxValue;
        foreach (Vector2 point in shareFloorGoals)
        {
            float candidate = Vector2.Distance(point,goal);
            if (candidate < distance) { best=point; distance=candidate; }
        }
        return best;
    }
    private System.Collections.IEnumerator SelectFullRunWalkCandidate(System.Collections.Generic.List<Vector2> goals, RoomHandler room, float deadline) { yield break; }
    private void CombatMoveTo(Vector2 goal, float finalTolerance = .55f)
    {
        float distance = Vector2.Distance(combatPlayer.CenterPosition, goal);
        if (distance <= finalTolerance) return;
        float step = Math.Min(.1f, distance) / distance;
        combatPlayer.CenterPosition = new Vector2(combatPlayer.CenterPosition.x + (goal.x-combatPlayer.CenterPosition.x)*step,
            combatPlayer.CenterPosition.y + (goal.y-combatPlayer.CenterPosition.y)*step);
    }
    private static int checks;
    private static void Assert(bool value, string label)
    {
        checks++;
        if (!value) throw new Exception("FAIL: " + label);
    }
    private static void TestRescue(string id, int target, bool post)
    {
        FullRunRescueEvidence row = new FullRunRescueEvidence {
            id=id, scene=FullRunRescueScene(id), world=1, target=target, rescuer=1-target, death=1,
            downBosses=1, progress=.5f, clearBeforeRescue=post, committed=true, recovered=true, bossHit=!post };
        Assert(FullRunRescuePassed(row), id + " valid");
        foreach (string name in new[] { "committed", "recovered" })
        {
            FieldInfo field = typeof(FullRunRescueEvidence).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
            field.SetValue(row, false); Assert(!FullRunRescuePassed(row), id + " " + name); field.SetValue(row, true);
        }
        row.progress=0; Assert(!FullRunRescuePassed(row), id + " progress");
        row.progress=float.NaN; Assert(!FullRunRescuePassed(row), id + " NaN");
        row.progress=float.PositiveInfinity; Assert(!FullRunRescuePassed(row), id + " infinity");
        row.progress=.5f; row.death=0; Assert(!FullRunRescuePassed(row), id + " death");
        row.death=1; row.downBosses=0; Assert(!FullRunRescuePassed(row), id + " live boss");
        row.downBosses=1; row.clearBeforeRescue=!post; Assert(!FullRunRescuePassed(row), id + " timing");
        row.clearBeforeRescue=post; row.target=1-target; Assert(!FullRunRescuePassed(row), id + " target");
        row.target=target; row.rescuer=target; Assert(!FullRunRescuePassed(row), id + " rescuer");
        row.rescuer=1-target; row.scene="wrong"; Assert(!FullRunRescuePassed(row), id + " scene");
        row.scene=FullRunRescueScene(id); row.world=0; Assert(!FullRunRescuePassed(row), id + " world");
        row.world=1;
        if (!post) { row.bossHit=false; Assert(!FullRunRescuePassed(row), id + " resumed hit"); }
    }
    private static void TestWaterAssets()
    {
        Assert(FullRunWaterPrefab() == null && FullRunOilDefinition() == null, "missing native bundles");
        AssetBundle barrels = new AssetBundle(), goops = new AssetBundle();
        ResourceManager.bundles["shared_auto_002"] = barrels;
        ResourceManager.bundles["shared_auto_001"] = goops;
        Assert(FullRunWaterPrefab() == null && FullRunOilDefinition() == null, "missing native assets");
        GameObject asset = new GameObject();
        KickableObject barrel = new KickableObject { gameObject=asset };
        asset.kickable=barrel;
        barrels.assets["assets/data/prefabs/interactable objects/blue drum.prefab"]=asset;
        GoopDefinition oil = new GoopDefinition { CanBeIgnited=true };
        goops.assets["assets/data/goops/oil goop.asset"]=oil;
        Assert(FullRunWaterPrefab() == barrel, "exact native prefab load without loaded scene inventory");
        Assert(FullRunOilDefinition() == oil, "exact native oil load");
        asset.scene.valid=true; Assert(FullRunWaterPrefab() == null,"reject scene clone"); asset.scene.valid=false;
        barrel.name="Red Drum"; Assert(FullRunWaterPrefab() == null,"reject wrong barrel"); barrel.name="Blue Drum";
        barrel.leavesGoopTrail=false; Assert(FullRunWaterPrefab() == null,"require native trail"); barrel.leavesGoopTrail=true;
        barrel.goopType.CanBeIgnited=true; Assert(FullRunWaterPrefab() == null,"reject flammable trail"); barrel.goopType.CanBeIgnited=false;
        barrel.goopType=null; Assert(FullRunWaterPrefab() == null,"reject absent water"); barrel.goopType=new GoopDefinition();
        barrel.minor=null; Assert(FullRunWaterPrefab() == null,"require native breakable"); barrel.minor=new MinorBreakable();
        barrel.specRigidbody=null; Assert(FullRunWaterPrefab() == null,"require native body"); barrel.specRigidbody=new SpeculativeRigidbody();
        asset.kickable=null; Assert(FullRunWaterPrefab() == null,"require kickable");
        oil.CanBeIgnited=false; Assert(FullRunOilDefinition() == null,"require native ignition");
    }
    private static void TestWaterWalk()
    {
        foreach (float distance in new[] { .31f, .4f, .54f, .6f, 1.2f })
        {
            RealPlayProbe probe = new RealPlayProbe();
            Vector2 goal = new Vector2(distance, 0f);
            Time.realtimeSinceStartup=0f;
            System.Collections.IEnumerator walk = probe.WalkFullRunFixturePoint(new RoomHandler(),new DungeonData(),goal);
            bool timedOut=false;
            try
            {
                while (walk.MoveNext()) Time.realtimeSinceStartup += .1f;
            }
            catch (TimeoutException) { timedOut=true; }
            Assert(!timedOut && Vector2.Distance(probe.combatPlayer.CenterPosition,goal) <= .3f,
                "water walk reaches fixture tolerance distance=" + distance);
        }
    }
    private static void TestWaterMotion()
    {
        int changes = 0;
        Vector2 first = new Vector2(175.5f,18.5f), next = new Vector2(175.8125f,18.5f);
        Assert(!FullRunFixtureMotionObserved(first,first,ref changes) && changes == 0,"stationary barrel is not rolling");
        Assert(!FullRunFixtureMotionObserved(first,next,ref changes) && changes == 1,"one terminal pose is insufficient");
        Assert(!FullRunFixtureMotionObserved(next,next,ref changes) && changes == 1,"duplicate pose does not add movement");
        Assert(FullRunFixtureMotionObserved(next,new Vector2(176.125f,18.5f),ref changes) && changes == 2,
            "multiple replica positions prove motion without client velocity");
        changes = 0;
        Assert(!FullRunFixtureMotionObserved(first,new Vector2(175.505f,18.5f),ref changes) && changes == 0,"ignore subthreshold jitter");
        foreach (float invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            Assert(!FullRunFixtureMotionObserved(first,new Vector2(invalid,18.5f),ref changes) && changes == 0,"invalid position not movement");
        }
    }
    private static void TestCoopExposure()
    {
        RealPlayProbe probe = new RealPlayProbe();
        checkLogs=0;
        for (int i=0;i<1000;i++) probe.RequireFullRunCoop(true,"stable");
        Assert(checkLogs == 0,"successful per-frame invariants do not write logs");
        bool failed=false;
        try { probe.RequireFullRunCoop(false,"invalid world"); }
        catch (Exception error) { failed=error.Message == "FAIL: invalid world"; }
        Assert(failed && checkLogs == 1,"failed invariant still records and throws");
        RoomHandler room = new RoomHandler();
        room.area.UnitCenter=new Vector2(10,10);
        Assert(Vector2.Distance(probe.FullRunExposureGoal(room),room.area.UnitCenter) == 0,"no boss uses native room goal");
        AIActor far=new AIActor(), near=new AIActor(), ordinary=new AIActor(), dead=new AIActor();
        far.specRigidbody.UnitCenter=new Vector2(8,0);
        near.specRigidbody.UnitCenter=new Vector2(4,0);
        ordinary.specRigidbody.UnitCenter=new Vector2(1,0); ordinary.healthHaver.IsBoss=false;
        dead.specRigidbody.UnitCenter=new Vector2(2,0); dead.healthHaver.IsDead=true;
        room.enemies.AddRange(new[] { far, null, ordinary, dead, new AIActor { specRigidbody=null }, near });
        Assert(Vector2.Distance(probe.FullRunExposureGoal(room),near.specRigidbody.UnitCenter) == 0,
            "natural exposure follows nearest living boss instead of vacant room centre");
        Assert(Vector2.Distance(probe.requestedRoomGoal,near.specRigidbody.UnitCenter) == 0,"exposure still uses native room terrain selection");
        near.specRigidbody.UnitCenter=new Vector2(12,0);
        Assert(Vector2.Distance(probe.FullRunExposureGoal(room),far.specRigidbody.UnitCenter) == 0,"moving bosses update exposure selection");
    }
    private static void TestDowningPreparation()
    {
        foreach (int target in new[] { 0, 1 })
        foreach (float hp in new[] { 100f, 2f, 1f, .5f, 0f })
        {
            RealPlayProbe probe = new RealPlayProbe();
            HealthHaver health=probe.combatPlayer.healthHaver;
            health.health=hp; health.Armor=2f;
            probe.PrepareFullRunDowning(1-target,target,"case");
            Assert(health.health == hp && health.writes == 0,"never prepare rescuer health");
            probe.PrepareFullRunDowning(target,target,"case");
            Assert(health.health == Math.Min(hp,1f) && health.writes == (hp > 1f ? 1 : 0)
                && health.Armor == 2f && !health.IsDead,"only lower designated health; never heal or change armor");
        }
        foreach (float hp in new[] { float.NaN, float.PositiveInfinity, -1f, 2f })
        {
            RealPlayProbe probe=new RealPlayProbe();
            HealthHaver health=probe.combatPlayer.healthHaver;
            health.health=hp; health.IsDead=hp == 2f;
            bool rejected=false;
            try { probe.PrepareFullRunDowning(0,0,"invalid"); } catch (Exception) { rejected=true; }
            Assert(rejected && health.writes == 0,"reject invalid/dead preparation before writing");
        }
    }
    private static void TestRescueShield()
    {
        foreach (int rescuer in new[] { 0, 1 })
        foreach (bool abort in new[] { false, true })
        {
            RealPlayProbe probe = new RealPlayProbe();
            HealthHaver health = probe.combatPlayer.healthHaver;
            health.health = 41.5f; health.Armor = 2f;
            probe.BeginFullRunRescueShield(1-rescuer, rescuer, "target");
            Assert(!health.PreventAllDamage && probe.fullRunRescueShield == null,
                "never shield downed target");
            try
            {
                probe.BeginFullRunRescueShield(rescuer, rescuer, "case");
                Assert(health.PreventAllDamage && probe.fullRunRescueShield == health,
                    "shield owns exact rescuer component");
                Assert(probe.shareLogs.Count == 1 && probe.shareLogs[0].Contains("enabled case=case slot=" + rescuer),
                    "shield activation is auditable");
                Assert(health.health == 41.5f && health.Armor == 2f && health.writes == 0,
                    "shield does not heal, grant armor or replace health");
                if (abort) throw new TimeoutException("fixture abort");
            }
            catch (TimeoutException) { }
            finally { probe.EndFullRunRescueShield(abort ? "aborted" : "committed"); }
            Assert(!health.PreventAllDamage && probe.fullRunRescueShield == null,
                "normal completion and abort release protection");
            Assert(probe.shareLogs.Count == 2 && probe.shareLogs[1].Contains("disabled case=case")
                && probe.shareLogs[1].Contains("reason=" + (abort ? "aborted" : "committed")),
                "shield cleanup is auditable");
            health.PreventAllDamage = true;
            probe.EndFullRunRescueShield("again");
            Assert(health.PreventAllDamage && probe.shareLogs.Count == 2,
                "idempotent cleanup does not alter later unrelated protection");
        }
        foreach (string invalid in new[] { "dead", "downed", "protected", "zero", "negative", "nan" })
        {
            RealPlayProbe probe = new RealPlayProbe();
            HealthHaver health = probe.combatPlayer.healthHaver;
            health.IsDead = invalid == "dead"; probe.localDowned = invalid == "downed";
            health.PreventAllDamage = invalid == "protected";
            health.health = invalid == "zero" ? 0f : invalid == "negative" ? -1f : invalid == "nan" ? float.NaN : 1f;
            bool rejected = false;
            try { probe.BeginFullRunRescueShield(0, 0, "invalid"); }
            catch (Exception) { rejected = true; }
            finally { probe.EndFullRunRescueShield("rejected"); }
            Assert(rejected && probe.fullRunRescueShield == null
                && health.PreventAllDamage == (invalid == "protected"), "reject invalid shield owner: " + invalid);
        }
        RealPlayProbe swapped = new RealPlayProbe();
        HealthHaver original = swapped.combatPlayer.healthHaver;
        swapped.BeginFullRunRescueShield(1, 1, "old-world");
        bool duplicateRejected = false;
        try { swapped.BeginFullRunRescueShield(1, 1, "duplicate"); }
        catch (Exception) { duplicateRejected = true; }
        Assert(duplicateRejected && original.PreventAllDamage, "reject nested shield ownership");
        swapped.combatPlayer = new PlayerController();
        duplicateRejected = false;
        try { swapped.BeginFullRunRescueShield(1, 1, "replacement"); }
        catch (Exception) { duplicateRejected = true; }
        Assert(duplicateRejected && swapped.fullRunRescueShield == original
            && !swapped.combatPlayer.healthHaver.PreventAllDamage, "reject replacing an active shield owner");
        swapped.combatPlayer.healthHaver.PreventAllDamage = true;
        swapped.EndFullRunRescueShield("world-changed");
        Assert(!original.PreventAllDamage && swapped.combatPlayer.healthHaver.PreventAllDamage,
            "cleanup targets original component, never new player native protection");
        RealPlayProbe loggingFailure = new RealPlayProbe();
        loggingFailure.throwLog = true;
        bool logFailed = false;
        try
        {
            try { loggingFailure.BeginFullRunRescueShield(0, 0, "log-failure"); }
            finally { loggingFailure.EndFullRunRescueShield("aborted"); }
        }
        catch (Exception) { logFailed = true; }
        Assert(logFailed && !loggingFailure.combatPlayer.healthHaver.PreventAllDamage
            && loggingFailure.fullRunRescueShield == null, "logging exceptions cannot leak shield");
    }
    private static void TestRescuedHealth()
    {
        foreach (int target in new[] { 0, 1 })
        foreach (float hp in new[] { .5f, 1f, 99f, 100f })
        {
            RealPlayProbe probe = new RealPlayProbe();
            HealthHaver health = probe.combatPlayer.healthHaver;
            health.health = hp; health.Armor = 2f;
            FullRunRescueEvidence row = new FullRunRescueEvidence {
                id = "case", target = target, world = 2, death = 1, committed = true, recovered = true };
            probe.RestoreFullRunRescuedHealth(1-target, row);
            Assert(health.health == hp && health.writes == 0, "never restore the rescuer's health");
            probe.RestoreFullRunRescuedHealth(target, row);
            Assert(health.health == 100f && health.writes == 1 && health.Armor == 2f
                && !health.IsDead && !health.PreventAllDamage, "restore rescued target to exactly 100 without protection");
            Assert(probe.shareLogs.Exists(delegate(string s) { return s.Contains("restored-health case=case")
                && s.Contains("world=2 death=1") && s.Contains("hpBefore=") && s.Contains("hpAfter=100"); }),
                "restoration records case, world, death and before/after health");
            probe.PrepareFullRunDowning(target, target, "next");
            Assert(health.health == 1f && health.writes == 2 && health.Armor == 2f,
                "next planned downing lowers restored health to one");
        }
        foreach (string invalid in new[] { "commit", "recovery", "death", "downed", "phase",
            "dead", "protected", "input", "zero", "negative", "NaN", "infinity" })
        {
            RealPlayProbe probe = new RealPlayProbe();
            HealthHaver health = probe.combatPlayer.healthHaver;
            FullRunRescueEvidence row = new FullRunRescueEvidence {
                target = 0, death = 1, committed = true, recovered = true };
            if (invalid == "commit") row.committed = false;
            if (invalid == "recovery") row.recovered = false;
            if (invalid == "death") row.death = 0;
            if (invalid == "downed") probe.localDowned = true;
            if (invalid == "phase") probe.localLifePhase = 1;
            if (invalid == "dead") health.IsDead = true;
            if (invalid == "protected") health.PreventAllDamage = true;
            if (invalid == "input") probe.combatPlayer.IsInputOverridden = true;
            if (invalid == "zero") health.health = 0f;
            if (invalid == "negative") health.health = -1f;
            if (invalid == "NaN") health.health = float.NaN;
            if (invalid == "infinity") health.health = float.PositiveInfinity;
            bool rejected = false;
            try { probe.RestoreFullRunRescuedHealth(0, row); } catch (Exception) { rejected = true; }
            Assert(rejected && health.writes == 0, "reject premature/invalid restoration: " + invalid);
        }
    }
    private static void TestBossLifetime()
    {
        RealPlayProbe probe = new RealPlayProbe();
        RoomHandler room = new RoomHandler();
        AIActor boss = new AIActor { ParentRoom = room };
        room.enemies.Add(boss);
        Assert(probe.FullRunLiveBosses(room) == 1, "visible boss remains alive");
        boss.IsGone = true;
        Assert(probe.CombatEnemies(room).Count == 0, "hidden boss is not an attack target");
        Assert(probe.FullRunLiveBosses(room) == 1, "hidden Meduzi remains alive during rescue");
        boss.IsGone = false;
        Assert(probe.FullRunLiveBosses(room) == 1, "reappearing boss stays in same lifetime");
        boss.healthHaver.IsDead = true;
        Assert(probe.FullRunLiveBosses(room) == 0, "native dead boss cannot sustain rescue");
        boss.healthHaver.IsDead = false;
        foreach (float health in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
        {
            boss.healthHaver.health = health;
            Assert(probe.FullRunLiveBosses(room) == 0, "invalid or depleted boss health is not alive");
        }
        boss.healthHaver.health = 1f;
        boss.healthHaver.IsBoss = false;
        Assert(probe.FullRunLiveBosses(room) == 0, "ordinary enemy is not a living boss");
        boss.healthHaver.IsBoss = true;
        boss.ParentRoom = new RoomHandler();
        Assert(probe.FullRunLiveBosses(room) == 0, "foreign room boss is not this encounter");
        boss.ParentRoom = room;
        boss.CompanionOwner = new PlayerController();
        Assert(probe.FullRunLiveBosses(room) == 0, "owned companion is not a hostile boss");
        boss.CompanionOwner = null;
        boss.companion = new CompanionController();
        Assert(probe.FullRunLiveBosses(room) == 0, "companion component is not a hostile boss");
        boss.companion = null;
        room.enemies.Add(boss);
        room.enemies.Add(null);
        Assert(probe.FullRunLiveBosses(room) == 1, "native lifetime counted once per actor");
        boss.healthHaver = null;
        Assert(probe.FullRunLiveBosses(room) == 0, "missing boss health is not alive");
        room.enemies = null;
        Assert(probe.FullRunLiveBosses(room) == 0 && probe.FullRunLiveBosses(null) == 0,
            "absent native roster cannot prove a living boss");
    }
    private sealed class ShareEntry { public int netId = 7; }
    private static float RunShareSettle(RealPlayProbe p, Vector2 ground)
    {
        Time.realtimeSinceStartup = 0;
        System.Collections.IEnumerator settle = p.SettleFullRunShareSender(new RoomHandler(), new DungeonData(),
            1, 7, 1, ground, "test");
        while (settle.MoveNext()) Time.realtimeSinceStartup += .1f;
        return Time.realtimeSinceStartup;
    }
    private static void TestShareSettle()
    {
        Vector2 ground = new Vector2(138.75f, 173.75f);
        Assert(!FullRunSharePositionReady(true, true, new Vector2(140.75f, 172.5f), ground),
            "live34 nearest target at 2.36 units is not settled sharing position");
        Assert(!FullRunSharePositionReady(true, true, new Vector2(141.0625f, 172.5625f), ground),
            "live34 authority out-of-range position is not settled");
        Assert(FullRunSharePositionReady(true, true, ground + new Vector2(2f,0), ground),
            "inner sharing margin is inclusive");
        Assert(!FullRunSharePositionReady(true, true, ground + new Vector2(2.01f,0), ground),
            "fixture retains half-unit margin from product boundary");
        Assert(!FullRunSharePositionReady(false, true, ground, ground), "wrong nearest target rejected");
        Assert(!FullRunSharePositionReady(true, false, ground, ground), "unknown position rejected");
        foreach (float invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            Assert(!FullRunSharePositionReady(true,true,new Vector2(invalid,0),ground), "nonfinite sharing position rejected");
        RealPlayProbe sender = new RealPlayProbe();
        sender.combatPlayer.CenterPosition = new Vector2(140.75f,172.5f);
        float completed = RunShareSettle(sender, ground);
        Assert(Vector2.Distance(sender.combatPlayer.CenterPosition,ground) <= 2f && completed >= .5f,
            "actual sender coroutine walks inward and waits before returning");
        RealPlayProbe snapped = new RealPlayProbe { shareRoomGoalOverride = new Vector2(140.5f,173.5f) };
        snapped.combatPlayer.CenterPosition = new Vector2(140.5f,173.4f);
        bool nativeStandCompleted = false;
        try { nativeStandCompleted = RunShareSettle(snapped, new Vector2(140.1875f,175f)) >= .5f; }
        catch (TimeoutException) { }
        Assert(nativeStandCompleted, "live35 snapped native floor goal settles inside product range");
        Vector2 actualGround = new Vector2(140.1875f,175f);
        Vector2 chosen = snapped.FullRunShareWalkGoal(new RoomHandler(),actualGround,Vector2.zero);
        Assert(Vector2.Distance(chosen,actualGround) <= 1.8f, "native stand reserves arrival tolerance");
        snapped.shareRoomGoalOverride = actualGround + new Vector2(2.1f,0);
        bool rejected = false;
        try { snapped.FullRunShareWalkGoal(new RoomHandler(),actualGround,Vector2.zero); }
        catch (InvalidOperationException) { rejected=true; }
        Assert(rejected, "out-of-margin native stand rejected before walking");
        snapped.shareRoomGoalOverride = actualGround + new Vector2(1.7f,0);
        rejected=false;
        try { snapped.FullRunShareWalkGoal(new RoomHandler(),actualGround,new Vector2(.3f,0)); }
        catch (InvalidOperationException) { rejected=true; }
        Assert(rejected, "native stand uses hitbox center rather than movement center");
        RealPlayProbe offsetSender = new RealPlayProbe();
        offsetSender.combatPlayer.CenterPosition = actualGround + new Vector2(3f,0);
        offsetSender.combatPlayer.specRigidbody.hitboxOffset = new Vector2(.3f,.5f);
        Assert(RunShareSettle(offsetSender,actualGround) >= .5f
            && Vector2.Distance(offsetSender.combatPlayer.specRigidbody.GetUnitCenter(ColliderType.HitBox),actualGround) <= 2f,
            "sender with distinct hitbox center reaches and settles");
        foreach (float invalid in new[] {float.NaN,float.PositiveInfinity,float.NegativeInfinity})
        {
            snapped.shareRoomGoalOverride=new Vector2(invalid,0); rejected=false;
            try { snapped.FullRunShareWalkGoal(new RoomHandler(),actualGround,Vector2.zero); }
            catch (InvalidOperationException) { rejected=true; }
            Assert(rejected,"nonfinite native stand rejected");
        }
        RealPlayProbe receiver = new RealPlayProbe { role="A", shareRemoteReadyAt=1f };
        receiver.combatPlayer.CenterPosition = new Vector2(30,30);
        Assert(RunShareSettle(receiver,ground) >= 1.5f, "receiver waits for actual delayed remote position to settle");
        Assert(receiver.combatPlayer.CenterPosition.x == 30 && receiver.combatPlayer.CenterPosition.y == 30,
            "receiver observation never walks the wrong participant");
        receiver.shareRemoteReadyAt=0; receiver.shareRemoteDrift=true;
        Assert(RunShareSettle(receiver,ground) >= .9f, "position drift restarts stable observation");
        receiver.shareRemoteDrift=false;
        foreach (string reason in new[] { "missing", "wrong target" })
        {
            receiver.sharePositionMissing=reason == "missing"; receiver.shareWrongSelection=reason != "missing";
            bool timedOut=false;
            try { RunShareSettle(receiver,ground); } catch (TimeoutException) { timedOut=true; }
            Assert(timedOut, "unverified sharing position times out: " + reason);
        }
    }
    private static void TestShareObservation()
    {
        RealPlayProbe p = new RealPlayProbe { mod = new object() };
        instance = p;
        foreach (string name in new[] { "TickPickupSharingInput", "RequestPickupSharing", "SendPickupShare",
            "HandlePickupShare", "HandlePickupShareResult" })
            Assert(Harmony.methods.Contains("EtgMultiplayer.EtgMultiplayerPlugin." + name), "share observer installed: " + name);
        bool value = true;
        Assert(ReadFullRunShareInput(true, ref value) && value, "inactive fixture preserves real input");
        p.fullRunShareInput = true; p.fullRunShareFrame = 100;
        Time.frameCount = 99;
        Assert(!ReadFullRunShareInput(true, ref value) && !value, "share press not early");
        Time.frameCount = 100;
        Assert(!ReadFullRunShareInput(true, ref value) && value, "share press sampled on scheduled frame");
        Time.frameCount = 101;
        Assert(!ReadFullRunShareInput(true, ref value) && !value, "share press not repeated");
        Assert(!ReadFullRunShareInput(false, ref value) && value, "held share state preserved");
        ObserveFullRunShareTick();
        ObserveFullRunShareRequest(7, false);
        ObserveFullRunShareSend(new ShareEntry());
        byte[] packet = new byte[13]; Array.Copy(BitConverter.GetBytes(7), 0, packet, 8, 4);
        ObserveFullRunShareResult(packet);
        Assert(p.shareLogs.Exists(s => s.Contains("stage=request net=7 slot=1") && s.Contains("acceptedLocally=False")),
            "local rejection is not a sent or accepted request");
        Assert(p.shareLogs.Exists(s => s.Contains("stage=send net=7 slot=1")), "transport call separately observed");
        Assert(p.shareLogs.Exists(s => s.Contains("stage=result net=7") && s.Contains("acceptedByte=0")),
            "negative authority reply preserved");
        p.role = "A"; ObserveFullRunShareReceive(packet);
        Assert(p.shareLogs.Exists(s => s.Contains("stage=authority-receive net=7 slot=1")), "authority remote position context");
        packet[12] = 1; p.role = "B"; ObserveFullRunShareResult(packet);
        Assert(p.shareLogs.Exists(s => s.Contains("acceptedByte=1")), "positive authority reply preserved");
        int before = p.shareLogs.Count;
        ObserveFullRunShareReceive(null); ObserveFullRunShareResult(new byte[12]); ObserveFullRunShareSend(null);
        Assert(p.shareLogs.Count == before, "malformed diagnostic inputs ignored");
        p.throwShareState = true; p.RecordFullRunShareEvent("state-error", 7, 1, "");
        Assert(p.shareLogs[p.shareLogs.Count - 1].Contains("state=unknown"), "diagnostic read failure stays unknown");
        p.throwLog = true; p.RecordFullRunShareEvent("log-error", 7, 1, ""); p.throwLog = false;
        p.throwShareState = false; p.shareLogs.Clear(); p.fullRunShareObservations.Clear();
        for (int i = 0; i < 100; i++) p.RecordFullRunShareEvent("repeat", 7, 1, "");
        Assert(p.shareLogs.Count == 4, "share repeated events bounded");
        p.shareLogs.Clear(); p.fullRunShareObservations.Clear();
        for (int i = 0; i < 100; i++) p.RecordFullRunShareEvent("many", i, 1, "");
        Assert(p.shareLogs.Count == 64 && p.fullRunShareObservations.Count == 64, "share event identities bounded");
        Assert(p.fullRunShareObservations.ContainsKey("2:many:0"), "client share diagnostic uses client world");
        p.shareLogs.Clear(); p.fullRunShareObservations.Clear(); p.FullRunMode = false;
        p.RecordFullRunShareEvent("inactive", 7, 1, "");
        Assert(p.shareLogs.Count == 0, "no share diagnostics outside full run");
        instance = null;
    }
    private static void TestShareLayouts()
    {
        Random random = new Random(20261005);
        for (int layout=0; layout<64; layout++)
        {
            Vector2 ground = new Vector2(random.Next(-500,501) + random.Next(16)/16f,
                random.Next(-500,501) + random.Next(16)/16f);
            Vector2 offset = new Vector2(random.Next(-4,5)/16f,random.Next(-4,5)/16f);
            RealPlayProbe probe = new RealPlayProbe();
            probe.combatPlayer.CenterPosition=ground+new Vector2(4,0);
            probe.combatPlayer.specRigidbody.hitboxOffset=offset;
            probe.shareFloorGoals=new System.Collections.Generic.List<Vector2>();
            bool hasInnerStand=false;
            for (int x=-3; x<=3; x++)
                for (int y=-3; y<=3; y++)
                {
                    Vector2 point=new Vector2((float)Math.Floor(ground.x)+x+.5f,
                        (float)Math.Floor(ground.y)+y+.5f);
                    float distance=Vector2.Distance(point+offset,ground);
                    if (random.Next(4)==0 || (layout%4==0 && distance<=2.1f)) continue;
                    probe.shareFloorGoals.Add(point);
                    hasInnerStand |= distance<=1.8f;
                }
            Vector2 chosen=Vector2.zero;
            bool rejected=false;
            try { chosen=probe.FullRunShareWalkGoal(new RoomHandler(),ground,offset); }
            catch (InvalidOperationException) { rejected=true; }
            Assert(rejected != hasInnerStand, "layout accepts exactly when an inner native stand exists: " + layout);
            if (hasInnerStand)
            {
                Assert(probe.shareFloorGoals.Contains(chosen) && Vector2.Distance(chosen+offset,ground)<=1.8f,
                    "layout stand belongs to native goals and reserves tolerance: " + layout);
                Assert(RunShareSettle(probe,ground)>=.5f
                    && Vector2.Distance(probe.combatPlayer.specRigidbody.GetUnitCenter(ColliderType.HitBox),ground)<=2f,
                    "layout sender walks and settles with its actual center offset: " + layout);
            }
        }
    }
    private static void TestCoopRouteSelection()
    {
        RealPlayProbe probe = new RealPlayProbe();
        RoomHandler boss = new RoomHandler();
        boss.area.PrototypeRoomCategory = PrototypeDungeonRoom.RoomCategory.BOSS;
        boss.area.PrototypeRoomBossSubcategory = PrototypeDungeonRoom.RoomBossSubCategory.FLOOR_BOSS;
        foreach (string scene in new[] { "tt_castle", "tt5", "tt_mines" })
        {
            probe.fullRunStage = new FullRunStage { scene=scene };
            probe.FullRunRouteName = "Mainline";
            Assert(probe.FullRunCoopRoomPending(boss), "Mainline rescue scene selected: " + scene);
            probe.fullRunCoopRooms.Add(scene);
            Assert(!probe.FullRunCoopRoomPending(boss), "completed rescue scene not repeated: " + scene);
            probe.fullRunCoopRooms.Clear();
            probe.FullRunRouteName = "Abbey";
            Assert(!probe.FullRunCoopRoomPending(boss), "Abbey has no scripted downing: " + scene);
        }
        probe.FullRunRouteName = "Mainline";
        foreach (string scene in new[] { "tt_sewer", "tt_cathedral", "tt_catacombs", "tt_forge" })
        {
            probe.fullRunStage = new FullRunStage { scene=scene };
            Assert(!probe.FullRunCoopRoomPending(boss), "unassigned rescue scene excluded: " + scene);
        }
        probe.fullRunStage = new FullRunStage { scene="tt5" };
        probe.roles = new[] { "A", "B", "C" };
        Assert(!probe.FullRunCoopRoomPending(boss), "rescue scenarios require two roles");
        probe.roles = new[] { "A", "B" };
        boss.area.PrototypeRoomBossSubcategory = PrototypeDungeonRoom.RoomBossSubCategory.MINI_BOSS;
        Assert(!probe.FullRunCoopRoomPending(boss), "miniboss excluded");
        boss.area.PrototypeRoomBossSubcategory = PrototypeDungeonRoom.RoomBossSubCategory.FLOOR_BOSS;
        boss.area.PrototypeRoomCategory = PrototypeDungeonRoom.RoomCategory.NORMAL;
        Assert(!probe.FullRunCoopRoomPending(boss), "ordinary room excluded");
        Assert(!probe.FullRunCoopRoomPending(null), "missing room excluded");
        probe.fullRunStage = null;
        Assert(!probe.FullRunCoopRoomPending(boss), "missing stage excluded");
    }
    private static void TestArrivalShareSite()
    {
        DungeonData data = new DungeonData();
        RoomHandler room = new RoomHandler();
        for (int x=0; x<16; x++)
            for (int y=0; y<16; y++)
                data.cells[x,y] = new CellData { type=CellType.FLOOR, parentRoom=room };
        Bounds bounds = new Bounds { min=new Vector3(5.25f,5.25f), max=new Vector3(6.75f,6.75f) };
        Assert(FullRunArrivalShareSite(data,room,bounds), "arrival share clear floor");
        foreach (CellType type in new[] { CellType.WALL, CellType.PIT })
        {
            data.cells[6,6].type=type;
            Assert(!FullRunArrivalShareSite(data,room,bounds), "arrival share rejects nonfloor");
        }
        data.cells[6,6].type=CellType.FLOOR;
        foreach (int edge in new[] {3,9})
        {
            data.cells[edge,6].isOccupied=true;
            Assert(!FullRunArrivalShareSite(data,room,bounds), "arrival share horizontal approach margin");
            data.cells[edge,6].isOccupied=false;
            data.cells[6,edge].isOccupied=true;
            Assert(!FullRunArrivalShareSite(data,room,bounds), "arrival share vertical approach margin");
            data.cells[6,edge].isOccupied=false;
        }
        data.cells[5,5].parentRoom=new RoomHandler();
        Assert(!FullRunArrivalShareSite(data,room,bounds), "arrival share rejects foreign room");
        data.cells[5,5].parentRoom=room;
        data.topX=5; data.topY=5;
        Assert(!FullRunArrivalShareSite(data,room,bounds), "arrival share rejects top wall");
        data.topX=-1; data.invalidX=5; data.invalidY=5;
        Assert(!FullRunArrivalShareSite(data,room,bounds), "arrival share rejects invalid cell");
        data.invalidX=-1;
        Bounds invalid = bounds; invalid.min.x=0;
        Assert(!FullRunArrivalShareSite(data,room,invalid), "arrival share rejects outside map margin");
        foreach (float value in new[] {float.NaN, float.PositiveInfinity, float.NegativeInfinity})
            for (int component=0; component<4; component++)
            {
                invalid=bounds;
                if (component==0) invalid.min.x=value;
                if (component==1) invalid.min.y=value;
                if (component==2) invalid.max.x=value;
                if (component==3) invalid.max.y=value;
                Assert(!FullRunArrivalShareSite(data,room,invalid), "arrival share rejects nonfinite bounds");
            }
        invalid=bounds; invalid.max.x=invalid.min.x;
        Assert(!FullRunArrivalShareSite(data,room,invalid), "arrival share rejects empty width");
        invalid=bounds; invalid.max.y=invalid.min.y;
        Assert(!FullRunArrivalShareSite(data,room,invalid), "arrival share rejects empty height");
        invalid=bounds; invalid.max.x=invalid.min.x+8.1f;
        Assert(!FullRunArrivalShareSite(data,room,invalid), "arrival share rejects excessive width");
        invalid=bounds; invalid.max.y=invalid.min.y+8.1f;
        Assert(!FullRunArrivalShareSite(data,room,invalid), "arrival share rejects excessive height");
    }
    public static int Main()
    {
        try
        {
            RealPlayProbe bootstrap = new RealPlayProbe();
            bool initialized = false;
            try { bootstrap.InstallCombatProbe(); initialized = true; }
            catch (NullReferenceException) { }
            finally { if (bootstrap.combatTrace != null) bootstrap.combatTrace.Dispose(); }
            Assert(initialized && Harmony.sharedKeyPatched && bootstrap.mod == null,
                "Awake installs static sharing hook before mod instance assignment");
            TestShareObservation();
            TestShareSettle();
            TestShareLayouts();
            TestWaterAssets();
            TestWaterWalk();
            TestWaterMotion();
            TestCoopExposure();
            TestCoopRouteSelection();
            TestDowningPreparation();
            TestRescueShield();
            TestRescuedHealth();
            TestBossLifetime();
            TestRescue("f1-host-postboss",0,true);
            TestRescue("f2-host-incombat",0,false);
            TestRescue("f2-client-incombat",1,false);
            TestRescue("f3-client-postboss",1,true);
            for (int sender=0; sender<2; sender++)
            {
                FullRunShareEvidence row = new FullRunShareEvidence {
                    id=FullRunShareCases[sender],world=1,net=2+sender,item=10,sender=sender,recipient=1-sender,
                    shared=true,claimed=true,retired=true,senderUnchanged=true };
                Assert(FullRunSharePassed(row), "share valid");
                foreach (string name in new[] { "shared", "claimed", "retired", "senderUnchanged" })
                {
                    FieldInfo field=typeof(FullRunShareEvidence).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
                    field.SetValue(row,false); Assert(!FullRunSharePassed(row), "share " + name); field.SetValue(row,true);
                }
                row.recipient=sender; Assert(!FullRunSharePassed(row),"share recipient");
                row.recipient=1-sender; row.world=2; Assert(!FullRunSharePassed(row),"share floor");
                row.world=1; row.net=0; Assert(!FullRunSharePassed(row),"share identity");
            }
            Assert(FullRunWaterPassed(true,true,true,true,true,true,false,1),"water valid");
            for (int n=0; n<7; n++)
            {
                bool[] values={true,true,true,true,true,true,false}; values[n]=!values[n];
                Assert(!FullRunWaterPassed(values[0],values[1],values[2],values[3],values[4],values[5],values[6],1),"water guard " + n);
            }
            foreach (float distance in new[] {0f,.49f,float.NaN,float.PositiveInfinity})
                Assert(!FullRunWaterPassed(true,true,true,true,true,true,false,distance),"water distance");
            TestArrivalShareSite();
            Console.WriteLine("PASS checks=" + checks); return 0;
        }
        catch (Exception e) { Console.WriteLine(e.Message); return 1; }
    }
}
