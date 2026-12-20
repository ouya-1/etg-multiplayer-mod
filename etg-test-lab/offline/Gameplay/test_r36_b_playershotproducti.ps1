#requires -Version 7.0
# Real 0x77/78 production, local sampling, 0x87/89 logic and envelopes. In-memory links only.
param([switch]$Baseline)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
function Plain($path) {
    for($p=Get-Item -LiteralPath $path -Force; $p;) {
        if($p.LinkType -or ($p.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Link: $path"}
        if($p.PSIsContainer){$p=$p.Parent}else{$p=$p.Directory}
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
function Read($path) {
    Plain $path
    [IO.File]::ReadAllText($path).Replace([string][char]13,'')
}
function Candidate($name) {
    if(!$Baseline){return Read (Unit $name)}
    $env:GIT_NO_LAZY_FETCH='1'
    $leaf = "EtgMultiplayer$name.cs"
    $paths = git --no-pager --no-optional-locks -c core.fsmonitor=false -c core.quotePath=false -C $root ls-tree -r --name-only HEAD -- src/
    if ($LASTEXITCODE) { throw 'Cannot list HEAD:src' }
    $found = @($paths | Where-Object { [IO.Path]::GetFileName($_) -ieq $leaf })
    if ($found.Count -ne 1) { throw "Expected one $leaf under HEAD:src, found $($found.Count)" }
    $s=git --no-pager --no-optional-locks -c core.fsmonitor=false -C $root show --no-ext-diff --no-textconv "HEAD:$($found[0])"
    if($LASTEXITCODE){throw "Cannot read HEAD: $name"}
    $s -join [char]10
}
function Slice($s,$a,$b) {
    $i=$s.IndexOf($a,[StringComparison]::Ordinal)
    if($i -lt 0){throw "Missing $a"}
    $j=$s.IndexOf($b,$i+$a.Length,[StringComparison]::Ordinal)
    if($j -lt 0){throw "Missing $b"}
    $s.Substring($i,$j-$i)
}
function Member($s,$prefix) {
    $m=[regex]::Matches($s,'(?ms)^        '+[regex]::Escape($prefix)+'.*?^        \}$')
    if($m.Count -ne 1){throw "Missing or ambiguous: $prefix"}
    $m[0].Value
}
function Probe($name,$code,$units) {
    $source=Join-Path $dir "$name.cs"
    $exe=Join-Path $dir "$name.exe"
    [IO.File]::WriteAllText($source,($code -join [Environment]::NewLine),[Text.UTF8Encoding]::new($true))
    Plain $source
    & "$fw\csc.exe" /nologo /noconfig /target:exe /langversion:5 /optimize+ /codepage:65001 /nowarn:0649,0414,0169 /r:"$fw\System.dll" /r:"$fw\System.Core.dll" "/out:$exe" $source @units
    if($LASTEXITCODE){throw "$name Framework C# 5 compile failed: $LASTEXITCODE"}
    Plain $exe
    & $exe
    if($LASTEXITCODE){$script:failed++}
}
# Borrow fixture C# text only; do not execute earlier runners.
$stub=Read (Join-Path $PSScriptRoot 'PlayerShotModelTests.cs')
$prior=Read (Join-Path $PSScriptRoot 'test_r31_b_playershots.ps1')
$mod=Read (Unit ModSendCoalesce)
$net=Read (Unit ProjectileNativeCapture)
$shots=Read (Unit PlayerShots)
$wire=Read (Unit Protocol)
$producer=Candidate PlayerShotProduction
$cs='using System.Text;' + [char]10 + (Slice $stub 'using System;' 'internal static class CompatShotShell')
$cs=$cs.Replace('public class Collection {','public class Collection { public int GetInstanceID() { return GetHashCode(); }')
$cs+=Slice $stub 'public enum ChannelId' 'private static bool ProjectileMatches('
$cs+=Slice $net 'private static bool ProjectileMatches(' 'private void RegisterHostProjectile('
$cs+=Slice $stub 'private static tk2dSprite CreateRocketSprite(' 'private SendResult TrySendTo('
$cs+=Slice $stub 'private void LogBoth(' 'private void Step('
$cs+=(Slice $mod 'private readonly Dictionary<PeerHandle, Peer> pendingTransportRecovery' ';')+';'
$cs+=Slice $shots 'private const byte MsgPlayerShots' 'private void InstallPlayerShotHooks('
$cs+=Slice $shots 'private static ulong PlayerShotKey(' 'private struct RemoteCasingTrigger'
$cs+=$shots.Substring($shots.IndexOf('private void RelayPlayerShotPacket('))
$cs+=Slice $wire 'namespace EtgMultiplayer' 'public struct WireSessionKey'
$cs+=(Slice $wire 'public struct WireEnvelope' 'public sealed class RemotePoseGate')+'}'+[char]10
$cs+=$producer.Substring($producer.IndexOf('namespace EtgMultiplayer'))+[char]10
$cs+='namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'
$cs+=Slice $prior 'const int Warm = 8192;' 'SendResult TrySendTo('
$cs+=Slice $prior 'static byte[] Pose(' 'void Expire('
$cs+=@'
    const int N=480, MaxGroups=30000;
    readonly byte[] end=Pose(1,1,1,true), full=new byte[PlayerShotProductionBatchCapacity];
    readonly int[] due=new int[MaxGroups], src=new int[MaxGroups], retry=new int[4];
    readonly int[,] copies=new int[4,MaxGroups];
    readonly PlayerShot[] replica=new PlayerShot[3*N];
    readonly int[] last=new int[3*N];
    readonly bool[] hidden=new bool[3*N];
    int frame, packets, rows, peak, worst, missed, groups, first, failedEnd, blocked, firstPose;
    void Enqueue(int slot) {
        int id=++groups;
        src[id]=slot;
        due[id]=frame;
        var peer=remotePlayers[slot];
        currentEnvelopeBinding=peer.originBinding;
        ProjectileWire.WriteUInt32(end,8,(uint)(100+id));
        ProjectileWire.WriteUInt32(end,16,currentEnvelopeBinding);
        ProjectileWire.WriteUInt32(end,20,SourceMillisNow());
        ProjectileWire.WriteUInt32(end,PlayerShotHeaderSize,(uint)id);
        RelayPlayerShotPacket(end,peer.handle,true);
    }
    SendResult TrySendTo(byte[] data,PeerHandle target) {
        int d=target.id-100;
        WireEnvelope e;string why;
        Require(EnvelopeCodec.TryRead(data,data.Length,out e,out why)&&++packets<=12&&data.Length<=1200
            &&d>=1&&d<=3&&e.SessionEpoch==sessionEpoch&&e.WireSessionId==wireSessionId&&e.Floor==4
            &&playerShotWindowScratch.Count<=256,"bad envelope or budget");
        int at=e.InnerOffset;
        if(data[at+4]==MsgPlayerShotEnds){
            int id=BitConverter.ToInt32(data,at+PlayerShotHeaderSize);
            Require(IsCompletePlayerShotPacket(data,true,at,e.InnerLength)&&data[at+6]==1
                &&src[id]==data[at+5]&&d!=src[id]&&BitConverter.ToInt32(data,at+8)==100+id
                &&e.OriginBindingId==remotePlayers[src[id]].originBinding,"wrong end group");
            if(d==blocked){failedEnd++;return SendResult.WouldBlock;}
            if(++copies[d,id]>1)retry[d]++;
            else first++;
            return SendResult.Sent;
        }
        if(firstPose==0)firstPose=d;
        int len=e.InnerLength;
        if(ShotRecordLayout.IsPacked(data,MsgPlayerShots)){
            Require(ShotRecordLayout.IsComplete(data,MsgPlayerShots),"packed length");
            ShotRecordLayout.ExpandInto(data,MsgPlayerShots,full);
            len=ShotRecordLayout.ExpandedLength(data,MsgPlayerShots);
        }else Buffer.BlockCopy(data,at,full,0,len);
        uint seq=BitConverter.ToUInt32(full,8), ms=BitConverter.ToUInt32(full,20);
        Require(IsCompletePlayerShotPacket(full,false,0,len)&&full[5]==0&&e.OriginBindingId==10
            &&seq!=0&&ms==SourceMillisNow(),"old pose");
        rows+=full[6];
        for(int i=0;i<full[6];i++){
            int off=PlayerShotHeaderSize+i*PlayerShotRecordSize;
            int id=BitConverter.ToInt32(full,off), ix=(d-1)*N+id-1;
            Require(id>=1&&id<=N&&last[ix]!=frame,"duplicate pose");
            if(last[ix]!=0)worst=Math.Max(worst,frame-last[ix]);
            last[ix]=frame;
            ReadPlayerShotFrame(full,off,replica[ix],seq,0,Time.unscaledTime,ms,SourceClock.ToSeconds(ms));
        }
        return SendResult.Sent;
    }
    void StepAt(int added){
        Time.unscaledTime=(float)(11.0+frame/20.0);
        Time.frameCount=++frame;
        packets=rows=firstPose=0;
        for(int j=0;j<added;j++)Enqueue(groups%3+1);
        TickPlayerShotProduction(.05f);
        peak=Math.Max(peak,packets);
        Require(rows<=240&&playerShotProductionSendFailures==0&&pendingTransportRecovery.Count==0,"send error");
        for(int i=0;i<last.Length;i++)
            if(last[i]!=0&&replica[i].frame.AdvanceSilence(.05f,frame)>.75f&&!hidden[i]){
                missed++;hidden[i]=true;
            }
    }
    static EtgMultiplayerPlugin Seed(){
        var p=Host();
        for(int i=0;i<3*N;i++)p.replica[i]=new PlayerShot{frame=new NetworkProjectile()};
        for(int i=1;i<=N;i++){
            if(i%120==1)Advance(.0625f);
            p.Capture(i);
        }
        Require(p.localPlayerShots.Count==N,"capture");
        for(int i=0;i<24;i++)p.StepAt(0);
        for(int i=0;i<3*N;i++)Require(p.last[i]!=0,"missing birth");
        return p;
    }
    static void Stream(int rate,int steps) {
        var p=Seed();
        // Cross the 4096-entry turnover of each independent source history before metering.
        for(int i=0;i<3*4200/rate;i++)p.StepAt(rate);
        long before=Alloc();
        for(int i=0;i<steps;i++)p.StepAt(rate);
        long bytes=Alloc()-before;
        int mature=0,repeated=0;
        for(int i=1;i<=p.groups;i++)
            if(p.frame-p.due[i]>21)
                for(int d=1;d<=3;d++)
                    if(d!=p.src[i]){mature++; if(p.copies[d,i]>=2)repeated++;}
        for(int i=0;i<p.last.Length;i++)p.worst=Math.Max(p.worst,p.frame-p.last[i]);
        Console.WriteLine("4P {0}x3 rate={1} n={2} worstMs={3} hidden={4} peak={5} first={6}/{7} retry={8}/{9}/{10} repeated={11}/{12} bytes={13}",
            N,rate,steps,p.worst*50,p.missed,p.peak,p.first,2*p.groups,p.retry[1],p.retry[2],p.retry[3],repeated,mature,bytes);
        Require(p.missed==0&&p.worst*50<=750&&p.first==2*p.groups&&p.peak==12,"lease or first send");
        Require(p.retry[1]>steps/4&&p.retry[2]>steps/4&&p.retry[3]>steps/4,"retries stalled");
        if(rate==1)Require(repeated==mature,"mature single-stream groups missed first retry");
        Require(bytes==0,"warm allocation");
    }
    static void Blocked(){
        var p=Seed();
        p.blocked=3;
        for(int i=0;i<32;i++)p.StepAt(2);
        Require(p.failedEnd<=32&&p.failedEnd>0&&p.retry[1]>0&&p.retry[2]>0,"failure not isolated");
        p.blocked=0;
        for(int i=0;i<80;i++)p.StepAt(1);
        Console.WriteLine("blocked attempts={0} first={1}/{2} worstMs={3} hidden={4}",p.failedEnd,p.first,2*p.groups,p.worst*50,p.missed);
        Require(p.first==2*p.groups&&p.retry[3]>0&&p.missed==0,"drain or lease");
    }
    static void Oldest(){
        var p=Seed();
        foreach(var e in p.playerShotProduction.Values){
            for(int j=0;j<3;j++){
                var t=e.GetTarget(j);
                t.nextFrameAt=0;
                if(t.slot==3)t.lastFrameSentAt=Time.unscaledTime-.65f;
                else t.birthSent=false;
                e.SetTarget(j,t);
            }
        }
        p.StepAt(1);
        Require(p.firstPose==3,"old success behind new births");
    }
    public static int Main(){
        Require(PlayerShotSendBudget==12&&MaxPeers==3&&WireProtocol.Revision==255&&WireProtocol.CompatibilityRevision==403,"contract");
        Case("continuous distinct end sequences",delegate{Stream(1,Warm);});
        Case("two distinct end sequences/tick",delegate{Stream(2,512);});
        Case("isolated blocked destination",Blocked);
        Case("oldest renewal before births",Oldest);
        Console.WriteLine("R36B shots checks={0} failures={1}",checks,failures);
        return failures==0?0:1;
    }
} }
'@
$world=Read (Unit World)
$vfx=Read (Unit EnemyVfx)
$f=Read (Join-Path $PSScriptRoot '../Networking/test_r29_c_corpses.ps1')
$r34=Read (Join-Path $PSScriptRoot '../Networking/test_r34_b_corpses.ps1')
$body=@(
    Slice $f 'using System;' '    const string DeathFxDisplacerGuid'
    Member $world 'private byte[] WrapWithScope('
    Member $world 'private byte[] WrapWorldPacket('
    Member $world 'private bool IsWorldSessionEnvelopeReady('
    Member $world 'private ushort CurrentWorldFloor('
    Member $world 'private SendResult TrySendWorldPacketToPeer('
    Member $vfx 'private sealed class EnemyVfxDyingBody'
    Member $vfx 'private AIActor EnemyVfxDyingBodyFor('
    Slice $f '    static int checks,failures;' '    static void Delivery(){'
@'
    const ushort Id=7;
    uint currentEnvelopeBinding;
    sealed class Link {
        public EtgMultiplayerPlugin remote;
        public SendResult result;
        public bool ignoreOffers, old;
        public int lost, kicks, queries, replies, rows, tagged, extensions;
        public readonly byte[][] buffers=new byte[WireProtocol.MaxInnerPayload+1][];
        public byte[] last;
        public uint nonce;
    }
    readonly Link[] links=new Link[17];
    bool BroadcastWorldPacket(byte[] data){return data[4]==MsgCorpseRemove;}
    SendResult TrySendTo(byte[] packet,PeerHandle target){
        WireEnvelope e;string why;
        if(!EnvelopeCodec.TryRead(packet,packet.Length,out e,out why)||e.Scope!=WireProtocol.ScopeFloor
            ||e.Floor!=CurrentWorldFloor()||e.SessionEpoch!=sessionEpoch||e.WireSessionId!=wireSessionId
            ||e.OriginBindingId!=LocalOriginBinding())throw new Exception("envelope");
        Link l=links[target.id];
        int n=e.InnerLength;
        byte[] b=l.buffers[n];
        if(b==null)b=l.buffers[n]=new byte[n];
        Buffer.BlockCopy(packet,e.InnerOffset,b,0,n);
        l.last=b;
        int count=b[6],tag=b[5];
        if(n!=8+6*count||b[7]!=255||BitConverter.ToUInt32(b,0)!=WireProtocol.Magic)
            throw new Exception("402 shape");
        if(hosting){
            if(b[4]!=0x87||count>60||(tag!=0&&tag!=1&&tag!=129&&tag!=130))throw new Exception("state");
            if(tag!=0){
                if(count<2||BitConverter.ToUInt16(b,8)!=CurrentWorldFloor())throw new Exception("sequence");
                l.tagged++;
            }
            if(tag==130){
                if(count!=3||BitConverter.ToUInt16(b,14)!=BitConverter.ToUInt16(b,20))throw new Exception("answer");
                l.replies++;
                l.nonce=BitConverter.ToUInt32(b,16);
            }
            l.rows+=count-(tag==0?0:tag==130?2:1);
        }else{
            if(b[4]!=0x89||(tag&127)!=mySlot||count>30)throw new Exception("input");
            if(count==0){
                if(l.ignoreOffers||(l.old&&tag>3))return SendResult.Sent;
            }else if(count==1){
                if(tag!=mySlot)throw new Exception("legacy slot");
                if(BitConverter.ToUInt32(b,10)==0)l.queries++;else l.kicks++;
            }else{
                if(n!=26||tag!=128+mySlot||BitConverter.ToUInt32(b,10)!=0
                    ||BitConverter.ToUInt32(b,16)!=0||BitConverter.ToUInt32(b,22)!=0)throw new Exception("query");
                l.nonce=(uint)BitConverter.ToUInt16(b,14)|((uint)BitConverter.ToUInt16(b,20)<<16);
                l.queries++;l.extensions++;
            }
        }
        if(l.result!=SendResult.Sent&&l.result!=SendResult.BufferConsumed)return l.result;
        if(l.lost>0){l.lost--;return l.result;}
        if(l.remote!=null){
            l.remote.currentEnvelopeBinding=e.OriginBindingId;
            if(hosting)l.remote.HandleCorpseState(b);else l.remote.HandleCorpseKick(b,l.remote.peers[new PeerHandle{id=mySlot}]);
        }
        return l.result;
    }
'@
    (Slice $r34 '    sealed class Pair {' '    static void LostTail(').Replace('Pair(bool legacy=false)','Pair(bool legacy=false,bool old=false)').Replace('ignoreOffers=legacy','ignoreOffers=legacy,old=old')
@'
    const int Warm=8192;
    // Delay A/N+1 in memory. Both the B move and every packet in its first response are lost.
    static bool Lost(Pair p,float x,byte[] delayed){
        int q=p.up.queries;
        p.Push();
        p.Move(x);
        uint seq=BitConverter.ToUInt32(p.down.last,10);
        p.down.lost=2;
        p.Step(1);
        Buffer.BlockCopy(p.down.last,0,delayed,0,20);
        p.Step(1);
        p.down.lost=2;
        p.Move(3*x);p.Step(1);
        bool ok=p.up.queries==q+1&&BitConverter.ToUInt32(delayed,10)==seq+1;
        int clears=p.copy.debris.clears;
        p.c.HandleCorpseState(delayed);
        ok=ok&&p.c.corpseRefreshAt.Count==1&&Near(p.copy.transform.position.x,x)&&p.copy.debris.clears==clears+1;
        p.down.lost=3;p.Step(3);
        ok=ok&&p.down.lost==0&&p.c.corpseRefreshAt.Count==1;
        p.Step(2);
        ok=ok&&p.up.queries==q+2&&Near(p.copy.transform.position.x,3*x)&&p.c.corpseRefreshAt.Count==1;
        p.Step(5);
        ok=ok&&p.up.queries==q+3&&p.c.corpseRefreshAt.Count==0&&p.up.nonce!=0&&p.up.nonce==p.down.nonce;
        p.Step(2);
        return ok;
    }
    static void Correlation(){
        var p=new Pair();
        int other=p.other.rows;
        Check(p.down.last[5]==129&&p.other.last[5]==0,"per-peer extension opt-in");
        Check(Lost(p,1,new byte[20]),"late A/N+1 ended query or B unrecovered");
        // The uninvolved peer receives A and B with two ordinary repeats each, no query replies.
        Check(p.up.kicks==1&&p.body.debris.applies==1&&p.h.corpseKicksReceived==1
            &&p.other.rows==other+6&&p.other.replies==0,
            "no replay or fanout");
        p=new Pair();
        p.Push();p.Move(1);p.Step(4);
        uint q=p.up.nonce;
        p.down.lost=3;p.Step(1);
        byte[] prior=(byte[])p.down.last.Clone();
        p.Step(3);
        Check(q!=0&&p.up.nonce!=q&&p.up.extensions==2,"fresh query id");
        p.c.HandleCorpseState(prior);
        Check(p.c.corpseRefreshAt.Count==1,"fresh sample but prior query cannot settle");
        p.Step(1);
        Check(p.c.corpseRefreshAt.Count==0&&p.down.nonce==p.up.nonce,"current echo settles");
        p.Step(12);
        Check(p.up.queries==2&&p.body.debris.applies==1,"settled, no standing poll");
    }
    static void Delivery(){
        var p=new Pair();
        p.Push();p.Move(1);p.Step(3);
        p.up.result=SendResult.WouldBlock;p.Step(1);
        p.up.result=SendResult.BufferConsumed;p.Step(4);
        Check(p.up.queries==2&&p.down.replies==0&&p.c.corpseRefreshAt.Count==1,"failed upstream not credited");
        p.down.result=SendResult.WouldBlock;p.Step(1);
        Check(p.c.corpseRefreshAt.Count==1,"failed downstream not credited");
        p.down.result=SendResult.BufferConsumed;p.Step(1);
        Check(p.down.replies==2&&p.c.corpseRefreshAt.Count==0,"retry pending answer on next host sample");
        p=new Pair();p.Push();p.Move(1);p.Step(4);
        p.h.peers[new PeerHandle{id=1}].connectionGeneration++;
        p.Step(1);
        Check(p.down.last[5]==0&&p.down.replies==0&&p.c.corpseRefreshAt.Count==1,"rebind discards host query");
        p.c.HandleCorpseRemove(Removal(Id));p.Step(12);
        Check(p.up.queries==1&&p.c.corpseRefreshAt.Count==0,"remove stops retries");
        p=new Pair();p.Push();p.Move(1);p.up.lost=100;p.Step(96);
        Check(p.up.queries==16&&p.c.corpseRefreshAt.Count==0&&p.up.kicks==1,"8s bound");
    }
    static void Legacy(bool raw){
        var p=new Pair(raw,true);
        Check(p.down.last[5]==(raw?0:1),"old format unchanged");
        p.Push();p.Move(1);p.down.lost=3;p.Move(3);p.Step(3);
        Check(p.up.last.Length==14&&p.up.last[5]==1&&BitConverter.ToUInt32(p.up.last,10)==0,"old zero input");
        p.Step(1);
        Check(Near(p.copy.transform.position.x,3)&&p.up.extensions==0&&p.down.replies==0
            &&p.body.debris.applies==1,"old authority fallback");
        p.Step(80);
        Check(p.c.corpseRefreshAt.Count==0&&p.up.queries==2,"original two legacy queries, no repeated resets");
    }
    static void Measure(){
        var p=new Pair();var hold=new byte[20];
        int recovered=0;
        for(int i=0;i<256;i++)Lost(p,(i&1)==0?1:-1,hold);
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<Warm;i++)if(Lost(p,(i&1)==0?1:-1,hold))recovered++;
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        Console.WriteLine("corpse n={0} recovered={1} queries={2} bytes={3}",Warm,recovered,p.up.queries,bytes);
        Check(recovered==Warm&&p.up.queries==3*(Warm+256)&&p.body.debris.applies==Warm+256,"measured path exercised");
        Check(bytes==0,"warm allocation");
    }
    public static int Main(){
        Check(WireProtocol.Revision==255&&WireProtocol.CompatibilityRevision==403,"protocol");
        Correlation();Delivery();Legacy(false);Legacy(true);Measure();
        Console.WriteLine("R36B corpses checks={0} failures={1} wire={2} compat={3} nativeUnity=false transport=fixture",
            checks,failures,WireProtocol.Revision,WireProtocol.CompatibilityRevision);
        return failures==0?0:1;
    }
} }
'@
    ($corpses=Candidate Corpses).Substring($corpses.IndexOf('namespace EtgMultiplayer'))
)
$fw=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$dir=Join-Path $env:TEMP ('.r36b-'+[guid]::NewGuid().ToString('N'))
$oldTemp,$oldTmp=$env:TEMP,$env:TMP
$script:failed=0
$created=(New-Item -Path $dir -ItemType Directory).CreationTimeUtc
try {
    Plain $dir
    $env:TEMP=$env:TMP=$dir
    if($Baseline){Write-Host 'NEGATIVE CONTROL: HEAD'}
    Probe Shots $cs @(foreach($n in 'PlayerShotLease','ProjectileMotion','ProjectileWire','CompatShotShellWire','AllocA1Pilot'){Unit $n})
    Probe Bodies $body @(foreach($n in 'ProjectileWire','Transport','TransportPolicy','Protocol','ReliableStream'){Unit $n})
    if($script:failed){throw "R36B failed probes: $script:failed"}
} finally {
    $env:TEMP,$env:TMP=$oldTemp,$oldTmp
    Plain $dir
    if((Get-Item -LiteralPath $dir).CreationTimeUtc -ne $created){throw 'Scratch changed'}
    foreach($file in Get-ChildItem -LiteralPath $dir -Force){
        if($file.Name -notin 'Shots.cs','Shots.exe','Bodies.cs','Bodies.exe'){throw "Unexpected artifact: $file"}
        Plain $file.FullName
        [IO.File]::Delete($file.FullName)
    }
    [IO.Directory]::Delete($dir,$false)
}
