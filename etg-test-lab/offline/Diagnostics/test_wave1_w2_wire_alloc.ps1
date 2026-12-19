# Run from the repository root under PowerShell 7. Isolate codecs from game dependencies.
$ErrorActionPreference = 'Stop'
function Resolve-EtgmSrc([string]$Path) {
    $leaf = [IO.Path]::GetFileName($Path)
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force |
        Where-Object { $_.Name -ieq $leaf })
    if ($hits.Count -ne 1) { throw "Expected one $leaf under src, found $($hits.Count)" }
    $hits[0].FullName
}
$code = "using System; using System.Collections.Generic; using System.Runtime.InteropServices;"
foreach ($ns in 'Before','After') {
    # Shared sentinel header constants; protocol source is not required.
    $code += "namespace $ns { static class WireProtocol { public const uint Magic=0xFEDCBA98u; public const byte Revision=255; }"
    foreach ($name in 'Jammed','DoorLockWire','MovingHazardWire') {
        $path = "src/EtgMultiplayer$name.cs"
        if ($ns -eq 'Before') {
            $source = (git show "9511495d:$path") -join [char]10
            if ($LASTEXITCODE) { throw $path }
        } else {
            $currentPath = if ($name -eq 'Jammed') {
                Join-Path $PSScriptRoot '../../../src/Networking/EtgMultiplayerJammedRules.cs'
            } else { Resolve-EtgmSrc $path }
            $source = Get-Content -Raw -LiteralPath $currentPath
            if ($source.Contains('BitConverter.GetBytes(')) { throw $path }
        }
        $source = $source.Substring($source.IndexOf('namespace EtgMultiplayer'))
        $source = $source.Substring($source.IndexOf('{')+1)
        if ($name -eq 'Jammed') {
            $source = $source.Substring(0,$source.IndexOf('public static bool IsAssignShape(')) + "}"
        } elseif ($name -eq 'MovingHazardWire') {
            $source = $source.Substring(0,$source.IndexOf('public static bool Valid(')) +
                $source.Substring($source.IndexOf('private static void WriteUInt16('))
            $source = $source.Substring(0,$source.LastIndexOf('}')).Replace('private static void WriteSingle','internal static void WriteSingle')
        } else {
            $source = $source.Substring(0,$source.LastIndexOf('}'))
        }
        $code += $source + [char]10
    }
    $code += "}"
}
$cases = @'
namespace NS {
    static class Cases {
        static int[] ids = { 12, -1, 0, 65535 };
        static byte[] flags = { 0, 255 };
        static MovingHazardWire.Record[] rows = new MovingHazardWire.Record[1];
        public static byte[] Run(int k, float f) {
            switch (k) {
                case 0: return JammedRules.BuildAssignPacket(255,uint.MaxValue,65535,-1,true,true,false,f,-f,f,-f);
                case 1: return JammedRules.BuildStatePacket(0,0,ids,flags,1,2,1,3);
                case 2: return DoorLockWire.BuildRequest(uint.MaxValue,1,1,int.MinValue,f,-f,0);
                case 3: return DoorLockWire.BuildState(2,1,int.MaxValue,0,f,-f,255,1,255,3);
                case 4:
                    rows[0] = new MovingHazardWire.Record { Id=int.MaxValue, Kind=1, X=f, Y=-8192, Value=-360000, CurrentIndex=65535 };
                    return MovingHazardWire.Encode(uint.MaxValue,255,rows);
                default:
                    byte[] buffer = new byte[6];
                    MovingHazardWire.WriteSingle(buffer,1,f);
                    return buffer;
            }
        }
    }
}
'@
$code += $cases.Replace('NS','Before') + $cases.Replace('NS','After')
$code += @'
public static class W2 {
    static void Equal(byte[] a, byte[] b) {
        if (a == null && b == null) return;
        if (a == null || b == null || a.Length != b.Length || a == b) throw new Exception("shape or alias");
        for(int i=0;i<a.Length;i++) if(a[i]!=b[i]) throw new Exception("byte "+i);
    }
    static long Measure(Func<int,float,byte[]> run,int k,int n) {
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<n;i++) GC.KeepAlive(run(k,-1.25f));
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }
    public static void Check() {
        string[] labels={"Assign","State","Request","DoorState","Hazard","Single"};
        foreach(int bits in new int[]{0,int.MinValue,1,-1,0x7fc01234,0x7f800000,unchecked((int)0xff800000),0x7f7fffff,0x46000000,0x46000001,unchecked((int)0xbfa00000)}) {
            float f=BitConverter.Int32BitsToSingle(bits);
            for(int k=0;k<labels.Length;k++) {
                byte[] a=Before.Cases.Run(k,f), b=After.Cases.Run(k,f);
                Equal(a,b);
                byte[] c=After.Cases.Run(k,f);
                Equal(b,c);
                if(c!=null) c[0]^=255;
                Equal(a,b);
            }
        }
        for(int k=0;k<5;k++) {
            Measure(Before.Cases.Run,k,2000);
            Measure(After.Cases.Run,k,2000);
            long oldBytes=Measure(Before.Cases.Run,k,10000);
            long newBytes=Measure(After.Cases.Run,k,10000);
            Console.WriteLine("{0} 10000 calls: {1} -> {2} B",labels[k],oldBytes,newBytes);
            if(newBytes<=0 || newBytes>=oldBytes) throw new Exception(labels[k]);
        }
    }
}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
[W2]::Check()
