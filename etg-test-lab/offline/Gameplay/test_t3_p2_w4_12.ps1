#requires -Version 7.0
# T3-P2-W4-12 / #2677. No game references, disk assemblies, or worktree outputs.
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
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

public static class AudioPostAudit2677
{
    const string Core = "AuthoredAudioPostScopeCore", Holder = "authoredAudioPostScope";
    static readonly string[] Fields = { "authoredAudioPostsInFlight", "authoredAudioSequence", "authoredAudioUplinkBinding" };
    static readonly string[] Producers = { "AuthoredAudioPublishGunEvent", "PostAuthoredAudio", "CaptureDragunThunder", "CaptureEnemyScriptAudio", "CaptureMeduziBankSwitch" };
    static readonly CSharpParseOptions Options = new CSharpParseOptions(LanguageVersion.CSharp5);

    static string Flat(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t => t.Text)); }
    static void Check(bool ok, string what) { if (!ok) throw new InvalidOperationException(what); }
    static bool Target(SyntaxToken t) { return t.IsKind(SyntaxKind.IdentifierToken) && Fields.Contains(t.ValueText); }

    // No caller needs even a raw read. Forbid every external reference (including writes,
    // ++/--, ref/out and aliases), and forbid passing the owner's own storage by reference.
    static string Violation(SyntaxNode root, ClassDeclarationSyntax core)
    {
        foreach (var t in root.DescendantTokens().Where(Target))
        {
            if (core == null || t.Parent.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault() != core
                || t.Parent.AncestorsAndSelf().OfType<ArgumentSyntax>().Any(a => a.RefKindKeyword.RawKind != 0)
                || t.Parent.AncestorsAndSelf().OfType<RefExpressionSyntax>().Any())
                return t.ValueText + " at " + t.GetLocation().GetLineSpan();
        }
        foreach (var d in root.DescendantTrivia().Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia)))
            if (SyntaxFactory.ParseTokens(d.ToString()).Any(Target))
                return "unaudited conditional reference at " + d.GetLocation().GetLineSpan();
        return null;
    }

    static InvocationExpressionSyntax Call(SyntaxNode n, string name)
    {
        return n.DescendantNodes().OfType<InvocationExpressionSyntax>().Single(c => c.Expression.GetLastToken().ValueText == name);
    }

    // Check real producers, not copies of their try/finally blocks in the runtime fixture.
    static void CheckProducer(MethodDeclarationSyntax m)
    {
        string name = m.Identifier.ValueText;
        bool site = name == "PostAuthoredAudio";
        var seq = m.DescendantNodes().OfType<VariableDeclaratorSyntax>().Single(v => v.Identifier.ValueText == "sequence");
        Check(Flat(seq.Initializer.Value) == (site ? "origin.plugin==null?0UL:plugin." : "") + Holder + ".NextSequence()", name + " pre-increment admission");
        if (name == "AuthoredAudioPublishGunEvent") return; // gun observation alone does not surround a native post
        var enter = Call(m, "BeginPost");
        var leave = Call(m, "EndPost");
        var cleanup = leave.Ancestors().OfType<FinallyClauseSyntax>().First();
        var block = (TryStatementSyntax)cleanup.Parent;
        string receiver = (site ? "origin.plugin." : "") + Holder;
        Check(Flat(enter) == receiver + ".BeginPost()" && Flat(leave) == receiver + ".EndPost()", name + " scope receiver");
        Check(seq.SpanStart < Call(m, "Reserve").SpanStart && Call(m, "Reserve").SpanStart < enter.SpanStart
            && enter.SpanStart < block.SpanStart && block.Block.Span.Contains(Call(m, "ObserveAuthoredAudio").Span)
            && cleanup.Block.Statements[0].Span.Contains(leave.Span) && leave.SpanStart < Call(cleanup, "Cancel").SpanStart,
            name + " reserve/enter/observe/finally-leave/cancel");
        if (site)
            Check(new[] { enter, leave }.All(c => Flat(c.Ancestors().OfType<IfStatementSyntax>().First().Condition) == "origin.plugin!=null"),
                "originless native posts cannot change the scope");
    }

    public static string Project(string src, out string report, out string transport)
    {
        var files = Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories);
        var names = new HashSet<string>(Producers);
        names.UnionWith(new[] { "ClearAuthoredAudioUplinkSend", "EnsureAuthoredAudioUplinkScope", "AuthoredAudioValidateGunTenures", "TryFlushAuthoredAudioPacket" });
        var methods = new Dictionary<string, MethodDeclarationSyntax>();
        var gates = new List<string>();
        StructDeclarationSyntax port = null;
        ClassDeclarationSyntax core = null;
        FieldDeclarationSyntax holder = null;
        foreach (string file in files)
        {
            var root = CSharpSyntaxTree.ParseText(File.ReadAllText(file), Options, file).GetRoot();
            var error = root.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
            if (error != null) throw new InvalidOperationException(error.ToString());
            var local = root.DescendantNodes().OfType<ClassDeclarationSyntax>().SingleOrDefault(c => c.Identifier.ValueText == Core);
            var portHere = root.DescendantNodes().OfType<StructDeclarationSyntax>().SingleOrDefault(s => s.Identifier.ValueText == "AuthoredAudioTransportPort");
            if (portHere != null) { Check(port == null, "one transport port"); port = portHere; }
            string bad = Violation(root, local);
            if (bad != null) throw new InvalidOperationException(bad);
            if (local != null)
            {
                Check(core == null && local.Parent is ClassDeclarationSyntax
                    && ((ClassDeclarationSyntax)local.Parent).Identifier.ValueText == "EtgMultiplayerPlugin"
                    && local.Modifiers.Any(SyntaxKind.PrivateKeyword) && local.Modifiers.Any(SyntaxKind.SealedKeyword), "one private instance core");
                core = local;
            }
            foreach (var f in root.DescendantNodes().OfType<FieldDeclarationSyntax>().Where(f => Flat(f.Declaration.Type) == Core))
            {
                Check(holder == null && Flat(f) == "privatereadonly" + Core + Holder + "=new" + Core + "();", "one readonly plugin owner");
                holder = f;
            }
            foreach (var m in root.DescendantNodes().OfType<MethodDeclarationSyntax>().Where(m => names.Contains(m.Identifier.ValueText)))
            {
                // A port forwards this call to the real plugin; inspect the implementation, not the forwarding method.
                if (m.Identifier.ValueText == "AuthoredAudioValidateGunTenures" && ((TypeDeclarationSyntax)m.Parent).Identifier.ValueText != "EtgMultiplayerPlugin") continue;
                string owner = ((TypeDeclarationSyntax)m.Parent).Identifier.ValueText;
                methods.Add((owner == "AuthoredAudioTransport" ? "transport:" : "") + m.Identifier.ValueText, m);
            }
            foreach (var a in root.DescendantNodes().OfType<MemberAccessExpressionSyntax>().Where(a =>
                a.Name.Identifier.ValueText == "HasPostsInFlight"
                && a.Ancestors().OfType<MethodDeclarationSyntax>().Any()
                && (a.Expression.GetLastToken().ValueText == Holder || Flat(a.Expression) == "port")))
                gates.Add((a.Parent.IsKind(SyntaxKind.LogicalNotExpression) ? "!" : "") + a.Ancestors().OfType<MethodDeclarationSyntax>().First().Identifier.ValueText);
        }
        Check(core != null && holder != null && holder.Parent == core.Parent, "missing core/holder on plugin");
        var expected = new[] { "AuthoredAudioGunPostPrefix", "AuthoredAudioGunSwitchPrefix", "!PostAuthoredAudio", "CopyAuthoredAudioObservations",
            "!TickAuthoredAudioHostDelivery", "TickAuthoredAudioEmitterLifecycle", "TickAuthoredAudioEmitterLifecycle", "!TickAuthoredAudioUplinkSend", "TickAuthoredAudioUplinkLifecycle" };
        Check(gates.OrderBy(s => s).SequenceEqual(expected.OrderBy(s => s)), "in-flight gates and polarity");
        foreach (string producer in Producers) CheckProducer(methods[producer]);
        var rebind = methods["AuthoredAudioValidateGunTenures"].DescendantNodes().OfType<IfStatementSyntax>()
            .Single(i => Flat(i.Condition) == "!authoredAudioPostScope.MatchesUplinkBinding(localOriginBinding)");
        Check(Flat(rebind.Statement) == "{ClearAuthoredAudioUplinkSend();authoredAudioPostScope.BindUplink(localOriginBinding);}", "capture clears old scope before rebinding");
        string[] badStatements = { "p.authoredAudioUplinkBinding = 9;", "++p.authoredAudioSequence;", "p.authoredAudioPostsInFlight--;",
            "Read(ref p.authoredAudioPostsInFlight);", "Read(out p.authoredAudioUplinkBinding);", "var sequence = p.authoredAudioSequence;" };
        foreach (string statement in badStatements)
        {
            var probe = CSharpSyntaxTree.ParseText("class Other { void M() { " + statement + " } }", Options).GetRoot();
            Check(!probe.ContainsDiagnostics && Violation(probe, null) != null, "negative missed: " + statement);
        }
        report = "src=" + files.Length + " fields=3 externalWrites=0 ref/out=0 mutableEscapes=0 producers=" + Producers.Length
            + " finallyPairs=4 depthGates=" + gates.Count + " negatives=" + badStatements.Length;
        string[] properties = { "HasPostsInFlight", "IsCurrent", "IsClient", "sessionStarted", "sessionEpoch", "myFloor",
            "wireSessionId", "localOriginBinding", "manualPeer", "authoredAudioTransportState", "authoredAudioUplinkSender",
            "authoredAudioUplinkTracked", "ProtocolRevision", "authoredAudioSackEnabled" };
        string[] forwarding = { "BindUplink", "ClearUplinkBinding", "MatchesUplinkBinding", "AuthoredAudioPluginLocalSlot", "TrySendWorldPacketToPeer" };
        var portMembers = port.Members.Where(n => n is ConstructorDeclarationSyntax || n is FieldDeclarationSyntax
            || (n is PropertyDeclarationSyntax && properties.Contains(((PropertyDeclarationSyntax)n).Identifier.ValueText))
            || (n is MethodDeclarationSyntax && forwarding.Contains(((MethodDeclarationSyntax)n).Identifier.ValueText)));
        transport = string.Join("\n", new[] { "ClearAuthoredAudioUplinkSend", "EnsureAuthoredAudioUplinkScope", "TryFlushAuthoredAudioPacket" }
            .Select(k => methods["transport:" + k].ToString()));
        return string.Join("\n", new SyntaxNode[] { core, holder, methods["ClearAuthoredAudioUplinkSend"], methods["EnsureAuthoredAudioUplinkScope"] }.Select(n => n.ToString()))
            + "\ninternal struct AuthoredAudioTransportPort {\n" + string.Join("\n", portMembers.Select(n => n.ToString())) + "\n}";
    }
}
'@
$report = ''
$transport = ''
$members = [AudioPostAudit2677]::Project($src, [ref]$report, [ref]$transport)
$fixture = @'
using System;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;

using TransportPort = EtgMultiplayer.EtgMultiplayerPlugin.AuthoredAudioTransportPort;

namespace EtgMultiplayer {
internal struct PeerHandle { }
internal enum SendResult { Sent, Failed, BufferConsumed }
internal sealed class Site7AudioTrace { }
internal class AuthoredAudioDeliverySender {
    internal Site7AudioTrace Site7;
    public AuthoredAudioDeliverySender(ulong stream, byte revision, bool sack) {}
    internal bool accepted;
    internal int completions;
    internal bool TryBeginSend(float now, out ulong sequence, out byte[] packet) { sequence = 1; packet = new byte[1]; return true; }
    internal void Sent(ulong sequence, float now, bool sent) { accepted = sent; completions++; }
}
internal class AuthoredAudioTransport { /* transport members */ }

public class EtgMultiplayerPlugin
{
    /* real members */

    // Transport dependencies only. Epoch/floor setters observe the real binding at either
    // side of the real scope write, so a reordered clear/rebind is visible even when its final values match.
    internal class AuthoredAudioTransportState
    {
        internal readonly AuthoredAudioTransport Transport = new AuthoredAudioTransport();
        internal readonly Site7AudioTrace site7 = new Site7AudioTrace();
        public bool authoredAudioUplinkScopeSet;
        public ulong authoredAudioNextStream;
        public Guid authoredAudioUplinkWire;
        public PeerHandle authoredAudioUplinkHost;
        public int authoredAudioUplinkSlot;
        public readonly Queue<object> authoredAudioUplinkLifecycle = new Queue<object>();
        uint epoch;
        int floor;
        public Action<string> OnWrite;
        public uint authoredAudioUplinkEpoch { get { return epoch; } set { OnWrite("epoch"); epoch = value; } }
        public int authoredAudioUplinkFloor { get { return floor; } set { OnWrite("floor"); floor = value; } }
    }
    internal class AuthoredAudioUplinkTracked {}
    SendResult sendResult = SendResult.Sent;
    bool throwOnSend;
    SendResult TrySendWorldPacketToPeer(byte[] packet, PeerHandle peer) {
        if (throwOnSend) throw new ApplicationException("transport");
        return sendResult;
    }
    AuthoredAudioDeliverySender authoredAudioUplinkSender;
    readonly AuthoredAudioTransportState authoredAudioTransportState = new AuthoredAudioTransportState();
    readonly Dictionary<object, AuthoredAudioUplinkTracked> authoredAudioUplinkTracked = new Dictionary<object, AuthoredAudioUplinkTracked>();
    static EtgMultiplayerPlugin Instance;
    static int AuthoredAudioPluginLocalSlot() { return 1; }
    bool IsClient = true, sessionStarted = true, authoredAudioSackEnabled = true;
    int myFloor = 3;
    PeerHandle manualPeer = new PeerHandle();
    uint sessionEpoch = 5, localOriginBinding = 17;
    Guid wireSessionId = Guid.NewGuid();
    const byte ProtocolRevision = 255;

    const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
    static int checks;
    static void Check(bool ok, string what) { if (!ok) throw new InvalidOperationException(what); checks++; }
    static FieldInfo Field(string name) { return typeof(AuthoredAudioPostScopeCore).GetField(name, All); }
    static int Depth(AuthoredAudioPostScopeCore c) { return (int)Field("authoredAudioPostsInFlight").GetValue(c); }
    static ulong Seq(AuthoredAudioPostScopeCore c) { return (ulong)Field("authoredAudioSequence").GetValue(c); }
    static uint Binding(AuthoredAudioPostScopeCore c) { return (uint)Field("authoredAudioUplinkBinding").GetValue(c); }
    static void Empty(AuthoredAudioPostScopeCore c)
    {
        Check(Depth(c) == 0 && !c.HasPostsInFlight && Seq(c) == 0 && Binding(c) == 0 && c.MatchesUplinkBinding(0), "initial depth/sequence/binding");
    }
    public static int Run()
    {
        var type = typeof(AuthoredAudioPostScopeCore);
        var fields = type.GetFields(All);
        Check(fields.Length == 3 && fields.All(f => f.IsPrivate && !f.IsStatic)
            && Field("authoredAudioPostsInFlight").FieldType == typeof(int) && Field("authoredAudioSequence").FieldType == typeof(ulong)
            && Field("authoredAudioUplinkBinding").FieldType == typeof(uint), "private per-instance primitives only");
        Type[] scalars = { typeof(bool), typeof(uint), typeof(ulong), typeof(void) };
        Check(type.GetProperties(All).All(p => !p.CanWrite) && type.GetMethods(All).All(m => !m.IsStatic
            && scalars.Contains(m.ReturnType) && m.GetParameters().All(p => scalars.Contains(p.ParameterType))), "no setter, mutable result or ref/out escape");

        var a = new EtgMultiplayerPlugin();
        var b = new EtgMultiplayerPlugin();
        var c = a.authoredAudioPostScope;
        var other = b.authoredAudioPostScope;
        Empty(c); Empty(other);
        Check(!object.ReferenceEquals(c, other), "distinct plugin instances");
        var writes = new List<string>();
        a.authoredAudioTransportState.OnWrite = delegate(string which) { writes.Add(which + ":" + Binding(c)); };
        Instance = a;
        Check(c.NextSequence() == 1, "first issued sequence is one");
        c.BeginPost();
        try
        {
            Check(c.HasPostsInFlight && Depth(c) == 1, "outer post");
            c.BeginPost();
            try
            {
                Check(Depth(c) == 2 && c.NextSequence() == 2, "nested post and sequence");
                throw new ApplicationException("native callback");
            }
            finally { c.EndPost(); }
        }
        catch (ApplicationException)
        {
            Check(c.HasPostsInFlight && Depth(c) == 1 && Seq(c) == 2, "nested exception unwinds only inner depth");
        }
        finally { c.EndPost(); }
        Check(!c.HasPostsInFlight && Depth(c) == 0, "outer post unwound");
        Empty(other);
        c.BeginPost();
        try
        {
            Check(a.EnsureAuthoredAudioUplinkScope() && c.MatchesUplinkBinding(17) && string.Join(",", writes) == "epoch:0,floor:17", "open binds current origin in order");
            var sender = a.authoredAudioUplinkSender;
            var port = new AuthoredAudioTransportPort(a);
            Check(port.HasPostsInFlight && !new AuthoredAudioTransportPort(b).HasPostsInFlight, "port reads its owner's depth");
            foreach (SendResult r in new[] { SendResult.Sent, SendResult.Failed, SendResult.BufferConsumed }) {
                a.sendResult = r;
                Check(a.authoredAudioTransportState.Transport.TryFlushAuthoredAudioPacket(port, sender, a.manualPeer, 1)
                    && sender.accepted == (r == SendResult.Sent), "flush reports only an accepted send");
            }
            a.throwOnSend = true;
            try { a.authoredAudioTransportState.Transport.TryFlushAuthoredAudioPacket(port, sender, a.manualPeer, 1); throw new Exception("missing send exception"); }
            catch (ApplicationException) { Check(sender.completions == 4 && !sender.accepted, "send exception finalizes as unsuccessful"); }
            a.throwOnSend = false;
            a.authoredAudioUplinkTracked.Add(1, new AuthoredAudioUplinkTracked()); a.authoredAudioTransportState.authoredAudioUplinkLifecycle.Enqueue(3);
            writes.Clear();
            Check(a.EnsureAuthoredAudioUplinkScope() && object.ReferenceEquals(sender, a.authoredAudioUplinkSender)
                && a.authoredAudioUplinkTracked.Count == 1 && string.Join(",", writes) == "epoch:17,floor:17", "stable origin preserves retries");
            writes.Clear(); a.localOriginBinding = 41;
            Check(a.EnsureAuthoredAudioUplinkScope() && c.MatchesUplinkBinding(41) && !c.MatchesUplinkBinding(17)
                && string.Join(",", writes) == "epoch:17,floor:0,epoch:0,floor:41", "retire old binding before rebind");
            Check(!object.ReferenceEquals(sender, a.authoredAudioUplinkSender) && a.authoredAudioUplinkTracked.Count == 0
                && a.authoredAudioTransportState.authoredAudioUplinkLifecycle.Count == 0, "new origin drops old retry state");
            Check(Depth(c) == 1 && c.NextSequence() == 3, "rebind leaves depth and event sequence alone");
            writes.Clear(); a.localOriginBinding = 0;
            Check(!a.EnsureAuthoredAudioUplinkScope() && c.MatchesUplinkBinding(0) && a.authoredAudioUplinkSender == null
                && !a.authoredAudioTransportState.authoredAudioUplinkScopeSet && string.Join(",", writes) == "epoch:41,floor:0", "invalid origin clears in original order");
            Check(Depth(c) == 1 && Seq(c) == 3 && c.NextSequence() == 4, "clear does not reset depth or sequence");
        }
        finally { c.EndPost(); }
        Empty(other);
        other.BindUplink(91); other.BeginPost();
        Check(other.NextSequence() == 1 && c.MatchesUplinkBinding(0) && !c.HasPostsInFlight && Seq(c) == 4, "isolation in both directions");
        // Test-only seed avoids iterating 2^64 times. The production core has no setter.
        Field("authoredAudioSequence").SetValue(c, ulong.MaxValue - 1);
        Check(c.NextSequence() == ulong.MaxValue && c.NextSequence() == 0 && c.NextSequence() == 0 && Seq(c) == ulong.MaxValue, "last value followed by sticky exhaustion");
        c.BindUplink(8); a.ClearAuthoredAudioUplinkSend();
        Check(c.MatchesUplinkBinding(0) && c.NextSequence() == 0 && Seq(c) == ulong.MaxValue, "uplink reset cannot revive exhausted sequence");
        Check(other.MatchesUplinkBinding(91) && Depth(other) == 1 && Seq(other) == 1, "other instance untouched by exhaustion/clear");
        other.EndPost();
        Check(!other.HasPostsInFlight && Depth(other) == 0, "other instance balanced");
        return checks;
    }
}
}
'@
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition ($fixture.Replace('/* real members */', $members).Replace('/* transport members */', $transport))
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS #2677 $report C#5_runtime_checks=$checks"
