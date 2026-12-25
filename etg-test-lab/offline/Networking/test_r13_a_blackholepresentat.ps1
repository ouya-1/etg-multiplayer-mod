#requires -Version 7
# Offline C# 5. Full black-hole files, envelope dispatch, hit handlers and queues.
# Project only the relevant world routes and the enemy-ID reset. No game, hooks or I/O.
$ErrorActionPreference = 'Stop'
$repo = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
function Plain($path) {
    for ($f = Get-Item -LiteralPath $path -Force; $f; ) {
        if ($f.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked path: $path" }
        if ($f.PSIsContainer) { $f = $f.Parent } else { $f = $f.Directory }
    }
}
Plain $PSCommandPath
Plain (Join-Path $repo 'src')
. (Join-Path $PSScriptRoot '../Gameplay/helpers/GameplayOfflineCompilation.ps1')
$byLeaf = Get-H2UnitIndex (Join-Path $repo 'src')
$cache = @{}
function Source($name) {
    if (!$cache.ContainsKey($name)) {
        $file = $byLeaf.get_Item("$name.cs")
        Plain $file
        $cache[$name] = [IO.File]::ReadAllText($file)
    }
    $cache[$name]
}
function Part($name,$first,$stop) {
    $s = Source "EtgMultiplayer$name"
    $i = $s.IndexOf($first,[StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing $name $first" }
    $j = $s.IndexOf($stop,$i+$first.Length,[StringComparison]::Ordinal)
    if ($j -lt 0) { throw "Missing $name $stop" }
    $s.Substring($i,$j-$i)
}
function Member($name,$signature) {
    $pattern = '(?ms)^        ' + [regex]::Escape($signature) + '.*?^        \}\r?$'
    $m = [regex]::Matches((Source "EtgMultiplayer$name"),$pattern)
    if ($m.Count -ne 1) { throw "Missing or ambiguous $name $signature" }
    $m[0].Value
}
$files = foreach ($name in 'EtgMultiplayerBlackHolePresentation','EtgMultiplayerBlackHoleAuthority',
    'BlackHolePresentationWire','BlackHolePresentationVisual','EtgMultiplayerProjectileWire',
    'EtgMultiplayerEntityIds','EtgMultiplayerPacketSlice','PoseBufferSlot','EtgMultiplayerEffectAttributionState',
    'EtgMultiplayerCombatHitScopeCore','EtgMultiplayerEnemyHitBatchAckWire') {
    $s = Source $name
    $s.Substring($s.IndexOf('namespace EtgMultiplayer'))
}
$files += (Part Protocol 'namespace EtgMultiplayer' 'public sealed class RemotePoseGate') + '}'
$peer = Part Transport 'public struct PeerHandle : IEquatable<PeerHandle>' '// 计划 §5.4'
if ((Member Floors 'private void BeginHostFloor(') -notmatch '(?s)domainRoutes.Cleanup\(EtgCleanupReason.FloorTransition\);.*sessionAuthority.PublishHostFloor\(floor.generation\);' -or
    (Source EtgDomainRoutes) -notmatch 'case EtgCleanupReason.FloorTransition:\s*cleanup.OnFloorTransition\(\);' -or
    (Member Session 'private sealed class SessionCleanupRoute') -notmatch 'OnFloorTransition\(\)\s*\{(?:\s*//[^\n]*\n)*\s*owner.ClearEnemies\(\);' -or
    (Member ModEnemyLifecycle 'private void ClearEnemies(') -notmatch '(?s)ClearEnemyStates\(\);.*ClearPendingEnemyHits\(\);.*ClearDeferredHostHits\(\);.*nextEnemyId = 0;') {
    throw 'Check host floor reset projection'
}
. (Join-Path $PSScriptRoot '../Gameplay/test_wf6_enemy_hit_pool.ps1') -ProjectionOnly
$packetIndex = New-PacketDomainIndex
$hit = Get-B10CombatProjection $packetIndex 0x20
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$port = (Get-TestMember -Index $packetIndex -TypeName $plugin -Kind NestedType -Name ParticipantIdentityPort).Node
$borrow = (Get-TestMember -Index $packetIndex -TypeName $plugin -Kind Method -Name CanBorrowEnvelopeInner).Node
$model = $packetIndex.Compilation.GetSemanticModel($borrow.GetLocation().SourceTree)
$borrowCode = [Text.StringBuilder]::new($borrow.ToString())
foreach ($comparison in $borrow.DescendantNodes() | Where-Object { $_.OperatorToken.Text -ceq '==' } | Sort-Object SpanStart -Descending) {
    $value = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetConstantValue($model,$comparison.Right,[Threading.CancellationToken]::None)
    if (!$value.HasValue) { throw "Unresolved envelope opcode: $comparison" }
    $offset = $comparison.Right.SpanStart - $borrow.SpanStart
    $null = $borrowCode.Remove($offset,$comparison.Right.Span.Length).Insert($offset,[string]$value.Value)
}
$peer += [Environment]::NewLine + (@(
    'internal sealed class ParticipantIdentityFlow {'
    Member Identity 'internal static uint BindPeerOrigin('
    Member Identity 'internal static void ReleasePeerOrigin('
    '}'
) -join [Environment]::NewLine)
$members = @(
    Member BigShotgun 'private Peer PlayerShotPeer('
    Member BigShotgun 'private bool PlayerShotPeerOnFloor('
    Member Blanks 'private Peer FindPeerBySlot('
    Member PlayerShots 'private static ulong PlayerShotKey('
    Part SessionAuthorityAccess 'private uint BindPeerOrigin(' 'private void InitializeParticipantIdentity('
    'internal struct ParticipantIdentityPort {'
    foreach ($node in $port.Members) {
        if ($node.Declaration.Variables.Identifier.ValueText -ceq 'owner' -or $node.Identifier.ValueText -cin
            'ParticipantIdentityPort','originBindings','ReleaseAttempts','ClearSlotVitalsEquipment','RetireCoinAnnounceWindow','RetirePlayerShotPeer') { $node.ToString() }
    }
    '}'
    Part Blanks 'private readonly WorldReplayOriginContextCore' '// ---- diagnostics'
    (Get-TestMember -Index $packetIndex -TypeName $plugin -Kind Property -Name currentEnvelopeBinding).Source
    'class FlippableCover {}'
    Part Combat 'private readonly EtgMultiplayerEffectAttributionState effectAttributionState' 'private void ResetEffectAttributionScope('
    (Get-TestMember -Index $packetIndex -TypeName $plugin -Kind Field -Name projectilesState).Source
    'internal sealed class EtgMultiplayerProjectilesState {'
    Part ProjectilesState 'internal readonly Dictionary<Projectile, uint> remoteProjectileIds' 'internal readonly Dictionary<uint, EtgMultiplayerPlugin.NetworkProjectile> pendingProjectiles'
    '}'
    Member World 'private bool IsWorldSessionEnvelopeReady('
    Member World 'private ushort CurrentWorldFloor('
    Member World 'private bool TryWrapWorldPacketInto('
    Part BossFlagProgress 'private const byte MsgBossFlagProgress =' 'private const byte NormalLichParadoxProgress'
    Part World 'private readonly PoseBufferSlot bossProgressReceive' '// The scope is decided'
    Member World 'private void DispatchWorldEnvelope('
    Member World 'private bool AdmitWorldEnvelope('
    Member World 'private void DeliverWorldInner('
    $borrowCode.ToString()
    (Get-TestMember -Index $packetIndex -TypeName $plugin -Kind Field -Name envelopeBorrowBuffers).Source
    Member World 'private byte[] BorrowEnvelopeInnerBuffer('
    [IO.File]::ReadAllText("$PSScriptRoot/fixtures/WorldUnrelatedDelivery.cs.inc")
    'static class DoorLockWire {' + ([regex]::Match((Source 'EtgMultiplayerDoorLockWire'), 'public const byte MsgDoorLockRequest\s*=\s*0xA0;').Value) + '}'
    'static class SharedKeyWire {' + ([regex]::Match((Source 'EtgMultiplayerSharedKeysCore'), 'public const int Size\s*=\s*104;').Value) + '}'
    Member World 'private bool TryGetClientWorldSender('
    Part World 'private void HandleClientWorldPacket(' 'if (TryUpBeforeRecovery('
    Part World 'if (connection.recoveryRequired && packet[4] != MsgEnemyRequest)' '// A matching route consumes'
    (Part World 'if (packet[4] == MsgBlackHoleState' 'if (packet[4] == MsgInstantSingleVisual)').Replace('return true;', 'return;')
    (Part World 'else if (packet[4] == MsgEnemyHit)' 'else if (packet[4] == GripMasterBanishWire.Message)').Substring(5)
    '}'
    'void ClearEnemies() { enemyStates.Clear();'
    Part ModEnemyLifecycle 'ClearPendingEnemyHits();' 'currentRoomSealSnapshot.ClearOnEnemyReset();'
    '}'
    'internal static class PacketInput {'
    Member PacketInput 'internal static byte[] CopyOwned('
    '}'
    $hit.Hit
    Get-HitBatchProjection $packetIndex
    Member FreezeHits 'private static bool FreezeHitPacketValid('
    Member Mod 'private static byte[] BuildPacket('
    Member Mod 'private static void WritePacketHeader('
    Part Combat 'private const byte MsgEnemyHit =' 'private const byte MsgRunStats'
    Part Combat 'private long hostHitRequestsReceived' 'private sealed class CombatState'
    'private sealed class CombatState {'
    foreach ($name in 'preHitHealth','hitReplies') {
        (Get-TestMember -Index $packetIndex -TypeName "$plugin+CombatState" -Kind Field -Name $name).Source
    }
    '}'
    Part Combat 'private readonly CombatState combatState' 'private readonly Dictionary<int, PlayerRunStats> runStats'
    Part Combat 'private readonly CombatHitScopeCore combatHitScope' 'private readonly string[] hitSourceBySlot'
    'internal sealed class PunchoutGunController {} internal sealed class KillSynergyCollision {}'
    Member Combat 'internal sealed class PendingEnemyHit'
    Member Combat 'internal struct HitTicket'
    Part Combat 'private struct RemoteHitDamage' 'private static void RemoteHitDamagePostfix('
    Part Combat 'private long enemyHitsApplied;' 'private const int HitCapacity'
    Part Combat '[System.Runtime.InteropServices.StructLayout(' 'private sealed class PlayerRunStats'
    Part Combat 'private const int EnemyHitGlitter =' 'private void InstallCombatHooks('
    Part Combat '[System.ThreadStatic] private static byte[] hit32' 'private static bool ValidateEnemyHitBatchAckPacket('
    Part Combat 'private readonly byte[][] hitBatchBuffers =' 'private readonly List<HitTicket> queuedHitTickets'
    Part Combat 'private struct CollectedHitAck' 'private void FlushInitialHits('
    Part Combat 'private string RemoteHitSource(' '// The ACK dispatcher'
    Member Combat 'private static bool IsFinite('
    Member RollDamage 'private static void ApplyRemoteEnemyDamage('
)
$fixture = @'
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using System.Text;
using HarmonyLib;
using UnityEngine;
using Dungeonator;
using Object=UnityEngine.Object;
using B=EtgMultiplayer.BlackHolePresentationWire;
using Mod=EtgMultiplayer.EtgMultiplayerPlugin;
namespace HarmonyLib {
    public class Harmony {public void Patch(MethodInfo m,HarmonyMethod prefix=null,HarmonyMethod postfix=null,
        HarmonyMethod transpiler=null,HarmonyMethod finalizer=null){}}
    public class HarmonyMethod {public HarmonyMethod(Type t,string n){}}
    public static class AccessTools {
        public static MethodInfo Method(Type t,string n,Type[] a=null){return t.GetMethod(n);}
        public static MethodInfo PropertyGetter(Type t,string n){return null;}
        public static FieldInfo Field(Type t,string n){return t.GetField(n);}
    }
    public class CodeInstruction {
        public OpCode opcode; public object operand;
        public List<int> labels=new List<int>(),blocks=new List<int>();
        public bool Calls(MethodInfo method){return false;}
        public CodeInstruction(OpCode op,object arg=null){opcode=op;operand=arg;}
    }
}
namespace UnityEngine {
    public static class Time {public static float unscaledTime;}
    public static class Mathf {public static float Max(float a,float b){return Math.Max(a,b);}}
    public struct Vector2 {
        public float x,y; public static Vector2 zero;
        public Vector2(float a,float b){x=a;y=b;}
        public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2(a.x-b.x,a.y-b.y);}
        public static float SqrMagnitude(Vector2 a){return a.x*a.x+a.y*a.y;}
        public float magnitude {get{return (float)Math.Sqrt(SqrMagnitude(this));}}
        public Vector3 ToVector3ZUp(){return new Vector3{x=x,y=y};}
    }
    public struct Vector3 {
        public float x,y,z; public static Vector3 zero;
        public Vector2 XY(){return new Vector2(x,y);}
        public RoomHandler GetAbsoluteRoom(){throw new Exception();}
    }
    public struct Vector4 {public Vector4(float x,float y,float z,float w){}}
    public class Transform {public Vector3 position;}
    public class Component {
        public bool enabled=true; public GameObject gameObject;
        public Transform transform {get{return gameObject.transform;}}
        public T GetComponent<T>() where T:class{return gameObject.GetComponent<T>();}
    }
    public class GameObject {
        public Transform transform=new Transform(); public bool activeSelf=true,activeInHierarchy=true;
        public GameObject(string name=""){}
        public T AddComponent<T>() where T:Component,new(){return new T{gameObject=this};}
        public T GetComponent<T>() where T:class{return null;}
    }
    public class Object {public static void Destroy(object o){var g=o as GameObject;if(g!=null)g.activeSelf=false;}}
    public class Material {
        public Material(object shader){}
        public float GetFloat(string s){return 1;}
        public void SetFloat(string s,float v){}
        public void SetVector(string s,Vector4 v){}
    }
}
namespace Dungeonator {public class RoomHandler{public void ApplyActionToNearbyEnemies(Vector2 p,float r,Action<AIActor,float> a){}}}
public class BraveBehaviour {}
public class Pixelator {
    public static Pixelator Instance=new Pixelator(); public int passes;
    public void RegisterAdditionalRenderPass(Material m){passes++;}
    public void DeregisterAdditionalRenderPass(Material m){passes--;}
}
public class GameManager {
    public static GameManager Instance=new GameManager(); public bool IsLoadingLevel;
    public GameManager MainCameraController {get{return this;}} public GameManager Camera {get{return this;}}
    public Vector3 WorldToViewportPoint(Vector3 p){return p;}
    public PlayerController PrimaryPlayer=new PlayerController();
}
public class PlayerController {}
public class Projectile {public PlayerController Owner;}
public class PixelCollider {}
public enum CoreDamageTypes {}
public enum DamageCategory {Normal,BlackBullet=4,Unstoppable=5}
public class HealthHaver {
    public bool IsDead; public float hp=100; public int calls; public AIActor aiActor;
    public string overrideDeathAnimation;
    public float GetCurrentHealth(){return hp;}
    public void ApplyDamage(float d,Vector2 v,string n,CoreDamageTypes t,DamageCategory c,bool a,PixelCollider p,bool b){hp-=d;calls++;}
}
public class Knockback {
    public static implicit operator bool(Knockback k){return k!=null;}
    public void ApplyKnockback(Vector2 d,float f){throw new Exception();}
}
public class AIActor {
    public HealthHaver healthHaver=new HealthHaver(); public Vector2 CenterPosition;
    public bool HasOverrideDodgeRollDeath,IsGone,HasBeenGlittered,IsNormalEnemy=true,isActiveAndEnabled=true,HasBeenEngaged=true;
    public string OverrideDodgeRollDeath; public Knockback knockbackDoer;
    public SpeculativeRigidbody specRigidbody=new SpeculativeRigidbody();
    public AIActor(){healthHaver.aiActor=this;}
}
public class SpeculativeRigidbody:Component {
    public AIActor aiActor; public Projectile projectile; public Vector2 UnitCenter;
    public bool CollideWithOthers=true; public List<PixelCollider> PixelColliders=new List<PixelCollider>();
}
public class PhysicsEngine {
    public static PhysicsEngine Instance=new PhysicsEngine();
    public List<SpeculativeRigidbody> AllRigidbodies=new List<SpeculativeRigidbody>();
}
public class DebrisObject:Component {public bool IsPickupObject;public tk2dBaseSprite sprite;}
public static class StaticReferenceManager {public static List<DebrisObject> AllDebris=new List<DebrisObject>();}
public class tk2dBaseSprite {public Vector2 WorldCenter;public enum Anchor{MiddleCenter}
    public void PlaceAtPositionByAnchor(Vector2 p,Anchor a){}}
public class BlackHoleDoer:Component {
    public static int calls; public int m_planetsEaten;
    public float radius,damageRadius,gravitationalForce,gravitationalForceActors,damageToEnemiesPerSecond,m_radiusSquared;
    public bool destroysBullets,m_cachedOuterLimitsSynergy;
    public PlayerController SpawningPlayer;public Projectile projectile;public GameObject OuterLimitsVFX;
    public tk2dBaseSprite sprite;public SpeculativeRigidbody specRigidbody;
    public void OuterLimitsProcessEnemy(AIActor a,float d){throw new Exception();}
    public bool AdjustRigidbodyVelocity(SpeculativeRigidbody b){calls++;return true;}
    public bool AdjustDebrisVelocity(DebrisObject d){throw new Exception();}
}
public static class SpawnManager {public static GameObject SpawnVFX(GameObject g){throw new Exception();}}
public static class ShaderCache {public static object Acquire(string s){return null;}}
public static class AkSoundEngine {public static void PostEvent(string s,GameObject go){}}
public static class StringTableManager {public static string GetEnemiesString(string key){return key;}}
namespace EtgMultiplayer {
__PEER__
public partial class EtgMultiplayerPlugin {
__MEMBERS__
    const int PacketSize=24,MaxPeers=3;
    const uint Magic=WireProtocol.Magic;
    const byte ProtocolRevision=WireProtocol.Revision,MsgPlayerState=1,MsgGoopChunk=2,MsgGoopBaselineBegin=3,
        MsgGoopBaselineEnd=4,MsgEnemyDeath=5,MsgEnemyRemove=6,MsgGoopOps=7,MsgPlayerViewport=8,
        MsgActiveItemUse=9,MsgGoopBaselineApplied=10,MsgEnemyRequest=0x14;
    const byte EnemyHitNativePlayerExplosion=4,EnemyHitNativePlayerChainLightning=8,EnemyHitNativePlayerRoll=12,
        EnemyHitNativePlayerLifeOrbBurst=16,EnemyHitNativePlayerInstantEffect=32,EnemyHitNativePlayerFrozenRoll=36,
        EnemyHitDevolver=40,EnemyHitFreeze=44,EnemyHitWolf=48,EnemyHitNativeBlueGuon=52,EnemyHitInstantSingle=60,
        EnemyHitNativePlayerKnife=64,EnemyHitNativePlayerSword=128,DirectGunStatus=9;
    const float GameplayHeartbeatInterval=.2f,ProjectileSnapshotInterval=.05f;
    static Mod Instance; bool IsClient,hosting=true,sessionStarted=true,ClientRecoveryBlocked;
    Guid wireSessionId=Guid.NewGuid();
    uint sessionEpoch=4,currentEnvelopeBinding;
    int myFloor=1,hostFloorCounter=1,nextEnemyId,applyingEffectAttributionSlot,applyingHitSlot=-1;
    byte mySlot=3;
    PeerHandle manualPeer=new PeerHandle{id=22};
    class Peer {
        public PeerHandle handle; public int floor,loadedFloor,assignedSlot; public uint originBinding;
        public Guid participantId=Guid.NewGuid(),incarnationId; public float lastRx; public bool recoveryRequired;
        public int spiceStage,superhotFloor;public uint spiceSequence,superhotSequence,cloverSequence;
        public bool hasClover,hasChestFriendship,hasBankBag;public SuperhotSample superhot;
    }
    class SuperhotSample {}
    class AdrenalineRoomState {public HashSet<uint> RemoteAttempts=new HashSet<uint>();}
    Dictionary<int,AdrenalineRoomState> adrenalineRooms=new Dictionary<int,AdrenalineRoomState>();
    OriginBindingTable originBindings=new OriginBindingTable();
    Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
    Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
    void ClearSlotVitalsEquipment(int slot){}
    void RetirePlayerShotPeer(Peer p){}
    void RetireCoinAnnounceWindow(Guid a,Guid b){}
    Peer Connect(int slot) {
        var p=new Peer{assignedSlot=slot,handle=new PeerHandle{id=slot+10},loadedFloor=hostFloorCounter};
        peers.Add(p.handle,p);BindPeerOrigin(p);
        remotePlayers.Add(slot,new Peer{assignedSlot=slot,originBinding=p.originBinding,floor=myFloor});
        return p;
    }
    class EnemyState {public AIActor actor=new AIActor();public int floor;}
    Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
    HealthHaver SpawnZero(){
        ushort id;Check(EntityIdAllocator.TryAllocate(ref nextEnemyId,out id)&&id==0,"allocator reused zero");
        var e=new EnemyState{floor=hostFloorCounter};enemyStates.Add(id,e);return e.actor.healthHaver;
    }
    class Ready {public bool ready=true;public string StageName;public bool AllowGameplayRequest(){return ready;}}
    Ready recoveryReadiness=new Ready();
    long envelopeSessionRejects,envChunkEpochRejectsEver,envBeginEpochRejectsEver,envEndEpochRejectsEver,
        envDeathEpochRejectsEver,envRemoveEpochRejectsEver,envSessionGoopOpRejects,wireSessionRejects,
        envChunkWireRejectsEver,envBeginWireRejectsEver,envEndWireRejectsEver,envelopeFloorRejects,envFloorRejectsChunk,
        envChunkFloorRejectsEver,envBeginFloorRejectsEver,envEndFloorRejectsEver,envFloorGoopOpRejects,
        envSrcMismatch,envSrcMismatchChunk,envChunkToDispatch;
    enum FloorPacketTraceGate {Epoch,Wire,Floor,PoseRoute,Source,Dispatch}
    void TraceFloorTransitionPacket(byte op,FloorPacketTraceGate g){}
    void ViewportGateRejected(string t,string s){}
    void ApplyEnvelopedRemotePose(byte[] p,PeerHandle h,WireEnvelope e){throw new Exception();}
    void DispatchStateCoalescedBatch(byte[] p,PeerHandle h,bool c,int n){throw new Exception();}
    bool CanBorrowEnvelopeInner(byte t){return false;}
    byte[] BorrowEnvelopeInnerBuffer(int n){throw new Exception();}
    void DispatchClientWorldPacket(byte[] p,PeerHandle h){ReceiveBlackHole(p);}
    int relays,replies;byte lastReply;float lastDamage;byte[] relay;
    int pendingNotices;
    void SendWorldPacket(byte[] b,PeerHandle h){
        // A zero-ticket waiting notice confirms receipt, not damage or completion.
        if(b[4]==MsgEnemyHitAck&&BitConverter.ToUInt32(b,8)==0){
            if(b[6]==0||b.Length!=28+4*b[6]||BitConverter.ToUInt64(b,12)!=0
                ||BitConverter.ToUInt32(b,20)!=peers[h].originBinding||BitConverter.ToUInt32(b,24)!=hostFloorCounter)
                throw new Exception("invalid pending notice");
            for(int i=0;i<b[6];i++)
                if(!hitHistories[peers[h]].queued.Contains(BitConverter.ToUInt32(b,28+4*i)))
                    throw new Exception("unknown queued ticket");
            pendingNotices++;return;
        }
        replies++;lastReply=b[4];lastDamage=BitConverter.ToSingle(b,12);
    }
    void RelayWrappedPoseForOrigin(byte[] p,ushort f,Peer c){relays++;relay=p;}
    void SendWrappedPoseForOrigin(byte[] p,ushort f,uint b,PeerHandle h){throw new Exception();}
    void BroadcastWorldPacket(byte[] p){throw new Exception();}
    uint wireSenderBinding;
    uint LocalOriginBinding(){return wireSenderBinding;}
    Dictionary<Projectile,int> remoteProjectileIds=new Dictionary<Projectile,int>();
    List<AIActor> playerProjectileTargets=new List<AIActor>();
    List<AIActor> PlayerReplicaRoomTargets(RoomHandler r,List<AIActor> a){return a;}
    bool BeforeEnemyDamage(HealthHaver h,float d,Vector2 v,string n,CoreDamageTypes t,DamageCategory c,
        bool a,PixelCollider p,bool b,byte flags,ref object state){throw new Exception();}
    readonly string[] hitSourceBySlot=new string[MaxPeers+1];
    static bool IsWorldPayload(byte t){return t==WireProtocol.MsgEnemyHitBatch||t==WireProtocol.MsgEnemyHitBatchAck;}
    class FreezeHitAction {}
    string[] ReadDevolverTargets(byte[] p){return null;}
    FreezeHitAction[] ReadFreezeHitActions(byte[] p){return null;}
    void ConvertRemoteCorpse(HealthHaver h,float b,Vector2 d){throw new Exception();}
    void ApplyRemoteDevolver(AIActor a,string[] t,int s){}
    void ApplyRemoteFreezeHits(AIActor a,FreezeHitAction[] f,int s){}
    void ClearPendingEnemyHits(){}
    System.Diagnostics.Stopwatch profileClock=System.Diagnostics.Stopwatch.StartNew();
    static double ProfileSeconds(long t){return t/(double)System.Diagnostics.Stopwatch.Frequency;}
    void ProfileCombatHit(double a,double b){}
    void PerfBusinessApplied(float t,string s){}
    void PerfDeferredWork(double t,string s){}

    static int checks;
    const int N=8192;
    static void Check(bool ok,string what){checks++;if(!ok)throw new Exception("FAIL "+what);}
    static void Measure(string label,Action<int> run){
        for(int i=0;i<256;i++)run(i);
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=256;i<N+256;i++)run(i);
        long delta=GC.GetAllocatedBytesForCurrentThread()-start;
        Console.WriteLine("{0} iterations={1} allocatedBytes={2}",label,N,delta);
        Check(delta==0,label);
    }
    byte[] Wrap(byte[] p,uint binding){
        wireSenderBinding=binding;
        var wrapped=new byte[WireProtocol.EnvelopeSize+p.Length];
        if(!TryWrapWorldPacketInto(p,wrapped))throw new Exception("world wrap failed");
        return wrapped;
    }
    void Receive(byte[] data,PeerHandle source){
        WireEnvelope e;string error;
        if(!EnvelopeCodec.TryRead(data,data.Length,out e,out error))throw new Exception(error);
        int at=e.InnerOffset,n=e.InnerLength;byte op=data[at+4];
        byte[] owned=null;
        if(op==MsgEnemyHit){if(!IsCompleteLowEnemyHit(data,at,n))return;}
        else if(op==WireProtocol.MsgEnemyHitBatch){owned=PacketInput.CopyOwned(data,at,n);if(!CombatPacketRules.ValidateEnemyHitBatchPacket(owned))return;}
        else if(!B.ValidRange(data,at,n,ProtocolRevision))throw new Exception("unexpected shape");
        DispatchWorldEnvelope(data,source,e,owned,0);
    }
    static byte[] Hole(uint id,uint seq,bool end=false){
        return B.Encode(new B.Frame{Slot=1,Instance=id,Sequence=seq,Ended=end,CoreActive=true,
            Radius=2,RadiusSquared=4,Gravity=5},ProtocolRevision);
    }
    void Holes(bool client){
        Instance=this;IsClient=client;hosting=!client;InstallBlackHoleAuthorityHooks(new Harmony());
        var c=Connect(1);var pose=remotePlayers[1];var source=client?manualPeer:c.handle;
        Check(c!=pose && c.floor==0 && c.loadedFloor==1 && pose.floor==1 && pose.loadedFloor==0,"split owners");
        Check(PlayerShotPeer(1)==(client?pose:c),"role lookup");
        if(client)hostFloorCounter=7;else myFloor=7;
        var bodies=PhysicsEngine.Instance.AllRigidbodies;
        bodies.Add(new GameObject().AddComponent<SpeculativeRigidbody>());
        var start=Hole(10,1);var end=Hole(10,2,true);
        Receive(Wrap(start,c.originBinding+1),source);
        Check(blackHoleActive.Count==0&&relays==0,"foreign binding");
        if(client)pose.floor=2;else c.loadedFloor=0;
        Receive(Wrap(start,c.originBinding),source);
        Check(blackHoleActive.Count==0&&relays==0,"wrong floor state");
        var earlyEnd=Hole(9,2,true);
        Receive(Wrap(earlyEnd,c.originBinding),source);
        Check(blackHoleActive.Count==0&&relays==(client?0:1),"wrong floor early end");
        pose.floor=c.loadedFloor=1;
        Receive(Wrap(start,c.originBinding),source);
        TickBlackHolePresentation();
        int before=BlackHoleDoer.calls;TickBlackHoleAuthority();
        Check(blackHoleActive.Count==1&&blackHoleNativeFields.Count==1&&BlackHoleDoer.calls==before+1&&
            Pixelator.Instance.passes==1&&relays==(client?0:2),"ready live field");
        var field=blackHoleActive[0].NativeField;
        Receive(Wrap(end,c.originBinding),source);
        Check(blackHoleActive.Count==0&&!field.gameObject.activeSelf&&Pixelator.Instance.passes==0&&
            relays==(client?0:3)&&(client||relay[4]==MsgBlackHoleEnd),"end retires and relays");
        var p=Hole(11,1);Receive(Wrap(p,c.originBinding),source);
        before=BlackHoleDoer.calls;
        Measure(client?"black-hole client pose":"black-hole host uplink",delegate(int i){
            ProjectileWire.WriteUInt32(p,12,(uint)(i+2));
            if(client)ReceiveBlackHole(p);else HandleClientWorldPacket(p,c.handle);
            TickBlackHolePresentation();TickBlackHoleAuthority();
        });
        Check(blackHoleActive.Count==1&&blackHoleActive[0].Sequence==N+257&&
            BlackHoleDoer.calls==before+N+256&&relays==(client?0:4+N+256),"every warm state applied");
        before=BlackHoleDoer.calls;
        if(client){pose.floor=2;pose.loadedFloor=1;}else{c.loadedFloor=2;c.floor=1;}
        TickBlackHoleAuthority();TickBlackHolePresentation();
        Check(before==BlackHoleDoer.calls&&blackHoleActive.Count==0&&blackHoleNativeFields.Count==0&&
            Pixelator.Instance.passes==0,"wrong floor skips physics and retires");
        bodies.Clear();
    }
    static byte[] Hit(byte slot,uint seq){
        var p=new byte[32];WriteCombatUInt32(p,0,Magic);p[4]=MsgEnemyHit;p[5]=slot;
        WriteCombatUInt16(p,10,ushort.MaxValue);WriteCombatUInt32(p,12,seq);WriteCombatSingle(p,16,3);
        return p;
    }
    static byte[] Batch(byte slot,uint seq){
        var p=new byte[74];WriteCombatUInt32(p,0,Magic);
        p[4]=WireProtocol.MsgEnemyHitBatch;p[5]=slot;p[6]=2;p[7]=ProtocolRevision;
        for(int i=0;i<2;i++){p[8+33*i]=32;Buffer.BlockCopy(Hit(slot,seq+(uint)i),0,p,9+33*i,32);}
        return p;
    }
    void Rebind(){
        var c=Connect(1);var hp=SpawnZero();var one=Hit(1,11);var many=Batch(1,12);
        uint old=c.originBinding;
        var delayed=Wrap(one,old);var delayedBatch=Wrap(many,old);
        ReleasePeerOrigin(c);c.lastRx=7;
        Receive(Wrap(one,0),c.handle);Receive(Wrap(many,0),c.handle);
        Check(c.lastRx==7&&hitHistories.Count==0&&replies==0,"unbound zero cannot match zero");
        uint live=BindPeerOrigin(c);Check(live!=0&&live!=old,"same peer rebound");
        Receive(delayed,c.handle);Receive(delayedBatch,c.handle);
        Check(c.lastRx==7&&hitHistories.Count==0&&hp.calls==0&&replies==0,"old binding denied before history");
        Receive(Wrap(one,0),c.handle);Receive(Wrap(many,0),c.handle);
        var wrongOne=Hit(2,11);var wrongMany=Batch(2,12);
        Receive(Wrap(wrongOne,live),c.handle);Receive(Wrap(wrongMany,live),c.handle);
        var mixed=Batch(1,12);mixed[42+5]=2;Receive(Wrap(mixed,live),c.handle);
        Check(c.lastRx==7&&hitHistories.Count==0&&hostHitRequestsReceived==0&&replies==0,"slot and inner slot");
        c.recoveryRequired=true;Receive(Wrap(one,live),c.handle);c.recoveryRequired=false;
        recoveryReadiness.ready=false;Receive(Wrap(many,live),c.handle);recoveryReadiness.ready=true;
        Check(hitHistories.Count==0&&hp.calls==0,"existing recovery gates");
        c.lastRx=8;Receive(Wrap(one,live),c.handle);
        Check(c.lastRx==0&&hp.hp==97&&lastReply==MsgEnemyHitAck&&lastDamage==3,"same sequence live single");
        c.lastRx=8;Receive(Wrap(many,live),c.handle);
        var history=hitHistories[c];
        Check(c.lastRx==0&&hp.hp==91&&lastReply==WireProtocol.MsgEnemyHitBatchAck&&replies==2&&
            history.highest==13&&history.acknowledgements.Count==3,"same sequences live batch");
        c.lastRx=7;Receive(delayed,c.handle);Receive(delayedBatch,c.handle);
        Check(c.lastRx==7&&replies==2&&hp.calls==3,"stale cannot read cached ACK");
        hostHitBudget=0;var wait=Batch(1,14);Receive(Wrap(wait,live),c.handle);
        Check(deferredHostHitCount==2&&history.queued.Count==2,"live batch deferred");
        Measure("hit binding, slot, cached and queued retries",delegate(int i){
            c.lastRx=8;worldReplayOrigin.AdmitWorldEnvelope(old);
            HandleClientWorldPacket(one,c.handle);HandleClientWorldPacket(many,c.handle);
            worldReplayOrigin.AdmitWorldEnvelope(live);
            HandleClientWorldPacket(wrongOne,c.handle);HandleClientWorldPacket(wrongMany,c.handle);
            if(c.lastRx!=8)throw new Exception("invalid traffic refreshed liveness");
            HandleClientWorldPacket(one,c.handle);HandleClientWorldPacket(many,c.handle);
            HandleClientWorldPacket(wait,c.handle);
        });
        Check(c.lastRx==0&&replies==2+2*(N+256)&&hp.calls==3&&deferredHostHitCount==2&&
            history.queued.Count==2&&hostHitRequestsReceived==5&&pendingNotices==1+N+256,"dedup and pending silence");
        DrainDeferredHostHits(2);
        Check(history.queued.Count==0&&hp.hp==85&&hp.calls==5&&deferredHostHitCount==0,"live batch drained once");
    }
    void Floors(){
        var a=Connect(1);var b=Connect(2);var first=SpawnZero();
        var oldSingle=Wrap(Hit(1,4),a.originBinding);var oldBatch=Wrap(Batch(2,3),b.originBinding);
        hostHitBudget=0;
        Receive(Wrap(Batch(1,1),a.originBinding),a.handle);
        Receive(Wrap(Batch(2,1),b.originBinding),b.handle);
        var ha=hitHistories[a];var hb=hitHistories[b];
        DrainDeferredHostHits(1);
        Check(first.hp==97&&ha.queued.Count==1&&hb.queued.Count==2&&deferredHostHitCount==3&&
            deferredHostHitCursor==1&&replies==1,"partial drain before floor");
        var ack=ha.acknowledgements[1];
        ClearEnemies();hostFloorCounter++;var next=SpawnZero();a.loadedFloor=b.loadedFloor=hostFloorCounter;
        Check(deferredHostHitCount==0&&deferredHostHitQueues.Count==0&&deferredHostHitCursor==0&&
            ha.queued.Count==0&&hb.queued.Count==0,"reset queue, cursor, both pending histories");
        Check(ha==hitHistories[a]&&hb==hitHistories[b]&&ha.acknowledgements[1]==ack&&
            ha.seen[2]==2&&hb.seen[2]==2&&ha.highest==2&&hb.highest==2,"retain history and ACKs");
        DrainDeferredHostHits(16);
        Check(next.calls==0&&first.calls==1&&appliedHitOrdinal==1&&replies==1,"no old hit on reused zero");
        a.lastRx=b.lastRx=9;Receive(oldSingle,a.handle);Receive(oldBatch,b.handle);
        Check(envelopeFloorRejects==2&&a.lastRx==9&&b.lastRx==9&&deferredHostHitCount==0,"old floor first deliveries");
        Receive(Wrap(Hit(1,2),a.originBinding),a.handle);
        Check(replies==2&&lastDamage==0&&next.calls==0&&deferredHostHitCount==0,"cancelled duplicate no longer pending");
        Receive(Wrap(Hit(1,4),a.originBinding),a.handle);Receive(Wrap(Batch(2,3),b.originBinding),b.handle);
        Check(ha.queued.Count==1&&hb.queued.Count==2&&deferredHostHitCount==3,"new floor IDs work");
        DiscardHostHitQueue(a);
        Check(ha.queued.Count==0&&hb.queued.Count==2&&deferredHostHitCount==2,"disconnect only cancels departing owner");
        DrainDeferredHostHits(10);
        Check(next.hp==94&&hb.queued.Count==0&&appliedHitOrdinal==3,"surviving owner drains");
        var p=Hit(1,5);worldReplayOrigin.AdmitWorldEnvelope(a.originBinding);long bytes=0;
        // Stage genuine new work outside the measured interval. Measure the nonempty
        // cancellation itself, not existing per-request DeferredHostHit allocation.
        for(int i=0;i<N+256;i++){
            WriteCombatUInt32(p,12,(uint)(i+5));HandleClientWorldPacket(p,a.handle);
            if(deferredHostHitCount!=1||ha.queued.Count!=1)throw new Exception("not queued");
            long before=GC.GetAllocatedBytesForCurrentThread();
            ClearDeferredHostHits();
            long delta=GC.GetAllocatedBytesForCurrentThread()-before;
            if(i>=256)bytes+=delta;
            if(deferredHostHitCount!=0||ha.queued.Count!=0)throw new Exception("not cancelled");
        }
        Console.WriteLine("nonempty floor cancellation iterations={0} allocatedBytes={1}",N,bytes);
        Check(bytes==0&&next.hp==94&&ha.highest==N+260,"nonempty cancel");
    }
    public static int Main(){
        try {
            Check(ProtocolRevision==255&&WireProtocol.CompatibilityRevision==415,"protocol");
            new Mod().Holes(false);new Mod().Holes(true);new Mod().Rebind();new Mod().Floors();
            Console.WriteLine("R13A checks={0} failures=0 wire={1} compat={2} nativeUnityExecution=false network=false",checks,ProtocolRevision,WireProtocol.CompatibilityRevision);
            return 0;
        }catch(Exception e){Console.Error.WriteLine("R13A checks={0} failures=1: {1}",checks,e);return 1;}
    }
}}
'@
$code = $fixture.Replace('class Peer {','internal class Peer {').Replace('class SuperhotSample {}','internal class SuperhotSample {}').
    Replace('sessionEpoch=4,currentEnvelopeBinding;', 'sessionEpoch=4;').Replace(',applyingEffectAttributionSlot,applyingHitSlot=-1','').
    Replace('Dictionary<Projectile,int> remoteProjectileIds=new Dictionary<Projectile,int>();','').
    Replace('bool CanBorrowEnvelopeInner(byte t){return false;}','').Replace('byte[] BorrowEnvelopeInnerBuffer(int n){throw new Exception();}','').
    Replace('__PEER__',$peer).Replace('__MEMBERS__',($members -join [Environment]::NewLine))
$code += [Environment]::NewLine + ($files -join [Environment]::NewLine)
$fw = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$scratch = Join-Path $env:TEMP ('.r13a-' + [guid]::NewGuid().ToString('N'))
$cs = Join-Path $scratch 'R13A.cs'
$exe = Join-Path $scratch 'R13A.exe'
$oldTemp,$oldTmp = $env:TEMP,$env:TMP
$null = New-Item -ItemType Directory -Path $scratch
try {
    Plain $scratch
    $env:TEMP = $env:TMP = $scratch
    [IO.File]::WriteAllText($cs,$code)
    & "$fw/csc.exe" /nologo /noconfig /target:exe /langversion:5 /optimize+ /codepage:65001 /nowarn:0649,0414,0169,0162 "/r:$fw/System.dll" "/r:$fw/System.Core.dll" "/out:$exe" $cs
    if ($LASTEXITCODE) { throw "Framework C# 5 compile failed ($LASTEXITCODE)" }
    Plain $exe
    & $exe
    if ($LASTEXITCODE) { throw "R13A offline regression failed ($LASTEXITCODE)" }
} finally {
    $env:TEMP,$env:TMP = $oldTemp,$oldTmp
    Plain $scratch
    foreach ($path in $cs,$exe) {
        if (Test-Path -LiteralPath $path) { Plain $path; [IO.File]::Delete($path) }
    }
    [IO.Directory]::Delete($scratch,$false)
}
