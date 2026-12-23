#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$repo = Join-Path $PSScriptRoot '../../..'
. (Join-Path $repo 'tools/test_input_index.ps1')

$files = @(
    'World/EtgMultiplayerFloors.cs','World/EtgMultiplayerFloorTransitionTrace.cs','World/EtgMultiplayerExits.cs',
    'World/EtgMultiplayerRooms.cs','World/EtgMultiplayerRoomMusic.cs','World/EtgMultiplayerRoomPresentation.cs',
    'World/EtgMultiplayerRoomLighting.cs','World/EtgMultiplayerRoomLightingVisual.cs','World/EtgMultiplayerDoorLordScene.cs',
    'World/EtgMultiplayerNpcShopRecovery.cs','Diagnostics/EtgMultiplayerPerfSwitches.cs',
    'Presentation/EtgMultiplayerCameraZoom.cs','Runtime/EtgMultiplayerMod.cs','Networking/EtgMultiplayerProtocol.cs'
) | ForEach-Object { Join-Path $repo "src/$_" }
$index = New-TestInputIndex -SourceFiles $files
function I7Source([string]$type, [string[]]$members) {
    $t = $index.Compilation.GetTypeByMetadataName("EtgMultiplayer.$type")
    if (!$t) { throw "Missing production type: $type" }
    $found = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($ref in $t.DeclaringSyntaxReferences) {
        $decl = $ref.GetSyntax([Threading.CancellationToken]::None)
        if (!$members) { $decl.ToString(); continue }
        foreach ($m in $decl.Members) {
            $names = if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                $m.Declaration.Variables | ForEach-Object { $_.Identifier.ValueText }
            } else { $m.Identifier.ValueText }
            $selected = @($names | Where-Object { $_ -cin $members })
            if ($selected.Count) {
                $m.ToString()
                foreach ($n in $selected) { $null = $found.Add($n) }
            }
        }
    }
    foreach ($n in $members) { if (!$found.Contains($n)) { throw "Missing production member: $type.$n" } }
}
$plugin = 'EtgMultiplayerPlugin'
$members = @(
    'MaxPeers','FloorsState','floorsState','TimedOutFloorGate','ArmTimedOutFloorGate','ClearTimedOutFloorGate',
    'ShouldSuppressTimedOutFloor','DeferredFloorSlots','DeferredFloorRequest','DeferredFloorPending','ClearDeferredFloorRequests',
    'TickSectionsTailState','tickTail','BeginFloorTransitionTrace','TraceFloorTransitionPacket','TraceFloorTransition',
    'ExitsState','exitsState','exitControllers','ClearExitState','RoomsState','roomsState',
    'RoomPresentationState','roomPresentationState','roomLightingVisual','RoomLightingVisualEnabled','RoomLightingVisualIsClient',
    'DoorLordSceneState','doorLordState','ClearDoorLordScene','NpcShopRecoveryState','npcShopRecoveryState','npcShopRuntimes','ResetNpcShopRecovery'
)
$projection = (I7Source $plugin $members) -join [char]10
$lighting = (I7Source 'RoomLightingVisual' @('RoomLightingVisualState','lightingState','RoomLightingSuppressionAnchorCore',
    'lightingSuppressionAnchor','ForgetRoomLightingVisual')) -join [char]10
$flow = (I7Source 'RoomPresentationFlow' @('RoomWater','OccDiagRoomStat')) -join [char]10
$window = I7Source 'EtgMultiplayerPlugin+FloorWindowState'

$fixture = @"
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
namespace I7Candidate {
static class WireProtocol { $(I7Source 'WireProtocol' @('MaxPeers')) }
namespace UnityEngine { public static class Random { public struct State {} } }
struct PeerHandle {} struct Vector2 {}
class Dungeon {} class RoomHandler {} class PlayerController {} class Component {} class AIActor {}
class CameraController {
    public float OverrideZoomScale, CurrentZoomScale; public bool ManualControl;
    public void SetZoomScaleImmediate(float z) { OverrideZoomScale = CurrentZoomScale = z; }
}
class Pixelator { public static Pixelator Instance; public static bool HasInstance { get { return Instance != null; } } }
class GameManager { public static GameManager Instance; public static bool HasInstance { get { return Instance != null; } } public CameraController MainCameraController; }
static class Mathf {
    public static float Min(float x,float y) { return Math.Min(x,y); }
    public static float Max(float x,float y) { return Math.Max(x,y); }
    public static float Clamp(float x,float a,float b) { return Max(a,Min(x,b)); }
    public static float Abs(float x) { return Math.Abs(x); }
}
class ExitController {} class ElevatorDepartureController {} class DoorLordScene {}
class NpcShopRuntime {} class NpcShopRecovery {} class tk2dSpriteAnimator {} class BaseShopController {}
class FloorDescriptor { public uint epoch; public int generation; public string scene; }
static class WireSessionKey { public static string ShortId(Guid id) { return id.ToString("N"); } }
static class Time { public static float realtimeSinceStartup=1f, unscaledTime=1f; public static int frameCount=1; }
static class TickSectionObserver { internal class State {} }
static class RoomPresentationFlow { $flow }
$(I7Source 'CameraZoom')
$(I7Source 'FloorPacketTraceGate')
$(I7Source 'FloorTransitionTrace')
internal sealed class RoomLightingVisual { $lighting }
public sealed class I7Probe : FloorTransitionTrace.IOutput {
    bool IsClient = true, sessionStarted = true, hosting;
    Guid wireSessionId = Guid.NewGuid();
    string lastTrace;
    DoorLordScene removedScene;
    void FloorTransitionTrace.IOutput.WriteFloorTransition(string line, int tracedFloor) { lastTrace = line; }
    void LogBoth(string text) {}
    void RemoveDoorLordScene(DoorLordScene scene) { removedScene = scene; }
    $projection

    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    static T Read<T>(object box) {
        return (T)box.GetType().GetFields(Flags).Single(f => !f.IsStatic && f.FieldType == typeof(T)).GetValue(box);
    }
    static void Check(bool ok, string why) { if (!ok) throw new InvalidOperationException(why); }
    static object Owned(object a, object b, string path) {
        foreach (var name in path.Split('.')) {
            var f = a.GetType().GetField(name, Flags);
            Check(f != null && !f.IsStatic && f.IsInitOnly, "owner field: " + path);
            a = f.GetValue(a); b = f.GetValue(b);
            Check(a != null && b != null && !ReferenceEquals(a,b), "shared owner: " + path);
        }
        foreach (var f in a.GetType().GetFields(Flags)) {
            if (f.IsLiteral) continue;
            Check(!f.IsStatic || (f.IsInitOnly && (f.FieldType.IsPrimitive || f.FieldType == typeof(string))),
                "static state: " + path + "." + f.Name);
            var v = f.GetValue(a);
            if (v != null && !f.FieldType.IsValueType && f.FieldType != typeof(string))
                Check(!ReferenceEquals(v,f.GetValue(b)), "shared state: " + path + "." + f.Name);
        }
        return a;
    }
    public static void Run() {
        var a = new I7Probe(); var b = new I7Probe();
        foreach (string path in new[] {"floorsState","tickTail.floorTrace","exitsState","roomsState","roomPresentationState",
            "roomPresentationState.zoom","roomLightingVisual.lightingState","roomLightingVisual.lightingSuppressionAnchor","doorLordState","npcShopRecoveryState"})
            Owned(a,b,path);
        var floor = new FloorDescriptor { epoch=3, generation=2, scene="test" };
        a.ArmTimedOutFloorGate(floor,"test");
        Check(a.ShouldSuppressTimedOutFloor(floor) && !b.ShouldSuppressTimedOutFloor(floor),"timeout gate ownership");
        floor.generation++;
        Check(!a.ShouldSuppressTimedOutFloor(floor),"next floor suppressed");
        a.ArmTimedOutFloorGate(floor,"test"); a.ClearTimedOutFloorGate();
        Check(!a.ShouldSuppressTimedOutFloor(floor),"timeout gate reset");
        a.ArmTimedOutFloorGate(floor,"test"); a.wireSessionId=Guid.NewGuid();
        Check(!a.ShouldSuppressTimedOutFloor(floor),"new wire session suppressed");

        var deferred = Read<DeferredFloorRequest[]>(a.floorsState);
        deferred[0] = new DeferredFloorRequest();
        Check(a.DeferredFloorPending()==1 && b.DeferredFloorPending()==0,"floor queue ownership");
        Read<DeferredFloorRequest[]>(b.floorsState)[0] = new DeferredFloorRequest();
        a.ClearDeferredFloorRequests("test"); a.ClearDeferredFloorRequests("test");
        Check(a.DeferredFloorPending()==0 && b.DeferredFloorPending()==1,"floor queue reset");

        a.BeginFloorTransitionTrace(floor); b.BeginFloorTransitionTrace(floor);
        a.TraceFloorTransitionPacket(255,FloorPacketTraceGate.Dispatch);
        a.TraceFloorTransition("check"); b.TraceFloorTransition("check");
        Check(a.lastTrace != null && b.lastTrace != null && a.lastTrace.Contains("FF:1") && !b.lastTrace.Contains("FF:1"),"trace ownership");
        a.BeginFloorTransitionTrace(floor);
        Check(!a.lastTrace.Contains("FF:1"),"trace reset");

        var exits = Read<List<ExitController>>(a.exitsState);
        exits.Add(new ExitController()); a.exitControllers.Add(new ElevatorDepartureController());
        b.exitControllers.Add(new ElevatorDepartureController()); a.ClearExitState();
        Check(exits.Count==0 && a.exitControllers.Count==0 && b.exitControllers.Count==1,"exit reset");
        var scenes = Read<Dictionary<int,DoorLordScene>>(a.doorLordState);
        var scene = new DoorLordScene(); scenes.Add(1,scene); a.ClearDoorLordScene();
        Check(scenes.Count==0 && ReferenceEquals(scene,a.removedScene),"door scene reset");
        a.npcShopRuntimes.Add(new BaseShopController(),new NpcShopRuntime());
        b.npcShopRuntimes.Add(new BaseShopController(),new NpcShopRuntime()); a.ResetNpcShopRecovery();
        Check(a.npcShopRuntimes.Count==0 && b.npcShopRuntimes.Count==1,"shop reset");

        Check(a.RoomLightingVisualEnabled && a.RoomLightingVisualIsClient,"client lighting disabled");
        a.IsClient=false; Check(!a.RoomLightingVisualEnabled && !a.RoomLightingVisualIsClient,"spectator lighting");
        a.hosting=true; Check(a.RoomLightingVisualEnabled,"host lighting disabled");
        a.sessionStarted=false; Check(!a.RoomLightingVisualEnabled,"lighting without session");
        var own = Owned(a,b,"roomLightingVisual.lightingState");
        var peer = Owned(b,a,"roomLightingVisual.lightingState");
        var room = own.GetType().GetField("lightingRoom",Flags);
        var reference = new RoomHandler(); room.SetValue(own,reference); room.SetValue(peer,reference);
        a.roomLightingVisual.GetType().GetMethod("ForgetRoomLightingVisual",Flags).Invoke(a.roomLightingVisual,null);
        Check(room.GetValue(own)==null && ReferenceEquals(room.GetValue(peer),reference),"lighting forget identity");
    }
}
}
"@

function Invoke-I7([string]$source, [string]$label, [string]$expectedFailure) {
    $types = Add-Type -TypeDefinition $source.Replace('namespace I7Candidate {',"namespace $label {") -PassThru -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
    $probe = @($types | Where-Object FullName -ceq "$label.I7Probe")
    if ($probe.Count -ne 1) { throw "Missing compiled probe: $label" }
    try { $probe[0]::Run() } catch {
        $actual = $_.Exception.GetBaseException()
        if (!$expectedFailure -or $actual -isnot [InvalidOperationException] -or $actual.Message -cne $expectedFailure) { throw }
        "REJECT $label : $expectedFailure"; return
    }
    if ($expectedFailure) { throw "Mutant survived: $label" }
    "PASS $label : per-instance state, identity and lifecycle"
}
Invoke-I7 $fixture I7Current ''
$owner = I7Source $plugin @('floorsState')
$badOwner = $fixture.Replace($owner, 'private static readonly FloorsState shared = new FloorsState(); private readonly FloorsState floorsState = shared;')
Invoke-I7 $badOwner I7Shared 'shared owner: floorsState'
$clear = I7Source $plugin @('ClearTimedOutFloorGate')
$badClear = $fixture.Replace($clear, 'private void ClearTimedOutFloorGate() {}')
Invoke-I7 $badClear I7NoReset 'timeout gate reset'

$floorTests = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'FloorWindowStateTests.cs'))
Add-Type -TypeDefinition ($floorTests + [char]10 + 'namespace EtgMultiplayer {' + [char]10 + $window + [char]10 + '}') -CompilerOptions '/langversion:5'
if ([EtgMultiplayer.FloorWindowStateTests]::Main() -ne 0) { throw 'Floor window' }
'PASS I7: World state owners and lifecycle, both mutation controls, floor window.'
