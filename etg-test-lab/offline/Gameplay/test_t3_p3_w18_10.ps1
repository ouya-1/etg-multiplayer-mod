$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '../../..')
$flow = Get-Content -Raw src/Gameplay/Combat/EtgMultiplayerDeathFx.cs
$port = Get-Content -Raw src/Presentation/EtgMultiplayerCompatProjectileImpactVfx.cs
$ledger = Get-Content -Raw src/Gameplay/ItemsAndOther/Runtime/EtgMultiplayerRetiring.cs
if ($flow -match 'partial class EtgMultiplayerPlugin' -or $flow -notmatch 'internal static class EnemyDeathFxFlow') { throw 'Leaf ownership' }
foreach($needle in @('DeathFxLifetime = 2.2f','DeathTimelineCeiling = 6f','elapsed += BraveTime.DeltaTime','Time.unscaledTime','Mathf.Min(clipLength + DeathTimelineSlack, DeathTimelineCeiling)','if (!HasCorpsePrefab(','int cloneBody = CloneBodyStatus(','if (cloneBody == 3)','p.CountDeathFxCorpseRendererMissing()','p.CountDeathFxCorpseNoPrefab()','p.ClearPending();','p.Ledger.ReclaimAll(RetiringVisualReason.Reset, Time.unscaledTime)')) {
    if (!$flow.Contains($needle)) { throw "Missing flow: $needle" }
}
foreach($needle in @('owner.pendingDeathDescriptors.Clear();','owner.StopCoroutine(playback.routine);','owner.activeEnemyDeaths.Clear();','owner.bulletKingNativeShows.Clear();','ReplayEnemyDeathVisuals(pending.state, pending.descriptor);','new DeathFxEnemy { state = st }')) {
    if (!$port.Contains($needle)) { throw "Missing owner-specific operation: $needle" }
}
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$syntax=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
foreach ($s in @($flow,$port)) {
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([string]$s,$syntax)
    $errors=@($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
}
function Extract([string]$name) {
    $match=[regex]::Match($flow,"(?ms)^        internal static [^(\r\n]+ $name\([^)]*\)(?: \{[^\r\n]+\}|.*?^        \})")
    if (!$match.Success) { throw "No production method $name" }; $match.Value
}
$parts=@('HasCorpsePrefab','CloneBodyStatus','DeathVariantOf','ReleaseNativeCorpses','ClearDeathFx') | ForEach-Object { Extract $_ }
$fixture=@'
using System;
using System.Collections.Generic;
using UnityEngine;
namespace UnityEngine {
 public class Object { public static void Destroy(GameObject obj) { obj.Destroyed++; } }
 public class GameObject { public int Destroyed; public EtgMultiplayer.FreezeOnDeath freeze;
  public T[] GetComponentsInChildren<T>(bool ignored) where T:class { return freeze == null ? new T[0] : new[]{(T)(object)freeze}; } }
 public static class Time { public static float unscaledTime=1f; }
}
namespace EtgMultiplayer {
class AIActor { public GameObject gameObject; }
class tk2dSpriteAnimationClip { public string name; }
public class FreezeOnDeath { public string deathFreezeAnim="f",deathShatterAnim="s",deathInstantShatterAnim="q"; }
static class StaticReferenceManager { public static readonly List<GameObject> AllCorpses=new List<GameObject>(); }
static class SpawnManager { public static void Despawn(GameObject corpse) { corpse.Destroyed++; } }
class EtgMultiplayerPlugin { public class DeathFxPort {
 public bool CorpseShadersPrewarmed=true; public readonly List<GameObject> Clones=new List<GameObject>(),Corpses=new List<GameObject>();
 public readonly RetiringVisualLedger Ledger=new RetiringVisualLedger(); public void LogBoth(string s){} public void ClearPending(){}
} }
public static class W1810Fixture {
    METHODS
 static void Check(bool ok,string cause) { if(!ok)throw new Exception(cause); }
 public static void Run() {
  Check(!HasCorpsePrefab(true,false)&&!HasCorpsePrefab(false,false)&&HasCorpsePrefab(true,true),"prefab");
  Check(CloneBodyStatus(true,false,false)==1&&CloneBodyStatus(true,true,false)==2&&CloneBodyStatus(true,true,true)==3&&CloneBodyStatus(false,true,true)==0,"renderer/body");
  AIActor actor=new AIActor { gameObject=new GameObject() }; tk2dSpriteAnimationClip clip=new tk2dSpriteAnimationClip { name="f" };
  Check(DeathVariantOf(actor,clip)=="normal","no controller"); actor.gameObject.freeze=new FreezeOnDeath();
  string[] names={"f","s","q","die"}, variants={"freeze","shatter","quickshatter","normal"};
  for(int i=0;i<names.Length;i++){clip.name=names[i];Check(DeathVariantOf(actor,clip)==variants[i],names[i]);}
  var a=new EtgMultiplayerPlugin.DeathFxPort();var b=new EtgMultiplayerPlugin.DeathFxPort();var ac=new GameObject();var bc=new GameObject();var clone=new GameObject();
  a.Corpses.Add(ac); b.Corpses.Add(bc); a.Clones.Add(clone);StaticReferenceManager.AllCorpses.Add(ac);StaticReferenceManager.AllCorpses.Add(bc);
  Check(a.Ledger.Begin(7,0)&&!a.Ledger.Begin(7,0)&&b.Ledger.Begin(7,0),"duplicate admission");
  ClearDeathFx(a);ClearDeathFx(a);Check(ac.Destroyed==1&&clone.Destroyed==1&&a.Ledger.Disposed==1&&!a.CorpseShadersPrewarmed,"double release");
  Check(b.Corpses.Count==1&&b.Ledger.Active==1&&b.Ledger.Disposed==0&&b.CorpseShadersPrewarmed&&bc.Destroyed==0&&StaticReferenceManager.AllCorpses.Contains(bc),"other instance");
 }
}}
'@
$fixture=$fixture.Replace('METHODS',($parts -join [Environment]::NewLine))
Add-Type -TypeDefinition ($fixture + [Environment]::NewLine + $ledger.Replace('using System.Collections.Generic;', '')) -CompilerOptions '/langversion:5'
[EtgMultiplayer.W1810Fixture]::Run()
Write-Output 'W18-10 PASS: C#5 syntax, projected production body/prefab/variant decisions and two-owner reclamation; no Unity runtime exercised.'
