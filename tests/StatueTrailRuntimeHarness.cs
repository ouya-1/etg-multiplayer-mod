using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using EtgMultiplayer;

// Reflection harness for the private statue-trail runtime surface (r87, WORLD-point
// revision).  It drives the same private entry points the product does
// (HandleStatueTrail -> chunk reassembly -> replay -> DrawStatueTrail) so the test
// exercises the shipped code, not a re-implementation.
internal sealed class StatueTrailHarness
{
    public readonly EtgMultiplayerPlugin Plugin = new EtgMultiplayerPlugin();
    public int Errors { get { return (int)Field("statueTrailErrors").GetValue(Plugin); } }
    public int PendingOwners { get { return ((IDictionary)Field("statueTrailPending").GetValue(Plugin)).Count; } }
    public int ViewOwners { get { return ((IDictionary)Field("statueTrailViews").GetValue(Plugin)).Count; } }
    public void Tick(float now) { Method("TickStatueTrailClient").Invoke(Plugin, new object[] { now, Room() }); }
    public void Receive(byte[] packet) { Method("HandleStatueTrail").Invoke(Plugin, new object[] { packet }); }

    public StatueTrailWire.Frame SampleNative()
    {
        var states = (IDictionary)Field("enemyStates").GetValue(Plugin);
        object state = states[51];
        var actor = (AIActor)state.GetType().GetField("actor").GetValue(state);
        var controller = actor.GetComponent<BossStatueController>();
        var trail = controller.levelData[1].EyeTrailVFX.GetComponentInChildren<TrailRenderer>(true);
        trail.positions.Add(new Vector3(1, 2, -20));
        trail.positions.Add(new Vector3(2, 3, -20));
        StatueTrailResources.Node[] nodes; bool visible;
        if (!StatueTrailResources.Sample(controller, out nodes, out visible)) throw new Exception("Native sample failed");
        var type = typeof(EtgMultiplayerPlugin).GetNestedType("StatueTrailOwner", BindingFlags.NonPublic);
        object owner = Activator.CreateInstance(type);
        type.GetField("level").SetValue(owner, (byte)1);
        Field("statueTrailSequence").SetValue(Plugin, 1u);
        return (StatueTrailWire.Frame)Method("BuildStatueTrailFrame").Invoke(Plugin, new object[] { 51, owner, nodes, visible });
    }

    public static StatueTrailHarness Client()
    {
        StatueTrailHarness harness = new StatueTrailHarness();
        harness.Plugin.IsClient = true;
        harness.Plugin.sessionStarted = true;
        harness.Plugin.ready = true;
        harness.Plugin.myFloor = 7;
        harness.SeedActor(51);
        return harness;
    }

    // Seeds enemyStates[id] with a live actor that already carries an authored
    // BossStatueController (levelData[1].EyeTrailVFX = a LEVEL-0 authored pure trail
    // tree, levelData[2] = a LEVEL-1 tree), so the client draw path can admit the
    // authored prefab exactly as in production.
    private void SeedActor(int id)
    {
        AIActor actor = new GameObject("actor-" + id).AddComponent<AIActor>();
        BossStatueController controller = actor.gameObject.AddComponent<BossStatueController>();
        controller.levelData.Add(new BossStatueController.LevelData());
        controller.levelData.Add(new BossStatueController.LevelData { EyeTrailVFX = Authored("trail mix") });
        controller.levelData.Add(new BossStatueController.LevelData { EyeTrailVFX = Authored("trail mix") });
        controller.levelData.Add(new BossStatueController.LevelData());
        controller.FixtureSetLevel(1);
        controller.FixtureSetEyeVfx(controller.levelData[1].EyeTrailVFX);
        var stateType = typeof(EtgMultiplayerPlugin).GetNestedType("EnemyState", BindingFlags.NonPublic);
        object state = Activator.CreateInstance(stateType);
        stateType.GetField("actor").SetValue(state, actor);
        stateType.GetField("floor").SetValue(state, 7);
        stateType.GetField("visible").SetValue(state, true);
        var states = (IDictionary)Field("enemyStates").GetValue(Plugin);
        states[id] = state;
    }

    private static GameObject Authored(string childName)
    {
        GameObject root = new GameObject("EyeTrailVFX");
        // The authored EyeTrailVFX for a level carries several 'trail mix' children;
        // this fixture mirrors that shape so multi-node snapshots can be drawn.
        AddAuthoredChild(root, childName, 1.75f, 2.9375f);
        AddAuthoredChild(root, "trail mix 1", 2.625f, 2.5f);
        AddAuthoredChild(root, "trail mix 2", 2.25f, 3.0625f);
        AddAuthoredChild(root, "trail mix 3", 2.0f, 2.75f);
        return root;
    }

    private static void AddAuthoredChild(GameObject root, string childName, float x, float y)
    {
        GameObject child = new GameObject(childName);
        child.transform.SetParent(root.transform);
        child.transform.localPosition = new Vector3(x, y, 3.6875f);
        TrailRenderer tr = child.AddComponent<TrailRenderer>();
        tr.sharedMaterial = new Material { name = "BossStatueEyeTrailMaterial" };
    }

    public bool ViewVisible
    {
        get
        {
            var views = (IDictionary)Field("statueTrailViews").GetValue(Plugin);
            foreach (object value in views.Values)
            {
                GameObject staging = (GameObject)value.GetType().GetField("staging").GetValue(value);
                if (staging != null) return staging.activeInHierarchy;
            }
            return false;
        }
    }

    // The single live view LineRenderer the client authored from the wire world points.
    public LineRenderer FirstTrail()
    {
        var views = (IDictionary)Field("statueTrailViews").GetValue(Plugin);
        foreach (object value in views.Values)
        {
            var trails = (IDictionary)value.GetType().GetField("trails").GetValue(value);
            foreach (object trail in trails.Values) return (LineRenderer)trail;
        }
        return null;
    }

    public GameObject FirstStaging()
    {
        var views = (IDictionary)Field("statueTrailViews").GetValue(Plugin);
        foreach (object value in views.Values)
        {
            GameObject staging = (GameObject)value.GetType().GetField("staging").GetValue(value);
            if (staging != null) return staging;
        }
        return null;
    }

    // How many of the seated line renderers are actually enabled (drawn) on the single
    // live view - used to prove unnamed ids are never drawn.
    public int EnabledTrailCount()
    {
        var views = (IDictionary)Field("statueTrailViews").GetValue(Plugin);
        foreach (object value in views.Values)
        {
            var trails = (IDictionary)value.GetType().GetField("trails").GetValue(value);
            int enabled = 0;
            foreach (object trail in trails.Values)
                if (trail != null && ((LineRenderer)trail).enabled) enabled++;
            return enabled;
        }
        return 0;
    }

    // The staging parent must hang off the actor transform (the client never detaches at
    // a world origin), but it applies NO extra offset - the world points are absolute.
    public bool StagingParentIsActor
    {
        get
        {
            var views = (IDictionary)Field("statueTrailViews").GetValue(Plugin);
            foreach (object value in views.Values)
            {
                GameObject staging = (GameObject)value.GetType().GetField("staging").GetValue(value);
                AIActor actor = (AIActor)value.GetType().GetField("actor").GetValue(value);
                if (staging != null && actor != null)
                    return ReferenceEquals(staging.transform.parent, actor.transform);
            }
            return false;
        }
    }

    public int ReplayOwners
    {
        get
        {
            object replay = Field("statueTrailReplay").GetValue(Plugin);
            return (int)replay.GetType().GetProperty("Count").GetValue(replay, null);
        }
    }

    public void Clear()
    {
        Method("ClearStatueTrailGlow").Invoke(Plugin, null);
    }

    // Feeds one whole snapshot (possibly several chunks) then drives the client draw.
    public void Handle(StatueTrailWire.Frame frame)
    {
        byte[][] packets = StatueTrailWire.Encode(frame, WireProtocol.Revision);
        if (packets == null) throw new InvalidOperationException("encode failed");
        for (int i = 0; i < packets.Length; i++) Method("HandleStatueTrail").Invoke(Plugin, new object[] { packets[i] });
        Method("TickStatueTrailClient").Invoke(Plugin, new object[] { Time.unscaledTime + 0.01f, Room() });
    }

    // Feeds a single already-encoded chunk (used to test lost / partial snapshots).
    public void HandleRaw(byte[] packet)
    {
        Method("HandleStatueTrail").Invoke(Plugin, new object[] { packet });
        Method("TickStatueTrailClient").Invoke(Plugin, new object[] { Time.unscaledTime + 0.01f, Room() });
    }

    private static Dungeonator.RoomHandler Room() { return new Dungeonator.RoomHandler(); }

    private FieldInfo Field(string name)
    {
        FieldInfo info = typeof(EtgMultiplayerPlugin).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        if (info == null) throw new InvalidOperationException("fixture field missing: " + name);
        return info;
    }
    private MethodInfo Method(string name)
    {
        MethodInfo info = typeof(EtgMultiplayerPlugin).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic);
        if (info == null) throw new InvalidOperationException("fixture method missing: " + name);
        return info;
    }
}

// Drives AdmitStatueTrailResource directly to prove the pure-tree gate fires BEFORE
// anything is instantiated.
internal static class StatueTrailViewAccessor
{
    private static void Check(bool value, string name)
    { StatueTrailRuntimeReport.Record(value, name); }
    public static void CheckPureTreeAccepted() { Check(Admit(true, false), "pure trail tree admitted"); }
    public static void CheckScriptTreeRefused() { Check(!Admit(false, true), "script-bearing tree refused"); }
    public static void CheckColliderTreeRefused() { Check(!Admit(false, false, true), "collider-bearing tree refused"); }

    private static bool Admit(bool pure, bool withScript, bool withCollider = false)
    {
        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
        AIActor actor = new GameObject("actor").AddComponent<AIActor>();
        BossStatueController controller = actor.gameObject.AddComponent<BossStatueController>();
        controller.levelData.Add(new BossStatueController.LevelData { EyeTrailVFX = Authored(pure, withScript, withCollider) });
        var viewType = typeof(EtgMultiplayerPlugin).GetNestedType("StatueTrailView", BindingFlags.NonPublic);
        object view = Activator.CreateInstance(viewType);
        viewType.GetField("actor").SetValue(view, actor);
        MethodInfo admit = typeof(EtgMultiplayerPlugin).GetMethod("AdmitStatueTrailResource", BindingFlags.Instance | BindingFlags.NonPublic);
        int created = GameObject.Created;
        try { admit.Invoke(plugin, new object[] { view, (byte)0 }); return true; }
        catch (TargetInvocationException)
        {
            Check(GameObject.Created == created, "unsafe authored view refused before allocation");
            return false;
        }
    }

    private static GameObject Authored(bool pure, bool withScript, bool withCollider)
    {
        GameObject root = new GameObject("EyeTrailVFX");
        GameObject child = new GameObject("trail mix");
        child.transform.SetParent(root.transform);
        child.AddComponent<TrailRenderer>().sharedMaterial = new Material { name = "BossStatueEyeTrailMaterial" };
        if (withScript) child.AddComponent<MonoBehaviour>();
        if (withCollider) child.AddComponent<BoxCollider>();
        if (pure && !withScript && !withCollider) { }
        return root;
    }
}
