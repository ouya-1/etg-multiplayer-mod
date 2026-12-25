#requires -Version 7.0
# Real corpse and envelope paths, in-memory delivery only. Reuse R29's C# fixtures, never its script.
param([switch]$Baseline)
$ErrorActionPreference='Stop'

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

function Resolve-EtgmGitSrc([string]$Root, [string]$Revision, [string]$FileName) {
    $hits = @(git --no-pager --no-optional-locks --no-lazy-fetch -c core.quotePath=false -C $Root ls-tree -r --name-only --end-of-options $Revision -- src |
        Where-Object { [IO.Path]::GetFileName($_) -ceq $FileName })
    if ($LASTEXITCODE -or $hits.Count -ne 1) { throw "Expected one $FileName under src at $Revision, found $($hits.Count)" }
    "${Revision}:$($hits[0])"
}

$root=([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
function Plain($path) {
    for($p=Get-Item -LiteralPath $path -Force; $p;) {
        if($p.LinkType -or ($p.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Link: $path"}
        if($p.PSIsContainer){$p=$p.Parent}else{$p=$p.Directory}
    }
}
Plain $PSCommandPath
function Unit($name) {
    $p=Resolve-EtgmSrc $root "EtgMultiplayer$name.cs"
    Plain $p
    $p
}
function Source($file) {
    Plain $file
    [IO.File]::ReadAllText($file).Replace([string][char]13,'')
}
function Span($s,$first,$after) {
    $a=$s.IndexOf($first,[StringComparison]::Ordinal)
    if($a -lt 0){throw "Missing: $first"}
    $b=$s.IndexOf($after,$a+$first.Length,[StringComparison]::Ordinal)
    if($b -lt 0){throw "Missing: $after"}
    $s.Substring($a,$b-$a)
}
function Member($s,$prefix) {
    $m=[regex]::Matches($s,'(?ms)^        '+[regex]::Escape($prefix)+'.*?^        \}$')
    if($m.Count -ne 1){throw "Missing or ambiguous: $prefix"}
    $m[0].Value
}
$units=@(foreach($name in 'ProjectileWire','Transport','TransportPolicy','Protocol','ReliableStream','EnemyReplicaRecoveryCore'){Unit $name})
$world=Source (Unit World)
$vfx=Source (Unit EnemyVfx)
$native=Source (Unit NativeCorpseCapture)
$fixture=Source (Join-Path $PSScriptRoot 'test_r29_c_corpses.ps1')
$code=@(
    (Span $fixture 'using System;' '    const string DeathFxDisplacerGuid').Replace(
        'const int MaxPeers=', 'internal const int MaxPeers=').Replace(
        'class Peer {', 'internal sealed class Peer {').Replace(
        'long worldPacketsDroppedNoSession;', 'readonly EnemyReplicaRecoveryCore enemyReplicaRecovery = new EnemyReplicaRecoveryCore();')
    Span $native '        internal const byte MsgCorpseState =' "`n    }`n}"
    Member $world 'private byte[] WrapWithScope('
    Member $world 'private byte[] WrapWorldPacket('
    Member $world 'private bool IsWorldSessionEnvelopeReady('
    Member $world 'private ushort CurrentWorldFloor('
    Member $world 'private SendResult TrySendWorldPacketToPeer('
    Member $vfx 'private sealed class EnemyVfxDyingBody'
    Member $vfx 'private AIActor EnemyVfxDyingBodyFor('
    Span $fixture '    static int checks,failures;' '    static void Delivery(){'
@'
    const ushort Id=7;
    uint currentEnvelopeBinding;
    sealed class Link {
        public EtgMultiplayerPlugin remote;
        public SendResult result;
        public bool ignoreOffers;
        public int lost, kicks, queries, rows, tagged;
        public readonly byte[][] buffers=new byte[WireProtocol.MaxInnerPayload+1][];
        public byte[] last;
    }
    readonly Link[] links=new Link[17];
    bool BroadcastWorldPacket(byte[] data){return data[4]==MsgCorpseRemove;}
    SendResult TrySendTo(byte[] packet,PeerHandle target){
        WireEnvelope e;string reason;
        if(!EnvelopeCodec.TryRead(packet,packet.Length,out e,out reason)||e.Scope!=WireProtocol.ScopeFloor
            ||e.Floor!=CurrentWorldFloor()||e.SessionEpoch!=sessionEpoch||e.WireSessionId!=wireSessionId
            ||e.OriginBindingId!=LocalOriginBinding())throw new Exception("bad envelope "+reason);
        Link l=links[target.id];
        int n=e.InnerLength;
        byte[] b=l.buffers[n];
        if(b==null)b=l.buffers[n]=new byte[n];
        Buffer.BlockCopy(packet,e.InnerOffset,b,0,n);
        l.last=b;
        if(n!=8+6*b[6]||b[7]!=255||BitConverter.ToUInt32(b,0)!=WireProtocol.Magic)throw new Exception("shape");
        if(hosting){
            if(b[4]!=0x87||b[5]>1||b[6]<=b[5]||b[6]>60)throw new Exception("state");
            l.rows+=b[6]-b[5];l.tagged+=b[5];
        }else{
            // This fixture covers pre-echo 402; R36 exercises negotiated replies.
            if(b[4]==0x89&&b[5]==(mySlot|128)&&b[6]==0)return SendResult.Sent;
            if(b[4]!=0x89||b[5]!=mySlot||b[6]>1)throw new Exception("input");
            if(b[6]==0){if(l.ignoreOffers)return SendResult.Sent;}
            else if(BitConverter.ToUInt32(b,10)==0)l.queries++;
            else l.kicks++;
        }
        if(l.result!=SendResult.Sent&&l.result!=SendResult.BufferConsumed)return l.result;
        if(l.lost>0){l.lost--;return l.result;}
        if(l.remote!=null){
            l.remote.currentEnvelopeBinding=e.OriginBindingId;
            if(hosting)l.remote.HandleCorpseState(b);else l.remote.HandleCorpseKick(b,l.remote.peers[new PeerHandle{id=mySlot}]);
        }
        return l.result;
    }

    // Exact binary time steps. The fixture supplies physical movement, not delivery decisions.
    sealed class Pair {
        public readonly EtgMultiplayerPlugin h=Host(),c=new EtgMultiplayerPlugin();
        public readonly GameObject body,copy=new GameObject();
        public readonly Link up,down,other;
        public Pair(bool legacy=false){
            h.peers[new PeerHandle{id=1}]=new Peer{assignedSlot=1,originBinding=c.LocalOriginBinding()};
            h.peers[new PeerHandle{id=2}]=new Peer{assignedSlot=2,originBinding=93};
            down=h.links[1]=new Link{remote=c};
            other=h.links[2]=new Link();
            up=c.links[16]=new Link{remote=h,ignoreOffers=legacy};
            body=h.Bind(Id,0);h.Bind(8,8);
            c.RegisterCorpseFollower(Id,copy);c.RegisterCorpseFollower(8,new GameObject());
            c.TickCorpseSync(.125f);
            Step(4);
        }
        public void Step(int count){
            for(int i=0;i<count;i++){
                Time.unscaledTime+=.125f;
                h.TickCorpseSync(.125f);c.TickCorpseSync(.125f);
            }
        }
        public void Move(float x,float y=0){
            body.transform.position=new Vector3(x,y,3);Step(1);
        }
        public void Push(bool peak=false){
            Time.unscaledTime+=.5f;
            if(peak){c.TickCorpseSync(.5f);Time.unscaledTime+=.03125f;}
            Vector3 p=copy.transform.position;
            copy.transform.position=new Vector3(p.x+.5f,p.y,p.z);
            c.TickCorpseSync(peak ? .03125f : .5f);
            if(peak){Time.unscaledTime+=.25f;c.TickCorpseSync(.25f);}
        }
    }

    static void LostTail(bool legacy){
        Pair p=new Pair(legacy);
        Check((p.down.tagged==0)==legacy&&p.down.rows==6,"initial positions and two repeats");
        p.Push(!legacy);
        Check(p.up.kicks==1&&p.body.debris.applies==1,"one original peak or slow report");
        int clears=p.copy.debris.clears;
        p.copy.debris.velocity=new Vector2(4,2);
        p.Move(1);
        byte[] stale=(byte[])p.down.last.Clone();
        p.Move(1,1);
        Check(p.copy.debris.clears==clears+2&&p.copy.debris.velocity.sqrMagnitude==0
            &&Near(p.copy.transform.position.y,1),"ordinary alignment still stops local physics");
        Check(p.c.corpseRefreshAt.Count==1,"intermediate x/y changes keep correction pending");
        p.down.lost=3;
        p.Move(3,2);p.Step(2);
        Check(p.down.lost==0&&p.h.corpseDeliveries[1].last[Id].repeats==0&&p.up.queries==0
            &&Near(p.copy.transform.position.x,1),"all three final states lost, no premature query");
        int sent=p.down.rows,other=p.other.rows;
        p.Step(1);
        Check(p.down.rows==sent&&p.up.queries==1&&p.up.last.Length==14
            &&BitConverter.ToUInt16(p.up.last,8)==Id&&BitConverter.ToUInt32(p.up.last,10)==0,
            "host skipped stationary body, client queried at last change + 0.5s");
        Check(!p.h.corpseDeliveries[1].last.ContainsKey(Id)&&p.h.corpseDeliveries[1].last.ContainsKey(8)
            &&p.h.corpseDeliveries[2].last.ContainsKey(Id),"only requesting peer and body dirtied");
        if(!legacy)p.c.HandleCorpseState(stale);
        Check(p.c.corpseRefreshAt.Count==1&&Near(p.copy.transform.position.y,1),"stale packet cannot settle");
        p.Step(1);
        Check(Near(p.copy.transform.position.x,3)&&Near(p.copy.transform.position.y,2),
            "quiet host recovered after lost final and both repeats");
        p.Step(3);
        Check(p.up.queries==1&&p.c.corpseRefreshAt.Count==1,"new answer re-arms, repeats cannot cancel");
        p.Step(1);
        Check(p.up.queries==2,"equal repeats do not postpone final check");
        p.Step(1);
        Check(p.c.corpseRefreshAt.Count==0,"fresh equal response settles");
        p.Step(72);
        Check(p.up.kicks==1&&p.body.debris.applies==1&&p.h.corpseKicksReceived==1
            &&p.up.queries==2&&p.down.rows==sent+6&&p.other.rows==other,
            "no replay, broadcast or permanent poll");
    }

    static void InFlight(){
        Pair p=new Pair();
        p.Push();p.Step(4);
        Check(p.up.queries==1,"no sample triggers original R32 query");
        p.Move(.5f); // New authority happens to equal the predicted local position.
        p.Step(2);
        Check(p.c.corpseRefreshAt.Count==1,"changed answer is not a confirmation");
        p.down.lost=3;p.Move(2);p.Step(2);
        Check(p.up.queries==2,"intermediate response requires another quiet query");
        p.Step(1);
        Check(Near(p.copy.transform.position.x,2)&&p.body.debris.applies==1,
            "lost tail after in-flight query recovered without reapplying input");
        p.Step(12);
        Check(p.up.queries==3&&p.c.corpseRefreshAt.Count==0,"changed reply checked through to stability");
    }

    static void Retry(){
        Pair p=new Pair();
        p.Push();p.Move(1);
        p.down.lost=2;p.Step(2);
        byte[] delayed=(byte[])p.down.last.Clone();
        p.up.result=SendResult.WouldBlock;p.Step(2);
        p.c.HandleCorpseState(delayed);
        Check(p.up.queries==1&&p.c.corpseRefreshAt.Count==1,"local refusal plus delayed equal sample not completion");
        p.up.result=SendResult.Sent;p.up.lost=1;p.Step(4);
        Check(p.up.queries==2&&p.up.lost==0&&p.c.corpseRefreshAt.Count==1,"accepted query lost");
        p.up.result=SendResult.BufferConsumed;p.Step(4);
        p.down.lost=3;p.Step(3);
        Check(p.up.queries==3&&p.down.lost==0&&p.c.corpseRefreshAt.Count==1,"entire first reply lost");
        p.Step(2);
        Check(p.up.queries==4&&p.c.corpseRefreshAt.Count==0&&p.body.debris.applies==1,
            "retry succeeds, zero velocity only");
        p=new Pair();p.up.lost=1;p.Push();p.Step(8);
        Check(p.body.debris.applies==0&&Near(p.copy.transform.position.x,0)&&p.up.queries==1
            &&p.c.corpseRefreshAt.Count==0,"lost original kick snaps back to prior authority");
    }

    static void Lifecycle(){
        Pair p=new Pair();
        p.Push();p.Move(1);p.c.HandleCorpseRemove(Removal(Id));p.Step(8);
        Check(p.up.queries==0&&p.c.corpseRefreshAt.Count==0,"removal stops query");
        p=new Pair();p.Push();p.Move(1);p.c.RegisterCorpseFollower(Id,new GameObject());p.Step(8);
        Check(p.up.queries==0&&p.c.corpseRefreshAt.Count==0,"replacement clears old query");
        p=new Pair();p.Push();p.Move(1);p.c.sessionStarted=false;p.c.TickCorpseSync(.125f);
        Check(p.c.corpseRefreshAt.Count==0,"session reset clears query");
        p=new Pair();p.Push();p.Move(1);p.up.lost=100;p.Step(96);
        Check(p.up.queries==16&&p.c.corpseRefreshAt.Count==0&&p.up.kicks==1,"bounded 8s retry window");
        p=new Pair();p.Push();p.Move(1);Time.unscaledTime+=9;p.c.TickCorpseSync(9);
        Check(p.up.queries==1&&p.c.corpseRefreshAt.Count==0,"long frame still issues one last query");
    }

    const int N=8192;
    static long Warm(){
        Pair p=new Pair();
        int recovered=0;
        long start=0;
        for(int i=-256;i<N;i++){
            if(i==0)start=GC.GetAllocatedBytesForCurrentThread();
            float x=(i&1)==0 ? 1f : -1f;
            p.Push();
            p.Move(x);
            p.down.lost=3;p.Move(3*x);p.Step(2);
            p.Step(2); // query followed by changed position
            p.Step(8); // confirmation and both repeats
            if(i>=0&&Near(p.copy.transform.position.x,3*x)&&p.c.corpseRefreshAt.Count==0)recovered++;
        }
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(recovered==N&&p.up.queries==2*(N+256)&&p.body.debris.applies==N+256
            &&p.up.kicks==N+256,"every measured cycle delivered one kick, loss, correction and confirmation");
        Check(bytes==0,"warm managed allocation");
        Console.WriteLine("warm={0} recovered={1} allocatedBytes={2}",N,recovered,bytes);
        return bytes;
    }

    public static int Main(){
        Check(WireProtocol.Revision==255&&WireProtocol.CompatibilityRevision==415,"protocol");
        LostTail(false);LostTail(true);InFlight();Retry();Lifecycle();
        long bytes=Warm();
        Console.WriteLine("R34B {0} checks={1} failures={2} warm={3} allocatedBytes={4} wire={5} compat={6} nativeUnityExecution=false network=false",
            failures==0?"PASS":"FAIL",checks,failures,N,bytes,WireProtocol.Revision,WireProtocol.CompatibilityRevision);
        return failures==0?0:1;
    }
}
}
'@
)
$fw=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$scratch=Join-Path $env:TEMP ('.r34b-'+[guid]::NewGuid().ToString('N'))
$oldTemp,$oldTmp=$env:TEMP,$env:TMP
$created=(New-Item -Path $scratch -ItemType Directory).CreationTimeUtc
try {
    Plain $scratch
    $env:TEMP=$env:TMP=$scratch
    $probe=Join-Path $scratch 'Probe.cs'
    $exe=Join-Path $scratch 'Probe.exe'
    $corpses=Unit Corpses
    if($Baseline){
        $original=& git --no-optional-locks -C $root show (Resolve-EtgmGitSrc $root 'HEAD' 'EtgMultiplayerCorpses.cs')
        if($LASTEXITCODE){throw "Reading HEAD failed: $LASTEXITCODE"}
        $corpses=Join-Path $scratch 'Baseline.cs'
        [IO.File]::WriteAllLines($corpses,[string[]]$original,[Text.UTF8Encoding]::new($true))
        Plain $corpses
    }
    [IO.File]::WriteAllText($probe,($code -join [Environment]::NewLine),[Text.UTF8Encoding]::new($true))
    Plain $probe
    & "$fw\csc.exe" /nologo /noconfig /target:exe /langversion:5 /optimize+ /codepage:65001 /nowarn:0649,0414,0169 /r:"$fw\System.dll" /r:"$fw\System.Core.dll" "/out:$exe" $probe $corpses @units
    if($LASTEXITCODE){throw "Framework C# 5 compile failed: $LASTEXITCODE"}
    Plain $exe
    & $exe
    if($LASTEXITCODE){throw "R34B failed: $LASTEXITCODE"}
} finally {
    $env:TEMP,$env:TMP=$oldTemp,$oldTmp
    Plain $scratch
    if((Get-Item -LiteralPath $scratch).CreationTimeUtc -ne $created){throw 'Scratch changed'}
    foreach($file in Get-ChildItem -LiteralPath $scratch -Force){
        if($file.Name -notin 'Probe.cs','Probe.exe','Baseline.cs'){throw "Unexpected artifact: $file"}
        Plain $file.FullName
        [IO.File]::Delete($file.FullName)
    }
    [IO.Directory]::Delete($scratch,$false)
}
