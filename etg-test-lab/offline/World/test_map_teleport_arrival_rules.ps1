#requires -Version 7.0
# Exercises the real arrival adapter and pure rules using C# 5 in-memory stand-ins.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
. (Join-Path $root 'tools/test_input_index.ps1')
$sourceFiles = @(Get-EtgmSourceFile (Join-Path $root 'src'))
function Read-Unit([string]$unit) {
    $leaf = "EtgMultiplayer$unit.cs"
    $found = @($sourceFiles | Where-Object Name -eq $leaf)
    if ($found.Count -ne 1) { throw "Expected one $leaf in src, found $($found.Count)" }
    [IO.File]::ReadAllText($found[0].FullName)
}
$map = Read-Unit MapTeleport
$request = Read-Unit MapTeleportRequest
$rules = Read-Unit MapTeleportArrivalRules
$index = New-TestInputIndex -VirtualSource @(
    @{ Path='EtgMultiplayerMapTeleport.cs'; Text=$map }
    @{ Path='EtgMultiplayerMapTeleportRequest.cs'; Text=$request }
    @{ Path='EtgMultiplayerMapTeleportArrivalRules.cs'; Text=$rules }
    @{ Path='FixtureTypes.cs'; Text='namespace EtgMultiplayer { public class RoomHandler {} }' }
)
$owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
$ids = @(
    "T:$owner.MapTeleportTraveller"
    "F:$owner.mapTeleportArrival"
    "T:$owner.MapTeleportTailState"
    "F:$owner.mapTeleportTail"
    "F:$owner.mapTeleportRequest"
    "F:$owner.mapTeleportPendingRoom"
    "M:$owner.AdvanceMapTeleportRequest(System.Single)"
    "M:$owner.TickMapTeleport(System.Single)"
    "M:$owner.ResetMapTeleportPending"
    "M:$owner.ExecuteMapTeleport(EtgMultiplayer.RoomHandler)"
    "M:$owner.ObserveMapTeleportArrival(System.Single)"
)
$prefix = @'
using System;
using System.Text;
namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin {
'@
$suffix = @'
    const int Floor = 3;
    bool IsClient = true, sessionStarted = true, ready = true;
    int myFloor = Floor, sends, logs;
    readonly RoomHandler source = new RoomHandler(), target = new RoomHandler();
    readonly PlayerController one = new PlayerController(), two = new PlayerController();
    static int checks;
    EtgMultiplayerPlugin() {
        one.CurrentRoom = two.CurrentRoom = source;
        GameManager.Instance = new GameManager { AllPlayers = new[] { one, two } };
        Time.unscaledTime = 0;
    }
    void SendMapTeleportRequest() { sends++; }
    void LogBoth(string text) { logs++; }
    bool CanDispatchMapTeleport(RoomHandler room, out PlayerController[] players) {
        players = GameManager.Instance.AllPlayers;
        return room == target && ready;
    }
    bool MapTeleportClientReady(GameManager manager, RoomHandler room) { return ready && room == target; }
    void Begin() {
        mapTeleportRequest.Begin(myFloor);
        mapTeleportRequest.RecordSend(Time.unscaledTime);
        mapTeleportPendingRoom = target;
        ExecuteMapTeleport(target);
    }
    void Tick(float now) { Time.unscaledTime = now; TickMapTeleport(0); }
    void Retired(long completed, long cancelled, string label) {
        Check(mapTeleportTail.mapTeleportExecuted == completed && mapTeleportTail.mapTeleportCancelled == cancelled
            && mapTeleportArrival == null && mapTeleportTail.mapTeleportArrivalUntil == 0 && mapTeleportRequest.Id == 0
            && mapTeleportPendingRoom == null && mapTeleportTail.mapTeleportTimeouts == 0 && sends == 0, label);
    }
    static void Check(bool ok, string label) {
        if (!ok) throw new Exception(label);
        checks++;
        Console.WriteLine("PASS " + label);
    }
    static void TimeLimit() {
        float deadline = MapTeleportArrivalRules.Deadline(7.5f);
        Check(deadline == 11.5f && !MapTeleportArrivalRules.HasExpired(11.499f, deadline)
            && MapTeleportArrivalRules.HasExpired(11.5f, deadline), "pure four-second deadline is inclusive");
        var p = new EtgMultiplayerPlugin();
        p.Begin(); p.Tick(3.999f);
        Check(p.mapTeleportArrival != null && p.mapTeleportTail.mapTeleportExecuted == 0, "arrival still pending just below 4s");
        p.one.Arrive(p.target); p.two.Arrive(p.target); p.Tick(4f);
        p.Retired(0, 1, "4s equality cancels before crediting arrival; not request timeout");
    }
    static void Membership() {
        var p = new EtgMultiplayerPlugin(); p.Begin();
        p.one.Arrive(p.target); p.two.Arrive(p.target);
        var replacement = new PlayerController(); replacement.Arrive(p.target);
        GameManager.Instance.AllPlayers = new[] { p.one, replacement }; p.Tick(1);
        p.Retired(0, 1, "same-count player replacement cancels");
        p = new EtgMultiplayerPlugin(); p.Begin();
        p.one.Arrive(p.target); p.two.Arrive(p.target);
        GameManager.Instance.AllPlayers = new[] { p.two, p.one }; p.Tick(1);
        p.Retired(0, 1, "same-player reorder cancels");
    }
    static void Reentry() {
        var p = new EtgMultiplayerPlugin();
        p.one.OnDispatch = p.ResetMapTeleportPending;
        p.Begin();
        Check(p.one.Dispatches == 1 && p.two.Dispatches == 0, "synchronous native reset stops dispatch to remaining players");
        p.Retired(0, 1, "synchronous reset cancels its observer exactly once");
        p = new EtgMultiplayerPlugin();
        p.one.OnDispatch = delegate {
            p.ResetMapTeleportPending();
            p.one.OnDispatch = null;
            p.Begin();
            throw new InvalidOperationException("retired native dispatch");
        };
        p.Begin();
        Check(p.logs == 1 && p.mapTeleportArrival != null && p.one.Dispatches == 2 && p.two.Dispatches == 1,
            "exception from retired dispatch does not clear replacement observation");
        p.one.Arrive(p.target); p.two.Arrive(p.target); p.Tick(1);
        p.Retired(1, 1, "replacement transaction can finish after retired native exception");
    }
    static void Evidence() {
        var p = new EtgMultiplayerPlugin(); p.one.Silent = true; p.Begin();
        p.one.CurrentRoom = p.target; p.two.Arrive(p.target); p.Tick(1);
        Check(p.mapTeleportArrival != null && p.mapTeleportTail.mapTeleportExecuted == 0, "walking after silent refusal is not native arrival");
        p.Tick(4); p.Retired(0, 1, "silent refusal expires without success");
        p = new EtgMultiplayerPlugin(); p.one.CurrentRoom = p.target; p.one.CanReturnTeleport = true;
        p.one.Silent = true; p.Begin(); p.two.Arrive(p.target); p.Tick(1);
        Check(p.mapTeleportTail.mapTeleportExecuted == 0, "already returnable in target room is not new evidence");
        p.Tick(4); p.Retired(0, 1, "same-room silent refusal expires");
        p = new EtgMultiplayerPlugin(); p.one.CurrentRoom = p.target; p.one.CanReturnTeleport = true;
        p.Begin(); p.two.Arrive(p.target); p.Tick(1);
        Check(p.mapTeleportTail.mapTeleportExecuted == 0, "same-room input lock proves dispatch, not completion");
        p.one.Arrive(p.target); p.Tick(2);
        p.Retired(1, 0, "same-room completion requires return enabled and input recovered");
    }
    static void Staggered() {
        var p = new EtgMultiplayerPlugin(); p.Begin();
        p.one.Arrive(p.target); p.Tick(1);
        Check(p.mapTeleportTail.mapTeleportExecuted == 0, "first traveller alone does not complete");
        p.one.CurrentRoom = p.source; p.two.Arrive(p.target); p.Tick(2);
        Check(p.mapTeleportTail.mapTeleportExecuted == 0, "arrival evidence is not latched across observations");
        p.one.Arrive(p.target); p.Tick(3); p.Tick(3.5f);
        p.Retired(1, 0, "staggered travellers complete exactly once together");
        Check(MapTeleportArrivalRules.HasArrivalEvidence(true, false, false, true)
            && !MapTeleportArrivalRules.HasArrivalEvidence(false, true, false, true),
            "new return availability is evidence only in target room");
    }
    static int MeasureRules(int iterations) {
        int sum = 0;
        for (int i=0; i<iterations; i++) {
            bool locked = (i & 1) == 0;
            bool couldReturn = (i & 2) == 0;
            bool inTarget = (i & 4) == 0;
            bool needs = MapTeleportArrivalRules.NeedsReturnEvidence(inTarget, locked, couldReturn);
            if (!MapTeleportArrivalRules.HasExpired(1f, MapTeleportArrivalRules.Deadline(0))
                && MapTeleportArrivalRules.HasArrivalEvidence(inTarget, locked, couldReturn, needs)
                && MapTeleportArrivalRules.SameRoomComplete(true, true)) sum++;
        }
        return sum;
    }
    public static void RunArrivalTests() {
        TimeLimit(); Membership(); Reentry(); Evidence(); Staggered();
        for (int i=0; i<8; i++) MeasureRules(8192);
        long start = GC.GetAllocatedBytesForCurrentThread();
        int result = MeasureRules(100000);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Check(result == 37500 && bytes == 0, "100000 warm pure-rule iterations, allocated " + bytes + " B");
        Console.WriteLine("PASS #2429 MapTeleport arrival: " + checks + " checks (C# 5, in memory)");
    }
}
public class RoomHandler {}
public enum PlayerInputState { AllInput, NoInput }
public class PlayerController {
    public RoomHandler CurrentRoom;
    public bool CanReturnTeleport, Silent;
    public int Dispatches;
    public Action OnDispatch;
    public PlayerInputState CurrentInputState;
    public void AttemptTeleportToRoom(RoomHandler room) {
        Dispatches++;
        if (!Silent) CurrentInputState = PlayerInputState.NoInput;
        if (OnDispatch != null) OnDispatch();
    }
    public void Arrive(RoomHandler room) {
        CurrentRoom = room;
        CanReturnTeleport = true;
        CurrentInputState = PlayerInputState.AllInput;
    }
}
public class GameManager {
    public static GameManager Instance;
    public PlayerController[] AllPlayers;
}
public static class Time { public static float unscaledTime; }
}
'@
$fixture = New-TestProjection -Index $index -MemberIds $ids -Prefix $prefix -Suffix $suffix
$code = ($fixture.Code, $request, $rules) -join [Environment]::NewLine
# The index keeps grouped declarations intact; unrelated counters are not used by this slice.
Add-Type -TypeDefinition $code -CompilerOptions ($fixture.CompilerOptions + '/nowarn:0169,0649')
[EtgMultiplayer.EtgMultiplayerPlugin]::RunArrivalTests()
