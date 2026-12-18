$ErrorActionPreference = 'Stop'
function Resolve-EtgmSrc([string]$Path) {
    $leaf = [IO.Path]::GetFileName($Path)
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force |
        Where-Object { $_.Name -ieq $leaf })
    if ($hits.Count -ne 1) { throw "Expected one $leaf under src, found $($hits.Count)" }
    $hits[0].FullName
}
Set-Location "$PSScriptRoot/../../.."
function Slice([string]$s,[string]$a,[string]$b) {
    $start=$s.IndexOf($a)
    $end=$s.IndexOf($b,$start)
    if($start -lt 0 -or $end -le $start){throw "Missing $a or $b"}
    $s.Substring($start,$end-$start)
}
function Source($ns) {
    $c,$b,$s=foreach($file in 'CrestWire','BeholsterChargeWire','Session'){
        $p="src/EtgMultiplayer$file.cs"
        if($ns -eq 'Old'){
            $src=(git show "9511495d:$p") -join [Environment]::NewLine
            if($LASTEXITCODE){throw $p}
            $count=[regex]::Matches($src,"BitConverter\.GetBytes\(").Count; Write-Host "$file $count -> 0"
        }else{
            $src=Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $p)
            if($src.Contains('BitConverter.GetBytes(')){throw $p}
        }
        $src
    }
    $crestBuild=(Slice $c 'public struct CrestDoorEvent' 'public static bool TryRead(')
    $crestRequest=(Slice $c 'public static byte[] BuildRequest' 'public static bool TryReadRequest')
    $chargeEncode=(Slice $b 'public static class BeholsterChargeWire' 'public static bool TryRead(')
    $start=if($ns -eq 'Old'){'private static uint PayloadHash'}else{'[System.Runtime.InteropServices.StructLayout'}
    $rosterWrites=(Slice $s $(if($ns -eq 'Old'){'Array.Copy(BitConverter.GetBytes(rosterRevision)'}else{'new SessionWireBits { U = rosterRevision'}) 'Array.Copy(wireSessionId.ToByteArray()')
    $sessionHash=(Slice $s $start 'private static uint PosePayloadHash')
    @"
namespace $ns {
    static class WireProtocol { public const uint Magic = 0x89abcdefu; }
$crestBuild
$crestRequest
    }
$chargeEncode
    }
    public static class Probe {
$sessionHash
        public static uint Session(float x,float y,float z,byte[] packet,uint rosterRevision,uint sessionEpoch,bool sessionStarted){
$rosterWrites
            return PayloadHash(x,y,z,255,0,2,128);
        }
        public static byte[] Crest(bool request,int id,uint seq,float x,float y){
            if(request) return CrestDoorWire.BuildRequest(seq,255,3,id,seq,x,y);
            return CrestDoorWire.Build(seq,255,new CrestDoorEvent{Id=id,Sequence=seq,X=x,Y=y});
        }
        public static Func<byte[]> Charge(int count,float x){
            var frame=new BeholsterChargeWire.Frame{Enemy=65535,Sequence=uint.MaxValue,Sprites=new BeholsterChargeWire.Sprite[count]};
            for(int i=0;i<count;i++)frame.Sprites[i]=new BeholsterChargeWire.Sprite{
                Id=(uint)(i+1),Collection=uint.MaxValue,Frame=65535,Kind=1,Flags=7,
                X=x,Y=-10000,Z=10000,Angle=-360,ScaleX=16,ScaleY=-16,Height=128};
            return delegate{return BeholsterChargeWire.Encode(frame,255);};
        }
    }
}
"@
}
$code="using System; using System.Collections.Generic;"+(Source Old)+(Source Current)+@'
public static class Wave4 {
    static void Check(bool ok){if(!ok)throw new Exception("Mismatch");}
    static void Equal(byte[] a,byte[] b){
        Check(a.Length==b.Length);
        for(int i=0;i<a.Length;i++)Check(a[i]==b[i]);
    }
    static void Compare(Func<byte[]> baseline,Func<byte[]> current,bool reject){
        var a=baseline();var b=current();
        if(reject){Check(a==null && b==null);return;}
        Equal(a,b);
        var c=current(); b[0]^=1; Equal(a,c);
    }
    static long Measure(Action action){
        for(int i=0;i<1000;i++)action();
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<10000;i++)action();
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }
    static void Report(string name,Action before,Action after){
        long a=Measure(before),b=Measure(after);
        Console.WriteLine("{0} 10000 iterations: {1} -> {2} B",name,a,b);
        Check(b<a);
    }
    static uint sink;
    public static void Run(){
        byte[] a=new byte[40],b=new byte[40];
        float[] values={0,BitConverter.Int32BitsToSingle(int.MinValue),-1,10000,10001,float.MaxValue,float.MinValue,
            float.Epsilon,float.PositiveInfinity,float.NegativeInfinity,BitConverter.Int32BitsToSingle(0x7fcabcde)};
        for(int i=0;i<values.Length;i++){
            float x=values[i],y=values[(i+1)%values.Length],z=values[(i+2)%values.Length];
            foreach(int id in new int[]{int.MinValue,-1,0,1,int.MaxValue}){
                uint seq=unchecked((uint)id);
                foreach(bool flag in new bool[]{false,true}){
                    Compare(()=>Old.Probe.Crest(flag,id,seq,x,y),()=>Current.Probe.Crest(flag,id,seq,x,y),false);
                    Check(Old.Probe.Session(x,y,z,a,seq,~seq,flag)==Current.Probe.Session(x,y,z,b,seq,~seq,flag));
                    Equal(a,b);
                }
            }
            foreach(int n in new int[]{0,1,16,17})
                Compare(Old.Probe.Charge(n,x),Current.Probe.Charge(n,x),n>16 || (n>0 && !(Math.Abs(x)<=10000)));
        }
        Report("Crest pair",()=>{Old.Probe.Crest(false,-1,2,3,4);Old.Probe.Crest(true,-1,2,3,4);},
            ()=>{Current.Probe.Crest(false,-1,2,3,4);Current.Probe.Crest(true,-1,2,3,4);});
        var oldCharge=Old.Probe.Charge(1,-1);var newCharge=Current.Probe.Charge(1,-1);
        Report("Charge one sprite",()=>oldCharge(),()=>newCharge());
        Report("Session hash + two writes",()=>sink=Old.Probe.Session(1,2,3,a,4,5,true),
            ()=>sink=Current.Probe.Session(1,2,3,b,4,5,true));
        Check(sink!=0);
        Console.WriteLine("PASS");
    }
}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+'
[Wave4]::Run()
