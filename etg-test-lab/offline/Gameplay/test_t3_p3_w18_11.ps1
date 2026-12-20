#requires -Version 7.0
# Compile the complete baseline/current child and the current real adapter in separate C# 5 source trees.
# Unity objects below model render state and deferred destruction. No game, build output or network.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(foreach ($file in Get-ChildItem -LiteralPath (Join-Path $PSHOME 'ref') -Filter '*.dll' -File) {
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($file.FullName)
})
function Read-Source($path) { [IO.File]::ReadAllText((Join-Path $root $path)) }
function Syntax([string]$s) { [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s, $parse) }
function Type-Of($file, $name, $field = '') {
    $nodes = @((Syntax (Read-Source $file)).GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
    })
    if ($field) { $nodes = @($nodes | Where-Object { $_.Members.Declaration.Variables.Identifier.ValueText -ccontains $field }) }
    if ($nodes.Count -ne 1) { throw "Expected exactly one $name in $file" }
    $nodes[0]
}
function Members($type, [string[]]$names) {
    $picked = foreach ($name in $names) {
        $hits = @($type.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
        if ($hits.Count -ne 1) { throw "Expected exactly one $($type.Identifier.ValueText).$name" }
        $hits[0].ToString()
    }
    $picked -join [Environment]::NewLine
}
function Compile([string[]]$sources) {
    $trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(foreach ($s in $sources) { Syntax $s })
    $opts = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
    $c = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(('GunChild_' + [guid]::NewGuid().ToString('N')), $trees, $refs, $opts)
    $stream = [IO.MemoryStream]::new()
    try {
        $r = $c.Emit($stream)
        if (!$r.Success) { throw (($r.Diagnostics | Where-Object Severity -eq 'Error') -join [Environment]::NewLine) }
        [Reflection.Assembly]::Load($stream.ToArray())
    } finally { $stream.Dispose() }
}
$child = 'src/Presentation/EtgMultiplayerGunChildPresentation.cs'
$big = 'src/Presentation/EtgMultiplayerBigShotgunPresentation.cs'
$base = '214feb739b29827f3142f7563c1ae54fa8b07e12'
$oldLines = & git --no-lazy-fetch --no-optional-locks -C $root show ($base + ':' + $child)
if ($LASTEXITCODE -ne 0) { throw "Missing offline baseline $base" }
$old = $oldLines -join [Environment]::NewLine
$flow = Read-Source $child
if ((Type-Of $child 'RemoteGunChildFlow').Modifiers.ToString() -cne 'internal static' -or $flow.Contains('partial class EtgMultiplayerPlugin')) { throw 'Child logic must be standalone' }
$follower = Type-Of $child 'EtgmRemoteGunChildFollower'
if ($follower.BaseList.Types[0].ToString() -cne 'MonoBehaviour' -or -not (Members $follower @('LateUpdate')).StartsWith('private void LateUpdate()')) { throw 'Unity callback moved' }

# Preserve the original compilation-unit imports and class header of the host; omit only unrelated BigShotgun members.
$hostFile = Read-Source $big
$plugin = Type-Of $big 'EtgMultiplayerPlugin'
$hostSource = $hostFile.Substring(0, $plugin.OpenBraceToken.Span.End) + [Environment]::NewLine +
    (Members $plugin @('remoteGunChildPresentations','GunChildPresentationTailState','gunChildTail','remoteGunChildAttached','remoteGunChildRetired',
      'remoteGunChildIneligible','remoteGunChildFailures','remoteGunChildTicks','GunChildPort','TickRemoteGunChildPresentation',
      'RetireRemoteGunChildPresentation','RetireAllRemoteGunChildPresentations','DescribeRemoteGunChild')) + '}}'

$weapons = Type-Of 'src/Gameplay/ItemsAndOther/Weapons/EtgMultiplayerWeapons.cs' 'EtgMultiplayerPlugin'
$state = Type-Of 'src/Gameplay/ItemsAndOther/Weapons/EtgMultiplayerWeaponsState.cs' 'EtgMultiplayerWeaponsState'
$lookup = Type-Of 'src/Presentation/EtgMultiplayerPlayerMeshes.cs' 'EtgMultiplayerPlugin'
$fx = Type-Of 'src/Presentation/EtgMultiplayerWeaponNativeVfx.cs' 'EtgMultiplayerPlugin'
$visual = Type-Of 'src/Gameplay/ItemsAndOther/Weapons/EtgMultiplayerShooterContactCue.cs' 'RemoteGunVisual'
$peer = Type-Of 'src/Session/EtgMultiplayerModNetworkHeartbeat.cs' 'Peer'
$caps = Type-Of 'src/Runtime/EtgMultiplayerMod.cs' 'EtgMultiplayerPlugin' 'MaxPeers'
$binding = @"
using System; using System.Collections.Generic; using UnityEngine;
namespace EtgMultiplayer {
internal static class WireProtocol { $(Members (Type-Of 'src/Networking/EtgMultiplayerProtocol.cs' 'WireProtocol') @('MaxPeers')) }
internal sealed class EtgMultiplayerWeaponsState { $(Members $state @('remoteGunVisuals','gunVfxDropped','gunVfxLogs')) }
public partial class EtgMultiplayerPlugin {
$(Members $caps @('MaxPeers'))
$(Members $weapons @('weaponsState','NoRemoteGun','PhaseReload','PhaseThrownOut','FlagFireCaptured','FlagFinalPool','FlagCriticalPool','FlagShotCountMask','GunVfxEventsPerSample'))
$(Members $lookup @('WeaponOwnerForSlot'))
$(Members $fx @('GunTemplateFor','LogGunVfxFailure'))
$($visual.ToString())
internal sealed class RemoteWeaponDescriptor {}
internal sealed class Peer {
$(Members $peer @('assignedSlot','remoteGunId','remoteGunState','remotePhase','remoteOperationId','remoteOperationFlags','remoteMuzzleOverrideAddress'))
}
} }
"@

$native = @'
using System; using System.Collections.Generic; using UnityEngine;
namespace HarmonyLib {}
namespace UnityEngine {
    public class Object {
        public string name;
        public int destroyed;
        public static Component lastStripped;
        public static Object Instantiate(Object authored, Transform parent) {
            var clone = ((GameObject)authored).Copy();
            clone.transform.parent = parent; return clone;
        }
        public static void Destroy(Object value) {
            if (value == null) return;
            value.destroyed++;
            if (value is Component) lastStripped = (Component)value;
        }
    }
    public struct Vector3 {
        public float x,y,z;
        public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 one { get { return new Vector3(1,1,1); } }
    }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public static class Time { public static int frameCount; public static float unscaledTime; }
    public static class Mathf { public static float Abs(float f){ return Math.Abs(f); } }
    public static class Random { public static int Range(int lo,int hi){ if(lo>=hi)throw new Exception("bounds"); return lo; } }
    public class Component : Object {
        public GameObject gameObject; public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T:Component { return gameObject.GetComponent<T>(); }
    }
    public class Behaviour : Component { public bool enabled=true; }
    public class MonoBehaviour : Behaviour {}
    public class Renderer : Component { public bool enabled=true; }
    public class MeshFilter : Component {}
    public class ParticleSystemRenderer : Renderer {}
    public class ParticleSystem : Component {
        public int emitted; public bool isPlaying;
        public void Play(){isPlaying=true;} public void Emit(int n){emitted+=n;}
    }
    public class Transform : Component {
        public Vector3 localPosition,localScale=Vector3.one; public Quaternion localRotation;
        public readonly List<Transform> children=new List<Transform>(); private Transform owner;
        public Transform parent { get {return owner;} set {if(owner!=null)owner.children.Remove(this);owner=value;if(owner!=null)owner.children.Add(this);} }
    }
    public class GameObject : Object {
        readonly List<Component> parts=new List<Component>();
        public Transform transform; public bool activeSelf=true;
        public GameObject(string name) {this.name=name;transform=AddComponent<Transform>();}
        public void SetActive(bool value){activeSelf=value;}
        Component Add(Type type) {var c=(Component)Activator.CreateInstance(type,true);c.gameObject=this;parts.Add(c);return c;}
        public T AddComponent<T>() where T:Component {return (T)Add(typeof(T));}
        public T GetComponent<T>() where T:Component {
            foreach(var c in parts)if(c.destroyed==0 && c is T)return (T)c;return null;
        }
        void Gather<T>(List<T> all) where T:Component {
            foreach(var c in parts)if(c.destroyed==0 && c is T)all.Add((T)c);
            foreach(var t in transform.children)t.gameObject.Gather(all);
        }
        public T[] GetComponentsInChildren<T>(bool alsoInactive) where T:Component {var all=new List<T>();Gather(all);return all.ToArray();}
        public T GetComponentInChildren<T>(bool alsoInactive) where T:Component {var all=GetComponentsInChildren<T>(alsoInactive);return all.Length>0 ? all[0] : null;}
        public GameObject Copy() {
            var copy=new GameObject(name);copy.activeSelf=activeSelf;
            foreach(var p in parts) {
                if(p is Transform)continue;
                var c=copy.Add(p.GetType());
                if(p is tk2dSpriteAnimator)((tk2dSpriteAnimator)c).Library=((tk2dSpriteAnimator)p).Library;
                if(p is tk2dBaseSprite)((tk2dBaseSprite)c).Collection=((tk2dBaseSprite)p).Collection;
            }
            foreach(var t in transform.children)t.gameObject.Copy().transform.parent=copy.transform;
            return copy;
        }
    }
}
public class NativeKiller : MonoBehaviour {}
public class tk2dSpriteAttachPoint : MonoBehaviour {}
public class tk2dBaseSprite : MonoBehaviour {
    public bool FlipY; public tk2dSpriteCollectionData Collection;
    public Renderer renderer {get{return GetComponent<Renderer>();}}
}
public class tk2dSpriteCollectionData {}
public class tk2dSpriteAnimationFrame { public int spriteId; public tk2dSpriteCollectionData spriteCollection; }
public class tk2dSpriteAnimationClip {public string name;public tk2dSpriteAnimationFrame[] frames;}
public class tk2dSpriteAnimation {
    public readonly Dictionary<string,tk2dSpriteAnimationClip> clips=new Dictionary<string,tk2dSpriteAnimationClip>();
    public tk2dSpriteAnimationClip GetClipByName(string s){tk2dSpriteAnimationClip clip;return clips.TryGetValue(s,out clip)?clip:null;}
    public void Clip(string s,tk2dSpriteCollectionData atlas,params int[] ids){
        var f=new tk2dSpriteAnimationFrame[ids.Length];for(int i=0;i<ids.Length;i++)f[i]=new tk2dSpriteAnimationFrame{spriteId=ids[i],spriteCollection=atlas};
        clips[s]=new tk2dSpriteAnimationClip{name=s,frames=f};
    }
}
public class tk2dSpriteAnimator : MonoBehaviour {
    public tk2dSpriteAnimation Library; public string playing;
    public tk2dBaseSprite sprite {get{return GetComponent<tk2dBaseSprite>();}}
    public tk2dSpriteAnimationClip DefaultClip {get{return Library.GetClipByName("idle");}}
    public tk2dSpriteAnimationClip GetClipByName(string name){return Library.GetClipByName(name);}
    public bool IsPlaying(tk2dSpriteAnimationClip clip){return clip!=null && playing==clip.name;}
    public bool IsPlaying(string clip){return playing==clip;}
    public void Play(){Play(DefaultClip.name);} public void Play(string s){playing=s;}
}
public class Gun : MonoBehaviour {
    public tk2dBaseSprite sprite {get{return GetComponent<tk2dBaseSprite>();}}
    public tk2dSpriteAnimator spriteAnimator {get{return GetComponent<tk2dSpriteAnimator>();}}
    public string idleAnimation,shootAnimation,reloadAnimation,emptyReloadAnimation,finalShootAnimation,chargeAnimation,dischargeAnimation,emptyAnimation,
        introAnimation,dodgeAnimation,criticalFireAnimation,outOfAmmoAnimation,enemyPreFireAnimation,alternateIdleAnimation,alternateShootAnimation,alternateReloadAnimation;
}
public class GunIdleVFX : MonoBehaviour {public tk2dSpriteAnimator idleVFX;}
public class GunderfuryTier {public int GunID;public string IdleVFX;}
public class GunderfuryController : MonoBehaviour {public tk2dSpriteAnimator idleVFX;public List<GunderfuryTier> tiers=new List<GunderfuryTier>();}
public class GunParticleSystemController : MonoBehaviour {
    public ParticleSystem TargetSystem;public bool DoesParticlesOnFire,DoesParticlesOnReload;
    public int MinParticlesOnFire,MaxParticlesOnFire,MinParticlesOnReload,MaxParticlesOnReload;
}
public static class PickupObjectDatabase {
    public static readonly Dictionary<int,Gun> guns=new Dictionary<int,Gun>();
    public static object GetById(int id){Gun gun;return guns.TryGetValue(id,out gun)?gun:null;}
}
public class GameOptions {public enum GenericHighMedLowOption{LOW,MEDIUM,HIGH} public GenericHighMedLowOption ShaderQuality=GenericHighMedLowOption.HIGH;}
public static class GameManager {public static GameOptions Options=new GameOptions();}
'@

$fixture = @'
using System; using System.Collections; using System.Collections.Generic; using System.Reflection; using UnityEngine;
namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin {
    bool sessionStarted=true,verboseLogs=true;
    readonly List<string> log=new List<string>();
    readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
    readonly Dictionary<ushort,Gun> catalog=new Dictionary<ushort,Gun>();
    Gun NativeGunTemplateFor(ushort id){Gun g;return catalog.TryGetValue(id,out g)?g:null;}
    void LogBoth(string text){log.Add(text);}

    static int checks;
    static void Check(bool valid,string message){if(!valid)throw new Exception(message);checks++;}
    static tk2dSpriteAnimator Authored(tk2dSpriteCollectionData atlas) {
        var go=new GameObject("authored");go.transform.localPosition=new Vector3(1,2,3);
        go.AddComponent<Renderer>();go.AddComponent<MeshFilter>();go.AddComponent<tk2dSpriteAttachPoint>();
        go.AddComponent<tk2dBaseSprite>().Collection=atlas;
        var sprite=go.AddComponent<tk2dSpriteAnimator>();sprite.Library=new tk2dSpriteAnimation();
        sprite.Library.Clip("idle",atlas,7);sprite.Library.Clip("blue",atlas,8);
        var child=new GameObject("authored native script");child.transform.parent=go.transform;child.AddComponent<NativeKiller>();
        return sprite;
    }
    static Gun Idle(tk2dSpriteAnimator source) {
        var g=new GameObject("idle template").AddComponent<Gun>();g.gameObject.AddComponent<GunIdleVFX>().idleVFX=source;return g;
    }
    static Gun Tiered(tk2dSpriteAnimator idle, tk2dSpriteCollectionData atlas) {
        var gun=Authored(atlas).gameObject.AddComponent<Gun>();var controller=gun.gameObject.AddComponent<GunderfuryController>();
        controller.idleVFX=idle;
        for(int i=0;i<2;i++) {
            var form=Authored(atlas).gameObject.AddComponent<Gun>();form.idleAnimation="form"+i;form.shootAnimation="foreign";
            gun.spriteAnimator.Library.Clip(form.idleAnimation,atlas,10+i,99,-1,65536);
            gun.spriteAnimator.Library.Clip("foreign",new tk2dSpriteCollectionData(),76);
            PickupObjectDatabase.guns[100+i]=form;controller.tiers.Add(new GunderfuryTier{GunID=100+i,IdleVFX=i==0?"":"blue"});
        }
        return gun;
    }
    static Gun Planet() {
        var g=new GameObject("particle template").AddComponent<Gun>();var p=g.gameObject.AddComponent<GunParticleSystemController>();
        var authored=new GameObject("authored particles");authored.transform.localPosition=new Vector3(2,4,1);
        p.TargetSystem=authored.AddComponent<ParticleSystem>();authored.AddComponent<ParticleSystemRenderer>();
        p.DoesParticlesOnFire=p.DoesParticlesOnReload=true;p.MinParticlesOnFire=p.MaxParticlesOnFire=2;p.MinParticlesOnReload=p.MaxParticlesOnReload=3;
        return g;
    }
    Peer Bind(int slot,ushort id) {
        var p=new Peer{assignedSlot=slot,remoteGunId=id};remotePlayers[slot]=p;
        var go=new GameObject("gun image");go.AddComponent<Renderer>();var sprite=go.AddComponent<tk2dBaseSprite>();
        weaponsState.remoteGunVisuals[slot]=new RemoteGunVisual{go=go,body=new GameObject("owner"),sprite=sprite,spriteId=10};
        return p;
    }
    void Frame(int slot){Time.frameCount++;Time.unscaledTime+=.05f;TickRemoteGunChildPresentation(slot);}
    void Sprite(int slot,ushort id){var v=weaponsState.remoteGunVisuals[slot];v.spriteId=id;weaponsState.remoteGunVisuals[slot]=v;}
    static void Follow(GameObject root) {
        var f=root.GetComponent<EtgmRemoteGunChildFollower>();
        typeof(EtgmRemoteGunChildFollower).GetMethod("LateUpdate",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(f,null);
    }

    public static string Verify(){
        var atlas=new tk2dSpriteCollectionData();var authored=Authored(atlas);var idle=Idle(authored);var tier=Tiered(authored,atlas);
        var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();
        a.catalog[1]=idle;a.catalog[2]=tier;a.catalog[3]=Planet();b.catalog[1]=idle;
        var peer=a.Bind(1,1);b.Bind(1,1);
        a.sessionStarted=false;a.Frame(1);Check(a.remoteGunChildPresentations.Count==0,"inactive replica attaches");a.sessionStarted=true;
        a.Frame(1);var first=a.remoteGunChildPresentations[1];var root=first.root;
        Check(first.kind==1 && a.remoteGunChildAttached==1 && first.destroyedBehaviours==1 && !root.activeSelf && first.ticks==0,"deferred activation");
        Check(root.transform.parent==a.weaponsState.remoteGunVisuals[1].go.transform && root.transform.localPosition.y==2 && root.transform.children[0].localPosition.y==0,"authored pose");
        Check(root.GetComponentInChildren<NativeKiller>(true)==null && UnityEngine.Object.lastStripped is NativeKiller && !((NativeKiller)UnityEngine.Object.lastStripped).enabled,"prohibited component survived");
        Check(authored.gameObject.GetComponentInChildren<NativeKiller>(true).enabled && root.GetComponentInChildren<MeshFilter>(true)!=null && root.GetComponentInChildren<tk2dSpriteAttachPoint>(true)!=null,"allowlist or source modified");
        for(int i=0;i<12;i++)a.Frame(1);
        Check(a.remoteGunChildPresentations[1]==first && first.root==root && first.stageActivated && first.ticks==12 && a.remoteGunChildAttached==1 && first.idleAnimator.playing=="idle","identical reattach churn");
        var sprite=a.weaponsState.remoteGunVisuals[1].sprite;sprite.FlipY=true;sprite.renderer.enabled=false;Follow(root);
        Check(first.idleSprite.FlipY && !first.idleSprite.renderer.enabled && root.transform.localPosition.y==-2,"idle follower");
        b.Frame(1);b.Frame(1);Check(b.remoteGunChildPresentations[1].root!=root && b.remoteGunChildAttached==1 && b.remoteGunChildTicks==1,"replica shared state");

        peer.remoteGunId=2;a.Sprite(1,76);a.Frame(1);var rec=a.remoteGunChildPresentations[1];
        Check(rec!=first && root.destroyed==1 && rec.gunderfury!=null && a.remoteGunChildRetired==1 && a.remoteGunChildAttached==2,"gun switch");
        a.Frame(1);Check(!rec.tierKnown && rec.tierUnknown==1 && !rec.root.activeSelf,"foreign tier accepted");
        Check(rec.tierSpriteMap.Count==3 && rec.tierSpriteMap[99]==0 && rec.tierAmbiguous==1 && !rec.tierSpriteMap.ContainsKey(65536),"tier map ambiguity/range");
        a.Sprite(1,10);a.Frame(1);Check(rec.tier==0 && !rec.root.activeSelf,"empty tier shows");
        a.Sprite(1,11);a.Frame(1);Check(rec.tier==1 && rec.root.activeSelf && rec.idleAnimator.playing=="blue","mapped tier");
        a.Sprite(1,66);a.Frame(1);Check(rec.tier==1 && rec.tierUnknown==2 && rec.idleAnimator.playing=="blue","lost known tier");
        var oldRoot=rec.root;var replacement=a.Bind(1,2);a.Frame(1);
        Check(a.remoteGunChildPresentations[1]!=rec && oldRoot.destroyed==1 && a.remoteGunChildRetired==2 && a.remoteGunChildAttached==3,"replacement owner/anchor");
        a.remotePlayers.Remove(1);a.Frame(1);a.Frame(1);
        Check(a.DescribeRemoteGunChild(1)=="child=none" && a.remoteGunChildRetired==3,"missing owner retirement");

        replacement=a.Bind(1,3);replacement.remoteOperationFlags=68;replacement.remotePhase=2;replacement.remoteOperationId=10;
        a.Frame(1);var planet=a.remoteGunChildPresentations[1];Check(planet.particles.emitted==0 && planet.stageActivated,"attach replayed old tokens");
        replacement.remoteOperationId++;a.Frame(1);a.Frame(1);
        Check(planet.fires==2 && planet.reloads==1 && planet.particles.emitted==7 && a.gunChildTail.remoteGunChildEmits==7 && a.gunChildTail.remoteGunChildFires==2 && a.gunChildTail.remoteGunChildReloads==1,"particle dedupe/counters");
        var pv=a.weaponsState.remoteGunVisuals[1];pv.sprite.FlipY=true;pv.sprite.renderer.enabled=false;Follow(planet.root);
        Check(planet.root.transform.localPosition.y==-4 && !planet.particleRenderer.enabled,"particle follower");
        GameManager.Options.ShaderQuality=GameOptions.GenericHighMedLowOption.LOW;replacement.remoteOperationId++;a.Frame(1);
        Check(planet.particles.emitted==7,"low quality emitted");
        GameManager.Options.ShaderQuality=GameOptions.GenericHighMedLowOption.HIGH;
        var r1=planet.root;long previous=a.remoteGunChildRetired;a.RetireRemoteGunChildPresentation(1);a.RetireRemoteGunChildPresentation(1);
        Check(r1.destroyed==1 && a.remoteGunChildRetired==previous+1 && a.remoteGunChildPresentations.Count==0,"double retirement");
        Check(b.remoteGunChildPresentations[1].root.destroyed==0 && b.remoteGunChildRetired==0 && b.gunChildTail.remoteGunChildFires==0,"other replica retired");

        // The live owner resolver accepts four slots. Seed eight old records to exercise its independent hard cap.
        IDictionary records=a.remoteGunChildPresentations;Type recordType=records.GetType().GetGenericArguments()[1];
        for(int i=10;i<18;i++){records.Add(i,Activator.CreateInstance(recordType,true));if(i!=14)a.weaponsState.remoteGunVisuals[i]=new RemoteGunVisual();}
        a.Frame(1);Check(records.Count==8 && !records.Contains(14) && records.Contains(1) && records.Contains(10),"eight-entry stale eviction");
        a.weaponsState.remoteGunVisuals.Clear();previous=a.remoteGunChildRetired;a.Frame(1);a.RetireAllRemoteGunChildPresentations("repeat");
        Check(records.Count==0 && a.remoteGunChildRetired==previous+8 && a.gunChildTail.scratchGunChildSlots.Count==8 && b.gunChildTail.scratchGunChildSlots.Count==0,"retire all or scratch isolation");
        Check(a.weaponsState.gunVfxDropped==0 && b.weaponsState.gunVfxDropped==0 && a.remoteGunChildFailures==0,"swallowed exception");
        return checks+"|"+a.remoteGunChildAttached+"/"+a.remoteGunChildRetired+"/"+a.remoteGunChildTicks+"|"+string.Join("\n",a.log.ToArray());
    }
} }
'@

function Run-Fixture($assembly) {
    $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin').GetMethod('Verify').Invoke($null,$null)
}
$common = @($native,$binding,$fixture)
$before = Run-Fixture (Compile ($common + $old))
$after = Run-Fixture (Compile ($common + @($flow,$hostSource)))
if ($before -cne $after) { throw 'Baseline/current counters or log trace differ' }
$count = $after.Split('|')[0]
"PASS W18-11: $count checks each, baseline $($base.Substring(0,12))/current identical counters and logs. C# 5, offline Unity stand-ins."
