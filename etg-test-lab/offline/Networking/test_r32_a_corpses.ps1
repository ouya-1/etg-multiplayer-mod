#requires -Version 7.0
# Real corpse code, world envelope, both 402 shape gates and UDP loss decision.
# R29 supplies only C# fixture declarations/helpers. No PowerShell from that file runs.
param([switch]$InMemory)
$ErrorActionPreference='Stop'
$root=([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
function Plain($path) {
    for ($p=Get-Item -LiteralPath $path -Force; $p;) {
        if ($p.LinkType -or ($p.Attributes -band [IO.FileAttributes]::ReparsePoint)) {throw "Link: $path"}
        if ($p.PSIsContainer) {$p=$p.Parent} else {$p=$p.Directory}
    }
}
Plain $PSCommandPath
$sourceFiles = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Recurse -File -Force)
function Unit($name) {
    $leaf = "EtgMultiplayer$name.cs"
    $found = $sourceFiles.Where({ $_.Name -ieq $leaf })
    if ($found.Count -ne 1) { throw "Expected one $leaf under src, found $($found.Count)" }
    $p = $found[0].FullName
    Plain $p
    $p
}
function Source($file) {
    Plain $file
    [IO.File]::ReadAllText($file).Replace([string][char]13,'')
}
function Span($s,$first,$after) {
    $a=$s.IndexOf($first,[StringComparison]::Ordinal)
    if ($a -lt 0) {throw "Missing: $first"}
    $b=$s.IndexOf($after,$a+$first.Length,[StringComparison]::Ordinal)
    if ($b -lt 0) {throw "Missing: $after"}
    $s.Substring($a,$b-$a)
}
function Member($s,$prefix) {
    $m=[regex]::Matches($s,'(?ms)^        '+[regex]::Escape($prefix)+'.*?^        \}$')
    if ($m.Count -ne 1) {throw "Missing or ambiguous: $prefix"}
    $m[0].Value
}
$units=@(foreach($name in 'Corpses','EnemyReplicaRecoveryCore','ProjectileWire','Transport','UdpTransport','TransportPolicy','Protocol','ReliableStream'){Unit $name})
$world=Source (Unit World)
$vfx=Source (Unit EnemyVfx)
$fixture=Source (Join-Path $PSScriptRoot 'test_r29_c_corpses.ps1')
$stubs=(Span $fixture 'using System;' '    const string DeathFxDisplacerGuid').
    Replace('const int MaxPeers=', 'internal const int MaxPeers=').
    Replace('class Peer {', 'internal sealed class Peer {')
# Reuse the genuine per-plugin state, port and entry forwarding. The old R29
# boundary doubles above stand in only for native death hooks, not delivery.
$native=Source (Unit NativeCorpseCapture)
$ownerStart=$native.IndexOf('        internal const byte MsgCorpseState =',[StringComparison]::Ordinal)
$ownerEnd=$native.LastIndexOf('    }',[StringComparison]::Ordinal)
if ($ownerStart -lt 0 -or $ownerEnd -le $ownerStart) {throw 'Missing native corpse delivery host'}
$deliveryHost=$native.Substring($ownerStart,$ownerEnd-$ownerStart)
if ($deliveryHost -cnotmatch 'internal sealed class CorpsePort' -or $deliveryHost -cnotmatch 'internal sealed class CorpseDelivery') {
    throw 'Expected distinct production corpse port and delivery types'
}
. (Join-Path $PSScriptRoot '../../contracts/PacketDomainProjection.ps1')
$idx=New-PacketDomainIndex
$entry=Get-PacketEntryMembers $idx
$whole=$entry.Whole.Source.Replace([string][char]13,'')
$worldBridge=''
$policyProjection=''
if ($whole -cmatch 'case MsgCorpseRemove:') {
    $fullCases=Span $whole '                case MsgCorpseRemove:' '                case MsgEnemyStatus:'
    $rangeCases=Span (Source (Unit SimplePacketRange)) '                case MsgCorpseRemove:' '                case MsgCorpseBlastFx:'
} elseif ($idx.Compilation.GetTypeByMetadataName('EtgMultiplayer.WorldPacketShapePolicy')) {
    $method=Get-PacketDomainValidator $idx B05
    $cases=@(Get-PacketOuterCases $idx $method | Where-Object Opcode -in 0x87,0x88,0x89)
    if (($cases.Opcode | Sort-Object -Unique) -join ',' -cne '135,136,137' -or $cases.Count -ne 3) {throw 'Expected each corpse opcode exactly once'}
    $switch=$cases[0].Section.Parent
    $default=@($switch.Sections | Where-Object {$_.Labels[0] -is [Microsoft.CodeAnalysis.CSharp.Syntax.DefaultSwitchLabelSyntax]})
    if ($default.Count -ne 1) {throw 'Expected actual unowned-opcode branch'}
    $first=$switch.OpenBraceToken.Span.End-$method.Node.SpanStart
    $last=$switch.CloseBraceToken.SpanStart-$method.Node.SpanStart
    $sections=(@($cases | ForEach-Object {$_.Section.ToString()}) + $default[0].ToString()) -join [Environment]::NewLine
    $policy=$method.Source.Substring(0,$first)+[Environment]::NewLine+$sections+[Environment]::NewLine+$method.Source.Substring($last)
    $p='EtgMultiplayer.EtgMultiplayerPlugin'
    $worldBridge=@(
        'internal static class WorldPacketAccess {'
        foreach ($name in 'MsgCorpseState','MsgCorpseRemove','MsgCorpseKick','CorpseMaxRecordsPerPacket','CorpseRecordSize','CorpseRemovalMaxPerPacket','CorpseKickRecordSize') {
            (Get-TestMember -Index $idx -TypeName ($p+'+WorldPacketAccess') -Kind Field -Name $name).Source
        }
        '}'
    ) -join [Environment]::NewLine
    $policyProjection=@(
        'namespace EtgMultiplayer {'
        $method.Node.Parent.Parent.Usings.ToString()
        (Get-TestMember -Index $idx -Id 'T:EtgMultiplayer.PacketEntry').Source
        'internal static class WorldPacketShapePolicy {'
        $policy
        '} internal static class PacketInput {'
        (Get-TestMember -Index $idx -TypeName 'EtgMultiplayer.PacketInput' -Kind Method -Name Slice).Source
        '} }'
    ) -join [Environment]::NewLine
    $units+=Unit PacketSlice
    $labels='case MsgCorpseState: case MsgCorpseRemove: case MsgCorpseKick:'
    $fullCases=$labels+'bool ok; return WorldPacketShapePolicy.TryValidate(data,0,data.Length,data[4],PacketEntry.Whole,out ok) && ok;'
    $rangeCases=$labels+'return WorldPacketShapePolicy.TryValidate(data,offset,length,data[offset+4],PacketEntry.Slice,out valid);'
} else {
    $cases=@(Get-PacketOuterCases $idx (Get-PacketDomainValidator $idx B05) | Where-Object Opcode -in 0x87,0x88,0x89)
    if ($cases.Count -ne 3) {throw 'Expected actual World corpse branches'}
    $rangeCases=($cases | ForEach-Object {$_.Section.ToString()}) -join [Environment]::NewLine
    $fullCases='case MsgCorpseState: case MsgCorpseRemove: case MsgCorpseKick: bool ok; return Range(data,0,data.Length,out ok) && ok;'
}
$code=@(
    $stubs.Replace('public static float unscaledTime;', 'public static float unscaledTime,realtimeSinceStartup;')
    $deliveryHost
    $worldBridge
    Member $world 'private byte[] WrapWithScope('
    Member $world 'private byte[] WrapWorldPacket('
    Member $world 'private bool IsWorldSessionEnvelopeReady('
    Member $world 'private ushort CurrentWorldFloor('
    Member $world 'private SendResult TrySendWorldPacketToPeer('
    Member $vfx 'private sealed class EnemyVfxDyingBody'
    Member $vfx 'private AIActor EnemyVfxDyingBodyFor('
    Span $fixture '    static int checks,failures;' '    static void Delivery(){'
@'
    static bool Full(byte[] data){
        switch(data[4]){
'@
    $fullCases
@'
        default:return false;}
    }
    static bool Range(byte[] data,int offset,int length,out bool valid){
        int count=data[offset+6]; byte revision=data[offset+7]; valid=false;
        switch(data[offset+4]){
'@
    $rangeCases
@'
        default:return false;}
    }

    // The same corpse frame must have the same admission when viewed through an envelope.
    static void Shape(byte[] packet,bool expected){
        byte[] wrapped=new byte[packet.Length+7];
        Buffer.BlockCopy(packet,0,wrapped,3,packet.Length);
        bool valid;
        Check(Full(packet)==expected,"whole corpse shape "+packet[4]);
        Check(Range(wrapped,3,packet.Length,out valid)&&valid==expected,"sliced corpse shape "+packet[4]);
    }
    static void Shapes(){
        foreach(byte opcode in new byte[]{MsgCorpseState,MsgCorpseRemove,MsgCorpseKick}){
            int width=opcode==MsgCorpseRemove?2:6;
            int limit=opcode==MsgCorpseState?60:opcode==MsgCorpseRemove?120:30;
            byte[] p=new byte[8+limit*width];
            ProjectileWire.WriteUInt32(p,0,WireProtocol.Magic);
            p[4]=opcode;p[6]=(byte)limit;p[7]=WireProtocol.Revision;
            Shape(p,true);
            p[7]--;Shape(p,false);p[7]++;
            Array.Resize(ref p,p.Length+1);Shape(p,false);
            Array.Resize(ref p,8+(limit+1)*width);p[6]++;Shape(p,false);
        }
    }

    static UdpTransport drop;
    static PeerHandle destination=new PeerHandle{id=16,endpoint=new System.Net.IPEndPoint(System.Net.IPAddress.None,0)};
    readonly EnemyReplicaRecoveryCore enemyReplicaRecovery = new EnemyReplicaRecoveryCore();
    uint currentEnvelopeBinding;
    sealed class Link {
        public EtgMultiplayerPlugin remote;
        public SendResult result;
        public int lost,offers,kicks,queries,states,rows,legacy,tagged,firstRows;
        public byte[] lastPacket;
        public readonly byte[][] buffers=new byte[WireProtocol.MaxInnerPayload+1][];
        public readonly int[] hits=new int[128];
    }
    readonly Link[] links=new Link[17];
    Link Attach(int slot,EtgMultiplayerPlugin client){
        PeerHandle key=new PeerHandle{id=slot};
        peers[key]=new Peer{assignedSlot=slot,originBinding=client==null?(uint)slot:client.LocalOriginBinding(),connectionGeneration=1};
        if(client!=null)client.links[16]=new Link{remote=this};
        return links[slot]=new Link{remote=client};
    }
    bool BroadcastWorldPacket(byte[] data){return data[4]==MsgCorpseRemove;}
    SendResult TrySendTo(byte[] packet,PeerHandle target){
        WireEnvelope e;string reason;
        if(!EnvelopeCodec.TryRead(packet,packet.Length,out e,out reason)||e.Scope!=WireProtocol.ScopeFloor
            ||e.Floor!=CurrentWorldFloor()||e.SessionEpoch!=sessionEpoch||e.WireSessionId!=wireSessionId
            ||e.OriginBindingId!=LocalOriginBinding())throw new Exception("bad envelope "+reason);
        Link l=links[target.id];
        if(l==null)return SendResult.NotConnected;
        int n=e.InnerLength,o=e.InnerOffset;
        // Ignore the extra echo offer without overwriting the retained base offer.
        if(n==8&&packet[o+4]==0x89&&packet[o+5]==(mySlot|128)&&packet[o+6]==0)return SendResult.Sent;
        byte[] inner=l.buffers[n];
        if(inner==null)inner=l.buffers[n]=new byte[n];
        Buffer.BlockCopy(packet,o,inner,0,n);
        bool valid;
        if(!Range(packet,o,n,out valid)||!valid||!Full(inner)||BitConverter.ToUInt32(inner,0)!=WireProtocol.Magic)throw new Exception("shape");
        l.lastPacket=inner;
        int count=inner[6];
        bool state=inner[4]==0x87;
        if(state){
            int first=inner[5];
            if(first>1||count<=first||count>60||(first==1&&BitConverter.ToUInt16(inner,8)!=e.Floor))
                throw new Exception("state metadata");
            if(++l.states==1)l.firstRows=count-first;
            if(first==1)l.tagged++;else l.legacy++;
            l.rows+=count-first;
            for(int i=first;i<count;i++){
                int id=BitConverter.ToUInt16(inner,8+6*i);
                if(id<l.hits.Length)l.hits[id]++;
            }
        }else{
            if(inner[4]!=0x89||inner[5]!=mySlot||count>1)throw new Exception("input");
            if(count==0)l.offers++;
            else if(BitConverter.ToUInt32(inner,10)==0)l.queries++;
            else l.kicks++;
        }
        if(l.result!=SendResult.Sent&&l.result!=SendResult.BufferConsumed)return l.result;
        if(l.lost>0){
            l.lost--;
            return drop.TrySend(destination,default(TransportSendPolicy),packet,0,packet.Length);
        }
        if(l.remote!=null){
            l.remote.currentEnvelopeBinding=e.OriginBindingId;
            if(state)l.remote.HandleCorpseState(inner);else l.remote.HandleCorpseKick(inner,l.remote.peers[new PeerHandle{id=mySlot}]);
        }
        return l.result;
    }

    static void Negotiation(){
        EtgMultiplayerPlugin h=Host(),c=new EtgMultiplayerPlugin();
        Link fresh=h.Attach(1,c),old=h.Attach(2,null),up=c.links[16];
        for(ushort id=0;id<120;id++)h.Bind(id,id);
        up.lost=1;c.Tick(1);h.Tick(4);
        Check(up.offers==1&&fresh.legacy==6&&fresh.rows==360,"first offer lost, legacy still delivered");
        c.Tick(2);h.Tick(4);
        Check(up.offers==2&&fresh.tagged==9&&fresh.rows==720&&c.corpseStamps.Count==120,"re-offer refreshes all 59+59+2");
        Check(old.firstRows==60&&old.states==6&&old.legacy==6&&old.rows==360,"old 402 peer keeps 60+60 without repeat flood");
        for(int i=0;i<120;i++)Check(fresh.hits[i]==6&&old.hits[i]==3,"all ids, no metadata as entity");
        h.currentEnvelopeBinding=92;
        h.HandleCorpseKick(up.lastPacket,h.peers[new PeerHandle{id=1}]);h.Tick(4);
        Check(fresh.states==15,"duplicate offer does not wake quiet bodies");
        Peer peer=h.peers[new PeerHandle{id=1}];
        peer.connectionGeneration++;fresh.remote=null;h.Tick(4);
        Check(fresh.legacy==12&&!h.corpseDeliveries[1].sequenced,"reused slot starts legacy");
        peer.originBinding++;h.HandleCorpseKick(up.lastPacket,h.peers[new PeerHandle{id=1}]);h.Tick(4);
        Check(!h.corpseDeliveries[1].sequenced&&fresh.legacy==18,"old binding cannot upgrade replacement");
        h.currentEnvelopeBinding=peer.originBinding;h.HandleCorpseKick(up.lastPacket,h.peers[new PeerHandle{id=1}]);h.Tick(4);
        Check(fresh.tagged==18&&old.tagged==0,"matched origin only");
        h.ResetCorpseState("floor");
        Check(!h.corpseDeliveries[1].sequenced&&h.corpseDeliveries[1].last.Count==0,"reset capability");
        c=new EtgMultiplayerPlugin();up=c.links[16]=new Link();
        GameObject legacy=new GameObject();c.RegisterCorpseFollower(0,legacy);
        for(short k=0;k<80;k++){c.HandleCorpseState(State(0,k,3));c.Tick(1);}
        Check(Near(legacy.transform.position.x,7.9f)&&up.offers==3&&up.kicks==0,"old host fallback, bounded offers");
        h=Host();c=new EtgMultiplayerPlugin();fresh=h.Attach(1,c);up=c.links[16];
        up.result=SendResult.WouldBlock;c.Tick(18);
        Check(up.offers>=3&&h.corpseDeliveries[1]==null,"local refusal is not an offer receipt");
        up.result=SendResult.Sent;c.Tick(6);h.Bind(0,2);h.Tick(4);
        Check(fresh.tagged==3&&fresh.legacy==0,"first successful offer after local backpressure");
    }

    static byte[] Tagged(ushort id,short x,uint sequence,ushort floor){
        byte[] p=new byte[20];byte[] source=State(id,x,7);
        Buffer.BlockCopy(source,0,p,0,8);p[5]=1;p[6]=2;
        ProjectileWire.WriteUInt16(p,8,floor);ProjectileWire.WriteUInt32(p,10,sequence);
        Buffer.BlockCopy(source,8,p,14,6);return p;
    }
    static void Order(){
        EtgMultiplayerPlugin h=Host(),c=new EtgMultiplayerPlugin();
        Link down=h.Attach(1,c);c.Tick(1);
        AIActor dying=new AIActor(),replica=new AIActor();
        dying.transform.position=new Vector3(-3,4,2);h.Dying(0,dying);
        h.TickCorpseSync(.01f);
        byte[] delayed=(byte[])down.lastPacket.Clone();
        c.Dying(0,replica);c.ReplayPendingDyingPosition(0);
        Check(Near(replica.transform.position.x,-3),"pending replay on dying actor");
        h.Bind(0,8.2f);h.Tick(5);
        float until=c.pendingCorpsePositions[0].until;
        byte[] final=(byte[])down.lastPacket.Clone();
        c.HandleCorpseState(delayed);c.HandleCorpseState(final);c.HandleCorpseState(State(0,-50,9));
        Check(Near(replica.transform.position.x,8.2f)&&Near(c.pendingCorpsePositions[0].at.x,8.2f)
            &&c.pendingCorpsePositions[0].until==until,"older, duplicate and legacy cannot replace pending or extend TTL");
        GameObject body=new GameObject();c.RegisterCorpseFollower(0,body);
        c.HandleCorpseState(delayed);c.HandleCorpseState(final);
        Check(Near(body.transform.position.x,8.2f)&&body.debris.clears==1&&c.pendingCorpsePositions.Count==0,"bound handoff retains watermark");
        c.HandleCorpseState(Tagged(65535,15,1,5));
        Check(Near(c.pendingCorpsePositions[65535].at.x,1.5f),"independent lower sequence on id 65535");
        c.HandleCorpseState(Tagged(1,10,uint.MaxValue,5));c.HandleCorpseState(Tagged(1,20,0,5));
        c.HandleCorpseState(Tagged(1,-10,uint.MaxValue,5));
        Check(Near(c.pendingCorpsePositions[1].at.x,2),"uint wrap and stale predecessor");
        c.HandleCorpseState(Tagged(1,30,50000,5));c.HandleCorpseState(Tagged(1,0,100,5));
        Check(Near(c.pendingCorpsePositions[1].at.x,3),"long sequence gap");
        Time.unscaledTime+=8.5f;c.Tick(1);c.HandleCorpseState(Tagged(1,10,49999,5));
        Check(!c.pendingCorpsePositions.ContainsKey(1),"pending timeout cannot resurrect older packet");
        c.myFloor=6;c.HandleCorpseState(Tagged(1,31,1,6));c.HandleCorpseState(Tagged(1,77,50001,5));
        Check(Near(c.pendingCorpsePositions[1].at.x,3.1f),"new floor lower sequence, delayed prior floor");
        c.HandleCorpseRemove(Removal(1));c.HandleCorpseState(Tagged(1,12,1,6));
        Check(!c.pendingCorpsePositions.ContainsKey(1),"remove does not admit old duplicate");
        c.ResetCorpseState("session");c.HandleCorpseState(Tagged(1,40,1,6));
        Check(Near(c.pendingCorpsePositions[1].at.x,4),"session restart clears watermark");
    }

    static void Loss(){
        EtgMultiplayerPlugin h=Host(),c=new EtgMultiplayerPlugin();
        Link down=h.Attach(1,c),other=h.Attach(2,null),up=c.links[16];
        GameObject hostBody=h.Bind(0,1),copy=new GameObject();
        h.Bind(65535,6);c.RegisterCorpseFollower(0,copy);
        c.Tick(1);h.Tick(6);
        Check(down.states==3&&down.rows==6&&other.states==3&&Near(copy.transform.position.x,1),"initial plus two exhausted");
        byte[] stale=(byte[])down.lastPacket.Clone();
        Time.unscaledTime+=.5f;copy.transform.position=new Vector3(1.5f,0,0);c.TickCorpseSync(.025f);
        up.lost=1;Time.unscaledTime+=.3f;c.TickCorpseSync(.3f);
        Check(up.kicks==1&&c.corpseKicksReported==1&&hostBody.debris.applies==0&&c.corpseRefreshAt.Count==1,"UDP accepted but lost peak");
        c.HandleCorpseState(stale);Time.unscaledTime+=.4f;c.TickCorpseSync(.4f);
        Check(up.queries==0&&c.corpseRefreshAt.Count==1&&Near(copy.transform.position.x,1.5f),"old packet does not acknowledge or cancel");
        up.lost=1;Time.unscaledTime+=.15f;c.TickCorpseSync(.15f);h.Tick(2);
        Check(up.queries==1&&down.states==3,"lost first position query");
        Time.unscaledTime+=.4f;c.TickCorpseSync(.4f);
        Check(up.queries==2&&!h.corpseDeliveries[1].last.ContainsKey(0)&&h.corpseDeliveries[1].last.ContainsKey(65535),"only requested id is dirty");
        down.result=SendResult.WouldBlock;h.Tick(1);
        Check(!h.corpseDeliveries[1].last.ContainsKey(0),"local refusal cannot commit correction");
        down.result=SendResult.Sent;down.lost=1;h.Tick(1);
        Check(c.corpseRefreshAt.Count==1,"first correction lost in transit");
        h.Tick(5);c.Tick(7);
        Check(up.kicks==1&&up.queries==2&&down.states==7&&other.states==3&&hostBody.debris.applies==0
            &&Near(copy.transform.position.x,1)&&c.corpseRefreshAt.Count==0,"authoritative snap, no duplicate impulse or peer-wide replay");
        up.result=SendResult.BufferConsumed;copy.transform.position=new Vector3(1.5f,0,0);
        Time.unscaledTime+=.5f;c.TickCorpseSync(.5f);
        Check(up.kicks==2&&hostBody.debris.applies==1&&c.corpseRefreshAt.Count==1,"slow push consumed once");
        hostBody.transform.position=new Vector3(2.5f,0,0);down.lost=3;h.Tick(5);
        Check(Near(copy.transform.position.x,1.5f),"entire return sequence lost");
        Time.unscaledTime+=.1f;c.TickCorpseSync(.1f);h.Tick(1);
        float changedAt=Time.unscaledTime;
        CorpseRefresh refresh;
        Check(up.kicks==2&&up.queries==3&&hostBody.debris.applies==1&&Near(copy.transform.position.x,2.5f)
            &&c.corpseRefreshAt.TryGetValue(0,out refresh)&&!refresh.legacyQueried&&Near(refresh.at.x,2.5f)
            &&Near(refresh.due,changedAt+.5f),"changed correction starts a new quiet wait");
        h.Tick(4);
        Time.unscaledTime=changedAt+.49f;c.TickCorpseSync(.09f);
        Check(up.queries==3&&c.corpseRefreshAt.TryGetValue(0,out refresh)&&!refresh.legacyQueried
            &&Near(refresh.due,changedAt+.5f),"equal repeats neither settle nor postpone the quiet query");
        Time.unscaledTime=changedAt+.5f;c.TickCorpseSync(.01f);
        Check(up.queries==4&&c.corpseRefreshAt.TryGetValue(0,out refresh)&&refresh.legacyQueried
            &&!h.corpseDeliveries[1].last.ContainsKey(0)&&h.corpseDeliveries[1].last.ContainsKey(65535),
            "at 0.5s query only the moved body and wait for its echo");
        h.Tick(1);
        Check(c.corpseRefreshAt.Count==0&&Near(copy.transform.position.x,2.5f),"fresh equal echo settles the query");
        h.Tick(4);c.Tick(6);
        Check(up.kicks==2&&up.queries==4&&hostBody.debris.applies==1&&Near(copy.transform.position.x,2.5f)
            &&c.corpseRefreshAt.Count==0,"delivered push not re-applied past dedup period");
        up.lost=1;copy.transform.position=new Vector3(3,0,0);Time.unscaledTime+=.5f;c.TickCorpseSync(.5f);
        Time.unscaledTime+=8.25f;c.TickCorpseSync(8.25f);h.Tick(5);
        Check(up.queries==5&&Near(copy.transform.position.x,2.5f)&&hostBody.debris.applies==1,"long frame cannot swallow sole query");
        copy.transform.position=new Vector3(3,0,0);Time.unscaledTime+=.5f;c.TickCorpseSync(.5f);
        c.HandleCorpseRemove(Removal(0));c.Tick(10);
        Check(c.corpseRefreshAt.Count==0&&up.queries==5&&c.corpseFollowers.Count==0,"removal stops retries");
        c.RegisterCorpseFollower(0,copy);Time.unscaledTime+=.5f;copy.transform.position=new Vector3(3.5f,0,0);
        c.TickCorpseSync(.5f);c.sessionStarted=false;c.Tick(1);
        Check(c.corpseRefreshAt.Count==0&&c.corpseStamps.Count==0&&c.corpseFollowers.Count==0,"disconnect clears outstanding queries");
    }

    const int N=8192;
    static long Warm(){
        EtgMultiplayerPlugin h=Host(),c=new EtgMultiplayerPlugin();
        Link down=h.Attach(1,c),up=c.links[16];
        GameObject hostBody=h.Bind(7,0),copy=new GameObject();
        c.Tick(1);h.Tick(3);
        byte[] stale=(byte[])down.lastPacket.Clone();
        long begin=0;
        for(int i=-256;i<N;i++){
            if(i==0)begin=GC.GetAllocatedBytesForCurrentThread();
            Time.unscaledTime=(i+257)*4;
            float x=1+(i&1);
            hostBody.transform.position=new Vector3(x,0,0);
            h.Tick(3);
            c.HandleCorpseState(stale);
            c.RegisterCorpseFollower(7,copy);c.HandleCorpseState(stale);
            if(!Near(copy.transform.position.x,x))throw new Exception("warm registration");
            copy.transform.position=new Vector3(x+.5f,0,0);
            up.lost=1;Time.unscaledTime+=.5f;c.TickCorpseSync(.5f);
            c.HandleCorpseState(stale);
            Time.unscaledTime+=.625f;c.TickCorpseSync(.625f);
            h.Tick(3);c.HandleCorpseState(down.lastPacket);
            if(!Near(copy.transform.position.x,x)||c.corpseRefreshAt.Count!=0)throw new Exception("warm correction");
            c.ForgetCorpseFollower(7);
        }
        long bytes=GC.GetAllocatedBytesForCurrentThread()-begin;
        Check(up.kicks==N+256&&up.queries==N+256&&hostBody.debris.applies==0
            &&down.tagged==3+6*(N+256)&&copy.debris.clears==4*(N+256),"each measured iteration exercised lost kick, query, handoff and rejection");
        Check(bytes==0,"warm managed allocation");
        return bytes;
    }

    public static int Main(){
        Environment.SetEnvironmentVariable("ETGM_NET_LATENCY_MS","0");
        Environment.SetEnvironmentVariable("ETGM_NET_JITTER_MS","0");
        Environment.SetEnvironmentVariable("ETGM_NET_LOSS_PCT","100");
        Environment.SetEnvironmentVariable("ETGM_NET_SEED","32");
        drop=new UdpTransport();
        int port;System.Net.Sockets.SocketError error;string log;
        if(!drop.TryBind(0,1,out port,out error,out log))throw new Exception("stub initialization");
        UdpClient stub=drop.Client;
        Check(stub!=null&&WireProtocol.Revision==255&&WireProtocol.CompatibilityRevision==414&&CorpseStateSendLimit==60,"stub and protocol");
        Shapes();Negotiation();Order();Loss();
        long bytes=Warm();
        Check(drop.SendsAttempted>=N&&drop.SendsSent==0&&drop.SendsFailed==0,"actual 100% emulated UDP loss branch, no socket");
        drop.Dispose();
        Console.WriteLine("R32A {0} checks={1} failures={2} warm={3} allocatedBytes={4} wire={5} compat={6} emulatedLoss={7} nativeUnityExecution=false network=false",
            failures==0?"PASS":"FAIL",checks,failures,N,bytes,WireProtocol.Revision,WireProtocol.CompatibilityRevision,drop.SendsAttempted);
        return failures==0?0:1;
    }
}
    // A namespace-local stub shadows System.Net.Sockets.UdpClient in the adapter, with a
    // compile-time type check in Main. Not even a loopback socket is created.
    sealed class UdpClient {
        public System.Net.EndPoint LocalEndPoint {get;private set;}
        public UdpClient(int port){LocalEndPoint = new System.Net.IPEndPoint(System.Net.IPAddress.Any,port);}
        public UdpClient Client {get{return this;}}
        public int ReceiveBufferSize,SendBufferSize,Available;
        public int ReceiveFrom(byte[] b,ref System.Net.EndPoint endpoint){throw new Exception("no receive");}
        public void Send(byte[] b,int n,System.Net.IPEndPoint endpoint){throw new Exception("no send");}
        public void Close(){}
    }
}
'@
    $policyProjection
)
# Alternate runner for read-only worktrees. Keep the Framework csc/CLR gate available.
if ($InMemory) {
    . (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
    $sources = @(@{Path='Probe.cs'; Text=($code -join [Environment]::NewLine)}) + @(foreach ($path in $units) {
        @{Path=$path; Text=[IO.File]::ReadAllText($path)}
    })
    $compiler=(New-TestInputIndex -VirtualSource $sources).Compilation
    $framework=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $refs=[Microsoft.CodeAnalysis.MetadataReference[]]@(foreach ($name in 'mscorlib','System','System.Core') {
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $framework "$name.dll"))
    })
    $opts=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication).WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release)
    $stream=[IO.MemoryStream]::new()
    try {
        $emit=$compiler.WithAssemblyName('OfflineProbe_'+[guid]::NewGuid().ToString('N')).WithReferences($refs).WithOptions($opts).Emit($stream)
        if (!$emit.Success) {throw (($emit.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine)}
        $rc=[Reflection.Assembly]::Load($stream.ToArray()).EntryPoint.Invoke($null,@())
        if ($rc -ne 0) {throw "In-memory probe exit $rc"}
        'C# 5 / Framework references / CoreCLR in-memory; no temporary files'
    } finally { $stream.Dispose() }
    return
}
$fw=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$scratch=Join-Path $env:TEMP ('.r32a-'+[guid]::NewGuid().ToString('N'))
$oldTemp,$oldTmp=$env:TEMP,$env:TMP
$created=(New-Item -Path $scratch -ItemType Directory).CreationTimeUtc
try {
    Plain $scratch
    $env:TEMP=$env:TMP=$scratch
    $cs=Join-Path $scratch 'CorpseProbe.cs'
    $exe=Join-Path $scratch 'CorpseProbe.exe'
    [IO.File]::WriteAllText($cs,($code -join [Environment]::NewLine),[Text.UTF8Encoding]::new($true))
    Plain $cs
    & "$fw\csc.exe" /nologo /noconfig /target:exe /langversion:5 /optimize+ /codepage:65001 /nowarn:0649,0414,0169 /r:"$fw\System.dll" /r:"$fw\System.Core.dll" "/out:$exe" $cs @units
    if($LASTEXITCODE){throw "Framework C# 5 compile failed: $LASTEXITCODE"}
    Plain $exe
    & $exe
    if($LASTEXITCODE){throw "R32A failed: $LASTEXITCODE"}
} finally {
    $env:TEMP,$env:TMP=$oldTemp,$oldTmp
    Plain $scratch
    if((Get-Item -LiteralPath $scratch).CreationTimeUtc -ne $created){throw 'Scratch changed'}
    foreach($file in Get-ChildItem -LiteralPath $scratch -Force){
        if($file.Name -notin 'CorpseProbe.cs','CorpseProbe.exe'){throw "Unexpected artifact: $file"}
        Plain $file.FullName
        [IO.File]::Delete($file.FullName)
    }
    [IO.Directory]::Delete($scratch,$false)
}
