using System;
using System.Collections.Generic;
using System.Reflection;

public static class H1BossRoomLookup
{
    public static readonly Dictionary<Vector2, RoomHandler> rooms = new Dictionary<Vector2, RoomHandler>();
    public static RoomHandler GetAbsoluteRoom(this Vector2 position)
    {
        RoomHandler room;
        return rooms.TryGetValue(position, out room) ? room : null;
    }
}

public partial class EtgMultiplayerPlugin
{
    private readonly Dictionary<int, SpeculativeRigidbody> remoteTargetBodies = new Dictionary<int, SpeculativeRigidbody>();
    private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
    private readonly HashSet<int> hostTriggeredBossIntros = new HashSet<int>();
    private int difficultyClears;
    private void ClearDifficultyBossBindings() { difficultyClears++; }
    private sealed class EnemyState { public AIActor actor; }
    private static readonly FieldInfo GenericIntroIsRunningField = typeof(GenericIntroDoer).GetField("m_isRunning");
    private static readonly FieldInfo GenericIntroWalkInField = typeof(GenericIntroDoer).GetField("m_hasTriggeredWalkIn");
    private static int NetworkRoomKey(IntVector2 position) { return position.x; }

    private static void H1BossCases()
    {
        H1GatherCases();
        H1RemoteIntroCases();
        H1RemoteTriggerCases();
    }

    private static void H1GatherCases()
    {
        GameManager.Instance = new GameManager();
        Time.unscaledTime = 0f;
        var host = new EtgMultiplayerPlugin();
        BossAssembly gate = host.Gate(401, 0, 0);
        var remote = new Peer { assignedSlot = 1, participantId = Guid.NewGuid(), hasPos = true, floor = 1 };
        host.peers.Add(new PeerHandle { id = 1 }, remote);
        host.remotePlayers[1] = remote;
        host.SetDown(1, true);
        Check(host.EvaluateBossAssembly(gate) && gate.required == 1 && gate.present == 1 && gate.mask == 1,
            "H1 BUG19 downed peer is outside gather denominator and landing mask");
        host.coopLives[1] = new CoopLife { deaths = 0, reason = LifeReasonMidRunWait, downed = true };
        Check(host.IsCoopDown(1) && host.EvaluateBossAssembly(gate) && gate.required == 1 && gate.mask == 1,
            "H1 BUG19 zero-death midrun wait cannot block gathering");
        host.coopLives[1].downed = false;
        Check(!host.IsCoopDown(1) && host.EvaluateBossAssembly(gate) && gate.required == 2 && gate.mask == 3,
            "H1 BUG19 released midrun waiter participates again");
        host.coopLives.Clear();
        host.playerVitals[1] = new PlayerVitals { flags = 1 };
        Check(host.EvaluateBossAssembly(gate) && gate.required == 1,
            "H1 BUG19 downed vitals retain fallback exclusion");
        host.playerVitals.Clear();

        remote.hasPos = false;
        Check(!host.EvaluateBossAssembly(gate) && gate.required == 2 && gate.present == 1,
            "H1 BUG19 missing living position gets grace from time zero");
        Time.unscaledTime = BossAssemblyPositionGrace - 0.01f;
        Check(!host.EvaluateBossAssembly(gate) && gate.required == 2,
            "H1 BUG19 missing position remains required before grace deadline");
        remote.hasPos = true;
        remote.lastPacketTime = Time.unscaledTime;
        Check(host.EvaluateBossAssembly(gate) && gate.required == 2 && gate.mask == 3,
            "H1 BUG19 recovered position joins during grace");
        remote.hasPos = false;
        Time.unscaledTime = BossAssemblyPositionGrace + 1f;
        Check(!host.EvaluateBossAssembly(gate) && gate.required == 2,
            "H1 BUG19 a fresh loss receives a fresh grace deadline");
        Time.unscaledTime += BossAssemblyPositionGrace;
        Check(host.EvaluateBossAssembly(gate) && gate.required == 1 && gate.mask == 1,
            "H1 BUG19 missing living peer expires only after full grace");
        remote.hasPos = true;
        remote.lastPacketTime = Time.unscaledTime;
        remote.netPos = new Vector2(100f, 100f);
        Check(!host.EvaluateBossAssembly(gate) && gate.required == 2,
            "H1 BUG19 fresh distant peer remains required after an earlier expiry");
        Time.unscaledTime += 100f;
        remote.lastPacketTime = Time.unscaledTime;
        Check(!host.EvaluateBossAssembly(gate) && gate.required == 2,
            "H1 BUG19 valid distant peer cannot time out of gathering");
        remote.floor = 2;
        Check(!host.EvaluateBossAssembly(gate), "H1 BUG19 floor drift starts grace");
        Time.unscaledTime += BossAssemblyPositionGrace;
        Check(host.EvaluateBossAssembly(gate) && gate.mask == 1, "H1 BUG19 prolonged floor drift expires");
        host.SetDown(0, true);
        Check(!host.EvaluateBossAssembly(gate) && gate.required == 0,
            "H1 BUG19 empty living roster cannot launch");
    }

    private static void H1RemoteIntroCases()
    {
        for (int scenario = 0; scenario < 5; scenario++)
        {
            var host = new EtgMultiplayerPlugin();
            Peer remote;
            BossAssembly gate = host.ArmHostBoss(out remote);
            PlayerController primary = GameManager.Instance.PrimaryPlayer;
            primary.CurrentRoom = new RoomHandler();
            gate.mask = 2;
            host.ReleaseBossBoarding(gate);
            remote.netPos = gate.landing[1];
            H1BossRoomLookup.rooms[remote.netPos] = gate.room;
            if (scenario == 0)
            {
                host.SetDown(0, true);
                host.localDowned = true;
            }
            if (scenario == 1) host.availableIntro = new GatlingGullIntroDoer();
            if (scenario == 2) GameManager.Instance.PrimaryPlayer = null;
            if (scenario == 3) host.availableIntro = null;
            if (scenario == 4) host.SetDown(1, true);
            Time.unscaledTime = gate.boardingDeadline;
            remote.lastPacketTime = Time.unscaledTime;
            host.TickBossAssemblies(0f);
            Check(gate.phase == 2 && host.localBossBoardingKey == 0,
                "H1 BUG21 remote-only deadline commits boarding scenario " + scenario);
            if (scenario >= 2)
            {
                Check(gate.introPending && gate.selectedIntro == null,
                    "H1 BUG21 absent primary intro or living arrival keeps pending " + scenario);
                GameManager.Instance.PrimaryPlayer = primary;
                if (scenario == 3) host.availableIntro = new GenericIntroDoer();
                if (scenario == 4) host.SetDown(1, false);
                host.TickBossAssemblies(0f);
            }
            Check(!gate.introPending && host.availableIntro.starts == 1,
                "H1 BUG21 living remote launches intro without host in room " + scenario);
            GenericIntroDoer generic = host.availableIntro as GenericIntroDoer;
            Check(generic == null || generic.skips == 1,
                "H1 BUG21 Generic intro skips WalkIn once before trigger " + scenario);
            host.TickBossAssemblies(0f);
            Check(host.availableIntro.starts == 1,
                "H1 BUG21 terminal intro is not repeated " + scenario);
        }

        var pendingHost = new EtgMultiplayerPlugin();
        Peer pendingRemote;
        BossAssembly pending = pendingHost.ArmHostBoss(out pendingRemote);
        pending.mask = 2;
        pendingHost.ReleaseBossBoarding(pending);
        GameManager.Instance.PrimaryPlayer.CurrentRoom = new RoomHandler();
        pendingRemote.netPos = pending.landing[1];
        H1BossRoomLookup.rooms[pendingRemote.netPos] = pending.room;
        pendingHost.scenesReady = false;
        Time.unscaledTime = pending.boardingDeadline;
        pendingRemote.lastPacketTime = Time.unscaledTime;
        pendingHost.TickBossAssemblies(0f);
        Check(pending.introPending, "H1 BUG21 loading timeout retains pending intro");
        pendingHost.scenesReady = true;
        Time.unscaledTime += 2f;
        pendingHost.TickBossAssemblies(0f);
        Check(pending.introPending, "H1 BUG21 stale remote position cannot start intro");
        pendingRemote.lastPacketTime = Time.unscaledTime;
        GameManager.Instance.IsPaused = true;
        pendingHost.TickBossAssemblies(0f);
        Check(pending.introPending, "H1 BUG21 paused game retains pending intro");
        GameManager.Instance.IsPaused = false;
        pending.mask = 1;
        pendingHost.TickBossAssemblies(0f);
        Check(!pending.introPending && pendingHost.availableIntro.starts == 1,
            "H1 BUG21 fresh remote outside original mask resumes loading-deferred intro");

        var nullHost = new EtgMultiplayerPlugin();
        Peer nullRemote;
        BossAssembly assembling = nullHost.ArmHostBoss(out nullRemote);
        assembling.phase = 0;
        assembling.token = 0;
        GameManager.Instance.PrimaryPlayer = null;
        nullRemote.netPos = new Vector2(100f, 100f);
        nullHost.TickBossAssemblies(0f);
        Check(assembling.phase == 0, "H1 BUG21 phase zero tolerates null primary without starting");
    }

    private static void H1RemoteTriggerCases()
    {
        for (int scenario = 0; scenario < 3; scenario++)
        {
            GameManager.Instance = new GameManager();
            var host = new EtgMultiplayerPlugin();
            BossAssembly gate = host.Gate(501, 2, 1);
            gate.room.area.basePosition.x = gate.key;
            gate.introPending = true;
            host.bossAssemblies.Add(gate.key, gate);
            var generic = new GenericIntroDoer();
            var actor = new AIActor { ParentRoom = gate.room };
            actor.components[typeof(GenericIntroDoer)] = generic;
            if (scenario == 0)
                gate.room.bossTriggerZones = new[] { new BossTriggerZone { ParentRoom = gate.room } };
            else
            {
                generic.triggerType = GenericIntroDoer.TriggerType.PlayerEnteredRoom;
                if (scenario == 1) actor.components[typeof(HelicopterIntroDoer)] = new HelicopterIntroDoer();
                else actor.components[typeof(MetalGearRatIntroDoer)] = new MetalGearRatIntroDoer();
                host.localDowned = true;
            }
            host.enemyStates.Add(1, new EnemyState { actor = actor });
            host.remoteTargetBodies.Add(1, new SpeculativeRigidbody());
            host.ActivateRemoteBossZone(1, gate.room);
            Check(generic.starts == 0 && generic.skips == 0 && host.hostTriggeredBossIntros.Count == 0
                && (scenario != 0 || !gate.room.bossTriggerZones[0].HasTriggered),
                "H1 BUG21 pending intro prevents remote trigger pollution " + scenario);
            gate.introPending = false;
            host.ActivateRemoteBossZone(1, gate.room);
            Check(generic.starts == 1 && host.hostTriggeredBossIntros.Count == 1
                && (scenario != 0 || gate.room.bossTriggerZones[0].HasTriggered),
                "H1 BUG21 released intro allows existing remote trigger route " + scenario);
            Check(!host.networkRoomLedger.InRemoteEntry, "H1 BUG21 remote entry released " + scenario);
            host.networkRoomLedger.EnterRemoteEntry();
            Check(host.networkRoomLedger.InRemoteEntry, "H1 BUG21 remote entry depth did not underflow " + scenario);
            host.networkRoomLedger.LeaveRemoteEntry();
        }
    }
}
