$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$flowPath = 'src/Gameplay/ItemsAndOther/Items/EtgMultiplayerActiveEffectAuthority.cs'
$hostPath = 'src/Gameplay/ItemsAndOther/Items/EtgMultiplayerItemSustainedTxns.cs'
$flow = [IO.File]::ReadAllText((Join-Path $root $flowPath))
$hostText = [IO.File]::ReadAllText((Join-Path $root $hostPath))
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Parse([string]$s) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$opts)
    $bad = @($tree.GetDiagnostics() | Where-Object Severity -eq 'Error')
    if ($bad.Count) { throw ($bad -join [Environment]::NewLine) }
    return $tree.GetRoot()
}
$f = Parse $flow
$h = Parse $hostText
$state = Parse ([IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/ItemsAndOther/Items/EtgMultiplayerActiveEffectsState.cs')))
$peers = Parse ([IO.File]::ReadAllText((Join-Path $root 'src/Session/EtgMultiplayerModNetworkHeartbeat.cs')))
function Method($tree,[string]$name,[switch]$AsNode) {
    $found = @($tree.DescendantNodes() | Where-Object { $_.GetType().Name -eq 'MethodDeclarationSyntax' -and $_.Identifier.ValueText -ceq $name })
    if ($found.Count -ne 1) {throw "Method $name found $($found.Count)"}
    if ($AsNode) { return $found[0] }
    return $found[0].ToString()
}
if ($flow -match 'partial class EtgMultiplayerPlugin' -or $flow -notmatch 'internal static class ActiveItemAuthorityFlow') { throw 'owner' }
if ($flow -match '\.host\.|\.V\.|AuthorityAuthority') { throw 'invalid qualification' }
if (([regex]::Matches($hostText,'class ActiveItemAnswer\b')).Count -ne 1) { throw 'answer identity anchor' }
$answer = @($h.DescendantNodes() | Where-Object { $_.GetType().Name -eq 'ClassDeclarationSyntax' -and $_.Identifier.ValueText -ceq 'ActiveItemAnswer' })[0].ToString()
$lookup = Method $f 'TryPeerBySlot'
$still = Method $f 'ParticipantStillHoldsSlot'
$settle = Method $f 'IsActiveItemAnswerSettled'
$defer = Method $f 'AnswerActiveItemDeferred'
$unknown = Method $f 'AnswerActiveItemIndeterminate'
$src = @"
using System;
using System.Collections.Generic;
using ActiveItemAnswer = EtgMultiplayerPlugin.ActiveItemAnswer;
internal struct Vector2 {}
internal class PlayerItem {}
internal static class Time { public static int frameCount; public static float unscaledTime = 0f; }
internal struct PeerHandle {}
internal class Peer { public int assignedSlot; public Guid incarnationId; }
internal class EtgMultiplayerPlugin {
    private const int ActiveItemResendQuota = 8;
    internal readonly Dictionary<PeerHandle,Peer> AuthorityPeers = new Dictionary<PeerHandle,Peer>();
    internal readonly List<Peer> AuthorityParticipants = new List<Peer>();
    internal byte sentReason;
    internal void AuthoritySendActiveItemUsed(Peer p,int item,uint ordinal,byte profile,Vector2 point,byte result,byte reason) { sentReason=reason; }
    $answer
}
internal static class V { internal const byte ActiveItemResultRejected=0, ActiveItemReasonDeferred=6, ActiveItemReasonIndeterminate=7; }
public static class W19AuthorityCases {
    $lookup
    $still
    $settle
    $defer
    $unknown
    private static void Check(bool ok,string msg) { if(!ok) throw new Exception(msg); }
    public static void Run() {
        var budget=new ActiveItemAnswer.ResendBudget(); var a=new ActiveItemAnswer(); var different=new ActiveItemAnswer();
        budget.BeginFrame();
        Check(budget.Spend(a,1,true)==ActiveItemAnswer.ResendBudget.Charge.Spent,"first owner");
        Check(budget.Spend(a,1,true)==ActiveItemAnswer.ResendBudget.Charge.Duplicate,"duplicate charge");
        Check(budget.Spend(different,1,true)==ActiveItemAnswer.ResendBudget.Charge.Spent,"object identity");
        for(int i=2;i<7;i++) Check(budget.Spend(a,i,true)==ActiveItemAnswer.ResendBudget.Charge.Spent,"fill owner");
        Check(budget.Spend(a,7,true)==ActiveItemAnswer.ResendBudget.Charge.Full,"reserve for sweep");
        Check(budget.Spend(a,7,false)==ActiveItemAnswer.ResendBudget.Charge.Spent,"sweep reserve");
        budget.BeginFrame(); Check(!budget.HasRoom,"same update not refilled"); Time.frameCount++; budget.BeginFrame(); Check(budget.HasRoom,"next update");
        var h=new EtgMultiplayerPlugin(); var other=new EtgMultiplayerPlugin(); var p=new Peer(); p.assignedSlot=2; p.incarnationId=Guid.NewGuid();
        a.ownerAcked=true; a.consumers.Add(2); a.consumerIncarnations[2]=p.incarnationId;
        h.AuthorityParticipants.Add(p); Check(!IsActiveItemAnswerSettled(h,a),"disconnected seat retained");
        h.AuthorityPeers.Add(new PeerHandle(),p); Check(!IsActiveItemAnswerSettled(h,a),"unconfirmed live");
        var rebound=new Peer(); rebound.assignedSlot=2; rebound.incarnationId=Guid.NewGuid(); h.AuthorityPeers[new PeerHandle()]=rebound;
        Check(IsActiveItemAnswerSettled(h,a),"rebound does not inherit");
        AnswerActiveItemDeferred(h,p,1,2,3,new Vector2()); AnswerActiveItemIndeterminate(other,p,1,2,3,new Vector2());
        Check(h.sentReason==6 && other.sentReason==7,"deferred distinct from unknown");
    }
}
"@
Add-Type -TypeDefinition $src -CompilerOptions '/langversion:5','/warn:0'
[W19AuthorityCases]::Run()
$useNode = Method $f HandleActiveItemUse -AsNode
$use = $useNode.ToString()
# Only a real, unconditional command on the authenticated slot marks the dispatch boundary.
$expected = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseStatement('host.AuthorityState.MarkActiveItemRetired(connection.assignedSlot, ordinal);')
$mark = @($useNode.Body.Statements | Where-Object { [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::AreEquivalent($_,$expected,$false) })
if ($mark.Count -ne 1) { throw 'Missing or duplicated admission retirement command' }
$treeProperty = [Microsoft.CodeAnalysis.SyntaxNode].GetProperty('SyntaxTree')
$trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@($treeProperty.GetValue($f),$treeProperty.GetValue($h),$treeProperty.GetValue($state),$treeProperty.GetValue($peers))
$bcl = [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile([object].Assembly.Location)
$binding = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('W19Admission').AddSyntaxTrees($trees).AddReferences($bcl)
$command = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($binding.GetSemanticModel($trees[0]),$mark[0].Expression,[Threading.CancellationToken]::None).Symbol
$owner = $binding.GetTypeByMetadataName('EtgMultiplayer.EtgMultiplayerActiveEffectsState')
if (!$command -or $command.IsStatic -or ![Microsoft.CodeAnalysis.SymbolEqualityComparer]::Default.Equals($command.ContainingType,$owner)) { throw 'Wrong admission retirement owner' }
$markOffset = $mark[0].SpanStart - $useNode.SpanStart
$send = Method $f SendActiveItemAnswerToConsumers
function Assert-Ordered([string]$s, [string[]]$parts) {
    $idx=0
    foreach ($part in $parts) {
        $hit=$s.IndexOf($part,$idx,[StringComparison]::Ordinal)
        if ($hit -lt 0) { throw "Missing/incorrectly ordered: $part" }
        $idx=$hit+$part.Length
    }
}
Assert-Ordered ($use.Substring(0,$markOffset)) @('!host.AuthorityPeers.TryGetValue(source, out connection)','packet[5] != connection.assignedSlot','RecordInvalidUse();','return;','if (recorded != null)','AnswerActiveItemDeferred(host, connection','SendActiveItemAnswerToConsumers(host, recorded, ordinal, true, true);','return;','if (!EnsureActiveItemAnswerRoom','AnswerActiveItemDeferred(host, connection')
Assert-Ordered ($use.Substring($markOffset + $mark[0].Span.Length)) @('host.AuthorityExecuteAuthoritativeActiveProfile')
Assert-Ordered $send @('entry.consumerIncarnations.TryGetValue','peer.incarnationId != boundConsumer','continue;','(entry.unknown || ownerOnly) && peer.assignedSlot != entry.ownerSlot','Spend(entry, peer.assignedSlot, ownerOnly)','Charge.Duplicate) continue;','host.AuthorityTrySendWorldPacketToPeer(entry.packet, pair.Key)')
if ($send.Contains('ExecuteAuthoritativeActiveProfile') -or [regex]::Matches($use,'host\.AuthorityExecuteAuthoritativeActiveProfile\(').Count -ne 1) { throw 'resend may execute twice' }
Write-Output 'PASS W19-11 C#5 parse + actual resend budget, identity, reserve, slot rebind, distinguished replies; unauthorized/duplicate dispatch ordering checked.'
