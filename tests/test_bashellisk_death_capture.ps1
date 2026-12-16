function Resolve-EtgmSrc([string]$Root, [string]$FileName, [switch]$Relative) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    if ($Relative) { return $hits[0].FullName.Substring($Root.Length + 1) }
    return $hits[0].FullName
}

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project ('build\bashellisk-death-capture-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $out | Out-Null
$paths = @((Resolve-EtgmSrc $project 'EtgMultiplayerBashelliskDeathCapture.cs' -Relative),(Resolve-EtgmSrc $project 'EtgMultiplayerLightingEnumerator.cs' -Relative),
    (Resolve-EtgmSrc $project 'EtgMultiplayerScopedNativeIterator.cs' -Relative),(Resolve-EtgmSrc $project 'EtgMultiplayerBashelliskDeathSampler.cs' -Relative),
    (Resolve-EtgmSrc $project 'EtgMultiplayerBashelliskDeathWire.cs' -Relative),(Resolve-EtgmSrc $project 'EtgMultiplayerBossChildrenWire.cs' -Relative),
    (Resolve-EtgmSrc $project 'EtgMultiplayerProtocol.cs' -Relative),(Resolve-EtgmSrc $project 'EtgMultiplayerReliableStream.cs' -Relative),
    'tests\BashelliskDeathSamplerTests.cs','tests\BashelliskDeathLeaseTests.cs',
    'tests\test_bashellisk_death_capture.ps1','tests\BashelliskDeathLeaseApiTests.cs')
$inputs = @(foreach ($path in $paths) {
    $source = Join-Path $project $path
    $copy = Join-Path $out (Split-Path -Leaf $path)
    Copy-Item -LiteralPath $source -Destination $copy
    [pscustomobject]@{ source=$source; snapshot=$copy }
})
$inputs | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
$sources = $inputs[0..2] | ForEach-Object { Get-Content -LiteralPath $_.snapshot -Raw }
$stub = @'
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
public static class BraveTime
{
#if DEATH_GAME_CLOCK
 public static float ScaledTimeSinceStartup;
#else
 public static float ScaledTimeSinceStartup { get { return Time.unscaledTime; } }
#endif
}
namespace UnityEngine {
 public class GameObject { public Transform transform; public GameObject() { transform=new Transform { gameObject=this }; } }
 public struct Vector2 {} public struct Vector3 {} public struct Quaternion {} public class Transform { public GameObject gameObject; }
 public static class Time { public static float unscaledTime; }
}
namespace HarmonyLib {
 public class Harmony { public void Patch(object m,HarmonyMethod prefix=null,HarmonyMethod postfix=null,HarmonyMethod finalizer=null) {} }
 public class HarmonyMethod { public HarmonyMethod(Type t,string s) {} }
 public static class AccessTools { public static object Method(Type t,string s,Type[] args=null) { return null; } }
}
public class VFXComplex { public delegate GameObject SpawnMethod(GameObject p,Vector3 v,Quaternion q,bool b); }
public class VFXPool {} public class tk2dBaseSprite {} public class SpawnManager {}
namespace PathologicalGames { public class PrefabPool {} }
public class AIActor { public object ParentRoom=new object(); public string EnemyGuid="snake"; }
public class BashelliskSegment { public GameObject gameObject=new GameObject(); }
public class MajorBreakable { public VFXPool breakVfx; }
public class BashelliskBodyController : BashelliskSegment { public MajorBreakable majorBreakable=new MajorBreakable(); }
public class BashelliskHeadController : BashelliskSegment {
 public List<BashelliskSegment> Body=new List<BashelliskSegment>();
}
public class BashelliskDeathController {
 public AIActor actor=new AIActor();
 public BashelliskHeadController head=new BashelliskHeadController();
 public VFXPool HeadVfx=new VFXPool();
 public T GetComponent<T>() where T:class { return typeof(T)==typeof(AIActor) ? actor as T : head as T; }
}
namespace EtgMultiplayer {
 public static class BashelliskDeathWire { public const int MaxParts=255; public class Frame {} public class MaterialState {} public class Part {} public const byte KindSprite=0, KindParticle=1; public const byte FlagRuntimePresentation=32; public const string ParticleKeyPrefix="particle/"; }
 public class BashelliskDeathResources {
  public AIActor source;
  public BashelliskDeathResources(AIActor actor) { source = actor; }
  public bool disposed;
  public void Dispose() { disposed=true; }
  public BashelliskDeathWire.MaterialState CaptureMaterial(tk2dBaseSprite sprite) { return new BashelliskDeathWire.MaterialState(); }
  public BashelliskDeathWire.MaterialState CaptureMaterial(tk2dBaseSprite sprite, BashelliskDeathWire.Part part) { return new BashelliskDeathWire.MaterialState(); }
  public IList<GameObject> DeclaredParticles { get { return new List<GameObject>(); } }
 }
 public class BashelliskDeathSampler {
  public GameObject boundPrefab, boundInstance;
  public bool disposed;
  public static bool IsInEffect(GameObject instance,GameObject root) { return ReferenceEquals(instance,root); }
  public void RetireEffect(GameObject instance) { if(ReferenceEquals(instance,boundInstance)) { boundPrefab=null; boundInstance=null; } }
  public void Dispose() { disposed=true; boundPrefab=null; boundInstance=null; materialCapture=null; }
  public BashelliskDeathSampler() {}
  public Func<tk2dBaseSprite,BashelliskDeathWire.MaterialState> materialCapture;
  public BashelliskDeathSampler(IEnumerable<GameObject> declaredParticles,
   Func<tk2dBaseSprite,BashelliskDeathWire.MaterialState> captureMaterial) { materialCapture=captureMaterial; }
  public BashelliskDeathSampler(IEnumerable<GameObject> declaredParticles,
   Func<tk2dBaseSprite,BashelliskDeathWire.MaterialState> captureMaterial, bool capturePresentation,
   Func<tk2dBaseSprite,BashelliskDeathWire.Part,BashelliskDeathWire.MaterialState> captureMaterialWithPart) { materialCapture=captureMaterial; }
  public void RegisterEffect(GameObject prefab,GameObject instance) { boundPrefab=prefab; boundInstance=instance; }
  public BashelliskDeathWire.Frame Sample(ushort id,IEnumerable<GameObject> roots,bool completed,out byte[][] packets,bool publish=false) { packets=null; return new BashelliskDeathWire.Frame(); }
 }
 public static class BossPartsWire { public const int MaxParts=32; }
 public partial class EtgMultiplayerPlugin {
  static EtgMultiplayerPlugin Instance;
  void PublishBashelliskCapture(BashelliskDeathCapture capture, byte[][] packets) {}
  void ClearBashelliskDeathStreams() {}
  bool IsClient,hosting=true,sessionStarted=true,throwCheck,throwLog;
  int hostFloorCounter=1;
  AIActor resourcePrefab=new AIActor();
  AIActor ResolveEnemyResourcePrefab(string guid) { return guid=="snake" ? resourcePrefab : null; }
  sealed class EnemyState { public AIActor actor; }
  Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
  bool CanCreateEnemyDummies() { if(throwCheck) throw new Exception("observer"); return true; }
  void LogBoth(string s) { if(throwLog) throw new Exception("logger"); }
  static int checks;
  static void Check(bool ok,string name) { checks++; if(!ok) throw new Exception(name); }
  static IEnumerator Native(VFXPool pool,GameObject prefab,GameObject instance) {
   bool saved;
   BashelliskPoolPrefix(pool,out saved);
   try { BashelliskEffectSpawned(prefab,instance); }
   finally { BashelliskPoolFinalizer(null,saved); }
   yield return "native-yield";
  }
  public static int TestCapture() {
   checks=0; Time.unscaledTime=0;
   var p=Instance=new EtgMultiplayerPlugin();
   var c=new BashelliskDeathController();
   var body=new BashelliskBodyController(); body.majorBreakable.breakVfx=new VFXPool();
   c.head.Body.Add(c.head); c.head.Body.Add(body);
   p.enemyStates.Add(0,new EnemyState { actor=c.actor });
   var prefab=new GameObject(); var instance=new GameObject();
   IEnumerator it=Native(c.HeadVfx,prefab,instance);
   ObserveBashelliskDeathIterator(c,ref it);
   var capture=p.bashelliskDeathCaptures[0];
   Check(capture.id==0 && capture.segments.Count==2 && capture.effects.Count==0,"factory identity and no native execution");
   Check(ReferenceEquals(capture.resources.source,p.resourcePrefab) && !ReferenceEquals(capture.resources.source,c.actor),
    "authored prefab rather than live actor owns catalog");
   Check(capture.sampler.materialCapture!=null && capture.sampler.materialCapture(new tk2dBaseSprite())!=null,
    "actual capture supplies material callback");
   p.enemyStates.Clear();
   Check(it.MoveNext() && (string)it.Current=="native-yield","native yield preserved after gameplay removal");
   Check(capture.effects.Count==1 && ReferenceEquals(capture.effects[0].prefab,prefab)
    && ReferenceEquals(capture.effects[0].instance,instance),"exact native spawn provenance");
   Check(ReferenceEquals(capture.sampler.boundPrefab,prefab) && ReferenceEquals(capture.sampler.boundInstance,instance),
    "native spawn pair reaches particle binding");
   Check(bashelliskDeathScope==null && !bashelliskDeathPoolScope,"scopes restored after yield");
   Check(capture.steps==1 && !capture.completed,"first step observed");
   Check(!it.MoveNext() && capture.completed && capture.steps==2,"terminal native step observed");
   bashelliskDeathScope=capture;
   bool outer,inner;
   BashelliskPoolPrefix(c.HeadVfx,out outer);
   BashelliskPoolPrefix(new VFXPool(),out inner);
   BashelliskEffectSpawned(prefab,new GameObject());
   Check(capture.effects.Count==1,"unrelated nested pool excluded");
   var error=new Exception("native");
   Check(ReferenceEquals(BashelliskPoolFinalizer(error,inner),error) && bashelliskDeathPoolScope,"native exception preserved and outer pool restored");
   BashelliskEffectSpawned(prefab,instance);
   Check(capture.effects.Count==1 && capture.effectSpawns==2,"outer pool resumes with a fresh lease");
   BashelliskPoolFinalizer(null,outer); bashelliskDeathScope=null;
   Time.unscaledTime=8;
   p.TickBashelliskDeathCaptures();
   Check(p.bashelliskDeathCaptures.Count==0 && !p.BashelliskCaptureCurrent(capture),"deadline drops references");
   Check(capture.resources.disposed,"deadline disposes capture catalog");
   Check(capture.sampler.disposed && capture.effects.Count==0 && capture.segments.Count==0
    && capture.pools.Count==0 && capture.actor==null && capture.head==null && capture.frame==null,
    "deadline clears retained lease and gameplay references");
   Time.unscaledTime=0;
   p.enemyStates.Add(0,new EnemyState { actor=c.actor });
   capture=p.BeginBashelliskCapture(c);
   Check(p.BeginBashelliskCapture(c)==null,"duplicate iterator not admitted");
   p.ClearBashelliskDeathCaptures();
   Check(!p.BashelliskCaptureCurrent(capture) && p.bashelliskDeathCaptures.Count==0,"generation invalidation");
   Check(capture.resources.disposed,"reset disposes capture catalog");
   Check(capture.sampler.disposed,"reset disposes sampler leases");
   p.IsClient=true;
   Check(p.BeginBashelliskCapture(c)==null,"client cannot capture authoritative death");
   p.IsClient=false; p.hosting=false;
   Check(p.BeginBashelliskCapture(c)==null,"nonhost cannot capture");
   p.hosting=true;
   capture=p.BeginBashelliskCapture(c); bashelliskDeathScope=capture;
   p.throwCheck=true; p.throwLog=true;
   BashelliskPoolPrefix(c.HeadVfx,out outer);
   Check(!bashelliskDeathPoolScope,"observer and logger failure cannot escape pool prefix");
   BashelliskPoolFinalizer(null,outer);
   bashelliskDeathScope=null; Instance=null;
   return checks;
  }
 }
}
'@
$units = @($sources) + @($stub) | ForEach-Object { "namespace BashelliskCaptureHarness {`n$_`n}" }
Add-Type -TypeDefinition ($units -join "`n")
$captureChecks = [BashelliskCaptureHarness.EtgMultiplayer.EtgMultiplayerPlugin]::TestCapture()
"BASHELLISK-CAPTURE PASS checks=$captureChecks nativeUnityExecution=False" |
    Tee-Object -FilePath (Join-Path $out 'capture.txt')
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$managed = Join-Path (Split-Path -Parent $project) 'EtG_Data\Managed'
$apiExe = Join-Path $out 'lease-api.exe'
& $csc -nologo -langversion:5 "-out:$apiExe" $inputs[11].snapshot
if ($LASTEXITCODE -ne 0) { throw 'Native lease API reflection probe compile failed' }
$apiOutput = & $apiExe $managed 2>&1 | Out-String
$apiExit = $LASTEXITCODE
$apiOutput | Set-Content -LiteralPath (Join-Path $out 'lease-api.txt') -Encoding utf8
if ($apiExit -ne 0 -or $apiOutput -notmatch '(?m)^BASHELLISK-LEASE-API checks=7 failures=0\r?$') {
    throw "Native lease API reflection failed`n$apiOutput"
}
$apiInputs = @([regex]::Matches($apiOutput, '(?m)^ASSEMBLY (.+)\r?$') | ForEach-Object {
    $path = $_.Groups[1].Value.TrimEnd("`r")
    [pscustomobject]@{ path=$path }
})
$apiInputs | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'api-manifest.json') -Encoding utf8
function Invoke-LeaseCase([string]$name, [string[]]$compile) {
    $exe = Join-Path $out ($name + '.exe')
    $log = & $csc -nologo -langversion:5 '-main:EtgMultiplayer.EtgMultiplayerPlugin' "-out:$exe" @compile 2>&1 | Out-String
    $log | Set-Content -LiteralPath (Join-Path $out ($name + '-compile.txt')) -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw "Bashellisk lease compile failed: $name`n$log" }
    $text = & $exe 2>&1 | Out-String
    $code = $LASTEXITCODE
    $text | Set-Content -LiteralPath (Join-Path $out ($name + '.txt')) -Encoding utf8
    $summary = [regex]::Matches($text, '(?m)^BASHELLISK-LEASE checks=(\d+) failures=(\d+)\r?$')
    if ($summary.Count -ne 1 -or $text.Contains('UNEXPECTED')) { throw "Invalid lease result: $name`n$text" }
    return [pscustomobject]@{ name=$name; exitCode=$code; checks=[int]$summary[0].Groups[1].Value
        failures=[int]$summary[0].Groups[2].Value; text=$text }
}
$compile = @($inputs[0..9].snapshot)
$baseline = Invoke-LeaseCase 'lease' $compile
if ($baseline.exitCode -ne 0 -or $baseline.failures -ne 0) { throw "Lease baseline failed`n$($baseline.text)" }
$mutations = @(
    @('despawn-retirement',0,'BashelliskLeaseEnded(xform == null ? null : xform.gameObject);',';',
        'foreign reborrow excluded 1'),
    @('borrow-retirement',0,'BashelliskLeaseEnded(__result == null ? null : __result.gameObject);',';',
        'foreign reborrow excluded 2'),
    @('unscoped-spawn',0,'BashelliskLeaseEnded(__result);',';',
        'foreign reborrow excluded 3'),
    @('sampler-retirement',0,'capture.sampler.RetireEffect(instance);',';',
        'foreign reborrow excluded 0'),
    @('root-pruning',0,'capture.effects.RemoveAt(i);', ';',
        'retired capture root removed 0'),
    @('capture-dispose',0,'capture.sampler.Dispose();',';',
        'expiry clears sampler lease references'),
    @('spawn-bound',0,'capture.effectSpawns >= 128','capture.effects.Count >= 128',
        '129th native spawn fails closed despite root pruning'),
    @('failed-bind-closed',0,'if (bashelliskDeathScope != null) bashelliskDeathScope.expiresAt = float.NegativeInfinity;',
        ';','failed fresh binding invalidates capture without escaping logger'),
    @('new-lease-identity',3,'identities[i] = null;',';',
        'fresh lease gets new ids 0'),
    @('root-tombstone',3,'root == null || retired.Contains(root)','root == null',
        'retired gameplay root cannot delay terminal'),
    @('attached-only',3,'if (object.ReferenceEquals(node, root.transform)) return true;',
        'if (object.ReferenceEquals(instance.transform, root.transform)) return true;',
        'foreign reborrow excluded 0'),
    @('sampler-dispose-sprites',3,'effectSprites.Clear();',';',
        'expiry clears sampler lease references'),
    @('client-observer',0,'instance == null || plugin.IsClient','instance == null',
        'client lease observer is inert'),
    @('host-observer',0,'|| !plugin.hosting || plugin.bashelliskDeathCaptures.Count == 0',
        '|| plugin.bashelliskDeathCaptures.Count == 0','nonhost lease observer is inert'),
    @('sampler-dispose-retired',3,'retired.Clear();',';',
        'expiry clears sampler lease references'),
    @('detached-sprite-retirement',3,'sprite == null || !IsInEffect(sprite.gameObject, instance)','sprite == null',
        'detached children retain independent lease 0'),
    @('detached-particle-retirement',3,'if (IsInEffect(particle, instance)) retiredParticles.Add(particle);',
        'retiredParticles.Add(particle);','detached children retain independent lease 0')
)
$results = @()
foreach ($m in $mutations) {
    $text = Get-Content -LiteralPath $inputs[$m[1]].snapshot -Raw
    if (!$text.Contains($m[2])) { throw "Mutation target absent: $($m[0])" }
    $path = Join-Path $out ($m[0] + '.cs')
    $text.Replace($m[2],$m[3]) | Set-Content -LiteralPath $path -Encoding utf8
    $files = $compile.Clone()
    $files[$m[1]] = $path
    $r = Invoke-LeaseCase $m[0] $files
    if ($r.exitCode -ne 1 -or $r.checks -ne $baseline.checks -or $r.failures -le 0 -or
        !$r.text.Contains('FAIL ' + $m[4])) { throw "Lease mutant not caught completely: $($m[0])`n$($r.text)" }
    $results += [pscustomobject]@{ name=$m[0]; exitCode=$r.exitCode; checks=$r.checks
        failures=$r.failures; expectedFailure=$m[4] }
}
[pscustomobject]@{ passed=$true; captureChecks=$captureChecks; leaseChecks=$baseline.checks
    leaseMutants=@($results); nativeUnityExecution=$false
    nativeApiChecks=7; nativeApiAssemblies=$apiInputs.Count
    harmonyExecution=$false; productBuilt=$false; formalPluginDeployed=$false } |
    ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
"BASHELLISK-LEASE PASS checks=$($baseline.checks) mutants=$($results.Count)"
"EVIDENCE $out"
