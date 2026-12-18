#requires -Version 7.3
# M5: production member projection, no Unity or real journal IO.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceDirectory (Join-Path $root 'src')
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$type = 'EtgMultiplayer.EtgMultiplayerNpcJournalRetryCore'
$core = Get-TestMember -Index $index -Id "T:$type"
$owner = Get-TestMember -Index $index -Id "F:$plugin.npcJournalRetry"
$dir = Join-Path $root 'src/World'
if ($core.Path -cne (Join-Path $dir 'EtgMultiplayerNpcJournalRetryCore.cs') -or
    $core.Node.Modifiers.ToString() -cne 'internal sealed' -or $core.Node.Members.Count -ne 8 -or
    $owner.Path -cne (Join-Path $dir 'EtgMultiplayerNpcHostJournal.cs') -or
    ($owner.Source -replace '\s','') -cne 'privatereadonlyEtgMultiplayerNpcJournalRetryCorenpcJournalRetry=newEtgMultiplayerNpcJournalRetryCore();') {
    throw 'Unexpected owner or core'
}
foreach ($name in 'npcHostJournalDirty','npcHostJournalRetry') {
    $field = Get-TestMember -Index $index -Id "F:$type.$name"
    if ($field.Node.Modifiers.ToString() -cne 'private' -or $field.Node.Declaration.Variables.Count -ne 1 -or
        $field.Node.Declaration.Variables[0].Initializer) { throw "Storage changed: $name" }
}
foreach ($name in 'IsDirty','RetryRemaining') {
    $prop = Get-TestMember -Index $index -Id "P:$type.$name"
    if ($prop.Node.Modifiers.ToString() -cne 'internal' -or
        ($prop.Node.AccessorList.Accessors.Keyword.Text -join '') -cne 'get') { throw "Not a read-only query: $name" }
}
# Only the approved declarations and statements may differ in the two plugin partials.
function DirectCount($source) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
    $count = 0
    foreach ($m in $tree.GetRoot().Members[0].Members[0].Members) {
        if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            $m.Modifiers.ToString() -notmatch '\b(static|const)\b') { $count += $m.Declaration.Variables.Count }
    }
    $count
}
foreach ($file in 'NpcHostJournal','NpcContributions') {
    $path = "src/World/EtgMultiplayer$file.cs"
    $old = git -C $root show "f505da08:$path"
    if ($LASTEXITCODE -ne 0) { throw "Missing baseline: $path" }
    $old = $old -join [char]10
    $new = [IO.File]::ReadAllText((Join-Path $root $path))
    $before = if ($file -eq 'NpcHostJournal') {4} else {3}
    if ((DirectCount $old) -ne $before -or (DirectCount $new) -ne 3) { throw "$file direct field count" }
    $undo = ($new -replace '\s','').Replace('privateboolnpcHostJournalWriting;'+($owner.Source -replace '\s',''),
        'privateboolnpcHostJournalWriting,npcHostJournalDirty;privatefloatnpcHostJournalRetry;')
    $undo = $undo.Replace('npcJournalRetry.MarkDirty();','npcHostJournalDirty=true;')
    $undo = $undo.Replace('npcJournalRetry.MarkSaved();','npcHostJournalDirty=false;')
    $undo = $undo.Replace('!npcJournalRetry.TryScheduleRetry(dt))return;',
        '!npcHostJournalDirty)return;npcHostJournalRetry-=dt;if(npcHostJournalRetry>0f)return;npcHostJournalRetry=0.5f;')
    $undo = $undo.Replace('npcJournalRetry.Reset();','npcHostJournalDirty=false;npcHostJournalRetry=0f;')
    $undo = $undo.Replace('npcHostJournalClock.InvalidateSnapshot();','npcHostJournalGeneration++;')
    if ($file -ceq 'NpcHostJournal') {
        $genCore = Get-TestMember -Index $index -Id "T:$plugin.HostNpcJournalGenerationCore"
        $genOwner = Get-TestMember -Index $index -Id "F:$plugin.npcHostJournalClock"
        $genView = Get-TestMember -Index $index -Id "P:$plugin.npcHostJournalGeneration"
        if (($genCore.Node.DescendantTokens().Text -join '') -cne 'privatesealedclassHostNpcJournalGenerationCore{privateintnpcHostJournalGeneration;publicintCurrent{get{returnnpcHostJournalGeneration;}}publicvoidInvalidateSnapshot(){npcHostJournalGeneration++;}}' -or
            ($genOwner.Node.DescendantTokens().Text -join '') -cne 'privatereadonlyHostNpcJournalGenerationCorenpcHostJournalClock=newHostNpcJournalGenerationCore();' -or
            ($genView.Node.DescendantTokens().Text -join '') -cne 'privateintnpcHostJournalGeneration{get{returnnpcHostJournalClock.Current;}}') { throw 'Generation facade' }
        $undo = $undo.Replace(($genOwner.Source -replace '\s',''),'privateintnpcHostJournalGeneration;').Replace(($genView.Source -replace '\s',''),'').Replace(($genCore.Source -replace '\s',''),'')
    }
    if ($undo -cne ($old -replace '\s','')) { throw "Unrelated change: $file" }
}

# Reject all outside storage references (including reads), owner escapes and extra calls.
function RetrySites($idx) {
    $c = $idx.Compilation
    $decl = Get-TestMember -Index $idx -Id "T:$type"
    foreach ($tree in $c.SyntaxTrees) {
        if ($tree.ToString() -cnotmatch 'npcHostJournal(Dirty|Retry)|npcJournalRetry|EtgMultiplayerNpcJournalRetryCore|\\[uU]') { continue }
        $model = $null
        foreach ($tok in $tree.GetRoot().DescendantTokens()) {
            if ($tok.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken) { continue }
            if ($tree.FilePath -ceq $decl.Path -and $decl.Node.Span.Contains($tok.Span)) { continue }
            $id = $tok.Parent
            if ($tok.ValueText -cin 'npcHostJournalDirty','npcHostJournalRetry') { 'storage'; continue }
            if ($tok.ValueText -ceq 'EtgMultiplayerNpcJournalRetryCore') {
                $fieldDecl = [Linq.Enumerable]::OfType[Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]($id.Ancestors()) | Select-Object -First 1
                if (!$fieldDecl -or $fieldDecl.Declaration.Variables[0].Identifier.ValueText -cne 'npcJournalRetry') { 'extraType' }
                continue
            }
            if ($tok.ValueText -cne 'npcJournalRetry') { continue }
            if ($id -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax]) { 'owner'; continue }
            if (!$model) { $model = $c.GetSemanticModel($tree) }
            $field = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model,$id).Symbol
            $access = $id.Parent
            if (!$field -or $field.ContainingType.ToString() -cne $plugin -or $field.Type.ToString() -cne $type -or
                $access -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -or
                $access.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax]) { 'escape'; continue }
            $call = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model,$access.Parent).Symbol
            if (!$call -or $call.ContainingType.ToString() -cne $type) { 'unknown'; continue }
            $method = [Linq.Enumerable]::OfType[Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]($id.Ancestors()) | Select-Object -First 1
            "$($method.Identifier.ValueText):$($call.Name)"
        }
    }
}
$sites = @(RetrySites $index)
$expected = 'ResetNpcContributions:Reset','owner','PersistNpcContributionState:MarkDirty','PersistNpcHostJournal:MarkSaved','TickNpcHostJournal:TryScheduleRetry'
if (($sites -join ',') -cne ($expected -join ',')) { throw "Retry calls: $sites" }
$badIndex = New-TestInputIndex -VirtualSource @(@{Path='Core.cs';Text=[IO.File]::ReadAllText($core.Path)},@{Path='Bad.cs';Text=@'
namespace EtgMultiplayer {
    class EtgMultiplayerPlugin {
        readonly EtgMultiplayerNpcJournalRetryCore npcJournalRetry = new EtgMultiplayerNpcJournalRetryCore();
        void Pass(ref float x, out float y) { y = x; }
        void Bad() {
            var alias = npcJournalRetry;
            alias.npcHostJournalD\u0069rty = true;
            (alias.npcHostJournalRetry) += 1;
            ++alias.npcHostJournalRetry; alias.npcHostJournalRetry--;
            Pass(ref alias.npcHostJournalRetry, out alias.npcHostJournalRetr\u0079);
            npcJournalRetry = alias;
            npcJournalRetry.Reset();
            string inert = "npcHostJournalDirty"; // npcHostJournalRetry = 4;
        }
    }
}
'@})
$bad = @(RetrySites $badIndex)
if (($bad -join ',') -cne 'owner,escape,storage,storage,storage,storage,storage,storage,escape,Bad:Reset') { throw "Negative controls: $bad" }

$methods = foreach ($name in 'PersistNpcContributionState','PersistNpcHostJournal','SameNpcHostPayload','TickNpcHostJournal','ResetNpcContributions','NpcHostJournalCurrent') {
    $symbol = $index.Compilation.GetTypeByMetadataName($plugin)
    $members = [Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers',[type[]]@([string])).Invoke($symbol,@($name))
    if ($members.Length -ne 1) { throw "Ambiguous method: $name" }
    $members[0].DeclaringSyntaxReferences[0].GetSyntax([Threading.CancellationToken]::None).ToString()
}
$code = @"
using System;
using System.Collections.Generic;
namespace EtgMultiplayer {
    $($core.Source)
    public class EtgMultiplayerPlugin {
        $($owner.Source)
        $((Get-TestMember -Index $index -Id "F:$plugin.npcHostJournalWriting").Source)
        $($genCore.Source)
        $($genOwner.Source)
        $($genView.Source)
        $((Get-TestMember -Index $index -Id "F:$plugin.RecoveryKindNpcHost").Source)
        $((Get-TestMember -Index $index -Id "T:$plugin.NpcHostJournal").Source)
        $($methods -join [Environment]::NewLine)

        class PlayerController { public object healthHaver = new object(); }
        class GameManager {
            public static bool HasInstance = true;
            public static GameManager Instance = new GameManager();
            public PlayerController PrimaryPlayer = new PlayerController();
            public object Dungeon = new object();
            public bool IsLoadingLevel = false;
        }
        class RecoveryInventory {}
        class CrestRecoverySnapshot {}
        class NpcContribution {}
        List<NpcContribution> npcContributions = new List<NpcContribution>();
        List<object> npcContributionRoutines = new List<object>();
        void ResetNpcTransactions() {}
        bool IsClient, sessionStarted = true, recoveryRuntimeEnabled = true;
        bool settlementPending = false, settlementFinalized = false, ClientRecoveryBlocked = false, CheckpointLocalBlocked = false;
        object currentFloorDescriptor = new object();
        string recoveryDirectory = "fake";
        Guid participantId = Guid.NewGuid(), branchId = Guid.NewGuid();
        Guid CurrentBranchId() { return branchId; }
        uint sessionEpoch = 1;
        int hostFloorCounter = 1;
        int errors, clients, reads, writes, encodes;
        bool fail;
        float clockAtWrite;
        Action duringEncode;
        byte[] prior;
        bool PersistClientRecovery() { clients++; return true; }
        RecoveryInventory CaptureCrestRecoveryInventory(PlayerController p, out CrestRecoverySnapshot crest) {
            crest = null; return new RecoveryInventory();
        }
        List<NpcContribution> CaptureNpcContributions(RecoveryInventory i) { return npcContributions; }
        void CaptureNpcHostTransactions(NpcHostJournal j) {}
        byte[] EncodeNpcHostJournal(NpcHostJournal j) {
            encodes++;
            Action hook = duringEncode; duringEncode = null;
            if (hook != null) hook();
            return new byte[] { 3 };
        }
        string NpcHostJournalPath(Guid h, Guid b, uint e) { return "fake"; }
        static class File { public static bool Exists(string path) { return false; } }
        byte[] ReadRecoveryFile(string p, byte k) { reads++; return prior; }
        void RequireRecovery(bool ok, string why) { if (!ok) throw new Exception(why); }
        void ValidateNpcHostSuccessor(NpcHostJournal a, NpcHostJournal b) {}
        NpcHostJournal DecodeNpcHostJournal(byte[] data) { return new NpcHostJournal(); }
        void WriteRecoveryFile(string p, byte k, byte[] data) {
            writes++; clockAtWrite = npcJournalRetry.RetryRemaining;
            if (fail) throw new Exception("disk failed");
            prior = data;
        }
        void ReportNpcInteractionError(Exception e) { errors++; }
        static int checks;
        static void Check(bool ok, string why) {
            if (!ok) throw new Exception(why);
            checks++;
        }
        public static int Run() {
            var p = new EtgMultiplayerPlugin();
            var q = new EtgMultiplayerPlugin();
            var retry = p.npcJournalRetry;
            Check(!retry.IsDirty && retry.RetryRemaining == 0f, "initial");
            p.IsClient = true;
            Check(p.PersistNpcContributionState() && p.clients == 1 && !retry.IsDirty && p.npcHostJournalGeneration == 0, "client");
            p.IsClient = false;
            p.fail = true;
            Check(!p.PersistNpcContributionState() && p.writes == 1 && p.errors == 1 && retry.IsDirty && !p.npcHostJournalWriting, "immediate failure");
            p.TickNpcHostJournal(0f);
            Check(p.writes == 2 && p.clockAtWrite == 0.5f && retry.IsDirty && p.errors == 2, "schedule before IO");
            p.IsClient = true; p.TickNpcHostJournal(1f);
            p.IsClient = false; p.sessionStarted = false; p.TickNpcHostJournal(1f);
            Check(p.writes == 2 && retry.RetryRemaining == 0.5f, "client and session gate");
            p.sessionStarted = true; p.TickNpcHostJournal(0.25f);
            Check(!p.PersistNpcContributionState() && p.writes == 3 && retry.RetryRemaining == 0.25f, "dirty again");
            p.TickNpcHostJournal(0.125f);
            Check(p.writes == 3 && retry.RetryRemaining == 0.125f, "too early");
            p.fail = false; p.TickNpcHostJournal(0.125f);
            Check(p.writes == 4 && !retry.IsDirty && retry.RetryRemaining == 0.5f, "boundary success");
            p.TickNpcHostJournal(4f);
            Check(p.reads == 4 && retry.RetryRemaining == 0.5f, "saved idle");
            Check(p.PersistNpcContributionState() && p.reads == 5 && p.writes == 4 && !retry.IsDirty, "same payload");
            Check(!q.npcJournalRetry.IsDirty && q.npcJournalRetry.RetryRemaining == 0f && q.writes == 0, "isolation");
            int gen = p.npcHostJournalGeneration;
            bool rejected = false;
            p.duringEncode = delegate { rejected = !p.PersistNpcContributionState(); };
            Check(!p.PersistNpcContributionState() && rejected && p.npcHostJournalGeneration == gen + 2 &&
                p.reads == 5 && retry.IsDirty && !p.npcHostJournalWriting, "reentrant stale generation");
            p.TickNpcHostJournal(0.25f);
            Check(p.reads == 5 && retry.RetryRemaining == 0.25f, "resume retained timer");
            bool guard = false;
            p.duringEncode = delegate { p.ResetNpcContributions(); guard = p.npcHostJournalWriting; };
            Check(!p.PersistNpcContributionState() && guard && !p.npcHostJournalWriting && p.reads == 5 &&
                !retry.IsDirty && retry.RetryRemaining == 0f && p.npcHostJournalGeneration == gen + 4, "reset while writing");
            p.duringEncode = delegate { p.hostFloorCounter++; };
            Check(!p.PersistNpcContributionState() && retry.IsDirty && p.reads == 5, "stale floor");
            p.TickNpcHostJournal(0f);
            Check(!retry.IsDirty && p.reads == 6 && p.writes == 4 && p.errors == 3, "recovered");
            return checks;
        }
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS M5 sources=$($index.Sources.Count) baseline=f505da08 independentFields=3878->3877 direct=7->6 calls=4 externalWrites=0 negativeControls=9 runtimeChecks=$checks C#5"
