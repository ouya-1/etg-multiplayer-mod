#requires -Version 7.0
param(
    [ValidateSet('None','MiniBossNotExcluded','RevealedWithoutTeleporterAllowed','PendingDeactivatedStillTeleports')]
    [string]$NegativeControl = 'None'
)
$ErrorActionPreference = 'Stop'
function Read-Method([string]$file, [string]$name) {
    $text = [IO.File]::ReadAllText((Join-Path $PSScriptRoot "../src/$file.cs"))
    $method = [regex]::Match($text, "(?ms)^        private (?:static )?\w+ $name\([^)]*\)\s*\{.*?^        \}")
    if (!$method.Success) { throw "Method not found: $name" }
    $method.Value
}
$methods = @(Read-Method 'EtgMultiplayerBossAssembly' 'GetBossAssembly'
    Read-Method 'EtgMultiplayerMapTeleport' 'MapTeleportAttemptPrefix'
    Read-Method 'EtgMultiplayerMapTeleport' 'ExecuteMapTeleport') -join "`n"
$mutation = switch ($NegativeControl) {
    'MiniBossNotExcluded' { @('|| room.area.PrototypeRoomBossSubcategory == PrototypeDungeonRoom.RoomBossSubCategory.MINI_BOSS', '', 'BlocknerMinibossRoom03') }
    'RevealedWithoutTeleporterAllowed' { @('if (!target.TeleportersActive && (GameManager.Instance == null || !GameManager.Instance.InTutorial))', 'if (false)', 'revealed only diagnosed') }
    'PendingDeactivatedStillTeleports' { @('if (!target.TeleportersActive && !manager.InTutorial)', 'if (false)', 'deactivated while pending') }
}
if ($mutation) {
    if (!$methods.Contains($mutation[0])) { throw "MUTATION_TARGET_MISSING: $NegativeControl" }
    $methods = $methods.Replace($mutation[0], $mutation[1])
}
Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Numerics;
class PrototypeDungeonRoom { public enum RoomCategory { NORMAL, BOSS, EXIT } public enum RoomBossSubCategory { FLOOR_BOSS, MINI_BOSS } }
struct Vector2 {
    public Vector2 normalized { get { return this; } } public float sqrMagnitude { get { return 1f; } }
    public Vector2 ToCenterVector2() { return this; }
    public static Vector2 operator +(Vector2 left, Vector2 right) { return left; }
    public static Vector2 operator -(Vector2 left, Vector2 right) { return left; }
    public static Vector2 operator *(Vector2 left, float right) { return left; }
}
class Area { public int basePosition; public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory; public PrototypeDungeonRoom.RoomBossSubCategory PrototypeRoomBossSubcategory; public Vector2 UnitCenter; }
class RoomHandler {
    public string name; public bool RevealedOnMap, TeleportersActive, CompletelyPreventLeaving;
    public Area area = new Area(); public List<RoomHandler> connectedRooms = new List<RoomHandler>(); public int distanceFromEntrance;
    public string GetRoomName() { return name; } public RuntimeExitDefinition GetExitDefinitionForConnectedRoom(RoomHandler other) { throw new NotSupportedException(); }
}
class RuntimeExitDefinition { public object linkedDoor; public RoomHandler downstreamRoom; public Vector2 GetUpstreamNearDoorPosition() {return new Vector2();} public Vector2 GetDownstreamNearDoorPosition() {return new Vector2();} }
class BossAssembly { public int key,sequence; public bool bound; public RoomHandler room; public object door; public Vector2 inside,meeting; }
class GameUIRoot { public static GameUIRoot Instance; public bool DisplayingConversationBar; }
class Minimap { public static Minimap Instance; public bool PreventAllTeleports; }
class MinimapUIController { public RoomHandler target; }
class PlayerController { public RoomHandler CurrentRoom; public int calls; public void AttemptTeleportToRoom(RoomHandler target) {calls++;} }
class GameManager { public static GameManager Instance = new GameManager(); public bool InTutorial, IsLoadingLevel; public PlayerController[] AllPlayers; }
public class TeleportReplayTestBase { protected static void Check(bool ok, string name) { if (!ok) throw new Exception(name); } }
public class EtgMultiplayerPlugin : TeleportReplayTestBase {
    enum LinkState { Idle, Listening, Connecting, Connected }
    static EtgMultiplayerPlugin Instance; bool sessionStarted, IsClient;
    LinkState link = LinkState.Connected; byte mySlot = 1;
    bool ClientRecoveryBlocked, clientBossIntro, localDowned, gunSoulWorldRecovering;
    object gunSoulReset;
    int mapTeleportVisitedRefused, mapTeleportExecuted, requests;
    List<string> messages = new List<string>(); Dictionary<int,BossAssembly> bossAssemblies = new Dictionary<int,BossAssembly>();
    void LogBoth(string text) { messages.Add(text); } void RequestMapTeleport(RoomHandler room) {requests++;}
    static RoomHandler CurrentMapTeleportTarget(MinimapUIController ui) {return ui.target;}
    static bool ConsumeMinimapDockTeleportSuppression() {return false;} static int NetworkRoomKey(int cell) {return cell;}
$methods
    public static void Run() {
        var plugin = Instance = new EtgMultiplayerPlugin {sessionStarted=true, IsClient=true};
        var room = new RoomHandler(); var player = new PlayerController {CurrentRoom=room}; var ui = new MinimapUIController {target=room};
        GameManager.Instance.AllPlayers = new [] {player};
        var gate = new BossAssembly {bound=true, room=room}; plugin.bossAssemblies[0]=gate;
        room.area.PrototypeRoomCategory=PrototypeDungeonRoom.RoomCategory.BOSS;
        foreach(string name in new [] {"BlocknerMinibossRoom03", "Fuselier", "Shadow Magician"}) {
            room.name=name; room.area.PrototypeRoomBossSubcategory=PrototypeDungeonRoom.RoomBossSubCategory.MINI_BOSS;
            Check(plugin.GetBossAssembly(room)==null, name);
        }
        room.area.PrototypeRoomBossSubcategory=PrototypeDungeonRoom.RoomBossSubCategory.FLOOR_BOSS;
        Check(plugin.GetBossAssembly(room)==gate, "floor boss still holds");
        room.name="ManfredsRivalRoom01"; Check(plugin.GetBossAssembly(room)==null, "named NPC exception");
        Check(!MapTeleportAttemptPrefix(ui) && plugin.requests==0,"unrevealed");
        room.RevealedOnMap=true; Check(!MapTeleportAttemptPrefix(ui) && plugin.messages.Count==1 && plugin.requests==0,"revealed only diagnosed");
        room.TeleportersActive=true; Check(!MapTeleportAttemptPrefix(ui) && plugin.requests==1,"active submits request");
        room.TeleportersActive=false; plugin.ExecuteMapTeleport(room); Check(player.calls==0 && plugin.messages.Count==2,"deactivated while pending");
        GameManager.Instance.InTutorial=true; plugin.ExecuteMapTeleport(room); Check(player.calls==1,"tutorial keeps native exception");
        player.CurrentRoom.CompletelyPreventLeaving=true; Check(!MapTeleportAttemptPrefix(ui) && plugin.requests==1,"native restriction precedes request");
        player.CurrentRoom.CompletelyPreventLeaving=false; plugin.sessionStarted=false; Check(MapTeleportAttemptPrefix(ui),"single player uses original");
    }
}
"@ -IgnoreWarnings -WarningAction SilentlyContinue
if ($NegativeControl -eq 'None') {
    [EtgMultiplayerPlugin]::Run()
    Write-Output 'BOSS-TELEPORT offline checks=12 failures=0'
} else {
    $failedWithExpected = $false
    try {
        [EtgMultiplayerPlugin]::Run()
    } catch {
        if ($_.Exception.InnerException -and $_.Exception.InnerException.Message -eq $mutation[2]) {
            $failedWithExpected = $true
        } elseif ($_.Exception.Message -eq $mutation[2]) {
            $failedWithExpected = $true
        } else {
            throw
        }
    }
    if (-not $failedWithExpected) { throw "NEGATIVE_CONTROL_NOT_REJECTED: $NegativeControl" }
    Write-Output "BOSS-TELEPORT negative-control=$NegativeControl rejected=$($mutation[2])"
}
