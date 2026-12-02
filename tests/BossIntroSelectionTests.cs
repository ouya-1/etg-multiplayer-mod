using System;
using System.Collections.Generic;
using System.Reflection;

public class GameObject { public bool activeInHierarchy = true; }
public class Component
{
    public readonly Dictionary<Type, Component> components = new Dictionary<Type, Component>();
    public GameObject gameObject = new GameObject();
    public bool enabled = true;
    public T GetComponent<T>() where T : Component
    {
        Component value;
        return components.TryGetValue(typeof(T), out value) ? (T)value : null;
    }
}
public class HealthHaver { public bool IsBoss = true; public AIActor aiActor; public string overrideBossName; }
public class AIActor : Component
{
    public AIActor() { healthHaver.aiActor = this; }
    public string actorName = "native actor";
    public string GetActorName() { return actorName; }
    public RoomHandler ParentRoom;
    public HealthHaver healthHaver = new HealthHaver();
    public bool HasShadow;
    public GameObject ShadowObject;
}
public sealed class PortraitSlideSettings { public string bossNameString = "#CARD"; }
public class BossStatueController : Component { }
public static class StringTableManager
{
    public static string GetEnemiesString(string key) { return "localized:" + key; }
}
public class GenericIntroDoer : Component
{
    public bool SkipBossCard;
    public PortraitSlideSettings portraitSlideSettings = new PortraitSlideSettings();
    public enum TriggerType { PlayerEnteredRoom, BossTriggerZone }
    public TriggerType triggerType;
    private RoomHandler m_room;
    public GenericIntroDoer(RoomHandler room) { m_room = room; }
}
public class GatlingGullIntroDoer : Component { public PortraitSlideSettings portraitSlideSettings = new PortraitSlideSettings(); }
public class BulletBrosIntroDoer : Component
{
    private bool m_initialized;
    public void CompleteNativeInitialization() { m_initialized = true; }
}
public class ObjectVisibilityManager : Component
{
    public int reveals;
    public Action onReveal;
    public void ChangeToVisibility(RoomHandler.VisibilityStatus status)
    { reveals++; if (onReveal != null) onReveal(); }
}
public class RoomHandler
{
    public enum ActiveEnemyType { All }
    public enum VisibilityStatus { CURRENT }
    public List<AIActor> enemies = new List<AIActor>();
    public readonly List<GenericIntroDoer> intros = new List<GenericIntroDoer>();
    public List<AIActor> GetActiveEnemies(ActiveEnemyType type) { return enemies; }
    public List<T> GetComponentsAbsoluteInRoom<T>() where T : Component
    {
        var result = new List<T>();
        foreach (var intro in intros)
            if (intro != null && intro.gameObject.activeInHierarchy) result.Add((T)(Component)intro);
        return result;
    }
}
public partial class EtgMultiplayerPlugin
{
    public static EtgMultiplayerPlugin Instance;
    private bool sessionStarted;
    private bool IsClient;
    private int remoteRoomEntryDepth;
    private sealed class NativeRoomEntryScope { public bool remote; }
    private NativeRoomEntryScope activeNativeRoomEntry;
    private RoomHandler ownedArrivalRoom;
    private bool BossAssemblyOwnsArrival(RoomHandler room) { return room != null && room == ownedArrivalRoom; }
    private sealed class BossAssembly { public byte phase; public bool introPending; public RoomHandler room; public Component selectedIntro; }
    private BossAssembly testGate;
    private BossAssembly GetBossAssembly(RoomHandler room) { return testGate != null && testGate.room == room ? testGate : null; }
    private static readonly FieldInfo BossAssemblyIntroRoom = typeof(GenericIntroDoer)
        .GetField("m_room", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo BossTwinIntroInitialized = typeof(BulletBrosIntroDoer)
        .GetField("m_initialized", BindingFlags.Instance | BindingFlags.NonPublic);
    private static int checks, failures;
    private static void Check(bool value, string name)
    {
        checks++;
        if (!value) failures++;
        Console.WriteLine((value ? "PASS " : "FAIL ") + name);
    }
    private static GenericIntroDoer AddActor(RoomHandler room)
    {
        var actor = new AIActor { ParentRoom = room };
        var intro = new GenericIntroDoer(room);
        actor.components[typeof(GenericIntroDoer)] = intro;
        intro.components[typeof(AIActor)] = actor;
        room.enemies.Add(actor); room.intros.Add(intro);
        return intro;
    }
    private static void TwinReadinessChecks()
    {
        var room = new RoomHandler();
        var sibling = AddActor(room);
        var lead = AddActor(room);
        var twins = new BulletBrosIntroDoer();
        room.enemies[1].components[typeof(BulletBrosIntroDoer)] = twins;
        Check(FindAssembledBossIntro(room) == null,
            "twins cannot select sibling before native initialization");
        room.enemies.Reverse();
        Check(FindAssembledBossIntro(room) == null,
            "twins readiness is independent of enemy order");
        var independent = new GenericIntroDoer(room);
        room.intros.Add(independent);
        lead.enabled = false; sibling.enabled = false;
        Check(FindAssembledBossIntro(room) == null,
            "unready twins cannot fall back to independent intro");
        lead.enabled = true; sibling.enabled = true;
        twins.CompleteNativeInitialization();
        Check(FindAssembledBossIntro(room) == lead,
            "native initialized twins retain actor selection");
        twins.enabled = false;
        Check(FindAssembledBossIntro(room) == null,
            "disabled twins cannot run specific intro updates");
        twins.enabled = true; twins.gameObject.activeInHierarchy = false;
        Check(FindAssembledBossIntro(room) == null,
            "inactive twins cannot run specific intro updates");
        twins.gameObject.activeInHierarchy = true;
        room.enemies.Reverse();
        Check(FindAssembledBossIntro(room) == sibling,
            "ready twins do not change generic priority");
        room.enemies[1].components.Remove(typeof(BulletBrosIntroDoer));
        Check(FindAssembledBossIntro(room) == sibling,
            "ordinary multi-boss selection has no twin dependency");
        var unrelated = new RoomHandler();
        var ordinary = AddActor(unrelated);
        room.enemies[1].components[typeof(BulletBrosIntroDoer)] = new BulletBrosIntroDoer();
        Check(FindAssembledBossIntro(unrelated) == ordinary,
            "another room twins cannot hold ordinary intro");

        var hiddenRoom = new RoomHandler();
        var first = AddActor(hiddenRoom);
        var second = AddActor(hiddenRoom);
        first.triggerType = second.triggerType = GenericIntroDoer.TriggerType.BossTriggerZone;
        var hiddenTwins = new BulletBrosIntroDoer();
        hiddenRoom.enemies[0].components[typeof(BulletBrosIntroDoer)] = hiddenTwins;
        foreach (var actor in hiddenRoom.enemies)
        {
            actor.enabled = false; actor.HasShadow = true;
            var nativeActor = actor;
            actor.components[typeof(ObjectVisibilityManager)] = new ObjectVisibilityManager {
                onReveal = delegate { nativeActor.enabled = true; nativeActor.ShadowObject = new GameObject(); }
            };
        }
        Check(FindAssembledBossIntro(hiddenRoom) == null,
            "visibility preparation cannot commit uninitialized twins");
        Check(hiddenRoom.enemies.TrueForAll(a => a.enabled && a.ShadowObject != null),
            "unready twins still prepare both native visibility dependencies");
        Check(!((bool)BossTwinIntroInitialized.GetValue(hiddenTwins)),
            "visibility preparation does not forge native initialization");
        hiddenTwins.CompleteNativeInitialization();
        Check(FindAssembledBossIntro(hiddenRoom) == first,
            "native update can unblock previously hidden twins");
    }
    public static int Main()
    {
        TwinReadinessChecks();
        var room = new RoomHandler();
        var other = new RoomHandler();
        Check(FindAssembledBossIntro(room) == null, "empty room cannot commit");
        var root = new GenericIntroDoer(room);
        room.intros.Add(root);
        Check(FindAssembledBossIntro(room) == root, "room-owned intro without AIActor selected");
        room.enemies = null;
        Check(FindAssembledBossIntro(room) == root, "room-owned intro does not need enemy list");
        root.enabled = false;
        Check(FindAssembledBossIntro(room) == null, "disabled room intro rejected");
        root.enabled = true; root.gameObject.activeInHierarchy = false;
        Check(FindAssembledBossIntro(room) == null, "inactive room intro rejected");
        root.gameObject.activeInHierarchy = true;
        room.intros.Clear(); room.intros.Add(new GenericIntroDoer(other));
        Check(FindAssembledBossIntro(room) == null, "configured other room rejected even if spatial list contains it");
        room.intros.Clear(); room.intros.Add(new GenericIntroDoer(null));
        Check(FindAssembledBossIntro(room) == null, "unconfigured intro rejected");
        room.intros.Clear(); room.intros.Add(root); room.intros.Add(new GenericIntroDoer(room));
        Check(FindAssembledBossIntro(room) == null, "ambiguous independent intros fail closed");
        room.intros.Clear(); room.intros.Add(root); room.enemies = new List<AIActor>();
        var actorIntro = AddActor(room);
        Check(FindAssembledBossIntro(room) == actorIntro, "existing actor intro retains priority");
        var actor = room.enemies[0];
        room.intros.Remove(root); actor.enabled = false;
        Check(FindAssembledBossIntro(room) == null, "disabled actor cannot bypass through room fallback");
        actor.enabled = true; actor.HasShadow = true;
        Check(FindAssembledBossIntro(room) == null, "uninitialized shadow still rejected");
        actor.HasShadow = false; actor.healthHaver.IsBoss = false;
        Check(FindAssembledBossIntro(room) == null, "nonboss actor still rejected");
        actor.healthHaver.IsBoss = true;
        var gull = new GatlingGullIntroDoer();
        actor.components[typeof(GatlingGullIntroDoer)] = gull;
        Check(FindAssembledBossIntro(room) == gull, "Gatling Gull selection unchanged");
        actor.components.Remove(typeof(GatlingGullIntroDoer));
        var visibility = new ObjectVisibilityManager();
        actor.components[typeof(ObjectVisibilityManager)] = visibility;
        actorIntro.triggerType = GenericIntroDoer.TriggerType.BossTriggerZone;
        Check(FindAssembledBossIntro(room) == actorIntro && visibility.reveals == 1,
            "native trigger-zone visibility still initialized");
        Check(BossIntroRoom(root) == room && BossIntroRoom(actorIntro) == room,
            "room resolution covers independent and actor intros");
        Instance = null;
        Check(BossAssemblyIntroPrefix(root), "no plugin leaves native trigger alone");
        Instance = new EtgMultiplayerPlugin { sessionStarted = false, testGate = new BossAssembly { room = room } };
        Check(BossAssemblyIntroPrefix(root), "offline native trigger unchanged");
        Instance.sessionStarted = true;
        Check(!BossAssemblyIntroPrefix(root), "uncommitted independent intro blocked");
        Check(!BossAssemblyIntroPrefix(actorIntro), "uncommitted actor intro blocked");
        Check(BossAssemblyIntroPrefix(new GenericIntroDoer(other)), "unrelated room not blocked");
        Instance.testGate.phase = 2;
        Instance.testGate.introPending = true;
        Check(!BossAssemblyIntroPrefix(root), "terminal grace blocks duplicate native intro while host retry owns it");
        Instance.testGate.introPending = false;
        Check(BossAssemblyIntroPrefix(root), "committed room can start native intro");
        Instance.IsClient = true;
        Check(!BossAssemblyIntroPrefix(root), "client cannot execute a committed room-owned intro");
        Check(!BossAssemblyIntroPrefix(actorIntro), "client cannot execute a committed actor intro");
        Instance.IsClient = false;
        Instance.ownedArrivalRoom = room;
        Check(!RemoteBossWalkInGuard(root), "room-owned boarding suppresses second native walk-in");
        Check(!RemoteBossWalkInGuard(actorIntro), "actor boarding still suppresses second native walk-in");
        Check(RemoteBossWalkInGuard(new GenericIntroDoer(other)), "unowned room retains native walk-in");
        Instance.remoteRoomEntryDepth = 1;
        Check(!RemoteBossWalkInGuard(new GenericIntroDoer(other)), "remote entry still suppresses native walk-in");
        Instance.activeNativeRoomEntry = new NativeRoomEntryScope { remote = false };
        Check(RemoteBossWalkInGuard(new GenericIntroDoer(other)), "nested genuine native scope retains unowned walk-in");
        Check(!RemoteBossWalkInGuard(root), "nested genuine native scope still respects owned arrival");
        Instance.activeNativeRoomEntry.remote = true;
        Check(!RemoteBossWalkInGuard(new GenericIntroDoer(other)), "nested synthetic scope still blocks walk-in");
        Instance.activeNativeRoomEntry = null;
        Instance.sessionStarted = false;
        Check(RemoteBossWalkInGuard(root), "offline walk-in ignores multiplayer arrival ownership");
        Instance.sessionStarted = true; Instance.remoteRoomEntryDepth = 0;
        Instance.ownedArrivalRoom = null;
        var proxy = new AIActor { ParentRoom = room };
        var gate = new BossAssembly { phase = 2, room = room, selectedIntro = root };
        Check(BossStateIntro(proxy, gate) == root, "committed room-owned intro supplies boss state");
        Check(BossStateIntro(actor, gate) == actorIntro, "direct actor intro retains state priority");
        Check(BossStateIntro(proxy, null) == null, "no assembly does not invent an intro");
        gate.phase = 1;
        Check(BossStateIntro(proxy, gate) == null, "uncommitted room intro not broadcast");
        gate.phase = 2; gate.room = other;
        Check(BossStateIntro(proxy, gate) == null, "other assembly room not used");
        gate.room = room; gate.selectedIntro = new GenericIntroDoer(other);
        Check(BossStateIntro(proxy, gate) == null, "stale room binding not used");
        gate.selectedIntro = actorIntro;
        Check(BossStateIntro(proxy, gate) == null, "another actor intro is not a room intro");
        gate.selectedIntro = gull;
        Check(BossStateIntro(proxy, gate) == null, "gull state path remains separate");
        var portraitRoom = new RoomHandler();
        var shared = new GenericIntroDoer(portraitRoom) { enabled = false };
        portraitRoom.intros.Add(shared);
        Check(FindRoomBossPresentationIntro(portraitRoom) == shared, "disabled native room intro still provides metadata");
        shared.gameObject.activeInHierarchy = false;
        Check(FindRoomBossPresentationIntro(portraitRoom) == null, "inactive room object is not discoverable metadata");
        shared.gameObject.activeInHierarchy = true;
        Check(FindRoomBossPresentationIntro(null) == null, "missing presentation room rejected");
        portraitRoom.intros.Add(new GenericIntroDoer(other));
        Check(FindRoomBossPresentationIntro(portraitRoom) == shared, "foreign room metadata excluded");
        portraitRoom.intros.Add(new GenericIntroDoer(portraitRoom));
        Check(FindRoomBossPresentationIntro(portraitRoom) == null, "ambiguous room portrait rejected");
        portraitRoom.intros.RemoveAt(2);
        var metadataActorIntro = AddActor(portraitRoom);
        Check(FindRoomBossPresentationIntro(portraitRoom) == shared,
            "actor-owned portrait cannot make room metadata ambiguous");
        portraitRoom.intros.Remove(metadataActorIntro);
        var p = new EtgMultiplayerPlugin { testGate = new BossAssembly { room = portraitRoom, phase = 1 } };
        var statue = new AIActor(); // Unplaced replica intentionally has no ParentRoom or intro.
        Check(p.BossPortraitSettings(statue, portraitRoom) == null, "uncommitted room cannot present card");
        p.testGate.phase = 2;
        Check(p.BossPortraitSettings(statue, portraitRoom) == shared.portraitSlideSettings,
            "statue replica resolves committed room portrait");
        Check(p.testGate.selectedIntro == shared, "room portrait source cached on assembly");
        Check(p.BossPortraitSettings(statue, other) == null, "unrelated room cannot use cached portrait");
        shared.SkipBossCard = true;
        Check(p.BossPortraitSettings(statue, portraitRoom) == null, "room-owned SkipBossCard respected");
        shared.SkipBossCard = false;
        statue.components[typeof(GenericIntroDoer)] = actorIntro;
        Check(p.BossPortraitSettings(statue, portraitRoom) == actorIntro.portraitSlideSettings,
            "direct portrait retains priority");
        actorIntro.SkipBossCard = true;
        Check(p.BossPortraitSettings(statue, portraitRoom) == null, "direct SkipBossCard cannot fall back");
        statue.components.Remove(typeof(GenericIntroDoer)); statue.components[typeof(GatlingGullIntroDoer)] = gull;
        Check(p.BossPortraitSettings(statue, portraitRoom) == gull.portraitSlideSettings, "gull portrait unchanged");
        Check(p.BossPortraitSettings(null, portraitRoom) == null, "missing actor has no portrait");
        statue.components.Clear();
        Check(p.BossPortraitSettings(statue, null) == null, "missing room cannot supply a portrait");
        p.testGate = null;
        Check(p.BossPortraitSettings(statue, portraitRoom) == null, "missing assembly cannot supply a portrait");
        var named = new AIActor();
        var namedIntro = new GenericIntroDoer(room);
        named.components[typeof(GenericIntroDoer)] = namedIntro;
        named.healthHaver.overrideBossName = "#BAR";
        Check(p.BossHealthBarName(named.healthHaver, room) == "localized:#BAR",
            "native override wins over portrait title");
        named.healthHaver.overrideBossName = "";
        Check(p.BossHealthBarName(named.healthHaver, room) == named.actorName,
            "ordinary bar uses native actor name not portrait");
        namedIntro.SkipBossCard = true; named.healthHaver.overrideBossName = "#NO_CARD";
        Check(p.BossHealthBarName(named.healthHaver, room) == "localized:#NO_CARD",
            "skip card does not suppress native bar override");
        named.components.Clear(); named.components[typeof(GatlingGullIntroDoer)] = gull;
        named.healthHaver.overrideBossName = null;
        Check(p.BossHealthBarName(named.healthHaver, room) == named.actorName,
            "gull bar uses native actor name");
        p.testGate = new BossAssembly { room = portraitRoom, phase = 2, selectedIntro = shared };
        statue.components[typeof(BossStatueController)] = new BossStatueController();
        statue.healthHaver.overrideBossName = "#INDIVIDUAL";
        Check(p.BossHealthBarName(statue.healthHaver, portraitRoom) == "localized:#CARD",
            "statues retain native collective bar title");
        shared.SkipBossCard = true;
        Check(p.BossHealthBarName(statue.healthHaver, portraitRoom) == "localized:#CARD",
            "statue collective title independent of skipped card");
        shared.SkipBossCard = false;
        Check(p.BossHealthBarName(statue.healthHaver, other) == "localized:#INDIVIDUAL",
            "statue cannot use another room collective title");
        named.components.Clear();
        Check(p.BossHealthBarName(named.healthHaver, portraitRoom) == named.actorName,
            "ordinary actor cannot inherit room collective title");
        Check(p.BossHealthBarName(null, room) == null
            && p.BossHealthBarName(new HealthHaver(), room) == null, "missing health actor has no bar name");
        Console.WriteLine("checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
