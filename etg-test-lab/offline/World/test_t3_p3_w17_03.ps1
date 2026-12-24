#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
$prefix = 'src/Gameplay/ItemsAndOther/Coop'
$c = Get-Content -Raw -LiteralPath (Join-Path $root "$prefix/EtgMultiplayerGhostCorpses.cs")
$h = Get-Content -Raw -LiteralPath (Join-Path $root "$prefix/EtgMultiplayerGhostForm.cs")
function Extract([string]$s, [string]$sig) {
    $i=$s.IndexOf($sig, [StringComparison]::Ordinal)
    if($i -lt 0){throw "missing $sig"}
    $j=$s.IndexOf('{',$i);$n=0
    for($k=$j;$k -lt $s.Length;$k++){
        if($s[$k] -eq '{'){$n++}
        if($s[$k] -eq '}'){$n--;if(!$n){return $s.Substring($i,$k-$i+1)}}
    }
    throw "unclosed $sig"
}
function Need([string]$s,[string]$needle){
    if(!$s.Contains($needle)){throw "missing: $needle"}
}
if($c.Contains('partial class EtgMultiplayerPlugin')){throw 'partial not eliminated'}
Need $h 'private readonly GhostCorpseState ghostCorpseState = new GhostCorpseState();'
Need $h 'sessionStarted && GameManager.HasInstance && !GameManager.Instance.IsLoadingLevel'
Need $h '!GameManager.Instance.IsFoyer && !gameOverRequested && !settlementPending && !settlementFinalized'
Need $h 'GhostCorpsePresentation.Tick(ghostCorpseState, this, ready);'
Need $h 'peer.remoteCorpseDeaths != life.deaths || peer.remoteCorpseFloor != life.anchorFloor'
Need $h 'life.identity != peer.participantId || life.anchorFloor != floor'
Need $h 'corpse.layer = LayerMask.NameToLayer("FG_Nonsense")'
Need $h 'view.marker.transform.parent = minimap.transform;'
Need $h 'marker.transform.parent = null;'
Need $h 'ApplyMinimapMarker(view.marker, minimap, view.anchor'
$base = '214feb739b29827f3142f7563c1ae54fa8b07e12'
$old = (git --no-optional-locks -C $root show "${base}:$prefix/EtgMultiplayerGhostForm.cs") -join "`n"
if($LASTEXITCODE){throw 'missing pinned host'}
$hostSource=$h.Replace("`r`n","`n")
$camera='public static bool GhostCameraManualControl('
$before=$old.Substring(0,$old.IndexOf('public static bool GhostAnimationIsFlying('))
$after=$old.Substring($old.IndexOf($camera),$old.LastIndexOf('    }')-$old.IndexOf($camera))
if(!$hostSource.StartsWith($before,[StringComparison]::Ordinal) -or
    !$hostSource.Substring($hostSource.IndexOf($camera)).StartsWith($after,[StringComparison]::Ordinal)){throw 'historic host changed'}
$mask=Extract $h 'public static bool MaskGhostFlightAnimation(bool flying, PlayerController player)'
Need $mask 'return flying && !IsNetworkGhost(player);'
$animation=Extract ($hostSource -replace '\s+',' ') 'public static IEnumerable<CodeInstruction> GhostAnimationTranspiler(IEnumerable<CodeInstruction> original, MethodBase __originalMethod)'
Need $animation 'AccessTools.PropertyGetter(typeof(GameActor), "IsFlying")'
Need $animation 'AccessTools.Method(typeof(EtgMultiplayerPlugin), "MaskGhostFlightAnimation")'
Need $animation 'AccessTools.Method(typeof(EtgMultiplayerPlugin), "GhostAnimationIsGhost")'
$v=Extract $h 'internal sealed class GhostCorpseView'
$s=Extract $h 'internal sealed class GhostCorpseState'
$m=Extract $h 'internal static void ReleaseGhostCorpseMarker'
$d=Extract $h 'internal static void RetireGhostCorpseNative'
$shim=@"
namespace UnityEngine {
 public class Object { public int destroyed; public static void Destroy(Object o){if(++o.destroyed!=1)throw new System.Exception("duplicate destroy");} }
 public class Transform {public Transform parent;}
 public class GameObject:Object {public Transform transform = new Transform();}
 public struct Vector3 {}
 public struct Vector2 {public float x,y;public float sqrMagnitude {get{return x*x+y*y;}}
 public static Vector2 operator -(Vector2 a,Vector2 b){a.x-=b.x;a.y-=b.y;return a;}}
}
namespace Dungeonator {public class RoomHandler{}}
public class tk2dBaseSprite {public void SetSprite(object collection,int id){}}
public class tk2dSpriteAnimationFrame {public object spriteCollection; public int spriteId;}
public class tk2dSpriteAnimationClip {public tk2dSpriteAnimationFrame[] frames;}
public class tk2dSpriteAnimation {public tk2dSpriteAnimationClip GetClipByName(string n){return null;}}
namespace EtgMultiplayer {
using System;
using System.Collections.Generic;
using UnityEngine;
public class EtgMultiplayerPlugin {
$v
$s
$m
$d
internal Action collect; internal int calls;
internal void CollectGhostCorpseInputs(){calls++; if(collect!=null)collect();}
internal static GhostCorpseView CreateGhostCorpseNative(int slot,Guid id,int deaths,int floor,tk2dBaseSprite body,Vector3 root,tk2dSpriteAnimationFrame frame,Vector2 anchor,Vector2 hitbox){
return new GhostCorpseView{slot=slot,identity=id,deaths=deaths,floor=floor,corpse=new GameObject(),marker=new GameObject(),sprite=body,anchor=anchor};}
}
public static class W1703Checks {
 static EtgMultiplayerPlugin.GhostCorpseView Put(EtgMultiplayerPlugin.GhostCorpseState s,int n,Guid id,int deaths,int floor){
 return GhostCorpsePresentation.EnsureGhostCorpse(s,n,id,deaths,floor,new tk2dBaseSprite(),new Vector3(),null,"death_coop",new Vector2(),new Vector2());}
 static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);}
 public static void Run(){
 var s=new EtgMultiplayerPlugin.GhostCorpseState();var t=new EtgMultiplayerPlugin.GhostCorpseState();
 var h=new EtgMultiplayerPlugin();var a=Guid.NewGuid();var b=Guid.NewGuid();
 var first=Put(s,1,a,1,4);var marker=first.marker;marker.transform.parent=new Transform();
 var other=Put(s,2,a,1,4);var isolated=Put(t,1,b,7,9);
 Check(Object.ReferenceEquals(first,Put(s,1,a,1,4)),"lost same actor");
 var replacement=Put(s,1,b,1,4);
 Check(marker.destroyed==1 && marker.transform.parent==null && first.marker==null && first.corpse.destroyed==1 && other.marker.destroyed==0,"slot replacement");
 var death=Put(s,1,b,2,4);Check(replacement.corpse.destroyed==1 && replacement.marker==null,"death");
 var floor=Put(s,1,b,2,5);Check(death.corpse.destroyed==1 && floor!=death,"floor");
 h.collect=delegate{GhostCorpsePresentation.MarkLive(s,2);GhostCorpsePresentation.MarkLive(s,2);};
 GhostCorpsePresentation.Tick(s,h,true);Check(floor.corpse.destroyed==1 && other.marker.destroyed==0,"stale/duplicate live slot");
 GhostCorpsePresentation.ReleaseGhostCorpse(s,1);var secondMarker=other.marker;
 GhostCorpsePresentation.Tick(s,h,false);GhostCorpsePresentation.Tick(s,h,false);
 Check(secondMarker.destroyed==1 && other.corpse.destroyed==1 && h.calls==1 && s.ghostCorpseViews.Count==0,"loading/duplicate cleanup");
 Check(isolated.marker.destroyed==0 && t.ghostCorpseViews.Count==1,"cross-instance marker");
 }
}
}
"@
$shim=$shim.Replace('Check(Object.ReferenceEquals','Check(object.ReferenceEquals')
Add-Type -TypeDefinition ($c + "`n" + $shim) -CompilerOptions '/langversion:5','/nowarn:0649'
[EtgMultiplayer.W1703Checks]::Run()
'W17-03 PASS: C#5 production lifecycle, replacement/deaths/floor, duplicate live slot, loading, marker and instance isolation; ghost animation mask and host checked.'
