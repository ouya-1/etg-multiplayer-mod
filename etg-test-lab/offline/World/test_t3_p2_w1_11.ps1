$ErrorActionPreference = "Stop"
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$src = Join-Path $root 'src'
$world = Join-Path $src 'World'
$refs = @([Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location, [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)
$refs += @(Get-ChildItem (Join-Path $PSHOME 'ref') -Filter '*.dll' | ForEach-Object FullName)
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/nowarn:1701,1702','/langversion:5' -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class JournalAudit11
{
    static readonly CSharpParseOptions options = new CSharpParseOptions(LanguageVersion.CSharp5);
    static readonly string[] removed = {"npcTrades","npcTradeReceiptPairs","npcTradeReceiptMap","npcTradeReceiptCursor","npcTradeResume"};
    static readonly string[] storage = {"trades","pairs","generation","resume","cursor","map"};
    static readonly string[] ownerNames = {"npcTradeGeneration","npcTradeJournal","Journal","Generation","npcTradeStorageTail","Delivery"};
    static ISymbol SelectSymbol(SemanticModel model, SyntaxNode node)
    {
        var info = model.GetSymbolInfo(node);
        return info.Symbol ?? (info.CandidateSymbols.Length == 1 ? info.CandidateSymbols[0] : null);
    }
    static bool Same(ISymbol a, ISymbol b) { return SymbolEqualityComparer.Default.Equals(a,b); }
    static INamedTypeSymbol Type(CSharpCompilation compilation, string name)
    {
        var symbol=compilation.GetTypeByMetadataName("EtgMultiplayer." + name);
        if(symbol==null) throw new Exception("missing semantic owner: " + name);
        return symbol;
    }
    static IEnumerable<string> Violations(CSharpCompilation compilation, SyntaxTree tree)
    {
        var manager=Type(compilation,"NpcTradeJournalManager");
        var coordinator=Type(compilation,"NpcTradeDeliveryCoordinator");
        var plugin=Type(compilation,"EtgMultiplayerPlugin");
        var model=compilation.GetSemanticModel(tree);
        var owner=plugin.GetTypeMembers("NpcTradeStorageTailState").Single();
        foreach(var id in tree.GetRoot().DescendantNodes().OfType<IdentifierNameSyntax>())
        {
            var name=id.Identifier.ValueText;
            if(removed.Contains(name)) { yield return "legacy raw state " + id; continue; }
            if(!storage.Contains(name) && !ownerNames.Contains(name)) continue;
            var symbol=SelectSymbol(model,id);
            var member=id.Parent as MemberAccessExpressionSyntax;
            if(member!=null && member.Name==id)
            {
                symbol=symbol ?? SelectSymbol(model,member);
                // Roslyn may omit inaccessible private candidates. Resolve the receiver type,
                // including inferred aliases, then the exact member declared on the real owner.
                if(symbol==null && storage.Contains(name) && Same(model.GetTypeInfo(member.Expression).Type,manager))
                    symbol=manager.GetMembers(name).OfType<IFieldSymbol>().Single();
            }
            if(symbol==null) continue;
            var container=symbol.ContainingType;
            if(Same(container,manager) && symbol is IFieldSymbol && storage.Contains(name))
            {
                var enclosing=model.GetEnclosingSymbol(id.SpanStart);
                if(enclosing==null || !Same(enclosing.ContainingType,manager)) yield return "external raw journal state " + id.Parent;
                continue;
            }
            if (!((Same(container,manager) && name=="Generation") ||
                  (Same(container,coordinator) && name=="Journal") ||
                  (Same(container,owner) && name=="Delivery") ||
                  (Same(container,plugin) && (name=="npcTradeJournal" || name=="npcTradeGeneration" || name=="npcTradeStorageTail"))))
                continue;
            ExpressionSyntax target=id;
            if(member!=null && member.Name==id) target=member;
            while(target.Parent is ParenthesizedExpressionSyntax) target=(ExpressionSyntax)target.Parent;
            var a=target.Parent as AssignmentExpressionSyntax;
            var arg=target.Parent as ArgumentSyntax;
            var post=target.Parent as PostfixUnaryExpressionSyntax;
            var pre=target.Parent as PrefixUnaryExpressionSyntax;
            if((a!=null && a.Left==target) || (arg!=null && arg.RefKindKeyword.RawKind!=0) ||
               (post!=null && (post.IsKind(SyntaxKind.PostIncrementExpression) || post.IsKind(SyntaxKind.PostDecrementExpression))) ||
               (pre!=null && (pre.IsKind(SyntaxKind.PreIncrementExpression) || pre.IsKind(SyntaxKind.PreDecrementExpression))))
                yield return "external write/ref/out: " + target;
        }
    }

    public static string Member(string source, string type, string name)
    {
        var owner = CSharpSyntaxTree.ParseText(source, options).GetRoot().DescendantNodes()
            .OfType<TypeDeclarationSyntax>().Single(t => t.Identifier.ValueText == type);
        return owner.Members.Single(m => (m is MethodDeclarationSyntax && ((MethodDeclarationSyntax)m).Identifier.ValueText == name)
            || (m is PropertyDeclarationSyntax && ((PropertyDeclarationSyntax)m).Identifier.ValueText == name)
            || (m is ConstructorDeclarationSyntax && ((ConstructorDeclarationSyntax)m).Identifier.ValueText == name)
            || (m is FieldDeclarationSyntax && ((FieldDeclarationSyntax)m).Declaration.Variables.Any(v => v.Identifier.ValueText == name))
            || (m is TypeDeclarationSyntax && ((TypeDeclarationSyntax)m).Identifier.ValueText == name)).ToString();
    }

    public static string Run(string root)
    {
        int sources = 0, fields = 0, owners = 0, accessors = 0, getters = 0, controls = 0, external = 0;
        var trees=new List<SyntaxTree>();
        foreach (string path in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            string source = File.ReadAllText(path);
            var tree = CSharpSyntaxTree.ParseText(source, options, path);
            sources++;
            trees.Add(tree);
            bool scope = Path.GetFileName(path).StartsWith("EtgMultiplayerNpcTrade");
            if (!scope && !source.Contains("npcTrade") && !source.Contains("NpcTradeJournalManager")) continue;
            var error = tree.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
            if (error != null) throw new Exception(error.ToString());
            var nodes = tree.GetRoot().DescendantNodes().ToList();
            foreach (var node in nodes)
            {
                var name = node as IdentifierNameSyntax;
                if (!scope && name != null && name.Identifier.ValueText == "npcTradeGeneration") external++;
                var property = node as PropertyDeclarationSyntax;
                if (property != null && property.Identifier.ValueText == "npcTradeGeneration")
                {
                    if (!SyntaxFactory.AreEquivalent(property, SyntaxFactory.ParseMemberDeclaration(
                        "private int npcTradeGeneration { get { return npcTradeJournal.Generation; } }")))
                        throw new Exception("Generation facade is not read-only");
                    getters++;
                }
                if (property != null && property.Identifier.ValueText == "npcTradeJournal")
                {
                    if (!SyntaxFactory.AreEquivalent(property, SyntaxFactory.ParseMemberDeclaration(
                        "private NpcTradeJournalManager npcTradeJournal { get { return npcTradeStorageTail.Delivery.Journal; } }")))
                        throw new Exception("Journal accessor does not read the delivery owner");
                    accessors++;
                }
                var field = node as FieldDeclarationSyntax;
                if (field != null && field.Declaration.Type.ToString() == "NpcTradeJournalManager" &&
                    field.Declaration.Variables.Any(v => v.Identifier.ValueText == "Journal"))
                {
                    var owner = field.Parent as ClassDeclarationSyntax;
                    if (owner == null || owner.Identifier.ValueText != "NpcTradeDeliveryCoordinator" ||
                        owner.TypeParameterList != null || !(owner.Parent is NamespaceDeclarationSyntax) ||
                        ((NamespaceDeclarationSyntax)owner.Parent).Name.ToString() != "EtgMultiplayer" ||
                        !SyntaxFactory.AreEquivalent(field, SyntaxFactory.ParseMemberDeclaration(
                            "internal readonly NpcTradeJournalManager Journal = new NpcTradeJournalManager();")))
                        throw new Exception("Journal holder changed");
                    owners++;
                }
                if (field == null || !(field.Parent is ClassDeclarationSyntax)
                    || ((ClassDeclarationSyntax)field.Parent).Identifier.ValueText != "EtgMultiplayerPlugin") continue;
                foreach (var variable in field.Declaration.Variables)
                {
                    string key = variable.Identifier.ValueText;
                    if (removed.Contains(key) || key == "npcTradeGeneration" || key == "npcTradeJournal")
                        throw new Exception("legacy field " + key);
                    if (scope && !field.Modifiers.Any(SyntaxKind.StaticKeyword) && !field.Modifiers.Any(SyntaxKind.ConstKeyword)) fields++;
                }
            }
        }
        var compilation=CSharpCompilation.Create("JournalOwnerAudit",trees,
            new[]{MetadataReference.CreateFromFile(typeof(object).Assembly.Location)},
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var plugin=Type(compilation,"EtgMultiplayerPlugin");
        var holder=Type(compilation,"NpcTradeDeliveryCoordinator");
        var manager=Type(compilation,"NpcTradeJournalManager");
        var journal=holder.GetMembers("Journal").OfType<IFieldSymbol>().Single();
        var accessor=plugin.GetMembers("npcTradeJournal").OfType<IPropertySymbol>().Single();
        if (!journal.IsReadOnly || journal.IsStatic || !Same(journal.Type,manager) || !Same(accessor.Type,manager)
            || !accessor.IsReadOnly || !plugin.GetMembers("npcTradeGeneration").OfType<IPropertySymbol>().Single().IsReadOnly)
            throw new Exception("wrong semantic journal owner or facade");
        var journalFacade=(PropertyDeclarationSyntax)accessor.DeclaringSyntaxReferences.Single().GetSyntax();
        var terminal=journalFacade.DescendantNodes().OfType<ReturnStatementSyntax>().Single().Expression;
        if(!Same(SelectSymbol(compilation.GetSemanticModel(journalFacade.SyntaxTree),terminal),journal))
            throw new Exception("journal accessor does not bind the actual coordinator Journal");
        foreach(var tree in trees)
        {
            var bad=Violations(compilation,tree).FirstOrDefault();
            if(bad!=null) throw new Exception(tree.FilePath + ": " + bad);
        }
        string[] baseline={"npcTradeGeneration++;","this.npcTradeGeneration=1;","F(ref npcTradeGeneration);",
            "F(out npcTradeJournal.Generation);","npcTradeJournal.trades.Clear();","npcTrades.Add(t);"};
        string[] aliases={"var j=npcTradeJournal; j.Generation++;","var j=npcTradeJournal; j.cursor=0;",
            "var d=npcTradeStorageTail.Delivery; d.Journal=null;"};
        foreach(string mutation in baseline.Concat(aliases))
        {
            var broken=Mutation(mutation);
            if(!Violations(compilation.AddSyntaxTrees(broken),broken).Any()) throw new Exception("missed: " + mutation);
            controls++;
        }
        var legal=Mutation("var j=npcTradeJournal; j.ClearReceipts(); var copy=j.Snapshot(); var n=j.Generation;");
        if(Violations(compilation.AddSyntaxTrees(legal),legal).Any()) throw new Exception("legal journal API rejected");
        if (owners != 1 || accessors != 1 || getters != 1 || external < 2) throw new Exception("wrong owner or recovery facade");
        return "Roslyn C#5 sources=" + sources + " scopeFields=" + fields + " owner=1 externalReads=" + external +
            " externalWrites/ref/out=0 source negatives=" + controls + "/9 (6 original + 3 alias)";
    }
    static SyntaxTree Mutation(string source)
    {
        return CSharpSyntaxTree.ParseText("namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { void Mutation() {" +
            source + "}}}",options);
    }

    static string Flat(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t=>t.Text)); }
    public static string CommitProjection(string delivery)
    {
        var root=CSharpSyntaxTree.ParseText(delivery,options).GetRoot();
        var owner=root.DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Single(t=>t.Identifier.ValueText=="NpcTradeDeliveryCoordinator" && t.Parent is NamespaceDeclarationSyntax);
        var commit=owner.Members.OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText=="Commit");
        var persist=commit.DescendantNodes().OfType<IfStatementSyntax>().Single(i=>Flat(i.Condition)=="!port.Persist()");
        var gate=commit.DescendantNodes().OfType<IfStatementSyntax>().Single(i=>Flat(i.Condition).Contains("port.Current("));
        var publish=commit.DescendantNodes().OfType<IfStatementSyntax>().Single(i=>Flat(i.Condition)=="!Journal.TryPublish(generation,candidate)");
        var body=(BlockSyntax)gate.Parent;
        var life=commit.Body.Statements.OfType<TryStatementSyntax>().Single();
        if(body!=life.Block || persist.Parent!=body || publish.Parent!=body ||
           !(body.Statements.IndexOf(persist)<body.Statements.IndexOf(gate) && body.Statements.IndexOf(gate)<body.Statements.IndexOf(publish)) ||
           life.Finally==null) throw new Exception("Commit must persist -> check current/generation/dungeon -> publish, with finally");
        var or=(BinaryExpressionSyntax)gate.Condition;
        var left=(BinaryExpressionSyntax)or.Left;
        if(Flat(left.Left)!="!port.Current(player,host,branch,epoch,floor)" ||
           Flat(left.Right)!="generation!=Journal.Generation" || Flat(or.Right)!="!ReferenceEquals(dungeon,port.Dungeon)")
            throw new Exception("Commit does not use captured current/generation/dungeon");
        return Member(delivery,"NpcTradeDeliveryCoordinator","ICommitPort") + "\n" +
            Member(delivery,"NpcTradeDeliveryCoordinator","PersistedGeneration") + "\n" + commit + "\n" +
            Rename(commit.ReplaceNode(or,left), "CommitWithoutDungeon") + "\n" +
            Rename(commit.ReplaceNode(left,left.Left), "CommitWithoutGeneration") + "\n" +
            Rename(commit.ReplaceNode(left,left.Right), "CommitWithoutCurrent") + "\n" +
            Rename(commit.ReplaceNode(life,life.WithFinally(null)), "CommitWithoutFinally");
    }
    static MethodDeclarationSyntax Rename(MethodDeclarationSyntax method,string name)
    { return method.WithIdentifier(SyntaxFactory.Identifier(name)); }
    public static string WrongCurrentPort(string source)
    {
        var tree=CSharpSyntaxTree.ParseText(source,options).GetRoot();
        var port=tree.DescendantNodes().OfType<StructDeclarationSyntax>().Single(t=>t.Identifier.ValueText=="NpcTradeCommitPort");
        var current=port.Members.OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText=="Current");
        var call=current.Body.DescendantNodes().OfType<InvocationExpressionSyntax>().Single();
        if(Flat(call)!="host.NpcHostJournalCurrent(player,participant,branch,epoch,floor)") throw new Exception("wrong real Current forwarding");
        var args=call.ArgumentList.Arguments;
        var mutant=call.WithArgumentList(call.ArgumentList.WithArguments(SyntaxFactory.SeparatedList(new[]{args[0],args[2],args[1],args[3],args[4]})));
        port=port.ReplaceNode(call,mutant);
        var ctor=port.Members.OfType<ConstructorDeclarationSyntax>().Single();
        return port.ReplaceNode(ctor,ctor.WithIdentifier(SyntaxFactory.Identifier("WrongCurrentCommitPort")))
            .WithIdentifier(SyntaxFactory.Identifier("WrongCurrentCommitPort")).ToString();
    }

}
'@
[JournalAudit11]::Run($src)
function Part($name) { [IO.File]::ReadAllText((Join-Path $world ("EtgMultiplayerNpcTrade" + $name + ".cs"))) }
$delivery = Part 'Delivery'
$storage = [IO.File]::ReadAllText((Join-Path $world 'EtgMultiplayerNpcGunPayment.cs'))
$admission = [IO.File]::ReadAllText((Join-Path $world 'EtgMultiplayerNpcTalkAdmission.cs'))
$policy = Part 'Admission'
$hostPorts = [IO.File]::ReadAllText((Join-Path $world 'EtgMultiplayerNpcCoopFixes.cs'))
$wire = [IO.File]::ReadAllText((Join-Path $src 'Networking/NpcTradeWire.cs'))
$network = Part 'Network'
function Ordered($s, $steps) {
    $i = 0
    foreach ($step in $steps) {
        $i = $s.IndexOf($step, $i, [StringComparison]::Ordinal)
        if ($i -lt 0) { throw "Missing or out of order: $step" }
        $i += $step.Length
    }
}
Ordered ([JournalAudit11]::Member($storage,'EtgMultiplayerPlugin','ResetNpcTransactions')) @('npcTradeJournal.ClearTransactions();','npcTradeHostCandidate = null;', 'npcTradeNativePayments.Clear();','npcTradeRecoveredClaims.Clear();','npcTradeLoadedBranch = Guid.Empty;', 'npcTradeLoadedEpoch = 0;', 'npcTradeHostInventoryMismatch = false;', 'npcTradeJournal.RecordChange();','ResetNpcTradeRuntime();')
Ordered ([JournalAudit11]::Member($storage,'EtgMultiplayerPlugin','ResetNpcTradeRuntime')) @('npcTradeActions.Clear();','npcTradeJournal.ClearResume();','NpcRewards.Reset();','npcTradeInbox.Clear();','npcTradeJournal.ClearReceipts();','npcTradeGrantActive = false;','Delivery.ResetMaintenance();')
Ordered $admission @('private sealed class NpcTradeAction : INpcTradeResumeIdentity', '(NpcTradeAction)npcTradeJournal.ConsumeResume(action);', 'npcTradeJournal.ArmResume(pending);','try { pending.action.action.OnEnter(); }', 'finally','npcTradeJournal.CancelResume(pending);','if (!pending.nativeDebitEntered) CancelNpcTradeAction(pending);')
$commit = [JournalAudit11]::CommitProjection($delivery)
$wrongPort = [JournalAudit11]::WrongCurrentPort($storage)
$commitForward = [JournalAudit11]::Member($storage,'EtgMultiplayerPlugin','CommitNpcHostTransactions')
$commitPort = [JournalAudit11]::Member($storage,'EtgMultiplayerPlugin','NpcTradeCommitPort')
$commitFields = foreach ($name in 'npcTradeHostCandidate','npcTradeLoadedEpoch','npcTradeLoadedBranch','npcTradeWriting') {
    [JournalAudit11]::Member($storage,'NpcTradeStorageTailState',$name)
}
Ordered $wire @('internal static class NpcTradeWire','const byte Request = 0xB3, Reply = 0xB4')
Ordered $hostPorts @('MsgNpcTradeRequest = NpcTradeWire.Request;', 'MsgNpcTradeReply = NpcTradeWire.Reply;')
$binding = [regex]::Matches($network, '(?m)^using Port = [^;\r\n]+;')
if ($binding.Count -ne 1) { throw 'Missing or ambiguous NPC message port alias' }
Ordered $network @($binding[0].Value,'internal static class NpcTradeMessageFlow','internal static byte[] TryMapNpcTradeEquipment(', 'internal static NpcTrade ProcessNpcTradeCommand(')
$map = [JournalAudit11]::Member($network, 'NpcTradeMessageFlow', 'TryMapNpcTradeEquipment')
$process = [JournalAudit11]::Member($network, 'NpcTradeMessageFlow', 'ProcessNpcTradeCommand')
$mapForward = [JournalAudit11]::Member($hostPorts, 'EtgMultiplayerPlugin', 'TryMapNpcTradeEquipment')
$commandForward = [JournalAudit11]::Member($hostPorts, 'EtgMultiplayerPlugin', 'ProcessNpcTradeCommand')
Ordered $map @('port.Journal.Lookup(map, bytes, toWire);', 'if (cached != null) return cached;', 'port.ProjectReceipt(bytes, toWire, out source);', 'port.Journal.Remember(map, source, projected, toWire);')
Ordered $process @('int expectedGeneration = port.Journal.Generation;', 'target.Payment(payment) != null) return NpcTradeCodec.Copy(current);', 'expectedGeneration != port.Journal.Generation || !port.Commit(next)')
Ordered $commandForward @('return NpcTradeMessageFlow.ProcessNpcTradeCommand(new NpcTradeMessagePort(this), request, command, payment, participant, slot);')
$portMembers = foreach ($key in 'owner','NpcTradeMessagePort','Journal','Map','Commit') {
    [JournalAudit11]::Member($hostPorts, 'NpcTradeMessagePort', $key)
}
Ordered $admission @('NpcTradeAdmissionPolicy.BeginSubmission(ref pending.submitted)', 'NpcTradeAdmissionPolicy.Submit(npcTradeJournal, request, IsClient,', 'NpcTradeAdmissionPolicy.Prepare(npcTradeJournal, authority, pending.payment)')
$fixture = @'
using System;
using System.Collections.Generic;
using System.IO;

namespace EtgMultiplayer
{
    internal sealed class CompatPickupWireMap {}
    internal sealed class PickupObject {}
    internal sealed class PlayerController {}
    internal sealed class GameManager {
        internal static readonly GameManager Instance=new GameManager();
        internal PlayerController PrimaryPlayer=new PlayerController();
        internal object Dungeon=new object();
    }
    internal sealed class NpcTradeDeliveryCoordinator { DELIVERY_OWNER COMMIT_METHODS }
    internal static class NpcTradeMessageFlow { MAP_METHOD }
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NpcGunAction { public object action = new object(); }
        private sealed class NpcTradeAction : INpcTradeResumeIdentity { public NpcGunAction action = new NpcGunAction(); RESUME_IDENTITY }
        STATE_ACCESSORS
        private sealed class NpcTradeReward {}
        private sealed class LocalDrop {}
        private sealed class NpcTradeStorageTailState { STATE_DELIVERY COMMIT_FIELDS }
        COMMIT_FORWARD COMMIT_PORT WRONG_CURRENT_PORT
        // Game and disk boundaries only. The real host port and real Commit body run unchanged.
        readonly Guid participantId=Guid.NewGuid(), branchId=Guid.NewGuid();
        uint sessionEpoch=27;
        int hostFloorCounter=4;
        bool npcTradeHostInventoryMismatch, load=true, persist=true, throwPersist, advanceGeneration, swapDungeon, swapPlayer;
        List<NpcTrade> expectedCandidate;
        Exception commitError;
        readonly List<string> commitEvents=new List<string>();
        bool EnsureNpcHostTransactions() { commitEvents.Add("load"); return load; }
        Guid CurrentBranchId() { return branchId; }
        void ReportNpcInteractionError(Exception error) { commitError=error; commitEvents.Add("report"); }
        bool NpcHostJournalCurrent(PlayerController player, Guid participant, Guid branch, uint epoch, int floor) {
            commitEvents.Add("current");
            if(commitEvents.Count!=3 || commitEvents[1]!="persist" || !ReferenceEquals(npcTradeStorageTail.npcTradeHostCandidate,expectedCandidate)
               || npcTradeJournal.Count!=0 || npcTradeStorageTail.Delivery.PersistedGeneration!=-1)
                throw new Exception("Current observed out-of-order phase or prematurely published journal");
            return ReferenceEquals(player,GameManager.Instance.PrimaryPlayer)
                && participant==participantId && branch==branchId && epoch==sessionEpoch && floor==hostFloorCounter;
        }
        bool PersistNpcContributionState() {
            commitEvents.Add("persist");
            if(!npcTradeStorageTail.npcTradeWriting || !ReferenceEquals(npcTradeStorageTail.npcTradeHostCandidate,expectedCandidate)
               || npcTradeJournal.Count!=0 || npcTradeStorageTail.Delivery.PersistedGeneration!=-1)
                throw new Exception("Persist observed wrong staged candidate or premature publication");
            if(advanceGeneration) npcTradeJournal.RecordChange();
            if(swapDungeon) GameManager.Instance.Dungeon=new object();
            if(swapPlayer) GameManager.Instance.PrimaryPlayer=new PlayerController();
            if(throwPersist) throw new IOException("synthetic persist failure");
            return persist;
        }
        static EtgMultiplayerPlugin NewCommit() {
            var p=new EtgMultiplayerPlugin();
            p.npcTradeStorageTail.npcTradeLoadedBranch=p.branchId; p.npcTradeStorageTail.npcTradeLoadedEpoch=p.sessionEpoch;
            p.expectedCandidate=new List<NpcTrade>{new NpcTrade {id=Guid.NewGuid(), participant=p.participantId,
                service=Guid.NewGuid(), host=p.participantId, branch=p.branchId, epoch=p.sessionEpoch, floor=p.hostFloorCounter, kind=1}};
            p.expectedCandidate[0].payments.Add(new NpcTradePayment { id=Guid.NewGuid(), equipment=new byte[]{1}, stage=NpcTradePaymentStage.Reserved });
            return p;
        }
        bool Clean() { return !npcTradeStorageTail.npcTradeWriting && npcTradeStorageTail.npcTradeHostCandidate==null; }
        bool IsPublished() { return npcTradeJournal.Count==1 && npcTradeJournal.At(0)==expectedCandidate[0]
            && npcTradeStorageTail.Delivery.PersistedGeneration==npcTradeJournal.Generation; }
        bool NotPublished() { return npcTradeJournal.Count==0 && npcTradeStorageTail.Delivery.PersistedGeneration==-1; }
        bool Invalidated() { return npcTradeStorageTail.npcTradeLoadedBranch==Guid.Empty && npcTradeStorageTail.npcTradeLoadedEpoch==0; }
        bool Events(params string[] want) { return System.Linq.Enumerable.SequenceEqual(commitEvents,want); }
        static void ExerciseCommit() {
            var p=NewCommit();
            Check(new NpcTradeMessagePort(p).Commit(p.expectedCandidate) && p.Events("load","persist","current")
                && p.IsPublished() && p.npcTradeJournal.Generation==1 && !p.Invalidated() && p.Clean(),
                "real Commit stages -> persists -> checks -> publishes -> cleans: " + string.Join(",",p.commitEvents) + " " + p.commitError);
            var denied=NewCommit(); denied.persist=false;
            Check(!denied.CommitNpcHostTransactions(denied.expectedCandidate) && denied.Events("load","persist") &&
                denied.NotPublished() && !denied.Invalidated() && denied.Clean(), "failed persist cannot reach Current or publish");
            var thrown=NewCommit(); thrown.throwPersist=true;
            Check(!thrown.CommitNpcHostTransactions(thrown.expectedCandidate) && thrown.Events("load","persist","report") &&
                thrown.NotPublished() && thrown.Clean() && thrown.commitError is IOException && thrown.commitError.Message=="synthetic persist failure",
                "persist exception releases writer/candidate and reports");
            var invalid=NewCommit(); invalid.expectedCandidate.Add(invalid.expectedCandidate[0]);
            Check(!invalid.CommitNpcHostTransactions(invalid.expectedCandidate) && invalid.Events("load","report") &&
                invalid.NotPublished() && invalid.Clean() && invalid.commitError is InvalidDataException &&
                invalid.commitError.Message.Contains("duplicate or empty operation"), "invalid successor cannot persist and finally releases writer");
            var changed=NewCommit(); changed.swapPlayer=true;
            Check(!changed.CommitNpcHostTransactions(changed.expectedCandidate) && changed.Events("load","persist","current") &&
                changed.Invalidated() && changed.NotPublished() && changed.Clean(), "stale captured player blocks publish");
            var dungeon=NewCommit(); dungeon.swapDungeon=true;
            Check(!dungeon.CommitNpcHostTransactions(dungeon.expectedCandidate) && dungeon.Events("load","persist","current") &&
                dungeon.Invalidated() && dungeon.NotPublished() && dungeon.Clean(), "changed dungeon blocks publish");
            var generation=NewCommit(); generation.advanceGeneration=true;
            Check(!generation.CommitNpcHostTransactions(generation.expectedCandidate) && generation.Events("load","persist","current") &&
                generation.Invalidated() && generation.NotPublished() && generation.npcTradeJournal.Generation==1 && generation.Clean(),
                "changed generation rejects and invalidates the loaded journal");
            var wrong=NewCommit();
            Check(!wrong.npcTradeStorageTail.Delivery.Commit(new WrongCurrentCommitPort(wrong),wrong.expectedCandidate) &&
                wrong.Events("load","persist","current") && wrong.Invalidated() && wrong.NotPublished() && wrong.Clean(),
                "wrong real Current forwarder (participant and branch swapped) rejects otherwise valid commit");
            var noCurrent=NewCommit(); noCurrent.swapPlayer=true;
            Check(noCurrent.npcTradeStorageTail.Delivery.CommitWithoutCurrent(new NpcTradeCommitPort(noCurrent),noCurrent.expectedCandidate)
                && noCurrent.Events("load","persist") && noCurrent.IsPublished(), "deleting Current check publishes stale player");
            var noDungeon=NewCommit(); noDungeon.swapDungeon=true;
            Check(noDungeon.npcTradeStorageTail.Delivery.CommitWithoutDungeon(new NpcTradeCommitPort(noDungeon),noDungeon.expectedCandidate)
                && noDungeon.Events("load","persist","current") && noDungeon.IsPublished(), "deleting dungeon check publishes stale dungeon");
            var noGeneration=NewCommit(); noGeneration.advanceGeneration=true;
            Check(!noGeneration.npcTradeStorageTail.Delivery.CommitWithoutGeneration(new NpcTradeCommitPort(noGeneration),noGeneration.expectedCandidate)
                && noGeneration.Events("load","persist","current") && noGeneration.NotPublished() && !noGeneration.Invalidated() && noGeneration.Clean(),
                "deleting generation check loses authoritative reload even though TryPublish rejects");
            var noFinally=NewCommit(); noFinally.persist=false;
            Check(!noFinally.npcTradeStorageTail.Delivery.CommitWithoutFinally(new NpcTradeCommitPort(noFinally),noFinally.expectedCandidate)
                && noFinally.Events("load","persist") && noFinally.NotPublished() && !noFinally.Clean()
                && noFinally.npcTradeStorageTail.npcTradeWriting && ReferenceEquals(noFinally.npcTradeStorageTail.npcTradeHostCandidate,noFinally.expectedCandidate),
                "deleting finally leaks real writer state and staged candidate");
        }
        private CompatPickupWireMap pickupWireMap;
        internal struct NpcTradeMessagePort {
            PORT_MEMBERS
            internal byte[] ProjectReceipt(byte[] data, bool toWire, out byte[] source) {
                throw new Exception("a cached receipt must not enter native projection");
            }
        }
        MAP_FORWARD
        static int checks;
        static void Check(bool value, string reason) { if (!value) throw new Exception(reason); checks++; }
        public static int Run()
        {
            var p = new EtgMultiplayerPlugin();
            var q = new EtgMultiplayerPlugin();
            var a = p.npcTradeJournal;
            var b = q.npcTradeJournal;
            var pending = new NpcTradeAction();
            var other = new NpcTradeAction();
            object action = pending.action.action;
            Check(a != b && p.npcTradeGeneration == 0 && a.Count == 0 && a.ConsumeResume(action) == null, "defaults");
            var t = new NpcTrade { id = Guid.NewGuid(), participant = Guid.NewGuid(), service = Guid.NewGuid(),
                host = Guid.NewGuid(), branch = Guid.NewGuid(), epoch = 1, floor = 1, kind = 1 };
            var payment = new NpcTradePayment { id = Guid.NewGuid(), equipment = new byte[]{1}, stage = NpcTradePaymentStage.Reserved };
            t.payments.Add(payment);
            var next = new List<NpcTrade>{t};
            Check(a.TryPublish(0, next), "new authority");
            next.Clear();
            Check(!a.TryPublish(0, next) && a.Count == 1 && p.npcTradeGeneration == 1, "stale generation");
            Check(a.Find(t.id) == t && a.FindPayment(payment.id) == t && a.At(0) == t, "identity");
            Check(!NpcTradeAdmissionPolicy.Prepare(a, t, payment.id) && !payment.authorized && a.Generation == 1, "unconfirmed admission cannot change journal");
            var copy = a.Snapshot();
            copy[0].payments[0].equipment[0] = 3;
            copy.Clear();
            Check(a.Count == 1 && payment.equipment[0] == 1, "list or snapshot escaped");
            bool duplicate = false;
            try { NpcTradeCodec.Validate(new List<NpcTrade>{t,t}); } catch (InvalidDataException) { duplicate = true; }
            Check(duplicate, "duplicate operation accepted");
            NpcTradeCodec.MarkPayment(t, payment.id, NpcTradePaymentStage.Cancelled);
            a.RecordChange();
            Check(!NpcTradeCodec.CanAdvancePayment(payment.stage, NpcTradePaymentStage.Paid), "cancel revived");
            Check(NpcTradeCodec.Same(a.CaptureLocal(null, t.participant), a.Encode()), "capture");
            int seen = 0;
            foreach (NpcTrade value in a) if (value == t) seen++;
            Check(seen == 1, "enumeration");
            a.ArmResume(pending);
            Check(a.ConsumeResume(other.action.action) == null && a.ConsumeResume(action) == pending && a.ConsumeResume(action) == null, "resume single use");
            a.ArmResume(pending);
            a.CancelResume(other);
            Check(a.ConsumeResume(action) == pending, "stale finally stole newer action");
            a.ArmResume(pending);
            a.CancelResume(pending);
            Check(a.ConsumeResume(action) == null, "cancel");
            a.ArmResume(pending);
            pending.action.action = other.action.action;
            a.CancelResume(other);
            Check(a.ConsumeResume(action) == null && a.ConsumeResume(other.action.action) == pending, "live identity, not captured at arm; cancel requires pending reference");
            pending.action.action = action;
            for (int pass = 0; pass < 2; pass++)
            {
                int cycles = pass == 0 ? 8192 : 100000;
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < cycles; i++)
                {
                    a.ArmResume(pending);
                    if (a.ConsumeResume(other.action.action) != null || a.ConsumeResume(action) != pending)
                        throw new Exception("resume identity during allocation probe");
                    a.ArmResume(pending);
                    a.CancelResume(pending);
                }
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                if (pass == 1)
                {
                    Check(bytes == 0, "resume allocated");
                    Console.WriteLine("resume cycles={0} allocated={1} B", cycles, bytes);
                }
            }
            var m = new CompatPickupWireMap();
            var n = new CompatPickupWireMap();
            byte[] local = {1}, wire = {2};
            Check(a.Lookup(m, local, true) == null, "cold");
            a.Remember(m, local, wire, true);
            Check(a.Lookup(m, local, true) == wire && a.Lookup(m, wire, false) == local, "receipt direction");
            p.pickupWireMap = m;
            Check(p.TryMapNpcTradeEquipment(local, true) == wire && p.TryMapNpcTradeEquipment(wire, false) == local,
                "both directions use this owner's journal through the real message port");
            Check(a.Lookup(n, local, true) == null && a.Lookup(m, local, true) == null, "map invalidation");
            a.Remember(n, local, wire, true);
            Check(a.Lookup(m, local, true) == null, "stale map published");
            a.Remember(m, local, wire, true);
            a.ArmResume(pending);
            Check(b.Count == 0 && b.Generation == 0 && b.Lookup(m, local, true) == null && b.ConsumeResume(action) == null, "instance leakage");
            a.ClearTransactions(); a.RecordChange(); a.ClearResume(); a.ClearReceipts();
            Check(a.Count == 0 && p.npcTradeGeneration == 3 && a.Lookup(m, local, true) == null
                && a.ConsumeResume(action) == null && !a.TryPublish(2, next), "reset");
            int legacy=checks;
            ExerciseCommit();
            Console.WriteLine("legacy checks={0}; Commit checks={1}, including 5 executable mutation controls",legacy,checks-legacy);
            return checks;
        }
    }
}
'@
$owner = foreach ($name in 'npcTradeStorageTail','npcTradeJournal','npcTradeGeneration') {
    [JournalAudit11]::Member($storage, 'EtgMultiplayerPlugin', $name)
}
$stateDelivery = [JournalAudit11]::Member($storage, 'NpcTradeStorageTailState', 'Delivery')
$deliveryRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($delivery).GetRoot()
$deliveryNode = @($deliveryRoot.Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'NpcTradeDeliveryCoordinator' })
if ($deliveryNode.Count -ne 1) { throw 'Missing exact delivery coordinator' }
$deliveryMembers = @($deliveryNode[0].Members | Where-Object {
    $_.Identifier.ValueText -cin 'NpcTradeDeliveryCoordinator','RewardBook','WithRewards' -or
    $_.Declaration.Variables.Identifier.ValueText -cin 'Journal','rewardBook'
})
if ($deliveryMembers.Count -ne 6) { throw 'Expected live journal field, reward factory and constructors' }
$identity = [regex]::Matches($admission, '(?m)^\s*(object INpcTradeResumeIdentity\.ResumeIdentity\s*\{[^\r\n]+\})[ \t]*$')
if ($identity.Count -ne 1) { throw 'live private resume identity getter' }
$fixture = $fixture.Replace('STATE_ACCESSORS',($owner -join [Environment]::NewLine)).
    Replace('STATE_DELIVERY',$stateDelivery).Replace('DELIVERY_OWNER',(($deliveryMembers | ForEach-Object ToString) -join [Environment]::NewLine)).
    Replace('RESUME_IDENTITY',$identity[0].Groups[1].Value).
    Replace('COMMIT_METHODS',$commit).Replace('COMMIT_FORWARD',$commitForward).
    Replace('WRONG_CURRENT_PORT',$wrongPort).Replace('COMMIT_PORT',$commitPort).
    Replace('COMMIT_FIELDS',($commitFields -join [Environment]::NewLine))
$ledger = [IO.File]::ReadAllText((Join-Path $world 'NpcTradeLedger.cs'))
$fixture = $fixture.Replace('MAP_METHOD',$map).Replace('MAP_FORWARD',$mapForward).Replace('PORT_MEMBERS',($portMembers -join [Environment]::NewLine))
$unit = $binding[0].Value + [Environment]::NewLine + $ledger
foreach ($piece in @((Part 'JournalManager'),$policy,$fixture)) {
    $unit += [Environment]::NewLine + ($piece -replace '(?m)^using [^\r\n]+','')
}
Add-Type -TypeDefinition $unit -CompilerOptions '/langversion:5','/nowarn:0649'
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS T3-P2-W1-11 real manager + ledger C#5: isolation, stale, duplicate, cancel, resume, map, snapshot, reset and real commit ordering/cleanup; checks=$checks"
