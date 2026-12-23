# Offline PowerShell 7 fixture. Compile only the real encoder/validation and hash paths.
$ErrorActionPreference = 'Stop'
function Resolve-EtgmSrc([string]$Path) {
    $leaf = [IO.Path]::GetFileName($Path)
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force |
        Where-Object { $_.Name -ieq $leaf })
    if ($hits.Count -ne 1) { throw "Expected one $leaf under src, found $($hits.Count)" }
    $hits[0].FullName
}
function Slice([string]$source, $start, $end) {
    $a = $source.IndexOf($start, [StringComparison]::Ordinal)
    $b = $source.IndexOf($end, $a, [StringComparison]::Ordinal)
    if ($a -lt 0 -or $b -le $a) { throw "Missing range $start .. $end" }
    $source.Substring($a, $b - $a)
}

$fixture = @'
public static class Cases {
    static readonly HelicopterDeathWire.Frame heli = new HelicopterDeathWire.Frame {
        Enemy=65535, Sequence=uint.MaxValue, StartedMs=0x80000001,
        Records=new [] { new HelicopterDeathWire.Record {
            source=65535, sequence=uint.MaxValue, channel=1, frame=int.MaxValue,
            clip="动画", y=-100000f, directionX=-0.0f } }
    };
    static readonly GullOutroWire.Frame gull = new GullOutroWire.Frame { Enemy=65535, Sequence=uint.MaxValue };
    static readonly ProjectileDescriptorWire2[] entries = {
        new ProjectileDescriptorWire2 { kind=255, template=65535, guid=new string('a',64) },
        new ProjectileDescriptorWire2 { kind=0, template=32769, guid=null }
    };
    public static void Setup(int count) {
        gull.Parts = new GullOutroWire.Part[count];
        for (int i=0;i<count;i++) gull.Parts[i] = new GullOutroWire.Part {
            Id=(byte)i, Sprite=65535, Collection=uint.MaxValue, Height=-10000, Angle=-0.0f };
    }
    public static byte[][] Encode(int path, float x, int n) {
        switch (path) {
            case 0: return new [] {
                LordOfTheJammedRules.BuildPulsePacket(255,uint.MaxValue,n,n),
                LordOfTheJammedRules.BuildStatePacket(0,0x80000001,n>0,x,n,uint.MaxValue) };
            case 1:
                heli.X=x;
                return new [] { HelicopterDeathWire.Encode(heli,255) };
            case 2:
                uint hash=ProjectileDescriptorCatalog.Fingerprint(entries);
                return new [] {
                    ProjectileDescriptorCatalog.BuildCatalogRequest(uint.MaxValue,255,65535,hash),
                    ProjectileDescriptorCatalog.BuildCatalogChunk(0x87654321,255,65535,0,1,2,hash,entries,0,2),
                    ProjectileDescriptorCatalog.BuildCatalogChunk(0,0,0,0,1,0,0,entries,0,3) };
            default:
                if (gull.Parts.Length>0) gull.Parts[0].X=x;
                return GullOutroWire.Encode(gull,255);
        }
    }
}
'@

function BuildSource($ns) {
    $s = foreach ($name in 'LordOfTheJammed','HelicopterDeathWire','ProjectileDescriptor','GullOutroWire') {
        $file = "src/EtgMultiplayer$name.cs"
        if ($ns -eq 'Old') {
            $raw = (git show "dd062deb:$file") -join "`n"
            if ($LASTEXITCODE) { throw "git show failed: $file" }
            $hits = [regex]::Matches($raw, 'BitConverter\.GetBytes\(').Count
            Write-Host "${name}: $hits -> 0"
        } else {
            $sourcePath = if ($name -eq 'LordOfTheJammed') {
                Join-Path $PSScriptRoot '../../../src/Networking/EtgMultiplayerLordOfTheJammedRules.cs'
            } else { Resolve-EtgmSrc $file }
            $raw = Get-Content -Raw -LiteralPath $sourcePath
            if ($raw.Contains('BitConverter.GetBytes(')) { throw $file }
        }
        $raw
    }
    "namespace $ns {"
    # Fixed protocol inputs shared by both builds, no dependency on other source files.
    'static class WireProtocol { public const uint Magic=0x81234567; public const byte Revision=255; public const int MaxInnerPayload=1200; }'
    Slice $s[0] 'public static class LordOfTheJammedRules' 'public static bool IsPulseShape'
    '}'
    Slice $s[1] 'public static class HelicopterDeathWire' 'public static bool TryRead'
    Slice $s[1] 'private static bool ValidFrame(' "`n    }"
    '}'
    Slice $s[2] 'public struct ProjectileDescriptorWire2' 'public static bool ValidateCatalogRequest'
    Slice $s[2] 'public static byte[] BuildCatalogChunk' 'public static bool ValidateCatalogChunk'
    Slice $s[2] 'public static int Compare(' 'public static uint IdOf'
    '}'
    Slice $s[3] 'public static class GullOutroWire' 'public sealed class Assembler'
    '}'
    $fixture
    '}'
}

$runner = @'
public static class WireCheck {
    delegate byte[][] Encode(int path, float x, int n);
    static void Equal(byte[][] a, byte[][] b) {
        if (a==null && b==null) return;
        if (a==null || b==null || a.Length!=b.Length) throw new Exception("chunk mismatch");
        for (int i=0;i<a.Length;i++) {
            if (a[i]==null && b[i]==null) continue;
            if (a[i]==null || b[i]==null || a[i].Length!=b[i].Length) throw new Exception("size mismatch");
            for (int j=0;j<a[i].Length;j++)
                if (a[i][j]!=b[i][j]) throw new Exception("byte mismatch at "+j);
        }
    }
    static long Measure(Encode encode,int path) {
        for(int i=0;i<500;i++) encode(path,-1,65536);
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<1000;i++) encode(path,-1,65536);
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }
    public static void Run() {
        long before=0,after=0;
        for(int path=0;path<4;path++) {
            foreach(int count in new int[]{0,23,24,102,103}) {
                Old.Cases.Setup(count); Current.Cases.Setup(count);
                foreach(int n in new int[]{int.MinValue,-1,0,255,65535,int.MaxValue})
                foreach(float x in new float[]{0f,BitConverter.Int32BitsToSingle(int.MinValue),-1,10000,100001,
                    float.Epsilon,float.MaxValue,float.NaN,BitConverter.Int32BitsToSingle(0x7fc12345),
                    float.PositiveInfinity,float.NegativeInfinity})
                    Equal(Old.Cases.Encode(path,x,n),Current.Cases.Encode(path,x,n));
            }
            Old.Cases.Setup(24); Current.Cases.Setup(24);
            byte[][] saved=Current.Cases.Encode(path,-1,1);
            byte[][] fresh=Current.Cases.Encode(path,-1,1);
            if(saved==null || saved[0]==null || saved==fresh) throw new Exception("missing or shared output");
            foreach(byte[] packet in fresh) if(packet!=null) packet[0]^=255;
            Equal(Old.Cases.Encode(path,-1,1),saved);
            long old=Measure(Old.Cases.Encode,path), now=Measure(Current.Cases.Encode,path);
            if(now>=old) throw new Exception("allocation regression");
            Console.WriteLine("{0}: {1} -> {2} B / 1000",path,old,now);
            before+=old; after+=now;
        }
        Console.WriteLine("PASS total: {0} -> {1} B",before,after);
    }
}
'@
Push-Location (Join-Path $PSScriptRoot '../../..')
try {
    $code = @('using System; using System.Text; using System.Collections.Generic;'
        BuildSource Old
        BuildSource Current
        $runner
    ) -join "`n"
    Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+'
    [WireCheck]::Run()
} finally { Pop-Location }
