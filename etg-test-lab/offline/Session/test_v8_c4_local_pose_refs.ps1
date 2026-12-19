#requires -Version 7.0
# V8-C4. Index all partials but compile only the real pose cache/sampler with game stand-ins.
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $repo 'tools/test_input_index.ps1')
$files = 'src/Session/EtgMultiplayerModNetworkHeartbeat.cs','src/Gameplay/Combat/EtgMultiplayerModEnemyLifecycle.cs'
$prior = foreach ($file in $files) {
    $lines = git --no-optional-locks -C $repo show --no-ext-diff --no-textconv "ec20eb532c76b54964375701193ee3deae2860b6:$file"
    if ($LASTEXITCODE) { throw "Missing C4 baseline for $file" }
    @{Path=(Join-Path $repo $file);Text=($lines -join [char]10)}
}
# Preserve the original post-C4 census and whole-file reset comparison at the
# pre-Phase-2 boundary, in addition to checking the actual Phase 2 owners.
$phaseStart = foreach ($file in $files) {
    $lines = git --no-optional-locks -C $repo show "380f8a1a:$file"
    if ($LASTEXITCODE) { throw "Missing Phase 2 starting layout for $file" }
    @{ Path=(Join-Path $repo $file); Text=($lines -join [char]10) }
}
$startIndex = New-TestInputIndex -VirtualSource $phaseStart
$old = New-TestInputIndex -VirtualSource $prior
$idx = New-TestInputIndex -SourceDirectory (Join-Path $repo 'src')
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$coreType = 'EtgMultiplayer.LocalPoseRefsCore'
$core = Get-TestMember -Index $idx -Id "T:$coreType"
$owner = Get-TestMember -Index $idx -Id "F:$plugin.localPoseRefs"
if ($core.Path -ne (Join-Path $repo 'src/Session/EtgMultiplayerLocalPoseRefsCore.cs') -or
    $core.Node.Modifiers.ToString() -cne 'internal sealed' -or
    $core.Node.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -or
    $idx.Compilation.GetTypeByMetadataName($plugin + '+LocalPoseRefsCore') -or $owner.Path -ne $prior[0].Path -or
    $owner.Node.ToString() -cne 'private readonly LocalPoseRefsCore localPoseRefs = new LocalPoseRefsCore();') { throw 'C4 ownership' }
function Fields($index) {
    $type = $index.Compilation.GetTypeByMetadataName($plugin)
    [Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers',[type[]]@()).Invoke($type,[object[]]@()) |
        Where-Object { $_.Kind.ToString() -eq 'Field' -and !$_.IsStatic -and !$_.IsImplicitlyDeclared }
}
$before = @(Fields $old)
$after = @(Fields $idx)
if (@($after | Where-Object { $_.Type.ToString() -ceq $coreType }).Count -ne 1) { throw 'duplicate owner' }
foreach ($i in 0,1) {
    $path = $prior[$i].Path
    $a = @($before | Where-Object { $_.DeclaringSyntaxReferences[0].SyntaxTree.FilePath -eq $path })
    $b = @($after | Where-Object { $_.DeclaringSyntaxReferences[0].SyntaxTree.FilePath -eq $path })
    $previous = @(Fields $startIndex | Where-Object { $_.DeclaringSyntaxReferences[0].SyntaxTree.FilePath -eq $path })
    $removed = @('activeTransportKind,hybridHostTransport,lastSentIdentity,udpTransport', 'companionAdmissionSuppressed,enemyDummiesFrame,lastStateBackpressureAt,spawningDummy')
    $added = @('heartbeatIdentity,hostTransportSelection,sessionUdp','enemyReplicaAdmission')
    if ($a.Count -ne @(48,59)[$i] -or $previous.Count -ne @(45,59)[$i] -or $b.Count -ne @(44,56)[$i] -or
        (($previous.Name | Where-Object { $_ -cnotin $b.Name } | Sort-Object) -join ',') -cne $removed[$i] -or
        (($b.Name | Where-Object { $_ -cnotin $previous.Name } | Sort-Object) -join ',') -cne $added[$i]) {
        throw "C4 fields: $path $($a.Count) -> $($previous.Count) -> $($b.Count)"
    }
}
$legacy = 'localPoseSprite','localPoseAnimator','localPoseClip','localPoseClips'
foreach ($name in $legacy) {
    $a = Get-TestMember -Index $old -Id "F:$plugin.$name"
    $b = Get-TestMember -Index $idx -Id "F:$coreType.$name"
    if ($a.Node.ToString() -cne $b.Node.ToString()) { throw "Changed storage: $name" }
}
$commands = 'ResolveAnimator','ClipChanged','RememberClip','ClearRefs'
if ($core.Node.Members.Count -ne 8) { throw 'Unexpected storage/API' }
foreach ($m in $core.Node.Members) {
    if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { continue }
    if ($m -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or
        $m.Identifier.ValueText -cnotin $commands -or $m.ParameterList.ToString() -match '\b(ref|out)\b' -or
        $m.ReturnType.ToString() -cnotin 'tk2dSpriteAnimator','bool','void') { throw "Unexpected API: $m" }
}
function Violations($index) {
    foreach ($tree in $index.Compilation.SyntaxTrees) {
        if ($tree.ToString() -cnotmatch 'localPose(Sprite|Animator|Clip|Refs)|\\[uU]') { continue }
        foreach ($t in $tree.GetRoot().DescendantTokens()) {
            if ($t.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken) { continue }
            if ($tree.FilePath -eq $core.Path -and $core.Node.Span.Contains($t.Span)) { continue }
            if ($t.ValueText -cin $legacy) {
                if ($t.Parent.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and
                    $t.Parent.Parent.Left -eq $t.Parent) { 'write' } else { 'legacy' }
            }
            if ($t.ValueText -cne 'localPoseRefs') { continue }
            if ($tree.FilePath -eq $owner.Path -and $t.Parent -eq $owner.Node.Declaration.Variables[0]) { continue }
            $use = $t.Parent.Parent
            if ($use -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -or
                $use.Name.ToString() -cnotin $commands -or $use.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax]) { 'alias/write' }
        }
    }
}
$bad = New-TestInputIndex -VirtualSource @(@{Path='bad.cs';Text=@'
class Bad { void M(){
    localPoseSprite=null; localPoseAnimator=null; localPoseClip=null; localPoseClip\u0073=null;
    var alias=localPoseRefs; this.localPoseRefs=null; Call(ref localPoseRefs, out localPoseRefs);
    localPoseRefs.localPoseSprite=null;
} }
'@})
$neg = @(Violations $bad)
$historic = @(Violations $old)
$issues = @(Violations $idx)
if ($neg.Count -ne 10 -or @($historic -ceq 'write').Count -ne 8 -or $issues.Count) {
    throw "C4 controls=$($neg.Count) historical=$historic issues=$issues"
}
function Slice($text,$start,$end) {
    $a = $text.IndexOf($start,[StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing $start" }
    $b = $text.IndexOf($end,$a+$start.Length,[StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing $end" }
    $text.Substring($a,$b-$a)
}
$heart = [IO.File]::ReadAllText($prior[0].Path)
$life = [IO.File]::ReadAllText($prior[1].Path).Replace([string][char]13,'').TrimEnd()
$clear = Slice $prior[1].Text 'localPoseSprite = null;' 'DrawSmoothing.ClearAll();'
# Replay only the independently migrated, non-pose fields and call sites on the
# pre-Phase-2 snapshot. Compare the entire working lifecycle file, not HEAD to itself.
$expectedLife = $phaseStart[1].Text
$changes = @(
    ,@("        // R81：出生这一拍被创建作用域/同伴判据拒绝登记的次数。`n        private long companionAdmissionSuppressed;",
        '        private readonly EnemyReplicaAdmissionRuntimeCore enemyReplicaAdmission = new EnemyReplicaAdmissionRuntimeCore();')
    ,@("        private float lastStateBackpressureAt = -100f;`n        private bool spawningDummy;`n", '')
    ,@('if (spawningDummy) return;', 'if (enemyReplicaAdmission.IsSpawningDummy) return;')
    ,@('companionAdmissionSuppressed++;', 'enemyReplicaAdmission.RecordSuppressedCompanion();')
    ,@('spawningDummy = true;', 'enemyReplicaAdmission.BeginDummySpawn();')
    ,@('finally { spawningDummy = false; }', 'finally { enemyReplicaAdmission.EndDummySpawn(); }')
    ,@('bool previousSpawningDummy = spawningDummy;', 'bool previousSpawningDummy = enemyReplicaAdmission.IsSpawningDummy;')
    ,@('finally { spawningDummy = previousSpawningDummy; }', 'finally { enemyReplicaAdmission.EndDummySpawn(previousSpawningDummy); }')
    ,@("        private int enemyDummiesFrame = -1;`n`n", '')
    ,@('enemyDummiesFrame != Time.frameCount', 'enemyReplicaAdmission.NeedsDummyRoomCheck(Time.frameCount)')
    ,@('enemyDummiesFrame = Time.frameCount;', 'enemyReplicaAdmission.CacheDummyRoomFrame(Time.frameCount);')
    ,@('lastStateBackpressureAt = now;', 'enemyReplicaAdmission.RecordStateBackpressure(now);')
    ,@('now, lastStateBackpressureAt, peerCongested', 'now, enemyReplicaAdmission.StateBackpressureAt, peerCongested')
    ,@('enemyMissingClears++;', 'enemyReplicaRecovery.RecordMissingClear();')
    ,@('enemyDummiesFrame = -1;', 'enemyReplicaAdmission.InvalidateDummyRoomFrame();')
    ,@('hasPlayerDustSeen = false;', 'playerDustSequenceGate.Reset();')
    ,@('hasConsumablePickupVfxSeen = false;', 'consumablePickupVfxGate.Reset();')
    ,@('latestClientRoomSequence = clientRoomClearCycle = 0;', 'networkRoomLedger.ResetClientRoomEvidence();')
    ,@('evictedEnemyTombstoneCount = 0;', 'enemyReplicaRecovery.ResetFloorEvictions();')
    ,@('enemyRecoveryTimer = 0f;', 'enemyReplicaRecovery.ResetRecovery();')
    ,@('currentRoomSealed = false;', 'currentRoomSealSnapshot.ClearOnEnemyReset();')
    ,@('environmentState.environmentLogSuppressed = chestCarryLogSuppressed = 0;',
      'environmentState.logSuppression.ResetAfterChestClear(chestCarryFloorPlan.ClearSuppressedLogs());')
)
foreach ($change in $changes) {
    if (!$expectedLife.Contains($change[0])) {throw "Missing independent lifecycle migration: $($change[0])"}
    $expectedLife=$expectedLife.Replace($change[0],$change[1])
}
if ($phaseStart[1].Text.Replace('localPoseRefs.ClearRefs();',$clear.TrimEnd()) -cne $prior[1].Text.TrimEnd() -or
    $life -cne $expectedLife.TrimEnd()) {throw 'Lifecycle reset drift'}
$pose = Slice $heart 'tk2dSpriteAnimator pa = localPoseRefs.ResolveAnimator(ps);' '                        if (ps != null)'
$fields = Slice $heart 'private readonly LocalPoseRefsCore localPoseRefs' 'private void TickSend('
$hollow = Get-Content -Raw -LiteralPath (Join-Path $repo 'src/Presentation/EtgMultiplayerHollowPresentation.cs')
$rules = Slice $hollow 'internal static bool PlayablePoseClip(' '// BankMaskItem changes'
$present = Get-Content -Raw -LiteralPath (Join-Path $repo 'src/Presentation/EtgMultiplayerPlayerPresentation.cs')
$lookup = Slice $present 'private static bool PlayablePoseClip(' 'private static byte ClassifyOverrideAnimationLibrary('
$code = @"
using System;
using EtgMultiplayer;
$([IO.File]::ReadAllText($core.Path))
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
        r.ClearRefs();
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
"PASS C4 sources=$($idx.Sources.Count) fields=48->45->44/59->59->56 writes=8->0 controls=$($neg.Count) $result C#5 native=false"
