#requires -Version 7.0
# V8-C4. Index all partials but compile only the real pose cache/sampler with game stand-ins.
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $PSScriptRoot '../../support/t3/Session/HighLockSources.ps1') (Join-Path $repo 'src')
$idx = New-TestInputIndex -SourceDirectory (Join-Path $repo 'src')
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$coreType = 'EtgMultiplayer.LocalPoseRefsCore'
$core = Get-TestMember -Index $idx -Id "T:$coreType"
$owner = Get-TestMember -Index $idx -Id "F:$plugin.localPoseRefs"
if ($owner.Node.Declaration.Variables.Count -ne 1 -or $owner.Node.Modifiers.Text -cnotcontains 'private' -or $owner.Node.Modifiers.Text -cnotcontains 'readonly' -or
    $owner.Node.Modifiers.Text -ccontains 'static') { throw 'Pose references must belong to one plugin instance' }
$legacy = 'localPoseSprite','localPoseAnimator','localPoseClip','localPoseClips'
$commands = 'ResolveAnimator','ClipChanged','RememberClip','ClearRefs'
foreach ($member in $core.Node.Members) {
    if ($member.Modifiers.Text -ccontains 'static') { throw "Shared pose state: $member" }
    if ($member.Modifiers.Text -ccontains 'private') { continue }
    if ($member -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or
        $member.Identifier.ValueText -cnotin $commands -or $member.ParameterList.ToString() -match '\b(ref|out)\b' -or
        $member.ReturnType.ToString() -cnotin 'tk2dSpriteAnimator','bool','void') { throw "Unexpected API: $member" }
}
function Violations($index) {
    foreach ($tree in $index.Compilation.SyntaxTrees) {
        if ($tree.ToString() -cnotmatch 'localPose(Sprite|Animator|Clip|Refs)|LocalPoseRefsCore|\\[uU]') { continue }
        foreach ($t in $tree.GetRoot().DescendantTokens()) {
            if ($t.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken) { continue }
            if ($tree.FilePath -eq $core.Path -and $core.Node.Span.Contains($t.Span)) { continue }
            if ($tree.FilePath -eq $owner.Path -and $owner.Node.Span.Contains($t.Span)) { continue }
            if ($t.ValueText -ceq 'LocalPoseRefsCore') { 'second owner' }
            if ($t.ValueText -cin $legacy) {
                if ($t.Parent.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and
                    $t.Parent.Parent.Left -eq $t.Parent) { 'write' } else { 'legacy' }
            }
            if ($t.ValueText -cne 'localPoseRefs') { continue }
            $use = $t.Parent.Parent
            if ($use -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -or
                $use.Name.ToString() -cnotin $commands -or $use.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax]) { 'alias/write' }
        }
    }
}
$bad = New-TestInputIndex -VirtualSource @(@{Path='bad.cs';Text=@'
class Bad { void M(){
    localPoseSprite=null; localPoseAnimator=null; localPoseClip=null; localPoseClip\u0073=null;
    localPoseSprite=ps; localPoseAnimator=pa; localPoseClip=current; localPoseClips=clips;
    var alias=localPoseRefs; this.localPoseRefs=null; Call(ref localPoseRefs, out localPoseRefs);
    localPoseRefs.localPoseSprite=null;
    var other=new LocalPoseRefsCore();
} }
'@})
$neg = @(Violations $bad)
$issues = @(Violations $idx)
if ($neg.Count -ne 15 -or @($neg -ceq 'write').Count -ne 8 -or $issues.Count) {
    throw "C4 controls=$neg issues=$issues"
}
$life = (Get-TestMember -Index $idx -Id "M:$plugin.ClearEnemies").Node
$clear = Get-T3Statement $life 'localPoseRefs.ClearRefs();'
$smoothing = Get-T3Statement $life 'DrawSmoothing.ClearAll();'
if ($clear.Parent -ne $life.Body -or $clear.SpanStart -ge $smoothing.SpanStart -or
    $life.DescendantTokens().ValueText -cmatch '^localPose(Pilot|ClipIndex|OverrideKind)$') {
    throw 'ClearEnemies must release only pose references before clearing smoothing'
}
$tick = (Get-TestMember -Index $idx -Id "M:$plugin.TickSend(System.Single)").Node
$pose = Get-T3Statements $tick 'var:pa' 'if:sourceLibrary != null'
$fields = (New-TestProjection -Index $idx -MemberIds @(
    $owner.Id, "T:$plugin.ModNetworkHeartbeatTailState", "F:$plugin.modNetworkHeartbeatTailState", "F:$plugin.localPoseOverrideKind"
)).Code
$rules = Get-T3Members HollowPresentation 'PlayablePoseClip PoseClipIndexByName' HollowPosePresentation
$lookup = Get-T3Members GhostExploration 'PlayablePoseClip PoseClipIndexByName'
$code = @"
using System;
using EtgMultiplayer;
namespace EtgMultiplayer { $($core.Source) }
    class UnityObject {
        public bool destroyed;
        public static bool operator ==(UnityObject a,UnityObject b) {
            if (ReferenceEquals(a,null)) return ReferenceEquals(b,null) || b.destroyed;
            if (ReferenceEquals(b,null)) return a.destroyed;
            return ReferenceEquals(a,b);
        }
        public static bool operator !=(UnityObject a,UnityObject b) { return !(a==b); }
        public override bool Equals(object value) { return ReferenceEquals(this,value); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    class tk2dBaseSprite : UnityObject {
        public int reads;
        public tk2dSpriteAnimator animator;
        public T GetComponent<T>() { reads++; return (T)(object)animator; }
    }
    class tk2dSpriteAnimator : UnityObject {
        public tk2dSpriteAnimation Library;
        public tk2dSpriteAnimationClip CurrentClip;
    }
    class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
    class tk2dSpriteAnimationClip {
        public enum WrapMode { Loop, LoopSection }
        public WrapMode wrapMode;
        public int loopStart;
        public int[] frames=new int[1];
        public string name;
    }
namespace EtgMultiplayer { internal static class HollowPosePresentation { $rules } }
public class PoseTest {
    $fields
    $lookup
    const byte OverrideAnimNone=0, FlagPilotPose=32;
    static class CompatShadowCharacter { public static bool IsCustomIdentity(int c){ return c==99; } }
    bool GhostWantsShip(){ return false; }
    byte ClassifyOverrideAnimationLibrary(object pc,tk2dSpriteAnimation lib){return OverrideAnimNone;}
    static class Mathf { public static int Clamp(int x,int a,int b){return Math.Max(a,Math.Min(x,b));} }
    static class EnemyChildPlayback { public static int ReadFrame(tk2dSpriteAnimator a){return 7;} }
    tk2dSpriteAnimation PilotPoseLibrary;
    void ClearPose() { $clear }
    int Sample(tk2dBaseSprite ps, int character) {
        byte clipIdx=0, frameIdx=0, flags=0;
        object pc=null;
        $pose
        return (frameIdx<<8) | clipIdx;
    }
    static int checks;
    static void Check(bool ok,string why){ if(!ok) throw new Exception(why); checks++; }
    public static string Run(){
        var p=new PoseTest();
        var other=new PoseTest();
        var r=p.localPoseRefs;
        var s=new tk2dBaseSprite();
        Check(r.ResolveAnimator(s)==null && s.reads==1,"missing component");
        var a=s.animator=new tk2dSpriteAnimator();
        Check(r.ResolveAnimator(s)==a && r.ResolveAnimator(s)==a && s.reads==2,"retry then hit");
        Check(r.ResolveAnimator(null)==null && r.ResolveAnimator(s)==a && s.reads==2,"null preserves cache");
        var dead=new tk2dBaseSprite { destroyed=true };
        Check(r.ResolveAnimator(dead)==null && dead.reads==0 && r.ResolveAnimator(s)==a && s.reads==2,"Unity null");
        a.destroyed=true;
        var b=s.animator=new tk2dSpriteAnimator();
        Check(r.ResolveAnimator(s)==b && s.reads==3,"destroyed animator");
        var second=new tk2dBaseSprite { animator=b };
        Check(r.ResolveAnimator(second)==b && second.reads==1,"sprite changed");
        Check(other.localPoseRefs.ResolveAnimator(second)==b && second.reads==2,"independent cache");
        var clip=b.CurrentClip=new tk2dSpriteAnimationClip {name="run"};
        var alias=new tk2dSpriteAnimationClip {name="run"};
        var lib=p.PilotPoseLibrary=b.Library=new tk2dSpriteAnimation { clips=new[]{alias,clip} };
        Check(p.Sample(second,0)==1793,"normal uses identity");
        Check(p.Sample(second,99)==1792,"pilot mode uses name");
        Check(p.Sample(second,0)==1793,"normal restored");
        lib.clips=new tk2dSpriteAnimationClip[]{null,null,alias};
        Check(p.Sample(second,0)==1794,"new library old current by name");
        var invalid=new tk2dSpriteAnimationClip {name="run",wrapMode=tk2dSpriteAnimationClip.WrapMode.LoopSection,loopStart=1};
        lib.clips=new[]{invalid,alias};
        Check(p.Sample(second,99)==1793,"ignore unplayable name match");
        b.CurrentClip=invalid;
        Check(p.Sample(second,99)==255,"invalid current cannot supply a pilot frame");
        b.CurrentClip=clip;
        lib.clips=new tk2dSpriteAnimationClip[257];
        lib.clips[254]=clip;
        Check(p.Sample(second,99)==1792+254,"pilot 254 valid");
        lib.clips=new tk2dSpriteAnimationClip[257];
        lib.clips[255]=clip;
        Check(p.Sample(second,99)==255,"pilot 255 sentinel");
        Check(p.Sample(second,0)==1792+255,"normal 255 valid");
        lib.clips=new tk2dSpriteAnimationClip[257];
        lib.clips[256]=clip;
        lib.clips[4]=new tk2dSpriteAnimationClip {name="idle"};
        Check(p.Sample(second,0)==4,"normal 256 idle fallback");
        lib.clips=new[]{alias,clip};
        Check(p.Sample(second,99)==1792 && !r.ClipChanged(clip,lib.clips),"seed clear");
        p.localPoseOverrideKind=3;
        p.ClearPose();
        Check(!r.ClipChanged(null,null) && r.ClipChanged(clip,lib.clips) &&
            p.modNetworkHeartbeatTailState.localPosePilot && p.modNetworkHeartbeatTailState.localPoseClipIndex==0 &&
            p.localPoseOverrideKind==3,"refs only");
        Check(other.localPoseRefs.ResolveAnimator(second)==b && second.reads==2,"clear isolated");
        Check(p.Sample(second,0)==1793 && second.reads==3,"reacquire");
        int sum=0;
        for(int i=0;i<10000;i++) p.Sample(second,0);
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<100000;i++) sum+=p.Sample(second,0);
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(sum==179300000 && bytes==0 && second.reads==3,"warm cache allocations or refetch");
        return "checks="+checks+" warm=100000 bytes="+bytes;
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
$result = [PoseTest]::Run()
"PASS C4 sources=$($idx.Sources.Count) controls=$($neg.Count) $result C#5 native=false"
