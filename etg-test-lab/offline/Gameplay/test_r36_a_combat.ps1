#requires -Version 7.0
# No game, network or build tree. Compile the real client and host members with
# C# 5, then run the in-memory fixture on pwsh's CLR for allocation probes.
# Optional controls project the indicated endpoint(s) from the R36A input commit.
param([ValidateSet('Current','OldHost','OldClient','Baseline')][string]$Mode='Current')
$ErrorActionPreference='Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
function Safe($path) {
    $i = Get-Item -LiteralPath $path -Force
    if ($i.LinkType -or ($i.Attributes -band [IO.FileAttributes]::ReparsePoint)) {throw "Unexpected link: $path"}
}
for ($p=$PSScriptRoot; $p; $p=Split-Path -Parent $p) { Safe $p }
Safe (Join-Path $root 'src')
. (Join-Path $root 'tools/test_input_index.ps1')
$sources = Get-EtgmSourceFile (Join-Path $root 'src') | Group-Object Name -AsHashTable -AsString
$oldHost = $Mode -in 'Baseline','OldHost'
$oldClient = $Mode -in 'Baseline','OldClient'
$base = '323dd30adc704cd3a5855ee82577b98fd5d9a213'
function Src($name,$old=$false) {
    $leaf = "EtgMultiplayer$name.cs"
    if ($old) {
        $file = "src/$leaf"
        $env:GIT_NO_LAZY_FETCH='1'
        $raw=git --no-optional-locks --no-pager -c core.fsmonitor=false -C $root show --no-textconv --no-ext-diff "$($base):$file"
        if ($LASTEXITCODE) {throw "Missing local baseline: $file"}
        return $raw -join [char]10
    }
    if ($sources[$leaf].Count -ne 1) {throw "Expected exactly one source: $leaf"}
    $path=$sources[$leaf][0].FullName
    Safe $path
    [IO.File]::ReadAllText($path).Replace([string][char]13,'')
}
function Part($s,$a,$b) {
    $i=$s.IndexOf($a,[StringComparison]::Ordinal)
    if ($i -lt 0) {throw "Missing $a"}
    $j=$s.IndexOf($b,$i+$a.Length,[StringComparison]::Ordinal)
    if ($j -lt 0) {throw "Missing $b after $a"}
    $s.Substring($i,$j-$i)
}
function Member($s,$name) {
    $m=[regex]::Matches($s,"(?ms)^        (?:private|public|internal) [^;{}\r\n]* $name\([^;{}]*\)\s*\{.*?^        \}")
    if ($m.Count -ne 1) {throw "Expected exactly one member: $name"}
    $m[0].Value
}
function Field($s,$name) {
    $m=[regex]::Matches($s,"(?m)^        (?:private|public|internal) [^;={}\r\n]* $name\s*(?:=[^;{}\r\n]*)?;")
    if ($m.Count -ne 1) {throw "Expected exactly one field: $name"}
    $m[0].Value
}
$h=Src Combat $oldHost
$c=Src Combat $oldClient
$f=Src FreezeHits $oldHost
$t=Src HealthEffects $oldHost
$a=Src ActiveEffects $oldClient
$punch=Src PunchoutStars
$callbacks=Src HitCallbacksRoomItems
$callbackHistory=Src ClientHitCallbackAckHistory
$rules=Src MasteryHiddenFloorRules
$world=Src World
$wire=Src Protocol
$mod=Src Mod
. (Join-Path $PSScriptRoot '../../contracts/PacketDomainProjection.ps1')
$index = New-PacketDomainIndex
function Project([string[]]$memberIds) {
    (New-TestProjection -Index $index -MemberIds $memberIds).Code
}
$ackRule = Get-TestMember -Index $index -TypeName 'EtgMultiplayer.CombatPacketRules' -Kind Method -Name TryValidate
$ack = @(Get-PacketOuterCases $index $ackRule | Where-Object Opcode -eq 0x21)
$whole = Project 'M:EtgMultiplayer.EtgMultiplayerPlugin.IsCompletePacket(System.Byte[])'
$wholeBridge = Project 'M:EtgMultiplayer.EtgMultiplayerPlugin.IsCompletePacketCore(System.Byte[],System.Int32,System.Int32,EtgMultiplayer.PacketEntry)'
$wholeRoute = Project 'M:EtgMultiplayer.PacketValidationDispatcher.IsCompletePacketCore(System.Byte[],System.Int32,System.Int32,EtgMultiplayer.PacketEntry)'
$shapeBridge = Project 'M:EtgMultiplayer.EtgMultiplayerPlugin.TryValidatePacketShape(System.Byte[],System.Int32,System.Int32,System.Byte,System.Boolean@)'
$shapeRoute = Project 'M:EtgMultiplayer.PacketValidationDispatcher.TryValidatePacketShape(System.Byte[],System.Int32,System.Int32,System.Byte,System.Boolean@)'
$dispatch = Project 'M:EtgMultiplayer.PacketValidationDispatcher.TryValidatePacketCore(System.Byte[],System.Int32,System.Int32,System.Byte,EtgMultiplayer.PacketEntry,System.Boolean@)'
if ($ack.Count -ne 1 -or !$ack[0].Section.ToString().Contains('EnemyHitBatchAckWire.ValidSingle(data, offset, length)') -or
    !$whole.Contains('PacketEntry.Whole') -or !$wholeBridge.Contains('PacketValidationDispatcher.IsCompletePacketCore(') -or
    !$wholeRoute.Contains('TryValidatePacketCore(') -or !$shapeBridge.Contains('PacketValidationDispatcher.TryValidatePacketShape(') -or
    !$shapeRoute.Contains('TryValidatePacketCore(data, offset, length, opcode, PacketEntry.Shape, out valid)') -or
    !($dispatch -replace '\s','').Contains('CombatPacketRules.TryValidate(data,offset,length,opcode,entry==PacketEntry.Whole,entry==PacketEntry.Shape,outvalid)') -or
    ($oldClient -and !(Part (Src SimplePacketRange $true) 'case MsgEnemyHitAck:' 'case MsgRocketAck:').Contains('valid = length >= PacketSize;'))) {
    throw 'Single ACK validation changed'
}
$pieces=@(
    if($oldHost){'#define OLDHOST'}
    if($oldClient){'#define OLDCLIENT'}
@'
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using EtgMultiplayer;
#if OLDHOST
using HealthState = System.Nullable<System.Int32>;
using FreezeState = System.Object;
#else
using HealthState = System.Nullable<System.Guid>;
using FreezeState = System.Nullable<System.Guid>;
#endif
namespace EtgMultiplayer {
public sealed class EtgMultiplayerPlugin {
'@
    foreach ($name in 'WireProtocol','WireEnvelope','EnvelopeCodec') {
        $match=[regex]::Match($wire,"(?ms)^    public (?:static class|struct) $name\n    \{.*?^    \}")
        if (!$match.Success) {throw "Missing $name"}
        $match.Value
    }
    foreach ($name in 'Magic','PacketSize','MaxPeers') { Field $mod $name }
    foreach ($name in 'BuildPacket','WritePacketHeader') { Member $mod $name }
    foreach ($name in 'nestedHitReceive','hitReceiveDepth','envelopeBorrowBuffers','enemyReplicaRecovery') {Field $world $name}
    foreach ($name in 'DispatchClientWorldPacket','BorrowEnvelopeInnerBuffer','IsWorldSessionEnvelopeReady',
          'TryWrapWorldPacketInto','CurrentWorldFloor','WrapWorldPacket','WrapWithScope','SendWorldPacket') {Member $world $name}
    Part $c 'private const byte MsgEnemyHit =' 'private const byte MsgRunStats'
    if ($oldClient -and !$oldHost) { (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.FreezeHitWire').Source }
    if (!$oldClient) {
        (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.EnemyHitBatchAckWire').Source
        Get-HitBatchProjection $index
    }
    Part $h 'private readonly Dictionary<uint, PendingEnemyHit> pendingEnemyHits =' 'private readonly HashSet<PlayerController>'
    if($oldHost){Part $h 'private uint nextHitSequence;' '[ThreadStatic] private static NativeCombatOwner'}
    else{Part $h 'private readonly CombatReplicationProgressCore combatProgress' '[ThreadStatic] private static NativeCombatOwner'}
    Field $h nativeCombatDeathOwners
    Part $h 'private int hostAttributionSlot =' 'private const int HitCapacity'
    Part $c 'private const int HitCapacity' '// Allowance for this frame'
    Part $h 'private int hostHitBudget =' '// ShaderProjModifier.Start'
    Part $h 'private const int EnemyHitGlitter =' 'private void InstallCombatHooks('
    Part $h 'public static void NetworkDamagePostfix(' 'private void ConfigureEnemyHitCollider('
    if ($c.Contains('NoteKillSynergyHitPublished(')) {
        'internal sealed class KillSynergyCollision { [ThreadStatic] internal static KillSynergyCollision current; internal bool beam; internal int enemy; internal HitTicket hit; }'
        Member (Src StatusMorphKillSynergies) NoteKillSynergyHitPublished
    }
    Part $c 'private void QueueEnemyHit(' 'private struct CollectedHitAck'
    Part $h 'private struct CollectedHitAck' 'private void FlushInitialHits('
    Part $c 'private void FlushInitialHits(' 'private string RemoteHitSource('
    Part $h 'private string RemoteHitSource(' '// The ACK dispatcher'
    # Stand in for Harmony wrapping the dispatcher. Neither observer nor body is edited.
    (Member $c HandleEnemyHitAck).Replace('void HandleEnemyHitAck(', 'void HandleEnemyHitAckBody(')
    Part $h 'private PlayerRunStats GetRunStats(' 'private void FreezeRoomLedger('
    foreach ($name in 'statsLastSentRevision','statsRetiredDirty') {Field $h $name}
    foreach ($name in 'CloneRunStats','RoomShareHash','IsFinite') {Member $h $name}
    Project 'M:EtgMultiplayer.EtgMultiplayerPlugin.ParticipantForSlot(System.Int32)'
    'internal struct ParticipantIdentityPort {'
    Project @(
        'F:EtgMultiplayer.EtgMultiplayerPlugin.ParticipantIdentityPort.owner'
        'M:EtgMultiplayer.EtgMultiplayerPlugin.ParticipantIdentityPort.#ctor(EtgMultiplayer.EtgMultiplayerPlugin)'
        'P:EtgMultiplayer.EtgMultiplayerPlugin.ParticipantIdentityPort.IsClient'
        'P:EtgMultiplayer.EtgMultiplayerPlugin.ParticipantIdentityPort.mySlot'
        'P:EtgMultiplayer.EtgMultiplayerPlugin.ParticipantIdentityPort.participantId'
        'P:EtgMultiplayer.EtgMultiplayerPlugin.ParticipantIdentityPort.participants'
        'P:EtgMultiplayer.EtgMultiplayerPlugin.ParticipantIdentityPort.remotePlayers'
    )
    '}'
    Member (Src Session) ReleaseDepartedSeat
    Member (Src PersonalLootDedup) ReleasePersonalLootSlot
    Part $f 'private const byte EnemyHitFreeze' 'private sealed class FreezeHitAction'
    Part $f 'public static void FreezeHitActorDestroyedPrefix(' 'public static void FreezeHitDamagePrefix('
    if($oldHost){Part $t 'private int applyingHealthHitSlot' 'private void InstallHealthEffectHooks('}
    else{Part $t 'private readonly StatusDamageAttributionScopeCore statusDamageScope' 'private void InstallHealthEffectHooks('}
    foreach ($name in 'ApplyOwnedHealthEffect','RemoveOwnedHealthEffect','HealthEffectTickPrefix',
              'HealthEffectTickFinalizer','HealthEffectActorDestroyedPrefix') {Member $t $name}
    if($oldClient){Part $a 'private int lifeOrbHooked;' '// The extra member is the footer state byte'}
    else{
        foreach($name in 'lifeOrbDealtHandler','lifeOrbDealtHandlerResolved','deliverOrbHit','activeEffectsState') {Field $a $name}
        Part (Src ActiveEffectFeedback) 'private delegate void DeliverOrbHit(' '// The extra member is the footer state byte'
    }
    $lifeOrbSource=if($oldClient){$a}else{Src ActiveEffectFeedback}
    foreach ($name in 'LifeOrbHitAckPrefix','ObserveLifeOrbAck','ConfirmLifeOrbHit','LifeOrbAckSeen','LifeOrbDealtHandler') {Member $lifeOrbSource $name}
    Part $punch 'private const int PunchoutGunId' 'private void InstallPunchoutStarHooks('
    foreach ($name in 'PunchoutHitAckPrefix','ObservePunchoutAck','BindPunchoutHandler','ConfirmPunchoutHit','PunchoutAckSeen','PunchoutLog') {Member $punch $name}
    Field $callbacks clientHitCallbackAckHistory
    Field $callbacks clientEnemyDamageEvents
    (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.EtgMultiplayerPlugin.EnemyDamageEvents').Source
    Member $callbacks ClientConfirmedHitCallbacksPrefix
    'static class MasteryHiddenFloorRules {'
    foreach ($name in 'ShouldDispatchClientConfirmedHitCallbacks','ShouldInvokeClientDealtDamageContextCallback',
               'ShouldInvokeClientAnyEnemyDamagedCallback','CountClientBlessedRunGunSwaps') {Member $rules $name}
    '}'
@'
    const int N=8192, WorldEnvelopeSize=WireProtocol.EnvelopeSize, LifeOrbGunId=595;
    const byte ProtocolRevision=WireProtocol.Revision, MsgBlankAck=0x45, EnemyHitNativePlayerSword=128,
        EnemyHitNativePlayerKnife=64, EnemyHitNativePlayerChainLightning=8, EnemyHitNativePlayerExplosion=4,
        EnemyHitNativePlayerLifeOrbBurst=16, EnemyHitNativePlayerInstantEffect=32, EnemyHitNativeBlueGuon=52,
        EnemyHitNativePlayerRoll=12, EnemyHitNativePlayerFrozenRoll=36, EnemyHitDevolver=40, EnemyHitWolf=48,
        EnemyHitInstantSingle=60;
    const string MineCartCrushSource="Minecart Damage";
    static EtgMultiplayerPlugin Instance;
    static class Time {public static float unscaledTime;}
    static class Mathf {public static float Max(float a,float b){return Math.Max(a,b);}}
    static class StringTableManager {public static string GetEnemiesString(string s){return s;}}
    static class AccessTools {
        public static MethodInfo Method(Type type,string name,Type[] args) {
            return type.GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic,null,args,null);
        }
    }
    public struct PeerHandle : IEquatable<PeerHandle> {
        public int id;
        public bool Equals(PeerHandle h){return id==h.id;}
        public override int GetHashCode(){return id;}
    }
    public class Peer {
        public int assignedSlot;
        public Guid participantId;
        public uint originBinding,lastDropOperation;
        public bool hasIdentity;
        public byte charIdentity;
    }
    public class GameActor {}
    public class RuntimeGameActorEffectData {public GameActor actor;}
    class GameActorEffect {
        public void OnEffectApplied(GameActor actor,RuntimeGameActorEffectData data,float partial){}
        public void OnEffectRemoved(GameActor actor,RuntimeGameActorEffectData data){}
    }
    class GameActorHealthEffect: GameActorEffect {}
    class GameActorFireEffect: GameActorHealthEffect {}
    enum DamageCategory {Normal,BlackBullet=4,Unstoppable=5}
    enum CoreDamageTypes {None}
    public struct Vector2 {public float x,y; public static Vector2 zero; public Vector2(float a,float b){x=a;y=b;}}
    struct Vector3 {public float x,y,z;public static Vector3 zero;}
    public class PixelCollider {}
    public class SpeculativeRigidbody {
        public List<PixelCollider> PixelColliders=new List<PixelCollider>();
        public bool enabled=true, CollideWithOthers=true;
    }
    public class KnockbackDoer {
        public static implicit operator bool(KnockbackDoer k){return k!=null;}
        public void ApplyKnockback(Vector2 v,float f){}
    }
    public class RoomHandler {public string GetRoomName(){return "R36";}}
    public class HealthHaver {
        public AIActor aiActor;
        public float hp=1000000;
        public int calls,id;
        public bool IsBoss;
        public bool IsDead { get{return hp<=0;} }
        public float GetCurrentHealth(){return hp;}
        public int GetInstanceID(){return id;}
    }
    public class AIActor : GameActor {
        public HealthHaver healthHaver;
        public bool IsNormalEnemy=true,isActiveAndEnabled=true,IsGone,HasBeenEngaged=true,HasBeenGlittered;
        public RoomHandler ParentRoom=new RoomHandler();
        public SpeculativeRigidbody specRigidbody=new SpeculativeRigidbody();
        public KnockbackDoer knockbackDoer;
    }
    class EnemyState {
        public int floor=4,wireId;
        public AIActor actor=new AIActor();
        public bool deathObserved,roomDeathRecorded;
        public Guid deathParticipant;
    }
    class PlayerDamageObservation {}
    internal class Projectile {}
    class FreezeHitAction {}
    internal class PunchoutGunController {
        public int stars;
        public void HandleEnemyHit(Projectile p,SpeculativeRigidbody target,bool fatal){if(fatal)++stars;}
    }
    class LifeOrbGunModifier {
        void HandlePlayerDealtDamage(PlayerController p,float amount,bool fatal,HealthHaver h){
            Instance.orbs++;
            if(fatal)++Instance.fatalOrbs;
            if(Instance.reenter!=null){var d=Instance.reenter;Instance.reenter=null;Instance.Receive(d);}
        }
    }
    class Gun {
        public int PickupObjectId=LifeOrbGunId;
        readonly LifeOrbGunModifier orb=new LifeOrbGunModifier();
        public T GetComponent<T>() where T:class {return orb as T;}
    }
    class PlayerStats {
        public enum StatType {DamageToBosses}
        public float GetStatValue(StatType type){return 1;}
    }
    class ChallengeModifier {}
    class PlayerController {
        public object inventory=new object();
        public Gun CurrentGun=new Gun();
        public PlayerStats stats=new PlayerStats();
        public bool IsGhost,CharacterUsesRandomGuns;
        public int characterIdentity,KillsThisRun;
        public void ChangeToRandomGun(){}
        public Action<PlayerController,float> OnDealtDamage=delegate(PlayerController p,float n){Instance.confirmed++;Instance.amount+=n;};
        public Action<float,bool,HealthHaver> OnAnyEnemyReceivedDamage=delegate(float n,bool fatal,HealthHaver h){Instance.any++;};
    }
    class GameManager {
        public static bool HasInstance=true;
        public static readonly GameManager Instance=new GameManager();
        public PlayerController PrimaryPlayer=new PlayerController();
    }
    static class GameUIRoot {public static bool HasInstance=true;}
    static readonly FieldInfo PlayerOnDealtDamageField=typeof(PlayerController).GetField("OnDealtDamage");
    static readonly FieldInfo PlayerOnDealtDamageContextField=null, PlayerEnemiesKilledField=null,
        PlayerGunGameThresholdField=null, PlayerOnKilledEnemyField=null, PlayerOnKilledEnemyContextField=null;
    void TryCreditClientBloodthirstKill(PlayerController p,int id){fatalCallbacks++;}
    void TryTriggerClientKatanaChainExplosion(PlayerController p,HealthHaver health){}
    void TryTriggerClientOnKilledSynergy(PlayerController p,HealthHaver health,int id){}
    void TryTriggerClientOnKilledSynergy(PlayerController p,HealthHaver health,int id,HitTicket sourceHit){}
    static class ProjectileWire {
        public static void WriteUInt32(byte[] d,int i,uint n){WriteCombatUInt32(d,i,n);}
        public static void WriteUInt16(byte[] d,int i,ushort n){WriteCombatUInt16(d,i,n);}
        public static void WriteSingle(byte[] d,int i,float n){WriteCombatSingle(d,i,n);}
    }
    static class CorpseHit {public static bool Matches(HealthHaver h){return false;}}
    static class GlitterProjectileHit {public static bool Matches(HealthHaver h){return false;}}
    static bool ShouldHoldWolfHit(int k){return false;}
    static bool ShouldHoldDevolverHit(int k){return false;}
    static bool ShouldHoldPlayerExplosionHit(int k){return false;}
    bool HoldWolfHit(int id,byte[] d,HitTicket t){throw new Exception();}
    bool HoldDevolverHit(int id,byte[] d,HitTicket t){throw new Exception();}
    bool HoldPlayerExplosionHit(int id,byte[] d,HitTicket t){throw new Exception();}
    string[] ReadDevolverTargets(byte[] d){return null;}
    FreezeHitAction[] ReadFreezeHitActions(byte[] d){return null;}
    void ApplyRemoteDevolver(AIActor actor,string[] targets,int slot){}
    void ApplyRemoteFreezeHits(AIActor actor,FreezeHitAction[] a,int slot){}
    void ConvertRemoteCorpse(HealthHaver h,float hp,Vector2 d){throw new Exception();}
    void AfterPlayerDamage(HealthHaver health,PlayerDamageObservation o){throw new Exception();}
    bool LocalCartCrushDamage(HealthHaver h){return false;}
    bool IsGhostDamage(HealthHaver h,string source){return false;}
    int SessionPlayerCount(){return 4;}
    int EnvironmentAttributionSlot(){return ambient;}
    int ambient=-1;
    HealthHaver devolvingHealth;
    object devolverScope;
    readonly Stopwatch profileClock=Stopwatch.StartNew();
    static double ProfileSeconds(long t){return (double)t/Stopwatch.Frequency;}
    void ProfileCombatHit(double a,double b){}
    void PerfDeferredWork(double time,string name){}
    void PerfBusinessApplied(float time,string name){}
    void LogBoth(string message){}

    // Real ReleaseDepartedSeat and ParticipantForSlot; unrelated seat subsystems are empty.
    class CoopLife {public uint lifeRevision;}
    class PickupOutcome {public HashSet<Guid> beneficiaries=new HashSet<Guid>(), acknowledged=new HashSet<Guid>();}
    readonly Dictionary<Guid,Peer> participants=new Dictionary<Guid,Peer>();
    readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
    readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
    readonly HashSet<Guid> dropReceiptWindows=new HashSet<Guid>();
    readonly HashSet<int> playerVitals=new HashSet<int>(),statsTable=new HashSet<int>(),curseBySlot=new HashSet<int>(),
        rescueSequences=new HashSet<int>(),finalReadyVitals=new HashSet<int>();
    readonly Dictionary<int,PickupOutcome> pickupOutcomes=new Dictionary<int,PickupOutcome>();
    readonly CoopLife[] coopLives=new CoopLife[4];
    CoopLife GetCoopLife(int id){return coopLives[id]??new CoopLife();}
    // Pickup retirement uses the same reclaim gate; pickup delivery itself is outside this fixture.
    readonly PickupOutcomeCapacityGateCore pickupOutcomeCapacityGate=new PickupOutcomeCapacityGateCore();
    int peerSeatsReleased;
    bool CoopSlotConnected(int slot){return slot==0||remotePlayers.ContainsKey(slot);}
    void ClearSlotVitalsEquipment(int slot){}
    readonly Dictionary<string, Dictionary<int,int>> personalRewardRolls = new Dictionary<string, Dictionary<int,int>>();
    readonly Dictionary<int, HashSet<int>> personalSlotSeenPickups = new Dictionary<int, HashSet<int>>();
    void ReleaseSteamParticipant(Guid id){}
    void ReleaseGhostMinimapForSlot(int slot){}
    void RetireActiveItemAnswersForRebind(int slot,Guid id){}
    void ResetHeartStorageSlot(byte slot){}
    void InvalidatePingSlot(int slot){}
    Guid participantId=Guid.NewGuid();
    Guid wireSessionId=new Guid("aaaaaaaa-1234-5678-abcd-111122223333");
    uint sessionEpoch=13, origin=1;
    byte mySlot;
    int myFloor=4,hostFloorCounter=4;
    bool IsClient,hosting,sessionStarted=true,settlementPending,settlementFinalized,CheckpointLocalBlocked,verboseLogs;
    PeerHandle manualPeer=new PeerHandle();
    readonly Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
    bool TryGetEnemyStateByActor(AIActor a,out EnemyState e){return enemyStates.TryGetValue(a.healthHaver.id,out e);}
    uint LocalOriginBinding(){return origin;}
    void EnsureWireSession(){}
    static bool IsWorldPayload(byte op){return op==WireProtocol.MsgEnemyHitBatch||op==WireProtocol.MsgEnemyHitBatchAck;}
    static bool IsCompletePacket(byte[] d){
        return d.Length==32 && BitConverter.ToUInt32(d,0)==Magic && d[4]==MsgEnemyHit && d[6]==0;
    }
    bool TryCoalesceWorldSend(byte[] data,PeerHandle handle){return false;}
    void SendWrappedPoseForOrigin(byte[] d,ushort f,uint b,PeerHandle h){throw new Exception();}
    EtgMultiplayerPlugin server;
    readonly EtgMultiplayerPlugin[] clients=new EtgMultiplayerPlugin[4];
    bool dropWaiting,dropFinal,record,relayDamage;
    int observerPackets;
    int receipts,finals,orbs,fatalOrbs,confirmed,any,fatalCallbacks;
    double amount;
    byte[] lastWaiting,lastFinal,reenter;
    static PeerHandle Route(int n){return new PeerHandle{id=n};}
    static EtgMultiplayerPlugin Game(int seats,float hp) {
        Time.unscaledTime=0;
        var h=Instance=new EtgMultiplayerPlugin{hosting=true,hostHitBudget=0};
        h.Spawn(1,hp);
        for(byte k=1;k<=seats;k++){
            var c=h.clients[k]=new EtgMultiplayerPlugin{IsClient=true,server=h,mySlot=k,origin=0xf0100000u+k};
            c.Spawn(1,hp);
            c.punchoutDamageController=new PunchoutGunController();
            c.punchoutHooked=1;
            c.punchoutHandleEnemyHit=typeof(PunchoutGunController).GetMethod("HandleEnemyHit");
            c.BindPunchoutHandler();
            h.Seat(k,c.participantId,c.origin);
        }
        return h;
    }
    void Seat(int k,Guid id,uint binding){
        var peer=new Peer{assignedSlot=k,participantId=id,originBinding=binding};
        participants[id]=peer;peers[Route(k)]=remotePlayers[k]=peer;
    }
    void Leave(int slot){
        var peer=peers[Route(slot)];
        DiscardHostHitQueue(peer);
        peers.Remove(Route(slot));remotePlayers.Remove(slot);
        personalSlotSeenPickups[slot]=new HashSet<int>{77};
        personalSlotSeenPickups[0]=new HashSet<int>{88};
        personalRewardRolls["boss"]=new Dictionary<int,int>{{slot,77},{0,88}};
        personalRewardRolls["chest"]=new Dictionary<int,int>{{slot,66}};
        ReleaseDepartedSeat(peer,"fixture");
        if(personalSlotSeenPickups.ContainsKey(slot) || personalRewardRolls["boss"].ContainsKey(slot)
            || personalRewardRolls["chest"].ContainsKey(slot) || !personalSlotSeenPickups[0].Contains(88)
            || personalRewardRolls["boss"][0]!=88) throw new Exception("departed loot isolation");
    }
    HealthHaver Spawn(int id,float hp){
        var e=new EnemyState{wireId=id};enemyStates[id]=e;
        return e.actor.healthHaver=new HealthHaver{hp=hp,id=id,aiActor=e.actor};
    }
    HealthHaver Target {get{return enemyStates[1].actor.healthHaver;}}
    void Damage(HealthHaver h,float dmg,int? native=null) {
        object observation=null;
        if(!BeforeEnemyDamage(h,dmg,Vector2.zero,"fixture",CoreDamageTypes.None,DamageCategory.Normal,
            false,null,false,0,ref observation,0,native))throw new Exception("damage rejected");
        h.hp=Math.Max(0,h.hp-dmg);h.calls++;
        RemoteHitDamagePostfix(h,dmg);
        NetworkDamagePostfix(h,observation);
    }
    void ApplyRemoteEnemyDamage(HealthHaver h,float dmg,Vector2 v,string name,CoreDamageTypes types,
        DamageCategory cat,bool ignore,PixelCollider collider,bool caps,byte flags){Damage(h,dmg);}
    void Queue(int n,float damage=1){
        for(int i=0;i<n;i++)QueueEnemyHit(1,enemyStates[1],damage,Vector2.zero,CoreDamageTypes.None,
            DamageCategory.Normal,false,null,false,0);
        TickPendingEnemyHits();
    }
    // Synchronous in-memory link, real envelope and ACK paths. No socket is created.
    void SendTo(byte[] packet,PeerHandle to){
        WireEnvelope e;string reason;
        if(!EnvelopeCodec.TryRead(packet,packet.Length,out e,out reason)||e.SessionEpoch!=sessionEpoch
            ||e.WireSessionId!=wireSessionId||e.OriginBindingId!=origin)throw new Exception("envelope "+reason);
        var dst=IsClient?server:clients[to.id];
        byte[] d=dst.BorrowEnvelopeInnerBuffer(e.InnerLength);
        Buffer.BlockCopy(packet,e.InnerOffset,d,0,d.Length);
        if(IsClient){
            Peer p=dst.peers[Route(mySlot)];
            if(p.originBinding!=e.OriginBindingId||p.assignedSlot!=d[5])throw new Exception("link identity");
            if(d[4]==MsgEnemyHit)dst.HandleEnemyHit(d,Route(mySlot),p);
            else if(d[4]==WireProtocol.MsgEnemyHitBatch)dst.HandleEnemyHitBatch(d,Route(mySlot),p);
            else throw new Exception("request shape");
            return;
        }
        if(d[4]==MsgEnemyHitAck && d.Length>=PacketSize && BitConverter.ToUInt32(d,8)==0){
            receipts++;
            if(d.Length!=28+4*d[6]||d[6]==0||d[6]>32||d[5]!=0||d[7]!=ProtocolRevision
                ||BitConverter.ToUInt64(d,12)!=0||BitConverter.ToUInt32(d,20)!=dst.origin
                ||BitConverter.ToInt32(d,24)!=hostFloorCounter)throw new Exception("queue receipt");
            if(record)lastWaiting=(byte[])d.Clone();
            if(dropWaiting)return;
        } else {
            if(d[4]==MsgEnemyHitAck?!EnemyHitBatchAckWire.ValidSingle(d,0,d.Length):!ValidateEnemyHitBatchAckPacket(d))throw new Exception("terminal shape");
            finals++;
            if(record)lastFinal=(byte[])d.Clone();
            if(dropFinal)return;
        }
        dst.Receive(d);
    }
    bool BroadcastWorldPacket(byte[] data){
        Check(data.Length==34 && EnemyHitBatchAckWire.ValidSingle(data,0,data.Length),"observer shape");
        if(relayDamage){
            observerPackets++;
            foreach(var recipient in clients) if(recipient!=null){
                double amountBefore=recipient.amount;
                int orbsBefore=recipient.orbs, confirmedBefore=recipient.confirmed, starsBefore=recipient.punchoutDamageController.stars;
                recipient.Receive(data);
                recipient.Receive(data);
                Check(recipient.amount==amountBefore && recipient.orbs==orbsBefore && recipient.confirmed==confirmedBefore
                    && recipient.punchoutDamageController.stars==starsBefore,"observer must not award personal effects");
            }
        }
        return true;
    }
    void Receive(byte[] data){
        var old=Instance;Instance=this;
        try{DispatchClientWorldPacket(data,manualPeer);}finally{Instance=old;}
    }
    void HandleWorldPacket(byte[] d,PeerHandle from){
        LifeOrbHitAckPrefix(d,from);
        PunchoutHitAckPrefix(d,from);
        if(d[4]==MsgEnemyHitAck)HandleEnemyHitAck(d);
        else HandleEnemyHitBatchAck(d);
    }
    void HandleEnemyHitAck(byte[] d){
        ClientConfirmedHitCallbacksPrefix(this,d);
        HandleEnemyHitAckBody(d);
    }
    static int checks,failures;
    static void Check(bool ok,string what){
        checks++;
        if(!ok){failures++; Console.WriteLine("FAIL {0}",what);}
    }
    static void Backlog(){
        var h=Game(3,768);
        h.relayDamage=true;
        for(int k=1;k<=3;k++)h.clients[k].Queue(256);
        Check(h.deferredHostHitCount==768&&h.hostHitsQueueMax==768&&h.Target.calls==0,"3x256 admitted");
        Check(h.receipts==24 && h.finals==0,"eight compact queue receipts per peer");
        for(int k=1;k<=3;k++){
            var c=h.clients[k];var t=c.pendingEnemyHits[256];
            Check(!t.lifeOrbObserved&&!t.confirmedCallbacksObserved&&!t.punchoutObserved&&c.confirmed==0
                &&c.orbs==0&&c.punchoutAckNotFatal==0,"no pending callback");
        }
        int retained=0;
        for(int frame=1;frame<=192;frame++){
            Time.unscaledTime=frame/30f;
            for(int k=1;k<=3;k++)h.clients[k].TickPendingEnemyHits();
            if(frame==120)for(int k=1;k<=3;k++)retained+=h.clients[k].pendingEnemyHits.Count;
            h.DrainDeferredHostHits(HostHitsPerFrameDrain);
            if(h.deferredHostHitCount!=768-frame*4)throw new Exception("drain budget");
        }
        int calls=0;
        for(int k=1;k<=3;k++){
            var c=h.clients[k];calls+=c.confirmed;
            Check(c.confirmed==256&&c.any==768&&c.amount==256&&c.orbs==256,"256 personal confirmations, 768 all-player events");
            Check(c.pendingEnemyHits.Count==0&&c.hitPool.count==512,"ticket returned");
            Check(h.GetRunStats(k).damageDealt==256,"authoritative share");
        }
        var tail=h.clients[3];
        Check(h.observerPackets==768,"deferred requests and their retries notify once");
        Console.WriteLine("4P observer packets={0} per-client events={1}/{2}/{3}, personal={4}/{5}/{6}",h.observerPackets,
            h.clients[1].any,h.clients[2].any,tail.any,h.clients[1].confirmed,h.clients[2].confirmed,tail.confirmed);
        Check(retained==292 && h.receipts>24,"tail at t=4 and queue retries");
        Check(h.Target.calls==768 && h.Target.IsDead && h.hostHitsAppliedDeferred==768 && h.appliedHitOrdinal==768,
            "host once and only once");
        Check(tail.fatalOrbs==1&&tail.punchoutDamageController.stars==1&&tail.fatalCallbacks==1,"tail fatal callbacks");
        var last=h.hitHistories[h.peers[Route(3)]].acknowledgements[256];
        tail.Receive(last);tail.Receive(last);
        Check(tail.confirmed==256&&tail.fatalOrbs==1&&tail.punchoutDamageController.stars==1,"late duplicate terminal");
        Console.WriteLine("4P frame=192 t=6.4 host={0} confirmed={1} t4Retained={2} receipts={3} tailStars={4}",
            h.Target.calls,calls,retained,h.receipts,tail.punchoutDamageController.stars);
    }
    static void LossAndRenewal(){
        var h=Game(1,2);var c=h.clients[1];
        h.dropWaiting=true;h.record=true;c.Queue(2);
        Check(c.pendingEnemyHits[2].expires==4,"initial receipt lost");
        h.dropWaiting=false;Time.unscaledTime=.2f;c.TickPendingEnemyHits();
        Check(c.pendingEnemyHits[2].expires>8,"retry receipt renews");
        for(int n=1;n<=14;n++){Time.unscaledTime=n;c.TickPendingEnemyHits();}
        Check(c.pendingEnemyHits.Count==2&&h.deferredHostHitCount==2&&h.Target.calls==0,"14s slow drain");
        h.dropFinal=true;h.DrainDeferredHostHits(4);
        Check(c.confirmed==0&&h.Target.calls==2,"lost terminal");
        h.dropFinal=false;Time.unscaledTime=15.5f;c.TickPendingEnemyHits();
        Check(c.pendingEnemyHits.Count==0&&c.confirmed==2&&c.orbs==2&&c.punchoutDamageController.stars==1
            &&h.Target.calls==2&&h.lastFinal[4]==WireProtocol.MsgEnemyHitBatchAck,"retry cached batch");
        if(h.lastWaiting!=null)c.Receive(h.lastWaiting);
        c.Receive(h.lastFinal);
        Check(c.pendingEnemyHits.Count==0&&c.confirmed==2&&c.fatalCallbacks==1,"late waiting and final do not revive");
    }
    static void MixedBatch(){
        var h=Game(1,4);var c=h.clients[1];
        h.hostHitBudget=2;h.record=true;c.Queue(4);
        Check(c.confirmed==2&&c.orbs==2&&c.pendingEnemyHits.Count==2&&h.deferredHostHitCount==2,"mixed batch split");
        Check(h.lastWaiting!=null&&h.lastWaiting[6]==2&&BitConverter.ToUInt32(h.lastWaiting,28)==3
            &&BitConverter.ToUInt32(h.lastWaiting,32)==4,"pending records separate");
        c.reenter=BuildHitAck(3,1,1,1);
        h.DrainDeferredHostHits(2);
        Check(c.confirmed==4&&c.orbs==4&&c.punchoutDamageController.stars==1&&c.fatalCallbacks==1
            &&c.pendingEnemyHits.Count==0&&h.Target.calls==4,"nested terminal delivery");
        h.hostHitBudget=0;h.Target.hp=1;c.Queue(1);h.Target.hp=0;
        h.DrainDeferredHostHits(1);
        Check(c.pendingEnemyHits.Count==0&&c.orbs==4&&c.confirmed==4&&c.punchoutDamageController.stars==1,
            "zero-damage terminal still retires");
    }
    static void NamespaceAndCapacity(){
        var h=Game(1,1000);var c=h.clients[1];h.record=true;
        c.Queue(257);
        Check(h.deferredHostHitCount==256&&h.hostHitsQueueRejected==1&&c.pendingEnemyHits[257].expires==4,
            "rejected is not queued");
        Time.unscaledTime=4;h.dropWaiting=true;c.TickPendingEnemyHits();
        Check(!c.pendingEnemyHits.ContainsKey(257)&&c.pendingEnemyHits.Count==256,"plain timeout retained for rejection");
        h.ClearDeferredHostHits();c.ClearPendingEnemyHits();
        h=Game(1,100);c=h.clients[1];h.dropWaiting=true;h.record=true;Time.unscaledTime=4;
        c.Queue(1);var wait=h.lastWaiting;
        if(wait!=null){
            var bad=(byte[])wait.Clone();
            WriteCombatUInt32(bad,20,c.origin^0x10000u);c.Receive(bad);
            bad=(byte[])wait.Clone();WriteCombatUInt32(bad,24,3);c.Receive(bad);
            bad=(byte[])wait.Clone();bad[6]=2;c.Receive(bad);
        }
        Check(wait!=null&&c.pendingEnemyHits[1].expires==8,"bad binding/floor/count ignored");
        Time.unscaledTime=5;if(wait!=null)c.Receive(wait);
        Check(c.pendingEnemyHits[1].expires==13,"valid single extends");
        c.origin++;
        Time.unscaledTime=6;if(wait!=null)c.Receive(wait);
        c.TickPendingEnemyHits();
        Check(c.pendingEnemyHits.Count==0&&c.hitPool.count==512,"binding change retires");
        h=Game(1,1);c=h.clients[1];c.Queue(1);h.dropWaiting=true;
        Time.unscaledTime=6.4f;c.TickPendingEnemyHits();h.DrainDeferredHostHits(1);
        Check(c.confirmed==1&&c.punchoutDamageController.stars==1&&h.Target.calls==1,
            "one receipt alone covers the 30 Hz tail");
        h=Game(1,100);c=h.clients[1];h.dropWaiting=true;h.record=true;c.Queue(1);
        h.DiscardHostHitQueue(h.peers[Route(1)]);
        Time.unscaledTime=4;c.TickPendingEnemyHits();h.DrainDeferredHostHits(1);
        Check(c.pendingEnemyHits.Count==0&&h.Target.calls==0&&h.deferredHostHitCount==0,"disconnect and no receipts");
    }

    static void Controls(){
        var h=Game(1,4);var c=h.clients[1];h.record=true;c.Queue(2);
        Check(h.deferredHostHitCount==2&&c.pendingEnemyHits.Count==2&&c.orbs==0&&c.confirmed==0
            &&c.punchoutAckNotFatal==0&&!c.pendingEnemyHits[1].lifeOrbObserved,"mixed nonterminal inert");
#if OLDHOST
        Check(h.receipts==0,"old host silent");
#else
        Check(h.receipts==1&&h.lastWaiting[6]==2,"new host sends one waiting list");
#endif
        Time.unscaledTime=1;c.TickPendingEnemyHits();
        Check(c.pendingEnemyHits[1].expires==4,"old endpoint has no extension");
        h.DrainDeferredHostHits(4);
        Check(c.confirmed==2&&c.orbs==2&&c.pendingEnemyHits.Count==0,"unchanged terminal batch");
        c.Queue(1);h.DrainDeferredHostHits(1);
        Check(c.confirmed==3&&c.orbs==3&&c.pendingEnemyHits.Count==0,"unchanged single");
        c.Queue(1);Time.unscaledTime=5;c.TickPendingEnemyHits();h.DrainDeferredHostHits(1);
        Check(c.confirmed==3&&h.Target.calls==4&&c.punchoutDamageController.stars==0,"legacy 4s remains");
        Console.WriteLine("mixed early=3 late=0 hostCalls={0} pendingFrames={1} oldExpiry=4",h.Target.calls,h.receipts);
    }
    static readonly GameActorEffect fire=new GameActorFireEffect(), poison=new GameActorHealthEffect();
    RuntimeGameActorEffectData Apply(int slot,int kind){
        var d=new RuntimeGameActorEffectData{actor=Target.aiActor};
        Attach(d,slot,kind);
        return d;
    }
    void Attach(RuntimeGameActorEffectData d,int slot,int kind){
        if(kind==2){
#if OLDHOST
            applyingFreezeHitSlot=slot;
            FreezeHitAppliedPostfix(d);
            applyingFreezeHitSlot=-1;
#else
            var previous=freezeHitAttribution.Current;
            freezeHitAttribution.EnterSource(slot);
            try{FreezeHitAppliedPostfix(d);}finally{freezeHitAttribution.Restore(previous);}
#endif
        }else{
#if OLDHOST
            applyingHealthHitSlot=slot;
            ApplyOwnedHealthEffect(kind==1?fire:poison,d.actor,d,1);
            applyingHealthHitSlot=-1;
#else
            var previous=statusDamageScope.HealthHitSlot;
            statusDamageScope.EnterHealthHit(slot);
            try{ApplyOwnedHealthEffect(kind==1?fire:poison,d.actor,d,1);}finally{statusDamageScope.RestoreHealthHit(previous);}
#endif
        }
    }
    void Tick(RuntimeGameActorEffectData d,int kind,float damage){
        if(kind==2){
            FreezeState before=null;
            FreezeHitRemovedPrefix(d,ref before);
            try{Damage(Target,damage);}finally{FreezeHitRemovedFinalizer(before);}
        }else{
            HealthState before=null;
            HealthEffectTickPrefix(d.actor,d,ref before);
            try{Damage(Target,damage);}finally{HealthEffectTickFinalizer(before);}
        }
    }
    static void Attribution(){
        for(int kind=0;kind<3;kind++){
            var h=Game(1,5);h.Target.IsBoss=true;
            Guid a=h.ParticipantForSlot(1),b=Guid.NewGuid();
            var old=h.Apply(1,kind);
            h.Leave(1);h.Seat(1,b,333);
            var replacement=h.GetRunStats(1);h.statsRetiredDirty=false;
            h.ambient=1;
            h.FixtureAttributionSlots(1);
            if(kind!=2){
                h.Tick(old,kind,2);
                Check(h.statsRetiredDirty&&replacement.damageDealt==0,"nonlethal marks retired dirty");
                h.statsRetiredDirty=false;
            }
            h.Tick(old,kind,5);
            var owner=h.FindRecordedParticipant(a);
            Check(owner!=null&&owner.retired&&owner.departed&&owner.damageDealt==5&&owner.kills==1
                &&owner.rooms.Count==1&&owner.rooms[0].damage==5&&owner.rooms[0].bossDamage==5
                &&owner.rooms[0].kills==1&&owner.rooms[0].bosses==1,"original total/room/boss/death");
            Check(h.statsRetiredDirty&&replacement.participantId==b&&replacement.damageDealt==0
                &&replacement.kills==0&&replacement.rooms.Count==0,"replacement not credited");
            Guid death;
            Check(h.enemyStates[1].deathParticipant==a&&h.nativeCombatDeathOwners.TryGetValue(h.Target,out death)
                &&death==a&&h.worldUnknownDamage==0&&h.roomLedger["R36"].damage==5,"death identity and aggregate");
            h.RecordEnemyRoomDeath(h.enemyStates[1],h.Target,true);
            Check(h.roomLedger["R36"].kills==1,"death counted once");
            if(kind!=2)RemoveOwnedHealthEffect(kind==1?fire:poison,old.actor,old);
            Check(h.healthEffectOwners.Count==0&&h.freezeHitOwners.Count==0,"effect release");
        }
    }
    static void UnknownAndNested(){
        for(int kind=0;kind<3;kind++){
            var h=Game(1,2);var old=h.Apply(1,kind);
            h.Leave(1);h.Seat(1,Guid.NewGuid(),211);
            var b=h.GetRunStats(1);h.participantHistory.Clear();
            h.ambient=1;h.FixtureHitSlot(1);
            h.Tick(old,kind,2);
            Check(h.worldUnknownDamage==2&&b.damageDealt==0&&b.kills==0&&h.enemyStates[1].deathParticipant==Guid.Empty
                &&h.nativeCombatDeathOwners.Count==0&&h.roomLedger["R36"].kills==1,"missing record goes to unknown");
            h=Game(0,4);old=h.Apply(1,kind);
            h.Seat(1,Guid.NewGuid(),11);b=h.GetRunStats(1);h.ambient=1;h.FixtureHitSlot(1);
            h.Tick(old,kind,2);
            Check(h.worldUnknownDamage==2&&b.damageDealt==0,"unknown at capture never gains owner");
        }
        // No intervening stats broadcast: first tick while the seat is empty,
        // then another after replacement but before the new player's ledger opens.
        var gap=Game(1,6);
        Guid previous=gap.ParticipantForSlot(1);
        var effect=gap.Apply(1,0);
        gap.Leave(1);gap.Tick(effect,0,2);
        gap.Seat(1,Guid.NewGuid(),334);gap.Tick(effect,0,4);
        var current=gap.GetRunStats(1);var departed=gap.FindRecordedParticipant(previous);
        Check(departed!=null&&departed.damageDealt==6&&departed.kills==1&&current.damageDealt==0
            &&current.kills==0&&gap.worldUnknownDamage==0,"turnover before broadcast");
        var game=Game(2,30);
        var a=game.Apply(1,0);var bIce=game.Apply(2,2);var host=game.Apply(0,1);
        game.peers[Route(1)].originBinding++;
        HealthState before=null;HealthEffectTickPrefix(a.actor,a,ref before);
        game.Tick(bIce,2,2);game.Tick(host,1,3);game.Damage(game.Target,4,2);
        HealthEffectTickFinalizer(before);
        game.FixtureHitSlot(2);game.Damage(game.Target,5);
        Check(game.GetRunStats(0).damageDealt==3&&game.GetRunStats(1).damageDealt==4
            &&game.GetRunStats(2).damageDealt==7,"nested restoration, same-participant rebind and direct hit");
        game.Apply(1,2);
        FreezeHitActorDestroyedPrefix(game.Target.aiActor);HealthEffectActorDestroyedPrefix(game.Target.aiActor);
        Check(game.healthEffectOwners.Count==0&&game.freezeHitOwners.Count==0,"destroy cleanup");
    }
    static readonly Func<long> Alloc=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
        typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",Type.EmptyTypes));
    static void Measure(string name,Action step){
        for(int i=0;i<2304;i++)step();
        long start=Alloc();
        for(int i=0;i<N;i++)step();
        long bytes=Alloc()-start;
        Console.WriteLine("warm {0} iterations={1} bytes={2}",name,N,bytes);
        Check(bytes==0,name);
    }
    static void Hot(){
        var h=Game(1,1000000);var c=h.clients[1];
        Measure("deferred-single+retry+terminal",delegate{
            c.Queue(1);
            Time.unscaledTime+=.25f;c.TickPendingEnemyHits();
            h.DrainDeferredHostHits(4);
        });
        Check(c.confirmed==N+2304&&c.orbs==c.confirmed&&c.pendingEnemyHits.Count==0
            &&h.Target.calls==c.confirmed&&h.receipts==2*c.confirmed,"warm single coverage");
        Measure("deferred-pair+retry+terminal",delegate{
            c.Queue(2);Time.unscaledTime+=.25f;c.TickPendingEnemyHits();h.DrainDeferredHostHits(4);
        });
        Check(c.confirmed==3*(N+2304)&&c.orbs==c.confirmed&&c.any==c.confirmed&&c.pendingEnemyHits.Count==0
            &&h.Target.calls==c.confirmed&&h.receipts==4*(N+2304),"warm pair coverage");
        // Oldest cached reply and a new inline application share one receive batch.
        var history=h.hitHistories[h.peers[Route(1)]];
        uint first=history.order.Peek();
        c.FixtureHitSequence(first-1);
        c.QueueEnemyHit(1,c.enemyStates[1],1,Vector2.zero,CoreDamageTypes.None,
            DamageCategory.Normal,false,null,false,0);
        uint next=history.highest+1;
        h.record=true;h.hostHitBudget=1;
        c.FixtureHitSequence(next-1);c.Queue(1);
        Check(history.order.Count==2048&&history.acknowledgements.Count==2048&&h.lastFinal[4]==WireProtocol.MsgEnemyHitBatchAck
            &&BitConverter.ToUInt32(h.lastFinal,8)==first&&BitConverter.ToUInt32(h.lastFinal,26)==next,
            "evicted ACK still in batch is immutable");
        h=Game(1,1000000);
        var acid=h.Apply(1,0);var ice=h.Apply(1,2);h.Tick(ice,2,1);
        Guid who=h.ParticipantForSlot(1);h.Leave(1);h.Seat(1,Guid.NewGuid(),75);var other=h.GetRunStats(1);
        Measure("retired-DOT+live-freeze+room",delegate{
            h.Tick(acid,0,1);
            h.Attach(ice,1,2);h.Tick(ice,2,1);
        });
        var former=h.FindRecordedParticipant(who);
        Check(other.damageDealt==N+2304&&former!=null&&former.damageDealt==N+2305
            &&h.roomLedger["R36"].damage==2*(N+2304)+1,"warm attribution coverage");
    }
    void FixtureHitSlot(int slot){
#if OLDHOST
        applyingHitSlot=slot;
#else
        combatHitScope.BeginHit(slot);
#endif
    }
    void FixtureAttributionSlots(int slot){
        FixtureHitSlot(slot);
#if OLDHOST
        applyingEffectAttributionSlot=applyingEffectSlot=slot;
#else
        effectAttributionState.BeginScope(slot);
        combatHitScope.BeginEffect(slot);
#endif
    }
    void FixtureHitSequence(uint seq){
#if OLDHOST
        nextHitSequence=seq;
#else
        combatProgress.RestorePublishedHitSequence(seq);
#endif
    }
    public static int Run(){
        Check(ProtocolRevision==255&&WireProtocol.CompatibilityRevision==415
            &&HostHitQueueCapacityPerConnection==256&&HostHitsPerFrameDrain==4,"wire / budget");
#if OLDHOST && !OLDCLIENT || OLDCLIENT && !OLDHOST
        Controls();
#else
        Backlog();LossAndRenewal();MixedBatch();NamespaceAndCapacity();
        Attribution();UnknownAndNested();Hot();
#endif
        Console.WriteLine("R36A checks={0} failures={1} wire={2} compat={3} unity=false link=memory",
            checks,failures,ProtocolRevision,WireProtocol.CompatibilityRevision);
        return failures;
    }
}
'@
    '}'
    $callbackHistory
    'namespace EtgMultiplayer {'
    'internal static class ParticipantIdentityFlow {'
    Project 'M:EtgMultiplayer.ParticipantIdentityFlow.ParticipantForSlot(EtgMultiplayer.EtgMultiplayerPlugin.ParticipantIdentityPort,System.Int32)'
    '}'
    Project @(
        'T:EtgMultiplayer.CombatReplicationProgressCore'
        'T:EtgMultiplayer.CombatHitScopeCore'
        'T:EtgMultiplayer.EtgMultiplayerEffectAttributionState'
        'T:EtgMultiplayer.FreezeHitAttributionSlotCore'
        'T:EtgMultiplayer.StatusDamageAttributionScopeCore'
        'T:EtgMultiplayer.EnemyReplicaRecoveryCore'
        'T:EtgMultiplayer.PickupOutcomeCapacityGateCore'
    )
    if(!$oldClient) {
        'internal sealed class EtgMultiplayerActiveEffectsState {'
        foreach($name in 'lifeOrbConfirmDelivered','lifeOrbA2aUnavailable','lifeOrbHookLogs','lifeOrbAckRing','lifeOrbAckCursor','lifeOrbAckEpoch') {
            Project "F:EtgMultiplayer.EtgMultiplayerActiveEffectsState.$name"
        }
        '}'
    }
    '}'
)
Write-Host "R36A mode=$Mode in-memory C# 5 CLR=$([Environment]::Version)"
$fixtures = @(Add-Type -TypeDefinition ($pieces -join [char]10) -CompilerOptions '/langversion:5','/optimize+','/nowarn:0649,0414,0169' -ErrorAction Stop -PassThru |
    Where-Object FullName -ceq 'EtgMultiplayer.EtgMultiplayerPlugin')
if ($fixtures.Count -ne 1) { throw "R36A $Mode expected one compiled fixture type; found $($fixtures.Count)" }
$fixtureType = $fixtures[0]
if ($fixtureType::Run()) {throw "R36A $Mode failed"}
