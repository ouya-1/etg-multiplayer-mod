using namespace Microsoft.CodeAnalysis.CSharp
#requires -Version 7.0
param([Parameter(Mandatory)][string]$NativeRoot, [Parameter(Mandatory)][string]$CoreDir)
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../../../../src'
. (Join-Path $PSScriptRoot '../../t3/Session/HighLockSources.ps1') $src
$CoreDir = (Resolve-Path -LiteralPath $CoreDir).Path
$harmony = Join-Path $CoreDir '0Harmony.dll'
function NativeMembers([string]$unit, [string[]]$names) {
    $text = [IO.File]::ReadAllText((Join-Path $NativeRoot "$unit.cs"))
    $root = [CSharpSyntaxTree]::ParseText($text).GetRoot()
    $type = $root.DescendantNodes().Where({ $_ -is [Syntax.ClassDeclarationSyntax] }, 'First')[0]
    foreach ($member in $type.Members) {
        if ($member.Identifier.ValueText -cin $names) { $member.ToString() }
    }
}
$placementPatch = (Get-T3Member BossSilentIntro InstallBossSilentIntroHooks).Body.Statements |
    Where-Object { $_.ToString().Contains('"ConfigureOnPlacement"') }
$fixture = @"
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
namespace EtgMultiplayer {
class GameManager {
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer, SecondaryPlayer;
    public bool InTutorial;
    $(NativeMembers GameManager BestActivePlayer)
    public GameManager DungeonMusicController { get { return this; } }
    public void NotifyCurrentRoomEnemiesCleared() {}
    public static void BroadcastRoomTalkDoerFsmEvent(string name) {}
}
class PlayerController {
    public RoomHandler CurrentRoom;
    public bool IsGhost, IsDead;
    public PlayerController healthHaver { get { return this; } }
    public static bool operator !(PlayerController player) { return player == null; }
    $(NativeMembers PlayerController IsInCombat)
}
class SpeculativeRigidbody { public bool CollideWithOthers; }
class Actor {
    public AIActor healthHaver { get { return (AIActor)this; } }
    public bool IsGone;
}
class AIActor : Actor {
    public string EnemyGuid;
    public bool IsAlive { get { return !IsDead; } }
    public void EraseFromExistence() { IsDead = true; parentRoom.DeregisterEnemy(this); }
    public bool IsBoss, IgnoreForRoomClear, IsDead, IsInReinforcementLayer, IsNormalEnemy, IsHarmlessEnemy, CanDropItems;
    public object CustomLootTable;
    public RoomHandler parentRoom;
    public int GetInstanceID() { return GetHashCode(); }
    T[] GetComponentsInChildren<T>() { return new T[0]; }
    void OnPlayerEntered(PlayerController player) {}
    $(NativeMembers AIActor ConfigureOnPlacement)
}
enum RoomEventTriggerCondition { ON_ENEMIES_CLEARED }
class RoomHandler {
    public RoomHandler area { get { return this; } }
    public int basePosition, numberOfTimedWavesOnDeck, clears;
    public bool IsSealed = true;
    public object OverrideBossRewardTable;
    public Action<PlayerController> Entered;
    public enum ActiveEnemyType { RoomClear, All }
    public List<AIActor> activeEnemies = new List<AIActor>();
    public void RegisterEnemy(AIActor enemy) { activeEnemies.Add(enemy); }
    public List<AIActor> GetActiveEnemies(ActiveEnemyType type) { return activeEnemies; }
    List<int> remainingReinforcementLayers;
    Func<bool> PreEnemiesCleared;
    void CheckEnemyHPPercentageEvents() {}
    void DeregisterAutoAimTarget(AIActor actor) {}
    bool TriggerReinforcementLayersOnEvent(RoomEventTriggerCondition condition) { return false; }
    bool SpawnSequentialReinforcementWaves() { return false; }
    void ProcessRoomEvents(RoomEventTriggerCondition condition) { IsSealed = false; }
    void OnEnemiesCleared() { clears++; }
    $(NativeMembers Dungeonator/RoomHandler HasActiveEnemies,DeregisterEnemy)
}
static class MinimapCoopRules {
    $(Get-T3Members MinimapCoopRules ShouldBlockClientRemoteTeleporterByNetworkState MinimapCoopRules)
}
class EtgMultiplayerPlugin {
    static EtgMultiplayerPlugin Instance;
    bool hosting = true, sessionStarted = true, localDowned, IsClient;
    class NetworkRoom { public int flags, enemies; }
    Dictionary<int,NetworkRoom> networkRooms = new Dictionary<int,NetworkRoom>();
    int NetworkRoomKey(int origin) { return origin; }
    RoomItemFloorSentinelsCore roomItemFloors = new RoomItemFloorSentinelsCore();
    RoomItemFloorSentinelsCore.YellowChamberWave HostYellowChamberWave(RoomHandler room) { return null; }
    $(Get-T3Members Rooms 'LiveRoomClearEnemies MapTeleportRoomOpen IsNetworkRoomSealedOrOccupied')
    $(Get-T3Members BossSilentIntro 'BossPlacementTranspiler BossPlacementPlayer')
    class WaitForSeconds {
        public float seconds;
        public WaitForSeconds(float seconds) { this.seconds = seconds; }
    }
    int hostFloorCounter;
    void LogBoth(string message) {}
    int RoomLedgerKey(AIActor actor) { return actor.parentRoom.basePosition; }
    $(Get-T3Members RoomDamageControlSummons HostPuzzleBoxTimedKillRoutine)
    static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
    static void Fight(bool swap, bool downed, bool summon) {
        var host = Instance = new EtgMultiplayerPlugin();
        var room = new RoomHandler();
        var player = GameManager.Instance.PrimaryPlayer = new PlayerController { CurrentRoom = room };
        var boss = new AIActor { IsBoss = true };
        boss.ConfigureOnPlacement(room);
        player.IsGhost = host.localDowned = downed;
        var add = new AIActor();
        var cleanup = host.HostPuzzleBoxTimedKillRoutine(add);
        if (summon) {
            add.ConfigureOnPlacement(room);
            Check(cleanup.MoveNext() && ((WaitForSeconds)cleanup.Current).seconds == 60f, "summon lifetime");
        }
        if (swap) {
            var old = boss;
            boss = new AIActor { IsBoss = true };
            boss.ConfigureOnPlacement(room);
            Check(!boss.IsGone && boss.parentRoom == room && player.IsGhost == downed, "same-room placement");
            // Model Unity invalidating the old body after Spawn returns and PlayerInCell pruning it.
            room.activeEnemies.Remove(old);
        }
        Check(player.IsInCombat && !host.MapTeleportRoomOpen(room), "early teleport");
        room.DeregisterEnemy(boss);
        if (summon) {
            Check(host.LiveRoomClearEnemies(room) == 1 && room.IsSealed && room.clears == 0
                && player.IsInCombat && !host.MapTeleportRoomOpen(room), "legitimate summon lost");
            Check(!cleanup.MoveNext() && add.IsDead && !boss.IsDead, "timed cleanup must target the summon");
        }
        Check(room.clears == 1 && !player.IsInCombat && host.LiveRoomClearEnemies(room) == 0
            && host.MapTeleportRoomOpen(room), "last enemy did not release room");
        var client = new EtgMultiplayerPlugin { IsClient = true };
        Check(!client.MapTeleportRoomOpen(room, true), "unknown room after reconnect");
        var state = client.networkRooms[0] = new NetworkRoom { enemies = 1 };
        Check(!client.MapTeleportRoomOpen(room, true), "remote live enemy");
        state.enemies = 0;
        state.flags = 1;
        Check(!client.MapTeleportRoomOpen(room, true), "death animation still sealed");
        state.flags = 0;
        Check(client.MapTeleportRoomOpen(room, true), "authoritative clear");
    }
    static void ExpectNativeFailure() {
        var room = new RoomHandler();
        var old = new AIActor { IsBoss = true };
        room.RegisterEnemy(old);
        var gold = new AIActor { IsBoss = true };
        try { gold.ConfigureOnPlacement(room); }
        catch (NullReferenceException) {
            Check(room.activeEnemies.Contains(gold), "exception before registration");
            room.DeregisterEnemy(gold);
            Check(Instance.LiveRoomClearEnemies(room) == 1 && room.IsSealed && room.clears == 0
                && !Instance.MapTeleportRoomOpen(room), "interrupted swap did not strand old body");
            return;
        }
        throw new Exception("unexpected native override");
    }
    public static void Run() {
        Instance = new EtgMultiplayerPlugin { localDowned = true };
        var manager = GameManager.Instance;
        manager.PrimaryPlayer = new PlayerController { IsGhost = true, CurrentRoom = new RoomHandler() };
        ExpectNativeFailure();
        Console.WriteLine("REPRO native: registration then null player, old boss live=1, sealed, no clear");
        var harmony = new Harmony("fixture.boss.placement");
        Type hooks = typeof(EtgMultiplayerPlugin);
        $placementPatch
        Instance.hosting = false;
        ExpectNativeFailure();
        Instance.hosting = true;
        Instance.sessionStarted = false;
        ExpectNativeFailure();
        Instance.sessionStarted = true;
        Instance.localDowned = false;
        ExpectNativeFailure();
        Instance.localDowned = true;
        manager.SecondaryPlayer = new PlayerController { CurrentRoom = new RoomHandler() };
        var other = new AIActor { IsBoss = true };
        other.ConfigureOnPlacement(manager.PrimaryPlayer.CurrentRoom);
        Check(other.IsGone, "active secondary player must take precedence");
        manager.SecondaryPlayer = null;
        var remote = new AIActor { IsBoss = true };
        remote.ConfigureOnPlacement(new RoomHandler());
        Check(remote.IsGone && manager.BestActivePlayer == null, "off-room visibility or global getter changed");
        foreach (bool summon in new[] { false, true }) {
            Fight(false, false, summon);
            Fight(true, false, summon);
            Fight(true, true, summon);
        }
        Console.WriteLine("PASS boss placement, room clear and teleport admission");
    }
}
class Entry {
    public static int Main(string[] args) {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
            string path = Path.Combine(args[0], new AssemblyName(request.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        try { EtgMultiplayerPlugin.Run(); return 0; }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
}
"@
$scratch = [IO.Directory]::CreateTempSubdirectory('boss-placement-').FullName
$source = Join-Path $scratch 'Placement.cs'
$exe = Join-Path $scratch 'Placement.exe'
try {
    [IO.File]::WriteAllText($source, $fixture)
    & "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /utf8output /langversion:5 /nowarn:0649 "/out:$exe" "/reference:$harmony" $source (Join-Path $src 'World/EtgMultiplayerRoomItemFloorSentinelsCore.cs')
    if ($LASTEXITCODE) { throw 'Placement compilation failed' }
    & $exe $CoreDir
    if ($LASTEXITCODE) { throw 'Placement scenarios failed' }
} finally {
    [IO.File]::Delete($source)
    [IO.File]::Delete($exe)
    [IO.Directory]::Delete($scratch, $false)
}
