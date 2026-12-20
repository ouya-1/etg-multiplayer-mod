$ErrorActionPreference = 'Stop'
function Resolve-EtgmSrc([string]$Path) {
    $leaf = [IO.Path]::GetFileName($Path)
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force |
        Where-Object { $_.Name -ieq $leaf })
    if ($hits.Count -ne 1) { throw "Expected one $leaf under src, found $($hits.Count)" }
    $hits[0].FullName
}
$root = (Join-Path $PSScriptRoot '../../..')
function Extract($source, $pattern) {
    $m = [regex]::Match($source, "(?ms)$pattern")
    if (!$m.Success) { throw "Missing source: $pattern" }
    $m.Value
}

$code = "using System; using System.Text; using System.Runtime.InteropServices;"
foreach ($version in 'Before','After') {
    $code += "namespace $version {"
    $code += @'
static class WireProtocol {
    public const uint Magic = 0xFEDCBA98;
    public const int MaxInnerPayload = 1024;
    public const byte MsgEnemyTransmogrify = 42;
}
'@
    foreach ($name in 'CompatChestReconnect','SellDelivery','TorchWire','EnemyTransmogrifyWire') {
        $path = "src/EtgMultiplayer$name.cs"
        if ($version -eq 'Before') {
            $s = (git -C $root show "dd062deb:$path") -join [Environment]::NewLine
            if ($LASTEXITCODE) { throw $path }
        } else { $s = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $path) }
        $count = [regex]::Matches($s,'BitConverter\.GetBytes\(').Count
        "$version $name $count"
        if ($version -eq 'After' -and $count) { throw $path }
        switch ($name) {
            CompatChestReconnect {
                $code += 'static class CompatChestReconnectVisualRegistry { public const int MaxKeyBytes=64;'
                $code += Extract $s 'internal static bool IsValidKey\(.*?^        }'
                $code += Extract $s 'private static bool IsKeyBodyChar\(.*?^        }'
                $code += '}'
                $code += Extract $s 'internal static class CompatChestReconnectWire.*?return packet;\s*}'
                $code += Extract $s 'private static bool Finite\(.*?^        }'
                $code += '}'
            }
            SellDelivery {
                foreach ($wire in 'SellWire','EnvironmentWire') {
                    $code += Extract (Get-Content -Raw -LiteralPath (Resolve-EtgmSrc "$wire.cs")) "internal static class $wire.*?^    }"
                }
                # Extract the three packet-writing blocks without networking or game state.
                $code += @'
static class Sell {
    const uint Magic = WireProtocol.Magic;
    const byte MsgSellControl=SellWire.Control, ProtocolRevision=255, SellPitStage=SellWire.PitStage,
        EnvironmentTriggered=EnvironmentWire.Triggered, EnvironmentSellPit=EnvironmentWire.SellPit;
    struct Point { public float x,y; }
    struct State { public int id; public uint revision; public Point position; public float hitPoints; }
'@
                if ($version -eq 'After') {
                    $code += Extract $s '\[StructLayout.*?private struct SellDeliveryWord.*?^        }'
                }
                $code += 'public static byte[] Ack(uint revision, byte kind) { byte[] packet=new byte[24];'
                $code += Extract $s 'packet\[6\] = kind;.*?(?=SendWorldPacket)'
                $code += 'return packet; } public static byte[] Outcome(byte[] packet, int hostFloorCounter) {'
                $code += Extract $s 'packet = \(byte\[\]\)packet.Clone\(\);\s*packet\[23\] = 1;.*?(?=^            })'
                $code += 'return packet; } public static byte[] Stage(float x,float y) { State state=new State { id=int.MinValue, revision=uint.MaxValue, position=new Point{x=x,y=y},hitPoints=x };'
                $code += Extract $s 'byte\[\] packet = new byte\[40\];.*?(?=delivery\.stages\.Add)'
                $code += 'return packet; }}'
            }
            TorchWire {
                $code += Extract $s 'internal struct TorchEvent.*?return packet;\s*}'
                $code += '}'
            }
            EnemyTransmogrifyWire {
                $code += Extract $s 'public static class EnemyTransmogrifyWire.*?return packet;\s*}'
                $code += Extract $s 'private static bool IsFinite\(.*?^        }'
                $code += Extract $s 'private static bool IsValidAsciiToken\(.*?^        }'
                $code += '}'
            }
        }
    }
    $code += @'
public static class Encode {
    static readonly byte[] source = new byte[40];
    public static byte[] Run(int k,float x,float y) {
        switch(k) {
            case 0: return CompatChestReconnectWire.Build(uint.MaxValue,int.MaxValue,int.MinValue,1,1,x,y,true,"a:b",255);
            case 1: return Sell.Ack(uint.MaxValue,3);
            case 2: return Sell.Outcome(source,65535);
            case 3: return Sell.Stage(x,y);
            case 4: return TorchWire.Build(new TorchEvent {Id=int.MinValue,Revision=uint.MaxValue,Slot=255,
                X=x,Y=y,Request=true,Lit=false,DamageTypes=-1,VelocityX=y,VelocityY=x},255);
            case 5: return EnemyTransmogrifyWire.Build(0,65535,true,"g",x,y,"fx",true,uint.MaxValue,255);
            case 6: return EnemyTransmogrifyWire.Build(65535,0,false,"g",x,y,null,false,1,0);
            case 7: return CompatChestReconnectWire.Build(0,1,1,1,1,x,y,false,"a:b",0);
            default: return EnemyTransmogrifyWire.Build(0,0,false,"",x,y,null,false,0,0);
        }
    }
}
}
'@
}
$code += @'
public static class Wave2W3 {
    delegate byte[] Encoder(int k,float x,float y);
    static long Measure(Encoder run,int start,int end) {
        long initial=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<10000;i++)
            for(int k=start;k<end;k++) GC.KeepAlive(run(k,-12.5f,0f));
        return GC.GetAllocatedBytesForCurrentThread()-initial;
    }
    static void Equal(byte[] a,byte[] b) {
        if(a==null && b==null) return;
        if(a==null || b==null || a.Length!=b.Length) throw new Exception("length");
        for(int i=0;i<a.Length;i++) if(a[i]!=b[i]) throw new Exception("offset "+i);
    }
    public static void Test() {
        float[] values={0f,BitConverter.Int32BitsToSingle(int.MinValue),-1.25f,float.Epsilon,float.MinValue,
            float.MaxValue,float.NaN,BitConverter.Int32BitsToSingle(0x7fc12345),float.PositiveInfinity,float.NegativeInfinity};
        for(int k=0;k<9;k++) foreach(float x in values) foreach(float y in values) {
            byte[] a=Before.Encode.Run(k,x,y), b=After.Encode.Run(k,x,y);
            Equal(a,b);
            if(b==null) continue;
            byte[] next=After.Encode.Run(k,x,y);
            b[0]^=255;
            Equal(a,next);
            Equal(a,After.Encode.Run(k,x,y));
        }
        long totalA=0,totalB=0;
        int[] bounds={0,1,4,5,6};
        for(int j=0;j<4;j++) {
            long a=Measure(Before.Encode.Run,bounds[j],bounds[j+1]);
            long b=Measure(After.Encode.Run,bounds[j],bounds[j+1]);
            Console.WriteLine("{0}: {1} -> {2} bytes",j,a,b);
            if(a<=b) throw new Exception("no reduction");
            totalA+=a; totalB+=b;
        }
        Console.WriteLine("PASS 900 cases; 10000 rounds: {0} -> {1} bytes",totalA,totalB);
    }
}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+'
[Wave2W3]::Test()
