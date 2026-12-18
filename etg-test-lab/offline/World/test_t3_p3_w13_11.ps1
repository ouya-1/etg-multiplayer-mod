# W13-11: execute the real persistence adapter with a memory-backed sink.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
function ReadLocal($name) { [IO.File]::ReadAllText((Join-Path $root $name)) }
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Parse($s) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$opts)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw "C#5 syntax: $($tree.GetDiagnostics())" }
    $tree.GetRoot()
}
function TypeNode($unit,$name) {
    $found = @($unit.DescendantNodes() | Where-Object { $_.Identifier.ValueText -ceq $name -and $_.GetType().Name -in 'ClassDeclarationSyntax','EnumDeclarationSyntax' })
    if ($found.Count -ne 1) { throw "Missing or duplicate type $name" }; $found[0]
}
function MemberNode($node,$name) {
    $found = @($node.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
    if ($found.Count -ne 1) { throw "Missing or duplicate member $name" }; $found[0]
}
function Member($node,$name) { (MemberNode $node $name).ToString() }
$leaf = ReadLocal 'src/World/EtgMultiplayerNpcHostJournal.cs'
$unit = Parse $leaf
if ($leaf.Contains('partial class EtgMultiplayerPlugin') -or $leaf.Contains('File.Exists') -or $leaf.Contains('PlayerController')) { throw 'Journal policy is not independent' }
$policy = (TypeNode $unit 'NpcHostJournalPolicy').ToString()
$flow = TypeNode (Parse (ReadLocal 'src/World/EtgMultiplayerNpcTradeStorage.cs')) 'NpcTradeStorageFlow'
$flowParts = 'IHostWriter','PersistHostJournal','RequireRecovery' | ForEach-Object { Member $flow $_ }
$hostType = TypeNode (Parse (ReadLocal 'src/World/EtgMultiplayerNpcGunPayment.cs')) 'EtgMultiplayerPlugin'
$delivery = TypeNode (Parse (ReadLocal 'src/World/EtgMultiplayerNpcTradeDelivery.cs')) 'NpcTradeDeliveryCoordinator'
$generation = 'hostJournalGeneration','HostJournalGeneration','InvalidateHostJournalSnapshot' | ForEach-Object { Member $delivery $_ }
$parts = @('RecoveryKindNpcHost','NpcHostJournalFormat','npcHostJournalWriting','npcJournalRetry','npcHostJournalClock','npcHostJournalGeneration','HostNpcJournalGenerationCore','NpcHostJournal','NpcTradeStorageTailState','npcTradeStorageTail','PersistNpcContributionState','PersistNpcHostJournal','SameNpcHostPayload','TickNpcHostJournal','NpcHostJournalCurrent') | ForEach-Object { Member $hostType $_ }
# Keep every writer statement intact. Its physical codec/store calls are static in the mod;
# M5's memory endpoints keep counters per plugin, so bind those calls to this writer's owner.
$endpoints = Parse @'
class MemoryEndpoints {
    byte[] EncodeNpcHostJournal(NpcHostJournal j) { return owner.EncodeNpcHostJournal(j); }
    byte[] ReadRecoveryFile(string path, byte kind) { return owner.ReadRecoveryFile(path, kind); }
    NpcHostJournal DecodeNpcHostJournal(byte[] bytes) { return owner.DecodeNpcHostJournal(bytes); }
    void ValidateNpcHostSuccessor(NpcHostJournal a, NpcHostJournal b) { owner.ValidateNpcHostSuccessor(a, b); }
    void WriteRecoveryFile(string path, byte kind, byte[] bytes) { owner.WriteRecoveryFile(path, kind, bytes); }
}
'@
$writer = MemberNode $hostType 'NpcHostJournalWrite'
$parts += $writer.AddMembers([Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax[]]$endpoints.Members[0].Members).ToString()
$exists = Member $hostType 'NpcHostJournalExists'
if (($exists -replace '\s','') -cne 'privatestaticboolNpcHostJournalExists(stringpath){returnSystem.IO.File.Exists(path);}') { throw 'Unexpected physical journal existence endpoint' }
$parts += 'private static bool NpcHostJournalExists(string path) { return File.Exists(path); }' # M5 memory endpoint
$contrib = TypeNode (Parse (ReadLocal 'src/World/EtgMultiplayerNpcContributions.cs')) 'EtgMultiplayerPlugin'
$parts += Member $contrib 'ResetNpcContributions'
$retry = (TypeNode (Parse (ReadLocal 'src/World/EtgMultiplayerNpcJournalRetryCore.cs')) 'EtgMultiplayerNpcJournalRetryCore').ToString()
$reward = (TypeNode (Parse (ReadLocal 'src/World/EtgMultiplayerNpcRewardReceipt.cs')) 'NpcRewardEvidence').ToString()
$wirePath = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Recurse -Filter 'EtgMultiplayerCrestOfferingWire.cs')
if($wirePath.Count -ne 1){throw 'Crest wire source'}
$wire = Parse ([IO.File]::ReadAllText($wirePath[0].FullName))
$frame = (TypeNode $wire 'CrestOfferingFrame').ToString()
$command = (TypeNode $wire 'CrestOfferingCommand').ToString()
# Reuse only M5's existing fake native/file endpoints and runtime assertions.
$oracle = ReadLocal 'etg-test-lab/offline/World/test_track_m5_sites.ps1'
$begin = $oracle.IndexOf('        class PlayerController {')
$end = $oracle.IndexOf('"@',$begin)
if ($begin -lt 0 -or $end -lt $begin) { throw 'M5 memory fixture not found' }
$stubs = $oracle.Substring($begin,$end-$begin)
$code = @"
using System; using System.Collections.Generic; using System.IO;
namespace EtgMultiplayer {
$policy
$frame
$command
$reward
$retry
internal sealed class NpcTradeDeliveryCoordinator {
$($generation -join [Environment]::NewLine)
    // Unrelated native reward storage is outside this memory-backed journal fixture.
    internal static NpcTradeDeliveryCoordinator WithRewards<TReward,TExport>() { return new NpcTradeDeliveryCoordinator(); }
}
internal static class NpcTradeStorageFlow {
$($flowParts -join [Environment]::NewLine)
}
public class EtgMultiplayerPlugin {
class NpcTrade {}
class NpcTradeReward {}
class LocalDrop {}
public static int W13StaleAuthority() {
    var p = new EtgMultiplayerPlugin();
    p.duringEncode = delegate { p.participantId=Guid.NewGuid(); };
    Check(!p.PersistNpcContributionState() && p.reads==0 && p.writes==0 && p.npcJournalRetry.IsDirty,"stale host");
    p.duringEncode = delegate { p.branchId=Guid.NewGuid(); };
    Check(!p.PersistNpcContributionState() && p.reads==0 && p.writes==0,"stale branch");
    p.duringEncode = delegate { p.sessionEpoch++; };
    Check(!p.PersistNpcContributionState() && p.reads==0 && p.writes==0,"stale epoch");
    return 3;
}
$($parts -join [Environment]::NewLine)
$stubs
"@
$extra = @'
namespace EtgMultiplayer {
public static class W13JournalCases {
    static int checks;
    static void Check(bool ok) { if (!ok) throw new Exception("policy case " + checks); checks++; }
    public static int Run() {
        Guid host=Guid.NewGuid(), branch=Guid.NewGuid(), token=Guid.NewGuid();
        Check(NpcHostJournalPolicy.RecoveryKind==4 && NpcHostJournalPolicy.Format==2);
        Check(NpcHostJournalPolicy.Valid(host,branch,1,65535));
        Check(!NpcHostJournalPolicy.Valid(Guid.Empty,branch,1,1));
        Check(!NpcHostJournalPolicy.Valid(host,branch,0,1));
        Check(!NpcHostJournalPolicy.Valid(host,branch,1,65536));
        Check(NpcHostJournalPolicy.IsSuccessor(host,branch,2,8,host,branch,2,9));
        Check(!NpcHostJournalPolicy.IsSuccessor(host,branch,2,8,host,branch,2,7));
        Check(!NpcHostJournalPolicy.IsSuccessor(host,branch,2,8,branch,branch,2,8));
        Check(!NpcHostJournalPolicy.IsSuccessor(host,branch,2,8,host,host,2,8));
        Check(!NpcHostJournalPolicy.IsSuccessor(host,branch,2,8,host,branch,3,8));
        var a=new CrestOfferingFrame{command=CrestOfferingCommand.Commit,operation=host,requester=branch,token=token,door=8,floor=2};
        var b=new CrestOfferingFrame{command=CrestOfferingCommand.Commit,operation=host,requester=branch,token=token,door=8,floor=2};
        a.offerings[host]=token; b.offerings[host]=token;
        var oldFrames=new List<CrestOfferingFrame>{a}; var newFrames=new List<CrestOfferingFrame>{b};
        NpcHostJournalPolicy.ValidateCommitments(oldFrames,newFrames); Check(true);
        b.offerings[host]=Guid.Empty; bool rejected=false;
        try { NpcHostJournalPolicy.ValidateCommitments(oldFrames,newFrames); } catch(InvalidDataException){rejected=true;} Check(rejected);
        rejected=false; try {NpcHostJournalPolicy.ValidateCommitments(oldFrames,null);} catch(InvalidDataException){rejected=true;} Check(rejected);
        Check(!NpcHostJournalPolicy.RetainsEvidence(NpcRewardEvidence.Returned,NpcRewardEvidence.Observed,false,false));
        Check(!NpcHostJournalPolicy.RetainsEvidence(NpcRewardEvidence.Uncertain,NpcRewardEvidence.Returned,false,false));
        Check(NpcHostJournalPolicy.RetainsEvidence(NpcRewardEvidence.Returned,NpcRewardEvidence.Uncertain,false,false));
        Check(!NpcHostJournalPolicy.RetainsEvidence(NpcRewardEvidence.None,NpcRewardEvidence.None,false,true));
        return checks;
    }
}}
'@
Add-Type -TypeDefinition ($code + [Environment]::NewLine + $extra) -CompilerOptions '/langversion:5','/nowarn:0649,0169'
$n=[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
$n += [EtgMultiplayer.EtgMultiplayerPlugin]::W13StaleAuthority()
$m=[EtgMultiplayer.W13JournalCases]::Run()
Write-Output "W13-11 PASS: $n memory persistence checks; $m policy checks"
