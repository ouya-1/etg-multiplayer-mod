using System;
using System.Collections.Generic;
using EtgMultiplayer;

public static class Batch1ReadinessTrapTpTests
{
    private static int passed;

    private static void Assert(bool cond, string msg)
    {
        if (!cond) throw new Exception("ASSERT FAILED: " + msg);
        passed++;
    }

    public static int Main()
    {
        // 1. ReadinessPolicy.InputReady (#1 & #9: OnlyMovement allowed when not loading)
        Assert(ReadinessPolicy.InputReady(true, false, false, false, false, false), "AllInput ready");
        Assert(ReadinessPolicy.InputReady(false, false, true, false, false, false), "OnlyMovement ready when not loading");
        Assert(!ReadinessPolicy.InputReady(false, false, true, false, true, false), "OnlyMovement NOT ready during loading");
        Assert(ReadinessPolicy.InputReady(false, true, false, true, false, false), "FoyerOnly ready in foyer");
        Assert(!ReadinessPolicy.InputReady(false, true, false, false, false, false), "FoyerOnly NOT ready in dungeon");
        Assert(ReadinessPolicy.InputReady(false, false, false, false, false, true), "downedByUs ready when not loading");
        Assert(!ReadinessPolicy.InputReady(false, false, false, false, false, false), "NoInput NOT ready");
        // Backward-compatible 5-arg overload
        Assert(!ReadinessPolicy.InputReady(false, false, false, false, false), "5-arg NoInput NOT ready");

        // 2. ComputeClientGameplayReadiness (#1 & #9: established floor does not regress to RestoringState)
        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
        EtgMultiplayerPlugin.Instance = plugin;
        plugin.IsClient = true;
        plugin.sessionStarted = true;
        plugin.TransportReady = true;
        plugin.HasManualPeer = true;
        plugin.link = EtgMultiplayerPlugin.LinkState.Connected;
        plugin.mySlot = 1;
        plugin.myFloor = 3;
        plugin.lastFollowedFloor = 3;
        plugin.currentFloorDescriptor = new object();
        GameManager.HasInstance = true;
        GameManager.Instance = new GameManager { IsLoadingLevel = false };

        // Before floor established, ExplicitFloorRecoveryReady==false MUST block with ExplicitFloorPending
        plugin.TestExplicitFloorReady = false;
        plugin.TestFloorEstablished = false;
        EtgMultiplayerPlugin.ReadinessBlockMask mask;
        EtgMultiplayerPlugin.ClientGameplayReadiness r1 = plugin.TestComputeReadiness(out mask);
        Assert(r1 == EtgMultiplayerPlugin.ClientGameplayReadiness.RestoringState, "Unestablished floor enters RestoringState");
        Assert((mask & EtgMultiplayerPlugin.ReadinessBlockMask.ExplicitFloorPending) != 0, "ExplicitFloorPending set when unestablished");

        // After floor established, transient ExplicitFloorRecoveryReady==false (e.g. pit fall / minimap) MUST stay Ready
        plugin.TestFloorEstablished = true;
        EtgMultiplayerPlugin.ClientGameplayReadiness r2 = plugin.TestComputeReadiness(out mask);
        Assert(r2 == EtgMultiplayerPlugin.ClientGameplayReadiness.Ready, "Established floor stays Ready on transient input/falling");
        Assert(mask == EtgMultiplayerPlugin.ReadinessBlockMask.None, "No block mask when established");

        // Even when established, genuine RecoveryPending MUST still enter RestoringState
        plugin.clientRecoveryRequired = true;
        EtgMultiplayerPlugin.ClientGameplayReadiness r3 = plugin.TestComputeReadiness(out mask);
        Assert(r3 == EtgMultiplayerPlugin.ClientGameplayReadiness.RestoringState, "RecoveryPending still blocks");
        Assert((mask & EtgMultiplayerPlugin.ReadinessBlockMask.RecoveryPending) != 0, "RecoveryPending flag preserved");
        plugin.clientRecoveryRequired = false;

        // 3. RoomChallengeTrapNearRoom (#7: Host ProjectileTrapController wakes when remote client is in room)
        RoomHandler trapRoom = new RoomHandler();
        RoomHandler adjRoom = new RoomHandler();
        adjRoom.connectedRooms.Add(trapRoom);
        RoomHandler farRoom = new RoomHandler();
        ProjectileTrapController projTrap = new ProjectileTrapController { triggerMethod = BasicTrapController.TriggerMethod.Timer };
        EtgMultiplayerPlugin.Peer remotePeer = new EtgMultiplayerPlugin.Peer { Room = trapRoom };
        plugin.remotePlayers[1] = remotePeer;

        // Host far away, client in trapRoom -> true
        plugin.IsClient = false;
        GameManager gmFar = new GameManager { LocalNearRoom = false };
        Assert(EtgMultiplayerPlugin.RoomChallengeTrapNearRoom(gmFar, trapRoom, projTrap),
            "Host ProjectileTrapController activates when remote client is in trapRoom");
        // Host far away, client in adjacent room -> true
        remotePeer.Room = adjRoom;
        Assert(EtgMultiplayerPlugin.RoomChallengeTrapNearRoom(gmFar, trapRoom, projTrap),
            "Host ProjectileTrapController activates when remote client is in adjacent room");
        // Host far away, client in far room -> false
        remotePeer.Room = farRoom;
        Assert(!EtgMultiplayerPlugin.RoomChallengeTrapNearRoom(gmFar, trapRoom, projTrap),
            "Host ProjectileTrapController sleeps when all players are far");
        // Client side: ProjectileTrapController does not wake on remote peer
        plugin.IsClient = true;
        remotePeer.Room = trapRoom;
        Assert(!EtgMultiplayerPlugin.RoomChallengeTrapNearRoom(gmFar, trapRoom, projTrap),
            "Client ProjectileTrapController stays false when local player is far");

        // 4. TeleporterSetReturnActivePrefix (Hidden #2: NRE guard during floor unload)
        TeleporterController tpNullVfx = new TeleporterController { portalVFX = null };
        TeleporterController tpValid = new TeleporterController { portalVFX = new object() };
        GameManager.Instance.IsLoadingLevel = false;
        Assert(!EtgMultiplayerPlugin.TestTeleporterSetReturnActive(null), "Null teleporter skipped");
        Assert(!EtgMultiplayerPlugin.TestTeleporterSetReturnActive(tpNullVfx), "Null portalVFX skipped");
        Assert(EtgMultiplayerPlugin.TestTeleporterSetReturnActive(tpValid), "Valid teleporter allowed");
        GameManager.Instance.IsLoadingLevel = true;
        Assert(!EtgMultiplayerPlugin.TestTeleporterSetReturnActive(tpValid), "Loading level teleporter skipped");

        Console.WriteLine("BATCH1_TESTS_OK passed=" + passed);
        return 0;
    }
}
