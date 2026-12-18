#requires -Version 7.0
# T3-P2-W9-12 / #2736. No game, network I/O, or on-disk compiler output.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
$files = @(Get-EtgmSourceFile $src)
$libs = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') | ForEach-Object { Join-Path $PSHOME "$_.dll" }
foreach ($lib in $libs) { Add-Type -Path $lib }
# Bundled Roslyn references the preceding runtime major on some pwsh installations.
Add-Type -CompilerOptions '/langversion:5','/nowarn:1701,1702' -ReferencedAssemblies ($libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -TypeDefinition @'
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class W912LeaseAudit
{
    const string Field = "pendingTier0LeaseFlush", Core = "TierZeroProjectileLeaseFlushCore";
    static bool Target(SyntaxToken t) { return t.IsKind(SyntaxKind.IdentifierToken) && t.ValueText == Field; }
    static string Flat(SyntaxNode n) { return String.Concat(n.DescendantTokens().Select(t => t.Text)); }
    public static SyntaxNode Parse(string source, string path) {
        var tree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp5), path);
        var bad = tree.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
        if (bad != null) throw new Exception(bad.ToString());
        return tree.GetRoot();
    }
    // No external reader is needed. Reject all uses outside the real owner, not just simple "=".
    public static string Violation(SyntaxNode root, bool discovery) {
        foreach (var t in root.DescendantTokens().Where(Target)) {
            var owner = t.Parent.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault();
            if (!discovery || owner == null || owner.Identifier.ValueText != Core)
                return "outside owner: " + t.GetLocation().GetLineSpan();
            foreach (var n in t.Parent.AncestorsAndSelf()) {
                var arg = n as ArgumentSyntax;
                if ((arg != null && arg.RefKindKeyword.RawKind != 0) || n is RefExpressionSyntax ||
                    n.IsKind(SyntaxKind.MakeRefExpression) || n.IsKind(SyntaxKind.AddressOfExpression))
                    return "storage escape: " + t.GetLocation().GetLineSpan();
                if (n is StatementSyntax || n is MemberDeclarationSyntax) break;
            }
        }
        foreach (var trivia in root.DescendantTrivia())
            if (trivia.IsKind(SyntaxKind.DisabledTextTrivia) && SyntaxFactory.ParseTokens(trivia.ToString()).Any(Target))
                return "inactive raw field: " + trivia.GetLocation().GetLineSpan();
        return null;
    }
    static FieldDeclarationSyntax FindField(TypeDeclarationSyntax owner, string name) {
        return owner.Members.OfType<FieldDeclarationSyntax>().Single(f =>
            f.Declaration.Variables.Any(v => v.Identifier.ValueText == name));
    }
    static MethodDeclarationSyntax FindMethod(TypeDeclarationSyntax owner, string name) {
        return owner.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name);
    }
    static ClassDeclarationSyntax Plugin(SyntaxNode root) {
        return root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "EtgMultiplayerPlugin");
    }
    public static int CoreWriteSites;
    public static string[] Project(SyntaxNode discovery, SyntaxNode birth, SyntaxNode binding, SyntaxNode transport) {
        var plugin = Plugin(discovery);
        var core = plugin.Members.OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == Core);
        var holder = FindField(plugin,"tier0LeaseFlush");
        var field = FindField(core,Field);
        if (!core.Modifiers.Any(SyntaxKind.SealedKeyword) || !core.Modifiers.Any(SyntaxKind.PrivateKeyword) ||
            !holder.Modifiers.Any(SyntaxKind.PrivateKeyword) || !holder.Modifiers.Any(SyntaxKind.ReadOnlyKeyword) ||
            holder.Modifiers.Any(SyntaxKind.StaticKeyword) || holder.Declaration.Type.ToString() != Core ||
            !field.Modifiers.Any(SyntaxKind.PrivateKeyword) || field.Modifiers.Any(SyntaxKind.StaticKeyword) ||
            field.Declaration.Type.ToString() != "ReflectionTransportPeer") throw new Exception("not a private per-plugin peer slot");
        // The returned peer identity is needed for post-batch revalidation. No collection or writable storage is exposed.
        var service = FindField(core,"discovery");
        if (Flat(service) != "internalreadonlyEtgMultiplayer.ReflectionLeaseDiscoveryFlowdiscovery=newEtgMultiplayer.ReflectionLeaseDiscoveryFlow();" ||
            core.Members.Any(n => n != field && n != service && !(n is MethodDeclarationSyntax)) ||
            core.Members.OfType<MethodDeclarationSyntax>().Any(m => m.Modifiers.Any(SyntaxKind.StaticKeyword) ||
                m.ParameterList.Parameters.Any(p => p.Modifiers.Count != 0) ||
                !new[]{"void","bool","ReflectionTransportPeer"}.Contains(m.ReturnType.ToString())))
            throw new Exception("mutable storage or collection exposed by the core");
        CoreWriteSites = core.DescendantNodes().OfType<AssignmentExpressionSyntax>().Count(a => Target(a.Left.GetLastToken()));
        var enqueue = FindMethod(plugin,"TryEnqueueImmediateTier0LeaseQuery");
        var ns = ((CompilationUnitSyntax)birth).Members.OfType<NamespaceDeclarationSyntax>().Single(n => n.Name.ToString() == "EtgMultiplayer");
        var flow = ns.Members.OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "ProjectileBirthGroupFlow");
        var alias = ns.Usings.Single(u => u.Alias != null && u.Alias.Name.Identifier.ValueText == "BirthHost");
        var hostPlugin = Plugin(binding);
        var host = hostPlugin.Members.OfType<StructDeclarationSyntax>().Single(s => s.Identifier.ValueText == "ProjectileBirthHost");
        if (flow.Modifiers.ToString() != "internal static" || host.Modifiers.ToString() != "internal" ||
            Flat(alias) != "usingBirthHost=EtgMultiplayer.EtgMultiplayerPlugin.ProjectileBirthHost;" ||
            Flat(FindMethod(hostPlugin,"TickBirthGroups").Body) != "{ProjectileBirthGroupFlow.TickBirthGroups(newProjectileBirthHost(this));}")
            throw new Exception("birth flow / session host binding");
        var commit = FindMethod(flow,"CommitBirthGroupMembers");
        var deferral = FindMethod(host,"CommitWithLeaseDeferral");
        var cleanup = deferral.DescendantNodes().OfType<TryStatementSyntax>().Single().Finally;
        if (cleanup == null || !cleanup.Block.Statements.Select(Flat).SequenceEqual(
            new[]{"owner.deferTier0LeaseFlush=nested;","owner.tier0LeaseFlush.LeaveBirthBatch(nested);"}))
            throw new Exception("finally must restore the nesting marker before ending the pending-peer scope");
        var result = transport.DescendantNodes().OfType<EnumDeclarationSyntax>().Single(e => e.Identifier.ValueText == "LeaseCommit");
        var hostProjection = host.WithMembers(SyntaxFactory.List(new MemberDeclarationSyntax[] {
            FindField(host,"owner"), host.Members.OfType<ConstructorDeclarationSyntax>().Single(),
            host.Members.OfType<PropertyDeclarationSyntax>().Single(p => p.Identifier.ValueText == "State"), deferral }));
        var bridge=plugin.Members.OfType<PropertyDeclarationSyntax>().Single(p=>p.Identifier.ValueText=="ReflectionLeases");
        return new[]{String.Join("\n",new SyntaxNode[]{core,holder,FindField(plugin,"deferTier0LeaseFlush"),result,enqueue,hostProjection,bridge}.Select(n => n.ToString()))
            .Replace("EtgMultiplayer.ReflectionLeaseDiscoveryFlow","ReflectionLeaseDiscoveryFlow")
            .Replace("UnityEngine.Time.unscaledTime","Time.unscaledTime"),
            alias.ToString(), commit.ToString()};
    }
}
'@

$discoveryPath = Join-Path $src 'Gameplay/Combat/EtgMultiplayerProjectileTrapBridge.cs'
$transportPath = Join-Path $src 'Gameplay/Combat/EtgMultiplayerProjectileReflectionLeaseDiscovery.cs'
$birthPath = Join-Path $src 'Gameplay/Combat/EtgMultiplayerProjectileBirthRuntime.cs'
$bindingPath = Join-Path $src 'Gameplay/Combat/EtgMultiplayerEnemyProjectileSpeed.cs'
$discovery = $birth = $binding = $transport = $null
foreach ($file in $files) {
    $tree = [W912LeaseAudit]::Parse([IO.File]::ReadAllText($file.FullName),$file.FullName)
    $isDiscovery = $file.FullName -eq [IO.Path]::GetFullPath($discoveryPath)
    $violation = [W912LeaseAudit]::Violation($tree,$isDiscovery)
    if ($violation) { throw $violation }
    if ($isDiscovery) { $discovery = $tree }
    if ($file.FullName -eq [IO.Path]::GetFullPath($transportPath)) { $transport = $tree }
    if ($file.FullName -eq [IO.Path]::GetFullPath($birthPath)) { $birth = $tree }
    if ($file.FullName -eq [IO.Path]::GetFullPath($bindingPath)) { $binding = $tree }
}
if (!$discovery -or !$birth -or !$binding -or !$transport) { throw 'Missing lease, birth flow or host production input' }
$members,$hostAlias,$flowCommit = [W912LeaseAudit]::Project($discovery,$birth,$binding,$transport)

$negative = 0
function Reject([string]$code,[bool]$inOwnerFile,[string]$reason) {
    $found = [W912LeaseAudit]::Violation([W912LeaseAudit]::Parse($code,'negative.cs'),$inOwnerFile)
    if (!$found -or !$found.StartsWith($reason)) { throw "Expected '$reason' for $code, got '$found'" }
    $script:negative++
}
foreach ($use in 'pendingTier0LeaseFlush = null;','this.pendingTier0LeaseFlush = p;',
    'Use(ref other.pendingTier0LeaseFlush);','Use(out pendingTier0LeaseFlush);','var peer = other.pendingTier0LeaseFlush;') {
    Reject "partial class EtgMultiplayerPlugin { void M() { $use } }" $true 'outside owner'
}
Reject 'class TierZeroProjectileLeaseFlushCore { void M() { Use(ref pendingTier0LeaseFlush); } }' $true 'storage escape'
Reject 'class TierZeroProjectileLeaseFlushCore { void M() { Use(out pendingTier0LeaseFlush); } }' $true 'storage escape'
Reject @'
class Outside {
#if OTHER_BUILD
    void M() { pendingTier0LeaseFlush = null; }
#endif
}
'@ $false 'inactive raw field'

# Compile the real private commit gate in its flow, and the real try/finally in its borrowed host.
# Only the admitted batch work, ledger, admission outcome, clock and transport are stand-ins.
$fixture = @"
using System;
using System.Collections.Generic;
namespace EtgMultiplayer {
$hostAlias
internal delegate void W912Batch(uint key,float now,bool release,ref int committed);
internal sealed class Ledger {
    internal bool complete=true; internal int reads;
    internal bool GroupReceivedComplete(uint key) { reads++; return complete; }
}
internal sealed class EtgMultiplayerProjectilesState {
    internal readonly Ledger birthGroupLedger=new Ledger();
    internal readonly W912Batch AdmittedBatch;
    internal EtgMultiplayerProjectilesState(W912Batch run) { AdmittedBatch=run; }
}
internal static class ProjectileBirthGroupFlow {
    $flowCommit
    internal static void Exercise(BirthHost host,uint key,float now,bool release,ref int committed) {
        CommitBirthGroupMembers(host,key,now,release,ref committed);
    }
    internal static void CommitBirthGroupBatch(BirthHost host,uint key,float now,bool release,ref int committed) {
        host.State.AdmittedBatch(key,now,release,ref committed);
    }
}
public sealed class EtgMultiplayerPlugin {
$members
    sealed class ReflectionLeaseDiscoveryFlow {
        internal bool QueueImmediate(EtgMultiplayerPlugin plugin,ReflectionTransportPeer peer,NetworkProjectile state,float now){
            return plugin.TryCommitLeaseQuery(peer,state,now,null)==LeaseCommit.Queued;
        }
    }
    sealed class ReflectionTransportPeer { internal readonly int handle; internal ReflectionTransportPeer(int h){ handle=h; } }
    sealed class NetworkProjectile { internal LeaseCommit result; }
    static class Time { internal const float unscaledTime=23.5f; }
    sealed class BatchFault : Exception {}
    readonly EtgMultiplayerProjectilesState projectilesState;
    EtgMultiplayerPlugin() { projectilesState=new EtgMultiplayerProjectilesState(CommitBirthGroupBatch); }
    readonly Dictionary<int,ReflectionTransportPeer> reflectionTransportPeers=new Dictionary<int,ReflectionTransportPeer>();
    readonly List<ReflectionTransportPeer> validated=new List<ReflectionTransportPeer>();
    readonly List<int> sent=new List<int>();
    bool IsClient=true;
    int manualPeer, admissions, depth;
    Action<uint> batch;
    Action onSend;
    static int checks;
    static void Check(bool ok,string name) { if (!ok) throw new Exception(name); checks++; }
    ReflectionTransportPeer Pending { get { return tier0LeaseFlush.CaptureAfterCommit(); } }
    ReflectionTransportPeer Register(int handle) {
        manualPeer=handle;
        return reflectionTransportPeers[handle]=new ReflectionTransportPeer(handle);
    }
    void Request(LeaseCommit result) { TryEnqueueImmediateTier0LeaseQuery(new NetworkProjectile {result=result}); }
    LeaseCommit TryCommitLeaseQuery(ReflectionTransportPeer p,NetworkProjectile s,float now,object unused) {
        Check(IsClient && p==reflectionTransportPeers[manualPeer] && now==Time.unscaledTime && unused==null,"client queue parameters");
        admissions++; return s.result;
    }
    int Group(uint key,bool release) {
        int committed=0;
        ProjectileBirthGroupFlow.Exercise(new ProjectileBirthHost(this),key,Time.unscaledTime,release,ref committed);
        return committed;
    }
    void CommitBirthGroupBatch(uint key,float now,bool release,ref int committed) {
        Check(deferTier0LeaseFlush && now==Time.unscaledTime,"deferral entered before batch work");
        depth++; committed++;
        try { if (batch!=null) batch(key); } finally { depth--; }
    }
    bool ReflectionTransportPeerCurrent(ReflectionTransportPeer p) {
        Check(depth==0 && !deferTier0LeaseFlush && Pending==null,"revalidation after outer cleanup");
        validated.Add(p);
        ReflectionTransportPeer current;
        return reflectionTransportPeers.TryGetValue(manualPeer,out current) && current==p;
    }
    void FlushReflectionTransportBatch(int handle,int budget) {
        Check(budget==4 && depth==0 && !deferTier0LeaseFlush && Pending==null,"budget four; send after cleanup");
        sent.Add(handle);
        Action callback=onSend; onSend=null;
        if (callback!=null) callback();
    }

    static void AdmissionAndScope() {
        var a=new EtgMultiplayerPlugin(); var b=new EtgMultiplayerPlugin();
        Check(a.tier0LeaseFlush!=b.tier0LeaseFlush && a.Pending==null && b.Pending==null &&
            !a.deferTier0LeaseFlush && !b.deferTier0LeaseFlush,"independent empty defaults");
        a.Register(14); a.IsClient=false; a.Request(LeaseCommit.Queued);
        a.IsClient=true; a.reflectionTransportPeers.Clear(); a.Request(LeaseCommit.Queued);
        Check(a.admissions==0 && a.sent.Count==0 && a.Pending==null,"host/missing peer never admitted");
        a.Register(17); a.Request(LeaseCommit.Refused); a.Request(LeaseCommit.Skipped);
        Check(a.admissions==2 && a.sent.Count==0 && a.Pending==null,"refused/skipped never flush");
        a.Request(LeaseCommit.Queued);
        Check(a.sent.Count==1 && a.sent[0]==17 && a.validated.Count==0 && a.Pending==null,"unbatched client flushes directly");
        var ledger=a.projectilesState.birthGroupLedger; ledger.complete=false;
        Check(a.Group(1,false)==0 && ledger.reads==1 && !a.deferTier0LeaseFlush,"incomplete group not entered");
        Check(a.Group(2,true)==1 && ledger.reads==1 && a.sent.Count==1 && a.validated.Count==0,"release bypass; empty batch never sends");
    }
    static void NestedAndReentrant() {
        var a=new EtgMultiplayerPlugin(); var b=new EtgMultiplayerPlugin();
        var first=a.Register(13); b.Register(21); ReflectionTransportPeer last=null;
        a.batch=delegate(uint key) {
            if (key==1) {
                a.Request(LeaseCommit.Queued);
                Check(a.Pending==first && b.Pending==null && !b.deferTier0LeaseFlush,"pending peer isolated");
                b.Request(LeaseCommit.Queued);
                Check(b.sent.Count==1 && b.sent[0]==21 && a.sent.Count==0,"other plugin can flush independently");
                a.Group(2,false);
                Check(a.deferTier0LeaseFlush && a.Pending==last && a.sent.Count==0 && a.validated.Count==0,"nested exit retains last peer and never sends");
                a.Request(LeaseCommit.Refused);
                Check(a.Pending==last,"rejected query cannot replace pending peer");
            } else if (key==2) {
                Check(a.Pending==first,"nested entry preserves prior peer");
                last=a.Register(34);
                a.Request(LeaseCommit.Skipped);
                Check(a.Pending==first,"skipped query cannot replace another peer");
                a.Request(LeaseCommit.Queued);
                Check(a.Pending==last && a.sent.Count==0,"latest successful queue wins");
            } else { Check(key==3 && a.Pending==null,"reentrant batch starts empty"); }
        };
        a.onSend=delegate {
            Check(a.validated.Count==1 && a.validated[0]==last && a.sent[0]==last.handle,"captured actual last peer, revalidated before send");
            a.Group(3,false);
            Check(a.sent.Count==1 && a.validated.Count==1,"reentry cannot replay the cleared peer");
            a.Request(LeaseCommit.Queued);
        };
        Check(a.Group(1,false)==1 && a.sent.Count==2 && a.sent[1]==34 && a.validated.Count==1 &&
            a.Pending==null && !a.deferTier0LeaseFlush,"reentrant immediate request flushes once");
    }
    static void RetirementAndUnwind() {
        var a=new EtgMultiplayerPlugin(); var old=a.Register(8);
        a.batch=delegate { a.Request(LeaseCommit.Queued); a.Register(old.handle); };
        a.Group(1,false);
        Check(a.validated.Count==1 && a.validated[0]==old && a.sent.Count==0 && a.Pending==null,"replaced peer with same handle not flushed");
        a.batch=null; a.Group(2,false);
        Check(a.validated.Count==1,"stale peer not carried into another batch");

        var fresh=a.Register(42);
        a.batch=delegate(uint key) {
            if (key==3) {
                bool caught=false;
                try { a.Group(4,false); } catch (BatchFault) { caught=true; }
                Check(caught && a.deferTier0LeaseFlush && a.Pending==fresh && a.sent.Count==0 && a.validated.Count==1,
                    "inner exception restores outer scope and preserves queued peer");
            } else { a.Request(LeaseCommit.Queued); throw new BatchFault(); }
        };
        a.Group(3,false);
        Check(a.sent.Count==1 && a.sent[0]==42 && a.validated.Count==2 && a.validated[1]==fresh,"outer success flushes after inner exception");
        bool propagated=false;
        try { a.Group(5,false); } catch (BatchFault) { propagated=true; }
        Check(propagated && !a.deferTier0LeaseFlush && a.Pending==null && a.validated.Count==2 && a.sent.Count==1,
            "outer exception clears pending peer without sending or swallowing");
        a.batch=null; a.Group(6,false);
        Check(a.validated.Count==2 && a.sent.Count==1,"next empty batch cannot replay failed commit");
    }
    public static int Run() { AdmissionAndScope(); NestedAndReentrant(); RetirementAndUnwind(); return checks; }
}
}
"@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/optimize+'
$n = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS T3-P2-W9-12 #2736: C#5 in-memory $n/$n checks; Roslyn src=$($files.Count); core writes=$([W912LeaseAudit]::CoreWriteSites); external reads/writes/ref/out/collection escapes=0; negative controls=$negative/$negative."
