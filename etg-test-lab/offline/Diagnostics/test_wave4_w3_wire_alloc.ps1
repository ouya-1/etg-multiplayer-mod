# PowerShell 7. Compile actual methods and the two Unity-dependent call sites in isolation.
$ErrorActionPreference = 'Stop'
function Resolve-EtgmSrc([string]$Path) {
    $leaf = [IO.Path]::GetFileName($Path)
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force |
        Where-Object { $_.Name -ieq $leaf })
    if ($hits.Count -ne 1) { throw "Expected one $leaf under src, found $($hits.Count)" }
    $hits[0].FullName
}
Push-Location (Join-Path $PSScriptRoot '../../..')
try {
    $names = 'VitalsEquipmentWire','DeathStreamWire','RecoveryJournal','CoinBaselineTransfer','CompatPersistentVisual'
    function Extract($src, $pattern) {
        $m = [regex]::Matches($src, "(?ms)^        $pattern")
        if ($m.Count -ne 1) { throw "Expected one match: $pattern" }
        $m[0].Value
    }
    $code = "using System; using System.Text;`n"
    foreach ($version in 'Before','After') {
        $code += "static class $version {"
        for ($i=0; $i -lt 5; $i++) {
            $name = $names[$i]
            $path = "src/EtgMultiplayer$name.cs"
            if ($version -eq 'Before') {
                $src = (git show "3dee28cc:$path") -join "`n"
                if ($LASTEXITCODE) { throw $path }
                $expected = @(3,3,1,1,1)[$i]
            } else {
                $src = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $path)
                $expected = [int]($i -eq 1)
                if ($name -eq 'RecoveryJournal') {
                    # The codec moved out, but the vitals capture and its writer stayed together on the host.
                    if ($src -notmatch 'internal static class ClientJournalCodecPolicy\b' -or $src.Contains('BitConverter.GetBytes(')) {
                        throw 'RecoveryJournal policy or allocation contract'
                    }
                    $src = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerRecoveryCompletion.cs')
                    if ($src -notmatch 'return ClientJournalCodecPolicy\.Encode\(journal, MaxRecoveryBytes, new ClientJournalCodecPort\(\)\);') {
                        throw 'RecoveryCompletion no longer forwards to the journal policy'
                    }
                }
                if ($name -eq 'CoinBaselineTransfer') {
                    $hostSource = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerNpcCoopFixes.cs')
                    if ($src -notmatch 'internal static class CoinBaselineTransferPump\b' -or
                        $hostSource -notmatch 'private bool TryAdvanceHostCoinCut\(\)\s*\{\s*return CoinBaselineTransferPump\.TryAdvanceHostCoinCut\(new CoinBaselinePort\(this\), currencyState\);\s*\}') {
                        throw 'coin cut no longer forwards to the transfer pump'
                    }
                }
                $code += Extract $src "\[System\.Runtime\.InteropServices\.StructLayout[^\n]+\n        private struct $($name)Bytes\b.*?^        }"
                if ($i -ne 4) { $code += Extract $src "private static void $($name)Write\(.*?^        }" }
            }
            if ([regex]::Matches($src,'BitConverter\.GetBytes\(').Count -ne $expected) { throw $path }
            switch ($i) {
                0 {
                    foreach ($key in 'Size','HeaderSize') { $code += Extract $src "internal const int $key = [^;]+;" }
                    $code += Extract $src 'internal static void Write\(.*?^        }'
                }
                1 {
                    $code += 'static class WireProtocol { public const uint Magic=0x4D475445u; public const byte Revision=255; }'
                    $code += Extract $src 'public const int AckSize = [^;]+;'
                    $code += Extract $src 'public const byte MsgDeathAck = [^;]+;'
                    $code += Extract $src 'public static byte\[\] BuildAck\(.*?^        }'
                }
                2 {
                    $capture = Extract $src 'private ClientRecoveryJournal CaptureClientJournal\(\).*?^        }'
                    $line = Extract $capture '    [^\n;]*Math\.Max\(1u, localVitals\.sequence\)[^\n;]*;'
                    $code += "struct V { public uint sequence; } static void Save(byte[] record,uint x){V localVitals=new V(); localVitals.sequence=x; $line }"
                }
                3 {
                    $cut = if ($version -eq 'Before') { Extract $src 'private bool TryAdvanceHostCoinCut\(\).*?^        }' }
                        else { Extract $src 'internal static bool TryAdvanceHostCoinCut\(.*?^        }' }
                    $line = Extract $cut '    (?:Array\.Copy|CoinBaselineTransferWrite)\([^\n;]*payload, 38,[^\n;]*;'
                    $code += "static void Coin(byte[] payload,uint frontier){ $line }"
                }
                4 { $code += Extract $src 'private static void WriteSingle\(.*?^        }' }
            }
        }
        $code += @'
    public static byte[] Encode(int k, byte[] buffer, uint x, int page, int capacity) {
        switch(k) {
            case 0: Write(buffer, 3, "0123456789abcdefghijklmnopqrstuvwxyzABC", x, page, capacity); break;
            case 1: return BuildAck((byte)x,x);
            case 2: Save(buffer,x); break;
            case 3: Coin(buffer,x); break;
            case 4: WriteSingle(buffer,3,BitConverter.Int32BitsToSingle(unchecked((int)x))); break;
        }
        return buffer;
    }
}
'@
    }
    $code += @'
public static class Wave4W3 {
    delegate byte[] Encode(int k, byte[] b, uint x, int page, int capacity);
    static byte[] Fill(int size) {
        byte[] b=new byte[size];
        for(int i=0;i<size;i++) b[i]=0xcd;
        return b;
    }
    static void Same(byte[] a, byte[] b) {
        if(a.Length!=b.Length) throw new Exception("length");
        for(int j=0;j<a.Length;j++) if(a[j]!=b[j]) throw new Exception("byte "+j);
    }
    static void Compare(int k,uint x,int size,int page,int capacity) {
        byte[] a=Fill(size), b=Fill(size);
        Type e=null,f=null;
        try { a=Before.Encode(k,a,x,page,capacity); } catch(Exception ex){ e=ex.GetType(); }
        try { b=After.Encode(k,b,x,page,capacity); } catch(Exception ex){ f=ex.GetType(); }
        if(e!=f) throw new Exception("exception "+k);
        Same(a,b);
        if(e==null) {
            byte[] copy=(byte[])b.Clone();
            byte[] other=After.Encode(k,Fill(size),~x,page,capacity);
            if(Object.ReferenceEquals(b,other)) throw new Exception("alias");
            Array.Clear(other,0,other.Length);
            Same(copy,b);
        } else if(size==64 && page==0 && capacity==48) throw new Exception("valid case failed");
    }
    static byte[] sink;
    static long Measure(Encode run,int k) {
        byte[] b=Fill(64);
        for(uint j=0;j<2000;j++) sink=run(k,b,j,0,48);
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(uint j=0;j<10000;j++) sink=run(k,b,j,0,48);
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        GC.KeepAlive(sink);
        return bytes;
    }
    public static string Check(int k) {
        foreach(uint x in new uint[]{0,1,0xffffffff,0x80000000,0x7fffffff,0x7f800000,0xff800000,0x7fc12345,0xbf800000,0x00800000,0x80000001}) {
            Compare(k,x,64,0,48);
            if(k==0) { Compare(k,x,51,1,48); Compare(k,x,64,-1,48); Compare(k,x,13,0,10); }
            for(int size=0;size<52;size++) Compare(k,x,size,0,48);
        }
        long a=Measure(Before.Encode,k), b=Measure(After.Encode,k);
        if(b>=a) throw new Exception("no allocation reduction: "+a+" -> "+b);
        return a+" -> "+b+" B / 10000";
    }
}
'@
    Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
    for ($k=0;$k -lt 5;$k++) { "$($names[$k]): $([Wave4W3]::Check($k))" }
} finally { Pop-Location }
