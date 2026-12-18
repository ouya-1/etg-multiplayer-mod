#requires -Version 7.0
# #2728: product AST, real queue/encoder/decoder, in-memory transport outcomes only.
$ErrorActionPreference = 'Stop'
$src = Join-Path (Split-Path $PSScriptRoot -Parent) 'src'
$libs = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" })
foreach ($lib in $libs) { Add-Type -Path $lib }
Add-Type -ReferencedAssemblies ($libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class W904Audit {
    const string Core="KickableAudioPendingDeliveryCore", Main="World/EtgMultiplayerKickableKickAudio.cs", File="World/EtgMultiplayerKickableAudioPendingDeliveryCore.cs";
    const string Q="kickableKickAudioQueue", P="kickableKickAudioPending", L="kickableKickAudioSendNotConnected";
    public static List<string> Plugin=new List<string>();
    public static string DeliveryCore,HostBase,Wire,Revision,Handle,Result,Clear;
    static HashSet<string> fields=new HashSet<string>();
    const string Host="Presentation/EtgMultiplayerAuthoredAudioCapture.cs", Playback="Presentation/EtgMultiplayerAuthoredAudioPlayback.cs";
    public static string Audio, Sink;
    static int cores, owners, stateOwners;
    static bool Target(string s){return s==Q || s==P || s==L;}
    static void Check(bool b,string s){if(!b)throw new Exception(s);}
    static string Flat(SyntaxNode n){return String.Concat(n.DescendantTokens().Select(t=>t.Text));}
    static TypeDeclarationSyntax TypeOf(SyntaxNode n){return n.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();}
    public static void Scan(string file,string text) {
        var root=CSharpSyntaxTree.ParseText(text,new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot();
        foreach(var trivia in root.DescendantTrivia().Where(t=>t.IsKind(SyntaxKind.DisabledTextTrivia)))
            Check(!trivia.ToString().Contains(Q) && !trivia.ToString().Contains(P) && !trivia.ToString().Contains(L),"conditional target reference "+file);
        foreach(var t in root.DescendantNodes().OfType<TypeDeclarationSyntax>()){
            string n=t.Identifier.ValueText;
            if(file==File)Check(n!="EtgMultiplayerPlugin","partial plugin in delivery file");
            if(n==Core){
                var ns=t.Parent as NamespaceDeclarationSyntax;
                Check(file==File && t.Modifiers.ToString()=="internal sealed" && ns!=null && ns.Name.ToString()=="EtgMultiplayer","unexpected core");
                ++cores;DeliveryCore=t.ToString();
                Check(t.Members.OfType<FieldDeclarationSyntax>().SelectMany(f=>f.Declaration.Variables).Select(v=>v.Identifier.ValueText).SequenceEqual(new[]{Q,P,L}),"delivery storage order");
                var hostOnly=new[]{"EtgMultiplayerPlugin","Peer","peers","TransportReady","PeerSendable","TrySendWorldPacketToPeer","BroadcastWorldPacket"};
                Check(!t.DescendantNodes().OfType<IdentifierNameSyntax>().Any(x=>hostOnly.Contains(x.Identifier.ValueText)),"private peer/transport dependency in core");
                foreach(var m in t.Members.OfType<MethodDeclarationSyntax>()){
                    Check(new[]{"bool","void"}.Contains(m.ReturnType.ToString()) && !m.ParameterList.Parameters.Any(a=>a.Modifiers.Any()),"mutable return/byref command");
                }
                Check(!t.Members.OfType<PropertyDeclarationSyntax>().Any() && !t.Members.OfType<IndexerDeclarationSyntax>().Any(),"mutable accessors");
                var retire=t.Members.OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText=="RetireUndelivered");
                Check(retire.Body.Statements.Select(Flat).SequenceEqual(new[]{"kickableKickAudioSendNotConnected+=kickableKickAudioQueue.Count+(kickableKickAudioPending==null?0:kickableKickAudioPending.count);","kickableKickAudioQueue.Clear();","kickableKickAudioPending=null;"}),"reset order");
            }
            if(n=="EtgMultiplayerPlugin" && file==Host){
                Check(t.BaseList!=null && t.BaseList.Types.Count(x=>Flat(x)=="EtgMultiplayer.KickableKickAudio.IHost")==1,"delivery host contract");
                HostBase=":"+t.BaseList.Types.Single(x=>Flat(x)=="EtgMultiplayer.KickableKickAudio.IHost").ToString();
                foreach(var p in t.Members.OfType<PropertyDeclarationSyntax>()){
                    if(p.Identifier.ValueText=="kickAudio"){
                        Check(Flat(p)=="privateEtgMultiplayer.KickableKickAudio.KickAudioStatekickAudio{get{returnauthoredPlayback.Kick;}}","kick state forwarding");
                        Plugin.Add(p.ToString());
                    }
                    if(p.Identifier.ValueText=="kickableAudioDelivery"){
                        Check(Flat(p)=="privateKickableAudioPendingDeliveryCorekickableAudioDelivery{get{returnkickAudio.Delivery;}}","owner forwarding");
                        Plugin.Add(p.ToString());
                    }
                    if(p.ExplicitInterfaceSpecifier!=null && p.ExplicitInterfaceSpecifier.Name.ToString()=="KickableKickAudio.IHost" &&
                       (p.Identifier.ValueText=="Buffering" || p.Identifier.ValueText=="CanPublish"))Plugin.Add(p.ToString());
                }
            }
            if(file==Main && n=="KickableKickAudio"){
                Check(t.Modifiers.ToString()=="internal static" && t.Parent is NamespaceDeclarationSyntax,"standalone kick audio");
                var names=new[]{"KickableKickAudioQueueLimit","KickableKickAudioLogLimit","KickableKickAudioEmitterCount",
                    "IHost","KickAudioState","Capture","Tick","Log"};
                var members=t.Members.Where(m=>names.Any(k=>m is BaseTypeDeclarationSyntax && ((BaseTypeDeclarationSyntax)m).Identifier.ValueText==k ||
                    m is MethodDeclarationSyntax && ((MethodDeclarationSyntax)m).Identifier.ValueText==k ||
                    m is FieldDeclarationSyntax && ((FieldDeclarationSyntax)m).Declaration.Variables.Any(v=>v.Identifier.ValueText==k))).ToArray();
                Check(members.Length==names.Length,"incomplete kick audio production projection");
                Audio="internal static class KickableKickAudio {"+String.Join("\n",members.Select(m=>m.ToString()))+"}";
            }
            if(file=="Runtime/EtgPluginContext.cs" && n=="IEtgDiagnosticsSink")Sink=t.ToString();
            if(n=="PeerHandle" && file=="Networking/EtgMultiplayerTransport.cs")Handle=t.ToString();
            if(n=="KickableKickAudioWire" && file=="Networking/EtgMultiplayerKickableKickAudioWire.cs")Wire=t.ToString();
            foreach(var f in t.Members.OfType<FieldDeclarationSyntax>()){
                if(n==Core)Check(f.Modifiers.Any(SyntaxKind.PrivateKeyword) && !f.Modifiers.Any(SyntaxKind.StaticKeyword),"exposed core storage");
                foreach(var v in f.Declaration.Variables){
                    string k=v.Identifier.ValueText;
                    if(Target(k))Check(file==File && n==Core && f.Modifiers.ToString()==(k==Q?"private readonly":"private") && f.Declaration.Type.ToString()==(k==Q?"Queue<KickableKickAudioWire.Record>":k==P?"KickableKickAudioPending":"long") && fields.Add(k),"external or duplicate storage: "+k);
                    if(file=="Networking/EtgMultiplayerProtocol.cs" && n=="WireProtocol" && k=="Revision")Revision=f.ToString();
                    if(f.Declaration.Type.ToString()=="KickableAudioPendingDeliveryCore"){
                        Check(n=="KickAudioState" && file==Main && Flat(f)=="internalreadonlyKickableAudioPendingDeliveryCoreDelivery=newKickableAudioPendingDeliveryCore();","not per-instance");
                        owners++;
                    }
                    if(file==Playback && n=="AuthoredAudioPlaybackRuntime" && k=="Kick"){
                        Check(Flat(f)=="internalreadonlyKickableKickAudio.KickAudioStateKick=newKickableKickAudio.KickAudioState();","not per-runtime kick audio");
                        PlaybackKick="internal sealed class AuthoredAudioPlaybackRuntime {"+f.ToString()+"}";
                    }
                    if(k=="authoredPlayback"){
                        Check(n=="EtgMultiplayerPlugin" && file==Host && Flat(f)=="privatereadonlyEtgMultiplayer.AuthoredAudioPlaybackRuntimeauthoredPlayback=newEtgMultiplayer.AuthoredAudioPlaybackRuntime();","not per-plugin kick audio");
                        stateOwners++;Plugin.Add(f.ToString());
                    }
                }
            }
            if(n=="EtgMultiplayerPlugin")
                foreach(var m in t.Members.OfType<MethodDeclarationSyntax>()){
                    string k=m.Identifier.ValueText;
                    if(file==Host && (k=="CaptureKickableKickAudio" || k=="TickKickableKickAudio" ||
                        (m.ExplicitInterfaceSpecifier!=null && m.ExplicitInterfaceSpecifier.Name.ToString()=="KickableAudioPendingDeliveryCore.IHost")))Plugin.Add(m.ToString());
                    if(file=="Session/EtgMultiplayerSession.cs" && k=="ClearRemotePlayers"){
                        var st=m.Body.Statements.Last();Check(Flat(st)=="kickableAudioDelivery.RetireUndelivered();","ClearRemotePlayers retirement"); Clear=st.ToString();
                    }
                }
        }
        foreach(var e in root.DescendantNodes().OfType<EnumDeclarationSyntax>())if(file=="Networking/EtgMultiplayerTransport.cs" && e.Identifier.ValueText=="SendResult")Result=e.ToString();
        foreach(var v in root.DescendantNodes().OfType<IdentifierNameSyntax>().Where(x=>Target(x.Identifier.ValueText))){
            Check(!v.Ancestors().OfType<ArgumentSyntax>().Any(a=>a.RefKindKeyword.RawKind!=0) && !v.Ancestors().Any(a=>a is RefExpressionSyntax || a.IsKind(SyntaxKind.AddressOfExpression)),"ref/out escape: "+file);
            Check(file==File && TypeOf(v).Identifier.ValueText==Core,"external target reference: "+file);
        }
    }
    public static string PlaybackKick;
    public static void Finish(){Check(cores==1 && owners==1 && stateOwners==1 && Audio!=null && Sink!=null && fields.SetEquals(new[]{Q,P,L}) && DeliveryCore!=null && HostBase!=null && Wire!=null && Revision!=null && Handle!=null && Result!=null && Clear!=null && PlaybackKick!=null && Plugin.Count==12,"incomplete product projection");}
}
'@
$files=@(Get-ChildItem -LiteralPath $src -Recurse -File -Force -Filter '*.cs')
foreach($f in $files){
    [W904Audit]::Scan([IO.Path]::GetRelativePath($src,$f.FullName).Replace('\','/'),[IO.File]::ReadAllText($f.FullName))
}
[W904Audit]::Finish()
$neg=0
foreach($case in @(
    @('kickableKickAudioPending = null;', 'external target reference:'),
    @('++this.kickableKickAudioSendNotConnected;', 'external target reference:'),
    @('M(ref kickableKickAudioSendNotConnected);', 'ref/out escape:'),
    @('M(out x.kickableKickAudioPending);', 'ref/out escape:'),
    @('kickableKickAudioQueue.Clear();', 'external target reference:'),
    @('M(ref x.kickableKickAudioQueue);', 'ref/out escape:')
)){
    try{[W904Audit]::Scan('negative.cs',"class Bad { void M() { $($case[0]) } }")}
    catch{if(!$_.Exception.ToString().Contains($case[1])){throw};$neg++}
}
if($neg -ne 6){throw "missed negative control: $neg/6"}

$model = @'
using System;
using System.Linq;
using System.Collections.Generic;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
namespace EtgMultiplayer {
// The delivery-only fixture never creates native replay emitters.
internal class GameObject {} internal struct Vector3 {}
static class WireProtocol {public const uint Magic=0x4D475445;public const int MaxInnerPayload=1164;
'@ + [W904Audit]::Revision + '}' + [char]10 + (@([W904Audit]::Wire,[W904Audit]::Result,[W904Audit]::Handle,[W904Audit]::DeliveryCore,[W904Audit]::Sink,[W904Audit]::Audio,[W904Audit]::PlaybackKick) -join [char]10) + [char]10 + 'public partial class EtgMultiplayerPlugin ' + [W904Audit]::HostBase + ' {' + [char]10 + ([W904Audit]::Plugin -join [char]10) + [char]10 + 'void ClearForFixture(){' + [W904Audit]::Clear + '}' + [char]10 + @'
    const byte ProtocolRevision=255; const float PeerTimeout=8f;
    bool hosting=true, IsClient, sessionStarted=true, TransportReady=true, bufferOK=true;
    uint sessionEpoch=1; int hostFloorCounter=1; Guid wireSessionId=Guid.NewGuid();
    class Frame{public int phase;} class Reset{public bool worldStarted=true;public Frame frame=new Frame();}
    Reset gunSoulReset;
    class Peer {public int assignedSlot;public float lastRx; public bool ready=true;public SendResult result;}
    Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
    Peer PeerAt(int n){return peers[new PeerHandle{id=n}];}
    void AddPeer(int n,SendResult r){peers.Add(new PeerHandle{id=n}, new Peer{assignedSlot=n,result=r});}
    bool PeerSendable(PeerHandle h){return peers[h].ready;}
    List<string> deliveries=new List<string>();int bufferedCalls;
    bool BroadcastWorldPacket(byte[] b){bufferedCalls++;return bufferOK;}
    SendResult TrySendWorldPacketToPeer(byte[] b,PeerHandle t){
        byte owner;KickableKickAudioWire.Record[] rec;
        if(!KickableKickAudioWire.TryRead(b,ProtocolRevision,out owner,out rec) || owner!=0)throw new Exception("bad real wire");
        deliveries.Add(t.id+":"+String.Join(",",rec.Select(r=>r.eventSeq.ToString())));return peers[t].result;
    }
    class KickableBinding {public int id;}void IEtgDiagnosticsSink.LogBoth(string s){}
    bool KickableKickAudio.IHost.TryGetReplayEmitter(out GameObject emitter,out Vector3 at){throw new InvalidOperationException("unexpected client replay in host delivery test");}
    void Capture(int n){for(int i=0;i<n;i++)CaptureKickableKickAudio(new KickableBinding{id=123},0);}
    object F(string name){return kickableAudioDelivery.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(kickableAudioDelivery);}
    long Lost(){return (long)F("kickableKickAudioSendNotConnected");}object Pending(){return F("kickableKickAudioPending");}
    int Queued(){return ((Queue<KickableKickAudioWire.Record>)F("kickableKickAudioQueue")).Count;}
    int PendingCount(){var p=Pending();return p==null?0:(int)p.GetType().GetField("count").GetValue(p);}
    static int checks;static void Check(bool ok,string n){if(!ok)throw new Exception(n);checks++;}
    void State(int q,int p,long lost,string n){Check(Queued()==q && PendingCount()==p && (p!=0 || Pending()==null) && Lost()==lost,n);}
    static EtgMultiplayerPlugin Backlog(){
        var h=new EtgMultiplayerPlugin();h.AddPeer(1,SendResult.NotConnected);h.AddPeer(2,SendResult.WouldBlock);
        h.Capture(2);h.TickKickableKickAudio();h.Capture(1);h.State(1,2,0,"backlog");return h;
    }
    static void Resets(){
        for(int mode=0;mode<9;mode++){
            var a=Backlog();int attempts=a.deliveries.Count;
            switch(mode){
                case 0:a.sessionEpoch++;break;
                case 1:a.wireSessionId=Guid.NewGuid();break;
                case 2:a.hostFloorCounter++;break;
                case 3:a.hosting=false;break;
                case 4:a.IsClient=true;break;
                case 5:a.sessionStarted=false;break;
                case 6:a.sessionEpoch=a.kickAudio.kickableKickAudioEpoch=0;break;
                case 7:a.wireSessionId=a.kickAudio.kickableKickAudioSession=Guid.Empty;break;
            }
            if(mode==8)a.ClearForFixture();else a.TickKickableKickAudio();
            a.State(0,0,3,"reset "+mode);a.TickKickableKickAudio();a.ClearForFixture();
            Check(a.Lost()==3 && a.deliveries.Count==attempts,"reset once "+mode);
        }
        var x=Backlog();x.hostFloorCounter++;x.Capture(1);
        x.State(1,0,3,"scope retirement before new capture");x.ClearForFixture();x.State(0,0,4,"cumulative not reset");
    }
    static void Mixed(){
        var a=new EtgMultiplayerPlugin();var b=Backlog();
        a.State(0,0,0,"defaults");Check(!Object.ReferenceEquals(a.kickableAudioDelivery,b.kickableAudioDelivery),"separate instances");
        a.AddPeer(1,SendResult.Sent);a.AddPeer(2,SendResult.WouldBlock);a.AddPeer(3,SendResult.NotConnected);
        var firstPass=a.peers.Keys.Reverse().Select(t=>t.id+":1,2").ToArray();
        a.Capture(2);a.TickKickableKickAudio();a.Capture(1);
        Check(a.deliveries.SequenceEqual(firstPass),"visit captured targets in reverse order");
        a.State(1,2,0,"old batch retained");Check(a.kickAudio.kickableKickAudioSent==2 && a.kickAudio.kickableKickAudioSendFailed==0 && a.kickAudio.kickableKickAudioSendAttempts==6,"result accounting");
        a.gunSoulReset=new Reset();a.TickKickableKickAudio();Check(a.deliveries.Count==3 && a.bufferedCalls==0,"barrier holds partial batch");
        a.gunSoulReset.frame.phase=3;a.PeerAt(3).lastRx=PeerTimeout;a.TickKickableKickAudio();
        a.State(1,2,2,"invalid target settled while another is pending");
        Check(a.deliveries.Count(d=>d=="1:1,2")==1 && a.deliveries.Count(d=>d=="3:1,2")==1 && a.deliveries.Count(d=>d=="2:1,2")==2,"no replay for accepted/invalid");
        a.TransportReady=false;a.TickKickableKickAudio();a.TransportReady=true;a.PeerAt(2).ready=false;a.TickKickableKickAudio();
        Check(a.deliveries.Count==4,"not sendable does not consume");
        a.PeerAt(2).ready=true;a.PeerAt(2).result=SendResult.Failed;a.TickKickableKickAudio();
        a.State(1,2,2,"failure retry");Check(a.kickAudio.kickableKickAudioSendFailed==2,"per-record failure");
        a.PeerAt(2).result=SendResult.BufferConsumed;a.TickKickableKickAudio();a.State(1,0,2,"buffer consumed resolves old only");
        Check(!a.deliveries.Any(d=>d.EndsWith(":3")) && a.kickAudio.kickableKickAudioSent==4,"old batch first");
        a.TickKickableKickAudio();a.State(0,0,2,"new batch sent");
        Check(a.deliveries.Count(d=>d=="1:3")==1 && a.deliveries.Count(d=>d=="2:3")==1 && a.kickAudio.kickableKickAudioSent==6,"fresh valid recipients");
        b.State(1,2,0,"independent state");b.ClearForFixture();a.State(0,0,2,"independent retirement");
    }
    static void BufferAndCapacity(){
        var a=new EtgMultiplayerPlugin();a.Capture(2);a.TickKickableKickAudio();a.State(0,0,2,"no recipients");
        a.gunSoulReset=new Reset();a.Capture(2);a.bufferOK=false;a.TickKickableKickAudio();a.State(0,0,4,"buffer rejected");
        a.Capture(1);a.bufferOK=true;a.TickKickableKickAudio();Check(a.bufferedCalls==2 && a.kickAudio.kickableKickAudioBuffered==1 && a.kickAudio.kickableKickAudioSent==0 && a.Lost()==4,"buffered not sent");
        var q=new EtgMultiplayerPlugin();q.AddPeer(1,SendResult.Sent);q.Capture(33);q.State(32,0,0,"queue-only overflow");
        q.TickKickableKickAudio();Check(q.deliveries.Single()=="1:"+String.Join(",",Enumerable.Range(2,32)),"evict oldest queued");
        var p=new EtgMultiplayerPlugin();p.AddPeer(1,SendResult.Sent);p.AddPeer(2,SendResult.WouldBlock);
        p.Capture(2);p.TickKickableKickAudio();p.Capture(31);p.State(31,1,0,"trim old batch");
        p.PeerAt(2).result=SendResult.Sent;p.TickKickableKickAudio();
        Check(p.deliveries.Count==3 && p.deliveries.Contains("2:2") && p.kickAudio.kickableKickAudioQueueFull==1,"trimmed real packet only to remaining recipient");
        var z=Backlog();z.Capture(31);z.State(32,0,0,"last pending record evicted");
        Check(z.kickAudio.kickableKickAudioQueueFull==2,"eviction count");
    }
    static void HostBoundary(){
        var a=Backlog();a.peers.Remove(new PeerHandle{id=1});a.PeerAt(2).assignedSlot=0;a.TransportReady=false;
        a.TickKickableKickAudio();a.State(1,0,4,"missing and unassigned peers retired before transport readiness");
        Check(a.deliveries.Count==2 && a.kickAudio.kickableKickAudioSendAttempts==4,"gone targets not retried");
        a.TickKickableKickAudio();a.State(0,0,5,"unready transport has no fresh targets");
        var bad=new EtgMultiplayerPlugin();bad.Capture(1);bad.kickableAudioDelivery.Enqueue(new KickableKickAudioWire.Record());
        bad.gunSoulReset=new Reset();bad.TickKickableKickAudio();bad.State(0,0,0,"invalid encoding consumed once");
        Check(bad.kickAudio.kickableKickAudioSendFailed==2 && bad.bufferedCalls==0 && bad.deliveries.Count==0,"build failure before buffering or sending");
    }
    public static int Run(){Resets();Mixed();BufferAndCapacity();HostBoundary();return checks;}
}}
'@
Add-Type -TypeDefinition $model -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
$count=[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
Write-Output ("PASS #2728/#2881: src={0}; privateFields=3; externalReferences=0; externalWrites=0; refOut=0; mutableEscapes=0; negative={1}/6; CSharp5 in-memory checks={2}" -f $files.Count,$neg,$count)
