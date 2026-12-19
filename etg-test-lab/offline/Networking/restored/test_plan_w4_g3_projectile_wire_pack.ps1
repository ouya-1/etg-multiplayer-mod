$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$wire = Get-Content -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerProjectileWire.cs') -Raw
$protocol = Get-Content -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerProtocol.cs') -Raw
$sender = Get-Content -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerProjectileSnapshotRoute.cs') -Raw
# Compile the production packing branch and actual envelope validator/decoder, without Unity.
$layout = [regex]::Match($protocol,'(?ms)^    internal static class ShotRecordLayout\b.*?^    }').Value
$branch = [regex]::Match($sender,'(?ms)^            int mask;\r?\n            int packedLength = ProjectileWire.GetPackedRecordsLength\(packet, ProjectileHeaderSize, out mask\);.*?^            return packet;').Value
$state = Get-Content -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerProjectilesState.cs') -Raw
$source = Get-Content -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerProjectiles.cs') -Raw
$buffer = [regex]::Matches($state,'(?m)^        internal readonly byte\[\]\[\] packedProjectileChunks = [^;]+;').Value
$dimensions = [regex]::Matches($source,'(?m)^        internal const int (?:ProjectileHeaderSize|ProjectileRecordSize|MaxProjectileSnapshotRecords) = \d+;').Value
if (@($buffer).Count -ne 1 -or @($dimensions).Count -ne 3) { throw 'Missing or ambiguous production packing storage' }
$constants = [regex]::Matches($protocol,'public const (?:uint Magic|byte Revision|int EnvelopeSize) = [^;]+;').Value -join "`n"
if (!$layout -or !$branch -or !$constants) { throw 'Missing production code' }
Add-Type -CompilerOptions "/langversion:5" -TypeDefinition @"
$wire
namespace EtgMultiplayer {
static class WireProtocol { $constants }
$layout
internal static class EtgMultiplayerPlugin { $($dimensions -join [Environment]::NewLine) }
internal sealed class PackingState { $buffer }
public static class BurstCheck {
    const int ProjectileHeaderSize = EtgMultiplayerPlugin.ProjectileHeaderSize;
    static readonly PackingState projectilesState = new PackingState();
    static byte[] Send(byte[] packet) {
$branch
    }
    static byte[] Sample(int count, int mask) {
        byte[] p = new byte[16+52*count];
        new Random(139+count).NextBytes(p);
        ProjectileWire.WriteUInt32(p,0,WireProtocol.Magic);
        p[4]=0x30; p[5]=WireProtocol.Revision; p[6]=(byte)count; p[7]=0;
        for(int row=1;row<count;row++){
            Buffer.BlockCopy(p,16,p,16+row*52,52);
            for(int c=0;c<13;c++)
                if((mask & (1<<c))!=0) p[16+row*52+4*c+c%4]^=(byte)row;
        }
        return p;
    }
    static void Check(bool ok) { if(!ok) throw new Exception("Wire assertion failed"); }
    static bool Valid(byte[] p) {
        return ShotRecordLayout.IsPackedAt(p,0,p.Length,0x30)
            && ShotRecordLayout.IsCompleteAt(p,0,p.Length,0x30);
    }
    static void RoundTrip(byte[] full) {
        byte[] p=Send(full);
        Check(p.Length<full.Length && Valid(p));
        byte[] dst=new byte[ShotRecordLayout.ExpandedLengthAt(p,0,0x30)];
        ShotRecordLayout.ExpandIntoAt(p,0,p.Length,0x30,dst);
        Check(dst.Length==full.Length);
        for(int i=0;i<dst.Length;i++) Check(dst[i]==full[i]);
    }
    static long Measure(byte[][] samples,bool old,out long bytes) {
        bytes=0;
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<10000;i++){
            byte[] p=samples[i%samples.Length];
            // Existing sender already pooled exact lengths; only the threshold changed.
            bytes+=(old && p[6]<4 ? p : Send(p)).Length;
        }
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }
    public static string Run(){
        for(int n=0;n<=22;n++){
            byte[] raw=Sample(n,n<2?0:8191);
            Check(Object.ReferenceEquals(raw,Send(raw)));
            if(n<2) continue;
            foreach(int m in new int[]{0,1,4096,5461,2730,8190,127}) RoundTrip(Sample(n,m));
        }
        byte[] good=Send(Sample(3,7));
        foreach(int n in new int[]{0,1,23,127}){
            byte[] bad=(byte[])good.Clone(); bad[6]=(byte)(128+n); Check(!Valid(bad));
        }
        foreach(ushort m in new ushort[]{0,8191,8192,65535}){
            byte[] bad=(byte[])good.Clone(); ProjectileWire.WriteUInt16(bad,68,m); Check(!Valid(bad));
        }
        foreach(int size in new int[]{6,69,good.Length-1,good.Length+1}){
            byte[] bad=(byte[])good.Clone(); Array.Resize(ref bad,size); Check(!Valid(bad));
        }
        byte[][] samples={Sample(2,127),Sample(3,127),Sample(4,127),Sample(16,127)};
        foreach(byte[] p in samples) RoundTrip(p);
        Check(Send(samples[0]).Length==98 && Send(samples[1]).Length==126);
        long before,after;
        Measure(samples,true,out before); Measure(samples,false,out after);
        long a=Measure(samples,true,out before),b=Measure(samples,false,out after);
        Check(before-after==170000 && b==0);
        return "PASS 2..22 round-trip, malformed and raw fallback; 2:120->98 3:172->126; 10000 bursts (2/3/4/16, 7 varying columns), inner bytes "+before+"->"+after+", warmed sender GC bytes "+a+"->"+b;
    }
}
}
"@
[EtgMultiplayer.BurstCheck]::Run()
