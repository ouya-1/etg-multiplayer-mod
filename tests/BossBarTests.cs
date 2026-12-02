using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;

namespace UnityEngine { public static class Object { public static void Destroy(object value) { } } }
public struct IntVector2
{
    public int x, y;
    public static bool operator ==(IntVector2 a, IntVector2 b) { return a.x == b.x && a.y == b.y; }
    public static bool operator !=(IntVector2 a, IntVector2 b) { return !(a == b); }
    public override bool Equals(object other) { return other is IntVector2 && this == (IntVector2)other; }
    public override int GetHashCode() { return x ^ y; }
}
public struct Vector2 { public float x, y; public Vector3 ToVector3ZUp(float z) { return new Vector3(x, y, z); } }
public struct Vector3
{
    public float x, y, z;
    public Vector3(float a, float b, float c) { x = a; y = b; z = c; }
    public static implicit operator Vector3(Vector2 v) { return new Vector3(v.x, v.y, 0); }
}
public struct Color { }
public class Transform
{
    public Vector3 localScale, localPosition;
    public Transform Find(string name) { return null; }
    public T GetComponent<T>() where T : class { return null; }
}
public class Renderer { public bool enabled; }
public class tk2dBaseSprite
{
    public bool IsOutlineSprite;
    public Renderer renderer = new Renderer();
    public Transform transform = new Transform();
}
public class tk2dSprite : tk2dBaseSprite
{
    public float HeightOffGround;
    public Color color;
    public void UpdateZDepth() { }
}
public class ParticleSystem { public void Simulate(float dt, bool children, bool restart) { } }
public class RoomArea { public IntVector2 basePosition; }
public class RoomHandler { public RoomArea area = new RoomArea(); }
public class AIActor
{
    public Transform transform = new Transform();
    public tk2dSprite sprite;
    public HealthHaver healthHaver;
}
public class HealthHaver
{
    private static int next;
    private readonly int id = ++next;
    public int controller;
    public float maximum = 100, current = 100;
    public bool IsAlive { get { return current > 0; } }
    public int GetInstanceID() { return id; }
    public float GetMaxHealth() { return maximum; }
    public float GetCurrentHealth() { return current; }
    public void SetHealthMaximum(float value) { maximum = value; }
    public void ForceSetCurrentHealth(float value) { current = value; }
    public static implicit operator bool(HealthHaver health) { return health != null; }
}
public class Prefab
{
    public T GetComponent<T>() where T : new() { return new T(); }
}
public class SpriteParent { public Prefab AddPrefab(object source) { return new Prefab(); } }
public class dfSlicedSprite
{
    public SpriteParent Parent = new SpriteParent();
    public object gameObject = new object();
    public Vector3 RelativePosition;
    public bool IsVisible;
}
public partial class GameUIBossHealthController
{
    private readonly List<HealthHaver> m_healthHavers = new List<HealthHaver>();
    public readonly List<dfSlicedSprite> barSprites = new List<dfSlicedSprite> { new dfSlicedSprite() };
    private readonly List<float> m_cachedPercentHealths = new List<float> { 0 };
    private readonly List<bool> m_barsActive = new List<bool> { false };
    private int m_activeBarSprites;
    private dfSlicedSprite tankSprite = new dfSlicedSprite();
    public int titleWrites, portraits;
    public int Count { get { return m_healthHavers.Count; } }
    public float Fraction()
    {
        float result = 0;
        foreach (HealthHaver health in m_healthHavers)
            if (health != null) result += health.GetCurrentHealth() / health.GetMaxHealth() / barSprites.Count;
        return result;
    }
    public void SetBossName(string name) { titleWrites++; }
    private void UpdateBossHealth(dfSlicedSprite sprite, float percent) { }
    public object TriggerBossPortraitCR(PortraitSlideSettings settings) { portraits++; return null; }
    public void EndBossPortraitEarly() { }
}
public class PortraitSlideSettings { }
public class PlayerController { public RoomHandler CurrentRoom; }
public class CameraController { public Vector3 OverridePosition; public float OverrideZoomScale, CurrentZoomScale; }
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer = new PlayerController();
    public CameraController MainCameraController = new CameraController();
}
public class GameUIRoot
{
    public static GameUIRoot Instance = new GameUIRoot();
    public GameUIBossHealthController bossController = new GameUIBossHealthController();
    public GameUIBossHealthController bossController2 = new GameUIBossHealthController();
    public GameUIBossHealthController bossControllerSide = new GameUIBossHealthController();
}
public static class Time { public static float unscaledTime; }
public partial class EtgMultiplayerPlugin
{
    private bool sessionStarted = true, IsClient = true, clientBossIntro;
    private float bossPartsSendTimer, bossSendTimer, bossReceivedAt;
    private uint bossSequence;
    private string bossBarSignature = "";
    private long bossRootPinsSkipped, bossPortraitsShown;
    private readonly Dictionary<int, BossFrame> bossFrames = new Dictionary<int, BossFrame>();
    private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
    private readonly Dictionary<int, tk2dSprite> bossIntroSprites = new Dictionary<int, tk2dSprite>();
    private readonly Dictionary<int, ParticleSystem> bossIntroFeathers = new Dictionary<int, ParticleSystem>();
    private readonly HashSet<int> shownBossPortraits = new HashSet<int>();
    private readonly List<HealthHaver> bossScratchVisible = new List<HealthHaver>();
    private readonly StringBuilder bossScratchSignature = new StringBuilder();
    private readonly HashSet<int> bossScratchExtant = new HashSet<int>();
    private readonly List<int> bossScratchIntroIds = new List<int>();
    private class EnemyState { public AIActor actor; }
    private class BossFrame
    {
        public int id;
        public byte flags = 2, phase;
        public IntVector2 room;
        public float maximum = 100, health = 100, height, scale = 1, zoomTarget = 1, zoomCurrent = 1;
        public Vector2 spriteOffset, camera;
        public Color color;
    }
    private bool CanCreateEnemyDummies() { return true; }
    private void BroadcastBossParts() { }
    private void BroadcastBossChildren() { }
    private void BroadcastBossState() { }
    private void TickHostBossSync(float dt) { throw new NotSupportedException("Host publisher is outside the client boss bar fixture."); }
    private void ClearHostBossState() { }
    private void DrawBossIntroActors(BossFrame frame, AIActor actor) { }
    private void TrackGullFeatherPhase(BossFrame frame, AIActor actor) { }
    private void DestroyBossIntroActors(int id) { }
    private PortraitSlideSettings BossPortraitSettings(AIActor actor, RoomHandler room) { return null; }
    private string BossHealthBarName(HealthHaver health, RoomHandler room) { return "boss"; }
    private static GameUIBossHealthController BossController(HealthHaver health)
    {
        var ui = GameUIRoot.Instance;
        return ui == null ? null : health.controller == 1 ? ui.bossController2
            : health.controller == 2 ? ui.bossControllerSide : ui.bossController;
    }
    private int NetworkRoomKey(IntVector2 room) { return room.GetHashCode(); }
    private void BeginClientBossIntro() { clientBossIntro = true; }
    private void EndClientBossIntro() { clientBossIntro = false; }
    private void StartCoroutine(object routine) { }
    private void ClearBossDeathView() { }
    private void ClearBossChildren() { }
    private HealthHaver Add(int id, float hp, int controller)
    {
        var health = new HealthHaver { controller = controller };
        enemyStates[id] = new EnemyState { actor = new AIActor { healthHaver = health } };
        bossFrames[id] = new BossFrame { id = id, health = hp,
            room = GameManager.Instance.PrimaryPlayer.CurrentRoom.area.basePosition };
        bossReceivedAt = Time.unscaledTime;
        return health;
    }
    private static EtgMultiplayerPlugin Fresh()
    {
        GameUIRoot.Instance = new GameUIRoot();
        GameManager.Instance = new GameManager();
        GameManager.Instance.PrimaryPlayer.CurrentRoom = new RoomHandler();
        Time.unscaledTime = 0;
        return new EtgMultiplayerPlugin();
    }
    private static int checks;
    private static void Check(bool value, string name)
    {
        checks++;
        if (!value) throw new Exception("FAIL: " + name);
    }
    private static void CheckClose(float value, float expected, string name)
    {
        Check(Math.Abs(value - expected) < 0.0001f, name);
    }
    public static int Main()
    {
        try
        {
            for (int first = 1; first <= 2; first++)
            {
                var p = Fresh();
                var a = p.Add(1, 100, 0);
                var b = p.Add(2, 100, 0);
                p.TickBossSync(.1f);
                var ui = GameUIRoot.Instance.bossController;
                Check(ui.Count == 2 && ui.barSprites.Count == 2, "both twins registered");
                p.bossFrames[first].health = 40;
                p.TickBossSync(.1f);
                CheckClose(ui.Fraction(), .7f, "either first target decreases combined fraction");
                CheckClose((first == 1 ? a : b).current, 40, "frame updates damaged member");
                p.bossFrames.Remove(first);
                p.TickBossSync(.1f);
                Check(ui.barSprites.Count == 2, "first death retains native two-segment denominator");
                CheckClose(ui.Fraction(), .5f, "surviving full-health twin occupies half bar");
                p.bossFrames[3 - first].health = 60;
                p.TickBossSync(.1f);
                CheckClose(ui.Fraction(), .3f, "survivor damage keeps native scale");
                p.bossFrames[3 - first].health = 80;
                p.TickBossSync(.1f);
                CheckClose(ui.Fraction(), .4f, "authoritative enrage healing retains native scale");
                p.bossFrames.Clear();
                p.TickBossSync(.1f);
                Check(ui.Count == 0 && ui.barSprites.Count == 1, "last death clears all bars");
            }
            var probe = Fresh();
            var primary = probe.Add(1, 70, 0);
            probe.Add(2, 50, 1);
            probe.Add(3, 20, 2);
            probe.TickBossSync(.1f);
            CheckClose(GameUIRoot.Instance.bossController.Fraction(), .7f, "main controller isolated");
            CheckClose(GameUIRoot.Instance.bossController2.Fraction(), .5f, "secondary controller isolated");
            CheckClose(GameUIRoot.Instance.bossControllerSide.Fraction(), .2f, "vertical controller isolated");
            probe.bossFrames.Remove(2);
            probe.TickBossSync(.1f);
            Check(GameUIRoot.Instance.bossController2.Count == 0, "removed controller deregisters");
            CheckClose(GameUIRoot.Instance.bossController.Fraction(), .7f, "other controller removal preserves main");
            int titleWrites = GameUIRoot.Instance.bossController.titleWrites;
            probe.TickBossSync(.1f);
            Check(GameUIRoot.Instance.bossController.titleWrites == titleWrites, "unchanged set is idempotent");
            probe.enemyStates[1].actor.healthHaver.controller = 1;
            probe.TickBossSync(.1f);
            Check(GameUIRoot.Instance.bossController.Count == 0
                && GameUIRoot.Instance.bossController2.Count == 1, "routing change rebuilds unchanged signature");
            primary.controller = 0;
            probe.TickBossSync(.1f);
            GameUIRoot.Instance = new GameUIRoot();
            probe.TickBossSync(.1f);
            CheckClose(GameUIRoot.Instance.bossController.Fraction(), .7f, "recreated controller registers current health");
            probe.Add(4, 90, 0);
            probe.TickBossSync(.1f);
            Check(GameUIRoot.Instance.bossController.Count == 2, "late member registers");
            probe.enemyStates[1].actor.healthHaver = new HealthHaver();
            probe.TickBossSync(.1f);
            CheckClose(GameUIRoot.Instance.bossController.Fraction(), .8f, "replacement actor receives current frame");
            CheckClose(primary.current, 70, "replacement does not mutate old health");
            Time.unscaledTime = 4;
            probe.TickBossSync(.1f);
            Check(GameUIRoot.Instance.bossController.Count == 0, "expired frames clear bars");
            Time.unscaledTime = 0;
            probe.TickBossSync(.1f);
            Check(GameUIRoot.Instance.bossController.Count == 2, "fresh frames restore bars");
            probe.ClearBossState();
            Check(GameUIRoot.Instance.bossController.Count == 0, "world reset clears bars");
            probe.Add(5, 30, 0);
            probe.TickBossSync(.1f);
            CheckClose(GameUIRoot.Instance.bossController.Fraction(), .3f, "new world cannot inherit dead segments");
            var other = new RoomHandler();
            other.area.basePosition.x = 10;
            GameManager.Instance.PrimaryPlayer.CurrentRoom = other;
            probe.TickBossSync(.1f);
            Check(GameUIRoot.Instance.bossController.Count == 0, "other room cannot display old bar");
            var delayed = Fresh();
            delayed.Add(1, 45, 0);
            GameUIRoot.Instance = null;
            delayed.TickBossSync(.1f);
            GameUIRoot.Instance = new GameUIRoot();
            delayed.TickBossSync(.1f);
            CheckClose(GameUIRoot.Instance.bossController.Fraction(), .45f, "missing UI does not consume registration");
            var guarded = Fresh();
            guarded.Add(1, 40, 0);
            guarded.sessionStarted = false;
            guarded.TickBossSync(.1f);
            Check(GameUIRoot.Instance.bossController.Count == 0, "offline never mirrors boss bars");
            guarded.sessionStarted = true;
            guarded.IsClient = false;
            guarded.TickBossSync(.1f);
            Check(GameUIRoot.Instance.bossController.Count == 0, "host keeps native boss bars");
            guarded.IsClient = true;
            guarded.bossFrames[1].flags = 0;
            guarded.TickBossSync(.1f);
            Check(GameUIRoot.Instance.bossController.Count == 0, "authority visibility required");
            var multi = Fresh();
            for (int i = 1; i <= 4; i++) multi.Add(i, 100, 0);
            multi.TickBossSync(.1f);
            multi.bossFrames.Remove(1);
            multi.bossFrames.Remove(2);
            multi.TickBossSync(.1f);
            Check(GameUIRoot.Instance.bossController.barSprites.Count == 4, "four-member death retains four segments");
            CheckClose(GameUIRoot.Instance.bossController.Fraction(), .5f, "multiple removals preserve collective fraction");
            multi.bossFrames.Remove(3);
            multi.TickBossSync(.1f);
            CheckClose(GameUIRoot.Instance.bossController.Fraction(), .25f, "successive removal retains original denominator");
            multi.bossFrames[4].maximum = 200;
            multi.bossFrames[4].health = 100;
            multi.TickBossSync(.1f);
            CheckClose(GameUIRoot.Instance.bossController.Fraction(), .125f, "host maximum-health change reflected");
            var reordered = multi.bossFrames[4];
            multi.bossFrames.Clear();
            multi.bossFrames[4] = reordered;
            multi.TickBossSync(.1f);
            CheckClose(GameUIRoot.Instance.bossController.Fraction(), .125f, "unchanged membership keeps retired segments");
            Console.WriteLine("PASS checks=" + checks);
            return 0;
        }
        catch (Exception e) { Console.WriteLine(e.Message); return 1; }
    }
}
