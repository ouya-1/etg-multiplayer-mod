# PowerShell 7. Compile the actual builders and inline field writes, without Unity.
function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
Push-Location (Join-Path $PSScriptRoot '../../../..')
try {
    $file = 'EtgMultiplayerPickups.cs'
    $old = (git show "56b4fe47:src/$file") -join "`n"
    if ($LASTEXITCODE) { throw 'Missing baseline' }
    $new = (Get-Content -LiteralPath (Resolve-EtgmSrc ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))) $file) -Raw).Replace("`r",'')
} finally { Pop-Location }

function Slice($s, $pattern) {
    $m = [regex]::Match($s, "(?ms)$pattern.*?^        \}")
    if (!$m.Success) { throw "Missing $pattern" }
    $m.Value
}

function Variant($name, $s) {
    $helper = ''
    $count = [regex]::Matches($s,'BitConverter\.GetBytes\(').Count
    if ($name -eq 'After') {
        if ($count) { throw 'GetBytes remains' }
        $helper = Slice $s '^        \[System.Runtime.InteropServices.StructLayout'
    } elseif ($count -ne 11) { throw 'Unexpected baseline' }
    $message = Slice $s 'private static byte\[\] BuildPickupMessage\('
    $control = Slice $s 'private static byte\[\] BuildPickupControl\('
    $header = if ($name -eq 'After') {
        [regex]::Match($s,'private const int PickupHeaderSize = [^;]+;').Value
    } else { [regex]::Match($s,'private const int PickupHeaderSize = \d+;').Value }
    $extra = @($s.Replace($message,'').Replace($control,'') -split "`n" |
        Where-Object { $_ -match 'Array\.Copy\(BitConverter.GetBytes\(|PickupWireBytes\.Write\(' })
    if ($extra.Count -ne 5) { throw 'Unexpected inline write count' }
    @"
public class $name {
    $helper
    $header
    // Other partials are out of scope. Supply identical fixtures, including a synthetic limit.
    const int MaxPickupStateBytes = 1024;
    const uint Magic = 0xFEDCBA98;
    const byte ProtocolRevision = 255;
    class CompatPickupWireMap {
        public const byte GroundExternalIdFlag = 128;
        public ulong CatalogStamp = 0x123456789ABCDEF0UL;
    }
    static readonly $name Instance = new $name();
    readonly CompatPickupWireMap pickupWireMap = new CompatPickupWireMap();
    struct PickupState { public byte[] data; }
    struct Vector2 { public float x, y; }
    struct Vector3 { public static readonly Vector3 zero = new Vector3(); }
    struct Drop { public int floor; }
    static byte[] EncodePickupStateCore(PickupState state, CompatPickupWireMap map) { return state.data; }
    static byte[] BuildPacket(byte type, int n, Vector3 pos) { return new byte[24]; }
    $message
    $control
    static readonly Guid Winner = new Guid("12345678-1234-5678-9012-345678901234");
    public static byte[] Run(int mode, int id, float x, float y, byte[] data) {
        Vector2 position = new Vector2 { x=x, y=y };
        if (mode == 0) return BuildPickupMessage(17,id,new PickupState {data=data},position,Winner,254);
        byte[] packet = BuildPickupControl(19,id);
        byte[] request = packet, receipt = packet;
        int operation = id, netId = id;
        Drop drop = new Drop {floor=id};
        switch(mode) {
            case 2: $($extra[0]) break;
            case 3: $($extra[1]) $($extra[2]) break;
            case 4: $($extra[3]) break;
            case 5: $($extra[4]) break;
        }
        return packet;
    }
    public static void Short(byte[] packet) {
        int id = 123;
        $([regex]::Match($control,'(?m)^ +(?:Array.Copy|PickupWireBytes.Write).*;').Value)
    }
}
"@
}
$checks = @'
public static class PickupChecks {
    delegate byte[] Builder(int mode,int id,float x,float y,byte[] data);
    static void Equal(byte[] a,byte[] b) {
        if (a.Length!=b.Length) throw new Exception("Length");
        for(int i=0;i<a.Length;i++) if(a[i]!=b[i]) throw new Exception("Byte "+i);
    }
    static void Bounds(Action<byte[]> write) {
        byte[] b=new byte[11];
        try { write(b); throw new Exception("Short write accepted"); }
        catch(ArgumentException) { Equal(b,new byte[11]); }
    }
    static long Measure(Builder build,int mode,byte[] data) {
        const int N=20000;
        for(int i=0;i<N;i++) build(mode,i,1,-1,data);
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<N;i++) build(mode,i,1,-1,data);
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }
    public static void Check() {
        Bounds(Before.Short);
        Bounds(After.Short);
        float[] values={0,BitConverter.Int32BitsToSingle(int.MinValue),float.NaN,
            BitConverter.Int32BitsToSingle(0x7fc00123),float.NegativeInfinity,float.PositiveInfinity,
            float.MinValue,float.MaxValue,float.Epsilon,-13.5f};
        string[] names={"message","control","floor","claim","receipt","retract"};
        for(int mode=0;mode<names.Length;mode++) {
            foreach(int flag in new int[]{0,128})
            foreach(int length in new int[]{16,1015,1016,1017,1023,1024,1025})
            foreach(int id in new int[]{0,-1,65535,int.MinValue,int.MaxValue})
            for(int k=0;k<values.Length;k++) {
                byte[] data=new byte[length];
                data[3]=(byte)flag; data[length-1]=123;
                float x=values[k],y=values[(k+1)%values.Length];
                byte[] a=Before.Run(mode,id,x,y,data),b=After.Run(mode,id,x,y,data);
                if(mode==0 && length+(flag==0?0:8)>1024) {
                    if(a!=null || b!=null) throw new Exception("Limit");
                    continue;
                }
                Equal(a,b);
                byte[] other=After.Run(mode,id,x,y,data);
                other[0]^=1; data[length-1]=0;
                Equal(a,b);
            }
            byte[] payload=new byte[16];
            long oldBytes=Measure(Before.Run,mode,payload),newBytes=Measure(After.Run,mode,payload);
            Console.WriteLine("{0}: {1} -> {2} B/call",names[mode],oldBytes/20000.0,newBytes/20000.0);
            if(newBytes>=oldBytes) throw new Exception("No allocation saving");
        }
    }
}
'@
$pickupWire = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc (Join-Path $PSScriptRoot '../../../..') 'PickupWire.cs')
$code = @('using System; using EtgMultiplayer;', $pickupWire, (Variant Before $old), (Variant After $new), $checks) -join "`n"
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+'
[PickupChecks]::Check()
