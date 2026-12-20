#requires -Version 7
# W18-03: compile the current presentation, its real plugin adapters and the preceding
# implementation against the same in-memory engine/transport observations. No native I/O.
using namespace Microsoft.CodeAnalysis
using namespace Microsoft.CodeAnalysis.CSharp
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$baseline = '214feb739b29827f3142f7563c1ae54fa8b07e12'
$names = 'src/Gameplay/ItemsAndOther/UI/EtgMultiplayerNames.cs'
$shadow = 'src/Presentation/EtgMultiplayerShadowPlayer.cs'
function ReadUnit([string]$path) { [IO.File]::ReadAllText((Join-Path $root $path)) }
function Prior([string]$path) {
    $rows = git --no-optional-locks -C $root cat-file blob ($baseline + ':' + $path)
    if ($LASTEXITCODE) { throw "Missing W18 baseline: $path" }
    $rows -join [char]10
}
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$options = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
function Tree([string]$text, [string]$name) {
    $t = [CSharpSyntaxTree]::ParseText($text,$options,$name)
    $errors = @($t.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
    $t
}
function Member($type,[string]$name) {
    $hit = @($type.Members | Where-Object {
        $_.Identifier.ValueText -ceq $name -or $name -cin @($_.Declaration.Variables.Identifier.ValueText)
    })
    if ($hit.Count -ne 1) { throw "Expected one $($type.Identifier).$name, got $($hit.Count)" }
    $hit[0]
}
function TypeAt([string]$path,[string]$name) {
    $unit = (Tree (ReadUnit $path) $path).GetRoot()
    $hit = @($unit.Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($hit.Count -ne 1) { throw "Expected one top-level $name in $path" }
    $hit[0]
}
function Compact($node) { $node.DescendantTokens().Text -join '' }
$before = Prior $names
$current = ReadUnit $names
$oldShadow = (Tree (Prior $shadow) $shadow).GetRoot()
$newShadow = (Tree (ReadUnit $shadow) $shadow).GetRoot()
$oldNames = (Tree $before $names).GetRoot()
$newNames = (Tree $current $names).GetRoot()
$domain = $newNames.Members[0].Members
if ($domain.Count -ne 1 -or $domain[0].Identifier.ValueText -cne 'PlayerNamePresentation' -or
    $domain[0].Modifiers.ToString() -cne 'internal static' -or $newNames.Members[0].Name.ToString() -cne 'EtgMultiplayer' -or
    (($newNames.Usings.ToString() -replace '\r','') -cne ($oldNames.Usings.ToString() -replace '\r',''))) {
    throw 'Names must have exactly one standalone static service; original usings must stay intact'
}
if ((Compact $newShadow) -notmatch 'partialclassEtgMultiplayerPlugin:PlayerOutlines.IView' -or
    ($newShadow.Usings.ToString() -replace '\r','') -cne ($oldShadow.Usings.ToString() -replace '\r','')) {
    throw 'Lost outline interface or original shadow imports'
}
$oldPart = $oldShadow.Members[0].Members[0]
$newPart = $newShadow.Members[0].Members[0]
# Preserve every existing ShadowPlayer member and its order, including every Harmony entry.
$addedCount = $newPart.Members.Count - $oldPart.Members.Count
if ($addedCount -le 0) { throw 'Missing plugin adapters' }
for ($i=0; $i -lt $oldPart.Members.Count; $i++) {
    if ((Compact $newPart.Members[$addedCount+$i]) -cne (Compact $oldPart.Members[$i])) { throw "Original shadow member changed: $i" }
}
# Selecting the actual syntax nodes keeps unrelated shadow/gun code out of the runtime double.
$adapter = (($newPart.Members | Select-Object -First $addedCount | ForEach-Object { $_.ToString() }) -join [char]10)
$adapter = 'using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin : PlayerOutlines.IView {' + $adapter + '} }'
$proto = TypeAt 'src/Networking/EtgMultiplayerProtocol.cs' 'WireProtocol'
$mod = TypeAt 'src/Runtime/EtgMultiplayerMod.cs' 'EtgMultiplayerPlugin'
$id = TypeAt 'src/Session/EtgMultiplayerSessionAuthorityAccess.cs' 'EtgMultiplayerPlugin'
$identityFlow = TypeAt 'src/Session/EtgMultiplayerIdentity.cs' 'ParticipantIdentityFlow'
$life = TypeAt 'src/Session/EtgMultiplayerLifecycle.cs' 'EtgMultiplayerPlugin'
$hud = TypeAt 'src/Presentation/EtgMultiplayerHud.cs' 'TeamHudPresentation'
$hudAdapter = TypeAt 'src/Gameplay/ItemsAndOther/UI/EtgMultiplayerMinimapDockDrop.cs' 'EtgMultiplayerPlugin'
$guard = TypeAt 'src/Gameplay/ItemsAndOther/UI/EtgMultiplayerBackgroundInputGuard.cs' 'EtgMultiplayerPlugin'
$access = Member (TypeAt 'src/Gameplay/ItemsAndOther/Items/EtgMultiplayerActiveEffectFeedback.cs' 'EtgMultiplayerPlugin') 'PlayerPacketAccess'
$pluginDependencies = @(
    foreach ($name in 'Magic','MaxPeers','RemoteOverrideColorId') { (Member $mod $name).ToString() }
    (Member $id 'ProtocolRevision').ToString()
    (Member $life 'RescueRadius').ToString()
    (Member $life 'CoopHudRects').ToString()
    (Member $hudAdapter 'SlotColor').ToString()
    (Member $guard 'DrawWaitOverlay').ToString()
    'internal static class PlayerPacketAccess {'
    (Member $access 'MsgPlayerName').ToString()
    (Member $access 'Name').ToString()
    '}'
)
$constants = (('Revision','CompatibilityRevision','Magic','MaxPeers' | ForEach-Object { (Member $proto $_).ToString() }) -join [char]10)
$shared = @(
    'using UnityEngine; namespace EtgMultiplayer { internal static class TeamHudPresentation {' + (Member $hud 'SlotColor').ToString() + '} }'
    'namespace EtgMultiplayer { public static class WireProtocol {' + $constants + '} internal sealed class ParticipantIdentityFlow { ' +
        (Member $identityFlow 'ProtocolRevision').ToString() + '} }'
    'using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin : ReconnectWait.IHost {' + ($pluginDependencies -join [char]10) + '} }'
    (ReadUnit 'src/Gameplay/ItemsAndOther/UI/EtgMultiplayerOutlines.cs')
    (ReadUnit 'src/Networking/EtgMultiplayerPacketSlice.cs')
)
$native = @'
using System;
using UnityEngine;
namespace UnityEngine {
    public class Object { public bool Destroyed; public static void Destroy(Object item){ item.Destroyed=true; } }
    public struct Color {
        public float r,g,b,a;
        public Color(float r,float g,float b,float a=1f){this.r=r;this.g=g;this.b=b;this.a=a;}
        public static bool operator ==(Color x,Color y){return x.r==y.r && x.g==y.g && x.b==y.b && x.a==y.a;}
        public static bool operator !=(Color x,Color y){return !(x==y);}
        public override bool Equals(object other){return other is Color && this==(Color)other;}
        public override int GetHashCode(){return r.GetHashCode();}
    }
    public struct Vector2 {
        public float x,y; public Vector2(float x,float y){this.x=x;this.y=y;}
        public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2(a.x-b.x,a.y-b.y);}
        public float sqrMagnitude {get{return x*x+y*y;}}
    }
    public struct Rect {
        public float x,y,width,height;
        public Rect(float x,float y,float w,float h){this.x=x;this.y=y;width=w;height=h;}
        public float xMax {get{return x+width;}} public float yMax {get{return y+height;}}
    }
    public static class Mathf {
        public static float Min(float a,float b){return Math.Min(a,b);}
        public static float Max(float a,float b){return Math.Max(a,b);}
        public static int Max(int a,int b){return Math.Max(a,b);}
        public static int RoundToInt(float f){return (int)Math.Round(f);}
        public static float Clamp(float a,float b,float c){return Min(Max(a,b),c);}
    }
    public static class Screen { public static int width=1280,height=720; }
    public class Camera {}
    public class Shader {
        public string name="Brave/Internal/SinglePassOutline";
        public static int PropertyToID(string name){return name=="_OverrideColor"?37:-1;}
    }
    public class Material : Object {
        public Shader shader=new Shader();public Color color;
        public bool HasProperty(int id){return id==37;}
        public void SetColor(int id,Color value){if(id!=37)throw new Exception("color id");color=value;}
        public Color GetColor(int id){if(id!=37)throw new Exception("color id");return color;}
    }
    public class Renderer { public bool enabled=true; public Material sharedMaterial=new Material(); }
    public class GameObject : Object {}
    public class Transform {
        public Transform parent,child; public tk2dBaseSprite sprite;
        public int childCount{get{return child==null?0:1;}}
        public Transform GetChild(int i){if(i!=0)throw new Exception("child");return child;}
        public T GetComponent<T>() where T:class {return sprite as T;}
        public Transform Find(string path){return path=="BraveOutlineSprite"?child:null;}
    }
    public static class Time {
        public static float Now;
        public static int Reads;
        public static float unscaledTime {get{Reads++;return Now;}}
    }
}
public class tk2dBaseSprite {
    public bool IsOutlineSprite,IsBraveOutlineSprite;public Transform transform=new Transform();
    public Renderer renderer=new Renderer();public GameObject gameObject=new GameObject();
    public event Action<tk2dBaseSprite> SpriteChanged;
    public tk2dBaseSprite(){transform.sprite=this;}
    public void DetachRenderer(tk2dBaseSprite child){if(transform.child==child.transform)transform.child=null;}
}
static class SpriteOutlineManager {
    internal enum OutlineType { NORMAL }
    internal static void HandleSpriteChanged(tk2dBaseSprite body){}
    internal static void AddOutlineToSprite(tk2dBaseSprite body,Color c,float dz,float cutoff,OutlineType type){
        if(dz!=0.1f||cutoff!=0||body.transform.child!=null)throw new Exception("unsafe native add");
        var child=new tk2dBaseSprite{IsOutlineSprite=true,IsBraveOutlineSprite=true};
        child.renderer.sharedMaterial.color=c;
        child.transform.parent=body.transform;body.transform.child=child.transform;
        body.SpriteChanged+=HandleSpriteChanged;
    }
}
enum PlayableCharacters { Pilot,Eevee }
enum PlayerInputState { AllInput,None }
enum ColliderType { HitBox }
class Body { internal Vector2 Center; internal Vector2 GetUnitCenter(ColliderType type){return Center;} }
class HealthHaver {
    public bool m_isFlashing; public Color Cached;
    public void UpdateCachedOutlineColor(Material m,Color c){Cached=c;}
}
class PlayerController {
    public tk2dBaseSprite sprite=new tk2dBaseSprite(); public PlayableCharacters characterIdentity;
    public Color outlineColor=new Color(.1f,.2f,.3f);public HealthHaver healthHaver=new HealthHaver();
    public bool OverrideColorOverridden,IsInputOverridden;public PlayerInputState CurrentInputState;
    public Body specRigidbody=new Body();
}
class MainCamera {public Camera Camera=new Camera();}
class GameManager {
    public static bool HasInstance=true;public static GameManager Instance=new GameManager();
    public bool IsLoadingLevel,IsPaused;public PlayerController PrimaryPlayer=new PlayerController();
    public MainCamera MainCameraController=new MainCamera();
}
namespace EtgMultiplayer {
    // These names bind the two OS APIs in both unmodified source trees to our inert inputs.
    static class Registry {
        public static string PerUser,Machine;public static int Reads;
        public static object GetValue(string where,string key,object fallback){Reads++;return where.Contains("CURRENT_USER")?PerUser:Machine;}
    }
    static class File {
        public static string[] Lines;public static bool Throw;public static string LastPath;
        public static bool Exists(string path){LastPath=path;return Lines!=null;}
        public static string[] ReadAllLines(string path){if(Throw)throw new Exception("fake file error");return Lines;}
    }
    static class UiSkin {
        public static int Banners,Buttons,Tips; public static string Text,Click;public static float ClickAt;
        public static Rect Last,Banner;public static Color Tint;public static int Font;
        public static void Reset(float now){Banners=Buttons=Tips=0;Text=Click=null;Time.Now=now;Time.Reads=0;}
        public static Rect BannerRect(float center,float y,float w,float h){return new Rect(center-w/2,y,w,h);}
        public static void DrawBanner(Rect r,string s,int font){Banners++;Banner=r;Text=s;Font=font;}
        public static bool DrawButton(Rect r,string s,int font){
            Buttons++;Last=r;if(s!=Click)return false;Time.Now=ClickAt;return true;
        }
        public static void DrawTip(Rect r,string s,int font){Tips++;Last=r;Text=s;Font=font;}
        public static void DrawTip(Rect r,string s,int font,Color tint){DrawTip(r,s,font);Tint=tint;}
    }
    class ReconnectWait {
        public interface IHost {bool DrawWaitOverlay(ReconnectWait wait);}
        public int Slot=1;public void Clear(IHost host){Slot=0;}
        public void PauseFor(IHost host,object who,byte slot,int f){Slot=slot;}
    }
}
'@
$fixture = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;
namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin {
    static EtgMultiplayerPlugin Instance;
    class Peer {public int assignedSlot,handle;public float lastRx;}
    class CoopLife {public bool downed;}
    class Flag {public bool Value;}
    class Marker {public int Count;public void Mark(){Count++;}}
    enum LinkState { Idle,Connected }
    readonly Dictionary<int,Peer> peers=new Dictionary<int,Peer>(),remotePlayers=new Dictionary<int,Peer>(),participants=new Dictionary<int,Peer>();
    readonly Dictionary<int,CoopLife> coopLives=new Dictionary<int,CoopLife>();
    readonly Dictionary<int,Vector2> anchors=new Dictionary<int,Vector2>();
    readonly HashSet<int> reserved=new HashSet<int>();
    readonly List<byte[]> direct=new List<byte[]>(),broadcast=new List<byte[]>();
    readonly List<string> log=new List<string>();
    Flag cfgHighlightSelf,cfgHighlightTeammates;
    readonly Marker playerOutlineColdFrameMarker=new Marker();
    bool IsClient,hosting,sessionStarted,settlementVisible,localDowned,settlementPending,settlementFinalized,panelOpen;
    byte mySlot;int boundPort=-1,manualPeer=73,leaves,currentFloorDescriptor=1;
    LinkState link;static bool chinese;float scale=1f;
    static bool project=true;static int projections;static Camera projectedWith;
    void LogBoth(string msg){log.Add(msg);}
    void SendWorldPacket(byte[] packet,int target){if(target!=73)throw new Exception("wrong peer");direct.Add(packet);}
    void BroadcastWorldPacket(byte[] packet){broadcast.Add(packet);}
    bool ParticipantSlotReserved(int slot){return reserved.Contains(slot);}
    int ParticipantForSlot(int slot){return slot;}
    bool TryCoopAnchor(int slot,out Vector2 v){return anchors.TryGetValue(slot,out v);}
    float HudScale(){return scale;}
    static string MenuText(string en,string zh){return chinese?zh:en;}
    static bool WorldToHud(Camera c,Vector2 world,out Vector2 hud){projections++;projectedWith=c;hud=new Vector2(400+world.x,350+world.y);return project;}
    static Rect CameraHudRect(Camera c){return new Rect(0,0,1280,720);}
    void LeaveMultiplayerToMainMenu(){if(!noticeClickBlockClock.IsBlocked(Time.Now))throw new Exception("clock armed too late");leaves++;}
    bool IsBlockingOverlayUiOpen(){return false;}int ActiveReconnectWaitFloor(){return 1;}
    static bool NativeFloorReady(int n){return n>0;}void BroadcastRoster(){}

    static int checks,shapePairs,accepted,negative;
    static void Check(bool yes,string label){checks++;if(!yes)throw new Exception(label);}
    static byte[] Raw(int slot,params byte[] payload){
        byte[] packet=new byte[8+payload.Length];packet[4]=0x82;packet[5]=(byte)slot;
        packet[6]=(byte)payload.Length;packet[7]=255;Array.Copy(payload,0,packet,8,payload.Length);return packet;
    }
    static void VerifyPersonaAndWire(){
        var a=Instance=new EtgMultiplayerPlugin();a.boundPort=123;
        Registry.PerUser=null;Registry.Machine=null;a.InitializePlayerName();
        Check(a.localPlayerName=="Player-123"&&a.log[0]=="Player display name: Player-123"&&Registry.Reads==2,"port fallback");
        a.boundPort=0;a.InitializePlayerName();Check(a.localPlayerName=="Player","plain fallback");
        Registry.Machine="mock";File.Lines=new string[]{"{","\"AccountName\" \"a\"","\"PersonaName\" \"recent\"","\"Timestamp\" \"9999\"","}",
            "{","\"AccountName\" \"older\"","\"PersonaName\" \"  chosen\tname  \"","\"AutoLogin\" \"1\"","\"Timestamp\" \"1\"","}",
            "{","\"AccountName\" \"another\"","\"AutoLogin\" \"1\"","}"};
        a.InitializePlayerName();Check(a.localPlayerName=="chosenname"&&File.LastPath.EndsWith("loginusers.vdf"),"first automatic account wins");
        Registry.PerUser="fakeuser";int reads=Registry.Reads;
        File.Lines=new string[]{"{","\"AccountName\" \"one\"","\"Timestamp\" \"1\"","}","{","\"AccountName\" \"two\"","\"Timestamp\" \"2\"","}"};
        Check(LoadSteamPersonaName()=="two"&&Registry.Reads==reads+1,"latest account fallback");
        File.Throw=true;Check(LoadSteamPersonaName()==null,"unreadable VDF");File.Throw=false;
        Check(SplitVdfLine("\"unterminated")==null&&SplitVdfLine("a \"k\" \"v\" \"extra\"")[1]=="v","VDF token limits");
        Check(SanitizePlayerName(null)==null&&SanitizePlayerName("")==""&&SanitizePlayerName(" \n\t\r ")=="","invalid display text");
        string x=new string('x',20),face="\ud83d\ude00";
        foreach(string name in new string[]{null," \tA\r\n ","一二三四五六七八九",x+face,x+"a"+face,"Q\ud800"}){
            string expected=name==null?"":(name==" \tA\r\n "?"A":(name.Length==9?"一二三四五六七八":
                (name==x+"a"+face?x+"a":(name=="Q\ud800"?"Q\ufffd":name))));
            a.IsClient=true;a.mySlot=3;a.localPlayerName=name;byte[] p=a.BuildPlayerNamePacket();
            Check(p[0]==0x45&&p[1]==0x54&&p[2]==0x47&&p[3]==0x4d&&p[4]==0x82&&p[5]==3&&p[7]==255,"wire header");
            Check(p[6]==Encoding.UTF8.GetByteCount(expected)&&p.Length==8+p[6]&&Encoding.UTF8.GetString(p,8,p[6])==expected,"UTF8 truncation/replacement");
        }
        a.IsClient=false;Check(a.BuildPlayerNamePacket()[5]==0,"host emits slot zero");
        Check(ProtocolRevision==255&&WireProtocol.CompatibilityRevision==410&&PlayerNameMaxBytes==24&&MsgPlayerName==PlayerPacketAccess.MsgPlayerName&&MsgPlayerName==0x82,"wire constants");
        byte[] pad=new byte[]{1,1,1,1,1,1};NamesWrite32(pad,1,0x12345678u);
        Check(BitConverter.ToString(pad)=="01-78-56-34-12-01","word offset");
        bool ex=false;try{NamesWrite32(null,0,1);}catch(ArgumentNullException e){ex=e.ParamName=="destinationArray";}Check(ex,"null destination");
        ex=false;try{NamesWrite32(pad,-1,1);}catch(ArgumentOutOfRangeException e){ex=e.ParamName=="destinationIndex";}Check(ex,"negative offset");
        ex=false;try{NamesWrite32(pad,3,1);}catch(ArgumentException){ex=true;}Check(ex&&pad[5]==1,"short destination");
        Check(!a.IsCompletePlayerNamePacket(null)&&!IsCompletePlayerNamePacketSlice(default(PacketSlice)),"null shape");
        for(int payload=0;payload<=25;payload++)
        for(int delta=-1;delta<=1;delta++)
        for(int slot=0;slot<=5;slot++)
        for(int rev=254;rev<=255;rev++){
            byte[] p=Raw(slot,new byte[payload]);p[6]=unchecked((byte)(payload+delta));p[7]=(byte)rev;
            byte[] outer=new byte[p.Length+8];for(int j=0;j<outer.Length;j++)outer[j]=0xed;Array.Copy(p,0,outer,3,p.Length);
            bool ok=delta==0&&payload<=24&&slot<=4&&rev==255;
            bool whole=a.IsCompletePlayerNamePacket(p),slice=IsCompletePlayerNamePacketSlice(new PacketSlice(outer,3,p.Length));
            Check(whole==ok&&slice==ok&&PlayerPacketAccess.Name(outer,3,p.Length)==ok,"whole/slice shape "+payload+"/"+delta+"/"+slot+"/"+rev);
            shapePairs++;if(ok)accepted++;else negative++;
        }
        for(int n=0;n<8;n++)Check(!a.IsCompletePlayerNamePacket(new byte[n]),"short header");
        Instance=null;Check(!PlayerPacketAccess.Name(Raw(0),0,8),"external route requires instance");
    }
    static void VerifyExchange(){
        var a=Instance=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();
        a.localPlayerName="Host";b.localPlayerName="Client";a.hosting=true;b.IsClient=true;b.mySlot=2;
        a.TickPlayerName(1);a.HandlePlayerNamePacket(Raw(0));Check(a.broadcast.Count==0&&!a.playerNameAnnounced,"inactive session");
        a.sessionStarted=b.sessionStarted=true;
        a.TickPlayerName(0);a.TickPlayerName(.75f);b.TickPlayerName(0);
        Check(a.broadcast.Count==1&&a.playerNameSendTimer==.25f&&b.direct.Count==1&&b.playerNameSendTimer==1f,"independent cadence");
        a.TickPlayerName(.25f);Check(a.broadcast.Count==2&&b.broadcast.Count==0&&b.direct[0][5]==2,"exact resend boundary & route");
        a.ClearPlayerNames();a.localPlayerName="";a.TickPlayerName(2);Check(a.playerNameSendTimer==0,"no name does not consume timer");a.localPlayerName="Host";
        b.mySlot=0;b.ClearPlayerNames();b.TickPlayerName(0);Check(b.direct.Count==1&&b.playerNameSendTimer==1f,"unassigned client does not send");b.mySlot=2;
        a.HandlePlayerNamePacket(Raw(0));Check(a.playerNameAnnounced&&!b.playerNameAnnounced&&a.playerNames.Count==0,"self ack including zero length");
        b.HandlePlayerNamePacket(Raw(2,0xff));Check(b.playerNameAnnounced&&b.playerNames.Count==0,"client self ack skips decode");
        byte[] p=Raw(2,32,0xc3,40,0xff,9,13,10,32);int sent=a.broadcast.Count,logged=a.log.Count;
        a.HandlePlayerNamePacket(p);a.HandlePlayerNamePacket(p);
        Check(a.playerNames[2]=="\ufffd(\ufffd"&&a.log.Count==logged+1&&a.log[logged]=="Slot 2 display name: \ufffd(\ufffd","malformed UTF8 and dedup log");
        Check(a.broadcast.Count==sent+2&&ReferenceEquals(p,a.broadcast[sent])&&ReferenceEquals(p,a.broadcast[sent+1]),"duplicates relay original bytes");
        a.HandlePlayerNamePacket(Raw(2));a.HandlePlayerNamePacket(Raw(2,9,13,32));a.HandlePlayerNamePacket(new byte[7]);
        Check(a.broadcast.Count==sent+2&&a.log.Count==logged+1,"empty/whitespace/invalid lengths are silent");
        b.HandlePlayerNamePacket(Raw(1,65));a.hosting=false;a.HandlePlayerNamePacket(Raw(1,66));
        Check(b.playerNames[1]=="A"&&a.playerNames[1]=="B"&&b.broadcast.Count==0&&a.broadcast.Count==sent+2,"client/not hosting: record without relay");
        a.playerNames[0]="Stale";Check(a.DisplayName(0)=="Host"&&b.DisplayName(2)=="Client","local name wins");
        a.localPlayerName="";Check(a.DisplayName(0)=="Stale"&&a.DisplayName(3)=="P4"&&a.DisplayName(4)=="P5"&&a.DisplayName(-1)=="P0","maps and slot fallbacks");
        var book=a.playerNames;a.localPlayerName="Host";b.TickPlayerName(.5f);a.ClearPlayerNames();
        Check(ReferenceEquals(book,a.playerNames)&&book.Count==0&&a.localPlayerName=="Host"&&!a.playerNameAnnounced&&a.playerNameSendTimer==0,"clear exact fields");
        Check(b.playerNameAnnounced&&b.playerNames.Count==1&&b.playerNameSendTimer==.5f,"other owner untouched");
    }
    static void VerifyNotices(){
        var a=Instance=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();GameManager gm=GameManager.Instance=new GameManager();
        a.hosting=b.hosting=true;a.sessionStarted=b.sessionStarted=true;a.localPlayerName="Host";
        a.playerNames[1]="One";a.playerNames[2]="Two";a.playerNames[3]="Three";
        a.peers[20]=new Peer{assignedSlot=1,lastRx=2.5f};a.reserved.Add(1);a.reserved.Add(2);a.reserved.Add(3);a.reserved.Add(0);b.reserved.Add(1);
        Check(!a.WaitingForReconnect(1)&&a.WaitingForReconnect(2),"present peer at grace overrides reservation");
        a.peers[20].lastRx=2.5001f;Check(a.WaitingForReconnect(1),"strictly past reconnect grace");
        a.IsClient=true;a.mySlot=1;Check(!a.WaitingForReconnect(2),"client ignores host reservations");
        a.remotePlayers[2]=new Peer{lastRx=2.5f};Check(!a.WaitingForReconnect(2),"client grace equality");
        a.remotePlayers[2].lastRx=2.51f;Check(a.WaitingForReconnect(2),"client late remote");
        a.IsClient=false;a.scale=2;gm.IsPaused=true;
        UiSkin.Reset(1);a.DrawNotices();
        Check(UiSkin.Banners==1&&UiSkin.Buttons==0&&UiSkin.Banner.width==920&&UiSkin.Banner.height==152&&UiSkin.Font==28,"paused geometry and no exit");
        Check(UiSkin.Text=="Waiting for One, Two & Three to reconnect...\n(They can rejoin without restarting)","slot order, punctuation, self excluded");
        chinese=true;Check(a.BuildDisconnectBanner(new List<int>{2}).StartsWith("正在等待 Two 重新连接"),"localized banner");chinese=false;
        gm.IsPaused=false;gm.IsLoadingLevel=true;UiSkin.Reset(1);a.DrawNotices();
        Check(UiSkin.Banners==0&&Time.Reads==0,"loading gate before clock");gm.IsLoadingLevel=false;a.settlementVisible=true;
        a.DrawNotices();Check(Time.Reads==0,"settlement gate");a.settlementVisible=false;
        GameManager.Instance=null;a.DrawNotices();Check(Time.Reads==0,"missing game gate");GameManager.Instance=gm;
        UiSkin.Reset(2);UiSkin.Click="Leave Session";UiSkin.ClickAt=5;a.DrawNotices();
        Check(a.leaves==1&&UiSkin.Banners==1&&UiSkin.Buttons==1&&Time.Reads==2&&UiSkin.Banner.height==212,"exit samples fresh click time");
        var wait=new ReconnectWait();UiSkin.Reset(5.99f);a.ClearPlayerNames();
        Check(!((ReconnectWait.IHost)a).DrawWaitOverlay(wait)&&UiSkin.Banners==0,"disconnect click blocks real reconnect overlay after clear");
        b.DrawNotices();Check(UiSkin.Banners==1&&b.leaves==0,"other instance is not blocked");
        UiSkin.Reset(6f);UiSkin.Click="Leave Session";UiSkin.ClickAt=8f;
        Check(((ReconnectWait.IHost)a).DrawWaitOverlay(wait)&&a.leaves==2,"equality admits reconnect click");
        UiSkin.Reset(8.999f);a.DrawNotices();Check(UiSkin.Banners==0&&Time.Reads==1,"reconnect click suppresses disconnect");
        UiSkin.Reset(9f);a.DrawNotices();Check(UiSkin.Banners==1&&!a.noticeClickBlockClock.IsBlocked(float.NaN),"strict one-second deadline");
    }
    static void VerifyRescue(){
        var a=new EtgMultiplayerPlugin();a.hosting=a.sessionStarted=true;
        var gm=GameManager.Instance=new GameManager();var player=gm.PrimaryPlayer;
        a.localDowned=true;player.IsInputOverridden=true;UiSkin.Reset(0);a.DrawRescueHints();
        Check(UiSkin.Tips==1&&UiSkin.Text.StartsWith("You are down")&&UiSkin.Tint==new Color(1,.55f,.4f)&&UiSkin.Last.y==590&&UiSkin.Last.width==460,"local downed hint before input gate");
        a.localDowned=false;UiSkin.Reset(0);a.DrawRescueHints();Check(UiSkin.Tips==0,"overridden input");
        player.IsInputOverridden=false;a.coopLives[0]=new CoopLife{downed=true};a.coopLives[1]=new CoopLife{downed=true};a.coopLives[2]=new CoopLife{downed=false};a.coopLives[3]=new CoopLife{downed=true};
        a.anchors[0]=new Vector2(1,1);a.anchors[1]=new Vector2(2.5f,0);a.anchors[2]=new Vector2(1,1);a.anchors[3]=new Vector2(2.501f,0);
        player.CurrentInputState=PlayerInputState.None;a.DrawRescueHints();Check(UiSkin.Tips==0,"restricted input");player.CurrentInputState=PlayerInputState.AllInput;
        a.settlementPending=true;a.DrawRescueHints();a.settlementPending=false;a.settlementFinalized=true;a.DrawRescueHints();a.settlementFinalized=false;a.panelOpen=true;a.DrawRescueHints();a.panelOpen=false;
        gm.IsPaused=true;a.DrawRescueHints();gm.IsPaused=false;
        Check(projections==0&&UiSkin.Tips==0,"busy/paused before anchor lookup");
        project=false;a.DrawRescueHints();Check(projections==1&&UiSkin.Tips==0&&projectedWith==gm.MainCameraController.Camera,"failed projection, range equality");
        project=true;gm.MainCameraController=null;a.DrawRescueHints();
        Check(UiSkin.Tips==1&&UiSkin.Text=="Hold interact to revive"&&projectedWith==null&&UiSkin.Last.width==220&&UiSkin.Last.height==26,"native hint geometry / null camera");
        a.anchors.Remove(1);a.DrawRescueHints();Check(UiSkin.Tips==1,"missing anchor excluded");
    }
    static void VerifyOutlines(){
        var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();var gm=GameManager.Instance=new GameManager();
        PlayerController player=gm.PrimaryPlayer;SpriteOutlineManager.AddOutlineToSprite(player.sprite,player.outlineColor,.1f,0,SpriteOutlineManager.OutlineType.NORMAL);
        var m=player.sprite.transform.child.sprite.renderer.sharedMaterial;
        a.cfgHighlightSelf=new Flag{Value=true};a.TickLocalOutline();Check(m.color==player.outlineColor,"host not hosting does not bind");
        a.hosting=true;a.TickLocalOutline();Color s0=SlotColor(0);
        Check(m.color==new Color(s0.r*.55f,s0.g*.55f,s0.b*.55f)&&a.playerOutlineColdFrameMarker.Count==1,"host local binds native outline");
        a.hosting=false;a.TickLocalOutline();Check(m.color==player.outlineColor,"host stop restores");
        a.IsClient=true;a.link=LinkState.Connected;a.mySlot=0;a.TickLocalOutline();Check(m.color==player.outlineColor,"unassigned client does not bind");
        a.mySlot=3;a.TickLocalOutline();Color s3=SlotColor(3);
        Check(m.color==new Color(s3.r*.55f,s3.g*.55f,s3.b*.55f),"connected client uses own slot");
        a.link=LinkState.Idle;a.TickLocalOutline();Check(m.color==player.outlineColor,"disconnection releases local");
        a.link=LinkState.Connected;a.TickLocalOutline();a.RestoreLocalOutline();Check(m.color==player.outlineColor&&player.sprite.transform.child!=null,"explicit restore retains borrowed native child");
        var remote=new tk2dBaseSprite();a.cfgHighlightTeammates=new Flag();a.EnsureRemoteOutline(2,remote,0);
        Check(a.outlineCreated==0&&remote.transform.child==null,"disabled remote binding");
        a.cfgHighlightTeammates.Value=true;a.EnsureRemoteOutline(2,remote,0);
        var rim=remote.transform.child.sprite;a.EnsureRemoteOutline(2,remote,0);a.SetRemoteOutlineVisible(2,false);
        Check(!rim.renderer.enabled&&a.outlineCreated==1&&a.outlineSpritesLive==1,"remote is reused and hidden");
        b.ReleaseRemoteOutline(2,"other",true);a.ReleaseRemoteOutline(-1,"orphan",true);Check(remote.transform.child!=null,"release isolates slot and owner");
        a.ReleaseRemoteOutline(2,"gone",true);
        Check(remote.transform.child==null&&rim.gameObject.Destroyed&&rim.renderer.sharedMaterial.Destroyed&&a.outlineSpritesLive==0&&a.DescribeOutlines().Contains(":rel1:"),"release owned child and material once");
        a.ReleaseRemoteOutline(2,"duplicate",true);Check(a.outlineSpritesLive==0,"repeat release no-op");
        var foreign=new tk2dBaseSprite();SpriteOutlineManager.AddOutlineToSprite(foreign,new Color(1,1,1),.1f,0,SpriteOutlineManager.OutlineType.NORMAL);
        a.EnsureRemoteOutline(1,foreign,0);a.ReleaseRemoteOutline(1,"foreign",true);Check(foreign.transform.child!=null&&!foreign.transform.child.sprite.gameObject.Destroyed,"foreign child never released");
        a.RecordOutlineCpu(.1f,true);a.RecordOutlineCpu(.3f,false);
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        foreach(string prop in new string[]{"outlineCreated","outlineSpritesLive","outlineCpuMs","outlineCpuCount","outlineCpuCursor","outlineFrames","outlineColdFrames"})
            Check(typeof(EtgMultiplayerPlugin).GetProperty(prop,flags).GetValue(a,null)!=null,"plugin probe "+prop);
        Check(typeof(EtgMultiplayerPlugin).GetMethod("DescribeOutlines",flags)!=null&&a.outlineCpuMs[0]==.1f&&a.outlineColdFrames==1&&a.outlineFrames==2&&a.outlineCpuCount==1&&a.outlineCpuCursor==1&&b.outlineFrames==0,"diagnostics remain per-owner");
        Check(typeof(EtgMultiplayerPlugin).GetField("playerNames",flags)!=null&&typeof(EtgMultiplayerPlugin).GetField("localPlayerName",flags)!=null&&a.outlineCpuMs!=b.outlineCpuMs,"name fields and separate sample storage");
    }
    public static string Run(){
        VerifyPersonaAndWire();VerifyExchange();VerifyNotices();VerifyRescue();VerifyOutlines();
        return checks+" checks; whole/slice pairs="+shapePairs+" allowed="+accepted+" rejected="+negative;
    }
}}
'@
$refs = [MetadataReference[]]@(
    foreach ($dll in ([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator) | Sort-Object -Unique)) {
        [MetadataReference]::CreateFromFile($dll)
    }
)
function RunVariant([string]$label, [string[]]$sources) {
    $i=0
    $trees = [SyntaxTree[]]@(foreach ($source in $sources) { Tree $source ($label + (++$i) + '.cs') })
    $settings=[CSharpCompilationOptions]::new([OutputKind]::DynamicallyLinkedLibrary).WithOptimizationLevel([OptimizationLevel]::Release)
    $compiler=[CSharpCompilation]::Create(('W1803_'+$label),$trees,$refs,$settings)
    $stream=[IO.MemoryStream]::new()
    try {
        $result=$compiler.Emit($stream)
        if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
        $dll=[Reflection.Assembly]::Load($stream.ToArray())
        $answer=$dll.GetType('EtgMultiplayer.EtgMultiplayerPlugin').GetMethod('Run').Invoke($null,$null)
        Write-Host "$label PASS (C#5, offline): $answer"
        $answer
    } finally { $stream.Dispose() }
}
$priorResult=RunVariant 'Baseline' ($shared + @($before,$native,$fixture))
$liveResult=RunVariant 'Current' ($shared + @($current,$adapter,$native,$fixture))
if ($priorResult -cne $liveResult) { throw 'Differential verification did not cover the same checks' }
"PASS #3038: wire 255 / compat 410, 0x82, 8+0..24 bytes. Real outlines and both notice overlays; no game, live Steam, or full plugin build."
