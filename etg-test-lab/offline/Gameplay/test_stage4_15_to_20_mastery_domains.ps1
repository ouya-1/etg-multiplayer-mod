#requires -Version 7.0
# Offline C# 5 fixtures for the exact production members, with native game seams stubbed.
$ErrorActionPreference='Stop'
$src=Join-Path $PSScriptRoot '../../../src'
function Source($n){
    $files=@(Get-ChildItem -LiteralPath $src -Recurse -File -Filter "EtgMultiplayer$n.cs")
    if($files.Count -ne 1){throw "Expected one $n"}
    Get-Content -Raw -LiteralPath $files[0].FullName
}
function One($s,$pattern){
    $m=[regex]::Matches($s,$pattern)
    if($m.Count -ne 1){throw "Expected one source match: $pattern"}
    $m[0].Value
}
function Member($s,$name){One $s "(?ms)^        (?:private|public) [^;{}\r\n]* $name\([^;{}]*\)\s*\{.*?^        \}"}
$main=Source MasteryHiddenFloor
$orbit=Source OrbitalsCompanionsDot
$trail=Source TrailsGoopCollisionFx
$status=Source StatusMorphKillSynergies
$bullet=Source BulletClearTargetScopes
$capture=Source CaptureSummonStun
$rules=Source MasteryHiddenFloorRules
$ach=Source MasteryAchievements
$kill=Member $status TryCreditClientBloodthirstKill
$null=One $kill '(?s)clientBloodthirstHitAt\.Remove\(enemyId\);.*?BloodthirstKillsField\.SetValue'
$null=One (Member $bullet ClientSharkExplosiveCapturePrefix) '(?s)__instance.Owner == primary.*?EXPLOSIVE_SHARKS.*?state\.previous = pendingPlayerExplosionSource;'
$template=Member $ach ClearMasteryTemplates
if($template -match 'ClearClientBleed|clientBleed\.Clear|ClearMasteryStatus|ClearMasteryOrbital|localMasteryCreditedFloors|localForgeClearCreditedFloors|masteryItemCredits'){throw 'Template cleanup absorbed session state'}
# Expand only direct calls in the real entry point. Reject dead branches, omitted
# delegates, duplicate clears and reordering across the World/Combat/Item boundary.
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
$units = foreach ($name in 'MasteryHiddenFloor','MasteryWorldReset','MasteryCombatReset','MasteryItemReset','ChestMimicFloorCore','RoomItemFloorSentinelsCore','MagazineRackReplayFloorCore',
    'HiddenFloorTransitionWitnessCore','EnvMechanisms','ActiveUseLedgerCore') {
    @{ Path="EtgMultiplayer$name.cs"; Text=(Source $name) }
}
$index = New-TestInputIndex -VirtualSource $units
function ResetBody($name, $owner = 'EtgMultiplayer.EtgMultiplayerPlugin') {
    (Get-TestMember -Index $index -Id "M:${owner}.$name").Node.Body.Statements
}
$coreResets = @{
    'magazineRackReplay.Reset();' = 'MagazineRackReplayFloorCore','Reset'
    'roomItemFloors.ResetClientAuraFloor();' = 'RoomItemFloorSentinelsCore','ResetClientAuraFloor'
    'emergencyCrateSendGate.Reset();' = 'EtgMultiplayerPlugin.EmergencyCrateClientSendGateCore','Reset'
}
$period = (ResetBody EndLivingRemotePeriod EtgMultiplayer.HiddenFloorTransitionWitnessCore | ForEach-Object ToString) -join '|'
if ($period -cne 'if (!hiddenFloorHadLivingRemote) return false;|hiddenFloorHadLivingRemote = false;|return true;') {
    throw 'Ending a living period must clear the witness and report exactly one transition'
}
$combatCalls = @{
    'MasteryCombatReset.ClearBlinkIterators(ownedClientBlinkIterators);' = 'ClearBlinkIterators(System.Collections.Generic.HashSet{System.Object})'
    'MasteryCombatReset.ClearMagazineRacks(magazineRackReplay);' = 'ClearMagazineRacks(EtgMultiplayer.MagazineRackReplayFloorCore)'
}
$delegates = 'ClearMasteryGunslingCaches',
    'ClearMasteryWorldRequestsAndMimics','ClearMasteryWorldReplicas',
    'ClearMasteryGunDepletionChests','ClearMasteryEmergencyCrate'
$worldAdapters = @([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($main).GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.ExplicitInterfaceSpecifier -and
        $_.ExplicitInterfaceSpecifier.Name.ToString() -ceq 'IMasteryWorldResetPort'
})
$expanded = @(foreach ($stmt in ResetBody ClearMasteryAndHiddenFloorState) {
    $call = $stmt.ToString()
    if ($call -cin $combatCalls.Keys) {
        $innerStatements = ResetBody $combatCalls[$call] 'EtgMultiplayer.MasteryCombatReset'
    } elseif ($call -cmatch '^MasteryWorldReset\.(\w+)\(this\);$' -and $Matches[1] -cin $delegates) {
        $name = $Matches[1]
        $worldBody = (Get-TestMember -Index $index -TypeName 'EtgMultiplayer.MasteryWorldReset' -Kind Method -Name $name).Node.Body.Statements
        $innerStatements = @(foreach ($command in $worldBody) {
            if ($command.ToString() -cnotmatch '^world\.(\w+)\(\);$') { throw "Expected direct world command: $command" }
            $operation = $Matches[1]
            $adapter = @($worldAdapters | Where-Object { $_.Identifier.ValueText -ceq $operation })
            if ($adapter.Count -ne 1) { throw "Expected one world adapter: $operation" }
            $adapter[0].Body.Statements
        })
    } elseif ($call -ceq 'masteryItemCredits.Reset();') {
        ResetBody Reset 'EtgMultiplayer.MasteryItemCreditLedger' | ForEach-Object ToString
        continue
    } else { $call; continue }
    foreach ($inner in $innerStatements) {
        $line = $inner.ToString()
        if ($line -cmatch '^chestMimicFloor\.(ResetMimics|ResetLocalChests)\(\);$') {
            ResetBody $Matches[1] 'EtgMultiplayer.ChestMimicFloorCore' | ForEach-Object ToString
        } elseif ($coreResets.ContainsKey($line)) {
            $type,$method = $coreResets[$line]
            ResetBody $method "EtgMultiplayer.$type" | ForEach-Object ToString
        } else { $line }
    }
})
$expected = @"
sleepingGunslingCacheDungeon = null;
sleepingGunslingCache = null;
sleepingGunslingNextEmptyScanAt = 0f;
ClearGunslingNpcCache();
ownedClientBlinkIterators.Clear();
ClearMasteryTemplates();
localMasteryCreditedFloors.Clear();
localForgeClearCreditedFloors.Clear();
hiddenFloorCache.Clear();
hiddenFloorWitness.EndLivingRemotePeriod();
fireplaceExtinguishRequestAt.Clear();
clientChestFuseTimedOut.Clear();
gungeonEggRequestAt.Clear();
remoteMimicPassiveTrackedFloor = int.MinValue;
remoteMimicRingHeldOnFloor = false;
remoteMimicToothHeldOnFloor = false;
clientMimicChestBrokenFloor = int.MinValue;
clientMimicChestBrokenIds.Clear();
localMagazineRackIds.Clear();
replayedMagazineRackFloor = int.MinValue;
replayedMagazineRackIds.Clear();
roomItemFloors.ResetYellowChamberFloor();
remoteYellowChamberCharmed.Clear();
remoteYellowChamberSlotsScratch.Clear();
clientAuraFloor = int.MinValue;
clientAuraPendingDamage.Clear();
clientAuraLastFlushAt.Clear();
clientItemReplicaTargets.Clear();
hostRelodestoneTokens.Clear();
hostFortuneFavorTokens.Clear();
clientLocalGunDepletionChestFloor = int.MinValue;
clientLocalGunDepletionChestIds.Clear();
ClearMasteryOrbitalDotState();
ClearMasteryBloodthirstState();
ClearMasteryDirectStunState();
ClearMasteryTrailGoopState();
ClearMasteryStatusState();
clientEmergencyCrateNextSentAt = 0f;
ClearMasteryStatusEnemyState();
"@ -split '\r?\n'
if ($expanded.Count -ne $expected.Count) { throw "Expected $($expected.Count) reset statements; found $($expanded.Count)" }
for ($i=0; $i -lt $expected.Count; $i++) {
    if ($expanded[$i] -cne $expected[$i]) { throw "Reset #$($i+1): expected $($expected[$i]), got $($expanded[$i])" }
}
"PASS Mastery reset: $($expanded.Count) ordered statements"
$null=One (Member $status ClearMasteryStatusState) '(?s)clientSpeedStatusLastSentAt\.Clear\(\);.*?clientBleed\.Clear\(\);.*?clientCheesePartialAccum\.Clear\(\);'
$members=@(
    Member $orbit AccumulateAndFlushReplicaAuraDamage
    Member $orbit ApplySackKnightPoisonTrapPrefix
    Member $trail IsActorEligibleForCheeseEat
    Member $trail TryExecuteHostCheeseEat
    Member $trail ApplyCheeseWheelEatEnemyTrapPrefix
    One $trail '(?m)^        private const byte CheeseWheelEatEnemyTrapAction = [^;]+;'
    Member $trail ClientBlackRevolverRedirectPrefix
    Member $status ClientBeamTransmogScopeFinalizer
    foreach($n in 'ClientBulletClearScopeFinalizer','ClientBlinkBulletClearPostfix','ClientProjectileTargetsScopeFinalizer','ClientSharkExplosiveCaptureFinalizer','ClientTigerMaybeEatPrefix'){Member $bullet $n}
    Member $capture ClientHasActiveEnemiesScopeFinalizer
    Member $capture ClientDirectStunScopeFinalizer
    Member $main TickMasteryAndHiddenFloor
) -join [Environment]::NewLine
$gates=@(
    foreach($n in 'ShouldFlushAuraAccumulatedDamage','IsSackKnightPoisonTrapRequest','CanCheeseWheelEatEnemy','IsCheeseWheelEatEnemyTrapRequest','ShouldSendClientBlackRevolverRedirectRequest'){Member $rules $n}
) -join [Environment]::NewLine
$cheese = New-TestProjection -Index $index -MemberIds @(
    'F:EtgMultiplayer.ActiveUseLedgerCore.hostCheeseLastEatAudioAt','P:EtgMultiplayer.ActiveUseLedgerCore.HostCheeseLastEatAudioAt',
    'M:EtgMultiplayer.ActiveUseLedgerCore.RecordCheeseAudio(System.Single)')
$statusScope = Source StatusDamageAttributionScopeCore
$null = One $statusScope '(?m)^    internal sealed class StatusDamageAttributionScopeCore\s*\{'
$code=@"
$statusScope
namespace EtgMultiplayer {
using System;
using System.Collections.Generic;
public sealed class EtgMultiplayerPlugin {
 static class MasteryHiddenFloorRules {
$gates
 }
 struct Vector2 {
  public float x;public float sqrMagnitude{get{return x*x;}}public Vector2 normalized{get{return this;}}
  public static Vector2 zero{get{return new Vector2();}}
  public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2{x=a.x-b.x};}
 }
 sealed class GameActorHealthEffect {}
 sealed class HealthHaver {public bool IsDead, IsBoss, IsSubboss;public bool IsVulnerable=true,CanCurrentlyBeKilled=true;}
 class GameActor {}
 sealed class PlayerController:GameActor {}
 sealed class KeyBulletManController {public void ForceHandleRewards(){}}
 sealed class CompanionController {}
 enum GungeonFlags { NONE,BOSSKILLED_DEMONWALL }
 sealed class AIActor {
  public bool IsNormalEnemy=true,CanTargetPlayers=true,IsGone,IsHarmlessEnemy,throwPoison;
  public int erases; public HealthHaver healthHaver=new HealthHaver(); public Vector2 CenterPosition;
  public GungeonFlags FlagToSetOnDeath; public object CompanionOwner;
  public T GetComponent<T>()where T:class{return null;}
  public void ApplyEffect(GameActorHealthEffect poison){if(throwPoison)throw new InvalidOperationException("native poison");}
  public void EraseFromExistenceWithRewards(bool silent){erases++;}
 }
 sealed class Peer {public bool hasPos=true;public int floor=1;public Vector2 netPos;}
 sealed class EnemyState {public int floor=1;public AIActor actor;}
 sealed class Projectile {public object Owner;}
 sealed class RoomHandler {}
 sealed class Dungeon {public object data=new object();}
 sealed class TigerProjectile {}
 sealed class ClientExplosionCaptureState {public bool active;public int previous;}
 sealed class GameManager {
  public static bool HasInstance=true; public static GameManager Instance=new GameManager();
  public PlayerController PrimaryPlayer=new PlayerController();public Dungeon Dungeon=new Dungeon();
  public bool IsFoyer,IsLoadingLevel;
 }
 enum CoreDamageTypes{Poison}
 enum DamageCategory{Normal}
 struct PeerHandle {}
 static class Time {public static float unscaledTime=4f;}
 const byte SackKnightPoisonTrapAction=0xCD,BlackRevolverRedirectTrapAction=0xC4,EnvironmentAckUnknown=0,EnvironmentAckApplied=1;
 const byte EnemyHitNativePlayerInstantEffect=1;
 const float CheeseEatAudioMinInterval=1f;
 static EtgMultiplayerPlugin Instance;
 bool IsClient=true,sessionStarted=true,hosting=true;
 sealed class WaitState { public byte Slot; }
 readonly WaitState reconnectWait=new WaitState();
 readonly StatusDamageAttributionScopeCore statusDamageScope=new StatusDamageAttributionScopeCore();
 int activeItemFairyGrants=1,myFloor=1,hostFloorCounter=1,applyingEffectAttributionSlot=11;
 int sends,hits,acks; byte lastAck;
 EtgMultiplayerPlugin activeEffectsState {get{return this;}}
 int BeginEffectAttributionScope(int slot){int old=applyingEffectAttributionSlot; applyingEffectAttributionSlot=slot;return old;}
 void EndEffectAttributionScope(int slot){applyingEffectAttributionSlot=slot;}
 EtgMultiplayerPlugin projectilesState {get{return this;}}
 sealed class ActiveUseLedgerCore { $($cheese.Code) }
 readonly ActiveUseLedgerCore activeUseLedger=new ActiveUseLedgerCore();
 float hostCheeseLastEatAudioAt {get{return activeUseLedger.HostCheeseLastEatAudioAt;}}
 string tickTrace="";
 static int clientBeamTransmogItemId,clientAuthoritativeBulletClearDepth,clientProjectileRoomTargetsDepth,clientReplicaHasActiveEnemiesDepth,clientDirectStunForwardDepth,pendingPlayerExplosionSource;
 static readonly HashSet<object> ownedClientBlinkIterators=new HashSet<object>();
 readonly HashSet<int> cheeseConsumedEnemies=new HashSet<int>();
 readonly HashSet<uint> clientBlackRevolverRedirectedIds=new HashSet<uint>();
 int clientBlackRevolverFloor=int.MinValue;
 readonly Dictionary<Projectile,uint> remoteProjectileIds=new Dictionary<Projectile,uint>();
 readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
 readonly Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
 readonly List<AIActor> clientItemReplicaTargets=new List<AIActor>();
 List<AIActor> PlayerReplicaRoomTargets(RoomHandler room,List<AIActor> scratch){return scratch;}
 bool TryFindEnemy(HealthHaver hh,out int id,out EnemyState e){id=7;return enemyStates.TryGetValue(id,out e);}
 void QueueEnemyHit(int id,EnemyState enemy,float damage,Vector2 pos,CoreDamageTypes types,DamageCategory cat,bool a,object b,bool c,byte f){hits++;}
 static GameActorHealthEffect ResolveSackKnightPoisonEffect(){return new GameActorHealthEffect();}
 bool IsCoopDown(int slot){return false;}
 void SendEnvironmentAck(PeerHandle s,byte ack,uint txn,int id,float aux){lastAck=ack;acks++;}
 const byte EnvironmentAckBusy=4;
 bool HasActiveHostCheeseLease(int slot){return true;}
 bool TryEnqueuePendingCheeseEat(int slot,int id,uint txn,PeerHandle source){return false;}
 bool SendCustomEnvironmentTrapRequest(int id,Vector2 position,byte dir){sends++;return true;}
 void CompleteFairyCapture(object a){tickTrace+="F";}
 void TickClientBleed(float now){tickTrace+="B";}
 void TickBossFlawlessTracking(Dungeon d){tickTrace+="M";}
 void TickHiddenFloorForLivingRemotes(GameManager g){tickTrace+="H";}
 void TickRemoteYellowChamberCharmed(){tickTrace+="Y";}
 void ReconcileRemoteGlobalStatPassivesOnHost(){tickTrace+="S";}
$members
 static int checks;
 static void Check(bool ok,string text){if(!ok)throw new Exception(text);checks++;}
 public static void Run41520(){
   var p=Instance=new EtgMultiplayerPlugin(); p.statusDamageScope.EnterHealthHit(9);
   p.TickMasteryAndHiddenFloor();Check(p.tickTrace=="FB","fairy and bleed run before client/host gate");
   p.IsClient=false;p.tickTrace="";p.TickMasteryAndHiddenFloor();
   Check(p.tickTrace=="BMHYS","host dispatch order; no client fairy");
   p.hosting=false;p.tickTrace="";p.TickMasteryAndHiddenFloor();p.hosting=true;
   Check(p.tickTrace=="B","non-host skips host world work");
   p.sessionStarted=false;p.tickTrace="";p.TickMasteryAndHiddenFloor();p.sessionStarted=true;
   Check(p.tickTrace=="B","inactive session skips host world work");
   p.reconnectWait.Slot=2;p.tickTrace="";p.TickMasteryAndHiddenFloor();p.reconnectWait.Slot=0;
   Check(p.tickTrace=="BMYS","reconnect wait suspends only remote hidden floor dispatch");
   GameManager.Instance.IsLoadingLevel=true;p.tickTrace="";p.TickMasteryAndHiddenFloor();GameManager.Instance.IsLoadingLevel=false;
   Check(p.tickTrace=="B","loading gate excludes host world work but not bleed");

   var actor=new AIActor();p.enemyStates[7]=new EnemyState{actor=actor};p.remotePlayers[1]=new Peer();
   p.clientItemReplicaTargets.Add(actor);int aFloor=-1,bFloor=-1;
   var a=new Dictionary<int,float>();var b=new Dictionary<int,float>();var at=new Dictionary<int,float>();var bt=new Dictionary<int,float>();
   p.AccumulateAndFlushReplicaAuraDamage(new RoomHandler(),Vector2.zero,2,1,CoreDamageTypes.Poison,ref aFloor,a,at);
   p.AccumulateAndFlushReplicaAuraDamage(new RoomHandler(),Vector2.zero,2,1,CoreDamageTypes.Poison,ref bFloor,b,bt);
   Check(p.hits==2&&at.ContainsKey(7)&&bt.ContainsKey(7),"independent aura timers for the same actor");
   p.AccumulateAndFlushReplicaAuraDamage(new RoomHandler(),Vector2.zero,2,.01f,CoreDamageTypes.Poison,ref aFloor,a,at);
   Check(p.hits==2&&a[7]>.0f&&b[7]==0f,"unflushed aura damage only changes its own bucket");
   actor.throwPoison=true;bool threw=false;
   try{ApplySackKnightPoisonTrapPrefix(p,7,1,3,new PeerHandle(),Vector2.zero,SackKnightPoisonTrapAction);}
   catch(InvalidOperationException){threw=true;}
   Check(threw&&p.statusDamageScope.HealthHitSlot==9,"poison restores previous owner even if native ApplyEffect throws");
   actor.healthHaver.CanCurrentlyBeKilled=false;
   ApplyCheeseWheelEatEnemyTrapPrefix(p,7,1,4,new PeerHandle(),Vector2.zero,CheeseWheelEatEnemyTrapAction);
   Check(actor.erases==1&&p.lastAck==EnvironmentAckApplied&&p.applyingEffectAttributionSlot==11,"Cheese awards once and restores attribution");
   ApplyCheeseWheelEatEnemyTrapPrefix(p,7,1,5,new PeerHandle(),Vector2.zero,CheeseWheelEatEnemyTrapAction);
   Check(actor.erases==1&&p.lastAck==EnvironmentAckUnknown&&p.acks==2,"repeated Cheese target does not erase again");

   p.IsClient=true;var pr=new Projectile{Owner=new GameActor()};p.remoteProjectileIds.Add(pr,123);
   ClientBlackRevolverRedirectPrefix(pr,GameManager.Instance.PrimaryPlayer,new Vector2{x=1});
   ClientBlackRevolverRedirectPrefix(pr,GameManager.Instance.PrimaryPlayer,new Vector2{x=1});
   Check(p.sends==1,"Black Revolver does not dispatch duplicate projectile");
   p.myFloor++;ClientBlackRevolverRedirectPrefix(pr,GameManager.Instance.PrimaryPlayer,new Vector2{x=1});
   Check(p.sends==2,"new floor resets redirect dedup");

   clientBeamTransmogItemId=44;ClientBeamTransmogScopeFinalizer(3);
   Check(clientBeamTransmogItemId==3,"beam morph restores outer source");
   clientAuthoritativeBulletClearDepth=2;clientProjectileRoomTargetsDepth=2;
   ClientBulletClearScopeFinalizer(false);ClientProjectileTargetsScopeFinalizer(true);
   Check(clientAuthoritativeBulletClearDepth==2&&clientProjectileRoomTargetsDepth==1,"independent scopes unwind only if entered");
   ClientBulletClearScopeFinalizer(true);ClientBulletClearScopeFinalizer(true);ClientBulletClearScopeFinalizer(true);
   Check(clientAuthoritativeBulletClearDepth==0,"unwind cannot underflow");
   var iterator=new object();ownedClientBlinkIterators.Add(iterator);ClientBlinkBulletClearPostfix(iterator,true);
   Check(ownedClientBlinkIterators.Contains(iterator),"MoveNext yield retains ownership");
   ClientBlinkBulletClearPostfix(iterator,false);Check(!ownedClientBlinkIterators.Contains(iterator),"MoveNext terminal result retires iterator");
   pendingPlayerExplosionSource=8;ClientSharkExplosiveCaptureFinalizer(new ClientExplosionCaptureState{active=true,previous=6});
   Check(pendingPlayerExplosionSource==6&&!ClientTigerMaybeEatPrefix(new TigerProjectile()),"Shark restores context and Tiger guest cannot consume");
   p.IsClient=false;Check(ClientTigerMaybeEatPrefix(new TigerProjectile()),"host Tiger remains native");
   clientReplicaHasActiveEnemiesDepth=2;clientDirectStunForwardDepth=2;
   ClientHasActiveEnemiesScopeFinalizer(true);ClientDirectStunScopeFinalizer(false);
   Check(clientReplicaHasActiveEnemiesDepth==1&&clientDirectStunForwardDepth==2,"summon query and stun are independent");
   ClientHasActiveEnemiesScopeFinalizer(true);ClientDirectStunScopeFinalizer(true);ClientDirectStunScopeFinalizer(true);
   Check(clientReplicaHasActiveEnemiesDepth==0&&clientDirectStunForwardDepth==0,"no capture/stun scope leaks");
   Console.WriteLine("PASS Stage 4.15–4.20: {0} C#5 product-slice checks",checks);
 }
}
}
"@
$type = Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+','/nowarn:0649' -PassThru |
    Where-Object Name -eq 'EtgMultiplayerPlugin'
$type::Run41520()
