#requires -Version 7
$ErrorActionPreference = 'Stop'
function Resolve-EtgmSrc([string]$Path) {
    $leaf = [IO.Path]::GetFileName($Path)
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force |
        Where-Object { $_.Name -ieq $leaf })
    if ($hits.Count -ne 1) { throw "Expected one $leaf under src, found $($hits.Count)" }
    $hits[0].FullName
}
$names = 'NpcBlockner','Adrenaline','PlayerArmorDrop','Kickable'
$fixture = @"
namespace VERSION {
    static class WireProtocol { public const uint Magic = 0xFE12AB34u; }
    struct PacketSlice {
        readonly byte[] data;
        public PacketSlice(byte[] packet) { data = packet; }
        public int Length { get { return data == null ? 0 : data.Length; } }
        public byte this[int i] { get { return data[i]; } }
        public uint ReadUInt32(int i) { return BitConverter.ToUInt32(data,i); }
        public int ReadInt32(int i) { return BitConverter.ToInt32(data,i); }
        public float ReadSingle(int i) { return BitConverter.ToSingle(data,i); }
    }
    static class Cases {
        static readonly NpcBlocknerFrame frame = new NpcBlocknerFrame();
        public static byte[] Encode(int path, int n, uint u, float x) {
            byte r = unchecked((byte)n);
            switch(path) {
                case 0:
                    frame.Id=n; frame.Enemy=~n; frame.Sequence=u; frame.Attempt=~u;
                    frame.Slot=r; frame.Phase=(byte)(u%6); frame.Request=(u&1)!=0;
                    frame.Rewarded=(u&2)!=0; frame.X=x; frame.Y=-x; frame.Facing=x;
                    return NpcBlocknerWire.Write(frame,r);
                case 1: return AdrenalineWire.BuildAttempt(r,r,new AdrenalineAttempt {
                    RoomKey=n, Generation=u, Sequence=~u });
                case 2: return AdrenalineWire.BuildSnapshot(r,new AdrenalineSnapshot {
                    Sequence=u, RoomCount=~n, Multiplier=x });
                case 3: return PlayerArmorDropWire.Build(new PlayerArmorDropEvent {
                    Slot=r, Alternate=(u&1)!=0, Sequence=u, X=x,Y=-x,Z=x,Height=x,Spin=-x },r);
                default: return KickableWire.Build(~u,r,(u&1)!=0,new KickableEvent {
                    Id=n,Slot=r,Sprite=~n,Sequence=u,X=x,Y=-x,Z=x,Flags=r });
            }
        }
    }
}
"@
$source = "using System;`nusing System.Runtime.InteropServices;`n"
foreach ($version in 'Before','After') {
    foreach ($name in $names) {
        $file = "src/EtgMultiplayer${name}Wire.cs"
        if ($version -eq 'Before') {
            $code = (git -C "$PSScriptRoot/../../.." show "dd062deb:$file") -join "`n"
            if ($LASTEXITCODE) { throw "Missing baseline: $file" }
        } else {
            $code = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $file)
            if ($code.Contains('BitConverter.GetBytes(')) { throw $file }
        }
        $source += ($code -replace '(?m)^using .*;','').Replace('namespace EtgMultiplayer',"namespace $version") + "`n"
    }
    $source += $fixture.Replace('VERSION',$version) + "`n"
}
$source += @"
public static class W5Check {
    delegate byte[] Encoder(int path, int n, uint u, float x);
    static byte[] sink;
    static long Measure(Encoder encode, int path, int count) {
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i=0; i<count; i++) sink = encode(path,-i,(uint)i,-1.25f);
        long bytes = GC.GetAllocatedBytesForCurrentThread()-start;
        GC.KeepAlive(sink);
        return bytes;
    }
    public static void Run() {
        int[] numbers = {int.MinValue,-1,0,1,255,65535,int.MaxValue};
        float[] values = {0f,-0f,float.NaN,float.PositiveInfinity,float.NegativeInfinity,
            float.Epsilon,float.MinValue,float.MaxValue,-3.75f,1f,
            BitConverter.ToSingle(new byte[]{0x45,0x23,0xc1,0x7f},0)};
        int[] sizes = {40,20,20,32,40};
        for (int p=0; p<sizes.Length; p++) {
            foreach (int n in numbers) foreach (float x in values) {
                uint u = unchecked((uint)n);
                byte[] expected = Before.Cases.Encode(p,n,u,x);
                byte[] a = After.Cases.Encode(p,n,u,x);
                byte[] b = After.Cases.Encode(p,~n,~u,-x);
                if (a == b || a.Length != sizes[p] || expected.Length != a.Length)
                    throw new Exception("Ownership/length path "+p);
                for (int j=0;j<a.Length;j++) {
                    b[j] ^= 255;
                    if (a[j]!=expected[j]) throw new Exception("Mismatch path "+p+" offset "+j);
                }
            }
            Measure(Before.Cases.Encode,p,1000); Measure(After.Cases.Encode,p,1000);
            long oldBytes=Measure(Before.Cases.Encode,p,10000);
            long newBytes=Measure(After.Cases.Encode,p,10000);
            Console.WriteLine("path {0}: {1} -> {2} bytes / 10000",p,oldBytes,newBytes);
            if (newBytes>=oldBytes) throw new Exception("No allocation reduction");
        }
    }
}
"@
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5'
[W5Check]::Run()
