#requires -Version 7.0
# #607. Use the actual pose sampler, packet/flag writer, history, costume and complete ghost driver.
# The animator records unsafe calls before throwing so DriveGhostAnimation's catch cannot hide one.
$ErrorActionPreference = 'Stop'
$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
$sourceFiles = @(Get-EtgmSourceFile $src)
function Source([string]$unit) {
    $hits = $sourceFiles.Where({ $_.Name -ceq "EtgMultiplayer$unit.cs" })
    if ($hits.Count -ne 1) { throw "Expected one source for $unit, found $($hits.Count)" }
    [IO.File]::ReadAllText((Get-TestInputPlainItem $hits[0].FullName).FullName)
}
function Slice([string]$text,[string]$start,[string]$end) {
    $a=$text.IndexOf($start,[StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing $start" }
    $b=$text.IndexOf($end,$a+$start.Length,[StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing $end" }
    $text.Substring($a,$b-$a)
}
function Method($text,$name) {
    $m=[regex]::Matches($text,"(?ms)^        (?:public|internal|private) [^\r\n{]*?\b$name\(.*?^        }")
    if ($m.Count -ne 1) { throw "Expected one method: $name" }
    $m[0].Value
}
$heart = Source ModNetworkHeartbeat
$ui = Source ModPresentationUi
$session = Source Session
$hollow = Source HollowPresentation
$present = Source PlayerPresentation
$weapons = Source Weapons
$child = Source EnemyChildPlayback
$mod = Source Mod
$code = @(
    'using System; using System.Collections.Generic; using System.Runtime.InteropServices; using EtgMultiplayer;'
    'using Clip=tk2dSpriteAnimationClip; using Lib=tk2dSpriteAnimation; using Mode=tk2dSpriteAnimationClip.WrapMode;'
    $hollow
    foreach ($unit in 'SampleHistory','Playout','ProjectileWire','RoomFootprintWire','WeaponRefactorRules','LocalPoseRefsCore') {
        (Source $unit) -replace '(?m)^using [^;]+;', ''
    }
    'static class EnemyChildPlayback {'
    Method $child ReadFrame
    Method $child Seek
    '}'
@'
class tk2dSpriteAnimationClip {
    public enum WrapMode { Loop, LoopSection, PingPong, RandomFrame, Once }
    public Mode wrapMode; public string name; public int loopStart; public int[] frames; public float fps=10;
    public tk2dSpriteAnimationClip(string n,int count=8) { name=n; frames=count<0 ? null : new int[count]; }
}
class tk2dSpriteAnimation {
    readonly string label; public Clip[] clips; public static int nameReads;
    public string name {get{nameReads++;return label;}}
    public tk2dSpriteAnimation(string n,params Clip[] cs){label=n;clips=cs;}

}
class tk2dSpriteAnimator {
    public Lib Library; public Clip CurrentClip; public int DefaultClipId, plays, seeks, stops;
    public float clipTime; public bool playAutomatically=true, playing;
    public GameObject gameObject; public Transform transform;
    public static int unsafeCalls;
    static void Validate(Clip c){
        if(c==null || c.frames==null || c.frames.Length==0 ||
           (c.wrapMode==Mode.LoopSection && (c.loopStart<0 || c.loopStart>=c.frames.Length))) {
            unsafeCalls++;throw new DivideByZeroException();
        }
    }
    public int CurrentFrame {get{
        Validate(CurrentClip);
        int f=(int)clipTime;
        int start=CurrentClip.wrapMode==Mode.LoopSection ? CurrentClip.loopStart : 0;
        return f<start ? f : start+(f-start)%(CurrentClip.frames.Length-start);
    }}
    public void Stop(){stops++;playing=false;}
    public void ForceClearCurrentClip(){CurrentClip=null;}
    public void Play(Clip c,float t=0,float fps=0){
        Validate(c);plays++;CurrentClip=c;playing=true;
        clipTime=(int)(t*c.fps)%c.frames.Length;
    }
    public void SetFrame(int frame,bool fire){Validate(CurrentClip);seeks++;}
}
class Mathf {
    public static float Min(float a,float b){return Math.Min(a,b);}
    public static int Abs(int n){return Math.Abs(n);}
    public static int Clamp(int n,int lo,int hi){return Math.Min(hi,Math.Max(lo,n));}
}
class GameObject { public string name; public bool destroyed;public T GetComponentInChildren<T>(bool all){return default(T);} }
class Transform { public Transform parent; public string name; public Vector3 localPosition, localScale; }
struct Vector3 { public float x,y,z; public string ToString(string f){return "";} }
class Texture {public string name;}
class Shader {public string name;}
struct Vector4 { public float x,y,z,w; }
class Material {
    public string name; public Shader shader; public bool hasFlags; public Vector4 flags;
    public Vector4 GetVector(string s){if(s!="_SpecialFlags")throw new Exception(s);return flags;}
    public void SetVector(string s,Vector4 value){if(s!="_SpecialFlags")throw new Exception(s);flags=value;}
    public Texture GetTexture(string s){return null;} public void SetTexture(string s,Texture t){}
    public bool HasProperty(string s){return hasFlags && s=="_SpecialFlags";} public int GetInstanceID(){return 1;}
}
class Renderer {public bool isVisible;public Material sharedMaterial,material;}
namespace UnityEngine { internal static class Object {
    internal static void Destroy(GameObject go){go.destroyed=true;}
} }
class PlayerShotAfterImage {
    public tk2dBaseSprite source; public bool emitting; public GameObject gameObject=new GameObject();
    public static PlayerShotAfterImage CreateHollow(tk2dBaseSprite body){return new PlayerShotAfterImage{source=body};}
}
class tk2dBaseSprite {
    public tk2dSpriteAnimator animator=new tk2dSpriteAnimator();
    public Transform transform=new Transform(); public GameObject gameObject;
    public Renderer renderer; public int spriteId; public bool FlipX,usesOverrideMaterial;
    public T GetComponent<T>() {return (T)(object)animator;}
}
class PlayerController {
    public Lib OverrideAnimationLibrary; public bool PlayerIsRatTransformed,IsDarkSoulsHollow,UseArmorlessAnim,IsUsingAlternateCostume;
    public tk2dBaseSprite sprite=new tk2dBaseSprite();public tk2dSpriteAnimator spriteAnimator;
}
class PlayerSpaceshipController:PlayerController {}
class GameManager {public static GameManager Instance; public PlayerController PrimaryPlayer;}
class PickupObject {}
class RatBootsItem:PickupObject {public Lib RatAnimationLibrary;}
class BulletArmorItem:PickupObject {public Lib knightLibrary;}
class BankMaskItem:PickupObject {public Lib OverrideAnimLib;}
class PickupObjectDatabase {
    static readonly PickupObjectDatabase db=new PickupObjectDatabase();
    public static int reads;
    public static PickupObjectDatabase Instance {get{reads++;return db;}}
    public List<PickupObject> Objects=new List<PickupObject>();
}
static class Time {public static float unscaledTime=10;}
static class CompatShadowCharacter {public static bool IsCustomIdentity(int n){return n==99;}}
namespace EtgMultiplayer {
public class EtgMultiplayerPlugin {
    internal class Peer {
        public byte assignedSlot,charIdentity,presClip,presClipFlags,presFrame,presOverrideAnimKind,clipIndex,clipFlags,clipFrame;
        public byte remoteCorpseFlags,remoteOverrideAnimKind;public int remoteCorpseDeaths,remoteCorpseFloor;
        public bool remoteHollow,presFlip; public float ghostFrameNudgeAt,presSprX;
        public ushort remoteGunId,remoteGunAngle;public Vector3 remoteGunOffset;
        public PositionSampleHistory history=new PositionSampleHistory();
        public PlayoutHistory playoutHistory=new PlayoutHistory();public PlayoutClock playoutClock=new PlayoutClock();
    }
    class GhostBody {
        public tk2dSpriteAnimator animator=new tk2dSpriteAnimator();
        public tk2dBaseSprite animatorSprite=new tk2dBaseSprite();
    }
    GhostBody body=new GhostBody();
    GhostBody GhostBodyFor(int k,GameObject g){return body;}
    Dictionary<int,GhostCostume> ghostCostumes=new Dictionary<int,GhostCostume>();
    HashSet<int> ghostShips=new HashSet<int>();
    Dictionary<int,Texture> shipPalettes=new Dictionary<int,Texture>();
    Dictionary<int,Shader> shipShaders=new Dictionary<int,Shader>();
    bool loggedPlayerStructure=true,localDowned;
    class Vitals {public int deaths=12;} Vitals localVitals=new Vitals();
    float ghostPokeLogAt,ghostShipLogAt;int drawn;
    void ApplyRemoteOverrideColor(Peer p,tk2dBaseSprite spr){drawn++;}
    void ApplyGhostShipRotation(Peer p,tk2dBaseSprite spr,bool b){}
    void LogBoth(string text){}
    Lib PilotPoseLibrary;
    bool GhostWantsShip(){return false;}
    const int PacketSize=24;
    const byte ProtocolRevision=255;
    const ushort NoRemoteGun=0xffff;
    EtgMultiplayerPlugin weaponsState { get { return this; } }
    long remoteGunFooterMisses,secondaryFooterMisses;
    Dictionary<int,byte> remoteSecondarySamples=new Dictionary<int,byte>();
    ushort FromWireGunId(ushort id){return id;}
    void ObservePrimary(Peer peer,ushort floor){}
    void DisposeRemoteSecondaryGunVisual(int slot,string reason){}
    const uint Magic=0; const byte MsgPlayerState=1;
'@
    [regex]::Matches($mod,'private const byte Flag(?:FlipX|AltCostume|PilotPose) = [^;]+;').Value
    [regex]::Match($mod,'private const int PlayerStatePacketSize = [^;]+;').Value
    Slice $weapons 'private const int WeaponSecondaryBlockSize' 'private const int WeaponSecondaryOffset'
    Method $weapons WeaponFooterValid
    # Keep the real revision check, bad-footer return and presentation ingestion; omit gun rendering.
    Slice $weapons 'private void IngestWeaponFooter(Peer peer, byte[] data)' 'peer.remoteGunSprite = BitConverter'
    '}'
    Slice $heart 'private readonly LocalPoseRefsCore localPoseRefs' 'private void TickSend('
    Method $heart BuildPlayerStatePacket
    Slice $present 'internal const int DeathPresentationOffset' '        // Reason bits.'
    $count = [regex]::Matches($present,'internal const int PresReasonCount = [^;]+;')
    $state = [regex]::Matches($present,'(?ms)^    internal sealed class RemotePresentation\s*\{.*?^    \}')
    if ($count.Count -ne 1 -or $state.Count -ne 1) { throw 'Expected real presentation state and reason-count owner' }
    $count[0].Value
    $state[0].Value.Replace('PlayerPresentationRuntime.PresReasonCount','PresReasonCount')
    Method $session FeedPlayout
    $ghostParts = @([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Source GhostExploration)).
        GetRoot().Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })
    if ($ghostParts.Count -ne 1) { throw 'Expected GhostExploration adapter owner' }
    foreach ($name in 'WriteDeathPresentation','IngestDeathPresentation','ResolveOverrideAnimationLibrary','PlayablePoseClip','PoseClipIndexByName','ClassifyOverrideAnimationLibrary') {
        $attachment = @($ghostParts[0].Members | Where-Object { $_.Identifier.ValueText -ceq $name })
        if ($attachment.Count -ne 1) { throw "Missing/ambiguous ghost footer adapter: $name" }
        $attachment[0].ToString()
    }
    $costume = [regex]::Matches((Source CorpsePresentation),'(?ms)^        internal sealed class GhostCostume\s*\{.*?^        \}')
    if ($costume.Count -ne 1) { throw 'Expected current ghost costume state' }
    $costume[0].Value
    # Keep the real NetworkPresentationUi bodies and nudge/costume fields.
    # The projected host references the same local engine doubles used by this fixture.
    $uiType = @([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($ui).GetRoot().Members[0].Members |
        Where-Object { $_.Identifier.ValueText -ceq 'NetworkPresentationUi' })
    if ($uiType.Count -ne 1) { throw 'Expected NetworkPresentationUi owner' }
    foreach ($name in 'GhostFrameNudgeSeconds','ghostFrameNudges','costumeSwaps','NamedPoseClip','ApplyRemoteCostume','InstallCostume','DriveGhostAnimation') {
        $member = @($uiType[0].Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        })
        if ($member.Count -ne 1) { throw "Missing/ambiguous NetworkPresentationUi.$name" }
        $member[0].ToString().Replace('EtgMultiplayerPlugin.NetworkUiHost host, ', '').
            Replace('EtgMultiplayerPlugin.NetworkUiHost.', '').Replace('host.', '').
            Replace('(host, p,', '(p,').Replace('NetworkPresentationUi.InstallCostume(', 'InstallCostume(')
    }
    'byte[] Send(PlayerController pc,byte slot,int character,byte[] buffer=null) {'
    'byte clipIdx=0,frameIdx=0,flags=0;tk2dBaseSprite ps=pc.sprite;'
    Slice $heart 'localPoseOverrideKind = OverrideAnimNone;' '                    try'
    Slice $heart 'if (pc.IsUsingAlternateCostume)' '// #646'
    Slice $heart 'tk2dSpriteAnimator pa = localPoseRefs.ResolveAnimator(ps);' '                        if (ps != null)'
    'byte[] b=BuildPlayerStatePacket(slot,new Vector3(),flags,clipIdx,frameIdx,128,7,1,1,buffer);'
    'b[WeaponFooterOffset]=ProtocolRevision;WriteDeathPresentation(b,pc);return b;}'
    'void Select(Peer p,float at,bool buffered){ if(buffered){PlayoutFrame shown;float x,y;bool extra;'
    'Check(p.playoutHistory.Sample(at,out x,out y,out shown,out extra),"history");'
    Slice $ui 'p.presClip = shown.clip;' 'p.presFlip ='
    '}else{'
    Slice $ui 'p.presClip = p.clipIndex;' 'p.presFlip ='
    '}}'
@'
    int checks;
    void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
    void Feed(Peer p,byte[] data,uint seq,bool revision=false){
        IngestWeaponFooter(p,data);
        p.clipFlags=data[6];p.clipIndex=data[7];p.clipFrame=data[20];
        p.history.Add(0,0,seq*.1f,seq);
        FeedPlayout(p,data,new Vector3(),seq,seq*100,seq*.1f,revision);
    }
    void Drive(Peer p){
        int before=drawn;
        DriveGhostAnimation(p,p.assignedSlot,null);
        Check(tk2dSpriteAnimator.unsafeCalls==0 && drawn==before+1,"unsafe or swallowed drive");
    }
    void CheckPacket(byte[] b,int kind,int index,int frame){
        Check(b.Length==96 && DeathPresentationOffset==91 && b[7]==index && b[20]==frame &&
            (b[91]&0x60)==kind*32 && BitConverter.ToInt32(b,92)==12,"clip / kind / footer");
    }
    Lib normal=new Lib("base",new Clip("idle"),new Clip("run"),new Clip("wrong"));
    Lib alternate=new Lib("alt",new Clip("wrong"),new Clip("idle"),new Clip("run"));
    Lib mask=new Lib("bank",new Clip("idle"),new Clip("empty",0),new Clip("run"));
    void RoundTrip(byte slot){
        var pc=new PlayerController();var src=pc.sprite.animator;
        var p=new Peer{assignedSlot=slot};
        body=new GhostBody();var dst=body.animator;
        ghostCostumes[slot]=new GhostCostume{baseLibrary=normal,altLibrary=alternate};
        src.Library=normal;src.CurrentClip=normal.clips[1];src.clipTime=3;
        pc.OverrideAnimationLibrary=mask; // pickup before LateUpdate
        byte[] plain=Send(pc,slot,0);CheckPacket(plain,0,1,3);
        src.Library=mask; // held old CurrentClip, different index in the new array
        CheckPacket(Send(pc,slot,0),3,2,3);
        src.CurrentClip=mask.clips[2];
        byte[] on=Send(pc,slot,0);CheckPacket(on,3,2,3);
        pc.OverrideAnimationLibrary=null; // drop before LateUpdate
        byte[] pending=Send(pc,slot,0);CheckPacket(pending,3,2,3);
        src.Library=normal;src.CurrentClip=normal.clips[1];
        byte[] off=Send(pc,slot,0);CheckPacket(off,0,1,3);
        Feed(p,plain,1);Feed(p,on,2);
        Select(p,.05f,true);Drive(p);
        Check(dst.Library==normal && dst.CurrentClip==normal.clips[1] && dst.plays==1,"buffered pickup");
        Select(p,0,false);Drive(p);
        Check(dst.Library==mask && dst.CurrentClip==mask.clips[2] && dst.plays==2,"latest mask");
        Feed(p,pending,3);Feed(p,off,4);
        Select(p,.25f,true);Drive(p);
        Check(dst.Library==mask && dst.CurrentClip==mask.clips[2] && dst.plays==2,"buffered drop");
        Select(p,.32f,true);Drive(p);
        Check(dst.Library==normal && dst.CurrentClip==normal.clips[1] && dst.plays==3,"restore");
        Feed(p,on,4,true);Select(p,.32f,true);Drive(p);
        Check(dst.Library==mask && dst.CurrentClip==mask.clips[2] && p.playoutHistory.Count==4,"revision");
        pc.IsUsingAlternateCostume=true;src.Library=alternate;src.CurrentClip=alternate.clips[2];
        Feed(p,Send(pc,slot,0),5);Feed(p,off,6);Select(p,.45f,true);Drive(p);
        Check(dst.Library==alternate && dst.CurrentClip==alternate.clips[2],"historical alternate");
        PilotPoseLibrary=normal;pc.OverrideAnimationLibrary=mask;
        var pilot=Send(pc,slot,99);
        Check((pilot[6]&FlagPilotPose)!=0 && pilot[7]==1 && (pilot[91]&0x60)==0,"custom pending");
        p.charIdentity=99;Feed(p,pilot,7);Select(p,0,false);Drive(p);
        Check(dst.CurrentClip==alternate.clips[2],"pilot by name");
        src.Library=mask;src.CurrentClip=mask.clips[2];
        var customMask=Send(pc,slot,99);
        Check((customMask[6]&FlagPilotPose)==0 && customMask[7]==2 && (customMask[91]&0x60)==0x60,"custom mask");
    }
    void MissingTail(){
        var pc=new PlayerController();var src=pc.sprite.animator;
        src.Library=mask;src.CurrentClip=mask.clips[2];src.clipTime=2;
        byte[] on=Send(pc,1,0);
        src.Library=normal;src.CurrentClip=normal.clips[0];src.clipTime=7;
        byte[] off=Send(pc,1,0);
        CheckPacket(off,0,0,7);
        // Direct presentation seam: the outer full-packet validator can reject these even earlier.
        for(int length=PlayerStatePacketSize;length>=DeathPresentationOffset;length--){
            var p=new Peer{assignedSlot=1};
            body=new GhostBody();var dst=body.animator;
            Feed(p,on,1);Select(p,0,false);Drive(p);
            var bad=new byte[length];Array.Copy(off,bad,length);
            if(length==PlayerStatePacketSize)bad[WeaponFooterOffset]--;
            Check(RoomFootprintWire.ValidPacket(bad),"valid pose prefix");
            long primary=remoteGunFooterMisses, secondary=secondaryFooterMisses;
            if(length==PlayerStatePacketSize)remoteSecondarySamples[p.assignedSlot]=1;
            Feed(p,bad,2);Select(p,0,false);DriveGhostAnimation(p,1,null);
            if(length==PlayerStatePacketSize)
                Check(remoteGunFooterMisses==primary+1 && secondaryFooterMisses==secondary+1
                    && p.remoteGunId==NoRemoteGun && !remoteSecondarySamples.ContainsKey(p.assignedSlot),
                    "invalid revision drops both guns and clears the secondary sample");
            else
                Check(remoteGunFooterMisses==primary && secondaryFooterMisses==secondary,
                    "missing presentation tail leaves the earlier weapon footer intact");
            Check(p.presOverrideAnimKind>3 && dst.Library==mask && dst.CurrentClip==mask.clips[2]
                && dst.plays==1 && dst.seeks==0,"incomplete latest pose must hold prior pair");
            Feed(p,off,3);Select(p,.15f,true);DriveGhostAnimation(p,1,null);
            Check(p.presOverrideAnimKind>3 && dst.Library==mask && dst.CurrentClip==mask.clips[2]
                && dst.plays==1 && dst.seeks==0,"buffered missing kind, even after a later complete pose");
            Select(p,.21f,true);Drive(p);
            Check(dst.Library==normal&&dst.CurrentClip==normal.clips[0]&&dst.plays==2,"valid base after gap");
            Feed(p,bad,3,true);Select(p,.21f,true);DriveGhostAnimation(p,1,null);
            Check(p.presOverrideAnimKind>3&&dst.plays==2&&p.playoutHistory.Count==3,"missing revision");
            Feed(p,on,3,true);Select(p,.21f,true);Drive(p);
            Check(dst.Library==mask&&dst.CurrentClip==mask.clips[2]&&dst.plays==3,"valid revision");
        }
    }
    void LibraryCache(List<PickupObject> db){
        var rat=new Lib("rat");
        db.Add(new RatBootsItem{RatAnimationLibrary=rat});
        int before=PickupObjectDatabase.reads;
        Check(ResolveOverrideAnimationLibrary(1)==rat&&PickupObjectDatabase.reads==before+1,"resolve rat");
        for(int i=0;i<1000;i++)ResolveOverrideAnimationLibrary(1);
        Check(PickupObjectDatabase.reads==before+1,"cached rat must not rescan for missing siblings");
        Check(ResolveOverrideAnimationLibrary(3)==null,"missing mask");
        int misses=PickupObjectDatabase.reads;
        for(int i=0;i<1000;i++)ResolveOverrideAnimationLibrary(3);
        Check(PickupObjectDatabase.reads==misses,"missing kind is throttled");
        Time.unscaledTime+=.5f;
        var knight=new Lib("knight");
        db.Add(new BulletArmorItem{knightLibrary=knight});
        Check(ResolveOverrideAnimationLibrary(2)==knight,"mask miss must not delay knight lookup");
        var pc=new PlayerController();pc.sprite.animator.Library=pc.OverrideAnimationLibrary=mask;
        pc.sprite.animator.CurrentClip=mask.clips[2];
        var packet=Send(pc,1,0);CheckPacket(packet,3,2,0);
        int names=Lib.nameReads;
        for(int i=0;i<1000;i++)Send(pc,1,0,packet);
        Check(Lib.nameReads==names,"do not refetch native library name every send during cooldown");
        pc.OverrideAnimationLibrary=null;
        CheckPacket(Send(pc,1,0,packet),3,2,0); // source still masked while a database miss is throttled
        pc.sprite.animator.Library=normal;pc.sprite.animator.CurrentClip=normal.clips[1];
        Send(pc,1,0,packet);int reads=PickupObjectDatabase.reads;
        for(int i=0;i<10000;i++){Time.unscaledTime+=.002f;Send(pc,1,0,packet);}
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<100000;i++){Time.unscaledTime+=.002f;Send(pc,1,0,packet);}
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        Console.WriteLine("Plain library with missing mask, 100000 reused sends: {0} B, additional DB reads={1}",bytes,PickupObjectDatabase.reads-reads);
        Check(bytes==0&&PickupObjectDatabase.reads==reads,"no repeated ordinary-pose scan");
        CheckPacket(packet,0,1,0);
        db.Add(new BankMaskItem{OverrideAnimLib=mask});
        Check(ResolveOverrideAnimationLibrary(3)==mask&&PickupObjectDatabase.reads==reads+1,"late-loaded mask");
        Time.unscaledTime+=2;
        Check(ResolveOverrideAnimationLibrary(3)==mask&&PickupObjectDatabase.reads==reads+1,"resolved beyond cooldown");
    }
    void InvalidClips(){
        var p=new Peer{assignedSlot=1,presOverrideAnimKind=3,presClip=1,presFrame=6};
        body=new GhostBody();var dst=body.animator;
        foreach(Clip bad in new Clip[]{ null,new Clip("empty",0),new Clip("null",-1),
            new Clip("section",4){wrapMode=Mode.LoopSection,loopStart=4},
            new Clip("section",4){wrapMode=Mode.LoopSection,loopStart=5},
            new Clip("section",4){wrapMode=Mode.LoopSection,loopStart=-1} }){
            mask.clips[1]=bad;dst.CurrentClip=bad;Drive(p);
            Check(dst.Library==mask && dst.CurrentClip==mask.clips[0],"safe idle");
            dst.CurrentClip=mask.clips[2];int plays=dst.plays;Drive(p);
            Check(dst.CurrentClip==mask.clips[2] && dst.plays==plays,"hold valid");
            var pc=new PlayerController();pc.sprite.animator.Library=mask;pc.sprite.animator.CurrentClip=bad;
            CheckPacket(Send(pc,1,0),3,0,0);
        }
        var actor=new PlayerController();var src=actor.sprite.animator;
        src.Library=alternate;src.CurrentClip=new Clip("absent");src.clipTime=5;
        CheckPacket(Send(actor,1,0),0,1,0); // idle isn't necessarily slot zero
        src.Library=mask;mask.clips[1]=null;src.CurrentClip=normal.clips[1];
        CheckPacket(Send(actor,1,0),3,2,5); // map by name across a null slot
        p.presClip=250;Drive(p);Check(dst.CurrentClip==mask.clips[2],"out of range");
        mask.clips[1]=new Clip("valid",7){wrapMode=Mode.LoopSection,loopStart=2};
        p.presClip=1;Drive(p);Check(dst.CurrentClip==mask.clips[1],"valid LoopSection");
        dst.clipTime=0;Drive(p);Check(dst.seeks==1 && dst.CurrentFrame==6,"seek head and image");
        int playsBefore=dst.plays;
        PickupObjectDatabase.Instance.Objects.RemoveAll(delegate(PickupObject item){return item is BankMaskItem;});
        Time.unscaledTime+=2;
        var cache=typeof(HollowPosePresentation).GetField("cachedPaydayMaskAnimLibrary",
            System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic);
        cache.SetValue(null,null);p.presClip=2;DriveGhostAnimation(p,1,null);
        Check(dst.plays==playsBefore && dst.CurrentClip==mask.clips[1],"missing library must not index old one");
        cache.SetValue(null,mask);
        ghostShips.Add(1);p.presOverrideAnimKind=0;p.presClip=0;
        var ship=new Lib("ship",new Clip("fire",0),new Clip("idle_e"));
        ghostCostumes[1].baseLibrary=ship;Drive(p);Check(dst.CurrentClip==ship.clips[1],"ship fallback");
        ship.clips[1]=new Clip("idle_e",0);dst.CurrentClip=ship.clips[0];Time.unscaledTime+=6;Drive(p);
        Check(dst.CurrentClip==null && !dst.playing && tk2dSpriteAnimator.unsafeCalls==0,"no playable ship / log");
    }
    void HollowFooterAndSurface(){
        var packet=new byte[PlayerStatePacketSize];packet[22]=0xef;packet[23]=0xcd;
        var pc=new PlayerSpaceshipController{IsDarkSoulsHollow=true,UseArmorlessAnim=true,IsUsingAlternateCostume=true};
        localDowned=true;localPoseOverrideKind=3;localVitals.deaths=-123;
        WriteDeathPresentation(packet,pc);
        var p=new Peer();IngestDeathPresentation(p,packet);
        Check(packet[91]==0x7f && p.remoteCorpseFlags==0x7f && p.remoteHollow && p.remoteOverrideAnimKind==3
            && p.remoteCorpseDeaths==-123 && p.remoteCorpseFloor==0xcdef,"five-byte flags, deaths, floor");
        foreach(var bad in new byte[][]{null,new byte[95],new byte[97]}){
            p.remoteOverrideAnimKind=2;IngestDeathPresentation(p,bad);
            Check(p.remoteOverrideAnimKind==PlayoutFrame.UnknownOverrideAnimKind && p.remoteHollow
                && p.remoteCorpseFlags==0x7f && p.remoteCorpseDeaths==-123 && p.remoteCorpseFloor==0xcdef,
                "bad length changes only override kind");
        }
        WriteDeathPresentation(packet,null);
        Check(packet[91]==0 && BitConverter.ToInt32(packet,92)==-123,"absent player still writes deaths");

        var state=new RemotePresentation();
        var a=new Material{hasFlags=true,flags=new Vector4{x=2,z=.25f,w=4}};
        var b=new Material{hasFlags=true,flags=new Vector4{x=6,z=-.5f,w=8}};
        var sprite=new tk2dBaseSprite{renderer=new Renderer{material=a}};
        ApplyRemoteHollowPresentation(state,sprite,true,true);
        var trail=state.hollowTrail;
        Check(sprite.usesOverrideMaterial && trail.source==sprite && trail.emitting && state.hollowMaterial==a
            && state.hollowShaderFlag==.25f && a.flags.z==1,"apply and remember old material flag");
        ApplyRemoteHollowPresentation(state,sprite,true,false);
        Check(state.hollowTrail==trail && !trail.emitting && state.hollowShaderFlag==.25f,"hide without replacing trail");
        sprite.renderer.material=b;ApplyRemoteHollowPresentation(state,sprite,true,true);
        Check(a.flags.x==2 && a.flags.z==.25f && a.flags.w==4 && state.hollowShaderFlag==-.5f
            && b.flags.z==1 && state.hollowTrail==trail && trail.emitting,"restore old material on swap");
        ApplyRemoteHollowPresentation(state,sprite,false,true);
        Check(b.flags.z==-.5f && state.hollowMaterial==null && !trail.emitting,"clear hollow without hiding body");
        var other=new tk2dBaseSprite{renderer=new Renderer{material=b}};
        ApplyRemoteHollowPresentation(state,other,true,true);
        var next=state.hollowTrail;
        Check(trail.gameObject.destroyed && next!=trail && next.source==other && next.emitting,"replace trail on body swap");
        ReleaseRemoteHollowPresentation(state);
        Check(b.flags.x==6 && b.flags.z==-.5f && b.flags.w==8 && state.hollowMaterial==null
            && next.gameObject.destroyed && state.hollowTrail==null,"release restores original flag and destroys trail");
    }
    public static string Verify(){
        var t=new EtgMultiplayerPlugin();
        var db=PickupObjectDatabase.Instance.Objects;
        t.LibraryCache(db);
        t.RoundTrip(0);t.RoundTrip(1);t.MissingTail();t.InvalidClips();t.HollowFooterAndSurface();
        return "CLOWN_MASK PASS checks="+t.checks+" failures=0 unsafeCalls="+tk2dSpriteAnimator.unsafeCalls+
            " C#5 in-memory, native=false";
    }
} }
'@
) -join [Environment]::NewLine
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
[EtgMultiplayer.EtgMultiplayerPlugin]::Verify()
