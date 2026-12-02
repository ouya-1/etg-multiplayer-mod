using System;
using System.Collections.Generic;
using System.Reflection;
using EtgMultiplayer;
using UnityEngine;

public enum AKRESULT { AK_Success = 1 }
public static class AkSoundEngine
{
    public static bool Initialized;
    public static int StopAllCalls;
    public static bool IsInitialized() { return Initialized; }
    public static void StopAll(GameObject emitter) { StopAllCalls++; }
    public static AKRESULT GetPlayingIDsFromGameObject(GameObject emitter, ref uint count, uint[] ids)
    {
        count = 1;
        return AKRESULT.AK_Success;
    }
}

namespace UnityEngine
{
    public class Object
    {
        public static implicit operator bool(Object value) { return value != null; }
    }
    public class GameObject : Object
    {
        public string name = "fixture";
        public AIActor Actor;
        public T GetComponent<T>() where T : class { return Actor as T; }
    }
    public class MonoBehaviour : Object { public GameObject gameObject = new GameObject(); }
    public static class Time { public static float unscaledTime; }
}

namespace HarmonyLib
{
    public class HarmonyMethod
    {
        public HarmonyMethod(MethodInfo method) { }
    }
    public class Harmony
    {
        public void Patch(MethodInfo original, HarmonyMethod prefix = null, HarmonyMethod postfix = null) { }
    }
    public static class AccessTools
    {
        public static FieldInfo Field(Type type, string name)
        {
            return type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        }
        public static MethodInfo Method(Type type, string name, Type[] parameters)
        {
            return type.GetMethod(name, parameters);
        }
        public static MethodInfo Method(Type type, string name)
        {
            return type.GetMethod(name);
        }
        public static PropertyInfo Property(Type type, string name)
        {
            return type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        }
        public static Type TypeByName(string name) { return null; }
    }
}

namespace Dungeonator
{
    public class RoomHandler
    {
        public enum ActiveEnemyType { All, RoomClear }
        public enum VisibilityStatus { OBSCURED, VISIBLE }
        public class Position { public int x = 41, y = 27; }
        public class Area
        {
            public Position basePosition = new Position();
            public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory;
        }
        public Area area = new Area();
        public readonly List<AIActor> activeEnemies = new List<AIActor>();
        public VisibilityStatus visibility;
        private bool m_hasGivenReward;
        public List<AIActor> Actors { get { return activeEnemies; } }
        public bool Rewarded { get { return m_hasGivenReward; } set { m_hasGivenReward = value; } }
        public List<AIActor> GetActiveEnemies(ActiveEnemyType type) { return activeEnemies; }
    }
}

public class PrototypeDungeonRoom
{
    public enum RoomCategory { NORMAL, BOSS }
}

public class PlayerController { public Dungeonator.RoomHandler CurrentRoom; }

public class AIActor : UnityEngine.Object
{
    public GameObject gameObject = new GameObject();
    public Dungeonator.RoomHandler ParentRoom;
    public HealthHaver healthHaver;
    public AIActor(Dungeonator.RoomHandler room)
    {
        ParentRoom = room;
        gameObject.Actor = this;
        healthHaver = new HealthHaver { aiActor = this };
        room.Actors.Add(this);
    }
}

public class BraveBehaviour : MonoBehaviour
{
    public AIActor aiActor;
    public HealthHaver healthHaver { get { return (HealthHaver)this; } }
    public object specRigidbody;
}

public partial class HealthHaver : BraveBehaviour
{
    public bool IsBoss = true, IsAlive = true, HasHealthBar = true;
    public bool UsesVerticalBossBar, UsesSecondaryBossBar, forcePreventVictoryMusic;
}

public class GameUIBossHealthController
{
    public void DeregisterBossHealthHaver(HealthHaver health) { }
    public void DisableBossHealth() { }
}

public class GameUIRoot
{
    public static GameUIRoot Instance = new GameUIRoot();
    public GameUIBossHealthController bossController = new GameUIBossHealthController();
    public GameUIBossHealthController bossController2 = new GameUIBossHealthController();
    public GameUIBossHealthController bossControllerSide = new GameUIBossHealthController();
    public void TriggerBossKillCam(object target, object body) { }
}

public class DungeonFloorMusicController
{
    private bool m_isVictoryState;
    public bool FailNext;
    public int Calls, Normal, Direct, Calm, Victory;
    public string Audible = "floor";
    public GameObject LastEmitter;

    private void Apply()
    {
        Calls++;
        if (FailNext) { FailNext = false; throw new InvalidOperationException("native boundary refusal"); }
    }
    public void SwitchToBossMusic(string track, GameObject emitter)
    {
        Apply();
        m_isVictoryState = false;
        Normal++;
        Audible = track;
        LastEmitter = emitter;
        EtgMultiplayerPlugin.BossMusicSwitchedPostfix(track, emitter);
    }
    public void SwitchToDragunTwo()
    {
        Apply();
        Direct++;
        Audible = "Play_MUS_Boss_Theme_Dragun_02";
        EtgMultiplayerPlugin.BossMusicDragunTwoPostfix(this);
    }
    public void EndBossMusicNoVictory()
    {
        Apply();
        Calm++;
        Audible = "floor";
        EtgMultiplayerPlugin.BossMusicEndedPostfix(this);
    }
    public void EndBossMusic()
    {
        Apply();
        Victory++;
        Audible = "victory";
        m_isVictoryState = true;
        EtgMultiplayerPlugin.BossMusicEndedPostfix(this);
    }
}

public class GameManager
{
    public static GameManager Instance;
    public GameObject gameObject = new GameObject { name = "ManagerFixture" };
    public DungeonFloorMusicController DungeonMusicController = new DungeonFloorMusicController();
    public PlayerController PrimaryPlayer = new PlayerController();
    public bool IsLoadingLevel;
}

namespace EtgMultiplayer
{
    public static class WireProtocol { public const uint Magic = 0x4D475445; }
    public static class GunSoulResetWire
    {
        public struct Step { public short x, y; public bool reset, rewarded; }
    }
    public partial class EtgMultiplayerPlugin : MonoBehaviour
    {
        public static EtgMultiplayerPlugin Instance;
        private const byte ProtocolRevision = 255;
        public bool IsClient, hosting, sessionStarted = true;
        private bool verboseLogs = false;
        private int myFloor = 1, hostFloorCounter = 1;
        private sealed class EnemyState { public AIActor actor; }
        private static readonly FieldInfo GunSoulActiveEnemies = typeof(Dungeonator.RoomHandler)
            .GetField("activeEnemies", BindingFlags.Instance | BindingFlags.Public);
        private static readonly FieldInfo GunSoulRoomReward = typeof(Dungeonator.RoomHandler)
            .GetField("m_hasGivenReward", BindingFlags.Instance | BindingFlags.NonPublic);
        private sealed class GunSoulResetPlan
        {
            public bool running;
            public int stepCursor;
            public readonly List<GunSoulResetWire.Step> steps = new List<GunSoulResetWire.Step>();
        }
        private GunSoulResetPlan gunSoulReset;
        private readonly HashSet<Dungeonator.RoomHandler> gunSoulVisitedRooms
            = new HashSet<Dungeonator.RoomHandler>();
        private readonly List<int> silentRetiredEnemyIds = new List<int>();
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        public readonly List<byte[]> Sent = new List<byte[]>();
        public int BroadcastAttempts;
        private bool BroadcastWorldPacket(byte[] packet)
        {
            BroadcastAttempts++;
            if (!sessionStarted) return false;
            Sent.Add(packet);
            return true;
        }
        private void LogBoth(string text) { }
        public void Register(int id, AIActor actor) { enemyStates.Add(id, new EnemyState { actor = actor }); }
        public void BeginGunSoulReset(Dungeonator.RoomHandler room, bool visited)
        {
            gunSoulReset = new GunSoulResetPlan { running = true };
            if (visited) gunSoulVisitedRooms.Add(room);
        }
        public void FinishGunSoulResetModel() { gunSoulReset = null; }
    }
}

public static class BossMusicLifecycleTests
{
    private static int checks, failures;
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string Track = "Play_MUS_Boss_Theme_Beholster";

    private sealed class Peer
    {
        internal EtgMultiplayerPlugin Plugin;
        internal GameManager Manager = new GameManager();
        internal AIActor Actor = new AIActor(new Dungeonator.RoomHandler());
        internal DungeonFloorMusicController Music { get { return Manager.DungeonMusicController; } }
        internal Peer(bool client)
        {
            Plugin = new EtgMultiplayerPlugin { IsClient = client, hosting = !client };
            Plugin.Register(7, Actor);
        }
        internal void Activate()
        {
            EtgMultiplayerPlugin.Instance = Plugin;
            GameManager.Instance = Manager;
        }
        internal void Tick()
        {
            Activate();
            Call(Plugin, "TickBossMusic");
        }
        internal byte[] Publish()
        {
            int before = Plugin.Sent.Count;
            Time.unscaledTime += 3f;
            Tick();
            Require(Plugin.Sent.Count == before + 1, "source state did not publish");
            byte[] packet = Plugin.Sent[before];
            Require(BossMusicWire.Valid(packet, 255), "actual source produced invalid wire");
            return packet;
        }
        internal void Receive(byte[] packet, bool apply)
        {
            Activate();
            Require(BossMusicWire.Valid(packet, 255), "receive boundary rejects packet");
            Call(Plugin, "HandleBossMusic", packet);
            if (apply) Tick();
        }
        internal void Start()
        {
            Activate();
            Music.SwitchToBossMusic(Track, Actor.gameObject);
        }
        internal void End(bool victory)
        {
            Activate();
            if (victory) Actor.healthHaver.IsAlive = false;
            Actor.healthHaver.EndBossState(victory);
        }
    }

    private static object Call(object target, string method, params object[] arguments)
    {
        return target.GetType().GetMethod(method, Private).Invoke(target, arguments);
    }
    private static T Field<T>(object target, string name)
    {
        return (T)target.GetType().GetField(name, Private).GetValue(target);
    }
    private static void Require(bool condition, string reason)
    {
        if (!condition) throw new Exception(reason);
    }
    private static void Test(string name, Action action)
    {
        checks++;
        try { action(); Console.WriteLine("PASS " + name); }
        catch (Exception error) { failures++; Console.WriteLine("FAIL " + name + " :: " + error.GetBaseException().Message); }
    }

    private static void ResetAndRefight(string delivery)
    {
        Peer host = new Peer(false), client = new Peer(true);
        Dungeonator.RoomHandler bossRoom = host.Actor.ParentRoom;
        bossRoom.area.PrototypeRoomCategory = PrototypeDungeonRoom.RoomCategory.BOSS;
        bossRoom.visibility = Dungeonator.RoomHandler.VisibilityStatus.OBSCURED;
        host.Manager.PrimaryPlayer.CurrentRoom = bossRoom;
        host.Start();
        client.Receive(host.Publish(), true);
        Peer unvisited = new Peer(false);
        unvisited.Manager.PrimaryPlayer.CurrentRoom = new Dungeonator.RoomHandler();
        unvisited.Activate();
        unvisited.Plugin.BeginGunSoulReset(bossRoom, false);
        Require(!EtgMultiplayerPlugin.GunSoulRoomShouldReset(bossRoom), "unvisited obscured room unexpectedly reset");
        unvisited.Plugin.BeginGunSoulReset(bossRoom, true);
        bossRoom.Rewarded = true;
        Require(!EtgMultiplayerPlugin.GunSoulRoomShouldReset(bossRoom), "rewarded boss room unexpectedly reset");
        bossRoom.Rewarded = false;
        unvisited.Manager.PrimaryPlayer.CurrentRoom = bossRoom;
        Require(!EtgMultiplayerPlugin.GunSoulRoomShouldReset(bossRoom), "occupied room unexpectedly reset");
        host.Activate();
        host.Manager.PrimaryPlayer.CurrentRoom = new Dungeonator.RoomHandler();
        host.Plugin.BeginGunSoulReset(bossRoom, true);
        Require(EtgMultiplayerPlugin.GunSoulRoomShouldReset(bossRoom), "visited obscured boss room not reset");
        foreach (AIActor actor in bossRoom.GetActiveEnemies(Dungeonator.RoomHandler.ActiveEnemyType.All).ToArray())
            if (actor.healthHaver.IsBoss && actor.healthHaver.IsAlive)
            {
                actor.healthHaver.EndBossState(false);
                actor.healthHaver.IsAlive = false;
                bossRoom.Actors.Remove(actor);
            }
        byte[] calm = host.Publish();
        Require(calm[5] == BossMusicWire.Stopped && calm[6] == 0 && host.Music.Calm == 1,
            "single living boss reset did not reach NoVictory");
        client.Receive(calm, true);
        Require(client.Music.Calm == 1, "client did not establish calm terminal");
        host.Plugin.FinishGunSoulResetModel();
        host.Actor = new AIActor(bossRoom);
        host.Manager.PrimaryPlayer.CurrentRoom = bossRoom;
        host.Start();
        byte[] play = host.Publish();
        Require(play[5] == BossMusicWire.Playing && BossMusicWire.ReadName(play) == Track,
            "restart must publish play before final stop");
        int clientCalls = client.Music.Calls;
        if (delivery == "loading")
        {
            client.Manager.IsLoadingLevel = true;
            client.Receive(play, true);
            Require(Field<bool>(client.Plugin, "bossMusicClientPending"), "loading consumed pending play");
        }
        else if (delivery == "same-pump") client.Receive(play, false);
        host.End(true);
        byte[] victory = host.Publish();
        Require(victory[5] == BossMusicWire.Stopped && victory[6] == BossMusicWire.FlagVictory
            && host.Music.Victory == 1 && Field<int>(host.Plugin, "bossMusicStops") == 2,
            "host must publish two distinct stops separated by a real start");
        client.Receive(victory, delivery != "loading");
        if (delivery == "loading")
        {
            Require(client.Music.Calls == clientCalls, "loading applied pending terminal");
            client.Manager.IsLoadingLevel = false;
            client.Tick();
        }
        Require(client.Music.Victory == 1 && client.Music.Audible == "victory",
            "victory-only terminal change suppressed after " + delivery);
        Require(client.Music.Calls == clientCalls + 1, "intermediate play was unexpectedly applied");
        client.Receive(host.Publish(), true);
        Require(client.Music.Calls == clientCalls + 1, "victory heartbeat replayed");
        client.Receive(play, true);
        Require(client.Music.Calls == clientCalls + 1, "late old play rolled back victory");
    }

    private static void Retry(string mode)
    {
        Peer host = new Peer(false), client = new Peer(true);
        host.Start();
        if (mode == "direct") { host.Activate(); host.Music.SwitchToDragunTwo(); }
        else if (mode == "calm") host.End(false);
        else if (mode == "victory") host.End(true);
        byte[] packet = host.Publish();
        client.Music.FailNext = true;
        client.Receive(packet, true);
        Require(client.Music.Calls == 1 && !Field<bool>(client.Plugin, "clientBossMusicHasApplied")
            && !Field<bool>(client.Plugin, "bossMusicApplying"), "native exception cached as success");
        client.Receive(host.Publish(), true);
        Require(client.Music.Calls == 2 && Field<bool>(client.Plugin, "clientBossMusicHasApplied"),
            "new same-state snapshot did not retry");
        client.Receive(host.Publish(), true);
        Require(client.Music.Calls == 2, "successful retry is not idempotent");
    }

    public static int Main(string[] args)
    {
        foreach (string delivery in new[] { "dropped", "same-pump", "loading" })
        {
            string selected = delivery;
            Test("reset-refight-victory-" + selected, delegate { ResetAndRefight(selected); });
        }
        foreach (string mode in new[] { "normal", "direct", "calm", "victory" })
        {
            string selected = mode;
            Test("native-failure-retry-" + selected, delegate { Retry(selected); });
        }
        Test("gold-same-frame-replacement-reapplies-same-track-on-new-owner", delegate {
            Peer host = new Peer(false), client = new Peer(true);
            host.Start();
            client.Receive(host.Publish(), true);
            Require(client.Music.Calls == 1 && client.Music.LastEmitter == client.Actor.gameObject,
                "phase1 must apply on initial boss replica");
            AIActor hostAdv = new AIActor(host.Actor.ParentRoom);
            AIActor clientAdv = new AIActor(client.Actor.ParentRoom);
            host.Plugin.Register(101, hostAdv);
            client.Plugin.Register(101, clientAdv);
            // Same-frame ConvertToGold: SwitchToDragunTwo immediately superseded by AdvancedDraGun SwitchToBossMusic
            // carrying the same track name on owner 101 before TickBossMusic publishes.
            host.Activate();
            host.Music.SwitchToDragunTwo();
            host.Actor = hostAdv;
            host.Start();
            client.Receive(host.Publish(), true);
            Require(client.Music.Calls == 2 && client.Music.LastEmitter == clientAdv.gameObject,
                "same-track replacement with new owner must re-apply on new replica");
            client.Receive(host.Publish(), true);
            Require(client.Music.Calls == 2, "subsequent heartbeat on same new owner must stay idempotent");
        });
        Test("lich-three-phase-and-end-times-route-through-0xcf", delegate {
            Peer host = new Peer(false), client = new Peer(true);
            host.Start();
            client.Receive(host.Publish(), true);
            Require(client.Music.Calls == 1, "phase1 start");
            // Lich phase 1 death -> Play_MUS_Lich_Transition_01
            host.Activate();
            EtgMultiplayerPlugin.BossMusicLichTransitionPostfix(null);
            byte[] pTrans = host.Publish();
            Require(BossMusicWire.ReadName(pTrans) == "Play_MUS_Lich_Transition_01", "transition track published");
            client.Receive(pTrans, true);
            Require(client.Music.Calls == 2, "client applied lich transition");
            // Megalich EndIntro -> Play_MUS_lich_phase_02
            AIActor hostMega = new AIActor(host.Actor.ParentRoom);
            AIActor clientMega = new AIActor(client.Actor.ParentRoom);
            host.Plugin.Register(202, hostMega);
            client.Plugin.Register(202, clientMega);
            host.Activate();
            EtgMultiplayerPlugin.BossMusicMegalichPostfix(new MonoBehaviour { gameObject = hostMega.gameObject });
            byte[] pMega = host.Publish();
            Require(BossMusicWire.ReadName(pMega) == "Play_MUS_lich_phase_02", "megalich track published");
            client.Receive(pMega, true);
            Require(client.Music.Calls == 3 && client.Music.LastEmitter == clientMega.gameObject, "client applied megalich");
            // Megalich death -> Play_MUS_Lich_Transition_02
            host.Activate();
            EtgMultiplayerPlugin.BossMusicMegalichTransitionPostfix();
            byte[] pTrans2 = host.Publish();
            Require(BossMusicWire.ReadName(pTrans2) == "Play_MUS_Lich_Transition_02", "transition2 track published");
            client.Receive(pTrans2, true);
            Require(client.Music.Calls == 4, "client applied megalich transition");
            // Infinilich EndIntro -> Play_MUS_Lich_Phase_03
            AIActor hostInf = new AIActor(host.Actor.ParentRoom);
            AIActor clientInf = new AIActor(client.Actor.ParentRoom);
            host.Plugin.Register(203, hostInf);
            client.Plugin.Register(203, clientInf);
            host.Activate();
            EtgMultiplayerPlugin.BossMusicInfinilichPostfix(new MonoBehaviour { gameObject = hostInf.gameObject });
            byte[] pInf = host.Publish();
            Require(BossMusicWire.ReadName(pInf) == "Play_MUS_Lich_Phase_03", "infinilich track published");
            client.Receive(pInf, true);
            Require(client.Music.Calls == 5 && client.Music.LastEmitter == clientInf.gameObject, "client applied infinilich");
            // EndTimes music
            host.Activate();
            EtgMultiplayerPlugin.BossMusicEndTimesPostfix(host.Music);
            byte[] pEnd = host.Publish();
            Require(BossMusicWire.ReadName(pEnd) == "Play_MUS_Space_Intro_01", "endtimes track published");
            client.Receive(pEnd, true);
            Require(client.Music.Calls == 6, "client applied endtimes");
        });
        Test("gold-live-replacement-prevents-no-victory", delegate {
            Peer host = new Peer(false), client = new Peer(true);
            host.Start();
            client.Receive(host.Publish(), true);
            host.Activate(); host.Music.SwitchToDragunTwo();
            byte[] direct = host.Publish();
            client.Receive(direct, true);
            AIActor replacement = new AIActor(host.Actor.ParentRoom);
            host.End(false);
            Require(host.Music.Calm == 0 && Field<int>(host.Plugin, "bossMusicStops") == 0,
                "live registered boss must block original body stop");
            host.Actor.ParentRoom.Actors.Remove(host.Actor);
            host.Actor = replacement;
            host.Start(); client.Receive(host.Publish(), true);
            host.End(true); client.Receive(host.Publish(), true);
            Require(client.Music.Direct == 1 && client.Music.Calm == 0 && client.Music.Victory == 1,
                "normal gold path unexpectedly required NoVictory");
        });
        Test("consecutive-host-stop-is-not-a-source", delegate {
            Peer host = new Peer(false);
            host.Start(); host.End(false); host.Publish();
            host.End(true);
            byte[] repeated = host.Publish();
            Require(repeated[6] == 0 && Field<int>(host.Plugin, "bossMusicStops") == 1,
                "host guard must ignore stop without intervening play");
        });
        Test("ordinary-duplicates-and-owner-emitter", delegate {
            Peer host = new Peer(false), client = new Peer(true);
            host.Start();
            byte[] packet = host.Publish();
            Require(BitConverter.ToUInt16(packet, 12) == 7 && BitConverter.ToInt32(packet, 16) == 41,
                "host source identity not carried");
            client.Receive(packet, true);
            client.Receive(packet, true);
            client.Receive(host.Publish(), true);
            Require(client.Music.Calls == 1 && client.Music.LastEmitter == client.Actor.gameObject,
                "normal duplicate replayed or owner emitter lost");
        });
        Test("clear-then-same-victory-is-applied", delegate {
            Peer host = new Peer(false), client = new Peer(true);
            host.Start(); host.End(true); client.Receive(host.Publish(), true);
            Call(client.Plugin, "ClearBossMusicState");
            client.Receive(host.Publish(), true);
            Require(client.Music.Victory == 2, "cleared client retained applied terminal");
        });
        if (Array.IndexOf(args, "--victory-only") < 0)
        {
            foreach (bool openLobby in new[] { false, true })
            {
                Test(openLobby ? "pre-run-host-does-not-publish" : "solo-does-not-publish", delegate {
                    var peer = new Peer(false);
                    peer.Plugin.hosting = openLobby;
                    peer.Plugin.sessionStarted = false;
                    peer.Start();
                    for (int i = 0; i < 3; i++) { Time.unscaledTime += 0.5f; peer.Tick(); }
                    peer.Music.SwitchToDragunTwo(); peer.Tick();
                    peer.End(false); peer.Tick(); Time.unscaledTime += 2f; peer.Tick();
                    Require(peer.Music.Normal == 1 && peer.Music.Direct == 1 && peer.Music.Calm == 1,
                        "local controller calls must stay native");
                    Require(peer.Plugin.BroadcastAttempts == 0 && peer.Plugin.Sent.Count == 0
                        && Field<uint>(peer.Plugin, "bossMusicSequence") == 0
                        && Field<int>(peer.Plugin, "bossMusicStarts") == 0 && Field<int>(peer.Plugin, "bossMusicStops") == 0,
                        "outside active run: broadcast attempts=" + peer.Plugin.BroadcastAttempts + ", accepted=" + peer.Plugin.Sent.Count);
                    peer.Plugin.hosting = true;
                    peer.Plugin.sessionStarted = true;
                    peer.Tick();
                    Require(peer.Plugin.Sent.Count == 0, "fresh run must not publish pre-run music");
                    peer.Start();
                    Require(BossMusicWire.ReadName(peer.Publish()) == Track, "active host publishes its new selection");
                });
            }
        }
        Console.WriteLine("BOSS_MUSIC_LIFECYCLE checks=" + checks + " failures=" + failures
            + " nativeUnityExecution=false");
        return failures == 0 ? 0 : 1;
    }
}
