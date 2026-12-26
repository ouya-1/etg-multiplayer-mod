# W15-05: compile the current wire, visual, replication service and plugin adapters against in-memory native boundaries.
$ErrorActionPreference='Stop'
$src=Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
function Source([string]$leaf) {
    $f=@(Get-ChildItem -LiteralPath $src -Recurse -File -Filter $leaf)
    if($f.Count -ne 1){throw "Expected unique $leaf"}
    [IO.File]::ReadAllText($f[0].FullName)
}
$service=Source 'EtgMultiplayerPlayerCosmic.cs'
$hostText=Source 'EtgMultiplayerGhostEquipment.cs'
if($service -match 'partial\s+class\s+EtgMultiplayerPlugin' -or $service -notmatch 'internal static class PlayerCosmicReplication'){throw 'Cosmic owner did not exit'}
$start=$hostText.IndexOf('        private const byte MsgPlayerCosmic')
if($start -lt 0){throw 'Missing host adapters'}
$hostPart=$hostText.Substring($start)
$wire=(Source 'EtgMultiplayerPlayerCosmicWire.cs') -replace '(?m)^using [^;]+;', ''
$visual=(Source 'PlayerCosmicVisual.cs') -replace '(?m)^using [^;]+;', ''
$code="using System; using System.Runtime.InteropServices; using System.Text;" + [char]10 + $service + $wire + $visual
$code += @'
namespace UnityEngine {
 public class Texture{} public class Texture2D:Texture{}
 public class Shader{public string name;}
 public class Material {public Shader shader; public Texture held;public int writes;
 public bool HasProperty(string k){return k=="_EeveeTex";}public Texture GetTexture(string k){return held;}
 public void SetTexture(string k,Texture t){held=t;writes++;}}
 public class Renderer{public Material material=new Material();}
 public class GameObject{public object component;public T GetComponent<T>() where T:class{return component as T;}}
 public static class Time{public static float unscaledTime;}
}
public class tk2dBaseSprite{public Renderer renderer=new Renderer(); public bool usesOverrideMaterial;}
public enum PlayableCharacters { Pilot, Eevee }
public class CharacterAnimationRandomizer {
 public Texture2D CosmicTex=new Texture2D();
 public List<tk2dSpriteAnimation> AnimationLibraries=new List<tk2dSpriteAnimation>();
}
public class tk2dSpriteAnimationClip { public string name="run"; public int[] frames=new int[4]; }
public class tk2dSpriteAnimation {
 public tk2dSpriteAnimationClip clip=new tk2dSpriteAnimationClip();
 public tk2dSpriteAnimationClip GetClipByName(string name){ return clip.name==name ? clip : null; }
}
public class tk2dSpriteAnimator {
 public tk2dSpriteAnimation Library;
 public tk2dSpriteAnimationClip currentClip;
 public tk2dSpriteAnimationClip CurrentClip { get { return currentClip; } }
 public int CurrentFrame=2, previousFrame=2, events, draws;
 public void SetFrame(int frame, bool triggerEvent) {
    if(triggerEvent) events++;
    if(previousFrame!=frame) draws++;
    previousFrame=CurrentFrame=frame;
 }
}
public class PlayerController {
 public bool IsTemporaryEeveeForUnlock, PlayerIsRatTransformed;
 public tk2dBaseSprite sprite=new tk2dBaseSprite(); public Texture2D portalEeveeTex;
 public PlayableCharacters characterIdentity;
 public tk2dSpriteAnimator spriteAnimator=new tk2dSpriteAnimator();
 public tk2dSpriteAnimation OverrideAnimationLibrary;
 public CharacterAnimationRandomizer randomizer=new CharacterAnimationRandomizer();
 public string LocalShaderName { get {return GameOptions.SupportsStencil ? "Brave/PlayerShaderEevee" : "Brave/PlayerShaderNoStencil";} }
 public T GetComponent<T>() where T:class {return randomizer as T;}
}
public class ParadoxPortalController{public Texture2D CosmicTex;}
public static class BraveResources{public static GameObject prefab;public static int loads;public static GameObject Load(string s){if(s!="Global Prefabs/VFX_ParadoxPortal")throw new Exception(s);loads++;return prefab;}}
public class GameManager{public static GameManager Instance=new GameManager();public PlayerController PrimaryPlayer;}
public static class GameOptions{public static bool SupportsStencil=true;}
public static class ShaderCache {
 static readonly Dictionary<string,Shader> cache = new Dictionary<string,Shader>();
 public static Shader Acquire(string s) {
    if(!cache.ContainsKey(s)) cache.Add(s,new Shader{name=s});
    return cache[s];
 }
}
namespace EtgMultiplayer{
internal static class WireProtocol{internal const int Magic=123;}
public partial class EtgMultiplayerPlugin{
 internal sealed class Peer{internal bool remoteMetalSkin; internal int assignedSlot; internal uint originBinding;}
 private const float GameplayHeartbeatInterval=1f;private const byte ProtocolRevision=255;
 private bool sessionStarted=true,IsClient;private byte mySlot;private int hostFloorCounter=1;
 private struct PeerHandle {} private uint currentEnvelopeBinding;private PeerHandle manualPeer;private Peer target;
 private readonly Dictionary<int,GameObject> ghosts=new Dictionary<int,GameObject>();
 private readonly HashSet<int> ghostShips=new HashSet<int>();
 private readonly Dictionary<int,Shader> metalSkinOriginalShader=new Dictionary<int,Shader>();
 private bool LocalVitalsReady(){return true;}
 private Peer PlayerShotPeer(int slot){return target!=null && target.assignedSlot==slot?target:null;}
 private tk2dBaseSprite BodySpriteFor(int key,GameObject ghost){return (tk2dBaseSprite)ghost.component;}
 private int sends,relays; private void SendWorldPacket(byte[] p,PeerHandle peer){sends++;}
 private bool BroadcastWorldPacket(byte[] p){sends++;return true;}
 private void RelayWrappedPoseForOrigin(byte[] p,ushort floor,Peer peer){relays++;}
'@
$code += [char]10 + $hostPart + [char]10 + @'
namespace EtgMultiplayer{public partial class EtgMultiplayerPlugin{
 static int checks;
 static void Check(bool v,string why){checks++;if(!v)throw new Exception(why);}
 static byte[] Frame(byte slot,uint seq){return PlayerCosmicWire.Encode(new PlayerCosmicWire.Frame{Slot=slot,Sequence=seq,Flags=3,Shader=PlayerCosmicWire.EeveeShader},ProtocolRevision);}
 static void NativeEevee(bool client) {
    var plugin=new EtgMultiplayerPlugin{IsClient=client};
    var player=new PlayerController{characterIdentity=PlayableCharacters.Eevee};
    GameManager.Instance.PrimaryPlayer=player;
    var normal=new tk2dSpriteAnimation(); var rat=new tk2dSpriteAnimation();
    player.randomizer.AnimationLibraries.Add(normal);
    var anim=player.spriteAnimator; anim.Library=normal; anim.currentClip=normal.clip;
    var mat=player.sprite.renderer.material; mat.shader=ShaderCache.Acquire(player.LocalShaderName);
    plugin.TickPlayerCosmicSource();
    bool bound=mat.held==player.randomizer.CosmicTex && player.sprite.usesOverrideMaterial;
    player.OverrideAnimationLibrary=rat; player.PlayerIsRatTransformed=true;
    plugin.TickPlayerCosmicSource();
    Check(bound && anim.Library==rat && anim.CurrentClip==rat.clip,
        "native Eevee binding="+bound+", rat costume="+(anim.Library==rat));
    anim.Library=normal; // Native completion randomizes the library after every clip.
    plugin.TickPlayerCosmicSource();
    Check(anim.Library==rat && anim.CurrentFrame==2 && anim.draws==1 && anim.events==0,"hold rat without replay");
    var metal=mat.shader=ShaderCache.Acquire("Brave/ItemSpecific/MetalSkinShader");
    anim.Library=normal; // A final random draw can precede the item removal.
    player.OverrideAnimationLibrary=null; player.PlayerIsRatTransformed=false;
    plugin.TickPlayerCosmicSource();
    Check(anim.Library==normal && anim.CurrentClip==normal.clip && anim.draws==2 && anim.events==0,"restore original costume");
    Check(mat.shader==metal && mat.writes==1 && plugin.sends==0,"metal skin and temporary unlock traffic");
    mat.held=null; mat.shader=ShaderCache.Acquire(player.LocalShaderName); plugin.TickPlayerCosmicSource();
    Check(mat.held==player.randomizer.CosmicTex,"rebind after material reset");
    var ghost=new tk2dBaseSprite();
    PlayerCosmicReplication.BindEeveeBody(ghost,player,player.randomizer,true);
    Check(ghost.usesOverrideMaterial && ghost.renderer.material.held==player.randomizer.CosmicTex
        && ghost.renderer.material.shader.name==PlayerCosmicWire.EeveeShader,"replica body shader and native texture");
    GameOptions.SupportsStencil=false;
    PlayerCosmicReplication.BindEeveeBody(ghost,player,player.randomizer,true);
    Check(ghost.renderer.material.shader.name==PlayerCosmicWire.NoStencilShader,"replica no stencil");
    GameOptions.SupportsStencil=true;
 }
 public static int Run(){
 NativeEevee(false); NativeEevee(true);
 var p=new EtgMultiplayerPlugin();var q=new EtgMultiplayerPlugin();
 var canonical=new Texture2D();var foreign=new Texture2D(); BraveResources.prefab=new GameObject{component=new ParadoxPortalController{CosmicTex=canonical}};
 var player=new PlayerController{IsTemporaryEeveeForUnlock=true};GameManager.Instance.PrimaryPlayer=player;
 var mat=player.sprite.renderer.material;mat.shader=new Shader{name=PlayerCosmicWire.EeveeShader};
 Check(p.CapturePlayerCosmic(player).Flags==3 && player.portalEeveeTex==canonical && mat.held==canonical,"capture");
 Check(p.CapturePlayerCosmic(player).Flags==3 && mat.writes==1 && BraveResources.loads==1,"idempotence");
 player.portalEeveeTex=foreign;Check(p.CapturePlayerCosmic(player).Flags==0 && player.portalEeveeTex==foreign,"foreign root");
 player.portalEeveeTex=canonical;mat.held=foreign;Check(p.CapturePlayerCosmic(player).Flags==1 && mat.held==foreign && mat.writes==1,"foreign material");
 mat.held=canonical;p.TickPlayerCosmicSource();Time.unscaledTime=.9f;p.TickPlayerCosmicSource();
 Check(p.sends==1 && p.playerCosmicTailState.playerCosmicSequence==1,"quiet heartbeat");
 Time.unscaledTime=1f;p.TickPlayerCosmicSource();Check(p.sends==2 && p.playerCosmicTailState.playerCosmicSequence==2,"heartbeat boundary");
 var peer=new Peer{assignedSlot=2,originBinding=7};p.currentEnvelopeBinding=7;p.target=peer;
 p.HandlePlayerCosmicUplink(Frame(1,10),peer);Check(p.relays==0 && p.playerCosmicTailState.playerCosmicViews.Count==0,"wrong slot");
 p.currentEnvelopeBinding=6;p.HandlePlayerCosmicUplink(Frame(2,10),peer);Check(p.relays==0&&p.playerCosmicTailState.playerCosmicViews.Count==0,"wrong binding");
 p.currentEnvelopeBinding=7;p.HandlePlayerCosmicUplink(Frame(2,10),peer);var orig=p.playerCosmicTailState.playerCosmicViews[2];var frame=orig.Frame;
 Check(p.relays==1 && frame.Sequence==10,"valid uplink");
 p.ReceivePlayerCosmic(Frame(2,10));p.ReceivePlayerCosmic(Frame(2,9));Check(orig.Frame==frame,"old/equal frame");
 var body=new tk2dBaseSprite();var shader=new Shader{name="prior"};body.renderer.material.shader=shader;body.renderer.material.held=foreign;
 p.ghosts[2]=new GameObject{component=body};p.TickPlayerCosmicBodies();Check(body.renderer.material.held==canonical && body.renderer.material.shader!=shader,"body applied");
 p.target=new Peer{assignedSlot=2,originBinding=8};p.currentEnvelopeBinding=8;p.ReceivePlayerCosmic(Frame(2,1));
 Check(body.renderer.material.held==foreign && body.renderer.material.shader==shader && p.playerCosmicTailState.playerCosmicViews[2]!=orig && p.playerCosmicTailState.playerCosmicViews[2].Frame.Sequence==1,"rebind clears visual and sequence");
 p.ClearPlayerCosmic();Check(p.playerCosmicTailState.playerCosmicViews.Count==0 && p.playerCosmicTailState.playerCosmicLast==null && p.playerCosmicTailState.playerCosmicSequence==2,"session clear preserves sequence");
 Check(q.playerCosmicTailState.playerCosmicSequence==0 && q.playerCosmicTexture==null,"per-instance texture/sequence");
 return checks;}}}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649'
$n=[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
Write-Output "W15-05 PASS: $n C#5 checks"
