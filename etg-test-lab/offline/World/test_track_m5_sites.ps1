#requires -Version 7.3
# M5: production member projection, no Unity or real journal IO.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceDirectory (Join-Path $root 'src')
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$type = 'EtgMultiplayer.EtgMultiplayerNpcJournalRetryCore'
$core = Get-TestMember -Index $index -Id "T:$type"
$owner = Get-TestMember -Index $index -Id "P:$plugin.npcJournalRetry"
$holder = Get-TestMember -Index $index -Id "F:$plugin.npcTradeStorageTail"
$retry = Get-TestMember -Index $index -Id "F:$plugin.NpcTradeStorageTailState.hostJournalRetry"
$dir = Join-Path $root 'src/World'
$payment = Join-Path $dir 'EtgMultiplayerNpcGunPayment.cs'
function Flat($member) { ($member.Node.DescendantTokens().Text -join '') }
if ($core.Path -cne (Join-Path $dir 'EtgMultiplayerNpcJournalRetryCore.cs') -or
    $core.Node.Modifiers.ToString() -cne 'internal sealed' -or $core.Node.Members.Count -ne 8 -or
    $owner.Path -cne $payment -or $holder.Path -cne $payment -or $retry.Path -cne $payment -or
    (Flat $owner) -cne 'privateEtgMultiplayerNpcJournalRetryCorenpcJournalRetry{get{returnnpcTradeStorageTail.hostJournalRetry;}}' -or
    (Flat $holder) -cne 'privatereadonlyNpcTradeStorageTailStatenpcTradeStorageTail=newNpcTradeStorageTailState();' -or
    (Flat $retry) -cne 'internalreadonlyEtgMultiplayerNpcJournalRetryCorehostJournalRetry=newEtgMultiplayerNpcJournalRetryCore();') {
    throw 'Unexpected retry getter or per-instance storage'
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
# Pin the live owner and compile the actual read/check/write sequence, not historical field counts.
function Members($record, [string[]]$names) {
    foreach ($name in $names) {
        $found = @($record.Node.Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        })
        if ($name -ceq 'NpcTradeDeliveryCoordinator') {
            if ($found.Count -ne 2) { throw "Expected the actual coordinator constructors" }
        } elseif ($found.Count -ne 1) { throw "Missing or ambiguous live member $name" }
        $found | ForEach-Object ToString
    }
}
$genCore = Get-TestMember -Index $index -Id "T:$plugin.HostNpcJournalGenerationCore"
$genOwner = Get-TestMember -Index $index -Id "P:$plugin.npcHostJournalClock"
$genView = Get-TestMember -Index $index -Id "P:$plugin.npcHostJournalGeneration"
$tail = Get-TestMember -Index $index -Id "T:$plugin.NpcTradeStorageTailState"
$writer = Get-TestMember -Index $index -Id "T:$plugin.NpcHostJournalWrite"
$delivery = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.NpcTradeDeliveryCoordinator'
$flow = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.NpcTradeStorageFlow'
$policy = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.NpcHostJournalPolicy'
$writing = Get-TestMember -Index $index -Id "P:$plugin.npcHostJournalWriting"
if ($genCore.Path -cne $payment -or $genOwner.Path -cne $payment -or $genView.Path -cne $payment -or
    $tail.Path -cne $payment -or $writer.Path -cne $payment -or $writing.Path -cne $payment -or
    (Flat $genOwner) -cne 'privateHostNpcJournalGenerationCorenpcHostJournalClock{get{returnnpcTradeStorageTail.hostJournalClock;}}' -or
    (Flat $genView) -cne 'privateintnpcHostJournalGeneration{get{returnnpcHostJournalClock.Current;}}') { throw 'Journal instance or generation owner changed' }

# Reject all outside storage references (including reads), owner escapes and extra calls.
function RetrySites($idx) {
    $c = $idx.Compilation
    $decl = Get-TestMember -Index $idx -Id "T:$type"
    foreach ($tree in $c.SyntaxTrees) {
        if ($tree.ToString() -cnotmatch 'npcHostJournal(Dirty|Retry)|npcJournalRetry|hostJournalRetry|EtgMultiplayerNpcJournalRetryCore|\\[uU]') { continue }
        $model = $null
        foreach ($tok in $tree.GetRoot().DescendantTokens()) {
            if ($tok.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken) { continue }
            if ($tree.FilePath -ceq $decl.Path -and $decl.Node.Span.Contains($tok.Span)) { continue }
            $id = $tok.Parent
            if ($idx -eq $index -and $tree.FilePath -ceq $owner.Path -and $owner.Node.Span.Contains($tok.Span)) {
                if ($tok.ValueText -ceq 'npcJournalRetry') { 'owner' }
                continue
            }
            if ($idx -eq $index -and $tree.FilePath -ceq $retry.Path -and $retry.Node.Span.Contains($tok.Span)) { continue }
            if ($tok.ValueText -cin 'npcHostJournalDirty','npcHostJournalRetry','hostJournalRetry') { 'storage'; continue }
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
if ((($sites | Sort-Object -CaseSensitive) -join ',') -cne (($expected | Sort-Object -CaseSensitive) -join ',')) { throw "Retry calls: $sites" }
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
using System.IO;
namespace EtgMultiplayer {
    $($core.Source)
    internal sealed class PickupObject {}
    internal sealed class NpcTradeDeliveryCoordinator {
        $(Members $delivery @('RewardBook','rewardBook','NpcTradeDeliveryCoordinator','WithRewards','hostJournalGeneration','HostJournalGeneration','InvalidateHostJournalSnapshot'))
    }
    internal static class NpcTradeStorageFlow {
        $(Members $flow @('IHostWriter','PersistHostJournal','RequireRecovery'))
    }
    internal static class NpcHostJournalPolicy {
        $(Members $policy @('RecoveryKind','SameGeneration','SamePayload'))
    }
    public class EtgMultiplayerPlugin {
        $($owner.Source)
        $($holder.Source)
        $($writing.Source)
        private sealed class NpcTradeStorageTailState {
            $(Members $tail @('Delivery','hostJournalWriting','hostJournalRetry','hostJournalClock','NpcTradeStorageTailState'))
        }
        private sealed class NpcTradeReward {}
        private sealed class LocalDrop {}
        $($writer.Source)
        $((Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name 'NpcHostJournalPath').Source)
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
        // The existing fixture replaces physical storage and inventory encoding only.
        static readonly Dictionary<Guid,EtgMultiplayerPlugin> instances = new Dictionary<Guid,EtgMultiplayerPlugin>();
        static readonly HashSet<string> existing = new HashSet<string>(StringComparer.Ordinal);
        EtgMultiplayerPlugin() { instances.Add(participantId, this); }
        static EtgMultiplayerPlugin ForStore(string path, byte kind) {
            if (kind != RecoveryKindNpcHost) throw new InvalidOperationException("wrong journal kind");
            foreach (var p in instances.Values)
                if (p.NpcHostJournalPath(p.participantId,p.branchId,p.sessionEpoch) == path) return p;
            throw new InvalidOperationException("wrong per-participant journal path");
        }
        static byte[] EncodeNpcHostJournal(NpcHostJournal j) {
            var p=instances[j.host];
            p.encodes++;
            Action hook = p.duringEncode; p.duringEncode = null;
            if (hook != null) hook();
            return new byte[] { 3 };
        }
        static bool NpcHostJournalExists(string path) { return existing.Contains(path); }
        static byte[] ReadRecoveryFile(string path, byte kind) {
            var p=ForStore(path,kind); p.reads++; return p.prior;
        }
        static void ValidateNpcHostSuccessor(NpcHostJournal a, NpcHostJournal b) {
            if (a == null || b == null) throw new InvalidDataException("missing journal fixture record");
        }
        static NpcHostJournal DecodeNpcHostJournal(byte[] data) { return new NpcHostJournal(); }
        static void WriteRecoveryFile(string path, byte kind, byte[] data) {
            var p=ForStore(path,kind);
            p.writes++; p.clockAtWrite = p.npcJournalRetry.RetryRemaining;
            if (p.fail) throw new Exception("disk failed");
            p.prior = data; existing.Add(path);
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
            Check(!ReferenceEquals(retry,q.npcJournalRetry) && !q.npcJournalRetry.IsDirty
                && q.npcJournalRetry.RetryRemaining == 0f && q.npcHostJournalGeneration == 0
                && q.reads == 0 && q.writes == 0, "isolation");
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
            p.prior = null;
            Check(!p.PersistNpcContributionState() && p.reads == 7 && p.writes == 4 &&
                p.errors == 4 && retry.IsDirty && !p.npcHostJournalWriting, "invalid existing record preserved");
            return checks;
        }
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS M5 sources=$($index.Sources.Count) liveOwner=NpcGunPayment journalFlow=NpcTradeStorageFlow calls=4 externalWrites=0 negativeControls=9 runtimeChecks=$checks C#5"
