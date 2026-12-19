#requires -Version 7.0
# C# 5 product slices, plus the original ACK and transaction suites with updated source locations.
$ErrorActionPreference = 'Stop'
$testDir = $PSScriptRoot
$repo = [IO.Path]::GetFullPath((Join-Path $testDir "../../.."))
$src = Join-Path $repo 'src'
. (Join-Path $repo 'tools/test_input_index.ps1')
$script:fixtureSources=@(Get-EtgmSourceFile $src)
function FixtureSource([string]$leaf) {
    $hits=@($script:fixtureSources|Where-Object Name -ceq $leaf)
    if($hits.Count -ne 1){throw "Expected one source: $leaf; found $($hits.Count)"}
    $hits[0].FullName
}
function Source($n) { [IO.File]::ReadAllText((FixtureSource "EtgMultiplayer$n.cs")) }
function MatchOne($text,$pattern) {
    $found=[regex]::Matches($text,$pattern)
    if($found.Count -ne 1){throw "Expected one source match: $pattern"}
    $found[0]
}
function Member($text,$name) {
    (MatchOne $text "(?ms)^        (?:private|public) [^;{}\r\n]* $name\([^;{}]*\)\s*\{.*?^        \}").Value
}
$hit=Source HitCallbacksRoomItems
$room=Source RoomDamageControlSummons
$send=Source EnvActionSendSynergies
$sustained=Source ItemSustainedTxns
$chest=Source ChestMimicPassives
$mimicCore=(MatchOne (Source ChestMimicFloorCore) '(?ms)^    internal sealed class ChestMimicFloorCore\s*\{.*?^    \}').Value
$mimicField=(MatchOne $chest '(?m)^        private readonly ChestMimicFloorCore chestMimicFloor = new ChestMimicFloorCore\(\);').Value
$rules=Source MasteryHiddenFloorRules
$environment=Source Environment
foreach($name in 'ApplyManagedRadialSlow','HostRadialSlowNewEnemiesRoutine','ClientActiveSummonLifespanRoutine','ApplyBracketKeyTrapPrefix'){
    $null=Member $room $name
}
$sendBody=Member $send SendCustomEnvironmentTrapRequest
$null=MatchOne $sendBody '(?s)customId = EnvironmentWirePickupId\(customId\);.*?uint txn = ResolveEnvironmentTransaction\(\);.*?BuildEnvironmentTrapRequestPacket\(customId, position, txn, direction\).*?DispatchEnvironmentRequest\(packet, customId, txn\);'
$cadence=(MatchOne $send '(?ms)^        private sealed class SynergySendCadence\s*\{.*?^        \}').Value
$null=MatchOne $send '(?m)^        private readonly SynergySendCadence synergySendCadence = new SynergySendCadence\(\);'
foreach($field in 'clientPassiveGooperLastSentAt','clientWingsGoopLastSentAt','clientJetpackIgniteLastSentAt','clientDodgeRollSynergyGoopLastSentAt','clientGooperSynergyGoopLastSentAt'){
    $null=MatchOne $cadence "(?m)^            internal float $field = -999f;"
}
$guards=@{}
foreach($name in 'Relodestone','FortuneFavor'){
    $tokenField='host'+$name+'Tokens'
    $pattern='(?s)if \((?<guard>!'+$tokenField+'\.TryGetValue\(slot, out curToken\).*?)\)\s*\{'
    $guards[$name]=(MatchOne $sustained $pattern).Groups['guard'].Value
}
$reloadGuard=$guards.Relodestone
$fortuneGuard=$guards.FortuneFavor
$members=@(
    Member $hit TryReplayMagazineRackTrapPrefix
    Member $room ClientBracketKeyDoEffectFinalizer
    Member $chest ClientLocalGunDepletionChestOpenPrefix
    Member $chest ClientLocalGunDepletionChestOpenFinalizer
) -join [Environment]::NewLine
$ruleMembers=@(
    Member $rules ShouldReplayMagazineRackTrap
    Member $rules ShouldBypassHostChestOpenForClientLocalChest
) -join [Environment]::NewLine
$constants=@(
    foreach($n in 'EnvironmentPacketSize','EnvironmentTrap','EnvironmentFlipDirectionOffset'){
        (MatchOne $environment "(?m)^        private const (?:int|byte) $n = [^;]+;").Value
    }
    (MatchOne $hit '(?m)^        private const byte MagazineRackSpawnTrapAction = [^;]+;').Value
) -join [Environment]::NewLine
$code=@"
using System;
using System.Collections.Generic;
namespace UnityEngine {
 public static class Object {
  public static int Spawned;
  public static void Instantiate(object p,object pos,object rot,object parent){Spawned++;}
 }
}
namespace EtgMultiplayer {
$mimicCore
public sealed class EtgMultiplayerPlugin {
 static class MasteryHiddenFloorRules {
$ruleMembers
 }
$constants
 struct Vector2 {
   public float x,y;
   public Vector2(float a,float b){x=a;y=b;}
   public object ToVector3ZisY(){return x+y;}
 }
 static class Quaternion {public static readonly object identity=new object();}
 static class Time {public static float unscaledTime=10f;}
 sealed class GameObject {}
 sealed class Chest {public int GetInstanceID(){return 9;}}
 sealed class DamageEnemiesInRadiusItem {public bool PreventsReinforcements;}
 sealed class Peer {public int floor;public bool hasPos;}
 static EtgMultiplayerPlugin Instance;
 bool IsClient=true,sessionStarted=true;
 $( (MatchOne (Source EnvironmentState) '(?ms)^    internal sealed class EnvironmentReplayQueueCore\s*\{.*?^    \}').Value )
 internal sealed class FlippableCover {}
 $( (MatchOne $environment '(?m)^        internal const int EnvironmentReplaysPerFrame = [^;]+;').Value )
 sealed class EnvironmentFixtureState {
    $( (MatchOne (Source EnvironmentState) '(?m)^        internal readonly EnvironmentReplayQueueCore replayQueue = [^;]+;').Value )
    $( (MatchOne (Source EnvironmentState) '(?m)^        internal bool replayingEnvironment \{[^\r\n]+').Value )
 }
 readonly EnvironmentFixtureState environmentState=new EnvironmentFixtureState();
$mimicField
 $( (MatchOne (Source MagazineRackReplayFloorCore) '(?ms)^    internal sealed class MagazineRackReplayFloorCore\s*\{.*?^    \}').Value )
 $( (MatchOne $hit '(?m)^        private readonly MagazineRackReplayFloorCore magazineRackReplay = [^;]+;').Value )
 int myFloor=1,hostFloorCounter=1;
 static int clientProjectileRoomTargetsDepth;
 static GameObject prefab=new GameObject();
 static GameObject ResolveMagazineRackPrefab(){return prefab;}
 readonly Dictionary<int,int> hostRelodestoneTokens=new Dictionary<int,int>(),hostFortuneFavorTokens=new Dictionary<int,int>();
 readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
$members
 bool Relodestone(int slot,int token){int curToken;Peer remote;return !($reloadGuard);}
 bool Fortune(int slot,int token){int curToken;Peer remote;return !($fortuneGuard);}
 static int checks;
 static void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;}
 public static void Run41114(){
    var p=Instance=new EtgMultiplayerPlugin();
    var packet=new byte[EnvironmentPacketSize];packet[25]=EnvironmentTrap;
    packet[EnvironmentFlipDirectionOffset]=MagazineRackSpawnTrapAction;BitConverter.GetBytes(7).CopyTo(packet,8);
    bool ok=false;p.magazineRackReplay.RecordLocalUse(7,Time.unscaledTime);
    Check(!TryReplayMagazineRackTrapPrefix(p,packet,ref ok)&&ok&&UnityEngine.Object.Spawned==0,"local echo never instantiates");
    Time.unscaledTime+=16f;prefab=null;
    Check(!TryReplayMagazineRackTrapPrefix(p,packet,ref ok)&&!ok&&!p.magazineRackReplay.HasReplayed(7),"missing prefab remains retryable");
    prefab=new GameObject();
    Check(!TryReplayMagazineRackTrapPrefix(p,packet,ref ok)&&ok&&UnityEngine.Object.Spawned==1,"ready replay spawns once");
    Check(!TryReplayMagazineRackTrapPrefix(p,packet,ref ok)&&ok&&UnityEngine.Object.Spawned==1,"duplicate does not spawn");
    p.myFloor++;
    Check(!TryReplayMagazineRackTrapPrefix(p,packet,ref ok)&&ok&&UnityEngine.Object.Spawned==2,"new floor clears replay IDs");
    var item=new DamageEnemiesInRadiusItem{PreventsReinforcements=false};clientProjectileRoomTargetsDepth=1;
    ClientBracketKeyDoEffectFinalizer(item,null);
    Check(clientProjectileRoomTargetsDepth==1&&!item.PreventsReinforcements,"unentered key leaves outer state");
    ClientBracketKeyDoEffectFinalizer(item,true);
    Check(clientProjectileRoomTargetsDepth==0&&item.PreventsReinforcements,"key finalizer restores height and reinforcement flag");
    p.hostRelodestoneTokens[1]=9;p.hostFortuneFavorTokens[1]=20;p.remotePlayers[1]=new Peer{floor=1,hasPos=true};
    Check(p.Relodestone(1,9)&&p.Fortune(1,20),"current tokens run");
    p.hostRelodestoneTokens[1]++;p.hostFortuneFavorTokens[1]++;
    Check(!p.Relodestone(1,9)&&!p.Fortune(1,20)&&p.Relodestone(1,10)&&p.Fortune(1,21),"old token stops without replacing new token");
    p.remotePlayers[1].floor=2;Check(!p.Relodestone(1,10)&&!p.Fortune(1,21),"stale-floor effect stops");
    var chest=new Chest();p.chestMimicFloor.EnsureLocalFloor(p.myFloor);p.chestMimicFloor.TrackLocal(9);
    bool state;ClientLocalGunDepletionChestOpenPrefix(chest,out state);
    Check(state&&p.environmentState.replayingEnvironment,"tracked local chest bypasses host Open route");
    ClientLocalGunDepletionChestOpenFinalizer(chest,state);
    Check(!p.environmentState.replayingEnvironment&&!p.chestMimicFloor.IsLocal(9),"local chest marker is one-shot and restored");
    ClientLocalGunDepletionChestOpenPrefix(chest,out state);
    Check(!state&&!p.environmentState.replayingEnvironment,"other chest follows host request path");
    Console.WriteLine("PASS Stage 4.11–4.14: {0} C#5 product-slice checks",checks);
 }
}
}
"@
$type=Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+' -PassThru | Where-Object Name -eq 'EtgMultiplayerPlugin'
$type::Run41114()

# Run the legacy checks in fresh processes without writing files or sharing fixture types.
$pwsh = Join-Path $PSHOME 'pwsh.exe'
foreach ($suite in 'test_we_g1_g2_combat_batch_ack.ps1','test_stage2_7_env_txn_callers.ps1') {
    $path = Get-Item -LiteralPath (Join-Path $testDir $(if ($suite -ceq 'test_we_g1_g2_combat_batch_ack.ps1') { '../Gameplay/' + $suite } else { $suite })) -ErrorAction Stop
    if ($path -isnot [IO.FileInfo] -or ($path.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Invalid Stage 4 test suite path: $suite"
    } else {
        & $pwsh -NoProfile -NonInteractive -File $path.FullName
    }
    if ($LASTEXITCODE -ne 0) { throw "$suite exited $LASTEXITCODE" }
}
