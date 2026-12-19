using System;
using System.Collections.Generic;

public struct PeerHandle { public int id; }

public partial class EtgMultiplayerPlugin
{
    private const int MaxPeers = 3;
    private const float PeerTimeout = 8f, ExitGateRadius = 2f;
    private const uint Magic = 0x4d475445;
    private const byte MsgBossAssembly = 0x75, ProtocolRevision = 255;
    private uint bossAssemblySequence, nextBossBoardingToken;
    private long bossAssemblyIntrosStarted;
    private float bossAssemblyTimer;
    private bool sessionStarted = true, settlementPending, settlementFinalized, applicationQuitting;
    private bool scenesReady = true;
    private readonly Dictionary<int, BossAssembly> bossAssemblies = new Dictionary<int, BossAssembly>();
    private readonly List<BossAssembly> scratchBossAssemblySnapshot = new List<BossAssembly>();
    private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
    private readonly Dictionary<int, CoopLife> coopLives = new Dictionary<int, CoopLife>();
    private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
    private PlayerController cookieRevivingPlayer, heroSacrificePlayer, bossRevivingPlayer;
    private sealed class CoopLife { public int deaths; public byte reason; public bool downed; }
    private sealed class PlayerVitals { public byte flags; public Vector2 hitboxOffset; }
    private Component availableIntro = new GenericIntroDoer();

    private bool CanCreateEnemyDummies() { return scenesReady; }
    private void SetDown(int slot, bool value)
    {
        coopLives[slot] = new CoopLife { deaths = 1, downed = value };
    }
    private BossAssembly GetBossAssembly(RoomHandler room)
    {
        BossAssembly gate;
        return bossAssemblies.TryGetValue(NetworkRoomKey(room.area.basePosition), out gate) ? gate : null;
    }
    private static bool PrepareBossLanding(BossAssembly gate) { return true; }
    private Component FindAssembledBossIntro(RoomHandler room) { return availableIntro; }
    private bool IsFinite(float value) { return !float.IsInfinity(value) && !float.IsNaN(value); }
    private void LogBoth(string message) { }
    private static Guid ReadParticipantId(byte[] packet, int offset)
    {
        byte[] bytes = new byte[16];
        Array.Copy(packet, offset, bytes, 0, 16);
        return new Guid(bytes);
    }
    private void BroadcastWorldPacket(byte[] packet) { sent.Add(packet); }

    private BossAssembly ArmHostBoss(out Peer remote)
    {
        GameManager.Instance = new GameManager();
        Time.unscaledTime = 10f;
        BossAssembly gate = Gate(101, 0, 0);
        gate.room.area.basePosition.x = gate.key;
        gate.bound = true;
        GameManager.Instance.Dungeon.data.room = gate.room;
        GameManager.Instance.PrimaryPlayer.CurrentRoom = new RoomHandler();
        remote = new Peer { assignedSlot = 1, participantId = Guid.NewGuid(), hasPos = true,
            floor = hostFloorCounter, lastPacketTime = Time.unscaledTime };
        peers.Add(new PeerHandle { id = 1 }, remote);
        remotePlayers[1] = remote;
        gate.identities[1] = remote.participantId;
        bossAssemblies.Add(gate.key, gate);
        TickBossAssemblies(0f);
        Check(gate.phase == 1 && gate.token != 0 && gate.boardingDeadline == 17f, "actual gather starts the seven-second boarding deadline");
        Check(GameManager.Instance.PrimaryPlayer.locks.Contains("etgm-boss-assembly"), "pending native arrival owns input lock");
        GameManager.Instance.PrimaryPlayer.CurrentRoom = gate.room;
        return gate;
    }

    private static void BossSoftlockCases()
    {
        for (int state = 0; state < 5; state++)
        {
            var host = new EtgMultiplayerPlugin();
            Peer remote;
            BossAssembly gate = host.ArmHostBoss(out remote);
            uint token = gate.token;
            if (state == 0) host.SetDown(1, true);
            if (state == 1) remote.recoveryRequired = true;
            if (state == 2) remote.hostResumeRequired = true;
            if (state == 3) remote.transportRecoveryPending = true;
            if (state == 4) host.peers.Clear();
            host.TickBossAssemblies(0f);
            Check(gate.phase == 2 && gate.token == token && gate.acknowledgements == 1
                && host.availableIntro.starts == 1 && host.localBossBoardingKey == 0,
                "phase one excludes ineligible remote without synthesizing an ACK " + state);
            byte[] late = BuildPickupControl(MsgBossAssemblyAck, gate.key);
            BitConverter.GetBytes(token).CopyTo(late, 12);
            host.HandleBossAssemblyAck(late, new PeerHandle { id = 1 });
            Check(gate.acknowledgements == 1, "late ACK cannot change the terminal roster " + state);
        }

        var timeout = new EtgMultiplayerPlugin();
        Peer ignored;
        BossAssembly pending = timeout.ArmHostBoss(out ignored);
        uint expiredToken = pending.token;
        Time.unscaledTime = 16.99f;
        ignored.lastPacketTime = Time.unscaledTime;
        timeout.TickBossAssemblies(0f);
        Check(pending.phase == 1 && timeout.localBossBoardingKey == pending.key, "healthy missing ACK still waits before deadline");
        timeout.scenesReady = false;
        Time.unscaledTime = 17f;
        timeout.TickBossAssemblies(0f);
        Check(pending.phase == 2 && pending.token == expiredToken && timeout.localBossBoardingKey == 0
            && !GameManager.Instance.PrimaryPlayer.locks.Contains("etgm-boss-assembly")
            && timeout.availableIntro.starts == 0 && timeout.sent[timeout.sent.Count - 1][5] == 2,
            "deadline releases and publishes same-token terminal even while native intro is unavailable");
        timeout.scenesReady = true;
        timeout.TickBossAssemblies(0f);
        timeout.TickBossAssemblies(0f);
        Check(timeout.availableIntro.starts == 1 && !pending.introPending, "released host can resume the genuine intro once");

        GameManager.Instance = new GameManager();
        var client = new EtgMultiplayerPlugin { IsClient = true, mySlot = 1 };
        BossAssembly local = client.Gate(202, 1, 99);
        client.bossAssemblies.Add(local.key, local);
        GameManager.Instance.Dungeon.data.room = local.room;
        byte[] first = client.BuildBossAssemblyPacket(local), latest = client.BuildBossAssemblyPacket(local);
        client.HandleBossAssembly(latest);
        client.HandleBossAssembly(first);
        Check(local.sequence == BitConverter.ToUInt32(latest, 12), "reordered phase one cannot rewind sequence");
        client.ApplyBossBoarding(local);
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        player.SetInputOverride("unrelated");
        client.localDowned = true;
        client.ClientRecoveryBlocked = true;
        client.HandleBossAssembly(client.BuildBossAssemblyPacket(client.Gate(local.key, 2, 100)));
        Check(player.locks.Contains("etgm-boss-assembly") && local.phase == 1, "wrong-token terminal cannot release current lock");
        client.HandleBossAssembly(client.BuildBossAssemblyPacket(client.Gate(local.key, 2, 99)));
        client.HandleBossAssembly(latest);
        Check(local.phase == 2 && client.localBossBoardingKey == 0 && !player.locks.Contains("etgm-boss-assembly")
            && player.locks.Contains("unrelated") && player.warps == 1, "genuine terminal unlocks downed/recovering client before world tick");

        client.localDowned = false;
        client.ClientRecoveryBlocked = false;
        BossAssembly disconnect = client.Gate(203, 1, 100);
        client.bossAssemblies.Add(disconnect.key, disconnect);
        GameManager.Instance.Dungeon.data.room = disconnect.room;
        client.ApplyBossBoarding(disconnect);
        client.localDowned = true;
        disconnect.phase = 2;
        client.ApplyBossBoarding(disconnect);
        Check(client.localBossBoardingKey == 0 && !player.locks.Contains("etgm-boss-assembly"),
            "terminal boarding tick releases downed player before attempting warp");
        client.localDowned = false;
        BossAssembly pendingDisconnect = client.Gate(204, 1, 101);
        client.bossAssemblies.Add(pendingDisconnect.key, pendingDisconnect);
        GameManager.Instance.Dungeon.data.room = pendingDisconnect.room;
        client.ApplyBossBoarding(pendingDisconnect);
        Check(player.locks.Contains("etgm-boss-assembly"), "disconnect control starts with a held boarding lock");
        int clearsBeforeDisconnect = client.difficultyClears;
        client.ClearBossAssemblies();
        Check(client.difficultyClears == clearsBeforeDisconnect + 1, "disconnect releases boss difficulty bindings");
        Check(client.bossAssemblies.Count == 0 && client.localBossBoardingKey == 0
            && !player.locks.Contains("etgm-boss-assembly") && player.locks.Contains("unrelated"),
            "disconnect cleanup releases only boss boarding ownership");

        // BUG-003: out-of-order phase=2 before room seal must still warp client when encounterCleared is false,
        // and only skip warp once host authoritatively broadcasts FlagCleared.
        GameManager.Instance = new GameManager();
        var clientOutOfOrder = new EtgMultiplayerPlugin { IsClient = true, mySlot = 1 };
        BossAssembly hostGate = clientOutOfOrder.Gate(205, 2, 102);
        byte[] activePkt = clientOutOfOrder.BuildBossAssemblyPacket(hostGate);
        Check(activePkt[31] == 0, "active phase=2 packet clears FlagCleared bit");
        clientOutOfOrder.HandleBossAssembly(activePkt);
        BossAssembly clientGate = clientOutOfOrder.bossAssemblies[205];
        clientGate.room = new RoomHandler();
        GameManager.Instance.Dungeon.data.room = clientGate.room;
        int warpsBefore = GameManager.Instance.PrimaryPlayer.warps;
        clientOutOfOrder.ApplyBossBoarding(clientGate);
        Check(GameManager.Instance.PrimaryPlayer.warps == warpsBefore + 1 && clientGate.localToken == 102,
            "client warps on out-of-order phase=2 before room seal when not cleared");

        byte[] badFlags = clientOutOfOrder.BuildBossAssemblyPacket(hostGate);
        badFlags[31] = 2;
        uint seqBefore = clientGate.sequence;
        clientOutOfOrder.HandleBossAssembly(badFlags);
        Check(clientGate.sequence == seqBefore, "unknown packet[31] flags rejected");

        GameManager.Instance = new GameManager();
        var clientCleared = new EtgMultiplayerPlugin { IsClient = true, mySlot = 1 };
        BossAssembly clearedSrc = clientCleared.Gate(206, 2, 103);
        clearedSrc.encounterCleared = true;
        byte[] clearedPkt = clientCleared.BuildBossAssemblyPacket(clearedSrc);
        Check(clearedPkt[31] == BossAssembly.FlagCleared, "cleared phase=2 packet sets FlagCleared bit");
        clientCleared.HandleBossAssembly(clearedPkt);
        BossAssembly clearedGate = clientCleared.bossAssemblies[206];
        clearedGate.room = new RoomHandler();
        GameManager.Instance.Dungeon.data.room = clearedGate.room;
        clientCleared.ApplyBossBoarding(clearedGate);
        Check(GameManager.Instance.PrimaryPlayer.warps == 0 && clearedGate.localToken == 103,
            "client skips warp when host authoritatively marks encounterCleared");
    }
}
