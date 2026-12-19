#requires -Version 7.0
# Exercise production decision helpers with lightweight Unity stand-ins.
# Source contracts additionally pin callers that cannot be entered without a game.
$ErrorActionPreference = 'Stop'
$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
$sourceFiles = @(Get-EtgmSourceFile $src)
function Source([string]$unit) {
    $hits = $sourceFiles.Where({ $_.Name -ceq "EtgMultiplayer$unit.cs" })
    if ($hits.Count -ne 1) { throw "Expected one source for $unit, found $($hits.Count)" }
    [IO.File]::ReadAllText($hits[0].FullName)
}
# Resolve exact owners and direct members, including the port's one-line forwarders.
function OwnerSlice([string]$text,[string]$owner,[string[]]$names,[switch]$AsType) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $ns = @($tree.Members | Where-Object { $_.Name.ToString() -ceq 'EtgMultiplayer' })
    if ($ns.Count -ne 1) { throw "Expected one EtgMultiplayer namespace for $owner" }
    $type = $ns[0]
    foreach ($part in $owner.Split('.')) {
        $found = @($type.Members | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $part
        })
        if ($found.Count -ne 1) { throw "Expected one production owner: $owner" }
        $type = $found[0]
    }
    $keep = [Activator]::CreateInstance($type.Members.GetType())
    foreach ($name in $names) {
        $found = @($type.Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                $AsType -and $name -cin $_.Declaration.Variables.Identifier.ValueText
            } elseif ($AsType -or $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) {
                $_.Identifier.ValueText -ceq $name
            }
        })
        if ($found.Count -ne 1) { throw "Expected one production member: $owner.$name" }
        $keep = $keep.Add($found[0])
    }
    if ($AsType) { return $type.WithMembers($keep).ToString() }
    ($keep | ForEach-Object ToString) -join [Environment]::NewLine
}
function Method([string]$text,[string]$name,[string]$owner = 'EtgMultiplayerPlugin') {
    OwnerSlice $text $owner @($name)
}
function Contract([string]$text,[string]$pattern,[string]$reason) {
    if ($text -notmatch $pattern) { throw "Production route missing: $reason" }
}
$root = Source ModReplicaPlayback
$companion = Source Companions
$childAnim = Source EnemyChildAnimation
$childPose = Source EnemyChildPose
$targets = Source PlayerProjectileTargets
$replicaWorld = Source World
$gunPose = Source EnemyGunPose
$coinHost = Source PickupState
$coinModel = Source Currency
$coinClaims = Source CurrencyClaims
$worldView = Source CurrencyWorldView
$currency = $coinModel + $coinClaims + $worldView
$pickups = Source Pedestal
$keyPickup = Source Pickups
$targetScopes = Source BulletClearTargetScopes
$rootApply = Method $root ApplyEnemyBodyFrame ReplicaPlaybackFlow
Contract $rootApply '(?s)clip\.wrapMode\s*==\s*tk2dSpriteAnimationClip\.WrapMode\.LoopSection.*?clip\.loopStart\s*<\s*0\s*\|\|\s*clip\.loopStart\s*>=\s*clip\.frames\.Length' 'root rejects negative/equal/past LoopSection starts'
Contract $companion '\bIsReplicaLoopSectionStartValid\(' 'companion validates LoopSection'
if ([regex]::Matches($childAnim, '\bShouldCorrectShortChildLoop\(').Count -lt 2) {
    throw 'Production route missing: companion child-animation caller using short-loop policy'
}
$dynamite = Method $childPose ApplyEnemyChildPose EnemyChildPosePlayback
Contract $dynamite '(?s)EnemyChildPoseWire\.FlagEnabled.*?PrepareEnemyChildReplicaAnimator\(.*?animator\.enabled\s*=\s*\w+\s*;' 'disable unsafe Dynamite playback before enable'
$eyes = Method $childAnim ApplyEnemyChildAnimation EnemyChildAnimation
Contract $eyes '(?s)PrepareEnemyChildReplicaAnimator\(.*?SetActive\(' 'disable unsafe eyes playback before activation'
Contract $dynamite 'bool resuming\s*=\s*EnemyChildAnimation\.ShouldResumeShortChildLoop\(' 'Dynamite uses the shared correction owner'
foreach ($route in $dynamite.Replace('EnemyChildAnimation.',''),$eyes) {
    Contract $route '(?s)bool resuming\s*=\s*ShouldResumeShortChildLoop\(.*?waking\s*\|\|\s*resuming.*?AlignShortChildLoopFrame\(.*?ShouldResumeShortChildLoop\(.*?animator\.Resume\(' 'resume local short loop at host phase without waiting for cooldown'
}
Contract $dynamite 'ShouldCorrectShortChildLoop\(' 'Dynamite uses short-loop correction'
$combatQuery = Method $replicaWorld PlayerReplicaRoomTargets
if ($combatQuery -match 'clientReplicaHasActiveEnemiesDepth|PlayerReplicaRoomPresence') { throw 'Combat query depends on presence mode' }
Contract (Method $replicaWorld PlayerReplicaRoomPresence) '\bfalse\b' 'explicit presence query keeps permissive lookup'
Contract (Method $targetScopes ClientScopedHasActiveEnemiesPrefix) 'PlayerReplicaRoomPresence\(' 'HasActiveEnemies alone selects presence semantics'
$consumerTargets = Method $targets PlayerProjectileRoomTargetsForConsumer
Contract $consumerTargets '(?s)PlayerReplicaRoomTargets\(.*?consumer\s*==\s*PlayerTargetConsumer\.Generic.*?CanTigerUseReplicaTarget\(actor\).*?CanCerebralBoreUseReplicaTarget\(actor\)' 'special filtering is confined to Tiger and Bore'
Contract (Method $targets TigerRoomTargets) 'PlayerTargetConsumer\.Tiger' 'Tiger uses specialized room query'
Contract (Method $targets CerebralBoreRoomTargets) 'PlayerTargetConsumer\.CerebralBore' 'Bore uses specialized room query'
Contract $currency 'CoinPickupEventName\(\s*display\.PickupObjectId\s*\)' 'accepted coin pickup uses display identity'
Contract (Method $pickups PlayPedestalPickupChime) 'Play_OBJ_item_pickup_01' 'pedestal uses native item chime event'
Contract (Method $pickups AcquireClientPedestalPickup) '(?s)TryAcquireSharedPickup\(.*?if\s*\(granted\s*&&\s*IsPedestalPickupChimeCandidate\(state\).*?PlayPedestalPickupChime\(' 'client audio follows a successful eligible grant'
Contract (Method $pickups NetworkPedestalInteract) 'entry\.pedestalChimeClaim\s*=\s*new SharedKeyChimeClaim' 'pedestal uses a distinct local token'
$rejectPickup = Method $keyPickup HandlePickupReject
Contract $rejectPickup '(?s)entry\.pendingClaim\s*=\s*false;.*?entry\.chimeClaim\s*=\s*default' 'ordinary key still drops reject token'
if ($rejectPickup -match '\bpedestalChimeClaim\b') { throw 'Rejection erased pedestal retry provenance' }
Contract (Method $keyPickup HandlePickupRemove) '(?s)pedestalVariant.*?pedestalChimeClaim' 'matching pedestal winner preserves independent token'
Contract (Method $keyPickup FinishClientPickupOutcome) '(?s)firstCompletion\s*&&\s*granted\s*&&\s*playGroundKeyChime\s*&&\s*IsCurrentSharedKeyChimeClaim' 'shared key still requires current token and first success'
Contract (Method $coinClaims GrantPersonalCoinReturn CurrencyClaimCoordinator) '(?s)ownerSlot\s*==\s*0.*?Currency\s*\+=\s*amount.*?TryPlayCoinAudio\(\s*Port\.CoinPickupEventName\([^\r\n]*(?:PickupObjectId|pickupObjectId)[^\r\n]*\)' 'host personal return sound follows credit'
Contract (Method $coinClaims HandleCoinPersonalCredit CurrencyClaimCoordinator) '(?s)TryClaimCredit\(.*?TryPlayCoinAudio\(port\.PersonalCoinPickupEventName\(' 'dedup credit owns personal sound on client'
Contract $currency '(?s)if\s*\(\s*flight\.coin\.personalOwnerSlot\s*<\s*0\s*\)\s*\{?\s*TryPlayCoinAudio\(CoinPickupEventName' 'personal collection flight never plays wallet chime'
$code = @(
@'
using System;
using System.Collections.Generic;
'@
    $usings = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($worldView).GetRoot().Usings
    foreach ($alias in 'Port','WorldCoin') {
        $match = @($usings | Where-Object { $_.Alias.Name.Identifier.ValueText -ceq $alias })
        if ($match.Count -ne 1) { throw "Missing or ambiguous WorldCoinPresentation alias: $alias" }
        $match[0].ToString()
    }
@'
class tk2dSpriteAnimator {
    public static bool g_Paused;
    public bool Playing, Paused, playAutomatically=true, enabled;
    public int stops;
    public tk2dSpriteAnimationClip CurrentClip;
    public void Stop(){Playing=false;stops++;}
    public void ForceClearCurrentClip(){CurrentClip=null;}
}
class tk2dSpriteAnimationClip {
    public enum WrapMode { Loop, LoopSection, Once, PingPong, LoopFidget, RandomLoop }
    public WrapMode wrapMode;
    public int loopStart;
    public int[] frames;
}
class AIActor {
    public GameObject gameObject = new GameObject();
    public bool IsGone;
    public Health healthHaver = new Health();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public BehaviorSpeculator behaviorSpeculator = new BehaviorSpeculator();
    public bool UniquePlayerTargetFlag; public object sprite = new object();
}
class GameObject { public bool activeInHierarchy=true; }
class Health { public bool IsDead, IsBoss, IsVulnerable=true; }
class SpeculativeRigidbody { public bool enabled=true, CollideWithOthers=true; public object HitboxPixelCollider=new object(); }
class BehaviorSpeculator { public bool enabled=true; }
class EnemyState {
    public AIActor actor;
    public int floor=7;
    public bool hasSampleSeq=true, hittable=true, clientTerminal, deathObserved, inactive, gone;
}
class PickupState { public byte kind; public int pickupId; }
interface IPlayerInteractable {}
class PickupObject {}
class RoomHandler {
    public readonly List<AIActor> actors = new List<AIActor>();
    public static readonly List<IPlayerInteractable> unassignedInteractableObjects = new List<IPlayerInteractable>();
}
class NetPickup { public bool pendingClaim; public PickupObject pickup; public SharedKeyChimeClaim chimeClaim, pedestalChimeClaim; }
class CurrencyPickup : PickupObject { public int PickupObjectId, currencyValue; public bool IsMetaCurrency; }
static class PickupObjectDatabase {
    public static bool HasInstance=true;
    public static readonly Dictionary<int,CurrencyPickup> entries = new Dictionary<int,CurrencyPickup>();
    public static PickupObject GetById(int id) { CurrencyPickup p; return entries.TryGetValue(id,out p)?p:null; }
}
class FixturePickupMap {
    public readonly Dictionary<ushort,int> local = new Dictionary<ushort,int>();
    public int FromWirePickupId(ushort wire) { int id; return local.TryGetValue(wire,out id) ? id : -1; }
}
class PlayerController { public GameObject gameObject = new GameObject(); }
class GameManager {
    public static readonly GameManager Instance = new GameManager();
    public static bool HasInstance=true;
    public PlayerController PrimaryPlayer;
}
struct SharedKeyChimeClaim { public PlayerController collector; public int scene, floor; public uint epoch, binding; }
class PickupOutcome { public PickupState state; public Guid winner; public byte slot; public SharedKeyChimeClaim chimeClaim; }
static class AkSoundEngine { public static int plays; public static void PostEvent(string e, GameObject go) { if(e=="Play_OBJ_item_pickup_01") plays++; } }
namespace EtgMultiplayer {
sealed class EtgMultiplayerCurrencyState { internal readonly Dictionary<uint,WorldCoin> worldCoins = new Dictionary<uint,WorldCoin>(); }
'@
    OwnerSlice $worldView WorldCoinPresentation @('CoinPickupEventName','PersonalCoinPickupEventName') -AsType
    OwnerSlice $childAnim EnemyChildAnimation @('ShouldCorrectShortChildLoop','PrepareEnemyChildReplicaAnimator','ShouldResumeShortChildLoop') -AsType
@'
public partial class EtgMultiplayerPlugin {
    int myFloor = 7, pickupOutcomeScene = 3;
    uint sessionEpoch=4, localOriginBinding=5;
    byte mySlot=1;
    Guid participantId=Guid.NewGuid();
    bool ClientRecoveryBlocked, CheckpointLocalBlocked, grant;
    readonly HashSet<int> completedPickupGrants = new HashSet<int>();
    readonly Dictionary<int,PickupOutcome> pickupOutcomes = new Dictionary<int,PickupOutcome>();
    readonly EtgMultiplayerCurrencyState currencyState = new EtgMultiplayerCurrencyState();
    readonly FixturePickupMap pickupWireMap = new FixturePickupMap();
    readonly Dictionary<int,NetPickup> netPickupsById = new Dictionary<int,NetPickup>();
    List<AIActor> CopyPlayerReplicaRoomBucket(RoomHandler room,List<AIActor> output,bool requireHittable) {
        output.Clear();
        AppendPlayerReplicaRoomTargets(room.actors,output,requireHittable);
        return output;
    }
    bool TryAcquireSharedPickup(PickupState state, PickupObject pickup, PlayerController player) { return grant; }
    readonly Dictionary<AIActor,EnemyState> states = new Dictionary<AIActor,EnemyState>();
    bool TryGetEnemyStateByActor(AIActor actor,out EnemyState state) {
        return states.TryGetValue(actor,out state);
    }
'@
    Method $root IsReplicaLoopSectionStartValid ReplicaPlaybackFlow
    Method $gunPose ChildAnimationLoopValid
    OwnerSlice $coinModel EtgMultiplayerPlugin.WorldCoin @('floor','pickupObjectId','personalOwnerSlot','amount','revision','isMeta','pickup') -AsType
    OwnerSlice $coinHost EtgMultiplayerPlugin.WorldCoinViewPort @('owner','WorldCoinViewPort','State','LocalFloor','HasPickupDatabase','StockCoin','PickupFromWire') -AsType
    Method $coinHost CoinPickupFromWire
    Method $replicaWorld AppendPlayerReplicaRoomTargets
    Method $replicaWorld PlayerReplicaRoomTargets
    Method $replicaWorld PlayerReplicaRoomPresence
    Method $replicaWorld CanBoomerangTargetReplica
    Method $replicaWorld BoomerangTargetAlive
    Method $targets CanTigerUseReplicaTarget
    Method $targets CanCerebralBoreUseReplicaTarget
    Method $coinHost CoinPickupEventName
    Method $pickups IsPedestalPickupChimeCandidate
    Method $pickups PlayPedestalPickupChime
    Method $pickups AcquireClientPedestalPickup
    Method $keyPickup IsCurrentSharedKeyChimeClaim
    Method $keyPickup HandlePickupReject
    Method $coinHost PersonalCoinPickupEventName
@'
    int count;
    void Check(bool value,string label) {
        if (!value) throw new InvalidOperationException(label);
        count++;
    }
    void Animation() {
        var c = new tk2dSpriteAnimationClip { frames = new int[4], wrapMode = tk2dSpriteAnimationClip.WrapMode.LoopSection };
        foreach (int start in new[] {-2,-1,0,1,3,4,5}) {
            c.loopStart=start;
            Check(IsReplicaLoopSectionStartValid(c)==(start>=0 && start<4),"LoopSection "+start);
        }
        c.wrapMode=tk2dSpriteAnimationClip.WrapMode.Loop;
        Check(IsReplicaLoopSectionStartValid(c),"Loop does not use loopStart");
        foreach (tk2dSpriteAnimationClip.WrapMode mode in Enum.GetValues(typeof(tk2dSpriteAnimationClip.WrapMode))) {
            c.wrapMode=mode;
            for(int length=1;length<=7;length++) {
                c.frames=new int[length];
                bool shortLoop=mode==tk2dSpriteAnimationClip.WrapMode.Loop && length>=2 && length<=5;
                Check(EnemyChildAnimation.ShouldCorrectShortChildLoop(0,0,c,false)==false,"no correction at same phase");
                Check(EnemyChildAnimation.ShouldCorrectShortChildLoop(0,length-1,c,false)==(shortLoop && length>1),"short loop mismatch");
                Check(EnemyChildAnimation.ShouldCorrectShortChildLoop(0,0,c,true)==shortLoop,"short loop wake");
            }
        }
    }
    void ChildState() {
        var good=new tk2dSpriteAnimationClip {frames=new int[3]};
        var bad=new tk2dSpriteAnimationClip {frames=new int[0]};
        var anim=new tk2dSpriteAnimator {Playing=true,CurrentClip=bad};
        Check(!EnemyChildAnimation.PrepareEnemyChildReplicaAnimator(anim,bad) && !anim.Playing && !anim.playAutomatically && anim.stops==1,"bad clip cannot autoplay after enable");
        anim=new tk2dSpriteAnimator {Playing=true,CurrentClip=good};
        Check(!EnemyChildAnimation.PrepareEnemyChildReplicaAnimator(anim,null) && anim.CurrentClip==null && !anim.Playing,"missing sample clears playback so the same valid clip can re-prime");
        anim= new tk2dSpriteAnimator {Playing=true,CurrentClip=bad};
        Check(EnemyChildAnimation.PrepareEnemyChildReplicaAnimator(anim,good) && !anim.Playing && !anim.playAutomatically,"old malformed clip stopped before good next clip");
        anim=new tk2dSpriteAnimator {Playing=true,Paused=true,CurrentClip=good};
        Check(EnemyChildAnimation.ShouldResumeShortChildLoop(anim,good,true),"locally paused short loop resumes");
        Check(!EnemyChildAnimation.ShouldResumeShortChildLoop(anim,good,false),"hidden or disabled short loop remains paused");
        tk2dSpriteAnimator.g_Paused=true;
        Check(!EnemyChildAnimation.ShouldResumeShortChildLoop(anim,good,true),"global pause cannot trigger local resume");
        tk2dSpriteAnimator.g_Paused=false;
        good.frames=new int[6];
        Check(!EnemyChildAnimation.ShouldResumeShortChildLoop(anim,good,true),"long loop does not use short loop resume");
    }
    void SpecializedTargets() {
        var target=new AIActor();
        target.specRigidbody.enabled=false;
        target.specRigidbody.CollideWithOthers=false;
        Check(CanTigerUseReplicaTarget(target) && CanCerebralBoreUseReplicaTarget(target),"usable proxy is not rejected for frozen collision");
        target.specRigidbody=null;
        Check(!CanTigerUseReplicaTarget(target) && !CanCerebralBoreUseReplicaTarget(target),"both native consumers require rigidbody");
        target.specRigidbody=new SpeculativeRigidbody();
        target.healthHaver=null;
        Check(!CanTigerUseReplicaTarget(target) && !CanCerebralBoreUseReplicaTarget(target),"both native consumers require health");
        target.healthHaver=new Health();
        target.specRigidbody.HitboxPixelCollider=null;
        Check(CanTigerUseReplicaTarget(target) && !CanCerebralBoreUseReplicaTarget(target),"only Bore needs hitbox");
        target.specRigidbody.HitboxPixelCollider=new object();
        target.sprite=null;
        Check(CanTigerUseReplicaTarget(target) && !CanCerebralBoreUseReplicaTarget(target),"only Bore needs sprite");
        target.sprite=new object(); target.behaviorSpeculator=null;
        Check(!CanCerebralBoreUseReplicaTarget(target),"Bore needs nonboss behavior");
        target.healthHaver.IsBoss=true;
        Check(CanCerebralBoreUseReplicaTarget(target),"Bore preserves boss that does not use nonboss behavior path");
    }
    void Targets() {
        var valid = new AIActor { healthHaver=null };
        var unknown = new AIActor();
        var unposed = new AIActor();
        var dormant = new AIActor();
        var nonhit = new AIActor();
        var gone = new AIActor();
        var inactive = new AIActor();
        var dead = new AIActor();
        var terminal = new AIActor();
        var observedDeath = new AIActor();
        var stale = new AIActor();
        var wrongInstance = new AIActor();
        var hidden = new AIActor();
        hidden.gameObject.activeInHierarchy=false;
        gone.IsGone=true;
        dead.healthHaver.IsDead=true;
        var bucket=new List<AIActor> { null,unknown,unposed,dormant,nonhit,gone,inactive,dead,terminal,observedDeath,stale,wrongInstance,hidden,valid };
        states[valid]=new EnemyState { actor=valid };
        states[unposed]=new EnemyState { actor=unposed, hasSampleSeq=false };
        states[dormant]=new EnemyState { actor=dormant, inactive=true };
        states[nonhit]=new EnemyState { actor=nonhit, hittable=false };
        states[gone]=new EnemyState { actor=gone };
        states[inactive]=new EnemyState { actor=inactive, gone=true };
        states[dead]=new EnemyState { actor=dead };
        states[terminal]=new EnemyState { actor=terminal, clientTerminal=true };
        states[observedDeath]=new EnemyState { actor=observedDeath, deathObserved=true };
        states[stale]=new EnemyState { actor=stale, floor=6 };
        states[wrongInstance]=new EnemyState { actor=valid };
        states[hidden]=new EnemyState { actor=hidden };
        var result=new List<AIActor>();
        var room=new RoomHandler();room.actors.AddRange(bucket);
        PlayerReplicaRoomPresence(room,result);
        Check(result.Count==bucket.Count-1 && result[0]==unknown,"presence can include unconfirmed actors");
        PlayerReplicaRoomTargets(room,result);
        Check(result.Count==1 && result[0]==valid,"only authoritative hittable actors");
        states[unposed].hasSampleSeq=true;
        states[valid].hittable=false;
        PlayerReplicaRoomTargets(room,result);
        Check(result.Count==1 && result[0]==unposed,"current flags before room cache rescan");
        PlayerReplicaRoomPresence(room,result);
        Check(result.Count==bucket.Count-1 && result[0]==unknown,"room-presence compatibility");
        result.Clear();
        Check(bucket.Count==14 && bucket[13]==valid,"caller cannot mutate cache through result");
    }
    void Pickups() {
        Check(CoinPickupEventName(74)=="Play_OBJ_coin_large_01","gold");
        Check(CoinPickupEventName(70)=="Play_OBJ_coin_medium_01","silver");
        foreach (int id in new[] {-1,0,68,297,99999})
            Check(CoinPickupEventName(id)=="Play_OBJ_coin_small_01","other coin "+id);
        for(byte kind=0;kind<8;kind++)
            Check(IsPedestalPickupChimeCandidate(new PickupState {kind=kind})==(kind==2),"pickup kind "+kind);
    }
    void PedestalRetry() {
        var player=new PlayerController();GameManager.Instance.PrimaryPlayer=player;
        var state=new PickupState { kind=2 };
        var outcome=new PickupOutcome {state=state,slot=mySlot,winner=Guid.NewGuid(),
            chimeClaim=new SharedKeyChimeClaim {collector=player,scene=pickupOutcomeScene,floor=myFloor,epoch=sessionEpoch,binding=localOriginBinding} };
        var entry=new NetPickup {pendingClaim=true,chimeClaim=outcome.chimeClaim,pedestalChimeClaim=outcome.chimeClaim};
        netPickupsById[30]=entry;
        byte[] reject=new byte[12];Buffer.BlockCopy(BitConverter.GetBytes(30),0,reject,8,4);
        HandlePickupReject(reject);
        Check(!entry.pendingClaim && entry.chimeClaim.collector==null && entry.pedestalChimeClaim.collector==player,
            "reject drops ordinary key authorization but preserves independent pedestal retry token");
        outcome.chimeClaim=entry.pedestalChimeClaim;
        pickupOutcomes[30]=outcome;
        grant=false;
        Check(!AcquireClientPedestalPickup(this,state,null,player,30,outcome) && AkSoundEngine.plays==0 && outcome.chimeClaim.collector==player,"unsuccessful grant retains candidate but plays nothing");
        grant=true;
        Check(AcquireClientPedestalPickup(this,state,null,player,30,outcome) && AkSoundEngine.plays==0,"other winner never plays");
        outcome.winner=participantId;
        outcome.chimeClaim.binding--;
        Check(AcquireClientPedestalPickup(this,state,null,player,30,outcome) && AkSoundEngine.plays==0,"old binding never plays");
        outcome.chimeClaim.binding=localOriginBinding;
        Check(AcquireClientPedestalPickup(this,state,null,player,30,outcome) && AkSoundEngine.plays==1 && outcome.chimeClaim.collector==null,"matching winner retries with exactly one sound");
        Check(AcquireClientPedestalPickup(this,state,null,player,30,outcome) && AkSoundEngine.plays==1,"duplicate success cannot reuse consumed token");
    }
    void PersonalCredit() {
        PickupObjectDatabase.entries[68]=new CurrencyPickup {PickupObjectId=68,currencyValue=1};
        PickupObjectDatabase.entries[70]=new CurrencyPickup {PickupObjectId=70,currencyValue=5};
        PickupObjectDatabase.entries[74]=new CurrencyPickup {PickupObjectId=74,currencyValue=50};
        var coin=new WorldCoin {floor=myFloor,personalOwnerSlot=1,pickupObjectId=74,amount=9,revision=3,
            pickup=PickupObjectDatabase.entries[74]};
        currencyState.worldCoins[81]=coin;
        Check(PersonalCoinPickupEventName(81,4,1,9)=="Play_OBJ_coin_large_01","matched live personal #74 uses its identity, not amount");
        Check(PersonalCoinPickupEventName(81,3,1,9)==null && PersonalCoinPickupEventName(81,4,2,9)==null,"stale revision or different owner does not borrow live gold");
        Check(PersonalCoinPickupEventName(99,10,1,50)=="Play_OBJ_coin_large_01","stock fallback medium/large identities are unique");
        Check(PersonalCoinPickupEventName(99,10,1,6)==null,"unknown amount never guesses");
        coin.pickup=null; coin.pickupObjectId=901; pickupWireMap.local[901]=74;
        Check(PersonalCoinPickupEventName(81,4,1,9)=="Play_OBJ_coin_large_01","host port maps the live wire id to the local gold prefab");
        myFloor++;
        Check(PersonalCoinPickupEventName(81,4,1,9)==null,"a different local floor cannot borrow the mapped coin");
    }
    public static int Run() {
        var p=new EtgMultiplayerPlugin();
        p.Animation(); p.ChildState(); p.Targets(); p.SpecializedTargets(); p.Pickups(); p.PedestalRetry(); p.PersonalCredit();
        return p.count;
    }
}
}
'@
) -join [Environment]::NewLine
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"CROSS_CLASS_HARDENING PASS: C#5 assertions=$checks; production route checks passed; native=false"
