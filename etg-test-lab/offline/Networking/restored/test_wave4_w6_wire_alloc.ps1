$ErrorActionPreference = 'Stop'
function Resolve-EtgmSrc([string]$Path) {
    $leaf = [IO.Path]::GetFileName($Path)
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../../src') -Recurse -File -Force |
        Where-Object { $_.Name -ieq $leaf })
    if ($hits.Count -ne 1) { throw "Expected one $leaf under src, found $($hits.Count)" }
    $hits[0].FullName
}
function Extract($source, $pattern) {
    $m = [regex]::Match($source, $pattern, 'Singleline')
    if (!$m.Success) { throw "Missing encoder: $pattern" }
    $m.Value
}
function Fixture($name) {
    $writers = ''
    foreach ($part in 'Clover','SellPresentation','PlayerCosmicWire','LayoutBarrier') {
        $path = "src/EtgMultiplayer$part.cs"
        if ($name -eq 'Before') {
            $source = (git show "3dee28cc:$path") -join [char]10
            if ($LASTEXITCODE) { throw "git show failed: $path" }
        } else {
            $source = (Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $path)).Replace([string][char]13,'')
            if ($source.Contains('BitConverter.GetBytes(')) { throw $path }
            $writers += Extract $source ("\[StructLayout\(LayoutKind.Explicit\)\]\s+private struct " + $part + "Native32.*?\n        }")
        }
        switch ($part) {
            Clover {
                $clover = Extract $source 'byte\[\] packet = new byte\[12\];.*?(?=\n            SendWorldPacket)'
                $seqInput = if ($name -eq 'Before') { 'cloverReportSequence' } else {
                    if ($source -notmatch 'uint sequence = cloverGenerationReport\.BeginReport\(\);\s*byte\[\] packet = new byte\[12\];') {throw 'Clover report input'}
                    'sequence'
                }
                $msg = Extract $source 'private const byte MsgCloverReport = .*?;'
            }
            SellPresentation {
                $sell = Extract $source 'sale.packet = new byte.*?(?=\n            if \(sale.firstPacket)'
                $tail = Extract $source 'private const int SellPickupTailSize = .*?;'
            }
            PlayerCosmicWire {
                $cosmic = Extract $source 'internal const byte Message = .*?return packet;\n        }'
            }
            LayoutBarrier {
                $layout = Extract $source 'private void WriteLayoutHashToFloorReady.*?\n        }'
            }
        }
    }
    @"
public class $name {
    $writers
    $msg
    $tail
    $cosmic
    $layout
    const byte mySlot=255, ProtocolRevision=255;
    const uint Magic=WireProtocol.Magic;
    uint hashValue;
    uint LocalLayoutHash(){ return hashValue; }
    public byte[] Clover(uint $seqInput, byte held){
        $clover
        return packet;
    }
    class Sale { public uint revision; public float scale; public byte[] packet; }
    readonly Sale sale = new Sale();
    public byte[] Sell(byte[] definition,uint revision,float scale){
        sale.revision=revision; sale.scale=scale;
        $sell
        return sale.packet;
    }
    readonly Frame frame = new Frame { Slot=255, Flags=3 };
    public byte[] Cosmic(uint seq,string shader){
        frame.Sequence=seq; frame.Shader=shader;
        return Encode(frame,255);
    }
    public byte[] Layout(uint hash,byte[] target){
        hashValue=hash;
        WriteLayoutHashToFloorReady(target);
        return target;
    }
}
"@
}
Push-Location (Join-Path $PSScriptRoot '../../../..')
try {
    $code = "using System; using System.Text; using System.Runtime.InteropServices; using CloverWire=EtgMultiplayer.CloverWire; using SellWire=EtgMultiplayer.SellWire; static class WireProtocol { internal const uint Magic=0xf0123456u; }"
    $code += [IO.File]::ReadAllText((Resolve-EtgmSrc 'CloverWire.cs')) + [IO.File]::ReadAllText((Resolve-EtgmSrc 'SellWire.cs'))
    $code += Fixture Before
    $code += Fixture After
} finally { Pop-Location }
$code += @'
public static class W6 {
    static void Equal(byte[] a,byte[] b){
        if(a==null && b==null) return;
        if(a==null || b==null || a.Length!=b.Length) throw new Exception("length");
        for(int i=0;i<a.Length;i++) if(a[i]!=b[i]) throw new Exception("byte "+i);
    }
    static void Check(Func<byte[]> baseline,Func<byte[]> current){
        byte[] a=baseline(), b=current();
        Equal(a,b);
        byte[] c=current();
        Equal(a,c);
        if(b==null) return;
        if(Object.ReferenceEquals(b,c)) throw new Exception("alias");
        c[0]^=255; Equal(a,b);
    }
    static Type Failure(Func<byte[]> call){
        try{call();return null;} catch(Exception e){return e.GetType();}
    }
    static long Measure(Func<byte[]> fn){
        for(int i=0;i<2000;i++) GC.KeepAlive(fn());
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<10000;i++) GC.KeepAlive(fn());
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }
    static void Report(string label,Func<byte[]> baseline,Func<byte[]> current){
        long a=Measure(baseline), b=Measure(current);
        Console.WriteLine("{0} x10000: {1} -> {2} bytes",label,a,b);
        if(b>=a) throw new Exception(label);
    }
    public static void Run(){
        Before x=new Before(); After y=new After();
        foreach(uint u in new uint[]{0,1,0xffffffff,0x80000000,0x7fffffff,0x7fc12345,0xffc12345,0x7f800000,0xff800000,0xbf800000}){
            float f=BitConverter.ToSingle(BitConverter.GetBytes(u),0);
            Check(()=>x.Clover(u,7),()=>y.Clover(u,7));
            foreach(int size in new int[]{0,1,3,256}){
                byte[] d=new byte[size]; Array.Fill(d,(byte)165);
                Check(()=>x.Sell(d,u,f),()=>y.Sell(d,u,f));
            }
            foreach(string s in new string[]{"","星",new string('x',255),new string('x',256)})
                Check(()=>x.Cosmic(u,s),()=>y.Cosmic(u,s));
            for(int n=-1;n<=24;n++){
                byte[] a=n<0?null:new byte[n], b=n<0?null:new byte[n];
                if(n>=0){Array.Fill(a,(byte)165); Array.Fill(b,(byte)165);}
                Type error=Failure(()=>x.Layout(u,a));
                if(error!=Failure(()=>y.Layout(u,b)) || (error!=null)!=(n<20)) throw new Exception("bounds");
                Equal(a,b);
            }
        }
        byte[] buf=new byte[20];
        Report("Clover",()=>x.Clover(1,7),()=>y.Clover(1,7));
        Report("Sell",()=>x.Sell(buf,1,-1f),()=>y.Sell(buf,1,-1f));
        Report("Cosmic",()=>x.Cosmic(1,"abc"),()=>y.Cosmic(1,"abc"));
        Report("Layout",()=>x.Layout(1,buf),()=>y.Layout(1,buf));
    }
}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
[W6]::Run()
'PASS'
