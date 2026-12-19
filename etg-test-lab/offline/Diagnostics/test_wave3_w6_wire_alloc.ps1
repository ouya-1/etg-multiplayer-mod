$ErrorActionPreference = 'Stop'
function Resolve-EtgmSrc([string]$Path) {
    $leaf = [IO.Path]::GetFileName($Path)
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force |
        Where-Object { $_.Name -ieq $leaf })
    if ($hits.Count -ne 1) { throw "Expected one $leaf under src, found $($hits.Count)" }
    $hits[0].FullName
}
Push-Location ((Join-Path $PSScriptRoot '../../..'))
try {
    $code = @'
using System;
using A = Old.EtgMultiplayer;
using B = New.EtgMultiplayer;
'@
    foreach ($side in 'Old','New') {
        $code += "`nnamespace $side.EtgMultiplayer { static class WireProtocol { public const uint Magic = 0xABCD1234u; public const int MaxInnerPayload = 1164; } }"
        foreach ($name in 'Fireplace','RatTheft','BulletKing','BossActorVisual') {
            $path = "src/EtgMultiplayer${name}Wire.cs"
            if ($side -eq 'Old') {
                $src = (git show "232b292c:$path") -join "`n"
                if ($LASTEXITCODE) { throw $path }
            } else {
                $src = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $path)
                if ($src.Contains('BitConverter.GetBytes(')) { throw $path }
            }
            $code += "`nnamespace $side {`n$src`n}"
        }
        $code += (@'
namespace SIDE.EtgMultiplayer {
    static class Inputs {
        public static byte[] Fire(float x, float y, int id) {
            return FireplaceWire.Build(uint.MaxValue,255,id<0,new FireplaceEvent {
                Id=id, Sequence=unchecked((uint)id), X=x, Y=y, Flags=255, Slot=1
            });
        }
        public static byte[] Rat(float x, float y, int id, string name) {
            return RatTheftVisualWire.Write(255,1,1,id,x,y,name);
        }
        public static byte[] Boss(float x, float y, int id) {
            return BossActorVisualWire.Build(1,id<0,unchecked((ushort)id),unchecked((uint)id),255,2,x,y);
        }
        static BulletKingToadieWire.Batch Batch(int n, short dx) {
            var b = new BulletKingToadieWire.Batch { Records=new BulletKingToadieWire.Record[n] };
            for(int i=0;i<n;i++) b.Records[i]=new BulletKingToadieWire.Record {
                Id=(ushort)(65535-i), Kind=2, Flags=1, DirectionX=dx, DirectionY=1000, Sequence=uint.MaxValue-(uint)i
            };
            return b;
        }
        public static byte[] King(int n, short dx) {
            return BulletKingToadieWire.Encode(Batch(n,dx),255);
        }
        static readonly BulletKingToadieWire.Batch One=Batch(1,-1000);
        public static byte[] KingOne() { return BulletKingToadieWire.Encode(One,255); }
    }
}
'@).Replace('SIDE',$side)
    }
    $code += @'
public static class W6 {
    static int cases;
    static void Check(byte[] a, byte[] b) {
        cases++;
        if (a==null && b==null) return;
        if (a==null || b==null || a.Length!=b.Length) throw new Exception("length/null "+cases);
        for(int i=0;i<a.Length;i++) if(a[i]!=b[i]) throw new Exception("case "+cases+" byte "+i);
    }
    static long Measure(Func<byte[]> encode) {
        for(int i=0;i<1024;i++) encode();
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<10000;i++) encode();
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }
    static void Bench(string name, Func<byte[]> old, Func<byte[]> current) {
        byte[] a=old(), b=current(), c=current();
        if(a==null || Object.ReferenceEquals(b,c)) throw new Exception(name);
        Check(a,b);
        b[0]^=255;
        Check(a,c);
        long before=Measure(old), after=Measure(current);
        Console.WriteLine("{0} bytes/10000: {1} -> {2}",name,before,after);
        if(after>=before) throw new Exception(name);
    }
    public static void Run() {
        float[] fs={0f,BitConverter.Int32BitsToSingle(int.MinValue),-1.25f,float.Epsilon,float.MinValue,float.MaxValue,
            BitConverter.Int32BitsToSingle(0x7fc01234),float.PositiveInfinity,float.NegativeInfinity};
        foreach(float x in fs) foreach(float y in fs) foreach(int id in new int[]{int.MinValue,-1,0,1,int.MaxValue}) {
            Check(A.Inputs.Fire(x,y,id),B.Inputs.Fire(x,y,id));
            Check(A.Inputs.Boss(x,y,id),B.Inputs.Boss(x,y,id));
            Check(A.Inputs.Rat(x,y,id,"鼠"),B.Inputs.Rat(x,y,id,"鼠"));
        }
        foreach(string s in new string[]{null,"",new string('X',128),new string('Y',127)+"鼠"})
            Check(A.Inputs.Rat(-1,2,1,s),B.Inputs.Rat(-1,2,1,s));
        foreach(int n in new int[]{0,1,8,96,97})
            foreach(short dx in new short[]{short.MinValue,-1001,-1000,-1,0,1000,1001,short.MaxValue})
                Check(A.Inputs.King(n,dx),B.Inputs.King(n,dx));
        Bench("Fireplace",()=>A.Inputs.Fire(-1,2,-1),()=>B.Inputs.Fire(-1,2,-1));
        Bench("RatTheft",()=>A.Inputs.Rat(-1,2,1,"abc"),()=>B.Inputs.Rat(-1,2,1,"abc"));
        Bench("BulletKing",A.Inputs.KingOne,B.Inputs.KingOne);
        Bench("BossActorVisual",()=>A.Inputs.Boss(-1,2,1),()=>B.Inputs.Boss(-1,2,1));
        Console.WriteLine("PASS: {0} comparisons",cases);
    }
}
'@
    Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+'
    [W6]::Run()
} finally {
    Pop-Location
}
