#requires -Version 7.0
# D09: compile the real snapshot publisher, native projection, clock, wire and world port.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../../..')).Path
$transport = 'src/Networking/EtgMultiplayerChallengeRoomTransport.cs'
function Read-Source($path) { [IO.File]::ReadAllText((Join-Path $root $path)) }
function Slice($source, $pattern) {
    $m = [regex]::Matches($source, '(?ms)' + $pattern)
    if ($m.Count -ne 1) { throw "Expected one source match: $pattern" }
    $m[0].Value
}
$src = Read-Source $transport
$old = (git --no-lazy-fetch -C $root show "c549c3c28:$transport") -join [Environment]::NewLine
if ($LASTEXITCODE -ne 0) { throw 'Missing allocation comparison baseline' }
$method = '^        private void BroadcastRoomChallengeSnapshot\(\).*?^        \}'
$publisher = Slice $src '^    internal static class ChallengeRoomSnapshotPublisher\b.*?^    \}'
$members = (Slice $src '^        private static readonly Func<ChallengeRoomGroup,[^\n]+\n        private static readonly Func<int>[^\n]+') +
    [Environment]::NewLine + (Slice $src $method) + [Environment]::NewLine +
    (Slice $src '^        private static ChallengeRoomWire.GroupRecord CaptureChallengeGroup\(.*?^        \}') +
    [Environment]::NewLine + (Slice $old $method).Replace('BroadcastRoomChallengeSnapshot()', 'Baseline()') +
    [Environment]::NewLine + (Slice (Read-Source 'src/World/EtgMultiplayerRooms.cs') '^        private static int NetworkRoomKey\(IntVector2 origin\).*?^        \}')
$protocol = Read-Source 'src/Networking/EtgMultiplayerProtocol.cs'
$constants = foreach ($name in 'Magic','Revision','CompatibilityRevision','EnvelopeSize','DatagramBudget','MaxInnerPayload') {
    Slice $protocol ("public const (uint|byte|int) $name = [^;]+;")
}
$version = Slice (Read-Source 'src/Runtime/EtgMultiplayerMod.cs') 'public const string PluginVersion = "[^"]+";'
$code = @'
using System;
using System.IO;
using System.Collections.Generic;
internal class AIActor {}
namespace EtgMultiplayer {
internal struct PeerHandle {}
internal static class WireProtocol { CONSTANTS }
PUBLISHER
internal sealed class Probe : IEtgWorldPacketRoute {
    MEMBERS
    sealed class ChallengeRoomGroup {
        internal bool ForceStopped; internal Room Room; internal Manager Manager;
        internal uint Generation; internal List<Binding> Bindings;
        internal float ZoneProgress; internal Point[] ZonePositions; internal bool[] ZoneOccupied;
    }
    struct IntVector2 { internal int x,y; }
    struct Point { internal float x,y; }
    sealed class Manager { internal byte ChallengeMode; }
    sealed class Room { internal Area area = new Area(); }
    sealed class Area { internal IntVector2 basePosition; }
    sealed class Binding { internal ushort CatalogId; }
    readonly Dictionary<int,ChallengeRoomGroup> challengeRoomGroups=new Dictionary<int,ChallengeRoomGroup>();
    readonly ChallengeSnapshotClockCore challengeClock=new ChallengeSnapshotClockCore();
    byte[] packet; int calls,baselineCalls; static int mode=2;
    static int CaptureRecoveryChallengeMode(){return mode;}
    bool BroadcastWorldPacket(byte[] p){baselineCalls++;packet=p;return false;}
    bool IEtgWorldPacketRoute.BroadcastWorldPacket(byte[] p){calls++;packet=p;return false;}
    void IEtgWorldPacketRoute.SendWorldPacket(byte[] p,PeerHandle t){throw new Exception("unicast");}
    void IEtgWorldPacketRoute.HandleAdmittedUpstream(byte[] p,PeerHandle t){throw new Exception("up");}
    void IEtgWorldPacketRoute.HandleAdmittedDownstream(byte[] p,PeerHandle t){throw new Exception("down");}
    static int checks;
    static void Check(bool ok,string tag){checks++;if(!ok)throw new Exception(tag);}
    static ChallengeRoomGroup Row(int x,int y,uint gen,params ushort[] ids){
        var g=new ChallengeRoomGroup{Room=new Room(),Manager=new Manager{ChallengeMode=2},Generation=gen,
            Bindings=new List<Binding>(),ZonePositions=new Point[0], ZoneOccupied=new bool[0]};
        g.Room.area.basePosition=new IntVector2{x=x,y=y};
        foreach(var id in ids)g.Bindings.Add(new Binding{CatalogId=id});return g;
    }
    static void Same(byte[] a,byte[] b,string tag){
        Check(a.Length==b.Length,tag+" length");
        for(int i=0;i<a.Length;i++)if(a[i]!=b[i])throw new Exception(tag+" offset "+i);
        checks++;
    }
    static void Reject(byte[] p,int offset,byte value,string tag){
        var m=(byte[])p.Clone();m[offset]=value;Check(!ChallengeRoomWire.IsValid(m),tag);
    }
    static void Main(){
        Check(WireProtocol.Revision==255&&WireProtocol.CompatibilityRevision==414&&WireProtocol.PluginVersion=="0.414.0","compat");
        var a=new Probe();var b=new Probe();
        var first=Row(-2,3,9,0x1234,5);first.ZoneProgress=0.5f;
        first.ZonePositions=new[]{new Point{x=-1.5f,y=2},new Point{x=3.25f,y=4}};
        first.ZoneOccupied=new[]{false,true};
        a.challengeRoomGroups.Add(91,first);
        a.challengeRoomGroups.Add(7,new ChallengeRoomGroup{ForceStopped=true});
        a.challengeRoomGroups.Add(61,Row(4,-5,19,0x4321));
        a.BroadcastRoomChallengeSnapshot();var p=a.packet;
        Check(a.calls==1&&a.baselineCalls==0&&b.calls==0,"world port only, correct owner, no retry");
        using(var mem=new MemoryStream())using(var w=new BinaryWriter(mem)){
            w.Write(0x4d475445);w.Write((byte)0xec);w.Write((byte)0);w.Write((byte)2);w.Write((byte)2);w.Write(1u);
            w.Write(unchecked((int)0xfffe0003));w.Write(9u);w.Write(new byte[]{2,2,2,0});w.Write(0.5f);w.Write((ushort)2);
            w.Write((ushort)0x1234);w.Write((ushort)5);w.Write(-1.5f);w.Write(2f);w.Write(3.25f);w.Write(4f);
            w.Write(0x0004fffb);w.Write(19u);w.Write(new byte[]{2,1,0,0});w.Write(0f);w.Write((ushort)0);w.Write((ushort)0x4321);
            Same(p,mem.ToArray(),"all multi-record wire bytes");
        }
        Check(p.Length==70&&ChallengeRoomWire.IsValid(p),"12+(18+2*2+8*2)+(18+2*1)");
        Reject(p,4,0xeb,"opcode");Reject(p,7,0,"None with groups");Reject(p,6,5,"group limit");
        Reject(p,16,0,"zero generation");Reject(p,20,1,"group mode");Reject(p,21,27,"catalog count");
        Reject(p,22,12,"zone count");Reject(p,23,1,"reserved");Reject(p,28,4,"occupancy beyond count");
        var dup=(byte[])p.Clone();Buffer.BlockCopy(p,12,dup,50,4);Check(!ChallengeRoomWire.IsValid(dup),"duplicate room");
        var shortPacket=(byte[])p.Clone();Array.Resize(ref shortPacket,69);Check(!ChallengeRoomWire.IsValid(shortPacket),"truncated");
        first.ZoneOccupied[0]=true;a.BroadcastRoomChallengeSnapshot();
        Check(a.calls==2&&!Object.ReferenceEquals(a.packet,p)&&p[28]==2&&a.packet[28]==3&&a.packet[8]==2,"fresh owned buffer");
        mode=0;b.BroadcastRoomChallengeSnapshot();
        Check(b.packet.Length==12&&b.packet[7]==0&&b.packet[8]==1&&ChallengeRoomWire.IsValid(b.packet),"independent owner None");
        for(byte k=1;k<=4;k++){
            var e=ChallengeRoomWire.WriteEvent(k,-9,13,7,0x1234,-2,3,k==1?45:0);
            using(var m=new MemoryStream())using(var w=new BinaryWriter(m)){
                w.Write(0x4d475445);w.Write((byte)0xec);w.Write(k);w.Write((ushort)0x1234);w.Write(-9);w.Write(13u);w.Write(7u);
                w.Write(-2f);w.Write(3f);w.Write(k==1?45:0);
                Same(e,m.ToArray(),"event "+k);
            }
            Check(e.Length==32&&ChallengeRoomWire.IsValid(e),"fixed event");
            if(k!=1)Reject(e,28,7,"foreign event target");
        }
        // A capture failure must not consume a sequence or read the mode. A mode
        // failure consumes exactly one sequence but must not send a partial packet.
        var sequence=new ChallengeSnapshotClockCore();
        var phases=new Dictionary<int,int>{{3,31},{7,79}};
        int visits=0,modeReads=0,priorCalls=b.calls;
        try{
            ChallengeRoomSnapshotPublisher.Broadcast(b,phases.Values,delegate(int item){
                visits++;if(item==79)throw new InvalidDataException("capture");return null;
            },sequence,delegate{modeReads++;return 2;});
            throw new Exception("capture failure swallowed");
        }catch(InvalidDataException e){Check(e.Message=="capture","capture failure");}
        Check(visits==2&&modeReads==0&&sequence.NextSnapshot()==1&&b.calls==priorCalls,"capture before sequence or mode");
        try{
            ChallengeRoomSnapshotPublisher.Broadcast(b,phases.Values,delegate(int item){return null;},sequence,
                delegate{modeReads++;throw new InvalidDataException("mode");});
            throw new Exception("mode failure swallowed");
        }catch(InvalidDataException e){Check(e.Message=="mode","mode failure");}
        Check(modeReads==1&&sequence.NextSnapshot()==3&&b.calls==priorCalls,"sequence before mode, send only when complete");
        mode=2;for(int i=0;i<256;i++){a.BroadcastRoomChallengeSnapshot();a.Baseline();}
        var counter=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread"));
        long start=counter();for(int i=0;i<4096;i++)a.Baseline();long before=counter()-start;
        start=counter();for(int i=0;i<4096;i++)a.BroadcastRoomChallengeSnapshot();long after=counter()-start;
        Check(before>0&&after<=before,"extra route allocations: "+before+" -> "+after);
        Console.WriteLine("D09 PASS {0} checks; multi=70 B; None=12 B; events=32 B; 4096 baseline={1} routed={2} B",checks,before,after);
    }
}
}
'@
$code = $code.Replace('MEMBERS',$members).Replace('PUBLISHER',$publisher).Replace('CONSTANTS',(($constants + $version) -join ' '))
$tmp = Join-Path ([IO.Path]::GetTempPath()) ('d09-'+[guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $tmp
$wasTemp=$env:TEMP; $wasTmp=$env:TMP
try {
    $env:TEMP=$env:TMP=$tmp
    $cs=Join-Path $tmp 'D09.cs';$exe=Join-Path $tmp 'D09.exe'
    [IO.File]::WriteAllText($cs,$code)
    $files = @('src/Networking/EtgMultiplayerChallengeRoomWire.cs','src/Networking/EtgMultiplayerPacketSlice.cs',
        'src/World/EtgMultiplayerChallengeSnapshotClockCore.cs','src/Runtime/EtgDomainRoutes.cs') | ForEach-Object { Join-Path $root $_ }
    & (Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe') /nologo /langversion:5 /optimize+ /target:exe "/out:$exe" $cs @files
    if ($LASTEXITCODE -ne 0) { throw "Framework64 csc exit $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw "D09 exit $LASTEXITCODE" }
} finally {
    $env:TEMP=$wasTemp;$env:TMP=$wasTmp
    [IO.File]::Delete($cs);[IO.File]::Delete($exe);[IO.Directory]::Delete($tmp,$false)
}
