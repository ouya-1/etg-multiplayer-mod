# In-memory C#5 production rules/wire and integration invariants
$ErrorActionPreference='Stop'
$src=Join-Path $PSScriptRoot '../src'
$i="$src/Gameplay/ItemsAndOther/EtgMultiplayer"
$wire=Get-Content -Raw "$src/Networking/EtgMultiplayerGoopWire.cs"
$rules=Get-Content -Raw "${i}MasteryHiddenFloorRules.cs"
$probe=@'
namespace EtgMultiplayer {
public static class M6Probe {
 static void Check(bool v){if(!v)throw new System.Exception("M6 assertion");}
 public static void Run(){
 foreach(int id in new int[]{0,65535,-1,65536}){
 bool valid=id>=0&&id<=65535;
 Check(MasteryHiddenFloorRules.ShouldForwardClientCheeseWheelCollision(true,true,true,id)==valid);
 Check(MasteryHiddenFloorRules.IsCheeseWheelEatEnemyTrapRequest(true,true,198,198,id)==valid);}
 foreach(bool vulnerable in new bool[]{true,false})
 Check(MasteryHiddenFloorRules.CanCheeseWheelEatEnemy(true,true,false,false,vulnerable,false,false,false,false,false,false,true,false)==vulnerable);
 Check(GoopWire.ValidateShape(GoopWire.BuildRequest(1,0,1,255),255));
 byte[] d=GoopWire.GunRequest(2,42,1,98,608,0,0,2,56,255);
 GoopWire.WriteSingle(d,26,12.5f);
 Check(GoopWire.ValidateShape(d,255)&&GoopWire.ReadSingle(d,26)==12.5f&&GoopWire.ReadUInt32(d,16)==98);
 byte[] x=new byte[d.Length+2];System.Array.Copy(d,0,x,1,d.Length);
 Check(GoopWire.GunRequestValid(x,1,d.Length,255));
 Check(!GoopWire.GunRequestValid(x,1,d.Length-1,255)&&!GoopWire.GunRequestValid(x,1,d.Length+1,255));
 d[15]=57;Check(!GoopWire.ValidateShape(d,255));d[15]=56;
 GoopWire.WriteSingle(d,26,float.NaN);Check(!GoopWire.ValidateShape(d,255));
 }
}
}
'@
Add-Type -TypeDefinition ($wire+"`n"+$rules+"`n"+$probe) -CompilerOptions '/langversion:5'
[EtgMultiplayer.M6Probe]::Run()
$t=Get-Content -Raw "${i}TrailsGoopCollisionFx.cs"
$d=Get-Content -Raw "${i}GoopNativeAdapter.cs"
$w=Get-Content -Raw "$src/World/EtgMultiplayerEnvironmentRequests.cs"
if($t -match '(?s)if \(!IsActorEligibleForCheeseEat\(actor, enemy.predictedEaten\)\)(?:(?!SendCustomEnvironmentTrapRequest).)*RegisterTemporaryCollisionException' -or
 $w -notmatch 'ClearPredictedCheeseEat\(pending.packet' -or $w -notmatch 'ClearPredictedCheeseEat\(request.packet' -or
 $d -notmatch 'goopDigestStateCells \+= stateCells;' -or $d -notmatch 'goopDigestStateSum \+= stateSum;'){throw 'rollback or digest invariant'}
'PASS M6 C#5 wire/cheese, static rollback/digest'
