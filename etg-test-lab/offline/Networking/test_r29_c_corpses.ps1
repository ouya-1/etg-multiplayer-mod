#requires -Version 7.0
# Offline / .NET Framework C# 5. Production corpse code, envelope, policy, dying lookup,
# death playback entry and native build; no Unity assemblies, sockets, or game processes.
$ErrorActionPreference = 'Stop'
$root = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
function Plain($path) {
    for ($p = Get-Item -Force -LiteralPath $path; $p;) {
        if ($p.LinkType -or ($p.Attributes -band [IO.FileAttributes]::ReparsePoint)) {throw "Link: $path"}
        if ($p.PSIsContainer) {$p=$p.Parent} else {$p=$p.Directory}
    }
}
Plain $PSCommandPath
$sourceFiles = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Recurse -File -Force)
function Unit($name) {
    $leaf = "EtgMultiplayer$name.cs"
    $found = $sourceFiles.Where({ $_.Name -ieq $leaf })
    if ($found.Count -ne 1) { throw "Expected one $leaf under src, found $($found.Count)" }
    $p = $found[0].FullName
    Plain $p
    $p
}
function Member($src,$prefix) {
    $matchesFound=[regex]::Matches($src,'(?ms)^        '+[regex]::Escape($prefix)+'.*?^        \}$')
    if ($matchesFound.Count -ne 1) {throw "Missing or ambiguous: $prefix"}
    $matchesFound[0].Value
}
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
$units=@(foreach($name in 'Corpses','ProjectileWire','Transport','TransportPolicy','Protocol','ReliableStream','EnemyReplicaRecoveryCore'){Unit $name})
$world=[IO.File]::ReadAllText((Unit World)).Replace([string][char]13,'')
$deathPath=Unit DeathFx
$death=[IO.File]::ReadAllText($deathPath).Replace([string][char]13,'')
$native=[IO.File]::ReadAllText((Unit NativeCorpseCapture)).Replace([string][char]13,'')
$hostPath=Unit CompatProjectileImpactVfx
$deathHost=[IO.File]::ReadAllText($hostPath).Replace([string][char]13,'')
$index=New-TestInputIndex -SourceFiles @($hostPath,$deathPath)
$port=(Get-TestMember -Index $index -TypeName EtgMultiplayer.EtgMultiplayerPlugin -Kind NestedType -Name DeathFxPort).Node
$vfx=[IO.File]::ReadAllText((Unit EnemyVfx)).Replace([string][char]13,'')
$stubs=@'
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine {
    public static class Time { public static float unscaledTime; }
    public static class Mathf {
        public const float Deg2Rad = 0.0174532925f;
        public static float Sin(float f){return (float)Math.Sin(f);}
        public static float Cos(float f){return (float)Math.Cos(f);}
        public static float Max(float x,float y){return Math.Max(x,y);}
        public static int Clamp(int x,int lo,int hi){return Math.Max(lo,Math.Min(x,hi));}
        public static int RoundToInt(float x){return (int)Math.Round(x);}
    }
    public struct Vector2 {
        public float x,y;
        public Vector2(float x,float y){this.x=x;this.y=y;}
        public static readonly Vector2 zero=new Vector2();
        public float sqrMagnitude { get{return x*x+y*y;} }
        public float magnitude { get{return (float)Math.Sqrt(sqrMagnitude);} }
        public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2(a.x-b.x,a.y-b.y);}
        public static Vector2 operator /(Vector2 a,float k){return new Vector2(a.x/k,a.y/k);}
        public static Vector2 operator *(Vector2 a,float k){return new Vector2(a.x*k,a.y*k);}
        public static implicit operator Vector2(Vector3 a){return new Vector2(a.x,a.y);}
    }
    public struct Vector3 {
        public float x,y,z;
        public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
        public float sqrMagnitude { get{return x*x+y*y+z*z;} }
        public static Vector3 operator -(Vector3 a,Vector3 b){return new Vector3(a.x-b.x,a.y-b.y,a.z-b.z);}
    }
    public struct Color {public float a;public Color(float r,float g,float b,float a){this.a=a;} }
    public struct Quaternion {public static readonly Quaternion identity = new Quaternion();}
    public class Object {public static void Destroy(GameObject go){}}
    public sealed class Transform {public Vector3 position;public Transform parent;}
    public sealed class GameObject {
        static int next;
        readonly int key=++next;
        public string name;
        public readonly Transform transform=new Transform();
        public readonly DebrisObject debris=new DebrisObject();
        public T GetComponent<T>() where T:class {return debris as T;}
        public int GetInstanceID(){return key;}
    }
    public sealed class Material {
        public Shader shader;
        public bool HasProperty(string p){return false;}
        public void SetColor(string p,Color v){}
        public void SetFloat(string p,float v){}
        public void EnableKeyword(string k){}
        public void DisableKeyword(string k){}
        public object GetTexture(string k){return null;}
        public void SetTexture(string k,object v){}
    }
    public sealed class Shader {public string name;}
    public sealed class Renderer {public Material sharedMaterial;}
}
public static class BraveTime {public static float ScaledTimeSinceStartup {get{return Time.unscaledTime;}}}
public sealed class Rigid {public int resets; public void Reinitialize(){resets++;}}
public sealed class DebrisObject {
    public bool IsCorpse=true;
    public EphemeralObject.EphemeralPriority Priority;
    public int applies,clears,triggers;
    public readonly Rigid specRigidbody=new Rigid();
    public Vector3 m_currentPosition=new Vector3(0,0,.5f);
    public Vector3 UnadjustedDebrisPosition {get{return m_currentPosition;}}
    public Vector2 velocity;
    public void ClearVelocity(){clears++;velocity=Vector2.zero;}
    public void ApplyVelocity(Vector2 v){applies++;velocity=v;}
    public void Trigger(Vector2 v,float z){triggers++;velocity=new Vector2(9,9);}
    public void FadeToOverrideColor(Color c,float duration){}
    public void AssignFinalWorldDepth(float d){}
}
public static class StaticReferenceManager {public static readonly List<GameObject> AllCorpses=new List<GameObject>();}
public static class SpawnManager {
    public static bool Despawn(GameObject go){return true;}
    public static GameObject SpawnDebris(GameObject obj,Vector3 p,Quaternion q){
        GameObject go=new GameObject();go.transform.position=p;return go;
    }
}
public class AIActor {
    public GameObject gameObject=new GameObject(),CorpseObject=new GameObject(),ShadowObject;
    public Transform transform {get{return gameObject.transform;}}
    public bool CorpseShadow,TransferShadowToCorpse;
    public object optionalPalette;
    public Renderer renderer;
    public tk2dBaseSprite sprite;
    public void SetOutlines(bool value){}
}
public class tk2dBaseSprite {
    public enum SpriteMaterialOverrideMode {OVERRIDE_MATERIAL_COMPLEX}
    public SpriteMaterialOverrideMode OverrideMaterialMode;
    public bool FlipX,IsPerpendicular,usesOverrideMaterial;
    public Color color;
    public Renderer renderer;
    public object Collection;
    public int spriteId;
    public float HeightOffGround;
    public void SetSprite(object c,int n){}
    public void UpdateZDepth(){}
}
public class tk2dSprite:tk2dBaseSprite {}
public static class SpriteOutlineManager {public static tk2dSprite[] GetOutlineSprites(tk2dBaseSprite s){return null;}}
public static class OwnedPresentationMaterial {
    public static Material Get(Renderer r,bool v=false){return null;}
    public static Material Copy(Renderer r,Material m,bool v){return null;}
    public static void PreserveBorrowedMaterial(Renderer a,Renderer b){}
}
public static class ShaderCache {public static Shader Acquire(string name){return null;}}
public static class PassiveItem {public static bool IsFlagSetAtAll(Type t){return false;}}
public static class EphemeralObject {public enum EphemeralPriority {Critical}}
public class CorpseExplodeActiveItem {}
public class CorpseSpawnController {public void Init(AIActor actor){}}
namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin {
    const int MaxPeers=3;
    const float PeerTimeout=8f;
    const byte ProtocolRevision=WireProtocol.Revision;
    bool hosting,sessionStarted=true,TransportReady=true;
    bool HasManualPeer {get{return !hosting;}}
    bool IsClient {get{return HasManualPeer;}}
    int myFloor=5,hostFloorCounter=5;
    uint sessionEpoch=9;
    Guid wireSessionId=new Guid("00112233-4455-6677-8899-AABBCCDDEEFF");
    byte mySlot=1;
    PeerHandle manualPeer=new PeerHandle{id=0x10};
    long worldPacketsDroppedNoSession;
    class ResetPlan {public bool worldStarted;public ResetFrame frame=new ResetFrame();}
    class ResetFrame {public int phase;}
    ResetPlan gunSoulReset;
    class Peer {public int assignedSlot;public uint originBinding,connectionGeneration;public float lastRx;public bool blocked;}
    Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
    Dictionary<int,object> nativeCorpseOwners=new Dictionary<int,object>();
    Dictionary<ushort,EnemyVfxDyingBody> enemyVfxDying=new Dictionary<ushort,EnemyVfxDyingBody>();
    void EnsureWireSession(){}
    uint LocalOriginBinding(){return hosting?91u:92u;}
    bool PeerSendable(PeerHandle handle){return !peers[handle].blocked;}
    static bool IsFinite(float v){return !float.IsNaN(v)&&!float.IsInfinity(v);}
    void LogBoth(string s){}
    void RememberNativeCorpseOwner(ushort id){}
    void PruneNativeCorpseOwners(){}
    void ResetNativeCorpseCapture(){}
    void ClearGullOutro(){}
    void RegisterGullOutroReplica(int id,GameObject corpse){}
    bool RegisterGullOutroSource(int id,GameObject corpse){return false;}

    const string DeathFxDisplacerGuid="displacer", CorpseShadowPaletteShader="",CorpseShadowShader="";
    const int DeathFlagEffectTint=1,DeathFlagZeroCorpseDirection=2;
    static class EnemyDeathProfiles {
        public const int TintDeathTint=1,FlagDisplacerImage=2,AngleUnknown=255;
        public static float AngleOf(int angle){return angle;}
    }
    struct EnemyDeathDescriptor {public int tintFlags,flags,angle;public Color deathTint;}
    class EnemyState {public AIActor actor;public ushort wireId;public string guid;public Replica replica;public bool displacerImage;}
    class Replica {public Replica rootPlayback;public void Restore(){}}
    internal enum RetiringVisualReason {MissingEntry}
    internal class RetiringVisualLedger {public bool Begin(int token,float t){return true;} public void Dispose(int n,RetiringVisualReason r,float t){}}
    RetiringVisualLedger retiringVisuals=new RetiringVisualLedger();
    readonly Dictionary<int,EnemyDeathPlayback> activeEnemyDeaths=new Dictionary<int,EnemyDeathPlayback>();
    readonly List<GameObject> corpseObjects=new List<GameObject>();
    int deathFxReplays,deathDescriptorsApplied,deathFxNativeCorpses,deathFxCorpsesBuilt,deathFxCorpseNoPrefab;
    int deathCorpseTintApplied,deathCorpseTintMissing;
    Vector3 particlesAt;
    void StartCoroutine(IEnumerator routine){}
'@
$code=@(
    $stubs.Replace('public class AIActor {','public class AIActor { public T GetComponent<T>() where T:class {return gameObject.GetComponent<T>();}').Replace(
        'const int MaxPeers=', 'internal const int MaxPeers=').Replace(
        'class Peer {', 'internal sealed class Peer {').Replace(
        'long worldPacketsDroppedNoSession;', 'readonly EnemyReplicaRecoveryCore enemyReplicaRecovery = new EnemyReplicaRecoveryCore();')
    $start=$native.IndexOf('        internal const byte MsgCorpseState =',[StringComparison]::Ordinal)
    $native.Substring($start,$native.LastIndexOf('    }',[StringComparison]::Ordinal)-$start)
    Member $world 'private byte[] WrapWithScope('
    Member $world 'private byte[] WrapWorldPacket('
    Member $world 'private bool IsWorldSessionEnvelopeReady('
    Member $world 'private ushort CurrentWorldFloor('
    Member $world 'private SendResult TrySendWorldPacketToPeer('
    Member $vfx 'private sealed class EnemyVfxDyingBody'
    Member $vfx 'private AIActor EnemyVfxDyingBodyFor('
    Member $deathHost 'private sealed class EnemyDeathPlayback'
    Member $deathHost 'private struct DeathFxEnemy'
    Member $deathHost 'private void ReplayEnemyDeathVisuals('
    Member $deathHost 'private bool BuildNativeCorpse('
    'internal struct DeathFxPort {'
    foreach($node in $port.Members){
        if($node.Declaration.Variables.Identifier.ValueText -ceq 'owner' -or $node.Identifier.ValueText -cin
            'DeathFxPort','Ledger','Corpses','EffectTint','ZeroDirection','BeginPlayback','RemovePlayback',
            'RegisterCorpseFollower','ReplayPendingDyingPosition','LogBoth','CountDeathFxReplays','CountDeathDescriptorsApplied',
            'CountDeathFxCorpsesBuilt','CountDeathFxCorpseNoPrefab','CountDeathCorpseTintApplied','CountDeathCorpseTintMissing',
            'CountDeathFxNativeCorpses'){$node.ToString()}
    }
    'internal void Particles(Vector3 at){owner.particlesAt=at;} }'
    'class DisplacedImageController {}'
    'static class EnemyDeathFxFlow {'
    Member $death 'internal interface IEnemy'
    Member $death 'internal static void ReplayEnemyDeathVisuals<T>('
    Member $death 'internal static bool IsDisplacerImage<T>('
    (Get-TestMember -Index $index -TypeName EtgMultiplayer.EnemyDeathFxFlow -Kind Method -Name HasCorpsePrefab).Source
    Member $death 'internal static bool BuildNativeCorpse('
    Member $death 'internal static void TransferNativeCorpseShadow('
    'static void PresentDeathParticles(DeathFxPort port,AIActor actor,EnemyDeathDescriptor? desc){port.Particles(actor.transform.position);}'
    'static IEnumerator PlayDeathAnimationThenCorpse(DeathFxPort port,AIActor actor,string guid,int token,EnemyDeathDescriptor? desc,ushort id,bool image){return null;} }'
@'
    // Synchronous adapter: "lost" is an accepted packet lost after the send,
    // "result"/"refuse" are local failures. Reuse receive buffers by exact length.
    uint currentEnvelopeBinding;
    sealed class Sink {
        public EtgMultiplayerPlugin receiver;
        public SendResult result;
        public int attempts,accepted,delivered,records,refuse,lost,first,last,firstCount,lastCount;
        public int kickX,kickY,offers,queries;
        public readonly int[] hits=new int[256];
        public readonly byte[][] buffers=new byte[WireProtocol.MaxInnerPayload+1][];
    }
    readonly Sink[] sinks=new Sink[17];
    Sink Connect(int slot,EtgMultiplayerPlugin receiver){
        PeerHandle key=new PeerHandle{id=slot};
        if(hosting)peers[key]=new Peer{assignedSlot=slot,originBinding=(uint)slot,connectionGeneration=7};
        else if(receiver!=null)receiver.peers[new PeerHandle{id=mySlot}]=new Peer{
            assignedSlot=mySlot,originBinding=LocalOriginBinding(),connectionGeneration=7};
        return sinks[slot]=new Sink{receiver=receiver};
    }
    int removals;
    bool BroadcastWorldPacket(byte[] data){
        if(data[4]!=0x88 || data.Length!=8+2*data[6])throw new Exception("unexpected broadcast");
        removals+=data[6];return true;
    }
    SendResult TrySendTo(byte[] packet,PeerHandle target){
        WireEnvelope e;string reason;
        if(!EnvelopeCodec.TryRead(packet,packet.Length,out e,out reason)||e.Scope!=WireProtocol.ScopeFloor
            ||e.Floor!=CurrentWorldFloor()||e.SessionEpoch!=sessionEpoch||e.WireSessionId!=wireSessionId
            ||e.OriginBindingId!=LocalOriginBinding())throw new Exception("envelope "+reason);
        int n=e.InnerLength,o=e.InnerOffset,count=packet[o+6],type=packet[o+4];
        // Pre-echo receiver ignores the additional offer, not an impulse or a send error.
        if(type==0x89&&count==0&&n==8&&packet[o+5]==(mySlot|128))return SendResult.Sent;
        if(n!=8+6*count||count>60||BitConverter.ToUInt32(packet,o)!=WireProtocol.Magic
            ||packet[o+7]!=255||(type==0x87?count<1||packet[o+5]!=0:type!=0x89||count>1||packet[o+5]!=mySlot))
            throw new Exception("corpse packet shape");
        Sink s=sinks[target.id];
        if(s==null)return SendResult.NotConnected;
        // Offers and zero-velocity queries share 0x89 but aren't impulse attempts.
        bool control=type==0x89&&(count==0||BitConverter.ToUInt32(packet,o+10)==0);
        if(!control&&++s.attempts==s.refuse)return SendResult.WouldBlock;
        if(s.result!=SendResult.Sent&&s.result!=SendResult.BufferConsumed)return s.result;
        if(!control)s.accepted++;
        if(s.lost>0){s.lost--;return s.result;}
        byte[] inner=s.buffers[n];
        if(inner==null)inner=s.buffers[n]=new byte[n];
        Buffer.BlockCopy(packet,o,inner,0,n);
        if(!control)s.delivered++;
        if(s.receiver!=null)s.receiver.currentEnvelopeBinding=e.OriginBindingId;
        if(type==0x87){
            if(s.delivered==1){s.firstCount=count;s.first=BitConverter.ToUInt16(inner,8);}
            s.lastCount=count;
            for(int i=0;i<count;i++){
                int id=BitConverter.ToUInt16(inner,8+6*i);
                if(id<s.hits.Length)s.hits[id]++;
                s.records++;s.last=id;
            }
            if(s.receiver!=null)s.receiver.HandleCorpseState(inner);
        }else{
            if(count==0)s.offers++;
            else if(control)s.queries++;
            else {s.kickX=BitConverter.ToInt16(inner,10);s.kickY=BitConverter.ToInt16(inner,12);}
            if(s.receiver!=null)s.receiver.HandleCorpseKick(inner,s.receiver.peers[new PeerHandle{id=mySlot}]);
        }
        return s.result;
    }

    static int checks,failures;
    static void Check(bool ok,string label){
        checks++;
        if(!ok){failures++;Console.WriteLine("FAIL "+label);}
    }
    static bool Near(float a,float b){return Math.Abs(a-b)<.0001f;}
    static EtgMultiplayerPlugin Host(){
        StaticReferenceManager.AllCorpses.Clear();
        Time.unscaledTime=0;
        return new EtgMultiplayerPlugin{hosting=true,mySlot=0};
    }
    GameObject Bind(ushort id,float x){
        GameObject go=new GameObject();
        go.transform.position=new Vector3(x,0,3);
        int key=go.GetInstanceID();
        StaticReferenceManager.AllCorpses.Add(go);
        corpseBoundObjects[key]=go;corpseEntityByInstance[key]=id;corpseObjectByEntity[id]=go;
        return go;
    }
    void Dying(ushort id,AIActor actor){
        enemyVfxDying[id]=new EnemyVfxDyingBody{actor=actor,until=Time.unscaledTime+8f};
    }
    static byte[] State(ushort id,short x,short y){
        byte[] data=new byte[14];
        ProjectileWire.WriteUInt32(data,0,WireProtocol.Magic);data[4]=0x87;data[6]=1;data[7]=ProtocolRevision;
        ProjectileWire.WriteUInt16(data,8,id);
        ProjectileWire.WriteUInt16(data,10,unchecked((ushort)x));ProjectileWire.WriteUInt16(data,12,unchecked((ushort)y));
        return data;
    }
    static byte[] Removal(ushort id){
        byte[] d=new byte[10];ProjectileWire.WriteUInt32(d,0,WireProtocol.Magic);
        d[4]=0x88;d[6]=1;d[7]=ProtocolRevision;ProjectileWire.WriteUInt16(d,8,id);return d;
    }
    void Tick(int n){for(int i=0;i<n;i++){Time.unscaledTime+=.1f;TickCorpseSync(.1f);}}
    static void Delivery(){
        EtgMultiplayerPlugin h=Host(),a=new EtgMultiplayerPlugin(),b=new EtgMultiplayerPlugin();
        GameObject body=h.Bind(0,1),fa=new GameObject(),fb=new GameObject();
        a.RegisterCorpseFollower(0,fa); b.RegisterCorpseFollower(0,fb);
        Sink one=h.Connect(1,a),two=h.Connect(2,b);
        h.Tick(6);
        Check(one.attempts==3&&two.attempts==3&&Near(fa.transform.position.x,1),"initial plus two, then idle");
        body.transform.position=new Vector3(-4.21f,3.82f,1);
        one.lost=2;two.result=SendResult.WouldBlock;
        h.Tick(2);
        Check(Near(fa.transform.position.x,1)&&Near(fb.transform.position.x,1),"motion and first repeat lost");
        h.Tick(1);
        Check(Near(fa.transform.position.x,-4.2f)&&Near(fa.transform.position.y,3.8f),"second repeat converges");
        h.Tick(7);
        Check(one.attempts==6&&two.attempts==13&&two.accepted==3,"refusal independent of healthy quiet peer");
        Check(h.corpseDeliveries[2].last[0].x==10,"no speculative motion commit");
        two.result=SendResult.BufferConsumed;h.Tick(1);
        Check(Near(fb.transform.position.x,-4.2f)&&h.corpseDeliveries[2].last[0].repeats==2,"late acceptance");
        two.result=SendResult.Dropped;h.Tick(2);
        Check(h.corpseDeliveries[2].last[0].repeats==2,"failed repeats keep budget");
        two.result=SendResult.Sent;h.Tick(6);
        Check(two.accepted==6&&one.accepted==6,"exactly two accepted repeats per final position");
        body.transform.position=new Vector3(2.049f,0,1);h.sessionEpoch=0;h.Tick(4);
        Check(one.attempts==6&&h.enemyReplicaRecovery.NoSessionDrops==8,"session gate leaves state dirty");
        h.sessionEpoch=9;h.Tick(4);
        body.transform.position=new Vector3(2.051f,0,1);h.Tick(1);
        Check(Near(fa.transform.position.x,2.1f),"quantization boundary below motion threshold");
        h.Tick(4);
        Peer peer=h.peers[new PeerHandle{id=1}];
        peer.connectionGeneration++;h.Tick(5);
        Check(one.accepted==15&&two.accepted==12,"slot generation refresh only new recipient");
        peer.originBinding++;peer.blocked=true;h.Tick(1);
        Check(one.accepted==15,"peer sendability");
        peer.blocked=false;peer.lastRx=8;h.Tick(1);
        Check(one.accepted==15,"timeout gate");
        peer.lastRx=0;h.gunSoulReset=new ResetPlan{worldStarted=true};h.Tick(1);
        Check(one.accepted==15,"world reset holds position");
        h.gunSoulReset.frame.phase=3;h.Tick(3);
        Check(one.accepted==18,"binding refresh after gate");
        StaticReferenceManager.AllCorpses.Clear();h.Tick(1);
        Check(h.removals>=1&&h.corpseDeliveries[1].last.Count==0&&h.corpseDeliveries[2].last.Count==0,"removed no stale delivery");
        h.Bind(0,2.051f);h.Tick(1);
        Check(one.accepted==19&&two.accepted==13,"new binding of entity");
        h.ResetCorpseState("test");
        Check(h.corpseDeliveries[1].last.Count==0&&h.corpsePositions.Count==0,"reset delivery and capture");

        h=Host();one=h.Connect(1,null);
        AIActor actor=new AIActor();h.Dying(17,actor);
        h.TickCorpseSync(.01f);actor.transform.position=new Vector3(1,0,0);h.TickCorpseSync(.01f);
        Check(one.attempts==2,"dying movement per frame");
        h.TickCorpseSync(.01f);Check(one.attempts==2,"no frame-rate settle spam");
        h.Tick(5);Check(one.attempts==4,"dying finite repeats");
        h.Bind(17,1);h.Tick(1);Check(one.attempts==5&&one.lastCount==1,"dying to body at same position");
        actor.transform.position=new Vector3(9,0,0);h.TickCorpseSync(.01f);
        Check(one.attempts==5,"native body supersedes dying actor");
    }

    static void Batches(){
        foreach(int n in new int[]{1,59,60,61,120,121,181}){
            EtgMultiplayerPlugin h=Host();
            Sink s=h.Connect(1,null);
            for(ushort i=0;i<n;i++)h.Bind(i,i);
            for(int frame=0;frame<8;frame++){
                for(int i=0;i<n;i++)StaticReferenceManager.AllCorpses[i].transform.position=new Vector3(i,frame,1);
                h.Tick(1);
                Check(s.attempts==((n+59)/60)*(frame+1)&&s.records==n*(frame+1),"full packets plus tail");
                Check(s.first==0&&s.firstCount==Math.Min(60,n)&&s.last==n-1&&s.lastCount==(n-1)%60+1,"boundary ids and sizes");
                for(int i=0;i<n;i++)Check(s.hits[i]==frame+1,"every index once per frame");
            }
        }
        EtgMultiplayerPlugin host=Host();Sink blocked=host.Connect(1,null);
        for(ushort i=0;i<121;i++)host.Bind(i,i);
        blocked.refuse=2;host.Tick(1);
        Check(blocked.hits[59]==1&&blocked.hits[60]==0&&blocked.hits[119]==0&&blocked.hits[120]==1,
            "rejected middle does not starve tail");
        host.Tick(5);
        for(int i=0;i<121;i++)Check(blocked.hits[i]==3,"rejected batch retains dirty entries");
    }

    static void Early(){
        Host();EtgMultiplayerPlugin c=new EtgMultiplayerPlugin();
        byte[] d=State(0,17,42);
        c.HandleCorpseState(d);
        c.HandleCorpseState(State(65535,-14,2));
        ProjectileWire.WriteUInt16(d,10,24);
        c.HandleCorpseState(d);ProjectileWire.WriteUInt16(d,10,99);
        Check(c.pendingCorpsePositions.Count==2,"last value per id including zero and ushort max");
        AIActor actor=new AIActor();actor.transform.position=new Vector3(0,0,7);
        c.Dying(0,actor);
        c.ReplayEnemyDeathVisuals(new EnemyState{actor=actor,wireId=0},null);
        Check(Near(c.particlesAt.x,2.4f)&&Near(c.particlesAt.y,4.2f)&&Near(c.particlesAt.z,7),"replay copied position before death particles");
        c.Tick(2);Check(c.corpseDyingSamplesApplied==1,"no repeated dying snap");
        c.HandleCorpseState(State(0,-31,57));
        Check(c.corpseDyingSamplesApplied==2&&Near(actor.transform.position.x,-3.1f),"dying newer packet");
        actor.transform.position=new Vector3(8,8,7);
        Time.unscaledTime=7.8f;
        Check(c.BuildNativeCorpse(actor,null,"fixture",0,null),"native builder registration");
        GameObject follower=c.corpseObjects[0];
        Check(Near(follower.transform.position.x,-3.1f)&&Near(follower.transform.position.y,5.7f)
            &&Near(follower.transform.position.z,7),"latest position survives animation and trigger");
        Check(follower.debris.triggers==1&&follower.debris.clears==1&&follower.debris.velocity.sqrMagnitude==0
            &&Near(follower.debris.m_currentPosition.y,5.2f)&&follower.debris.specRigidbody.resets==1,"velocity, debris depth and rigid body");
        Check(!c.pendingCorpsePositions.ContainsKey(0)&&Near(c.corpseKickOrigin[0].x,-3.1f),"consume on native registration");
        GameObject direct=new GameObject();c.RegisterCorpseFollower(65535,direct);
        Check(Near(direct.transform.position.x,-1.4f)&&c.pendingCorpsePositions.Count==0,"direct registration");
        c.HandleCorpseState(State(1,85,9));
        AIActor manual=new AIActor();c.Dying(1,manual);c.Tick(1);
        Check(Near(manual.transform.position.x,8.5f),"manual dying body tick fallback");
        c.HandleCorpseState(State(2,85,9));c.myFloor++;
        GameObject nextFloor=new GameObject();c.RegisterCorpseFollower(2,nextFloor);
        Check(nextFloor.debris.clears==0&&!c.pendingCorpsePositions.ContainsKey(2),"same entity different floor");
        c.Tick(1);Check(c.pendingCorpsePositions.Count==0,"stale floor swept");
        c.HandleCorpseState(State(3,23,8));Time.unscaledTime+=8.1f;
        c.RegisterCorpseFollower(3,nextFloor);
        Check(nextFloor.debris.clears==0&&c.pendingCorpsePositions.Count==0,"expired before registration");
        c.HandleCorpseState(State(4,40,0));Time.unscaledTime+=8.1f;c.Tick(1);
        Check(c.pendingCorpsePositions.Count==0,"expired without registration");
        c.HandleCorpseState(State(5,31,22));c.HandleCorpseRemove(Removal(5));
        Check(c.pendingCorpsePositions.Count==0,"remove before registration clears cache");
        c.HandleCorpseState(State(6,11,0));c.ResetCorpseState("session");
        Check(c.pendingCorpsePositions.Count==0&&c.corpseFollowers.Count==0,"reset drops pending and followers");
        c.HandleCorpseState(State(7,11,0));c.sessionStarted=false;c.Tick(1);
        Check(c.pendingCorpsePositions.Count==0,"disconnect with only pending entries");
    }

    static void Kicks(){
        EtgMultiplayerPlugin h=Host(),c=new EtgMultiplayerPlugin();
        GameObject body=h.Bind(3,0),copy=new GameObject();
        Sink sink=c.Connect(16,h);
        c.RegisterCorpseFollower(3,copy);
        Time.unscaledTime=.4f;copy.transform.position=new Vector3(.48f,0,0);c.TickCorpseSync(.016f);
        Time.unscaledTime=.42f;c.TickCorpseSync(.02f);
        Time.unscaledTime=.64f;c.TickCorpseSync(.22f);
        Check(c.corpseKickPeak.ContainsKey(3)&&sink.attempts==0,"stationary displacement cannot race pending peak");
        Time.unscaledTime=.66f;c.TickCorpseSync(.02f);
        Check(sink.attempts==1&&sink.kickX==300&&body.debris.applies==1&&Near(body.debris.velocity.x,30),
            "one original impulse reaches host, not slow equivalent");
        Time.unscaledTime=.68f;copy.transform.position=new Vector3(.48f,.4f,0);c.TickCorpseSync(.02f);
        Time.unscaledTime=.95f;c.TickCorpseSync(.27f);
        Check(sink.attempts==1&&c.corpseKickPeak.ContainsKey(3),"repeat interval rechecked at peak send");
        c.HandleCorpseState(State(3,21,17));
        Check(!c.corpseKickPeak.ContainsKey(3)&&!c.corpseKickPeakUntil.ContainsKey(3),"alignment cancels held peak and deadline");
        Time.unscaledTime=1.6f;c.TickCorpseSync(.016f);
        Check(sink.attempts==1&&!c.corpseKickPeak.ContainsKey(3),"authority correction not mistaken for fresh push");
        Check(sink.offers==2&&sink.queries==1&&h.corpseDeliveries[1].sequenced&&h.corpseKicksReceived==1,
            "bound offers and quiet refresh reach the host without replaying the impulse");
        copy.transform.position=new Vector3(3.1f,1.7f,0);Time.unscaledTime=1.62f;c.TickCorpseSync(.02f);
        Time.unscaledTime=1.7f;c.HandleCorpseState(State(3,24,16));
        Time.unscaledTime=1.95f;c.TickCorpseSync(.25f);
        Time.unscaledTime=2.2f;c.TickCorpseSync(.25f);
        Check(sink.attempts==1&&body.debris.applies==1,"alignment in peak window no delayed impulse");
        copy.transform.position=new Vector3(2.8f,1.6f,0);Time.unscaledTime=2.6f;c.TickCorpseSync(.4f);
        Check(sink.attempts==2&&sink.kickX==4&&body.debris.applies==2,"slow fallback still works when no peak");
        Time.unscaledTime=2.7f;c.TickCorpseSync(.1f);
        Check(sink.attempts==2,"slow repeat blocked");
        c.HandleCorpseState(State(3,0,0));
        copy.transform.position=new Vector3(.5f,0,0);Time.unscaledTime=2.85f;c.TickCorpseSync(.016f);
        Check(!c.corpseKickPeak.ContainsKey(3)&&sink.attempts==2,"no capture or fallback during quiet guard");
        c.HandleCorpseState(State(3,0,0));
        Time.unscaledTime=3.4f;copy.transform.position=new Vector3(.6f,0,0);c.TickCorpseSync(.02f);
        // Isolate the send-time quiet predicate even if the capture has already happened.
        c.corpseFollowerAlignedAt[3]=3.5f;Time.unscaledTime=3.7f;c.TickCorpseSync(.3f);
        Check(sink.attempts==2,"quiet interval rechecked before sending held peak");
        c.HandleCorpseState(State(3,0,0));
        Time.unscaledTime=4.1f;copy.transform.position=new Vector3(.6f,0,0);c.TickCorpseSync(.02f);
        sink.result=SendResult.WouldBlock;Time.unscaledTime=4.4f;c.TickCorpseSync(.3f);
        Check(sink.attempts==3&&sink.accepted==2&&c.corpseKickPeak.ContainsKey(3),"refused peak not downgraded");
        sink.result=SendResult.Sent;Time.unscaledTime=4.91f;c.TickCorpseSync(.51f);
        Check(sink.attempts==4&&sink.kickX==300&&body.debris.applies==3,"retry peak once after repeat gate");
        Time.unscaledTime=5.6f;c.TickCorpseSync(.69f);
        Check(sink.attempts==4&&body.debris.applies==3,"unchanged displacement is not a new slow push after cooldown");
        Time.unscaledTime=6.1f;copy.transform.position=new Vector3(1.0f,0,0);c.TickCorpseSync(.5f);
        Check(sink.attempts==5&&sink.kickX==3&&body.debris.applies==4,"fresh slow displacement measured from reported position");
        Time.unscaledTime=6.7f;c.TickCorpseSync(.6f);
        Check(sink.attempts==5,"one slow displacement is not another impulse after cooldown");
        Time.unscaledTime=6.72f;copy.transform.position=new Vector3(1.6f,0,0);c.TickCorpseSync(.02f);
        c.HandleCorpseRemove(Removal(3));
        Check(c.corpseKickPeak.Count==0&&c.corpseKickPeakUntil.Count==0&&c.corpseFollowers.Count==0
            &&c.corpseFollowerReportedAt.Count==0&&c.corpseFollowerLastPos.Count==0,"removed no future impulse");
    }

    const int N=8192;
    static long Fanout(){
        EtgMultiplayerPlugin h=Host();Sink one=h.Connect(1,null),two=h.Connect(2,null),three=h.Connect(3,null);
        for(ushort i=0;i<121;i++)h.Bind(i,i);
        long start=0;
        for(int i=-256;i<N;i++){
            if(i==0)start=GC.GetAllocatedBytesForCurrentThread();
            if((i&3)==0)
                for(int j=0;j<121;j++)StaticReferenceManager.AllCorpses[j].transform.position=new Vector3(j,i&4,0);
            two.result=(i&3)==1?SendResult.WouldBlock:SendResult.Sent;
            Time.unscaledTime+=.1f;h.TickCorpseSync(.1f);
        }
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        int expected=((N+256)/4)*3*121;
        Check(one.records==expected&&two.records==expected&&three.records==expected&&two.attempts>one.attempts,
            "warm fanout exercised 121 bodies, failures, retries and three targets");
        Check(bytes==0,"warm fanout allocations");
        Console.WriteLine("fanout warm={0} slots=3 bodies=121 batches=60+60+1 allocatedBytes={1}",N,bytes);
        return bytes;
    }
    static long ReceiveAndKick(){
        EtgMultiplayerPlugin h=Host(),c=new EtgMultiplayerPlugin();
        Sink sink=c.Connect(16,h);GameObject body=h.Bind(7,0),copy=new GameObject();
        byte[] data=State(7,0,0);AIActor actor=new AIActor();
        EnemyVfxDyingBody entry=new EnemyVfxDyingBody{actor=actor,until=float.MaxValue};
        long start=0;
        for(int i=-256;i<N;i++){
            if(i==0)start=GC.GetAllocatedBytesForCurrentThread();
            Time.unscaledTime=(i+256)*2;
            c.HandleCorpseState(data);
            c.enemyVfxDying[7]=entry;c.TickCorpseSync(.01f);
            c.RegisterCorpseFollower(7,copy);
            Time.unscaledTime+=.5f;copy.transform.position=new Vector3(.5f,0,0);
            c.TickCorpseSync(.025f);
            Time.unscaledTime+=.125f;c.TickCorpseSync(.125f);
            Time.unscaledTime+=.25f;c.TickCorpseSync(.25f);
            c.HandleCorpseState(data);
            Time.unscaledTime+=.5f;copy.transform.position=new Vector3(0,.5f,0);
            c.TickCorpseSync(.5f);
            c.ForgetCorpseFollower(7);c.enemyVfxDying.Remove(7);
        }
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(c.corpseDyingSamplesApplied==N+256&&sink.delivered==2*(N+256)&&body.debris.applies==sink.delivered,
            "warm pending, handoff, one peak and one distinct slow push");
        Check(bytes==0,"warm receive allocations");
        Console.WriteLine("pending+align+peak+slow+apply warm={0} allocatedBytes={1}",N,bytes);
        return bytes;
    }
    public static int Main(){
        TransportOpcodePolicy p;
        Check(WireProtocol.Revision==255&&WireProtocol.CompatibilityRevision==415&&CorpseStateSendLimit==60,"wire constants");
        Check(EtgMultiplayerTransportPolicy.TryGet(0x87,out p)&&p.Channel==ChannelId.State
            &&p.Delivery==DeliveryKind.UnreliableNoDelay,"replaceable state policy");
        Check(EtgMultiplayerTransportPolicy.TryGet(0x89,out p)&&p.Channel==ChannelId.Event
            &&p.Delivery==DeliveryKind.ReliableNoNagle,"kick event policy");
        Delivery();Batches();Early();Kicks();
        long bytes=Fanout()+ReceiveAndKick();
        Console.WriteLine("R29C {0} checks={1} failures={2} warm={3} allocatedBytes={4} wire={5} compat={6} nativeUnityExecution=false network=false",
            failures==0?"PASS":"FAIL",checks,failures,N,bytes,WireProtocol.Revision,WireProtocol.CompatibilityRevision);
        return failures==0?0:1;
    }
}
}
'@
)
$fw=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$scratch=Join-Path $env:TEMP ('.r29c-'+[guid]::NewGuid().ToString('N'))
$oldTemp,$oldTmp=$env:TEMP,$env:TMP
$created=(New-Item -Path $scratch -ItemType Directory).CreationTimeUtc
try {
    Plain $scratch
    $env:TEMP=$env:TMP=$scratch
    $cs=Join-Path $scratch 'CorpseProbe.cs'
    $exe=Join-Path $scratch 'CorpseProbe.exe'
    [IO.File]::WriteAllText($cs,($code -join [Environment]::NewLine),[Text.UTF8Encoding]::new($true))
    Plain $cs
    & "$fw\csc.exe" /nologo /noconfig /target:exe /langversion:5 /optimize+ /codepage:65001 /nowarn:0649,0414,0169 /r:"$fw\System.dll" /r:"$fw\System.Core.dll" "/out:$exe" $cs @units
    if($LASTEXITCODE){throw "C# 5 compile failed: $LASTEXITCODE"}
    Plain $exe
    & $exe
    if($LASTEXITCODE){throw "R29C failed: $LASTEXITCODE"}
} finally {
    $env:TEMP,$env:TMP=$oldTemp,$oldTmp
    Plain $scratch
    if((Get-Item -LiteralPath $scratch).CreationTimeUtc -ne $created){throw 'Scratch changed'}
    foreach($file in Get-ChildItem -LiteralPath $scratch -Force){
        if($file.Name -notin 'CorpseProbe.cs','CorpseProbe.exe'){throw "Unexpected artifact: $file"}
        Plain $file.FullName
        [IO.File]::Delete($file.FullName)
    }
    [IO.Directory]::Delete($scratch,$false)
}
