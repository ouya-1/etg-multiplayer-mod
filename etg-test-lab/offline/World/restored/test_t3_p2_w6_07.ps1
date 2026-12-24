#requires -Version 7.0
# T3-P2-W6-07 / #2696. No disk compilation, game process or network transport.
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../../src'))
$refs = @([Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location, [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)
$refs += @(Get-ChildItem -LiteralPath (Join-Path $PSHOME 'ref') -Filter '*.dll' | ForEach-Object FullName)
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class CatalogAudit2696
{
    const string Core = "ProjectileCatalogAssemblyCore", Holder = "projectileCatalogAssembly";
    const string Fp = "descriptorCatalogFingerprint", Assembly = "catalogAssembly";
    static readonly CSharpParseOptions Options = new CSharpParseOptions(LanguageVersion.CSharp5);
    static void Need(bool ok, string message) { if (!ok) throw new Exception(message); }
    static string Flat(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t => t.Text)); }
    static bool Target(SyntaxToken t) { return t.IsKind(SyntaxKind.IdentifierToken) && (t.ValueText == Fp || t.ValueText == Assembly); }
    static SyntaxNode Read(string path) { return CSharpSyntaxTree.ParseText(File.ReadAllText(path), Options, path).GetRoot(); }
    static T One<T>(SyntaxNode root, string name) where T : TypeDeclarationSyntax
    { return root.DescendantNodes().OfType<T>().Single(x => x.Identifier.ValueText == name); }
    static MethodDeclarationSyntax Method(TypeDeclarationSyntax type, string name)
    { return type.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name); }
    static bool IsFacade(PropertyDeclarationSyntax p)
    {
        return p != null && p.Parent is ClassDeclarationSyntax && ((ClassDeclarationSyntax)p.Parent).Identifier.ValueText == "EtgMultiplayerPlugin"
            && Flat(p) == "privateuint" + Fp + "{get{return" + Holder + ".Fingerprint;}}";
    }

    // The assembly object and its private chunk map cannot be obtained outside the core.
    // Fingerprint reads through the scalar reflection facade are permitted, unlike lvalues.
    static bool Violation(SyntaxToken t, ClassDeclarationSyntax core)
    {
        var n = t.Parent;
        bool inside = core != null && core.Span.Contains(t.Span);
        var chain = n.AncestorsAndSelf();
        if (chain.OfType<ArgumentSyntax>().Any(a => a.RefKindKeyword.RawKind != 0 && a.Expression.Span.Contains(t.Span))
            || chain.OfType<RefExpressionSyntax>().Any() || chain.OfType<PrefixUnaryExpressionSyntax>().Any(p => p.IsKind(SyntaxKind.AddressOfExpression))) return true;
        if (inside) return false;
        if (t.ValueText == Assembly) return true;
        if (n is PropertyDeclarationSyntax) return !IsFacade((PropertyDeclarationSyntax)n);
        if (!(n is IdentifierNameSyntax)) return true;
        return chain.OfType<AssignmentExpressionSyntax>().Any(a => a.Left.Span.Contains(t.Span))
            || chain.OfType<PostfixUnaryExpressionSyntax>().Any(p => p.IsKind(SyntaxKind.PostIncrementExpression) || p.IsKind(SyntaxKind.PostDecrementExpression))
            || chain.OfType<PrefixUnaryExpressionSyntax>().Any(p => p.IsKind(SyntaxKind.PreIncrementExpression) || p.IsKind(SyntaxKind.PreDecrementExpression));
    }
    static bool HiddenTarget(SyntaxNode root)
    {
        return root.DescendantTrivia().Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia) || t.IsKind(SyntaxKind.SkippedTokensTrivia))
            .Any(t => SyntaxFactory.ParseTokens(t.ToString()).Any(Target));
    }

    public static string Project(string src, out string support, out string report)
    {
        string[] files = Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories);
        ClassDeclarationSyntax core = null;
        int facades = 0, scalarReads = 0, holders = 0;
        foreach (string path in files)
        {
            var root = Read(path);
            var here = root.DescendantNodes().OfType<ClassDeclarationSyntax>().SingleOrDefault(c => c.Identifier.ValueText == Core);
            if (here != null) { Need(core == null, "duplicate core"); core = here; }
            foreach (var h in root.DescendantNodes().OfType<FieldDeclarationSyntax>().Where(f => Flat(f.Declaration.Type) == Core))
            {
                Need(Flat(h) == "privatereadonly" + Core + Holder + "=new" + Core + "();" && ((ClassDeclarationSyntax)h.Parent).Identifier.ValueText == "EtgMultiplayerPlugin", "core not isolated per owner");
                holders++;
            }
            Need(!HiddenTarget(root), "unchecked conditional/skipped target: " + path);
            foreach (var t in root.DescendantTokens().Where(Target))
            {
                Need(!Violation(t, here), "external write/ref/out/assembly access: " + t.GetLocation().GetLineSpan());
                if (here == null || !here.Span.Contains(t.Span))
                {
                    if (t.Parent is PropertyDeclarationSyntax) facades++; else scalarReads++;
                }
            }
        }
        var ns = core == null ? null : core.Parent as NamespaceDeclarationSyntax;
        Need(ns != null && ns.Name.ToString() == "EtgMultiplayer" && ns.Members.Single() == core
            && core.Modifiers.ToString() == "internal sealed" && holders == 1 && facades == 1,
            "standalone internal sealed core / one holder / one legacy getter");
        var fields = core.Members.OfType<FieldDeclarationSyntax>().Select(Flat).OrderBy(x => x);
        Need(fields.SequenceEqual(new[] { "privateCatalogAssemblycatalogAssembly;", "privateuintdescriptorCatalogFingerprint;" }.OrderBy(x => x)), "core fields must be exactly the two private instance fields");
        var pending = core.Members.OfType<ClassDeclarationSyntax>().Single();
        Need(pending.Identifier.ValueText == "CatalogAssembly" && pending.Modifiers.Any(SyntaxKind.PrivateKeyword) && pending.Modifiers.Any(SyntaxKind.SealedKeyword), "private assembly type");
        foreach (var m in core.Members)
        {
            if (m is FieldDeclarationSyntax || m == pending || m is EnumDeclarationSyntax &&
                Flat(m) == "internalenumChunkResult{Pending,MissingPart,FingerprintMismatch,Installed}") continue;
            var p = m as PropertyDeclarationSyntax; var fn = m as MethodDeclarationSyntax;
            Need(p != null && Flat(p) == "internaluintFingerprint{get{return" + Fp + ";}}"
                || fn != null && (Flat(fn.ReturnType) == "void" || fn.Identifier.ValueText == "ReceiveChunk" && Flat(fn.ReturnType) == "ChunkResult")
                    && !fn.Modifiers.Any(SyntaxKind.StaticKeyword)
                    && fn.ParameterList.Parameters.All(a => !a.Modifiers.Any(SyntaxKind.RefKeyword) && !a.Modifiers.Any(SyntaxKind.OutKeyword)), "mutable/ref escape via core API: " + m);
        }
        var receive = Method(core, "ReceiveChunk");
        // A private type can still escape as object. Only key reads, private installs/clears,
        // indexing the chunk map, its Count and TryGetValue are legitimate uses of this owner.
        foreach (var id in core.DescendantNodes().OfType<IdentifierNameSyntax>().Where(x => x.Identifier.ValueText == Assembly))
        {
            var member = id.Parent as MemberAccessExpressionSyntax;
            var set = id.Parent as AssignmentExpressionSyntax;
            var eq = id.Parent as BinaryExpressionSyntax;
            bool ok = set != null && set.Left == id && (set.Right.IsKind(SyntaxKind.NullLiteralExpression) || set.Right is ObjectCreationExpressionSyntax)
                || eq != null && eq.IsKind(SyntaxKind.EqualsExpression) && eq.Right.IsKind(SyntaxKind.NullLiteralExpression);
            if (member != null && member.Expression == id)
            {
                if (member.Name.Identifier.ValueText != "chunks") ok = new[] {"floor","fingerprint","parts","totalEntries"}.Contains(member.Name.Identifier.ValueText);
                else
                {
                    var outer = member.Parent as MemberAccessExpressionSyntax;
                    var index = member.Parent as ElementAccessExpressionSyntax;
                    ok = outer != null && (outer.Name.Identifier.ValueText == "Count" || outer.Name.Identifier.ValueText == "TryGetValue" && outer.Parent is InvocationExpressionSyntax)
                        || index != null && index.Parent is AssignmentExpressionSyntax && ((AssignmentExpressionSyntax)index.Parent).Left == index;
                }
            }
            Need(ok, "assembly or chunk map escapes at " + id.GetLocation().GetLineSpan());
        }
        var last = receive.Body.Statements.Select(Flat).Reverse().Take(6).Reverse();
        Need(last.SequenceEqual(new[] {
            "if(assembled.Count!=totalEntries||ProjectileDescriptorCatalog.Fingerprint(assembled)!=fingerprint)returnChunkResult.FingerprintMismatch;",
            "installed.Clear();", "installed.AddRange(assembled);", "ProjectileDescriptorCatalog.Sort(installed);",
            Fp + "=fingerprint;", "returnChunkResult.Installed;" }), "verify -> install -> publish -> installed result order");
        Need(Flat(Method(core, "ReleaseAssembly").Body) == "{" + Assembly + "=null;}", "release only the pending assembly");
        Need(Flat(Method(core, "ResetFloor").Body) == "{" + Fp + "=0u;" + Assembly + "=null;}", "floor reset must zero fingerprint then release assembly");

        string[] negatives = { "p.descriptorCatalogFingerprint = 3;", "++p.descriptorCatalogFingerprint;", "p.descriptorCatalogFingerprint += 1;",
            "Take(ref p.descriptorCatalogFingerprint);", "Take(out p.descriptorCatalogFingerprint);", "p.catalogAssembly = null;", "object leak = p.catalogAssembly.chunks;" };
        foreach (string s in negatives)
        {
            var n = CSharpSyntaxTree.ParseText("class Outside { void M() {" + s + "} }", Options).GetRoot();
            Need(!n.ContainsDiagnostics && n.DescendantTokens().Where(Target).Any(t => Violation(t, null)), "missed negative: " + s);
        }
        var world = One<ClassDeclarationSyntax>(Read(Path.Combine(src,"World/EtgMultiplayerWorld.cs")), "EtgMultiplayerPlugin");
        var handle = Method(world, "HandleTemplateCatalogChunk").Body.Statements;
        var dispatch = (SwitchStatementSyntax)handle.Last();
        string tag = "case" + Core + ".ChunkResult.";
        Need(Flat(handle[handle.Count-2]) == "catalogChunksReceived++;" && Flat(dispatch.Expression) ==
            Holder + ".ReceiveChunk(floor,part,parts,totalEntries,fingerprint,entries,descriptorCatalog)",
            "count validated chunk then apply to the same installed catalog");
        Need(dispatch.Sections.Select(Flat).SequenceEqual(new[] {
            tag + "MissingPart:catalogRejects++;break;",
            tag + "FingerprintMismatch:catalogRejects++;" + Holder + ".ReleaseAssembly();RequestTemplateCatalog(\"fingerprint-mismatch\");break;",
            tag + "Installed:worldCache.catalogInstalls++;" + Holder + ".ReleaseAssembly();break;" }),
            "count -> release -> request order; pending and missing parts retain assembly");
        var projectiles = One<ClassDeclarationSyntax>(Read(Path.Combine(src,"Gameplay/Combat/EtgMultiplayerProjectiles.cs")), "EtgMultiplayerPlugin");
        var reset = Method(projectiles, "ClearProjectileState").Body.Statements;
        string[] ordering = { "descriptorCatalog.Clear();", "ClearCatalogSendCursors();", Holder + ".ResetFloor();" };
        var anchor = reset.Single(s => Flat(s) == ordering[0]);
        var slice = reset.Skip(reset.IndexOf(anchor)).Take(ordering.Length).ToArray();
        Need(slice.Select(Flat).SequenceEqual(ordering) && reset.Count(s => Flat(s) == ordering[2]) == 1, "projectile reset order / unique command");
        string[] keepFields = { "descriptorCatalog", Holder, "catalogRejects", "worldCache", "catalogSendCursor",
            "catalogSendDeferred", "catalogStreamsCompleted", "catalogChunksSent" };
        string[] keepMethods = { "PublishDescriptorCatalog","CatalogIdFor","ClearCatalogSendCursors","BuildCatalogChunk","HandleTemplateCatalogChunk","RequestTemplateCatalog","TickCatalogRequests",
            "ServiceCatalogBroadcast", "HandleTemplateCatalogRequest", "RetireCatalogTransfer" };
        List<string> members = new List<string> { One<ClassDeclarationSyntax>(world,"WorldCacheState").ToString(),
            world.Members.OfType<PropertyDeclarationSyntax>().Single(IsFacade).ToString() };
        members.AddRange(world.Members.OfType<FieldDeclarationSyntax>().Where(f => f.Declaration.Variables.Any(v => keepFields.Contains(v.Identifier.ValueText))).Select(f => f.ToString()));
        members.AddRange(keepMethods.Select(s => Method(world,s).ToString().Replace(
            "(System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency)", "nowMs")));
        // Execute the original contiguous reset statements. Test-only observations *between*
        // them expose the ordering without substituting any operation, list, cursor or core.
        members.Add("void RunResetSlice(Action<int> observe) {\n" + string.Join("\n",slice.Select((s,i) => s.ToString() + " observe(" + (i+1) + ");")) + "\n}");
        var desc = Read(Path.Combine(src,"Gameplay/Combat/EtgMultiplayerProjectileDescriptor.cs"));
        var wire = One<ClassDeclarationSyntax>(Read(Path.Combine(src,"Networking/EtgMultiplayerProtocol.cs")), "WireProtocol");
        var transport = Read(Path.Combine(src,"Networking/EtgMultiplayerTransport.cs"));
        support = string.Join("\n", new SyntaxNode[] { core, One<StructDeclarationSyntax>(desc,"ProjectileResourceKey"), One<StructDeclarationSyntax>(desc,"ProjectileDescriptorWire2"), One<ClassDeclarationSyntax>(desc,"ProjectileDescriptorCatalog"),
            One<ClassDeclarationSyntax>(Read(Path.Combine(src,"Runtime/EtgMultiplayerWorkScheduler.cs")), "FrameWorkGovernor"),
            One<StructDeclarationSyntax>(transport,"PeerHandle"), transport.DescendantNodes().OfType<EnumDeclarationSyntax>().Single(item => item.Identifier.ValueText == "SendResult") }.Select(n => n.ToString()))
            + "\nstatic class WireProtocol {\n" + string.Join("\n",wire.Members.OfType<FieldDeclarationSyntax>()
                .Where(f => f.Declaration.Variables.Any(v => v.Identifier.ValueText == "Revision" || v.Identifier.ValueText == "Magic" || v.Identifier.ValueText == "CompatibilityRevision" || v.Identifier.ValueText == "MaxPeers")).Select(f => f.ToString())) + "\n}";
        report = "src=" + files.Length + " privateFields=2 holder=1 externalWrites=0 ref/out=0 mutableEscapes=0 readonlyFacades=" + facades + " scalarReads=" + scalarReads + " negativeControls=" + negatives.Length;
        return string.Join("\n", members);
    }
}
'@
$support = $report = ''
$members = [CatalogAudit2696]::Project($src, [ref]$support, [ref]$report)
$fixture = @'
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
namespace CatalogProjection2696
{
    /* catalog and wire */
    public class EtgMultiplayerPlugin
    {
        /* product members */
        class Peer { public int assignedSlot; public PeerHandle handle; }
        const int MaxPeers = WireProtocol.MaxPeers;
        readonly FrameWorkGovernor workGovernor = new FrameWorkGovernor();
        readonly System.Diagnostics.Stopwatch profileClock = new System.Diagnostics.Stopwatch();
        double nowMs = 1000;
        static double ProfileSeconds(long ticks) { return 0; }
        readonly List<string> attempts = new List<string>();
        SendResult response;
        const byte ProtocolRevision = WireProtocol.Revision;
        const uint Magic = WireProtocol.Magic;
        int myFloor = 7, hostFloorCounter = 7;
        bool hosting;
        PeerHandle manualPeer;
        int broadcasts;
        byte[] lastRequest;
        static int checks;
        static void Check(bool ok, string message) { if (!ok) throw new Exception(message); checks++; }
        object Pending() { return typeof(ProjectileCatalogAssemblyCore).GetField("catalogAssembly", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(projectileCatalogAssembly); }
        static ProjectileDescriptorWire2 Row(string guid, ushort template)
        { return new ProjectileDescriptorWire2 { guid = guid, template = template }; }
        static uint Finger(params ProjectileDescriptorWire2[] rows) { return ProjectileDescriptorCatalog.Fingerprint(rows); }
        static byte[] Chunk(int floor, int part, int parts, int count, uint fp, params ProjectileDescriptorWire2[] rows)
        { return ProjectileDescriptorCatalog.BuildCatalogChunk(Magic, ProtocolRevision, (ushort)floor, part, parts, count, fp, rows, 0, rows.Length); }
        bool BroadcastWorldPacket(byte[] packet)
        {
            Check(worldCache.catalogBroadcastPending && worldCache.catalogBroadcastCursor == packet[8] * ProjectileDescriptorCatalog.MaxEntriesPerChunk && catalogSendCursor.Count == 0, "publish before broadcast");
            Check(descriptorCatalogFingerprint == ProjectileDescriptorCatalog.Fingerprint(descriptorCatalog), "broadcast sees published fingerprint");
            broadcasts++;
            return true;
        }
        SendResult TrySendWorldPacketToPeer(byte[] packet, PeerHandle target)
        {
            Check(BitConverter.ToUInt32(packet,12) == descriptorCatalogFingerprint, "reply uses current catalog");
            attempts.Add(target.id + ":" + packet[8]);
            return response;
        }
        void CatalogWaiting(bool changeFloor)
        {
            const int bulk = FrameWorkGovernor.WorkClassBulk, baseline = FrameWorkGovernor.WorkClassBaseline;
            var first = new Peer { assignedSlot = MaxPeers, handle = new PeerHandle { id = 41 } };
            var second = new Peer { assignedSlot = 1, handle = new PeerHandle { id = 52 } };
            for (int index = 0; index <= ProjectileDescriptorCatalog.MaxEntriesPerChunk; index++)
                CatalogIdFor("resource", (ushort)index, 0, 0, 0);
            hosting = true;
            byte[] request = ProjectileDescriptorCatalog.BuildCatalogRequest(Magic, ProtocolRevision, 7, 0);
            workGovernor.BeginFrame(nowMs);
            workGovernor.NoteStreamWaiting(baseline,first.assignedSlot,nowMs);
            response = SendResult.WouldBlock;
            HandleTemplateCatalogRequest(request,first);
            workGovernor.EndFrame(nowMs + 1,1);
            nowMs += 100;
            workGovernor.BeginFrame(nowMs);
            response = SendResult.BufferConsumed;
            HandleTemplateCatalogRequest(request,second);
            Check(attempts.SequenceEqual(new[]{"41:0","52:0"}) && workGovernor.StreamDeferred(bulk,1) == 1,
                "live older request takes priority after the new request's first part");
            workGovernor.EndFrame(nowMs + 1,1);
            nowMs += 10;
            if (changeFloor) RunResetSlice(delegate(int stage) {});
            else CatalogIdFor("new",0,0,0,0);
            Check(workGovernor.StreamWaitMs(baseline,first.assignedSlot,nowMs) == 110, "Goop wait survives catalog retirement");
            Check(catalogSendCursor.Count == 0 && workGovernor.StreamWaitMs(bulk,first.assignedSlot,nowMs) == 0
                && workGovernor.StreamWaitMs(bulk,second.assignedSlot,nowMs) == 0,
                changeFloor ? "floor reset retires old waits" : "new catalog retires old waits");
            if (changeFloor) return;
            Check(broadcasts == 0, "broadcast cannot spend outside an open frame");
            workGovernor.BeginFrame(nowMs);
            attempts.Clear();
            HandleTemplateCatalogRequest(request,second);
            Check(attempts.SequenceEqual(new[]{"52:0","52:1"}) && catalogStreamsCompleted == 1, "next request restarts and finishes without stale priority");
            ServiceCatalogBroadcast();
            Check(broadcasts == 2, "deferred broadcast resumes with both parts");
            workGovernor.EndFrame(nowMs + 1,1);
            nowMs += 10;
            response = SendResult.Sent;
            attempts.Clear();
            HandleTemplateCatalogRequest(request,first);
            Check(attempts.SequenceEqual(new[]{"41:0"}), "first part bypasses reservation, second waits");
            workGovernor.BeginFrame(nowMs);
            response = SendResult.WouldBlock;
            HandleTemplateCatalogRequest(request,first);
            response = SendResult.Sent;
            HandleTemplateCatalogRequest(request,first);
            Check(attempts.SequenceEqual(new[]{"41:0","41:1","41:1"}) && catalogStreamsCompleted == 2, "blocked part retries without restarting");
        }
        // A memory sink, not a peer. The real RequestTemplateCatalog still serializes the request.
        void SendWorldPacket(byte[] request, PeerHandle unused)
        {
            Check(Pending() == null, "retry observed uncleared assembly");
            ushort floor; uint fp; ProjectileDescriptorCatalog.CatalogError error;
            Check(request.Length == 14 && request[4] == 0x16 && request[5] == ProtocolRevision && ProjectileDescriptorCatalog.ValidateCatalogRequest(request, ProtocolRevision, out floor, out fp, out error)
                && floor == myFloor && fp == descriptorCatalogFingerprint, "retry must request using previous installed catalog");
            lastRequest = request;
        }
        static void TestKey(int dimension)
        {
            var p = new EtgMultiplayerPlugin(); var a = Row("a",1); var b = Row("b",2); uint fp = Finger(a,b);
            int oldParts = dimension == 2 ? 3 : 2, oldTotal = dimension == 3 ? 3 : 2;
            uint oldFp = dimension == 1 ? Finger(b) : fp;
            p.HandleTemplateCatalogChunk(Chunk(7,0,oldParts,oldTotal,oldFp,a)); object old = p.Pending();
            if (dimension == 0) p.myFloor++;
            p.HandleTemplateCatalogChunk(Chunk(p.myFloor,1,2,2,fp,b));
            Check(old != null && p.Pending() != null && !ReferenceEquals(old,p.Pending()), "new key must replace assembly: " + dimension);
            Check(p.descriptorCatalog.Count == 0 && p.descriptorCatalogFingerprint == 0u && p.worldCache.catalogInstalls == 0, "cannot combine old keys: " + dimension);
            p.HandleTemplateCatalogChunk(Chunk(p.myFloor,0,2,2,fp,a));
            Check(p.Pending() == null && p.descriptorCatalogFingerprint == fp && p.worldCache.catalogInstalls == 1 && p.catalogRejects == 0, "new key completes: " + dimension);
        }
        public static int Run()
        {
            new EtgMultiplayerPlugin().CatalogWaiting(false);
            new EtgMultiplayerPlugin().CatalogWaiting(true);
            Check(WireProtocol.Revision == 255 && WireProtocol.CompatibilityRevision == 414, "unchanged catalog wire revision");
            Check(typeof(ProjectileCatalogAssemblyCore).DeclaringType == null && typeof(ProjectileCatalogAssemblyCore).IsSealed &&
                typeof(ProjectileCatalogAssemblyCore).IsNotPublic, "projected namespace-level internal sealed core");
            var a = new EtgMultiplayerPlugin(); var b = new EtgMultiplayerPlugin();
            var low = Row("amber",1); var high = Row("violet",8); var spare = Row("green",3);
            uint pair = Finger(high,low), prior = Finger(spare);
            Check(a.descriptorCatalogFingerprint == 0u && a.Pending() == null && b.descriptorCatalogFingerprint == 0u && b.Pending() == null && !ReferenceEquals(a.projectileCatalogAssembly,b.projectileCatalogAssembly), "per-instance defaults");
            PropertyInfo view = typeof(EtgMultiplayerPlugin).GetProperty("descriptorCatalogFingerprint", BindingFlags.Instance | BindingFlags.NonPublic);
            Check(view != null && view.CanRead && !view.CanWrite && (uint)view.GetValue(a,null) == 0u, "four-player getter compatibility");
            a.CatalogIdFor(spare.guid,spare.template,0,0,0);
            Check(a.descriptorCatalogFingerprint == prior && a.broadcasts == 0, "host-local publish precedes hosting guard");
            a.hosting = true; a.catalogSendCursor[new PeerHandle()] = 5;
            a.workGovernor.BeginFrame(a.nowMs);
            a.CatalogIdFor(low.guid,low.template,0,0,0); a.CatalogIdFor(low.guid,low.template,0,0,0);
            uint hostFp = Finger(low,spare);
            Check(a.broadcasts == 1 && a.descriptorCatalogFingerprint == hostFp && a.descriptorCatalog.Count == 2, "host sorted growth and duplicate");
            byte[] built = a.BuildCatalogChunk(0,2);
            Check(built.Length == 16 + 2*6 + low.guid.Length + spare.guid.Length && built[4] == 0x17 && built[5] == ProtocolRevision && BitConverter.ToUInt32(built,12) == hostFp, "host emits published table");
            b.HandleTemplateCatalogChunk(built);
            Check(b.descriptorCatalogFingerprint == hostFp && b.descriptorCatalog[1].guid == spare.guid && b.worldCache.catalogInstalls == 1, "host-to-receiver in memory");

            b.HandleTemplateCatalogChunk(Chunk(7,1,2,2,pair,spare)); object current = b.Pending();
            byte[] samePart = Chunk(7,1,2,2,pair,low);
            b.HandleTemplateCatalogChunk(samePart); Array.Clear(samePart,0,samePart.Length);
            Check(current != null && ReferenceEquals(current,b.Pending()) && b.descriptorCatalogFingerprint == hostFp && b.catalogChunksReceived == 3, "duplicate replaces, does not complete; bytes not retained");
            b.HandleTemplateCatalogChunk(null);
            b.HandleTemplateCatalogChunk(Chunk(6,0,2,2,pair,high));
            Check(b.catalogRejects == 2 && b.catalogChunksReceived == 3 && ReferenceEquals(current,b.Pending()) && b.lastRequest == null, "decode/floor rejection leaves valid progress untouched");
            b.HandleTemplateCatalogChunk(Chunk(7,0,2,2,pair,high));
            Check(b.descriptorCatalogFingerprint == pair && b.Pending() == null && b.worldCache.catalogInstalls == 2 && b.descriptorCatalog.Select(x => x.guid).SequenceEqual(new[]{low.guid,high.guid}), "ordered complete installation, canonical ids, release");
            Check(a.descriptorCatalogFingerprint == hostFp && a.Pending() == null, "client must not alter other instance");
            for (int k=0; k<4; k++) TestKey(k);

            b.HandleTemplateCatalogChunk(Chunk(7,0,1,2,Finger(low),low)); // Complete, wrong number of rows.
            Check(b.Pending() == null && b.catalogRejects == 3 && b.worldCache.catalogRequestsSent == 1 && b.worldCache.catalogRequestReason == "fingerprint-mismatch" && b.worldCache.catalogRequestTimer == 0.25f, "count mismatch drops state and re-requests");
            byte[] sent = b.lastRequest;
            b.HandleTemplateCatalogChunk(Chunk(7,0,1,1,prior,low)); // Correct count, fingerprint of another table.
            Check(b.Pending() == null && b.catalogRejects == 4 && b.worldCache.catalogRequestsSent == 1 && ReferenceEquals(sent,b.lastRequest), "fingerprint mismatch still clears during throttle");
            b.TickCatalogRequests(0.26f); b.HandleTemplateCatalogChunk(Chunk(7,0,1,1,prior,low));
            Check(b.catalogRejects == 5 && b.worldCache.catalogRequestsSent == 2 && !ReferenceEquals(sent,b.lastRequest), "retry resumes after throttle");
            Check(b.descriptorCatalogFingerprint == pair && b.worldCache.catalogInstalls == 2 && b.descriptorCatalog.Select(x=>x.guid).SequenceEqual(new[]{low.guid, high.guid}), "failed catalog cannot displace installed one");

            a.HandleTemplateCatalogChunk(Chunk(7,0,2,2,pair,high)); object aPart = a.Pending();
            b.HandleTemplateCatalogChunk(Chunk(7,1,2,2,pair,low)); object bPart = b.Pending();
            a.catalogSendCursor[new PeerHandle()] = 4;
            int phases = 0;
            a.RunResetSlice(delegate(int stage) {
                Check(stage == ++phases && a.descriptorCatalog.Count == 0, "catalog must clear first");
                Check(a.catalogSendCursor.Count == (stage == 1 ? 1 : 0), "cursor must clear second");
                Check(stage < 3 ? a.descriptorCatalogFingerprint == hostFp && ReferenceEquals(a.Pending(),aPart) :
                    a.descriptorCatalogFingerprint == 0u && a.Pending() == null, "publication and pending reset must be last");
            });
            Check(phases == 3 && aPart != null && bPart != null && !ReferenceEquals(aPart,bPart) && ReferenceEquals(bPart,b.Pending()) && b.descriptorCatalogFingerprint == pair, "two-instance isolation during floor reset");
            a.HandleTemplateCatalogChunk(Chunk(7,1,2,2,pair,low));
            Check(a.worldCache.catalogInstalls == 0 && a.descriptorCatalogFingerprint == 0u, "reset does not reuse a stale fragment");
            b.HandleTemplateCatalogChunk(Chunk(7,0,2,2,pair,high));
            Check(b.worldCache.catalogInstalls == 3 && b.Pending() == null && a.Pending() != null, "other receiver still completes");
            uint empty = Finger(); b.HandleTemplateCatalogChunk(Chunk(7,0,1,0,empty));
            Check(b.descriptorCatalog.Count == 0 && b.descriptorCatalogFingerprint == empty && b.worldCache.catalogInstalls == 4 && b.Pending() == null, "valid empty table distinct from reset");
            return checks;
        }
    }
}
'@
$code = $fixture.Replace('/* catalog and wire */', $support).Replace('/* product members */', $members)
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
$count = [CatalogProjection2696.EtgMultiplayerPlugin]::Run()
Write-Output "PASS T3-P2-W6-07 $report runtimeChecks=$count resetStages=3 keyDimensions=4 CSharp5=in-memory"
