#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$src = Join-Path $root src
if (Get-ChildItem -LiteralPath $src -Recurse -Force -Attributes ReparsePoint | Select-Object -First 1) { throw 'Unexpected source reparse point' }
$refs = @([Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location,[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location) +
    @(Get-ChildItem -LiteralPath (Join-Path $PSHOME ref) -Filter *.dll -File | ForEach-Object FullName)
$opts = '/langversion:5','/nowarn:1701,1702,0649,0414,0169'
Add-Type -ReferencedAssemblies $refs -CompilerOptions $opts -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class W802Audit
{
    const string Plugin = "EtgMultiplayerPlugin", Core = "WireSessionAdmissionIdentityCore", Owner = "wireAdmission";
    static readonly string[] Raw = { "wireSessionId", "contentManifestRejections", "protocolMismatchRejects" };
    static readonly string[] Views = { "WireSessionId", "ContentManifestRejections", "ProtocolMismatchRejects" };
    static readonly string[] Ops = { "BeginHost", "AcceptClient", "Leave", "RejectContentManifest", "RejectProtocolMismatch" };
    static readonly CSharpParseOptions C5 = new CSharpParseOptions(LanguageVersion.CSharp5);
    static void Need(bool yes, string why) { if (!yes) throw new InvalidOperationException(why); }
    static SyntaxNode Parse(string text, string path) {
        var root=CSharpSyntaxTree.ParseText(text,C5,path).GetRoot();
        Need(!root.GetDiagnostics().Any(d=>d.Severity==DiagnosticSeverity.Error), "C#5 syntax: "+path);
        return root;
    }
    static string Flat(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t => t.Text)); }
    static SyntaxNode Target(IdentifierNameSyntax id) {
        SyntaxNode n=id;
        var m=n.Parent as MemberAccessExpressionSyntax;
        if(m!=null && m.Name==n)n=m;
        while(n.Parent is ParenthesizedExpressionSyntax)n=n.Parent;
        return n;
    }
    static bool Writes(SyntaxNode n) {
        var a=n.Parent as AssignmentExpressionSyntax;
        var arg=n.Parent as ArgumentSyntax;
        var pre=n.Parent as PrefixUnaryExpressionSyntax;
        return (a!=null && a.Left==n) || (arg!=null && arg.RefKindKeyword.RawKind!=0) ||
            n.Parent is PostfixUnaryExpressionSyntax || n.Parent is RefExpressionSyntax ||
            (pre!=null && (pre.IsKind(SyntaxKind.PreIncrementExpression) || pre.IsKind(SyntaxKind.PreDecrementExpression) || pre.IsKind(SyntaxKind.AddressOfExpression)));
    }
    static bool InCore(SyntaxNode n) {return n.Ancestors().OfType<ClassDeclarationSyntax>().Any(c=>c.Identifier.ValueText==Core);}
    static void Scan(SyntaxNode root, IDictionary<string,int> calls, ISet<string> readers) {
        foreach(var id in root.DescendantNodes().OfType<IdentifierNameSyntax>()) {
            string name=id.Identifier.ValueText;
            if(InCore(id))continue;
            var n=Target(id);
            if(Raw.Contains(name)) {
                Need(!Writes(n),"outside write/ref/out "+id.GetLocation().GetLineSpan());
                if(name==Raw[0] && id.Ancestors().OfType<ClassDeclarationSyntax>().Any(c=>c.Identifier.ValueText==Plugin)) {
                    var reader=id.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
                    if(reader!=null)readers.Add(reader.Identifier.ValueText);
                }
            }
            if(name!=Owner)continue;
            var projection=n.Ancestors().OfType<PropertyDeclarationSyntax>().FirstOrDefault();
            if(projection!=null && projection.Identifier.ValueText==Owner) {
                Need(projection.Parent is StructDeclarationSyntax && ((StructDeclarationSyntax)projection.Parent).Identifier.ValueText=="ParticipantIdentityPort" &&
                    Flat(projection.AccessorList)=="{get{returnowner.wireAdmission;}}", "mutable admission port");
                continue;
            }
            var m=n.Parent as MemberAccessExpressionSyntax;
            Need(m!=null && m.Expression==n,"owner escape/rebind: "+n);
            string member=m.Name.Identifier.ValueText;
            if(Views.Contains(member)){
                Need(!Writes(m) && m.Ancestors().OfType<PropertyDeclarationSyntax>().Any(p=>Array.IndexOf(Raw,p.Identifier.ValueText)==Array.IndexOf(Views,member)), "non-projection owner read/write: "+m);
            }else{
                Need(Ops.Contains(member) && m.Parent is InvocationExpressionSyntax && ((InvocationExpressionSyntax)m.Parent).Expression==m, "mutator escape: "+m);
                var caller=m.Ancestors().OfType<MethodDeclarationSyntax>().First();
                string key=caller.Identifier.ValueText+"/"+member;
                calls[key]=calls.ContainsKey(key)?calls[key]+1:1;
            }
        }
    }
    static string SelectMembers(TypeDeclarationSyntax type,params string[] names) {
        return string.Join("\n",names.Select(name=>type.Members.Single(member=>{
            var field=member as FieldDeclarationSyntax;
            if(field!=null)return field.Declaration.Variables.Any(variable=>variable.Identifier.ValueText==name);
            return member.ChildTokens().Any(token=>token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText==name);
        }).ToString()));
    }
    public static string Run(string src,out string summary) {
        var paths=Directory.GetFiles(src,"*.cs",SearchOption.AllDirectories);
        var calls=new Dictionary<string,int>();var readers=new HashSet<string>();
        var types=new List<TypeDeclarationSyntax>();
        int owners=0,creates=0;
        foreach(string path in paths) {
            var text=File.ReadAllText(path);
            if(!Raw.Any(text.Contains) && !text.Contains(Owner) && !text.Contains(Core) && !text.Contains("\\u") && !text.Contains("\\U"))continue;
            var r=Parse(text,path);
            types.AddRange(r.DescendantNodes().OfType<TypeDeclarationSyntax>());
            foreach(var f in r.DescendantNodes().OfType<FieldDeclarationSyntax>())foreach(var v in f.Declaration.Variables) {
                string n=v.Identifier.ValueText;
                if(Raw.Contains(n))Need(InCore(f) && f.Modifiers.Any(SyntaxKind.PrivateKeyword) && !f.Modifiers.Any(SyntaxKind.StaticKeyword),"exposed raw field: "+n);
                if(n==Owner){owners++;Need(((TypeDeclarationSyntax)f.Parent).Identifier.ValueText==Plugin && f.Modifiers.Any(SyntaxKind.PrivateKeyword) &&
                    f.Modifiers.Any(SyntaxKind.ReadOnlyKeyword) && !f.Modifiers.Any(SyntaxKind.StaticKeyword),"not one readonly instance owner");}
            }
            creates+=r.DescendantNodes().OfType<ObjectCreationExpressionSyntax>().Count(x=>Flat(x.Type).EndsWith(Core+".State",StringComparison.Ordinal));
            Scan(r,calls,readers);
        }
        Need(owners==1 && creates==1,"expected one instance admission owner");
        var access=types.Single(type=>type.Identifier.ValueText==Plugin && type.Members.OfType<StructDeclarationSyntax>().Any(port=>port.Identifier.ValueText=="ParticipantIdentityPort"));
        var portType=access.Members.OfType<StructDeclarationSyntax>().Single(type=>type.Identifier.ValueText=="ParticipantIdentityPort");
        var flow=types.Single(type=>type.Identifier.ValueText=="ParticipantIdentityFlow");
        var state=types.Single(type=>InCore(type) && type.Identifier.ValueText=="State");
        foreach(var type in new[]{access,state}) {
            foreach(var name in type==access ? Raw : Views) {
                var prop=type.Members.OfType<PropertyDeclarationSyntax>().Single(item=>item.Identifier.ValueText==name);
                Need(prop.AccessorList.Accessors.Single().IsKind(SyntaxKind.GetAccessorDeclaration) &&
                    (type!=access || prop.Modifiers.Any(SyntaxKind.PrivateKeyword)),"mutable view "+name);
            }
        }
        var expected=new[]{"BeginWireSession/BeginHost","AcceptWireSession/AcceptClient","ResetLocalSessionState/Leave",
            "HandleParticipantHello/RejectProtocolMismatch","HandleSessionHello/RejectProtocolMismatch",
            "HandleParticipantHello/RejectContentManifest","HandleHostPlayerPacket/RejectContentManifest"};
        Need(calls.Count==expected.Length && expected.All(k=>calls.ContainsKey(k)&&calls[k]==1),"unexpected write call sites: "+string.Join(",",calls.Keys));
        foreach(var reader in new[]{"RecoveryHandshakeOwnerReady","WrapWithScope","RelayPlayerShotPacket"})
            Need(readers.Contains(reader),"missing session binding in "+reader);
        string[] bad={"wireSessionId=Guid.Empty;","this.contentManifestRejections++;","--protocolMismatchRejects;","M(ref p.wireSessionId);","M(out protocolMismatchRejects);","var a=p.wireAdmission;","p.wireAdmission.Leave=F;","var leak=port.wireAdmission.AcceptClient;"};
        foreach(string code in bad){
            var negative=Parse("class Rogue{void X(){"+code+"}}","negative");
            bool caught=false;
            try {Scan(negative,new Dictionary<string,int>(),new HashSet<string>());}catch(InvalidOperationException error){
                caught=error.Message.StartsWith("outside write/ref/out") || error.Message.StartsWith("owner escape/rebind") || error.Message.StartsWith("mutator escape");
            }
            Need(caught,"negative passed: "+code);
        }
        var methods=types.Where(type=>type.Identifier.ValueText==Plugin).SelectMany(type=>type.Members.OfType<MethodDeclarationSyntax>());
        var leave=methods.Single(method=>method.Identifier.ValueText=="ResetLocalSessionState").Body.Statements;
        int idx=Enumerable.Range(0,leave.Count).Single(i=>Flat(leave[i])=="wireAdmission.Leave();");
        Need(Flat(leave[idx+1])=="ResetGoopWireSession();","clear ID before leave reset");
        var session=(TypeDeclarationSyntax)methods.Single(method=>method.Identifier.ValueText=="HandleSessionHello").Parent;
        var hello=Flat(flow.Members.OfType<MethodDeclarationSyntax>().Single(method=>method.Identifier.ValueText=="HandleParticipantHello"));
        foreach(var reason in new[]{"Protocol","ContentManifest"}) {
            var counter=reason=="Protocol" ? "RejectProtocolMismatch" : "RejectContentManifest";
            Need(hello.Contains("port.wireAdmission."+counter+"();port.SendTo(port.BuildPacket(port.MsgReject,0,Vector3.zero,port.RejectReason"+reason+"),endpoint);"),"reject before reply: "+reason);
        }
        var transitions=new[]{"BeginWireSession","EnsureWireSession","AcceptWireSession"};
        summary="src="+paths.Length+"; reader methods="+readers.Count+"; owner routes="+calls.Count+"; negatives="+bad.Length;
        return SelectMembers(access,Owner,"wireSessionId","contentManifestRejections","protocolMismatchRejects")+"\n"+
            SelectMembers(access,transitions)+"\ninternal struct ParticipantIdentityPort {"+
            SelectMembers(portType,"owner","ParticipantIdentityPort","participantId","localIncarnationId","connectionNonce","wireSessionHolders","boundPort",
                "wireSessionId",Owner,"originBindings","ResetGoopWireSession","ClearGoopState","LogBoth").Replace("EtgMultiplayer.OriginBindingTable","Bindings")+"}\n"+
            SelectMembers(session,"HandleSessionHello","HelloBoundVisualPages","BoundSessionLayoutMask","MsgReject","RejectReasonProtocol","RejectReasonContentManifest")+
            methods.Single(method=>method.Identifier.ValueText=="HandleHostPlayerPacket").ToString()+
            "\nvoid LeaveSlice(){"+leave[idx]+leave[idx+1]+"}}\ninternal static class ParticipantIdentityFlow {"+
            "static Guid DeriveGuid(string value){return EtgMultiplayerPlugin.DeriveGuid(value);}"+SelectMembers(flow,transitions);
    }
}
'@
$summary = ''
$members = [W802Audit]::Run($src,[ref]$summary)
$actualCore = [IO.File]::ReadAllText((Join-Path $src 'Session/EtgMultiplayerWireSessionAdmissionIdentityCore.cs'))
$harness = @'
namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin {
    Guid participantId = Guid.NewGuid(), localIncarnationId;
    int boundPort=802; long wireSessionHolders; uint connectionNonce;
    internal static Guid derived; static string material;
    internal static Guid DeriveGuid(string m){material=m;return derived;}
    private static class WireSessionKey {internal static string ShortId(Guid v){return v.ToString("N");}}
    private class Bindings {
        internal EtgMultiplayerPlugin p;
        internal void Clear(){p.Observe("origin");}
    }
    readonly Bindings originBindings = new Bindings();
    public EtgMultiplayerPlugin(){originBindings.p=this;}
    readonly System.Collections.Generic.List<string> log=new System.Collections.Generic.List<string>();
    string failAt;
    void Observe(string phase) {log.Add(phase+":"+wireSessionId.ToString("N"));if(failAt==phase)throw new InvalidOperationException(phase);}
    void ClearGoopState(){Observe("clear");} void ResetGoopWireSession(){Observe("reset");} void LogBoth(string text){Observe("log");}
    static int checks;
    static void Check(bool x,string label) {if(!x)throw new Exception(label);checks++;}
    void Trace(params object[] items) {
        int n=items.Length/2;Check(log.Count==n,"trace count: "+string.Join(",",log.ToArray()));
        for(int i=0;i<n;i++)Check(log[i]==(string)items[i*2]+":"+((Guid)items[i*2+1]).ToString("N"),"trace phase "+i);
        log.Clear();
    }
    void Prime(Guid incarnation,uint nonce){localIncarnationId=incarnation;connectionNonce=nonce;}
    public static int Exercise(){
        var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();
        Guid z=Guid.Empty, one=new Guid("11111111-1111-1111-1111-111111111111"), two=new Guid("22222222-2222-2222-2222-222222222222");
        Check(a.wireSessionId==z && a.contentManifestRejections==0 && a.protocolMismatchRejects==0 &&
            b.wireSessionId==z && b.contentManifestRejections==0 && b.protocolMismatchRejects==0 && a.wireAdmission!=b.wireAdmission,"isolated defaults");
        a.wireAdmission.RejectContentManifest();a.wireAdmission.RejectContentManifest();
        Check(a.contentManifestRejections==2 && a.protocolMismatchRejects==0,"content independent");
        a.wireAdmission.RejectProtocolMismatch();
        Check(a.contentManifestRejections==2&&a.protocolMismatchRejects==1&&b.protocolMismatchRejects==0&&b.contentManifestRejections==0,"protocol independent");
        derived=one;a.Prime(two,7);a.EnsureWireSession();a.Trace("reset",z,"origin",one,"log",one);
        Check(a.wireSessionId==one&&a.localIncarnationId==z&&a.connectionNonce==0&&a.wireSessionHolders==1&&
            material.StartsWith("etgm-wire-session|"+a.participantId.ToString("N")+"|802|1|"),"host derivation/binding reset");
        a.EnsureWireSession();a.Trace();Check(a.wireSessionHolders==1,"host ensure idempotent");
        derived=z;a.BeginWireSession();var fallback=a.wireSessionId;Check(fallback!=z,"host empty derivation fallback");
        a.Trace("reset",one,"origin",fallback,"log",fallback);
        Check(!b.AcceptWireSession(z),"first empty refused");b.Trace();
        b.Prime(two,8);Check(b.AcceptWireSession(one),"first client ID");b.Trace("reset",z,"origin",one);
        Check(b.connectionNonce==0&&b.localIncarnationId==z,"first binding cleared");
        b.Prime(two,9);Check(!b.AcceptWireSession(one)&&!b.AcceptWireSession(z)&&b.connectionNonce==9&&b.localIncarnationId==two,"same/empty no mutation");b.Trace();
        foreach(string fail in new[]{"clear","reset"}){
            bool threw=false;b.failAt=fail;try{b.AcceptWireSession(two);}catch(InvalidOperationException){threw=true;}b.failAt=null;
            Check(threw&&b.wireSessionId==one&&b.connectionNonce==9&&b.localIncarnationId==two,"failure before ID install: "+fail);
            if(fail=="clear")b.Trace("clear",one);else b.Trace("clear",one,"reset",one);
        }
        Check(b.AcceptWireSession(two),"changed client ID");b.Trace("clear",one,"reset",one,"origin",two);
        Check(b.wireSessionId==two&&b.connectionNonce==0&&b.localIncarnationId==z&&a.wireSessionId==fallback,"client isolation");
        b.Prime(two,12);b.failAt="origin";bool after=false;try{b.AcceptWireSession(one);}catch(InvalidOperationException){after=true;}b.failAt=null;
        Check(after&&b.wireSessionId==one&&b.connectionNonce==12&&b.localIncarnationId==two,"origin observes installed ID before nonce cleanup");
        b.Trace("clear",two,"reset",two,"origin",one);
        a.LeaveSlice();a.Trace("reset",z);Check(a.wireSessionId==z&&a.contentManifestRejections==2&&a.protocolMismatchRejects==1&&b.wireSessionId==one,"leave clear before reset, cumulative counters");
        derived=two;a.BeginWireSession();a.Trace("reset",z,"origin",two,"log",two);
        Check(a.contentManifestRejections==2&&a.protocolMismatchRejects==1&&b.contentManifestRejections==0&&b.protocolMismatchRejects==0,"reopen retains independent totals");
        return checks;
    }
'@
$helloProbe = @'
    static class ContentManifest { public const int HelloSize=64; }
    static class CompatCatalogHello { public const int TrailerBytes=16; }
    static class Vector3 { public const int zero=0; }
    bool hosting=true, IsClient, failHello, sessionStarted;
    int replies, forwarded;
    byte BuildPacket(byte type,int slot,int position,byte reason){Check(type==8 && slot==0,"rejection packet");return reason;}
    void SendTo(byte reason,int from){
        Check(from==7,"reply endpoint");
        replies++;
        if(reason==4)Check(protocolMismatchRejects==replies,"protocol accounting before reply");
        else if(reason==2)Check(contentManifestRejections==1 && !peers.ContainsKey(from),"retire before manifest reply");
        else Check(reason==0xff && peers[from].assignedSlot==1,"slot before reply");
    }
    class Peer { public bool contentVerified, recoveryRequired; public int assignedSlot; public float lastRx; }
    readonly System.Collections.Generic.Dictionary<int,Peer> peers=new System.Collections.Generic.Dictionary<int,Peer>();
    enum LinkState { Connected }
    static class connectionState {
        public static void ResetSinceLastRx(){}
        public static void SetLinkWithError(LinkState state,string reason){}
    }
    static class rosterAnnouncements {
        public static void RecordFullRejection(){}
        public static void AdvanceMembershipRevision(){}
    }
    int assigned,applied,relayed;
    bool IsPlayerPacket(byte type){return type==1;}
    int NextFreeSlot(){assigned++;return 1;}
    void RemovePeerAndRetire(int from){Check(contentManifestRejections==1 && peers.Remove(from),"reject before retirement");}
    byte BuildSlotAssignment(Peer peer){return 0xff;}
    void ApplyRemotePlayerPacket(byte[] data,int slot,int from){applied++;}
    void RelayPlayerPacket(byte[] data,int slot,int from){relayed++;}
    void BroadcastRoster(){}
    public static int PlayerGate(){
        var host=new EtgMultiplayerPlugin();var data=new byte[6];
        host.HandleHostPlayerPacket(1,data,7);
        Check(host.replies==0 && host.peers.Count==0 && host.contentManifestRejections==0,"pre-hello player silently dropped");
        host.peers[7]=new Peer();host.HandleHostPlayerPacket(1,data,7);
        Check(host.replies==1 && host.contentManifestRejections==1 && host.protocolMismatchRejects==0 && host.peers.Count==0 &&
            host.assigned==0 && host.applied==0 && host.relayed==0,"manifest refusal excludes slot and relay");
        host.peers[7]=new Peer{contentVerified=true};host.HandleHostPlayerPacket(1,data,7);
        Check(host.replies==2 && host.contentManifestRejections==1 && host.assigned==1 && host.applied==1 && host.relayed==1,"verified player receives slot");
        return checks;
    }
    void HandleParticipantHello(byte[] packet,int from){
        Check(from==7 && packet[72]==0x53,"decode stamp before dispatch");
        forwarded++;
        if(failHello)throw new InvalidOperationException("dispatch");
    }
    public static int HelloFaults(){
        var host=new EtgMultiplayerPlugin();
        var packet=new byte[80]; packet[72]=0x51;
        host.HandleSessionHello(new byte[0],7);
        host.HandleSessionHello(packet,7);
        Check(host.replies==2 && host.forwarded==0 && host.contentManifestRejections==0,"invalid hello not forwarded");
        packet[7]=16;
        host.HandleSessionHello(packet,7);
        Check(host.forwarded==1 && packet[72]==0x51,"restore stamp on success");
        host.failHello=true;
        bool threw=false;
        try{host.HandleSessionHello(packet,7);}catch(InvalidOperationException error){threw=error.Message=="dispatch";}
        Check(threw && host.forwarded==2 && packet[72]==0x51 && host.protocolMismatchRejects==2,"restore stamp on fault");
        return checks;
    }
'@
$code = @(
    'using PeerHandle = System.Int32; using WireSessionKey = EtgMultiplayer.EtgMultiplayerPlugin.WireSessionKey;'
    $actualCore
    $harness.Replace('private class Bindings','internal class Bindings').Replace('private static class WireSessionKey','internal static class WireSessionKey')
    $helloProbe
    $members
    '}}'
) -join [Environment]::NewLine
Add-Type -CompilerOptions $opts -TypeDefinition $code
$n = [EtgMultiplayer.EtgMultiplayerPlugin]::Exercise()
$hello = [EtgMultiplayer.EtgMultiplayerPlugin]::HelloFaults()
$total = [EtgMultiplayer.EtgMultiplayerPlugin]::PlayerGate()
"PASS T3-P2-W8-02; $summary; C#5 core, value port, host/client and leave slice checks=$n; hello/finally checks=$($hello-$n); player gate checks=$($total-$hello)"
