#requires -Version 7.0
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference = 'Stop'
foreach ($dll in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$dll.dll")
}
$src = (Resolve-Path (Join-Path $PSScriptRoot '../../../src')).Path
$prefix = Join-Path $src 'World/EtgMultiplayerEnvironment'
$opts = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$keys = 'tablePushDirty','tablePushReportTimer','hostTablePushTimer','pendingEnvironmentCursor','pendingTableFlipCursor'
$pattern = '\b(' + ($keys -join '|') + ')\b|\\[uU]'
$counts = @{}
function Audit($s,$path) {
    $tree = [CSharpSyntaxTree]::ParseText($s,$opts,$path)
    foreach ($d in $tree.GetDiagnostics()) {
        if ($d.Severity -eq 'Error') { throw "$path : $d" }
    }
    if ($path -in "$prefix.cs","$($prefix)State.cs","$($prefix)ReplayViews.cs") {
        $count = 0
        foreach ($m in $tree.GetRoot().Members[0].Members[0].Members) {
            if ($m -is [FieldDeclarationSyntax] -and $m.Modifiers.ToString() -notmatch '\b(static|const)\b') {
                $count += $m.Declaration.Variables.Count
            }
        }
        $counts[$path] = $count
    }
    if ($s -cnotmatch $pattern -and $path -ne "$($prefix)TableReplayCore.cs") { return }
    $root = $tree.GetRoot()
    $coreNode = $null
    if ($path -eq "$($prefix)TableReplayCore.cs") {
        $ns = $root.Members[0]
        if ($root.Members.Count -ne 1 -or $ns -isnot [NamespaceDeclarationSyntax] -or
            $ns.Name.ToString() -cne 'EtgMultiplayer' -or $ns.Members.Count -ne 1) { throw 'Wrong Core namespace' }
        $coreNode = $ns.Members[0]
        if ($coreNode -isnot [ClassDeclarationSyntax] -or $coreNode.Identifier.ValueText -cne 'EnvironmentTableReplayCore' -or
            $coreNode.Modifiers.ToString() -cne 'internal sealed') { throw 'Wrong Core' }
        $intervalCount = 0
        $actual = @()
        foreach ($m in $coreNode.Members) {
            if ($m -is [FieldDeclarationSyntax]) {
                if ($m.ToString() -ceq 'private const float TablePushReportInterval = 0.1f;') { $intervalCount++; continue }
                if ($m.Modifiers.ToString() -cne 'private' -or $m.Declaration.Type.ToString() -cnotin 'int','bool','float') { throw 'Exposed or shared state' }
                foreach ($v in $m.Declaration.Variables) {
                    if ($null -ne $v.Initializer) { throw 'Changed default' }
                    $actual += $v.Identifier.ValueText
                }
            } elseif ($m -isnot [MethodDeclarationSyntax] -or $m.ReturnType.ToString() -cnotin 'int','bool','void' -or
                $m.ParameterList.ToString() -match '\b(ref|out)\b') { throw 'Unexpected Core surface' }
        }
        if ($intervalCount -ne 1) { throw 'Wrong push interval' }
        if ($actual.Count -ne 5 -or (Compare-Object $keys $actual -CaseSensitive)) { throw 'Wrong field set' }
    }
    # Forbid *any* reference outside the actual class body, even a read or a redeclaration.
    foreach ($token in $root.DescendantTokens()) {
        if ($token.ValueText -cin $keys -and ($null -eq $coreNode -or !$coreNode.Span.Contains($token.Span))) {
            throw "External access: $path $($token.ValueText)"
        }
    }
}
$files = @(Get-ChildItem -LiteralPath $src -Recurse -File -Filter '*.cs')
foreach ($file in $files) { Audit ([IO.File]::ReadAllText($file.FullName)) $file.FullName }
if ($files.Count -lt 800 -or $counts.Count -ne 3) { throw 'Incomplete audit' }
foreach ($bad in 'p.tablePushDirty = true;','p.tablePushReportTimer -= dt;','F(ref p.hostTablePushTimer);',
    'F(out pendingEnvironmentCursor);','p.pendingTableFlipCursor++;','p.\u0074ablePushDirty = false;') {
    try { Audit "class Outside { void Bad() { $bad } }" 'negative.cs' }
    catch { if ($_.Exception.Message -like 'External access:*') { continue }; throw }
    throw "Missed negative: $bad"
}
$n = $counts["$($prefix)State.cs"]
$p = $counts["$prefix.cs"]
$r = $counts["$($prefix)ReplayViews.cs"]
# Pre-migration direct declarators measured from 8d66b5a1 (static/const and nested types excluded).
"Roslyn C#5: $($files.Count) src; EnvironmentState 152->$n, Environment 1->$p, ReplayViews 0->$r, Core 5; external writes/ref/out=0; negatives=6"

function One($s,$pattern) {
    $matchesFound = [regex]::Matches($s,$pattern)
    if ($matchesFound.Count -ne 1) { throw "Not unique: $pattern" }
    $matchesFound[0].Value
}
$envSource = [IO.File]::ReadAllText("$prefix.cs")
$views = [IO.File]::ReadAllText("$($prefix)ReplayViews.cs")
$core = [IO.File]::ReadAllText("$($prefix)TableReplayCore.cs")
$owner = One $envSource 'private readonly EnvironmentTableReplayCore tableReplay = new EnvironmentTableReplayCore\(\);'
$clear = One $envSource '(?ms)^        private void ClearEnvironmentState\(\).*?^        \}'
$null = One $clear '(?s)tablePushScratch.Clear\(\);\s*tableReplay.ResetPushClocks\(\);\s*environmentState.tableRevisions.Clear\(\);.*?pendingTableFlipScratch.Clear\(\);\s*tableReplay.ResetReplayCursors\(\);\s*environmentState.flipDue.Wake\(\);\s*environmentState.scannedAudience = 0;\s*environmentState.scannedPeerCount = 0;\s*tableReplay.FinishFloorClear\(\);\s*environmentState.environmentSweepResetGen\+\+;'
$reset = [regex]::Matches($clear,'tableReplay\.\w+\(\);').Value -join "`n"
foreach ($side in 'Host','Client') {
    $null = One $views "Tick$($side)TablePush\(float dt\)\s*\{\s*if \(!tableReplay.Take$($side)PushTick\(dt\)\) return;"
}
if ([regex]::Matches($envSource+$views,'tableReplay\.InvalidatePushSnapshot\(\);\s*environmentState\.flipDue\.Wake\(\);').Count -ne 3) {
    throw 'Every position mutation must invalidate before Wake'
}
$methods = foreach ($name in 'DrainPendingEnvironmentObjects','DrainPendingTableFlips','RefreshPushScratch') {
    One $views "(?ms)^        private void $name\([^)]*\)\s*\{.*?^        \}"
}
# Actual Core and drain/refresh methods. Stub only their scene, packet and clock dependencies.
$code = $core + @"
namespace EtgMultiplayer {
    using System;
    using System.Collections.Generic;
    public partial class EtgMultiplayerPlugin {
        $owner
        $($methods -join [Environment]::NewLine)
        void ClearStages() { $reset }
        const byte EnvironmentSpawned=2, EnvironmentTableSpawn=4, EnvironmentBroken=1;
        const int EnvironmentReplayGiveUpLogCap=1;
        const float EnvironmentTerminalReplayRetrySeconds=2f;
        static class Time { public static float unscaledTime = 1f; }
        sealed class State {
            internal List<KeyValuePair<int,byte[]>> pendingEnvironmentScratch=new List<KeyValuePair<int,byte[]>>(),
                pendingTableFlipScratch=new List<KeyValuePair<int,byte[]>>();
            internal Dictionary<int,byte[]> pendingEnvironmentStates=new Dictionary<int,byte[]>(),
                pendingTableFlips=new Dictionary<int,byte[]>();
            internal Dictionary<int,int> pendingTableFlipAttempts=new Dictionary<int,int>(), environmentStates=new Dictionary<int,int>();
            internal Dictionary<int,float> pendingTableFlipRetryAt=new Dictionary<int,float>();
            internal int tableFlipsGaveUp,environmentTableFlipsGiveUpLogged;
            internal List<int> tablePushScratch=new List<int>(), tableFlipPositions=new List<int>();
        }
        readonly State environmentState = new State();
        readonly List<byte> visits = new List<byte>();
        bool TrySpawnFoldingTable(int id) { throw new Exception("unexpected spawn"); }
        bool TryReplayEnvironmentState(byte[] packet) { visits.Add(packet[0]); return false; }
        void ConfirmEnvironmentApplied(byte[] packet) { throw new Exception("unexpected confirmation"); }
        void HandleTableFlip(byte[] packet) { visits.Add(packet[0]); }
        bool EnvironmentTableFlipEpisodeExhausted(int id) { return false; }
        void EnvironmentTableFlipEpisodeClear(int id) {}
        void LogBoth(string msg) {}
        static byte[] Packet(byte id) { var a=new byte[26]; a[0]=id; a[24]=EnvironmentBroken; return a; }
        static int checks;
        static void Check(bool ok,string name) { if (!ok) throw new Exception(name); ++checks; }
        static void Defaults(EnvironmentTableReplayCore c) {
            Check(!c.NeedsPushSnapshot() && c.TakeEnvironmentIndex(4)==0 && c.TakeFlipIndex()==0,"clean and zero cursors");
            Check(c.TakeHostPushTick(0f) && c.TakeClientPushTick(0f),"zero clocks");
        }
        public static int Run() {
            var a=new EtgMultiplayerPlugin();
            var b=new EtgMultiplayerPlugin();
            var c=a.tableReplay;
            var d=b.tableReplay;
            Check(c!=d,"instance");
            Defaults(c);
            Check(!c.TakeHostPushTick(.05f) && !c.TakeClientPushTick(.025f),"clocks independent");
            Check(c.TakeHostPushTick(.05f) && !c.TakeClientPushTick(.025f),"host due");
            Check(!c.TakeHostPushTick(0f) && c.TakeClientPushTick(.051f),"client due");
            Check(c.TakeHostPushTick(.25f) && !c.TakeHostPushTick(.099f),"discard overshoot");
            c.InvalidatePushSnapshot();
            Defaults(d);
            Check(c.NeedsPushSnapshot(),"dirty isolated");
            var s=a.environmentState;
            s.tableFlipPositions=null;
            bool threw=false;
            try { a.RefreshPushScratch(); } catch (ArgumentNullException) { threw=true; }
            Check(threw && c.NeedsPushSnapshot(),"failed rebuild retains dirty");
            s.tableFlipPositions=new List<int>{7,9};
            a.RefreshPushScratch();
            Check(!c.NeedsPushSnapshot() && s.tablePushScratch.Count==2 && s.tablePushScratch[1]==9,"commit after rebuild");
            s.tableFlipPositions.Clear();
            a.RefreshPushScratch();
            Check(s.tablePushScratch.Count==2,"clean skip");
            c.InvalidatePushSnapshot();
            c.ResetPushClocks();
            Check(c.NeedsPushSnapshot() && c.TakeEnvironmentIndex(4)==1 && c.TakeFlipIndex()==1,"clock reset alone");
            c.ResetReplayCursors();
            Check(c.NeedsPushSnapshot(),"dirty last");
            a.ClearStages();
            Defaults(c);
            Check(!d.TakeHostPushTick(0f) && !d.TakeClientPushTick(0f) && d.TakeFlipIndex()==1 && d.TakeEnvironmentIndex(3)==1,"peer survives clear");
            a.ClearStages();
            for(byte i=1;i<=3;++i) s.pendingEnvironmentStates.Add(i,Packet(i));
            a.DrainPendingEnvironmentObjects(1);
            a.DrainPendingEnvironmentObjects(1);
            a.DrainPendingEnvironmentObjects(2);
            Check(string.Join(",",a.visits)=="1,2,3,1" && s.pendingEnvironmentScratch.Count==0,"rotate across copies");
            s.pendingEnvironmentStates.Remove(1);
            s.pendingEnvironmentStates.Remove(2);
            a.DrainPendingEnvironmentObjects(5);
            Check(a.visits.Count==5 && a.visits[4]==3,"shrink, wrap and bound scans");
            a.visits.Clear();
            for(byte i=1;i<=4;++i) s.pendingTableFlips.Add(i,Packet(i));
            s.pendingTableFlipRetryAt[1]=2f;
            a.DrainPendingTableFlips(0);
            Check(s.pendingTableFlipScratch.Count==4 && a.visits.Count==0,"build at zero budget");
            s.pendingTableFlips.Remove(2);
            a.DrainPendingTableFlips(1);
            Check(a.visits.Count==1 && a.visits[0]==3 && s.pendingTableFlipAttempts.Count==1,"not due and stale cost no budget");
            s.pendingTableFlips.Add(5,Packet(5));
            a.DrainPendingTableFlips(10);
            Check(a.visits.Count==2 && a.visits[1]==4 && c.FlipSnapshotExhausted(4),"retain snapshot through exhaustion");
            Time.unscaledTime=1.75f;
            a.DrainPendingTableFlips(10);
            Check(a.visits.Count==5 && a.visits.Contains(5) && !a.visits.Contains(1),"rebuild only on next drain and retry equality");
            c.InvalidatePushSnapshot();
            c.TakeHostPushTick(0f);
            c.TakeClientPushTick(0f);
            a.ClearStages();
            Defaults(c);
            return checks;
        }
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS T3-P2-W2-08: C#5 in-memory $checks checks; defaults/isolation, clocks, dirty/rebuild, rotation, flip budget, reset order"
