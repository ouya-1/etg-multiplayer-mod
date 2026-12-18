#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$envDir = Join-Path $root 'src/Gameplay/ItemsAndOther/Environment'
$domain = [IO.File]::ReadAllText((Join-Path $envDir 'EtgMultiplayerMovingHazards.cs'))
$physics = [IO.File]::ReadAllText((Join-Path $envDir 'EtgMultiplayerMovingHazardPhysics.cs'))
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Parse-Source($text) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text,$options)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw "C# 5 syntax: $($tree.GetDiagnostics())" }
    $tree.GetRoot()
}
$ns = (Parse-Source $domain).Members[0]
if (($ns.Members.Identifier.Text -ccontains 'EtgMultiplayerPlugin') -or
    @($ns.Members | Where-Object { $_.Identifier.Text -ceq 'MovingHazardReplication' -and $_.Modifiers.ToString() -ceq 'internal static' }).Count -ne 1) {
    throw 'Moving hazard standalone owner'
}
$plugin = (Parse-Source $physics).Members[0].Members[0]
$baselinePath = 'src/Gameplay/ItemsAndOther/Environment/EtgMultiplayerMovingHazardPhysics.cs'
$old = (& git -C $root show "5b1805430:$baselinePath") -join [Environment]::NewLine
if ($LASTEXITCODE) { throw 'Missing W11 baseline' }
$oldPlugin = (Parse-Source $old).Members[0].Members[0]
foreach ($name in 'InstallMovingHazardPhysics','MovingHazardNodeWaitTranspiler','MovingHazardPhysicsTranspiler',
    'MovingHazardPathDeparturePrefix','MovingHazardPathDestroyedPrefix','MovingHazardNodeInvoke',
    'MovingHazardPathEndEnabled','MovingHazardReadMovementPixels','QueueMovingHazardCorrection',
    'MovingHazardPreMovement','MovingHazardPostMovement','ClearMovingHazardCorrections') {
    $before = @($oldPlugin.Members | Where-Object { $_.Identifier.Text -ceq $name })
    $after = @($plugin.Members | Where-Object { $_.Identifier.Text -ceq $name })
    if ($before.Count -ne 1 -or $after.Count -ne 1) { throw "Missing physics method $name" }
    $live = $after[0].ToString().Replace("MovingHazardReplication.ComputeMovingHazardCorrection","ComputeMovingHazardCorrection").Replace("`r",'')
    if ($live -cne $before[0].ToString().Replace("`r",'')) { throw "Physics drift: $name" }
}
foreach ($call in 'MovingHazardReplication.SampleMovingHazards(this,','MovingHazardReplication.RebuildMovingHazardCache(data,',
    'MovingHazardReplication.AcceptSequence(ref movingHazardsState.movingHazardRxSeq, seq)','MovingHazardReplication.NextSequence(ref movingHazardsState.movingHazardTxSeq)') {
    if (!$physics.Contains($call)) { throw "Missing adapter call: $call" }
}
$wire = [IO.File]::ReadAllText((Join-Path $root 'src/Networking/EtgMultiplayerMovingHazardWire.cs'))
$wireType = (Parse-Source $wire).Members[0].Members[0]
$wireParts = @($wireType.Members | Where-Object { $_.Modifiers.Text -contains 'const' -or $_.Identifier.Text -ceq 'Record' } | ForEach-Object ToString)
$stubs = @'
namespace HarmonyLib { static class AccessTools { public static System.Reflection.FieldInfo Field(System.Type t,string n) { return t.GetField(n); } } }
namespace UnityEngine {
 public struct Vector2 { public float x,y; public static Vector2 operator +(Vector2 a,Vector2 b) { return new Vector2 {x=a.x+b.x,y=a.y+b.y}; } }
 public struct Vector3 { public float x,y,z; public static explicit operator Vector2(Vector3 p) {return new Vector2{x=p.x,y=p.y};} }
 public static class Time {public static float time;}
 public static class Mathf { public static int Clamp(int v,int min,int max) {return Math.Min(max,Math.Max(min,v));}
 public static int RoundToInt(float f) {return (int)Math.Round(f);} public static float Max(float x,float y) {return Math.Max(x,y);} }
}
namespace Dungeonator {
 public class RoomHandler {public Area area = new Area(); public Hierarchy hierarchyParent = new Hierarchy();}
 public class DungeonData {public List<RoomHandler> rooms=new List<RoomHandler>();}
}
public class Area {public IntVector2 basePosition;}
public struct IntVector2 {public int x,y;}
public class Hierarchy {public object[] objects = new object[0]; public T[] GetComponentsInChildren<T>(bool inactive) {
 var l = new List<T>(); foreach(object o in objects) if(o is T) l.Add((T)o); return l.ToArray(); } }
public class MovingPlatform {public bool StaticForPitfall;public IntVector2 Size;}
public class PathingTrapController {}
public class SpeculativeRigidbody {public bool PathMode;}
public class Node {public Vector2 RoomPosition;}
public class PathGrid {public List<Node> nodes = new List<Node>{new Node(),new Node()};}
public class Pose {public Vector3 position,eulerAngles;}
public class Visual {public Pose transform = new Pose();}
public class SpinningTrapController : Visual {public float m_rotation;public Visual spinningObject = new Visual();}
public class PathMover : Visual {public int CurrentIndex,m_currentIndexDelta,PathStartNode;public float PathSpeed;public bool Paused,invoking;
 public object item; public T GetComponent<T>() where T:class {return item as T;} public bool IsInvoking(string n){return invoking;}
 public PathGrid Path=new PathGrid();public SpeculativeRigidbody specRigidbody=new SpeculativeRigidbody();public Vector2 nodeOffset;}
namespace EtgMultiplayer {
 internal sealed class EtgMultiplayerPlugin {
 public bool IsOccupiedMovingHazardRoom(RoomHandler r,RoomHandler local,DungeonData data) {return r==local;}
 public bool TryReadMovingHazardWait(PathMover mover,out float deadline,out uint sequence){deadline=12;sequence=9;return true;}
 }
 internal static class MovingHazardWire {
'@
$fixture = @'
 }
 public static class W1109Probe {
 static int checks;
 static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);++checks;}
 static void Position(float x,int index,int mode,float expect){
    float px,py;Check(MovingHazardReplication.ComputeMovingHazardCorrection(0,0,x,0,1,index,out px,out py)==mode && px==expect && py==0, "position "+x+" index "+index);
 }
 public static int Run(){
    Position(.35f,1,0,0);Position(.36f,1,1,.18f);Position(2.5f,1,1,1.25f);Position(2.51f,1,2,2.51f);Position(.01f,2,2,.01f);
    Check(!MovingHazardReplication.ShouldCorrectSpinningTrapAngle(358,3),"wrapped positive boundary");
    Check(!MovingHazardReplication.ShouldCorrectSpinningTrapAngle(3,358),"wrapped negative boundary");
    Check(MovingHazardReplication.ShouldCorrectSpinningTrapAngle(357,3),"wrapped positive outside");
    Check(MovingHazardReplication.ShouldCorrectSpinningTrapAngle(3,357),"wrapped negative outside");
    uint seq=uint.MaxValue;Check(MovingHazardReplication.NextSequence(ref seq)==1 && seq==1,"TX zero skip");
    seq=0;Check(MovingHazardReplication.AcceptSequence(ref seq,uint.MaxValue) && seq==uint.MaxValue,"first RX");
    Check(MovingHazardReplication.AcceptSequence(ref seq,1) && seq==1,"RX wrap");
    Check(!MovingHazardReplication.AcceptSequence(ref seq,1) && seq==1,"duplicate");
    Check(!MovingHazardReplication.AcceptSequence(ref seq,uint.MaxValue) && seq==1,"stale past wrap");
    var d=new DungeonData();var r=new RoomHandler();var other=new RoomHandler();d.rooms.Add(r);d.rooms.Add(other);
    var m=new PathMover {item=new PathingTrapController(),Paused=true,invoking=true,m_currentIndexDelta=-1,CurrentIndex=1,PathSpeed=3};
    var spin=new SpinningTrapController{m_rotation=8};var excluded=new PathMover{item=new MovingPlatform{StaticForPitfall=true}};
    var platform=new PathMover{item=new MovingPlatform{Size=new IntVector2{x=2,y=3}}};
    r.hierarchyParent.objects=new object[]{spin,m,excluded,platform};other.hierarchyParent.objects=new object[]{new SpinningTrapController()};
    other.area.basePosition=new IntVector2{x=4,y=7};
    var paths=new List<MovingPathHazardEntry>();var pi=new Dictionary<int,MovingPathHazardEntry>();
    var spins=new List<MovingSpinHazardEntry>();var si=new Dictionary<int,MovingSpinHazardEntry>();
    MovingHazardReplication.RebuildMovingHazardCache(d,2,paths,pi,spins,si);
    Check(paths.Count==2 && pi.Count==2 && spins.Count==2 && si.Count==2,"cache counts/filter");
    int id=paths[0].id;Check(id>0 && pi[id].mover==m && paths[1].mover==platform,"cache identity/order");
    MovingHazardReplication.RebuildMovingHazardCache(d,2,paths,pi,spins,si);
    Check(paths.Count==2 && paths[0].id==id && pi[id]==paths[0],"stable rebuild");
    var owner=new EtgMultiplayerPlugin();var samples=new List<MovingHazardWire.Record>();Time.time=10;
    MovingHazardReplication.SampleMovingHazards(owner,r,d,paths,spins,samples);
    Check(samples.Count==3 && samples[0].Id==id && samples[1].Kind==2 && samples[2].Kind==3,"occupied/path-first");
    Check(samples[0].Flags==11 && samples[0].CurrentIndex==1 && samples[0].Value==3 && samples[0].WaitSeconds==2 && samples[0].WaitSequence==9,"delayed record");
    for(int i=0;i<32;++i)paths.Add(paths[0]);MovingHazardReplication.SampleMovingHazards(owner,r,d,paths,spins,samples);
    Check(samples.Count==32 && samples[31].Kind==1,"path-first cap");
    MovingHazardReplication.ApplySpinAngle(spin,13);Check(spin.m_rotation==8,"spin ignore");
    MovingHazardReplication.ApplySpinAngle(spin,14);Check(spin.m_rotation==14,"spin apply");
    return checks;
 }
 }
}
'@
Add-Type -TypeDefinition ($domain + $stubs + ($wireParts -join [Environment]::NewLine) + $fixture) -CompilerOptions '/langversion:5','/nowarn:0649'
$count = [EtgMultiplayer.W1109Probe]::Run()
"PASS W11-09: $count runtime checks on complete C#5 domain with engine stubs; 12 physics bodies and 4 adapter call sites. No product DLL or Unity."
