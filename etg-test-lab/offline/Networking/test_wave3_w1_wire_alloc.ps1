$ErrorActionPreference = 'Stop'
function Resolve-EtgmSrc([string]$Path) {
    $leaf = [IO.Path]::GetFileName($Path)
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force |
        Where-Object { $_.Name -ieq $leaf })
    if ($hits.Count -ne 1) { throw "Expected one $leaf under src, found $($hits.Count)" }
    $hits[0].FullName
}
Set-Location (Join-Path $PSScriptRoot '../../..')
function Section($source,$start,$stop) {
    $i=$source.IndexOf($start)
    $j=$source.IndexOf($stop,$i)
    if($i -lt 0 -or $j -le $i){throw "Missing $start / $stop"}
    $source.Substring($i,$j-$i)
}
$cs=@'
using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
static class WireProtocol {
    public const uint Magic=0x89abcdef;
    public const byte Revision=255;
}
'@
foreach($version in 'Before','After'){
    $cs+="`nnamespace $version {`n"
    foreach($unit in 'CoinBaselineWire','MapTeleportWire','NpcTutorialWire','HuntProgress'){
        $path="src/EtgMultiplayer$unit.cs"
        if($version -eq 'Before'){
            $s=(git show "232b292c:$path") -join "`n"
            if($LASTEXITCODE){throw $path}
        }else{
            $s=Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $path)
            if($s.Contains('BitConverter.GetBytes(')){throw $path}
        }
        # Compile the original encoder bodies without unrelated reader or Unity dependencies.
        switch($unit){
            CoinBaselineWire {
                $cs+=(Section $s 'internal static class CoinBaselineWire' 'internal static bool Validate(')+'}'
            }
            MapTeleportWire {
                $cs+=(Section $s 'public static class MapTeleportWire' 'public static bool IsRequest(')
                $cs+=(Section $s 'public static byte[] BuildVerdict' 'public static bool IsVerdict(')+'}'
            }
            NpcTutorialWire {
                $cs+=(Section $s 'internal struct NpcTutorialKill' 'internal static bool TryRead(')+'}'
            }
            HuntProgress {
                $cs+=Section $s 'public partial class EtgMultiplayerPlugin' 'private const byte MsgHuntProgressAck'
                $cs+=@'
    const uint Magic=WireProtocol.Magic;
    const byte ProtocolRevision=WireProtocol.Revision;
    struct Peer { public uint originBinding; }
    public static byte[] Hunt(byte kind,uint eventId,uint binding,string enemyGuid){
        Peer peer=new Peer{originBinding=binding};
'@
                $cs+=(Section $s 'byte[] packet = new byte[kind' 'recipients.Add(')+'return packet; }}'
            }
        }
    }
    $cs+='}'
}
$cs+=@'
public static class W1 {
    static void Equal(byte[] a,byte[] b){
        if(a.Length!=b.Length) throw new Exception("length");
        for(int i=0;i<a.Length;i++) if(a[i]!=b[i]) throw new Exception("byte "+i);
    }
    static void Compare(Func<byte[]> old,Func<byte[]> now){
        byte[] a=old(), b=now(), c=now();
        Equal(a,b); Equal(a,c);
        for(int i=0;i<b.Length;i++) b[i]^=255;
        Equal(a,c); Equal(a,now());
    }
    static long Measure(Func<byte[]> fn){
        for(int i=0;i<500;i++) fn();
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<10000;i++) GC.KeepAlive(fn());
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }
    static void Bench(string label,Func<byte[]> old,Func<byte[]> now){
        Compare(old,now);
        long a=Measure(old),b=Measure(now);
        Console.WriteLine("{0} 10000 calls: {1} -> {2} B",label,a,b);
        if(b>=a) throw new Exception(label);
    }
    static void Bounds(Func<byte[]> fn){
        try{ fn(); }catch(ArgumentOutOfRangeException){return;}
        throw new Exception("index");
    }
    public static void Run(){
        foreach(int count in new int[]{0,1024}){
            byte[] data=new byte[54+36*count];
            BitConverter.GetBytes(WireProtocol.Magic).CopyTo(data,0);
            data[4]=0x4b; data[5]=255;
            BitConverter.GetBytes((ushort)count).CopyTo(data,44);
            data[data.Length-1]=1;
            ulong id=count==0?1UL:ulong.MaxValue;
            int floor=count==0?1:65535;
            uint rev=count==0?0:uint.MaxValue;
            var a=new Before.CoinBaselineWire.Snapshot(data,id,floor,rev);
            var b=new After.CoinBaselineWire.Snapshot(data,id,floor,rev);
            data[0]^=255;
            for(int i=0;i<a.Count;i++) Compare(()=>a.Packet(i),()=>b.Packet(i));
            foreach(int i in new int[]{-1,a.Count}){
                Bounds(()=>a.Packet(i)); Bounds(()=>b.Packet(i));
            }
            if(count==0) Bench("Coin",()=>a.Packet(0),()=>b.Packet(0));
        }
        const string guid="0123456789abcdef0123456789abcdef";
        foreach(uint t in new uint[]{0,1,0x80000000,uint.MaxValue}){
            foreach(uint raw in new uint[]{0,0x80000000,0x7fc01234,0xffc0abcd,0x7f800000,0xff800000,1,0x7f7fffff,0xff7fffff,0xbf800000}){
                float x=BitConverter.ToSingle(BitConverter.GetBytes(raw),0);
                Compare(()=>Before.MapTeleportWire.BuildRequest(255,t,x,-x),()=>After.MapTeleportWire.BuildRequest(255,t,x,-x));
            }
            Compare(()=>Before.MapTeleportWire.BuildVerdict(t,0,255),()=>After.MapTeleportWire.BuildVerdict(t,0,255));
            int v=unchecked((int)t);
            Compare(()=>Before.NpcTutorialWire.Write(new Before.NpcTutorialKill{Sequence=t,RoomX=v,RoomY=~v},255),
                    ()=>After.NpcTutorialWire.Write(new After.NpcTutorialKill{Sequence=t,RoomX=v,RoomY=~v},255));
            foreach(byte k in new byte[]{0,1})
                Compare(()=>Before.EtgMultiplayerPlugin.Hunt(k,t,~t,guid),()=>After.EtgMultiplayerPlugin.Hunt(k,t,~t,guid));
        }
        Bench("Request",()=>Before.MapTeleportWire.BuildRequest(1,2,-3,4),()=>After.MapTeleportWire.BuildRequest(1,2,-3,4));
        Bench("Verdict",()=>Before.MapTeleportWire.BuildVerdict(1,1,0),()=>After.MapTeleportWire.BuildVerdict(1,1,0));
        Bench("Npc",()=>Before.NpcTutorialWire.Write(new Before.NpcTutorialKill(),255),()=>After.NpcTutorialWire.Write(new After.NpcTutorialKill(),255));
        foreach(byte k in new byte[]{0,1})
            Bench("Hunt"+k,()=>Before.EtgMultiplayerPlugin.Hunt(k,1,2,guid),()=>After.EtgMultiplayerPlugin.Hunt(k,1,2,guid));
    }
}
'@
Add-Type -TypeDefinition $cs -CompilerOptions '/langversion:5'
[W1]::Run()
'PASS'
