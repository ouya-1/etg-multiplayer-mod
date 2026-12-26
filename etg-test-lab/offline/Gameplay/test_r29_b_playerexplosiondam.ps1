#requires -Version 7.0
# Offline C# 5. Compile the actual damage hooks, coroutine scopes, hit queue,
# corpse registry, authority/receipt branches and rollback. No game assemblies.
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
function Plain($path) {
    for ($item = Get-Item -Force -LiteralPath $path; $item; ) {
        if ($item.LinkType -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Linked: $path" }
        if ($item.PSIsContainer) { $item = $item.Parent } else { $item = $item.Directory }
    }
}
Plain $PSCommandPath
function Source($name) {
    $path = Resolve-EtgmSrc $repo "EtgMultiplayer$name.cs"
    Plain $path
    [IO.File]::ReadAllText($path)
}
function Span($s, $left, $right) {
    $i = $s.IndexOf($left, [StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing: $left" }
    $j = $s.IndexOf($right, $i + $left.Length, [StringComparison]::Ordinal)
    if ($j -lt 0) { throw "Missing: $right" }
    $s.Substring($i, $j - $i)
}
function Member($s, $prefix) {
    $m = [regex]::Matches($s, '(?ms)^        '+[regex]::Escape($prefix)+'.*?^        \}\r?$')
    if ($m.Count -ne 1) { throw "Missing or ambiguous member: $prefix" }
    $m[0].Value
}
function Consts($s, $names) {
    [regex]::Matches($s, '(?m)^        (?:public|private|internal) const \w+ (?:'+$names+') = [^;]+;') | ForEach-Object Value
}
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
function TypeNode($file, $name = 'EtgMultiplayerPlugin') {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Source $file))
    $types = @($tree.GetRoot().Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($types.Count -ne 1) { throw "Expected one $name in $file" }
    $types[0]
}
function Parts($type, [string]$names) {
    foreach ($name in $names.Split(' ',[StringSplitOptions]::RemoveEmptyEntries)) {
        $nodes = @($type.Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        })
        if (!$nodes.Count) { throw "Missing $($type.Identifier).$name" }
        $nodes | ForEach-Object ToString
    }
}
$a = Source ActiveEffects
$c = Source Combat
$x = Source PlayerExplosionDamage
$d = Source Devolver
$f = Source FreezeHits
$identity = TypeNode Identity ParticipantIdentityFlow
$access = TypeNode SessionAuthorityAccess
$authority = TypeNode ActiveEffectAuthority ActiveItemAuthorityFlow
$world = TypeNode ActiveEffectWorld ActiveItemWorldFlow
$protocolFlow = TypeNode ActiveEffectProtocol ActiveItemProtocolFlow
$txns = TypeNode ItemSustainedTxns
$active = TypeNode ActiveEffects
$feedback = TypeNode ActiveEffectFeedback
$combat = TypeNode Combat
$protocol = Source Protocol
$iterator = Resolve-EtgmSrc $repo 'EtgMultiplayerScopedNativeIterator.cs'
Plain $iterator
$units = foreach ($leaf in 'ActiveItemWire','FreezeHitWire','EtgMultiplayerActiveEffectRetirementRules',
    'EtgMultiplayerActiveItemResendTraceCore','EtgMultiplayerCombatHitScopeCore','EtgMultiplayerCombatReplicationProgressCore',
    'EtgMultiplayerEffectAttributionState','EtgMultiplayerStatusDamageAttributionScopeCore') {
    $path = Resolve-EtgmSrc $repo "$leaf.cs"
    Plain $path
    $path
}
if (($c + $a) -cmatch '\b(effectCauseSlot|effectCauseUntil|EffectCauseSeconds)\b') { throw 'Shared activation window remains' }
if (!$c.Contains('harmony.Patch(AccessTools.Method(typeof(Exploder), "HandleExplosion"), postfix: wrap);')) {
    throw 'Missing native iterator hook'
}
$code = @(
'using V = EtgMultiplayer.EtgMultiplayerPlugin.AuthorityValues;'
'using Limits = EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemProtocolLimits;'
'using ValidationValues = EtgMultiplayer.EtgMultiplayerPlugin;'
@'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using PeerHandle = System.Int32;
using UnityEngine;
using EtgMultiplayer;
namespace UnityEngine {
    public struct Vector2 {
        public float x,y;
        public Vector2(float x,float y){ this.x=x;this.y=y; }
        public static Vector2 zero;
        public float sqrMagnitude { get {return x*x+y*y;} }
        public float magnitude { get {return (float)Math.Sqrt(sqrMagnitude);} }
        public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2(a.x-b.x,a.y-b.y);}
        public static bool operator ==(Vector2 a,Vector2 b){return (a-b).sqrMagnitude<1e-10f;}
        public static bool operator !=(Vector2 a,Vector2 b){return !(a==b);}
        public override bool Equals(object obj){return obj is Vector2 && x.Equals(((Vector2)obj).x) && y.Equals(((Vector2)obj).y);}
        public override int GetHashCode(){return x.GetHashCode()^(y.GetHashCode()<<2);}
        public static Vector2 operator /(Vector2 a,float b){return new Vector2(a.x/b,a.y/b);}
        public static implicit operator Vector3(Vector2 a){return new Vector3();}
        public int ToIntVector2(){return 0;}
    }
    public struct Vector3 {
        public RoomHandler room;
        public static Vector3 zero;
        public static explicit operator Vector2(Vector3 v){return Vector2.zero;}
        public RoomHandler GetAbsoluteRoom(){return room;}
    }
    public class Transform {public Vector3 position;}
    public class GameObject {
        public Transform transform = new Transform();
        public tk2dBaseSprite sprite;
        public T GetComponent<T>() where T:class {return sprite as T;}
    }
    public class Quaternion {public static Quaternion identity;}
    public static class Object {
        public static GameObject Instantiate(GameObject g, Vector3 p, Quaternion q){throw new Exception("clone");}
        public static void Destroy(GameObject o){throw new Exception("destroy");}
    }
    public static class Time {public static float unscaledTime;public static int frameCount;}
    public static class Mathf {public static float Max(float x,float y){return Math.Max(x,y);}}
}
namespace EtgMultiplayer {
internal static class FreezeResources {
'@
Member (Source FreezeResources) 'internal struct FreezeEffectSource'
@'
    internal static bool TryDescribeFreezeEffect(GameActorFreezeEffect f,out FreezeEffectSource s){
        s=new FreezeEffectSource{pickup=7,kind=6};return true;
    }
}
static class WireProtocol {
'@
Consts $protocol 'Revision|CompatibilityRevision|Magic|MaxInnerPayload|EnvelopeSize|DatagramBudget'
'}'
Span $protocol '    public sealed class OriginBindingTable' '    // Source time'
@'
public class GameManager {
    public static GameManager Instance = new GameManager();
    public static bool HasInstance = true;
    public PlayerController PrimaryPlayer = new PlayerController();
    public GameManager Dungeon {get{return this;}}
    public GameManager data {get{return this;}}
    public RoomHandler GetAbsoluteRoomFromPosition(int at){return PrimaryPlayer.CurrentRoom;}
}
public class RoomHandler {public AIActor GetNearestEnemy(Vector2 v,out float d){d=0;return null;}}
public class tk2dBaseSprite {public Vector2 WorldCenter;}
static class StaticReferenceManager {public static List<GameObject> AllCorpses = new List<GameObject>();}
static class SpawnManager {public static int despawns;public static void Despawn(GameObject g){despawns++;}}
enum CustomSynergyType {CORPSE_EXPLOSHOOT,CRISIS_ROCK}
static class AkSoundEngine {
    public static int calls;
    public static string lastEvent;
    public static GameObject lastTarget;
    public static void PostEvent(string name, GameObject target){
        calls++;
        lastEvent = name;
        lastTarget = target;
    }
}
public class PlayerItem {
    public int PickupObjectId=403,numberOfUses=3,CurrentRoomCooldown;
    public float CurrentTimeCooldown,CurrentDamageCooldown;
    public GameObject gameObject;
    public PlayerController LastOwner;
}
public class CorpseExplodeActiveItem:PlayerItem {
    public ExplosionData CorpseExplosionData=new ExplosionData();public GameObject ShieldForCrisisStoneSynergy;
}
public class TargetedAttackPlayerItem:PlayerItem {public ExplosionData strikeExplosionData=new ExplosionData();}
class TeleporterPrototypeItem:PlayerItem {}
class PickupObjectDatabase {public static PlayerItem GetById(int id){return null;}}
public class PlayerStats {public enum StatType {DamageToBosses} public float GetStatValue(StatType t){return 1f;}}
public class PlayerController:GameActor {
    public RoomHandler CurrentRoom = new RoomHandler();
    public PlayerStats stats = new PlayerStats();
    public List<PlayerItem> activeItems=new List<PlayerItem>();
    public int maxActiveItemsHeld; public Vector2 CenterPosition; public GameObject gameObject;
    internal bool HasActiveBonusSynergy(CustomSynergyType t){return t==CustomSynergyType.CORPSE_EXPLOSHOOT;}
    public void GetEquippedWith(PlayerItem i,bool b){throw new Exception();}
}
public enum CoreDamageTypes {None,Ice}
public enum DamageCategory {Normal}
public class PixelCollider {}
public class GameActorEffect {public string effectIdentifier;}
public class GameActorFreezeEffect:GameActorEffect {public float FreezeAmount=5;}
public class Projectile {public GameActor Owner;}
public class ExplosionData {public bool isFreezeExplosion;}
public class GameActor {
    public int effects;public HealthHaver healthHaver = new HealthHaver();
    public void ApplyEffect(GameActorEffect f,float p,Projectile s){effects++;}
}
public class AIActor:GameActor {public Vector2 CenterPosition;public AIActor specRigidbody;public List<PixelCollider> PixelColliders;}
public class HealthHaver {
    public bool IsDead,IsBoss;public float hp=1000;public int calls;
    public float GetCurrentHealth(){return hp;}
    public void ApplyDamage(float damage,Vector2 dir,string source,CoreDamageTypes type,DamageCategory cat,
            bool ignore,PixelCollider collider,bool caps){
        calls++;object state=null;
        if(EtgMultiplayerPlugin.NetworkDamagePrefix(this,damage,dir,source,type,cat,ignore,collider,caps,ref state)) hp-=damage;
        EtgMultiplayerPlugin.NetworkDamagePostfix(this,state);
    }
}
public class EtgMultiplayerPlugin {
    static EtgMultiplayerPlugin Instance;
    const uint Magic=WireProtocol.Magic; const byte ProtocolRevision=WireProtocol.Revision;
    internal class Peer {public int assignedSlot; public uint originBinding;public Guid incarnationId,participantId;}
    readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
    readonly Dictionary<Guid,Peer> participants=new Dictionary<Guid,Peer>();
    readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
    readonly OriginBindingTable originBindings=new OriginBindingTable();
    Guid wireSessionId=Guid.NewGuid(),participantId=Guid.NewGuid(),localIncarnationId;
    byte mySlot; uint connectionNonce,localOriginBinding=11,sessionEpoch=3;
    bool hosting,IsClient,sessionStarted=true,settlementPending,settlementFinalized,CheckpointLocalBlocked;
    int myFloor=4,hostFloorCounter=4; PeerHandle manualPeer=1;
    bool HasManualPeer {get{return IsClient;}}
    readonly List<int> localAdrenalineAttempts=new List<int>();
    static class WireSessionKey {public static string ShortId(Guid g){return "";}}
    void LogBoth(string s){}
'@
Parts (TypeNode Mod) 'PluginVersion'
'struct ParticipantIdentityPort {'
Parts ($access.Members | Where-Object { $_.Identifier.ValueText -ceq 'ParticipantIdentityPort' }) 'owner ParticipantIdentityPort participantId localIncarnationId wireSessionId connectionNonce localOriginBinding IsClient mySlot originBindings participants remotePlayers LogBoth ClearLocalAttempts'
'} static class ParticipantIdentityFlow {'
Parts $identity 'DeriveGuid EnsureLocalIncarnation RotateLocalIncarnation LocalOriginBinding ParticipantForSlot'
'}'
(Parts $access 'EnsureLocalIncarnation RotateLocalIncarnation LocalOriginBinding ParticipantForSlot') -creplace 'EtgMultiplayer\.ParticipantIdentityFlow','ParticipantIdentityFlow'
# The binding update of a same-session/same-slot assignment; recovery callbacks are no-ops.
@'
    void ResetRatMazeRecoveryBaseline(){} void EnsureBlankRequestNamespace(){} void ClearStatusCrystals(){}
    void Rebind(uint announcedBinding) {
        bool firstSlotAssignment=false,sessionChanged=false,bindingChanged;
'@
Span (Source Session) 'bindingChanged = announcedBinding != 0u' 'ResetRemotePoseState('
'        } }'
(Parts $txns 'TryPeerBySlot') -creplace 'global::EtgMultiplayer\.',''
Span $x '        private const byte EnemyHitNativePlayerExplosion' '        private void InstallPlayerExplosionDamageHooks'
Span $x '        private static PlayerExplosionSource CapturePlayerExplosionSource(' '        public static IEnumerable<CodeInstruction> PlayerExplosionDamageTranspiler'
foreach ($prefix in 'public static void ApplyPlayerExplosionDamage(', 'private bool ShouldHoldPlayerExplosionHit(',
    'private bool HoldPlayerExplosionHit(', 'public static Exception PlayerExplosionMoveNextFinalizer(',
    'public static void ApplyPlayerExplosionFreeze(') { Member $x $prefix }
'internal static class EnemyHitBatchAckWire {'
$cap = [regex]::Match((Source EnemyHitBatchAckWire),'(?m)^        internal const int MaxRecords = [^;]+;')
if (!$cap.Success) {throw 'Missing wire record capacity'}
$cap.Value
'}'
Span $c '        private const int HitCapacity =' '        // Allowance for this frame'
Consts $c 'EnemyHitCorpse|EnemyHitGlitter|MsgEnemyHit'
Consts $f 'EnemyHitFreeze'
Consts $d 'EnemyHitDevolver'
Member $d 'private sealed class DevolverHit'
Member $d 'private void FinishHeldHits('
Member $f 'private sealed class FreezeHitAction'
Member $f 'private static byte[] BuildFreezeHitPacket('
'internal sealed class KillSynergyCollision { [ThreadStatic] internal static KillSynergyCollision current; internal int enemy; internal HitTicket hit; internal bool beam; }'
Member (Source StatusMorphKillSynergies) 'private static void NoteKillSynergyHitPublished('
Member (Source World) 'private bool IsWorldSessionEnvelopeReady('
foreach ($prefix in 'private static bool IsFinite(', 'private bool ActiveHit(', 'private static uint EncodeEnemyHitEffects(',
    'private void QueueEnemyHit(', 'private sealed class DamageObservation', 'private sealed class NativeCombatOwner',
    'private NativeCombatOwner CaptureNativeCombatOwner(', 'private int? NativeCombatOwnerSlot(',
    'public static bool NetworkDamagePrefix(', 'public static void NetworkDamagePostfix(',
    'private void AfterEnemyDamage(', 'private bool BeforeEnemyDamage(') {
    Member $c $prefix
}
Span $c '        private int hostAttributionSlot' '        // R11（计划 14.3.1）'
'    static class DelayedCombatOwnerPatch { public static void Create(ref IEnumerator it){ Wrap(ref it); }'
Parts ($combat.Members | Where-Object { $_.Identifier.ValueText -ceq 'DelayedCombatOwnerPatch' }) 'Wrap'
'}'
Parts $combat 'combatHitScope applyingHitSlot combatProgress RemoteHitDamage remoteHitDamage'
Parts $combat 'effectAttributionState applyingEffectAttributionSlot BeginEffectAttributionScope EndEffectAttributionScope'
Parts (TypeNode HealthEffects) 'statusDamageScope'
(TypeNode FreezeHits FreezeHitAttributionSlotCore).ToString()
Parts (TypeNode FreezeHits) 'freezeHitAttribution'
'class CombatState {'
Parts ($combat.Members | Where-Object { $_.Identifier.ValueText -ceq 'CombatState' }) 'preHitHealth landingRemoteHit effectAttributedDamageEvents worldUnknownDamageEvents'
'} readonly CombatState combatState = new CombatState();'
@'
    [ThreadStatic] static NativeCombatOwner nativeCombatOwner;
    const byte EnemyHitNativePlayerSword=128,EnemyHitInstantSingle=8,EnemyHitNativePlayerRoll=12,
        EnemyHitNativePlayerFrozenRoll=16,EnemyHitWolf=20,EnemyHitNativeBlueGuon=24;
    const int MaxPeers=3; const string MineCartCrushSource="Minecart";
    int environment=-1;
    DamageObservation spareDamageObservation;
    int sentHits,freezeHits; long enemyHitsReported,pendingEnemyHitsDroppedNoSession;
    uint lastOrigin;byte lastSlot;
    bool verboseLogs;
    readonly Dictionary<uint,PendingEnemyHit> pendingEnemyHits=new Dictionary<uint,PendingEnemyHit>(HitCapacity);
    class PlayerDamageObservation {}
    bool statsRetiredDirty;
    class PlayerRunStats {public int slot,revision;public double damageDealt;public bool retired;public Guid participantId;}
    readonly PlayerRunStats[] stats={new PlayerRunStats(),new PlayerRunStats(),new PlayerRunStats()};
    PlayerRunStats GetRunStats(int slot){
        stats[slot].slot=slot;
        stats[slot].participantId=ParticipantForSlot(slot);
        return stats[slot];
    }
    PlayerRunStats FindRecordedParticipant(Guid id){
        if(id!=Guid.Empty)foreach(var record in stats)if(record.participantId==id)return record;
        return null;
    }
    void BroadcastEnemyDamage(DamageObservation observation,float applied,bool dead){}
    void RecordRoomHit(HealthHaver h,float d,PlayerRunStats s){}
    void NoteEnemyDeathCredit(HealthHaver h,DamageObservation o){}
    void AfterPlayerDamage(HealthHaver h,PlayerDamageObservation o){}
    bool BeforePlayerDamage(HealthHaver h,ref object o){return false;}
    static bool ShadowPlayerSuppressesDamage(HealthHaver h,string s){return false;}
    bool ShouldSuppressTrapDamageForRescue(HealthHaver h,string s,DamageCategory d){return false;}
    bool IsGhostDamage(HealthHaver h,string s){return false;}
    bool LocalCartCrushDamage(HealthHaver h){return false;}
    int SessionPlayerCount(){return 3;}
    int EnvironmentAttributionSlot(){return environment;}
    class EnemyState {public AIActor actor=new AIActor(); public int floor=4;}
    readonly EnemyState target=new EnemyState();
    bool TryFindEnemy(HealthHaver health,out int id,out EnemyState enemy){
        id=5;enemy=target;return health==target.actor.healthHaver;
    }
    HealthHaver devolvingHealth;
    internal class PunchoutGunController{}
    PunchoutGunController punchoutDamageController;
    static class CorpseHit {public static bool Matches(HealthHaver h){return false;}}
    static class GlitterProjectileHit {public static bool Matches(HealthHaver h){return false;}}
    bool ShouldHoldWolfHit(int kind){return false;}
    bool ShouldHoldDevolverHit(int kind){return false;}
    bool HoldWolfHit(int id,byte[] packet,HitTicket ticket){return false;}
    bool HoldDevolverHit(int id,byte[] packet,HitTicket ticket){return false;}
    class PickupMap {public int ToWirePickupId(int id){return id;}}
    readonly PickupMap pickupWireMap=new PickupMap();
    static class ProjectileWire {
        public static void WriteUInt16(byte[] p,int i,ushort n){WriteCombatUInt16(p,i,n);}
        public static void WriteSingle(byte[] p,int i,float v){WriteCombatSingle(p,i,v);}
    }
    // Transport ends at publication. Preserve the inner payload for inspection.
    bool HitBatchEnabled(){return false;}
    bool TryWrapWorldPacketInto(byte[] src,byte[] dst){Array.Copy(src,dst,src.Length);return true;}
    byte[] WrapWorldPacket(byte[] src){return src;}
    void DispatchInitialHit(HitTicket t,bool batch){
        PendingEnemyHit h;
        if(!IsCurrentHit(t,out h)||!ActiveHit(h)||h.held||h.packet[5]!=mySlot||h.packet[6]!=EnemyHitNativePlayerExplosion)
            throw new Exception("bad publication");
        lastSlot=h.slot;lastOrigin=h.origin;sentHits++;
        if(h.packet.Length==52 && h.packet[32]==1)freezeHits++;
        RetireIfCurrent(t);
    }
'@
# The actual request, answer cache and cooldown protocol. Keep the strike and corpse
# branches and omit unrelated game item families from the offline projection.
Consts $a 'MsgActiveItemUse|MsgActiveItemUsed|ActiveProfile\w+|ActiveItem\w+|MsgCorpseBlastFx|CorpseBlast\w+'
Parts $active 'ActiveEffectWord'
Consts (Source ActiveShield) 'ActiveItemRequestFlagsShieldEnded'
Consts (Source FriendshipCookie) 'ActiveProfileRevive'
Consts (Source TeleporterPrototype) 'TeleporterNextFloor|TeleporterSewer|TeleporterCathedral|TeleporterFlash'
'internal class TeleporterUse { public PlayerItem Item; }'
'internal class EtgMultiplayerActiveEffectsState {'
$state = TypeNode ActiveEffectsState EtgMultiplayerActiveEffectsState
Parts $state 'activeUseLedger activeItemResendTrace activeItemUseAccepted activeItemUseExecuted activeItemUseReplays activeItemUseUnknown activeItemUseDeferred activeItemUseConflicts activeItemUseDeferredAnswers activeItemAnswerReacks activeItemStrikeAccepted'
Parts $state 'activeItemCorpseBlastAccepted corpseBlastScratch corpseBlastPoints corpseBlastFlags corpseBlastDirections corpseBlastSynergyBullets corpseBlastSynergyShieldMissing corpseBlastFxSent'
Parts $state 'activeItemUseLast activeItemUseLastReject activeItemUseLastUnknown activeItemUseOrdinal activeItemRestoredOrdinal lastActiveItemRequestByProfile activeItemWatermarks activeItemRetiredBits MarkActiveItemRetired IsActiveItemRetired'
Parts $state 'activeItemAnswers activeItemAnswerOrder activeItemAnswerIncarnation activeItemAckPackets activeItemAckOrder activeItemAnswerGeneration activeItemNextAllowed activeItemPending activeItemUseInFlightBatch'
'} readonly EtgMultiplayerActiveEffectsState activeEffectsState = new EtgMultiplayerActiveEffectsState();'
'internal class ActiveUseLedgerCore {'
Parts (TypeNode ActiveUseLedgerCore ActiveUseLedgerCore) 'activeItemUseOrdinal activeItemUseInFlightBatch activeItemUseInvalid activeItemStrikeSuppressed lastActiveItemRequestPacket activeItemUseLast UseLast UseOrdinal UseInFlightBatch NextOrdinal BeginBatch EndBatch RecordUse RecordRequest RecordInvalidUse RecordSuppressedStrike'
'}'
Parts (TypeNode ActiveEffectNativeHooks) 'ActiveItemCorpseBlastPrefix ActiveItemUsePostfix RollbackRejectedActiveItem'
Parts $txns 'ActiveItemAnswer AuthorityValues AuthorityPeerView AuthorityPeers AuthorityState AuthorityIsClient AuthorityHosting AuthoritySessionStarted AuthorityVerboseLogs AuthorityLogBoth AuthorityIsFinite AuthorityReadActiveItem AuthorityIsManagedActiveProfile AuthorityBuildActiveItemUsedPacket AuthorityExecuteAuthoritativeActiveProfile AuthorityPendingTeleporterResult'
(Parts $txns 'HandleActiveItemUse ActiveItemRateKey') -creplace 'global::EtgMultiplayer\.',''
(Parts $feedback 'PendingActiveItemRequest PendingActiveUseBatch BuildActiveItemRequest BuildActiveItemUsedPacket HandleActiveItemUsed') -creplace 'global::EtgMultiplayer\.',''
Parts $feedback 'PutActiveItemFields ProtocolSendToHost ProtocolSlot ProtocolHasHost ProtocolRollback ActiveItemProtocolLimits ProtocolDrillEntered ProtocolRestoreEscape ProtocolForgetEscape'
Parts $active 'ActiveWorldHitScope ActiveWorldTeleporters ActiveWorldRevive ActiveWorldSendRequest ActiveWorldWireId ActiveWorldBroadcast ActiveWorldWrite32 ActiveWorldWritePosition ActiveWorldWriteDirection'
'internal static class ActiveWorldValues {'
Parts ($active.Members | Where-Object { $_.Identifier.ValueText -ceq 'ActiveWorldValues' }) 'ActiveItemGiveUpSeconds CorpseBlastFxFlagBullet CorpseBlastFxFlagShield CorpseBlastFxHeader CorpseBlastFxMaxPoints CorpseBlastFxPointSize CorpseBlastRequestShield CorpseBlastRequestShoot MsgCorpseBlastFx'
'}'
(Parts $active 'SubmitActiveProfile AnyCorpseInUserRoom LocalOwnerForActiveItem ExplodeCorpsesInRoom ExecuteAuthoritativeActiveProfile') -creplace 'global::EtgMultiplayer\.ActiveItemWorldFlow','ActiveItemWorldFlow'
'[StructLayout(LayoutKind.Explicit)]'
Member $c 'private struct StatsBytes'
'static class ActiveItemWorldFlow {'
Parts $world 'SubmitActiveProfile AnyCorpseInUserRoom LocalOwnerForActiveItem CollectCorpseBlastTargets ExplodeCorpsesInRoom SendCorpseBlastFx'
'static void FireCorpseSynergyBullet(EtgMultiplayerActiveEffectsState state,CorpseExplodeActiveItem item,Vector2 at,Vector2 dir,PlayerController pc){}'
$execute = Parts $world 'ExecuteAuthoritativeActiveProfile'
Span $execute 'internal static Vector2 ExecuteAuthoritativeActiveProfile(' 'if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileDrill)'
Span $execute 'if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileStrike)' 'if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileGoopCircle)'
$execute.Substring($execute.IndexOf('if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileCorpseBlast)'))
'} static class ActiveItemAuthorityFlow {'
Parts $authority 'TryPeerBySlot ActiveItemRateKey ActiveItemAnswerTable EnsureActiveItemAnswerRoom PruneActiveItemAnswerOrder ActiveProfileHasSharedHalf RememberActiveItemAnswer AnswerActiveItemUse RejectActiveItemUse ReportActiveItemUnknown'
@'
    static void RetireActiveItemAnswersForRebind(EtgMultiplayerPlugin host,int slot,Guid incarnation){host.RetireActiveItemAnswersForRebind(slot,incarnation);}
    static void SendActiveItemAnswerToConsumers(EtgMultiplayerPlugin host,ActiveItemAnswer answer,uint ordinal,bool retry=false,bool only=false){host.SendActiveItemAnswerToConsumers(answer,ordinal,retry,only);}
    static void AnswerActiveItemDeferred(EtgMultiplayerPlugin host,Peer peer,int item,uint ordinal,byte profile,Vector2 point){host.AnswerActiveItemDeferred(peer,item,ordinal,profile,point);}
    static void AnswerActiveItemIndeterminate(EtgMultiplayerPlugin host,Peer peer,int item,uint ordinal,byte profile,Vector2 point){host.AnswerActiveItemIndeterminate(peer,item,ordinal,profile,point);}
'@
$handle = Parts $authority 'HandleActiveItemUse'
Span $handle 'internal static void HandleActiveItemUse(' '            if ((requestFlags & V.ActiveItemRequestFlagsReceipt)'
Span $handle '            Dictionary<uint, ActiveItemAnswer> answers =' '            if (host.AuthorityHandleActiveItemShieldEndRequest'
Span $handle '            ActiveItemAnswer recorded;' '            CheeseWheelLease lease;'
'            Vector2 origin=Vector2.zero,effectPoint=point;'
Span $handle '            long rateKey = ActiveItemRateKey(' '            Func<byte> roomEffect = null;'
'            Func<byte> roomEffect=null;'
Span $handle '            host.AuthorityState.MarkActiveItemRetired(connection.assignedSlot, ordinal);' '            if (profile == V.ActiveProfileEscape)'
'} } static class ActiveItemProtocolFlow {'
Parts $protocolFlow 'EncodeLineAim ResolveLineAim Capture Begin Supersede Settle BuildActiveItemRequest BuildActiveItemUsedPacket ActiveItemAckLookup RememberActiveItemAck SendActiveItemReceipt'
@'
    static int ActiveItemWireId(EtgMultiplayerPlugin host,int id){return host.ActiveItemWireId(id);}
    static PlayerItem ReadActiveItem(EtgMultiplayerPlugin host,int id){return host.ReadActiveItem(id);}
'@
$receive = Parts $protocolFlow 'HandleActiveItemUsed'
Span $receive 'internal static void HandleActiveItemUsed(' '            if (host.ProtocolHandledEnd'
Span $receive '            bool ordinaryRejection =' '            // Shared answers reach other peers'
Span $receive '            bool ackPending = false;' '                // A first answer can also arrive'
'            } if(ackPending && ackOwnerSlot==host.ProtocolSlot) SendActiveItemReceipt(host,ackFrom,1); } }'
@'
    readonly Dictionary<uint,TeleporterUse> teleporterUses=new Dictionary<uint,TeleporterUse>();
    class DrillTransitionContext { public bool LocalEntered; public Vector2 OriginalChestPosition; }
    readonly Dictionary<int,DrillTransitionContext> drillClientRooms=new Dictionary<int,DrillTransitionContext>();
    const byte TeleporterDestinationMask=15,TeleporterRoom=1;
    byte pendingTeleporterResult;
    readonly CorpseExplodeActiveItem template=new CorpseExplodeActiveItem { gameObject = new GameObject() };
    byte[] answer,request,receipt,fx;
    int sends; bool throwFx,revive;
    PlayerItem ReadActiveItem(int item){return item==403?template:null;}
    int ActiveItemWireId(int item){return item;}
    bool IsManagedActiveProfile(PlayerItem item,byte profile){
        return item==template && (profile==ActiveProfileCorpseBlast || profile==ActiveProfileRevive);
    }
    void SendActiveItemRequest(PendingActiveItemRequest p){request=BuildActiveItemRequest(p);}
    void SendActiveItemAnswerToConsumers(ActiveItemAnswer a,uint ordinal,bool retry=false,bool only=false){answer=a.packet;}
    void SendWorldPacket(byte[] bytes,int peer){receipt=bytes;}
    void AnswerActiveItemDeferred(Peer p,int item,uint ord,byte profile,Vector2 point){throw new Exception("unexpected deferred");}
    void AnswerActiveItemIndeterminate(Peer p,int item,uint ord,byte profile,Vector2 point){throw new Exception("missing record");}
    void RetireActiveItemAnswersForRebind(int slot,Guid id){}
    bool ExecuteCookieRevival(Vector2 origin,int slot){return revive;}
    static short QuantiseCorpsePosition(float n){return 0;}
    static short QuantiseCorpseDirection(float n){return 0;}
    void BroadcastWorldPacket(byte[] data){
        if(throwFx)throw new InvalidOperationException("after removal");
        fx=data;sends++;
    }
    static int checks, failures;
    static void Check(bool ok,string label){
        checks++;
        if(!ok){failures++;Console.WriteLine("FAIL "+label);}
    }
    static EtgMultiplayerPlugin Client(byte slot){
        return new EtgMultiplayerPlugin {IsClient=true,mySlot=slot};
    }
    static EtgMultiplayerPlugin Host(){
        var h=new EtgMultiplayerPlugin {hosting=true};
        for(int slot=1;slot<=2;slot++){
            var p=new Peer {assignedSlot=slot,participantId=Guid.NewGuid(),incarnationId=Guid.NewGuid(),originBinding=(uint)(100+slot)};
            h.peers.Add(slot,p);h.participants.Add(p.participantId,p);
        }
        return h;
    }
    // The stub explosion yields first. Each subsequent MoveNext stands for a damage callback.
    sealed class Probe:IEnumerator,IDisposable {
        public int observed=-99,after=-99,disposed=-99;
        public bool wait=true,hit,freeze,fail,rebind;
        public IEnumerator nested;
        public object Current {get{return null;}}
        public void Reset(){throw new NotSupportedException();}
        public void Dispose(){disposed=Instance.NativeCombatOwnerSlot()??-99;}
        public bool MoveNext(){
            if(wait){wait=false;return true;}
            var p=Instance;
            observed=p.NativeCombatOwnerSlot()??-99;
            if(nested!=null)nested.MoveNext();
            after=p.NativeCombatOwnerSlot()??-99;
            if(fail)throw new InvalidOperationException("iterator");
            try {
                if(hit)Damage(p.target.actor.healthHaver);
                if(rebind)p.Rebind(p.localOriginBinding+1);
                if(freeze)ApplyPlayerExplosionFreeze(p.target.actor,ice,1,null);
            } finally {PlayerExplosionMoveNextFinalizer(null);}
            return true;
        }
    }
    static readonly GameActorFreezeEffect ice=new GameActorFreezeEffect();
    static void Damage(HealthHaver h){
        ApplyPlayerExplosionDamage(h,7,Vector2.zero,"EXPLOSION",CoreDamageTypes.None,DamageCategory.Normal,false,null,false);
    }
    static IEnumerator Start(Probe probe,bool fromPlayer){
        if(fromPlayer) pendingPlayerExplosionSource=CapturePlayerExplosionSource(
            new Projectile{Owner=GameManager.Instance.PrimaryPlayer});
        IEnumerator it=probe;
        PlayerExplosionIteratorPostfix(new ExplosionData{isFreezeExplosion=probe.freeze},CoreDamageTypes.None,ref it);
        DelayedCombatOwnerPatch.Create(ref it);
        it.MoveNext();
        return it;
    }
    static class Exploder {
        public static IEnumerator last;
        public static void Explode(Vector3 pos,ExplosionData data,Vector2 dir,Action onBegin=null,bool ignoreQueues=false){
            last=Start(new Probe{hit=true},false);
        }
    }
    IEnumerator Strike(int slot){
        Instance=this;
        bool applied;byte detail=0;
        ExecuteAuthoritativeActiveProfile(slot,444,new TargetedAttackPlayerItem(),ActiveProfileStrike,
            Vector2.zero,Vector2.zero,5,0,null,ref detail,out applied);
        Check(applied && applyingEffectSlot==-1 && combatHitScope.CaptureEffect().Cause=="none","activation scope restored");
        return Exploder.last;
    }
    static void LocalOwnership(){
        for(int mode=0;mode<8;mode++){
            var p=Instance=Client(1);
            var both=Start(new Probe{hit=true,freeze=true},true);
            var plain=Start(new Probe{hit=true},true);
            var only=Start(new Probe{freeze=true},true);
            Guid first=p.localIncarnationId;
            switch(mode){
                case 0:p.Rebind(33);Check(first!=p.localIncarnationId,"real binding rotation");break;
                case 1:p.mySlot=2;break;
                case 2:p.localOriginBinding++;break;
                case 3:p.localIncarnationId=Guid.NewGuid();break;
                case 4:p.sessionEpoch++;break;
                case 5:p.wireSessionId=Guid.NewGuid();break;
                case 6:p.myFloor++;p.target.floor++;break;
                case 7:GameManager.Instance.PrimaryPlayer=new PlayerController();break;
            }
            nativeCombatOwner=p.CaptureNativeCombatOwner(0,true);
            both.MoveNext();plain.MoveNext();only.MoveNext();
            nativeCombatOwner=null;
            Check(p.sentHits==0 && p.combatProgress.HitSequence==0 && p.pendingEnemyHits.Count==0 && p.target.actor.effects==0
                && p.target.actor.healthHaver.calls==0 && activePlayerExplosionSource==null,"stale identity "+mode);
            Start(new Probe{hit=true,freeze=true},true).MoveNext();
            Start(new Probe{freeze=true},true).MoveNext();
            Start(new Probe{hit=true},true).MoveNext();
            Check(p.sentHits==3 && p.freezeHits==2 && p.lastSlot==p.mySlot && p.lastOrigin==p.localOriginBinding,
                "fresh damage/held freeze/freeze-only "+mode);
        }
        var client=Instance=Client(1);
        Start(new Probe{hit=true,freeze=true,rebind=true},true).MoveNext();
        Check(client.sentHits==0 && client.pendingEnemyHits.Count==0,"held ticket retired on rebind before finalizer");
        var local=new HealthHaver();
        Damage(local);ApplyPlayerExplosionFreeze(client.target.actor,ice,1,null);
        Check(local.hp==993 && client.target.actor.effects==1,"unscoped native path");
        var host=Instance=Host();
        Start(new Probe{hit=true,freeze=true},true).MoveNext();
        Check(host.stats[0].damageDealt==7 && host.applyingEffectAttributionSlot==-1 && host.freezeHitAttribution.Current==-1,
            "host local path preserved");
    }
    static void Attribution(){
        var h=Instance=Host();
        Time.unscaledTime=10;
        var a=h.Strike(1);
        Time.unscaledTime=10.1f;
        var b=h.Strike(2);
        Damage(h.target.actor.healthHaver);
        Check(h.worldUnknownDamage==7,"no recent active-user fallback");
        a.MoveNext();
        Check(h.stats[1].damageDealt==7 && h.stats[2].damageDealt==0,"A after B within 0.6 seconds");
        Time.unscaledTime=20;
        b.MoveNext();a.MoveNext();
        Check(h.stats[1].damageDealt==14 && h.stats[2].damageDealt==7 && h.effectAttributedDamage==21,
            "owners persist across long yields and interleaving");
        var inner=new Probe();h.combatHitScope.BeginEffect(2);
        IEnumerator nested=Start(inner,false);
        var outer=new Probe{nested=nested};h.combatHitScope.BeginEffect(1);
        IEnumerator scoped=Start(outer,false);h.combatHitScope.ResetEffect();
        var previous=nativeCombatOwner=h.CaptureNativeCombatOwner(0,false);
        scoped.MoveNext();
        Check(outer.observed==1 && inner.observed==2 && outer.after==1 && nativeCombatOwner==previous,"nested restoration");
        outer.fail=true;
        bool threw=false;
        try {scoped.MoveNext();}catch(InvalidOperationException){threw=true;}
        Check(threw && nativeCombatOwner==previous,"throw restoration");
        ((IDisposable)scoped).Dispose();
        Check(outer.disposed==1 && nativeCombatOwner==previous,"dispose restoration");
        h.Strike(2).MoveNext();
        Check(h.stats[0].damageDealt==7,"explicit native owner wins");
        nativeCombatOwner=null;
        h.statusDamageScope.EnterStatusDamage(h.ParticipantForSlot(2));a.MoveNext();h.statusDamageScope.RestoreStatusDamage(null);
        Check(h.stats[2].damageDealt==14,"explicit health owner wins");
        h.environment=2;Damage(h.target.actor.healthHaver);
        Check(h.stats[2].damageDealt==21 && h.effectAttributedDamage==28,"separate environment fallback remains");
        for(int mode=0;mode<7;mode++){
            h=Instance=Host();a=h.Strike(1);
            Peer old=h.peers[1];
            switch(mode){
                case 0:old.originBinding++;break;
                case 1:old.incarnationId=Guid.NewGuid();break;
                case 2:old.participantId=Guid.NewGuid();break;
                case 3:h.peers.Remove(1);break;
                case 4:h.sessionEpoch++;break;
                case 5:h.wireSessionId=Guid.NewGuid();break;
                case 6:h.hostFloorCounter++;h.target.floor++;break;
            }
            h.environment=2;h.combatHitScope.BeginEffect(2);
            a.MoveNext();
            Check(h.worldUnknownDamage==7 && h.stats[1].damageDealt==0 && h.stats[2].damageDealt==0
                && nativeCombatOwner==null,"retired delayed owner "+mode);
        }
    }
    static GameObject Corpse(RoomHandler room){
        return new GameObject{sprite=new tk2dBaseSprite(),transform=new Transform{position=new Vector3{room=room}}};
    }
    byte[] Press(){
        Instance=this;
        var player=GameManager.Instance.PrimaryPlayer;
        if(!player.activeItems.Contains(template))player.activeItems.Add(template);
        int sounds = AkSoundEngine.calls;
        Check(!ActiveItemCorpseBlastPrefix(template,player),"submitted from local registry");
        Check(AkSoundEngine.calls == sounds + 1 && AkSoundEngine.lastEvent == "Play_OBJ_dead_again_01"
            && AkSoundEngine.lastTarget == template.gameObject,"corpse blast plays once on the initiating item");
        template.numberOfUses--;template.CurrentDamageCooldown=120;template.CurrentRoomCooldown=3;template.CurrentTimeCooldown=8;
        ActiveItemUsePostfix(template,false);
        return request;
    }
    byte[] Apply(byte[] data){
        Instance=this;answer=null;HandleActiveItemUse(data,data[5]);return answer;
    }
    void Receive(byte[] result){
        Instance=this;HandleActiveItemUsed(result);
    }
    static void Contest(){
        var h=Host();var a=Client(1);var b=Client(2);
        var player=GameManager.Instance.PrimaryPlayer;
        var list=StaticReferenceManager.AllCorpses;list.Clear();
        GameObject other=Corpse(new RoomHandler()),missing=new GameObject();
        list.Add(other);list.Add(Corpse(player.CurrentRoom));list.Add(missing);
        Instance = h;
        int sounds = AkSoundEngine.calls;
        Check(ActiveItemCorpseBlastPrefix(h.template,player) && AkSoundEngine.calls == sounds,
            "host keeps native corpse blast sound");
        byte[] ra=a.Press(),rb=b.Press();
        sounds = AkSoundEngine.calls;
        Check(ra[26]==1 && rb[26]==1 && ra[5]==1 && rb[5]==2 && ra[12]==rb[12],"same ordinal, distinct origins");
        byte[] win=h.Apply(ra);var delayed=Exploder.last;
        Check(win[5]==ActiveItemResultExecuted && win[25]==1 && list.Count==2 && list[0]==other && list[1]==missing
            && h.sends==1 && h.fx[4]==MsgCorpseBlastFx && h.fx[6]==1,"winner consumes one and sends FX");
        byte[] lose=h.Apply(rb);
        Check(lose[5]==ActiveItemResultRejected && lose[6]==ActiveItemReasonProfile && lose[25]==2 && lose[26]==1,
            "loser gets definitive rejection");
        var ledger=h.activeEffectsState;
        Check(ledger.activeItemUseAccepted==1 && ledger.activeItemUseRejected==1 && ledger.activeItemUseExecuted==1
            && ledger.activeItemCorpseBlastAccepted==1 && ledger.activeItemUseUnknown==0 && h.sends==1
            && SpawnManager.despawns==1 && ledger.activeItemNextAllowed.Count==1
            && !ledger.activeItemNextAllowed.ContainsKey(ActiveItemRateKey(2,403,ActiveProfileCorpseBlast)),"no FX/spend/rate debt");
        h.Strike(2);delayed.MoveNext();
        Check(h.stats[1].damageDealt==7 && h.stats[2].damageDealt==0,"corpse attribution beats newer strike");
        b.Receive(win);
        Check(b.activeEffectsState.activeItemPending.Count==1 && b.template.CurrentDamageCooldown==120,"other owner cannot settle");
        a.Receive(win);b.Receive(lose);
        Check(a.template.CurrentDamageCooldown==120 && a.template.numberOfUses==2 && a.receipt[6]==1,
            "winner cooldown stays");
        Check(b.template.CurrentDamageCooldown==0 && b.template.CurrentTimeCooldown==0 && b.template.CurrentRoomCooldown==0
            && b.template.numberOfUses==3 && b.activeEffectsState.activeItemPending.Count==0 && b.receipt[6]==3,"loser cooldown restored");
        Instance=b;
        Check(ActiveItemCorpseBlastPrefix(b.template,player),"local no-target keeps native path");
        Check(AkSoundEngine.calls == sounds,"settlement and empty room do not add a use sound");
        list.Add(Corpse(player.CurrentRoom));
        Check(h.Apply(rb)==lose && list.Count==3 && h.sends==1,"same request replays rejection after new corpse");
        b.template.CurrentDamageCooldown=45;b.Receive(lose);
        Check(b.template.CurrentDamageCooldown==45 && b.activeEffectsState.activeItemAnswerReacks==1,"duplicate cannot refund again");
        Check(AkSoundEngine.calls == sounds,"duplicate result cannot replay the use sound");
        b.template.CurrentDamageCooldown=0;
        byte[] next=b.Press();
        h.throwFx=true;
        var partial=h.Apply(next);
        Check(partial[6]==ActiveItemReasonIndeterminate && ledger.activeItemUseUnknown==1 && list.Count==2
            && h.applyingEffectSlot==-1 && h.Apply(next)==partial,"partial failure unknown, no second execution");
        b.Receive(partial);
        Check(b.template.CurrentDamageCooldown==120 && b.receipt[6]==2,"unknown not refundable");
        h.throwFx=false;Time.unscaledTime+=1;
        list.Add(Corpse(player.CurrentRoom));b.template.CurrentDamageCooldown=0;
        next=b.Press();player.CurrentRoom=null;
        var noRoom=h.Apply(next);
        Check(noRoom[6]==ActiveItemReasonProfile && h.sends==1 && list.Count==3,"missing room cannot send stale FX");
        list.Clear();player.CurrentRoom=new RoomHandler();
        // The shared target reservation still distinguishes a refused and an applied revival.
        var cookie=b.BuildActiveItemRequest(new PendingActiveItemRequest{itemId=403,profile=ActiveProfileRevive,ordinal=10});
        Check(h.Apply(cookie)[6]==ActiveItemReasonProfile,"revival refusal");
        cookie[12]=11;h.revive=true;
        Check(h.Apply(cookie)[5]==ActiveItemResultExecuted,"revival acceptance");
    }
    static void Warm(){
        // Pre-create the resumable objects. Measure actual MoveNext/owner checks,
        // pooled client sends, stale damage+freeze, room filtering, settlement and
        // rollback. Birth, variable-size held payloads, host damage observations,
        // logs and new request/response packets are not zero-allocation paths.
        const int n=8192;
        var c=Instance=Client(1);
        var stale=Start(new Probe{hit=true,freeze=true},true);
        c.Rebind(44);
        var fresh=Start(new Probe{hit=true},true);
        var h=Instance=Host();
        h.combatHitScope.BeginEffect(1);
        var probe=new Probe();var scope=Start(probe,false);
        var invalid=new Probe();h.combatHitScope.BeginEffect(2);var retired=Start(invalid,false);
        h.peers[2].originBinding++;h.combatHitScope.ResetEffect();
        var pc=GameManager.Instance.PrimaryPlayer;
        var item=c.template;pc.activeItems.Add(item);
        var batch=PendingActiveUseBatch.Capture(item);
        StaticReferenceManager.AllCorpses.Add(Corpse(new RoomHandler()));
        for(int pass=0;pass<2;pass++){
            int good=0,before=c.sentHits;
            long start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<n;i++){
                Instance=c;stale.MoveNext();fresh.MoveNext();
                Instance=h;scope.MoveNext();retired.MoveNext();
                int count=h.ExplodeCorpsesInRoom(h.template,Vector2.zero,1,0);
                item.CurrentDamageCooldown=55;batch.remainingPending=1;batch.rolledBack=false;
                if(batch.Settle(true))c.RollbackRejectedActiveItem(batch);
                if(count==0 && item.CurrentDamageCooldown==0 && probe.observed==1 && invalid.observed==-1
                    && nativeCombatOwner==null && activePlayerExplosionSource==null)good++;
            }
            long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
            Check(good==n && c.sentHits-before==n && c.freezeHits==0 && c.pendingEnemyHits.Count==0,"warm paths executed");
            if(pass==1){
                Console.WriteLine("warmIterations="+n+" pooledHits="+(c.sentHits-before)+" allocatedBytes="+bytes);
                Check(bytes==0,"warm allocations");
            }
        }
    }
    static int Main(){
        try{
            Check(ProtocolRevision==255 && new Version(PluginVersion).Minor==WireProtocol.CompatibilityRevision,"wire versions");
            LocalOwnership();Attribution();Contest();Warm();
        }catch(Exception e){failures++;Console.WriteLine(e);}
        Console.WriteLine("R29B checks="+checks+" failures="+failures+" wire="+ProtocolRevision+
            " compat="+WireProtocol.CompatibilityRevision+" nativeUnityExecution=false");
        return failures==0?0:1;
    }
}
}
'@
) -join [Environment]::NewLine

$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$dir = Join-Path ([IO.Path]::GetTempPath()) ('.r29b-'+[guid]::NewGuid().ToString('N'))
$cs = Join-Path $dir 'R29B.cs'
$exe = Join-Path $dir 'R29B.exe'
$oldTemp,$oldTmp = $env:TEMP,$env:TMP
$null = New-Item -ItemType Directory -Path $dir
try {
    Plain $dir
    $env:TEMP=$env:TMP=$dir
    [IO.File]::WriteAllText($cs,$code)
    Plain $cs
    & "$fw\csc.exe" /nologo /noconfig /utf8output /target:exe /langversion:5 /optimize+ /codepage:65001 /nowarn:0649,0414,0169 "/r:$fw\System.dll" "/r:$fw\System.Core.dll" "/out:$exe" $cs $iterator $units
    if ($LASTEXITCODE -ne 0) { throw "Framework C# 5 compilation failed: $LASTEXITCODE" }
    Plain $exe
    & $exe
    if ($LASTEXITCODE -ne 0) {throw "R29B failed: $LASTEXITCODE"}
} finally {
    $env:TEMP,$env:TMP = $oldTemp,$oldTmp
    Plain $dir
    foreach ($path in $exe,$cs) {
        if (Test-Path -LiteralPath $path) { Plain $path; [IO.File]::Delete($path) }
    }
    [IO.Directory]::Delete($dir,$false)
}
