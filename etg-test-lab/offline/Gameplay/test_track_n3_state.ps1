#requires -Version 7.0
# N3: in-memory C# 5 projections only. No generated source, executable or temp output.
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

function Resolve-N3Source([string]$root,[string]$name) {
    $files = @(Get-ChildItem -LiteralPath $root -Recurse -File -Filter $name | Where-Object Name -ceq $name)
    if ($files.Count -ne 1) { throw "Expected one $name, found $($files.Count)" }
    $files[0].FullName
}

function Invoke-N3Fixture([string[]]$code,[string]$main) {
    $parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
        [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(foreach ($unit in $code) {
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($unit,$parse,"unit$($unit.Length).cs")
    })
    $refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(foreach ($path in [AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator)) {
        if ([IO.Path]::GetFileName($path) -match '^System\..*\.dll$') {
            [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path)
        }
    })
    $opts = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
        [Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication).WithMainTypeName($main).WithOptimizationLevel(
        [Microsoft.CodeAnalysis.OptimizationLevel]::Release)
    $comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('N3'+[guid]::NewGuid().ToString('N'),$trees,$refs,$opts)
    $stream = [IO.MemoryStream]::new()
    $log = [IO.StringWriter]::new()
    $stdout = [Console]::Out
    try {
        $emit = $comp.Emit($stream)
        if (!$emit.Success) {
            $errors = @($emit.Diagnostics | Where-Object { $_.Severity -eq 'Error' })
            throw ("C# 5 compilation failed: " + ($errors -join [Environment]::NewLine))
        }
        $assembly = [Reflection.Assembly]::Load($stream.ToArray())
        [Console]::SetOut($log)
        $rc = $assembly.EntryPoint.Invoke($null,$null)
        [pscustomobject]@{ ExitCode = $rc; Lines = $log.ToString().TrimEnd() -split '\r?\n' }
    } finally {
        [Console]::SetOut($stdout)
        $log.Dispose()
        $stream.Dispose()
    }
}

if ($MyInvocation.InvocationName -eq '.') { return }

$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$src = Join-Path $repo 'src'
$baseline = '93397a5425f36c4e94cf6c8a3e28b6db15b3798a'
function Plugin([string]$text) {
    $parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
        [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text,$parse)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq 'Error').Count) { throw 'Invalid C# 5' }
    $cl = $tree.GetRoot().Members[0].Members[0]
    if ($cl.Identifier.ValueText -cne 'EtgMultiplayerPlugin') { throw 'Unexpected owner' }
    $cl
}
function Fields($cl) {
    foreach ($member in $cl.Members) {
        if ($member -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -or
            'static' -in $member.Modifiers.Text -or 'const' -in $member.Modifiers.Text) { continue }
        foreach ($v in $member.Declaration.Variables) {
            [pscustomobject]@{Name=$v.Identifier.ValueText; Decl=$member.Declaration.Type.ToString()+' '+$v.ToString();
                Mods=$member.Modifiers.Text -join ' '; Node=$member}
        }
    }
}
function OtherMembers($cl,$holder) {
    foreach ($member in $cl.Members) {
        if ($member.Identifier.ValueText -ceq $holder) { continue }
        if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            'static' -notin $member.Modifiers.Text -and 'const' -notin $member.Modifiers.Text) { continue }
        $member.ToString()
    }
}
$classes = @{}
foreach ($row in @(
    'DeathStream DeathStreamState deathStreamState 24 1 24'
    'GhostShots GhostShotState ghostShotState 21 2 20'
    'GunSoulWorldRecovery GunSoulWorldRecoveryState gunSoulWorldState 19 12 8'
)) {
    $name,$holder,$id,$before,$after,$count = $row.Split(' ')
    $file = Resolve-N3Source $src "EtgMultiplayer$name.cs"
    $rel = [IO.Path]::GetRelativePath($repo,$file).Replace('\','/')
    $prior = git --no-optional-locks -C $repo show "${baseline}:$rel"
    if ($LASTEXITCODE) { throw "Baseline missing $rel" }
    $old = Plugin ($prior -join "`n")
    $new = Plugin ([IO.File]::ReadAllText($file).Replace("`r`n","`n"))
    $classes[$name] = $new
    $inner = @($new.Members | Where-Object { $_.Identifier.ValueText -ceq $holder })
    if ($inner.Count -ne 1 -or ($inner[0].Modifiers.Text -join ' ') -cne 'private sealed') { throw $holder }
    $left = @(Fields $old)
    $right = @(Fields $new)
    $moved = @(Fields $inner[0])
    if ($left.Count -ne $before -or $right.Count -ne $after -or $moved.Count -ne $count -or
        $right[0].Mods -cne 'private readonly' -or $right[0].Decl -cne "$holder $id = new $holder()") { throw "Field cap $name" }
    if ($name -eq 'GhostShots' -and $right[1].Name -cne 'receivedGhostShotSequence') { throw 'Cross-file cursor' }
    if ($name -eq 'GunSoulWorldRecovery' -and ($moved.Name -join ' ') -cne
        'gunSoulWorldHistory gunSoulWorldObjects gunSoulWorldPending gunSoulWorldEnd gunSoulWorldObjectSequence gunSoulOnlineRevival gunSoulOnlineRevivalFailed gunSoulWorldRequestAt') { throw 'Gun Soul ownership' }
    $rest = @($right | Select-Object -Skip 1)
    foreach ($field in $left) {
        $match = @(($moved+$rest) | Where-Object Name -ceq $field.Name)
        if ($match.Count -ne 1 -or $match[0].Decl -cne $field.Decl -or
            $match[0].Mods.Replace('public','private') -cne $field.Mods) { throw "Field contract $($field.Name)" }
    }
    $priorInit = @($left | Where-Object Decl -match '=')
    $nextInit = @(($moved+$rest) | Where-Object Decl -match '=')
    if (($priorInit.Name -join ',') -cne ($nextInit.Name -join ',')) { throw "Initialization order $name" }
    $priorMethods = (OtherMembers $old $holder) -join "`n"
    $nextMethods = (OtherMembers $new $holder) -join "`n"
    if ($nextMethods.Replace("$id.",'') -cne $priorMethods) { throw "Changed behavior $name" }
    "PASS $name $before->$after holder=$count"
}
function Select-Members($owner,[string[]]$names) {
    foreach ($name in $names) {
        $nodes = @($owner.Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or $name -cin $_.Declaration.Variables.Identifier.ValueText })
        if ($nodes.Count -ne 1) { throw "Projection $name" }
        $nodes[0].ToString()
    }
}
$members = @(
    Select-Members $classes.DeathStream @('DeathStreamState','deathStreamState','ClearDeathStreamState','NextDeathStreamSeq')
    Select-Members $classes.GhostShots @('GhostShot','GhostShotEmitter','GhostShotState','ghostShotState','receivedGhostShotSequence','ClearGhostShots')
    $soul = $classes.GunSoulWorldRecovery
    foreach ($item in $soul.Members) {
        if ($item.Identifier.ValueText -ceq 'GunSoulLivePlayerReady') { break }
        $item.ToString()
    }
    Select-Members $soul @('ReceiveGunSoulWorldFrame','ReplayGunSoulWorldHistory','CompleteGunSoulWorldRecovery','ClearGunSoulWorldRecovery')
)
$probe = @'
using System;
using System.Text;
using System.Collections;
using System.Collections.Generic;
namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin {
    __MEMBERS__
    class Peer {}
    class GameObject {}
    class RoomHandler {}
    class tk2dBaseSprite {}
    class Material {}
    class SpeculativeRigidbody {}
    struct Vector2 {}
    struct GhostShotFrame { public int Slot; }
    static class GhostShotWire { public const int MaxStateRecords=32; public const byte Cleared=0; }
    bool IsClient;
    int mySlot;
    void EndGhostShot(GhostShot shot,byte result){throw new Exception("empty clear only");}
    class Registry {public int DropWhere(Guid a,Guid b,int c,int d){return 0;}}
    static class TransactionDomains {public const int Death=1;}
    Guid wireSessionId;
    Registry blankStreams=new Registry();
    List<int> recentDeathDescriptors=new List<int>();
    void LogBoth(string message){}
    class GunSoulRecovery {}
    class GunSoulResetPlan {
        public GunSoulResetWire.Frame frame;
        public bool running;
        public List<GunSoulResetWire.Step> steps=new List<GunSoulResetWire.Step>();
    }
    GunSoulResetPlan gunSoulReset;
    uint gunSoulCompletedSequence, drillRoomAppliedSequence;
    int replays;
    void GunSoulResetRooms(object unused){replays++;}
    void StopCoroutine(IEnumerator routine){throw new Exception("unexpected stop");}
    void ApplyGunSoulWorldRetirement(GunSoulResetWire.Step step){throw new Exception("no retirements");}
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);}
    void Hot(){
        NextDeathStreamSeq();
        ClearDeathStreamState();
        ClearGhostShots();
        CompleteGunSoulWorldRecovery();
    }
    void Test(){
        var b=new EtgMultiplayerPlugin();
        var d=deathStreamState;var g=ghostShotState;var w=gunSoulWorldState;
        Check(d!=b.deathStreamState && g!=b.ghostShotState && w!=b.gunSoulWorldState,"instance ownership");
        Check(d.nextDeathConsume==1 && d.deathStreamGapSince==-1 && d.deathStreamBaselineSince==-1 &&
            d.deathAckLastSent==-9999 && g.ghostShotStateFrame==-1,"sentinels");
        d.deathStreamHold.Add(3,new byte[1]);d.deathStreamAccepted=8;d.deathStreamGapSince=7;
        d.deathAckLastSent=6;d.nextDeathConsume=4;d.deathAckDirty=true;
        g.ghostShotStateFrame=23;g.receivedGhostShotSequenceKnown=true;receivedGhostShotSequence=36;
        g.clientSlotClearedSeq.Add(1,23);
        Hot();Hot();
        Check(d.deathStreamHold.Count==0 && d.deathStreamAccepted==8 && d.deathStreamGapSince==-1 &&
            d.deathAckLastSent==6 && !d.deathAckDirty && d.nextDeathConsume==1 && d.deathStreamSeq==0,"floor reset");
        Check(g.ghostShotStateFrame==-1 && !g.receivedGhostShotSequenceKnown && receivedGhostShotSequence==36 &&
            g.clientSlotClearedSeq.Count==0,"ghost reset");
        var frame=new GunSoulResetWire.Frame{history=1,sequence=8,mode=GunSoulResetWire.History};
        ReceiveGunSoulWorldFrame(frame);ReceiveGunSoulWorldFrame(frame);
        var transfer=w.gunSoulWorldPending[1];
        Check(transfer.received==1 && b.gunSoulWorldState.gunSoulWorldPending.Count==0,"duplicate part");
        var replay=ReplayGunSoulWorldHistory(transfer,true);
        Check(replay.MoveNext() && replays==1 && gunSoulWorldHistoryApplied==0,"replay yield");
        Check(!replay.MoveNext() && gunSoulWorldHistoryApplied==1 && gunSoulRecoveryResults.Count==1,"replay commit");
        ReceiveGunSoulWorldFrame(frame);
        Check(w.gunSoulWorldPending.Count==0 && gunSoulCompletedSequence==8,"late replay blocked");
        ClearGunSoulWorldRecovery();ClearGunSoulWorldRecovery();
        Check(gunSoulWorldHistoryApplied==0 && gunSoulRecoveryResults.Count==0 && gunSoulWorldAppliedPlans.Count==0,"clear");
        for(int i=0;i<2048;i++)Hot();
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<8192;i++)Hot();
        long delta=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(delta==0 && d==deathStreamState && g==ghostShotState && w==gunSoulWorldState,"hot reset allocation");
        Console.WriteLine("PASS isolation, reset, replay; warmed hot iterations=8192 bytes="+delta);
    }
    public static int Main(){new EtgMultiplayerPlugin().Test();return 0;}
}}
'@
$wire = [IO.File]::ReadAllText((Resolve-N3Source $src 'EtgMultiplayerGunSoulResetWire.cs'))
$parts = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($wire).GetRoot().Members[0].Members[0]
$types = ($parts.Members | Where-Object { 'const' -in $_.Modifiers.Text -or $_.Identifier.ValueText -in 'Step','Frame' } | ForEach-Object ToString) -join "`n"
$run = Invoke-N3Fixture @($probe.Replace('__MEMBERS__',($members -join "`n")),
    "using System; using System.Collections.Generic; namespace EtgMultiplayer {static class GunSoulResetWire {$types}}") 'EtgMultiplayer.EtgMultiplayerPlugin'
$run.Lines
if ($run.ExitCode -ne 0) { throw 'N3 projection' }
foreach ($script in 'test_reconnect_broadcast_streams','test_ghost_shot_delivery','test_plan_2311_w1_g1_ghost_shots',
        'test_plan_2311_w2_g1_ghost_seat_dedup','test_r15_a_world') {
    & pwsh -NoProfile -File (Join-Path $PSScriptRoot $(switch -Exact ($script) { 'test_plan_2311_w2_g1_ghost_seat_dedup' {'../Session/test_plan_2311_w2_g1_ghost_seat_dedup.ps1';break} 'test_r15_a_world' {'../Networking/test_r15_a_world.ps1';break} 'test_reconnect_broadcast_streams' {'../Session/test_reconnect_broadcast_streams.ps1';break} default {"$script.ps1"} }))
    if ($LASTEXITCODE -ne 0) { throw "$script failed" }
}
foreach ($mutation in 'drop-all','host-generation','adapter-host') {
    $log = & pwsh -NoProfile -File (Join-Path $PSScriptRoot '../Session/test_reconnect_broadcast_streams.ps1') -NegativeControl $mutation
    if ($LASTEXITCODE -ne 0 -or 'EXPECTED_BEHAVIOR_FAILURE' -notin $log) { throw "Negative control $mutation" }
    "PASS caught $mutation"
}
'PASS N3 64->15 moved=52 holders=3 legacy=5 negative=3'
