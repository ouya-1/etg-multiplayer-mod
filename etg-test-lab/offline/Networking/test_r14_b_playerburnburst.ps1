#requires -Version 7
# CoreCLR C# 5, offline. Production VFX, wire, envelope, sender gate and selected world routes.
# Harmony, game objects, time and transport endpoint are test doubles. No socket or game process.
$ErrorActionPreference = 'Stop'
$repo = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
function Plain($path) {
    for ($f = Get-Item -Force -LiteralPath $path; $f; ) {
        if ($f.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked path: $path" }
        if ($f.PSIsContainer) { $f = $f.Parent } else { $f = $f.Directory }
    }
}
Plain $PSCommandPath
Plain "$repo/src"
. (Join-Path $repo 'tools/test_input_index.ps1')
$script:fixtureSources=@(Get-EtgmSourceFile "$repo/src")
function FixtureSource([string]$leaf) {
    $hits=@($script:fixtureSources|Where-Object Name -ceq $leaf)
    if($hits.Count -ne 1){throw "Expected one source: $leaf; found $($hits.Count)"}
    $hits[0].FullName
}
function ReadSource($name) {
    $path = FixtureSource "EtgMultiplayer$name.cs"
    Plain $path
    [IO.File]::ReadAllText($path)
}
function Member($source, $signature) {
    $matchesFound = [regex]::Matches($source,'(?ms)^        ' + [regex]::Escape($signature) + '.*?^        \}\r?$')
    if ($matchesFound.Count -ne 1) { throw "Missing or ambiguous: $signature" }
    $matchesFound[0].Value
}
$world = ReadSource World
# Keep the sender/recovery gates through the effects call, and its entire ordered dispatcher.
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($world)
function Route($signature) {
    $method = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and
        ($_.Identifier.ValueText + $_.ParameterList.ToString()) -ceq $signature
    })
    if ($method.Count -ne 1) { throw "Missing or ambiguous: $signature" }
    $method[0]
}
$dispatch = Route 'HandleClientWorldPacket(byte[] packet, PeerHandle source)'
$effects = Route 'TryUpAudioAndEffects(byte[] packet, PeerHandle source, Peer connection)'
$throughEffects = @($dispatch.Body.Statements | Where-Object {
    $_.Condition -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
    $_.Condition.Expression.ToString() -ceq 'TryUpAudioAndEffects'
})
if ($throughEffects.Count -ne 1) { throw 'Missing or duplicate effects dispatch' }
# Use product message constants so earlier branches cannot silently consume either VFX packet.
. (Join-Path $repo 'tools/test_input_index.ps1')
$wires = New-TestInputIndex -SourceFiles @(foreach ($file in 'EtgMultiplayerAuthoredAudioDelivery',
    'EtgMultiplayerCrestOfferingWire','CoopSignalState','EtgMultiplayerAuthoredAudioPlayerImpactWire',
    'EtgMultiplayerConsumablePickupVfxWire','EtgMultiplayerCompatAttachedVfx','EtgMultiplayerCoopPastDuelWire',
    'EtgMultiplayerCompatWorldPointVfx','EtgMultiplayerCompatExploderVfx') { FixtureSource "$file.cs" })
$reset = New-TestInputIndex -SourceFiles @(FixtureSource 'EtgMultiplayerGunSoulResetOwnershipCore.cs')
function ResetMembers($owner,$names) {
    foreach ($n in $names) { (Get-TestMember -Index $reset -TypeName $owner -Kind Method -Name $n).Source }
}
$owner = 'EtgMultiplayer.GunSoulResetOwnershipService'
$members = @(
    'class ResetOwner { internal Reset gunSoulReset;'
    ResetMembers $owner @('CapturePoofResetKey','MatchesPoofResetKey','BufferWorldPacket')
    '} partial class Reset { private object poofKey;'
    ResetMembers ($owner+'+GunSoulResetPlan') @('CapturePoofResetKey','MatchesPoofResetKey')
    '}'
    Member (ReadSource Blanks) 'private Peer FindPeerBySlot('
    Member (ReadSource BigShotgun) 'private Peer PlayerShotPeer('
    Member $world 'private byte[] WrapWithScope('
    Member $world 'private byte[] WrapWorldPacket('
    Member $world 'private SendResult SendWrappedPoseForOrigin('
    Member $world 'private void RelayWrappedPoseForOrigin('
    Member $world 'private bool IsWorldSessionEnvelopeReady('
    Member $world 'private ushort CurrentWorldFloor('
    Member $world 'private bool BroadcastWorldPacket('
    Member $world 'private void SendWorldPacket('
    Member $world 'private SendResult TrySendWorldPacketToPeer('
    Member $world 'private bool TryGetClientWorldSender('
    $world.Substring($dispatch.SpanStart, $throughEffects[0].Span.End - $dispatch.SpanStart) + '}'
    $effects.ToString()
    foreach ($name in 'AuthoredAudioDelivery','CrestOffering','CoopSignal','PlayerImpactAudio','ConsumablePickupVfx',
        'CompatAttachedVfx','CoopPastDuel','CompatWorldPointVfx','CompatExploderVfx') {
        $wire = $name + 'Wire'
        $field = Get-TestMember -Index $wires -Id "F:EtgMultiplayer.$wire.Message"
        "static class $wire { $($field.Source) }"
    }
)
$inputs = @(
    foreach ($name in 'Protocol','Transport','ReliableStream','PacketSlice','DoorLockWire','SharedKeysCore','DifficultyRules',
        'ProjectileWire','PlayerBurnBurst','PlayerBurnBurstWire',
        'EnemyReplicaRecoveryCore','PlayerItemPoof','PlayerItemPoofWire','PlayerDownwellAfterImage','PlayerDownwellAfterImageWire') {
        FixtureSource "EtgMultiplayer$name.cs"
    }
    FixtureSource "PlayerDownwellAfterImageVisual.cs"
    foreach ($name in 'PlayerBurnBurst','PlayerItemPoof','PlayerDownwellAfterImage') {
        switch ($name) {
            PlayerBurnBurst { Join-Path $repo 'etg-test-lab/offline/Networking/restored/PlayerBurnBurstWireTests.cs' }
            PlayerItemPoof { Join-Path $repo 'etg-test-lab/offline/Networking/fixtures/PlayerItemPoofWireTests.cs' }
            PlayerDownwellAfterImage { Join-Path $repo 'etg-test-lab/support/PlayerDownwellAfterImageWireTests.cs' }
        }
    }
)
$inputs = foreach ($path in $inputs) { Plain $path; [IO.Path]::GetFullPath($path) }
$fixture = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using B = EtgMultiplayer.PlayerBurnBurstWire;
using P = EtgMultiplayer.PlayerItemPoofWire;
using D = EtgMultiplayer.PlayerDownwellAfterImageWire;
using Mod = EtgMultiplayer.EtgMultiplayerPlugin;

namespace HarmonyLib {
    public class HarmonyMethod { public HarmonyMethod(Type t, string s){} }
    public class Harmony { public void Patch(MethodInfo m, HarmonyMethod prefix=null, HarmonyMethod postfix=null, HarmonyMethod finalizer=null){} }
    public static class AccessTools {
        public static MethodInfo Method(Type t,string s,Type[] args=null){ return null; }
        public static FieldInfo Field(Type t,string s){ return t.GetField(s,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public); }
    }
}
namespace UnityEngine {
    public class Object {
        public bool dead;
        public static bool operator ==(Object a,Object b){
            if(ReferenceEquals(a,null))return ReferenceEquals(b,null)||b.dead;
            return ReferenceEquals(b,null)?a.dead:ReferenceEquals(a,b);
        }
        public static bool operator !=(Object a,Object b){return !(a==b);}
        public override bool Equals(object x){return ReferenceEquals(this,x);}
        public override int GetHashCode(){return base.GetHashCode();}
        public static void Destroy(Object obj){obj.dead=true;}
    }
    public static class Time { public static float unscaledTime; }
    public struct Vector2 { public float x,y; public Vector2(float a,float b){x=a;y=b;} }
    public struct Vector3 { public float x,y,z; public Vector3(float a,float b,float c){x=a;y=b;z=c;} }
    public struct Color {
        public float r,g,b,a;
        public Color(float x,float y,float z,float w){r=x;g=y;b=z;a=w;}
        public static Color red=new Color(1,0,0,1);
        public static bool operator ==(Color x,Color y){return x.r==y.r&&x.g==y.g&&x.b==y.b&&x.a==y.a;}
        public static bool operator !=(Color x,Color y){return !(x==y);}
        public override bool Equals(object x){return x is Color && this==(Color)x;}
        public override int GetHashCode(){return r.GetHashCode();}
    }
    public struct Quaternion { public static Quaternion Euler(Vector3 v){return new Quaternion();} }
    public class Transform { public Vector3 position,eulerAngles,lossyScale,localScale; public Quaternion rotation; }
    public class GameObject : Object {
        public GameObject(string name=""){}
        public Transform transform=new Transform(); public bool activeInHierarchy=true; public int layer;
        public T GetComponent<T>() where T:class{return null;}
        public T AddComponent<T>() where T:new(){return new T();}
    }
    public class Texture { }
    public class Shader { public string name="Trail"; }
    public class Material : Object {
        public Material(Material other=null){}
        public Shader shader=new Shader(); public Texture mainTexture; public Vector2 mainTextureScale,mainTextureOffset;
        public int renderQueue; public float GetFloat(string s){return 1f;} public Color GetColor(string s){return Color.red;}
        public void SetFloat(string s,float f){} public void SetColor(string s,Color c){} public void CopyPropertiesFromMaterial(Material m){}
    }
    public class Renderer { public Material sharedMaterial=new Material(); public int sortingLayerID,sortingOrder; public bool enabled=true; }
}
public static class BraveTime { public static float ScaledTimeSinceStartup; }
public static class ShaderCache { public static Shader Acquire(string s){return new Shader();} }
public class tk2dBaseSprite {public enum SpriteMaterialOverrideMode{NONE,OVERRIDE_MATERIAL_COMPLEX}}
public class tk2dSpriteCollectionData {
    public tk2dSpriteCollectionData inst {get{return this;}}
    public string spriteCollectionGUID="collection";
    public class Definition {public int materialId;}
    public Definition[] spriteDefinitions={new Definition()}; public Material[] materialInsts={new Material()};
}
public class tk2dSprite : UnityEngine.Object {
    public Renderer renderer=new Renderer(); public GameObject gameObject=new GameObject(); public Transform transform=new Transform();
    public tk2dSpriteCollectionData Collection=new tk2dSpriteCollectionData();
    public bool FlipX,FlipY,IsPerpendicular,ignoresTiltworldDepth; public int spriteId; public Vector3 scale; public Color color;
    public float HeightOffGround; public tk2dBaseSprite.SpriteMaterialOverrideMode OverrideMaterialMode;
    public void SetSprite(tk2dSpriteCollectionData c,int i){Collection=c;spriteId=i;} public void ForceRotationRebuild(){}
}
public class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
public class tk2dSpriteAnimationClip { public tk2dSpriteAnimationFrame[] frames; }
public class tk2dSpriteAnimationFrame { public tk2dSpriteCollectionData spriteCollection; }
public class tk2dSpriteAnimator { public tk2dSpriteAnimation Library; }
public class CharacterAnimationRandomizer { public tk2dSpriteAnimation[] AnimationLibraries; }
public enum PlayableCharacters {Default, CoopCultist}
public static class CharacterSelectController { public static string GetCharacterPathFromIdentity(PlayableCharacters p){return "";} }
public static class BraveResources { public static object Load(string path){throw new Exception("unexpected asset lookup");} }
public class GameActor { }
public class PlayerController : GameActor {
    public List<PassiveItem> passiveItems=new List<PassiveItem>(); public List<PlayerItem> activeItems=new List<PlayerItem>();
    public PlayableCharacters characterIdentity; public tk2dSpriteAnimation AlternateCostumeLibrary;
}
public class PlayerSpaceshipController : PlayerController { public tk2dSpriteAnimation TimefallCorpseLibrary; }
public class GameManager {public static GameManager Instance=new GameManager(); public PlayerController PrimaryPlayer=new PlayerController(); public bool IsLoadingLevel;}
public class PickupObject { public int PickupObjectId; }
public class PassiveItem : PickupObject {}
public class PlayerItem : PickupObject {}
public class BlinkPassiveItem : PassiveItem {public GameObject BlinkpoofVfx=new GameObject();}
public class ConsumableStealthItem : PlayerItem {}
public class MachoBraceItem : PassiveItem {public GameObject DustUpVFX=new GameObject(),BurstVFX=new GameObject();}
public class TeleporterPrototypeItem : PlayerItem {}
public class BankMaskItem : PassiveItem {public tk2dSpriteAnimation OverrideAnimLib;}
public class BulletArmorItem : PassiveItem {public tk2dSpriteAnimation knightLibrary;}
public class RatBootsItem : PassiveItem {public tk2dSpriteAnimation RatAnimationLibrary;}
public static class PickupObjectDatabase {
    public static BlinkPassiveItem blink=new BlinkPassiveItem{PickupObjectId=436}; public static MachoBraceItem macho=new MachoBraceItem();
    public static PickupObject GetById(int id){return id==436?(PickupObject)blink:id==99?macho:null;}
}
public static class SpawnManager {
    public static int calls; public static GameObject last,instance=new GameObject();
    public static GameObject SpawnVFX(GameObject g){calls++;last=g;return instance;}
}
public static class GlobalSparksDoer {
    public enum SparksType {SPARKS_ADDITIVE_DEFAULT}
    public static int calls;
    public static void DoRadialParticleBurst(int n,Vector3 p,Vector3 q,float a,float b,float c,float? size,float? life,Color? color){
        if(n!=12||a!=15f||b!=2.25f||c!=1f||size.HasValue||life.HasValue||color!=Color.red)throw new Exception("radial");
        calls++;
    }
}
public class DownwellBootsItem : PassiveItem {public AfterImageTrailController downwellAfterimage=new AfterImageTrailController();}
public class AfterImageTrailController : UnityEngine.Object {
    class Shadow { public tk2dSprite sprite=new tk2dSprite(); public float timer; }
    LinkedList<Shadow> m_activeShadows=new LinkedList<Shadow>(),m_inactiveShadows=new LinkedList<Shadow>();
    public float shadowLifetime=.5f; public bool spawnShadows=true,isActiveAndEnabled=true;
    public tk2dSprite Show(float remaining){
        object before;Mod.PlayerDownwellAfterImageSpawnPrefix(this,out before);
        Shadow s=m_inactiveShadows.Count==0?new Shadow():m_inactiveShadows.First.Value;
        m_inactiveShadows.Remove(s);s.timer=remaining;s.sprite.renderer.enabled=true;m_activeShadows.AddLast(s);
        Mod.PlayerDownwellAfterImageSpawnPostfix(this,before);return s.sprite;
    }
    public void Timer(float remaining){m_activeShadows.First.Value.timer=remaining;}
    public void Hide(){
        Shadow s=m_activeShadows.First.Value;s.sprite.renderer.enabled=false;m_activeShadows.RemoveFirst();m_inactiveShadows.AddLast(s);
    }
}

namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin {
    const byte ProtocolRevision=WireProtocol.Revision, MsgBlankAck=0x84,MsgEnemyRequest=0x14,MsgPlayerViewport=0x7B,
        MsgActiveItemUse=0x5B,MsgGoopBaselineApplied=0x86;
    const uint A=0x80000013u,Z=0xFFFFFFF3u,Host=71;
    const int N=8192;
    const float PeerTimeout=10,GameplayHeartbeatInterval=1;
    static Mod Instance;
    class Peer { public uint originBinding;public int assignedSlot;public float lastRx;public PeerHandle handle;public bool recoveryRequired; }
    class Map { public int FromWirePickupId(int id){return id;}public int ToWirePickupId(int id){return id;} }
    class Readiness {public string StageName="";public bool ready=true;public bool AllowGameplayRequest(){return ready;} }
    partial class Reset {public bool worldStarted=true; public GunSoulResetWire.Frame frame=new GunSoulResetWire.Frame();public List<byte[]> worldPackets=new List<byte[]>();}
    static class GunSoulResetWire {
        public const byte Message=10,AckMessage=11;
        public class Frame {public byte phase=2;public uint sequence=9;}
    }
    Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
    Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
    uint sessionEpoch=11,currentEnvelopeBinding=A,localBinding=Host; Guid wireSessionId=new Guid("bacca687-5124-4439-b643-456ad7b03761");
    readonly EnemyReplicaRecoveryCore enemyReplicaRecovery=new EnemyReplicaRecoveryCore();
    readonly ResetOwner gunSoulResetOwnership=new ResetOwner();
    int myFloor=7,hostFloorCounter=7;
    Reset gunSoulReset {get{return gunSoulResetOwnership.gunSoulReset;} set{gunSoulResetOwnership.gunSoulReset=value;}} Map pickupWireMap=new Map(); Readiness recoveryReadiness=new Readiness();
    bool IsClient,hosting=true,sessionStarted=true,TransportReady=true,HasManualPeer=true,vitals=true;
    PeerHandle manualPeer=new PeerHandle{id=70}; byte mySlot;
    static tk2dSpriteAnimator PrefabBodyAnimator(GameObject x){return null;}
    bool LocalVitalsReady(){return vitals;} uint LocalOriginBinding(){return localBinding;}
    void LogBoth(string s){} void ViewportGateRejected(string a,string b){} void EnsureWireSession(){}
    bool PeerSendable(PeerHandle p){return true;}
    bool TryCoalesceWorldSend(byte[] b,PeerHandle p){return false;} bool TryCoalesceWorldBroadcast(byte[] b){return false;}
    // Pre-recovery receipts are outside this VFX-only fixture.
    bool TryUpBeforeRecovery(byte[] packet, PeerHandle source, Peer connection){return false;}
    void HandleAuthoredAudioUplink(byte[] packet, Peer connection) {}
    void HandleCrestOfferingPacket(byte[] packet, PeerHandle source) {}
    void HandleCoopSignalUplink(byte[] packet, Peer connection) {}
    void HandlePlayerImpactAudioUplink(byte[] packet, Peer connection) {}
    void HandleConsumablePickupVfxUplink(byte[] packet, Peer connection) {}
    void HandleCompatAttachedVfxUplink(byte[] packet, Peer connection) {}
    void HandleCoopPastDuelUplink(byte[] packet, Peer connection) {}
    void HandleCompatWorldPointVfxUplink(byte[] packet, Peer connection) {}
    void HandleCompatExploderVfxUplink(byte[] packet, Peer connection) {}
    __MEMBERS__
    static int checks;
    static void Check(bool ok,string label){checks++;if(!ok)throw new Exception(label);}
    Peer Add(int slot,uint binding){
        Peer p=new Peer{assignedSlot=slot,originBinding=binding,handle=new PeerHandle{id=slot+10}};
        if(IsClient)remotePlayers[slot]=p;else peers[p.handle]=p;
        return p;
    }
    List<byte[]> sent=new List<byte[]>(); List<int> targets=new List<int>(); bool counting; int relayed;
    void BroadcastPacket(byte[] packet){SendTo(packet,manualPeer);}
    SendResult TrySendTo(byte[] packet,PeerHandle peer){return SendTo(packet,peer);}
    SendResult SendTo(byte[] packet,PeerHandle peer){
        if(counting){
            if(peer.id!=13 || BitConverter.ToUInt32(packet,WireProtocol.OffsetOriginBinding)!=A)
                throw new Exception("hot relay identity");
            relayed++;
        } else {
            sent.Add((byte[])packet.Clone());targets.Add(peer.id);
        }
        return SendResult.Sent;
    }
    byte[] Inner(byte[] packet,uint expected){
        WireEnvelope e;string error;
        Check(EnvelopeCodec.TryRead(packet,packet.Length,out e,out error)&&e.SessionEpoch==sessionEpoch
            &&e.WireSessionId==wireSessionId&&e.Scope==WireProtocol.ScopeFloor&&e.Floor==7&&e.OriginBindingId==expected,"envelope");
        byte[] data=new byte[e.InnerLength];Buffer.BlockCopy(packet,e.InnerOffset,data,0,data.Length);
        currentEnvelopeBinding=e.OriginBindingId;
        return data;
    }
    static byte[] Burst(byte slot,params uint[] ids){
        B.Record[] r=new B.Record[ids.Length];
        for(int i=0;i<ids.Length;i++)r[i].eventId=ids[i];
        return B.Build(slot,r,0,r.Length,ProtocolRevision);
    }
    static byte[] Poof(byte slot,params uint[] ids){
        P.Record[] r=new P.Record[ids.Length];
        for(int i=0;i<ids.Length;i++)r[i]=new P.Record{itemId=436,field="BlinkpoofVfx",eventSeq=ids[i],x=i+1};
        return P.Build(slot,r,0,r.Length,ProtocolRevision);
    }
    void Events(){
        Peer p=Add(2,A);Add(3,90);Add(1,91);
        Mod client=new Mod{hosting=false,IsClient=true,mySlot=3}; Peer owner=client.Add(2,A);
        int burst=GlobalSparksDoer.calls,poof=SpawnManager.calls;
        HandleClientWorldPacket(Burst(2,42),p.handle);
        HandleClientWorldPacket(Burst(2,41,42,41),p.handle);
        Check(playerBurnBurstDisplayState.playerBurnBurstReplayed==2&&playerBurnBurstDisplayState.playerBurnBurstDuplicate==2&&playerBurnBurstQueue.Count==2,"burst host 42/41");
        TickPlayerBurnBurst();
        Check(sent.Count==4&&playerBurnBurstQueue.Count==0,"both bursts to both recipients");
        int seen1=0,seen3=0;
        for(int i=0;i<sent.Count;i++){
            byte[] data=client.Inner(sent[i],A);
            Check(B.Validate(data,255)&&data[6]==2&&BitConverter.ToUInt32(data,8)==(i<2?42u:41u),"burst origin");
            if(targets[i]==11)seen1++;
            if(targets[i]==13){seen3++;client.HandlePlayerBurnBurst(data);client.HandlePlayerBurnBurst(data);}
        }
        Check(seen1==2&&seen3==2&&client.playerBurnBurstDisplayState.playerBurnBurstReplayed==2&&GlobalSparksDoer.calls-burst==4,"burst fanout/replay");
        sent.Clear();targets.Clear();
        HandleClientWorldPacket(Poof(2,42),p.handle);
        HandleClientWorldPacket(Poof(2,41,41,42),p.handle);
        Check(playerItemPoofDisplayState.playerItemPoofReplayed==2&&playerItemPoofDisplayState.playerItemPoofDuplicate==2&&sent.Count==4,"poof host 42/41");
        for(int i=0;i<sent.Count;i++){
            byte[] data=client.Inner(sent[i],A);
            Check(P.Validate(data,255)&&data[6]==2&&(targets[i]==11||targets[i]==13),"poof fanout");
            if(targets[i]==13)client.HandlePlayerItemPoof(data);
        }
        Check(client.playerItemPoofDisplayState.playerItemPoofReplayed==2&&client.playerItemPoofDisplayState.playerItemPoofDuplicate==2&&SpawnManager.calls-poof==4,"poof receive");
        HandleClientWorldPacket(Poof(2,100),p.handle);
        byte[] delayed=sent[sent.Count-1];
        client.playerItemPoofSeen.Remove(2);client.remotePlayers.Remove(2);
        client.HandlePlayerItemPoof(client.Inner(delayed,A));
        Check(!client.playerItemPoofSeen.ContainsKey(2),"no binding during seat gap");
        owner=client.Add(2,Z);p.originBinding=Z;p.lastRx=5;
        client.HandlePlayerItemPoof(client.Inner(delayed,A));
        Check(!client.playerItemPoofSeen.ContainsKey(2),"stale after slot reset");
        sent.Clear();targets.Clear();
        HandleClientWorldPacket(Poof(2,100),p.handle);HandleClientWorldPacket(Burst(2,110),p.handle);
        Check(sent.Count==0&&p.lastRx==5&&playerBurnBurstQueue.Count==0&&playerItemPoofDisplayState.playerItemPoofReplayed==3,"stale before liveness");
        HandlePlayerItemPoofUplink(Poof(2,101),p);
        Check(sent.Count==0&&playerItemPoofDisplayState.playerItemPoofRejected==1,"direct stale binding");
        currentEnvelopeBinding=Z;
        HandleClientWorldPacket(Poof(1,10,11),p.handle);
        HandleClientWorldPacket(Burst(1,10,11),p.handle);
        Check(p.lastRx==5&&sent.Count==0,"count is not slot");
        p.recoveryRequired=true;HandleClientWorldPacket(Poof(2,1),p.handle);p.recoveryRequired=false;
        recoveryReadiness.ready=false;HandleClientWorldPacket(Poof(2,1),p.handle);recoveryReadiness.ready=true;
        Check(sent.Count==0,"recovery still gates events");
        p.lastRx=4;
        HandleClientWorldPacket(Poof(2,1),p.handle);
        Check(p.lastRx==0&&playerItemPoofDisplayState.playerItemPoofReplayed==4&&sent.Count==2,"binding change without host clear");
        byte[] fresh=sent[0];
        client.HandlePlayerItemPoof(client.Inner(fresh,Z));
        client.HandlePlayerItemPoof(client.Inner(delayed,A));
        client.HandlePlayerItemPoof(client.Inner(fresh,Z));
        Check(client.playerItemPoofDisplayState.playerItemPoofReplayed==3&&client.playerItemPoofSeen[2].Latest==1,"late 100 cannot suppress 1 or reopen duplicate");
        owner.originBinding=A;client.currentEnvelopeBinding=A;
        client.HandlePlayerItemPoof(Poof(2,1));client.HandlePlayerBurnBurst(Burst(2,1));
        Check(client.playerItemPoofDisplayState.playerItemPoofReplayed==4&&client.playerBurnBurstDisplayState.playerBurnBurstReplayed==3,"independent event families");
        owner.originBinding=Z;client.currentEnvelopeBinding=Z;
        client.HandlePlayerItemPoof(Poof(2,1));client.HandlePlayerBurnBurst(Burst(2,1));
        Check(client.playerItemPoofDisplayState.playerItemPoofReplayed==5&&client.playerBurnBurstDisplayState.playerBurnBurstReplayed==4,"rebind with no local clear");
        client.Add(1,Z);client.HandlePlayerItemPoof(Poof(1,1));client.HandlePlayerBurnBurst(Burst(1,1));
        client.HandlePlayerItemPoof(Poof(3,1));client.HandlePlayerBurnBurst(Burst(3,1));
        Check(client.playerItemPoofDisplayState.playerItemPoofReplayed==6&&client.playerBurnBurstDisplayState.playerBurnBurstReplayed==5
            &&client.playerItemPoofDisplayState.playerItemPoofOwnSlot==1&&client.playerBurnBurstDisplayState.playerBurnBurstOwnSlot==1,"slot and self");
        currentEnvelopeBinding=0;p.originBinding=0;p.lastRx=2;owner.originBinding=0;client.currentEnvelopeBinding=0;
        client.HandlePlayerItemPoof(Poof(2,2));HandleClientWorldPacket(Poof(2,2),p.handle);
        Check(client.playerItemPoofDisplayState.playerItemPoofReplayed==6&&p.lastRx==2&&sent.Count==2,"zero origin");
        p.originBinding=Z;currentEnvelopeBinding=Z;
        byte[] malformed=Poof(2,2);malformed[17]=1;HandlePlayerItemPoofUplink(malformed,p);
        Check(sent.Count==2,"malformed");
        Peer target;
        foreach(byte op in new byte[]{0x20,WireProtocol.MsgEnemyHitBatch}){
            byte[] hit={0,0,0,0,op,2,7,0};
            Check(TryGetClientWorldSender(p.handle,op,out target,hit),"hit still reads [5]");
            hit[5]=1;Check(!TryGetClientWorldSender(p.handle,op,out target,hit),"wrong hit slot");
        }
        currentEnvelopeBinding=A;
        Check(!TryGetClientWorldSender(p.handle,MsgActiveItemUse,out target)&&!TryGetClientWorldSender(p.handle,MsgGoopBaselineApplied,out target)
            &&TryGetClientWorldSender(p.handle,0x18,out target),"unrelated routes");
        sent.Clear();targets.Clear();
        playerItemPoofQueue.Enqueue(new P.Record{itemId=436,field="BlinkpoofVfx",eventSeq=1});
        TickPlayerItemPoof();client.Add(0,Host);client.HandlePlayerItemPoof(client.Inner(sent[0],Host));
        Check(client.playerItemPoofDisplayState.playerItemPoofReplayed==7,"local host still uses host binding");
        client.localBinding=90;
        client.playerItemPoofQueue.Enqueue(new P.Record{itemId=436,field="BlinkpoofVfx",eventSeq=1});
        client.TickPlayerItemPoof();HandleClientWorldPacket(Inner(client.sent[0],90),FindPeerBySlot(3).handle);
        Check(playerItemPoofDisplayState.playerItemPoofReplayed==5,"local uplink binding");
        currentEnvelopeBinding=Z;sent.Clear();targets.Clear();
        gunSoulReset=new Reset();byte[] deferred=Poof(2,3);
        HandleClientWorldPacket(deferred,p.handle);deferred[6]=3;TickPlayerItemPoof();
        Check(sent.Count==0&&heldPlayerItemPoofs.Count==1,"reset blocks relay");
        gunSoulReset.frame.phase=3;TickPlayerItemPoof();
        Check(sent.Count==2&&Inner(sent[0],Z)[6]==2&&heldPlayerItemPoofs.Count==0,"reset owns bytes and preserves binding");
        gunSoulReset.frame.phase=2;HandleClientWorldPacket(Poof(2,4),p.handle);
        p.originBinding=A;gunSoulReset.frame.phase=3;TickPlayerItemPoof();
        Check(sent.Count==2&&heldPlayerItemPoofs.Count==0,"retire deferred old owner");
        currentEnvelopeBinding=A;gunSoulReset.frame.phase=2;HandleClientWorldPacket(Poof(2,5),p.handle);
        gunSoulReset=new Reset();gunSoulReset.frame.phase=3;TickPlayerItemPoof();
        Check(sent.Count==2&&heldPlayerItemPoofs.Count==0,"new reset with reused sequence cannot release an old packet");
        Check(PlayerItemPoofPrefab(99,"DustUpVFX")==PickupObjectDatabase.macho.DustUpVFX
            &&PlayerItemPoofPrefab(99,"BurstVFX")==PickupObjectDatabase.macho.BurstVFX,"cache key includes field");
        Console.WriteLine("events PASS 42/41 fanout, binding 100->1, zero/stale/own, reset and legacy gates");
    }
    void Windows(){
        IsClient=true;hosting=false;mySlot=3;Add(2,A);
        uint[] ids={100,37,36,37,101,100,38,37,165,164,102,101,0x800000A5u,166};
        HandlePlayerBurnBurst(Burst(2,ids));HandlePlayerItemPoof(Poof(2,ids));
        Check(playerBurnBurstDisplayState.playerBurnBurstReplayed==8&&playerItemPoofDisplayState.playerItemPoofReplayed==8&&playerItemPoofDisplayState.playerItemPoofDuplicate==6
            &&playerBurnBurstDisplayState.playerBurnBurstDuplicate==6,"63/64, large jump, half-range");
        ClearPlayerBurnBurstSlot(2);playerItemPoofSeen.Remove(2);
        ids=new uint[]{uint.MaxValue-1,1,uint.MaxValue,1,2,uint.MaxValue-1,3};
        HandlePlayerBurnBurst(Burst(2,ids));HandlePlayerItemPoof(Poof(2,ids));
        Check(playerBurnBurstDisplayState.playerBurnBurstReplayed==13&&playerItemPoofDisplayState.playerItemPoofReplayed==13,"wrap and delayed max");
        ClearPlayerBurnBurst();playerItemPoofSeen.Clear();
        var oracle=new HashSet<uint>();var rng=new Random(14);
        uint top=uint.MaxValue-128;long accepted=0;
        var b=new B.Record[1];var q=new P.Record[]{new P.Record{field="BlinkpoofVfx",itemId=436}};
        for(int i=0;i<N;i++){
            uint v=i==0?top:unchecked(top+(uint)rng.Next(-90,22));
            if(v==0)continue;
            int d=unchecked((int)(v-top));if(d>0)top=v;
            if(d>-64&&oracle.Add(v))accepted++;
            b[0].eventId=q[0].eventSeq=v;
            PlayerBurnBurstReplay(b,2,A);PlayerItemPoofReplay(q,2,A);
            Check(playerBurnBurstDisplayState.playerBurnBurstReplayed==13+accepted&&playerItemPoofDisplayState.playerItemPoofReplayed==13+accepted,"random window oracle");
        }
        Console.WriteLine("window PASS 63/64, rollover, oracle={0} accepted={1}",N,accepted);
    }
    AfterImageTrailController Boots(){
        DownwellBootsItem item=new DownwellBootsItem();
        PlayerDownwellAfterImagePickupPostfix(item,GameManager.Instance.PrimaryPlayer);
        return item.downwellAfterimage;
    }
    D.Frame ReadTrail(int i){
        byte[] inner=Inner(sent[i],Host);Check(D.Valid(inner,255),"downwell wire valid");return D.ReadValidated(inner);
    }
    void Trails(){
        Instance=this;TickPlayerDownwellAfterImage();AfterImageTrailController c=Boots();
        tk2dSprite sprite=c.Show(.4f);PlayerDownwellAfterImageLatePostfix(c);
        D.Frame first=ReadTrail(0);Check((first.Flags&D.ControllerAlive)!=0&&(first.Flags&D.Visible)!=0,"live");
        c.Hide();PlayerDownwellAfterImageLatePostfix(c);
        D.Frame hidden=ReadTrail(1);
        Check((hidden.Flags&D.ControllerAlive)!=0&&(hidden.Flags&D.Visible)==0,"live hidden remains reusable");
        Check(c.Show(.3f)==sprite,"native reuse");PlayerDownwellAfterImageLatePostfix(c);
        D.Frame reused=ReadTrail(2);Check(reused.Instance==first.Instance&&reused.Generation==2,"generation");
        PlayerDownwellAfterImageLatePostfix(c);PlayerDownwellAfterImageLatePostfix(c);
        Check(sent.Count==4&&Inner(sent[3],Host)[4]==D.StateMessage,"state cadence while alive");
        c.Timer(.125f);BraveTime.ScaledTimeSinceStartup=10;PlayerDownwellAfterImageDestroyPostfix(c);
        D.Frame tail=ReadTrail(4);
        Check((tail.Flags&D.Visible)!=0&&(tail.Flags&D.ControllerAlive)==0&&tail.Remaining==.125f,"exact native remaining");
        c.Timer(.5f);
        int before=sent.Count;
        Measure("visible tail (scaled pause)",delegate{Time.unscaledTime+=2;TickPlayerDownwellAfterImage();});
        Check(sent.Count==before&&downwellSources.Count==1,"no timer refresh or heartbeat in pause");
        BraveTime.ScaledTimeSinceStartup=10.124f;TickPlayerDownwellAfterImage();
        Check(sent.Count==before,"tail survives until deadline");
        BraveTime.ScaledTimeSinceStartup=10.125f;TickPlayerDownwellAfterImage();
        D.Frame terminal=ReadTrail(5);
        Check(terminal.Flags==D.Alive&&terminal.Remaining==0&&terminal.Sequence>tail.Sequence
            &&downwellSources.Count==0&&sprite.renderer.enabled&&Inner(sent[5],Host)[4]==D.EventMessage,"expiry hides without destroying native sprite");
        Mod viewer=new Mod{hosting=false,IsClient=true,mySlot=1,currentEnvelopeBinding=Host};viewer.Add(0,Host);
        viewer.downwellCollections.Add("0:0:collection",sprite.Collection);
        viewer.ReceivePlayerDownwellAfterImage(viewer.Inner(sent[4],Host));
        Check(viewer.downwellViews[tail.Instance].Visual.Sprite.renderer.enabled,"visible on receiver");
        viewer.ReceivePlayerDownwellAfterImage(viewer.Inner(sent[5],Host));
        viewer.ReceivePlayerDownwellAfterImage(viewer.Inner(sent[4],Host));
        Check(viewer.downwellViews[tail.Instance].Visual.Sprite==null&&viewer.downwellViews[tail.Instance].Applied==terminal.Sequence
            &&viewer.downwellVisibleTails.Count==0,"terminal watermark");
        viewer.ClearPlayerDownwellAfterImageSlot(0);viewer.ReceivePlayerDownwellAfterImage(viewer.Inner(sent[4],Host));
        Check(viewer.downwellVisibleTails.Count==1,"remote tail armed");
        Measure("receiver tail (scaled pause)",delegate{Time.unscaledTime+=2;viewer.TickPlayerDownwellAfterImage();});
        Check(viewer.downwellViews[tail.Instance].Visual.Sprite!=null,"remote respects pause");
        BraveTime.ScaledTimeSinceStartup+=tail.Remaining;viewer.TickPlayerDownwellAfterImage();
        viewer.ReceivePlayerDownwellAfterImage(viewer.Inner(sent[4],Host));
        Check(viewer.downwellVisibleTails.Count==0&&viewer.downwellViews[tail.Instance].Visual.Sprite==null,"lost hide expires locally");
        viewer.ClearPlayerDownwellAfterImageSlot(0);viewer.ReceivePlayerDownwellAfterImage(viewer.Inner(sent[4],Host));
        viewer.ClearPlayerDownwellAfterImageSlot(0);
        Check(viewer.downwellVisibleTails.Count==0,"slot cleanup disarms remote tail");
        c=Boots();sprite=c.Show(.5f);PlayerDownwellAfterImageLatePostfix(c);c.Hide();
        before=sent.Count;PlayerDownwellAfterImageDestroyPostfix(c);TickPlayerDownwellAfterImage();
        Check(sent.Count==before+1&&ReadTrail(before).Flags==D.Alive&&downwellSources.Count==0,"already hidden retires once");
        c=Boots();sprite=c.Show(.5f);PlayerDownwellAfterImageLatePostfix(c);sprite.dead=true;
        PlayerDownwellAfterImageDestroyPostfix(c);TickPlayerDownwellAfterImage();
        Check(ReadTrail(sent.Count-1).Flags==D.NativeDestroyed&&downwellSources.Count==0,"physical destruction distinct");
        c=Boots();sprite=c.Show(.1f);PlayerDownwellAfterImageLatePostfix(c);c.dead=true;
        TickPlayerDownwellAfterImage();sprite.gameObject.activeInHierarchy=false;TickPlayerDownwellAfterImage();
        Check(downwellSources.Count==0&&ReadTrail(sent.Count-1).Flags==D.Alive,"fake-null controller and early hide");
        c=Boots();sprite=c.Show(.25f);vitals=false;PlayerDownwellAfterImageDestroyPostfix(c);
        BraveTime.ScaledTimeSinceStartup+=1;TickPlayerDownwellAfterImage();vitals=true;
        Check(downwellSources.Count==0,"no retention behind readiness");
        before=sent.Count;
        for(int i=0;i<128;i++){
            c=Boots();c.Show(.1f);c.Hide();PlayerDownwellAfterImageDestroyPostfix(c);TickPlayerDownwellAfterImage();
        }
        Check(downwellSources.Count==0&&sent.Count==before&&downwellDestroyedScratch.Count==0,"unsent hidden never advertised");
        c=Boots();c.Show(.1f);c.Hide();
        DownwellSource old=downwellSources[c];old.Ended=true;
        DownwellShadow dead=null;foreach(var s in old.Shadows.Values)dead=s;
        Measure("nonempty hidden retirement",delegate{
            old.Shadows[dead.Native]=dead;downwellSources[c]=old;TickPlayerDownwellAfterImage();
        });
        Measure("retired ticks",delegate{Time.unscaledTime+=2;TickPlayerDownwellAfterImage();});
        Check(sent.Count==before&&downwellSources.Count==0&&old.Shadows.Count==0,"no accumulated work or sends");
        Console.WriteLine("downwell PASS active reuse, hidden, visible expiry, stale terminal, 128 drops");
    }
    // Count only warm production processing: wire decoders/builders allocate new arrays and
    // Unity's own effects are not measured. Each hot pass has fresh events, reordering and a duplicate.
    static void Measure(string name,Action action){
        for(int i=0;i<256;i++)action();
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<N;i++)action();
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        Console.WriteLine("{0} iterations={1} allocatedBytes={2}",name,N,bytes);
        Check(bytes==0,name);
    }
    void Hot(){
        Mod client=new Mod{IsClient=true,hosting=false,mySlot=3};
        var b=new B.Record[3];var q=new P.Record[3];
        for(int i=0;i<3;i++){q[i].itemId=436;q[i].field="BlinkpoofVfx";}
        uint seq=0;
        Measure("client predecoded burst + poof replay",delegate{
            seq+=2;b[0].eventId=q[0].eventSeq=seq;
            b[1].eventId=q[1].eventSeq=seq-1;b[2].eventId=q[2].eventSeq=seq;
            client.PlayerBurnBurstReplay(b,2,A);client.PlayerItemPoofReplay(q,2,A);
        });
        Check(client.playerBurnBurstDisplayState.playerBurnBurstReplayed==seq&&client.playerItemPoofDisplayState.playerItemPoofReplayed==seq&&client.playerBurnBurstDisplayState.playerBurnBurstDuplicate==seq/2
            &&client.playerItemPoofDisplayState.playerItemPoofDuplicate==seq/2&&client.playerItemPoofDisplayState.playerItemPoofReplayFailures==0&&client.playerBurnBurstDisplayState.playerBurnBurstReplayFailures==0,"measured replay counts");
        Peer p=Add(2,A);Add(3,99);byte[] data=Poof(2,2,1);
        counting=true;
        Measure("world gate + original-binding envelope relay",delegate{
            Peer origin;
            if(!TryGetClientWorldSender(p.handle,data[4],out origin,data))throw new Exception("gate");
            RelayWrappedPoseForOrigin(data,7,origin);
        });
        Check(relayed==N+256,"relay count");
    }
    public static int Main(){
        try{
            Check(ProtocolRevision==255&&WireProtocol.CompatibilityRevision==411,"version");
            Check(PlayerBurnBurstWireTests.Main()==0&&PlayerItemPoofWireTests.Main()==0&&PlayerDownwellAfterImageWireTests.Main()==0,"legacy");
            new Mod().Events();new Mod().Windows();new Mod().Trails();new Mod().Hot();
            Console.WriteLine("R14B checks={0} failures=0 wire={1} compat={2} nativeUnityExecution=false network=false",checks,ProtocolRevision,WireProtocol.CompatibilityRevision);
            return 0;
        }catch(Exception e){Console.Error.WriteLine("R14B checks={0} failures=1: {1}",checks,e);return 1;}
    }
}}
'@
. (Join-Path $PSScriptRoot '../../offline/Gameplay/helpers/TrackFixtureHarness.ps1') -HarnessOnly
Invoke-P2Fixture ($fixture.Replace('__MEMBERS__',($members -join [Environment]::NewLine))) $inputs 'EtgMultiplayer.EtgMultiplayerPlugin'
