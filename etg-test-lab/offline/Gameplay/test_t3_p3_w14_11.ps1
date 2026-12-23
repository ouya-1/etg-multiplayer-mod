$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$t=[IO.File]::ReadAllText((Join-Path $root 'src/Networking/EtgMultiplayerDragunIntroTransport.cs'))
$b=[IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerDragunBridge.cs'))
if ($t.Contains('partial class EtgMultiplayerPlugin') -or !$t.Contains('internal static class DragunIntroTransportController')) {throw 'Transport exit'}
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$o=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::new([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$node=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($b,$o).GetRoot()
if($node.ContainsDiagnostics){throw 'C#5 bridge syntax'}
$p=$node.Members[0].Members[0]
$names=@('DragunIntroStream','DragunIntroTransportState','DragunIntroCaptureState','dragunIntroStreams','dragunIntroCaptureState','dragunIntroTransportState','HandleDragunIntro','TickDragunIntroStreams','ClearDragunIntroStreams','ClearDragunIntroCaptures','ShouldAcceptDragunIntroForWorld')
$parts=@(foreach($m in $p.Members){$n=$m.Identifier.ValueText;if($m.Declaration){$n=$m.Declaration.Variables[0].Identifier.ValueText};if($n -cin $names -or ($m.ExplicitInterfaceSpecifier -and $m.ExplicitInterfaceSpecifier.Name.ToString() -ceq 'DragunIntroTransportController.IPort')){$m.ToString()}})
if($parts.Count -ne ($names.Count+9)){throw "Missing actual adapter: $($parts.Count)"}
$body=$parts -join [Environment]::NewLine
$fixtures=@'
namespace UnityEngine { public static class Time {public static float unscaledTime;} }
namespace Dungeonator { public class Dungeon{} public class RoomHandler{} }
namespace EtgMultiplayer {
 class DragunIntroCapture{} class DraGunIntroDoer{} class DraGunController{}
 class AIActor {public T GetComponent<T>() where T:class,new(){return new T();}}
 class GameManager {public static GameManager Instance=new GameManager(); public bool IsLoadingLevel; public Dungeonator.Dungeon Dungeon=new Dungeonator.Dungeon();public Player PrimaryPlayer=new Player();}
 class Player {public Dungeonator.RoomHandler CurrentRoom=new Dungeonator.RoomHandler();}
 class DragunIntroResources {public DragunIntroResources(AIActor prefab){}}
 class DragunIntroVisual {public Dungeonator.RoomHandler CurrentRoom;public Func<bool> YieldToDeathView;public int Applies,Disposals; public DragunIntroVisual(int id,DragunIntroResources r){} public void Apply(DragunIntroWire.Frame frame,bool assembled){if(!assembled)throw new Exception();Applies++;} public void Dispose(){Disposals++;}}
 public partial class EtgMultiplayerPlugin : DragunIntroTransportController.IPort {
 class EnemyState {public AIActor actor; public string guid="dragun";}
 bool IsClient=true,sessionStarted=true,flow,ready=true;object bossDeathView;
 const byte ProtocolRevision=WireProtocol.Revision;
 Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
 bool IsClientDragunWorldReady(GameManager gm){return ShouldAcceptDragunIntroForWorld(gm!=null,gm.IsLoadingLevel,gm.Dungeon!=null,true,false,false,ready);}
 bool IsEnemyTombstoned(int id){return false;}
 bool DragunIntroReplicaInRoom(EnemyState state,Dungeonator.RoomHandler room){return room==GameManager.Instance.PrimaryPlayer.CurrentRoom;}
 bool TryGetBossChildrenActor(int id,out AIActor actor){EnemyState z;bool found=enemyStates.TryGetValue(id,out z);actor=found?z.actor:null;return found;}
 AIActor ResolveEnemyResourcePrefab(string guid){return new AIActor();}
 void LogBoth(string s){} void LogDragunIntroApply(){}
 __REAL__
 static int checks;
 static void C(bool ok,string n){if(!ok)throw new Exception(n);checks++;}
 static byte[] Packet(int id,int seq,bool end){return DragunIntroWire.Encode(new DragunIntroWire.Frame{Enemy=(ushort)id,Sequence=(uint)seq,Ended=end,Parts=new DragunIntroWire.Part[0]},ProtocolRevision)[0];}
 public static int W1411(){var p=new EtgMultiplayerPlugin();var other=new EtgMultiplayerPlugin();var gm=GameManager.Instance;
 p.ready=false;p.HandleDragunIntro(Packet(1,1,false));C(p.dragunIntroStreams.Count==0,"physical gate");p.ready=true;
 for(int id=1;id<=33;id++)p.HandleDragunIntro(Packet(id,1,false)); C(p.dragunIntroStreams.Count==32&&!p.dragunIntroStreams.ContainsKey(33)&&p.dragunIntroTransportState.dragunIntroStreamsDropped==1,"capacity");
 C(other.dragunIntroStreams.Count==0,"instance");p.enemyStates[1]=new EnemyState{actor=new AIActor()}; Time.unscaledTime=0.35f;p.TickDragunIntroStreams();
 var s=p.dragunIntroStreams[1];var v=s.View;C(v!=null&&v.Applies==1,"fresh equality");p.TickDragunIntroStreams();C(v.Applies==1&&p.dragunIntroTransportState.dragunIntroApplySameSeq==1,"no duplicate apply");
 Time.unscaledTime=0.3501f;p.TickDragunIntroStreams();C(s.View==null&&v.Disposals==1&&!s.Closed,"stale");
 p.HandleDragunIntro(Packet(1,1,false));p.TickDragunIntroStreams();C(s.View==null,"duplicate cannot revive");
 p.HandleDragunIntro(Packet(1,2,false));p.TickDragunIntroStreams();C(s.View!=null&&s.LastDrawnSequence==2,"new frame resumes"); v=s.View;p.HandleDragunIntro(Packet(1,3,true));C(s.Closed&&s.View==null&&v.Disposals==1,"ended");
 p.HandleDragunIntro(Packet(1,4,false));C(s.Closed&&s.Frame.Sequence==3,"retained terminal");
 p.enemyStates[2]=new EnemyState{actor=new AIActor()};p.HandleDragunIntro(Packet(2,2,false));p.TickDragunIntroStreams();C(p.dragunIntroStreams[2].View!=null,"second bind");
 gm.IsLoadingLevel=true;p.TickDragunIntroStreams();C(p.dragunIntroStreams.Count==2&&p.dragunIntroStreams[2].Closed,"unbound removed/bound retained");
 var gen=p.dragunIntroCaptureState.dragunIntroCaptureGeneration;p.ClearDragunIntroStreams();C(p.dragunIntroStreams.Count==0&&ReferenceEquals(gen,p.dragunIntroCaptureState.dragunIntroCaptureGeneration),"stream reset only");p.ClearDragunIntroCaptures();C(!ReferenceEquals(gen,p.dragunIntroCaptureState.dragunIntroCaptureGeneration),"generation reset");return checks;}
 }}
'@
$init=($parts | Where-Object {$_ -match 'private void ClearDragunIntroCaptures\('})
if ($init.IndexOf('ClearDragunIntroStreams();') -lt 0 -or $init.IndexOf('ClearDragunIntroStreams();') -gt $init.IndexOf('dragunIntroCaptureGeneration = new object();')) { throw 'capture cleanup order' }
$wireFiles=@('EtgMultiplayerDragunIntroWire.cs','EtgMultiplayerBossChildrenWire.cs','EtgMultiplayerProtocol.cs','EtgMultiplayerReliableStream.cs')
$imports=@('using EtgMultiplayer;')
$wireUnits=@(foreach ($leaf in $wireFiles) {
    $found=@(Get-ChildItem (Join-Path $root src) -Recurse -File -Filter $leaf)
    if($found.Count -ne 1){throw "Source count: $leaf"}
    $unit=[IO.File]::ReadAllText($found[0].FullName)
    $imports+=@([regex]::Matches($unit,'(?m)^using [^;\r\n]+;') | ForEach-Object Value)
    [regex]::Replace($unit,'(?m)^using [^;\r\n]+;','')
})
$wireTest=[IO.File]::ReadAllText((Join-Path $root 'etg-test-lab/contracts/DragunIntroWireTests.cs'))
$wireUnits+=[regex]::Replace($wireTest,'(?m)^using [^;\r\n]+;','')
$allUsing=@($imports + @([regex]::Matches($t,'(?m)^using [^;\r\n]+;') | ForEach-Object Value) | Select-Object -Unique)
$src=($allUsing -join [Environment]::NewLine)+[Environment]::NewLine+([regex]::Replace($t,'(?m)^using [^;\r\n]+;',''))+[Environment]::NewLine+($wireUnits -join [Environment]::NewLine)+[Environment]::NewLine+$fixtures.Replace('__REAL__',$body)
Add-Type -TypeDefinition $src -CompilerOptions '/langversion:5','/nowarn:0649,0169,0414'
Write-Output ("W14-11 PASS: C#5 actual controller/bridge, checks="+[EtgMultiplayer.EtgMultiplayerPlugin]::W1411())
[DragunIntroWireTests]::Main()
