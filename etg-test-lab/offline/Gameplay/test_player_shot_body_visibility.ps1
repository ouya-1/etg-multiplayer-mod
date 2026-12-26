#requires -Version 7.0
# Production sender, receiver dirty gate, and real shot/neutral-visual pool lifecycles; modeled Unity only.
param([ValidateSet('None','AlwaysVisible','RootOnly','IgnorePrime','KnownTrail','EmptyMesh','EmptyTrail','DropClear','VerticesOnly','Tk2dMetadata','ParticleMode')][string]$Mutation='None')
$ErrorActionPreference='Stop'
$root=Join-Path $PSScriptRoot '../../..'
function Slice([string]$s,[string]$a,[string]$b) {
    $i=$s.IndexOf($a,[StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing $a" }
    $j=$s.IndexOf($b,$i+$a.Length,[StringComparison]::Ordinal)
    if ($j -lt 0) { throw "Missing $b" }
    $s.Substring($i,$j-$i)
}
function Read($p) { [IO.File]::ReadAllText($p).Replace("`r",'') }
$s=Read (Join-Path $root 'src/Gameplay/Combat/EtgMultiplayerPlayerShots.cs')
$r=Read (Join-Path $root 'src/Gameplay/ItemsAndOther/Weapons/EtgMultiplayerRocketSync.cs')
$stub=Read (Join-Path $PSScriptRoot 'PlayerShotProductionTests.cs')
$cs=Slice $stub 'using System;' '        private sealed partial class Peer'
$cs=$cs.Replace('float unscaledTime =','float timeScale = 1f, unscaledTime =')
$cs=$cs.Replace('public class Projectile : Component','public class HomingModifier : Component {} public class Projectile : Component').Replace('public bool SkipDistanceElapsedCheck,','public bool shouldRotate, SkipDistanceElapsedCheck,')
$cs+=Slice $s 'private const byte PlayerShotTerminalReplay' '        private readonly Dictionary<Projectile, PlayerShot>'
$cs+=Slice $s 'private static tk2dBaseSprite PlayerShotSprite(' '        private static bool TryGunShotModule('
$sample=Slice $s 'private static void ReadLocalPlayerShot(' '        // #246'
if ($Mutation -eq 'AlwaysVisible') { $sample=$sample.Replace('frame.flags = flags;', 'frame.flags = (byte)(flags | 1);') }
if ($Mutation -eq 'RootOnly') { $sample=$sample.Replace('projectile.GetComponentsInChildren<Renderer>(false, playerShotBodyRenderers);','playerShotBodyRenderers.Clear(); playerShotBodyRenderers.Add(projectile.GetComponent<Renderer>());') }
if ($Mutation -eq 'KnownTrail') { $sample=$sample.Replace('else if (!hasSprite || shot.frame.template == NoRemoteGun)','else') }
if ($Mutation -eq 'EmptyMesh') { $sample=$sample.Replace('if (mesh == null || mesh.vertexCount == 0) return false;', 'if (mesh == null) return false; if (mesh != null) return true;') }
if ($Mutation -eq 'VerticesOnly') { $sample=$sample.Replace('int count = mesh.subMeshCount;', 'if (mesh.vertexCount > 0) return true; int count = mesh.subMeshCount;') }
if ($Mutation -eq 'Tk2dMetadata') { $sample=$sample.Replace('MeshFilter filter = body.GetComponent<MeshFilter>();', 'tk2dBaseSprite own=body.GetComponent<tk2dBaseSprite>(); if(own!=null && own.Collection!=null && own.renderer==body && own.spriteId>=0 && own.spriteId<own.Collection.spriteDefinitions.Length)return true; MeshFilter filter = body.GetComponent<MeshFilter>();') }
if ($Mutation -eq 'ParticleMode') { $sample=$sample.Replace('psr.renderMode != ParticleSystemRenderMode.None || particles.trails.enabled','particles.particleCount > 0') }
if ($Mutation -eq 'EmptyTrail') { $sample=$sample.Replace('((TrailRenderer)body).positionCount >= 2','((TrailRenderer)body).positionCount >= 0') }
if ($Mutation -eq 'DropClear') { $sample=$sample.Replace('finally { playerShotBodyRenderers.Clear(); }','finally { }') }
$cs+=$sample
$cs=$cs.Replace('public CoreDamageTypes damageTypes;', 'public CoreDamageTypes damageTypes; public int clockCalibration, silenceFrame; public float silence;')
$cs=$cs.Replace('public Vector3 right =', 'public Vector3 localScale; public Vector3 right =').Replace('public static Vector3 up {', 'public static Vector3 one { get { return new Vector3(1,1,1); } } public static Vector3 up {')
$cs=$cs.Replace('public int destroys;', 'public int destroys; public UnityEngine.SceneManagement.Scene scene; public void SetActive(bool v){activeInHierarchy=v;}')
$cs=$cs.Replace('public class tk2dSprite : tk2dBaseSprite { }', 'public class tk2dSprite : tk2dBaseSprite { MeshFilter geometry=new MeshFilter(); public override T GetComponent<T>() { return geometry as T; } }')
$cs+=Slice $s 'private const int TeammateShotPoolCapacity' '        private void InstallPlayerShotHooks('
$cs+=Slice $r 'private const int NeutralShotVisualPoolCapacity' '        private void ClearTeammateShotVisualPool('
$cs+=@'
        static class Color { public static Color32 white = new Color32(255,255,255,255); }
        const ushort NoRemoteGun=ushort.MaxValue;
        const int TeammateShotVisualPoolCapacity=128;
        sealed class PlayerShotOwnerLease {}
        struct ProjectileMotionHistory {}
        struct SourceSampleClock { public void Reset() {} }
        struct LinearShotModel {}
        sealed class ReplaySpriteMesh { public void Reset() {} }
        sealed class Pools { public Stack<tk2dSprite> teammateShotVisualPool=new Stack<tk2dSprite>(), neutralShotVisualPool=new Stack<tk2dSprite>(); }
        Pools rocketSyncTailState=new Pools();

        void EnqueueDeferredShotDestroy(GameObject go){throw new Exception("unexpected destruction");}
        sealed class Children : Projectile {
            public readonly List<Renderer> children = new List<Renderer>();
            public Renderer rootBody;
            public HomingModifier homing;
            public int scans; public bool throwAfterFill;
            public override T GetComponent<T>() { return homing as T ?? rootBody as T ?? base.GetComponent<T>(); }
            public override void GetComponentsInChildren<T>(bool inactive,List<T> result) {
                scans++; result.Clear();
                if (rootBody is T) result.Add(rootBody as T);
                foreach(var child in children) if ((inactive || child.gameObject.activeInHierarchy) && child is T) result.Add(child as T);
                if(throwAfterFill) throw new InvalidOperationException("fixture scan fault");
            }
        }
        static int checks;
        static void Check(bool result,string msg) { if(!result) throw new Exception(msg); ++checks; }
        static void Apply(PlayerShot shot, tk2dSprite sprite) {
'@
$apply=Slice $s 'bool visible = (shot.frame.flags & 1)' '            if (!shot.visualPrimed || shot.appliedHeight'
if ($Mutation -eq 'IgnorePrime') { $apply=$apply.Replace('!shot.visualPrimed || shot.appliedVisible','shot.appliedVisible') }
$cs+=$apply
$cs+="shot.visualPrimed = true; }`nvoid Attach(PlayerShot shot,tk2dSprite created,Projectile prefab) {`n"
$cs+=(Slice $s 'shot.visual = created;' '                if (shot.mesh != null)')+"Apply(shot,created); }`n"
$cs+=@'
        public static int RunVisibility() {
            var p=new Children(); p.sprite=null; p.transform.position=new Vector3(1,2,3);
            var plugin=new EtgMultiplayerPlugin(); var shot=plugin.AcquireTeammateShot(null,0);
            shot.frame.id=27; shot.frame.kind=CompatShotShell.Kind; shot.frame.template=ushort.MaxValue; shot.frame.projectile=p; shot.shell=true;
            var pooled=plugin.AcquireNeutralTeammateShotVisual("first"); shot.neutralVisual=true;
            ReadLocalPlayerShot(shot);
            Check(shot.frame.flags==0 && shot.frame.template==ushort.MaxValue && shot.frame.id==27 && shot.frame.position.y==2,"rendererless identity and pose");
            var rotating=new Children {shouldRotate=true,homing=new HomingModifier()};
            plugin.Attach(shot,pooled,rotating); Check(!pooled.renderer.enabled && !shot.smoothHomingAngle,"shell ignores rotating prefab, rendererless hidden");
            p.rootBody=new Renderer(); ReadLocalPlayerShot(shot); Apply(shot,pooled);
            Check(shot.frame.flags==1 && pooled.renderer.enabled && shot.frame.template==ushort.MaxValue,"unknown visible root -> neutral");
            var filter=new MeshFilter { sharedMesh=new Mesh {vertexCount=3, indexCounts=new uint[]{0,3}} };
            p.rootBody=null; var child=new MeshRenderer { localComponent=filter }; p.children.Add(child); ReadLocalPlayerShot(shot);
            Check(shot.frame.flags==1,"only non-tk2d child");
            child.enabled=false; ReadLocalPlayerShot(shot); Apply(shot,pooled);
            Check(shot.frame.flags==0 && !pooled.renderer.enabled,"visible -> hidden on same visual");
            child.enabled=true; child.gameObject.activeInHierarchy=false; ReadLocalPlayerShot(shot);
            Check(shot.frame.flags==0,"inactive child not drawable");
            child.gameObject.activeInHierarchy=true; ReadLocalPlayerShot(shot); Apply(shot,pooled);
            Check(shot.frame.flags==1 && pooled.renderer.enabled,"hidden -> visible on same visual");
            filter.sharedMesh.vertexCount=0; ReadLocalPlayerShot(shot); Check((shot.frame.flags&1)==0,"empty child mesh hidden");
            filter.sharedMesh.vertexCount=3; ReadLocalPlayerShot(shot); Check((shot.frame.flags&1)==1,"child mesh gains geometry");
            filter.sharedMesh.indexCounts=new uint[]{0,0}; ReadLocalPlayerShot(shot); Check((shot.frame.flags&1)==0,"three vertices but neither submesh has indices");
            var mapped=new tk2dBaseSprite { Collection=new Collection(), renderer=child }; child.secondComponent=mapped;
            ReadLocalPlayerShot(shot); Check((shot.frame.flags&1)==0,"child tk2d valid metadata but no indices");
            p.sprite=mapped; ReadLocalPlayerShot(shot); Check((shot.frame.flags&1)==0,"shell resolved tk2d primary still needs indexed mesh");
            filter.sharedMesh.indexCounts[1]=3; ReadLocalPlayerShot(shot); Check((shot.frame.flags&1)==1,"tk2d child gains indices on second submesh");
            filter.sharedMesh=null; ReadLocalPlayerShot(shot); Check((shot.frame.flags&1)==0,"tk2d child metadata but no mesh");
            p.sprite=null; child.secondComponent=null; ReadLocalPlayerShot(shot); Check((shot.frame.flags&1)==0,"child mesh loses geometry");
            p.children.Clear(); var trail=new TrailRenderer(); p.children.Add(trail);
            ReadLocalPlayerShot(shot); Check((shot.frame.flags&1)==0,"empty trail"); trail.positionCount=1;
            ReadLocalPlayerShot(shot); Check((shot.frame.flags&1)==0,"one point trail");
            trail.positionCount=2; ReadLocalPlayerShot(shot); Check((shot.frame.flags&1)==1,"trail gains segment");
            trail.positionCount=0; ReadLocalPlayerShot(shot); Check((shot.frame.flags&1)==0,"trail drained");
            trail.positionCount=2;
            p.sprite=new tk2dBaseSprite { Collection=new Collection() }; p.sprite.renderer.enabled=false; p.sprite.FlipX=true;
            ReadLocalPlayerShot(shot); Check(shot.frame.flags==3,"hidden primary, drawable sibling, flip preserved");
            shot.frame.kind=2; shot.frame.template=38; shot.shell=false; int n=p.scans;
            ReadLocalPlayerShot(shot); Check(shot.frame.flags==2 && p.scans==n,"known hidden main ignores independent live trail");
            p.sprite.renderer.enabled=true; ReadLocalPlayerShot(shot); Check(shot.frame.flags==3 && p.scans==n,"known visible main");
            p.sprite.renderer.gameObject.activeInHierarchy=false; ReadLocalPlayerShot(shot); Check(shot.frame.flags==2 && p.scans==n,"known inactive main");
            p.sprite.renderer.enabled=false; p.sprite.renderer.gameObject.activeInHierarchy=true;
            shot.frame.kind=CompatShotShell.Kind; shot.frame.template=ushort.MaxValue; shot.shell=true;
            p.children.Clear(); ReadLocalPlayerShot(shot);
            Check(shot.frame.flags==2,"no drawable sibling; keep flip");
            var line=new LineRenderer(); p.children.Add(line); line.positionCount=1; ReadLocalPlayerShot(shot); Check(shot.frame.flags==2,"one line point");
            line.positionCount=2; ReadLocalPlayerShot(shot); Check(shot.frame.flags==3,"live line"); p.children.Clear();
            var sk=new SkinnedMeshRenderer {sharedMesh=new Mesh()}; p.children.Add(sk); ReadLocalPlayerShot(shot); Check(shot.frame.flags==2,"empty skinned");
            sk.sharedMesh.vertexCount=3; sk.sharedMesh.indexCounts=new uint[]{0,0}; ReadLocalPlayerShot(shot); Check(shot.frame.flags==2,"skinned vertices without indices");
            sk.sharedMesh.indexCounts[1]=3; ReadLocalPlayerShot(shot); Check(shot.frame.flags==3,"live skinned"); p.children.Clear();
            var ps=new ParticleSystem(); var psr=new ParticleSystemRenderer { localComponent=ps }; p.children.Add(psr);
            ReadLocalPlayerShot(shot); Check(shot.frame.flags==2,"zero particles");
            ps.particleCount=1; ReadLocalPlayerShot(shot); Check(shot.frame.flags==3,"live particles");
            psr.renderMode=ParticleSystemRenderMode.None; ReadLocalPlayerShot(shot); Check(shot.frame.flags==2,"live particles + None + trails off");
            ps.trails.enabled=true; ReadLocalPlayerShot(shot); Check(shot.frame.flags==3,"live particles + None + trails on");
            ps.particleCount=0; ReadLocalPlayerShot(shot); Check(shot.frame.flags==2,"no live particles even with trails on");
            p.throwAfterFill=true; try { ReadLocalPlayerShot(shot); throw new Exception("scan fault missing"); }
            catch(InvalidOperationException) { Check(playerShotBodyRenderers.Count==0,"scratch cleared after exception"); }
            // Prime visible, return BOTH actual objects; releasing disables the pooled renderer.
            shot.frame.flags=1; Apply(shot,pooled); Check(shot.visualPrimed && shot.appliedVisible,"primed visible before return");
            plugin.ReleaseTeammateShotToPool(shot);
            Check(!pooled.renderer.enabled && !pooled.gameObject.activeInHierarchy && plugin.teammateShotPool.Count==1 && plugin.rocketSyncTailState.neutralShotVisualPool.Count==1,"both returned, old appliedVisible opposite pooled state");
            var hidden=plugin.AcquireTeammateShot(null,7); var v=plugin.AcquireNeutralTeammateShotVisual("second");
            Check(ReferenceEquals(hidden,shot) && ReferenceEquals(v,pooled) && !hidden.visualPrimed && v.renderer.enabled && v.gameObject.activeInHierarchy,"same leases reacquired, renderer default on");
            hidden.neutralVisual=true; hidden.frame.flags=0; plugin.Attach(hidden,v,null);
            Check(!hidden.smoothHomingAngle,"null prefab");
            Check(!v.renderer.enabled && hidden.visualPrimed && !hidden.appliedVisible,"reuse visible -> hidden");
            plugin.ReleaseTeammateShotToPool(hidden);
            var visible=plugin.AcquireTeammateShot(null,9); var v2=plugin.AcquireNeutralTeammateShotVisual("third");
            Check(ReferenceEquals(visible,hidden) && ReferenceEquals(v2,v) && !visible.visualPrimed && !visible.appliedVisible && v2.renderer.enabled,"old hidden opposite acquire default");
            visible.frame.flags=1; plugin.Attach(visible,v2,rotating); Check(v2.renderer.enabled && visible.smoothHomingAngle,"reuse hidden -> rotating visible");
            // Hidden to hidden is the stale-cache trap: acquired renderer defaults on while old cache is false.
            visible.frame.flags=0; Apply(visible,v2); visible.neutralVisual=true; plugin.ReleaseTeammateShotToPool(visible);
            var h=plugin.AcquireTeammateShot(null,10); var v3=plugin.AcquireNeutralTeammateShotVisual("fourth");
            Check(ReferenceEquals(h,shot)&&ReferenceEquals(v3,pooled)&&v3.renderer.enabled&&!h.appliedVisible,"hidden pair reacquired with opposite default");
            Check(!h.smoothHomingAngle,"pooled rotation reset");
            rotating.shouldRotate=false;
            h.frame.flags=0; plugin.Attach(h,v3,rotating); Check(!v3.renderer.enabled && !h.smoothHomingAngle,"pooled hidden stays hidden without rotation");
            return checks;
        }
    }
}
namespace UnityEngine.SceneManagement { public enum Scene { Main } public static class SceneManager { public static Scene GetActiveScene(){return Scene.Main;} } }
'@
$cs += Read (Join-Path $root 'src/Networking/EtgMultiplayerCompatShotShellWire.cs')
$cs += 'namespace EtgMultiplayer { internal static partial class CompatShotShell { public static tk2dSprite CreateNeutral(string name){return new tk2dSprite();} } }'
Add-Type -TypeDefinition $cs -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
$count=[EtgMultiplayer.EtgMultiplayerPlugin]::RunVisibility()
Write-Host "PASS: $count source-sampling/receiver checks (modeled Unity; no game)"

# W3: exercise the same compiled sender, receiver and pool.
$type=[EtgMultiplayer.EtgMultiplayerPlugin]
$members=[Reflection.BindingFlags]'NonPublic,Public,Static,Instance'
function Invoke-Method($name,$target,[object[]]$values) {
    $method=$type.GetMethod($name,$members)
    if ($null -eq $method) { throw "Production projection missing: $name" }
    $method.Invoke($target,$values)
}
$plugin=[Activator]::CreateInstance($type)
$native=[Activator]::CreateInstance($type.GetNestedType('Children',[Reflection.BindingFlags]'NonPublic'),$true)
$shot=Invoke-Method AcquireTeammateShot $plugin @($null,[int]0)
$sprite=[UnityEngine.tk2dBaseSprite]::new()
$sprite.Collection=[UnityEngine.Collection]::new()
$sprite.FlipX=$true
$native.sprite=$sprite
$shot.frame.projectile=$native; $shot.frame.kind=2; $shot.frame.template=38
$shot.frame.id=42; $shot.productionLease=7
$view=[UnityEngine.tk2dSprite]::new()
$checks=0
function Require([bool]$v,$label){ if (!$v) {throw $label}; $script:checks++ }
Invoke-Method ReadLocalPlayerShot $null @($shot)
Invoke-Method Apply $null @($shot,$view)
Require ($view.renderer.enabled -and $shot.frame.flags -eq 3) 'known art not visible before handoff'
# A drawable sibling exists but is NOT the trail renderer. Stale lease must not bind.
$f=[UnityEngine.MeshFilter]::new(); $f.sharedMesh=[UnityEngine.Mesh]::new()
$f.sharedMesh.vertexCount=4; $f.sharedMesh.indexCounts=[uint32[]]@(6)
$body=[UnityEngine.MeshRenderer]::new(); $body.localComponent=$f
$native.children.Add($sprite.renderer); $native.children.Add($body)
Invoke-Method BindRegisteredTrailArt $null @($shot,$sprite,[uint32]42,[uint64]6)
Require ($null -eq $shot.boundTrailArt) 'stale lease bound'
Invoke-Method BindRegisteredTrailArt $null @($shot,$sprite,[uint32]42,[uint64]7)
Invoke-Method Apply $null @($shot,$view)
Require ([object]::ReferenceEquals($shot.boundTrailArt,$sprite) -and $shot.frame.flags -eq 3 -and $view.renderer.enabled) 'independent indexed mesh hidden'
$f.sharedMesh.indexCounts=[uint32[]]@(0)
Invoke-Method ReadLocalPlayerShot $null @($shot)
Invoke-Method Apply $null @($shot,$view)
Require ($shot.frame.flags -eq 2 -and !$view.renderer.enabled) 'own trail leaked or flip lost'
$f.sharedMesh.indexCounts=[uint32[]]@(6)
Invoke-Method ReadLocalPlayerShot $null @($shot)
Invoke-Method Apply $null @($shot,$view)
Require ($shot.frame.flags -eq 3 -and $view.renderer.enabled) 'independent geometry appeared after handoff but not visible'
Invoke-Method ReleaseTeammateShotToPool $plugin @($shot)
$again=Invoke-Method AcquireTeammateShot $plugin @($null,[int]0)
Require ([object]::ReferenceEquals($again,$shot) -and $null -eq $again.sampledTrailArt -and $null -eq $again.boundTrailArt -and $again.frame.flags -eq 0) 'pool retained trail state'
"PASS W3: $checks bound-trail sender/receiver/pool checks"
