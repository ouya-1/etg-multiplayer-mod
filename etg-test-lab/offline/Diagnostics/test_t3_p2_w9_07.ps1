#requires -Version 7.0
# Offline: parse all production files; compile actual core and caller excerpts in memory under C# 5.
$ErrorActionPreference = 'Stop'
$refs = @((Get-ChildItem (Join-Path $PSHOME 'ref') -File -Filter '*.dll').FullName)
$refs += [Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location
$refs += [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class W907Audit
{
    const string Field = "authoredAudioDeliveryNeedsBaseline", Core = "AuthoredAudioBaselineDebtCore";
    const string Slot = "authoredAudioBaselineDebt";
    static readonly CSharpParseOptions C5 = new CSharpParseOptions(LanguageVersion.CSharp5);
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); }
    static string Tokens(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t => t.Text)); }
    static bool Target(SyntaxToken t) { return t.IsKind(SyntaxKind.IdentifierToken) && t.ValueText == Field; }
    // This field has no product readers outside the core; rejecting all outside references also rejects writes and ref/out.
    static int Leaks(SyntaxNode root, ClassDeclarationSyntax core) {
        int bad = 0;
        foreach (var t in root.DescendantTokens().Where(Target)) {
            var chain = t.Parent.AncestorsAndSelf();
            if (core == null || chain.OfType<TypeDeclarationSyntax>().FirstOrDefault() != core ||
                chain.Any(n => n is RefExpressionSyntax || n.IsKind(SyntaxKind.AddressOfExpression) ||
                    (n is ArgumentSyntax && ((ArgumentSyntax)n).RefKindKeyword.RawKind != 0))) ++bad;
        }
        return bad + root.DescendantTrivia().Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia))
            .Sum(tr => SyntaxFactory.ParseTokens(tr.ToString()).Count(Target));
    }
    static MethodDeclarationSyntax Method(SyntaxNode n, string name) {
        return n.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(x => x.Identifier.ValueText == name);
    }
    static string SourceObservation(SyntaxNode file, string method, string origin) {
        return Method(file,method).DescendantNodes().OfType<ExpressionStatementSyntax>()
            .Single(s => Tokens(s) == "port."+Slot+".ObserveSource("+origin+");").ToString().Replace("port.","").Replace("JournalNeedsBaseline","authoredAudioJournal.NeedsBaseline");
    }
    static int Requires(SyntaxNode file, string method, string expected) {
        return Method(file,method).DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Count(i => Tokens(i) == expected);
    }
    public static string Project(string src, string fixture) {
        SyntaxNode transport = null, playback = null, plugin = null, capture = null;
        ClassDeclarationSyntax core = null;
        int files = 0;
        string tr = Path.GetFullPath(Path.Combine(src,"Networking/EtgMultiplayerAuthoredAudioTransport.cs"));
        string pl = Path.GetFullPath(Path.Combine(src,"Presentation/EtgMultiplayerAuthoredAudioPlayback.cs"));
        foreach (var path in Directory.EnumerateFiles(src,"*.cs",SearchOption.AllDirectories)) {
            ++files;
            var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(path),C5,path);
            var root = tree.GetRoot();
            ClassDeclarationSyntax owner = null;
            if (path == tr) transport = root;
            if (Path.GetFileName(path)=="EtgMultiplayerAuthoredAudioCapture.cs") capture=root;
            if (Path.GetFileName(path)=="EtgMultiplayerAuthoredAudioPlayerImpactCapture.cs") {
                plugin=root;
                core = owner = root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == Core);
            }
            if (path == pl) playback = root;
            if (path == tr || path == pl || root == plugin || root == capture) Check(!tree.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error),path+": syntax");
            Check(Leaks(root,owner) == 0,"field escape: "+path);
        }
        Check(core != null && playback != null,"missing source");
        var port = plugin.DescendantNodes().OfType<TypeDeclarationSyntax>().Single(t=>t.Identifier.ValueText=="AuthoredAudioTransportPort");
        var debt=port.Members.OfType<PropertyDeclarationSyntax>().Single(p=>p.Identifier.ValueText==Slot);
        Check(Tokens(debt)=="internal"+Core+Slot+"{get{returnPlugin."+Slot+";}}","debt bridge");
        var journal=port.Members.OfType<PropertyDeclarationSyntax>().Single(p=>p.Identifier.ValueText=="JournalNeedsBaseline");
        Check(Tokens(journal)=="internalboolJournalNeedsBaseline{get{returnPlugin.authoredAudioJournal.NeedsBaseline;}}","journal bridge");
        var baseline=Method(capture,"Baseline");
        Check(Tokens(baseline)=="voidEtgMultiplayer.AuthoredAudioPlaybackRuntime.IHost.Baseline(){"+Slot+".RequireBaseline();}","playback bridge");
        var slot = plugin.DescendantNodes().OfType<FieldDeclarationSyntax>().Single(d =>
            d.Declaration.Variables.Any(v => v.Identifier.ValueText == Slot));
        Check(Tokens(slot) == "privatereadonly"+Core+Slot+"=new"+Core+"();","debt must be per plugin");
        Check(Tokens(core.Members.OfType<FieldDeclarationSyntax>().Single()) == "privatebool"+Field+";","private instance bool");
        var getter = core.Members.OfType<PropertyDeclarationSyntax>().Single();
        Check(getter.Type.ToString() == "bool" && getter.AccessorList.Accessors.Count == 1 &&
            getter.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration),"no mutable return or setter");
        Check(core.Members.All(m => m is FieldDeclarationSyntax || m == getter ||
            (m is MethodDeclarationSyntax && ((MethodDeclarationSyntax)m).ReturnType.ToString() == "void" &&
             ((MethodDeclarationSyntax)m).ParameterList.Parameters.All(p => p.Modifiers.Count == 0 && p.Type.ToString() == "bool"))),"unexpected escape in API");
        string hostile = "class X{void M(){x."+Field+"=false; F(ref x."+Field+"); G(out x."+Field+");}}";
        Check(Leaks(CSharpSyntaxTree.ParseText(hostile,C5).GetRoot(),null) == 3,"write/ref/out negative controls");
        // Each count is a fault/reset branch in the original source, not a test-only setter.
        string[] tnames = {"ClearAuthoredAudioTransport","EnsureAuthoredAudioDeliveryScope","TickAuthoredAudioHostDelivery",
            "TickAuthoredAudioEmitterLifecycle","TickAuthoredAudioUplinkSend","TrackAuthoredAudioUplinkObservation",
            "TickAuthoredAudioUplinkLifecycle","HandleAuthoredAudioUplink","RetireAuthoredAudioUplink",
            "TickAuthoredAudioUplinkEndpoint","TryRelayAuthoredAudioFrame"};
        // W1 also marks a stalled-stream rollover and a refused relay destination.
        int[] tcounts = {1,1,7,4,3,1,3,1,1,3,2};
        for (int i=0;i<tnames.Length;i++) Check(Requires(transport,tnames[i],"port."+Slot+".RequireBaseline()")==tcounts[i],tnames[i]);
        string[] pnames = {"DrainAuthoredAudioPlaybackCleanup","ApplyAuthoredAudioPlaybackFrame","TickAuthoredAudioPlayback",
            "DrainAuthoredAudioUplinkLaneCleanup","ApplyAuthoredAudioUplinkHead"};
        int[] pcounts = {1,2,1,1,3};
        for (int i=0;i<pnames.Length;i++) Check(Requires(playback,pnames[i],"host.Baseline()")==pcounts[i],pnames[i]);
        var reset = Method(transport,tnames[0]);
        string[] tail = {"authoredAudioInbox.Clear();","authoredAudioTransportState.authoredAudioDeliveryScopeSet=false;",
            "authoredAudioDeliveryLease=newobject();","authoredAudioDeliveryCaptureLease=null;",Slot+".RequireBaseline();","ClearAuthoredAudioPlayback();"};
        var actual = reset.Body.Statements.Select(s=>Tokens(s).Replace("port.","")).Reverse().Take(tail.Length).Reverse().ToArray();
        Check(actual.SequenceEqual(tail),"debt must follow lease rotation, then precede playback clear");
        var error = Method(playback,pnames[0]).DescendantNodes().OfType<CatchClauseSyntax>().Single();
        Console.WriteLine("Roslyn src={0}; external reads/writes=0; ref/out=0; mutable escapes=0; negative write/ref/out=3/3; transport marks=27, playback marks=8, source ORs=3",files);
        return fixture.Replace("/*CORE*/",core.ToString()+"\n"+slot)
            .Replace("/*RESET*/",reset.ToString().Replace("(TransportPort port)","()").Replace("port.","").Replace("(port)","()"))
            .Replace("/*SEND*/",Method(transport,"TryFlushAuthoredAudioPacket").ToString().Replace("TransportPort port, ","").Replace("internal bool ","private bool ").Replace("port.",""))
            .Replace("/*CATCH*/",error.ToString().Replace("host.Baseline();",baseline.Body.Statements.Single().ToString()))
            .Replace("/*JOURNAL*/",SourceObservation(transport,"TickAuthoredAudioHostDelivery","port.JournalNeedsBaseline"))
            .Replace("/*INBOX*/",SourceObservation(transport,"HandleAuthoredAudioDelivery","port.authoredAudioInbox.NeedsBaseline"))
            .Replace("/*UPLINK*/",SourceObservation(transport,"HandleAuthoredAudioUplink","endpoint.inbox.NeedsBaseline"));
    }
}
'@
$fixture = @'
using System;
using System.Collections.Generic;
using System.Linq;
using PeerHandle = System.Int32;
public class W907Fixture
{
    /*CORE*/
    class Bin {
        internal Action Cleared;
        internal bool NeedsBaseline;
        internal void Clear() { Cleared(); }
    }
    class Endpoint { internal readonly Bin inbox = new Bin(); }
    class State { internal float authoredAudioLeasePruneAt = 1; internal bool authoredAudioDeliveryScopeSet = true; }
    class AuthoredAudioDeliverySender {
        internal bool settled;
        internal bool TryBeginSend(float now,out ulong seq,out byte[] packet) { seq=7; packet=new byte[1]; return true; }
        internal void Sent(ulong seq,float now,bool sent) { settled=(seq==7 && sent); }
    }
    enum SendResult { Sent }
    SendResult TrySendWorldPacketToPeer(byte[] packet, PeerHandle target) { return SendResult.Sent; }
    readonly List<string> trace = new List<string>();
    readonly Bin authoredAudioPeers, authoredAudioOwnerIds, authoredAudioEmitterIds, authoredAudioGunOwnerIds, authoredAudioGunEmitterIds, authoredAudioInbox;
    readonly Bin authoredAudioJournal = new Bin();
    readonly Endpoint endpoint = new Endpoint();
    readonly State authoredAudioTransportState = new State();
    readonly object oldLease = new object();
    object authoredAudioDeliveryLease, authoredAudioDeliveryCaptureLease = new object();
    int authoredAudioPlaybackFailures;
    bool Debt { get { return authoredAudioBaselineDebt.NeedsBaseline; } }
    Bin Watched(string tag) { return new Bin { Cleared = delegate { Track(tag); } }; }
    void Track(string tag) {
        trace.Add(tag+":"+(Debt?1:0)+":"+(Object.ReferenceEquals(oldLease,authoredAudioDeliveryLease)?0:1)+":"+
            (authoredAudioDeliveryCaptureLease==null?0:1)+":"+(authoredAudioTransportState.authoredAudioDeliveryScopeSet?1:0));
    }
    W907Fixture() {
        authoredAudioDeliveryLease=oldLease;
        authoredAudioPeers=Watched("peers"); authoredAudioOwnerIds=Watched("owners"); authoredAudioEmitterIds=Watched("emitters");
        authoredAudioGunOwnerIds=Watched("gunOwners"); authoredAudioGunEmitterIds=Watched("gunEmitters"); authoredAudioInbox=Watched("inbox");
    }
    void ClearAuthoredAudioUplinks() { Track("uplinks"); }
    void ClearAuthoredAudioUplinkSend() { Track("uplinkSend"); }
    void ClearAuthoredAudioPlayback() { Track("playback"); }
    /*RESET*/
    /*SEND*/
    void PlaybackFault() { try { throw new InvalidOperationException(); } /*CATCH*/ }
    void Journal(bool need) { authoredAudioJournal.NeedsBaseline=need; /*JOURNAL*/ }
    void Inbox(bool need) { authoredAudioInbox.NeedsBaseline=need; /*INBOX*/ }
    void Uplink(bool need) { endpoint.inbox.NeedsBaseline=need; /*UPLINK*/ }
    static int n;
    static void Check(bool ok,string label) { if (!ok) throw new Exception(label); n++; }
    public static string Run() {
        var a=new W907Fixture(); var b=new W907Fixture();
        Check(!a.Debt && !b.Debt,"defaults");
        a.ClearAuthoredAudioTransport();
        string expect = String.Join(",",new[]{"peers","owners","emitters","gunOwners","gunEmitters","uplinks","uplinkSend","inbox"}.Select(name => name+":0:0:1:1"));
        Check(String.Join(",",a.trace)==expect+",playback:1:1:0:0","reset order: "+String.Join(",",a.trace));
        Check(a.authoredAudioTransportState.authoredAudioLeasePruneAt==0 && a.Debt && !b.Debt,"lease/reset and plugin isolation");
        var s = new AuthoredAudioDeliverySender();
        Check(a.TryFlushAuthoredAudioPacket(s,1,1f) && s.settled && a.Debt,"successful send cleared debt");
        s = new AuthoredAudioDeliverySender();
        Check(b.TryFlushAuthoredAudioPacket(s,1,1f) && s.settled && !b.Debt,"successful send invented debt");
        b.PlaybackFault(); Check(b.authoredAudioPlaybackFailures==1 && b.Debt,"playback catch");
        for (int i=0;i<3;i++) {
            var x=new W907Fixture(); Action<bool>[] f = {x.Journal,x.Inbox,x.Uplink};
            foreach (var observe in f) observe(false); Check(!x.Debt,"false input latched debt");
            f[i](true); Check(x.Debt,"missing true from source "+i);
            foreach (var observe in f) observe(false); Check(x.Debt,"false cleared source "+i);
        }
        return "PASS W9-07 C#5 in-memory checks="+n+"; defaults/isolation, reset order, journal/inbox/uplink monotonicity, playback fault, successful send";
    }
}
'@
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
$projected = [W907Audit]::Project($src,$fixture)
Add-Type -TypeDefinition $projected -CompilerOptions '/langversion:5'
[W907Fixture]::Run()
