$ErrorActionPreference='Stop'
function Resolve-EtgmSrc([string]$Path) {
    $leaf = [IO.Path]::GetFileName($Path)
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../../src') -Recurse -File -Force |
        Where-Object { $_.Name -ieq $leaf })
    if ($hits.Count -ne 1) { throw "Expected one $leaf under src, found $($hits.Count)" }
    $hits[0].FullName
}
Push-Location (Join-Path $PSScriptRoot '../../../..')
try {
$fs='GripMasterBanish','PressureDoor','BossDialogue','FuselierTraps'|%{"src/EtgMultiplayer$($_)Wire.cs"}
$probe=@'
namespace VERSION {
using System;
static class WireProtocol {
    public const uint Magic=0x89abcdef;
    public const int MaxInnerPayload=1164;
}
struct PacketSlice {
    readonly byte[] b;
    public PacketSlice(byte[] bytes){ b=bytes; }
    public int Length { get { return b.Length; } }
    public byte this[int i] { get { return b[i]; } }
    public uint ReadUInt32(int i){ return BitConverter.ToUInt32(b,i); }
    public ushort ReadUInt16(int i){ return BitConverter.ToUInt16(b,i); }
    public float ReadSingle(int i){ return BitConverter.ToSingle(b,i); }
}
static class Probe {
    public static Func<byte[]> Make(int k,float x,int n) {
        uint seq=n==-1?0u:uint.MaxValue;
        var g=new GripMasterBanishEvent(GripMasterBanishKind.Cancel,3,seq,int.MaxValue,int.MinValue,-23,x,-x);
        var d=new PressureDoorEvent { DoorId=int.MaxValue,Sequence=seq,DoorX=x,DoorY=-x,PlateX=-10,PlateY=x,Held=true };
        var b=new BossDialogueWire.Frame { Sequence=seq,Enemy=65535,Flags=1,X=x,Y=-x,Z=-5,Seconds=x,Text=new string('a',Math.Max(n,0))+"雪" };
        var f=new FuselierTrapWire.Record { enemy=65535,ordinal=65534,sequence=seq,kind=1,positionX=x,positionY=-x,positionZ=-3 };
        switch(k){
            case 0:return ()=>GripMasterBanishWire.Build(255,g);
            case 1:return ()=>PressureDoorWire.Build(WireProtocol.Magic,255,false,d);
            case 2:return ()=>BossDialogueWire.Encode(b,255);
            default:return ()=>FuselierTrapWire.Build(255,f);
        }
    }
}
}
'@
$code="using System;"+[char]10
foreach($v in 'OldW6','NewW6'){
    foreach($f in $fs){
        if($v -eq 'OldW6'){
            $src=(git show "dd062deb:$f") -join [char]10
            if($LASTEXITCODE){throw $f}
        }else{$src=Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $f)}
        $count=[regex]::Matches($src,'BitConverter\.GetBytes\(').Count
        if($count -ne $(if($v -eq 'OldW6'){7}else{0})){throw "$v $f $count"}
        $code+=($src -replace '(?m)^using System[^;]*;','' -replace 'namespace EtgMultiplayer\s*\{',"namespace $v { using System.Text; using System.Runtime.InteropServices;") + [char]10
    }
    $code+=$probe.Replace('VERSION',$v)+[char]10
}
$code+=@'
public static class CheckW6 {
    static string Result(Func<byte[]> encode){
        try{
            var a=encode();
            if(a==null)return "null";
            string bytes=BitConverter.ToString(a);
            var b=encode();
            a[0]^=255;
            if(bytes!=BitConverter.ToString(b))throw new Exception("shared packet");
            return bytes;
        }catch(ArgumentException e){return e.GetType().Name+":"+e.ParamName;}
    }
    static long Measure(Func<byte[]> encode){
        for(int i=0;i<500;i++)if(encode()==null)throw new Exception("invalid sample");
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<10000;i++)GC.KeepAlive(encode());
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }
    public static void Run(){
        for(int k=0;k<4;k++){
            foreach(float x in new float[]{0f,BitConverter.Int32BitsToSingle(int.MinValue),-1.25f,10000f,10001f,float.Epsilon,float.MinValue,float.MaxValue,BitConverter.Int32BitsToSingle(0x7fc12345),float.PositiveInfinity,float.NegativeInfinity})
            foreach(int n in new int[]{-1,0,897,898})
                if(Result(OldW6.Probe.Make(k,x,n))!=Result(NewW6.Probe.Make(k,x,n)))
                    throw new Exception("mismatch "+k+" "+x+" "+n);
            long a=Measure(OldW6.Probe.Make(k,-1.25f,0)), b=Measure(NewW6.Probe.Make(k,-1.25f,0));
            Console.WriteLine("{0}: {1} -> {2} bytes/10000",k,a,b);
            if(b>=a)throw new Exception("no reduction");
        }
    }
}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
[CheckW6]::Run()
} finally { Pop-Location }
