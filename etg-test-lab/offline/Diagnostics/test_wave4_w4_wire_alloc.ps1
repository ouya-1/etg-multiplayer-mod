# Offline: isolate the exact changed writes from Unity and unrelated packet logic.
$ErrorActionPreference = 'Stop'
function Resolve-EtgmSrc([string]$Path) {
    $leaf = [IO.Path]::GetFileName($Path)
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force |
        Where-Object { $_.Name -ieq $leaf })
    if ($hits.Count -ne 1) { throw "Expected one $leaf under src, found $($hits.Count)" }
    $hits[0].FullName
}
Push-Location "$PSScriptRoot/../../.."
try {
$files = 'StatsEquipment','ConsumablePickupVfxWire','Names','LobbyRemoval'
$code = @'
using System;
using System.Runtime.InteropServices;
public static class WaveFourW4 {
    struct Fields {
        public int slot;
        public uint equipmentRevision, Sequence;
        public ushort PickupId;
    }
    static class WireProtocol { public static uint Magic; }
    const int StatsCardOffset = 48, StatsCardItemsSize = 16;
'@
foreach ($version in 'Before','After') {
    $body = ''
    $i = 0
    foreach ($name in $files) {
        $path = "src/EtgMultiplayer$name.cs"
        if ($version -eq 'Before') {
            $src = (git show "3dee28cc:$path") -join [char]10
            if ($LASTEXITCODE) { throw $path }
            $pattern = 'Array\.Copy\(BitConverter\.GetBytes\([^;]+;'
        } else {
            $src = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $path)
            $visibility = if ($i -ge 2) {'internal'} else {'private'}
            if ($name -eq 'LobbyRemoval') {
                # The writer remains in LobbyRemovalFlow; its actual call moved to the Steam adapter.
                $src += [char]10 + (Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerSteamDirectory.cs'))
            }
            if ($i -eq 0) {
                # Two header writes live in the codec; the revision still follows the real row writer.
                $combat = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerCombat.cs')
                $record = [regex]::Match($combat, '(?sm)^        private void WriteRunStatsNetworkRecord\(.*?^        \}')
                if (!$record.Success -or [regex]::Matches($record.Value,'StatsEquipmentPageTransfer\.StatsEquipmentWrite32\(').Count -ne 1 -or
                    [regex]::Matches($src,'StatsEquipmentWrite32\(packet,').Count -ne 2) { throw 'Equipment scalar write sites' }
                $src += [char]10 + $record.Value
                $visibility = 'internal'
            }
            if ($src.Contains('BitConverter.GetBytes(')) { throw $path }
            $helper = [regex]::Match($src, "(?s)\[StructLayout\(LayoutKind.Explicit\)\]\s+private struct $($name)Native.*?$visibility static void $($name)Write32\(.*?\n        \}")
            if (!$helper.Success) { throw $path }
            $code += $helper.Value
            if ($i -eq 1) {
                $code += [regex]::Match($src, "(?s)private static void $($name)Write16\(.*?\n        \}").Value
            }
            $pattern = $name + 'Write(32|16)\(packet,[^;]+;'
        }
        $writes = [regex]::Matches($src, $pattern)
        if ($writes.Count -ne @(3,3,1,1)[$i]) { throw "$path write count" }
        $body += "case $i : " + ( ($writes.Value -join [char]10).Replace('NamePort.PacketMagic','Magic').Replace('port.Epoch','lobbyEpoch') ) + " break;"
        $i++
    }
    $code += @"
    static void $version(int kind, byte[] packet, uint bits, int offset) {
        uint Magic = bits, lobbyEpoch = bits;
        WireProtocol.Magic = bits;
        int slot = unchecked((int)bits);
        Fields stats = new Fields { slot = slot, equipmentRevision = bits };
        Fields value = new Fields { Sequence = bits, PickupId = unchecked((ushort)bits) };
        switch(kind) { $body }
    }
"@
}
$code += @'
    delegate void Write(int kind, byte[] p, uint bits, int offset);
    static Type Try(Write w, int k, byte[] p, uint v, int offset) {
        try { w(k,p,v,offset); return null; }
        catch (ArgumentException ex) { return ex.GetType(); }
    }
    static void Equal(byte[] a, byte[] b) {
        for(int j=0;j<a.Length;j++) if(a[j]!=b[j]) throw new Exception("byte "+j);
    }
    static long Measure(Write w, int k, byte[] p) {
        for(uint j=0;j<10000;j++) w(k,p,j,3);
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(uint j=0;j<100000;j++) w(k,p,j,3);
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }
    public static void Run(int k, int length) {
        // Raw integer payloads include +/-0, infinities and NaNs; no float fields here.
        foreach(uint v in new uint[]{0,1,65535,65536,0x12345678,0x7fffffff,0x80000000,
            0xffffffff,0x7f800000,0xff800000,0x7fc12345,0xffc12345,0x7fa00001}) {
            for(int n=0;n<=length+1;n++) {
                byte[] a=new byte[n], b=new byte[n];
                for(int j=0;j<n;j++) a[j]=b[j]=0xa5;
                Type old=Try(Before,k,a,v,3), now=Try(After,k,b,v,3);
                if(old!=now || (n>=length && now!=null)) throw new Exception("bounds");
                Equal(a,b);
                After(k,new byte[length],~v,3);
                Equal(a,b);
            }
        }
        if(k==0) {
            if(Try(Before,k,null,7,3)!=typeof(ArgumentNullException) || Try(After,k,null,7,3)!=typeof(ArgumentNullException))
                throw new Exception("null destination");
            foreach(int offset in new int[]{-65,8,int.MaxValue}) {
                byte[] a=new byte[length], b=new byte[length];
                Type old=Try(Before,k,a,7,offset), now=Try(After,k,b,7,offset);
                if(old==null || now!=old) throw new Exception("revision offset "+offset);
                Equal(a,b); // any preceding successful writes must match as well
            }
        }
        byte[] packet=new byte[length];
        long before=Measure(Before,k,packet), after=Measure(After,k,packet);
        Console.WriteLine("{0}: {1} -> {2} bytes / 100000 write groups",k,before,after);
        if(before<=after || after!=0) throw new Exception("allocation");
    }
}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
foreach ($i in 0..3) {
    Write-Host $files[$i]
    [WaveFourW4]::Run($i,@(71,14,8,40)[$i])
}
} finally { Pop-Location }
