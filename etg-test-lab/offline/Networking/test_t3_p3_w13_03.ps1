#requires -Version 7.0
# W13-03: production impact receiver, transport adapter, capture reset and codec; no disk output or native engine.
$ErrorActionPreference = 'Stop'
$root = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
. (Join-Path $PSScriptRoot '../Gameplay/helpers/TrackFixtureHarness.ps1') -HarnessOnly
$opt = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::new([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Read-Root($relative) {
    $abs = Join-Path $root $relative
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($abs), $opt, $abs)
    $err = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($err.Count) { throw ($err -join [Environment]::NewLine) }
    $tree.GetRoot()
}
function One($nodes,$label) {
    $a = @($nodes); if ($a.Count -ne 1) { throw "$label count: $($a.Count)" }; $a[0]
}
function Plugin($path) {
    $r = Read-Root $path
    One ($r.DescendantNodes().Where({ $_.Kind().ToString() -ceq 'ClassDeclaration' -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })) $path
}
$domainPath = 'src/Presentation/EtgMultiplayerAuthoredAudioPlayerImpactRuntime.cs'
$domain = (Read-Root $domainPath).Members[0]
$only = One $domain.Members 'impact domain type'
if ($domain.Name.ToString() -cne 'EtgMultiplayer' -or $only.Identifier.ValueText -cne 'PlayerImpactAudioRuntime' -or
    $only.Modifiers.ToString() -cne 'internal static') { throw 'Impact runtime must be a standalone internal static type' }
$t = Plugin 'src/Presentation/EtgMultiplayerAuthoredAudioPlayerImpactCapture.cs'
$port = One ($t.BaseList.Types.Where({$_.Type.ToString() -ceq 'global::EtgMultiplayer.PlayerImpactAudioRuntime.IPlayback'})) 'production playback port'
$split = One ($t.Members.Where({
    $_.Kind().ToString() -ceq 'FieldDeclaration' -and
    $_.Declaration.Variables[0].Identifier.ValueText -ceq 'PlayerImpactDiagnosticSeconds'
})) 'relocated impact adapter boundary'
$adapter = ($t.Members.Where({
    if ($_.SpanStart -lt $split.SpanStart) { return $false }
    if ($_.Kind().ToString() -ceq 'FieldDeclaration') {
        $_.Declaration.Variables[0].Identifier.ValueText -cmatch '^(impactRuntime|[pP]layerImpact)'
    } else { $_.Identifier.ValueText -cmatch '^(TickPlayerImpact|HandlePlayerImpact|PlayerImpact)' -or
        ($_.ExplicitInterfaceSpecifier -and $_.ExplicitInterfaceSpecifier.Name.ToString() -ceq 'PlayerImpactAudioRuntime.IPlayback') }
} ) | ForEach-Object { $_.ToFullString() }) -join [Environment]::NewLine
$captureEnd = One ($t.Members.Where({
    $_.Kind().ToString() -ceq 'FieldDeclaration' -and
    $_.Declaration.Variables[0].Identifier.ValueText -ceq 'AuthoredAudioPeerLimit'
})) 'capture-only section boundary'
# C9's capture state ends before the independent Site7 projectile-audio adapter.
$site7 = One ($t.Members.Where({$_.Identifier.ValueText -ceq 'ProjectileAudioBorrow'})) 'site7 capture boundary'
$capture = ($t.Members.Where({
    $_.SpanStart -lt $captureEnd.SpanStart -and
    (($_.SpanStart -lt $site7.SpanStart -and $_.Kind().ToString() -cin 'ClassDeclaration','StructDeclaration','FieldDeclaration') -or
    $_.Identifier.ValueText -cin 'PlayerImpactTickCapture','PlayerImpactClearCaptureState','PlayerImpactRefreshOrigin')
}) | ForEach-Object { $_.ToFullString() }) -join [Environment]::NewLine
$mark = One ($t.Members.Where({
    $_.Identifier.ValueText -ceq 'MarkOwnedAudioEmitterRegistered' })) 'marker declaration'
$markDecl = One ((Plugin 'src/Presentation/EtgMultiplayerAuthoredAudioCapture.cs').Members.Where({
    $_.Identifier.ValueText -ceq 'MarkOwnedAudioEmitterRegistered' -and !$_.Body })) 'marker partial declaration'
$oldFixture = Read-Root 'etg-test-lab/offline/Presentation/PlayerImpactAudioTests.cs'
$unity = One ($oldFixture.Members.Where({$_.Name -and $_.Name.ToString() -ceq 'UnityEngine'})) 'Unity stubs'
$akResult = One ($oldFixture.Members.Where({$_.Identifier.ValueText -ceq 'AKRESULT'})) 'AKResult stub'
$mod = Read-Root 'src/Runtime/EtgMultiplayerMod.cs'
$maxPeers = One ($mod.DescendantNodes().Where({ $_.Kind().ToString() -ceq 'FieldDeclaration' -and
    $_.Declaration.Variables[0].Identifier.ValueText -ceq 'MaxPeers' })) 'production MaxPeers'
$protocol = Read-Root 'src/Networking/EtgMultiplayerProtocol.cs'
$wireType = One ($protocol.DescendantNodes().Where({ $_.Kind().ToString() -ceq 'ClassDeclaration' -and $_.Identifier.ValueText -ceq 'WireProtocol' })) 'wire type'
$revision = One ($wireType.Members.Where({$_.Kind().ToString() -ceq 'FieldDeclaration' -and $_.Declaration.Variables[0].Identifier.ValueText -ceq 'Revision'})) 'wire revision'
$wireMax = One ($wireType.Members.Where({$_.Kind().ToString() -ceq 'FieldDeclaration' -and $_.Declaration.Variables[0].Identifier.ValueText -ceq 'MaxPeers'})) 'wire peer limit'
$codecFields = foreach ($n in 'Magic','DatagramBudget','EnvelopeSize','MaxInnerPayload') {
    (One ($wireType.Members.Where({$_.Declaration.Variables.Identifier.ValueText -ccontains $n})) $n).ToString()
}
$fixture = @"
using System;
using System.Collections.Generic;
using UnityEngine;
$unity
$akResult
namespace EtgMultiplayer {
    static class WireProtocol { $revision $wireMax $codecFields }
    public partial class EtgMultiplayerPlugin : $port {
        // This C9-only fixture never posts Site7 audio; keep the separate tick boundary observable.
        int site7Ticks; void ProjectileAudioTick() { ++site7Ticks; }
        sealed class TraceState { internal readonly Site7AudioTrace site7=new Site7AudioTrace(); }
        readonly TraceState authoredAudioTransportState=new TraceState();
        $maxPeers
        $markDecl
        $mark
        $capture
        $adapter
    }
}
"@ + @'
static class AkSoundEngine
{
    internal static readonly List<GameObject> Calls = new List<GameObject>();
    internal static readonly List<float> X = new List<float>();
    internal static int Registrations;
    internal static bool RejectRegister, BadPosition, Guarded;
    internal static bool Coordinates = true;
    internal static void Reset() { Calls.Clear(); X.Clear(); Registrations=0; RejectRegister=BadPosition=Guarded=false; Coordinates=true; }
    public static AKRESULT RegisterGameObj(GameObject g) { ++Registrations; return RejectRegister ? AKRESULT.AK_Fail : AKRESULT.AK_Success; }
    public static AKRESULT SetObjectPosition(GameObject g,float x,float y,float z,float a,float b,float c,float d,float e,float f)
    {
        Coordinates &= g.transform.position.x==x && g.transform.position.y==y && y==z && g.transform.position.z==9f &&
            a==0 && b==0 && c==1 && d==0 && e==1 && f==0;
        return BadPosition ? AKRESULT.AK_Fail : AKRESULT.AK_Success;
    }
    public static uint PostEvent(string name,GameObject g)
    {
        Calls.Add(g); X.Add(g.transform.position.x);
        Guarded = EtgMultiplayer.EtgMultiplayerPlugin.PlayDepth == 1;
        if (name=="Play_WPN_Throw_impact_01") throw new InvalidOperationException();
        if (name!="Play_WPN_Fire_impact_01") throw new Exception("unexpected name: "+name);
        return 17;
    }
    public static bool IsInitialized() { return true; }
    public static void StopAll(GameObject g) { }
    public static void UnregisterGameObj(GameObject g) { }
}
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin
    {
        const byte ProtocolRevision = WireProtocol.Revision;
        bool IsClient, hosting, HasManualPeer=true, sessionStarted=true, verboseLogs;
        byte mySlot;
        int myFloor=2, hostFloorCounter=2;
        uint sessionEpoch=7;
        Guid wireSessionId=Guid.NewGuid();
        int manualPeer=1, pumpOverflow=0;
        sealed class Peer { internal int assignedSlot; }
        enum SendResult { Sent, NotConnected, WouldBlock, BufferConsumed, Failed }
        bool broadcastOK=true;
        SendResult nextSend=SendResult.Sent;
        readonly List<byte[]> broadcast=new List<byte[]>(), sent=new List<byte[]>();
        readonly List<string> logs=new List<string>();
        void LogBoth(string s) { logs.Add(s); }
        bool BroadcastWorldPacket(byte[] bytes) { broadcast.Add(bytes); return broadcastOK; }
        SendResult TrySendWorldPacketToPeer(byte[] bytes,int peer) { sent.Add(bytes); return nextSend; }
        internal static int PlayDepth { get { return playerImpactNativePlaybackDepth; } }
        static int checks;
        static void Check(bool ok,string label) { if (!ok) throw new Exception(label); ++checks; }
        static EtgMultiplayerPlugin New(bool client,byte slot)
        {
            playerImpactHooksReady=true; Time.unscaledTime=1f;
            var p=new EtgMultiplayerPlugin {IsClient=client,hosting=!client,mySlot=slot};
            p.TickPlayerImpactAudio(0.016f); Check(p.site7Ticks==1,"Site7 tick boundary"); return p;
        }
        static byte[] Packet(byte seat,ushort gen,uint id,ushort ord,uint millis,float x,string token,int count)
        {
            var records=new PlayerImpactAudioRecord[count];
            for (int i=0;i<count;i++)
                records[i]=new PlayerImpactAudioRecord{shotId=id+(uint)i,ordinal=ord,sourceMillis=millis,x=x+i,y=2,z=9,token=token};
            return PlayerImpactAudioWire.Encode(seat,gen,records,0,count,ProtocolRevision);
        }
        void Put(byte seat,ushort gen,uint id,ushort ord,uint ms,float x,string token)
        { HandlePlayerImpactAudio(Packet(seat,gen,id,ord,ms,x,token,1)); }
        void Tick() { TickPlayerImpactAudio(0.016f); }
        static void Ingress()
        {
            AkSoundEngine.Reset(); var h=New(false,0); var c=New(true,1);
            byte[] pkt=Packet(1,4,9,1,1000,7,"Fire",2); var peer=new Peer{assignedSlot=1};
            Check(pkt.Length==156 && pkt[4]==0xC9 && pkt[7]==255,"wire 12 + 2*72; opcode and revision");
            h.HandlePlayerImpactAudio(pkt); c.HandlePlayerImpactAudioUplink(pkt,peer); h.HandlePlayerImpactAudioUplink(pkt,null);
            Check(h.playerImpactRecv==0 && h.broadcast.Count==0 && c.broadcast.Count==0,"role and null connection");
            h.hosting=false; h.HandlePlayerImpactAudioUplink(pkt,peer); h.hosting=true;
            Check(h.playerImpactRecv==0 && h.broadcast.Count==0,"host role");
            h.HandlePlayerImpactAudioUplink(null,new Peer{assignedSlot=0});
            Check(h.playerImpactRecvOldBinding==1 && h.impactRuntime.playerImpactRecvRejected==0,"unassigned before decoding");
            h.HandlePlayerImpactAudioUplink(null,peer);
            h.HandlePlayerImpactAudioUplink(pkt,new Peer{assignedSlot=2});
            Check(h.impactRuntime.playerImpactRecvRejected==1 && h.playerImpactRecvOldBinding==2 && h.broadcast.Count==0,"bad message / owner vs connection");
            c.HandlePlayerImpactAudio(pkt); c.HandlePlayerImpactAudio(null);
            Check(c.playerImpactRecvOwnSlot==2 && c.playerImpactRecv==0 && c.impactRuntime.playerImpactRecvRejected==1,"echo counts records; malformed counts packet");
            h.HandlePlayerImpactAudioUplink(pkt,peer);
            Check(h.playerImpactRecv==2 && h.broadcast.Count==1 && ObjectRef(pkt,h.broadcast[0]),"local admission plus original packet relay");
            h.broadcastOK=false; h.HandlePlayerImpactAudioUplink(Packet(1,3,9,1,1000,4,"Fire",1),peer);
            Check(h.playerImpactRecvOldBinding==3 && h.playerImpactRecv==2 && h.playerImpactSendFailed==1 && h.broadcast.Count==2,"bound stale generation still relayed");
            h.Tick(); Check(h.playerImpactPlayed==2 && c.playerImpactPlayed==0,"plugin isolation");
        }
        static bool ObjectRef(object a,object b) { return object.ReferenceEquals(a,b); }
        static void Generations()
        {
            AkSoundEngine.Reset(); var p=New(true,1);
            p.Put(0,65535,7,65535,1000,1,"Fire"); p.Put(0,65535,7,65535,1000,2,"Fire");
            p.Put(0,65535,7,0,1000,3,"Fire"); p.Put(0,65535,7,65535,1000,4,"Fire");
            p.Put(0,65535,7,32768,1000,5,"Fire"); p.Put(2,65535,7,65535,1100,6,"Fire");
            Check(p.playerImpactRecv==3 && p.playerImpactRecvDup==1 && p.playerImpactRecvOutOfOrder==2,"ordinal wrap, half-range, independent seat");
            p.Put(0,0,7,0,900,7,"Fire"); p.Put(0,65535,7,1,1000,8,"Fire");
            p.Tick(); Check(p.impactRuntime.playerImpactFrameDrops==2 && p.playerImpactRecvOldBinding==1 &&
                p.playerImpactPlayed==2 && AkSoundEngine.X[0]==7 && AkSoundEngine.X[1]==6,"generation wrap, reset only one seat and its clock");
            AkSoundEngine.Reset(); p=New(true,1);
            // Seed each receiver clock independently. Exactly 500 ms survives, 501 ms expires.
            p.Put(0,1,1,1,900,1,"Fire"); p.Put(2,1,1,1,1100,2,"Fire"); p.Tick();
            Time.unscaledTime=1.5f; p.Put(0,1,2,1,900,3,"Fire"); p.Put(2,1,2,1,1100,4,"Fire"); p.Tick();
            Check(p.playerImpactPlayed==4 && p.playerImpactRecvStale==0,"inclusive TTL, both offset signs");
            Time.unscaledTime=1.5011f; p.Put(0,1,3,1,900,5,"Fire"); p.Put(2,1,3,1,1100,6,"Fire"); p.Tick();
            Check(p.playerImpactPlayed==4 && p.playerImpactRecvStale==2,"501 ms expiry");
            p.Put(0,2,3,1,1,7,"Fire"); p.Tick(); Check(p.playerImpactPlayed==5,"new generation reanchors offset");
            // In generation 5 sample 8 sets the final offset (-250 ms); sample 9 (-1000 ms) must not change it.
            p=New(true,1);
            uint[] source={800,1100,1000,1000,1000,1000,1000,1250,2000};
            for (int i=0;i<source.Length;i++) p.Put(0,5,(uint)i+1,1,source[i],i,"Fire");
            p.Tick(); Check(p.playerImpactPlayed==9 && p.playerImpactRecvStale==0,"clock keeps minimum through sample eight, not nine");
            Time.unscaledTime=1.5f; p.Put(0,5,10,1,1250,10,"Fire"); p.Tick();
            Time.unscaledTime=1.5011f; p.Put(0,5,11,1,1250,11,"Fire"); p.Tick();
            Check(p.playerImpactPlayed==10 && p.playerImpactRecvStale==1,"TTL uses the fixed eighth-sample minimum");
        }
        static void CapacityAndBudget()
        {
            AkSoundEngine.Reset(); var p=New(true,1);
            for (ushort i=1;i<=129;i++) p.Put(0,1,9,i,1000,i,"Fire");
            for (ushort i=1;i<=129;i++) p.Put(2,1,9,i,1000,200+i,"Fire");
            Check(p.playerImpactRecv==258 && p.impactRuntime.playerImpactRecvCapacity==2,"each seat admits 128; oldest drops");
            for (int i=0;i<8;i++)
            {
                p.Tick();
                Check(p.playerImpactPlayed==32*(i+1),"global 32-success budget tick "+i);
            }
            Check(AkSoundEngine.X[0]==2 && AkSoundEngine.X[127]==129 && AkSoundEngine.X[128]==202 && AkSoundEngine.X[255]==329,"slot order and FIFO after capacity");
            Check(AkSoundEngine.Registrations==8 && p.playerImpactEmitters.Length==8 && AkSoundEngine.Coordinates && AkSoundEngine.Guarded && PlayDepth==0,
                "eight registered emitters / native coordinates / playback-depth guard");
            for (int i=0;i<AkSoundEngine.Calls.Count;i++)
                if (!ObjectRef(AkSoundEngine.Calls[i],p.playerImpactEmitters[i%8])) throw new Exception("emitter rotation "+i);
            Check(AkSoundEngine.Calls.Count==256,"256 round-robin callbacks");
            p=New(true,1);
            for (uint i=1;i<=64;i++) p.Put(0,1,i,1,1000,i,"Fire");
            p.Put(2,1,1,1,1000,99,"Fire"); p.Put(0,1,1,1,1000,1,"Fire");
            Check(p.playerImpactRecv==65 && p.playerImpactRecvDup==1,"64 distinct ids remembered per seat");
            p.Put(0,1,65,1,1000,65,"Fire"); p.Put(0,1,64,1,1000,64,"Fire"); p.Put(0,1,1,1,1000,1,"Fire"); p.Put(2,1,1,1,1000,1,"Fire");
            Check(p.playerImpactRecv==67 && p.playerImpactRecvDup==3,"65th evicts only oldest on that seat");

            AkSoundEngine.Reset(); p=New(true,1);
            p.Put(0,1,1,1,1000,1,"Fire"); p.Tick();
            Time.unscaledTime=2f;
            p.Put(0,1,2,1,1000,2,"Fire"); p.Put(0,1,3,1,2000,3,"Throw");
            for (uint i=4;i<=23;i++) p.Put(0,1,i,1,2000,i,"Fire");
            for (uint i=24;i<=43;i++) p.Put(2,1,i,1,2000,i,"Fire");
            p.Tick();
            Check(p.playerImpactPlayed==33 && p.playerImpactRecvStale==1 && p.impactRuntime.playerImpactPlayFailures==1 &&
                AkSoundEngine.X[AkSoundEngine.X.Count-1]==35 && PlayDepth==0,"stale and failed posts do not consume budget; two slots share one budget");
            p.Tick(); Check(p.playerImpactPlayed==41 && AkSoundEngine.X[AkSoundEngine.X.Count-1]==43,"remainder played next tick");
            AkSoundEngine.Reset(); p=New(true,1); AkSoundEngine.RejectRegister=true;
            p.Put(0,1,1,1,1000,1,"Fire"); p.Tick();
            Check(p.playerImpactPlayed==0 && p.impactRuntime.playerImpactPlayFailures==1 &&
                AkSoundEngine.Registrations==9 && p.impactRuntime.playerImpactEmitterPoolExhausted==10,"registration failures and single-slot retry");
            AkSoundEngine.RejectRegister=false; AkSoundEngine.BadPosition=true;
            p.Put(0,1,2,1,1000,2,"Fire"); p.Tick();
            Check(p.playerImpactPlayed==0 && p.impactRuntime.playerImpactPlayFailures==2 && AkSoundEngine.Calls.Count==0,"bad Wwise position does not post");
            AkSoundEngine.BadPosition=false; p.Put(0,1,3,1,1000,3,"Fire"); p.Tick();
            Check(p.playerImpactPlayed==1 && AkSoundEngine.Registrations==11,"missing emitter retried on next slot");
            var emitter=p.playerImpactEmitters[2]; p.MarkOwnedAudioEmitterRegistered(emitter,false);
            Check(!emitter.GetComponent<OwnedAudioEmitter>().registered,"playback marker dispatch false");
            p.MarkOwnedAudioEmitterRegistered(emitter,true);
            Check(emitter.GetComponent<OwnedAudioEmitter>().registered,"playback marker dispatch true");
        }
        static void ScopeAndSend()
        {
            AkSoundEngine.Reset(); var p=New(true,1);
            for (int i=0;i<4;i++)
            {
                p.Put(0,100,9,1,1000,4,"Fire");
                p.Put(3,100,9,1,1000,6,"Fire");
                p.playerImpactSendQueue.Enqueue(new PlayerImpactPending{shotId=1,token="Fire",enqueuedAt=1f});
                if(i==0) p.sessionEpoch++; else if(i==1) p.wireSessionId=Guid.NewGuid(); else if(i==2) p.myFloor++; else p.mySlot=2;
                p.Tick();
                Check(p.playerImpactPlayed==0 && p.impactRuntime.playerImpactFrameDrops==(i+1)*2 &&
                    p.impactCaptureTail.playerImpactSendOriginChange==i+1 && p.sent.Count==0,"scope drops before playback and send "+i);
            }
            p.Put(0,1,9,1,10,3,"Fire"); p.Tick(); Check(p.playerImpactPlayed==1 && p.playerImpactRecvOldBinding==0,"session accepts older generation/ordinal after reset");
            var pool=p.playerImpactEmitters[0];
            p.Put(0,1,9,2,10,4,"Fire"); p.mySlot=0; p.Tick();
            Check(!p.impactRuntime.playerImpactRuntimeActive && p.playerImpactPlayed==1 && ObjectRef(pool,p.playerImpactEmitters[0]),"unbound client clears backlog, retains pool");
            p.mySlot=1; p.Tick(); p.Put(0,2,1,1,5,5,"Fire"); p.sessionStarted=false; p.Tick();
            Check(!p.impactRuntime.playerImpactRuntimeActive && !p.playerImpactOriginKnown && p.playerImpactPlayed==1,"stopped session clears receive and capture");
            long drops=p.impactRuntime.playerImpactFrameDrops; p.Tick();
            Check(p.impactRuntime.playerImpactFrameDrops==drops,"idle tick does not double-charge dropped records");
            p=New(true,1);
            for(int i=0;i<16;i++) p.playerImpactSendQueue.Enqueue(new PlayerImpactPending{shotId=(uint)i+1,ordinal=7,sourceMillis=1000,x=i,y=2,z=9,token="Fire",enqueuedAt=1f});
            p.Tick(); Check(p.sent.Count==1 && p.sent[0].Length==1092 && p.playerImpactSent==15 && p.playerImpactSendQueue.Count==1,"15 records maximum per send tick");
            p.Tick(); Check(p.sent.Count==2 && p.sent[1].Length==84 && p.playerImpactSent==16 && p.impactRuntime.playerImpactBytes==1176 && p.playerImpactPackets==2,"remaining record in next packet");
            PlayerImpactAudioPacket decoded;
            Check(PlayerImpactAudioWire.TryRead(p.sent[0],ProtocolRevision,out decoded) && decoded.ownerSlot==1 && decoded.generation==p.playerImpactGeneration &&
                decoded.records.Length==15 && decoded.records[14].ordinal==7 && decoded.records[14].x==14 && decoded.records[14].token=="Fire","outgoing payload matches capture");
            p.verboseLogs=true; p.Tick(); p.Tick();
            Check(p.logs.Count==1 && p.logs[0].Contains(" sent=16 recv=0 played=0 bytes=1176 packets=2 "),"same diagnostic schema / throttle");
            Time.unscaledTime=11f; p.Tick(); Check(p.logs.Count==2,"10 second diagnostic boundary");
        }
        public static int Main()
        {
            Ingress(); Generations(); CapacityAndBudget(); ScopeAndSend();
            Console.WriteLine("PASS W13-03 C#5 in-memory: "+checks+" checks; seat buffers 128/64, TTL 500/501ms, success budget 32, emitters 8; wire 0xC9 12+72n; no live playback");
            return 0;
        }
    }
}
'@
$files = @($domainPath, 'src/Presentation/EtgMultiplayerAuthoredAudioDelivery.cs', 'src/Networking/EtgMultiplayerAuthoredAudioPlayerImpactWire.cs',
    'src/Networking/EtgMultiplayerProjectileWire.cs', 'src/Gameplay/ItemsAndOther/Runtime/EtgMultiplayerOwnedAudioEmitter.cs') |
    ForEach-Object { Join-Path $root $_ }
Invoke-P2Fixture $fixture $files 'EtgMultiplayer.EtgMultiplayerPlugin'

# The legacy entry uses two pre-move src/ paths and writes build/ files. Reuse its entire
# original C# comparison program unchanged, with the current Networking/ inputs, in memory.
$legacy = Join-Path $PSScriptRoot '../Gameplay/test_player_impact_encode.ps1'
$errors = $null; $tokens = $null
$ast = [Management.Automation.Language.Parser]::ParseFile($legacy,[ref]$tokens,[ref]$errors)
if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
$probe = One ($ast.FindAll({ param($node)
    $node -is [Management.Automation.Language.StringConstantExpressionAst] -and $node.Value -clike '*static class Probe*'
},$true)) 'original encode comparison'
$program = $probe.Value
foreach ($leaf in 'EtgMultiplayerProjectileWire.cs','EtgMultiplayerAuthoredAudioPlayerImpactWire.cs') {
    $before = git -C $root show "1afbc7a7:src/$leaf"
    if ($LASTEXITCODE -ne 0) { throw "Missing legacy baseline: $leaf" }
    $current = [IO.File]::ReadAllText((Join-Path $root "src/Networking/$leaf"))
    $both = "namespace Before { "+[Environment]::NewLine+($before -join [Environment]::NewLine)+[Environment]::NewLine+
        "} namespace After { "+[Environment]::NewLine+$current+[Environment]::NewLine+"}"
    $program += [Environment]::NewLine + $both.Replace('BitConverter.GetBytes(', 'Probe.GetBytes(')
}
Invoke-P2Fixture $program @() 'Probe'
