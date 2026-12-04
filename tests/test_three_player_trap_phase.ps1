#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$path = Join-Path $PSScriptRoot '../src/EtgMultiplayerChallengePlaceables.cs'
$method = [regex]::Match([IO.File]::ReadAllText($path), '(?ms)^        public static bool RoomChallengeTrapNearRoom\([^)]*\)\s*\{.*?^        \}').Value
if (!$method) { throw 'Missing RoomChallengeTrapNearRoom' }
Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
public class RoomHandler { public List<RoomHandler> connectedRooms = new List<RoomHandler>(); }
public class GameManager { public bool near; public bool PlayerIsNearRoom(RoomHandler room) { return near; } }
public class BasicTrapController {
    public enum State { Ready, Triggered, Active, Resetting }
    public enum TriggerMethod { Timer, Other }
    public State m_state; public TriggerMethod triggerMethod;
}
public class ProjectileTrapController : BasicTrapController {}
public class Peer { public RoomHandler room; }
public class EtgMultiplayerPlugin {
    static EtgMultiplayerPlugin Instance;
    bool IsClient, sessionStarted;
    Dictionary<int,Peer> remotePlayers = new Dictionary<int,Peer>();
    Dictionary<BasicTrapController,int> challengeFlameTraps = new Dictionary<BasicTrapController,int>();
    RoomHandler ResolveRemoteRoom(Peer peer) { return peer.room; }
$method
    static void Expect(bool expected, GameManager manager, RoomHandler room, BasicTrapController trap) {
        if (RoomChallengeTrapNearRoom(manager, room, trap) != expected) throw new Exception("Unexpected authority in phase " + trap.m_state);
    }
    public static void Run() {
        Instance = new EtgMultiplayerPlugin { IsClient = true, sessionStarted = true };
        var manager = new GameManager(); var room = new RoomHandler(); var trap = new BasicTrapController();
        Expect(false, manager, room, trap);
        foreach (var phase in new [] {BasicTrapController.State.Triggered, BasicTrapController.State.Active, BasicTrapController.State.Resetting}) {
            trap.m_state = phase; Expect(true, manager, room, trap);
        }
        Expect(false, manager, room, new ProjectileTrapController { m_state = BasicTrapController.State.Active });
        trap.triggerMethod = BasicTrapController.TriggerMethod.Other; Expect(false, manager, room, trap);
        trap.triggerMethod = BasicTrapController.TriggerMethod.Timer;
        Instance.challengeFlameTraps.Add(trap, 1); Expect(false, manager, room, trap);
        Instance.challengeFlameTraps.Clear(); Instance.IsClient = false;
        trap.m_state = BasicTrapController.State.Ready; Expect(false, manager, room, trap);
        Instance.remotePlayers.Add(1, new Peer {room=room}); Expect(true, manager, room, trap);
        Instance.sessionStarted = false; Expect(false, manager, room, trap);
        manager.near = true; Expect(true, manager, room, trap);
    }
}
"@
[EtgMultiplayerPlugin]::Run()
Write-Output 'TRAP-PHASE offline authority checks=11 failures=0'
