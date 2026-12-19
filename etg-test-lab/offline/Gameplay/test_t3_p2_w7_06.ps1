#requires -Version 7.0
# #2707: analyze all product sources and run the actual core and grant-scope slices in memory.
$ErrorActionPreference = 'Stop'
$files = @(Get-ChildItem -LiteralPath (Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) src) -File -Recurse -Filter '*.cs')
$roslyn = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" })
foreach ($dll in $roslyn) { Add-Type -Path $dll }
Add-Type -ReferencedAssemblies ($roslyn + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public sealed class W706Audit
{
    const string Owner = "PickupGrantAndIdentityCore", Ref = "pickupGrantAndIdentity";
    const string OwnerFile = "EtgMultiplayerPickupGrantAndIdentityCore.cs", PluginFile = "EtgMultiplayerPickups.cs";
    static readonly Dictionary<string,string> Aliases = new Dictionary<string,string> {
        {"applyingPickupGrant","IsApplyingGrant"}, {"nextDropId","NextDropId"}, {"nextPickupNetId","NextPickupNetId"}
    };
    readonly HashSet<string> fields = new HashSet<string>(), facades = new HashSet<string>(), readers = new HashSet<string>();
    readonly Dictionary<string,int> calls = new Dictionary<string,int>();
    public readonly List<string> PluginProjection = new List<string>();
    public string CoreSource, ResetMethod, TradeProjection;
    bool tradeHostRoute, npcRestorePort, npcRestoreRoute;
    public int OwnerReferences, Commands;
    static string Tokens(SyntaxNode node) { return string.Concat(node.DescendantTokens().Select(t => t.Text)); }
    static void Need(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
    // Find the whole stored location, not just its last identifier (e.g. (p.nextDropId)++).
    static SyntaxNode Location(SyntaxNode node)
    {
        for (;;)
        {
            var m = node.Parent as MemberAccessExpressionSyntax;
            if (m != null && m.Name == node) { node = m; continue; }
            var p = node.Parent as ParenthesizedExpressionSyntax;
            if (p != null && p.Expression == node) { node = p; continue; }
            return node;
        }
    }
    void CheckCall(InvocationExpressionSyntax call, string command)
    {
        var method = call.Ancestors().OfType<MethodDeclarationSyntax>().First();
        string name = method.Identifier.ValueText, key = name + "/" + command, args = Tokens(call.ArgumentList);
        if (!calls.ContainsKey(key)) calls[key] = 0;
        calls[key]++; Commands++;
        if (command == "RestoreGrant")
        {
            var saved = method.DescendantNodes().OfType<VariableDeclaratorSyntax>().SingleOrDefault(v =>
                v.Initializer != null && Tokens(v.Initializer.Value) == "applyingPickupGrant" && args == "(" + v.Identifier.ValueText + ")");
            var begin = method.DescendantNodes().OfType<InvocationExpressionSyntax>().SingleOrDefault(i => Tokens(i.Expression) == Ref + ".BeginGrant");
            var end = call.Ancestors().OfType<FinallyClauseSyntax>().LastOrDefault();
            Need(saved != null && begin != null && end != null && saved.SpanStart < begin.SpanStart && begin.SpanStart < end.Parent.SpanStart,
                name + ": save the old grant before entering, then restore that same value in finally");
            PluginProjection.Add("void Scope" + name + "(System.Action work) { bool " + saved + "; " + begin +
                "; try { work(); } finally { " + call + "; } }");
        }
        else if (command == "CommitPreparedDrop" && name == "GroundedLocalDrop")
        {
            var locals = method.DescendantNodes().OfType<VariableDeclaratorSyntax>().Where(v => v.Initializer != null).ToList();
            var id = locals.Single(v => v.Identifier.ValueText == "id" && Tokens(v.Initializer.Value) == "nextDropId");
            var request = locals.Single(v => v.Identifier.ValueText == "request" && Tokens(v.Initializer.Value).StartsWith("BuildPickupMessage(MsgPickupDrop,id,"));
            var guard = method.DescendantNodes().OfType<IfStatementSyntax>().Single(s => Tokens(s.Condition) == "request==null" && s.Statement is ReturnStatementSyntax);
            Need(id.SpanStart < request.SpanStart && request.SpanStart < guard.SpanStart && guard.Span.End <= call.SpanStart,
                "drop ID consumed before successful request construction");
        }
        else if (command == "RestoreDropId" && name == "InstallProgress") Need(args == "(restore.snapshot.nextDrop)", key);
        else if (command == "RestoreDropId" && name == "PublishClientRecoveryCompletion") Need(args == "(completion.nextDrop)", key);
        else if (command == "ObserveTradePickup" && name == "ObservePickup") Need(args == "(id)", key);
        else if (command == "ObserveTradePickup" && (name == "EnsureNpcHostTransactions" || name == "RestoreHostNpcTrades")) Need(args == "(trade.pickupId)", key);
        else if (command == "ResetSessionIds") Need(name == "ResetPickupSession" && method.Body.Statements.Last().Span.Contains(call.Span), "not session-tail reset");
    }
    // Keep the logical ProcessNpcTradeCommand -> ObserveTradePickup call site anchored
    // across the extraction. Exercise its real observation statement and bound port below.
    void TradeRoute(string file, CompilationUnitSyntax root)
    {
        if (file == "EtgMultiplayerNpcTradeNetwork.cs")
        {
            var ns = root.Members.OfType<NamespaceDeclarationSyntax>().Single();
            var flow = ns.Members.OfType<ClassDeclarationSyntax>().Single();
            Need(ns.Name.ToString() == "EtgMultiplayer" && flow.Identifier.ValueText == "NpcTradeMessageFlow"
                && flow.Modifiers.ToString() == "internal static", "standalone NPC trade flow");
            var alias = root.Usings.Single(u => u.Alias != null && u.Alias.Name.Identifier.ValueText == "Port");
            Need(alias.Name.ToString() == "EtgMultiplayer.EtgMultiplayerPlugin.NpcTradeMessagePort", "NPC trade port alias");
            var m = flow.Members.OfType<MethodDeclarationSyntax>().Single(x => x.Identifier.ValueText == "ProcessNpcTradeCommand");
            var statements = m.Body.Statements;
            var observe = statements[statements.Count - 2];
            var observers = m.DescendantNodes().OfType<MemberAccessExpressionSyntax>().Where(x => x.Name.Identifier.ValueText == "ObservePickup").ToArray();
            Need(observers.Length == 1 && observe.Span.Contains(observers[0].Span) && Tokens(m.ParameterList.Parameters[0]) == "Portport"
                && Tokens(statements[statements.Count - 3]) == "if(expectedGeneration!=port.Journal.Generation||!port.Commit(next))returnnull;"
                && Tokens(observe) == "port.ObservePickup(target.pickupId);", "committed target pickup observation");
            var probe = SyntaxFactory.ParseMemberDeclaration("internal static void ProbePickup(Port port, W706Trade target) { " + observe + " }");
            TradeProjection = alias + "\n" + flow.WithMembers(SyntaxFactory.SingletonList(probe)).ToString()
                + "\ninternal sealed class W706Trade { internal int pickupId; }";
        }
        if (file == "EtgMultiplayerNpcCoopFixes.cs")
        {
            var host = root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(t => t.Identifier.ValueText == "EtgMultiplayerPlugin");
            var route = host.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "ProcessNpcTradeCommand");
            Need(Tokens(route.Body) == "{returnNpcTradeMessageFlow.ProcessNpcTradeCommand(newNpcTradeMessagePort(this),request,command,payment,participant,slot);}", "host NPC trade forwarding");
            var port = host.Members.OfType<StructDeclarationSyntax>().Single(t => t.Identifier.ValueText == "NpcTradeMessagePort");
            var holder = port.Members.OfType<FieldDeclarationSyntax>().Single(f => Tokens(f) == "privatereadonlyEtgMultiplayerPluginowner;");
            var ctor = port.Members.OfType<ConstructorDeclarationSyntax>().Single();
            var observe = port.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "ObservePickup");
            Need(Tokens(ctor.Body) == "{this.owner=owner;}" && Tokens(observe) == "internalvoidObservePickup(intid){owner.pickupGrantAndIdentity.ObserveTradePickup(id);}", "port observes on its owner");
            PluginProjection.Add(port.WithMembers(SyntaxFactory.List(new MemberDeclarationSyntax[]{ holder, ctor, observe })).ToString());
            tradeHostRoute = true;
        }
    }
    public void Scan(string file, string source)
    {
        var tree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp5));
        var root = tree.GetRoot();
        if (root.ContainsDiagnostics)
        {
            var d = tree.GetDiagnostics().FirstOrDefault(x => x.Severity == DiagnosticSeverity.Error);
            Need(d == null, file + ": " + d);
        }
        TradeRoute(file, (CompilationUnitSyntax)root);
        if (file == "EtgMultiplayerPitSweep.cs")
        {
            var flow = root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText=="PitSweepFlow");
            foreach(var call in flow.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(c=>Tokens(c.Expression)=="port.TakePickupNetId"))
            {
                var method=call.Ancestors().OfType<MethodDeclarationSyntax>().First();
                Need(method.Parent==flow && Tokens(method.ParameterList.Parameters[0])=="Portport" &&
                    Tokens(call.ArgumentList)=="()", "pit sweep pickup allocation port");
                CheckCall(call,"TakePickupNetId");
            }
        }
        if (file == "EtgMultiplayerHiddenFloorEntry.cs")
        {
            var port=root.DescendantNodes().OfType<StructDeclarationSyntax>().Single(c=>c.Identifier.ValueText=="PitSweepPort");
            var take=port.Members.OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText=="TakePickupNetId");
            Need(Tokens(take.Body)=="{returnowner.pickupGrantAndIdentity.TakePickupNetId();}","pit sweep must allocate on its owning plugin");
        }
        if (file == "EtgMultiplayerNpcTradeDelivery.cs")
        {
            var flow=root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText=="NpcTradeDeliveryCoordinator");
            var ensure=flow.Members.OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText=="EnsureHost");
            var observe=ensure.DescendantNodes().OfType<InvocationExpressionSyntax>().Single(i=>Tokens(i)=="port.ObservePickup(trade.pickupId)");
            var loop=observe.Ancestors().OfType<ForEachStatementSyntax>().First();
            Need(Tokens(loop.Expression)=="Journal" && loop.Identifier.ValueText=="trade","restored journal pickup observation");
            npcRestoreRoute=true;
        }
        if (file == "EtgMultiplayerNpcGunPayment.cs")
        {
            var port=root.DescendantNodes().OfType<StructDeclarationSyntax>().Single(c=>c.Identifier.ValueText=="NpcHostReadPort");
            var observe=port.Members.OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText=="ObservePickup");
            var ensure=port.Parent.ChildNodes().OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText=="EnsureNpcHostTransactions");
            Need(Tokens(observe.Body)=="{owner.pickupGrantAndIdentity.ObserveTradePickup(id);}" &&
                Tokens(ensure.Body)=="{returnnpcTradeStorageTail.Delivery.EnsureHost<NpcHostReadPort,NpcHostJournal,RecoveryInventory>(newNpcHostReadPort(this));}",
                "restored journal pickup port");
            npcRestorePort=true;
        }
        if (file == "EtgMultiplayerRecoveryCommit.cs")
        {
            var publish=root.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText=="Publish");
            var call=publish.DescendantNodes().OfType<InvocationExpressionSyntax>().Single(i=>Tokens(i)=="host.InstallProgress(restore)");
            Need(call.Parent is ExpressionStatementSyntax, "journal progress restore forwarding");
        }
        foreach (var tr in root.DescendantTrivia())
            if (tr.IsKind(SyntaxKind.DisabledTextTrivia))
                Need(!Aliases.Keys.Concat(new[]{Ref, "ObservePickup"}).Any(x => tr.ToString().Contains(x)), file + ": unreviewed conditional target");
        foreach (var t in root.DescendantTokens())
        {
            if (!t.IsKind(SyntaxKind.IdentifierToken)) continue;
            string name = t.ValueText;
            if (name != Owner && name != Ref && !Aliases.ContainsKey(name)) continue;
            var cls = t.Parent.AncestorsAndSelf().OfType<ClassDeclarationSyntax>().FirstOrDefault();
            bool core = file == OwnerFile && cls != null && cls.Identifier.ValueText == Owner;
            bool plugin = file == PluginFile && cls != null && cls.Identifier.ValueText == "EtgMultiplayerPlugin";
            string where = file + ":" + (t.GetLocation().GetLineSpan().StartLinePosition.Line + 1) + " " + name;
            if (name == Owner)
            {
                if (t.Parent == cls)
                {
                    Need(core && CoreSource == null && cls.Modifiers.Any(SyntaxKind.SealedKeyword), "owner type: " + where);
                    CoreSource = source;
                    ResetMethod = cls.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "ResetSessionIds").ToString();
                }
                continue;
            }
            var v = t.Parent as VariableDeclaratorSyntax;
            var field = v == null ? null : v.Parent.Parent as FieldDeclarationSyntax;
            if (name == Ref)
            {
                if (v != null)
                {
                    Need(plugin && field != null && Tokens(field) == "privatereadonly" + Owner + Ref + "=new" + Owner + "();", "owner lifetime: " + where);
                    OwnerReferences++; PluginProjection.Add(field.ToString()); continue;
                }
                var receiver = Location(t.Parent);
                var access = receiver.Parent as MemberAccessExpressionSyntax;
                Need(access != null && access.Expression == receiver, "owner escape: " + where);
                var invocation = access.Parent as InvocationExpressionSyntax;
                if (invocation != null && invocation.Expression == access) CheckCall(invocation, access.Name.Identifier.ValueText);
                else Need(Aliases.ContainsValue(access.Name.Identifier.ValueText), "owner member escape: " + where);
                continue;
            }
            if (field != null)
            {
                Need(core && field.Modifiers.Any(SyntaxKind.PrivateKeyword) && !field.Modifiers.Any(SyntaxKind.StaticKeyword)
                    && fields.Add(name), "external or non-private field: " + where);
                continue;
            }
            var prop = t.Parent as PropertyDeclarationSyntax;
            if (prop != null && prop.Identifier == t)
            {
                Need(plugin && facades.Add(name) && prop.AccessorList != null &&
                    Tokens(prop.AccessorList) == "{get{return" + Ref + "." + Aliases[name] + ";}}", "writable or wrong facade: " + where);
                PluginProjection.Add(prop.ToString()); continue;
            }
            if (core || !(t.Parent is IdentifierNameSyntax)) continue;
            var loc = Location(t.Parent);
            var assignment = loc.Parent as AssignmentExpressionSyntax;
            Need(!(assignment != null && assignment.Left == loc) && !(loc.Parent is PostfixUnaryExpressionSyntax)
                && !loc.Parent.IsKind(SyntaxKind.PreIncrementExpression) && !loc.Parent.IsKind(SyntaxKind.PreDecrementExpression),
                "external write: " + where);
            var arg = loc.Parent as ArgumentSyntax;
            Need(!(arg != null && arg.RefKindKeyword.RawKind != 0) && !(loc.Parent is MakeRefExpressionSyntax), "external reference escape: " + where);
            readers.Add(file + "/" + name);
            if (name == "nextDropId" && loc.Parent is AssignmentExpressionSyntax && Tokens(loc.Parent) == "journal.nextDrop=nextDropId"
                && loc.Ancestors().OfType<MethodDeclarationSyntax>().First().Identifier.ValueText == "CaptureClientJournal")
                readers.Add(file + "/CaptureClientJournal/" + name);
        }
    }
    void Required(string key, int count)
    {
        int actual; Need(calls.TryGetValue(key, out actual) && actual >= count, "missing call " + key);
    }
    public void Finish()
    {
        Need(CoreSource != null && fields.SetEquals(Aliases.Keys) && facades.SetEquals(Aliases.Keys) && OwnerReferences == 1, "incomplete ownership");
        Need(readers.Contains("EtgMultiplayerCurrency.cs/applyingPickupGrant") && readers.Contains("EtgMultiplayerRecoveryCompletion.cs/CaptureClientJournal/nextDropId"), "existing read-only clients");
        foreach (string path in new[]{"TryAcquireSharedEquipment","TryAcquireWorldConsumable","ApplyRecoveryInventory"})
        { Required(path + "/BeginGrant", 1); Required(path + "/RestoreGrant", 1); }
        foreach (string path in new[]{"RegisterOwnedHostPickup","CommitDirectHostPickup","HandlePickupDrop","TryCommitPitSweepOnce",
            "TryRedropRatPunchoutPickup","RelocateRatPhaseCollapseLoot","EnqueuePitSweepCarryover","TryDeliverPitSweepCarryoverEntry","MaterializePersonalLoot"})
            Required(path + "/TakePickupNetId", path == "MaterializePersonalLoot" ? 2 : 1);
        foreach (string path in new[]{"RestoreHostNpcTrades","ObservePickup"}) Required(path + "/ObserveTradePickup", 1);
        Need(npcRestoreRoute && npcRestorePort, "missing host journal pickup observation route");
        Need(tradeHostRoute && TradeProjection != null, "missing ProcessNpcTradeCommand observation route");
        Required("InstallProgress/RestoreDropId", 1); Required("PublishClientRecoveryCompletion/RestoreDropId", 1);
        Required("GroundedLocalDrop/CommitPreparedDrop", 1); Required("ResetPickupSession/ResetSessionIds", 1);
    }
}
'@
$audit = [W706Audit]::new()
foreach ($f in $files) { $audit.Scan($f.Name, [IO.File]::ReadAllText($f.FullName)) }
$audit.Finish()
$negativeCases = @(
    @('p.applyingPickupGrant = true;', 'external write:'),
    @('(p.nextDropId)++;', 'external write:'),
    @('++this.nextPickupNetId;', 'external write:'),
    @('p.nextDropId += 2;', 'external write:'),
    @('Use(ref p.nextDropId);', 'external reference escape:'),
    @('Use(out p.applyingPickupGrant);', 'external reference escape:'),
    @('var stolen = pickupGrantAndIdentity;', 'owner escape:')
)
$negativeCount = 0
foreach ($n in $negativeCases) {
    try { [W706Audit]::new().Scan('negative.cs', ('class Bad { void F() { ' + $n[0] + ' } }')) }
    catch {
        if (!$_.Exception.ToString().Contains($n[1])) { throw }
        $negativeCount++
        continue
    }
    throw "Negative control accepted: $($n[0])"
}

$nl = [Environment]::NewLine
$projection = $audit.CoreSource + $nl + 'namespace EtgMultiplayer {' + $nl + $audit.TradeProjection + $nl + 'public partial class EtgMultiplayerPlugin {' + $nl +
    [string]::Join($nl, $audit.PluginProjection) + $nl + @'
    static int checks;
    static void Check(bool ok, string why) { if (!ok) throw new System.Exception(why); checks++; }
    sealed class ScopeFailure : System.Exception {}
    static void CheckThrow(System.Action<System.Action> scope)
    {
        bool escaped = false;
        try { scope(delegate { throw new ScopeFailure(); }); }
        catch (ScopeFailure) { escaped = true; }
        Check(escaped, "exception must pass through the cleanup");
    }
    public static int VerifyPickupOwner()
    {
        var a = new EtgMultiplayerPlugin(); var b = new EtgMultiplayerPlugin(); var x = a.pickupGrantAndIdentity;
        var flags = System.Reflection.BindingFlags.DeclaredOnly | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static
            | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
        var storage = typeof(PickupGrantAndIdentityCore).GetFields(flags);
        Check(storage.Length == 3, "only the three target fields belong here");
        foreach (var f in storage)
            Check(f.IsPrivate && !f.IsStatic && f.FieldType == (f.Name == "applyingPickupGrant" ? typeof(bool) : typeof(int)), "private instance value: " + f.Name);
        foreach (var m in typeof(PickupGrantAndIdentityCore).GetMethods(flags))
        {
            Check(!m.IsStatic && (m.ReturnType == typeof(void) || m.ReturnType.IsPrimitive), "mutable return: " + m.Name);
            foreach (var arg in m.GetParameters()) Check(arg.ParameterType.IsPrimitive && !arg.ParameterType.IsByRef, "ref/out or mutable argument: " + m.Name);
        }
        Check(!object.ReferenceEquals(x, b.pickupGrantAndIdentity), "one owner per plugin");
        Check(!a.applyingPickupGrant && a.nextDropId == 1 && a.nextPickupNetId == 1, "defaults");
        b.pickupGrantAndIdentity.RestoreDropId(31); b.pickupGrantAndIdentity.ObserveTradePickup(48);

        // Each wrapper uses the product's actual save, begin and finally restore statements.
        var scopes = new System.Action<System.Action>[] { a.ScopeTryAcquireSharedEquipment, a.ScopeTryAcquireWorldConsumable, a.ScopeApplyRecoveryInventory };
        foreach (var outer in scopes)
        {
            outer(delegate {
                Check(a.applyingPickupGrant && !b.applyingPickupGrant, "outer grant isolated");
                foreach (var inner in scopes)
                {
                    inner(delegate { Check(a.applyingPickupGrant, "nested grant active"); });
                    Check(a.applyingPickupGrant, "successful nested scope preserves outer grant");
                    CheckThrow(inner);
                    Check(a.applyingPickupGrant, "throwing nested scope preserves outer grant");
                }
            });
            Check(!a.applyingPickupGrant, "successful outer exit restores false");
            CheckThrow(outer); Check(!a.applyingPickupGrant, "throwing outer exit restores false");
        }

        int prepared = a.nextDropId;
        Check(prepared == 1 && a.nextDropId == prepared, "preparing a drop does not consume it");
        x.CommitPreparedDrop(); Check(a.nextDropId == 2 && a.nextPickupNetId == 1, "committing consumes one drop only");
        x.RestoreDropId(42); Check(a.nextDropId == 42, "journal restore");
        x.RestoreDropId(3); Check(a.nextDropId == 3 && a.nextPickupNetId == 1, "publish the saved value, not a high-water mark");
        Check(x.TakePickupNetId() == 1 && x.TakePickupNetId() == 2 && a.nextPickupNetId == 3, "ordinary pickup post-increment");
        x.ObserveTradePickup(12); Check(a.nextPickupNetId == 13 && a.nextDropId == 3, "trade updates network ID only");
        x.ObserveTradePickup(4); x.ObserveTradePickup(12); Check(a.nextPickupNetId == 13, "older/duplicate trades cannot rewind");
        bool overflow = false;
        try { x.ObserveTradePickup(int.MaxValue); } catch (System.OverflowException) { overflow = true; }
        Check(overflow && a.nextPickupNetId == 13, "checked trade successor leaves state unchanged on overflow");
        x.ObserveTradePickup(int.MaxValue - 1);
        Check(x.TakePickupNetId() == int.MaxValue && a.nextPickupNetId == int.MinValue, "ordinary issuing still post-increments at the boundary");
        x.ObserveTradePickup(0); x.ObserveTradePickup(-1); Check(a.nextPickupNetId == int.MinValue, "nonpositive trades ignored even after wrap");
        x.ObserveTradePickup(5); Check(a.nextPickupNetId == 6, "positive trade recovers the high-water mark");
        a.ScopeApplyRecoveryInventory(delegate {
            x.ResetSessionIds();
            Check(a.nextDropId == 1 && a.nextPickupNetId == 1 && a.applyingPickupGrant, "session clears IDs, not a nested grant");
        });
        Check(!a.applyingPickupGrant && x.TakePickupNetId() == 1, "restart from one");
        Check(!b.applyingPickupGrant && b.nextDropId == 31 && b.nextPickupNetId == 49, "other instance unchanged");
        Check(new ResetOrderProbe().Observe(), "reset must write drop before network");
        var routed = new EtgMultiplayerPlugin();
        NpcTradeMessageFlow.ProbePickup(new NpcTradeMessagePort(routed), new W706Trade { pickupId = 72 });
        Check(routed.nextPickupNetId == 73 && routed.nextDropId == 1 && a.nextPickupNetId == 2 && b.nextPickupNetId == 49, "standalone trade observation reaches only its bound owner");
        return checks;
    }
}
// Replay the unmodified product reset body against observing setters, since final values alone
// cannot distinguish the two write orders. The real, uninstrumented instance also ran above.
sealed class ResetOrderProbe
{
    int drop = 17, net = 23; string order = "";
    int nextDropId { set { if (net != 23 || value != 1) throw new System.Exception("drop reset order"); drop = value; order += "D"; } }
    int nextPickupNetId { set { if (drop != 1 || value != 1) throw new System.Exception("network reset order"); net = value; order += "N"; } }
    public bool Observe() { ResetSessionIds(); return order == "DN" && drop == 1 && net == 1; }
'@ + $nl + $audit.ResetMethod + $nl + '} }'
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition $projection
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::VerifyPickupOwner()
"PASS T3-P2-W7-06 #2707 | src=$($files.Count) | coreFields=3 ownerRefs=$($audit.OwnerReferences) readOnlyFacades=3 | externalWrites=0 refOut=0 mutableEscapes=0 | commandSites=$($audit.Commands) | negatives=$negativeCount/$($negativeCases.Count) | CSharp5InMemory=$checks | nestedGrant=3x3 normal/throw, reset=drop>net, trade=checked-max, issue=post++"
