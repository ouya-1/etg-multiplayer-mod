#requires -Version 7.0
# Compile the actual service and plugin adapters in memory; only native/game owners are spies.
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
foreach ($lib in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME ($lib + '.dll'))
}
$opts = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
function Read-Tree([string]$relative) {
    $path = Join-Path $root $relative
    $tree = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), $opts, $path)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
    $tree.GetRoot()
}
function Find-SourceMember($type, [string]$name) {
    $found = @($type.Members | Where-Object {
        if ($_ -is [FieldDeclarationSyntax]) { $_.Declaration.Variables.Identifier.ValueText -ccontains $name }
        else { $_.Identifier.ValueText -ceq $name }
    })
    if ($found.Count -ne 1) { throw "Expected exactly one ${name} in $($type.Identifier.ValueText), got $($found.Count)" }
    $found[0]
}

# Keep each selected declaration intact, including its type's actual modifiers.
function Project-Type($type, [string[]]$names) {
    $members = [MemberDeclarationSyntax[]]@(foreach ($name in $names) { Find-SourceMember $type $name })
    $type.WithMembers([SyntaxFactory]::List[MemberDeclarationSyntax]($members))
}

$zoom = Read-Tree 'src/Presentation/EtgMultiplayerCameraZoom.cs'
$room = Read-Tree 'src/World/EtgMultiplayerRoomPresentation.cs'
$music = Read-Tree 'src/World/EtgMultiplayerRoomMusic.cs'
$domain = $zoom.Members[0].Members
if ($zoom.Members[0].Name.ToString() -cne 'EtgMultiplayer' -or $domain.Count -ne 1 -or
    $domain[0].Identifier.ValueText -cne 'CameraZoom' -or $domain[0].Modifiers.ToString() -cne 'internal static') {
    throw 'Camera zoom must be a standalone namespace-level static domain'
}
$plugin = Find-SourceMember $music.Members[0] 'EtgMultiplayerPlugin'
$flow = Find-SourceMember $room.Members[0] 'RoomPresentationFlow'
$port = Find-SourceMember $plugin 'RoomPresentationPort'
$box = Find-SourceMember $plugin 'RoomPresentationState'
$portUsing = @($room.Usings | Where-Object { $_.Alias.Name.Identifier.ValueText -ceq 'RoomPresentationPort' })
if ($music.Members[0].Name.ToString() -cne 'EtgMultiplayer' -or $room.Members[0].Name.ToString() -cne 'EtgMultiplayer' -or
    $flow -isnot [ClassDeclarationSyntax] -or $flow.Modifiers.ToString() -cne 'internal static' -or
    $port -isnot [StructDeclarationSyntax] -or $portUsing.Count -ne 1) {
    throw 'Expected the production RoomPresentationFlow and its plugin value port'
}
$flowNames = 'SpecialCameraZoomContextMask','IsSpecialCameraZoomContextActive','TickCameraZoomBaseline',
    'NormalizeHostZoom','LocalZoomBaselineTarget','AcquireZoomLease','ApplyZoomLeaseRelative','ReleaseZoomLease','ResetCameraZoomLeases'
$adapterNames = @('ZoomLeaseBossIntro','ZoomLeaseBossCombat','ZoomLeaseBossDeath','ZoomLeasePastScene','ZoomLeaseRatMech',
    'ZoomLeaseMinigame','activeZoomLeases') + $flowNames
$portNames = 'owner','RoomPresentationPort','State','ClientBossIntro','HasBossDeath','PastSceneActive','MinigameActive',
    'PunchoutActive','ClientMechCameraApplied','BossCombatViewLeaseApplied','HasBossChildrenRetirements',
    'ReleaseMechCamera','ReleaseCombatView','ResetCombatView','ResetMechLease'
# Compile the original wrappers, their actual port and the zoom portion of the standalone flow.
$bindingMembers = [MemberDeclarationSyntax[]]@(
    Project-Type $box 'zoom'
    Project-Type $port $portNames
    Find-SourceMember $plugin 'roomPresentationState'
    foreach ($name in $adapterNames) { Find-SourceMember $plugin $name }
)
$binding = $plugin.WithMembers([SyntaxFactory]::List[MemberDeclarationSyntax]($bindingMembers))
$zoomFlow = Project-Type $flow $flowNames
$production = $portUsing[0].ToString() + [Environment]::NewLine + $zoom.ToFullString() + @"
namespace EtgMultiplayer {
$zoomFlow
$binding
}
"@

$native = @'
namespace UnityEngine {
    public static class Time { public static float unscaledTime; }
    public static class Mathf {
        public static float Abs(float value) { return System.Math.Abs(value); }
        public static float Min(float a,float b) { return System.Math.Min(a,b); }
        public static float Max(float a,float b) { return System.Math.Max(a,b); }
        public static float Clamp(float v,float lo,float hi) { return v < lo ? lo : v > hi ? hi : v; }
    }
}
public sealed class CameraController {
    public float OverrideZoomScale, CurrentZoomScale;
    public bool ManualControl;
    public int immediateCalls;
    public CameraController(float target,float current) { OverrideZoomScale=target; CurrentZoomScale=current; }
    public void SetZoomScaleImmediate(float value) { immediateCalls++; OverrideZoomScale=CurrentZoomScale=value; }
}
public sealed class Pixelator {
    public static Pixelator Instance;
    public static bool HasInstance { get { return Instance!=null; } }
}
public sealed class GameManager {
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance!=null; } }
    public static bool IsBossIntro;
    public bool IsLoadingLevel, IsPaused;
    public CameraController MainCameraController;
    public PlayerController PrimaryPlayer;
}
public class PrototypeDungeonRoom { public enum RoomCategory { NORMAL, BOSS } }
public class ProbeArea { public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory; }
public class ProbeRoom { public ProbeArea area; }
public class PlayerController { public ProbeRoom CurrentRoom; }
'@

$checks = @'
namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin {
    sealed class Mini { internal bool IsActive; }
    sealed class Owner {
        internal System.Action onReset;
        internal void ResetCombatView() { if (onReset!=null) onReset(); }
        internal void Reset() { if (onReset!=null) onReset(); }
    }
    readonly Mini minigameAuthority=new Mini();
    readonly Owner bossRoomViewLease=new Owner(), ratMechCameraLease=new Owner();
    bool clientBossIntro, pastSceneActive, punchout, clientMechCameraApplied, bossCombatViewLeaseApplied;
    object bossDeathView;
    System.Collections.Generic.List<int> bossChildrenRetirements;
    string trace="";
    bool IsParallelPunchoutActive(){return punchout;}
    void ReleaseClientMechCamera(){trace+="r"; clientMechCameraApplied=false;}
    void ReleaseBossCombatViewLease(GameManager gm,bool yielded){
        Check(gm==GameManager.Instance && !yielded,"reset release arguments"); trace+="b"; bossCombatViewLeaseApplied=false;
    }
    static int checks;
    static void Check(bool ok,string why){if(!ok)throw new System.Exception(why);checks++;}
    static void View(CameraController c,float target,float current,string why){
        Check(c.OverrideZoomScale==target && c.CurrentZoomScale==current,why);
    }
    static CameraController Camera(float target,float current){
        Time.unscaledTime=0; Pixelator.Instance=null; GameManager.IsBossIntro=false;
        var c=new CameraController(target,current); GameManager.Instance=new GameManager {MainCameraController=c};
        return c;
    }
    void Context(){
        var c=Camera(2,3); var g=GameManager.Instance;
        Check(ZoomLeaseBossIntro==1 && ZoomLeaseBossCombat==2 && ZoomLeaseBossDeath==4 && ZoomLeasePastScene==8 &&
            ZoomLeaseRatMech==16 && ZoomLeaseMinigame==32,"adapter bits");
        Check(SpecialCameraZoomContextMask(null)==1 && !IsSpecialCameraZoomContextActive(g),"null/normal context");
        g.IsLoadingLevel=true; Check(SpecialCameraZoomContextMask(g)==2,"loading");
        g.IsPaused=true; Check(SpecialCameraZoomContextMask(g)==6,"pause");
        GameManager.IsBossIntro=true; Check(SpecialCameraZoomContextMask(g)==14,"game boss intro");
        AcquireZoomLease(ZoomLeaseBossIntro,c); Check(SpecialCameraZoomContextMask(g)==30,"lease");
        clientBossIntro=true; Check(SpecialCameraZoomContextMask(g)==62,"client intro");
        bossDeathView=new object(); Check(SpecialCameraZoomContextMask(g)==126,"death");
        pastSceneActive=true; Check(SpecialCameraZoomContextMask(g)==254,"past");
        minigameAuthority.IsActive=true; Check(SpecialCameraZoomContextMask(g)==510,"minigame");
        punchout=true; Check(SpecialCameraZoomContextMask(g)==1022,"punchout");
        clientMechCameraApplied=true; Check(SpecialCameraZoomContextMask(g)==2046,"mech");
        bossCombatViewLeaseApplied=true; Check(SpecialCameraZoomContextMask(g)==4094,"boss combat");
        g.PrimaryPlayer=new PlayerController {CurrentRoom=new ProbeRoom()};
        Check(SpecialCameraZoomContextMask(g)==4094,"room without area");
        g.PrimaryPlayer.CurrentRoom.area=new ProbeArea {PrototypeRoomCategory=PrototypeDungeonRoom.RoomCategory.BOSS};
        Check(SpecialCameraZoomContextMask(g)==8190,"boss room");
        bossChildrenRetirements=new System.Collections.Generic.List<int>(); bossChildrenRetirements.Add(1);
        Check(SpecialCameraZoomContextMask(g)==16382 && IsSpecialCameraZoomContextActive(g),"retiring children");
    }
    void Baselines(){
        var c=Camera(2,3); var g=GameManager.Instance;
        GameManager.Instance=null; TickCameraZoomBaseline();
        g.MainCameraController=null; GameManager.Instance=g; TickCameraZoomBaseline();
        Check(LocalZoomBaselineTarget()==1 && NormalizeHostZoom(2)==2,"missing camera/manager");
        g.MainCameraController=c; c.ManualControl=true; TickCameraZoomBaseline();
        Check(LocalZoomBaselineTarget()==1,"manual is not baseline");
        c.ManualControl=false; TickCameraZoomBaseline();
        Check(LocalZoomBaselineTarget()==2 && NormalizeHostZoom(4)==2,"sample native baseline");
        g.IsPaused=true; c.OverrideZoomScale=5; Time.unscaledTime=10f; TickCameraZoomBaseline();
        g.IsPaused=false; Time.unscaledTime=10.599f; TickCameraZoomBaseline();
        Check(LocalZoomBaselineTarget()==2 && NormalizeHostZoom(4)==2,"special context cooldown");
        Time.unscaledTime=10f+0.6f; TickCameraZoomBaseline();
        Check(LocalZoomBaselineTarget()==5 && NormalizeHostZoom(10)==2,"cooldown equality admits a sample");
        g.IsPaused=true; TickCameraZoomBaseline(); g.IsPaused=false;
        c=g.MainCameraController=new CameraController(3,float.NaN); TickCameraZoomBaseline();
        Check(LocalZoomBaselineTarget()==3 && NormalizeHostZoom(3)==1,"replacement discards old cooldown");
        ApplyZoomLeaseRelative(ZoomLeaseBossCombat,c,0.5f,0.5f,true,false); View(c,1.5f,1.5f,"bad sampled current falls back to target");
        ReleaseZoomLease(ZoomLeaseBossCombat,c,false,false); View(c,3,3,"replacement baseline restored");
        var replacement=new CameraController(0.125f,0.25f);
        ApplyZoomLeaseRelative(ZoomLeasePastScene,replacement,0.1f,32f,true,false);
        View(replacement,0.125f,4f,"first acquire on another camera captures without tick; low bound follows baseline");
        ReleaseZoomLease(ZoomLeasePastScene,replacement,false,false); View(replacement,0.125f,0.25f,"independent current baseline");
        replacement=new CameraController(8f,9f);
        ApplyZoomLeaseRelative(ZoomLeasePastScene,replacement,2f,0.01f,true,false); View(replacement,8f,0.2f,"high bound follows baseline");
    }
    void Leases(){
        var c=Camera(2,3); TickCameraZoomBaseline();
        var b=new EtgMultiplayerPlugin();
        Check(b.activeZoomLeases==0 && b.LocalZoomBaselineTarget()==1 && b.NormalizeHostZoom(4)==4,"plugin instance isolation");
        AcquireZoomLease(ZoomLeaseBossDeath,null);
        Check(ApplyZoomLeaseRelative(ZoomLeaseMinigame,null,2,2,true,true)==1 && activeZoomLeases==0,"null acquire/apply");
        Check(ApplyZoomLeaseRelative(ZoomLeaseBossIntro,c,0.5f,0.5f,true,false)==1,"applied target return");
        View(c,1,1.5f,"relative values");
        AcquireZoomLease(ZoomLeaseBossCombat,c); AcquireZoomLease(ZoomLeaseBossCombat,c);
        Check(activeZoomLeases==3 && b.activeZoomLeases==0,"two lease bits, duplicate acquire");
        ReleaseZoomLease(ZoomLeaseRatMech,c,true,false); Check(activeZoomLeases==3,"unknown release");
        ReleaseZoomLease(ZoomLeaseBossIntro,c,true,true); View(c,1,1.5f,"non-final owner cannot restore");
        Check(activeZoomLeases==2,"remaining owner");
        ApplyZoomLeaseRelative(ZoomLeaseBossCombat,c,1.5f,0.75f,true,false); View(c,3,2.25f,"shared original baseline");
        ReleaseZoomLease(ZoomLeaseBossCombat,c,false,false); View(c,2,3,"last owner restores both");
        Check(activeZoomLeases==0,"released both bits");
        ApplyZoomLeaseRelative(1,c,0.5f,0.5f,true,false); c.OverrideZoomScale=6;
        ReleaseZoomLease(1,c,false,false); View(c,6,3,"external target retained independently");
        ApplyZoomLeaseRelative(1,c,0.5f,0.5f,true,false); c.CurrentZoomScale=7;
        ReleaseZoomLease(1,c,false,false); View(c,2,7,"external current retained independently");
        ApplyZoomLeaseRelative(1,c,0.5f,0.5f,false,false);
        c.CurrentZoomScale=1.5f; ReleaseZoomLease(1,c,false,false); View(c,2,1.5f,"target-only does not claim current");
        ApplyZoomLeaseRelative(1,c,0.5f,0.5f,true,false);
        c.OverrideZoomScale+=0.0009f; c.CurrentZoomScale+=0.0011f; float foreign=c.CurrentZoomScale;
        ReleaseZoomLease(1,c,false,false); View(c,2,foreign,"inside/outside ownership tolerance");
        ApplyZoomLeaseRelative(1,c,0.5f,0.5f,true,false); ReleaseZoomLease(1,c,false,true);
        View(c,1,1.5f,"explicit yield"); Check(activeZoomLeases==0,"yield drops bit");
        ReleaseZoomLease(1,c,false,false); View(c,1,1.5f,"repeated final release is inert");
        Time.unscaledTime=0.599f; TickCameraZoomBaseline(); Check(LocalZoomBaselineTarget()==2,"yield cooldown");
        Time.unscaledTime=0.6f; TickCameraZoomBaseline(); Check(LocalZoomBaselineTarget()==1,"yield cooldown end");
        ApplyZoomLeaseRelative(1,c,2,1,true,false); ReleaseZoomLease(1,null,false,false);
        Check(activeZoomLeases==0 && c.OverrideZoomScale==2,"null release drops ownership without restoring");
    }
    void ImmediateAndSwap(){
        var c=Camera(2,3); TickCameraZoomBaseline();
        ApplyZoomLeaseRelative(1,c,0.5f,0.25f,false,true); View(c,1,1,"immediate without Pixelator");
        c.CurrentZoomScale=7; ReleaseZoomLease(1,c,true,false); View(c,2,7,"no Pixelator retains foreign current");
        Check(c.immediateCalls==0,"no native setter fallback");
        Pixelator.Instance=new Pixelator();
        ApplyZoomLeaseRelative(1,c,0.5f,0.25f,false,true); View(c,1,1,"native immediate apply");
        c.CurrentZoomScale=7; ReleaseZoomLease(1,c,true,false);
        // Native immediate is target-gated and sets both values, even if current alone changed.
        Check(c.immediateCalls==2,"native immediate setter called for apply and restore"); View(c,2,2,"native target coupling");
        ApplyZoomLeaseRelative(1,c,0.5f,0.25f,true,true); c.OverrideZoomScale=6;
        ReleaseZoomLease(1,c,true,false); View(c,6,1,"foreign native target prevents restore"); Check(c.immediateCalls==3,"native setter skipped");
        ApplyZoomLeaseRelative(1,c,0.5f,0.5f,true,false);
        var other=GameManager.Instance.MainCameraController=new CameraController(6,7);
        ReleaseZoomLease(1,other,false,false); View(other,6,7,"replacement with foreign values"); View(c,1,1.5f,"no implicit write to old camera");
        ApplyZoomLeaseRelative(1,c,0.5f,0.5f,true,false);
        other.OverrideZoomScale=1; other.CurrentZoomScale=1.5f;
        ReleaseZoomLease(1,other,false,false); View(other,2,3,"legacy release witness is value, not camera identity");
    }
    void InvalidInput(){
        var c=Camera(float.NaN,float.PositiveInfinity); TickCameraZoomBaseline();
        Check(LocalZoomBaselineTarget()==1 && NormalizeHostZoom(2)==2,"invalid baseline ignored");
        ApplyZoomLeaseRelative(1,c,0.5f,float.PositiveInfinity,true,false); View(c,0.5f,4,"acquire invalid baselines and clamp infinite current");
        ReleaseZoomLease(1,c,false,false); View(c,1,1,"fallback to unity baseline");
        float v=ApplyZoomLeaseRelative(1,c,float.NaN,float.NegativeInfinity,true,false);
        Check(float.IsNaN(v) && float.IsNaN(c.OverrideZoomScale) && c.CurrentZoomScale==0.2f,"unsanitized relative NaN keeps native clamp semantics");
        ReleaseZoomLease(1,c,false,false);
        Check(float.IsNaN(c.OverrideZoomScale) && c.CurrentZoomScale==1,"NaN never matches ownership");
        Check(NormalizeHostZoom(float.NaN)==1 && NormalizeHostZoom(float.PositiveInfinity)==1 && NormalizeHostZoom(float.NegativeInfinity)==1,"nonfinite normalized ratio");
        Check(NormalizeHostZoom(-1)==0.05f && NormalizeHostZoom(100)==16,"ratio clamp");
    }
    void ResetOwnership(){
        var c=Camera(2,3); TickCameraZoomBaseline();
        ApplyZoomLeaseRelative(1,c,0.5f,0.8f,false,false); c.CurrentZoomScale=c.OverrideZoomScale;
        clientMechCameraApplied=bossCombatViewLeaseApplied=true;
        bossRoomViewLease.onReset=delegate {
            trace+="B"; Check(activeZoomLeases==0,"mask cleared before external resets");
            View(c,2,3,"reset handles native current converged to target");
        };
        ratMechCameraLease.onReset=delegate {trace+="R";};
        ResetCameraZoomLeases(); Check(trace=="rbBR","mech/boss releases then boss/mech final resets");
        bossRoomViewLease.onReset=null; ratMechCameraLease.onReset=null;
        c.OverrideZoomScale=4; c.CurrentZoomScale=4; TickCameraZoomBaseline();
        Check(LocalZoomBaselineTarget()==4 && NormalizeHostZoom(4)==1,"reset invalidates camera for fresh baseline");
        ApplyZoomLeaseRelative(1,c,0.5f,0.5f,true,false); c.OverrideZoomScale=7; c.CurrentZoomScale=8;
        ResetCameraZoomLeases(); View(c,7,8,"reset preserves external writes");
        GameManager.Instance=null; AcquireZoomLease(1,c); ResetCameraZoomLeases();
        Check(activeZoomLeases==0,"reset without native manager");
    }
    static void HotLoop(EtgMultiplayerPlugin p, CameraController c,int count) {
        for(int i=0;i<count;i++){
            p.TickCameraZoomBaseline(); p.ApplyZoomLeaseRelative(1,c,1,1,true,false); p.ReleaseZoomLease(1,c,false,false);
        }
    }
    public static int RunZoomCases(){
        checks=0;
        new EtgMultiplayerPlugin().Context();
        new EtgMultiplayerPlugin().Baselines();
        new EtgMultiplayerPlugin().Leases();
        new EtgMultiplayerPlugin().ImmediateAndSwap();
        new EtgMultiplayerPlugin().InvalidInput();
        new EtgMultiplayerPlugin().ResetOwnership();
        var p=new EtgMultiplayerPlugin(); var c=Camera(2,3); HotLoop(p,c,4096);
        long before=System.GC.GetAllocatedBytesForCurrentThread(); HotLoop(p,c,32768);
        long bytes=System.GC.GetAllocatedBytesForCurrentThread()-before;
        Check(bytes==0 && p.activeZoomLeases==0 && c.OverrideZoomScale==2 && c.CurrentZoomScale==3,"hot path allocation or drift");
        return checks;
    }
}}
'@

$thresholds = @'
namespace EtgMultiplayer {
public static class ZoomThresholds {
    public static int Check() {
        if (!CameraZoom.MatchesApplied(0.001f,0f) || !CameraZoom.MatchesApplied(-0.001f,0f) ||
            CameraZoom.MatchesApplied(0.001001f,0f) || CameraZoom.MatchesApplied(float.NaN,1f) ||
            CameraZoom.MatchesApplied(float.PositiveInfinity,float.PositiveInfinity))
            throw new System.Exception("inclusive 0.001 ownership boundary");
        if (CameraZoom.Normalize(4,float.NaN)!=4 || CameraZoom.Normalize(4,float.PositiveInfinity)!=4 ||
            CameraZoom.Normalize(4,0f)!=4 || CameraZoom.Normalize(4,11f)!=4 ||
            CameraZoom.Normalize(0.1f,0.1f)!=1 || CameraZoom.Normalize(10f,10f)!=1 ||
            CameraZoom.Normalize(float.MaxValue,0.1f)!=1)
            throw new System.Exception("denominator fallback / overflow / inclusivity");
        return 12;
    }
}}
'@
Add-Type -TypeDefinition (($production,$native,$checks,$thresholds) -join [Environment]::NewLine) -CompilerOptions '/langversion:5'
$behavior = [EtgMultiplayer.EtgMultiplayerPlugin]::RunZoomCases()
$bounds = [EtgMultiplayer.ZoomThresholds]::Check()
"PASS W13-12: C#5 syntax 3/3; production camera service + $($flowNames.Count) flow methods + $($adapterNames.Count) adapter members; behavior $behavior, numeric cases $bounds; 32768 warmed tick/apply/release cycles 0 B."
