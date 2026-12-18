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
    static bool Protected(SyntaxNode n)
    {
        return n.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(i =>
            i.Identifier.ValueText == "npcTradeGeneration" || i.Identifier.ValueText == "npcTradeJournal"
            || removed.Contains(i.Identifier.ValueText));
    }
    static bool Forbidden(SyntaxNode n)
    {
        var id = n as IdentifierNameSyntax;
        if (id != null && removed.Contains(id.Identifier.ValueText)) return true;
        var a = n as AssignmentExpressionSyntax;
        if (a != null && Protected(a.Left)) return true;
        var arg = n as ArgumentSyntax;
        if (arg != null && arg.RefKindKeyword.RawKind != 0 && Protected(arg.Expression)) return true;
        var post = n as PostfixUnaryExpressionSyntax;
        if (post != null && Protected(post.Operand)) return true;
        var pre = n as PrefixUnaryExpressionSyntax;
        if (pre != null && (pre.IsKind(SyntaxKind.PreIncrementExpression) || pre.IsKind(SyntaxKind.PreDecrementExpression))
            && Protected(pre.Operand)) return true;
        var member = n as MemberAccessExpressionSyntax;
        return member != null && member.Expression.ToString().EndsWith("npcTradeJournal")
            && new[]{"trades","pairs","generation","resume","cursor","map"}.Contains(member.Name.Identifier.ValueText);
    }

    public static string Member(string source, string type, string name)
    {
        var owner = CSharpSyntaxTree.ParseText(source, options).GetRoot().DescendantNodes()
            .OfType<TypeDeclarationSyntax>().Single(t => t.Identifier.ValueText == type);
        return owner.Members.Single(m => (m is MethodDeclarationSyntax && ((MethodDeclarationSyntax)m).Identifier.ValueText == name)
            || (m is PropertyDeclarationSyntax && ((PropertyDeclarationSyntax)m).Identifier.ValueText == name)
            || (m is ConstructorDeclarationSyntax && ((ConstructorDeclarationSyntax)m).Identifier.ValueText == name)
            || (m is FieldDeclarationSyntax && ((FieldDeclarationSyntax)m).Declaration.Variables.Any(v => v.Identifier.ValueText == name))).ToString();
    }

    public static string Run(string root)
    {
        int sources = 0, fields = 0, owners = 0, getters = 0, controls = 0, external = 0;
        foreach (string path in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            string source = File.ReadAllText(path);
            var tree = CSharpSyntaxTree.ParseText(source, options, path);
            sources++;
            bool scope = Path.GetFileName(path).StartsWith("EtgMultiplayerNpcTrade");
            if (!scope && !source.Contains("npcTrade") && !source.Contains("NpcTradeJournalManager")) continue;
            var error = tree.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
            if (error != null) throw new Exception(error.ToString());
            var nodes = tree.GetRoot().DescendantNodes().ToList();
            foreach (var node in nodes)
            {
                if (Forbidden(node)) throw new Exception(path + ": external write or exposed state: " + node);
                var name = node as IdentifierNameSyntax;
                if (!scope && name != null && name.Identifier.ValueText == "npcTradeGeneration") external++;
                var property = node as PropertyDeclarationSyntax;
                if (property != null && property.Identifier.ValueText == "npcTradeGeneration")
                {
                    if (property.AccessorList.Accessors.Count != 1 || !property.ToString().Contains("get { return npcTradeJournal.Generation; }"))
                        throw new Exception("Generation facade is not read-only");
                    getters++;
                }
                var field = node as FieldDeclarationSyntax;
                if (field == null || !(field.Parent is ClassDeclarationSyntax)
                    || ((ClassDeclarationSyntax)field.Parent).Identifier.ValueText != "EtgMultiplayerPlugin") continue;
                foreach (var variable in field.Declaration.Variables)
                {
                    string key = variable.Identifier.ValueText;
                    if (removed.Contains(key) || key == "npcTradeGeneration") throw new Exception("legacy field " + key);
                    if (key == "npcTradeJournal")
                    {
                        if (!field.ToString().Contains("private readonly NpcTradeJournalManager npcTradeJournal = new NpcTradeJournalManager();"))
                            throw new Exception("owner changed");
                        owners++;
                    }
                    if (scope && !field.Modifiers.Any(SyntaxKind.StaticKeyword) && !field.Modifiers.Any(SyntaxKind.ConstKeyword)) fields++;
                }
            }
        }
        foreach (string mutation in new[]{"npcTradeGeneration++;","this.npcTradeGeneration=1;","F(ref npcTradeGeneration);",
            "F(out npcTradeJournal.Generation);","npcTradeJournal.trades.Clear();","npcTrades.Add(t);"})
        {
            var broken = CSharpSyntaxTree.ParseText("class Broken {void M() {" + mutation + "}}", options);
            if (!broken.GetRoot().DescendantNodes().Any(Forbidden)) throw new Exception("missed: " + mutation);
            controls++;
        }
        if (owners != 1 || getters != 1 || external < 2) throw new Exception("wrong owner or recovery facade");
        return "Roslyn C#5 sources=" + sources + " scopeFields=" + fields + " owner=1 externalReads=" + external +
            " externalWrites/ref/out=0 controls=" + controls;
    }
}
'@
[JournalAudit11]::Run($src)
function Part($name) { [IO.File]::ReadAllText((Join-Path $world ("EtgMultiplayerNpcTrade" + $name + ".cs"))) }
$delivery = Part 'Delivery'
$storage = $delivery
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
Ordered $storage @('partial void ResetNpcTransactions()', 'npcTradeJournal.ClearTransactions();','npcTradeHostCandidate = null;', 'npcTradeNativePayments.Clear();','npcTradeRecoveredClaims.Clear();','npcTradeLoadedBranch = Guid.Empty;', 'npcTradeLoadedEpoch = 0;', 'npcTradeHostInventoryMismatch = false;', 'npcTradeJournal.RecordChange();','ResetNpcTradeRuntime();')
Ordered $delivery @('private void ResetNpcTradeRuntime()', 'npcTradeActions.Clear();','npcTradeJournal.ClearResume();','npcTradeRewards.Clear();','npcTradeInbox.Clear();','npcTradeJournal.ClearReceipts();','npcTradeGrantActive = false;')
Ordered $admission @('private sealed class NpcTradeAction : INpcTradeResumeIdentity', '(NpcTradeAction)npcTradeJournal.ConsumeResume(action);', 'npcTradeJournal.ArmResume(pending);','try { pending.action.action.OnEnter(); }', 'finally','npcTradeJournal.CancelResume(pending);','if (!pending.nativeDebitEntered) CancelNpcTradeAction(pending);')
Ordered $storage @('private bool CommitNpcHostTransactions','npcTradeJournal.ValidateSuccessor(candidate);','if (!PersistNpcContributionState())', 'generation != npcTradeGeneration', 'npcTradeJournal.TryPublish(generation, candidate)', 'npcTradePersistedGeneration = npcTradeGeneration;', 'finally { npcTradeStorageTail.npcTradeHostCandidate = null; npcTradeStorageTail.npcTradeWriting = false; }')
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
Ordered ([JournalAudit11]::Member($hostPorts, 'NpcTradeMessagePort', 'Commit')) @('return owner.CommitNpcHostTransactions(next);')
$portMembers = foreach ($key in 'owner','NpcTradeMessagePort','Journal','Map') {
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
    internal static class NpcTradeMessageFlow { MAP_METHOD }
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NpcGunAction { public object action = new object(); }
        private sealed class NpcTradeAction : INpcTradeResumeIdentity { public NpcGunAction action = new NpcGunAction(); RESUME_IDENTITY }
        OWNER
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
            return checks;
        }
    }
}
'@
$owner = [regex]::Match($storage, 'private readonly NpcTradeJournalManager [^\r\n]+\s+private int npcTradeGeneration [^\r\n]+').Value
$identity = [regex]::Matches($admission, '(?m)^\s*(object INpcTradeResumeIdentity\.ResumeIdentity\s*\{[^\r\n]+\})[ \t]*$')
if ($identity.Count -ne 1) { throw 'live private resume identity getter' }
$fixture = $fixture.Replace('OWNER',$owner).Replace('RESUME_IDENTITY',$identity[0].Groups[1].Value)
$ledger = [IO.File]::ReadAllText((Join-Path $world 'NpcTradeLedger.cs'))
$fixture = $fixture.Replace('MAP_METHOD',$map).Replace('MAP_FORWARD',$mapForward).Replace('PORT_MEMBERS',($portMembers -join [Environment]::NewLine))
$unit = $binding[0].Value + [Environment]::NewLine + $ledger
foreach ($piece in @((Part 'JournalManager'),$policy,$fixture)) {
    $unit += [Environment]::NewLine + ($piece -replace '(?m)^using [^\r\n]+','')
}
Add-Type -TypeDefinition $unit -CompilerOptions '/langversion:5'
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS T3-P2-W1-11 real manager + ledger C#5: isolation, stale, duplicate, cancel, resume, map, snapshot, reset order; checks=$checks"
