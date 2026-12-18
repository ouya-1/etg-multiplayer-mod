$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '../../..')
function Slice($s,$a,$b){
    $i=$s.IndexOf($a)
    if($i -lt 0){ throw "Missing $a" }
    $j=$s.IndexOf($b,$i)
    if($j -lt 0){ throw "Missing $b" }
    $s.Substring($i,$j-$i)
}
function Fixture($name){
    $v,$l,$c,$r,$p=foreach($file in 'InstantSingleVisualWire','EtgMultiplayerLichCosmicWire','EtgMultiplayerCoinNamespace','EtgMultiplayerRestart','EtgMultiplayerReplicaParts'){
        $path="src/$file.cs"
        if($name -eq 'Before'){
            (git show "3dee28cc:$path") -join [Environment]::NewLine
            if($LASTEXITCODE){throw $path}
        } else {
            $files = @(Get-ChildItem -LiteralPath src -File -Recurse -Filter "$file.cs")
            if ($files.Count -ne 1 -or ($files[0].Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Expected one plain source: $file.cs" }
            $s=Get-Content -Raw -LiteralPath $files[0].FullName
            if($s.Contains('BitConverter.GetBytes(')){throw $path}
            $s
        }
    }
    # Compile real builders and the two Unity-dependent in-place header fragments.
    $visual=Slice $v 'internal static class Instant' 'internal static bool Valid'
    $lich=Slice $l 'public static class Lich' 'public static bool Valid'
    $text=Slice $l 'private static byte[] Text' 'private static bool TextValid'
    $magicParameter='Magic'
    if($name -eq 'Before'){
    $coin=Slice $c 'public partial class EtgMultiplayerPlugin' 'private ulong installing'
    $stamp=Slice $c 'private byte[] StampCoinPacket' 'private static bool Unpack'
    $restart=Slice $r 'public partial class EtgMultiplayerPlugin' '// A coordinated restart'
    $epoch=Slice $r 'if (NormalLichParadoxReached)' '// A per-restart sequence'
    $parts=Slice $p 'public partial class EtgMultiplayerPlugin' 'private sealed class ReplicaBodyPart'
    $union=Slice $p '[System.Runtime.InteropServices.StructLayout' 'private readonly List<BashelliskSegment>'
    } else {
        # Keep the historic projection above intact; adapt only the new owners' input names.
        $wrapper='public partial class EtgMultiplayerPlugin {'
        $coin=$wrapper + (Slice $c 'private ulong coinNamespace = 1;' 'private ulong installingCoinNamespace') + (Slice $c 'public ulong Active' 'public bool IsReplacing')
        $stamp=Slice $c '[System.Runtime.InteropServices.StructLayout' 'internal static bool UnpackCoinPacket'
        $restart=$wrapper + (Slice $r '[System.Runtime.InteropServices.StructLayout' 'internal static void Reset(')
        $epoch=(Slice $r 'if (p.HasParadox) RestartWrite32(' 'packet[6] = ++s.foyerRestartSequence;').Replace('p.HasParadox','NormalLichParadoxReached').Replace('p.Epoch','sessionEpoch')
        $parts=$wrapper + (Slice $p 'private static void ReplicaPartsWrite32(' 'internal sealed class ReplicaBodyPart')
        $union=Slice $p '[System.Runtime.InteropServices.StructLayout' 'private static void WriteSingleLittleEndian('
        $magicParameter='magic'
    }
    $magic=Slice $p 'byte[] packet = new byte[BossPartsWire.HeaderSize' 'packet[4] = BossPartsWire.MsgBossParts'
    @"
namespace $name {
$visual }
$lich $text }
$coin $stamp
    public byte[] Coin(byte[] payload, ulong gen){return StampCoinPacket(payload,gen);}
}
$restart
    public byte[] Restart(byte[] packet,uint sessionEpoch,bool NormalLichParadoxReached){
        $epoch
        return packet;
    }
}
$parts
    $union
    public byte[] Parts(uint $magicParameter, CountStub parts){
        $magic
        return packet;
    }
}
public class Inputs {
    internal InstantSingleVisualWire.Frame frame = new InstantSingleVisualWire.Frame();
    public EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
    public byte[] payload;
    public CountStub parts;
    public string label;
    public uint bits;
    public Inputs(uint b,int n){
        bits=b;
        parts=new CountStub{Count=n};
        payload=new byte[n];
        for(int i=0;i<n;i++)payload[i]=(byte)(i+1);
        label=new string('a',n);
        frame.Sequence=b;
        frame.GunId=unchecked((int)b);
        frame.Calls=new InstantSingleVisualWire.Call[Math.Min(n,4)];
        frame.Poses=new InstantSingleVisualWire.Pose[Math.Min(n,16)];
        float f=BitConverter.Int32BitsToSingle((int)b);
        for(int i=0;i<frame.Calls.Length;i++) frame.Calls[i].Duration=f;
        for(int i=0;i<frame.Poses.Length;i++) frame.Poses[i].Height=f;
    }
    public byte[] Visual(){return InstantSingleVisualWire.Build(frame,255);}
    public byte[] Cosmic(){return LichCosmicWire.Build((ushort)bits,bits,true,label,label,3,255);}
    public byte[] Coin(){return plugin.Coin(payload,((ulong)bits<<32)|bits);}
    public byte[] Restart(){return plugin.Restart(new byte[16],bits,true);}
    public byte[] Parts(){return plugin.Parts(bits,parts);}
}
}
"@
}
$code=@'
using System;
#pragma warning disable 0649
public struct Color { public float r,g,b,a; }
public struct Vector3 { public float x,y,z; }
public struct Quaternion { public float x,y,z,w; }
public class CountStub { public int Count; }
public class BossPartsWire { public const int HeaderSize=16, RecordSize=28; }
public class WireProtocol { public const uint Magic=0xfedcba98; }
public class ProjectileWire {
    public static void WriteSingle(byte[] a,int i,float f){
        int b=BitConverter.SingleToInt32Bits(f);
        for(int j=0;j<4;j++)a[i+j]=(byte)(b>>(8*j));
    }
}
public class CheckW2 {
    static void Equal(byte[] a,byte[] b){
        if(a.Length!=b.Length)throw new Exception("length");
        for(int i=0;i<a.Length;i++)if(a[i]!=b[i])throw new Exception("byte "+i);
    }
    static long Measure(Func<byte[]> build){
        for(int i=0;i<512;i++)build();
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<10000;i++)GC.KeepAlive(build());
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }
    static void Test(Func<byte[]> old,Func<byte[]> now,bool measure){
        byte[] a=old(),b=now(),c=now();
        Equal(a,b);
        for(int i=0;i<b.Length;i++)b[i]^=255;
        Equal(a,c);
        Equal(a,now());
        if(measure){
            long x=Measure(old),y=Measure(now);
            Console.WriteLine("{0} 10000 calls: {1} -> {2} bytes",now.Method.Name,x,y);
            if(y>=x)throw new Exception("allocation");
        }
    }
    public static void Run(){
        foreach(uint bits in new uint[]{0,1,65535,0x7fffffff,0xffffffff,0x80000000,0x7fc12345,0x7f800000,0xff800000,0xbf800000})
        foreach(int n in new int[]{0,1,4,16,96,97}){
            Before.Inputs a=new Before.Inputs(bits,n);
            After.Inputs b=new After.Inputs(bits,n);
            bool m=bits==1 && n==1;
            Test(a.Visual,b.Visual,m);
            Test(a.Cosmic,b.Cosmic,m);
            Test(a.Coin,b.Coin,m);
            Test(a.Restart,b.Restart,m);
            Test(a.Parts,b.Parts,m);
            Equal(a.payload,b.payload);
            foreach(int size in new int[]{0,8,11,12,16})
            foreach(bool active in new bool[]{false,true}){
                byte[] x=new byte[size],y=new byte[size];
                Type e=null,f=null;
                try{a.plugin.Restart(x,bits,active);}catch(Exception ex){e=ex.GetType();}
                try{b.plugin.Restart(y,bits,active);}catch(Exception ex){f=ex.GetType();}
                if(e!=f)throw new Exception("bounds");
                Equal(x,y);
            }
        }
        Console.WriteLine("W2 PASS");
    }
}
'@
$code += (Fixture Before) + (Fixture After)
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
[CheckW2]::Run()
